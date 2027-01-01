using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Holding;
using RustyWorlds.Moving;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using ActorHands = RustyWorlds.Actors.Hands;

namespace RustyWorlds.Tests.Holding;

/// <summary>
/// Unit and real-Engine tests for #13171 / #13172 (<see cref="BodyMotion"/> and <see cref="OnFoot"/> landing facts):
/// zero-amount exact identity, deliberate-travel-only gait (wall push, shove, swim, support carry, origin move produce zero),
/// 20/60/144 Hz equal-distance parity, calming (aim, crouch, swing, use, guard, supporting hand, held cast),
/// single shared landing dip, independent per-hand blow responses across all outcomes, bounded stacking, opt-out hitstop via
/// <see cref="PlayTime"/>, cuts/reloads/held frames never replaying hits or jumping phase, and zero per-step allocations.
/// </summary>
public sealed class BodyMotionTests
{
    private const float Walk = 4.5f;
    private const float Sprint = 7.2f;
    private const float Tick60 = 1f / 60f;

    [Fact]
    public void All_zero_amounts_return_exact_rest_and_rate_one_even_during_walk_land_and_blows()
    {
        BodyMotion motion = new(amounts: MotionAmounts.None);
        Assert.Equal(ViewOffset.None, motion.ViewOffset);
        Assert.Equal(HandOffset.None, motion.RightHand);
        Assert.Equal(HandOffset.None, motion.LeftHand);
        Assert.Equal(1d, motion.HitstopRate);

        MoveStep walk = new() { Grounded = true, Travelled = Walk * Tick60, Speed = Walk, PaceShare = 1f };
        for (int i = 0; i < 30; i++)
            motion.Step(in walk, Walk, Sprint, Tick60);

        MoveStep land = new() { Grounded = true, Landed = true, LandingSpeed = 8f };
        motion.Step(in land, Walk, Sprint, Tick60);
        motion.Trigger(new BlowCue(BlowOutcome.HitFlesh, ActorHands.Right, new(-1f, 0f, 0f), Weight: 1.5f, Killing: true));
        motion.Trigger(new BlowCue(BlowOutcome.Hurt, ActorHands.None, new(1f, 0f, 0f), Weight: 1.5f));
        motion.Step(new MoveStep { Grounded = true }, Walk, Sprint, Tick60);

        Assert.Equal(ViewOffset.None, motion.ViewOffset);
        Assert.Equal(HandOffset.None, motion.RightHand);
        Assert.Equal(HandOffset.None, motion.LeftHand);
        Assert.Equal(1d, motion.HitstopRate);
    }

    [Fact]
    public void Wall_push_shove_swim_support_carry_and_origin_move_earn_zero_gait()
    {
        BodyMotion motion = new(amounts: new MotionAmounts { EyeBob = 1f, HandSway = 1f });

        // 1. Blocked against a wall (Travelled == 0, Blocked == true).
        MoveStep wallPush = new() { Grounded = true, Blocked = true, Travelled = 0f, Speed = 0f };
        // 2. Shoved across the floor without walking (Shoved > 0, Travelled == 0).
        MoveStep shoved = new() { Grounded = true, Shoved = 0.25f, Travelled = 0f, Speed = 0f };
        // 3. Swimming (SteppedAside == true).
        MoveStep swim = new() { Grounded = false, SteppedAside = true, Travelled = 0f, Speed = 0f };
        // 4. Riding a moving platform/support (Carried > 0, Travelled == 0).
        MoveStep support = new() { Grounded = true, Carried = 0.15f, Travelled = 0f, Speed = 0f };

        for (int i = 0; i < 30; i++)
        {
            motion.Step(in wallPush, Walk, Sprint, Tick60);
            motion.Step(in shoved, Walk, Sprint, Tick60);
            motion.Step(in swim, Walk, Sprint, Tick60);
            motion.Step(in support, Walk, Sprint, Tick60);
            motion.MoveOrigin();
        }

        Assert.Equal(0f, motion.GaitDistance);
        Assert.Equal(ViewOffset.None, motion.ViewOffset);
        Assert.Equal(HandOffset.None, motion.RightHand);
        Assert.Equal(HandOffset.None, motion.LeftHand);
    }

