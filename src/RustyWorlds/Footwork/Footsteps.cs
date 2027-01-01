using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Noticing;

namespace RustyWorlds.Footwork;

/// <summary>Kind of locomotion contact emitted by <see cref="Footsteps"/>.</summary>
public enum FootstepKind
{
    /// <summary>Grounded footfall detected from <see cref="Steps"/>.</summary>
    Step,

    /// <summary>Landing impact from a jump or fall.</summary>
    Land,

    /// <summary>Swimming stroke cadence contact.</summary>
    Swim,

    /// <summary>Climbing hand/foot cadence contact.</summary>
    Climb,
}

/// <summary>Which foot or limb produced a <see cref="Footfall"/>.</summary>
public enum FootstepSide
{
    Left = 0,
    Right = 1,
    Both = 2,
}

/// <summary>Movement gait classifying cadence and loudness of a <see cref="Footfall"/>.</summary>
public enum FootstepGait
{
    Crouch,
    Walk,
    Run,
    Swim,
    Climb,
    Land,
}

/// <summary>
/// Surface classification returned by the game's surface callback. Audio banks and clip selection stay in the game.
/// </summary>
/// <param name="Name">Game-owned surface tag (e.g. "stone", "gravel", "wood", "snow", "water").</param>
/// <param name="Loudness">Relative loudness multiplier for audio playback (default 1).</param>
/// <param name="CarriesScale">Relative hearing distance multiplier for AI sound propagation (default 1).</param>
public readonly record struct SurfaceTag(string Name, float Loudness = 1f, float CarriesScale = 1f)
{
    public static SurfaceTag Default { get; } = new("ground", 1f, 1f);
}

/// <summary>Current locomotion posture supplied per step to <see cref="Footsteps.Update"/>.</summary>
public readonly record struct FootstepPosture
{
    /// <summary>Whether the actor is crouching / sneaking.</summary>
    public bool Crouched { get; init; }

    /// <summary>Encumbrance load from 0 (light) to 1+ (heavy), increasing loudness and hearing distance.</summary>
    public float Encumbrance { get; init; }

    /// <summary>Whether the actor is currently swimming (uses swim cadence instead of grounded feet).</summary>
    public bool Swimming { get; init; }

    /// <summary>Whether the actor is currently climbing (uses climb cadence instead of grounded feet).</summary>
    public bool Climbing { get; init; }

    /// <summary>Current movement speed in metres/second, used for swim/climb cadence scaling.</summary>
    public float MoveSpeed { get; init; }
}

/// <summary>Game-supplied tuning for footstep loudness, hearing carry distance, and non-ground cadence.</summary>
public sealed record FootstepTuning(
    float WalkCarries = 8f,
    float RunCarries = 18f,
    float WalkLoudness = 0.5f,
    float RunLoudness = 1.0f,
    float CrouchMultiplier = 0.4f,
    float EncumbranceLoudnessBonus = 0.4f,
    float EncumbranceCarriesBonus = 0.5f,
    float SwimCarries = 10f,
    float SwimLoudness = 0.65f,
    float ClimbCarries = 7f,
    float ClimbLoudness = 0.55f,
    float LandBaseCarries = 10f,
    float LandSpeedCarriesScale = 2.5f,
    float LandBaseLoudness = 0.6f,
    float LandSpeedLoudnessScale = 0.15f,
    float SwimCadence = 1.1f,
    float ClimbCadence = 1.4f,
    float BaseSwimSpeed = 1.5f,
    float BaseClimbSpeed = 1.2f,
    float MinActiveSpeed = 0.05f,
    float TeleportThreshold = 1.5f)
{
    public static FootstepTuning Default { get; } = new();
}

