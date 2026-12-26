using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Parish;

/// <summary>A piece of ground that is loaded whole, and by itself.</summary>
/// <param name="Id">The number of the grid of ways about it.</param>
/// <param name="Zero">Where its boxes and things count from.</param>
/// <param name="Reach">How far its ground goes from the middle of it.</param>
internal sealed record Part(ulong Id, Spot Zero, Vector3 Middle, float Reach, Box[] Boxes, Vector3 Least, Vector3 Most, (string Name, ThingKind Kind, Vector3 At, BodySize Size)[] Things)
{
    /// <summary>Whether a point is inside one of the boxes. They are hollow to the Engine, which takes the inside of a thick one for a room.</summary>
    internal bool InABox(Vector3 point) => Array.Exists(Boxes, box => Vector3.Abs(point - box.Centre) is Vector3 off && off.X < box.Size.X / 2 && off.Y < box.Size.Y / 2 && off.Z < box.Size.Z / 2);
}

/// <summary>One side of a door that leads somewhere.</summary>
/// <param name="Name">What it is called there.</param>
/// <param name="At">The middle of its foot, facing away from it.</param>
/// <param name="Does">What is done to go through, and in what words.</param>
internal sealed record DoorSide(string Name, Spot At, string Does, string Words);

/// <summary>
/// A heath with a hamlet on it, a cottage in the hamlet, and a cave. The mouth of the cave is out on the heath to the west, and
/// its hall lies under the street. All of it is one ground, and you walk everywhere. Three kilometres off on the same heath
/// stands a chapel, which is loaded only for whoever goes there. A cellar behind a door in the cottage and a ruin behind one in
/// the rocks to the west are apart, each with a ground of its own. In the ruin there is a closet, and in that a hammer.
/// </summary>
internal static class ParishMap
{
    internal const string Heath = "heath", Hamlet = "hamlet", Cottage = "cottage", Cave = "cave", Chapel = "chapel", Ruin = "ruin", Cellar = "cellar";

    /// <summary>The side of a square of the heath. A real land's would be hundreds of metres.</summary>
    internal const int Side = 16;
    internal const float West = -38, East = 26, North = -4, South = 32, CaveFloor = -6;

    internal static readonly Vector3 PlayerStart = new(4, 0, 9), DogStart = new(5.5f, 0, 9), Pump = new(18, 0, 8), Door = new(11.1f, 0, 18), Mouth = new(-16.5f, 0, 13.2f), Stone = new(20, CaveFloor, 13), Gorse = new(-30, 0, 6), Butt = new(-22, 0, 4.5f);
    private static readonly Vector3 Altar = new(7.6f, .5f, 0), Idol = new(18.5f, 0, 4);

    internal static readonly Question<bool> Roof = new("a roof", false), Camp = new("whether you may camp", true);
    internal static readonly Question<float> Dark = new("how dark it is", 0);
    internal static readonly Question<string?> Law = new("whose law holds", null);

    /// <summary>For how many days after the player was last there a place still remembers what they did in it, or for good.</summary>
    internal static readonly Question<double?> Remembers = new("how long it remembers", null);

    /// <summary>What people call it. A square of the heath has only a name to be known by, and so it is called the heath.</summary>
    internal static readonly Question<string> Called = new("what it is called", "");

    /// <summary>Whether the sky is over it, and nothing but the heath's level ground beneath, so that nobody belongs under that.</summary>
    internal static readonly Question<bool> Open = new("open ground", false);

    /// <summary>The far part of the heath, by where the middle of it lies.</summary>
    private static readonly Vector3 Beyond = new(3000, 0, 500);

    /// <summary>
    /// Where the ruin's own numbers begin. It is in the same scene as the heath, which stays loaded until everyone has left it, so they
    /// begin where none of the heath's are.
    /// </summary>
    private static readonly Vector3 Below = new(0, 0, -400);

    /// <summary>The same for the cellar.</summary>
    private static readonly Vector3 Beneath = new(0, 0, -800);

    private const float Wall = .3f, High = 2.6f, Step = .5f, Rise = .25f, Low = 1.3f, Vault = 1.95f, StairsFrom = -16, StairsTo = -4;
    private static readonly Color Grass = new(.27f, .34f, .20f, 1), Heather = new(.36f, .28f, .27f, 1), Rock = new(.38f, .37f, .36f, 1), Plaster = new(.62f, .56f, .45f, 1), Timber = new(.42f, .30f, .19f, 1), Pale = new(.66f, .66f, .60f, 1), Straw = new(.72f, .62f, .36f, 1);
    private static readonly Vector3 ButtHalf = new(.45f, 0, .15f);

