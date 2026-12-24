using System.Numerics;

namespace RustyWorlds.Places;

/// <summary>
/// The room a joined place takes up, with a height and a depth, in the place's own coordinates. The same bounds do for a
/// house wherever it stands. What lies on its edge is inside.
/// </summary>
public sealed class Bounds
{
    private readonly Func<Vector3, bool>? holds;

    /// <param name="min">The lowest corner of a box around all of it.</param>
    /// <param name="max">The highest corner of that box.</param>
    /// <param name="holds">Whether a point within the box is inside, for anything that isn't a box. It is asked in play, so it makes nothing new.</param>
    public Bounds(Vector3 min, Vector3 max, Func<Vector3, bool>? holds = null)
    {
        if (!(min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z)) throw new ArgumentException($"No room lies between {min} and {max}.", nameof(max));
        (Min, Max, this.holds) = (min, max, holds);
    }

    /// <summary>Several boxes in one, such as a passage that winds down and the hall at its end.</summary>
    public static Bounds Of(params (Vector3 Min, Vector3 Max)[] boxes)
    {
        ArgumentOutOfRangeException.ThrowIfZero(boxes.Length);
        return new Bounds(boxes.Select(box => box.Min).Aggregate(Vector3.Min), boxes.Select(box => box.Max).Aggregate(Vector3.Max), point =>
        {
            foreach ((Vector3 min, Vector3 max) in boxes)
                if (Between(point, min, max)) return true;
            return false;
        });
    }

    public Vector3 Min { get; }
    public Vector3 Max { get; }

    public bool Holds(Vector3 point) => Between(point, Min, Max) && (holds is null || holds(point));

    private static bool Between(Vector3 point, Vector3 min, Vector3 max) => Vector3.Clamp(point, min, max) == point;
}
