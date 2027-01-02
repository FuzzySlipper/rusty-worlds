using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Yard;

/// <summary>What a save keeps of the yard / road scene.</summary>
internal sealed record YardSceneSave(
    YardFightSave Fight,
    bool Overhead,
    Vector3 Looking,
    long Happened,
    IReadOnlyList<Happening> Happenings);

/// <summary>
/// Minds 4 trial scene:
/// <list type="bullet">
/// <item><c>yard</c> (<see cref="YardScenario.Raiders"/>): four raiders (leader, archer, two melee) in a farmyard with barn, cart, well, and gate.</item>
/// <item><c>road</c> (<see cref="YardScenario.Wolves"/>): three wolves on a dark night road with a companion fighting beside you.</item>
/// </list>
/// Press <c>V</c> (<c>yard-view</c>) to toggle the overhead tactical view showing every fighter's <see cref="GroupPart"/>,
/// melee circle / waiting ring place, and active turn holder.
/// </summary>
internal sealed class YardScene : IScene
{
    private const string Strikes = "strike", Guards = "guard", ViewAction = "yard-view";
    private const string PreferFrontAction = "prefer-front", TacticalAction = "tactical", GateAction = "yard-gate", ScenarioAction = "scenario";
    private const string YourBlow = "your blow", YourGuard = "your guard";

    private readonly Making making;
    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly YardGateCells gateCells = new();
    private readonly List<IDisposable> scenarioOwned = [];
    private DaySky? sky;
    private bool isSeen;
    private WalkGrid grid = null!;
    private YardLook look = null!;
    private readonly Happenings happenings = new(kept: 50);
    private readonly CharacterObstacle[] obstacles = new CharacterObstacle[8];
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private bool flown;

    // Shared deep base slab so BoxWorld keeps one SpatialSession alive even when switching between Raiders and Wolves.
    private static readonly Box[] BaseFloor = [new(new(0, -1.05f, 0), new(60, 1.0f, 60), new Color(.14f, .16f, .12f, 1)) { IsHidden = true }];

    internal YardScene(Making making, YardScenario scenario = YardScenario.Raiders, YardSceneSave? saved = null)
    {
        this.making = making;
        world = making.World(BaseFloor, dark: true);
        bodies = new Bodies(making.Engine, world, MoveTable.Read());
        Ground = new WalkGround(new Barriers(making.Engine.Spatial, world.Session));
        YardScenario active = saved?.Fight.Scenario ?? scenario;
        BuildScenario(active, saved?.Fight);

        if (saved is not null)
        {
            Overhead = saved.Overhead;
            looking = saved.Looking;
            happenings.Restore(saved.Happened, saved.Happenings);
            PlayerFeet = saved.Fight.PlayerFeet;
            PlayerYawDegrees = Facing.Yaw(saved.Looking, 0f) * 180f / MathF.PI;
        }
        else
        {
            PlayerFeet = active == YardScenario.Raiders ? YardMap.PlayerStart : YardMap.RoadPlayerStart;
            PlayerYawDegrees = 0f;
        }

        making.Play.Takes(YourBlow, () => Fight.PlayerSwinging, canAct: true);
        making.Play.Takes(YourGuard, () => Fight.PlayerGuardActive, canAct: true);
    }

    internal YardFight Fight { get; private set; } = null!;

    /// <summary>Whether the <c>V</c> overhead tactical view is active.</summary>
    internal bool Overhead { get; set; }

