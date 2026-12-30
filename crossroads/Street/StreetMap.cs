using System.Numerics;
using Crossroads.Cubes;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>A door as it fills its doorway, and how it swings.</summary>
/// <param name="Box">Where it is when it is shut.</param>
/// <param name="Hinge">What it turns about.</param>
/// <param name="Right">Which way it opens as seen from above: as a clock's hand goes, or the other way.</param>
internal readonly record struct Leaf(Box Box, Vector3 Hinge, bool Right)
{
    internal Shape WhenOpen => Box.Shape().Swung(Hinge - Box.Centre, Right);

    /// <summary>Where it is drawn when it is open so far, from 0 to 1, and how far it is turned then.</summary>
    internal (Box Box, float Yaw) At(float far)
    {
        float yaw = far * MathF.PI / 2 * (Right ? 1 : -1);
        (float sin, float cos) = MathF.SinCos(yaw);
        Vector3 off = Box.Centre - Hinge;
        return (Box with { Centre = Hinge + new Vector3(off.X * cos - off.Z * sin, off.Y, off.X * sin + off.Z * cos) }, yaw);
    }
}

/// <summary>A house that somebody can be in, the door they go in at, and where they stand on either side of it.</summary>
internal readonly record struct Room(string Door, Owner Whose, Vector3 Min, Vector3 Max, Vector3 Out, Vector3 In)
{
    internal bool Has(Vector3 at) => at.X > Min.X && at.X < Max.X && at.Z > Min.Z && at.Z < Max.Z;
}

/// <summary>
/// A street inside a town's wall. To the west are a shop, with a counter to the street, and an inn; to the east is a house. The
/// gate in the wall to the north (-Z) leads out to a field with a fox in it, and so does a small door beside it.
/// </summary>
internal static class StreetMap
{
    internal const string Street = "street";
    internal const float West = -12, East = 12, North = -14, South = 11, WallZ = -6, High = 2.6f, GateHigh = 2.2f;

    internal static readonly Vector3 PlayerStart = new(0, 0, 8), Counter = new(-7, 0, -1.5f), Den = new(4, 0, -11.5f), Lies = new(-4, 0, -9.5f);

    /// <summary>Where one stands to use a thing. Townspeople go there, and no such place is in the way of anybody else for long.</summary>
    internal static readonly Vector3 AtBarrel = new(-4.1f, 0, 2.6f), AtWell = new(2.2f, 0, 2.7f), AtBoard = new(-2.1f, 0, -4.7f), AtCounter = new(-5.1f, 0, -1.5f), AtChest = new(9.9f, 0, -2.8f), AtBed = new(-8.2f, 0, 5.9f), AtStall = new(4.9f, 0, 4.6f), WatchPost = new(4.8f, 0, 3.2f);
    internal static readonly float WatchYaw = Facing.Yaw(new(6.2f - 4.8f, 0, 4.6f - 3.2f));

    private static readonly Color Cobbles = new(.40f, .38f, .35f, 1), Field = new(.27f, .34f, .20f, 1), Stone = new(.52f, .51f, .48f, 1), Plaster = new(.62f, .56f, .45f, 1), Brick = new(.50f, .33f, .27f, 1);
    internal static readonly Color Timber = new(.42f, .30f, .19f, 1), Iron = new(.22f, .23f, .26f, 1), Paper = new(.80f, .76f, .62f, 1), Sack = new(.55f, .46f, .28f, 1), Linen = new(.72f, .70f, .66f, 1), Dark = new(.08f, .07f, .07f, 1), Brass = new(.72f, .58f, .24f, 1), Cover = new(.45f, .14f, .12f, 1);

    // What is used and doesn't move is solid.
    internal static readonly Box Chest = Solid(new(9.4f, 0, -4.2f), new(10.4f, .55f, -3.6f), Timber), Barrel = Solid(new(-5.2f, 0, 1.7f), new(-4.5f, .9f, 2.4f), Timber),
        Well = Solid(new(1.6f, 0, .9f), new(2.8f, .8f, 2.1f), Stone), Bed = Solid(new(-10.6f, 0, 4.4f), new(-8.6f, .5f, 5.4f), Linen), Table = Solid(new(6.4f, 0, .5f), new(7.2f, .8f, 1.1f), Timber),
        InnBox = Solid(new(-9.6f, 0, 8.5f), new(-8.6f, .55f, 9.1f), Timber),
        InnTable = Solid(new(-7.6f, 0, 8.5f), new(-6.6f, .8f, 9.2f), Timber);

