using System.Globalization;
using System.Numerics;
using Crossroads.Causeway;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Wagon;

/// <summary>Saved W4b road-sightings settings for the Crossroads wagon scene.</summary>
internal readonly record struct SightingSetup(
    bool Enabled = false,
    double CheckEvery = WagonSightings.DefaultCheckEvery,
    double Range = WagonSightings.DefaultRange,
    double ExitRange = WagonSightings.DefaultExitRange,
    bool WarnOnEvents = true,
    bool InterruptOnSpot = false);

/// <summary>Saved W4b knowledge, road traces, and sighting-watch state for <see cref="WagonGame"/>.</summary>
internal sealed record WagonSightingsSave
{
    public KnowledgeState? Knows { get; init; }
    public TracesState? Traces { get; init; }
    public IReadOnlyList<SightingWatchState>? Watches { get; init; }
    public bool BendTracked { get; init; }
    public bool ScoutReported { get; init; }
    public bool TracksWashedOut { get; init; }
}

/// <summary>
/// How Crossroads' wagon scene remembers sightings, tracks, and dated dispatches in <see cref="Knowledge"/>.
/// Moving parties widen uncertainty at their road speed once sight is lost; paper dispatches never fade on the post.
/// </summary>
internal sealed class WagonKnowingRules(double pace) : IKnowingRules
{
    private const double RememberFor = 2 * 3600;

    public double Lasts(string holder, Learned learned) =>
        string.Equals(holder, WagonSightings.Dispatch, StringComparison.Ordinal) ? double.PositiveInfinity : RememberFor * Math.Max(1, pace);

    public float Moves(Account account) =>
        string.Equals(account.Matter, WagonMap.Wagon, StringComparison.Ordinal) || string.Equals(account.Matter, "player", StringComparison.Ordinal)
            ? (float)(WagonGame.Speed / Math.Max(1e-6, pace))
            : 0f;

    public float Blurs(Account account) => 25f;

    public string Time(double at) => WagonSightings.ClockText(at);

    public string Say(Account account)
    {
        string way = account.Where is Spot where ? $" heading {WagonSightings.HeadingName(where.Yaw)}" : "";
        return account.What switch
        {
            WagonSightings.TracksWhat => $"{account.Matter} tracks{way}",
            WagonSightings.SpottedWhat => $"{account.Matter} spotted{way}",
            _ => $"{account.Matter}: {account.What}{way}",
        };
    }
}

/// <summary>
/// Crossroads W4b proof wiring on the bend and wagon road, built on <see cref="RoadRanges"/>, <see cref="RoadSightings"/>,
/// <see cref="Knowledge"/>, <see cref="Traces"/>, and the one <see cref="Clock"/>:
/// <list type="bullet">
/// <item>Uses a 10 s world-time anchored check interval (<see cref="DefaultCheckEvery"/>) inside the geometric sighting range.</item>
/// <item>Drops truthful wheel tracks at the 28 m bend (recording when and heading north, never live position).</item>
/// <item>Has a scout post a dated dispatch on the roadside post at 15 s (before the wagon turns north at 20 s).</item>
/// <item>Formats ordinary player output strictly from <see cref="Knowledge"/> / <see cref="RoadSightings"/> — never leaking hidden live positions.</item>
/// </list>
/// </summary>
internal sealed class WagonSightings : ISightingRules
{
    internal const string SightingRangeWatch = "wagon:sighting:range";
    internal const string PlayerSeesWagonWatch = "player->wagon";
    internal const string BendTrackRangeWatch = "wagon:bend-tracks:range";
    internal const string PlayerFindsBendTracksWatch = "player:bend-tracks";
    internal const string Dispatch = "dispatch";
    internal const string Scout = "scout";
    internal const string SpottedWhat = "spotted";
    internal const string TracksWhat = "tracks";

