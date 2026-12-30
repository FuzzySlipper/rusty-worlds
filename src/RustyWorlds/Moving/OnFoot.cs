using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace RustyWorlds.Moving;

/// <summary>
/// What <see cref="OnFoot.Prepare"/> tells a game to hand to the Engine's <c>ProposeCharacterStep</c>:
/// the speeds, surface grip, requested stance and any one-step shove or knockback impulse.
/// Worlds never calls the Engine controller itself; the Engine keeps owning sweeps, headroom and contacts.
/// </summary>
public readonly record struct MovePlan
{
    public CharacterControllerConfig Config { get; init; }
    public Vector2 Wish { get; init; }
    public bool CrouchRequested { get; init; }
    public bool SprintRequested { get; init; }
    public Vector3 ExternalVelocity { get; init; }
    public Vector3 ExternalImpulse { get; init; }
    public SurfaceGrip Grip { get; init; }
    public bool SteppingAside { get; init; }

    internal bool RestoreLastingExternal { get; init; }
    internal Vector3 LastingExternalAfter { get; init; }
    internal bool HasExternalInfluence { get; init; }
    internal float ReferenceWalkSpeed { get; init; }
    internal bool WaitIfBlocked { get; init; }
}

/// <summary>
/// One resolved step on foot from the Engine's <see cref="CharacterStepReceipt"/>.
/// One stance and one measure of real deliberate movement drive the eyes, body size, footsteps,
/// exertion, hand sway and how quietly someone moves.
/// </summary>
public readonly record struct MoveStep
{
    /// <summary>The Engine motion to keep for the next step, with any one-step shove removed while real knockback stays.</summary>
    public CharacterMotion Motion { get; init; }

    /// <summary>The Engine's authoritative stance after this step.</summary>
    public CharacterStance Stance { get; init; }
    public CharacterStance RequestedStance { get; init; }
    public bool StandBlocked { get; init; }
    public bool StanceChanged { get; init; }

    /// <summary>Whether the body is still crouched and waiting for headroom to stand up.</summary>
    public bool StandWaits { get; init; }

    /// <summary>Effective capsule size, feet and eyes from the resolved stance.</summary>
    public BodySize Body { get; init; }
    public Vector3 Feet { get; init; }
    public Vector3 Eyes { get; init; }

    public bool Grounded { get; init; }
    public bool Wedged { get; init; }

    /// <summary>Whether running was active and produced real grounded deliberate travel in this step.</summary>
    public bool Sprinting { get; init; }

    /// <summary>Whether movement was asked for on foot, blocked by a wall or steep face, and earned no travel.</summary>
    public bool Blocked { get; init; }

    /// <summary>Whether <see cref="OnFoot"/> stepped aside this step (swimming, flying, riding or lying down).</summary>
    public bool SteppedAside { get; init; }

    public SurfaceGrip Grip { get; init; }

    /// <summary>Planar displacement earned by the character's own legs, excluding shoves, moving supports and origin moves.</summary>
    public Vector3 DeliberateDisplacement { get; init; }

    /// <summary>Metres walked by the character's own legs this step.</summary>
    public float Travelled { get; init; }

    /// <summary>Real deliberate planar speed in metres a second.</summary>
    public float Speed { get; init; }

    /// <summary>Real deliberate speed as a share of reference walk speed (0 when still, blocked, shoved or airborne).</summary>
    public float PaceShare { get; init; }

    /// <summary>Planar displacement caused by shoves or knockback.</summary>
    public Vector3 ShovedDisplacement { get; init; }
    public float Shoved { get; init; }

    /// <summary>Planar displacement carried by a moving platform or support.</summary>
    public Vector3 CarriedDisplacement { get; init; }
    public float Carried { get; init; }

    /// <summary>Whole strides earned on the ground from deliberate travel this step; pushing into a solid wall earns zero.</summary>
    public int StepsEarned { get; init; }

    /// <summary>Whether the body transitioned from airborne to grounded on foot during this step (once per landing; false while swimming).</summary>
    public bool Landed { get; init; }

    /// <summary>Downward impact speed in metres a second on the landing step, or 0 on every non-landing step.</summary>
    public float LandingSpeed { get; init; }
}

