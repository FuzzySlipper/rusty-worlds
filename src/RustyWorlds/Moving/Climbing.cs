using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace RustyWorlds.Moving;

/// <summary>Game-supplied tuning for wall climbing speed, rail reach, grab window, and release policy.</summary>
public sealed record ClimbTuning
{
    /// <summary>Base climbing speed along the wall rail, in metres a second.</summary>
    public float Speed { get; init; } = 2.5f;

    /// <summary>How far from the rail the Engine attaches to it (<see cref="CharacterMovementRequest.ClimbReach"/>), in metres.</summary>
    public float Reach { get; init; } = 0.6f;

    /// <summary>
    /// How long after <see cref="Climbing.RequestClimb"/> the climber keeps trying to grab a face they reach, in seconds.
    /// Zero restricts grabbing to the single next step.
    /// </summary>
    public float TakeHoldWindowSeconds { get; init; } = 0.5f;

    /// <summary>Minimum absolute vertical intent that counts as <see cref="ClimbExertion.Climbing"/> rather than <see cref="ClimbExertion.Hanging"/>.</summary>
    public float MovingIntentThreshold { get; init; } = 0.1f;

    /// <summary>Whether a crouched body may take or keep hold of a wall.</summary>
    public bool AllowCrouched { get; init; }

    /// <summary>Whether pressing jump releases an active wall climb.</summary>
    public bool ReleaseOnJump { get; init; } = true;

    /// <summary>When true, climbing downward while standing on solid ground automatically releases the wall.</summary>
    public bool ReleaseOnGroundDescent { get; init; }

    internal ClimbTuning Validate()
    {
        if (!float.IsFinite(Speed) || Speed < 0f) throw new ArgumentOutOfRangeException(nameof(Speed));
        if (!float.IsFinite(Reach) || Reach <= 0f) throw new ArgumentOutOfRangeException(nameof(Reach));
        if (!float.IsFinite(TakeHoldWindowSeconds) || TakeHoldWindowSeconds < 0f) throw new ArgumentOutOfRangeException(nameof(TakeHoldWindowSeconds));
        if (!float.IsFinite(MovingIntentThreshold) || MovingIntentThreshold < 0f || MovingIntentThreshold > 1f) throw new ArgumentOutOfRangeException(nameof(MovingIntentThreshold));
        return this;
    }
}

/// <summary>Facts passed to <see cref="IClimbRules"/> once a candidate hold has been found for one step.</summary>
public readonly record struct ClimbContext(
    ClimbGrip Grip,
    ClimbHold Hold,
    CharacterStance Stance,
    float VerticalIntent,
    bool Grounded);

/// <summary>
/// Optional game-supplied rules for wall climbing eligibility, speed scaling, grip modification, and stamina drain scaling
/// (such as Climbing skill, claws, spells, encumbrance, or shared game stamina).
/// </summary>
public interface IClimbRules
{
    /// <summary>
    /// Fast pre-query eligibility check: whether the climber may attempt to take or keep a hold this step.
    /// Returning false skips <see cref="IClimbHoldQuery.FindHold"/> entirely (zero raycasts).
    /// </summary>
    bool CanClimb(ClimbGrip grip, CharacterStance stance) => true;

    /// <summary>Hold-specific eligibility check after a candidate hold is found (e.g. minimum grip or skill threshold).</summary>
    bool CanHold(in ClimbContext context) => true;

    /// <summary>Optional climb speed override in metres a second; null uses <see cref="ClimbTuning.Speed"/>.</summary>
    float? ClimbSpeed(in ClimbContext context) => null;

    /// <summary>Optional effective grip in [0, 1] (e.g. climbing gloves, species claws, spells); null keeps <see cref="ClimbHold.Grip"/>.</summary>
    float? EffectiveGrip(in ClimbContext context) => null;

    /// <summary>Optional multiplier for <see cref="ClimbStamina"/> drain while climbing or hanging; null uses 1.</summary>
    float? DrainScale(in ClimbContext context) => null;
}

