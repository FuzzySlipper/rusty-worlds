using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Field;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace Crossroads.Tests.Field;

/// <summary>
/// Named Crossroads proofs for W2b (#13148) in the dedicated <c>field</c> scene:
/// walker leaves the road across the short field and narrow footbridge to join the east-bank branch;
/// wagon with bridge gate shut and no permitted crossing waits;
/// coarse column cx = 10 straddling both banks never creates a false shortcut across water;
/// underpass at y = 0 m beneath the y = 3.5 m stone bridge preserves elevation and connectivity (including waypoint routing);
/// unreachable moat island and steep bluff refuse with clear explanations;
/// hidden footbridge washout does not leak into previews and replans only the remaining trip;
/// saving midway across the field matches continuous costs and final position with zero cell numbers saved.
/// </summary>
public sealed class FieldTravelProofTests
{
    [Fact]
    public void Walker_leaves_the_road_across_the_field_and_joins_the_east_branch_while_wagon_waits()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using FieldGame game = new(engine.Spatial);

            // Place the player right on the west road at the fork (28, 0, 8) and shut the stone bridge gate (known).
            game.SyncPlayerFeet(new(28, 0, 8), 0);
            game.Configure(mode: FieldMode.Walker, actualBridgeGateShut: true, knowsBridgeGateShut: true, goal: FieldMap.SouthBranchPlace);

            // 1. Walker leaves the west road at the fork, crosses the short field & narrow footbridge, and reaches the east branch.
            RouteChoices walkerChoices = game.Preview(FieldMap.SouthBranchPlace);
            Assert.True(walkerChoices.HasRoute, walkerChoices.WhyNot);
            RoutePreview walkerRoute = walkerChoices.Best!;
            Assert.Contains(walkerRoute.Legs, l => FieldRoad.IsFieldRoad(l.Leg.Road));
            Assert.Contains(walkerRoute.Legs, l => l.Leg.Road.Gates.Any(g => g.Name == FieldMap.Footbridge));
            Assert.DoesNotContain("water", walkerRoute.Describe(), StringComparison.OrdinalIgnoreCase);

            Assert.Null(game.TravelTo(FieldMap.SouthBranchPlace));
            game.Travel.Advance(300);
            Assert.Equal(TravelPhase.Arrived, game.Travel.Phase);
            Assert.Equal(walkerRoute.ArrivalTime, game.Clock.Now, 6);
            Assert.Equal(walkerRoute.CostOf("fatigue"), game.Travel.CostOf("fatigue"), 6);
            Assert.True(Vector3.Distance(new(64, 0, 12), game.Travel.Where().Feet) < 0.25f);

