using Rusty.Engine;
using RustyWorlds.Actors;

namespace RustyWorlds.Presentation;

/// <summary>One step in a chained clip sequence played by <see cref="MotionSequence"/>.</summary>
/// <param name="Clip">Clip name as loaded on the target animated mesh.</param>
/// <param name="DurationSeconds">Clip duration in seconds at rate 1. Non-positive values finish immediately unless <paramref name="Loop"/> or <paramref name="HoldEnd"/> is set.</param>
/// <param name="Rate">Playback speed multiplier (values &lt;= 0 freeze time progression on this step).</param>
/// <param name="CrossfadeSeconds">Crossfade duration in seconds when entering this step.</param>
/// <param name="Loop">Whether this step loops indefinitely until interrupted or replaced.</param>
/// <param name="HoldEnd">Whether this step holds its final pose (<c>NormalizedTime = 1</c>) once complete instead of advancing or resuming the base chain.</param>
public readonly record struct ClipStep(
    string Clip,
    float DurationSeconds,
    float Rate = 1f,
    float CrossfadeSeconds = 0.12f,
    bool Loop = false,
    bool HoldEnd = false)
{
    /// <summary>Builds a <see cref="ClipStep"/> from an Engine <see cref="AnimationClipInfo"/>.</summary>
    public static ClipStep FromClip(
        in AnimationClipInfo clip,
        float rate = 1f,
        float crossfadeSeconds = 0.12f,
        bool loop = false,
        bool holdEnd = false) =>
        new(clip.Id, clip.DurationSeconds, rate, crossfadeSeconds, loop, holdEnd);

    /// <summary>Builds a <see cref="ClipStep"/> from a <see cref="MotionBankLoadedClip"/>.</summary>
    public static ClipStep FromClip(
        in MotionBankLoadedClip clip,
        float rate = 1f,
        float crossfadeSeconds = 0.12f,
        bool loop = false,
        bool holdEnd = false) =>
        new(clip.Name, clip.DurationSeconds, rate, crossfadeSeconds, loop, holdEnd);
}

/// <summary>
/// Zero-allocation playback readout emitted by <see cref="MotionSequence.Step(float)"/>,
/// ready to submit directly to <see cref="IAnimationService.SetPlayback"/> or <see cref="AnimationLayerSet"/>.
/// </summary>
/// <param name="Clip">Active clip name (empty when no sequence is active).</param>
/// <param name="NormalizedTime">Normalized position within the active clip in <c>[0, 1]</c>.</param>
/// <param name="Rate">Active playback rate.</param>
/// <param name="CrossfadeSeconds">Crossfade duration to apply when <paramref name="Changed"/> is true.</param>
/// <param name="Loop">Whether the active clip loops.</param>
/// <param name="HoldEnd">Whether the active clip holds its final pose upon completion.</param>
/// <param name="Changed">True on the first step after starting, switching steps, interrupting, or resuming the base chain.</param>
public readonly record struct MotionFrame(
    string Clip,
    float NormalizedTime,
    float Rate,
    float CrossfadeSeconds,
    bool Loop,
    bool HoldEnd,
    bool Changed)
{
    /// <summary>Empty frame returned when no sequence has been started.</summary>
    public static MotionFrame None => new(string.Empty, 0f, 1f, 0f, false, false, false);

    /// <summary>Whether this frame carries a non-empty clip name.</summary>
    public bool HasClip => !string.IsNullOrEmpty(Clip);

    /// <summary>Builds a direct <see cref="AnimationPlaybackRequest"/> (<see cref="AnimationPlaybackKind.Play"/>) for <see cref="IAnimationService.SetPlayback"/>.</summary>
    public AnimationPlaybackRequest ToPlaybackRequest(
        AnimationInstance instance,
        float weight = 1f,
        bool forceRestart = false)
    {
        ArgumentNullException.ThrowIfNull(instance);
        bool restart = forceRestart || Changed;
        float fade = restart && CrossfadeSeconds > 0f ? CrossfadeSeconds : 0f;
        return new AnimationPlaybackRequest(
            instance,
            AnimationPlaybackKind.Play,
            Clip,
            Loop ? AnimationLoopMode.Repeat : AnimationLoopMode.Once,
            Rate,
            weight,
            restart,
            fade,
            fade > 0f,
            NormalizedTime);
    }

    /// <summary>Builds a deterministic pose-sampling <see cref="AnimationPlaybackRequest"/> (<see cref="AnimationPlaybackKind.Sample"/>) at <see cref="NormalizedTime"/>.</summary>
    public AnimationPlaybackRequest ToSampleRequest(AnimationInstance instance, float weight = 1f)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return new AnimationPlaybackRequest(
            instance,
            AnimationPlaybackKind.Sample,
            Clip,
            Loop ? AnimationLoopMode.Repeat : AnimationLoopMode.Once,
            Rate,
            weight,
            Restart: false,
            FadeSeconds: 0f,
            HasFade: false,
            NormalizedTime);
    }

    /// <summary>Builds a normalized <see cref="AnimationClipLayer"/> for <see cref="IAnimationService.SetLayers"/> or <see cref="MotionBankBodyLevel.SetLayers"/>.</summary>
    public AnimationClipLayer ToClipLayer(
        uint clipIndex,
        float weight = 1f,
        bool additive = false,
        float referenceTime = 0f,
        uint jointWeightsStart = 0,
        uint jointWeightsLen = 0) =>
        new(clipIndex, NormalizedTime, Normalized: true, weight, additive, referenceTime, jointWeightsStart, jointWeightsLen);
}

