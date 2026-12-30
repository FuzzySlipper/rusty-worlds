using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Handling;

/// <summary>The single physical state of a carryable object. Exactly one system owns its motion at any moment.</summary>
public enum CarryPhase
{
    /// <summary>At rest at its known spot and orientation (body asleep or retired while far/unloaded).</summary>
    Settled,

    /// <summary>Held in front of a carrier at reach, occupying the required hand(s).</summary>
    Held,

    /// <summary>Thrown and flying under Engine Dynamics until its first impact or rest.</summary>
    Airborne,

    /// <summary>Released, dropped, bumped or unsupported; moving under Engine Dynamics until it settles.</summary>
    Settling,
}

/// <summary>An action a carrier can ask to perform with a held object.</summary>
public enum CarryAction
{
    Lift,
    PutDown,
    Release,
    Throw,
}

/// <summary>Why a carrier lost hold of an object involuntarily.</summary>
public enum CarryLostReason
{
    /// <summary>The object caught on an obstacle and lagged beyond the break distance.</summary>
    LostReach,

    /// <summary>A wall or shut door came between the carrier's eyes and the object.</summary>
    Blocked,

    /// <summary>The carrier went down or was interrupted by a blow or action.</summary>
    Interrupted,

    /// <summary>The carrier left the area without bringing the object along.</summary>
    LeftArea,

    /// <summary>The object fell out of bounds and was recovered to its last safe spot.</summary>
    OutOfBounds,

    /// <summary>The object was removed from the world.</summary>
    Removed,
}

/// <summary>Physical properties and hand requirements for one carryable object, supplied by the game.</summary>
/// <param name="HalfExtents">Half-size of its cuboid collision shape in metres.</param>
/// <param name="Mass">Mass in kilograms. Used for strength checks, dynamics, throw speed and impact blows.</param>
/// <param name="TakesHands">Which hand(s) carrying it occupies: <see cref="Hands.Right"/>, <see cref="Hands.Left"/>, <see cref="Hands.Both"/>, or <see cref="Hands.None"/> for any single free hand.</param>
/// <param name="KeepUpright">Whether to lock pitch, roll and yaw so the object stays upright (e.g. for 2D billboards); false lets 3D objects tumble.</param>
/// <param name="HoldDistance">Distance in front of the carrier's eye in metres, or 0 to use <see cref="CarryTuning.HoldDistance"/>.</param>
/// <param name="Friction">Surface friction override, or negative to use <see cref="CarryTuning.Friction"/>.</param>
/// <param name="Restitution">Bounce override (0..1), or negative to use <see cref="CarryTuning.Restitution"/>.</param>
/// <param name="LinearDamping">Linear damping override, or negative to use <see cref="CarryTuning.LinearDamping"/>.</param>
/// <param name="AngularDamping">Angular damping override, or negative to use <see cref="CarryTuning.AngularDamping"/>.</param>
public readonly record struct CarrySpec(
    Vector3 HalfExtents,
    float Mass,
    Hands TakesHands = Hands.Right,
    bool KeepUpright = false,
    float HoldDistance = 0f,
    float Friction = -1f,
    float Restitution = -1f,
    float LinearDamping = -1f,
    float AngularDamping = -1f);

/// <summary>Where a carrier's eyes, gaze and feet stand for one update or carry action.</summary>
/// <param name="Carrier">The actor carrying or reaching for an object.</param>
/// <param name="Eye">Eye position in scene coordinates.</param>
/// <param name="Forward">Unit look direction in scene coordinates.</param>
/// <param name="Feet">Carrier feet position in scene coordinates.</param>
/// <param name="Yaw">Carrier facing yaw in radians (0 faces -Z).</param>
/// <param name="Alive">Whether the carrier is alive and upright (false releases carried objects).</param>
/// <param name="Interrupted">Whether a blow, stagger, or game rule interrupted carrying this step.</param>
public readonly record struct CarryHand(
    ActorId Carrier,
    Vector3 Eye,
    Vector3 Forward,
    Vector3 Feet,
    float Yaw,
    bool Alive = true,
    bool Interrupted = false);

