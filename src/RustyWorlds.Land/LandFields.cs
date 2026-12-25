namespace RustyWorlds.Land;

/// <summary>
/// Finished land: all that has to be saved of it, with one value for each node of the grid. Everything else follows from these and
/// the seed. They are rounded to single precision when they are made, so land that was saved and restored is the same land.
/// </summary>
/// <param name="Elevation">Metres. Lakes are hollows in it.</param>
/// <param name="Temperature">From 0 in the ice to 1 in the tropics.</param>
/// <param name="Moisture">From 0, the driest, to 1.</param>
/// <param name="Hardness">Of the rock, 0 to 1.</param>
/// <param name="Discharge">The rain of all the land that drains through a node: how many nodes with rain 1 would give as much.</param>
/// <param name="Sinks">The nodes of closed lakes, where water ends.</param>
public sealed record LandFields(LandGrid Grid, float[] Elevation, float[] Temperature, float[] Moisture, float[] Hardness, float[] Discharge, bool[] Sinks)
{
    /// <summary>
    /// The end of any recipe: fills the hollows that are too shallow for a lake, leads the water off, and works out how warm and how
    /// damp it is everywhere. It does so from the heights as they are saved, so that whoever restores them gets the same rivers.
    /// </summary>
    /// <param name="height">Metres, with the lakes dug. This is changed.</param>
    /// <param name="lakes">Whether deep hollows stay. Without, all are filled.</param>
    public static LandFields Finish(Relief relief, double[] height, double[] rain, Climate climate, HeightSettings heights, WaterSettings water, bool lakes = true)
    {
        LandGrid grid = relief.Grid;
        double[] dug = (double[])height.Clone();
        Flow.Fill(grid, height, Flow.Outlets(grid, height, heights.WaterLevel));
        if (lakes) Land.Lakes.KeepHollows(grid, dug, height, water);

        float[] elevation = Land.Lakes.Rounded(height);
        double[] temperature = [.. height.Select((h, i) => climate.Temperature(grid.X(i), grid.Z(i), grid.Radius, h, heights.RealPeak))];
        (double[] discharge, bool[] sinks) = Land.Lakes.Settle(grid, elevation, rain, Land.Lakes.Rounded(temperature), heights.WaterLevel, water);
        double[] moisture = climate.Moisture(rain, relief.Sea, temperature);
        climate.DampenBanks(moisture, relief.Sea, discharge);
        return new(grid, elevation, Land.Lakes.Rounded(temperature), Land.Lakes.Rounded(moisture), Land.Lakes.Rounded(relief.Hardness), Land.Lakes.Rounded(discharge), sinks);
    }
}
