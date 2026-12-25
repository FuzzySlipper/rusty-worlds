using System.Numerics;
using RustyWorlds.Land;

namespace Crossroads.Island;

/// <summary>
/// The spots on an island that are worth a name: all along its coast, its lakes and its rivers, on dry ground beside the water, and
/// the spot with the best view, where one begins. They are found once, when the island is made.
/// </summary>
internal sealed class IslandPlaces
{
    /// <summary>What one can stand on beside the water is no steeper than this, and lies at least so far above it.</summary>
    private const double Steepest = .5, Dry = .15;

    private readonly IslandLand land;

    internal IslandPlaces(IslandLand land)
    {
        this.land = land;
        LandGrid grid = land.Grid;
        float[] height = land.Map.Fields.Elevation;
        double sea = IslandLand.Sea;
        // A shore runs between two neighbouring nodes of which one lies under water.
        Coast = [.. Between(i => height[i] < sea, _ => sea)];
        Dictionary<int, double> level = [];
        foreach (Lake lake in land.Map.Lakes)
            foreach (int i in lake.Nodes) level[i] = lake.Level;
        Lakes = [.. Between(level.ContainsKey, i => level[i])];
        Rivers = [.. Banks()];

        IEnumerable<Vector3> Between(Func<int, bool> under, Func<int, double> stands)
        {
            for (int i = 0; i < grid.Count; i++)
                for (int way = 0; way < 4; way++)
                    if (grid.Neighbour(i, way) is >= 0 and int other && under(i) && !under(other) && height[other] >= sea
                        && Shore(grid.X(i), grid.Z(i), grid.X(other), grid.Z(other), stands(i)) is Vector3 shore) yield return shore;
        }
    }

    internal Vector3[] Coast { get; }
    internal Vector3[] Lakes { get; }
    internal Vector3[] Rivers { get; }

    /// <summary>The nearest of some spots, or null when there are none.</summary>
    internal static Vector3? Nearest(Vector3[] spots, Vector3 to)
    {
        Vector3? nearest = null;
        float least = float.PositiveInfinity;
        foreach (Vector3 spot in spots)
        {
            float far = Vector2.DistanceSquared(new(spot.X, spot.Z), new(to.X, to.Z));
            if (far < least) (nearest, least) = (spot, far);
        }
        return nearest;
    }

    /// <summary>The first dry spot on the way from a point in the water to one on land, if one can stand there.</summary>
    private Vector3? Shore(double fromX, double fromZ, double toX, double toZ, double level)
    {
        double wet = 0, dry = 1;
        while (dry - wet > .01)
        {
            double middle = (wet + dry) / 2;
            if (land.Height(fromX + (toX - fromX) * middle, fromZ + (toZ - fromZ) * middle) > level + Dry) dry = middle;
            else wet = middle;
        }
        double x = fromX + (toX - fromX) * dry, z = fromZ + (toZ - fromZ) * dry;
        return Stands(x, z) ? land.On(x, z) : null;
    }

    /// <summary>Spots a step from a river's edge, on both sides and every few metres.</summary>
    private IEnumerable<Vector3> Banks()
    {
        const int every = 3;
        foreach (RiverPoint[] reach in land.Map.Rivers.Reaches)
            for (int p = 0; p + 1 < reach.Length; p += every)
            {
                (RiverPoint at, RiverPoint next) = (reach[p], reach[p + 1]);
                double x = next.X - at.X, z = next.Z - at.Z, length = Math.Sqrt(x * x + z * z);
                if (length < .01 || at.Surface < IslandLand.Sea + .2) continue;
                foreach (double side in (double[])[-1, 1])
                {
                    double off = side * (at.HalfWidth + 1) / length;
                    if (Stands(at.X - z * off, at.Z + x * off)) yield return land.On(at.X - z * off, at.Z + x * off);
                }
            }
    }

    /// <summary>Whether a spot is dry, no steeper than somebody can stand on, and can be walked to.</summary>
    private bool Stands(double x, double z) => land.Depth(x, z) < 0 && Rise(x, z, 1) <= Steepest && land.Ways.Reaches(x, z);