/// <summary>What a save keeps of <see cref="OnFoot"/>: the stance and whether standing up is waiting for room. Running is not saved.</summary>
public readonly record struct OnFootState(CharacterStance Stance, bool StandWaits);

/// <summary>
/// Shared on-foot movement policy above the Engine's character controller: decides how fast to ask the Engine to go,
/// which stance to ask for, and what real movement came back from the Engine's receipt.
/// <para>A game calls <see cref="Prepare"/>, passes the resulting config, crouch request and external push directly to
/// <c>ISpatialService.ProposeCharacterStep</c>, and hands the receipt to <see cref="Settle"/>.</para>
/// </summary>
public sealed class OnFoot
{
    private const float WishEpsilonSq = 1e-6f;
    private const float TravelEpsilon = 1e-4f;
    private const float VelocityEpsilonSq = 1e-8f;
    private const float PushSafetyFactor = .85f;
    private const float MaxShoveSpeed = 18f;

    private readonly MoveTuning tuning;
    private readonly IMoveRules? rules;

    private bool wantsCrouch;
    private bool waitIfBlocked;
    private bool pendingStanceChange;
    private bool sprintHeld;
    private bool sprintSwitched;
    private float strideProgress;

    public OnFoot(MoveTuning? tuning = null, IMoveRules? rules = null)
    {
        this.tuning = (tuning ?? new MoveTuning()).Validate();
        this.rules = rules;
    }

    public MoveTuning Tuning => tuning;

    /// <summary>The Engine's last resolved stance.</summary>
    public CharacterStance Stance { get; private set; } = CharacterStance.Standing;

    public bool Crouched => Stance == CharacterStance.Crouched;

    /// <summary>Whether the player currently asks to crouch.</summary>
    public bool WantsCrouch => wantsCrouch;

    /// <summary>Whether the body is crouched under a low roof and will stand as soon as headroom clears.</summary>
    public bool StandWaits { get; private set; }

    /// <summary>Whether running is currently switched on or held (for an on-screen sign).</summary>
    public bool SprintOn => tuning.CanSprint && (sprintHeld || sprintSwitched);

    /// <summary>Whether running was turned on as a switch.</summary>
    public bool SprintSwitched => sprintSwitched;

    /// <summary>
    /// Whether a fresh crouch or stand-up request waits for the next step.
    /// Standing up that waits for room under a low roof is not an act and keeps this false so a waiting world can rest.
    /// </summary>
    public bool AboutTo => pendingStanceChange;

    /// <summary>Metres of deliberate grounded travel accumulated toward the next footstep.</summary>
    public float StrideProgress => strideProgress;

    /// <summary>Total deliberate grounded steps earned since creation or last <see cref="Place"/>.</summary>
    public long TotalSteps { get; private set; }

    /// <summary>
    /// Sets whether crouch is requested. When <paramref name="fromHold"/> is true and the player releases crouch under a low
    /// roof, standing waits until headroom clears; when false (a switch or typed command), a blocked stand drops back to crouched.
    /// </summary>
    public void Crouch(bool down, bool fromHold = false)
    {
        if (down)
        {
            bool changes = Stance != CharacterStance.Crouched;
            wantsCrouch = true;
            StandWaits = false;
            waitIfBlocked = false;
            pendingStanceChange = changes;
            if (!tuning.CanSprintCrouched) sprintSwitched = false;
            return;
        }
        bool alreadyWaiting = fromHold && !wantsCrouch && StandWaits;
        wantsCrouch = false;
        waitIfBlocked = fromHold;
        if (!alreadyWaiting) pendingStanceChange = Stance == CharacterStance.Crouched;
    }

    /// <summary>
    /// Flips crouch as a switch. By default (<paramref name="waitIfBlocked"/> false), a stand that fails for want of headroom
    /// drops back to crouched until the next press; with <paramref name="waitIfBlocked"/> true, standing waits for room.
    /// Pressing again while waiting cancels the pending stand.
    /// </summary>
    public void ToggleCrouch(bool waitIfBlocked = false)
    {
        if (Stance == CharacterStance.Crouched)
        {
            if (StandWaits)
            {
                wantsCrouch = true;
                StandWaits = false;
                this.waitIfBlocked = false;
                pendingStanceChange = false;
                return;
            }
            wantsCrouch = false;
            this.waitIfBlocked = waitIfBlocked;
            pendingStanceChange = true;
            return;
        }
        wantsCrouch = true;
        StandWaits = false;
        this.waitIfBlocked = false;
        pendingStanceChange = true;
        if (!tuning.CanSprintCrouched) sprintSwitched = false;
    }

