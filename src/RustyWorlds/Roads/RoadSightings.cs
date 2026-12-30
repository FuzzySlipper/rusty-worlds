using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Noticing;
using RustyWorlds.Time;

namespace RustyWorlds.Roads;

/// <summary>
/// One directed sighting watch driven by a geometric <see cref="RangeWatch"/> interval in <see cref="RoadRanges"/>.
/// Register separate watches on the same <see cref="RangeWatchId"/> when both parties may notice one another under
/// different terrain, stealth, sound, or awareness rules.
/// </summary>
public sealed class SightingWatch
{
    /// <param name="id">Stable caller-chosen watch identity preserved across saves.</param>
    /// <param name="rangeWatchId">The <see cref="RangeWatch.Id"/> in <see cref="RoadRanges"/> that opens and closes the geometric sighting window.</param>
    /// <param name="observer">The party doing the looking or listening.</param>
    /// <param name="target">The party or object being watched for.</param>
    /// <param name="checkEvery">
    /// World-clock sampling interval in seconds while inside the geometric range window. Every watch states its own bound
    /// explicitly (there is no hidden default). Samples are anchored to world-clock multiples <c>k * checkEvery</c> (plus
    /// geometric range entry), so arbitrary playback cuts and mid-sighting saves never shift which moments are checked.
    /// </param>
    /// <param name="matter">The <see cref="Account.Matter"/> key written into <see cref="Knowledge"/> (defaults to <paramref name="target"/>.<see cref="RoadSubject.Id"/>).</param>
    /// <param name="observerHolder">The <see cref="Knowledge"/> holder name for the observer (defaults to <paramref name="observer"/>.<see cref="RoadSubject.Id"/>).</param>
    public SightingWatch(
        string id,
        string rangeWatchId,
        RoadSubject observer,
        RoadSubject target,
        double checkEvery,
        string? matter = null,
        string? observerHolder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(rangeWatchId);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(target);
        if (!(checkEvery > 0) || double.IsInfinity(checkEvery))
            throw new ArgumentOutOfRangeException(nameof(checkEvery), $"CheckEvery must be positive and finite, not {checkEvery}.");

        Id = id;
        RangeWatchId = rangeWatchId;
        Observer = observer;
        Target = target;
        CheckEvery = checkEvery;
        Matter = string.IsNullOrWhiteSpace(matter) ? target.Id : matter;
        ObserverHolder = string.IsNullOrWhiteSpace(observerHolder) ? observer.Id : observerHolder;
    }

    public string Id { get; }
    public string RangeWatchId { get; }
    public RoadSubject Observer { get; }
    public RoadSubject Target { get; }

    /// <summary>
    /// Stated world-clock sampling interval in seconds inside an active geometric range interval.
    /// A continuous visible window strictly longer than this bound is guaranteed to be sampled (for gradual
    /// <see cref="Taking"/> buildup, see <see cref="RoadSightings.GuaranteedNoticeWindow"/>); briefer glimpses
    /// shorter than this bound may fall between anchored ticks and go unnoticed.
    /// </summary>
    public double CheckEvery { get; }

    /// <summary>The <see cref="Account.Matter"/> key stored in <see cref="Knowledge"/>.</summary>
    public string Matter { get; }

    /// <summary>The <see cref="Knowledge"/> holder name receiving sightings for <see cref="Observer"/>.</summary>
    public string ObserverHolder { get; }
}

/// <summary>
/// Watches a <see cref="RangeWatch"/> interval (typically between a traveller and a trail spot or fork) so
/// <see cref="RoadSightings"/> inspects <see cref="Traces"/> once at the geometric entry moment without polling.
/// </summary>
public sealed class TraceWatch
{
    public TraceWatch(
        string id,
        string rangeWatchId,
        RoadSubject observer,
        double withinMetres,
        string? observerHolder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(rangeWatchId);
        ArgumentNullException.ThrowIfNull(observer);
        if (!(withinMetres > 0) || double.IsInfinity(withinMetres))
            throw new ArgumentOutOfRangeException(nameof(withinMetres), $"WithinMetres must be positive and finite, not {withinMetres}.");

        Id = id;
        RangeWatchId = rangeWatchId;
        Observer = observer;
        WithinMetres = withinMetres;
        ObserverHolder = string.IsNullOrWhiteSpace(observerHolder) ? observer.Id : observerHolder;
    }

    public string Id { get; }
    public string RangeWatchId { get; }
    public RoadSubject Observer { get; }
    public double WithinMetres { get; }
    public string ObserverHolder { get; }
}

/// <summary>What one directed sensing check found at an anchored world-clock moment inside a range interval.</summary>
/// <param name="Brings">
/// How much reaches the observer per second: <c>0</c> when blocked or hidden, <see cref="float.PositiveInfinity"/> for an
/// unmistakable clear sighting, or a positive rate feeding <see cref="Aware"/> / <see cref="Taking"/> buildup.
/// </param>
/// <param name="How">Direct sense used (<see cref="How.Saw"/>, <see cref="How.Heard"/>, <see cref="How.Smelled"/>, or <see cref="How.Felt"/>).</param>
/// <param name="Sure">Initial confidence of the direct sighting.</param>
/// <param name="What">Short game-defined label stored in <see cref="Account.What"/> (for example "spotted" or "heard").</param>
/// <param name="ObservedAt">Observed location and heading (<see cref="Spot"/>), or null when the sense gives no location.</param>
/// <param name="Within">Initial spatial uncertainty in metres (0 for clear sight, wider for distant sound).</param>
/// <param name="GiveOrTake">Initial time uncertainty in seconds.</param>
/// <param name="Why">Optional plain-words note describing what was noticed (never naming anything not yet known).</param>
public readonly record struct SightingCheck(
    float Brings,
    How How = How.Saw,
    Sure Sure = Sure.Certain,
    string What = "spotted",
    Spot? ObservedAt = null,
    float Within = 0,
    double GiveOrTake = 0,
    string? Why = null)
{
    /// <summary>Nothing reached the observer (blocked by terrain, cover, stealth, distance, or facing).</summary>
    public static SightingCheck None => default;

    /// <summary>Clearly sensed immediately (reaches <see cref="Awareness.Knows"/> on this look when <see cref="Taking.Warns"/> is 0), with optional <paramref name="observedAt"/>.</summary>
    public static SightingCheck Clear(
        Spot? observedAt = null,
        How how = How.Saw,
        Sure sure = Sure.Certain,
        string what = "spotted",
        float within = 0,
        string? why = null) =>
        new(float.PositiveInfinity, how, sure, what, observedAt, within, 0, why);

    /// <summary>Gradual sensing rate (<paramref name="brings"/> per second) feeding <see cref="Aware"/> and <see cref="Taking"/> buildup.</summary>
    public static SightingCheck AtRate(
        float brings,
        Spot? observedAt = null,
        How how = How.Saw,
        Sure sure = Sure.Certain,
        string what = "spotted",
        float within = 0,
        string? why = null) =>
        new(brings, how, sure, what, observedAt, within, 0, why);
}

