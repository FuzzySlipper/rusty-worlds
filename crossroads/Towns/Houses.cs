using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Towns;

namespace Crossroads.Towns;

/// <summary>What a spot in one of Crossroads' towns is good for, in Crossroads' own words. Its people know these and nothing else about a town.</summary>
internal static class Good
{
    internal const string Household = "household", Guest = "guest";
    internal static readonly GoodFor Bed = new("bed", Household), GuestBed = new("bed", Guest), Work = new("work"), HomeSeat = new("seat", Household), Seat = new("seat", Guest), Stand = new("stand");
}

/// <summary>A box in a house, or beside it, by the house's own directions: to the right as one looks out of its door, up from its foot, and out.</summary>
internal readonly record struct Part(Vector3 Middle, Vector3 Size, Color Color);

/// <summary>Somewhere to be in a house, by the same directions. The way one looks is counted from the way the house does, in degrees.</summary>
/// <param name="Lies">For a bed: its middle, where whoever sleeps in it lies.</param>
internal readonly record struct Place(string Name, GoodFor For, float Right, float Out, float Looks = 0, Cover Cover = Cover.Indoors, Vector3? Lies = null);

/// <summary>What all houses of one kind are like: how large, of what colour, and what stands in them. The door is in the middle of the front.</summary>
internal sealed record HouseKind(string Name, float Wide, float Deep, Color Walls, Part[] Parts, Place[] Places)
{
    internal const string Ruin = "ruin";
    internal const float Thick = .2f, Storey = 2.6f, DoorWide = 1.4f, DoorHigh = 2.15f, Step = .75f, Floor = .06f, RuinHigh = 1.1f;

    private static readonly Color Oak = Color.FromSrgb(.42f, .30f, .19f), Linen = Color.FromSrgb(.80f, .76f, .66f), Iron = Color.FromSrgb(.25f, .26f, .29f), Brick = Color.FromSrgb(.55f, .30f, .23f), Straw = Color.FromSrgb(.80f, .69f, .38f),
        Thatch = Color.FromSrgb(.60f, .51f, .32f), Tiles = Color.FromSrgb(.56f, .31f, .23f), Slates = Color.FromSrgb(.37f, .39f, .43f),
        Lime = Color.FromSrgb(.87f, .84f, .76f), Ochre = Color.FromSrgb(.83f, .67f, .42f), Stone = Color.FromSrgb(.55f, .54f, .51f), Boards = Color.FromSrgb(.50f, .38f, .26f), Blue = Color.FromSrgb(.60f, .69f, .74f);

    /// <summary>How high its walls are, and what its roof is made of.</summary>
    internal float High { get; init; } = Storey;
    internal Color Roof { get; init; } = Thatch;

    private static readonly HouseKind[] old =
    [
        new("inn", 12, 9, Ochre,
            [Bed(-5.2f, -3.2f), Bed(-3.2f, -3.2f), Bed(.9f, -3.2f), Bed(2.9f, -3.2f), Bed(4.9f, -3.2f), new(new(-3.7f, .55f, .3f), new(2.8f, 1.1f, .6f), Oak), Table(1.6f, 1.4f), Table(4.2f, 1.4f), Table(-3.6f, 2.9f)],
            [
                Sleeps("bed 1", Good.Bed, -5.2f, -3.2f, 1), Sleeps("bed 2", Good.Bed, -3.2f, -3.2f, 1), Sleeps("guest bed 1", Good.GuestBed, .9f, -3.2f, -1), Sleeps("guest bed 2", Good.GuestBed, 2.9f, -3.2f, -1), Sleeps("guest bed 3", Good.GuestBed, 4.9f, -3.2f, -1),
                new("counter 1", Good.Work, -4.4f, -.5f), new("counter 2", Good.Work, -3.1f, -.5f),
                .. Seats(1, 1.6f, 1.4f), .. Seats(3, 4.2f, 1.4f), .. Seats(5, -3.6f, 2.9f),
            ]),
        new("smithy", 8, 7, Stone, [Bed(-3.2f, -2.2f), new(new(1.7f, .4f, -.1f), new(.5f, .8f, .4f), Iron), new(new(2.8f, .55f, -2.5f), new(1.7f, 1.1f, 1.3f), Brick)],
            [Sleeps("bed", Good.Bed, -3.2f, -2.2f, 1), new("anvil", Good.Work, .9f, -.1f, 90), new("stool", Good.HomeSeat, -2.4f, 1.2f, 90)]),
        new("bakery", 8, 7, Lime, [Bed(-3.2f, -2.2f), Bed(-1.1f, -2.2f), new(new(2.7f, .8f, -2.4f), new(1.9f, 1.6f, 1.5f), Brick), new(new(2.1f, .5f, 1.3f), new(2.2f, 1, .6f), Oak)],
            [Sleeps("bed 1", Good.Bed, -3.2f, -2.2f, 1), Sleeps("bed 2", Good.Bed, -1.1f, -2.2f, 1), new("counter", Good.Work, 2.1f, .5f), new("stool 1", Good.HomeSeat, -2.6f, 2.1f, 90), new("stool 2", Good.HomeSeat, -2.6f, .9f, 90)]),
        new("shop", 8, 6, Blue, [Bed(-3.2f, -1.7f), new(new(1.9f, .5f, .8f), new(2.4f, 1, .6f), Oak), new(new(1.9f, .95f, -2.6f), new(3, 1.9f, .35f), Oak)],
            [Sleeps("bed", Good.Bed, -3.2f, -1.7f, 1), new("counter", Good.Work, 1.9f, 0), new("stool", Good.HomeSeat, -2.5f, 1.2f, 90)]),
        new("cottage", 7, 6, Lime, [Bed(-2.7f, -1.7f), Bed(2.7f, -1.7f), Table(0, -1)],
            [Sleeps("bed 1", Good.Bed, -2.7f, -1.7f, 1), Sleeps("bed 2", Good.Bed, 2.7f, -1.7f, -1), new("chair 1", Good.HomeSeat, -.9f, -.4f, 90), new("chair 2", Good.HomeSeat, .9f, -.4f, -90)]),
        new("barn", 10, 8, Boards, [new(new(-3.9f, .8f, -2.9f), new(1.8f, 1.6f, 1.8f), Straw), new(new(3.7f, .6f, -2.8f), new(2.2f, 1.2f, 2), Straw), new(new(0, .15f, -.5f), new(1.6f, .3f, 1.6f), Straw)],
            [new("floor 1", Good.Work, -1.6f, -.5f, 90), new("floor 2", Good.Work, 1.6f, -.5f, -90)]),
        new("guardhouse", 6, 6, Stone, [Bed(-2.2f, -1.7f), new(new(2.55f, .9f, -.6f), new(.3f, 1.8f, 2.2f), Iron)],
            [Sleeps("bed", Good.Bed, -2.2f, -1.7f, 1), new("beside the door", Good.Work, 1.7f, 3.8f, 0, Cover.None), new("stool", Good.HomeSeat, 1.2f, 1.2f, -90)]),
    ];