    /// <summary>World-clock check stride in Crossroads (10 s of world time: 14 m at wagon speed 1.4 m/s, 15 m at walking 1.5 m/s).</summary>
    internal const double DefaultCheckEvery = 10.0;
    internal const double DefaultRange = 30.0;
    internal const double DefaultExitRange = 32.0;

    /// <summary>Distance along the wagon road where the wagon turns north and leaves wheel tracks.</summary>
    internal const double BendTrackMetres = 28.0;

    /// <summary>Play-seconds moment when the scout truthfully observes the wagon on the eastbound leg before the bend.</summary>
    internal const double ScoutObservesPlaySeconds = 15.0;

    /// <summary>Spot at the bend facing north (Yaw = 0, -Z) where the wagon leaves wheel tracks.</summary>
    internal static readonly Spot BendTrackSpot = new(WagonMap.Place, new(28, -.15f, 0), 0);

    /// <summary>Short hedgerow inside the first bend hiding the northbound leg from the west road and dispatch post.</summary>
    internal static readonly Box BendHedge = Solid(new(14.5f, 0, -6.5f), new(24.5f, 2.4f, -5.5f), WagonMap.Hedge);

    /// <summary>Wooden roadside post beside the west leg holding the scout's dated dispatch at eye level.</summary>
    internal static readonly Box DispatchBox = Solid(new(12.85f, 0, -2.35f), new(13.15f, 1.9f, -2.05f), WagonMap.Timber);
    internal static readonly Box DispatchPaper = Solid(new(12.80f, 1.35f, -2.04f), new(13.20f, 1.75f, -1.99f), WagonMap.Cloth);

    /// <summary>Clear standing spot right in front of the roadside dispatch post.</summary>
    internal static readonly Vector3 DispatchNear = new(13f, 0, -1.35f);

    /// <summary>Two dark wheel ruts drawn along the bend road pointing north once tracks are left.</summary>
    internal static readonly Box[] BendTrackBoxes =
    [
        Solid(new(27.45f, 0.01f, -3.2f), new(27.68f, 0.04f, -0.4f), WagonMap.Timber),
        Solid(new(28.32f, 0.01f, -3.2f), new(28.55f, 0.04f, -0.4f), WagonMap.Timber),
    ];

    private static readonly Verb Reads = new("read", "Reads what is pinned to the post.");
    private const double TraceLife = 3600;
    private const float MinTraceFound = 0.15f;

    private readonly WagonGame game;
    private readonly List<SightingEvent> events = [];
    private readonly List<(SightingEvent Event, string Why)> warnings = [];
    private SightingSetup setup;
    private bool bendTracked;
    private bool scoutReported;
    private bool tracksWashedOut;

    internal WagonSightings(WagonGame game, SightingSetup setup, WagonSightingsSave? saved)
    {
        this.game = game;
        this.setup = setup;
        Knowledge = new Knowledge(new WagonKnowingRules(game.Pace));
        Traces = new Traces(TraceStrength);
        if (saved is not null)
        {
            bendTracked = saved.BendTracked;
            scoutReported = saved.ScoutReported;
            tracksWashedOut = saved.TracksWashedOut;
            if (saved.Knows is { } knows) Knowledge.Restore(knows);
            if (saved.Traces is { } traces) Traces.Restore(traces);
        }
    }

    internal Knowledge Knowledge { get; }
    internal Traces Traces { get; }
    internal RoadSightings Tracker { get; private set; } = null!;
    internal SightingSetup Setup => setup;
    internal IReadOnlyList<SightingEvent> Events => events;
    internal IReadOnlyList<(SightingEvent Event, string Why)> Warnings => warnings;
    internal bool TracksWashedOut
    {
        get => tracksWashedOut;
        set => tracksWashedOut = value;
    }

    /// <summary>Optional test override for <see cref="ISightingRules.Check"/> (for gap, glimpse, cover, stealth, and sound proofs).</summary>
    internal Func<SightingWatch, double, Spot, Spot, SightingCheck>? CheckOverride { get; set; }

