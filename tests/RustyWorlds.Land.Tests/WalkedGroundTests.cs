using Xunit.Abstractions;

namespace RustyWorlds.Land.Tests;

/// <summary>The ground one stands on: bumps, level places, roads and their crossings, on a small island and on land drawn by hand.</summary>
public class WalkedGroundTests(ITestOutputHelper output)
{
    private const ulong Seed = 5;
    private static readonly LandMap Map = CrescentIsland.Make(Seed);
    private static readonly WalkedSettings Bumpy = new()
    {
        Layers =
        [
            new(28, 1.1),
            new(9, 0.3) { Octaves = 2 },
            // Folds that run only down steep slopes.
            new(14, 0.8) { ReadsSlope = true, Weight = at => LandNoise.Ease(0.1, 0.3, at.Slope), Shape = (seed, at) => LandNoise.Gradient(seed, (at.X * at.SlopeZ - at.Z * at.SlopeX) / (at.Slope * 14), 0) },
        ],
    };
    private static readonly RoadRules Rules = new() { Steepest = 0.12, FordTo = 0 };

    /// <summary>A river to cross, a town on the one side of it and a yard that stands askew on the other, with a road between the two.</summary>
    private static readonly (WalkedGround Ground, LevelPlace Town, LevelPlace Yard, LevelRoad Road, RiverPoint River) Built = Build();

    private static (WalkedGround, LevelPlace, LevelPlace, LevelRoad, RiverPoint) Build()
    {
        WalkedGround ground = new(Map, Seed, Bumpy);
        // The widest river at a place where the land about it is dry and not steep.
        foreach (RiverPoint river in Map.Rivers.Reaches.SelectMany(line => line.Where((_, k) => k % 10 == 5)).OrderByDescending(p => p.HalfWidth))
        {
            NearRiver near = Map.RiverAt(river.X, river.Z)!.Value;
            (double x, double z) = (-near.DownZ, near.DownX);
            if (Enumerable.Range(-14, 29).Any(k => Wet(Map.At(river.X + x * k * 10, river.Z + z * k * 10)) != (k == 0))) continue;
            LevelPlace town = LevelPlace.Round("town", river.X + x * 90, river.Z + z * 90, 24, 0, 16), yard = LevelPlace.Rectangle("yard", river.X - x * 70, river.Z - z * 70, 40, 24, 0.5, 0, 10);
            (town, yard) = (town with { Height = ground.NaturalHeight(town) }, yard with { Height = ground.NaturalHeight(yard) });
            if (Math.Abs(town.Height - yard.Height) > 8) continue;
            ground.Add(town);
            ground.Add(yard);
            (double, double)[] line = LevelPlace.Join(town, [(river.X + x * 40, river.Z + z * 40 + 6), (river.X, river.Z), (river.X - x * 40, river.Z - z * 40)], yard);
            LevelRoad road = ground.Plan("road", line, Rules);
            ground.Add(road);
            return (ground, town, yard, road, river);
        }
        throw new InvalidOperationException("The island has no river to cross.");
    }

    private static bool Wet(in Ground land) => land.InRiver || land.InLake || land.Elevation < Map.Heights.WaterLevel;

    [Theory]
    [InlineData(0.125, 40)]
    [InlineData(0.5, 40)]
    [InlineData(2, 60)]
    [InlineData(0.3, 30)]
    [InlineData(9, 20)]
    public void A_patch_and_its_points_are_the_same_to_the_last_digit(double step, int side)
    {
        (WalkedGround ground, LevelPlace town, LevelPlace yard, LevelRoad road, RiverPoint river) = Built;
        RoadPoint bank = road.Crossings[0].From;
        WalkedSpot[] spots = new WalkedSpot[side * side];
        WalkedSpot[] flat = new WalkedSpot[side * side];
        double[] heights = new double[side * side];
        foreach ((double x, double z) in (ReadOnlySpan<(double, double)>)[(town.X + town.Corner, town.Z), (yard.X, yard.Z + 12), (bank.X, bank.Z), (river.X, river.Z), (CrescentIsland.LakeX, CrescentIsland.LakeZ), (1000, 1500), (-1500, 1500)])
        {
            GroundPatch patch = new(Math.Floor(x) - side * step / 2, Math.Floor(z) - side * step / 2, step, side, side);
            ground.Fill(patch, spots);
            ground.Fill(patch, heights);
            ground.Fill(patch, flat, slopes: false);
            for (int j = 0, at = 0; j < side; j++)
                for (int i = 0; i < side; i++, at++)
                {
                    Assert.Equal(ground.At(patch.X(i), patch.Z(j)), spots[at]);
                    Assert.Equal(spots[at].Height, heights[at]);
                    Assert.Equal(spots[at].Height, ground.HeightAt(patch.X(i), patch.Z(j)));
                    // Without the slope all else is the same, and nobody can take it for level ground.
                    Assert.Equal(AllButSlope(spots[at]), AllButSlope(flat[at]));
                    Assert.True(double.IsNaN(flat[at].SlopeX) && double.IsNaN(flat[at].SlopeZ) && double.IsNaN(flat[at].Slope));
                    Assert.Equal(flat[at], ground.At(patch.X(i), patch.Z(j), slope: false));
                }
        }
    }