    /// <summary>Sets held running on or off. Ignored when running is disabled.</summary>
    public void Sprint(bool on)
    {
        if (!tuning.CanSprint)
        {
            sprintHeld = false;
            sprintSwitched = false;
            return;
        }
        sprintHeld = on;
        if (!on) sprintSwitched = false;
    }

    /// <summary>Flips switched running on or off. Ignored when running is disabled.</summary>
    public void ToggleSprint()
    {
        if (!tuning.CanSprint)
        {
            sprintHeld = false;
            sprintSwitched = false;
            return;
        }
        if (sprintSwitched)
        {
            sprintSwitched = false;
            return;
        }
        CharacterStance effective = EffectiveSpeedStance();
        if (effective == CharacterStance.Standing || tuning.CanSprintCrouched) sprintSwitched = true;
    }

    /// <summary>Ends switched running (for knockdowns, throws or other interruptions) so it does not resume on its own.</summary>
    public void DropSprint() => sprintSwitched = false;

    /// <summary>Drops held and switched running and any unattempted stance change, keeping the current stance and any waiting stand.</summary>
    public void ReleaseInput()
    {
        sprintHeld = false;
        sprintSwitched = false;
        pendingStanceChange = false;
        wantsCrouch = Stance == CharacterStance.Crouched && !StandWaits;
    }

    /// <summary>Sets the body at rest in this stance after placement, teleport or crossing.</summary>
    public void Place(CharacterStance stance, bool standWaits = false)
    {
        Stance = stance;
        StandWaits = stance == CharacterStance.Crouched && standWaits;
        wantsCrouch = stance == CharacterStance.Crouched && !StandWaits;
        waitIfBlocked = StandWaits;
        pendingStanceChange = false;
        sprintHeld = false;
        sprintSwitched = false;
        strideProgress = 0f;
        TotalSteps = 0;
    }

    /// <summary>The scene origin moved. Earns no travel, no steps and changes no stance.</summary>
    public void MoveOrigin(Vector3 by) { }

    /// <summary>Reads the saveable stance state. Running is never saved.</summary>
    public OnFootState Read() => new(Stance, StandWaits);

    /// <summary>Restores the saved stance and waiting stand; running and partial strides start fresh.</summary>
    public void Restore(in OnFootState state)
    {
        Stance = state.Stance;
        StandWaits = state.Stance == CharacterStance.Crouched && state.StandWaits;
        wantsCrouch = state.Stance == CharacterStance.Crouched && !StandWaits;
        waitIfBlocked = StandWaits;
        pendingStanceChange = false;
        sprintHeld = false;
        sprintSwitched = false;
        strideProgress = 0f;
    }