/// <summary>One detected footfall or locomotion contact event (value type, zero heap allocation).</summary>
/// <param name="Kind">Step, landing, swimming stroke, or climbing contact.</param>
/// <param name="Side">Left, right, or both feet.</param>
/// <param name="Gait">Walk, run, crouch, swim, climb, or land.</param>
/// <param name="At">World position of the footfall/contact.</param>
/// <param name="Surface">Surface tag supplied by the game callback.</param>
/// <param name="Loudness">Normalized audio loudness scalar for game audio routing.</param>
/// <param name="Carries">Unoccluded hearing distance in metres for <see cref="Barriers.Heard"/> / <see cref="Noticing.Noticing"/>.</param>
/// <param name="Cadence">Instantaneous contact cadence in contacts/second (0 for one-shot landings).</param>
public readonly record struct Footfall(
    FootstepKind Kind,
    FootstepSide Side,
    FootstepGait Gait,
    Vector3 At,
    SurfaceTag Surface,
    float Loudness,
    float Carries,
    float Cadence);

/// <summary>
/// Detects footfalls from <see cref="Steps"/> ground transitions (plus swimming, climbing, and landing pace hooks),
/// classifies surfaces via a game callback, computes gait/encumbrance loudness and hearing carry distances, and
/// optionally routes propagation through <see cref="Barriers.Heard"/> and <see cref="Noticing.Noticing"/>.
/// <para>Audio banks, clips, and music stay in the game. All hot-path update and propagation calls allocate nothing.</para>
/// </summary>
public sealed class Footsteps
{
    // Source lift above floor matching Noticing.Source so floor geometry does not self-occlude rays.
    private const float SourceHeight = 0.3f;

    private readonly Func<Vector3, FootstepKind, SurfaceTag>? surfaceAt;
    private readonly FootstepTuning tuning;

    private bool initialized;
    private bool leftDown;
    private bool rightDown;
    private Vector3 lastFeet;
    private float elapsed;
    private float lastGroundStepAt = -1f;
    private float swimPhase;
    private float climbPhase;
    private int alternateSide;

    /// <param name="surfaceAt">Optional callback classifying the surface at a world contact point. Defaults to <see cref="SurfaceTag.Default"/>.</param>
    /// <param name="tuning">Optional loudness, carry, and cadence tuning. Defaults to <see cref="FootstepTuning.Default"/>.</param>
    public Footsteps(Func<Vector3, FootstepKind, SurfaceTag>? surfaceAt = null, FootstepTuning? tuning = null)
    {
        this.surfaceAt = surfaceAt;
        this.tuning = tuning ?? FootstepTuning.Default;
    }

    /// <summary>Syncs internal state to <paramref name="steps"/> without emitting any footfalls (call after teleports or <see cref="Steps.Appear"/>).</summary>
    public void Reset(Steps steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        initialized = true;
        leftDown = steps.Of(0).Down;
        rightDown = steps.Of(1).Down;
        lastFeet = steps.Feet;
        swimPhase = 0f;
        climbPhase = 0f;
        lastGroundStepAt = -1f;
    }

    /// <summary>
    /// Advances footfall detection for one step and writes any emitted <see cref="Footfall"/> events into <paramref name="into"/>.
    /// Returns the number of events written. Zero heap allocations.
    /// </summary>
    public int Update(Steps steps, float seconds, in FootstepPosture posture, Span<Footfall> into)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (!float.IsFinite(seconds) || seconds < 0f)
            throw new ArgumentOutOfRangeException(nameof(seconds), "Seconds must be finite and non-negative.");

        if (!initialized)
        {
            Reset(steps);
            return 0;
        }

        elapsed += seconds;
        int written = 0;

        if (posture.Swimming)
        {
            leftDown = steps.Of(0).Down;
            rightDown = steps.Of(1).Down;
            lastFeet = steps.Feet;
            climbPhase = 0f;
            if (seconds > 0f && posture.MoveSpeed >= tuning.MinActiveSpeed)
            {
                float cadence = tuning.SwimCadence * MathF.Max(0.4f, posture.MoveSpeed / MathF.Max(0.1f, tuning.BaseSwimSpeed));
                swimPhase += cadence * seconds;
                while (swimPhase >= 1f)
                {
                    swimPhase -= 1f;
                    FootstepSide side = NextAlternatingSide();
                    if (written < into.Length)
                        into[written++] = BuildNonGround(FootstepKind.Swim, side, FootstepGait.Swim, steps.Feet, posture, tuning.SwimLoudness, tuning.SwimCarries, cadence);
                }
            }
            return written;
        }

