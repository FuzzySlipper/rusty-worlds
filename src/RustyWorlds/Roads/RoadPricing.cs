using System.Globalization;
using System.Text.Json.Serialization;

namespace RustyWorlds.Roads;

/// <summary>One stretch along a single <see cref="Road"/> inside a planned multi-leg journey.</summary>
public readonly record struct RouteLeg
{
    public RouteLeg(Road road, double fromMetres, double toMetres, RoadDirection direction, string? viaJunction = null)
    {
        ArgumentNullException.ThrowIfNull(road);
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (!double.IsFinite(fromMetres) || fromMetres < 0 || fromMetres > road.Length)
            throw new ArgumentOutOfRangeException(nameof(fromMetres), $"Start metres {fromMetres} lies outside '{road.Name}' (0..{road.Length}).");
        if (!double.IsFinite(toMetres) || toMetres < 0 || toMetres > road.Length)
            throw new ArgumentOutOfRangeException(nameof(toMetres), $"End metres {toMetres} lies outside '{road.Name}' (0..{road.Length}).");
        if (direction == RoadDirection.Forward && toMetres < fromMetres)
            throw new ArgumentOutOfRangeException(nameof(toMetres), $"Forward leg on '{road.Name}' cannot go from {fromMetres} to {toMetres}.");
        if (direction == RoadDirection.Backward && toMetres > fromMetres)
            throw new ArgumentOutOfRangeException(nameof(toMetres), $"Backward leg on '{road.Name}' cannot go from {fromMetres} to {toMetres}.");
        (Road, FromMetres, ToMetres, Direction, ViaJunction) = (road, fromMetres, toMetres, direction, viaJunction);
    }

    public Road Road { get; }
    public double FromMetres { get; }
    public double ToMetres { get; }
    public RoadDirection Direction { get; }

    /// <summary>The junction reached at <see cref="ToMetres"/>, if this leg ends at a named junction.</summary>
    public string? ViaJunction { get; }

    /// <summary>Flat map distance covered by this leg, in metres.</summary>
    public double Distance => Math.Abs(ToMetres - FromMetres);

    /// <summary>Plain serializable form of this leg for <see cref="TravelState"/>.</summary>
    public RouteLegState Read() => new(Road.Name, FromMetres, ToMetres, Direction, ViaJunction);

    /// <summary>Restores a leg from its saved form.</summary>
    public static RouteLeg Restore(RouteLegState saved, Func<string, Road> roads)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(roads);
        Road road = roads(saved.Road) ?? throw new ArgumentException($"No road named '{saved.Road}' was supplied.", nameof(roads));
        return new RouteLeg(road, saved.FromMetres, saved.ToMetres, saved.Direction, saved.ViaJunction);
    }
}

/// <summary>Plain JSON-serializable record of one <see cref="RouteLeg"/> inside <see cref="TravelState"/>.</summary>
public sealed record RouteLegState(string Road, double FromMetres, double ToMetres, RoadDirection Direction, string? ViaJunction = null);

/// <summary>A named cost accumulated along a journey (for example fatigue, rations, light, load, or coin).</summary>
public readonly record struct TravelCost
{
    [JsonConstructor]
    public TravelCost(string kind, double amount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (!double.IsFinite(amount)) throw new ArgumentOutOfRangeException(nameof(amount), $"Cost amount for '{kind}' must be finite, not {amount}.");
        (Kind, Amount) = (kind, amount);
    }

    public string Kind { get; }
    public double Amount { get; }
}

/// <summary>How a named cost accrues over a constant-condition stretch: per metre moved and/or per unit of world time.</summary>
public readonly record struct TravelCostRate
{
    [JsonConstructor]
    public TravelCostRate(string kind, double perMetre = 0, double perTime = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (!double.IsFinite(perMetre)) throw new ArgumentOutOfRangeException(nameof(perMetre), $"PerMetre for '{kind}' must be finite, not {perMetre}.");
        if (!double.IsFinite(perTime)) throw new ArgumentOutOfRangeException(nameof(perTime), $"PerTime for '{kind}' must be finite, not {perTime}.");
        (Kind, PerMetre, PerTime) = (kind, perMetre, perTime);
    }

    public string Kind { get; }
    public double PerMetre { get; }
    public double PerTime { get; }
}

