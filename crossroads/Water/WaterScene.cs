using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Input;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Living;
using RustyWorlds.Moving;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Water;

/// <summary>What a save keeps of the <c>water</c> scene so saving mid-swim or just before air runs out resumes seamlessly.</summary>
internal sealed record WaterSave(
    ClockState Clock,
    LedgerState<WaterChart, string> People,
    WaterSaveState Water,
    AirwayState Airway,
    Vector3 Feet,
    float Yaw,
    bool Crouched,
    string Policy,
    bool Protected,
    bool WaterBreathing);

/// <summary>Per-actor vitals kept in the ledger for <see cref="WaterScene"/>.</summary>
internal sealed record WaterChart(double Health, ConditionState? On = null);

/// <summary>
/// A sunlit river basin showing all four water behaviours within a minute:
/// (1) a terraced bank to walk and wade in from and climb back out onto,
/// (2) a still deep pool on the west beside a flowing current channel on the east,
/// (3) a submerged stone arch to dive beneath (<c>C</c>) and surface past (<c>Space</c>), and
/// (4) a 15-second oxygen (<c>"air"</c>) gauge over <see cref="Bodies"/>, <see cref="Condition"/> and <see cref="Harm"/>
/// with a runtime switch between gradual and immediate drowning policies without changing the mover.
/// </summary>
internal sealed class WaterScene : IScene, IActorMaker<WaterChart, string>, IRosterRules, IHarmRules, IBodyRules, ITimeRules
{
    internal const float SurfaceY = 0f;
    internal const float ShoreY = .5f;
    internal const float DeepBedY = -3f;
    internal const float BasinMinX = -8f, BasinMaxX = 8f;
    internal const float BasinMinZ = -15f, BasinMaxZ = 5f;
    internal const float CurrentMinX = .4f, CurrentMaxX = 7.9f;
    internal const float CurrentMinZ = -14.5f, CurrentMaxZ = 2f;
    internal const float ArchMinZ = -7.5f, ArchMaxZ = -6f, ArchBottomY = -.6f, ArchTopY = 1.4f;
    internal const float CurrentSpeed = 2.6f;
    internal const double MaxAirSeconds = 15d;
    internal const double MaxHealth = 100d;
    internal const double GradualDrownHarm = 10d;

    internal static readonly Vector3 Spawn = new(-2.5f, ShoreY, 6.4f);
    internal static readonly TrackId HealthTrack = TrackId.Parse("health");
    internal static readonly TrackId AirTrack = TrackId.Parse("air");
    internal static readonly TrackId ExertionBreathTrack = TrackId.Parse("breath");
    internal static readonly GaugeMark Choking = new("choking", 0, .01);
    internal static readonly GaugeKind AirGauge = new("air", AirTrack) { Marks = [Choking] };
    internal static readonly GaugeKind ExertionGauge = new("breath", ExertionBreathTrack);

    internal static readonly SwimTuning BasinSwim = new()
    {
        WadeDepth = 1.2f,
        Speed = 3.2f,
        StrokeInCurrent = 1.6f,
        Acceleration = 10f,
        Drag = 2.5f,
        GravityScale = 1f,
        Buoyancy = 1.25f,
        DiveBuoyancy = .35f,
        RiseBuoyancy = 1.45f,
        CurrentGraceSeconds = 1f,
        CurrentGraceShare = .2f,
        CurrentRampSeconds = 2.5f,
        CurrentRecoverRate = 2f,
        StillWaterSpeed = .05f,
        AirwayBelowTop = .22f,
        AirwaySlack = .06f,
    };

