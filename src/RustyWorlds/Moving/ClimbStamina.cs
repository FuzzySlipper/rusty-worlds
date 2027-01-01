namespace RustyWorlds.Moving;

/// <summary>What a climber's body is doing for stamina and exertion tracking.</summary>
public enum ClimbExertion
{
    /// <summary>Standing on ground (not attached to a face): stamina recovers.</summary>
    Resting,

    /// <summary>Airborne (neither attached to a face nor grounded): stamina neither drains nor recovers.</summary>
    Airborne,

    /// <summary>Holding a face without moving along it.</summary>
    Hanging,

    /// <summary>Actively climbing up or down a face.</summary>
    Climbing,
}

/// <summary>Game-supplied tuning for optional <see cref="ClimbStamina"/> tracking.</summary>
public sealed record ClimbStaminaTuning
{
    /// <summary>Default maximum stamina.</summary>
    public float Maximum { get; init; } = 100f;

    /// <summary>Stamina drained per second while moving along a face at full grip (1.0).</summary>
    public float ClimbDrainPerSecond { get; init; } = 10f;

    /// <summary>Stamina drained per second while hanging still on a face at full grip (1.0).</summary>
    public float HangDrainPerSecond { get; init; } = 5f;

    /// <summary>Stamina recovered per second while standing on ground.</summary>
    public float RecoveryPerSecond { get; init; } = 12f;

    /// <summary>Minimum share of <see cref="Maximum"/> required to take hold of a face (0 to 1).</summary>
    public float TakeHoldShare { get; init; } = 0.25f;

    /// <summary>Lowest grip value used as the drain divisor floor (poorer grip drains no faster than 1 / PoorestGrip).</summary>
    public float PoorestGrip { get; init; } = 0.1f;

    internal ClimbStaminaTuning Validate()
    {
        if (!float.IsFinite(Maximum) || Maximum <= 0f) throw new ArgumentOutOfRangeException(nameof(Maximum));
        if (!float.IsFinite(ClimbDrainPerSecond) || ClimbDrainPerSecond < 0f) throw new ArgumentOutOfRangeException(nameof(ClimbDrainPerSecond));
        if (!float.IsFinite(HangDrainPerSecond) || HangDrainPerSecond < 0f) throw new ArgumentOutOfRangeException(nameof(HangDrainPerSecond));
        if (!float.IsFinite(RecoveryPerSecond) || RecoveryPerSecond < 0f) throw new ArgumentOutOfRangeException(nameof(RecoveryPerSecond));
        if (!float.IsFinite(TakeHoldShare) || TakeHoldShare < 0f || TakeHoldShare > 1f) throw new ArgumentOutOfRangeException(nameof(TakeHoldShare));
        if (!float.IsFinite(PoorestGrip) || PoorestGrip <= 0f || PoorestGrip > 1f) throw new ArgumentOutOfRangeException(nameof(PoorestGrip));
        return this;
    }
}

/// <summary>Plain saveable snapshot of <see cref="ClimbStamina"/>.</summary>
public readonly record struct ClimbStaminaState(float Current, float Maximum, bool Blocked = false);

/// <summary>
/// Optional climbing stamina pool with grip-scaled drain, ground-only recovery, and take-hold reserve threshold.
/// Games with their own shared stamina pool or <see cref="RustyWorlds.Living.Bodies"/> gauge may ignore this helper
/// and consume <see cref="ClimbStep.Exertion"/> and <see cref="ClimbStep.Grip"/> directly.
/// </summary>
public sealed class ClimbStamina
{
    private readonly ClimbStaminaTuning tuning;

    public ClimbStamina(ClimbStaminaTuning? tuning = null)
    {
        this.tuning = (tuning ?? new ClimbStaminaTuning()).Validate();
        Maximum = this.tuning.Maximum;
        Current = Maximum;
    }

    public ClimbStaminaTuning Tuning => tuning;

    public float Maximum { get; private set; }

    public float Current { get; private set; }

    /// <summary>Current stamina as a share of <see cref="Maximum"/>, in [0, 1].</summary>
    public float Share => Maximum > 0f ? Math.Clamp(Current / Maximum, 0f, 1f) : 0f;

