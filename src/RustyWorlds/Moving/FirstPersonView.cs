using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;
using RustyWorlds.Flying;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Moving;

/// <summary>
/// Game-supplied tuning for a first-person view: eye offsets from the capsule top, default world and held-item lenses,
/// aim zoom and turn scaling, clipping planes, presentation delay and bounds on purely visual eye motion.
/// <para>
/// Personal player settings (field of view, pointer/stick sensitivity, inversion and camera motion scale) stay with
/// Engine <see cref="FpsInput"/> and <see cref="IPlayerOptionsService"/>; Worlds applies them here without storing copies.
/// </para>
/// </summary>
public sealed record ViewTuning
{
    /// <summary>Eye distance below the top of the standing capsule, in metres.</summary>
    public float StandingEyeBelowTop { get; init; } = .15f;

    /// <summary>Eye distance below the top of the crouched capsule, in metres.</summary>
    public float CrouchedEyeBelowTop { get; init; } = .15f;

    /// <summary>Default vertical world field of view in degrees when the player has not changed the Engine FOV option.</summary>
    public float WorldFovDegrees { get; init; } = 75f;

    /// <summary>
    /// Fixed vertical field of view in degrees for held items (<see cref="CameraDescriptor.ViewmodelFovYDegrees"/>),
    /// or 0 to follow the world lens. Chaos uses 55.1° against a 75° world default.
    /// </summary>
    public float HandFovDegrees { get; init; }

    /// <summary>Near clipping plane distance, in metres.</summary>
    public double NearPlane { get; init; } = .05;

    /// <summary>Far clipping plane distance, in metres.</summary>
    public double FarPlane { get; init; } = 120;

    /// <summary>Presentation interpolation delay for normal ground samples, in seconds.</summary>
    public double SampleDelaySeconds { get; init; } = 1d / 60;

    /// <summary>
    /// Maximum purely visual eye displacement in metres (after scaling by <see cref="FpsInput.CameraMotion"/>).
    /// Zero enforces strictly steady eyes. Keeps the drawn crosshair aligned with authoritative <see cref="Gaze"/>.
    /// </summary>
    public float MaxVisualOffsetMetres { get; init; } = .05f;

    /// <summary>
    /// Maximum purely visual angular deflection (radial magnitude of pitch and yaw offset) in degrees
    /// (after scaling by <see cref="FpsInput.CameraMotion"/>).
    /// Kept small so the centre crosshair stays on the target at arm's length and at 30 m; zero keeps gaze direction exact.
    /// </summary>
    public float MaxVisualAngleDegrees { get; init; } = .25f;

    /// <summary>Maximum purely visual roll in degrees (rotates around the sight axis without shifting the centre crosshair).</summary>
    public float MaxVisualRollDegrees { get; init; } = 3f;

    /// <summary>Minimum clearance margin kept from walls, low ceilings and water surface when applying purely visual eye offsets, in metres.</summary>
    public float VisualClearanceMargin { get; init; } = .08f;

    /// <summary>
    /// Half-width world zoom scale when fully aimed, in (0, 1]. 1 disables world narrowing on aim;
    /// smaller values (such as 0.65) narrow the world lens in tangent space.
    /// </summary>
    public float AimWorldScale { get; init; } = 1f;

    /// <summary>
    /// Vertical held-item field of view in degrees when fully aimed, or 0 to keep <see cref="HandFovDegrees"/>
    /// (or hold the player's unzoomed world FOV while the world narrows, when <see cref="HandFovDegrees"/> is also 0).
    /// </summary>
    public float AimHandFovDegrees { get; init; }

    /// <summary>World seconds to transition between hip and full aim (0 switches immediately).</summary>
    public float AimTransitionSeconds { get; init; } = .15f;

    /// <summary>Turning speed multiplier when fully aimed, in (0, 1]. 1 keeps normal look speed while zoomed.</summary>
    public float AimTurnScale { get; init; } = 1f;

