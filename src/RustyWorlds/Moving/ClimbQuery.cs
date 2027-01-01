using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace RustyWorlds.Moving;

/// <summary>How a climber stands with a face: not holding one, trying to take hold this step, or already holding on.</summary>
public enum ClimbGrip
{
    /// <summary>Not climbing and not attempting to grab a face.</summary>
    None,

    /// <summary>Actively reaching out to take hold of a face in front.</summary>
    Taking,

    /// <summary>Already attached to and holding a face.</summary>
    Holding,
}

/// <summary>Inputs handed to an <see cref="IClimbHoldQuery"/> when looking for a climbable face in front of a body.</summary>
/// <param name="Feet">Capsule feet position in scene coordinates.</param>
/// <param name="Body">Current capsule radius and height.</param>
/// <param name="Stance">Current resolved capsule stance.</param>
/// <param name="Forward">Direction the climber faces (projected onto the horizontal XZ plane).</param>
/// <param name="VerticalIntent">Climb intent along the face (-1 down, 0 hold still, +1 up).</param>
/// <param name="Grip">Whether the climber is trying to grab (<see cref="ClimbGrip.Taking"/>) or already attached (<see cref="ClimbGrip.Holding"/>).</param>
public readonly record struct ClimbQueryContext(
    Vector3 Feet,
    BodySize Body,
    CharacterStance Stance,
    Vector3 Forward,
    float VerticalIntent,
    ClimbGrip Grip);

/// <summary>
/// Seam for finding a climbable hold and rail in front of a body.
/// Games use <see cref="RayClimbHoldQuery"/> for general collider/mesh/terrain walls, or implement this directly
/// for specialised representations (such as an integer-grid fast path).
/// </summary>
public interface IClimbHoldQuery
{
    ClimbHold FindHold(in ClimbQueryContext context);
}

/// <summary>Game-supplied surface hold classifier for <see cref="RayClimbHoldQuery"/> without per-step delegate allocations.</summary>
public interface IClimbSurfaceGrip
{
    /// <summary>Returns the hold quality of <paramref name="hit"/> from 0 (loose / unholdable) to 1 (solid handholds).</summary>
    float GripOf(in SpatialHit hit);
}

/// <summary>
/// Geometry-agnostic <see cref="IClimbHoldQuery"/> backed by Engine <see cref="ISpatialService.CastRay"/> and
/// <see cref="ClimbHolds.Read(ReadOnlySpan{ClimbSample}, in ClimbHoldTuning)"/> over a stack-allocated sample buffer.
/// Works directly against static meshes, entity colliders, natural rock caves, and box geometry with zero heap allocations.
/// </summary>
public sealed class RayClimbHoldQuery : IClimbHoldQuery
{
    private const int MaxStackSamples = 128;
    private const float FacingEpsilonSq = 1e-6f;
    private const double CrestFootholdBelowFeet = 0.05d;

    private static readonly SpatialQueryFilter DefaultFilter = new(uint.MaxValue, uint.MaxValue);

    private readonly ISpatialService spatial;
    private readonly SpatialSession session;
    private readonly IClimbSurfaceGrip? gripInterface;
    private readonly Func<SpatialHit, float>? gripCallback;
    private readonly ClimbHoldTuning tuning;
    private readonly SpatialQueryFilter filter;
    private readonly int maxSamples;
    private readonly ClimbSample[]? reusableSamples;

    public RayClimbHoldQuery(
        ISpatialService spatial,
        SpatialSession session,
        IClimbSurfaceGrip? surfaceGrip = null,
        ClimbHoldTuning? tuning = null,
        SpatialQueryFilter? filter = null)
    {
        this.spatial = spatial ?? throw new ArgumentNullException(nameof(spatial));
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        gripInterface = surfaceGrip;
        this.tuning = (tuning ?? ClimbHoldTuning.Default).Validate();
        this.filter = filter ?? DefaultFilter;
        maxSamples = ComputeMaxSamples(this.tuning);
        reusableSamples = maxSamples > MaxStackSamples ? new ClimbSample[maxSamples] : null;
    }

    public RayClimbHoldQuery(
        ISpatialService spatial,
        SpatialSession session,
        Func<SpatialHit, float> surfaceGrip,
        ClimbHoldTuning? tuning = null,
        SpatialQueryFilter? filter = null)
    {
        this.spatial = spatial ?? throw new ArgumentNullException(nameof(spatial));
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        gripCallback = surfaceGrip ?? throw new ArgumentNullException(nameof(surfaceGrip));
        this.tuning = (tuning ?? ClimbHoldTuning.Default).Validate();
        this.filter = filter ?? DefaultFilter;
        maxSamples = ComputeMaxSamples(this.tuning);
        reusableSamples = maxSamples > MaxStackSamples ? new ClimbSample[maxSamples] : null;
    }

    public ClimbHoldTuning Tuning => tuning;

