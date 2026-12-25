using Xunit.Abstractions;

namespace RustyWorlds.Land.Tests;

/// <summary>A game can draw its own land with the same steps, and gets rivers and lakes that go with the drawing.</summary>
public class OwnRecipeTests(ITestOutputHelper output)
{
    private static readonly LandMap Island = CrescentIsland.Make(5);

    [Fact]
    public void The_land_is_where_it_was_drawn()
    {
        LandGrid grid = Island.Fields.Grid;
        Assert.All(Enumerable.Range(0, grid.Count).Where(grid.IsEdge), i => Assert.True(Island.Fields.Elevation[i] < 2, $"Land at the border, {grid.X(i)}, {grid.Z(i)}."));
        Assert.True(Island.At(-1500, 1500).Elevation < 2, "No sea in the bay.");
        Assert.True(Island.At(1000, 1500).Elevation > 60, $"No mountains beside the bay, only {Island.At(1000, 1500).Elevation:F0} m.");
    }

    [Fact]
    public void The_lake_that_was_asked_for_is_there()
    {
        Ground lake = Island.At(CrescentIsland.LakeX, CrescentIsland.LakeZ);
        Assert.True(lake.InLake);
        Assert.True(lake.LakeSurface - lake.Elevation > 10, $"Only {lake.LakeSurface - lake.Elevation:F1} m deep.");
        Assert.True(Island.Lakes.Count > 1, "No valley was drowned.");
    }

    [Fact]
    public void A_picture_of_it_can_be_drawn_from_its_grid()
    {
        LandGrid grid = Island.Fields.Grid;
        Ground[] nodes = [.. Enumerable.Range(0, grid.Count).Select(Island.AtNode)];
        Assert.Equal(Island.Fields.Elevation.Select(v => (double)v), nodes.Select(land => land.Elevation));
        Assert.Contains(nodes, land => land.InLake);
        // As the land between them, which is smoothed: at a node it is close to it.
        Assert.All(Enumerable.Range(0, grid.Count).Where(i => Math.Abs(grid.X(i)) < 3000 && Math.Abs(grid.Z(i)) < 3000), i =>
        {
            Ground smooth = Island.WithoutRivers(grid.X(i), grid.Z(i));
            Assert.True(Math.Abs(smooth.Rock - nodes[i].Rock) < 0.6 && Math.Abs(smooth.Uneven - nodes[i].Uneven) < 0.7, $"{smooth} at a node, and {nodes[i]} in the picture.");
            // A lake reaches the places beside its hollow too, where its shore runs.
            Assert.True(smooth.LakeSurface >= nodes[i].LakeSurface);
        });
    }

    [Fact]
    public void Rivers_never_climb()
    {
        Assert.NotEmpty(Island.Rivers.Reaches);
        foreach (RiverPoint[] reach in Island.Rivers.Reaches)
            for (int k = 1; k < reach.Length; k++)
                Assert.True(reach[k].Surface <= reach[k - 1].Surface + 1e-6, $"Climbs at {reach[k].X:F0}, {reach[k].Z:F0}: {reach[k - 1].Surface} to {reach[k].Surface}.");
    }

    [Fact]
    public void A_recipe_can_leave_the_banks_in_a_lake_as_they_were()
    {
        LandMap island = CrescentIsland.Make(2), left = new(island.Fields, island.Seed, island.Heights, island.Water with { BanksRunOut = 0 }, new());
        int walls = 0;
        for (double z = -3000; z <= 3000; z += 10)
            for (double x = -3000; x <= 3000; x += 10)
            {
                (Ground ends, Ground goesOn) = (island.At(x, z), left.At(x, z));
                if (ends == goesOn) continue;
                walls++;
                Ground bed = island.WithoutRivers(x, z);
                Assert.True(bed.Elevation < Math.Max(island.Heights.WaterLevel, bed.LakeSurface), $"The dry land at {x}, {z} changed: {ends} and {goesOn}.");
                Assert.True(goesOn.Elevation > ends.Elevation && ends.Elevation >= bed.Elevation - 1e-9, $"{goesOn.Elevation} and {ends.Elevation} over a bed at {bed.Elevation}.");
            }
        Assert.True(walls > 50, $"Only {walls} places differ.");
    }

