using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Crossroads.Village;

/// <summary>
/// A walled village to the south (+Z) and a moor to the north, joined by a gateway. Both lie in one scene, and each is
/// somebody's home: the village its people's, the moor a herd's and two wolves'.
/// </summary>
internal static class VillageMap
{
    internal const string Village = "village", Moor = "moor";

    /// <summary>The gateway is at z 0. A place is around the player while they are no further than this beyond it.</summary>
    internal const float West = -16, East = 16, North = -44, South = 26, Beyond = 14;
    internal const float Day = 24 * 3600;
    internal const int Morning = 7, Evening = 20;

    internal static readonly Vector3 PlayerStart = new(1.5f, 0, 20), Stall = new(6, 0, 13), GatePost = new(2.6f, 0, 2.2f), Inn = new(-9, 0, 12.6f), Beds = new(-5, 0, 21),
        Gateway = new(0, 0, 1), Herd = new(-6, 0, -26), Den = new(10, 0, -38);

    /// <summary>Where the villagers with no post spend their hours, one after another.</summary>
    private static readonly Vector3[] Haunts = [new(4, 0, 10), new(-4, 0, 14), new(9, 0, 19), new(-2, 0, 6), new(-11, 0, 9)];

    private static readonly Color Grass = new(.27f, .34f, .20f, 1), Heath = new(.33f, .30f, .20f, 1), Stone = new(.52f, .51f, .48f, 1), Timber = new(.42f, .30f, .19f, 1), Plaster = new(.62f, .56f, .45f, 1);

    /// <summary>Everything solid, by the word for it.</summary>
    private static readonly (string Name, Box Box)[] Solids =
    [
        ("the ground", Solid(new(West - 1, -.5f, 0), new(East + 1, 0, South + 1), Grass)),
        ("the ground", Solid(new(West - 1, -.5f, North - 1), new(East + 1, 0, 0), Heath)),
        // The village's wall and its gateway, and the edges of the scene.
        ("the village wall", Solid(new(West, 0, -.3f), new(-1.8f, 2.4f, .3f), Stone)),
        ("the village wall", Solid(new(1.8f, 0, -.3f), new(East, 2.4f, .3f), Stone)),
        ("the outer wall", Solid(new(West - .5f, 0, North), new(West, 2.4f, South), Stone)),
        ("the outer wall", Solid(new(East, 0, North), new(East + .5f, 2.4f, South), Stone)),
        ("the outer wall", Solid(new(West, 0, North - .5f), new(East, 2.4f, North), Stone)),
        ("the outer wall", Solid(new(West, 0, South), new(East, 2.4f, South + .5f), Stone)),
        // The stall's counter, back and awning, the inn, and a rock or two to stand behind on the moor.
        ("the counter", Solid(new(4.8f, 0, 14), new(7.2f, 1, 14.4f), Timber)),
        ("the back of the stall", Solid(new(4.8f, 0, 11.6f), new(7.2f, 2.3f, 11.8f), Timber)),
        ("the awning", Solid(new(4.6f, 2.3f, 11.6f), new(7.4f, 2.4f, 14.5f), Plaster)),
        ("the inn", Solid(new(-13, 0, 13.6f), new(-6, 3.4f, 18), Plaster)),
        ("the inn's door", InnDoor),
        ("a rock", Solid(new(3, 0, -17), new(5.4f, 2.2f, -15), Stone)),
        ("a rock", Solid(new(-12, 0, -13), new(-10, 1.8f, -10.6f), Stone)),
    ];

    /// <summary>A signpost at the western end of the wall's opening. It shows the way to the town, and nobody runs into it.</summary>
    internal static Box Signpost { get; } = Solid(new(-1.8f, 1.2f, .05f), new(-1.72f, 1.7f, .9f), Timber);
    internal static Box InnDoor => Solid(new(-9.6f, 0, 13.5f), new(-8.4f, 2.1f, 13.6f), Timber);

    internal static readonly Box[] Boxes = [.. Solids.Select(solid => solid.Box)];

    /// <summary>What stands at a point, by the word for it, or null where there is nothing.</summary>
    internal static string? SolidAt(Vector3 point)
    {
        foreach ((string name, Box box) in Solids)
        {
            Vector3 off = Vector3.Abs(point - box.Centre) - box.Size / 2;
            if (MathF.Max(off.X, MathF.Max(off.Y, off.Z)) < .05f) return name;
        }
        return null;
    }

    internal static bool AtTheInn(Vector3 feet) => Vector3.Distance(feet, Inn) < 2.5f;
    internal static bool AtTheStall(Vector3 feet) => Vector3.Distance(feet, Stall) < 4;

    /// <summary>Whether the rain is kept off here: under the awning of the stall.</summary>
    internal static bool Roofed(Vector3 feet) => feet is { X: > 4.6f and < 7.4f, Z: > 11.8f and < 14 };

    internal static string PlaceAt(Vector3 feet) => feet.Z < 0 ? Moor : Village;
    internal static Spot SpotAt(Vector3 feet, float yaw = 0) => new(PlaceAt(feet), feet, yaw);
    internal static double HourOf(double now) => now % Day / 3600;
    internal static bool Night(double now) => HourOf(now) is < Morning or >= Evening;

    /// <summary>When it next gets light or dark.</summary>
    internal static double NextLight(double now)
    {
        double day = Math.Floor(now / Day) * Day;
        return day + (HourOf(now) < Morning ? Morning : HourOf(now) < Evening ? Evening : 24 + Morning) * 3600;
    }

    /// <summary>Where someone of the village is at this time of a usual day, and whether that is indoors.</summary>
    internal static (Spot Spot, bool Indoors) DayOf(string who, double now)
    {
        double hour = HourOf(now);
        if (who == "guard") return (SpotAt(GatePost), false);
        if (Night(now)) return (SpotAt(Inn), true);
        if (who.StartsWith("trader", StringComparison.Ordinal)) return (SpotAt(new(9, 0, 13), -MathF.PI / 2), false);
        if (who is "keeper" or "cousin") return (SpotAt(Stall, MathF.PI), false);
        return (SpotAt(Haunts[((int)hour + who[^1]) % Haunts.Length]), false);
    }

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
