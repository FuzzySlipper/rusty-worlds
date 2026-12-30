using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;

namespace RustyWorlds.Holding;

/// <summary>
/// Small side-effect-free bridge from <see cref="Doing"/>'s real action state to the Engine's <see cref="PhaseTiming"/>,
/// <see cref="ArmClip"/> and 2D sprite frames. For drawing and stowing curves, use Engine <see cref="HeldTimelines.Transition"/> directly.
/// </summary>
public static class HeldTimeline
{
    /// <summary>
    /// Reads <paramref name="doing"/> on <paramref name="hand"/> as an Engine <see cref="PhaseTiming"/> and elapsed seconds.
    /// Returns false when that hand is not in a wind-up, strike or recovery action (free, guard, keeping, flinch, stagger, down).
    /// Works for both <see cref="Strikes"/>-driven attacks and manual <see cref="Doing.Begin(in BlowTimes)"/> blows.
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

        float windup = MathF.Max(0f, lane.Times.Back + lane.Times.Holds);
        float commit = MathF.Max(0f, lane.Times.Strike);
        float recovery = MathF.Max(0f, MathF.Max(lane.Opens, lane.Times.Recovery));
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
                phase = MotionPhase.Recovery;
                elapsed = windup + commit + Math.Clamp(lane.Lasted, 0f, recovery);
                return true;
        }
    }

    /// <summary>
    /// Fits an Engine <see cref="ArmClip"/> to <paramref name="doing"/>'s live action timing on <paramref name="hand"/>,
    /// returning null when that hand is not in a wind-up, strike or recovery action. Pass <paramref name="cadenceSeconds"/>
    /// for stepped retro sampling whose strike frame still lands on contact.
    /// </summary>
    public static ArmClipFrame? ClipAt(Doing doing, Hands hand, ArmClip clip, float? cadenceSeconds = null)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (!TryPhaseTiming(doing, hand, out PhaseTiming timing, out float elapsed, out _)) return null;
        if (cadenceSeconds is float step && step > 0f)
        {
            float start = MathF.Floor(elapsed / step) * step;
            elapsed = MathF.Min(start > 0f ? start : step * 0.5f, timing.Duration);
        }
        return clip.At(timing, elapsed);
    }

    /// <summary>
    /// Maps an Engine <see cref="PhaseTiming"/> and <paramref name="elapsed"/> time onto a 2D sprite strip of
    /// <paramref name="frameCount"/> frames so <paramref name="contactFrame"/> lands on real contact (end of wind-up / commit).
    /// </summary>
    public static int SpriteFrame(in PhaseTiming timing, float elapsed, int frameCount, int contactFrame)
    {
        if (frameCount <= 0) throw new ArgumentOutOfRangeException(nameof(frameCount), frameCount, "Frame count must be positive.");
        if (contactFrame < 0 || contactFrame >= frameCount)
            throw new ArgumentOutOfRangeException(nameof(contactFrame), contactFrame, "Contact frame must lie within 0 .. frameCount - 1.");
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
    /// when not in an action.
    /// </summary>
    public static int SpriteFrame(Doing doing, Hands hand, int frameCount, int contactFrame) =>
        TryPhaseTiming(doing, hand, out PhaseTiming timing, out float elapsed, out _)
            ? SpriteFrame(timing, elapsed, frameCount, contactFrame)
            : 0;
}