/// <summary>
/// Plain value snapshot of a <see cref="MotionSequence"/> capturing both the paused base chain cursor and any active
/// priority interrupt cursor so games can save and restore mid-reaction without losing the paused base pose.
/// </summary>
public readonly record struct MotionSequenceState(
    bool HasBase,
    bool BaseLoopChain,
    int BaseIndex,
    float BaseElapsed,
    bool BaseCompleted,
    bool InterruptActive,
    bool InterruptResumeBase,
    int InterruptIndex,
    float InterruptElapsed,
    bool InterruptCompleted,
    bool Dirty,
    bool LastChanged = false);

/// <summary>
/// Reusable, zero-allocation clip-chaining and priority hit-reaction state machine for third-person combat,
/// weapon drills (e.g. <c>Load -&gt; Aim -&gt; Fire -&gt; Load</c>), and action chains.
/// </summary>
/// <remarks>
/// Keep one instance per actor and pass pre-allocated static or pooled <see cref="ReadOnlyMemory{T}"/> arrays of
/// <see cref="ClipStep"/> to <see cref="Start"/> and <see cref="Interrupt"/>. Steady-state <see cref="Step"/> calls
/// allocate 0 bytes.
/// </remarks>
public sealed class MotionSequence
{
    private ReadOnlyMemory<ClipStep> baseSteps;
    private bool baseLoopChain;
    private int baseIndex;
    private float baseElapsed;
    private bool baseCompleted;

    private ReadOnlyMemory<ClipStep> interruptSteps;
    private bool interruptActive;
    private bool interruptResumeBase;
    private int interruptIndex;
    private float interruptElapsed;
    private bool interruptCompleted;

    private bool dirty;
    private MotionFrame current = MotionFrame.None;

    /// <summary>Whether either a base chain or an interrupt chain is currently active.</summary>
    public bool HasSequence => interruptActive || !baseSteps.IsEmpty;

    /// <summary>Whether a priority interrupt/reaction chain is currently driving playback.</summary>
    public bool IsInterrupted => interruptActive;

    /// <summary>Whether the currently active chain (interrupt if interrupted, otherwise base) has reached the end of its final non-looping step.</summary>
    public bool IsCompleted => interruptActive ? interruptCompleted : baseCompleted;

    /// <summary>Zero-based index of the active step within the current chain, or -1 when idle.</summary>
    public int StepIndex => interruptActive ? interruptIndex : (baseSteps.IsEmpty ? -1 : baseIndex);

