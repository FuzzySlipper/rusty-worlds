namespace RustyWorlds.Land.Tests;

/// <summary>What a recipe can decide by itself within a step: the finer coast, the rain, the weather's units, the rock along rivers, and where no lake is.</summary>
public class OwnStepsTests
{
    private const ulong Seed = 3;
    private static readonly LandGrid Grid = LandGrid.For(size: 6400, spacing: 100);

    [Fact]
    public void A_recipe_can_ask_how_far_each_node_is_from_the_shore()
    {
        bool[] sea = new bool[Grid.Count];
        for (int row = 0; row < Grid.Side; row++) sea[row * Grid.Side] = true;
        sea[Grid.Nearest(1000, 0)] = true;
        double[] metres = Grid.DistanceFrom(sea);
        Assert.Equal(0, metres[Grid.Nearest(1000, 0)]);
        Assert.Equal(300, metres[Grid.Nearest(1300, 0)]);
        // From node to node, so it is a little longer than as the crow flies.
        Assert.Equal(200 * Math.Sqrt(2) + 100, metres[Grid.Nearest(1300, 200)], 1e-9);
        Assert.Equal(500, metres[Grid.Nearest(-2700, 2000)], 1e-9);
        Assert.All(Grid.DistanceFrom(new bool[Grid.Count]), d => Assert.Equal(double.PositiveInfinity, d));
    }

    [Fact]
    public void A_hollow_fills_to_its_rim_and_all_rain_leaves_the_land()
    {
        // A valley with a hollow in its middle, open in the west only.
        double[] height = [.. Nodes(Grid).Select(i => 10 + Math.Abs(Grid.X(i)) / 100 - 5 * Math.Exp(-(Grid.X(i) * Grid.X(i) + Grid.Z(i) * Grid.Z(i)) / 20_000))];
        bool[] outlet = [.. Nodes(Grid).Select(i => i % Grid.Side == 0)];
        Flow flow = Flow.Route(Grid, height, outlet, [.. Enumerable.Repeat(1.0, Grid.Count)]);
        Assert.All(Nodes(Grid), i => Assert.True(outlet[i] || height[flow.Receiver[i]] < height[i], $"Water stops at {Grid.X(i)}, {Grid.Z(i)}."));
        Assert.Equal(Grid.Count, Nodes(Grid).Where(i => outlet[i]).Sum(i => flow.Discharge[i]), 1e-6);
    }

    [Fact]
    public void A_salt_lake_takes_in_all_the_water_that_stops_in_its_basin()
    {
        // A wide bowl with a high rim, and two places in it where much water stops.
        LandGrid grid = LandGrid.For(size: 16_000, spacing: 1000);
        float[] elevation = [.. Nodes(grid).Select(i => grid.IsEdge(i) ? 0 : (float)(50 + 450 * Math.Min(1, (grid.X(i) * grid.X(i) + grid.Z(i) * grid.Z(i)) / 36e6)))];
        float[] discharge = [.. Enumerable.Repeat(1f, grid.Count)], hot = [.. discharge];
        bool[] sinks = new bool[grid.Count], one = new bool[grid.Count];
        int west = grid.Nearest(-1000, 0), east = grid.Nearest(1000, 0);
        discharge[west] = discharge[east] = 10;
        sinks[west] = sinks[east] = one[west] = true;
        WaterSettings water = new();
        Lake Find(bool[] at) => Assert.Single(Lakes.Find(grid, elevation, discharge, hot, at, waterLevel: 2, water));
        (Lake both, Lake half) = (Find(sinks), Find(one));
        Assert.True(both.Closed);
        Assert.Equal((water.FlowFrom(20), water.FlowFrom(10)), (both.Inflow, half.Inflow));
        // It stands where it loses as much as it gets, as nearly as whole nodes allow.
        double Lost(double area) => both.DryingUp * area * 1e6 / (365.25 * 24 * 3600);
        Assert.InRange(both.Inflow, Lost(both.Area - 1), Lost(both.Area + 1));
        Assert.True(both.Area > half.Area);
    }

