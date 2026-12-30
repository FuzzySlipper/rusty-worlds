using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using RustyWorlds.Actors;

namespace RustyWorlds.Roads;

/// <summary>
/// One traversable or impassable surface layer sampled at a horizontal point on coarse open ground.
/// Multiple surfaces at the same <c>(x, z)</c> with distinct <see cref="Layer"/> values represent stacked ground
/// such as an underpass (<c>Layer = 0</c>) beneath a bridge deck (<c>Layer = 1</c>).
/// </summary>
/// <param name="Layer">Non-negative surface layer index (0 = ground/underpass, 1+ = overpass/bridge deck).</param>
/// <param name="Elevation">Actual standing elevation of this surface in metres.</param>
/// <param name="Kind">Game-defined terrain label (for example <c>"field"</c>, <c>"mud"</c>, <c>"underpass"</c>, <c>"water"</c>).</param>
/// <param name="Passable">Whether anyone may stand on this surface at all in the terrain itself.</param>
/// <param name="CostFactor">Relative coarse traversal cost multiplier (at least 1.0) guiding Engine weighted search.</param>
/// <param name="WhyNot">Optional plain reason when <paramref name="Passable"/> is false.</param>
public readonly record struct GroundSurface(
    int Layer,
    float Elevation,
    string Kind,
    bool Passable,
    double CostFactor = 1.0,
    string? WhyNot = null);

/// <summary>A real point on coarse open ground, pairing world feet coordinates with its surface layer and terrain kind.</summary>
public readonly record struct GroundPoint(Vector3 Feet, int Layer, string Kind)
{
    /// <summary>Converts this ground point into a <see cref="Spot"/> in <paramref name="place"/>.</summary>
    public Spot At(string place, Quaternion? facing = null) => new(place, Feet, facing ?? Quaternion.Identity);
}

/// <summary>
/// A named narrow crossing, footbridge, or ford spanning a water channel or barrier across open ground.
/// Becomes a <see cref="Gate"/> at the entry bank of any generated field leg so <see cref="RoadTravel"/> checks
/// actual passability via <see cref="ITravelRules.MayPass"/> upon arrival without leaking unknown damage into previews.
/// </summary>
public sealed record FieldCrossing
{
    public FieldCrossing(
        string name,
        Vector3 approachA,
        Vector3 approachB,
        double width,
        int layerA = 0,
        int layerB = 0,
        Vector3? midpoint = null,
        int? crossingLayer = null,
        string kind = "crossing",
        double costFactor = 1.0,
        ulong? areaId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!(width > 0) || double.IsInfinity(width))
            throw new ArgumentOutOfRangeException(nameof(width), $"Crossing width must be positive and finite, not {width}.");
        if (layerA < 0 || layerB < 0 || (crossingLayer is int cl && cl < 0))
            throw new ArgumentOutOfRangeException(nameof(layerA), "Crossing layers must be non-negative.");
        if (!(costFactor >= 1.0) || double.IsInfinity(costFactor))
            throw new ArgumentOutOfRangeException(nameof(costFactor), $"Crossing cost factor must be >= 1 and finite, not {costFactor}.");
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);

        Name = name;
        ApproachA = approachA;
        ApproachB = approachB;
        Width = width;
        LayerA = layerA;
        LayerB = layerB;
        Midpoint = midpoint ?? new Vector3((approachA.X + approachB.X) * 0.5f, MathF.Max(approachA.Y, approachB.Y), (approachA.Z + approachB.Z) * 0.5f);
        CrossingLayer = crossingLayer ?? Math.Max(layerA, layerB);
        Kind = kind;
        CostFactor = costFactor;
        AreaId = areaId;
    }

    public string Name { get; }
    public Vector3 ApproachA { get; }
    public Vector3 ApproachB { get; }
    public double Width { get; }
    public int LayerA { get; }
    public int LayerB { get; }
    public Vector3 Midpoint { get; }
    public int CrossingLayer { get; }
    public string Kind { get; }
    public double CostFactor { get; }

    /// <summary>Optional numbered area id linking this crossing to a <see cref="FieldArea"/> for per-query exclusion.</summary>
    public ulong? AreaId { get; }
}

