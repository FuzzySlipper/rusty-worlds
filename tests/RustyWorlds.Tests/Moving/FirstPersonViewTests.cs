using System.Globalization;
using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Flying;
using RustyWorlds.Moving;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Moving;

public sealed class FirstPersonViewTests
{
    private const float Step = 1f / 60f;
    private const float StandingHeight = 1.8f, CrouchedHeight = 1.1f, Radius = .3f;

    [Fact]
    public void Standing_crouched_stairs_water_recovery_and_origin_move_align_eyes_and_gaze() => InWorld(
        [
            Floor(),
            // Three gentle stairs leading north from z = -1 to z = -4, rising 0.25 m each.
            Box(new(-2f, 0f, -2f), new(2f, .25f, -1f)),
            Box(new(-2f, 0f, -3f), new(2f, .50f, -2f)),
            Box(new(-2f, 0f, -4f), new(2f, .75f, -3f)),
            // A 0.4 m engulfing pillar around (8, 0, 3) to trigger a real Engine unresolved penetration for recovery.
            Box(new(7.8f, 0f, 2.8f), new(8.2f, 2.0f, 3.2f)),
        ],
        (engine, session) =>
        {
            using FpsInput input = new(engine, ConfigFor(75f), []);
            MoveTuning moveTuning = new() { WalkSpeed = 4.5f, CrouchedSpeed = 2.5f };
            OnFoot onFoot = new(moveTuning);
            InWater inWater = new();
            BodyRecovery recovery = new();
            FirstPersonView view = new(new ViewTuning { WorldFovDegrees = 75f, HandFovDegrees = 55.1f });
            CharacterControllerConfig baseline = CharacterConfig(engine);
            BodyRig body = BodyRig.At(baseline, new(0f, 0f, 1.5f));
            Vector3 target = new(0f, 1.2f, -8f);

            view.Place(new LookState(0f, 0f));
            using Camera camera = engine.CameraView.CreateCamera(view.Describe(body.Eyes(view), input));

            // 1. Standing: spawn sample emits Cut = 1, then normal sample emits Cut = 0; Gaze aims straight at target.
            view.LookAt(body.Eyes(view), target, input.Config.PointerLookConfig);
            CameraSampleRequest initial = view.Sample(camera, body.Eyes(view), input, 0.0);
            Assert.Equal((byte)1, initial.Cut);
            AssertGazeHits(view.GazeAt(body.Eyes(view)), target);

            body.Step(engine, session, onFoot, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);
            CameraSampleRequest standingSample = view.Sample(camera, body.Eyes(view), input, Step);
            Assert.Equal((byte)0, standingSample.Cut);
            float standingEyeY = body.Eyes(view).Y;
            Assert.Equal(StandingHeight - view.Tuning.StandingEyeBelowTop, standingEyeY - body.Last.Feet.Y, .02f);

            // 2. Crouched: eye drops cleanly without a cut; re-aiming at the same target stays aligned.
            onFoot.Crouch(true, fromHold: true);
            for (int i = 0; i < 6; i++)
                body.Step(engine, session, onFoot, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);
            Assert.Equal(CharacterStance.Crouched, body.Last.Stance);
            Vector3 crouchedEyes = body.Eyes(view);
            Assert.Equal(StandingHeight - CrouchedHeight, standingEyeY - crouchedEyes.Y, .03f);
            view.LookAt(crouchedEyes, target, input.Config.PointerLookConfig);
            AssertGazeHits(view.GazeAt(crouchedEyes), target);
            Assert.Equal((byte)0, view.Sample(camera, crouchedEyes, input, 0.2).Cut);

            // Stand back up and walk up the stairs: eyes rise smoothly with NO cut.
            onFoot.Crouch(false, fromHold: true);
            for (int i = 0; i < 75; i++)
            {
                body.Step(engine, session, onFoot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
                Assert.Equal((byte)0, view.Sample(camera, body.Eyes(view), input, 0.3 + i * Step).Cut);
            }
            Assert.True(body.Last.Feet.Y > 0.65f, $"Expected body on top step, feet={body.Last.Feet}");
            Vector3 stairEyes = body.Eyes(view);
            Assert.True(stairEyes.Y > standingEyeY + 0.65f);
            view.LookAt(stairEyes, target, input.Config.PointerLookConfig);
            AssertGazeHits(view.GazeAt(stairEyes), target);

            // 3. Swimming and diving (#13169): eyes move underwater smoothly with NO cut.
            WaterFact deepPool = WaterFact.Still(surface: 2.0f, bed: -3.0f, extent: 10f);
            body.PlaceAt(new(0f, 0.4f, 1.5f), CharacterStance.Standing);
            view.Place(new LookState(0f, 0f));
            Assert.Equal((byte)1, view.Sample(camera, body.Eyes(view), input, 2.0).Cut);
            float floatEyeY = body.Eyes(view).Y;
            for (int i = 0; i < 45; i++)
            {
                body.StepWater(engine, session, onFoot, inWater, baseline, deepPool, verticalIntent: -1f, Step);
                Assert.Equal((byte)0, view.Sample(camera, body.Eyes(view), input, 2.1 + i * Step).Cut);
            }
            Assert.True(body.LastSwim.Swimming);
            Assert.True(body.Eyes(view).Y < floatEyeY - 0.1f, $"Expected diving to lower eyes: {floatEyeY} -> {body.Eyes(view).Y}");
            view.LookAt(body.Eyes(view), target, input.Config.PointerLookConfig);
            AssertGazeHits(view.GazeAt(body.Eyes(view)), target);

            // 4. Penetration recovery (#13168): real Engine unresolved penetration moves back to safe ground, emits Cut = 1 and preserves facing.
            Barriers barriers = new(engine.Spatial, session);
            WalkGround ground = new(barriers);
            Spot safe = new("room", new(0f, 0f, 3.0f), view.Look.YawRadians);
            recovery.NoteHealthy(safe, new BodySize(Radius, StandingHeight), CharacterStance.Standing, grounded: true, collidersReady: true);
            LookState beforeRecovery = view.Look;
            Vector3 trappedFeet = new(8f, 0f, 3.0f);
            EngineCallException realPenetration = Assert.Throws<EngineCallException>(() =>
                engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                    session, trappedFeet + Vector3.UnitY * (StandingHeight * .5f + baseline.Shape.ContactSkin),
                    new CharacterMotion(Vector3.Zero, Vector3.Zero, true, CharacterStance.Standing, 0, 0, 0, false, 0,
                        Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, 0, 0, 0, 0),
                    default, default,
                    ReadOnlyMemory<CharacterMeshInstance>.Empty, baseline,
                    new CharacterControllerCommand(default, Vector2.Zero, view.Look.YawRadians, false, false, false, Vector3.Zero, Vector3.Zero, Step, 999))));
            Assert.True(BodyRecovery.IsUnresolvedPenetration(realPenetration));
            RecoveryResult recovered = recovery.Recover(
                ground,
                new Spot("room", trappedFeet, view.Look.YawRadians),
                body.Motion,
                new BodySize(Radius, StandingHeight),
                baseline.Shape.ContactSkin,
                static s => s.Feet,
                static v => new Spot("room", v, 0f),
                default,
                collidersPending: false,
                realPenetration,
                Step);
            Assert.True(recovered.Moved);
            body.PlaceAt(recovered.Spot!.Value.Feet, recovered.Motion.Stance);
            view.Cut();
            Assert.Equal(beforeRecovery, view.Look);
            Assert.Equal((byte)1, view.Sample(camera, body.Eyes(view), input, 3.0).Cut);
            Assert.Equal((byte)0, view.Sample(camera, body.Eyes(view), input, 3.0 + Step).Cut);

            // 5. Origin move: shifts coordinates, emits Cut = 1, preserves facing, and aligns with shifted target.
            Vector3 shift = new(40f, 0f, -25f);
            Vector3 shiftedTarget = target + shift;
            view.LookAt(body.Eyes(view), target, input.Config.PointerLookConfig);
            LookState facingBeforeShift = view.Look;
            body.ShiftOrigin(shift);
            view.MoveOrigin();
            Assert.Equal(facingBeforeShift, view.Look);
            AssertGazeHits(view.GazeAt(body.Eyes(view)), shiftedTarget);
            Assert.Equal((byte)1, view.Sample(camera, body.Eyes(view), input, 4.0).Cut);
            Assert.Equal((byte)0, view.Sample(camera, body.Eyes(view), input, 4.0 + Step).Cut);
        });

    [Fact]
    public void Separate_world_and_fixed_hand_lens_and_aim_override_preserve_framing_facts() => InWorld([Floor()], (engine, _) =>
    {
        // Chaos pair: 75° world default, 55.1° fixed held-item lens.
        using FpsInput input = new(engine, ConfigFor(75f), []);
        FirstPersonView chaosView = new(new ViewTuning { WorldFovDegrees = 75f, HandFovDegrees = 55.1f });
        using Camera camera = engine.CameraView.CreateCamera(chaosView.Describe(new(0, 1.65f, 0), input));

        ViewLens defaultLens = chaosView.Lens(input);
        Assert.Equal(75d, defaultLens.WorldFovDegrees, 3);
        Assert.Equal(55.1d, defaultLens.HandFovDegrees, 3);
        ViewFraming defaultFraming = chaosView.Framing(input, 0.55f, 16f / 9f);

        // Compare narrow (55°) and wide (100°) world lenses against the same fixed 55.1° hand lens.
        engine.PlayerOptions.Change(new PlayerOptionChangeRequest("fieldOfView", "55"));
        input.Consume([], 0f);
        CameraSampleRequest narrow = chaosView.Sample(camera, new(0, 1.65f, 0), input, 0.0);
        ViewFraming narrowFraming = chaosView.Framing(input, 0.55f, 16f / 9f);
        Assert.Equal(55d, narrow.Descriptor.Projection.FovYDegrees, 3);
        Assert.Equal(55.1d, narrow.Descriptor.ViewmodelFovYDegrees, 3);

        engine.PlayerOptions.Change(new PlayerOptionChangeRequest("fieldOfView", "100"));
        input.Consume([], 0f);
        CameraSampleRequest wide = chaosView.Sample(camera, new(0, 1.65f, 0), input, 0.1);
        ViewFraming wideFraming = chaosView.Framing(input, 0.55f, 16f / 9f);
        Assert.Equal(100d, wide.Descriptor.Projection.FovYDegrees, 3);
        Assert.Equal(55.1d, wide.Descriptor.ViewmodelFovYDegrees, 3);

        // Hand frustum half-extents stay identical while the world frustum widens.
        Assert.Equal(defaultFraming.HalfHeight, narrowFraming.HalfHeight, 4);
        Assert.Equal(defaultFraming.HalfWidth, wideFraming.HalfWidth, 4);
        Assert.True(wideFraming.WorldHalfWidth > defaultFraming.WorldHalfWidth);
        Assert.True(narrowFraming.WorldHalfWidth < defaultFraming.WorldHalfWidth);

        // Aim override (Wandering style): narrows on world time, freezes when dt == 0, scales turning speed.
        engine.PlayerOptions.Change(new PlayerOptionChangeRequest("fieldOfView", "70"));
        input.Consume([], 0f);
        float playerWorldFov = input.FieldOfView(75f);
        Assert.Equal(70f, playerWorldFov, 1);
        FirstPersonView aimView = new(new ViewTuning
        {
            WorldFovDegrees = 75f,
            HandFovDegrees = 0f,
            AimWorldScale = 0.65f,
            AimHandFovDegrees = 55.1f,
            AimTransitionSeconds = 0.2f,
            AimTurnScale = 0.5f,
        });
        aimView.Aiming = true;
        aimView.Advance(0f); // World held -> zero progress.
        Assert.Equal(0f, aimView.AimProgress);
        Assert.Equal(0d, aimView.Lens(input).HandFovDegrees);

        aimView.Advance(0.1f); // Halfway into aim.
        Assert.Equal(0.5f, aimView.AimProgress, 3);
        Assert.Equal(0.75f, aimView.Lens(input).TurnScale, 3);

        aimView.Advance(0.1f); // Fully aimed.
        Assert.Equal(1f, aimView.AimProgress, 3);
        ViewLens aimed = aimView.Lens(input);
        Assert.Equal(FirstPersonView.Narrowed(70d, 0.65d), aimed.WorldFovDegrees, 3);
        Assert.Equal(55.1d, aimed.HandFovDegrees, 3);
        Assert.Equal(0.5f, aimed.TurnScale, 3);

        // Turning while aimed turns at half speed compared to un-aimed.
        FirstPersonView hipView = new(aimView.Tuning);
        ProductInputEvent[] moveRight = [new() { Kind = InputEventKind.PointerDelta, X = 200f, Y = 0f }];
        FpsInputFrame fHip = input.Consume(moveRight, 0f);
        hipView.ApplyLook(input, in fHip, 0f);
        FpsInputFrame fAim = input.Consume(moveRight, 0f);
        aimView.ApplyLook(input, in fAim, 0f);
        Assert.Equal(hipView.YawDegrees * 0.5f, aimView.YawDegrees, 0.05f);
    });

    [Fact]
    public void Visual_motion_never_alters_gaze_stays_on_target_at_arms_length_and_30m_and_respects_camera_motion_zero_and_held_world() => InWorld([Floor()], (engine, _) =>
    {
        using FpsInput input = new(engine, ConfigFor(75f, movesCamera: true), []);
        FirstPersonView view = new(new ViewTuning { WorldFovDegrees = 75f, HandFovDegrees = 55.1f });
        Vector3 eyes = new(0f, 1.65f, 0f);
        view.Place(new LookState(0f, 0f));
        using Camera camera = engine.CameraView.CreateCamera(view.Describe(eyes, input));

        Gaze gazeBefore = view.GazeAt(eyes);
        ViewOffset huge = new(new Vector3(0.40f, 0.30f, 0.20f), PitchDegrees: 6f, YawDegrees: 6f, RollDegrees: 15f);

        // Motion ON (100%): bounded to MaxVisualOffsetMetres / MaxVisualAngleDegrees / MaxVisualRollDegrees; Gaze untouched.
        engine.PlayerOptions.Change(new PlayerOptionChangeRequest("cameraMotion", "100"));
        input.Consume([], 0f);
        CameraSampleRequest onSample = view.Sample(camera, eyes, input, 0.0, visualOffset: huge);
        Assert.Equal(gazeBefore, view.GazeAt(eyes));
        Assert.Equal(CameraBasisMode.Explicit, onSample.Descriptor.BasisMode);
        Assert.Equal(view.Tuning.MaxVisualOffsetMetres, Vector3.Distance(eyes, onSample.Descriptor.Pose.Position), 0.002f);
        double combinedAngle = double.Hypot(
            onSample.Descriptor.Pose.PitchDegrees - view.PitchDegrees,
            onSample.Descriptor.Pose.YawDegrees - view.YawDegrees);
        Assert.Equal(view.Tuning.MaxVisualAngleDegrees, combinedAngle, 0.01);
        Assert.Equal(view.Tuning.MaxVisualRollDegrees, Math.Abs(view.LastRollDegrees), 0.01);

        // The crosshair must not lie: drawn centre ray still strikes a person-sized (0.30 m radius) target on Gaze at 1.5 m and 30 m.
        Vector3 drawnForward = onSample.Descriptor.Basis.Forward;
        Vector3 drawnOrigin = onSample.Descriptor.Pose.Position;
        foreach (float distance in new[] { 1.5f, 30f })
        {
            Vector3 targetCentre = gazeBefore.Eyes + gazeBefore.Forward * distance;
            float miss = PointToRayDistance(targetCentre, drawnOrigin, drawnForward);
            Assert.True(miss < Radius, $"Crosshair missed target at {distance} m by {miss:0.000} m (radius {Radius:0.00} m).");
        }

        // Held world: changing visualOffset does not sway while worldHeld == true, yet turning responds immediately.
        ViewOffset different = new(new Vector3(-0.05f, -0.04f, 0f), PitchDegrees: -0.3f, YawDegrees: -0.3f, RollDegrees: -2f);
        CameraSampleRequest heldSample = view.Sample(camera, eyes, input, 0.0, visualOffset: different, worldHeld: true);
        Assert.Equal(onSample.Descriptor.Pose.Position, heldSample.Descriptor.Pose.Position);
        Assert.Equal(onSample.Descriptor.Pose.YawDegrees, heldSample.Descriptor.Pose.YawDegrees, 4);

        // Motion OFF (0%): drawn camera is bit-for-bit identical to Gaze (even if worldHeld is true).
        engine.PlayerOptions.Change(new PlayerOptionChangeRequest("cameraMotion", "0"));
        input.Consume([], 0f);
        CameraSampleRequest offSample = view.Sample(camera, eyes, input, 0.0, visualOffset: huge, worldHeld: true);
        Assert.Equal(CameraBasisMode.Derived, offSample.Descriptor.BasisMode);
        Assert.Equal(gazeBefore.Eyes, offSample.Descriptor.Pose.Position);
        Assert.Equal(view.PitchDegrees, offSample.Descriptor.Pose.PitchDegrees, 6);
        Assert.Equal(view.YawDegrees, offSample.Descriptor.Pose.YawDegrees, 6);
        Assert.Equal(0d, view.LastRollDegrees);
    });

    [Fact]
    public void Visual_offset_never_pushes_eye_into_wall_low_ceiling_or_across_water_surface() => InWorld(
        [
            Floor(),
            // Wall on the right at x = 0.10 m.
            Box(new(0.10f, 0f, -5f), new(1.10f, 3f, 5f)),
            // Low ceiling at y = 1.02 m over z = -4..-1 (crouched eye at y = 0.95 m has 0.07 m headroom).
            Box(new(-3f, 1.02f, -4f), new(-0.5f, 2.5f, -1f)),
        ],
        (engine, session) =>
        {
            Barriers barriers = new(engine.Spatial, session);
            FirstPersonView view = new();
            view.Place(new LookState(0f, 0f));

            // 1. Leaning right next to wall at x = 0.10 m: margin 0.08 m caps offset to <= 0.02 m (never clips wall).
            Gaze nearWall = view.GazeAt(new(0f, 1.65f, 0f));
            CameraPose wallPose = view.DrawnPose(in nearWall, new ViewOffset(new(0.05f, 0f, 0f)), cameraMotion: 1f,
                new ViewClearance(barriers), worldHeld: false, out _);
            Assert.True(wallPose.Position.X <= 0.025f, $"Eye leaned too close to wall x=0.10: {wallPose.Position}");
            Assert.True(wallPose.Position.X > 0f);

            // Leaning away from the wall (-X) gets full room.
            CameraPose awayPose = view.DrawnPose(in nearWall, new ViewOffset(new(-0.05f, 0f, 0f)), cameraMotion: 1f,
                new ViewClearance(barriers), worldHeld: false, out _);
            Assert.Equal(-0.05f, awayPose.Position.X, 0.002f);

            // 2. Bobbing up crouched under low ceiling at y = 1.02 m: clearance 0.07 m < margin 0.08 m -> zero upward poke.
            Gaze underCeiling = view.GazeAt(new(-1.5f, 0.95f, -2.5f));
            CameraPose ceilingPose = view.DrawnPose(in underCeiling, new ViewOffset(new(0f, 0.05f, 0f)), cameraMotion: 1f,
                new ViewClearance(barriers), worldHeld: false, out _);
            Assert.True(ceilingPose.Position.Y <= 0.955f, $"Eye poked toward low ceiling y=1.02: {ceilingPose.Position}");

            // 3. Water surface at y = 1.60 m: eye above surface never dips below surface + margin; eye below never pokes above.
            Gaze aboveWater = view.GazeAt(new(-1.5f, 1.65f, 2f));
            CameraPose abovePose = view.DrawnPose(in aboveWater, new ViewOffset(new(0f, -0.05f, 0f)), cameraMotion: 1f,
                new ViewClearance(barriers, WaterSurfaceY: 1.60f), worldHeld: false, out _);
            Assert.True(abovePose.Position.Y >= 1.639f, $"Eye dipped toward water surface y=1.60: {abovePose.Position}");

            Gaze belowWater = view.GazeAt(new(-1.5f, 1.55f, 2f));
            CameraPose belowPose = view.DrawnPose(in belowWater, new ViewOffset(new(0f, 0.05f, 0f)), cameraMotion: 1f,
                new ViewClearance(barriers, WaterSurfaceY: 1.60f), worldHeld: false, out _);
            Assert.True(belowPose.Position.Y <= 1.561f, $"Submerged eye poked toward surface y=1.60: {belowPose.Position}");
        });

    [Fact]
    public void Pointer_sensitivity_and_inversion_apply_on_zero_step_redraw() => InWorld([Floor()], (engine, _) =>
    {
        using FpsInput input = new(engine, ConfigFor(75f), []);
        FirstPersonView view = new();
        ProductInputEvent[] delta = [new() { Kind = InputEventKind.PointerDelta, X = 100f, Y = 50f }];

        // Baseline sensitivity & non-inverted with dt = 0 (redraw with no simulation step).
        view.Place(new LookState(0f, 0f));
        FpsInputFrame f1 = input.Consume(delta, 0f);
        view.ApplyLook(input, in f1, hostSeconds: 0f);
        float baseYaw = view.YawDegrees, basePitch = view.PitchDegrees;
        Assert.NotEqual(0f, baseYaw);
        Assert.NotEqual(0f, basePitch);

        // Double mouse speed (200%) + invert vertical via Engine PlayerOptions, still dt = 0.
        engine.PlayerOptions.Change(new PlayerOptionChangeRequest("mouseSpeed", "200"));
        engine.PlayerOptions.Change(new PlayerOptionChangeRequest("mouseInverted", "on"));
        view.Place(new LookState(0f, 0f));
        FpsInputFrame f2 = input.Consume(delta, 0f);
        view.ApplyLook(input, in f2, hostSeconds: 0f);
        Assert.Equal(baseYaw * 2f, view.YawDegrees, 0.1f);
        Assert.Equal(-basePitch * 2f, view.PitchDegrees, 0.1f);

        // Zero delta does not alter LookState.
        LookState exact = view.Look;
        FpsInputFrame empty = input.Consume([], 0f);
        view.ApplyLook(input, in empty, hostSeconds: 0f);
        Assert.Equal(exact, view.Look);
    });

    [Fact]
    public void FlyingView_cut_back_to_ground_preserves_facing_and_steady_state_allocates_zero_bytes() => InWorld([Floor()], (engine, _) =>
    {
        using FpsInput input = new(engine, ConfigFor(75f, movesCamera: true), []);
        FirstPersonView view = new(new ViewTuning { WorldFovDegrees = 75f, HandFovDegrees = 55.1f });
        Vector3 eyes = new(0f, 1.65f, 0f);
        LookState facing = new(0.6f, -0.2f);
        view.Place(facing);
        using Camera camera = engine.CameraView.CreateCamera(view.Describe(eyes, input));

        Assert.Equal((byte)1, view.Sample(camera, eyes, input, 0.0).Cut);
        Assert.Equal((byte)0, view.Sample(camera, eyes, input, Step).Cut);

        FlyingView flying = new(new SimpleOver(() => (eyes, view.Look)));
        flying.GoOver(40f, -8f, 55f, new LookState(0f, -1.1f));
        CameraSampleRequest mapCut = view.Sample(camera, eyes, input, 2 * Step, flying);
        Assert.Equal((byte)1, mapCut.Cut);
        Assert.Equal(CameraInterpolation.Latest, mapCut.Interpolation);
        Assert.Equal(0d, mapCut.DelaySeconds);
        Assert.Equal((byte)0, view.Sample(camera, eyes, input, 3 * Step, flying).Cut);

        // Returning to ground emits Cut = 1, restores Position interpolation, and preserves exact player facing.
        flying.Return();
        CameraSampleRequest groundCut = view.Sample(camera, eyes, input, 4 * Step, flying);
        Assert.Equal((byte)1, groundCut.Cut);
        Assert.Equal(CameraInterpolation.Position, groundCut.Interpolation);
        Assert.Equal(view.Tuning.SampleDelaySeconds, groundCut.DelaySeconds, 6);
        Assert.Equal(facing, view.Look);
        Assert.Equal(eyes, groundCut.Descriptor.Pose.Position);
        Assert.Equal((byte)0, view.Sample(camera, eyes, input, 5 * Step, flying).Cut);

        // Zero heap allocations in steady-state Look + Advance + Sample loop.
        FpsInputFrame zeroFrame = default;
        ViewOffset steadyOffset = new(new(0.02f, 0.01f, 0f), RollDegrees: 0.5f);
        Memory.None(() =>
        {
            FirstPersonView steadyView = new(new ViewTuning { WorldFovDegrees = 75f, HandFovDegrees = 55.1f });
            steadyView.Place(facing);
            for (int i = 0; i < 20; i++)
            {
                steadyView.ApplyLook(input, in zeroFrame, Step);
                steadyView.Advance(Step);
                steadyView.Sample(camera, eyes, input, 6 * Step + i * Step, visualOffset: steadyOffset);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                steadyView.ApplyLook(input, in zeroFrame, Step);
                steadyView.Advance(Step);
                steadyView.Sample(camera, eyes, input, 10.0 + i * Step, visualOffset: steadyOffset);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    });

    // --- Helpers ---

    private static void SetOption(IEngineContext engine, string keyHint, string value)
    {
        ReadOnlySpan<PlayerOptionEntry> entries = engine.PlayerOptions.ReadEntries().Span;
        foreach (PlayerOptionEntry entry in entries)
        {
            if (entry.Name.Contains(keyHint, StringComparison.OrdinalIgnoreCase)
                || entry.Label.Contains(keyHint, StringComparison.OrdinalIgnoreCase))
            {
                engine.PlayerOptions.Change(new PlayerOptionChangeRequest(entry.Name, value));
                return;
            }
        }
        string known = string.Join(", ", entries.ToArray().Select(e => $"{e.Name} ({e.Label})"));
        throw new InvalidOperationException($"No Engine player option matching '{keyHint}'. Available: {known}");
    }

    private static FpsInputConfig ConfigFor(float fov, bool movesCamera = false) => FpsInputConfig.Standard with
    {
        FieldOfViewDegrees = fov,
        MovesCamera = movesCamera,
    };

    private static CharacterControllerConfig CharacterConfig(IEngineContext engine)
    {
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        return standard with
        {
            Shape = standard.Shape with { StandingHeight = StandingHeight, CrouchedHeight = CrouchedHeight, Radius = Radius },
            Ground = standard.Ground with { ForwardSpeed = 4.5f, BackwardSpeed = 4.5f, StrafeSpeed = 4.5f },
        };
    }

    private static void AssertGazeHits(in Gaze gaze, Vector3 target)
    {
        float dist = PointToRayDistance(target, gaze.Eyes, gaze.Forward);
        Assert.True(dist < 0.01f, $"Gaze missed target {target} from {gaze.Eyes} along {gaze.Forward} by {dist:0.0000} m.");
    }

    private static float PointToRayDistance(Vector3 point, Vector3 origin, Vector3 unitDir)
    {
        Vector3 toPoint = point - origin;
        float along = Vector3.Dot(toPoint, unitDir);
        Assert.True(along > 0f, $"Target lies behind ray: along={along}");
        return Vector3.Distance(point, origin + unitDir * along);
    }

    private static void InWorld(IReadOnlyList<(Vector3 Min, Vector3 Max)> boxes, Action<IEngineContext, SpatialSession> run)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
            BuildWorld(engine, session, boxes);
            run(engine, session);
        });
    }

    private static (Vector3 Min, Vector3 Max) Floor() => (new(-40f, -1f, -40f), new(40f, 0f, 40f));
    private static (Vector3 Min, Vector3 Max) Box(Vector3 min, Vector3 max) => (min, max);

    private static void BuildWorld(IEngineContext engine, SpatialSession session, IReadOnlyList<(Vector3 Min, Vector3 Max)> boxes)
    {
        List<Vector3> vertices = [];
        List<Triangle> triangles = [];
        foreach ((Vector3 min, Vector3 max) in boxes)
        {
            uint b = (uint)vertices.Count;
            vertices.AddRange([
                new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z),
                new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z),
            ]);
            triangles.AddRange([
                // -Z (north face, outward -Z)
                new(b + 0, b + 3, b + 2), new(b + 0, b + 2, b + 1),
                // +Z (south face, outward +Z)
                new(b + 4, b + 5, b + 6), new(b + 4, b + 6, b + 7),
                // -Y (bottom, outward -Y)
                new(b + 0, b + 1, b + 5), new(b + 0, b + 5, b + 4),
                // +Y (top, outward +Y)
                new(b + 3, b + 7, b + 6), new(b + 3, b + 6, b + 2),
                // -X (west, outward -X)
                new(b + 0, b + 4, b + 7), new(b + 0, b + 7, b + 3),
                // +X (east, outward +X)
                new(b + 1, b + 2, b + 6), new(b + 1, b + 6, b + 5),
            ]);
        }
        engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
            new[] { new StaticMeshAsset(1, 0, (uint)vertices.Count, 0, (uint)triangles.Count) },
            vertices.ToArray(), triangles.ToArray(),
            new[] { new StaticMeshInstance(2, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));
    }

    private sealed class SimpleOver(Func<(Vector3 Eyes, LookState Look)> player) : IFlownOver
    {
        public (Vector3 Eyes, LookState Look) Player => player();
        public float? GroundUnder(Vector3 eyes) => 0f;
        public string? SetDown(Vector3 eyes, LookState look) => null;
    }

    private sealed class BodyRig
    {
        private Vector3 position;
        private CharacterMotion motion;
        private ulong seq;
        private float skin;
        public MoveStep Last { get; private set; }
        public SwimStep LastSwim { get; private set; }
        public CharacterMotion Motion => motion;

        public static BodyRig At(CharacterControllerConfig config, Vector3 feet)
        {
            BodyRig rig = new() { skin = config.Shape.ContactSkin };
            rig.PlaceAt(feet, CharacterStance.Standing);
            return rig;
        }

        public void PlaceAt(Vector3 feet, CharacterStance stance)
        {
            float h = stance == CharacterStance.Crouched ? CrouchedHeight : StandingHeight;
            position = feet + Vector3.UnitY * (h * .5f + skin);
            motion = new CharacterMotion(Vector3.Zero, Vector3.Zero, true, stance, 0, 0, 0, false, 0,
                Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, position.Y, position.Y, 0, 0);
        }

        public void ShiftOrigin(Vector3 by)
        {
            position += by;
            motion = motion.Rebased(by);
        }

        public Vector3 Eyes(FirstPersonView view)
        {
            BodySize size = new(Radius, motion.Stance == CharacterStance.Crouched ? CrouchedHeight : StandingHeight);
            return view.EyesFromCentre(position, size, motion.Stance);
        }

        public void Step(IEngineContext engine, SpatialSession session, OnFoot onFoot, CharacterControllerConfig baseline, Vector2 wish, SurfaceGrip grip, float seconds)
        {
            MovePlan plan = onFoot.Prepare(baseline, motion, wish, grip, seconds);
            CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                session, position, motion, default, default, ReadOnlyMemory<CharacterMeshInstance>.Empty, plan.Config,
                new CharacterControllerCommand(default, plan.Wish, 0f, false, false, plan.CrouchRequested, plan.ExternalVelocity, plan.ExternalImpulse, seconds, ++seq)));
            Last = onFoot.Settle(plan, motion, receipt, seconds);
            position = receipt.Transform.Translation;
            motion = Last.Motion;
        }

        public void StepWater(IEngineContext engine, SpatialSession session, OnFoot onFoot, InWater inWater, CharacterControllerConfig baseline, WaterFact water, float verticalIntent, float seconds)
        {
            BodySize size = new(Radius, motion.Stance == CharacterStance.Crouched ? CrouchedHeight : StandingHeight);
            Vector3 feet = position - Vector3.UnitY * (size.Height * .5f);
            SwimPlan swim = inWater.Prepare(water, feet, size, verticalIntent, seconds, motion);
            MovePlan plan = onFoot.Prepare(baseline, swim.Motion, Vector2.Zero, SurfaceGrip.Normal, seconds, aside: swim.Swimming);
            CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                session, position, swim.Motion, default, default, ReadOnlyMemory<CharacterMeshInstance>.Empty, plan.Config,
                new CharacterControllerCommand(swim.Movement, plan.Wish, 0f, false, verticalIntent > 0f, plan.CrouchRequested, swim.Carries, plan.ExternalImpulse, seconds, ++seq)));
            Last = onFoot.Settle(plan, swim.Motion, receipt, seconds);
            position = receipt.Transform.Translation;
            motion = Last.Motion;
            LastSwim = inWater.Settle(swim, receipt, Last.Body);
        }
    }
}
