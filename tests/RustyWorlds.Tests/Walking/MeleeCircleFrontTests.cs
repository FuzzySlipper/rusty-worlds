using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Opt-in front-facing melee slot preference (#13006) on <see cref="MeleeCircle"/>: prefers a free reachable slot in
/// front of the target when picking a new slot, never shuffles an already-held slot when the target turns, falls back
/// when the front is full or blocked, and is bit-for-bit identical when off.
/// </summary>
public sealed class MeleeCircleFrontTests
{
    private static readonly MeleeCircleTuning BaseTuning = new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2f, KeepPace: .75f, PatienceSeconds: 4f);
    private static readonly MeleeCircleTuning FrontTuning = BaseTuning with { PreferInFront = true };
    private static readonly MeleeBody Target = new(1, Vector3.Zero, .25f);
    private const float Reach = 1.5f;
    private const float Body = .4f;

    private static MeleeBody At(ulong id, float angleDegrees, float distance) =>
        new(id, new Vector3(MathF.Cos(angleDegrees * MathF.PI / 180f), 0f, MathF.Sin(angleDegrees * MathF.PI / 180f)) * distance, Body);

    private static float ForwardDot(Vector3 slotPoint, Vector3 targetFeet, Vector3 forward)
    {
        Vector2 toSlot = Vector2.Normalize(new(slotPoint.X - targetFeet.X, slotPoint.Z - targetFeet.Z));
        Vector2 fwd = Vector2.Normalize(new(forward.X, forward.Z));
        return Vector2.Dot(toSlot, fwd);
    }

    [Theory]
    [InlineData(180f)]
    [InlineData(150f)]
    [InlineData(-140f)]
    [InlineData(25f)]
    public void Picking_a_new_slot_with_PreferInFront_takes_a_free_slot_in_front_of_the_target(float approachDegrees)
    {
        MeleeCircle circle = new(FrontTuning, (_, _, _) => true);
        Vector3 forward = Vector3.UnitX; // target faces +X (0 degrees)
        MeleeTurn turn = circle.Claim(new(At(100, approachDegrees, 4f), Target, Reach, InReach: false, Step: 1, Seconds: 1f / 60f)
        {
            TargetForward = forward,
        });

        Assert.Equal(MeleeTurnKind.Slot, turn.Kind);
        Assert.True(ForwardDot(turn.Point, Target.Feet, forward) > 0f,
            $"Expected a slot in front of target (+X) for approach {approachDegrees}°, got {turn.Point}.");
    }

    [Fact]
    public void An_already_held_slot_is_never_shuffled_when_the_target_turns_around()
    {
        MeleeCircle circle = new(FrontTuning, (_, _, _) => true);
        MeleeBody attacker = At(100, 20f, 4f);

        // Target initially faces +X: attacker picks front slot at +20°.
        MeleeTurn initial = circle.Claim(new(attacker, Target, Reach, InReach: false, Step: 1, Seconds: 1f / 60f)
        {
            TargetForward = Vector3.UnitX,
        });
        Assert.Equal(MeleeTurnKind.Slot, initial.Kind);
        Assert.True(ForwardDot(initial.Point, Target.Feet, Vector3.UnitX) > 0.9f);

        // Target rotates 180° to face -X (attacker's held slot is now behind target): held slot MUST NOT move.
        for (ulong step = 2; step <= 60; step++)
        {
            MeleeTurn kept = circle.Claim(new(attacker, Target, Reach, InReach: true, Step: step, Seconds: 1f / 60f)
            {
                TargetForward = -Vector3.UnitX,
            });
            Assert.Equal(MeleeTurnKind.Slot, kept.Kind);
            Assert.Equal(initial.Point, kept.Point);
        }
    }

    [Fact]
    public void Falls_back_to_behind_slots_when_all_front_slots_are_taken_or_blocked_by_walls()
    {
        // Case 1: Front hemisphere completely filled, 6th attacker falls back to behind slot.
        MeleeCircle open = new(FrontTuning with { Slots = 6 }, (_, _, _) => true);
        Vector3 forward = Vector3.UnitX;
        MeleeTurn[] turns = new MeleeTurn[6];
        for (int i = 0; i < 6; i++)
        {
            turns[i] = open.Claim(new(At(100 + (ulong)i, 180f + (i % 2 == 0 ? 1 : -1) * (i * 5f), 4f), Target, Reach, InReach: false, Step: 1, Seconds: 1f / 60f)
            {
                TargetForward = forward,
            });
            Assert.Equal(MeleeTurnKind.Slot, turns[i].Kind);
        }
        int inFront = turns.Count(t => ForwardDot(t.Point, Target.Feet, forward) > 0f);
        int behind = turns.Count(t => ForwardDot(t.Point, Target.Feet, forward) <= 0f);
        Assert.True(inFront >= 4, $"Expected front hemisphere to fill first, got {inFront} in front.");
        Assert.True(behind >= 1, "Expected overflow slot to fall back behind target once front is full.");

        // Case 2: Corridor along X where front (+X) is unreachable from behind (-X) due to side walls.
        MeleeCircle corridor = new(FrontTuning, (target, place, _) => MathF.Abs(place.Z - target.Feet.Z) < .3f);
        MeleeTurn fallback = corridor.Claim(new(At(200, 180f, 4f), Target, Reach, InReach: false, Step: 1, Seconds: 1f / 60f)
        {
            TargetForward = Vector3.UnitX,
        });
        Assert.Equal(MeleeTurnKind.Slot, fallback.Kind);
        Assert.True(fallback.Point.X < 0f, $"Expected fallback to reachable -X corridor slot, got {fallback.Point}.");
    }

    [Fact]
    public void Off_by_default_or_null_forward_is_bit_for_bit_identical_to_baseline()
    {
        MeleeCircle baseline = new(BaseTuning, (_, _, _) => true);
        MeleeCircle withForwardOff = new(BaseTuning, (_, _, _) => true);
        MeleeCircle onButNullForward = new(FrontTuning, (_, _, _) => true);
        MeleeCircle onButVerticalForward = new(FrontTuning, (_, _, _) => true);

        for (ulong step = 1; step <= 20; step++)
        {
            for (int i = 0; i < 8; i++)
            {
                MeleeBody body = At(100 + (ulong)i, 120f + i * 23f, 2f + (i % 3));
                bool inReach = i % 3 == 0;
                MeleeTurn a = baseline.Claim(new(body, Target, Reach, inReach, step, 1f / 60f));
                MeleeTurn b = withForwardOff.Claim(new(body, Target, Reach, inReach, step, 1f / 60f) { TargetForward = Vector3.UnitX });
                MeleeTurn c = onButNullForward.Claim(new(body, Target, Reach, inReach, step, 1f / 60f) { TargetForward = null });
                MeleeTurn d = onButVerticalForward.Claim(new(body, Target, Reach, inReach, step, 1f / 60f) { TargetForward = Vector3.UnitY });
                Assert.Equal(a, b);
                Assert.Equal(a, c);
                Assert.Equal(a, d);
            }
        }
    }

    [Fact]
    public void PreferInFront_allocates_zero_bytes_in_steady_state()
    {
        MeleeCircle circle = new(FrontTuning, (_, _, _) => true);
        Vector3 forward = Vector3.UnitX;
        ulong step = 0;

        void Tick()
        {
            step++;
            for (int i = 0; i < 40; i++)
            {
                circle.Claim(new(At(100 + (ulong)i, 130f + i * 19f, 2f + (i % 5)), Target, Reach, InReach: i % 4 == 0, step, 1f / 60f)
                {
                    TargetForward = forward,
                });
            }
        }

        for (int i = 0; i < 120; i++) Tick();
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 60; i++) Tick(); }));
    }
}