    internal ViewTuning Validate()
    {
        if (!float.IsFinite(StandingEyeBelowTop) || StandingEyeBelowTop < 0f) throw new ArgumentOutOfRangeException(nameof(StandingEyeBelowTop));
        if (!float.IsFinite(CrouchedEyeBelowTop) || CrouchedEyeBelowTop < 0f) throw new ArgumentOutOfRangeException(nameof(CrouchedEyeBelowTop));
        if (!float.IsFinite(WorldFovDegrees) || WorldFovDegrees <= 1f || WorldFovDegrees >= 179f) throw new ArgumentOutOfRangeException(nameof(WorldFovDegrees));
        if (!float.IsFinite(HandFovDegrees) || HandFovDegrees < 0f || HandFovDegrees >= 179f) throw new ArgumentOutOfRangeException(nameof(HandFovDegrees));
        if (!double.IsFinite(NearPlane) || NearPlane <= 0d) throw new ArgumentOutOfRangeException(nameof(NearPlane));
        if (!double.IsFinite(FarPlane) || FarPlane <= NearPlane) throw new ArgumentOutOfRangeException(nameof(FarPlane));
        if (!double.IsFinite(SampleDelaySeconds) || SampleDelaySeconds < 0d) throw new ArgumentOutOfRangeException(nameof(SampleDelaySeconds));
        if (!float.IsFinite(MaxVisualOffsetMetres) || MaxVisualOffsetMetres < 0f) throw new ArgumentOutOfRangeException(nameof(MaxVisualOffsetMetres));
        if (!float.IsFinite(MaxVisualAngleDegrees) || MaxVisualAngleDegrees < 0f || MaxVisualAngleDegrees >= 45f) throw new ArgumentOutOfRangeException(nameof(MaxVisualAngleDegrees));
        if (!float.IsFinite(MaxVisualRollDegrees) || MaxVisualRollDegrees < 0f || MaxVisualRollDegrees >= 89f) throw new ArgumentOutOfRangeException(nameof(MaxVisualRollDegrees));
        if (!float.IsFinite(VisualClearanceMargin) || VisualClearanceMargin < 0f) throw new ArgumentOutOfRangeException(nameof(VisualClearanceMargin));
        if (!float.IsFinite(AimWorldScale) || AimWorldScale <= 0f || AimWorldScale > 1f) throw new ArgumentOutOfRangeException(nameof(AimWorldScale));
        if (!float.IsFinite(AimHandFovDegrees) || AimHandFovDegrees < 0f || AimHandFovDegrees >= 179f) throw new ArgumentOutOfRangeException(nameof(AimHandFovDegrees));
        if (!float.IsFinite(AimTransitionSeconds) || AimTransitionSeconds < 0f) throw new ArgumentOutOfRangeException(nameof(AimTransitionSeconds));
        if (!float.IsFinite(AimTurnScale) || AimTurnScale <= 0f || AimTurnScale > 1f) throw new ArgumentOutOfRangeException(nameof(AimTurnScale));
        return this;
    }
}

/// <summary>
/// Purely visual motion layered onto the drawn camera without altering authoritative <see cref="Gaze"/>.
/// <see cref="LocalPosition"/> is in eye-local metres (X right, Y up, Z forward along gaze); angles are in degrees.
/// Scaled by <see cref="FpsInput.CameraMotion"/>, bounded by <see cref="ViewTuning"/>, and shrunk for solid and water clearance.
/// </summary>
public readonly record struct ViewOffset(
    Vector3 LocalPosition = default,
    float PitchDegrees = 0f,
    float YawDegrees = 0f,
    float RollDegrees = 0f)
{
    public static ViewOffset None => default;
    public bool IsZero => LocalPosition == Vector3.Zero && PitchDegrees == 0f && YawDegrees == 0f && RollDegrees == 0f;
}

/// <summary>
/// Solid and water boundaries that purely visual eye motion (<see cref="ViewOffset"/>) must never cross.
/// </summary>
public readonly record struct ViewClearance(
    Barriers? Barriers = null,
    float? WaterSurfaceY = null);

/// <summary>
/// Resolved world and held-item vertical fields of view, aim zoom progress and look-turn multiplier.
/// <see cref="HandFovDegrees"/> is 0 when held items follow the world lens (<see cref="CameraDescriptor.ViewmodelFovYDegrees"/>).
/// </summary>
public readonly record struct ViewLens(
    double WorldFovDegrees,
    double HandFovDegrees,
    float AimProgress,
    float TurnScale)
{
    /// <summary>Effective vertical field of view in degrees used to draw held items.</summary>
    public double EffectiveHandFovDegrees => HandFovDegrees > 0d ? HandFovDegrees : WorldFovDegrees;

    /// <summary>
    /// Computes pure geometric frustum half-extents at <paramref name="depth"/> metres in front of the eye so a game
    /// can frame its own hands against either the fixed hand lens or the world lens.
    /// </summary>
    public ViewFraming Framing(float depth, float aspectRatio = 16f / 9f)
    {
        if (!float.IsFinite(depth) || depth <= 0f) throw new ArgumentOutOfRangeException(nameof(depth));
        if (!float.IsFinite(aspectRatio) || aspectRatio <= 0f) throw new ArgumentOutOfRangeException(nameof(aspectRatio));
        double handHalfHeight = depth * Math.Tan(EffectiveHandFovDegrees * Math.PI / 360d);
        double worldHalfHeight = depth * Math.Tan(WorldFovDegrees * Math.PI / 360d);
        return new ViewFraming(
            WorldFovDegrees,
            EffectiveHandFovDegrees,
            depth,
            aspectRatio,
            (float)handHalfHeight,
            (float)(handHalfHeight * aspectRatio),
            (float)worldHalfHeight,
            (float)(worldHalfHeight * aspectRatio));
    }
}

