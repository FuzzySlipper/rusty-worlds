using System.Numerics;
using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;
using RustyWorlds.Moving;
using RustyWorlds.Playing;
using ActorHands = RustyWorlds.Actors.Hands;

namespace RustyWorlds.Holding;

/// <summary>
/// Independent intensity amounts for each piece of first-person gait and blow presentation, each in [0, 1].
/// All default to 0 (<see cref="None"/>) so existing scenes and games see zero change until they opt in;
/// every piece can be tuned or turned down to 0 independently.
/// </summary>
public sealed record MotionAmounts
{
    /// <summary>All amounts at 0: produces exact <see cref="ViewOffset.None"/>, <see cref="HeldPose.Rest"/> and <c>HitstopRate = 1</c>.</summary>
    public static MotionAmounts None { get; } = new();

    /// <summary>Small starting preset for live trial scenes (hitstop still starts at 0 so world timing stays unchanged until opted in).</summary>
    public static MotionAmounts Gentle { get; } = new()
    {
        EyeBob = .25f,
        HandSway = .35f,
        LandingDip = .30f,
        IdleBreath = .20f,
        ViewBlow = .30f,
        HandBlow = .40f,
        HitstopScale = 0f,
    };

    /// <summary>Eye bob from deliberate grounded steps (0..1).</summary>
    public float EyeBob { get; init; }

    /// <summary>Hand and weapon sway from deliberate grounded steps (0..1).</summary>
    public float HandSway { get; init; }

    /// <summary>Shared landing dip on eyes and hands when landing from a fall (0..1).</summary>
    public float LandingDip { get; init; }

    /// <summary>Separate gentle breathing sway on held hands at rest (0..1).</summary>
    public float IdleBreath { get; init; }

    /// <summary>Purely visual view lean and jolt on blows, blocks, shots and hits taken (0..1; never alters <see cref="Gaze"/>).</summary>
    public float ViewBlow { get; init; }

    /// <summary>Per-hand visual kick, rebound and brace on blows, blocks, shots and hits taken (0..1).</summary>
    public float HandBlow { get; init; }

    /// <summary>Optional brief world-time slow on heavy impact via <see cref="Time.PlayTime.Changes"/> (0 = opted out, 1 = full configured catch).</summary>
    public float HitstopScale { get; init; }

    /// <summary>True when every channel is 0.</summary>
    public bool IsZero => EyeBob == 0f && HandSway == 0f && LandingDip == 0f && IdleBreath == 0f
        && ViewBlow == 0f && HandBlow == 0f && HitstopScale == 0f;

    internal MotionAmounts Validate()
    {
        Check(EyeBob, nameof(EyeBob));
        Check(HandSway, nameof(HandSway));
        Check(LandingDip, nameof(LandingDip));
        Check(IdleBreath, nameof(IdleBreath));
        Check(ViewBlow, nameof(ViewBlow));
        Check(HandBlow, nameof(HandBlow));
        Check(HitstopScale, nameof(HitstopScale));
        return this;

        static void Check(float value, string name)
        {
            if (!float.IsFinite(value) || value < 0f || value > 1f)
                throw new ArgumentOutOfRangeException(name, value, "Motion amounts must lie in [0, 1].");
        }
    }
}

/// <summary>
/// Plain gameplay action facts used to calm gait and breath motion without requiring any specific weapon implementation.
/// </summary>
public readonly record struct ActionCalm(
    float Aiming = 0f,
    bool RightActing = false,
    bool LeftActing = false,
    bool Using = false,
    bool SupportOnItem = false,
    bool LeftHeldCast = false,
    float Guarding = 0f,
    bool Crouched = false)
{
    /// <summary>Reads simple calming facts from <see cref="HeldHands"/> and <see cref="Doing"/> when a game uses them.</summary>
    public static ActionCalm From(
        HeldHands? hands,
        Doing? doing,
        float aiming = 0f,
        bool usingThing = false,
        bool crouched = false)
    {
        bool rightActing = false, leftActing = false, leftHeldCast = false, supportOnItem = false, working = usingThing;
        float guarding = 0f;
        if (doing is not null)
        {
            HandState right = doing.Of(ActorHands.Right);
            HandState left = doing.Of(ActorHands.Left);
            rightActing = IsActive(right.Is);
            leftActing = IsActive(left.Is);
            leftHeldCast = left.Ready is not null;
            guarding = doing.Guard is Guard g ? Math.Clamp(g.Height, 0f, 1f) : 0f;
            if (hands is not null)
            {
                HeldSample sample = hands.Sample(ActorHands.Right, doing);
                supportOnItem = sample.Support == SupportState.OnItem;
                working |= sample.WorkActive;
            }
        }
        else if (hands is not null)
        {
            working |= hands.IsWorking;
        }
        return new ActionCalm(
            Math.Clamp(aiming, 0f, 1f),
            rightActing,
            leftActing,
            working,
            supportOnItem,
            leftHeldCast,
            guarding,
            crouched);
    }

    private static bool IsActive(DoingIs state) => state is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike or DoingIs.Keeping or DoingIs.Recovery;
}

/// <summary>Resolved gameplay outcome driving a one-shot visual jolt and optional brief impact catch.</summary>
public enum BlowOutcome
{
    /// <summary>Swinging through empty air: gentle follow-through with no hard check or hitstop.</summary>
    SwingAir,

    /// <summary>Striking a living body or target: crisp check and optional brief hitstop.</summary>
    HitFlesh,

    /// <summary>Striking a solid wall or unyielding barrier: sharp rebound check.</summary>
    HitSolid,

    /// <summary>Striking a loose prop or crate: lighter check than a solid face.</summary>
    HitLoose,

    /// <summary>Stopping an incoming blow with a guard, shield or ward: bracing recoil.</summary>
    Blocked,

    /// <summary>Player's own blow was turned aside by an opponent's guard: rebound jar.</summary>
    Parried,

    /// <summary>Taking an unblocked blow: rocks the view and hands away from the incoming strike direction.</summary>
    Hurt,

