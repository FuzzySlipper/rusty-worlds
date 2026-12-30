using System.Numerics;
using Crossroads.Field;
using Crossroads.Holding;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Crossroads.Water;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Moving;
using RustyWorlds.Playing;

namespace Crossroads.Tests;

/// <summary>
/// Crossroads proof tests for #13166: one authoritative <see cref="Gaze"/> for pointing, prompts, strikes, shots,
/// spells, throwing and carrying; aligned eyes across standing/crouched/stairs/water/recovery/origin moves; separate
/// world and fixed 55.1° hand lenses (Chaos 75° / 55.1° pair); pointer sensitivity &amp; inversion on zero-step redraws;
/// explicit camera cuts in <c>field</c> via <see cref="RustyWorlds.Flying.FlyingView"/>; and zero feel changes in
/// <c>ring</c>, <c>street</c>, <c>hands</c>, <c>water</c> and <c>field</c>.
/// </summary>
public sealed class PlayerViewTests
{
    private const float Step = 1f / 60f;

    [Fact]
    public void One_gaze_drives_pointing_prompt_carrying_strikes_shots_and_spells_even_with_visual_motion_on()
    {
        // 1. Street: Pointing, Use prompt, Lifting, Holding and Throwing all read Gaze — never the drawn camera.
        Loaded.InTheWindow("street", (product, window) =>
        {
            Stage stage = product.Stage;
            Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
            stage.Play.Waits = false;
            window.Update(4);

            stage.Player.Place(new(-2.2f, .02f, 7.6f), 0f, onFloor: true);
            stage.Player.LookAt(StreetMap.CrateUpper.Centre);
            window.Update(3);
            Gaze steadyGaze = stage.Player.Gaze;
            string? steadyAt = stage.Hands!.Pointing.At?.Id;
            string steadyPrompt = stage.PromptText;
            Assert.Equal(Crossroads.Street.Street.CrateUpperId, steadyAt);
            Assert.Contains("Lift", steadyPrompt);

            // Turn on visual eye motion demo: drawn camera shifts and rolls, but Gaze, Pointing and prompt stay identical.
            product.ViewDebug.SetMotionDemo("on");
            window.Update(12);
            Assert.Equal(steadyGaze, stage.Player.Gaze);
            Assert.Equal(steadyAt, stage.Hands.Pointing.At?.Id);
            Assert.Equal(steadyPrompt, stage.PromptText);

            // Lift and throw along level Gaze while visual motion is active: Carrying uses Gaze, not drawn camera.
            Assert.Null(stage.Ask(new("lift", Crossroads.Street.Street.CrateUpperId)));
            Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);
            stage.Player.LookAt(new(0f, 1.5f, 0f));
            window.Update(15);
            Gaze throwGaze = stage.Player.Gaze;
            Assert.Null(stage.Ask(new("throw")));
            Assert.Null(street.CarriedByPlayer);
            window.Update(3);
            Assert.True(street.Carrying!.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose thrown));
            Assert.Equal(CarryPhase.Airborne, thrown.Phase);
            // Thrown horizontal velocity follows Gaze.Forward, not rolled/offset drawn pose.
            Vector2 gazeXZ = Vector2.Normalize(new(throwGaze.Forward.X, throwGaze.Forward.Z));
            Vector2 velXZ = Vector2.Normalize(new(thrown.LinearVelocity.X, thrown.LinearVelocity.Z));
            Assert.True(Vector2.Dot(gazeXZ, velXZ) > 0.99f, $"Throw direction diverged from Gaze: {velXZ} vs {gazeXZ}");
        });

        // 2. Hands: Centre ray, rifle shot and left-hand bolt resolve identically from Gaze.Eyes — including aiming low
        //    on the 5 m far post (FarTargetStart + UnitY * 0.45), where launching from chest/hip height would hit the floor!
        foreach (bool motionDemo in (bool[])[false, true])
        {
            var low = ShootHandsAt(HoldingGame.FarTargetStart + Vector3.UnitY * 0.45f, motionDemo, crouched: false);
            Assert.Equal((2, "far-post", "far-post"), (low.Hits, low.RifleTarget, low.BoltTarget));

            var crouched = ShootHandsAt(HoldingGame.FarTargetStart + Vector3.UnitY * 0.85f, motionDemo, crouched: true);
            Assert.Equal((2, "far-post", "far-post"), (crouched.Hits, crouched.RifleTarget, crouched.BoltTarget));
        }
        var offMid = ShootHandsAt(HoldingGame.FarTargetStart + Vector3.UnitY * 1.15f, motionDemo: false, crouched: false);
        var onMid = ShootHandsAt(HoldingGame.FarTargetStart + Vector3.UnitY * 1.15f, motionDemo: true, crouched: false);
        Assert.Equal(offMid.Gaze, onMid.Gaze);
        Assert.Equal(offMid.Hits, onMid.Hits);
        Assert.Equal("far-post", onMid.RifleTarget);
        Assert.Equal("far-post", onMid.BoltTarget);
    }

    [Fact]
    public void Field_map_view_cuts_to_ground_and_back_preserving_facing_and_step_down_cuts_cleanly() => Loaded.InTheWindow("field", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(4);

        // Set a distinct non-zero facing on the ground.
        stage.Player.LookBy(37, -12);
        window.Update(2);
        LookState groundFacing = stage.Player.Looks;
        Vector3 groundEyes = stage.Player.Eyes;
        Assert.Equal((byte)0, stage.Player.View.LastSample.Cut);

        // Cut to the valley map view through FlyingView (the single path back to the ground).
        stage.View.GoOver(40f, -8f, 55f, new LookState(0f, -1.1f));
        window.Update(1);
        Assert.True(stage.View.IsUp);
        Assert.Equal((byte)1, stage.Player.View.LastSample.Cut);
        Assert.Equal(CameraInterpolation.Latest, stage.Player.View.LastSample.Interpolation);
        window.Update(1);
        Assert.Equal((byte)0, stage.Player.View.LastSample.Cut);

        // Cut back to ground: Cut = 1, Position interpolation restored, exact facing preserved (never smoothed across valley).
        stage.View.Return();
        window.Update(1);
        Assert.False(stage.View.IsUp);
        Assert.Equal((byte)1, stage.Player.View.LastSample.Cut);
        Assert.Equal(CameraInterpolation.Position, stage.Player.View.LastSample.Interpolation);
        Assert.Equal(groundFacing, stage.Player.Looks);
        Assert.Equal(groundEyes, stage.Player.Eyes);
        window.Update(1);
        Assert.Equal((byte)0, stage.Player.View.LastSample.Cut);

        // Map travel + step down across the valley also cuts cleanly onto the new ground.
        Assert.Null(stage.Ask(new("field-go")));
        Assert.Null(stage.Ask(new("field-step-down")));
        window.Update(1);
        Assert.Equal((byte)1, stage.Player.View.LastSample.Cut);
        window.Update(1);
        Assert.Equal((byte)0, stage.Player.View.LastSample.Cut);
    });

    [Fact]
    public void Chaos_75_and_55_1_hand_lens_pair_narrow_vs_wide_world_and_zero_step_pointer_redraw() => Loaded.InTheWindow("hands", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(4);

        // Apply Chaos's fixed 55.1° hand lens while comparing 55° narrow, 75° default, and 100° wide world lenses.
        product.ViewDebug.SetHandLens("55.1");
        product.ViewDebug.SetWorldFov("75");
        window.Update(1);
        CameraDescriptor d75 = stage.Player.View.LastSample.Descriptor;
        Assert.Equal(75d, d75.Projection.FovYDegrees, 3);
        Assert.Equal(55.1d, d75.ViewmodelFovYDegrees, 3);

        product.ViewDebug.SetWorldFov("55");
        window.Update(1);
        CameraDescriptor d55 = stage.Player.View.LastSample.Descriptor;
        Assert.Equal(55d, d55.Projection.FovYDegrees, 3);
        Assert.Equal(55.1d, d55.ViewmodelFovYDegrees, 3);

        product.ViewDebug.SetWorldFov("100");
        window.Update(1);
        CameraDescriptor d100 = stage.Player.View.LastSample.Descriptor;
        Assert.Equal(100d, d100.Projection.FovYDegrees, 3);
        Assert.Equal(55.1d, d100.ViewmodelFovYDegrees, 3);

        // Pause the world (0 simulation steps) and send a pointer redraw: look responds immediately, world time stays fixed,
        // and visual motion does not sway while held.
        Assert.Null(stage.Ask(new("pause")));
        product.ViewDebug.SetMotionDemo("on");
        window.Update(1);
        double playedBefore = stage.Played;
        float yawBefore = stage.Player.YawDegrees;
        Vector3 drawnBefore = stage.Player.View.LastDrawnPose.Position;

        window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 120f, Y = -40f });
        Assert.Equal(playedBefore, stage.Played);
        Assert.True(stage.Player.YawDegrees > yawBefore + 1f, $"Expected immediate turn on held redraw: {yawBefore} -> {stage.Player.YawDegrees}");
        Assert.Equal(drawnBefore, stage.Player.View.LastDrawnPose.Position);
    });

    [Fact]
    public void Water_swimming_and_diving_move_eyes_without_cutting_and_keep_visual_motion_clear_of_surface() => Loaded.InTheWindow("water", (product, window) =>
    {
        Stage stage = product.Stage;
        WaterScene water = (WaterScene)stage.Scene;
        stage.Play.Waits = false;
        window.Update(4);

        // Place in deep pool (surface y = 1.6 m, bed y = -1.8 m), settle, then dive under.
        stage.Player.Place(new(-4f, 0.2f, -2f), 0f, onFloor: false);
        window.Update(1);
        Assert.Equal((byte)1, stage.Player.View.LastSample.Cut);
        window.Update(20);
        Assert.True(stage.Player.Swims);
        float floatEyeY = stage.Player.Eyes.Y;
        Assert.Equal((byte)0, stage.Player.View.LastSample.Cut);

        // Dive downward by holding Crouch (C): eyes drop smoothly with zero cuts.
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyC, Edge = InputEdge.Pressed });
        for (int i = 0; i < 45; i++)
        {
            window.Update(1);
            Assert.Equal((byte)0, stage.Player.View.LastSample.Cut);
        }
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyC, Edge = InputEdge.Released });
        Assert.True(stage.Player.Eyes.Y < floatEyeY - 0.15f, $"Expected diving eyes below {floatEyeY}, got {stage.Player.Eyes.Y}");

        // Surface clearance: with WaterUnder active, visual offset never pushes the drawn eye across the surface.
        float? surface = water.WaterUnder(stage.Player.Eyes);
        Assert.NotNull(surface);
        CameraPose pose = stage.Player.View.DrawnPose(stage.Player.Gaze, new ViewOffset(new(0f, 0.05f, 0f)), 1f,
            new ViewClearance(water.Ground.Barriers, surface), worldHeld: false, out _);
        if (stage.Player.Eyes.Y < surface.Value)
            Assert.True(pose.Position.Y < surface.Value, $"Submerged visual eye crossed water surface {surface.Value}: {pose.Position.Y}");
    });

    [Theory]
    [InlineData("ring")]
    [InlineData("street")]
    [InlineData("hands")]
    [InlineData("water")]
    [InlineData("field")]
    public void No_feel_changes_in_existing_scenes_eyes_direction_and_descriptor_match_defaults(string scene) => Loaded.InTheWindow(scene, (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(5);
        stage.Player.LookBy(15, -5);
        window.Update(5);

        CameraSampleRequest sample = stage.Player.View.LastSample;
        Assert.Equal(ViewOffset.None, stage.Player.VisualOffset);
        Assert.Equal(0d, sample.Descriptor.ViewmodelFovYDegrees);
        Assert.Equal(CameraBasisMode.Derived, sample.Descriptor.BasisMode);
        Assert.Equal(stage.Player.Eyes, sample.Descriptor.Pose.Position);
        Assert.Equal(stage.Player.PitchDegrees, sample.Descriptor.Pose.PitchDegrees, 5);
        Assert.Equal(stage.Player.YawDegrees, sample.Descriptor.Pose.YawDegrees, 5);
        Assert.Equal(0d, stage.Player.View.LastRollDegrees);
        Assert.Equal(1d / 60d, sample.DelaySeconds, 6);
        Assert.Equal(CameraInterpolation.Position, sample.Interpolation);
        Assert.Equal((byte)0, sample.Cut);
    });

    private static (int Hits, Gaze Gaze, string? RifleTarget, string? BoltTarget) ShootHandsAt(Vector3 targetPoint, bool motionDemo, bool crouched)
    {
        int hits = 0;
        Gaze gaze = default;
        string? rifleTarget = null, boltTarget = null;
        Loaded.InTheWindow("hands", (product, window) =>
        {
            Stage stage = product.Stage;
            HoldingGame game = ((HoldingScene)stage.Scene).Game;
            stage.Play.Waits = false;
            if (motionDemo) product.ViewDebug.SetMotionDemo("on");
            if (crouched) stage.Player.Crouch(true);
            window.Update(8);

            // Verify centre ray from authoritative Gaze.Eyes clears the floor/walls all the way to the target point on the post.
            stage.Player.LookAt(targetPoint);
            window.Update(4);
            Assert.Null(stage.Ask(new("equip", HoldingGame.Rifle)));
            window.Update(50);
            gaze = stage.Player.Gaze;
            Assert.False(stage.Scene.Ground.Barriers.Stops(Reaching.Look, gaze.Eyes, targetPoint));

            // Rifle shot must strike the exact target under the centre ray (not the floor!).
            int hitsBeforeRifle = game.TotalHits;
            Assert.Null(stage.Ask(new("strike")));
            window.Update(50);
            Assert.Equal(hitsBeforeRifle + 1, game.TotalHits);
            rifleTarget = game.LastHitTarget;

            // Left-hand bolt must also strike the exact target under the centre ray (not the floor!).
            int hitsBeforeBolt = game.TotalHits;
            Assert.Null(stage.Ask(new("bolt")));
            window.Update(55);
            Assert.Equal(hitsBeforeBolt + 1, game.TotalHits);
            boltTarget = game.LastHitTarget;
            hits = game.TotalHits;
        });
        return (hits, gaze, rifleTarget, boltTarget);
    }
}