    /// <summary>
    /// Prepares the Engine configuration, stance request and external push for one step.
    /// </summary>
    /// <param name="baseline">The game's base Engine character controller configuration.</param>
    /// <param name="motion">The Engine character motion before this step.</param>
    /// <param name="way">Which way the player asks to go across the floor (X right, Y forward).</param>
    /// <param name="grip">How the ground underfoot grips and slows this step.</param>
    /// <param name="seconds">Length of this step, in seconds.</param>
    /// <param name="shove">One-step displacement shove in metres (such as from <c>Doing.Goes()</c>), swept once and not fed into the next step.</param>
    /// <param name="impulse">One-shot knockback impulse in metres a second, handed to the Engine so it decays naturally over later steps.</param>
    /// <param name="aside">True while swimming, flying, riding or lying down: <see cref="OnFoot"/> steps aside and earns no steps.</param>
    public MovePlan Prepare(
        CharacterControllerConfig baseline,
        in CharacterMotion motion,
        Vector2 way,
        in SurfaceGrip grip,
        float seconds,
        Vector3 shove = default,
        Vector3 impulse = default,
        bool aside = false)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f)
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Step seconds must be finite and positive.");

        Stance = motion.Stance;
        if (Stance == CharacterStance.Standing) StandWaits = false;

        if (aside)
        {
            sprintSwitched = false;
            strideProgress = 0f;
            pendingStanceChange = false;
            return new MovePlan
            {
                Config = baseline,
                Wish = way,
                CrouchRequested = wantsCrouch,
                SprintRequested = false,
                ExternalVelocity = Vector3.Zero,
                ExternalImpulse = impulse,
                Grip = grip,
                SteppingAside = true,
                HasExternalInfluence = impulse.LengthSquared() > VelocityEpsilonSq || motion.ExternalVelocity.LengthSquared() > VelocityEpsilonSq,
                ReferenceWalkSpeed = tuning.WalkSpeed,
                WaitIfBlocked = waitIfBlocked,
            };
        }

        bool hasWish = way.LengthSquared() > WishEpsilonSq;
        if (sprintSwitched && !hasWish && !tuning.KeepSprintWhenStopped) sprintSwitched = false;

        CharacterStance speedStance = Stance;
        if ((speedStance == CharacterStance.Crouched || wantsCrouch) && !tuning.CanSprintCrouched) sprintSwitched = false;

        bool wantsSprint = tuning.CanSprint
            && (sprintHeld || sprintSwitched)
            && hasWish
            && (!tuning.SprintNeedsForward || way.Y > .01f)
            && ((speedStance == CharacterStance.Standing && !wantsCrouch) || tuning.CanSprintCrouched);

        MoveContext context = new(speedStance, wantsSprint, way, grip, motion.Grounded);
        MoveSpeeds speeds = rules is not null ? rules.Speeds(context) : tuning.DefaultSpeeds(context);
        CharacterControllerConfig config = speeds.Apply(baseline);
        config = config with { Ground = grip.Apply(config.Ground) };

        bool hasShove = shove.LengthSquared() > 1e-10f;
        bool hasImpulse = impulse.LengthSquared() > VelocityEpsilonSq;
        Vector3 externalVelocity = Vector3.Zero;
        Vector3 externalImpulse = impulse;
        Vector3 lastingExternalAfter = Vector3.Zero;
        bool restoreLastingExternal = false;

        if (hasShove)
        {
            float maxSpeed = MaxSafeExternalSpeed(config, seconds);
            Vector3 shoveVelocity = ClampMagnitude(shove / seconds, maxSpeed);
            Vector3 lastingBefore = motion.ExternalVelocity + impulse * config.ExternalMotion.ImpulseScale;
            restoreLastingExternal = true;
            externalImpulse = Vector3.Zero;

            if (lastingBefore.LengthSquared() <= VelocityEpsilonSq)
            {
                externalVelocity = shoveVelocity;
                lastingExternalAfter = Vector3.Zero;
            }
            else
            {
                // Keep lasting knockback/impulse separately so the one-step shove affects this sweep only.
                Vector3 combined = ClampMagnitude(lastingBefore + shoveVelocity, maxSpeed);
                // The Engine treats zero ExternalVelocity as "keep existing motion.ExternalVelocity", so an exact
                // cancellation sends a tiny non-zero vector to cancel this sweep without losing next step's knockback.
                externalVelocity = combined.LengthSquared() > 1e-10f
                    ? combined
                    : Vector3.Normalize(shoveVelocity) * 1e-5f;
                lastingExternalAfter = DecayExternal(lastingBefore, config.ExternalMotion, seconds);
            }
        }

        return new MovePlan
        {
            Config = config,
            Wish = way,
            CrouchRequested = wantsCrouch,
            SprintRequested = wantsSprint,
            ExternalVelocity = externalVelocity,
            ExternalImpulse = externalImpulse,
            Grip = grip,
            SteppingAside = false,
            RestoreLastingExternal = restoreLastingExternal,
            LastingExternalAfter = lastingExternalAfter,
            HasExternalInfluence = hasShove || hasImpulse || motion.ExternalVelocity.LengthSquared() > VelocityEpsilonSq,
            ReferenceWalkSpeed = MathF.Max(tuning.WalkSpeed, 1e-4f),
            WaitIfBlocked = waitIfBlocked,
        };
    }

    /// <summary>
    /// Feeds the Engine's accepted <see cref="CharacterStepReceipt"/> back to update stance, count deliberate steps,
    /// separate deliberate travel from shoves and moving supports, and strip any one-step shove from the returned motion.
    /// </summary>
    public MoveStep Settle(in MovePlan plan, in CharacterMotion before, in CharacterStepReceipt receipt, float seconds)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f)
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Step seconds must be finite and positive.");

        pendingStanceChange = false;
        CharacterStance resolved = receipt.Motion.Stance;
        bool stanceChanged = before.Stance != resolved;
        bool standBlocked = receipt.Stance.Blocked && resolved == CharacterStance.Crouched && !plan.CrouchRequested;

        Stance = resolved;
        if (resolved == CharacterStance.Standing)
        {
            StandWaits = false;
            waitIfBlocked = false;
            wantsCrouch = false;
        }
        else if (standBlocked)
        {
            if (plan.WaitIfBlocked)
            {
                StandWaits = true;
                wantsCrouch = false;
            }
            else
            {
                // Switched crouch drops a refused stand until the next press (docs/actions.md).
                StandWaits = false;
                waitIfBlocked = false;
                wantsCrouch = true;
            }
        }
        else if (plan.CrouchRequested)
        {
            StandWaits = false;
            wantsCrouch = true;
        }

        CharacterMotion settledMotion = SettleMotion(plan, receipt);

        Vector2 totalPlanar = Horizontal(receipt.Displacement);
        Vector2 carriedPlanar = receipt.Platform.Present ? Horizontal(receipt.Platform.CarriedDisplacement) : Vector2.Zero;
        Vector2 relativePlanar = totalPlanar - carriedPlanar;

        Vector2 deliberatePlanar;
        Vector2 shovedPlanar;

        if (plan.SteppingAside)
        {
            deliberatePlanar = Vector2.Zero;
            shovedPlanar = plan.HasExternalInfluence ? relativePlanar : Vector2.Zero;
            strideProgress = 0f;
        }
        else
        {
            SplitPlanar(plan, before, receipt, relativePlanar, seconds, out deliberatePlanar, out shovedPlanar);
        }

        float travelled = deliberatePlanar.Length();
        if (travelled < TravelEpsilon)
        {
            travelled = 0f;
            deliberatePlanar = Vector2.Zero;
        }

        float shoved = shovedPlanar.Length();
        if (shoved < TravelEpsilon)
        {
            shoved = 0f;
            shovedPlanar = Vector2.Zero;
        }

        float carried = carriedPlanar.Length();
        if (carried < TravelEpsilon)
        {
            carried = 0f;
            carriedPlanar = Vector2.Zero;
        }

        int stepsEarned = 0;
        if (!plan.SteppingAside && receipt.Motion.Grounded && travelled > 0f && tuning.StrideLength > 0f)
        {
            strideProgress += travelled;
            stepsEarned = (int)(strideProgress / tuning.StrideLength);
            if (stepsEarned > 0)
            {
                strideProgress -= stepsEarned * tuning.StrideLength;
                TotalSteps += stepsEarned;
            }
        }

        float speed = travelled / seconds;
        float paceShare = !plan.SteppingAside && receipt.Motion.Grounded && travelled > 0f
            ? speed / plan.ReferenceWalkSpeed
            : 0f;
        bool sprinting = !plan.SteppingAside && plan.SprintRequested && receipt.Motion.Grounded && travelled > 0f;
        bool blocked = !plan.SteppingAside
            && plan.Wish.LengthSquared() > WishEpsilonSq
            && travelled == 0f
            && (receipt.BlockFlags != CharacterBlockFlags.None || receipt.Motion.Wedged);

        float height = resolved == CharacterStance.Crouched ? plan.Config.Shape.CrouchedHeight : plan.Config.Shape.StandingHeight;
        float eyeBelow = resolved == CharacterStance.Crouched ? tuning.CrouchedEyeBelowTop : tuning.StandingEyeBelowTop;
        Vector3 position = receipt.Transform.Translation;
        BodySize body = new(plan.Config.Shape.Radius, height);
        Vector3 feet = position - Vector3.UnitY * (height / 2f);
        Vector3 eyes = position + Vector3.UnitY * (height / 2f - eyeBelow);

        bool landed = !plan.SteppingAside && !before.Grounded && receipt.Motion.Grounded;
        float landingSpeed = 0f;
        if (landed)
        {
            float preDown = MathF.Max(0f, -(before.ControlledVelocity.Y + before.ExternalVelocity.Y));
            float stepDown = MathF.Max(0f, -receipt.Displacement.Y / seconds);
            landingSpeed = MathF.Max(preDown, stepDown);
        }

        return new MoveStep
        {
            Motion = settledMotion,
            Stance = resolved,
            RequestedStance = receipt.Stance.Requested,
            StandBlocked = standBlocked,
            StanceChanged = stanceChanged,
            StandWaits = StandWaits,
            Body = body,
            Feet = feet,
            Eyes = eyes,
            Grounded = receipt.Motion.Grounded,
            Wedged = receipt.Motion.Wedged,
            Sprinting = sprinting,
            Blocked = blocked,
            SteppedAside = plan.SteppingAside,
            Grip = plan.Grip,
            DeliberateDisplacement = new Vector3(deliberatePlanar.X, 0f, deliberatePlanar.Y),
            Travelled = travelled,
            Speed = speed,
            PaceShare = paceShare,
            ShovedDisplacement = new Vector3(shovedPlanar.X, 0f, shovedPlanar.Y),
            Shoved = shoved,
            CarriedDisplacement = new Vector3(carriedPlanar.X, 0f, carriedPlanar.Y),
            Carried = carried,
            StepsEarned = stepsEarned,
            Landed = landed,
            LandingSpeed = landingSpeed,
        };
    }

    private CharacterStance EffectiveSpeedStance() => Stance;

    private static CharacterMotion SettleMotion(in MovePlan plan, in CharacterStepReceipt receipt)
    {
        CharacterMotion after = receipt.Motion;
        if (!plan.RestoreLastingExternal || receipt.Tether.Attached) return after;
        return after with { ExternalVelocity = plan.LastingExternalAfter };
    }

    private static Vector3 DecayExternal(Vector3 velocity, in CharacterExternalMotionConfig external, float seconds)
    {
        float speed = velocity.Length();
        if (speed <= 0f) return Vector3.Zero;
        float next = MathF.Min(
            MathF.Max(speed - external.ExternalDecayPerSecond * seconds, 0f),
            external.MaximumExternalSpeed);
        return next <= 0f ? Vector3.Zero : velocity * (next / speed);
    }

    private static void SplitPlanar(
        in MovePlan plan,
        in CharacterMotion before,
        in CharacterStepReceipt receipt,
        Vector2 relativePlanar,
        float seconds,
        out Vector2 deliberate,
        out Vector2 shoved)
    {
        bool hadExternal = plan.HasExternalInfluence
            || Horizontal(receipt.Motion.ExternalVelocity).LengthSquared() > VelocityEpsilonSq;
        if (!hadExternal)
        {
            deliberate = relativePlanar;
            shoved = Vector2.Zero;
            return;
        }

        if (relativePlanar.LengthSquared() <= 1e-10f
            || (plan.Wish.LengthSquared() <= WishEpsilonSq
                && Horizontal(before.ControlledVelocity).LengthSquared() <= VelocityEpsilonSq))
        {
            deliberate = Vector2.Zero;
            shoved = relativePlanar;
            return;
        }

        Vector2 controlledAfter = Horizontal(receipt.Motion.ControlledVelocity);
        float controlledSpeed = controlledAfter.Length();
        if (controlledSpeed <= 1e-4f)
        {
            deliberate = Vector2.Zero;
            shoved = relativePlanar;
            return;
        }

        Vector2 direction = controlledAfter / controlledSpeed;
        float along = Vector2.Dot(relativePlanar, direction);
        float deliberateLength = Math.Clamp(along, 0f, controlledSpeed * seconds);
        deliberate = direction * deliberateLength;
        shoved = relativePlanar - deliberate;
    }

    private static float MaxSafeExternalSpeed(in CharacterControllerConfig config, float seconds)
    {
        float dt = MathF.Max(seconds, 1f / 120f);
        float solverLimit = config.Solver.MaximumDisplacementPerStep / dt * PushSafetyFactor;
        return MathF.Min(MaxShoveSpeed, solverLimit);
    }

    private static Vector3 ClampMagnitude(Vector3 vector, float max)
    {
        float length = vector.Length();
        return length > max && max > 0f ? vector * (max / length) : vector;
    }

    private static Vector2 Horizontal(Vector3 value) => new(value.X, value.Z);
}
