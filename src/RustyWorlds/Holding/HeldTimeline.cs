using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;

namespace RustyWorlds.Holding;

/// <summary>
/// Small side-effect-free bridge from <see cref="Doing"/>'s real action state to the Engine's <see cref="PhaseTiming"/>,
/// <see cref="ArmClip"/> and 2D sprite frames. For drawing and stowing curves, use Engine <see cref="HeldTimelines.Transition"/> directly.
/// </summary>
public static class HeldTimeline
{
    private const float ReleaseBoundaryTolerance = 1e-5f;

    /// <summary>
    /// Reads <paramref name="doing"/> on <paramref name="hand"/> as an Engine <see cref="PhaseTiming"/> and elapsed seconds.
    /// Returns false when that hand is not in a wind-up, strike or recovery action (free, guard, keeping, flinch, stagger, down).
    /// <para>
    /// For <see cref="Strikes"/> non-lunge <see cref="Attack"/>s, contact/release begins at <see cref="Attack.WindUp"/> and
    /// <see cref="Attack.Lasts"/> is the active commit window. For manual <see cref="Doing.Begin(in BlowTimes)"/> blows and
    /// <see cref="Lunge"/>s, <see cref="BlowTimes.Strike"/> is travel to impact so <see cref="DoingStep.Hits"/> lands at
    /// <see cref="BlowTimes.HitsAt"/> (<c>Back + Holds + Strike</c>).
    /// </para>
    /// </summary>
    public static bool TryPhaseTiming(Doing doing, Hands hand, out PhaseTiming timing, out float elapsed, out MotionPhase phase)
    {
        ArgumentNullException.ThrowIfNull(doing);
        if (doing.Of(hand).Is == DoingIs.Down)
        {
            (timing, elapsed, phase) = (default, 0f, MotionPhase.Windup);
            return false;
        }
        Doing.HandLane? lane = HeldHands.LaneOf(doing, hand);
        if (lane is not { IsActive: true } || lane.Phase is Doing.Phase.None or Doing.Phase.Keep)
        {
            (timing, elapsed, phase) = (default, 0f, MotionPhase.Windup);
            return false;
        }

        float recovery = MathF.Max(0f, MathF.Max(lane.Opens, lane.Times.Recovery));
        bool strikesActiveWindow = lane.Making is { Lunge: null };

        if (strikesActiveWindow)
        {
            float windup = MathF.Max(0f, lane.Times.Back + lane.Times.Holds);
            float commit = MathF.Max(0f, lane.Times.Strike);
            timing = new PhaseTiming(windup, commit, recovery);

            switch (lane.Phase)
            {
                case Doing.Phase.Back:
                case Doing.Phase.Hold:
                    phase = MotionPhase.Windup;
                    elapsed = Math.Clamp(lane.IntoTotal, 0f, windup);
                    return true;
                case Doing.Phase.Strike:
                    phase = MotionPhase.Commit;
                    elapsed = windup + Math.Clamp(lane.Lasted, 0f, commit);
                    return true;
                default:
                    // Doing.Go enters Strike and Recovery in the same call when Attack.Lasts == 0 (such as instant shots
                    // and bolts). Preserve the contact/release sample at that zero-duration boundary so ClipAt and
                    // SpriteFrame(Doing, ...) match PhaseTiming instead of skipping contact straight into recovery.
                    if (commit <= 0f && lane.Making?.Cast?.Keeps is null && lane.Lasted <= ReleaseBoundaryTolerance)
                    {
                        phase = MotionPhase.Commit;
                        elapsed = windup;
                        return true;
                    }
                    phase = MotionPhase.Recovery;
                    elapsed = windup + commit + Math.Clamp(lane.Lasted, 0f, recovery);
                    return true;
            }
        }
        else
        {
            // Manual BlowTimes and Lunges: travel through Back, Hold and Strike leads up to DoingStep.Hits at HitsAt.
            float hitsAt = MathF.Max(0f, lane.Times.HitsAt);
            timing = new PhaseTiming(hitsAt, 0f, recovery);

            if (lane.Phase == Doing.Phase.Recovery)
            {
                phase = MotionPhase.Recovery;
                elapsed = hitsAt + Math.Clamp(lane.Lasted, 0f, recovery);
                return true;
            }
            if (lane.Hits)
            {
                phase = MotionPhase.Commit;
                elapsed = hitsAt;
                return true;
            }
            phase = MotionPhase.Windup;
            elapsed = Math.Clamp(lane.IntoTotal, 0f, hitsAt);
            return true;
        }
    }

    /// <summary>
    /// Fits an Engine <see cref="ArmClip"/> to <paramref name="doing"/>'s live action timing on <paramref name="hand"/>,
    /// returning null when that hand is not in a wind-up, strike or recovery action. Pass <paramref name="cadenceSeconds"/>
    /// for stepped retro sampling anchored to the real contact/release moment so non-aligned cadences never miss the strike mark.
    /// </summary>
    public static ArmClipFrame? ClipAt(Doing doing, Hands hand, ArmClip clip, float? cadenceSeconds = null)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (!TryPhaseTiming(doing, hand, out PhaseTiming timing, out float elapsed, out MotionPhase phase)) return null;

