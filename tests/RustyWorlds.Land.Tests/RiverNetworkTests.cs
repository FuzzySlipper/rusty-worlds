namespace RustyWorlds.Land.Tests;

/// <summary>One network of rivers for a whole large map, which pieces of land made later all take their rivers from.</summary>
public class RiverNetworkTests
{
    private static readonly LandMap Map = HighRange.Make(1, size: 128_000);
    private static readonly RiverNetwork Network = HighRange.Rivers(Map);
    private static readonly LandGrid Grid = Network.Grid;

    [Fact]
    public void Rivers_cross_the_land_and_never_climb()
    {
        for (int r = 0; r < Network.Paths.Count; r++)
            for (int k = 1; k < Network.Paths[r].Length; k++)
                Assert.True(Surface(Network, r, k) <= Surface(Network, r, k - 1), $"Reach {r} climbs at {Place(Network.Paths[r][k])}.");
        // The longest way that water takes from a spring, in metres.
        double longest = Enumerable.Range(0, Network.Paths.Count).Max(r => Onward(r).Sum(on => (Network.Paths[on].Length - 1) * Grid.Spacing));
        Assert.True(longest > 80_000, $"The longest river has {longest / 1000:F0} km.");
    }

    [Fact]
    public void Every_reach_goes_on_until_the_sea_a_salt_lake_or_the_border()
    {
        for (int r = 0; r < Network.Paths.Count; r++)
        {
            int end = Network.Paths[Onward(r).Last()][^1];
            (double x, double z) = (Grid.X(end), Grid.Z(end));
            // Low land by the coast may lie under the sea's level here and not on the map: a lagoon.
            Assert.True(Grid.IsEdge(end) || Network.Elevation[end] < 2 || Map.Lakes.Any(lake => lake.Closed && lake.Nodes.Contains(Map.Fields.Grid.Nearest(x, z))),
                $"The water of reach {r} is gone at {Place(end)}.");
        }
    }

    [Fact]
    public void Two_pieces_of_land_draw_the_same_river()
    {
        // In the wet west, where brooks and rivers cross the line between the two.
        const double Line = -36_000;
        Rivers west = Network.Within(Line - 16_000, -16_000, Line, 16_000), east = Network.Within(Line, -16_000, Line + 16_000, 16_000);
        int met = 0;
        for (double z = -15_900; z < 15_900; z += 2)
        {
            NearRiver? river = west.Nearest(Line, z);
            Assert.Equal(river, east.Nearest(Line, z));
            if (river is not { InChannel: true } at) continue;
            met++;
            // By the network's own number, so that what a game keeps about a river holds in both.
            Assert.Contains(Network.Line(at.Reach), p => Math.Abs(p.X - Line) < 50 && Math.Abs(p.Z - z) < 50);
        }
        Assert.True(met > 0, "No river crosses the line.");
    }

    [Fact]
    public void Rivers_run_into_a_lake_at_its_level()
    {
        Lake[] lakes = [.. Map.Lakes.Where(lake => !lake.Closed)];
        Assert.NotEmpty(lakes);
        int inside = 0;
        foreach (int node in Network.Paths.SelectMany(path => path))
            if (Map.LakeAt(Grid.X(node), Grid.Z(node)) is { Closed: false } lake && Map.WithoutRivers(Grid.X(node), Grid.Z(node)).InLake)
            {
                inside++;
                Assert.True(Network.Elevation[node] <= (float)lake.Level, $"A river stands {Network.Elevation[node] - lake.Level:F1} m above the lake at {Place(node)}.");
            }
        Assert.True(inside > 0, "No river enters a lake.");
    }

    [Fact]
    public void A_river_that_crosses_a_lake_is_one_reach_before_it_one_in_it_and_one_after_it()
    {
        int LakeOf(int node) => Map.Lakes.FirstOrDefault(lake => lake.Nodes.Contains(Map.Fields.Grid.Nearest(Grid.X(node), Grid.Z(node))))?.Id ?? -1;
        int entered = 0, left = 0;
        foreach (int[] path in Network.Paths)
        {
            int[] lakes = [.. path.Select(LakeOf)];
            // Only an end may be somewhere else than the rest, and the reach before or after shares that node.
            Assert.True(lakes[1..^1].Distinct().Count() < 2, $"A reach goes on across a shore near {Place(path[0])}.");
            if (lakes[^1] >= 0 && lakes[0] < 0) entered++;
            if (lakes[0] >= 0 && lakes[^1] < 0) left++;
        }
        Assert.True(entered > 0 && left > 0, $"{entered} reaches enter a lake and {left} leave one.");
    }

