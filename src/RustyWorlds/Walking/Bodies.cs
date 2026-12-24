using System.Numerics;

namespace RustyWorlds.Walking;

/// <summary>Small sums about bodies on a floor that more than one part of walking uses.</summary>
internal static class Bodies
{
    internal static float Planar(Vector3 way) => new Vector2(way.X, way.Z).Length();

    /// <summary>The way one standing on another's very point turns off it, in radians: the same each time.</summary>
    internal static float ApartAngle(ulong id) => unchecked(id * 2654435761UL) % 6283UL / 1000f;
}
