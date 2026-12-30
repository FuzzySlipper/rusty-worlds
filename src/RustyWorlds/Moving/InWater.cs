using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace RustyWorlds.Moving;

/// <summary>Where a body stands with respect to water.</summary>
public enum WaterState
{
    /// <summary>No water at the feet or airways.</summary>
    Dry,

    /// <summary>Water is at the feet, shallow enough to walk on foot rather than swim.</summary>
    Wading,

    /// <summary>Deep enough to float and swim with airways above the surface.</summary>
    Swimming,

    /// <summary>Airways are beneath the water surface (whether diving in deep water or crouching under shallow water).</summary>
    Submerged,
}

/// <summary>
/// What the game knows about water at a body's column for one step.
/// Calm <see cref="Surface"/> and <see cref="Bed"/> decide wading vs swimming so passing waves never jitter someone
/// off their feet; <see cref="WaveSurface"/> (when given) drives the live float surface and airway boundary.
/// </summary>
public readonly record struct WaterFact
{
    /// <summary>Dry ground with no water present.</summary>
    public static WaterFact Dry => default;

    /// <summary>Whether water exists at this column.</summary>
    public bool Present { get; init; }

    /// <summary>Calm rest water surface height in scene metres.</summary>
    public float Surface { get; init; }

    /// <summary>Solid bed height beneath the water in scene metres.</summary>
    public float Bed { get; init; }

    /// <summary>Optional live wave or orbital surface height in scene metres; defaults to <see cref="Surface"/>.</summary>
    public float? WaveSurface { get; init; }

    /// <summary>Water flow velocity in metres a second (river current and/or orbital wave carry).</summary>
    public Vector3 Current { get; init; }

    /// <summary>True when the body stands on ice over the water rather than in the water below it.</summary>
    public bool OnIce { get; init; }

    /// <summary>True when the body lies under the water's bed (such as in a cave beneath a river or lake).</summary>
    public bool UnderBed { get; init; }

    /// <summary>True when the body is stepping out onto a bank or climbing out of water this step.</summary>
    public bool LeavesWater { get; init; }

    /// <summary>Half-width of the Engine swimming volume around the body, in metres. Zero uses 2 m.</summary>
    public float Extent { get; init; }

    /// <summary>How far below <see cref="Bed"/> the Engine swimming volume reaches, in metres. Zero uses 2 m.</summary>
    public float BelowBed { get; init; }

    /// <summary>Optional depth below the player's feet for unbounded deep water (overrides <see cref="BelowBed"/> when set).</summary>
    public float? BelowFeet { get; init; }

    /// <summary>Calm water depth at this column, in metres.</summary>
    public float Depth => Present ? MathF.Max(0f, Surface - Bed) : 0f;

    /// <summary>Live water surface height used for floating and airway checks.</summary>
    public float LiveSurface => WaveSurface ?? Surface;

    public static WaterFact Still(float surface, float bed, float extent = 2f) => new()
    {
        Present = true,
        Surface = surface,
        Bed = bed,
        Extent = extent,
    };

    public static WaterFact Flowing(float surface, float bed, Vector3 current, float extent = 2f) => new()
    {
        Present = true,
        Surface = surface,
        Bed = bed,
        Current = current,
        Extent = extent,
    };
}

/// <summary>Game-supplied swimming, buoyancy, current-ramp and airway-boundary tuning.</summary>
public sealed record SwimTuning
{
    /// <summary>Calm water depth above which walking becomes swimming, in metres.</summary>
    public float WadeDepth { get; init; } = 1.2f;

    /// <summary>Base swimming speed in still water, in metres a second.</summary>
    public float Speed { get; init; } = 2.6f;

    /// <summary>Optional swimming stroke speed once a current takes full hold (m/s). Null keeps <see cref="Speed"/>.</summary>
    public float? StrokeInCurrent { get; init; }

    /// <summary>Swimming acceleration handed to the Engine controller, in m/s².</summary>
    public float Acceleration { get; init; } = 9f;

    /// <summary>Water drag handed to the Engine controller.</summary>
    public float Drag { get; init; } = 2.5f;

    /// <summary>Gravity scale in water handed to the Engine controller.</summary>
    public float GravityScale { get; init; } = 1f;

