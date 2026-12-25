namespace RustyWorlds.Land;

/// <summary>Which lakes are dug, for land of 4 to 16 km. Lengths are in metres, catchments in square kilometres.</summary>
public sealed record LakeSettings
{
    /// <summary>How many valleys are drowned, on which rivers, on how hard rock and from which height on.</summary>
    public int Valleys { get; init; } = 6;
    public double ValleyCatchment { get; init; } = 1.5;
    public double ValleyHardness { get; init; } = 0.3;
    public double ValleyLowest { get; init; } = 12;
    /// <summary>How far such a lake reaches up its valley and to each side, and how much higher than the sill the land it covers may be.</summary>
    public double ValleyLength { get; init; } = 500;
    public double ValleyHalfWidth { get; init; } = 130;
    public double ValleyRise { get; init; } = 30;
    public double ValleyDepth { get; init; } = 25;

    /// <summary>How many round basins are sunk, where it rains no more than this and no more than this drains through.</summary>
    public int Basins { get; init; } = 3;
    public double BasinRain { get; init; } = 0.95;
    public double BasinCatchment { get; init; } = 0.6;
    public double BasinRadius { get; init; } = 220;
    public double BasinDepth { get; init; } = 22;

    /// <summary>How far basins keep from the sea, valley lakes half as far, and any two lakes from each other.</summary>
    public double FromSea { get; init; } = 400;
    public double Apart { get; init; } = 700;
}

/// <summary>What a lake is: a long one in a drowned valley, a round one that spills, a salt one that doesn't, or a nearly dry one.</summary>
public enum LakeKind { Valley, Basin, Salt, Playa }

/// <summary>A lake, by the nodes of the grid.</summary>
/// <param name="Nodes">The nodes under water.</param>
/// <param name="Basin">Those and the nodes that would be if it were full.</param>
/// <param name="Level">Where the water stands, in metres.</param>
/// <param name="Spill">Where it would run over.</param>
/// <param name="Closed">Whether it never gets that far, because as much dries up as runs in.</param>
/// <param name="Outlet">The node it spills to, -1 if it is closed.</param>
/// <param name="Area">Square kilometres of water.</param>
/// <param name="Depth">Metres at its deepest.</param>
/// <param name="Inflow">Cubic metres a second.</param>
/// <param name="DryingUp">Metres a year.</param>
/// <param name="AreaAtLevel">How much it covers at nine levels from its bed to its spill.</param>
public sealed record Lake(int Id, LakeKind Kind, int[] Nodes, int[] Basin, double Level, double Spill, bool Closed, int Outlet, double Area, double Depth,
    double Inflow, double DryingUp, (double Level, double Area)[] AreaAtLevel);

/// <summary>
/// Lakes. Erosion leaves none, because it fills every hollow, so they are dug afterwards (<see cref="LakeBeds"/>) and only the
/// hollow is saved, in the heights. Which lakes there are and how high they stand follows from the saved fields (<see cref="Find"/>).
/// </summary>
public static class Lakes
{
    // From this many times longer than wide, a lake lies in a valley.
    private const double Long = 2;

    /// <summary>Gives filled land back the hollows that are deep enough for a lake. The shallow ones that erosion left stay filled.</summary>
    /// <param name="dug">The heights before they were filled.</param>
    public static void KeepHollows(LandGrid grid, double[] dug, double[] filled, WaterSettings water)
    {
        foreach (int[] basin in Hollows(grid, dug, filled, water))
            foreach (int i in basin) filled[i] = dug[i];
    }

    /// <summary>
    /// Works out how much water runs through each node of the finished heights, given lakes that let nothing out. Which lakes those
    /// are depends on the water that reaches them, so it goes round until both agree.
    /// </summary>
    /// <returns>The discharge, and the nodes of closed lakes, where it ends. Both are saved.</returns>
    public static (double[] Discharge, bool[] Sinks) Settle(LandGrid grid, float[] elevation, double[] rain, float[] temperature, double waterLevel, WaterSettings water)
    {
        double[] height = [.. elevation.Select(v => (double)v)];
        bool[] sinks = new bool[grid.Count];
        Flow flow = Flow.Route(grid, (double[])height.Clone(), Outlets(grid, height, sinks, waterLevel), rain);
        for (int pass = 0; pass < 4; pass++)
        {
            bool[] next = new bool[grid.Count];
            foreach (Lake lake in Find(grid, elevation, Rounded(flow.Discharge), temperature, sinks, waterLevel, water))
                if (lake.Closed)
                    foreach (int i in lake.Nodes) next[i] = true;
            if (pass > 0 && next.AsSpan().SequenceEqual(sinks)) break;
            sinks = next;
            flow = Flow.Route(grid, (double[])height.Clone(), Outlets(grid, height, sinks, waterLevel), rain);
        }
        return (flow.Discharge, sinks);
    }

