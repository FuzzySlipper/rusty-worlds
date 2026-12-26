using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Crossroads.Causeway;

/// <summary>
/// The causeway without its gun, on the morning of the clerk's note (docs/people.md): the gate is shut before the wagon comes, a
/// storekeeper stands by a bell in the yard, and the factor by the board at the depot.
/// </summary>
internal static class NoteMap
{
    internal const string Bell = "bell";

    /// <summary>The wagon sets out, is at the shut gate before the clerk counts, and with the gate open would be at the store.</summary>
    internal static readonly RoadPlan Plan = CausewayMap.Plan with { Begins = CausewayMap.At(9, 23, 50) };

    internal static readonly GateTimes Gate = new(Shut: true, Opens: CausewayMap.At(9, 28));

    /// <summary>When the factor has to say whether a second wagon goes.</summary>
    internal static readonly double Decides = CausewayMap.At(9, 29);

    // The bell hangs in the corner of the yard, right by its low wall: the gate keeps everybody in or out, and whoever comes along outside
    // can still talk to the storekeeper and reach the rope over it.
    internal static readonly Spot StorekeeperAt = new(WagonMap.Place, new(58.3f, 0, -24.6f), 0);

    /// <summary>He looks along the road, and turns about to the board when there is something on it.</summary>
    internal static readonly Spot FactorAt = new(WagonMap.Place, new(.5f, 0, 3.3f), MathF.PI / 2);

    internal static readonly Spot FactorReads = new(WagonMap.Place, FactorAt.Feet, -2);

    private static readonly Vector3 PostAt = new(59.9f, 0, -24.4f), HangsAt = PostAt + new Vector3(-.7f, 2.45f, 0);

    internal static readonly Box Post = Solid(PostAt - new Vector3(.09f, 0, .09f), PostAt + new Vector3(.09f, 3, .09f), WagonMap.Timber);
    private static readonly Box Arm = Solid(PostAt + new Vector3(-.85f, 2.85f, -.06f), PostAt + new Vector3(.09f, 3, .06f), WagonMap.Timber);
    private static readonly Color Bronze = new(.72f, .54f, .22f, 1);

    /// <summary>What one lays hands on: the rope, from where it hangs down to the knee.</summary>
    internal static readonly Box Rope = Solid(HangsAt + new Vector3(-.03f, -1.75f, -.03f), HangsAt + new Vector3(.03f, -.2f, .03f), WagonMap.Pale);

    /// <summary>Where the bell is heard from.</summary>
    internal static Vector3 Sounds => HangsAt;

    internal static readonly Box[] Boxes = [.. CausewayMap.Boxes.Where(box => box != CausewayMap.GunBox), Post];

    /// <summary>The bell, swung so far to one side, and what is left of its rope.</summary>
    internal static void Draw(float swung, bool cut, Action<Box, float> draw)
    {
        draw(Arm, 0);
        Vector3 aside = new(0, 0, swung);
        draw(new(HangsAt + aside, new(.34f, .36f, .34f), Bronze), 0);
        draw(new(HangsAt + aside - Vector3.UnitY * .2f, new(.44f, .08f, .44f), Bronze), 0);
        if (!cut) draw(Rope with { Centre = Rope.Centre + aside / 2 }, 0);
        else
        {
            draw(Solid(HangsAt + new Vector3(-.03f, -.5f, -.03f), HangsAt + new Vector3(.03f, -.2f, .03f), WagonMap.Pale), 0);
            // What was cut off lies on the ground.
            draw(Solid(new(HangsAt.X - .35f, 0, HangsAt.Z - .1f), new(HangsAt.X + .35f, .07f, HangsAt.Z + .1f), WagonMap.Pale), .5f);
        }
    }

    /// <summary>The factor's order, pinned beside the clerk's note.</summary>
    internal static readonly Box Order = Solid(new(-.72f, 1.05f, 2.75f), new(-.48f, 1.45f, 2.78f), new(.93f, .80f, .52f, 1));

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