    /// <summary>Firing a ranged weapon or casting a spell: purely visual kick separate from gameplay aim recoil.</summary>
    Fired,
}

/// <summary>
/// One resolved combat or contact event fed into <see cref="BodyMotion.Trigger"/> once when gameplay resolves it.
/// Purely visual: never changes authoritative <see cref="Gaze"/>, strike geometry, damage, sound or ammo.
/// </summary>
/// <param name="Outcome">What happened at contact or release.</param>
/// <param name="Hand">Which hand(s) acted or caught the blow (<see cref="ActorHands.Right"/>, <see cref="ActorHands.Left"/>, <see cref="ActorHands.Both"/> or <see cref="ActorHands.None"/> when only the view should move, as while the hands are hidden). An incoming <see cref="BlowOutcome.Hurt"/> that names a hand moves both.</param>
/// <param name="LocalDirection">Blow travel direction in camera space (+X right, +Y up, -Z forward; e.g. a cut from right to left is (-1, 0, 0), a blow coming from your left toward your right is (+1, 0, 0), one from in front of you is (0, 0, +1) and one from behind is (0, 0, -1)). Zero when it has none.</param>
/// <param name="Weight">Relative blow strength or weapon weight (e.g. 0.7 light blade, 1.4 heavy staff, 1.0 shot; clamped to [0, 3]).</param>
/// <param name="Killing">True when the blow finished the target for slightly firmer feedback.</param>
public readonly record struct BlowCue(
    BlowOutcome Outcome,
    ActorHands Hand,
    Vector3 LocalDirection,
    float Weight = 1f,
    bool Killing = false);

/// <summary>
/// Game-supplied tuning for shared gait bob, hand sway, calming factors, landing dip, per-hand blow jolts and optional impact catch.
/// Passes Engine <see cref="HeadBobTuning"/>, <see cref="SwayTuning"/> and <see cref="HeldLoops"/> straight to Engine tools.
/// </summary>
public sealed record BodyMotionTuning
{
    /// <summary>Engine head-bob gait and landing parameters (walk, sprint, blend and landing dip).</summary>
    public HeadBobTuning HeadBob { get; init; } = new(
        Walk: new BobGait(StepMetres: 1.8f, Rise: .022f, Sway: .012f, RollDegrees: .38f),
        Sprint: new BobGait(StepMetres: 2.2f, Rise: .036f, Sway: .020f, RollDegrees: .70f),
        BlendSeconds: .18f,
        Landing: new BobLanding(MetresPerSpeed: .011f, Softest: 2.4f, Deepest: .042f, Seconds: .24f, Down: .30f));

    /// <summary>Engine held-sway blend parameters (ease time, under-action share, max single-step stride).</summary>
    public SwayTuning HeldSway { get; init; } = new(BlendSeconds: .16f, Acting: .25f, LongestStride: 4f);

    /// <summary>Engine distance-driven walking and sprinting figure-of-eight sway loops for held hands.</summary>
    public HeldLoops WalkLoops { get; init; } = DefaultWalkLoops();

    /// <summary>Engine time-driven standing breath loop, kept separate so <see cref="MotionAmounts.IdleBreath"/> can be tuned down to 0 alone.</summary>
    public HeldLoops IdleLoops { get; init; } = DefaultIdleLoops();

    /// <summary>Multiplier on eye bob while fully aiming (0..1).</summary>
    public float AimEyeScale { get; init; } = .15f;

    /// <summary>Multiplier on hand sway and breath while fully aiming (0..1).</summary>
    public float AimHandScale { get; init; } = .15f;

    /// <summary>Multiplier on hand sway while using an object or performing work such as reloading (0..1).</summary>
    public float UseHandScale { get; init; } = .25f;

    /// <summary>Multiplier on hand sway while a supporting hand grips the right-hand weapon (0..1).</summary>
    public float SupportHandScale { get; init; } = .85f;

    /// <summary>Multiplier on left-hand sway while holding a ready spell or ward (0..1).</summary>
    public float HeldCastHandScale { get; init; } = .35f;

    /// <summary>Multiplier on hand sway while guarding (0..1).</summary>
    public float GuardHandScale { get; init; } = .30f;

    /// <summary>Multiplier on walking bob and sway while crouched (0..1).</summary>
    public float CrouchScale { get; init; } = .65f;

    /// <summary>Multiplier on off-hand walking sway relative to the main hand (0..1).</summary>
    public float OffHandScale { get; init; } = .85f;

    /// <summary>Multiplier on hand landing dip relative to <see cref="BobLanding"/> drop (metres per m/s past Softest).</summary>
    public float HandLandingMetresPerSpeed { get; init; } = .010f;
    public float HandLandingMaxDrop { get; init; } = .042f;
    public float HandLandingPitchDegrees { get; init; } = 4.5f;

    /// <summary>Second-order spring frequency (rad/s) and damping ratio for hand and view blow impulses.</summary>
    public float HandSpringFrequency { get; init; } = 22f;
    public float HandSpringDamping { get; init; } = .78f;
    public float ViewSpringFrequency { get; init; } = 20f;
    public float ViewSpringDamping { get; init; } = .82f;

    /// <summary>Hard upper bounds so rapid repeated hits stack predictably without detaching hands or pulling the crosshair off target.</summary>
    public float MaxHandShiftMetres { get; init; } = .075f;
    public float MaxHandTurnDegrees { get; init; } = 14f;
    public float MaxViewShiftMetres { get; init; } = .032f;
    public float MaxViewAngleDegrees { get; init; } = .24f;
    public float MaxViewRollDegrees { get; init; } = 2.6f;

    /// <summary>Optional brief impact catch via <see cref="Time.PlayTime.Changes"/> when <see cref="MotionAmounts.HitstopScale"/> &gt; 0.</summary>
    public double HitstopSlowSpeed { get; init; } = .25d;
    public float LightHitstopSeconds { get; init; } = .035f;
    public float HeavyHitstopSeconds { get; init; } = .065f;
    public float MaxHitstopSeconds { get; init; } = .090f;