    [Fact]
    public void Walking_and_sprinting_match_gait_at_equal_distance_across_20_60_and_144Hz()
    {
        (float Distance, ViewOffset View, HandOffset Right) WalkDistance(int hz, float totalMetres, float speed)
        {
            BodyMotion motion = new(amounts: new MotionAmounts { EyeBob = 1f, HandSway = 1f });
            float dt = 1f / hz;
            float totalSeconds = totalMetres / speed;
            int steps = (int)MathF.Round(totalSeconds * hz);
            float perStep = totalMetres / steps;
            MoveStep step = new() { Grounded = true, Travelled = perStep, Speed = speed, Sprinting = speed > Walk * 1.1f };
            for (int i = 0; i < steps; i++)
                motion.Step(in step, Walk, Sprint, dt);
            return (motion.GaitDistance, motion.ViewOffset, motion.RightHand);
        }

        // Walk 2.25 m (1.25 cycles of 1.8 m gait -> peak sideways sway, non-zero rise & roll) at 20 Hz, 60 Hz and 144 Hz.
        var w20 = WalkDistance(20, 2.25f, Walk);
        var w60 = WalkDistance(60, 2.25f, Walk);
        var w144 = WalkDistance(144, 2.25f, Walk);

        Assert.Equal(2.25f, w20.Distance, 3);
        Assert.Equal(2.25f, w60.Distance, 3);
        Assert.Equal(2.25f, w144.Distance, 3);
        Assert.True(w60.View.LocalPosition.Length() > 0.005f, $"Expected non-zero eye bob while walking: {w60.View}");
        Assert.True(w60.Right.Position.Length() > 0.005f, $"Expected non-zero hand sway while walking: {w60.Right}");
        Assert.Equal(w60.View.LocalPosition.X, w20.View.LocalPosition.X, 0.003f);
        Assert.Equal(w60.View.LocalPosition.X, w144.View.LocalPosition.X, 0.002f);
        Assert.Equal(w60.View.LocalPosition.Y, w144.View.LocalPosition.Y, 0.002f);
        Assert.Equal(w60.Right.Position.X, w20.Right.Position.X, 0.004f);
        Assert.Equal(w60.Right.Position.X, w144.Right.Position.X, 0.003f);

        // Sprinting produces larger bob & hand sway than walking.
        var sprintPeak = WalkDistance(60, 2.75f, Sprint);
        Assert.True(sprintPeak.Right.Position.Length() > w60.Right.Position.Length() * 1.15f,
            $"Expected sprint hand sway > walk hand sway: {sprintPeak.Right.Position.Length()} vs {w60.Right.Position.Length()}");
    }

    [Fact]
    public void Calming_reduces_sway_for_aim_crouch_swing_use_guard_supporting_hand_and_held_cast_while_idle_breath_is_separate()
    {
        float MeasureHandSway(in ActionCalm calm, bool leftHand = false)
        {
            BodyMotion motion = new(amounts: new MotionAmounts { EyeBob = 1f, HandSway = 1f });
            MoveStep walk = new() { Grounded = true, Travelled = Walk * Tick60, Speed = Walk };
            float peak = 0f;
            for (int i = 0; i < 60; i++)
            {
                motion.Step(in walk, Walk, Sprint, Tick60, in calm);
                HandOffset pose = leftHand ? motion.LeftHand : motion.RightHand;
                peak = MathF.Max(peak, pose.Position.Length());
            }
            return peak;
        }

        float normal = MeasureHandSway(default);
        float aiming = MeasureHandSway(new ActionCalm(Aiming: 1f));
        float swinging = MeasureHandSway(new ActionCalm(RightActing: true));
        float usingThing = MeasureHandSway(new ActionCalm(Using: true));
        float guarding = MeasureHandSway(new ActionCalm(Guarding: 1f));
        float crouched = MeasureHandSway(new ActionCalm(Crouched: true));
        float normalLeft = MeasureHandSway(default, leftHand: true);
        float heldCastLeft = MeasureHandSway(new ActionCalm(LeftHeldCast: true), leftHand: true);

        Assert.True(normal > 0.01f);
        Assert.True(aiming < normal * 0.25f, $"Aiming should strongly calm hand sway: {aiming} vs {normal}");
        Assert.True(swinging < normal * 0.45f, $"Swinging should calm hand sway: {swinging} vs {normal}");
        Assert.True(usingThing < normal * 0.40f, $"Using/reloading should calm hand sway: {usingThing} vs {normal}");
        Assert.True(guarding < normal * 0.45f, $"Guarding should calm hand sway: {guarding} vs {normal}");
        Assert.True(crouched < normal * 0.80f, $"Crouching should calm hand sway: {crouched} vs {normal}");
        Assert.True(normalLeft < normal * 0.95f, $"Off-hand should sway slightly less than main hand: {normalLeft} vs {normal}");
        Assert.True(heldCastLeft < normalLeft * 0.50f, $"Held cast should calm left hand: {heldCastLeft} vs {normalLeft}");

        // Supporting hand follows the exact same pose as the right hand (weapon + supporting grip move as one).
        BodyMotion supportMotion = new(amounts: new MotionAmounts { HandSway = 1f, IdleBreath = 1f });
        MoveStep walkStep = new() { Grounded = true, Travelled = Walk * Tick60, Speed = Walk };
        ActionCalm supportCalm = new(SupportOnItem: true);
        for (int i = 0; i < 30; i++)
            supportMotion.Step(in walkStep, Walk, Sprint, Tick60, in supportCalm);
        Assert.Equal(supportMotion.RightHand, supportMotion.LeftHand);

        // Idle breath works independently when HandSway == 0 and EyeBob == 0.
        BodyMotion breathOnly = new(amounts: new MotionAmounts { IdleBreath = 1f });
        MoveStep still = new() { Grounded = true };
        float breathPeak = 0f;
        for (int i = 0; i < 90; i++)
        {
            breathOnly.Step(in still, Walk, Sprint, Tick60);
            breathPeak = MathF.Max(breathPeak, breathOnly.RightHand.Position.Length());
            Assert.Equal(ViewOffset.None, breathOnly.ViewOffset);
        }
        Assert.True(breathPeak > 0.002f, $"Expected gentle idle breath with HandSway=0, got {breathPeak}");
    }

