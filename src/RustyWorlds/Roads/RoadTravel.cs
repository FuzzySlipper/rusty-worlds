using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Time;

namespace RustyWorlds.Roads;

/// <summary>What the player's road trip is doing right now.</summary>
public enum TravelPhase
{
    /// <summary>Moving along the road in <see cref="RoadCourse.Direction"/> while bounded advances run.</summary>
    Moving,

    /// <summary>Halted on the road. Browsing or pausing here consumes no world time.</summary>
    Paused,

    /// <summary>Waiting in place on the road: world time advances, while the traveller stays at the same metres.</summary>
    Waiting,

    /// <summary>Stopped at a gate awaiting a choice (wait, reverse, reroute, resume once open, or step down).</summary>
    Blocked,

    /// <summary>At the destination end of the road or route, still on the trip record until stepping down, rerouting, or reversing.</summary>
    Arrived,
}

/// <summary>Why a player's road trip stopped awaiting a choice.</summary>
/// <param name="By">What stopped it: a gate name, an interruption source, "halt", or "arrived".</param>
/// <param name="Why">In words, why it stopped.</param>
/// <param name="At">The world clock moment when it stopped.</param>
public sealed record TravelStop(string By, string Why, double At);

/// <summary>A requested step-down landing that has not yet placed the player.</summary>
/// <param name="Why">The <see cref="Places.Trip.Why"/> given to <see cref="Crossings"/>.</param>
/// <param name="To">The spot being stepped down to.</param>
public sealed record TravelLanding(string Why, Spot To);

/// <summary>What came of one bounded advance on a player's road trip.</summary>
/// <param name="Outcome">How the clock pass ended.</param>
/// <param name="Elapsed">World time that passed in this call (0 while browsing, paused, blocked, arrived, or held).</param>
/// <param name="Phase">The trip phase after this call.</param>
/// <param name="Stop">The pending stop awaiting a choice, if any.</param>
public readonly record struct TravelStep(Passing Outcome, double Elapsed, TravelPhase Phase, TravelStop? Stop = null);

/// <summary>
/// Everything a save holds of an active player road trip, as plain values. Save it in one part with
/// <see cref="ClockState"/>, the ledger and containers. Null when the player is on foot.
/// </summary>
/// <param name="Road">The name of the road.</param>
/// <param name="Metres">How far along the road the traveller was at <paramref name="Since"/>.</param>
/// <param name="Since">The world time of reference for <paramref name="Metres"/>.</param>
/// <param name="Speed">Travel speed in metres per unit of world time.</param>
/// <param name="Passed">How many of the road's gates lie on the 0-side of the traveller.</param>
/// <param name="Direction">Which way along the road the traveller faces and heads.</param>
/// <param name="Phase">Whether moving, paused, waiting, blocked, or arrived.</param>
public sealed record TravelState(
    string Road,
    double Metres,
    double Since,
    double Speed,
    int Passed,
    RoadDirection Direction,
    TravelPhase Phase)
{
    /// <summary>What holds the traveller at a stop (such as a shut gate), or null.</summary>
    public Held? Held { get; init; }

    /// <summary>The pending choice or stop awaiting the player, or null.</summary>
    public TravelStop? Pending { get; init; }

    /// <summary>When a bounded wait ends by the world clock, or null when not on a bounded wait.</summary>
    public double? WaitUntil { get; init; }

    /// <summary>Playback speed multiplier used by <see cref="RoadTravel.Step"/>.</summary>
    public double Playback { get; init; } = 1;

    /// <summary>Non-null while a step-down landing was requested and not yet completed (including across a save/load).</summary>
    public TravelLanding? Landing { get; init; }

    /// <summary>The last failed landing outcome, preserved so the player sees why and can retry.</summary>
    public TripEnd? LastLanding { get; init; }

    /// <summary>Whether the traveller has already reached the current destination end (preserved across waiting or reload until reversing, rerouting, or stepping down).</summary>
    public bool Arrived { get; init; }

    /// <summary>Target metres on the current road when the current leg ends midway, or null for the end of the road.</summary>
    public double? Destination { get; init; }

    /// <summary>All planned legs of this trip (including completed legs up to <see cref="LegIndex"/>), or null for a single-road W1 trip.</summary>
    public IReadOnlyList<RouteLegState>? Legs { get; init; }

    /// <summary>0-based index of the active leg inside <see cref="Legs"/>.</summary>
    public int LegIndex { get; init; }

    /// <summary>Optional game-supplied destination name, preserved across saves and reroutes.</summary>
    public string? Goal { get; init; }

    /// <summary>World time already committed prior to the current moving or waiting slice.</summary>
    public double Elapsed { get; init; }

    /// <summary>Distance in metres already committed prior to the current moving slice.</summary>
    public double Distance { get; init; }

    /// <summary>Named costs already committed prior to the current moving or waiting slice.</summary>
    public IReadOnlyList<TravelCost>? Costs { get; init; }

    /// <summary>Metres along the current road where the current constant-condition slice began.</summary>
    public double? SliceMetres { get; init; }

    /// <summary>World time when the current moving or waiting slice began.</summary>
    public double? SliceSince { get; init; }

    /// <summary>Active cost rates for the current uncommitted slice.</summary>
    public IReadOnlyList<TravelCostRate>? SliceRates { get; init; }

    /// <summary>World time when the current travel condition next changes, if any.</summary>
    public double? ConditionUntil { get; init; }

    /// <summary>Metres mark when the current travel condition next changes, if any.</summary>
    public double? ConditionUntilMetres { get; init; }

    /// <summary>Optional plain description of the current travel condition (for example "dry" or "rain").</summary>
    public string? ConditionNote { get; init; }
}

