namespace RustyWorlds.Land.Tests;

/// <summary>Trails between a dozen places of a large land, read against the land itself, and single steps on ground drawn by hand.</summary>
public class TrailTests
{
    private static readonly LandMap Map = WaterwaysTests.Map;
    private static readonly Waterways Water = WaterwaysTests.Water;
    private static readonly LandGrid Grid = Water.Grid;
    private static readonly TrailSettings Rules = new();
    private static readonly TrailPlace[] Places = [.. ByTheLargestRivers(12, apart: 14_000)];
    private static readonly TrailRouter Router = Laid(new());

    private static TrailRouter Laid(TrailSettings settings, Func<int, bool>? closed = null, Func<int, double>? harder = null)
    {
        TrailRouter router = new(TrailGround.Of(Water, settings, [.. Places.Select(place => (place.X, place.Z))], closed, harder), settings);
        router.LinkAll(Places);
        return router;
    }

    private static IEnumerable<TrailPlace> ByTheLargestRivers(int count, double apart)
    {
        List<TrailPlace> places = [];
        foreach (Reach reach in Water.Reaches.OrderByDescending(reach => reach.Flow))
        {
            (double x, double z) = (Grid.X(reach.Source), Grid.Z(reach.Source));
            if (places.Count < count && places.All(place => Metres(place.X, place.Z, x, z) >= apart)) places.Add(new($"place {places.Count}", x, z));
        }
        return places;
    }

    [Fact]
    public void Every_place_is_joined_to_every_other_and_its_trails_begin_beside_it()
    {
        TrailNetwork trails = Router.Network;
        Assert.Equal(Places.Length, trails.Places.Count);
        HashSet<int> joined = trails.JoinedTo(trails.Places[Places[0].Name]);
        foreach (TrailPlace place in Places)
        {
            int node = trails.Places[place.Name];
            Assert.Contains(node, joined);
            Assert.InRange(Metres(Grid.X(node), Grid.Z(node), place.X, place.Z), 0, (Rules.BesidePlace + 1) * Math.Sqrt(2) * Grid.Spacing);
        }
    }

    [Fact]
    public void Trails_stay_dry_and_gentle_and_cross_a_boats_river_only_by_a_bridge()
    {
        // By the rivers themselves and not by what the router knows.
        Dictionary<int, Navigability> river = [];
        foreach (Reach reach in Water.Reaches.Where(reach => reach.Flow >= Rules.StreamFrom))
            foreach (int node in reach.Nodes) river[node] = (Navigability)Math.Max((int)river.GetValueOrDefault(node), (int)reach.Class);
        int bridges = 0;
        foreach (TrailRoute route in Router.Network.Routes)
        {
            double length = 0;
            int crossed = 0;
            bool before = false;
            for (int i = 0; i < route.Nodes.Length; i++)
            {
                int node = route.Nodes[i];
                (double x, double z, float height) = (Grid.X(node), Grid.Z(node), Water.Rivers.Elevation[node]);
                Assert.True(height >= Map.Heights.WaterLevel + Rules.AboveSea && !(Map.LakeAt(x, z) is Lake lake && height < lake.Level), $"{route.From} to {route.To} goes through water at {x}, {z}.");
                if (i == 0) continue;
                int last = route.Nodes[i - 1], dx = node % Grid.Side - last % Grid.Side, dz = node / Grid.Side - last / Grid.Side;
                Assert.Equal(1, Math.Max(Math.Abs(dx), Math.Abs(dz)));
                double step = Metres(x, z, Grid.X(last), Grid.Z(last));
                Assert.InRange(Math.Abs(height - Water.Rivers.Elevation[last]) / step, 0, Rules.Steepest + 1e-9);
                length += step;
                bool between = dx != 0 && dz != 0 && river.ContainsKey(last + dx) && river.ContainsKey(last + dz * Grid.Side);
                bool boats = river.GetValueOrDefault(node) >= Navigability.Boat || between && (river[last + dx] >= Navigability.Boat || river[last + dz * Grid.Side] >= Navigability.Boat);
                if (boats) Assert.Contains(Places, place => Metres(place.X, place.Z, x, z) <= Rules.BridgeReach + Grid.Spacing);
                bool crosses = river.ContainsKey(node) || between;
                if (crosses && !before) crossed++;
                before = crosses;
            }
            Assert.Equal(length, route.Length, 6);
            int counted = route.Streams + route.Fords + route.Wades + route.Bridges;
            Assert.True(counted >= crossed && counted > 0 == crossed > 0, $"{route.From} to {route.To} crosses {crossed} rivers and counts {counted}.");
            bridges += route.Bridges;
        }
        Assert.True(bridges > 0, "Nothing crosses a boat's river.");
    }

