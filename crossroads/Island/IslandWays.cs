using System.Numerics;
using RustyWorlds.Land;
using RustyWorlds.Playing;

namespace Crossroads.Island;

/// <summary>
/// The way across the whole island, by the points its land was made on, which are 48 m apart. The grid about the player reaches only
/// so far, and wouldn't know which way round a lake is the shorter.
/// </summary>
internal sealed class IslandWays : IFarWay
{
    /// <summary>
    /// How deep a way may lead through water and how steep over land, how far apart both are looked at, how far ahead the next point
    /// is, and how far off a way one can be and still be on it, in metres.
    /// </summary>
    private const double Deepest = IslandLand.Wades - .25, Steepest = .62, Looks = 6, Ahead = 22, OnIt = 30;

    /// <summary>So many points at once are left out of a way where one can walk straight on.</summary>
    private const int Straightens = 8;

    private readonly IslandLand land;
    // What it costs to walk from each point to each of its eight neighbours, or infinity where nobody can.
    private readonly float[] costs;
    // Which points belong to the largest piece of land that can be walked all over.
    private readonly bool[] main;
    private (Vector2[] Points, Vector2 Goal)? way;

    internal IslandWays(IslandLand land)
    {
        this.land = land;
        LandGrid grid = land.Grid;
        costs = new float[grid.Count * 8];
        Parallel.For(0, grid.Count, i =>
        {
            for (int k = 0; k < 8; k++)
                costs[i * 8 + k] = grid.Neighbour(i, k) is >= 0 and int next && land.Map.Fields.Elevation[i] >= IslandLand.Sea
                    ? Cost(new(grid.X(i), grid.Z(i)), new(grid.X(next), grid.Z(next))) : float.PositiveInfinity;
        });
        main = Largest(grid);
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
        int[] piece = new int[grid.Count];
        List<int> largest = [], open = [];
        for (int i = 0; i < grid.Count; i++)
        {
            if (piece[i] != 0) continue;
            open.Clear();
            open.Add(i);
            piece[i] = i + 1;
            for (int n = 0; n < open.Count; n++)
                for (int k = 0; k < 8; k++)
                {
                    if (float.IsPositiveInfinity(costs[open[n] * 8 + k])) continue;
                    int next = grid.Neighbour(open[n], k);
                    if (piece[next] != 0) continue;
                    piece[next] = i + 1;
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

    public Vector3? Toward(Vector3 feet, Vector3 goal)
    {
        Vector2 at = new(feet.X, feet.Z), to = new(goal.X, goal.Z);
        if (way is not { } known || Vector2.Distance(known.Goal, to) > 1 || Beside(known.Points, at).Off > OnIt)
            way = Find(at, to) is Vector2[] found ? (found, to) : null;
        if (way?.Points is not Vector2[] points) return null;
        (_, int leg, float along) = Beside(points, at);
        float left = (float)Ahead;
        for (; leg + 1 < points.Length; leg++, along = 0)
        {
            float rest = Vector2.Distance(points[leg], points[leg + 1]) - along;
            if (rest >= left) return On(Vector2.Lerp(points[leg], points[leg + 1], (along + left) / (rest + along)));
            left -= rest;
        }
        return On(points[^1]);
    }

    private Vector3 On(Vector2 at) => land.On(at.X, at.Y);

    /// <summary>Where on a way a point is: how far off it, on which stretch, and how far along that.</summary>
    private static (float Off, int Leg, float Along) Beside(Vector2[] points, Vector2 at)
    {
        (float Off, int Leg, float Along) best = (float.PositiveInfinity, 0, 0);
        for (int leg = 0; leg + 1 < points.Length; leg++)
        {
            Vector2 stretch = points[leg + 1] - points[leg];
            float length = stretch.Length(), along = length < .01f ? 0 : Math.Clamp(Vector2.Dot(at - points[leg], stretch) / length, 0, length);
            float off = Vector2.Distance(at, length < .01f ? points[leg] : points[leg] + stretch * (along / length));
            if (off < best.Off) best = (off, leg, along);
        }
        return best;
    }

    /// <summary>The cheapest way between two spots, or null when none leads there over dry land and through shallow water.</summary>
    internal Vector2[]? Find(Vector2 from, Vector2 to)
    {
        LandGrid grid = land.Grid;
        (int first, int last) = (Near(from), Near(to));
        if (first < 0 || last < 0) return null;
        float[] cost = new float[grid.Count];
        int[] cameFrom = new int[grid.Count];
        Array.Fill(cost, float.PositiveInfinity);
        PriorityQueue<int, float> open = new();
        (cost[first], cameFrom[first]) = (0, -1);
        open.Enqueue(first, 0);
        while (open.TryDequeue(out int node, out float guess) && node != last)
        {
            if (guess > cost[node] + Straight(node) + .01f) continue;
            for (int k = 0; k < 8; k++)
            {
                if (costs[node * 8 + k] is var step && float.IsPositiveInfinity(step)) continue;
                int next = grid.Neighbour(node, k);
                if (cost[node] + step >= cost[next]) continue;
                (cost[next], cameFrom[next]) = (cost[node] + step, node);
                open.Enqueue(next, cost[next] + Straight(next));
            }
        }
        if (float.IsPositiveInfinity(cost[last])) return null;
        List<Vector2> points = [to];
        for (int node = last; node >= 0; node = cameFrom[node]) points.Add(At(node));
        points.Add(from);
        points.Reverse();
        return Straightened(points);

        float Straight(int node) => Vector2.Distance(At(node), At(last));
        Vector2 At(int node) => new((float)grid.X(node), (float)grid.Z(node));
    }

    /// <summary>The nearest point of the land from which one can walk straight to a spot, or -1.</summary>
    private int Near(Vector2 spot)
    {
        LandGrid grid = land.Grid;
        int middle = grid.Nearest(spot.X, spot.Y), nearest = -1;
        double least = double.PositiveInfinity;
        for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
            {
                int column = middle % grid.Side + x, row = middle / grid.Side + z, node = row * grid.Side + column;
                if (column < 0 || row < 0 || column >= grid.Side || row >= grid.Side) continue;
                double cost = Cost((spot.X, spot.Y), (grid.X(node), grid.Z(node)));
                if (cost < least) (nearest, least) = (node, cost);
            }
        return nearest;
    }

    /// <summary>The same way without the corners of the points it was found on, wherever a straight walk is no dearer.</summary>
    private Vector2[] Straightened(List<Vector2> points)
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
        return [.. straight];
    }
}
