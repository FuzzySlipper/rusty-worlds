using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;

namespace Crossroads.WatchGate;

/// <summary>
/// Geometry and landmarks for the <c>gate</c> scene: a stone gateway with two outer Watch guards, a chest tucked
/// round a solid corner wall out of their sight, and a third Watch guard behind an inner courtyard wall.
/// </summary>
internal static class GateMap
{
    internal const string Place = "gate";

    internal const float West = -12f, East = 12f, North = -18f, South = 14f;
    internal const float WallHeight = 3.6f;

    internal static readonly Vector3 Min = new(West, -1f, North);
    internal static readonly Vector3 Max = new(East, 4.5f, South);

    // Spawns and posts (outer guards flank the stone piers at X = ±3.2 so approaching the gate is > 2 m from their faces)
    internal static readonly Vector3 PlayerStart = new(0f, 0f, 10.5f);
    internal static readonly Vector3 CornerSpot = new(-6.2f, 0f, 10.6f);
    internal static readonly Vector3 GateFrontSpot = new(0f, 0f, 2.5f);
    internal static readonly Vector3 Guard1Post = new(-3.2f, 0f, 1.6f);
    internal static readonly Vector3 Guard2Post = new(3.2f, 0f, 1.6f);
    internal static readonly Vector3 Guard3Post = new(-2.0f, 0f, -11.5f);
    internal static readonly Vector3 InnerYardSpot = new(0f, 0f, -3.5f);
    internal static readonly Vector3 ArchwaySpot = new(7.5f, 0f, -8.5f);

    // Corner alcove (west side, behind solid Z=5.2 & X=-4.2 walls -> 100% hidden from outer guards; chest rests on a waist-high supply bench)
    internal static readonly Box ChestBox = new(new(-9.2f, 1.34f, 6.6f), new(1.1f, 0.72f, 0.7f), Color.FromSrgb(.44f, .29f, .16f));
    internal static readonly Box ChestTrim = new(new(-9.2f, 1.72f, 6.6f), new(1.12f, 0.08f, 0.72f), Color.FromSrgb(.66f, .54f, .24f));

    // Dynamic gate barrier at Z = 0, X = -2.2..2.2 (shut until outer guards accept you as Watch)
    internal static readonly Vector3 GateMin = new(-2.2f, 0f, -0.2f);
    internal static readonly Vector3 GateMax = new(2.2f, 2.8f, 0.2f);
    internal static readonly Box GateLeafBox = new(new(0f, 1.4f, 0f), new(4.4f, 2.8f, 0.32f), Color.FromSrgb(.38f, .25f, .15f));
    internal static readonly Vector3 GateRaised = new(0f, 2.6f, 0f);

    internal static readonly Color
        GroundColor = Color.FromSrgb(.50f, .48f, .43f),
        RoadColor = Color.FromSrgb(.58f, .54f, .46f),
        StoneWall = Color.FromSrgb(.56f, .55f, .52f),
        GatePier = Color.FromSrgb(.47f, .46f, .44f),
        InnerWall = Color.FromSrgb(.52f, .51f, .48f),
        WatchBlue = Color.FromSrgb(.18f, .28f, .48f),
        WatchGold = Color.FromSrgb(.82f, .68f, .26f),
        HostileRed = Color.FromSrgb(.84f, .20f, .18f),
        SignTimber = Color.FromSrgb(.46f, .32f, .18f),
        TorchFlame = Color.FromSrgb(1.0f, .82f, .42f);

    internal static readonly Box[] StaticBoxes =
    [
        // Ground & cobbled approach road
        new(new(0f, -0.25f, -2f), new(24f, 0.5f, 32f), GroundColor),
        new(new(0f, 0.005f, 6.5f), new(4.2f, 0.01f, 14f), RoadColor),
        new(new(0f, 0.005f, -3.5f), new(4.2f, 0.01f, 6.5f), RoadColor),

        // Outer perimeter walls
        new(new(West - 0.25f, WallHeight / 2f, -2f), new(0.5f, WallHeight, 32.5f), StoneWall),
        new(new(East + 0.25f, WallHeight / 2f, -2f), new(0.5f, WallHeight, 32.5f), StoneWall),
        new(new(0f, WallHeight / 2f, South + 0.25f), new(24.5f, WallHeight, 0.5f), StoneWall),
        new(new(0f, WallHeight / 2f, North - 0.25f), new(24.5f, WallHeight, 0.5f), StoneWall),

        // Outer gateway wall at Z = 0 (open arch X = -2.2..2.2)
        new(new(-7.1f, WallHeight / 2f, 0f), new(9.8f, WallHeight, 0.7f), StoneWall),
        new(new(7.1f, WallHeight / 2f, 0f), new(9.8f, WallHeight, 0.7f), StoneWall),
        new(new(0f, 3.65f, 0f), new(5.4f, 1.1f, 0.9f), GatePier),
        // Gate flanking stone piers
        new(new(-2.45f, 2.0f, 0f), new(0.75f, 4.0f, 1.0f), GatePier),
        new(new(2.45f, 2.0f, 0f), new(0.75f, 4.0f, 1.0f), GatePier),
        // Watch heraldry banners on the piers
        new(new(-2.45f, 2.6f, 0.56f), new(0.45f, 1.1f, 0.06f), WatchBlue),
        new(new(2.45f, 2.6f, 0.56f), new(0.45f, 1.1f, 0.06f), WatchBlue),
        new(new(-2.45f, 2.75f, 0.60f), new(0.24f, 0.24f, 0.04f), WatchGold),
        new(new(2.45f, 2.75f, 0.60f), new(0.24f, 0.24f, 0.04f), WatchGold),

        // Corner alcove walls hiding the uniform chest out of plain sight of the outer guards
        // Front screen wall along Z = 5.2 (X = -12..-4.2) and return wall along X = -4.2 (Z = 5.2..9.4)
        new(new(-8.1f, 1.6f, 5.2f), new(7.8f, 3.2f, 0.55f), StoneWall),
        new(new(-4.2f, 1.6f, 7.3f), new(0.55f, 3.2f, 4.4f), StoneWall),
        // Warm wooden post at the corner entrance so the alcove is easy to spot from spawn
        new(new(-4.2f, 1.1f, 9.75f), new(0.22f, 2.2f, 0.22f), SignTimber),
        new(new(-4.2f, 2.25f, 9.75f), new(0.26f, 0.26f, 0.26f), TorchFlame) { Shines = true },
        // Timber supply bench holding the Watch uniform chest at eye/chest reach behind the corner wall
        new(new(-9.2f, 0.48f, 6.6f), new(1.5f, 0.96f, 0.9f), SignTimber),

        // Inner dividing wall at Z = -7.0 (X = -12..4.5, east opening X = 4.5..12) hiding guard-3 from the outer gate
        new(new(-3.75f, WallHeight / 2f, -7.0f), new(16.5f, WallHeight, 0.7f), InnerWall),
        new(new(4.65f, 2.0f, -7.0f), new(0.65f, 4.0f, 0.9f), GatePier),
    ];
}