    // And what isn't.
    internal static readonly Box Board = Solid(new(-2.6f, 1, -5.7f), new(-1.6f, 1.8f, -5.64f), Paper), Lever = Solid(new(1.5f, 1, -5.7f), new(1.7f, 1.5f, -5.5f), Iron),
        Bag = Solid(new(-1.8f, 0, 3.3f), new(-1.4f, .35f, 3.7f), Sack), Hatch = Solid(new(-10.7f, .2f, 7), new(-10.64f, .9f, 7.8f), Timber),
        Key = Solid(new(2.35f, .8f, 1.75f), new(2.6f, .86f, 1.85f), Iron),
        Book = Solid(new(-7.25f, .8f, 8.65f), new(-6.95f, .88f, 8.9f), Cover),
        Ring = Solid(new(6.76f, .8f, .74f), new(6.84f, .84f, .82f), Brass),
        Shelf = Solid(new(-6.2f, 1, -3), new(-5.85f, 1.25f, -2.3f), Linen), Coins = Solid(new(-2.6f, 0, -8.7f), new(-2.4f, .06f, -8.5f), Brass);

    // Loose crates outside the inn doorway: a stacked pair owned by the inn, and a heavy iron-bound crate.
    internal static readonly Box CrateLower = Solid(new(-2.45f, 0, 6.15f), new(-1.95f, .50f, 6.65f), Timber),
        CrateUpper = Solid(new(-2.42f, .50f, 6.18f), new(-1.98f, .94f, 6.62f), Sack),
        HeavyCrate = Solid(new(-1.60f, 0, 6.10f), new(-.96f, .64f, 6.74f), Iron);

    // Market stall on the south-east cobbles with a stack of 14 bread inside and an unattended loaf on top (both the shop's).
    internal static readonly Box Stall = Solid(new(5.8f, 0, 4.2f), new(6.6f, .85f, 5.0f), Timber),
        Loaf = Solid(new(6.05f, .85f, 4.45f), new(6.35f, 1.03f, 4.75f), Sack);

    /// <summary>The gate as it fills its opening when it is down.</summary>
    internal static readonly Box Gate = Solid(new(-1, 0, WallZ - .06f), new(1, GateHigh, WallZ + .06f), Iron);

    /// <summary>How far up it goes.</summary>
    internal static readonly Vector3 Raised = new(0, GateHigh - .3f, 0);

    /// <summary>The shutter over the shop's counter when it is down, and what is left of it to be seen when it is rolled up.</summary>
    internal static readonly Box Shutter = Solid(new(-5.7f, 1, -3.4f), new(-5.6f, GateHigh, 0), Timber), RolledUp = Solid(new(-5.75f, GateHigh - .2f, -3.4f), new(-5.55f, GateHigh, 0), Timber);

    /// <summary>The rolled up shutter, about where it hangs when it is down.</summary>
    internal static Shape RolledUpShape => RolledUp.Shape().Moved(RolledUp.Centre - Shutter.Centre);

    // The house's doors open into it, and the small door in the wall opens outward.
    internal static readonly Leaf HouseDoor = new(Solid(new(5.6f, 0, -2), new(5.7f, GateHigh, -.7f), Timber), new(5.65f, 0, -.7f), Right: true),
        ShopDoor = new(Solid(new(-5.7f, 0, .2f), new(-5.6f, GateHigh, 1.2f), Timber), new(-5.65f, 0, 1.2f), Right: false),
        InnDoor = new(Solid(new(-5.7f, 0, 6), new(-5.6f, GateHigh, 7.3f), Timber), new(-5.65f, 0, 7.3f), Right: false),
        Postern = new(Solid(new(3, 0, WallZ - .05f), new(4, GateHigh, WallZ + .05f), Iron), new(4, 0, WallZ), Right: true);

    /// <summary>The houses with a door, for whoever goes in and out of them.</summary>
    internal static readonly Room[] Rooms =
    [
        new("shop-door", StreetOwners.Shop, new(-11, 0, -4.5f), new(-5.65f, High, 1.5f), Out: new(-4.9f, 0, .7f), In: new(-6.5f, 0, .7f)),
        new("house-door", StreetOwners.House, new(5.65f, 0, -4.5f), new(11, High, 1.5f), Out: new(4.8f, 0, -1.35f), In: new(6.5f, 0, -1.35f)),
        new("inn-door", StreetOwners.Inn, new(-11, 0, 4), new(-5.65f, High, 9.5f), Out: new(-4.8f, 0, 6.65f), In: new(-6.5f, 0, 6.65f)),
    ];

