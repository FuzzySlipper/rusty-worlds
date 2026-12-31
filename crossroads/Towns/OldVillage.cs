using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Towns;

// Crossroads has a scene of that name.
using Street = RustyWorlds.Towns.Street;

/// <summary>
/// A village as an old game would have left it: a finished list of houses at odd angles, streets and a palisade, that somebody once drew by hand. Nothing in it goes by blocks.
/// Its numbers are metres to the east and to the south of the well, and degrees with the clock from north. All of it can be turned, so that the road comes in at a gate.
/// </summary>
internal static class OldVillage
{
    internal const string Name = "the old village";

    /// <summary>How far it reaches from the well, with its palisade.</summary>
    internal const float Radius = 44;

    /// <summary>The way from the well to the gate that the road comes to, while it isn't turned.</summary>
    internal static readonly float GateFrom = Facing.Yaw(new(2, 0, 41));

    private const float GateWide = 3.6f, WellBeds = .25f;

    private static readonly (int Number, string Name, string Kind, float East, float South, float Looks)[] list =
    [
        (1, "The Kettle", "inn", -14, -15, 131), (2, "the smithy", "smithy", 13.5f, 15, -52), (3, "the bakery", "bakery", -13.5f, 13.5f, 38), (4, "the shop", "shop", 21, -7, -101),
        (5, "the crooked cottage", "cottage", -27, 9, 14), (6, "the low cottage", "cottage", -29, -14, 163), (7, "the bean cottage", "cottage", 25, 17, -13), (8, "the last cottage", "cottage", -7, -32, 74),
        (9, "the barn", "barn", 13, 30, -83), (10, "the guardhouse", "guardhouse", -7, 32, 97),
    ];

    private static readonly Vector2[] palisade = [new(-10, 41), new(14, 41), new(33, 27), new(42, 4), new(36, -22), new(14, -40), new(-13, -41), new(-35, -26), new(-42, -1), new(-32, 27), new(-10, 41)];

    private static readonly (string Name, float Wide, Vector2[] Line)[] streets =
    [
        ("Gate Street", 4, [new(2, 41), new(1, 26), new(0, 6)]), ("Back Street", 3.5f, [new(4, -4), new(9, -10), new(16, -20), new(25, -31)]), ("Crooked Lane", 2.5f, [new(-5, 1), new(-18, 2.5f), new(-34, -5)]),
        ("Bean Lane", 2.5f, [new(5, 2), new(20, 6), new(35, 7)]), ("the green", 13, [new(-4, 0), new(4, 0)]),
    ];

    /// <summary>Lays it out about a point, turned so far with the clock, in radians.</summary>
    internal static LaidTown Lay(Vector3 middle, float turn = 0)
    {
        Vector3 east = new(MathF.Cos(turn), 0, MathF.Sin(turn)), south = new(-MathF.Sin(turn), 0, MathF.Cos(turn));
        List<TownSpot> open = [];
        List<Box> outside = [];
        Color stone = Color.FromSrgb(.52f, .51f, .48f), oak = Color.FromSrgb(.42f, .30f, .19f), earth = Color.FromSrgb(.33f, .24f, .16f), leaves = Color.FromSrgb(.30f, .46f, .22f);
        // The well, with four benches that look at it.
        Put(0, 0, 0, new(1.7f, .9f, 1.7f), .45f, stone);
        Put(0, 0, 0, new(2.2f, .2f, 2.2f), 2.6f, oak);
        foreach (float side in (float[])[-.95f, .95f]) Put(side, 0, 0, new(.15f, 2.6f, .15f), 1.3f, oak);
        for (int i = 0; i < 4; i++)
        {
            float way = 45 + i * 90;
            (float e, float s) = Off(way, 4.4f);
            (float be, float bs) = Off(way, 4.4f + HouseKind.ToSeat);
            Put(be, bs, way, new(1.8f, HouseKind.Seat, .45f), HouseKind.Seat / 2, oak);
            Spot($"bench {i + 1}", Good.Seat, e, s, way + 180);
            open[^1] = open[^1] with { Rest = LaidTown.Behind(open[^1].At.Feet, open[^1].At.Yaw) };
        }
        // Four who work out of doors, at two beds of beans and at the wood.
        foreach ((float e, float s) in ((float, float)[])[(29, -3), (-20, 24)])
        {
            Put(e, s, 0, new(3, WellBeds, 1.2f), WellBeds / 2, earth);
            Put(e, s, 0, new(2.6f, .5f, .5f), WellBeds + .25f, leaves);
            Spot($"beans {e:0}", Good.Work, e, s + 1.3f, 0);
        }
        Put(-1.7f, -21.8f, 20, new(3.2f, 1.1f, .9f), .55f, oak);
        Spot("wood 1", Good.Work, -2, -18.7f, 20);
        Spot("wood 2", Good.Work, .6f, -19.4f, 20);
        // Whoever has nowhere else to be stands about on the green.
        for (int i = 0; i < 12; i++)
        {
            float way = 15 + i * 30;
            (float e, float s) = Off(way, 7.2f);
            Spot($"green {i + 1}", Good.Stand, e, s, way + 180);
        }
        TownWall wall = new("the palisade", [.. palisade.Select(corner => At(corner.X, corner.Y))], .35f, 3.4f);
        return new(Name, middle, Radius, [.. list.Select(one => new LaidHouse(one.Number, one.Name, one.Kind, At(one.East, one.South), Yaw(one.Looks)))])
        {
            Streets = [.. streets.Select(street => new Street(street.Name, [.. street.Line.Select(point => At(point.X, point.Y))], street.Wide))],
            WaysIn = [new("the south gate", new(Name, At(2, 41), Yaw(0)), GateWide, 3.6f), new("the back gate", new(Name, At(25, -31), Yaw(-129.3f)), GateWide, 3.6f)],
            Walls = [wall], InTheOpen = open, Outside = outside,
        };

        Vector3 At(float e, float s, float up = 0) => middle + east * e + south * s + Vector3.UnitY * up;
        float Yaw(float degrees) => LaidTown.Turned(turn, degrees);
        void Put(float e, float s, float looks, Vector3 size, float up, Color color) => outside.Add(new(At(e, s, up), size, color) { Turned = -Yaw(looks) });
        void Spot(string name, GoodFor what, float e, float s, float looks)
        {
            Spot at = new(Name, At(e, s), Yaw(looks));
            open.Add(new(name, what, at));
            if (what == Good.Work && Station.Of(name) is Station station) outside.AddRange(station.StandsAt(at.Feet, at.Yaw));
        }
        // A point so far from the well, and so many degrees from north.
        static (float, float) Off(float degrees, float far) => (MathF.Sin(degrees * MathF.PI / 180) * far, -MathF.Cos(degrees * MathF.PI / 180) * far);
    }
}