/// <summary>
/// What <see cref="Climbing.Prepare"/> tells a game to pass to <see cref="OnFoot.Prepare"/> (<c>aside: plan.Climbing</c>)
/// and directly to the Engine's <c>ISpatialService.ProposeCharacterStep</c>.
/// Worlds never calls <c>ProposeCharacterStep</c> itself.
/// </summary>
public readonly record struct ClimbPlan
{
    /// <summary>Whether this step requests <see cref="CharacterMovementMode.Climbing"/> from the Engine.</summary>
    public bool Climbing { get; init; }

    /// <summary>The grip intent resolved for this step (<see cref="ClimbGrip.None"/> skips all hold queries).</summary>
    public ClimbGrip Grip { get; init; }

    /// <summary>The Engine climbing movement request (default when not climbing).</summary>
    public CharacterMovementRequest Movement { get; init; }

    /// <summary>The hold returned by <see cref="IClimbHoldQuery"/> (or default when no query ran).</summary>
    public ClimbHold Hold { get; init; }

    /// <summary>Effective hold grip in [0, 1] after <see cref="IClimbRules.EffectiveGrip"/>.</summary>
    public float EffectiveGrip { get; init; }

    /// <summary>Resolved climbing speed in metres a second.</summary>
    public float Speed { get; init; }

    internal float DrainScale { get; init; }
}

/// <summary>Authoritative climbing facts settled from one Engine <see cref="CharacterStepReceipt"/>.</summary>
public readonly record struct ClimbStep
{
    /// <summary>Whether the Engine kept the body attached to the climb rail after this step.</summary>
    public bool Attached { get; init; }

    /// <summary>True on the exact step the climber transitioned from detached to attached.</summary>
    public bool Grabbed { get; init; }

    /// <summary>True on the exact step the climber transitioned from attached to detached.</summary>
    public bool Released { get; init; }

    /// <summary>Exertion category for stamina or gauge updates (<see cref="ClimbExertion"/>).</summary>
    public ClimbExertion Exertion { get; init; }

    /// <summary>Effective hold grip in [0, 1] while attached, or 0 when detached.</summary>
    public float Grip { get; init; }

    /// <summary>Why the face ahead stops or refused the climb (<see cref="ClimbStop"/>).</summary>
    public ClimbStop Stop { get; init; }

    /// <summary>Whether the current face tops out onto a ledge or walkable slope.</summary>
    public bool TopsOut { get; init; }

    /// <summary>Unsigned vertical distance climbed along the wall during this step, in metres.</summary>
    public float ClimbedMetres { get; init; }

    /// <summary>Signed vertical displacement along the wall during this step, in metres.</summary>
    public float VerticalDelta { get; init; }

    /// <summary>The hold evaluated during <see cref="Climbing.Prepare"/>.</summary>
    public ClimbHold Hold { get; init; }
}

/// <summary>Plain saveable state of <see cref="Climbing"/> so saving and reloading mid-wall keeps attachment without dropping the climber.</summary>
public readonly record struct ClimbSaveState(
    bool Attached,
    float TakeHoldSeconds = 0f,
    float LastGrip = 0f,
    ClimbStop LastStop = ClimbStop.None);

/// <summary>
/// Shared wall-climbing state machine above the Engine's <see cref="CharacterMovementMode.Climbing"/> rail solver.
/// Mirrors <see cref="OnFoot"/> and <see cref="InWater"/>: never wraps <c>ISpatialService.ProposeCharacterStep</c>,
/// performs zero hold queries and zero allocations while walking (<see cref="ClimbGrip.None"/>), and settles
/// authoritative attachment from <see cref="CharacterStepReceipt.Movement"/>.
/// </summary>
public sealed class Climbing
{
    private const float TravelEpsilon = 1e-4f;

    private readonly IClimbHoldQuery query;
    private readonly ClimbTuning tuning;
    private readonly IClimbRules? rules;
    private readonly ClimbStamina? stamina;

    private bool attached;
    private bool letGoPending;
    private bool takeHoldOnce;
    private float takeHoldSeconds;
    private float lastGrip;
    private ClimbStop lastStop;
    private ClimbHold lastHold;

