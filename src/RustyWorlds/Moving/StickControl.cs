using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Pressing;

namespace RustyWorlds.Moving;

/// <summary>Who currently owns the player's sticks, pointer look and triggers.</summary>
public enum ControlFocus
{
    /// <summary>First-person play (including while the world waits or pauses: host-time look is allowed).</summary>
    World,

    /// <summary>An open screen or radial menu (Q / hold-E radial, pack, map, journal, talk, hotbar): world look and world movement are suppressed while the left stick drives the screen.</summary>
    Screen,

    /// <summary>An external camera view (such as <see cref="Flying.FlyingView"/> or a relief map camera): sticks and look steer that view rather than the player body.</summary>
    ExternalView,

    /// <summary>Control is suspended (typing console, loading screen, window focus loss, pause menu): both world movement and world look are suppressed.</summary>
    Suspended,
}

/// <summary>
/// Game-supplied rules for stick movement strength, stick fine aim, optional aiming assistance and post-deadzone re-arming
/// across focus changes. All dials default to "changes nothing" so existing games keep identical numbers until they opt in;
/// help with aiming (<see cref="AssistEnabled"/>) is off unless a game turns it on.
/// <para>
/// Engine <see cref="FpsInput"/> owns dead zones, device curves, look sensitivity, inversion and stick swap.
/// Nothing here touches mouse <see cref="FpsInputFrame.PointerDelta"/>.
/// </para>
/// </summary>
public sealed record StickTuning
{
    /// <summary>
    /// Exponent applied to post-deadzone stick movement magnitude in [0, 1].
    /// 1 preserves Engine linear radial strength (default); values &gt; 1 give finer slow-walk control at small deflections.
    /// Never applied to keyboard movement keys.
    /// </summary>
    public float MoveCurveExponent { get; init; } = 1f;

    /// <summary>
    /// Stick turning speed multiplier while fine aim is active (independent of aiming assistance), in (0, 1].
    /// Default 1 changes nothing; values such as 0.45 slow stick turning for precise aiming.
    /// Applied strictly to <see cref="FpsInputFrame.ControllerLookRadians"/> and never to mouse deltas.
    /// </summary>
    public float FineAimTurnScale { get; init; } = 1f;

    /// <summary>
    /// Optional movement strength multiplier while fine aim is active, in (0, 1]. Default 1 changes nothing.
    /// </summary>
    public float FineAimMoveScale { get; init; } = 1f;

    /// <summary>
    /// Optional low-deflection stick look scale in (0, 1]: tapers smoothly from this share near the dead zone up to 1
    /// at <see cref="FineLookThresholdRadiansPerSecond"/> without altering full-stick turn speed or mouse deltas.
    /// Default 1 leaves the Engine's stick look curve unchanged.
    /// </summary>
    public float FineLookScale { get; init; } = 1f;

    /// <summary>Stick angular rate (radians/second) at which <see cref="FineLookScale"/> reaches 1.0.</summary>
    public float FineLookThresholdRadiansPerSecond { get; init; } = .9f;

    /// <summary>
    /// Whether optional aiming help (<see cref="Handling.ViewHelp"/>) is enabled for stick aiming.
    /// Off by default: help with aiming is off unless a game turns it on.
    /// </summary>
    public bool AssistEnabled { get; init; }

    /// <summary>Whether <see cref="Handling.ViewHelp"/> may stay active during fine aim when <see cref="AssistEnabled"/> is true.</summary>
    public bool AssistWhileFineAiming { get; init; } = true;

    /// <summary>
    /// Post-deadzone stick magnitude threshold below which a stick held across a focus change counts as back near rest
    /// and re-arms, matching <see cref="HeldWay.AtRest"/> and <see cref="Commands.CommandRing.AtRest"/> (0.35).
    /// Measured after the Engine's dead zone so a worn stick with a small steady lean never locks forever.
    /// </summary>
    public float RestThreshold { get; init; } = .35f;