/// <summary>
/// A numbered hazard or closure box over coarse open ground.
/// Designed so previews exclude areas the traveller does not know about (<see cref="IFieldRoutePolicy.KnowsArea"/>),
/// leaving clean room for Engine per-query area exclusions by number (rusty-engine #13088).
/// </summary>
public sealed record FieldArea
{
    public FieldArea(
        ulong id,
        Vector3 min,
        Vector3 max,
        bool closed,
        double costFactor = 1.0,
        string? reason = null,
        int? layer = null)
    {
        if (id == 0) throw new ArgumentOutOfRangeException(nameof(id), "FieldArea Id must be non-zero.");
        if (!(costFactor >= 1.0) || double.IsInfinity(costFactor))
            throw new ArgumentOutOfRangeException(nameof(costFactor), $"CostFactor must be >= 1 and finite, not {costFactor}.");
        if (layer is int l && l < 0)
            throw new ArgumentOutOfRangeException(nameof(layer), "Layer must be non-negative.");

        Id = id;
        Min = Vector3.Min(min, max);
        Max = Vector3.Max(min, max);
        Closed = closed;
        CostFactor = costFactor;
        Reason = reason;
        Layer = layer;
    }

    public ulong Id { get; }
    public Vector3 Min { get; }
    public Vector3 Max { get; }
    public bool Closed { get; }
    public double CostFactor { get; }
    public string? Reason { get; }
    public int? Layer { get; }

    /// <summary>Whether this area covers <paramref name="point"/> horizontally, vertically, and on its surface layer.</summary>
    public bool Contains(in GroundPoint point) =>
        (Layer is null || Layer.Value == point.Layer)
        && point.Feet.X >= Min.X && point.Feet.X <= Max.X
        && point.Feet.Z >= Min.Z && point.Feet.Z <= Max.Z
        && point.Feet.Y >= Min.Y - 0.05f && point.Feet.Y <= Max.Y + 0.05f;
}

/// <summary>
/// Read-only coarse terrain contract supplied by a game for open-ground travel queries without loading fine voxel terrain.
/// Preview queries never mutate ground state.
/// </summary>
public interface IOpenGround
{
    /// <summary>The <see cref="Spot.Place"/> whose coordinates this coarse ground describes.</summary>
    string Place { get; }

    /// <summary>Minimum horizontal corner (X, Z) of the searchable coarse ground region.</summary>
    Vector2 Min { get; }

    /// <summary>Maximum horizontal corner (X, Z) of the searchable coarse ground region.</summary>
    Vector2 Max { get; }

    /// <summary>Coarse cell width in metres (for example 4, 8, or 16).</summary>
    double CellSize { get; }

    /// <summary>Sub-cell probe spacing in metres for local checks at rivers, drops, narrow crossings, and joins.</summary>
    double LocalCheckStep => Math.Clamp(CellSize * 0.2, 0.25, 1.0);

    /// <summary>Bumps whenever underlying terrain geometry or crossings change so cached Engine grids refresh.</summary>
    ulong Revision => 0;

    /// <summary>Named local crossings (footbridges, narrow paths over streams, fords) spanning water or split coarse cells.</summary>
    IReadOnlyList<FieldCrossing> Crossings => [];

    /// <summary>Optional numbered open-ground hazard or closure boxes.</summary>
    IReadOnlyList<FieldArea> Areas => [];

    /// <summary>
    /// Writes all ground surfaces at horizontal coordinate <c>(x, z)</c> into <paramref name="buffer"/>, ordered by
    /// ascending <see cref="GroundSurface.Layer"/>, and returns how many surfaces were written.
    /// Return multiple entries with distinct layers for stacked surfaces such as an underpass beneath a bridge.
    /// </summary>
    int SurfacesAt(double x, double z, Span<GroundSurface> buffer);

    /// <summary>
    /// Optional game-supplied local step check between two adjacent ground samples (for example headroom under a bridge,
    /// bank walls, or custom drop/crossing geometry). Defaults to allowing any step that already passed surface, slope,
    /// and drop checks.
    /// </summary>
    bool AllowsLocalStep(in GroundPoint from, in GroundPoint to, out string? whyNot)
    {
        whyNot = null;
        return true;
    }
}

