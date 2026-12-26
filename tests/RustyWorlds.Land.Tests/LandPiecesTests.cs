using Xunit.Abstractions;

namespace RustyWorlds.Land.Tests;

/// <summary>Land to walk on, made piece by piece from a large map and its rivers.</summary>
public class LandPiecesTests(ITestOutputHelper output)
{
    private static readonly LandMap Map = HighRange.Make(1, size: 128_000);
    private static readonly RiverNetwork Network = HighRange.Rivers(Map, HighRange.FineInSmallPieces);
    private static readonly double Size = HighRange.FineInSmallPieces.PieceSize, Blend = HighRange.FineInSmallPieces.PieceBlend;
    /// <summary>Shared by the tests that only look. Its piece at West, 0 is in the wet west.</summary>
    private static readonly LandPieces Land = new(Network, keep: 60);
    private const int West = -9;

    [Fact]
    public void There_is_no_step_between_pieces()
    {
        const double Hair = 1e-4;
        double border = (West + 0.5) * Size, most = 0;
        for (double z = -Size; z < Size; z += 7)
            foreach (double x in (double[])[border - Blend, border, border + Blend])
            {
                Ground a = Land.At(x - Hair, z), b = Land.At(x + Hair, z);
                most = Math.Max(most, Math.Abs(a.Elevation - b.Elevation));
                Assert.True(Math.Abs(a.Elevation - b.Elevation) < 0.01, $"A step of {b.Elevation - a.Elevation:F2} m at {x:F0}, {z:F0}.");
                Assert.Equal(a.Moisture, b.Moisture, 1e-3);
            }
        // They aren't just the same land there: without blending the two would be apart.
        LandPiece west = Land.Piece(West, 0), east = Land.Piece(West + 1, 0);
        double apart = Enumerable.Range(-60, 120).Max(k => Math.Abs(west.Land.WithoutRivers(border - west.MiddleX, k * 30).Elevation - east.Land.WithoutRivers(border - east.MiddleX, k * 30).Elevation));
        Assert.True(apart > 0.5, $"The two are only {apart:F2} m apart.");
    }

    [Fact]
    public void It_is_the_same_land_whichever_piece_was_made_first()
    {
        // This one forgets each piece as soon as it needs another, and so makes them again and again, from the last to the first.
        LandPieces forgetful = new(Network, keep: 1);
        for (int k = 12; k > 0; k--)
        {
            // Every other one near a border, where both have a share.
            double x = (West + k / 12.0) * Size + (k % 2 == 0 ? 0 : 0.5 * Size - k / 12.0 * Size - 20 * k), z = (0.4 - LandNoise.Unit(2, k, 0) * 0.8) * Size;
            Assert.Equal(Land.At(x, z), forgetful.At(x, z));
        }
    }

    [Fact]
    public void Rivers_go_on_from_piece_to_piece_and_never_run_on_a_dam()
    {
        // The river with the most water of those through the middle of the piece in the west, for as far as it goes there and beyond.
        double middle = West * Size;
        int reach = Network.Near(middle - Size, -Size, middle + Size, Size)
            .Where(r => Network.Line(r).Any(p => Math.Abs(p.X - middle) < Size / 2 && Math.Abs(p.Z) < Size / 2))
            .MaxBy(r => Network.Discharge[Network.Paths[r][0]]);
        HashSet<(int, int)> crossed = [];
        double before = double.PositiveInfinity;
        int dams = 0, places = 0;
        for (int r = reach; r >= 0 && crossed.Count < 4; r = Network.Downstream[r])
            foreach (RiverPoint p in Network.Line(r).Where((_, k) => k % 5 == 0))
            {
                Ground river = Land.At(p.X, p.Z);
                if (!river.InRiver) continue;
                crossed.Add(Land.Owner(p.X, p.Z));
                // Another river that joins it here may be a little higher.
                Assert.True(river.RiverSurface <= before + 0.5, $"It climbs from {before:F1} to {river.RiverSurface:F1} m at {p.X:F0}, {p.Z:F0}.");
                Assert.True(river.Elevation < river.RiverSurface, $"No water at {p.X:F0}, {p.Z:F0}.");
                before = Math.Min(before, river.RiverSurface);
                NearRiver near = Land.RiverAt(p.X, p.Z)!.Value;
                double beside = near.HalfWidth + near.Bank;
                places++;
                if (Land.At(p.X - near.DownZ * beside, p.Z + near.DownX * beside).Elevation < river.RiverSurface - 0.5
                    && Land.At(p.X + near.DownZ * beside, p.Z - near.DownX * beside).Elevation < river.RiverSurface - 0.5) dams++;
            }
        Assert.True(crossed.Count >= 2, "It stays in one piece.");
        Assert.True(dams <= places / 100, $"It runs on a dam at {dams} of {places} places.");
    }

