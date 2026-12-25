namespace RustyWorlds.Land.Tests;

/// <summary>
/// A second recipe, written the way a game would write its own. The coast and the mountains are drawn here instead of coming from
/// the seed, and one lake is put where the drawing wants it: a round island with a bay in its south-west and mountains about the bay.
/// </summary>
public static class CrescentIsland
{
    /// <summary>Where the drawing wants its lake: on the plain behind the mountains.</summary>
    public const double LakeX = 1700, LakeZ = -1300;

    private static readonly HeightSettings Metres = new() { Peak = 210 };
    private static readonly WaterSettings Water = new() { RiverFrom = 0.7, LeastLakeDepth = 5 };

    /// <param name="tell">Is told what became of each lake: the one that was drawn, then those in valleys.</param>
    public static LandMap Make(ulong seed, Action<DugLake>? tell = null)
    {
        LandGrid grid = LandGrid.For(size: 8192, spacing: 48);
        Climate climate = new(seed, new() { WarmSide = 0.85, ColdSide = 0.5 });

        double[] land = new double[grid.Count], uplift = new double[grid.Count];
        for (int i = 0; i < grid.Count; i++)
        {
            (double x, double z) = SeededLand.Warp(seed, grid.X(i), grid.Z(i), wavelength: 1800, distance: 1100);
            double fromMiddle = Math.Sqrt(x * x + z * z), fromBay = Math.Sqrt((x + 1500) * (x + 1500) + (z - 1500) * (z - 1500));
            land[i] = Math.Clamp(Math.Min(3300 - fromMiddle, fromBay - 1300) / 500, -1, 1);
            uplift[i] = 0.4 + 1.2 * Math.Exp(-Math.Pow((fromBay - 2500) / 600, 2));
        }

        Relief relief = Relief.Start(grid, seed, new(land, uplift, SeaSides: [true, true, true, true]), Rock.Hardness(grid, seed, new()), new());
        Erosion.Evolve(relief, h => climate.Rainfall(grid, h, relief.Sea), steps: 90, rainEvery: 30, new());
        double[] height = Heights.InMetres(relief, Metres);
        Erosion.Slide(grid, height, relief.Sea, steepest: 0.84, passes: 40);

        double[] rain = climate.Rainfall(grid, height, relief.Sea, metres: true);
        LakeBeds lakes = new(relief, height, rain, Metres, seed);
        lakes.SinkAt(LakeX, LakeZ, radius: 260, depth: 20);
        lakes.DrownValleys(new() { Valleys = 3, ValleyCatchment = 0.7, Apart = 1200 });

        LandFields fields = LandFields.Finish(relief, height, rain, climate, Metres, Water);
        if (tell is not null)
            foreach (DugLake lake in lakes.Check(fields, Water)) tell(lake);
        return new(fields, seed, Metres, Water, new());
    }
}