    /// <summary>Buoyancy when floating or swimming level (defaults to 1 / 0.8 = 1.25 so the head floats above the surface).</summary>
    public float Buoyancy { get; init; } = 1.25f;

    /// <summary>Buoyancy while actively diving (<c>verticalIntent &lt; 0</c>), allowing the body to stroke downward under an obstacle.</summary>
    public float DiveBuoyancy { get; init; } = .4f;

    /// <summary>Optional buoyancy while actively rising (<c>verticalIntent &gt; 0</c>); null uses <see cref="Buoyancy"/>.</summary>
    public float? RiseBuoyancy { get; init; }

    /// <summary>Grace time after entering moving water before the current ramps to full strength, in seconds. Zero applies full current at once.</summary>
    public float CurrentGraceSeconds { get; init; } = 1f;

    /// <summary>Share of the current applied during <see cref="CurrentGraceSeconds"/> (0 to 1).</summary>
    public float CurrentGraceShare { get; init; } = .2f;

    /// <summary>Seconds after grace over which the current ramps smoothly from <see cref="CurrentGraceShare"/> to 1. Zero applies full current immediately after grace.</summary>
    public float CurrentRampSeconds { get; init; } = 2.5f;

    /// <summary>How many times faster current exposure drains outside moving water than it builds inside it.</summary>
    public float CurrentRecoverRate { get; init; } = 2f;

    /// <summary>Current speeds at or below this threshold (m/s) count as still water.</summary>
    public float StillWaterSpeed { get; init; } = .05f;

    /// <summary>Feet this high above calm <see cref="WaterFact.Surface"/> are above the water (such as on a bridge), in metres.</summary>
    public float MaxAboveSurface { get; init; } = 4f;

    /// <summary>Mouth/airway distance below the top of the capsule, in metres. Independent of eye height.</summary>
    public float AirwayBelowTop { get; init; } = .22f;

    /// <summary>
    /// Hysteresis band on both sides of the live surface for airway submersion, in metres:
    /// airways go under at <c>surface - AirwaySlack</c> and clear again at <c>surface + AirwaySlack</c> so air never flickers at the surface.
    /// </summary>
    public float AirwaySlack { get; init; } = .06f;

    /// <summary>Minimum depth below calm <see cref="WaterFact.Surface"/> to count as wading, in metres.</summary>
    public float WadingMargin { get; init; } = .01f;

    internal SwimTuning Validate()
    {
        if (!float.IsFinite(WadeDepth) || WadeDepth < 0f) throw new ArgumentOutOfRangeException(nameof(WadeDepth));
        if (!float.IsFinite(Speed) || Speed < 0f) throw new ArgumentOutOfRangeException(nameof(Speed));
        if (StrokeInCurrent is float s && (!float.IsFinite(s) || s < 0f)) throw new ArgumentOutOfRangeException(nameof(StrokeInCurrent));
        if (!float.IsFinite(Acceleration) || Acceleration < 0f) throw new ArgumentOutOfRangeException(nameof(Acceleration));
        if (!float.IsFinite(Drag) || Drag < 0f) throw new ArgumentOutOfRangeException(nameof(Drag));
        if (!float.IsFinite(GravityScale) || GravityScale < 0f) throw new ArgumentOutOfRangeException(nameof(GravityScale));
        if (!float.IsFinite(Buoyancy) || Buoyancy < 0f) throw new ArgumentOutOfRangeException(nameof(Buoyancy));
        if (!float.IsFinite(DiveBuoyancy) || DiveBuoyancy < 0f) throw new ArgumentOutOfRangeException(nameof(DiveBuoyancy));
        if (RiseBuoyancy is float rb && (!float.IsFinite(rb) || rb < 0f)) throw new ArgumentOutOfRangeException(nameof(RiseBuoyancy));
        if (!float.IsFinite(CurrentGraceSeconds) || CurrentGraceSeconds < 0f) throw new ArgumentOutOfRangeException(nameof(CurrentGraceSeconds));
        if (!float.IsFinite(CurrentGraceShare) || CurrentGraceShare < 0f || CurrentGraceShare > 1f) throw new ArgumentOutOfRangeException(nameof(CurrentGraceShare));
        if (!float.IsFinite(CurrentRampSeconds) || CurrentRampSeconds < 0f) throw new ArgumentOutOfRangeException(nameof(CurrentRampSeconds));
        if (!float.IsFinite(CurrentRecoverRate) || CurrentRecoverRate < 0f) throw new ArgumentOutOfRangeException(nameof(CurrentRecoverRate));
        if (!float.IsFinite(StillWaterSpeed) || StillWaterSpeed < 0f) throw new ArgumentOutOfRangeException(nameof(StillWaterSpeed));
        if (!float.IsFinite(MaxAboveSurface) || MaxAboveSurface < 0f) throw new ArgumentOutOfRangeException(nameof(MaxAboveSurface));
        if (!float.IsFinite(AirwayBelowTop) || AirwayBelowTop < 0f) throw new ArgumentOutOfRangeException(nameof(AirwayBelowTop));
        if (!float.IsFinite(AirwaySlack) || AirwaySlack < 0f) throw new ArgumentOutOfRangeException(nameof(AirwaySlack));
        if (!float.IsFinite(WadingMargin) || WadingMargin < 0f) throw new ArgumentOutOfRangeException(nameof(WadingMargin));
        return this;
    }
}