    private static readonly Color
        Sand = Color.FromSrgb(.74f, .66f, .50f),
        WetStone = Color.FromSrgb(.42f, .44f, .46f),
        WallStone = Color.FromSrgb(.56f, .54f, .50f),
        ArchFace = Color.FromSrgb(.68f, .52f, .36f),
        ArchUnder = Color.FromSrgb(.30f, .36f, .34f),
        StillBlue = new(.12f, .32f, .52f, .55f),
        FlowTeal = new(.16f, .44f, .58f, .55f),
        Foam = new(.80f, .94f, .98f, .85f),
        BuoyRed = Color.FromSrgb(.78f, .24f, .20f),
        PostWood = Color.FromSrgb(.44f, .30f, .18f);

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly PlayTime play;
    private readonly EntityStore store = new();
    private readonly Ledger<WaterChart, string> ledger;
    private readonly Roster roster;
    private readonly Harm harm;
    private readonly Bodies bodies;
    private readonly Clock clock;
    private readonly Airway airway;
    private readonly EffectKind drowningEffect;
    private readonly ActorId playerId;
    private readonly WalkGrid grid;

    private string policy = "gradual";
    private bool protectPlayer;
    private bool waterBreathing;
    private bool allowUnseenUnderWater;
    private float? verticalOverride;
    private bool collidersPending;
    private bool playerCrouches;
    private Vector3 feet;
    private float yaw;
    private SwimStep lastSwim;
    private WaterSaveState? savedWater;
    private double flowPhase;
    private DeveloperPage[]? pages;

    internal WaterScene(Making making, WaterSave? saved = null)
    {
        engine = making.Engine;
        play = making.Play;
        world = making.World(BuildBasin());
        Ground = new WalkGround(new Barriers(making.Engine.Spatial, Session));
        grid = world.WaysOf(1, .5f);
        grid.Derive(new GridReach(18, 6, 6, 4, 4), Spawn);

        store.Register(EngineComponentTypes.Transform);
        drowningEffect = new EffectKind("drowning")
        {
            Every = 1,
            Takes = static (_, _) => GradualDrownHarm,
            AtOnce = true,
            Acts = acting => DrownPulses.Add(acting.At),
        };

        policy = saved?.Policy ?? "gradual";
        protectPlayer = saved?.Protected ?? false;
        waterBreathing = saved?.WaterBreathing ?? false;

        airway = new Airway(new AirRules
        {
            Air = AirGauge,
            Depleted = Choking,
            DrainRate = 1d,
            RecoverRate = 4d,
            NeedsAir = (_, _) => !waterBreathing,
            Consequence = AirConsequence.Gradual(drowningEffect),
            ConsequenceOf = (_, _) => ActiveConsequence(),
            MayAdvanceUnseen = (_, under) => allowUnseenUnderWater ? null : under ? AirRules.DefaultUnseenRefusal : null,
        });

        ledger = new Ledger<WaterChart, string>(this);
        if (saved is not null) ledger.Restore(saved.People);
        double start = saved?.Clock.Now ?? 0d;
        roster = new Roster(store, ledger, this, start);
        harm = new Harm(ledger, roster, this);
        bodies = new Bodies(ledger, roster, harm, this);
        clock = new Clock(this,
        [
            new Steady("bodies", stretch =>
            {
                foreach (ActorId who in roster.Awake)
                    if (roster.TryGet(who, out Actor? actor)) bodies.Live(who, actor, stretch.To);
                roster.Lived(stretch.To);
            }),
            new Due("bodies", () => bodies.Next, bodies.Happen),
        ], saved?.Clock ?? new ClockState(start));

        ActorOrigin origin = ActorOrigin.Seeded(Place, "player");
        roster.Belong(Place, [new Placing(origin, new Spot(Place, saved?.Feet ?? Spawn, saved?.Yaw ?? 0f))]);
        roster.Step(clock.Now);
        playerId = ledger.Know(origin);
        ledger.Protect(playerId, protectPlayer);

        feet = saved?.Feet ?? Spawn;
        yaw = saved?.Yaw ?? 0f;
        playerCrouches = saved?.Crouched ?? false;
        savedWater = saved?.Water;
        if (saved is not null)
        {
            airway.Restore(saved.Airway);
            bool swimming = saved.Water.Swimming || saved.Water.State == WaterState.Swimming;
            lastSwim = new SwimStep
            {
                State = saved.Water.State,
                FeetWet = saved.Water.State != WaterState.Dry,
                Wading = !swimming && saved.Water.State is WaterState.Wading or WaterState.Submerged,
                Swimming = swimming,
                AirwaysSubmerged = saved.Water.AirwaysSubmerged || saved.Water.State == WaterState.Submerged,
                CurrentExposure = saved.Water.CurrentExposure,
            };
        }

        play.Holds("the ground that is loading", () => Loads);
    }

