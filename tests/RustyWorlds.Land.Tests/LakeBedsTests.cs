namespace RustyWorlds.Land.Tests;

/// <summary>Every lake that is dug says what became of it. Tried on a plain of 2 km with the sea in the west.</summary>
public class LakeBedsTests
{
    [Fact]
    public void A_lake_that_fills_is_named()
    {
        DugLake lake = Dig(new Plain(Height: 40), beds => beds.SinkAt(200, 0, radius: 200, depth: 20));
        Assert.Equal("", lake.Why);
        Assert.True(lake.Lake!.Depth > 15, $"Only {lake.Lake.Depth:F1} m deep.");
        Assert.InRange(lake.X, 184, 216);
    }

    [Fact]
    public void One_that_is_too_shallow_says_how_deep_it_would_have_to_be() =>
        Refuses(Dig(new Plain(Height: 40), beds => beds.SinkAt(200, 0, radius: 200, depth: 3)), "LeastLakeDepth asks for 8.0 m", "Dig it deeper.");

    [Fact]
    public void One_on_low_ground_asks_for_a_higher_place() =>
        Refuses(Dig(new Plain(Height: 6), beds => beds.SinkAt(200, 0, radius: 200, depth: 20)), "LeastLakeDepth asks for 8.0 m", "the whole rim stands higher");

    /// <summary>2.1 is a little less in single precision and 2.2 a little more. Either is as deep as one can dig.</summary>
    [Theory]
    [InlineData(2.1)]
    [InlineData(2.2)]
    public void One_that_is_as_deep_as_it_may_be_is_not_told_to_dig_deeper(double lowest) =>
        Refuses(Dig(new Plain(Height: 6) { Lowest = lowest }, beds => beds.SinkAt(200, 0, radius: 200, depth: 20)), "the whole rim stands higher");

    /// <summary>The finished ground is rounded, so a hollow that is just deep enough can turn out to be just too shallow.</summary>
    [Fact]
    public void One_that_lacks_a_hair_is_too_shallow_and_nothing_else()
    {
        Plain plain = new(Height: 40.1);
        static void Sink(LakeBeds beds) => beds.SinkAt(200, 0, radius: 200, depth: 20.3);
        double depth = Assert.IsType<Lake>(Dig(plain, Sink).Lake).Depth;
        for (int hair = -20; hair <= 20; hair++)
        {
            DugLake dug = Dig(plain with { LeastDepth = depth + (hair * 2e-7) }, Sink);
            if (dug.Lake is null) Refuses(dug, "Dig it deeper");
        }
    }

    [Fact]
    public void One_dug_below_the_sea_counts_as_sea() =>
        Refuses(Dig(new Plain(Height: 6) { Lowest = -2 }, beds => beds.SinkAt(200, 0, radius: 200, depth: 20)), "4.0 m below the sea's level");

    [Fact]
    public void One_in_the_sea_says_so() => Refuses(Dig(new Plain(Height: 40), beds => beds.SinkAt(-950, 0, radius: 40, depth: 20)), "The sea is there");

    [Fact]
    public void One_smaller_than_the_grid_can_show_says_so() =>
        Refuses(Dig(new Plain(Height: 40), beds => beds.SinkAt(200, 0, radius: 10, depth: 20)), "32 m apart", "a radius of 10 m may be too small");

    [Fact]
    public void One_without_rain_dries_up() => Refuses(Dig(new Plain(Height: 40) { Rain = 0 }, beds => beds.SinkAt(200, 0, radius: 200, depth: 20)), "dries up");

    [Fact]
    public void One_that_was_filled_up_again_on_purpose_says_so() =>
        Refuses(Dig(new Plain(Height: 40) { Lakes = false }, beds => beds.SinkAt(200, 0, radius: 200, depth: 20)), "told to leave no lakes");

    /// <summary>2.1 is a little less once it is saved in single precision, and ground below the sea's level holds no lake.</summary>
    [Fact]
    public void One_dug_down_to_the_sea_fills_at_any_sea_level() =>
        Assert.Equal("", Dig(new Plain(Height: 14) { Sea = 2.1 }, beds => beds.SinkAt(200, 0, radius: 200, depth: 30)).Why);

    [Fact]
    public void One_that_a_later_lake_drains_says_which()
    {
        IReadOnlyList<DugLake> lakes = DigAll(new Plain(Height: 60) { Rise = 0.1 }, beds =>
        {
            beds.SinkAt(400, 0, radius: 150, depth: 20);
            beds.SinkAt(160, 0, radius: 200, depth: 30);
        });
        Refuses(lakes[0], "The lake dug later about 160, 0 cuts into it");
        Assert.NotNull(lakes[1].Lake);
    }

    /// <summary>On so low a plain neither can be dug deep enough, whether the other is there or not. Moving them apart would mend nothing.</summary>
    [Fact]
    public void One_that_was_too_shallow_before_the_next_was_dug_does_not_blame_it()
    {
        IReadOnlyList<DugLake> lakes = DigAll(new Plain(Height: 6) { Rise = 0 }, beds =>
        {
            beds.SinkAt(400, 0, radius: 150, depth: 20);
            beds.SinkAt(200, 0, radius: 150, depth: 20);
        });
        Assert.All(lakes, lake => Refuses(lake, "Its hollow is only", "LeastLakeDepth asks for 8.0 m", "the whole rim stands higher"));
    }