    /// <summary>The network's lines know nothing of the pieces' own ground, so a river finds its level only when it is asked for.</summary>
    [Fact]
    public void A_river_meets_a_lake_and_the_sea_at_their_level_in_pieces_too()
    {
        double Still(double x, double z) => Math.Max(Map.Heights.WaterLevel, Land.WithoutRivers(x, z).LakeSurface);
        int mouths = 0;
        double highest = 0, leans = 0;
        // The piece where most rivers come to their end in a lake or the sea.
        bool Ends(int node) => Map.WithoutRivers(Network.Grid.X(node), Network.Grid.Z(node)) is Ground end && end.Elevation < Math.Max(Map.Heights.WaterLevel, end.LakeSurface);
        foreach (int reach in Enumerable.Range(0, Network.Paths.Count).Where(r => Ends(Network.Paths[r][^1]))
            .GroupBy(r => Land.Owner(Network.Grid.X(Network.Paths[r][^1]), Network.Grid.Z(Network.Paths[r][^1]))).OrderByDescending(at => at.Count()).First())
        {
            RiverPoint[] line = [.. Network.Line(reach).TakeLast(200)];
            bool wasOut = true;
            foreach (RiverPoint p in line)
            {
                (double still, NearRiver near) = (Still(p.X, p.Z), Land.RiverAt(p.X, p.Z)!.Value);
                bool isOut = Land.WithoutRivers(p.X, p.Z).Elevation <= still;
                if (isOut) Assert.True(near.Surface <= Math.Max(still, p.Surface) && Land.At(p.X, p.Z).RiverSurface <= still + 1e-9, $"The river stands {near.Surface - still:F2} m above the water it has come to at {p.X:F0}, {p.Z:F0}.");
                if (isOut && !wasOut) (mouths, highest) = (mouths + 1, Math.Max(highest, p.Surface - still));
                wasOut = isOut;
                double half = .9 * p.HalfWidth;
                // Where another river joins it, its two sides may belong to different ones.
                if (Land.RiverAt(p.X - near.DownZ * half, p.Z + near.DownX * half) is NearRiver left && Land.RiverAt(p.X + near.DownZ * half, p.Z - near.DownX * half) is NearRiver right
                    && left.Reach == right.Reach) leans = Math.Max(leans, isOut ? Math.Abs(left.Surface - right.Surface) : 0);
            }
        }
        output.WriteLine($"{mouths} mouths, at the highest {highest:F2} m before, leans {leans:F3} m at most");
        Assert.True(mouths > 0 && highest > .1, $"{mouths} mouths, and none was more than {highest:F2} m too high before.");
        Assert.InRange(leans, 0, .15);
    }

    [Fact]
    public void Its_heights_are_those_of_the_map_with_hills_and_valleys()
    {
        List<double> off = [];
        for (double x = (West - 0.5) * Size; x < (West + 1.5) * Size; x += 90)
            for (double z = -Size / 2; z < Size / 2; z += 90) off.Add(Land.WithoutRivers(x, z).Elevation - Map.WithoutRivers(x, z).Elevation);
        Assert.InRange(off.Average(), -60, 20);
        Assert.True(off.Max() - off.Min() > 40, "It has no hills.");
    }

    [Fact]
    public void A_lake_of_the_map_is_there()
    {
        LandPieces land = new(Network, keep: 4);
        LandGrid grid = Map.Fields.Grid;
        foreach (bool closed in (bool[])[true, false])
        {
            (Lake lake, int node) = Map.Lakes.Where(lake => lake.Closed == closed).SelectMany(lake => lake.Nodes.Select(node => (lake, node)))
                .First(at => Map.WithoutRivers(grid.X(at.node), grid.Z(at.node)).InLake);
            Ground bed = land.WithoutRivers(grid.X(node), grid.Z(node));
            Assert.True(bed.InLake);
            Assert.Equal(lake.Level, bed.LakeSurface);
            Assert.Equal(Map.WithoutRivers(grid.X(node), grid.Z(node)).Elevation, bed.Elevation, 1.0);
        }
    }

