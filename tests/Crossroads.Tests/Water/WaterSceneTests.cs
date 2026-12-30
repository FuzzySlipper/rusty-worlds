using System.Numerics;
using Crossroads.Island;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Water;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Moving;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Tests.Water;

/// <summary>
/// Crossroads proofs for wading, swimming with a current, diving under an obstacle, surfacing,
/// recovering air, saving just before depletion, switching drowning policies, and keeping Island
/// restrictions intact (#13169).
/// </summary>
public sealed class WaterSceneTests
{
    private const float Step = 1f / 60f;

    [Fact]
    public void Walk_in_wade_float_dive_under_arch_surface_reenter_and_climb_out() => InWaterScene((stage, scene) =>
    {
        // Start dry on the bank; air does NOT show when dry and full.
        StepFor(stage, Vector2.Zero, steps: 5);
        Assert.Equal(WaterState.Dry, scene.LastSwim.State);
        Assert.False(scene.ReadAir()!.Value.Showing);
        Assert.DoesNotContain("Air ", stage.Notice);

        // 1. Walk down the terraced bank: Dry -> Wading -> Swimming (west side, still pool).
        stage.Player.Place(new(-3f, WaterScene.ShoreY, 6f), 0f, onFloor: true);
        bool sawWading = false, sawSwimming = false;
        for (int i = 0; i < 240; i++)
        {
            StepOne(stage, new(0f, 1f));
            if (scene.LastSwim.State == WaterState.Wading) sawWading = true;
            if (scene.LastSwim.State == WaterState.Swimming) sawSwimming = true;
            if (stage.Player.Feet.Z < -3.5f && sawSwimming) break;
        }
        Assert.True(sawWading, "Expected to wade down the shallow bank.");
        Assert.True(sawSwimming, "Expected to float/swim past WadeDepth.");
        Assert.False(scene.LastSwim.AirwaysSubmerged);
        Assert.False(scene.ReadAir()!.Value.Showing);

        // 2. Dive (holding Crouch key) under the submerged stone arch (z = -7.5..-6.0, bottom y = -0.6) into the far cove.
        bool sawSubmerged = false;
        for (int i = 0; i < 300; i++)
        {
            StepOne(stage, new(0f, 1f), crouchHeld: true);
            if (scene.LastSwim.AirwaysSubmerged) sawSubmerged = true;
            if (stage.Player.Feet.Z < -8.5f) break;
        }
        Assert.True(sawSubmerged, "Expected submerged airways while diving under the arch.");
        Assert.True(stage.Player.Feet.Z < -8.2f, $"Expected to pass under the arch to z < -8.2, got {stage.Player.Feet}");
        Assert.True(scene.ReadAir()!.Value.Showing);
        Assert.True(scene.ReadAir()!.Value.Current < WaterScene.MaxAirSeconds);
        Assert.Contains("Air ", stage.Notice);

        // 3. Surface (hold Jump key) past the arch: airways clear and air recovers while Showing stays true until full.
        for (int i = 0; i < 180; i++)
        {
            StepOne(stage, Vector2.Zero, jumpHeld: true);
            if (!scene.LastSwim.AirwaysSubmerged) break;
        }
        Assert.False(scene.LastSwim.AirwaysSubmerged);
        double airAtSurface = scene.ReadAir()!.Value.Current;
        StepFor(stage, Vector2.Zero, steps: 30);
        Assert.True(scene.ReadAir()!.Value.Current > airAtSurface);

        // 4. Re-enter submerged, swim back under the arch, and climb back out onto the dry bank.
        bool reEntered = false;
        for (int i = 0; i < 480; i++)
        {
            bool dive = stage.Player.Feet.Z < -5.2f;
            StepOne(stage, new(0f, -1f), crouchHeld: dive, jumpHeld: !dive && stage.Player.Swims);
            if (scene.LastSwim.AirwaysSubmerged) reEntered = true;
            if (stage.Player.Feet.Z > 5.5f && scene.LastSwim.State == WaterState.Dry) break;
        }
        Assert.True(reEntered, "Expected to re-enter underwater swimming back under the arch.");
        Assert.Equal(WaterState.Dry, scene.LastSwim.State);
        Assert.False(stage.Player.Swims);
        Assert.True(stage.Player.Feet.Y > .35f, $"Expected to climb back onto dry bank (y ~ 0.5), got {stage.Player.Feet}");
    });

