using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Crossroads.Causeway;

/// <summary>
/// The causeway with more land to its west (docs/weather.md): a shed at the depot to go into, two carts that wait beside it, and a road that forks
/// behind it, thirty metres on. Beyond the hedges there is only something to look at: a plain with woods on it, to see the rain come over.
/// </summary>
internal static class DownpourMap
{
    internal const string Fork = "fork", Shed = "shed", Heath = "heath", Left = "left", Right = "right";

    private static readonly Vector3 Min = new(-62, 0, -50), Max = new(64, 0, 10);

    /// <summary>The player begins on the ridge and looks west, where the weather comes from.</summary>
    internal static readonly RoadPlan Plan = CausewayMap.Plan with { Min = Min, Max = Max, PlayerStart = CausewayMap.Ridge, PlayerYaw = -MathF.PI / 2 };

    /// <summary>Where the road forks, and where the marks are looked for: a little way into either road.</summary>
    internal static readonly Vector3 ForkAt = new(-30, 0, 0);
    private static readonly Vector3 LeftAt = new(-36, 0, 2.6f), RightAt = new(-36, 0, -2.6f);
    /// <summary>The middle of the shed, at its roof.</summary>
    internal static readonly Vector3 ShedAt = new(5.8f, 2.4f, 7.7f);

    /// <summary>Where the old tree stands, in the field north of the road, and how tall it is, in metres.</summary>
    internal static readonly Vector3 TreeAt = new(-22, 0, -14);
    internal const float TreeTall = 11;

    internal static Vector3 MarksAt(string way) => way == Left ? LeftAt : RightAt;

    // To whoever goes west the left is the south.
    private static readonly Vector3[] LeftOn = [Point(-30, 0), Point(-36, 2.6f), Point(-62, 7), Point(-330, 48)], RightOn = [Point(-30, 0), Point(-36, -2.6f), Point(-62, -14), Point(-320, -120)];

    /// <summary>The carts' roads, from where each has waited. They go on out of the land that can be walked on.</summary>
    internal static readonly Road LeftRoad = Forks("the left road", Point(-9, 3.4f), Point(-14, 0), LeftOn), RightRoad = Forks("the right road", Point(-12.6f, 5.6f), Point(-18, 0), RightOn);
    internal static readonly Road ScoutLeft = new("after the left cart", WagonMap.Place, LeftOn), ScoutRight = new("after the right cart", WagonMap.Place, RightOn);

    /// <summary>The scout lies on the heath to the north, and comes down to the fork.</summary>
    internal static readonly Road ScoutWay = new("the scout's way", WagonMap.Place, [Point(-31, -33), Point(-31, -1)]);

    // The people of the depot: where each is out of doors, and where they stand in the shed.
    internal static readonly Road FactorIn = new("the factor's way in", WagonMap.Place, [Point(.5f, 3.3f), Point(3.4f, 5), Point(4.2f, 7)]);
    internal static readonly Road CookIn = new("the cook's way in", WagonMap.Place, [Point(-4.5f, 6.8f), Point(2.6f, 5.6f), Point(5.6f, 8)]);
    internal static readonly Road PorterIn = new("the porter's way in", WagonMap.Place, [Point(-6.4f, 4.8f), Point(2.6f, 4.8f), Point(6.8f, 6.8f)]);
    internal static readonly Spot WatchmanAt = new(WagonMap.Place, new(-3, 0, -2.6f), -MathF.PI / 2);

    /// <summary>The same way out again.</summary>
    internal static Road Back(Road way) => new($"{way.Name}, and out", way.Place, way.Points.Reverse());

    internal static readonly Road[] Roads = [LeftRoad, RightRoad, ScoutLeft, ScoutRight, ScoutWay, .. ((Road[])[FactorIn, CookIn, PorterIn]).SelectMany(way => (Road[])[way, Back(way)])];