/// <summary>
/// Read-only permissions, traveller knowledge, and expected travel conditions for mixed road and open-ground routing.
/// Extends <see cref="IRoutePolicy"/> so one belief policy prices both existing road legs and Engine-found field legs,
/// while physical reality during live travel stays in <see cref="ITravelRules"/>.
/// </summary>
public interface IFieldRoutePolicy : IRoutePolicy
{
    /// <summary>
    /// Whether this travel mode may leave roads to travel across open ground at all.
    /// Set <paramref name="whyNot"/> when returning false (for example <c>"a wagon cannot leave the road"</c>).
    /// </summary>
    bool MayUseField(out string? whyNot);

    /// <summary>Stable key identifying this travel mode (for example <c>"walker"</c> vs <c>"wagon"</c>) for coarse grid caching.</summary>
    string ModeKey => GetType().FullName ?? "default";

    /// <summary>Bumps whenever traveller knowledge or mode permissions change so cached coarse grids and previews refresh.</summary>
    ulong PolicyRevision => 0;

    /// <summary>Steepest local ground slope the traveller may cross, in radians. Defaults to 30 degrees.</summary>
    double MaxSlopeRadians => Math.PI / 6.0;

    /// <summary>Tallest sudden step upward the traveller may climb across one local probe step, in metres.</summary>
    double MaxStepUp => 0.6;

    /// <summary>
    /// Deepest drop the traveller would tolerate, in metres.
    /// Note: until the Engine exposes directed edges on <c>ReplaceNavigation</c> (rusty-engine #13209), any drop
    /// steeper than <see cref="MaxStepUp"/> is refused both ways with <c>"too steep to come down"</c>.
    /// </summary>
    double MaxDrop => 0.6;

    /// <summary>Required clear crossing width in metres (for example 0.6 m for a walker, 1.8 m for a wagon).</summary>
    double BodyWidth => 0.6;

    /// <summary>
    /// Maximum vertical difference in metres between a road position and open ground when joining or leaving a road.
    /// Keeps an underpass from falsely joining a bridge deck overhead.
    /// </summary>
    double MaxJoinElevationDiff => 0.75;

    /// <summary>Whether this travel mode may traverse <paramref name="surface"/> on open ground.</summary>
    bool MayCrossSurface(in GroundSurface surface, out string? whyNot)
    {
        if (!surface.Passable)
        {
            whyNot = string.IsNullOrWhiteSpace(surface.WhyNot) ? $"{surface.Kind} is impassable" : surface.WhyNot;
            return false;
        }
        whyNot = null;
        return true;
    }

    /// <summary>
    /// Whether the traveller believes they may cross <paramref name="crossing"/> at <paramref name="moment"/>.
    /// Hidden washouts or breaks not yet discovered must still return true here so previews never leak hidden state.
    /// </summary>
    bool KnownMayCross(FieldCrossing crossing, double moment, out string? whyNot)
    {
        whyNot = null;
        return true;
    }

    /// <summary>
    /// Whether the traveller knows about <paramref name="area"/> when planning a preview.
    /// Return false for undiscovered hazards or closures so previews exclude them (ready for Engine #13088).
    /// </summary>
    bool KnowsArea(FieldArea area) => true;

    /// <summary>Relative cost weight (at least 1.0) guiding Engine weighted A* over open ground.</summary>
    double FieldCostWeight(in GroundSurface surface) => Math.Max(1.0, surface.CostFactor);

    /// <summary>
    /// Expected travel speed and cost rates at <paramref name="point"/> (<paramref name="along"/> metres along a field leg)
    /// at world time <paramref name="moment"/>, given the next terrain transition mark <paramref name="nextBoundaryMetres"/>
    /// (if any) ahead along the smoothed field leg.
    /// </summary>
    TravelCondition ExpectedFieldConditionAt(in GroundPoint point, double along, double moment, double? nextBoundaryMetres);
}

/// <summary>One saved 3D world point (with plain JSON-friendly properties) inside a <see cref="FieldRoadState"/>.</summary>
public readonly record struct FieldPoint(float X, float Y, float Z)
{
    public Vector3 ToVector3() => new(X, Y, Z);
    public static FieldPoint From(Vector3 v) => new(v.X, v.Y, v.Z);
}

