using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Ring;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Holding;
using RustyWorlds.Moving;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Walking;
using ActorHands = RustyWorlds.Actors.Hands;

namespace Crossroads.Holding;

/// <summary>
/// A room with two training posts (a near post for blade, staff and punch, plus a 5 m far post for rifle shots and left-hand
/// bolts) to try switching hands and held items on the real <see cref="Doing"/> and <see cref="Strikes"/> timeline (#13170 / #13198).
/// </summary>
internal sealed class HoldingScene : IScene
{
    private const float HalfSize = 6.5f, WallHeight = 3.4f, Thickness = .5f;
    private const string Changing = "changing hands", Acting = "acting", Priming = "priming", Flies = "a shot in flight";

    private static readonly Color
        Floor = new(.34f, .30f, .26f, 1),
        Wall = new(.50f, .52f, .49f, 1),
        PostWood = new(.46f, .30f, .19f, 1),
        PostBase = new(.32f, .24f, .18f, 1),
        TargetBoard = new(.78f, .73f, .64f, 1),
        TargetRing = new(.72f, .24f, .18f, 1),
        HitWarm = new(1f, .82f, .32f, 1),
        HitCold = new(.48f, .84f, 1f, 1),
        BulletBright = new(1f, .92f, .54f, 1),
        BoltStreak = new(.56f, .86f, 1f, 1),
        DummyArm = new(.58f, .38f, .22f, 1),
        DummyTip = new(.84f, .32f, .20f, 1),
        Stone = new(.44f, .46f, .48f, 1),
        StepStone = new(.56f, .54f, .50f, 1),
        CrateWood = new(.58f, .42f, .24f, 1),
        LaneCurb = new(.40f, .38f, .34f, 1);