    /// <summary>Optional test override for <see cref="ISightingRules.By"/> (for gradual <see cref="Taking"/> proofs).</summary>
    internal Func<SightingWatch, Taking>? TakingOverride { get; set; }

    /// <summary>Optional test override for <see cref="ISightingRules.React"/>.</summary>
    internal Func<SightingEvent, SightingReaction>? ReactOverride { get; set; }

    /// <summary>Maximum direct sight distance when using the default bend/barrier rule.</summary>
    internal float VisualRange { get; set; } = WagonGame.Sight;

    internal void Attach(RoadSightings tracker, WagonSightingsSave? saved)
    {
        Tracker = tracker;
        if (saved?.Watches is { } watches) tracker.Restore(watches);
        if (setup.Enabled) EnsureDefaultWatches();
    }

    /// <summary>Timed clock lines for leaving bend tracks and posting the scout's dated dispatch.</summary>
    internal IEnumerable<Timed> Lines =>
    [
        new Due("wagon bend tracks", NextBendTrackAt, DropBendTracks),
        new Due("scout dispatch", ScoutReportAt, PostScoutDispatch),
    ];

    internal void Configure(
        bool enabled = true,
        double? checkEvery = null,
        double? range = null,
        double? exitRange = null,
        bool? warnOnEvents = null,
        bool? interruptOnSpot = null)
    {
        double stride = checkEvery ?? setup.CheckEvery;
        double r = range ?? setup.Range;
        double exit = exitRange ?? Math.Max(r, setup.ExitRange);
        bool shapeChanged = Math.Abs(setup.CheckEvery - stride) > 1e-9
            || Math.Abs(setup.Range - r) > 1e-9
            || Math.Abs(setup.ExitRange - exit) > 1e-9;

        setup = new SightingSetup(
            enabled,
            stride,
            r,
            exit,
            warnOnEvents ?? setup.WarnOnEvents,
            interruptOnSpot ?? setup.InterruptOnSpot);

        if (!enabled)
        {
            Tracker.Unwatch(PlayerSeesWagonWatch);
            Tracker.UnwatchTraces(PlayerFindsBendTracksWatch);
            game.Ranges.Unwatch(SightingRangeWatch);
            game.Ranges.Unwatch(BendTrackRangeWatch);
            return;
        }

        if (shapeChanged)
        {
            Tracker.Unwatch(PlayerSeesWagonWatch);
            game.Ranges.Unwatch(SightingRangeWatch);
        }
        EnsureDefaultWatches();
    }

    internal void EnsureDefaultWatches()
    {
        RoadSubject player = RoadSubject.Of("player", game.Travel);
        RoadSubject movingWagon = RoadSubject.Of(WagonMap.Wagon, game.Journeys, WagonMap.Wagon);
        RoadSubject wagon = RoadSubject.From(WagonMap.Wagon, moment =>
            movingWagon.Describe(moment) is { IsPresent: true } onRoad ? onRoad
            : game.Things.WhereIs(WagonMap.Wagon) is Spot stood ? RoadMotion.Standing(stood)
            : RoadMotion.Absent);

        if (!HasRangeWatch(SightingRangeWatch))
            game.Ranges.Watch(new RangeWatch(SightingRangeWatch, player, wagon, setup.Range, kind: "sighting", exitRange: setup.ExitRange));
        if (!HasSightingWatch(PlayerSeesWagonWatch))
            Tracker.Watch(new SightingWatch(PlayerSeesWagonWatch, SightingRangeWatch, player, wagon, setup.CheckEvery, matter: WagonMap.Wagon, observerHolder: "player"));

        if (!HasRangeWatch(BendTrackRangeWatch))
            game.Ranges.Watch(new RangeWatch(BendTrackRangeWatch, player, RoadSubject.Standing("bend-tracks", BendTrackSpot), range: 6, kind: "trace", exitRange: 7));
        if (!HasTraceWatch(PlayerFindsBendTracksWatch))
            Tracker.WatchTraces(new TraceWatch(PlayerFindsBendTracksWatch, BendTrackRangeWatch, player, withinMetres: 6, observerHolder: "player"));
    }