/// <summary>Read-only pose and state snapshot of one carryable object.</summary>
public readonly record struct CarryPose(
    string Id,
    CarryPhase Phase,
    Spot Spot,
    Vector3 Centre,
    Vector3 Foot,
    Quaternion Rotation,
    Vector3 LinearVelocity,
    Vector3 AngularVelocity,
    Vector3 HalfExtents,
    float Mass,
    bool Simulated,
    bool Sleeping,
    ActorId? Carrier,
    Hands OccupiedHands,
    string? SupportId,
    Spot? LiftedFrom = null);

/// <summary>One deduplicated physical impact reported to the game.</summary>
/// <param name="ImpactId">Monotonic identifier, persisted across saves so no impact replays.</param>
/// <param name="Id">The carryable object that struck something.</param>
/// <param name="Phase">Phase of the object when the impact occurred (<see cref="CarryPhase.Airborne"/> or <see cref="CarryPhase.Settling"/>).</param>
/// <param name="OtherId">The other carryable object struck, or null for static world/door geometry or an actor.</param>
/// <param name="HitActor">The actor struck, if any. When non-null, harm flows through <see cref="Harm.Hurt(ActorId, in Blow)"/> via <see cref="ICarryRules.BlowOf"/>.</param>
/// <param name="Environment">True when the contact was with static world collision or a shut door.</param>
/// <param name="Point">Contact point in scene coordinates.</param>
/// <param name="Normal">Outward surface normal in scene coordinates.</param>
/// <param name="Impulse">Solver impulse vector (N·s).</param>
/// <param name="ImpulseMagnitude">Magnitude of the impulse (N·s).</param>
/// <param name="Mass">Mass of the striking object in kilograms.</param>
/// <param name="ImpactSpeed">Closing speed estimate (m/s).</param>
/// <param name="ThrownBy">Actor who threw the object, if any.</param>
public readonly record struct CarryImpact(
    ulong ImpactId,
    string Id,
    CarryPhase Phase,
    string? OtherId,
    ActorId? HitActor,
    bool Environment,
    Vector3 Point,
    Vector3 Normal,
    Vector3 Impulse,
    float ImpulseMagnitude,
    float Mass,
    float ImpactSpeed,
    ActorId? ThrownBy);

/// <summary>Result of a lift, put-down, release or throw attempt.</summary>
public readonly record struct CarryResult(bool Succeeded, string? Id = null, string? WhyNot = null)
{
    public static CarryResult Ok(string id) => new(true, id, null);
    public static CarryResult Refused(string why, string? id = null) => new(false, id, why);
}

/// <summary>Shared physics, reach and settling tuning for <see cref="Carrying"/>.</summary>
public sealed record CarryTuning
{
    /// <summary>Gravity magnitude in m/s².</summary>
    public float Gravity { get; init; } = 9.81f;

    /// <summary>How close a loose object must be to an active carrier/viewer to simulate a Dynamics body (m).</summary>
    public float ActivationRadius { get; init; } = 24f;

    /// <summary>Extra hysteresis margin before retiring a sleeping body (m).</summary>
    public float RetireMargin { get; init; } = 3f;

    /// <summary>Substep rate for Engine Dynamics while any body is awake (Hz).</summary>
    public int StepsPerSecond { get; init; } = 60;

    /// <summary>Maximum distance from eye to object surface to lift (m).</summary>
    public float Reach { get; init; } = 2.5f;

    /// <summary>Maximum reach for deliberate put-down placement (m).</summary>
    public float PlaceReach { get; init; } = 2.8f;

    /// <summary>Default distance ahead of the carrier's eye while held (m).</summary>
    public float HoldDistance { get; init; } = 1.25f;

    /// <summary>How far below the carrier's eye line a held object sits so it does not block the center reticle (m).</summary>
    public float HoldDrop { get; init; } = 0.28f;

    /// <summary>Time constant for closing the gap between held object and target hold point (s).</summary>
    public float FollowSeconds { get; init; } = 0.07f;

    /// <summary>Maximum follow speed toward the hold point (m/s).</summary>
    public float CarrySpeed { get; init; } = 9f;