    private static (double, Ground, WaterKind, double, LevelPlace?, double, LevelRoad?, double, RoadCrossing?) AllButSlope(WalkedSpot spot) =>
        (spot.Height, spot.Land, spot.Water, spot.WaterSurface, spot.Place, spot.PlaceShare, spot.Road, spot.RoadShare, spot.Crossing);

    [Fact]
    public void The_slope_of_a_point_is_the_same_in_every_patch()
    {
        (WalkedGround ground, LevelPlace town, _, LevelRoad road, _) = Built;
        double x = Math.Floor(town.X + town.Corner), z = Math.Floor(town.Z);
        Dictionary<(double, double), (double, double, double)> known = [];
        int again = 0;
        foreach (double step in (double[])[0.125, 0.25, 0.5, 1, 2, 4, 8, 16])
        {
            GroundPatch patch = new(x - 16 * step, z - 8 * step, step, 40, 30);
            WalkedSpot[] spots = new WalkedSpot[patch.Count];
            ground.Fill(patch, spots);
            for (int i = 0; i < spots.Length; i++)
            {
                (double, double) at = (patch.X(i % 40), patch.Z(i / 40));
                (double, double, double) slope = (spots[i].SlopeX, spots[i].SlopeZ, spots[i].Height);
                if (known.TryAdd(at, slope)) continue;
                again++;
                Assert.Equal(known[at], slope);
            }
            WalkedSpot one = ground.At(patch.X(7), patch.Z(9));
            Assert.Equal((one.SlopeX, one.SlopeZ), (spots[9 * 40 + 7].SlopeX, spots[9 * 40 + 7].SlopeZ));
        }
        Assert.True(again > 1000, $"Only {again} points were in two patches.");
    }

    [Fact]
    public void The_map_answers_a_patch_as_it_answers_a_point()
    {
        // Without bumps, places and roads the ground is the map's own.
        WalkedGround bare = new(Map, Seed, new());
        WalkedSpot[] spots = new WalkedSpot[120 * 120];
        GroundPatch patch = new(-3000, -3000, 50.3, 120, 120);
        bare.Fill(patch, spots);
        for (int i = 0; i < spots.Length; i++)
        {
            Ground land = Map.At(patch.X(i % 120), patch.Z(i / 120));
            Assert.Equal(land, spots[i].Land);
            Assert.Equal(land.Elevation, spots[i].Height);
            Assert.Equal(land.InLake, spots[i].Water == WaterKind.Lake);
        }
    }

    [Fact]
    public void Neighbours_have_the_same_points_where_they_meet()
    {
        (WalkedGround ground, _, _, LevelRoad road, _) = Built;
        const int side = 33;
        RoadPoint bank = road.Crossings[0].To;
        WalkedSpot[] west = new WalkedSpot[side * side], east = new WalkedSpot[side * side];
        double x = Math.Floor(bank.X), z = Math.Floor(bank.Z) - 2;
        ground.Fill(new(x - 4, z, 0.125, side, side), west);
        ground.Fill(new(x, z, 0.125, side, side), east);
        for (int j = 0; j < side; j++) Assert.Equal(west[j * side + side - 1], east[j * side]);
    }