    /// <summary>Adds the roadside dispatch post to plain wagon play.</summary>
    internal void FurnishDispatch()
    {
        game.Things.Add(Dispatch, new Spot(WagonMap.Place, DispatchBox.Centre), DispatchBox.Shape(), post =>
            post.Give(new OneUse(new(Reads, "Read the scout's dispatch"), _ => null)));
    }

    /// <summary>Called when the player reads the roadside dispatch post.</summary>
    internal string ReadDispatch(string reader = "player")
    {
        double now = game.Clock.Now;
        IReadOnlyList<Learned> posted = Knowledge.Of(Dispatch, now);
        if (posted.Count == 0) return "There is no dispatch on the post yet.";

        List<string> lines = [];
        foreach (Learned one in posted)
        {
            Tracker.ReceiveReport(reader, Dispatch, one.Account, How.Read, now);
            string heading = one.Account.Where is Spot where ? $" heading {HeadingName(where.Yaw)}" : "";
            lines.Add($"Scout report from {ClockText(one.Account.At)}: the {one.Account.Matter} was on the road{heading} (read at {ClockText(now)}).");
        }
        return string.Join(' ', lines);
    }

    /// <summary>
    /// Creates a truthful scout observation at <paramref name="observedAt"/> (or current clock time) and delivers it as a
    /// dated dispatch to <paramref name="recipient"/> at <paramref name="deliveredAt"/> (or current clock time).
    /// </summary>
    internal SightingEvent? DeliverDatedDispatch(
        string recipient,
        string matter,
        Spot observedSpot,
        double observedAt,
        double deliveredAt,
        string source = Scout,
        string via = Dispatch,
        How how = How.Read,
        Sure sourceSure = Sure.Certain)
    {
        Account scoutAccount = Knowledge.Learns(source, new Account(matter, SpottedWhat)
        {
            At = observedAt,
            Where = observedSpot,
            Within = 0,
            Sure = sourceSure,
        }, How.Saw, observedAt).Account;

        Account delivered = scoutAccount;
        if (!string.Equals(via, source, StringComparison.Ordinal)
            && Knowledge.Hears(via, source, scoutAccount, How.Told, observedAt) is Learned posted)
        {
            delivered = posted.Account;
        }

        return Tracker.ReceiveReport(recipient, via, delivered, how, deliveredAt);
    }

    /// <summary>Leaves a wagon wheel track directly in <see cref="Traces"/> (recording when and heading, never live position).</summary>
    internal Trace LeaveTrack(Spot where, double at, string matter = WagonMap.Wagon, string what = TracksWhat) =>
        Traces.Leaves(what, at, where, on: matter);

    /// <summary>Whether visible wheel tracks currently remain at the bend for drawing.</summary>
    internal bool HasVisibleBendTracks(double now)
    {
        List<(Trace Trace, float Left)> list = [];
        Traces.Find(now, list);
        foreach ((Trace trace, float left) in list)
            if (left >= MinTraceFound && FlatDistance(trace.Where.Feet, BendTrackSpot.Feet) < 2)
                return true;
        return false;
    }

    internal WagonSightingsSave? Save(double now)
    {
        KnowledgeState knows = Knowledge.Read(now);
        TracesState traces = Traces.Read();
        IReadOnlyList<SightingWatchState> watches = Tracker.Read();
        if (knows.Holders.Count == 0 && traces.Each.Count == 0 && watches.Count == 0 && !bendTracked && !scoutReported && !tracksWashedOut)
            return null;
        return new WagonSightingsSave
        {
            Knows = knows,
            Traces = traces,
            Watches = watches,
            BendTracked = bendTracked,
            ScoutReported = scoutReported,
            TracksWashedOut = tracksWashedOut,
        };
    }