    private static readonly Box[] RoomBoxes =
    [
        new(new(0, -Thickness / 2, 0), new(2 * (HalfSize + Thickness), Thickness, 2 * (HalfSize + Thickness)), Floor),
        new(new(-HalfSize - Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(HalfSize + Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(0, WallHeight / 2, -HalfSize - Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        new(new(0, WallHeight / 2, HalfSize + Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        // East walking/sprinting lane curb + solid north obstruction pillar (clear of spawn and both training posts).
        new(new(2.05f, 0.04f, -0.4f), new(0.16f, 0.08f, 9.6f), LaneCurb),
        new(HoldingGame.ObstructionCentre, HoldingGame.ObstructionSize, Stone),
        // Walkable 3-step stairs (0.28 m rise each) up to a 0.84 m landing ledge on the far east side.
        new(new(5.45f, 0.14f, 3.0f), new(1.9f, 0.28f, 0.80f), StepStone),
        new(new(5.45f, 0.28f, 2.2f), new(1.9f, 0.56f, 0.80f), StepStone),
        new(new(5.45f, 0.42f, 0.5f), new(1.9f, 0.84f, 2.60f), StepStone),
        // Loose training crate on the clear west side (separate lighter hit feedback from the solid wall).
        new(HoldingGame.LooseCrateCentre, HoldingGame.LooseCrateSize, CrateWood),
    ];

    private readonly BoxWorld world;
    private readonly WalkGrid grid;
    private readonly HoldingGame game;
    private DeveloperPage[]? pages;
    private int lastSounded = -1;
    private string panel = "";

    internal HoldingScene(Making making, HoldingSave? saved = null)
    {
        world = making.World(RoomBoxes, new Vector3(0, WallHeight - .5f, 0));
        game = new HoldingGame(making.Engine.Spatial, Session, saved);
        Standing start = game.Roster.StandingOf(game.Player);
        (PlayerFeet, PlayerYawDegrees) = (start.Feet, start.Yaw * 180f / MathF.PI);
        Ground = new WalkGround(game.Barriers);
        grid = world.Ways(new(-HalfSize, -1, -HalfSize), new(HalfSize, 3, HalfSize));
        making.Play.Takes(Changing, () => game.Hands.IsChanging, canAct: true);
        making.Play.Takes(Acting, () => game.PlayerDoing.IsActing, canAct: true);
        making.Play.Takes(Priming, () => game.Hands.IsWorking, canAct: true);
        making.Play.Takes(Flies, () => game.Strikes.Shots.Length > 0, canAct: true);
        making.Play.Takes("your guard", () => game.PlayerGuard.WantsTime, canAct: true);
        making.Play.Changes("impact catch", () => game.Motion.HitstopRate);
    }

    internal static Func<Making, IScene> From(string text)
    {
        HoldingSave saved = JsonSerializer.Deserialize<HoldingSave>(text, AsJson.Whole)
            ?? throw new JsonException("The hands save was empty.");
        return making => new HoldingScene(making, saved);
    }

    internal HoldingGame Game => game;
    /// <summary>How many live shots (<see cref="Strikes.Shots"/>) were drawn on the latest <see cref="Publish"/>.</summary>
    internal int DrawnShots { get; private set; }
    /// <summary>How many impact flashes emitted geometry on the latest <see cref="Publish"/>.</summary>
    internal int DrawnFlashes { get; private set; }
    /// <summary>How many left-hand viewmodel arms were drawn on the latest <see cref="Publish"/> (at most 1).</summary>
    internal int DrawnLeftArms { get; private set; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public string Place => Scenes.Keys.HandsPlace;
    public string PlayersPlace => HoldingGame.PlaceName;
    public string PlaceAt(Vector3 feet) => HoldingGame.PlaceName;
    public StrikeLog? Blows => game.Strikes.Log;

    private const float WalkSpeed = 4.5f, SprintSpeed = 7.2f, CrouchedSpeed = 2.4f;

    public PlayerTuning Body(PlayerTuning usual) => usual with { SprintSpeed = SprintSpeed, CrouchedSpeed = CrouchedSpeed };
    public ViewOffset ViewOffset => game.Motion.ViewOffset;

    public void Look(Vector3 forward) => game.Look(forward);
    public void Look(in Gaze gaze, Vector3 feet) => game.Look(in gaze);
    public void SeenFrom(Vector3? eyes) => game.SeenFrom(eyes);
    public Vector3 Pushes() => game.PlayerDoing.Goes();
    public void SteppedBody(in MoveStep step, float seconds) => game.StepBody(in step, seconds, WalkSpeed, SprintSpeed);
    public void ViewCut() => game.CutMotion();
    public void Step(float seconds, Vector3 playerFeet) => game.Step(seconds, playerFeet);

    public IReadOnlyList<Key> Keys { get; } =
    [
        Key.Of(Scenes.Keys.Strike, new Asked("strike")),
        Key.Of(Scenes.Keys.Guard, PlayerKey.While(new Asked("guard", "up"), new Asked("guard", "down"))),
        Key.Of(Scenes.Keys.CastBolt, new Asked("bolt")),
        Key.Of(Scenes.Keys.ReadyWard, new Asked("ward")),
        Key.Of(Scenes.Keys.Prime, new Asked("prime")),
        Key.Of(Scenes.Keys.NextHeld, new Asked("next-item")),
        Key.Of(Scenes.Keys.OffHand, new Asked("lantern")),
    ];

    public void Offer(Actions actions)
    {
        actions.Add(new("strike", "Strike, fire or punch with what is ready in your right hand.", _ => game.BeginStrike())
        {
            Takes = Acting,
            Refuses = _ => game.CanAttemptStrike(),
        });
        actions.Add(new("guard", "Raise or lower your right-hand guard. 'guard' is a tap, 'guard up' holds it until 'guard down'.", asked =>
        {
            if (asked.To == "up") game.SetGuard(true);
            else if (asked.To == "down") game.SetGuard(false);
            else
            {
                game.SetGuard(true);
                game.SetGuard(false);
            }
        })
        {
            On = ActsOn.AChoice,
            Choices = static () => ["up", "down"],
            Takes = "your guard",
        });
        actions.Add(new("bolt", "Cast a left-hand bolt.", _ => game.BeginBolt())
        {
            Takes = Acting,
            Refuses = _ => game.CanBolt(),
        });
        actions.Add(new("ward", "Make a left-hand ward ready, or put it away.", _ => game.ToggleWard())
        {
            Takes = Acting,
            Refuses = _ => game.CanWard(),
        });
        actions.Add(new("prime", "Prime (reload) the rifle in two stages, or pause priming.", _ => game.TogglePrime())
        {
            Takes = Priming,
            Refuses = _ => game.CanPrime(),
        });
        actions.Add(new("next-item", "Switch to the next prop in your right hand (blade, rifle, staff, empty).", _ => game.CycleRight())
        {
            Takes = Changing,
        });
        actions.Add(new("lantern", "Hold or put away the off-hand lantern in your left hand.", _ => game.ToggleLantern())
        {
            Takes = Changing,
        });
        actions.Add(new("equip", "Select a specific prop in your right hand: blade, rifle, staff, or empty.", asked =>
            game.SelectRight(asked.To == "empty" ? null : asked.To))
        {
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = static () => [HoldingGame.Blade, HoldingGame.Rifle, HoldingGame.Staff, "empty"],
            Takes = Changing,
            Refuses = asked => asked.To is not (HoldingGame.Blade or HoldingGame.Rifle or HoldingGame.Staff or "empty")
                ? new(RefusalKind.AgainstTheRules, $"Unknown item '{asked.To}'.")
                : null,
        });
        actions.Add(new("sheathe", "Stow or draw your right hand.", _ => game.ToggleStow())
        {
            Takes = Changing,
        });
        actions.Add(new("hide-hands", "Hide or show the first-person viewmodel.", _ => game.HideView = !game.HideView));
        actions.Add(new("dummy", "Have the near post slowly strike back so guard and ward have a live use. A blow you don't stop pushes you back.", _ => game.ToggleDummy()));
    }

    public IReadOnlyList<DeveloperPage> Pages => pages ??=
    [
        new("hands", "Hands and held items", page =>
        {
            HeldSample right = game.Hands.Sample(ActorHands.Right, game.PlayerDoing);
            HeldSample left = game.Hands.Sample(ActorHands.Left, game.PlayerDoing);
            page.Under("Right hand");
            page.Choice("Held prop", right.Requested ?? "empty",
                new[] { HoldingGame.Blade, HoldingGame.Rifle, HoldingGame.Staff, "empty" }
                    .Select(name => (name, PageLines.Command("words.do", $"equip {name}"))));
            page.Switch("Stowed", right.IsStowed, "words.do sheathe", "words.do sheathe");
            page.Switch("Hide first-person view", game.HideView, "words.do hide-hands", "words.do hide-hands");
            page.Says($"Shown: {right.Shown ?? "empty"} · Phase: {right.Phase} · Lowered: {right.Lowered:0.00} · Support: {right.Support} ({right.SupportShare:0.00})");
            page.Under("Left hand");
            page.Switch("Off-hand lantern", left.Requested == HoldingGame.Lantern, "words.do lantern", "words.do lantern");
            page.Says($"Shown: {left.Shown ?? "empty"} · Phase: {left.Phase} · Yielded: {left.IsYielded}");
            page.Under("Targets and rifle prime");
            page.Switch("Dummy strikes back", game.DummyActive, "words.do dummy", "words.do dummy");
            string lastHit = game.LastHitBy is string by ? $" (last: {by})" : "";
            page.Says(string.Create(CultureInfo.InvariantCulture,
                $"Loaded: {game.RifleLoaded} · Reserve: {game.ReserveRounds} · Progress: {game.ReloadProgress * 100:0}% · Spends: {game.TotalSpends} · Hits: {game.TotalHits}{lastHit}"));
        }),
        new("feel", "Hands & view feel", page =>
        {
            BodyMotion m = game.Motion;
            MotionAmounts a = m.Amounts;
            page.Says("Tune each gait, landing, breath, blow and impact-catch amount independently down to 0. Only this scene opts in; all zero matches before bit-for-bit. Gaze, aim and contact never change.");
            page.Under("Presets & stance trials");
            page.Button("Begin small (default)", "feel.preset gentle", "Gentle starting feel with impact catch at 0.");
            page.Button("All zero (off)", "feel.preset off", "Sets every slider to 0 — identical to before.");
            page.Button("Stronger trial", "feel.preset strong", "Higher amplitudes including brief impact catch.");
            page.Switch("Aim steady", game.Aiming, "feel.aim on", "feel.aim off", "Calms hand and eye motion while aiming without changing gaze.");
            page.Under("Gait & landing");
            page.Slider("Eye bob", "feel.amount eye {value}", a.EyeBob, 0, 1, 0.05);
            page.Slider("Hand walk sway", "feel.amount hand {value}", a.HandSway, 0, 1, 0.05);
            page.Slider("Landing dip", "feel.amount land {value}", a.LandingDip, 0, 1, 0.05);
            page.Slider("Idle breath", "feel.amount breath {value}", a.IdleBreath, 0, 1, 0.05);
            page.Under("Blows & shots");
            page.Slider("View blow jolt", "feel.amount view-blow {value}", a.ViewBlow, 0, 1, 0.05);
            page.Slider("Hand blow jolt", "feel.amount hand-blow {value}", a.HandBlow, 0, 1, 0.05);
            page.Slider("Impact hitstop catch", "feel.amount hitstop {value}", a.HitstopScale, 0, 1, 0.05);
            HandOffset r = m.RightHand;
            HandOffset l = m.LeftHand;
            ViewOffset v = m.ViewOffset;
            string lastCue = m.LastCue is { } c ? $"{c.Outcome} ({c.Hand}, w={c.Weight:0.00})" : "none";
            page.Under("Live readout");
            page.Says(string.Create(CultureInfo.InvariantCulture,
                $"Gait: {m.GaitDistance:0.00} m · Landings: {m.LandingCount} · Cues: {m.CueCount} ({lastCue}) · Rate: {m.HitstopRate:0.00}x"));
            page.Says(string.Create(CultureInfo.InvariantCulture,
                $"Eye: ({v.LocalPosition.X:+0.000;-0.000;0.000}, {v.LocalPosition.Y:+0.000;-0.000;0.000}) roll {v.RollDegrees:+0.00;-0.00;0.00}° · Right: ({r.Position.X:+0.000;-0.000;0.000}, {r.Position.Y:+0.000;-0.000;0.000}) · Left: ({l.Position.X:+0.000;-0.000;0.000}, {l.Position.Y:+0.000;-0.000;0.000})"));
        }),
    ];

    public string Panel
    {
        get
        {
            if (lastSounded == game.Sounded && panel.Length > 0) return panel;
            lastSounded = game.Sounded;
            JsonObject obj = new()
            {
                ["scene"] = "hands",
                ["happened"] = game.Sounded,
                ["events"] = new JsonArray([.. game.Events.Select(static e => (JsonNode)e)]),
            };
            return panel = obj.ToJsonString();
        }
    }

    public void Publish()
    {
        ulong id = 1;

        // 1. Near melee post (and optional sparring arm) + 5 m far ranged post.
        id = DrawPost(id, game.Roster.StandingOf(game.Target).Feet, game.NearPostHitAt, game.NearPostHitCold, game.NearPostHitWay, nearDummy: true);
        id = DrawPost(id, game.Roster.StandingOf(game.FarTarget).Feet, game.FarPostHitAt, game.FarPostHitCold, game.FarPostHitWay, nearDummy: false);

        // 2. Live shots under way in Strikes.Shots (bolts via SpellLook.Flying, rifle bullets as bright streaks).
        // Visually blend from the palm/muzzle onto the true Strikes path; count only shots that actually emit geometry.
        int liveShots = 0;
        foreach (ref readonly RustyWorlds.Actors.Shot shot in game.Strikes.Shots)
        {
            ulong before = id;
            RustyWorlds.Actors.Shot visual = VisualShot(in shot);
            if (shot.Attack.Name == HoldingGame.Bolt)
                id = SpellLook.Flying(world, in visual, id, game.Now);
            else
                id = DrawBullet(id, in visual);
            if (id > before) liveShots++;
        }
        DrawnShots = liveShots;

        // 3. Brief tracer streaks for high-speed impacts and warm/cold impact Flashes.
        foreach (ShotTracer tracer in game.Tracers)
            id = DrawTracer(id, in tracer);

        int drawnFlashes = 0;
        foreach (Flash flash in game.Flashes)
        {
            ulong before = id;
            float along = Math.Clamp((float)((game.Now - flash.Since) / HoldingGame.FlashDuration), 0f, 1f);
            id = flash.Draw(world, id, along);
            if (id > before) drawnFlashes++;
        }
        DrawnFlashes = drawnFlashes;

        // 4. Optional first-person viewmodel adapter (read-only).
        HoldingView.Draw(
            world,
            game.Hands,
            game.PlayerDoing,
            game.ReloadProgress,
            game.HideView,
            out int leftArms,
            game.Now,
            game.MuzzleFlashAt,
            game.DryClickAt,
            game.GuardCaughtAt,
            firstId: Math.Max(id + 16, 200UL),
            rightMotion: game.Motion.RightHand,
            leftMotion: game.Motion.LeftHand);
        DrawnLeftArms = leftArms;

        world.Publish();
    }

    private ulong DrawPost(ulong id, Vector3 feet, double hitAt, bool hitCold, Vector3 hitWay, bool nearDummy)
    {
        double sinceHit = game.Now - hitAt;
        bool flashing = sinceHit is >= 0 and < HoldingGame.PostJoltDuration;
        float jolt = flashing ? MathF.Sin(MathF.PI * (float)(sinceHit / HoldingGame.PostJoltDuration)) : 0f;

        Vector3 push = hitWay with { Y = 0 };
        Quaternion lean = Quaternion.Identity;
        if (jolt > 0f && push.LengthSquared() > 1e-4f)
        {
            Vector3 axis = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, Vector3.Normalize(push)));
            lean = Quaternion.CreateFromAxisAngle(axis, jolt * 0.20f);
        }

        void Part(Vector3 local, Vector3 size, Color color, bool shines = false, Quaternion? extra = null)
        {
            Vector3 at = feet + Vector3.Transform(local, lean);
            Quaternion rot = extra is Quaternion q ? lean * q : lean;
            world.Draw(id++, new Box(at, size, color) { Shines = shines }, rot);
        }

        // Base stays planted; post & target face rock on impact and flash brightly.
        world.Draw(id++, new Box(feet + new Vector3(0, 0.08f, 0), new(0.68f, 0.16f, 0.68f), PostBase), Quaternion.Identity);
        Part(new(0, 0.88f, 0), new(0.24f, 1.66f, 0.24f), PostWood);
        Part(new(0, 1.38f, 0), new(nearDummy ? 0.64f : 0.72f, 0.12f, 0.14f), PostWood);

        Color boardColor = flashing ? (hitCold ? HitCold : HitWarm) : TargetBoard;
        Color bullColor = flashing ? (hitCold ? HitCold : HitWarm) : TargetRing;
        Part(new(0, 1.24f, 0.13f), new(0.46f, 0.56f, 0.05f), boardColor, shines: flashing);
        Part(new(0, 1.24f, 0.165f), new(0.22f, 0.22f, 0.03f), bullColor, shines: flashing);

        // Optional slow sparring arm on the near post when DummyActive is switched on.
        if (nearDummy && game.DummyActive)
        {
            HandState dummy = game.TargetDoing.Of(ActorHands.Right);
            float armPitch = dummy.Is switch
            {
                DoingIs.Warning or DoingIs.Committed => -1.15f * Math.Clamp(dummy.Over, 0f, 1f),
                DoingIs.Strike => 0.75f,
                DoingIs.Recovery => 0.75f * (1f - Math.Clamp(dummy.Over, 0f, 1f)),
                _ => -0.15f,
            };
            Quaternion armRot = Quaternion.CreateFromAxisAngle(Vector3.UnitX, armPitch);
            Vector3 pivot = new(0.32f, 1.36f, 0.06f);
            Vector3 armMid = pivot + Vector3.Transform(new Vector3(0, 0, 0.42f), armRot);
            Vector3 armTip = pivot + Vector3.Transform(new Vector3(0, 0, 0.80f), armRot);
            Part(armMid, new(0.09f, 0.09f, 0.82f), DummyArm, extra: armRot);
            Part(armTip, new(0.13f, 0.13f, 0.14f), dummy.Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike ? DummyTip : TargetRing,
                shines: dummy.Is is DoingIs.Committed or DoingIs.Strike, extra: armRot);
        }
        return id;
    }

    private RustyWorlds.Actors.Shot VisualShot(in RustyWorlds.Actors.Shot shot)
    {
        float joinOver = shot.Attack.Name == HoldingGame.RifleShot ? 4.6f : 2.0f;
        Vector3 trueStart = shot.At - shot.Way * shot.Gone;
        Vector3 offset = game.VisualOriginOf(in shot) - trueStart;
        if (offset.LengthSquared() < 1e-6f) return shot;

        float Weight(float gone)
        {
            float t = Math.Clamp(1f - gone / joinOver, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        Vector3 drawnAt = shot.At + offset * Weight(shot.Gone);
        float prevGone = MathF.Max(0f, shot.Gone - 0.15f);
        Vector3 prevAt = (trueStart + shot.Way * prevGone) + offset * Weight(prevGone);
        Vector3 tangent = drawnAt - prevAt;
        Vector3 way = tangent.LengthSquared() > 1e-6f ? Vector3.Normalize(tangent) : shot.Way;
        return shot with { At = drawnAt, Way = way };
    }

    private ulong DrawBullet(ulong id, in RustyWorlds.Actors.Shot shot)
    {
        float len = MathF.Min(0.85f, MathF.Max(0.28f, shot.Gone));
        Quaternion rot = RingLook.Along(shot.Way with { Z = -shot.Way.Z });
        world.Draw(id++, new Box(shot.At - shot.Way * (len * 0.5f), new(0.045f, 0.045f, len), BulletBright) { Shines = true }, rot);
        return id;
    }

    private ulong DrawTracer(ulong id, in ShotTracer tracer)
    {
        float fade = 1f - Math.Clamp((float)((game.Now - tracer.Since) / HoldingGame.TracerDuration), 0f, 1f);
        if (fade <= 0.05f) return id;
        Vector3 span = tracer.To - tracer.From;
        float len = span.Length();
        if (len < 0.05f) return id;
        Vector3 way = span / len;
        float thick = (tracer.Cold ? 0.05f : 0.032f) * fade;
        Quaternion rot = RingLook.Along(way with { Z = -way.Z });
        world.Draw(id++, new Box((tracer.From + tracer.To) * 0.5f, new(thick, thick, len), tracer.Cold ? BoltStreak : BulletBright) { Shines = true }, rot);
        return id;
    }

    public string Notice(Func<InputAction, string, string> key)
    {
        HeldSample right = game.Hands.Sample(ActorHands.Right, game.PlayerDoing);
        HeldSample left = game.Hands.Sample(ActorHands.Left, game.PlayerDoing);
        string shown = right.Shown ?? "empty";
        string req = right.Requested ?? "empty";
        string prime = game.Hands.IsWorking ? $" · priming {game.ReloadProgress * 100:0}%"
            : game.ReloadPaused ? $" · prime paused {game.ReloadProgress * 100:0}%"
            : right.Shown == HoldingGame.Rifle ? (game.RifleLoaded ? " · loaded" : " · empty, F loads it") : "";
        bool wardReady = game.PlayerDoing.Of(ActorHands.Left).Ready is not null;
        string leftText = wardReady ? " · Left: ward up"
            : left.Shown is not null ? $" · Left: {left.Shown} ({left.Phase})" : "";
        string status = game.StatusLine is string line && game.Now - game.StatusAt < HoldingGame.NoticeDuration
            ? $"\n{line}" : "";
        return $"Right: {shown}" + (shown != req ? $" -> {req}" : "") + $" ({right.Phase}{prime})" + leftText + status;
    }

    public string Help(Func<InputAction, string, string> key) => string.Concat(
        key(Scenes.Keys.Strike, " uses what is in your right hand (swing, fire, or punch). "),
        key(Scenes.Keys.Guard, " guards while you hold it. "),
        key(Scenes.Keys.NextHeld, " switches right-hand item (blade, rifle, staff, empty). "),
        key(Scenes.Keys.Prime, " primes or pauses the rifle reload. "),
        key(Scenes.Keys.CastBolt, " casts a left-hand bolt. "),
        key(Scenes.Keys.ReadyWard, " readies or puts away a left-hand ward. "),
        key(Scenes.Keys.OffHand, " holds or puts away the off-hand lantern.")).Trim();

    public JsonObject? Observe()
    {
        HeldSample right = game.Hands.Sample(ActorHands.Right, game.PlayerDoing);
        HeldSample left = game.Hands.Sample(ActorHands.Left, game.PlayerDoing);
        int spriteFrame = HeldTimeline.SpriteFrame(game.PlayerDoing, ActorHands.Right, frameCount: 5, contactFrame: 2);
        return new JsonObject
        {
            ["right"] = new JsonObject
            {
                ["requested"] = right.Requested ?? "empty",
                ["shown"] = right.Shown ?? "empty",
                ["ready"] = right.Ready ?? "none",
                ["phase"] = right.Phase.ToString(),
                ["lowered"] = Math.Round(right.Lowered, 4),
                ["regrip"] = Math.Round(right.Regrip, 4),
                ["visible"] = right.Visible,
                ["stowed"] = right.IsStowed,
                ["support"] = right.Support.ToString(),
                ["supportShare"] = Math.Round(right.SupportShare, 4),
                ["doing"] = game.PlayerDoing.Of(ActorHands.Right).Is.ToString(),
                ["spriteFrame"] = spriteFrame,
            },
            ["left"] = new JsonObject
            {
                ["requested"] = left.Requested ?? "empty",
                ["shown"] = left.Shown ?? "empty",
                ["phase"] = left.Phase.ToString(),
                ["yielded"] = left.IsYielded,
                ["doing"] = game.PlayerDoing.Of(ActorHands.Left).Is.ToString(),
                ["readySpell"] = game.PlayerDoing.Of(ActorHands.Left).Ready?.Name ?? "none",
            },
            ["rifle"] = new JsonObject
            {
                ["loaded"] = game.RifleLoaded,
                ["reserve"] = game.ReserveRounds,
                ["reloadProgress"] = Math.Round(game.ReloadProgress, 4),
                ["reloadPaused"] = game.ReloadPaused,
                ["spends"] = game.TotalSpends,
            },
            ["hits"] = game.TotalHits,
            ["lastHitBy"] = game.LastHitBy ?? "",
            ["status"] = game.StatusLine ?? "",
            ["shotsInFlight"] = game.Strikes.Shots.Length,
            ["drawnShots"] = DrawnShots,
            ["drawnFlashes"] = DrawnFlashes,
            ["swaps"] = game.Swaps,
            ["dummyActive"] = game.DummyActive,
            ["lastContactAt"] = Math.Round(game.LastContactAt, 4),
            ["hideView"] = game.HideView,
            ["motion"] = new JsonObject
            {
                ["gaitDistance"] = Math.Round(game.Motion.GaitDistance, 4),
                ["landingCount"] = game.Motion.LandingCount,
                ["cueCount"] = game.Motion.CueCount,
                ["lastOutcome"] = game.Motion.LastCue?.Outcome.ToString() ?? "none",
                ["lastHand"] = game.Motion.LastCue?.Hand.ToString() ?? "None",
                ["hitstopRate"] = Math.Round(game.Motion.HitstopRate, 3),
                ["eyeOffsetY"] = Math.Round(game.Motion.ViewOffset.LocalPosition.Y, 4),
                ["rightHandX"] = Math.Round(game.Motion.RightHand.Position.X, 4),
                ["rightHandY"] = Math.Round(game.Motion.RightHand.Position.Y, 4),
                ["leftHandX"] = Math.Round(game.Motion.LeftHand.Position.X, 4),
                ["leftHandY"] = Math.Round(game.Motion.LeftHand.Position.Y, 4),
            },
        };
    }

    public Func<Making, IScene> Kept() => From(Written()!);

    public string? Written() => JsonSerializer.Serialize(game.Save(), AsJson.Whole);

    public void About(List<Thing> things)
    {
        things.Add(new Thing("post", ThingKind.Someone, game.Roster.StandingOf(game.Target).Feet, new(.3f, 1.75f)));
        things.Add(new Thing("far-post", ThingKind.Someone, game.Roster.StandingOf(game.FarTarget).Feet, new(.3f, 1.75f)));
    }

    public string Everything() => string.Create(CultureInfo.InvariantCulture,
        $"right={game.Hands.RequestedOf(ActorHands.Right) ?? "empty"}/{game.Hands.ShownOf(ActorHands.Right) ?? "empty"}/{game.Hands.ReadyOf(ActorHands.Right) ?? "none"} " +
        $"left={game.Hands.RequestedOf(ActorHands.Left) ?? "empty"}/{game.Hands.ShownOf(ActorHands.Left) ?? "empty"} " +
        $"loaded={game.RifleLoaded} reserve={game.ReserveRounds} spends={game.TotalSpends} hits={game.TotalHits} swaps={game.Swaps} hide={game.HideView} dummy={game.DummyActive}");

    public void Dispose() => world.Dispose();
}