    /// <summary>Default figure-of-eight walking and sprinting loops (Cycle in metres walked).</summary>
    public static HeldLoops DefaultWalkLoops() => new(
        Idle: null,
        Walk: new HeldLoop(1.8f,
        [
            new LoopKey(0.00f, new(0.000f,  0.000f, 0.000f), new( 0.0f,  0.0f,  0.0f)),
            new LoopKey(0.25f, new(0.016f, -0.012f, 0.004f), new(-1.2f, -0.8f, -1.0f)),
            new LoopKey(0.50f, new(0.000f,  0.004f, 0.000f), new( 0.4f,  0.0f,  0.0f)),
            new LoopKey(0.75f, new(-0.016f, -0.012f, 0.004f), new(-1.2f,  0.8f,  1.0f)),
        ]),
        Sprint: new HeldLoop(2.2f,
        [
            new LoopKey(0.00f, new(0.000f,  0.000f, 0.000f), new( 0.0f,  0.0f,  0.0f)),
            new LoopKey(0.25f, new(0.028f, -0.022f, 0.010f), new(-2.2f, -1.6f, -2.0f)),
            new LoopKey(0.50f, new(0.000f,  0.008f, 0.000f), new( 0.8f,  0.0f,  0.0f)),
            new LoopKey(0.75f, new(-0.028f, -0.022f, 0.010f), new(-2.2f,  1.6f,  2.0f)),
        ]));

    /// <summary>Default gentle standing breath loop (Cycle in seconds).</summary>
    public static HeldLoops DefaultIdleLoops() => new(
        Idle: new HeldLoop(3.2f,
        [
            new LoopKey(0.00f, new(0.000f,  0.000f, 0.000f), new( 0.0f, 0.0f, 0.0f)),
            new LoopKey(0.25f, new(0.002f,  0.005f, 0.000f), new( 0.4f, 0.2f, -0.2f)),
            new LoopKey(0.50f, new(0.000f,  0.001f, 0.000f), new( 0.0f, 0.0f, 0.0f)),
            new LoopKey(0.75f, new(-0.002f, -0.005f, 0.000f), new(-0.4f, -0.2f, 0.2f)),
        ]),
        Walk: null,
        Sprint: null);

    internal BodyMotionTuning Validate()
    {
        ArgumentNullException.ThrowIfNull(HeadBob);
        ArgumentNullException.ThrowIfNull(HeldSway);
        ArgumentNullException.ThrowIfNull(WalkLoops);
        ArgumentNullException.ThrowIfNull(IdleLoops);
        foreach (HeldProblem problem in HeadBob.Problems())
            throw new ArgumentException($"Invalid HeadBobTuning: {problem}", nameof(HeadBob));
        foreach (HeldProblem problem in HeldSway.Problems())
            throw new ArgumentException($"Invalid SwayTuning: {problem}", nameof(HeldSway));
        if (!double.IsFinite(HitstopSlowSpeed) || HitstopSlowSpeed <= 0d || HitstopSlowSpeed > 1d)
            throw new ArgumentOutOfRangeException(nameof(HitstopSlowSpeed));
        if (!float.IsFinite(MaxHitstopSeconds) || MaxHitstopSeconds < 0f)
            throw new ArgumentOutOfRangeException(nameof(MaxHitstopSeconds));
        return this;
    }
}

/// <summary>Zero-allocation camera-space pose offset for a single hand (grip metres + Euler degrees about camera X, Y, Z).</summary>
public readonly record struct HandOffset(Vector3 Position, Vector3 Rotation)
{
    public static HandOffset None => default;

    /// <summary>Converts to an Engine <see cref="HeldPose"/> (returning <see cref="HeldPose.Rest"/> when zero).</summary>
    public HeldPose ToHeldPose() => Position == Vector3.Zero && Rotation == Vector3.Zero ? HeldPose.Rest : new HeldPose(Position, Rotation);
}

/// <summary>
/// Shared first-person gait and per-hand blow feedback above Engine <see cref="HeadBob"/> and <see cref="HeldSway"/>,
/// driven by <see cref="OnFoot"/>'s resolved deliberate travel and landing facts (<see cref="MoveStep"/>) plus plain
/// <see cref="ActionCalm"/> and <see cref="BlowCue"/> inputs.
/// <para>
/// Guarantees:
/// <list type="bullet">
/// <item>Never touches <see cref="Gaze"/>, strike geometry, use rays or player position.</item>
/// <item>Zero footsteps or gait advance from pushing into a wall, shoves, swimming, riding a support or moving the origin.</item>
/// <item>Single shared landing event (<see cref="MoveStep.Landed"/>) drives both eye and grip dips once.</item>
/// <item>Independent per-hand blow responses (<see cref="RightHand"/>, <see cref="LeftHand"/>) and bounded view lean (<see cref="ViewOffset"/>).</item>
/// <item>Zero phase jump or replayed hits across camera cuts, reloads, pauses, held frames or hidden hands.</item>
/// <item>With <see cref="MotionAmounts.None"/> (all zero), returns exact <see cref="ViewOffset.None"/>, <see cref="HeldPose.Rest"/> and <c>HitstopRate = 1.0</c>.</item>
/// <item>Zero heap allocations in steady-state stepping and sampling.</item>
/// </list>
/// </para>
/// </summary>
public sealed class BodyMotion
{
    private const float MaxSpringSubStep = 1f / 120f;
    private const float CalmBlendSeconds = .12f;

    // How strongly a shove pulls at hands and view, for each metre a second of it: in m/s² and in degrees/s².
    private const float HandShoveShare = 4f;
    private const float HandShoveTurn = 400f;
    private const float ViewShoveShare = 1.6f;
    private const float ViewShoveTurn = 170f;

    private readonly BodyMotionTuning tuning;
    private readonly HeadBob stepBob;
    private readonly HeadBob landBob;
    private HeldSway heldSway;
    private MotionAmounts amounts;