/// <summary>
/// Travel speed and cost rates holding from the queried moment and position until <see cref="Until"/> (world time)
/// or <see cref="UntilMetres"/> (position along the road), or the end of the leg when both are null.
/// </summary>
public readonly record struct TravelCondition
{
    public TravelCondition(
        double speed,
        IReadOnlyList<TravelCostRate>? rates = null,
        double? until = null,
        double? untilMetres = null,
        string? note = null)
    {
        if (!(speed > 0) || double.IsInfinity(speed))
            throw new ArgumentOutOfRangeException(nameof(speed), $"Travel speed must be positive and finite, not {speed}.");
        if (until is double u && !double.IsFinite(u))
            throw new ArgumentOutOfRangeException(nameof(until), $"Until must be finite, not {u}.");
        if (untilMetres is double m && !double.IsFinite(m))
            throw new ArgumentOutOfRangeException(nameof(untilMetres), $"UntilMetres must be finite, not {m}.");
        (Speed, Rates, Until, UntilMetres, Note) = (speed, rates, until, untilMetres, note);
    }

    /// <summary>Metres for each unit of world time.</summary>
    public double Speed { get; }

    /// <summary>Optional cost rates accruing per metre and/or per unit of world time during this stretch.</summary>
    public IReadOnlyList<TravelCostRate>? Rates { get; }

    /// <summary>Optional world-clock moment at which this condition changes (must be strictly later than the queried moment).</summary>
    public double? Until { get; }

    /// <summary>Optional metres mark along the road at which this condition changes (must lie strictly ahead in the direction of travel).</summary>
    public double? UntilMetres { get; }

    /// <summary>Optional plain description of this condition (for example "dry", "rain", or "dusk").</summary>
    public string? Note { get; }
}

/// <summary>
/// Read-only permissions, traveller knowledge, and expected travel conditions for route search and previews.
/// <para>Belief and physical reality stay separate: <see cref="IRoutePolicy"/> answers from what the traveller expects and knows,
/// while <see cref="ITravelRules"/> answers from current world conditions during actual travel. Both feed the same leg arithmetic.</para>
/// <para>Route queries must never mutate clock, land, or supplies.</para>
/// </summary>
public interface IRoutePolicy
{
    /// <summary>
    /// Whether the traveller is permitted to use <paramref name="leg"/> (for example walker vs wagon).
    /// Set <paramref name="whyNot"/> to a clear reason when returning false.
    /// </summary>
    bool MayUse(RouteLeg leg, out string? whyNot);

    /// <summary>
    /// Whether the traveller believes they may pass <paramref name="gate"/> on <paramref name="road"/> at <paramref name="moment"/>.
    /// Hidden damage not yet discovered by the traveller must still return true here.
    /// </summary>
    bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot);

    /// <summary>
    /// Expected travel speed and cost rates along <paramref name="road"/> in <paramref name="direction"/> starting at
    /// <paramref name="along"/> metres and world time <paramref name="moment"/>, based on what the traveller expects (such as a forecast).
    /// </summary>
    TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment);

    /// <summary>Optional flat costs the traveller expects to pay upon entering <paramref name="leg"/> at <paramref name="moment"/>.</summary>
    IReadOnlyList<TravelCost>? ExpectedEntryCosts(RouteLeg leg, double moment) => null;

    /// <summary>
    /// Ranking score for comparing permitted routes (lower is preferred, must be finite and non-decreasing along a route).
    /// Defaults to total elapsed world time; games may weight costs such as fatigue, light, load, or coin.
    /// </summary>
    double Score(double duration, double distance, IReadOnlyList<TravelCost> costs) => duration;
}

/// <summary>One constant-condition slice inside a priced <see cref="RouteLegPreview"/>.</summary>
public sealed record RouteSlicePreview(
    double FromMetres,
    double ToMetres,
    double StartTime,
    double EndTime,
    double Speed,
    IReadOnlyList<TravelCost> Costs,
    string? Note = null)
{
    public double Distance => Math.Abs(ToMetres - FromMetres);
    public double Duration => EndTime - StartTime;
}

/// <summary>Estimated distance, timing, slices, and costs along one <see cref="RouteLeg"/>.</summary>
public sealed record RouteLegPreview(
    RouteLeg Leg,
    double StartTime,
    double EndTime,
    double Distance,
    IReadOnlyList<TravelCost> Costs,
    IReadOnlyList<RouteSlicePreview> Slices)
{
    public double Duration => EndTime - StartTime;

    /// <summary>Looks up the accumulated amount for <paramref name="kind"/> on this leg, or 0 if absent.</summary>
    public double CostOf(string kind) => TravelMath.CostOf(Costs, kind);

    /// <summary>Plain-language summary of this leg's road, distance, estimated duration, conditions, and costs.</summary>
    public string Describe()
    {
        string dir = Leg.Direction == RoadDirection.Forward ? "forward" : "back";
        string notes = string.Join(" -> ", Slices.Select(s => s.Note).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct());
        string costs = TravelMath.FormatCosts(Costs);
        return string.Create(CultureInfo.InvariantCulture,
            $"{Leg.Road.Name} ({Leg.FromMetres:0.##}->{Leg.ToMetres:0.##} m, {dir}, {Math.Round(Duration, 3):0.###} s{(notes.Length > 0 ? $", {notes}" : "")}{(costs.Length > 0 ? $", {costs}" : "")})");
    }
}

