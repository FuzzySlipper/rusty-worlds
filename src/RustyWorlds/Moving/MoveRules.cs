using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Moving;

/// <summary>
/// Ground speeds a game asks the Engine for in one step, in metres a second, along with an optional cap in the air.
/// </summary>
public readonly record struct MoveSpeeds(float Forward, float Backward, float Strafe, float? AirMaximum = null)
{
    /// <summary>The same speed in every direction.</summary>
    public static MoveSpeeds Uniform(float speed, float? airMaximum = null) => new(speed, speed, speed, airMaximum);

    /// <summary>Backward and sideways speeds as shares of the forward speed.</summary>
    public static MoveSpeeds Directional(float forward, float backwardShare, float strafeShare, float? airMaximum = null) =>
        new(forward, forward * backwardShare, forward * strafeShare, airMaximum);

    /// <summary>All speeds scaled together, such as for load, wading or channelling a spell.</summary>
    public MoveSpeeds Scaled(float factor) => new(Forward * factor, Backward * factor, Strafe * factor, AirMaximum * factor);

    /// <summary>Applies these speeds to an Engine configuration, leaving air speeds untouched when <see cref="AirMaximum"/> is null.</summary>
    public CharacterControllerConfig Apply(CharacterControllerConfig baseline)
    {
        Validate(Forward, nameof(Forward));
        Validate(Backward, nameof(Backward));
        Validate(Strafe, nameof(Strafe));
        if (AirMaximum is float air) Validate(air, nameof(AirMaximum));
        CharacterControllerConfig next = baseline with
        {
            Ground = baseline.Ground with
            {
                ForwardSpeed = Forward,
                BackwardSpeed = Backward,
                StrafeSpeed = Strafe,
            },
        };
        return AirMaximum is float cap
            ? next with { Air = next.Air with { MaximumSpeed = cap, WishSpeedCap = cap } }
            : next;
    }

    private static void Validate(float value, string name)
    {
        if (!float.IsFinite(value) || value < 0f)
            throw new ArgumentOutOfRangeException(name, value, "A speed must be finite and not negative.");
    }
}

/// <summary>
/// How the ground underfoot grips and slows a step, as shares of the game's base Engine ground settings:
/// 1 is dry ground, lower values slide further on wet rock or ice.
/// </summary>
public readonly record struct SurfaceGrip
{
    public SurfaceGrip() { }

    public SurfaceGrip(float acceleration = 1f, float braking = 1f, float friction = 1f, float speed = 1f) =>
        (Acceleration, Braking, Friction, Speed) = (acceleration, braking, friction, speed);

    /// <summary>Dry, ordinary ground: changes nothing in the game's base Engine configuration.</summary>
    public static SurfaceGrip Normal { get; } = new();

    public float Acceleration { get; init; } = 1f;
    public float Braking { get; init; } = 1f;
    public float Friction { get; init; } = 1f;
    public float Speed { get; init; } = 1f;

    /// <summary>An optional game label for the surface underfoot (such as "wet", "ice" or "mud"), passed through to speed rules and the settled step.</summary>
    public string? Kind { get; init; }

    /// <summary>Scales acceleration, braking, friction and top speeds on an Engine ground configuration.</summary>
    public CharacterGroundConfig Apply(CharacterGroundConfig baseline)
    {
        if (this == default || (Acceleration == 1f && Braking == 1f && Friction == 1f && Speed == 1f)) return baseline;
        Validate(Acceleration, nameof(Acceleration));
        Validate(Braking, nameof(Braking));
        Validate(Friction, nameof(Friction));
        Validate(Speed, nameof(Speed));
        return baseline with
        {
            ForwardSpeed = baseline.ForwardSpeed * Speed,
            BackwardSpeed = baseline.BackwardSpeed * Speed,
            StrafeSpeed = baseline.StrafeSpeed * Speed,
            Acceleration = baseline.Acceleration * Acceleration,
            Braking = baseline.Braking * Braking,
            Friction = baseline.Friction * Friction,
        };
    }

    private static void Validate(float value, string name)
    {
        if (!float.IsFinite(value) || value < 0f)
            throw new ArgumentOutOfRangeException(name, value, "A grip share must be finite and not negative.");
    }
}