/// <summary>Plain serializable record of one generated open-ground field leg (world points and crossing gates only; no grid cell numbers).</summary>
public sealed record FieldRoadState(string Name, string Place, FieldPoint[] Points, Gate[] Gates)
{
    /// <summary>Rebuilds the <see cref="Road"/> representing this saved field leg.</summary>
    public Road Restore() => new(Name, Place, Points.Select(p => p.ToVector3()), Gates);

    /// <summary>Captures all field roads referenced by <paramref name="travel"/> that are not part of <paramref name="network"/>.</summary>
    public static IReadOnlyList<FieldRoadState> Capture(RoadTravel travel, RoadNetwork? network = null)
    {
        ArgumentNullException.ThrowIfNull(travel);
        if (!travel.IsActive) return [];
        List<FieldRoadState> saved = [];
        Dictionary<string, Road> seen = new(StringComparer.Ordinal);
        foreach (RouteLeg leg in travel.Legs)
        {
            Road road = leg.Road;
            if (network is not null && network.TryGetRoad(road.Name, out _)) continue;
            if (seen.TryGetValue(road.Name, out Road? existing))
            {
                if (!ReferenceEquals(existing, road))
                    throw new InvalidOperationException($"Distinct field legs share duplicate road name '{road.Name}'.");
                continue;
            }
            seen[road.Name] = road;
            saved.Add(FromRoad(road));
        }
        return saved;
    }

    /// <summary>Captures a single field <see cref="Road"/> as plain points and gates.</summary>
    public static FieldRoadState FromRoad(Road road)
    {
        ArgumentNullException.ThrowIfNull(road);
        return new FieldRoadState(road.Name, road.Place, [.. road.Points.Select(FieldPoint.From)], [.. road.Gates]);
    }

    /// <summary>
    /// Builds a road lookup delegate for <see cref="RoadTravel.Restore"/> that resolves both permanent roads in
    /// <paramref name="network"/> and saved open-ground field legs in <paramref name="saved"/>.
    /// </summary>
    public static Func<string, Road> Lookup(RoadNetwork? network, IReadOnlyList<FieldRoadState>? saved)
    {
        Dictionary<string, Road> fieldRoads = new(StringComparer.Ordinal);
        if (saved is not null)
        {
            foreach (FieldRoadState state in saved)
                fieldRoads[state.Name] = state.Restore();
        }
        return name =>
        {
            if (fieldRoads.TryGetValue(name, out Road? fieldRoad)) return fieldRoad;
            if (network is not null && network.TryGetRoad(name, out Road? permanent)) return permanent!;
            throw new KeyNotFoundException($"No road or saved field leg named '{name}' was supplied.");
        };
    }
}

/// <summary>Helpers for recognizing generated open-ground field legs and pricing them with shared <see cref="TravelMath"/> arithmetic.</summary>
public static class FieldRoad
{
    /// <summary>Name prefix used by generated open-ground field legs.</summary>
    public const string Prefix = "field:";

    /// <summary>Gate name prefix used for <see cref="FieldArea"/> entry gates placed on legal ground before an area boundary.</summary>
    public const string AreaGatePrefix = "area:";

    /// <summary>Whether <paramref name="road"/> is a generated open-ground field leg rather than a permanent network road.</summary>
    public static bool IsFieldRoad(Road road)
    {
        ArgumentNullException.ThrowIfNull(road);
        return road.Name.StartsWith(Prefix, StringComparison.Ordinal);
    }

    /// <summary>Returns the canonical <see cref="Gate.Name"/> used when a field leg enters <see cref="FieldArea"/> <paramref name="areaId"/>.</summary>
    public static string AreaGateName(ulong areaId) =>
        string.Create(CultureInfo.InvariantCulture, $"{AreaGatePrefix}{areaId}");