    internal Clock Clock => clock;
    internal Ledger<WaterChart, string> Ledger => ledger;
    internal Roster Roster => roster;
    internal Harm Harm => harm;
    internal Bodies Bodies => bodies;
    internal Airway Airway => airway;
    internal ActorId PlayerId => playerId;
    internal SwimStep LastSwim => lastSwim;
    internal string Policy => policy;
    internal bool Protected => protectPlayer;
    internal bool WaterBreathing => waterBreathing;
    internal List<double> DrownPulses { get; } = [];
    internal double? FateChangedAt { get; private set; }

    internal bool AllowUnseenUnderWater
    {
        get => allowUnseenUnderWater;
        set => allowUnseenUnderWater = value;
    }

    internal bool LoadsOverride
    {
        get => collidersPending;
        set => collidersPending = value;
    }

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid? Grid => grid;
    public Vector3 PlayerFeet => feet;
    public float PlayerYawDegrees => yaw * 180f / MathF.PI;
    public bool PlayerCrouches => playerCrouches;
    public bool Loads => collidersPending;
    public string Place => Scenes.Keys.WaterPlace;
    public WaterSaveState? SavedWater => savedWater;
    public float? SwimVertical => verticalOverride;
    public float? WaterUnder(Vector3 eyes) => eyes.X is >= BasinMinX and <= BasinMaxX && eyes.Z is >= BasinMinZ and <= BasinMaxZ ? SurfaceY : null;

    public SceneVitals Vitals
    {
        get
        {
            double health = Math.Clamp(HealthNow(), 0d, MaxHealth);
            AirRead? air = ReadAir();
            double airVal = air?.Current ?? MaxAirSeconds;
            bool submerged = lastSwim.AirwaysSubmerged || (air?.Submerged ?? false);
            bool showAir = submerged || (air?.Showing ?? false) || airVal < MaxAirSeconds - 0.05;
            List<SceneVital> extra = [];
            if (showAir)
            {
                extra.Add(new("air", "Breath", Math.Round(airVal, 1), MaxAirSeconds, "air", $"{airVal:0.0} s",
                    Low: airVal <= 4d,
                    Exhausted: airVal <= 0.05,
                    Draining: submerged && !waterBreathing && airVal > 0d,
                    Tooltip: "Remaining breath underwater. Hold Space to surface."));
            }
            List<SceneVitalEffect> effects = [];
            if (waterBreathing) effects.Add(new("water-breathing", "Water Breathing", "buff", Tooltip: "Can breathe freely underwater."));
            if (submerged && airVal <= 0.05 && !waterBreathing) effects.Add(new("choking", "Choking", "ailment", Tooltip: "Out of air — surface immediately!"));
            else if (submerged) effects.Add(new("submerged", "Submerged", "need", Tooltip: "Airways below water surface."));
            return new SceneVitals(
                Health: Math.Round(health, 1),
                MaxHealth: MaxHealth,
                ExtraGauges: extra,
                Effects: effects);
        }
    }

    public PlayerTuning Body(PlayerTuning usual) => usual with { SwimTuning = BasinSwim };

    public void Look(Vector3 forward) => yaw = Facing.Yaw(forward, yaw);

