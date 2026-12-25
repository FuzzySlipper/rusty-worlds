namespace RustyWorlds.Land;

/// <summary>
/// All rivers and brooks of a large map, traced once over the whole of it on a finer grid. Pieces of land made later, each by itself,
/// take their rivers from here, so a river goes on where it left the last piece. Only a river's path is kept, and its winding line is
/// drawn when somebody asks.
/// </summary>
public sealed class RiverNetwork
{
    // Squares of this many metres that say which reaches come near them, and how far a winding river may stray from its path.
    private const double Square = 2048, Strays = 256;
    // Finer land follows the filled floor from so many metres of filling on, and in full from the second.
    private const double FollowsFrom = 0.5, Follows = 3;
    private const ulong BendSalt = 0x2545F4914F6CDD1DUL;

    private readonly LandMap map;
    private readonly WaterSettings water;
    private readonly IReadOnlyList<int[]> paths;
    private readonly bool[]? dry;
    private readonly Dictionary<(int X, int Z), List<int>> near;

    private RiverNetwork(LandMap map, FineLandSettings settings, LandGrid grid, float[] elevation, float[] discharge, float[] raised, IReadOnlyList<int[]> paths)
    {
        (this.map, Settings, Grid, Elevation, Discharge, Raised, this.paths) = (map, settings, grid, elevation, discharge, raised, paths);
        water = map.Water with { RiverFrom = settings.RiverFrom };
        Dictionary<int, int> from = [];
        for (int r = 0; r < paths.Count; r++) from[paths[r][0]] = r;
        Downstream = [.. paths.Select((path, r) => from.TryGetValue(path[^1], out int next) && next != r ? next : -1)];

        near = [];
        for (int r = 0; r < paths.Count; r++)
        {
            HashSet<(int, int)> squares = [];
            foreach (int node in paths[r])
            {
                (double x, double z) = (grid.X(node), grid.Z(node));
                for (int sz = SquareOf(z - Strays); sz <= SquareOf(z + Strays); sz++)
                    for (int sx = SquareOf(x - Strays); sx <= SquareOf(x + Strays); sx++) squares.Add((sx, sz));
            }
            foreach ((int, int) square in squares)
            {
                if (!near.TryGetValue(square, out List<int>? list)) near[square] = list = [];
                list.Add(r);
            }
        }
    }

    /// <summary>The same rivers with other heights, or with stretches that are dry.</summary>
    private RiverNetwork(RiverNetwork other, float[] elevation, bool[]? dry)
    {
        (map, water, paths, near) = (other.map, other.water, other.paths, other.near);
        (Settings, Grid, Discharge, Raised, Downstream) = (other.Settings, other.Grid, other.Discharge, other.Raised, other.Downstream);
        (Elevation, this.dry) = (elevation, dry);
    }

    /// <summary>The map whose rivers these are.</summary>
    public LandMap Map => map;
    public FineLandSettings Settings { get; }
    public LandGrid Grid { get; }
    /// <summary>The land at each node, all hollows filled. Where a river runs, that is its water's surface.</summary>
    public float[] Elevation { get; }
    /// <summary>The rain of each node and of all above it.</summary>
    public float[] Discharge { get; }
    /// <summary>How far each node was filled up so that its water could go on, in metres.</summary>
    public float[] Raised { get; }
    /// <summary>The nodes of each reach from its top down. A reach ends at a confluence, at a lake's shore or in the sea, and a number here is its name everywhere.</summary>
    public IReadOnlyList<int[]> Paths => paths;
    /// <summary>The reach that each runs on into, or -1.</summary>
    public IReadOnlyList<int> Downstream { get; }