    [Fact]
    public void A_great_river_lies_in_a_valley_and_not_in_a_slot()
    {
        double steepest = HighRange.Fine.Valleys.SteepestSide;
        int deep = 0;
        foreach (int node in Network.Paths.SelectMany(path => path).Distinct())
        {
            if (Network.Discharge[node] * Grid.NodeArea < 20 || Network.Elevation[node] < 3) continue;
            double below = Map.WithoutRivers(Grid.X(node), Grid.Z(node)).Elevation - Network.Elevation[node];
            if (below > 80) deep++;
            for (int k = 0; k < 4; k++)
                if (Grid.Neighbour(node, k) is >= 0 and int beside)
                    Assert.True(Network.Elevation[beside] - Network.Elevation[node] <= steepest * Grid.Spacing + 1, $"A wall of {Network.Elevation[beside] - Network.Elevation[node]:F0} m at {Place(node)}.");
        }
        Assert.True(deep > 20, $"Only {deep} places lie deep.");
    }

    [Fact]
    public void Rivers_can_be_lowered_and_none_climbs_after()
    {
        int reach = Enumerable.Range(0, Network.Paths.Count).First(r => Onward(r).Count() > 6 && Network.Paths[r].Length > 6);
        Dictionary<int, double> canyon = Network.Paths[reach].Skip(2).Take(3).ToDictionary(node => node, _ => 60.0);
        RiverNetwork lowered = Network.Lowered(canyon);
        Assert.All(canyon.Keys, node => Assert.True(lowered.Elevation[node] <= Network.Elevation[node] - 59));
        for (int r = 0; r < lowered.Paths.Count; r++)
            for (int k = 1; k < lowered.Paths[r].Length; k++) Assert.True(Surface(lowered, r, k) <= Surface(lowered, r, k - 1), $"Reach {r} climbs.");
        // Nothing but that river has changed.
        HashSet<int> river = [.. Onward(reach).SelectMany(r => Network.Paths[r])];
        Assert.All(Enumerable.Range(0, Grid.Count).Where(i => lowered.Elevation[i] != Network.Elevation[i]), i => Assert.Contains(i, river));
    }

    [Fact]
    public void A_tool_can_draw_a_reach_from_its_points_alone()
    {
        for (int reach = 0; reach < 20; reach++)
            Assert.Equal(Network.Line(reach),
                RiverLine.Wind(Grid.Spacing, Rivers.Points(Grid, Network.Paths[reach], Network.Elevation, Network.Discharge, Map.Heights.WaterLevel, Map.Water), Map.Water, RiverNetwork.BendSeed(Map.Seed), reach));
    }

    [Fact]
    public void A_dry_stretch_keeps_its_bed()
    {
        int reach = Enumerable.Range(0, Network.Paths.Count).First(r => Network.Paths[r].Length > 12);
        int[] path = Network.Paths[reach];
        bool[] dry = new bool[Grid.Count];
        foreach (int node in path[4..8]) dry[node] = true;
        RiverPoint[] line = Network.Dried(dry).Line(reach);
        Rivers river = new([line], Map.Water);
        double Full(int k) => line.Where(p => Math.Abs(p.X - Grid.X(path[k])) + Math.Abs(p.Z - Grid.Z(path[k])) < 250).Select(p => river.Nearest(p.X, p.Z)!.Value.Full).Min();
        Assert.Equal((1, 0, 1), (Full(1), Full(6), Full(10)));
        // It winds as it did, and it dwindles and doesn't end at a wall of water.
        Assert.Equal(Network.Line(reach), line.Select(p => p with { Wet = 1 }));
        Assert.Contains(line, p => river.Nearest(p.X, p.Z) is { Full: > 0.2 and < 0.8 } at && at.WaterSurface < at.Surface && at.WaterSurface > at.Surface - at.Depth);
    }

    [Fact]
    public void A_dwindling_river_has_water_in_the_middle_of_its_bed_and_none_on_its_sides()
    {
        Ground high = new(150, 0.5, 0.5, 0.8, 1);
        NearRiver At(double distance, double full) => new(3, distance, Surface: 100, HalfWidth: 10, Depth: 4, Bank: 5, DownX: 1, DownZ: 0, full);

        // A quarter full, its water stands 3 m below the brim and 5 m to either side.
        Ground side = Map.Cut(high, At(8, 0.25)), middle = Map.Cut(high, At(2, 0.25));
        Assert.Equal((false, -1, 0.0, 0.0), (side.InRiver, side.Reach, side.FlowX, side.FlowZ));
        Assert.Equal((98.56, 0.0, 0.0), (side.Elevation, side.Rock, side.Uneven));
        Assert.Equal((97.0, 3), (middle.RiverSurface, middle.Reach));
        Assert.True(middle.Elevation < middle.RiverSurface && middle.FlowX > 0);
        Assert.Equal((false, true), (Map.Cut(high, At(5.01, 0.25)).InRiver, Map.Cut(high, At(4.99, 0.25)).InRiver));

        // The bed is the same however much water there is.
        Assert.Equal(side.Elevation, Map.Cut(high, At(8, 1)).Elevation);
        Assert.Equal((true, false), (Map.Cut(high, At(9.99, 1)).InRiver, Map.Cut(high, At(0, 0)).InRiver));
    }