    public void Reshape(BodySize player) => playerCrouches = player.Height < new PlayerTuning().Height;

    public WaterFact WaterAt(Vector3 at)
    {
        if (at.X < BasinMinX || at.X > BasinMaxX || at.Z < BasinMinZ || at.Z > BasinMaxZ)
            return WaterFact.Dry;
        float bed = BedHeight(at.Z);
        if (SurfaceY - bed <= 0f) return WaterFact.Dry;
        Vector3 current = InCurrentChannel(at) ? new Vector3(0f, 0f, -CurrentSpeed) : Vector3.Zero;
        return new WaterFact
        {
            Present = true,
            Surface = SurfaceY,
            Bed = bed,
            Current = current,
            Extent = 2f,
            BelowBed = 2f,
        };
    }

    public void SteppedWater(in SwimStep step)
    {
        lastSwim = step;
        // Resolve airway state only at real water boundaries while colliders are ready.
        if (!Loads) airway.SetSubmerged(playerId, step.AirwaysSubmerged, bodies, roster, harm);
    }

    public void Step(float seconds, Vector3 playerFeet)
    {
        feet = playerFeet;
        flowPhase = (flowPhase + seconds * CurrentSpeed) % 2.4;
        if (!Loads)
        {
            clock.Step(seconds);
            roster.Step(clock.Now);
        }
        grid.Update();
    }

    /// <summary>Advances the scene's body clock by <paramref name="seconds"/> in one stretch (used to prove long vs short equivalence).</summary>
    internal void AdvanceClock(double seconds)
    {
        clock.Step(seconds);
        roster.Step(clock.Now);
    }

    internal AirRead? ReadAir()
    {
        using Visit visit = roster.Visit(playerId);
        return airway.Read(playerId, visit.Actor);
    }

    internal double HealthNow()
    {
        using Visit visit = roster.Visit(playerId);
        return visit.Actor.Get<StatsComponent>().GetTrack(HealthTrack).Current;
    }

    internal double ExertionBreathNow()
    {
        using Visit visit = roster.Visit(playerId);
        return visit.Actor.Get<StatsComponent>().GetTrack(ExertionBreathTrack).Current;
    }

    internal Fate PlayerFate => ledger.FateOf(playerId);

    internal void SetPolicy(string next)
    {
        policy = next switch
        {
            "gradual" or "immediate" or "none" => next,
            _ => throw new ArgumentException($"Unknown drowning policy '{next}'.", nameof(next)),
        };
        using Visit visit = roster.Visit(playerId);
        airway.SyncPolicy(playerId, visit.Actor, bodies, harm);
    }

    internal void SetProtected(bool value)
    {
        protectPlayer = value;
        ledger.Protect(playerId, value);
    }

    internal void SetWaterBreathing(bool value)
    {
        waterBreathing = value;
        if (value)
        {
            using Visit visit = roster.Visit(playerId);
            airway.SyncPolicy(playerId, visit.Actor, bodies, harm);
        }
    }

    internal void Revive()
    {
        FateChangedAt = null;
        DrownPulses.Clear();
        using Visit visit = roster.Visit(playerId);
        StatsComponent fresh = BuildStats();
        harm.Renew(playerId, fresh, Renewal.Fresh, "revived");
        airway.Clear(playerId);
        if (!Loads) airway.SetSubmerged(playerId, lastSwim.AirwaysSubmerged, bodies, roster, harm);
    }

    public HourCame PassTo(double hour)
    {
        using Visit visit = roster.Visit(playerId);
        if (airway.RefusesUnseen(playerId, visit.Actor) is string why)
            return HourCame.Refused(why);
        const double ADay = 24d * 3600d;
        double seconds = ((hour * 3600d - clock.Now) % ADay + ADay) % ADay;
        if (seconds > 1e-6) AdvanceClock(seconds);
        return HourCame.Done;
    }

