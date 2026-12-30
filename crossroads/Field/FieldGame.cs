using System.Globalization;
using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Field;

internal sealed record FieldKept;

/// <summary>Everything a save holds of the Crossroads <c>field</c> proof scene — plain values and world points only, no grid cell numbers.</summary>
internal sealed record FieldSave(
    ClockState Clock,
    LedgerState<FieldKept, string> Ledger,
    FieldSetup Setup,
    FieldPoint PlayerFeet,
    float PlayerYaw,
    TravelState? Travel,
    IReadOnlyList<FieldRoadState>? FieldRoads);

/// <summary>
/// Headless simulation owner for the Crossroads W2b (#13148) proof scene: open-ground search via <see cref="FieldNetwork"/>,
/// mixed road + field travel via <see cref="RoadTravel"/>, belief-vs-reality separation for hidden bridge gate and footbridge
/// closures, waypoint routing through the underpass, mid-field save/restore, and step-down onto real ground.
/// </summary>
internal sealed class FieldGame : IActorMaker<FieldKept, string>, ITravelRules, ITimeRules, ICrossingRules, IRosterRules, IDisposable
{
    internal static readonly string[] Goals =
    [
        FieldMap.StorePlace,
        FieldMap.SouthBranchPlace,
        "north-meadow",
        "via-underpass",
        "island",
    ];

    private static readonly BodySize Person = new(.3f, 1.75f);

    private readonly Ledger<FieldKept, string> ledger;
    private readonly List<Happening> happenings = [];
    private readonly FieldTerrain terrain;
    private readonly FieldNetwork network;
    private readonly Inspector inspector;
    private readonly PlayTime? play;
    private FieldSetup setup;
    private ulong policyRevision = 1;
    private long nextHappening;
    private RouteChoices? lastPreview;
    private bool disposed;

    internal FieldGame(ISpatialService spatial, SpatialSession? sceneSession = null, FieldSave? saved = null, PlayTime? play = null)
    {
        this.play = play;
        setup = saved?.Setup ?? new FieldSetup();
        terrain = new FieldTerrain(setup.ActualFootbridgeOut);
        network = new FieldNetwork(spatial, terrain, FieldMap.Network);
        if (sceneSession is SpatialSession live) Barriers = new Barriers(spatial, live);

        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        ledger = new Ledger<FieldKept, string>(this);
        if (saved is not null) ledger.Restore(saved.Ledger);
        Player = ledger.Know(ActorOrigin.Named("player"));
        Roster = new Roster(store, ledger, this);
        Atlas = new Atlas();
        Atlas.Outermost(FieldMap.Place);
        Edges = new Edges(Atlas, Roster);
        Crossings = new Crossings(Player, Atlas, Roster, Edges, this);

        Clock = new Clock(this,
        [
            new Due("travel", () => Travel?.NextAt, at => Travel!.SettleAt(at)),
        ], saved?.Clock ?? new ClockState(0));

        Travel = new RoadTravel(Player, Roster, Clock, Crossings, this);

        Vector3 startFeet = saved?.PlayerFeet.ToVector3() ?? FieldMap.PlayerStart;
        float startYaw = saved?.PlayerYaw ?? (FieldMap.PlayerStartYawDegrees * MathF.PI / 180f);
        Roster.Send(Player, Whereabouts.At(new Spot(FieldMap.Place, startFeet, startYaw)));
        Roster.Step(saved?.Clock.Now ?? 0);

        if (saved?.Travel is not null)
            Travel.Restore(saved.Travel, FieldRoadState.Lookup(FieldMap.Network, saved.FieldRoads));

        inspector = new Inspector(Roster, ledger, _ => "you", at => string.Create(CultureInfo.InvariantCulture, $"{at:0.##} s"), () => Player, Travel)
        {
            Where = who => who == Player && Travel.IsActive ? Travel.Where() : null,
        };
        RefreshPreview();
    }