    [Fact]
    public async Task Pieces_can_be_made_ahead_and_are_kept()
    {
        int made = 0;
        LandPieces land = new(Network, keep: 4, made: (_, took) =>
        {
            Assert.True(took > TimeSpan.Zero);
            Interlocked.Increment(ref made);
        });
        // About a corner where four meet.
        double x = (West + 0.5) * Size, z = 0.5 * Size;
        Assert.False(land.Ready(x - 100, z - 100, x + 100, z + 100));
        await Task.WhenAll(land.Prepare(x - 100, z - 100, x + 100, z + 100), land.Prepare(x, z, x, z));
        Assert.True(land.Ready(x - 100, z - 100, x + 100, z + 100));
        Assert.Equal(4, made);
        for (int k = -90; k < 90; k += 10) land.At(x + k, z - k);
        Assert.Equal(4, made);

        // Asking for what is there costs no memory, even where all four have a share. .NET's count can be out by some 8 KB, and the smallest
        // object takes 24 bytes, so one for each question would still be far over this.
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 1000; k++) land.At(x + k % 7, z - k % 5);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 12_000);

        // A fifth takes the place of the one that was asked for longest ago.
        land.Piece(West + 5, 0);
        Assert.False(land.Ready(x - 100, z - 100, x + 100, z + 100));
        land.At(x, z);
        Assert.InRange(made, 6, 9);
    }

    [Fact]
    public void How_many_are_kept_can_change()
    {
        int made = 0;
        LandPieces land = new(Network, keep: 1, made: (_, _) => made++);
        land.Keep = 2;
        land.Piece(West, 0);
        land.Piece(West + 1, 0);
        land.Piece(West, 0);
        Assert.Equal(2, made);
        land.Keep = 1;
        Assert.Equal((true, false), (land.IsMade(West, 0), land.IsMade(West + 1, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => land.Keep = 0);
    }

    [Fact]
    public async Task What_is_made_ahead_takes_no_place_from_the_rest_of_it()
    {
        List<(int, int)> made = [];
        using ManualResetEventSlim goOn = new(true);
        LandPieces land = new(Network, keep: 2, made: (piece, _) =>
        {
            goOn.Wait();
            lock (made) made.Add((piece.X, piece.Z));
        });
        double border = (West + 0.5) * Size;
        // The one in the west was asked for longest ago, and is wanted again together with its neighbour.
        land.Piece(West, 0);
        land.Piece(West - 1, 0);
        await land.Prepare(border, 0, border, 0);
        Assert.True(land.Ready(border, 0, border, 0));
        Assert.Equal([(West, 0), (West - 1, 0), (West + 1, 0)], made);

        // Also where the new one comes first, and where the other is still being made.
        await land.Prepare(border - Size, 0, border - Size, 0);
        Assert.Equal((West - 1, 0), made[^1]);
        goOn.Reset();
        Task first = land.Prepare(border - 2 * Size, 0, border - 2 * Size, 0), next = land.Prepare(border - 3 * Size, 0, border - 3 * Size, 0);
        goOn.Set();
        await Task.WhenAll(first, next);
        Assert.True(land.Ready(border - 3 * Size, 0, border - 3 * Size, 0));
        Assert.Equal(6, made.Count);
    }

    [Fact]
    public async Task A_piece_that_was_let_go_while_it_was_made_is_there_when_it_is_wanted_again()
    {
        using ManualResetEventSlim goOn = new(false), begun = new(false);
        LandPieces land = new(Network, keep: 1, made: (_, _) =>
        {
            begun.Set();
            goOn.Wait();
        });
        double x = West * Size;
        Task first = land.Prepare(x, 0, x, 0);
        begun.Wait();
        Task other = land.Prepare(x + Size, 0, x + Size, 0), again = land.Prepare(x, 0, x, 0);
        goOn.Set();
        await again;
        Assert.True(land.Ready(x, 0, x, 0));
        await Task.WhenAll(first, other);
    }

    [Fact]
    public void A_gorge_has_no_valley_and_ground_can_be_kept()
    {
        LandPieces gorge = new(Network, gorge: (_, _, _) => true), kept = new(Network, stays: (x, _) => x < West * Size);
        double[] Mean(LandPieces land) => [.. new[] { -1, 1 }.Select(side => Enumerable.Range(1, 40).SelectMany(a => Enumerable.Range(-20, 40).Select(b => land.WithoutRivers(West * Size + side * a * 40, b * 90).Elevation)).Average())];
        double[] plain = Mean(Land), withGorge = Mean(gorge), withKept = Mean(kept);
        Assert.True(withGorge.Zip(plain).All(m => m.First > m.Second + 1), $"{withGorge[0]:F1} and {withGorge[1]:F1} m on average, and {plain[0]:F1} and {plain[1]:F1} with valleys.");
        // Only its own side is kept.
        Assert.True(withKept[0] > plain[0] + 1);
        Assert.Equal(plain[1], withKept[1], 0.5);
    }

    [Fact]
    public void A_game_can_have_a_field_of_its_own_for_each_piece()
    {
        double x = (West + 0.5) * Size + 60, z = 300;
        Assert.Equal(Land.WithoutRivers(x, z).Elevation, Land.Between(piece => [.. piece.Land.Fields.Elevation.Select(h => (double)h)], x, z), 1e-9);
    }
}
