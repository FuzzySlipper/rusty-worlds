using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Maps;

/// <summary>A mark of the player's own on a map, with what they have written on it.</summary>
/// <param name="Number">Which one it is. No other ever has the same, also when it is gone.</param>
/// <param name="Map">The map it is on.</param>
/// <param name="At">Where, in that map's coordinates.</param>
/// <param name="Words">What it says.</param>
public sealed record MapMark(int Number, string Map, Vector3 At, string Words)
{
    /// <summary>Which <see cref="MapPoint"/> it is, and what it is called when somebody types: "mark-3".</summary>
    public string Id => $"mark-{Number}";
}

/// <summary>What a save has of the player's maps: their marks, the last number one was given, and what they have seen by the maps that draw themselves.</summary>
public sealed record MapBookState(IReadOnlyList<MapMark> Marks, int Last, IReadOnlyDictionary<string, IReadOnlyList<SeenTile>> Seen);

/// <summary>
/// The player's maps, with everything there is to point to. The compass, the map and whoever is told the way in words all take it from here
/// (<see cref="All"/>), so that they can't disagree.
/// </summary>
/// <example><code>
/// MapBook book = new(rules, saved?.Maps);
/// Compass compass = new(book);
/// MapView map = new(book);
/// // after each step:
/// book.Look(barriers, player.Gaze, player.Feet);
/// </code></example>
/// <param name="rules">What the game says of its maps.</param>
/// <param name="was">What a save has, or null.</param>
public sealed class MapBook(IMapRules rules, MapBookState? was = null)
{
    private static readonly Part timedAs = new("maps");

    /// <summary>What a mark's words are told of when they are too long, and how many letters they can have.</summary>
    public const int MostLetters = 120;

    /// <summary>What a mark is as a <see cref="MapPoint.Kind"/>.</summary>
    public const string MarkKind = "mark";

    private readonly List<MapMark> marks = [.. was?.Marks ?? []];
    private readonly Dictionary<string, SeenMap> seen = [];
    // What a save has of a map that nobody has asked for since.
    private readonly Dictionary<string, IReadOnlyList<SeenTile>> asleep = new(was?.Seen ?? new Dictionary<string, IReadOnlyList<SeenTile>>());
    private int last = was?.Last ?? 0;

    public IMapRules Rules => rules;

    /// <summary>The player's own marks on all the maps, in the order in which they were made.</summary>
    public IReadOnlyList<MapMark> Marks => marks;

    /// <summary>
    /// Goes up whenever a mark is made, changed or taken out, also while the world is held, so that a game which asks whether anything is
    /// unsaved hears of that too.
    /// </summary>
    public long Revision { get; private set; }

    /// <summary>One of the maps, or null when they have none of that name.</summary>
    public MapSheet? Sheet(string? map)
    {
        foreach (MapSheet sheet in rules.Maps) if (sheet.Id == map) return sheet;
        return null;
    }

    /// <summary>Whether the compass points to something from a spot on the same map. The band and the words both go by this.</summary>
    /// <param name="one">What it is.</param>
    /// <param name="feet">Where they stand, in the map's coordinates.</param>
    /// <param name="far">How far off it is across the ground, in metres.</param>
    public bool PointsTo(in MapPoint one, Vector3 feet, out double far)
    {
        far = new Vector2(one.At.X - feet.X, one.At.Z - feet.Z).Length();
        return far >= rules.AtIt && far <= one.ShowsFrom;
    }

    /// <summary>What there is to point to on a map, the player's own marks among it. This is the one list.</summary>
    public void All(string map, List<MapPoint> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        rules.PointTo(map, into);
        foreach (MapMark mark in marks) if (mark.Map == map) into.Add(Of(mark));
    }

    private readonly Dictionary<int, MapPoint> made = [];

    // Made once for each, since the compass asks at every update.
    private MapPoint Of(MapMark mark)
    {
        if (!made.TryGetValue(mark.Number, out MapPoint one)) made[mark.Number] = one = new MapPoint(mark.Id, mark.Words, MarkKind, mark.At) { Mark = mark.Number };
        return one;
    }