/// <summary>How a known record of a matter stands right now, derived from <see cref="Knowledge"/> and live watch state.</summary>
public enum SightingKind
{
    /// <summary>Currently in direct sight or active sensing; location is fresh as of the latest check.</summary>
    Live,

    /// <summary>Previously sensed directly and now out of sight; frozen at the last observed time and spot.</summary>
    LastSeen,

    /// <summary>Found from traces left behind (such as tracks); records when and which way the trace was made.</summary>
    Trail,

    /// <summary>Learned secondhand from a dispatch, note, rumour, or another party; describes a past moment.</summary>
    Report,
}

/// <summary>
/// Read-only view of one known sighting, track, or report read straight out of <see cref="Knowledge"/>.
/// Separates event time (<see cref="EventAt"/>), learning time (<see cref="LearnedAt"/>), source (<see cref="How"/>,
/// <see cref="Began"/>, <see cref="From"/>), confidence (<see cref="Sure"/>), and last observed location (<see cref="Where"/>,
/// <see cref="Within"/>) so each game can render or use sightings its own way without an imposed map display.
/// </summary>
public sealed record SightingRecord(
    string Observer,
    string Matter,
    string What,
    SightingKind Kind,
    double EventAt,
    double LearnedAt,
    double FreshAt,
    How How,
    string Began,
    string? From,
    Sure Sure,
    Spot? Where,
    float Within,
    double GiveOrTake,
    long AccountNumber)
{
    /// <summary>True only while direct sensing currently sees the target (fresh updates still arriving).</summary>
    public bool IsLive => Kind == SightingKind.Live;

    /// <summary>True once sight is lost or when learned from tracks or a secondhand report.</summary>
    public bool IsStale => Kind != SightingKind.Live;
}

/// <summary>What an observer currently goes by for one matter, alongside any older or weaker accounts they also remember.</summary>
public readonly record struct SightingSummary(SightingRecord? Goes, IReadOnlyList<SightingRecord> Others);

/// <summary>What changed when something was actually noticed, lost, found, or reported.</summary>
public enum SightingEventKind
{
    /// <summary>Gradual noticing reached <see cref="Awareness.Uneasy"/>.</summary>
    Uneasy,

    /// <summary>Observer noticed the target (entered live sight).</summary>
    Spotted,

    /// <summary>Observer lost live sight of the target; fresh position updates have stopped.</summary>
    LostSight,

    /// <summary>Observer found a trace (such as wheel tracks) left behind.</summary>
    FoundTrace,

    /// <summary>Observer received a secondhand report or dated dispatch.</summary>
    ReceivedReport,
}

/// <summary>One notification raised only when something is actually noticed, lost, found, or reported — never on hidden range crossings.</summary>
public sealed record SightingEvent(
    SightingEventKind Kind,
    string Observer,
    string Matter,
    double At,
    string? WatchId = null,
    SightingRecord? Record = null,
    string? Why = null,
    bool Reacquired = false);

/// <summary>How a game reacts to a sighting event.</summary>
public enum SightingActionKind
{
    /// <summary>Keep the knowledge entry silently; road travel continues undisturbed.</summary>
    Note,

    /// <summary>Issue a warning via <see cref="ISightingRules.Warned"/> without stopping travel.</summary>
    Warn,

    /// <summary>Issue a warning and interrupt road travel at the exact sighting moment (never for hidden/unnoticed parties).</summary>
    Interrupt,
}

/// <summary>A game's chosen reaction to a <see cref="SightingEvent"/>.</summary>
public readonly record struct SightingReaction(SightingActionKind Kind, string? Why = null)
{
    public static SightingReaction Note => new(SightingActionKind.Note);
    public static SightingReaction Warn(string? why = null) => new(SightingActionKind.Warn, why);
    public static SightingReaction Interrupt(string? why = null) => new(SightingActionKind.Interrupt, why);
}

/// <summary>What a game decides and hears for terrain-dependent road sightings, traces, and reports (<see cref="RoadSightings"/>).</summary>
public interface ISightingRules
{
    /// <summary>
    /// Evaluates whether <see cref="SightingWatch.Observer"/> senses <see cref="SightingWatch.Target"/> at
    /// <paramref name="moment"/> from <paramref name="observer"/> and <paramref name="target"/>, taking ground, visibility,
    /// weather, light, sound, or stealth into account. Return <see cref="SightingCheck.None"/> when nothing reaches them.
    /// </summary>
    SightingCheck Check(SightingWatch watch, double moment, in Spot observer, in Spot target);

    /// <summary>
    /// How <see cref="SightingWatch.Observer"/> takes things in. Defaults to immediate deterministic recognition
    /// (<c>Warns = 0, Follows = 0, Chance = 0</c>); return <c>new Taking()</c> (or custom numbers) for gradual
    /// <see cref="Noticing"/> buildup.
    /// </summary>
    Taking By(SightingWatch watch) => new() { Warns = 0, Follows = 0, Chance = 0 };

    /// <summary>
    /// Turns a remaining <see cref="Trace"/> found by <paramref name="observer"/> into a <see cref="Knowledge"/>
    /// <see cref="Account"/> describing when (<c>trace.At</c>) and which way (<c>trace.Where</c>) it was made — never
    /// disclosing where the party is now — or returns null if the trace is too faint or irrelevant.
    /// </summary>
    Account? OnTrace(string observer, Trace trace, float left, double moment) => null;

    /// <summary>Decides whether to mark silently, warn, or interrupt road travel when something is actually noticed, lost, found, or reported.</summary>
    SightingReaction React(SightingEvent happened) => SightingReaction.Note;