    /// <summary>Elapsed clip-time in seconds within the current step.</summary>
    public float StepElapsedSeconds => interruptActive ? interruptElapsed : baseElapsed;

    /// <summary>Most recently computed <see cref="MotionFrame"/> without advancing time.</summary>
    public MotionFrame Current => current;

    /// <summary>
    /// Captures both the base chain cursor and any active priority interrupt cursor as a plain value snapshot.
    /// Allocates 0 bytes.
    /// </summary>
    public MotionSequenceState Save() =>
        new(
            !baseSteps.IsEmpty,
            baseLoopChain,
            baseIndex,
            baseElapsed,
            baseCompleted,
            interruptActive,
            interruptResumeBase,
            interruptIndex,
            interruptElapsed,
            interruptCompleted,
            dirty,
            current.Changed);

    /// <summary>
    /// Restores both cursors, completion flags, and loop/resume settings from a previously captured
    /// <see cref="MotionSequenceState"/> alongside caller-supplied clip chains. Allocates 0 bytes.
    /// </summary>
    public void Restore(
        in MotionSequenceState state,
        ReadOnlyMemory<ClipStep> baseChain = default,
        ReadOnlyMemory<ClipStep> reactionChain = default)
    {
        if (state.HasBase)
        {
            if (baseChain.IsEmpty)
                throw new ArgumentException("Saved state requires a non-empty base chain.", nameof(baseChain));
            if ((uint)state.BaseIndex >= (uint)baseChain.Length)
                throw new ArgumentOutOfRangeException(nameof(state), state.BaseIndex, "Saved base step index is out of range for the provided base chain.");
        }

        if (state.InterruptActive)
        {
            if (reactionChain.IsEmpty)
                throw new ArgumentException("Saved state requires a non-empty reaction chain while an interrupt is active.", nameof(reactionChain));
            if ((uint)state.InterruptIndex >= (uint)reactionChain.Length)
                throw new ArgumentOutOfRangeException(nameof(state), state.InterruptIndex, "Saved interrupt step index is out of range for the provided reaction chain.");
        }

        baseSteps = state.HasBase ? baseChain : ReadOnlyMemory<ClipStep>.Empty;
        baseLoopChain = state.HasBase && state.BaseLoopChain;
        baseIndex = state.HasBase ? state.BaseIndex : 0;
        baseElapsed = state.HasBase && float.IsFinite(state.BaseElapsed) && state.BaseElapsed > 0f ? state.BaseElapsed : 0f;
        baseCompleted = state.HasBase && state.BaseCompleted;

        interruptSteps = state.InterruptActive ? reactionChain : ReadOnlyMemory<ClipStep>.Empty;
        interruptActive = state.InterruptActive;
        interruptResumeBase = state.InterruptActive && state.InterruptResumeBase;
        interruptIndex = state.InterruptActive ? state.InterruptIndex : 0;
        interruptElapsed = state.InterruptActive && float.IsFinite(state.InterruptElapsed) && state.InterruptElapsed > 0f ? state.InterruptElapsed : 0f;
        interruptCompleted = state.InterruptActive && state.InterruptCompleted;

        dirty = state.Dirty;

        if (interruptActive)
        {
            ClipStep step = interruptSteps.Span[interruptIndex];
            current = BuildFrame(step, ComputeNormalized(step, interruptElapsed, interruptCompleted), state.LastChanged);
        }
        else if (!baseSteps.IsEmpty)
        {
            ClipStep step = baseSteps.Span[baseIndex];
            current = BuildFrame(step, ComputeNormalized(step, baseElapsed, baseCompleted), state.LastChanged);
        }
        else
        {
            current = MotionFrame.None;
        }
    }

