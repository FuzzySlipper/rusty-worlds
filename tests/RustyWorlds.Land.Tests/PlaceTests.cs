namespace RustyWorlds.Land.Tests;

/// <summary>Where places are chosen, on a small grid where every answer can be counted out by hand, and how good a large land is to live on.</summary>
public class PlaceTests
{
    private sealed record Spot(string Kind, double X, double Z, Spot? By = null);

    // 21 by 21 nodes, 100 m apart. Node (10, 10) is the middle.
    private static readonly LandGrid Small = new(20, 100, 1000);
    private static int Node(int x, int z) => z * Small.Side + x;
    private static (int X, int Z) At(Spot spot) => ((int)Math.Round((spot.X + 1000) / 100), (int)Math.Round((spot.Z + 1000) / 100));
    private static PlaceFinder<Spot> Finder(ulong seed = 1) => new(Small, seed, spot => (spot.X, spot.Z));
    private static Spot Mill(PlaceFound<Spot> found) => new("mill", found.X, found.Z, found.Near);

    [Fact]
    public void The_best_candidates_are_taken_first_and_keep_their_distance()
    {
        PlaceFinder<Spot> finder = Finder();
        PlaceRules<Spot> rules = new() { Most = 3, Good = node => node % Small.Side / 20.0, Apart = _ => 300 };
        // The further east the better. The third is too close to the first, and the last is one too many.
        IReadOnlyList<Spot> mills = finder.Choose(rules, [new(Node(4, 10), 1, 0), new(Node(18, 10), 1, 0), new(Node(16, 10), 1, 0), new(Node(10, 10), 1, 0), new(Node(1, 10), 1, 0)], Mill);
        Assert.Equal([(18, 10), (10, 10), (4, 10)], mills.Select(At));
        Assert.Equal(mills, finder.Places);

        // What speaks for a candidate besides counts as much.
        Assert.Equal([(4, 10)], Finder().Choose(rules with { Most = 1 }, [new(Node(18, 10), 1, 0), new(Node(4, 10), 10, 0)], Mill).Select(At));
        Assert.Empty(finder.Choose(rules with { Most = 0 }, [new(Node(1, 1), 1, 0)], Mill));
    }

    [Fact]
    public void A_place_stands_at_the_nearest_node_that_will_do_or_nowhere()
    {
        PlaceRules<Spot> rules = new() { Most = 9, Good = node => node / Small.Side == 10 ? 0.3 : 0.6, Fits = node => node % Small.Side >= 8, LeastGood = 0.5, MostGood = 0.9 };
        PlaceFound<Spot> found = default;
        Spot only = Assert.Single(Finder().Choose(rules, [new(Node(7, 10), 2, 1, Reach: 5, Why: 3), new(Node(3, 10), 9, 2), new(-1, 9, 1), new(Small.Count, 9, 1)], one => Mill(found = one)));
        Assert.Contains(At(only), new[] { (8, 9), (8, 11) });
        Assert.Equal((0.6, 5, 3), (found.Good, found.Candidate.Reach, found.Candidate.Why));
        Assert.Equal((Small.X(found.Node), Small.Z(found.Node)), (only.X, only.Z));
        // Too good is no good either.
        Assert.Empty(Finder().Choose(rules with { MostGood = 0.55 }, [new(Node(8, 8), 1, 1)], Mill));
    }

    [Fact]
    public void A_small_place_can_look_for_a_large_one_near_it()
    {
        PlaceFinder<Spot> finder = Finder();
        Spot west = new("town", -600, 0), east = new("town", 600, 0), fort = new("fort", 0, 0);
        finder.Places.AddRange([west, east, fort]);
        PlaceRules<Spot> rules = new() { Most = 9, Good = _ => 1, Near = spot => spot.Kind == "town", NearLeast = 200, NearMost = 300 };
        // By the fort, too close to the west, right for the west, right for the east, too far from both.
        IReadOnlyList<Spot> mills = finder.Choose(rules, [new(Node(10, 10), 1, 0), new(Node(5, 10), 1, 0), new(Node(6, 10), 1, 0), new(Node(16, 13), 1, 0), new(Node(16, 15), 1, 0)], Mill);
        Assert.Equal([((6, 10), west), ((16, 13), east)], mills.Select(mill => (At(mill), mill.By!)));
        Assert.Equal((fort, 0.0), finder.Nearest(spot => spot.Kind == "fort", 0, 0));
        Assert.Equal((null, double.MaxValue), finder.Nearest(spot => spot.Kind == "castle", 0, 0));

        // A game can take a place away again, and what was near it no longer is.
        finder.Places.Remove(west);
        Assert.Empty(finder.Choose(rules, [new(Node(4, 13), 1, 0)], Mill));
    }

