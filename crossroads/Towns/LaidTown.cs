using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Towns;

// Crossroads has a scene of that name.
using Street = RustyWorlds.Towns.Street;

/// <summary>A house where it stands: the middle of its foot, and the way its door looks, in radians.</summary>
internal sealed record LaidHouse(int Number, string Name, string Kind, Vector3 Foot, float Yaw)
{
    /// <summary>What its walls are painted with, if not like the others of its kind.</summary>
    internal Color? Coat { get; init; }

    /// <summary>What its roof is laid with, if not with the same.</summary>
    internal Color? Roof { get; init; }

    private Vector3 Right => new(MathF.Cos(Yaw), 0, MathF.Sin(Yaw));

    /// <summary>A point of the house, which is given to the right as one looks out of its door, up from its foot, and out.</summary>
    internal Vector3 At(Vector3 own) => Foot + Right * own.X + Vector3.UnitY * own.Y + Facing.Forward(Yaw) * own.Z;
    internal Box Box(in Part part) => new(At(part.Middle), part.Size, part.Color) { Turned = -Yaw };
}

/// <summary>
/// A town of Crossroads that has been laid out, by whatever way, in the coordinates of the scene it stands in. It answers what a town is asked (<see cref="LaidTowns"/>), and says which boxes it is
/// built of. Where a house burnt down, what is left of it stands (<see cref="HouseKind.Ruin"/>).
/// </summary>
internal sealed class LaidTown(string name, Vector3 middle, float radius, IReadOnlyList<LaidHouse> houses)
{
    private const float Post = .9f;
    private static readonly Color Logs = Color.FromSrgb(.40f, .29f, .19f), Planks = Color.FromSrgb(.50f, .37f, .24f), Slates = Color.FromSrgb(.37f, .39f, .43f);
    internal static readonly Color Ashlar = Color.FromSrgb(.62f, .60f, .55f), Quarry = Color.FromSrgb(.56f, .54f, .50f);

    internal string Name => name;
    internal Vector3 Middle => middle;

    /// <summary>How far it reaches from there, with its wall.</summary>
    internal float Radius => radius;
    internal IReadOnlyList<LaidHouse> Houses => houses;
    internal IReadOnlyList<Street> Streets { get; init; } = [];
    internal IReadOnlyList<WayIn> WaysIn { get; init; } = [];
    internal IReadOnlyList<TownWall> Walls { get; init; } = [];

    /// <summary>The walls that hold the ground where a piece of it lies higher than the next. They are built with whatever stands outside, and nobody makes a hole in them.</summary>
    internal IReadOnlyList<TownWall> Ledges { get; init; } = [];

    /// <summary>Whether its walls and gates are of stone, or of logs.</summary>
    internal bool IsStone { get; init; }

    /// <summary>What there is to do in the open, and the boxes that stand there.</summary>
    internal IReadOnlyList<TownSpot> InTheOpen { get; init; } = [];
    internal IReadOnlyList<Box> Outside { get; init; } = [];

    /// <summary>How far behind its spot the middle of a bench in the open is, in metres, or null where none stand there.</summary>
    internal float? Benches { get; init; }

    /// <summary>What a hole in the wall is called, and how wide it is, in metres.</summary>
    internal const string Gap = "a gap in the wall";
    private const float GapWide = 3;

    /// <summary>A hole in the wall where that is nearest to a point, but in no corner and beside no gate, or null for a town without a wall.</summary>
    internal WayIn? GapNear(Vector3 at)
    {
        const float step = .5f;
        // Towers of stone are wider than posts.
        float corner = GapWide / 2 + (IsStone ? 2.4f : .5f);
        (WayIn? best, float least) = (null, float.PositiveInfinity);
        foreach (TownWall wall in Walls)
            for (int i = 1; i < wall.Line.Count; i++)
            {
                (Vector3 from, Vector3 to) = (wall.Line[i - 1], wall.Line[i]);
                float length = Vector3.Distance(from, to);
                for (float along = corner; along <= length - corner; along += step)
                {
                    Vector3 foot = Vector3.Lerp(from, to, along / length);
                    float far = Vector3.Distance(foot, at);
                    if (far >= least || WaysIn.Any(way => Vector3.Distance(way.At.Feet, foot) < (way.Width + GapWide) / 2 + (IsStone ? 3 : Post))) continue;
                    // One comes in towards the middle.
                    Vector3 across = new(-(to.Z - from.Z), 0, to.X - from.X);
                    (best, least) = (new(Gap, new Spot(name, foot, Facing.Yaw(Vector3.Dot(across, middle - foot) > 0 ? across : -across)), GapWide), far);
                }
            }
        return best;
    }

    internal IReadOnlyList<Building> Buildings => field ??=
    [
        new(Building.OpenAir, "the open air", "open", [.. InTheOpen.GroupBy(spot => spot.For).Select(some => new RoomFor(some.Key, some.Count()))]),
        .. houses.Select(house => new Building(house.Number, house.Name, house.Kind, HouseKind.Of(house.Kind).Rooms)),
    ];