/// <summary>Optional game-supplied dynamic overrides for swimming ability and stroke strength without allocating per step.</summary>
public interface ISwimRules
{
    /// <summary>Whether the body may enter swimming in this water (return false for water-walking spells).</summary>
    bool CanSwim(in WaterFact water) => true;

    /// <summary>Optional stroke speed in a full current (m/s), such as from character strength or swimming skill.</summary>
    float? StrokeInCurrent(in WaterFact water) => null;

    /// <summary>Optional still-water swim speed override (m/s).</summary>
    float? SwimSpeed(in WaterFact water) => null;
}

/// <summary>
/// What <see cref="InWater.Prepare"/> tells a game to hand to <see cref="OnFoot.Prepare"/> and the Engine's
/// <c>ProposeCharacterStep</c>: the swimming movement request, the current applied once, and the pre-step motion with
/// a clean carry handoff when stepping out of moving water onto a bank.
/// </summary>
public readonly record struct SwimPlan
{
    public WaterState State { get; init; }
    public bool Swimming { get; init; }
    public bool Wading { get; init; }
    public float WaterDepth { get; init; }

    /// <summary>The Engine swimming movement request (default when dry or wading).</summary>
    public CharacterMovementRequest Movement { get; init; }

    /// <summary>Water current velocity to pass once as <c>ExternalVelocity</c> while swimming (zero when not swimming).</summary>
    public Vector3 Carries { get; init; }

    /// <summary>
    /// Pre-step Engine motion to pass to <see cref="OnFoot.Prepare"/> and <c>ProposeCharacterStep</c>.
    /// When leaving swimming for a bank or air, transfers the last water carry once into controlled velocity and clears external velocity.
    /// </summary>
    public CharacterMotion Motion { get; init; }

    public float CurrentExposure { get; init; }
    public float CurrentShare { get; init; }
    public bool ExitedSwimming { get; init; }

    internal bool InWater { get; init; }
    internal float LiveSurface { get; init; }
    internal float AirwayBelowTop { get; init; }
    internal float AirwaySlack { get; init; }
}

/// <summary>Authoritative water, swimming and airway facts settled from one Engine <see cref="CharacterStepReceipt"/>.</summary>
public readonly record struct SwimStep
{
    public WaterState State { get; init; }
    public bool FeetWet { get; init; }
    public bool Wading { get; init; }
    public bool Swimming { get; init; }
    public bool AirwaysSubmerged { get; init; }
    public float WaterDepth { get; init; }
    public float Immersion { get; init; }
    public float AirwayY { get; init; }
    public float WaterSurfaceY { get; init; }
    public float CurrentExposure { get; init; }
    public float CurrentShare { get; init; }
    public Vector3 CurrentApplied { get; init; }
}

/// <summary>Plain saveable state of <see cref="InWater"/> so pausing, saving, reloading or loading ground never resets exposure, swim mode or airways.</summary>
public readonly record struct WaterSaveState(WaterState State, float CurrentExposure, bool AirwaysSubmerged, bool Swimming = false);