    [Fact]
    public void A_place_that_needs_another_never_stands_without_it()
    {
        // Even when it doesn't matter how far away that one is.
        PlaceRules<Spot> rules = new() { Most = 1, Good = _ => 1, Near = spot => spot.Kind == "town" };
        PlaceFinder<Spot> finder = Finder();
        Assert.Empty(finder.Choose(rules, [new(Node(10, 10), 1, 3)], Mill));
        Spot town = new("town", 900, 900);
        finder.Places.Add(town);
        Assert.Same(town, Assert.Single(finder.Choose(rules, [new(Node(1, 1), 1, 3)], Mill)).By);
    }

    [Fact]
    public void Where_two_candidates_lead_to_one_node_the_stronger_counts()
    {
        PlaceRules<Spot> rules = new() { Most = 1, Good = _ => 1, Fits = node => node == Node(5, 5) || node == Node(15, 5), Chance = 0.2 };
        PlaceCandidate weak = new(Node(4, 5), 1, 2, Reach: 1, Why: 1), strong = new(Node(6, 5), 10, 2, Reach: 2, Why: 2), other = new(Node(15, 5), 5, 2);
        foreach (PlaceCandidate[] order in new PlaceCandidate[][] { [weak, strong, other], [strong, weak, other], [other, weak, strong] })
        {
            PlaceFound<Spot> found = default;
            Assert.Equal((5, 5), At(Assert.Single(Finder().Choose(rules, order, one => Mill(found = one)))));
            Assert.Equal(strong, found.Candidate);
        }
    }

    [Fact]
    public void A_game_that_orders_its_candidates_can_let_the_first_count()
    {
        PlaceRules<Spot> rules = new() { Most = 1, Good = _ => 1, Fits = node => node == Node(5, 5) || node == Node(15, 5), FirstCounts = true };
        PlaceCandidate weak = new(Node(4, 5), 1, 2, Reach: 1, Why: 1), strong = new(Node(6, 5), 10, 2, Reach: 2, Why: 2), other = new(Node(15, 5), 5, 2);
        PlaceCandidate Taken(params PlaceCandidate[] order)
        {
            PlaceFound<Spot> found = default;
            Finder().Choose(rules, order, one => Mill(found = one));
            return found.Candidate;
        }
        // The node they share is the strong one's or the weak one's, and with the weak one it comes after the other node.
        Assert.Equal(strong, Taken(strong, weak, other));
        Assert.Equal(other, Taken(weak, strong, other));
        Assert.Equal(weak, Taken(weak, strong));
    }

    [Fact]
    public void Chance_prefers_other_places_with_another_seed()
    {
        PlaceCandidate[] everywhere = [.. Enumerable.Range(0, Small.Count).Select(node => new PlaceCandidate(node, 1, 0))];
        PlaceRules<Spot> rules = new() { Most = 5, Good = _ => 1, Apart = _ => 300, Chance = 0.5, Draw = 7 };
        (int, int)[] Chosen(ulong seed, PlaceRules<Spot> by) => [.. Finder(seed).Choose(by, everywhere, Mill).Select(At)];
        Assert.Equal(Chosen(1, rules), Chosen(1, rules));
        Assert.NotEqual(Chosen(1, rules), Chosen(2, rules));
        Assert.NotEqual(Chosen(1, rules), Chosen(1, rules with { Draw = 8 }));
        // Without it the first nodes are taken, in their order.
        Assert.Equal([(0, 0), (3, 0), (6, 0), (9, 0), (12, 0)], Chosen(1, rules with { Chance = 0 }));
    }

