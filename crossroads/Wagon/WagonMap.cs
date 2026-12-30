using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Mechanics;
using RustyWorlds.Handling;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Crossroads.Wagon;

/// <summary>What a scene with this wagon in it is laid out by: its road, the corners of its ground, and where the player begins.</summary>
/// <param name="Begins">What time it is then, in seconds.</param>
/// <param name="PlayerYaw">Which way the player faces then, in radians.</param>
internal sealed record RoadPlan(Road Road, Vector3 Min, Vector3 Max, Vector3 PlayerStart, double Begins = 0, float PlayerYaw = 0)
{
    /// <summary>What the wagon brings.</summary>
    internal ItemDefinition Load { get; init; } = WagonGoods.Grain;

    /// <summary>What it is unloaded into, at the end of the road.</summary>
    internal string Into { get; init; } = WagonMap.Store;
}

/// <summary>
/// A road that goes 28 metres east, 28 north and 28 east again. At its second bend it leads through a gate into a walled yard, and
/// the store is at its end. The walls are low enough to look over. The gate is the only way in.
/// </summary>
internal static class WagonMap
{
    internal const string Place = "road", Wagon = "wagon", Gate = "gate", Lever = "lever", Store = "store", Log = "log", Sack = "sack";

    /// <summary>The corners of what there is to walk on.</summary>
    internal static readonly Vector3 Min = new(-10, 0, -36), Max = new(64, 0, 10);

    /// <summary>
    /// The road, with its gate where the wagon waits for it. Its line lies a little lower than the floor really is, as lines on a map
    /// do. Whoever goes along it stands on the floor.
    /// </summary>
    internal static readonly Road Road = new("the road to the store", Place, [At(0, 0), At(28, 0), At(28, -28), At(56, -28)], new Gate(Gate, 56));

    /// <summary>An existing narrow footpath leaving the first bend (28 m) around the east wall of the yard to the store (68 m). Walkers only.</summary>
    internal static readonly Road Footpath = new("the footpath", Place, [At(28, 0), At(62, 0), At(62, -28), At(56, -28)]);

    /// <summary>An existing side lane leaving the first bend (28 m) east to the overlook (40 m). Open to walker and wagon.</summary>
    internal static readonly Road RidgeLane = new("the ridge lane", Place, [At(28, 0), At(28, 8), At(60, 8)]);

    internal const string Fork = "fork", StartPlace = "start", StorePlace = "store", OverlookPlace = "overlook";

    /// <summary>Read-only road connections around the wagon road: a fork at 28 m, two ways to the store, and a lane to the overlook.</summary>
    internal static readonly RoadNetwork Network = new(
        [Road, Footpath, RidgeLane],
        [
            new RoadJunction(Fork, [new OnRoad(Road, 28), new OnRoad(Footpath, 0), new OnRoad(RidgeLane, 0)]),
            new RoadJunction(StorePlace, [new OnRoad(Road, Road.Length), new OnRoad(Footpath, Footpath.Length)]),
        ],
        [
            new RoadPlace(StartPlace, new OnRoad(Road, 0)),
            new RoadPlace(Fork, new OnRoad(Road, 28)),
            new RoadPlace(StorePlace, new OnRoad(Road, Road.Length)),
            new RoadPlace(OverlookPlace, new OnRoad(RidgeLane, RidgeLane.Length)),
        ]);

    /// <summary>Where the gate hangs, a little beyond the bend, so that the wagon isn't in it while it waits.</summary>
    internal const float GateX = 29.5f;
    internal const float WallHigh = 1.3f;
    private const float GateZ = -28, HalfGate = 1.3f, Thick = .15f;

    internal static readonly Vector3 PlayerStart = new(3, 0, 4.5f);
    internal static readonly RoadPlan Plan = new(Road, Min, Max, PlayerStart);

    /// <summary>Two logs that lie beside the first leg. One of them across the road stops the wagon.</summary>
    internal static readonly Vector3[] Logs = [new(9, .3f, 2.5f), new(10, .3f, 3.2f)];