/// <summary>
/// Pure geometric framing facts at a chosen hand depth: where the edges of the held-item and world views lie, in metres.
/// Where the hands sit stays with the game.
/// </summary>
public readonly record struct ViewFraming(
    double WorldFovDegrees,
    double HandFovDegrees,
    float Depth,
    float AspectRatio,
    float HalfHeight,
    float HalfWidth,
    float WorldHalfHeight,
    float WorldHalfWidth);

/// <summary>
/// Shared first-person view policy above Engine <see cref="FpsInput"/>, <see cref="LookState"/>, <see cref="CameraDescriptor"/>
/// and <see cref="CameraSampleRequest"/>. Does not own or wrap an Engine <see cref="Camera"/>: the game creates its own camera
/// and passes <see cref="Sample"/> directly to <see cref="ICameraViewService.UpdateCameraSample"/>.
/// <para>
/// Keeps authoritative <see cref="Gaze"/> (used by Pointing, Strikes, spells, throwing and carrying) strictly separate from
/// purely visual motion (<see cref="ViewOffset"/>), preserves separate world and held-item lenses, applies aim zoom on world time
/// while turning responds on host time (even on zero-step redraws), and emits explicit discontinuity cuts on teleports, loads,
/// origin moves, penetration recovery, flight and map-view returns without guessing from position jumps.
/// </para>
/// </summary>
public sealed class FirstPersonView
{
    private const double RadiansToDegrees = 180d / Math.PI;
    private const double DegreesToRadians = Math.PI / 180d;
    private const double MaxDrawnPitchDegrees = 89.9;
    private const float MaxWaterClearanceMargin = .04f;

    private static readonly CameraViewport FullViewport = new(0, 0, 1, 1);

    private readonly ViewTuning tuning;
    private bool wasExternalView;
    private ViewOffset lastVisualOffset;

    public FirstPersonView(ViewTuning? tuning = null)
    {
        this.tuning = (tuning ?? new ViewTuning()).Validate();
    }

    public ViewTuning Tuning => tuning;

    /// <summary>Authoritative Engine look angles (yaw and pitch in radians). Never mutated by purely visual motion.</summary>
    public LookState Look { get; private set; }

    public float YawDegrees => Look.YawRadians * 180 / MathF.PI;
    public float PitchDegrees => Look.PitchRadians * 180 / MathF.PI;

    /// <summary>Authoritative unit forward gaze direction from <see cref="Look"/>.</summary>
    public Vector3 Forward => ForwardOf(Look);

    /// <summary>Whether the game currently requests narrowed aim view.</summary>
    public bool Aiming { get; set; }

    /// <summary>Current aim transition progress from 0 (hip) to 1 (fully aimed), advanced strictly on world time.</summary>
    public float AimProgress { get; private set; }

    /// <summary>Optional temporary vertical world FOV override in degrees (e.g. a portrait or dialogue lens); null uses Engine options.</summary>
    public double? WorldFovOverride { get; set; }

    /// <summary>Optional held-item vertical FOV override in degrees (0 follows world); null uses <see cref="ViewTuning.HandFovDegrees"/>.</summary>
    public float? HandFovOverride { get; set; }

    /// <summary>Optional far clip plane override in metres; null uses <see cref="ViewTuning.FarPlane"/>.</summary>
    public double? FarPlaneOverride { get; set; }

    /// <summary>Whether the next published sample will carry an explicit discontinuity cut (<c>Cut = 1</c>).</summary>
    public bool CutPending { get; private set; } = true;

    /// <summary>The exact Engine <see cref="CameraSampleRequest"/> built on the latest <see cref="Sample"/> call.</summary>
    public CameraSampleRequest LastSample { get; private set; }

