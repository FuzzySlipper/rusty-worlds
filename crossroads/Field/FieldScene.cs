using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Field;

/// <summary>
/// Crossroads proof scene for W2b (#13148): open-ground routing across a meadow, river-split coarse cell, walker-only
/// timber footbridge, stone road bridge over a y = 0 m underpass, east-bank road branch, and unreachable moat island.
/// </summary>
internal sealed class FieldScene : IScene
{
    private const ulong TravellerDrawId = 3;
    private const ulong IslandBeaconDrawId = 4;
    private const ulong RoutePostBaseId = 100;
    private const int MaxRoutePosts = 48;

    private readonly BoxWorld world;
    private readonly WalkGrid grid;
    private readonly FieldGame game;
    private readonly PlayTime play;
    private IDisposable? footbridgeSolid;
    private IDisposable? bridgeGateSolid;
    private DeveloperPage[]? pages;
    private string? lastCame;
    private float playerYawRadians;

    internal FieldScene(Making making, FieldSave? saved = null)
    {
        play = making.Play;
        world = making.World(FieldMap.StaticBoxes);
        game = new FieldGame(making.Engine.Spatial, world.Session, saved, play);
        SyncDynamicSolids();
        Ground = new WalkGround(game.Barriers!);
        grid = world.WaysOf(1, 1.0f);
        grid.Derive(FieldMap.Min, FieldMap.Max);
        play.Holds("ground that is loading", () => Loads);
        play.Holds("travelling", () => game.Travel.HoldsPlay);

        Spot start = game.Roster.Where(game.Player)!.Value;
        PlayerFeet = start.Feet;
        playerYawRadians = start.Yaw;
        PlayerYawDegrees = playerYawRadians * 180f / MathF.PI;
    }

    private void SyncDynamicSolids()
    {
        bool wantFootbridge = !game.Setup.ActualFootbridgeOut;
        if (wantFootbridge && footbridgeSolid is null)
            footbridgeSolid = world.Add([FieldMap.FootbridgePlanks]);
        else if (!wantFootbridge && footbridgeSolid is not null)
        {
            footbridgeSolid.Dispose();
            footbridgeSolid = null;
        }

        bool wantGate = game.Setup.ActualBridgeGateShut;
        if (wantGate && bridgeGateSolid is null)
            bridgeGateSolid = world.Add([FieldMap.BridgeGateLeaf]);
        else if (!wantGate && bridgeGateSolid is not null)
        {
            bridgeGateSolid.Dispose();
            bridgeGateSolid = null;
        }
    }

    internal static Func<Making, IScene> From(string text)
    {
        FieldSave saved = JsonSerializer.Deserialize<FieldSave>(text, AsJson.Whole)
            ?? throw new JsonException("The field save was empty.");
        return making => new FieldScene(making, saved);
    }