    /// <summary>How much the ground rises or falls about a spot at most, for each metre.</summary>
    private double Rise(double x, double z, double about)
    {
        double here = land.Height(x, z), most = 0;
        for (int way = 0; way < 8; way++)
        {
            (double sin, double cos) = Math.SinCos(way * Math.PI / 4);
            most = Math.Max(most, Math.Abs(land.Height(x + sin * about, z + cos * about) - here) / about);
        }
        return most;
    }

    /// <summary>
    /// The level spot from which most of the island and its water can be seen over the woods, and which way to look for that. It isn't
    /// the top of the highest mountain, for the way down from there would be long, and it isn't far from a river, a lake and the coast.
    /// </summary>
    internal (Vector3 Feet, float Yaw) Outlook()
    {
        const double eyes = 1.65, lowest = 12, highest = 90, level = .12, step = 60, far = 2400, near = 350, tooFar = 1200, open = 100;
        const int ways = 24;
        LandGrid grid = land.Grid;
        float[] height = land.Map.Fields.Elevation;
        List<int> spots = [];
        for (int i = 0; i < grid.Count; i++)
        {
            if (height[i] < IslandLand.Sea + lowest || height[i] > IslandLand.Sea + highest || grid.IsEdge(i)) continue;
            double x = grid.X(i), z = grid.Z(i);
            if (land.Depth(x, z) < -.3 && Rise(x, z, 1.5) < level && Rise(x, z, 12) < level * 1.5 && land.Ways.Reaches(x, z)) spots.Add(i);
        }
        float[] top = new float[grid.Count];
        for (int i = 0; i < grid.Count; i++) top[i] = height[i] + (height[i] < IslandLand.Sea ? 0 : (float)land.Plants.Hides(grid.X(i), grid.Z(i)));
        // The number of an island's level spots differs, and only so many are tried.
        int every = Math.Max(1, spots.Count / 300);
        (double Seen, int At, int Way) best = (-1, grid.Nearest(0, 0), 0);
        double[] seen = new double[ways];
        for (int n = 0; n < spots.Count; n += every)
        {
            double x = grid.X(spots[n]), z = grid.Z(spots[n]), eye = land.Height(x, z) + eyes, worth = 1;
            foreach (Vector3[] water in (Vector3[][])[Rivers, Lakes, Coast])
                if (Nearest(water, new((float)x, 0, (float)z)) is Vector3 spot) worth *= 1.1 - LandNoise.Ease(near, tooFar, Vector2.Distance(new(spot.X, spot.Z), new((float)x, (float)z)));
            // One begins under the open sky rather than in the midst of a wood.
            for (int way = 0; way < 8; way++)
            {
                (double sin, double cos) = Math.SinCos(way * Math.Tau / 8);
                if (land.Plants.Hides(x + sin * open, z - cos * open) > 0) worth *= .9;
            }
            for (int way = 0; way < ways; way++)
            {
                (double sin, double cos) = Math.SinCos(way * Math.Tau / ways);
                (double highestSo, double sum) = (double.NegativeInfinity, 0);
                for (double gone = step; gone <= far; gone += step)
                {
                    double ground = Math.Max(IslandLand.Sea, grid.Between(top, x + sin * gone, z - cos * gone));
                    double rises = (ground - eye) / gone;
                    if (rises < highestSo) continue;
                    // Land with hills on it is more to look at than so much sea.
                    sum += ground > IslandLand.Sea ? 1 : .45;
                    highestSo = rises;
                }
                seen[way] = sum;
            }
            for (int way = 0; way < ways; way++)
            {
                double about = 0;
                for (int beside = -2; beside <= 2; beside++) about += seen[(way + beside + ways) % ways];
                if (about * worth > best.Seen) best = (about * worth, spots[n], way);
            }
        }
        // Yaw 0 looks north, which is -Z, and a quarter turn looks east.
        return (land.On(grid.X(best.At), grid.Z(best.At)), (float)Math.IEEERemainder(best.Way * Math.Tau / ways, Math.Tau));
    }
}
