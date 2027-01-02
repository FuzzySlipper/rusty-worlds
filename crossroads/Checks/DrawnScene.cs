using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Checks;

/// <summary>What of the scene is wrong on purpose, so that the check can show that it would notice.</summary>
internal enum Wrong { Nothing, Swapped, Flipped, Mirrored, Dull, Undimmed }

/// <summary>
/// Not to be played: a few plain things of which <c>scripts/drawn.py</c> takes pictures, to see that nothing is drawn the wrong way round. The left
/// half of the picture is seen in perspective and the right half without it (orthographic), and both show the same.
/// <para>Where to look in the picture for each thing, the scene says itself. What has to be seen there, only the script knows.</para>
/// </summary>
internal sealed class DrawnScene : IScene
{
    /// <summary>The scene by the names under which the script starts it: with the lamp lit and in the dark, and either of them with one thing wrong.</summary>
    internal static readonly (string Name, string Says, Func<Making, IScene> Make)[] All =
    [
        ("drawn", "For scripts/drawn.py: plain things of which it takes a picture.", making => new DrawnScene(making, lit: true, Wrong.Nothing)),
        ("drawn-dark", "The same in the dark.", making => new DrawnScene(making, lit: false, Wrong.Nothing)),
        ("drawn-swapped", "The same with the near thing behind the far one.", making => new DrawnScene(making, lit: true, Wrong.Swapped)),
        ("drawn-flipped", "The same with a shader that looks the wrong way.", making => new DrawnScene(making, lit: true, Wrong.Flipped)),
        ("drawn-mirrored", "The same with a mirrored picture.", making => new DrawnScene(making, lit: true, Wrong.Mirrored)),
        ("drawn-dull", "In the dark, with a glowing thing that doesn't glow.", making => new DrawnScene(making, lit: false, Wrong.Dull)),
        ("drawn-undimmed", "In the dark, with the lamp still lit.", making => new DrawnScene(making, lit: false, Wrong.Undimmed)),
    ];

    private const ulong TurnedId = 1, BoardId = 2;

    // From here both views look along -Z.
    private static readonly CameraPose Eye = new(new Vector3(0, 1.5f, 6), 0, 0);
    private static readonly Vector3 Turned = new(1.4f, 2.5f, 0), Board = new(-1.3f, .6f, 0), Glowing = new(.6f, .6f, 0), Lit = new(1.9f, .6f, 0);
    private static readonly Quaternion Turn = Quaternion.CreateFromYawPitchRoll(.6f, -.6f, 0);
    private const float Quarter = .4f, InFront = 1, Behind = -1;

    private readonly IEngineContext engine;
    private readonly Making making;
    private readonly BoxWorld world;
    private readonly Stack<IDisposable> owned = [];
    private readonly Appearance turned, board;
    private readonly (string Name, CameraDescriptor Looks, Camera Camera)[] views;
    private readonly (string Name, Vector3 At)[] points;
    private WalkGrid? grid;

