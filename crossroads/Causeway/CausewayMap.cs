using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Roads;

namespace Crossroads.Causeway;

/// <summary>
/// The wagon's road with a hill to its north that has a gun on it, a ridge to watch from, a checkpoint on the middle leg and a
/// gatehouse over the gate. The hill is further from the road than the ground about the player reaches, so either can be here
/// without the other.
/// </summary>
internal static class CausewayMap
{
    internal const string Gun = "gun", Checkpoint = "checkpoint", Gatehouse = "gatehouse", Board = "board", Clerk = "clerk";

    private static readonly Vector3 Min = new(-16, 0, -50), Max = new(64, 0, 10);

    /// <summary>The wagon's own road, and on its middle leg a checkpoint.</summary>
    private static readonly Road Road = new("the causeway", WagonMap.Place, WagonMap.Road.Points, new Gate(Checkpoint, 42), new Gate(WagonMap.Gate, 56));

    /// <summary>
    /// The clerk's own way beside the wagon's, from the store to the board at the depot. It keeps to the outer side of both bends, so
    /// that it never crosses the other, and is far enough from it for two to pass in the gateway. Whoever finds the gate shut waits inside the yard.
    /// </summary>
    internal static readonly Road Walk = new("the clerk's way", WagonMap.Place,
        [Point(55, -25.6f), Point(52, -27.02f), Point(28.97f, -27.02f), Point(28.97f, -23), Point(29.7f, -20), Point(29.7f, 1.7f), Point(-1, 1.7f)], new Gate(WagonMap.Gate, 24.4));

    internal static readonly RoadPlan Plan = new(Road, Min, Max, WagonMap.PlayerStart, Begins: At(9, 14));

    // The hill has three steps, each low enough to walk up, and the ridge two.
    private const float Step = .25f;
    private static readonly Vector3 HillAt = new(-6, 0, -36);
    internal static readonly Vector3 Ridge = new(4, 2 * Step, -10), Hill = new(-6, 3 * Step, -34.6f);

    /// <summary>Where the player comes to when they lie down hurt and wake again days later.</summary>
    internal static readonly Spot Depot = new(WagonMap.Place, new(1, 0, 4.5f));

    /// <summary>The gun looks east over the road, and the man who serves it stands behind it.</summary>
    internal static readonly Box GunBox = Solid(new(-6.9f, 3 * Step, -36.5f), new(-5.1f, 3 * Step + .9f, -35.5f), WagonMap.Iron);
    internal static readonly Vector3 Muzzle = new(-4.6f, 3 * Step + 1.1f, -36);
    internal static readonly Spot GunnerAt = new(WagonMap.Place, new(-7.6f, 3 * Step, -36), MathF.PI / 2);
    internal static readonly Spot ClerkAt = Walk.At(0) with { Feet = new(55, 0, -25.6f) };

    internal static readonly Box BoardBox = Solid(new(-1.6f, 0, 2.6f), new(-.4f, 1.7f, 2.75f), WagonMap.Pale);

    /// <summary>What the first shot breaks out of the gatehouse. It is above everybody's head and only drawn.</summary>
    internal static readonly Box Parapet = Solid(new(29.1f, 2.8f, -28.9f), new(29.9f, 3.6f, -27.1f), WagonMap.Stone);
    internal static readonly Box[] ParapetEnds = [Solid(new(29.1f, 2.8f, -30.5f), new(29.9f, 3.6f, -28.9f), WagonMap.Stone), Solid(new(29.1f, 2.8f, -27.1f), new(29.9f, 3.6f, -25.5f), WagonMap.Stone)];
    internal static readonly Box Barrel = Solid(new(-6.6f, 3 * Step + .9f, -36.2f), new(-4.7f, 3 * Step + 1.3f, -35.8f), WagonMap.Iron), BarrelDown = Barrel with { Centre = new(-5.2f, 3 * Step + .2f, -37.1f) };
    internal static Box Paper(Color color) => Solid(new(-1.2f, 1, 2.75f), new(-.8f, 1.5f, 2.78f), color);

    /// <summary>The bar across the road while nobody is let through, and once they are.</summary>
    internal static readonly Box BarUp = Solid(new(26.9f, .9f, -14.85f), new(27, 3.1f, -14.75f), WagonMap.Pale);
    internal static readonly Box Bar = Solid(new(26.9f, .95f, -14.85f), new(29.1f, 1.05f, -14.75f), WagonMap.Pale);

    /// <summary>Where a shot comes down that was meant for one of these.</summary>
    internal static Vector3 AimedAt(string target) => target switch
    {
        Gatehouse => Parapet.Centre,
        WagonMap.Store => WagonMap.Bin.Centre with { Y = WagonMap.Bin.Size.Y },
        _ => throw new ArgumentException($"Nobody shoots at '{target}'.", nameof(target)),
    };

    internal static readonly Box[] Boxes =
    [
        .. WagonMap.Land(Min, Max), .. WagonMap.AlongTheRoad,
        .. Tiers(HillAt, 6.5f, 3), .. Tiers(Ridge with { Y = 0 }, 4, 2),
        GunBox, BoardBox,
        // The gatehouse stands on the ends of the yard's wall and leaves the way beneath it free.
        Solid(new(29.35f, WagonMap.WallHigh, -26), new(29.65f, 2.4f, -25.5f), WagonMap.Stone),
        Solid(new(29.35f, WagonMap.WallHigh, -30.5f), new(29.65f, 2.4f, -30), WagonMap.Stone),
        Solid(new(29.1f, 2.4f, -30.5f), new(29.9f, 2.8f, -25.5f), WagonMap.Stone),
    ];

    private static IEnumerable<Box> Tiers(Vector3 at, float wide, int many) =>
        Enumerable.Range(0, many).Select(tier => Solid(at + new Vector3(-wide + 1.5f * tier, 0, -wide + 1.5f * tier), at + new Vector3(wide - 1.5f * tier, (tier + 1) * Step, wide - 1.5f * tier), WagonMap.Hedge));

    /// <summary>A time of day in the seconds that the clock counts here.</summary>
    internal static double At(int hour, int minute, double second = 0) => (hour * 60 + minute) * 60 + second;

    private static Vector3 Point(float x, float z) => new(x, -.15f, z);
    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