    /// <summary>
    /// Traces the rivers of a map. For land of 550 km that is a grid of nearly five million points, so it takes a while and a gigabyte
    /// of memory, most of which it gives back.
    /// </summary>
    /// <param name="cutting">How much harder than elsewhere water cuts at a place, for example where snow melts. The rivers carry no more for it.</param>
    /// <param name="depth">
    /// How far rivers may cut below the map's land at a place, from its x, its z and what the settings allow there. They may always lie as
    /// deep as the hills about them are high.
    /// </param>
    /// <param name="before">Changes the heights before the water looks for its way, for example to lay a canal. It gets the grid, the heights, and which nodes keep theirs because water leaves the land there.</param>
    /// <returns>The network, and where the water of every node goes. That is large, so keep it only if you need it.</returns>
    public static (RiverNetwork Network, Flow Flow) Make(LandMap map, FineLandSettings s, Func<Ground, double>? cutting = null,
        Func<double, double, double, double>? depth = null, Action<LandGrid, double[], bool[]>? before = null)
    {
        LandGrid grid = LandGrid.For(map.Fields.Grid.Radius * 2, s.NetworkSpacing, most: int.MaxValue), coarse = map.Fields.Grid;
        (double[] height, double[] untouched, bool[] outlet, double[] rain) = Wear(map, grid, s, cutting, depth);
        before?.Invoke(grid, height, outlet);
        Flow.Fill(grid, height, outlet);
        // Over the heights as they are kept, or else a rounded river might climb.
        Flow flow = Flow.Route(grid, [.. height.Select(h => (double)(float)h)], outlet, rain);
        LowerToLakes(map, grid, flow, height, untouched);

        float[] elevation = Lakes.Rounded(height), discharge = Lakes.Rounded(flow.Discharge);
        float[] raised = [.. height.Select((h, i) => (float)Math.Max(0, h - untouched[i]))];
        Dictionary<int, int> lakeOf = [];
        foreach (Lake lake in map.Lakes)
            foreach (int node in lake.Nodes) lakeOf[node] = lake.Id;
        List<int[]> paths = Rivers.Paths(grid, flow, elevation, discharge, map.Heights.WaterLevel, map.Water with { RiverFrom = s.RiverFrom });
        return (new(map, s, grid, elevation, discharge, raised, SplitAtLakes(paths, i => lakeOf.GetValueOrDefault(coarse.Nearest(grid.X(i), grid.Z(i)), -1))), flow);
    }

    /// <summary>The land on the network's grid with its valleys cut and opened, and as it was before that.</summary>
    private static (double[] Height, double[] Untouched, bool[] Outlet, double[] Rain) Wear(LandMap map, LandGrid grid, FineLandSettings s,
        Func<Ground, double>? cutting, Func<double, double, double, double>? depth)
    {
        (Relief relief, double[] land, double[] cut, double[] rain, double[] wearing) = Begin(map, grid, s, cutting);
        double[] untouched = [.. relief.Height];
        double[] catchment = Erosion.Evolve(relief, _ => wearing, s.NetworkSteps, s.NetworkSteps, s.NetworkErosion).Discharge;
        for (int i = 0; i < grid.Count; i++) catchment[i] *= grid.NodeArea;
        CutValleys(map.Heights, relief, land, cut, catchment, s.Valleys, depth);
        return (relief.Height, untouched, relief.Outlet, rain);
    }

    private static (Relief Relief, double[] Land, double[] Cut, double[] Rain, double[] Wearing) Begin(LandMap map, LandGrid grid, FineLandSettings s, Func<Ground, double>? cutting)
    {
        int octaves = FineLand.OctavesFor(grid.Spacing, s);
        double[] land = new double[grid.Count], cut = new double[grid.Count], rain = new double[grid.Count], wearing = cutting is null ? rain : new double[grid.Count];
        Relief relief = new(grid);
        LandGrid coarse = map.Fields.Grid;
        HashSet<int> closed = [.. map.Lakes.Where(lake => lake.Closed).SelectMany(lake => lake.Nodes)];
        Parallel.For(0, grid.Count, i =>
        {
            (double x, double z) = (grid.X(i), grid.Z(i));
            (relief.Height[i], cut[i], Ground at) = FineLand.At(map, x, z, octaves, s);
            land[i] = at.Elevation;
            relief.Sea[i] = at.Elevation < map.Heights.WaterLevel;
            relief.Outlet[i] = relief.Sea[i] || grid.IsEdge(i) || closed.Count > 0 && closed.Contains(coarse.Nearest(x, z));
            relief.Hardness[i] = Math.Clamp(coarse.Between(map.Fields.Hardness, x, z), 0, 1);
            rain[i] = FineLand.Rain(at, s);
            if (cutting is not null) wearing[i] = rain[i] * cutting(at);
        });
        return (relief, land, cut, rain, wearing);
    }

