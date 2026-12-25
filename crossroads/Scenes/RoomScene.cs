using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Scenes;

/// <summary>One room to stand in: a floor and four walls under a lamp.</summary>
internal sealed class RoomScene : IScene
{
    /// <summary>The inside of the room, in metres: X and Z run this far either way from its middle.</summary>
    internal const float HalfSize = 6;
    private const float WallHeight = 3.5f, Thickness = .5f;

    /// <summary>Where a player's feet start, facing the far wall (-Z).</summary>
    internal static readonly Vector3 SpawnFeet = new(0, 0, HalfSize - 2);

    private static readonly Color Floor = new(.34f, .30f, .25f, 1), Wall = new(.55f, .56f, .52f, 1), Post = new(.30f, .42f, .46f, 1);

    private static readonly Box[] Boxes =
    [
        new(new(0, -Thickness / 2, 0), new(2 * (HalfSize + Thickness), Thickness, 2 * (HalfSize + Thickness)), Floor),
        new(new(-HalfSize - Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(HalfSize + Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(0, WallHeight / 2, -HalfSize - Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        new(new(0, WallHeight / 2, HalfSize + Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        // A post off to one side, so moving and turning can be seen.
        new(new(-2.5f, .75f, -2), new(.6f, 1.5f, .6f), Post),
    ];

    private readonly BoxWorld world;
    private WalkGrid? grid;

    internal RoomScene(IEngineContext engine)
    {
        world = new BoxWorld(engine, Boxes, new Vector3(0, WallHeight - .5f, 0));
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
    }

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid ??= world.Ways(new(-HalfSize, -1, -HalfSize), new(HalfSize, 3, HalfSize));
    public Vector3 PlayerFeet => SpawnFeet;
    public string Notice(Func<InputAction, string, string> key) => "";
    public float PlayerYawDegrees => 0;
    public string Place => Keys.Room;
    public void Step(float seconds, Vector3 playerFeet) { }
    public void Publish() => world.Publish();
    public JsonObject? Observe() => null;
    public void About(List<Thing> things) => things.Add(new Thing("post", ThingKind.Something, new(-2.5f, 0, -2), new(.45f, 1.5f)));
    public void Dispose() => world.Dispose();
}
