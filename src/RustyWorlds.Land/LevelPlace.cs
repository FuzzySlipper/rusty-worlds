namespace RustyWorlds.Land;

/// <summary>A rectangle of land, in metres.</summary>
public readonly record struct LandRectangle(double West, double North, double East, double South);

/// <summary>
/// Ground that lies level, such as a town's. It is a rectangle with round corners, and a round place is one that is all corner. Beyond its edge the
/// ground eases into the land.
/// </summary>
/// <param name="Name">The game's word for it.</param>
/// <param name="HalfLength">With <paramref name="HalfWidth"/>, how far its straight part goes from the middle, without the corners.</param>
/// <param name="Turn">Which way its length points, in radians: 0 is east, and a quarter turn is south.</param>
/// <param name="Corner">How far it goes beyond that straight part on all sides, in metres.</param>
/// <param name="Skirt">Over how many metres the ground beyond the edge comes back to the land.</param>
public sealed record LevelPlace(string Name, double X, double Z, double HalfLength, double HalfWidth, double Turn, double Corner, double Height, double Skirt)
{
    public static LevelPlace Round(string name, double x, double z, double radius, double height, double skirt) => new(name, x, z, 0, 0, 0, radius, height, skirt);

    /// <param name="length">From side to side the way it is turned, in metres.</param>
    /// <param name="width">From side to side across that.</param>
    public static LevelPlace Rectangle(string name, double x, double z, double length, double width, double turn, double height, double skirt) =>
        new(name, x, z, length / 2, width / 2, turn, 0, height, skirt);

    /// <summary>How far a point lies outside its edge, in metres. It is 0 or less on the place itself.</summary>
    public double Outside(double x, double z) => new Shape(this).Outside(x, z);

    /// <summary>
    /// The line of a road from the middle of one place to the middle of another. A route's first node is rarely at a place's middle, and
    /// a road that went to the middle first and then to that node would double back. So whatever part of the line lies in either place is
    /// left out, and the road goes straight between the middle and where the line comes out.
    /// </summary>
    public static (double X, double Z)[] Join(LevelPlace from, IReadOnlyList<(double X, double Z)> line, LevelPlace to)
    {
        int first = 0, last = line.Count - 1;
        for (int i = 0; i < line.Count; i++)
            if (from.Outside(line[i].X, line[i].Z) <= 0) first = i + 1;
        for (int i = line.Count - 1; i >= first; i--)
            if (to.Outside(line[i].X, line[i].Z) <= 0) last = i - 1;
        List<(double X, double Z)> joined = [(from.X, from.Z)];
        for (int i = first; i <= last; i++) joined.Add(line[i]);
        joined.Add((to.X, to.Z));
        return [.. joined];
    }

    internal LandRectangle Reach(double beyond)
    {
        double most = Corner + Skirt + beyond, cos = Math.Abs(Math.Cos(Turn)), sin = Math.Abs(Math.Sin(Turn));
        double x = HalfLength * cos + HalfWidth * sin + most, z = HalfLength * sin + HalfWidth * cos + most;
        return new(X - x, Z - z, X + x, Z + z);
    }

    /// <summary>The same place with its turn worked out.</summary>
    internal readonly struct Shape(LevelPlace place)
    {
        private readonly double cos = Math.Cos(place.Turn), sin = Math.Sin(place.Turn);

        internal LevelPlace Place => place;

        internal double Outside(double x, double z)
        {
            double dx = x - place.X, dz = z - place.Z;
            double along = Math.Abs(dx * cos + dz * sin) - place.HalfLength, across = Math.Abs(dz * cos - dx * sin) - place.HalfWidth;
            if (along <= 0 && across <= 0) return Math.Max(along, across) - place.Corner;
            (along, across) = (Math.Max(0, along), Math.Max(0, across));
            return Math.Sqrt(along * along + across * across) - place.Corner;
        }
    }
}