    [Fact]
    public void Trails_run_together_and_meet_at_crossroads()
    {
        TrailNetwork trails = Router.Network;
        double laid = trails.Routes.Sum(route => route.Length), there = trails.Steps.Sum(step => Metres(Grid.X(step.A), Grid.Z(step.A), Grid.X(step.B), Grid.Z(step.B)));
        Assert.True(there < 0.8 * laid, $"{there / 1000:F0} km for {laid / 1000:F0} km of routes.");
        Assert.NotEmpty(trails.Crossroads());
        Assert.All(trails.Crossroads(), node => Assert.True(trails.Arms(node) >= 3));

        // When a trodden trail is no easier, fewer of them do.
        TrailNetwork alone = Laid(Rules with { Trodden = 1 }).Network;
        Assert.True(alone.Steps.Count() > trails.Steps.Count(), $"{alone.Steps.Count()} and {trails.Steps.Count()} steps.");
    }

    [Fact]
    public void The_same_places_always_get_the_same_trails()
    {
        TrailNetwork again = Laid(new()).Network;
        Assert.Equal(Router.Network.Routes.Select(route => (route.From, route.To, string.Join(' ', route.Nodes))), again.Routes.Select(route => (route.From, route.To, string.Join(' ', route.Nodes))));
    }

    [Fact]
    public void A_game_can_close_ground_and_make_it_harder()
    {
        // The longest trail that there is, and a stretch across the middle of it.
        TrailRoute longest = Router.Network.Routes.MaxBy(route => route.Length)!;
        int middle = longest.Nodes[longest.Nodes.Length / 2];
        bool Near(int node) => Metres(Grid.X(node), Grid.Z(node), Grid.X(middle), Grid.Z(middle)) < 2000;
        Assert.DoesNotContain(Laid(Rules, closed: Near).Network.Nodes, Near);

        TrailNetwork harder = Laid(Rules, harder: node => Near(node) ? 50_000 : 0).Network;
        Assert.DoesNotContain(harder.Routes, route => route.Nodes.Any(Near));
    }

    [Fact]
    public void A_place_of_its_own_gets_a_path_to_the_nearest_trail()
    {
        TrailRouter router = Laid(new());
        bool[] reachable = router.Reachable();
        TrailNetwork trails = router.Network;
        int far = Enumerable.Range(0, Grid.Count).Where(node => reachable[node] && router.Ground.Crossing[node] == TrailCrossing.None)
            .MaxBy(node => trails.Nodes.Min(trail => Metres(Grid.X(node), Grid.Z(node), Grid.X(trail), Grid.Z(trail))));
        TrailPlace farm = new("farm", Grid.X(far), Grid.Z(far));
        Assert.True(router.LinkToNearest(farm));
        Assert.Equal(("farm", TrailRouter.TrailSide), (trails.Routes[^1].From, trails.Routes[^1].To));
        Assert.Contains(far, trails.JoinedTo(trails.Places[Places[0].Name]));

        // One in the sea gets none, and nothing is kept of it.
        int sea = Enumerable.Range(0, Grid.Count).MinBy(node => Water.Rivers.Elevation[node]);
        Assert.False(router.LinkToNearest(new("wreck", Grid.X(sea), Grid.Z(sea))));
        Assert.DoesNotContain("wreck", trails.Places.Keys);
        trails.Forget("farm");
        Assert.DoesNotContain("farm", trails.Places.Keys);
        Assert.Contains(far, trails.Nodes);
    }