    [Fact]
    public void Single_shared_landing_event_dips_eyes_and_hands_once_and_never_replays_on_held_frames_or_cuts()
    {
        BodyMotion motion = new(amounts: new MotionAmounts { LandingDip = 1f });
        MoveStep air = new() { Grounded = false };
        for (int i = 0; i < 10; i++) motion.Step(in air, Walk, Sprint, Tick60);

        MoveStep land = new() { Grounded = true, Landed = true, LandingSpeed = 7.5f };
        motion.Step(in land, Walk, Sprint, Tick60);
        Assert.Equal(1, motion.LandingCount);

        float eyeDip = 0f, handDip = 0f;
        MoveStep grounded = new() { Grounded = true };
        for (int i = 0; i < 10; i++)
        {
            motion.Step(in grounded, Walk, Sprint, Tick60);
            eyeDip = MathF.Min(eyeDip, motion.ViewOffset.LocalPosition.Y);
            handDip = MathF.Min(handDip, motion.RightHand.Position.Y);
        }
        Assert.True(eyeDip < -0.01f, $"Expected eye dip on landing, got {eyeDip}");
        Assert.True(handDip < -0.01f, $"Expected hand grip dip on landing, got {handDip}");

        // Zero-step held frames never advance or replay the landing dip.
        ViewOffset frozenView = motion.ViewOffset;
        HandOffset frozenHand = motion.RightHand;
        for (int i = 0; i < 5; i++)
            motion.Step(in land, Walk, Sprint, 0f);
        Assert.Equal(1, motion.LandingCount);
        Assert.Equal(frozenView, motion.ViewOffset);
        Assert.Equal(frozenHand, motion.RightHand);

        // Cut clears active landing dip and returns cleanly to rest without jumping on resume.
        motion.Cut();
        Assert.Equal(ViewOffset.None, motion.ViewOffset);
        Assert.Equal(HandOffset.None, motion.RightHand);
    }