    public ClimbHold FindHold(in ClimbQueryContext context)
    {
        if (context.Grip == ClimbGrip.None)
            return ClimbHold.None(ClimbStop.NoFace);

        Vector2 flat = new(context.Forward.X, context.Forward.Z);
        if (flat.LengthSquared() < FacingEpsilonSq)
            return ClimbHold.None(ClimbStop.NoFace);

        Vector3 toward = Vector3.Normalize(new Vector3(flat.X, 0f, flat.Y));
        double reach = context.Body.Radius + tuning.HoldReachMetres;
        double spacing = tuning.SampleSpacingMetres;

        Span<ClimbSample> samples = reusableSamples is not null
            ? reusableSamples.AsSpan()
            : stackalloc ClimbSample[maxSamples];

        int count = 0;
        bool held = false;
        Vector3? heldAt = null;

        for (double height = spacing * 0.5d; height <= tuning.HighestSampleMetres + 1e-9d && count < samples.Length; height += spacing)
        {
            SpatialHit hit = Cast(context.Feet, height, toward, reach);
            if (!hit.Present)
            {
                // When already holding near the crest of a ledge, probe just below feet so the climber can
                // finish pulling their feet above the rim before releasing onto the top surface.
                if (count == 0 && context.Grip == ClimbGrip.Holding)
                {
                    double footholdDepth = Math.Min(CrestFootholdBelowFeet, spacing * 0.5d);
                    SpatialHit crestHit = Cast(context.Feet, -footholdDepth, toward, reach);
                    if (crestHit.Present)
                    {
                        float crestGrip = ClassifyGrip(in crestHit);
                        if (crestHit.Normal.Y <= tuning.SteepestHoldUp
                            && crestHit.Normal.Y >= tuning.OverhangDown
                            && float.IsFinite(crestGrip)
                            && crestGrip > 0f)
                        {
                            double crestDistance = crestHit.Distance - context.Body.Radius;
                            samples[count++] = new ClimbSample(-footholdDepth, crestDistance, crestHit.Normal, crestGrip);
                            held = true;
                            heldAt = crestHit.Point;
                        }
                    }
                }

                if (count < samples.Length)
                    samples[count++] = new ClimbSample(height, null, Vector3.Zero, 0f);
                break;
            }

            float holdGrip = ClassifyGrip(in hit);
            double distance = hit.Distance - context.Body.Radius;
            samples[count++] = new ClimbSample(height, distance, hit.Normal, holdGrip);

            if (hit.Normal.Y < tuning.OverhangDown)
                break;

            if (hit.Normal.Y > tuning.SteepestHoldUp)
            {
                if (held) break;
                continue;
            }

            if (!float.IsFinite(holdGrip) || holdGrip <= 0f)
                break;

            if (!held && height > tuning.TakeHoldBelow)
                break;

            if (!held)
            {
                held = true;
                heldAt = hit.Point;
            }
        }

        ClimbHold face = ClimbHolds.Read(samples[..count], in tuning);
        if (!face.Holdable || heldAt is not Vector3 at || face.RailHeight <= 0f)
            return ClimbHold.None(face.Stop);

        float standoff = context.Body.Radius + (float)tuning.StandoffMetres;
        float railX = at.X - (toward.X * standoff);
        float railZ = at.Z - (toward.Z * standoff);
        float descent = (float)tuning.DescentMarginMetres;
        float rise = face.TopsOut
            ? face.RailHeight + tuning.TopOutClearance
            : face.Stop is ClimbStop.Overhang or ClimbStop.Loose
                ? MathF.Max(0f, face.RailHeight - context.Body.Height)
                : face.RailHeight;

        Vector3 railBase = new(railX, context.Feet.Y - descent, railZ);
        float railHeight = descent + rise;
        return face with { RailBase = railBase, RailHeight = railHeight };
    }

    private SpatialHit Cast(Vector3 feet, double heightAboveFeet, Vector3 toward, double reach)
    {
        Vector3 origin = feet + new Vector3(0f, (float)heightAboveFeet, 0f);
        return spatial.CastRay(new SpatialRaycastRequest(
            session,
            origin,
            toward,
            reach,
            filter,
            ReadOnlyMemory<SpatialEntityCollider>.Empty,
            ReadOnlyMemory<ulong>.Empty,
            ReadOnlyMemory<SpatialEntityCollider>.Empty));
    }

    private float ClassifyGrip(in SpatialHit hit) =>
        gripInterface is not null ? gripInterface.GripOf(in hit) :
        gripCallback is not null ? gripCallback(hit) : 1f;

    private static int ComputeMaxSamples(in ClimbHoldTuning tuning)
    {
        double spacing = tuning.SampleSpacingMetres;
        return Math.Max(1, (int)Math.Floor((tuning.HighestSampleMetres - (spacing * 0.5d) + 1e-9d) / spacing) + 1) + 1;
    }
}