    [Fact]
    public void Rings_lie_between_two_distances_and_on_the_grid()
    {
        double[] far = [.. Finder().Rings(0, 0, 300, 700, rings: 2, bearings: 8, turn: 0.1).Select(node => Metres(Small.X(node), Small.Z(node), 0, 0))];
        Assert.Equal(16, far.Length);
        Assert.All(far[..8], metres => Assert.InRange(metres, 400 - 71, 400 + 71));
        Assert.All(far[8..], metres => Assert.InRange(metres, 600 - 71, 600 + 71));
        Assert.InRange(Finder().Rings(-900, -900, 300, 700, 2, 8, 0).Count(), 1, 8);
    }

    private static readonly LandMap Map = WaterwaysTests.Map;
    private static readonly Waterways Water = WaterwaysTests.Water;
    private static readonly LandGrid Grid = Water.Grid;
    private static readonly LivingLandSettings Wants = new();
    private static readonly LivingLand Land = new(Water, Wants);

    [Fact]
    public void Nobody_lives_in_water_or_on_a_steep_a_high_a_dry_or_a_frozen_place()
    {
        int good = 0, lakes = 0;
        for (int node = 0; node < Grid.Count; node += 3)
        {
            double at = Land.At(node);
            Assert.InRange(at, 0, 1);
            (double x, double z, double height) = (Grid.X(node), Grid.Z(node), Water.Rivers.Elevation[node]);
            bool lake = Map.LakeAt(x, z) is Lake over && height < over.Level;
            if (lake) lakes++;
            Assert.Equal(height >= Map.Heights.WaterLevel + Wants.AboveSea && !lake && !Water.OnFloodPlain(node), Land.IsDry(node));
            if (at == 0) continue;
            Ground ground = Map.WithoutRivers(x, z);
            Assert.True(Land.IsDry(node) && height < Wants.Highest && Land.Gradient(node) < Wants.Steep && ground.Moisture > Wants.Dry && ground.Temperature > Wants.Frozen, $"{at} at {x}, {z}.");
            if (at > 0.8) good++;
        }
        Assert.True(good > 100 && lakes > 0, $"{good} good places, {lakes} in a lake.");
    }

    [Fact]
    public void A_world_whose_places_never_minded_lakes_can_keep_them()
    {
        LivingLand careless = new(Water, Wants with { InLakes = true });
        int inLake = 0, lived = 0;
        for (int node = 0; node < Grid.Count; node++)
        {
            double height = Water.Rivers.Elevation[node];
            Assert.Equal(height >= Map.Heights.WaterLevel + Wants.AboveSea && !Water.OnFloodPlain(node), careless.IsDry(node));
            if (Land.IsDry(node)) Assert.Equal(Land.At(node), careless.At(node));
            else if (careless.IsDry(node)) { inLake++; if (careless.At(node) > 0) lived++; }
        }
        Assert.True(inLake > 0 && lived > 0, $"{inLake} nodes in lakes, {lived} good to live on.");
    }

    [Fact]
    public void Land_is_worth_less_far_from_a_river_and_a_game_can_bring_its_own_weather()
    {
        int[] nodes = [.. Enumerable.Range(0, Grid.Count).Where(node => node % 101 == 0 && Land.At(node) > 0)];
        int[] river = [.. Water.Reaches.Where(reach => reach.Class >= Navigability.Canoe).SelectMany(reach => reach.Nodes).Distinct()];
        LivingLand anywhere = new(Water, Wants with { FarShare = 1 });
        foreach (int node in nodes)
        {
            (double x, double z) = (Grid.X(node), Grid.Z(node));
            double metres = river.Min(at => Metres(Grid.X(at), Grid.Z(at), x, z)), square = Wants.RiverSquare * Math.Sqrt(2);
            // Going from square to square is a little longer than the straight way.
            Assert.InRange(Land.ToRiver(x, z), metres - square, metres * 1.09 + square);
            double share = Land.At(node) / anywhere.At(node);
            Assert.InRange(share, Wants.FarShare - 1e-9, 1 + 1e-9);
            if (Land.ToRiver(x, z) <= Wants.NearRiver) Assert.Equal(1, share, 9);
        }
        LivingLand desert = new(Water, Wants, (_, _) => (0.5, 0));
        Assert.All(nodes, node => Assert.Equal(0, desert.At(node)));
    }