    public Climbing(
        IClimbHoldQuery query,
        ClimbTuning? tuning = null,
        IClimbRules? rules = null,
        ClimbStamina? stamina = null)
    {
        this.query = query ?? throw new ArgumentNullException(nameof(query));
        this.tuning = (tuning ?? new ClimbTuning()).Validate();
        this.rules = rules;
        this.stamina = stamina;
    }

    public ClimbTuning Tuning => tuning;

    /// <summary>Optional stamina tracker attached to this climber, or null when managed by the game.</summary>
    public ClimbStamina? Stamina => stamina;

    /// <summary>Whether the climber is currently attached to a wall according to the latest Engine receipt.</summary>
    public bool Attached => attached;

    /// <summary>Remaining grab window in seconds after <see cref="RequestClimb"/>.</summary>
    public float TakeHoldSeconds => takeHoldSeconds;

    /// <summary>Effective grip of the last attached hold, or 0 when detached.</summary>
    public float Grip => lastGrip;

    /// <summary>Most recent <see cref="ClimbStop"/> observed.</summary>
    public ClimbStop Stop => lastStop;

    /// <summary>Most recent <see cref="ClimbHold"/> returned by the hold query.</summary>
    public ClimbHold LastHold => lastHold;

    /// <summary>Total vertical metres climbed since creation or last <see cref="Place"/>.</summary>
    public float TotalClimbedMetres { get; private set; }

    /// <summary>
    /// Handles a deliberate climb action: if currently holding a wall, lets go on the next step;
    /// otherwise opens the take-hold window (<see cref="ClimbTuning.TakeHoldWindowSeconds"/>) to grab a face in front.
    /// </summary>
    public void RequestClimb()
    {
        if (attached)
        {
            letGoPending = true;
            takeHoldSeconds = 0f;
            takeHoldOnce = false;
            return;
        }

        letGoPending = false;
        takeHoldSeconds = tuning.TakeHoldWindowSeconds;
        takeHoldOnce = tuning.TakeHoldWindowSeconds <= 0f;
    }

    /// <summary>Explicitly releases an active climb on the next step and cancels any pending grab window.</summary>
    public void Release()
    {
        if (attached) letGoPending = true;
        takeHoldSeconds = 0f;
        takeHoldOnce = false;
    }

    /// <summary>Resets climbing state after placement, teleport, or scene crossing.</summary>
    public void Place(bool attached = false)
    {
        this.attached = attached;
        letGoPending = false;
        takeHoldOnce = false;
        takeHoldSeconds = 0f;
        lastGrip = attached ? 1f : 0f;
        lastStop = ClimbStop.None;
        lastHold = default;
        TotalClimbedMetres = 0f;
    }

    /// <summary>The scene origin moved. Shifts cached rail coordinates without detaching or earning travel.</summary>
    public void MoveOrigin(Vector3 by)
    {
        if (lastHold.Holdable)
            lastHold = lastHold with { RailBase = lastHold.RailBase + by };
    }

    /// <summary>Reads the plain saveable climbing state.</summary>
    public ClimbSaveState Read() => new(attached, takeHoldSeconds, lastGrip, lastStop);

    /// <summary>Restores saved climbing state so reloading mid-wall resumes holding on the next step.</summary>
    public void Restore(in ClimbSaveState state)
    {
        if (!float.IsFinite(state.TakeHoldSeconds) || state.TakeHoldSeconds < 0f)
            throw new ArgumentOutOfRangeException(nameof(state), state.TakeHoldSeconds, "TakeHoldSeconds must be finite and non-negative.");
        if (!float.IsFinite(state.LastGrip) || state.LastGrip < 0f || state.LastGrip > 1f)
            throw new ArgumentOutOfRangeException(nameof(state), state.LastGrip, "LastGrip must be finite and within [0, 1].");

        attached = state.Attached;
        takeHoldSeconds = state.Attached ? 0f : state.TakeHoldSeconds;
        lastGrip = state.Attached ? state.LastGrip : 0f;
        lastStop = state.LastStop;
        letGoPending = false;
        takeHoldOnce = false;
        lastHold = default;
    }

