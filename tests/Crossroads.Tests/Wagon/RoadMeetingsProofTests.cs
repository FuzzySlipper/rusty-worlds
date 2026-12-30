using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace Crossroads.Tests.Wagon;

/// <summary>
/// Crossroads proof for W4a (#13143) on the 84 m bent wagon road through the public API:
/// stepping into a road meeting from map travel (fast and slow ground), robbing 6 of 14 sacks and parting cleanly with 8 arriving
/// once, rolling past at the exact untouched moment, stopping for ten minutes and arriving exactly ten minutes later,
/// occupied approach fallback on the approach side, blocked player or driver (<see cref="Journeys.CouldCome"/>) failing with
/// <see cref="TripOutcome.NoRoom"/> before moving anyone, guard without room coming later, saves at every boundary,
/// no invented second meeting inside the same contact, and committed threats in <see cref="Strikes"/> refusing map travel
/// with exact timing across save/reload.
/// </summary>
public sealed class RoadMeetingsProofTests
{
    private const double Speed = WagonGame.Speed;

    [Fact]
    public void Meet_wagon_take_six_of_fourteen_walk_away_save_reload_return_and_remaining_eight_arrive_once() =>
        WithWagon((engine, world, _, game) =>
        {
            ActorId player = game.Player;
            ActorId driver = game.Of(WagonGame.Driver);
            ActorId guard1 = game.Of(WagonGame.First);
            ActorId guard2 = game.Of(WagonGame.Second);

            game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
            Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));
            Assert.False(game.Way!.InPlay);
            Assert.Single(game.Roster.Here);

            // Advance until contact (40 m vs 44 m at t = 28.572).
            TravelStep contact = game.Travel.Advance(100);
            Assert.Equal((Passing.Stopped, TravelPhase.Paused, MeetingPhase.Offered), (contact.Outcome, game.Travel.Phase, game.Meetings.Phase));
            double contactAt = game.Clock.Now;
            Assert.Equal(contactAt, game.Meetings.Offer!.At, 9);

            // Step down to meet the wagon on the player's approach side.
            Assert.Null(game.Meetings.Meet());
            FinishLanding(game);

            Assert.False(game.Travel.IsActive);
            Assert.Equal(MeetingPhase.None, game.Meetings.Phase);
            Assert.Null(game.Meetings.Read());
            Assert.Equal(contactAt, game.Clock.Now, 9);
            Assert.True(game.Way!.InPlay);

            // Verify sides, roster (4 distinct actors, nobody in two places), and initial cargo ownership.
            Assert.Equal(4, game.Roster.Here.Count);
            Assert.Contains(player, game.Roster.Here);
            Assert.Contains(driver, game.Roster.Here);
            Assert.Contains(guard1, game.Roster.Here);
            Assert.Contains(guard2, game.Roster.Here);
            Assert.Equal("you", SideOf(game, player));
            Assert.Equal("the road", SideOf(game, driver));
            Assert.Equal("the road", SideOf(game, guard1));
            Assert.Equal("the road", SideOf(game, guard2));
            Assert.Equal((14ul, 0ul, "11 beans"), (game.OnTheWagon, game.InTheStore, game.Carries));

            // Halt wagon to inspect & take 6 of 14 sacks.
            game.Journeys.SetSpeed(game.Way!, 0);
            TakeGrain(game, 6);
            Assert.Equal((8ul, 0ul, "11 beans, 6 grain"), (game.OnTheWagon, game.InTheStore, game.Carries));

            // Restore wagon speed, walk away, save and reload on foot.
            game.Journeys.SetSpeed(game.Way!, Speed);
            Spot beside = game.Roster.Where(player)!.Value;
            Vector3 away = new(24f, beside.Feet.Y, beside.Feet.Z);
            game.Step(0.1f, away, -Vector3.UnitZ);

            game = Reload(engine, world.Session, game);
            Assert.False(game.Travel.IsActive);
            Assert.Null(game.Meetings.Read());
            Assert.True(game.Way!.InPlay);
            Assert.Equal(4, game.Roster.Here.Count);
            Assert.Equal((8ul, 0ul, "11 beans, 6 grain"), (game.OnTheWagon, game.InTheStore, game.Carries));

