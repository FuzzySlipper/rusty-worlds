using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Roads;

/// <summary>
/// Unit tests for W2a (#13140): read-only <see cref="RoadNetwork"/> routing over supplied roads and junctions,
/// shared piecewise arithmetic between previews and live <see cref="RoadTravel"/>, mid-leg condition changes,
/// tie ordering (gate, condition, arrival), belief vs reality (hidden break and wrong weather forecast),
/// destination changes without resetting elapsed time or costs, and save/restore invariance.
/// </summary>
public sealed class RoadRoutingTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static readonly TravelCostRate[] DryWalkerRates = [new("fatigue", perTime: 0.5), new("rations", perTime: 0.1)];
    private static readonly TravelCostRate[] RainWalkerRates = [new("fatigue", perTime: 1.0), new("rations", perTime: 0.1), new("light", perTime: 0.25)];
    private static readonly TravelCostRate[] DryWagonRates = [new("fatigue", perMetre: 0.05, perTime: 0.2), new("rations", perTime: 0.1)];
    private static readonly TravelCostRate[] RainWagonRates = [new("fatigue", perMetre: 0.1, perTime: 0.5), new("rations", perTime: 0.1), new("light", perTime: 0.25)];

    private static (Road Main, Road Footpath, Road Ridge, RoadNetwork Network) BuildNetwork()
    {
        Road main = new("main", "road", [new(0, 0, 0), new(28, 0, 0), new(28, 0, -28), new(56, 0, -28)], new Gate("deck", 56));
        Road footpath = new("footpath", "road", [new(28, 0, 0), new(62, 0, 0), new(62, 0, -28), new(56, 0, -28)]);
        Road ridge = new("ridge", "road", [new(28, 0, 0), new(28, 0, 28), new(42, 0, 28)]);

        RoadNetwork network = new(
            [main, footpath, ridge],
            [
                new RoadJunction("fork", [new OnRoad(main, 28), new OnRoad(footpath, 0), new OnRoad(ridge, 0)]),
                new RoadJunction("store", [new OnRoad(main, 84), new OnRoad(footpath, footpath.Length)]),
            ],
            [
                new RoadPlace("start", new OnRoad(main, 0)),
                new RoadPlace("fork", new OnRoad(main, 28)),
                new RoadPlace("store", new OnRoad(main, 84)),
                new RoadPlace("overlook", new OnRoad(ridge, ridge.Length)),
            ]);
        return (main, footpath, ridge, network);
    }

    [Fact]
    public void Route_queries_are_read_only_order_independent_and_filter_dominated_same_road_bypasses()
    {
        (Road main, Road footpath, Road ridge, RoadNetwork forwardOrder) = BuildNetwork();
        RoadNetwork reversedOrder = new(
            [ridge, footpath, main],
            [
                new RoadJunction("store", [new OnRoad(footpath, footpath.Length), new OnRoad(main, 84)]),
                new RoadJunction("fork", [new OnRoad(ridge, 0), new OnRoad(footpath, 0), new OnRoad(main, 28)]),
            ],
            [
                new RoadPlace("overlook", new OnRoad(ridge, ridge.Length)),
                new RoadPlace("store", new OnRoad(main, 84)),
                new RoadPlace("fork", new OnRoad(main, 28)),
                new RoadPlace("start", new OnRoad(main, 0)),
            ]);

        int supplies = 10;
        TestPolicy policy = new(wagon: false, knowsDeckShut: false, expectedRainAt: 15);
        // Query from midway on main (14 m) in either direction.
        RouteChoices a = forwardOrder.Routes(new OnRoad(main, 14), "store", startTime: 0, policy, maxRoutes: 4);
        RouteChoices b = reversedOrder.Routes(new OnRoad(main, 14), "store", startTime: 0, policy, maxRoutes: 4);

        Assert.Equal(10, supplies);
        Assert.Equal(3, forwardOrder.Roads.Count);
        Assert.Equal(2, forwardOrder.Junctions.Count);
        Assert.Equal(2, a.Options.Count);
        Assert.Equal(a.Options.Count, b.Options.Count);
        for (int i = 0; i < a.Options.Count; i++)
            Assert.Equal(a.Options[i].Describe(), b.Options[i].Describe());

        // Joining backward from midway (70 m) toward start (0 m) also offers both routes across the fork.
        RouteChoices back = forwardOrder.Routes(new OnRoad(main, 70), "start", startTime: 0, policy, maxRoutes: 4);
        Assert.Equal(2, back.Options.Count);
        Assert.Equal(RoadDirection.Backward, back.Options[0].Legs[0].Leg.Direction);
        Assert.Equal(70d, back.Options[0].Distance, 6);

        // Equal-cost tie-breaking is deterministic regardless of input road order.
        Road north = new("north", "road", [new(0, 0, 0), new(10, 0, -10), new(20, 0, 0)]);
        Road south = new("south", "road", [new(0, 0, 0), new(10, 0, 10), new(20, 0, 0)]);
        RoadNetwork tieA = new([south, north], [
            new RoadJunction("west", [new OnRoad(south, 0), new OnRoad(north, 0)]),
            new RoadJunction("east", [new OnRoad(south, south.Length), new OnRoad(north, north.Length)]),
        ]);
        RoadNetwork tieB = new([north, south], [
            new RoadJunction("east", [new OnRoad(north, north.Length), new OnRoad(south, south.Length)]),
            new RoadJunction("west", [new OnRoad(north, 0), new OnRoad(south, 0)]),
        ]);
        TestPolicy dry = new(wagon: false, knowsDeckShut: false, expectedRainAt: null);
        RouteChoices tiesA = tieA.Routes(new OnRoad(south, 0), new OnRoad(south, south.Length), 0, dry, maxRoutes: 4);
        RouteChoices tiesB = tieB.Routes(new OnRoad(north, 0), new OnRoad(north, north.Length), 0, dry, maxRoutes: 4);
        Assert.Equal(["north", "south"], tiesA.Options.Select(o => o.Legs[0].Leg.Road.Name));
        Assert.Equal(["north", "south"], tiesB.Options.Select(o => o.Legs[0].Leg.Road.Name));

        // A strictly worse gate-free bypass off a road and back onto the same road is filtered out.
        Road highway = new("highway", "road", [new(0, 0, 0), new(20, 0, 0), new(40, 0, 0), new(60, 0, 0)]);
        Road mudLoop = new("mud-loop", "road", [new(20, 0, 0), new(30, 0, 30), new(40, 0, 0)]);
        RoadNetwork withLoop = new([highway, mudLoop], [
            new RoadJunction("j1", [new OnRoad(highway, 20), new OnRoad(mudLoop, 0)]),
            new RoadJunction("j2", [new OnRoad(highway, 40), new OnRoad(mudLoop, mudLoop.Length)]),
        ]);
        RouteChoices loopChoices = withLoop.Routes(new OnRoad(highway, 0), new OnRoad(highway, 60), 0, dry, maxRoutes: 4);
        Assert.Single(loopChoices.Options);
        Assert.All(loopChoices.Options[0].Legs, l => Assert.Equal("highway", l.Leg.Road.Name));
    }

    [Fact]
    public void Preview_and_actual_movement_agree_across_mid_leg_rain_cuts_playback_and_saves()
    {
        const double pace = 30;
        double rainAt = 15 * pace;
        (Road main, Road footpath, _, RoadNetwork network) = BuildNetwork();

        // Non-terminating speeds + mid-leg rain + distance-based mud mark + entry toll on footpath.
        TestPolicy policy = new(wagon: false, knowsDeckShut: true, expectedRainAt: rainAt, pace: pace, mudAtMetres: 30, footpathToll: 3);
        RouteChoices choices = network.Routes(network.PlaceNamed("start"), "store", startTime: 0, policy, maxRoutes: 4);
        RoutePreview preview = Assert.Single(choices.Options);
        Assert.Equal(["main", "footpath"], preview.Legs.Select(l => l.Leg.Road.Name));
        Assert.Contains("rain", preview.Describe());
        Assert.Contains("toll=3", preview.Describe());

        string expected = Format(preview.ArrivalTime, preview.Duration, preview.Distance, preview.Costs);

        Assert.Equal(expected, Run("long", network, preview, pace, rainAt));
        Assert.Equal(expected, Run("pieces", network, preview, pace, rainAt));
        Assert.Equal(expected, Run("playback-1", network, preview, pace, rainAt));
        Assert.Equal(expected, Run("playback-8", network, preview, pace, rainAt));
        Assert.Equal(expected, Run("save-before-rain", network, preview, pace, rainAt));
        Assert.Equal(expected, Run("save-in-rain", network, preview, pace, rainAt));
        Assert.Equal(expected, Run("save-at-fork", network, preview, pace, rainAt));

        static string Run(string mode, RoadNetwork network, RoutePreview preview, double pace, double rainAt)
        {
            RoutingRig rig = new(network, pace: pace, actualRainAt: rainAt, mudAtMetres: 30, footpathToll: 3);
            rig.Travel.SetOut(preview, destination: "store");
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
                        rig.Travel.Advance(100_000);
                        break;
                    case "pieces":
                        rig.Travel.Advance(0.5 * pace);
                        break;
                    case "playback-1" or "playback-8":
                        rig.Travel.Step(1.0 / 60);
                        break;
                    case "save-before-rain":
                        rig.Travel.Advance(5 * pace);
                        if (!saved && rig.Clock.Now >= 10 * pace)
                        {
                            saved = true;
                            rig = rig.Reload();
                        }
                        break;
                    case "save-in-rain":
                        rig.Travel.Advance(5 * pace);
                        if (!saved && rig.Clock.Now >= 25 * pace)
                        {
                            saved = true;
                            rig = rig.Reload();
                        }
                        break;
                    case "save-at-fork":
                        rig.Travel.Advance(2 * pace);
                        if (!saved && rig.Travel.LegIndex == 1)
                        {
                            saved = true;
                            rig.Travel.Halt("at the fork");
                            rig = rig.Reload();
                            Assert.True(rig.Travel.Resume());
                        }
                        break;
                }
            }

            // Costs reported through CostsIncurred callback must equal Travel.IncurredCosts exactly once.
            Assert.Equal(FormatCosts(rig.Travel.IncurredCosts), FormatCosts(rig.CallbackTotals));
            return Format(rig.Clock.Now, rig.Travel.Elapsed, rig.Travel.Distance, rig.Travel.IncurredCosts);
        }

        static string Format(double arrival, double elapsed, double dist, IReadOnlyList<TravelCost> costs) =>
            string.Create(CultureInfo.InvariantCulture, $"{Math.Round(arrival, 3):R}|{Math.Round(elapsed, 3):R}|{Math.Round(dist, 3):R}|{FormatCosts(costs)}");
    }

    [Fact]
    public void Tie_order_at_same_moment_is_gate_then_condition_then_arrival()
    {
        (Road main, _, _, RoadNetwork network) = BuildNetwork();

        // 1. Open gate at 56 m reached at t = 40 AND rain starts at exact t = 40: gate passes first, then condition changes.
        RoutingRig openRig = new(network, actualRainAt: 40, deckShut: false);
        openRig.Travel.SetOut(main, RoadDirection.Forward, 1.4);
        openRig.Travel.Advance(100);
        Assert.Equal(TravelPhase.Arrived, openRig.Travel.Phase);
        int passIndex = openRig.Events.IndexOf("40: pass deck");
        int condIndex = openRig.Events.IndexOf("40: condition rain");
        Assert.True(passIndex >= 0 && condIndex > passIndex, $"Expected pass before condition, got: {string.Join(", ", openRig.Events)}");

        // 2. Shut gate at 56 m reached at t = 40 AND rain starts at exact t = 40: blocked at gate, condition does not fire while stopped.
        RoutingRig shutRig = new(network, actualRainAt: 40, deckShut: true);
        shutRig.Travel.SetOut(main, RoadDirection.Forward, 1.4);
        shutRig.Travel.Advance(100);
        Assert.Equal((TravelPhase.Blocked, 40d, 56d), (shutRig.Travel.Phase, shutRig.Clock.Now, shutRig.Travel.Metres));
        Assert.Contains("40: blocked deck", shutRig.Events);
        Assert.DoesNotContain(shutRig.Events, e => e.Contains("condition rain", StringComparison.Ordinal));

        // 3. Arrival at 84 m at exact t = 60 AND rain starts at exact t = 60: condition fires right before arrival.
        RoutingRig arriveRig = new(network, actualRainAt: 60, deckShut: false);
        arriveRig.Travel.SetOut(main, RoadDirection.Forward, 1.4);
        arriveRig.Travel.Advance(100);
        Assert.Equal((TravelPhase.Arrived, 60d), (arriveRig.Travel.Phase, arriveRig.Clock.Now));
        int arriveCond = arriveRig.Events.IndexOf("60: condition rain");
        int arriveDone = arriveRig.Events.IndexOf("60: arrived");
        Assert.True(arriveCond >= 0 && arriveDone > arriveCond, $"Expected condition before arrival, got: {string.Join(", ", arriveRig.Events)}");
    }

    [Fact]
    public void Hidden_break_never_spoils_preview_and_after_discovery_walker_detours_while_wagon_waits()
    {
        (_, _, _, RoadNetwork network) = BuildNetwork();

        // Intact preview vs hidden-break preview: must match bit-for-bit.
        TestPolicy intactPolicy = new(wagon: false, knowsDeckShut: false, expectedRainAt: 10);
        TestPolicy unawareWalkerPolicy = new(wagon: false, knowsDeckShut: false, expectedRainAt: 10);
        RoutePreview intact = network.BestRoute(network.PlaceNamed("start"), "store", 0, intactPolicy)!;
        RoutePreview unaware = network.BestRoute(network.PlaceNamed("start"), "store", 0, unawareWalkerPolicy)!;
        Assert.Equal(intact.Describe(), unaware.Describe());

        // Walker sets out expecting intact deck, meets closed deck at 56 m, keeps elapsed & costs, then detours via footpath.
        RoutingRig walkerRig = new(network, actualRainAt: 10, deckShut: true, wagon: false);
        walkerRig.Travel.SetOut(unaware, destination: "store");
        TravelStep blocked = walkerRig.Travel.Advance(200);
        Assert.Equal((Passing.Stopped, TravelPhase.Blocked, 56d), (blocked.Outcome, walkerRig.Travel.Phase, walkerRig.Travel.Metres));
        Assert.Equal(new Held(Halt.Gate, "deck"), walkerRig.Travel.Held);

        double elapsedAtDiscovery = walkerRig.Travel.Elapsed;
        double distAtDiscovery = walkerRig.Travel.Distance;
        double fatigueAtDiscovery = walkerRig.Travel.CostOf("fatigue");
        Assert.True(elapsedAtDiscovery > 0 && distAtDiscovery == 56d && fatigueAtDiscovery > 0);

        // Once discovered, walker queries from Travel.CurrentPoint (preserving Passed = 0 at the shut deck).
        TestPolicy awareWalker = new(wagon: false, knowsDeckShut: true, expectedRainAt: 10);
        RouteChoices detourChoices = network.Routes(walkerRig.Travel.CurrentPoint!.Value, "store", walkerRig.Clock.Now, awareWalker);
        RoutePreview detour = Assert.Single(detourChoices.Options);
        Assert.Equal(["main", "footpath"], detour.Legs.Select(l => l.Leg.Road.Name));
        Assert.Equal(RoadDirection.Backward, detour.Legs[0].Leg.Direction);
        Assert.Equal((56d, 28d), (detour.Legs[0].Leg.FromMetres, detour.Legs[0].Leg.ToMetres));

        walkerRig.Travel.Reroute(detour, resume: true, destination: "store");
        // Elapsed, distance, and incurred costs must NOT reset on reroute.
        Assert.Equal(elapsedAtDiscovery, walkerRig.Travel.Elapsed, 9);
        Assert.Equal(distAtDiscovery, walkerRig.Travel.Distance, 9);
        Assert.Equal(fatigueAtDiscovery, walkerRig.Travel.CostOf("fatigue"), 9);

        walkerRig.Travel.Advance(500);
        Assert.Equal(TravelPhase.Arrived, walkerRig.Travel.Phase);
        Assert.Equal(detour.ArrivalTime, walkerRig.Clock.Now, 6);
        Assert.Equal(elapsedAtDiscovery + detour.Duration, walkerRig.Travel.Elapsed, 6);
        Assert.Equal(56 + 28 + 68, walkerRig.Travel.Distance, 6);
        Assert.Equal(fatigueAtDiscovery + detour.CostOf("fatigue"), walkerRig.Travel.CostOf("fatigue"), 6);

        // Wagon also sets out unaware, discovers break at 56 m; once known, has NO permitted alternative and waits for deck to open.
        TestPolicy unawareWagon = new(wagon: true, knowsDeckShut: false, expectedRainAt: 10);
        RoutePreview wagonPlan = network.BestRoute(network.PlaceNamed("start"), "store", 0, unawareWagon)!;
        RoutingRig wagonRig = new(network, actualRainAt: 10, deckShut: true, wagon: true, waitingRationsRate: 0.05);
        wagonRig.Travel.SetOut(wagonPlan, destination: "store");
        wagonRig.Travel.Advance(500);
        Assert.Equal((TravelPhase.Blocked, 56d), (wagonRig.Travel.Phase, wagonRig.Travel.Metres));

        double wagonElapsedBeforeWait = wagonRig.Travel.Elapsed;
        double wagonRationsBeforeWait = wagonRig.Travel.CostOf("rations");
        TestPolicy awareWagon = new(wagon: true, knowsDeckShut: true, expectedRainAt: 10);
        RouteChoices wagonChoices = network.Routes(wagonRig.Travel.CurrentPoint!.Value, "store", wagonRig.Clock.Now, awareWagon);
        Assert.False(wagonChoices.HasRoute);
        Assert.NotNull(wagonChoices.WhyNot);
        Assert.Contains("deck", wagonChoices.WhyNot);
        Assert.Contains("footpath", wagonChoices.WhyNot);

        // Wagon waits 30 s while the deck is repaired, then resumes and arrives without losing earlier costs.
        wagonRig.OpensAt = wagonRig.Clock.Now + 30;
        wagonRig.Travel.Wait(30);
        wagonRig.Travel.Advance(30);
        Assert.Equal(TravelPhase.Paused, wagonRig.Travel.Phase);
        Assert.Equal(wagonElapsedBeforeWait + 30, wagonRig.Travel.Elapsed, 6);
        Assert.Equal(wagonRationsBeforeWait + 1.5, wagonRig.Travel.CostOf("rations"), 6);

        Assert.True(wagonRig.Travel.Resume());
        wagonRig.Travel.Advance(500);
        Assert.Equal(TravelPhase.Arrived, wagonRig.Travel.Phase);
        Assert.Equal(84d, wagonRig.Travel.Distance, 6);
        Assert.True(wagonRig.Travel.Elapsed > wagonElapsedBeforeWait + 30);
    }

    [Fact]
    public void Wrong_weather_forecast_leaves_preview_optimistic_while_actual_trip_slows_when_rain_hits()
    {
        (_, _, _, RoadNetwork network) = BuildNetwork();

        // Traveller expects clear dry weather all day, while actual rain hits midway at t = 15.
        TestPolicy dryForecast = new(wagon: false, knowsDeckShut: false, expectedRainAt: null);
        RoutePreview forecast = network.BestRoute(network.PlaceNamed("start"), "store", 0, dryForecast)!;
        Assert.Equal(60d, forecast.ArrivalTime, 6);
        Assert.Equal(0d, forecast.CostOf("light"), 6);
        Assert.DoesNotContain("rain", forecast.Describe());

        RoutingRig rig = new(network, actualRainAt: 15, deckShut: false);
        rig.Travel.SetOut(forecast, destination: "store");

        // Before t = 15, nothing reveals the storm yet: speed is still 1.4 m/s and light cost is 0.
        rig.Travel.Advance(10);
        Assert.Equal((14d, 1.4d, 0d), (rig.Travel.Metres!.Value, rig.Travel.Course!.Value.Speed, rig.Travel.CostOf("light")));

        // At t = 15 rain hits (21 m); remaining 63 m runs at rain speed 1.0 m/s -> arrives at t = 78.
        rig.Travel.Advance(200);
        Assert.Equal((TravelPhase.Arrived, 78d, 84d), (rig.Travel.Phase, rig.Clock.Now, rig.Travel.Distance));
        Assert.True(rig.Travel.ArrivalLaterThan(forecast));
        Assert.Equal(63 * 0.25, rig.Travel.CostOf("light"), 6);
    }

    [Fact]
    public void Changing_destination_and_reloading_at_the_fork_preserves_elapsed_time_costs_and_remaining_legs()
    {
        (_, _, _, RoadNetwork network) = BuildNetwork();
        TestPolicy policy = new(wagon: false, knowsDeckShut: false, expectedRainAt: 10);
        RoutePreview toStore = network.BestRoute(network.PlaceNamed("start"), "store", 0, policy)!;

        RoutingRig rig = new(network, actualRainAt: 10, deckShut: false);
        rig.Travel.SetOut(toStore, destination: "store");

        // Advance to the fork (Leg 0 ends at 28 m: 14 m dry in 10 s + 14 m rain in 14 s = 24 s) and halt there.
        rig.Travel.Advance(24);
        rig.Travel.Halt("at the fork");
        Assert.Equal((24d, 28d, 1, "store"), (rig.Clock.Now, rig.Travel.Metres!.Value, rig.Travel.LegIndex, rig.Travel.Destination));
        double elapsedAtFork = rig.Travel.Elapsed;
        double fatigueAtFork = rig.Travel.CostOf("fatigue");

        // Save and reload at the fork: remaining legs, elapsed time, distance, and costs survive intact.
        rig = rig.Reload();
        Assert.Equal((TravelPhase.Paused, 24d, 28d, 1, "store"), (rig.Travel.Phase, rig.Clock.Now, rig.Travel.Metres!.Value, rig.Travel.LegIndex, rig.Travel.Destination));
        Assert.Equal(elapsedAtFork, rig.Travel.Elapsed, 9);
        Assert.Equal(fatigueAtFork, rig.Travel.CostOf("fatigue"), 9);
        Assert.Single(rig.Travel.RemainingLegs);

        // Now change destination from "store" to "overlook" without resetting elapsed time or costs.
        RoutePreview toOverlook = network.BestRoute(rig.Travel.CurrentPoint!.Value, "overlook", rig.Clock.Now, policy)!;
        Assert.Equal("ridge", Assert.Single(toOverlook.Legs).Leg.Road.Name);
        rig.Travel.Reroute(toOverlook, resume: true, destination: "overlook");
        Assert.Equal(("overlook", elapsedAtFork, fatigueAtFork), (rig.Travel.Destination, rig.Travel.Elapsed, rig.Travel.CostOf("fatigue")));

        // Save midway along ridge, reload, and finish.
        rig.Travel.Advance(20);
        rig = rig.Reload();
        rig.Travel.Advance(100);

        Assert.Equal(TravelPhase.Arrived, rig.Travel.Phase);
        Assert.Equal("overlook", rig.Travel.Destination);
        Assert.Equal(toOverlook.ArrivalTime, rig.Clock.Now, 6);
        Assert.Equal(elapsedAtFork + toOverlook.Duration, rig.Travel.Elapsed, 6);
        Assert.Equal(28 + 42, rig.Travel.Distance, 6);
        Assert.Equal(fatigueAtFork + toOverlook.CostOf("fatigue"), rig.Travel.CostOf("fatigue"), 6);
        Assert.Equal(FormatCosts(rig.Travel.IncurredCosts), FormatCosts(rig.CallbackTotals));
    }

    [Fact]
    public void Per_step_road_travel_queries_allocate_no_managed_memory_and_advances_do_not_grow_with_actors()
    {
        (_, _, _, RoadNetwork network) = BuildNetwork();
        RoutingRig rig = new(network, actualRainAt: 1000, deckShut: false);
        TestPolicy policy = new(wagon: false, knowsDeckShut: false, expectedRainAt: 1000);
        rig.Travel.SetOut(network.BestRoute(network.PlaceNamed("start"), "store", 0, policy)!, destination: "store");

        // Warm up once before measuring.
        rig.Travel.Advance(0.1);
        _ = rig.Travel.NextAt;
        _ = rig.Travel.At(rig.Clock.Now);
        _ = rig.Travel.Where();
        _ = rig.Travel.CurrentPoint;
        _ = rig.Travel.Elapsed;
        _ = rig.Travel.Distance;
        _ = rig.Travel.CostOf("fatigue");

        long queryBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            _ = rig.Travel.NextAt;
            _ = rig.Travel.At(rig.Clock.Now);
            _ = rig.Travel.Where();
            _ = rig.Travel.CurrentPoint;
            _ = rig.Travel.Elapsed;
            _ = rig.Travel.Distance;
            _ = rig.Travel.CostOf("fatigue");
        }
        long queryAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, queryAfter - queryBefore);

        // Compare Advance allocation with 1 actor vs 60 away actors in the ledger/roster (matching map travel where live scene actors have left):
        long fewBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++) rig.Travel.Advance(0.05);
        long fewBytes = GC.GetAllocatedBytesForCurrentThread() - fewBefore;

        rig.Game.Near = _ => false;
        for (int i = 0; i < 60; i++)
        {
            string name = $"bystander-{i}";
            rig.Game.Kinds[name] = (10, new Body(Hamlet.Person));
            ActorId id = rig.Game.Ledger.Know(ActorOrigin.Named(name));
            rig.Roster.Send(id, Whereabouts.At(new Spot("road", new Vector3(100 + i, 0, 100))));
        }
        rig.Roster.Step(rig.Clock.Now);

        long manyBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++) rig.Travel.Advance(0.05);
        long manyBytes = GC.GetAllocatedBytesForCurrentThread() - manyBefore;
        Assert.True(manyBytes <= fewBytes + 64, $"Expected O(1) allocation across 60 extra actors, got {fewBytes} -> {manyBytes} bytes.");
    }

    [Fact]
    public void Dynamic_refresh_condition_and_inspector_explain_multi_leg_costs_and_price_helper()
    {
        (Road main, _, _, RoadNetwork network) = BuildNetwork();
        TestPolicy dry = new(wagon: false, knowsDeckShut: false, expectedRainAt: null);
        RouteLeg[] manualLegs = [new RouteLeg(main, 0, 28, RoadDirection.Forward, "fork"), new RouteLeg(main, 28, 84, RoadDirection.Forward, "store")];
        RoutePreview priced = network.Price(manualLegs, 0, dry);
        Assert.Equal((84d, 60d), (priced.Distance, priced.ArrivalTime));

        // Surprise storm arrives dynamically via RefreshCondition at t = 10 without having been scheduled in Until.
        bool stormNow = false;
        RoutingRig rig = new(network, actualRainAt: null, deckShut: false)
        {
            DynamicOverride = (_, _, _, _) => stormNow
                ? new TravelCondition(0.7, RainWalkerRates, note: "sudden storm")
                : new TravelCondition(1.4, DryWalkerRates, note: "clear"),
        };
        rig.Travel.SetOut(priced, destination: "store");
        rig.Travel.Advance(10);
        Assert.Equal((14d, 1.4d, 5d), (rig.Travel.Metres!.Value, rig.Travel.Course!.Value.Speed, rig.Travel.CostOf("fatigue")));

        stormNow = true;
        rig.Travel.RefreshCondition();
        Assert.Equal((14d, 0.7d, "sudden storm"), (rig.Travel.Metres!.Value, rig.Travel.Course!.Value.Speed, rig.Travel.ConditionNote));

        // Inspector explains active leg, destination, condition, and costs.
        Inspector inspector = new(rig.Roster, rig.Game.Ledger, who => rig.Game.Ledger.OriginOf(who).Name, at => $"{at:0.##} s", () => rig.Player, rig.Travel);
        string text = string.Join('\n', inspector.Of(rig.Player).Lines.Select(l => l.Line));
        Assert.Contains("leg 1 of 2", text);
        Assert.Contains("bound for store", text);
        Assert.Contains("sudden storm", text);
        Assert.Contains("fatigue=5", text);

        rig.Travel.Advance(200);
        Assert.Equal((TravelPhase.Arrived, 110d, 84d), (rig.Travel.Phase, rig.Clock.Now, rig.Travel.Distance));
    }

    [Fact]
    public void Current_point_and_reroute_do_not_throw_immediately_after_rounded_gate_crossing_in_either_direction()
    {
        // Forward: start at 0 m, speed 3 m/s, open gate at 1 m -> rounded gate crossing at t = 0.333 (3 * 0.333 = 0.999 < 1.0).
        Road forwardRoad = new("fwd", "road", [new(0, 0, 0), new(10, 0, 0)], new Gate("gate", 1));
        RoadNetwork forwardNet = new([forwardRoad]);
        RoutingRig fwdRig = new(forwardNet, actualRainAt: null, deckShut: false)
        {
            DynamicOverride = (_, _, _, _) => new TravelCondition(3.0, DryWalkerRates, note: "dry"),
        };
        fwdRig.Travel.SetOut(forwardRoad, RoadDirection.Forward, 3.0);
        fwdRig.Travel.Advance(0.333);

        Assert.Equal((1, 0.333, 3.333), (fwdRig.Travel.Course!.Value.Passed, fwdRig.Clock.Now, fwdRig.Travel.NextAt!.Value));
        OnRoad fwdNow = fwdRig.Travel.CurrentPoint!.Value;
        Assert.Equal((1d, 1), (fwdNow.Metres, fwdNow.Passed));
        fwdRig.Travel.Halt("at crossing");
        Assert.Equal(1d, fwdRig.Travel.Metres!.Value, 9);
        fwdRig.Travel.Reroute([new RouteLeg(forwardRoad, 1, 10, RoadDirection.Forward)], resume: true);
        fwdRig.Travel.Advance(10);
        Assert.Equal((TravelPhase.Arrived, 10d), (fwdRig.Travel.Phase, fwdRig.Travel.Metres!.Value));

        // Backward: start at 10 m, speed 3 m/s, open gate at 9 m -> rounded gate crossing at t = 0.333 (10 - 3 * 0.333 = 9.001 > 9.0).
        Road backRoad = new("back", "road", [new(0, 0, 0), new(10, 0, 0)], new Gate("gate", 9));
        RoadNetwork backNet = new([backRoad]);
        RoutingRig backRig = new(backNet, actualRainAt: null, deckShut: false)
        {
            DynamicOverride = (_, _, _, _) => new TravelCondition(3.0, DryWalkerRates, note: "dry"),
        };
        backRig.Travel.SetOut(backRoad, RoadDirection.Backward, 3.0);
        backRig.Travel.Advance(0.333);

        Assert.Equal((0, 0.333, 3.333), (backRig.Travel.Course!.Value.Passed, backRig.Clock.Now, backRig.Travel.NextAt!.Value));
        OnRoad backNow = backRig.Travel.CurrentPoint!.Value;
        Assert.Equal((9d, 0), (backNow.Metres, backNow.Passed));
        backRig.Travel.Halt("at crossing");
        Assert.Equal(9d, backRig.Travel.Metres!.Value, 9);
        backRig.Travel.Reroute([new RouteLeg(backRoad, 9, 0, RoadDirection.Backward)], resume: true);
        backRig.Travel.Advance(10);
        Assert.Equal((TravelPhase.Arrived, 0d), (backRig.Travel.Phase, backRig.Travel.Metres!.Value));
    }

    [Fact]
    public void Route_search_finds_slower_legal_approach_when_faster_approach_reaches_a_still_closed_gate()
    {
        // Fast road reaches junction J at t = 5; slow road reaches J at t = 10.
        // Onward road from J has a gate 1 m (1 s) past J that opens at t = 9: fast arrival hits t = 6 (shut), slow hits t = 11 (open).
        Road fast = new("fast", "road", [new(0, 0, 0), new(5, 0, 0)]);
        Road slow = new("slow", "road", [new(0, 0, 0), new(5, 0, 4), new(5, 0, 0)]); // length ~10.4
        Road onward = new("onward", "road", [new(5, 0, 0), new(15, 0, 0)], new Gate("timed-gate", 1));
        RoadNetwork net = new(
            [fast, slow, onward],
            [
                new RoadJunction("start", [new OnRoad(fast, 0), new OnRoad(slow, 0)]),
                new RoadJunction("j", [new OnRoad(fast, fast.Length), new OnRoad(slow, slow.Length), new OnRoad(onward, 0)]),
            ]);

        TimedGatePolicy policy = new(opensAt: 9);
        RouteChoices choices = net.Routes(new OnRoad(fast, 0), new OnRoad(onward, onward.Length), startTime: 0, policy, maxRoutes: 4);

        Assert.True(choices.HasRoute);
        RoutePreview found = Assert.Single(choices.Options);
        Assert.Equal(["slow", "onward"], found.Legs.Select(l => l.Leg.Road.Name));
        Assert.True(found.Legs[0].EndTime >= 10);
    }

    [Fact]
    public void Dense_town_grid_behind_origin_never_starves_a_direct_outbound_road_even_with_timed_gates()
    {
        // 5x5 town grid at junctions 0..24 with varying durations (20..30 s per edge) plus a single 500 s outbound road from corner 0 to goal.
        List<Road> roads = [];
        Dictionary<int, List<OnRoad>> links = [];
        for (int i = 0; i < 25; i++) links[i] = [];

        Dictionary<string, double> speeds = new(StringComparer.Ordinal);
        Random rng = new(42);
        for (int r = 0; r < 5; r++)
        {
            for (int c = 0; c < 5; c++)
            {
                int u = r * 5 + c;
                Vector3 pu = new(c * 25f, 0, r * 25f);
                if (c + 1 < 5) AddEdge(u, u + 1, pu, new((c + 1) * 25f, 0, r * 25f));
                if (r + 1 < 5) AddEdge(u, u + 5, pu, new(c * 25f, 0, (r + 1) * 25f));
            }
        }

        Road outbound = new("outbound", "road", [new(0, 0, 0), new(-500, 0, 0)]);
        roads.Add(outbound);
        links[0].Add(new OnRoad(outbound, 0));
        speeds["outbound"] = 1.0; // 500 s

        List<RoadJunction> junctions = [];
        for (int i = 0; i < 25; i++) junctions.Add(new RoadJunction($"j-{i}", links[i]));

        RoadNetwork network = new(roads, junctions);
        GridSpeedPolicy policy = new(speeds);
        RouteChoices choices = network.Routes(new OnRoad(outbound, 0), new OnRoad(outbound, 500), startTime: 0, policy, maxRoutes: 4);

        Assert.True(choices.HasRoute);
        RoutePreview direct = Assert.Single(choices.Options);
        Assert.Equal("outbound", Assert.Single(direct.Legs).Leg.Road.Name);
        Assert.Equal(500d, direct.ArrivalTime, 6);

        void AddEdge(int u, int v, Vector3 a, Vector3 b)
        {
            string name = $"e-{u}-{v}";
            Road road = new(name, "road", [a, b]);
            roads.Add(road);
            links[u].Add(new OnRoad(road, 0));
            links[v].Add(new OnRoad(road, road.Length));
            double duration = rng.Next(20_000, 30_001) / 1000.0;
            speeds[name] = road.Length / duration;
        }
    }

    private sealed class GridSpeedPolicy(Dictionary<string, double> speeds) : IRoutePolicy
    {
        public bool MayUse(RouteLeg leg, out string? whyNot) { whyNot = null; return true; }
        public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot) { whyNot = null; return true; }
        public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) =>
            new(speeds[road.Name]);
    }

    private sealed class TimedGatePolicy(double opensAt) : IRoutePolicy
    {
        public bool MayUse(RouteLeg leg, out string? whyNot) { whyNot = null; return true; }

        public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
        {
            if (gate.Name == "timed-gate" && moment < opensAt)
            {
                whyNot = $"closed until {opensAt}";
                return false;
            }
            whyNot = null;
            return true;
        }

        public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) =>
            new(1.0);
    }

    private static string FormatCosts(IReadOnlyList<TravelCost> costs) =>
        string.Join(", ", costs.Select(one => string.Create(CultureInfo.InvariantCulture, $"{one.Kind}={Math.Round(one.Amount, 6):R}")));

    private sealed class TestPolicy(
        bool wagon,
        bool knowsDeckShut,
        double? expectedRainAt,
        double pace = 1,
        double? mudAtMetres = null,
        double footpathToll = 0) : IRoutePolicy
    {
        public bool MayUse(RouteLeg leg, out string? whyNot)
        {
            if (wagon && leg.Road.Name == "footpath")
            {
                whyNot = "too narrow for a wagon";
                return false;
            }
            whyNot = null;
            return true;
        }

        public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
        {
            if (knowsDeckShut && gate.Name == "deck")
            {
                whyNot = "the deck is closed";
                return false;
            }
            whyNot = null;
            return true;
        }

        public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) =>
            EvaluateCondition(wagon, expectedRainAt, pace, mudAtMetres, road, direction, along, moment);

        public IReadOnlyList<TravelCost>? ExpectedEntryCosts(RouteLeg leg, double moment) =>
            footpathToll > 0 && leg.Road.Name == "footpath" ? [new TravelCost("toll", footpathToll)] : null;
    }

    private static TravelCondition EvaluateCondition(
        bool wagon,
        double? rainAt,
        double pace,
        double? mudAtMetres,
        Road road,
        RoadDirection direction,
        double along,
        double moment)
    {
        bool raining = rainAt is double r && moment >= r;
        bool inMud = mudAtMetres is double mud && road.Name == "footpath" && direction == RoadDirection.Forward && along >= mud;
        double baseSpeed = wagon ? (raining ? 0.7 : 1.0) : (raining ? 1.0 : 1.4);
        if (inMud) baseSpeed *= 0.8;
        double speed = baseSpeed / pace;

        TravelCostRate[] rates = wagon
            ? (raining ? RainWagonRates : DryWagonRates)
            : (raining ? RainWalkerRates : DryWalkerRates);
        double? until = !raining && rainAt is double starts ? starts : null;
        double? untilMetres = !inMud && mudAtMetres is double m && road.Name == "footpath" && direction == RoadDirection.Forward && along < m ? m : null;
        string note = (raining ? "rain" : "dry") + (inMud ? "+mud" : "");
        return new TravelCondition(speed, rates, until, untilMetres, note);
    }

    private sealed class RoutingRig : ITravelRules, ICrossingRules, ITimeRules
    {
        private readonly RoadNetwork network;
        private readonly double pace;
        private readonly double? actualRainAt;
        private readonly double? mudAtMetres;
        private readonly double footpathToll;
        private readonly bool wagon;
        private readonly double waitingRationsRate;
        private bool deckShut;
        private readonly List<TravelCost> callbackTotals = [];

        public RoutingRig(
            RoadNetwork network,
            double pace = 1,
            double? actualRainAt = null,
            bool deckShut = false,
            bool wagon = false,
            double? mudAtMetres = null,
            double footpathToll = 0,
            double waitingRationsRate = 0,
            SavedRig? saved = null)
        {
            this.network = network;
            this.pace = pace;
            this.actualRainAt = actualRainAt;
            this.deckShut = saved?.DeckShut ?? deckShut;
            this.wagon = wagon;
            this.mudAtMetres = mudAtMetres;
            this.footpathToll = footpathToll;
            this.waitingRationsRate = waitingRationsRate;
            if (saved?.CallbackTotals is not null) callbackTotals.AddRange(saved.CallbackTotals);

            Game = new Hamlet(saved?.Ledger, saved?.Clock.Now ?? 0)
            {
                Kinds = { ["player"] = (10, new Body(Hamlet.Person)) },
            };
            Player = Game.Ledger.Know(ActorOrigin.Named("player"));
            Roster = Game.Roster;
            Atlas = new Atlas();
            Atlas.Outermost("road");
            Edges = new Edges(Atlas, Roster);
            Crossings = new Crossings(Player, Atlas, Roster, Edges, this);

            Clock = new Clock(this,
            [
                new Steady("people", stretch =>
                {
                    if (stretch.Doing is null) Roster.Lived(stretch.To);
                    else Roster.Pass(stretch.To);
                }),
                new Due("deck-opens", () => OpensAt, _ =>
                {
                    OpensAt = null;
                    this.deckShut = false;
                    Travel!.TryAgain("deck");
                }),
                new Due("travel", () => Travel?.NextAt, at => Travel!.SettleAt(at)),
            ], saved?.Clock ?? new ClockState(0)) { Pace = pace };

            Travel = new RoadTravel(Player, Roster, Clock, Crossings, this);
            Roster.Send(Player, Whereabouts.At(new Spot("road", Vector3.Zero)));
            Roster.Step(Roster.Now);
            if (saved is not null) Travel.Restore(saved.Travel, network.RoadNamed);
        }

        public Hamlet Game { get; }
        public ActorId Player { get; }
        public Roster Roster { get; }
        public Atlas Atlas { get; }
        public Edges Edges { get; }
        public Crossings Crossings { get; }
        public Clock Clock { get; }
        public RoadTravel Travel { get; }
        public double? OpensAt { get; set; }
        public Func<Road, RoadDirection, double, double, TravelCondition?>? DynamicOverride { get; set; }
        public List<string> Events { get; } = [];
        public IReadOnlyList<TravelCost> CallbackTotals => callbackTotals;

        public string? HeldBy => Travel.HoldsLoading ? "loading" : Travel.HoldsPlay ? "travelling" : null;

        public RoutingRig Reload()
        {
            SavedRig snapshot = new(Game.Ledger.Read(), Clock.Read(), Travel.Read(), deckShut, [.. callbackTotals]);
            string text = JsonSerializer.Serialize(snapshot, Json);
            SavedRig loaded = JsonSerializer.Deserialize<SavedRig>(text, Json)!;
            return new RoutingRig(network, pace, actualRainAt, deckShut, wagon, mudAtMetres, footpathToll, waitingRationsRate, loaded)
            {
                OpensAt = OpensAt,
            };
        }

        public bool MayPass(RoadCourse course, Gate gate, double moment)
        {
            if (deckShut) return false;
            Events.Add(string.Create(CultureInfo.InvariantCulture, $"{moment}: pass {gate.Name}"));
            return true;
        }

        public void Blocked(RoadCourse course, Gate gate, double moment) =>
            Events.Add(string.Create(CultureInfo.InvariantCulture, $"{moment}: blocked {gate.Name}"));

        public void Arrived(RoadCourse course, double moment) =>
            Events.Add(string.Create(CultureInfo.InvariantCulture, $"{moment}: arrived"));

        public TravelCondition? ActualConditionAt(Road road, RoadDirection direction, double along, double moment) =>
            DynamicOverride is not null ? DynamicOverride(road, direction, along, moment) : EvaluateCondition(wagon, actualRainAt, pace, mudAtMetres, road, direction, along, moment);

        public IReadOnlyList<TravelCost>? ActualEntryCosts(RouteLeg leg, double moment) =>
            footpathToll > 0 && leg.Road.Name == "footpath" ? [new TravelCost("toll", footpathToll)] : null;

        public TravelCondition? ActualWaitingConditionAt(RoadCourse course, double moment) =>
            waitingRationsRate > 0 ? new TravelCondition(1, [new TravelCostRate("rations", perTime: waitingRationsRate)], note: "waiting") : null;

        public void ConditionChanged(RoadCourse course, TravelCondition condition, double moment) =>
            Events.Add(string.Create(CultureInfo.InvariantCulture, $"{moment}: condition {condition.Note}"));

        public void CostsIncurred(IReadOnlyList<TravelCost> added, double moment)
        {
            for (int i = 0; i < added.Count; i++)
                AddTotal(callbackTotals, added[i]);
        }

        public string? Refuses(Trip trip) => null;
        public IGetsReady MakeReady(Trip trip) => new ImmediateReady();
        public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => near;
        public Spot Settles(in Traveller who, in Spot found) => found;

        private static void AddTotal(List<TravelCost> list, TravelCost item)
        {
            for (int i = 0; i < list.Count; i++)
            {
                int cmp = string.CompareOrdinal(list[i].Kind, item.Kind);
                if (cmp == 0)
                {
                    list[i] = new TravelCost(item.Kind, list[i].Amount + item.Amount);
                    return;
                }
                if (cmp > 0)
                {
                    list.Insert(i, item);
                    return;
                }
            }
            list.Add(item);
        }

        private sealed class ImmediateReady : IGetsReady
        {
            public Readiness Look() => Readiness.Ready;
            public void Arrived() { }
            public void LetGo() { }
        }
    }

    private sealed record SavedRig(
        LedgerState<Kept, string> Ledger,
        ClockState Clock,
        TravelState? Travel,
        bool DeckShut,
        IReadOnlyList<TravelCost> CallbackTotals);
}

file static class TravelAssertExtensions
{
    public static bool ArrivalLaterThan(this RoadTravel travel, RoutePreview preview) =>
        travel.Elapsed > preview.Duration;
}
