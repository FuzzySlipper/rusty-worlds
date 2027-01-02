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
/// Minds 4 &amp; Minds 5 trial scene:
/// <list type="bullet">
/// <item><c>yard</c> (<see cref="YardScenario.Raiders"/>): four raiders (leader, archer, two melee) in a farmyard with barn, cart, well, and gate.</item>
/// <item><c>road</c> (<see cref="YardScenario.Wolves"/>): three wolves on a dark night road with a companion fighting beside you.</item>
/// <item><c>hill</c> (<see cref="YardScenario.Watch"/>): the same four raiders against four of the village watch, watched from the north hill overlook or counted far away.</item>
/// </list>
/// Press <c>V</c> (<c>yard-view</c>) to toggle the overhead tactical view and <c>F</c> (<c>rest</c>) to let time pass off-screen.
/// </summary>
internal sealed class YardScene : IScene
{
    private const string Strikes = "strike", Guards = "guard", ViewAction = "yard-view", RestAction = "rest";
    private const string PreferFrontAction = "prefer-front", TacticalAction = "tactical", GateAction = "yard-gate", ScenarioAction = "scenario", AwayAction = "away";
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
    private readonly CharacterObstacle[] obstacles = new CharacterObstacle[12];
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private bool flown;
    private string? came;
    private Action<Vector3, float>? movePlayer;

    // Shared deep base slab so BoxWorld keeps one SpatialSession alive across all three scenarios and north hill walk-off.
    private static readonly Box[] BaseFloor = [new(new(0, -1.05f, -14f), new(90, 1.0f, 110), new Color(.14f, .16f, .12f, 1)) { IsHidden = true }];

    internal YardScene(Making making, YardScenario scenario = YardScenario.Raiders, YardSceneSave? saved = null, ulong seed = 1)
    {
        this.making = making;
        world = making.World(BaseFloor, dark: true);
        bodies = new Bodies(making.Engine, world, MoveTable.Read());
        Ground = new WalkGround(new Barriers(making.Engine.Spatial, world.Session));
        YardScenario active = saved?.Fight.Scenario ?? scenario;
        BuildScenario(active, saved?.Fight, seed);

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
            PlayerFeet = active switch
            {
                YardScenario.Watch => YardMap.HillPlayerStart,
                YardScenario.Wolves => YardMap.RoadPlayerStart,
                _ => YardMap.PlayerStart,
            };
            PlayerYawDegrees = active == YardScenario.Watch ? YardMap.HillPlayerYawDegrees : 0f;
            looking = active == YardScenario.Watch ? Vector3.UnitZ : -Vector3.UnitZ;
        }