    [Fact]
    public void A_recipe_can_lay_a_canal_and_keep_rivers_shallow()
    {
        LandMap map = HighRange.Make(2, size: 64_000);
        List<int> canal = [];
        RiverNetwork shallow = RiverNetwork.Make(map, HighRange.Fine, depth: (x, z, most) => z < 0 ? Math.Min(most, 3) : most).Network;
        RiverNetwork plain = RiverNetwork.Make(map, HighRange.Fine).Network, dug = RiverNetwork.Make(map, HighRange.Fine, before: (grid, height, outlet) =>
        {
            // From inland to the sea in the east, falling a little with each step.
            int row = grid.Segments / 2 * grid.Side;
            for (int x = grid.Segments / 2; !outlet[row + x]; x++)
            {
                height[row + x] = 6 - 0.01 * canal.Count;
                canal.Add(row + x);
            }
        }).Network;
        Assert.True(canal.Count > 40);
        // Water that has found the canal stays in it, but for the last steps, where the sea may be nearer aside.
        Assert.All(canal.Skip(5).SkipLast(3).Zip(canal.Skip(6)), step => Assert.True(dug.Discharge[step.Second] > dug.Discharge[step.First]));

        // How deep the larger rivers lie below the map's land, on average.
        double Deep(RiverNetwork network, bool north) => network.Paths.SelectMany(path => path)
            .Where(i => network.Discharge[i] * network.Grid.NodeArea > 10 && (north ? network.Grid.Z(i) < -4000 : network.Grid.Z(i) > 4000))
            .Average(i => map.WithoutRivers(network.Grid.X(i), network.Grid.Z(i)).Elevation - network.Elevation[i]);
        Assert.True(Deep(shallow, north: true) < Deep(plain, north: true) - 3, $"{Deep(shallow, north: true):F1} m deep, and {Deep(plain, north: true):F1} m without the limit.");
        Assert.Equal(Deep(plain, north: false), Deep(shallow, north: false), 0.5);
    }

    [Fact]
    public void The_height_of_the_land_about_a_place_is_that_of_every_node_in_the_square()
    {
        LandGrid grid = LandGrid.For(size: 3000, spacing: 100);
        double[] height = [.. Enumerable.Range(0, grid.Count).Select(i => 100 * LandNoise.Unit(9, i, 0))];
        double[] relief = Valleys.Relief(grid, height, reach: 4);
        Assert.All(Enumerable.Range(0, grid.Count), i =>
        {
            double[] about = [.. Enumerable.Range(0, grid.Count).Where(n => Math.Abs(n % grid.Side - i % grid.Side) <= 4 && Math.Abs(n / grid.Side - i / grid.Side) <= 4).Select(n => height[n])];
            Assert.Equal(about.Max() - about.Min(), relief[i]);
        });
    }

    [Fact]
    public void A_river_cuts_deeper_the_more_water_it_has_and_the_higher_the_land_about_it()
    {
        ValleySettings s = new();
        Assert.True(Valleys.Depth(relief: 600, catchment: 100, s) > 3 * Valleys.Depth(relief: 50, catchment: 100, s));
        Assert.True(Valleys.Depth(relief: 600, catchment: 1000, s) > Valleys.Depth(relief: 600, catchment: 20, s));
        Assert.Equal(s.Deepest, Valleys.Depth(relief: 9000, catchment: 1e6, s));
        Assert.Equal(0, Valleys.Depth(relief: 600, catchment: 100, s with { Share = 0 }));
    }

    /// <summary>A reach and all that its water runs on through.</summary>
    private static IEnumerable<int> Onward(int reach)
    {
        for (int r = reach; r >= 0; r = Network.Downstream[r]) yield return r;
    }

    private static float Surface(RiverNetwork network, int reach, int k) => network.Elevation[network.Paths[reach][k]];

    private static string Place(int node) => $"{Grid.X(node):F0}, {Grid.Z(node):F0}";
}