    private static readonly Color Boards = new(.36f, .27f, .18f, 1), Thatch = new(.50f, .42f, .24f, 1), Woods = new(.12f, .19f, .10f, 1), Plain = new(.27f, .34f, .20f, 1), Field = new(.42f, .40f, .20f, 1), Wall = new(.70f, .66f, .56f, 1),
        Dry = new(.43f, .37f, .28f, 1), Rut = new(.17f, .13f, .09f, 1),
        Bark = new(.25f, .19f, .13f, 1), Leaves = new(.16f, .27f, .11f, 1), Char = new(.05f, .045f, .04f, 1), Heartwood = new(.66f, .52f, .33f, 1);

    internal static readonly Box[] Boxes =
    [
        .. CausewayMap.Boxes.Except(WagonMap.Land(CausewayMap.Plan.Min, CausewayMap.Plan.Max)),
        .. WagonMap.Land(Min, Max),
        // The shed is open to the road.
        Solid(new(3, 0, 9.2f), new(8.6f, 2.4f, 9.4f), Boards), Solid(new(2.8f, 0, 6), new(3, 2.4f, 9.4f), Boards), Solid(new(8.6f, 0, 6), new(8.8f, 2.4f, 9.4f), Boards),
        Solid(new(2.4f, 2.4f, 5.4f), new(9.2f, 2.6f, 9.8f), Thatch),
        // The cook's hearth.
        Solid(new(-5.1f, 0, 7.4f), new(-3.9f, .5f, 8.4f), WagonMap.Stone),
        // The foot of the old tree. The rest of it is only drawn, because it doesn't stay as it is.
        new(TreeAt + Vector3.UnitY * .7f, new(1.1f, 1.4f, 1.1f), Bark),
    ];

    private static readonly (Vector3 At, float Yaw, float Long)[] Tracks = [.. ((Vector3[][])[[.. LeftRoad.Points], [.. RightRoad.Points]]).SelectMany(Pieces)];

    /// <summary>What there is to see beyond the hedges, near things small and far ones large: woods, fields and a church, for the rain to swallow one after another.</summary>
    private static readonly Box[] Far = [.. FarOff()];

    private static IEnumerable<Box> FarOff()
    {
        yield return Solid(new(-60_000, -.4f, -60_000), new(60_000, -.06f, 60_000), Plain);
        Random dice = new(12850);
        foreach ((float off, int many, float wide, float high) in ((float, int, float, float)[])[(260, 14, 26, 9), (700, 18, 60, 12), (1600, 22, 170, 15), (3600, 26, 420, 24), (7500, 30, 900, 60)])
            for (int i = 0; i < many; i++)
            {
                double way = (i + dice.NextDouble() * .7) / many * Math.Tau, far = off * (.8 + dice.NextDouble() * .5);
                Vector3 at = new((float)(Math.Cos(way) * far), 0, (float)(Math.Sin(way) * far));
                float broad = wide * (float)(.5 + dice.NextDouble()), deep = wide * (float)(.3 + dice.NextDouble() * .6), tall = high * (float)(.7 + dice.NextDouble() * .6);
                yield return new Box(at + Vector3.UnitY * tall / 2, new(broad, tall, deep), Woods);
                if (i % 3 == 0) yield return new Box(at * .82f + Vector3.UnitY * -.04f, new(broad * 1.6f, .08f, deep * 2), Field);
            }
        // A village with its church, a kilometre to the west.
        for (int i = 0; i < 6; i++) yield return Solid(new(-1050 + i * 22, 0, -150 - i % 3 * 24), new(-1038 + i * 22, 6, -140 - i % 3 * 24), Wall);
        yield return Solid(new(-1000, 0, -120), new(-990, 26, -110), Wall);
        yield return Solid(new(-998, 26, -118), new(-992, 38, -112), Boards);
    }

