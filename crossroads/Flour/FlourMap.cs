using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Roads;

namespace Crossroads.Flour;

/// <summary>
/// The wagon's road with a bakery at its end (docs/quests.md): the baker lives by what comes along it, a smith has his anvil across the yard,
/// and a tree can lie over the first leg, out of sight of both.
/// </summary>
internal static class FlourMap
{
    internal const string Tree = "tree", Baker = "baker", Smith = "smith", Carter = "carter", Bin = "bin";

    /// <summary>How many seconds of the road's time pass in one of play, so that a morning takes some minutes.</summary>
    internal const double Pace = 30;

    internal const double Hour = 3600, Day = 24 * Hour;

    /// <summary>
    /// In hours: when the wagon sets out each morning, when the two come out of the house, when she bakes with what there is, when she has
    /// waited long enough, from when until when the smith can get away, when they go in, and when the carter goes home.
    /// </summary>
    internal const double SetsOut = 5.25, Rises = 6.5, Bakes = 8.5, Waited = 9.5, Noon = 12, TooLateToGo = 17, Closes = 18.5, GoesHome = 20;

    /// <summary>When the player comes in: she has just been to the gate to look for it.</summary>
    internal const double Enters = 9 + 50 / 60d;

    /// <summary>How far along the driver stops before the tree, and where it lies.</summary>
    internal const double TreeMetres = 17;
    internal static readonly Vector3 TreeAt = new(19.1f, 0, .1f);

    private static readonly Vector3[] bends = [new(36, 0, -26.3f), new(33, 0, -27.02f), new(28.97f, 0, -27.02f), new(28.97f, 0, -23), new(29.7f, 0, -20), new(29.7f, 0, 1.7f)];

    internal static readonly Road Road = new("the flour road", WagonMap.Place, WagonMap.Road.Points, new Gate(Tree, TreeMetres), new Gate(WagonMap.Gate, 56));

    // Everybody keeps clear of the wagon's line, which is the middle of the track, and of the leaf of the gate when it stands open.
    internal static readonly Spot Counter = At(51.6f, -25.1f, 0), Lookout = At(31.2f, -25.6f, -MathF.PI / 2), Anvil = At(37.4f, -25.3f, 0), Door = At(44, -29.7f, MathF.PI), BeforeTheTree = At(20.8f, 1.7f, -MathF.PI / 2);

    /// <summary>In the house, or wherever else nobody can look for them.</summary>
    internal static readonly Spot Inside = At(44, -400, 0);

    /// <summary>What everybody walks, by name. Whoever goes to the tree keeps to the outer side of both bends, so that they can meet the wagon in the gateway.</summary>
    internal static readonly Road ToTheGate = new("to the gate", WagonMap.Place, Line(Counter, [new(49.8f, 0, -25.1f), new(48.5f, 0, -26.3f), new(32.6f, 0, -26)], Lookout)),
        FromTheGate = Back(ToTheGate, "back from the gate"),
        ToTheCounter = new("out to the counter", WagonMap.Place, Line(Door, [new(48.6f, 0, -26.4f), new(49.8f, 0, -25.1f)], Counter)),
        FromTheCounter = Back(ToTheCounter, "in from the counter"),
        ToTheAnvil = new("out to the anvil", WagonMap.Place, Line(Door, [new(38.5f, 0, -26.3f)], Anvil)),
        FromTheAnvil = Back(ToTheAnvil, "in from the anvil"),
        ToTheTree = new("the smith's way", WagonMap.Place, Line(Anvil, bends, BeforeTheTree), new Gate(WagonMap.Gate, Before(Line(Anvil, bends, BeforeTheTree), 30))),
        FromTheTree = new("the smith's way back", WagonMap.Place, Line(BeforeTheTree, bends.Reverse(), Anvil), new Gate(WagonMap.Gate, Before(Line(BeforeTheTree, bends.Reverse(), Anvil), 29)));

    internal static readonly Road[] Ways = [ToTheGate, FromTheGate, ToTheCounter, FromTheCounter, ToTheAnvil, FromTheAnvil, ToTheTree, FromTheTree];

    internal static readonly RoadPlan Plan = new(Road, WagonMap.Min, WagonMap.Max, new(48.9f, 0, -27.2f), Begins: 5 * Hour, PlayerYaw: MathF.PI * .73f) { Load = WagonGoods.Flour, Into = Bin };

    private static readonly Color Wall = new(.70f, .66f, .56f, 1), Brick = new(.55f, .30f, .22f, 1), Roof = new(.36f, .24f, .18f, 1), Board = new(.55f, .41f, .26f, 1), Leaves = new(.19f, .33f, .14f, 1), Bark = new(.36f, .26f, .17f, 1);
    internal static readonly Color Crust = new(.74f, .50f, .24f, 1);