    /// <summary>Keeps the eroded rivers from lying too deep below the map's land, and opens a valley about each.</summary>
    /// <param name="cut">How deep they may lie by the hills alone, and how high those are.</param>
    private static void CutValleys(HeightSettings heights, Relief relief, double[] land, double[] cut, double[] catchment, ValleySettings s, Func<double, double, double, double>? depth)
    {
        LandGrid grid = relief.Grid;
        double[] height = relief.Height, side = [.. cut.Select(rough => Valleys.Side(rough, s) * s.NetworkSide)];
        bool[] outlet = relief.Outlet;
        if (s.Share > 0)
        {
            double[] about = Valleys.Relief(grid, land, (int)Math.Round(s.ReliefReach / grid.Spacing));
            for (int i = 0; i < grid.Count; i++)
            {
                double most = Valleys.Depth(about[i], catchment[i], s);
                cut[i] = Math.Max(cut[i], depth?.Invoke(grid.X(i), grid.Z(i), most) ?? most);
            }
        }
        for (int i = 0; i < grid.Count; i++)
            if (!outlet[i]) height[i] = Math.Clamp(FineLand.Within(height[i], land[i], cut[i]), heights.Lowest, heights.Ceiling - 1);
        if (s.Share <= 0) return;
        double[] open = Valleys.Open(grid, [.. height.Select((h, i) => !outlet[i] && catchment[i] >= s.OpensFrom ? h : double.NaN)], side);
        for (int i = 0; i < grid.Count; i++)
            if (!outlet[i] && open[i] < height[i]) height[i] = Math.Max(heights.Lowest, open[i]);
    }

    /// <summary>The same rivers lowered by so many metres at some nodes, as in a canyon. What lies below them is lowered along, so that no water climbs.</summary>
    public RiverNetwork Lowered(IReadOnlyDictionary<int, double> metres)
    {
        float[] elevation = [.. Elevation];
        foreach ((int node, double by) in metres) elevation[node] = (float)Math.Max(map.Heights.Lowest, elevation[node] - by);
        int[] waiting = new int[paths.Count];
        foreach (int next in Downstream)
            if (next >= 0) waiting[next]++;
        bool[] touched = [.. paths.Select(path => path.Any(metres.ContainsKey))];
        // Each reach after all that run into it.
        Queue<int> ready = new(Enumerable.Range(0, paths.Count).Where(r => waiting[r] == 0));
        while (ready.TryDequeue(out int r))
        {
            int[] path = paths[r];
            for (int k = 1; touched[r] && k < path.Length; k++) elevation[path[k]] = Math.Min(elevation[path[k]], elevation[path[k - 1]]);
            int next = Downstream[r];
            if (next < 0) continue;
            touched[next] |= touched[r];
            if (--waiting[next] == 0) ready.Enqueue(next);
        }
        return new(this, elevation, dry);
    }

    /// <summary>The same rivers with a bed and no water at some nodes, as where a stream dries up or sinks into the ground.</summary>
    public RiverNetwork Dried(bool[] nodes) => new(this, Elevation, nodes);

    /// <summary>The numbers of the reaches that may come into a rectangle, in order.</summary>
    public IReadOnlyCollection<int> Near(double west, double north, double east, double south)
    {
        SortedSet<int> found = [];
        for (int z = SquareOf(north); z <= SquareOf(south); z++)
            for (int x = SquareOf(west); x <= SquareOf(east); x++)
                if (near.TryGetValue((x, z), out List<int>? list)) found.UnionWith(list);
        return found;
    }

    /// <summary>
    /// What the bends of a network's lines come from, together with each reach's number. A tool that has kept a reach's points can draw its
    /// line with <see cref="RiverLine.Wind"/> without the network.
    /// </summary>
    /// <param name="seed">The seed of the <see cref="LandMap"/>.</param>
    public static ulong BendSeed(ulong seed) => seed ^ BendSalt;