/// <summary>
/// Shared wading, floating, swimming, diving and river-current policy above the Engine's character controller.
/// Never wraps <c>ISpatialService.ProposeCharacterStep</c>: <see cref="Prepare"/> builds the Engine's
/// <see cref="CharacterMovementRequest"/> and single-application current carry, and <see cref="Settle"/> resolves
/// the authoritative <see cref="WaterState"/> and hysteresis-stabilised airway boundary from the Engine's receipt.
/// <para>Dry steps take a zero-allocation fast path that leaves <see cref="CharacterMotion"/> untouched.</para>
/// </summary>
public sealed class InWater
{
    private readonly SwimTuning tuning;
    private readonly ISwimRules? rules;

    private WaterState state = WaterState.Dry;
    private bool wasSwimming;
    private bool airwaysSubmerged;
    private float currentExposure;
    private float currentShare;
    private Vector3 lastCurrent;

    public InWater(SwimTuning? tuning = null, ISwimRules? rules = null)
    {
        this.tuning = (tuning ?? new SwimTuning()).Validate();
        this.rules = rules;
    }

    public SwimTuning Tuning => tuning;
    public WaterState State => state;
    public bool Swimming => wasSwimming;
    public bool Wading => state == WaterState.Wading;
    public bool AirwaysSubmerged => airwaysSubmerged;
    public float CurrentExposure => currentExposure;
    public float CurrentShare => currentShare;
    public Vector3 LastCurrent => lastCurrent;

