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
    public IReadOnlyList<Vector2> Outline { get; init => field = WithCorners(value); } = WithCorners(Outline);

    /// <summary>The middle of its ground floor.</summary>
    public Vector3 Middle
    {
        get
        {
            (Vector2 least, Vector2 most) = (Outline[0], Outline[0]);
            foreach (Vector2 corner in Outline) (least, most) = (Vector2.Min(least, corner), Vector2.Max(most, corner));
            Vector2 middle = (least + most) / 2;
            return new(middle.X, Floor, middle.Y);
        }
    }

    private static IReadOnlyList<Vector2> WithCorners(IReadOnlyList<Vector2> outline) =>
        outline.Count >= 3 ? outline : throw new ArgumentException("A building needs three corners.", nameof(outline));
}

/// <summary>A stretch of a street that is narrower than the rest, such as where rubble lies.</summary>
/// <param name="From">Where it begins, in metres along the street, measured flat.</param>
/// <param name="To">Where it ends.</param>
/// <param name="Width">How wide the way past it is, in metres, 0 for none.</param>
public readonly record struct Narrow(double From, double To, float Width);

/// <summary>A street, or a square: a square is a street that is as wide as it is long.</summary>
/// <param name="Name">The game's word for it. No other street or way in of the town has it.</param>
/// <param name="Line">The points along its middle, in the town's own coordinates.</param>
/// <param name="Width">How wide the way along it is where nothing lies in it, in metres.</param>
public sealed record Street(string Name, IReadOnlyList<Vector3> Line, float Width)
{
    /// <summary>Where it is narrower now.</summary>
    public IReadOnlyList<Narrow> Narrows { get; init; } = [];

    /// <summary>How wide the way is that leads from one point along it to another, in metres. Without any points that is all of it.</summary>
    public float WidthBetween(double from = 0, double to = double.PositiveInfinity)
    {
        float width = Width;
        foreach (Narrow narrow in Narrows)
            if (narrow.From <= Math.Max(from, to) && narrow.To >= Math.Min(from, to)) width = MathF.Min(width, narrow.Width);
        return width;
    }
}

/// <summary>Where a street meets another, or a way in. One can go from either to the other there.</summary>
/// <param name="Street">The street.</param>
/// <param name="Along">How far along it that is, in metres, measured flat.</param>
/// <param name="With">The other street, or the way in.</param>
/// <param name="At">The point.</param>
public readonly record struct StreetMeeting(string Street, double Along, string With, Vector3 At);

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

/// <summary>A wall that nobody climbs over: a town's own, or a palisade. Where a way in stands in it, it is open that far.</summary>
/// <param name="Name">The game's word for it.</param>
/// <param name="Line">The points along the middle of its foot, in the town's own coordinates. One that goes all the way round ends where it begins.</param>
/// <param name="Thick">How thick it is, in metres.</param>
/// <param name="Height">How high it is, in metres.</param>
public sealed record TownWall(string Name, IReadOnlyList<Vector3> Line, float Thick, float Height);

/// <summary>Where everything stands in a town. Any part of it may be empty: a farm has no streets, and a camp no buildings.</summary>
public sealed record TownPlan(IReadOnlyList<Site> Sites, IReadOnlyList<Street> Streets, IReadOnlyList<WayIn> WaysIn)
{
    private readonly IReadOnlyList<StreetMeeting>? given;
    private Dictionary<int, Site>? byNumber;
    private IReadOnlyList<StreetMeeting>? found;

    public IReadOnlyList<Site> Sites { get; init => (field, byNumber) = (value, null); } = Sites;
    public IReadOnlyList<Street> Streets { get; init => (field, found) = (value, null); } = Streets;
    public IReadOnlyList<WayIn> WaysIn { get; init => (field, found) = (value, null); } = WaysIn;

    /// <summary>The walls about it or in it. A hole in one is a way in (<see cref="WayInChange"/>), and the wall stays on the list as it was made.</summary>
    public IReadOnlyList<TownWall> Walls { get; init; } = [];

    public static TownPlan Empty { get; } = new([], [], []);

    /// <summary>
    /// Where the streets meet each other and the ways in. A meeting of two streets is there twice, once for each. A game can say this itself. Otherwise two streets meet where their
    /// lines cross, or where one ends within the width of the other, and a way in meets the street it stands in.
    /// </summary>
    public IReadOnlyList<StreetMeeting> Meetings
    {
        get => given ?? (found ??= Meet.Find(Streets, WaysIn));
        init => given = value;
    }

    /// <summary>The meetings as the game gave them, if it did.</summary>
    internal IReadOnlyList<StreetMeeting>? Given => given;

    /// <summary>Where the building of this number stands, or null for one that stands nowhere, such as the open air.</summary>
    public Site? SiteOf(int building) => (byNumber ??= Sites.ToDictionary(site => site.Number)).GetValueOrDefault(building);
}

/// <summary>Finds where streets meet, from their lines and widths alone.</summary>
internal static class Meet
{
    /// <summary>How far beside a street's edge something may still end and be on it, in metres.</summary>
    private const float Beside = .25f;

    /// <summary>What lies further above or below than this is a bridge and no meeting, in metres.</summary>
    private const float Level = 2;