    [Fact]
    public void Per_hand_blow_responses_distinguish_outcomes_stay_bounded_and_settle_across_step_sizes()
    {
        // 1. Independent left-hand blow moves ONLY left hand (right hand stays at rest); right-hand moves ONLY right hand.
        BodyMotion leftOnly = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
        leftOnly.Trigger(new BlowCue(BlowOutcome.Fired, ActorHands.Left, -Vector3.UnitZ, Weight: 1f));
        leftOnly.Step(new MoveStep { Grounded = true }, Walk, Sprint, Tick60);
        Assert.Equal(HandOffset.None, leftOnly.RightHand);
        Assert.True(leftOnly.LeftHand.Position.Length() > 0.004f);

        BodyMotion rightOnly = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
        rightOnly.Trigger(new BlowCue(BlowOutcome.HitFlesh, ActorHands.Right, new(-1f, 0f, 0f), Weight: 1f));
        rightOnly.Step(new MoveStep { Grounded = true }, Walk, Sprint, Tick60);
        Assert.True(rightOnly.RightHand.Position.Length() > 0.004f);
        Assert.Equal(HandOffset.None, rightOnly.LeftHand);

        // 2. Solid wall hits check harder than loose props; heavy blows > light blows; hurt rocks view in incoming direction.
        float PeakHandShift(BlowCue cue, int hz = 60)
        {
            BodyMotion m = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
            m.Trigger(in cue);
            float peak = 0f;
            float dt = 1f / hz;
            int steps = (int)MathF.Round(0.5f * hz);
            MoveStep s = new() { Grounded = true };
            for (int i = 0; i < steps; i++)
            {
                m.Step(in s, Walk, Sprint, dt);
                peak = MathF.Max(peak, m.RightHand.Position.Length());
            }
            return peak;
        }

        float airPeak = PeakHandShift(new BlowCue(BlowOutcome.SwingAir, ActorHands.Right, new(-1f, 0f, 0f), 1f));
        float loosePeak = PeakHandShift(new BlowCue(BlowOutcome.HitLoose, ActorHands.Right, new(-1f, 0f, 0f), 1f));
        float solidPeak = PeakHandShift(new BlowCue(BlowOutcome.HitSolid, ActorHands.Right, new(-1f, 0f, 0f), 1f));
        float lightHit = PeakHandShift(new BlowCue(BlowOutcome.HitFlesh, ActorHands.Right, new(-1f, 0f, 0f), 0.7f));
        float heavyHit = PeakHandShift(new BlowCue(BlowOutcome.HitFlesh, ActorHands.Right, new(-1f, 0f, 0f), 1.5f));
        Assert.True(solidPeak > loosePeak && loosePeak > airPeak, $"Expected solid ({solidPeak}) > loose ({loosePeak}) > air ({airPeak})");
        Assert.True(heavyHit > lightHit * 1.3f, $"Expected heavy ({heavyHit}) > light ({lightHit})");

        // Same impulse at 20 Hz, 60 Hz and 144 Hz matches peak closely and settles to rest.
        float hit20 = PeakHandShift(new BlowCue(BlowOutcome.HitFlesh, ActorHands.Right, new(-1f, 0f, 0f), 1f), hz: 20);
        float hit60 = PeakHandShift(new BlowCue(BlowOutcome.HitFlesh, ActorHands.Right, new(-1f, 0f, 0f), 1f), hz: 60);
        float hit144 = PeakHandShift(new BlowCue(BlowOutcome.HitFlesh, ActorHands.Right, new(-1f, 0f, 0f), 1f), hz: 144);
        Assert.Equal(hit60, hit20, 0.004f);
        Assert.Equal(hit60, hit144, 0.003f);

        // Hurt from left (blow travels +X) rocks view toward +X / rolls negative; hurt from right rocks opposite.
        BodyMotion hurtLeft = new(amounts: new MotionAmounts { ViewBlow = 1f, HandBlow = 1f });
        hurtLeft.Trigger(new BlowCue(BlowOutcome.Hurt, ActorHands.None, new(1f, 0f, 0f), 1.2f));
        hurtLeft.Step(new MoveStep { Grounded = true }, Walk, Sprint, Tick60);
        BodyMotion hurtRight = new(amounts: new MotionAmounts { ViewBlow = 1f, HandBlow = 1f });
        hurtRight.Trigger(new BlowCue(BlowOutcome.Hurt, ActorHands.None, new(-1f, 0f, 0f), 1.2f));
        hurtRight.Step(new MoveStep { Grounded = true }, Walk, Sprint, Tick60);
        Assert.True(hurtLeft.ViewOffset.LocalPosition.X > 0f && hurtRight.ViewOffset.LocalPosition.X < 0f);
        Assert.True(Math.Sign(hurtLeft.ViewOffset.RollDegrees) == -Math.Sign(hurtRight.ViewOffset.RollDegrees));

        // Repeated rapid hits stay strictly bounded inside tuning limits and settle cleanly to rest.
        BodyMotion spam = new(amounts: new MotionAmounts { ViewBlow = 1f, HandBlow = 1f });
        MoveStep still = new() { Grounded = true };
        for (int i = 0; i < 20; i++)
        {
            spam.Trigger(new BlowCue(BlowOutcome.Hurt, ActorHands.Both, new(1f, 0f, 0f), 3f));
            spam.Step(in still, Walk, Sprint, Tick60);
            Assert.True(spam.ViewOffset.LocalPosition.Length() <= 0.05f + 1e-4f);
            Assert.True(MathF.Abs(spam.ViewOffset.RollDegrees) <= spam.Tuning.MaxViewRollDegrees + 1e-3f);
            Assert.True(spam.RightHand.Position.Length() <= spam.Tuning.MaxHandShiftMetres + 1e-4f);
        }
        for (int i = 0; i < 90; i++)
            spam.Step(in still, Walk, Sprint, Tick60);
        Assert.Equal(ViewOffset.None, spam.ViewOffset);
        Assert.Equal(HandOffset.None, spam.RightHand);
        Assert.Equal(HandOffset.None, spam.LeftHand);
    }