    internal static readonly Box[] Boxes =
    [
        Solid(new(West - 1, -.5f, WallZ), new(East + 1, 0, South + 1), Cobbles) with { HasModel = false },
        Solid(new(West - 1, -.5f, North - 1), new(East + 1, 0, WallZ), Field) with { HasModel = false },
        // The edges of the scene, and the town's wall with the openings for its gate and its small door.
        Solid(new(West - .5f, 0, North), new(West, High, South), Stone),
        Solid(new(East, 0, North), new(East + .5f, High, South), Stone),
        Solid(new(West, 0, North - .5f), new(East, High, North), Stone),
        Solid(new(West, 0, South), new(East, High, South + .5f), Stone),
        Solid(new(West, 0, WallZ - .3f), new(-1, High, WallZ + .3f), Stone),
        Solid(new(1, 0, WallZ - .3f), new(3, High, WallZ + .3f), Stone),
        Solid(new(4, 0, WallZ - .3f), new(East, High, WallZ + .3f), Stone),
        Solid(new(3, GateHigh, WallZ - .3f), new(4, High, WallZ + .3f), Stone),
        Solid(new(-1, GateHigh, WallZ - .3f), new(1, High, WallZ + .3f), Stone),
        // The shop, with its counter to the street and a doorway beside it.
        .. Walls(-11, -5.5f, -4.5f, 1.5f, Plaster),
        Solid(new(-6.3f, 0, -3.4f), new(-5.5f, 1, 0), Timber),
        Solid(new(-5.8f, 0, -4.5f), new(-5.5f, High, -3.4f), Plaster),
        Solid(new(-5.8f, 0, 0), new(-5.5f, High, .2f), Plaster),
        Solid(new(-5.8f, GateHigh, -3.4f), new(-5.5f, High, 1.2f), Plaster),
        // The house, with a doorway to the street, and the inn with another.
        .. Walls(5.5f, 11, -4.5f, 1.5f, Brick),
        Solid(new(5.5f, 0, -4.5f), new(5.8f, High, -2), Brick),
        Solid(new(5.5f, 0, -.7f), new(5.8f, High, 1.5f), Brick),
        Solid(new(5.5f, GateHigh, -2), new(5.8f, High, -.7f), Brick),
        .. Walls(-11, -5.5f, 4, 9.5f, Plaster),
        Solid(new(-5.8f, 0, 4), new(-5.5f, High, 6), Plaster),
        Solid(new(-5.8f, 0, 7.3f), new(-5.5f, High, 9.5f), Plaster),
        Solid(new(-5.8f, GateHigh, 6), new(-5.5f, High, 7.3f), Plaster),
        Chest, Barrel, Well, Bed, Table, InnTable, InnBox,
    ];

    /// <summary>Daytime street geometry, adding the market stall without disturbing the night scene.</summary>
    internal static readonly Box[] DayBoxes = [.. Boxes, Stall];

    /// <summary>
    /// What stands in place of these boxes while the street is drawn in small cubes (<c>models/street.json</c>). A town wall goes metre by metre, with
    /// its face to the street where the box has it, and two of them run on past the corners. The chest, the barrel and the box at the inn aren't here, because they open.
    /// </summary>
    internal static readonly Fixture[] InCubes =
    [
        .. Metres(West - 1, East + 1, North, back: true), .. Metres(West - 1, East + 1, South, back: false), .. Metres(West, -1, WallZ), .. Metres(1, 3, WallZ), .. Metres(4, East, WallZ),
        .. Enumerable.Range(0, (int)(South - North)).SelectMany(at => (Fixture[])[new(Section(at), new(West - Thick / 2, 0, North + at + .5f), 1), new(Section(at + 1), new(East + Thick / 2, 0, North + at + .5f), 1)]),
        new("gate_lintel", new(0, Lintel, WallZ)), new("postern_lintel", new(3.5f, Lintel, WallZ)),
        new("shop", new(-8.25f, 0, -1.5f)), new("counter", new(-5.9f, 0, -1.7f)), new("house", new(8.25f, 0, -1.5f)), new("inn", new(-8.25f, 0, 6.75f)),
        new("well", FootOf(Well)), new("bed", FootOf(Bed)), new("table", FootOf(Table)), new("inn_table", FootOf(InnTable)),
    ];

    /// <summary>The models of all that moves, opens, lies about or comes and goes. Each stands where its box does.</summary>
    internal static readonly string[] AlsoInCubes = ["gate", "postern", "door", "shop_door", "slat", "roll", "bar", "hatch", "hatch_open", "chest", "barrel", "board", "lever", "bag", "key", "ring", "book", "coins", "goods", "keeper", "neighbour", "cousin", "traveller", "fox"];

    internal static Vector3 FootOf(in Box box) => box.Centre with { Y = box.Centre.Y - box.Size.Y / 2 };

    // A wall of the models is ten cubes thick, and what is over an opening begins with its 36th cube from the ground.
    private const float Thick = .625f, Lintel = 2.1875f;
    private static string Section(int at) => (at * 7 % 5) switch { 0 or 3 => "town_wall_a", 1 or 4 => "town_wall_b", _ => "town_wall_c" };

    private static IEnumerable<Fixture> Metres(float west, float east, float z, bool? back = null) =>
        Enumerable.Range(0, (int)(east - west)).Select(at => new Fixture(Section((int)(west + at) + 20), new(west + at + .5f, 0, back switch { true => z - Thick / 2, false => z + Thick / 2, null => z })));

