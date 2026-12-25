namespace RustyWorlds.Land;

/// <summary>What rivers and lakes are like on finished land. All of it can be worked out again from the saved fields.</summary>
public sealed record WaterSettings
{
    /// <summary>How many metres of water a year run off land that gets rain 1.</summary>
    public double Runoff { get; init; } = 0.6;
    /// <summary>A river begins where it drains so many square kilometres, wetter ones counting for more.</summary>
    public double RiverFrom { get; init; } = 1.0;

    /// <summary>Half a river's width and its depth, from its flow in cubic metres a second, and the least there is of each, in metres.</summary>
    public double WidthPerRootFlow { get; init; } = 4.5;
    public double LeastHalfWidth { get; init; } = 1.6;
    public double DepthPerFlow { get; init; } = 0.35;
    public double DepthExponent { get; init; } = 0.4;
    public double LeastDepth { get; init; } = 1.2;
    /// <summary>How wide a bank is for the river's half width, at least so many metres, and how far it stands above the water.</summary>
    public double BankPerHalfWidth { get; init; } = 2;
    public double LeastBank { get; init; } = 5;
    public double BankHeight { get; init; } = 0.6;
    /// <summary>
    /// Banks run out where the bed of the lake or the sea that the river has come to lies this many metres under water. With 0 they go on
    /// through the water as two walls. That is for a game whose land was made so and has to stay as it is.
    /// </summary>
    public double BanksRunOut { get; init; } = 1;
    /// <summary>
    /// A river comes down to the level of the lake or the sea that it runs into, where the land it runs through stands less than this many
    /// metres above that. With 0 it stays as high as it came until it is out in it, and its water ends in a step. That is for a game whose
    /// land was made so and has to stay as it is.
    /// </summary>
    public double LevelsOut { get; init; } = 1;
    /// <summary>For this many banks beyond the river, small unevenness keeps off its shore.</summary>
    public double QuietBanks { get; init; } = 2.5;

    /// <summary>How far rivers wind for their half width, over how many half widths, and at least over so many metres.</summary>
    public double Meander { get; init; } = 2.2;
    public double MeanderLength { get; init; } = 18;
    public double LeastMeanderLength { get; init; } = 60;
    /// <summary>They wind in full down to the first slope and least from the second on, where this share is left.</summary>
    public double MeanderSlope { get; init; } = 0.004;
    public double StraightSlope { get; init; } = 0.04;
    public double StraightMeander { get; init; } = 0.4;

    /// <summary>A hollow is a lake's basin if it is this deep somewhere. Erosion's own hollows are shallower and are filled.</summary>
    public double LeastLakeDepth { get; init; } = 8;
    /// <summary>What lies less deep than this in a full basin is shore.</summary>
    public double LakeShore { get; init; } = 0.5;
    /// <summary>How many metres a year dry up from open water in the cold, and how many more at temperature 1.</summary>
    public double DryingUp { get; init; } = 0.3;
    public double DryingUpInHeat { get; init; } = 1.7;
    /// <summary>A lake without an outflow that covers less than this share of its basin is a playa.</summary>
    public double PlayaShare { get; init; } = 0.25;

    private const double SecondsPerYear = 365.25 * 24 * 3600;

    /// <summary>The mean flow, in cubic metres a second, from so many square kilometres with rain 1.</summary>
    public double FlowFrom(double catchment) => catchment * 1e6 * Runoff / SecondsPerYear;

    internal static double PerSecond(double metresPerYear, double squareKilometres) => metresPerYear * squareKilometres * 1e6 / SecondsPerYear;

    public double HalfWidth(double flow) => Math.Max(LeastHalfWidth, WidthPerRootFlow * Math.Sqrt(Math.Max(0, flow)) / 2);

    public double Depth(double flow) => Math.Max(LeastDepth, DepthPerFlow * Math.Pow(Math.Max(0, flow), DepthExponent));

    public double Bank(double halfWidth) => Math.Max(LeastBank, BankPerHalfWidth * halfWidth);

    /// <summary>How far from the middle of a river small unevenness keeps off.</summary>
    public double Quiet(double halfWidth) => halfWidth + QuietBanks * Bank(halfWidth);
}