    /// <summary>
    /// Starts a new base clip chain from step 0 and clears any active interrupt.
    /// </summary>
    /// <param name="steps">Non-empty ordered clip steps to play.</param>
    /// <param name="loopChain">When true, finishing the final non-looping step wraps back to step 0.</param>
    public void Start(ReadOnlyMemory<ClipStep> steps, bool loopChain = false)
    {
        if (steps.IsEmpty)
            throw new ArgumentException("Clip sequence must contain at least one step.", nameof(steps));

        baseSteps = steps;
        baseLoopChain = loopChain;
        baseIndex = 0;
        baseElapsed = 0f;
        baseCompleted = false;

        interruptSteps = ReadOnlyMemory<ClipStep>.Empty;
        interruptActive = false;
        interruptResumeBase = false;
        interruptIndex = 0;
        interruptElapsed = 0f;
        interruptCompleted = false;

        dirty = true;
        current = BuildFrame(baseSteps.Span[0], normalizedTime: 0f, changed: true);
    }

    /// <summary>
    /// Replaces the underlying base chain without cancelling an active priority interrupt.
    /// When no interrupt is active, behaves identically to <see cref="Start"/>.
    /// </summary>
    public void SetBase(ReadOnlyMemory<ClipStep> steps, bool loopChain = false)
    {
        if (steps.IsEmpty)
            throw new ArgumentException("Clip sequence must contain at least one step.", nameof(steps));

        baseSteps = steps;
        baseLoopChain = loopChain;
        baseIndex = 0;
        baseElapsed = 0f;
        baseCompleted = false;

        if (!interruptActive)
        {
            dirty = true;
            current = BuildFrame(baseSteps.Span[0], normalizedTime: 0f, changed: true);
        }
    }

    /// <summary>
    /// Immediately interrupts current playback with a priority reaction chain (for example <c>Flinch</c>,
    /// <c>Stagger</c>, or <c>Stagger -&gt; Fall</c>).
    /// </summary>
    /// <param name="reaction">Non-empty reaction steps to play immediately.</param>
    /// <param name="resumeBase">
    /// When true and the final step does not set <see cref="ClipStep.HoldEnd"/>, playback resumes the base chain
    /// (if present) as soon as the reaction completes.
    /// </param>
    public void Interrupt(ReadOnlyMemory<ClipStep> reaction, bool resumeBase = true)
    {
        if (reaction.IsEmpty)
            throw new ArgumentException("Interrupt reaction must contain at least one step.", nameof(reaction));

        interruptSteps = reaction;
        interruptActive = true;
        interruptResumeBase = resumeBase;
        interruptIndex = 0;
        interruptElapsed = 0f;
        interruptCompleted = false;

        dirty = true;
        current = BuildFrame(interruptSteps.Span[0], normalizedTime: 0f, changed: true);
    }

    /// <summary>Cancels any active interrupt and resumes the base chain (if one is configured).</summary>
    public void ClearInterrupt()
    {
        if (!interruptActive) return;

        interruptSteps = ReadOnlyMemory<ClipStep>.Empty;
        interruptActive = false;
        interruptResumeBase = false;
        interruptIndex = 0;
        interruptElapsed = 0f;
        interruptCompleted = false;

        if (!baseSteps.IsEmpty)
        {
            dirty = true;
            ClipStep step = baseSteps.Span[baseIndex];
            current = BuildFrame(step, ComputeNormalized(step, baseElapsed, baseCompleted), changed: true);
        }
        else
        {
            dirty = false;
            current = MotionFrame.None;
        }
    }

    /// <summary>Clears both base and interrupt chains back to the empty state.</summary>
    public void Reset()
    {
        baseSteps = ReadOnlyMemory<ClipStep>.Empty;
        baseLoopChain = false;
        baseIndex = 0;
        baseElapsed = 0f;
        baseCompleted = false;

        interruptSteps = ReadOnlyMemory<ClipStep>.Empty;
        interruptActive = false;
        interruptResumeBase = false;
        interruptIndex = 0;
        interruptElapsed = 0f;
        interruptCompleted = false;

        dirty = false;
        current = MotionFrame.None;
    }

    /// <summary>
    /// Advances the active chain by <paramref name="deltaSeconds"/> and returns the resulting <see cref="MotionFrame"/>.
    /// Allocates 0 bytes in steady state.
    /// </summary>
    public MotionFrame Step(float deltaSeconds)
    {
        if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0f)
            deltaSeconds = 0f;