    [Fact]
    public void On_foot_a_trail_is_trodden_earth_a_few_metres_wide()
    {
        TrailPaths paths = new(Router.Network, seed: 5, new());
        Assert.Equal(Router.Network.Steps.Count() * Grid.Spacing, paths.Paths.Sum(path => Length(path.Points)), Router.Network.Steps.Count() * Grid.Spacing * 0.45);
        int aside = 0, beside = 0;
        foreach (TrailPath path in paths.Paths)
        {
            double half = paths.HalfWidth(path.Uses);
            Assert.InRange(half, 1, 2);
            for (int i = 1; i < path.Points.Length; i += 7)
            {
                ((double ax, double az), (double bx, double bz)) = (path.Points[i - 1], path.Points[i]);
                double length = Metres(ax, az, bx, bz), x = (ax + bx) / 2, z = (az + bz) / 2;
                Assert.True(paths.IsTrodden(x, z), $"There is no path at {x}, {z}.");
                aside++;
                if (paths.IsTrodden(x - (bz - az) / length * 40, z + (bx - ax) / length * 40)) beside++;
            }
        }
        // Now and then another path runs there.
        Assert.True(beside < aside / 20, $"{beside} of {aside} places beside a path are trodden.");
    }

    [Fact]
    public void Somebody_who_follows_a_route_stays_on_the_paths_all_the_way()
    {
        TrailPaths paths = new(Router.Network, seed: 5, new());
        foreach (TrailRoute route in Router.Network.Routes)
        {
            (double X, double Z)[] way = paths.Along(route.Nodes), back = paths.Along([.. route.Nodes.Reverse()]);
            Assert.Equal((Grid.X(route.Nodes[0]), Grid.Z(route.Nodes[0])), way[0]);
            Assert.Equal((Grid.X(route.Nodes[^1]), Grid.Z(route.Nodes[^1])), way[^1]);
            Assert.Equal(way.Reverse(), back);
            Assert.InRange(Length(way), route.Length * 0.8, route.Length * 1.1);
            Assert.All(way, at => Assert.True(paths.IsTrodden(at.X, at.Z)));
        }
        Assert.Single(paths.Along([Router.Network.Routes[0].Nodes[0]]));
        Assert.Empty(paths.Along([]));
    }

    [Fact]
    public void A_game_can_lay_a_trail_of_its_own_even_one_that_goes_round_and_round()
    {
        LandGrid grid = new(20, 250, 2500);
        static int Node(int x, int z) => z * 21 + x;
        TrailNetwork trails = new(grid);
        trails.Begin("mill", Node(4, 4));
        trails.Begin("forge", Node(8, 4));
        trails.Add(new("mill", "forge", [Node(4, 4), Node(8, 4)], 1000, 0, 0, 0, 0));
        trails.Add(new("mill", "forge", [Node(4, 4), Node(8, 4)], 1000, 0, 0, 0, 0));
        // A round that touches neither.
        trails.Add(new("round", "round", [Node(12, 12), Node(16, 12), Node(16, 16), Node(12, 16), Node(12, 12)], 4000, 0, 0, 0, 0));

        TrailPaths paths = new(trails, seed: 1, new());
        Assert.Same(trails, paths.Network);
        Assert.Equal([1, 2], paths.Paths.Select(path => path.Uses).Order());
        Assert.True(paths.IsTrodden(-1000, -1500) && paths.Along([Node(12, 12), Node(16, 12)]).All(at => paths.IsTrodden(at.X, at.Z)));
        Assert.False(paths.IsTrodden(1000, 1000));
    }

    [Fact]
    public void Somebody_on_a_round_trail_never_takes_the_long_way_to_the_next_corner()
    {
        LandGrid grid = new(20, 250, 2500);
        int[] round = [12 * 21 + 12, 12 * 21 + 16, 16 * 21 + 16, 16 * 21 + 12];
        TrailNetwork trails = new(grid);
        trails.Add(new("round", "round", [.. round, round[0]], 4000, 0, 0, 0, 0));
        for (int smoothings = 0; smoothings < 4; smoothings++)
        {
            TrailPaths paths = new(trails, seed: 1, new() { Smoothings = smoothings, Strays = 0 });
            for (int a = 0; a < 4; a++)
            {
                int[] side = [round[a], round[(a + 1) % 4]], two = [.. side, round[(a + 2) % 4]];
                // The other way round is three times as long. The path may begin or end on the far side of a corner that was cut.
                Assert.InRange(Length(paths.Along(side)), 500, 1400);
                Assert.Equal(paths.Along(side).Reverse(), paths.Along([.. side.Reverse()]));
                Assert.InRange(Length(paths.Along(two)), 1300, 2400);
                if (smoothings == 0) Assert.Equal(side.Select(node => (grid.X(node), grid.Z(node))), paths.Along(side));
            }
        }
    }