    /// <summary>Draws the plain, the two roads, and the marks on them, each as strong as there is still something of it.</summary>
    internal static void Draw(IReadOnlyList<(string Way, float Left)> marks, Action<Box, float> draw)
    {
        foreach (Box box in Far) draw(box, 0);
        foreach ((Vector3 at, float yaw, float metres) in Tracks) draw(new Box(at with { Y = -.02f }, new(2.2f, .08f, metres + 1), Dry), yaw);
        foreach ((string way, float left) in marks)
        {
            // Five shades are enough to see it go.
            float shade = MathF.Ceiling(left * 5) / 5;
            Color color = new(float.Lerp(Dry.R, Rut.R, shade), float.Lerp(Dry.G, Rut.G, shade), float.Lerp(Dry.B, Rut.B, shade), 1);
            foreach ((Vector3 at, float yaw, float metres) in Pieces(way == Left ? [.. LeftRoad.Points] : [.. RightRoad.Points]))
            {
                Vector3 ahead = Facing.Forward(yaw), aside = new(-ahead.Z, 0, ahead.X);
                foreach (float side in (ReadOnlySpan<float>)[-.55f, .55f]) draw(new Box((at + aside * side) with { Y = -.012f }, new(.16f, .08f, metres), color), yaw);
            }
        }
    }

    /// <summary>Draws the old tree above its foot: whole, or as the lightning has left it, split down to there and black, with its crown on the ground.</summary>
    internal static void DrawTree(bool split, Action<Box, Quaternion> draw)
    {
        if (!split)
        {
            Piece(new(0, 4, 0), new(.9f, 5.4f, .9f), Bark);
            Piece(new(0, 7, 0), new(5.6f, 2.8f, 5.2f), Leaves);
            Piece(new(-1.5f, 6, 1.3f), new(3.4f, 2, 3.2f), Leaves, .5f);
            Piece(new(1.6f, 6.2f, -1.2f), new(3.2f, 2.2f, 3.4f), Leaves, .8f);
            Piece(new(.2f, 9.3f, .1f), new(3.4f, 3, 3.2f), Leaves, .3f);
            return;
        }
        // Two halves that lean apart to the north and the south, so that it is seen from the ridge, and pale where they were torn.
        Quaternion across = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        foreach (float side in (ReadOnlySpan<float>)[-1, 1])
        {
            Quaternion leans = across * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -side * (side < 0 ? .5f : .24f));
            Vector3 from = Vector3.Transform(new Vector3(side * .28f, 1.3f, 0), across), up = Vector3.Transform(Vector3.UnitY, leans), aside = Vector3.Transform(Vector3.UnitX * side, leans);
            float tall = side < 0 ? 3 : 4.6f;
            draw(new Box(TreeAt + from + up * tall / 2, new(.45f, tall, .85f), Char), leans);
            draw(new Box(TreeAt + from + up * (tall * .52f) - aside * .24f, new(.04f, tall * .9f, .6f), Heartwood), leans);
        }
        // What came down.
        draw(new Box(TreeAt + new Vector3(.6f, .5f, 3.4f), new(.7f, 4.4f, .7f), Bark), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1.5f));
        Piece(new(.4f, 1.3f, 6.8f), new(4.4f, 2.6f, 4), Leaves, .4f);
        Piece(new(1.8f, .8f, 4.6f), new(2.4f, 1.6f, 2.6f), Leaves, .9f);
        Piece(new(1.4f, .3f, -2.1f), new(1.6f, .6f, 1.2f), Char, .4f);

        void Piece(Vector3 at, Vector3 size, Color color, float yaw = 0) => draw(new Box(TreeAt + at, size, color), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
    }

    private static IEnumerable<(Vector3 At, float Yaw, float Long)> Pieces(Vector3[] line)
    {
        for (int i = 0; i + 1 < line.Length; i++)
        {
            Vector3 way = line[i + 1] - line[i];
            yield return ((line[i] + line[i + 1]) / 2, Facing.Yaw(way), way.Length());
        }
    }

    private static Road Forks(string name, Vector3 from, Vector3 by, Vector3[] on) => new(name, WagonMap.Place, [from, by, .. on], new Gate(Fork, Vector3.Distance(from, by) + Vector3.Distance(by, on[0]) + Vector3.Distance(on[0], on[1])));
    private static Vector3 Point(float x, float z) => new(x, -.15f, z);
    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
