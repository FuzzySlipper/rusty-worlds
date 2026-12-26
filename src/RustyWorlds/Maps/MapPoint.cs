using System.Globalization;
using System.Numerics;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Maps;

/// <summary>Something to point to: a place the player knows, home, a quest's goal or a mark of their own.</summary>
/// <param name="Id">Which one it is, which no other on the same map is.</param>
/// <param name="Name">What the player calls it.</param>
/// <param name="Kind">Of what kind it is, in the game's own word, for a page that draws kinds differently.</param>
/// <param name="At">Where it is, in the map's coordinates.</param>
public readonly record struct MapPoint(string Id, string Name, string Kind, Vector3 At)
{
    /// <summary>From how far off the compass shows it, in metres. The map shows it from anywhere.</summary>
    public float ShowsFrom { get; init; } = 500;

    /// <summary>Whether it comes before whatever is nearer, as home does and what a quest is about.</summary>
    public bool First { get; init; }

    /// <summary>The number of the player's own mark, or null for what the game has put there.</summary>
    public int? Mark { get; init; }
}

/// <summary>Where the player is by their maps.</summary>
/// <param name="Map">Which map they are on, or null where there is none.</param>
/// <param name="Feet">Where they stand, in that map's coordinates.</param>
/// <param name="Yaw">Which way they face, in radians (<see cref="Facing"/>).</param>
public readonly record struct MapPlace(string? Map, Vector3 Feet, float Yaw);

/// <summary>Something that is drawn on a map: a field, a wall, a road, a lake.</summary>
/// <param name="Kind">Of what kind it is, in the game's own word. The page has a class of that name for its look.</param>
/// <param name="Points">Its corners from one to the next, X to the east and Y to the south, in metres.</param>
/// <param name="IsLine">Whether it is a line and no area.</param>
public sealed record MapShape(string Kind, IReadOnlyList<Vector2> Points, bool IsLine = false);

/// <summary>One map. It never changes. A game whose map does gives another one of the same <paramref name="Id"/>.</summary>
/// <param name="Id">Which one it is.</param>
/// <param name="Name">What stands above it: "The parish".</param>
/// <param name="Least">Its corner in the north-west, X to the east and Y to the south, in the map's own coordinates.</param>
/// <param name="Most">Its corner in the south-east.</param>
public sealed record MapSheet(string Id, string Name, Vector2 Least, Vector2 Most)
{
    /// <summary>What is drawn on it from the beginning, the lowest first.</summary>
    public IReadOnlyList<MapShape> Shapes { get; init; } = [];

    /// <summary>How the map draws itself from what the player looks at, or null for one that doesn't.</summary>
    public SeenRules? Seen { get; init; }
}

/// <summary>What a game says of its maps. It is asked again and again, so it gives plain values and works out nothing.</summary>
public interface IMapRules
{
    /// <summary>
    /// Where the player is. Ground that lies above or beneath other ground has a map of its own, also when they walk from one to the
    /// other. That is what keeps the marks of the one off the compass in the other, where they would point the wrong way.
    /// </summary>
    MapPlace Here { get; }

    /// <summary>The maps they have, in the order in which one turns from one to the next. The one they are on is among them.</summary>
    IReadOnlyList<MapSheet> Maps { get; }

    /// <summary>Adds what there is to point to on a map, but for the player's own marks. What they don't know of is left out.</summary>
    void PointTo(string map, List<MapPoint> into);

    /// <summary>Why there is no map where they are, in a sentence.</summary>
    string WhyNone => "You have no map of this place.";

    /// <summary>What can be written on a mark without typing anything, such as with a controller.</summary>
    IReadOnlyList<string> Words => ["Look here", "Way on", "Danger", "Water", "Shut"];

    /// <summary>What is nearer than this they are at, and the compass no longer points to it, in metres.</summary>
    float AtIt => 3;

    /// <summary>How many marks of their own they can have on all the maps together.</summary>
    int MostMarks => 200;
}

/// <summary>How far something is, as one would say it.</summary>
public static class Distance
{
    /// <summary>So many metres in words: "8 m", "340 m", "3.2 km". Further off it is less exact, so that it doesn't change at every step.</summary>
    public static string Say(double metres) => metres < 100 ? Number($"{metres:0} m") : metres < 995 ? Number($"{Math.Round(metres / 10) * 10:0} m") : metres < 9950 ? Number($"{metres / 1000:0.0} km") : Number($"{metres / 1000:0} km");

    /// <summary>The number that <see cref="Say"/> shows, to know without words whether that changes.</summary>
    internal static int Step(double metres) => metres < 99.5 ? (int)Math.Round(metres) : metres < 995 ? 1000 + (int)Math.Round(metres / 10) : metres < 9950 ? 2000 + (int)Math.Round(metres / 100) : 3000 + (int)Math.Round(metres / 1000);

    private static string Number(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
