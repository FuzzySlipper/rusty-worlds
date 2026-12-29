using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace Crossroads.Tests.Wagon;

/// <summary>
/// Crossroads proof for W3 (#13141) on the wagon road through the public API:
/// player and wagon from opposite ends, one overtaker, two parties meeting while the player waits elsewhere,
/// crossing on different levels, opposite banks, a gate closing before/at/just after a predicted meeting,
/// long and short advances, and saving before, during, and after contact with identical interval boundaries and order.
/// </summary>
public sealed class RoadRangesProofTests
{
    private const double Speed = WagonGame.Speed;

    [Fact]
    public void Opposite_ends_and_overtaker_agree_across_long_and_short_advances_and_saves_before_during_and_after_contact()
    {
        const double pace = 30;
        double speed = Speed / pace;
        double fastSpeed = 2.0 / pace;

        string baseline = Run("long", pace, speed, fastSpeed);
        Assert.Equal(baseline, Run("short", pace, speed, fastSpeed));
        Assert.Equal(baseline, Run("playback-1", pace, speed, fastSpeed));
        Assert.Equal(baseline, Run("playback-8", pace, speed, fastSpeed));
        Assert.Equal(baseline, Run("save-before", pace, speed, fastSpeed));
        Assert.Equal(baseline, Run("save-during", pace, speed, fastSpeed));
        Assert.Equal(baseline, Run("save-after", pace, speed, fastSpeed));

        // Verify all selected pairs entered and exited cleanly, including passes completely between updates in "long" mode.
        string[] lines = baseline.Split('\n');
        Assert.Single(lines, l => l.StartsWith("player:wagon:sight|sighting|Enter|", StringComparison.Ordinal));
        Assert.Single(lines, l => l.StartsWith("player:wagon:sight|sighting|Exit|Parted|", StringComparison.Ordinal));
        Assert.Single(lines, l => l.StartsWith("player:wagon:contact|contact|Enter|", StringComparison.Ordinal));
        Assert.Single(lines, l => l.StartsWith("player:wagon:contact|contact|Exit|Parted|", StringComparison.Ordinal));
        Assert.Single(lines, l => l.StartsWith("player:overtaker:contact|contact|Enter|", StringComparison.Ordinal));
        Assert.Single(lines, l => l.StartsWith("player:overtaker:contact|contact|Exit|Parted|", StringComparison.Ordinal));
        Assert.Single(lines, l => l.StartsWith("wagon:overtaker:contact|contact|Enter|", StringComparison.Ordinal));
        Assert.Single(lines, l => l.StartsWith("wagon:overtaker:contact|contact|Exit|Parted|", StringComparison.Ordinal));

        static string Run(string mode, double pace, double speed, double fastSpeed)
        {
            string transcript = "";
            WithWagon((engine, world, _, game) =>
            {
                List<RangeEvent> log = [];
                // Start an overtaker 10 s after the wagon (wagon moves at 1.4 m/s, overtaker at 2.0 m/s -> overtakes at 46.667 m).
                game.Travel.SetOut(game.Road, RoadDirection.Backward, speed, paused: true);
                WireWatches(game);

                // First 10 s (world time 10 * pace): player waits at 84 m while wagon moves to 14 m; then overtaker sets out at 0 m and player starts moving back.
                game.Travel.Wait(10 * pace);
                AdvanceOrStep(game, mode, 10 * pace, pace);
                Capture(game, log);

                game.Journeys.SetOut("overtaker", game.Road, fastSpeed, game.Of(ActorOrigin.Named("courier")));
                Assert.True(game.Travel.Resume());
                if (mode == "playback-1") game.Travel.Playback = 1;
                if (mode == "playback-8") game.Travel.Playback = 8;

                bool saved = false;
                int guard = 0;
                while (game.Travel.Phase != TravelPhase.Arrived)
                {
                    Assert.True(++guard < 30_000, $"Did not finish in mode {mode}.");
                    switch (mode)
                    {
                        case "long":
                            // Single jump completely past every sighting, contact, and overtake interval!
                            game.Travel.Advance(100_000);
                            break;
                        case "short":
                            game.Travel.Advance(0.5 * pace);
                            break;
                        case "playback-1" or "playback-8":
                            game.Travel.Step(1.0 / 60);
                            break;
                        case "save-before":
                            game.Travel.Advance(3 * pace);
                            if (!saved && game.Clock.Now >= 20 * pace)
                            {
                                saved = true;
                                Capture(game, log);
                                game = Reload(engine, world.Session, game, pace: pace);
                                WireWatches(game);
                            }
                            break;
                        case "save-during":
                            game.Travel.Advance(1 * pace);
                            if (!saved && game.Ranges.IsInRange("player:wagon:contact"))
                            {
                                saved = true;
                                // Halt inside contact, save/reload, and immediately resume: must NOT emit a second entry!
                                game.Travel.Halt("mid-contact save");
                                Capture(game, log);
                                game = Reload(engine, world.Session, game, pace: pace);
                                WireWatches(game);
                                Assert.True(game.Ranges.IsInRange("player:wagon:contact"));
                                Assert.True(game.Travel.Resume());
                            }
                            break;
                        case "save-after":
                            game.Travel.Advance(2 * pace);
                            if (!saved && log.Concat(game.RangeEvents).Any(e => e.WatchId == "player:wagon:contact" && e.Event == RangeEventKind.Exit))
                            {
                                saved = true;
                                Capture(game, log);
                                game = Reload(engine, world.Session, game, pace: pace);
                                WireWatches(game);
                            }
                            break;
                    }
                }

                Capture(game, log);
                Assert.Equal(pace, game.Clock.Pace);
                transcript = string.Join('\n', log.Select(FormatEvent));
            }, pace: pace);
            return transcript;
        }

        static void WireWatches(WagonGame game)
        {
            RoadSubject player = RoadSubject.Of("player", game.Travel);
            RoadSubject wagon = RoadSubject.Of("wagon", game.Journeys, WagonMap.Wagon);
            RoadSubject overtaker = RoadSubject.Of("overtaker", game.Journeys, "overtaker");
            game.Ranges.Watch(new RangeWatch("player:wagon:sight", player, wagon, range: 16, kind: "sighting"));
            game.Ranges.Watch(new RangeWatch("player:wagon:contact", player, wagon, range: 4, kind: "contact"));
            game.Ranges.Watch(new RangeWatch("player:overtaker:contact", player, overtaker, range: 4, kind: "contact"));
            game.Ranges.Watch(new RangeWatch("wagon:overtaker:contact", wagon, overtaker, range: 4, kind: "contact"));
        }

        static void AdvanceOrStep(WagonGame game, string mode, double worldTime, double pace)
        {
            if (mode == "short")
            {
                double target = game.Clock.Now + worldTime;
                while (game.Clock.Now < target - 1e-6) game.Travel.Advance(0.5 * pace);
            }
            else
            {
                game.Travel.Advance(worldTime);
            }
        }

        static void Capture(WagonGame game, List<RangeEvent> log)
        {
            // RangeEvents resets on each reloaded WagonGame instance, so append only unseen entries from the active instance.
            int already = log.Count(e => game.RangeEvents.Contains(e));
            for (int i = already; i < game.RangeEvents.Count; i++) log.Add(game.RangeEvents[i]);
        }
    }

