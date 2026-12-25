namespace RustyWorlds.Land;

/// <summary>A stretch of trail between two crossroads, places or ends, as it lies on the ground.</summary>
/// <param name="Uses">The most routes that run along any part of it. The more there are, the wider it is.</param>
public readonly record struct TrailPath(int Uses, (double X, double Z)[] Points);

/// <summary>
/// The trails as somebody on foot sees them. They leave the corners of the grid, wander a little, and are as wide as the traffic on them
/// makes them. It is worked out once from a finished <see cref="TrailNetwork"/>, and several threads can ask it.
/// </summary>
public sealed class TrailPaths
{
    // Squares of so many metres that say which pieces of a path come into them.
    private const double Square = 32;

    private readonly LandGrid grid;
    private readonly ulong seed;
    private readonly TrailPathSettings settings;
    private readonly List<TrailPath> paths = [];
    private readonly List<int[]> nodesOf = [];
    private readonly Dictionary<(int, int), (int Path, int Step)> pathOf = [];
    private readonly List<(double AX, double AZ, double BX, double BZ, double HalfWidth)> pieces = [];
    private readonly Dictionary<(int X, int Z), List<int>> near = [];

    /// <param name="seed">What the wandering comes from.</param>
    public TrailPaths(TrailNetwork network, ulong seed, TrailPathSettings settings)
    {
        (Network, grid, this.seed, this.settings) = (network, network.Grid, seed, settings);
        HashSet<int> places = [.. network.Places.Values], seen = [];
        SortedDictionary<int, List<int>> beside = [];
        foreach ((int a, int b, _) in network.Steps.OrderBy(step => step.A).ThenBy(step => step.B))
        {
            Of(a).Add(b);
            Of(b).Add(a);
        }
        foreach ((int node, List<int> next) in beside)
            if (Ends(node))
                foreach (int n in next) Follow(node, n);
        // What is left goes round and round and has no end.
        foreach ((int node, List<int> next) in beside)
            foreach (int n in next) Follow(node, n);

        List<int> Of(int node) => beside.TryGetValue(node, out List<int>? list) ? list : beside[node] = [];
        bool Ends(int node) => beside[node].Count != 2 || places.Contains(node);

        void Follow(int start, int first)
        {
            if (pathOf.ContainsKey(Step(start, first))) return;
            List<int> nodes = [start, first];
            int uses = network.Uses(start, first);
            for (int from = start, at = first; !Ends(at) && at != start;)
            {
                int on = beside[at][0] == from ? beside[at][1] : beside[at][0];
                uses = Math.Max(uses, network.Uses(at, on));
                nodes.Add(on);
                (from, at) = (at, on);
            }
            Add([.. nodes], uses);
        }
    }

    /// <summary>The trails that these paths show.</summary>
    public TrailNetwork Network { get; }

    public IReadOnlyList<TrailPath> Paths => paths;

    /// <summary>Half a path's width in metres where so many routes run along it.</summary>
    public double HalfWidth(int uses) => Math.Min(settings.Widest, settings.HalfWidth + settings.HalfWidthPerRoute * Math.Max(0, uses - 1));

    /// <summary>Whether a square metre is trodden earth, by its middle.</summary>
    public bool IsTrodden(double x, double z)
    {
        if (!near.TryGetValue((SquareOf(x), SquareOf(z)), out List<int>? pieces)) return false;
        double share = 1 - settings.Ragged * LandNoise.Unit(seed, (long)Math.Floor(x), (long)Math.Floor(z));
        foreach (int i in pieces)
        {
            (double ax, double az, double bx, double bz, double half) = this.pieces[i];
            double dx = bx - ax, dz = bz - az, squared = dx * dx + dz * dz;
            double along = squared > 0 ? Math.Clamp(((x - ax) * dx + (z - az) * dz) / squared, 0, 1) : 0;
            double offX = x - ax - dx * along, offZ = z - az - dz * along, reach = half * share;
            if (offX * offX + offZ * offZ <= reach * reach) return true;
        }
        return false;
    }

    /// <summary>The way along the paths for somebody who follows a route, or a part of one, from its first node to its last.</summary>
    public (double X, double Z)[] Along(IReadOnlyList<int> nodes)
    {
        List<(double X, double Z)> way = [];
        if (nodes.Count == 1) way.Add(At(nodes[0]));
        for (int i = 0; i + 1 < nodes.Count;)
        {
            if (!pathOf.TryGetValue(Step(nodes[i], nodes[i + 1]), out (int Path, int Step) on))
            {
                Append(At(nodes[i]));
                Append(At(nodes[++i]));
                continue;
            }
            int[] chain = nodesOf[on.Path];
            (double X, double Z)[] points = paths[on.Path].Points;
            bool forward = chain[on.Step] == nodes[i] && chain[on.Step + 1] == nodes[i + 1];
            int turn = forward ? 1 : -1, first = forward ? on.Step : on.Step + 1, last = first + turn;
            i++;
            while (i + 1 < nodes.Count && last + turn >= 0 && last + turn < chain.Length && chain[last + turn] == nodes[i + 1]) (last, i) = (last + turn, i + 1);

            int start = PointOf(first), end = PointOf(last);
            for (int p = start; ; p += start <= end ? 1 : -1)
            {
                Append(points[p]);
                if (p == end) break;
            }

            // Which point stands for a node of the path. Smoothing makes several of each but the two ends, and the nearest of its own is
            // taken: a path that goes round has its first node twice, and one that turns back can come close to another of its nodes.
            int PointOf(int step)
            {
                if (step == 0) return 0;
                if (step == chain.Length - 1) return points.Length - 1;
                int each = 1 << settings.Smoothings;
                return Nearest(points, (step - 1) * each + 1, step * each, At(chain[step]));
            }
        }
        return [.. way];

        void Append((double X, double Z) point)
        {
            if (way.Count == 0 || Math.Abs(way[^1].X - point.X) > 1e-9 || Math.Abs(way[^1].Z - point.Z) > 1e-9) way.Add(point);
        }
    }