    // Those of a town, where houses stand close and have a floor more. They are no deeper than there is room for beside a street.
    private static readonly HouseKind[] all =
    [
        .. old, Array.Find(old, one => one.Name == "inn")! with { Name = "town inn", High = 2 * Storey, Roof = Slates }, Array.Find(old, one => one.Name == "smithy")! with { Name = "town smithy", Roof = Slates },
        new("tall house", 7.2f, 5, Lime, [Bed(-2.9f, -1.3f), Bed(2.9f, -1.3f), Table(0, -1.4f)],
            [Sleeps("bed 1", Good.Bed, -2.9f, -1.3f, 1), Sleeps("bed 2", Good.Bed, 2.9f, -1.3f, -1), new("chair 1", Good.HomeSeat, -.95f, -.2f, 90), new("chair 2", Good.HomeSeat, .95f, -.2f, -90)]) { High = 2 * Storey, Roof = Tiles },
        new("narrow house", 5.4f, 5, Ochre, [Bed(-2, -1.3f), Table(1.6f, -1.6f)],
            [Sleeps("bed", Good.Bed, -2, -1.3f, 1), new("chair", Good.HomeSeat, 1.6f, -.6f, 0)]) { High = 2 * Storey, Roof = Tiles },
        new("corner shop", 7.2f, 5, Blue, [Bed(-2.9f, -1.3f), new(new(1.9f, .5f, .9f), new(2.4f, 1, .6f), Oak), new(new(1.9f, .95f, -2.1f), new(3, 1.9f, .35f), Oak)],
            [Sleeps("bed", Good.Bed, -2.9f, -1.3f, 1), new("counter", Good.Work, 1.9f, .1f), new("stool", Good.HomeSeat, -2.4f, 1.2f, 90)]) { High = 2 * Storey, Roof = Tiles },
        new("oven house", 7.2f, 5, Lime, [Bed(-2.9f, -1.3f), new(new(2.5f, .8f, -1.5f), new(1.9f, 1.6f, 1.5f), Brick), new(new(2.1f, .5f, 1.4f), new(2, 1, .5f), Oak)],
            [Sleeps("bed", Good.Bed, -2.9f, -1.3f, 1), new("counter", Good.Work, 2.1f, .6f), new("stool", Good.HomeSeat, -2.4f, 1.2f, 90)]) { High = 2 * Storey, Roof = Tiles },
        new("guard post", 5.4f, 5, Stone, [Bed(-2, -1.3f), new(new(2.3f, .9f, -.6f), new(.3f, 1.8f, 1.6f), Iron)],
            [Sleeps("bed", Good.Bed, -2, -1.3f, 1), new("beside the door", Good.Work, 1.7f, 3.1f, 0, Cover.None), new("stool", Good.HomeSeat, 1, 1, -90)]) { Roof = Slates },
    ];