    private static readonly Color Grass = new(.27f, .34f, .20f, 1), Track = new(.43f, .37f, .28f, 1), Plaster = new(.62f, .56f, .45f, 1);
    internal static readonly Color Stone = new(.52f, .51f, .48f, 1), Hedge = new(.20f, .28f, .15f, 1), Timber = new(.42f, .30f, .19f, 1), Pale = new(.58f, .45f, .29f, 1), Iron = new(.22f, .23f, .26f, 1), Grain = new(.80f, .68f, .36f, 1), Cloth = new(.55f, .46f, .28f, 1);

    /// <summary>The gate as it closes its gateway. It opens into the yard.</summary>
    internal static readonly Box Leaf = Solid(new(GateX - .06f, 0, GateZ - HalfGate), new(GateX + .06f, 1.2f, GateZ + HalfGate), Timber);
    private static readonly Vector3 Hinge = new(GateX, 0, GateZ + HalfGate);
    internal static Shape LeafOpen => Leaf.Shape().Swung(Hinge - Leaf.Centre, right: false);

    /// <summary>Where the leaf is drawn when it is open so far, from 0 to 1, and how it is turned then.</summary>
    internal static (Box Box, float Yaw) LeafAt(float far)
    {
        float yaw = -far * MathF.PI / 2;
        (float sin, float cos) = MathF.SinCos(yaw);
        Vector3 off = Leaf.Centre - Hinge;
        return (Leaf with { Centre = Hinge + new Vector3(off.X * cos - off.Z * sin, off.Y, off.X * sin + off.Z * cos) }, yaw);
    }

    /// <summary>
    /// The lever sits astride the end of the wall beside the gate, so that it can be seen and reached from both sides. It begins less
    /// than a metre up, because going to a thing looks for ground no further below it.
    /// </summary>
    internal static readonly Box LeverBox = Solid(new(GateX - Thick - .05f, .9f, GateZ + HalfGate + .15f), new(GateX + Thick + .05f, WallHigh + .4f, GateZ + HalfGate + .35f), Iron);

    /// <summary>What there is to see of it: a bracket on the wall, and a handle that leans to where the gate stands.</summary>
    internal static readonly Box Bracket = Solid(new(GateX - Thick - .05f, .9f, GateZ + HalfGate + .15f), new(GateX + Thick + .05f, WallHigh + .05f, GateZ + HalfGate + .35f), Iron);
    internal static Box HandleAt(bool shut) => Solid(new(GateX - .05f + (shut ? .12f : -.12f), WallHigh, GateZ + HalfGate + .2f), new(GateX + .05f + (shut ? .12f : -.12f), WallHigh + .4f, GateZ + HalfGate + .3f), Pale);

    /// <summary>The bin that the grain goes into.</summary>
    internal static readonly Box Bin = Solid(new(57.7f, 0, -29), new(59.3f, 1.1f, -27), Plaster);

    // About the point on the floor beneath the middle of each.
    internal static readonly Vector3 CartSize = new(1.2f, 1.4f, 1.8f), LogSize = new(1.6f, .35f, .35f), SackSize = new(.45f, .4f, .45f);

    internal static readonly Shape Cart = Standing(CartSize), LogShape = Standing(LogSize), SackShape = Standing(SackSize);

    /// <summary>The ground between two corners, with hedges all about.</summary>
    internal static Box[] Land(Vector3 min, Vector3 max) =>
    [
        Solid(new(min.X, -.5f, min.Z), new(max.X, 0, max.Z), Grass),
        Solid(new(min.X - .5f, 0, min.Z), new(min.X, 2, max.Z), Hedge),
        Solid(new(max.X, 0, min.Z), new(max.X + .5f, 2, max.Z), Hedge),
        Solid(new(min.X, 0, min.Z - .5f), new(max.X, 2, min.Z), Hedge),
        Solid(new(min.X, 0, max.Z), new(max.X, 2, max.Z + .5f), Hedge),
    ];