    private static int Nearest((double X, double Z)[] points, int from, int until, (double X, double Z) to)
    {
        int nearest = from;
        double least = double.PositiveInfinity;
        for (int i = from; i <= until; i++)
        {
            double squared = (points[i].X - to.X) * (points[i].X - to.X) + (points[i].Z - to.Z) * (points[i].Z - to.Z);
            if (squared < least) (nearest, least) = (i, squared);
        }
        return nearest;
    }

    private void Add(int[] nodes, int uses)
    {
        (double X, double Z)[] points = [.. nodes.Select(At)];
        for (int i = 0; i < settings.Smoothings; i++) points = CutCorners(points);
        points = Wander(points);
        for (int i = 0; i + 1 < nodes.Length; i++) pathOf[Step(nodes[i], nodes[i + 1])] = (paths.Count, i);
        paths.Add(new(uses, points));
        nodesOf.Add(nodes);
        double half = HalfWidth(uses);
        for (int i = 0; i + 1 < points.Length; i++)
        {
            ((double ax, double az), (double bx, double bz)) = (points[i], points[i + 1]);
            for (int z = SquareOf(Math.Min(az, bz) - half); z <= SquareOf(Math.Max(az, bz) + half); z++)
                for (int x = SquareOf(Math.Min(ax, bx) - half); x <= SquareOf(Math.Max(ax, bx) + half); x++)
                    (near.TryGetValue((x, z), out List<int>? list) ? list : near[(x, z)] = []).Add(pieces.Count);
            pieces.Add((ax, az, bx, bz, half));
        }
    }

    /// <summary>Replaces each corner by a point a quarter of the way to either neighbour (Chaikin, 1974). The ends stay, so that paths still meet.</summary>
    private static (double X, double Z)[] CutCorners((double X, double Z)[] points)
    {
        if (points.Length < 3) return points;
        List<(double X, double Z)> cut = [points[0]];
        for (int i = 0; i + 1 < points.Length; i++)
        {
            ((double ax, double az), (double bx, double bz)) = (points[i], points[i + 1]);
            if (i > 0) cut.Add((0.75 * ax + 0.25 * bx, 0.75 * az + 0.25 * bz));
            if (i + 2 < points.Length) cut.Add((0.25 * ax + 0.75 * bx, 0.25 * az + 0.75 * bz));
        }
        cut.Add(points[^1]);
        return [.. cut];
    }

    /// <summary>Moves each point to one side of the path, near its ends less and less.</summary>
    private (double X, double Z)[] Wander((double X, double Z)[] points)
    {
        if (points.Length < 3) return points;
        double[] along = new double[points.Length];
        for (int i = 1; i < points.Length; i++)
        {
            double dx = points[i].X - points[i - 1].X, dz = points[i].Z - points[i - 1].Z;
            along[i] = along[i - 1] + Math.Sqrt(dx * dx + dz * dz);
        }
        (double X, double Z)[] moved = [.. points];
        for (int i = 1; i + 1 < points.Length; i++)
        {
            double dx = points[i + 1].X - points[i - 1].X, dz = points[i + 1].Z - points[i - 1].Z, length = Math.Sqrt(dx * dx + dz * dz);
            if (length <= 0) continue;
            double share = Math.Clamp(Math.Min(along[i], along[^1] - along[i]) / settings.Straight, 0, 1);
            double aside = settings.Strays * share * (2 * Wave(points[i].X, points[i].Z) - 1);
            moved[i] = (points[i].X - dz / length * aside, points[i].Z + dx / length * aside);
        }
        return moved;
    }

    /// <summary>A number from 0 to 1 that changes slowly from place to place.</summary>
    private double Wave(double x, double z)
    {
        double wide = settings.StraysOver;
        long cx = (long)Math.Floor(x / wide), cz = (long)Math.Floor(z / wide);
        double across = LandNoise.Smooth((x - cx * wide) / wide), down = LandNoise.Smooth((z - cz * wide) / wide);
        double near = Between(LandNoise.Unit(seed, cx, cz), LandNoise.Unit(seed, cx + 1, cz), across);
        return Between(near, Between(LandNoise.Unit(seed, cx, cz + 1), LandNoise.Unit(seed, cx + 1, cz + 1), across), down);

        static double Between(double a, double b, double share) => a + (b - a) * share;
    }

    private (double X, double Z) At(int node) => (grid.X(node), grid.Z(node));

    private static (int, int) Step(int a, int b) => a < b ? (a, b) : (b, a);

    private static int SquareOf(double metres) => (int)Math.Floor(metres / Square);
}
