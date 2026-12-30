using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Places;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places;

public sealed class BodyRecoveryTests
{
    private const string Room = "room";
    private const float Step = 1f / 60f;
    private static readonly BodySize Standing = new(.3f, 1.8f);
    private static readonly BodySize Crouched = new(.3f, 1.1f);

    [Fact]
    public void Block_at_feet_recovers_nearest_permitted_and_strips_only_velocity_into_obstacle() => Bed.Run([], bed =>
    {
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        CharacterControllerConfig config = Config(bed.Engine);
        BodyRecovery recovery = new();

        // Player stood at (0, 0, 1.8) then walked to (0, 0, 0).
        recovery.NoteHealthy(new Spot(Room, new(0f, 0f, 1.8f), 0f), Standing, CharacterStance.Standing, grounded: true);

        // Add a solid block overlapping the capsule from all four sides right over (0, 0, 0):
        // a clear spot ~0.625 m away (Nearby) is much closer than LastSound (1.8 m away), so Nearest wins.
        bed.Add(10, Vector3.Zero, EngulfingBlock(Vector3.Zero, height: 2f));

        Spot stuck = new(Room, Vector3.Zero, 0f);
        CharacterMotion motion = MotionAt(config, Vector3.Zero, CharacterStance.Standing,
            controlledVelocity: new(2f, 0f, -3f), externalVelocity: new(0f, 0f, 0f), coyoteRemaining: .12f);

        EngineCallException failure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion);
        Assert.True(BodyRecovery.IsUnresolvedPenetration(failure));

        RecoveryResult result = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);

        Assert.True(result.Moved, result.Report.Reason);
        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.Equal(RecoverySource.Nearby, result.Report.Source);
        Assert.NotNull(result.Spot);
        Assert.True(Vector3.Distance(stuck.Feet, result.Spot!.Value.Feet) < 1.25f);
        Assert.Contains(BodyRecovery.PenetrationCode, result.Report.InitiatingCondition);

        // Velocity pointing back into the obstacle is removed; tangential/outward velocity and coyote timer stay.
        Vector3 outDir = Vector3.Normalize(result.Spot.Value.Feet - stuck.Feet);
        Assert.True(Vector3.Dot(result.Motion.ControlledVelocity, outDir) >= -1e-4f);
        Assert.Equal(.12f, result.Motion.CoyoteRemaining);

        // Follow-up Engine step at the recovered spot succeeds cleanly without penetration.
        CharacterStepReceipt accepted = StepOnce(bed.Engine, bed.Session, config, result.Spot.Value.Feet, result.Motion);
        Assert.True(accepted.Motion.Grounded);