    [Fact]
    public void Two_parties_meet_while_player_waits_elsewhere_in_one_jump_or_short_steps()
    {
        string longRun = RunWait(singleJump: true);
        string shortRun = RunWait(singleJump: false);
        Assert.Equal(longRun, shortRun);
        Assert.Contains("wagon:courier:contact|contact|Enter|", longRun);
        Assert.Contains("wagon:courier:contact|contact|Exit|Parted|", longRun);
        Assert.DoesNotContain("player:wagon", longRun);

        static string RunWait(bool singleJump)
        {
            string result = "";
            WithWagon((_, _, _, game) =>
            {
                // Player waits at the far end (84 m) while wagon (1.0 m/s) is overtaken by courier (2.0 m/s) at the 56 m bend.
                game.Journeys.SetSpeed(game.Way!, 1.0);
                game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed, paused: true);

                RoadSubject player = RoadSubject.Of("player", game.Travel);
                RoadSubject wagon = RoadSubject.Of("wagon", game.Journeys, WagonMap.Wagon);
                RoadSubject courier = RoadSubject.Of("courier", game.Journeys, "courier");
                game.Ranges.Watch(new RangeWatch("wagon:courier:contact", wagon, courier, range: 4, kind: "contact"));
                game.Ranges.Watch(new RangeWatch("player:wagon:contact", player, wagon, range: 4, kind: "contact"));

                game.Travel.Wait(28);
                game.Travel.Advance(28);
                game.Journeys.SetOut("courier", game.Road, 2.0, game.Of(ActorOrigin.Named("courier")));

                // Wait 36 s while courier catches and passes wagon around the 56 m bend + open gate (wagon reaches 64 m, still 20 m from player at 84 m).
                game.Travel.Wait(36);
                if (singleJump) game.Travel.Advance(36);
                else while (game.Travel.Phase == TravelPhase.Waiting) game.Travel.Advance(0.5);

                Assert.Equal(84d, game.Travel.Metres!.Value, 6);
                result = string.Join('\n', game.RangeEvents.Select(FormatEvent));
            });
            return result;
        }
    }

    [Fact]
    public void Crossing_on_different_levels_and_opposite_banks_prevent_contact_through_game_barrier_filter()
    {
        // Overpass crossing above the wagon road's first leg (Y = 4 vs Y = -0.15) at X = 14.
        Road overpass = new("overpass", WagonMap.Place, [new(14, 4, -20), new(14, 4, 20)]);
        // Parallel road on the opposite bank of a river along Z = 1.75 (road is at Z = 0, opposite bank at Z = 3.5 -> 3.5 m < R = 5 m).
        Road oppositeBank = new("opposite-bank", WagonMap.Place, [new(0, -.15f, 3.5f), new(28, -.15f, 3.5f)]);

        WithWagon((_, _, _, game) =>
        {
            game.RegisterRoad(overpass);
            game.RegisterRoad(oppositeBank);
            game.RangeMayMeet = (_, _, first, second) =>
                MathF.Abs(first.Feet.Y - second.Feet.Y) <= 2f &&
                (first.Feet.Z < 1.75f) == (second.Feet.Z < 1.75f);

            game.Journeys.SetOut("overpass-party", overpass, 2.0, game.Of(ActorOrigin.Named("overpass-driver")));
            game.Journeys.SetOut("far-bank-party", oppositeBank, 1.4, game.Of(ActorOrigin.Named("bank-driver")));
            game.Travel.SetOut(game.Road, RoadDirection.Forward, Speed);

            RoadSubject player = RoadSubject.Of("player", game.Travel);
            RoadSubject above = RoadSubject.Of("overpass-party", game.Journeys, "overpass-party");
            RoadSubject farBank = RoadSubject.Of("far-bank-party", game.Journeys, "far-bank-party");

            game.Ranges.Watch(new RangeWatch("player:overpass", player, above, range: 5, kind: "contact"));
            game.Ranges.Watch(new RangeWatch("player:far-bank", player, farBank, range: 5, kind: "contact"));

            game.Travel.Advance(30);
            Assert.Empty(game.RangeEvents);
        });
    }

    [Fact]
    public void Gate_closing_before_at_or_just_after_predicted_meeting_produces_exact_contact_or_none()
    {
        // Player sets out forward from 0 m at 1.4 m/s (reaches 56 m gate at t = 40).
        // Keeper stands inside the yard at 60 m = (32, -28) (X = 32 > GateX = 29.5), range = 5 m:
        // horizontally player enters range at 53 m = (28, -25) (dx=4, dz=3, dist=5) at t = 53 / 1.4 = 37.858,
        // crosses the 56 m gate at t = 40, and leaves range at 65 m = (37, -28) at t = 65 / 1.4 = 46.429.
        // MayMeet blocks contact across the gateway when the gate is shut; WagonGame.SetGate refreshes Ranges immediately.
        const double predictedEnter = 37.858;

        foreach (double step in (double[])[100, 0.5])
        {
            // 1. Gate closes BEFORE predicted meeting (t = 37.0): barrier blocks at 37.858 and player stops at 56 m -> NO meeting.
            Assert.Empty(RunWithGate(shutsAt: 37.0, step));

            // 2. Gate closes AT exact predicted meeting (t = 37.858): gate runs before ranges and refreshes -> NO meeting.
            Assert.Empty(RunWithGate(shutsAt: predictedEnter, step));

            // 3. Gate closes JUST AFTER predicted meeting (t = 37.859): Enter fires at 37.858, then gate closure exits with Blocked at 37.859!
            List<RangeEvent> justAfter = RunWithGate(shutsAt: 37.859, step);
            Assert.Equal(2, justAfter.Count);
            Assert.Equal((RangeEventKind.Enter, predictedEnter, RangeExitReason.None), (justAfter[0].Event, justAfter[0].At, justAfter[0].Reason));
            Assert.Equal((RangeEventKind.Exit, 37.859, RangeExitReason.Blocked), (justAfter[1].Event, justAfter[1].At, justAfter[1].Reason));

            // 4. Gate stays open: Enter at 37.858, passes open gate at 40, Exit with Parted at 46.429.
            List<RangeEvent> open = RunWithGate(shutsAt: null, step);
            Assert.Equal(2, open.Count);
            Assert.Equal((RangeEventKind.Enter, predictedEnter, RangeExitReason.None), (open[0].Event, open[0].At, open[0].Reason));
            Assert.Equal((RangeEventKind.Exit, 46.429, RangeExitReason.Parted), (open[1].Event, open[1].At, open[1].Reason));
        }

        static List<RangeEvent> RunWithGate(double? shutsAt, double step)
        {
            List<RangeEvent> events = [];
            WithWagon((_, _, _, game) =>
            {
                game.RangeMayMeet = (_, _, first, second) =>
                    !game.GateShut || (first.Feet.X >= WagonMap.GateX) == (second.Feet.X >= WagonMap.GateX);
                game.Travel.SetOut(game.Road, RoadDirection.Forward, Speed);
                RoadSubject player = RoadSubject.Of("player", game.Travel);
                RoadSubject keeper = RoadSubject.Standing("keeper", game.Road.At(60, RoadDirection.Forward));
                game.Ranges.Watch(new RangeWatch("player:keeper", player, keeper, range: 5, kind: "contact"));
                while (game.Travel.Phase == TravelPhase.Moving)
                    game.Travel.Advance(step);
                events.AddRange(game.RangeEvents);
            }, gate: new GateTimes(Shuts: shutsAt));
            return events;
        }
    }

    private static string FormatEvent(RangeEvent e) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{e.WatchId}|{e.Kind ?? ""}|{e.Event}|{(e.Event == RangeEventKind.Exit ? $"{e.Reason}|" : "")}{e.At:R}|" +
            $"{Math.Round(e.First.Spot.Feet.X, 2):R},{Math.Round(e.First.Spot.Feet.Z, 2):R}|" +
            $"{Math.Round(e.Second.Spot.Feet.X, 2):R},{Math.Round(e.Second.Spot.Feet.Z, 2):R}");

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

    private static WagonGame Reload(IEngineContext engine, SpatialSession session, WagonGame game, double pace = 1)
    {
        string json = JsonSerializer.Serialize(game.Save(), AsJson.Whole);
        PlayTime nextPlay = new();
        WagonGame loaded = new(engine, session, nextPlay, JsonSerializer.Deserialize<WagonSave>(json, AsJson.Whole), pace: pace);
        nextPlay.Holds("ground that is loading", () => loaded.WaitsForGround || loaded.Travel.HoldsLoading);
        nextPlay.Holds("travelling", () => loaded.Travel.HoldsPlay);
        return loaded;
    }
}
