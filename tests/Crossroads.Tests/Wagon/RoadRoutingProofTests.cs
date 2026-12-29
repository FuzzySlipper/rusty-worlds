using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace Crossroads.Tests.Wagon;

/// <summary>
/// Crossroads proof for W2a (#13140) on the wagon road network (fork at 28 m, main road with closable 56 m deck,
/// walker-only 68 m footpath around the yard, and 40 m ridge lane to the overlook):
/// read-only previews, mid-leg rain with identical preview and actual arithmetic, hidden break without spoilers,
/// walker detour vs wagon wait once discovered, wrong weather forecast, destination change and reload at the fork,
/// and typed Words commands.
/// </summary>
public sealed class RoadRoutingProofTests
{
    [Fact]
    public void Good_information_preview_and_actual_outcome_agree_across_mid_leg_rain_cuts_playback_and_saves()
    {
        const double pace = 30;
        double rainAt = 10 * pace;

        // Read-only preview leaves clock, network, and supplies untouched and explains time and costs along both ways.
        RoutePreview preview = null!;
        WithWagon((_, _, _, game) =>
        {
            game.ConfigureTravel(mode: TravelMode.Walker, actualRainAt: rainAt, forecastRainAt: rainAt, knowsGateShut: false, enabled: true);
            double clockBefore = game.Clock.Now;
            string carriesBefore = game.Carries;

            RouteChoices choices = game.PreviewRoutes(WagonMap.StorePlace);
            Assert.Equal(2, choices.Options.Count);
            Assert.Equal(clockBefore, game.Clock.Now);
            Assert.Equal(carriesBefore, game.Carries);
            Assert.False(game.Travel.IsActive);

            // Option 1: main road via deck (81 m from real 3 m on-foot join); Option 2: via the footpath (93 m).
            preview = choices.Options[0];
            Assert.Equal(81d, preview.Distance, 6);
            Assert.Equal(93d, choices.Options[1].Distance, 6);
            Assert.Contains("rain", preview.Describe());
            Assert.Contains("fatigue=", preview.Describe());
            Assert.Contains("light=", preview.Describe());
        }, pace: pace);

        string expected = Format(preview.ArrivalTime, preview.Duration, preview.Distance, preview.Costs);
        Assert.Equal(expected, Run("long", pace, rainAt));
        Assert.Equal(expected, Run("pieces", pace, rainAt));
        Assert.Equal(expected, Run("playback-1", pace, rainAt));
        Assert.Equal(expected, Run("playback-8", pace, rainAt));
        Assert.Equal(expected, Run("saved-before-rain", pace, rainAt));
        Assert.Equal(expected, Run("saved-in-rain", pace, rainAt));

        static string Run(string mode, double pace, double rainAt)
        {
            string result = "";
            WithWagon((engine, world, _, game) =>
            {
                game.ConfigureTravel(mode: TravelMode.Walker, actualRainAt: rainAt, forecastRainAt: rainAt, knowsGateShut: false, enabled: true);
                Assert.Null(game.TravelByRoute(WagonMap.StorePlace, choice: 0));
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
                            game.Travel.Advance(100_000);
                            break;
                        case "pieces":
                            game.Travel.Advance(0.5 * pace);
                            break;
                        case "playback-1" or "playback-8":
                            game.Travel.Step(1.0 / 60);
                            break;
                        case "saved-before-rain":
                            game.Travel.Advance(3 * pace);
                            if (!saved && game.Clock.Now >= 6 * pace)
                            {
                                saved = true;
                                game = Reload(engine, world.Session, game, pace: pace);
                            }
                            break;
                        case "saved-in-rain":
                            game.Travel.Advance(5 * pace);
                            if (!saved && game.Clock.Now >= 25 * pace)
                            {
                                saved = true;
                                game = Reload(engine, world.Session, game, pace: pace);
                            }
                            break;
                    }
                }

                Assert.Equal(pace, game.Clock.Pace);
                Assert.Single(game.Happenings, one => one.What == "travel-arrived");
                result = Format(game.Clock.Now, game.Travel.Elapsed, game.Travel.Distance, game.Travel.IncurredCosts);
            }, pace: pace);
            return result;
        }
    }

    [Fact]
    public void Unknown_closed_deck_matches_intact_preview_then_walker_detours_and_wagon_waits()
    {
        string intactWalkerPreview = "";
        string intactWagonPreview = "";

        WithWagon((_, _, _, game) =>
        {
            game.ConfigureTravel(mode: TravelMode.Walker, actualRainAt: 10, forecastRainAt: 10, knowsGateShut: false, enabled: true);
            intactWalkerPreview = game.PreviewRoutes(WagonMap.StorePlace).Best!.Describe();
            game.ConfigureTravel(mode: TravelMode.Wagon);
            intactWagonPreview = game.PreviewRoutes(WagonMap.StorePlace).Best!.Describe();
        });

        // 1. Walker with an unknown closed deck: preview matches intact case bit-for-bit, discovers break at 56 m,
        // keeps elapsed time and costs, then takes the footpath around the yard to the store.
        WithWagon((_, _, _, game) =>
        {
            game.ConfigureTravel(mode: TravelMode.Walker, actualRainAt: 10, forecastRainAt: 10, knowsGateShut: false, enabled: true);
            RouteChoices unaware = game.PreviewRoutes(WagonMap.StorePlace);
            Assert.Equal(intactWalkerPreview, unaware.Best!.Describe());

            Assert.Null(game.TravelByRoute(WagonMap.StorePlace, choice: 0));
            TravelStep stopped = game.Travel.Advance(200);
            Assert.Equal((Passing.Stopped, TravelPhase.Blocked, 56d), (stopped.Outcome, game.Travel.Phase, game.Travel.Metres));
            Assert.Equal(new Held(Halt.Gate, WagonMap.Gate), game.Travel.Held);
            Assert.True(game.TravelSetup.KnowsGateShut);

            double elapsedAtDiscovery = game.Travel.Elapsed;
            double fatigueAtDiscovery = game.Travel.CostOf("fatigue");
            double lightAtDiscovery = game.Travel.CostOf("light");
            Assert.Equal(49d, elapsedAtDiscovery, 6);
            Assert.True(fatigueAtDiscovery > 0 && lightAtDiscovery > 0);

            // Once known, walker previews the footpath detour (56->28 back to fork, then 0->68 along the footpath).
            RouteChoices detourChoices = game.PreviewRoutes(WagonMap.StorePlace);
            RoutePreview detour = Assert.Single(detourChoices.Options);
            Assert.Equal([WagonMap.Road.Name, WagonMap.Footpath.Name], detour.Legs.Select(l => l.Leg.Road.Name));

            Assert.Null(game.TravelByRoute(WagonMap.StorePlace, choice: 0));
            Assert.Equal(elapsedAtDiscovery, game.Travel.Elapsed, 9);
            Assert.Equal(fatigueAtDiscovery, game.Travel.CostOf("fatigue"), 9);

            game.Travel.Advance(300);
            Assert.Equal(TravelPhase.Arrived, game.Travel.Phase);
            Assert.Equal(detour.ArrivalTime, game.Clock.Now, 6);
            Assert.Equal(elapsedAtDiscovery + detour.Duration, game.Travel.Elapsed, 6);
            Assert.Equal(fatigueAtDiscovery + detour.CostOf("fatigue"), game.Travel.CostOf("fatigue"), 6);

            Assert.Null(game.Travel.StepDown());
            FinishLanding(game);
            Assert.False(game.Travel.IsActive);
            Assert.True(Vector3.Distance(new(56, .02f, -28), game.Roster.Where(game.Player)!.Value.Feet) < .5f);

            // After landing at the store, on-foot routing resolves from the real store position (never restarting at 0 m).
            Assert.Equal("You are already at store.", game.TravelByRoute(WagonMap.StorePlace));
            RoutePreview returnHome = game.PreviewRoutes(WagonMap.StartPlace).Best!;
            Assert.Equal(96d, returnHome.Distance, 6);
        }, gate: new GateTimes(Shut: true));

        // 2. Wagon with an unknown closed deck: preview matches intact case bit-for-bit, discovers break at 56 m,
        // has NO permitted alternative (footpath too narrow for a wagon), so waits for the deck to open and finishes.
        WithWagon((_, _, _, game) =>
        {
            game.ConfigureTravel(mode: TravelMode.Wagon, actualRainAt: 10, forecastRainAt: 10, knowsGateShut: false, enabled: true);
            RouteChoices unaware = game.PreviewRoutes(WagonMap.StorePlace);
            Assert.Equal(intactWagonPreview, unaware.Best!.Describe());
            // Wagon cannot use the footpath even before knowing the deck is closed.
            Assert.Single(unaware.Options);

            Assert.Null(game.TravelByRoute(WagonMap.StorePlace, choice: 0));
            TravelStep stopped = game.Travel.Advance(300);
            Assert.Equal((Passing.Stopped, TravelPhase.Blocked, 56d), (stopped.Outcome, game.Travel.Phase, game.Travel.Metres));
            Assert.True(game.TravelSetup.KnowsGateShut);

            double elapsedAtDiscovery = game.Travel.Elapsed;
            double fatigueAtDiscovery = game.Travel.CostOf("fatigue");
            RouteChoices afterDiscovery = game.PreviewRoutes(WagonMap.StorePlace);
            Assert.False(afterDiscovery.HasRoute);
            Assert.Contains(WagonMap.Gate, afterDiscovery.WhyNot);
            Assert.Contains(WagonMap.Footpath.Name, afterDiscovery.WhyNot);

            // Wait until the deck opens at t = 120, resume, and arrive preserving earlier elapsed time and costs.
            double waitFor = 120 - game.Clock.Now;
            Assert.True(waitFor > 0);
            game.Travel.Wait(waitFor);
            game.Travel.Advance(waitFor);
            Assert.Equal(TravelPhase.Paused, game.Travel.Phase);
            Assert.Equal(elapsedAtDiscovery + waitFor, game.Travel.Elapsed, 6);
            Assert.Equal(fatigueAtDiscovery, game.Travel.CostOf("fatigue"), 6);

            Assert.True(game.Travel.Resume());
            game.Travel.Advance(200);
            Assert.Equal(TravelPhase.Arrived, game.Travel.Phase);
            Assert.Equal(81d, game.Travel.Distance, 6);
            Assert.True(game.Travel.CostOf("fatigue") > fatigueAtDiscovery);
        }, gate: new GateTimes(Shut: true, Opens: 120));
    }

    [Fact]
    public void Wrong_weather_forecast_does_not_leak_actual_rain_into_preview_before_rain_starts()
    {
        WithWagon((_, _, _, game) =>
        {
            // Traveller expects dry weather (forecast = null), while actual rain begins at t = 10.
            // Starts at real on-foot join (3 m -> 81 m total): dry preview = 81 / 1.4 = 57.857 s.
            game.ConfigureTravel(mode: TravelMode.Walker, actualRainAt: 10, forecastRainAt: null, knowsGateShut: false, enabled: true, clearForecast: true);
            RoutePreview optimistic = game.PreviewRoutes(WagonMap.StorePlace).Best!;
            Assert.Equal(Math.Round(25 / 1.4, 3) + Math.Round(56 / 1.4, 3), optimistic.ArrivalTime, 6);
            Assert.Equal(0d, optimistic.CostOf("light"), 6);
            Assert.DoesNotContain("rain", optimistic.Describe());

            Assert.Null(game.TravelByRoute(WagonMap.StorePlace, choice: 0));
            game.Travel.Advance(5);
            Assert.Equal((10d, WagonGame.Speed, 0d), (game.Travel.Metres!.Value, game.Travel.Course!.Value.Speed, game.Travel.CostOf("light")));

            // Rain hits at t = 10 (17 m); remaining 67 m at 1.0 m/s arrives at t = 77 with light cost = 67 * 0.25 = 16.75.
            game.Travel.Advance(200);
            Assert.Equal((TravelPhase.Arrived, 77d, 16.75d), (game.Travel.Phase, game.Clock.Now, game.Travel.CostOf("light")));
        });
    }

    [Fact]
    public void Destination_change_and_reload_at_the_fork_preserve_elapsed_time_costs_and_step_down_cleanly()
    {
        WithWagon((engine, world, _, game) =>
        {
            game.ConfigureTravel(mode: TravelMode.Walker, actualRainAt: 10, forecastRainAt: 10, knowsGateShut: false, enabled: true);
            Assert.Null(game.TravelByRoute(WagonMap.StorePlace, choice: 0));

            // Advance to the fork (3 -> 28 m = 14 m dry in 10 s + 11 m rain in 11 s = 21 s), halt, and reload there.
            game.Travel.Advance(21);
            game.Travel.Halt("deciding at the fork");
            Assert.Equal((21d, 28d, 1, WagonMap.StorePlace), (game.Clock.Now, game.Travel.Metres!.Value, game.Travel.LegIndex, game.Travel.Destination));
            double elapsedAtFork = game.Travel.Elapsed;
            double fatigueAtFork = game.Travel.CostOf("fatigue");
            double lightAtFork = game.Travel.CostOf("light");

            game = Reload(engine, world.Session, game);
            Assert.Equal((TravelPhase.Paused, 21d, 28d, 1, WagonMap.StorePlace), (game.Travel.Phase, game.Clock.Now, game.Travel.Metres!.Value, game.Travel.LegIndex, game.Travel.Destination));
            Assert.Equal(elapsedAtFork, game.Travel.Elapsed, 9);
            Assert.Equal(fatigueAtFork, game.Travel.CostOf("fatigue"), 9);
            Assert.Equal(lightAtFork, game.Travel.CostOf("light"), 9);
            Assert.Single(game.Travel.RemainingLegs);

            // Change destination from store to overlook at the fork and travel along the ridge lane (40 m at rain speed 1.0 -> 40 s).
            RoutePreview toOverlook = game.PreviewRoutes(WagonMap.OverlookPlace).Best!;
            Assert.Equal(WagonMap.RidgeLane.Name, Assert.Single(toOverlook.Legs).Leg.Road.Name);
            Assert.Null(game.TravelByRoute(WagonMap.OverlookPlace, choice: 0));
            Assert.Equal((WagonMap.OverlookPlace, elapsedAtFork, fatigueAtFork), (game.Travel.Destination, game.Travel.Elapsed, game.Travel.CostOf("fatigue")));

            game.Travel.Advance(100);
            Assert.Equal((TravelPhase.Arrived, 61d, 61d, 65d), (game.Travel.Phase, game.Clock.Now, game.Travel.Elapsed, game.Travel.Distance));
            Assert.Equal(fatigueAtFork + toOverlook.CostOf("fatigue"), game.Travel.CostOf("fatigue"), 6);

            Assert.Null(game.Travel.StepDown());
            FinishLanding(game);
            Assert.False(game.Travel.IsActive);
            Assert.Equal("11 beans", game.Carries);
            Assert.True(Vector3.Distance(new(60, 0, 8), game.Roster.Where(game.Player)!.Value.Feet) < .5f);
        });
    }

    [Fact]
    public void Typed_route_commands_preview_reroute_reload_and_explain_refusals_for_wagon()
    {
        Loaded.Play("wagon", stage =>
        {
            Assert.Null(stage.Ask(new("route", "wagon")));
            Assert.Null(stage.Ask(new("route", "rain", 10)));
            Assert.Null(stage.Ask(new("route", "deck-shut")));

            // Unaware wagon sees one route (main road; footpath refused as too narrow).
            Assert.Null(stage.Ask(new("route", "preview-store")));
            Assert.Contains("Routes to store: 1) 81 m", stage.Scene.CameOf("route"));

            // Set out, discover the closed deck at 56 m, reload while blocked, and confirm wagon has no detour.
            Assert.Null(stage.Ask(new("route", "to-store")));
            Assert.Null(stage.Ask(new("travel", "go", 200)));
            Assert.Contains("stopped at the gate", stage.Scene.CameOf("travel"));

            Assert.Null(stage.Ask(new("reload")));
            Assert.Null(stage.Ask(new("route", "preview-store")));
            string? refused = stage.Scene.CameOf("route");
            Assert.Contains("No route to store", refused);
            Assert.Contains("gate", refused);
            Assert.Contains("the footpath", refused);

            // Reopen the deck, wait/resume, and arrive cleanly.
            Assert.Null(stage.Ask(new("route", "deck-open")));
            Assert.Null(stage.Ask(new("travel", "resume")));
            Assert.Null(stage.Ask(new("travel", "go", 100)));
            Assert.Contains("arrived", stage.Scene.CameOf("travel"));
        });
    }

    [Fact]
    public void Scheduling_rain_during_a_moving_trip_refreshes_the_active_slice_to_match_the_updated_preview()
    {
        Loaded.Play("wagon", stage =>
        {
            WagonScene scene = (WagonScene)stage.Scene;
            // Set out in dry weather from real 3 m join, then schedule rain 10 s ahead before advancing.
            Assert.Null(stage.Ask(new("route", "to-store")));
            Assert.Null(stage.Ask(new("route", "rain", 10)));
            RoutePreview updated = scene.Game.PreviewRoutes(WagonMap.StorePlace).Best!;

            // Advance 20 s: 14 m dry (3 -> 17 m in 10 s) + 10 m rain (17 -> 27 m in 10 s) = 27 m with light cost 2.5.
            Assert.Null(stage.Ask(new("travel", "go", 20)));
            Assert.Equal(27d, scene.Game.Travel.Metres!.Value, 6);
            Assert.Equal(2.5d, scene.Game.Travel.CostOf("light"), 6);

            // Finish the trip and confirm actual arrival and costs match the updated preview.
            Assert.Null(stage.Ask(new("travel", "go", 100)));
            Assert.Equal(TravelPhase.Arrived, scene.Game.Travel.Phase);
            Assert.Equal(updated.ArrivalTime, scene.Game.Clock.Now, 6);
            Assert.Equal(updated.CostOf("light"), scene.Game.Travel.CostOf("light"), 6);
            Assert.Equal(updated.CostOf("fatigue"), scene.Game.Travel.CostOf("fatigue"), 6);
        });
    }

    private static string Format(double arrival, double elapsed, double dist, IReadOnlyList<TravelCost> costs)
    {
        string joined = string.Join(",", costs.Select(one => string.Create(CultureInfo.InvariantCulture, $"{one.Kind}={Math.Round(one.Amount, 6):R}")));
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Round(arrival, 3):R}|{Math.Round(elapsed, 3):R}|{Math.Round(dist, 3):R}|{joined}");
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

    private static void FinishLanding(WagonGame game)
    {
        for (int i = 0; i < 20 && (game.Travel.IsSteppingDown || game.Crossings.UnderWay is not null); i++)
            game.Meanwhile();
        Assert.False(game.Travel.IsSteppingDown);
        Assert.Null(game.Crossings.UnderWay);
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
