using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Moving;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Saving;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Moving;

public sealed class ClimbingTests
{
    private const float Step = 1f / 60f;
    private const float StandingHeight = 1.8f, Radius = .3f;
    private static readonly Vector3 FacingWall = new(0f, 0f, -1f);

    [Fact]
    public void ClimbHolds_reads_steepness_overhangs_box_lean_loose_topout_and_poorest_grip()
    {
        ClimbHoldTuning tuning = ClimbHoldTuning.Default;

        // 1. Clean vertical face with varying grips topping out into open air -> poorest grip (0.4), TopsOut = true.
        ClimbSample[] wallWithLedge =
        [
            new(0.25, 0.10, Vector3.UnitZ, 1.0f),
            new(0.75, 0.10, Vector3.UnitZ, 0.8f),
            new(1.25, 0.10, Vector3.UnitZ, 0.4f),
            new(1.75, 0.10, Vector3.UnitZ, 0.9f),
            new(2.25, null, Vector3.Zero, 0f),
        ];
        ClimbHold ledgeHold = ClimbHolds.Read(wallWithLedge, in tuning);
        Assert.True(ledgeHold.Holdable);
        Assert.True(ledgeHold.TopsOut);
        Assert.Equal(2.25f, ledgeHold.RailHeight, .001f);
        Assert.Equal(0.4f, ledgeHold.Grip, .001f);
        Assert.Equal(ClimbStop.None, ledgeHold.Stop);

        // 2. Walkable floor below first hold is skipped; walkable slope above held face tops out cleanly.
        ClimbSample[] floorToSlope =
        [
            new(0.25, 0.10, Vector3.UnitY, 1.0f),
            new(0.75, 0.10, Vector3.UnitZ, 0.7f),
            new(1.25, 0.10, Vector3.UnitZ, 0.7f),
            new(1.75, 0.10, Vector3.Normalize(new Vector3(0f, 0.85f, 0.5f)), 1.0f),
        ];
        ClimbHold slopeHold = ClimbHolds.Read(floorToSlope, in tuning);
        Assert.True(slopeHold.Holdable);
        Assert.True(slopeHold.TopsOut);
        Assert.Equal(1.75f, slopeHold.RailHeight, .001f);
        Assert.Equal(0.7f, slopeHold.Grip, .001f);
        Assert.Equal(ClimbStop.None, slopeHold.Stop);

        // 3. First hold above TakeHoldBelow (1.5 m) returns NoFace.
        ClimbSample[] tooHigh =
        [
            new(0.25, 0.10, Vector3.UnitY, 1.0f),
            new(1.75, 0.10, Vector3.UnitZ, 1.0f),
        ];
        ClimbHold tooHighHold = ClimbHolds.Read(tooHigh, in tuning);
        Assert.False(tooHighHold.Holdable);
        Assert.Equal(ClimbStop.NoFace, tooHighHold.Stop);

        // 4. Overhang by downward surface normal (< -0.26) stops below the overhang.
        ClimbSample[] normalOverhang =
        [
            new(0.25, 0.10, Vector3.UnitZ, 1.0f),
            new(0.75, 0.10, Vector3.UnitZ, 0.9f),
            new(1.25, 0.10, Vector3.Normalize(new Vector3(0f, -0.4f, 0.9f)), 1.0f),
        ];
        ClimbHold overhangHold = ClimbHolds.Read(normalOverhang, in tuning);
        Assert.True(overhangHold.Holdable);
        Assert.False(overhangHold.TopsOut);
        Assert.Equal(0.75f, overhangHold.RailHeight, .001f);
        Assert.Equal(0.9f, overhangHold.Grip, .001f);
        Assert.Equal(ClimbStop.Overhang, overhangHold.Stop);

        // 5. Box-collider overhang (strictly horizontal normals, but face moves > 0.27 m/m closer over >= 1.5 m).
        ClimbSample[] boxOverhang =
        [
            new(0.25, 0.60, Vector3.UnitZ, 1.0f),
            new(0.75, 0.45, Vector3.UnitZ, 1.0f),
            new(1.25, 0.30, Vector3.UnitZ, 1.0f),
            new(1.75, 0.15, Vector3.UnitZ, 1.0f), // (0.60 - 0.15) / 1.5 = 0.30 > 0.27
        ];
        ClimbHold boxLeanHold = ClimbHolds.Read(boxOverhang, in tuning);
        Assert.True(boxLeanHold.Holdable);
        Assert.False(boxLeanHold.TopsOut);
        Assert.Equal(1.25f, boxLeanHold.RailHeight, .001f);
        Assert.Equal(ClimbStop.Overhang, boxLeanHold.Stop);

        // 5b. Signed negative surface distance when a projecting box brow sits inside capsule radius still detects overhang (R13404-2).
        ClimbSample[] closeBoxOverhang =
        [
            new(0.25, 0.25, Vector3.UnitZ, 1.0f),
            new(1.75, 0.25, Vector3.UnitZ, 1.0f),
            new(2.75, 0.25, Vector3.UnitZ, 1.0f),
            new(3.25, -0.20, Vector3.UnitZ, 1.0f), // (0.25 - (-0.20)) / 1.5 = 0.30 > 0.27
            new(5.25, null, Vector3.Zero, 0f),
        ];
        ClimbHold closeBoxLeanHold = ClimbHolds.Read(closeBoxOverhang, in tuning);
        Assert.True(closeBoxLeanHold.Holdable);
        Assert.False(closeBoxLeanHold.TopsOut);
        Assert.Equal(2.75f, closeBoxLeanHold.RailHeight, .001f);
        Assert.Equal(ClimbStop.Overhang, closeBoxLeanHold.Stop);

        // 6. Mild step within LeanOverMetres (not an overhang over 1.5 m) stays holdable.
        ClimbSample[] steppedNotOverhang =
        [
            new(0.25, 0.40, Vector3.UnitZ, 1.0f),
            new(0.75, 0.20, Vector3.UnitZ, 1.0f),
            new(1.25, 0.20, Vector3.UnitZ, 1.0f),
            new(1.75, 0.20, Vector3.UnitZ, 1.0f), // (0.40 - 0.20) / 1.5 = 0.133 <= 0.27
            new(2.25, null, Vector3.Zero, 0f),
        ];
        ClimbHold steppedHold = ClimbHolds.Read(steppedNotOverhang, in tuning);
        Assert.True(steppedHold.Holdable);
        Assert.True(steppedHold.TopsOut);
        Assert.Equal(ClimbStop.None, steppedHold.Stop);

        // 7. Loose surface at base refuses hold; loose band higher up stops cleanly below it.
        ClimbSample[] looseBase = [new(0.25, 0.10, Vector3.UnitZ, 0f)];
        ClimbHold looseBaseHold = ClimbHolds.Read(looseBase, in tuning);
        Assert.False(looseBaseHold.Holdable);
        Assert.Equal(ClimbStop.Loose, looseBaseHold.Stop);

        ClimbSample[] looseUpper =
        [
            new(0.25, 0.10, Vector3.UnitZ, 0.8f),
            new(0.75, 0.10, Vector3.UnitZ, 0.8f),
            new(1.25, 0.10, Vector3.UnitZ, 0f),
        ];
        ClimbHold looseUpperHold = ClimbHolds.Read(looseUpper, in tuning);
        Assert.True(looseUpperHold.Holdable);
        Assert.False(looseUpperHold.TopsOut);
        Assert.Equal(0.75f, looseUpperHold.RailHeight, .001f);
        Assert.Equal(0.8f, looseUpperHold.Grip, .001f);
        Assert.Equal(ClimbStop.Loose, looseUpperHold.Stop);

        // 8. Pure profile read allocates zero bytes.
        Memory.None(() =>
        {
            ClimbHold warm = ClimbHolds.Read(boxOverhang, in tuning);
            Assert.Equal(ClimbStop.Overhang, warm.Stop);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
                _ = ClimbHolds.Read(boxOverhang, in tuning);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    }

    [Fact]
    public void Grab_climb_up_hang_climb_down_and_release_on_real_engine() => InRoom(
        [
            Floor(),
            // Tall vertical wall at z = -2.0..-3.0, y = 0..8.0.
            Box(new(-5f, 0f, -3f), new(5f, 8f, -2f)),
        ],
        [],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            OnFoot onFoot = new(new MoveTuning { WalkSpeed = 4.5f, StrideLength = .9f });
            CountingQuery query = new(new RayClimbHoldQuery(engine.Spatial, session));
            Climbing climbing = new(query, new ClimbTuning { Speed = 2.5f, Reach = 0.6f });
            ClimbRig rig = ClimbRig.At(baseline, new(0f, 0f, -1.55f));

            // 1. Walking normally while detached runs ZERO hold queries!
            for (int i = 0; i < 15; i++)
                rig.Step(engine, session, onFoot, climbing, baseline, Vector2.Zero, FacingWall, 0f, Step);
            Assert.Equal(0, query.Calls);
            Assert.False(climbing.Attached);
            Assert.Equal(ClimbExertion.Resting, rig.LastClimb.Exertion);

            // 2. Request climb and climb up the wall: single Grabbed event, OnFoot steps aside (0 footsteps).
            climbing.RequestClimb();
            int grabbedEvents = 0;
            float climbedSum = 0f;
            for (int i = 0; i < 60; i++)
            {
                rig.Step(engine, session, onFoot, climbing, baseline, new(0f, 1f), FacingWall, 1f, Step);
                if (rig.LastClimb.Grabbed) grabbedEvents++;
                climbedSum += rig.LastClimb.ClimbedMetres;
                Assert.True(rig.LastClimb.Attached);
                Assert.True(rig.LastMove.SteppedAside);
                Assert.Equal(0, rig.LastMove.StepsEarned);
                Assert.Equal(ClimbExertion.Climbing, rig.LastClimb.Exertion);
            }
            Assert.Equal(1, grabbedEvents);
            Assert.True(rig.Feet.Y > 2.0f, $"Expected to climb > 2.0 m up the wall, got y={rig.Feet.Y:F2}");
            Assert.True(climbedSum > 2.0f, $"Expected ClimbedMetres > 2.0 m, got {climbedSum:F2}");
            Assert.Equal(climbedSum, climbing.TotalClimbedMetres, .01f);

            // 3. Hang still on the wall (verticalIntent = 0): stays attached, altitude holds, exertion = Hanging.
            float yBeforeHang = rig.Feet.Y;
            for (int i = 0; i < 30; i++)
            {
                rig.Step(engine, session, onFoot, climbing, baseline, Vector2.Zero, FacingWall, 0f, Step);
                Assert.True(rig.LastClimb.Attached);
                Assert.Equal(ClimbExertion.Hanging, rig.LastClimb.Exertion);
            }
            Assert.InRange(rig.Feet.Y, yBeforeHang - .05f, yBeforeHang + .05f);

            // 4. Climb back down (verticalIntent = -1): altitude decreases smoothly while staying attached.
            for (int i = 0; i < 30; i++)
            {
                rig.Step(engine, session, onFoot, climbing, baseline, new(0f, -1f), FacingWall, -1f, Step);
                Assert.True(rig.LastClimb.Attached);
                Assert.Equal(ClimbExertion.Climbing, rig.LastClimb.Exertion);
            }
            Assert.True(rig.Feet.Y < yBeforeHang - 0.8f, $"Expected to climb down at least 0.8 m from {yBeforeHang:F2}, got {rig.Feet.Y:F2}");

            // 5. Press climb again to let go: single Released event, falls airborne, lands resting on floor.
            climbing.RequestClimb();
            rig.Step(engine, session, onFoot, climbing, baseline, Vector2.Zero, FacingWall, 0f, Step);
            Assert.True(rig.LastClimb.Released);
            Assert.False(rig.LastClimb.Attached);
            Assert.Equal(ClimbExertion.Airborne, rig.LastClimb.Exertion);

            for (int i = 0; i < 90; i++)
                rig.Step(engine, session, onFoot, climbing, baseline, Vector2.Zero, FacingWall, 0f, Step);
            Assert.True(rig.Motion.Grounded);
            Assert.Equal(ClimbExertion.Resting, rig.LastClimb.Exertion);
        });

    [Fact]
    public void Overhang_stops_climb_cleanly_without_falling_or_passing_above() => InRoom(
        [
            Floor(),
            // Lower vertical wall y = 0..3.0 at z = -2.0..-3.0.
            Box(new(-5f, 0f, -3f), new(5f, 3.0f, -2f)),
            // Overhanging brow jutting forward by 0.6 m from y = 3.0..5.0 (z = -1.4..-3.0).
            Box(new(-5f, 3.0f, -3f), new(5f, 5.0f, -1.4f)),
        ],
        [
            // Angled overhang underside ramp sloping out from (y=3.0, z=-2.0) to (y=3.4, z=-1.4), normal pointing down +Z.
            (new(-5f, 3.0f, -2.0f), new(5f, 3.0f, -2.0f), new(5f, 3.4f, -1.4f), new(-5f, 3.4f, -1.4f)),
        ],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            OnFoot onFoot = new();
            RayClimbHoldQuery query = new(engine.Spatial, session);
            Climbing climbing = new(query);
            ClimbRig rig = ClimbRig.At(baseline, new(0f, 0f, -1.55f));

            climbing.RequestClimb();
            bool sawOverhangStop = false;
            for (int i = 0; i < 120; i++)
            {
                rig.Step(engine, session, onFoot, climbing, baseline, new(0f, 1f), FacingWall, 1f, Step);
                if (rig.LastClimb.Stop == ClimbStop.Overhang) sawOverhangStop = true;
                Assert.True(rig.LastClimb.Attached, $"Climber should stop cleanly below overhang without falling (step {i}, y={rig.Feet.Y:F2})");
            }

            Assert.True(sawOverhangStop, $"Expected ClimbStop.Overhang, last stop={rig.LastClimb.Stop}");
            Assert.True(rig.Feet.Y > 0.5f, $"Expected climber to climb up lower wall before stopping, got y={rig.Feet.Y:F2}");
            Assert.True(rig.Feet.Y + StandingHeight <= 3.15f, $"Head must stay below the 3.0 m overhang, got head={rig.Feet.Y + StandingHeight:F2}");
        });