    /// <param name="streets">The streets.</param>
    /// <param name="ways">The ways in.</param>
    /// <param name="level">What lies further above or below than this doesn't meet, in metres.</param>
    internal static IReadOnlyList<StreetMeeting> Find(IReadOnlyList<Street> streets, IReadOnlyList<WayIn> ways, float level = Level)
    {
        List<StreetMeeting> all = [];
        (Vector2 Min, Vector2 Max)[] around = [.. streets.Select(Around)];
        for (int i = 0; i < streets.Count; i++)
        {
            for (int j = i + 1; j < streets.Count; j++)
            {
                if (around[i].Min.X > around[j].Max.X || around[j].Min.X > around[i].Max.X || around[i].Min.Y > around[j].Max.Y || around[j].Min.Y > around[i].Max.Y) continue;
                if (Between(streets[i], streets[j], level) is not var (one, other, at)) continue;
                all.Add(new StreetMeeting(streets[i].Name, one, streets[j].Name, at));
                all.Add(new StreetMeeting(streets[j].Name, other, streets[i].Name, at));
            }
            all.AddRange(Of(streets[i], ways));
        }
        return all;
    }

    /// <summary>Which of these ways in stand in a street.</summary>
    internal static IEnumerable<StreetMeeting> Of(Street street, IEnumerable<WayIn> ways)
    {
        foreach (WayIn way in ways)
            if (Nearest(street.Line, way.At.Feet) is var (along, at, far) && far <= MathF.Max(street.Width, way.Width) / 2 + Beside && MathF.Abs(at.Y - way.At.Feet.Y) < Level)
                yield return new StreetMeeting(street.Name, along, way.Name, at);
    }

    private static (Vector2, Vector2) Around(Street street)
    {
        (Vector2 min, Vector2 max) = (new(float.PositiveInfinity), new(float.NegativeInfinity));
        foreach (Vector3 point in street.Line) (min, max) = (Vector2.Min(min, Flat(point)), Vector2.Max(max, Flat(point)));
        return (min - new Vector2(street.Width / 2 + Beside), max + new Vector2(street.Width / 2 + Beside));
    }

    private static (double One, double Other, Vector3 At)? Between(Street one, Street other, float level)
    {
        double along = 0;
        for (int i = 1; i < one.Line.Count; i++)
        {
            (Vector3 from, Vector3 to) = (one.Line[i - 1], one.Line[i]);
            double beyond = 0;
            for (int j = 1; j < other.Line.Count; j++)
            {
                (Vector3 start, Vector3 end) = (other.Line[j - 1], other.Line[j]);
                if (Cross(from, to, start, end) is var (first, second) && MathF.Abs(float.Lerp(from.Y, to.Y, first) - float.Lerp(start.Y, end.Y, second)) < level)
                    return (along + first * Length(from, to), beyond + second * Length(start, end), Vector3.Lerp(from, to, first));
                beyond += Length(start, end);
            }
            along += Length(from, to);
        }
        // Neither line crosses the other, so one of them may end at the edge of the other.
        foreach (Vector3 end in (Vector3[])[one.Line[0], one.Line[^1]])
            if (Nearest(other.Line, end) is var (there, at, far) && far <= other.Width / 2 + Beside && MathF.Abs(at.Y - end.Y) < level) return (end == one.Line[0] ? 0 : along, there, end);
        foreach (Vector3 end in (Vector3[])[other.Line[0], other.Line[^1]])
            if (Nearest(one.Line, end) is var (there, at, far) && far <= one.Width / 2 + Beside && MathF.Abs(at.Y - end.Y) < level) return (there, end == other.Line[0] ? 0 : LengthOf(other.Line), end);
        return null;
    }

    /// <summary>How much of the way along each of two legs they cross, as a share.</summary>
    private static (float, float)? Cross(Vector3 from, Vector3 to, Vector3 start, Vector3 end)
    {
        Vector2 one = Flat(to - from), other = Flat(end - start), apart = Flat(start - from);
        float turn = one.X * other.Y - one.Y * other.X;
        if (turn == 0) return null;
        (float first, float second) = ((apart.X * other.Y - apart.Y * other.X) / turn, (apart.X * one.Y - apart.Y * one.X) / turn);
        return first is >= 0 and <= 1 && second is >= 0 and <= 1 ? (first, second) : null;
    }

    private static (double Along, Vector3 At, float Far)? Nearest(IReadOnlyList<Vector3> line, Vector3 to)
    {
        (double, Vector3, float)? nearest = null;
        double along = 0;
        for (int i = 1; i < line.Count; i++)
        {
            (Vector3 from, Vector3 way) = (line[i - 1], line[i] - line[i - 1]);
            float length = Flat(way).LengthSquared(), share = length == 0 ? 0 : Math.Clamp(Vector2.Dot(Flat(to - from), Flat(way)) / length, 0, 1);
            Vector3 at = from + way * share;
            float far = Vector2.Distance(Flat(at), Flat(to));
            if (nearest is not var (_, _, least) || far < least) nearest = (along + share * MathF.Sqrt(length), at, far);
            along += MathF.Sqrt(length);
        }
        return nearest;
    }

    private static double LengthOf(IReadOnlyList<Vector3> line)
    {
        double length = 0;
        for (int i = 1; i < line.Count; i++) length += Length(line[i - 1], line[i]);
        return length;
    }

    private static double Length(Vector3 from, Vector3 to) => Vector2.Distance(Flat(from), Flat(to));
    private static Vector2 Flat(Vector3 point) => new(point.X, point.Z);
}
