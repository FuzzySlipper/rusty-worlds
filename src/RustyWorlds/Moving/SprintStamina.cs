namespace RustyWorlds.Moving;

/// <summary>Game-supplied tuning for optional <see cref="SprintStamina"/> tracking.</summary>
public sealed record SprintStaminaTuning
{
    /// <summary>Default maximum stamina.</summary>
    public float Maximum { get; init; } = 100f;

    /// <summary>Stamina drained per second while sprinting.</summary>
    public float DrainPerSecond { get; init; } = 22f;

    /// <summary>Stamina recovered per second once the recovery delay has elapsed.</summary>
    public float RecoveryPerSecond { get; init; } = 18f;

    /// <summary>Brief breather after sprinting or spending stamina before recovery begins.</summary>
    public float RecoveryDelaySeconds { get; init; } = 0.65f;

    /// <summary>
    /// Exhaustion hysteresis share in [0, 1]: once stamina reaches zero, <see cref="SprintStamina.Exhausted"/>
    /// remains true and <see cref="SprintStamina.CanSprint"/> stays false until <see cref="SprintStamina.Share"/>
    /// recovers to at least this share, preventing 1-frame sprint stuttering.
    /// </summary>
    public float ResumeShare { get; init; } = 0.2f;

    internal SprintStaminaTuning Validate()
    {
        if (!float.IsFinite(Maximum) || Maximum <= 0f)
            throw new ArgumentOutOfRangeException(nameof(Maximum), Maximum, "Maximum stamina must be finite and positive.");
        if (!float.IsFinite(DrainPerSecond) || DrainPerSecond < 0f)
            throw new ArgumentOutOfRangeException(nameof(DrainPerSecond), DrainPerSecond, "DrainPerSecond must be finite and non-negative.");
        if (!float.IsFinite(RecoveryPerSecond) || RecoveryPerSecond < 0f)
            throw new ArgumentOutOfRangeException(nameof(RecoveryPerSecond), RecoveryPerSecond, "RecoveryPerSecond must be finite and non-negative.");
        if (!float.IsFinite(RecoveryDelaySeconds) || RecoveryDelaySeconds < 0f)
            throw new ArgumentOutOfRangeException(nameof(RecoveryDelaySeconds), RecoveryDelaySeconds, "RecoveryDelaySeconds must be finite and non-negative.");
        if (!float.IsFinite(ResumeShare) || ResumeShare < 0f || ResumeShare > 1f)
            throw new ArgumentOutOfRangeException(nameof(ResumeShare), ResumeShare, "ResumeShare must be finite and within [0, 1].");
        return this;
    }
}

/// <summary>Plain saveable snapshot of <see cref="SprintStamina"/>.</summary>
public readonly record struct SprintStaminaState(
    float Current,
    float Maximum,
    bool Exhausted = false,
    float RecoveryDelayRemaining = 0f,
    bool Blocked = false);

/// <summary>
/// Reusable sprint stamina pool with drain, post-exertion recovery delay, exhaustion hysteresis,
/// burst spending, direct restoration, and plain save/load state.
/// </summary>
public sealed class SprintStamina
{
    private readonly SprintStaminaTuning tuning;

    public SprintStamina(SprintStaminaTuning? tuning = null)
    {
        this.tuning = (tuning ?? new SprintStaminaTuning()).Validate();
        Maximum = this.tuning.Maximum;
        Current = Maximum;
    }

    public SprintStaminaTuning Tuning => tuning;

    public float Maximum { get; private set; }

    public float Current { get; private set; }

    /// <summary>Current stamina as a share of <see cref="Maximum"/>, in [0, 1].</summary>
    public float Share => Maximum > 0f ? Math.Clamp(Current / Maximum, 0f, 1f) : 0f;

    /// <summary>When true (such as encumbered, numbed, or paralysed), stamina cannot recover and sprinting is blocked.</summary>
    public bool Blocked { get; set; }

    /// <summary>True once stamina hits zero until it recovers to at least <see cref="SprintStaminaTuning.ResumeShare"/>.</summary>
    public bool Exhausted { get; private set; }

    /// <summary>Whether the actor is currently allowed to sprint.</summary>
    public bool CanSprint => !Blocked && !Exhausted && Current > 0f;

    /// <summary>Whether stamina is at <see cref="Maximum"/>.</summary>
    public bool Full => Current >= Maximum;

    /// <summary>Whether stamina was actively draining on the last tick.</summary>
    public bool IsDraining { get; private set; }

    /// <summary>Seconds remaining before passive recovery can begin.</summary>
    public float RecoveryDelayRemaining { get; private set; }

