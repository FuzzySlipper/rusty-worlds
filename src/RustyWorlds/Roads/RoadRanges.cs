using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Time;

namespace RustyWorlds.Roads;

/// <summary>
/// How one tracked traveller moves from a queried moment until its next known course change (gate, road end, halt,
/// speed change, or custom horizon).
/// </summary>
public readonly record struct RoadMotion
{
    private RoadMotion(bool isPresent, bool isMoving, RoadCourse course, Spot stationary, double? until)
    {
        (IsPresent, IsMoving, Course, Stationary, Until) = (isPresent, isMoving, course, stationary, until);
    }

    /// <summary>Traveller is absent from the map (for instance a finished journey or removed party).</summary>
    public static RoadMotion Absent => default;

    /// <summary>Standing stationary at <paramref name="spot"/> until <paramref name="until"/> (or indefinitely when null).</summary>
    public static RoadMotion Standing(in Spot spot, double? until = null)
    {
        if (until is double u && !double.IsFinite(u))
            throw new ArgumentOutOfRangeException(nameof(until), $"Until must be finite, not {u}.");
        return new(isPresent: true, isMoving: false, default, spot, until);
    }

    /// <summary>Moving along <paramref name="course"/> up to <see cref="RoadCourse.NextWhenMoving"/> (or <paramref name="until"/> if earlier).</summary>
    public static RoadMotion Moving(RoadCourse course, double? until = null)
    {
        if (course.Road is null) throw new ArgumentException("RoadCourse has no road.", nameof(course));
        if (until is double u && !double.IsFinite(u))
            throw new ArgumentOutOfRangeException(nameof(until), $"Until must be finite, not {u}.");
        if (!(course.Speed > 0)) return Standing(course.SpotAt(course.Metres), until);
        return new(isPresent: true, isMoving: true, course, default, until);
    }

    public bool IsPresent { get; }
    public bool IsMoving { get; }
    public RoadCourse Course { get; }
    public Spot Stationary { get; }
    public double? Until { get; }

    /// <summary>The place whose coordinates this motion uses, or null when <see cref="IsPresent"/> is false.</summary>
    public string? Place => !IsPresent ? null : IsMoving ? Course.Road.Place : Stationary.Place;

    /// <summary>The latest moment up to which this single motion segment holds, or positive infinity when stationary with no limit.</summary>
    public double ValidUntil
    {
        get
        {
            if (!IsPresent) return double.PositiveInfinity;
            if (!IsMoving) return Until ?? double.PositiveInfinity;
            double stop = Course.NextWhenMoving ?? double.PositiveInfinity;
            return Until is double u && u < stop ? u : stop;
        }
    }

    /// <summary>Evaluates this traveller's world spot at <paramref name="moment"/>.</summary>
    public Spot SpotAt(double moment) => !IsPresent
        ? throw new InvalidOperationException("Cannot read SpotAt for an absent RoadMotion.")
        : IsMoving ? Course.SpotAt(Course.At(moment)) : Stationary;

    public bool Equals(RoadMotion other)
    {
        if (IsPresent != other.IsPresent || IsMoving != other.IsMoving || Until != other.Until) return false;
        if (!IsPresent) return true;
        return IsMoving
            ? ReferenceEquals(Course.Road, other.Course.Road)
                && Course.Metres == other.Course.Metres
                && Course.Since == other.Course.Since
                && Course.Speed == other.Course.Speed
                && Course.Passed == other.Course.Passed
                && Course.Direction == other.Course.Direction
                && Course.Destination == other.Course.Destination
            : string.Equals(Stationary.Place, other.Stationary.Place, StringComparison.Ordinal)
                && Stationary.Feet == other.Stationary.Feet
                && Stationary.Turn == other.Stationary.Turn;
    }

    public override int GetHashCode() => IsPresent
        ? (IsMoving ? HashCode.Combine(true, true, Course, Until) : HashCode.Combine(true, false, Stationary, Until))
        : 0;

    /// <summary>Builds an immutable event snapshot for <paramref name="subject"/> at <paramref name="moment"/>.</summary>
    internal RangeSubjectSnapshot Snapshot(RoadSubject subject, double moment, Spot? fallbackSpot = null)
    {
        if (!IsPresent) return new RangeSubjectSnapshot(subject.Id, subject.Actor, fallbackSpot ?? default, null) { JourneyName = subject.JourneyName };
        if (!IsMoving) return new RangeSubjectSnapshot(subject.Id, subject.Actor, Stationary, null) { JourneyName = subject.JourneyName };
        double metres = Course.At(moment);
        return new RangeSubjectSnapshot(subject.Id, subject.Actor, Course.SpotAt(metres), Course.Direction, Course.Road.Name, metres) { JourneyName = subject.JourneyName };
    }
}

/// <summary>
/// A traveller tracked by <see cref="RoadRanges"/> with a stable identity across saves and a live motion reader.
/// </summary>
public sealed class RoadSubject
{
    private readonly Func<double, RoadMotion> describe;

    private RoadSubject(string id, ActorId? actor, Func<double, RoadMotion> describe, string? journeyName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(describe);
        (Id, Actor, this.describe, JourneyName) = (id, actor, describe, journeyName);
    }

    /// <summary>Stable caller-supplied identity preserved across saves.</summary>
    public string Id { get; }

    /// <summary>Optional actor identity associated with this traveller.</summary>
    public ActorId? Actor { get; }

    /// <summary>Optional <see cref="Journeys"/> name when created via <see cref="Of(string, Journeys, string, ActorId?)"/>.</summary>
    internal string? JourneyName { get; }

    /// <summary>Reads this traveller's current piecewise motion from <paramref name="moment"/>.</summary>
    public RoadMotion Describe(double moment) => describe(moment);

    /// <summary>Tracks the travelling player (<see cref="RoadTravel"/>), moving while <see cref="TravelPhase.Moving"/> and standing otherwise (including while waiting or on foot).</summary>
    public static RoadSubject Of(string id, RoadTravel travel, ActorId? actor = null)
    {
        ArgumentNullException.ThrowIfNull(travel);
        ActorId? who = actor ?? travel.Player;
        return new RoadSubject(id, who, _ =>
        {
            if (!travel.IsActive) return RoadMotion.Standing(travel.Where());
            if (travel.Phase == TravelPhase.Moving && travel.Course is RoadCourse course)
                return RoadMotion.Moving(course, travel.NextAt);
            return RoadMotion.Standing(travel.Where(), travel.Phase == TravelPhase.Waiting ? travel.WaitUntil : null);
        });
    }

    /// <summary>Tracks a named road journey inside <see cref="Journeys"/> by stable journey name.</summary>
    public static RoadSubject Of(string id, Journeys journeys, string journeyName, ActorId? actor = null)
    {
        ArgumentNullException.ThrowIfNull(journeys);
        ArgumentException.ThrowIfNullOrWhiteSpace(journeyName);
        return new RoadSubject(id, actor, moment => journeys.TryGet(journeyName, out Journey? one) ? one.MotionAt(moment) : RoadMotion.Absent, journeyName);
    }