    [Fact]
    public void A_river_that_costs_nothing_to_cross_is_still_a_river()
    {
        TrailSettings free = Rules with { Stream = 0, Ford = 0, Wade = 0, Bridge = 0 };
        TrailRouter router = Laid(free);
        Assert.Equal(Router.Ground.Crossing.Select(crossing => crossing == TrailCrossing.None), router.Ground.Crossing.Select(crossing => crossing == TrailCrossing.None));
        Assert.Contains(TrailCrossing.Bridge, router.Ground.Crossing);
        Assert.All(router.Network.Places.Values, node => Assert.Equal(TrailCrossing.None, router.Ground.Crossing[node]));
        Assert.True(router.Network.Routes.Sum(route => route.Streams) > 0 && router.Network.Routes.Sum(route => route.Bridges) > 0);
    }

    [Fact]
    public void Places_are_joined_by_the_shortest_links_and_to_their_nearest()
    {
        TrailPlace A = new("a", 0, 0), B = new("b", 10, 0), C = new("c", 21, 0), D = new("d", 0, 100), E = new("e", 12, 100);
        string Links(int nearest) => string.Join(' ', TrailRouter.Links([A, B, C, D, E], nearest).Select(link => link.A.Name + link.B.Name));
        Assert.Equal("ab bc de ad", Links(0));
        // The second nearest of A is C, and of D it is A.
        Assert.Equal("ab bc de ac ad be", Links(2));
        Assert.Empty(TrailRouter.Links([A], 2));
        Assert.Empty(TrailRouter.Links([], 2));
    }

    /// <summary>A stream that runs from corner to corner of a small level grid, and a ford three nodes wide east of it.</summary>
    [Fact]
    public void A_step_that_slips_between_two_nodes_of_a_river_crosses_it()
    {
        LandGrid grid = new(6, 100, 300);
        TrailGround ground = new(grid, new float[grid.Count]);
        int Node(int x, int z) => z * grid.Side + x;
        void River(TrailCrossing kind, float cost, params (int X, int Z)[] at)
        {
            foreach ((int x, int z) in at) (ground.Crossing[Node(x, z)], ground.CrossingCost[Node(x, z)]) = (kind, cost);
        }
        (int, int, int, int) Crosses(params (int X, int Z)[] steps) => ground.CrossingsOf([.. steps.Select(at => Node(at.X, at.Z))]);
        River(TrailCrossing.Stream, 200, (0, 3), (1, 2), (2, 1), (3, 0));
        River(TrailCrossing.Ford, 600, (4, 1), (4, 2), (4, 3));

        Assert.Equal((1, 0, 0, 0), Crosses((0, 0), (1, 1), (2, 2), (3, 3)));
        Assert.Equal((1, 0, 0, 0), Crosses((0, 2), (1, 2), (2, 2)));
        Assert.Equal((0, 0, 0, 0), Crosses((0, 0), (1, 0), (2, 0)));
        Assert.Equal((0, 1, 0, 0), Crosses((3, 1), (4, 1), (4, 2), (4, 3), (4, 4)));
        Assert.Equal((1, 1, 0, 0), Crosses((0, 2), (1, 2), (2, 2), (3, 2), (4, 2)));

        // Where the river can't be crossed, no trail slips between its nodes. The way round is the only one.
        ground.Closed[Node(1, 2)] = ground.Closed[Node(2, 1)] = true;
        TrailRouter router = new(ground, new() { BesidePlace = 0 });
        Assert.Null(router.Link(new("in the corner", grid.X(Node(1, 1)), grid.Z(Node(1, 1))), new("outside", grid.X(Node(2, 2)), grid.Z(Node(2, 2)))));
        ground.Closed[Node(1, 2)] = false;
        Assert.Equal(1, router.Link(new("in the corner", 0, 0), new("outside", 0, 0))!.Streams);
    }

    private static double Metres(double ax, double az, double bx, double bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private static double Length((double X, double Z)[] points) => points.Zip(points.Skip(1), (a, b) => Metres(a.X, a.Z, b.X, b.Z)).Sum();
}