    /// <summary>
    /// Advances sprint stamina by <paramref name="seconds"/>.
    /// Drains while <paramref name="sprinting"/> and <see cref="CanSprint"/>; otherwise counts down
    /// <see cref="RecoveryDelayRemaining"/> and recovers when not <see cref="Blocked"/>.
    /// </summary>
    public void Tick(bool sprinting, float seconds, float drainScale = 1f, float recoveryScale = 1f)
    {
        if (!float.IsFinite(seconds) || seconds < 0f)
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Seconds must be finite and non-negative.");
        if (seconds == 0f) return;

        if (sprinting && CanSprint)
        {
            float scale = float.IsFinite(drainScale) && drainScale > 0f ? drainScale : 0f;
            float drain = tuning.DrainPerSecond * scale * seconds;
            Current = MathF.Max(0f, Current - drain);
            RecoveryDelayRemaining = tuning.RecoveryDelaySeconds;
            IsDraining = true;
            if (Current <= 0f)
            {
                Current = 0f;
                Exhausted = true;
            }
            return;
        }

        IsDraining = false;

        float recoverSeconds = seconds;
        if (RecoveryDelayRemaining > 0f)
        {
            float waited = MathF.Min(RecoveryDelayRemaining, seconds);
            RecoveryDelayRemaining -= waited;
            if (RecoveryDelayRemaining < 1e-6f)
                RecoveryDelayRemaining = 0f;
            recoverSeconds = seconds - waited;
        }

        if (recoverSeconds > 0f && !Blocked && Current < Maximum)
        {
            float scale = float.IsFinite(recoveryScale) && recoveryScale > 0f ? recoveryScale : 0f;
            Current = MathF.Min(Maximum, Current + (tuning.RecoveryPerSecond * scale * recoverSeconds));
        }

        UpdateExhaustionRecovery();
    }

    /// <summary>
    /// Spends a burst of stamina (such as for a jump or power attack). Resets recovery delay and marks
    /// <see cref="Exhausted"/> if stamina reaches zero. Returns false when <see cref="Blocked"/> or
    /// insufficient stamina is available (unless <paramref name="allowPartial"/> is true and stamina is positive).
    /// </summary>
    public bool Spend(float amount, bool allowPartial = false)
    {
        if (!float.IsFinite(amount) || amount < 0f)
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Amount must be finite and non-negative.");
        if (amount == 0f) return !Blocked;
        if (Blocked) return false;
        if (allowPartial ? Current <= 0f : Current < amount) return false;

        Current = MathF.Max(0f, Current - amount);
        RecoveryDelayRemaining = tuning.RecoveryDelaySeconds;
        if (Current <= 0f)
        {
            Current = 0f;
            Exhausted = true;
        }
        return true;
    }

    /// <summary>
    /// Restores stamina directly (such as from a potion or rest). Clears <see cref="Exhausted"/> once
    /// <see cref="Share"/> reaches <see cref="SprintStaminaTuning.ResumeShare"/> (or <see cref="Maximum"/>).
    /// </summary>
    public void Restore(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0f)
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Amount must be finite and non-negative.");
        if (amount == 0f) return;

        Current = MathF.Min(Maximum, Current + amount);
        UpdateExhaustionRecovery();
    }

    /// <summary>Changes <see cref="Maximum"/>, optionally preserving the current <see cref="Share"/>.</summary>
    public void SetMaximum(float maximum, bool preserveShare = true)
    {
        if (!float.IsFinite(maximum) || maximum <= 0f)
            throw new ArgumentOutOfRangeException(nameof(maximum), maximum, "Maximum stamina must be finite and positive.");

        float share = Share;
        Maximum = maximum;
        Current = preserveShare
            ? Math.Clamp(maximum * share, 0f, maximum)
            : Math.Clamp(Current, 0f, maximum);

        if (Current <= 0f)
            Exhausted = true;
        else
            UpdateExhaustionRecovery();
    }

    /// <summary>Captures a plain saveable snapshot of current stamina state.</summary>
    public SprintStaminaState Save() => new(Current, Maximum, Exhausted, RecoveryDelayRemaining, Blocked);

    /// <summary>Restores a previously saved stamina snapshot.</summary>
    public void Load(in SprintStaminaState state)
    {
        if (!float.IsFinite(state.Maximum) || state.Maximum <= 0f)
            throw new ArgumentOutOfRangeException(nameof(state), state.Maximum, "Maximum stamina must be finite and positive.");
        if (!float.IsFinite(state.Current) || state.Current < 0f)
            throw new ArgumentOutOfRangeException(nameof(state), state.Current, "Current stamina must be finite and non-negative.");
        if (!float.IsFinite(state.RecoveryDelayRemaining) || state.RecoveryDelayRemaining < 0f)
            throw new ArgumentOutOfRangeException(nameof(state), state.RecoveryDelayRemaining, "RecoveryDelayRemaining must be finite and non-negative.");

        Maximum = state.Maximum;
        Current = Math.Clamp(state.Current, 0f, state.Maximum);
        Exhausted = state.Exhausted || Current <= 0f;
        RecoveryDelayRemaining = state.RecoveryDelayRemaining;
        Blocked = state.Blocked;
        IsDraining = false;
    }

    private void UpdateExhaustionRecovery()
    {
        if (Exhausted && Current > 0f && (Share >= tuning.ResumeShare || Current >= Maximum))
            Exhausted = false;
    }
}
