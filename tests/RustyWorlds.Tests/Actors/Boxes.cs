using System.Numerics;
using System.Reflection;
using Rusty.Engine;
using RustyWorlds.Between;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// The Engine's spatial service played by a list of boxes, for a game that has actors and no Engine. The test chooses what
/// stands where, and a ray is all that may be asked.
/// </summary>
public class Boxes : DispatchProxy
{
    private List<(Vector3 Min, Vector3 Max)> solid = null!;

    /// <summary>What stands in the way when nothing does but these.</summary>
    internal static Barriers Between(List<(Vector3 Min, Vector3 Max)> solid)
    {
        ISpatialService service = Create<ISpatialService, Boxes>();
        ((Boxes)(object)service).solid = solid;
        return new Barriers(service, null!);
    }

    protected override object? Invoke(MethodInfo? method, object?[]? arguments)
    {
        if (arguments is not [SpatialRaycastRequest ray]) throw new NotSupportedException($"Nothing here answers {method?.Name}.");
        SpatialHit nearest = default;
        foreach ((Vector3 min, Vector3 max) in solid)
            // Walked in small steps: exact enough for a test with a few walls.
            for (float far = 0; far < ray.MaxDistance; far += .002f)
            {
                Vector3 point = ray.Origin + ray.Direction * far;
                if (Vector3.Clamp(point, min, max) != point) continue;
                if (!nearest.Present || far < nearest.Distance) nearest = new SpatialHit { Present = true, Kind = SpatialHitKind.StaticMesh, Distance = far, Point = point, Normal = -ray.Direction };
                break;
            }
        return nearest;
    }
}
