using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;

namespace Crossroads.Street;

/// <summary>
/// A street inside a town's wall. To the west are a shop, open to the street, and an inn; to the east is a house. The gate in
/// the wall to the north (-Z) leads out to a field with a fox in it.
/// </summary>
internal static class StreetMap
{
    internal const string Street = "street";
    internal const float West = -12, East = 12, North = -14, South = 11, WallZ = -6, High = 2.6f, GateHigh = 2.2f;

    internal static readonly Vector3 PlayerStart = new(0, 0, 8), Counter = new(-7.2f, 0, -1.5f), Den = new(4, 0, -11.5f);

    /// <summary>Where one stands to use a thing. Townspeople go there, and no such place is in the way of anybody else for long.</summary>
    internal static readonly Vector3 AtBarrel = new(-4.1f, 0, 2.6f), AtWell = new(2.2f, 0, 2.7f), AtBoard = new(-2.1f, 0, -4.7f), AtCounter = new(-5.2f, 0, -1.5f), AtChest = new(9.9f, 0, -2.8f), AtBed = new(-8.2f, 0, 5.9f);

    private static readonly Color Cobbles = new(.40f, .38f, .35f, 1), Field = new(.27f, .34f, .20f, 1), Stone = new(.52f, .51f, .48f, 1), Plaster = new(.62f, .56f, .45f, 1), Brick = new(.50f, .33f, .27f, 1);
    internal static readonly Color Timber = new(.42f, .30f, .19f, 1), Iron = new(.22f, .23f, .26f, 1), Paper = new(.80f, .76f, .62f, 1), Sack = new(.55f, .46f, .28f, 1), Linen = new(.72f, .70f, .66f, 1), Dark = new(.08f, .07f, .07f, 1);

    // What is used and doesn't move is solid.
    internal static readonly Box Chest = Solid(new(9.4f, 0, -4.2f), new(10.4f, .55f, -3.6f), Timber), Barrel = Solid(new(-5.2f, 0, 1.7f), new(-4.5f, .9f, 2.4f), Timber),
        Well = Solid(new(1.6f, 0, .9f), new(2.8f, .8f, 2.1f), Stone), Bed = Solid(new(-10.6f, 0, 4.4f), new(-8.6f, .5f, 5.4f), Linen);

    // And what isn't.
    internal static readonly Box Board = Solid(new(-2.6f, 1, -5.7f), new(-1.6f, 1.8f, -5.64f), Paper), Lever = Solid(new(1.5f, 1, -5.7f), new(1.7f, 1.5f, -5.5f), Iron),
        Bag = Solid(new(-1.8f, 0, 3.3f), new(-1.4f, .35f, 3.7f), Sack), Hatch = Solid(new(-10.7f, .2f, 7), new(-10.64f, .9f, 7.8f), Timber);

    /// <summary>The gate as it fills its opening when it is down.</summary>
    internal static readonly Box Gate = Solid(new(-1, 0, WallZ - .06f), new(1, GateHigh, WallZ + .06f), Iron);

    /// <summary>How far up it goes.</summary>
    internal static readonly Vector3 Raised = new(0, GateHigh - .3f, 0);

    internal static readonly Box[] Boxes =
    [
        Solid(new(West - 1, -.5f, WallZ), new(East + 1, 0, South + 1), Cobbles),
        Solid(new(West - 1, -.5f, North - 1), new(East + 1, 0, WallZ), Field),
        // The edges of the scene, and the town's wall with the opening for its gate.
        Solid(new(West - .5f, 0, North), new(West, High, South), Stone),
        Solid(new(East, 0, North), new(East + .5f, High, South), Stone),
        Solid(new(West, 0, North - .5f), new(East, High, North), Stone),
        Solid(new(West, 0, South), new(East, High, South + .5f), Stone),
        Solid(new(West, 0, WallZ - .3f), new(-1, High, WallZ + .3f), Stone),
        Solid(new(1, 0, WallZ - .3f), new(East, High, WallZ + .3f), Stone),
        Solid(new(-1, GateHigh, WallZ - .3f), new(1, High, WallZ + .3f), Stone),
        // The shop, open to the street, with its counter.
        .. Room(-11, -5.5f, -4.5f, 1.5f, Plaster),
        Solid(new(-6.3f, 0, -3.4f), new(-5.8f, 1, .2f), Timber),
        // The house, with a doorway to the street, and the inn with another.
        .. Room(5.5f, 11, -4.5f, 1.5f, Brick),
        Solid(new(5.5f, 0, -4.5f), new(5.8f, High, -2), Brick),
        Solid(new(5.5f, 0, -.7f), new(5.8f, High, 1.5f), Brick),
        .. Room(-11, -5.5f, 4, 9.5f, Plaster),
        Solid(new(-5.8f, 0, 4), new(-5.5f, High, 6), Plaster),
        Solid(new(-5.8f, 0, 7.3f), new(-5.5f, High, 9.5f), Plaster),
        Chest, Barrel, Well, Bed,
    ];

    /// <summary>The three walls of a house that have no opening: its back, and those either side.</summary>
    private static Box[] Room(float west, float east, float north, float south, Color color) =>
    [
        Solid(new(west, 0, north), new(east, High, north + .3f), color),
        Solid(new(west, 0, south - .3f), new(east, High, south), color),
        west < 0 ? Solid(new(west, 0, north), new(west + .3f, High, south), color) : Solid(new(east - .3f, 0, north), new(east, High, south), color),
    ];

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
