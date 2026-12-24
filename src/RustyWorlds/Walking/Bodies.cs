using System.Numerics;

namespace RustyWorlds.Walking;

/// <summary>Small sums about bodies on a floor that more than one part of walking uses.</summary>
internal static class Bodies
{
    internal static float Planar(Vector3 way) => new Vector2(way.X, way.Z).Length();

    internal static bool Finite(Vector3 point) => float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);

    /// <summary>The point on the way to another that is no further off than a stride.</summary>
    internal static Vector3 Within(Vector3 from, Vector3 to, float stride)
    {
        Vector3 way = to - from;
        float length = way.Length();
        return length > stride ? from + way * (stride / length) : to;
    }

    /// <summary>The way one standing on another's very point turns off it, in radians: the same each time.</summary>
    internal static float ApartAngle(ulong id) => unchecked(id * 2654435761UL) % 6283UL / 1000f;
}