    /// <summary>What her loaves lie on.</summary>
    internal static readonly Box Table = Solid(new(50.6f, 0, -26.3f), new(52.8f, .95f, -25.7f), Board);

    internal static readonly Box[] Boxes =
    [
        .. WagonMap.Land(WagonMap.Min, WagonMap.Max), .. WagonMap.AlongTheRoad,
        // Her oven stands in the corner by the bin, under a roof on two posts.
        Solid(new(57.4f, 0, -26), new(60.4f, 1.5f, -24.4f), Brick), Solid(new(59.4f, 1.5f, -25.2f), new(60, 3.6f, -24.6f), Brick),
        Solid(new(56.6f, 2.5f, -29.4f), new(61, 2.65f, -24.3f), Roof), Solid(new(56.7f, 0, -29.3f), new(56.85f, 2.5f, -29.15f), Board), Solid(new(56.7f, 0, -24.55f), new(56.85f, 2.5f, -24.4f), Board),
        Table,
        // His anvil and forge stand by the north wall, and their house by the south one.
        Solid(new(36.9f, 0, -24.8f), new(37.9f, .8f, -24.45f), WagonMap.Iron), Solid(new(38.8f, 0, -25.1f), new(40.4f, 1.1f, -23.95f), WagonMap.Stone), Solid(new(39.3f, 1.1f, -24.6f), new(39.9f, 3, -24), WagonMap.Stone),
        Solid(new(41.8f, 0, -32), new(46.2f, 2.5f, -30.3f), Wall), Solid(new(41.5f, 2.5f, -32.3f), new(46.5f, 2.75f, -30), Roof), Solid(new(43.5f, 0, -30.3f), new(44.5f, 2.05f, -30.22f), Board), Solid(new(45.1f, 1, -30.3f), new(45.8f, 1.7f, -30.24f), WagonMap.Iron),
    ];

    /// <summary>What closes the road while the tree is down. One can climb over neither the trunk nor the crown.</summary>
    internal static readonly Vector3 TreeSize = new(.55f, .7f, 5.4f);
    internal static readonly Box Trunk = Solid(TreeAt - new Vector3(TreeSize.X / 2, 0, TreeSize.Z / 2), TreeAt + new Vector3(TreeSize.X / 2, TreeSize.Y, TreeSize.Z / 2), Bark);
    internal static readonly Box[] Crown = [Solid(new(18.2f, 0, -3.6f), new(20.2f, 1.3f, -1.7f), Leaves), Solid(new(18.6f, .9f, -3.3f), new(19.8f, 1.9f, -2), Leaves)];

    /// <summary>Both together, about the middle of the trunk. It can be got hold of from anywhere along it.</summary>
    internal static readonly Shape Fallen = new([.. new[] { Trunk, Crown[0] }.Select(part => new Extent(part.Centre - part.Size / 2 - Trunk.Centre, part.Centre + part.Size / 2 - Trunk.Centre))]) { Reach = 3 };

    /// <summary>The same once it has been drawn aside: along the hedge's side of the track, and in nobody's way.</summary>
    internal static readonly Box Aside = new(new Vector3(20, .35f, -4.2f), new(TreeSize.Z, TreeSize.Y, TreeSize.X), Bark);

    /// <summary>An hour of the day that this moment belongs to, and the next time that it is such an hour, now included.</summary>
    internal static double HourOf(double at) => at / Hour % 24;
    internal static double Next(double hour, double from) => Math.Floor(from / Day) * Day + hour * Hour is var today && today >= from ? today : today + Day;

    private static Vector3[] Line(in Spot from, IEnumerable<Vector3> by, in Spot to) => [Low(from.Feet), .. by.Select(Low), Low(to.Feet)];
    private static Road Back(Road way, string name) => new(name, WagonMap.Place, way.Points.Reverse());

    /// <summary>How far along a line it first comes to this x beside the yard's gate.</summary>
    private static double Before(Vector3[] line, float x)
    {
        double far = 0;
        for (int i = 1; i < line.Length; far += Vector3.Distance(line[i - 1], line[i]), i++)
            if (line[i].Z < -26.9f && line[i - 1].Z < -24 && (line[i - 1].X - x) * (line[i].X - x) <= 0 && line[i].X != line[i - 1].X)
                return far + Vector3.Distance(line[i - 1], line[i]) * Math.Abs((x - line[i - 1].X) / (line[i].X - line[i - 1].X));
        throw new InvalidOperationException("It doesn't come through the gate.");
    }

    private static Spot At(float x, float z, float yaw) => new(WagonMap.Place, new(x, 0, z), yaw);
    private static Vector3 Low(Vector3 at) => at with { Y = -.15f };
    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