    /// <summary>Share of the current bearing on a swimmer after <paramref name="exposure"/> seconds in moving water.</summary>
    public static float ShareAt(float exposure, SwimTuning tuning)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        if (tuning.CurrentGraceSeconds <= 0f && tuning.CurrentRampSeconds <= 0f) return 1f;
        if (exposure <= tuning.CurrentGraceSeconds) return tuning.CurrentGraceShare;
        if (tuning.CurrentRampSeconds <= 0f) return 1f;
        float t = Math.Clamp((exposure - tuning.CurrentGraceSeconds) / tuning.CurrentRampSeconds, 0f, 1f);
        float smooth = t * t * (3f - 2f * t);
        return tuning.CurrentGraceShare + (1f - tuning.CurrentGraceShare) * smooth;
    }

    /// <summary>Sets the body at rest in this water state after placement, teleport or crossing.</summary>
    public void Place(WaterState initial = WaterState.Dry, bool submerged = false)
    {
        state = submerged ? WaterState.Submerged : initial;
        wasSwimming = initial is WaterState.Swimming or WaterState.Submerged;
        airwaysSubmerged = submerged || initial == WaterState.Submerged;
        currentExposure = 0f;
        currentShare = 0f;
        lastCurrent = Vector3.Zero;
    }

    /// <summary>The scene origin moved. Exposure and water state stay unchanged.</summary>
    public void MoveOrigin(Vector3 by) { }

    /// <summary>Reads the saveable water state (state, current exposure, airway submersion, and physical swim mode).</summary>
    public WaterSaveState Read() => new(state, currentExposure, airwaysSubmerged, wasSwimming);

    /// <summary>Restores saved water state without restarting current exposure, turning submerged waders into swimmers, or clearing submerged airways.</summary>
    public void Restore(in WaterSaveState saved)
    {
        if (!float.IsFinite(saved.CurrentExposure) || saved.CurrentExposure < 0f)
            throw new ArgumentOutOfRangeException(nameof(saved), saved.CurrentExposure, "Current exposure must be finite and non-negative.");
        state = saved.State;
        wasSwimming = saved.Swimming || saved.State == WaterState.Swimming;
        airwaysSubmerged = saved.AirwaysSubmerged || saved.State == WaterState.Submerged;
        currentExposure = saved.CurrentExposure;
        currentShare = currentExposure > 0f ? ShareAt(currentExposure, tuning) : 0f;
        lastCurrent = Vector3.Zero;
    }

    /// <summary>
    /// Prepares the swimming movement request, current carry, and swim-exit motion transition for one step.
    /// Dry steps leave <paramref name="motionBefore"/> untouched unless the body is stepping out of swimming this step.
    /// </summary>
    public SwimPlan Prepare(
        in WaterFact water,
        Vector3 feet,
        BodySize body,
        float verticalIntent,
        float seconds,
        in CharacterMotion motionBefore)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f)
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Step seconds must be finite and positive.");
        if (!float.IsFinite(verticalIntent))
            throw new ArgumentOutOfRangeException(nameof(verticalIntent), verticalIntent, "Vertical intent must be finite.");

        bool inValidWater = water.Present && !water.OnIce && !water.UnderBed && feet.Y < water.Surface + tuning.MaxAboveSurface;
        if (!inValidWater)
            return LeaveOrDry(motionBefore, seconds);

        float calmDepth = MathF.Max(0f, water.Surface - water.Bed);
        float liveSurface = water.LiveSurface;
        bool canSwim = rules is null || rules.CanSwim(water);
        bool deepEnough = calmDepth > tuning.WadeDepth;
        bool feetBelowSurface = feet.Y < MathF.Max(liveSurface, water.Surface);
        bool swimming = canSwim && deepEnough && feetBelowSurface && !water.LeavesWater;

        if (!swimming)
        {
            bool wading = feet.Y < water.Surface - tuning.WadingMargin;
            CharacterMotion adjusted = motionBefore;
            bool exited = false;
            if (wasSwimming)
            {
                adjusted = ExitMovingWater(motionBefore);
                exited = true;
            }
            DrainExposure(seconds);
            wasSwimming = false;
            WaterState pending = airwaysSubmerged && wading ? WaterState.Submerged : wading ? WaterState.Wading : WaterState.Dry;
            return new SwimPlan
            {
                State = pending,
                Swimming = false,
                Wading = wading,
                WaterDepth = wading ? calmDepth : 0f,
                Movement = default,
                Carries = Vector3.Zero,
                Motion = adjusted,
                CurrentExposure = currentExposure,
                CurrentShare = 0f,
                ExitedSwimming = exited,
                InWater = wading,
                LiveSurface = liveSurface,
                AirwayBelowTop = tuning.AirwayBelowTop,
                AirwaySlack = tuning.AirwaySlack,
            };
        }

        // Swimming: ramp current exposure (or apply immediately if grace/ramp are zero), apply current once.
        float stillSq = tuning.StillWaterSpeed * tuning.StillWaterSpeed;
        bool flowing = water.Current.LengthSquared() > stillSq;
        Vector3 carries;
        if (flowing)
        {
            currentExposure += seconds;
            currentShare = ShareAt(currentExposure, tuning);
            lastCurrent = water.Current;
            carries = water.Current * currentShare;
        }
        else
        {
            DrainExposure(seconds);
            carries = Vector3.Zero;
        }

        float baseSpeed = rules?.SwimSpeed(water) ?? tuning.Speed;
        float speed = baseSpeed;
        if (flowing && (rules?.StrokeInCurrent(water) ?? tuning.StrokeInCurrent) is float stroke)
        {
            float capped = MathF.Min(baseSpeed, MathF.Max(0f, stroke));
            speed = baseSpeed + (capped - baseSpeed) * currentShare;
        }

        float clampedVertical = Math.Clamp(verticalIntent, -1f, 1f);
        float buoyancy = clampedVertical < 0f
            ? tuning.DiveBuoyancy
            : clampedVertical > 0f && tuning.RiseBuoyancy is float rise ? rise : tuning.Buoyancy;
        float extent = water.Extent > 0f ? water.Extent : 2f;
        float bottom = water.BelowFeet is float belowFeet
            ? feet.Y - belowFeet
            : water.Bed - (water.BelowBed > 0f ? water.BelowBed : 2f);

        CharacterMovementRequest movement = new(
            CharacterMovementMode.Swimming,
            clampedVertical,
            speed,
            tuning.Acceleration,
            tuning.Drag,
            new Vector3(feet.X - extent, bottom, feet.Z - extent),
            new Vector3(feet.X + extent, liveSurface, feet.Z + extent),
            tuning.GravityScale,
            buoyancy,
            0f);

        wasSwimming = true;
        return new SwimPlan
        {
            State = airwaysSubmerged ? WaterState.Submerged : WaterState.Swimming,
            Swimming = true,
            Wading = false,
            WaterDepth = calmDepth,
            Movement = movement,
            Carries = carries,
            Motion = motionBefore,
            CurrentExposure = currentExposure,
            CurrentShare = currentShare,
            ExitedSwimming = false,
            InWater = true,
            LiveSurface = liveSurface,
            AirwayBelowTop = tuning.AirwayBelowTop,
            AirwaySlack = tuning.AirwaySlack,
        };
    }

    /// <summary>
    /// Resolves authoritative water state and hysteresis-stabilised airway submersion from the Engine's
    /// <see cref="CharacterStepReceipt"/>. Never changes state while colliders are pending (do not call during pending steps).
    /// </summary>
    public SwimStep Settle(in SwimPlan plan, in CharacterStepReceipt receipt, BodySize body)
    {
        Vector3 feet = receipt.Transform.Translation - Vector3.UnitY * (body.Height * .5f);
        float airwayY = feet.Y + MathF.Max(0f, body.Height - plan.AirwayBelowTop);

        if (!plan.InWater)
        {
            airwaysSubmerged = false;
            wasSwimming = false;
            state = WaterState.Dry;
            return new SwimStep
            {
                State = WaterState.Dry,
                FeetWet = false,
                Wading = false,
                Swimming = false,
                AirwaysSubmerged = false,
                WaterDepth = 0f,
                Immersion = 0f,
                AirwayY = airwayY,
                WaterSurfaceY = float.NaN,
                CurrentExposure = currentExposure,
                CurrentShare = 0f,
                CurrentApplied = Vector3.Zero,
            };
        }

        // Two-sided airway boundary around the live surface so bobbing at the surface never flickers breath.
        float surface = plan.LiveSurface;
        if (!airwaysSubmerged)
            airwaysSubmerged = airwayY < surface - plan.AirwaySlack;
        else
            airwaysSubmerged = airwayY <= surface + plan.AirwaySlack;

        bool swimming = plan.Swimming && receipt.Movement.Mode == CharacterMovementMode.Swimming;
        wasSwimming = swimming;
        bool wading = !swimming && plan.Wading;
        state = airwaysSubmerged
            ? WaterState.Submerged
            : swimming ? WaterState.Swimming : wading ? WaterState.Wading : WaterState.Dry;

        return new SwimStep
        {
            State = state,
            FeetWet = swimming || wading || airwaysSubmerged,
            Wading = wading,
            Swimming = swimming,
            AirwaysSubmerged = airwaysSubmerged,
            WaterDepth = plan.WaterDepth,
            Immersion = receipt.Movement.Immersion,
            AirwayY = airwayY,
            WaterSurfaceY = surface,
            CurrentExposure = currentExposure,
            CurrentShare = plan.CurrentShare,
            CurrentApplied = plan.Carries,
        };
    }

    private SwimPlan LeaveOrDry(in CharacterMotion motionBefore, float seconds)
    {
        CharacterMotion adjusted = motionBefore;
        bool exited = false;
        if (wasSwimming)
        {
            adjusted = ExitMovingWater(motionBefore);
            exited = true;
            wasSwimming = false;
        }
        DrainExposure(seconds);
        return new SwimPlan
        {
            State = WaterState.Dry,
            Swimming = false,
            Wading = false,
            WaterDepth = 0f,
            Movement = default,
            Carries = Vector3.Zero,
            Motion = adjusted,
            CurrentExposure = currentExposure,
            CurrentShare = 0f,
            ExitedSwimming = exited,
            InWater = false,
            LiveSurface = float.NaN,
            AirwayBelowTop = tuning.AirwayBelowTop,
            AirwaySlack = tuning.AirwaySlack,
        };
    }

    private void DrainExposure(float seconds)
    {
        if (currentExposure > 0f)
            currentExposure = MathF.Max(0f, currentExposure - seconds * tuning.CurrentRecoverRate);
        currentShare = 0f;
        lastCurrent = Vector3.Zero;
    }

    /// <summary>Deliberate transition out of moving water: hands carry once into controlled velocity so ground friction takes over.</summary>
    private static CharacterMotion ExitMovingWater(in CharacterMotion motion) =>
        motion with { ControlledVelocity = motion.ControlledVelocity + motion.ExternalVelocity, ExternalVelocity = Vector3.Zero };
}