    /// <summary>Parses a <see cref="FieldArea"/> ID from an area-entry <see cref="Gate.Name"/> created on a field leg.</summary>
    public static bool TryParseAreaGate(string gateName, out ulong areaId)
    {
        if (!string.IsNullOrEmpty(gateName)
            && gateName.StartsWith(AreaGatePrefix, StringComparison.Ordinal)
            && ulong.TryParse(gateName.AsSpan(AreaGatePrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out areaId))
            return true;
        areaId = 0;
        return false;
    }

    /// <summary>
    /// Checks whether live travel may pass <paramref name="gate"/> against <paramref name="ground"/>'s actual
    /// <see cref="IOpenGround.Areas"/>. Returns <c>false</c> (setting <paramref name="closedArea"/>) when
    /// <paramref name="gate"/> is an area-entry gate whose actual <see cref="FieldArea.Closed"/> is <c>true</c>.
    /// Call from <see cref="ITravelRules.MayPass"/> so undiscovered closed areas stop live travel on legal ground before entry.
    /// </summary>
    public static bool MayPassArea(IOpenGround ground, Gate gate, out FieldArea? closedArea)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (TryParseAreaGate(gate.Name, out ulong areaId))
        {
            IReadOnlyList<FieldArea> areas = ground.Areas;
            for (int i = 0; i < areas.Count; i++)
            {
                if (areas[i].Id == areaId && areas[i].Closed)
                {
                    closedArea = areas[i];
                    return false;
                }
            }
        }
        closedArea = null;
        return true;
    }

    /// <summary>
    /// Samples the terrain surface along <paramref name="fieldRoad"/> at <paramref name="along"/> metres and scans ahead
    /// in <paramref name="direction"/> to find the next terrain-kind or layer boundary (<c>nextBoundaryMetres</c>),
    /// then invokes <paramref name="evaluate"/> so previews and live <see cref="RoadTravel"/> share identical piecewise arithmetic.
    /// </summary>
    public static TravelCondition ConditionAt(
        IOpenGround ground,
        Road fieldRoad,
        RoadDirection direction,
        double along,
        double moment,
        double maxJoinElevationDiff,
        Func<GroundPoint, double, double, double?, TravelCondition> evaluate)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(fieldRoad);
        ArgumentNullException.ThrowIfNull(evaluate);

        double clamped = Math.Clamp(along, 0, fieldRoad.Length);
        GroundPoint here = SampleAt(ground, fieldRoad, clamped, direction, maxJoinElevationDiff);

        double step = Math.Max(0.25, ground.LocalCheckStep);
        double? nextBoundary = null;
        if (direction == RoadDirection.Forward)
        {
            for (double m = clamped + step; m < fieldRoad.Length - TravelMath.SameMetres; m += step)
            {
                GroundPoint probe = SampleAt(ground, fieldRoad, m, direction, maxJoinElevationDiff);
                if (probe.Layer != here.Layer || !string.Equals(probe.Kind, here.Kind, StringComparison.Ordinal))
                {
                    nextBoundary = RefineBoundary(ground, fieldRoad, direction, m - step, m, here, maxJoinElevationDiff);
                    break;
                }
            }
        }
        else
        {
            for (double m = clamped - step; m > TravelMath.SameMetres; m -= step)
            {
                GroundPoint probe = SampleAt(ground, fieldRoad, m, direction, maxJoinElevationDiff);
                if (probe.Layer != here.Layer || !string.Equals(probe.Kind, here.Kind, StringComparison.Ordinal))
                {
                    nextBoundary = RefineBoundary(ground, fieldRoad, direction, m + step, m, here, maxJoinElevationDiff);
                    break;
                }
            }
        }