    internal StickTuning Validate()
    {
        if (!float.IsFinite(MoveCurveExponent) || MoveCurveExponent <= 0f) throw new ArgumentOutOfRangeException(nameof(MoveCurveExponent));
        if (!float.IsFinite(FineAimTurnScale) || FineAimTurnScale <= 0f || FineAimTurnScale > 1f) throw new ArgumentOutOfRangeException(nameof(FineAimTurnScale));
        if (!float.IsFinite(FineAimMoveScale) || FineAimMoveScale <= 0f || FineAimMoveScale > 1f) throw new ArgumentOutOfRangeException(nameof(FineAimMoveScale));
        if (!float.IsFinite(FineLookScale) || FineLookScale <= 0f || FineLookScale > 1f) throw new ArgumentOutOfRangeException(nameof(FineLookScale));
        if (!float.IsFinite(FineLookThresholdRadiansPerSecond) || FineLookThresholdRadiansPerSecond <= 0f) throw new ArgumentOutOfRangeException(nameof(FineLookThresholdRadiansPerSecond));
        if (!float.IsFinite(RestThreshold) || RestThreshold < 0f || RestThreshold >= 1f) throw new ArgumentOutOfRangeException(nameof(RestThreshold));
        return this;
    }
}

/// <summary>
/// One consumed slice of player input routed by <see cref="StickControl"/> according to <see cref="ControlFocus"/>,
/// independent per-stick latches, stick-only fine aim and mouse/stick separation.
/// </summary>
public readonly record struct StickFrame(
    FpsInputFrame Raw,
    ControlFocus Focus,
    Vector2 WorldMovement,
    Vector2 ScreenStick,
    Vector2 PointerDelta,
    Vector2 StickLookRadians,
    FpsInputFrame ExternalFrame,
    bool AssistAllowed,
    float IntervalConsumed,
    bool MoveLatched,
    bool LookLatched,
    bool FocusCleared)
{
    /// <summary>An <see cref="FpsInputFrame"/> carrying only the focus-permitted movement and mouse/stick look for the player body.</summary>
    public FpsInputFrame WorldFrame => Raw with
    {
        Movement = WorldMovement,
        PointerDelta = PointerDelta,
        ControllerLookRadians = StickLookRadians,
    };
}

/// <summary>
/// Shared controller-stick steering, fine-aim slowdown, optional assistance gating and focus ownership policy above Engine
/// <see cref="FpsInput"/>, <see cref="Presses"/> and <see cref="Handling.ViewHelp"/>. Adds no input buffer and duplicates no
/// Engine dead zone, curve, binding or look-option storage.
/// <para>
/// Guarantees:
/// <list type="bullet">
/// <item>Consumes elapsed host time at most once across split event slices within a single update (<see cref="BeginUpdate"/>).</item>
/// <item>Applies stick curves and fine-aim slowdown strictly to <see cref="FpsInputFrame.ControllerLookRadians"/> and stick movement, never to mouse <see cref="FpsInputFrame.PointerDelta"/>; mouse and stick in the same update both count by their own rules.</item>
/// <item>Suppresses world look and world movement on <see cref="ControlFocus.Screen"/> and <see cref="ControlFocus.Suspended"/>, allows host-time look during a world hold on <see cref="ControlFocus.World"/>, and releases held triggers/buffered attacks through <see cref="Presses.Lose"/>.</item>
/// <item>Latches each stick independently in both directions (<c>World &lt;-&gt; Screen</c>) using post-deadzone deflection so a pushed walking stick never auto-picks the top slice of a newly opened radial/screen, a pushed radial stick never ghost-walks on close, a worn stick leaning inside the Engine's dead zone unlocks cleanly, and the free stick works immediately.</item>
/// </list>
/// </para>
/// </summary>
public sealed class StickControl
{
    // Dot threshold (~60°) for deliberately redirecting a stick that stayed pushed when entering a screen/radial.
    private const float ScreenMoveRedirectDot = .5f;
    // Post-deadzone epsilon: any centered stick (or worn stick leaning inside the Engine's dead zone) reads 0.
    private const float EngineRestEpsilon = 1e-4f;

