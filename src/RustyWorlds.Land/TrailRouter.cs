namespace RustyWorlds.Land;

/// <summary>A place that trails run to.</summary>
/// <param name="Name">Its own among all places.</param>
public readonly record struct TrailPlace(string Name, double X, double Z);

/// <summary>
/// Lays trails between places, each along the way that costs least on its ground. A step along a trail that is there already costs less,
/// so later routes join earlier ones, and what is laid first decides where the main ways run.
/// </summary>
public sealed class TrailRouter
{
    /// <summary>What <see cref="TrailRoute.To"/> says when a route ends at another trail.</summary>
    public const string TrailSide = "trail";

    private readonly LandGrid grid;
    private readonly TrailGround ground;
    private readonly TrailSettings settings;
    private readonly int[] offsets, before;
    private readonly double[] cost;
    private readonly List<int> touched = [];

    public TrailRouter(TrailGround ground, TrailSettings settings)
    {
        (grid, this.ground, this.settings, Network) = (ground.Grid, ground, settings, new(ground.Grid));
        offsets = grid.Offsets();
        before = new int[grid.Count];
        cost = new double[grid.Count];
        Array.Fill(cost, double.PositiveInfinity);
    }

    public TrailNetwork Network { get; }
    public TrailGround Ground => ground;

    /// <summary>The node at which a place's trails begin: the nearest one that is open and not in a river. Null if none is near enough. It is kept.</summary>
    public int? BeginAt(TrailPlace place)
    {
        if (Network.Places.TryGetValue(place.Name, out int known)) return known;
        if (grid.NearestWhere(grid.Nearest(place.X, place.Z), i => !ground.Closed[i] && ground.Crossing[i] == TrailCrossing.None, settings.BesidePlace) is not int node) return null;
        Network.Begin(place.Name, node);
        return node;
    }

    /// <summary>Lays a trail from one place to another. Null if there is no way, or both begin at the same node.</summary>
    public TrailRoute? Link(TrailPlace from, TrailPlace to)
    {
        (int? start, int? end) = (BeginAt(from), BeginAt(to));
        return start is int a && end is int b ? Lay(from.Name, a, to.Name, b) : null;
    }

    /// <summary>
    /// Joins places to each other: each to so many of its nearest, and besides that all of them. The shortest trails are laid first, so
    /// that the long ones join them.
    /// </summary>
    public void LinkAll(IReadOnlyList<TrailPlace> places, int nearest = 2)
    {
        foreach ((TrailPlace a, TrailPlace b) in Links(places, nearest)) Link(a, b);
    }

    /// <summary>Lays a trail from a place to the nearest one that is there, and says whether it is joined to it now.</summary>
    public bool LinkToNearest(TrailPlace place)
    {
        if (BeginAt(place) is not int from) return false;
        if (Network.Arms(from) > 0) return true;
        int to = -1;
        double least = double.PositiveInfinity;
        foreach (int node in Network.Nodes)
        {
            // Another place's node that no trail has come to yet is none.
            if (Network.Arms(node) == 0) continue;
            double metres = Apart(node, from);
            if (metres < least || metres == least && node < to) (least, to) = (metres, node);
        }
        return to >= 0 && Lay(place.Name, from, TrailSide, to) is not null;
    }

