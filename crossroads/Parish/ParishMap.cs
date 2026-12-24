using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Places;

namespace Crossroads.Parish;

/// <summary>
/// A heath with a hamlet on it, a cottage in the hamlet, and a cave. The mouth of the cave is out on the heath to the west, and
/// its hall lies under the street. All of it is one ground, and you walk everywhere.
/// </summary>
internal static class ParishMap
{
    internal const string Heath = "heath", Hamlet = "hamlet", Cottage = "cottage", Cave = "cave";

    /// <summary>The side of a square of the heath. A real land's would be hundreds of metres.</summary>
    internal const int Side = 16;
    internal const float West = -38, East = 26, North = -4, South = 32, CaveFloor = -6;

    internal static readonly Vector3 PlayerStart = new(4, 0, 9), DogStart = new(5.5f, 0, 9), Pump = new(18, 0, 8), Door = new(11.1f, 0, 18), Mouth = new(-16.5f, 0, 13.2f), Stone = new(20, CaveFloor, 13), Gorse = new(-30, 0, 6);

    internal static readonly Question<bool> Roof = new("a roof", false), Camp = new("whether you may camp", true);
    internal static readonly Question<float> Dark = new("how dark it is", 0);
    internal static readonly Question<string?> Law = new("whose law holds", null);

    /// <summary>What people call it. A square of the heath has only a name to be known by, and so it is called the heath.</summary>
    internal static readonly Question<string> Called = new("what it is called", "");

    private const float Wall = .3f, High = 2.6f, Step = .5f, Rise = .25f, StairsFrom = -16, StairsTo = -4;
    private static readonly Color Grass = new(.27f, .34f, .20f, 1), Heather = new(.36f, .28f, .27f, 1), Rock = new(.38f, .37f, .36f, 1), Plaster = new(.62f, .56f, .45f, 1), Timber = new(.42f, .30f, .19f, 1), Pale = new(.66f, .66f, .60f, 1);

    internal static readonly Box[] Boxes =
    [
        // The ground is a metre thick, with a trench in it where the way down begins.
        Solid(new(West, -1, North), new(StairsFrom, 0, South), Heather),
        Solid(new(StairsFrom, -1, North), new(-9, 0, 12), Heather),
        Solid(new(StairsFrom, -1, 14.4f), new(-9, 0, South), Heather),
        Solid(new(-9, -1, North), new(0, 0, South), Heather),
        Solid(new(0, -1, North), new(East, 0, South), Grass),
        Solid(new(West - 1, -1, North), new(West, 2.4f, South), Rock),
        Solid(new(East, -1, North), new(East + 1, 2.4f, South), Rock),
        Solid(new(West, -1, North - 1), new(East, 2.4f, North), Rock),
        Solid(new(West, -1, South), new(East, 2.4f, South + 1), Rock),
        // A low wall round the way down, open to the west, so that nobody falls in or climbs out at the side.
        Solid(new(StairsFrom, 0, 11.6f), new(-8.6f, .9f, 12), Rock),
        Solid(new(StairsFrom, 0, 14.4f), new(-8.6f, .9f, 14.8f), Rock),
        Solid(new(-9, 0, 12), new(-8.6f, .9f, 14.4f), Rock),
        // The way down, the passage and the hall under the street.
        .. Enumerable.Range(0, (int)((StairsTo - StairsFrom) / Step)).Select(i => Solid(new(StairsFrom + i * Step, CaveFloor - 1, 12), new(StairsFrom + (i + 1) * Step, -(i + 1) * Rise, 14.4f), Rock)),
        Solid(new(StairsTo, CaveFloor - 1, 7.6f), new(24.4f, CaveFloor, 19.4f), Rock),
        Solid(new(StairsFrom, CaveFloor - 1, 11.6f), new(12, -1, 12), Rock),
        Solid(new(StairsFrom, CaveFloor - 1, 14.4f), new(12, -1, 14.8f), Rock),
        Solid(new(11.6f, CaveFloor, 7.6f), new(12, -1, 11.6f), Rock),
        Solid(new(11.6f, CaveFloor, 14.8f), new(12, -1, 19.4f), Rock),
        Solid(new(12, CaveFloor, 7.6f), new(24, -1, 8), Rock),
        Solid(new(12, CaveFloor, 19), new(24, -1, 19.4f), Rock),
        Solid(new(24, CaveFloor, 7.6f), new(24.4f, -1, 19.4f), Rock),
        Solid(Stone + new Vector3(-.5f, 0, -.3f), Stone + new Vector3(.5f, 1.6f, .3f), Pale),
        // The cottage, open to the street, with a porch before it.
        Solid(new(8, 0, 18), new(10.4f, High, 18 + Wall), Plaster),
        Solid(new(11.8f, 0, 18), new(15, High, 18 + Wall), Plaster),
        Solid(new(10.4f, 2.1f, 18), new(11.8f, High, 18 + Wall), Plaster),
        Solid(new(8, 0, 18 + Wall), new(8 + Wall, High, 25), Plaster),
        Solid(new(15 - Wall, 0, 18 + Wall), new(15, High, 25), Plaster),
        Solid(new(8 + Wall, 0, 25 - Wall), new(15 - Wall, High, 25), Plaster),
        Solid(new(8, High, 18), new(15, High + .2f, 25), Timber),
        Solid(new(9.4f, 2.5f, 16.2f), new(12.8f, High, 18), Timber),
        Solid(new(9.4f, 0, 16.2f), new(9.55f, 2.5f, 16.35f), Timber),
        Solid(new(12.65f, 0, 16.2f), new(12.8f, 2.5f, 16.35f), Timber),
        Solid(Pump - new Vector3(.2f, 0, .2f), Pump + new Vector3(.2f, 1.2f, .2f), Timber),
        Solid(Gorse - new Vector3(.7f, 0, .7f), Gorse + new Vector3(.7f, 1, .7f), Grass),
    ];

    /// <summary>The places, and what each of them is like. What a place doesn't say, the one around it does.</summary>
    internal static Atlas Places()
    {
        Atlas atlas = new();
        Place heath = atlas.Outermost(Heath, Side).Says(Called, "heath").Says(Law, "the king");
        Place hamlet = atlas.Joined(Hamlet, heath, new Bounds(new(0, -1, 0), new(East, 12, 28))).Says(Called, "hamlet").Says(Law, "the reeve").Says(Camp, false);
        atlas.Joined(Cottage, hamlet, new Bounds(new(8, -1, 18 + Wall / 2), new(15, High + .2f, 25))).Says(Called, "cottage").Says(Roof, true).Varies(Dark, (_, outside) => MathF.Max(outside, .3f));
        // It comes before the hamlet, whose ground it runs under. Its dark begins at the first stair and is whole on the last.
        atlas.Joined(Cave, heath, Bounds.Of((new(StairsFrom, -8, 12), new(StairsTo, -.1f, 14.4f)), (new(StairsTo, -8, 12), new(12, -1, 14.4f)), (new(12, -8, 8), new(24, -1, 19))), comesFirst: 1)
            .Says(Called, "cave").Says(Roof, true).Says(Law, null).Varies(Dark, (at, outside) => float.Lerp(outside, 1, Math.Clamp(at.Feet.Y / (CaveFloor + .5f), 0, 1)));
        return atlas;
    }

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