    [Fact]
    public void The_finer_grid_can_have_a_coast_of_its_own()
    {
        LandGrid fine = LandGrid.For(size: 6400, spacing: 50);
        Relief coarse = Block(_ => .5);
        // A bay that is narrower than the coarse grid's steps, and an island where the coarse land has sea.
        bool[] sea = [.. Nodes(fine).Select(i => fine.X(i) > 2000 && Math.Abs(fine.Z(i)) > 300 || Math.Abs(fine.Z(i) - 1000) < 40 && fine.X(i) > 0)];
        Relief relief = Relief.Refine(coarse, fine, Seed, new(), sea);
        Assert.Equal(sea, relief.Sea);
        Assert.Equal(sea, relief.Outlet);
        Assert.All(Nodes(fine), i => Assert.True(sea[i] ? relief.Height[i] < 0 : relief.Height[i] >= 0, $"{relief.Height[i]} at {fine.X(i)}, {fine.Z(i)}."));
    }

    [Fact]
    public void Great_rivers_cut_through_a_hard_range_and_its_ridges_stand()
    {
        // A range of hard rock from north to south between the land and the sea in the east.
        bool Hard(int i) => Grid.X(i) is > 500 and < 1500;
        double[] Range(double soften)
        {
            Relief relief = Block(i => Hard(i) ? 1 : .1);
            Erosion.Evolve(relief, h => [.. h.Select(_ => 1.0)], steps: 60, rainEvery: 60, new() { RiversSoften = soften, SoftensFrom = .5, SoftensInFull = 5 });
            return [.. Nodes(Grid).Where(Hard).Select(i => relief.Height[i]).Order()];
        }
        double[] before = Range(0), after = Range(.9);
        Assert.True(after[0] < before[0] * .7, $"The deepest valley lies at {after[0]:F1}, and at {before[0]:F1} without.");
        Assert.InRange(after[^1] / before[^1], .9, 1.05);
    }

    [Fact]
    public void Country_gets_the_share_of_its_rain_that_was_asked_for()
    {
        double[] height = [.. Nodes(Grid).Select(i => 100.0)];
        bool[] sea = new bool[Grid.Count];
        Climate climate = new(Seed, new());
        double[] share = [.. Nodes(Grid).Select(i => Grid.Z(i) < 0 ? .5 : 1)];
        double[] rain = climate.Rainfall(Grid, height, sea), less = climate.Rainfall(Grid, height, sea, share);
        Assert.All(Nodes(Grid), i => Assert.Equal(Math.Max(.15, rain[i] * share[i]), less[i], 1e-9));
    }

    /// <summary>A mountain far down the wind is no business of a place at the west coast.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void In_real_weather_a_place_has_its_own_whatever_stands_elsewhere(bool real)
    {
        Climate climate = new(Seed, new() { WindToward = 0, RainSpread = 0, Real = real ? new() : null });
        bool[] sea = [.. Nodes(Grid).Select(i => Grid.X(i) < -2500)];
        (double[] Rain, double[] Damp, double Warm) Weather(double mountain)
        {
            double[] height = [.. Nodes(Grid).Select(i => sea[i] ? 0 : Grid.X(i) > 2000 ? mountain : 200 + 100 * Math.Sin(Grid.X(i) / 300))];
            double[] rain = climate.Rainfall(Grid, height, sea, metres: true);
            double[] warm = [.. Nodes(Grid).Select(i => climate.Temperature(Grid.X(i), Grid.Z(i), Grid.Radius, height[i], height.Max()))];
            return (rain, climate.Moisture(rain, sea, warm), warm[Grid.Nearest(-1000, 0)]);
        }
        var low = Weather(400);
        var high = Weather(2500);
        int[] west = [.. Nodes(Grid).Where(i => Grid.X(i) < 1500)];
        Assert.Equal(real, west.All(i => low.Rain[i] == high.Rain[i]));
        Assert.Equal(real, west.All(i => low.Damp[i] == high.Damp[i]));
        Assert.Equal(real, low.Warm == high.Warm);
        // It is weather, and not the same number everywhere.
        Assert.True(west.Where(i => !sea[i]).Select(i => high.Damp[i]).Distinct().Count() > 100);
    }

