using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Roads;

/// <summary>
/// Unit tests for W4b (#13149) <see cref="RoadSightings"/>: explicit world-clock sampling bound, two bounds kept apart
/// (look bound vs gradual <see cref="Taking"/> noticing bound), strict loss-of-sight cutoff, dated dispatches, empty-road
/// tracks, asymmetric sensing before contact, hidden-party indistinguishability, save/restore, no second memory, and a
/// 24-hour 10-pair cost benchmark.
/// </summary>
public sealed class RoadSightingsTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const string Place = "road";

    private static double FlatDistance(Vector3 a, Vector3 b) => double.Hypot(a.X - b.X, a.Z - b.Z);

    private static Road StraightRoad(string name = "main", float length = 100f, float z = 0f) =>
        new(name, Place, [new(0, 0, z), new(length, 0, z)]);

    private static Road BentRoad(string name = "bent") =>
        new(name, Place, [new(0, 0, 0), new(28, 0, 0), new(28, 0, -28), new(56, 0, -28)]);

    private sealed class TestKnowingRules(float moveSpeed = 1.4f) : IKnowingRules
    {
        public double Lasts(string holder, Learned learned) =>
            holder == "dispatch" ? double.PositiveInfinity : 3600;
        public float Moves(Account account) => moveSpeed;
        public float Blurs(Account account) => 20f;
    }

    private sealed class TestRangeRules(RoadSightings? sightings = null) : IRangeRules
    {
        public RoadSightings? Sightings { get; set; } = sightings;
        public List<RangeEvent> Events { get; } = [];
        public void Entered(RangeEvent entered)
        {
            Events.Add(entered);
            Sightings?.RangeEntered(entered);
        }
        public void Exited(RangeEvent exited)
        {
            Events.Add(exited);
            Sightings?.RangeExited(exited);
        }
    }

    private sealed class TestSightingRules : ISightingRules
    {
        public Func<SightingWatch, double, Spot, Spot, SightingCheck> OnCheck { get; set; } =
            (_, _, _, target) => SightingCheck.Clear(target);
        public Func<SightingWatch, Taking> OnBy { get; set; } =
            _ => new Taking { Warns = 0, Follows = 0, Chance = 0 };
        public Func<string, Trace, float, double, Account?> OnTraceRule { get; set; } =
            (_, trace, left, _) => left < 0.15f ? null : new Account(trace.On ?? "wagon", "tracks")
            {
                At = trace.At,
                Where = trace.Where,
                Within = 2f,
                Sure = left >= 0.5f ? Sure.Fairly : Sure.Hardly,
            };
        public Func<SightingEvent, SightingReaction> OnReact { get; set; } = _ => SightingReaction.Note;

        public int CheckCalls { get; private set; }
        public List<SightingEvent> Events { get; } = [];
        public List<(SightingEvent Event, string Why)> Warnings { get; } = [];

        public SightingCheck Check(SightingWatch watch, double moment, in Spot observer, in Spot target)
        {
            CheckCalls++;
            return OnCheck(watch, moment, observer, target);
        }

        public Taking By(SightingWatch watch) => OnBy(watch);
        public Account? OnTrace(string observer, Trace trace, float left, double moment) => OnTraceRule(observer, trace, left, moment);

        public SightingReaction React(SightingEvent happened)
        {
            Events.Add(happened);
            return OnReact(happened);
        }

        public void Warned(SightingEvent happened, string why) => Warnings.Add((happened, why));
    }

    private sealed class NoOpTimeRules : ITimeRules;

    [Fact]
    public void Watch_requires_explicit_positive_finite_checkEvery()
    {
        RoadSubject a = RoadSubject.Standing("a", new Spot(Place, Vector3.Zero));
        RoadSubject b = RoadSubject.Standing("b", new Spot(Place, new(5, 0, 0)));

        Assert.Throws<ArgumentOutOfRangeException>(() => new SightingWatch("w", "r", a, b, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SightingWatch("w", "r", a, b, -5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SightingWatch("w", "r", a, b, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SightingWatch("w", "r", a, b, double.NaN));

        SightingWatch valid = new("w", "r", a, b, checkEvery: 10);
        Assert.Equal(10, valid.CheckEvery);
        Assert.Equal("a", valid.ObserverHolder);
        Assert.Equal("b", valid.Matter);
    }

    [Fact]
    public void Gap_longer_than_checkEvery_guarantees_look_and_spot_while_shorter_glimpse_between_ticks_misses_across_cuts()
    {
        const double checkEvery = 10.0;

        // Continuous visible window [12, 23] (11 s > 10 s): guaranteed to hit anchored tick t = 20 across every cut mode.
        string longGap = RunWindow(12, 23, "long");
        Assert.Equal(longGap, RunWindow(12, 23, "short"));
        Assert.Equal(longGap, RunWindow(12, 23, "save-before"));
        Assert.Contains("Spotted|player|wagon|20|20|", longGap);
        Assert.Contains("LostSight|player|wagon|30|20|", longGap);

        // Briefer glimpse [12, 18] (6 s < 10 s) strictly between anchored ticks 10 and 20: missed identically across cuts.
        string briefLong = RunWindow(12, 18, "long");
        string briefShort = RunWindow(12, 18, "short");
        Assert.Equal("", briefLong);
        Assert.Equal(briefLong, briefShort);

        static string RunWindow(double openAt, double closeAt, string mode)
        {
            Road road = StraightRoad(length: 100);
            RoadSubject observer = RoadSubject.Standing("player", new Spot(Place, new(30, 0, 5)));
            RoadSubject target = RoadSubject.From("wagon", _ => RoadMotion.Moving(new RoadCourse(road, 0, 0, 1.0, 0, RoadDirection.Forward)));

            TestRangeRules rangeRules = new();
            TestSightingRules sightRules = new()
            {
                OnCheck = (_, at, _, tgt) => at >= openAt && at <= closeAt ? SightingCheck.Clear(tgt) : SightingCheck.None,
                OnReact = ev => SightingReaction.Warn($"ev:{ev.Kind}"),
            };

            Clock clock = null!;
            Knowledge knowledge = new(new TestKnowingRules(1.0f));
            RoadRanges ranges = null!;
            RoadSightings sightings = null!;
            clock = new Clock(new NoOpTimeRules(),
            [
                new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
                new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
            ], 0);
            ranges = new RoadRanges(clock, rangeRules);
            sightings = new RoadSightings(clock, knowledge, sightRules);
            rangeRules.Sightings = sightings;

            // Range 40 m around x = 30 covers x = 0..69 (t = 0..69), well outside [openAt, closeAt].
            ranges.Watch(new RangeWatch("r", observer, target, range: 40, kind: "sighting"));
            sightings.Watch(new SightingWatch("s", "r", observer, target, checkEvery: checkEvery));

            List<SightingEvent> collected = [];
            if (mode == "long")
            {
                clock.Begin("pass", 50);
                clock.Pass();
            }
            else if (mode == "short")
            {
                for (int i = 0; i < 100; i++)
                {
                    clock.Begin("slice", 0.5);
                    clock.Pass();
                }
            }
            else // save-before at t = 15 (mid-window before tick 20)
            {
                clock.Begin("first", 15);
                clock.Pass();
                collected.AddRange(sightRules.Events);

                string savedClock = JsonSerializer.Serialize(clock.Read());
                string savedKnowledge = JsonSerializer.Serialize(knowledge.Read(clock.Now));
                string savedRanges = JsonSerializer.Serialize(ranges.Read());
                string savedSightings = JsonSerializer.Serialize(sightings.Read());

                rangeRules = new TestRangeRules();
                sightRules = new TestSightingRules
                {
                    OnCheck = (_, at, _, tgt) => at >= openAt && at <= closeAt ? SightingCheck.Clear(tgt) : SightingCheck.None,
                    OnReact = ev => SightingReaction.Warn($"ev:{ev.Kind}"),
                };
                knowledge = new Knowledge(new TestKnowingRules(1.0f));
                knowledge.Restore(JsonSerializer.Deserialize<KnowledgeState>(savedKnowledge)!);
                clock = new Clock(new NoOpTimeRules(),
                [
                    new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
                    new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
                ], JsonSerializer.Deserialize<ClockState>(savedClock)!);
                ranges = new RoadRanges(clock, rangeRules);
                sightings = new RoadSightings(clock, knowledge, sightRules);
                rangeRules.Sightings = sightings;

                ranges.Restore(JsonSerializer.Deserialize<List<RangePairState>>(savedRanges));
                sightings.Restore(JsonSerializer.Deserialize<List<SightingWatchState>>(savedSightings));
                ranges.Watch(new RangeWatch("r", observer, target, range: 40, kind: "sighting"));
                sightings.Watch(new SightingWatch("s", "r", observer, target, checkEvery: checkEvery));

                clock.Begin("rest", 35);
                clock.Pass();
            }

            collected.AddRange(sightRules.Events);
            return string.Join('\n', collected.Select(e => $"{e.Kind}|{e.Observer}|{e.Matter}|{e.At:0.###}|{e.Record?.EventAt:0.###}|{e.Record?.LearnedAt:0.###}"));
        }
    }

    [Fact]
    public void Two_bounds_kept_apart_gradual_taking_separates_look_bound_from_noticing_bound()
    {
        const double checkEvery = 10.0;
        Taking gradual = new() { Fades = 0.05f, Warns = 0.5f, Follows = 0f, Chance = 0f };
        const float brings = 0.10f; // net 0.05/s -> +0.50 per 10 s interval; needs 3 ticks (first look, uneasy, knows)

        double lookBound = checkEvery;
        double noticeBound = RoadSightings.GuaranteedNoticeWindow(checkEvery, brings, enough: 1.0, gradual);
        Assert.Equal(10.0, lookBound);
        Assert.Equal(30.0, noticeBound);

        // Window of 22 s (> 10 s look bound, < 30 s noticing bound): gets two looks (t=10, t=20), reaches Uneasy, NOT Knows!
        (List<SightingEvent> partialEvents, SightingSummary partialSummary) = RunGradual(openAt: 1, closeAt: 23, gradual, brings, checkEvery);
        Assert.Contains(partialEvents, e => e.Kind == SightingEventKind.Uneasy && e.At == 20);
        Assert.DoesNotContain(partialEvents, e => e.Kind == SightingEventKind.Spotted);
        Assert.Null(partialSummary.Goes);

        // Window of 31 s (> 30 s noticing bound): gets three looks (t=10, t=20, t=30), reaches Uneasy at 20 and Knows at 30!
        (List<SightingEvent> fullEvents, SightingSummary fullSummary) = RunGradual(openAt: 1, closeAt: 32, gradual, brings, checkEvery);
        Assert.Contains(fullEvents, e => e.Kind == SightingEventKind.Uneasy && e.At == 20);
        Assert.Contains(fullEvents, e => e.Kind == SightingEventKind.Spotted && e.At == 30);
        Assert.NotNull(fullSummary.Goes);
        Assert.Equal(30, fullSummary.Goes!.EventAt);
        Assert.Equal(30, fullSummary.Goes.LearnedAt);

        static (List<SightingEvent>, SightingSummary) RunGradual(double openAt, double closeAt, Taking taking, float rate, double stride)
        {
            RoadSubject observer = RoadSubject.Standing("scout", new Spot(Place, Vector3.Zero));
            RoadSubject target = RoadSubject.Standing("wagon", new Spot(Place, new(10, 0, 0)));
            TestRangeRules rangeRules = new();
            TestSightingRules sightRules = new()
            {
                OnBy = _ => taking,
                OnCheck = (_, at, _, tgt) => at >= openAt && at <= closeAt ? SightingCheck.AtRate(rate, tgt) : SightingCheck.None,
            };
            Knowledge knowledge = new(new TestKnowingRules(0f));
            Clock clock = null!;
            RoadRanges ranges = null!;
            RoadSightings sightings = null!;
            clock = new Clock(new NoOpTimeRules(),
            [
                new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
                new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
            ], 0);
            ranges = new RoadRanges(clock, rangeRules);
            sightings = new RoadSightings(clock, knowledge, sightRules);
            rangeRules.Sightings = sightings;

            ranges.Watch(new RangeWatch("r", observer, target, range: 30, kind: "sighting"));
            sightings.Watch(new SightingWatch("s", "r", observer, target, checkEvery: stride));

            clock.Begin("watch", 35);
            clock.Pass();
            return (sightRules.Events, sightings.Best("scout", "wagon", 35));
        }
    }

    [Fact]
    public void Loss_of_sight_stops_fresh_updates_immediately_both_behind_cover_and_on_range_exit_and_has_no_second_memory()
    {
        Road road = StraightRoad(length: 100);
        RoadSubject observer = RoadSubject.Standing("player", new Spot(Place, new(20, 0, 5)));
        RoadSubject wagon = RoadSubject.From("wagon", _ => RoadMotion.Moving(new RoadCourse(road, 0, 0, 1.0, 0, RoadDirection.Forward)));

        bool behindCover = false;
        TestRangeRules rangeRules = new();
        TestSightingRules sightRules = new()
        {
            OnCheck = (_, _, _, tgt) => behindCover ? SightingCheck.None : SightingCheck.Clear(tgt),
        };
        Knowledge knowledge = new(new TestKnowingRules(1.0f));
        Clock clock = null!;
        RoadRanges ranges = null!;
        RoadSightings sightings = null!;
        clock = new Clock(new NoOpTimeRules(),
        [
            new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
            new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
        ], 0);
        ranges = new RoadRanges(clock, rangeRules);
        sightings = new RoadSightings(clock, knowledge, sightRules);
        rangeRules.Sightings = sightings;

        // Range 25 m around x=20: enters at t=0 (dist ~20.6 m), exits past x=44.5 at t~44.5.
        ranges.Watch(new RangeWatch("r", observer, wagon, range: 25, kind: "sighting"));
        sightings.Watch(new SightingWatch("s", "r", observer, wagon, checkEvery: 10));

        // 1. Live sight at t=0 and t=10 (wagon at x=10).
        clock.Begin("open", 10);
        clock.Pass();
        Assert.True(sightings.IsInSight("s"));
        SightingRecord live = sightings.Best("player", "wagon").Goes!;
        Assert.Equal(SightingKind.Live, live.Kind);
        Assert.True(live.IsLive);
        Assert.Equal(10, live.EventAt);
        Assert.Equal(0, live.LearnedAt);
        Assert.Equal(10f, live.Where!.Value.Feet.X, 3);
        Assert.Equal(0f, live.Within, 3);

        // 2. Behind cover before t=20 tick: fresh updates MUST STOP at t=10!
        behindCover = true;
        clock.Begin("cover", 15); // now = 25
        clock.Pass();
        Assert.False(sightings.IsInSight("s"));
        Assert.Contains(sightRules.Events, e => e.Kind == SightingEventKind.LostSight && e.At == 20);

        SightingRecord stale = sightings.Best("player", "wagon").Goes!;
        Assert.Equal(SightingKind.LastSeen, stale.Kind);
        Assert.True(stale.IsStale);
        Assert.Equal(10, stale.EventAt);        // frozen at t=10, NOT 20 or 25!
        Assert.Equal(10f, stale.Where!.Value.Feet.X, 3); // frozen at x=10, even though wagon is at x=25!
        Assert.True(stale.Within >= 15f);       // uncertainty grew by Moves * (25 - 10)

        // 3. Re-emerge at t=30 -> Reacquired = true, live updates resume at x=30.
        behindCover = false;
        clock.Begin("reappear", 5); // now = 30
        clock.Pass();
        Assert.True(sightings.IsInSight("s"));
        Assert.Contains(sightRules.Events, e => e.Kind == SightingEventKind.Spotted && e.At == 30 && e.Reacquired);
        Assert.Equal(30f, sightings.Best("player", "wagon").Goes!.Where!.Value.Feet.X, 3);

        // 4. Wagon exits geometric range around t=44.5 -> immediately stops live updates, frozen at last check t=40 (x=40)!
        clock.Begin("exit", 30); // now = 60
        clock.Pass();
        Assert.False(sightings.IsInSight("s"));
        SightingRecord afterExit = sightings.Best("player", "wagon").Goes!;
        Assert.Equal(SightingKind.LastSeen, afterExit.Kind);
        Assert.Equal(40, afterExit.EventAt);
        Assert.Equal(40f, afterExit.Where!.Value.Feet.X, 3); // frozen at x=40, NOT x=44.5 or x=60!

        // 5. No second memory: forgetting in Knowledge clears RoadSightings.Best immediately.
        knowledge.Forget("player");
        Assert.Null(sightings.Best("player", "wagon").Goes);
    }

    [Fact]
    public void Dated_dispatch_keeps_event_time_separate_from_learning_time_and_does_not_overwrite_newer_direct_sighting()
    {
        Knowledge knowledge = new(new TestKnowingRules(1.4f));
        Clock clock = new(new NoOpTimeRules(), [], 0);
        TestSightingRules sightRules = new() { OnReact = ev => SightingReaction.Warn($"report:{ev.Matter}") };
        RoadSightings sightings = new(clock, knowledge, sightRules);

        // Scout observes wagon at t=10 at (14, 0) heading east.
        Spot eastSpot = new(Place, new(14, 0, 0), MathF.PI / 2);
        Account scoutSaw = knowledge.Learns("scout", new Account("wagon", "spotted")
        {
            At = 10,
            Where = eastSpot,
            Sure = Sure.Certain,
        }, How.Saw, at: 10).Account;
        Account posted = knowledge.Hears("dispatch", "scout", scoutSaw, How.Told, at: 10)!.Account;

        // At t=35 (after the wagon has rounded the bend and turned north!), player reads the dated dispatch.
        clock.Begin("later", 35);
        clock.Pass();
        SightingEvent? delivered = sightings.ReceiveReport("player", "dispatch", posted, How.Read);
        Assert.NotNull(delivered);
        Assert.Equal(SightingEventKind.ReceivedReport, delivered!.Kind);
        Assert.Single(sightRules.Warnings);

        SightingRecord report = sightings.Best("player", "wagon").Goes!;
        Assert.Equal(SightingKind.Report, report.Kind);
        Assert.True(report.IsStale);
        Assert.Equal(10, report.EventAt);        // event time = 10
        Assert.Equal(35, report.LearnedAt);      // learning time = 35
        Assert.Equal(How.Read, report.How);
        Assert.Equal("scout", report.Began);
        Assert.Equal("dispatch", report.From);
        Assert.Equal(Sure.Fairly, report.Sure);  // capped by Trusts (Read keeps Fairly from Told on dispatch)
        Assert.Equal(eastSpot, report.Where);    // past spot, never live northbound position
        Assert.True(report.Within >= 1.4f * 25f - 0.1f);

        // Another observer who ALREADY saw the wagon directly at t=30 at (28, -14) heading north:
        Spot northSpot = new(Place, new(28, 0, -14), 0);
        knowledge.Learns("ranger", new Account("wagon", "spotted") { At = 30, Where = northSpot, Sure = Sure.Certain }, How.Saw, at: 30);
        sightings.ReceiveReport("ranger", "dispatch", posted, How.Read, moment: 35);

        SightingSummary rangerSummary = sightings.Best("ranger", "wagon", 35);
        Assert.Equal(SightingKind.LastSeen, rangerSummary.Goes!.Kind);
        Assert.Equal(30, rangerSummary.Goes.EventAt);
        Assert.Equal(northSpot, rangerSummary.Goes.Where);
        Assert.Single(rangerSummary.Others);
        Assert.Equal(SightingKind.Report, rangerSummary.Others[0].Kind);
        Assert.Equal(10, rangerSummary.Others[0].EventAt);
        Assert.Equal(35, rangerSummary.Others[0].LearnedAt);
    }

    [Fact]
    public void Asymmetric_sensing_discovers_before_contact_with_one_party_seeing_the_other_first()
    {
        Road road = StraightRoad(length: 80);
        RoadSubject player = RoadSubject.From("player", _ => RoadMotion.Moving(new RoadCourse(road, 80, 0, 1.0, 0, RoadDirection.Backward)));
        RoadSubject wagon = RoadSubject.From("wagon", _ => RoadMotion.Moving(new RoadCourse(road, 0, 0, 1.0, 0, RoadDirection.Forward)));

        TestRangeRules rangeRules = new();
        TestSightingRules sightRules = new()
        {
            OnCheck = (watch, _, obs, tgt) =>
            {
                double dist = FlatDistance(obs.Feet, tgt.Feet);
                if (watch.Id == "player->wagon" && dist <= 26)
                    return SightingCheck.Clear(tgt, dist <= 16 ? How.Saw : How.Heard, dist <= 16 ? Sure.Certain : Sure.Fairly, dist <= 16 ? "spotted" : "heard", within: dist <= 16 ? 0f : 6f);
                // Player is crouched/stealthed: driver only notices at <= 8 m.
                if (watch.Id == "driver->player" && dist <= 8)
                    return SightingCheck.Clear(tgt, How.Saw, Sure.Certain, "spotted");
                return SightingCheck.None;
            },
            OnReact = ev => ev.Kind == SightingEventKind.Spotted ? SightingReaction.Warn($"{ev.Observer} noticed {ev.Matter}") : SightingReaction.Note,
        };

        Knowledge knowledge = new(new TestKnowingRules(1.0f));
        Clock clock = null!;
        RoadRanges ranges = null!;
        RoadSightings sightings = null!;
        clock = new Clock(new NoOpTimeRules(),
        [
            new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
            new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
        ], 0);
        ranges = new RoadRanges(clock, rangeRules);
        sightings = new RoadSightings(clock, knowledge, sightRules);
        rangeRules.Sightings = sightings;

        ranges.Watch(new RangeWatch("sight", player, wagon, range: 26, kind: "sighting", exitRange: 28));
        ranges.Watch(new RangeWatch("contact", player, wagon, range: 4, kind: "contact"));
        sightings.Watch(new SightingWatch("player->wagon", "sight", player, wagon, checkEvery: 2, matter: "wagon", observerHolder: "player"));
        sightings.Watch(new SightingWatch("driver->player", "sight", wagon, player, checkEvery: 2, matter: "player", observerHolder: "driver"));

        // Meet at x=40 (t=40). Sighting enters at dist=26 (t=27); contact enters at dist=4 (t=38).
        clock.Begin("approach", 40);
        clock.Pass();

        double contactAt = rangeRules.Events.Single(e => e.WatchId == "contact" && e.Event == RangeEventKind.Enter).At;
        double playerSpottedAt = sightRules.Events.First(e => e.Observer == "player" && e.Kind == SightingEventKind.Spotted).At;
        double driverSpottedAt = sightRules.Events.First(e => e.Observer == "driver" && e.Kind == SightingEventKind.Spotted).At;

        Assert.Equal(27, playerSpottedAt);
        Assert.Equal(36, driverSpottedAt);
        Assert.Equal(38, contactAt);
        Assert.True(playerSpottedAt < driverSpottedAt);
        Assert.True(driverSpottedAt < contactAt);

        // Player upgraded seamlessly from Heard (at 27 s) to Saw (at 32 s, dist = 16 m)!
        SightingRecord playerKnows = sightings.Best("player", "wagon", 40).Goes!;
        Assert.Equal(How.Saw, playerKnows.How);
        Assert.Equal(Sure.Certain, playerKnows.Sure);
    }

    [Fact]
    public void Empty_road_tracks_report_when_and_which_way_never_live_position_and_washed_tracks_lose_trail()
    {
        Road bend = BentRoad();
        Spot bendSpot = new(Place, new(28, 0, 0), 0); // heading north (Yaw = 0)

        (List<SightingEvent> found, SightingSummary summary) = RunTrail(washedOut: false);
        Assert.Single(found);
        Assert.Equal(SightingEventKind.FoundTrace, found[0].Kind);
        Assert.NotNull(summary.Goes);
        Assert.Equal(SightingKind.Trail, summary.Goes!.Kind);
        Assert.Equal(How.Found, summary.Goes.How);
        Assert.Equal(20, summary.Goes.EventAt);        // when wagon passed bend
        Assert.Equal(44, summary.Goes.LearnedAt);      // when player reached 6 m of bend (22 m / 1 m/s from t=22 -> t=44)
        Assert.Equal(bendSpot.Feet, summary.Goes.Where!.Value.Feet);
        Assert.Equal(0f, summary.Goes.Where.Value.Yaw, 3); // heading north
        Assert.True(summary.Goes.IsStale);

        // Washed-out trail: nothing found, lost trail!
        (List<SightingEvent> washedEvents, SightingSummary washedSummary) = RunTrail(washedOut: true);
        Assert.Empty(washedEvents);
        Assert.Null(washedSummary.Goes);

        (List<SightingEvent>, SightingSummary) RunTrail(bool washedOut)
        {
            Traces traces = new((_, _) => washedOut ? 0f : 0.8f);
            // Wagon passed the bend at t=20 heading north and is already gone at t=22.
            traces.Leaves("tracks", at: 20, where: bendSpot, on: "wagon");

            // Player sets out at t=22 along the empty road from 0 m at 1 m/s.
            RoadSubject player = RoadSubject.From("player", _ => RoadMotion.Moving(new RoadCourse(bend, 0, 22, 1.0, 0, RoadDirection.Forward)));
            RoadSubject trackSpot = RoadSubject.Standing("bend-tracks", bendSpot);

            TestRangeRules rangeRules = new();
            TestSightingRules sightRules = new();
            Knowledge knowledge = new(new TestKnowingRules(1.4f));
            Clock clock = null!;
            RoadRanges ranges = null!;
            RoadSightings sightings = null!;
            clock = new Clock(new NoOpTimeRules(),
            [
                new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
                new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
            ], 22);
            ranges = new RoadRanges(clock, rangeRules);
            sightings = new RoadSightings(clock, knowledge, sightRules, traces: traces);
            rangeRules.Sightings = sightings;

            ranges.Watch(new RangeWatch("track-range", player, trackSpot, range: 6, kind: "trace"));
            sightings.WatchTraces(new TraceWatch("player:tracks", "track-range", player, withinMetres: 6));

            clock.Begin("walk", 40); // t = 22 -> 62 (passes bend at t=50, enters 6 m at t=44)
            clock.Pass();

            // Checking traces a second time at the exact same spot does not emit a duplicate FoundTrace warning.
            IReadOnlyList<SightingEvent> repeat = sightings.CheckTraces("player", bendSpot, 6, traces);
            Assert.Empty(repeat);

            return (sightRules.Events, sightings.Best("player", "wagon", clock.Now));
        }
    }

    [Fact]
    public void Hidden_party_in_sighting_range_gives_nothing_away_and_uneasy_warning_names_nothing_unknown()
    {
        (double arrivalAlone, List<string> logAlone) = RunHidden(withHiddenParty: false);
        (double arrivalHidden, List<string> logHidden) = RunHidden(withHiddenParty: true);

        Assert.Equal(arrivalAlone, arrivalHidden);
        Assert.Equal(logAlone, logHidden);

        // Also confirm default Uneasy interrupt/warning never leaks the hidden Matter name!
        RoadSubject observer = RoadSubject.Standing("player", new Spot(Place, Vector3.Zero));
        RoadSubject ambush = RoadSubject.Standing("bandit-ambush", new Spot(Place, new(8, 0, 0)));
        TestRangeRules rr = new();
        TestSightingRules sr = new()
        {
            OnBy = _ => new Taking { Fades = 0.05f, Warns = 20f, Follows = 0f, Chance = 0f },
            OnCheck = (_, _, _, tgt) => SightingCheck.AtRate(2.0f, tgt),
            OnReact = ev => ev.Kind == SightingEventKind.Uneasy ? SightingReaction.Interrupt() : SightingReaction.Note,
        };
        Knowledge k = new(new TestKnowingRules(0f));
        Clock c = null!;
        RoadRanges r = null!;
        RoadSightings s = null!;
        c = new Clock(new NoOpTimeRules(),
        [
            new Due("ranges", () => r.NextAt, at => r.SettleAt(at)),
            new Due("sightings", () => s.NextAt, at => s.SettleAt(at)),
        ], 0);
        r = new RoadRanges(c, rr);
        s = new RoadSightings(c, k, sr);
        rr.Sightings = s;
        r.Watch(new RangeWatch("ambush-range", observer, ambush, range: 20, kind: "sighting"));
        s.Watch(new SightingWatch("ambush-sight", "ambush-range", observer, ambush, checkEvery: 5));

        c.Begin("wait", 10);
        Passing stopped = c.Pass();
        Assert.Equal(Passing.Stopped, stopped);
        Assert.Single(sr.Warnings);
        Assert.DoesNotContain("bandit", sr.Warnings[0].Why, StringComparison.OrdinalIgnoreCase);

        static (double Arrival, List<string> Log) RunHidden(bool withHiddenParty)
        {
            Road road = StraightRoad(length: 84);
            RoadSubject player = RoadSubject.From("player", _ => RoadMotion.Moving(new RoadCourse(road, 0, 0, 1.4, 0, RoadDirection.Forward)));
            RoadSubject hidden = RoadSubject.From("secret-raiders", _ => RoadMotion.Moving(new RoadCourse(road, 84, 0, 1.4, 0, RoadDirection.Backward)));

            TestRangeRules rangeRules = new();
            TestSightingRules sightRules = new()
            {
                OnCheck = (_, _, _, _) => SightingCheck.None,
                OnReact = ev => SightingReaction.Interrupt($"Interrupted by {ev.Kind}"),
            };
            Knowledge knowledge = new(new TestKnowingRules(1.4f));
            Clock clock = null!;
            RoadRanges ranges = null!;
            RoadSightings sightings = null!;
            clock = new Clock(new NoOpTimeRules(),
            [
                new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
                new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
            ], 0);
            ranges = new RoadRanges(clock, rangeRules);
            sightings = new RoadSightings(clock, knowledge, sightRules);
            rangeRules.Sightings = sightings;

            if (withHiddenParty)
            {
                ranges.Watch(new RangeWatch("hidden-range", player, hidden, range: 30, kind: "sighting", exitRange: 32));
                sightings.Watch(new SightingWatch("hidden-sight", "hidden-range", player, hidden, checkEvery: 10));
            }

            List<string> log = [];
            clock.Begin("journey", 60);
            Passing outcome = clock.Pass();
            log.Add($"outcome:{outcome}");
            log.Add($"stoppedBy:{clock.StoppedBy?.Why ?? "none"}");
            log.Add($"events:{sightRules.Events.Count}");
            log.Add($"warnings:{sightRules.Warnings.Count}");
            log.Add($"known:{sightings.KnownBy("player").Count}");
            return (clock.Now, log);
        }
    }

    [Fact]
    public void Day_long_travel_with_ten_watched_pairs_stays_fast_and_only_checks_in_range_pairs()
    {
        // 24 hours (86,400 s) on a 129.6 km road at walking speed 1.5 m/s, with 10 watched pairs at CheckEvery = 10 s:
        // - 5 pairs far away on parallel roads outside sighting range -> MUST cost 0 sighting checks all day.
        // - 5 crossing parties spaced along the road -> enter/exit 300 m sighting range cleanly (~20 checks each).
        const double daySeconds = 86_400;
        const double walkSpeed = 1.5;
        const double checkEvery = 10.0;
        Road highway = new("highway", Place, [new(0, 0, 0), new((float)(daySeconds * walkSpeed), 0, 0)]);

        RoadSubject player = RoadSubject.From("player", _ => RoadMotion.Moving(new RoadCourse(highway, 0, 0, walkSpeed, 0, RoadDirection.Forward)));
        TestRangeRules rangeRules = new();
        TestSightingRules sightRules = new()
        {
            OnCheck = (_, _, obs, tgt) => FlatDistance(obs.Feet, tgt.Feet) <= 250 ? SightingCheck.Clear(tgt) : SightingCheck.None,
        };
        Knowledge knowledge = new(new TestKnowingRules((float)walkSpeed));
        Clock clock = null!;
        RoadRanges ranges = null!;
        RoadSightings sightings = null!;
        clock = new Clock(new NoOpTimeRules(),
        [
            new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
            new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
        ], 0);
        ranges = new RoadRanges(clock, rangeRules);
        sightings = new RoadSightings(clock, knowledge, sightRules);
        rangeRules.Sightings = sightings;

        for (int i = 0; i < 5; i++)
        {
            // Far pairs 2 km off the highway: never enter 300 m range -> 0 looks all day.
            RoadSubject far = RoadSubject.Standing($"far-{i}", new Spot(Place, new(10_000f * (i + 1), 0, 2_000f)));
            ranges.Watch(new RangeWatch($"far-r-{i}", player, far, range: 300, kind: "sighting", exitRange: 320));
            sightings.Watch(new SightingWatch($"far-s-{i}", $"far-r-{i}", player, far, checkEvery: checkEvery));
        }

        for (int i = 0; i < 5; i++)
        {
            // Oncoming wagons spaced across the 24-hour route: closing speed 3.0 m/s across 600 m diameter = ~200 s in range (~20 checks each).
            float startMetres = 20_000f * (i + 1);
            RoadSubject oncoming = RoadSubject.From($"caravan-{i}", _ => RoadMotion.Moving(new RoadCourse(highway, startMetres, 0, walkSpeed, 0, RoadDirection.Backward)));
            ranges.Watch(new RangeWatch($"near-r-{i}", player, oncoming, range: 300, kind: "sighting", exitRange: 320));
            sightings.Watch(new SightingWatch($"near-s-{i}", $"near-r-{i}", player, oncoming, checkEvery: checkEvery));
        }

        // Warmup JIT once on a separate short check, then measure the full 24-hour pass.
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        clock.Begin("full-day", daySeconds);
        Passing result = clock.Pass();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
        sw.Stop();

        Assert.Equal(Passing.Over, result);
        Assert.Equal(daySeconds, clock.Now);
        // 5 caravans * ~21 checks each (~105 checks total, NEVER 86,400/10 * 10 = 86,400 checks!).
        Assert.InRange(sightRules.CheckCalls, 90, 140);
        // All 5 caravans were spotted and then lost sight of cleanly; 0 far parties ever noticed.
        Assert.Equal(5, sightRules.Events.Count(e => e.Kind == SightingEventKind.Spotted));
        Assert.Equal(5, sightRules.Events.Count(e => e.Kind == SightingEventKind.LostSight));
        output.WriteLine($"24h 10-pair road travel (5 far + 5 crossing, CheckEvery=10s): {sightRules.CheckCalls} checks, {sw.Elapsed.TotalMilliseconds:0.00} ms, {allocatedBytes:N0} B allocated.");
        Assert.True(sw.ElapsedMilliseconds < 250, $"Full 24-hour travel with 10 watched pairs took {sw.ElapsedMilliseconds} ms ({sightRules.CheckCalls} checks, {allocatedBytes} B).");

        // Also measure the upper bound: 10 pairs moving alongside continuously inside sighting range for a full 24-hour day (86,400 checks).
        TestRangeRules allDayRR = new();
        TestSightingRules allDaySR = new() { OnCheck = (_, _, _, _) => SightingCheck.None };
        Knowledge allDayK = new(new TestKnowingRules((float)walkSpeed));
        Clock allDayClock = null!;
        RoadRanges allDayRanges = null!;
        RoadSightings allDaySight = null!;
        allDayClock = new Clock(new NoOpTimeRules(),
        [
            new Due("ranges", () => allDayRanges.NextAt, at => allDayRanges.SettleAt(at)),
            new Due("sightings", () => allDaySight.NextAt, at => allDaySight.SettleAt(at)),
        ], 0);
        allDayRanges = new RoadRanges(allDayClock, allDayRR);
        allDaySight = new RoadSightings(allDayClock, allDayK, allDaySR);
        allDayRR.Sightings = allDaySight;
        for (int i = 0; i < 10; i++)
        {
            Road parallel = new($"escort-{i}", Place, [new(0, 0, 20 + i), new((float)(daySeconds * walkSpeed), 0, 20 + i)]);
            RoadSubject escort = RoadSubject.From($"escort-{i}", _ => RoadMotion.Moving(new RoadCourse(parallel, 0, 0, walkSpeed, 0, RoadDirection.Forward)));
            allDayRanges.Watch(new RangeWatch($"all-r-{i}", player, escort, range: 100, kind: "sighting"));
            allDaySight.Watch(new SightingWatch($"all-s-{i}", $"all-r-{i}", player, escort, checkEvery: checkEvery));
        }
        System.Diagnostics.Stopwatch swAll = System.Diagnostics.Stopwatch.StartNew();
        long beforeAllBytes = GC.GetAllocatedBytesForCurrentThread();
        allDayClock.Begin("full-day-all-in-range", daySeconds);
        Assert.Equal(Passing.Over, allDayClock.Pass());
        long allocAllBytes = GC.GetAllocatedBytesForCurrentThread() - beforeAllBytes;
        swAll.Stop();
        output.WriteLine($"24h 10-pair worst-case (all 10 continuously in range, CheckEvery=10s): {allDaySR.CheckCalls} checks, {swAll.Elapsed.TotalMilliseconds:0.00} ms, {allocAllBytes:N0} B allocated.");
        Assert.Equal(10 * (8640 + 1), allDaySR.CheckCalls);
        Assert.True(allocAllBytes < 64 * 1024, $"Worst-case 24h 10-pair allocated {allocAllBytes:N0} B.");
        Assert.True(swAll.ElapsedMilliseconds < 10_000, $"Worst-case 24h 10-pair in-range took {swAll.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void Saving_during_clear_live_sighting_serializes_cleanly_as_strict_json()
    {
        RoadSubject observer = RoadSubject.Standing("player", new Spot(Place, Vector3.Zero));
        RoadSubject target = RoadSubject.Standing("wagon", new Spot(Place, new(10, 0, 0)));
        TestRangeRules rangeRules = new();
        TestSightingRules sightRules = new();
        Knowledge knowledge = new(new TestKnowingRules(0f));
        Clock clock = null!;
        RoadRanges ranges = null!;
        RoadSightings sightings = null!;
        clock = new Clock(new NoOpTimeRules(),
        [
            new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
            new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
        ], 0);
        ranges = new RoadRanges(clock, rangeRules);
        sightings = new RoadSightings(clock, knowledge, sightRules);
        rangeRules.Sightings = sightings;

        ranges.Watch(new RangeWatch("r", observer, target, range: 20, kind: "sighting"));
        sightings.Watch(new SightingWatch("s", "r", observer, target, checkEvery: 10));

        clock.Begin("spot", 5);
        clock.Pass();
        Assert.True(sightings.IsInSight("s"));

        string json = JsonSerializer.Serialize(sightings.Read());
        List<SightingWatchState>? roundTripped = JsonSerializer.Deserialize<List<SightingWatchState>>(json);
        Assert.NotNull(roundTripped);
        Assert.Single(roundTripped!);
        Assert.True(roundTripped[0].InSight);
    }

    [Fact]
    public void GuaranteedNoticeWindow_matches_aware_float_arithmetic_and_non_epsilon_alarm_boundary()
    {
        // Boundary case from float subtraction (0.25f - 0.2f == 0.049999997f):
        // At t=10 first look sets Brought=0.25f (Sum=0); at t=20 Sum=0.4999999701976776 (< 0.5, no epsilon on alarm);
        // at t=30 Sum=0.9999999403953552 -> Alarm(30) starts Warns=10; at t=40 Knows fires!
        const double checkEvery = 10.0;
        const float brings = 0.25f;
        Taking taking = new() { Fades = 0.2f, Warns = 10f, Follows = 0f, Chance = 0f };

        double bound = RoadSightings.GuaranteedNoticeWindow(checkEvery, brings, enough: 1.0, taking);
        Assert.Equal(40.0, bound);

        // Visibility [1, 32] (31 s <= 40 s): alarm begins at t=30, spotting does NOT happen by t=32.
        (List<SightingEvent> shortEvents, SightingSummary shortSummary) = RunBoundary(openAt: 1, closeAt: 32, runUntil: 35);
        Assert.Contains(shortEvents, e => e.Kind == SightingEventKind.Uneasy && e.At == 30);
        Assert.DoesNotContain(shortEvents, e => e.Kind == SightingEventKind.Spotted);
        Assert.Null(shortSummary.Goes);

        // Visibility [1, 41.1] (40.1 s > 40 s bound): hits t=10, 20, 30 (Uneasy), 40 (Knows / Spotted).
        (List<SightingEvent> fullEvents, SightingSummary fullSummary) = RunBoundary(openAt: 1, closeAt: 41.1, runUntil: 45);
        Assert.Contains(fullEvents, e => e.Kind == SightingEventKind.Uneasy && e.At == 30);
        Assert.Contains(fullEvents, e => e.Kind == SightingEventKind.Spotted && e.At == 40);
        Assert.NotNull(fullSummary.Goes);
        Assert.Equal(40, fullSummary.Goes!.EventAt);
        Assert.Equal(40, fullSummary.Goes.LearnedAt);

        (List<SightingEvent>, SightingSummary) RunBoundary(double openAt, double closeAt, double runUntil)
        {
            RoadSubject observer = RoadSubject.Standing("scout", new Spot(Place, Vector3.Zero));
            RoadSubject target = RoadSubject.Standing("wagon", new Spot(Place, new(10, 0, 0)));
            TestRangeRules rangeRules = new();
            TestSightingRules sightRules = new()
            {
                OnBy = _ => taking,
                OnCheck = (_, at, _, tgt) => at >= openAt && at <= closeAt ? SightingCheck.AtRate(brings, tgt) : SightingCheck.None,
            };
            Knowledge knowledge = new(new TestKnowingRules(0f));
            Clock clock = null!;
            RoadRanges ranges = null!;
            RoadSightings sightings = null!;
            clock = new Clock(new NoOpTimeRules(),
            [
                new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
                new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
            ], 0);
            ranges = new RoadRanges(clock, rangeRules);
            sightings = new RoadSightings(clock, knowledge, sightRules);
            rangeRules.Sightings = sightings;

            ranges.Watch(new RangeWatch("r", observer, target, range: 30, kind: "sighting"));
            sightings.Watch(new SightingWatch("s", "r", observer, target, checkEvery: checkEvery));

            clock.Begin("boundary", runUntil);
            clock.Pass();
            return (sightRules.Events, sightings.Best("scout", "wagon", runUntil));
        }
    }

    [Fact]
    public void Continued_observation_updates_confidence_uncertainty_and_locationless_checks_without_redating_old_spot()
    {
        Spot spotA = new(Place, new(10, 0, 0));
        Spot spotB = new(Place, new(16, 0, 0));
        Spot spotC = new(Place, new(22, 0, 0));

        SightingCheck CheckAt(double at) => at switch
        {
            <= 10 => SightingCheck.Clear(spotA, How.Heard, Sure.Certain, what: "heard", within: 0f),
            <= 20 => SightingCheck.Clear(spotB, How.Heard, Sure.Hardly, what: "heard", within: 20f),
            <= 30 => SightingCheck.Clear(null, How.Heard, Sure.Hardly, what: "heard", within: 20f),
            _ => SightingCheck.Clear(spotC, How.Heard, Sure.Fairly, what: "heard", within: 5f),
        };

        RoadSubject observer = RoadSubject.Standing("listener", new Spot(Place, Vector3.Zero));
        RoadSubject target = RoadSubject.Standing("wagon", spotA);
        TestRangeRules rangeRules = new();
        TestSightingRules sightRules = new()
        {
            OnCheck = (_, at, _, _) => CheckAt(at),
        };
        Knowledge knowledge = new(new TestKnowingRules(0f));
        Clock clock = null!;
        RoadRanges ranges = null!;
        RoadSightings sightings = null!;
        clock = new Clock(new NoOpTimeRules(),
        [
            new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
            new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
        ], 0);
        ranges = new RoadRanges(clock, rangeRules);
        sightings = new RoadSightings(clock, knowledge, sightRules);
        rangeRules.Sightings = sightings;

        ranges.Watch(new RangeWatch("r", observer, target, range: 30, kind: "sighting"));
        sightings.Watch(new SightingWatch("s", "r", observer, target, checkEvery: 10));

        // 1. First heard clearly at t=0 (and refreshed at t=10): Certain at spotA, Within 0.
        clock.Begin("tick-10", 10);
        clock.Pass();
        SightingRecord at10 = sightings.Best("listener", "wagon", 10).Goes!;
        Assert.Equal(SightingKind.Live, at10.Kind);
        Assert.Equal(0, at10.LearnedAt);
        Assert.Equal(10, at10.EventAt);
        Assert.Equal(Sure.Certain, at10.Sure);
        Assert.Equal(spotA, at10.Where);
        Assert.Equal(0f, at10.Within);

        // 2. Same sense & label at t=20 degrades to Hardly at spotB with Within 20:
        // must update confidence & uncertainty while preserving original LearnedAt (0).
        clock.Begin("tick-20", 10);
        clock.Pass();
        SightingRecord at20 = sightings.Best("listener", "wagon", 20).Goes!;
        Assert.Equal(SightingKind.Live, at20.Kind);
        Assert.Equal(0, at20.LearnedAt);
        Assert.Equal(20, at20.EventAt);
        Assert.Equal(Sure.Hardly, at20.Sure);
        Assert.Equal(spotB, at20.Where);
        Assert.Equal(20f, at20.Within);

        // 3. Save/reload at t=25 before a locationless sound at t=30:
        // locationless observation must NOT re-date spotB to t=30; Where becomes null and LearnedAt stays 0.
        clock.Begin("tick-25", 5);
        clock.Pass();
        string savedClock = JsonSerializer.Serialize(clock.Read());
        string savedKnowledge = JsonSerializer.Serialize(knowledge.Read(clock.Now));
        string savedRanges = JsonSerializer.Serialize(ranges.Read());
        string savedSightings = JsonSerializer.Serialize(sightings.Read());

        rangeRules = new TestRangeRules();
        sightRules = new TestSightingRules { OnCheck = (_, at, _, _) => CheckAt(at) };
        knowledge = new Knowledge(new TestKnowingRules(0f));
        knowledge.Restore(JsonSerializer.Deserialize<KnowledgeState>(savedKnowledge)!);
        clock = new Clock(new NoOpTimeRules(),
        [
            new Due("ranges", () => ranges.NextAt, at => ranges.SettleAt(at)),
            new Due("sightings", () => sightings.NextAt, at => sightings.SettleAt(at)),
        ], JsonSerializer.Deserialize<ClockState>(savedClock)!);
        ranges = new RoadRanges(clock, rangeRules);
        sightings = new RoadSightings(clock, knowledge, sightRules);
        rangeRules.Sightings = sightings;
        ranges.Restore(JsonSerializer.Deserialize<List<RangePairState>>(savedRanges));
        sightings.Restore(JsonSerializer.Deserialize<List<SightingWatchState>>(savedSightings));
        ranges.Watch(new RangeWatch("r", observer, target, range: 30, kind: "sighting"));
        sightings.Watch(new SightingWatch("s", "r", observer, target, checkEvery: 10));

        clock.Begin("tick-30", 5);
        clock.Pass();
        SightingRecord at30 = sightings.Best("listener", "wagon", 30).Goes!;
        Assert.Equal(SightingKind.Live, at30.Kind);
        Assert.Equal(0, at30.LearnedAt);
        Assert.Equal(30, at30.EventAt);
        Assert.Equal(Sure.Hardly, at30.Sure);
        Assert.Null(at30.Where);
        Assert.Equal(20f, at30.Within);

        // 4. Subsequent located sound at t=40 restores a fresh spotC with Fairly & Within 5, still preserving LearnedAt 0.
        clock.Begin("tick-40", 10);
        clock.Pass();
        SightingRecord at40 = sightings.Best("listener", "wagon", 40).Goes!;
        Assert.Equal(SightingKind.Live, at40.Kind);
        Assert.Equal(0, at40.LearnedAt);
        Assert.Equal(40, at40.EventAt);
        Assert.Equal(Sure.Fairly, at40.Sure);
        Assert.Equal(spotC, at40.Where);
        Assert.Equal(5f, at40.Within);
    }
}