    /// <summary>A reach as the winding line it runs along. It is worked out anew each time, and always the same.</summary>
    public RiverPoint[] Line(int reach) =>
        RiverLine.Wind(Grid.Spacing, Rivers.Points(Grid, paths[reach], Elevation, Discharge, map.Heights.WaterLevel, water, dry), water, BendSeed(map.Seed), reach);

    /// <summary>The rivers that may come into a rectangle. Their reaches keep the network's numbers.</summary>
    public Rivers Within(double west, double north, double east, double south)
    {
        IReadOnlyCollection<int> reaches = Near(west, north, east, south);
        return new(reaches.Select(Line), water, [.. reaches]);
    }

    /// <summary>
    /// How high the network's land was filled up at a place, and how much of that finer land should follow, 0 to 1. Finer land that kept a
    /// hollow would leave the river that crosses it on a dam. It rises to the filled floor, as if the river had laid down its mud there.
    /// </summary>
    internal (double Height, double Share) Filled(double x, double z)
    {
        double gx = Math.Clamp((x + Grid.Radius) / Grid.Spacing, 0, Grid.Segments), gz = Math.Clamp((z + Grid.Radius) / Grid.Spacing, 0, Grid.Segments);
        int ix = Math.Min((int)gx, Grid.Segments - 1), iz = Math.Min((int)gz, Grid.Segments - 1), corner = iz * Grid.Side + ix;
        double raised = Between(Raised);
        return raised <= FollowsFrom ? (double.NegativeInfinity, 0) : (Between(Elevation), LandNoise.Ease(FollowsFrom, Follows, raised));

        // The differences are in single precision, as the heights are.
        double Between(float[] field)
        {
            double near = field[corner] + ((field[corner + 1] - field[corner]) * (gx - ix));
            double far = field[corner + Grid.Side] + ((field[corner + Grid.Side + 1] - field[corner + Grid.Side]) * (gx - ix));
            return near + ((far - near) * (gz - iz));
        }
    }

    /// <summary>
    /// Filling the finer land can raise the water of a lake above the level the map found for it, and rivers would cross the lake on
    /// top of its water. They come down to the lake, and its outflow cuts down to its level.
    /// </summary>
    private static void LowerToLakes(LandMap map, LandGrid grid, Flow flow, double[] height, double[] untouched)
    {
        if (map.Lakes.All(lake => lake.Closed)) return;
        for (int i = 0; i < grid.Count; i++)
        {
            (double x, double z) = (grid.X(i), grid.Z(i));
            if (map.LakeAt(x, z) is not { Closed: false } lake || height[i] <= lake.Level) continue;
            // On dry ground beside the lake a brook follows the land down to the water.
            height[i] = map.Smooth(x, z).Elevation < lake.Level ? lake.Level : Math.Max(lake.Level, Math.Min(height[i], untouched[i]));
        }
        for (int n = grid.Count - 1; n >= 0; n--)
        {
            int i = flow.Order[n], to = flow.Receiver[i];
            if (to != Flow.Leaves && height[to] > height[i]) height[to] = height[i];
        }
    }

    /// <summary>Ends reaches where they enter a lake and begins them where they leave it. The node there belongs to both.</summary>
    private static List<int[]> SplitAtLakes(List<int[]> paths, Func<int, int> lakeAt)
    {
        List<int[]> split = [];
        foreach (int[] path in paths)
        {
            int start = 0;
            for (int k = 1; k < path.Length; k++)
            {
                int before = lakeAt(path[k - 1]), after = lakeAt(path[k]);
                if (before == after) continue;
                // The last node in the lake it leaves, and the first in the one it enters.
                if (before >= 0 && k - 1 > start) { split.Add(path[start..k]); start = k - 1; }
                if (after >= 0 && k > start) { split.Add(path[start..(k + 1)]); start = k; }
            }
            if (path.Length - start >= 2) split.Add(path[start..]);
        }
        return split;
    }

    private static int SquareOf(double v) => (int)Math.Floor(v / Square);
}