    [Fact]
    public void A_harbour_is_sheltered_where_there_is_land_about_it()
    {
        const double open = 6_000;
        double[] shelters = [.. Water.Mouths.Select(mouth => Land.Shelter(mouth.SeaNode, open))];
        Assert.All(shelters, shelter => Assert.InRange(shelter, 0, 1));
        Assert.True(shelters.Max() > 0.5 && shelters.Min() < shelters.Max() - 0.1, $"From {shelters.Min():F2} to {shelters.Max():F2}.");
        int far = Enumerable.Range(0, Grid.Count).First(node => !Grid.IsEdge(node) && Enumerable.Range(0, 32).All(b =>
            Enumerable.Range(0, (int)(open / Grid.Spacing) + 1).All(step => Dry(Grid.X(node) + Math.Cos(b * Math.PI / 16) * step * Grid.Spacing, Grid.Z(node) + Math.Sin(b * Math.PI / 16) * step * Grid.Spacing) == false)));
        Assert.Equal(0, Land.Shelter(far, open), 9);
        Assert.Throws<ArgumentOutOfRangeException>(() => Land.Shelter(-1));

        static bool Dry(double x, double z) => Math.Abs(x) <= Grid.Radius && Math.Abs(z) <= Grid.Radius && Map.WithoutRivers(x, z).Elevation >= Map.Heights.WaterLevel;
    }

    [Fact]
    public void A_town_can_ask_how_much_level_ground_is_about_it()
    {
        int[] nodes = [.. Enumerable.Range(0, Grid.Count).Where(node => node % 997 == 0 && Land.IsDry(node) && !Grid.IsEdge(node))];
        double[] shares = [.. nodes.Select(node => Land.FlatShare(node))];
        Assert.All(shares, share => Assert.InRange(share, 0, 1));
        Assert.Contains(shares, share => share > 0.9);
        Assert.Contains(shares, share => share < 0.1);
        Assert.All(nodes, node => Assert.Equal(1, Land.FlatShare(node, gradient: 100)));
        // With nothing about it that counts, only the node itself is asked.
        Assert.All(nodes, node => Assert.Contains(Land.FlatShare(node, within: 0), new[] { 0.0, 1.0 }));
    }

    [Fact]
    public void Settled_country_lies_in_pockets()
    {
        Pockets pockets = new(5) { Between = 0.2 };
        double[] at = [.. Enumerable.Range(0, 4000).Select(i => pockets.At(i % 63 * 0.31, i / 63 * 0.31))];
        Assert.All(at, share => Assert.InRange(share, 0.2, 1));
        Assert.True(at.Count(share => share > 0.99) > 400 && at.Count(share => share < 0.21) > 400, $"{at.Count(share => share > 0.99)} whole, {at.Count(share => share < 0.21)} between.");
        Assert.Equal(at[17], (pockets with { }).At(17 * 0.31, 0));
        Assert.NotEqual(at[17..90], [.. Enumerable.Range(17, 73).Select(i => new Pockets(6) { Between = 0.2 }.At(i % 63 * 0.31, i / 63 * 0.31))]);
    }