    /// <summary>The second cuts into the first as well, but it lies uphill and drains nothing. The third is the one to move.</summary>
    [Fact]
    public void Of_several_later_lakes_the_one_that_drains_it_is_named()
    {
        IReadOnlyList<DugLake> lakes = DigAll(new Plain(Height: 60) { Rise = 0.1 }, beds =>
        {
            beds.SinkAt(400, 0, radius: 150, depth: 20);
            beds.SinkAt(640, 0, radius: 150, depth: 20);
            beds.SinkAt(160, 0, radius: 200, depth: 30);
        });
        Refuses(lakes[0], "The lake dug later about 160, 0 ");
    }

    [Fact]
    public void One_that_a_later_lake_covers_says_so()
    {
        IReadOnlyList<DugLake> lakes = DigAll(new Plain(Height: 40), beds =>
        {
            beds.SinkAt(200, 0, radius: 60, depth: 12);
            beds.SinkAt(200, 0, radius: 300, depth: 30);
        });
        Refuses(lakes[0], "The lake dug later about 192, 0 covers the last of its bed");
        Assert.NotNull(lakes[1].Lake);
    }

    /// <summary>The first goes down to the sea's level all over, which is as deep as digging goes. The second finds nothing to dig.</summary>
    [Fact]
    public void One_inside_a_lake_that_is_as_deep_shares_it()
    {
        IReadOnlyList<DugLake> lakes = DigAll(new Plain(Height: 14) { Rise = 0 }, beds =>
        {
            beds.SinkAt(200, 0, radius: 300, depth: 30);
            beds.SinkAt(200, 0, radius: 60, depth: 12);
        });
        Assert.NotNull(lakes[0].Lake);
        Assert.Same(lakes[0].Lake, lakes[1].Lake);
        Assert.All(lakes, lake => Assert.Empty(lake.Why));
    }

    /// <summary>The sea begins at -800, so the rim of this one reaches land and its middle doesn't.</summary>
    [Fact]
    public void One_with_its_middle_in_the_sea_never_breaks_the_check()
    {
        foreach (double radius in (double[])[20, 40, 60, 80, 120, 200])
        {
            DugLake lake = Dig(new Plain(Height: 40), beds => beds.SinkAt(-830, 0, radius, depth: 20));
            Assert.Equal(lake.Lake is null, lake.Why.Length > 0);
        }
    }

    [Fact]
    public void A_valley_steeper_than_its_settings_allow_says_so()
    {
        IReadOnlyList<DugLake> lakes = DigAll(new Plain(Height: 60) { Rise = 0.05 }, beds =>
            Assert.Equal(1, beds.DrownValleys(new() { Valleys = 1, ValleyCatchment = 0, ValleyHardness = 0, ValleyHalfWidth = 20, ValleyRise = 0 })));
        Refuses(Assert.Single(lakes), "ValleyRise");
    }

    [Fact]
    public void Two_that_run_together_are_one_lake()
    {
        IReadOnlyList<DugLake> lakes = DigAll(new Plain(Height: 40), beds =>
        {
            beds.SinkAt(400, 0, radius: 150, depth: 20);
            beds.SinkAt(200, 0, radius: 150, depth: 20);
        });
        Assert.NotNull(lakes[0].Lake);
        Assert.Same(lakes[0].Lake, lakes[1].Lake);
    }

    [Fact]
    public void A_recipe_is_told_what_became_of_each_lake()
    {
        List<DugLake> lakes = [];
        LandMap island = CrescentIsland.Make(5, lakes.Add);
        Assert.True(lakes.Count > 1, "Only the lake that was drawn was dug.");
        Assert.Equal(island.Lakes.Count, lakes.Count(lake => lake.Lake is not null));
        Assert.Equal((CrescentIsland.LakeX, CrescentIsland.LakeZ), (lakes[0].X, lakes[0].Z), Near);
    }

    private static bool Near((double X, double Z) a, (double X, double Z) b) => Math.Abs(a.X - b.X) <= 24 && Math.Abs(a.Z - b.Z) <= 24;

    private static void Refuses(DugLake lake, params string[] says)
    {
        Assert.Null(lake.Lake);
        Assert.All(says, text => Assert.Contains(text, lake.Why, StringComparison.Ordinal));
    }

    private sealed record Plain(double Height)
    {
        /// <summary>Metres for each metre from the middle to the east.</summary>
        public double Rise { get; init; } = 0.001;
        public double Rain { get; init; } = 1;
        public double? Lowest { get; init; }
        public double Sea { get; init; } = 2;
        public bool Lakes { get; init; } = true;
        public double LeastDepth { get; init; } = new WaterSettings().LeastLakeDepth;
    }

    private static DugLake Dig(Plain plain, Action<LakeBeds> dig) => Assert.Single(DigAll(plain, dig));

    private static IReadOnlyList<DugLake> DigAll(Plain plain, Action<LakeBeds> dig)
    {
        LandGrid grid = LandGrid.For(2048);
        Relief relief = new(grid);
        double[] height = new double[grid.Count], rain = new double[grid.Count];
        for (int i = 0; i < grid.Count; i++)
        {
            relief.Sea[i] = grid.X(i) < -800;
            height[i] = relief.Sea[i] ? 0 : Math.Max(3, plain.Height + grid.X(i) * plain.Rise);
            rain[i] = plain.Rain;
        }
        HeightSettings heights = new() { WaterLevel = plain.Sea };
        WaterSettings water = new() { LeastLakeDepth = plain.LeastDepth };
        LakeBeds beds = new(relief, height, rain, heights, seed: 1, plain.Lowest);
        dig(beds);
        return beds.Check(LandFields.Finish(relief, height, rain, new Climate(1, new()), heights, water, plain.Lakes), water);
    }
}
