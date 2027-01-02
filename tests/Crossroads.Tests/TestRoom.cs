using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace Crossroads.Tests;

/// <summary>Minimal bare room test fixture for low-level <see cref="Crossroads.Player.PlayerBody"/> physics and recovery unit tests.</summary>
internal sealed class TestRoom : IDisposable
{
    internal const float HalfSize = 6;
    private const float WallHeight = 3.5f, Thickness = .5f;
    internal static readonly Vector3 SpawnFeet = new(0, 0, HalfSize - 2);

    private static readonly Color Floor = new(.34f, .30f, .25f, 1), Wall = new(.55f, .56f, .52f, 1), Post = new(.30f, .42f, .46f, 1);

    private static readonly Box[] Boxes =
    [
        new(new(0, -Thickness / 2, 0), new(2 * (HalfSize + Thickness), Thickness, 2 * (HalfSize + Thickness)), Floor),
        new(new(-HalfSize - Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(HalfSize + Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(0, WallHeight / 2, -HalfSize - Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        new(new(0, WallHeight / 2, HalfSize + Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        new(new(-2.5f, .75f, -2), new(.6f, 1.5f, .6f), Post),
    ];

    private readonly BoxWorld world;

    internal TestRoom(IEngineContext engine)
    {
        world = new BoxWorld(engine, Boxes, new Vector3(0, WallHeight - .5f, 0));
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
    }

    internal SpatialSession Session => world.Session;
    internal WalkGround Ground { get; }

    public void Dispose() => world.Dispose();
}