    internal Barriers? Barriers { get; }
    internal Ledger Ledger => ledger;
    internal ActorId Player { get; }
    internal Roster Roster { get; }
    internal Atlas Atlas { get; }
    internal Edges Edges { get; }
    internal Crossings Crossings { get; }
    internal Clock Clock { get; }
    internal RoadTravel Travel { get; }
    internal FieldTerrain Terrain => terrain;
    internal FieldNetwork Network => network;
    internal FieldSetup Setup => setup;
    internal Inspector Inspector => inspector;
    internal RouteChoices LastPreview => lastPreview ?? RefreshPreview();
    internal IReadOnlyList<Happening> Happenings => happenings;
    internal long Happened => happenings.Count;

    /// <summary>Optional callback invoked when stepping down places the player body in live 3D play.</summary>
    internal Action<Vector3, float>? MovesPlayer { get; set; }

    string? ITimeRules.HeldBy => play?.HeldBy;

    internal void HappenedSince(long from, List<Happening> into)
    {
        for (int i = (int)Math.Max(0, from); i < happenings.Count; i++)
            into.Add(happenings[i]);
    }

    internal void SyncPlayerFeet(Vector3 feet, float yawRadians)
    {
        if (Travel.IsActive) return;
        Roster.Walk(Player, feet, yawRadians);
        RefreshPreview();
    }

    internal void Meanwhile()
    {
        Travel.ContinueLanding();
        Crossings.Step();
    }

    internal void Configure(
        FieldMode? mode = null,
        bool? actualBridgeGateShut = null,
        bool? knowsBridgeGateShut = null,
        bool? actualFootbridgeOut = null,
        bool? knowsFootbridgeOut = null,
        double? actualRainAt = null,
        bool clearActualRain = false,
        double? forecastRainAt = null,
        bool clearForecastRain = false,
        string? goal = null)
    {
        bool onlyFootbridgeChanged = mode is null
            && actualBridgeGateShut is null
            && knowsBridgeGateShut is null
            && actualRainAt is null
            && !clearActualRain
            && forecastRainAt is null
            && !clearForecastRain
            && (actualFootbridgeOut is not null || knowsFootbridgeOut is not null);
        setup = setup with
        {
            Mode = mode ?? setup.Mode,
            ActualBridgeGateShut = actualBridgeGateShut ?? setup.ActualBridgeGateShut,
            KnowsBridgeGateShut = knowsBridgeGateShut ?? setup.KnowsBridgeGateShut,
            ActualFootbridgeOut = actualFootbridgeOut ?? setup.ActualFootbridgeOut,
            KnowsFootbridgeOut = knowsFootbridgeOut ?? setup.KnowsFootbridgeOut,
            ActualRainAt = clearActualRain ? null : actualRainAt ?? setup.ActualRainAt,
            ForecastRainAt = clearForecastRain ? null : forecastRainAt ?? setup.ForecastRainAt,
            Goal = goal ?? setup.Goal,
        };
        terrain.SetFootbridgeAreaClosed(setup.ActualFootbridgeOut);
        policyRevision++;
        if (onlyFootbridgeChanged)
            network.InvalidateRegion(new(39f, 3f), new(45f, 5f));
        if (!setup.ActualBridgeGateShut && Travel.IsActive && Travel.Held == new Held(Halt.Gate, FieldMap.BridgeGate))
            Travel.TryAgain(FieldMap.BridgeGate);
        if (!setup.ActualFootbridgeOut && Travel.IsActive && Travel.Held == new Held(Halt.Gate, FieldMap.Footbridge))
            Travel.TryAgain(FieldMap.Footbridge);
        RefreshPreview();
    }

    internal string ToggleMode()
    {
        FieldMode next = setup.Mode == FieldMode.Walker ? FieldMode.Wagon : FieldMode.Walker;
        Configure(mode: next);
        string text = $"Mode: {next} ({PreviewSummary()})";
        Record("mode", text);
        return text;
    }

    internal string CycleGoal()
    {
        int idx = Array.IndexOf(Goals, setup.Goal);
        string next = Goals[(idx + 1) % Goals.Length];
        Configure(goal: next);
        string text = $"Goal: {next} ({PreviewSummary()})";
        Record("goal", text);
        return text;
    }