    // Virtual deliberate travel cursor fed to Engine HeldSway so only OnFoot deliberate grounded travel advances stride.
    private float gaitDistance;
    private float smoothedAim;
    private float smoothedGuard;
    private float smoothedCrouch;
    private float smoothedUse;
    private float smoothedLeftCast;
    private float smoothedSupport;

    // Shared hand landing dip curve (fed from the same MoveStep.Landed event as HeadBob).
    private float handLandPeak;
    private float handLandElapsed;
    private bool handLandActive;

    // Independent second-order damped springs for right hand, left hand and view blow response.
    private Spring3 rightPos;
    private Spring3 rightRot;
    private Spring3 leftPos;
    private Spring3 leftRot;
    private Spring3 viewShift;
    private Spring3 viewAngles; // X = pitch deg, Y = yaw deg, Z = roll deg

    // Optional impact catch remaining (in perceived wall-clock seconds, decayed deterministically during world steps).
    private float hitstopRemaining;

    public BodyMotion(BodyMotionTuning? tuning = null, MotionAmounts? amounts = null)
    {
        this.tuning = (tuning ?? new BodyMotionTuning()).Validate();
        this.amounts = (amounts ?? MotionAmounts.None).Validate();

        // Separate Engine HeadBob instances for stride bob vs landing dip so EyeBob and LandingDip scale independently down to 0.
        stepBob = new HeadBob(this.tuning.HeadBob) { Amount = 1f };
        landBob = new HeadBob(this.tuning.HeadBob) { Amount = 1f };
        heldSway = new HeldSway(this.tuning.HeldSway);
        SeedHeldSwayReference();
        RecomputeView();
    }

    public BodyMotionTuning Tuning => tuning;

    /// <summary>Independent intensity amounts for every motion channel; all zero produces zero motion and <c>HitstopRate = 1</c>.</summary>
    public MotionAmounts Amounts
    {
        get => amounts;
        set
        {
            amounts = (value ?? throw new ArgumentNullException(nameof(value))).Validate();
            if (amounts.HitstopScale == 0f) hitstopRemaining = 0f;
            RecomputeView();
        }
    }

    private ActionCalm lastCalm;

    /// <summary>Purely visual eye offset and angles to pass directly to <see cref="FirstPersonView.Sample"/> (never mutates <see cref="Gaze"/>).</summary>
    public ViewOffset ViewOffset { get; private set; } = ViewOffset.None;

    /// <summary>Camera-space pose offset (metres + Euler degrees) for the right hand (and any supporting grip on a right-hand weapon).</summary>
    public HandOffset RightHand => ComputeRightHand();

    /// <summary>Camera-space pose offset (metres + Euler degrees) for an independent left hand (off-hand item, shield, lantern or spell).</summary>
    public HandOffset LeftHand => ComputeLeftHand();

    /// <summary>
    /// World-time speed multiplier for <see cref="Time.PlayTime.Changes"/>: returns <see cref="BodyMotionTuning.HitstopSlowSpeed"/>
    /// briefly after a heavy impact when <see cref="MotionAmounts.HitstopScale"/> &gt; 0, and exact <c>1.0</c> otherwise.
    /// </summary>
    public double HitstopRate => hitstopRemaining > 0f && amounts.HitstopScale > 0f ? tuning.HitstopSlowSpeed : 1d;

    /// <summary>Total deliberate grounded metres fed into the shared gait since creation or last <see cref="Cut"/>.</summary>
    public float GaitDistance => gaitDistance;

    /// <summary>Most recently triggered blow cue, if any.</summary>
    public BlowCue? LastCue { get; private set; }

    /// <summary>Total blow cues triggered since creation or last <see cref="Cut"/>.</summary>
    public long CueCount { get; private set; }

    /// <summary>Total landing dips triggered since creation or last <see cref="Cut"/>.</summary>
    public long LandingCount { get; private set; }