    /// <summary>Which of some places <see cref="LinkAll"/> joins, in its order: by how far they are apart as the crow flies.</summary>
    public static IReadOnlyList<(TrailPlace A, TrailPlace B)> Links(IReadOnlyList<TrailPlace> places, int nearest)
    {
        HashSet<(int A, int B)> links = [];
        // All of them with the least length of trails (Prim, 1957): for each place not yet joined, the nearest that is.
        int[] by = new int[places.Count];
        double[] metres = new double[places.Count];
        for (int b = 1; b < places.Count; b++) metres[b] = Apart(0, b);
        for (int joined = 1; joined < places.Count; joined++)
        {
            int next = -1;
            for (int b = 1; b < places.Count; b++)
                if (by[b] >= 0 && (next < 0 || metres[b] < metres[next])) next = b;
            Join(by[next], next);
            by[next] = -1;
            for (int b = 1; b < places.Count; b++)
                if (by[b] >= 0 && Apart(next, b) < metres[b]) (by[b], metres[b]) = (next, Apart(next, b));
        }
        for (int a = 0; a < places.Count; a++)
            foreach (int b in Enumerable.Range(0, places.Count).Where(b => b != a).OrderBy(b => Apart(a, b)).ThenBy(b => b).Take(nearest)) Join(a, b);
        return [.. links.OrderBy(link => Apart(link.A, link.B)).ThenBy(link => link.A).ThenBy(link => link.B).Select(link => (places[link.A], places[link.B]))];

        void Join(int a, int b) => links.Add(a < b ? (a, b) : (b, a));
        double Apart(int a, int b) => Math.Sqrt((places[a].X - places[b].X) * (places[a].X - places[b].X) + (places[a].Z - places[b].Z) * (places[a].Z - places[b].Z));
    }

    /// <summary>Which nodes a trail could get to from those that are laid. A place that is chosen there can be joined to them.</summary>
    public bool[] Reachable()
    {
        bool[] reached = new bool[grid.Count];
        Queue<int> open = new(Network.Nodes.Where(node => Network.Arms(node) > 0));
        foreach (int node in open) reached[node] = true;
        while (open.TryDequeue(out int node))
            for (int k = 0; k < 8; k++)
            {
                int next = node + offsets[k];
                if (reached[next] || double.IsPositiveInfinity(ground.Step(node, next, k, settings))) continue;
                reached[next] = true;
                open.Enqueue(next);
            }
        return reached;
    }

    private TrailRoute? Lay(string from, int start, string to, int end)
    {
        if (start == end || Search(start, end) is not int[] nodes) return null;
        double length = 0;
        for (int i = 1; i < nodes.Length; i++) length += Apart(nodes[i - 1], nodes[i]);
        (int streams, int fords, int wades, int bridges) = ground.CrossingsOf(nodes);
        TrailRoute route = new(from, to, nodes, length, streams, fords, wades, bridges);
        Network.Add(route);
        return route;
    }

    /// <summary>A* over the grid. Nothing costs less than level ground on a trodden trail.</summary>
    private int[]? Search(int from, int to)
    {
        // The arrays are as large as the grid, so only what the last search changed is put back.
        foreach (int node in touched) cost[node] = double.PositiveInfinity;
        touched.Clear();
        double least = settings.Trodden * grid.Spacing;
        int side = grid.Side, tx = to % side, tz = to / side;

        PriorityQueue<int, double> open = new();
        (cost[from], before[from]) = (0, -1);
        touched.Add(from);
        open.Enqueue(from, Left(from));
        while (open.TryDequeue(out int node, out double through))
        {
            if (node == to) break;
            // It was put in again for less, and has been looked at.
            if (through - Left(node) > cost[node] + 1e-6) continue;
            for (int k = 0; k < 8; k++)
            {
                int next = node + offsets[k];
                double step = ground.Step(node, next, k, settings);
                if (double.IsPositiveInfinity(step)) continue;
                double costs = cost[node] + (Network.Uses(node, next) > 0 ? step * settings.Trodden : step);
                if (costs >= cost[next]) continue;
                if (double.IsPositiveInfinity(cost[next])) touched.Add(next);
                (cost[next], before[next]) = (costs, node);
                open.Enqueue(next, costs + Left(next));
            }
        }
        if (double.IsPositiveInfinity(cost[to])) return null;
        List<int> nodes = [];
        for (int node = to; node >= 0; node = before[node]) nodes.Add(node);
        nodes.Reverse();
        return [.. nodes];

        double Left(int node)
        {
            int dx = Math.Abs(node % side - tx), dz = Math.Abs(node / side - tz);
            return least * (Math.Max(dx, dz) + (LandGrid.StepLengths[4] - 1) * Math.Min(dx, dz));
        }
    }

    private double Apart(int a, int b) => Math.Sqrt((grid.X(a) - grid.X(b)) * (grid.X(a) - grid.X(b)) + (grid.Z(a) - grid.Z(b)) * (grid.Z(a) - grid.Z(b)));
}