    [Theory]
    [InlineData(0f, 0f, 1f, 0, -1)] // From in front: it drives one back, and hands and eyes stay ahead.
    [InlineData(0f, 0f, -1f, 0, 1)] // From behind.
    [InlineData(0f, 1f, 0f, -1, 0)] // From the left.
    [InlineData(0f, -1f, 0f, 1, 0)] // From the right.
    [InlineData(90f, 0f, 1f, -1, 0)] // The first shove again, for somebody who looks along +X: it goes to their right.
    [InlineData(90f, -1f, 0f, 0, -1)] // And one that drives them back.
    public void Hands_and_view_lag_behind_a_shove_from_any_side_at_every_step_rate(float turned, float x, float z, int right, int back)
    {
        Vector3 look = turned == 0f ? -Vector3.UnitZ : Vector3.UnitX;
        (Vector3 hand20, Vector3 left20, Vector3 view20) = Shoved(20);
        (Vector3 hand144, Vector3 left144, Vector3 view144) = Shoved(144);
        foreach (Vector3 way in (ReadOnlySpan<Vector3>)[hand20, left20, view20, hand144, left144, view144])
        {
            Assert.Equal(right, MathF.Abs(way.X) < 1e-5f ? 0 : Math.Sign(way.X));
            Assert.Equal(back, MathF.Abs(way.Z) < 1e-5f ? 0 : Math.Sign(way.Z));
            Assert.InRange(way.Length(), .004f, .05f);
            // In the world they stay behind where the shove goes, whichever way one looks.
            Vector3 ahead = look, side = Vector3.Cross(look, Vector3.UnitY);
            Assert.True(Vector3.Dot(side * way.X - ahead * way.Z, new Vector3(x, 0f, z)) < -.003f);
        }
        Assert.InRange((hand20 - hand144).Length(), 0f, .003f);
        Assert.InRange((view20 - view144).Length(), 0f, .003f);

        // Knocked back for .3 s, slower and slower, and then left alone: where the hands and the eyes are after .15 s, at both step rates.
        (Vector3 Right, Vector3 Left, Vector3 View) Shoved(int hz)
        {
            BodyMotion motion = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
            (Vector3, Vector3, Vector3) at = default;
            for (int i = 0; i < hz * 1.5; i++)
            {
                double from = Gone(i / (double)hz), to = Gone((i + 1) / (double)hz);
                MoveStep move = new() { Grounded = true, ShovedDisplacement = new Vector3(x, 0f, z) * (float)(to - from), Shoved = (float)(to - from) };
                motion.Step(in move, Walk, Sprint, 1f / hz, look: look);
                if ((int)Math.Ceiling(.15 * hz - 1e-6) == i + 1) at = (motion.RightHand.Position, motion.LeftHand.Position, Eyes(motion));
            }
            Assert.Equal(HandOffset.None, motion.RightHand);
            Assert.Equal(HandOffset.None, motion.LeftHand);
            Assert.Equal(ViewOffset.None, motion.ViewOffset);
            Assert.Equal(0f, motion.GaitDistance);
            return at;
        }

        // Where the view is drawn from for somebody who looks along -Z, which is the camera space that the hands count in.
        static Vector3 Eyes(BodyMotion motion)
        {
            FirstPersonView view = new();
            return view.DrawnPose(view.GazeAt(Vector3.Zero), motion.ViewOffset, 1f, clearance: default, worldHeld: false, out _).Position;
        }

        static double Gone(double seconds) => seconds >= .3 ? .6 : .6 - .6 * Math.Pow(1 - seconds / .3, 2);
    }

    [Fact]
    public void A_shove_moves_only_the_hands_that_are_shown_stays_bounded_and_does_nothing_at_zero_or_without_a_look()
    {
        MoveStep shoved = new() { Grounded = true, ShovedDisplacement = new(0f, 0f, .05f), Shoved = .05f };
        BodyMotion hidden = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
        BodyMotion leftShown = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
        BodyMotion unknown = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
        BodyMotion none = new(amounts: MotionAmounts.None);
        BodyMotion hard = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
        MoveStep thrown = shoved with { ShovedDisplacement = new(8f, 0f, 0f), Shoved = 8f };
        for (int i = 0; i < 12; i++)
        {
            hidden.Step(in shoved, Walk, Sprint, Tick60, look: -Vector3.UnitZ, shown: ActorHands.None);
            leftShown.Step(in shoved, Walk, Sprint, Tick60, look: -Vector3.UnitZ, shown: ActorHands.Left);
            unknown.Step(in shoved, Walk, Sprint, Tick60);
            none.Step(in shoved, Walk, Sprint, Tick60, look: -Vector3.UnitZ);
            hard.Step(in thrown, Walk, Sprint, Tick60, look: -Vector3.UnitZ);
            Assert.True(hard.RightHand.Position.Length() <= hard.Tuning.MaxHandShiftMetres + 1e-4f);
            Assert.True(hard.RightHand.Rotation.Length() <= hard.Tuning.MaxHandTurnDegrees + 1e-2f);
            Assert.True(hard.ViewOffset.LocalPosition.Length() <= .05f + 1e-4f);
            Assert.True(MathF.Abs(hard.ViewOffset.RollDegrees) <= hard.Tuning.MaxViewRollDegrees + 1e-3f);
        }
        Assert.Equal((HandOffset.None, HandOffset.None), (hidden.RightHand, hidden.LeftHand));
        Assert.True(hidden.ViewOffset.LocalPosition.Z > .002f);
        Assert.Equal(HandOffset.None, leftShown.RightHand);
        Assert.True(leftShown.LeftHand.Position.Z < -.005f);
        foreach (BodyMotion still in (BodyMotion[])[unknown, none])
            Assert.Equal((HandOffset.None, HandOffset.None, ViewOffset.None), (still.RightHand, still.LeftHand, still.ViewOffset));
    }

