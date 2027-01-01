using System.Numerics;

namespace RustyWorlds.Moving;

/// <summary>One sample up the face in front of a climber: at a height above the feet, what the body would touch there, if anything.</summary>
/// <param name="Height">Height above the climber's feet, in metres.</param>
/// <param name="Distance">Signed distance from the body's surface to the face (negative when a projecting feature sits inside the capsule radius ahead of the ray origin), or null where nothing is within reach (open air: a ledge).</param>
/// <param name="Normal">Surface normal at the sampled point (ignored when <paramref name="Distance"/> is null).</param>
/// <param name="Grip">Surface hold quality from 0 (loose / unholdable) to 1 (solid handholds).</param>
public readonly record struct ClimbSample(double Height, double? Distance, Vector3 Normal, float Grip);

/// <summary>Why a face stops or refuses a climb, or <see cref="None"/>.</summary>
public enum ClimbStop
{
    /// <summary>No obstacle stopped the climb.</summary>
    None,

    /// <summary>Nothing steep enough within reach to hold.</summary>
    NoFace,

    /// <summary>The face leans out over the climber.</summary>
    Overhang,

    /// <summary>Loose or unholdable surface that will not take a hold.</summary>
    Loose,
}

/// <summary>
/// A climbable face's verdict and rail geometry: whether it can be held, where the vertical rail starts in feet
/// coordinates, how high the rail runs, how good the poorest hold is, whether it tops out onto a ledge, and what stops it.
/// </summary>
/// <param name="Holdable">Whether the climber can take or keep hold of this face.</param>
/// <param name="RailBase">Bottom end of the vertical climb rail in scene feet coordinates (zero for pure profile reads).</param>
/// <param name="RailHeight">Vertical height of the climb rail in metres (for pure profile reads, height above feet).</param>
/// <param name="Grip">Poorest hold along the climbable run, from 0 to 1: stamina drains faster on poorer holds.</param>
/// <param name="TopsOut">Whether the face gives way to open air or a walkable slope above the climbable run.</param>
/// <param name="Stop">What stops the climb above the holdable run, or why no hold could be taken.</param>
public readonly record struct ClimbHold(
    bool Holdable,
    Vector3 RailBase,
    float RailHeight,
    float Grip,
    bool TopsOut,
    ClimbStop Stop)
{
    /// <summary>An unholdable verdict with the given <paramref name="stop"/> reason.</summary>
    public static ClimbHold None(ClimbStop stop = ClimbStop.NoFace) =>
        new(false, Vector3.Zero, 0f, 0f, false, stop);
}

/// <summary>
/// Geometry-agnostic thresholds for deciding whether a sampled vertical profile can be climbed, where it overhangs
/// or tops out, and how <see cref="RayClimbHoldQuery"/> samples the face in front of a climber.
/// </summary>
public readonly record struct ClimbHoldTuning
{
    public ClimbHoldTuning() { }

    /// <summary>Default hold-analysis and ray-sampling thresholds.</summary>
    public static ClimbHoldTuning Default { get; } = new();

    /// <summary>A face steeper than walking ground: its normal Y may lean up at most this much (about 45 degrees from vertical).</summary>
    public float SteepestHoldUp { get; init; } = 0.7f;

    /// <summary>A surface whose normal Y leans down past this (about 15 degrees past vertical) overhangs and stops a climb below it.</summary>
    public float OverhangDown { get; init; } = -0.26f;

    /// <summary>
    /// A surface that comes closer to the climber by more than this per metre of rise leans out over them (about 15 degrees):
    /// detects overhangs on box-collider faces whose normals stay strictly horizontal.
    /// </summary>
    public double OverhangLeanPerMetre { get; init; } = 0.27d;

    /// <summary>Vertical span in metres over which box-collider lean is measured so stepped faces do not false-trigger overhang.</summary>
    public double LeanOverMetres { get; init; } = 1.5d;

    /// <summary>A first hold must be found within this height above the feet to grab the face, in metres.</summary>
    public double TakeHoldBelow { get; init; } = 1.5d;

    /// <summary>How close the body's surface must be to the face to take or keep hold, in metres.</summary>
    public double HoldReachMetres { get; init; } = 0.5d;

    /// <summary>How far the climb rail stands off the face beyond the capsule radius, in metres.</summary>
    public double StandoffMetres { get; init; } = 0.03d;

    /// <summary>Vertical spacing between ray samples up the face, in metres.</summary>
    public double SampleSpacingMetres { get; init; } = 0.5d;

    /// <summary>Maximum height above the feet sampled in a single climb query, in metres.</summary>
    public double HighestSampleMetres { get; init; } = 24d;

    /// <summary>How far below the current feet the climb rail extends so a climber can descend along the face, in metres.</summary>
    public double DescentMarginMetres { get; init; } = 1d;

    /// <summary>Extra clearance added above a topping-out ledge so the feet clear the rim cleanly, in metres.</summary>
    public float TopOutClearance { get; init; } = 0.05f;

    internal ClimbHoldTuning Validate()
    {
        if (!float.IsFinite(SteepestHoldUp) || SteepestHoldUp < -1f || SteepestHoldUp > 1f)
            throw new ArgumentOutOfRangeException(nameof(SteepestHoldUp));
        if (!float.IsFinite(OverhangDown) || OverhangDown < -1f || OverhangDown > SteepestHoldUp)
            throw new ArgumentOutOfRangeException(nameof(OverhangDown));
        if (!double.IsFinite(OverhangLeanPerMetre) || OverhangLeanPerMetre <= 0d)
            throw new ArgumentOutOfRangeException(nameof(OverhangLeanPerMetre));
        if (!double.IsFinite(LeanOverMetres) || LeanOverMetres <= 0d)
            throw new ArgumentOutOfRangeException(nameof(LeanOverMetres));
        if (!double.IsFinite(TakeHoldBelow) || TakeHoldBelow < 0d)
            throw new ArgumentOutOfRangeException(nameof(TakeHoldBelow));
        if (!double.IsFinite(HoldReachMetres) || HoldReachMetres <= 0d)
            throw new ArgumentOutOfRangeException(nameof(HoldReachMetres));
        if (!double.IsFinite(StandoffMetres) || StandoffMetres < 0d)
            throw new ArgumentOutOfRangeException(nameof(StandoffMetres));
        if (!double.IsFinite(SampleSpacingMetres) || SampleSpacingMetres <= 0d)
            throw new ArgumentOutOfRangeException(nameof(SampleSpacingMetres));
        if (!double.IsFinite(HighestSampleMetres) || HighestSampleMetres < SampleSpacingMetres)
            throw new ArgumentOutOfRangeException(nameof(HighestSampleMetres));
        if (!double.IsFinite(DescentMarginMetres) || DescentMarginMetres < 0d)
            throw new ArgumentOutOfRangeException(nameof(DescentMarginMetres));
        if (!float.IsFinite(TopOutClearance) || TopOutClearance < 0f)
            throw new ArgumentOutOfRangeException(nameof(TopOutClearance));
        return this;
    }
}