    [Fact]
    public void A_patch_takes_no_memory()
    {
        (WalkedGround ground, LevelPlace town, _, _, _) = Built;
        WalkedSpot[] spots = new WalkedSpot[34 * 34];
        GroundPatch patch = new(town.X + town.Corner, town.Z, 0.125, 34, 34);
        ground.Fill(patch, spots);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++) ground.Fill(patch, spots);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1000);
    }

    [Fact]
    public void A_place_is_level_and_the_ground_about_it_has_no_step()
    {
        (WalkedGround ground, LevelPlace town, LevelPlace yard, LevelRoad road, _) = Built;
        foreach (LevelPlace place in (LevelPlace[])[town, yard])
        {
            LandRectangle all = new(place.X - 50, place.Z - 50, place.X + 50, place.Z + 50);
            int level = 0;
            for (double z = all.North; z < all.South; z += 0.7)
                for (double x = all.West; x < all.East; x += 0.7)
                {
                    WalkedSpot spot = ground.At(x, z);
                    double outside = place.Outside(x, z);
                    if (outside <= 0)
                    {
                        level++;
                        Assert.Equal((place.Height, place, 1), (spot.Height, spot.Place, spot.PlaceShare));
                    }
                    else if (outside >= place.Skirt) Assert.True(spot.Place != place);
                    else Assert.InRange(spot.PlaceShare, 0, 1);
                    if (outside < -4) Assert.InRange(spot.Slope, 0, 1e-9);
                    // The road comes to the place at its height, but may be a little higher or lower beside its line.
                    if (spot.Water == WaterKind.None && !road.Crossings.Any(c => Metres(c.From, x, z) < 12 || Metres(c.To, x, z) < 12)) Assert.InRange(Math.Abs(ground.HeightAt(x + 0.01, z) - spot.Height), 0, 0.05);
                }
            double area = place == town ? Math.PI * 24 * 24 : 40 * 24;
            Assert.InRange(level * 0.49, area * 0.97, area * 1.03);
        }
    }

    [Fact]
    public void The_road_is_level_from_side_to_side_and_the_ground_lies_at_its_height()
    {
        (WalkedGround ground, LevelPlace town, LevelPlace yard, LevelRoad road, _) = Built;
        Assert.Equal((town.X, town.Z, town.Height), (road.Line[0].X, road.Line[0].Z, road.Line[0].Height));
        Assert.Equal((yard.X, yard.Z, yard.Height), (road.Line[^1].X, road.Line[^1].Z, road.Line[^1].Height), (a, b) => Math.Abs(a.Item3 - b.Item3) < 1e-9 && a.Item1 == b.Item1 && a.Item2 == b.Item2);
        Assert.InRange(road.Steepest, 0, Rules.Steepest + 1e-9);
        for (int i = 0; i + 1 < road.Line.Count; i++)
        {
            (RoadPoint a, RoadPoint b) = (road.Line[i], road.Line[i + 1]);
            if (road.Crossings.Any(c => a.Along >= c.From.Along - 1e-9 && a.Along <= c.To.Along + 1e-9)) continue;
            Assert.Equal(a.Height, ground.HeightAt(a.X, a.Z), 0.01);
            Assert.Equal(road, ground.At(a.X, a.Z).Road);
            double length = b.Along - a.Along, acrossX = -(b.Z - a.Z) / length, acrossZ = (b.X - a.X) / length;
            foreach (double side in (double[])[-Rules.HalfWidth, Rules.HalfWidth])
                if (ground.At(a.X + acrossX * side, a.Z + acrossZ * side) is { Water: WaterKind.None } edge && !road.Crossings.Any(c => Metres(c.From, a.X, a.Z) < 6 || Metres(c.To, a.X, a.Z) < 6))
                    Assert.Equal(a.Height, edge.Height, 0.3);
        }
    }

    [Fact]
    public void A_river_goes_on_flowing_under_a_road()
    {
        (WalkedGround ground, _, _, LevelRoad road, RiverPoint river) = Built;
        RoadCrossing crossing = Assert.Single(road.Crossings);
        output.WriteLine($"{crossing}");
        Assert.Equal(WaterKind.River, crossing.Water);
        Assert.False(crossing.Ford);
        Assert.InRange(crossing.Length, 2 * river.HalfWidth, 4 * river.HalfWidth + 6);
        Assert.Equal(crossing.From.Height, crossing.To.Height);
        Assert.True(crossing.From.Height >= crossing.WaterSurface + 0.3);
        // Both banks are dry, and the road reaches them.
        foreach (RoadPoint bank in (RoadPoint[])[crossing.From, crossing.To])
        {
            Assert.Contains(bank, road.Line);
            WalkedSpot spot = ground.At(bank.X, bank.Z);
            Assert.Equal(WaterKind.None, spot.Water);
            Assert.Equal(bank.Height, spot.Height, 0.05);
        }
        // Wherever there was water there still is, as deep as before, with the road's banks and the skirts beside it.
        int wet = 0, under = 0;
        for (double z = river.Z - 40; z < river.Z + 40; z += 0.5)
            for (double x = river.X - 40; x < river.X + 40; x += 0.5)
            {
                WalkedSpot before = ground.Natural(x, z), after = ground.At(x, z);
                if (after.Crossing is not null) under++;
                if (before.Water == WaterKind.None) { Assert.Equal(WaterKind.None, after.Water); continue; }
                wet++;
                Assert.Equal((before.Height, before.Water, before.WaterSurface), (after.Height, after.Water, after.WaterSurface));
            }
        Assert.True(wet > 1000 && under > 4 * crossing.Length * 2 * Rules.HalfWidth * 0.8, $"{wet} points in water and {under} under the bridge.");
        RoadPoint middle = road.Line.First(p => p.Along > crossing.From.Along + crossing.Length / 2 - 1);
        Assert.Equal((crossing, 1), (ground.At(middle.X, middle.Z).Crossing, ground.At(middle.X, middle.Z).RoadShare));
    }

    [Fact]
    public void Shallow_water_is_forded_and_the_road_goes_down_to_its_bed()
    {
        (WalkedGround ground, LevelPlace town, LevelPlace yard, LevelRoad bridge, _) = Built;
        double deepest = bridge.Crossings[0].Deepest;
        LevelRoad ford = ground.Plan("ford", [.. bridge.Line.Select(p => (p.X, p.Z))], Rules with { FordTo = deepest + 0.1 });
        // It would meet the road that is there already, so it is planned without that.
        WalkedGround before = new(Map, Seed, Bumpy, [town, yard]);
        ford = before.Plan("ford", [.. bridge.Line.Select(p => (p.X, p.Z))], Rules with { FordTo = deepest + 0.1 });
        RoadCrossing crossing = Assert.Single(ford.Crossings);
        Assert.True(crossing.Ford);
        Assert.True(crossing.From.Height < bridge.Crossings[0].From.Height && crossing.From.Height >= crossing.WaterSurface);
        Assert.Contains(ford.Line, p => p.Along > crossing.From.Along && p.Along < crossing.To.Along && p.Height < crossing.WaterSurface - deepest * 0.8);
        Assert.InRange(ford.Steepest, 0, Rules.Steepest + 1e-9);
    }

    [Fact]
    public void Adding_and_taking_away_changes_only_the_land_it_says()
    {
        LevelPlace site = LevelPlace.Rectangle("site", 600, 700, 30, 14, 1, 0, 9);
        WalkedGround ground = new(Map, Seed, Bumpy);
        site = site with { Height = ground.NaturalHeight(site) + 1 };
        LevelRoad road = ground.Plan("road", [(560, 650), (590, 690), (680, 720)], new());
        GroundPatch patch = new(500, 600, 1, 220, 180);
        WalkedSpot[] before = new WalkedSpot[patch.Count], after = new WalkedSpot[patch.Count];
        ground.Fill(patch, before);
        foreach (Func<LandRectangle> change in (Func<LandRectangle>[])[() => ground.Add(site), () => ground.Add(road), () => ground.Remove(site)!.Value, () => ground.Remove(road)!.Value])
        {
            ground.Fill(patch, before);
            LandRectangle where = change();
            ground.Fill(patch, after);
            int changed = 0;
            for (int i = 0; i < patch.Count; i++)
            {
                if (before[i] == after[i]) continue;
                changed++;
                (double x, double z) = (patch.X(i % 220), patch.Z(i / 220));
                Assert.True(x >= where.West && x <= where.East && z >= where.North && z <= where.South, $"{x}, {z} has changed, outside {where}.");
            }
            Assert.True(changed > 300, $"Only {changed} points have changed.");
        }
        Assert.Null(ground.Remove(site));
        Assert.Empty(ground.Places);
        for (int i = 0; i < patch.Count; i++) Assert.Equal(ground.Natural(patch.X(i % 220), patch.Z(i / 220)), after[i]);
    }

    [Fact]
    public async Task Workers_get_a_patch_from_before_or_after_a_change_and_never_half_of_each()
    {
        WalkedGround ground = new(Map, Seed, new());
        LevelPlace site = LevelPlace.Round("site", 600, 700, 200, 90, 0);
        GroundPatch patch = new(560, 660, 2, 40, 40);
        using CancellationTokenSource done = new();
        Task change = Task.Run(() =>
        {
            for (int i = 0; i < 300; i++) { ground.Add(site); ground.Remove(site); }
            done.Cancel();
        });
        int seen = 0;
        Parallel.For(0, 4, _ =>
        {
            WalkedSpot[] spots = new WalkedSpot[patch.Count];
            do
            {
                ground.Fill(patch, spots);
                Assert.Single(spots.Select(spot => spot.Place).Distinct());
                Interlocked.Increment(ref seen);
            } while (!done.IsCancellationRequested);
        });
        await change;
        Assert.True(seen >= 4);
    }

    [Fact]
    public void A_road_that_begins_at_a_places_middle_does_not_turn_back_in_it()
    {
        LevelPlace from = LevelPlace.Round("from", 0, 0, 20, 5, 5), to = LevelPlace.Round("to", 200, 0, 20, 5, 5);
        // The routes begin and end at the node nearest each, which here lies on the far side of its middle.
        (double X, double Z)[] line = LevelPlace.Join(from, [(-10, 3), (6, 3), (22, 3), (100, 30), (178, 3), (194, 3), (210, 3)], to);
        Assert.Equal([(0, 0), (22, 3), (100, 30), (178, 3), (200, 0)], line);
        Assert.Equal([(0, 0), (200, 0)], LevelPlace.Join(from, [(5, 5)], to));
    }

    // ---- On land drawn by hand, where the right answer is known.

    /// <summary>Land with the heights of a function, without rivers and with the sea far below.</summary>
    /// <param name="full">With it a river runs along x = 0 that is this full: 8 m wide, 1 m deep, and 1 m high if it were full.</param>
    private sealed class Drawn(Func<double, double, double> height, double sea = -100, double? full = null) : ILand
    {
        public HeightSettings Heights { get; } = new() { WaterLevel = sea, Lowest = -200 };
        public WaterSettings Water { get; } = new();
        public Ground WithoutRivers(double x, double z) => new(height(x, z), .5, .5, 0, 1);
        public NearRiver? RiverAt(double x, double z) => full is double share && Math.Abs(x) < 12 ? new(0, Math.Abs(x), 1, 4, 1, 4, 0, 1, share) : null;

        public Ground Cut(Ground land, NearRiver river)
        {
            if (!river.InChannel) return land;
            double bed = river.Surface - river.Depth * (1 - Math.Pow(river.Distance / river.HalfWidth, 2));
            return river.Full > 0 && river.WaterSurface > bed ? land with { Elevation = bed, RiverSurface = river.WaterSurface } : land with { Elevation = bed };
        }
    }

    [Theory]
    [InlineData(1, 1, false)]
    [InlineData(0.4, 0.4, true)]
    [InlineData(0, 0, true)]
    public void A_river_is_as_deep_as_the_water_in_it_and_keeps_all_of_its_bed(double full, double deep, bool fords)
    {
        WalkedGround ground = new(new Drawn((_, _) => 1.4, full: full), Seed, new());
        LevelRoad road = ground.Plan("over", [(-50, 0), (50, 0)], new());
        ground.Add(road);
        RoadCrossing over = Assert.Single(road.Crossings);
        Assert.Equal((fords, full > 0 ? WaterKind.River : WaterKind.None), (over.Ford, over.Water));
        Assert.Equal(deep, over.Deepest, 0.01);
        Assert.Equal(full > 0 ? full : double.NegativeInfinity, over.WaterSurface);
        // From bank to bank, also where the sides of the bed are dry.
        Assert.True(over.From.X <= -4 && over.To.X >= 4);
        for (double x = -3.9; x < 4; x += 0.1) Assert.Equal(ground.Natural(x, 0).Height, ground.HeightAt(x, 0));
        if (fords) Assert.All(road.Line, p => Assert.Equal(ground.HeightAt(p.X, p.Z), p.Height, 0.05));
    }

    [Fact]
    public void A_narrow_ford_goes_down_to_its_bed_too()
    {
        WalkedGround ground = new(new Drawn((x, _) => x > -0.5 && x < 1.5 ? -0.3 : 1, sea: 0), Seed, new());
        LevelRoad road = ground.Plan("ford", [(-10, 0), (10, 0)], new());
        RoadCrossing ford = Assert.Single(road.Crossings);
        Assert.Equal((true, 0.3), (ford.Ford, ford.Deepest));
        Assert.Equal([-0.3, -0.3], road.Line.Where(p => p.X is > -0.5 and < 1.5).Select(p => p.Height));
    }

    [Fact]
    public void A_road_over_a_bank_is_cut_as_much_as_it_is_filled()
    {
        // A step of 6 m. At one in ten that takes 60 m, and the least that is possible is 3 m of each.
        WalkedGround ground = new(new Drawn((x, _) => x < 0 ? 0 : 6), Seed, new());
        LevelRoad road = ground.Plan("over", [(-200, 0), (200, 0)], new() { Steepest = 0.1, Evens = 0 });
        Assert.Equal(0.1, road.Steepest, 1e-9);
        Assert.Equal(3, road.MostFilled, 0.11);
        Assert.Equal(3, road.MostCut, 0.11);
        Assert.Equal((0, 6), (road.Line[0].Height, road.Line[^1].Height));
        Assert.Equal(400, road.Length, 1e-9);
        // On a slope it can follow it lies on the ground, and short bumps it cuts through.
        LevelRoad along = new WalkedGround(new Drawn((x, _) => 0.08 * x + 0.3 * Math.Sin(x)), Seed, new()).Plan("along", [(-200, 0), (200, 0)], new());
        Assert.InRange(along.MostFilled, 0.2, 0.5);
        Assert.InRange(along.Line.Skip(10).SkipLast(10).Max(p => Math.Abs(p.Height - 0.08 * p.X)), 0, 0.1);
    }

    [Fact]
    public void Only_places_that_leave_no_other_way_make_a_road_steeper()
    {
        LevelPlace low = LevelPlace.Round("low", 0, 0, 10, 0, 5), high = LevelPlace.Round("high", 60, 0, 10, 12, 5), far = LevelPlace.Round("far", 400, 0, 10, 0, 5);
        WalkedGround ground = new(new Drawn((_, _) => 2), Seed, new(), [low, high, far]);
        RoadRules rules = new() { Steepest = 0.1, HalfWidth = 2 };
        LevelRoad steep = ground.Plan("steep", [(0, 0), (60, 0)], rules), gentle = ground.Plan("gentle", [(60, 0), (400, 0)], rules), both = ground.Plan("both", [(0, 0), (60, 0), (400, 0)], rules);
        // 12 m from edge to edge, where it has 40 m, less the road's own width before each.
        Assert.Equal(12.0 / 36, steep.Steepest, 0.02);
        Assert.Equal(0.1, gentle.Steepest, 1e-9);
        Assert.Equal(steep.Steepest, both.Steepest, 1e-9);
        Assert.All(both.Line.Where(p => p.X > 72).Zip(both.Line.Where(p => p.X > 72).Skip(1)), leg => Assert.InRange(Math.Abs(leg.Second.Height - leg.First.Height) / (leg.Second.Along - leg.First.Along), 0, 0.1 + 1e-9));
    }

    /// <summary>Then the highest and the lowest it may lie are the same, and worked out from either end they differ in the last digits.</summary>
    [Fact]
    public void Between_two_places_a_road_can_be_exactly_as_steep_as_it_has_to_be()
    {
        for (int i = 0; i < 300; i++)
        {
            double height = 5 + i * .0371, x = 40 + i * .13;
            WalkedGround ground = new(new Drawn((_, _) => 2), Seed, new(), [LevelPlace.Round("low", -40, .3, 12, 4.1, 8), LevelPlace.Round("high", x, 0, 12, height, 8)]);
            LevelRoad road = ground.Plan("up", [(-40, .3), (x, 0)], new() { Steepest = .001 });
            Assert.Equal((4.1, height), (road.Line[0].Height, road.Line[^1].Height));
        }
    }

    [Fact]
    public void A_road_meets_one_that_is_there_already_at_its_height()
    {
        WalkedGround ground = new(new Drawn((x, z) => 3 * Math.Sin(x / 20) + 0.05 * z), Seed, new());
        LevelRoad first = ground.Plan("first", [(-150, 0), (150, 0)], new());
        ground.Add(first);
        LevelRoad second = ground.Plan("second", [(33, -120), (33, 0), (40, 120)], new());
        ground.Add(second);
        RoadPoint meets = second.Line.Single(p => p.X == 33 && p.Z == 0);
        Assert.Equal(Along(first, 33 + 150), meets.Height, 0.05);
        Assert.Equal(meets.Height, ground.HeightAt(33, 0), 0.05);
        // Across the meeting no step is higher than the roads are steep.
        for (double z = -12; z < 12; z += 0.25)
            for (double x = 21; x < 45; x += 0.25) Assert.InRange(Math.Abs(ground.HeightAt(x + 0.01, z) - ground.HeightAt(x, z)), 0, 0.03);
    }

    [Fact]
    public void Where_two_places_are_close_each_stays_level_and_the_ground_between_leads_from_one_to_the_other()
    {
        LevelPlace low = LevelPlace.Round("low", 0, 0, 10, 1, 20), high = LevelPlace.Round("high", 28, 0, 10, 5, 20);
        WalkedGround ground = new(new Drawn((_, _) => 40), Seed, new(), [low, high]);
        Assert.Equal((1, 5), (ground.HeightAt(10, 0), ground.HeightAt(18, 0)));
        double before = 1;
        for (double x = 10; x <= 18; x += 0.05)
        {
            double height = ground.HeightAt(x, 0);
            Assert.InRange(height - before, -0.05, 0.5);
            before = height;
        }
        // Laid in the other order they are the same.
        WalkedGround turned = new(new Drawn((_, _) => 40), Seed, new(), [high, low]);
        Assert.Equal(ground.HeightAt(14, 3), turned.HeightAt(14, 3), 1e-9);
    }

    [Fact]
    public void Blocks_of_a_town_that_touch_each_keep_their_height_up_to_the_edge_between_them()
    {
        // Four turned the same way about one corner, up to 3 m apart in height, on ground far below.
        const double turn = 0.4, side = 16;
        (double cos, double sin) = (Math.Cos(turn), Math.Sin(turn));
        LevelPlace Block(string name, int along, int across, double height) => LevelPlace.Rectangle(name, 100 + side / 2 * (along * cos - across * sin), 50 + side / 2 * (along * sin + across * cos), side, side, turn, height, 12);
        LevelPlace[] blocks = [Block("a", -1, -1, 20), Block("b", 1, -1, 21), Block("c", -1, 1, 22), Block("d", 1, 1, 23)];
        WalkedGround one = new(new Drawn((_, _) => 5), Seed, new(), blocks), other = new(new Drawn((_, _) => 5), Seed, new());
        foreach (int i in (int[])[2, 0, 3, 1]) other.Add(blocks[i]);
        for (double across = -side - 14; across <= side + 14; across += 0.25)
            for (double along = -side - 14; along <= side + 14; along += 0.25)
            {
                (double x, double z) = (100 + along * cos - across * sin, 50 + along * sin + across * cos);
                WalkedSpot spot = one.At(x, z), turned = other.At(x, z);
                Assert.Equal(spot.Height, turned.Height, 1e-9);
                if (Math.Abs(along) > side || Math.Abs(across) > side) continue;
                // The edge itself belongs to the higher one.
                LevelPlace block = blocks[(along >= 0 ? 1 : 0) + (across >= 0 ? 2 : 0)];
                Assert.Equal((block.Height, block, 1), (spot.Height, spot.Place, spot.PlaceShare));
                Assert.Equal(block, turned.Place);
            }
        // A road through the town has its steps, and is no steeper than it may be outside it.
        LevelRoad road = one.Plan("out", [(100 - 6 * cos, 50 - 6 * sin - 1), (100 + 6 * cos, 50 + 6 * sin - 1), (100 + 260 * cos, 50 + 260 * sin)], new() { Steepest = 0.1 });
        Assert.Equal(0.1, road.Steepest, 1e-9);
    }

    [Fact]
    public void A_deck_is_lower_before_the_road_is_steeper_and_never_at_the_water()
    {
        // A channel 6 m wide and 2 m deep, and a place beside it, not far from the bank.
        LevelRoad Over(double height, double middle)
        {
            WalkedGround ground = new(new Drawn((x, _) => Math.Abs(x) < 3 ? -2 : 1, sea: 0), Seed, new(), [LevelPlace.Round("place", middle, 0, 10, height, 5)]);
            return ground.Plan("over", [(middle, 0), (60, 0)], new() { Steepest = 0.1, Clearance = 2, HalfWidth = 1, FordTo = 0 });
        }
        Assert.Equal((2, 0.1), (Over(1, -60).Crossings[0].Clearance, Over(1, -60).Steepest), (a, b) => Math.Abs(a.Item1 - b.Item1) + Math.Abs(a.Item2 - b.Item2) < 1e-9);
        LevelRoad low = Over(0.5, -20), lowest = Over(-1, -20);
        Assert.InRange(low.Crossings[0].Clearance, 0.8, 1.2);
        Assert.Equal(0.1, low.Steepest, 1e-9);
        Assert.InRange(lowest.Crossings[0].Clearance, 0.1, 0.3);
        Assert.InRange(lowest.Steepest, 0.15, 0.3);
    }

    [Fact]
    public void A_shore_stays_one_beside_a_place_and_a_road()
    {
        // The land falls into the sea at x = 0, one in ten.
        WalkedGround ground = new(new Drawn((x, _) => x / 10, sea: 0), Seed, new(), [LevelPlace.Round("port", 30, 0, 20, 3, 30)]);
        LevelRoad shore = ground.Plan("along the shore", [(4, -100), (4, 100)], new() { HalfWidth = 2, Skirt = 5 });
        Assert.Empty(shore.Crossings);
        ground.Add(shore);
        // Straight into the sea it is a crossing from where the beach is firm enough for a road.
        Assert.InRange(ground.Plan("into the sea", [(40, 80), (-20, 80)], new()).Crossings[0].From.X, 1, 7);
        for (double z = -90; z < 90; z += 3.1)
            for (double x = -20; x < 40; x += 0.37)
            {
                WalkedSpot spot = ground.At(x, z);
                Assert.Equal(x < 0 ? WaterKind.Sea : WaterKind.None, x == 0 ? WaterKind.None : spot.Water);
                if (x < 0) Assert.Equal(x / 10, spot.Height);
                Assert.InRange(ground.HeightAt(x + 0.01, z) - spot.Height, -0.02, 0.05);
            }
    }

    [Fact]
    public void Bumps_go_by_the_place_and_leave_the_shore_alone()
    {
        Drawn slope = new((x, z) => 0.3 * z, sea: 0);
        List<LayerPoint> asked = [];
        WalkedGround plain = new(slope, Seed, new() { Layers = [new(20, 2)] });
        WalkedGround weighed = new(slope, Seed, new() { Layers = [new(20, 2) { ReadsSlope = true, Weight = at => { lock (asked) asked.Add(at); return 0.5; } }] });
        Assert.Equal(0.3 * 100 + (plain.HeightAt(7, 100) - 0.3 * 100) / 2, weighed.HeightAt(7, 100), 1e-12);
        Assert.Equal((7, 100), (asked[0].X, asked[0].Z));
        Assert.Equal((0, 0.3), (asked[0].SlopeX, asked[0].SlopeZ), (a, b) => Math.Abs(a.Item1 - b.Item1) + Math.Abs(a.Item2 - b.Item2) < 1e-12);
        Assert.Equal(0.3 * 2, plain.HeightAt(7, 2), 0.2);
        Assert.Equal(-3, plain.HeightAt(7, -10));
        double most = Enumerable.Range(0, 2000).Max(i => Math.Abs(plain.HeightAt(i * 3.7, 200) - 60));
        Assert.InRange(most, 1, 2);
        // The layers have noise of their own, which a salt keeps when another is put before it.
        ReliefLayer layer = new(20, 2) { Salt = 9 };
        double alone = new WalkedGround(slope, Seed, new() { Layers = [layer] }).HeightAt(7, 100), second = new WalkedGround(slope, Seed, new() { Layers = [new(20, 0), layer] }).HeightAt(7, 100);
        Assert.Equal(alone, second);
    }

    [Fact]
    public void Slope_is_measured_over_a_distance_of_its_own()
    {
        WalkedGround ground = new(new Drawn((x, z) => 0.2 * x - 0.1 * z), Seed, new());
        WalkedSpot spot = ground.At(12.34, 56.78);
        Assert.Equal(0.2, spot.SlopeX, 1e-9);
        Assert.Equal(-0.1, spot.SlopeZ, 1e-9);
        // A furrow narrower than that hardly counts.
        WalkedGround furrowed = new(new Drawn((x, _) => 0.02 * Math.Sin(x * 40)), Seed, new());
        Assert.InRange(Enumerable.Range(0, 100).Max(i => furrowed.At(i * 0.37, 0).Slope), 0, 0.03);
    }

    [Fact]
    public void It_can_be_laid_on_land_in_pieces()
    {
        (RiverNetwork rivers, _) = RiverNetwork.Make(Map, new() { NetworkSpacing = 64, PieceSize = 4096, PieceBlend = 256, PieceMargin = 256 });
        LandPieces pieces = new(rivers);
        WalkedGround ground = new(pieces, Seed, Bumpy, [LevelPlace.Round("site", 600, 700, 20, 50, 10)]);
        RiverPoint river = pieces.Piece(0, 0).Rivers.Reaches.SelectMany(line => line).First(p => Math.Abs(p.X) < 1800 && Math.Abs(p.Z) < 1800 && pieces.At(p.X, p.Z).InRiver);
        WalkedSpot[] spots = new WalkedSpot[400];
        // On the site, at a river, and across the borders between two pieces and between four.
        foreach ((double west, double north, double step) in (ReadOnlySpan<(double, double, double)>)[(575, 690, 1), (river.X - 4, river.Z - 4, 0.5), (2020, 100, 3), (1700, 1700, 40)])
        {
            GroundPatch patch = new(west, north, step, 20, 20);
            ground.Fill(patch, spots);
            for (int i = 0; i < 400; i++)
            {
                Assert.Equal(ground.At(patch.X(i % 20), patch.Z(i / 20)), spots[i]);
                Assert.Equal(pieces.At(patch.X(i % 20), patch.Z(i / 20)), spots[i].Land);
            }
        }
    }

    private static double Along(LevelRoad road, double along)
    {
        int leg = Enumerable.Range(0, road.Line.Count - 1).First(i => road.Line[i + 1].Along >= along);
        (RoadPoint a, RoadPoint b) = (road.Line[leg], road.Line[leg + 1]);
        return a.Height + (b.Height - a.Height) * (along - a.Along) / (b.Along - a.Along);
    }

    private static double Metres(RoadPoint a, double x, double z) => Math.Sqrt((a.X - x) * (a.X - x) + (a.Z - z) * (a.Z - z));
}