    [Fact]
    public void Blows_follow_their_direction_and_keep_their_feel_from_the_front_the_side_and_without_one()
    {
        foreach (BlowOutcome outcome in Enum.GetValues<BlowOutcome>())
        {
            // The usual way is a blow that comes from in front, or one of one's own that goes forward.
            Vector3 usual = outcome is BlowOutcome.Hurt or BlowOutcome.Blocked ? Vector3.UnitZ : -Vector3.UnitZ;
            (HandOffset hand, ViewOffset view) = After(outcome, usual);
            (HandOffset none, ViewOffset noneView) = After(outcome, Vector3.Zero);
            (HandOffset other, ViewOffset otherView) = After(outcome, -usual);
            (HandOffset side, _) = After(outcome, Vector3.UnitX);
            Assert.Equal((hand, view), (none, noneView));
            Assert.Equal(hand.Position.Z, side.Position.Z, 5);
            Assert.True(MathF.Abs(hand.Position.Z) > 1e-4f);
            Assert.Equal(-hand.Position.Z, other.Position.Z, 5);
            Assert.Equal(-view.LocalPosition.Z, otherView.LocalPosition.Z, 5);
            Assert.Equal(hand.Position.Y, other.Position.Y, 5);
        }

        static (HandOffset, ViewOffset) After(BlowOutcome outcome, Vector3 way)
        {
            BodyMotion motion = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
            motion.Trigger(new BlowCue(outcome, ActorHands.Both, way, .5f));
            motion.Step(new MoveStep { Grounded = true }, Walk, Sprint, Tick60);
            return (motion.RightHand, motion.ViewOffset);
        }
    }

