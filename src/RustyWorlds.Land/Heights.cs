namespace RustyWorlds.Land;

/// <summary>How high finished land stands, in metres.</summary>
public sealed record HeightSettings
{
    public double WaterLevel { get; init; } = 2;
    /// <summary>How far above the water the shore begins.</summary>
    public double Shore { get; init; } = 0.6;
    /// <summary>How high land stands that is higher than this share of all land. The few summits above it are pressed together below the ceiling.</summary>
    public double Peak { get; init; } = 240;
    public double PeakShare { get; init; } = 0.995;
    public double Ceiling { get; init; } = 320;
    /// <summary>How much room is left free below the ceiling, and how much there is at least for the summits.</summary>
    public double Headroom { get; init; } = 8;
    public double SummitRoom { get; init; } = 16;
    /// <summary>No ground, on land or under water, is lower than this.</summary>
    public double Lowest { get; init; } = -2;
    /// <summary>How much deeper the sea is at its deepest than at the shore.</summary>
    public double SeaDepth { get; init; } = 4;

    /// <summary><see cref="Peak"/>, or less if the ceiling leaves too little room above it.</summary>
    public double RealPeak => Math.Min(Peak, Ceiling - Headroom - SummitRoom);
}

public static class Heights
{
    /// <summary>Turns the heights of eroded land into metres.</summary>
    /// <param name="scale">
    /// How many metres one unit of the erosion stands for, for a recipe that measures its land by itself. Otherwise it follows from
    /// <see cref="HeightSettings.Peak"/> and <see cref="HeightSettings.PeakShare"/>.
    /// </param>
    public static double[] InMetres(Relief relief, HeightSettings s, double? scale = null)
    {
        double[] h = relief.Height;
        double shore = s.WaterLevel + s.Shore, peak = s.RealPeak, room = s.Ceiling - s.Headroom - peak;
        double metresPerUnit = scale ?? (peak - shore) / Top(relief, s.PeakShare);
        double deepest = Math.Min(-1e-6, h.Where((_, i) => relief.Sea[i]).DefaultIfEmpty(-1).Min());
        return [.. h.Select((v, i) =>
        {
            if (relief.Sea[i]) return Math.Max(s.Lowest, s.WaterLevel - 1 - s.SeaDepth * v / deepest);
            double metres = shore + Math.Max(0, v) * metresPerUnit;
            return metres <= peak ? metres : peak + room * Math.Tanh((metres - peak) / room);
        })];
    }

    /// <summary>The height, in the erosion's units, that this share of all land stays below.</summary>
    private static double Top(Relief relief, double share)
    {
        double[] land = [.. relief.Height.Where((_, i) => !relief.Sea[i])];
        return land.Length > 0 ? Math.Max(SeededLand.Quantile(land, share), 1e-6) : 1;
    }
}
