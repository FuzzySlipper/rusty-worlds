using RustyWorlds.Land;

namespace Crossroads.Island;

/// <summary>
/// How an island is made: Crossroads' own recipe from the steps of <c>RustyWorlds.Land</c>, as any game writes one. The shape is drawn
/// here, a round island with a bay in its south-west, mountains about the bay and a lake on the plain behind them. Everything else
/// comes from the seed. It is the second recipe of the land's own tests, with brooks that are wide and shallow enough to wade.
/// </summary>
internal static class IslandRecipe
{
    /// <summary>How long a side of the map is, in metres. The island is nearly seven kilometres across.</summary>
    internal const double Size = 8192;

    private static readonly HeightSettings Metres = new() { Peak = 210 };
    private static readonly WaterSettings Water = new() { RiverFrom = .7, LeastLakeDepth = 5, LeastHalfWidth = 3, LeastDepth = .9, BankHeight = .25 };
    private static readonly GroundSettings Ground = new() { BareFrom = .34, Bare = .7 };

    /// <summary>The land for a seed, always the same. It takes a second or two.</summary>
    internal static LandMap Make(ulong seed)
    {
        LandGrid grid = LandGrid.For(Size, spacing: 48);
        Climate climate = new(seed, new() { WarmSide = .85, ColdSide = .5 });

        double[] land = new double[grid.Count], uplift = new double[grid.Count];
        for (int i = 0; i < grid.Count; i++)
        {
            (double x, double z) = SeededLand.Warp(seed, grid.X(i), grid.Z(i), wavelength: 1800, distance: 1100);
            double fromMiddle = Math.Sqrt(x * x + z * z), fromBay = Math.Sqrt((x + 1500) * (x + 1500) + (z - 1500) * (z - 1500));
            land[i] = Math.Clamp(Math.Min(3300 - fromMiddle, fromBay - 1300) / 500, -1, 1);
            uplift[i] = .4 + 1.2 * Math.Exp(-Math.Pow((fromBay - 2500) / 600, 2));
        }

        Relief relief = Relief.Start(grid, seed, new(land, uplift, SeaSides: [true, true, true, true]), Rock.Hardness(grid, seed, new()), new());
        Erosion.Evolve(relief, h => climate.Rainfall(grid, h, relief.Sea), steps: 90, rainEvery: 30, new());
        double[] height = Heights.InMetres(relief, Metres);
        Erosion.Slide(grid, height, relief.Sea, steepest: .7, passes: 40);

        double[] rain = climate.Rainfall(grid, height, relief.Sea);
        LakeBeds lakes = new(relief, height, rain, Metres, seed);
        lakes.SinkAt(1700, -1300, radius: 260, depth: 20);
        lakes.DrownValleys(new() { Valleys = 3, ValleyCatchment = .7, Apart = 1200 });
        return new(LandFields.Finish(relief, height, rain, climate, Metres, Water), seed, Metres, Water, Ground);
    }
}