    /// <summary>
    /// The lakes of finished land, from its saved fields. A basin is full unless less runs in than dries up from it when full; then it
    /// stands where the two are equal.
    /// </summary>
    public static IReadOnlyList<Lake> Find(LandGrid grid, float[] elevation, float[] discharge, float[] temperature, bool[] sinks, double waterLevel, WaterSettings water)
    {
        double[] ground = [.. elevation.Select(v => (double)v)], filled = (double[])ground.Clone();
        Flow.Fill(grid, filled, Flow.Outlets(grid, ground, waterLevel));
        double node = grid.NodeArea;
        List<Lake> lakes = [];
        foreach (int[] basin in Hollows(grid, ground, filled, water))
        {
            double spill = basin.Max(i => filled[i]), bed = basin.Min(i => ground[i]);
            double Area(double level) => basin.Count(i => ground[i] < level) * node;
            // Water that stops here arrives at several nodes, each with its own catchment. Otherwise all of it leaves through one.
            int[] stops = [.. basin.Where(i => sinks[i])];
            double catchment = (stops.Length > 0 ? stops.Sum(i => (double)discharge[i]) : basin.Max(i => discharge[i])) * node;
            double inflow = water.FlowFrom(catchment);
            double drying = water.DryingUp + (water.DryingUpInHeat * basin.Average(i => temperature[i]));
            double Lost(double level) => WaterSettings.PerSecond(drying, Area(level));
            bool closed = inflow < Lost(spill);
            double level = spill;
            if (closed)
            {
                double low = bed, high = spill;
                for (int k = 0; k < 40; k++)
                {
                    double middle = (low + high) / 2;
                    if (Lost(middle) > inflow) high = middle;
                    else low = middle;
                }
                level = low;
            }
            int[] wet = [.. basin.Where(i => ground[i] < level)];
            if (wet.Length == 0) continue;
            LakeKind kind = closed ? (Area(level) < water.PlayaShare * Area(spill) ? LakeKind.Playa : LakeKind.Salt)
                : LengthForWidth(grid, wet) >= Long ? LakeKind.Valley : LakeKind.Basin;
            (double, double)[] levels = [.. Enumerable.Range(0, 9).Select(k => bed + ((spill - bed) * k / 8)).Select(l => (l, Area(l)))];
            lakes.Add(new(lakes.Count, kind, wet, basin, level, spill, closed, closed ? -1 : SpillsTo(grid, basin, ground), Area(level), level - bed, inflow, drying, levels));
        }
        return lakes;
    }

    /// <summary>Where water leaves finished land: as <see cref="Flow.Outlets"/> has it, and in closed lakes.</summary>
    internal static bool[] Outlets(LandGrid grid, double[] height, bool[] sinks, double waterLevel)
    {
        bool[] outlet = Flow.Outlets(grid, height, waterLevel);
        for (int i = 0; i < outlet.Length; i++) outlet[i] |= sinks[i];
        return outlet;
    }

    internal static float[] Rounded(double[] values) => [.. values.Select(v => (float)v)];

    /// <summary>The hollows a fill has filled that are deep enough for a lake, each with its nodes in order.</summary>
    internal static List<int[]> Hollows(LandGrid grid, double[] ground, double[] filled, WaterSettings water)
    {
        List<int[]> hollows = [];
        bool[] seen = new bool[grid.Count];
        Queue<int> open = new();
        for (int i = 0; i < grid.Count; i++)
        {
            if (seen[i] || filled[i] - ground[i] < water.LakeShore) continue;
            List<int> hollow = [];
            open.Enqueue(i);
            seen[i] = true;
            double deepest = 0;
            while (open.TryDequeue(out int c))
            {
                hollow.Add(c);
                deepest = Math.Max(deepest, filled[c] - ground[c]);
                for (int k = 0; k < 8; k++)
                {
                    int n = grid.Neighbour(c, k);
                    if (n < 0 || seen[n] || filled[n] - ground[n] < water.LakeShore) continue;
                    seen[n] = true;
                    open.Enqueue(n);
                }
            }
            if (deepest >= water.LeastLakeDepth) hollows.Add([.. hollow.Order()]);
        }
        return hollows;
    }

    /// <summary>The lowest node beside a basin.</summary>
    private static int SpillsTo(LandGrid grid, int[] basin, double[] ground)
    {
        HashSet<int> inside = [.. basin];
        int best = -1;
        double lowest = double.MaxValue;
        foreach (int i in basin)
            for (int k = 0; k < 8; k++)
            {
                int n = grid.Neighbour(i, k);
                if (n < 0 || inside.Contains(n) || ground[n] >= lowest) continue;
                (lowest, best) = (ground[n], n);
            }
        return best;
    }

    /// <summary>How many times longer than wide a set of nodes is, by how far it spreads along its longest axis and across it.</summary>
    private static double LengthForWidth(LandGrid grid, int[] nodes)
    {
        if (nodes.Length < 3) return 1;
        double mx = nodes.Average(n => grid.X(n)), mz = nodes.Average(n => grid.Z(n));
        double xx = nodes.Average(n => Math.Pow(grid.X(n) - mx, 2)), zz = nodes.Average(n => Math.Pow(grid.Z(n) - mz, 2));
        double xz = nodes.Average(n => (grid.X(n) - mx) * (grid.Z(n) - mz));
        double mean = (xx + zz) / 2, spread = Math.Sqrt((((xx - zz) / 2) * ((xx - zz) / 2)) + (xz * xz));
        return Math.Sqrt((mean + spread) / Math.Max(mean - spread, 1e-9));
    }
}
