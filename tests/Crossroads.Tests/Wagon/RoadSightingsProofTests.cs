using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace Crossroads.Tests.Wagon;

/// <summary>
/// Crossroads proofs for W4b (#13149) on the bend and wagon road through the public API:
/// dated dispatch after course change, sightline through a gap just longer than the bound vs a shorter glimpse,
/// disappearance behind bend cover, empty road with tracks (and lost trail when washed out), asymmetric spotting
/// before contact, hidden-party indistinguishability, playback-speed invariance, and save/reload during a sighting.
/// </summary>
public sealed class RoadSightingsProofTests
{
    private const double Speed = WagonGame.Speed;

    [Fact]
    public void Dated_dispatch_after_wagon_changed_course_describes_past_without_revealing_live_position()
    {
        WithWagon((_, _, _, game) =>
        {
            game.Sighting.Configure(enabled: true, checkEvery: 10);
            // Put the player out of view at the start of the yard/far end so they haven't directly seen the wagon.
            game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed, paused: true);

            // Advance 35 s: at t=15 scout honestly saw wagon at 21 m (east); at t=20 wagon rounded bend & turned north;
            // by t=35 wagon is at 49 m = (28, -21) heading north!
            game.Travel.Wait(35);
            game.Travel.Advance(35);
            Assert.Equal(49, Math.Round(game.Way!.At(35)));
            Assert.Null(game.Sightings.Best("player", WagonMap.Wagon).Goes);

            // Player reads the dated dispatch at t=35: must report past t=15 eastbound spot, NEVER live northbound 49 m!
            string text = game.Sighting.ReadDispatch("player");
            Assert.Contains("00:15", text);
            Assert.Contains("east", text);
            Assert.Contains("00:35", text);

            SightingRecord report = game.Sightings.Best("player", WagonMap.Wagon).Goes!;
            Assert.Equal(SightingKind.Report, report.Kind);
            Assert.Equal(15, report.EventAt);
            Assert.Equal(35, report.LearnedAt);
            Assert.Equal(How.Read, report.How);
            Assert.Equal(WagonSightings.Scout, report.Began);
            Assert.Equal(WagonSightings.Dispatch, report.From);
            Assert.Equal(Sure.Fairly, report.Sure);
            Assert.Equal("east", WagonSightings.HeadingName(report.Where!.Value.Yaw));
            Assert.Equal(21f, report.Where.Value.Feet.X, 1);
            Assert.True(report.Within >= 1.4f * 20f - 0.5f);

            string playerLine = WagonWords.KnownOf(game);
            Assert.Contains("20 s ago", playerLine);
            Assert.Contains("00:15", playerLine);
            Assert.Contains("00:35", playerLine);
            Assert.Contains("east", playerLine);
            Assert.DoesNotContain("49", playerLine);
            Assert.DoesNotContain("north", playerLine);
        });
    }

    [Fact]
    public void Sightline_gap_longer_than_bound_spots_and_shorter_glimpse_misses_identically_across_playback_speeds_and_save()
    {
        const double pace = 30;
        double speed = Speed / pace;
        const double checkEvery = 10.0; // 10 s of world time

        // Gap of 12 s (> 10 s bound) around world time 300 s ([294, 306]): guaranteed spotted at t = 300!
        string baseline = RunGap(294, 306, "long", pace, speed, checkEvery);
        Assert.Equal(baseline, RunGap(294, 306, "short", pace, speed, checkEvery));
        Assert.Equal(baseline, RunGap(294, 306, "playback-1", pace, speed, checkEvery));
        Assert.Equal(baseline, RunGap(294, 306, "playback-8", pace, speed, checkEvery));
        Assert.Equal(baseline, RunGap(294, 306, "save-during", pace, speed, checkEvery));
        Assert.Contains("WARN|Spotted|player|wagon|300|300|300|", baseline);
        Assert.Contains("WARN|LostSight|player|wagon|310|300|300|", baseline);

        // Shorter glimpse of 6 s (< 10 s bound) strictly between ticks 290 and 300 ([292, 298]): missed identically across speeds!
        string glimpseLong = RunGap(292, 298, "long", pace, speed, checkEvery);
        string glimpseSlow = RunGap(292, 298, "playback-1", pace, speed, checkEvery);
        string glimpseFast = RunGap(292, 298, "playback-8", pace, speed, checkEvery);
        Assert.Equal("KNOWN:none", glimpseLong);
        Assert.Equal(glimpseLong, glimpseSlow);
        Assert.Equal(glimpseLong, glimpseFast);

        static string RunGap(double openAt, double closeAt, string mode, double pace, double speed, double checkEvery)
        {
            string result = "";
            WithWagon((engine, world, _, game) =>
            {
                List<string> lines = [];
                ConfigureGap(game, openAt, closeAt, checkEvery);
                // Player waits at the bend (28 m) while the wagon approaches along leg 1 into 30 m sighting range.
                game.Travel.SetOut(game.Road, RoadDirection.Backward, speed, startMetres: 28, paused: true);
                game.Travel.Wait(400);

                if (mode == "playback-1") game.Travel.Playback = 1;
                if (mode == "playback-8") game.Travel.Playback = 8;

                bool saved = false;
                int guard = 0;
                while (game.Clock.Now < 400 - 1e-6)
                {
                    Assert.True(++guard < 20_000, $"Did not finish in mode {mode}.");
                    switch (mode)
                    {
                        case "long":
                            game.Travel.Advance(400);
                            break;
                        case "short":
                            game.Travel.Advance(3);
                            break;
                        case "playback-1" or "playback-8":
                            game.Travel.Step(1.0 / 60);
                            break;
                        case "save-during":
                            game.Travel.Advance(3);
                            // Save mid-sighting right after t=300 (while IsInSight == true, before LostSight at 310)!
                            if (!saved && game.Clock.Now >= 303 && game.Sightings.IsInSight(WagonSightings.PlayerSeesWagonWatch))
                            {
                                saved = true;
                                CaptureWarnings(game, lines);
                                game = Reload(engine, world.Session, game, pace: pace);
                                ConfigureGap(game, openAt, closeAt, checkEvery);
                                Assert.True(game.Sightings.IsInSight(WagonSightings.PlayerSeesWagonWatch));
                            }
                            break;
                    }
                }

                CaptureWarnings(game, lines);
                SightingRecord? best = game.Sightings.Best("player", WagonMap.Wagon).Goes;
                lines.Add(best is null
                    ? "KNOWN:none"
                    : string.Create(CultureInfo.InvariantCulture, $"KNOWN:{best.Kind}|{best.EventAt:0.###}|{best.LearnedAt:0.###}|{best.Where!.Value.Feet.X:0.##}"));
                result = string.Join('\n', lines);
            }, pace: pace);
            return result;
        }

        static void ConfigureGap(WagonGame game, double openAt, double closeAt, double checkEvery)
        {
            game.Sighting.Configure(enabled: true, checkEvery: checkEvery, range: 30, exitRange: 32, warnOnEvents: true);
            game.Sighting.CheckOverride = (_, at, _, tgt) =>
                at >= openAt && at <= closeAt ? SightingCheck.Clear(tgt) : SightingCheck.None;
        }

        static void CaptureWarnings(WagonGame game, List<string> into)
        {
            foreach ((SightingEvent ev, _) in game.Sighting.Warnings)
            {
                string line = string.Create(CultureInfo.InvariantCulture, $"WARN|{ev.Kind}|{ev.Observer}|{ev.Matter}|{ev.At:0.###}|{ev.Record?.EventAt:0.###}|{ev.Record?.LearnedAt:0.###}|");
                if (!into.Contains(line)) into.Add(line);
            }
        }
    }

    [Fact]
    public void Disappearance_behind_bend_cover_freezes_player_knowledge_and_words_even_across_mid_sighting_save()
    {
        WithWagon((engine, world, _, game) =>
        {
            game.Sighting.Configure(enabled: true, checkEvery: 10, range: 30, exitRange: 32, warnOnEvents: true);
            // Stand on foot at PlayerStart (3, 0, 4.5): real bend hedgerow hides the northbound leg past 28 m!
            // Advance 12 s: wagon is at 16.8 m (in view on leg 1); spotted at t=0, refreshed live at t=10 (14 m, east).
            StepFor(game, 12);
            Assert.True(game.Sightings.IsInSight(WagonSightings.PlayerSeesWagonWatch));
            SightingRecord live = game.Sightings.Best("player", WagonMap.Wagon).Goes!;
            Assert.Equal(SightingKind.Live, live.Kind);
            Assert.Equal(10, live.EventAt);
            Assert.Contains("You see the wagon heading east", WagonWords.KnownOf(game));

            // Save and reload right in the middle of the live sighting at t=12!
            game = Reload(engine, world.Session, game, pace: 1);
            Assert.True(game.Sightings.IsInSight(WagonSightings.PlayerSeesWagonWatch));
            Assert.Equal(10, game.Sightings.Best("player", WagonMap.Wagon).Goes!.EventAt);

            // Advance to t=35 (wagon rounded the bend behind BendHedge and is at 49 m north):
            // sight MUST be lost, fresh updates stopped, and player output frozen at 00:10 heading east!
            StepFor(game, 23);
            Assert.False(game.Sightings.IsInSight(WagonSightings.PlayerSeesWagonWatch));
            Assert.Equal(49, Math.Round(game.Way!.At(game.Clock.Now)));

            SightingRecord lost = game.Sightings.Best("player", WagonMap.Wagon).Goes!;
            Assert.Equal(SightingKind.LastSeen, lost.Kind);
            Assert.Equal(10, lost.EventAt);
            Assert.Equal(14f, lost.Where!.Value.Feet.X, 0.5f);
            Assert.Equal("east", WagonSightings.HeadingName(lost.Where.Value.Yaw));

            string words = WagonWords.KnownOf(game);
            Assert.Contains("Last saw the wagon 25 s ago (00:10) heading east", words);
            Assert.DoesNotContain("49", words);
            Assert.DoesNotContain("north", words);
        });
    }

    [Fact]
    public void Empty_road_with_tracks_at_bend_says_when_and_which_way_and_washed_tracks_leave_lost_trail()
    {
        // 1. Fresh tracks at the bend on an empty road (player waits out of sight at overlook until wagon finishes at t=60).
        WithWagon((_, _, _, game) =>
        {
            game.Sighting.Configure(enabled: true, checkEvery: 10);
            game.Travel.SetOut(WagonMap.RidgeLane, RoadDirection.Backward, Speed, startMetres: WagonMap.RidgeLane.Length, paused: true);
            game.Travel.Wait(65);
            game.Travel.Advance(65);
            Assert.Null(game.Way); // road is empty: wagon already arrived at the store!
            Assert.Null(game.Sightings.Best("player", WagonMap.Wagon).Goes);
            Assert.True(game.Sighting.HasVisibleBendTracks(game.Clock.Now));

            // Player rides from overlook (40 m on RidgeLane) back to the 28 m bend along the empty road: TraceWatch triggers at 6 m from bend.
            Assert.True(game.Travel.Resume());
            game.Travel.Advance(35);

            SightingRecord trail = game.Sightings.Best("player", WagonMap.Wagon).Goes!;
            Assert.Equal(SightingKind.Trail, trail.Kind);
            Assert.Equal(How.Found, trail.How);
            Assert.Equal(20, trail.EventAt);            // when wagon rounded the bend
            Assert.True(trail.LearnedAt > 80);          // learned much later on the empty road
            Assert.Equal("north", WagonSightings.HeadingName(trail.Where!.Value.Yaw));
            Assert.Equal(28f, trail.Where.Value.Feet.X, 0.5f);

            string words = WagonWords.KnownOf(game);
            Assert.Contains("00:20", words);
            Assert.Contains("north", words);
            Assert.DoesNotContain("store", words);
            Assert.DoesNotContain("56", words);
        });

        // 2. Washed-out trail: nothing found on the empty road!
        WithWagon((_, _, _, game) =>
        {
            game.Sighting.Configure(enabled: true, checkEvery: 10);
            game.Sighting.TracksWashedOut = true;
            game.Travel.SetOut(WagonMap.RidgeLane, RoadDirection.Backward, Speed, startMetres: WagonMap.RidgeLane.Length, paused: true);
            game.Travel.Wait(65);
            game.Travel.Advance(65);
            Assert.False(game.Sighting.HasVisibleBendTracks(game.Clock.Now));

            Assert.True(game.Travel.Resume());
            game.Travel.Advance(35);
            Assert.Null(game.Sightings.Best("player", WagonMap.Wagon).Goes);
            Assert.Equal("No word of the wagon.", WagonWords.KnownOf(game));
        });
    }

    [Fact]
    public void Asymmetric_spotting_before_contact_agrees_across_playback_speeds_and_save()
    {
        const double pace = 30;
        double speed = Speed / pace;

        string baseline = RunAsymmetric("long", pace, speed);
        Assert.Equal(baseline, RunAsymmetric("playback-1", pace, speed));
        Assert.Equal(baseline, RunAsymmetric("playback-8", pace, speed));
        Assert.Equal(baseline, RunAsymmetric("save-during", pace, speed));

        string[] lines = baseline.Split('\n');
        double playerSpot = ParseTime(lines.Single(l => l.StartsWith("WARN|Spotted|player|wagon|", StringComparison.Ordinal)));
        double driverSpot = ParseTime(lines.Single(l => l.StartsWith("WARN|Spotted|driver|player|", StringComparison.Ordinal)));
        double contactAt = ParseTime(lines.Single(l => l.StartsWith("CONTACT|", StringComparison.Ordinal)));

        Assert.True(playerSpot < driverSpot, $"Expected player ({playerSpot}) to spot wagon before driver ({driverSpot}).");
        Assert.True(driverSpot < contactAt, $"Expected driver ({driverSpot}) to spot player before contact ({contactAt}).");

        static string RunAsymmetric(string mode, double pace, double speed)
        {
            string transcript = "";
            WithWagon((engine, world, _, game) =>
            {
                List<string> lines = [];
                WireAsymmetric(game);
                game.Travel.SetOut(game.Road, RoadDirection.Backward, speed);
                if (mode == "playback-1") game.Travel.Playback = 1;
                if (mode == "playback-8") game.Travel.Playback = 8;

                bool saved = false;
                int guard = 0;
                while (game.Travel.Phase != TravelPhase.Arrived)
                {
                    Assert.True(++guard < 25_000, $"Did not finish in mode {mode}.");
                    switch (mode)
                    {
                        case "long":
                            game.Travel.Advance(10_000);
                            break;
                        case "playback-1" or "playback-8":
                            game.Travel.Step(1.0 / 60);
                            break;
                        case "save-during":
                            game.Travel.Advance(15);
                            if (!saved && game.Sightings.IsInSight("player->wagon"))
                            {
                                saved = true;
                                Capture(game, lines);
                                game = Reload(engine, world.Session, game, pace: pace);
                                WireAsymmetric(game);
                            }
                            break;
                    }
                }

                Capture(game, lines);
                SightingRecord p = game.Sightings.Best("player", WagonMap.Wagon).Goes!;
                SightingRecord d = game.Sightings.Best("driver", "player").Goes!;
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"PLAYER:{p.Kind}|{p.EventAt:0.###}|{p.LearnedAt:0.###}"));
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"DRIVER:{d.Kind}|{d.EventAt:0.###}|{d.LearnedAt:0.###}"));
                transcript = string.Join('\n', lines);
            }, pace: pace);
            return transcript;
        }

        static void WireAsymmetric(WagonGame game)
        {
            RoadSubject player = RoadSubject.Of("player", game.Travel);
            RoadSubject wagon = RoadSubject.Of(WagonMap.Wagon, game.Journeys, WagonMap.Wagon);
            game.Ranges.Watch(new RangeWatch("asym:sight", player, wagon, range: 28, kind: "sighting", exitRange: 30));
            game.Ranges.Watch(new RangeWatch("asym:contact", player, wagon, range: 4, kind: "contact"));
            game.Sightings.Watch(new SightingWatch("player->wagon", "asym:sight", player, wagon, checkEvery: 10, matter: WagonMap.Wagon, observerHolder: "player"));
            game.Sightings.Watch(new SightingWatch("driver->player", "asym:sight", wagon, player, checkEvery: 10, matter: "player", observerHolder: "driver"));
            game.Sighting.CheckOverride = (watch, _, obs, tgt) =>
            {
                double dist = double.Hypot(obs.Feet.X - tgt.Feet.X, obs.Feet.Z - tgt.Feet.Z);
                if (watch.Id == "player->wagon" && dist <= 26) return SightingCheck.Clear(tgt);
                if (watch.Id == "driver->player" && dist <= 12) return SightingCheck.Clear(tgt);
                return SightingCheck.None;
            };
            game.Sighting.ReactOverride = ev => ev.Kind is SightingEventKind.Spotted or SightingEventKind.LostSight
                ? SightingReaction.Warn($"{ev.Observer}:{ev.Kind}:{ev.Matter}")
                : SightingReaction.Note;
        }

        static void Capture(WagonGame game, List<string> lines)
        {
            foreach ((SightingEvent ev, _) in game.Sighting.Warnings)
            {
                string l = string.Create(CultureInfo.InvariantCulture, $"WARN|{ev.Kind}|{ev.Observer}|{ev.Matter}|{ev.At:0.###}");
                if (!lines.Contains(l)) lines.Add(l);
            }
            foreach (RangeEvent re in game.RangeEvents)
            {
                if (re.WatchId != "asym:contact" || re.Event != RangeEventKind.Enter) continue;
                string l = string.Create(CultureInfo.InvariantCulture, $"CONTACT|{re.At:0.###}");
                if (!lines.Contains(l)) lines.Add(l);
            }
        }

        static double ParseTime(string line) => double.Parse(line.Split('|')[^1], CultureInfo.InvariantCulture);
    }

    [Fact]
    public void Hidden_party_in_sighting_range_gives_nothing_away_in_stops_happenings_or_words()
    {
        string withoutHidden = RunWithHidden(addHidden: false);
        string withHidden = RunWithHidden(addHidden: true);
        Assert.Equal(withoutHidden, withHidden);

        static string RunWithHidden(bool addHidden)
        {
            string summary = "";
            WithWagon((_, _, _, game) =>
            {
                if (addHidden)
                {
                    RoadSubject player = RoadSubject.Of("player", game.Travel);
                    RoadSubject hidden = RoadSubject.From("hidden-scout", _ => RoadMotion.Standing(new Spot(WagonMap.Place, new(28, 0, -10))));
                    game.Ranges.Watch(new RangeWatch("hidden:range", player, hidden, range: 25, kind: "sighting"));
                    game.Sightings.Watch(new SightingWatch("hidden:sight", "hidden:range", player, hidden, checkEvery: 10));
                    game.Sighting.CheckOverride = (_, _, _, _) => SightingCheck.None;
                    game.Sighting.ReactOverride = ev => SightingReaction.Interrupt($"interrupted:{ev.Kind}");
                }

                game.Travel.SetOut(game.Road, RoadDirection.Backward, Speed);
                TravelStep step = game.Travel.Advance(100);

                string happenings = string.Join('|', game.Happenings.Select(h => $"{h.What}:{h.Who}:{Math.Round(h.At, 3)}"));
                summary = string.Create(CultureInfo.InvariantCulture,
                    $"out={step.Outcome};at={Math.Round(game.Clock.Now, 3)};m={Math.Round(game.Travel.Metres!.Value, 3)};words={WagonWords.KnownOf(game)};h={happenings}");
            });
            return summary;
        }
    }

    [Fact]
    public void Wagon_scene_notice_and_here_never_leak_hidden_live_positions_or_hidden_parties()
    {
        // 1. After losing sight behind the bend hedgerow, neither Notice nor Here leaks live wagon metres or northbound turn!
        Crossroads.Tests.Scenes.Loaded.Play("wagon", stage =>
        {
            WagonScene scene = (WagonScene)stage.Scene;
            WagonGame game = scene.Game;

            // Step 1 s -> wagon spotted live at t = 0 heading east.
            for (int i = 0; i < 60; i++) stage.Step(1f / 60);
            Assert.Contains("You see the wagon heading east", scene.Notice((_, text) => text));

            // Wait until t = 35 s: wagon has rounded the bend behind BendHedge and is at 49 m north.
            for (int i = 0; i < 34 * 60; i++) stage.Step(1f / 60);
            Assert.Equal(49, Math.Round(game.Way!.At(game.Clock.Now)));

            string notice = scene.Notice((_, text) => text);
            List<RustyWorlds.Playing.Fact> facts = [];
            scene.Here(facts);
            string hereText = string.Join(" | ", facts.Select(f => $"{f.Name}={f.Value}:{f.Words}"));

            Assert.Contains("Last saw the wagon 25 s ago (00:10) heading east", notice);
            Assert.DoesNotContain("49 of 84", notice);
            Assert.DoesNotContain("north", notice);
            Assert.Contains("wagon=lastseen:", hereText);
            Assert.DoesNotContain("49", hereText);
            Assert.DoesNotContain("north", hereText);
        });

        // 2. Hidden party in sighting range leaves WagonScene.Notice, Here, stops, and arrival identical to none there!
        string alone = RunSceneHidden(withHidden: false);
        string withHidden = RunSceneHidden(withHidden: true);
        Assert.Equal(alone, withHidden);

        static string RunSceneHidden(bool withHidden)
        {
            string captured = "";
            Crossroads.Tests.Scenes.Loaded.Play("wagon", stage =>
            {
                WagonScene scene = (WagonScene)stage.Scene;
                WagonGame game = scene.Game;
                game.Sighting.Configure(enabled: false);
                if (withHidden)
                {
                    RoadSubject player = RoadSubject.Of("player", game.Travel);
                    RoadSubject hidden = RoadSubject.Standing("hidden-ambush", new Spot(WagonMap.Place, new(28, 0, -10)));
                    game.Ranges.Watch(new RangeWatch("hidden:scene:range", player, hidden, range: 25, kind: "sighting"));
                    game.Sightings.Watch(new SightingWatch("hidden:scene:sight", "hidden:scene:range", player, hidden, checkEvery: 10));
                    game.Sighting.CheckOverride = (_, _, _, _) => SightingCheck.None;
                    game.Sighting.ReactOverride = ev => SightingReaction.Interrupt($"hidden:{ev.Kind}");
                }

                Assert.Null(stage.Ask(new("travel", "back")));
                Assert.Null(stage.Ask(new("travel", "go", 100)));
                List<RustyWorlds.Playing.Fact> facts = [];
                scene.Here(facts);
                captured = $"{scene.CameOf("travel")} || {scene.Notice((_, t) => t)} || {string.Join('|', facts.Select(f => $"{f.Name}={f.Value}:{f.Words}"))}";
            });
            return captured;
        }
    }

    [Fact]
    public void Player_text_log_filters_hidden_wagon_arrival_while_retaining_simulation_event_and_logging_visible_arrival()
    {
        // 1. Stay at start of plain wagon with the console closed past t = 60 s arrival:
        // simulation retains the real arrival, while TextLog, HappenedSince (even after reload), Notice, and Here never leak it!
        Crossroads.Tests.Scenes.Loaded.InTheWindow("wagon", (product, window) =>
        {
            Assert.False(product.Console.IsOpen);
            WagonScene scene = (WagonScene)product.Stage.Scene;
            WagonGame game = scene.Game;
            product.Stage.Play.Waits = false;
            window.Send();
            window.Uneven = () => 60; // 1 s of real play per update
            window.Update(66);

            Assert.True(game.Clock.Now >= 65);
            Happening arrived = Assert.Single(game.Happenings, h => h.What == "arrived");
            Assert.Equal(14ul, arrived.Much);
            Assert.Equal(14ul, arrived.Of);

            var lines = product.TextLog.Read();
            Assert.Contains(lines, l => l.Text.Contains("You lose sight of the wagon.", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l.Text.Contains("at the store", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(lines, l => l.Text.Contains("14 grain", StringComparison.OrdinalIgnoreCase));

            string notice = scene.Notice((_, text) => text);
            Assert.Contains("(00:10) heading east", notice);
            Assert.DoesNotContain("store", notice, StringComparison.OrdinalIgnoreCase);

            List<RustyWorlds.Playing.Fact> facts = [];
            scene.Here(facts);
            Assert.Contains(facts, f => f.Name == "wagon" && Equals(f.Value, "lastseen"));

            List<Happening> seen = [];
            scene.HappenedSince(0, seen);
            Assert.DoesNotContain(seen, h => h.What == "arrived");
            Assert.Contains(seen, h => h.Number == arrived.Number && h.What == "missed");

            // Saving and reloading preserves Unseen filtering on HappenedSince too.
            string json = JsonSerializer.Serialize(game.Save(), AsJson.Whole);
            WagonSave restoredSave = JsonSerializer.Deserialize<WagonSave>(json, AsJson.Whole)!;
            Assert.NotNull(restoredSave.Unseen);
            Assert.Contains(arrived.Number, restoredSave.Unseen!);
        });

        // 2. Intermediate unobstructed yard distance (32, 0, -25.5) -> ~24.1 m from store (56, -28), between VisualRange (21 m)
        // and setup.Range (30 m): Check returns None beyond 21 m, so Arrived must also be masked from TextLog and HappenedSince!
        Crossroads.Tests.Scenes.Loaded.InTheWindow("wagon", (product, window) =>
        {
            Assert.False(product.Console.IsOpen);
            WagonScene scene = (WagonScene)product.Stage.Scene;
            WagonGame game = scene.Game;
            product.Stage.Player.Place(new Vector3(32, 0, -25.5f), 90, onFloor: true);
            product.Stage.Play.Waits = false;
            window.Send();
            window.Uneven = () => 60;
            window.Update(66);

            Assert.True(game.Clock.Now >= 65);
            Happening arrived = Assert.Single(game.Happenings, h => h.What == "arrived");
            Assert.Equal(14ul, arrived.Much);
            Assert.Equal(14ul, arrived.Of);

            var lines = product.TextLog.Read();
            Assert.DoesNotContain(lines, l => l.Text.Contains("at the store", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(lines, l => l.Text.Contains("14 grain", StringComparison.OrdinalIgnoreCase));

            List<Happening> seen = [];
            scene.HappenedSince(0, seen);
            Assert.DoesNotContain(seen, h => h.What == "arrived");
            Assert.Contains(seen, h => h.Number == arrived.Number && h.What == "missed");
        });

        // 3. Standing inside the yard within VisualRange (36, 0, -25.5 -> ~20.15 m from store) with console closed DOES log the visible arrival!
        Crossroads.Tests.Scenes.Loaded.InTheWindow("wagon", (product, window) =>
        {
            Assert.False(product.Console.IsOpen);
            WagonScene scene = (WagonScene)product.Stage.Scene;
            WagonGame game = scene.Game;
            // Stand inside the yard to the side of the road (36, 0, -25.5), 20 m from the store with a clear view.
            product.Stage.Player.Place(new Vector3(36, 0, -25.5f), 90, onFloor: true);
            product.Stage.Play.Waits = false;
            window.Send();
            window.Uneven = () => 60;
            window.Update(66);

            Assert.True(game.Clock.Now >= 65);
            var lines = product.TextLog.Read();
            Assert.Contains(lines, l => l.Text.Contains("The wagon is at the store, and its 14 grain is in there.", StringComparison.Ordinal));
        });
    }

    private static void StepFor(WagonGame game, double seconds)
    {
        const float dt = 1f / 30f;
        double target = game.Clock.Now + seconds;
        while (game.Clock.Now < target - 1e-6)
        {
            float step = (float)Math.Min(dt, target - game.Clock.Now);
            game.Meanwhile();
            game.Step(step, WagonMap.PlayerStart, -Vector3.UnitZ);
        }
    }

    private static WagonGame Reload(IEngineContext engine, SpatialSession session, WagonGame current, double pace)
    {
        string json = JsonSerializer.Serialize(current.Save(), AsJson.Whole);
        WagonSave restored = JsonSerializer.Deserialize<WagonSave>(json, AsJson.Whole)!;
        return new WagonGame(engine, session, new PlayTime(), restored, pace);
    }

    private static void WithWagon(Action<IEngineContext, BoxWorld, PlayTime, WagonGame> run, double pace = 1)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, WagonMap.Boxes);
            PlayTime play = new();
            WagonGame game = new(engine, world.Session, play, pace: pace);
            run(engine, world, play, game);
        });
    }
}