    internal TownPlan Plan => field ??= new([.. houses.Select(house => SiteOf(house, HouseKind.Of(house.Kind).High))], Streets, WaysIn) { Walls = [.. Walls, .. Ledges] };

    internal LaidHouse House(int number) => houses.First(house => house.Number == number);

    internal Site SiteOf(LaidHouse house, float high)
    {
        HouseKind kind = HouseKind.Of(house.Kind);
        (float right, float front) = (kind.Wide / 2, kind.Deep / 2);
        Vector2[] corners = [.. new Vector3[] { new(-right, 0, front), new(right, 0, front), new(right, 0, -front), new(-right, 0, -front) }.Select(corner => house.At(corner) is var at ? new Vector2(at.X, at.Z) : default)];
        return new(house.Number, corners, house.Foot.Y, high, [new("door", new Spot(name, house.At(new(0, 0, front + HouseKind.Step)), house.Yaw))]);
    }

    internal IReadOnlyList<TownSpot> SpotsIn(int building)
    {
        if (building == Building.OpenAir) return InTheOpen;
        LaidHouse house = House(building);
        return [.. HouseKind.Of(house.Kind).Places.Select(place => new TownSpot(place.Name, place.For,
            new Spot(name, house.At(new(place.Right, place.Cover == Cover.Indoors ? HouseKind.Floor : 0, place.Out)), Turned(house.Yaw, place.Looks)), place.Cover))];
    }

    /// <summary>Where whoever sleeps there lies, and which way their head is, or null for a spot that is no bed.</summary>
    internal (Vector3 At, float Yaw)? Bed(int building, int spot) => building != Building.OpenAir && House(building) is var house && HouseKind.Of(house.Kind).Places[spot].Lies is Vector3 lies ? (house.At(lies), house.Yaw) : null;

    internal IEnumerable<Box> Boxes(LaidHouse house, bool ruin) => HouseKind.Of(house.Kind).Built(ruin, house.Coat, house.Roof).Select(part => house.Box(part));

    /// <summary>A wall of upright logs or of stone, with a hole wherever one of these ways leads through it.</summary>
    internal IEnumerable<Box> Boxes(TownWall wall, IEnumerable<WayIn> ways)
    {
        // It is built in short pieces, so that it goes up and down with the ground.
        const float piece = 3;
        // Stone goes deep, so that where the land falls away outside one sees the foot of a wall and no bare earth.
        float under = IsStone ? 2.5f : .5f;
        WayIn[] through = [.. ways];
        for (int i = 1; i < wall.Line.Count; i++)
        {
            (Vector3 from, Vector3 to) = (wall.Line[i - 1], wall.Line[i]);
            Vector3 flat = new(to.X - from.X, 0, to.Z - from.Z), along = Vector3.Normalize(flat);
            float length = flat.Length(), begins = 0;
            // Where the ground has a step so has the wall, and there two points are one above the other.
            if (length < .01f) continue;
            foreach ((float gap, float end) in through.Select(way => Hole(way, from, along, length, wall.Thick)).OfType<(float, float)>().Order())
            {
                foreach (Box box in Run(begins, gap)) yield return box;
                begins = MathF.Max(begins, end);
            }
            foreach (Box box in Run(begins, length)) yield return box;

            IEnumerable<Box> Run(float start, float stop)
            {
                int many = (int)MathF.Ceiling((stop - start) / piece);
                for (int k = 0; k < many; k++)
                {
                    float share = (start + (stop - start) * (k + .5f) / many) / length;
                    // A little into the ground, and over the corner where it meets the next.
                    yield return new(Vector3.Lerp(from, to, share) + Vector3.UnitY * ((wall.Height - under) / 2), new((stop - start) / many + wall.Thick * .6f, wall.Height + under, wall.Thick), IsStone ? Ashlar : k % 2 == 0 ? Logs : Planks) { Turned = MathF.Atan2(-along.Z, along.X) };
                    if (!IsStone) continue;
                    // Along the outer edge of the top there are merlons to stand behind.
                    Vector3 outer = new(along.Z, 0, -along.X), top = Vector3.Lerp(from, to, share) + Vector3.UnitY * wall.Height + outer * (wall.Thick / 2 - .2f);
                    yield return new(top + Vector3.UnitY * .25f, new((stop - start) / many, .5f, .4f), Ashlar) { Turned = MathF.Atan2(-along.Z, along.X) };
                    yield return new(top + Vector3.UnitY * .8f, new((stop - start) / many * .5f, .6f, .4f), Ashlar) { Turned = MathF.Atan2(-along.Z, along.X) };
                }
            }
        }
    }

