namespace RustyWorlds.Land;

/// <summary>Where trails run. What a step costs is given in metres of easy walking, and a trail takes the way that costs least.</summary>
public sealed record TrailSettings
{
    /// <summary>A step costs twice its length at this gradient, and more by the square of it. None is steeper than the second.</summary>
    public double DoubleAt { get; init; } = 0.08;
    public double Steepest { get; init; } = 0.35;
    /// <summary>Ground is dry enough for a trail so many metres above the sea.</summary>
    public double AboveSea { get; init; } = 0.5;

    /// <summary>A river with less water than this, in cubic metres a second, is stepped over for nothing.</summary>
    public double StreamFrom { get; init; } = 1;
    /// <summary>What it costs to get over a stream, over a canoe's river at a ford, over one elsewhere, and over a boat's river by a bridge.</summary>
    public double Stream { get; init; } = 200;
    public double Ford { get; init; } = 600;
    public double Wade { get; init; } = 4000;
    public double Bridge { get; init; } = 1500;
    /// <summary>How far from a place its bridges are, in metres. Where there is none, a boat's river can't be crossed.</summary>
    public double BridgeReach { get; init; } = 4000;

    /// <summary>What is left of a step's cost where a trail runs already, more than 0 and at most 1. The less, the more trails run together.</summary>
    public double Trodden { get; init; } = 0.5;
    /// <summary>A place's trails begin at a dry node no more than so many nodes from it.</summary>
    public int BesidePlace { get; init; } = 6;
}

/// <summary>What a trail looks like on the ground, in metres.</summary>
public sealed record TrailPathSettings
{
    /// <summary>Half its width where one route runs, how much each further one adds, and the most there is.</summary>
    public double HalfWidth { get; init; } = 1;
    public double HalfWidthPerRoute { get; init; } = 0.25;
    public double Widest { get; init; } = 2;
    /// <summary>Its edge comes in by up to this share of that, metre by metre.</summary>
    public double Ragged { get; init; } = 0.25;
    /// <summary>How often the corners of the grid are cut off. Each time there are twice as many points.</summary>
    public int Smoothings { get; init; } = 3;
    /// <summary>It strays so far to either side, over about the second distance, and less over the third at its ends, where it meets others.</summary>
    public double Strays { get; init; } = 10;
    public double StraysOver { get; init; } = 180;
    public double Straight { get; init; } = 120;
}