    [Fact]
    public void Still_water_vs_flowing_current_and_deliberate_bank_exit() => InWaterScene((stage, scene) =>
    {
        // Still pool (west, x = -4): floating idle stays put.
        stage.Player.Place(new(-4f, -1.4f, -2f), 0f);
        StepFor(stage, Vector2.Zero, steps: 240);
        Assert.Equal(WaterState.Swimming, scene.LastSwim.State);
        Assert.Equal(0f, scene.LastSwim.CurrentShare, .001f);
        Assert.InRange(stage.Player.Feet.Z, -2.3f, -1.7f);

        // Flowing current (east, x = +4, current -2.6 m/s Z): grace starts gentle, then ramps to full and carries north (-Z)
        // even while swimming south (+Z) against it at StrokeInCurrent (1.6 m/s).
        stage.Player.Place(new(4f, -1.4f, 0f), 0f);
        StepFor(stage, Vector2.Zero, steps: 30); // 0.5 s into grace
        Assert.Equal(.2f, scene.LastSwim.CurrentShare, .01f);

        StepFor(stage, Vector2.Zero, steps: 210); // 4.0 s total -> full ramp
        Assert.Equal(1f, scene.LastSwim.CurrentShare, .01f);
        float zBeforeFight = stage.Player.Feet.Z;
        // Try swimming back (+Z = backward input when facing -Z) against the -Z current: current wins.
        for (int i = 0; i < 60; i++) StepOne(stage, new(0f, -1f));
        Assert.True(stage.Player.Feet.Z < zBeforeFight - .3f,
            $"Expected -2.6 m/s current to carry player north against 1.6 m/s stroke: {zBeforeFight:F2} -> {stage.Player.Feet.Z:F2}");

        // Swim west out of current into still pool -> current exposure drains smoothly.
        float exposureInCurrent = scene.LastSwim.CurrentExposure;
        stage.Player.Place(new(-4f, -1.4f, -2f), 0f);
        stage.Player.RestoreWater(new WaterSaveState(WaterState.Swimming, exposureInCurrent, false));
        StepFor(stage, Vector2.Zero, steps: 60);
        Assert.True(stage.Player.InWater.CurrentExposure < exposureInCurrent - 1.5f);
    });