/// <summary>
/// Geometry-agnostic vertical profile analysis for wall climbing. Reads ordered face samples (lowest first) with
/// zero allocations to decide whether a face can be held, how high the climbable run extends, the poorest hold grip,
/// whether the face tops out onto a ledge or walkable slope, and whether an overhang or loose layer stops it.
/// </summary>
public static class ClimbHolds
{
    /// <summary>Reads <paramref name="samples"/> (lowest first) using <see cref="ClimbHoldTuning.Default"/>.</summary>
    public static ClimbHold Read(ReadOnlySpan<ClimbSample> samples)
    {
        ClimbHoldTuning defaults = ClimbHoldTuning.Default;
        return Read(samples, in defaults);
    }

    /// <summary>
    /// Reads <paramref name="samples"/> (lowest first) into a <see cref="ClimbHold"/> verdict with zero allocations.
    /// The climb runs upward while the face is steep enough, holds (<see cref="ClimbSample.Grip"/> &gt; 0) and does
    /// not overhang; it tops out at the first open-air or walkable-slope sample above a held face.
    /// </summary>
    public static ClimbHold Read(ReadOnlySpan<ClimbSample> samples, in ClimbHoldTuning tuning)
    {
        float grip = 1f;
        bool held = false;
        int firstHeldIndex = -1;
        double top = 0d;

        for (int i = 0; i < samples.Length; i++)
        {
            ClimbSample sample = samples[i];

            bool leansOut = false;
            if (held && sample.Distance is double now)
            {
                for (int j = i - 1; j >= firstHeldIndex; j--)
                {
                    ClimbSample under = samples[j];
                    double rise = sample.Height - under.Height;
                    if (rise >= tuning.LeanOverMetres - 1e-9d)
                    {
                        if (under.Distance is double was && (was - now) / rise > tuning.OverhangLeanPerMetre)
                            leansOut = true;
                        break;
                    }
                }
            }

            if (sample.Distance is null)
            {
                // Open air in front: past a held face this is the ledge to step onto; before any hold there is no face.
                return held
                    ? new ClimbHold(true, Vector3.Zero, (float)sample.Height, grip, true, ClimbStop.None)
                    : ClimbHold.None(ClimbStop.NoFace);
            }

            if (sample.Normal.Y < tuning.OverhangDown || leansOut)
            {
                return held
                    ? new ClimbHold(true, Vector3.Zero, (float)top, grip, false, ClimbStop.Overhang)
                    : ClimbHold.None(ClimbStop.Overhang);
            }

            if (sample.Normal.Y > tuning.SteepestHoldUp)
            {
                // Walkable ground in front, not a steep face: below the first hold it is still the floor;
                // above a held face it lies back into a slope the climber can step out onto.
                if (!held) continue;
                return new ClimbHold(true, Vector3.Zero, (float)sample.Height, grip, true, ClimbStop.None);
            }

            if (!float.IsFinite(sample.Grip) || sample.Grip <= 0f)
            {
                return held
                    ? new ClimbHold(true, Vector3.Zero, (float)top, grip, false, ClimbStop.Loose)
                    : ClimbHold.None(ClimbStop.Loose);
            }

            if (!held && sample.Height > tuning.TakeHoldBelow)
            {
                return ClimbHold.None(ClimbStop.NoFace);
            }

            if (!held)
            {
                held = true;
                firstHeldIndex = i;
            }

            grip = MathF.Min(grip, Math.Clamp(sample.Grip, 0f, 1f));
            top = sample.Height;
        }

        return held
            ? new ClimbHold(true, Vector3.Zero, (float)top, grip, false, ClimbStop.None)
            : ClimbHold.None(ClimbStop.NoFace);
    }
}