    /// <summary>What a map that draws itself has drawn so far, or null for one that doesn't.</summary>
    public SeenMap? Seen(string map)
    {
        if (seen.TryGetValue(map, out SeenMap? there)) return there;
        if (Sheet(map)?.Seen is not SeenRules its) return null;
        asleep.Remove(map, out IReadOnlyList<SeenTile>? tiles);
        return seen[map] = new SeenMap(its, tiles);
    }

    /// <summary>Has the map they are on remember what they look at, if it draws itself. Given after every step.</summary>
    /// <param name="barriers">What a look ends at.</param>
    /// <param name="from">Where they look from and which way, in the scene.</param>
    /// <param name="feet">Where they stand, in the scene.</param>
    public void Look(Barriers barriers, in Gaze from, Vector3 feet)
    {
        using Timing timing = timedAs.Time();
        MapPlace here = rules.Here;
        if (here.Map is string map) Seen(map)?.Look(barriers, from, feet, feet - here.Feet);
    }

    /// <summary>Makes a mark. Why it can't, or null, and then the mark is the last of <see cref="Marks"/>.</summary>
    /// <param name="map">The map it is on, which needn't be the one they are on.</param>
    /// <param name="at">Where, in that map's coordinates.</param>
    /// <param name="words">What it says.</param>
    public Refusal? Add(string map, Vector3 at, string words)
    {
        if (Sheet(map) is null) return new(RefusalKind.AgainstTheRules, rules.WhyNone);
        if (Unfit(words) is Refusal unfit) return unfit;
        if (marks.Count >= rules.MostMarks) return new(RefusalKind.AgainstTheRules, $"You have {marks.Count} marks on your maps, and there is no room for more.");
        marks.Add(new(++last, map, at, Tidy(words)));
        Revision++;
        return null;
    }

    /// <summary>Writes something else on a mark.</summary>
    public Refusal? Change(int number, string words)
    {
        int at = marks.FindIndex(one => one.Number == number);
        if (at < 0) return Unknown(number);
        if (Unfit(words) is Refusal unfit) return unfit;
        marks[at] = marks[at] with { Words = Tidy(words) };
        made.Remove(number);
        Revision++;
        return null;
    }

    /// <summary>Takes a mark out. Whoever has a screen for that asks first.</summary>
    public Refusal? Remove(int number)
    {
        if (marks.RemoveAll(one => one.Number == number) == 0) return Unknown(number);
        made.Remove(number);
        Revision++;
        return null;
    }

    public MapBookState Save()
    {
        Dictionary<string, IReadOnlyList<SeenTile>> all = new(asleep);
        foreach ((string map, SeenMap there) in seen) if (there.Tiles > 0) all[map] = there.Read();
        return new([.. marks], last, all);
    }

    /// <summary>
    /// Gives whoever plays in words what there is to point to on the map they are on. They then know where it is without having seen it, can go
    /// there by its name and are told the way as of anything else. What the scene has listed already by the same name is left as it is, and is only known
    /// from now on. A mark is on the map alone, and nobody sees it lying about.
    /// </summary>
    /// <param name="things">What the scene has to say of itself (<see cref="ISightRules.About"/>), to which this is added.</param>
    /// <param name="zero">Where the map's coordinates begin in the scene.</param>
    /// <param name="place">The place whose coordinates those are, in a game that tells places apart, or null.</param>
    public void About(List<Thing> things, Vector3 zero, string? place = null)
    {
        ArgumentNullException.ThrowIfNull(things);
        if (rules.Here.Map is not string map) return;
        told.Clear();
        All(map, told);
        foreach (MapPoint one in told)
        {
            int there = things.FindIndex(thing => thing.Id == one.Id);
            if (there >= 0) things[there] = things[there] with { OnMap = true };
            else things.Add(new Thing(one.Id, ThingKind.Place, zero + one.At, new(.5f, 2)) { Place = place, OnMapOnly = true });
        }
    }

    private readonly List<MapPoint> told = [];

    private static Refusal? Unfit(string words) => string.IsNullOrWhiteSpace(words) ? new(RefusalKind.AgainstTheRules, "There is nothing written on it.")
        : words.Length > MostLetters ? new(RefusalKind.AgainstTheRules, $"That is too long for a mark. It holds {MostLetters} letters.") : null;

    private static string Tidy(string words) => string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private static Refusal Unknown(int number) => new(RefusalKind.Changed, $"There is no mark {number}.");
}