    [Fact]
    public void Real_weather_needs_heights_in_metres()
    {
        double[] height = [.. Nodes(Grid).Select(i => 5 + Math.Sin(Grid.X(i) / 300))];
        double[] Rain(RealWeather? real) => new Climate(Seed, new() { Real = real }).Rainfall(Grid, height, new bool[Grid.Count]);
        Assert.Equal(Rain(null), Rain(new()));
    }

    [Fact]
    public void Snow_falls_where_it_is_cold()
    {
        Climate climate = new(Seed, new());
        Assert.Equal((1, 0), (climate.SnowShare(.1), climate.SnowShare(.5)));
        Assert.InRange(climate.SnowShare(.3), .4, .6);
    }

    [Fact]
    public void A_recipe_can_say_how_many_metres_its_units_are()
    {
        Relief relief = Block(_ => .5);
        HeightSettings metres = new();
        double[] height = Heights.InMetres(relief, metres, scale: 3);
        Assert.All(Nodes(Grid).Where(i => !relief.Sea[i]), i => Assert.Equal(2.6 + 3 * relief.Height[i], height[i], 1e-9));
    }

    [Fact]
    public void A_small_world_can_have_real_weather()
    {
        LandFields Make(double rainOfOne) => SmallWorld.Make(5, 4096, new() { Climate = new() { Real = new() { RainOfOne = rainOfOne } } });
        LandFields dry = Make(.3), wet = Make(.1);
        Assert.True(wet.Moisture.Average() > dry.Moisture.Average() + .1, $"{wet.Moisture.Average():F2} and {dry.Moisture.Average():F2}.");
        Assert.True(wet.Discharge.Max() > dry.Discharge.Max() * 1.5);
    }

    [Fact]
    public void A_recipe_can_say_where_no_basin_may_lie()
    {
        LakeSettings dry = new() { Basins = 4, BasinRain = 9, BasinCatchment = 99, BasinRadius = 420, FromSea = 300, Apart = 900 };
        // The country in the south stays as it is.
        bool[] kept = [.. Nodes(Grid).Select(i => Grid.Z(i) > 0)];
        (int Made, double[] Before, double[] After) Dig(Func<int, IEnumerable<int>, bool>? may)
        {
            Relief relief = Block(_ => .5);
            double[] height = Heights.InMetres(relief, new() { Peak = 100 }), before = [.. height];
            return (new LakeBeds(relief, height, [.. height.Select(_ => 1.0)], new(), Seed).SinkBasins(dry, may), before, height);
        }
        int Changed((int, double[] Before, double[] After) dug) => Nodes(Grid).Count(i => kept[i] && dug.Before[i] != dug.After[i]);

        Assert.Equal(0, Dig((_, _) => false).Made);
        var whole = Dig((_, nodes) => !nodes.Any(i => kept[i]));
        Assert.Equal((4, 0), (whole.Made, Changed(whole)));
        // Asking for the middle alone lets one reach across.
        int row = Grid.Nearest(0, -100) / Grid.Side;
        var middle = Dig((i, _) => i / Grid.Side == row);
        Assert.True(middle.Made > 0 && Changed(middle) > 0);
    }

    private static IEnumerable<int> Nodes(LandGrid grid) => Enumerable.Range(0, grid.Count);

    /// <summary>Land that rises all alike, with the sea along the east.</summary>
    private static Relief Block(Func<int, double> hardness)
    {
        double[] land = [.. Nodes(Grid).Select(i => Math.Clamp((2500 - Grid.X(i)) / 500, -1, 1))];
        return Relief.Start(Grid, Seed, new(land, [.. land.Select(_ => .5)], SeaSides: [false, true, false, false]), [.. Nodes(Grid).Select(hardness)], new());
    }
}