/// <summary>A complete priced route option produced by <see cref="RoadNetwork.Routes(OnRoad, OnRoad, double, IRoutePolicy, int)"/> or <see cref="RoadNetwork.Price"/>.</summary>
public sealed record RoutePreview(
    IReadOnlyList<RouteLegPreview> Legs,
    double StartTime,
    double ArrivalTime,
    double Distance,
    IReadOnlyList<TravelCost> Costs,
    double Score)
{
    /// <summary>Total estimated world time from <see cref="StartTime"/> to <see cref="ArrivalTime"/>.</summary>
    public double Duration => ArrivalTime - StartTime;

    /// <summary>The plain <see cref="RouteLeg"/> sequence to pass to <see cref="RoadTravel.SetOut(RoutePreview, bool, double, int?, string?)"/> or <see cref="RoadTravel.Reroute(RoutePreview, bool?, string?)"/>.</summary>
    public IReadOnlyList<RouteLeg> RouteLegs => [.. Legs.Select(one => one.Leg)];

    /// <summary>Looks up the total estimated amount for <paramref name="kind"/>, or 0 if absent.</summary>
    public double CostOf(string kind) => TravelMath.CostOf(Costs, kind);

    /// <summary>Plain-language summary of the estimated time, distance, costs, and legs along this route.</summary>
    public string Describe()
    {
        string costs = TravelMath.FormatCosts(Costs);
        string head = string.Create(CultureInfo.InvariantCulture,
            $"{Math.Round(Distance, 2):0.##} m, {Math.Round(Duration, 3):0.###} s (arrives {Math.Round(ArrivalTime, 3):0.###}){(costs.Length > 0 ? $" [{costs}]" : "")}");
        if (Legs.Count == 0) return head;
        return $"{head}: {string.Join("; ", Legs.Select(leg => leg.Describe()))}";
    }
}

/// <summary>Why a candidate road stretch or gate could not be taken during route search.</summary>
public sealed record RouteRefusal(string Where, string Why);

/// <summary>Ordered permitted route choices returned by <see cref="RoadNetwork.Routes(OnRoad, OnRoad, double, IRoutePolicy, int)"/>, along with refusals explaining blocked or forbidden ways.</summary>
public sealed record RouteChoices(
    IReadOnlyList<RoutePreview> Options,
    IReadOnlyList<RouteRefusal> Refusals,
    string? WhyNot = null)
{
    /// <summary>The highest-ranked permitted route, or null when no permitted route exists.</summary>
    public RoutePreview? Best => Options.Count > 0 ? Options[0] : null;

    /// <summary>Whether at least one permitted route exists.</summary>
    public bool HasRoute => Options.Count > 0;

    /// <summary>
    /// Whether the search over fields and roads reached its limit before it could tell that nothing better is left. <see cref="Best"/> is then the best of what it
    /// found, and may be longer than need be. Only <see cref="FieldNetwork"/> sets this.
    /// </summary>
    public bool StoppedEarly { get; init; }
}

/// <summary>
/// Shared piecewise road-leg arithmetic used by both route previews (<see cref="RoadNetwork"/>) and live movement
/// (<see cref="RoadTravel"/>), guaranteeing identical rounding, condition split moments, tie ordering (gate, condition, arrival),
/// and cost totals.
/// </summary>
internal static class TravelMath
{
    internal const double SameMetres = 1e-6;
    private const int MaxSlicesPerLeg = 10_000;