    internal FieldGame Game => game;
    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public string Place => Scenes.Keys.FieldPlace;
    public string PlayersPlace => FieldMap.Place;
    public string PlaceAt(Vector3 feet) => FieldMap.Place;
    public bool Loads => game.Travel.HoldsLoading;
    public Inspector? Inspector => game.Inspector;
    public long Happened => game.Happened;
    public void HappenedSince(long from, List<Happening> into) => game.HappenedSince(from, into);
    public string Say(Happening one) => one.Why ?? one.What;

    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) => game.MovesPlayer = to;
    public void Meanwhile() => game.Meanwhile();

    public void Look(Vector3 forward)
    {
        if (forward.LengthSquared() > 1e-6f)
            playerYawRadians = Facing.Yaw(forward);
    }

    public void Step(float seconds, Vector3 playerFeet) => game.SyncPlayerFeet(playerFeet, playerYawRadians);

    public IReadOnlyList<Key> Keys { get; } =
    [
        Key.Of(Scenes.Keys.FieldMode, new Asked("field-mode")),
        Key.Of(Scenes.Keys.FieldGoal, new Asked("field-goal")),
        Key.Of(Scenes.Keys.FieldGate, new Asked("field-gate")),
        Key.Of(Scenes.Keys.FieldGo, new Asked("field-go")),
        Key.Of(Scenes.Keys.FieldStepDown, new Asked("field-step-down")),
    ];

    public void Offer(Actions actions)
    {
        actions.Add(new("field-mode", "Switch travel mode between walker and wagon.", _ => lastCame = game.ToggleMode())
        {
            WhileHeld = true,
            Refuses = _ => RefuseWhenPaused(),
        });
        actions.Add(new("field-goal", "Cycle destination (store, east branch, north meadow via underpass, waypoint via underpass, unreachable island).", _ => lastCame = game.CycleGoal())
        {
            WhileHeld = true,
            Refuses = _ => RefuseWhenPaused(),
        });
        actions.Add(new("field-gate", "Cycle bridge gate state (open, known shut, hidden shut).", _ => lastCame = game.CycleBridgeGate())
        {
            WhileHeld = true,
            Refuses = _ => RefuseWhenPaused(),
        });
        actions.Add(new("field-go", "Set out on the previewed route, or advance 15 s along the active trip.", _ => lastCame = game.GoOrAdvance(15.0))
        {
            WhileHeld = true,
            Refuses = _ => RefuseWhenPaused()
                ?? (!game.Travel.IsActive && !game.LastPreview.HasRoute
                    ? new Refusal(RefusalKind.AgainstTheRules, game.PlayerRefusal(game.LastPreview))
                    : null),
        });
        actions.Add(new("field-step-down", "Step down from map travel onto the real ground where you stand.", _ => lastCame = game.StepDownNow())
        {
            WhileHeld = true,
            Refuses = _ => RefuseWhenPaused() ?? (!game.Travel.IsActive ? new Refusal(RefusalKind.AgainstTheRules, "You are already on foot.") : null),
        });
        actions.Add(new("field", "Control open-ground travel in words: walker, wagon, gate-open, gate-shut, gate-hidden, bridge-ok, bridge-out, bridge-hidden, rain <sec>, preview-store, preview-branch, preview-underpass, preview-island, go-store, go-branch, go-underpass, go-via-underpass, advance <sec>, wait <sec>, halt, step-down.", DoFieldCommand)
        {
            Plain = true,
            WhileHeld = true,
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = static () =>
            [
                "walker", "wagon", "gate-open", "gate-shut", "gate-hidden",
                "bridge-ok", "bridge-out", "bridge-hidden", "rain",
                "preview-store", "preview-branch", "preview-underpass", "preview-island",
                "go-store", "go-branch", "go-underpass", "go-via-underpass",
                "advance", "wait", "halt", "step-down",
            ],
            Much = new("seconds", 0, 600),
            Refuses = RefuseFieldCommand,
        });
    }

    public string? CameOf(string action) => action.StartsWith("field", StringComparison.Ordinal) ? lastCame : null;

    private Refusal? RefuseWhenPaused() => play.HeldBy is string why && why != "travelling" ? new Refusal(RefusalKind.QuestionWaiting, $"The world is held by {why}.") : null;

    private Refusal? RefuseFieldCommand(Asked asked)
    {
        if (RefuseWhenPaused() is Refusal paused) return paused;
        string cmd = asked.To!;
        if (cmd is "advance" or "wait" or "halt" or "step-down" && !game.Travel.IsActive)
            return new Refusal(RefusalKind.AgainstTheRules, "You are not travelling.");
        return null;
    }

    private void DoFieldCommand(Asked asked)
    {
        string cmd = asked.To!;
        switch (cmd)
        {
            case "walker": game.Configure(mode: FieldMode.Walker); lastCame = $"On foot. {game.PreviewSummary()}"; break;
            case "wagon": game.Configure(mode: FieldMode.Wagon); lastCame = $"By wagon. {game.PreviewSummary()}"; break;
            case "gate-open": game.Configure(actualBridgeGateShut: false, knowsBridgeGateShut: false); lastCame = $"The bridge gate is open. {game.PreviewSummary()}"; break;
            case "gate-shut": game.Configure(actualBridgeGateShut: true, knowsBridgeGateShut: true); lastCame = $"The bridge gate is shut. {game.PreviewSummary()}"; break;
            case "gate-hidden": game.Configure(actualBridgeGateShut: true, knowsBridgeGateShut: false); lastCame = $"The bridge gate is shut ahead (hidden). {game.PreviewSummary()}"; break;
            case "bridge-ok": game.Configure(actualFootbridgeOut: false, knowsFootbridgeOut: false); lastCame = $"The footbridge is intact. {game.PreviewSummary()}"; break;
            case "bridge-out": game.Configure(actualFootbridgeOut: true, knowsFootbridgeOut: true); lastCame = $"The footbridge is out. {game.PreviewSummary()}"; break;
            case "bridge-hidden": game.Configure(actualFootbridgeOut: true, knowsFootbridgeOut: false); lastCame = $"The footbridge is out ahead (hidden). {game.PreviewSummary()}"; break;
            case "rain":
                double at = asked.Much ?? 10.0;
                game.Configure(actualRainAt: at, forecastRainAt: at);
                lastCame = string.Create(CultureInfo.InvariantCulture, $"Rain at {Math.Round(at):0} s. {game.PreviewSummary()}");
                break;
            case "preview-store": game.Configure(goal: FieldMap.StorePlace); lastCame = game.PreviewSummary(); break;
            case "preview-branch": game.Configure(goal: FieldMap.SouthBranchPlace); lastCame = game.PreviewSummary(); break;
            case "preview-underpass": game.Configure(goal: "north-meadow"); lastCame = game.PreviewSummary(); break;
            case "preview-island": game.Configure(goal: "island"); lastCame = game.PreviewSummary(); break;
            case "go-store": lastCame = game.TravelTo(FieldMap.StorePlace) ?? $"Set out for {game.GoalLabel(FieldMap.StorePlace)}. {game.PreviewSummary()}"; break;
            case "go-branch": lastCame = game.TravelTo(FieldMap.SouthBranchPlace) ?? $"Set out for {game.GoalLabel(FieldMap.SouthBranchPlace)}. {game.PreviewSummary()}"; break;
            case "go-underpass": lastCame = game.TravelTo("north-meadow") ?? $"Set out for {game.GoalLabel("north-meadow")}. {game.PreviewSummary()}"; break;
            case "go-via-underpass": lastCame = game.TravelTo("via-underpass") ?? $"Set out for {game.GoalLabel("via-underpass")}. {game.PreviewSummary()}"; break;
            case "advance":
                double dt = asked.Much ?? 15.0;
                game.Travel.Advance(dt);
                game.RefreshPreview();
                lastCame = game.DescribeActiveTrip();
                break;
            case "wait":
                double wt = asked.Much ?? 10.0;
                game.Travel.Wait(wt);
                game.Travel.Advance(wt);
                lastCame = string.Create(CultureInfo.InvariantCulture, $"Waited {Math.Round(wt):0} s.");
                break;
            case "halt":
                game.Travel.Halt("halted");
                lastCame = "Halted on the way.";
                break;
            case "step-down":
                lastCame = game.StepDownNow();
                break;
        }
    }

    public IReadOnlyList<DeveloperPage> Pages => pages ??= [new("field", "Open-ground travel", page =>
    {
        page.Under("Mode & Goal");
        page.Choice("Mode", game.Setup.Mode.ToString(),
        [
            ("Walker", PageLines.Command("words.do", "field walker")),
            ("Wagon", PageLines.Command("words.do", "field wagon")),
        ]);
        page.Choice("Goal", game.Setup.Goal, FieldGame.Goals.Select(g => (g, PageLines.Command("words.do", g switch
        {
            FieldMap.StorePlace => "field preview-store",
            FieldMap.SouthBranchPlace => "field preview-branch",
            "north-meadow" => "field preview-underpass",
            "island" => "field preview-island",
            _ => "field-goal",
        }))));
        page.Under("Obstacles (Known vs Actual)");
        page.Switch("Bridge gate shut (known)", game.Setup.ActualBridgeGateShut && game.Setup.KnowsBridgeGateShut,
            "words.do \"field gate-shut\"", "words.do \"field gate-open\"");
        page.Switch("Footbridge washed out (known)", game.Setup.ActualFootbridgeOut && game.Setup.KnowsFootbridgeOut,
            "words.do \"field bridge-out\"", "words.do \"field bridge-ok\"");
        page.Under("Map view (camera cut)");
        page.Button("Cut to valley map view", "fly.over 40 -8 55 0 -63", "Cuts cleanly to an overhead map view of the valley.");
        page.Button("Cut back to ground", "fly.back", "Cuts cleanly back to the player's eyes, preserving facing.");
        page.Under("Preview & Trip (developer figures)");
        page.Says(game.DeveloperPreviewSummary());
        Spot at = game.Travel.Where();
        if (game.Travel.IsActive)
        {
            page.Says(string.Create(CultureInfo.InvariantCulture,
                $"Trip: {game.Travel.Phase} at ({at.Feet.X:0.0}, {at.Feet.Y:0.0}, {at.Feet.Z:0.0}) · elapsed {game.Travel.Elapsed:0.#} s · dist {game.Travel.Distance:0.#} m · fatigue {game.Travel.CostOf("fatigue"):0.##}"));
        }
        else
        {
            page.Says(string.Create(CultureInfo.InvariantCulture,
                $"Standing at ({at.Feet.X:0.0}, {at.Feet.Y:0.0}, {at.Feet.Z:0.0}) · clock {game.Clock.Now:0.#} s"));
        }
    })];

    public void Publish()
    {
        SyncDynamicSolids();

        // Beacon on the unreachable moat island.
        world.Draw(IslandBeaconDrawId, FieldMap.Solid(new(71.6f, 2.8f, -38.4f), new(72.4f, 4.0f, -37.6f), FieldMap.BeaconCrimson) with { Shines = true });

        // Live traveller beacon while map-travelling.
        if (game.Travel.IsActive)
        {
            Spot at = game.Travel.Where();
            world.Draw(TravellerDrawId, new Box(at.Feet + new Vector3(0, 1.3f, 0), new(0.8f, 2.6f, 0.8f), FieldMap.TravellerCyan) { Shines = true });
        }

        // Draw golden route marker posts along open-ground legs and cyan posts along road legs so the route across
        // the meadow, narrow footbridge, underpass, and right-bank branch is unmistakable in 3D.
        IReadOnlyList<RouteLeg> shownLegs = game.Travel.IsActive && game.Travel.RemainingLegs.Count > 0
            ? game.Travel.RemainingLegs
            : game.LastPreview.HasRoute
                ? game.LastPreview.Best!.RouteLegs
                : [];

        int postIndex = 0;
        for (int i = 0; i < shownLegs.Count && postIndex < MaxRoutePosts; i++)
        {
            RouteLeg leg = shownLegs[i];
            double dist = leg.Distance;
            int samples = Math.Max(1, (int)Math.Ceiling(dist / 5.0));
            for (int s = 0; s <= samples && postIndex < MaxRoutePosts; s++)
            {
                double t = (double)s / samples;
                double along = leg.FromMetres + (leg.ToMetres - leg.FromMetres) * t;
                Spot pt = leg.Road.At(along, leg.Direction);
                Color color = FieldRoad.IsFieldRoad(leg.Road) ? FieldMap.RouteGold : FieldMap.TravellerCyan;
                world.Draw(RoutePostBaseId + (ulong)postIndex++, new Box(pt.Feet + new Vector3(0, 0.65f, 0), new(0.28f, 1.3f, 0.28f), color) { Shines = true });
            }
        }

        world.Publish();
    }

    public string Notice(Func<InputAction, string, string> key)
    {
        if (game.Travel.IsActive)
        {
            string line = game.DescribeActiveTrip();
            string controls = game.Travel.Phase == TravelPhase.Arrived
                ? key(Scenes.Keys.FieldStepDown, " steps down.").Trim()
                : $"{key(Scenes.Keys.FieldGo, " goes on. ")}{key(Scenes.Keys.FieldStepDown, " steps down.")}".Trim();
            return $"{line}\n{controls}";
        }

        string mode = game.Setup.Mode == FieldMode.Wagon ? "By wagon." : "On foot.";
        string gate = !game.Setup.ActualBridgeGateShut ? "The bridge gate is open."
            : game.Setup.KnowsBridgeGateShut ? "The bridge gate is shut."
            : "The bridge gate is shut ahead (hidden).";
        return $"{mode} {gate}\n{game.PreviewSummary()}";
    }

    public string Help(Func<InputAction, string, string> key) =>
        $"{key(Scenes.Keys.FieldMode, " switches walker/wagon. ")}{key(Scenes.Keys.FieldGoal, " cycles goal. ")}{key(Scenes.Keys.FieldGate, " toggles bridge gate. ")}{key(Scenes.Keys.FieldGo, " sets out or advances. ")}{key(Scenes.Keys.FieldStepDown, " steps down onto the ground.")}".Trim();

    public JsonObject? Observe()
    {
        Spot where = game.Travel.Where();
        RouteChoices preview = game.LastPreview;
        return new JsonObject
        {
            ["mode"] = game.Setup.Mode.ToString(),
            ["goal"] = game.Setup.Goal,
            ["actualBridgeGateShut"] = game.Setup.ActualBridgeGateShut,
            ["knowsBridgeGateShut"] = game.Setup.KnowsBridgeGateShut,
            ["actualFootbridgeOut"] = game.Setup.ActualFootbridgeOut,
            ["knowsFootbridgeOut"] = game.Setup.KnowsFootbridgeOut,
            ["hasRoute"] = preview.HasRoute,
            ["previewDistance"] = preview.HasRoute ? Math.Round(preview.Best!.Distance, 3) : 0,
            ["previewDuration"] = preview.HasRoute ? Math.Round(preview.Best!.Duration, 3) : 0,
            ["previewFatigue"] = preview.HasRoute ? Math.Round(preview.Best!.CostOf("fatigue"), 3) : 0,
            ["previewWhyNot"] = preview.WhyNot,
            ["travelActive"] = game.Travel.IsActive,
            ["travelPhase"] = game.Travel.Phase.ToString(),
            ["travelElapsed"] = Math.Round(game.Travel.Elapsed, 3),
            ["travelDistance"] = Math.Round(game.Travel.Distance, 3),
            ["travelFatigue"] = Math.Round(game.Travel.CostOf("fatigue"), 3),
            ["where"] = new JsonArray(Math.Round(where.Feet.X, 2), Math.Round(where.Feet.Y, 2), Math.Round(where.Feet.Z, 2)),
            ["clock"] = Math.Round(game.Clock.Now, 3),
        };
    }

    public Func<Making, IScene> Kept() => From(Written()!);
    public string? Written() => JsonSerializer.Serialize(game.Save(), AsJson.Whole);
    public string Everything() => $"{Observe()?.ToJsonString()} {Written()}";

    public void About(List<Thing> things)
    {
        things.Add(new Thing("fork", ThingKind.Place, new(28, 0, 8), new(.6f, 2)));
        things.Add(new Thing("footbridge", ThingKind.Place, new(42, 0.15f, 4), new(.6f, 2)));
        things.Add(new Thing("underpass", ThingKind.Place, new(52, 0, -20), new(.6f, 2)));
        things.Add(new Thing("store", ThingKind.Place, new(76, 0, -20), new(.6f, 2)));
    }

    public void Dispose()
    {
        footbridgeSolid = null;
        bridgeGateSolid = null;
        game.Dispose();
        world.Dispose();
    }
}
