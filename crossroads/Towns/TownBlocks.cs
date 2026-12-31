using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Towns.Blocks;

namespace Crossroads.Towns;

/// <summary>A box that stands in a block, as that was drawn: its middle east, up and south from the block's north-west corner, and its size.</summary>
internal readonly record struct Prop(Vector3 At, Vector3 Size, Color Color);

/// <summary>
/// The blocks that Crossroads makes up its walled village from. Each is sixteen metres long and wide, and was drawn by hand: a street down its middle or to it, houses close beside that, and what else there is.
/// </summary>
internal static class TownBlocks
{
    internal const float Side = 16, StreetWide = 3.5f;

    // A side that a street leads out of, and any other. Behind the houses lie yards.
    private const string Way = "street", Yard = "yard";

    // The street is in the middle, so this far from the edge there is room for a house with its doorstep. Between two houses an alley leads to what is behind them, and so whoever comes through a hole in the wall gets on.
    private const float Behind = 2.8f, First = 3.7f, Second = 12.3f, East = MathF.PI / 2, West = -MathF.PI / 2, North = 0, South = MathF.PI;
    private static readonly Vector2 wide = new(7.4f, 5), narrow = new(5.6f, 5);

    private static readonly Color stone = Color.FromSrgb(.52f, .51f, .48f), oak = Color.FromSrgb(.42f, .30f, .19f), earth = Color.FromSrgb(.33f, .24f, .16f), leaves = Color.FromSrgb(.30f, .46f, .22f), bark = Color.FromSrgb(.34f, .27f, .20f),
        cloth = Color.FromSrgb(.72f, .28f, .24f), sail = Color.FromSrgb(.84f, .78f, .62f), straw = Color.FromSrgb(.80f, .69f, .38f);

    private static readonly string[] paved = [.. Enumerable.Repeat("pppppppp", 8)], between = [.. Enumerable.Repeat("eeppppee", 8)], yard = ["eeppppee", "eeppppee", "eeppppee", .. Enumerable.Repeat("eeeeeeee", 5)];

    /// <summary>What the letters of a block's ground stand for.</summary>
    internal static Color Ground(char letter) => letter switch { 'p' => Color.FromSrgb(.58f, .55f, .49f), 'g' => Color.FromSrgb(.40f, .53f, .27f), _ => Color.FromSrgb(.50f, .43f, .32f) };