        if (interruptActive)
        {
            bool changed = dirty;
            dirty = false;

            float remaining = deltaSeconds;
            bool finished = AdvanceChain(
                interruptSteps.Span,
                loopChain: false,
                ref interruptIndex,
                ref interruptElapsed,
                ref interruptCompleted,
                ref remaining,
                ref changed);

            ClipStep activeInterrupt = interruptSteps.Span[interruptIndex];
            if (finished && !activeInterrupt.HoldEnd && interruptResumeBase && !baseSteps.IsEmpty)
            {
                interruptSteps = ReadOnlyMemory<ClipStep>.Empty;
                interruptActive = false;
                interruptResumeBase = false;
                interruptIndex = 0;
                interruptElapsed = 0f;
                interruptCompleted = false;

                changed = true;
                AdvanceChain(
                    baseSteps.Span,
                    baseLoopChain,
                    ref baseIndex,
                    ref baseElapsed,
                    ref baseCompleted,
                    ref remaining,
                    ref changed);

                ClipStep resumed = baseSteps.Span[baseIndex];
                current = BuildFrame(resumed, ComputeNormalized(resumed, baseElapsed, baseCompleted), changed);
                return current;
            }

            current = BuildFrame(activeInterrupt, ComputeNormalized(activeInterrupt, interruptElapsed, interruptCompleted), changed);
            return current;
        }

        if (baseSteps.IsEmpty)
        {
            current = MotionFrame.None;
            return current;
        }

        bool baseChanged = dirty;
        dirty = false;
        float baseRemaining = deltaSeconds;
        AdvanceChain(
            baseSteps.Span,
            baseLoopChain,
            ref baseIndex,
            ref baseElapsed,
            ref baseCompleted,
            ref baseRemaining,
            ref baseChanged);

        ClipStep activeBase = baseSteps.Span[baseIndex];
        current = BuildFrame(activeBase, ComputeNormalized(activeBase, baseElapsed, baseCompleted), baseChanged);
        return current;
    }

    private static bool AdvanceChain(
        ReadOnlySpan<ClipStep> steps,
        bool loopChain,
        ref int index,
        ref float elapsed,
        ref bool completed,
        ref float remainingDt,
        ref bool changed)
    {
        if (completed)
        {
            remainingDt = 0f;
            return true;
        }

        // Preserve full elapsed time across arbitrarily large catch-up steps on positive-duration looping chains
        // while keeping a finite transition bound against degenerate zero-duration loops.
        if (loopChain && remainingDt > 0f && TryComputeCycleRealSeconds(steps, out float cycleRealSeconds))
        {
            if (remainingDt >= cycleRealSeconds)
            {
                remainingDt %= cycleRealSeconds;
                changed = true;
            }
        }

        int maxTransitions = steps.Length + 1;
        while (maxTransitions-- > 0)
        {
            ClipStep step = steps[index];
            float rate = float.IsFinite(step.Rate) && step.Rate > 0f ? step.Rate : 0f;
            float duration = float.IsFinite(step.DurationSeconds) && step.DurationSeconds > 0f ? step.DurationSeconds : 0f;

            if (step.Loop)
            {
                if (duration > 0f && rate > 0f && remainingDt > 0f)
                {
                    elapsed = (elapsed + remainingDt * rate) % duration;
                    if (elapsed < 0f) elapsed += duration;
                }
                remainingDt = 0f;
                return false;
            }

            if (duration <= 0f)
            {
                if (step.HoldEnd)
                {
                    elapsed = 0f;
                    completed = true;
                    remainingDt = 0f;
                    return true;
                }

                if (index + 1 < steps.Length)
                {
                    index++;
                    elapsed = 0f;
                    changed = true;
                    continue;
                }

                if (loopChain && steps.Length > 1)
                {
                    index = 0;
                    elapsed = 0f;
                    changed = true;
                    continue;
                }

                completed = true;
                remainingDt = 0f;
                return true;
            }

            if (rate <= 0f || remainingDt <= 0f)
                return false;

            float clipAdvance = remainingDt * rate;
            float leftInStep = duration - elapsed;
            if (clipAdvance < leftInStep)
            {
                elapsed += clipAdvance;
                remainingDt = 0f;
                return false;
            }

            float usedRealSeconds = leftInStep / rate;
            remainingDt = MathF.Max(0f, remainingDt - usedRealSeconds);

            if (step.HoldEnd)
            {
                elapsed = duration;
                completed = true;
                remainingDt = 0f;
                return true;
            }

            if (index + 1 < steps.Length)
            {
                index++;
                elapsed = 0f;
                changed = true;
                continue;
            }

            if (loopChain)
            {
                index = 0;
                elapsed = 0f;
                changed = true;
                continue;
            }

            elapsed = duration;
            completed = true;
            return true;
        }

        remainingDt = 0f;
        return completed;
    }

    private static bool TryComputeCycleRealSeconds(ReadOnlySpan<ClipStep> steps, out float totalRealSeconds)
    {
        totalRealSeconds = 0f;
        for (int i = 0; i < steps.Length; i++)
        {
            ClipStep step = steps[i];
            if (step.Loop || step.HoldEnd) return false;
            float duration = float.IsFinite(step.DurationSeconds) && step.DurationSeconds > 0f ? step.DurationSeconds : 0f;
            if (duration <= 0f) continue;
            if (!float.IsFinite(step.Rate) || step.Rate <= 0f) return false;
            totalRealSeconds += duration / step.Rate;
        }
        return totalRealSeconds > 0f && float.IsFinite(totalRealSeconds);
    }

    private static float ComputeNormalized(in ClipStep step, float elapsed, bool completed)
    {
        if (completed) return 1f;
        if (!float.IsFinite(step.DurationSeconds) || step.DurationSeconds <= 0f) return 0f;
        float norm = elapsed / step.DurationSeconds;
        return step.Loop ? norm - MathF.Floor(norm) : Math.Clamp(norm, 0f, 1f);
    }

    private static MotionFrame BuildFrame(in ClipStep step, float normalizedTime, bool changed) =>
        new(step.Clip, normalizedTime, step.Rate, step.CrossfadeSeconds, step.Loop, step.HoldEnd, changed);
}