    [Fact]
    public void Save_before_air_runs_out_matches_one_long_advance_against_short_steps_and_never_refills_on_pending_colliders()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "water");
        WaterScene scene = (WaterScene)stage.Scene;

        host.Call(engine =>
        {
            stage.Player.Place(new(-4f, -2.5f, -3f), 0f);
            // Spend 40 of the separate exertion "breath" track to confirm drowning never touches it.
            scene.Bodies.Change(scene.PlayerId, WaterScene.ExertionGauge, -40);
            Assert.Equal(60d, scene.ExertionBreathNow(), 1e-6);

            // Dive underwater until 2 s of air remain (13 s of 15 s).
            for (int i = 0; i < 13 * 60; i++) StepOne(stage, Vector2.Zero, crouchHeld: true);
            Assert.True(scene.LastSwim.AirwaysSubmerged);
            Assert.InRange(scene.ReadAir()!.Value.Current, 1.8d, 2.2d);
            Assert.Equal(WaterScene.MaxHealth, scene.HealthNow(), 1e-6);

            // Unseen time advance (PassTo) is refused while underwater with a plain-words reason.
            HourCame refused = scene.PassTo(1d / 60d);
            Assert.NotNull(refused.Not);
            Assert.Equal(AirRules.DefaultUnseenRefusal, refused.Not);

            // Pending colliders (loading ground) must NOT refill air or clear submerged state.
            double airBeforeLoad = scene.ReadAir()!.Value.Current;
            scene.LoadsOverride = true;
            stage.Step(Step);
            scene.LoadsOverride = false;
            Assert.Equal(airBeforeLoad, scene.ReadAir()!.Value.Current, 1e-6);
            Assert.True(scene.Airway.IsSubmerged(scene.PlayerId));

            // Save just before air runs out.
            string savedJson = scene.Written();

            // Reload into two identical scenes: compare one 6 s advance against 360 steps of 1/60 s.
            using WaterScene longScene = (WaterScene)WaterScene.From(savedJson)(new Making(engine, new()));
            using WaterScene shortScene = (WaterScene)WaterScene.From(savedJson)(new Making(engine, new()));

            longScene.AdvanceClock(6d);
            for (int i = 0; i < 360; i++) shortScene.AdvanceClock(Step);

            Assert.Equal(0d, longScene.ReadAir()!.Value.Current, 1e-6);
            Assert.Equal(longScene.ReadAir()!.Value.Current, shortScene.ReadAir()!.Value.Current, 1e-6);
            Assert.Equal(longScene.HealthNow(), shortScene.HealthNow(), 1e-6);
            Assert.Equal(longScene.PlayerFate, shortScene.PlayerFate);
            Assert.Equal(longScene.DrownPulses.Count, shortScene.DrownPulses.Count);
            for (int i = 0; i < longScene.DrownPulses.Count; i++)
                Assert.Equal(longScene.DrownPulses[i], shortScene.DrownPulses[i], 1e-6);
            Assert.Equal(60d, longScene.ExertionBreathNow(), 1e-6);
        });

        host.Call(_ => stage.Dispose());
    }

    [Fact]
    public void Switching_consequence_policies_without_changing_mover_and_protected_actor_stays_alive() => InWaterScene((stage, scene) =>
    {
        // 1. Gradual policy (default): draining past 15 s takes 10 hp/s without instant death.
        stage.Player.Place(new(-4f, -2.5f, -3f), 0f);
        for (int i = 0; i < 16 * 60 + 15; i++) StepOne(stage, Vector2.Zero, crouchHeld: true);
        Assert.Equal(Fate.Alive, scene.PlayerFate);
        Assert.InRange(scene.HealthNow(), 79d, 91d);

        // 2. Switch to Immediate policy WITHOUT changing PlayerBody / InWater / OnFoot:
        // first with Protected = true -> goes Down, never Dead!
        scene.Revive();
        scene.SetProtected(true);
        scene.SetPolicy("immediate");
        for (int i = 0; i < 15 * 60 + 15; i++) StepOne(stage, Vector2.Zero, crouchHeld: true);
        Assert.Equal(Fate.Down, scene.PlayerFate);
        Assert.Contains("downed", stage.Notice);

        // 3. Same Immediate policy with Protected = false -> dies outright at depletion!
        scene.Revive();
        scene.SetProtected(false);
        scene.SetPolicy("immediate");
        for (int i = 0; i < 15 * 60 + 15; i++) StepOne(stage, Vector2.Zero, crouchHeld: true);
        Assert.Equal(Fate.Dead, scene.PlayerFate);
        Assert.Contains("drowned", stage.Notice);
    });

    [Fact]
    public void Saving_crouched_submerged_wader_preserves_wading_mode_and_allows_standing_on_reload()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "water");
        host.Call(engine =>
        {
            WaterScene scene = (WaterScene)stage.Scene;
            // Stand on the -1.0 m wading terrace (z = 2.25, calm depth = 1.0 m < WadeDepth 1.2 m), then crouch through Stage.Step:
            // crouched mouth sits at -1.0 + 1.1 - 0.22 = -0.12 m < -0.06 m -> Submerged while NOT swimming!
            stage.Player.Place(new(-2.5f, -1f, 2.25f), 0f, onFloor: true, crouched: false);
            stage.Player.ToggleCrouch();
            for (int i = 0; i < 10; i++) stage.Step(Step);

            Assert.False(stage.Player.Swims);
            Assert.True(stage.Player.Crouched);
            Assert.Equal(WaterState.Submerged, stage.Player.LastSwim.State);
            Assert.True(stage.Player.LastSwim.AirwaysSubmerged);
            Assert.False(stage.Player.ReadWater().Swimming);

            // Save and reload via Stage's real save/load path (InMemory store).
            Assert.Null(stage.Ask(new("save")));
            stage.Player.Place(WaterScene.Spawn, 0f, onFloor: true, crouched: false);
            stage.Step(Step);
            Assert.Null(stage.Ask(new("load", "mine")));
            while (stage.Scene.Loads) stage.Meanwhile();
            WaterScene reloadedScene = (WaterScene)stage.Scene;

            Assert.False(stage.Player.Swims);
            Assert.True(stage.Player.Crouched);
            Assert.Equal(WaterState.Submerged, reloadedScene.LastSwim.State);
            Assert.True(reloadedScene.LastSwim.AirwaysSubmerged);

            // Standing back up on reload must not be suppressed by swim mode and must not report a spurious swim exit.
            SwimPlan beforeStand = stage.Player.InWater.Prepare(
                reloadedScene.WaterAt(stage.Player.Feet), stage.Player.Feet, stage.Player.Size, 0f, Step, default);
            Assert.False(beforeStand.ExitedSwimming);

            stage.Player.ToggleCrouch();
            for (int i = 0; i < 10; i++) stage.Step(Step);
            Assert.False(stage.Player.Crouched);
            Assert.False(stage.Player.Swims);
            Assert.False(stage.Player.LastSwim.AirwaysSubmerged);
            Assert.Equal(WaterState.Wading, stage.Player.LastSwim.State);
        });
        host.Call(_ => stage.Dispose());
    }

    [Fact]
    public void PassTo_advances_to_target_hour_modulo_day_and_partially_recovers_air() => InWaterScene((stage, scene) =>
    {
        // Advance clock to 3599 s (1 second before hour 1:00) while dry on the bank.
        scene.AdvanceClock(3599d);
        Assert.Equal(3599d, scene.Clock.Now, 1e-6);

        // Spend 10 s of air (5 s left out of 15 s) while surfaced.
        scene.Bodies.Change(scene.PlayerId, WaterScene.AirGauge, -10d);
        Assert.Equal(5d, scene.ReadAir()!.Value.Current, 1e-6);

        // PassTo(1) from 3599 s advances by exactly 1 s (to 3600 s), recovering 4 air (5 -> 9), NOT full 15!
        HourCame toOne = scene.PassTo(1d);
        Assert.Null(toOne.Not);
        Assert.Equal(3600d, scene.Clock.Now, 1e-6);
        Assert.Equal(9d, scene.ReadAir()!.Value.Current, 1e-6);

        // PassTo(0) from 3600 s advances 23 hours (82800 s) forward to next midnight (86400 s), refilling air.
        HourCame toMidnight = scene.PassTo(0d);
        Assert.Null(toMidnight.Not);
        Assert.Equal(86400d, scene.Clock.Now, 1e-6);
        Assert.Equal(WaterScene.MaxAirSeconds, scene.ReadAir()!.Value.Current, 1e-6);

        // Submerge and verify PassTo is still refused under water.
        stage.Player.Place(new(-4f, -2.5f, -3f), 0f);
        StepFor(stage, Vector2.Zero, 15, crouchHeld: true);
        Assert.True(scene.Airway.IsSubmerged(scene.PlayerId));
        HourCame refused = scene.PassTo(2d);
        Assert.Equal(AirRules.DefaultUnseenRefusal, refused.Not);
    });

    [Fact]
    public void Island_keeps_existing_use_restrictions_while_swimming_on_InWater()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        stage.Play.Waits = true;

        // Walk to lake and into deep water until swimming.
        host.Call(_ => Assert.Null(stage.Ask(new("go", "lake"))));
        RunUntilIdle(host, stage, scene);
        host.Call(_ => Assert.Null(stage.Ask(new("hold", "forward", 9))));
        RunUntilIdle(host, stage, scene);
        Assert.True(stage.Player.Swims);
        Assert.Equal(WaterState.Swimming, stage.Player.LastSwim.State);

        // Island's existing combat restrictions stay owned by IslandScene.
        host.Call(_ =>
        {
            Refusal? shoot = stage.Ask(new("shoot"));
            Refusal? strike = stage.Ask(new("strike"));
            Assert.NotNull(shoot);
            Assert.Contains("swim", shoot!.Why, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(strike);
            Assert.Contains("swim", strike!.Why, StringComparison.OrdinalIgnoreCase);
        });
        host.Call(_ => stage.Dispose());
    }

    private static void RunUntilIdle(EngineTestHost host, Stage stage, IslandScene scene)
    {
        bool goes = true;
        for (int i = 0; goes; i++)
        {
            Loaded.Wait(host, () => stage);
            Assert.True(i < 2000, "Island walk never finished.");
            goes = host.Call(_ =>
            {
                for (int n = 0; n < 30; n++)
                    if (!stage.Step(Step)) return scene.Loads;
                return true;
            });
        }
    }

    private static void StepFor(Stage stage, Vector2 move, int steps, bool jumpHeld = false, bool crouchHeld = false)
    {
        for (int i = 0; i < steps; i++) StepOne(stage, move, jumpHeld, crouchHeld);
    }

    private static void StepOne(Stage stage, Vector2 move, bool jumpHeld = false, bool crouchHeld = false)
    {
        FpsInputFrame frame = new(move, JumpHeld: jumpHeld, JumpPressed: false, CrouchHeld: crouchHeld, SprintHeld: false,
            UseHeld: false, UsePressed: false, Vector2.Zero, Vector2.Zero);
        Vector3 was = stage.Player.Feet;
        WaterScene scene = (WaterScene)stage.Scene;
        stage.Player.Step(frame, Step, stage.Scene.Obstacles, stage.Scene.Water(was),
            ground: stage.Scene.Ground, place: stage.Scene.Place, collidersPending: stage.Scene.Loads,
            waterFact: stage.Scene.WaterAt(was), verticalIntent: stage.Scene.SwimVertical);
        scene.SteppedWater(stage.Player.LastSwim);
        scene.Step(Step, stage.Player.Feet);
    }

    private static void InWaterScene(Action<Stage, WaterScene> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "water");
        host.Call(_ => test(stage, (WaterScene)stage.Scene));
        host.Call(_ => stage.Dispose());
    }
}
