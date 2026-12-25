using System.Numerics;
using RustyWorlds.Land;

namespace Crossroads.Island;

/// <summary>
/// What it costs to walk on an island, and where nobody can: between any two spots, and between the points its land was made on, which
/// are 48 m apart. <see cref="IslandRoutes"/> finds the way from it. It is worked out once, when the island is made.
/// </summary>
internal sealed class IslandWays
{
    /// <summary>How deep a way may lead through water and how steep over land, and how far apart both are looked at, in metres.</summary>
    private const double Deepest = IslandLand.Wades - .25, Steepest = .62, Looks = 6;

    /// <summary>So many points at once are left out of a way where one can walk straight on, and it is gone over so often for that.</summary>
    private const int Straightens = 8, Passes = 8;

    /// <summary>The four points about one, as steps across and down.</summary>
    internal static readonly (int X, int Z)[] Around = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    private readonly IslandLand land;
    // What the steps across and down from each point cost, or infinity where nobody can walk.
    private readonly float[] costs;
    // Which points belong to the largest piece of land that can be walked all over.
    private readonly bool[] main;

    internal IslandWays(IslandLand land)
    {
        this.land = land;
        LandGrid grid = land.Grid;
        float[] height = land.Map.Fields.Elevation;
        costs = new float[grid.Count * 2];
        Parallel.For(0, grid.Count, i =>
        {
            for (int way = 0; way < 2; way++)
                costs[i * 2 + way] = Beside(i, way) is >= 0 and int next && height[i] >= IslandLand.Sea && height[next] >= IslandLand.Sea
                    ? Cost((grid.X(i), grid.Z(i)), (grid.X(next), grid.Z(next))) : float.PositiveInfinity;
        });
        main = Largest(grid);
    }

    /// <summary>What a step from a point to one of the four about it costs, which is the same both ways, or infinity where nobody can walk.</summary>
    internal float Step(int point, int way) =>
        way < 2 ? costs[point * 2 + way] : Beside(point, way) is >= 0 and int other ? costs[other * 2 + way - 2] : float.PositiveInfinity;

    /// <summary>The point beside another, or -1 beyond the edge.</summary>
    private int Beside(int point, int way)
    {
        LandGrid grid = land.Grid;
        (int x, int z) = (point % grid.Side + Around[way].X, point / grid.Side + Around[way].Z);
        return x < 0 || z < 0 || x >= grid.Side || z >= grid.Side ? -1 : z * grid.Side + x;
    }

    /// <summary>Whether one can walk to a spot from nearly anywhere on the island, and not only by swimming to it.</summary>
    internal bool Reaches(double x, double z)
    {
        LandGrid grid = land.Grid;
        int nearest = grid.Nearest(x, z);
        for (int k = -1; k < 8; k++)
            if ((k < 0 ? nearest : grid.Neighbour(nearest, k)) is >= 0 and int node && main[node] && !float.IsPositiveInfinity(Cost((x, z), (grid.X(node), grid.Z(node))))) return true;
        return false;
    }

    private bool[] Largest(LandGrid grid)
    {
        bool[] seen = new bool[grid.Count];
        List<int> largest = [], open = [];
        for (int i = 0; i < grid.Count; i++)
        {
            if (seen[i]) continue;
            open.Clear();
            open.Add(i);
            seen[i] = true;
            for (int n = 0; n < open.Count; n++)
                for (int way = 0; way < Around.Length; way++)
                {
                    if (float.IsPositiveInfinity(Step(open[n], way))) continue;
                    int next = Beside(open[n], way);
                    if (seen[next]) continue;
                    seen[next] = true;
                    open.Add(next);
                }
            if (open.Count > largest.Count) largest = [.. open];
        }
        bool[] all = new bool[grid.Count];
        foreach (int i in largest) all[i] = true;
        return all;
    }

    /// <summary>What a straight walk costs: its length, and more uphill, downhill and through water. Infinity where nobody can go straight.</summary>
    private float Cost(in (double X, double Z) from, in (double X, double Z) to)
    {
        double x = to.X - from.X, z = to.Z - from.Z, length = Math.Sqrt(x * x + z * z), cost = 0;
        int steps = Math.Max(1, (int)Math.Ceiling(length / Looks));
        double before = land.Height(from.X, from.Z), stride = length / steps;
        for (int n = 1; n <= steps; n++)
        {
            (double atX, double atZ) = (from.X + x * n / steps, from.Z + z * n / steps);
            double height = land.Height(atX, atZ), deep = land.Level(atX, atZ) - height, slope = Math.Abs(height - before) / Math.Max(stride, .01);
            if (deep > Deepest || slope > Steepest) return float.PositiveInfinity;
            cost += stride * (1 + 2 * slope + (deep > 0 ? 3 : 0));
            before = height;
        }
        return (float)cost;
    }

    /// <summary>Whether a point belongs to the land that can be walked all over, so that a way leads there from every other such point.</summary>
    internal bool OnMain(int point) => main[point];

    /// <summary>The point of that land which is the nearest to walk to straight from a spot, or -1.</summary>
    internal int Near(Vector2 spot)
    {
        LandGrid grid = land.Grid;
        int middle = grid.Nearest(spot.X, spot.Y), nearest = -1;
        double least = double.PositiveInfinity;
        for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
            {
                int column = middle % grid.Side + x, row = middle / grid.Side + z, node = row * grid.Side + column;
                if (column < 0 || row < 0 || column >= grid.Side || row >= grid.Side || !main[node]) continue;
                double cost = Cost((spot.X, spot.Y), (grid.X(node), grid.Z(node)));
                if (cost < least) (nearest, least) = (node, cost);
            }
        return nearest;
    }

    /// <summary>The same way without the corners of the points it was found on, wherever a straight walk is no dearer.</summary>
    internal Vector2[] Straightened(List<Vector2> points)
    {
        for (int pass = 0; pass < Passes; pass++)
        {
            List<Vector2> straight = [points[0]];
            for (int at = 0; at < points.Count - 1;)
            {
                int next = at + 1;
                float by = 0;
                for (int n = at + 1; n < points.Count && n <= at + Straightens; n++)
                {
                    by += Cost((points[n - 1].X, points[n - 1].Y), (points[n].X, points[n].Y));
                    if (Cost((points[at].X, points[at].Y), (points[n].X, points[n].Y)) <= by) next = n;
                }
                straight.Add(points[next]);
                at = next;
            }
            if (straight.Count == points.Count) break;
            points = straight;
        }
        return [.. points];
    }
}