    /// <summary>The drawn camera pose built on the latest <see cref="Sample"/> call.</summary>
    public CameraPose LastDrawnPose { get; private set; }

    /// <summary>The visual roll in degrees applied on the latest <see cref="Sample"/> call.</summary>
    public double LastRollDegrees { get; private set; }

    /// <summary>Eye offset below the top of the capsule for <paramref name="stance"/>, in metres.</summary>
    public float EyeBelowTop(CharacterStance stance) =>
        stance == CharacterStance.Crouched ? tuning.CrouchedEyeBelowTop : tuning.StandingEyeBelowTop;

    /// <summary>Authoritative eye position computed from capsule <paramref name="feet"/> and resolved <paramref name="body"/>/<paramref name="stance"/>.</summary>
    public Vector3 EyesFromFeet(Vector3 feet, BodySize body, CharacterStance stance) =>
        feet + Vector3.UnitY * MathF.Max(0f, body.Height - EyeBelowTop(stance));

    /// <summary>Authoritative eye position computed from capsule <paramref name="centre"/> and resolved <paramref name="body"/>/<paramref name="stance"/>.</summary>
    public Vector3 EyesFromCentre(Vector3 centre, BodySize body, CharacterStance stance) =>
        centre + Vector3.UnitY * (body.Height * .5f - EyeBelowTop(stance));

    /// <summary>Authoritative gaze ray (eyes + forward) unaffected by purely visual motion.</summary>
    public Gaze GazeAt(Vector3 eyes) => new(eyes, Forward);

    /// <summary>Sets authoritative <see cref="Look"/> directly without altering cut state.</summary>
    public void SetLook(LookState look) => Look = look;

    /// <summary>
    /// Marks an explicit camera discontinuity cut for the next <see cref="Sample"/> (teleport, save/load, origin move,
    /// penetration recovery, flight toggle, or returning from a map view). Never guessed from position jumps.
    /// Also clears any frozen visual offset so stale sway never crosses a cut.
    /// </summary>
    public void Cut()
    {
        CutPending = true;
        lastVisualOffset = ViewOffset.None;
    }

    /// <summary>
    /// Sets authoritative facing and requests a discontinuity cut (used on teleport, spawn, load, or map step-down).
    /// </summary>
    public void Place(LookState look, bool resetAim = true)
    {
        Look = look;
        if (resetAim)
        {
            Aiming = false;
            AimProgress = 0f;
        }
        Cut();
    }

    /// <summary>Marks an explicit discontinuity cut on a scene/world origin rebase while preserving facing and aim.</summary>
    public void MoveOrigin() => Cut();

    /// <summary>
    /// Applies pointer and controller look from Engine <see cref="FpsInput"/> on host time, including redraws with zero
    /// simulation steps. Honors Engine sensitivity and inversion directly, applies <see cref="ViewTuning.AimTurnScale"/>
    /// while zoomed, and runs optional view-help adjustment. Leaves <see cref="Look"/> untouched on zero input to avoid rounding drift.
    /// </summary>
    public LookState ApplyLook(
        FpsInput input,
        in FpsInputFrame frame,
        float hostSeconds,
        Func<Vector2, float, bool, Vector2>? helped = null,
        bool moving = false)
    {
        ArgumentNullException.ThrowIfNull(input);
        bool hasLook = frame.ControllerLookRadians != Vector2.Zero || frame.PointerDelta != Vector2.Zero;
        LookState turned = hasLook ? input.IntegrateLook(Look, frame).After : Look;
        Vector2 by = new(MathF.IEEERemainder(turned.YawRadians - Look.YawRadians, MathF.Tau), turned.PitchRadians - Look.PitchRadians);

        float turnScale = float.Lerp(1f, tuning.AimTurnScale, AimProgress);
        bool scaled = turnScale != 1f && by != Vector2.Zero;
        if (scaled) by *= turnScale;

        if (helped?.Invoke(by, hostSeconds, moving) is Vector2 adjusted && adjusted != by)
        {
            TurnBy(adjusted, input.Config.PointerLookConfig);
        }
        else if (scaled)
        {
            TurnBy(by, input.Config.PointerLookConfig);
        }
        else
        {
            Look = turned;
        }
        return Look;
    }