    /// <summary>Called when <see cref="React"/> chose <see cref="SightingActionKind.Warn"/> or <see cref="SightingActionKind.Interrupt"/>.</summary>
    void Warned(SightingEvent happened, string why) { }
}

/// <summary>Minimal saved watch state for one <see cref="SightingWatch"/>. All sighting facts themselves live in <see cref="Knowledge"/>.</summary>
public sealed record SightingWatchState(
    string Id,
    bool InRange,
    bool InSight,
    double? LastCheckedAt = null,
    double? PendingEntryAt = null,
    Aware? Aware = null,
    How? LiveHow = null,
    string? LiveWhat = null,
    bool EverSpotted = false,
    Sure? LiveSure = null,
    float LiveWithin = 0,
    double LiveGiveOrTake = 0,
    bool LiveHasSpot = false);

/// <summary>
/// Terrain-dependent road sightings built on <see cref="RoadRanges"/> (W3), <see cref="Noticing"/> (<see cref="Aware"/> /
/// <see cref="Taking"/>), <see cref="Knowledge"/>, <see cref="Traces"/>, and the one <see cref="Clock"/>.
/// <para>Only explicitly watched directed pairs are checked, and only while inside their geometric <see cref="RangeWatch"/>
/// interval — never all pairs, never <see cref="LooksAgain"/>, and never requiring the full scene to be resident. Checks
/// run at geometric range entry and at world-clock multiples <c>k * CheckEvery</c>, so arbitrary playback cuts and
/// mid-sighting saves hit the exact same samples. Entering or leaving range while unnoticed never stops the clock or leaks
/// that a hidden party is near.</para>
/// <para>All sighting knowledge lives in <see cref="Knowledge"/> (no second memory). Loss of sight immediately flips
/// <see cref="IsInSight"/> to false and stops <see cref="Knowledge.Keeps"/> updates everywhere. Register
/// <c>new Due("sightings", () =&gt; sightings.NextAt, sightings.SettleAt)</c> on <see cref="Clock"/> right after
/// <see cref="RoadRanges"/>.</para>
/// </summary>
public sealed class RoadSightings : IExplains
{
    private const double SameEps = 1e-9;

    private sealed class WatchEntry(SightingWatch watch)
    {
        public readonly SightingWatch Watch = watch;
        public bool InRange;
        public bool InSight;
        public double? LastCheckedAt;
        public double? PendingEntryAt;
        public double NextDue = double.PositiveInfinity;
        public Aware? Aware;
        public How? LiveHow;
        public string? LiveWhat;
        public Sure? LiveSure;
        public float LiveWithin;
        public double LiveGiveOrTake;
        public bool LiveHasSpot;
        public bool EverSpotted;
    }

    private sealed class TraceEntry(TraceWatch watch)
    {
        public readonly TraceWatch Watch = watch;
        public double? PendingAt;
        public Spot? PendingSpot;
    }

    private readonly Clock clock;
    private readonly Knowledge knowledge;
    private readonly ISightingRules rules;
    private readonly RoadTravel? travel;
    private readonly Traces? traces;
    private readonly List<WatchEntry> entries = [];
    private readonly Dictionary<string, WatchEntry> byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SightingWatchState> pendingStates = new(StringComparer.Ordinal);
    private readonly List<SightingWatch> watches = [];
    private readonly List<TraceEntry> traceEntries = [];
    private readonly Dictionary<string, TraceEntry> traceById = new(StringComparer.Ordinal);
    private readonly List<TraceWatch> traceWatches = [];
    private readonly List<(Trace Trace, float Left)> traceBuffer = [];
    private int entriesVersion;

    public RoadSightings(Clock clock, Knowledge knowledge, ISightingRules rules, RoadTravel? travel = null, Traces? traces = null)
    {
        this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        this.knowledge = knowledge ?? throw new ArgumentNullException(nameof(knowledge));
        this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        this.travel = travel;
        this.traces = traces;
    }

    /// <summary>The shared knowledge record where every sighting, trace, and report lives.</summary>
    public Knowledge Knowledge => knowledge;

    /// <summary>Currently registered directed sighting watches.</summary>
    public IReadOnlyList<SightingWatch> Watches => watches;

    /// <summary>Currently registered trace watches.</summary>
    public IReadOnlyList<TraceWatch> TraceWatches => traceWatches;

    /// <summary>Whether any directed sighting or trace watch is registered.</summary>
    public bool HasWatches => entries.Count > 0 || traceEntries.Count > 0;

    /// <summary>Registers a directed sighting watch driven by a geometric <see cref="RangeWatch"/>.</summary>
    public void Watch(SightingWatch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);
        if (byId.ContainsKey(watch.Id))
            throw new ArgumentException($"A sighting watch named '{watch.Id}' is already registered.", nameof(watch));