    internal static (double? ChangeAt, double? SnapMetres) NextConditionChange(RoadCourse course, double? until, double? untilMetres)
    {
        double? timeChange = null;
        if (until is double u)
        {
            if (!double.IsFinite(u) || u <= course.Since)
                throw new ArgumentOutOfRangeException(nameof(until), $"TravelCondition.Until ({u}) must be finite and strictly later than {course.Since}.");
            double rounded = Math.Round(u, RoadCourse.TimeDigits);
            timeChange = rounded > course.Since ? rounded : u;
        }

        double? posChange = null;
        double? posMark = null;
        if (untilMetres is double um)
        {
            if (!double.IsFinite(um))
                throw new ArgumentOutOfRangeException(nameof(untilMetres), $"TravelCondition.UntilMetres ({um}) must be finite.");
            if (course.Direction == RoadDirection.Forward)
            {
                if (um <= course.Metres)
                    throw new ArgumentOutOfRangeException(nameof(untilMetres), $"Forward TravelCondition.UntilMetres ({um}) must lie ahead of {course.Metres} m.");
                if (um < course.Destination)
                {
                    posMark = um;
                    posChange = Math.Max(course.Since, Math.Round(course.Since + (um - course.Metres) / course.Speed, RoadCourse.TimeDigits));
                }
            }
            else
            {
                if (um >= course.Metres)
                    throw new ArgumentOutOfRangeException(nameof(untilMetres), $"Backward TravelCondition.UntilMetres ({um}) must lie behind {course.Metres} m.");
                if (um > course.Destination)
                {
                    posMark = um;
                    posChange = Math.Max(course.Since, Math.Round(course.Since + (course.Metres - um) / course.Speed, RoadCourse.TimeDigits));
                }
            }
        }

        if (posChange is double pc && (timeChange is not double tc || pc <= tc))
            return (pc, posMark);
        return (timeChange, null);
    }

    internal static double? NextWaitingChange(double since, double? until)
    {
        if (until is not double u) return null;
        if (!double.IsFinite(u) || u <= since)
            throw new ArgumentOutOfRangeException(nameof(until), $"Waiting TravelCondition.Until ({u}) must be finite and strictly later than {since}.");
        double rounded = Math.Round(u, RoadCourse.TimeDigits);
        return rounded > since ? rounded : u;
    }

    internal static void Accrue(List<TravelCost> totals, IReadOnlyList<TravelCostRate>? rates, double distance, double elapsed)
    {
        if (rates is null || rates.Count == 0 || (distance == 0 && elapsed == 0)) return;
        for (int i = 0; i < rates.Count; i++)
        {
            TravelCostRate rate = rates[i];
            double delta = rate.PerMetre * distance + rate.PerTime * elapsed;
            if (!double.IsFinite(delta))
                throw new InvalidOperationException($"Non-finite cost delta for '{rate.Kind}' (distance={distance}, elapsed={elapsed}).");
            if (delta == 0) continue;
            AddCost(totals, rate.Kind, delta);
        }
    }

    internal static void AddCosts(List<TravelCost> totals, IReadOnlyList<TravelCost>? flat)
    {
        if (flat is null || flat.Count == 0) return;
        for (int i = 0; i < flat.Count; i++)
        {
            TravelCost item = flat[i];
            if (item.Amount == 0) continue;
            AddCost(totals, item.Kind, item.Amount);
        }
    }

    internal static void AddCost(List<TravelCost> totals, string kind, double delta)
    {
        for (int i = 0; i < totals.Count; i++)
        {
            int cmp = string.CompareOrdinal(totals[i].Kind, kind);
            if (cmp == 0)
            {
                totals[i] = new TravelCost(kind, totals[i].Amount + delta);
                return;
            }
            if (cmp > 0)
            {
                totals.Insert(i, new TravelCost(kind, delta));
                return;
            }
        }
        totals.Add(new TravelCost(kind, delta));
    }

    internal static double CostOf(IReadOnlyList<TravelCost> costs, string kind)
    {
        for (int i = 0; i < costs.Count; i++)
            if (string.Equals(costs[i].Kind, kind, StringComparison.Ordinal)) return costs[i].Amount;
        return 0;
    }

    internal static string FormatCosts(IReadOnlyList<TravelCost> costs)
    {
        if (costs.Count == 0) return "";
        return string.Join(", ", costs.Select(one => string.Create(CultureInfo.InvariantCulture, $"{one.Kind}={Math.Round(one.Amount, 3):0.###}")));
    }