    /// <summary>
    /// Prepares the climbing movement request for one step.
    /// When neither holding nor taking hold (<see cref="ClimbGrip.None"/>), returns immediately with zero hold queries
    /// and zero allocations.
    /// </summary>
    public ClimbPlan Prepare(
        Vector3 feet,
        BodySize body,
        Vector3 forward,
        float verticalIntent,
        float seconds,
        in CharacterMotion motionBefore,
        bool jumpPressed = false,
        bool aside = false)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f)
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Step seconds must be finite and positive.");
        if (!float.IsFinite(verticalIntent))
            throw new ArgumentOutOfRangeException(nameof(verticalIntent), verticalIntent, "Vertical intent must be finite.");

        ClimbGrip grip = ResolveGrip(motionBefore, verticalIntent, jumpPressed, aside);
        if (grip == ClimbGrip.None)
        {
            return new ClimbPlan
            {
                Climbing = false,
                Grip = ClimbGrip.None,
                Movement = default,
                Hold = default,
                EffectiveGrip = 0f,
                Speed = 0f,
                DrainScale = 1f,
            };
        }

        if (rules is not null && !rules.CanClimb(grip, motionBefore.Stance))
        {
            return new ClimbPlan
            {
                Climbing = false,
                Grip = grip,
                Movement = default,
                Hold = default,
                EffectiveGrip = 0f,
                Speed = 0f,
                DrainScale = 1f,
            };
        }

        ClimbQueryContext queryContext = new(feet, body, motionBefore.Stance, forward, verticalIntent, grip);
        ClimbHold hold = query.FindHold(in queryContext);
        lastHold = hold;

        if (!hold.Holdable || hold.RailHeight <= 0f)
        {
            return new ClimbPlan
            {
                Climbing = false,
                Grip = grip,
                Movement = default,
                Hold = hold,
                EffectiveGrip = 0f,
                Speed = 0f,
                DrainScale = 1f,
            };
        }

        ClimbContext context = new(grip, hold, motionBefore.Stance, verticalIntent, motionBefore.Grounded);
        if (rules is not null && !rules.CanHold(in context))
        {
            return new ClimbPlan
            {
                Climbing = false,
                Grip = grip,
                Movement = default,
                Hold = hold,
                EffectiveGrip = 0f,
                Speed = 0f,
                DrainScale = 1f,
            };
        }

        float rawGrip = rules?.EffectiveGrip(in context) ?? hold.Grip;
        float effectiveGrip = float.IsFinite(rawGrip) ? Math.Clamp(rawGrip, 0f, 1f) : 0f;
        if (effectiveGrip <= 0f)
        {
            ClimbHold looseHold = hold with { Holdable = false, Grip = 0f, Stop = ClimbStop.Loose };
            lastHold = looseHold;
            return new ClimbPlan
            {
                Climbing = false,
                Grip = grip,
                Movement = default,
                Hold = looseHold,
                EffectiveGrip = 0f,
                Speed = 0f,
                DrainScale = 1f,
            };
        }

        float rawSpeed = rules?.ClimbSpeed(in context) ?? tuning.Speed;
        float speed = float.IsFinite(rawSpeed) && rawSpeed > 0f ? rawSpeed : 0f;
        float rawDrain = rules?.DrainScale(in context) ?? 1f;
        float drainScale = float.IsFinite(rawDrain) && rawDrain >= 0f ? rawDrain : 1f;

        Vector3 centerOffset = new(0f, body.Height * 0.5f, 0f);
        Vector3 railFrom = hold.RailBase + centerOffset;
        Vector3 railTo = railFrom + new Vector3(0f, hold.RailHeight, 0f);
        float clampedIntent = Math.Clamp(verticalIntent, -1f, 1f);
        CharacterMovementRequest movement = CharacterMovementRequest.Climb(
            railFrom,
            railTo,
            clampedIntent,
            speed,
            tuning.Reach);

        return new ClimbPlan
        {
            Climbing = true,
            Grip = grip,
            Movement = movement,
            Hold = hold,
            EffectiveGrip = effectiveGrip,
            Speed = speed,
            DrainScale = drainScale,
        };
    }

    /// <summary>
    /// Settles authoritative attachment, grab/release transitions, exertion, climbed distance, and optional
    /// <see cref="ClimbStamina"/> from the Engine's <see cref="CharacterStepReceipt"/>.
    /// </summary>
    public ClimbStep Settle(in ClimbPlan plan, in CharacterStepReceipt receipt, float verticalIntent, float seconds)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f)
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Step seconds must be finite and positive.");
        if (!float.IsFinite(verticalIntent))
            throw new ArgumentOutOfRangeException(nameof(verticalIntent), verticalIntent, "Vertical intent must be finite.");

        bool wasAttached = attached;
        bool nowAttached = plan.Climbing && receipt.Movement.ClimbAttached;
        if (nowAttached
            && tuning.ReleaseOnGroundDescent
            && verticalIntent < -tuning.MovingIntentThreshold
            && (receipt.Motion.Grounded
                || receipt.Ground.Present
                || (receipt.Contact.Present && receipt.Contact.Normal.Y > 0.5f)
                || (plan.Speed > 0f && receipt.Displacement.Y > -TravelEpsilon)))
        {
            nowAttached = false;
        }
        attached = nowAttached;

        bool grabbed = !wasAttached && nowAttached;
        bool released = wasAttached && !nowAttached;

        letGoPending = false;
        takeHoldOnce = false;
        takeHoldSeconds = nowAttached ? 0f : MathF.Max(0f, takeHoldSeconds - seconds);

        ClimbExertion exertion = nowAttached
            ? MathF.Abs(verticalIntent) > tuning.MovingIntentThreshold
                ? ClimbExertion.Climbing
                : ClimbExertion.Hanging
            : receipt.Motion.Grounded || receipt.Motion.Wedged
                ? ClimbExertion.Resting
                : ClimbExertion.Airborne;

        float activeGrip = nowAttached ? plan.EffectiveGrip : 0f;
        lastGrip = activeGrip;

        ClimbStop stop = plan.Grip != ClimbGrip.None ? plan.Hold.Stop : ClimbStop.None;
        lastStop = stop;

        float verticalDelta = nowAttached ? receipt.Displacement.Y : 0f;
        float climbedMetres = MathF.Abs(verticalDelta);
        if (climbedMetres < TravelEpsilon)
        {
            climbedMetres = 0f;
            verticalDelta = 0f;
        }
        else
        {
            TotalClimbedMetres += climbedMetres;
        }

        stamina?.Tick(exertion, seconds, nowAttached ? activeGrip : 1f, plan.DrainScale);

        return new ClimbStep
        {
            Attached = nowAttached,
            Grabbed = grabbed,
            Released = released,
            Exertion = exertion,
            Grip = activeGrip,
            Stop = stop,
            TopsOut = nowAttached && plan.Hold.TopsOut,
            ClimbedMetres = climbedMetres,
            VerticalDelta = verticalDelta,
            Hold = plan.Hold,
        };
    }

    private ClimbGrip ResolveGrip(in CharacterMotion motionBefore, float verticalIntent, bool jumpPressed, bool aside)
    {
        if (aside || (jumpPressed && tuning.ReleaseOnJump))
            return ClimbGrip.None;

        if (!tuning.AllowCrouched && motionBefore.Stance == CharacterStance.Crouched)
            return ClimbGrip.None;

        if (attached)
        {
            if (letGoPending) return ClimbGrip.None;
            if (stamina is { Exhausted: true }) return ClimbGrip.None;
            if (tuning.ReleaseOnGroundDescent && motionBefore.Grounded && verticalIntent < -tuning.MovingIntentThreshold)
                return ClimbGrip.None;
            return ClimbGrip.Holding;
        }

        if ((takeHoldSeconds > 0f || takeHoldOnce) && stamina is not { CanTakeHold: false })
            return ClimbGrip.Taking;

        return ClimbGrip.None;
    }
}