        WatchEntry entry = new(watch);
        if (pendingStates.Remove(watch.Id, out SightingWatchState? restored))
            ApplyState(entry, restored);
        int insertAt = 0;
        while (insertAt < entries.Count && string.CompareOrdinal(entries[insertAt].Watch.Id, watch.Id) < 0) insertAt++;
        entries.Insert(insertAt, entry);
        byId[watch.Id] = entry;
        watches.Add(watch);
        entriesVersion++;
    }

    /// <summary>Removes a directed sighting watch by <paramref name="watchId"/>.</summary>
    public bool Unwatch(string watchId)
    {
        if (!byId.Remove(watchId, out WatchEntry? entry)) return false;
        entries.Remove(entry);
        watches.Remove(entry.Watch);
        entriesVersion++;
        return true;
    }

    /// <summary>Registers a trace watch that inspects <see cref="Traces"/> when its <see cref="RangeWatch"/> enters range.</summary>
    public void WatchTraces(TraceWatch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);
        if (traces is null)
            throw new InvalidOperationException("Cannot register a TraceWatch when RoadSightings was created without a Traces store.");
        if (traceById.ContainsKey(watch.Id))
            throw new ArgumentException($"A trace watch named '{watch.Id}' is already registered.", nameof(watch));

        TraceEntry entry = new(watch);
        int insertAt = 0;
        while (insertAt < traceEntries.Count && string.CompareOrdinal(traceEntries[insertAt].Watch.Id, watch.Id) < 0) insertAt++;
        traceEntries.Insert(insertAt, entry);
        traceById[watch.Id] = entry;
        traceWatches.Add(watch);
        entriesVersion++;
    }

    /// <summary>Removes a trace watch by <paramref name="watchId"/>.</summary>
    public bool UnwatchTraces(string watchId)
    {
        if (!traceById.Remove(watchId, out TraceEntry? entry)) return false;
        traceEntries.Remove(entry);
        traceWatches.Remove(entry.Watch);
        entriesVersion++;
        return true;
    }

    /// <summary>Whether the directed watch currently has live direct sight (fresh updates still arriving).</summary>
    public bool IsInSight(string watchId) => byId.TryGetValue(watchId, out WatchEntry? entry)
        ? entry.InSight
        : throw new KeyNotFoundException($"No sighting watch named '{watchId}' is registered.");

    /// <summary>Current <see cref="Awareness"/> state for <paramref name="watchId"/>.</summary>
    public Awareness AwarenessOf(string watchId) => byId.TryGetValue(watchId, out WatchEntry? entry)
        ? entry.Aware?.How ?? Awareness.Unaware
        : throw new KeyNotFoundException($"No sighting watch named '{watchId}' is registered.");

    /// <summary>Whether <paramref name="observer"/> currently has live direct sight of <paramref name="matter"/> through any watch.</summary>
    public bool SeesNow(string observer, string matter)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            WatchEntry entry = entries[i];
            if (entry.InSight
                && string.Equals(entry.Watch.ObserverHolder, observer, StringComparison.Ordinal)
                && string.Equals(entry.Watch.Matter, matter, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Computes the two separate bounds for a sighting watch:
    /// <list type="bullet">
    /// <item><b>Look bound:</b> any continuous visible window strictly longer than <paramref name="checkEvery"/> is guaranteed to be sampled at least once.</item>
    /// <item><b>Noticing bound (this method):</b> any continuous visible window strictly longer than the returned duration (at constant rate
    /// <paramref name="brings"/> &gt; <paramref name="taking"/>.<see cref="Taking.Fades"/>) is guaranteed to reach <see cref="Awareness.Knows"/>,
    /// accounting for the worst-case wait for the first anchored sample plus the gradual <see cref="Aware"/> buildup and <see cref="Taking.Warns"/>.</item>
    /// </list>
    /// Returns <see cref="double.PositiveInfinity"/> when <paramref name="brings"/> does not overcome <see cref="Taking.Fades"/>.
    /// </summary>
    public static double GuaranteedNoticeWindow(double checkEvery, float brings, double enough, in Taking taking)
    {
        if (!(checkEvery > 0) || double.IsInfinity(checkEvery))
            throw new ArgumentOutOfRangeException(nameof(checkEvery), $"CheckEvery must be positive and finite, not {checkEvery}.");
        if (!(enough > 0) || double.IsInfinity(enough))
            throw new ArgumentOutOfRangeException(nameof(enough), $"Enough must be positive and finite, not {enough}.");

        const double nearly = 1e-6;
        if (float.IsPositiveInfinity(brings))
        {
            long warnTicks = taking.Warns <= 0 ? 0 : (long)Math.Ceiling(Math.Max(0, taking.Warns - nearly) / checkEvery);
            while (warnTicks * checkEvery < taking.Warns - nearly) warnTicks++;
            return (1 + warnTicks) * checkEvery;
        }

        // Match Aware.Look's exact float subtraction (Math.Min(Brought, brings) - by.Fades) and non-epsilon alarm tests.
        float netFloat = brings - taking.Fades;
        if (!(brings > taking.Fades) || !(netFloat > 0f)) return double.PositiveInfinity;

        double net = netFloat;
        double step = net * checkEvery;
        if (!(step > 0)) return double.PositiveInfinity;

        long sumTicks = Math.Max(1, (long)Math.Ceiling(Math.Max(0, enough - nearly) / step));
        double alarmThreshold = Math.Min(enough * 0.5, Math.Max(0, enough - net));
        long alarmTicks = alarmThreshold <= 0 ? 0 : (long)Math.Ceiling(alarmThreshold / step);
        long afterAlarmTicks = taking.Warns <= 0 ? 0 : (long)Math.Ceiling(Math.Max(0, taking.Warns - nearly) / checkEvery);
        while (afterAlarmTicks * checkEvery < taking.Warns - nearly) afterAlarmTicks++;

        long estimatedAfterFirst = Math.Max(sumTicks, alarmTicks + afterAlarmTicks);
        if (estimatedAfterFirst <= 100_000)
        {
            // Simulate Aware.Look directly from worst-case post-blocked state (Brought = 0, Sum = 0, Unaware)
            // so iterative accumulation and non-epsilon alarm comparisons match Aware.Look bit-for-bit.
            Aware probe = new() { Enough = enough, Looked = 0, Brought = 0, How = Awareness.Unaware };
            long limit = estimatedAfterFirst + 8;
            for (long tick = 1; tick <= limit; tick++)
            {
                probe.Look(tick * checkEvery, brings, taking);
                if (probe.How == Awareness.Knows)
                    return tick * checkEvery;
            }
        }

        while (AlarmShort(alarmTicks)) alarmTicks++;
        while (Math.Min(enough, sumTicks * step) < enough - nearly) sumTicks++;
        long neededAfterFirstLook = Math.Max(sumTicks, alarmTicks + afterAlarmTicks);
        return (1 + neededAfterFirstLook) * checkEvery;

        bool AlarmShort(long ticks)
        {
            double s = Math.Min(enough, ticks * step);
            return !(s * 2 >= enough || enough - s <= net);
        }
    }

    /// <summary>
    /// Hand on <see cref="IRangeRules.Entered"/> here. Opens the geometric range window for any matching
    /// <see cref="SightingWatch"/> or <see cref="TraceWatch"/> without leaking anything or stopping the clock.
    /// </summary>
    public void RangeEntered(RangeEvent entered)
    {
        ArgumentNullException.ThrowIfNull(entered);
        if (entered.Event != RangeEventKind.Enter) return;

        for (int i = 0; i < entries.Count; i++)
        {
            WatchEntry entry = entries[i];
            if (!string.Equals(entry.Watch.RangeWatchId, entered.WatchId, StringComparison.Ordinal)) continue;
            if (entry.InRange) continue;
            entry.InRange = true;
            entry.PendingEntryAt = entered.At;
            UpdateNextDue(entry);
        }

        for (int i = 0; i < traceEntries.Count; i++)
        {
            TraceEntry entry = traceEntries[i];
            if (!string.Equals(entry.Watch.RangeWatchId, entered.WatchId, StringComparison.Ordinal)) continue;
            entry.PendingAt = entered.At;
            entry.PendingSpot = SpotOf(entered, entry.Watch.Observer.Id);
        }
    }

    /// <summary>
    /// Hand on <see cref="IRangeRules.Exited"/> here. Closes the geometric range window immediately; if the observer
    /// had live sight, fresh updates stop at once and <see cref="SightingEventKind.LostSight"/> is raised. If the
    /// target was hidden (never noticed), exiting is completely silent.
    /// </summary>
    public void RangeExited(RangeEvent exited)
    {
        ArgumentNullException.ThrowIfNull(exited);
        if (exited.Event != RangeEventKind.Exit) return;

        for (int i = 0; i < entries.Count; i++)
        {
            WatchEntry entry = entries[i];
            if (!string.Equals(entry.Watch.RangeWatchId, exited.WatchId, StringComparison.Ordinal)) continue;

            // A zero-duration grazing touch (< 0.001 s) enters and exits at the exact same tick before any window opens.
            bool clearedUncheckedEntry = entry.PendingEntryAt is double pending && pending >= exited.At - SameEps;
            entry.InRange = false;
            entry.PendingEntryAt = null;
            entry.NextDue = double.PositiveInfinity;
            if (clearedUncheckedEntry) continue;

            bool wasInSight = entry.InSight;
            long? frozenAccount = entry.Aware?.Number;
            entry.InSight = false;
            ClearLiveQuality(entry);
            entry.LastCheckedAt = exited.At;

            if (entry.Aware is { } aware)
            {
                Taking by = rules.By(entry.Watch);
                if (aware.Looked < exited.At) aware.Look(exited.At, 0, by);
                if (aware.Gone(by)) entry.Aware = null;
            }

            if (wasInSight)
            {
                SightingRecord? frozen = frozenAccount is long num and > 0
                    ? FindRecord(entry.Watch.ObserverHolder, entry.Watch.Matter, num, exited.At)
                    : Best(entry.Watch.ObserverHolder, entry.Watch.Matter, exited.At).Goes;
                Emit(new SightingEvent(SightingEventKind.LostSight, entry.Watch.ObserverHolder, entry.Watch.Matter, exited.At, entry.Watch.Id, frozen));
            }
        }
    }

    /// <summary>
    /// Earliest world-clock moment at which any in-range sighting watch or pending trace watch needs checking, or null when
    /// no watched pair is currently within geometric range. Put on <see cref="Clock"/> right after <see cref="RoadRanges"/>.
    /// </summary>
    public double? NextAt
    {
        get
        {
            double earliest = double.PositiveInfinity;
            for (int i = 0; i < traceEntries.Count; i++)
            {
                if (traceEntries[i].PendingAt is double at && at < earliest)
                    earliest = at;
            }
            for (int i = 0; i < entries.Count; i++)
            {
                double next = entries[i].NextDue;
                if (next < earliest) earliest = next;
            }
            return double.IsPositiveInfinity(earliest) ? null : earliest;
        }
    }

    /// <summary>Settles every sighting and trace check due by <paramref name="moment"/> in deterministic chronological and ordinal-Id order.</summary>
    public void SettleAt(double moment)
    {
        const int guardLimit = 100_000;
        for (int step = 0; step < guardLimit; step++)
        {
            double chosenAt = double.PositiveInfinity;
            bool hasTrace = false;

            for (int i = 0; i < traceEntries.Count; i++)
            {
                if (traceEntries[i].PendingAt is double at && at <= moment && at <= chosenAt)
                {
                    chosenAt = at;
                    hasTrace = true;
                }
            }

            for (int i = 0; i < entries.Count; i++)
            {
                double at = entries[i].NextDue;
                if (at <= moment && at < chosenAt)
                {
                    chosenAt = at;
                    hasTrace = false;
                }
            }

            if (double.IsPositiveInfinity(chosenAt)) return;

            int beforeVersion = entriesVersion;
            if (hasTrace)
            {
                for (int i = 0; i < traceEntries.Count; i++)
                {
                    TraceEntry te = traceEntries[i];
                    if (te.PendingAt is not double at || at > chosenAt) continue;
                    Spot? spot = te.PendingSpot;
                    te.PendingAt = null;
                    te.PendingSpot = null;
                    if (spot is not Spot atSpot)
                    {
                        RoadMotion m = te.Watch.Observer.Describe(at);
                        if (!m.IsPresent) continue;
                        atSpot = m.SpotAt(at);
                    }
                    CheckTraces(te.Watch.ObserverHolder, atSpot, te.Watch.WithinMetres, traces!, at, te.Watch.Id);
                    if (entriesVersion != beforeVersion) break;
                }
                continue;
            }

            // Entries are kept in ordinal Id order: settle every watch due at chosenAt in a single pass.
            bool ran = false;
            for (int i = 0; i < entries.Count; i++)
            {
                WatchEntry entry = entries[i];
                if (!entry.InRange || entry.NextDue > chosenAt) continue;
                Evaluate(entry, chosenAt);
                ran = true;
                if (entriesVersion != beforeVersion) break;
            }
            if (!ran) return;
        }
        throw new InvalidOperationException($"RoadSightings.SettleAt({moment}) exceeded {guardLimit} checks.");
    }

    /// <summary>
    /// Delivers a secondhand report or dated dispatch into <see cref="Knowledge"/> (<see cref="Knowledge.Hears"/>),
    /// keeping its past event time (<see cref="Account.At"/>) and location (<see cref="Account.Where"/>) separate from
    /// <paramref name="moment"/> (learning time) without disclosing where the subject is now.
    /// </summary>
    public SightingEvent? ReceiveReport(string observer, string from, Account account, How how, double? moment = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(observer);
        ArgumentException.ThrowIfNullOrWhiteSpace(from);
        ArgumentNullException.ThrowIfNull(account);
        double at = moment ?? clock.Now;
        Learned? learned = knowledge.Hears(observer, from, account, how, at);
        if (learned is null) return null;
        SightingRecord record = ToRecord(observer, learned, at);
        SightingEvent ev = new(SightingEventKind.ReceivedReport, observer, account.Matter, at, Record: record);
        Emit(ev);
        return ev;
    }

    /// <summary>
    /// Inspects remaining traces in <paramref name="traces"/> within <paramref name="withinMetres"/> of
    /// <paramref name="observerSpot"/> at <paramref name="moment"/>. Each accepted trace is recorded in
    /// <see cref="Knowledge"/> with <see cref="How.Found"/>, preserving when (<see cref="Trace.At"/>) and which way
    /// (<see cref="Trace.Where"/>) the trace was left without revealing where the party is now.
    /// </summary>
    public IReadOnlyList<SightingEvent> CheckTraces(
        string observer,
        in Spot observerSpot,
        double withinMetres,
        Traces traces,
        double? moment = null,
        string? watchId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(observer);
        ArgumentNullException.ThrowIfNull(traces);
        if (!(withinMetres > 0) || double.IsInfinity(withinMetres))
            throw new ArgumentOutOfRangeException(nameof(withinMetres), $"WithinMetres must be positive and finite, not {withinMetres}.");

        double at = moment ?? clock.Now;
        traceBuffer.Clear();
        traces.Find(at, traceBuffer);
        if (traceBuffer.Count == 0) return [];

        List<SightingEvent> found = [];
        for (int i = 0; i < traceBuffer.Count; i++)
        {
            (Trace trace, float left) = traceBuffer[i];
            if (!string.Equals(trace.Where.Place, observerSpot.Place, StringComparison.Ordinal)) continue;
            if (Road.Flat(trace.Where.Feet, observerSpot.Feet) > withinMetres + SameEps) continue;
            Account? account = rules.OnTrace(observer, trace, left, at);
            if (account is null) continue;
            bool alreadyKnown = HasSameTrace(observer, account, at);
            Learned learned = knowledge.Learns(observer, account, How.Found, at);
            if (alreadyKnown) continue;
            SightingRecord record = ToRecord(observer, learned, at);
            SightingEvent ev = new(SightingEventKind.FoundTrace, observer, account.Matter, at, watchId, record);
            found.Add(ev);
            Emit(ev);
        }
        return found;
    }

    /// <summary>
    /// Reads what <paramref name="observer"/> currently goes by for <paramref name="matter"/> (and any older or weaker
    /// accounts they still remember) straight out of <see cref="Knowledge"/> — no second memory.
    /// </summary>
    public SightingSummary Best(string observer, string matter, double? at = null)
    {
        double now = at ?? clock.Now;
        Weighed weighed = knowledge.GoesBy(observer, matter, now);
        SightingRecord? goes = weighed.Goes is null ? null : ToRecord(observer, weighed.Goes, now);
        if (weighed.Others.Count == 0) return new(goes, []);
        SightingRecord[] others = new SightingRecord[weighed.Others.Count];
        for (int i = 0; i < others.Length; i++)
            others[i] = ToRecord(observer, weighed.Others[i], now);
        return new(goes, others);
    }

    /// <summary>Reads every non-faded sighting, track, or report known by <paramref name="observer"/> straight out of <see cref="Knowledge"/>.</summary>
    public IReadOnlyList<SightingRecord> KnownBy(string observer, double? at = null)
    {
        double now = at ?? clock.Now;
        IReadOnlyList<Learned> all = knowledge.Of(observer, now);
        if (all.Count == 0) return [];
        SightingRecord[] result = new SightingRecord[all.Count];
        for (int i = 0; i < all.Count; i++)
            result[i] = ToRecord(observer, all[i], now);
        return result;
    }

    /// <summary>Saves minimal watch state (everything known is saved in <see cref="Knowledge.Read"/>).</summary>
    public IReadOnlyList<SightingWatchState> Read()
    {
        List<SightingWatchState> saved = new(entries.Count + pendingStates.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            WatchEntry entry = entries[i];
            Aware? copy = entry.Aware?.Copy();
            if (copy is not null && !float.IsFinite(copy.Brought)) copy.Brought = 1e9f;
            saved.Add(new SightingWatchState(
                entry.Watch.Id,
                entry.InRange,
                entry.InSight,
                entry.LastCheckedAt,
                entry.PendingEntryAt,
                copy,
                entry.LiveHow,
                entry.LiveWhat,
                entry.EverSpotted,
                entry.LiveSure,
                entry.LiveWithin,
                entry.LiveGiveOrTake,
                entry.LiveHasSpot));
        }
        foreach (SightingWatchState pending in pendingStates.Values)
            saved.Add(pending);
        saved.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));
        return saved;
    }

    /// <summary>Restores minimal watch state without repeating samples or shifting anchored ticks. May be called before or after <see cref="Watch"/>.</summary>
    public void Restore(IEnumerable<SightingWatchState>? saved)
    {
        pendingStates.Clear();
        for (int i = 0; i < entries.Count; i++)
            ResetEntry(entries[i]);
        for (int i = 0; i < traceEntries.Count; i++)
        {
            traceEntries[i].PendingAt = null;
            traceEntries[i].PendingSpot = null;
        }
        if (saved is null) return;
        foreach (SightingWatchState state in saved)
        {
            if (state is null || string.IsNullOrWhiteSpace(state.Id))
                throw new ArgumentException("Saved SightingWatchState has an empty Id.", nameof(saved));
            if (byId.TryGetValue(state.Id, out WatchEntry? existing))
                ApplyState(existing, state);
            else
                pendingStates[state.Id] = state;
        }
    }

    /// <summary>Explains live sightings for the developer inspector without adding a second copy of knowledge.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        string name = of.Name(of.Who);
        for (int i = 0; i < entries.Count; i++)
        {
            WatchEntry entry = entries[i];
            if (!string.Equals(entry.Watch.ObserverHolder, name, StringComparison.Ordinal)) continue;
            if (entry.InSight) of.Add(About.Knows, $"in sight of {entry.Watch.Matter} (every {entry.Watch.CheckEvery:0.###} s)");
            else if (entry.Aware is { How: Awareness.Uneasy }) of.Add(About.Knows, $"uneasy about {entry.Watch.Matter}");
        }
    }

    private void Evaluate(WatchEntry entry, double moment)
    {
        entry.PendingEntryAt = null;
        entry.LastCheckedAt = moment;
        UpdateNextDue(entry);

        RoadMotion obsMotion = entry.Watch.Observer.Describe(moment);
        RoadMotion tgtMotion = entry.Watch.Target.Describe(moment);
        if (!obsMotion.IsPresent || !tgtMotion.IsPresent
            || !string.Equals(obsMotion.Place, tgtMotion.Place, StringComparison.Ordinal))
        {
            HandleBlocked(entry, moment);
            return;
        }

        Spot obsSpot = obsMotion.SpotAt(moment);
        Spot tgtSpot = tgtMotion.SpotAt(moment);
        SightingCheck check = rules.Check(entry.Watch, moment, obsSpot, tgtSpot);

        if (float.IsNaN(check.Brings) || check.Brings < 0)
            throw new InvalidOperationException($"SightingCheck.Brings for watch '{entry.Watch.Id}' must be non-negative, not {check.Brings}.");

        if (!(check.Brings > 0))
        {
            HandleBlocked(entry, moment);
            return;
        }

        if (check.How >= How.Read)
            throw new InvalidOperationException($"Direct sighting watch '{entry.Watch.Id}' must use a direct sense (< How.Read), not {check.How}.");

        Taking by = rules.By(entry.Watch);
        Aware? aware = entry.Aware;

        // If a previous awareness had faded across an out-of-range gap, settle the unseen gap with brings = 0 first.
        if (aware is not null && aware.Looked < moment && !entry.InSight && aware.Brought <= 0)
        {
            aware.Look(moment, 0, by);
            if (aware.Gone(by)) aware = entry.Aware = null;
        }

        if (aware is null)
        {
            if (check.Brings <= by.Fades) return;
            aware = entry.Aware = new Aware
            {
                Of = entry.Watch.Matter,
                Looked = moment,
                Enough = Noticing.Noticing.Enough(entry.Watch.ObserverHolder, entry.Watch.Matter, moment, by),
            };
        }

        Awareness wasAwareness = aware.How;
        bool wasInSight = entry.InSight;
        aware.Look(moment, check.Brings, by);
        if (!float.IsFinite(aware.Brought)) aware.Brought = 1e9f;
        if (check.ObservedAt is Spot seenSpot) aware.Where = seenSpot.Feet;

        bool nowInSight = aware.How == Awareness.Knows;
        string what = string.IsNullOrWhiteSpace(check.What) ? "spotted" : check.What;
        float within = MathF.Max(0, check.Within);
        double giveOrTake = Math.Max(0, check.GiveOrTake);
        bool hasSpot = check.ObservedAt is not null;

        if (nowInSight)
        {
            if (!wasInSight)
            {
                bool reacquired = entry.EverSpotted;
                Account account = MakeAccount(entry.Watch.Matter, what, check, moment);
                Learned learned = knowledge.Learns(entry.Watch.ObserverHolder, account, check.How, moment);
                aware.Number = learned.Account.Number;
                entry.InSight = true;
                entry.EverSpotted = true;
                SetLiveQuality(entry, check.How, what, check.Sure, within, giveOrTake, hasSpot);
                SightingRecord record = ToRecord(entry.Watch.ObserverHolder, learned, moment);
                Emit(new SightingEvent(SightingEventKind.Spotted, entry.Watch.ObserverHolder, entry.Watch.Matter, moment, entry.Watch.Id, record, check.Why, reacquired));
            }
            else if (!SameLiveQuality(entry, check.How, what, check.Sure, within, giveOrTake, hasSpot)
                || !knowledge.Keeps(entry.Watch.ObserverHolder, aware.Number, moment, check.ObservedAt))
            {
                Account account = MakeAccount(entry.Watch.Matter, what, check, moment);
                Learned learned = knowledge.Learns(entry.Watch.ObserverHolder, account, check.How, moment);
                aware.Number = learned.Account.Number;
                SetLiveQuality(entry, check.How, what, check.Sure, within, giveOrTake, hasSpot);
            }
            return;
        }

        if (wasInSight)
        {
            entry.InSight = false;
            ClearLiveQuality(entry);
            SightingRecord? frozen = FindRecord(entry.Watch.ObserverHolder, entry.Watch.Matter, aware.Number, moment);
            Emit(new SightingEvent(SightingEventKind.LostSight, entry.Watch.ObserverHolder, entry.Watch.Matter, moment, entry.Watch.Id, frozen));
            return;
        }

        if (wasAwareness == Awareness.Unaware && aware.How == Awareness.Uneasy)
            Emit(new SightingEvent(SightingEventKind.Uneasy, entry.Watch.ObserverHolder, entry.Watch.Matter, moment, entry.Watch.Id, Why: check.Why));
    }

    private void HandleBlocked(WatchEntry entry, double moment)
    {
        bool wasInSight = entry.InSight;
        long? frozenAccount = entry.Aware?.Number;
        entry.InSight = false;
        ClearLiveQuality(entry);

        if (entry.Aware is { } aware)
        {
            Taking by = rules.By(entry.Watch);
            aware.Look(moment, 0, by);
            if (aware.Gone(by)) entry.Aware = null;
        }

        if (wasInSight)
        {
            SightingRecord? frozen = frozenAccount is long num and > 0
                ? FindRecord(entry.Watch.ObserverHolder, entry.Watch.Matter, num, moment)
                : Best(entry.Watch.ObserverHolder, entry.Watch.Matter, moment).Goes;
            Emit(new SightingEvent(SightingEventKind.LostSight, entry.Watch.ObserverHolder, entry.Watch.Matter, moment, entry.Watch.Id, frozen));
        }
    }

    private void Emit(SightingEvent ev)
    {
        SightingReaction reaction = rules.React(ev);
        if (reaction.Kind == SightingActionKind.Note) return;
        string why = string.IsNullOrWhiteSpace(reaction.Why) ? ev.Why ?? DefaultWhy(ev) : reaction.Why;
        if (reaction.Kind == SightingActionKind.Interrupt)
        {
            if (!clock.Interrupt(ev.Observer, why)
                && travel is { IsActive: true } active
                && active.Phase is TravelPhase.Moving or TravelPhase.Waiting)
            {
                active.Halt(why);
            }
        }
        rules.Warned(ev, why);
    }

    private static string DefaultWhy(SightingEvent ev) => ev.Kind switch
    {
        SightingEventKind.Uneasy => "Something stirs ahead.",
        SightingEventKind.Spotted => $"Spotted {ev.Matter}.",
        SightingEventKind.LostSight => $"Lost sight of {ev.Matter}.",
        SightingEventKind.FoundTrace => $"Found tracks of {ev.Matter}.",
        SightingEventKind.ReceivedReport => $"Received a report about {ev.Matter}.",
        _ => ev.Matter,
    };

    private bool HasSameTrace(string observer, Account account, double at)
    {
        IReadOnlyList<Learned> all = knowledge.Of(observer, at);
        for (int i = 0; i < all.Count; i++)
        {
            Learned one = all[i];
            if (one.How == How.Found
                && string.Equals(one.Account.Matter, account.Matter, StringComparison.Ordinal)
                && string.Equals(one.Account.What, account.What, StringComparison.Ordinal)
                && Math.Abs(one.Account.At - account.At) <= SameEps
                && one.Account.Where == account.Where)
                return true;
        }
        return false;
    }

    private static Account MakeAccount(string matter, string what, in SightingCheck check, double moment) =>
        new(matter, what)
        {
            At = moment,
            GiveOrTake = Math.Max(0, check.GiveOrTake),
            Where = check.ObservedAt,
            Within = MathF.Max(0, check.Within),
            Sure = check.Sure,
        };

    private SightingRecord ToRecord(string observer, Learned learned, double now)
    {
        Account account = learned.Account;
        SightingKind kind = IsLiveAccount(observer, account.Matter, account.Number)
            ? SightingKind.Live
            : !learned.Own
                ? SightingKind.Report
                : learned.How == How.Found
                    ? SightingKind.Trail
                    : SightingKind.LastSeen;
        return new SightingRecord(
            observer,
            account.Matter,
            account.What,
            kind,
            account.At,
            learned.Since,
            learned.Fresh,
            learned.How,
            account.Began,
            learned.From,
            account.Sure,
            account.Where,
            account.Within,
            account.GiveOrTake,
            account.Number);
    }

    private bool IsLiveAccount(string observer, string matter, long accountNumber)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            WatchEntry entry = entries[i];
            if (entry.InSight
                && entry.Aware is { Number: long n } && n == accountNumber
                && string.Equals(entry.Watch.ObserverHolder, observer, StringComparison.Ordinal)
                && string.Equals(entry.Watch.Matter, matter, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private SightingRecord? FindRecord(string observer, string matter, long accountNumber, double now)
    {
        IReadOnlyList<Learned> all = knowledge.Of(observer, now);
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Account.Number == accountNumber)
                return ToRecord(observer, all[i], now);
        }
        return Best(observer, matter, now).Goes;
    }

    private void UpdateNextDue(WatchEntry entry)
    {
        if (!entry.InRange)
        {
            entry.NextDue = double.PositiveInfinity;
            return;
        }
        if (entry.PendingEntryAt is double pending)
        {
            entry.NextDue = pending;
            return;
        }
        double anchor = entry.LastCheckedAt ?? clock.Now;
        entry.NextDue = NextAnchoredTickAfter(anchor, entry.Watch.CheckEvery);
    }

    private static double NextAnchoredTickAfter(double after, double stride)
    {
        long index = (long)Math.Floor((after + SameEps) / stride) + 1;
        double tick = Math.Round(index * stride, RoadCourse.TimeDigits);
        if (tick <= after + SameEps)
            tick = Math.Round((index + 1) * stride, RoadCourse.TimeDigits);
        return tick;
    }

    private static Spot? SpotOf(RangeEvent ev, string subjectId) =>
        string.Equals(ev.First.Id, subjectId, StringComparison.Ordinal) ? ev.First.Spot
        : string.Equals(ev.Second.Id, subjectId, StringComparison.Ordinal) ? ev.Second.Spot
        : null;

    private static void SetLiveQuality(WatchEntry entry, How how, string what, Sure sure, float within, double giveOrTake, bool hasSpot)
    {
        entry.LiveHow = how;
        entry.LiveWhat = what;
        entry.LiveSure = sure;
        entry.LiveWithin = within;
        entry.LiveGiveOrTake = giveOrTake;
        entry.LiveHasSpot = hasSpot;
    }

    private static bool SameLiveQuality(WatchEntry entry, How how, string what, Sure sure, float within, double giveOrTake, bool hasSpot) =>
        entry.LiveHow == how
        && string.Equals(entry.LiveWhat, what, StringComparison.Ordinal)
        && entry.LiveSure == sure
        && entry.LiveWithin == within
        && entry.LiveGiveOrTake == giveOrTake
        && entry.LiveHasSpot == hasSpot;

    private static void ClearLiveQuality(WatchEntry entry)
    {
        entry.LiveHow = null;
        entry.LiveWhat = null;
        entry.LiveSure = null;
        entry.LiveWithin = 0;
        entry.LiveGiveOrTake = 0;
        entry.LiveHasSpot = false;
    }

    private void ResetEntry(WatchEntry entry)
    {
        entry.InRange = false;
        entry.InSight = false;
        entry.LastCheckedAt = null;
        entry.PendingEntryAt = null;
        entry.NextDue = double.PositiveInfinity;
        entry.Aware = null;
        ClearLiveQuality(entry);
        entry.EverSpotted = false;
    }

    private void ApplyState(WatchEntry entry, SightingWatchState state)
    {
        entry.InRange = state.InRange;
        entry.InSight = state.InRange && state.InSight;
        entry.LastCheckedAt = state.LastCheckedAt;
        entry.PendingEntryAt = state.InRange ? state.PendingEntryAt : null;
        entry.Aware = state.Aware?.Copy();
        if (entry.InSight)
        {
            entry.LiveHow = state.LiveHow;
            entry.LiveWhat = state.LiveWhat;
            entry.LiveSure = state.LiveSure;
            entry.LiveWithin = state.LiveWithin;
            entry.LiveGiveOrTake = state.LiveGiveOrTake;
            entry.LiveHasSpot = state.LiveHasSpot;
        }
        else ClearLiveQuality(entry);
        entry.EverSpotted = state.EverSpotted;
        UpdateNextDue(entry);
    }
}