    private enum WorldLatch : byte { None, Latched, Returning }

    private StickTuning tuning;
    private float remainingInterval;

    // Last observed post-deadzone stick deflections (independent for left/move and right/look sticks).
    private Vector2 lastMoveStick;
    private float lastLookStickShare;

    // Independent per-stick focus-transition latches.
    private WorldLatch worldMoveLatch;
    private WorldLatch worldLookLatch;
    private bool screenMoveLatched;
    private Vector2 screenLatchedDirection;
    private string? focusOwner;

    public StickControl(StickTuning? tuning = null)
    {
        this.tuning = (tuning ?? new StickTuning()).Validate();
    }

    /// <summary>Current stick tuning. Games may update dials at runtime (for example toggling assistance or fine-aim strength).</summary>
    public StickTuning Tuning
    {
        get => tuning;
        set => tuning = (value ?? throw new ArgumentNullException(nameof(value))).Validate();
    }

    /// <summary>Who currently owns stick movement, look and triggers.</summary>
    public ControlFocus Focus { get; private set; } = ControlFocus.World;

    /// <summary>Whether the movement stick is waiting to return to rest (post-deadzone) after a focus change.</summary>
    public bool MoveStickLatched => Focus == ControlFocus.Screen ? screenMoveLatched : worldMoveLatch != WorldLatch.None;

    /// <summary>Whether the look stick is waiting to return to rest (post-deadzone) after returning to the world.</summary>
    public bool LookStickLatched => worldLookLatch != WorldLatch.None;

    /// <summary>
    /// Begins one host update with <paramref name="hostSeconds"/> elapsed so split event slices consume the stick
    /// interval at most once regardless of how many slices the update is split into.
    /// </summary>
    public void BeginUpdate(float hostSeconds)
    {
        remainingInterval = float.IsFinite(hostSeconds) && hostSeconds > 0f ? hostSeconds : 0f;
    }

    /// <summary>
    /// Transitions input ownership to <paramref name="next"/>, updating <paramref name="presses"/> (dropping held triggers,
    /// drawing attacks and buffered early presses on leaving <see cref="ControlFocus.World"/>) and latching whichever stick
    /// is currently pushed past <see cref="StickTuning.RestThreshold"/> (measured post-deadzone, independently per stick).
    /// </summary>
    public void SetFocus(ControlFocus next, FpsInput input, Presses? presses = null, string? ownerName = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        string? nextOwner = next == ControlFocus.World ? null : ownerName ?? DefaultOwnerName(next);
        if (next == Focus && (next != ControlFocus.Screen || string.Equals(nextOwner, focusOwner, StringComparison.Ordinal)))
            return;

        ControlFocus previous = Focus;
        Focus = next;
        focusOwner = nextOwner;

        if (next == ControlFocus.World)
        {
            // Latch ONLY whichever stick is still non-zero post-deadzone (including small held inputs);
            // a centered stick (or a worn stick leaning inside the Engine's dead zone) reads 0 and works at once.
            worldMoveLatch = lastMoveStick.Length() > EngineRestEpsilon ? WorldLatch.Latched : WorldLatch.None;
            worldLookLatch = lastLookStickShare > EngineRestEpsilon ? WorldLatch.Latched : WorldLatch.None;
            screenMoveLatched = false;
            screenLatchedDirection = Vector2.Zero;

            if (previous is ControlFocus.ExternalView or ControlFocus.Suspended)
            {
                input.Physical.Clear();
                input.Controls.DropAll();
                lastMoveStick = Vector2.Zero;
                lastLookStickShare = 0f;
                worldMoveLatch = WorldLatch.None;
                worldLookLatch = WorldLatch.None;
            }
            presses?.Regain();
            return;
        }

        // Leaving World for Screen, ExternalView or Suspended: held triggers, guards and buffered presses belong to nobody.
        presses?.Lose(ownerName ?? DefaultOwnerName(next));
        worldMoveLatch = WorldLatch.None;
        worldLookLatch = WorldLatch.None;

        if (next == ControlFocus.Screen)
        {
            // Way IN: a walking stick still pushed when opening the radial/pack/journal/talk must not pick the top item
            // until it comes back to rest or moves deliberately to another direction.
            float moveMag = lastMoveStick.Length();
            if (moveMag > EngineRestEpsilon && moveMag >= tuning.RestThreshold)
            {
                screenMoveLatched = true;
                screenLatchedDirection = lastMoveStick / moveMag;
            }
            else
            {
                screenMoveLatched = false;
                screenLatchedDirection = Vector2.Zero;
            }
        }
        else if (next == ControlFocus.Suspended)
        {
            screenMoveLatched = false;
            screenLatchedDirection = Vector2.Zero;
            lastMoveStick = Vector2.Zero;
            lastLookStickShare = 0f;
            input.Physical.Clear();
            input.Controls.DropAll();
        }
        else // ExternalView
        {
            screenMoveLatched = false;
            screenLatchedDirection = Vector2.Zero;
        }
    }