    internal static bool SimulateLeg(
        RouteLeg leg,
        double startTime,
        int startPassed,
        IRoutePolicy policy,
        out RouteLegPreview? preview,
        out RouteRefusal? refusal,
        out int gatesPassed)
    {
        if (!double.IsFinite(startTime))
            throw new ArgumentOutOfRangeException(nameof(startTime), $"Start time must be finite, not {startTime}.");

        gatesPassed = 0;
        List<TravelCost> legCosts = [];
        List<RouteSlicePreview> slices = [];
        AddCosts(legCosts, policy.ExpectedEntryCosts(leg, startTime));

        if (leg.Distance == 0)
        {
            preview = new RouteLegPreview(leg, startTime, startTime, 0, legCosts, slices);
            refusal = null;
            return true;
        }

        double sliceStartMetres = leg.FromMetres;
        double sliceStartTime = startTime;
        TravelCondition condition = policy.ExpectedConditionAt(leg.Road, leg.Direction, sliceStartMetres, sliceStartTime);
        RoadCourse course = new(leg.Road, sliceStartMetres, sliceStartTime, condition.Speed, startPassed, leg.Direction, leg.ToMetres);
        (double? condAt, double? condMark) = NextConditionChange(course, condition.Until, condition.UntilMetres);

        int guard = 0;
        while (true)
        {
            if (++guard > MaxSlicesPerLeg)
                throw new InvalidOperationException($"Route leg on '{leg.Road.Name}' exceeded {MaxSlicesPerLeg} slices; check TravelCondition.Until progress.");

            double stopAt = course.NextWhenMoving!.Value;
            // Tie order: gate, condition, arrival.
            if (course.NextGate is Gate gate && !(condAt < stopAt))
            {
                if (!policy.KnownMayPass(leg.Road, gate, stopAt, out string? whyNot))
                {
                    preview = null;
                    refusal = new RouteRefusal(gate.Name, string.IsNullOrWhiteSpace(whyNot) ? $"{gate.Name} is closed." : whyNot);
                    return false;
                }

                gatesPassed++;
                if (condAt is double changeAt && changeAt == stopAt && Math.Abs(gate.Metres - leg.ToMetres) > SameMetres)
                {
                    double sliceDist = Math.Abs(gate.Metres - sliceStartMetres);
                    double sliceTime = Math.Max(0, stopAt - sliceStartTime);
                    List<TravelCost> sliceCosts = [];
                    Accrue(sliceCosts, condition.Rates, sliceDist, sliceTime);
                    AddCosts(legCosts, sliceCosts);
                    slices.Add(new RouteSlicePreview(sliceStartMetres, gate.Metres, sliceStartTime, stopAt, condition.Speed, sliceCosts, condition.Note));

                    course = course.PassGate();
                    condition = policy.ExpectedConditionAt(leg.Road, leg.Direction, gate.Metres, stopAt);
                    (sliceStartMetres, sliceStartTime) = (gate.Metres, stopAt);
                    course = new RoadCourse(leg.Road, gate.Metres, stopAt, condition.Speed, course.Passed, leg.Direction, leg.ToMetres);
                    (condAt, condMark) = NextConditionChange(course, condition.Until, condition.UntilMetres);
                }
                else
                {
                    course = course.PassGate();
                }
                continue;
            }

            if (condAt is double change && change < stopAt)
            {
                double newMetres = condMark ?? course.At(change);
                double sliceDist = Math.Abs(newMetres - sliceStartMetres);
                double sliceTime = Math.Max(0, change - sliceStartTime);
                List<TravelCost> sliceCosts = [];
                Accrue(sliceCosts, condition.Rates, sliceDist, sliceTime);
                AddCosts(legCosts, sliceCosts);
                slices.Add(new RouteSlicePreview(sliceStartMetres, newMetres, sliceStartTime, change, condition.Speed, sliceCosts, condition.Note));

                condition = policy.ExpectedConditionAt(leg.Road, leg.Direction, newMetres, change);
                (sliceStartMetres, sliceStartTime) = (newMetres, change);
                course = new RoadCourse(leg.Road, newMetres, change, condition.Speed, course.Passed, leg.Direction, leg.ToMetres);
                (condAt, condMark) = NextConditionChange(course, condition.Until, condition.UntilMetres);
                continue;
            }

            double finalDist = Math.Abs(leg.ToMetres - sliceStartMetres);
            double finalTime = Math.Max(0, stopAt - sliceStartTime);
            List<TravelCost> finalCosts = [];
            Accrue(finalCosts, condition.Rates, finalDist, finalTime);
            AddCosts(legCosts, finalCosts);
            slices.Add(new RouteSlicePreview(sliceStartMetres, leg.ToMetres, sliceStartTime, stopAt, condition.Speed, finalCosts, condition.Note));

            preview = new RouteLegPreview(leg, startTime, stopAt, leg.Distance, legCosts, slices);
            refusal = null;
            return true;
        }
    }
}
