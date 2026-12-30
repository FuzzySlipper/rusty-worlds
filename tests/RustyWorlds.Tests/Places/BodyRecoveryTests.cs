using System.Numerics;
using Rusty.Engine;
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