    public CameraPose? OverheadCamera => Overhead
        ? (Fight.Scenario == YardScenario.Raiders ? YardMap.FarmyardOverhead : YardMap.RoadOverhead)
        : null;

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; private set; } = null!;
    public WalkGrid Grid => grid;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public string Place => Scenes.Keys.Yard;
    public bool Keeps(string underWay) => underWay is YourBlow or YourGuard;

    public bool Back()
    {
        if (!Overhead) return false;
        Overhead = false;
        return true;
    }

    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            int count = 0;
            if (Fight.Scenario == YardScenario.Raiders && !Fight.GateOpen)
                obstacles[count++] = YardMap.ShutGateObstacle;
            for (int i = 0; i < Fight.Fighters.Count && count < obstacles.Length; i++)
            {
                YardFighter f = Fight.Fighters[i];
                if (!f.Alive || f.Bout == YardBout.Escaped) continue;
                float r = f.Spec.BodyRadius * .75f;
                obstacles[count++] = new CharacterObstacle(
                    f.NumericId,
                    new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One),
                    f.Feet - new Vector3(r, 0f, r),
                    f.Feet + new Vector3(r, f.Spec.BodyHeight, r),
                    true,
                    Vector3.Zero,
                    Vector3.Zero);
            }
            return obstacles.AsMemory(0, count);
        }
    }

    public IEnumerable<IOverlay> Overlays(IEngineContext engine) => [new GridOverlay(() => Grid, Ground.Barriers)];

    public void Look(Vector3 forward) => looking = forward;
    public void IsSeen(bool seen)
    {
        isSeen = seen;
        sky?.IsSeen(seen);
    }
    public void SeenFrom(Vector3? eyes) => (seenFrom, flown) = (eyes, eyes is not null);

    public void Step(float seconds, Vector3 playerFeet)
    {
        Fight.Step(seconds, playerFeet, looking);
        grid.Update();
    }

    public IReadOnlyList<Key> Keys { get; } =
    [
        Key.Of(Scenes.Keys.Strike, new Asked(Strikes)),
        Key.Of(Scenes.Keys.Guard, PlayerKey.While(new Asked(Guards, "up"), new Asked(Guards, "down"))),
        Key.Of(Scenes.Keys.YardView, new Asked(ViewAction)),
    ];

    public void Offer(Actions actions)
    {
        actions.Add(new(Strikes, "Strikes with your sword ahead of you. Yielded foes are spared unless aimed directly at them.", _ => Fight.YouStrike(looking))
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => Fight.Find(thing.Id) is { Alive: true },
            Takes = YourBlow,
            Refuses = _ => Fight.PlayerSwinging ? new(RefusalKind.NotReady, "You are still at your last blow.") : null,
        });
        actions.Add(new(Guards, "Raises or lowers your guard. 'guard up' holds it until 'guard down'.", asked =>
        {
            if (asked.To is null) Fight.YouGuard(false, tap: true);
            else Fight.YouGuard(asked.To == "up");
        })
        { On = ActsOn.AChoice, Choices = static () => ["up", "down"], Takes = YourGuard });
        actions.Add(new(ViewAction, "Switches the overhead view showing each fighter's group part, melee circle place, and active turn.", _ => Overhead = !Overhead) { WhileHeld = true });
        actions.Add(new(PreferFrontAction, "Switches MeleeCircle PreferInFront (#13006) on or off.", asked =>
        {
            bool next = asked.To switch { "on" => true, "off" => false, _ => !Fight.PreferInFront };
            Fight.SetPreferInFront(next);
        })
        { On = ActsOn.AChoice, Choices = static () => ["on", "off"] });
        actions.Add(new(TacticalAction, "Switches raider group coordination between Adventurous (flank) and Tactical (flank, cover, fetch help).", asked =>
        {
            bool next = asked.To switch { "on" => true, "off" => false, _ => !Fight.Tactical };
            Fight.SetTactical(next);
        })
        { On = ActsOn.AChoice, Choices = static () => ["on", "off"] });
        actions.Add(new(GateAction, "Opens or shuts the farmyard gate behind you.", asked =>
        {
            bool next = asked.To switch { "open" => true, "shut" => false, _ => !Fight.GateOpen };
            Fight.SetGateOpen(next);
        })
        { On = ActsOn.AChoice, Choices = static () => ["open", "shut"] });
        actions.Add(new(ScenarioAction, "Switches between the four raiders in the farmyard ('raiders') and the three wolves with a companion on the night road ('wolves').", asked =>
        {
            YardScenario target = asked.To switch
            {
                "wolves" or "road" => YardScenario.Wolves,
                "raiders" or "yard" => YardScenario.Raiders,
                _ => Fight.Scenario == YardScenario.Raiders ? YardScenario.Wolves : YardScenario.Raiders,
            };
            SwitchScenario(target);
        })
        { On = ActsOn.AChoice, Choices = static () => ["raiders", "wolves"] });
    }

    public IReadOnlyList<DeveloperPage> Pages => pages ??=
    [
        new("yard", "The yard & road", page =>
        {
            page.Under("Scenario");
            page.Choice("Active scenario", Fight.Scenario == YardScenario.Raiders ? "Farmyard (4 raiders)" : "Night road (3 wolves + companion)",
            [
                ("Farmyard (4 raiders)", "words.do \"scenario raiders\""),
                ("Night road (3 wolves + companion)", "words.do \"scenario wolves\""),
            ]);
            page.Under("Debug view & rules");
            page.Switch("Overhead V view (parts, places, turns)", Overhead, $"words.do {ViewAction}", $"words.do {ViewAction}", "Red=Presses, Gold=Next, Magenta=Flanks, Green=Shoots, Cyan=Covers, Crown=Active Turn.");
            page.Switch("PreferInFront melee slots (#13006)", Fight.PreferInFront, $"words.do \"{PreferFrontAction} on\"", $"words.do \"{PreferFrontAction} off\"");
            if (Fight.Scenario == YardScenario.Raiders)
            {
                page.Switch("Tactical raiders (cover & fetch help)", Fight.Tactical, $"words.do \"{TacticalAction} on\"", $"words.do \"{TacticalAction} off\"");
                page.Switch("Farmyard gate open", Fight.GateOpen, $"words.do \"{GateAction} open\"", $"words.do \"{GateAction} shut\"");
            }
            page.Under("Fighters");
            foreach (YardFighter f in Fight.Fighters)
            {
                string part = f.IsCompanion ? "Companion" : $"{Fight.PartOf(f)}";
                string place = f.LastPlace.Kind.ToString();
                string turn = f.HoldsActiveTurn ? " [TURN]" : "";
                page.Says($"{f.Name}: {part} · {place}{turn} · {f.Heart.Is} ({f.Heart.Sum.Number:0}) · {f.Bout} · hp {f.Health:0}/{f.Spec.MaxHealth:0}");
            }
        }),
    ];
    private DeveloperPage[]? pages;

    public string Notice(Func<InputAction, string, string> key)
    {
        string heading = Fight.Scenario == YardScenario.Raiders
            ? $"Farmyard: 4 raiders · gate {(Fight.GateOpen ? "open" : "shut")} · {(Fight.Tactical ? "tactical" : "adventurous")} · front-slots {(Fight.PreferInFront ? "on" : "off")}."
            : $"Night road: 3 wolves & companion · front-slots {(Fight.PreferInFront ? "on" : "off")}.";

        if (!Overhead)
        {
            string lastCallout = Fight.Callouts.Count > 0 ? $"\n{Fight.Callouts[^1].Line}" : "";
            return $"{heading} You: {Fight.PlayerHealth:0} hp.{lastCallout}";
        }

        // Overhead V view readout: parts, places, turns, and color key.
        IEnumerable<string> summary = Fight.Fighters.Select(f =>
        {
            string part = f.IsCompanion ? "Companion" : !f.Alive ? "Down" : f.Bout == YardBout.Yields ? "Yields" : f.Bout == YardBout.Runs ? "Runs" : $"{Fight.PartOf(f)}";
            string place = f.IsCompanion || !f.Alive ? "" : $"/{f.LastPlace.Kind}";
            string turn = f.HoldsActiveTurn ? "*TURN*" : "";
            return $"{f.Name}:{part}{place}{turn}";
        });
        return $"{heading}\n[V OVERHEAD] {string.Join(" | ", summary)}";
    }

    public string Help(Func<InputAction, string, string> key) =>
        $"{key(Scenes.Keys.Strike, " strikes. ")}{key(Scenes.Keys.Guard, " guards while you hold it. ")}{key(Scenes.Keys.YardView, Overhead ? " returns to first person." : " shows parts, places and turns from above.")}".Trim();

    public void Publish()
    {
        Vector3 eye = seenFrom ?? (OverheadCamera?.Position ?? (Fight.PlayerFeet + Vector3.UnitY * 1.62f));
        look.Draw(eye, Overhead, flown);
        world.Publish();
    }

    public void Dispose()
    {
        ClearScenarioOwned();
        world.Dispose();
    }

    public Func<Making, IScene> Kept() => From(Written());
    public string Written() => JsonSerializer.Serialize(new YardSceneSave(Fight.Save(), Overhead, looking, happenings.Count, [.. happenings.Last]), AsJson.Whole);

    internal static Func<Making, IScene> From(string text)
    {
        YardSceneSave saved = JsonSerializer.Deserialize<YardSceneSave>(text, AsJson.Whole)
            ?? throw new JsonException("The yard save was empty.");
        return making => new YardScene(making, saved.Fight.Scenario, saved);
    }

    public long Happened => happenings.Count;
    public void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);

    public string Say(Happening known) => known.What switch
    {
        "callout" => Fight.Callouts.LastOrDefault(c => c.SpeakerName == known.By).Line ?? $"{known.By} calls out.",
        "arrow-wide" => $"An arrow from {known.By} whistles past your ear and misses.",
        "arrow-loosed" => $"{known.By} looses an arrow.",
        "arrow-hits" => $"An arrow from {known.By} hits you.",
        "draws-back" => $"{known.By} draws back to strike {known.Who}.",
        "hits-player" => $"{known.By} hits you.",
        "player-guards" => $"Your guard turns aside {known.By}'s blow.",
        "wavers" => $"{known.Who} wavers.",
        "breaks" => $"{known.Who} loses heart.",
        "runs" => $"{known.Who} breaks and runs.",
        "yields" => $"{known.Who} throws down his weapon and yields.",
        "fell" => $"{known.Who} goes down.",
        "hit" => $"{known.By} wounds {known.Who}.",
        "escaped-gate" => $"{known.Who} gets out through the gate.",
        "fled-to-wood" => $"{known.Who} flees to the edge of the wood.",
        "gate-opened" => "The farmyard gate swings open.",
        "gate-shut" => "The farmyard gate is barred shut.",
        "companion-strike" => $"{known.By} strikes at {known.Who}.",
        _ => $"{known.By ?? "someone"}: {known.What}.",
    };

    public void About(List<Thing> things)
    {
        foreach (YardFighter f in Fight.Fighters)
            if (f.Alive && f.Bout != YardBout.Escaped)
                things.Add(new Thing(f.Name, ThingKind.Someone, f.Feet, new BodySize(f.Spec.BodyRadius, f.Spec.BodyHeight)));
        if (Fight.Scenario == YardScenario.Raiders)
        {
            things.Add(new Thing("well", ThingKind.Something, YardMap.WellCenter, new(.8f, 2.2f)));
            things.Add(new Thing("cart", ThingKind.Something, YardMap.CartCenter, new(1.2f, 1.5f)));
            things.Add(new Thing("gate", ThingKind.Something, YardMap.GateCenter, new(1.6f, 2.4f)));
        }
    }

    public void Describe(string id, List<Fact> facts)
    {
        if (Fight.Find(id) is not YardFighter f) return;
        string part = f.IsCompanion ? "companion" : Fight.PartOf(f).ToString().ToLowerInvariant();
        facts.Add(new Fact("part", part, $"group part: {part}"));
        facts.Add(new Fact("heart", f.Heart.Is.ToString(), $"heart: {f.Heart.Is} ({f.Heart.Sum.Number:0})"));
        facts.Add(new Fact("bout", f.Bout.ToString(), $"bout: {f.Bout}"));
        facts.Add(new Fact("place", f.LastPlace.Kind.ToString(), $"place: {f.LastPlace.Kind}"));
    }

    public JsonObject Observe() => new()
    {
        ["scenario"] = Fight.Scenario.ToString().ToLowerInvariant(),
        ["overhead"] = Overhead,
        ["gateOpen"] = Fight.GateOpen,
        ["preferInFront"] = Fight.PreferInFront,
        ["tactical"] = Fight.Tactical,
        ["clock"] = Math.Round(Fight.Clock, 3),
        ["leaderFallPaused"] = Fight.EnemyGroup.IsLeaderFallPaused,
        ["shotsFired"] = Fight.ShotsFired,
        ["firstArrowsMissed"] = Fight.FirstArrowsMissed,
        ["turnHandoffs"] = Fight.TurnHandoffs,
        ["playerHealth"] = Math.Round(Fight.PlayerHealth, 1),
        ["playerHitsDealt"] = Fight.PlayerHitsDealt,
        ["companionHitsDealt"] = Fight.CompanionHitsDealt,
        ["callouts"] = new JsonArray([.. Fight.Callouts.Select(c => (JsonNode)new JsonObject
        {
            ["speaker"] = c.SpeakerName,
            ["kind"] = c.Kind.ToString(),
            ["line"] = c.Line,
        })]),
        ["fighters"] = new JsonArray([.. Fight.Fighters.Select(f => (JsonNode)new JsonObject
        {
            ["name"] = f.Name,
            ["alive"] = f.Alive,
            ["health"] = Math.Round(f.Health, 1),
            ["knowsPlayer"] = f.KnowsPlayer,
            ["part"] = f.IsCompanion ? "Companion" : Fight.PartOf(f).ToString(),
            ["place"] = f.LastPlace.Kind.ToString(),
            ["placeTarget"] = f.LastPlaceTargetId,
            ["holdsTurn"] = f.HoldsActiveTurn,
            ["heart"] = f.Heart.Is.ToString(),
            ["heartValue"] = Math.Round(f.Heart.Sum.Number, 1),
            ["bout"] = f.Bout.ToString(),
            ["yielded"] = Fight.Yields.Has(f.ActorId),
            ["choice"] = f.CurrentChoice,
            ["feet"] = new JsonArray(Math.Round(f.Feet.X, 2), Math.Round(f.Feet.Y, 2), Math.Round(f.Feet.Z, 2)),
        })]),
    };

    public string Everything() => string.Create(CultureInfo.InvariantCulture,
        $"{Fight.Scenario} {Overhead} {Fight.GateOpen} {Fight.PreferInFront} {Fight.Tactical} {Fight.Clock:R} {Fight.PlayerHealth:R} {Fight.ShotsFired} {Fight.TurnHandoffs} {string.Join('|', Fight.Fighters.Select(f => $"{f.Name}:{f.Health:R}:{f.Feet}:{f.Yaw:R}:{Fight.PartOf(f)}:{f.LastPlace.Kind}:{f.Heart.Is}:{f.Bout}:{f.ActionState}"))}");

    private void SwitchScenario(YardScenario scenario)
    {
        if (Fight.Scenario == scenario) return;
        BuildScenario(scenario, saved: null);
    }

    private void ClearScenarioOwned()
    {
        sky?.IsSeen(false);
        sky = null;
        for (int i = scenarioOwned.Count - 1; i >= 0; i--)
            scenarioOwned[i].Dispose();
        scenarioOwned.Clear();
    }

    private void BuildScenario(YardScenario scenario, YardFightSave? saved)
    {
        ClearScenarioOwned();

        if (scenario == YardScenario.Raiders)
        {
            scenarioOwned.Add(world.Add(YardMap.FarmyardBoxes));
            sky = new DaySky(making.Engine);
            scenarioOwned.Add(sky);
            if (isSeen) sky.IsSeen(true);
            gateCells.Shut = !(saved?.GateOpen ?? false);
        }
        else
        {
            scenarioOwned.Add(world.Add(YardMap.RoadBoxes));
            // Dark moonlit road at night with cool moonlight + warm companion lantern light.
            scenarioOwned.Add(making.Engine.Graphics.CreateLight(new LightRequest(
                BoxWorld.NextLight(),
                false,
                0,
                new LightDescriptor(LightKind.Directional, new Vector3(.58f, .68f, .92f), .95f, true, Vector3.Zero, Vector3.Normalize(new Vector3(.3f, -1f, .25f)), false, 0, 0, 0, 0, LightShadowIntent.Disabled))));
            scenarioOwned.Add(making.Engine.Graphics.CreateLight(new LightRequest(
                BoxWorld.NextLight(),
                false,
                0,
                LightDescriptor.Hemisphere(new Vector3(.24f, .30f, .44f), new Vector3(.08f, .10f, .12f), .85f))));
            scenarioOwned.Add(making.Engine.Graphics.CreateLight(new LightRequest(
                BoxWorld.NextLight(),
                false,
                0,
                new LightDescriptor(LightKind.Point, new Vector3(1.0f, .82f, .52f), 11f, true, new Vector3(1.4f, 1.9f, 6.2f), Vector3.Zero, true, 16f, 2f, 0, 0, LightShadowIntent.Disabled))));
            gateCells.Shut = false;
        }

        grid = scenario == YardScenario.Raiders ? world.WaysOf(1, .5f, gateCells) : world.WaysOf(1, .5f);
        if (scenario == YardScenario.Raiders)
            grid.Derive(new(-13f, -1f, -12f), new(13f, 3f, 18f));
        else
            grid.Derive(new(-15f, -1f, -18f), new(15f, 3f, 16f));

        Fight = new YardFight(Ground, grid, scenario == YardScenario.Raiders ? gateCells : null, scenario, saved: saved)
        {
            OnHappening = (what, who, by, hurts) =>
                happenings.Add(new Happening(0, Fight.Clock, what) { Who = who, By = by, Hurts = hurts }),
        };
        look = new YardLook(Fight, world, bodies);
    }
}