    /// <summary>What the walls of a street are painted with, each house its own.</summary>
    /// <summary>Tiles from one kiln and another, so that a row of houses isn't one long roof.</summary>
    internal static readonly Color[] Fired = [Tiles, Color.FromSrgb(.63f, .38f, .26f), Color.FromSrgb(.49f, .29f, .24f), Color.FromSrgb(.59f, .35f, .29f)];

    internal static readonly (string Name, Color Color)[] Coats = [("lime", Lime), ("ochre", Ochre), ("rose", Color.FromSrgb(.78f, .56f, .47f)), ("grey", Color.FromSrgb(.70f, .69f, .64f))];

    /// <summary>What a kind of house is painted with in a drawing. It is always the same, whatever other kinds the town has.</summary>
    internal static string Paint(string kind) => kind switch
    {
        "inn" or "town inn" => "#a08cc4", "smithy" or "town smithy" => "#d9c063", "bakery" or "oven house" => "#dd9d55", "shop" or "corner shop" => "#74bfa8", "cottage" or "tall house" or "narrow house" => "#b5c873",
        "barn" => "#7fa8cf", "guardhouse" or "guard post" => "#c98299", _ => "#7d746b",
    };

    internal static HouseKind Of(string name) => Array.Find(all, one => one.Name == name) ?? throw new KeyNotFoundException($"There is no kind of house '{name}'.");

    /// <summary>For how many it is good for what, which is as many as there are places. So it is known without anybody having built one.</summary>
    internal IReadOnlyList<RoomFor> Rooms { get; } = Count(Places);

    internal static IReadOnlyList<RoomFor> Count(IEnumerable<Place> places) => [.. places.GroupBy(place => place.For).Select(some => new RoomFor(some.Key, some.Count()))];

    private static Part Bed(float right, float back) => new(new(right, .28f, back), new(1, .5f, 2), Linen);
    private static Part Table(float right, float back) => new(new(right, .4f, back), new(.9f, .75f, .9f), Oak);

    /// <summary>A bed, and where one gets out of it: beside it, on its right or its left.</summary>
    private static Place Sleeps(string name, GoodFor what, float right, float back, int side) => new(name, what, right + side * .95f, back + .1f, 0, Cover.Indoors, new(right, .55f, back));
    private static Place[] Seats(int first, float right, float back) => [new($"chair {first}", Good.Seat, right - .85f, back, 90), new($"chair {first + 1}", Good.Seat, right + .85f, back, -90)];

    /// <summary>Its walls with the door in them, its floor and its roof, or what a fire leaves of it: walls as high as one's hip and nothing in them.</summary>
    /// <param name="ruin">Whether it has burnt down.</param>
    /// <param name="coat">What its walls are painted with, if not like the others of its kind.</param>
    /// <param name="roof">What its roof is laid with, if not with the same.</param>
    internal IEnumerable<Part> Built(bool ruin, Color? coat = null, Color? roof = null)
    {
        Color soot = Color.FromSrgb(.17f, .15f, .14f), glass = Color.FromSrgb(.70f, .82f, .88f);
        Color walls = ruin ? soot : coat ?? Walls;
        (float high, float wing) = (ruin ? RuinHigh : High, (Wide - DoorWide) / 2);
        yield return new(new(0, Floor / 2 - .1f, 0), new(Wide, Floor + .2f, Deep), ruin ? soot : Boards);
        yield return new(new(0, high / 2, -(Deep - Thick) / 2), new(Wide, high, Thick), walls);
        foreach (float side in (float[])[-1, 1])
        {
            yield return new(new(side * (Wide - Thick) / 2, high / 2, 0), new(Thick, high, Deep - 2 * Thick), walls);
            yield return new(new(side * (Wide + DoorWide) / 4, high / 2, (Deep - Thick) / 2), new(wing, high, Thick), walls);
            if (ruin) continue;
            for (float floor = 0; floor + Storey < High + .01f; floor += Storey)
            {
                yield return new(new(side * (Wide - Thick) / 2, floor + 1.5f, .6f), new(Thick + .05f, .9f, 1), glass);
                yield return new(new(side * (Wide + DoorWide) / 4, floor + 1.5f, (Deep - Thick) / 2), new(.9f, .9f, Thick + .05f), glass);
            }
        }
        if (ruin) yield break;
        // The floor above looks out as a beam.
        for (float floor = Storey; floor < High - .01f; floor += Storey) yield return new(new(0, floor, 0), new(Wide + .12f, .22f, Deep + .12f), Oak);
        yield return new(new(0, (High + DoorHigh) / 2, (Deep - Thick) / 2), new(DoorWide, High - DoorHigh, Thick), walls);
        const int courses = 5;
        const float course = .34f, eaves = .35f;
        for (int i = 0; i < courses; i++) yield return new(new(0, High + course * (i + .5f), 0), new(Wide + 2 * eaves - i * .3f, course, (Deep + 2 * eaves) * (1 - (float)i / courses)), roof ?? Roof);
        foreach (Part part in Parts) yield return part;
    }
}