    /// <summary>
    /// Applies mouse and controller look from a <see cref="StickFrame"/> separately so mouse deltas never receive stick
    /// curves, stick fine-aim slowdown or stick aiming help, while mouse and stick in the same update both count by their own rules.
    /// </summary>
    public LookState ApplyLook(
        FpsInput input,
        in StickFrame frame,
        float hostSeconds,
        Func<Vector2, float, bool, Vector2>? stickHelped = null,
        bool moving = false)
    {
        ArgumentNullException.ThrowIfNull(input);
        float viewAimScale = float.Lerp(1f, tuning.AimTurnScale, AimProgress);

        // 1. Mouse delta: pure Engine sensitivity & inversion (plus view zoom scale if active); never stick-shaped or stick-assisted.
        if (frame.PointerDelta != Vector2.Zero)
        {
            FpsInputFrame mouseOnly = new() { PointerDelta = frame.PointerDelta };
            LookState afterMouse = input.IntegrateLook(Look, mouseOnly).After;
            if (viewAimScale != 1f)
            {
                Vector2 mouseBy = new(MathF.IEEERemainder(afterMouse.YawRadians - Look.YawRadians, MathF.Tau), afterMouse.PitchRadians - Look.PitchRadians);
                TurnBy(mouseBy * viewAimScale, input.Config.PointerLookConfig);
            }
            else
            {
                Look = afterMouse;
            }
        }

        // 2. Controller stick look + optional stick aim assistance (only when AssistAllowed).
        bool hasStick = frame.StickLookRadians != Vector2.Zero;
        if (!hasStick && (!frame.AssistAllowed || stickHelped is null))
            return Look;

        LookState afterStick = hasStick
            ? input.IntegrateLook(Look, new FpsInputFrame { ControllerLookRadians = frame.StickLookRadians }).After
            : Look;
        Vector2 stickBy = new(MathF.IEEERemainder(afterStick.YawRadians - Look.YawRadians, MathF.Tau), afterStick.PitchRadians - Look.PitchRadians);
        bool scaled = viewAimScale != 1f && stickBy != Vector2.Zero;
        if (scaled) stickBy *= viewAimScale;

        if (frame.AssistAllowed && stickHelped?.Invoke(stickBy, hostSeconds, moving) is Vector2 helped && helped != stickBy)
        {
            TurnBy(helped, input.Config.PointerLookConfig);
        }
        else if (scaled)
        {
            TurnBy(stickBy, input.Config.PointerLookConfig);
        }
        else if (hasStick)
        {
            Look = afterStick;
        }
        return Look;
    }

    /// <summary>Turns authoritative <see cref="Look"/> by yaw and pitch degrees, clamped by <paramref name="lookConfig"/>.</summary>
    public void LookBy(double yawDegrees, double pitchDegrees, LookConfig lookConfig)
    {
        if (yawDegrees == 0d && pitchDegrees == 0d) return;
        TurnBy(new Vector2((float)(yawDegrees * Math.PI / 180), (float)(pitchDegrees * Math.PI / 180)), lookConfig);
    }

    /// <summary>Turns authoritative <see cref="Look"/> from <paramref name="eyes"/> directly toward <paramref name="target"/>.</summary>
    public void LookAt(Vector3 eyes, Vector3 target, LookConfig lookConfig)
    {
        Vector3 way = target - eyes;
        if (way.LengthSquared() <= 1e-10f) return;
        double yaw = Math.Atan2(way.X, -way.Z) * 180 / Math.PI;
        double pitch = Math.Atan2(way.Y, Math.Sqrt(way.X * way.X + way.Z * way.Z)) * 180 / Math.PI;
        LookBy(Math.IEEERemainder(yaw - YawDegrees, 360), pitch - PitchDegrees, lookConfig);
    }

    /// <summary>
    /// Advances aim zoom transitions strictly on world time. Calling with <paramref name="worldSeconds"/> &lt;= 0
    /// (for instance while the world waits or pauses) changes nothing.
    /// </summary>
    public void Advance(float worldSeconds)
    {
        if (worldSeconds <= 0f || !float.IsFinite(worldSeconds)) return;
        float target = Aiming ? 1f : 0f;
        if (AimProgress == target) return;
        if (tuning.AimTransitionSeconds <= 0f)
        {
            AimProgress = target;
            return;
        }
        float step = worldSeconds / tuning.AimTransitionSeconds;
        AimProgress = target > AimProgress
            ? MathF.Min(target, AimProgress + step)
            : MathF.Max(target, AimProgress - step);
    }