    /// <summary>
    /// A river comes down to the sea and to a lake over the last of the shore. Where the land without it is under their water it stands as
    /// high as they do, so that no edge is seen where the one becomes the other, and it still has water in its bed up to there.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_river_meets_a_lake_and_the_sea_at_their_level(ulong seed)
    {
        LandMap island = CrescentIsland.Make(seed), left = new(island.Fields, island.Seed, island.Heights, island.Water with { LevelsOut = 0 }, new());
        (int mouths, double highest, double steepest, double leans) = (0, 0, 0, 0);
        foreach (RiverPoint[] reach in island.Rivers.Reaches)
        {
            (double before, bool wasOut) = (double.NaN, true);
            for (int k = 1; k < reach.Length; k++)
                for (double t = 0; t < 1; t += .02)
                {
                    (double x, double z) = (reach[k - 1].X + (reach[k].X - reach[k - 1].X) * t, reach[k - 1].Z + (reach[k].Z - reach[k - 1].Z) * t);
                    (Ground bed, Ground here) = (island.WithoutRivers(x, z), island.At(x, z));
                    double still = Math.Max(island.Heights.WaterLevel, bed.LakeSurface);
                    bool isOut = bed.Elevation <= still;
                    if (isOut) Assert.True(here.RiverSurface <= still + 1e-9, $"The river stands {here.RiverSurface - still:F2} m above the water it has come to at {x:F0}, {z:F0}.");
                    if (isOut && !wasOut)
                    {
                        mouths++;
                        highest = Math.Max(highest, left.At(x, z).RiverSurface - still);
                    }
                    Assert.True(Math.Max(still, here.RiverSurface) > here.Elevation + .2, $"The river runs dry at {x:F0}, {z:F0}.");
                    double away = Math.Sqrt(Math.Pow(reach[k].X - reach[k - 1].X, 2) + Math.Pow(reach[k].Z - reach[k - 1].Z, 2)) * .02;
                    if (away > .05 && !double.IsNaN(before)) steepest = Math.Max(steepest, (here.RiverSurface - before) / away);
                    if (away > .001)
                    {
                        // Its water lies level across the bed, also where the shore is steep and runs slantwise.
                        double half = .9 * Math.Min(reach[k - 1].HalfWidth, reach[k].HalfWidth);
                        (double toX, double toZ) = ((reach[k].Z - reach[k - 1].Z) * .02 / away * half, (reach[k - 1].X - reach[k].X) * .02 / away * half);
                        double lean = Math.Abs(island.At(x + toX, z + toZ).RiverSurface - island.At(x - toX, z - toZ).RiverSurface);
                        if (lean < double.PositiveInfinity) leans = Math.Max(leans, lean);
                    }
                    (before, wasOut) = (here.RiverSurface, isOut);
                }
        }
        output.WriteLine($"{mouths} mouths, at the highest {highest:F2} m before, climbs {steepest:F4} at most, leans {leans:F3} m at most");
        Assert.True(mouths > 3 && highest > .2, $"{mouths} mouths, and none was more than {highest:F2} m too high before.");
        Assert.InRange(steepest, 0, .02);
        Assert.InRange(leans, 0, .15);
    }

    /// <summary>
    /// The land between nodes never lies higher than the highest of the sixteen about it. So where those all lie deep under a lake
    /// there is water everywhere, also beside a river that runs through: its banks don't go on as walls from shore to shore.
    /// </summary>
    [Fact]
    public void No_bank_rises_out_of_a_lake()
    {
        LandMap island = CrescentIsland.Make(2);
        LandGrid grid = island.Fields.Grid;
        int beside = 0;
        for (int node = 0; node < grid.Count; node++)
        {
            (double x, double z) = (grid.X(node), grid.Z(node));
            double level = island.At(x + grid.Spacing / 2, z + grid.Spacing / 2).LakeSurface;
            if (double.IsNegativeInfinity(level) || !Enumerable.Range(0, 16).All(k => island.Fields.Elevation[node + (k / 4 - 1) * grid.Side + k % 4 - 1] < level - 1)) continue;
            for (double south = 1; south < grid.Spacing; south += 2)
                for (double east = 1; east < grid.Spacing; east += 2)
                {
                    if (island.Rivers.Nearest(x + east, z + south) is not { InChannel: false }) continue;
                    beside++;
                    Assert.True(island.At(x + east, z + south).Elevation < level, $"Dry at {x + east:F0}, {z + south:F0}, where the water stands at {level:F1} m.");
                }
        }
        Assert.True(beside > 1000, $"Looked at only {beside} places beside a river.");
    }
}