    internal string CycleBridgeGate()
    {
        if (!setup.ActualBridgeGateShut)
        {
            Configure(actualBridgeGateShut: true, knowsBridgeGateShut: true);
            string msg = $"Bridge gate shut (known). {PreviewSummary()}";
            Record("gate", msg);
            return msg;
        }
        if (setup.KnowsBridgeGateShut)
        {
            Configure(actualBridgeGateShut: true, knowsBridgeGateShut: false);
            string msg = $"Bridge gate shut (hidden from traveller). {PreviewSummary()}";
            Record("gate", msg);
            return msg;
        }
        Configure(actualBridgeGateShut: false, knowsBridgeGateShut: false);
        string openMsg = $"Bridge gate open. {PreviewSummary()}";
        Record("gate", openMsg);
        return openMsg;
    }

    internal FieldRoutePolicy CurrentPolicy() => new(
        setup.Mode,
        setup.KnowsBridgeGateShut,
        setup.KnowsFootbridgeOut,
        setup.ForecastRainAt,
        policyRevision);

    internal TravelPoint CurrentOrigin() => TravelPoint.FromTravel(Travel, FieldMap.Network);

    internal RouteChoices Preview(string? destination = null)
    {
        string goal = destination ?? setup.Goal;
        FieldRoutePolicy policy = CurrentPolicy();
        TravelPoint origin = CurrentOrigin();
        RouteChoices choices = goal switch
        {
            "north-meadow" => network.Routes(origin, TravelPoint.Field(FieldMap.NorthMeadowSpot, layer: 0), Clock.Now, policy),
            "via-underpass" => network.RoutesVia(origin, TravelPoint.Field(FieldMap.UnderpassSpot, layer: 0), TravelPoint.Place(FieldMap.StorePlace), Clock.Now, policy),
            "island" => network.Routes(origin, TravelPoint.Field(FieldMap.IslandSpot, layer: 0), Clock.Now, policy),
            "bluff" => network.Routes(origin, TravelPoint.Field(FieldMap.BluffTopSpot, layer: 0), Clock.Now, policy),
            _ => network.Routes(origin, goal, Clock.Now, policy),
        };
        if (destination is null) lastPreview = choices;
        return choices;
    }

    internal RouteChoices RefreshPreview() => lastPreview = Preview(null);

    internal string? TravelTo(string? destination = null, int choice = 0, bool resume = true)
    {
        string goal = destination ?? setup.Goal;
        if (destination is not null && !string.Equals(setup.Goal, destination, StringComparison.Ordinal))
            Configure(goal: destination);

        RouteChoices choices = Preview(goal);
        lastPreview = choices;
        if (!choices.HasRoute)
            return PlayerRefusal(choices);
        if (choice < 0 || choice >= choices.Options.Count)
            return $"Only {choices.Options.Count} route choice(s) available.";

        RoutePreview chosen = choices.Options[choice];
        if (chosen.Legs.Count == 0)
            return $"You are already at {goal}.";

        string? refused = Travel.IsActive
            ? Travel.Reroute(chosen, resume: resume, destination: goal)
            : Travel.SetOut(chosen, paused: !resume, destination: goal);
        if (refused is not null) return refused;

        Record("travel-set-out", $"Set out ({setup.Mode}) for {goal}: {chosen.Describe()}");
        RefreshPreview();
        return null;
    }

    /// <summary>Sets out on the previewed route (if on foot) or advances 15 s along the active trip.</summary>
    internal string GoOrAdvance(double seconds = 15.0)
    {
        if (!Travel.IsActive)
        {
            string? err = TravelTo(setup.Goal);
            if (err is not null)
            {
                Record("failed", err);
                return err;
            }
            TravelStep firstStep = Travel.Advance(seconds);
            RefreshPreview();
            return DescribeAfterStep(firstStep);
        }

        if (Travel.Phase == TravelPhase.Blocked)
        {
            // Try replanning around the newly discovered obstacle; if none exists (e.g. wagon), stay waiting.
            RouteChoices detour = RefreshPreview();
            if (detour.HasRoute && detour.Best!.Legs.Count > 0)
            {
                string? rerouteErr = TravelTo(setup.Goal);
                if (rerouteErr is null)
                {
                    TravelStep step = Travel.Advance(seconds);
                    RefreshPreview();
                    return $"Replanned around obstacle. {DescribeAfterStep(step)}";
                }
            }
            string waitMsg = $"Blocked at {Travel.Held?.By ?? "obstacle"}. {PlayerRefusal(detour)}";
            Record("travel-wait", waitMsg);
            return waitMsg;
        }

        if (Travel.Phase == TravelPhase.Arrived)
            return $"Arrived at {Travel.Destination ?? setup.Goal}. Press E (or step-down) to step onto the ground.";

        if (Travel.Phase == TravelPhase.Paused)
            Travel.Resume();

        TravelStep moved = Travel.Advance(seconds);
        RefreshPreview();
        return DescribeAfterStep(moved);
    }

