using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Moving;
using RustyWorlds.Tests.Walking;

namespace RustyWorlds.Tests.Moving;

public sealed class OnFootTests
{
    private const float Step = 1f / 60f;
    private const float StandingHeight = 1.8f, CrouchedHeight = 1.1f, Radius = .3f;

    [Fact]
    public void Low_roof_held_crouch_release_waits_for_headroom_and_survives_save_reload() => InWorld(
        [
            Floor(),
            // A low lintel 1.35 m high from z = -1 to z = -4: crouched (1.1 m) fits, standing (1.8 m) does not.
            Box(new(-3f, 1.35f, -4f), new(3f, 2.8f, -1f)),
        ],
        (engine, session) =>
        {
            MoveTuning tuning = new() { WalkSpeed = 4.5f, CrouchedSpeed = 2.2f, SprintSpeed = 7f, StrideLength = .9f };
            OnFoot foot = new(tuning);
            CharacterControllerConfig baseline = Config(engine);
            BodyRig body = BodyRig.At(baseline, new(0f, 0f, 1.5f));

            // Hold crouch and walk under the low opening.
            foot.Crouch(true, fromHold: true);
            Assert.True(foot.AboutTo);
            for (int i = 0; i < 120; i++) body.Step(engine, session, foot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.Equal(CharacterStance.Crouched, body.Last.Stance);
            Assert.InRange(body.Last.Feet.Z, -3.5f, -1.5f);
            Assert.Equal(CrouchedHeight, body.Last.Body.Height, .001f);
            Assert.Equal(CrouchedHeight - tuning.CrouchedEyeBelowTop, body.Last.Eyes.Y - body.Last.Feet.Y, .01f);

            // Release crouch while underneath: Engine blocks standing, speed stays crouched, AboutTo clears so a waiting world can rest.
            foot.Crouch(false, fromHold: true);
            Assert.True(foot.AboutTo);
            body.Step(engine, session, foot, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);
            Assert.True(body.Last.StandBlocked);
            Assert.Equal(CharacterStance.Crouched, body.Last.Stance);
            Assert.True(foot.StandWaits);
            Assert.False(foot.AboutTo);

            // Repeated hold-release calls while already waiting must not wake a waiting world.
            foot.Crouch(false, fromHold: true);
            Assert.False(foot.AboutTo);
            Assert.True(foot.StandWaits);

            // Moving while blocked under the roof still uses crouched speed, never standing speed.
            MovePlan blockedPlan = foot.Prepare(baseline, body.Motion, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.Equal(2.2f, blockedPlan.Config.Ground.ForwardSpeed, .001f);
            Assert.False(blockedPlan.CrouchRequested);

            // Save and restore into a new OnFoot while still underneath: stance and waiting stand survive, running does not.
            foot.Sprint(true);
            OnFootState saved = foot.Read();
            Assert.Equal(new OnFootState(CharacterStance.Crouched, true), saved);

            OnFoot restored = new(tuning);
            restored.Restore(saved);
            Assert.Equal(CharacterStance.Crouched, restored.Stance);
            Assert.True(restored.StandWaits);
            Assert.False(restored.SprintOn);
            Assert.False(restored.AboutTo);

            // Walk out into open room and check the exact transition step.
            int transitions = 0;
            Vector3 feetBeforeStand = default;
            for (int i = 0; i < 180; i++)
            {
                Vector3 priorFeet = body.Last.Feet;
                body.Step(engine, session, restored, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
                if (body.Last.StanceChanged)
                {
                    transitions++;
                    feetBeforeStand = priorFeet;
                    Assert.Equal(CharacterStance.Standing, body.Last.Stance);
                    Assert.False(body.Last.StandWaits);
                    Assert.False(body.Last.StandBlocked);
                    Assert.Equal(StandingHeight, body.Last.Body.Height, .001f);
                    Assert.Equal(StandingHeight - tuning.StandingEyeBelowTop, body.Last.Eyes.Y - body.Last.Feet.Y, .01f);
                    Assert.InRange(body.Last.Feet.Y - feetBeforeStand.Y, -.02f, .02f);
                }
            }
            Assert.Equal(1, transitions);
            Assert.Equal(CharacterStance.Standing, restored.Stance);
            Assert.False(restored.StandWaits);
        });

    [Fact]
    public void Low_roof_switched_crouch_drops_refused_stand_by_default_and_waits_when_opted_in() => InWorld(
        [
            Floor(),
            Box(new(-3f, 1.35f, -4f), new(3f, 2.8f, -1f)),
        ],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            MoveTuning tuning = new() { WalkSpeed = 4.5f, CrouchedSpeed = 2.5f };

            // Default switch: a refused stand drops back to crouched until the next press (docs/actions.md).
            OnFoot dropped = new(tuning);
            BodyRig body = BodyRig.At(baseline, new(0f, 0f, -2.5f), CharacterStance.Crouched);
            dropped.Place(CharacterStance.Crouched);
            body.Step(engine, session, dropped, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);

            dropped.ToggleCrouch();
            body.Step(engine, session, dropped, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);
            Assert.True(body.Last.StandBlocked);
            Assert.False(dropped.StandWaits);
            Assert.True(dropped.WantsCrouch);

            // Walking out into open room stays crouched until toggled again.
            for (int i = 0; i < 120; i++) body.Step(engine, session, dropped, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.Equal(CharacterStance.Crouched, body.Last.Stance);
            Assert.True(body.Last.Feet.Z < -4.5f);

            dropped.ToggleCrouch();
            body.Step(engine, session, dropped, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);
            Assert.Equal(CharacterStance.Standing, body.Last.Stance);

            // Opt-in waitIfBlocked: waits until room clears, or cancels on a second press while waiting.
            OnFoot waiting = new(tuning);
            body = BodyRig.At(baseline, new(0f, 0f, -2.5f), CharacterStance.Crouched);
            waiting.Place(CharacterStance.Crouched);
            waiting.ToggleCrouch(waitIfBlocked: true);
            body.Step(engine, session, waiting, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);
            Assert.True(waiting.StandWaits);
            Assert.False(waiting.WantsCrouch);

            // Pressing again while waiting cancels the pending stand.
            waiting.ToggleCrouch(waitIfBlocked: true);
            Assert.False(waiting.StandWaits);
            Assert.True(waiting.WantsCrouch);

            // Ask again and walk out: stands automatically once clear.
            waiting.ToggleCrouch(waitIfBlocked: true);
            for (int i = 0; i < 120; i++) body.Step(engine, session, waiting, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.Equal(CharacterStance.Standing, body.Last.Stance);
            Assert.False(waiting.StandWaits);
        });

    [Fact]
    public void Pushing_against_a_solid_wall_earns_no_steps_and_reports_blocked() => InWorld(
        [
            Floor(),
            Box(new(-5f, 0f, -2.5f), new(5f, 3f, -2f)),
        ],
        (engine, session) =>
        {
            MoveTuning tuning = new() { WalkSpeed = 4.5f, SprintSpeed = 7.5f, StrideLength = .9f };
            OnFoot foot = new(tuning);
            CharacterControllerConfig baseline = Config(engine);
            BodyRig body = BodyRig.At(baseline, new(0f, 0f, -1.65f));
            // Settle onto the floor right against the wall.
            for (int i = 0; i < 20; i++) body.Step(engine, session, foot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            long stepsBefore = foot.TotalSteps;

            foot.Sprint(true);
            float travelled = 0f;
            int earned = 0;
            int blockedCount = 0;
            for (int i = 0; i < 120; i++)
            {
                body.Step(engine, session, foot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
                travelled += body.Last.Travelled;
                earned += body.Last.StepsEarned;
                if (body.Last.Blocked) blockedCount++;
                Assert.False(body.Last.Sprinting);
                Assert.Equal(0f, body.Last.PaceShare);
            }
            Assert.Equal(0f, travelled);
            Assert.Equal(0, earned);
            Assert.Equal(stepsBefore, foot.TotalSteps);
            Assert.Equal(120, blockedCount);
        });

    [Fact]
    public void Sideways_shove_and_knockback_stay_distinct_from_deliberate_travel() => InWorld(
        [Floor()],
        (engine, session) =>
        {
            MoveTuning tuning = new() { WalkSpeed = 4.5f, StrideLength = .9f };
            OnFoot foot = new(tuning);
            CharacterControllerConfig baseline = Config(engine);
            BodyRig body = BodyRig.At(baseline, Vector3.Zero);
            for (int i = 0; i < 15; i++) body.Step(engine, session, foot, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);

            // 1. One-step shove (Doing.Goes() style): displaces sideways once, earns zero deliberate travel/steps, does NOT feed into next step.
            Vector3 before = body.Last.Feet;
            body.Step(engine, session, foot, baseline, Vector2.Zero, SurfaceGrip.Normal, Step, shove: new(.08f, 0f, 0f));
            Assert.True(body.Last.Shoved > .05f, $"Expected sideways shove > 0.05 m, got {body.Last.Shoved}");
            Assert.Equal(0f, body.Last.Travelled);
            Assert.Equal(0, body.Last.StepsEarned);
            Assert.Equal(Vector3.Zero, body.Motion.ExternalVelocity);
            float xAfterShove = body.Last.Feet.X;
            Assert.True(xAfterShove - before.X > .05f);

            // Next step with no shove does NOT coast sideways.
            body.Step(engine, session, foot, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);
            Assert.Equal(xAfterShove, body.Last.Feet.X, .001f);

            // 2. Real knockback impulse: preserved across subsequent steps while earning zero deliberate travel/steps.
            CharacterControllerConfig decaying = baseline with
            {
                ExternalMotion = baseline.ExternalMotion with { ExternalDecayPerSecond = 4f },
            };
            body.Step(engine, session, foot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step, impulse: new(6f, 0f, 0f));
            Assert.True(body.Motion.ExternalVelocity.X > 1f);
            Assert.Equal(0f, body.Last.Travelled);
            Assert.Equal(0, body.Last.StepsEarned);
            float totalKnockback = body.Last.Shoved;
            for (int i = 0; i < 20; i++)
            {
                body.Step(engine, session, foot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step);
                Assert.Equal(0f, body.Last.Travelled);
                Assert.Equal(0, body.Last.StepsEarned);
                totalKnockback += body.Last.Shoved;
            }
            Assert.True(totalKnockback > .5f, $"Expected multi-step knockback decay > 0.5 m, got {totalKnockback}");
            Assert.Equal(0, foot.TotalSteps);

            // 3. Walking forward while shoved sideways (no active knockback) separates deliberate forward travel from sideways shove.
            BodyRig walker = BodyRig.At(baseline, Vector3.Zero);
            for (int i = 0; i < 20; i++) walker.Step(engine, session, foot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            walker.Step(engine, session, foot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step, shove: new(.08f, 0f, 0f));
            Assert.True(walker.Last.Travelled > .04f, $"Expected forward deliberate travel, got {walker.Last.Travelled}");
            Assert.True(walker.Last.Shoved > .04f, $"Expected sideways shove, got {walker.Last.Shoved}");
            Assert.Equal(Vector3.Zero, walker.Motion.ExternalVelocity);

            // 4. Simultaneous real knockback + orthogonal shove keeps the knockback and strips the shove.
            BodyRig both = BodyRig.At(decaying, Vector3.Zero);
            both.Step(engine, session, foot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step, impulse: new(4f, 0f, 0f));
            float knockX = both.Motion.ExternalVelocity.X;
            both.Step(engine, session, foot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step, shove: new(0f, 0f, .05f));
            Assert.InRange(both.Motion.ExternalVelocity.X, knockX * .7f, knockX);
            Assert.Equal(0f, both.Motion.ExternalVelocity.Z, .001f);
        });

    [Fact]
    public void Same_direction_shove_under_low_grip_only_increases_shoved_distance() => InWorld(
        [Floor()],
        (engine, session) =>
        {
            MoveTuning tuning = new() { WalkSpeed = 4.5f, StrideLength = .9f };
            SurfaceGrip lowGrip = new() { Acceleration = .15f, Braking = .15f, Friction = .15f, Kind = "ice" };
            CharacterControllerConfig baseline = Config(engine);

            OnFoot controlFoot = new(tuning);
            OnFoot shovedFoot = new(tuning);
            BodyRig control = BodyRig.At(baseline, Vector3.Zero);
            BodyRig shoved = BodyRig.At(baseline, Vector3.Zero);

            // Settle at rest on flat ground, then take the first forward step with and without a 0.1 m forward shove.
            for (int i = 0; i < 5; i++)
            {
                control.Step(engine, session, controlFoot, baseline, Vector2.Zero, lowGrip, Step);
                shoved.Step(engine, session, shovedFoot, baseline, Vector2.Zero, lowGrip, Step);
            }

            control.Step(engine, session, controlFoot, baseline, new(0f, 1f), lowGrip, Step);
            shoved.Step(engine, session, shovedFoot, baseline, new(0f, 1f), lowGrip, Step, shove: new(0f, 0f, -.1f));

            Assert.True(control.Last.Travelled > 0f && control.Last.Travelled < .02f,
                $"Expected small first-step controlled travel under low grip, got {control.Last.Travelled}");
            Assert.Equal(control.Last.Travelled, shoved.Last.Travelled, .0002f);
            Assert.Equal(control.Last.Speed, shoved.Last.Speed, .01f);
            Assert.Equal(control.Last.PaceShare, shoved.Last.PaceShare, .005f);
            Assert.Equal(controlFoot.StrideProgress, shovedFoot.StrideProgress, .0002f);
            Assert.Equal(control.Last.StepsEarned, shoved.Last.StepsEarned);
            Assert.Equal(0f, control.Last.Shoved, .0001f);
            Assert.InRange(shoved.Last.Shoved, .09f, .105f);
        });

    [Fact]
    public void Opposing_one_step_shove_preserves_knockback_on_subsequent_steps() => InWorld(
        [Floor()],
        (engine, session) =>
        {
            MoveTuning tuning = new() { WalkSpeed = 4.5f, StrideLength = .9f };
            CharacterControllerConfig decaying = Config(engine) with
            {
                ExternalMotion = Config(engine).ExternalMotion with { ExternalDecayPerSecond = 4f },
            };

            OnFoot controlFoot = new(tuning);
            OnFoot opposedFoot = new(tuning);
            OnFoot canceledFoot = new(tuning);
            BodyRig control = BodyRig.At(decaying, Vector3.Zero);
            BodyRig opposed = BodyRig.At(decaying, Vector3.Zero);
            BodyRig canceled = BodyRig.At(decaying, Vector3.Zero);

            control.Motion = control.Motion with { ExternalVelocity = new(4f, 0f, 0f) };
            opposed.Motion = opposed.Motion with { ExternalVelocity = new(4f, 0f, 0f) };
            canceled.Motion = canceled.Motion with { ExternalVelocity = new(4f, 0f, 0f) };

            // Step 1: control has knockback only; opposed gets -0.1 m X (-6 m/s) shove; canceled gets exact -4*Step shove.
            float beforeOpposedX = opposed.Position.X;
            float beforeCanceledX = canceled.Position.X;
            control.Step(engine, session, controlFoot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step);
            opposed.Step(engine, session, opposedFoot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step, shove: new(-.1f, 0f, 0f));
            canceled.Step(engine, session, canceledFoot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step, shove: new(-4f * Step, 0f, 0f));

            // Opposing shove moves -X this step only; exact cancellation stays put this step; both preserve the decaying +X knockback.
            Assert.True(opposed.Position.X < beforeOpposedX - .02f, $"Expected opposing shove to move -X on this step, got dx={opposed.Position.X - beforeOpposedX}");
            Assert.Equal(beforeCanceledX, canceled.Position.X, .001f);
            Assert.Equal(control.Motion.ExternalVelocity.X, opposed.Motion.ExternalVelocity.X, .001f);
            Assert.Equal(control.Motion.ExternalVelocity.X, canceled.Motion.ExternalVelocity.X, .001f);
            Assert.True(opposed.Motion.ExternalVelocity.X > 3.5f);

            // Step 2 (no shove): next-step velocity and displacement match the knockback-only control.
            float controlX1 = control.Position.X;
            float opposedX1 = opposed.Position.X;
            float canceledX1 = canceled.Position.X;
            control.Step(engine, session, controlFoot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step);
            opposed.Step(engine, session, opposedFoot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step);
            canceled.Step(engine, session, canceledFoot, decaying, Vector2.Zero, SurfaceGrip.Normal, Step);

            Assert.Equal(control.Motion.ExternalVelocity.X, opposed.Motion.ExternalVelocity.X, .001f);
            Assert.Equal(control.Motion.ExternalVelocity.X, canceled.Motion.ExternalVelocity.X, .001f);
            Assert.Equal(control.Position.X - controlX1, opposed.Position.X - opposedX1, .001f);
            Assert.Equal(control.Position.X - controlX1, canceled.Position.X - canceledX1, .001f);
        });

    [Fact]
    public void Moving_platform_carry_and_origin_move_earn_no_deliberate_travel_or_steps() => InWorld(
        [Floor()],
        (engine, session) =>
        {
            MoveTuning tuning = new() { WalkSpeed = 4.5f, StrideLength = .5f };
            OnFoot foot = new(tuning);
            CharacterControllerConfig baseline = Config(engine) with
            {
                Platform = Config(engine).Platform with { CarryTranslation = true },
            };
            BodyRig body = BodyRig.At(baseline, new(0f, 1f, 0f));

            // Stand on a moving platform sliding +X at 3 m/s.
            Vector3 platformPos = new(0f, .5f, 0f);
            Vector3 platformVel = new(3f, 0f, 0f);
            float carriedTotal = 0f;
            bool aboard = false;
            for (int i = 0; i < 45; i++)
            {
                platformPos += platformVel * Step;
                CharacterObstacle deck = new(99, new Transform(platformPos, Quaternion.Identity, Vector3.One),
                    new(-2f, -.5f, -2f), new(2f, .5f, 2f), true, platformVel, Vector3.Zero);
                CharacterSupport support = aboard
                    ? new CharacterSupport(true, CharacterSupportLifecycle.Active, 99, deck.Transform)
                    : default;
                body.Step(engine, session, foot, baseline, Vector2.Zero, SurfaceGrip.Normal, Step,
                    obstacles: new[] { deck }, support: support);
                aboard = body.LastReceipt.Platform.Present || body.LastReceipt.Ground.SourceEntity == 99;
                if (body.Last.Carried > 0f)
                {
                    carriedTotal += body.Last.Carried;
                    Assert.Equal(0f, body.Last.Travelled);
                    Assert.Equal(0, body.Last.StepsEarned);
                }
            }
            Assert.True(carriedTotal > .5f, $"Expected platform carry > 0.5 m, got {carriedTotal}");
            Assert.Equal(0, foot.TotalSteps);

            // Origin rebase earns no travel and no steps.
            Vector3 offset = new(256f, 0f, -128f);
            body.MoveOrigin(foot, offset);
            Assert.Equal(0, foot.TotalSteps);
            Assert.Equal(0f, foot.StrideProgress);
        });

    [Fact]
    public void Changing_grip_on_a_slope_changes_stopping_slide()
    {
        float drySlide = SlideOnSlope(SurfaceGrip.Normal);
        float iceSlide = SlideOnSlope(new SurfaceGrip { Acceleration = .15f, Braking = .06f, Friction = .12f, Kind = "ice" });
        Assert.True(iceSlide > drySlide * 2.5f, $"Expected ice slide ({iceSlide:F3} m) >> dry slide ({drySlide:F3} m).");
    }

    [Fact]
    public void Sprint_disabled_hold_and_toggle_behave_as_configured() => InWorld(
        [Floor()],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);

            // 1. Sprint disabled (SprintSpeed = null).
            OnFoot noSprint = new(new MoveTuning { WalkSpeed = 4.5f, SprintSpeed = null });
            BodyRig body = BodyRig.At(baseline, Vector3.Zero);
            noSprint.Sprint(true);
            noSprint.ToggleSprint();
            Assert.False(noSprint.SprintOn);
            for (int i = 0; i < 60; i++) body.Step(engine, session, noSprint, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.False(body.Last.Sprinting);
            Assert.InRange(body.Last.Speed, 4.3f, 4.7f);

            // 2. Switched sprint: accelerates to sprint speed, ends on stop, does not resume by itself.
            OnFoot runner = new(new MoveTuning { WalkSpeed = 4.5f, SprintSpeed = 7.5f, CrouchedSpeed = 2.5f });
            body = BodyRig.At(baseline, Vector3.Zero);
            runner.ToggleSprint();
            Assert.True(runner.SprintSwitched);
            for (int i = 0; i < 60; i++) body.Step(engine, session, runner, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.True(body.Last.Sprinting);
            Assert.InRange(body.Last.Speed, 7.2f, 7.7f);

            // Stopping cancels switched sprint by default.
            body.Step(engine, session, runner, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);
            Assert.False(runner.SprintSwitched);
            for (int i = 0; i < 60; i++) body.Step(engine, session, runner, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.False(body.Last.Sprinting);
            Assert.InRange(body.Last.Speed, 4.3f, 4.7f);

            // Crouching cancels switched sprint when CrouchedSprintSpeed is null.
            runner.ToggleSprint();
            Assert.True(runner.SprintSwitched);
            runner.Crouch(true, fromHold: false);
            Assert.False(runner.SprintSwitched);

            // KeepSprintWhenStopped keeps switched sprint across a pause in movement.
            OnFoot sticky = new(new MoveTuning { WalkSpeed = 4.5f, SprintSpeed = 7.5f, KeepSprintWhenStopped = true });
            body = BodyRig.At(baseline, Vector3.Zero);
            sticky.ToggleSprint();
            body.Step(engine, session, sticky, baseline, Vector2.Zero, SurfaceGrip.Normal, Step);
            Assert.True(sticky.SprintSwitched);
            sticky.DropSprint();
            Assert.False(sticky.SprintSwitched);
        });

    [Fact]
    public void Custom_speed_rules_vary_by_direction_character_load_and_surface() => InWorld(
        [Floor()],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            CharacterSpeedRules rules = new() { CharacterFactor = 1.2f, LoadFactor = 1f };
            MoveTuning tuning = new() { WalkSpeed = 4f, SprintSpeed = 7f, BackwardShare = .6f, StrafeShare = .8f };
            OnFoot foot = new(tuning, rules);
            BodyRig body = BodyRig.At(baseline, Vector3.Zero);

            float forward = MeasureSpeed(engine, session, foot, baseline, ref body, new(0f, 1f), SurfaceGrip.Normal);
            float strafe = MeasureSpeed(engine, session, foot, baseline, ref body, new(1f, 0f), SurfaceGrip.Normal);
            float backward = MeasureSpeed(engine, session, foot, baseline, ref body, new(0f, -1f), SurfaceGrip.Normal);
            Assert.True(forward > strafe && strafe > backward, $"Expected forward ({forward:F2}) > strafe ({strafe:F2}) > backward ({backward:F2}).");

            // Mud surface halves speed.
            float mud = MeasureSpeed(engine, session, foot, baseline, ref body, new(0f, 1f), new SurfaceGrip { Speed = .5f, Kind = "mud" });
            Assert.InRange(mud, forward * .45f, forward * .55f);

            // Over-encumbered (load factor 0) stops horizontal travel.
            rules.LoadFactor = 0f;
            for (int i = 0; i < 40; i++) body.Step(engine, session, foot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.Equal(0f, body.Last.Travelled);
        });

    [Fact]
    public void Stepping_aside_for_swimming_earns_no_steps_and_resumes_cleanly() => InWorld(
        [Floor()],
        (engine, session) =>
        {
            MoveTuning tuning = new() { WalkSpeed = 4.5f, SprintSpeed = 7.5f, StrideLength = 1f };
            OnFoot foot = new(tuning);
            CharacterControllerConfig baseline = Config(engine);
            BodyRig body = BodyRig.At(baseline, Vector3.Zero);

            // Build partial stride and switched sprint on land.
            foot.ToggleSprint();
            for (int i = 0; i < 6; i++) body.Step(engine, session, foot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.True(foot.StrideProgress > 0f);
            Assert.True(foot.SprintSwitched);
            long landSteps = foot.TotalSteps;

            // Step aside for swimming: cancels switched sprint, clears partial stride, earns 0 steps.
            CharacterMovementRequest swim = new(CharacterMovementMode.Swimming, 0f, 3.5f, 8f, 2f,
                new(-20f, -2f, -20f), new(20f, 3f, 20f), 1f, 1.5f, 0f, default);
            for (int i = 0; i < 30; i++)
            {
                body.Step(engine, session, foot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step, aside: true, movement: swim);
                Assert.True(body.Last.SteppedAside);
                Assert.Equal(0f, body.Last.Travelled);
                Assert.Equal(0, body.Last.StepsEarned);
                Assert.Equal(0f, foot.StrideProgress);
            }
            Assert.False(foot.SprintSwitched);
            Assert.Equal(landSteps, foot.TotalSteps);

            // Resume on land: no jump in speed, no half-step left over.
            body.Step(engine, session, foot, baseline, new(0f, 1f), SurfaceGrip.Normal, Step);
            Assert.False(body.Last.SteppedAside);
            Assert.False(body.Last.Sprinting);
            Assert.Equal(0, body.Last.StepsEarned);
            Assert.True(foot.StrideProgress < .2f, $"Expected fresh stride after swim, got {foot.StrideProgress}");
        });

    private static float SlideOnSlope(SurfaceGrip grip)
    {
        float slide = 0f;
        // 15-degree ramp rising along -Z: walkable (< 45 deg), wide enough to run up and release.
        const float slope = .25f;
        Vector3[] vertices =
        [
            new(-6f, 0f, 6f), new(6f, 0f, 6f), new(6f, 0f, 0f), new(-6f, 0f, 0f),
            new(6f, 20f * slope, -20f), new(-6f, 20f * slope, -20f),
        ];
        Triangle[] triangles =
        [
            new(0, 1, 2), new(0, 2, 3),
            new(3, 2, 4), new(3, 4, 5),
        ];
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
                new[] { new StaticMeshAsset(1, 0, (uint)vertices.Length, 0, (uint)triangles.Length) },
                vertices, triangles,
                new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));
            CharacterControllerConfig baseline = Config(engine);
            OnFoot foot = new(new MoveTuning { WalkSpeed = 5f });
            BodyRig body = BodyRig.At(baseline, new(0f, .25f * slope + .05f, -1f));
            for (int i = 0; i < 60; i++) body.Step(engine, session, foot, baseline, new(0f, 1f), grip, Step);
            Vector3 releasedAt = body.Last.Feet;
            for (int i = 0; i < 90; i++) body.Step(engine, session, foot, baseline, Vector2.Zero, grip, Step);
            slide = Vector2.Distance(new(releasedAt.X, releasedAt.Z), new(body.Last.Feet.X, body.Last.Feet.Z));
        });
        return slide;
    }

    private static float MeasureSpeed(IEngineContext engine, SpatialSession session, OnFoot foot, CharacterControllerConfig baseline,
        ref BodyRig body, Vector2 wish, SurfaceGrip grip)
    {
        for (int i = 0; i < 40; i++) body.Step(engine, session, foot, baseline, Vector2.Zero, grip, Step);
        for (int i = 0; i < 40; i++) body.Step(engine, session, foot, baseline, wish, grip, Step);
        return body.Last.Speed;
    }

    private static CharacterControllerConfig Config(IEngineContext engine)
    {
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        return standard with
        {
            Shape = standard.Shape with { StandingHeight = StandingHeight, CrouchedHeight = CrouchedHeight, Radius = Radius },
            Ground = standard.Ground with { ForwardSpeed = 4.5f, BackwardSpeed = 4.5f, StrafeSpeed = 4.5f },
            Air = standard.Air with { MaximumSpeed = 4.5f, WishSpeedCap = 4.5f },
            Vertical = standard.Vertical with { Gravity = 20f, JumpSpeed = 6.5f },
        };
    }

    private static (Vector3 Min, Vector3 Max) Floor() => (new(-25f, -1f, -25f), new(25f, 0f, 25f));
    private static (Vector3 Min, Vector3 Max) Box(Vector3 min, Vector3 max) => (min, max);

    private static void InWorld((Vector3 Min, Vector3 Max)[] boxes, Action<IEngineContext, SpatialSession> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
            List<Vector3> vertices = [];
            List<Triangle> triangles = [];
            foreach ((Vector3 min, Vector3 max) in boxes) AddBox(vertices, triangles, min, max);
            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
                new[] { new StaticMeshAsset(1, 0, (uint)vertices.Count, 0, (uint)triangles.Count) },
                vertices.ToArray(), triangles.ToArray(),
                new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));
            test(engine, session);
        });
    }

    private static void AddBox(List<Vector3> vertices, List<Triangle> triangles, Vector3 min, Vector3 max)
    {
        uint b = (uint)vertices.Count;
        vertices.AddRange([
            new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z),
            new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z),
        ]);
        triangles.AddRange([
            new(b + 0, b + 2, b + 1), new(b + 0, b + 3, b + 2),
            new(b + 4, b + 5, b + 6), new(b + 4, b + 6, b + 7),
            new(b + 0, b + 1, b + 5), new(b + 0, b + 5, b + 4),
            new(b + 3, b + 7, b + 6), new(b + 3, b + 6, b + 2),
            new(b + 0, b + 4, b + 7), new(b + 0, b + 7, b + 3),
            new(b + 1, b + 2, b + 6), new(b + 1, b + 6, b + 5),
        ]);
    }

    private sealed class CharacterSpeedRules : IMoveRules
    {
        public float CharacterFactor { get; set; } = 1f;
        public float LoadFactor { get; set; } = 1f;

        public MoveSpeeds Speeds(in MoveContext context)
        {
            float forward = (context.Stance == CharacterStance.Crouched ? 2.2f : context.Sprinting ? 7f : 4f) * CharacterFactor * LoadFactor;
            return MoveSpeeds.Directional(forward, backwardShare: .6f, strafeShare: .8f);
        }
    }

    private struct BodyRig
    {
        public Vector3 Position;
        public CharacterMotion Motion;
        public ulong Sequence;
        public MoveStep Last;
        public CharacterStepReceipt LastReceipt;

        public static BodyRig At(CharacterControllerConfig config, Vector3 feet, CharacterStance stance = CharacterStance.Standing)
        {
            float h = stance == CharacterStance.Crouched ? config.Shape.CrouchedHeight : config.Shape.StandingHeight;
            Vector3 pos = feet + Vector3.UnitY * (h / 2f + config.Shape.ContactSkin);
            return new BodyRig
            {
                Position = pos,
                Motion = new CharacterMotion(Vector3.Zero, Vector3.Zero, true, stance, 0f, 0f, 0f, false, 0,
                    Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, pos.Y, pos.Y, 0, 0),
            };
        }

        public void Step(IEngineContext engine, SpatialSession session, OnFoot foot, CharacterControllerConfig baseline,
            Vector2 way, SurfaceGrip grip, float seconds, Vector3 shove = default, Vector3 impulse = default,
            bool aside = false, CharacterMovementRequest movement = default,
            ReadOnlyMemory<CharacterObstacle> obstacles = default, CharacterSupport support = default)
        {
            CharacterMotion before = Motion;
            MovePlan plan = foot.Prepare(baseline, before, way, grip, seconds, shove, impulse, aside);
            CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                session, Position, before, support, obstacles, ReadOnlyMemory<CharacterMeshInstance>.Empty, plan.Config,
                new CharacterControllerCommand(movement, plan.Wish, 0f, false, false, plan.CrouchRequested,
                    plan.ExternalVelocity, plan.ExternalImpulse, seconds, ++Sequence)));
            LastReceipt = receipt;
            Last = foot.Settle(plan, before, receipt, seconds);
            Position = receipt.Transform.Translation;
            Motion = Last.Motion;
        }

        public void MoveOrigin(OnFoot foot, Vector3 by)
        {
            Position += by;
            Motion = Motion.Rebased(by);
            foot.MoveOrigin(by);
        }
    }
}