        if (posture.Climbing)
        {
            leftDown = steps.Of(0).Down;
            rightDown = steps.Of(1).Down;
            lastFeet = steps.Feet;
            swimPhase = 0f;
            if (seconds > 0f && posture.MoveSpeed >= tuning.MinActiveSpeed)
            {
                float cadence = tuning.ClimbCadence * MathF.Max(0.4f, posture.MoveSpeed / MathF.Max(0.1f, tuning.BaseClimbSpeed));
                climbPhase += cadence * seconds;
                while (climbPhase >= 1f)
                {
                    climbPhase -= 1f;
                    FootstepSide side = NextAlternatingSide();
                    if (written < into.Length)
                        into[written++] = BuildNonGround(FootstepKind.Climb, side, FootstepGait.Climb, steps.Feet, posture, tuning.ClimbLoudness, tuning.ClimbCarries, cadence);
                }
            }
            return written;
        }

        swimPhase = 0f;
        climbPhase = 0f;

        Foot left = steps.Of(0);
        Foot right = steps.Of(1);

        // Suppress phantom footfalls when Steps.Appear teleported the body cleanly onto planted feet.
        float teleportSq = tuning.TeleportThreshold * tuning.TeleportThreshold;
        bool teleported = steps.Planted && steps.Walks == 0f && Vector3.DistanceSquared(lastFeet, steps.Feet) > teleportSq;
        if (!teleported)
        {
            if (!leftDown && left.Down && written < into.Length)
                into[written++] = BuildGroundStep(steps, FootstepSide.Left, left.Sole.At, posture);
            if (!rightDown && right.Down && written < into.Length)
                into[written++] = BuildGroundStep(steps, FootstepSide.Right, right.Sole.At, posture);
        }

