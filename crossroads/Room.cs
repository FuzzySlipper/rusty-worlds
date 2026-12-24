using System.Numerics;
using Rusty.Engine;

namespace Crossroads;

/// <summary>One room to stand in: a floor and four walls, solid and drawn, under a lamp and a faint sky.</summary>
internal sealed class Room : IDisposable
{
    /// <summary>The inside of the room, in metres: X and Z run this far either way from its middle.</summary>
    internal const float HalfSize = 6;
    private const float WallHeight = 3.5f, Thickness = .5f;
    private const ulong LampId = 1, SkyId = 2, CubeAsset = 1;

    /// <summary>Where a player's feet start, facing the far wall (-Z).</summary>
    internal static readonly Vector3 SpawnFeet = new(0, 0, HalfSize - 2);

    private static readonly Color Floor = new(.34f, .30f, .25f, 1), Wall = new(.55f, .56f, .52f, 1), Post = new(.30f, .42f, .46f, 1);

    private static readonly (Vector3 Centre, Vector3 Size, Color Color)[] Boxes =
    [
        (new(0, -Thickness / 2, 0), new(2 * (HalfSize + Thickness), Thickness, 2 * (HalfSize + Thickness)), Floor),
        (new(-HalfSize - Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        (new(HalfSize + Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        (new(0, WallHeight / 2, -HalfSize - Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        (new(0, WallHeight / 2, HalfSize + Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        // A post off to one side, so moving and turning can be seen.
        (new(-2.5f, .75f, -2), new(.6f, 1.5f, .6f), Post),
    ];

    private readonly IEngineContext engine;
    // Everything the room made, let go in the opposite order.
    private readonly Stack<IDisposable> owned = [];
    private readonly AppearanceFact[] drawn;

    internal Room(IEngineContext engine)
    {
        this.engine = engine;
        Session = Own(engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes)));
        Dictionary<Color, (MeshResource Mesh, Appearance Appearance)> cubes = [];
        StaticMeshInstance[] solid = new StaticMeshInstance[Boxes.Length];
        drawn = new AppearanceFact[Boxes.Length];
        for (int i = 0; i < Boxes.Length; i++)
        {
            (Vector3 centre, Vector3 size, Color color) = Boxes[i];
            if (!cubes.TryGetValue(color, out var cube)) cubes.Add(color, cube = Cube(color));
            ulong id = (ulong)i + 1;
            Transform pose = new(centre, Quaternion.Identity, size);
            drawn[i] = new AppearanceFact(id, false, 0, pose, cube.Appearance, true, RenderLayer.Scene);
            solid[i] = new StaticMeshInstance(id, CubeAsset, pose);
        }
        engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(Session,
            new[] { new StaticMeshAsset(CubeAsset, new MeshResourceReference(cubes[Floor].Mesh), 0, 0, 0, 0) },
            ReadOnlyMemory<Vector3>.Empty, ReadOnlyMemory<Triangle>.Empty, solid));
        Own(engine.Graphics.CreateLight(new LightRequest(LampId, false, 0, new LightDescriptor(LightKind.Point,
            new Vector3(1, .84f, .62f), 14, true, new Vector3(0, WallHeight - .5f, 0), Vector3.Zero, true, 14, 2, 0, 0, LightShadowIntent.Disabled))));
        Own(engine.Graphics.CreateLight(new LightRequest(SkyId, false, 0,
            LightDescriptor.Hemisphere(new Vector3(.62f, .72f, .85f), new Vector3(.28f, .25f, .22f), .7f))));
    }

    internal SpatialSession Session { get; }

    internal void Publish() => engine.Graphics.PublishSnapshot(drawn);

    public void Dispose()
    {
        engine.Graphics.PublishSnapshot([]);
        while (owned.TryPop(out IDisposable? resource)) resource.Dispose();
    }

    private T Own<T>(T resource) where T : IDisposable
    {
        owned.Push(resource);
        return resource;
    }

    /// <summary>A cube one metre on a side, each face with its own corners so its edges stay sharp under the lamp.</summary>
    private (MeshResource Mesh, Appearance Appearance) Cube(Color color)
    {
        Material material = Own(engine.Graphics.CreateMaterial(new MaterialRequest(color, default, .85f, new Color(1, 1, 1, 1), Vector3.Zero, 0, false)));
        List<Vector3> corners = [], normals = [];
        List<uint> indices = [];
        foreach (Vector3 normal in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            Vector3 side = new(normal.Y, normal.Z, normal.X), up = Vector3.Cross(normal, side);
            uint first = (uint)corners.Count;
            corners.AddRange([(normal - side - up) / 2, (normal + side - up) / 2, (normal + side + up) / 2, (normal - side + up) / 2]);
            normals.AddRange([normal, normal, normal, normal]);
            indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        MeshResource mesh = Own(engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(corners.ToArray(), normals.ToArray(),
            ReadOnlyMemory<Vector2>.Empty, indices.ToArray(), new[] { new MeshGroup(0, 0, (uint)indices.Count) },
            new[] { new MeshMaterialBinding(0, material) })));
        return (mesh, Own(engine.Graphics.CreateMeshAppearance(mesh)));
    }
}