    /// <summary>How far a held object may lag behind its hold target after reaching it before slipping (m).</summary>
    public float BreakDistance { get; init; } = 0.95f;

    /// <summary>Maximum velocity kept when releasing an object gently (m/s).</summary>
    public float MaxReleaseSpeed { get; init; } = 2.5f;

    /// <summary>Maximum trace depth below hold point when looking into air during PutDown (m).</summary>
    public float MaxDropHeight { get; init; } = 4f;

    /// <summary>Default friction against floors and other loose bodies.</summary>
    public float Friction { get; init; } = 0.95f;

    /// <summary>Default restitution (0..1).</summary>
    public float Restitution { get; init; } = 0.12f;

    /// <summary>Default linear damping.</summary>
    public float LinearDamping { get; init; } = 0.25f;

    /// <summary>Default angular damping.</summary>
    public float AngularDamping { get; init; } = 0.45f;

    /// <summary>Minimum mass in kilograms.</summary>
    public float MinimumMass { get; init; } = 0.1f;

    /// <summary>Speed threshold below which a body may sleep (m/s).</summary>
    public float SleepSpeed { get; init; } = 0.12f;

    /// <summary>Seconds below <see cref="SleepSpeed"/> before sleeping.</summary>
    public float SleepSeconds { get; init; } = 0.30f;

    /// <summary>Minimum solver impulse (N·s) that triggers <see cref="ICarryRules.OnImpact"/>.</summary>
    public float MinImpactImpulse { get; init; } = 4.5f;

    /// <summary>Minimum impact speed estimate (m/s) that triggers <see cref="ICarryRules.OnImpact"/>, keeping gentle set-downs silent.</summary>
    public float MinImpactSpeed { get; init; } = 1.2f;

    /// <summary>Minimum object speed (m/s) before an airborne or settling loose object strikes an actor.</summary>
    public float MinActorHitSpeed { get; init; } = 1.5f;

    /// <summary>Minimum seconds between repeated impact notifications against the same target.</summary>
    public float ImpactCooldownSeconds { get; init; } = 0.40f;

    /// <summary>How far below its last safe spot an object may fall before being recovered there (m).</summary>
    public float MaxFallBelowRest { get; init; } = 30f;

    /// <summary>Collision group bitmask assigned to loose carried bodies.</summary>
    public uint CollisionGroup { get; init; } = 1u << 3;

    /// <summary>Collision mask controlling what loose bodies collide with.</summary>
    public uint CollisionMask { get; init; } = uint.MaxValue;

    /// <summary>Validates that all tuning fields are finite and within sensible bounds.</summary>
    public CarryTuning Validate()
    {
        if (StepsPerSecond is < 10 or > 480) throw new ArgumentException("StepsPerSecond must be between 10 and 480.");
        if (!Positive(Gravity) || !Positive(ActivationRadius) || !Positive(Reach) || !Positive(PlaceReach)
            || !Positive(HoldDistance) || !Positive(FollowSeconds) || !Positive(CarrySpeed) || !Positive(BreakDistance)
            || !Positive(MinimumMass) || !Positive(MaxFallBelowRest) || !Positive(MaxDropHeight))
            throw new ArgumentException("CarryTuning distances, speeds, gravity and mass limits must be finite and positive.");
        if (!NonNegative(RetireMargin) || !NonNegative(HoldDrop) || !NonNegative(Friction) || !NonNegative(LinearDamping) || !NonNegative(AngularDamping)
            || !NonNegative(SleepSpeed) || !NonNegative(SleepSeconds) || !NonNegative(MinImpactImpulse) || !NonNegative(MinImpactSpeed)
            || !NonNegative(MinActorHitSpeed) || !NonNegative(ImpactCooldownSeconds) || !NonNegative(MaxReleaseSpeed))
            throw new ArgumentException("CarryTuning margins, damping, friction and thresholds must be finite and non-negative.");
        if (!float.IsFinite(Restitution) || Restitution is < 0f or > 1f)
            throw new ArgumentException("Restitution must be between 0 and 1.");
        if (HoldDistance > Reach)
            throw new ArgumentException("HoldDistance cannot exceed Reach.");
        return this;

        static bool Positive(float v) => float.IsFinite(v) && v > 0f;
        static bool NonNegative(float v) => float.IsFinite(v) && v >= 0f;
    }
}