    /// <summary>Tracks a fixed stationary spot (for instance a camp, watchpoint, or halted party).</summary>
    public static RoadSubject Standing(string id, in Spot spot, ActorId? actor = null)
    {
        Spot fixedSpot = spot;
        return new RoadSubject(id, actor, _ => RoadMotion.Standing(fixedSpot));
    }

    /// <summary>
    /// Tracks a custom timed motion supplier.
    /// <para><paramref name="describe"/> must be deterministic and read-only: given the same world moment and unchanged world state,
    /// it must return the same <see cref="RoadMotion"/> whenever asked.</para>
    /// </summary>
    public static RoadSubject From(string id, Func<double, RoadMotion> describe, ActorId? actor = null) =>
        new(id, actor, describe);
}

/// <summary>
/// One selected pair of travellers watched for entry into and exit from a chosen horizontal range.
/// Register separate watches on the same pair with different <see cref="Id"/>s and <see cref="Range"/>s for contact vs sighting.
/// </summary>
public sealed class RangeWatch
{
    /// <summary>Default road-anchored sampling stride (metres along each road) used when probing <see cref="IRangeRules.MayMeet"/> inside a horizontal range interval.</summary>
    public const double DefaultCheckEveryMetres = 2.0;

    public RangeWatch(
        string id,
        RoadSubject first,
        RoadSubject second,
        double range,
        string? kind = null,
        double? exitRange = null,
        double checkEveryMetres = DefaultCheckEveryMetres)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (!(range > 0) || double.IsInfinity(range))
            throw new ArgumentOutOfRangeException(nameof(range), $"Watch range must be positive and finite, not {range}.");
        double leave = exitRange ?? range;
        if (!double.IsFinite(leave) || leave < range)
            throw new ArgumentOutOfRangeException(nameof(exitRange), $"ExitRange ({leave}) must be finite and at least Range ({range}).");
        if (!(checkEveryMetres > 0) || double.IsInfinity(checkEveryMetres))
            throw new ArgumentOutOfRangeException(nameof(checkEveryMetres), $"CheckEveryMetres must be positive and finite, not {checkEveryMetres}.");
        (Id, First, Second, Range, ExitRange, Kind, CheckEveryMetres) = (id, first, second, range, leave, kind, checkEveryMetres);
    }

    public string Id { get; }
    public RoadSubject First { get; }
    public RoadSubject Second { get; }

    /// <summary>Horizontal (XZ) distance threshold for entering range, in metres.</summary>
    public double Range { get; }

    /// <summary>
    /// Horizontal (XZ) distance threshold for leaving range, in metres (defaults to <see cref="Range"/>).
    /// Setting this slightly larger than <see cref="Range"/> prevents repeated enter/exit chatter when moving side by side at the edge.
    /// </summary>
    public double ExitRange { get; }

    /// <summary>Optional game-defined label such as "contact" or "sighting".</summary>
    public string? Kind { get; }

    /// <summary>
    /// Road-anchored sampling spacing in metres along each moving road for probing <see cref="IRangeRules.MayMeet"/> inside an
    /// in-range interval. Because samples sit at fixed multiples of this spacing along the road rather than at call times, cutting
    /// time differently never changes detection; barrier openings shorter than this spacing are not guaranteed to be noticed.
    /// </summary>
    public double CheckEveryMetres { get; }
}

/// <summary>Whether a watched pair entered or left its range.</summary>
public enum RangeEventKind
{
    /// <summary>First entry into range passing <see cref="IRangeRules.MayMeet"/>.</summary>
    Enter,

    /// <summary>Departure beyond <see cref="RangeWatch.ExitRange"/>, failure of <see cref="IRangeRules.MayMeet"/>, place change, or absence.</summary>
    Exit,
}

/// <summary>Why a watched pair exited an active range interval.</summary>
public enum RangeExitReason
{
    /// <summary>Not an exit (used on <see cref="RangeEventKind.Enter"/>).</summary>
    None,

    /// <summary>Moved apart beyond <see cref="RangeWatch.ExitRange"/> (or moved to different places).</summary>
    Parted,

    /// <summary><see cref="IRangeRules.MayMeet"/> returned false (for example a wall, river, height difference, or closed barrier).</summary>
    Blocked,

    /// <summary>One or both travellers became <see cref="RoadMotion.Absent"/> (arrived, ended, died, or left the map). Last known spots are preserved on the event.</summary>
    Absent,
}

/// <summary>One traveller's stable identity, spot, and optional road heading at a range transition moment.</summary>
public readonly record struct RangeSubjectSnapshot(
    string Id,
    ActorId? Actor,
    Spot Spot,
    RoadDirection? Direction,
    string? RoadName = null,
    double? Metres = null)
{
    /// <summary>Optional <see cref="Journeys"/> name when the subject tracks a named road journey.</summary>
    public string? JourneyName { get; init; }
}

/// <summary>One reported entry or exit transition for a watched pair.</summary>
public sealed record RangeEvent(
    string WatchId,
    string? Kind,
    RangeEventKind Event,
    double At,
    double Range,
    double Distance,
    RangeSubjectSnapshot First,
    RangeSubjectSnapshot Second,
    double? EnteredAt = null,
    RangeExitReason Reason = RangeExitReason.None);

/// <summary>Saved active-interval state for one watched pair so saves or immediate resumes inside an interval never fire a second entry.</summary>
public sealed record RangePairState(
    string Id,
    bool InRange,
    double? EnteredAt = null,
    Spot? LastFirst = null,
    Spot? LastSecond = null);

/// <summary>What a game decides and hears when selected pairs enter or leave range (<see cref="RoadRanges"/>).</summary>
public interface IRangeRules
{
    /// <summary>
    /// Decides whether <paramref name="watch"/> may make contact or sighting at <paramref name="moment"/> from
    /// <paramref name="first"/> and <paramref name="second"/> (for example rejecting different levels, opposite river banks,
    /// or walls). Defaults to true.
    /// </summary>
    bool MayMeet(RangeWatch watch, double moment, in Spot first, in Spot second) => true;

    /// <summary>Called once when a watched pair enters range and passes <see cref="MayMeet"/>.</summary>
    void Entered(RangeEvent entered) { }

    /// <summary>Called once when a watched pair exits range, fails <see cref="MayMeet"/>, or ceases to be present.</summary>
    void Exited(RangeEvent exited) { }
}