    public void Offer(Actions actions)
    {
        actions.Add(new("policy", "Switches what happens when air runs out: gradual harm, immediate drowning, or none.", asked => SetPolicy(asked.To!))
        {
            Plain = true, On = ActsOn.AChoice, NeedsOne = true, Choices = () => ["gradual", "immediate", "none"],
        });
        actions.Add(new("dive", "Holds diving down in water on or off.", asked => verticalOverride = asked.To == "off" ? null : -1f)
        {
            Plain = true, On = ActsOn.AChoice, Choices = () => ["on", "off"],
        });
        actions.Add(new("surface", "Holds rising to the surface in water on or off.", asked => verticalOverride = asked.To == "off" ? null : 1f)
        {
            Plain = true, On = ActsOn.AChoice, Choices = () => ["on", "off"],
        });
        actions.Add(new("water-breathing", "Grants or ends unlimited air under water.", asked => SetWaterBreathing(asked.To != "off"))
        {
            Plain = true, On = ActsOn.AChoice, Choices = () => ["on", "off"],
        });
        actions.Add(new("protect", "Protects the player from dying (going down instead), on or off.", asked => SetProtected(asked.To != "off"))
        {
            Plain = true, On = ActsOn.AChoice, Choices = () => ["on", "off"],
        });
        actions.Add(new("revive", "Restores full health and air.", _ => Revive())
        {
            Plain = true,
        });
    }

    public string? CameOf(string action) => action switch
    {
        "policy" => $"Drowning policy is now {policy}.",
        "dive" => verticalOverride < 0f ? "You dive." : "You stop diving.",
        "surface" => verticalOverride > 0f ? "You rise toward the surface." : "You stop rising.",
        "water-breathing" => waterBreathing ? "You no longer need air under water." : "You need air under water again.",
        "protect" => protectPlayer ? "You are protected from dying." : "You can die again.",
        "revive" => "Health and air restored.",
        _ => null,
    };

    public IReadOnlyList<DeveloperPage> Pages => pages ??=
    [
        new("water", "Water & air", page =>
        {
            AirRead? air = ReadAir();
            page.Says(string.Create(CultureInfo.InvariantCulture,
                $"State: {lastSwim.State}. Depth: {lastSwim.WaterDepth:0.0} m. Current pull: {lastSwim.CurrentShare * 100f:0}%. Health: {HealthNow():0}/{MaxHealth:0} ({PlayerFate})."));
            if (air is AirRead a)
                page.Says(string.Create(CultureInfo.InvariantCulture, $"Air: {a.Current:0.1} / {a.Maximum:0} s (showing: {a.Showing})."));
            page.Choice("When air runs out", policy,
            [
                ("gradual", "words.do \"policy gradual\""),
                ("immediate", "words.do \"policy immediate\""),
                ("none", "words.do \"policy none\""),
            ]);
            page.Switch("Protected (goes down, never dies)", protectPlayer, "words.do \"protect on\"", "words.do \"protect off\"");
            page.Switch("Unlimited air (water breathing)", waterBreathing, "words.do \"water-breathing on\"", "words.do \"water-breathing off\"");
            page.Button("Revive", "words.do revive", "Restores full health and air.");
        }),
    ];

    public string Help(Func<InputAction, string, string> key) =>
        "Walk down the bank to wade and swim. East lane has a current; west is still. Hold Space to rise and C to dive under the stone arch.";