    /// <summary>Clears all stick latches and cached deflections (e.g. on scene restart or window Clear).</summary>
    public void Reset(FpsInput? input = null)
    {
        remainingInterval = 0f;
        lastMoveStick = Vector2.Zero;
        lastLookStickShare = 0f;
        worldMoveLatch = WorldLatch.None;
        worldLookLatch = WorldLatch.None;
        screenMoveLatched = false;
        screenLatchedDirection = Vector2.Zero;
        focusOwner = null;
        input?.Physical.Clear();
    }

    /// <summary>
    /// Consumes one event slice from Engine <see cref="FpsInput"/>, applying the host update's elapsed time at most once
    /// when <paramref name="consumeInterval"/> is true, updating post-deadzone stick latches independently per stick, and
    /// applying stick-only movement strength and fine-aim slowdown without ever altering mouse <see cref="FpsInputFrame.PointerDelta"/>.
    /// </summary>
    public StickFrame Consume(
        FpsInput input,
        ReadOnlySpan<ProductInputEvent> events,
        bool consumeInterval,
        bool fineAim = false,
        bool worldHeld = false)
    {
        ArgumentNullException.ThrowIfNull(input);

        float dt = consumeInterval ? TakeInterval() : 0f;
        bool focusCleared = HasClear(events);
        FpsInputFrame raw = input.Consume(events, dt);

        if (focusCleared)
        {
            lastMoveStick = Vector2.Zero;
            lastLookStickShare = 0f;
            worldMoveLatch = WorldLatch.None;
            worldLookLatch = WorldLatch.None;
            screenMoveLatched = false;
            screenLatchedDirection = Vector2.Zero;
        }

        // Read post-deadzone stick outputs directly from Engine FpsInput so worn sticks inside the dead zone read 0.
        Vector2 keyMove = KeyboardMovement(input);
        bool hasKeyMove = keyMove != Vector2.Zero;
        Vector2 postDeadzoneMoveStick = hasKeyMove ? Vector2.Zero : raw.Movement;
        if (!hasKeyMove) lastMoveStick = postDeadzoneMoveStick;

        float lookShare = ReadLookStickShare(input, in raw, dt);
        lastLookStickShare = lookShare;

        // Release independent latches cleanly: returning spring-back samples stay suppressed until Engine rest (<= epsilon)
        // or a fresh intentional push back out past RestThreshold (and RestThreshold == 0 unlocks cleanly at Engine rest).
        float moveMag = lastMoveStick.Length();
        UpdateWorldLatch(ref worldMoveLatch, moveMag, tuning.RestThreshold);
        UpdateWorldLatch(ref worldLookLatch, lookShare, tuning.RestThreshold);
        if (screenMoveLatched)
        {
            if (moveMag <= EngineRestEpsilon || (tuning.RestThreshold > EngineRestEpsilon && moveMag < tuning.RestThreshold))
            {
                screenMoveLatched = false;
                screenLatchedDirection = Vector2.Zero;
            }
            else
            {
                Vector2 dir = lastMoveStick / moveMag;
                if (Vector2.Dot(dir, screenLatchedDirection) < ScreenMoveRedirectDot)
                {
                    screenMoveLatched = false;
                    screenLatchedDirection = Vector2.Zero;
                }
            }
        }

        // Screen navigation stick: suppressed while screenMoveLatched so opening radial/pack mid-walk never auto-selects top.
        Vector2 screenStick = Focus == ControlFocus.Suspended
            ? Vector2.Zero
            : Focus == ControlFocus.Screen && screenMoveLatched
                ? Vector2.Zero
                : raw.Movement;

        if (Focus == ControlFocus.ExternalView)
        {
            return new StickFrame(
                raw,
                Focus,
                WorldMovement: Vector2.Zero,
                ScreenStick: Vector2.Zero,
                PointerDelta: Vector2.Zero,
                StickLookRadians: Vector2.Zero,
                ExternalFrame: raw,
                AssistAllowed: false,
                IntervalConsumed: dt,
                MoveLatched: false,
                LookLatched: false,
                FocusCleared: focusCleared);
        }

        if (Focus != ControlFocus.World)
        {
            return new StickFrame(
                raw,
                Focus,
                WorldMovement: Vector2.Zero,
                ScreenStick: screenStick,
                PointerDelta: Vector2.Zero,
                StickLookRadians: Vector2.Zero,
                ExternalFrame: default,
                AssistAllowed: false,
                IntervalConsumed: dt,
                MoveLatched: screenMoveLatched,
                LookLatched: false,
                FocusCleared: focusCleared);
        }

        bool moveBlocked = worldMoveLatch != WorldLatch.None;
        bool lookBlocked = worldLookLatch != WorldLatch.None;

        // World focus: keyboard movement is never blocked by a latched controller stick; stick movement obeys latch + curve.
        Vector2 worldMove;
        if (hasKeyMove)
        {
            worldMove = keyMove;
        }
        else if (moveBlocked)
        {
            worldMove = Vector2.Zero;
        }
        else
        {
            worldMove = ShapeStickMove(raw.Movement);
        }
        if (fineAim && tuning.FineAimMoveScale < 1f && worldMove != Vector2.Zero)
            worldMove *= tuning.FineAimMoveScale;

        // Mouse delta is NEVER modified by stick curves, stick fine-aim slowdown or stick latches.
        Vector2 pointerDelta = raw.PointerDelta;

        // Stick look is independently latched and shaped strictly for sticks.
        Vector2 stickLook = lookBlocked
            ? Vector2.Zero
            : ShapeStickLook(raw.ControllerLookRadians, dt, fineAim);

        bool movingOrTurning = worldMove != Vector2.Zero || stickLook != Vector2.Zero;
        bool onController = input.Controls?.OnController ?? (lastMoveStick != Vector2.Zero || lastLookStickShare > 0f);
        bool assistAllowed = !worldHeld
            && tuning.AssistEnabled
            && (!fineAim || tuning.AssistWhileFineAiming)
            && onController
            && movingOrTurning;

        return new StickFrame(
            raw,
            Focus,
            worldMove,
            screenStick,
            pointerDelta,
            stickLook,
            ExternalFrame: default,
            assistAllowed,
            dt,
            moveBlocked,
            lookBlocked,
            focusCleared);
    }

