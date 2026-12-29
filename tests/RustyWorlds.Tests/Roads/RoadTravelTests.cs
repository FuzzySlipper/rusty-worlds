using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Roads;

/// <summary>
/// Player map travel along one road: shared arithmetic with <see cref="Journey"/>, player presence in the roster,
/// bounded advances, waiting, reversing, simultaneous due events, <see cref="Places.Trip"/> step-down, and save/restore.
/// </summary>
public sealed class RoadTravelTests
{
    private const double Speed = Carters.Speed;

    [Fact]
    public void Course_arithmetic_matches_journey_rounding_in_both_directions()
    {
        RoadCourse forward = new(RoadTests.Bent, 0, 0, Speed, 0, RoadDirection.Forward);
        Assert.Equal((56d, 40d), (forward.NextStop, forward.NextWhenMoving));
        Assert.Equal(28d, forward.At(20), 9);
        RoadCourse pastGate = forward.PassGate();
        Assert.Equal((84d, 60d), (pastGate.NextStop, pastGate.NextWhenMoving));

        RoadCourse backward = new(RoadTests.Bent, 84, 0, Speed, 1, RoadDirection.Backward);
        Assert.Equal((56d, 20d), (backward.NextStop, backward.NextWhenMoving));
        Assert.Equal(70d, backward.At(10), 9);
        RoadCourse backPastGate = backward.PassGate();
        Assert.Equal((0d, 60d), (backPastGate.NextStop, backPastGate.NextWhenMoving));
        Assert.Equal(28d, backPastGate.At(40), 9);

        // Non-terminating speed rounds to thousandths identically for Journey and RoadCourse.
        RoadCourse third = new(RoadTests.Bent, 0, 0, 1.3, 0, RoadDirection.Forward);
        Assert.Equal(Math.Round(56 / 1.3, RoadCourse.TimeDigits), third.NextWhenMoving);
        Assert.Equal(Math.Round(84 / 1.3, RoadCourse.TimeDigits), third.PassGate().NextWhenMoving);
    }

    [Fact]
    public void Player_stays_present_in_roster_while_trip_record_supplies_whereabouts()
    {
        TravellerRig rig = new();
        Spot startBody = rig.Roster.Where(rig.Player)!.Value;
        Assert.Equal(startBody, rig.Travel.Where());
        Assert.Equal(Presence.Awake, rig.Roster.PresenceOf(rig.Player));

        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);
        Assert.True(rig.Travel.IsActive);
        Assert.Equal(Presence.Awake, rig.Roster.PresenceOf(rig.Player));
        Assert.Equal(RoadTests.Bent.At(0, RoadDirection.Forward), rig.Travel.Where());
        // Body in roster stays at old spot (never sent away), while Travel.Where answers from the trip record.
        Assert.Equal(startBody, rig.Roster.Where(rig.Player)!.Value);

        rig.Travel.Advance(15);
        Assert.Equal(21d, rig.Travel.Metres!.Value, 9);
        Assert.Equal(RoadTests.Bent.At(21, RoadDirection.Forward), rig.Travel.Where());
        Assert.Equal(Presence.Awake, rig.Roster.PresenceOf(rig.Player));
        Assert.Equal("keepsake", rig.Game.Ledger.NotesOf(rig.Player));
        Assert.Single(rig.Roster.Here);