    // The night has more to it: a floor above the shop with a window to the street, where its keeper sleeps, a lamp at the inn, and something to hide behind.
    internal const float LoftFloor = High + .15f;
    internal static readonly Vector3 AtHome = new(8.4f, 0, 8.9f), DogLies = new(-4.7f, 0, 5.1f), InLoft = new(-7.6f, LoftFloor, -.6f), OnTheBed = new(-7.7f, LoftFloor + .45f, .65f), AtWindow = new(-6.1f, LoftFloor, -1.5f), Window = new(-5.5f, LoftFloor + 1.4f, -1.5f), InnLamp = new(-5.2f, 2.2f, 5.7f);
    internal static readonly Box Straw = Solid(new(10.4f, 0, 8), new(11.8f, .3f, 10.2f), Sack), Gap = Solid(new(-6.2f, 1.02f, -2.9f), new(-5.85f, 1.24f, -2.6f), Dark);

    /// <summary>What hides somebody who crouches. In words one goes to it by its name.</summary>
    internal static readonly Box Wall = Solid(new(4.2f, 0, -.4f), new(4.45f, 1.25f, 6.8f), Stone), WallEnd = Solid(new(4.2f, 0, -4.4f), new(4.45f, 1.25f, -2.3f), Stone), Crates = Solid(new(.4f, 0, -4.5f), new(1.4f, 1.3f, -3.7f), Timber);

    /// <summary>Whether that is where the player sleeps tonight. There they may be.</summary>
    internal static bool IsHome(Vector3 at) => at is { X: > 7.5f, Z: > 7.5f };

    /// <summary>Whether somebody up there is asked for, and not somebody in the shop.</summary>
    internal static bool IsLoft(Vector3 at) => at.Y > High && Rooms[0].Has(at with { X = MathF.Min(at.X, -5.7f) });

    internal static readonly Box[] AtNight =
    [
        .. Boxes, Straw,
        // Its floor, but for the opening over the stairs along the back wall.
        Solid(new(-9.25f, High, -4.5f), new(-5.5f, LoftFloor, 1.5f), Timber),
        Solid(new(-11, High, -4.5f), new(-9.25f, LoftFloor, -3), Timber),
        Solid(new(-9.25f, LoftFloor, -3), new(-9.1f, LoftFloor + .9f, 1.2f), Timber),
        .. Enumerable.Range(0, 14).Select(step => Solid(new(-10.7f, LoftFloor * step / 14, .5f - (step + 1) * .25f), new(-9.25f, LoftFloor * (step + 1) / 14, .5f - step * .25f), Timber)),
        Solid(new(-11, High, -4.5f), new(-10.7f, 4.9f, 1.5f), Plaster),
        Solid(new(-11, LoftFloor, -4.5f), new(-5.5f, 4.9f, -4.2f), Plaster),
        Solid(new(-11, High, 1.2f), new(-5.5f, 4.9f, 1.5f), Plaster),
        Solid(new(-5.8f, LoftFloor, -4.2f), new(-5.5f, 4.9f, -2.3f), Plaster),
        Solid(new(-5.8f, LoftFloor, -.7f), new(-5.5f, 4.9f, 1.2f), Plaster),
        Solid(new(-5.8f, LoftFloor, -2.3f), new(-5.5f, LoftFloor + .9f, -.7f), Plaster),
        Solid(new(-5.8f, LoftFloor + 1.9f, -2.3f), new(-5.5f, 4.9f, -.7f), Plaster),
        Solid(new(-11, 4.9f, -4.5f), new(-5.4f, 5, 1.6f), Timber),
        Solid(new(-8.6f, LoftFloor, .2f), new(-6.8f, LoftFloor + .45f, 1.1f), Linen),
        // A low wall before the neighbour's house, behind which only those are hidden who crouch, with a way through before the door.
        Wall, WallEnd,
        // A cart in the street, and crates along the wall.
        Crates,
        Solid(new(-.9f, 0, 4.8f), new(1, 1.35f, 5.8f), Timber),
        Solid(new(-3.8f, 0, -4.4f), new(-2.9f, 1.4f, -3.4f), Timber),
    ];

    /// <summary>The three walls of a house that have no opening: its back, and those either side.</summary>
    private static Box[] Walls(float west, float east, float north, float south, Color color) =>
    [
        Solid(new(west, 0, north), new(east, High, north + .3f), color),
        Solid(new(west, 0, south - .3f), new(east, High, south), color),
        west < 0 ? Solid(new(west, 0, north), new(west + .3f, High, south), color) : Solid(new(east - .3f, 0, north), new(east, High, south), color),
    ];

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color) { HasModel = true };
}
