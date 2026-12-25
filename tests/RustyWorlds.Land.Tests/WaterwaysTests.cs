namespace RustyWorlds.Land.Tests;

/// <summary>What the rivers of a large map are to those who live by them.</summary>
public class WaterwaysTests
{
    internal static readonly LandMap Map = HighRange.Make(1, size: 128_000);
    internal static readonly Waterways Water = HighRange.Waterways(Map);
    private static readonly LandGrid Grid = Water.Grid;
    private static float[] Height => Water.Rivers.Elevation;

    [Fact]
    public void Each_reach_runs_on_into_the_next_and_carries_no_less_there()
    {
        Assert.True(Water.Reaches.Count > 100, $"Only {Water.Reaches.Count} reaches.");
        foreach (Reach reach in Water.Reaches)
        {
            Assert.True(reach.Length > 0 && reach.FullFlow >= reach.Flow && reach.BankHeight >= 0 && reach.Velocity > 0 && reach.Current <= reach.Velocity, $"{reach}");
            if (reach.Mouth) Assert.True(reach.Downstream < 0 && Height[reach.Outlet] < Map.Heights.WaterLevel && Map.WithoutRivers(Grid.X(reach.SeaNode), Grid.Z(reach.SeaNode)).Elevation < Map.Heights.WaterLevel);
            if (reach.Downstream < 0) continue;
            Reach next = Water.Reaches[reach.Downstream];
            Assert.Equal(reach.Outlet, next.Source);
            Assert.True(next.Flow >= reach.Flow - 1e-9, $"{reach.Flow} runs on as {next.Flow}.");
        }
        Assert.NotEmpty(Water.Mouths);
        Assert.All(Water.Confluences, meet => Assert.True(meet.Inflows.Length > 1 && meet.Inflows.All(r => Water.Reaches[r].Downstream == meet.Outflow && Water.Reaches[r].Outlet == meet.Node)));
        // Counted another way: every node where two or more reaches end and one begins.
        Assert.Equal(Water.Reaches.GroupBy(reach => reach.Downstream).Count(to => to.Key >= 0 && to.Count() > 1), Water.Confluences.Count);
    }

    [Fact]
    public void A_boat_gets_from_the_sea_as_far_as_every_reach_on_the_way_carries_it()
    {
        int boats = 0;
        foreach (Reach reach in Water.Reaches)
        {
            List<Reach> down = [reach];
            while (down[^1].Downstream >= 0) down.Add(Water.Reaches[down[^1].Downstream]);
            bool toSea = down[^1].Mouth;
            Assert.Equal(toSea ? down[^1].Id : -1, Water.MouthOf(reach.Id));
            Assert.Equal(toSea && down.All(on => on.Class >= Navigability.Boat), Water.BoatFromSea(reach.Id));
            Assert.Equal(toSea && down.All(on => on.Class >= Navigability.Canoe), Water.CanoeFromSea(reach.Id));
            if (Water.BoatFromSea(reach.Id)) boats++;
        }
        Assert.True(boats > 0, "No boat gets anywhere.");
        Assert.All(Water.BoatHeads, head => Assert.True(Water.BoatFromSea(head) && !Water.Reaches.Any(reach => reach.Downstream == head && Water.BoatFromSea(reach.Id))));
        Assert.All(Water.CanoeHeads, head => Assert.True(Water.CanoeFromSea(head) && !Water.Reaches.Any(reach => reach.Downstream == head && Water.CanoeFromSea(reach.Id))));
    }

    [Fact]
    public void Every_lake_with_an_outflow_has_it_between_the_reaches_that_run_in_and_the_one_that_runs_on()
    {
        LakeOnTheWay[] open = [.. Water.Lakes.Where(lake => !lake.Lake.Closed)];
        Assert.NotEmpty(open);
        Assert.Contains(open, lake => lake.Inflows.Length > 0 && lake.Outflow >= 0);
        foreach (LakeOnTheWay lake in Water.Lakes)
        {
            Assert.True(!lake.Lake.Closed || lake.Outflow < 0, "Water runs out of a closed lake.");
            HashSet<int> nodes = [.. lake.Nodes];
            Assert.All(lake.Inflows, r => Assert.Contains(Water.Reaches[r].Nodes, node => !nodes.Contains(node)));
            Assert.All(lake.Within, r => Assert.All(Water.Reaches[r].Nodes, node => Assert.Contains(node, nodes)));
            if (lake.Outflow >= 0) Assert.Contains(Water.Reaches[lake.Outflow].Nodes, nodes.Contains);
        }
    }

    [Fact]
    public void A_flood_plain_is_low_land_beside_a_river()
    {
        int[] plain = [.. Enumerable.Range(0, Grid.Count).Where(Water.OnFloodPlain)];
        Assert.NotEmpty(plain);
        Reach[] large = [.. Water.Reaches.Where(reach => Water.FloodPlainNodes(reach) > 0)];
        Assert.All(large, reach => Assert.True(reach.Flow >= Water.Settings.CanoeFlow));
        foreach (int node in plain)
        {
            Assert.True(Height[node] >= Map.Heights.WaterLevel);
            Assert.Contains(large, reach => reach.Nodes.Any(river => Height[node] <= Height[river] + reach.BankHeight + Water.Settings.StormMargin
                && Math.Sqrt(Math.Pow(Grid.X(node) - Grid.X(river), 2) + Math.Pow(Grid.Z(node) - Grid.Z(river), 2)) <= Water.FloodPlainNodes(reach) * Grid.Spacing + 1));
        }
    }

    [Fact]
    public void The_same_flood_rises_less_in_a_wider_and_in_a_steeper_river()
    {
        WaterwaySettings s = new();
        double Rises(double width, double gradient) => s.Stage(800, width, gradient) - s.Stage(200, width, gradient);
        Assert.True(Rises(64, 0.003) < Rises(64, 0.0003) && Rises(128, 0.0003) < Rises(64, 0.0003));
        // A river just large enough for a canoe still rises to its banks.
        Assert.True(s.Stage(3 * s.CanoeFlow, 2 * Map.Water.HalfWidth(s.CanoeFlow), 0.001) - s.Stage(s.CanoeFlow, 2 * Map.Water.HalfWidth(s.CanoeFlow), 0.001) > 0.3);
        Assert.Equal((s.Slowest, s.Fastest), (s.Velocity(1, 0), s.Velocity(5, 1)));
    }

    [Fact]
    public void Another_game_can_say_how_damp_its_country_is_and_what_a_boat_needs()
    {
        (RiverNetwork rivers, Flow flow) = HighRange.Traced(Map);
        Waterways dry = new(rivers, flow, new() { BoatFlow = double.PositiveInfinity, GreatFlow = double.PositiveInfinity }, moisture: (_, _) => 0);
        Assert.All(dry.Reaches, reach => Assert.Equal(10 * reach.Flow, reach.FullFlow, 9));
        Assert.DoesNotContain(dry.Reaches, reach => reach.Class > Navigability.Canoe);
        Assert.Empty(dry.BoatHeads);
    }
}