    private static void UpdateWorldLatch(ref WorldLatch state, float mag, float restThreshold)
    {
        if (state == WorldLatch.None) return;
        if (mag <= EngineRestEpsilon)
        {
            state = WorldLatch.None;
            return;
        }
        if (state == WorldLatch.Latched)
        {
            if (restThreshold > EngineRestEpsilon && mag < restThreshold)
                state = WorldLatch.Returning;
            return;
        }
        // Returning: suppress intermediate release samples below restThreshold until Engine rest or a fresh intentional push.
        if (restThreshold > EngineRestEpsilon && mag >= restThreshold)
            state = WorldLatch.None;
    }

    private float TakeInterval()
    {
        float dt = remainingInterval;
        remainingInterval = 0f;
        return dt;
    }

    private Vector2 ShapeStickMove(Vector2 stick)
    {
        float len = stick.Length();
        if (len <= 0f) return Vector2.Zero;
        float clamped = MathF.Min(len, 1f);
        if (tuning.MoveCurveExponent == 1f)
            return len > 1f ? stick * (1f / len) : stick;
        float shaped = MathF.Pow(clamped, tuning.MoveCurveExponent);
        return stick * (shaped / len);
    }

    private Vector2 ShapeStickLook(Vector2 radians, float dt, bool fineAim)
    {
        if (radians == Vector2.Zero) return Vector2.Zero;
        Vector2 result = radians;
        if (tuning.FineLookScale < 1f && dt > 0f)
        {
            float rate = result.Length() / dt;
            float t = Math.Clamp(rate / tuning.FineLookThresholdRadiansPerSecond, 0f, 1f);
            t = t * t * (3f - 2f * t);
            result *= float.Lerp(tuning.FineLookScale, 1f, t);
        }
        if (fineAim && tuning.FineAimTurnScale < 1f)
            result *= tuning.FineAimTurnScale;
        return result;
    }