    /// <summary>From where to where a way leads through a piece of wall, or null when it doesn't stand in it.</summary>
    private static (float, float)? Hole(WayIn way, Vector3 from, Vector3 along, float length, float thick)
    {
        Vector3 to = way.At.Feet - from;
        float at = to.X * along.X + to.Z * along.Z, off = MathF.Abs(to.X * along.Z - to.Z * along.X);
        return off > thick || at < 0 || at > length ? null : (MathF.Max(0, at - way.Width / 2), MathF.Min(length, at + way.Width / 2));
    }

    /// <summary>What stands about a gate, whether it is open or shut: two posts and a beam, or two towers with a room over the way.</summary>
    internal IEnumerable<Box> Frame(WayIn way)
    {
        Vector3 aside = Aside(way);
        if (IsStone)
        {
            const float tower = 2.6f, high = 6.4f, over = 3.6f;
            foreach (float side in (float[])[-1, 1])
            {
                Vector3 foot = way.At.Feet + aside * side * (way.Width + tower) / 2;
                yield return new(foot + Vector3.UnitY * (high / 2 - .25f), new(tower, high + .5f, tower + .6f), Quarry) { Turned = -way.At.Yaw };
                foreach (Box box in Roofed(foot + Vector3.UnitY * high, tower + .6f, -way.At.Yaw)) yield return box;
            }
            yield return new(way.At.Feet + Vector3.UnitY * ((over + 5.4f) / 2), new(way.Width, 5.4f - over, 2.4f), Quarry) { Turned = -way.At.Yaw };
            yield break;
        }
        foreach (float side in (float[])[-1, 1]) yield return new(way.At.Feet + aside * side * (way.Width / 2 + Post / 4) + Vector3.UnitY * 1.9f, new(Post / 2, 4.2f, Post), Logs) { Turned = -way.At.Yaw };
        yield return new(way.At.Feet + Vector3.UnitY * 3.8f, new(way.Width + Post, .4f, Post), Logs) { Turned = -way.At.Yaw };
    }

    /// <summary>A pointed roof of slates on something square.</summary>
    internal static IEnumerable<Box> Roofed(Vector3 on, float wide, float turned) =>
        Enumerable.Range(0, 5).Select(i => new Box(on + Vector3.UnitY * (.5f * i + .25f), new((wide + .5f) * (1 - i / 5f), .5f, (wide + .5f) * (1 - i / 5f)), Slates) { Turned = turned });

    /// <summary>The leaves of a gate that is shut, across the whole of it.</summary>
    internal static Box Leaf(WayIn way) => new(way.At.Feet + Vector3.UnitY * 1.75f, new(way.Width, 3.5f, .2f), Planks) { Turned = -way.At.Yaw };

    /// <summary>A way to look, turned by so many degrees with the clock.</summary>
    internal static float Turned(float yaw, float degrees) => MathF.IEEERemainder(yaw + degrees * MathF.PI / 180, MathF.Tau);

    private static Vector3 Aside(WayIn way) => new(MathF.Cos(way.At.Yaw), 0, MathF.Sin(way.At.Yaw));
}

/// <summary>
/// The towns of Crossroads as whoever asks about a town hears of them (<see cref="ITownSource"/>). Neither the towns nor the people in them can tell from it which one was drawn by hand.
/// </summary>
internal sealed class LaidTowns : ITownSource
{
    private readonly Dictionary<string, LaidTown> towns = new(StringComparer.Ordinal);
    private readonly HashSet<(string Town, int Building)> ruins = [];

    internal LaidTown this[string name] => towns[name];

    /// <summary>A town that people move into.</summary>
    /// <returns>Whether one of that name stood somewhere else until now, or was turned another way. Whatever was done to that one wasn't done to this.</returns>
    internal bool Add(LaidTown town)
    {
        bool elsewhere = towns.TryGetValue(town.Name, out LaidTown? was) && (was.Middle != town.Middle || !was.Houses.SequenceEqual(town.Houses));
        towns[town.Name] = town;
        return elsewhere;
    }

    /// <summary>A house has burnt down or been built again. Say it to the town after this (<see cref="Town.Say"/>).</summary>
    /// <returns>What to say.</returns>
    internal BuildingChange Burn(string town, int building, bool burnt)
    {
        if (burnt) ruins.Add((town, building));
        else ruins.Remove((town, building));
        return burnt ? new(building) { Kind = HouseKind.Ruin, Rooms = [] } : new(building);
    }

    internal bool IsRuin(string town, int building) => ruins.Contains((town, building));

    public IReadOnlyList<Building> Buildings(string town) => towns[town].Buildings;
    public TownPlan? Plan(string town) => towns[town].Plan;
    public Site? SiteOf(string town, BuildingChange change, TownPlan plan) => change.Kind == HouseKind.Ruin ? towns[town].SiteOf(towns[town].House(change.Number), HouseKind.RuinHigh) : plan.SiteOf(change.Number);
    public IReadOnlyList<TownSpot>? Spots(string town, int building) => IsRuin(town, building) ? [] : towns[town].SpotsIn(building);
}