        leftDown = left.Down;
        rightDown = right.Down;
        lastFeet = steps.Feet;
        return written;
    }

    /// <summary>Produces a landing impact <see cref="Footfall"/> scaled by impact speed, encumbrance, crouch, and surface. Zero heap allocations.</summary>
    public Footfall Land(Vector3 at, float impactSpeed, in FootstepPosture posture)
    {
        float speed = float.IsFinite(impactSpeed) ? MathF.Max(0f, impactSpeed) : 0f;
        float encumbrance = MathF.Max(0f, posture.Encumbrance);
        float crouchScale = posture.Crouched ? tuning.CrouchMultiplier : 1f;
        SurfaceTag surface = Classify(at, FootstepKind.Land);

        float loudness = (tuning.LandBaseLoudness + speed * tuning.LandSpeedLoudnessScale)
            * crouchScale
            * (1f + encumbrance * tuning.EncumbranceLoudnessBonus)
            * MathF.Max(0f, surface.Loudness);
        float carries = (tuning.LandBaseCarries + speed * tuning.LandSpeedCarriesScale)
            * crouchScale
            * (1f + encumbrance * tuning.EncumbranceCarriesBonus)
            * MathF.Max(0f, surface.CarriesScale);

        return new Footfall(FootstepKind.Land, FootstepSide.Both, FootstepGait.Land, at, surface, loudness, carries, 0f);
    }

    /// <summary>
    /// Computes perceived audibility in [0, 1] of <paramref name="footfall"/> at <paramref name="listenerEyes"/>
    /// through walls and shut doors via <see cref="Barriers.Heard"/>. Zero heap allocations.
    /// </summary>
    public static float HeardAt(Barriers barriers, in Footfall footfall, Vector3 listenerEyes)
    {
        ArgumentNullException.ThrowIfNull(barriers);
        if (footfall.Carries <= 0f) return 0f;

        Vector3 source = footfall.At + Vector3.UnitY * SourceHeight;
        float metres = Vector3.Distance(source, listenerEyes);
        if (metres >= footfall.Carries) return 0f;

        float left = barriers.Heard(source, listenerEyes);
        if (left <= 0f) return 0f;

        float effectiveMetres = left >= 1f ? metres : metres / left;
        if (effectiveMetres >= footfall.Carries) return 0f;
        return Math.Clamp(1f - effectiveMetres / footfall.Carries, 0f, 1f);
    }

    /// <summary>
    /// Batch-computes perceived audibility in [0, 1] for multiple listeners via <see cref="Barriers.Heard"/>.
    /// Zero heap allocations.
    /// </summary>
    public static void Propagate(Barriers barriers, in Footfall footfall, ReadOnlySpan<Vector3> listenerEyes, Span<float> audibility)
    {
        ArgumentNullException.ThrowIfNull(barriers);
        if (audibility.Length < listenerEyes.Length)
            throw new ArgumentException("Output audibility span must be at least as long as listenerEyes.", nameof(audibility));

        for (int i = 0; i < listenerEyes.Length; i++)
            audibility[i] = HeardAt(barriers, footfall, listenerEyes[i]);
    }

    /// <summary>Emits <paramref name="footfall"/> into <see cref="Noticing.Noticing"/> for AI hearing awareness.</summary>
    public static void Emit(Noticing.Noticing noticing, string by, in Footfall footfall, double at, Account says)
    {
        ArgumentNullException.ThrowIfNull(noticing);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        ArgumentNullException.ThrowIfNull(says);
        if (footfall.Carries <= 0f) return;
        noticing.Sounds(new Sound(by, footfall.At, footfall.Carries, says), at);
    }

    private Footfall BuildGroundStep(Steps steps, FootstepSide side, Vector3 at, in FootstepPosture posture)
    {
        float cadence = 0f;
        if (lastGroundStepAt >= 0f)
        {
            float dt = elapsed - lastGroundStepAt;
            if (dt > 1e-4f) cadence = 1f / dt;
        }
        lastGroundStepAt = elapsed;

        float runBlend = Math.Clamp(steps.Runs, 0f, 1f);
        float walkBlend = Math.Clamp(steps.Walks, 0f, 1f);
        FootstepGait gait = posture.Crouched
            ? FootstepGait.Crouch
            : runBlend >= 0.5f ? FootstepGait.Run : FootstepGait.Walk;

        float paceScale = Math.Clamp(0.6f + 0.4f * walkBlend, 0.6f, 1f);
        float baseLoudness = float.Lerp(tuning.WalkLoudness * paceScale, tuning.RunLoudness, runBlend);
        float baseCarries = float.Lerp(tuning.WalkCarries * paceScale, tuning.RunCarries, runBlend);

        float crouchScale = posture.Crouched ? tuning.CrouchMultiplier : 1f;
        float encumbrance = MathF.Max(0f, posture.Encumbrance);
        SurfaceTag surface = Classify(at, FootstepKind.Step);

        float loudness = baseLoudness
            * crouchScale
            * (1f + encumbrance * tuning.EncumbranceLoudnessBonus)
            * MathF.Max(0f, surface.Loudness);
        float carries = baseCarries
            * crouchScale
            * (1f + encumbrance * tuning.EncumbranceCarriesBonus)
            * MathF.Max(0f, surface.CarriesScale);

        return new Footfall(FootstepKind.Step, side, gait, at, surface, loudness, carries, cadence);
    }

    private Footfall BuildNonGround(
        FootstepKind kind,
        FootstepSide side,
        FootstepGait gait,
        Vector3 at,
        in FootstepPosture posture,
        float baseLoudness,
        float baseCarries,
        float cadence)
    {
        float crouchScale = posture.Crouched ? tuning.CrouchMultiplier : 1f;
        float encumbrance = MathF.Max(0f, posture.Encumbrance);
        SurfaceTag surface = Classify(at, kind);

        float loudness = baseLoudness
            * crouchScale
            * (1f + encumbrance * tuning.EncumbranceLoudnessBonus)
            * MathF.Max(0f, surface.Loudness);
        float carries = baseCarries
            * crouchScale
            * (1f + encumbrance * tuning.EncumbranceCarriesBonus)
            * MathF.Max(0f, surface.CarriesScale);

        return new Footfall(kind, side, gait, at, surface, loudness, carries, cadence);
    }

    private SurfaceTag Classify(Vector3 at, FootstepKind kind) =>
        surfaceAt is not null ? surfaceAt(at, kind) : SurfaceTag.Default;

    private FootstepSide NextAlternatingSide()
    {
        FootstepSide side = alternateSide == 0 ? FootstepSide.Left : FootstepSide.Right;
        alternateSide = 1 - alternateSide;
        return side;
    }
}