        return evaluate(here, clamped, moment, nextBoundary);
    }

    internal static GroundPoint SampleAt(IOpenGround ground, Road fieldRoad, double along, RoadDirection direction, double maxElevationDiff)
    {
        Spot spot = fieldRoad.At(along, direction);
        IReadOnlyList<FieldCrossing> crossings = ground.Crossings;
        for (int i = 0; i < crossings.Count; i++)
        {
            FieldCrossing crossing = crossings[i];
            if (IsOnCrossingSpan(spot.Feet, crossing, maxElevationDiff))
                return new GroundPoint(spot.Feet, crossing.CrossingLayer, crossing.Kind);
        }

        SurfaceBuffer buf = default;
        int count = ground.SurfacesAt(spot.Feet.X, spot.Feet.Z, buf);
        if (count == 0)
            return new GroundPoint(spot.Feet, 0, "field");

        int best = 0;
        float bestDiff = MathF.Abs(buf[0].Elevation - spot.Feet.Y);
        for (int i = 1; i < count; i++)
        {
            float diff = MathF.Abs(buf[i].Elevation - spot.Feet.Y);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                best = i;
            }
        }
        if (bestDiff > maxElevationDiff + 0.5 && count == 1)
            return new GroundPoint(spot.Feet, buf[0].Layer, buf[0].Kind);
        return new GroundPoint(spot.Feet with { Y = buf[best].Elevation }, buf[best].Layer, buf[best].Kind);
    }

    private static bool IsOnCrossingSpan(Vector3 point, FieldCrossing crossing, double maxElevationDiff)
    {
        double radius = Math.Max(0.75, crossing.Width * 0.5 + 0.25);
        return NearSegment(point, crossing.ApproachA, crossing.Midpoint, radius, maxElevationDiff)
            || NearSegment(point, crossing.Midpoint, crossing.ApproachB, radius, maxElevationDiff);
    }

    private static bool NearSegment(Vector3 p, Vector3 a, Vector3 b, double maxFlat, double maxVertical)
    {
        double dx = (double)b.X - a.X, dz = (double)b.Z - a.Z;
        double lenSq = dx * dx + dz * dz;
        double t = lenSq > 1e-9 ? Math.Clamp((((double)p.X - a.X) * dx + ((double)p.Z - a.Z) * dz) / lenSq, 0, 1) : 0;
        double qx = a.X + dx * t, qz = a.Z + dz * t;
        double qy = a.Y + ((double)b.Y - a.Y) * t;
        double ex = p.X - qx, ez = p.Z - qz;
        return ex * ex + ez * ez <= maxFlat * maxFlat && Math.Abs(p.Y - qy) <= maxVertical + 0.25;
    }

    private static double RefineBoundary(
        IOpenGround ground,
        Road fieldRoad,
        RoadDirection direction,
        double sameAt,
        double changedAt,
        in GroundPoint origin,
        double maxElevationDiff)
    {
        double lo = sameAt, hi = changedAt;
        for (int i = 0; i < 8; i++)
        {
            double mid = (lo + hi) * 0.5;
            GroundPoint probe = SampleAt(ground, fieldRoad, mid, direction, maxElevationDiff);
            if (probe.Layer == origin.Layer && string.Equals(probe.Kind, origin.Kind, StringComparison.Ordinal))
                lo = mid;
            else
                hi = mid;
        }
        double boundary = Math.Round(hi, 3);
        if (direction == RoadDirection.Forward)
            return boundary > sameAt ? Math.Min(boundary, fieldRoad.Length) : hi;
        return boundary < sameAt ? Math.Max(boundary, 0) : hi;
    }

    internal static string MakeName(string tag, ReadOnlySpan<Vector3> points, IReadOnlyList<Gate> gates)
    {
        uint hash = 2166136261u;
        MixString(ref hash, tag);
        MixInt(ref hash, points.Length);
        for (int i = 0; i < points.Length; i++)
        {
            MixInt(ref hash, (int)Math.Round(points[i].X * 100.0));
            MixInt(ref hash, (int)Math.Round(points[i].Y * 100.0));
            MixInt(ref hash, (int)Math.Round(points[i].Z * 100.0));
        }
        for (int i = 0; i < gates.Count; i++)
        {
            if (TryParseAreaGate(gates[i].Name, out _)) continue;
            MixString(ref hash, gates[i].Name);
            MixInt(ref hash, (int)Math.Round(gates[i].Metres * 100.0));
        }
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}{tag}-{hash:x8}");

        static void MixInt(ref uint h, int value)
        {
            unchecked
            {
                h ^= (uint)value;
                h *= 16777619u;
            }
        }

        static void MixString(ref uint h, string text)
        {
            for (int i = 0; i < text.Length; i++) MixInt(ref h, text[i]);
        }
    }
}

[InlineArray(8)]
internal struct SurfaceBuffer
{
    private GroundSurface first;
}
