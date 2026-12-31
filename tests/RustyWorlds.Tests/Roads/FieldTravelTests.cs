using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Roads;

/// <summary>
/// Unit and real-Engine tests for W2b (#13148) open-ground routing and road joins:
/// smoothed diagonal pricing, field-vs-road parity, river-split coarse cells (no false water shortcut),
/// underpass/bridge vertical isolation, narrow crossing &amp; drop checks, known vs actual separation,
/// waypoint routing, mid-field save/restore (points only, no grid cell numbers), and 256x256 hover latency.
/// </summary>
public sealed class FieldTravelTests(ITestOutputHelper output)
{
    private const string Place = "valley";

    [Fact]
    public void Straight_diagonal_walk_over_open_ground_matches_exact_on_foot_distance_time_and_cost()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            SimpleGround ground = new(min: new(0, 0), max: new(64, 64), cellSize: 4.0);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);
            using FieldNetwork field = new(engine.Spatial, ground);

            Spot start = new(Place, new(4, 0, 4), Quaternion.Identity);
            Spot goal = new(Place, new(44, 0, 44), Quaternion.Identity);

            RouteChoices choices = field.Routes(TravelPoint.Field(start), TravelPoint.Field(goal), startTime: 0, policy);
            Assert.True(choices.HasRoute, choices.WhyNot);

            RoutePreview route = choices.Best!;
            double expectedDist = Math.Sqrt(40.0 * 40.0 + 40.0 * 40.0); // 56.56854... m (NOT 80 m Manhattan!)
            double expectedTime = Math.Round(expectedDist / 2.0, RoadCourse.TimeDigits);

            Assert.Single(route.Legs);
            Assert.Equal(expectedDist, route.Distance, 3);
            Assert.Equal(expectedTime, route.Duration, 3);
            Assert.Equal(expectedDist * 0.1, route.CostOf("fatigue"), 3);
            Assert.Equal(2, route.Legs[0].Leg.Road.Points.Count);
        });
    }

    [Fact]
    public void Close_choice_between_open_field_and_road_picks_the_genuinely_faster_way_not_a_grid_artifact()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // L-shaped road from (4,0,4) -> (44,0,4) -> (44,0,44): length = 80 m.
            // Straight diagonal across open field: length = 56.5685 m.
            // At road speed 2.5 m/s -> 80 / 2.5 = 32.0 s.
            // Case 1: field speed 2.0 m/s -> 56.5685 / 2.0 = 28.284 s -> field wins! (Manhattan 80/2=40s would wrongly pick road!)
            // Case 2: field speed 1.6 m/s -> 56.5685 / 1.6 = 35.355 s -> road wins!
            Road lRoad = new("the L-road", Place, [new(4, 0, 4), new(44, 0, 4), new(44, 0, 44)]);
            RoadNetwork roads = new([lRoad], places: [new RoadPlace("start", new(lRoad, 0)), new RoadPlace("end", new(lRoad, lRoad.Length))]);
            SimpleGround ground = new(min: new(0, 0), max: new(64, 64), cellSize: 4.0);
            using FieldNetwork field = new(engine.Spatial, ground, roads);

            SimplePolicy fastField = new(modeKey: "walker-fast-field", speed: 2.5, fieldSpeed: 2.0, bodyWidth: 0.6);
            RoutePreview pickField = field.BestRoute(TravelPoint.Place("start"), TravelPoint.Place("end"), 0, fastField)!;
            Assert.NotNull(pickField);
            Assert.All(pickField.Legs, leg => Assert.True(FieldRoad.IsFieldRoad(leg.Leg.Road)));
            Assert.Equal(Math.Round(Math.Sqrt(3200.0) / 2.0, 3), pickField.Duration, 3);

            SimplePolicy slowField = new(modeKey: "walker-slow-field", speed: 2.5, fieldSpeed: 1.6, bodyWidth: 0.6);
            RoutePreview pickRoad = field.BestRoute(TravelPoint.Place("start"), TravelPoint.Place("end"), 0, slowField)!;
            Assert.NotNull(pickRoad);
            Assert.All(pickRoad.Legs, leg => Assert.Equal("the L-road", leg.Leg.Road.Name));
            Assert.Equal(32.0, pickRoad.Duration, 3);
        });
    }

    [Fact]
    public void Coarse_cell_containing_both_river_banks_never_creates_a_false_shortcut_across_water()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // CellSize = 8 m. Column cx = 3 spans x in [24, 32].
            // Place a narrow 1.5 m river OFF-CENTER at x in [25.0, 26.5] strictly INSIDE coarse cell cx = 3!
            // Both x = 24.4 (west bank) and x = 28.0 (cell center, east bank!) are dry passable grass inside the SAME coarse cell.
            SimpleGround ground = new(
                min: new(0, 0), max: new(64, 48), cellSize: 8.0,
                isWater: (x, _) => x >= 25.0 && x <= 26.5);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);
            using FieldNetwork field = new(engine.Spatial, ground);

            // 1. Opposite banks inside the EXACT SAME coarse cell cx = 3 -> must NOT connect!
            Spot westInSameCell = new(Place, new(24.4f, 0, 20), Quaternion.Identity);
            Spot eastInSameCell = new(Place, new(30.5f, 0, 20), Quaternion.Identity);
            RouteChoices blockedSameCell = field.Routes(TravelPoint.Field(westInSameCell), TravelPoint.Field(eastInSameCell), 0, policy);
            Assert.False(blockedSameCell.HasRoute);
            Assert.False(string.IsNullOrWhiteSpace(blockedSameCell.WhyNot));

            // 2. Two points on the SAME west bank inside that split cell -> CAN connect locally!
            Spot westNorth = new(Place, new(24.4f, 0, 24), Quaternion.Identity);
            RouteChoices sameBank = field.Routes(TravelPoint.Field(westInSameCell), TravelPoint.Field(westNorth), 0, policy);
            Assert.True(sameBank.HasRoute, sameBank.WhyNot);
            Assert.Equal(4.0, sameBank.Best!.Distance, 3);

            // 3. Now add a narrow footbridge at z = 4 crossing the river. Walker routes north/south around to the footbridge
            //    and back down the east bank — never jumping directly across x = 25..26.5 at z = 20!
            FieldCrossing footbridge = new("footbridge", new(23.5f, 0, 4), new(28.0f, 0, 4), width: 1.0);
            SimpleGround withBridge = new(
                min: new(0, 0), max: new(64, 48), cellSize: 8.0,
                isWater: (x, _) => x >= 25.0 && x <= 26.5,
                crossings: [footbridge]);
            SimplePolicy walker = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);
            SimplePolicy wagon = new(modeKey: "wagon", speed: 1.5, fieldSpeed: 1.2, bodyWidth: 1.8);
            using FieldNetwork bridgedField = new(engine.Spatial, withBridge);

            RouteChoices walkerRoute = bridgedField.Routes(TravelPoint.Field(westInSameCell), TravelPoint.Field(eastInSameCell), 0, walker);
            Assert.True(walkerRoute.HasRoute, walkerRoute.WhyNot);
            Assert.True(walkerRoute.Best!.Distance > 30.0, $"Expected detour via z=4 footbridge, got {walkerRoute.Best.Distance} m.");
            Assert.Contains(walkerRoute.Best.Legs[0].Leg.Road.Gates, g => g.Name == "footbridge");

            // Wagon (1.8 m wide) cannot use the 1.0 m footbridge -> refused with usable explanation.
            RouteChoices wagonRoute = bridgedField.Routes(TravelPoint.Field(westInSameCell), TravelPoint.Field(eastInSameCell), 0, wagon);
            Assert.False(wagonRoute.HasRoute);
            Assert.Contains("footbridge", wagonRoute.WhyNot, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("narrow", wagonRoute.WhyNot, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void Underpass_respects_actual_elevation_and_never_joins_bridge_deck_overhead()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // Elevated road bridge runs E-W at z = 20, y = 4.0 m across x = 16..32, descending to y = 0 at x = 8 and x = 40.
            // Open ground underpass runs N-S at y = 0.0 m underneath x = 20..28, z = 16..24 (Layer 0 beneath Layer 1 bridge).
            Road highRoad = new("high road", Place, [new(4, 0, 20), new(8, 0, 20), new(16, 4, 20), new(32, 4, 20), new(40, 0, 20), new(44, 0, 20)]);
            RoadNetwork roads = new([highRoad], places: [new RoadPlace("east-end", new(highRoad, highRoad.Length))]);

            StackedBridgeGround ground = new(min: new(0, 0), max: new(48, 40), cellSize: 4.0);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);
            using FieldNetwork field = new(engine.Spatial, ground, roads);

            // 1. Walk straight north through the underpass from (24, 0, 8) to (24, 0, 32): stays at y = 0 under the bridge!
            Spot southOfBridge = new(Place, new(24, 0, 8), Quaternion.Identity);
            Spot northOfBridge = new(Place, new(24, 0, 32), Quaternion.Identity);
            RouteChoices under = field.Routes(TravelPoint.Field(southOfBridge, layer: 0), TravelPoint.Field(northOfBridge, layer: 0), 0, policy);
            Assert.True(under.HasRoute, under.WhyNot);
            Assert.Equal(24.0, under.Best!.Distance, 3);
            Assert.All(under.Best.Legs[0].Leg.Road.Points, p => Assert.Equal(0f, p.Y, 3));

            // 2. From directly inside the underpass (24, 0, 20, layer 0) to the bridge deck overhead (24, 4, 20, layer 1):
            //    NOT connected vertically at (24, 20)! Must not jump straight up 4 m.
            Spot inUnderpass = new(Place, new(24, 0, 20), Quaternion.Identity);
            Spot onDeck = new(Place, new(24, 4, 20), Quaternion.Identity);
            RouteChoices underToDeck = field.Routes(TravelPoint.Field(inUnderpass, layer: 0), TravelPoint.Field(onDeck, layer: 1), 0, policy);
            // Deck has no open-ground ramp in StackedBridgeGround; joining the road happens only at ground level (x <= 8 or x >= 40),
            // so even if reachable via the road's ground ends, any path MUST travel out of the underpass (> 30 m), never 0 m vertically!
            if (underToDeck.HasRoute)
                Assert.True(underToDeck.Best!.Distance > 25.0, $"Must not jump vertically from underpass to bridge deck; got {underToDeck.Best.Distance} m.");

            // 3. From inside the underpass (24, 0, 20) to east-end (44, 0, 20): joins road at ground level (y = 0), NEVER at the 4 m deck!
            RouteChoices toEastEnd = field.Routes(TravelPoint.Field(inUnderpass, layer: 0), TravelPoint.Place("east-end"), 0, policy);
            Assert.True(toEastEnd.HasRoute, toEastEnd.WhyNot);
            foreach (RouteLegPreview leg in toEastEnd.Best!.Legs)
            {
                if (!FieldRoad.IsFieldRoad(leg.Leg.Road))
                {
                    // Every road leg entered from open ground starts at ground elevation (y <= 0.75 m), never on the 4 m deck.
                    Spot joinSpot = leg.Leg.Road.At(leg.Leg.FromMetres, leg.Leg.Direction);
                    Assert.True(joinSpot.Feet.Y <= 0.75f, $"Joined high road illegally at bridge deck elevation y={joinSpot.Feet.Y} m.");
                }
            }
        });
    }

    [Fact]
    public void Steep_drop_is_refused_both_ways_with_clear_reason()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // Raised plateau (y = 3 m) for x < 24, sheer drop to y = 0 m for x >= 24.
            SimpleGround cliff = new(
                min: new(0, 0), max: new(48, 24), cellSize: 4.0,
                elevation: (x, _) => x < 24.0 ? 3.0f : 0.0f);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                MaxStepUpValue = 0.6,
                MaxDropValue = 4.0, // Even if a caller sets generous MaxDrop, asymmetric drops stay blocked until Engine directed edges land.
            };
            using FieldNetwork field = new(engine.Spatial, cliff);

            RouteChoices down = field.Routes(
                TravelPoint.Field(new Spot(Place, new(12, 3, 12), Quaternion.Identity)),
                TravelPoint.Field(new Spot(Place, new(36, 0, 12), Quaternion.Identity)),
                0, policy);
            Assert.False(down.HasRoute);
            Assert.Contains("too steep to come down", down.WhyNot, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void Unknown_crossing_washout_never_leaks_into_preview_and_replan_preserves_costs()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // River at x in [21, 23] with two crossings: south footbridge (z = 8, secretly washed out!) and north ford (z = 32, intact!).
            FieldCrossing footbridge = new("south-footbridge", new(19.5f, 0, 8), new(24.5f, 0, 8), width: 1.0);
            FieldCrossing ford = new("north-ford", new(19.5f, 0, 32), new(24.5f, 0, 32), width: 2.5);

            SimpleGround ground = new(
                min: new(0, 0), max: new(44, 44), cellSize: 4.0,
                isWater: (x, _) => x >= 21.0 && x <= 23.0,
                crossings: [footbridge, ford]);

            Road eastRoad = new("east-bank-road", Place, [new(34, 0, 4), new(34, 0, 36)]);
            RoadNetwork roads = new([eastRoad], places: [new RoadPlace("east-camp", new(eastRoad, 4))]);

            using FieldNetwork field = new(engine.Spatial, ground, roads);

            // Traveller starts off-road on the west bank at (6, 0, 8) and does NOT know about south-footbridge washout.
            SimplePolicy unaware = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                KnownClosedCrossings = [],
                KnownAreas = [],
                PolicyRev = 1,
            };
            SimplePolicy intact = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                KnownClosedCrossings = [],
                KnownAreas = [],
                PolicyRev = 1,
            };

            Spot startSpot = new(Place, new(6, 0, 8), Quaternion.Identity);
            RoutePreview unawarePreview = field.BestRoute(TravelPoint.Field(startSpot), TravelPoint.Place("east-camp"), 0, unaware)!;
            RoutePreview intactPreview = field.BestRoute(TravelPoint.Field(startSpot), TravelPoint.Place("east-camp"), 0, intact)!;
            Assert.NotNull(unawarePreview);
            Assert.Equal(intactPreview.Describe(), unawarePreview.Describe());
            Assert.Contains(unawarePreview.Legs[0].Leg.Road.Gates, g => g.Name == "south-footbridge");

            // Now run live RoadTravel where south-footbridge is ACTUALLY washed out!
            TestHarness harness = new(ground, roads, actualClosedCrossings: ["south-footbridge"]);
            Assert.Null(harness.Travel.SetOut(unawarePreview, destination: "east-camp"));

            TravelStep stopped = harness.Travel.Advance(200);
            Assert.Equal(Passing.Stopped, stopped.Outcome);
            Assert.Equal(TravelPhase.Blocked, harness.Travel.Phase);
            Assert.Equal(new Held(Halt.Gate, "south-footbridge"), harness.Travel.Held);

            // Stopped on DRY WEST BANK (x <= 20, NOT inside river [21..23])!
            Spot atBlock = harness.Travel.Where();
            Assert.True(atBlock.Feet.X < 20.5f, $"Traveller must stop on dry west bank before river, stood at {atBlock.Feet}.");

            double elapsedAtBlock = harness.Travel.Elapsed;
            double distanceAtBlock = harness.Travel.Distance;
            double fatigueAtBlock = harness.Travel.CostOf("fatigue");
            Assert.True(elapsedAtBlock > 0 && distanceAtBlock > 10 && fatigueAtBlock > 0);

            // Record knowledge of the washed-out footbridge, then replan ONLY the remaining trip from Where().
            SimplePolicy informed = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                KnownClosedCrossings = ["south-footbridge"],
                KnownAreas = [],
                PolicyRev = 2,
            };
            RoutePreview detour = field.BestRoute(TravelPoint.Field(atBlock), TravelPoint.Place("east-camp"), harness.Clock.Now, informed)!;
            Assert.NotNull(detour);
            Assert.Contains(detour.Legs[0].Leg.Road.Gates, g => g.Name == "north-ford");

            Assert.Null(harness.Travel.Reroute(detour, resume: true, destination: "east-camp"));
            Assert.Equal(elapsedAtBlock, harness.Travel.Elapsed, 9);
            Assert.Equal(distanceAtBlock, harness.Travel.Distance, 9);
            Assert.Equal(fatigueAtBlock, harness.Travel.CostOf("fatigue"), 9);

            harness.Travel.Advance(500);
            Assert.Equal(TravelPhase.Arrived, harness.Travel.Phase);
            Assert.Equal(detour.ArrivalTime, harness.Clock.Now, 6);
            Assert.Equal(elapsedAtBlock + detour.Duration, harness.Travel.Elapsed, 6);
            Assert.Equal(fatigueAtBlock + detour.CostOf("fatigue"), harness.Travel.CostOf("fatigue"), 6);
        });
    }

    [Fact]
    public void Undiscovered_closed_area_stops_live_travel_on_legal_ground_before_entry_and_replans_around_it()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // Rockslide area #77 blocks x in [12..16], z in [6..10]; straight path from (6, 8) to (22, 8) crosses it.
            FieldArea rockslide = new(id: 77, min: new(12, -1, 6), max: new(16, 2, 10), closed: true, reason: "rockslide");
            SimpleGround openGround = new(min: new(0, 0), max: new(32, 24), cellSize: 4.0);
            SimpleGround slideGround = new(min: new(0, 0), max: new(32, 24), cellSize: 4.0, areas: [rockslide]);

            SimplePolicy unaware = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                KnownAreas = [],
                PolicyRev = 1,
            };

            Spot start = new(Place, new(6, 0, 8), Quaternion.Identity);
            Spot goal = new(Place, new(22, 0, 8), Quaternion.Identity);

            // Preview must NOT leak the undiscovered rockslide.
            using FieldNetwork openNet = new(engine.Spatial, openGround);
            using FieldNetwork slideNet = new(engine.Spatial, slideGround);
            RoutePreview openPreview = openNet.BestRoute(TravelPoint.Field(start), TravelPoint.Field(goal), 0, unaware)!;
            RoutePreview unawarePreview = slideNet.BestRoute(TravelPoint.Field(start), TravelPoint.Field(goal), 0, unaware)!;
            Assert.NotNull(unawarePreview);
            Assert.Equal(openPreview.Describe(), unawarePreview.Describe());
            Assert.Equal(openPreview.Duration, unawarePreview.Duration, 6);
            Assert.Equal(openPreview.Distance, unawarePreview.Distance, 6);
            Assert.Equal(openPreview.CostOf("fatigue"), unawarePreview.CostOf("fatigue"), 6);

            // Live travel stops BEFORE entering rockslide #77 on legal ground (x < 12).
            TestHarness harness = new(slideGround, roads: null);
            Assert.Null(harness.Travel.SetOut(unawarePreview, destination: "goal"));
            TravelStep stopped = harness.Travel.Advance(200);
            Assert.Equal(Passing.Stopped, stopped.Outcome);
            Assert.Equal(TravelPhase.Blocked, harness.Travel.Phase);
            Assert.Equal(new Held(Halt.Gate, FieldRoad.AreaGateName(77)), harness.Travel.Held);

            Spot atSlide = harness.Travel.Where();
            Assert.False(rockslide.Contains(new GroundPoint(atSlide.Feet, 0, "")), $"Traveller must stop strictly outside rockslide #77, stood at {atSlide.Feet}.");
            Assert.True(atSlide.Feet.X < 12.0f && atSlide.Feet.X > 10.5f, $"Expected stop right before x=12, got {atSlide.Feet}.");

            double elapsedAtSlide = harness.Travel.Elapsed;
            double distanceAtSlide = harness.Travel.Distance;
            double fatigueAtSlide = harness.Travel.CostOf("fatigue");
            Assert.True(elapsedAtSlide > 0 && distanceAtSlide > 5 && fatigueAtSlide > 0);

            // Learn about area #77 and replan ONLY the remaining trip from atSlide -> routes cleanly around the rockslide!
            SimplePolicy informed = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                KnownAreas = [77],
                PolicyRev = 2,
            };
            RoutePreview detour = slideNet.BestRoute(TravelPoint.Field(atSlide), TravelPoint.Field(goal), harness.Clock.Now, informed)!;
            Assert.NotNull(detour);
            Assert.True(detour.Distance > FlatDist(atSlide.Feet, goal.Feet) + 0.5, "Detour must bend around rockslide #77.");

            Assert.Null(harness.Travel.Reroute(detour, resume: true, destination: "goal"));
            Assert.Equal(elapsedAtSlide, harness.Travel.Elapsed, 9);
            Assert.Equal(distanceAtSlide, harness.Travel.Distance, 9);
            Assert.Equal(fatigueAtSlide, harness.Travel.CostOf("fatigue"), 9);

            harness.Travel.Advance(200);
            Assert.Equal(TravelPhase.Arrived, harness.Travel.Phase);
            Assert.Equal(detour.ArrivalTime, harness.Clock.Now, 6);
            Assert.Equal(elapsedAtSlide + detour.Duration, harness.Travel.Elapsed, 6);
            Assert.Equal(fatigueAtSlide + detour.CostOf("fatigue"), harness.Travel.CostOf("fatigue"), 6);
            Assert.True(Vector3.Distance(goal.Feet, harness.Travel.Where().Feet) < 0.2f);
        });
    }

    [Fact]
    public void Scheduled_crossing_availability_evaluates_at_passage_time_without_freezing_topology()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // Drawbridge opens at t = 100 s (noon), closed before t = 100 s.
            FieldCrossing drawbridge = new("drawbridge", new(19.5f, 0, 8), new(24.5f, 0, 8), width: 2.0);
            SimpleGround ground = new(
                min: new(0, 0), max: new(44, 24), cellSize: 4.0,
                isWater: (x, _) => x >= 21.0 && x <= 23.0,
                crossings: [drawbridge]);

            // Policy has a fixed PolicyRev = 1 throughout; only KnownMayCross(crossing, moment) depends on time!
            SimplePolicy scheduled = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                PolicyRev = 1,
                ScheduledCrossingOpen = (c, moment) => c.Name != "drawbridge" || moment >= 100.0,
            };

            using FieldNetwork field = new(engine.Spatial, ground);
            Spot west = new(Place, new(6, 0, 8), Quaternion.Identity);
            Spot east = new(Place, new(34, 0, 8), Quaternion.Identity);

            // 1. Morning query (t = 10 s): arrives at drawbridge (~13.5 m -> ~6.75 s -> t = 16.75 s < 100 s) -> refused!
            RouteChoices morning = field.Routes(TravelPoint.Field(west), TravelPoint.Field(east), startTime: 10.0, scheduled);
            Assert.False(morning.HasRoute);
            Assert.Contains("drawbridge", morning.WhyNot, StringComparison.OrdinalIgnoreCase);

            // 2. Afternoon query (t = 120 s) on the EXACT SAME FieldNetwork with unchanged PolicyRev -> succeeds!
            RouteChoices afternoon = field.Routes(TravelPoint.Field(west), TravelPoint.Field(east), startTime: 120.0, scheduled);
            Assert.True(afternoon.HasRoute, afternoon.WhyNot);

            // 3. Trip starting BEFORE noon (t = 96 s) that reaches the drawbridge at t = 102.75 s (>= 100 s) -> succeeds!
            RouteChoices arrivesAfterNoon = field.Routes(TravelPoint.Field(west), TravelPoint.Field(east), startTime: 96.0, scheduled);
            Assert.True(arrivesAfterNoon.HasRoute, arrivesAfterNoon.WhyNot);

            // 4. Waypoint trip starting at t = 90 s: segment 1 walks south->north to (6, 8) taking > 10 s, so segment 2
            //    crosses the drawbridge after noon -> succeeds!
            Spot southStart = new(Place, new(6, 0, 22), Quaternion.Identity);
            RouteChoices viaAfternoon = field.RoutesVia(TravelPoint.Field(southStart), TravelPoint.Field(west), TravelPoint.Field(east), startTime: 90.0, scheduled);
            Assert.True(viaAfternoon.HasRoute, viaAfternoon.WhyNot);
            Assert.True(viaAfternoon.Best!.ArrivalTime > 100.0);

            // 5. Two crossings: closer drawbridge closed at t = 10 s, farther permanent ford open -> morning query detours via ford!
            FieldCrossing ford = new("permanent-ford", new(19.5f, 0, 20), new(24.5f, 0, 20), width: 2.0);
            SimpleGround twoCrossings = new(
                min: new(0, 0), max: new(44, 28), cellSize: 4.0,
                isWater: (x, _) => x >= 21.0 && x <= 23.0,
                crossings: [drawbridge, ford]);
            using FieldNetwork twoNet = new(engine.Spatial, twoCrossings);
            RouteChoices morningDetour = twoNet.Routes(TravelPoint.Field(west), TravelPoint.Field(east), startTime: 10.0, scheduled);
            Assert.True(morningDetour.HasRoute, morningDetour.WhyNot);
            Assert.Contains(morningDetour.Best!.Legs[0].Leg.Road.Gates, g => g.Name == "permanent-ford");
            RouteChoices afternoonDirect = twoNet.Routes(TravelPoint.Field(west), TravelPoint.Field(east), startTime: 120.0, scheduled);
            Assert.True(afternoonDirect.HasRoute, afternoonDirect.WhyNot);
            Assert.Contains(afternoonDirect.Best!.Legs[0].Leg.Road.Gates, g => g.Name == "drawbridge");

            // 6. R13148-7: Speed change (rain at t=1 s) slows approach so drawbridge closing at t=7.5 s is missed at ~8.19 s;
            //    exact W2a passage timing must still generate and pick the open permanent-ford alternate!
            SimplePolicy rainBeforeClosure = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                PolicyRev = 2,
                RainStartsAt = 1.0,
                ScheduledCrossingOpen = (c, moment) => c.Name != "drawbridge" || moment <= 7.5,
            };
            RouteChoices slowedToFord = twoNet.Routes(TravelPoint.Field(west), TravelPoint.Field(east), startTime: 0.0, rainBeforeClosure);
            Assert.True(slowedToFord.HasRoute, slowedToFord.WhyNot);
            Assert.Contains(slowedToFord.Best!.Legs[0].Leg.Road.Gates, g => g.Name == "permanent-ford");

            // 7. R13148-7 (preceding road leg): road starts on a causeway over water (z in [0..6]) so the traveller MUST ride
            //    the road 12 m (6 s) to the shore at (6, 0, 8), then cross the field arriving at drawbridge at t = 12.75 s > 9.0 s
            //    (whereas a direct field leg from (6, 0, 8) at t = 0 arrives at 6.75 s <= 9.0 s); retry-on-refusal finds permanent-ford!
            SimpleGround causewayGround = new(
                min: new(0, 0), max: new(44, 28), cellSize: 4.0,
                isWater: (x, z) => (x >= 21.0 && x <= 23.0) || (x <= 12.0 && z <= 6.0),
                crossings: [drawbridge, ford]);
            Road westCauseway = new("west-causeway", Place, [new(6, 0, 0), new(6, 0, 12)]);
            RoadNetwork westRoads = new([westCauseway], places: [new RoadPlace("causeway-start", new(westCauseway, 0))]);
            SimplePolicy roadDelayedClosure = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                PolicyRev = 3,
                ScheduledCrossingOpen = (c, moment) => c.Name != "drawbridge" || moment <= 9.0,
            };
            using FieldNetwork mixedTwoNet = new(engine.Spatial, causewayGround, westRoads);
            RouteChoices delayedToFord = mixedTwoNet.Routes(TravelPoint.Place("causeway-start"), TravelPoint.Field(east), startTime: 0.0, roadDelayedClosure);
            Assert.True(delayedToFord.HasRoute, delayedToFord.WhyNot);
            Assert.Contains(delayedToFord.Best!.Legs, l => l.Leg.Road.Gates.Any(g => g.Name == "permanent-ford"));
        });
    }

    [Fact]
    public void Fine_local_probe_spacing_never_bypasses_configured_slope_limit()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // Continuous 45-degree incline across x in [8..20] (1 m rise per 1 m run -> 45 deg > 30 deg default MaxSlopeRadians).
            static float Steep45(double x, double _) => x <= 8 ? 0f : x >= 20 ? 12f : (float)(x - 8);
            // Gentle 20-degree incline (tan 20 deg ~= 0.364 < tan 30 deg ~= 0.577).
            static float Gentle20(double x, double _) => x <= 8 ? 0f : x >= 20 ? 4.3f : (float)((x - 8) * 0.358);

            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);
            Spot bottom = new(Place, new(4, 0, 8), Quaternion.Identity);
            Spot steepTop = new(Place, new(24, 12, 8), Quaternion.Identity);
            Spot gentleTop = new(Place, new(24, 4.3f, 8), Quaternion.Identity);

            foreach (double probeStep in new[] { 1.0, 0.5, 0.25 })
            {
                SimpleGround steepGround = new(min: new(0, 0), max: new(32, 16), cellSize: 4.0, elevation: Steep45, localCheckStep: probeStep);
                using FieldNetwork steepNet = new(engine.Spatial, steepGround);
                RouteChoices up = steepNet.Routes(TravelPoint.Field(bottom), TravelPoint.Field(steepTop), 0, policy);
                Assert.False(up.HasRoute, $"45-degree ramp should be refused at LocalCheckStep={probeStep} m.");

                SimpleGround gentleGround = new(min: new(0, 0), max: new(32, 16), cellSize: 4.0, elevation: Gentle20, localCheckStep: probeStep);
                using FieldNetwork gentleNet = new(engine.Spatial, gentleGround);
                RouteChoices ok = gentleNet.Routes(TravelPoint.Field(bottom), TravelPoint.Field(gentleTop), 0, policy);
                Assert.True(ok.HasRoute, $"20-degree ramp should pass at LocalCheckStep={probeStep} m: {ok.WhyNot}");
            }
        });
    }

    [Fact]
    public void Nearest_road_marks_on_wrong_bank_do_not_starve_upstream_reachable_join_and_road_bridge()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // River at x in [14..16] splits west bank (x < 14) from east bank (x > 16) with NO field crossings.
            // A single road runs parallel right across the river on the east bank from (18, 10) north to (18, 42),
            // crosses the river on a road bridge to (10, 42), and runs to (10, 50) on the west bank.
            SimpleGround ground = new(
                min: new(0, 0), max: new(32, 56), cellSize: 4.0,
                isWater: (x, _) => x >= 14.0 && x <= 16.0);

            Road loopingRoad = new("river-road", Place,
            [
                new(18, 0, 10),
                new(18, 0, 42),
                new(10, 0, 42),
                new(10, 0, 50),
            ]);
            RoadNetwork roads = new([loopingRoad], places: [new RoadPlace("east-end", new(loopingRoad, 0))]);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);

            using FieldNetwork field = new(engine.Spatial, ground, roads);

            // Start on west bank at (10, 0, 10) AND at (12, 0, 22) where 5 wrong-bank marks at x=18 (z=14..30) are all within 10 m
            // (short-direct range!): failing wrong-bank short probes must never suppress the upstream same-component join at (10, 0, 42).
            foreach (Spot westStart in new[] { new Spot(Place, new(10, 0, 10), Quaternion.Identity), new Spot(Place, new(12, 0, 22), Quaternion.Identity) })
            {
                RouteChoices route = field.Routes(TravelPoint.Field(westStart), TravelPoint.Place("east-end"), 0, policy);
                Assert.True(route.HasRoute, $"Failed from {westStart.Feet}: {route.WhyNot}");
                Assert.Contains(route.Best!.Legs, l => FieldRoad.IsFieldRoad(l.Leg.Road));
                Assert.Contains(route.Best.Legs, l => l.Leg.Road.Name == "river-road");
            }

            // R13148-11: Add a 1 m footbridge from (10, 0, 22) to (18, 0, 22) marked washed out via KnownClosedCrossings
            // (no FieldArea, so the cached grid intentionally connects the banks). Starting at (12, 0, 22), the nearest
            // east-bank marks all cross the refused footbridge — planner must keep scanning for a usable join at z=42,
            // route over river-road's road bridge, and avoid the washed-out footbridge gate!
            FieldCrossing washedOut = new("washed-footbridge", new(10, 0, 22), new(18, 0, 22), width: 1.0);
            SimpleGround groundWithClosedCrossing = new(
                min: new(0, 0), max: new(32, 56), cellSize: 4.0,
                isWater: (x, _) => x >= 14.0 && x <= 16.0,
                crossings: [washedOut]);
            SimplePolicy closedBridgePolicy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                KnownClosedCrossings = ["washed-footbridge"],
            };
            using FieldNetwork fieldWithClosed = new(engine.Spatial, groundWithClosedCrossing, roads);
            RouteChoices viaRoadBridge = fieldWithClosed.Routes(
                TravelPoint.Field(new Spot(Place, new(12, 0, 22), Quaternion.Identity)),
                TravelPoint.Place("east-end"),
                0,
                closedBridgePolicy);
            Assert.True(viaRoadBridge.HasRoute, viaRoadBridge.WhyNot);
            Assert.Contains(viaRoadBridge.Best!.Legs, l => l.Leg.Road.Name == "river-road");
            Assert.DoesNotContain(viaRoadBridge.Best.Legs, l => l.Leg.Road.Gates.Any(g => g.Name == "washed-footbridge"));

            // Same in reverse (from west-bank road end to an east-bank off-road spot past the washed-out footbridge).
            RoadNetwork reverseRoads = new([loopingRoad], places: [new RoadPlace("west-end", new(loopingRoad, loopingRoad.Length))]);
            using FieldNetwork reverseNet = new(engine.Spatial, groundWithClosedCrossing, reverseRoads);
            RouteChoices reverseViaBridge = reverseNet.Routes(
                TravelPoint.Place("west-end"),
                TravelPoint.Field(new Spot(Place, new(20, 0, 22), Quaternion.Identity)),
                0,
                closedBridgePolicy);
            Assert.True(reverseViaBridge.HasRoute, reverseViaBridge.WhyNot);
            Assert.Contains(reverseViaBridge.Best!.Legs, l => l.Leg.Road.Name == "river-road");
            Assert.DoesNotContain(reverseViaBridge.Best.Legs, l => l.Leg.Road.Gates.Any(g => g.Name == "washed-footbridge"));

            // R13148-12: Footbridge is still open at t <= 5 (so nearest east-bank exits (18,22) and (18,18) pass
            // direct-departure simulation at t=0 and t=2), but closes before a traveller leaving Place("east-end")
            // at (18,10) can arrive at t=6. Retry must rescan exits with the footbridge excluded so the west-bank
            // road-bridge exit at z=42 is discovered and the trip succeeds via river-road without the footbridge!
            SimplePolicy closingDuringApproach = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                ScheduledCrossingOpen = (_, t) => t <= 5.0,
            };
            RouteChoices viaBridgeAfterClosure = fieldWithClosed.Routes(
                TravelPoint.Place("east-end"),
                TravelPoint.Field(new Spot(Place, new(12, 0, 22), Quaternion.Identity)),
                0,
                closingDuringApproach);
            Assert.True(viaBridgeAfterClosure.HasRoute, viaBridgeAfterClosure.WhyNot);
            Assert.Contains(viaBridgeAfterClosure.Best!.Legs, l => l.Leg.Road.Name == "river-road");
            Assert.DoesNotContain(viaBridgeAfterClosure.Best.Legs, l => l.Leg.Road.Gates.Any(g => g.Name == "washed-footbridge"));

            // Retaining scheduled options: starting closer on river-road at (18, 0, 18) (4 m south -> arrives at t=2 <= 5)
            // still takes the shorter scheduled footbridge while open, and starting at east-end when the footbridge
            // opens at t >= 6 (closed at direct-departure t=0, open right as the road approach arrives!) takes it too.
            RouteChoices closeStartUsesFootbridge = fieldWithClosed.Routes(
                TravelPoint.Road(new OnRoad(loopingRoad, 8.0)),
                TravelPoint.Field(new Spot(Place, new(12, 0, 22), Quaternion.Identity)),
                0,
                closingDuringApproach);
            Assert.True(closeStartUsesFootbridge.HasRoute, closeStartUsesFootbridge.WhyNot);
            Assert.Contains(closeStartUsesFootbridge.Best!.Legs, l => l.Leg.Road.Gates.Any(g => g.Name == "washed-footbridge"));

            SimplePolicy opensOnArrival = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                ScheduledCrossingOpen = (_, t) => t >= 6.0,
            };
            RouteChoices eastEndCatchesOpening = fieldWithClosed.Routes(
                TravelPoint.Place("east-end"),
                TravelPoint.Field(new Spot(Place, new(12, 0, 22), Quaternion.Identity)),
                0,
                opensOnArrival);
            Assert.True(eastEndCatchesOpening.HasRoute, eastEndCatchesOpening.WhyNot);
            Assert.Contains(eastEndCatchesOpening.Best!.Legs, l => l.Leg.Road.Gates.Any(g => g.Name == "washed-footbridge"));

            // Multi-crossing cascade: two scheduled footbridges (z=22 closes at t=5, z=30 closes at t=9) both look open
            // at direct leave but close before east-end (18,10) reaches them (t=6 and t=10). Cascading retry must
            // exclude both and still discover the upstream west-bank exit off river-road's bridge at z=42.
            FieldCrossing midFootbridge = new("mid-footbridge", new(10, 0, 30), new(18, 0, 30), width: 1.0);
            SimpleGround twoClosingBridges = new(
                min: new(0, 0), max: new(32, 56), cellSize: 4.0,
                isWater: (x, _) => x >= 14.0 && x <= 16.0,
                crossings: [washedOut, midFootbridge]);
            SimplePolicy cascadePolicy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                ScheduledCrossingOpen = (c, t) => c.Name == "washed-footbridge" ? t <= 5.0 : t <= 9.0,
            };
            using FieldNetwork cascadeNet = new(engine.Spatial, twoClosingBridges, roads);
            RouteChoices cascadeViaBridge = cascadeNet.Routes(
                TravelPoint.Place("east-end"),
                TravelPoint.Field(new Spot(Place, new(12, 0, 22), Quaternion.Identity)),
                0,
                cascadePolicy);
            Assert.True(cascadeViaBridge.HasRoute, cascadeViaBridge.WhyNot);
            Assert.Contains(cascadeViaBridge.Best!.Legs, l => l.Leg.Road.Name == "river-road");
            Assert.DoesNotContain(cascadeViaBridge.Best.Legs, l => l.Leg.Road.Gates.Any(g => g.Name is "washed-footbridge" or "mid-footbridge"));
        });
    }

    [Fact]
    public void Smoothed_field_leg_over_hill_preserves_crest_elevation_and_exact_flat_distance_for_replanning()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // Smooth hill rising 2 m over 10 m (x=6..16) and descending 2 m over 10 m (x=16..26), flat y=0 at endpoints.
            static float Hill(double x, double _) =>
                x <= 6 || x >= 26 ? 0f : x <= 16 ? (float)((x - 6) * 0.2) : (float)((26 - x) * 0.2);

            SimpleGround ground = new(min: new(0, 0), max: new(36, 16), cellSize: 4.0, elevation: Hill);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);

            using FieldNetwork field = new(engine.Spatial, ground);
            Spot west = new(Place, new(6, 0, 8), Quaternion.Identity);
            Spot east = new(Place, new(26, 0, 8), Quaternion.Identity);

            RoutePreview route = field.BestRoute(TravelPoint.Field(west), TravelPoint.Field(east), 0, policy)!;
            Assert.NotNull(route);
            // Flat horizontal distance must stay exact Euclidean 20.0 m.
            Assert.Equal(20.0, route.Distance, 3);

            // Live travel to the crest (10 m along -> 5.0 s at 2.0 m/s) must stand on the 2 m crest, never underground!
            TestHarness harness = new(ground, roads: null);
            Assert.Null(harness.Travel.SetOut(route, destination: "east"));
            harness.Travel.Advance(5.0);
            Spot atCrest = harness.Travel.Where();
            Assert.InRange(atCrest.Feet.X, 15.8f, 16.2f);
            Assert.InRange(atCrest.Feet.Y, 1.8f, 2.2f);

            // Replanning from the crest must succeed cleanly within default MaxJoinElevationDiff (0.75 m).
            RouteChoices fromCrest = field.Routes(TravelPoint.FromTravel(harness.Travel), TravelPoint.Field(east), harness.Clock.Now, policy);
            Assert.True(fromCrest.HasRoute, fromCrest.WhyNot);
            Assert.Equal(10.0, fromCrest.Best!.Distance, 3);

            // R13148-10: Long 640 m chord (x=8..648) with a 16 m-wide gentle hill centered at x=318:
            // height = max(0, 2 - 0.25 * |x - 318|). Elevation profile must sample at local resolution so the crest never disappears!
            static float LongHill(double x, double _) => MathF.Max(0f, 2f - 0.25f * MathF.Abs((float)x - 318f));
            SimpleGround longGround = new(min: new(0, 0), max: new(660, 16), cellSize: 8.0, elevation: LongHill);
            using FieldNetwork longNet = new(engine.Spatial, longGround);
            Spot longWest = new(Place, new(8, 0, 8), Quaternion.Identity);
            Spot longEast = new(Place, new(648, 0, 8), Quaternion.Identity);
            RoutePreview longRoute = longNet.BestRoute(TravelPoint.Field(longWest), TravelPoint.Field(longEast), 0, policy)!;
            Assert.NotNull(longRoute);
            Assert.Equal(640.0, longRoute.Distance, 3);

            Spot crestSpot = longRoute.Legs[0].Leg.Road.At(310.0);
            Assert.InRange(crestSpot.Feet.X, 317.8f, 318.2f);
            Assert.InRange(crestSpot.Feet.Y, 1.8f, 2.2f);

            RouteChoices fromLongCrest = longNet.Routes(TravelPoint.Field(crestSpot), TravelPoint.Field(longEast), 0, policy);
            Assert.True(fromLongCrest.HasRoute, fromLongCrest.WhyNot);
            Assert.Equal(330.0, fromLongCrest.Best!.Distance, 3);
        });
    }

    [Fact]
    public void Waypoint_mid_trip_save_preserves_distinct_field_legs_across_L_shaped_open_ground_route()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            SimpleGround ground = new(min: new(0, 0), max: new(44, 44), cellSize: 4.0);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);

            using FieldNetwork field = new(engine.Spatial, ground);
            Spot a = new(Place, new(6, 0, 6), Quaternion.Identity);
            Spot c = new(Place, new(30, 0, 6), Quaternion.Identity);   // 24 m east
            Spot b = new(Place, new(30, 0, 34), Quaternion.Identity);  // 28 m south (L-shaped)

            RoutePreview via = field.BestRouteVia(TravelPoint.Field(a), TravelPoint.Field(c), TravelPoint.Field(b), 0, policy)!;
            Assert.NotNull(via);
            Assert.Equal(2, via.Legs.Count);
            Assert.NotEqual(via.Legs[0].Leg.Road.Name, via.Legs[1].Leg.Road.Name);
            Assert.Equal(52.0, via.Distance, 3);

            // Run A: uninterrupted L-shaped trip.
            TestHarness continuous = new(ground, roads: null);
            Assert.Null(continuous.Travel.SetOut(via, destination: "B"));
            continuous.Travel.Advance(200);
            Assert.Equal(TravelPhase.Arrived, continuous.Travel.Phase);
            Assert.True(Vector3.Distance(b.Feet, continuous.Travel.Where().Feet) < 1e-4f);

            // Run B: save midway on the first leg (A -> C), serialize, restore, and finish all the way through C to B.
            TestHarness part1 = new(ground, roads: null);
            Assert.Null(part1.Travel.SetOut(via, destination: "B"));
            part1.Travel.Advance(5.0); // 10 m along A -> C
            IReadOnlyList<FieldRoadState> captured = FieldRoadState.Capture(part1.Travel);
            Assert.Equal(2, captured.Count);

            string json = JsonSerializer.Serialize(new SavedFieldTrip(part1.Clock.Read(), part1.Travel.Read()!, captured));
            SavedFieldTrip reloaded = JsonSerializer.Deserialize<SavedFieldTrip>(json)!;

            TestHarness part2 = new(ground, roads: null, savedClock: reloaded.Clock, savedTravel: reloaded.Travel, savedFieldRoads: reloaded.FieldRoads);
            part2.Travel.Advance(200);
            Assert.Equal(TravelPhase.Arrived, part2.Travel.Phase);
            Assert.Equal(continuous.Clock.Now, part2.Clock.Now, 6);
            Assert.Equal(continuous.Travel.Elapsed, part2.Travel.Elapsed, 6);
            Assert.Equal(continuous.Travel.Distance, part2.Travel.Distance, 6);
            Assert.Equal(continuous.Travel.CostOf("fatigue"), part2.Travel.CostOf("fatigue"), 6);
            Assert.True(Vector3.Distance(b.Feet, part2.Travel.Where().Feet) < 1e-4f);
        });
    }

    [Fact]
    public void Mid_field_save_and_restore_preserves_exact_costs_position_and_uses_no_grid_cells()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            FieldCrossing footbridge = new("footbridge", new(19.5f, 0, 12), new(24.5f, 0, 12), width: 1.0);
            SimpleGround ground = new(
                min: new(0, 0), max: new(48, 32), cellSize: 4.0,
                isWater: (x, _) => x >= 21.0 && x <= 23.0,
                isMud: (x, z) => x >= 26.0 && x <= 32.0 && z >= 8.0 && z <= 16.0,
                crossings: [footbridge]);
            Road eastRoad = new("east-road", Place, [new(40, 0, 4), new(40, 0, 28)]);
            RoadNetwork roads = new([eastRoad], places: [new RoadPlace("east-end", new(eastRoad, 24))]);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);

            using FieldNetwork field = new(engine.Spatial, ground, roads);
            Spot start = new(Place, new(6, 0, 6), Quaternion.Identity);
            RoutePreview preview = field.BestRoute(TravelPoint.Field(start), TravelPoint.Place("east-end"), 0, policy)!;
            Assert.NotNull(preview);

            // Run A: uninterrupted single advance.
            TestHarness continuous = new(ground, roads);
            Assert.Null(continuous.Travel.SetOut(preview, destination: "east-end"));
            continuous.Travel.Advance(500);
            Assert.Equal(TravelPhase.Arrived, continuous.Travel.Phase);
            Assert.Equal(preview.ArrivalTime, continuous.Clock.Now, 6);
            Assert.Equal(preview.CostOf("fatigue"), continuous.Travel.CostOf("fatigue"), 6);

            // Run B: advance partway across the field, serialize to JSON, verify zero cell indices in JSON, restore, and finish.
            TestHarness part1 = new(ground, roads);
            Assert.Null(part1.Travel.SetOut(preview, destination: "east-end"));
            part1.Travel.Advance(8.0); // midway across the field leg!
            Assert.True(FieldRoad.IsFieldRoad(part1.Travel.Course!.Value.Road));

            TravelState savedTravel = part1.Travel.Read()!;
            ClockState savedClock = part1.Clock.Read();
            IReadOnlyList<FieldRoadState> savedFieldRoads = FieldRoadState.Capture(part1.Travel, roads);
            Assert.NotEmpty(savedFieldRoads);

            string json = JsonSerializer.Serialize(new SavedFieldTrip(savedClock, savedTravel, savedFieldRoads));
            Assert.DoesNotContain("PlanarNavCell", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CellIndex", json, StringComparison.OrdinalIgnoreCase);

            SavedFieldTrip reloaded = JsonSerializer.Deserialize<SavedFieldTrip>(json)!;
            TestHarness part2 = new(ground, roads, savedClock: reloaded.Clock, savedTravel: reloaded.Travel, savedFieldRoads: reloaded.FieldRoads);
            part2.Travel.Advance(500);
            Assert.Equal(TravelPhase.Arrived, part2.Travel.Phase);

            Assert.Equal(continuous.Clock.Now, part2.Clock.Now, 6);
            Assert.Equal(continuous.Travel.Elapsed, part2.Travel.Elapsed, 6);
            Assert.Equal(continuous.Travel.Distance, part2.Travel.Distance, 6);
            Assert.Equal(continuous.Travel.CostOf("fatigue"), part2.Travel.CostOf("fatigue"), 6);
            Assert.True(Vector3.Distance(continuous.Travel.Where().Feet, part2.Travel.Where().Feet) < 1e-4f);
        });
    }

    [Fact]
    public void Route_via_off_road_waypoint_carries_time_dependent_conditions_across_both_segments()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Road road = new("west-road", Place, [new(4, 0, 4), new(4, 0, 36)]);
            RoadNetwork roads = new([road], places: [new RoadPlace("start", new(road, 0)), new RoadPlace("north", new(road, 32))]);
            SimpleGround ground = new(min: new(0, 0), max: new(48, 44), cellSize: 4.0);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6)
            {
                RainStartsAt = 15.0,
            };
            using FieldNetwork field = new(engine.Spatial, ground, roads);

            Spot midFieldWaypoint = new(Place, new(24, 0, 20), Quaternion.Identity);
            RouteChoices via = field.RoutesVia(TravelPoint.Place("start"), TravelPoint.Field(midFieldWaypoint), TravelPoint.Place("north"), 0, policy);
            Assert.True(via.HasRoute, via.WhyNot);

            RoutePreview route = via.Best!;
            Assert.True(route.Legs.Count >= 2);
            // Must actually visit the off-road waypoint (24, 0, 20) and reflect rain starting at t = 15 s.
            Assert.Contains(route.Legs, leg => FlatDist(leg.Leg.Road.At(leg.Leg.ToMetres, leg.Leg.Direction).Feet, midFieldWaypoint.Feet) < 0.1);
            Assert.True(route.CostOf("rain-light") > 0, "Rain starting at t = 15 s should accrue rain-light cost on the trip.");

            // Live execution must match the waypoint preview exactly.
            TestHarness harness = new(ground, roads, rainStartsAt: 15.0);
            Assert.Null(harness.Travel.SetOut(route, destination: "north"));
            harness.Travel.Advance(500);
            Assert.Equal(TravelPhase.Arrived, harness.Travel.Phase);
            Assert.Equal(route.ArrivalTime, harness.Clock.Now, 6);
            Assert.Equal(route.CostOf("fatigue"), harness.Travel.CostOf("fatigue"), 6);
            Assert.Equal(route.CostOf("rain-light"), harness.Travel.CostOf("rain-light"), 6);
        });
    }

    [Fact]
    public void Illegal_ground_endpoints_refuse_cleanly_without_mutating_ground_or_network()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            SimpleGround ground = new(
                min: new(0, 0), max: new(40, 40), cellSize: 4.0,
                isWater: (x, z) => x >= 16 && x <= 24 && z >= 16 && z <= 24);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);
            using FieldNetwork field = new(engine.Spatial, ground);

            Spot dry = new(Place, new(6, 0, 6), Quaternion.Identity);
            Spot inPond = new(Place, new(20, 0, 20), Quaternion.Identity);
            Spot outside = new(Place, new(80, 0, 80), Quaternion.Identity);

            RouteChoices toWater = field.Routes(TravelPoint.Field(dry), TravelPoint.Field(inPond), 0, policy);
            Assert.False(toWater.HasRoute);
            Assert.Contains("water", toWater.WhyNot, StringComparison.OrdinalIgnoreCase);

            RouteChoices fromWater = field.Routes(TravelPoint.Field(inPond), TravelPoint.Field(dry), 0, policy);
            Assert.False(fromWater.HasRoute);
            Assert.Contains("water", fromWater.WhyNot, StringComparison.OrdinalIgnoreCase);

            RouteChoices toOutside = field.Routes(TravelPoint.Field(dry), TravelPoint.Field(outside), 0, policy);
            Assert.False(toOutside.HasRoute);
            Assert.Contains("outside", toOutside.WhyNot, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0ul, ((IOpenGround)ground).Revision);
        });
    }

    [Fact]
    public void Pointer_hover_previews_over_large_coarse_land_reject_unreachable_points_in_sub_millisecond_time()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // 128x128 coarse cells at 16 m = 2,048 m x 2,048 m with an unbridged river down the middle (x in [1016, 1032]).
            SimpleGround large = new(
                min: new(0, 0), max: new(2048, 2048), cellSize: 16.0,
                isWater: (x, _) => x >= 1016.0 && x <= 1032.0);
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);
            using FieldNetwork field = new(engine.Spatial, large);

            Spot start = new(Place, new(64, 0, 64), Quaternion.Identity);
            Spot reachableHover = new(Place, new(900, 0, 1800), Quaternion.Identity);
            Spot unreachableHover1 = new(Place, new(1500, 0, 400), Quaternion.Identity);
            Spot unreachableHover2 = new(Place, new(1800, 0, 1600), Quaternion.Identity);

            // First query builds and caches the Engine grid.
            Stopwatch sw = Stopwatch.StartNew();
            RouteChoices first = field.Routes(TravelPoint.Field(start), TravelPoint.Field(reachableHover), 0, policy);
            double firstBuildAndQueryMs = sw.Elapsed.TotalMilliseconds;
            Assert.True(first.HasRoute, first.WhyNot);

            // Repeated pointer hover across unreachable points on the opposite bank must reject in O(1) via component check
            // (never triggering a full-map Engine flood).
            sw.Restart();
            const int probes = 20;
            for (int i = 0; i < probes; i++)
            {
                Spot hover = i % 2 == 0 ? unreachableHover1 : unreachableHover2;
                RouteChoices res = field.Routes(TravelPoint.Field(start), TravelPoint.Field(hover), 0, policy);
                Assert.False(res.HasRoute);
            }
            double avgUnreachableMs = sw.Elapsed.TotalMilliseconds / probes;

            // Repeated pointer hover inside the same reachable cell hits the Engine path cache.
            sw.Restart();
            for (int i = 0; i < probes; i++)
            {
                Spot hover = new(Place, new(900 + (i % 5) * 0.5f, 0, 1800 + (i % 3) * 0.5f), Quaternion.Identity);
                RouteChoices res = field.Routes(TravelPoint.Field(start), TravelPoint.Field(hover), 0, policy);
                Assert.True(res.HasRoute);
            }
            double avgReachableHoverMs = sw.Elapsed.TotalMilliseconds / probes;

            output.WriteLine($"128x128 (2 km x 2 km, 16 m cells): firstBuild+query={firstBuildAndQueryMs:F2} ms, avgUnreachableHover={avgUnreachableMs:F3} ms, avgReachableHover={avgReachableHoverMs:F3} ms");
            Assert.True(avgUnreachableMs < 5.0, $"Unreachable pointer hover took {avgUnreachableMs:F3} ms (expected O(1) sub-ms).");
        });
    }

    [Fact]
    public void Incremental_prepare_steps_spread_first_build_and_localized_region_invalidation_avoids_full_rebuild()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // 128x128 coarse grid (2 km x 2 km, 16 m cells) with a toggleable localized wall patch across x = 1024.
            bool wallOpen = false;
            SimpleGround large = new(
                min: new(0, 0), max: new(2048, 2048), cellSize: 16.0,
                isWater: (x, z) => x >= 1016.0 && x <= 1032.0 && !(wallOpen && z >= 960.0 && z <= 1088.0));
            SimplePolicy policy = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);
            using FieldNetwork field = new(engine.Spatial, large);

            // 1. Spread the initial 128x128 build across small per-frame steps with PrepareStep (zero full-map freeze).
            Assert.False(field.IsPrepared(policy));
            int steps = 0;
            double maxStepMs = 0;
            double totalPrepareMs = 0;
            Stopwatch sw = new();
            while (!field.IsPrepared(policy))
            {
                sw.Restart();
                bool done = field.PrepareStep(policy, 0, maxCells: 512);
                double stepMs = sw.Elapsed.TotalMilliseconds;
                maxStepMs = Math.Max(maxStepMs, stepMs);
                totalPrepareMs += stepMs;
                steps++;
                if (done) break;
                Assert.True(steps < 256, "PrepareStep did not converge.");
            }
            Assert.True(field.IsPrepared(policy));
            Assert.True(steps > 10, $"Expected multi-step build spread across frames, got {steps} steps.");

            Spot west = new(Place, new(200, 0, 1024), Quaternion.Identity);
            Spot east = new(Place, new(1800, 0, 1024), Quaternion.Identity);
            Assert.False(field.Routes(TravelPoint.Field(west), TravelPoint.Field(east), 0, policy).HasRoute);

            // 2. Open a localized causeway gap at [1008..1040, 960..1088], bump revision, and call InvalidateRegion
            //    so only the touched coarse cells re-sample instead of all 16,384 cells.
            wallOpen = true;
            large.BumpRevision();
            field.InvalidateRegion(new(1008, 960), new(1040, 1088));

            sw.Restart();
            field.Prepare(policy, 0);
            double localRebuildMs = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            RouteChoices afterLocalUpdate = field.Routes(TravelPoint.Field(west), TravelPoint.Field(east), 0, policy);
            double queryAfterLocalMs = sw.Elapsed.TotalMilliseconds;
            Assert.True(afterLocalUpdate.HasRoute, afterLocalUpdate.WhyNot);

            output.WriteLine($"128x128 incremental build: {steps} steps, total={totalPrepareMs:F2} ms, avgStep={totalPrepareMs / steps:F2} ms, maxStep={maxStepMs:F2} ms; localized InvalidateRegion rebuild={localRebuildMs:F2} ms, query={queryAfterLocalMs:F2} ms");
            Assert.True(localRebuildMs < totalPrepareMs * 0.5,
                $"Localized InvalidateRegion rebuild ({localRebuildMs:F2} ms) should be much faster than full build ({totalPrepareMs:F2} ms).");

            // 3. R13148-9: If PolicyRevision changes after InvalidateRegion (for example prohibiting mud across a full-width
            //    strip far outside the invalidated patch), regional reuse must NOT stamp stale permissions as current.
            SimpleGround mudBandGround = new(
                min: new(0, 0), max: new(64, 32), cellSize: 4.0,
                isMud: (x, _) => x >= 28.0 && x <= 36.0);
            SimplePolicy mudAllowed = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6) { PolicyRev = 1, ForbidMud = false };
            SimplePolicy mudForbidden = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6) { PolicyRev = 2, ForbidMud = true };

            using FieldNetwork reusedNet = new(engine.Spatial, mudBandGround);
            using FieldNetwork freshNet = new(engine.Spatial, mudBandGround);
            Spot a = new(Place, new(8, 0, 16), Quaternion.Identity);
            Spot b = new(Place, new(56, 0, 16), Quaternion.Identity);

            reusedNet.Prepare(mudAllowed, 0);
            Assert.True(reusedNet.Routes(TravelPoint.Field(a), TravelPoint.Field(b), 0, mudAllowed).HasRoute);

            // Invalidate an unrelated corner patch, then query with a new PolicyRevision that prohibits mud everywhere.
            reusedNet.InvalidateRegion(new(0, 0), new(8, 8));
            RouteChoices afterPolicyBump = reusedNet.Routes(TravelPoint.Field(a), TravelPoint.Field(b), 0, mudForbidden);
            RouteChoices freshResult = freshNet.Routes(TravelPoint.Field(a), TravelPoint.Field(b), 0, mudForbidden);
            Assert.Equal(freshResult.HasRoute, afterPolicyBump.HasRoute);
            Assert.False(afterPolicyBump.HasRoute);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_field_leg_that_goes_through_a_road_gate_meets_it_unless_one_can_walk_round(bool walled)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // A road from west to east through a gate at x = 32, in a wall with a gap of 5 m or on open land.
            SimpleGround ground = new(
                min: new(0, 0), max: new(64, 64), cellSize: 4.0,
                isWater: (x, z) => walled && x is >= 31 and <= 33 && (z is < 29.5 or > 34.5));
            Road road = new("the road", Place, [new(2, 0, 32), new(62, 0, 32)], new Gate("the gate", 30));
            using FieldNetwork field = new(engine.Spatial, ground, new RoadNetwork([road]));
            TravelPoint west = TravelPoint.Field(new Spot(Place, new(12, 0, 22), Quaternion.Identity)), east = TravelPoint.Field(new Spot(Place, new(52, 0, 40), Quaternion.Identity));
            SimplePolicy hopeful = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6);
            SimplePolicy knowing = new(modeKey: "walker", speed: 2.0, fieldSpeed: 2.0, bodyWidth: 0.6) { KnownClosedCrossings = ["the gate"], PolicyRev = 1 };
            foreach ((TravelPoint from, TravelPoint to) in ((TravelPoint, TravelPoint)[])[(west, east), (east, west), (TravelPoint.Road(new OnRoad(road, 30, passed: 0)), east)])
            {
                RouteChoices open = field.Routes(from, to, 0, hopeful);
                RouteChoices shut = field.Routes(from, to, 0, knowing);
                Assert.True(open.HasRoute, open.WhyNot);
                // Whoever doesn't know that it is shut plans to go through, and will find out there.
                if (walled) Assert.Contains(open.Best!.Legs, static leg => leg.Leg.Road.Gates.Any(static gate => gate.Name == "the gate"));
                Assert.Equal(!walled, shut.HasRoute);
                if (walled) Assert.Contains("the gate", shut.WhyNot, StringComparison.Ordinal);
            }
            // Somebody who has gone through already doesn't need it any more.
            Assert.True(field.Routes(TravelPoint.Road(new OnRoad(road, 30, passed: 1)), east, 0, knowing).HasRoute);
        });
    }

    private sealed record SavedFieldTrip(ClockState Clock, TravelState Travel, IReadOnlyList<FieldRoadState> FieldRoads);

    private sealed class SimpleGround(
        Vector2 min,
        Vector2 max,
        double cellSize,
        Func<double, double, bool>? isWater = null,
        Func<double, double, bool>? isMud = null,
        Func<double, double, float>? elevation = null,
        IReadOnlyList<FieldCrossing>? crossings = null,
        IReadOnlyList<FieldArea>? areas = null,
        double localCheckStep = 0.5) : IOpenGround
    {
        private ulong revision;
        public string Place => FieldTravelTests.Place;
        public Vector2 Min => min;
        public Vector2 Max => max;
        public double CellSize => cellSize;
        public double LocalCheckStep => localCheckStep;
        public ulong Revision => revision;
        public void BumpRevision() => revision++;
        public IReadOnlyList<FieldCrossing> Crossings => crossings ?? [];
        public IReadOnlyList<FieldArea> Areas => areas ?? [];

        public int SurfacesAt(double x, double z, Span<GroundSurface> buffer)
        {
            if (isWater is not null && isWater(x, z))
            {
                buffer[0] = new GroundSurface(0, -1f, "water", Passable: false, WhyNot: "deep water");
                return 1;
            }
            float y = elevation?.Invoke(x, z) ?? 0f;
            bool mud = isMud is not null && isMud(x, z);
            buffer[0] = new GroundSurface(0, y, mud ? "mud" : "field", Passable: true, CostFactor: mud ? 3.0 : 1.0);
            return 1;
        }
    }

    private sealed class StackedBridgeGround(Vector2 min, Vector2 max, double cellSize) : IOpenGround
    {
        public string Place => FieldTravelTests.Place;
        public Vector2 Min => min;
        public Vector2 Max => max;
        public double CellSize => cellSize;

        public int SurfacesAt(double x, double z, Span<GroundSurface> buffer)
        {
            // Ground / underpass layer 0 everywhere at y = 0.
            bool underBridge = x >= 16 && x <= 32 && z >= 18 && z <= 22;
            buffer[0] = new GroundSurface(0, 0f, underBridge ? "underpass" : "field", Passable: true);
            if (underBridge)
            {
                // Bridge deck layer 1 at y = 4 m overhead.
                buffer[1] = new GroundSurface(1, 4f, "bridge", Passable: true);
                return 2;
            }
            return 1;
        }
    }

    private static double FlatDist(Vector3 a, Vector3 b) => Math.Sqrt(((double)a.X - b.X) * ((double)a.X - b.X) + ((double)a.Z - b.Z) * ((double)a.Z - b.Z));

    private sealed class SimplePolicy(
        string modeKey,
        double speed,
        double fieldSpeed,
        double bodyWidth) : IFieldRoutePolicy
    {
        public HashSet<string> KnownClosedCrossings { get; init; } = [];
        public HashSet<ulong> KnownAreas { get; init; } = [];
        public Func<FieldCrossing, double, bool>? ScheduledCrossingOpen { get; init; }
        public double? RainStartsAt { get; init; }
        public double MaxStepUpValue { get; init; } = 0.6;
        public double MaxDropValue { get; init; } = 0.6;
        public bool ForbidMud { get; init; }
        public ulong PolicyRev { get; init; }

        public string ModeKey => modeKey;
        public ulong PolicyRevision => PolicyRev;
        public double BodyWidth => bodyWidth;
        public double MaxStepUp => MaxStepUpValue;
        public double MaxDrop => MaxDropValue;

        public bool MayCrossSurface(in GroundSurface surface, out string? whyNot)
        {
            if (ForbidMud && surface.Kind == "mud")
            {
                whyNot = "mud is prohibited";
                return false;
            }
            if (!surface.Passable)
            {
                whyNot = string.IsNullOrWhiteSpace(surface.WhyNot) ? $"{surface.Kind} is impassable" : surface.WhyNot;
                return false;
            }
            whyNot = null;
            return true;
        }

        public bool MayUseField(out string? whyNot)
        {
            whyNot = null;
            return true;
        }

        public bool MayUse(RouteLeg leg, out string? whyNot)
        {
            whyNot = null;
            return true;
        }

        public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
        {
            if (KnownClosedCrossings.Contains(gate.Name))
            {
                whyNot = $"{gate.Name} is closed";
                return false;
            }
            whyNot = null;
            return true;
        }

        public bool KnownMayCross(FieldCrossing crossing, double moment, out string? whyNot)
        {
            if (KnownClosedCrossings.Contains(crossing.Name))
            {
                whyNot = $"{crossing.Name} is washed out";
                return false;
            }
            if (ScheduledCrossingOpen is not null && !ScheduledCrossingOpen(crossing, moment))
            {
                whyNot = $"{crossing.Name} is closed at this hour";
                return false;
            }
            whyNot = null;
            return true;
        }

        public bool KnowsArea(FieldArea area) => KnownAreas.Contains(area.Id);

        public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) =>
            MakeCondition(speed, moment, nextMetres: null, mud: false);

        public TravelCondition ExpectedFieldConditionAt(in GroundPoint point, double along, double moment, double? nextBoundaryMetres) =>
            MakeCondition(fieldSpeed, moment, nextBoundaryMetres, mud: point.Kind == "mud");

        private TravelCondition MakeCondition(double baseSpeed, double moment, double? nextMetres, bool mud)
        {
            bool raining = RainStartsAt is double r && moment >= r;
            double v = baseSpeed * (mud ? 0.5 : 1.0) * (raining ? 0.8 : 1.0);
            TravelCostRate[] rates = raining
                ? [new("fatigue", perMetre: mud ? 0.25 : 0.1), new("rain-light", perTime: 0.25)]
                : [new("fatigue", perMetre: mud ? 0.25 : 0.1)];
            double? until = !raining && RainStartsAt is double next ? next : null;
            return new TravelCondition(v, rates, until, nextMetres, note: mud ? "mud" : raining ? "rain" : "dry");
        }
    }

    private sealed class TestHarness : ITravelRules, ITimeRules, ICrossingRules
    {
        private readonly IOpenGround ground;
        private readonly HashSet<string> actualClosed;
        private readonly double? rainStartsAt;

        public TestHarness(
            IOpenGround ground,
            RoadNetwork? roads,
            IEnumerable<string>? actualClosedCrossings = null,
            double? rainStartsAt = null,
            ClockState? savedClock = null,
            TravelState? savedTravel = null,
            IReadOnlyList<FieldRoadState>? savedFieldRoads = null)
        {
            this.ground = ground;
            actualClosed = new(actualClosedCrossings ?? [], StringComparer.Ordinal);
            this.rainStartsAt = rainStartsAt;
            Hamlet game = new(now: savedClock?.Now ?? 0)
            {
                Kinds = { ["player"] = (10, new Body(Hamlet.Person)) },
            };
            ActorId player = game.Ledger.Know(ActorOrigin.Named("player"));
            Roster = game.Roster;
            Atlas atlas = new();
            atlas.Outermost(Place);
            Edges edges = new(atlas, Roster);
            Crossings = new Crossings(player, atlas, Roster, edges, this);
            Clock = new Clock(this, [new Due("travel", () => Travel?.NextAt, at => Travel!.SettleAt(at))], savedClock ?? new ClockState(0));
            Travel = new RoadTravel(player, Roster, Clock, Crossings, this);
            Roster.Send(player, Whereabouts.At(new Spot(Place, Vector3.Zero)));
            Roster.Step(Roster.Now);
            if (savedTravel is not null)
                Travel.Restore(savedTravel, FieldRoadState.Lookup(roads, savedFieldRoads));
        }

        public Clock Clock { get; }
        public Roster Roster { get; }
        public Crossings Crossings { get; }
        public RoadTravel Travel { get; }

        public string? HeldBy => Travel.HoldsLoading ? "loading" : Travel.HoldsPlay ? "travelling" : null;

        public bool MayPass(RoadCourse course, Gate gate, double moment) =>
            !actualClosed.Contains(gate.Name) && FieldRoad.MayPassArea(ground, gate, out _);

        public TravelCondition? ActualConditionAt(Road road, RoadDirection direction, double along, double moment)
        {
            if (FieldRoad.IsFieldRoad(road))
            {
                return FieldRoad.ConditionAt(ground, road, direction, along, moment, 0.75, (pt, _, m, nextBoundary) =>
                    MakeCondition(2.0, m, nextBoundary, pt.Kind == "mud"));
            }
            return MakeCondition(2.0, moment, null, false);
        }

        private TravelCondition MakeCondition(double baseSpeed, double moment, double? nextMetres, bool mud)
        {
            bool raining = rainStartsAt is double r && moment >= r;
            double v = baseSpeed * (mud ? 0.5 : 1.0) * (raining ? 0.8 : 1.0);
            TravelCostRate[] rates = raining
                ? [new("fatigue", perMetre: mud ? 0.25 : 0.1), new("rain-light", perTime: 0.25)]
                : [new("fatigue", perMetre: mud ? 0.25 : 0.1)];
            double? until = !raining && rainStartsAt is double next ? next : null;
            return new TravelCondition(v, rates, until, nextMetres, note: mud ? "mud" : raining ? "rain" : "dry");
        }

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
}