        // Tie case: when LastSound is at the exact same distance as a nearby ring spot, Remembered wins.
        BodyRecovery tied = new();
        tied.NoteHealthy(new Spot(Room, new(0f, 0f, .625f), .5f), Standing, CharacterStance.Standing, grounded: true);
        RecoveryResult tieResult = tied.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);
        Assert.Equal(RecoveryOutcome.Recovered, tieResult.Outcome);
        Assert.Equal(RecoverySource.Remembered, tieResult.Report.Source);
        Assert.Equal(.5f, tieResult.Spot!.Value.Yaw);
    });

    [Fact]
    public void Blocked_remembered_spot_falls_back_to_nearby_and_room_above() => Bed.Run([], bed =>
    {
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        CharacterControllerConfig config = Config(bed.Engine);
        BodyRecovery recovery = new();
        Spot remembered = new(Room, new(0f, 0f, .8f), 0f);
        recovery.NoteHealthy(remembered, Standing, CharacterStance.Standing, grounded: true);

        // Block both player's feet AND the remembered spot, leaving nearby room to the sides.
        bed.Add(10, Vector3.Zero,
            EngulfingBlock(Vector3.Zero, height: 2f),
            new Solid(new(-.35f, 0f, .45f), new(.35f, 2f, 1.15f)));

        Spot stuck = new(Room, Vector3.Zero, 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion);

        RecoveryResult nearby = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);
        Assert.Equal(RecoveryOutcome.Recovered, nearby.Outcome);
        Assert.Equal(RecoverySource.Nearby, nearby.Report.Source);
        Assert.True(Vector3.Distance(nearby.Spot!.Value.Feet, stuck.Feet) > .5f);
        Assert.True(Vector3.Distance(nearby.Spot.Value.Feet, remembered.Feet) > .5f);

        // Now fill all horizontal room around (0, 0, 0) with a 1 m high slab (leaving open sky above it)
        // plus an engulfing block inside it so the capsule cannot step out horizontally: recovers onto top (Above).
        bed.Lay(
            new Solid(new(-20f, -1f, -20f), new(20f, 0f, 20f)),
            new Solid(new(-3f, 0f, -3f), new(3f, 1f, 3f)),
            EngulfingBlock(Vector3.Zero, height: 1f));
        recovery.Invalidate(remembered, Standing, CharacterStance.Standing);
        EngineCallException slabFailure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion);

        RecoveryResult above = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: slabFailure);
        Assert.Equal(RecoveryOutcome.Recovered, above.Outcome);
        Assert.Equal(RecoverySource.Above, above.Report.Source);
        Assert.InRange(above.Spot!.Value.Feet.Y, .98f, 1.05f);
        StepOnce(bed.Engine, bed.Session, config, above.Spot.Value.Feet, above.Motion);

        // Add a solid ceiling/upper floor at y = 2.1..2.3 above a 1.9 m engulfed volume: cannot clip up through the ceiling.
        bed.Lay(
            [
                new Solid(new(-20f, -1f, -20f), new(20f, 0f, 20f)),
                new Solid(new(-4f, 2.1f, -4f), new(4f, 2.3f, 4f)),
                .. FilledVolume(Vector3.Zero, radius: 2f, height: 1.5f),
            ]);
        recovery.Invalidate();
        EngineCallException ceilingFailure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion);
        RecoveryResult blockedByCeiling = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: ceilingFailure);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, blockedByCeiling.Outcome);
        Assert.True(blockedByCeiling.Report.RejectedBarrier > 0);
    });

    [Fact]
    public void Shut_door_is_never_crossed_to_the_locked_side() => Bed.Run([], bed =>
    {
        // Corridor with a shut door at z = 0; player is on south side (z = +0.4), engulfed by a block on south side
        // with open space close by on the north side (z = -0.5) and farther back on the south side (z = +1.0).
        TestDoors doors = new(new Door(7, new(-2f, 0f, -.05f), new(2f, 2.5f, .05f), Shut: true));
        ShutDoors shut = new(doors);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, shut));
        CharacterControllerConfig config = Config(bed.Engine);
        CharacterObstacle[] obstacles =
        [
            new CharacterObstacle(7, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One),
                new(-2f, 0f, -.05f), new(2f, 2.5f, .05f), true, Vector3.Zero, Vector3.Zero),
        ];

        // Walls along x = ±0.5 so the only free space on south is further +Z, while north across the shut door is nearer.
        bed.Add(10, Vector3.Zero,
            new Solid(new(-2f, 0f, -4f), new(-.5f, 3f, 4f)),
            new Solid(new(.5f, 0f, -4f), new(2f, 3f, 4f)),
            EngulfingBlock(new(0f, 0f, .4f), height: 2.2f));

        BodyRecovery recovery = new();
        Spot stuck = new(Room, new(0f, 0f, .4f), 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion, obstacles);

        RecoveryResult result = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), obstacles: obstacles, failure: failure);

        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.True(result.Spot!.Value.Feet.Z > .6f, $"Player crossed or entered shut door: {result.Spot.Value.Feet}");
        Assert.True(result.Report.RejectedBarrier > 0);
    });

    [Fact]
    public void Crouched_only_space_recovers_using_crouched_body_and_keeps_stance() => Bed.Run(
        [
            // Low 1.35 m ceiling over the whole room: standing (1.8 m) cannot fit anywhere, crouched (1.1 m) fits.
            new Solid(new(-6f, 1.35f, -6f), new(6f, 3f, 6f)),
        ],
        bed =>
        {
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            CharacterControllerConfig config = Config(bed.Engine);
            BodyRecovery recovery = new();
            recovery.NoteHealthy(new Spot(Room, new(0f, 0f, .8f), 0f), Crouched, CharacterStance.Crouched, grounded: true);

            // Place a block at (0, 0, 0) where the crouched player stands.
            bed.Add(10, Vector3.Zero, EngulfingBlock(Vector3.Zero, height: 1.35f));

            Spot stuck = new(Room, Vector3.Zero, 0f);
            CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Crouched);
            EngineCallException failure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion);

            RecoveryResult result = recovery.Recover(ground, stuck, motion, Crouched, config.Shape.ContactSkin,
                static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);

            Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
            Assert.Equal(CharacterStance.Crouched, result.Motion.Stance);
            Assert.Equal(Crouched, result.Report.Body);
            StepOnce(bed.Engine, bed.Session, config, result.Spot!.Value.Feet, result.Motion);
        });

    [Fact]
    public void Hole_beneath_removed_support_is_rejected() => Bed.Run([], bed =>
    {
        // Floor only on +X side (x >= 0.45); -X side is a bottomless hole; block engulfs player at (0, 0, 0).
        bed.Lay(
            new Solid(new(.45f, -1f, -5f), new(5f, 0f, 5f)),
            EngulfingBlock(Vector3.Zero, height: 2f));

        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        CharacterControllerConfig config = Config(bed.Engine);
        BodyRecovery recovery = new();
        // Remembered spot was at (-0.8, 0, 0) before the floor under it was removed!
        recovery.NoteHealthy(new Spot(Room, new(-.8f, 0f, 0f), 0f), Standing, CharacterStance.Standing, grounded: true);

        Spot stuck = new(Room, Vector3.Zero, 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion);

        RecoveryResult result = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);

        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.True(result.Spot!.Value.Feet.X >= .45f, $"Recovered over the hole at {result.Spot.Value.Feet}");
        Assert.True(result.Report.RejectedNoFloor > 0);
    });

    [Fact]
    public void Origin_move_preserves_place_coordinate_remembered_spot() => Bed.Run([], bed =>
    {
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        CharacterControllerConfig config = Config(bed.Engine);
        BodyRecovery recovery = new();

        Vector3 originOffset = Vector3.Zero;
        Vector3 ToScene(Spot s) => s.Feet + originOffset;
        Spot ToSpot(Vector3 scene) => new(Room, scene - originOffset, 0f);

        // Stand at place-coord (0, 0, 0.625), then move scene origin by (128, 0, -256).
        Spot remembered = new(Room, new(0f, 0f, .625f), .25f);
        recovery.NoteHealthy(remembered, Standing, CharacterStance.Standing, grounded: true);

        Vector3 rebase = new(128f, 0f, -256f);
        bed.Shift(rebase);
        originOffset += rebase;

        // Place a block at place-coord (0, 0, 0) (rebased scene position).
        bed.Add(10, originOffset, EngulfingBlock(Vector3.Zero, height: 2f));

        Spot stuck = new(Room, Vector3.Zero, 0f);
        CharacterMotion motion = MotionAt(config, ToScene(stuck), CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, ToScene(stuck), motion);

        RecoveryResult result = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            ToScene, ToSpot, failure: failure);

        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.Equal(RecoverySource.Remembered, result.Report.Source);
        Assert.Equal(remembered.Place, result.Spot!.Value.Place);
        Assert.InRange(Vector3.Distance(remembered.Feet, result.Spot.Value.Feet), 0f, .02f);
    });

    [Fact]
    public void No_candidate_holds_stable_throttles_retries_and_recovers_when_room_opens() => Bed.Run([], bed =>
    {
        // Tight grid of solid pillars filling the entire search volume (no candidate within reach).
        bed.Lay([new Solid(new(-10f, -1f, -10f), new(10f, 0f, 10f)), .. FilledVolume(Vector3.Zero, radius: 2f, height: 5f)]);

        Asked asked = Asked.Of(bed.Engine.Spatial);
        WalkGround ground = new(new Barriers(asked.Service, bed.Session));
        CharacterControllerConfig config = Config(bed.Engine);
        BodyRecovery recovery = new(new RecoveryRules { RetrySeconds = 1f });

        Spot stuck = new(Room, Vector3.Zero, 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion);

        // First attempt searches, holds in place, and sets FirstNotice = true.
        RecoveryResult first = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, elapsedSeconds: Step, groundRevision: 1);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, first.Outcome);
        Assert.False(first.Moved);
        Assert.True(first.FirstNotice);
        Assert.True(first.Searched);
        Assert.True(recovery.Held);
        Assert.True(first.Report.CandidatesTried > 0);

        // Next step (< 1 s, unchanged groundRevision) does ZERO Engine spatial queries and keeps FirstNotice = false.
        asked.Clear();
        RecoveryResult throttled = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, elapsedSeconds: .25f, groundRevision: 1);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, throttled.Outcome);
        Assert.False(throttled.FirstNotice);
        Assert.False(throttled.Searched);
        Assert.Empty(asked.Rays);

        // Once 1 s has elapsed, it searches again (still held, still FirstNotice = false).
        RecoveryResult retry = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, elapsedSeconds: .8f, groundRevision: 1);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, retry.Outcome);
        Assert.False(retry.FirstNotice);
        Assert.True(retry.Searched);

        // Remove surrounding pillars and bump groundRevision: recovers immediately without waiting 1 s.
        bed.Lay(
            new Solid(new(-10f, -1f, -10f), new(10f, 0f, 10f)),
            EngulfingBlock(Vector3.Zero, height: 2f));
        RecoveryResult freed = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, elapsedSeconds: Step, groundRevision: 2);
        Assert.Equal(RecoveryOutcome.Recovered, freed.Outcome);
        Assert.True(freed.Moved);
        Assert.False(recovery.Held);
    });

    [Fact]
    public void Game_can_forbid_recovery_altogether_or_supply_a_fallback() => Bed.Run([], bed =>
    {
        bed.Lay([new Solid(new(-10f, -1f, -10f), new(10f, 0f, 10f)), .. FilledVolume(Vector3.Zero, radius: 2f, height: 5f)]);
        Asked asked = Asked.Of(bed.Engine.Spatial);
        WalkGround ground = new(new Barriers(asked.Service, bed.Session));
        CharacterControllerConfig config = Config(bed.Engine);
        Spot stuck = new(Room, Vector3.Zero, 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion);

        // Prison / trap forbids recovery completely with zero spatial queries.
        BodyRecovery prison = new(new RecoveryRules { RefusesRecovery = _ => "Locked inside the trap." });
        asked.Clear();
        RecoveryResult denied = prison.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);
        Assert.Equal(RecoveryOutcome.Forbidden, denied.Outcome);
        Assert.False(denied.Moved);
        Assert.True(denied.FirstNotice);
        Assert.Equal("Locked inside the trap.", denied.Report.Reason);
        Assert.Empty(asked.Rays);

        // Game fallback supplies a safe return spot when no bounded candidate fits.
        Spot home = new(Room, new(8f, 0f, 8f), 0f);
        BodyRecovery withFallback = new(new RecoveryRules { Fallback = _ => home });
        RecoveryResult fellBack = withFallback.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);
        Assert.Equal(RecoveryOutcome.Fallback, fellBack.Outcome);
        Assert.Equal(RecoverySource.Fallback, fellBack.Report.Source);
        Assert.Equal(home, fellBack.Spot);
    });

    [Fact]
    public void Pending_colliders_save_reload_revalidation_and_unrelated_engine_errors_are_respected() => Bed.Run([], bed =>
    {
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        CharacterControllerConfig config = Config(bed.Engine);
        BodyRecovery recovery = new();
        Spot remembered = new(Room, new(0f, 0f, .7f), 0f);
        recovery.NoteHealthy(remembered, Standing, CharacterStance.Standing, grounded: true);

        // Save, then edit ground to block both current and remembered spots, then restore into a fresh BodyRecovery.
        RecoveryState saved = recovery.Read();
        bed.Add(10, Vector3.Zero,
            EngulfingBlock(Vector3.Zero, height: 2f),
            new Solid(new(-.35f, 0f, .4f), new(.35f, 2f, 1.05f)));

        BodyRecovery reloaded = new();
        reloaded.Restore(saved);
        Assert.Equal(remembered, reloaded.LastSound);

        Spot stuck = new(Room, Vector3.Zero, 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, motion);

        // Pending colliders: must NOT move the player.
        RecoveryResult waiting = reloaded.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), collidersPending: true, failure: failure);
        Assert.Equal(RecoveryOutcome.WaitingForColliders, waiting.Outcome);
        Assert.False(waiting.Moved);

        // Unrelated EngineCallException (validation error, not penetration): ignored, must NOT move the player.
        EngineCallException unrelated = Assert.Throws<EngineCallException>(() =>
            bed.Engine.Spatial.ValidateCharacterControllerConfig(config with { Shape = config.Shape with { Radius = -1f } }));
        Assert.False(BodyRecovery.IsUnresolvedPenetration(unrelated));
        RecoveryResult ignored = reloaded.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: unrelated);
        Assert.Equal(RecoveryOutcome.Ignored, ignored.Outcome);
        Assert.False(ignored.Moved);

        // Once colliders are ready, reloaded recovery revalidates saved LastSound (now blocked!) and picks a clear nearby spot.
        RecoveryResult recovered = reloaded.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), collidersPending: false, failure: failure);
        Assert.Equal(RecoveryOutcome.Recovered, recovered.Outcome);
        Assert.NotEqual(remembered.Feet, recovered.Spot!.Value.Feet);
        Assert.Equal(RecoverySource.Nearby, recovered.Report.Source);
    });

    [Fact]
    public void Omitted_engine_failure_ignores_recovery_and_never_moves_or_falls_back() => Bed.Run([], bed =>
    {
        Asked asked = Asked.Of(bed.Engine.Spatial);
        WalkGround ground = new(new Barriers(asked.Service, bed.Session));
        CharacterControllerConfig config = Config(bed.Engine);
        bool fallbackCalled = false;
        BodyRecovery recovery = new(new RecoveryRules
        {
            Fallback = _ =>
            {
                fallbackCalled = true;
                return new Spot(Room, new(5f, 0f, 5f), 0f);
            },
        });

        Spot healthy = new(Room, Vector3.Zero, .3f);
        CharacterMotion motion = MotionAt(config, healthy.Feet, CharacterStance.Standing,
            controlledVelocity: new(1.5f, 0f, -2f), coyoteRemaining: .08f);

        asked.Clear();
        RecoveryResult result = recovery.Recover(ground, healthy, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f));

        Assert.Equal(RecoveryOutcome.Ignored, result.Outcome);
        Assert.False(result.Moved);
        Assert.Null(result.Spot);
        Assert.False(result.Searched);
        Assert.False(result.FirstNotice);
        Assert.Equal(motion, result.Motion);
        Assert.False(fallbackCalled);
        Assert.Empty(asked.Rays);
    });

    [Fact]
    public void Standing_body_cannot_recover_through_a_crouch_only_opening_while_crouched_body_can() => Bed.Run([], bed =>
    {
        // Corridor along Z with side walls at x = ±0.5, a back wall at z = -0.5, a ceiling at y = 2.0 (blocking Above),
        // an engulfing block at (0, 0, 0), and a crouch-only lintel across the passage at z = 0.45..0.55, y = 1.35..2.5.
        // The only clear landing within reach is past the lintel at z = 0.9375.
        bed.Lay(
            new Solid(new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            new Solid(new(-3f, 0f, -3f), new(-.5f, 2.5f, 3f)),
            new Solid(new(.5f, 0f, -3f), new(3f, 2.5f, 3f)),
            new Solid(new(-.5f, 0f, -3f), new(.5f, 2.5f, -.5f)),
            new Solid(new(-3f, 2.0f, -3f), new(3f, 2.5f, 3f)),
            new Solid(new(-.5f, 1.35f, .45f), new(.5f, 2.5f, .55f)),
            EngulfingBlock(Vector3.Zero, height: 1.35f));

        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        CharacterControllerConfig config = Config(bed.Engine);
        Spot stuck = new(Room, Vector3.Zero, 0f);

        // 1. Standing (1.8 m) body cannot pass under the 1.35 m lintel: must hold instead of crossing to z = 0.9375.
        BodyRecovery standingRecovery = new();
        CharacterMotion standingMotion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException standingFailure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, standingMotion);
        RecoveryResult held = standingRecovery.Recover(ground, stuck, standingMotion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: standingFailure);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, held.Outcome);
        Assert.False(held.Moved);
        Assert.True(held.Report.RejectedBarrier > 0);

        // 2. If room also exists on the near side (-Z), the standing body stays on the near side rather than crossing the lintel.
        bed.Lay(
            new Solid(new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            new Solid(new(-3f, 0f, -3f), new(-.5f, 2.5f, 3f)),
            new Solid(new(.5f, 0f, -3f), new(3f, 2.5f, 3f)),
            new Solid(new(-3f, 2.0f, -3f), new(3f, 2.5f, 3f)),
            new Solid(new(-.5f, 1.35f, .45f), new(.5f, 2.5f, .55f)),
            EngulfingBlock(Vector3.Zero, height: 1.35f));
        standingRecovery.Invalidate();
        EngineCallException nearSideFailure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, standingMotion);
        RecoveryResult nearSide = standingRecovery.Recover(ground, stuck, standingMotion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: nearSideFailure);
        Assert.Equal(RecoveryOutcome.Recovered, nearSide.Outcome);
        Assert.True(nearSide.Spot!.Value.Feet.Z < 0f, $"Standing body crossed lintel to {nearSide.Spot.Value.Feet}");
        Assert.True(nearSide.Report.RejectedBarrier > 0);

        // 3. Crouched (1.1 m) body in the first (closed-back) fixture CAN pass under the 1.35 m lintel.
        bed.Lay(
            new Solid(new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            new Solid(new(-3f, 0f, -3f), new(-.5f, 2.5f, 3f)),
            new Solid(new(.5f, 0f, -3f), new(3f, 2.5f, 3f)),
            new Solid(new(-.5f, 0f, -3f), new(.5f, 2.5f, -.5f)),
            new Solid(new(-3f, 2.0f, -3f), new(3f, 2.5f, 3f)),
            new Solid(new(-.5f, 1.35f, .45f), new(.5f, 2.5f, .55f)),
            EngulfingBlock(Vector3.Zero, height: 1.35f));
        BodyRecovery crouchedRecovery = new();
        CharacterMotion crouchedMotion = MotionAt(config, stuck.Feet, CharacterStance.Crouched);
        EngineCallException crouchedFailure = AssertUnresolvedPenetration(bed.Engine, bed.Session, config, stuck.Feet, crouchedMotion);
        RecoveryResult passed = crouchedRecovery.Recover(ground, stuck, crouchedMotion, Crouched, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: crouchedFailure);
        Assert.Equal(RecoveryOutcome.Recovered, passed.Outcome);
        Assert.True(passed.Spot!.Value.Feet.Z > .55f, $"Expected crouched body to recover past lintel, got {passed.Spot.Value.Feet}");
        StepOnce(bed.Engine, bed.Session, config, passed.Spot.Value.Feet, passed.Motion);
    });

    [Theory]
    [InlineData(.5f, false)]
    [InlineData(1f, false)]
    [InlineData(2f, false)]
    [InlineData(4f, false)]
    [InlineData(.5f, true)]
    [InlineData(1f, true)]
    [InlineData(2f, true)]
    [InlineData(4f, true)]
    public void Wide_refill_closing_over_body_recovers_on_approach_side_standing_and_crouched(float width, bool crouched)
    {
        RunVoxels(0.25, (engine, session) =>
        {
            const float centreX = 8f, centreZ = 8f;
            float refillHeight = crouched ? 1.5f : 2.5f;
            float ceilingY = crouched ? 1.5f : 3.5f;
            BodySize body = crouched ? Crouched : Standing;
            CharacterStance stance = crouched ? CharacterStance.Crouched : CharacterStance.Standing;
            CharacterControllerConfig config = Config(engine);
            WalkGround ground = new(new Barriers(engine.Spatial, session));
            BodyRecovery recovery = new();

            // Floor across [0, 16] x [0, 16] and a ceiling overhead so recovery must exit horizontally.
            AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
            SetVoxelBox(engine, session, new(0f, ceilingY, 0f), new(16f, ceilingY + .5f, 16f), voxelSize: 0.25);

            // Walk in from +Z toward (8, 0, 8), recording healthy steps every 0.25 m as real play does.
            for (float z = 12f; z >= centreZ - 1e-4f; z -= .25f)
                recovery.NoteHealthy(new Spot(Room, new(centreX, 0f, z), 0f), body, stance, grounded: true);

            // Close a solid width x width voxel refill centered over the player.
            float half = width * .5f;
            SetVoxelBox(engine, session, new(centreX - half, 0f, centreZ - half), new(centreX + half, refillHeight, centreZ + half), voxelSize: 0.25);

            Spot stuck = new(Room, new(centreX, 0f, centreZ), 0f);
            CharacterMotion motion = MotionAt(config, stuck.Feet, stance);
            EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

            RecoveryResult result = recovery.Recover(ground, stuck, motion, body, config.Shape.ContactSkin,
                static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);

            Assert.True(result.Moved, $"width={width} crouched={crouched}: {result.Report.Reason}");
            Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
            Assert.Equal(stance, result.Motion.Stance);
            if (width >= 1f)
            {
                Assert.True(result.Spot!.Value.Feet.Z >= centreZ + half + body.Radius - .05f,
                    $"Expected exit on +Z approach side (>= {centreZ + half + body.Radius:0.00}), got {result.Spot.Value.Feet} ({result.Report.Reason})");
            }
            else
            {
                Assert.True(MathF.Abs(result.Spot!.Value.Feet.Z - centreZ) >= half + body.Radius - .05f
                    || MathF.Abs(result.Spot.Value.Feet.X - centreX) >= half + body.Radius - .05f,
                    $"Expected exit outside 0.5 m refill, got {result.Spot.Value.Feet} ({result.Report.Reason})");
            }
            CharacterStepReceipt next = StepOnce(engine, session, config, result.Spot.Value.Feet, result.Motion);
            Assert.True(next.Motion.Grounded);
        });
    }

    [Theory]
    [InlineData(.5f, false)]
    [InlineData(1f, false)]
    [InlineData(2f, false)]
    [InlineData(4f, false)]
    [InlineData(.5f, true)]
    [InlineData(1f, true)]
    [InlineData(2f, true)]
    [InlineData(4f, true)]
    public void Wide_refill_without_outside_trail_still_frees_standing_and_crouched_body(float width, bool crouched)
    {
        RunVoxels(0.25, (engine, session) =>
        {
            const float centreX = 8f, centreZ = 8f;
            float refillHeight = crouched ? 1.5f : 2.5f;
            float ceilingY = crouched ? 1.5f : 3.5f;
            BodySize body = crouched ? Crouched : Standing;
            CharacterStance stance = crouched ? CharacterStance.Crouched : CharacterStance.Standing;
            CharacterControllerConfig config = Config(engine);
            WalkGround ground = new(new Barriers(engine.Spatial, session));
            BodyRecovery recovery = new(); // Default rules: no wall protection waived!

            AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
            SetVoxelBox(engine, session, new(0f, ceilingY, 0f), new(16f, ceilingY + .5f, 16f), voxelSize: 0.25);

            // Player only stood at (8, 0, 8) before the wide refill closed over them.
            recovery.NoteHealthy(new Spot(Room, new(centreX, 0f, centreZ), 0f), body, stance, grounded: true);
            float half = width * .5f;
            Vector3 refillMin = new(centreX - half, 0f, centreZ - half);
            Vector3 refillMax = new(centreX + half, refillHeight, centreZ + half);
            SetVoxelBox(engine, session, refillMin, refillMax, voxelSize: 0.25);
            ClosedVolume[] closed = [new(refillMin, refillMax)];

            Spot stuck = new(Room, new(centreX, 0f, centreZ), 0f);
            CharacterMotion motion = MotionAt(config, stuck.Feet, stance);
            EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

            RecoveryResult result = recovery.Recover(ground, stuck, motion, body, config.Shape.ContactSkin,
                static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, closedVolumes: closed);

            Assert.True(result.Moved, $"width={width} crouched={crouched}: {result.Report.Reason}");
            Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
            Assert.Equal(stance, result.Motion.Stance);
            CharacterStepReceipt next = StepOnce(engine, session, config, result.Spot!.Value.Feet, result.Motion);
            Assert.True(next.Motion.Grounded);
        });
    }

    [Theory]
    [InlineData(.5f, true, false)]
    [InlineData(1f, true, false)]
    [InlineData(2f, true, false)]
    [InlineData(4f, true, false)]
    [InlineData(.5f, false, false)]
    [InlineData(1f, false, false)]
    [InlineData(2f, false, false)]
    [InlineData(4f, false, false)]
    [InlineData(2f, true, true)]
    [InlineData(2f, false, true)]
    public void Wall_behind_wide_refill_is_never_crossed_with_gap_or_touching(float width, bool withGap, bool crouched)
    {
        RunVoxels(0.25, (engine, session) =>
        {
            const float centreX = 8f;
            float wallFrontZ = 6f;
            float wallThick = .5f;
            float gap = withGap ? .5f : 0f;
            float refillMinZ = wallFrontZ + gap;
            float refillMaxZ = refillMinZ + width;
            // Player stood near the wall end of the refill so the far side of the wall is closer than the +Z exit.
            float stuckZ = refillMinZ + .125f;
            float refillHeight = crouched ? 1.5f : 2.5f;
            float ceilingY = crouched ? 1.5f : 3.5f;
            BodySize body = crouched ? Crouched : Standing;
            CharacterStance stance = crouched ? CharacterStance.Crouched : CharacterStance.Standing;
            CharacterControllerConfig config = Config(engine);
            WalkGround ground = new(new Barriers(engine.Spatial, session));
            BodyRecovery recovery = new();

            // Corridor along Z (open on both sides of the wall) with side walls and a static-mesh ceiling.
            AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
            SetVoxelBox(engine, session, new(5f, 0f, 0f), new(7f, ceilingY, 16f), voxelSize: 0.25);
            SetVoxelBox(engine, session, new(9f, 0f, 0f), new(11f, ceilingY, 16f), voxelSize: 0.25);

            // Pre-existing wall behind the player at z = [wallFrontZ - wallThick, wallFrontZ] plus ceiling (static meshes).
            ReplaceStaticSolids(engine, session,
                new Solid(new(7f, 0f, wallFrontZ - wallThick), new(9f, ceilingY, wallFrontZ)),
                new Solid(new(5f, ceilingY, 0f), new(11f, ceilingY + .5f, 16f)));

            // Walk in from +Z toward stuckZ.
            for (float z = 13f; z >= stuckZ - 1e-4f; z -= .25f)
                recovery.NoteHealthy(new Spot(Room, new(centreX, 0f, z), 0f), body, stance, grounded: true);

            // Close the wide refill in front of the wall (touching it when gap == 0, or separated by gap).
            SetVoxelBox(engine, session, new(7f, 0f, refillMinZ), new(9f, refillHeight, refillMaxZ), voxelSize: 0.25);

            Spot stuck = new(Room, new(centreX, 0f, stuckZ), 0f);
            CharacterMotion motion = MotionAt(config, stuck.Feet, stance);
            EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

            // 1. With +Z open, must come out on +Z (approach side), NEVER behind the wall (z < wallFrontZ - wallThick).
            RecoveryResult recovered = recovery.Recover(ground, stuck, motion, body, config.Shape.ContactSkin,
                static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);

            Assert.True(recovered.Moved, $"width={width} gap={withGap} crouched={crouched}: {recovered.Report.Reason}");
            Assert.Equal(RecoveryOutcome.Recovered, recovered.Outcome);
            Assert.True(recovered.Spot!.Value.Feet.Z >= refillMaxZ + body.Radius - .05f,
                $"Escaped on wrong side of wall (wallFront={wallFrontZ}, refillMax={refillMaxZ}): {recovered.Spot.Value.Feet} ({recovered.Report.Reason})");

            // 2. If +Z is also blocked off so ONLY the far side of the wall is free, MUST hold and NEVER cross the wall.
            SetVoxelBox(engine, session, new(7f, 0f, refillMaxZ), new(9f, refillHeight, 15f), voxelSize: 0.25);
            BodyRecovery trapped = new();
            RecoveryResult held = trapped.Recover(ground, stuck, motion, body, config.Shape.ContactSkin,
                static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 2);
            Assert.Equal(RecoveryOutcome.HeldNoCandidate, held.Outcome);
            Assert.False(held.Moved);
        });
    }

    [Theory]
    [InlineData(2f, true, false)]
    [InlineData(2f, false, false)]
    [InlineData(4f, false, false)]
    [InlineData(2f, false, true)]
    public void Voxel_wall_behind_wide_voxel_refill_is_never_crossed_with_gap_or_touching(float width, bool withGap, bool crouched)
    {
        RunVoxels(0.25, (engine, session) =>
        {
            const float centreX = 8f;
            float wallFrontZ = 6f;
            float wallThick = .5f;
            float gap = withGap ? .5f : 0f;
            float refillMinZ = wallFrontZ + gap;
            float refillMaxZ = refillMinZ + width;
            float stuckZ = refillMinZ + .125f;
            float refillHeight = crouched ? 1.5f : 2.5f;
            float ceilingY = crouched ? 1.5f : 3.5f;
            BodySize body = crouched ? Crouched : Standing;
            CharacterStance stance = crouched ? CharacterStance.Crouched : CharacterStance.Standing;
            CharacterControllerConfig config = Config(engine);
            WalkGround ground = new(new Barriers(engine.Spatial, session));
            BodyRecovery recovery = new();

            // Corridor along Z with voxel walls and a pre-existing voxel wall behind the player.
            AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
            SetVoxelBox(engine, session, new(0f, ceilingY, 0f), new(16f, ceilingY + .5f, 16f), voxelSize: 0.25);
            SetVoxelBox(engine, session, new(5f, 0f, 0f), new(7f, ceilingY, 16f), voxelSize: 0.25);
            SetVoxelBox(engine, session, new(9f, 0f, 0f), new(11f, ceilingY, 16f), voxelSize: 0.25);
            SetVoxelBox(engine, session, new(7f, 0f, wallFrontZ - wallThick), new(9f, ceilingY, wallFrontZ), voxelSize: 0.25);

            // Walk in from +Z toward stuckZ.
            for (float z = 13f; z >= stuckZ - 1e-4f; z -= .25f)
                recovery.NoteHealthy(new Spot(Room, new(centreX, 0f, z), 0f), body, stance, grounded: true);

            // Refill closes over the player; when withGap is false this merges seamlessly into the voxel wall!
            SetVoxelBox(engine, session, new(7f, 0f, refillMinZ), new(9f, refillHeight, refillMaxZ), voxelSize: 0.25);

            Spot stuck = new(Room, new(centreX, 0f, stuckZ), 0f);
            CharacterMotion motion = MotionAt(config, stuck.Feet, stance);
            EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

            RecoveryResult recovered = recovery.Recover(ground, stuck, motion, body, config.Shape.ContactSkin,
                static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);

            Assert.True(recovered.Moved, $"width={width} gap={withGap} crouched={crouched}: {recovered.Report.Reason}");
            Assert.Equal(RecoveryOutcome.Recovered, recovered.Outcome);
            Assert.True(recovered.Spot!.Value.Feet.Z >= refillMaxZ + body.Radius - .05f,
                $"Escaped behind voxel wall (wallFront={wallFrontZ}, refillMax={refillMaxZ}): {recovered.Spot.Value.Feet} ({recovered.Report.Reason})");

            // With a gap between the voxel refill and the voxel wall, sealing +Z must hold (never cross the gap+wall).
            if (withGap)
            {
                SetVoxelBox(engine, session, new(7f, 0f, refillMaxZ), new(9f, refillHeight, 15f), voxelSize: 0.25);
                BodyRecovery trapped = new();
                RecoveryResult held = trapped.Recover(ground, stuck, motion, body, config.Shape.ContactSkin,
                    static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 2);
                Assert.Equal(RecoveryOutcome.HeldNoCandidate, held.Outcome);
                Assert.False(held.Moved);
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shut_door_behind_wide_refill_is_never_crossed(bool crouched)
    {
        RunVoxels(0.25, (engine, session) =>
        {
            const float centreX = 8f, doorZ = 6f, refillWidth = 2f;
            float refillHeight = crouched ? 1.5f : 2.5f;
            float ceilingY = crouched ? 1.5f : 3.5f;
            BodySize body = crouched ? Crouched : Standing;
            CharacterStance stance = crouched ? CharacterStance.Crouched : CharacterStance.Standing;
            CharacterControllerConfig config = Config(engine);

            TestDoors doors = new(new Door(9, new(7f, 0f, doorZ - .05f), new(9f, ceilingY, doorZ + .05f), Shut: true));
            ShutDoors shut = new(doors);
            WalkGround ground = new(new Barriers(engine.Spatial, session, shut));
            CharacterObstacle[] obstacles =
            [
                new CharacterObstacle(9, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One),
                    new(7f, 0f, doorZ - .05f), new(9f, ceilingY, doorZ + .05f), true, Vector3.Zero, Vector3.Zero),
            ];

            AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
            SetVoxelBox(engine, session, new(5f, 0f, 0f), new(7f, ceilingY, 16f), voxelSize: 0.25);
            SetVoxelBox(engine, session, new(9f, 0f, 0f), new(11f, ceilingY, 16f), voxelSize: 0.25);
            ReplaceStaticSolids(engine, session,
                new Solid(new(5f, ceilingY, 0f), new(11f, ceilingY + .5f, 16f)));

            BodyRecovery recovery = new();
            for (float z = 11f; z >= doorZ + .125f - 1e-4f; z -= .25f)
                recovery.NoteHealthy(new Spot(Room, new(centreX, 0f, z), 0f), body, stance, grounded: true);

            // 2 m refill right up against the shut door; far side of door is ~0.5 m away, approach side is ~2.2 m away.
            SetVoxelBox(engine, session, new(7f, 0f, doorZ), new(9f, refillHeight, doorZ + refillWidth), voxelSize: 0.25);

            Spot stuck = new(Room, new(centreX, 0f, doorZ + .125f), 0f);
            CharacterMotion motion = MotionAt(config, stuck.Feet, stance);
            EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion, obstacles);

            RecoveryResult recovered = recovery.Recover(ground, stuck, motion, body, config.Shape.ContactSkin,
                static s => s.Feet, static v => new Spot(Room, v, 0f), obstacles: obstacles, failure: failure);

            Assert.True(recovered.Moved, recovered.Report.Reason);
            Assert.Equal(RecoveryOutcome.Recovered, recovered.Outcome);
            Assert.True(recovered.Spot!.Value.Feet.Z >= doorZ + refillWidth + body.Radius - .05f,
                $"Crossed shut door at z={doorZ}: {recovered.Spot.Value.Feet} ({recovered.Report.Reason})");

            // Seal +Z too: must hold, never cross shut door.
            SetVoxelBox(engine, session, new(7f, 0f, doorZ + refillWidth), new(9f, refillHeight, 15f), voxelSize: 0.25);
            BodyRecovery trapped = new();
            RecoveryResult held = trapped.Recover(ground, stuck, motion, body, config.Shape.ContactSkin,
                static s => s.Feet, static v => new Spot(Room, v, 0f), obstacles: obstacles, failure: failure, groundRevision: 2);
            Assert.Equal(RecoveryOutcome.HeldNoCandidate, held.Outcome);
            Assert.False(held.Moved);
        });
    }

    [Fact]
    public void Trail_survives_pacing_in_place_before_4m_refill() => RunVoxels(0.25, (engine, session) =>
    {
        const float centreX = 8f, centreZ = 8f;
        CharacterControllerConfig config = Config(engine);
        WalkGround ground = new(new Barriers(engine.Spatial, session));
        BodyRecovery recovery = new();

        AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
        ReplaceStaticSolids(engine, session, new Solid(new(0f, 3.5f, 0f), new(16f, 4f, 16f)));

        // Walk in from z = 12.5 to z = 8.0, then pace up and down between 8.0 and 8.75 twenty times.
        for (float z = 12.5f; z >= centreZ - 1e-4f; z -= .25f)
            recovery.NoteHealthy(new Spot(Room, new(centreX, 0f, z), 0f), Standing, CharacterStance.Standing, grounded: true);
        for (int lap = 0; lap < 20; lap++)
        {
            for (float z = centreZ; z <= centreZ + .75f + 1e-4f; z += .25f)
                recovery.NoteHealthy(new Spot(Room, new(centreX, 0f, z), 0f), Standing, CharacterStance.Standing, grounded: true);
            for (float z = centreZ + .75f; z >= centreZ - 1e-4f; z -= .25f)
                recovery.NoteHealthy(new Spot(Room, new(centreX, 0f, z), 0f), Standing, CharacterStance.Standing, grounded: true);
        }

        // Close a 4 m refill [6, 10] around (8, 0, 8): older approach trail past z = 10 must still be intact.
        SetVoxelBox(engine, session, new(6f, 0f, 6f), new(10f, 2.5f, 10f), voxelSize: 0.25);

        Spot stuck = new(Room, new(centreX, 0f, centreZ), 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

        RecoveryResult result = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);

        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.Equal(RecoverySource.Remembered, result.Report.Source);
        Assert.True(result.Spot!.Value.Feet.Z >= 10.25f, $"Expected approach trail >= 10.25, got {result.Spot.Value.Feet}");
        StepOnce(engine, session, config, result.Spot.Value.Feet, result.Motion);
    });

    [Fact]
    public void Door_that_shut_since_blocks_remembered_trail() => RunVoxels(0.25, (engine, session) =>
    {
        const float centreX = 8f, doorZ = 6f;
        CharacterControllerConfig config = Config(engine);
        TestDoors doors = new(new Door(11, new(7f, 0f, doorZ - .05f), new(9f, 3.5f, doorZ + .05f), Shut: false));
        ShutDoors shut = new(doors);
        WalkGround ground = new(new Barriers(engine.Spatial, session, shut));
        BodyRecovery recovery = new();

        AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
        SetVoxelBox(engine, session, new(5f, 0f, 0f), new(7f, 3.5f, 16f), voxelSize: 0.25);
        SetVoxelBox(engine, session, new(9f, 0f, 0f), new(11f, 3.5f, 16f), voxelSize: 0.25);
        ReplaceStaticSolids(engine, session, new Solid(new(5f, 3.5f, 0f), new(11f, 4f, 16f)));

        // Walk from z = 3.5 through the open doorway at z = 6 to z = 6.25.
        for (float z = 3.5f; z <= doorZ + .25f + 1e-4f; z += .25f)
            recovery.NoteHealthy(new Spot(Room, new(centreX, 0f, z), 0f), Standing, CharacterStance.Standing, grounded: true);

        // Now shut the door behind the player and seal +Z with a wide refill: must NOT cross back through the shut door.
        doors.Shut(true);
        CharacterObstacle[] obstacles =
        [
            new CharacterObstacle(11, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One),
                new(7f, 0f, doorZ - .05f), new(9f, 3.5f, doorZ + .05f), true, Vector3.Zero, Vector3.Zero),
        ];
        SetVoxelBox(engine, session, new(7f, 0f, doorZ), new(9f, 2.5f, 15f), voxelSize: 0.25);

        Spot stuck = new(Room, new(centreX, 0f, doorZ + .25f), 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion, obstacles);

        RecoveryResult result = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), obstacles: obstacles, failure: failure);

        Assert.Equal(RecoveryOutcome.HeldNoCandidate, result.Outcome);
        Assert.False(result.Moved);
        Assert.True(result.Report.RejectedBarrier > 0);
    });

    [Fact]
    public void Default_rules_hold_instead_of_exiting_sideways_behind_merged_voxel_wall() => RunVoxels(0.25, (engine, session) =>
    {
        const float centreX = 8f, wallFrontZ = 6f;
        CharacterControllerConfig config = Config(engine);
        WalkGround ground = new(new Barriers(engine.Spatial, session));
        BodyRecovery recovery = new(); // AllowWideSidewaysExit is false by default.

        AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
        SetVoxelBox(engine, session, new(5f, 0f, 0f), new(7f, 3.5f, 16f), voxelSize: 0.25);
        SetVoxelBox(engine, session, new(9f, 0f, 0f), new(11f, 3.5f, 16f), voxelSize: 0.25);
        ReplaceStaticSolids(engine, session, new Solid(new(5f, 3.5f, 0f), new(11f, 4f, 16f)));

        // Pre-existing voxel wall at z = [5.5, 6.0], with open floor behind it at z < 5.5.
        SetVoxelBox(engine, session, new(7f, 0f, 5.5f), new(9f, 3.5f, wallFrontZ), voxelSize: 0.25);
        // Refill closes over z = [6.0, 14.0] merging seamlessly with the voxel wall; no outside trail exists.
        Vector3 refillMin = new(7f, 0f, wallFrontZ), refillMax = new(9f, 2.5f, 14f);
        SetVoxelBox(engine, session, refillMin, refillMax, voxelSize: 0.25);
        ClosedVolume[] closed = [new(refillMin, refillMax)];

        Spot stuck = new(Room, new(centreX, 0f, wallFrontZ + .125f), 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

        // 1. Without closedVolumes, default rules hold safely instead of guessing sideways through an unknown solid.
        RecoveryResult heldUnknown = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, heldUnknown.Outcome);
        Assert.False(heldUnknown.Moved);
        Assert.Contains("wide engulfing solid", heldUnknown.Report.Reason);

        // 2. With closedVolumes supplied (the exact same default policy that frees stationary bodies on open floor),
        // the touching merged voxel wall lies outside closedVolumes and is still never crossed!
        BodyRecovery withVolume = new();
        RecoveryResult heldBounded = withVolume.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 2, closedVolumes: closed);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, heldBounded.Outcome);
        Assert.False(heldBounded.Moved);
        Assert.True(heldBounded.Report.RejectedBarrier > 0);
    });

    [Fact]
    public void Wide_refill_without_trail_recovers_above_when_open_and_holds_under_ceiling() => RunVoxels(0.25, (engine, session) =>
    {
        const float centreX = 8f, centreZ = 8f;
        CharacterControllerConfig config = Config(engine);
        WalkGround ground = new(new Barriers(engine.Spatial, session));

        // 1. Open sky above a 2 m wide, 2 m tall voxel refill: recovers straight up (Above) both with and without closedVolumes.
        AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
        Vector3 refillMin = new(7f, 0f, 7f), refillMax = new(9f, 2f, 9f);
        SetVoxelBox(engine, session, refillMin, refillMax, voxelSize: 0.25);
        ClosedVolume[] closed = [new(refillMin, refillMax)];

        Spot stuck = new(Room, new(centreX, 0f, centreZ), 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

        BodyRecovery openRecovery = new();
        RecoveryResult above = openRecovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, closedVolumes: closed);
        Assert.Equal(RecoveryOutcome.Recovered, above.Outcome);
        Assert.Equal(RecoverySource.Above, above.Report.Source);
        Assert.InRange(above.Spot!.Value.Feet.Y, 1.98f, 2.05f);
        StepOnce(engine, session, config, above.Spot.Value.Feet, above.Motion);

        // 2. Touching pre-existing static-mesh ceiling at y = 2.0..2.5 (open sky above 2.5): never crossed even without closedVolumes.
        ReplaceStaticSolids(engine, session, new Solid(new(5f, 2f, 5f), new(11f, 2.5f, 11f)));
        BodyRecovery staticRoofed = new();
        RecoveryResult heldStatic = staticRoofed.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 2);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, heldStatic.Outcome);
        Assert.False(heldStatic.Moved);
        Assert.True(heldStatic.Report.RejectedBarrier > 0);

        // 3. Touching pre-existing VOXEL ceiling at y = 2.0..2.5 (merged seamlessly with the y = 0..2.0 voxel refill,
        // open sky above 2.5, horizontal sides sealed): with closedVolumes bounding the refill, never lands on the roof!
        ReplaceStaticSolids(engine, session);
        SetVoxelBox(engine, session, new(5f, 2f, 5f), new(11f, 2.5f, 11f), voxelSize: 0.25);
        SetVoxelBox(engine, session, new(5f, 0f, 5f), new(7f, 2f, 11f), voxelSize: 0.25);
        SetVoxelBox(engine, session, new(9f, 0f, 5f), new(11f, 2f, 11f), voxelSize: 0.25);
        SetVoxelBox(engine, session, new(7f, 0f, 5f), new(9f, 2f, 7f), voxelSize: 0.25);
        SetVoxelBox(engine, session, new(7f, 0f, 9f), new(9f, 2f, 11f), voxelSize: 0.25);

        BodyRecovery voxelRoofed = new();
        RecoveryResult heldVoxelRoof = voxelRoofed.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 3, closedVolumes: closed);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, heldVoxelRoof.Outcome);
        Assert.False(heldVoxelRoof.Moved);
        Assert.True(heldVoxelRoof.Report.RejectedBarrier > 0);

        // 4. Same merged voxel ceiling WITHOUT closedVolumes: ambiguous wide upward crossing is also blocked by default.
        BodyRecovery voxelRoofedNoBounds = new();
        RecoveryResult heldVoxelRoofNoBounds = voxelRoofedNoBounds.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 4);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, heldVoxelRoofNoBounds.Outcome);
        Assert.False(heldVoxelRoofNoBounds.Moved);
        Assert.True(heldVoxelRoofNoBounds.Report.RejectedBarrier > 0);
    });

    [Fact]
    public void Remembered_destination_across_touching_wall_after_walking_around_it_is_rejected() => RunVoxels(0.25, (engine, session) =>
    {
        CharacterControllerConfig config = Config(engine);
        WalkGround ground = new(new Barriers(engine.Spatial, session));

        AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
        ReplaceStaticSolids(engine, session, new Solid(new(0f, 3.5f, 0f), new(16f, 4f, 16f)));
        // Pre-existing voxel wall at z = [5.5, 6.0], x = [4, 9] with an open passage around its east end (x > 9).
        SetVoxelBox(engine, session, new(4f, 0f, 5.5f), new(9f, 3.5f, 6f), voxelSize: 0.25);

        // Player walks from north of the wall (8, 0, 5.0) east around the end (10, 0, 5.0 -> 10, 0, 7.0) and west to (8, 0, 6.25).
        BodyRecovery recovery = new();
        for (float x = 8f; x <= 10f + 1e-4f; x += .25f)
            recovery.NoteHealthy(new Spot(Room, new(x, 0f, 5f), 0f), Standing, CharacterStance.Standing, grounded: true);
        for (float z = 5f; z <= 7f + 1e-4f; z += .25f)
            recovery.NoteHealthy(new Spot(Room, new(10f, 0f, z), 0f), Standing, CharacterStance.Standing, grounded: true);
        for (float x = 10f; x >= 8f - 1e-4f; x -= .25f)
            recovery.NoteHealthy(new Spot(Room, new(x, 0f, 6.25f), 0f), Standing, CharacterStance.Standing, grounded: true);

        // 2 m voxel refill closes touching the south face of the wall: [7, 9] x [0, 2.5] x [6.0, 8.0].
        // Note: (8, 0, 5.0) on the far side of the wall is ONLY 1.25 m away (closer than walking back to x >= 9.35 at 1.35+ m).
        Vector3 refillMin = new(7f, 0f, 6f), refillMax = new(9f, 2.5f, 8f);
        SetVoxelBox(engine, session, refillMin, refillMax, voxelSize: 0.25);
        ClosedVolume[] closed = [new(refillMin, refillMax)];

        Spot stuck = new(Room, new(8f, 0f, 6.25f), 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

        // 1. Must NOT return straight through the wall to (8, 0, 5.0); must stay on the south side (z >= 6.0)
        // both when closedVolumes is supplied AND when it is omitted!
        RecoveryResult result = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, closedVolumes: closed);
        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.True(result.Spot!.Value.Feet.Z >= 6f, $"Crossed touching wall back to north side: {result.Spot.Value.Feet}");
        Assert.True(result.Report.RejectedBarrier > 0);
        StepOnce(engine, session, config, result.Spot.Value.Feet, result.Motion);

        // 2. If the south/east room is also sealed by pre-existing walls so ONLY the north side across the wall is free,
        // the remembered shortcut north of the wall MUST be rejected both with and without closedVolumes.
        SetVoxelBox(engine, session, new(6f, 0f, 6f), new(7f, 3.5f, 9f), voxelSize: 0.25);
        SetVoxelBox(engine, session, new(9f, 0f, 6f), new(11f, 3.5f, 9f), voxelSize: 0.25);
        SetVoxelBox(engine, session, new(7f, 0f, 8f), new(9f, 3.5f, 9f), voxelSize: 0.25);

        RecoveryResult held = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 2, closedVolumes: closed);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, held.Outcome);
        Assert.False(held.Moved);
        Assert.True(held.Report.RejectedBarrier > 0);

        RecoveryResult heldNoBounds = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 3);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, heldNoBounds.Outcome);
        Assert.False(heldNoBounds.Moved);
        Assert.True(heldNoBounds.Report.RejectedBarrier > 0);
    });

    [Fact]
    public void Short_corner_walk_around_wall_end_never_shortcuts_through_wall_without_bounds() => RunVoxels(0.25, (engine, session) =>
    {
        CharacterControllerConfig config = Config(engine);
        WalkGround ground = new(new Barriers(engine.Spatial, session));

        AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
        ReplaceStaticSolids(engine, session, new Solid(new(0f, 3.5f, 0f), new(16f, 4f, 16f)));
        // Pre-existing voxel wall ending at x = 9, z = [5.5, 6.0].
        SetVoxelBox(engine, session, new(4f, 0f, 5.5f), new(9f, 3.5f, 6f), voxelSize: 0.25);

        // Tight corner walk clearing the wall end by ~0.375 m (all trail points within 0.625 m of x = 8.75):
        // (8.75, 5) -> (9.375, 5) -> (9.375, 6.5) -> (8.75, 6.5).
        BodyRecovery recovery = new();
        Vector3[] cornerPath =
        [
            new(8.75f, 0f, 5f),
            new(9.0625f, 0f, 5f),
            new(9.375f, 0f, 5f),
            new(9.375f, 0f, 5.5f),
            new(9.375f, 0f, 6f),
            new(9.375f, 0f, 6.5f),
            new(9.0625f, 0f, 6.5f),
            new(8.75f, 0f, 6.5f),
        ];
        foreach (Vector3 p in cornerPath)
            recovery.NoteHealthy(new Spot(Room, p, 0f), Standing, CharacterStance.Standing, grounded: true);

        // Wide refill x = [7, 11], z = [5.5, 9.5] merges seamlessly with the pre-existing wall; omit closedVolumes.
        SetVoxelBox(engine, session, new(7f, 0f, 5.5f), new(11f, 2.5f, 9.5f), voxelSize: 0.25);

        Spot stuck = new(Room, new(8.75f, 0f, 6.5f), 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

        // (8.75, 5) is 1.5 m away straight through the wall, but the body never cleared (8.75, 5.75): MUST NOT cross!
        RecoveryResult result = recovery.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, result.Outcome);
        Assert.False(result.Moved);
        Assert.True(result.Report.RejectedBarrier > 0);
    });

    [Fact]
    public void Saved_and_loaded_recovery_acts_as_one_spot_trail_on_wide_refill() => RunVoxels(0.25, (engine, session) =>
    {
        const float centreX = 8f;
        CharacterControllerConfig config = Config(engine);
        WalkGround ground = new(new Barriers(engine.Spatial, session));

        AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
        ReplaceStaticSolids(engine, session, new Solid(new(0f, 3.5f, 0f), new(16f, 4f, 16f)));

        // Walk in from z = 12 to z = 10.5 and save.
        BodyRecovery original = new();
        for (float z = 12f; z >= 10.5f - 1e-4f; z -= .25f)
            original.NoteHealthy(new Spot(Room, new(centreX, 0f, z), .2f), Standing, CharacterStance.Standing, grounded: true);
        RecoveryState saved = original.Read();

        // Reload into a fresh BodyRecovery: only LastSound (z = 10.5) is present (1-spot trail).
        // Ground closes widely over z = [7, 9] while the body is at z = 8: recovers to LastSound at z = 10.5.
        BodyRecovery loaded = new();
        loaded.Restore(saved);
        Vector3 refillMin = new(7f, 0f, 7f), refillMax = new(9f, 2.5f, 9f);
        SetVoxelBox(engine, session, refillMin, refillMax, voxelSize: 0.25);
        ClosedVolume[] closed = [new(refillMin, refillMax)];

        Spot stuck = new(Room, new(centreX, 0f, 8f), 0f);
        CharacterMotion motion = MotionAt(config, stuck.Feet, CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, stuck.Feet, motion);

        RecoveryResult freed = loaded.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, closedVolumes: closed);
        Assert.Equal(RecoveryOutcome.Recovered, freed.Outcome);
        Assert.Equal(RecoverySource.Remembered, freed.Report.Source);
        Assert.InRange(freed.Spot!.Value.Feet.Z, 10.45f, 10.55f);

        // Save right where the 2 m refill closes (LastSound buried, open floor outside under a 3.5 m roof), then reload:
        // 1. With closedVolumes supplied, default recovery frees the reloaded body cleanly onto open floor outside the refill.
        BodyRecovery buriedSave = new();
        for (float z = 12f; z >= 8f - 1e-4f; z -= .25f)
            buriedSave.NoteHealthy(new Spot(Room, new(centreX, 0f, z), 0f), Standing, CharacterStance.Standing, grounded: true);
        BodyRecovery reloadedBounded = new();
        reloadedBounded.Restore(buriedSave.Read());

        RecoveryResult freedBounded = reloadedBounded.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 2, closedVolumes: closed);
        Assert.Equal(RecoveryOutcome.Recovered, freedBounded.Outcome);
        Assert.True(freedBounded.Moved);
        StepOnce(engine, session, config, freedBounded.Spot!.Value.Feet, freedBounded.Motion);

        // 2. Without closedVolumes (refill bounds unknown), the 1-spot trail holds safely instead of guessing sideways.
        BodyRecovery reloadedUnknown = new();
        reloadedUnknown.Restore(buriedSave.Read());
        RecoveryResult held = reloadedUnknown.Recover(ground, stuck, motion, Standing, config.Shape.ContactSkin,
            static s => s.Feet, static v => new Spot(Room, v, 0f), failure: failure, groundRevision: 3);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, held.Outcome);
        Assert.False(held.Moved);
    });

    [Fact]
    public void Connected_places_keep_remembered_spot_and_return_right_place_while_unconnected_drops_it() => RunVoxels(0.25, (engine, session) =>
    {
        const string redgate = "redgate", westRoad = "west-road", watchhouse = "watchhouse";
        ConnectedPlaces places = new(
            together: (a, b) => (a is redgate or westRoad) && (b is redgate or westRoad),
            offsets: new Dictionary<string, Vector3>
            {
                [redgate] = new(0f, 0f, 0f),
                [westRoad] = new(0f, 0f, 8f),
                [watchhouse] = new(0f, 0f, 8f),
            });

        Vector3 ToScene(Spot s) => s.Feet + places.SceneOffset(s.Place);
        Spot ToSpot(Vector3 scene) => scene.Z < 8f
            ? new Spot(redgate, scene - places.SceneOffset(redgate), 0f)
            : new Spot(westRoad, scene - places.SceneOffset(westRoad), 0f);

        CharacterControllerConfig config = Config(engine);
        WalkGround ground = new(new Barriers(engine.Spatial, session));
        AdmitVoxelFloor(engine, session, size: 16, voxelSize: 0.25);
        ReplaceStaticSolids(engine, session, new Solid(new(0f, 3.5f, 0f), new(16f, 4f, 16f)));

        // Walk across redgate (z = 5..7.75) into connected west-road (scene z = 8..9, local z = 0..1).
        BodyRecovery connected = new(new RecoveryRules { Places = places });
        BodyRecovery plain = new(); // Places == null: exact backwards-compatible Place == Place.
        for (float sceneZ = 5f; sceneZ <= 9f + 1e-4f; sceneZ += .25f)
        {
            Spot s = ToSpot(new(8f, 0f, sceneZ));
            connected.NoteHealthy(s, Standing, CharacterStance.Standing, grounded: true);
            plain.NoteHealthy(s, Standing, CharacterStance.Standing, grounded: true);
        }

        // Close a 2 m refill over west-road [8, 10] while the player stands at scene (8, 0, 9) = west-road local (8, 0, 1).
        // The clear trail lies back in connected place redgate (scene z <= 7.5).
        SetVoxelBox(engine, session, new(7f, 0f, 8f), new(9f, 2.5f, 10f), voxelSize: 0.25);

        Spot stuckInRoad = ToSpot(new(8f, 0f, 9f));
        Assert.Equal(westRoad, stuckInRoad.Place);
        CharacterMotion motion = MotionAt(config, ToScene(stuckInRoad), CharacterStance.Standing);
        EngineCallException failure = AssertUnresolvedPenetration(engine, session, config, ToScene(stuckInRoad), motion);

        // 1. With Places (IRosterRules.Together), recovers into redgate with redgate's Place and place-local coordinates.
        RecoveryResult result = connected.Recover(ground, stuckInRoad, motion, Standing, config.Shape.ContactSkin,
            ToScene, ToSpot, failure: failure);
        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.Equal(RecoverySource.Remembered, result.Report.Source);
        Assert.Equal(redgate, result.Spot!.Value.Place);
        Assert.True(result.Spot.Value.Feet.Z <= 7.75f, $"Expected redgate local Z <= 7.75, got {result.Spot.Value}");
        StepOnce(engine, session, config, ToScene(result.Spot.Value), result.Motion);

        // 2. Without Places, redgate's spots are dropped so recovery does not cross into redgate (holds under ceiling).
        RecoveryResult withoutPlaces = plain.Recover(ground, stuckInRoad, motion, Standing, config.Shape.ContactSkin,
            ToScene, ToSpot, failure: failure);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, withoutPlaces.Outcome);

        // 3. Entering unconnected watchhouse drops redgate/west-road's remembered trail even with Places set.
        Spot stuckInWatchhouse = new(watchhouse, new(8f, 0f, 1f), 0f);
        RecoveryResult unconnected = connected.Recover(ground, stuckInWatchhouse, motion, Standing, config.Shape.ContactSkin,
            ToScene, v => new Spot(watchhouse, v - places.SceneOffset(watchhouse), 0f), failure: failure, groundRevision: 2);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, unconnected.Outcome);
    });

    private sealed class ConnectedPlaces(Func<string, string, bool> together, IReadOnlyDictionary<string, Vector3> offsets) : IRosterRules
    {
        public Ground GroundAt(in Spot spot) => Ground.Ready;
        public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
        public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
        public bool Together(string place, string other) => together(place, other);
        public Vector3 SceneOffset(string place) => offsets.TryGetValue(place, out Vector3 offset) ? offset : Vector3.Zero;
    }

    private static void RunVoxels(double voxelSize, Action<IEngineContext, SpatialSession> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(voxelSize, 16, VoxelSurfaceMode.GreedyCubes));
            test(engine, session);
        });
    }

    private static void AdmitVoxelFloor(IEngineContext engine, SpatialSession session, int size, double voxelSize = 0.5)
    {
        const int edge = 16;
        uint[] floor = new uint[edge * edge * edge];
        for (int z = 0; z < edge; z++)
            for (int x = 0; x < edge; x++)
                floor[x + edge * ((edge - 1) + edge * z)] = 1;
        int chunks = Math.Max(1, (int)Math.Ceiling(size / (edge * voxelSize)));
        List<VoxelResidencyOperation> ops = [];
        List<uint> data = [];
        for (int cz = 0; cz < chunks; cz++)
            for (int cx = 0; cx < chunks; cx++)
            {
                ops.Add(new(VoxelResidencyOperationKind.Admit, new(cx, -1, cz), (uint)data.Count, (uint)floor.Length));
                data.AddRange(floor);
            }
        engine.Voxel.ApplyResidency(new VoxelResidencyTransaction(session, ops.ToArray(), data.ToArray()));
    }

    private static void SetVoxelBox(IEngineContext engine, SpatialSession session, Vector3 min, Vector3 max, double voxelSize = 0.5)
    {
        int x0 = (int)MathF.Floor(min.X / (float)voxelSize), x1 = (int)MathF.Ceiling(max.X / (float)voxelSize);
        int y0 = (int)MathF.Floor(min.Y / (float)voxelSize), y1 = (int)MathF.Ceiling(max.Y / (float)voxelSize);
        int z0 = (int)MathF.Floor(min.Z / (float)voxelSize), z1 = (int)MathF.Ceiling(max.Z / (float)voxelSize);
        List<VoxelEdit> edits = [];
        for (int z = z0; z < z1; z++)
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    edits.Add(new(VoxelEditKind.Set, new(x, y, z), 1));
        engine.Voxel.ApplyEdits(new VoxelEditTransaction(session, edits.ToArray()));
    }

    private static void ReplaceStaticSolids(IEngineContext engine, SpatialSession session, params Solid[] solids)
    {
        if (solids.Length == 0)
        {
            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
                ReadOnlyMemory<StaticMeshAsset>.Empty, ReadOnlyMemory<Vector3>.Empty, ReadOnlyMemory<Triangle>.Empty,
                ReadOnlyMemory<StaticMeshInstance>.Empty));
            return;
        }
        List<Vector3> vertices = [];
        List<Triangle> triangles = [];
        int[][] faces = [[0, 2, 1], [0, 3, 2], [4, 5, 6], [4, 6, 7], [0, 1, 5], [0, 5, 4], [3, 7, 6], [3, 6, 2], [0, 4, 7], [0, 7, 3], [1, 2, 6], [1, 6, 5]];
        foreach ((Vector3 min, Vector3 max) in solids)
        {
            uint first = (uint)vertices.Count;
            vertices.AddRange([
                new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z),
                new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z)]);
            foreach (int[] face in faces) triangles.Add(new(first + (uint)face[0], first + (uint)face[1], first + (uint)face[2]));
        }
        engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
            new[] { new StaticMeshAsset(1, 0, (uint)vertices.Count, 0, (uint)triangles.Count) },
            vertices.ToArray(), triangles.ToArray(),
            new[] { new StaticMeshInstance(2, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));
    }

    /// <summary>A narrow solid pillar cutting through all four sides of a 0.3 m capsule so Engine recovery cannot step it free.</summary>
    private static Solid EngulfingBlock(Vector3 feet, float height) =>
        new(new(feet.X - .2f, feet.Y, feet.Z - .2f), new(feet.X + .2f, feet.Y + height, feet.Z + .2f));

    /// <summary>Closely spaced solid pillars filling a volume so no standing capsule fits anywhere inside.</summary>
    private static Solid[] FilledVolume(Vector3 centre, float radius, float height)
    {
        List<Solid> solids = [];
        for (float x = -radius; x <= radius + .01f; x += .45f)
            for (float z = -radius; z <= radius + .01f; z += .45f)
                solids.Add(new Solid(new(centre.X + x - .2f, centre.Y, centre.Z + z - .2f),
                    new(centre.X + x + .2f, centre.Y + height, centre.Z + z + .2f)));
        return [.. solids];
    }

    private static CharacterControllerConfig Config(IEngineContext engine)
    {
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        return standard with
        {
            Shape = standard.Shape with { StandingHeight = Standing.Height, CrouchedHeight = Crouched.Height, Radius = Standing.Radius },
        };
    }

    private static CharacterMotion MotionAt(
        CharacterControllerConfig config,
        Vector3 feet,
        CharacterStance stance,
        Vector3 controlledVelocity = default,
        Vector3 externalVelocity = default,
        float coyoteRemaining = 0f)
    {
        float height = stance == CharacterStance.Crouched ? config.Shape.CrouchedHeight : config.Shape.StandingHeight;
        float centreY = feet.Y + height / 2f + config.Shape.ContactSkin;
        return new CharacterMotion(controlledVelocity, externalVelocity, true, stance, 0f, coyoteRemaining, 0f, false, 0,
            Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, centreY, centreY, 0, 0);
    }

    private static CharacterStepReceipt StepOnce(
        IEngineContext engine,
        SpatialSession session,
        CharacterControllerConfig config,
        Vector3 feet,
        CharacterMotion motion,
        ReadOnlyMemory<CharacterObstacle> obstacles = default)
    {
        float height = motion.Stance == CharacterStance.Crouched ? config.Shape.CrouchedHeight : config.Shape.StandingHeight;
        Vector3 centre = feet + Vector3.UnitY * (height / 2f + config.Shape.ContactSkin);
        return engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
            session, centre, motion, default, obstacles, ReadOnlyMemory<CharacterMeshInstance>.Empty, config,
            new CharacterControllerCommand(default, Vector2.Zero, 0f, false, false, motion.Stance == CharacterStance.Crouched,
                Vector3.Zero, Vector3.Zero, Step, motion.LastCommandSequence + 1)));
    }

    private static EngineCallException AssertUnresolvedPenetration(
        IEngineContext engine,
        SpatialSession session,
        CharacterControllerConfig config,
        Vector3 feet,
        CharacterMotion motion,
        ReadOnlyMemory<CharacterObstacle> obstacles = default)
    {
        EngineCallException failure = Assert.Throws<EngineCallException>(() => StepOnce(engine, session, config, feet, motion, obstacles));
        Assert.True(BodyRecovery.IsUnresolvedPenetration(failure), $"Expected unresolved penetration, got: {failure.Message}");
        return failure;
    }
}

[Collection(ByThemselves.Name)]
public sealed class BodyRecoveryAllocationTests
{
    [Fact]
    public void Healthy_step_recording_allocates_nothing()
    {
        BodyRecovery recovery = new();
        Spot spot = new("room", new(1f, 0f, 2f), .5f);
        BodySize body = new(.3f, 1.8f);

        for (int i = 0; i < 30; i++) recovery.NoteHealthy(spot, body, CharacterStance.Standing, grounded: true);

        int zeroCount = 0;
        const int samples = 120;
        for (int i = 0; i < samples; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            recovery.NoteHealthy(spot, body, CharacterStance.Standing, grounded: true);
            if (GC.GetAllocatedBytesForCurrentThread() - before == 0) zeroCount++;
        }
        Assert.True(zeroCount > samples / 2, $"Only {zeroCount}/{samples} healthy notes allocated 0 bytes.");
    }
}