        // Step down places the player via Crossings and ends the trip record.
        Assert.Null(rig.Travel.StepDown());
        rig.StepCrossings();
        Assert.False(rig.Travel.IsActive);
        Assert.Equal(Presence.Awake, rig.Roster.PresenceOf(rig.Player));
        Assert.Equal("keepsake", rig.Game.Ledger.NotesOf(rig.Player));
        Assert.Equal(RoadTests.Bent.At(21, RoadDirection.Forward), rig.Travel.Where());
        Assert.Equal(RoadTests.Bent.At(21, RoadDirection.Forward), rig.Roster.Where(rig.Player)!.Value);
    }

    [Fact]
    public void Setting_out_puts_live_wagons_back_on_roads_and_abandoned_body_never_activates_them()
    {
        TravellerRig rig = new();
        rig.SetOutWagon();
        // Before setting out, wagon is near the player's body and in play.
        rig.StepLive(1);
        Assert.True(rig.Wagon!.InPlay);
        Assert.True(rig.Roster.Here.Count > 1);
        int cameBefore = rig.WagonCameCount;

        // Player sets out from the far end (84 m) going backward, leaving the old body near 0 m.
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);
        Assert.False(rig.Wagon.InPlay);
        Assert.Single(rig.Roster.Here);
        Assert.Equal(rig.Player, Assert.Single(rig.Roster.Here));

        // Halt at 70 m and wait while the wagon passes right through 0..20 m (the abandoned body).
        rig.Travel.Advance(10);
        rig.Travel.Halt();
        rig.Travel.Wait(30);
        rig.Travel.Advance(30);

        Assert.False(rig.Wagon.InPlay);
        Assert.Equal(cameBefore, rig.WagonCameCount);
        Assert.Single(rig.Roster.Here);
        Assert.Equal(70d, rig.Travel.Metres!.Value, 9);
        // Wagon reached 56+ m without ever activating at the abandoned body.
        Assert.True(rig.Wagon.At(rig.Clock.Now) >= 56);
    }

    [Fact]
    public void Browsing_and_pausing_consume_no_time_and_ordinary_clock_step_is_blocked()
    {
        TravellerRig rig = new();
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, paused: true);
        Assert.True(rig.Travel.HoldsPlay);
        Assert.False(rig.Clock.Step(1));
        Assert.Equal((0d, 0d), (rig.Clock.Now, rig.Clock.Played));

        TravelStep pausedAdvance = rig.Travel.Advance(30);
        TravelStep pausedStep = rig.Travel.Step(10);
        Assert.Equal((0d, 0d, 0d), (pausedAdvance.Elapsed, pausedStep.Elapsed, rig.Clock.Now));

        rig.Travel.Resume();
        Assert.True(rig.Travel.HoldsPlay);
        Assert.False(rig.Clock.Step(1));
        Assert.Equal(0d, rig.Clock.Played);

        rig.Travel.Playback = 0;
        Assert.Equal(0d, rig.Travel.Step(5).Elapsed);
        Assert.Equal(0d, rig.Clock.Now);

        rig.Travel.Playback = 2;
        TravelStep moved = rig.Travel.Step(5);
        Assert.Equal((10d, 10d, 0d), (moved.Elapsed, rig.Clock.Now, rig.Clock.Played));
        Assert.Equal(14d, rig.Travel.Metres!.Value, 9);
    }

    [Theory]
    [InlineData(RoadDirection.Forward, 40, 60)]
    [InlineData(RoadDirection.Backward, 20, 60)]
    public void Gate_open_shut_and_opening_exactly_when_due_work_in_both_directions(RoadDirection direction, double gateAt, double arrivesAt)
    {
        // 1. Open gate: passes cleanly.
        TravellerRig open = new();
        open.Travel.SetOut(RoadTests.Bent, direction, Speed);
        TravelStep done = open.Travel.Advance(100);
        Assert.Equal((Passing.Over, arrivesAt, TravelPhase.Arrived), (done.Outcome, open.Clock.Now, open.Travel.Phase));
        Assert.Equal([$"{gateAt}: passes gate", $"{arrivesAt}: arrived at {open.Travel.Course!.Value.Destination}"], open.Told);

        // 2. Gate shuts at the exact moment due: gate wins, stops at 56 m, waits until open, resumes and arrives.
        TravellerRig shut = new() { ShutsAt = gateAt, OpensAt = gateAt + 50 };
        shut.Travel.SetOut(RoadTests.Bent, direction, Speed);
        TravelStep blocked = shut.Travel.Advance(100);
        Assert.Equal((Passing.Stopped, TravelPhase.Blocked, gateAt, 56d), (blocked.Outcome, shut.Travel.Phase, shut.Clock.Now, shut.Travel.Metres));
        Assert.Equal(new Held(Halt.Gate, "gate"), shut.Travel.Held);

        // Trying to resume while still shut consumes zero time and stays blocked.
        Assert.True(shut.Travel.Resume());
        TravelStep stillShut = shut.Travel.Advance(10);
        Assert.Equal((Passing.Stopped, 0d, TravelPhase.Blocked, gateAt), (stillShut.Outcome, stillShut.Elapsed, shut.Travel.Phase, shut.Clock.Now));

        // Wait until gate opens, then resume.
        shut.Travel.Wait(50);
        TravelStep waited = shut.Travel.Advance(50);
        Assert.Equal((Passing.Over, 50d, TravelPhase.Paused, gateAt + 50, 56d), (waited.Outcome, waited.Elapsed, shut.Travel.Phase, shut.Clock.Now, shut.Travel.Metres));
        Assert.Null(shut.Travel.Held);
        Assert.True(shut.Travel.Resume());
        TravelStep finished = shut.Travel.Advance(100);
        Assert.Equal((Passing.Over, TravelPhase.Arrived, arrivesAt + 50), (finished.Outcome, shut.Travel.Phase, shut.Clock.Now));

        // 3. Gate starts shut and opens at the exact moment traveller reaches 56 m: traveller passes without stopping!
        TravellerRig exactOpen = new(startShut: true) { OpensAt = gateAt };
        exactOpen.Travel.SetOut(RoadTests.Bent, direction, Speed);
        TravelStep passed = exactOpen.Travel.Advance(100);
        Assert.Equal((Passing.Over, TravelPhase.Arrived, arrivesAt), (passed.Outcome, exactOpen.Travel.Phase, exactOpen.Clock.Now));
        Assert.Equal([$"{gateAt}: gate opens", $"{gateAt}: passes gate", $"{arrivesAt}: arrived at {exactOpen.Travel.Course!.Value.Destination}"], exactOpen.Told);
    }

    [Theory]
    [InlineData(RoadDirection.Forward, 40, 80)]
    [InlineData(RoadDirection.Backward, 20, 40)]
    public void Reversing_at_a_shut_gate_returns_without_crossing_it(RoadDirection initial, double gateAt, double backAt)
    {
        TravellerRig rig = new(startShut: true);
        rig.Travel.SetOut(RoadTests.Bent, initial, Speed);
        rig.Travel.Advance(100);
        Assert.Equal((TravelPhase.Blocked, gateAt, 56d), (rig.Travel.Phase, rig.Clock.Now, rig.Travel.Metres));

        // Reverse from blocked state turns away from the shut gate and clears the gate hold.
        rig.Travel.Reverse(resume: true);
        Assert.Null(rig.Travel.Held);
        TravelStep returned = rig.Travel.Advance(100);
        Assert.Equal((Passing.Over, TravelPhase.Arrived, backAt), (returned.Outcome, rig.Travel.Phase, rig.Clock.Now));
        Assert.Equal(initial == RoadDirection.Forward ? 0d : 84d, rig.Travel.Metres);
    }

    [Fact]
    public void Midway_start_halt_wait_reverse_and_resume_preserve_position_and_timing()
    {
        TravellerRig rig = new();
        // Start midway at 28 m going forward (gate is at 56 m -> 20 s ahead).
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, startMetres: 28);
        rig.Travel.Advance(10); // now at 42 m, t = 10
        Assert.Equal((42d, 10d), (Math.Round(rig.Travel.Metres!.Value, 6), rig.Clock.Now));

        rig.Travel.Halt("taking bearings");
        Assert.Equal(TravelPhase.Paused, rig.Travel.Phase);
        Assert.Equal(0d, rig.Travel.Advance(5).Elapsed);

        // Waiting advances world clock only; player stays at 42 m.
        rig.Travel.Wait(15);
        TravelStep waited = rig.Travel.Advance(15);
        Assert.Equal((15d, 25d, 42d, TravelPhase.Paused), (waited.Elapsed, rig.Clock.Now, Math.Round(rig.Travel.Metres!.Value, 6), rig.Travel.Phase));
        Assert.Contains("waiting", rig.Doings);

        // Reverse at 42 m and go back to 0 m (30 s -> arrives at t = 55).
        rig.Travel.Reverse(resume: true);
        Assert.Equal(RoadDirection.Backward, rig.Travel.Course!.Value.Direction);
        TravelStep arrived = rig.Travel.Advance(100);
        Assert.Equal((Passing.Over, TravelPhase.Arrived, 55d, 0d), (arrived.Outcome, rig.Travel.Phase, rig.Clock.Now, rig.Travel.Metres));
    }

    [Fact]
    public void Requests_and_events_due_at_the_same_moment_are_all_honoured_before_stopping()
    {
        // Gate opens at 40, traveller reaches 56 m at 40, wagon reaches 56 m at 40, AND a halt is requested at 40.
        TravellerRig rig = new(startShut: true) { OpensAt = 40 };
        rig.SetOutWagon();
        rig.OnGateOpened = () => rig.Travel.Halt("ordered halt");
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);

        TravelStep step = rig.Travel.Advance(100);
        // Must stop at t = 40 AFTER gate opened, traveller passed gate, and wagon passed gate!
        Assert.Equal((40d, TravelPhase.Paused, 56d), (rig.Clock.Now, rig.Travel.Phase, rig.Travel.Metres));
        Assert.Equal(1, rig.Travel.Course!.Value.Passed);
        Assert.Equal(1, rig.Wagon!.Passed);
        Assert.Contains("40: gate opens", rig.Told);
        Assert.Contains("40: passes gate", rig.Told);
        Assert.Contains("40: wagon passes gate", rig.Told);
        Assert.Equal("ordered halt", rig.Travel.Pending?.Why);
    }

    [Fact]
    public void Long_advance_small_pieces_playback_speeds_and_saves_agree_to_the_last_digit()
    {
        const double pace = 30;
        double speed = Speed / pace;
        double gateAt = 40 * pace, opensAt = 70 * pace, endAt = 90 * pace;

        string baseline = Run("long", pace, speed, gateAt, opensAt, endAt);
        Assert.Equal(baseline, Run("pieces", pace, speed, gateAt, opensAt, endAt));
        Assert.Equal(baseline, Run("playback-1", pace, speed, gateAt, opensAt, endAt));
        Assert.Equal(baseline, Run("playback-8", pace, speed, gateAt, opensAt, endAt));
        Assert.Equal(baseline, Run("saved", pace, speed, gateAt, opensAt, endAt));

        static string Run(string mode, double pace, double speed, double gateAt, double opensAt, double endAt)
        {
            TravellerRig rig = new(pace: pace) { ShutsAt = gateAt, OpensAt = opensAt };
            rig.SetOutWagon(speed);
            rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, speed);
            if (mode == "playback-1") rig.Travel.Playback = 1;
            if (mode == "playback-8") rig.Travel.Playback = 8;

            bool savedMotion = false, savedStop = false;
            int guard = 0;
            while (rig.Travel.Phase != TravelPhase.Arrived)
            {
                Assert.True(++guard < 20_000, $"Did not finish in mode {mode}.");
                if (rig.Travel.Phase == TravelPhase.Blocked)
                {
                    if (mode == "saved" && !savedStop)
                    {
                        savedStop = true;
                        rig = rig.SaveAndLoad();
                        Assert.Equal((TravelPhase.Blocked, new Held(Halt.Gate, "gate")), (rig.Travel.Phase, rig.Travel.Held));
                        Assert.Equal(0d, rig.Travel.Advance(10).Elapsed);
                    }
                    rig.Travel.Wait(opensAt - rig.Clock.Now);
                }
                else if (rig.Travel.Phase == TravelPhase.Paused)
                {
                    rig.Travel.Resume();
                }

                switch (mode)
                {
                    case "long":
                        rig.Travel.Advance(10_000);
                        break;
                    case "pieces":
                        rig.Travel.Advance(0.5 * pace);
                        break;
                    case "playback-1" or "playback-8":
                        rig.Travel.Step(1.0 / 60);
                        break;
                    case "saved":
                        rig.Travel.Advance(5 * pace);
                        if (!savedMotion && rig.Travel.Phase == TravelPhase.Moving && rig.Clock.Now >= 15 * pace)
                        {
                            savedMotion = true;
                            rig = rig.SaveAndLoad();
                        }
                        break;
                }
            }

            Assert.Equal(pace, rig.Clock.Pace);
            Assert.Equal(endAt, rig.Clock.Now);
            Assert.Equal(1, rig.ArrivedCount);
            Assert.Equal(1, rig.WagonArrivedCount);
            return string.Create(CultureInfo.InvariantCulture,
                $"{rig.Clock.Now:R}|{rig.Travel.Metres:R}|{rig.Travel.Where()}|{rig.ArrivedCount}|{rig.WagonArrivedCount}|{string.Join(';', rig.Told)}");
        }
    }

    [Fact]
    public void Failed_landing_and_interrupted_arrival_preserve_progress_hold_time_and_retry_without_double_charge()
    {
        TravellerRig rig = new() { LoadsIn = 3 };
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);
        rig.Travel.Advance(30); // 42 m, t = 30
        Assert.Equal((42d, 30d), (Math.Round(rig.Travel.Metres!.Value, 6), rig.Clock.Now));

        // 1. Fail landing for lack of room.
        rig.AllowRoom = false;
        Assert.Null(rig.Travel.StepDown());
        Assert.True(rig.Travel.IsSteppingDown);
        Assert.True(rig.Travel.HoldsLoading);
        // Time is held during loading.
        Assert.Equal((Passing.Held, 0d), (rig.Travel.Advance(10).Outcome, rig.Travel.Advance(10).Elapsed));
        Assert.False(rig.Clock.Step(1));

        rig.StepCrossings();
        Assert.True(rig.Travel.IsActive);
        Assert.False(rig.Travel.IsSteppingDown);
        Assert.Equal(TripOutcome.NoRoom, rig.Travel.LastLanding?.How);
        Assert.Equal((42d, 30d), (Math.Round(rig.Travel.Metres!.Value, 6), rig.Clock.Now));
        Assert.Equal(RoadTests.Bent.At(42, RoadDirection.Forward), rig.Travel.Where());

        // Reload after failed landing: progress and LastLanding survive.
        rig = rig.SaveAndLoad();
        Assert.True(rig.Travel.IsActive);
        Assert.Equal(TripOutcome.NoRoom, rig.Travel.LastLanding?.How);
        Assert.Equal((42d, 30d), (Math.Round(rig.Travel.Metres!.Value, 6), rig.Clock.Now));

        // 2. Retry landing, interrupt it mid-load with a save/reload, then complete without repeating arrival or charging time.
        rig.AllowRoom = true;
        Assert.Null(rig.Travel.StepDown());
        rig.Crossings.Step(); // 1 of 3 updates loaded
        Assert.True(rig.Travel.IsSteppingDown);
        Assert.True(rig.Travel.HoldsLoading);

        rig = rig.SaveAndLoad();
        Assert.True(rig.Travel.IsActive);
        Assert.True(rig.Travel.IsSteppingDown);
        Assert.True(rig.Travel.HoldsLoading);
        Assert.Equal(RoadTests.Bent.At(42, RoadDirection.Forward), rig.Travel.Where());
        Assert.Equal(30d, rig.Clock.Now);

        // ContinueLanding re-asks Crossings and finishes once loaded.
        rig.Travel.ContinueLanding();
        rig.StepCrossings();
        Assert.False(rig.Travel.IsActive);
        Assert.False(rig.Travel.HoldsPlay);
        Assert.False(rig.Travel.HoldsLoading);
        Assert.Equal((30d, 1), (rig.Clock.Now, rig.SteppedDownCount));
        Assert.Equal(RoadTests.Bent.At(42, RoadDirection.Forward), rig.Roster.Where(rig.Player)!.Value);
    }

    [Fact]
    public void Advancing_between_stops_allocates_no_new_memory()
    {
        // Use a quiet clock (without Hamlet's string-logging CatchUp) to measure RoadTravel + Clock allocation itself.
        TravellerRig rig = new(logPeople: false);
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);
        rig.Travel.Advance(1);
        Assert.Equal(0, Memory.Least(5, () => rig.Travel.Advance(0.01)));
        Assert.Equal(0, Memory.Least(5, () => rig.Travel.Step(0.01)));
        Assert.Equal(0, Memory.Least(5, () => _ = rig.Travel.Where()));
        Assert.Equal(0, Memory.Least(5, () => _ = rig.Travel.NextAt));
    }

    [Fact]
    public void Invalid_travel_requests_are_refused()
    {
        TravellerRig rig = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, 1, startMetres: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, 1, startMetres: 100));
        Assert.Throws<InvalidOperationException>(() => rig.Travel.Advance(1));
        Assert.Throws<InvalidOperationException>(() => rig.Travel.Halt());

        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);
        Assert.Throws<InvalidOperationException>(() => rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Travel.Advance(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Travel.Advance(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Travel.Wait(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Travel.Wait(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Travel.Playback = -1);
    }

    [Fact]
    public void Moving_saves_after_crossing_an_open_gate_restore_and_match_uninterrupted_arrival_in_both_directions()
    {
        // Forward: 56 m gate is open; cross it at t = 40, save in motion at t = 45 (63 m, anchor still 0 m, Passed = 1), reload, finish.
        TravellerRig uninterruptedForward = new();
        uninterruptedForward.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);
        uninterruptedForward.Travel.Advance(100);

        TravellerRig forward = new();
        forward.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);
        forward.Travel.Advance(45);
        Assert.Equal((TravelPhase.Moving, 0d, 1, 63d), (forward.Travel.Phase, forward.Travel.Course!.Value.Metres, forward.Travel.Course.Value.Passed, Math.Round(forward.Travel.Metres!.Value, 6)));
        forward = forward.SaveAndLoad();
        Assert.Equal((TravelPhase.Moving, 0d, 1, 63d), (forward.Travel.Phase, forward.Travel.Course!.Value.Metres, forward.Travel.Course.Value.Passed, Math.Round(forward.Travel.Metres!.Value, 6)));
        forward.Travel.Advance(100);
        Assert.Equal((TravelPhase.Arrived, 84d, uninterruptedForward.Clock.Now, 1),
            (forward.Travel.Phase, forward.Travel.Metres!.Value, forward.Clock.Now, forward.ArrivedCount));

        // Backward: start at 84 m, cross open 56 m gate at t = 20, save in motion at t = 25 (49 m, anchor still 84 m, Passed = 0), reload, finish.
        TravellerRig uninterruptedBackward = new();
        uninterruptedBackward.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);
        uninterruptedBackward.Travel.Advance(100);

        TravellerRig backward = new();
        backward.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);
        backward.Travel.Advance(25);
        Assert.Equal((TravelPhase.Moving, 84d, 0, 49d), (backward.Travel.Phase, backward.Travel.Course!.Value.Metres, backward.Travel.Course.Value.Passed, Math.Round(backward.Travel.Metres!.Value, 6)));
        backward = backward.SaveAndLoad();
        Assert.Equal((TravelPhase.Moving, 84d, 0, 49d), (backward.Travel.Phase, backward.Travel.Course!.Value.Metres, backward.Travel.Course.Value.Passed, Math.Round(backward.Travel.Metres!.Value, 6)));
        backward.Travel.Advance(100);
        Assert.Equal((TravelPhase.Arrived, 0d, uninterruptedBackward.Clock.Now, 1),
            (backward.Travel.Phase, backward.Travel.Metres!.Value, backward.Clock.Now, backward.ArrivedCount));
    }

    [Fact]
    public void Waiting_at_destination_keeps_arrival_across_completion_halt_interruption_reload_and_failed_landing()
    {
        TravellerRig rig = new();
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed);
        rig.Travel.Advance(60);
        Assert.Equal((TravelPhase.Arrived, true, 1), (rig.Travel.Phase, rig.Travel.HasArrived, rig.ArrivedCount));
        Assert.False(rig.Travel.Resume());

        // Bounded wait completes -> returns to Arrived, Resume stays false, Advance fires no second arrival.
        rig.Travel.Wait(1);
        Assert.False(rig.Travel.Resume());
        rig.Travel.Advance(1);
        Assert.Equal((TravelPhase.Arrived, true, 1), (rig.Travel.Phase, rig.Travel.HasArrived, rig.ArrivedCount));
        Assert.False(rig.Travel.Resume());
        Assert.Equal((Passing.Stopped, 0d), (rig.Travel.Advance(1).Outcome, rig.Travel.Advance(1).Elapsed));
        Assert.Equal(1, rig.ArrivedCount);

        // Save mid-wait at destination, reload, interrupt/halt wait -> still Arrived, Resume still false.
        rig.Travel.Wait(10);
        rig.Travel.Advance(3);
        rig = rig.SaveAndLoad();
        Assert.Equal((TravelPhase.Waiting, true, 1), (rig.Travel.Phase, rig.Travel.HasArrived, rig.ArrivedCount));
        Assert.False(rig.Travel.Resume());
        rig.Travel.Halt("done waiting");
        Assert.Equal((TravelPhase.Arrived, true, 1), (rig.Travel.Phase, rig.Travel.HasArrived, rig.ArrivedCount));
        Assert.False(rig.Travel.Resume());

        // Open-ended wait interrupted by external clock interruption -> returns to Arrived.
        rig.Travel.Wait();
        rig.ShutsAt = rig.Clock.Now + 1;
        rig.OpensAt = rig.Clock.Now + 2;
        rig.OnGateOpened = () => rig.Clock.Interrupt("news", "something happened");
        TravelStep interrupted = rig.Travel.Advance(10);
        Assert.Equal((Passing.Stopped, TravelPhase.Arrived, true, 1), (interrupted.Outcome, rig.Travel.Phase, rig.Travel.HasArrived, rig.ArrivedCount));
        Assert.Equal("news", rig.Travel.Pending?.By);
        Assert.False(rig.Travel.Resume());

        // Failed StepDown while waiting at destination returns to Arrived without clearing HasArrived.
        rig.AllowRoom = false;
        rig.Travel.Wait(5);
        Assert.Null(rig.Travel.StepDown());
        rig.StepCrossings();
        Assert.Equal((TravelPhase.Arrived, true, TripOutcome.NoRoom, 1), (rig.Travel.Phase, rig.Travel.HasArrived, rig.Travel.LastLanding?.How, rig.ArrivedCount));
        Assert.False(rig.Travel.Resume());

        // Reversing clears HasArrived so travelling back arrives once at the opposite end (0 m).
        rig.Travel.Reverse(resume: true);
        Assert.False(rig.Travel.HasArrived);
        rig.Travel.Advance(100);
        Assert.Equal((TravelPhase.Arrived, true, 0d, 2), (rig.Travel.Phase, rig.Travel.HasArrived, rig.Travel.Metres!.Value, rig.ArrivedCount));
    }

    [Fact]
    public void Inspector_reports_travel_spot_while_travelling_and_loading_then_placed_body_after_step_down()
    {
        TravellerRig rig = new() { LoadsIn = 2 };
        Inspector inspector = new(rig.Roster, rig.Game.Ledger, who => rig.Game.Ledger.OriginOf(who).Name, at => $"{at:0}s", () => rig.Player, rig.Travel)
        {
            Where = who => who == rig.Player && rig.Travel.IsActive ? rig.Travel.Where() : null,
        };

        // Set out paused backward at 84 m -> inspector structured data and first Where line match Travel.Where(), never BodyStart (2, 0, 2).
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed, paused: true);
        AssertInspectorMatches(inspector, rig.Player, rig.Travel.Where());

        // Still authoritative during loading before placement completes.
        Assert.Null(rig.Travel.StepDown());
        Assert.True(rig.Travel.IsSteppingDown);
        AssertInspectorMatches(inspector, rig.Player, rig.Travel.Where());

        // Once placed, inspector switches cleanly to the placed body (which also matches Travel.Where()).
        rig.StepCrossings();
        Assert.False(rig.Travel.IsActive);
        AssertInspectorMatches(inspector, rig.Player, rig.Travel.Where());

        static void AssertInspectorMatches(Inspector inspector, ActorId player, Spot expected)
        {
            JsonObject data = inspector.Data(player);
            Assert.Equal(expected.Place, (string?)data["place"]);
            JsonArray feet = data["feet"]!.AsArray();
            JsonArray inPlace = data["inPlace"]!.AsArray();
            Assert.Equal(expected.Feet.X, (float)feet[0]!, 3);
            Assert.Equal(expected.Feet.Y, (float)feet[1]!, 3);
            Assert.Equal(expected.Feet.Z, (float)feet[2]!, 3);
            Assert.Equal(expected.Feet.X, (float)inPlace[0]!, 3);
            Assert.Equal(expected.Feet.Y, (float)inPlace[1]!, 3);
            Assert.Equal(expected.Feet.Z, (float)inPlace[2]!, 3);
            Assert.Equal(expected.Yaw * 180 / MathF.PI, (float)data["yawDegrees"]!, 2);
            (About About, string Line) firstWhere = inspector.Of(player).Lines.First(line => line.About == About.Where);
            Assert.Contains($"{expected.Feet.X:0.0} {expected.Feet.Y:0.0} {expected.Feet.Z:0.0}", firstWhere.Line);
            Assert.DoesNotContain("2.0 0.0 2.0", firstWhere.Line);
        }
    }

    private sealed record RigSave(ClockState Clock, LedgerState<Kept, string> Ledger, IReadOnlyList<JourneyState> Journeys, TravelState? Travel, bool Shut, string[] Told, int Arrived, int WagonArrived, int SteppedDown);

    private sealed class TravellerRig : ITravelRules, IJourneyRules, ITimeRules, ICrossingRules
    {
        private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
        private static readonly ActorOrigin PlayerOrigin = ActorOrigin.Named("player");
        private static readonly ActorOrigin DriverOrigin = ActorOrigin.Named("driver");
        private static readonly Spot BodyStart = new("heath", new(2, 0, 2));

        private readonly Atlas atlas = new();
        private readonly Edges edges;
        private readonly PlayTime play = new();
        private bool shut;
        private Spot? landingReady;
        private int landingTicks;

        internal TravellerRig(RigSave? saved = null, double pace = 1, bool startShut = false, bool logPeople = true)
        {
            shut = saved?.Shut ?? startShut;
            Told = [.. saved?.Told ?? []];
            ArrivedCount = saved?.Arrived ?? 0;
            WagonArrivedCount = saved?.WagonArrived ?? 0;
            SteppedDownCount = saved?.SteppedDown ?? 0;

            atlas.Outermost("heath");
            Game = new Hamlet(saved?.Ledger, saved?.Clock.Now ?? 0)
            {
                Kinds = { ["player"] = (10, new Body(Hamlet.Person)), ["driver"] = (10, new Body(Hamlet.Person)) },
                Directs = (who, moment) => Journeys!.Where(who, moment),
                Near = spot => Travel is { IsActive: true } ? landingReady is Spot land && Vector3.Distance(land.Feet, spot.Feet) < 1 : Vector3.Distance(Roster!.Where(Player)!.Value.Feet, spot.Feet) < 20,
            };
            Player = Game.Ledger.Know(PlayerOrigin);
            if (saved is null) Game.Ledger.Note(Player, "keepsake");
            edges = new Edges(atlas, Roster);
            Crossings = new Crossings(Player, atlas, Roster, edges, this);
            Journeys = new Journeys(Game.Ledger, Roster, this);
            Clock = new Clock(this,
            [
                new Steady("people", stretch =>
                {
                    if (!logPeople) return;
                    if (stretch.Doing is string doing) Doings.Add(doing);
                    if (stretch.Doing is null) Roster.Lived(stretch.To);
                    else Roster.Pass(stretch.To);
                }),
                new Due("gate shuts", () => shut || !(ShutsAt >= Clock!.Now) ? null : ShutsAt, _ => shut = true),
                new Due("gate opens", () => shut ? OpensAt : null, _ =>
                {
                    shut = false;
                    Tell("gate opens", Clock!.Now);
                    Journeys.TryAgain("gate");
                    Travel!.TryAgain("gate");
                    OnGateOpened?.Invoke();
                }),
                new Due("travel", () => Travel?.NextAt, at => Travel!.SettleAt(at)),
                new Due("journeys", () => Journeys.NextAt, Journeys.SettleAt),
                new AtAStop("everyone", _ =>
                {
                    if (Travel?.IsActive == true) return;
                    Roster.Place();
                    Journeys.Step(0);
                }),
            ], saved?.Clock ?? new ClockState(0)) { Pace = pace };
            Travel = new RoadTravel(Player, Roster, Clock, Crossings, this, Journeys);
            play.Holds("the way there", () => Travel.HoldsLoading);
            play.Holds("travelling", () => Travel.HoldsPlay);

            if (saved is not null) Journeys.Restore(saved.Journeys, _ => RoadTests.Bent);
            Roster.Send(Player, Whereabouts.At(Game.Ledger.WhereaboutsOf(Player)?.Spot ?? BodyStart));
            Roster.Step(Roster.Now);
            if (saved is not null) Travel.Restore(saved.Travel, _ => RoadTests.Bent);
            if (!Travel.IsActive) Journeys.Step(0);
        }

        internal Hamlet Game { get; }
        internal Roster Roster => Game.Roster;
        internal ActorId Player { get; }
        internal Crossings Crossings { get; }
        internal Journeys Journeys { get; }
        internal Clock Clock { get; }
        internal RoadTravel Travel { get; }
        internal Journey? Wagon => Journeys.TryGet("wagon", out Journey? one) ? one : null;
        internal List<string> Told { get; }
        internal HashSet<string> Doings { get; } = [];
        internal int ArrivedCount { get; private set; }
        internal int WagonArrivedCount { get; private set; }
        internal int WagonCameCount { get; private set; }
        internal int SteppedDownCount { get; private set; }
        internal double? ShutsAt { get; set; }
        internal double? OpensAt { get; set; }
        internal int LoadsIn { get; set; }
        internal bool AllowRoom { get; set; } = true;
        internal Action? OnGateOpened { get; set; }

        internal void SetOutWagon(double speed = Speed) => Journeys.SetOut("wagon", RoadTests.Bent, speed, Game.Ledger.Know(DriverOrigin));

        internal void StepLive(double seconds)
        {
            Journeys.Step(seconds, Clock.Pace);
            Clock.Step(seconds);
            Roster.Step(Clock.Now);
        }

        internal void StepCrossings()
        {
            for (int i = 0; i < 20 && Crossings.UnderWay is not null; i++) Crossings.Step();
            Assert.Null(Crossings.UnderWay);
        }

        internal TravellerRig SaveAndLoad()
        {
            RigSave save = new(Clock.Read(), Game.Ledger.Read(), Journeys.Read(), Travel.Read(), shut, [.. Told], ArrivedCount, WagonArrivedCount, SteppedDownCount);
            string json = JsonSerializer.Serialize(save, Plain);
            TravellerRig loaded = new(JsonSerializer.Deserialize<RigSave>(json, Plain), Clock.Pace)
            {
                ShutsAt = ShutsAt,
                OpensAt = OpensAt,
                LoadsIn = LoadsIn,
                AllowRoom = AllowRoom,
                OnGateOpened = OnGateOpened,
            };
            Assert.Equal(Presence.Awake, loaded.Roster.PresenceOf(loaded.Player));
            Assert.Equal(json, JsonSerializer.Serialize(new RigSave(loaded.Clock.Read(), loaded.Game.Ledger.Read(), loaded.Journeys.Read(), loaded.Travel.Read(), loaded.shut, [.. loaded.Told], loaded.ArrivedCount, loaded.WagonArrivedCount, loaded.SteppedDownCount), Plain));
            return loaded;
        }

        private void Tell(string what, double at) => Told.Add(string.Create(CultureInfo.InvariantCulture, $"{at:R}: {what}"));

        string? ITimeRules.HeldBy => play.HeldBy;

        bool ITravelRules.MayPass(RoadCourse course, Gate gate, double moment)
        {
            if (!shut) Tell($"passes {gate.Name}", moment);
            return !shut;
        }

        void ITravelRules.Blocked(RoadCourse course, Gate gate, double moment) => Tell($"blocked at {gate.Name}", moment);
        void ITravelRules.Arrived(RoadCourse course, double moment) { ArrivedCount++; Tell($"arrived at {course.Destination}", moment); }
        void ITravelRules.SteppedDown(in Spot landed) => SteppedDownCount++;

        bool IJourneyRules.MayPass(Journey journey, Gate gate, double moment)
        {
            if (!shut) Tell($"wagon passes {gate.Name}", moment);
            return !shut;
        }

        Rolled IJourneyRules.Roll(Journey journey, double from, double to) => Rolled.There;
        void IJourneyRules.Came(Journey journey) => WagonCameCount++;
        bool IJourneyRules.StaysInTheWay(Journey journey, string what) => false;
        Takeover? IJourneyRules.TakesOver(Journey journey, double moment) => null;
        void IJourneyRules.Arrived(Journey journey, double moment) { WagonArrivedCount++; Tell("wagon arrived", moment); }
        void IJourneyRules.Ended(Journey journey, in Spot stands, double moment) { }

        string? ICrossingRules.Refuses(Trip trip) => null;

        IGetsReady ICrossingRules.MakeReady(Trip trip)
        {
            landingReady = null;
            landingTicks = 0;
            return new LandingReady(this, trip.To!.Value);
        }

        Spot? ICrossingRules.Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => AllowRoom ? near : null;

        private sealed class LandingReady(TravellerRig rig, Spot to) : IGetsReady
        {
            public Readiness Look()
            {
                if (++rig.landingTicks < rig.LoadsIn) return Readiness.NotYet;
                rig.landingReady = to;
                return Readiness.Ready;
            }

            public void Arrived() => rig.landingReady = null;
            public void LetGo() => rig.landingReady = null;
        }
    }
}