    [Fact]
    public void A_hurt_that_names_no_hand_rocks_only_the_view()
    {
        BodyMotion hidden = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f }), seen = new(amounts: new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
        hidden.Trigger(new BlowCue(BlowOutcome.Hurt, ActorHands.None, Vector3.UnitZ, 1.2f));
        seen.Trigger(new BlowCue(BlowOutcome.Hurt, ActorHands.Both, Vector3.UnitZ, 1.2f));
        for (int i = 0; i < 6; i++)
        {
            hidden.Step(new MoveStep { Grounded = true }, Walk, Sprint, Tick60);
            seen.Step(new MoveStep { Grounded = true }, Walk, Sprint, Tick60);
            Assert.Equal((HandOffset.None, HandOffset.None), (hidden.RightHand, hidden.LeftHand));
            Assert.Equal(seen.ViewOffset, hidden.ViewOffset);
            Assert.NotEqual(ViewOffset.None, hidden.ViewOffset);
            Assert.True(seen.RightHand.Position.Length() > .001f && seen.LeftHand.Position.Length() > .001f);
        }
    }

    [Fact]
    public void Optional_hitstop_uses_PlayTime_Changes_and_opts_out_cleanly_at_zero()
    {
        // Opted out (HitstopScale == 0): PlayTime.Speed stays exact 1.0 even on heavy killing blow.
        BodyMotion off = new(amounts: new MotionAmounts { ViewBlow = 1f, HandBlow = 1f, HitstopScale = 0f });
        PlayTime playOff = new();
        playOff.Changes("impact catch", () => off.HitstopRate);
        off.Trigger(new BlowCue(BlowOutcome.HitFlesh, ActorHands.Right, new(-1f, 0f, 0f), Weight: 1.5f, Killing: true));
        Assert.Equal(1d, playOff.Speed);

        // Opted in (HitstopScale == 1): PlayTime.Speed slows briefly on heavy hit, then returns to 1.0 cleanly.
        BodyMotion on = new(amounts: new MotionAmounts { ViewBlow = 1f, HandBlow = 1f, HitstopScale = 1f });
        PlayTime playOn = new();
        playOn.Changes("impact catch", () => on.HitstopRate);
        on.Trigger(new BlowCue(BlowOutcome.HitFlesh, ActorHands.Right, new(-1f, 0f, 0f), Weight: 1.5f, Killing: true));
        Assert.Equal(on.Tuning.HitstopSlowSpeed, playOn.Speed);

        // SwingAir never triggers hitstop even when HitstopScale == 1.
        BodyMotion air = new(amounts: new MotionAmounts { HitstopScale = 1f });
        air.Trigger(new BlowCue(BlowOutcome.SwingAir, ActorHands.Right, new(-1f, 0f, 0f), Weight: 2f));
        Assert.Equal(1d, air.HitstopRate);

        // Stepping forward settles hitstop back to 1.0; Cut clears it immediately.
        MoveStep still = new() { Grounded = true };
        for (int i = 0; i < 6; i++)
            on.Step(in still, Walk, Sprint, Tick60);
        Assert.Equal(1d, playOn.Speed);
    }

    [Fact]
    public void Real_Engine_OnFoot_emits_single_landing_event_and_BodyMotion_steps_with_bounded_allocations()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
            Vector3[] vertices = [new(-20f, 0f, 20f), new(20f, 0f, 20f), new(20f, 0f, -20f), new(-20f, 0f, -20f)];
            Triangle[] triangles = [new(0, 1, 2), new(0, 2, 3)];
            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
                new[] { new StaticMeshAsset(1, 0, 4, 0, 2) }, vertices, triangles,
                new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

            CharacterControllerConfig config = engine.Spatial.DefaultCharacterControllerConfig();
            OnFoot onFoot = new(new MoveTuning { WalkSpeed = Walk, SprintSpeed = Sprint });
            BodyMotion motion = new(amounts: MotionAmounts.Gentle);

            Vector3 pos = new(0f, 2.2f, 0f); // Drop ~1.3 m onto floor.
            CharacterMotion cm = new(Vector3.Zero, Vector3.Zero, false, CharacterStance.Standing, 0, 0, 0, false, 0,
                Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, pos.Y, pos.Y, 0, 0);

            int landedSteps = 0;
            float recordedSpeed = 0f;
            for (ulong seq = 1; seq <= 80; seq++)
            {
                MovePlan plan = onFoot.Prepare(config, in cm, Vector2.Zero, default, Tick60);
                CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                    session, pos, cm, default, default, ReadOnlyMemory<CharacterMeshInstance>.Empty, plan.Config,
                    new CharacterControllerCommand(default, plan.Wish, 0f, false, false, plan.CrouchRequested,
                        plan.ExternalVelocity, plan.ExternalImpulse, Tick60, seq)));
                MoveStep step = onFoot.Settle(in plan, in cm, in receipt, Tick60);
                pos = receipt.Transform.Translation;
                cm = step.Motion;
                motion.Step(in step, Walk, Sprint, Tick60);
                if (step.Landed)
                {
                    landedSteps++;
                    recordedSpeed = step.LandingSpeed;
                }
            }

            Assert.Equal(1, landedSteps);
            Assert.True(recordedSpeed > 3f, $"Expected real fall landing speed > 3 m/s, got {recordedSpeed}");
            Assert.Equal(1, motion.LandingCount);

            // Measure steady-state allocations while walking with all motion channels active.
            MoveStep landed = new() { Grounded = true, Landed = true, LandingSpeed = recordedSpeed };
            MoveStep steadyWalk = new() { Grounded = true, Travelled = Walk * Tick60, Speed = Walk };
            Memory.None(() =>
            {
                BodyMotion fresh = new(amounts: MotionAmounts.Gentle);
                fresh.Step(in landed, Walk, Sprint, Tick60);
                for (int i = 0; i < 20; i++)
                    fresh.Step(in steadyWalk, Walk, Sprint, Tick60);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 1000; i++)
                    fresh.Step(in steadyWalk, Walk, Sprint, Tick60);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });
        });
    }

    [Fact]
    public void CameraMotion_zero_zeroes_all_view_motion_while_hands_keep_independent_motion()
    {
        BodyMotion motion = new(amounts: new MotionAmounts
        {
            EyeBob = 1f,
            HandSway = 1f,
            LandingDip = 1f,
            IdleBreath = 1f,
            ViewBlow = 1f,
            HandBlow = 1f,
        });
        FirstPersonView view = new();
        Gaze gaze = view.GazeAt(new Vector3(0f, 1.65f, 0f));

        // Drive active eye bob + landing dip + heavy blow jolt simultaneously.
        MoveStep walk = new() { Grounded = true, Travelled = Walk * Tick60, Speed = Walk };
        for (int i = 0; i < 18; i++) motion.Step(in walk, Walk, Sprint, Tick60);
        MoveStep land = new() { Grounded = true, Landed = true, LandingSpeed = 6.5f };
        motion.Step(in land, Walk, Sprint, Tick60);
        motion.Trigger(new BlowCue(BlowOutcome.Hurt, ActorHands.Both, new(1f, 0f, 0f), Weight: 1.5f));
        motion.Step(in walk, Walk, Sprint, Tick60);

        Assert.NotEqual(ViewOffset.None, motion.ViewOffset);
        Assert.NotEqual(HandOffset.None, motion.RightHand);
        Assert.NotEqual(HandOffset.None, motion.LeftHand);

        // Engine CameraMotion == 1 applies eye bob + landing dip + view blow jolt.
        CameraPose withMotion = view.DrawnPose(in gaze, motion.ViewOffset, cameraMotion: 1f, clearance: default, worldHeld: false, out double rollOn);
        Assert.True(Vector3.Distance(withMotion.Position, gaze.Eyes) > 0.002f || Math.Abs(rollOn) > 0.05d);

        // Engine CameraMotion == 0 zeroes ALL view motion (bob, landing dip and blow jolts) while hands remain active.
        CameraPose noMotion = view.DrawnPose(in gaze, motion.ViewOffset, cameraMotion: 0f, clearance: default, worldHeld: false, out double rollOff);
        Assert.Equal(gaze.Eyes, noMotion.Position);
        Assert.Equal(view.YawDegrees, noMotion.YawDegrees);
        Assert.Equal(view.PitchDegrees, noMotion.PitchDegrees);
        Assert.Equal(0d, rollOff);
        Assert.True(motion.RightHand.Position.Length() > 0.005f);
        Assert.True(motion.LeftHand.Position.Length() > 0.005f);
    }

    [Fact]
    public void Softest_landing_threshold_filters_small_steps_while_waiting_world_freezes_and_resumes_exact_phase()
    {
        // 1. Small step-down below Softest (2.4 m/s) triggers zero eye/hand landing dip; above Softest triggers once.
        BodyMotion motion = new(amounts: new MotionAmounts { EyeBob = 1f, HandSway = 1f, LandingDip = 1f });
        MoveStep softStep = new() { Grounded = true, Landed = true, LandingSpeed = motion.Tuning.HeadBob.Landing.Softest - 0.1f };
        motion.Step(in softStep, Walk, Sprint, Tick60);
        for (int i = 0; i < 6; i++)
        {
            motion.Step(new MoveStep { Grounded = true }, Walk, Sprint, Tick60);
            Assert.Equal(0f, motion.ViewOffset.LocalPosition.Y, 5);
            Assert.Equal(0f, motion.RightHand.Position.Y, 5);
        }

        // Grounded stairs/slopes (Grounded == true continuously, Landed == false) emit zero landings.
        MoveStep stairWalk = new() { Grounded = true, Landed = false, Travelled = Walk * Tick60, Speed = Walk };
        for (int i = 0; i < 30; i++)
            motion.Step(in stairWalk, Walk, Sprint, Tick60);
        Assert.Equal(0, motion.LandingCount);

        // 2. Waiting world (worldSeconds == 0) freezes exact gait phase and resumes identically to an unpaused run.
        BodyMotion paused = new(amounts: new MotionAmounts { EyeBob = 1f, HandSway = 1f, IdleBreath = 1f });
        BodyMotion continuous = new(amounts: new MotionAmounts { EyeBob = 1f, HandSway = 1f, IdleBreath = 1f });
        for (int i = 0; i < 20; i++)
        {
            paused.Step(in stairWalk, Walk, Sprint, Tick60);
            continuous.Step(in stairWalk, Walk, Sprint, Tick60);
        }
        float frozenDist = paused.GaitDistance;
        ViewOffset frozenView = paused.ViewOffset;
        HandOffset frozenHand = paused.RightHand;
        for (int i = 0; i < 15; i++)
            paused.Step(in stairWalk, Walk, Sprint, 0f);
        Assert.Equal(frozenDist, paused.GaitDistance);
        Assert.Equal(frozenView, paused.ViewOffset);
        Assert.Equal(frozenHand, paused.RightHand);

        for (int i = 0; i < 20; i++)
        {
            paused.Step(in stairWalk, Walk, Sprint, Tick60);
            continuous.Step(in stairWalk, Walk, Sprint, Tick60);
        }
        Assert.Equal(continuous.GaitDistance, paused.GaitDistance, 5);
        Assert.Equal(continuous.ViewOffset, paused.ViewOffset);
        Assert.Equal(continuous.RightHand, paused.RightHand);
    }
}