/// <summary>Game-supplied policy for lifting, carrying, throwing, actor blows, and impacts.</summary>
public interface ICarryRules
{
    /// <summary>Physical specification for <paramref name="id"/> (dimensions, mass, hands needed, upright lock).</summary>
    CarrySpec SpecOf(string id);

    /// <summary>Why <paramref name="carrier"/> cannot lift <paramref name="id"/> now (e.g. too heavy, hands busy), or null when allowed.</summary>
    string? WhyCannotLift(ActorId carrier, string id, in CarrySpec spec) => null;

    /// <summary>Why <paramref name="carrier"/> cannot perform <paramref name="action"/> with <paramref name="id"/> now, or null when allowed.</summary>
    string? WhyCannotAct(ActorId carrier, string id, CarryAction action) => null;

    /// <summary>Available throw impulse in N·s. Heavier objects fly slower; clamped by <see cref="MaxThrowSpeed"/>.</summary>
    float ThrowImpulse(ActorId carrier, string id, in CarrySpec spec) => spec.Mass * 8f;

    /// <summary>Maximum launch speed on throw in m/s.</summary>
    float MaxThrowSpeed(ActorId carrier, string id, in CarrySpec spec) => 14f;

    /// <summary>Upward launch lift added to throw velocity in m/s.</summary>
    float ThrowLift(ActorId carrier, string id, in CarrySpec spec) => 1.1f;

    /// <summary>Carrier body radius in metres, kept clear when placing or releasing.</summary>
    float CarrierRadius(ActorId carrier) => 0.35f;

    /// <summary>Whether <paramref name="carrier"/> can currently spare <paramref name="hands"/> (in addition to hands already occupied by <see cref="Carrying"/>).</summary>
    bool HandsAvailable(ActorId carrier, Hands hands) => true;

    /// <summary>
    /// Converts an impact against an actor (<see cref="CarryImpact.HitActor"/>) into a <see cref="Blow"/> applied through
    /// <see cref="Harm.Hurt(ActorId, in Blow)"/> (so protected actors remain protected and <see cref="Blow.By"/> identifies who threw it).
    /// Return null when a thrown object causes no harm in this game.
    /// </summary>
    Blow? BlowOf(in CarryImpact impact) => null;

    /// <summary>Called once per distinct significant impact. Games decide breaking, noise, or effects.</summary>
    void OnImpact(in CarryImpact impact) { }

    /// <summary>
    /// Called as a carried object moves from where it was lifted (<paramref name="liftedFrom"/>) to <paramref name="now"/>,
    /// letting the game decide when moving someone else's object aside crosses the line into carrying it off.
    /// </summary>
    void OnCarried(ActorId carrier, string id, in Spot liftedFrom, in Spot now) { }

    /// <summary>Called when a carried object is dropped involuntarily.</summary>
    void OnLostCarry(ActorId carrier, string id, CarryLostReason reason, string? message) { }

    /// <summary>Called when a tracked object changes phase or settles at a new pose.</summary>
    void OnStateChanged(string id, CarryPhase from, CarryPhase to, in CarryPose pose) { }
}

/// <summary>Plain-value save state for one tracked loose object (browser-safe JSON: no KeyValuePair).</summary>
public sealed record CarriedObjectState(
    string Id,
    CarryPhase Phase,
    Spot Spot,
    Quaternion Rotation,
    Vector3 LinearVelocity,
    Vector3 AngularVelocity,
    Spot LastSafeSpot,
    ActorId? Carrier = null,
    Hands OccupiedHands = Hands.None,
    ActorId? ThrownBy = null,
    string? SupportId = null,
    bool ReachedHold = false,
    bool ThrowImpactReported = false,
    float ImpactCooldown = 0f,
    Spot? LiftedFrom = null,
    float ThrowGrace = 0f,
    string? LastImpactTarget = null);

/// <summary>Plain-value save state for <see cref="Carrying"/>.</summary>
public sealed record CarryState(ulong NextImpactId, IReadOnlyList<CarriedObjectState> Objects);
