using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace Crossroads.Tests.Wagon;

/// <summary>
/// Crossroads proof for player map travel (#13137) on the 84 m bent wagon road through the public API:
/// both directions, halt/wait/reverse/step-down midway, gate timing, abandoned body silence,
/// failed landing reload and retry, and equivalence across advance sizes, playback speeds and saves.
/// </summary>
public sealed class RoadTravelProofTests
{
    private const double Speed = WagonGame.Speed;

    [Fact]
    public void Set_out_both_ways_stop_wait_reverse_and_step_down_midway() => WithWagon((engine, world, play, game) =>
    {
        // Take 6 grain on foot first so belongings stay with the single player across travel and step-down.
        TakeGrain(game, 6);
        Assert.Equal("11 beans, 6 grain", game.Carries);
        ActorId player = game.Player;

        // Forward from 0 m, advance 20 s (to 28 m), halt, wait 10 s (world advances only), reverse and go 10 s (to 14 m), step down midway.
        game.Travel.SetOut(game.Road, RoadDirection.Forward, Speed);
        Assert.True(game.Travel.IsActive);
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(player));
        Assert.Single(game.Roster.Here);

        double startClock = game.Clock.Now;
        TravelStep moved = game.Travel.Advance(20);
        Assert.Equal((20d, 28d), (Math.Round(moved.Elapsed, 6), Math.Round(game.Travel.Metres!.Value, 6)));

        game.Travel.Halt("taking bearings");
        Assert.Equal(TravelPhase.Paused, game.Travel.Phase);
        Assert.Equal(0d, game.Travel.Advance(15).Elapsed);
        Assert.Equal(startClock + 20, game.Clock.Now, 6);

        game.Travel.Wait(10);
        TravelStep waited = game.Travel.Advance(10);
        Assert.Equal((10d, 28d, Math.Round(startClock + 30, 6)), (Math.Round(waited.Elapsed, 6), Math.Round(game.Travel.Metres!.Value, 6), Math.Round(game.Clock.Now, 6)));

        game.Travel.Reverse(resume: true);
        Assert.Equal(RoadDirection.Backward, game.Travel.Course!.Value.Direction);
        game.Travel.Advance(10);
        Assert.Equal(14d, game.Travel.Metres!.Value, 6);
        Assert.Equal(new Vector3(14, -.15f, 0), game.PlayerSpot.Feet);

        Assert.Null(game.Travel.StepDown());
        FinishLanding(game);
        Assert.False(game.Travel.IsActive);
        Assert.Equal(player, game.Player);
        Assert.Equal("11 beans, 6 grain", game.Carries);
        Assert.Equal(14f, game.Roster.Where(player)!.Value.Feet.X, .1f);
        Assert.Equal(0f, game.Roster.Where(player)!.Value.Feet.Z, .1f);

        // Now set out backward from the far end (84 m) to 0 m and step down at 0 m.
        double backStart = game.Clock.Now;
        game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed);
        TravelStep arrived = game.Travel.Advance(100);
        Assert.Equal((Passing.Over, TravelPhase.Arrived, 0d, Math.Round(backStart + 60, 6)), (arrived.Outcome, game.Travel.Phase, game.Travel.Metres, Math.Round(game.Clock.Now, 6)));
        Assert.Null(game.Travel.StepDown());
        FinishLanding(game);
        Assert.False(game.Travel.IsActive);
        Assert.Equal("11 beans, 6 grain", game.Carries);
        Assert.True(Vector3.Distance(new(0, .02f, 0), game.Roster.Where(player)!.Value.Feet) < .2f);
    });

    [Theory]
    [InlineData(RoadDirection.Forward, 40, 60)]
    [InlineData(RoadDirection.Backward, 20, 60)]
    public void At_the_56_m_gate_try_open_shut_and_opening_exactly_when_due(RoadDirection direction, double gateAt, double arrivesAt)
    {
        // 1. Open gate: passes cleanly at gateAt and arrives at arrivesAt.
        WithWagon((_, _, _, game) =>
        {
            game.Travel.SetOut(game.Road, direction, Speed);
            TravelStep step = game.Travel.Advance(100);
            Assert.Equal((Passing.Over, TravelPhase.Arrived, arrivesAt), (step.Outcome, game.Travel.Phase, Math.Round(game.Clock.Now, 6)));
            Assert.DoesNotContain(game.Happenings, one => one.What == "travel-blocked");
            Assert.Single(game.Happenings, one => one.What == "travel-arrived");
        });

        // 2. Gate shuts right when due: traveller stops at 56 m, waits until it opens, resumes and arrives.
        WithWagon((_, _, _, game) =>
        {
            game.Travel.SetOut(game.Road, direction, Speed);
            TravelStep blocked = game.Travel.Advance(100);
            Assert.Equal((Passing.Stopped, TravelPhase.Blocked, gateAt, 56d), (blocked.Outcome, game.Travel.Phase, Math.Round(game.Clock.Now, 6), Math.Round(game.Travel.Metres!.Value, 6)));
            Assert.Equal(new Held(Halt.Gate, WagonMap.Gate), game.Travel.Held);

            game.Travel.Wait(50);
            game.Travel.Advance(50);
            Assert.Equal((TravelPhase.Paused, gateAt + 50, 56d), (game.Travel.Phase, Math.Round(game.Clock.Now, 6), Math.Round(game.Travel.Metres!.Value, 6)));
            Assert.Null(game.Travel.Held);
            Assert.True(game.Travel.Resume());
            TravelStep done = game.Travel.Advance(100);
            Assert.Equal((Passing.Over, TravelPhase.Arrived, arrivesAt + 50), (done.Outcome, game.Travel.Phase, Math.Round(game.Clock.Now, 6)));
        }, gate: new GateTimes(Shuts: gateAt, Opens: gateAt + 50));

        // 3. Gate starts shut and opens at the exact moment due: traveller passes at gateAt without stopping.
        WithWagon((_, _, _, game) =>
        {
            game.Travel.SetOut(game.Road, direction, Speed);
            TravelStep done = game.Travel.Advance(100);
            Assert.Equal((Passing.Over, TravelPhase.Arrived, arrivesAt), (done.Outcome, game.Travel.Phase, Math.Round(game.Clock.Now, 6)));
            Assert.DoesNotContain(game.Happenings, one => one.What == "travel-blocked");
            Assert.Single(game.Happenings, one => one.What == "travel-arrived");
        }, gate: new GateTimes(Shut: true, Opens: gateAt));
    }

    [Fact]
    public void Wagon_passing_the_abandoned_body_while_player_is_elsewhere_has_no_arrival_or_sighting_there()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, WagonMap.Boxes);
            PlayTime play = new();
            WagonGame game = new(engine, world.Session, play);
            play.Holds("ground that is loading", () => game.WaitsForGround || game.Travel.HoldsLoading);
            play.Holds("travelling", () => game.Travel.HoldsPlay);

            // Initially player stands at PlayerStart = (3, 0, 4.5) and wagon is in play right beside them.
            Assert.True(game.Way!.InPlay);
            Assert.Equal(4, game.Roster.Here.Count);
            Assert.True(game.Things.TryGet(WagonMap.Wagon, out Usable _));

            // Set out paused at the far end (84 m) going backward, leaving the old body at (3, 0, 4.5).
            game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed, paused: true);
            Assert.False(game.Way.InPlay);
            Assert.Single(game.Roster.Here);
            Assert.Equal(game.Player, Assert.Single(game.Roster.Here));
            Assert.False(game.Things.TryGet(WagonMap.Wagon, out Usable _));

            // Wait at 84 m while the wagon rolls straight past the abandoned body (0..28 m, t = 0..20).
            game.Travel.Wait(20);
            for (int i = 0; i < 20; i++)
            {
                game.Travel.Advance(1);
                Assert.False(game.Way!.InPlay, $"Wagon came into play at t={game.Clock.Now} beside the abandoned body.");
                Assert.Single(game.Roster.Here);
                Assert.False(game.Things.TryGet(WagonMap.Wagon, out Usable _));
                Assert.False(game.SeesWagon(), $"Wagon was sighted at t={game.Clock.Now} while passing the abandoned body.");
                if (i == 2)
                {
                    // Reload while wagon is at 4.2 m — directly beside the abandoned body at (3, 0, 4.5).
                    string saved = JsonSerializer.Serialize(game.Save(), AsJson.Whole);
                    PlayTime nextPlay = new();
                    game = new WagonGame(engine, world.Session, nextPlay, JsonSerializer.Deserialize<WagonSave>(saved, AsJson.Whole));
                    nextPlay.Holds("ground that is loading", () => game.WaitsForGround || game.Travel.HoldsLoading);
                    nextPlay.Holds("travelling", () => game.Travel.HoldsPlay);
                    Assert.False(game.Way!.InPlay);
                    Assert.Single(game.Roster.Here);
                    Assert.Equal(game.Player, Assert.Single(game.Roster.Here));
                    Assert.False(game.SeesWagon());
                }
            }
            Assert.Equal(84d, game.Travel.Metres!.Value, 6);
            Assert.Equal(new Vector3(56, -.15f, -28), game.PlayerSpot.Feet);

            // Wait until the wagon actually approaches 84 m (t = 50 -> 70 m, 14 m from the player's real trip position):
            // proximity now reads the player's trip position, while the wagon still stays off live ground until step-down.
            game.Travel.Wait(30);
            game.Travel.Advance(30);
            Assert.True(game.SeesWagon());
            Assert.False(game.Way!.InPlay);
            Assert.Single(game.Roster.Here);
        });
    }

    [Fact]
    public void Failed_landing_for_lack_of_room_reloads_and_retries_without_charging_time_or_repeating_arrival()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // Real physical rockslide blocking the road around 42 m (28, -14), wider than ClearSpots' 1.5 m search ring
            // and 1.5 m tall (higher than StepUp and cutting through Person.Height = 1.75 m so Fits rejects every spot in it).
            Box boulder = new(new Vector3(28, .75f, -14), new Vector3(5, 1.5f, 5), WagonMap.Stone);
            using BoxWorld blockedWorld = new(engine, [.. WagonMap.Boxes, boulder]);
            PlayTime play = new();
            WagonGame game = new(engine, blockedWorld.Session, play) { LandingLoadsIn = 3 };
            play.Holds("ground that is loading", () => game.WaitsForGround || game.Travel.HoldsLoading);
            play.Holds("travelling", () => game.Travel.HoldsPlay);

            // Set out forward, advance midway to 42 m (t = 30), and try stepping down onto the blocked stretch.
            game.Travel.SetOut(game.Road, RoadDirection.Forward, Speed);
            game.Travel.Advance(30);
            Assert.Equal((42d, 30d), (Math.Round(game.Travel.Metres!.Value, 6), Math.Round(game.Clock.Now, 6)));

            Assert.Null(game.Travel.StepDown());
            Assert.True(game.Travel.IsSteppingDown);
            Assert.True(game.Travel.HoldsLoading);
            // World time stays held while ground loads.
            Assert.Equal((Passing.Held, 0d), (game.Travel.Advance(10).Outcome, game.Travel.Advance(10).Elapsed));
            Assert.False(game.Clock.Step(1));

            FinishLanding(game);
            Assert.True(game.Travel.IsActive);
            Assert.False(game.Travel.IsSteppingDown);
            Assert.Equal(TripOutcome.NoRoom, game.Travel.LastLanding?.How);
            Assert.Equal((42d, 30d), (Math.Round(game.Travel.Metres!.Value, 6), Math.Round(game.Clock.Now, 6)));
            Assert.Equal(new Vector3(28, -.15f, -14), game.PlayerSpot.Feet);

            // Reload into the clear road after the failed landing: progress and failed outcome survive, and old body stays quiet.
            using BoxWorld clearWorld = new(engine, WagonMap.Boxes);
            game = Reload(engine, clearWorld.Session, game, loadsIn: 3);
            Assert.True(game.Travel.IsActive);
            Assert.Equal(TripOutcome.NoRoom, game.Travel.LastLanding?.How);
            Assert.Equal((42d, 30d), (Math.Round(game.Travel.Metres!.Value, 6), Math.Round(game.Clock.Now, 6)));
            Assert.Equal(new Vector3(28, -.15f, -14), game.PlayerSpot.Feet);
            Assert.Single(game.Roster.Here);

            // Retry with room clear; interrupt mid-load with a second reload, then finish landing.
            Assert.Null(game.Travel.StepDown());
            game.Meanwhile(); // 1 of 3 updates loaded
            Assert.True(game.Travel.IsSteppingDown);

            game = Reload(engine, clearWorld.Session, game, loadsIn: 3);
            Assert.True(game.Travel.IsActive);
            Assert.True(game.Travel.IsSteppingDown);
            Assert.True(game.Travel.HoldsLoading);
            Assert.Equal(30d, game.Clock.Now, 6);

            FinishLanding(game);
            Assert.False(game.Travel.IsActive);
            Assert.Equal(30d, game.Clock.Now, 6);
            Assert.Equal("11 beans", game.Carries);
            Assert.True(Vector3.Distance(new(28, .02f, -14), game.Roster.Where(game.Player)!.Value.Feet) < .2f);
            Assert.Single(game.Happenings, one => one.What == "travel-stepped-down");
        });
    }

    [Fact]
    public void Long_advance_small_pieces_two_playback_speeds_and_saves_agree_on_position_clock_cargo_and_one_arrival()
    {
        const double pace = 30;
        double speed = Speed / pace;
        double gateAt = 40 * pace, opensAt = 70 * pace;

        string baseline = Run("long", pace, speed, gateAt, opensAt);
        Assert.Equal(baseline, Run("pieces", pace, speed, gateAt, opensAt));
        Assert.Equal(baseline, Run("playback-1", pace, speed, gateAt, opensAt));
        Assert.Equal(baseline, Run("playback-8", pace, speed, gateAt, opensAt));
        Assert.Equal(baseline, Run("saved", pace, speed, gateAt, opensAt));

        static string Run(string mode, double pace, double speed, double gateAt, double opensAt)
        {
            string result = "";
            using EngineTestHost host = EngineTestHost.Create();
            host.Call(engine =>
            {
                using BoxWorld world = new(engine, WagonMap.Boxes);
                PlayTime play = new();
                WagonGame game = new(engine, world.Session, play, pace: pace, gate: new GateTimes(Shuts: gateAt, Opens: opensAt));
                play.Holds("ground that is loading", () => game.WaitsForGround || game.Travel.HoldsLoading);
                play.Holds("travelling", () => game.Travel.HoldsPlay);

                // Take 6 grain before setting out so the wagon carries 8 and the player carries 6.
                TakeGrain(game, 6);
                game.Travel.SetOut(game.Road, RoadDirection.Forward, speed);
                if (mode == "playback-1") game.Travel.Playback = 1;
                if (mode == "playback-8") game.Travel.Playback = 8;

                bool savedMotion = false, savedStop = false;
                int guard = 0;
                while (game.Travel.Phase != TravelPhase.Arrived)
                {
                    Assert.True(++guard < 25_000, $"Did not finish in mode {mode}.");
                    if (game.Travel.Phase == TravelPhase.Blocked)
                    {
                        if (mode == "saved" && !savedStop)
                        {
                            savedStop = true;
                            game = Reload(engine, world.Session, game, pace: pace);
                            Assert.Equal((TravelPhase.Blocked, new Held(Halt.Gate, WagonMap.Gate)), (game.Travel.Phase, game.Travel.Held));
                            Assert.Equal(0d, game.Travel.Advance(10).Elapsed);
                        }
                        game.Travel.Wait(opensAt - game.Clock.Now);
                    }
                    else if (game.Travel.Phase == TravelPhase.Paused)
                    {
                        game.Travel.Resume();
                    }

                    switch (mode)
                    {
                        case "long":
                            game.Travel.Advance(10_000);
                            break;
                        case "pieces":
                            game.Travel.Advance(0.5 * pace);
                            break;
                        case "playback-1" or "playback-8":
                            game.Travel.Step(1.0 / 60);
                            break;
                        case "saved":
                            game.Travel.Advance(5 * pace);
                            if (!savedMotion && game.Travel.Phase == TravelPhase.Moving && game.Clock.Now >= 15 * pace)
                            {
                                savedMotion = true;
                                game = Reload(engine, world.Session, game, pace: pace);
                            }
                            break;
                    }
                }

                // Verify fixed world pace, single player arrival, single wagon arrival, cargo, position, and clean step-down.
                Assert.Equal(pace, game.Clock.Pace);
                Assert.Single(game.Happenings, one => one.What == "travel-arrived");
                Assert.Single(game.Happenings, one => one.What == "arrived");
                Assert.Equal((0ul, 8ul, "11 beans, 6 grain"), (game.OnTheWagon, game.InTheStore, game.Carries));

                double arrivalClock = game.Clock.Now;
                Assert.Null(game.Travel.StepDown());
                FinishLanding(game);
                Assert.False(game.Travel.IsActive);
                Assert.Equal(arrivalClock, game.Clock.Now, 9);
                Assert.Equal((0ul, 8ul, "11 beans, 6 grain"), (game.OnTheWagon, game.InTheStore, game.Carries));

                Spot landed = game.Roster.Where(game.Player)!.Value;
                result = string.Create(CultureInfo.InvariantCulture,
                    $"{Math.Round(game.Clock.Now, 3):R}|{Math.Round(landed.Feet.X, 2):R},{Math.Round(landed.Feet.Z, 2):R}|{game.InTheStore}|{game.OnTheWagon}|{game.Carries}");
            });
            return result;
        }
    }

    [Fact]
    public void Inspector_reports_authoritative_travel_spot_while_travelling_and_loading_then_placed_body_after_step_down()
    {
        WithWagon((_, _, _, game) =>
        {
            game.LandingLoadsIn = 3;
            game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed, paused: true);
            Spot expected = game.Travel.Where();
            Assert.Equal(expected, game.PlayerSpot);
            AssertInspectorAgrees(game, expected, forbidAbandonedBody: true);

            // While step-down ground is loading, the inspector still reports the trip record spot, never the abandoned starting body.
            Assert.Null(game.Travel.StepDown());
            Assert.True(game.Travel.IsSteppingDown);
            game.Meanwhile();
            Assert.True(game.Travel.IsSteppingDown);
            AssertInspectorAgrees(game, expected, forbidAbandonedBody: true);

            // After placement completes, the inspector switches cleanly to the placed body (which also matches Travel.Where()).
            FinishLanding(game);
            Assert.False(game.Travel.IsActive);
            AssertInspectorAgrees(game, game.Travel.Where(), forbidAbandonedBody: false);
            Assert.True(Vector3.Distance(new(56, .02f, -28), game.Roster.Where(game.Player)!.Value.Feet) < .5f);
        });

        static void AssertInspectorAgrees(WagonGame game, Spot expected, bool forbidAbandonedBody)
        {
            JsonObject data = game.Inspector.Data(game.Player);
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

            (About About, string Line) firstWhere = game.Inspector.Of(game.Player).Lines.First(line => line.About == About.Where);
            string expectedPoint = $"{expected.Feet.X:0.0} {expected.Feet.Y:0.0} {expected.Feet.Z:0.0}";
            Assert.Contains(expectedPoint, firstWhere.Line);
            Assert.Contains($"facing {(expected.Yaw * 180 / MathF.PI % 360 + 360) % 360:0}°", firstWhere.Line);
            if (forbidAbandonedBody)
            {
                Assert.DoesNotContain("3.0 0.0 4.5", firstWhere.Line);
                Assert.DoesNotContain(game.Inspector.Of(game.Player).Lines, line => line.Line.Contains("3.0 0.0 4.5", StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public void Moving_saves_after_crossing_open_gate_restore_and_match_uninterrupted_arrival_both_ways()
    {
        WithWagon((engine, world, _, game) =>
        {
            // Forward: cross open 56 m gate at t = 40, save in motion at t = 45 (63 m), reload, finish at t = 60.
            game.Travel.SetOut(game.Road, RoadDirection.Forward, Speed);
            game.Travel.Advance(45);
            Assert.Equal((TravelPhase.Moving, 0d, 1, 63d), (game.Travel.Phase, game.Travel.Course!.Value.Metres, game.Travel.Course.Value.Passed, Math.Round(game.Travel.Metres!.Value, 6)));

            game = Reload(engine, world.Session, game);
            Assert.Equal((TravelPhase.Moving, 0d, 1, 63d), (game.Travel.Phase, game.Travel.Course!.Value.Metres, game.Travel.Course.Value.Passed, Math.Round(game.Travel.Metres!.Value, 6)));
            game.Travel.Advance(100);
            Assert.Equal((TravelPhase.Arrived, 84d, 60d), (game.Travel.Phase, game.Travel.Metres!.Value, Math.Round(game.Clock.Now, 6)));
            Assert.Single(game.Happenings, one => one.What == "travel-arrived");
        });

        WithWagon((engine, world, _, game) =>
        {
            // Backward: start at 84 m, cross open 56 m gate at t = 20, save in motion at t = 25 (49 m), reload, finish at t = 60.
            game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed);
            game.Travel.Advance(25);
            Assert.Equal((TravelPhase.Moving, 84d, 0, 49d), (game.Travel.Phase, game.Travel.Course!.Value.Metres, game.Travel.Course.Value.Passed, Math.Round(game.Travel.Metres!.Value, 6)));

            game = Reload(engine, world.Session, game);
            Assert.Equal((TravelPhase.Moving, 84d, 0, 49d), (game.Travel.Phase, game.Travel.Course!.Value.Metres, game.Travel.Course.Value.Passed, Math.Round(game.Travel.Metres!.Value, 6)));
            game.Travel.Advance(100);
            Assert.Equal((TravelPhase.Arrived, 0d, 60d), (game.Travel.Phase, game.Travel.Metres!.Value, Math.Round(game.Clock.Now, 6)));
            Assert.Single(game.Happenings, one => one.What == "travel-arrived");
        });
    }

    [Fact]
    public void Waiting_at_destination_keeps_arrival_and_refuses_resume_until_reversing_or_stepping_down()
    {
        Loaded.Play("wagon", stage =>
        {
            WagonScene scene = (WagonScene)stage.Scene;
            Assert.Null(stage.Ask(new("travel", "forward")));
            Assert.Null(stage.Ask(new("travel", "go", 60)));
            Assert.Equal(TravelPhase.Arrived, scene.Game.Travel.Phase);
            Assert.Single(scene.Game.Happenings, one => one.What == "travel-arrived");

            // Waiting at destination must not allow Resume to fire Arrived a second time.
            Assert.Null(stage.Ask(new("travel", "wait", 1)));
            Assert.Equal((TravelPhase.Arrived, true), (scene.Game.Travel.Phase, scene.Game.Travel.HasArrived));
            Assert.NotNull(stage.Ask(new("travel", "resume")));
            Assert.Null(stage.Ask(new("travel", "go", 1)));
            Assert.Single(scene.Game.Happenings, one => one.What == "travel-arrived");

            // Reload preserves completed arrival; reversing clears it and stepping down finishes cleanly.
            Assert.Null(stage.Ask(new("reload")));
            scene = (WagonScene)stage.Scene;
            Assert.Equal((TravelPhase.Arrived, true), (scene.Game.Travel.Phase, scene.Game.Travel.HasArrived));
            Assert.NotNull(stage.Ask(new("travel", "resume")));
            Assert.Single(scene.Game.Happenings, one => one.What == "travel-arrived");

            Assert.Null(stage.Ask(new("travel", "step-down")));
            while (stage.Scene.Loads) stage.Meanwhile();
            Assert.False(scene.Game.Travel.IsActive);
            Assert.Single(scene.Game.Happenings, one => one.What == "travel-arrived");
        });
    }

    [Fact]
    public void Map_travel_leaks_zero_live_body_observations_in_wagon_scene()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            PlayTime play = new();
            using Making making = new(engine, play);
            using WagonScene scene = new(making);
            WagonGame game = scene.Game;
            Sight sight = new(scene, scene.Ground);

            // On foot: player has a live resident body and sees road things near their starting spot.
            Spot start = game.Locations.SpotOf(game.Player)!.Value;
            Assert.True(game.Locations.HasLiveBody(game.Player));
            Assert.True(scene.HasLiveBody);
            sight.Look(new Gaze(start.Feet + Vector3.UnitY * 1.6f, -Vector3.UnitZ), game.Clock.Now);
            Assert.True(sight.InView.Length > 0);

            // Set out on map travel: Locations reports Travelling (no live body), Sight sees zero physical entities at the old body.
            Assert.Null(game.Travel.SetOut(game.Road, RoadDirection.Forward, Speed));
            game.Travel.Advance(15);

            Location loc = game.Locations.Of(game.Player);
            Assert.Equal(LocationKind.Travelling, loc.Kind);
            Assert.False(loc.HasLiveBody);
            Assert.False(scene.HasLiveBody);
            Assert.Equal(game.Travel.Where(), loc.Spot);

            List<Thing> emitted = [];
            scene.About(emitted);
            Assert.Empty(emitted);

            sight.Look(new Gaze(start.Feet + Vector3.UnitY * 1.6f, -Vector3.UnitZ), game.Clock.Now);
            Assert.Equal(0, sight.InView.Length);
            Assert.Empty(sight.Known);
            Assert.Null(game.Inspector.Find(Inspector.Nearest));
            Assert.False((bool)game.Inspector.Data(game.Player)["here"]!);

            // Step down back onto live ground: live resident body and observations resume.
            Assert.Null(game.Travel.StepDown());
            FinishLanding(game);
            Assert.True(game.Locations.HasLiveBody(game.Player));
            Assert.True(scene.HasLiveBody);
            Assert.Equal(LocationKind.Resident, game.Locations.Of(game.Player).Kind);
            Assert.True((bool)game.Inspector.Data(game.Player)["here"]!);
        });
    }

    [Theory]
    [InlineData("travel forward")]
    [InlineData("route to-store")]
    public void Starting_wagon_travel_closes_open_search_screen_and_clears_screen_focus(string startCommand)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new Crossroads.Player.PlayerTuning(), "wagon");
            stage.Play.Waits = true;
            WagonScene scene = Assert.IsType<WagonScene>(stage.Scene);

            using AgentSession agent = new(stage, options: new AgentSessionOptions
            {
                Focus = () => stage.Opened is string open ? FocusState.OnScreen(open) : null,
            });

            // 1. Walk to the wagon and open its Search screen (replaying wagon-qwen4 steps 1-2).
            Assert.Equal(RequestOutcome.Completed, agent.Act("go wagon", () => stage.Step(1f / 60f)).Request.Outcome);
            ActionResult searched = agent.Act("search wagon", () => stage.Step(1f / 60f));
            Assert.Equal(RequestOutcome.Completed, searched.Request.Outcome);
            Assert.Equal(InputFocusMode.Screen, searched.Observation.Focus.Mode);
            Assert.Equal(Crossroads.Scenes.Hands.Looking, stage.Opened);
            Assert.True(scene.Game.Search?.IsOpen);

            // 2. Starting road travel must close Search immediately so Screen focus never overlaps travelling.
            ActionResult travelled = agent.Act(startCommand, () => stage.Step(1f / 60f));
            Assert.Equal(RequestOutcome.Completed, travelled.Request.Outcome);
            Assert.True(scene.Game.Travel.IsActive);
            Assert.False(scene.Game.Search?.IsOpen);
            Assert.Null(stage.Opened);
            Assert.NotEqual(InputFocusMode.Screen, travelled.Observation.Focus.Mode);
            Assert.Equal("travelling", travelled.Observation.Holds.HeldBy);
        });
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

    private static void TakeGrain(WagonGame game, ulong many)
    {
        Vector3 beside = game.Things.WhereIs(WagonMap.Wagon)!.Value.Feet + new Vector3(0, 0, 1.5f);
        game.Step(.001f, beside, -Vector3.UnitZ);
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