    private static float ReadLookStickShare(FpsInput input, in FpsInputFrame raw, float dt)
    {
        float maxRate = MathF.Max(input.Config.ControllerHorizontalRadiansPerSecond, input.Config.ControllerVerticalRadiansPerSecond);
        if (maxRate <= 1e-6f) return 0f;
        Vector2 lookRate = dt > 0f
            ? raw.ControllerLookRadians / dt
            : input.Read(1f).ControllerLookRadians;
        return Math.Clamp(lookRate.Length() / maxRate, 0f, 1f);
    }

    private static Vector2 KeyboardMovement(FpsInput input)
    {
        if (input.Controls is not PlayerControls c)
        {
            FpsInputBindings b = input.Config.Bindings;
            float px = (input.Physical.Held(b.RightKey) ? 1f : 0f) - (input.Physical.Held(b.LeftKey) ? 1f : 0f);
            float py = (input.Physical.Held(b.ForwardKey) ? 1f : 0f) - (input.Physical.Held(b.BackwardKey) ? 1f : 0f);
            if (px == 0f && py == 0f) return Vector2.Zero;
            Vector2 pv = new(px, py);
            return pv.LengthSquared() > 1f ? Vector2.Normalize(pv) : pv;
        }
        float x = (input.Right is InputAction r && c.Held(r) ? 1f : 0f) - (input.Left is InputAction l && c.Held(l) ? 1f : 0f);
        float y = (input.Forward is InputAction f && c.Held(f) ? 1f : 0f) - (input.Back is InputAction bk && c.Held(bk) ? 1f : 0f);
        if (x == 0f && y == 0f) return Vector2.Zero;
        Vector2 v = new(x, y);
        return v.LengthSquared() > 1f ? Vector2.Normalize(v) : v;
    }

    private static bool HasClear(ReadOnlySpan<ProductInputEvent> events)
    {
        for (int i = 0; i < events.Length; i++)
            if (events[i].Kind == InputEventKind.Clear) return true;
        return false;
    }

    private static string DefaultOwnerName(ControlFocus focus) => focus switch
    {
        ControlFocus.Screen => "an open screen",
        ControlFocus.ExternalView => "the flying view",
        _ => "another window",
    };
}
