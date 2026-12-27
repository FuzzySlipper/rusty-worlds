namespace RustyWorlds.Land;

/// <summary>What a road is like, in metres.</summary>
public sealed record RoadRules
{
    /// <summary>Its steepest slope, rise over run. It is steeper only where two places that it joins, or a place and a bridge, leave it no other way.</summary>
    public double Steepest { get; init; } = 0.1;
    /// <summary>It is level from side to side for so far on either side of its line, and beyond that the ground comes back to the land over the second distance.</summary>
    public double HalfWidth { get; init; } = 2;
    public double Skirt { get; init; } = 4;
    /// <summary>It follows the land as it is on average over so many metres, and cuts through what is shorter.</summary>
    public double Evens { get; init; } = 24;
    /// <summary>How far a bridge's deck is above the water, where the road can climb so high. Otherwise it is lower, but still above the water.</summary>
    public double Clearance { get; init; } = 1;
    /// <summary>How far from the water's edge a crossing begins and ends.</summary>
    public double Landing { get; init; } = 1;
    /// <summary>Water that is no deeper than this can be forded.</summary>
    public double FordTo { get; init; } = 0.5;
}

/// <summary>A point of a road's middle line.</summary>
/// <param name="Along">How far it is from the beginning, measured flat as on a map.</param>
public readonly record struct RoadPoint(double X, double Height, double Z, double Along);

/// <summary>Where a road meets water. The road leaves the ground alone between the two banks. A bridge there is the game's to build.</summary>
/// <param name="From">The bank that whoever goes along the road comes to first, and how high the road and the end of a deck are there.</param>
/// <param name="To">
/// The bank on the other side. A deck is level, so this is as high as <paramref name="From"/>, unless there is a level place right at each bank.
/// </param>
/// <param name="Ford">Whether the water is shallow enough to go through. A river's dry bed is a ford too, without water.</param>
/// <param name="WaterSurface">How high the water stands, where it is highest. In a dry bed it is negative infinity.</param>
/// <param name="Deepest">How deep it is on the road's line, as much as runs there. In a dry bed it is 0.</param>
public sealed record RoadCrossing(RoadPoint From, RoadPoint To, bool Ford, WaterKind Water, double WaterSurface, double Deepest)
{
    public double Length => To.Along - From.Along;

    /// <summary>
    /// How far the deck is above the water, at its lower end. It can be less than <see cref="RoadRules.Clearance"/> if the road couldn't climb so high, and
    /// then a game may want another way. It is 0 or less only if a level place right at the bank lies no higher than the water.
    /// </summary>
    public double Clearance => Math.Min(From.Height, To.Height) - WaterSurface;
}

/// <summary>
/// A road with its heights, as <see cref="WalkedGround.Plan"/> has worked them out. The ground is levelled to it when it is added with
/// <see cref="WalkedGround.Add(LevelRoad)"/>.
/// </summary>
public sealed class LevelRoad
{
    internal LevelRoad(string name, RoadRules rules, RoadPoint[] line, RoadCrossing[] crossings, double steepest, double mostFilled, double mostCut) =>
        (Name, Rules, Line, Crossings, Steepest, MostFilled, MostCut) = (name, rules, line, crossings, steepest, mostFilled, mostCut);

    /// <summary>The game's word for it.</summary>
    public string Name { get; }
    public RoadRules Rules { get; }
    /// <summary>
    /// The line it was made from, with more points, each with its height. On a bridge that is the deck's, and in a ford the bed's. A journey's road
    /// is made of the same points.
    /// </summary>
    public IReadOnlyList<RoadPoint> Line { get; }
    /// <summary>In the order in which one comes to them.</summary>
    public IReadOnlyList<RoadCrossing> Crossings { get; }
    public double Length => Line[^1].Along;

    /// <summary>The steepest it is, but for a ford and for a step from one place to another that touches it.</summary>
    public double Steepest { get; }
    /// <summary>How far it stands above the land at most, and how far below it, on its line and not on a bridge or in a place.</summary>
    public double MostFilled { get; }
    public double MostCut { get; }

    internal LandRectangle Reach(double beyond)
    {
        double most = Rules.HalfWidth + Rules.Skirt + beyond;
        return new(Line.Min(p => p.X) - most, Line.Min(p => p.Z) - most, Line.Max(p => p.X) + most, Line.Max(p => p.Z) + most);
    }
}