/// <summary>
/// Continuous analytical range entry/exit detector for selected pairs of timed travellers along W1 <see cref="Road"/> legs.
/// <para>Only explicitly watched pairs (<see cref="Watch"/>) are evaluated — never all pairs. Exact piecewise-linear quadratic
/// solving over <see cref="Road.Points"/> polylines finds first entry and exit across bends, overtaking, waiting, and single
/// <see cref="Clock.Pass"/> jumps past both ends, without <see cref="LooksAgain"/> and independent of step size. Touches shorter
/// than a thousandth of a second report both <see cref="RangeEventKind.Enter"/> and <see cref="RangeEventKind.Exit"/> at that
/// moment in that order.</para>
/// <para>Register <c>new Due("ranges", () =&gt; ranges.NextAt, ranges.SettleAt)</c> on <see cref="Clock"/> after gates,
/// <see cref="RoadTravel"/>, and <see cref="Journeys"/> so gate closures, halts, turns, and speed changes take effect first.
/// A meeting due at the exact moment a journey arrives or ends is still reported with both travellers where they met before
/// exiting with <see cref="RangeExitReason.Absent"/>. Simultaneous transitions at the same moment settle in deterministic order:
/// <see cref="RangeEventKind.Exit"/> before <see cref="RangeEventKind.Enter"/>, smaller range first on exit / larger range first
/// on entry, then <see cref="RangeWatch.Id"/> (ordinal).</para>
/// </summary>
public sealed class RoadRanges(Clock clock, IRangeRules rules)
{
    private const double TimeScale = 1000.0; // matches RoadCourse.TimeDigits = 3
    private const double RoundEps = 1e-12;
    private const double SameEps = 1e-9;

    private sealed class Entry(RangeWatch watch)
    {
        public readonly RangeWatch Watch = watch;
        public bool InRange;
        public double? EnteredAt;
        public Spot? LastFirst;
        public Spot? LastSecond;
        public bool HasCache;
        public RoadMotion CachedA;
        public RoadMotion CachedB;
        public double? NextEventAt;
        public RangeEventKind NextKind;
        public RangeExitReason NextReason;
        public bool UseCachedAtVanish;
        public double? RecheckAt;
        public double? LastRecheckedAt;
    }

    private readonly Clock clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly IRangeRules rules = rules ?? throw new ArgumentNullException(nameof(rules));
    private readonly List<Entry> entries = [];
    private readonly Dictionary<string, Entry> byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RangePairState> pendingStates = new(StringComparer.Ordinal);
    private readonly List<RangeWatch> watches = [];

    /// <summary>Currently registered pair watches.</summary>
    public IReadOnlyList<RangeWatch> Watches => watches;

    /// <summary>Adds a selected pair to watch. Throws if a watch with the same <see cref="RangeWatch.Id"/> already exists.</summary>
    public void Watch(RangeWatch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);
        if (byId.ContainsKey(watch.Id))
            throw new ArgumentException($"A range watch named '{watch.Id}' is already registered.", nameof(watch));

