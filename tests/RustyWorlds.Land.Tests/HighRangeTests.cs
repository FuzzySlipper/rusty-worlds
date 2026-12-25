using System.Diagnostics;
using Xunit.Abstractions;

namespace RustyWorlds.Land.Tests;

/// <summary>A recipe for land of some hundred kilometres makes the country it is meant to.</summary>
public class HighRangeTests(ITestOutputHelper output)
{
    [Fact]
    public void Rain_falls_before_the_range_and_the_country_behind_it_is_dry()
    {
        LandMap map = HighRange.Make(3, size: 128_000);
        LandGrid grid = map.Fields.Grid;
        double Mean(float[] field, Func<double, bool> where) => Enumerable.Range(0, grid.Count).Where(i => map.Fields.Elevation[i] >= 2 && where(grid.X(i) / grid.Radius)).Average(i => field[i]);
        Assert.True(Mean(map.Fields.Moisture, x => x < -0.4) > 0.5);
        Assert.True(Mean(map.Fields.Moisture, x => x > 0.2) < 0.3);
        Assert.True(Mean(map.Fields.Elevation, x => x is > -0.35 and < -0.15) > 3 * Mean(map.Fields.Elevation, x => x > 0.3));
        Assert.True(map.Fields.Elevation.Max() > 2000);
    }

    /// <summary>What such a land costs: <c>LAND_WORLDS=all dotnet test tests/RustyWorlds.Land.Tests --filter Costs --logger "console;verbosity=detailed"</c>.</summary>
    [AllWorldsFact]
    public void Costs_of_land_of_512_km()
    {
        long before = InUse();
        Stopwatch watch = Stopwatch.StartNew();
        LandMap map = HighRange.Make(1, size: 512_000);
        Say("The map", map.Fields.Grid.Count);
        RiverNetwork network = HighRange.Rivers(map);
        Say("Its rivers", network.Grid.Count);
        LandPieces pieces = new(network);
        for (int x = -12; x < -4; x++) pieces.Piece(x, 0);
        Say("Eight pieces", 8 * pieces.Piece(-12, 0).Land.Fields.Grid.Count);
        output.WriteLine($"At most {Process.GetCurrentProcess().PeakWorkingSet64 / 1e6:F0} MB for the whole process, with {Environment.ProcessorCount} processors.");
        Assert.True(network.Discharge.Max() * network.Grid.NodeArea > 5000, "No great river.");
        Assert.True(InUse() - before < 1_000_000_000, "It keeps more than a gigabyte.");
        GC.KeepAlive((map, network, pieces));

        void Say(string what, int points)
        {
            double took = watch.Elapsed.TotalSeconds;
            long now = InUse();
            output.WriteLine($"{what}: {points:N0} points in {took:F1} s, which keep {(now - before) / 1e6:F0} MB with all before.");
            watch.Restart();
        }
    }

    private static long InUse() => GC.GetTotalMemory(forceFullCollection: true);
}
