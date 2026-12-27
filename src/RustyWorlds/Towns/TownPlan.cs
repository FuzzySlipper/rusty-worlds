using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>A door of a building, by the game's word for it.</summary>
/// <param name="Name">The game's word for it, which no other door of the building has.</param>
/// <param name="Step">
/// Its doorstep: a little way out of the door, on the floor there and clear of whatever stands beside it, facing away from the door. That is where
/// somebody comes out.
/// </param>
public readonly record struct TownDoor(string Name, Spot Step);

/// <summary>Where a building stands, and its shape as seen from afar.</summary>
/// <param name="Number">The number of the building (<see cref="Building.Number"/>).</param>
/// <param name="Outline">Its corners from above in order, east and south in metres, in the town's own coordinates.</param>
/// <param name="Floor">How high its ground floor lies.</param>
/// <param name="Height">How high it is over that.</param>
/// <param name="Doors">Its doors.</param>
/// <param name="Inside">The place inside it, if the game has one (<see cref="Places.Atlas"/>).</param>
public sealed record Site(int Number, IReadOnlyList<Vector2> Outline, float Floor, float Height, IReadOnlyList<TownDoor> Doors, string? Inside = null)
{
    /// <summary>The middle of its ground floor.</summary>
    public Vector3 Middle { get; } = MiddleOf(Outline, Floor);

    private static Vector3 MiddleOf(IReadOnlyList<Vector2> outline, float floor)
    {
        if (outline.Count < 3) throw new ArgumentException("A building needs three corners.", nameof(outline));
        (Vector2 least, Vector2 most) = (outline[0], outline[0]);
        foreach (Vector2 corner in outline) (least, most) = (Vector2.Min(least, corner), Vector2.Max(most, corner));
        Vector2 middle = (least + most) / 2;
        return new(middle.X, floor, middle.Y);
    }
}

/// <summary>
/// A stretch of street, or a square: a square is a street that is as wide as it is long. Two streets meet where they have a point in common.
/// </summary>
/// <param name="Name">The game's word for it. No other street or way in of the town has it.</param>
/// <param name="Line">The points along its middle, in the town's own coordinates.</param>
/// <param name="Width">How wide the way along it is, in metres. Rubble makes it narrower, and at 0 there is no way through.</param>
public sealed record Street(string Name, IReadOnlyList<Vector3> Line, float Width);

/// <summary>A way into a town: a gate, a road that comes in, or a gap in the wall.</summary>
/// <param name="Name">The game's word for it. No other street or way in of the town has it.</param>
/// <param name="At">The middle of its foot, facing into the town.</param>
/// <param name="Width">How wide it is, in metres.</param>
/// <param name="Height">How high it is, in metres. Without anything over it that is endless.</param>
/// <param name="Open">Whether it is open now.</param>
public sealed record WayIn(string Name, Spot At, float Width, float Height = float.PositiveInfinity, bool Open = true)
{
    /// <summary>Whether something of this size gets through now, in metres.</summary>
    public bool Lets(float width, float height = 0) => Open && Width >= width && Height >= height;
}

/// <summary>Where everything stands in a town. Any part of it may be empty: a farm has no streets, and a camp no buildings.</summary>
public sealed record TownPlan(IReadOnlyList<Site> Sites, IReadOnlyList<Street> Streets, IReadOnlyList<WayIn> WaysIn)
{
    private readonly Dictionary<int, Site> byNumber = Sites.ToDictionary(site => site.Number);

    public static TownPlan Empty { get; } = new([], [], []);

    /// <summary>Where the building of this number stands, or null for one that stands nowhere, such as the open air.</summary>
    public Site? SiteOf(int building) => byNumber.GetValueOrDefault(building);
}