/// <summary>
/// The player's own road trip alongside the clock. The player stays present in the <see cref="Roster"/> with the same identity
/// and belongings, never sent away as a wagon driver. While a trip record exists it alone answers where the player is; when on
/// foot the player's body in the roster answers.
/// <para>Supports single-road trips and multi-leg routes across <see cref="RoadNetwork"/> junctions, mid-leg condition changes
/// settled at their exact rounded moments (tie order: gate, condition, arrival), cost reporting without resetting elapsed time
/// or already-incurred costs on a reroute or destination change, and <see cref="Places.Trip"/> step-down placement.</para>
/// </summary>
public sealed class RoadTravel(
    ActorId player,
    Roster roster,
    Clock clock,
    Crossings crossings,
    ITravelRules rules,
    Journeys? journeys = null) : IExplains
{
    private const double SameSpotTolerance = 0.05;

    private sealed class Active(RoadCourse course, List<RouteLeg> legs, int legIndex, string? goal)
    {
        public RoadCourse Course = course;
        public List<RouteLeg> Legs = legs;
        public int LegIndex = legIndex;
        public string? Goal = goal;
        public double CommittedElapsed;
        public double CommittedDistance;
        public readonly List<TravelCost> CommittedCosts = [];
        public double SliceMetres = course.Metres;
        public double SliceSince = course.Since;
        public IReadOnlyList<TravelCostRate>? SliceRates;
        public double? ConditionUntil;
        public double? ConditionUntilMetres;
        public double? NextConditionAt;
        public double? NextConditionSnapMetres;
        public string? ConditionNote;
    }

    private enum RequestKind { Halt, Wait, Reverse, Reroute, StepDown }
    private readonly record struct DeferredRequest(
        RequestKind Kind,
        string? Why = null,
        double? Duration = null,
        bool? Resume = null,
        Spot? Spot = null,
        IReadOnlyList<RouteLeg>? Legs = null,
        string? Destination = null);

    private readonly List<TravelCost> scratchCosts = [];
    private Active? active;
    private TravelPhase phase;
    private Held? held;
    private TravelStop? pending;
    private double? waitUntil;
    private double playback = 1;
    private Passage? passage;
    private TravelLanding? pendingLanding;
    private TripEnd? lastLanding;
    private bool arrived;
    private bool advancing;
    private DeferredRequest? deferred;

    internal Action? OnGoingOn { get; set; }
    internal Action<TravelLanding, Spot>? OnSteppedDown { get; set; }
    internal Action<TravelLanding, TripEnd>? OnLandingFailed { get; set; }
    internal Func<string?, string?>? OnRefuseStepDown { get; set; }

    /// <summary>Whose travel this tracks.</summary>
    public ActorId Player => player;

    /// <summary>
    /// Why the player may not set out (when on foot) or go on along the road (when travelling) right now, according to
    /// <see cref="ITravelRules.RefusesToGo"/>, or null when nothing refuses.
    /// </summary>
    public string? WhyNotGo() => rules.RefusesToGo(settingOut: active is null);

    /// <summary>Whether a player road trip record exists (including while paused, blocked, arrived, or stepping down).</summary>
    public bool IsActive => active is not null;

    /// <summary>The current road course while <see cref="IsActive"/>, or null when on foot.</summary>
    public RoadCourse? Course => active?.Course;

    /// <summary>The traveller's current road position (preserving which side of any gate they stand on), or null when on foot.</summary>
    public OnRoad? CurrentPoint => active is null ? null : new OnRoad(active.Course.Road, At(clock.Now), active.Course.Passed);

    /// <summary>All planned legs of the active trip, or empty when on foot.</summary>
    public IReadOnlyList<RouteLeg> Legs => active is null ? [] : active.Legs;

    /// <summary>0-based index of the current leg within <see cref="Legs"/>, or -1 when on foot.</summary>
    public int LegIndex => active?.LegIndex ?? -1;

    /// <summary>Optional game-supplied destination label for the active trip, or null.</summary>
    public string? Destination => active?.Goal;

    /// <summary>The remaining legs from the traveller's current position to the end of the planned route, or empty when on foot or arrived.</summary>
    public IReadOnlyList<RouteLeg> RemainingLegs
    {
        get
        {
            if (active is null || arrived) return [];
            List<RouteLeg> remaining = [];
            RouteLeg current = active.Legs[active.LegIndex];
            double here = At(clock.Now);
            if (Math.Abs(current.ToMetres - here) > TravelMath.SameMetres)
                remaining.Add(new RouteLeg(current.Road, here, current.ToMetres, current.Direction, current.ViaJunction));
            for (int i = active.LegIndex + 1; i < active.Legs.Count; i++)
                remaining.Add(active.Legs[i]);
            return remaining;
        }
    }

    /// <summary>Total world time spent moving and waiting on this trip up to <see cref="Clock.Now"/>. Preserved across reroutes, destination changes, and saves.</summary>
    public double Elapsed
    {
        get
        {
            if (active is null) return 0;
            double live = phase is TravelPhase.Moving or TravelPhase.Waiting ? Math.Max(0, clock.Now - active.SliceSince) : 0;
            return active.CommittedElapsed + live;
        }
    }

    /// <summary>Total flat map distance covered on this trip up to <see cref="Clock.Now"/>, in metres.</summary>
    public double Distance
    {
        get
        {
            if (active is null) return 0;
            double live = phase == TravelPhase.Moving ? Math.Abs(active.Course.At(clock.Now) - active.SliceMetres) : 0;
            return active.CommittedDistance + live;
        }
    }

    /// <summary>Total named costs incurred along this trip up to <see cref="Clock.Now"/> (committed plus the live slice).</summary>
    public IReadOnlyList<TravelCost> IncurredCosts
    {
        get
        {
            if (active is null) return [];
            List<TravelCost> copy = [.. active.CommittedCosts];
            if (active.SliceRates is { Count: > 0 } rates)
            {
                if (phase == TravelPhase.Moving)
                {
                    double dist = Math.Abs(active.Course.At(clock.Now) - active.SliceMetres);
                    double time = Math.Max(0, clock.Now - active.SliceSince);
                    TravelMath.Accrue(copy, rates, dist, time);
                }
                else if (phase == TravelPhase.Waiting)
                {
                    double time = Math.Max(0, clock.Now - active.SliceSince);
                    TravelMath.Accrue(copy, rates, distance: 0, elapsed: time);
                }
            }
            return copy;
        }
    }

    /// <summary>Amount of a single named cost incurred along this trip up to <see cref="Clock.Now"/>, without allocating.</summary>
    public double CostOf(string kind)
    {
        if (active is null) return 0;
        double total = TravelMath.CostOf(active.CommittedCosts, kind);
        if (active.SliceRates is { Count: > 0 } rates && phase is TravelPhase.Moving or TravelPhase.Waiting)
        {
            double dist = phase == TravelPhase.Moving ? Math.Abs(active.Course.At(clock.Now) - active.SliceMetres) : 0;
            double time = Math.Max(0, clock.Now - active.SliceSince);
            for (int i = 0; i < rates.Count; i++)
                if (string.Equals(rates[i].Kind, kind, StringComparison.Ordinal))
                    total += rates[i].PerMetre * dist + rates[i].PerTime * time;
        }
        return total;
    }

    /// <summary>Optional description of the active travel condition (for example "dry" or "rain"), or null.</summary>
    public string? ConditionNote => active?.ConditionNote;

    /// <summary>What the trip is doing right now. Meaningful while <see cref="IsActive"/>.</summary>
    public TravelPhase Phase => active is null ? TravelPhase.Paused : phase;

    /// <summary>Whether the traveller has already reached the destination end in the current direction (including while waiting there).</summary>
    public bool HasArrived => active is not null && arrived;

    /// <summary>What currently holds the traveller at a stop (such as a shut gate), or null.</summary>
    public Held? Held => held;

    /// <summary>The pending stop or choice awaiting the player, or null.</summary>
    public TravelStop? Pending => pending;

    /// <summary>When a bounded wait ends by the world clock, or null.</summary>
    public double? WaitUntil => waitUntil;

    /// <summary>The step-down landing currently in progress, or null.</summary>
    public TravelLanding? PendingLanding => pendingLanding;

    /// <summary>Whether a step-down landing is currently under way (including after restoring an interrupted arrival).</summary>
    public bool IsSteppingDown => pendingLanding is not null;

    /// <summary>The outcome of the last failed landing attempt, or null.</summary>
    public TripEnd? LastLanding => lastLanding;

    /// <summary>
    /// Playback speed multiplier applied by <see cref="Step"/> on top of <see cref="Clock.Pace"/> without changing
    /// <see cref="Clock.Pace"/> or travel speed. 0 pauses real-time playback without ending the trip.
    /// </summary>
    public double Playback
    {
        get => playback;
        set
        {
            CheckPlayback(value);
            playback = value;
        }
    }

    /// <summary>Optional cap on world time passed in a single <see cref="Advance"/> call. Null allows any finite advance.</summary>
    public double? MaxAdvance
    {
        get;
        set
        {
            if (value is double cap && (!(cap > 0) || double.IsInfinity(cap)))
                throw new ArgumentOutOfRangeException(nameof(value), $"MaxAdvance must be positive and finite, not {cap}.");
            field = value;
        }
    }

    /// <summary>
    /// True while a trip record exists and <see cref="RoadTravel"/> is not currently inside <see cref="Advance"/>.
    /// Register this in <see cref="PlayTime.Holds"/> (or <see cref="ITimeRules.HeldBy"/>) so ordinary <see cref="Clock.Step"/>
    /// never runs concurrently with map travel and browsing or pausing passes no time.
    /// </summary>
    public bool HoldsPlay => active is not null && !advancing;

    /// <summary>
    /// True while ground loading or placement must hold world time: during a step-down <see cref="Places.Trip"/> (including
    /// immediately after restoring an interrupted arrival) while travelling, or <see cref="Crossings.HoldsWorld"/> when on foot.
    /// </summary>
    public bool HoldsLoading => active is not null
        ? pendingLanding is not null || crossings.UnderWay is { HoldsWorld: true }
        : crossings.HoldsWorld;

    /// <summary>
    /// The next world-clock moment at which this trip reaches a gate, condition change, leg end, or destination,
    /// or null when not moving or waiting for a condition change.
    /// </summary>
    public double? NextAt
    {
        get
        {
            if (active is null) return null;
            if (phase == TravelPhase.Moving)
            {
                double? stop = active.Course.NextWhenMoving;
                double? cond = active.NextConditionAt;
                if (stop is null) return cond;
                return cond is double c && c < stop.Value ? c : stop;
            }
            if (phase == TravelPhase.Waiting)
            {
                return active.NextConditionAt is double wc && (waitUntil is not double end || wc < end) ? wc : null;
            }
            return null;
        }
    }

    /// <summary>Current metres along the road while <see cref="IsActive"/>, or null when on foot.</summary>
    public double? Metres => active is null ? null : At(clock.Now);

    /// <summary>Metres along the road at <paramref name="moment"/>.</summary>
    public double At(double moment) => active is null
        ? throw new InvalidOperationException("No player road trip is active.")
        : phase == TravelPhase.Moving ? active.Course.At(moment) : active.Course.Metres;

    /// <summary>
    /// The single authoritative answer to where the player is: the trip record's spot while a trip exists (including while
    /// stepping down until actually placed), or the player's body spot in the roster when on foot.
    /// </summary>
    public Spot Where() => Where(clock.Now);

    /// <summary>Where the player is at <paramref name="moment"/>: from the trip record while active, or from the body on foot.</summary>
    public Spot Where(double moment) => active is null
        ? roster.Where(player)!.Value
        : active.Course.SpotAt(phase == TravelPhase.Moving ? active.Course.At(moment) : active.Course.Metres);

    /// <summary>Explains the active road trip for the developer inspector.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (of.Who != player || active is not { } current) return;
        RoadCourse course = current.Course;
        double metres = phase == TravelPhase.Moving ? course.At(of.Now) : course.Metres;
        string way = course.Direction == RoadDirection.Forward ? "forward" : "back";
        string legNote = current.Legs.Count > 1 ? $", leg {current.LegIndex + 1} of {current.Legs.Count}" : "";
        string destNote = current.Goal is not null ? $", bound for {current.Goal}" : "";
        of.Add(About.Where, $"{metres:0} of {course.Road.Length:0} m along {course.Road.Name} ({way}, {phase.ToString().ToLowerInvariant()}{legNote}{destNote})");
        if (pendingLanding is TravelLanding land) of.Add(About.Does, $"stepping down to {land.To.Place}");
        else if (held is Held blocked) of.Add(About.Why, $"stopped at {blocked.By}");
        else if (pending is TravelStop stop) of.Add(About.Why, stop.Why);
        if (current.ConditionNote is string note) of.Add(About.Why, $"conditions: {note} ({course.Speed:0.##} m/s)");
        IReadOnlyList<TravelCost> costs = IncurredCosts;
        if (costs.Count > 0) of.Add(About.Why, $"costs so far: {TravelMath.FormatCosts(costs)}");
        if (NextAt is double at)
        {
            string what = phase == TravelPhase.Waiting
                ? "conditions change"
                : current.NextConditionAt is double ca && ca < course.NextWhenMoving
                    ? "conditions change"
                    : course.NextGate is Gate gate
                        ? gate.Name
                        : current.LegIndex + 1 < current.Legs.Count
                            ? current.Legs[current.LegIndex].ViaJunction ?? "the next road"
                            : "the end of the road";
            of.Add(About.Next, $"reaches {what} at {of.Time(at)}");
        }
        else if (phase == TravelPhase.Waiting && waitUntil is double until)
        {
            of.Add(About.Next, $"waits until {of.Time(until)}");
        }
    }

    /// <summary>
    /// Begins a road trip at either end or midway along <paramref name="road"/> in <paramref name="direction"/>.
    /// Puts live wagons back on their roads first and notifies <see cref="ITravelRules.LeftScene"/>.
    /// The player remains present in the roster with the same identity and belongings.
    /// Returns why <see cref="ITravelRules.RefusesToGo"/> refused setting out (leaving everything unchanged), or null when started.
    /// </summary>
    public string? SetOut(
        Road road,
        RoadDirection direction,
        double speed,
        double? startMetres = null,
        bool paused = false,
        double playback = 1,
        int? passed = null)
    {
        ArgumentNullException.ThrowIfNull(road);
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        CheckTravelSpeed(speed);
        CheckPlayback(playback);
        double metres = startMetres ?? (direction == RoadDirection.Forward ? 0 : road.Length);
        if (!double.IsFinite(metres) || metres < 0 || metres > road.Length)
            throw new ArgumentOutOfRangeException(nameof(startMetres), $"Start metres {metres} lies outside '{road.Name}' (0..{road.Length}).");
        double end = direction == RoadDirection.Forward ? road.Length : 0;
        return BeginTrip([new RouteLeg(road, metres, end, direction)], speed, paused, playback, passed, destination: null);
    }

    /// <summary>
    /// Begins a multi-leg road trip following <paramref name="legs"/>. Uses <see cref="ITravelRules.ActualConditionAt"/> when
    /// implemented, or falls back to <paramref name="speed"/>.
    /// Returns why <see cref="ITravelRules.RefusesToGo"/> refused setting out (leaving everything unchanged), or null when started.
    /// </summary>
    public string? SetOut(
        IReadOnlyList<RouteLeg> legs,
        double? speed = null,
        bool paused = false,
        double playback = 1,
        int? passed = null,
        string? destination = null)
    {
        ArgumentNullException.ThrowIfNull(legs);
        if (speed is double s) CheckTravelSpeed(s);
        CheckPlayback(playback);
        return BeginTrip(legs, speed, paused, playback, passed, destination);
    }

    /// <summary>
    /// Begins a multi-leg road trip following a <see cref="RoutePreview"/> produced by <see cref="RoadNetwork.Routes(OnRoad, OnRoad, double, IRoutePolicy, int)"/>.
    /// Actual movement always consults <see cref="ITravelRules.MayPass"/> and <see cref="ITravelRules.ActualConditionAt"/>.
    /// Returns why <see cref="ITravelRules.RefusesToGo"/> refused setting out (leaving everything unchanged), or null when started.
    /// </summary>
    public string? SetOut(
        RoutePreview route,
        bool paused = false,
        double playback = 1,
        int? passed = null,
        string? destination = null)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (route.Legs.Count == 0)
            throw new ArgumentException("Cannot set out on an empty route; the traveller is already at the destination.", nameof(route));
        CheckPlayback(playback);
        double? fallback = route.Legs[0].Slices.Count > 0 ? route.Legs[0].Slices[0].Speed : null;
        return BeginTrip(route.RouteLegs, fallback, paused, playback, passed, destination);
    }

    /// <summary>
    /// Handles gate checks, mid-leg condition changes, leg transitions, and arrivals due by <paramref name="moment"/>.
    /// Tie-breaking order at the same moment is always: gate, condition, arrival.
    /// Register on the <see cref="Clock"/> list after gates so gates closing or opening at the same moment take effect first.
    /// </summary>
    public void SettleAt(double moment)
    {
        int guard = 0;
        while (active is not null)
        {
            if (++guard > 10_000)
                throw new InvalidOperationException("RoadTravel.SettleAt exceeded iteration guard; check TravelCondition.Until progress.");

            if (phase == TravelPhase.Waiting)
            {
                if (active.NextConditionAt is double wu && wu <= moment && (waitUntil is not double end || wu < end))
                {
                    CommitWaitingSlice(wu);
                    ApplyWaitingCondition(wu);
                    continue;
                }
                break;
            }

            if (phase != TravelPhase.Moving) break;

            RoadCourse course = active.Course;
            if (course.NextWhenMoving is not double stopAt) break;
            double? condAt = active.NextConditionAt;
            double nextAt = condAt is double ca && ca < stopAt ? ca : stopAt;
            if (nextAt > moment) break;

            // Tie order: 1. Gate
            if (course.NextGate is Gate gate && !(condAt < stopAt))
            {
                if (rules.MayPass(course, gate, stopAt))
                {
                    if (condAt is double changeAt && changeAt == stopAt && Math.Abs(gate.Metres - course.Destination) > TravelMath.SameMetres)
                    {
                        CommitMovingSlice(gate.Metres, stopAt);
                        active.Course = course.PassGate().Stand(gate.Metres, stopAt);
                        ApplyMovingCondition(gate.Metres, stopAt, notify: true);
                    }
                    else
                    {
                        active.Course = course.PassGate();
                    }
                    continue;
                }

                CommitMovingSlice(gate.Metres, stopAt);
                active.Course = course.Stand(gate.Metres, stopAt);
                ClearSliceCondition(gate.Metres, stopAt);
                held = new Held(Roads.Halt.Gate, gate.Name);
                pending = new TravelStop(gate.Name, $"Stopped at {gate.Name}.", stopAt);
                phase = TravelPhase.Blocked;
                rules.Blocked(active.Course, gate, stopAt);
                if (!clock.Interrupt(gate.Name, pending.Why))
                {
                    passage?.GiveUp();
                    passage = null;
                }
                return;
            }

            // Tie order: 2. Condition change strictly before stop
            if (condAt is double change && change < stopAt)
            {
                double newMetres = active.NextConditionSnapMetres ?? course.At(change);
                CommitMovingSlice(newMetres, change);
                active.Course = course.Stand(newMetres, change);
                ApplyMovingCondition(newMetres, change, notify: true);
                continue;
            }

            // Tie order: 3. Leg end / Arrival (with condition firing right before arrival on a tie)
            CommitMovingSlice(course.Destination, stopAt);
            bool conditionTied = condAt is double tiedAt && tiedAt == stopAt;

            if (active.LegIndex + 1 < active.Legs.Count)
            {
                RouteLeg completed = active.Legs[active.LegIndex];
                active.LegIndex++;
                RouteLeg nextLeg = active.Legs[active.LegIndex];
                CommitEntryCosts(nextLeg, stopAt);
                TravelCondition? nextCond = rules.ActualConditionAt(nextLeg.Road, nextLeg.Direction, nextLeg.FromMetres, stopAt);
                double nextSpeed = nextCond?.Speed ?? course.Speed;
                int nextPassed = nextLeg.Road.PassedAt(nextLeg.FromMetres, nextLeg.Direction);
                active.Course = new RoadCourse(nextLeg.Road, nextLeg.FromMetres, stopAt, nextSpeed, nextPassed, nextLeg.Direction, nextLeg.ToMetres);
                SetMovingSliceState(nextLeg.FromMetres, stopAt, nextCond);
                if (conditionTied && nextCond is TravelCondition nc) rules.ConditionChanged(active.Course, nc, stopAt);
                rules.ChangedLeg(completed, nextLeg, stopAt);
                continue;
            }

            active.Course = course.Stand(course.Destination, stopAt);
            ClearSliceCondition(course.Destination, stopAt);
            if (conditionTied && rules.ActualConditionAt(course.Road, course.Direction, course.Destination, stopAt) is TravelCondition endCond)
            {
                active.ConditionNote = endCond.Note;
                rules.ConditionChanged(active.Course, endCond, stopAt);
            }
            arrived = true;
            held = null;
            pending = new TravelStop("arrived", $"Arrived at the end of {course.Road.Name}.", stopAt);
            phase = TravelPhase.Arrived;
            passage?.Finish();
            passage = null;
            rules.Arrived(active.Course, stopAt);
            return;
        }
    }

    /// <summary>
    /// Advances a moving or waiting trip by at most <paramref name="worldTime"/> units of world time on a bounded
    /// <see cref="Clock.Pass"/> slice. Consumes no time while paused, browsing, blocked, arrived, or stepping down.
    /// </summary>
    public TravelStep Advance(double worldTime)
    {
        if (!double.IsFinite(worldTime) || worldTime < 0)
            throw new ArgumentOutOfRangeException(nameof(worldTime), $"Advance must be finite and non-negative, not {worldTime}.");
        RequireActive();
        if (advancing) throw new InvalidOperationException("Road travel is already advancing.");
        if (pendingLanding is not null || crossings.UnderWay is { HoldsWorld: true })
            return new TravelStep(Passing.Held, 0, phase, pending);
        if (phase is not (TravelPhase.Moving or TravelPhase.Waiting))
            return new TravelStep(Passing.Stopped, 0, phase, pending);
        if (worldTime == 0 && !(NextAt <= clock.Now) && !(phase == TravelPhase.Waiting && RemainingWait() <= 0))
            return new TravelStep(Passing.GoesOn, 0, phase, pending);

        double piece = MaxAdvance is double cap ? Math.Min(worldTime, cap) : worldTime;
        if (phase == TravelPhase.Waiting && RemainingWait() is double remaining)
            piece = Math.Min(piece, remaining);

        EnsurePassage();
        double before = clock.Now;
        Passing outcome = PassBounded(piece);
        double elapsed = clock.Now - before;
        FinishPass(outcome);
        ApplyDeferred();
        return new TravelStep(outcome, elapsed, phase, pending);
    }

    /// <summary>
    /// Advances a moving or waiting trip by <paramref name="realSeconds"/> scaled by <see cref="Clock.Pace"/> and
    /// <see cref="Playback"/> without changing <see cref="Clock.Pace"/>. Re-issues any interrupted landing after a reload.
    /// </summary>
    public TravelStep Step(double realSeconds)
    {
        if (!double.IsFinite(realSeconds) || realSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(realSeconds), $"Real seconds must be finite and non-negative, not {realSeconds}.");
        RequireActive();
        if (pendingLanding is not null && crossings.UnderWay is null) ContinueLanding();
        if (pendingLanding is not null || crossings.UnderWay is { HoldsWorld: true })
            return new TravelStep(Passing.Held, 0, phase, pending);
        if (phase is not (TravelPhase.Moving or TravelPhase.Waiting) || playback == 0 || realSeconds == 0)
            return new TravelStep(phase is TravelPhase.Moving or TravelPhase.Waiting ? Passing.GoesOn : Passing.Stopped, 0, phase, pending);
        return Advance(realSeconds * clock.Pace * playback);
    }

    /// <summary>
    /// Re-evaluates actual travel conditions at <see cref="Clock.Now"/> (for instance after a dynamic weather or load change),
    /// committing elapsed time and costs up to now before switching speed or cost rates.
    /// </summary>
    public void RefreshCondition()
    {
        RequireActive();
        if (pendingLanding is not null) return;
        if (phase == TravelPhase.Moving)
        {
            double now = clock.Now;
            double here = active.Course.At(now);
            CommitMovingSlice(here, now);
            active.Course = active.Course.Stand(here, now);
            ApplyMovingCondition(here, now, notify: true);
        }
        else if (phase == TravelPhase.Waiting)
        {
            double now = clock.Now;
            CommitWaitingSlice(now);
            ApplyWaitingCondition(now);
        }
    }

    /// <summary>
    /// Halts the trip at the current position and moment. If called while advancing, honours all events due at the current
    /// moment before stopping.
    /// </summary>
    public void Halt(string? why = null)
    {
        RequireActive();
        RefuseWhileLanding("halt");
        if (advancing)
        {
            QueueDeferred(new DeferredRequest(RequestKind.Halt, Why: why));
            return;
        }
        if (SettleNow(out _)) return;
        if (active is null || pendingLanding is not null) return;
        if (phase == TravelPhase.Moving)
        {
            double here = active.Course.At(clock.Now);
            CommitMovingSlice(here, clock.Now);
            active.Course = active.Course.Stand(here, clock.Now);
            ClearSliceCondition(here, clock.Now);
            passage?.Wait();
            phase = TravelPhase.Paused;
            pending = why is null ? null : new TravelStop("halt", why, clock.Now);
        }
        else if (phase == TravelPhase.Waiting)
        {
            CommitWaitingSlice(clock.Now);
            ClearSliceCondition(active.Course.Metres, clock.Now);
            ClosePassage();
            waitUntil = null;
            phase = RestPhase();
            if (why is not null && phase == TravelPhase.Paused) pending = new TravelStop("halt", why, clock.Now);
        }
        else if (phase == TravelPhase.Paused && why is not null)
        {
            pending = new TravelStop("halt", why, clock.Now);
        }
    }

    /// <summary>
    /// Waits in place on the road: subsequent <see cref="Advance"/> or <see cref="Step"/> calls advance the world clock only
    /// without moving the traveller. Pass a finite positive <paramref name="duration"/> for a bounded wait, or null to wait
    /// until halted, resumed, reversed, rerouted, stepped down, or interrupted.
    /// Returns why <see cref="ITravelRules.RefusesToGo"/> refused going on (leaving everything unchanged), or null when waiting.
    /// </summary>
    public string? Wait(double? duration = null)
    {
        RequireActive();
        RefuseWhileLanding("wait");
        if (duration is double length && (!(length > 0) || double.IsInfinity(length)))
            throw new ArgumentOutOfRangeException(nameof(duration), $"Wait duration must be positive and finite, not {length}.");
        if (advancing)
        {
            QueueDeferred(new DeferredRequest(RequestKind.Wait, Duration: duration));
            return null;
        }
        if (rules.RefusesToGo(settingOut: false) is string why) return why;
        if (SettleNow(out string? stopped)) return stopped;
        if (active is null || pendingLanding is not null) return null;
        if (phase == TravelPhase.Moving)
        {
            double here = active.Course.At(clock.Now);
            CommitMovingSlice(here, clock.Now);
            active.Course = active.Course.Stand(here, clock.Now);
        }
        else if (phase == TravelPhase.Waiting)
        {
            CommitWaitingSlice(clock.Now);
        }
        ClosePassage();
        phase = TravelPhase.Waiting;
        waitUntil = duration is double len ? clock.Now + len : null;
        pending = null;
        lastLanding = null;
        active.SliceMetres = active.Course.Metres;
        active.SliceSince = clock.Now;
        ApplyWaitingCondition(clock.Now);
        passage = clock.Begin(rules.WaitingDoing, duration);
        OnGoingOn?.Invoke();
        return null;
    }

    /// <summary>
    /// Resumes moving along the remaining route. Returns false if already at the destination end
    /// (<see cref="TravelPhase.Arrived"/>), where the player must reverse, reroute, or step down,
    /// or if <see cref="ITravelRules.RefusesToGo"/> refuses going on.
    /// </summary>
    public bool Resume() => Resume(out _);

    /// <summary>
    /// Resumes moving along the remaining route, setting <paramref name="refusal"/> when <see cref="ITravelRules.RefusesToGo"/>
    /// refuses going on.
    /// </summary>
    public bool Resume(out string? refusal)
    {
        RequireActive();
        RefuseWhileLanding("resume");
        if (advancing) throw new InvalidOperationException("Cannot resume while road travel is already advancing.");
        if (phase == TravelPhase.Arrived || arrived)
        {
            refusal = null;
            return false;
        }
        if (phase == TravelPhase.Moving)
        {
            refusal = null;
            return true;
        }
        if (rules.RefusesToGo(settingOut: false) is string why)
        {
            refusal = why;
            return false;
        }
        if (phase == TravelPhase.Waiting)
        {
            if (SettleNow(out string? stopped))
            {
                refusal = stopped;
                return false;
            }
            if (active is null || pendingLanding is not null)
            {
                refusal = null;
                return false;
            }
            CommitWaitingSlice(clock.Now);
            ClosePassage();
            waitUntil = null;
        }
        held = null;
        pending = null;
        lastLanding = null;
        active.Course = active.Course.Stand(active.Course.Metres, clock.Now);
        ApplyMovingCondition(active.Course.Metres, clock.Now, notify: false);
        phase = TravelPhase.Moving;
        EnsurePassage();
        OnGoingOn?.Invoke();
        refusal = null;
        return true;
    }

    /// <summary>
    /// Turns around to face and travel the opposite way along the current road, preserving which side of every gate the traveller
    /// stands on, as well as elapsed time and costs already incurred. By default (<paramref name="resume"/> = null), keeps moving
    /// if already moving and stays paused otherwise.
    /// Returns why <see cref="ITravelRules.RefusesToGo"/> refused going on (leaving everything unchanged), or null on success.
    /// </summary>
    public string? Reverse(bool? resume = null)
    {
        RequireActive();
        RefuseWhileLanding("reverse");
        if (advancing)
        {
            QueueDeferred(new DeferredRequest(RequestKind.Reverse, Resume: resume ?? (phase == TravelPhase.Moving)));
            return null;
        }
        if (rules.RefusesToGo(settingOut: false) is string why) return why;
        if (SettleNow(out string? stopped)) return stopped;
        if (active is null || pendingLanding is not null) return null;
        bool wasMoving = phase == TravelPhase.Moving;
        if (wasMoving) CommitMovingSlice(active.Course.At(clock.Now), clock.Now);
        else if (phase == TravelPhase.Waiting)
        {
            CommitWaitingSlice(clock.Now);
            ClosePassage();
            waitUntil = null;
        }
        RoadCourse reversed = active.Course.Reverse(clock.Now, moving: wasMoving);
        active.Course = reversed;
        active.Legs = [new RouteLeg(reversed.Road, reversed.Metres, reversed.Destination, reversed.Direction)];
        active.LegIndex = 0;
        active.Goal = null;
        arrived = false;
        held = null;
        pending = null;
        lastLanding = null;
        bool go = resume ?? wasMoving;
        if (go)
        {
            ApplyMovingCondition(reversed.Metres, clock.Now, notify: false);
            phase = TravelPhase.Moving;
            EnsurePassage();
        }
        else
        {
            ClearSliceCondition(reversed.Metres, clock.Now);
            phase = TravelPhase.Paused;
            passage?.Wait();
        }
        OnGoingOn?.Invoke();
        return null;
    }

    /// <summary>
    /// Replaces the remaining route from the traveller's current spot (for example choosing another way at a fork,
    /// changing destination, or detouring after discovering a closed gate) without resetting elapsed time, distance,
    /// or costs already incurred.
    /// Returns why <see cref="ITravelRules.RefusesToGo"/> refused going on (leaving everything unchanged), or null on success.
    /// </summary>
    public string? Reroute(RoutePreview route, bool? resume = null, string? destination = null)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (route.Legs.Count == 0)
            throw new ArgumentException("Cannot reroute onto an empty route.", nameof(route));
        return Reroute(route.RouteLegs, resume, destination);
    }

    /// <summary>
    /// Replaces the remaining legs from the traveller's current spot without resetting elapsed time, distance,
    /// or costs already incurred.
    /// Returns why <see cref="ITravelRules.RefusesToGo"/> refused going on (leaving everything unchanged), or null on success.
    /// </summary>
    public string? Reroute(IReadOnlyList<RouteLeg> remaining, bool? resume = null, string? destination = null)
    {
        ArgumentNullException.ThrowIfNull(remaining);
        if (remaining.Count == 0)
            throw new ArgumentException("A route needs at least one leg.", nameof(remaining));
        ValidateConnectedLegs(remaining);
        RequireActive();
        RefuseWhileLanding("reroute");
        if (advancing)
        {
            QueueDeferred(new DeferredRequest(RequestKind.Reroute, Resume: resume ?? (phase == TravelPhase.Moving), Legs: [.. remaining], Destination: destination));
            return null;
        }
        if (rules.RefusesToGo(settingOut: false) is string why) return why;
        if (SettleNow(out string? stopped)) return stopped;
        if (active is null || pendingLanding is not null) return null;

        bool wasMoving = phase == TravelPhase.Moving;
        double now = clock.Now;
        double here = wasMoving ? active.Course.At(now) : active.Course.Metres;
        if (wasMoving) CommitMovingSlice(here, now);
        else if (phase == TravelPhase.Waiting)
        {
            CommitWaitingSlice(now);
            ClosePassage();
            waitUntil = null;
        }

        RoadCourse prior = active.Course;
        RouteLeg first = remaining[0];
        bool sameRoadPos = first.Road == prior.Road && Math.Abs(first.FromMetres - here) <= TravelMath.SameMetres;
        if (!sameRoadPos)
        {
            Spot currentSpot = prior.SpotAt(here);
            Spot nextSpot = first.Road.At(first.FromMetres, first.Direction);
            if (!string.Equals(currentSpot.Place, nextSpot.Place, StringComparison.Ordinal)
                || Road.Flat(currentSpot.Feet, nextSpot.Feet) > SameSpotTolerance)
            {
                throw new ArgumentException(
                    $"New route begins at '{first.Road.Name}' {first.FromMetres:0.##} m, which does not match where the traveller stands ('{prior.Road.Name}' {here:0.##} m).",
                    nameof(remaining));
            }
        }

        int startPassed = sameRoadPos ? prior.Passed : first.Road.PassedAt(first.FromMetres, first.Direction);
        active.Legs = [.. remaining];
        active.LegIndex = 0;
        if (destination is not null) active.Goal = destination;
        arrived = false;
        held = null;
        pending = null;
        lastLanding = null;

        CommitEntryCosts(first, now);
        TravelCondition? cond = rules.ActualConditionAt(first.Road, first.Direction, first.FromMetres, now);
        double speed = cond?.Speed ?? prior.Speed;
        active.Course = new RoadCourse(first.Road, first.FromMetres, now, speed, startPassed, first.Direction, first.ToMetres);

        bool go = resume ?? wasMoving;
        if (go)
        {
            SetMovingSliceState(first.FromMetres, now, cond);
            phase = TravelPhase.Moving;
            EnsurePassage();
        }
        else
        {
            ClearSliceCondition(first.FromMetres, now);
            active.ConditionNote = cond?.Note;
            phase = TravelPhase.Paused;
            passage?.Wait();
        }
        OnGoingOn?.Invoke();
        return null;
    }

    /// <summary>
    /// Tells the trip that something holding it up (such as a gate that just opened) may now be clear.
    /// Never starts moving on its own; clears the hold and, if on an open-ended wait, interrupts the wait at the current moment.
    /// </summary>
    public bool TryAgain(string what)
    {
        if (active is null || held is not { Kind: Roads.Halt.Gate } current || current.By != what) return false;
        held = null;
        if (phase == TravelPhase.Blocked)
        {
            phase = TravelPhase.Paused;
            if (pending?.By == what) pending = null;
        }
        else if (phase == TravelPhase.Waiting && waitUntil is null && advancing)
        {
            clock.Interrupt(what, $"{what} is open.");
        }
        return true;
    }

    /// <summary>
    /// Steps down into live play at <paramref name="to"/> (or the current road spot) via a <see cref="Places.Trip"/> with
    /// <see cref="Places.Trip.HoldsWorld"/> = true. Leaves the trip record authoritative until the player is actually placed;
    /// a failed landing preserves progress so the player can retry or reload and retry.
    /// </summary>
    public string? StepDown(Spot? to = null, string? why = null)
    {
        RequireActive();
        string reason = why ?? rules.StepDownWhy;
        if (OnRefuseStepDown?.Invoke(reason) is string blockedBefore) return blockedBefore;
        if (advancing)
        {
            QueueDeferred(new DeferredRequest(RequestKind.StepDown, Why: reason, Spot: to));
            return null;
        }
        if (pendingLanding is not null) return ContinueLanding();
        SettleNow(out _);
        if (active is null) return null;
        if (pendingLanding is not null) return ContinueLanding();
        if (OnRefuseStepDown?.Invoke(reason) is string blockedAfter) return blockedAfter;
        if (phase == TravelPhase.Moving)
        {
            double here = active.Course.At(clock.Now);
            CommitMovingSlice(here, clock.Now);
            active.Course = active.Course.Stand(here, clock.Now);
            ClearSliceCondition(here, clock.Now);
            passage?.Wait();
            phase = TravelPhase.Paused;
        }
        else if (phase == TravelPhase.Waiting)
        {
            CommitWaitingSlice(clock.Now);
            ClearSliceCondition(active.Course.Metres, clock.Now);
            ClosePassage();
            waitUntil = null;
            phase = RestPhase();
        }

        Spot target = to ?? active.Course.SpotAt(active.Course.Metres);
        return AskLanding(new TravelLanding(reason, target));
    }

    /// <summary>
    /// Re-issues a step-down <see cref="Places.Trip"/> that was in flight when the game was saved and restored.
    /// Call from the game's loading/meanwhile update before <see cref="Crossings.Step"/>.
    /// </summary>
    public string? ContinueLanding()
    {
        if (active is null || pendingLanding is not { } landing || crossings.UnderWay is not null) return null;
        return AskLanding(landing);
    }

    /// <summary>Cancels an in-flight step-down landing, keeping the trip record and progress intact.</summary>
    public bool CancelLanding(string why = "cancelled")
    {
        if (pendingLanding is null) return false;
        if (crossings.UnderWay is not null) return crossings.CallOff(why);
        TravelLanding was = pendingLanding;
        CompleteLanding(was, new TripEnd(TripOutcome.CalledOff, why));
        return true;
    }

    /// <summary>
    /// Aborts an active road trip cleanly without stepping down onto the road (for example when defeated or captured during
    /// travel and <see cref="Places.DefeatRecovery"/> takes over). Cancels any in-flight landing, gives up the open clock
    /// passage, clears the trip record so <see cref="HoldsPlay"/> and <see cref="HoldsLoading"/> release, and notifies any
    /// attached meeting handler.
    /// </summary>
    public bool Abort(string why = "aborted")
    {
        if (active is null) return false;
        if (advancing) throw new InvalidOperationException("Cannot abort road travel while mid-advance.");
        if (pendingLanding is not null && crossings.UnderWay is not null)
            crossings.CallOff(why);
        Passage? open = passage;
        active = null;
        phase = TravelPhase.Paused;
        held = null;
        pending = null;
        waitUntil = null;
        pendingLanding = null;
        arrived = false;
        deferred = null;
        passage = null;
        open?.GiveUp();
        OnGoingOn?.Invoke();
        return true;
    }

    /// <summary>Everything worth saving of an active road trip, or null when the player is on foot.</summary>
    public TravelState? Read()
    {
        if (advancing) throw new InvalidOperationException("Cannot save while road travel is mid-step.");
        if (active is null) return null;
        RoadCourse c = active.Course;
        double defaultDest = c.Direction == RoadDirection.Forward ? c.Road.Length : 0;
        bool hasMultiLeg = active.Legs.Count > 1 || active.Goal is not null || Math.Abs(c.Destination - defaultDest) > TravelMath.SameMetres;
        return new TravelState(c.Road.Name, c.Metres, c.Since, c.Speed, c.Passed, c.Direction, phase)
        {
            Held = held,
            Pending = pending,
            WaitUntil = waitUntil,
            Playback = playback,
            Landing = pendingLanding,
            LastLanding = lastLanding,
            Arrived = arrived,
            Destination = Math.Abs(c.Destination - defaultDest) > TravelMath.SameMetres ? c.Destination : null,
            Legs = hasMultiLeg ? [.. active.Legs.Select(l => l.Read())] : null,
            LegIndex = hasMultiLeg ? active.LegIndex : 0,
            Goal = active.Goal,
            Elapsed = active.CommittedElapsed,
            Distance = active.CommittedDistance,
            Costs = active.CommittedCosts.Count > 0 ? [.. active.CommittedCosts] : null,
            SliceMetres = active.SliceMetres != c.Metres ? active.SliceMetres : null,
            SliceSince = active.SliceSince != c.Since ? active.SliceSince : null,
            SliceRates = active.SliceRates is { Count: > 0 } rates ? [.. rates] : null,
            ConditionUntil = active.ConditionUntil,
            ConditionUntilMetres = active.ConditionUntilMetres,
            ConditionNote = active.ConditionNote,
        };
    }

    /// <summary>Restores a saved road trip alongside the restored clock without charging time or repeating arrivals or costs.</summary>
    public void Restore(TravelState? saved, Func<string, Road> roads)
    {
        ArgumentNullException.ThrowIfNull(roads);
        if (active is not null) throw new InvalidOperationException("A player road trip is already active. Restore into a fresh RoadTravel.");
        if (saved is null) return;
        CheckTravelSpeed(saved.Speed);
        CheckPlayback(saved.Playback);
        if (!Enum.IsDefined(saved.Phase)) throw new ArgumentOutOfRangeException(nameof(saved), $"Unknown travel phase '{saved.Phase}'.");
        if (!Enum.IsDefined(saved.Direction)) throw new ArgumentOutOfRangeException(nameof(saved), $"Unknown road direction '{saved.Direction}'.");
        Road road = roads(saved.Road) ?? throw new ArgumentException($"No road named '{saved.Road}' was supplied.", nameof(roads));
        if (!double.IsFinite(saved.Metres) || saved.Metres < 0 || saved.Metres > road.Length)
            throw new ArgumentOutOfRangeException(nameof(saved), $"Saved metres {saved.Metres} lies outside '{road.Name}' (0..{road.Length}).");
        if (saved.WaitUntil is double until && !double.IsFinite(until))
            throw new ArgumentOutOfRangeException(nameof(saved), $"Saved WaitUntil must be finite, not {until}.");
        if (!double.IsFinite(saved.Elapsed) || saved.Elapsed < 0)
            throw new ArgumentOutOfRangeException(nameof(saved), $"Saved Elapsed must be finite and non-negative, not {saved.Elapsed}.");
        if (!double.IsFinite(saved.Distance) || saved.Distance < 0)
            throw new ArgumentOutOfRangeException(nameof(saved), $"Saved Distance must be finite and non-negative, not {saved.Distance}.");

        double destination = saved.Destination ?? (saved.Direction == RoadDirection.Forward ? road.Length : 0);
        // Moving saves preserve the course's historical (Metres, Since) anchor across passed gates so later appointments keep full precision.
        RoadCourse course = new(road, saved.Metres, saved.Since, saved.Speed, saved.Passed, saved.Direction, destination);

        List<RouteLeg> legs;
        int legIndex;
        if (saved.Legs is { Count: > 0 } savedLegs)
        {
            legs = [.. savedLegs.Select(l => RouteLeg.Restore(l, roads))];
            if (saved.LegIndex < 0 || saved.LegIndex >= legs.Count)
                throw new ArgumentOutOfRangeException(nameof(saved), $"Saved LegIndex {saved.LegIndex} is out of range for {legs.Count} legs.");
            legIndex = saved.LegIndex;
        }
        else
        {
            legs = [new RouteLeg(road, saved.Metres, destination, saved.Direction)];
            legIndex = 0;
        }

        Active restored = new(course, legs, legIndex, saved.Goal)
        {
            CommittedElapsed = saved.Elapsed,
            CommittedDistance = saved.Distance,
            SliceMetres = saved.SliceMetres ?? saved.Metres,
            SliceSince = saved.SliceSince ?? saved.Since,
            SliceRates = saved.SliceRates,
            ConditionUntil = saved.ConditionUntil,
            ConditionUntilMetres = saved.ConditionUntilMetres,
            ConditionNote = saved.ConditionNote,
        };
        if (saved.Costs is not null) TravelMath.AddCosts(restored.CommittedCosts, saved.Costs);

        if (saved.Phase == TravelPhase.Moving)
        {
            (restored.NextConditionAt, restored.NextConditionSnapMetres) =
                TravelMath.NextConditionChange(course, saved.ConditionUntil, saved.ConditionUntilMetres);
        }
        else if (saved.Phase == TravelPhase.Waiting)
        {
            restored.NextConditionAt = TravelMath.NextWaitingChange(restored.SliceSince, saved.ConditionUntil);
        }

        active = restored;
        phase = saved.Phase;
        arrived = saved.Arrived || saved.Phase == TravelPhase.Arrived;
        held = saved.Held;
        pending = saved.Pending;
        waitUntil = saved.WaitUntil;
        playback = saved.Playback;
        pendingLanding = saved.Landing;
        lastLanding = saved.LastLanding;
        deferred = null;
        passage = phase switch
        {
            TravelPhase.Moving or TravelPhase.Paused or TravelPhase.Blocked when clock.Passage?.Doing == rules.MovingDoing => clock.Passage,
            TravelPhase.Waiting when clock.Passage?.Doing == rules.WaitingDoing => clock.Passage,
            _ => null,
        };
    }

    private string? BeginTrip(
        IReadOnlyList<RouteLeg> legs,
        double? fallbackSpeed,
        bool paused,
        double playback,
        int? passed,
        string? destination)
    {
        if (legs.Count == 0) throw new ArgumentException("A route needs at least one leg.", nameof(legs));
        ValidateConnectedLegs(legs);
        if (active is not null) throw new InvalidOperationException("A player road trip is already active.");
        if (clock.Passage is not null) throw new InvalidOperationException("Another passage is already open on the clock.");

        RouteLeg first = legs[0];
        int gateCount = passed ?? first.Road.PassedAt(first.FromMetres, first.Direction);
        ValidatePassed(first.Road, first.FromMetres, gateCount);

        double now = clock.Now;
        TravelCondition? condition = rules.ActualConditionAt(first.Road, first.Direction, first.FromMetres, now);
        double speed = condition?.Speed ?? fallbackSpeed
            ?? throw new InvalidOperationException("Supply a positive travel speed or implement ITravelRules.ActualConditionAt.");
        CheckTravelSpeed(speed);

        if (rules.RefusesToGo(settingOut: true) is string refused) return refused;

        journeys?.BackToTheRoad();
        RoadCourse course = new(first.Road, first.FromMetres, now, speed, gateCount, first.Direction, first.ToMetres);
        active = new Active(course, [.. legs], 0, destination);
        phase = paused ? TravelPhase.Paused : TravelPhase.Moving;
        this.playback = playback;
        (held, pending, waitUntil, pendingLanding, lastLanding, arrived, deferred) = (null, null, null, null, null, false, null);

        CommitEntryCosts(first, now);
        if (!paused) SetMovingSliceState(first.FromMetres, now, condition);
        else
        {
            ClearSliceCondition(first.FromMetres, now);
            active.ConditionNote = condition?.Note;
        }

        passage = paused ? null : clock.Begin(rules.MovingDoing, length: null);
        rules.LeftScene(course);
        return null;
    }

    private void ApplyMovingCondition(double atMetres, double atMoment, bool notify)
    {
        if (active is null) return;
        RoadCourse course = active.Course;
        TravelCondition? cond = rules.ActualConditionAt(course.Road, course.Direction, atMetres, atMoment);
        if (cond is TravelCondition actual)
        {
            active.Course = new RoadCourse(course.Road, atMetres, atMoment, actual.Speed, course.Passed, course.Direction, course.Destination);
            SetMovingSliceState(atMetres, atMoment, actual);
            if (notify) rules.ConditionChanged(active.Course, actual, atMoment);
        }
        else
        {
            SetMovingSliceState(atMetres, atMoment, null);
        }
    }

    private void SetMovingSliceState(double atMetres, double atMoment, TravelCondition? cond)
    {
        if (active is null) return;
        active.SliceMetres = atMetres;
        active.SliceSince = atMoment;
        if (cond is TravelCondition actual)
        {
            active.SliceRates = actual.Rates;
            active.ConditionUntil = actual.Until;
            active.ConditionUntilMetres = actual.UntilMetres;
            active.ConditionNote = actual.Note;
            (active.NextConditionAt, active.NextConditionSnapMetres) =
                TravelMath.NextConditionChange(active.Course, actual.Until, actual.UntilMetres);
        }
        else
        {
            active.SliceRates = null;
            active.ConditionUntil = null;
            active.ConditionUntilMetres = null;
            active.NextConditionAt = null;
            active.NextConditionSnapMetres = null;
            active.ConditionNote = null;
        }
    }

    private void ApplyWaitingCondition(double atMoment)
    {
        if (active is null) return;
        active.SliceSince = atMoment;
        TravelCondition? cond = rules.ActualWaitingConditionAt(active.Course, atMoment);
        if (cond is TravelCondition actual)
        {
            active.SliceRates = actual.Rates;
            active.ConditionUntil = actual.Until;
            active.ConditionUntilMetres = null;
            active.ConditionNote = actual.Note;
            active.NextConditionAt = TravelMath.NextWaitingChange(atMoment, actual.Until);
            active.NextConditionSnapMetres = null;
        }
        else
        {
            active.SliceRates = null;
            active.ConditionUntil = null;
            active.ConditionUntilMetres = null;
            active.NextConditionAt = null;
            active.NextConditionSnapMetres = null;
        }
    }

    private void ClearSliceCondition(double atMetres, double atMoment)
    {
        if (active is null) return;
        active.SliceMetres = atMetres;
        active.SliceSince = atMoment;
        active.SliceRates = null;
        active.ConditionUntil = null;
        active.ConditionUntilMetres = null;
        active.NextConditionAt = null;
        active.NextConditionSnapMetres = null;
    }

    private void CommitMovingSlice(double toMetres, double atMoment)
    {
        if (active is null) return;
        double dist = Math.Abs(toMetres - active.SliceMetres);
        double time = Math.Max(0, atMoment - active.SliceSince);
        active.CommittedDistance += dist;
        active.CommittedElapsed += time;
        active.SliceMetres = toMetres;
        active.SliceSince = atMoment;
        if (active.SliceRates is { Count: > 0 } rates && (dist > 0 || time > 0))
        {
            scratchCosts.Clear();
            TravelMath.Accrue(scratchCosts, rates, dist, time);
            if (scratchCosts.Count > 0)
            {
                TravelMath.AddCosts(active.CommittedCosts, scratchCosts);
                rules.CostsIncurred([.. scratchCosts], atMoment);
            }
        }
    }

    private void CommitWaitingSlice(double atMoment)
    {
        if (active is null) return;
        double time = Math.Max(0, atMoment - active.SliceSince);
        active.CommittedElapsed += time;
        active.SliceSince = atMoment;
        if (active.SliceRates is { Count: > 0 } rates && time > 0)
        {
            scratchCosts.Clear();
            TravelMath.Accrue(scratchCosts, rates, distance: 0, elapsed: time);
            if (scratchCosts.Count > 0)
            {
                TravelMath.AddCosts(active.CommittedCosts, scratchCosts);
                rules.CostsIncurred([.. scratchCosts], atMoment);
            }
        }
    }

    private void CommitEntryCosts(RouteLeg leg, double atMoment)
    {
        if (active is null) return;
        IReadOnlyList<TravelCost>? entry = rules.ActualEntryCosts(leg, atMoment);
        if (entry is not { Count: > 0 }) return;
        scratchCosts.Clear();
        TravelMath.AddCosts(scratchCosts, entry);
        if (scratchCosts.Count > 0)
        {
            TravelMath.AddCosts(active.CommittedCosts, scratchCosts);
            rules.CostsIncurred([.. scratchCosts], atMoment);
        }
    }

    private string? AskLanding(TravelLanding landing)
    {
        pendingLanding = landing;
        lastLanding = null;
        string? refused = crossings.Ask(new Places.Trip(landing.Why, landing.To)
        {
            HoldsWorld = true,
            Then = end => CompleteLanding(landing, end),
        });
        if (refused is not null)
        {
            pendingLanding = null;
            lastLanding = new TripEnd(TripOutcome.Refused, refused);
            rules.LandingFailed(lastLanding.Value);
            OnLandingFailed?.Invoke(landing, lastLanding.Value);
        }
        return refused;
    }

    private void CompleteLanding(TravelLanding landing, TripEnd end)
    {
        if (!ReferenceEquals(pendingLanding, landing)) return;
        pendingLanding = null;
        if (!end.Arrived)
        {
            lastLanding = end;
            rules.LandingFailed(end);
            OnLandingFailed?.Invoke(landing, end);
            return;
        }
        Passage? closing = passage;
        (active, passage, held, pending, waitUntil, lastLanding, arrived, deferred) = (null, null, null, null, null, null, false, null);
        closing?.GiveUp();
        Spot landed = roster.Where(player)!.Value;
        rules.SteppedDown(landed);
        OnSteppedDown?.Invoke(landing, landed);
    }

    private double? RemainingWait() => passage?.Left ?? (waitUntil is double until ? Math.Max(0, until - clock.Now) : null);

    private void EnsurePassage()
    {
        if (passage is not null) return;
        passage = phase == TravelPhase.Waiting
            ? clock.Begin(rules.WaitingDoing, waitUntil is double until ? Math.Max(0, until - clock.Now) : null)
            : clock.Begin(rules.MovingDoing, length: null);
    }

    private void ClosePassage()
    {
        if (passage is null) return;
        Passage closing = passage;
        passage = null;
        closing.GiveUp();
    }

    private Passing PassBounded(double piece)
    {
        advancing = true;
        try
        {
            return clock.Pass(piece);
        }
        finally
        {
            advancing = false;
        }
    }

    private bool SettleNow(out string? interruptedBy)
    {
        interruptedBy = null;
        if (active is null || passage is null || phase is not (TravelPhase.Moving or TravelPhase.Waiting)) return false;
        if (pendingLanding is not null || crossings.UnderWay is { HoldsWorld: true }) return true;
        Passing outcome = PassBounded(0);
        FinishPass(outcome);
        ApplyDeferred();
        if (active is null || pendingLanding is not null)
        {
            interruptedBy = pending?.Why ?? rules.RefusesToGo(settingOut: false);
            return true;
        }
        if (outcome == Passing.Stopped || rules.RefusesToGo(settingOut: false) is not null)
        {
            interruptedBy = rules.RefusesToGo(settingOut: false) ?? pending?.Why ?? clock.StoppedBy?.Why ?? "Stopped.";
            return true;
        }
        return false;
    }

    private void FinishPass(Passing outcome)
    {
        if (active is null) return;
        if (outcome == Passing.Stopped)
        {
            if (phase == TravelPhase.Moving)
            {
                double here = active.Course.At(clock.Now);
                CommitMovingSlice(here, clock.Now);
                active.Course = active.Course.Stand(here, clock.Now);
                ClearSliceCondition(here, clock.Now);
                phase = TravelPhase.Paused;
                if (deferred is null && clock.StoppedBy is Interruption by)
                    pending = new TravelStop(by.By, by.Why, clock.Now);
            }
            else if (phase == TravelPhase.Waiting)
            {
                CommitWaitingSlice(clock.Now);
                ClearSliceCondition(active.Course.Metres, clock.Now);
                ClosePassage();
                waitUntil = null;
                phase = RestPhase();
                if (deferred is null && clock.StoppedBy is Interruption by)
                    pending = new TravelStop(by.By, by.Why, clock.Now);
            }
        }
        else if (outcome == Passing.Over)
        {
            passage = null;
            if (phase == TravelPhase.Waiting)
            {
                CommitWaitingSlice(clock.Now);
                ClearSliceCondition(active.Course.Metres, clock.Now);
                waitUntil = null;
                phase = RestPhase();
            }
        }
    }

    private TravelPhase RestPhase() => arrived ? TravelPhase.Arrived : held is not null ? TravelPhase.Blocked : TravelPhase.Paused;

    private void QueueDeferred(DeferredRequest request)
    {
        deferred = request;
        clock.Interrupt("travel", request.Why ?? "Requested stop.");
    }

    private void ApplyDeferred()
    {
        if (deferred is not { } request || active is null) return;
        deferred = null;
        switch (request.Kind)
        {
            case RequestKind.Halt:
                Halt(request.Why);
                break;
            case RequestKind.Wait:
                Wait(request.Duration);
                break;
            case RequestKind.Reverse:
                Reverse(request.Resume);
                break;
            case RequestKind.Reroute:
                Reroute(request.Legs!, request.Resume, request.Destination);
                break;
            case RequestKind.StepDown:
                StepDown(request.Spot, request.Why);
                break;
        }
    }

    [MemberNotNull(nameof(active))]
    private void RequireActive()
    {
        if (active is null) throw new InvalidOperationException("No player road trip is active.");
    }

    private void RefuseWhileLanding(string action)
    {
        if (pendingLanding is not null) throw new InvalidOperationException($"Cannot {action} while stepping down.");
    }

    private static void ValidateConnectedLegs(IReadOnlyList<RouteLeg> legs)
    {
        for (int i = 0; i < legs.Count; i++)
        {
            if (legs[i].Road is null)
                throw new ArgumentException($"Route leg {i} is uninitialized.", nameof(legs));
            if (i + 1 >= legs.Count) continue;
            Spot end = legs[i].Road.At(legs[i].ToMetres, legs[i].Direction);
            Spot next = legs[i + 1].Road.At(legs[i + 1].FromMetres, legs[i + 1].Direction);
            if (!string.Equals(end.Place, next.Place, StringComparison.Ordinal)
                || Road.Flat(end.Feet, next.Feet) > SameSpotTolerance)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture,
                        $"Route leg {i} ends at '{legs[i].Road.Name}' ({legs[i].ToMetres:0.##} m) which does not meet leg {i + 1} at '{legs[i + 1].Road.Name}' ({legs[i + 1].FromMetres:0.##} m)."),
                    nameof(legs));
            }
        }
    }

    private static void CheckTravelSpeed(double speed)
    {
        if (!(speed > 0) || double.IsInfinity(speed))
            throw new ArgumentOutOfRangeException(nameof(speed), $"Travel speed must be positive and finite, not {speed}.");
    }

    private static void CheckPlayback(double value)
    {
        if (!(value >= 0) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(nameof(value), $"Playback speed must be finite and non-negative, not {value}.");
    }

    private static void ValidatePassed(Road road, double metres, int passed)
    {
        if (passed < 0 || passed > road.Gates.Count)
            throw new ArgumentOutOfRangeException(nameof(passed), $"Passed gates {passed} is out of range for '{road.Name}' ({road.Gates.Count} gates).");
        if (passed > 0 && road.Gates[passed - 1].Metres > metres)
            throw new ArgumentOutOfRangeException(nameof(passed), $"Gate '{road.Gates[passed - 1].Name}' at {road.Gates[passed - 1].Metres} m cannot already be behind {metres} m.");
        if (passed < road.Gates.Count && road.Gates[passed].Metres < metres)
            throw new ArgumentOutOfRangeException(nameof(passed), $"Gate '{road.Gates[passed].Name}' at {road.Gates[passed].Metres} m cannot still lie ahead of {metres} m.");
    }
}