    [Fact]
    public void Loose_surface_refuses_grab_and_stops_climb_below_loose_upper_band() => InRoom(
        [
            Floor(),
            // Wall 1 (x < 0): completely loose mud wall.
            Box(new(-6f, 0f, -3f), new(-1f, 6f, -2f)),
            // Wall 2 (x > 0): solid rock up to y = 3.5, loose mud from y = 3.5..6.0.
            Box(new(1f, 0f, -3f), new(6f, 6f, -2f)),
        ],
        [],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            OnFoot onFoot = new();
            RayClimbHoldQuery query = new(engine.Spatial, session, hit =>
            {
                if (hit.Point.X < 0f) return 0f;          // Completely loose wall
                return hit.Point.Y >= 3.5f ? 0f : 0.85f;  // Solid rock below 3.5 m, loose above
            });

            // 1. Attempting to grab the loose wall fails with ClimbStop.Loose.
            Climbing looseClimber = new(query);
            ClimbRig looseRig = ClimbRig.At(baseline, new(-3f, 0f, -1.55f));
            looseClimber.RequestClimb();
            looseRig.Step(engine, session, onFoot, looseClimber, baseline, new(0f, 1f), FacingWall, 1f, Step);
            Assert.False(looseRig.LastClimb.Attached);
            Assert.Equal(ClimbStop.Loose, looseRig.LastClimb.Stop);

            // 2. Climbing the rock-below / loose-above wall ascends the rock, stops cleanly below 3.5 m, stays attached, reports Loose.
            Climbing bandClimber = new(query);
            ClimbRig bandRig = ClimbRig.At(baseline, new(3f, 0f, -1.55f));
            bandClimber.RequestClimb();
            bool sawLooseStop = false;
            for (int i = 0; i < 120; i++)
            {
                bandRig.Step(engine, session, onFoot, bandClimber, baseline, new(0f, 1f), FacingWall, 1f, Step);
                if (bandRig.LastClimb.Stop == ClimbStop.Loose) sawLooseStop = true;
                Assert.True(bandRig.LastClimb.Attached, $"Climber should stop cleanly below loose band without detaching (step {i}, y={bandRig.Feet.Y:F2})");
            }

            Assert.True(sawLooseStop, "Expected ClimbStop.Loose below upper loose band.");
            Assert.Equal(0.85f, bandRig.LastClimb.Grip, .001f);
            Assert.True(bandRig.Feet.Y > 1.0f, $"Expected climber to climb up rock portion, got y={bandRig.Feet.Y:F2}");
            Assert.True(bandRig.Feet.Y + StandingHeight <= 3.65f, $"Head must stop below 3.5 m loose layer, got head={bandRig.Feet.Y + StandingHeight:F2}");
        });

    [Fact]
    public void Ledge_top_out_crests_wall_and_steps_onto_flat_roof() => InRoom(
        [
            Floor(),
            // 3.0 m tall climbable block with a spacious flat roof (z = -2.0..-6.0, y = 0..3.0).
            Box(new(-5f, 0f, -6f), new(5f, 3.0f, -2f)),
        ],
        [],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            OnFoot onFoot = new();
            RayClimbHoldQuery query = new(engine.Spatial, session);
            Climbing climbing = new(query);
            ClimbRig rig = ClimbRig.At(baseline, new(0f, 0f, -1.55f));

            climbing.RequestClimb();
            bool sawTopsOut = false;
            bool releasedAtCrest = false;
            for (int i = 0; i < 180; i++)
            {
                rig.Step(engine, session, onFoot, climbing, baseline, new(0f, 1f), FacingWall, 1f, Step);
                if (rig.LastClimb.TopsOut) sawTopsOut = true;
                if (rig.LastClimb.Released && rig.Feet.Y > 2.8f) releasedAtCrest = true;
                if (releasedAtCrest && rig.Motion.Grounded && rig.Feet.Z < -2.3f) break;
            }

            Assert.True(sawTopsOut, "Expected TopsOut == true while climbing toward the open ledge.");
            Assert.True(releasedAtCrest, $"Expected climber to release cleanly at crest, final pos={rig.Feet}");
            Assert.False(climbing.Attached);
            Assert.True(rig.Motion.Grounded, $"Expected climber to stand grounded on the ledge, pos={rig.Feet}");
            Assert.InRange(rig.Feet.Y, 2.95f, 3.15f);
            Assert.True(rig.Feet.Z < -2.1f, $"Expected climber to walk onto the flat roof past z=-2, got z={rig.Feet.Z:F2}");
        });

    [Fact]
    public void Grip_scaled_stamina_exhaustion_airborne_hold_recovery_and_custom_rules() => InRoom(
        [
            Floor(),
            // Left wall (x < 0): dry rock (grip = 1.0). Right wall (x > 0): slick wet rock (grip = 0.4).
            Box(new(-6f, 0f, -3f), new(-1f, 14f, -2f)),
            Box(new(1f, 0f, -3f), new(6f, 14f, -2f)),
        ],
        [],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            OnFoot dryFoot = new(), slickFoot = new();
            RayClimbHoldQuery query = new(engine.Spatial, session, hit => hit.Point.X < 0f ? 1.0f : 0.4f);

            ClimbStaminaTuning staminaTuning = new()
            {
                Maximum = 25f,
                ClimbDrainPerSecond = 10f,
                HangDrainPerSecond = 5f,
                RecoveryPerSecond = 12f,
                TakeHoldShare = 0.25f,
            };

            ClimbStamina dryStamina = new(staminaTuning);
            ClimbStamina slickStamina = new(staminaTuning);
            Climbing dryClimb = new(query, stamina: dryStamina);
            Climbing slickClimb = new(query, stamina: slickStamina);
            ClimbRig dryRig = ClimbRig.At(baseline, new(-3f, 0f, -1.55f));
            ClimbRig slickRig = ClimbRig.At(baseline, new(3f, 0f, -1.55f));

            dryClimb.RequestClimb();
            slickClimb.RequestClimb();

            // Climb both for 0.8 s: slick wall (grip 0.4 -> 2.5x drain) drains 20 stamina vs dry wall's 8 stamina.
            for (int i = 0; i < 48; i++)
            {
                dryRig.Step(engine, session, dryFoot, dryClimb, baseline, new(0f, 1f), FacingWall, 1f, Step);
                slickRig.Step(engine, session, slickFoot, slickClimb, baseline, new(0f, 1f), FacingWall, 1f, Step);
            }
            Assert.True(dryClimb.Attached);
            Assert.True(slickClimb.Attached);
            Assert.Equal(1.0f, dryRig.LastClimb.Grip, .001f);
            Assert.Equal(0.4f, slickRig.LastClimb.Grip, .001f);
            Assert.InRange(dryStamina.Current, 16.5f, 17.5f);
            Assert.InRange(slickStamina.Current, 4.5f, 5.5f);

            // Continue climbing slick wall until exhaustion forces release!
            bool exhaustedRelease = false;
            float staminaOnAirborneStep = -1f;
            for (int i = 0; i < 120; i++)
            {
                slickRig.Step(engine, session, slickFoot, slickClimb, baseline, new(0f, 1f), FacingWall, 1f, Step);
                if (slickRig.LastClimb.Released)
                {
                    exhaustedRelease = true;
                    Assert.True(slickStamina.Exhausted);
                }
                if (exhaustedRelease && slickRig.LastClimb.Exertion == ClimbExertion.Airborne)
                {
                    // Airborne neither drains nor recovers stamina.
                    Assert.Equal(0f, slickStamina.Current, .001f);
                    staminaOnAirborneStep = slickStamina.Current;
                }
                if (exhaustedRelease && slickRig.Motion.Grounded) break;
            }
            Assert.True(exhaustedRelease, "Expected stamina exhaustion to force release.");
            Assert.Equal(0f, staminaOnAirborneStep, .001f);
            Assert.True(slickRig.Motion.Grounded);

            // Immediately trying to grab on the ground while below TakeHoldShare (25% = 6.25) is refused!
            slickClimb.RequestClimb();
            slickRig.Step(engine, session, slickFoot, slickClimb, baseline, new(0f, 1f), FacingWall, 1f, Step);
            Assert.False(slickClimb.Attached);
            Assert.False(slickStamina.CanTakeHold);

            // Rest on ground until stamina recovers past 25%, then grab succeeds.
            for (int i = 0; i < 60; i++)
                slickRig.Step(engine, session, slickFoot, slickClimb, baseline, Vector2.Zero, FacingWall, 0f, Step);
            Assert.True(slickStamina.CanTakeHold);
            slickClimb.RequestClimb();
            slickRig.Step(engine, session, slickFoot, slickClimb, baseline, new(0f, 1f), FacingWall, 1f, Step);
            Assert.True(slickClimb.Attached);

            // Custom IClimbRules (Dagger skill/spell/claws style): faster speed, boosted grip, lower drain, CanHold gate.
            SkillClimbRules skilledRules = new(speed: 4.5f, gripBonus: 0.4f, drainScale: 0.5f, minGrip: 0.5f);
            ClimbStamina skilledStamina = new(staminaTuning);
            Climbing skilledClimb = new(query, rules: skilledRules, stamina: skilledStamina);
            ClimbRig skilledRig = ClimbRig.At(baseline, new(3f, 0f, -1.55f)); // slick wall (base grip 0.4)

            // With minGrip = 0.5, raw base grip 0.4 is refused by CanHold!
            skilledClimb.RequestClimb();
            skilledRig.Step(engine, session, new OnFoot(), skilledClimb, baseline, new(0f, 1f), FacingWall, 1f, Step);
            Assert.False(skilledClimb.Attached);

            // Lowering minGrip lets claws boost effective grip to 0.8, climb faster (4.5 m/s), and halve drain.
            skilledRules.MinGrip = 0.3f;
            skilledClimb.RequestClimb();
            for (int i = 0; i < 30; i++)
                skilledRig.Step(engine, session, new OnFoot(), skilledClimb, baseline, new(0f, 1f), FacingWall, 1f, Step);
            Assert.True(skilledClimb.Attached);
            Assert.Equal(0.8f, skilledRig.LastClimb.Grip, .001f);
            Assert.True(skilledRig.Feet.Y > 1.8f, $"Expected faster skilled climb (> 1.8 m in 0.5 s at 4.5 m/s), got y={skilledRig.Feet.Y:F2}");
            // 0.5 s * (10 / 0.8) * 0.5 = 3.125 stamina drained -> ~21.875 remaining.
            Assert.InRange(skilledStamina.Current, 21.0f, 22.5f);
        });

    [Fact]
    public void Mid_wall_save_and_restore_resumes_climbing_without_dropping() => InRoom(
        [
            Floor(),
            Box(new(-5f, 0f, -3f), new(5f, 10f, -2f)),
        ],
        [],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            OnFoot onFoot = new();
            RayClimbHoldQuery query = new(engine.Spatial, session, _ => 0.75f);
            ClimbStamina stamina = new(new ClimbStaminaTuning { Maximum = 80f });
            Climbing climbing = new(query, stamina: stamina);
            ClimbRig rig = ClimbRig.At(baseline, new(0f, 0f, -1.55f));

            // Climb mid-wall (~2.5 m up).
            climbing.RequestClimb();
            for (int i = 0; i < 60; i++)
                rig.Step(engine, session, onFoot, climbing, baseline, new(0f, 1f), FacingWall, 1f, Step);
            Assert.True(climbing.Attached);
            float savedY = rig.Feet.Y;
            Assert.True(savedY > 2.0f);

            // Round-trip save states through source-generated JSON via StateSnapshot.
            ClimbSaveState savedClimb = StateSnapshot.RoundTrip(climbing.Read(), SavedJson.Default.ClimbSaveState);
            ClimbStaminaState savedStamina = StateSnapshot.RoundTrip(stamina.Read(), SavedJson.Default.ClimbStaminaState);
            Assert.True(savedClimb.Attached);
            Assert.Equal(0.75f, savedClimb.LastGrip, .001f);

            // Restore into fresh instances and continue stepping mid-wall: never drops, no spurious Grabbed edge!
            ClimbStamina restoredStamina = new(new ClimbStaminaTuning { Maximum = 80f });
            restoredStamina.Restore(savedStamina);
            Climbing restoredClimb = new(query, stamina: restoredStamina);
            restoredClimb.Restore(savedClimb);
            Assert.True(restoredClimb.Attached);

            for (int i = 0; i < 30; i++)
            {
                rig.Step(engine, session, onFoot, restoredClimb, baseline, new(0f, 1f), FacingWall, 1f, Step);
                Assert.True(rig.LastClimb.Attached, $"Climber dropped after mid-wall restore on step {i}");
                Assert.False(rig.LastClimb.Grabbed);
                Assert.False(rig.LastClimb.Released);
            }
            Assert.True(rig.Feet.Y > savedY + 0.9f, $"Expected continued ascent after restore from {savedY:F2}, got {rig.Feet.Y:F2}");

            // MoveOrigin shifts cached LastHold.RailBase without detaching or losing progress.
            Vector3 railBeforeMove = restoredClimb.LastHold.RailBase;
            Vector3 shift = new(10f, 0f, -15f);
            restoredClimb.MoveOrigin(shift);
            Assert.True(restoredClimb.Attached);
            Assert.Equal(railBeforeMove + shift, restoredClimb.LastHold.RailBase);
        });

    [Fact]
    public void Grab_window_jump_release_crouched_refusal_ground_descent_and_base_overhang_refusal() => InRoom(
        [
            Floor(),
            // Wall on the left (x < 0): clean vertical climbable wall.
            Box(new(-6f, 0f, -3f), new(-1f, 8f, -2f)),
            // Stepped box-collider overhang on the right (x > 0): strictly vertical box faces stepping 0.25 m closer every 0.5 m.
            Box(new(1f, 0f, -3f), new(6f, 0.5f, -2.0f)),
            Box(new(1f, 0.5f, -3f), new(6f, 1.0f, -1.75f)),
            Box(new(1f, 1.0f, -3f), new(6f, 1.5f, -1.50f)),
            Box(new(1f, 1.5f, -3f), new(6f, 2.5f, -1.25f)),
        ],
        [
            // Pure overhanging face at floor level around x = 0 (z = -1.70..-1.20, y = 0..1.5, normal Y ~ -0.32 < -0.26).
            (new(-0.8f, 0f, -1.70f), new(0.8f, 0f, -1.70f), new(0.8f, 1.5f, -1.20f), new(-0.8f, 1.5f, -1.20f)),
        ],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            OnFoot onFoot = new();
            RayClimbHoldQuery query = new(engine.Spatial, session);

            // 1. Grab window: pressing climb 0.9 m away from the wall still grabs once walking into reach within 0.5 s.
            Climbing climbing = new(query, new ClimbTuning { TakeHoldWindowSeconds = 0.5f, ReleaseOnJump = true, ReleaseOnGroundDescent = true });
            ClimbRig rig = ClimbRig.At(baseline, new(-3f, 0f, -1.0f));
            climbing.RequestClimb();
            for (int i = 0; i < 20; i++)
            {
                rig.Step(engine, session, onFoot, climbing, baseline, new(0f, 1f), FacingWall, 1f, Step);
                if (climbing.Attached) break;
            }
            Assert.True(climbing.Attached, "Expected TakeHoldWindowSeconds to grab once walking into reach.");
            Assert.Equal(0f, climbing.TakeHoldSeconds);

            // Climb up a bit, then jump off -> releases cleanly.
            for (int i = 0; i < 20; i++)
                rig.Step(engine, session, onFoot, climbing, baseline, new(0f, 1f), FacingWall, 1f, Step);
            rig.Step(engine, session, onFoot, climbing, baseline, Vector2.Zero, FacingWall, 0f, Step, jumpPressed: true);
            Assert.True(rig.LastClimb.Released);
            Assert.False(climbing.Attached);

            // Settle back on ground, re-grab, and climb down onto floor -> ReleaseOnGroundDescent lets go automatically.
            for (int i = 0; i < 90; i++)
                rig.Step(engine, session, onFoot, climbing, baseline, Vector2.Zero, FacingWall, 0f, Step);
            Assert.True(rig.Motion.Grounded);
            climbing.RequestClimb();
            rig.Step(engine, session, onFoot, climbing, baseline, Vector2.Zero, FacingWall, 0f, Step);
            Assert.True(climbing.Attached);
            rig.Step(engine, session, onFoot, climbing, baseline, new(0f, -1f), FacingWall, -1f, Step);
            Assert.True(rig.LastClimb.Released);
            Assert.False(climbing.Attached);

            // 2. Crouched body is refused without running any hold queries when AllowCrouched is false.
            CountingQuery counted = new(query);
            Climbing crouchBlocked = new(counted, new ClimbTuning { AllowCrouched = false });
            ClimbRig crouchedRig = ClimbRig.At(baseline, new(-3f, 0f, -1.55f));
            onFoot.Crouch(true, fromHold: true);
            crouchedRig.Step(engine, session, onFoot, crouchBlocked, baseline, Vector2.Zero, FacingWall, 0f, Step);
            Assert.Equal(CharacterStance.Crouched, crouchedRig.Motion.Stance);
            crouchBlocked.RequestClimb();
            crouchedRig.Step(engine, session, onFoot, crouchBlocked, baseline, new(0f, 1f), FacingWall, 1f, Step);
            Assert.False(crouchBlocked.Attached);
            Assert.Equal(0, counted.Calls);
            onFoot.Crouch(false, fromHold: true);

            // 3. Pure angled overhang right at floor level refuses grab with ClimbStop.Overhang.
            Climbing baseOverhang = new(query);
            ClimbRig baseRig = ClimbRig.At(baseline, new(0f, 0f, -0.85f));
            baseOverhang.RequestClimb();
            baseRig.Step(engine, session, new OnFoot(), baseOverhang, baseline, new(0f, 1f), FacingWall, 1f, Step);
            Assert.False(baseOverhang.Attached);
            Assert.Equal(ClimbStop.Overhang, baseRig.LastClimb.Stop);

            // 4. Stepped box-collider overhang (strictly horizontal normals) detects lean and stops with ClimbStop.Overhang.
            ClimbHold boxHold = query.FindHold(new ClimbQueryContext(
                new Vector3(3f, 0f, -1.25f),
                new BodySize(Radius, StandingHeight),
                CharacterStance.Standing,
                FacingWall,
                1f,
                ClimbGrip.Taking));
            Assert.Equal(ClimbStop.Overhang, boxHold.Stop);
            Assert.False(boxHold.TopsOut);
        });

    [Fact]
    public void Projecting_box_brow_reports_overhang_from_both_far_and_close_positions() => InRoom(
        [
            Floor(),
            // Vertical lower wall y = 0..3.0 at z = -2.0..-3.0, horizontal normals only.
            Box(new(-5f, 0f, -3f), new(5f, 3.0f, -2.0f)),
            // Box brow projecting 0.45 m forward from y = 3.0..5.0 (z = -1.55..-3.0), open air above y = 5.0.
            Box(new(-5f, 3.0f, -3f), new(5f, 5.0f, -1.55f)),
        ],
        [],
        (engine, session) =>
        {
            RayClimbHoldQuery query = new(engine.Spatial, session);
            BodySize body = new(Radius, StandingHeight);

            // Far position: 0.78 m from lower wall, 0.33 m from projecting brow (surface distances +0.48 m and +0.03 m).
            ClimbHold farHold = query.FindHold(new ClimbQueryContext(
                new Vector3(0f, 0f, -1.22f),
                body,
                CharacterStance.Standing,
                FacingWall,
                1f,
                ClimbGrip.Taking));
            Assert.True(farHold.Holdable);
            Assert.False(farHold.TopsOut);
            Assert.Equal(ClimbStop.Overhang, farHold.Stop);

            // Close position: 0.55 m from lower wall, 0.10 m from projecting brow (surface distances +0.25 m and -0.20 m).
            // Preserving signed distance keeps the full 0.45 m lean (0.30 m/m > 0.27 m/m) instead of clamping to 0 and missing the brow.
            ClimbHold closeHold = query.FindHold(new ClimbQueryContext(
                new Vector3(0f, 0f, -1.45f),
                body,
                CharacterStance.Standing,
                FacingWall,
                1f,
                ClimbGrip.Taking));
            Assert.True(closeHold.Holdable);
            Assert.False(closeHold.TopsOut);
            Assert.Equal(ClimbStop.Overhang, closeHold.Stop);
        });

    private sealed class CountingQuery(IClimbHoldQuery inner) : IClimbHoldQuery
    {
        public int Calls { get; private set; }

        public ClimbHold FindHold(in ClimbQueryContext context)
        {
            Calls++;
            return inner.FindHold(in context);
        }
    }

    private sealed class SkillClimbRules(float speed, float gripBonus, float drainScale, float minGrip) : IClimbRules
    {
        public float MinGrip { get; set; } = minGrip;

        public bool CanHold(in ClimbContext context) => context.Hold.Grip >= MinGrip;
        public float? ClimbSpeed(in ClimbContext context) => speed;
        public float? EffectiveGrip(in ClimbContext context) => Math.Clamp(context.Hold.Grip + gripBonus, 0f, 1f);
        public float? DrainScale(in ClimbContext context) => drainScale;
    }

    private sealed class ClimbRig
    {
        private Vector3 position;
        private CharacterMotion motion;
        private ulong sequence;

        public Vector3 Feet => position - Vector3.UnitY * (Height / 2f);
        public float Height => motion.Stance == CharacterStance.Crouched ? 1.1f : StandingHeight;
        public CharacterMotion Motion => motion;
        public MoveStep LastMove { get; private set; }
        public ClimbStep LastClimb { get; private set; }

        public static ClimbRig At(CharacterControllerConfig config, Vector3 feet)
        {
            float height = config.Shape.StandingHeight;
            Vector3 center = feet + Vector3.UnitY * (height / 2f + config.Shape.ContactSkin);
            return new ClimbRig
            {
                position = center,
                motion = new CharacterMotion(Vector3.Zero, Vector3.Zero, true, CharacterStance.Standing, 0f, 0f, 0f, false, 0,
                    Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, center.Y, center.Y, 0, 0),
            };
        }

        public void Step(
            IEngineContext engine,
            SpatialSession session,
            OnFoot onFoot,
            Climbing climbing,
            CharacterControllerConfig baseline,
            Vector2 wish,
            Vector3 forward,
            float verticalIntent,
            float dt,
            bool jumpPressed = false)
        {
            BodySize body = new(baseline.Shape.Radius, Height);
            ClimbPlan climbPlan = climbing.Prepare(Feet, body, forward, verticalIntent, dt, motion, jumpPressed);
            MovePlan movePlan = onFoot.Prepare(baseline, motion, wish, SurfaceGrip.Normal, dt, aside: climbPlan.Climbing);

            CharacterControllerCommand command = climbPlan.Climbing
                ? new CharacterControllerCommand(climbPlan.Movement, movePlan.Wish, 0f, jumpPressed, false,
                    movePlan.CrouchRequested, Vector3.Zero, movePlan.ExternalImpulse, dt, ++sequence)
                : new CharacterControllerCommand(movePlan.Wish, 0f, jumpPressed, false, movePlan.CrouchRequested,
                    movePlan.ExternalVelocity, movePlan.ExternalImpulse, dt, ++sequence);

            CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                session, position, motion, default, default, ReadOnlyMemory<CharacterMeshInstance>.Empty, movePlan.Config, command));

            LastMove = onFoot.Settle(movePlan, motion, receipt, dt);
            LastClimb = climbing.Settle(climbPlan, receipt, verticalIntent, dt);
            position = receipt.Transform.Translation;
            motion = LastMove.Motion;
        }
    }

    private static (Vector3 Min, Vector3 Max) Floor() => (new(-20f, -1f, -20f), new(20f, 0f, 20f));
    private static (Vector3 Min, Vector3 Max) Box(Vector3 min, Vector3 max) => (min, max);

    private static CharacterControllerConfig Config(IEngineContext engine)
    {
        CharacterControllerConfig d = engine.Spatial.DefaultCharacterControllerConfig();
        return d with
        {
            Shape = d.Shape with { Radius = Radius, StandingHeight = StandingHeight, CrouchedHeight = 1.1f },
        };
    }

    private static void InRoom(
        (Vector3 Min, Vector3 Max)[] boxes,
        (Vector3 A, Vector3 B, Vector3 C, Vector3 D)[] quads,
        Action<IEngineContext, SpatialSession> run)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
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
                    new(b + 0, b + 2, b + 1), new(b + 0, b + 3, b + 2),
                    new(b + 4, b + 5, b + 6), new(b + 4, b + 6, b + 7),
                    new(b + 0, b + 4, b + 7), new(b + 0, b + 7, b + 3),
                    new(b + 1, b + 2, b + 6), new(b + 1, b + 6, b + 5),
                    new(b + 3, b + 7, b + 6), new(b + 3, b + 6, b + 2),
                    new(b + 0, b + 1, b + 5), new(b + 0, b + 5, b + 4),
                ]);
            }

            foreach ((Vector3 a, Vector3 b, Vector3 c, Vector3 d) in quads)
            {
                uint s = (uint)vertices.Count;
                vertices.AddRange([a, b, c, d]);
                triangles.AddRange([new(s, s + 1, s + 2), new(s, s + 2, s + 3)]);
            }

            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(
                session,
                new[] { new StaticMeshAsset(1, 0, (uint)vertices.Count, 0, (uint)triangles.Count) },
                vertices.ToArray(),
                triangles.ToArray(),
                new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

            run(engine, session);
        });
    }
}