    internal static readonly BlockSet Set = new(Side, [Way],
    [
        Lane("lane", Home("west 1", Behind, First, East), Home("west 2", Behind, Second, East), Home("east 1", Side - Behind, First, West), Home("east 2", Side - Behind, Second, West)),
        Lane("garden lane", Home("west 1", Behind, First, East), Home("west 2", Behind, Second, East), Home("east 1", Side - Behind, First, West)) with
        {
            Ground = ["eeppppee", "eeppppee", "eeppppee", "eeppppee", .. Enumerable.Repeat("eeppppgg", 4)],
            Spots = [new("beans 1", Good.Work, new(11.2f, 0, 10.6f), East), new("beans 2", Good.Work, new(11.2f, 0, 13.4f), East)],
        },
        Lane("shop lane", Home("west 1", Behind, First, East), new("west 2", new(Behind, Second), East, wide) { Words = ["trade"] }, new("east 1", new(Side - Behind, First), West, wide) { Words = ["trade"] }, Home("east 2", Side - Behind, Second, West)),
        Lane("gate lane", new("west 1", new(Behind, First), East, narrow) { Words = ["guard"] }, Home("west 2", Behind, Second, East), Home("east 1", Side - Behind, First, West), Home("east 2", Side - Behind, Second, West)),
        new("corner", Way, Way, Yard, Yard)
        {
            Streets = [Street("street", new(8, 0), new(8, 8), new(16, 8))], Ground = yard,
            Plots = [Home("west 1", Behind, First, East), Home("west 2", Behind, Second, East), Home("south", 11.6f, Side - Behind, North), Small("inner", 13.1f, Behind, South)],
        },
        new("tee", Way, Way, Way, Yard)
        {
            Streets = [Street("street", new(8, 0), new(8, 16)), Street("side street", new(8, 8), new(16, 8))], Ground = between,
            Plots = [Home("west 1", Behind, First, East), Home("west 2", Behind, Second, East), Small("inner 1", 13.1f, Behind, South), Small("inner 2", 13.1f, Side - Behind, North)],
        },
        new("market", Way, Way, Way, Way)
        {
            Words = ["market"], Streets = [Street("street", new(8, 0), new(8, 16)), Street("cross street", new(0, 8), new(16, 8))], Ground = paved,
            Spots =
            [
                OnBench("bench 1", 1.4f, 3.6f, East), OnBench("bench 2", 5.8f, 3.6f, West), OnBench("bench 3", 3.6f, 1.4f, South), OnBench("bench 4", 3.6f, 5.8f, North),
                new("stall 1", Good.Work, new(12.6f, 0, 2), South), new("stall 2", Good.Work, new(3.4f, 0, 14), North), new("stall 3", Good.Work, new(12.6f, 0, 14), North),
                // Whoever has nowhere else to be stands about here, and looks to where the streets cross.
                .. new Vector2[] { new(6, 6), new(10, 6), new(6, 10), new(10, 10), new(6, 1.2f), new(10, 1.2f), new(14.8f, 6), new(14.8f, 10), new(10, 14.8f), new(6, 14.8f), new(1.2f, 10), new(1.2f, 6.4f) }
                    .Select((at, i) => new LocalSpot($"corner {i + 1}", Good.Stand, new(at.X, 0, at.Y), MathF.Atan2(8 - at.X, at.Y - 8))),
            ],
        },
        End("inn", 4.6f, new Plot("house", new(8, 10.7f), North, new(12.4f, 9.2f)) { Words = ["inn"] }) with { Ground = paved },
        End("smithy", 7, Home("west", Behind, First, East), Home("east", Side - Behind, First, West), new Plot("house", new(8, 12.2f), North, new(8.2f, 7.2f)) { Words = ["smithy"] }),
        End("barnyard", 5, new Plot("house", new(8, 11.2f), North, new(10.2f, 8.2f)) { Words = ["barn"] }) with { Spots = [new("wood 1", Good.Work, new(2.2f, 0, 4.6f), North), new("wood 2", Good.Work, new(4.4f, 0, 4.6f), North)] },
        End("court", 8, Home("west", Behind, 6.6f, East), Home("east", Side - Behind, 6.6f, West), Home("south", 8, Side - Behind, North)),
        End("green", 6) with { Words = ["green"], Ground = ["gggppggg", "gggppggg", "gggppggg", .. Enumerable.Repeat("gggggggg", 5)], Spots = [OnBench("under the trees 1", 7, 8.6f, East, .8f), OnBench("under the trees 2", 9.4f, 10.4f, North, .8f)] },
        End("orchard", 3) with { Words = ["orchard"], Ground = ["gggppggg", .. Enumerable.Repeat("gggggggg", 7)] },
    ]);

    /// <summary>A place on a bench, which stands so far behind it.</summary>
    private static LocalSpot OnBench(string name, float east, float south, float yaw, float far = HouseKind.ToSeat) => new(name, Good.Seat, new(east, 0, south), yaw) { Rest = LaidTown.Behind(new(east, 0, south), yaw, far) };