    internal string StepDownNow()
    {
        if (!Travel.IsActive)
            return "You are already on foot.";
        string? err = Travel.StepDown();
        if (err is not null) return err;
        Meanwhile();
        if (Travel.IsActive)
            return Travel.LastLanding?.Why ?? "Landing is still waiting on ground.";
        RefreshPreview();
        Spot at = Travel.Where();
        return string.Create(CultureInfo.InvariantCulture, $"Stepped down at ({at.Feet.X:0.0}, {at.Feet.Y:0.0}, {at.Feet.Z:0.0}).");
    }

    /// <summary>Player-facing route summary (plain English sentences; developer figures stay on the developer page).</summary>
    internal string PreviewSummary()
    {
        RouteChoices choices = LastPreview;
        if (!choices.HasRoute)
            return PlayerRefusal(choices);
        RoutePreview best = choices.Best!;
        List<string> legNames = [];
        foreach (RouteLegPreview l in best.Legs)
        {
            string label = FieldRoad.IsFieldRoad(l.Leg.Road) ? "field" : l.Leg.Road.Name;
            if (legNames.Count == 0 || !string.Equals(legNames[^1], label, StringComparison.Ordinal))
                legNames.Add(label);
        }
        string legs = string.Join(" -> ", legNames);
        return string.Create(CultureInfo.InvariantCulture,
            $"{best.Distance:0.#} m, {best.Duration:0.#} s [{legs}]");
    }

    /// <summary>Developer-facing route summary retaining exact refusal metrics and raw Worlds reasons.</summary>
    internal string DeveloperPreviewSummary()
    {
        RouteChoices choices = LastPreview;
        return choices.HasRoute ? PreviewSummary() : choices.WhyNot ?? PlayerRefusal(choices);
    }

    /// <summary>Turns Worlds' structured <see cref="RouteChoices.Refusals"/> values into a plain sentence for the player.</summary>
    internal string PlayerRefusal(RouteChoices choices)
    {
        string lead = setup.Mode == FieldMode.Wagon ? "No way there with the wagon." : "No way there on foot.";
        List<string> clauses = [];
        bool hasCrossingReason = false;

        foreach (RouteRefusal r in choices.Refusals)
        {
            if (string.Equals(r.Where, FieldMap.BridgeGate, StringComparison.Ordinal))
            {
                AddClause("the bridge gate is shut");
                hasCrossingReason = true;
            }
            else if (string.Equals(r.Where, FieldMap.Footbridge, StringComparison.Ordinal))
            {
                AddClause(r.Why.Contains("narrow", StringComparison.OrdinalIgnoreCase)
                    ? "the footbridge is too narrow"
                    : "the footbridge is out");
                hasCrossingReason = true;
            }
        }

        if (!hasCrossingReason)
        {
            foreach (RouteRefusal r in choices.Refusals)
            {
                if (string.Equals(r.Where, "water", StringComparison.Ordinal))
                    AddClause("deep water cuts it off");
                else if (r.Why.Contains("too steep", StringComparison.OrdinalIgnoreCase))
                    AddClause("the ground is too steep");
                else if (string.Equals(r.Where, "mud", StringComparison.Ordinal))
                    AddClause("the mud is too soft");
            }
        }

        if (clauses.Count == 0)
            return lead;

        string first = char.ToUpperInvariant(clauses[0][0]) + clauses[0][1..];
        string body = clauses.Count switch
        {
            1 => first,
            2 => $"{first}, and {clauses[1]}",
            _ => $"{first}, {string.Join(", ", clauses.Skip(1).Take(clauses.Count - 2))}, and {clauses[^1]}",
        };
        return $"{lead} {body}.";

        void AddClause(string text)
        {
            if (!clauses.Contains(text)) clauses.Add(text);
        }
    }