    [Fact]
    public void The_rivers_say_where_people_would_settle_by_them()
    {
        Assert.All(Water.Mouths, mouth => Assert.True(mouth.Nodes.Length == 1 || mouth.Shore == mouth.Nodes[^2]));
        Assert.All(Water.Reaches.Where(reach => !reach.Mouth), reach => Assert.Equal(reach.Outlet, reach.Shore));

        int fords = 0;
        foreach (Reach reach in Water.Reaches)
        {
            int[] every = [.. Water.Fords(reach, 1)], some = [.. Water.Fords(reach, 4)];
            Assert.Equal(Enumerable.Range(0, reach.Nodes.Length).Where(k => Water.CanFord(reach, k)).Select(k => reach.Nodes[k]), every);
            Assert.Equal(every, Water.Fords(reach, 0).Take(reach.Nodes.Length));
            Assert.True(some.All(every.Contains) && some.Length <= reach.Nodes.Length / 4 + 1);
            fords += some.Length;
        }
        Assert.True(fords > 0, "There is no ford.");

        Confluence[] streams = [.. Water.Confluences.Where(Water.StreamJoins)];
        Assert.NotEmpty(streams);
        Assert.All(streams, meet => Assert.True(Water.Reaches[meet.Outflow].Class >= Navigability.Canoe && meet.Inflows.Any(r => Water.Reaches[r].Class == Navigability.None)));

        LakeOnTheWay[] drained = [.. Water.Lakes.Where(lake => Water.Below(lake) >= 0)];
        Assert.NotEmpty(drained);
        Assert.All(drained, lake => Assert.True(Water.Reaches[lake.Outflow].Nodes.Contains(Water.Below(lake)) && !lake.Nodes.Contains(Water.Below(lake))));
        Assert.All(Water.Lakes.Where(lake => lake.Outflow < 0), lake => Assert.Equal(-1, Water.Below(lake)));
    }

    [Fact]
    public void People_with_other_rules_settle_another_land_and_all_their_homes_are_joined()
    {
        (IReadOnlyList<HighRange.Home> homes, TrailRouter trails) = HighRange.Settle(Water);
        HighRange.Home[] Of(string kind) => [.. homes.Where(home => home.Kind == kind)];
        double Between(HighRange.Home a, HighRange.Home b) => Metres(a.X, a.Z, b.X, b.Z);
        (HighRange.Home[] harbours, HighRange.Home[] mines, HighRange.Home[] inns, HighRange.Home[] farms) = (Of("harbour"), Of("mine"), Of("inn"), Of("farm"));
        Assert.True(harbours.Length >= 3 && mines.Length >= 3 && inns.Length >= 3 && farms.Length >= 10, $"{harbours.Length} harbours, {mines.Length} mines, {inns.Length} inns, {farms.Length} farms.");

        // Each by the land itself.
        Assert.All(homes, home => Assert.True(Land.IsDry(home.Node) || home.Kind == "inn"));
        Assert.All(harbours, home => Assert.Contains(Water.Mouths, mouth => Metres(Grid.X(mouth.Shore), Grid.Z(mouth.Shore), home.X, home.Z) <= 6 * Math.Sqrt(2) * Grid.Spacing));
        Assert.All(mines, home => Assert.True(Water.Rivers.Elevation[home.Node] > 700 && Map.WithoutRivers(home.X, home.Z).Rock >= 0.3));
        Assert.All(inns, home => Assert.True(trails.Network.Arms(home.Node) > 0));
        Assert.All(farms, home => Assert.True(Land.At(home.Node) > 0 && Between(home, home.By!) <= 8_000 && !homes.Any(other => other.Kind is "harbour" or "inn" && Between(home, other) < Between(home, home.By!))));
        Assert.Contains(mines, home => Land.At(home.Node) == 0);

        foreach ((HighRange.Home[] kind, double apart) in new[] { (harbours, 25_000.0), (mines, 9_000), (inns, 12_000), (farms, 1_500) })
            for (int a = 0; a < kind.Length; a++)
                for (int b = 0; b < a; b++) Assert.True(Between(kind[a], kind[b]) >= apart, $"{kind[a].Name} and {kind[b].Name} are {Between(kind[a], kind[b]):F0} m apart.");

        HashSet<int> joined = trails.Network.JoinedTo(trails.Network.Places[harbours[0].Name]);
        Assert.All(homes, home => Assert.True(joined.Contains(trails.Network.Places[home.Name]), $"No way leads to {home.Name}."));

        (IReadOnlyList<HighRange.Home> again, TrailRouter same) = HighRange.Settle(Water);
        Assert.Equal(homes, again);
        Assert.Equal(trails.Network.Routes.Select(route => string.Join(' ', route.Nodes)), same.Network.Routes.Select(route => string.Join(' ', route.Nodes)));
    }

    private static double Metres(double ax, double az, double bx, double bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
}
