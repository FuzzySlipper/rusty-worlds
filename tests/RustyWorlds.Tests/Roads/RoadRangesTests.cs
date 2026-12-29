using System.Globalization;
using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Roads;

/// <summary>
/// Unit tests for W3 (#13141): continuous analytical pairwise range entry/exit along W1 <see cref="Road"/> legs,
/// two ranges (contact + sighting) on selected pairs without all-pairs scanning, hysteresis (<see cref="RangeWatch.ExitRange"/>),
/// road-anchored <see cref="IRangeRules.MayMeet"/> probing (levels, rivers, wall gaps, places), gate timing,
/// arrival/vanish (<see cref="RangeExitReason.Absent"/>), sub-millisecond touches, tie ordering, save/restore idempotence,
/// and zero per-step allocation.
/// </summary>
public sealed class RoadRangesTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private const double Speed = Carters.Speed;

    [Fact]
    public void Opposite_ends_two_ranges_agree_across_single_jump_pieces_playback_and_saves_before_at_during_and_after()
    {
        const double pace = 30;
        double speed = Speed / pace;

        string baseline = Run("long", pace, speed);
        Assert.Equal(baseline, Run("pieces", pace, speed));
        Assert.Equal(baseline, Run("playback-1", pace, speed));
        Assert.Equal(baseline, Run("playback-8", pace, speed));
        Assert.Equal(baseline, Run("save-before", pace, speed));
        Assert.Equal(baseline, Run("save-at-enter", pace, speed));
        Assert.Equal(baseline, Run("save-during", pace, speed));
        Assert.Equal(baseline, Run("save-at-exit", pace, speed));
        Assert.Equal(baseline, Run("save-after", pace, speed));

        // Verify both sighting (16 m) and contact (4 m) entered and exited once in strict nesting order.
        string[] lines = baseline.Split('\n');
        Assert.Equal(4, lines.Length);
        Assert.StartsWith("player:wagon:sight|sighting|Enter|", lines[0]);
        Assert.StartsWith("player:wagon:contact|contact|Enter|", lines[1]);
        Assert.StartsWith("player:wagon:contact|contact|Exit|Parted|", lines[2]);
        Assert.StartsWith("player:wagon:sight|sighting|Exit|Parted|", lines[3]);

        static string Run(string mode, double pace, double speed)
        {
            RangeRig rig = new(pace: pace);
            rig.Journeys.SetOut("wagon", RoadTests.Bent, speed, rig.Game.Ledger.Know(ActorOrigin.Named("driver")));
            rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, speed);

            RoadSubject player = RoadSubject.Of("player", rig.Travel);
            RoadSubject wagon = RoadSubject.Of("wagon", rig.Journeys, "wagon");
            // Register contact before sighting on purpose to verify ordering does not depend on registration order.
            rig.Ranges.Watch(new RangeWatch("player:wagon:contact", player, wagon, range: 4, kind: "contact"));
            rig.Ranges.Watch(new RangeWatch("player:wagon:sight", player, wagon, range: 16, kind: "sighting"));

            if (mode == "playback-1") rig.Travel.Playback = 1;
            if (mode == "playback-8") rig.Travel.Playback = 8;

            bool saved = false;
            int guard = 0;
            while (rig.Travel.Phase != TravelPhase.Arrived)
            {
                Assert.True(++guard < 25_000, $"Did not finish in mode {mode}.");
                switch (mode)
                {
                    case "long":
                        // Single jump past BOTH sighting and contact entry and exit!
                        rig.Travel.Advance(100_000);
                        break;
                    case "pieces":
                        rig.Travel.Advance(0.5 * pace);
                        break;
                    case "playback-1" or "playback-8":
                        rig.Travel.Step(1.0 / 60);
                        break;
                    case "save-before":
                        rig.Travel.Advance(5 * pace);
                        if (!saved && rig.Clock.Now >= 10 * pace) { saved = true; rig = rig.Reload(); }
                        break;
                    case "save-at-enter":
                        rig.Travel.Advance(2 * pace);
                        if (!saved && rig.Ranges.IsInRange("player:wagon:contact"))
                        {
                            saved = true;
                            rig.Travel.Halt("paused inside contact");
                            rig = rig.Reload();
                            Assert.True(rig.Ranges.IsInRange("player:wagon:contact"));
                            Assert.True(rig.Travel.Resume());
                        }
                        break;
                    case "save-during":
                        rig.Travel.Advance(1 * pace);
                        if (!saved && rig.Clock.Now >= 30 * pace) { saved = true; rig = rig.Reload(); }
                        break;
                    case "save-at-exit":
                        rig.Travel.Advance(1 * pace);
                        if (!saved && rig.Log.Any(e => e.WatchId == "player:wagon:contact" && e.Event == RangeEventKind.Exit))
                        {
                            saved = true;
                            rig = rig.Reload();
                        }
                        break;
                    case "save-after":
                        rig.Travel.Advance(5 * pace);
                        if (!saved && rig.Clock.Now >= 45 * pace) { saved = true; rig = rig.Reload(); }
                        break;
                }
            }

            // Confirm snapshots carry stable identities, directions, and coordinates.
            RangeEvent contactEnter = Assert.Single(rig.Log, e => e.WatchId == "player:wagon:contact" && e.Event == RangeEventKind.Enter);
            RangeEvent contactExit = Assert.Single(rig.Log, e => e.WatchId == "player:wagon:contact" && e.Event == RangeEventKind.Exit);
            Assert.Equal(("player", RoadDirection.Backward, "wagon", RoadDirection.Forward),
                (contactEnter.First.Id, contactEnter.First.Direction, contactEnter.Second.Id, contactEnter.Second.Direction));
            Assert.Equal(contactEnter.At, contactExit.EnteredAt);
            Assert.Equal(rig.Player, contactEnter.First.Actor);

            return string.Join('\n', rig.Log.Select(FormatEvent));
        }
    }

    [Fact]
    public void Overtaking_around_a_bend_and_two_parties_meeting_while_player_waits_elsewhere_are_exact_and_selective()
    {
        RangeRig rig = new();
        // Slow wagon starts at 0 m (1.0 m/s), bystander also travels unwatched; player waits at far end (84 m).
        rig.Journeys.SetOut("slow", RoadTests.Bent, 1.0, rig.Game.Ledger.Know(ActorOrigin.Named("driver-a")));
        rig.Journeys.SetOut("bystander", RoadTests.Bent, 1.4, rig.Game.Ledger.Know(ActorOrigin.Named("driver-c")));
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed, paused: true);

        RoadSubject slow = RoadSubject.Of("slow", rig.Journeys, "slow");
        RoadSubject fast = RoadSubject.Of("fast", rig.Journeys, "fast");
        RoadSubject player = RoadSubject.Of("player", rig.Travel);

        int mayMeetCalls = 0;
        rig.MayMeetRule = (watch, _, _, _) =>
        {
            mayMeetCalls++;
            Assert.NotEqual("bystander", watch.First.Id);
            Assert.NotEqual("bystander", watch.Second.Id);
            return true;
        };

        // Only watch slow vs fast (NPC pair while player waits elsewhere) and player vs slow (never meets during wait).
        rig.Ranges.Watch(new RangeWatch("slow:fast", slow, fast, range: 4, kind: "contact"));
        rig.Ranges.Watch(new RangeWatch("player:slow", player, slow, range: 4, kind: "contact"));

        // Advance 28 s while player waits: slow reaches 28 m, then fast sets out at 2.0 m/s from 0 m.
        rig.Travel.Wait(28);
        rig.Travel.Advance(28);
        rig.Journeys.SetOut("fast", RoadTests.Bent, 2.0, rig.Game.Ledger.Know(ActorOrigin.Named("driver-b")));

        // Advance 40 s while player continues waiting at 84 m:
        // Fast catches slow at t = 56 s (at the 56 m bend + open gate!):
        // Enters 4 m behind slow at t = 52.000 (slow=52, fast=48), passes bend + gate together at t = 56, exits 4 m ahead at t = 60.000 (slow=60, fast=64).
        rig.Travel.Wait(40);
        rig.Travel.Advance(40);

        RangeEvent enter = Assert.Single(rig.Log, e => e.WatchId == "slow:fast" && e.Event == RangeEventKind.Enter);
        RangeEvent exit = Assert.Single(rig.Log, e => e.WatchId == "slow:fast" && e.Event == RangeEventKind.Exit);
        Assert.Equal((52d, 60d), (enter.At, exit.At));
        Assert.True(mayMeetCalls > 0);
        Assert.DoesNotContain(rig.Log, e => e.WatchId == "player:slow");
    }

    [Fact]
    public void Hysteresis_prevents_chatter_along_a_bend_edge_and_real_departure_and_return_creates_second_entry()
    {
        // Two parallel straight roads 4.0 m apart with a tiny wiggle between 3.9 m and 4.3 m.
        Road left = new("left", "heath", [new(0, 0, 0), new(20, 0, 0), new(40, 0, 0), new(60, 0, 0)]);
        Road right = new("right", "heath", [new(0, 0, 6), new(20, 0, 3.9f), new(30, 0, 4.3f), new(40, 0, 3.9f), new(60, 0, 7)]);

        RangeRig rig = new();
        RoadSubject a = RoadSubject.From("a", _ => RoadMotion.Moving(new RoadCourse(left, 0, 0, 2.0, 0, RoadDirection.Forward)));
        RoadSubject b = RoadSubject.From("b", _ => RoadMotion.Moving(new RoadCourse(right, 0, 0, 2.0, 0, RoadDirection.Forward)));

        // Without hysteresis (Range=4, ExitRange=4), dipping 3.9 -> 4.3 -> 3.9 produces two separate entries.
        // With hysteresis (Range=4, ExitRange=5), the 4.3 m wiggle stays inside one single interval!
        rig.Ranges.Watch(new RangeWatch("tight", a, b, range: 4.0));
        rig.Ranges.Watch(new RangeWatch("steady", a, b, range: 4.0, exitRange: 5.0));

        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);
        rig.Travel.Wait(30);
        rig.Travel.Advance(30);

        Assert.Equal(2, rig.Log.Count(e => e.WatchId == "tight" && e.Event == RangeEventKind.Enter));
        Assert.Equal(2, rig.Log.Count(e => e.WatchId == "tight" && e.Event == RangeEventKind.Exit));
        Assert.Single(rig.Log, e => e.WatchId == "steady" && e.Event == RangeEventKind.Enter);
        Assert.Single(rig.Log, e => e.WatchId == "steady" && e.Event == RangeEventKind.Exit);

        // Real departure and return on a reversed road creates a second entry; immediate resume inside interval does not.
        RangeRig turnRig = new();
        turnRig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, 2.0);
        RoadSubject walker = RoadSubject.Of("player", turnRig.Travel);
        RoadSubject post = RoadSubject.Standing("post", new Spot("heath", new Vector3(14, 0, 0)));
        turnRig.Ranges.Watch(new RangeWatch("post", walker, post, range: 4.0));

        // Enters at 10 m (t = 5), halt at 12 m (t = 6), reload, resume -> still only ONE entry!
        turnRig.Travel.Advance(6);
        turnRig.Travel.Halt();
        turnRig = turnRig.Reload();
        Assert.True(turnRig.Ranges.IsInRange("post"));
        Assert.True(turnRig.Travel.Resume());
        // Pass through 18 m (exit at t = 9), go to 22 m (t = 11), reverse and return through 18 m -> SECOND entry!
        turnRig.Travel.Advance(5);
        Assert.False(turnRig.Ranges.IsInRange("post"));
        turnRig.Travel.Reverse(resume: true);
        turnRig.Travel.Advance(8);

        Assert.Equal(2, turnRig.Log.Count(e => e.WatchId == "post" && e.Event == RangeEventKind.Enter));
        Assert.Equal(2, turnRig.Log.Count(e => e.WatchId == "post" && e.Event == RangeEventKind.Exit));
    }

    [Fact]
    public void Levels_opposite_banks_different_places_and_road_anchored_wall_gaps_work_identically_across_cuts()
    {
        // 1. Crossing on different levels (Y = 0 vs Y = 4), opposite banks (Z = 0 vs Z = 3), and different places.
        Road flat = new("flat", "heath", [new(0, 0, 0), new(40, 0, 0)]);
        Road bridge = new("bridge", "heath", [new(20, 4, -20), new(20, 4, 20)]);
        Road farBank = new("far-bank", "heath", [new(0, 0, 3), new(40, 0, 3)]);
        Road cellar = new("cellar", "cellar", [new(0, 0, 0), new(40, 0, 0)]);

        RangeRig blockedRig = new()
        {
            MayMeetRule = (_, _, first, second) =>
                MathF.Abs(first.Feet.Y - second.Feet.Y) <= 2f &&
                (first.Feet.Z < 1.5f) == (second.Feet.Z < 1.5f),
        };
        RoadSubject onFlat = RoadSubject.From("flat", _ => RoadMotion.Moving(new RoadCourse(flat, 0, 0, 2.0, 0, RoadDirection.Forward)));
        RoadSubject onBridge = RoadSubject.From("bridge", _ => RoadMotion.Moving(new RoadCourse(bridge, 0, 0, 2.0, 0, RoadDirection.Forward)));
        RoadSubject onFarBank = RoadSubject.From("far-bank", _ => RoadMotion.Moving(new RoadCourse(farBank, 0, 0, 2.0, 0, RoadDirection.Backward)));
        RoadSubject inCellar = RoadSubject.From("cellar", _ => RoadMotion.Moving(new RoadCourse(cellar, 0, 0, 2.0, 0, RoadDirection.Forward)));

        blockedRig.Ranges.Watch(new RangeWatch("levels", onFlat, onBridge, range: 5));
        blockedRig.Ranges.Watch(new RangeWatch("river", onFlat, onFarBank, range: 5));
        blockedRig.Ranges.Watch(new RangeWatch("places", onFlat, inCellar, range: 5));

        blockedRig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);
        blockedRig.Travel.Wait(20);
        blockedRig.Travel.Advance(20);
        Assert.Empty(blockedRig.Log);

        // 2. A wall with a 3 m opening (X in [18.5, 21.5]) strictly inside a 20 m horizontal range interval:
        //    road-anchored CheckEveryMetres = 1.0 finds the exact same Enter/Exit whether jumped in one shot or cut into 0.3 s steps!
        string RunGap(double step)
        {
            RangeRig rig = new()
            {
                MayMeetRule = (_, _, first, _) => first.Feet.X >= 18.5f && first.Feet.X <= 21.5f,
            };
            RoadSubject mover = RoadSubject.From("mover", _ => RoadMotion.Moving(new RoadCourse(flat, 0, 0, 2.0, 0, RoadDirection.Forward)));
            RoadSubject watcher = RoadSubject.Standing("watcher", new Spot("heath", new Vector3(20, 0, 2)));
            rig.Ranges.Watch(new RangeWatch("gap", mover, watcher, range: 10, checkEveryMetres: 1.0));
            rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);
            rig.Travel.Wait(20);
            while (rig.Clock.Now < 20) rig.Travel.Advance(step);
            return string.Join('\n', rig.Log.Select(FormatEvent));
        }

        string oneJump = RunGap(20);
        string smallSteps = RunGap(0.3);
        Assert.Equal(oneJump, smallSteps);
        Assert.Contains("gap||Enter|9.25|", oneJump);
        Assert.Contains("gap||Exit|Blocked|10.751|", oneJump);
    }

    [Fact]
    public void Gate_closing_before_at_and_just_after_predicted_meeting_recomputes_accurately()
    {
        // Player moves forward from 0 m (1.4 m/s -> gate at 56 m at t = 40). Post stands past the gate at 62 m (R = 4 m -> enters at 58 m, t = 41.429).
        // 1. Gate closes BEFORE (t = 35): player stops at 56 m -> never reaches 58 m -> NO meeting.
        Assert.Empty(RunGate(shutsAt: 35));
        // 2. Gate closes EXACTLY AT t = 40: gate runs before travel -> player stops at 56 m -> NO meeting.
        Assert.Empty(RunGate(shutsAt: 40));
        // 3. Gate closes JUST AFTER t = 40 (t = 40.001): player passes 56 m at t = 40, meets post at 58 m (t = 41.429), exits at 66 m (t = 47.143).
        List<RangeEvent> events = RunGate(shutsAt: 40.001);
        Assert.Equal(2, events.Count);
        Assert.Equal((RangeEventKind.Enter, 41.429), (events[0].Event, events[0].At));
        Assert.Equal((RangeEventKind.Exit, 47.143), (events[1].Event, events[1].At));

        static List<RangeEvent> RunGate(double shutsAt)
        {
            RangeRig rig = new() { ShutsAt = shutsAt };
            rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);
            RoadSubject player = RoadSubject.Of("player", rig.Travel);
            RoadSubject post = RoadSubject.Standing("post", RoadTests.Bent.At(62, RoadDirection.Forward));
            rig.Ranges.Watch(new RangeWatch("post", player, post, range: 4));
            rig.Travel.Advance(100);
            return rig.Log;
        }
    }

    [Fact]
    public void Arrival_instant_meeting_vanishing_party_and_sub_millisecond_touch_report_cleanly_with_reasons()
    {
        // 1. Wagon arrives at 84 m at exact t = 60 and is removed by Journeys; stationary guard stands 4 m away at (60, -28) with R = 4 m.
        //    Meeting is due at exact t = 60.000 -> must fire Enter(60) at (56, -28) followed by Exit(60, Absent) with last spot (56, -28)!
        RangeRig arrivalRig = new();
        arrivalRig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, arrivalRig.Game.Ledger.Know(ActorOrigin.Named("driver")));
        RoadSubject wagon = RoadSubject.Of("wagon", arrivalRig.Journeys, "wagon");
        RoadSubject guard = RoadSubject.Standing("guard", new Spot("heath", new Vector3(60, 0, -28)));
        arrivalRig.Ranges.Watch(new RangeWatch("end-meet", wagon, guard, range: 4));
        arrivalRig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);
        arrivalRig.Travel.Wait(65);
        arrivalRig.Travel.Advance(65);

        Assert.Equal(2, arrivalRig.Log.Count);
        Assert.Equal((RangeEventKind.Enter, 60d, RangeExitReason.None), (arrivalRig.Log[0].Event, arrivalRig.Log[0].At, arrivalRig.Log[0].Reason));
        Assert.Equal((RangeEventKind.Exit, 60d, RangeExitReason.Absent), (arrivalRig.Log[1].Event, arrivalRig.Log[1].At, arrivalRig.Log[1].Reason));
        Assert.Equal(new Vector3(56, 2, -28), arrivalRig.Log[0].First.Spot.Feet);
        Assert.Equal(new Vector3(56, 2, -28), arrivalRig.Log[1].First.Spot.Feet);

        // 2. Party vanishes mid-interval via Journeys.End (after reload!): exits with Absent and its exact last spot!
        RangeRig vanishRig = new();
        vanishRig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, vanishRig.Game.Ledger.Know(ActorOrigin.Named("driver")));
        vanishRig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);
        vanishRig.Ranges.Watch(new RangeWatch("meet", RoadSubject.Of("player", vanishRig.Travel), RoadSubject.Of("wagon", vanishRig.Journeys, "wagon"), range: 6));

        vanishRig.Travel.Advance(30); // well inside contact at t = 30 (both at 42 m)
        Assert.True(vanishRig.Ranges.IsInRange("meet"));
        vanishRig = vanishRig.Reload();
        Assert.True(vanishRig.Ranges.IsInRange("meet"));
        Assert.True(vanishRig.Journeys.TryGet("wagon", out Journey? liveWagon));
        Spot whereItEnded = liveWagon.SpotAt(liveWagon.At(vanishRig.Clock.Now));
        Assert.True(vanishRig.Journeys.End(liveWagon));
        vanishRig.Travel.Advance(1);

        RangeEvent absentExit = Assert.Single(vanishRig.Log, e => e.Event == RangeEventKind.Exit);
        Assert.Equal((30d, RangeExitReason.Absent), (absentExit.At, absentExit.Reason));
        Assert.Equal(whereItEnded.Feet, absentExit.Second.Spot.Feet);

        // 3. Sub-millisecond grazing touch (and exact tangent touch): Enter then Exit at the same moment, reported once!
        Road straight = new("straight", "heath", [new(0, 0, 0), new(40, 0, 0)]);
        RangeRig grazeRig = new();
        RoadSubject runner = RoadSubject.From("runner", _ => RoadMotion.Moving(new RoadCourse(straight, 0, 0, 2.0, 0, RoadDirection.Forward)));
        RoadSubject tangent = RoadSubject.Standing("tangent", new Spot("heath", new Vector3(20, 0, 4)));
        grazeRig.Ranges.Watch(new RangeWatch("graze", runner, tangent, range: 4.0));
        grazeRig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);
        grazeRig.Travel.Wait(20);
        grazeRig.Travel.Advance(20);

        Assert.Equal(2, grazeRig.Log.Count);
        Assert.Equal((RangeEventKind.Enter, 10d), (grazeRig.Log[0].Event, grazeRig.Log[0].At));
        Assert.Equal((RangeEventKind.Exit, 10d, RangeExitReason.Parted), (grazeRig.Log[1].Event, grazeRig.Log[1].At, grazeRig.Log[1].Reason));
    }

    [Fact]
    public void Already_in_range_at_start_enters_once_and_simultaneous_events_follow_documented_order()
    {
        // Both start at (0, 0, 0), already inside both sighting (10 m) and contact (4 m).
        // Larger range enters first (sight before contact), and at exit smaller range exits first; ties break by Id ordinal.
        RangeRig rig = new();
        RoadSubject a = RoadSubject.Standing("a", new Spot("heath", Vector3.Zero));
        RoadSubject b = RoadSubject.Standing("b", new Spot("heath", Vector3.Zero));
        rig.Ranges.Watch(new RangeWatch("z-contact", a, b, range: 4));
        rig.Ranges.Watch(new RangeWatch("a-contact", a, b, range: 4));
        rig.Ranges.Watch(new RangeWatch("sight", a, b, range: 10));

        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);
        rig.Travel.Wait(1);
        rig.Travel.Advance(1);
        Assert.Equal(["sight", "a-contact", "z-contact"], rig.Log.Select(e => e.WatchId));

        // Reload must NOT replay already-entered events.
        int beforeReload = rig.Log.Count;
        rig = rig.Reload();
        rig.Travel.Wait(1);
        rig.Travel.Advance(1);
        Assert.Equal(beforeReload, rig.Log.Count);
    }

    [Fact]
    public void Cached_next_at_checks_allocate_zero_bytes_across_many_watched_pairs()
    {
        RangeRig rig = new();
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);
        RoadSubject player = RoadSubject.Of("player", rig.Travel);

        for (int i = 0; i < 50; i++)
        {
            RoadSubject stand = RoadSubject.Standing($"post-{i}", new Spot("heath", new Vector3(100 + i * 3, 0, 100)));
            rig.Ranges.Watch(new RangeWatch($"w-{i}", player, stand, range: 5));
        }

        // Warm up caches once.
        _ = rig.Ranges.NextAt;

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            _ = rig.Ranges.NextAt;
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    [Fact]
    public void Pushed_journey_rejoining_its_road_reports_meeting_identically_in_one_jump_or_short_cuts()
    {
        Road straight = new("straight", "heath", [new(0, 0, 0), new(32, 0, 0)]);

        string RunPushed(double step)
        {
            RangeRig rig = new();
            rig.RegisterRoad(straight);
            rig.Journeys.SetOut("wagon", straight, 1.0, rig.Game.Ledger.Know(ActorOrigin.Named("driver")));
            Assert.True(rig.Journeys.TryGet("wagon", out Journey? wagon));
            // Push 2 m sideways at metre 0 with direct way back: rejoins at t = 2, then reaches post at 10 m with range 1 -> [11, 13].
            rig.Journeys.Pushed(wagon, new Vector3(0, 0, 2));

            rig.Ranges.Watch(new RangeWatch("post", RoadSubject.Of("wagon", rig.Journeys, "wagon"), RoadSubject.Standing("post", new Spot("heath", new Vector3(10, 0, 0))), range: 1));
            rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);
            rig.Travel.Wait(15);
            while (rig.Clock.Now < 15) rig.Travel.Advance(step);
            return string.Join('\n', rig.Log.Select(FormatEvent));
        }

        string oneJump = RunPushed(15);
        string shortCuts = RunPushed(0.5);
        Assert.Equal(oneJump, shortCuts);
        Assert.Contains("post||Enter|11|", oneJump);
        Assert.Contains("post||Exit|Parted|13|", oneJump);
    }

    [Fact]
    public void Reloading_before_a_barrier_opens_resolves_the_exact_same_millisecond_tick()
    {
        Road straight = new("straight", "heath", [new(0, 0, 0), new(32, 0, 0)]);

        string RunBarrier(double? reloadAt)
        {
            RangeRig rig = new() { MayMeetRule = (_, _, first, _) => first.Feet.X >= 5f };
            rig.RegisterRoad(straight);
            rig.Journeys.SetOut("wagon", straight, 1.0, rig.Game.Ledger.Know(ActorOrigin.Named("driver")));
            rig.Ranges.Watch(new RangeWatch("barrier", RoadSubject.Of("wagon", rig.Journeys, "wagon"), RoadSubject.Standing("post", new Spot("heath", new Vector3(10, 0, 0))), range: 10));
            rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);

            if (reloadAt is double cut)
            {
                rig.Travel.Wait(cut);
                rig.Travel.Advance(cut);
                rig = rig.Reload();
                rig.Travel.Wait(20 - cut);
                rig.Travel.Advance(20 - cut);
            }
            else
            {
                rig.Travel.Wait(20);
                rig.Travel.Advance(20);
            }
            return string.Join('\n', rig.Log.Select(FormatEvent));
        }

        string baseline = RunBarrier(reloadAt: null);
        Assert.Equal(baseline, RunBarrier(reloadAt: 4.5));
        Assert.Equal(baseline, RunBarrier(reloadAt: 4.999));
        Assert.Contains("barrier||Enter|5|", baseline);
    }

    [Fact]
    public void Future_start_road_course_stays_stationary_until_since_before_moving()
    {
        Road straight = new("straight", "heath", [new(0, 0, 0), new(32, 0, 0)]);
        RoadMotion delayed = RoadMotion.Moving(new RoadCourse(straight, metres: 0, since: 10, speed: 1.0, passed: 0, RoadDirection.Forward));
        RoadMotion post = RoadMotion.Standing(new Spot("heath", new Vector3(5, 0, 0)));

        List<(double Enter, double Exit)> found = [];
        RoadRanges.FindIntervals(delayed, post, from: 0, until: 40, range: 1.0, mayMeet: null, found);
        Assert.Equal([(14d, 16d)], found);

        RangeRig rig = new();
        rig.Ranges.Watch(new RangeWatch("delayed", RoadSubject.From("delayed", _ => delayed), RoadSubject.Standing("post", new Spot("heath", new Vector3(5, 0, 0))), range: 1.0));
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);
        rig.Travel.Wait(25);
        rig.Travel.Advance(25);
        Assert.Equal(2, rig.Log.Count);
        Assert.Equal((RangeEventKind.Enter, 14d), (rig.Log[0].Event, rig.Log[0].At));
        Assert.Equal((RangeEventKind.Exit, 16d), (rig.Log[1].Event, rig.Log[1].At));
    }

    private static string FormatEvent(RangeEvent e) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{e.WatchId}|{e.Kind ?? ""}|{e.Event}|{(e.Event == RangeEventKind.Exit ? $"{e.Reason}|" : "")}{e.At:R}|" +
            $"{Math.Round(e.First.Spot.Feet.X, 2):R},{Math.Round(e.First.Spot.Feet.Z, 2):R}|" +
            $"{Math.Round(e.Second.Spot.Feet.X, 2):R},{Math.Round(e.Second.Spot.Feet.Z, 2):R}");

    private sealed class RangeRig : ITravelRules, IJourneyRules, ICrossingRules, ITimeRules, IRangeRules
    {
        private readonly double pace;
        private readonly Dictionary<string, Road> extraRoads = new(StringComparer.Ordinal);
        private bool shut;

        public RangeRig(double pace = 1, RigSave? saved = null, Dictionary<string, Road>? roads = null)
        {
            this.pace = pace;
            if (roads is not null) foreach (var kv in roads) extraRoads[kv.Key] = kv.Value;
            shut = saved?.Shut ?? false;
            Log = [.. saved?.Log ?? []];

            Game = new Hamlet(saved?.Ledger, saved?.Clock.Now ?? 0)
            {
                Kinds =
                {
                    ["player"] = (10, new Body(Hamlet.Person)),
                    ["driver"] = (10, new Body(Hamlet.Person)),
                    ["driver-a"] = (10, new Body(Hamlet.Person)),
                    ["driver-b"] = (10, new Body(Hamlet.Person)),
                    ["driver-c"] = (10, new Body(Hamlet.Person)),
                },
                Directs = (who, moment) => Journeys!.Where(who, moment),
                Near = _ => false,
            };
            Player = Game.Ledger.Know(ActorOrigin.Named("player"));
            Roster = Game.Roster;
            Atlas atlas = new();
            atlas.Outermost("heath");
            Edges edges = new(atlas, Roster);
            Crossings = new Crossings(Player, atlas, Roster, edges, this);
            Journeys = new Journeys(Game.Ledger, Roster, this);

            Clock = new Clock(this,
            [
                new Steady("people", stretch =>
                {
                    if (stretch.Doing is null) Roster.Lived(stretch.To);
                    else Roster.Pass(stretch.To);
                }),
                new Due("gate shuts", () => shut || !(ShutsAt >= Clock!.Now) ? null : ShutsAt, _ =>
                {
                    shut = true;
                    ShutsAt = null;
                }),
                new Due("travel", () => Travel?.NextAt, at => Travel!.SettleAt(at)),
                new Due("journeys", () => Journeys.NextAt, Journeys.SettleAt),
                new Due("ranges", () => Ranges?.NextAt, at => Ranges!.SettleAt(at)),
            ], saved?.Clock ?? new ClockState(0)) { Pace = pace };

            Travel = new RoadTravel(Player, Roster, Clock, Crossings, this, Journeys);
            Ranges = new RoadRanges(Clock, this);

            if (saved is not null) Journeys.Restore(saved.Journeys, RoadNamed);
            Roster.Send(Player, Whereabouts.At(new Spot("heath", Vector3.Zero)));
            Roster.Step(Roster.Now);
            if (saved is not null)
            {
                Travel.Restore(saved.Travel, RoadNamed);
                Ranges.Restore(saved.Ranges);
            }
        }

        public void RegisterRoad(Road road) => extraRoads[road.Name] = road;
        private Road RoadNamed(string name) => extraRoads.TryGetValue(name, out Road? r) ? r : RoadTests.Bent;

        public Hamlet Game { get; }
        public Roster Roster { get; }
        public ActorId Player { get; }
        public Crossings Crossings { get; }
        public Journeys Journeys { get; }
        public Clock Clock { get; }
        public RoadTravel Travel { get; }
        public RoadRanges Ranges { get; }
        public List<RangeEvent> Log { get; }
        public double? ShutsAt { get; set; }
        public Func<RangeWatch, double, Spot, Spot, bool>? MayMeetRule { get; set; }

        public string? HeldBy => Travel.HoldsLoading ? "loading" : Travel.HoldsPlay ? "travelling" : null;

        public RangeRig Reload()
        {
            RigSave save = new(Game.Ledger.Read(), Clock.Read(), Journeys.Read(), Travel.Read(), Ranges.Read(), shut, [.. Log]);
            string text = JsonSerializer.Serialize(save, Json);
            RigSave loaded = JsonSerializer.Deserialize<RigSave>(text, Json)!;
            RangeRig next = new(pace, loaded, extraRoads)
            {
                ShutsAt = ShutsAt,
                MayMeetRule = MayMeetRule,
            };
            // Re-register equivalent watches on the fresh instance.
            foreach (RangeWatch old in Ranges.Watches)
            {
                RoadSubject first = Rebind(old.First, next);
                RoadSubject second = Rebind(old.Second, next);
                next.Ranges.Watch(new RangeWatch(old.Id, first, second, old.Range, old.Kind, old.ExitRange, old.CheckEveryMetres));
            }
            return next;

            static RoadSubject Rebind(RoadSubject subject, RangeRig target) => subject.Id switch
            {
                "player" => RoadSubject.Of("player", target.Travel),
                "wagon" => RoadSubject.Of("wagon", target.Journeys, "wagon"),
                _ => subject,
            };
        }

        public IReadOnlyList<Vector3>? WayBack(Journey journey, Vector3 from, Vector3 to) => [];
        public bool MayPass(RoadCourse course, Gate gate, double moment) => !shut;
        public bool MayPass(Journey journey, Gate gate, double moment) => !shut;
        public Rolled Roll(Journey journey, double from, double to) => Rolled.There;
        public bool StaysInTheWay(Journey journey, string what) => false;
        public Takeover? TakesOver(Journey journey, double moment) => null;
        public void Arrived(Journey journey, double moment) { }
        public void Ended(Journey journey, in Spot stands, double moment) { }

        public bool MayMeet(RangeWatch watch, double moment, in Spot first, in Spot second) =>
            MayMeetRule is null || MayMeetRule(watch, moment, first, second);

        public void Entered(RangeEvent entered) => Log.Add(entered);
        public void Exited(RangeEvent exited) => Log.Add(exited);

        public string? Refuses(Trip trip) => null;
        public IGetsReady MakeReady(Trip trip) => new ImmediateReady();
        public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => near;
        public Spot Settles(in Traveller who, in Spot found) => found;

        private sealed class ImmediateReady : IGetsReady
        {
            public Readiness Look() => Readiness.Ready;
            public void Arrived() { }
            public void LetGo() { }
        }
    }

    private sealed record RigSave(
        LedgerState<Kept, string> Ledger,
        ClockState Clock,
        IReadOnlyList<JourneyState> Journeys,
        TravelState? Travel,
        IReadOnlyList<RangePairState> Ranges,
        bool Shut,
        IReadOnlyList<RangeEvent> Log);
}