    /// <summary>Resolves current world and held-item lenses from Engine <see cref="FpsInput"/> FOV options and active aim state.</summary>
    public ViewLens Lens(FpsInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Lens(input.FieldOfView(tuning.WorldFovDegrees));
    }

    /// <summary>Resolves current world and held-item lenses from an explicit player world FOV in degrees.</summary>
    public ViewLens Lens(float playerWorldFovDegrees)
    {
        double baseWorld = WorldFovOverride is double ov && double.IsFinite(ov) && ov > 1d && ov < 179d
            ? ov
            : Math.Clamp(playerWorldFovDegrees, 1d, 179d);
        float aim = AimProgress;
        double aimScale = 1d - (1d - tuning.AimWorldScale) * aim;
        double worldFov = WorldFovOverride is not null || aim <= 0f || tuning.AimWorldScale >= 1f
            ? baseWorld
            : Narrowed(baseWorld, aimScale);

        double baseHand = HandFovOverride is float hov && float.IsFinite(hov) && hov >= 0f && hov < 179f
            ? hov
            : tuning.HandFovDegrees;
        double handFov = ResolveHandFov(baseWorld, baseHand, tuning.AimHandFovDegrees, aim);
        float turnScale = float.Lerp(1f, tuning.AimTurnScale, aim);
        return new ViewLens(worldFov, handFov, aim, turnScale);
    }

    /// <summary>Pure geometric framing facts at <paramref name="depth"/> metres from the eye for the current lenses.</summary>
    public ViewFraming Framing(FpsInput input, float depth, float aspectRatio = 16f / 9f) =>
        Lens(input).Framing(depth, aspectRatio);

    /// <summary>
    /// Computes the drawn camera pose by applying bounded, clearance-clamped visual motion to authoritative <paramref name="gaze"/>.
    /// When <paramref name="cameraMotion"/> is 0, returns <paramref name="gaze"/> with zero offset and zero roll.
    /// When <paramref name="worldHeld"/> is true, holds the previous step's offset so a waiting world never sways on host time.
    /// </summary>
    public CameraPose DrawnPose(
        in Gaze gaze,
        in ViewOffset offset,
        float cameraMotion,
        in ViewClearance clearance,
        bool worldHeld,
        out double rollDegrees) =>
        ComputeDrawnPose(in gaze, worldHeld ? lastVisualOffset : offset, cameraMotion, in clearance, out rollDegrees);

    /// <summary>
    /// Builds an Engine <see cref="CameraDescriptor"/> without consuming <see cref="CutPending"/> or mutating history
    /// (for initial <see cref="ICameraViewService.CreateCamera"/> or read-only inspection).
    /// </summary>
    public CameraDescriptor Describe(
        Vector3 eyes,
        FpsInput input,
        FlyingView? flying = null,
        in ViewOffset visualOffset = default,
        in ViewClearance clearance = default,
        bool worldHeld = false)
    {
        ArgumentNullException.ThrowIfNull(input);
        ViewLens lens = Lens(input);
        double far = FarPlaneOverride is double ov && double.IsFinite(ov) && ov > tuning.NearPlane ? ov : tuning.FarPlane;
        if (flying is { IsUp: true })
        {
            return new CameraDescriptor(
                flying.Pose,
                CameraBasisMode.Derived,
                default,
                new CameraProjection(CameraProjectionKind.Perspective, lens.WorldFovDegrees, 0, tuning.NearPlane, far),
                FullViewport,
                lens.HandFovDegrees);
        }
        Gaze gaze = GazeAt(eyes);
        CameraPose pose = DrawnPose(in gaze, in visualOffset, input.CameraMotion, in clearance, worldHeld, out double roll);
        bool rolled = Math.Abs(roll) > 1e-6;
        return new CameraDescriptor(
            pose,
            rolled ? CameraBasisMode.Explicit : CameraBasisMode.Derived,
            rolled ? RolledBasis(pose, roll) : default,
            new CameraProjection(CameraProjectionKind.Perspective, lens.WorldFovDegrees, 0, tuning.NearPlane, far),
            FullViewport,
            lens.HandFovDegrees);
    }

    /// <summary>
    /// Builds the next Engine <see cref="CameraSampleRequest"/> for <paramref name="camera"/>, consuming any pending explicit cut
    /// and emitting <c>Cut = 1</c> whenever entering or leaving <paramref name="flying"/> (the single path back to the ground).
    /// </summary>
    public CameraSampleRequest Sample(
        Camera camera,
        Vector3 eyes,
        FpsInput input,
        double worldSeconds,
        FlyingView? flying = null,
        in ViewOffset visualOffset = default,
        in ViewClearance clearance = default,
        bool worldHeld = false)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(input);