    /// <summary>
    /// Ordinary player wording for the wagon strictly from what the player knows — NEVER leaks hidden live metres or
    /// positions after losing sight.
    /// </summary>
    internal string PlayerWagonLine(double now)
    {
        SightingSummary summary = Tracker.Best("player", WagonMap.Wagon, now);
        if (summary.Goes is not { } best)
            return "No word of the wagon.";

        string heading = best.Where is Spot where ? $" heading {HeadingName(where.Yaw)}" : "";
        string withinText = best.Within > 0.5f ? string.Create(CultureInfo.InvariantCulture, $"within {MathF.Round(best.Within):0} m") : "";
        string within = withinText.Length > 0 ? $" ({withinText})" : "";
        string trailWithin = withinText.Length > 0 ? $", {withinText}" : "";
        string sure = best.Sure switch { Sure.Certain => "certain", Sure.Fairly => "fairly sure", _ => "hardly sure" };

        string age = AgeText(now - best.EventAt);
        return best.Kind switch
        {
            SightingKind.Live => $"You see the wagon{heading}.",
            SightingKind.LastSeen => $"Last saw the wagon {age} ({ClockText(best.EventAt)}){heading}{within}.",
            SightingKind.Trail => $"Found wagon tracks from {age} ({ClockText(best.EventAt)}){heading} (found at {ClockText(best.LearnedAt)}{trailWithin}).",
            SightingKind.Report => $"Old report from {best.Began} ({age}, {ClockText(best.EventAt)}, {(best.How == How.Read ? "read" : "heard")} at {ClockText(best.LearnedAt)}): wagon{heading}, {sure}{within}.",
            _ => "No word of the wagon.",
        };
    }

    /// <summary>Detailed multi-line summary of everything the player knows about the wagon (best + older entries).</summary>
    internal string Status(double now)
    {
        SightingSummary summary = Tracker.Best("player", WagonMap.Wagon, now);
        if (summary.Goes is null) return "No word of the wagon.";
        List<string> lines = [PlayerWagonLine(now)];
        foreach (SightingRecord other in summary.Others)
        {
            string heading = other.Where is Spot where ? $" heading {HeadingName(where.Yaw)}" : "";
            string kind = other.Kind switch
            {
                SightingKind.Report => $"old report from {other.Began}",
                SightingKind.Trail => "tracks",
                _ => "earlier sighting",
            };
            lines.Add($"Also ({kind}, {ClockText(other.EventAt)}, learned {ClockText(other.LearnedAt)}): wagon{heading}.");
        }
        return string.Join(' ', lines);
    }

    /// <summary>Plain compass heading name from a <see cref="Spot.Yaw"/> (0 = north / -Z, +PI/2 = east / +X).</summary>
    internal static string HeadingName(float yaw)
    {
        Vector3 forward = Facing.Forward(yaw);
        return MathF.Abs(forward.X) >= MathF.Abs(forward.Z)
            ? (forward.X >= 0 ? "east" : "west")
            : (forward.Z <= 0 ? "north" : "south");
    }

    internal static string ClockText(double at)
    {
        TimeSpan span = TimeSpan.FromSeconds(Math.Max(0, Math.Round(at)));
        return span.TotalHours >= 1
            ? span.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
            : span.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
    }

