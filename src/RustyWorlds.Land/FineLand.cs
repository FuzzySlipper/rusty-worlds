namespace RustyWorlds.Land;

/// <summary>
/// The numbers for land one can walk on that belongs to a large map: what a grid of a kilometre leaves out, and how rivers cut into it.
/// </summary>
public sealed record FineLandSettings
{
    /// <summary>Hills and spurs between the map's points: how long the longest are, and how many sizes there are of them, each weaker than the last.</summary>
    public double Wavelength { get; init; } = 2400;
    public int Octaves { get; init; } = 5;
    public double Persistence { get; init; } = 0.5;
    /// <summary>How high they are in the most uneven country, in metres, and what share of that the most level has.</summary>
    public double Rough { get; init; } = 70;
    public double LevelShare { get; init; } = 0.2;
    /// <summary>How many metres more they get for the map's slope (rise over run), so that water on one long face makes branching valleys.</summary>
    public double RoughOnSlopes { get; init; } = 1200;
    /// <summary>They fade out over the last metres above the sea.</summary>
    public double CoastFade { get; init; } = 20;
    /// <summary>A valley may cut as deep below the map's land as the hills are high there, and this deep anywhere.</summary>
    public double LeastCut { get; init; } = 9;

    /// <summary>The rain on the driest land, and how much more the dampest gets.</summary>
    public double DryRain { get; init; } = 0.4;
    public double DampRain { get; init; } = 0.8;

    /// <summary>Metres between the points of the <see cref="RiverNetwork"/>, how long it is eroded, and how, and at which catchment a river begins.</summary>
    public double NetworkSpacing { get; init; } = 250;
    public int NetworkSteps { get; init; } = 8;
    public ErosionSettings NetworkErosion { get; init; } = new();
    public double RiverFrom { get; init; } = 1;

    public ValleySettings Valleys { get; init; } = new();

    /// <summary>
    /// Metres from one of the <see cref="LandPieces"/> to the next, how far either side of a border two of them blend, and how much further
    /// than that each is worked out, so that its own edge changes nothing that is seen.
    /// </summary>
    public double PieceSize { get; init; } = 16_384;
    public double PieceBlend { get; init; } = 512;
    public double PieceMargin { get; init; } = 1024;
    /// <summary>Metres between a piece's points, how long it is eroded, and how.</summary>
    public double PieceSpacing { get; init; } = 32;
    public int PieceSteps { get; init; } = 14;
    public ErosionSettings PieceErosion { get; init; } = new();
    /// <summary>The steepest slope that holds in a piece, rise over run, and how often slides are let go.</summary>
    public double Steepest { get; init; } = 0.84;
    public int SlidePasses { get; init; } = 12;
    /// <summary>Points this near a river's middle lie at its surface, and no point this near lies below it.</summary>
    public double RiverHold { get; init; } = 24;
    public double BankGuard { get; init; } = 64;

    /// <summary>The grid of one piece, about its own middle.</summary>
    internal LandGrid PieceGrid => LandGrid.For(PieceSize + 2 * (PieceBlend + PieceMargin), PieceSpacing, most: int.MaxValue);
}

/// <summary>The hills and spurs that a large map's grid is too coarse for. They depend on the place alone, so any two grids agree on them.</summary>
public static class FineLand
{
    // The map's slope at a place is measured this many metres either side.
    private const double SlopeReach = 500;
    private const ulong Salt = 0x5BD1E9955BD1E995UL;

    /// <summary>How many of the sizes of hills a grid can show: those with two of its steps or more to a wave.</summary>
    public static int OctavesFor(double spacing, FineLandSettings s)
    {
        int octaves = 0;
        for (double wavelength = s.Wavelength; octaves < s.Octaves && wavelength >= 2 * spacing; wavelength /= LandNoise.Lacunarity) octaves++;
        return Math.Max(1, octaves);
    }

    /// <summary>The height at a place with its hills, how far a valley may cut below the map's land there, and that land.</summary>
    public static (double Height, double Cut, Ground Map) At(LandMap map, double x, double z, int octaves, FineLandSettings s)
    {
        Ground land = map.Smooth(x, z);
        double east = map.Smooth(x + SlopeReach, z).Elevation - map.Smooth(x - SlopeReach, z).Elevation;
        double south = map.Smooth(x, z + SlopeReach).Elevation - map.Smooth(x, z - SlopeReach).Elevation;
        double slope = Math.Sqrt(east * east + south * south) / (2 * SlopeReach);
        double rough = s.Rough * (s.LevelShare + (1 - s.LevelShare) * land.Uneven) + s.RoughOnSlopes * slope;
        double hills = rough * LandNoise.Ease(map.Heights.WaterLevel, map.Heights.WaterLevel + s.CoastFade, land.Elevation);
        double noise = LandNoise.Fbm(map.Seed ^ Salt, x / s.Wavelength, z / s.Wavelength, s.Octaves, s.Persistence, octaves);
        return (land.Elevation + hills * noise, Math.Max(s.LeastCut, rough), land);
    }

    public static double Rain(Ground land, FineLandSettings s) => s.DryRain + s.DampRain * land.Moisture;

    /// <summary>A height that stays within <paramref name="most"/> metres below the land. It comes near that slowly, so that a valley's floor keeps its fall.</summary>
    internal static double Within(double height, double land, double most)
    {
        double cut = land - height;
        return cut > 0 ? land - most * Math.Tanh(cut / most) : height;
    }
}
