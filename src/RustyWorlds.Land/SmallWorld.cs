namespace RustyWorlds.Land;

/// <summary>All the numbers of <see cref="SmallWorld"/>.</summary>
public sealed record SmallWorldSettings
{
    /// <summary>Metres between nodes.</summary>
    public double Spacing { get; init; } = 32;
    public SeededLandSettings Shape { get; init; } = new();
    public ReliefSettings Relief { get; init; } = new();
    public RockSettings Rock { get; init; } = new();
    public ClimateSettings Climate { get; init; } = new();
    public ErosionSettings Erosion { get; init; } = new();
    /// <summary>How many steps of erosion there are on the coarse grid, how often the weather is worked out anew, and how many steps on the fine one.</summary>
    public int Steps { get; init; } = 80;
    public int RainEvery { get; init; } = 27;
    public int FineSteps { get; init; } = 10;
    public HeightSettings Heights { get; init; } = new();
    /// <summary>The steepest slope that holds, rise over run: 0.84 is 40 degrees.</summary>
    public double Steepest { get; init; } = 0.84;
    public int SlidePasses { get; init; } = 40;
    /// <summary>Which lakes are dug; none if this is null.</summary>
    public LakeSettings? Lakes { get; init; } = new();
    public WaterSettings Water { get; init; } = new();
    public GroundSettings Ground { get; init; } = new();
}

/// <summary>
/// A recipe: land of some kilometres from a seed, with ranges, rivers, lakes and its own weather, and sea on at least one side. It is
/// nothing but the steps in order. A game that wants one of them done differently writes its own from the same steps.
/// </summary>
public static class SmallWorld
{
    /// <param name="size">Metres from side to side.</param>
    public static LandFields Make(ulong seed, double size, SmallWorldSettings? settings = null)
    {
        SmallWorldSettings s = settings ?? new();
        LandGrid grid = LandGrid.For(size, s.Spacing), coarse = grid.Coarser();
        Climate climate = new(seed, s.Climate);

        // Land rises and rivers cut it, first on a coarse grid and then for a little on the fine one.
        Relief relief = Relief.Start(coarse, seed, SeededLand.Shape(coarse, seed, s.Shape), Rock.Hardness(coarse, seed, s.Rock), s.Relief);
        Erosion.Evolve(relief, h => climate.Rainfall(coarse, h, relief.Sea), s.Steps, s.RainEvery, s.Erosion);
        if (coarse != grid)
        {
            relief = Relief.Refine(relief, grid, seed, s.Relief);
            Erosion.Evolve(relief, h => climate.Rainfall(grid, h, relief.Sea), s.FineSteps, s.FineSteps, s.Erosion);
        }

        bool[] sea = relief.Sea;
        double[] height = Heights.InMetres(relief, s.Heights);
        Erosion.Slide(grid, height, sea, s.Steepest, s.SlidePasses);
        double[] rain = climate.Rainfall(grid, height, sea);

        if (s.Lakes is { } lakes)
        {
            Flow before = Flow.Route(grid, (double[])height.Clone(), Flow.Outlets(grid, height, s.Heights.WaterLevel), rain);
            List<int> taken = [];
            Lakes.DrownValleys(grid, height, sea, relief.Hardness, before, lakes, s.Heights.Lowest, taken);
            Lakes.SinkBasins(grid, height, sea, rain, before, lakes, s.Heights.Lowest, seed, taken);
        }
        double[] dug = (double[])height.Clone();
        Flow.Fill(grid, height, Flow.Outlets(grid, height, s.Heights.WaterLevel));
        if (s.Lakes is not null) Lakes.KeepHollows(grid, dug, height, s.Water);

        // From here on with the heights as they are saved, so that whoever restores them gets the same rivers.
        float[] elevation = Lakes.Rounded(height);
        double[] temperature = [.. height.Select((h, i) => climate.Temperature(grid.X(i), grid.Z(i), grid.Radius, h, s.Heights.RealPeak))];
        (double[] discharge, bool[] sinks) = Lakes.Settle(grid, elevation, rain, Lakes.Rounded(temperature), s.Heights.WaterLevel, s.Water);
        double[] moisture = climate.Moisture(rain, sea, temperature);
        climate.DampenBanks(moisture, sea, discharge);
        return new(grid, elevation, Lakes.Rounded(temperature), Lakes.Rounded(moisture), Lakes.Rounded(relief.Hardness), Lakes.Rounded(discharge), sinks);
    }

    /// <summary>The same land, to be asked about any point. Fields that were saved give the same map as fresh ones.</summary>
    public static LandMap Map(LandFields fields, ulong seed, SmallWorldSettings? settings = null)
    {
        SmallWorldSettings s = settings ?? new();
        return new(fields, seed, s.Heights, s.Water, s.Ground);
    }
}