[Collection(ByThemselves.Name)]
public sealed class ClimbingAllocationTests
{
    private const float Step = 1f / 60f;
    private static readonly Vector3 FacingWall = new(0f, 0f, -1f);

    [Fact]
    public void Walking_and_active_wall_climbing_allocate_nothing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
            Vector3[] vertices =
            [
                // Floor
                new(-10f, 0f, 10f), new(10f, 0f, 10f), new(10f, 0f, -10f), new(-10f, 0f, -10f),
                // Tall wall at z = -2, y = 0..20
                new(-10f, 0f, -2f), new(10f, 0f, -2f), new(10f, 20f, -2f), new(-10f, 20f, -2f),
            ];
            Triangle[] triangles =
            [
                new(0, 1, 2), new(0, 2, 3),
                new(4, 5, 6), new(4, 6, 7),
            ];
            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(
                session,
                new[] { new StaticMeshAsset(1, 0, (uint)vertices.Length, 0, (uint)triangles.Length) },
                vertices,
                triangles,
                new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

            CharacterControllerConfig baseline = engine.Spatial.DefaultCharacterControllerConfig();
            BodySize body = new(baseline.Shape.Radius, baseline.Shape.StandingHeight);
            RayClimbHoldQuery query = new(engine.Spatial, session, new UniformGrip());
            ClimbStamina stamina = new(new ClimbStaminaTuning { Maximum = 1000f });
            Climbing climbing = new(query, stamina: stamina);

            Vector3 pos = new(0f, body.Height * 0.5f + baseline.Shape.ContactSkin, -1.55f);
            CharacterMotion motion = new(Vector3.Zero, Vector3.Zero, true, CharacterStance.Standing, 0f, 0f, 0f, false, 0,
                Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, pos.Y, pos.Y, 0, 0);
            ulong seq = 0;

            void OneStep(float verticalIntent)
            {
                Vector3 feet = pos - Vector3.UnitY * (body.Height * 0.5f);
                ClimbPlan plan = climbing.Prepare(feet, body, FacingWall, verticalIntent, Step, motion);
                CharacterControllerCommand cmd = plan.Climbing
                    ? new CharacterControllerCommand(plan.Movement, Vector2.Zero, 0f, false, false, false, Vector3.Zero, Vector3.Zero, Step, ++seq)
                    : new CharacterControllerCommand(Vector2.Zero, 0f, false, false, false, Vector3.Zero, Vector3.Zero, Step, ++seq);
                CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                    session, pos, motion, default, default, ReadOnlyMemory<CharacterMeshInstance>.Empty, baseline, cmd));
                _ = climbing.Settle(plan, receipt, verticalIntent, Step);
                pos = receipt.Transform.Translation;
                motion = receipt.Motion;
            }

            // 1. Walking (idle climb) allocates zero bytes.
            for (int i = 0; i < 20; i++) OneStep(0f);
            Memory.None(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 60; i++) OneStep(0f);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });

            // 2. Active climbing (both hanging and ascending) with RayClimbHoldQuery over stackalloc allocates zero bytes.
            climbing.RequestClimb();
            for (int i = 0; i < 20; i++) OneStep(1f);
            Assert.True(climbing.Attached);

            Memory.None(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 15; i++) OneStep(1f);
                for (int i = 0; i < 15; i++) OneStep(-1f);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });
            Assert.True(climbing.Attached);

            // 3. Finer ray spacing exceeding MaxStackSamples (0.1 m over 24 m = 241 slots) reuses storage with zero allocations (R13404-1).
            RayClimbHoldQuery fineQuery = new(
                engine.Spatial,
                session,
                new UniformGrip(),
                new ClimbHoldTuning { SampleSpacingMetres = 0.1d, HighestSampleMetres = 24d });
            Climbing fineClimbing = new(fineQuery, stamina: stamina);
            fineClimbing.RequestClimb();

            void OneFineStep(float verticalIntent)
            {
                Vector3 feet = pos - Vector3.UnitY * (body.Height * 0.5f);
                ClimbPlan plan = fineClimbing.Prepare(feet, body, FacingWall, verticalIntent, Step, motion);
                CharacterControllerCommand cmd = plan.Climbing
                    ? new CharacterControllerCommand(plan.Movement, Vector2.Zero, 0f, false, false, false, Vector3.Zero, Vector3.Zero, Step, ++seq)
                    : new CharacterControllerCommand(Vector2.Zero, 0f, false, false, false, Vector3.Zero, Vector3.Zero, Step, ++seq);
                CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                    session, pos, motion, default, default, ReadOnlyMemory<CharacterMeshInstance>.Empty, baseline, cmd));
                _ = fineClimbing.Settle(plan, receipt, verticalIntent, Step);
                pos = receipt.Transform.Translation;
                motion = receipt.Motion;
            }

            for (int i = 0; i < 10; i++) OneFineStep(1f);
            Assert.True(fineClimbing.Attached);

            Memory.None(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 15; i++) OneFineStep(1f);
                for (int i = 0; i < 15; i++) OneFineStep(-1f);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });
            Assert.True(fineClimbing.Attached);
        });
    }

    private sealed class UniformGrip : IClimbSurfaceGrip
    {
        public float GripOf(in SpatialHit hit) => 0.8f;
    }
}