        bool flies = flying is { IsUp: true };
        if (!worldHeld && !flies) lastVisualOffset = visualOffset;

        ViewLens lens = Lens(input);
        double far = FarPlaneOverride is double ov && double.IsFinite(ov) && ov > tuning.NearPlane ? ov : tuning.FarPlane;

        CameraPose pose;
        double roll;
        if (flies)
        {
            pose = flying!.Pose;
            roll = 0d;
        }
        else
        {
            Gaze gaze = GazeAt(eyes);
            pose = ComputeDrawnPose(in gaze, worldHeld ? lastVisualOffset : visualOffset, input.CameraMotion, in clearance, out roll);
        }

        bool rolled = !flies && Math.Abs(roll) > 1e-6;
        CameraDescriptor descriptor = new(
            pose,
            rolled ? CameraBasisMode.Explicit : CameraBasisMode.Derived,
            rolled ? RolledBasis(pose, roll) : default,
            new CameraProjection(CameraProjectionKind.Perspective, lens.WorldFovDegrees, 0, tuning.NearPlane, far),
            FullViewport,
            lens.HandFovDegrees);

        byte cut = CutPending || flies != wasExternalView ? (byte)1 : (byte)0;
        CutPending = false;
        wasExternalView = flies;
        LastDrawnPose = pose;
        LastRollDegrees = roll;