    /// <summary>When true (such as numbed or paralysed), stamina cannot recover and the body cannot take hold.</summary>
    public bool Blocked { get; set; }

    /// <summary>Whether there is enough stamina to take hold of a face.</summary>
    public bool CanTakeHold => !Blocked && Current >= Maximum * tuning.TakeHoldShare;

    /// <summary>Whether stamina is spent and the climber must let go.</summary>
    public bool Exhausted => Current <= 0f;

    /// <summary>Whether stamina is at <see cref="Maximum"/>.</summary>
    public bool Full => Current >= Maximum;

    /// <summary>Tallest full-grip face a full bar climbs continuously at <paramref name="climbSpeed"/> m/s.</summary>
    public double ClimbReachMetres(float climbSpeed)
    {
        if (!float.IsFinite(climbSpeed) || climbSpeed < 0f)
            throw new ArgumentOutOfRangeException(nameof(climbSpeed));
        return tuning.ClimbDrainPerSecond > 0f
            ? Maximum / tuning.ClimbDrainPerSecond * climbSpeed
            : double.PositiveInfinity;
    }

    /// <summary>
    /// Advances stamina by <paramref name="seconds"/> under <paramref name="exertion"/>.
    /// Poorer <paramref name="grip"/> scales climbing and hanging drain by <c>1 / clamp(grip, PoorestGrip, 1)</c>.
    /// </summary>
    public void Tick(ClimbExertion exertion, float seconds, float grip = 1f, float drainScale = 1f)
    {
        if (!float.IsFinite(seconds) || seconds < 0f)
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Seconds must be finite and non-negative.");
        if (seconds == 0f) return;

        float effectiveGrip = float.IsFinite(grip) ? Math.Clamp(grip, tuning.PoorestGrip, 1f) : tuning.PoorestGrip;
        float poorer = 1f / effectiveGrip;
        float scale = float.IsFinite(drainScale) && drainScale > 0f ? drainScale : 0f;
        float rate = exertion switch
        {
            ClimbExertion.Climbing => -tuning.ClimbDrainPerSecond * poorer * scale,
            ClimbExertion.Hanging => -tuning.HangDrainPerSecond * poorer * scale,
            ClimbExertion.Resting => Blocked ? 0f : tuning.RecoveryPerSecond,
            _ => 0f,
        };
        Current = Math.Clamp(Current + (rate * seconds), 0f, Maximum);
    }

    /// <summary>Spends stamina directly.</summary>
    public void Spend(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0f)
            throw new ArgumentOutOfRangeException(nameof(amount));
        Current = MathF.Max(0f, Current - amount);
    }

    /// <summary>Recovers stamina directly (returns actual amount recovered; zero while <see cref="Blocked"/>).</summary>
    public float Recover(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0f)
            throw new ArgumentOutOfRangeException(nameof(amount));
        if (Blocked || Current >= Maximum) return 0f;
        float before = Current;
        Current = MathF.Min(Maximum, Current + amount);
        return Current - before;
    }

    /// <summary>Empties stamina immediately.</summary>
    public void Empty() => Current = 0f;

    /// <summary>Resizes and refills stamina to <paramref name="maximum"/>.</summary>
    public void Refill(float maximum)
    {
        if (!float.IsFinite(maximum) || maximum <= 0f)
            throw new ArgumentOutOfRangeException(nameof(maximum));
        Maximum = maximum;
        Current = maximum;
    }

    /// <summary>Captures plain saveable stamina state.</summary>
    public ClimbStaminaState Read() => new(Current, Maximum, Blocked);

    /// <summary>Restores saved stamina state.</summary>
    public void Restore(in ClimbStaminaState state)
    {
        if (!float.IsFinite(state.Maximum) || state.Maximum <= 0f)
            throw new ArgumentOutOfRangeException(nameof(state), state.Maximum, "Maximum stamina must be finite and positive.");
        if (!float.IsFinite(state.Current) || state.Current < 0f)
            throw new ArgumentOutOfRangeException(nameof(state), state.Current, "Current stamina must be finite and non-negative.");
        Maximum = state.Maximum;
        Current = Math.Clamp(state.Current, 0f, state.Maximum);
        Blocked = state.Blocked;
    }
}