/// <summary>Canonical 3-phase combat strike state aligned with 3-equal-thirds combat clips.</summary>
public enum StrikePhase
{
    /// <summary>Not currently in an active strike (idle or finished).</summary>
    Ready,

    /// <summary>Draw-back / wind-up telegraph occupying normalized clip range <c>[0, 1/3]</c>.</summary>
    WindUp,

    /// <summary>Active strike / weapon connect window occupying normalized clip range <c>[1/3, 2/3]</c>.</summary>
    Active,

    /// <summary>Follow-through / recovery occupying normalized clip range <c>[2/3, 1]</c>.</summary>
    Recovery,
}

/// <summary>Result of mapping simulation strike timing onto a 3-equal-thirds combat clip.</summary>
/// <param name="Phase">Current strike phase.</param>
/// <param name="ClipNormalizedTime">Normalized time in <c>[0, 1]</c> across the 3-equal-thirds clip.</param>
/// <param name="PhaseProgress">Normalized progress in <c>[0, 1]</c> within <paramref name="Phase"/>.</param>
public readonly record struct StrikeSample(StrikePhase Phase, float ClipNormalizedTime, float PhaseProgress);

/// <summary>
/// Pure, zero-allocation helpers mapping simulation combat timing (<see cref="BlowTimes"/>, <see cref="Attack"/>,
/// <see cref="HandState"/>, or explicit phase durations) onto 3-equal-thirds combat clips
/// (wind-up <c>[0..1/3]</c>, active connect <c>[1/3..2/3]</c>, recovery <c>[2/3..1]</c>) and alternating combo clips.
/// </summary>
public static class CombatTiming
{
    private const float OneThird = 1f / 3f;
    private const float TwoThirds = 2f / 3f;