/// <summary>The small set of facts <see cref="OnFoot"/> gives a game's speed rule for one step.</summary>
/// <param name="Stance">The effective stance for speed: always crouched while currently crouched or asking to crouch, so a failed stand under a low roof never grants standing speed.</param>
/// <param name="Sprinting">Whether running is active for this step.</param>
/// <param name="Wish">Which way the player asks to go across the floor, in local input axes (X right, Y forward).</param>
/// <param name="Grip">The ground underfoot.</param>
/// <param name="Grounded">Whether the body stood on ground before this step.</param>
public readonly record struct MoveContext(
    CharacterStance Stance,
    bool Sprinting,
    Vector2 Wish,
    SurfaceGrip Grip,
    bool Grounded);

/// <summary>
/// How a game tunes walking, running and crouching. Every number belongs to the game; Worlds supplies plain defaults.
/// Leave <see cref="SprintSpeed"/> null to disable running altogether.
/// </summary>
public sealed record MoveTuning
{
    public float WalkSpeed { get; init; } = 4.5f;

    /// <summary>Running speed in metres a second, or null when running is disabled.</summary>
    public float? SprintSpeed { get; init; }

    /// <summary>Crouched walking speed in metres a second, or null to walk at <see cref="WalkSpeed"/>.</summary>
    public float? CrouchedSpeed { get; init; }

    /// <summary>Speed when running while crouched, or null when crouching stops a run.</summary>
    public float? CrouchedSprintSpeed { get; init; }

    /// <summary>Backward and sideways speeds as shares of forward speed.</summary>
    public float BackwardShare { get; init; } = 1f;
    public float StrafeShare { get; init; } = 1f;

    /// <summary>How far below the top of the capsule the eyes sit, standing and crouched, in metres.</summary>
    public float StandingEyeBelowTop { get; init; } = .15f;
    public float CrouchedEyeBelowTop { get; init; } = .15f;

    /// <summary>Metres of deliberate grounded travel that earn one footstep. Zero disables step counting.</summary>
    public float StrideLength { get; init; } = .9f;

    /// <summary>Whether switched running stays on when the player stops moving. False by default: stopping ends a switched run.</summary>
    public bool KeepSprintWhenStopped { get; init; }

    /// <summary>Whether running requires moving forward (positive Y wish).</summary>
    public bool SprintNeedsForward { get; init; }

    /// <summary>Whether running is enabled at all under this tuning.</summary>
    public bool CanSprint => SprintSpeed is > 0f;

    /// <summary>Whether running is permitted while crouched under this tuning.</summary>
    public bool CanSprintCrouched => CrouchedSprintSpeed is > 0f;

    /// <summary>The default speeds from this tuning for a step context, before <see cref="SurfaceGrip"/> scales them.</summary>
    public MoveSpeeds DefaultSpeeds(in MoveContext context)
    {
        float baseSpeed = context.Stance == CharacterStance.Crouched
            ? context.Sprinting && CrouchedSprintSpeed is float crouchSprint ? crouchSprint : CrouchedSpeed ?? WalkSpeed
            : context.Sprinting && SprintSpeed is float sprint ? sprint : WalkSpeed;
        return BackwardShare == 1f && StrafeShare == 1f
            ? MoveSpeeds.Uniform(baseSpeed)
            : MoveSpeeds.Directional(baseSpeed, BackwardShare, StrafeShare);
    }

    internal MoveTuning Validate()
    {
        ValidateNonNegative(WalkSpeed, nameof(WalkSpeed));
        if (SprintSpeed is float sprint) ValidateNonNegative(sprint, nameof(SprintSpeed));
        if (CrouchedSpeed is float crouch) ValidateNonNegative(crouch, nameof(CrouchedSpeed));
        if (CrouchedSprintSpeed is float crouchSprint) ValidateNonNegative(crouchSprint, nameof(CrouchedSprintSpeed));
        ValidateNonNegative(BackwardShare, nameof(BackwardShare));
        ValidateNonNegative(StrafeShare, nameof(StrafeShare));
        ValidateNonNegative(StandingEyeBelowTop, nameof(StandingEyeBelowTop));
        ValidateNonNegative(CrouchedEyeBelowTop, nameof(CrouchedEyeBelowTop));
        ValidateNonNegative(StrideLength, nameof(StrideLength));
        return this;
    }

    private static void ValidateNonNegative(float value, string name)
    {
        if (!float.IsFinite(value) || value < 0f)
            throw new ArgumentOutOfRangeException(name, value, "Tuning values must be finite and not negative.");
    }
}

/// <summary>
/// A game's own speed rule, replacing <see cref="MoveTuning.DefaultSpeeds"/> when speed depends on the character,
/// load, active spells or surface.
/// </summary>
public interface IMoveRules
{
    MoveSpeeds Speeds(in MoveContext context);
}
