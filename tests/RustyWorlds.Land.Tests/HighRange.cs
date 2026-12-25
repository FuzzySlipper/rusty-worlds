namespace RustyWorlds.Land.Tests;

/// <summary>
/// A recipe for large land, from about 100 km a side to 550: a high range from north to south between two seas, with rain on its west
/// and dry country behind it. The map has a point for each kilometre, and its rivers are traced on a finer grid.
/// </summary>
public static class HighRange
{
    public static readonly FineLandSettings Fine = new() { NetworkErosion = new() { RiversSoften = 0.5 } };
    /// <summary>With pieces 4 km wide, a sixteenth of the usual size, so that a test can make a few.</summary>
    public static readonly FineLandSettings FineInSmallPieces = Fine with { PieceSize = 4096, PieceBlend = 256, PieceMargin = 512 };

    private static readonly HeightSettings Metres = new() { Peak = 2600, Ceiling = 4000 };
    private static readonly WaterSettings Water = new() { RiverFrom = 100, LeastLakeDepth = 10 };
    // Lengths for land with a point for each kilometre.
    private static readonly ReliefSettings Rough = new() { TextureWavelength = 9000, InlandMetres = 30_000 };
    private static readonly RockSettings Stone = new() { Wavelength = 50_000, WarpWavelength = 90_000, WarpDistance = 30_000 };
    private static readonly ClimateSettings Weather = new() { WindToward = 0, NoiseWavelength = 120_000, DampMetres = 30_000, RainSpread = 6000, Real = new() };

    public static Climate Climate(ulong seed) => new(seed, Weather);

    public static LandMap Make(ulong seed, double size)
    {
        LandGrid grid = LandGrid.For(size, spacing: 1000, most: 600), coarse = grid.Coarser();
        Climate climate = Climate(seed);
        double radius = grid.Radius;

        // Between -1 far out at sea and 1 well inland, and how fast the land rises there.
        (double Land, double Uplift) Drawn(double px, double pz)
        {
            (double x, double z) = SeededLand.Warp(seed, px, pz, wavelength: radius / 3, distance: radius / 6);
            double range = Math.Exp(-Math.Pow((x + radius * 0.25) / (radius * 0.16), 2));
            return (Math.Clamp((radius * 0.8 - Math.Abs(x)) / (radius * 0.1), -1, 1), 0.15 + 1.5 * range);
        }
        (double Land, double Uplift)[] drawn = [.. Enumerable.Range(0, coarse.Count).Select(i => Drawn(coarse.X(i), coarse.Z(i)))];
        LandShape shape = new([.. drawn.Select(d => d.Land)], [.. drawn.Select(d => d.Uplift)], SeaSides: [true, true, false, false]);

        Relief relief = Relief.Start(coarse, seed, shape, Rock.Hardness(coarse, seed, Stone), Rough);
        ErosionSettings erosion = new() { RiversSoften = 0.5 };
        Erosion.Evolve(relief, h => climate.Rainfall(coarse, h, relief.Sea), steps: 80, rainEvery: 27, erosion);
        relief = Relief.Refine(relief, grid, seed, Rough, sea: [.. Enumerable.Range(0, grid.Count).Select(i => Drawn(grid.X(i), grid.Z(i)).Land <= 0)]);
        Erosion.Evolve(relief, h => climate.Rainfall(grid, h, relief.Sea), steps: 30, rainEvery: 30, erosion);

        double[] height = Heights.InMetres(relief, Metres);
        Erosion.Slide(grid, height, relief.Sea, steepest: 0.84, passes: 40);
        double[] rain = climate.Rainfall(grid, height, relief.Sea, metres: true);
        LakeBeds lakes = new(relief, height, rain, Metres, seed, Metres.Lowest);
        lakes.DrownValleys(new() { Valleys = 3, ValleyCatchment = 150, ValleyLowest = 40, ValleyLength = 9000, ValleyHalfWidth = 2200, ValleyRise = 60, ValleyDepth = 35, FromSea = 10_000, Apart = 20_000 });
        lakes.SinkBasins(new() { Basins = 2, BasinCatchment = 400, BasinRadius = 6000, BasinDepth = 40, FromSea = 15_000, Apart = 20_000 });
        return new(LandFields.Finish(relief, height, rain, climate, Metres, Water), seed, Metres, Water, new());
    }

    /// <summary>All its rivers. They cut harder where snow melts.</summary>
    public static RiverNetwork Rivers(LandMap map, FineLandSettings? fine = null) => Traced(map, fine).Network;

    public static (RiverNetwork Network, Flow Flow) Traced(LandMap map, FineLandSettings? fine = null)
    {
        Climate climate = Climate(map.Seed);
        return RiverNetwork.Make(map, fine ?? Fine, cutting: land => 1 + 0.6 * climate.SnowShare(land.Temperature));
    }

    /// <summary>What boats, travellers and towns want to know of them. Between two seas no river grows long, so the boats here are small ones.</summary>
    public static Waterways Waterways(LandMap map)
    {
        (RiverNetwork rivers, Flow flow) = Traced(map);
        return new(rivers, flow, new() { BoatFlow = 10, GreatFlow = 20 });
    }
}