    /// <summary>
    /// Maps explicit simulation elapsed time and phase durations onto a 3-equal-thirds combat clip.
    /// Zero-duration phases are skipped cleanly while preserving the <c>[0..1/3]</c>, <c>[1/3..2/3]</c>, <c>[2/3..1]</c> band mapping.
    /// </summary>
    public static StrikeSample Sample(float elapsed, float windUpSeconds, float strikeSeconds, float recoverySeconds)
    {
        float windUp = float.IsFinite(windUpSeconds) && windUpSeconds > 0f ? windUpSeconds : 0f;
        float strike = float.IsFinite(strikeSeconds) && strikeSeconds > 0f ? strikeSeconds : 0f;
        float recovery = float.IsFinite(recoverySeconds) && recoverySeconds > 0f ? recoverySeconds : 0f;
        float total = windUp + strike + recovery;

        if (!float.IsFinite(elapsed) || total <= 0f)
            return new StrikeSample(StrikePhase.Ready, 1f, 1f);

        if (elapsed <= 0f)
        {
            if (windUp > 0f) return new StrikeSample(StrikePhase.WindUp, 0f, 0f);
            if (strike > 0f) return new StrikeSample(StrikePhase.Active, OneThird, 0f);
            return new StrikeSample(StrikePhase.Recovery, TwoThirds, 0f);
        }

        if (elapsed < windUp)
        {
            float p = elapsed / windUp;
            return new StrikeSample(StrikePhase.WindUp, p * OneThird, p);
        }

        float afterWindUp = elapsed - windUp;
        if (afterWindUp < strike)
        {
            float p = afterWindUp / strike;
            return new StrikeSample(StrikePhase.Active, OneThird + p * OneThird, p);
        }

        float afterStrike = afterWindUp - strike;
        if (afterStrike < recovery)
        {
            float p = afterStrike / recovery;
            return new StrikeSample(StrikePhase.Recovery, TwoThirds + p * OneThird, p);
        }

        return new StrikeSample(StrikePhase.Ready, 1f, 1f);
    }

    /// <summary>Maps simulation elapsed time onto a 3-equal-thirds combat clip using <see cref="BlowTimes"/> (<c>Back + Holds</c>, <c>Strike</c>, <c>Recovery</c>).</summary>
    public static StrikeSample Sample(float elapsed, in BlowTimes times) =>
        Sample(elapsed, times.Back + times.Holds, times.Strike, times.Recovery);

    /// <summary>Maps simulation elapsed time onto a 3-equal-thirds combat clip using an <see cref="Attack"/> (<c>WindUp</c>, <c>Lasts</c>, <c>Recovery</c>).</summary>
    public static StrikeSample Sample(float elapsed, Attack attack)
    {
        ArgumentNullException.ThrowIfNull(attack);
        return Sample(elapsed, attack.WindUp, attack.Lasts, attack.Recovery);
    }

    /// <summary>
    /// Maps a live <see cref="HandState"/> from <see cref="Doing"/> onto its 3-equal-thirds combat clip pose.
    /// When <see cref="HandState.Attack"/> is present, maps wind-up continuously across
    /// <see cref="DoingIs.Warning"/> and <see cref="DoingIs.Committed"/> via <see cref="Attack.WindUp"/>;
    /// otherwise holds committed wind-up at full draw (<c>1/3</c>) rather than rewinding when
    /// <see cref="HandState.Over"/> restarts at commitment.
    /// </summary>
    public static StrikeSample Sample(in HandState hand)
    {
        switch (hand.Is)
        {
            case DoingIs.Warning:
            case DoingIs.Committed:
            {
                if (hand.Attack is Attack attack)
                {
                    float windUp = attack.WindUp;
                    if (hand.Is == DoingIs.Committed && float.IsFinite(hand.Until))
                        windUp = MathF.Max(windUp, hand.Into + hand.Until);
                    float p = windUp > 0f ? Math.Clamp(hand.Into / windUp, 0f, 1f) : 1f;
                    return new StrikeSample(StrikePhase.WindUp, p * OneThird, p);
                }

                // Without Attack or explicit BlowTimes, Doing.Over resets to 0 on Committed; hold peak wind-up instead of rewinding.
                float fallback = hand.Is == DoingIs.Committed ? 1f : Math.Clamp(hand.Over, 0f, 1f);
                return new StrikeSample(StrikePhase.WindUp, fallback * OneThird, fallback);
            }
            case DoingIs.Strike:
            {
                float p = Math.Clamp(hand.Over, 0f, 1f);
                return new StrikeSample(StrikePhase.Active, OneThird + p * OneThird, p);
            }
            case DoingIs.Recovery:
            {
                float p = Math.Clamp(hand.Over, 0f, 1f);
                return new StrikeSample(StrikePhase.Recovery, TwoThirds + p * OneThird, p);
            }
            default:
                return new StrikeSample(StrikePhase.Ready, 0f, 0f);
        }
    }