    private static readonly Box[] HomeBoxes =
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
        Solid(Butt - ButtHalf, Butt + ButtHalf + new Vector3(0, 1.5f, 0), Straw),
    ];

    /// <summary>What the ground of the hamlet looks like, and none of the heath.</summary>
    internal static Color Meadow => Grass;

    /// <summary>A rim about a piece of the heath, and a chapel on a step, with its door to the west.</summary>
    private static readonly Box[] BeyondBoxes =
    [
        Solid(new(-15, -1, -12), new(15, 0, 12), Heather),
        Solid(new(-15.5f, -1, -12), new(-15, 2.4f, 12), Rock),
        Solid(new(15, -1, -12), new(15.5f, 2.4f, 12), Rock),
        Solid(new(-15, -1, -12.5f), new(15, 2.4f, -12), Rock),
        Solid(new(-15, -1, 12), new(15, 2.4f, 12.5f), Rock),
        Solid(new(1.4f, 0, -1), new(2, .25f, 1), Pale),
        Solid(new(2, 0, -4), new(9, .5f, 4), Pale),
        Solid(new(2, .5f, -4), new(2 + Wall, 3.3f, -.7f), Pale),
        Solid(new(2, .5f, .7f), new(2 + Wall, 3.3f, 4), Pale),
        Solid(new(2, 2.7f, -.7f), new(2 + Wall, 3.3f, .7f), Pale),
        Solid(new(2 + Wall, .5f, -4), new(9, 3.3f, -4 + Wall), Pale),
        Solid(new(2 + Wall, .5f, 4 - Wall), new(9, 3.3f, 4), Pale),
        Solid(new(9 - Wall, .5f, -4 + Wall), new(9, 3.3f, 4 - Wall), Pale),
        Solid(new(2, 3.3f, -4), new(9, 3.5f, 4), Timber),
        Solid(Altar - new Vector3(.4f, 0, .8f), Altar + new Vector3(.4f, 1, .8f), Rock),
    ];

    /// <summary>A hall, a passage that nobody gets through upright, and a cell behind it.</summary>
    private static readonly Box[] RuinBoxes =
    [
        Solid(new(-.5f, -1, -.5f), new(20.5f, 0, 8.5f), Rock),
        Solid(new(-.5f, 0, -.5f), new(0, 3, 8.5f), Rock),
        Solid(new(0, 0, -.5f), new(10, 3, 0), Rock),
        Solid(new(0, 0, 8), new(10, 3, 8.5f), Rock),
        Solid(new(10, 0, -.5f), new(10.5f, 3, 3.4f), Rock),
        Solid(new(10, 0, 4.6f), new(10.5f, 3, 8.5f), Rock),
        Solid(new(10, Low, 3.4f), new(10.5f, 3, 4.6f), Rock),
        Solid(new(10.5f, 0, 2.9f), new(15.5f, 1.8f, 3.4f), Rock),
        Solid(new(10.5f, 0, 4.6f), new(15.5f, 1.8f, 5.1f), Rock),
        Solid(new(10.5f, Low, 3.4f), new(15.5f, 1.8f, 4.6f), Rock),
        Solid(new(15.5f, 0, 1.5f), new(16, 3, 3.4f), Rock),
        Solid(new(15.5f, 0, 4.6f), new(16, 3, 6.5f), Rock),
        Solid(new(15.5f, Low, 3.4f), new(16, 3, 4.6f), Rock),
        Solid(new(16, 0, 1.5f), new(20, 3, 2), Rock),
        Solid(new(16, 0, 6), new(20, 3, 6.5f), Rock),
        Solid(new(20, 0, 1.5f), new(20.5f, 3, 6.5f), Rock),
        Solid(new(-.5f, 3, -.5f), new(10.5f, 3.3f, 8.5f), Rock),
        Solid(new(15.5f, 3, 1.5f), new(20.5f, 3.3f, 6.5f), Rock),
        Solid(Idol - new Vector3(.25f, 0, .25f), Idol + new Vector3(.25f, 1.1f, .25f), Pale),
        // The closet in the corner of the hall.
        Solid(new(7, 0, 0), new(7.3f, 3, .5f), Rock),
        Solid(new(7, 0, 1.7f), new(7.3f, 3, 2.7f), Rock),
        Solid(new(7, 2.05f, .5f), new(7.3f, 3, 1.7f), Rock),
        Solid(new(7.3f, 0, 2.4f), new(10, 3, 2.7f), Rock),
    ];

    /// <summary>A low cellar, where only the foot of the ladder has room for somebody tall, because the hatch is over it.</summary>
    private static readonly Box[] CellarBoxes =
    [
        Solid(new(-.3f, -1, -.3f), new(5.3f, 0, 4.3f), Rock),
        Solid(new(-.3f, 0, -.3f), new(0, 2.9f, 4.3f), Rock),
        Solid(new(5, 0, -.3f), new(5.3f, 2.25f, 4.3f), Rock),
        Solid(new(0, 0, -.3f), new(5, 2.25f, 0), Rock),
        Solid(new(0, 0, 4), new(5, 2.25f, 4.3f), Rock),
        Solid(new(1.2f, Vault, 0), new(5, 2.25f, 4), Timber),
        Solid(new(0, Vault, 0), new(1.2f, 2.25f, 1.3f), Timber),
        Solid(new(0, Vault, 2.5f), new(1.2f, 2.25f, 4), Timber),
        Solid(new(0, 2.25f, 1), new(1.5f, 2.9f, 1.3f), Timber),
        Solid(new(0, 2.25f, 2.5f), new(1.5f, 2.9f, 2.8f), Timber),
        Solid(new(1.2f, 2.25f, 1.3f), new(1.5f, 2.9f, 2.5f), Timber),
        Solid(new(0, 2.6f, 1.3f), new(1.2f, 2.9f, 2.5f), Timber),
    ];

    internal static readonly Part Home = new(1, new(Heath, Vector3.Zero), new((West + East) / 2, 0, (North + South) / 2), (East - West) / 2 + 2, HomeBoxes, new(West, CaveFloor - 1.5f, North), new(East, 3, South),
    [
        ("pump", ThingKind.Something, Pump, new(.25f, 1.2f)), ("gorse", ThingKind.Something, Gorse, new(.8f, 1)), ("stone", ThingKind.Something, Stone, new(.6f, 1.6f)), ("butt", ThingKind.Something, Butt, new(.5f, 1.5f)),
        ("doorway", ThingKind.Place, Door, new(.5f, 2)), ("cave-mouth", ThingKind.Place, Mouth, new(.5f, 2)),
    ]);

    internal static readonly Part Far = new(2, new(Heath, Beyond), Vector3.Zero, 16, BeyondBoxes, new(-15, -1, -12), new(15, 3, 12),
        [("altar", ThingKind.Something, Altar, new(.8f, 1)), ("chapel-door", ThingKind.Place, new(2.15f, .5f, 0), new(.5f, 2))]);

    internal static readonly Part Under = new(3, new(Ruin, Below), Vector3.Zero, 25, RuinBoxes, new(0, -1, 0), new(20, 3, 8),
        [("idol", ThingKind.Something, Idol, new(.3f, 1.1f)), ("low-passage", ThingKind.Place, new(9.7f, 0, 4), new(.5f, Low))]);

    internal static readonly Part Down = new(4, new(Cellar, Beneath), Vector3.Zero, 25, CellarBoxes, new(0, -1, 0), new(5, 3, 4), []);

    private static readonly Part[] Parts = [Home, Far, Under, Down];

    /// <summary>The door of the ruin, in the rocks on the heath and in the west wall of the hall. It has a bolt within.</summary>
    internal static readonly DoorSide RuinDoor = new("ruin-door", new(Heath, new(West, 0, 13), MathF.PI / 2), "go-in", "Go into the ruin"),
        WayOut = new("way-out", new(Ruin, Below + new Vector3(0, 0, 4), MathF.PI / 2), "go-out", "Go out onto the heath");

    /// <summary>The door in the back wall of the cottage, and the ladder behind it.</summary>
    internal static readonly DoorSide CellarDoor = new("cellar-door", new(Heath, new(10, 0, 25 - Wall)), "go-down", "Go down to the cellar"),
        Ladder = new("ladder", new(Cellar, Beneath + new Vector3(0, 0, 1.9f), MathF.PI / 2), "go-up", "Go up to the cottage");

    /// <summary>The door of the closet, by the middle of its leaf, and what it swings about.</summary>
    internal const string ClosetDoor = "closet-door", Hammer = "hammer";
    internal static readonly Vector3 ClosetLeaf = new(.1f, 2.05f, 1.2f), ClosetHinge = new(0, 0, -.6f);
    internal static readonly Spot ClosetAt = new(Ruin, Below + new Vector3(7.15f, 2.05f / 2, 1.1f)), HammerAt = new(Ruin, Below + new Vector3(8.6f, 0, 1.2f), .4f);

    /// <summary>
    /// Where a player can be put, by name. The heights are as a level's author sets them down, a little over the floor or a little
    /// under it. Nobody stands upright in the passage.
    /// </summary>
    internal static readonly (string Name, Spot At)[] Known =
    [
        (Hamlet, new(Heath, PlayerStart with { Y = -.3f }, 2.6f)), (Cottage, new(Heath, new(11.5f, .3f, 21.3f))), (Cave, new(Heath, new(17.2f, CaveFloor + .4f, 11.1f))),
        (Ruin, new(Ruin, Below + new Vector3(4.6f, .4f, 4.2f), MathF.PI / 2)), ("passage", new(Ruin, Below + new Vector3(13.1f, .2f, 4.05f), MathF.PI / 2)), (Chapel, new(Chapel, new(5.1f, .9f, .2f), MathF.PI / 2)),
        (Cellar, new(Cellar, Beneath + new Vector3(3.4f, .3f, 2.3f), -MathF.PI / 2)),
    ];

    internal static Spot Marker(string name) => Array.Find(Known, one => one.Name == name).At;

    /// <summary>The piece of ground that a spot is on.</summary>
    internal static Part PartOf(Atlas atlas, in Spot spot)
    {
        if (!atlas.Together(spot.Place, Heath)) return atlas.Together(spot.Place, Ruin) ? Under : Down;
        return Vector3.Distance(atlas.In(Heath, spot).Feet, Beyond) < 100 ? Far : Home;
    }

    /// <summary>The places, and what each of them is like. What a place doesn't say, the one around it does.</summary>
    internal static Atlas Places()
    {
        Atlas atlas = new();
        Place heath = atlas.Outermost(Heath, Side).Says(Called, "heath").Says(Law, "the king").Says(Open, true).Says(Remembers, 3);
        Place hamlet = atlas.Joined(Hamlet, heath, new Bounds(new(0, -1, 0), new(East, 12, 28))).Says(Called, "hamlet").Says(Law, "the reeve").Says(Camp, false).Says(Remembers, null);
        Place cottage = atlas.Joined(Cottage, hamlet, new Bounds(new(8, -1, 18 + Wall / 2), new(15, High + .2f, 25))).Says(Called, "cottage").Says(Open, false).Says(Roof, true).Varies(Dark, (_, outside) => MathF.Max(outside, .3f));
        // It comes before the hamlet, whose ground it runs under. Its dark begins at the first stair and is whole on the last.
        atlas.Joined(Cave, heath, Bounds.Of((new(StairsFrom, -8, 12), new(StairsTo, -.1f, 14.4f)), (new(StairsTo, -8, 12), new(12, -1, 14.4f)), (new(12, -8, 8), new(24, -1, 19))), comesFirst: 1).Says(Open, false)
            .Says(Called, "cave").Says(Roof, true).Says(Law, null).Varies(Dark, (at, outside) => float.Lerp(outside, 1, Math.Clamp(at.Feet.Y / (CaveFloor + .5f), 0, 1)));
        atlas.Joined(Chapel, heath, new Bounds(new(2 + Wall / 2, 0, -4), new(9, 3.5f, 4)), Beyond).Says(Called, "chapel").Says(Open, false).Says(Roof, true).Says(Law, "the abbot").Says(Remembers, null).Varies(Dark, (_, outside) => MathF.Max(outside, .3f));
        atlas.Apart(Cellar, cottage, CellarDoor.At.Feet).Says(Called, "cellar").Says(Dark, .9f);
        atlas.Apart(Ruin, heath, RuinDoor.At.Feet).Says(Called, "ruin").Says(Open, false).Says(Roof, true).Says(Dark, .8f).Says(Law, null).Says(Camp, false).Says(Remembers, 30);
        return atlas;
    }

    /// <summary>The straw that an arrow sticks in, from where the heath's own numbers begin.</summary>
    internal static (Vector3 Min, Vector3 Max) Target => (Butt - ButtHalf, Butt + ButtHalf + new Vector3(0, 1.5f, 0));

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