            // Return to map travel away from the wagon (going backward toward 0 m) and let both trips finish:
            // remaining 8 arrive ONCE at the store with no second meeting!
            double wagonMetres = game.Way!.At(game.Clock.Now);
            Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed, startMetres: Math.Max(0, wagonMetres - 6)));
            int offersBefore = game.Happenings.Count(h => h.What == "meeting-offered");
            TravelStep back = game.Travel.Advance(100);
            Assert.Equal((Passing.Over, TravelPhase.Arrived), (back.Outcome, game.Travel.Phase));
            Assert.Equal(offersBefore, game.Happenings.Count(h => h.What == "meeting-offered"));
            Assert.Null(game.Meetings.Offer);

            // Wait for the wagon to finish its remaining stretch to the store (it arrives at ~60.1 s).
            if (game.Way is not null)
            {
                Assert.Null(game.Travel.Wait(20));
                game.Travel.Advance(20);
            }

            // Step down at 0 m, reload, verify remaining 8 arrived once!
            Assert.Null(game.Travel.StepDown());
            FinishLanding(game);
            game = Reload(engine, world.Session, game);
            Assert.Null(game.Way);
            Assert.Equal((0ul, 8ul, "11 beans, 6 grain"), (game.OnTheWagon, game.InTheStore, game.Carries));
            Assert.Single(game.Happenings, h => h.What == "arrived");
        });

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 3)]
    [InlineData(30, 0)]
    [InlineData(30, 3)]
    public void Meet_wagon_while_rolling_stand_beside_it_and_it_arrives_at_the_exact_untouched_moment(double pace, int loadSteps)
    {
        // Baseline: untouched arrival moment at this pace (60 * pace).
        double untouchedArrival = 0;
        WithWagon((_, _, _, baseline) =>
        {
            baseline.Travel.SetOut(baseline.Road, RoadDirection.Backward, Speed / pace, paused: true);
            baseline.Travel.Wait(200 * pace);
            baseline.Travel.Advance(200 * pace);
            Assert.Null(baseline.Way);
            untouchedArrival = baseline.Happenings.Single(h => h.What == "arrived").At;
        }, pace: pace);
        Assert.Equal(60 * pace, untouchedArrival, 6);

        // Meet the rolling wagon, stand beside the road without stopping it, watch it roll past and finish its journey.
        WithWagon((_, _, _, game) =>
        {
            game.LandingLoadsIn = loadSteps;
            game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
            Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed / pace));

            TravelStep hit = game.Travel.Advance(100 * pace);
            Assert.Equal((Passing.Stopped, MeetingPhase.Offered), (hit.Outcome, game.Meetings.Phase));
            MeetingOffer offer = game.Meetings.Offer!;

            // Step down slightly west of the track (X = 26.5 vs track X = 28) on the player's approach side so the wagon can roll right past.
            Spot besideRoad = new(WagonMap.Place, new Vector3(26.5f, 0, offer.PlayerAt.Feet.Z), offer.SuggestedSpot.Yaw);
            Assert.True(game.Meetings.IsOnApproachSide(besideRoad));
            Assert.Null(game.Meetings.Meet(besideRoad));
            FinishLanding(game);

            Assert.False(game.Travel.IsActive);
            Assert.True(game.Way!.InPlay);
            Assert.Null(game.Way.Held);

            // Stand still beside the road while the wagon rolls right past us, leaves view, and arrives at the store!
            Vector3 standing = game.Roster.Where(game.Player)!.Value.Feet;
            Vector3 looking = Vector3.UnitZ;
            int guard = 0;
            while (game.Way is not null && ++guard < 4000)
                game.Step(0.05f, standing, looking);

            Assert.Null(game.Way);
            Happening arrived = Assert.Single(game.Happenings, h => h.What == "arrived");
            Assert.Equal(untouchedArrival, arrived.At, 6);
            Assert.Equal((0ul, 14ul), (game.OnTheWagon, game.InTheStore));
            Assert.DoesNotContain(game.Happenings, h => h.What == "stops");
        }, pace: pace);
    }

    [Fact]
    public void Stop_wagon_for_ten_minutes_and_it_arrives_exactly_ten_minutes_later() =>
        WithWagon((engine, world, _, game) =>
        {
            const double tenMinutes = 600;
            game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
            Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));
            game.Travel.Advance(100);
            Assert.Equal(MeetingPhase.Offered, game.Meetings.Phase);

            // Step down beside the track so we don't also physically block it after releasing it.
            MeetingOffer offer = game.Meetings.Offer!;
            Spot besideRoad = new(WagonMap.Place, new Vector3(26.5f, 0, offer.PlayerAt.Feet.Z), offer.SuggestedSpot.Yaw);
            Assert.Null(game.Meetings.Meet(besideRoad));
            FinishLanding(game);
            Assert.True(game.Way!.InPlay);

            // Stop the wagon for exactly 600 s (10 minutes), saving and reloading halfway through the stop.
            double stopStarted = game.Clock.Now;
            game.Journeys.SetSpeed(game.Way!, 0);
            Vector3 standing = game.Roster.Where(game.Player)!.Value.Feet;

            // Step 300 s in live play (300 x 1 s steps), save & reload, then step the remaining 300 s.
            for (int i = 0; i < 300; i++) game.Step(1f, standing, Vector3.UnitZ);
            Assert.Equal(stopStarted + 300, game.Clock.Now, 6);

            game = Reload(engine, world.Session, game);
            Assert.True(game.Way!.InPlay);
            Assert.Equal(0d, game.Way.Speed);

            for (int i = 0; i < 300; i++) game.Step(1f, standing, Vector3.UnitZ);
            Assert.Equal(stopStarted + tenMinutes, game.Clock.Now, 6);

            // Release the wagon at its normal speed: arrives at 60 + 600 = 660.000 to the last digit!
            game.Journeys.SetSpeed(game.Way!, Speed);
            int guard = 0;
            while (game.Way is not null && ++guard < 2000)
                game.Step(0.05f, standing, Vector3.UnitZ);

            Assert.Null(game.Way);
            Happening arrived = Assert.Single(game.Happenings, h => h.What == "arrived");
            Assert.Equal(60 + tenMinutes, arrived.At, 6);
            Assert.Equal((0ul, 14ul), (game.OnTheWagon, game.InTheStore));
        });

    [Fact]
    public void Saves_at_choice_mid_load_mid_meeting_and_after_parting_preserve_clock_roster_and_no_second_meeting() =>
        WithWagon((engine, world, _, game) =>
        {
            game.LandingLoadsIn = 3;
            game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
            Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));
            game.Travel.Advance(100);
            Assert.Equal(MeetingPhase.Offered, game.Meetings.Phase);
            double contactAt = game.Clock.Now;

            // 1. Save & reload at open offer (choice): zero time lost, offer intact.
            game = Reload(engine, world.Session, game, loadsIn: 3);
            Assert.True(game.Travel.IsActive);
            Assert.Equal(MeetingPhase.Offered, game.Meetings.Phase);
            Assert.Equal(contactAt, game.Clock.Now, 9);
            Assert.Single(game.Roster.Here);

            // 2. Start landing, tick 1 of 3 load steps, save & reload mid-load: HoldsLoading holds world time, finishes cleanly!
            Assert.Null(game.Meetings.Meet());
            Assert.Equal(MeetingPhase.Landing, game.Meetings.Phase);
            game.Meanwhile();
            Assert.Equal(MeetingPhase.Landing, game.Meetings.Phase);
            Assert.True(game.Travel.HoldsLoading);

            game = Reload(engine, world.Session, game, loadsIn: 3);
            Assert.True(game.Travel.IsActive);
            Assert.Equal(MeetingPhase.Landing, game.Meetings.Phase);
            Assert.True(game.Travel.HoldsLoading);
            Assert.Equal(contactAt, game.Clock.Now, 9);
            Assert.Single(game.Roster.Here);

            FinishLanding(game);
            Assert.False(game.Travel.IsActive);
            Assert.Equal(MeetingPhase.None, game.Meetings.Phase);
            Assert.Null(game.Meetings.Read());
            Assert.Equal(contactAt, game.Clock.Now, 9);
            Assert.True(game.Way!.InPlay);
            Assert.Equal(4, game.Roster.Here.Count);

            // 3. Take 6 grain, save & reload mid-meeting on foot: wagon & player intact, no duplicate actors.
            game.Journeys.SetSpeed(game.Way!, 0);
            TakeGrain(game, 6);
            game = Reload(engine, world.Session, game, loadsIn: 3);
            Assert.False(game.Travel.IsActive);
            Assert.Null(game.Meetings.Read());
            Assert.True(game.Way!.InPlay);
            Assert.Equal(4, game.Roster.Here.Count);
            Assert.Equal((8ul, 0ul, "11 beans, 6 grain"), (game.OnTheWagon, game.InTheStore, game.Carries));

            // 4. Part onto map travel right beside the wagon, save & reload right after parting: no second meeting, 8 arrive once!
            game.Journeys.SetSpeed(game.Way!, Speed);
            double here = game.Way!.At(game.Clock.Now);
            Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed, startMetres: Math.Max(0, here - 0.5)));
            game = Reload(engine, world.Session, game, loadsIn: 3);
            Assert.True(game.Travel.IsActive);
            Assert.True(game.Ranges.IsInRange(WagonGame.WagonMeetingWatch));
            Assert.Null(game.Meetings.Offer);

            int offersBefore = game.Happenings.Count(h => h.What == "meeting-offered");
            game.Travel.Advance(100);
            Assert.Equal(TravelPhase.Arrived, game.Travel.Phase);
            Assert.Equal(offersBefore, game.Happenings.Count(h => h.What == "meeting-offered"));
            if (game.Way is not null)
            {
                Assert.Null(game.Travel.Wait(20));
                game.Travel.Advance(20);
            }
            Assert.Null(game.Way);
            Assert.Equal((0ul, 8ul, "11 beans, 6 grain"), (game.OnTheWagon, game.InTheStore, game.Carries));
            Assert.Single(game.Happenings, h => h.What == "arrived");
        });

    [Fact]
    public void Occupied_approach_falls_back_on_approach_side_and_blocked_player_driver_or_guard_follow_room_contract()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // First find the exact contact spots on the clear 84 m road (driver at 40 m = (28, -12), player at 44 m = (28, -16)).
            Spot expectedPlayerAt = default, expectedDriverAt = default;
            using (BoxWorld probeWorld = new(engine, WagonMap.Boxes))
            {
                WagonGame probe = NewGame(engine, probeWorld.Session);
                probe.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
                probe.Travel.SetOut(probe.Road, RoadDirection.Backward, Speed);
                probe.Travel.Advance(100);
                expectedPlayerAt = probe.Meetings.Offer!.PlayerAt;
                expectedDriverAt = probe.Meetings.Offer!.OtherAt;
            }

            // A. Occupied approach spot (a narrow stone post centered right on player's SuggestedSpot):
            // ClearSpots falls back to a clear spot strictly on the player's approach side (Z < driver.Z, never warped south past driver!).
            Box post = new(expectedPlayerAt.Feet with { Y = 0.75f }, new Vector3(0.45f, 1.5f, 0.45f), WagonMap.Stone);
            using (BoxWorld pillarWorld = new(engine, [.. WagonMap.Boxes, post]))
            {
                WagonGame game = NewGame(engine, pillarWorld.Session);
                game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
                game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed);
                game.Travel.Advance(100);
                MeetingOffer offer = game.Meetings.Offer!;

                Assert.Null(game.Meetings.Meet());
                FinishLanding(game);

                Assert.False(game.Travel.IsActive, $"Pillar landing failed: {game.Meetings.LastFailure} / {game.Travel.LastLanding}");
                Assert.True(game.Way!.InPlay);
                Spot landed = game.Roster.Where(game.Player)!.Value;
                Assert.True(Vector3.Distance(landed.Feet with { Y = 0 }, offer.PlayerAt.Feet with { Y = 0 }) >= 0.4f);
                // Strictly on the player's north approach side of the driver (Z < driver.Z = -12).
                Assert.True(landed.Feet.Z < expectedDriverAt.Feet.Z, $"Player landed at {landed.Feet}, expected approach side Z < {expectedDriverAt.Feet.Z}.");
            }

            // B. Wide boulder covering player's entire approach search ring -> NoRoom(Who: Player), paused trip stays, retry on clear succeeds!
            Box playerBlock = new(expectedPlayerAt.Feet with { Y = 0.75f }, new Vector3(5f, 1.5f, 5f), WagonMap.Stone);
            using (BoxWorld blockedPlayerWorld = new(engine, [.. WagonMap.Boxes, playerBlock]))
            using (BoxWorld clearWorld = new(engine, WagonMap.Boxes))
            {
                WagonGame game = NewGame(engine, blockedPlayerWorld.Session, loadsIn: 2);
                game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
                game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed);
                game.Travel.Advance(100);
                double contactAt = game.Clock.Now;

                Assert.Null(game.Meetings.Meet());
                FinishLanding(game);
                Assert.True(game.Travel.IsActive);
                Assert.Equal(MeetingPhase.Offered, game.Meetings.Phase);
                Assert.Equal(TripOutcome.NoRoom, game.Meetings.LastFailure?.How);
                Assert.Equal(game.Player, game.Meetings.LastFailure?.Who);
                Assert.Equal(contactAt, game.Clock.Now, 9);
                Assert.False(game.Way!.InPlay);
                Assert.Single(game.Roster.Here);

                // Reload into clear road and retry -> succeeds!
                game = Reload(engine, clearWorld.Session, game, loadsIn: 2);
                Assert.Null(game.Meetings.Meet());
                FinishLanding(game);
                Assert.False(game.Travel.IsActive);
                Assert.True(game.Way!.InPlay);
                Assert.Equal(contactAt, game.Clock.Now, 9);
            }

            // C. Boulder covering ONLY the driver's spot (player spot 4 m away is clear!) -> Journeys.CouldCome returns false
            // -> Crossings fails with NoRoom(Who: driver), NOBODY moves, paused trip & offer stay -> clear road retry succeeds!
            Box driverBlock = new(expectedDriverAt.Feet with { Y = 0.75f }, new Vector3(1.5f, 1.5f, 1.5f), WagonMap.Stone);
            using (BoxWorld blockedDriverWorld = new(engine, [.. WagonMap.Boxes, driverBlock]))
            using (BoxWorld clearWorld = new(engine, WagonMap.Boxes))
            {
                WagonGame game = NewGame(engine, blockedDriverWorld.Session, loadsIn: 2);
                ActorId driver = game.Of(WagonGame.Driver);
                Spot abandoned = game.Roster.Where(game.Player)!.Value;

                game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
                game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed);
                game.Travel.Advance(100);
                double contactAt = game.Clock.Now;

                Assert.Null(game.Meetings.Meet());
                FinishLanding(game);
                Assert.True(game.Travel.IsActive);
                Assert.Equal(MeetingPhase.Offered, game.Meetings.Phase);
                Assert.Equal(TripOutcome.NoRoom, game.Meetings.LastFailure?.How);
                Assert.Equal(driver, game.Meetings.LastFailure?.Who);
                Assert.Equal(contactAt, game.Clock.Now, 9);
                Assert.Equal(abandoned, game.Roster.Where(game.Player)!.Value);
                Assert.False(game.Way!.InPlay);
                Assert.Single(game.Roster.Here);

                // Reload into clear road and retry -> both player and wagon arrive!
                game = Reload(engine, clearWorld.Session, game, loadsIn: 2);
                Assert.Null(game.Meetings.Meet());
                FinishLanding(game);
                Assert.False(game.Travel.IsActive);
                Assert.True(game.Way!.InPlay);
                Assert.Equal(4, game.Roster.Here.Count);
                Assert.Equal(contactAt, game.Clock.Now, 9);
            }

            // D. Obstacle covering ONLY guard-2's march spot (4.8 m behind driver, around Z = -7.2):
            // meeting STILL succeeds; guard-2 waits out of view and comes once the wagon rolls clear!
            Vector3 guard2Spot = expectedDriverAt.Feet + new Vector3(0, 0, WagonGame.FirstGuard + WagonGame.NextGuard);
            Box guard2Block = new(guard2Spot with { Y = 0.75f }, new Vector3(2.2f, 1.5f, 2.2f), WagonMap.Stone);
            using (BoxWorld blockedGuardWorld = new(engine, [.. WagonMap.Boxes, guard2Block]))
            {
                WagonGame game = NewGame(engine, blockedGuardWorld.Session);
                ActorId guard2 = game.Of(WagonGame.Second);
                game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
                game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed);
                game.Travel.Advance(100);

                Spot besideRoad = new(WagonMap.Place, new Vector3(26.5f, 0, expectedPlayerAt.Feet.Z), game.Meetings.Offer!.SuggestedSpot.Yaw);
                Assert.Null(game.Meetings.Meet(besideRoad));
                FinishLanding(game);

                Assert.False(game.Travel.IsActive);
                Assert.True(game.Way!.InPlay);
                Assert.Equal(Presence.Awake, game.Roster.PresenceOf(game.Of(WagonGame.Driver)));
                Assert.Equal(Presence.Away, game.Roster.PresenceOf(guard2));

                // Step play so the wagon rolls north past the block -> guard-2 joins in play once room opens!
                Vector3 standing = game.Roster.Where(game.Player)!.Value.Feet;
                for (int i = 0; i < 80 && game.Roster.PresenceOf(guard2) != Presence.Awake; i++)
                    game.Step(0.1f, standing, Vector3.UnitZ);
                Assert.Equal(Presence.Awake, game.Roster.PresenceOf(guard2));
            }
        });
    }

    [Fact]
    public void Committed_blow_or_flying_shot_cannot_be_bypassed_by_map_travel_and_preserves_timing_across_reload()
    {
        // Case 1: Flying arrow in Strikes blocks SetOut, survives reload with identical impact timing, then allows SetOut once over.
        double baselineArrowHitAt = RunArrowScenario(withReload: false);
        double reloadedArrowHitAt = RunArrowScenario(withReload: true);
        Assert.Equal(baselineArrowHitAt, reloadedArrowHitAt, 6);

        // Case 2: Swung sword blow in Strikes blocks SetOut, survives reload with identical impact timing, then allows SetOut once over.
        double baselineBlowHitAt = RunBlowScenario(withReload: false);
        double reloadedBlowHitAt = RunBlowScenario(withReload: true);
        Assert.Equal(baselineBlowHitAt, reloadedBlowHitAt, 6);

        static double RunArrowScenario(bool withReload)
        {
            double hitAt = 0;
            WithWagon((engine, world, _, game) =>
            {
                game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
                Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));
                game.Travel.Advance(100);

                // Step down 12 m north of the driver so the arrow flies ~0.46 s in the air.
                Spot playerStand = new(WagonMap.Place, new Vector3(28f, 0, -24f), MathF.PI);
                Assert.Null(game.Meetings.Meet(playerStand));
                FinishLanding(game);
                game.Journeys.SetSpeed(game.Way!, 0);

                ActorId driver = game.Of(WagonGame.Driver);
                Vector3 feet = game.Roster.Where(game.Player)!.Value.Feet;
                Assert.True(game.Strikes.Begin(driver, "shoot", at: game.Player));

                // Step past bow wind-up (0.4 s) into mid-flight (0.5 s total; arrow flies ~16 m at 26 m/s -> ~0.6 s flight).
                for (int i = 0; i < 10; i++) game.Step(0.05f, feet, Vector3.UnitZ);
                Assert.Equal(1, game.Strikes.Shots.Length);

                // Requesting map travel while arrow is in flight MUST be refused without leaving live play!
                string? refused = game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed);
                Assert.NotNull(refused);
                Assert.Contains("arrow", refused, StringComparison.OrdinalIgnoreCase);
                Assert.False(game.Travel.IsActive);
                Assert.True(game.Way!.InPlay);

                if (withReload)
                {
                    game = Reload(engine, world.Session, game);
                    Assert.Equal(1, game.Strikes.Shots.Length);
                    // Still refused immediately after reload!
                    Assert.NotNull(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));
                    Assert.False(game.Travel.IsActive);
                }

                // Step until the arrow hits the player and clears.
                int guard = 0;
                while (game.Strikes.Shots.Length > 0 && ++guard < 200)
                    game.Step(0.02f, feet, Vector3.UnitZ);

                Assert.Equal(0, game.Strikes.Shots.Length);
                Happening hit = Assert.Single(game.Happenings, h => h.What == "hit" && h.Who == "player");
                hitAt = hit.At;

                // Once the shooter finishes recovery and no shots fly, SetOut succeeds!
                for (int i = 0; i < 40; i++) game.Step(0.05f, feet, Vector3.UnitZ);
                Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));
                Assert.True(game.Travel.IsActive);
            });
            return hitAt;
        }

        static double RunBlowScenario(bool withReload)
        {
            double hitAt = 0;
            WithWagon((engine, world, _, game) =>
            {
                game.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
                Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));
                game.Travel.Advance(100);
                Assert.Null(game.Meetings.Meet());
                FinishLanding(game);
                game.Journeys.SetSpeed(game.Way!, 0);

                // Stand within Sword.Reach (1.6 m) of the driver so the driver's swing hits the player.
                ActorId driver = game.Of(WagonGame.Driver);
                Vector3 driverFeet = game.Roster.Where(driver)!.Value.Feet;
                Vector3 close = driverFeet + new Vector3(0, 0, -1.1f);
                game.Step(0.02f, close, Vector3.UnitZ);

                Assert.True(game.Strikes.Begin(driver, "strike", at: game.Player));
                // Step 0.14 s into the 0.25 s sword wind-up (blow is committed/under way, 0.11 s before impact).
                for (int i = 0; i < 7; i++) game.Step(0.02f, close, Vector3.UnitZ);

                string? refused = game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed);
                Assert.NotNull(refused);
                Assert.Contains("blow", refused, StringComparison.OrdinalIgnoreCase);
                Assert.False(game.Travel.IsActive);
                Assert.True(game.Way!.InPlay);

                if (withReload)
                {
                    game = Reload(engine, world.Session, game);
                    // Blow under way survives reload and STILL refuses map travel!
                    Assert.NotNull(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));
                    Assert.False(game.Travel.IsActive);
                }

                int guard = 0;
                while (!game.Happenings.Any(h => h.What == "hit" && h.Who == "player") && ++guard < 100)
                    game.Step(0.02f, close, Vector3.UnitZ);

                Happening hit = Assert.Single(game.Happenings, h => h.What == "hit" && h.Who == "player");
                hitAt = hit.At;

                // Wait for swing recovery to finish, then SetOut is allowed.
                for (int i = 0; i < 40; i++) game.Step(0.05f, close, Vector3.UnitZ);
                Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));
                Assert.True(game.Travel.IsActive);
            });
            return hitAt;
        }
    }

    [Fact]
    public void Ambush_MeetNow_lands_at_exact_contact_and_refuses_pass_step_down_or_going_on_until_resolved()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Spot expectedDriverAt = default;
            using (BoxWorld probeWorld = new(engine, WagonMap.Boxes))
            {
                WagonGame probe = NewGame(engine, probeWorld.Session);
                probe.ConfigureMeetings(MeetingDecisionKind.Offer, range: 4, enabled: true);
                probe.Travel.SetOut(probe.Road, RoadDirection.Backward, Speed);
                probe.Travel.Advance(100);
                expectedDriverAt = probe.Meetings.Offer!.OtherAt;
            }

            // Blocked driver during a MeetNow ambush: landing fails with NoRoom(driver), forced offer stays open,
            // and neither Pass(), ordinary Travel.StepDown(), nor Resume/Reverse/Wait can escape it!
            Box driverBlock = new(expectedDriverAt.Feet with { Y = 0.75f }, new Vector3(1.5f, 1.5f, 1.5f), WagonMap.Stone);
            using BoxWorld blockedDriverWorld = new(engine, [.. WagonMap.Boxes, driverBlock]);
            using BoxWorld clearWorld = new(engine, WagonMap.Boxes);

            WagonGame game = NewGame(engine, blockedDriverWorld.Session, loadsIn: 2);
            ActorId driver = game.Of(WagonGame.Driver);
            Spot abandoned = game.Roster.Where(game.Player)!.Value;
            game.ConfigureMeetings(MeetingDecisionKind.MeetNow, range: 4, enabled: true);
            Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed));

            TravelStep step = game.Travel.Advance(100);
            Assert.Equal((Passing.Stopped, MeetingPhase.Landing), (step.Outcome, game.Meetings.Phase));
            Assert.True(game.Meetings.Offer!.Forced);
            Assert.True(game.Travel.HoldsLoading);
            double contactAt = game.Clock.Now;

            FinishLanding(game);
            Assert.True(game.Travel.IsActive);
            Assert.Equal(MeetingPhase.Offered, game.Meetings.Phase);
            Assert.Equal(TripOutcome.NoRoom, game.Meetings.LastFailure?.How);
            Assert.Equal(driver, game.Meetings.LastFailure?.Who);

            // Pass(), ordinary StepDown(), Resume(), Reverse(), and Wait() are all refused while forced ambush is open!
            Assert.False(game.Meetings.Pass());
            Assert.NotNull(game.Travel.StepDown());
            Assert.False(game.Travel.IsSteppingDown);
            Assert.False(game.Travel.Resume(out string? resumeRefused));
            Assert.NotNull(resumeRefused);
            Assert.NotNull(game.Travel.Reverse(resume: true));
            Assert.NotNull(game.Travel.Wait(5));
            Assert.Equal(MeetingPhase.Offered, game.Meetings.Phase);
            Assert.Equal(abandoned, game.Roster.Where(game.Player)!.Value);
            Assert.False(game.Way!.InPlay);
            Assert.Equal(contactAt, game.Clock.Now, 9);

            // Reload into clear road and retry Meet(): both player and wagon arrive cleanly at exact contact moment.
            game = Reload(engine, clearWorld.Session, game, loadsIn: 2);
            Assert.True(game.Meetings.Offer!.Forced);
            Assert.Null(game.Meetings.Meet());
            FinishLanding(game);
            Assert.False(game.Travel.IsActive);
            Assert.Equal(MeetingPhase.None, game.Meetings.Phase);
            Assert.True(game.Way!.InPlay);
            Assert.Equal(4, game.Roster.Here.Count);
            Assert.Equal(contactAt, game.Clock.Now, 9);
        });
    }

    [Fact]
    public void Typed_wait_before_first_advance_preserves_newly_due_offer_and_second_wait_passes_it() =>
        Crossroads.Tests.Scenes.Loaded.Play("wagon", stage =>
        {
            WagonScene scene = (WagonScene)stage.Scene;
            Assert.Null(stage.Ask(new("meeting", "watch")));
            Assert.Null(stage.Ask(new("travel", "forward", 1)));

            // Calling travel wait 10 right after SetOut at 1 m (within 4 m of wagon at 0 m) settles the newly due offer
            // at t = 0 without silently dismissing it or advancing 10 seconds!
            Assert.Null(stage.Ask(new("travel", "wait", 10)));
            Assert.Equal(0d, scene.Game.Clock.Now, 9);
            Assert.Equal(TravelPhase.Paused, scene.Game.Travel.Phase);
            Assert.Equal(MeetingPhase.Offered, scene.Game.Meetings.Phase);
            Assert.Contains("You meet the wagon", scene.CameOf("travel") ?? "", StringComparison.Ordinal);

            // Issuing travel wait 10 again while the optional offer is already visible counts as a pass and advances 10 seconds.
            Assert.Null(stage.Ask(new("travel", "wait", 10)));
            Assert.Equal(10d, scene.Game.Clock.Now, 6);
            Assert.Equal(MeetingPhase.None, scene.Game.Meetings.Phase);
            Assert.Null(scene.Game.Meetings.Offer);
        });

    private static string SideOf(WagonGame game, ActorId who)
    {
        Assert.True(game.Roster.TryGet(who, out Actor? actor));
        return actor.Get<Side>().Name;
    }

    private static void TakeGrain(WagonGame game, ulong many)
    {
        Vector3 beside = game.Things.WhereIs(WagonMap.Wagon)!.Value.Feet + new Vector3(-1.2f, 0, 0);
        game.Step(.001f, beside, Vector3.UnitX);
        Assert.True(game.Contents.TryGet(WagonMap.Wagon, out HoldsThings? its));
        Assert.Null(game.Uses.Begin(game.Player, WagonMap.Wagon, "take", new Portion(its.Lots.First(lot => lot.Item == WagonGoods.Grain.Id), many)));
    }

    private static void FinishLanding(WagonGame game)
    {
        for (int i = 0; i < 20 && (game.Travel.IsSteppingDown || game.Crossings.UnderWay is not null); i++)
            game.Meanwhile();
        Assert.False(game.Travel.IsSteppingDown);
        Assert.Null(game.Crossings.UnderWay);
    }

    private static WagonGame NewGame(IEngineContext engine, SpatialSession session, double pace = 1, int? loadsIn = null)
    {
        PlayTime play = new();
        WagonGame game = new(engine, session, play, pace: pace) { LandingLoadsIn = loadsIn };
        play.Holds("ground that is loading", () => game.WaitsForGround || game.Travel.HoldsLoading);
        play.Holds("travelling", () => game.Travel.HoldsPlay);
        return game;
    }

    private static void WithWagon(Action<IEngineContext, BoxWorld, PlayTime, WagonGame> test, double pace = 1, GateTimes gate = default)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, WagonMap.Boxes);
            PlayTime play = new();
            WagonGame game = new(engine, world.Session, play, pace: pace, gate: gate);
            play.Holds("ground that is loading", () => game.WaitsForGround || game.Travel.HoldsLoading);
            play.Holds("travelling", () => game.Travel.HoldsPlay);
            test(engine, world, play, game);
        });
    }

    private static WagonGame Reload(IEngineContext engine, SpatialSession session, WagonGame game, double pace = 1, int? loadsIn = null)
    {
        string json = JsonSerializer.Serialize(game.Save(), AsJson.Whole);
        PlayTime nextPlay = new();
        WagonGame loaded = new(engine, session, nextPlay, JsonSerializer.Deserialize<WagonSave>(json, AsJson.Whole), pace: pace) { LandingLoadsIn = loadsIn };
        nextPlay.Holds("ground that is loading", () => loaded.WaitsForGround || loaded.Travel.HoldsLoading);
        nextPlay.Holds("travelling", () => loaded.Travel.HoldsPlay);
        return loaded;
    }
}