        CameraSampleRequest request = new(
            camera,
            descriptor,
            worldSeconds,
            flies ? 0d : tuning.SampleDelaySeconds,
            flies ? CameraInterpolation.Latest : CameraInterpolation.Position,
            cut);
        LastSample = request;
        return request;
    }

    /// <summary>Unit forward vector for <paramref name="look"/> (yaw 0 faces -Z, +90° faces +X).</summary>
    public static Vector3 ForwardOf(LookState look)
    {
        (float sin, float cos) = MathF.SinCos(look.PitchRadians);
        return new Vector3(MathF.Sin(look.YawRadians) * cos, sin, -MathF.Cos(look.YawRadians) * cos);
    }

    /// <summary>Returns a vertical field of view in degrees whose tangent half-width is <paramref name="scale"/> times that of <paramref name="degrees"/>.</summary>
    public static double Narrowed(double degrees, double scale)
    {
        double half = Math.Tan(Math.Clamp(degrees, 1d, 179d) * Math.PI / 360d) * Math.Max(1e-4, scale);
        return Math.Clamp(2d * Math.Atan(half) * RadiansToDegrees, 1d, 179d);
    }

    /// <summary>Builds an explicit Engine <see cref="CameraBasis"/> rolled by <paramref name="rollDegrees"/> around the sight axis.</summary>
    public static CameraBasis RolledBasis(CameraPose pose, double rollDegrees)
    {
        (float sinYaw, float cosYaw) = MathF.SinCos((float)(pose.YawDegrees * DegreesToRadians));
        (float sinPitch, float cosPitch) = MathF.SinCos((float)(pose.PitchDegrees * DegreesToRadians));
        (float sinRoll, float cosRoll) = MathF.SinCos((float)(rollDegrees * DegreesToRadians));
        Vector3 forward = new(sinYaw * cosPitch, sinPitch, -cosYaw * cosPitch);
        Vector3 right = new(cosYaw, 0f, sinYaw);
        Vector3 up = Vector3.Cross(right, forward);
        return new CameraBasis(forward, right * cosRoll - up * sinRoll, up * cosRoll + right * sinRoll);
    }

    private void TurnBy(Vector2 radians, LookConfig lookConfig) =>
        Look = Rusty.Engine.Look.IntegrateClamped(new LookRequest(Look, radians,
            lookConfig with { HorizontalRadiansPerUnit = 1, VerticalRadiansPerUnit = 1, InvertVertical = false })).After;

    private CameraPose ComputeDrawnPose(
        in Gaze gaze,
        in ViewOffset active,
        float cameraMotion,
        in ViewClearance clearance,
        out double rollDegrees)
    {
        float scale = float.IsFinite(cameraMotion) ? Math.Clamp(cameraMotion, 0f, 1f) : 0f;
        if (scale <= 0f || active.IsZero)
        {
            rollDegrees = 0d;
            return new CameraPose(gaze.Eyes, PitchDegrees, YawDegrees);
        }

        Vector3 local = active.LocalPosition * scale;
        if (tuning.MaxVisualOffsetMetres <= 0f || !IsFinite(local))
        {
            local = Vector3.Zero;
        }
        else
        {
            float maxOffset = tuning.MaxVisualOffsetMetres;
            float lenSq = local.LengthSquared();
            if (lenSq > maxOffset * maxOffset)
                local *= maxOffset / MathF.Sqrt(lenSq);
        }

        Vector3 worldDelta = Vector3.Zero;
        if (local != Vector3.Zero)
        {
            Vector3 forward = gaze.Forward.LengthSquared() > 1e-8f ? Vector3.Normalize(gaze.Forward) : Forward;
            Vector3 right = new(MathF.Cos(Look.YawRadians), 0f, MathF.Sin(Look.YawRadians));
            Vector3 up = Vector3.Cross(right, forward);
            worldDelta = right * local.X + up * local.Y + forward * local.Z;

            // Shrink purely visual eye displacement so it never pushes the camera into a wall or low ceiling.
            if (clearance.Barriers is Barriers barriers && worldDelta.LengthSquared() > 1e-10f)
            {
                float want = worldDelta.Length();
                Vector3 dir = worldDelta / want;
                float margin = tuning.VisualClearanceMargin;
                float clear = barriers.Clear(Reaching.Look, gaze.Eyes, gaze.Eyes + dir * (want + margin), out SpatialHit hit);
                if (hit.Present)
                {
                    float allowed = hit.StartSolid ? 0f : MathF.Max(0f, clear - margin);
                    if (allowed < want) worldDelta = dir * allowed;
                }
            }

            // Never push the drawn eye across the water surface when above or submerged near it.
            if (clearance.WaterSurfaceY is float surfaceY && float.IsFinite(surfaceY))
            {
                float waterMargin = MathF.Min(tuning.VisualClearanceMargin, MaxWaterClearanceMargin);
                float eyeY = gaze.Eyes.Y;
                float drawnY = eyeY + worldDelta.Y;
                if (eyeY >= surfaceY)
                {
                    float floorY = MathF.Min(eyeY, surfaceY + waterMargin);
                    if (drawnY < floorY) drawnY = floorY;
                }
                else
                {
                    float ceilingY = MathF.Max(eyeY, surfaceY - waterMargin);
                    if (drawnY > ceilingY) drawnY = ceilingY;
                }
                worldDelta.Y = drawnY - eyeY;
            }
        }

        double maxAngle = tuning.MaxVisualAngleDegrees;
        double pitchOffset = maxAngle > 0d && float.IsFinite(active.PitchDegrees) ? active.PitchDegrees * scale : 0d;
        double yawOffset = maxAngle > 0d && float.IsFinite(active.YawDegrees) ? active.YawDegrees * scale : 0d;
        if (maxAngle > 0d)
        {
            double angleMag = double.Hypot(pitchOffset, yawOffset);
            if (angleMag > maxAngle)
            {
                double factor = maxAngle / angleMag;
                pitchOffset *= factor;
                yawOffset *= factor;
            }
        }
        double maxRoll = tuning.MaxVisualRollDegrees;
        rollDegrees = maxRoll > 0d && float.IsFinite(active.RollDegrees)
            ? Math.Clamp(active.RollDegrees * scale, -maxRoll, maxRoll)
            : 0d;

        double drawnPitch = Math.Clamp(PitchDegrees + pitchOffset, -MaxDrawnPitchDegrees, MaxDrawnPitchDegrees);
        double drawnYaw = YawDegrees + yawOffset;
        return new CameraPose(gaze.Eyes + worldDelta, drawnPitch, drawnYaw);
    }

    private static double ResolveHandFov(double baseWorldFov, double baseHandFov, double aimHandFov, float aim)
    {
        if (baseHandFov > 0d)
        {
            if (aim <= 0f || aimHandFov <= 0d) return baseHandFov;
            double scale = Math.Tan(aimHandFov * Math.PI / 360d) / Math.Tan(baseHandFov * Math.PI / 360d);
            return Narrowed(baseHandFov, 1d + (scale - 1d) * aim);
        }
        if (aim <= 0f) return 0d;
        double target = aimHandFov > 0d ? aimHandFov : baseWorldFov;
        double ratio = Math.Tan(target * Math.PI / 360d) / Math.Tan(baseWorldFov * Math.PI / 360d);
        return Narrowed(baseWorldFov, 1d + (ratio - 1d) * aim);
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