        if (phase == MotionPhase.Commit && timing.Commit <= 0f)
            return new ArmClipFrame(clip.Clip, clip.Marks.Strike, MotionPhase.Commit, clip.Fade);

        if (cadenceSeconds is float step && step > 0f)
            elapsed = AnchorStepped(timing, elapsed, phase, step);

        return clip.At(timing, elapsed);
    }

    /// <summary>
    /// Maps an Engine <see cref="PhaseTiming"/> and <paramref name="elapsed"/> time onto a 2D sprite strip of
    /// <paramref name="frameCount"/> frames so <paramref name="contactFrame"/> lands on real contact (end of wind-up / commit).
    /// </summary>
    public static int SpriteFrame(in PhaseTiming timing, float elapsed, int frameCount, int contactFrame)
    {
        ValidateSpriteArgs(frameCount, contactFrame);
        if (frameCount == 1) return 0;

        float t = Math.Clamp(elapsed, 0f, timing.Duration);
        if (t < timing.Windup)
        {
            if (contactFrame == 0 || timing.Windup <= 0f) return 0;
            int idx = (int)MathF.Floor(t / timing.Windup * contactFrame);
            return Math.Clamp(idx, 0, contactFrame - 1);
        }
        if (t <= timing.Windup + timing.Commit) return contactFrame;

        int after = frameCount - 1 - contactFrame;
        if (after <= 0 || timing.Recovery <= 0f) return frameCount - 1;
        float into = (t - timing.Windup - timing.Commit) / timing.Recovery;
        int offset = 1 + (int)MathF.Floor(into * after);
        return Math.Clamp(contactFrame + offset, contactFrame, frameCount - 1);
    }

    /// <summary>
    /// Maps <paramref name="doing"/>'s live action on <paramref name="hand"/> onto a 2D sprite strip, returning <c>0</c> (rest)
    /// when not in an action, and aligning <paramref name="contactFrame"/> with real contact/release.
    /// </summary>
    public static int SpriteFrame(Doing doing, Hands hand, int frameCount, int contactFrame)
    {
        ValidateSpriteArgs(frameCount, contactFrame);
        if (!TryPhaseTiming(doing, hand, out PhaseTiming timing, out float elapsed, out MotionPhase phase)) return 0;
        if (frameCount == 1) return 0;

        if (phase == MotionPhase.Commit) return contactFrame;
        if (phase == MotionPhase.Windup)
        {
            if (contactFrame == 0 || timing.Windup <= 0f) return 0;
            int idx = (int)MathF.Floor(Math.Clamp(elapsed / timing.Windup, 0f, 1f) * contactFrame);
            return Math.Clamp(idx, 0, contactFrame - 1);
        }

        int after = frameCount - 1 - contactFrame;
        if (after <= 0 || timing.Recovery <= 0f) return frameCount - 1;
        float into = Math.Clamp((elapsed - timing.Windup - timing.Commit) / timing.Recovery, 0f, 1f);
        int offset = 1 + (int)MathF.Floor(into * after);
        return Math.Clamp(contactFrame + offset, contactFrame, frameCount - 1);
    }

    private static float AnchorStepped(in PhaseTiming timing, float elapsed, MotionPhase phase, float step)
    {
        switch (phase)
        {
            case MotionPhase.Windup:
            {
                if (timing.Windup <= 0f) return 0f;
                // Step forward from 0 within wind-up while keeping strictly below Windup so pre-contact never jumps to Strike.
                float maxBefore = MathF.BitDecrement(timing.Windup);
                float q = MathF.Floor(elapsed / step) * step;
                return Math.Clamp(q > 0f ? q : MathF.Min(step * 0.5f, maxBefore), 0f, maxBefore);
            }
            case MotionPhase.Commit:
            {
                // Anchor to real contact/release (timing.Windup) so non-aligned cadences always show Marks.Strike at contact.
                float q = timing.Windup + MathF.Floor(MathF.Max(0f, elapsed - timing.Windup) / step) * step;
                return Math.Clamp(q, timing.Windup, timing.Windup + timing.Commit);
            }
            default:
            {
                float recoverAt = timing.Windup + timing.Commit;
                float q = recoverAt + MathF.Floor(MathF.Max(0f, elapsed - recoverAt) / step) * step;
                return Math.Clamp(q, recoverAt, timing.Duration);
            }
        }
    }

    private static void ValidateSpriteArgs(int frameCount, int contactFrame)
    {
        if (frameCount <= 0) throw new ArgumentOutOfRangeException(nameof(frameCount), frameCount, "Frame count must be positive.");
        if (contactFrame < 0 || contactFrame >= frameCount)
            throw new ArgumentOutOfRangeException(nameof(contactFrame), contactFrame, "Contact frame must lie within 0 .. frameCount - 1.");
    }
}