        making.Play.Takes(YourBlow, () => Fight.PlayerSwinging, canAct: true);
        making.Play.Takes(YourGuard, () => Fight.PlayerGuardActive, canAct: true);
    }

    internal YardFight Fight { get; private set; } = null!;

    /// <summary>Whether the <c>V</c> overhead tactical view is active.</summary>
    internal bool Overhead { get; set; }

    public CameraPose? OverheadCamera => Overhead
        ? (Fight.Scenario == YardScenario.Wolves ? YardMap.RoadOverhead : YardMap.FarmyardOverhead)
        : null;

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; private set; } = null!;
    public WalkGrid Grid => grid;
    public Vector3 PlayerFeet { get; private set; }
    public float PlayerYawDegrees { get; private set; }
    public string Place => Scenes.Keys.Yard;
    public bool Keeps(string underWay) => underWay is YourBlow or YourGuard;
    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) => movePlayer = to;

    public SceneVitals Vitals => new(
        Health: Math.Round(Math.Clamp(Fight.PlayerHealth, 0f, YardFight.PlayerMaxHealth), 1),
        MaxHealth: YardFight.PlayerMaxHealth,
        Effects: Fight.PlayerGuardActive
            ? [new("guarding", "Guarding", "buff", Tooltip: "Weapon raised to deflect incoming blows.")]
            : null);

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
            if (Fight.Scenario is YardScenario.Raiders or YardScenario.Watch && !Fight.GateOpen)
                obstacles[count++] = YardMap.ShutGateObstacle;
            if (!(Fight.Scenario == YardScenario.Watch && Fight.IsFar))
            {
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
        Key.Of(Scenes.Keys.Rest, new Asked(RestAction)),
    ];

    public string? CameOf(string action) =>
        action is ViewAction or PreferFrontAction or TacticalAction or GateAction or AwayAction or ScenarioAction ? came : null;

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
            Fight.YouGuard(true);
            if (asked.To != "up") Fight.YouGuard(false);
        })
        { On = ActsOn.AChoice, Choices = static () => ["up", "down"], Takes = YourGuard });
        actions.Add(new(ViewAction, "Switches the overhead view showing each fighter's group part, melee circle place, and active turn.", _ =>
        {
            Overhead = !Overhead;
            came = Overhead ? "Switched to the overhead tactical view." : "Returned to first-person view.";
        }) { WhileHeld = true });
        actions.Add(new(RestAction, "Lets time pass at once (default 1 minute, or 'rest 60' for an hour) while the yard fight goes on far away.", asked =>
        {
            double minutes = asked.Much ?? 1.0;
            Fight.Rest(minutes * 60.0);
        })
        { Much = new("minutes", 1, 120) });
        actions.Add(new(PreferFrontAction, "Switches MeleeCircle PreferInFront (#13006) on or off.", asked =>
        {
            bool was = Fight.PreferInFront;
            bool next = asked.To switch { "on" => true, "off" => false, _ => !was };
            Fight.SetPreferInFront(next);
            came = was == next
                ? (next ? "PreferInFront melee slots are already on." : "PreferInFront melee slots are already off.")
                : (next ? "PreferInFront melee slots turned on." : "PreferInFront melee slots turned off.");
        })
        { On = ActsOn.AChoice, Choices = static () => ["on", "off"] });
        actions.Add(new(TacticalAction, "Switches raider group coordination between Adventurous (flank) and Tactical (flank, cover, fetch help).", asked =>
        {
            bool was = Fight.Tactical;
            bool next = asked.To switch { "on" => true, "off" => false, _ => !was };
            Fight.SetTactical(next);
            came = was == next
                ? (next ? "Raider coordination is already tactical." : "Raider coordination is already adventurous.")
                : (next ? "Raider coordination switched to tactical." : "Raider coordination switched to adventurous.");
        })
        { On = ActsOn.AChoice, Choices = static () => ["on", "off"] });
        actions.Add(new(GateAction, "Opens or shuts the farmyard gate behind you.", asked =>
        {
            bool was = Fight.GateOpen;
            bool next = asked.To switch { "open" => true, "shut" => false, _ => !was };
            Fight.SetGateOpen(next);
            came = Fight.Scenario == YardScenario.Wolves
                ? (was == next
                    ? $"The farmyard gate setting is already {(next ? "open" : "shut")} (there is no gate on the road)."
                    : $"The farmyard gate setting is now {(next ? "open" : "shut")} (there is no gate on the road).")
                : (was == next
                    ? (next ? "The farmyard gate is already open." : "The farmyard gate is already shut.")
                    : (next ? "The farmyard gate swings open." : "The farmyard gate is barred shut."));
        })
        { On = ActsOn.AChoice, Choices = static () => ["open", "shut"] });
        actions.Add(new(AwayAction, "Steps away past the near/far border ('far') or returns to the hill overlook ('near').", asked =>
        {
            bool was = Fight.ForceFar;
            bool next = asked.To switch { "far" or "leave" => true, "near" or "return" => false, _ => !was };
            Fight.SetForceFar(next);
            came = Fight.Scenario != YardScenario.Watch
                ? (was == next
                    ? $"Far overlook mode is already {(next ? "far" : "near")} (applies only in the hill watch scenario)."
                    : $"Far overlook mode set to {(next ? "far" : "near")} (applies only in the hill watch scenario).")
                : (was == next
                    ? (next ? "Already away from the hill overlook (far counted mode)." : "Already at the hill overlook (near mode).")
                    : (next ? "Stepped away from the hill overlook (far counted mode)." : "Returned to the hill overlook (near mode)."));
        })
        { On = ActsOn.AChoice, Choices = static () => ["far", "near"] });
        actions.Add(new(ScenarioAction, "Switches between farmyard raiders ('raiders'), night road wolves ('wolves'), and watch vs raiders from the hill ('watch').", asked =>
        {
            YardScenario target = asked.To switch
            {
                "wolves" or "road" => YardScenario.Wolves,
                "watch" or "hill" => YardScenario.Watch,
                "raiders" or "yard" => YardScenario.Raiders,
                _ => Fight.Scenario switch
                {
                    YardScenario.Raiders => YardScenario.Wolves,
                    YardScenario.Wolves => YardScenario.Watch,
                    _ => YardScenario.Raiders,
                },
            };
            string label = target switch
            {
                YardScenario.Wolves => "night road wolves",
                YardScenario.Watch => "watch vs raiders from the hill",
                _ => "farmyard raiders",
            };
            if (Fight.Scenario == target)
            {
                came = $"Already in the {label} scenario.";
                return;
            }
            SwitchScenario(target);
            came = $"Switched to the {label} scenario.";
        })
        { On = ActsOn.AChoice, Choices = static () => ["raiders", "wolves", "watch"] });
    }

    public IReadOnlyList<DeveloperPage> Pages => pages ??=
    [
        new("yard", "The yard, road & hill", page =>
        {
            page.Under("Scenario");
            string currentLabel = Fight.Scenario switch
            {
                YardScenario.Watch => "Hill overlook (4 watch vs 4 raiders)",
                YardScenario.Wolves => "Night road (3 wolves + companion)",
                _ => "Farmyard (4 raiders)",
            };
            page.Choice("Active scenario", currentLabel,
            [
                ("Farmyard (4 raiders)", "words.do \"scenario raiders\""),
                ("Night road (3 wolves + companion)", "words.do \"scenario wolves\""),
                ("Hill overlook (4 watch vs 4 raiders)", "words.do \"scenario watch\""),
            ]);
            page.Under("Debug view & rules");
            page.Switch("Overhead V view (parts, places, turns)", Overhead, $"words.do {ViewAction}", $"words.do {ViewAction}", "Red=Presses, Gold=Next, Magenta=Flanks, Green=Shoots, Cyan=Covers, Crown=Active Turn.");
            page.Switch("PreferInFront melee slots (#13006)", Fight.PreferInFront, $"words.do \"{PreferFrontAction} on\"", $"words.do \"{PreferFrontAction} off\"");
            if (Fight.Scenario is YardScenario.Raiders or YardScenario.Watch)
            {
                page.Switch("Tactical raiders (cover & fetch help)", Fight.Tactical, $"words.do \"{TacticalAction} on\"", $"words.do \"{TacticalAction} off\"");
                page.Switch("Farmyard gate open", Fight.GateOpen, $"words.do \"{GateAction} open\"", $"words.do \"{GateAction} shut\"");
            }
            if (Fight.Scenario == YardScenario.Watch)
            {
                page.Under("Near & far");
                page.Says($"Mode: {(Fight.IsFar ? "FAR (counted on clock)" : "NEAR (watched from hill)")} · Winner: {Fight.Winner ?? "ongoing"} · Clock: {Fight.Clock:0.0} s · Far moments: {Fight.FarMomentsCount}");
                page.Switch("Away from the overlook (far counted mode)", Fight.ForceFar, $"words.do \"{AwayAction} far\"", $"words.do \"{AwayAction} near\"");
                page.Button("Pass 1 minute", "words.do rest", "Advances the fight off-screen through YardFarRule.");
                page.Button("Pass 1 hour", "words.do \"rest 60\"", "Returns an hour later to the settled aftermath.");
            }
            page.Under("Fighters");
            foreach (YardFighter f in Fight.Fighters)
            {
                string part = f.IsCompanion ? "Companion" : $"{Fight.PartOf(f)}";
                string place = f.LastPlace.Kind.ToString();
                string turn = f.HoldsActiveTurn ? " [TURN]" : "";
                string extra = f.Spec.StartingArrows > 0 ? $" · arrows {f.ArrowsLeft}/{f.Spec.StartingArrows}" : "";
                if (f.BoundAtWell) extra += " · BOUND AT WELL";
                if (f.FledDistance > 0.1f) extra += $" · fled {f.FledDistance:0} m";
                page.Says($"{f.Name} ({f.Side}): {part} · {place}{turn} · {f.Heart.Is} ({f.Heart.Sum.Number:0}) · {f.Bout} · hp {f.Health:0}/{f.Spec.MaxHealth:0}{extra}");
            }
        }),
    ];
    private DeveloperPage[]? pages;

    public string Notice(Func<InputAction, string, string> key)
    {
        string heading = Fight.Scenario switch
        {
            YardScenario.Watch => $"Hill overlook: 4 watch vs 4 raiders · {(Fight.IsFar ? "FAR (counted)" : "NEAR (live)")} · gate {(Fight.GateOpen ? "open" : "shut")}{(Fight.Winner is string w ? $" · settled ({w})" : "")}.",
            YardScenario.Wolves => $"Night road: 3 wolves & companion · front-slots {(Fight.PreferInFront ? "on" : "off")}.",
            _ => $"Farmyard: 4 raiders · gate {(Fight.GateOpen ? "open" : "shut")} · {(Fight.Tactical ? "tactical" : "adventurous")} · front-slots {(Fight.PreferInFront ? "on" : "off")}.",
        };

        if (!Overhead)
        {
            string lastCallout = Fight.Callouts.Count > 0 ? $"\n{Fight.Callouts[^1].Line}" : "";
            if (Fight.Scenario == YardScenario.Watch)
            {
                int watchUp = Fight.Fighters.Count(f => f.Side == "watch" && f.Alive && f.Bout is YardBout.Fights or YardBout.Free);
                int raidersUp = Fight.Fighters.Count(f => f.Side == "raiders" && f.Alive && f.Bout is YardBout.Fights or YardBout.Free);
                int bound = Fight.Fighters.Count(f => f.BoundAtWell);
                string boundText = bound > 0 ? $" · {bound} bound at well" : "";
                return $"{heading} Watch: {watchUp}/4, Raiders: {raidersUp}/4{boundText}.{lastCallout}";
            }
            return $"{heading} You: {Fight.PlayerHealth:0} hp.{lastCallout}";
        }

        // Overhead V view readout: parts, places, turns, and color key.
        IEnumerable<string> summary = Fight.Fighters.Select(f =>
        {
            string part = f.IsCompanion ? "Companion" : !f.Alive ? "Down" : f.BoundAtWell ? "Bound@Well" : f.Bout == YardBout.Yields ? "Yields" : f.Bout == YardBout.Runs ? "Runs" : f.Bout == YardBout.Escaped ? "Gone" : f.Bout == YardBout.Free ? "Free" : $"{Fight.PartOf(f)}";
            string place = f.IsCompanion || !f.Alive || f.Bout != YardBout.Fights ? "" : $"/{f.LastPlace.Kind}";
            string turn = f.HoldsActiveTurn ? "*TURN*" : "";
            return $"{f.Name}:{part}{place}{turn}";
        });
        return $"{heading}\n[V OVERHEAD] {string.Join(" | ", summary)}";
    }

    public string Help(Func<InputAction, string, string> key) =>
        $"{key(Scenes.Keys.Strike, " strikes. ")}{key(Scenes.Keys.Guard, " guards while you hold it. ")}{key(Scenes.Keys.Rest, " lets a minute pass. ")}{key(Scenes.Keys.YardView, Overhead ? " returns to first person." : " shows parts, places and turns from above.")}".Trim();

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
        "fetches-help" => $"{known.Who} runs down the road for help.",
        "bound-at-well" => $"{known.Who} sits bound at the well.",
        "watch-settled" => $"The yard fight ends ({known.Who}).",
        "went-far" => "You leave the overlook; the fight goes on out of sight.",
        "came-near" => "You return to the overlook above the farmyard.",
        "rested" => "Time passes while the yard goes on without you.",
        "steadies" => $"{known.Who} finds his heart again.",
        _ => $"{known.By ?? "someone"}: {known.What}.",
    };

    public void About(List<Thing> things)
    {
        if (!(Fight.Scenario == YardScenario.Watch && Fight.IsFar))
        {
            foreach (YardFighter f in Fight.Fighters)
                if (f.Alive && f.Bout != YardBout.Escaped)
                    things.Add(new Thing(f.Name, ThingKind.Someone, f.Feet, new BodySize(f.Spec.BodyRadius, f.Spec.BodyHeight)));
        }
        if (Fight.Scenario is YardScenario.Raiders or YardScenario.Watch)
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
        if (f.Spec.StartingArrows > 0)
            facts.Add(new Fact("arrows", f.ArrowsLeft, $"arrows left: {f.ArrowsLeft}"));
        if (f.BoundAtWell)
            facts.Add(new Fact("bound", "well", "bound at the well"));
    }

    public JsonObject Observe() => new()
    {
        ["scenario"] = Fight.Scenario.ToString().ToLowerInvariant(),
        ["overhead"] = Overhead,
        ["gateOpen"] = Fight.GateOpen,
        ["preferInFront"] = Fight.PreferInFront,
        ["tactical"] = Fight.Tactical,
        ["isFar"] = Fight.IsFar,
        ["forceFar"] = Fight.ForceFar,
        ["winner"] = Fight.Winner,
        ["farMoments"] = Fight.FarMomentsCount,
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
            ["side"] = f.Side,
            ["alive"] = f.Alive,
            ["health"] = Math.Round(f.Health, 1),
            ["arrowsLeft"] = f.ArrowsLeft,
            ["knowsPlayer"] = f.KnowsPlayer,
            ["part"] = f.IsCompanion ? "Companion" : Fight.PartOf(f).ToString(),
            ["place"] = f.LastPlace.Kind.ToString(),
            ["placeTarget"] = f.LastPlaceTargetId,
            ["holdsTurn"] = f.HoldsActiveTurn,
            ["heart"] = f.Heart.Is.ToString(),
            ["heartValue"] = Math.Round(f.Heart.Sum.Number, 1),
            ["bout"] = f.Bout.ToString(),
            ["yielded"] = Fight.Yields.Has(f.ActorId),
            ["boundAtWell"] = f.BoundAtWell,
            ["fledDistance"] = Math.Round(f.FledDistance, 1),
            ["choice"] = f.CurrentChoice,
            ["feet"] = new JsonArray(Math.Round(f.Feet.X, 2), Math.Round(f.Feet.Y, 2), Math.Round(f.Feet.Z, 2)),
        })]),
    };

    public string Everything() => string.Create(CultureInfo.InvariantCulture,
        $"{Fight.Scenario} {Overhead} {Fight.GateOpen} {Fight.PreferInFront} {Fight.Tactical} {Fight.IsFar} {Fight.ForceFar} {Fight.Winner ?? "-"} {Fight.FarMomentsCount} {Fight.Clock:R} {Fight.PlayerHealth:R} {Fight.ShotsFired} {Fight.TurnHandoffs} {string.Join('|', Fight.Fighters.Select(f => $"{f.Name}:{f.Health:R}:{f.ArrowsLeft}:{f.Feet}:{f.Yaw:R}:{Fight.PartOf(f)}:{f.LastPlace.Kind}:{f.Heart.Is}:{f.Bout}:{f.ActionState}:{f.BoundAtWell}:{f.FledDistance:R}"))}");

    private void SwitchScenario(YardScenario scenario)
    {
        if (Fight.Scenario == scenario) return;
        BuildScenario(scenario, saved: null, seed: Fight.Seed);
        PlayerFeet = scenario switch
        {
            YardScenario.Watch => YardMap.HillPlayerStart,
            YardScenario.Wolves => YardMap.RoadPlayerStart,
            _ => YardMap.PlayerStart,
        };
        PlayerYawDegrees = scenario == YardScenario.Watch ? YardMap.HillPlayerYawDegrees : 0f;
        looking = scenario == YardScenario.Watch ? Vector3.UnitZ : -Vector3.UnitZ;
        movePlayer?.Invoke(PlayerFeet, PlayerYawDegrees * MathF.PI / 180f);
    }

    private void ClearScenarioOwned()
    {
        sky?.IsSeen(false);
        sky = null;
        for (int i = scenarioOwned.Count - 1; i >= 0; i--)
            scenarioOwned[i].Dispose();
        scenarioOwned.Clear();
    }

    private void BuildScenario(YardScenario scenario, YardFightSave? saved, ulong seed)
    {
        ClearScenarioOwned();

        bool isFarmyard = scenario is YardScenario.Raiders or YardScenario.Watch;
        if (isFarmyard)
        {
            scenarioOwned.Add(world.Add(YardMap.FarmyardBoxes));
            sky = new DaySky(making.Engine);
            scenarioOwned.Add(sky);
            if (isSeen) sky.IsSeen(true);
            bool defaultOpen = scenario == YardScenario.Watch;
            gateCells.Shut = !(saved?.GateOpen ?? defaultOpen);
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

        grid?.Invalidate();
        grid = isFarmyard ? world.WaysOf(1, .5f, gateCells) : world.WaysOf(1, .5f);
        if (isFarmyard)
            grid.Derive(new(-17f, -1f, -38f), new(17f, 7f, 18f));
        else
            grid.Derive(new(-15f, -1f, -18f), new(15f, 3f, 16f));

        Fight = new YardFight(Ground, grid, isFarmyard ? gateCells : null, scenario, saved: saved, seed: seed)
        {
            OnHappening = (what, who, by, hurts) =>
                happenings.Add(new Happening(0, Fight.Clock, what) { Who = who, By = by, Hurts = hurts }),
        };
        look = new YardLook(Fight, world, bodies);
    }
}