    public string Notice(Func<InputAction, string, string> key)
    {
        List<string> parts = [];
        Fate fate = PlayerFate;
        if (fate == Fate.Dead) parts.Add("You drowned.");
        else if (fate == Fate.Down) parts.Add("Out of air — downed (protected).");
        else
        {
            parts.Add(lastSwim.State switch
            {
                WaterState.Wading => string.Create(CultureInfo.InvariantCulture, $"Wading ({lastSwim.WaterDepth:0.0} m deep)."),
                WaterState.Swimming when lastSwim.CurrentShare > .01f =>
                    string.Create(CultureInfo.InvariantCulture, $"Swimming in the current (pull {lastSwim.CurrentShare * 100f:0}%)."),
                WaterState.Swimming => "Swimming.",
                WaterState.Submerged => "Under water.",
                _ => "Dry on the bank.",
            });
        }

        // Show air ONLY while it is going down or coming back.
        if (ReadAir() is AirRead air && air.Showing)
        {
            if (air.Depleted)
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"Out of air! Health {HealthNow():0}/{MaxHealth:0}."));
            else
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"Air {air.Current:0.0} / {air.Maximum:0} s."));
        }
        else if (HealthNow() < MaxHealth && fate == Fate.Alive)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Health {HealthNow():0}/{MaxHealth:0}."));
        }

        return string.Join(' ', parts);
    }

    public void About(List<Thing> things)
    {
        things.Add(new Thing("bank", ThingKind.Place, new(0f, ShoreY, 6f), new(1f, .5f)) { Place = Place });
        things.Add(new Thing("still-pool", ThingKind.Place, new(-4f, SurfaceY, -3f), new(1f, .5f)) { Place = Place });
        things.Add(new Thing("current", ThingKind.Place, new(4f, SurfaceY, -3f), new(1f, .5f)) { Place = Place });
        things.Add(new Thing("arch", ThingKind.Place, new(0f, ArchTopY, -6.75f), new(1f, 1f)) { Place = Place });
    }

    public void Here(List<Fact> facts)
    {
        facts.Add(new("water", lastSwim.State.ToString().ToLowerInvariant(), lastSwim.State switch
        {
            WaterState.Wading => string.Create(CultureInfo.InvariantCulture, $"you wade, {lastSwim.WaterDepth:0.0} m deep"),
            WaterState.Swimming => lastSwim.CurrentShare > .01f ? "you swim in a current" : "you swim",
            WaterState.Submerged => "you are under water",
            _ => "you stand on the bank",
        }));
        if (ReadAir() is AirRead air && air.Showing)
            facts.Add(new("air", Math.Round(air.Current, 2), string.Create(CultureInfo.InvariantCulture, $"air {air.Current:0.1} of {air.Maximum:0} s")));
        facts.Add(new("health", Math.Round(HealthNow(), 1), string.Create(CultureInfo.InvariantCulture, $"health {HealthNow():0} of {MaxHealth:0} ({PlayerFate})")));
        facts.Add(new("policy", policy, $"drowning policy {policy}"));
    }

    public JsonObject? Observe()
    {
        AirRead? air = ReadAir();
        return new JsonObject
        {
            ["state"] = lastSwim.State.ToString().ToLowerInvariant(),
            ["depth"] = Math.Round(lastSwim.WaterDepth, 2),
            ["currentShare"] = Math.Round(lastSwim.CurrentShare, 2),
            ["currentExposure"] = Math.Round(lastSwim.CurrentExposure, 2),
            ["air"] = air is AirRead a ? Math.Round(a.Current, 2) : null,
            ["airShowing"] = air?.Showing ?? false,
            ["health"] = Math.Round(HealthNow(), 2),
            ["fate"] = PlayerFate.ToString(),
            ["policy"] = policy,
            ["protected"] = protectPlayer,
            ["waterBreathing"] = waterBreathing,
            ["swimVertical"] = verticalOverride,
        };
    }

    internal WaterSave Save(WaterSaveState waterState) => new(
        clock.Read(),
        ledger.Read(),
        waterState,
        airway.Capture(),
        feet,
        yaw,
        playerCrouches,
        policy,
        protectPlayer,
        waterBreathing);

    public string Written() => JsonSerializer.Serialize(
        Save(new WaterSaveState(lastSwim.State, lastSwim.CurrentExposure, lastSwim.AirwaysSubmerged, lastSwim.Swimming)),
        AsJson.Whole);

    public Func<Making, IScene> Kept() => From(Written());

    internal static Func<Making, IScene> From(string text)
    {
        WaterSave saved = JsonSerializer.Deserialize<WaterSave>(text, AsJson.Whole)!;
        return making => new WaterScene(making, saved);
    }

    public string Everything() => string.Create(CultureInfo.InvariantCulture,
        $"{clock.Now:R} {feet} {yaw:R} {lastSwim.State} {lastSwim.CurrentExposure:R} {ReadAir()?.Current:R} {HealthNow():R} {PlayerFate} {policy} {protectPlayer} {waterBreathing} {verticalOverride}");

    public void Publish()
    {
        ulong id = 1;
        // Translucent still pool (west) and flowing current channel (east) water surface sheets.
        world.Draw(id++, new Box(new(-4f, SurfaceY - .03f, -5.5f), new(8f, .06f, 19.5f), StillBlue));
        world.Draw(id++, new Box(new(4f, SurfaceY - .03f, -5.5f), new(8f, .06f, 19.5f), FlowTeal));

        // Red-white divider buoys separating still water (west) from the flowing current (east).
        for (float z = 2.5f; z >= -13.5f; z -= 2.5f)
            world.Draw(id++, new Box(new(0f, SurfaceY + .06f, z), new(.22f, .18f, .22f), BuoyRed));

        // Animated foam streaks drifting north (-Z) along the current channel so flow direction is unmistakable.
        for (int i = 0; i < 7; i++)
        {
            float z = CurrentMaxZ - (float)((i * 2.4 + flowPhase) % 16.5);
            if (z < CurrentMinZ) continue;
            world.Draw(id++, new Box(new(2.6f, SurfaceY + .02f, z), new(1.2f, .03f, .28f), Foam));
            world.Draw(id++, new Box(new(5.4f, SurfaceY + .02f, z - .9f), new(1.2f, .03f, .28f), Foam));
        }

        // Depth marker posts on the bank edge showing where wading gives way to swimming.
        world.Draw(id++, new Box(new(-7.6f, .5f, 2f), new(.25f, 2f, .25f), PostWood));
        world.Draw(id++, new Box(new(7.6f, .5f, 2f), new(.25f, 2f, .25f), PostWood));

        world.Publish();
    }

    public void Seen(bool seen)
    {
        if (seen) engine.CameraView.SetBackgroundColor(new(Color.FromSrgb(.58f, .76f, .92f)));
        else engine.CameraView.ClearSkyBackground(default);
    }

    public void Dispose() => world.Dispose();

    private AirConsequence ActiveConsequence() => policy switch
    {
        "gradual" => AirConsequence.Gradual(drowningEffect),
        "immediate" => AirConsequence.Immediate("drowning"),
        _ => AirConsequence.None,
    };

    private static bool InCurrentChannel(Vector3 at) =>
        at.X is >= CurrentMinX and <= CurrentMaxX && at.Z is >= CurrentMinZ and <= CurrentMaxZ;

    /// <summary>Exact bed elevation matching the terraced bank steps from z = 5 (y = +0.5) down to z = -2 (y = -3.0).</summary>
    internal static float BedHeight(float z)
    {
        if (z >= 5f) return ShoreY;
        if (z <= -2f) return DeepBedY;
        int step = (int)MathF.Floor((5f - z) / .5f);
        return MathF.Max(DeepBedY, ShoreY - (step + 1) * .25f);
    }

    private static Box[] BuildBasin()
    {
        List<Box> boxes =
        [
            // Dry south bank shore (z = 5..9, top at y = +0.5).
            new(new(0f, -1.75f, 7f), new(17f, 4.5f, 4f), Sand),
            // Deep basin bed (z = -15..5, top at y = -3.0).
            new(new(0f, -3.5f, -5f), new(17f, 1f, 20f), WetStone),
            // Perimeter stone walls keeping the player inside the basin.
            new(new(-8.5f, -.5f, -3f), new(1f, 6f, 25f), WallStone),
            new(new(8.5f, -.5f, -3f), new(1f, 6f, 25f), WallStone),
            new(new(0f, -.5f, -15.5f), new(18f, 6f, 1f), WallStone),
            new(new(0f, -.5f, 9.5f), new(18f, 6f, 1f), WallStone),
            // Submerged stone arch spanning the west still channel (x = -8..+0.2, z = -7.5..-6.0, y = -0.6..+1.4):
            // floating hits it, diving passes cleanly underneath (2.4 m gap), while the east current lane runs open all the way north.
            new(new(-3.9f, .55f, -6.75f), new(8.2f, 1.7f, 1.5f), ArchFace),
            new(new(-3.9f, -.45f, -6.75f), new(8.2f, .3f, 1.5f), ArchUnder),
            // Arch support pillars on the west wall and centre divider (leaving 7.0 m clear width underneath).
            new(new(-7.6f, -1.8f, -6.75f), new(.8f, 2.4f, 1.5f), WallStone),
            new(new(-.1f, -1.8f, -6.75f), new(.6f, 2.4f, 1.5f), WallStone),
        ];

        // 14 walkable bank terraces (0.25 m rise, 0.5 m run) sloping smoothly from shore (z=5, y=+0.5) down to deep bed (z=-2, y=-3.0).
        for (int i = 0; i < 14; i++)
        {
            float top = ShoreY - (i + 1) * .25f;
            float zMax = 5f - i * .5f;
            float zMin = zMax - .5f;
            float height = top - DeepBedY;
            if (height <= 0f) break;
            Color tint = top > SurfaceY - .2f ? Sand : WetStone;
            boxes.Add(new Box(new(0f, DeepBedY + height * .5f, (zMin + zMax) * .5f), new(16f, height, .5f), tint));
        }

        return [.. boxes];
    }

    private static StatsComponent BuildStats()
    {
        StatsComponent stats = new();
        stats.AddTrack(HealthTrack, new Track(MaxHealth));
        stats.AddTrack(AirTrack, new Track(MaxAirSeconds));
        stats.AddTrack(ExertionBreathTrack, new Track(100d));
        return stats;
    }

    public void Make(ActorId who, Actor actor, ActorOrigin origin, WaterChart? kept, string? notes)
    {
        actor.Add(new Body(new BodySize(.3f, 1.8f)));
        StatsComponent stats = BuildStats();
        actor.Add(stats);
        Condition.Give(actor, kept?.On, name => name == drowningEffect.Name ? drowningEffect : throw new KeyNotFoundException(name), [AirGauge, ExertionGauge]);
        if (kept is not null) stats.GetTrack(HealthTrack).SetCurrent(kept.Health);
    }

    public WaterChart? Read(ActorId who, Actor actor, ActorOrigin origin) =>
        new(actor.Get<StatsComponent>().GetTrack(HealthTrack).Current, Condition.Read(actor));

    public RustyWorlds.Actors.Ground GroundAt(in Spot spot) => RustyWorlds.Actors.Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) => bodies.CatchUp(who, actor, lapse);
    TrackId IHarmRules.Health => HealthTrack;
    public bool Protects(ActorId who, ActorOrigin origin) => protectPlayer;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    public void FateChanged(in FateChange change, Actor actor)
    {
        if (change.Who == playerId) FateChangedAt = clock.Now;
        bodies.FateChanged(change, actor);
    }
    public double Mends(ActorId who, Actor actor) => 0d;
    public double Rate(ActorId who, Actor actor, GaugeKind gauge, double at) => airway.Rate(who, actor, gauge);
    public void Reached(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark) => airway.Reached(who, actor, gauge, mark, bodies, harm);
    public void Recovered(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark) => airway.Recovered(who, actor, gauge, mark, bodies);
}