    private DrawnScene(Making making, bool lit, Wrong wrong)
    {
        (this.making, engine) = (making, making.Engine);
        (float near, float far) = wrong == Wrong.Swapped ? (Behind, InFront) : (InFront, Behind);
        Box nearer = new(new(-1, 2.3f, near), new(.6f, .6f, .2f), new(.02f, .05f, .9f, 1)) { Shines = true };
        Box farther = new(new(-1.4f, 2.4f, far), new(1.6f, 1.2f, .2f), new(.9f, .02f, .02f, 1)) { Shines = true };
        Color pale = new(.7f, .7f, .7f, 1);
        world = making.World(
        [
            // Only to stand on.
            new(new(0, -.5f, 0), new(20, 1, 20), pale) { IsHidden = true },
            nearer, farther,
            new(Glowing, new(.7f), pale) { Shines = wrong != Wrong.Dull },
            new(Lit, new(.7f), pale),
        ], dark: true);
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));

        if (lit || wrong == Wrong.Undimmed)
            Own(engine.Graphics.CreateLight(new LightRequest(BoxWorld.NextLight(), false, 0,
                new LightDescriptor(LightKind.Point, Vector3.One, 40, true, Eye.Position, Vector3.Zero, true, 20, 2, 0, 0, LightShadowIntent.Disabled))));

        Color white = new(1, 1, 1, 1);
        RenderResource shader = Own(engine.Graphics.OpenResource(new RenderResourceRequest("checks/front.wgsl")).Handle);
        RenderResource quarters = Own(engine.Graphics.OpenResource(new RenderResourceRequest("checks/quarters.png", TextureFilter.Nearest, TextureWrap.Clamp)).Handle);
        turned = Look(new MaterialRequest(white, default, 1, white, Vector3.Zero, 0, false) with { Shader = new MaterialShader(shader, new Vector4(Turned, wrong == Wrong.Flipped ? -1 : 1)) }, Sides.All, false);
        board = Look(new MaterialRequest(white, new(quarters), .85f, white, Vector3.Zero, 0, false), Sides.Front, wrong == Wrong.Mirrored);

        views = [View("perspective", new(CameraProjectionKind.Perspective, 50, 0, .1, 50), CameraViewports.LeftHalf), View("orthographic", new(CameraProjectionKind.Orthographic, 0, 5.6, .1, 50), CameraViewports.RightHalf)];
        points =
        [
            ("near", nearer.Centre + new Vector3(0, 0, .1f)), ("far", farther.Centre + new Vector3(-.65f, 0, .1f)),
            // On three sides of a cube of which a corner points this way.
            ("turned side", OnTurned(Vector3.UnitZ)), ("turned bottom", OnTurned(-Vector3.UnitY)), ("turned flank", OnTurned(-Vector3.UnitX)),
            ("upper left", Board + new Vector3(-Quarter, Quarter, 0)), ("upper right", Board + new Vector3(Quarter, Quarter, 0)),
            ("lower left", Board + new Vector3(-Quarter, -Quarter, 0)), ("lower right", Board + new Vector3(Quarter, -Quarter, 0)),
            ("glowing", Glowing + new Vector3(0, 0, .35f)), ("lit", Lit + new Vector3(0, 0, .35f)),
        ];

        static Vector3 OnTurned(Vector3 side) => Turned + Vector3.Transform(side / 2, Turn);
    }

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid ??= world.Ways(new(-2, -1, -2), new(2, 3, 2));
    public Vector3 PlayerFeet => Vector3.Zero;
    public float PlayerYawDegrees => 0;
    public string Place => Keys.WaterPlace;
    public string Notice(Func<InputAction, string, string> key) => "";
    public void About(List<Thing> things) { }
    public void Step(float seconds, Vector3 playerFeet) { }

    public void Publish()
    {
        world.Draw(TurnedId, turned, new Transform(Turned, Turn, Vector3.One));
        world.Draw(BoardId, board, new Transform(Board, Quaternion.Identity, new Vector3(4 * Quarter)));
        world.Publish();
    }

    /// <summary>Looks at it with its own two views in place of the player's eyes.</summary>
    public void IsSeen(bool seen) => engine.CameraView.SetCameraComposition(seen
        ? new CameraCompositionRequest(views.Select((view, i) => new CameraCompositionView(view.Camera, default, view.Looks.Viewport, (ulong)i)).ToArray(), default)
        : default);

    /// <summary>Where each thing is in the picture of each view, in shares of the whole picture from its upper left corner. The picture is twice as wide as it is high.</summary>
    public JsonObject? Observe() => new(views.Select(view => KeyValuePair.Create(view.Name, (JsonNode?)new JsonObject(points.Select(point =>
    {
        Vector2 at = CameraQueries.Project(view.Looks, 1, point.At).NormalizedPoint;
        CameraViewport of = view.Looks.Viewport;
        return KeyValuePair.Create(point.Name, (JsonNode?)new JsonArray(of.X + at.X * of.Width, 1 - (of.Y + at.Y * of.Height)));
    })))));

    public void Dispose()
    {
        world.Dispose();
        while (owned.TryPop(out IDisposable? thing)) thing.Dispose();
    }

    private (string, CameraDescriptor, Camera) View(string name, CameraProjection projection, CameraViewport on)
    {
        CameraDescriptor looks = new(Eye, CameraBasisMode.Derived, default, projection, on);
        return (name, looks, Own(engine.CameraView.CreateCamera(looks)));
    }

    private enum Sides { Front, All }

    /// <summary>A cube one metre on a side, or a board of that size that faces +Z, each side with the whole picture on it.</summary>
    private Appearance Look(MaterialRequest request, Sides sides, bool mirrored)
    {
        Material material = Own(engine.Graphics.CreateMaterial(request));
        List<Vector3> corners = [], normals = [];
        List<Vector2> spots = [];
        List<uint> indices = [];
        foreach ((Vector3 normal, Vector3 right) in sides == Sides.Front ? [(Vector3.UnitZ, Vector3.UnitX)] : ((Vector3, Vector3)[])
            [(Vector3.UnitZ, Vector3.UnitX), (-Vector3.UnitZ, -Vector3.UnitX), (Vector3.UnitX, -Vector3.UnitZ), (-Vector3.UnitX, Vector3.UnitZ), (Vector3.UnitY, Vector3.UnitX), (-Vector3.UnitY, Vector3.UnitX)])
        {
            Vector3 up = Vector3.Cross(normal, right), at = sides == Sides.Front ? Vector3.Zero : normal / 2;
            uint first = (uint)corners.Count;
            (float left, float end) = mirrored ? (1, 0) : (0, 1);
            corners.AddRange([at + (-right - up) / 2, at + (right - up) / 2, at + (right + up) / 2, at + (up - right) / 2]);
            normals.AddRange([normal, normal, normal, normal]);
            // The first row of a picture is its uppermost.
            spots.AddRange([new(left, 1), new(end, 1), new(end, 0), new(left, 0)]);
            indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        MeshResource mesh = Own(engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(corners.ToArray(), normals.ToArray(), spots.ToArray(), indices.ToArray(),
            new[] { new MeshGroup(0, 0, (uint)indices.Count) }, new[] { new MeshMaterialBinding(0, material) })));
        return Own(engine.Graphics.CreateMeshAppearance(mesh));
    }

    private T Own<T>(T thing) where T : IDisposable
    {
        owned.Push(thing);
        return making.Own(thing);
    }
}