    /// <summary>
    /// Maps a live <see cref="HandState"/> paired with its <see cref="BlowTimes"/> continuously and monotonically
    /// across <see cref="DoingIs.Warning"/> -&gt; <see cref="DoingIs.Committed"/> -&gt; <see cref="DoingIs.Strike"/> -&gt; <see cref="DoingIs.Recovery"/>.
    /// </summary>
    public static StrikeSample Sample(in HandState hand, in BlowTimes times)
    {
        switch (hand.Is)
        {
            case DoingIs.Warning:
            case DoingIs.Committed:
            {
                float windUp = times.Back + times.Holds;
                if (hand.Is == DoingIs.Committed && float.IsFinite(hand.Until))
                    windUp = MathF.Max(windUp, hand.Into + hand.Until);
                float p = windUp > 0f ? Math.Clamp(hand.Into / windUp, 0f, 1f) : 1f;
                return new StrikeSample(StrikePhase.WindUp, p * OneThird, p);
            }
            case DoingIs.Strike:
            {
                float p = Math.Clamp(hand.Over, 0f, 1f);
                return new StrikeSample(StrikePhase.Active, OneThird + p * OneThird, p);
            }
            case DoingIs.Recovery:
            {
                float p = Math.Clamp(hand.Over, 0f, 1f);
                return new StrikeSample(StrikePhase.Recovery, TwoThirds + p * OneThird, p);
            }
            default:
                return new StrikeSample(StrikePhase.Ready, 0f, 0f);
        }
    }

    /// <summary>
    /// Maps a live <see cref="Doing"/> hand lane continuously across wind-up, commitment, strike, and recovery,
    /// reading the active <see cref="BlowTimes"/> from <see cref="Doing.State"/> when driven directly via
    /// <see cref="Doing.Begin(in BlowTimes)"/>. Allocates 0 bytes.
    /// </summary>
    public static StrikeSample Sample(Doing doing, Hands hand = Hands.Right)
    {
        ArgumentNullException.ThrowIfNull(doing);
        HandState handState = doing.Of(hand);
        if (handState.Attack is not null || handState.Is is not (DoingIs.Warning or DoingIs.Committed))
            return Sample(in handState);

        DoingState state = doing.State;
        BlowState? blow = hand switch
        {
            Hands.Left => state.Left ?? (state.Blow is { Hands: Hands.Both } both ? both : null),
            Hands.None => state.None,
            _ => state.Blow ?? state.Left,
        };
        if (blow is BlowState active)
        {
            BlowTimes activeTimes = active.Times;
            return Sample(in handState, in activeTimes);
        }
        return Sample(in handState);
    }

    /// <summary>Selects a clip name from <paramref name="clips"/> by alternating across <paramref name="swingCount"/>.</summary>
    public static string SelectCombo(ReadOnlySpan<string> clips, uint swingCount) =>
        SelectCombo<string>(clips, swingCount);

    /// <summary>Selects an item (clip name, <see cref="ClipStep"/>, or clip chain) by alternating across <paramref name="choices"/>.</summary>
    public static T SelectCombo<T>(ReadOnlySpan<T> choices, uint swingCount)
    {
        if (choices.IsEmpty)
            throw new ArgumentException("Combo choice span must not be empty.", nameof(choices));
        return choices[(int)(swingCount % (uint)choices.Length)];
    }
}