[Collection(ByThemselves.Name)]
public sealed class OnFootAllocationTests
{
    private const float Step = 1f / 60f;

    [Fact]
    public void Preparing_and_settling_on_foot_allocates_nothing_per_step()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
            Vector3[] vertices = [new(-40f, 0f, 40f), new(40f, 0f, 40f), new(40f, 0f, -40f), new(-40f, 0f, -40f)];
            Triangle[] triangles = [new(0, 1, 2), new(0, 2, 3)];
            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
                new[] { new StaticMeshAsset(1, 0, 4, 0, 2) }, vertices, triangles,
                new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

            CharacterControllerConfig baseline = engine.Spatial.DefaultCharacterControllerConfig();
            OnFoot foot = new(new MoveTuning { WalkSpeed = 4.5f, SprintSpeed = 7.5f, CrouchedSpeed = 2.5f });
            foot.Sprint(true);
            Vector3 pos = new(0f, baseline.Shape.StandingHeight / 2f + baseline.Shape.ContactSkin, 0f);
            CharacterMotion motion = new(Vector3.Zero, Vector3.Zero, true, CharacterStance.Standing, 0f, 0f, 0f, false, 0,
                Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, pos.Y, pos.Y, 0, 0);
            ulong seq = 0;

            void OneStep()
            {
                CharacterMotion before = motion;
                MovePlan plan = foot.Prepare(baseline, before, new(0f, 1f), SurfaceGrip.Normal, Step);
                CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                    session, pos, before, default, default, ReadOnlyMemory<CharacterMeshInstance>.Empty, plan.Config,
                    new CharacterControllerCommand(default, plan.Wish, 0f, false, false, plan.CrouchRequested,
                        plan.ExternalVelocity, plan.ExternalImpulse, Step, ++seq)));
                MoveStep settled = foot.Settle(plan, before, receipt, Step);
                pos = receipt.Transform.Translation;
                motion = settled.Motion;
            }

            // Warm up JIT and Engine caches.
            for (int i = 0; i < 30; i++) OneStep();

            int zeroCount = 0;
            const int samples = 120;
            for (int i = 0; i < samples; i++)
            {
                long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
                OneStep();
                if (GC.GetAllocatedBytesForCurrentThread() - beforeBytes == 0) zeroCount++;
            }
            Assert.True(zeroCount > samples / 2, $"Only {zeroCount}/{samples} steps allocated 0 bytes.");
        });
    }
}