    internal FieldSave Save()
    {
        Spot body = Roster.Where(Player)!.Value;
        return new FieldSave(
            Clock.Read(),
            ledger.Read(),
            setup,
            FieldPoint.From(body.Feet),
            body.Yaw,
            Travel.Read(),
            FieldRoadState.Capture(Travel, FieldMap.Network));
    }

    public bool MayPass(RoadCourse course, Gate gate, double moment)
    {
        if (gate.Name == FieldMap.BridgeGate) return !setup.ActualBridgeGateShut;
        if (gate.Name == FieldMap.Footbridge) return !setup.ActualFootbridgeOut;
        return FieldRoad.MayPassArea(terrain, gate, out _);
    }

    public void Blocked(RoadCourse course, Gate gate, double moment)
    {
        if (gate.Name == FieldMap.BridgeGate && !setup.KnowsBridgeGateShut)
            Configure(knowsBridgeGateShut: true);
        else if (gate.Name == FieldMap.Footbridge && !setup.KnowsFootbridgeOut)
            Configure(knowsFootbridgeOut: true);

        Record("travel-blocked", $"Stopped at {gate.Name} (now known closed).");
    }

    public void Arrived(RoadCourse course, double moment) =>
        Record("travel-arrived", string.Create(CultureInfo.InvariantCulture, $"Arrived at {Travel.Destination ?? course.Road.Name} ({moment:0.##} s)."));

    public void ChangedLeg(RouteLeg completed, RouteLeg next, double moment) =>
        Record("travel-leg", $"Joined {(FieldRoad.IsFieldRoad(next.Road) ? "open ground" : next.Road.Name)}.");

    public TravelCondition? ActualConditionAt(Road road, RoadDirection direction, double along, double moment)
    {
        if (FieldRoad.IsFieldRoad(road))
        {
            return FieldRoad.ConditionAt(terrain, road, direction, along, moment, 0.75, (pt, _, m, nextBoundary) =>
                FieldTravelRules.FieldCondition(setup.Mode, pt, setup.ActualRainAt, m, nextBoundary));
        }
        return FieldTravelRules.RoadCondition(setup.Mode, setup.ActualRainAt, moment);
    }

    public void SteppedDown(in Spot landed)
    {
        MovesPlayer?.Invoke(landed.Feet, landed.Yaw * 180f / MathF.PI);
        Record("travel-stepped-down", string.Create(CultureInfo.InvariantCulture, $"Stepped down onto ({landed.Feet.X:0.0}, {landed.Feet.Y:0.0}, {landed.Feet.Z:0.0})."));
        RefreshPreview();
    }

    public void LandingFailed(in TripEnd end) =>
        Record("travel-landing-failed", end.Why ?? "Cannot step down here.");

    public void Make(ActorId id, Actor actor, ActorOrigin origin, FieldKept? kept, string? kind) => actor.Add(new Body(Person));
    public FieldKept Read(ActorId id, Actor actor, ActorOrigin origin) => new();
    public Ground GroundAt(in Spot spot) => Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    public string? Refuses(Trip trip) => null;
    public IGetsReady MakeReady(Trip trip) => new ImmediateReady();
    public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => near;
    public Spot Settles(in Traveller who, in Spot found) => found;

    private string DescribeAfterStep(TravelStep step)
    {
        Spot at = Travel.Where();
        string leg = Travel.Course is RoadCourse c ? (FieldRoad.IsFieldRoad(c.Road) ? "field" : c.Road.Name) : "on foot";
        return string.Create(CultureInfo.InvariantCulture,
            $"{Travel.Phase} on {leg} at ({at.Feet.X:0.0}, {at.Feet.Y:0.0}, {at.Feet.Z:0.0}), elapsed {Travel.Elapsed:0.#} s, dist {Travel.Distance:0.#} m.");
    }

    private void Record(string what, string why) =>
        happenings.Add(new Happening(++nextHappening, Clock.Now, what) { By = "player", Why = why });

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        network.Dispose();
    }

    private sealed class ImmediateReady : IGetsReady
    {
        public Readiness Look() => Readiness.Ready;
        public void Arrived() { }
        public void LetGo() { }
    }
}