    /// <summary>What stands in a block besides its houses.</summary>
    internal static IEnumerable<Prop> Props(string block)
    {
        switch (block)
        {
            case "garden lane":
                foreach (float z in (float[])[10.6f, 13.4f])
                {
                    yield return new(new(13.4f, .12f, z), new(3, .25f, 1.6f), earth);
                    yield return new(new(13.4f, .5f, z), new(2.6f, .5f, .5f), leaves);
                }
                break;
            case "market":
                yield return new(new(3.6f, .45f, 3.6f), new(1.7f, .9f, 1.7f), stone);
                yield return new(new(3.6f, 2.6f, 3.6f), new(2.2f, .2f, 2.2f), oak);
                foreach (float side in (float[])[-.95f, .95f]) yield return new(new(3.6f + side, 1.3f, 3.6f), new(.15f, 2.6f, .15f), oak);
                foreach (float side in (float[])[-2.2f - HouseKind.ToSeat, 2.2f + HouseKind.ToSeat])
                {
                    yield return new(new(3.6f + side, HouseKind.Seat / 2, 3.6f), new(.45f, HouseKind.Seat, 1.8f), oak);
                    yield return new(new(3.6f, HouseKind.Seat / 2, 3.6f + side), new(1.8f, HouseKind.Seat, .45f), oak);
                }
                foreach ((float x, float z, Color color) in ((float, float, Color)[])[(12.6f, 3.3f, cloth), (3.4f, 12.7f, sail), (12.6f, 12.7f, cloth)])
                {
                    yield return new(new(x, .45f, z), new(2.6f, .9f, .8f), oak);
                    yield return new(new(x, 2.35f, z + (z < 8 ? -.5f : .5f)), new(3, .12f, 2.2f), color);
                    foreach (float side in (float[])[-1.35f, 1.35f]) yield return new(new(x + side, 1.15f, z), new(.12f, 2.3f, .12f), oak);
                }
                break;
            case "inn":
            case "court":
                foreach (float x in (float[])[2.6f, 13.4f])
                    foreach (Prop part in Tree(x, 2.2f, 3.2f)) yield return part;
                break;
            case "barnyard":
                yield return new(new(3, .55f, 2.6f), new(3.2f, 1.1f, .9f), oak);
                yield return new(new(13, .7f, 3), new(2.4f, 1.4f, 2.4f), straw);
                break;
            case "orchard":
                foreach (float x in (float[])[3, 8, 13])
                    foreach (float z in (float[])[4, 8.6f, 13.2f])
                        foreach (Prop part in Tree(x, z, 2.8f + x % 5 * .2f)) yield return part;
                break;
            case "green":
                foreach ((float x, float z, float high) in ((float, float, float)[])[(4, 4, 4.4f), (12, 4.6f, 3.6f), (4.6f, 12.6f, 3.8f), (13, 12.8f, 4.8f)])
                    foreach (Prop part in Tree(x, z, high)) yield return part;
                yield return new(new(6.2f, HouseKind.Seat / 2, 8.6f), new(.45f, HouseKind.Seat, 1.8f), oak);
                yield return new(new(9.4f, HouseKind.Seat / 2, 11.2f), new(1.8f, HouseKind.Seat, .45f), oak);
                break;
        }
    }

    private static Prop[] Tree(float x, float z, float high) =>
    [
        new(new(x, high * .3f, z), new(.35f, high * .6f, .35f), bark), new(new(x, high * .75f, z), new(high * .62f, high * .4f, high * .62f), leaves), new(new(x, high * 1.02f, z), new(high * .38f, high * .25f, high * .38f), leaves),
    ];

    private static Plot Home(string name, float x, float z, float looks) => new(name, new(x, z), looks, wide) { Words = ["home"] };
    private static Plot Small(string name, float x, float z, float looks) => new(name, new(x, z), looks, narrow) { Words = ["home"] };
    private static BlockStreet Street(string name, params Vector2[] line) => new(name, line, StreetWide);
    private static Block Lane(string name, params Plot[] plots) => new(name, Way, Yard, Way, Yard) { Streets = [Street("street", new(8, 0), new(8, 16))], Plots = plots, Ground = between };

    /// <summary>A street that comes in from the north and ends before a house.</summary>
    private static Block End(string name, float length, params Plot[] plots) => new(name, Way, Yard, Yard, Yard) { Streets = [Street("street", new(8, 0), new(8, length))], Plots = plots, Ground = yard };
}