        Entry entry = new(watch);
        if (pendingStates.Remove(watch.Id, out RangePairState? restored))
        {
            entry.InRange = restored.InRange;
            entry.EnteredAt = restored.InRange ? restored.EnteredAt : null;
            entry.LastFirst = restored.LastFirst;
            entry.LastSecond = restored.LastSecond;
        }
        entries.Add(entry);
        byId[watch.Id] = entry;
        watches.Add(watch);
    }

    /// <summary>Removes a watched pair by <paramref name="watchId"/> without emitting an exit event.</summary>
    public bool Unwatch(string watchId)
    {
        if (!byId.Remove(watchId, out Entry? entry)) return false;
        entries.Remove(entry);
        watches.Remove(entry.Watch);
        return true;
    }

    /// <summary>Whether the watched pair is currently inside an active contact/sighting interval.</summary>
    public bool IsInRange(string watchId) => byId.TryGetValue(watchId, out Entry? entry)
        ? entry.InRange
        : throw new KeyNotFoundException($"No range watch named '{watchId}' is registered.");

    /// <summary>The world-clock moment when the current active interval began for <paramref name="watchId"/>, or null when not in range.</summary>
    public double? EnteredAt(string watchId) => byId.TryGetValue(watchId, out Entry? entry)
        ? entry.EnteredAt
        : throw new KeyNotFoundException($"No range watch named '{watchId}' is registered.");

    /// <summary>
    /// Invalidates cached predictions for every watched pair (when <paramref name="subjectId"/> is null) or only the pairs
    /// involving <paramref name="subjectId"/>. Call when an external barrier (such as a gate, drawbridge, or wall) changes
    /// without altering either subject's <see cref="RoadMotion"/>.
    /// </summary>
    public void Refresh(string? subjectId = null)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            if (subjectId is null
                || string.Equals(entry.Watch.First.Id, subjectId, StringComparison.Ordinal)
                || string.Equals(entry.Watch.Second.Id, subjectId, StringComparison.Ordinal))
            {
                entry.HasCache = false;
                entry.LastRecheckedAt = null;
            }
        }
    }

    /// <summary>
    /// The earliest world-clock moment at which any watched pair enters or leaves range (or needs to re-evaluate a custom
    /// motion horizon), or null when no transition is predicted. Put on <see cref="Clock"/> after gates, <see cref="RoadTravel"/>,
    /// and <see cref="Journeys"/>.
    /// </summary>
    public double? NextAt
    {
        get
        {
            if (entries.Count == 0) return null;
            double now = clock.Now;
            double? earliest = null;
            for (int i = 0; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                EnsurePrediction(entry, now);
                double? candidate = EarliestOf(entry.NextEventAt, entry.RecheckAt);
                if (candidate is double at && (earliest is null || at < earliest.Value))
                    earliest = at;
            }
            return earliest;
        }
    }

    /// <summary>
    /// Fires every range entry and exit due by <paramref name="moment"/> in deterministic order:
    /// time ascending; at the same time, <see cref="RangeEventKind.Exit"/> before <see cref="RangeEventKind.Enter"/>,
    /// smaller range first on exit / larger range first on entry, then <see cref="RangeWatch.Id"/> (ordinal).
    /// </summary>
    public void SettleAt(double moment)
    {
        const int guardLimit = 10_000;
        for (int step = 0; step < guardLimit; step++)
        {
            Entry? chosen = null;
            double chosenAt = double.PositiveInfinity;
            bool chosenIsEvent = false;

            for (int i = 0; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                EnsurePrediction(entry, moment);

                if (entry.NextEventAt is double eventAt && eventAt <= moment)
                {
                    if (chosen is null || !chosenIsEvent
                        || eventAt < chosenAt
                        || (eventAt == chosenAt && CompareEvents(entry, chosen) < 0))
                    {
                        chosen = entry;
                        chosenAt = eventAt;
                        chosenIsEvent = true;
                    }
                }
                else if (!chosenIsEvent && entry.RecheckAt is double recheckAt && recheckAt <= moment)
                {
                    if (chosen is null || recheckAt < chosenAt)
                    {
                        chosen = entry;
                        chosenAt = recheckAt;
                    }
                }
            }

            if (chosen is null) return;

            if (!chosenIsEvent)
            {
                chosen.RecheckAt = null;
                chosen.LastRecheckedAt = chosenAt;
                chosen.HasCache = false;
                EnsurePrediction(chosen, chosenAt);
                continue;
            }

            FireTransition(chosen, chosenAt);
        }
        throw new InvalidOperationException($"RoadRanges.SettleAt({moment}) exceeded {guardLimit} transitions.");
    }

    /// <summary>Everything worth saving for active pair intervals. Save in one atomic part with <see cref="ClockState"/>, <see cref="TravelState"/>, and <see cref="JourneyState"/>.</summary>
    public IReadOnlyList<RangePairState> Read()
    {
        double now = clock.Now;
        List<RangePairState> saved = new(entries.Count + pendingStates.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            Spot? lastFirst = entry.LastFirst;
            Spot? lastSecond = entry.LastSecond;
            if (entry.InRange)
            {
                RoadMotion ma = entry.Watch.First.Describe(now);
                RoadMotion mb = entry.Watch.Second.Describe(now);
                if (ma.IsPresent) lastFirst = ma.SpotAt(now);
                if (mb.IsPresent) lastSecond = mb.SpotAt(now);
            }
            saved.Add(new RangePairState(entry.Watch.Id, entry.InRange, entry.EnteredAt, lastFirst, lastSecond));
        }
        foreach (RangePairState pending in pendingStates.Values)
            saved.Add(pending);
        saved.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));
        return saved;
    }

    /// <summary>
    /// Restores active pair-interval states without firing duplicate entries. May be called either before or after
    /// <see cref="Watch"/> registrations.
    /// </summary>
    public void Restore(IEnumerable<RangePairState>? saved)
    {
        pendingStates.Clear();
        for (int i = 0; i < entries.Count; i++)
        {
            entries[i].InRange = false;
            entries[i].EnteredAt = null;
            entries[i].LastFirst = null;
            entries[i].LastSecond = null;
            entries[i].HasCache = false;
            entries[i].LastRecheckedAt = null;
        }
        if (saved is null) return;
        foreach (RangePairState state in saved)
        {
            if (state is null || string.IsNullOrWhiteSpace(state.Id))
                throw new ArgumentException("Saved RangePairState has an empty Id.", nameof(saved));
            if (state.EnteredAt is double t && !double.IsFinite(t))
                throw new ArgumentOutOfRangeException(nameof(saved), $"Saved EnteredAt for '{state.Id}' must be finite, not {t}.");
            if (byId.TryGetValue(state.Id, out Entry? existing))
            {
                existing.InRange = state.InRange;
                existing.EnteredAt = state.InRange ? state.EnteredAt : null;
                existing.LastFirst = state.LastFirst;
                existing.LastSecond = state.LastSecond;
                existing.HasCache = false;
                existing.LastRecheckedAt = null;
            }
            else
            {
                pendingStates[state.Id] = state;
            }
        }
    }

    /// <summary>
    /// Pure read-only helper that computes every exact merged range interval <c>[Enter, Exit]</c> (rounded up to
    /// <see cref="RoadCourse.TimeDigits"/>) between two <see cref="RoadMotion"/>s over <c>[from, until]</c>.
    /// </summary>
    public static void FindIntervals(
        RoadMotion first,
        RoadMotion second,
        double from,
        double until,
        double range,
        Func<double, Spot, Spot, bool>? mayMeet,
        List<(double Enter, double Exit)> into,
        double? exitRange = null,
        double checkEveryMetres = RangeWatch.DefaultCheckEveryMetres)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (!double.IsFinite(from) || !double.IsFinite(until) || until < from)
            throw new ArgumentOutOfRangeException(nameof(until), $"Range window [{from}, {until}] is invalid.");
        if (!(range > 0) || double.IsInfinity(range))
            throw new ArgumentOutOfRangeException(nameof(range), $"Range must be positive and finite, not {range}.");
        double leave = exitRange ?? range;
        if (!double.IsFinite(leave) || leave < range)
            throw new ArgumentOutOfRangeException(nameof(exitRange), $"ExitRange ({leave}) must be finite and at least Range ({range}).");
        if (!(checkEveryMetres > 0) || double.IsInfinity(checkEveryMetres))
            throw new ArgumentOutOfRangeException(nameof(checkEveryMetres), $"CheckEveryMetres must be positive and finite, not {checkEveryMetres}.");

        into.Clear();
        if (!first.IsPresent || !second.IsPresent || !string.Equals(first.Place, second.Place, StringComparison.Ordinal))
            return;

        double cap = Math.Min(until, Math.Min(first.ValidUntil, second.ValidUntil));
        if (cap < from) return;

        bool inRange = false;
        double cursor = from;
        double currentEnter = 0;

        for (int guard = 0; guard < 10_000; guard++)
        {
            double activeRange = inRange ? leave : range;
            double? next = SolveNextTransition(first, second, cursor, cap, activeRange, checkEveryMetres, inRange, rules: null, watch: null, mayMeet, out _, out bool touchesHorizon);
            if (next is not double at)
            {
                if (inRange) into.Add((currentEnter, RoundUpClamped(cap, cap)));
                return;
            }
            if (!inRange)
            {
                inRange = true;
                currentEnter = at;
                cursor = at;
            }
            else
            {
                into.Add((currentEnter, at));
                inRange = false;
                if (at >= cap && touchesHorizon) return;
                cursor = at;
                if (at == currentEnter && at >= cap) return;
                if (at == currentEnter) cursor = Math.Min(cap, at + 1e-6);
            }
        }
    }

    private void FireTransition(Entry entry, double at)
    {
        RoadMotion liveA = entry.Watch.First.Describe(at);
        RoadMotion liveB = entry.Watch.Second.Describe(at);
        RoadMotion motionA = entry.UseCachedAtVanish && !liveA.IsPresent && entry.CachedA.IsPresent ? entry.CachedA : liveA;
        RoadMotion motionB = entry.UseCachedAtVanish && !liveB.IsPresent && entry.CachedB.IsPresent ? entry.CachedB : liveB;

        RangeSubjectSnapshot snapA = motionA.Snapshot(entry.Watch.First, at, entry.LastFirst);
        RangeSubjectSnapshot snapB = motionB.Snapshot(entry.Watch.Second, at, entry.LastSecond);
        double distance = motionA.IsPresent && motionB.IsPresent && string.Equals(motionA.Place, motionB.Place, StringComparison.Ordinal)
            ? Road.Flat(snapA.Spot.Feet, snapB.Spot.Feet)
            : entry.LastFirst is Spot lf && entry.LastSecond is Spot ls && string.Equals(lf.Place, ls.Place, StringComparison.Ordinal)
                ? Road.Flat(lf.Feet, ls.Feet)
                : double.PositiveInfinity;

        RangeEventKind kind = entry.NextKind;
        RangeExitReason reason = kind == RangeEventKind.Exit ? entry.NextReason : RangeExitReason.None;
        double threshold = kind == RangeEventKind.Exit ? entry.Watch.ExitRange : entry.Watch.Range;

        double? enteredAt;
        if (kind == RangeEventKind.Enter)
        {
            entry.InRange = true;
            entry.EnteredAt = at;
            entry.LastFirst = snapA.Spot;
            entry.LastSecond = snapB.Spot;
            enteredAt = at;
        }
        else
        {
            enteredAt = entry.EnteredAt;
            entry.InRange = false;
            entry.EnteredAt = null;
            entry.LastFirst = null;
            entry.LastSecond = null;
        }

        // Preserve CachedA/CachedB across an arrival/end-instant Enter so the immediate Absent Exit keeps the vanishing spot.
        bool keepVanishCache = kind == RangeEventKind.Enter && entry.UseCachedAtVanish;
        entry.HasCache = keepVanishCache;
        if (keepVanishCache)
        {
            entry.NextEventAt = at;
            entry.NextKind = RangeEventKind.Exit;
            entry.NextReason = RangeExitReason.Absent;
            entry.RecheckAt = null;
        }
        else
        {
            entry.NextEventAt = null;
            entry.RecheckAt = null;
            entry.UseCachedAtVanish = false;
        }

        RangeEvent ev = new(entry.Watch.Id, entry.Watch.Kind, kind, at, threshold, distance, snapA, snapB, enteredAt, reason);
        if (kind == RangeEventKind.Enter) rules.Entered(ev);
        else rules.Exited(ev);
    }

    private void EnsurePrediction(Entry entry, double now)
    {
        RoadMotion motionA = entry.Watch.First.Describe(now);
        RoadMotion motionB = entry.Watch.Second.Describe(now);

        if (entry.HasCache && entry.CachedA == motionA && entry.CachedB == motionB)
        {
            if (entry.NextEventAt is double ev && ev < now) entry.HasCache = false;
            else if (entry.RecheckAt is double rc && rc < now) entry.HasCache = false;
            else return;
        }

        // Keep prior live motions before overwriting so a journey arriving/ending at this exact moment still reports its meeting or last spot.
        bool hadCache = entry.HasCache;
        RoadMotion prevA = entry.CachedA;
        RoadMotion prevB = entry.CachedB;

        // If a pending arrival-instant Exit was queued right after an arrival-instant Enter, let it fire before overwriting cache.
        if (hadCache && entry.UseCachedAtVanish && entry.InRange && entry.NextEventAt is double pendingExit && pendingExit <= now)
            return;

        entry.CachedA = motionA;
        entry.CachedB = motionB;
        entry.HasCache = true;
        entry.NextEventAt = null;
        entry.NextReason = RangeExitReason.None;
        entry.RecheckAt = null;
        entry.UseCachedAtVanish = false;

        if (!motionA.IsPresent || !motionB.IsPresent)
        {
            // Check whether a traveller just arrived/ended at this exact moment (now <= ValidUntil) while transitioning from present to absent.
            bool aJustVanished = !motionA.IsPresent && hadCache && prevA.IsPresent && now <= prevA.ValidUntil + SameEps;
            bool bJustVanished = !motionB.IsPresent && hadCache && prevB.IsPresent && now <= prevB.ValidUntil + SameEps;
            RoadMotion evalA = aJustVanished ? ArrivalMotionAt(prevA, now) : motionA;
            RoadMotion evalB = bJustVanished ? ArrivalMotionAt(prevB, now) : motionB;

            if (entry.InRange)
            {
                if (evalA.IsPresent) entry.LastFirst = evalA.SpotAt(now);
                if (evalB.IsPresent) entry.LastSecond = evalB.SpotAt(now);
                entry.NextEventAt = now;
                entry.NextKind = RangeEventKind.Exit;
                entry.NextReason = RangeExitReason.Absent;
                return;
            }

            if ((aJustVanished || bJustVanished) && evalA.IsPresent && evalB.IsPresent
                && string.Equals(evalA.Place, evalB.Place, StringComparison.Ordinal))
            {
                Spot sa = evalA.SpotAt(now);
                Spot sb = evalB.SpotAt(now);
                double dSq = FlatSq(sa.Feet, sb.Feet);
                if (dSq <= entry.Watch.Range * entry.Watch.Range + SameEps && rules.MayMeet(entry.Watch, now, sa, sb))
                {
                    entry.CachedA = evalA;
                    entry.CachedB = evalB;
                    entry.UseCachedAtVanish = true;
                    entry.NextEventAt = now;
                    entry.NextKind = RangeEventKind.Enter;
                    entry.NextReason = RangeExitReason.None;
                    return;
                }
            }

            ScheduleCustomRecheck(entry, motionA, motionB, now);
            return;
        }

        if (!string.Equals(motionA.Place, motionB.Place, StringComparison.Ordinal))
        {
            if (entry.InRange)
            {
                entry.LastFirst = motionA.SpotAt(now);
                entry.LastSecond = motionB.SpotAt(now);
                entry.NextEventAt = now;
                entry.NextKind = RangeEventKind.Exit;
                entry.NextReason = RangeExitReason.Parted;
            }
            else
            {
                ScheduleCustomRecheck(entry, motionA, motionB, now);
            }
            return;
        }

        double horizon = Math.Min(motionA.ValidUntil, motionB.ValidUntil);
        if (horizon < now) horizon = now;

        RangeWatch watch = entry.Watch;
        double activeRange = entry.InRange ? watch.ExitRange : watch.Range;
        double? transition = SolveNextTransition(
            motionA, motionB, now, horizon, activeRange, watch.CheckEveryMetres, entry.InRange,
            rules, watch, mayMeet: null,
            out RangeExitReason exitReason,
            out _);

        if (transition is double at)
        {
            entry.NextEventAt = at;
            entry.NextKind = entry.InRange ? RangeEventKind.Exit : RangeEventKind.Enter;
            entry.NextReason = entry.InRange ? exitReason : RangeExitReason.None;
            return;
        }

        ScheduleCustomRecheck(entry, motionA, motionB, now);
    }

    private static void ScheduleCustomRecheck(Entry entry, RoadMotion motionA, RoadMotion motionB, double now)
    {
        double? next = null;
        Consider(motionA, ref next, now);
        Consider(motionB, ref next, now);
        if (next is double at && at > now && entry.LastRecheckedAt != at)
            entry.RecheckAt = at;

        static void Consider(RoadMotion motion, ref double? earliest, double now)
        {
            if (motion.Until is not double u || !(u > now)) return;
            if (earliest is null || u < earliest.Value) earliest = u;
        }
    }

    private static double? EarliestOf(double? a, double? b) =>
        a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);

    private static RoadMotion ArrivalMotionAt(RoadMotion previous, double now) =>
        previous.IsMoving && previous.Course.NextWhenMoving is double stop && Math.Abs(now - stop) <= SameEps
            ? RoadMotion.Standing(previous.Course.SpotAt(previous.Course.NextStop))
            : previous;

    private static int CompareEvents(Entry a, Entry b)
    {
        // Exit before Enter at the same moment.
        if (a.NextKind != b.NextKind)
            return a.NextKind == RangeEventKind.Exit ? -1 : 1;
        // On Exit: smaller range exits first; on Enter: larger range enters first (sighting wraps contact).
        int rangeCmp = a.NextKind == RangeEventKind.Exit
            ? a.Watch.ExitRange.CompareTo(b.Watch.ExitRange)
            : b.Watch.Range.CompareTo(a.Watch.Range);
        if (rangeCmp != 0) return rangeCmp;
        return string.CompareOrdinal(a.Watch.Id, b.Watch.Id);
    }

    /// <summary>
    /// Walks exact piecewise-linear segments of both <see cref="RoadMotion"/>s over <c>[now, horizon]</c>, solving
    /// <c>|pA(t) - pB(t)|_xz^2 &lt;= range^2</c> in closed form on every segment, merging across bends, and probing
    /// <paramref name="mayMeet"/> at road-anchored marks (multiples of <paramref name="checkEveryMetres"/>) plus
    /// geometric interval landmarks. Zero heap allocations.
    /// </summary>
    private static double? SolveNextTransition(
        RoadMotion first,
        RoadMotion second,
        double now,
        double horizon,
        double range,
        double checkEveryMetres,
        bool currentlyInRange,
        IRangeRules? rules,
        RangeWatch? watch,
        Func<double, Spot, Spot, bool>? mayMeet,
        out RangeExitReason exitReason,
        out bool touchesHorizon)
    {
        exitReason = RangeExitReason.None;
        touchesHorizon = false;
        double rangeSq = range * range;
        bool hasFilter = rules is not null || mayMeet is not null;

        // Both stationary: no motion over [now, horizon].
        if (!first.IsMoving && !second.IsMoving)
        {
            double dSq = FlatSq(first.Stationary.Feet, second.Stationary.Feet);
            bool inHoriz = dSq <= rangeSq + SameEps;
            bool meets = inHoriz && (!hasFilter || CheckMeetSpots(rules, watch, mayMeet, now, first.Stationary, second.Stationary));
            if (!currentlyInRange && meets) return now;
            if (currentlyInRange && !meets)
            {
                exitReason = inHoriz ? RangeExitReason.Blocked : RangeExitReason.Parted;
                return now;
            }
            touchesHorizon = meets;
            return null;
        }

        // Degenerate zero-length window at now (horizon == now).
        if (horizon <= now + RoundEps)
        {
            Spot sa = first.SpotAt(now);
            Spot sb = second.SpotAt(now);
            double dSq = FlatSq(sa.Feet, sb.Feet);
            bool inHoriz = dSq <= rangeSq + SameEps;
            bool meets = inHoriz && (!hasFilter || CheckMeetSpots(rules, watch, mayMeet, now, sa, sb));
            if (!currentlyInRange && meets) return now;
            if (currentlyInRange && !meets)
            {
                exitReason = inHoriz ? RangeExitReason.Blocked : RangeExitReason.Parted;
                return now;
            }
            touchesHorizon = meets;
            return null;
        }

        MotionCursor curA = MotionCursor.Create(first, now, horizon);
        MotionCursor curB = MotionCursor.Create(second, now, horizon);

        bool hasOpen = false;
        double openIn = 0, openOut = 0;
        double openClosestTime = 0, openClosestDistSq = double.PositiveInfinity;
        bool openSeparatingAtNow = false;
        double t = now;

        while (t < horizon - RoundEps)
        {
            double t1 = Math.Min(horizon, Math.Min(curA.SegEndTime, curB.SegEndTime));
            double dt = t1 - t;
            if (dt > 0)
            {
                curA.Sample(t, out double ax, out double az, out double avx, out double avz);
                curB.Sample(t, out double bx, out double bz, out double bvx, out double bvz);

                double dx = ax - bx, dz = az - bz;
                double dvx = avx - bvx, dvz = avz - bvz;
                double a = dvx * dvx + dvz * dvz;
                double b = 2.0 * (dx * dvx + dz * dvz);
                double c = dx * dx + dz * dz;
                double cp = c - rangeSq;

                bool hit = false;
                double uIn = 0, uOut = 0, uClosest = 0, minDistSq = c;

                if (a <= 1e-18)
                {
                    if (c <= rangeSq + SameEps)
                    {
                        hit = true;
                        uIn = 0;
                        uOut = dt;
                        uClosest = 0;
                        minDistSq = c;
                    }
                }
                else
                {
                    double disc = b * b - 4.0 * a * cp;
                    if (disc >= -1e-12 * a)
                    {
                        double root = Math.Sqrt(Math.Max(0.0, disc));
                        double r1 = (-b - root) / (2.0 * a);
                        double r2 = (-b + root) / (2.0 * a);
                        double clampedIn = Math.Max(0.0, r1);
                        double clampedOut = Math.Min(dt, r2);
                        if (clampedIn <= clampedOut + 1e-12)
                        {
                            hit = true;
                            uIn = Math.Min(clampedIn, dt);
                            uOut = Math.Max(uIn, Math.Min(clampedOut, dt));
                            uClosest = Math.Clamp(-b / (2.0 * a), uIn, uOut);
                            minDistSq = a * uClosest * uClosest + b * uClosest + c;
                        }
                    }
                }

                if (hit)
                {
                    double sIn = t + uIn;
                    double sOut = t + uOut;
                    double sClosest = t + uClosest;
                    // Moving strictly apart immediately after t == now (includes both leaving boundary b > 0 and exact grazing tangent b == 0, a > 0).
                    bool sepNow = t == now && uIn <= SameEps && uOut <= SameEps && a > 1e-18 && b >= -1e-12;

                    if (hasOpen && Math.Abs(sIn - openOut) <= SameEps)
                    {
                        openOut = sOut;
                        if (minDistSq < openClosestDistSq)
                        {
                            openClosestDistSq = minDistSq;
                            openClosestTime = sClosest;
                        }
                    }
                    else
                    {
                        if (hasOpen)
                        {
                            double? found = EvaluateInterval(
                                first, second, now, horizon, checkEveryMetres, openIn, openOut, openClosestTime, openSeparatingAtNow,
                                atHorizon: false, currentlyInRange, rules, watch, mayMeet, out exitReason, out touchesHorizon);
                            if (found is not null || currentlyInRange) return found;
                        }
                        hasOpen = true;
                        openIn = sIn;
                        openOut = sOut;
                        openClosestTime = sClosest;
                        openClosestDistSq = minDistSq;
                        openSeparatingAtNow = sepNow;
                    }
                }
                else if (hasOpen)
                {
                    double? found = EvaluateInterval(
                        first, second, now, horizon, checkEveryMetres, openIn, openOut, openClosestTime, openSeparatingAtNow,
                        atHorizon: false, currentlyInRange, rules, watch, mayMeet, out exitReason, out touchesHorizon);
                    if (found is not null || currentlyInRange) return found;
                    hasOpen = false;
                }
                else if (currentlyInRange)
                {
                    exitReason = RangeExitReason.Parted;
                    return now;
                }
            }

            t = t1;
            if (t >= curA.SegEndTime - RoundEps) curA.Advance(t, horizon);
            if (t >= curB.SegEndTime - RoundEps) curB.Advance(t, horizon);
        }

        if (hasOpen)
        {
            bool atEnd = Math.Abs(openOut - horizon) <= SameEps;
            return EvaluateInterval(
                first, second, now, horizon, checkEveryMetres, openIn, openOut, openClosestTime, openSeparatingAtNow,
                atEnd, currentlyInRange, rules, watch, mayMeet, out exitReason, out touchesHorizon);
        }

        if (currentlyInRange)
        {
            exitReason = RangeExitReason.Parted;
            return now;
        }
        return null;
    }

    private static double? EvaluateInterval(
        RoadMotion first,
        RoadMotion second,
        double now,
        double horizon,
        double checkEveryMetres,
        double hIn,
        double hOut,
        double hClosest,
        bool separatingAtNow,
        bool atHorizon,
        bool currentlyInRange,
        IRangeRules? rules,
        RangeWatch? watch,
        Func<double, Spot, Spot, bool>? mayMeet,
        out RangeExitReason exitReason,
        out bool touchesHorizon)
    {
        exitReason = RangeExitReason.None;
        touchesHorizon = atHorizon;
        bool hasFilter = rules is not null || mayMeet is not null;

        if (!currentlyInRange)
        {
            if (separatingAtNow && hOut <= now + SameEps) return null;

            if (!hasFilter)
                return Math.Max(now, RoundUpClamped(hIn, horizon));

            if (CheckMeet(first, second, rules, watch, mayMeet, hIn))
                return Math.Max(now, RoundUpClamped(hIn, horizon));

            // Walk road-anchored probe points (fixed multiples of checkEveryMetres on each road) plus hClosest and hOut.
            // Because these marks belong to the road geometry rather than to 'now', cutting Clock.Pass differently never changes detection.
            double? flipped = FindFirstBarrierFlip(first, second, hIn, hOut, horizon, hClosest, checkEveryMetres, rules, watch, mayMeet, want: true);
            if (flipped is double tEnter)
                return Math.Max(now, tEnter);
            return null;
        }

        // Currently InRange: verify continuity from now.
        if (hIn > now + SameEps || (separatingAtNow && hOut <= now + SameEps))
        {
            touchesHorizon = false;
            exitReason = RangeExitReason.Parted;
            return now;
        }

        if (hasFilter)
        {
            if (!CheckMeet(first, second, rules, watch, mayMeet, now))
            {
                touchesHorizon = false;
                exitReason = RangeExitReason.Blocked;
                return now;
            }

            double? flipped = FindFirstBarrierFlip(first, second, now, hOut, horizon, hClosest, checkEveryMetres, rules, watch, mayMeet, want: false);
            if (flipped is double tExit)
            {
                touchesHorizon = false;
                exitReason = RangeExitReason.Blocked;
                return Math.Max(now, tExit);
            }
        }

        if (atHorizon) return null;
        exitReason = RangeExitReason.Parted;
        return Math.Max(now, RoundUpClamped(hOut, horizon));
    }

    /// <summary>
    /// Probes <paramref name="rules"/> / <paramref name="mayMeet"/> in chronological order at road-anchored marks (multiples of
    /// <paramref name="stride"/> along each moving road), plus <paramref name="hClosest"/> and <paramref name="end"/>, bisecting
    /// the first bracket where the barrier check flips to <paramref name="want"/>. Zero heap allocations.
    /// </summary>
    private static double? FindFirstBarrierFlip(
        RoadMotion first,
        RoadMotion second,
        double start,
        double end,
        double horizon,
        double hClosest,
        double stride,
        IRangeRules? rules,
        RangeWatch? watch,
        Func<double, Spot, Spot, bool>? mayMeet,
        bool want)
    {
        if (end <= start + RoundEps) return null;

        RoadMarkStepper marksA = RoadMarkStepper.Create(first, start, end, stride);
        RoadMarkStepper marksB = RoadMarkStepper.Create(second, start, end, stride);
        bool hasClosest = hClosest > start + RoundEps && hClosest < end - RoundEps;
        double lastChecked = start;

        while (true)
        {
            double next = end;
            int source = 0; // 0 = end, 1 = A, 2 = B, 3 = closest

            if (marksA.HasNext && marksA.Time < next) { next = marksA.Time; source = 1; }
            if (marksB.HasNext && marksB.Time < next) { next = marksB.Time; source = 2; }
            if (hasClosest && hClosest < next) { next = hClosest; source = 3; }

            if (next > lastChecked + RoundEps)
            {
                if (CheckMeet(first, second, rules, watch, mayMeet, next) == want)
                    return ResolveFirstMatchingTick(first, second, rules, watch, mayMeet, lastChecked, next, horizon, want);
                lastChecked = next;
            }

            if (source == 0) return null;
            if (source == 1) marksA.Advance(end);
            else if (source == 2) marksB.Advance(end);
            else hasClosest = false;
        }
    }

    private static bool CheckMeet(RoadMotion first, RoadMotion second, IRangeRules? rules, RangeWatch? watch, Func<double, Spot, Spot, bool>? mayMeet, double moment)
    {
        Spot a = first.SpotAt(moment);
        Spot b = second.SpotAt(moment);
        return CheckMeetSpots(rules, watch, mayMeet, moment, a, b);
    }

    private static bool CheckMeetSpots(IRangeRules? rules, RangeWatch? watch, Func<double, Spot, Spot, bool>? mayMeet, double moment, in Spot first, in Spot second) =>
        rules is not null ? rules.MayMeet(watch!, moment, first, second) : mayMeet!(moment, first, second);

    /// <summary>
    /// Binary-searches directly on integer millisecond ticks (<see cref="RoadCourse.TimeDigits"/>) in <c>[lo, hi]</c> to find
    /// the unique smallest tick where the barrier predicate matches <paramref name="want"/>. Because ticks are canonical,
    /// reloading or cutting time at any point before the flip always resolves to the exact same tick.
    /// </summary>
    private static double ResolveFirstMatchingTick(
        RoadMotion first,
        RoadMotion second,
        IRangeRules? rules,
        RangeWatch? watch,
        Func<double, Spot, Spot, bool>? mayMeet,
        double lo,
        double hi,
        double horizon,
        bool want)
    {
        long tickLo = (long)Math.Floor((lo + RoundEps) * TimeScale);
        long tickHi = (long)Math.Ceiling((hi - RoundEps) * TimeScale);
        long horizonTick = (long)Math.Floor((horizon + RoundEps) * TimeScale);
        if (tickHi > horizonTick)
        {
            if (horizonTick > tickLo && CheckMeet(first, second, rules, watch, mayMeet, horizonTick / TimeScale) == want)
                tickHi = horizonTick;
            else
                return horizon;
        }

        if (tickLo < 0 && lo >= 0) tickLo = 0;
        if (tickLo >= tickHi) return Math.Min(horizon, tickHi / TimeScale);

        // If tickLo itself already satisfies want (e.g. lo was slightly before tickLo + 0), check once so binary search maintains invariant (tickLo != want, tickHi == want).
        double tLoVal = tickLo / TimeScale;
        if (tLoVal >= lo - RoundEps && CheckMeet(first, second, rules, watch, mayMeet, tLoVal) == want)
            return Math.Min(horizon, tLoVal);

        while (tickHi - tickLo > 1)
        {
            long mid = tickLo + (tickHi - tickLo) / 2;
            if (CheckMeet(first, second, rules, watch, mayMeet, mid / TimeScale) == want) tickHi = mid;
            else tickLo = mid;
        }
        return Math.Min(horizon, tickHi / TimeScale);
    }

    private static double RoundUpClamped(double t, double horizon)
    {
        double rounded = Math.Ceiling((t - RoundEps) * TimeScale) / TimeScale;
        return rounded > horizon ? horizon : rounded;
    }

    private static double FlatSq(Vector3 a, Vector3 b)
    {
        double dx = (double)a.X - b.X, dz = (double)a.Z - b.Z;
        return dx * dx + dz * dz;
    }

    /// <summary>Zero-allocation iterator over road-anchored distance marks (k * stride) crossed in (start, end).</summary>
    private struct RoadMarkStepper
    {
        private readonly RoadCourse course;
        private readonly double stride;
        private long k;
        public bool HasNext;
        public double Time;

        private RoadMarkStepper(RoadCourse course, double stride, long k, bool hasNext, double time)
        {
            (this.course, this.stride, this.k, HasNext, Time) = (course, stride, k, hasNext, time);
        }

        public static RoadMarkStepper Create(RoadMotion motion, double start, double end, double stride)
        {
            if (!motion.IsMoving) return default;
            RoadCourse c = motion.Course;
            double effectiveStart = Math.Max(start, c.Since);
            if (effectiveStart >= end - RoundEps) return default;
            double mStart = c.At(effectiveStart);
            long k = c.Direction == RoadDirection.Forward
                ? (long)Math.Floor(mStart / stride) + 1
                : (long)Math.Ceiling(mStart / stride) - 1;
            RoadMarkStepper stepper = new(c, stride, k, false, 0);
            stepper.Locate(effectiveStart, end);
            return stepper;
        }

        public void Advance(double end)
        {
            k += course.Direction == RoadDirection.Forward ? 1 : -1;
            Locate(Time, end);
        }

        private void Locate(double after, double end)
        {
            double mark = k * stride;
            bool inBounds = course.Direction == RoadDirection.Forward
                ? mark <= course.NextStop + SameEps
                : mark >= course.NextStop - SameEps;
            if (!inBounds)
            {
                HasNext = false;
                return;
            }
            double t = course.Since + Math.Abs(mark - course.Metres) / course.Speed;
            if (t <= after + RoundEps)
            {
                k += course.Direction == RoadDirection.Forward ? 1 : -1;
                mark = k * stride;
                inBounds = course.Direction == RoadDirection.Forward
                    ? mark <= course.NextStop + SameEps
                    : mark >= course.NextStop - SameEps;
                if (!inBounds)
                {
                    HasNext = false;
                    return;
                }
                t = course.Since + Math.Abs(mark - course.Metres) / course.Speed;
            }
            if (t < end - RoundEps)
            {
                HasNext = true;
                Time = t;
            }
            else
            {
                HasNext = false;
            }
        }
    }

    private struct MotionCursor
    {
        private readonly bool moving;
        private readonly RoadCourse course;
        private readonly Vector3 fixedFeet;
        private bool waitingForSince;
        private int seg;
        public double SegEndTime;

        private MotionCursor(bool moving, RoadCourse course, Vector3 fixedFeet, bool waitingForSince, int seg, double segEndTime)
        {
            (this.moving, this.course, this.fixedFeet, this.waitingForSince, this.seg, SegEndTime) =
                (moving, course, fixedFeet, waitingForSince, seg, segEndTime);
        }

        public static MotionCursor Create(RoadMotion motion, double now, double horizon)
        {
            if (!motion.IsMoving)
                return new(false, default, motion.Stationary.Feet, false, 0, horizon);

            RoadCourse c = motion.Course;
            if (now < c.Since - RoundEps)
            {
                Vector3 holdFeet = c.SpotAt(c.Metres).Feet;
                return new(true, c, holdFeet, waitingForSince: true, 0, Math.Min(horizon, c.Since));
            }

            double mNow = c.At(now);
            ReadOnlySpan<double> vm = c.Road.VertexMetres;
            int segCount = vm.Length - 1;
            int seg = FindSegment(vm, segCount, mNow, c.Direction);
            double endTime = SegmentEndTime(c, vm, seg, horizon);
            return new(true, c, default, waitingForSince: false, seg, endTime);
        }

        public readonly void Sample(double moment, out double x, out double z, out double vx, out double vz)
        {
            if (!moving || waitingForSince)
            {
                x = fixedFeet.X;
                z = fixedFeet.Z;
                vx = 0;
                vz = 0;
                return;
            }

            ReadOnlySpan<Vector3> pts = course.Road.VertexPoints;
            ReadOnlySpan<double> vm = course.Road.VertexMetres;
            double segLen = vm[seg + 1] - vm[seg];
            double along = course.At(moment);
            double frac = (along - vm[seg]) / segLen;

            Vector3 p0 = pts[seg], p1 = pts[seg + 1];
            double dx = (double)p1.X - p0.X, dz = (double)p1.Z - p0.Z;
            x = p0.X + dx * frac;
            z = p0.Z + dz * frac;

            double scale = (course.Direction == RoadDirection.Forward ? course.Speed : -course.Speed) / segLen;
            vx = dx * scale;
            vz = dz * scale;
        }

        public void Advance(double now, double horizon)
        {
            if (!moving)
            {
                SegEndTime = horizon;
                return;
            }

            ReadOnlySpan<double> vm = course.Road.VertexMetres;
            int segCount = vm.Length - 1;
            if (waitingForSince)
            {
                waitingForSince = false;
                double mStart = course.At(now);
                seg = FindSegment(vm, segCount, mStart, course.Direction);
                SegEndTime = SegmentEndTime(course, vm, seg, horizon);
                if (SegEndTime <= now + RoundEps) SegEndTime = horizon;
                return;
            }

            if (course.Direction == RoadDirection.Forward)
            {
                if (seg + 1 < segCount) seg++;
            }
            else
            {
                if (seg > 0) seg--;
            }
            SegEndTime = SegmentEndTime(course, vm, seg, horizon);
            if (SegEndTime <= now + RoundEps)
            {
                double mNow = course.At(now);
                int located = FindSegment(vm, segCount, mNow, course.Direction);
                if (located != seg)
                {
                    seg = located;
                    SegEndTime = SegmentEndTime(course, vm, seg, horizon);
                }
                if (SegEndTime <= now + RoundEps) SegEndTime = horizon;
            }
        }

        private static int FindSegment(ReadOnlySpan<double> vm, int segCount, double along, RoadDirection direction)
        {
            if (direction == RoadDirection.Forward)
            {
                int found = 0;
                for (int i = 0; i < segCount; i++)
                {
                    if (vm[i] <= along + 1e-9) found = i;
                    else break;
                }
                return found;
            }
            else
            {
                int found = segCount - 1;
                for (int i = segCount - 1; i >= 0; i--)
                {
                    if (vm[i + 1] >= along - 1e-9) found = i;
                    else break;
                }
                return found;
            }
        }

        private static double SegmentEndTime(RoadCourse c, ReadOnlySpan<double> vm, int seg, double horizon)
        {
            double mark = c.Direction == RoadDirection.Forward
                ? Math.Min(vm[seg + 1], c.NextStop)
                : Math.Max(vm[seg], c.NextStop);
            double raw = c.Since + Math.Abs(mark - c.Metres) / c.Speed;
            return Math.Min(horizon, raw);
        }
    }
}