    internal static string AgeText(double seconds)
    {
        long whole = (long)Math.Max(0, Math.Round(seconds));
        if (whole < 1) return "just now";
        if (whole < 60) return string.Create(CultureInfo.InvariantCulture, $"{whole} s ago");
        long mins = whole / 60, remS = whole % 60;
        if (mins < 60) return remS == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{mins} m ago")
            : string.Create(CultureInfo.InvariantCulture, $"{mins} m {remS} s ago");
        long hrs = mins / 60, remM = mins % 60;
        return remM == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hrs} h ago")
            : string.Create(CultureInfo.InvariantCulture, $"{hrs} h {remM} m ago");
    }

    /// <summary>Whether the player can currently see <paramref name="target"/> at <paramref name="moment"/>.</summary>
    internal bool CanPlayerSee(in Spot target, double moment)
    {
        if (!setup.Enabled) return true;
        Spot observer = game.Travel.IsActive && RoadSubject.Of("player", game.Travel).Describe(moment) is { IsPresent: true } onRoad
            ? onRoad.SpotAt(moment)
            : game.Roster.StandingOf(game.Player) is var stood
                ? new Spot(WagonMap.Place, stood.Feet, stood.Yaw)
                : default;
        if (FlatDistance(observer.Feet, target.Feet) > setup.Range) return false;
        SightingWatch? watch = null;
        foreach (SightingWatch w in Tracker.Watches)
            if (string.Equals(w.Id, PlayerSeesWagonWatch, StringComparison.Ordinal)) { watch = w; break; }
        if (watch is not null && CheckOverride is not null)
            return CheckOverride(watch, moment, observer, target).Brings > 0;
        Vector3 eyes = observer.Feet with { Y = MathF.Max(0, observer.Feet.Y) + 1.55f };
        Vector3 middle = target.Feet with { Y = MathF.Max(0, target.Feet.Y) + 0.9f };
        return !game.Walkable.Barriers.Stops(Reaching.Look, eyes, middle);
    }

    // ISightingRules

    public SightingCheck Check(SightingWatch watch, double moment, in Spot observer, in Spot target)
    {
        if (CheckOverride is not null) return CheckOverride(watch, moment, observer, target);

        double flat = FlatDistance(observer.Feet, target.Feet);
        if (flat > VisualRange) return SightingCheck.None;

        Vector3 eyes = observer.Feet with { Y = MathF.Max(0, observer.Feet.Y) + 1.55f };
        Vector3 middle = target.Feet with { Y = MathF.Max(0, target.Feet.Y) + 0.9f };
        if (game.Walkable.Barriers.Stops(Reaching.Look, eyes, middle))
            return SightingCheck.None;

        return SightingCheck.Clear(target, How.Saw, Sure.Certain, SpottedWhat);
    }

    public Taking By(SightingWatch watch) =>
        TakingOverride is not null ? TakingOverride(watch) : new Taking { Warns = 0, Follows = 0, Chance = 0 };

    public Account? OnTrace(string observer, Trace trace, float left, double moment)
    {
        if (left < MinTraceFound) return null;
        return new Account(trace.On ?? WagonMap.Wagon, TracksWhat)
        {
            At = trace.At,
            Where = trace.Where,
            Within = 2f,
            Sure = left >= 0.5f ? Sure.Fairly : Sure.Hardly,
        };
    }

    public SightingReaction React(SightingEvent happened)
    {
        events.Add(happened);
        if (ReactOverride is not null) return ReactOverride(happened);
        if (!setup.WarnOnEvents) return SightingReaction.Note;

        return happened.Kind switch
        {
            SightingEventKind.Spotted when setup.InterruptOnSpot =>
                SightingReaction.Interrupt($"You spot the {happened.Matter}."),
            SightingEventKind.Spotted =>
                SightingReaction.Warn(happened.Reacquired ? $"You spot the {happened.Matter} again." : $"You spot the {happened.Matter}."),
            SightingEventKind.LostSight =>
                SightingReaction.Warn($"You lose sight of the {happened.Matter}."),
            SightingEventKind.FoundTrace =>
                SightingReaction.Warn(TrackFoundWhy(happened)),
            SightingEventKind.ReceivedReport =>
                SightingReaction.Warn($"Old report received about the {happened.Matter}."),
            SightingEventKind.Uneasy =>
                SightingReaction.Warn("Something stirs ahead."),
            _ => SightingReaction.Note,
        };
    }

    public void Warned(SightingEvent happened, string why)
    {
        warnings.Add((happened, why));
        if (!string.Equals(happened.Observer, "player", StringComparison.Ordinal)) return;
        string kind = happened.Kind switch
        {
            SightingEventKind.Spotted => "sighting-spotted",
            SightingEventKind.LostSight => "sighting-lost",
            SightingEventKind.FoundTrace => "sighting-tracks",
            SightingEventKind.ReceivedReport => "sighting-report",
            SightingEventKind.Uneasy => "sighting-uneasy",
            _ => "sighting",
        };
        game.Tell(kind, happened.Matter, by: "player", why: why, at: happened.At);
    }

    private static string TrackFoundWhy(SightingEvent happened)
    {
        if (happened.Record is not { } rec) return $"You find tracks of the {happened.Matter}.";
        string heading = rec.Where is Spot where ? $" heading {HeadingName(where.Yaw)}" : "";
        return $"You find {happened.Matter} tracks from {ClockText(rec.EventAt)}{heading}.";
    }

    private float TraceStrength(Trace trace, double now)
    {
        if (tracksWashedOut) return 0f;
        double age = Math.Max(0, now - trace.At);
        return (float)Math.Max(0, 1 - age / (TraceLife * Math.Max(1, game.Pace)));
    }

    private double? NextBendTrackAt()
    {
        if (!setup.Enabled || bendTracked || game.Fight is not null || game.Note is not null || game.Rain is not null) return null;
        if (game.Way is not Journey way || !string.Equals(way.Road.Name, WagonMap.Road.Name, StringComparison.Ordinal)) return null;
        double now = game.Clock.Now;
        double along = way.At(now);
        if (along >= BendTrackMetres - 1e-6) return now;
        if (way.Held is not null || !(way.Speed > 0)) return null;
        double eta = Math.Round(now + (BendTrackMetres - along) / way.Speed, RoadCourse.TimeDigits);
        return Math.Max(now, eta);
    }

    private void DropBendTracks(double at)
    {
        if (bendTracked) return;
        bendTracked = true;
        Traces.Leaves(TracksWhat, at, BendTrackSpot, on: WagonMap.Wagon);
    }

    private double? ScoutReportAt()
    {
        if (!setup.Enabled || scoutReported || game.Fight is not null || game.Note is not null || game.Rain is not null) return null;
        return Math.Round(ScoutObservesPlaySeconds * game.Pace, RoadCourse.TimeDigits);
    }

    private void PostScoutDispatch(double at)
    {
        if (scoutReported) return;
        scoutReported = true;
        if (game.Way is not Journey way) return;
        double along = way.At(at);
        Spot realSpot = way.SpotAt(along);
        Account scoutSaw = Knowledge.Learns(Scout, new Account(WagonMap.Wagon, SpottedWhat)
        {
            At = at,
            Where = realSpot,
            Within = 0,
            Sure = Sure.Certain,
        }, How.Saw, at).Account;
        Knowledge.Hears(Dispatch, Scout, scoutSaw, How.Told, at);
    }

    private bool HasRangeWatch(string id)
    {
        foreach (RangeWatch w in game.Ranges.Watches) if (w.Id == id) return true;
        return false;
    }

    private bool HasSightingWatch(string id)
    {
        foreach (SightingWatch w in Tracker.Watches) if (w.Id == id) return true;
        return false;
    }

    private bool HasTraceWatch(string id)
    {
        foreach (TraceWatch w in Tracker.TraceWatches) if (w.Id == id) return true;
        return false;
    }

    private static double FlatDistance(Vector3 a, Vector3 b) => double.Hypot(a.X - b.X, a.Z - b.Z);

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}

internal static class WagonSightingsStringExtensions
{
    internal static string PrependIfNonEmpty(this string text, string prefix) =>
        string.IsNullOrEmpty(text) ? "" : $"{prefix}{text}";
}