            // Step down onto the right bank!
            game.StepDownNow();
            Assert.False(game.Travel.IsActive);
            Assert.True(Vector3.Distance(new(64, 0, 12), game.Roster.Where(game.Player)!.Value.Feet) < 0.25f);
        });

        // 2. Wagon with bridge gate shut has NO permitted way (footbridge 1.0 m < wagon 1.8 m), explains why, and waits until gate opens.
        host.Call(engine =>
        {
            using FieldGame game = new(engine.Spatial);
            game.SyncPlayerFeet(new(28, 0, 8), 0);
            game.Configure(mode: FieldMode.Wagon, actualBridgeGateShut: true, knowsBridgeGateShut: false, goal: FieldMap.StorePlace);

            // Unaware wagon sets out for the store via the stone bridge road and discovers bridge-gate shut at 52 m.
            RouteChoices unaware = game.Preview(FieldMap.StorePlace);
            Assert.True(unaware.HasRoute, unaware.WhyNot);
            Assert.Null(game.TravelTo(FieldMap.StorePlace));
            TravelStep stopped = game.Travel.Advance(200);
            Assert.Equal((Passing.Stopped, TravelPhase.Blocked), (stopped.Outcome, game.Travel.Phase));
            Assert.Equal(new Held(Halt.Gate, FieldMap.BridgeGate), game.Travel.Held);
            Assert.True(game.Setup.KnowsBridgeGateShut);

            // Once bridge-gate is known shut, wagon has no permitted way (footbridge too narrow!).
            RouteChoices afterDiscovery = game.Preview(FieldMap.StorePlace);
            Assert.False(afterDiscovery.HasRoute);
            Assert.Contains(FieldMap.BridgeGate, afterDiscovery.WhyNot, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(FieldMap.Footbridge, afterDiscovery.WhyNot, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("narrow", afterDiscovery.WhyNot, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(FieldRoad.Prefix, afterDiscovery.WhyNot, StringComparison.OrdinalIgnoreCase);

            // Player-facing refusal uses plain language while developer page keeps exact numbers.
            string playerLine = game.PreviewSummary();
            Assert.Equal("No way there with the wagon. The bridge gate is shut, and the footbridge is too narrow.", playerLine);
            Assert.DoesNotContain("1.8 m", playerLine, StringComparison.Ordinal);
            Assert.Contains("1.8 m", game.DeveloperPreviewSummary(), StringComparison.Ordinal);

            // Wagon waits 30 s, then gate opens, resumes, and arrives keeping prior elapsed time and costs.
            double elapsedAtStop = game.Travel.Elapsed;
            double fatigueAtStop = game.Travel.CostOf("fatigue");
            Assert.Null(game.Travel.Wait(30));
            game.Travel.Advance(30);
            Assert.Equal(elapsedAtStop + 30, game.Travel.Elapsed, 6);

            game.Configure(actualBridgeGateShut: false, knowsBridgeGateShut: false);
            Assert.True(game.Travel.Resume());
            game.Travel.Advance(300);
            Assert.Equal(TravelPhase.Arrived, game.Travel.Phase);
            Assert.True(game.Travel.CostOf("fatigue") > fatigueAtStop);
            Assert.True(Vector3.Distance(new(76, 0, -20), game.Travel.Where().Feet) < 0.25f);
        });
    }

    [Fact]
    public void False_shortcut_across_water_is_blocked_even_within_one_coarse_cell_spanning_both_banks()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using FieldGame game = new(engine.Spatial);

            // Coarse column cx = 10 covers x in [40..44] and contains BOTH west bank (40.3) and east bank (43.7)
            // separated by the 2 m river at x in [41..43]. Shut both bridge-gate and footbridge -> zero shortcut across water!
            game.Configure(
                mode: FieldMode.Walker,
                actualBridgeGateShut: true,
                knowsBridgeGateShut: true,
                actualFootbridgeOut: true,
                knowsFootbridgeOut: true);

            Spot westBankSameCell = new(FieldMap.Place, new(40.3f, 0, -6f), Quaternion.Identity);
            Spot eastBankSameCell = new(FieldMap.Place, new(43.7f, 0, -6f), Quaternion.Identity);
            RouteChoices acrossWater = game.Network.Routes(
                TravelPoint.Field(westBankSameCell, layer: 0),
                TravelPoint.Field(eastBankSameCell, layer: 0),
                game.Clock.Now,
                game.CurrentPolicy());
            Assert.False(acrossWater.HasRoute);
            Assert.False(string.IsNullOrWhiteSpace(acrossWater.WhyNot));

            // Re-opening ONLY the narrow footbridge at z = 4 forces a real ~25+ m detour south to z = 4 and back north!
            game.Configure(actualFootbridgeOut: false, knowsFootbridgeOut: false);
            RouteChoices detoured = game.Network.Routes(
                TravelPoint.Field(westBankSameCell, layer: 0),
                TravelPoint.Field(eastBankSameCell, layer: 0),
                game.Clock.Now,
                game.CurrentPolicy());
            Assert.True(detoured.HasRoute, detoured.WhyNot);
            Assert.True(detoured.Best!.Distance > 20.0, $"Expected detour via footbridge at z=4, got {detoured.Best.Distance:0.##} m.");
            Assert.Contains(detoured.Best.Legs[0].Leg.Road.Gates, g => g.Name == FieldMap.Footbridge);
        });
    }

    [Fact]
    public void Underpass_and_waypoint_route_preserve_elevation_while_island_and_bluff_refuse_clearly()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using FieldGame game = new(engine.Spatial);

            // 1. Walker crosses from west meadow via footbridge and walks straight through the y = 0 m underpass to north-meadow.
            game.Configure(mode: FieldMode.Walker, actualBridgeGateShut: true, knowsBridgeGateShut: true);
            RouteChoices under = game.Preview("north-meadow");
            Assert.True(under.HasRoute, under.WhyNot);
            RoutePreview underRoute = under.Best!;
            Assert.All(underRoute.Legs.Where(l => FieldRoad.IsFieldRoad(l.Leg.Road)),
                leg => Assert.All(leg.Leg.Road.Points, p => Assert.True(p.Y < 0.5f, $"Underpass route must stay at ground y=0, found y={p.Y}.")));

            // 2. Waypoint routing via the underpass (52, 0, -20) to store (76, 0, -20) visits the underpass at y = 0
            //    and never jumps onto the 3.5 m bridge deck directly overhead.
            RouteChoices viaUnderpass = game.Preview("via-underpass");
            Assert.True(viaUnderpass.HasRoute, viaUnderpass.WhyNot);
            Assert.Contains(viaUnderpass.Best!.Legs, leg =>
                Vector3.Distance(leg.Leg.Road.At(leg.Leg.ToMetres, leg.Leg.Direction).Feet, FieldMap.UnderpassSpot.Feet) < 0.25f);
            foreach (RouteLegPreview leg in viaUnderpass.Best.Legs)
            {
                if (!FieldRoad.IsFieldRoad(leg.Leg.Road))
                {
                    Spot join = leg.Leg.Road.At(leg.Leg.FromMetres, leg.Leg.Direction);
                    Assert.True(join.Feet.Y <= 0.75f, $"Joined road illegally at elevated bridge deck y={join.Feet.Y}.");
                }
            }

            // 3. Unreachable moat-ringed island refuses with a usable explanation.
            RouteChoices toIsland = game.Preview("island");
            Assert.False(toIsland.HasRoute);
            Assert.False(string.IsNullOrWhiteSpace(toIsland.WhyNot));

            // 4. Steep 2.6 m bluff drop refuses with "too steep to come down".
            RouteChoices toBluff = game.Preview("bluff");
            Assert.False(toBluff.HasRoute);
            Assert.Contains("too steep to come down", toBluff.WhyNot, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void Hidden_footbridge_washout_matches_intact_preview_then_replans_remaining_trip_only()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            string intactDescription;
            using (FieldGame intact = new(engine.Spatial))
            {
                intact.Configure(mode: FieldMode.Walker, actualFootbridgeOut: false, knowsFootbridgeOut: false, actualRainAt: 12, forecastRainAt: 12);
                intactDescription = intact.Preview(FieldMap.SouthBranchPlace).Best!.Describe();
            }

            using FieldGame game = new(engine.Spatial);
            game.Configure(mode: FieldMode.Walker, actualFootbridgeOut: true, knowsFootbridgeOut: false, actualRainAt: 12, forecastRainAt: 12);

            // Preview must NOT hint at the hidden footbridge washout.
            RoutePreview unaware = game.Preview(FieldMap.SouthBranchPlace).Best!;
            Assert.Equal(intactDescription, unaware.Describe());

            Assert.Null(game.TravelTo(FieldMap.SouthBranchPlace));
            TravelStep stopped = game.Travel.Advance(200);
            Assert.Equal((Passing.Stopped, TravelPhase.Blocked), (stopped.Outcome, game.Travel.Phase));
            Assert.Equal(new Held(Halt.Gate, FieldMap.Footbridge), game.Travel.Held);
            Assert.True(game.Setup.KnowsFootbridgeOut);
            // Stopped on dry west approach bank (x <= 40), never in the river [41..43]!
            Assert.True(game.Travel.Where().Feet.X < 40.5f);

            double elapsedAtStop = game.Travel.Elapsed;
            double distanceAtStop = game.Travel.Distance;
            double fatigueAtStop = game.Travel.CostOf("fatigue");
            Assert.True(elapsedAtStop > 0 && distanceAtStop > 15 && fatigueAtStop > 0);

            // Now replan ONLY the remaining trip from dry west bank via the stone road bridge to south-branch!
            RoutePreview detour = game.Preview(FieldMap.SouthBranchPlace).Best!;
            Assert.NotNull(detour);
            Assert.Contains(detour.Legs, l => l.Leg.Road.Name == FieldMap.WestRoad.Name);

            Assert.Null(game.TravelTo(FieldMap.SouthBranchPlace));
            Assert.Equal(elapsedAtStop, game.Travel.Elapsed, 9);
            Assert.Equal(distanceAtStop, game.Travel.Distance, 9);
            Assert.Equal(fatigueAtStop, game.Travel.CostOf("fatigue"), 9);

            game.Travel.Advance(400);
            Assert.Equal(TravelPhase.Arrived, game.Travel.Phase);
            Assert.Equal(detour.ArrivalTime, game.Clock.Now, 6);
            Assert.Equal(elapsedAtStop + detour.Duration, game.Travel.Elapsed, 6);
            Assert.Equal(fatigueAtStop + detour.CostOf("fatigue"), game.Travel.CostOf("fatigue"), 6);
        });
    }

    [Fact]
    public void Walker_plans_over_hidden_shut_bridge_gate_stops_in_front_and_replans_across_field_and_footbridge()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // Open-gate baseline approaching the bridge on the west road (28, 0, -14) bound for store (76, 0, -20)
            // routes straight over the stone bridge on the west road (54 m) rather than detouring south to the footbridge.
            string openDescription;
            using (FieldGame open = new(engine.Spatial))
            {
                open.SyncPlayerFeet(new(28, 0, -14), 0);
                open.Configure(mode: FieldMode.Walker, actualBridgeGateShut: false, knowsBridgeGateShut: false, goal: FieldMap.StorePlace);
                RoutePreview openRoute = open.Preview(FieldMap.StorePlace).Best!;
                Assert.Contains(openRoute.Legs, l => l.Leg.Road.Name == FieldMap.WestRoad.Name);
                Assert.DoesNotContain(openRoute.Legs, l => l.Leg.Road.Gates.Any(g => g.Name == FieldMap.Footbridge));
                openDescription = openRoute.Describe();
            }

            // Hidden shut bridge-gate: preview must match the open-gate plan with zero hint of the shut gate.
            using FieldGame game = new(engine.Spatial);
            game.SyncPlayerFeet(new(28, 0, -14), 0);
            game.Configure(mode: FieldMode.Walker, actualBridgeGateShut: true, knowsBridgeGateShut: false, goal: FieldMap.StorePlace);
            RoutePreview unaware = game.Preview(FieldMap.StorePlace).Best!;
            Assert.Equal(openDescription, unaware.Describe());

            // Set out and advance -> stops right in front of bridge-gate at (28, 0, -20) with Held(Gate, bridge-gate).
            Assert.Null(game.TravelTo(FieldMap.StorePlace));
            TravelStep stopped = game.Travel.Advance(200);
            Assert.Equal((Passing.Stopped, TravelPhase.Blocked), (stopped.Outcome, game.Travel.Phase));
            Assert.Equal(new Held(Halt.Gate, FieldMap.BridgeGate), game.Travel.Held);
            Assert.True(game.Setup.KnowsBridgeGateShut);
            Assert.True(Vector3.Distance(new(28, 0, -20), game.Travel.Where().Feet) < 0.25f);

            double elapsedAtGate = game.Travel.Elapsed;
            double distanceAtGate = game.Travel.Distance;
            double fatigueAtGate = game.Travel.CostOf("fatigue");
            Assert.True(elapsedAtGate > 0 && distanceAtGate > 5 && fatigueAtGate > 0);

            // Replan from the gate using newly learned knowledge -> crosses open ground + narrow footbridge to store!
            RouteChoices detourChoices = game.Preview(FieldMap.StorePlace);
            Assert.True(detourChoices.HasRoute, detourChoices.WhyNot);
            RoutePreview detour = detourChoices.Best!;
            Assert.Contains(detour.Legs, l => FieldRoad.IsFieldRoad(l.Leg.Road));
            Assert.Contains(detour.Legs, l => l.Leg.Road.Gates.Any(g => g.Name == FieldMap.Footbridge));

            Assert.Null(game.TravelTo(FieldMap.StorePlace));
            Assert.Equal(elapsedAtGate, game.Travel.Elapsed, 9);
            Assert.Equal(distanceAtGate, game.Travel.Distance, 9);
            Assert.Equal(fatigueAtGate, game.Travel.CostOf("fatigue"), 9);

            game.Travel.Advance(400);
            Assert.Equal(TravelPhase.Arrived, game.Travel.Phase);
            Assert.Equal(detour.ArrivalTime, game.Clock.Now, 6);
            Assert.Equal(elapsedAtGate + detour.Duration, game.Travel.Elapsed, 6);
            Assert.Equal(fatigueAtGate + detour.CostOf("fatigue"), game.Travel.CostOf("fatigue"), 6);
            Assert.True(Vector3.Distance(new(76, 0, -20), game.Travel.Where().Feet) < 0.25f);
        });
    }

    [Fact]
    public void Saving_midway_across_the_field_matches_continuous_costs_and_final_position()
    {
        using EngineTestHost host = EngineTestHost.Create();
        (double Clock, double Elapsed, double Distance, double Fatigue, double Light, Vector3 FinalPos) continuous = default;
        (double Clock, double Elapsed, double Distance, double Fatigue, double Light, Vector3 FinalPos) reloaded = default;

        // Run 1: uninterrupted advance across meadow + footbridge + east field + rain starting at 10 s.
        using (Stage stage = Loaded.Begin(host, "field"))
        {
            host.Call(_ =>
            {
                FieldGame game = ((FieldScene)stage.Scene).Game;
                game.Configure(mode: FieldMode.Walker, actualRainAt: 10, forecastRainAt: 10, goal: FieldMap.SouthBranchPlace);
                RoutePreview preview = game.Preview(FieldMap.SouthBranchPlace).Best!;
                Assert.Null(game.TravelTo(FieldMap.SouthBranchPlace));
                game.Travel.Advance(400);
                Assert.Equal(TravelPhase.Arrived, game.Travel.Phase);
                Assert.Equal(preview.ArrivalTime, game.Clock.Now, 6);
                Assert.Equal(preview.CostOf("fatigue"), game.Travel.CostOf("fatigue"), 6);
                continuous = (game.Clock.Now, game.Travel.Elapsed, game.Travel.Distance, game.Travel.CostOf("fatigue"), game.Travel.CostOf("light"), game.Travel.Where().Feet);
            });
        }

        // Run 2: save midway across the open field (at t = 12 s, in rain!), serialize via FieldScene.Written(), reload via FieldScene.From(), and finish.
        string savedJson = "";
        using (Stage stage = Loaded.Begin(host, "field"))
        {
            host.Call(_ =>
            {
                FieldScene scene = (FieldScene)stage.Scene;
                scene.Game.Configure(mode: FieldMode.Walker, actualRainAt: 10, forecastRainAt: 10, goal: FieldMap.SouthBranchPlace);
                Assert.Null(scene.Game.TravelTo(FieldMap.SouthBranchPlace));
                scene.Game.Travel.Advance(12.0);
                Assert.Equal(TravelPhase.Moving, scene.Game.Travel.Phase);
                Assert.True(FieldRoad.IsFieldRoad(scene.Game.Travel.Course!.Value.Road));
                savedJson = scene.Written()!;
            });
        }

        Assert.DoesNotContain("PlanarNavCell", savedJson, StringComparison.OrdinalIgnoreCase);

        host.Call(engine =>
        {
            Func<Making, IScene> factory = FieldScene.From(savedJson);
            Assert.NotNull(factory);
            FieldSave parsed = JsonSerializer.Deserialize<FieldSave>(savedJson, AsJson.Whole)!;
            using FieldGame restored = new(engine.Spatial, saved: parsed);
            Assert.True(restored.Travel.IsActive);
            Assert.Equal(TravelPhase.Moving, restored.Travel.Phase);
            restored.Travel.Advance(400);
            Assert.Equal(TravelPhase.Arrived, restored.Travel.Phase);

            reloaded = (restored.Clock.Now, restored.Travel.Elapsed, restored.Travel.Distance, restored.Travel.CostOf("fatigue"), restored.Travel.CostOf("light"), restored.Travel.Where().Feet);
        });

        Assert.Equal(continuous.Clock, reloaded.Clock, 6);
        Assert.Equal(continuous.Elapsed, reloaded.Elapsed, 6);
        Assert.Equal(continuous.Distance, reloaded.Distance, 6);
        Assert.Equal(continuous.Fatigue, reloaded.Fatigue, 6);
        Assert.Equal(continuous.Light, reloaded.Light, 6);
        Assert.True(Vector3.Distance(continuous.FinalPos, reloaded.FinalPos) < 1e-4f,
            string.Create(CultureInfo.InvariantCulture, $"Final position differed: continuous={continuous.FinalPos}, reloaded={reloaded.FinalPos}"));
    }

    [Fact]
    public void Interactive_field_travel_uses_plain_words_shows_travel_keys_and_stands_at_destination_on_arrival()
    {
        using EngineTestHost host = EngineTestHost.Create();
        using Stage stage = Loaded.Begin(host, "field");
        host.Call(_ =>
        {
            FieldScene scene = (FieldScene)stage.Scene;
            string initialNotice = scene.Notice((a, tail) => $"{a.Name}{tail}");
            Assert.Contains("To the store:", initialNotice, StringComparison.Ordinal);
            Assert.Contains("over the meadow and the footbridge", initialNotice, StringComparison.Ordinal);
            Assert.DoesNotContain(FieldRoad.Prefix, initialNotice, StringComparison.Ordinal);
            Assert.DoesNotContain("fatigue", initialNotice, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("->", initialNotice, StringComparison.Ordinal);
            // Developer page keeps exact leg IDs and costs.
            Assert.Contains(FieldRoad.Prefix, scene.Game.DeveloperPreviewSummary(), StringComparison.Ordinal);
            Assert.Contains("fatigue", scene.Game.DeveloperPreviewSummary(), StringComparison.OrdinalIgnoreCase);

            // First press of field-go sets out and advances 15 s: world is held while travelling, and HUD names both F and E.
            Assert.Null(stage.Ask(new("field-go")));
            Assert.True(scene.Game.Travel.IsActive);
            Assert.Equal("travelling", stage.Play.HeldBy);
            string midNotice = scene.Notice((a, tail) => $"{a.Name}{tail}");
            Assert.Contains("On the way to the store:", midNotice, StringComparison.Ordinal);
            Assert.Contains($"{Crossroads.Scenes.Keys.FieldGo.Name} goes on.", midNotice, StringComparison.Ordinal);
            Assert.Contains($"{Crossroads.Scenes.Keys.FieldStepDown.Name} steps down.", midNotice, StringComparison.Ordinal);
            // Player log must stay in plain words (never dumping field:direct-... or fatigue=...).
            Assert.All(scene.Game.Happenings, h =>
            {
                string line = scene.Say(h);
                Assert.DoesNotContain(FieldRoad.Prefix, line, StringComparison.Ordinal);
                Assert.DoesNotContain("fatigue=", line, StringComparison.OrdinalIgnoreCase);
            });

            // Continue pressing field-go until arrival: arriving stands the player at the store and releases the world hold.
            for (int step = 0; step < 6 && scene.Game.Travel.IsActive; step++)
                Assert.Null(stage.Ask(new("field-go")));

            Assert.False(scene.Game.Travel.IsActive);
            Assert.Null(stage.Play.HeldBy);
            Assert.True(Vector3.Distance(new(76, 0, -20), stage.Player.Feet) < 0.5f,
                $"Expected player standing at the store (76, 0, -20), got {stage.Player.Feet}.");
        });
    }

    [Fact]
    public void Routes_and_prepare_finish_cleanly_after_partial_prepare_step_in_sampling_and_linking_phases()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            FieldTerrain terrain = new();
            FieldRoutePolicy policy = new(
                FieldMode.Walker,
                knowsBridgeGateShut: true,
                knowsFootbridgeOut: false,
                forecastRainAt: null,
                revision: 1);
            TravelPoint from = TravelPoint.Field(new Spot(FieldMap.Place, new(28, 0, 8), 0));
            TravelPoint to = TravelPoint.Field(new Spot(FieldMap.Place, new(64, 0, 12), 0));

            int widthCells = (int)Math.Ceiling(Math.Max(terrain.Min.X, terrain.Max.X) / terrain.CellSize)
                - (int)Math.Floor(Math.Min(terrain.Min.X, terrain.Max.X) / terrain.CellSize);
            int depthCells = (int)Math.Ceiling(Math.Max(terrain.Min.Y, terrain.Max.Y) / terrain.CellSize)
                - (int)Math.Floor(Math.Min(terrain.Min.Y, terrain.Max.Y) / terrain.CellSize);
            int totalCells = widthCells * depthCells;

            RoutePreview baseline;
            using (FieldNetwork fresh = new(engine.Spatial, terrain, FieldMap.Network))
            {
                RouteChoices choices = fresh.Routes(from, to, 0, policy);
                Assert.True(choices.HasRoute, choices.WhyNot);
                baseline = choices.Best!;
            }

            // 1. Partial SamplingCells (NextCellIndex = 8) -> Routes(...) finishes immediately without int32 overflow.
            using (FieldNetwork samplingThenRoutes = new(engine.Spatial, terrain, FieldMap.Network))
            {
                Assert.False(samplingThenRoutes.PrepareStep(policy, 0, maxCells: 8));
                Assert.False(samplingThenRoutes.IsPrepared(policy));
                RouteChoices choices = samplingThenRoutes.Routes(from, to, 0, policy);
                Assert.True(samplingThenRoutes.IsPrepared(policy));
                Assert.True(choices.HasRoute, choices.WhyNot);
                Assert.Equal(baseline.Distance, choices.Best!.Distance, 6);
                Assert.Equal(baseline.ArrivalTime, choices.Best!.ArrivalTime, 6);
            }

            // 2. Partial SamplingCells (NextCellIndex = 8) -> Prepare(...) finishes immediately without int32 overflow.
            using (FieldNetwork samplingThenPrepare = new(engine.Spatial, terrain, FieldMap.Network))
            {
                Assert.False(samplingThenPrepare.PrepareStep(policy, 0, maxCells: 8));
                samplingThenPrepare.Prepare(policy, 0);
                Assert.True(samplingThenPrepare.IsPrepared(policy));
                RouteChoices choices = samplingThenPrepare.Routes(from, to, 0, policy);
                Assert.True(choices.HasRoute, choices.WhyNot);
                Assert.Equal(baseline.Distance, choices.Best!.Distance, 6);
            }

            // 3. Partial LinkingEdges (all cells sampled + 8 edges linked) -> Routes(...) finishes without int32 overflow.
            using (FieldNetwork linkingThenRoutes = new(engine.Spatial, terrain, FieldMap.Network))
            {
                Assert.False(linkingThenRoutes.PrepareStep(policy, 0, maxCells: totalCells + 8));
                Assert.False(linkingThenRoutes.IsPrepared(policy));
                RouteChoices choices = linkingThenRoutes.Routes(from, to, 0, policy);
                Assert.True(linkingThenRoutes.IsPrepared(policy));
                Assert.True(choices.HasRoute, choices.WhyNot);
                Assert.Equal(baseline.Distance, choices.Best!.Distance, 6);
                Assert.Equal(baseline.ArrivalTime, choices.Best!.ArrivalTime, 6);
            }

            // 4. Partial LinkingEdges (all cells sampled + 8 edges linked) -> Prepare(...) finishes without int32 overflow.
            using (FieldNetwork linkingThenPrepare = new(engine.Spatial, terrain, FieldMap.Network))
            {
                Assert.False(linkingThenPrepare.PrepareStep(policy, 0, maxCells: totalCells + 8));
                linkingThenPrepare.Prepare(policy, 0);
                Assert.True(linkingThenPrepare.IsPrepared(policy));
                RouteChoices choices = linkingThenPrepare.Routes(from, to, 0, policy);
                Assert.True(choices.HasRoute, choices.WhyNot);
                Assert.Equal(baseline.Distance, choices.Best!.Distance, 6);
            }
        });
    }
}