    /// <summary>
    /// Advances gait, calming blends, landing dip, per-hand/view blow springs and optional hitstop by one resolved world step.
    /// Calling with <paramref name="seconds"/> &lt;= 0 (held world, zero-step redraw or pause) changes nothing and replays nothing.
    /// </summary>
    /// <param name="move">What came of the step on foot.</param>
    /// <param name="walkSpeed">The game's walking speed, in metres a second.</param>
    /// <param name="sprintSpeed">The game's running speed, in metres a second.</param>
    /// <param name="seconds">How long the step was.</param>
    /// <param name="calm">What calms the motion.</param>
    /// <param name="look">Which way the camera looks in the world. With it, hands and view lag behind a shove (<see cref="MoveStep.ShovedDisplacement"/>); left out, a shove moves neither.</param>
    /// <param name="shown">The hands that can be seen. A shove doesn't move the others, so that they don't jump when they come back.</param>
    public void Step(
        in MoveStep move,
        float walkSpeed,
        float sprintSpeed,
        float seconds,
        in ActionCalm calm = default,
        Vector3 look = default,
        ActorHands shown = ActorHands.Both)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f) return;

        lastCalm = calm;
        float safeWalk = MathF.Max(walkSpeed, .1f);
        float safeSprint = MathF.Max(sprintSpeed, safeWalk + .1f);

        // 1. Deliberate grounded travel ONLY: wall pushes, shoves, swimming, support carry and origin moves contribute 0.
        bool groundedWalk = move.Grounded && !move.SteppedAside && move.Travelled > 0f;
        float walked = groundedWalk ? move.Travelled : 0f;
        float speed = groundedWalk ? move.Speed : 0f;
        bool grounded = move.Grounded && !move.SteppedAside;
        gaitDistance += walked;

        // 2. Shared single landing event from OnFoot (once per landing, never on swim or held frames).
        float? landedFalling = move.Landed && move.LandingSpeed > 0f ? move.LandingSpeed : null;
        if (landedFalling is float fallSpeed && fallSpeed > tuning.HeadBob.Landing.Softest)
        {
            float drop = MathF.Min((fallSpeed - tuning.HeadBob.Landing.Softest) * tuning.HandLandingMetresPerSpeed, tuning.HandLandingMaxDrop);
            if (drop > 0f)
            {
                handLandPeak = MathF.Max(handLandActive ? CurrentLandingDip() : 0f, drop);
                handLandElapsed = 0f;
                handLandActive = true;
                LandingCount++;
            }
        }

        // 3. Advance Engine HeadBob (stride & landing separately so amounts scale independently) and Engine HeldSway.
        stepBob.Advance(seconds, walked, speed, grounded, safeWalk, safeSprint, landedFalling: null);
        landBob.Advance(seconds, walked: 0f, speed: 0f, grounded, safeWalk, safeSprint, landedFalling: landedFalling);
        heldSway.Advance(
            seconds,
            new Vector3(gaitDistance, 0f, 0f),
            speed,
            grounded,
            safeWalk,
            safeSprint,
            mainActing: calm.RightActing,
            offActing: calm.LeftActing);

        // 4. Smooth calming multipliers (exponential ease so 20 Hz / 60 Hz / 144 Hz match).
        float alpha = 1f - MathF.Exp(-seconds / CalmBlendSeconds);
        smoothedAim += (Math.Clamp(calm.Aiming, 0f, 1f) - smoothedAim) * alpha;
        smoothedGuard += (Math.Clamp(calm.Guarding, 0f, 1f) - smoothedGuard) * alpha;
        smoothedCrouch += ((calm.Crouched ? 1f : 0f) - smoothedCrouch) * alpha;
        smoothedUse += ((calm.Using ? 1f : 0f) - smoothedUse) * alpha;
        smoothedLeftCast += ((calm.LeftHeldCast ? 1f : 0f) - smoothedLeftCast) * alpha;
        smoothedSupport += ((calm.SupportOnItem ? 1f : 0f) - smoothedSupport) * alpha;

        // 5. Advance hand landing dip curve.
        if (handLandActive)
        {
            handLandElapsed += seconds;
            if (handLandElapsed >= tuning.HeadBob.Landing.Seconds)
            {
                handLandActive = false;
                handLandPeak = 0f;
                handLandElapsed = 0f;
            }
        }

        // 6. Advance per-hand and view blow springs in bounded sub-steps (update-rate invariant).
        StepSprings(seconds, LagBehind(move.ShovedDisplacement / seconds, look), shown);

        // 7. Decay optional impact catch deterministically in perceived seconds without wall-clock drift.
        if (hitstopRemaining > 0f)
        {
            float perceived = seconds / (float)Math.Max(.05d, tuning.HitstopSlowSpeed);
            hitstopRemaining = MathF.Max(0f, hitstopRemaining - perceived);
        }

        RecomputeView();
    }

    /// <summary>
    /// Applies one resolved blow, contact, guard, shot or hurt event once.
    /// Does not modify <see cref="Gaze"/>, player position or gameplay state.
    /// </summary>
    public void Trigger(in BlowCue cue)
    {
        float weight = float.IsFinite(cue.Weight) ? Math.Clamp(cue.Weight, 0f, 3f) : 1f;
        if (weight <= 0f) return;

        LastCue = cue;
        CueCount++;

        Vector3 dir = cue.LocalDirection.LengthSquared() > 1e-6f
            ? Vector3.Normalize(cue.LocalDirection)
            : -Vector3.UnitZ;

        // Whether hands and view go back toward the chest, or forward. The amounts below are for a blow of one's own that goes forward, and for one that comes from
        // in front. A blow the other way turns them round, one from the side or without a direction doesn't.
        bool incoming = cue.Outcome is BlowOutcome.Hurt or BlowOutcome.Blocked;
        float against = cue.LocalDirection.LengthSquared() > 1e-6f ? MathF.Max(0f, incoming ? -dir.Z : dir.Z) : 0f;
        float back = 1f - 2f * against;

        float killBoost = cue.Killing ? 1.25f : 1f;
        float strength = weight * killBoost;

        // Compute bounded velocity impulses (m/s and deg/s) for view and affected hand(s).
        Vector3 vShift = Vector3.Zero;
        Vector3 vAng = Vector3.Zero; // X=pitch, Y=yaw, Z=roll
        Vector3 hPos = Vector3.Zero;
        Vector3 hRot = Vector3.Zero; // X=pitch, Y=yaw, Z=roll (deg)
        float hitstopSec = 0f;

        switch (cue.Outcome)
        {
            case BlowOutcome.SwingAir:
                // Gentle follow-through lean along the cut; no sharp check and no hitstop.
                vAng = new Vector3(dir.Y * 1.4f, dir.X * 1.6f, -dir.X * 7.5f) * strength;
                hPos = new Vector3(dir.X * .10f, -.06f, -.08f) * strength;
                hRot = new Vector3(-16f, dir.X * 18f, -dir.X * 20f) * strength;
                break;

            case BlowOutcome.HitFlesh:
                // Crisp stop/check against the blow direction + brief optional hitstop.
                vShift = new Vector3(-dir.X * .12f, -.10f, -.14f) * strength;
                vAng = new Vector3(-2.6f, -dir.X * 2.4f, -dir.X * 14f) * strength;
                hPos = new Vector3(-dir.X * .34f, -.22f, .44f) * strength;
                hRot = new Vector3(45f, -dir.X * 38f, -dir.X * 48f) * strength;
                hitstopSec = weight >= 1.15f || cue.Killing ? tuning.HeavyHitstopSeconds : tuning.LightHitstopSeconds;
                break;

            case BlowOutcome.HitSolid:
                // Sharp rebound off stone/wall (stronger check back than loose props).
                vShift = new Vector3(-dir.X * .15f, -.12f, -.20f) * strength;
                vAng = new Vector3(3.2f, -dir.X * 2.8f, dir.X * 16f) * strength;
                hPos = new Vector3(-dir.X * .48f, .14f, .62f) * strength;
                hRot = new Vector3(72f, -dir.X * 50f, dir.X * 64f) * strength;
                hitstopSec = tuning.LightHitstopSeconds * .85f;
                break;

            case BlowOutcome.HitLoose:
                // Lighter check than a solid face (loose crate gives way).
                vShift = new Vector3(-dir.X * .08f, -.07f, -.10f) * strength;
                vAng = new Vector3(-1.8f, -dir.X * 1.6f, -dir.X * 9f) * strength;
                hPos = new Vector3(-dir.X * .22f, -.14f, .28f) * strength;
                hRot = new Vector3(30f, -dir.X * 24f, -dir.X * 30f) * strength;
                break;

            case BlowOutcome.Blocked:
                // Shield/weapon guard absorbs incoming blow: bracing kick straight back toward chest.
                vShift = new Vector3(dir.X * .10f, -.14f, -.22f) * strength;
                vAng = new Vector3(2.8f, dir.X * 1.8f, dir.X * 15f) * strength;
                hPos = new Vector3(dir.X * .18f, -.20f, .58f) * strength;
                hRot = new Vector3(48f, dir.X * 28f, dir.X * 42f) * strength;
                hitstopSec = tuning.LightHitstopSeconds * .9f;
                break;

            case BlowOutcome.Parried:
                // Player's blow turned aside by a guard: snappy deflection upward and back.
                vShift = new Vector3(-dir.X * .14f, .08f, -.18f) * strength;
                vAng = new Vector3(3.4f, -dir.X * 3.0f, dir.X * 18f) * strength;
                hPos = new Vector3(-dir.X * .42f, .28f, .54f) * strength;
                hRot = new Vector3(82f, -dir.X * 56f, dir.X * 68f) * strength;
                hitstopSec = tuning.LightHitstopSeconds;
                break;

            case BlowOutcome.Hurt:
                // Incoming unblocked blow rocks view away from attacker along blow direction.
                vShift = new Vector3(dir.X * .24f, -.22f, -.24f) * strength;
                vAng = new Vector3(-3.8f, dir.X * 3.4f, -dir.X * 26f) * strength;
                hPos = new Vector3(dir.X * .22f, -.26f, .24f) * strength;
                hRot = new Vector3(-36f, dir.X * 28f, -dir.X * 44f) * strength;
                break;

            case BlowOutcome.Fired:
                // Purely visual kick on ranged shot or spell release (distinct from any gameplay aim recoil).
                vShift = new Vector3(0f, .06f, -.16f) * strength;
                vAng = new Vector3(2.8f, dir.X * .8f, -dir.X * 6f) * strength;
                hPos = new Vector3(0f, .14f, .56f) * strength;
                hRot = new Vector3(68f, 0f, -12f) * strength;
                break;
        }

        vShift.Z *= back;
        hPos.Z *= back;
        if (incoming)
        {
            // Nodding goes with it: whoever is struck from behind nods the other way.
            vAng.X *= back;
            hRot.X *= back;
        }

        float aimCalm = AimCalm();
        hPos *= aimCalm;
        hRot *= aimCalm;

        // Add impulses with velocity caps so rapid repeated hits stay strictly bounded.
        viewShift.AddVelocity(vShift, tuning.MaxViewShiftMetres * tuning.ViewSpringFrequency * 1.5f);
        viewAngles.AddVelocity(vAng, tuning.MaxViewRollDegrees * tuning.ViewSpringFrequency * 1.5f);

        bool hurtsBoth = cue.Outcome == BlowOutcome.Hurt && cue.Hand != ActorHands.None;
        bool hitsRight = hurtsBoth || cue.Hand is ActorHands.Right or ActorHands.Both;
        bool hitsLeft = hurtsBoth || cue.Hand is ActorHands.Left or ActorHands.Both;
        float maxHPosVel = tuning.MaxHandShiftMetres * tuning.HandSpringFrequency * 1.6f;
        float maxHRotVel = tuning.MaxHandTurnDegrees * tuning.HandSpringFrequency * 1.6f;

        if (hitsRight)
        {
            rightPos.AddVelocity(hPos, maxHPosVel);
            rightRot.AddVelocity(hRot, maxHRotVel);
        }
        if (hitsLeft)
        {
            // Hurt and Both move both hands; an independent Left blow moves ONLY the left hand.
            float leftScale = cue.Outcome == BlowOutcome.Hurt ? .85f : 1f;
            leftPos.AddVelocity(hPos * leftScale, maxHPosVel);
            leftRot.AddVelocity(hRot * leftScale, maxHRotVel);
        }

        if (hitstopSec > 0f && amounts.HitstopScale > 0f)
        {
            float scaled = MathF.Min(tuning.MaxHitstopSeconds, hitstopSec * amounts.HitstopScale);
            if (scaled > hitstopRemaining) hitstopRemaining = scaled;
        }

        RecomputeView();
    }

    /// <summary>
    /// Explicit discontinuity cut (teleport, save/load restore, map-view return or scene restart):
    /// resets gait phase smoothly to rest and clears any active landing dip, blow impulses and hitstop so nothing jumps or replays.
    /// </summary>
    public void Cut()
    {
        stepBob.Reset();
        landBob.Reset();
        heldSway = new HeldSway(tuning.HeldSway);
        SeedHeldSwayReference();
        handLandActive = false;
        handLandPeak = 0f;
        handLandElapsed = 0f;
        rightPos = default;
        rightRot = default;
        leftPos = default;
        leftRot = default;
        viewShift = default;
        viewAngles = default;
        hitstopRemaining = 0f;
        RecomputeView();
    }

    private void SeedHeldSwayReference()
    {
        // Seed HeldSway's reference feet at dt = 0 so the very first deliberate step counts in full at any update rate.
        heldSway.Moved();
        heldSway.Advance(0d, new Vector3(gaitDistance, 0f, 0f), 0f, grounded: true, walkSpeed: 1f, sprintSpeed: 2f, mainActing: false, offActing: false);
    }

    /// <summary>Scene origin shifted: earns no travel, no landing and causes no phase jump.</summary>
    public void MoveOrigin() { }

    /// <summary>Aiming calms hand jolts cleanly without erasing them unless tuned out.</summary>
    private float AimCalm() => float.Lerp(1f, MathF.Max(.35f, tuning.AimHandScale), smoothedAim);

    /// <summary>The way that hands and eyes lag behind a shove, in camera space (-Z forward): against its speed, in metres a second.</summary>
    private static Vector3 LagBehind(Vector3 shove, Vector3 look)
    {
        Vector2 ahead = new(look.X, look.Z);
        float length = ahead.Length();
        if (!float.IsFinite(length) || length < 1e-4f || !float.IsFinite(shove.X) || !float.IsFinite(shove.Z)) return Vector3.Zero;
        ahead /= length;
        return new Vector3(shove.X * ahead.Y - shove.Z * ahead.X, 0f, shove.X * ahead.X + shove.Z * ahead.Y);
    }

    private void StepSprings(float seconds, Vector3 lag, ActorHands shown)
    {
        // A shove pulls for as long as it lasts, and by how far it goes, so that the length of a step makes no difference.
        float calm = AimCalm();
        Vector3 handPull = Pull(lag * (HandShoveShare * calm), tuning.HandSpringFrequency, tuning.MaxHandShiftMetres);
        Vector3 handTurn = Pull(new Vector3(-lag.Z, lag.X, -lag.X) * (HandShoveTurn * calm), tuning.HandSpringFrequency, tuning.MaxHandTurnDegrees);
        // ViewOffset counts forward as +Z, and a hand's position counts it as -Z.
        Vector3 viewPull = Pull(new Vector3(lag.X, 0f, -lag.Z) * ViewShoveShare, tuning.ViewSpringFrequency, tuning.MaxViewShiftMetres);
        Vector3 viewTurn = Pull(new Vector3(-lag.Z * .15f, lag.X * .13f, -lag.X) * ViewShoveTurn, tuning.ViewSpringFrequency, tuning.MaxViewRollDegrees);
        Vector3 rightPull = shown is ActorHands.Right or ActorHands.Both ? handPull : Vector3.Zero, rightTurn = shown is ActorHands.Right or ActorHands.Both ? handTurn : Vector3.Zero;
        Vector3 leftPull = shown is ActorHands.Left or ActorHands.Both ? handPull : Vector3.Zero, leftTurn = shown is ActorHands.Left or ActorHands.Both ? handTurn : Vector3.Zero;

        float remaining = seconds;
        while (remaining > 1e-6f)
        {
            float dt = MathF.Min(remaining, MaxSpringSubStep);
            remaining -= dt;
            rightPos.Step(dt, rightPull, tuning.HandSpringFrequency, tuning.HandSpringDamping, tuning.MaxHandShiftMetres);
            rightRot.Step(dt, rightTurn, tuning.HandSpringFrequency, tuning.HandSpringDamping, tuning.MaxHandTurnDegrees);
            leftPos.Step(dt, leftPull, tuning.HandSpringFrequency, tuning.HandSpringDamping, tuning.MaxHandShiftMetres);
            leftRot.Step(dt, leftTurn, tuning.HandSpringFrequency, tuning.HandSpringDamping, tuning.MaxHandTurnDegrees);
            viewShift.Step(dt, viewPull, tuning.ViewSpringFrequency, tuning.ViewSpringDamping, tuning.MaxViewShiftMetres);
            viewAngles.Step(dt, viewTurn, tuning.ViewSpringFrequency, tuning.ViewSpringDamping, tuning.MaxViewRollDegrees);
        }
    }

    /// <summary>A pull no stronger than what holds the spring at its bound.</summary>
    private static Vector3 Pull(Vector3 pull, float omega, float bound)
    {
        float most = omega * omega * bound, length = pull.Length();
        return length > most ? pull * (most / length) : pull;
    }

    private float CurrentLandingDip()
    {
        if (!handLandActive || handLandPeak <= 0f) return 0f;
        float duration = tuning.HeadBob.Landing.Seconds;
        if (duration <= 1e-5f) return 0f;
        float u = Math.Clamp(handLandElapsed / duration, 0f, 1f);
        float down = Math.Clamp(tuning.HeadBob.Landing.Down, .05f, .95f);
        float curve = u < down
            ? MathF.Sin((u / down) * (MathF.PI * .5f))
            : MathF.Cos(((u - down) / (1f - down)) * (MathF.PI * .5f));
        return handLandPeak * MathF.Max(0f, curve);
    }

    private void RecomputeView()
    {
        if (amounts.IsZero)
        {
            ViewOffset = ViewOffset.None;
            return;
        }

        float crouchFactor = float.Lerp(1f, tuning.CrouchScale, smoothedCrouch);
        float aimEye = float.Lerp(1f, tuning.AimEyeScale, smoothedAim);

        Vector3 eyeOffset = Vector3.Zero;
        float pitchDeg = 0f, yawDeg = 0f, rollDeg = 0f;

        if (amounts.EyeBob > 0f)
        {
            (float r, float u, float roll) = stepBob.Now();
            float scale = amounts.EyeBob * aimEye * crouchFactor;
            eyeOffset += new Vector3(r * scale, u * scale, 0f);
            rollDeg += roll * scale;
        }

        if (amounts.LandingDip > 0f)
        {
            (float lr, float lu, float lroll) = landBob.Now();
            float scale = amounts.LandingDip * aimEye;
            eyeOffset += new Vector3(lr * scale, lu * scale, 0f);
            rollDeg += lroll * scale;
        }

        if (amounts.ViewBlow > 0f)
        {
            float scale = amounts.ViewBlow;
            eyeOffset += viewShift.Value * scale;
            pitchDeg += Math.Clamp(viewAngles.Value.X * scale, -tuning.MaxViewAngleDegrees, tuning.MaxViewAngleDegrees);
            yawDeg += Math.Clamp(viewAngles.Value.Y * scale, -tuning.MaxViewAngleDegrees, tuning.MaxViewAngleDegrees);
            rollDeg += viewAngles.Value.Z * scale;
        }

        rollDeg = Math.Clamp(rollDeg, -tuning.MaxViewRollDegrees, tuning.MaxViewRollDegrees);
        float maxEye = MathF.Max(tuning.MaxViewShiftMetres, .05f);
        float eyeLen = eyeOffset.Length();
        if (eyeLen > maxEye)
            eyeOffset *= maxEye / eyeLen;

        ViewOffset = eyeOffset == Vector3.Zero && pitchDeg == 0f && yawDeg == 0f && rollDeg == 0f
            ? ViewOffset.None
            : new ViewOffset(eyeOffset, pitchDeg, yawDeg, rollDeg);
    }

    private HandOffset ComputeRightHand()
    {
        if (amounts.IsZero) return HandOffset.None;

        float crouchFactor = float.Lerp(1f, tuning.CrouchScale, smoothedCrouch);
        float aimHand = float.Lerp(1f, tuning.AimHandScale, smoothedAim);
        float guardHand = float.Lerp(1f, tuning.GuardHandScale, smoothedGuard);
        float useHand = float.Lerp(1f, tuning.UseHandScale, smoothedUse);
        float supportHand = float.Lerp(1f, tuning.SupportHandScale, smoothedSupport);

        (Vector3 landPos, Vector3 landRot) = CurrentHandLanding(aimHand);

        float rightWalkScale = amounts.HandSway * aimHand * guardHand * useHand * supportHand * crouchFactor;
        float rightIdleScale = amounts.IdleBreath * aimHand * guardHand * useHand;
        HeldPose rightWalk = rightWalkScale > 0f ? heldSway.Pose(tuning.WalkLoops, offHand: false) : HeldPose.Rest;
        HeldPose rightIdle = rightIdleScale > 0f ? heldSway.Pose(tuning.IdleLoops, offHand: false) : HeldPose.Rest;

        Vector3 rPos = rightWalk.Position * rightWalkScale
            + rightIdle.Position * rightIdleScale
            + landPos
            + rightPos.Value * amounts.HandBlow;
        Vector3 rRot = rightWalk.Rotation * rightWalkScale
            + rightIdle.Rotation * rightIdleScale
            + landRot
            + rightRot.Value * amounts.HandBlow;
        return new HandOffset(rPos, rRot);
    }

    private HandOffset ComputeLeftHand()
    {
        if (amounts.IsZero) return HandOffset.None;

        // Supporting hand follows the right hand's motion; an independent off hand has its own sway, cast calm and blow response.
        if (lastCalm.SupportOnItem && !lastCalm.LeftActing && !lastCalm.LeftHeldCast)
            return ComputeRightHand();

        float crouchFactor = float.Lerp(1f, tuning.CrouchScale, smoothedCrouch);
        float aimHand = float.Lerp(1f, tuning.AimHandScale, smoothedAim);
        float useHand = float.Lerp(1f, tuning.UseHandScale, smoothedUse);
        float leftCastHand = float.Lerp(1f, tuning.HeldCastHandScale, smoothedLeftCast);

        (Vector3 landPos, Vector3 landRot) = CurrentHandLanding(aimHand);

        float leftWalkScale = amounts.HandSway * tuning.OffHandScale * aimHand * useHand * leftCastHand * crouchFactor;
        float leftIdleScale = amounts.IdleBreath * tuning.OffHandScale * aimHand * leftCastHand;
        HeldPose leftWalk = leftWalkScale > 0f ? heldSway.Pose(tuning.WalkLoops, offHand: true) : HeldPose.Rest;
        HeldPose leftIdle = leftIdleScale > 0f ? heldSway.Pose(tuning.IdleLoops, offHand: true) : HeldPose.Rest;

        Vector3 lPos = leftWalk.Position * leftWalkScale
            + leftIdle.Position * leftIdleScale
            + landPos * tuning.OffHandScale
            + leftPos.Value * amounts.HandBlow;
        Vector3 lRot = leftWalk.Rotation * leftWalkScale
            + leftIdle.Rotation * leftIdleScale
            + landRot * tuning.OffHandScale
            + leftRot.Value * amounts.HandBlow;
        return new HandOffset(lPos, lRot);
    }

    private (Vector3 Pos, Vector3 Rot) CurrentHandLanding(float aimHand)
    {
        float sharedLandDrop = amounts.LandingDip > 0f ? CurrentLandingDip() * amounts.LandingDip * aimHand : 0f;
        if (sharedLandDrop <= 0f) return default;
        float sharedLandPitch = tuning.HandLandingMaxDrop > 1e-5f
            ? -(sharedLandDrop / tuning.HandLandingMaxDrop) * tuning.HandLandingPitchDegrees
            : 0f;
        return (new Vector3(0f, -sharedLandDrop, sharedLandDrop * .22f), new Vector3(sharedLandPitch, 0f, 0f));
    }

    /// <summary>Zero-allocation critically/lightly damped 3D spring with hard value and velocity clamps.</summary>
    private struct Spring3
    {
        public Vector3 Value;
        public Vector3 Velocity;

        public void AddVelocity(Vector3 impulse, float maxVelocity)
        {
            Velocity += impulse;
            float len = Velocity.Length();
            if (len > maxVelocity && maxVelocity > 0f)
                Velocity *= maxVelocity / len;
        }

        public void Step(float dt, Vector3 pull, float omega, float zeta, float maxAbs)
        {
            if (Value == Vector3.Zero && Velocity == Vector3.Zero && pull == Vector3.Zero) return;
            Vector3 accel = pull - (omega * omega) * Value - (2f * zeta * omega) * Velocity;
            Velocity += accel * dt;
            Value += Velocity * dt;

            float len = Value.Length();
            if (len > maxAbs && maxAbs > 0f)
            {
                Value *= maxAbs / len;
                Velocity *= .5f;
            }
            if (pull == Vector3.Zero && Value.LengthSquared() < 1e-10f && Velocity.LengthSquared() < 1e-8f)
            {
                Value = Vector3.Zero;
                Velocity = Vector3.Zero;
            }
        }
    }
}