    internal static readonly Box[] AlongTheRoad =
    [
        Solid(new(-10, -.3f, -1.1f), new(29.1f, .02f, 1.1f), Track),
        Solid(new(26.9f, -.3f, -29.1f), new(29.1f, .02f, -1.1f), Track),
        Solid(new(29.1f, -.3f, -29.1f), new(57.5f, .02f, -26.9f), Track),
        // The yard, with its gateway to the west.
        Solid(new(GateX - Thick, 0, GateZ + HalfGate), new(GateX + Thick, WallHigh, -24), Stone),
        Solid(new(GateX - Thick, 0, -32), new(GateX + Thick, WallHigh, GateZ - HalfGate), Stone),
        Solid(new(GateX - Thick, 0, -24), new(61, WallHigh, -24 + 2 * Thick), Stone),
        Solid(new(GateX - Thick, 0, -32 - 2 * Thick), new(61, WallHigh, -32), Stone),
        Solid(new(61, 0, -32 - 2 * Thick), new(61 + 2 * Thick, WallHigh, -24 + 2 * Thick), Stone),
        Bin,
        // A tree in the first bend, to tell by from afar where the road turns.
        Solid(new(23.8f, 0, -5.2f), new(24.2f, 3, -4.8f), Timber),
        Solid(new(22.8f, 3, -6.2f), new(25.2f, 5, -3.8f), Hedge),
    ];

    internal static readonly Box[] Boxes = [.. Land(Min, Max), .. AlongTheRoad, WagonSightings.BendHedge, WagonSightings.DispatchBox];

    private static Vector3 At(float x, float z) => new(x, -.15f, z);
    private static Shape Standing(Vector3 size) => new(new Extent(new(-size.X / 2, 0, -size.Z / 2), new(size.X / 2, size.Y, size.Z / 2)));
    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}

internal static class PlacedAsDoor
{
    /// <summary>The first box of a thing as a door that is shut, for whatever knows of nothing else that closes a way.</summary>
    internal static Door AsDoor(this in Placed thing, ulong key)
    {
        Extent box = thing.Shape.Boxes[0];
        Vector3 half = (box.Max - box.Min) / 2, middle = thing.At + Vector3.UnitY * half.Y;
        return new(key, middle - half, middle + half, Shut: true, thing.Turn);
    }
}

/// <summary>What something covers of the floor: a rectangle, turned the way it faces.</summary>
/// <param name="Middle">Its middle. The height doesn't count.</param>
/// <param name="Yaw">Which way it faces (<see cref="Facing"/>).</param>
/// <param name="Aside">How far it reaches to either side.</param>
/// <param name="Ahead">How far it reaches ahead, and as far back.</param>
internal readonly record struct Slab(Vector3 Middle, float Yaw, float Aside, float Ahead)
{
    /// <summary>What only leans against something isn't in it.</summary>
    private const float Leans = .001f;

    /// <summary>What somebody covers. Round as they are, it does no harm to take them for a square.</summary>
    internal static Slab Of(Vector3 feet, float radius, float yaw) => new(feet, yaw, radius, radius);

    internal static Slab Of(in Placed thing)
    {
        Vector3 half = (thing.Shape.Boxes[0].Max - thing.Shape.Boxes[0].Min) / 2;
        return new(thing.At, thing.Turn, half.X, half.Z);
    }

    internal bool Meets(in Slab other) => !IsPast(other) && !other.IsPast(this);

    /// <summary>Whether the other is all beyond one of the edges of this.</summary>
    private bool IsPast(in Slab other)
    {
        Vector3 off = other.Middle - Middle, ahead = Facing.Forward(Yaw), aside = new(-ahead.Z, 0, ahead.X);
        return MathF.Abs(Vector3.Dot(off, ahead)) >= Ahead + other.Reach(ahead) - Leans || MathF.Abs(Vector3.Dot(off, aside)) >= Aside + other.Reach(aside) - Leans;
    }

    private float Reach(Vector3 way)
    {
        Vector3 ahead = Facing.Forward(Yaw);
        return Ahead * MathF.Abs(Vector3.Dot(ahead, way)) + Aside * MathF.Abs(ahead.X * way.Z - ahead.Z * way.X);
    }
}
