using System.Numerics;
using Crossroads.Cubes;
using Crossroads.Player;
using Rusty.Engine;
using RustyWorlds.Handling;
using RustyWorlds.Presentation;
using RustyWorlds.Walking;

namespace Crossroads.Scenes;

/// <summary>A box in a scene: its middle, its size in metres and its colour.</summary>
internal readonly record struct Box(Vector3 Centre, Vector3 Size, Color Color)
{
    /// <summary>Whether it is as bright as its colour by itself, like a lamp. It lights nothing round it.</summary>
    internal bool Shines { get; init; }

    /// <summary>Whether models take its place while small cubes are drawn (<see cref="CubeScene"/>). It is as solid as ever then.</summary>
    internal bool HasModel { get; init; }

    /// <summary>Whether it is only there to be stood on or run into, and is never drawn. This is for still boxes.</summary>
    internal bool IsHidden { get; init; }

    /// <summary>How far a still box is turned about the up axis, in radians against the clock as seen from above.</summary>
    internal float Turned { get; init; }

    /// <summary>The same about its own middle, for something that is used. Without a way it faces, it is used from all sides, and without a reach as far off as a hand goes.</summary>
    internal Shape Shape(Vector3 facing = default, float? reach = null) => new(new Extent(-Size / 2, Size / 2)) { Facing = facing, Reach = reach };
}

/// <summary>
/// What scenes are built from: still boxes, solid and drawn, under a lamp and a faint sky, under the sun or under a whole
/// <see cref="DaySky"/>, and boxes that are only drawn, which a scene gives again each time it publishes (a door, a walker).
/// </summary>
internal sealed class BoxWorld : IDisposable
{
    private const ulong CubeAsset = 1, FirstDrawnId = 1_000_000;

    /// <summary>The most columns a grid may have: a village in cells of a quarter of a metre.</summary>
    private const uint MostCells = 1 << 18;

    private readonly IEngineContext engine;
    // Everything the scene made, let go in the opposite order.
    private readonly Stack<IDisposable> owned = [];
    private readonly Dictionary<(Color, bool Shines), Appearance> colors = [];
    private readonly List<AppearanceFact> drawn = [];
    // The still boxes. They are the first that are drawn, in the same order.
    private readonly List<StaticMeshInstance> solid = [];
    private readonly HashSet<ulong> hasModel = [];
    // What hangs on somebody's hand in this picture, and what hung there in the last one.
    private AppearanceFact[] heldFacts = new AppearanceFact[16];
    private MeshJointAttachment[] heldBy = new MeshJointAttachment[16];
    private int held;
    private Dictionary<ulong, (ulong By, string Joint, Transform At)> hangs = [], hung = [];
    private readonly CubeScene? cubes;
    private readonly (Light Light, ulong Id)? sun;
    private MeshResource? shape;
    private ulong lastId;
    private bool inCubes, shadows;

    private static long lights, worlds;
    private readonly ulong firstLook = (ulong)Interlocked.Increment(ref worlds) << 32;

    /// <summary>A number that no light has had yet, for while a scene is made the one before it still has its own.</summary>
    internal static ulong NextLight() => (ulong)Interlocked.Increment(ref lights);

    internal BoxWorld(IEngineContext engine, ReadOnlySpan<Box> boxes, Vector3? lamp = null, DaySky? sky = null, bool dark = false, CubeScene? cubes = null, double voxelSize = 1)
    {
        (this.engine, this.cubes) = (engine, cubes);
        Session = Own(engine.Spatial.CreateSession(new SpatialSessionConfig(voxelSize, 16, VoxelSurfaceMode.GreedyCubes)));
        Add(boxes);
        if (cubes is not null) Own(cubes);
        if (sky is not null)
        {
            Own(sky);
            return;
        }
        // The scene has lights of its own.
        if (dark) return;
        ulong id = NextLight();
        Light light = Own(engine.Graphics.CreateLight(new LightRequest(id, false, 0, lamp is Vector3 at
            ? new LightDescriptor(LightKind.Point, new Vector3(1, .84f, .62f), 14, true, at, Vector3.Zero, true, 14, 2, 0, 0, LightShadowIntent.Disabled) : Sun(false))));
        if (lamp is null) sun = (light, id);
        Own(engine.Graphics.CreateLight(new LightRequest(NextLight(), false, 0,
            LightDescriptor.Hemisphere(new Vector3(.62f, .72f, .85f), new Vector3(.28f, .25f, .22f), lamp is null ? 1.4f : .7f))));
    }

    /// <summary>With shadows it draws them as far as a street is long.</summary>
    private static LightDescriptor Sun(bool shadows) => new(LightKind.Directional, new Vector3(1, .95f, .85f), 2.2f, true, Vector3.Zero, Vector3.Normalize(new Vector3(-.5f, -1, -.35f)), shadows, shadows ? 40 : 0, 0, 0, 0,
        shadows ? LightShadowIntent.Requested : LightShadowIntent.Disabled);

    internal SpatialSession Session { get; }

    /// <summary>
    /// Adds still boxes, each this much further on, and says what takes them away again: a piece of ground that is loaded while the
    /// scene goes on. What is there already stays.
    /// </summary>
    internal IDisposable Add(ReadOnlySpan<Box> boxes, Vector3 at = default)
    {
        bool first = shape is null;
        ulong from = lastId + 1;
        foreach (Box box in boxes)
        {
            if (!colors.TryGetValue((box.Color, box.Shines), out Appearance? appearance)) (shape, appearance) = Cube(box.Color, box.Shines);
            Transform pose = new(box.Centre + at, box.Turned == 0 ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, box.Turned), box.Size);
            drawn.Insert(solid.Count, new AppearanceFact(++lastId, false, 0, pose, appearance, !box.IsHidden, RenderLayer.Scene));
            solid.Add(new StaticMeshInstance(lastId, CubeAsset, pose));
            if (box.HasModel) hasModel.Add(lastId);
        }
        if (first) Collide();
        else engine.Spatial.ApplyCollisionResidency(new CollisionResidencyRequest(Session, default, default, default, solid[^boxes.Length..].ToArray(), default, default));
        return new Piece(this, from, lastId);
    }

    private sealed class Piece(BoxWorld world, ulong from, ulong to) : IDisposable
    {
        public void Dispose() => world.Remove(from, to);
    }

    private void Remove(ulong from, ulong to)
    {
        int at = solid.FindIndex(one => one.Id == from), many = (int)(to - from) + 1;
        if (at < 0) return;
        ulong[] gone = [.. solid[at..(at + many)].Select(one => one.Id)];
        solid.RemoveRange(at, many);
        drawn.RemoveRange(at, many);
        engine.Spatial.ApplyCollisionResidency(new CollisionResidencyRequest(Session, default, default, default, default, default, gone));
    }

    /// <summary>A grid of where the player can walk between two corners, for a scene in which nobody else walks.</summary>
    internal WalkGrid Ways(Vector3 min, Vector3 max)
    {
        WalkGrid grid = WaysOf(1, null);
        grid.Derive(min, max);
        return grid;
    }

    /// <summary>One such grid for each piece of ground, by a number of its own. It knows no way until it is derived, and none through a door that is shut.</summary>
    internal WalkGrid WaysOf(ulong id, ShutDoors? doors) => WaysOf(id, .25f, doors is null ? [] : [doors]);

    /// <summary>The same with cells of another size, in metres, and with whatever else closes the way. Large cells are for open ground.</summary>
    internal WalkGrid WaysOf(ulong id, float cell, params IGridCells[] parts) => WaysOf(id, cell, engine.Spatial.DefaultCollisionNavigationConfig().SupportsPerColumn, parts);

    /// <summary>The same where up to so many boxes lie above each other. It counts from the top, and knows no floor that lies further down.</summary>
    internal WalkGrid WaysOf(ulong id, float cell, uint above, IGridCells[] parts)
    {
        PlayerTuning body = new();
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        // Between two stairs a walker is up to a stair's height off either, and on a slope as far as the cell is wide.
        float snap = MathF.Max(standard.Surface.MaximumStepHeight, cell);
        return new WalkGrid(engine.Spatial, Session, engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = id,
            CellSize = cell,
            MaximumCells = MostCells,
            SupportsPerColumn = above,
            SnapAbove = snap,
            SnapBelow = snap,
            Character = standard with { Shape = standard.Shape with { StandingHeight = body.Height, Radius = body.Radius } },
        }, parts);
    }

    /// <summary>
    /// Moves every still box this far, as when the world's origin moves the other way. The scene moves the rest. The lamp
    /// stays, so it is for a test, not for the eye.
    /// </summary>
    internal void MoveOrigin(Vector3 by)
    {
        Follow(by);
        Collide();
    }

    /// <summary>The Engine has moved the session's origin, and what is solid with it. This is for what it was only given to draw. The lamp stays here too.</summary>
    internal void Follow(Vector3 by)
    {
        for (int i = 0; i < solid.Count; i++)
        {
            Transform pose = solid[i].Transform with { Translation = solid[i].Transform.Translation + by };
            (solid[i], drawn[i]) = (solid[i] with { Transform = pose }, drawn[i] with { Transform = pose });
        }
    }

    /// <summary>Draws a box that isn't solid this time only. Its turn about the up axis is in radians.</summary>
    internal void Draw(ulong id, Box box, float yaw = 0) => Draw(id, box, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw));

    /// <summary>The same turned any way, for a limb or a weapon. On the layer for what is in the player's hands it is placed as seen from their eyes.</summary>
    internal void Draw(ulong id, Box box, Quaternion turn, RenderLayer layer = RenderLayer.Scene)
    {
        if (!colors.TryGetValue((box.Color, box.Shines), out Appearance? appearance)) (_, appearance) = Cube(box.Color, box.Shines);
        Transform pose = new(box.Centre, turn, box.Size);
        drawn.Add(new AppearanceFact(FirstDrawnId + id, false, 0, pose, appearance, true, layer));
    }

    /// <summary>Draws something else than a box this time only, such as a body or a held weapon.</summary>
    internal void Draw(ulong id, Appearance look, in Transform at, RenderLayer layer = RenderLayer.Scene) => drawn.Add(new AppearanceFact(IdOf(id), false, 0, at, look, true, layer));

    /// <summary>Draws an already-built fact this time only, such as first-person arms whose own object id and viewmodel transform are fixed.</summary>
    internal void Draw(in AppearanceFact fact) => drawn.Add(fact);

    /// <summary>Draws a box this time only that hangs on a joint of a body, such as a tool in a hand. It goes wherever the joint goes.</summary>
    /// <param name="by">The number under which the scene draws the body.</param>
    /// <param name="box">As the joint has it.</param>
    internal void Hang(ulong id, ulong by, string joint, Box box, Quaternion turn, RenderLayer layer = RenderLayer.Scene)
    {
        if (!colors.TryGetValue((box.Color, box.Shines), out Appearance? appearance)) (_, appearance) = Cube(box.Color, box.Shines);
        Transform at = new(box.Centre, turn, box.Size);
        Hang(id, by, joint, appearance, in at, layer);
    }

    /// <summary>Draws an appearance this time only that hangs on a joint of a body, such as a weapon on <c>weapon_r</c>.</summary>
    /// <param name="by">The number under which the scene draws the body.</param>
    /// <param name="at">Local transform on the joint.</param>
    internal void Hang(ulong id, ulong by, string joint, Appearance look, in Transform at, RenderLayer layer = RenderLayer.Scene)
    {
        AppearanceFact fact = new(FirstDrawnId + id, true, IdOf(by), at, look, true, layer);
        Hang(id, by, new PropAttachment(fact, new MeshJointAttachment(FirstDrawnId + id, joint)));
    }

    /// <summary>Draws a <see cref="PropAttachment"/> produced by <see cref="HeldProp"/> with zero heap allocations in steady state.</summary>
    internal void Hang(ulong id, ulong by, in PropAttachment attachment)
    {
        drawn.Add(attachment.Fact);
        string joint = attachment.JointAttachment.Joint;
        hangs[id] = (by, joint, attachment.Fact.Transform);
        if (hung.TryGetValue(id, out var was) && was.By == by && was.Joint == joint) return;
        if (held == heldBy.Length)
        {
            Array.Resize(ref heldFacts, held * 2);
            Array.Resize(ref heldBy, held * 2);
        }
        (heldFacts[held], heldBy[held++]) = (attachment.Fact, attachment.JointAttachment);
    }

    /// <summary>On which body and which joint of it something hangs in the last picture, and where it is as the joint has it. Null when it hangs on nobody.</summary>
    internal (ulong By, string Joint, Transform At)? HangsOn(ulong id) => hung.TryGetValue(id, out var on) ? on : null;

    /// <summary>
    /// The number by which the Engine knows a look that a scene draws under a number of its own. No other scene has the same, for while one is
    /// made the one before it still has its bodies, and only one thing can move each number.
    /// </summary>
    internal ulong IdOf(ulong id) => firstLook + id;

    /// <summary>The snapshot facts that were just published (valid during <see cref="Published"/>).</summary>
    internal ReadOnlySpan<AppearanceFact> Snapshot => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(drawn);

    /// <summary>The object id under which a box or appearance hung via <see cref="Hang"/> is published.</summary>
    internal static ulong HungIdOf(ulong id) => FirstDrawnId + id;

    /// <summary>Everything that is drawn is on the picture now. Only what is there can be animated.</summary>
    internal event Action? Published;

    /// <summary>Shows a model of small cubes this time only (<see cref="CubeScene.Show"/>). False while boxes are drawn, and then it is for the scene to draw one.</summary>
    internal bool Show(string model, Vector3 foot, float yaw = 0, params ReadOnlySpan<Turn> turned) => cubes?.Show(model, foot, yaw, turned) == true;

    internal void Publish()
    {
        if (cubes is not null)
        {
            if (cubes.IsOn != inCubes)
            {
                inCubes = !inCubes;
                for (int i = 0; i < solid.Count; i++) if (hasModel.Contains(solid[i].Id)) drawn[i] = drawn[i] with { Visible = !inCubes };
            }
            if (sun is var (light, id) && cubes.Chosen.Shadows != shadows) engine.Graphics.UpdateLight(new(light, new LightRequest(id, false, 0, Sun(shadows = cubes.Chosen.Shadows))));
            cubes.Publish(drawn);
        }
        engine.Graphics.PublishSnapshot(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(drawn));
        // The Engine is told of the joint once, and keeps it for as long as the thing is on every picture and on the same joint.
        if (held > 0) engine.Graphics.PublishChanges(new(heldFacts.AsMemory(0, held), ReadOnlyMemory<ulong>.Empty, heldBy.AsMemory(0, held)));
        held = 0;
        (hung, hangs) = (hangs, hung);
        hangs.Clear();
        Published?.Invoke();
        drawn.RemoveRange(solid.Count, drawn.Count - solid.Count);
    }

    public void Dispose()
    {
        engine.Graphics.PublishSnapshot([]);
        while (owned.TryPop(out IDisposable? resource)) resource.Dispose();
    }

    /// <summary>Makes the still boxes what the session's bodies collide with.</summary>
    private void Collide()
    {
        if (shape is null) return;
        engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(Session,
            new[] { new StaticMeshAsset(CubeAsset, new MeshResourceReference(shape), 0, 0, 0, 0) },
            ReadOnlyMemory<Vector3>.Empty, ReadOnlyMemory<Triangle>.Empty, solid.ToArray()));
    }

    /// <summary>Notes something that belongs to what is drawn here, and is let go together with it.</summary>
    internal T Own<T>(T resource) where T : IDisposable
    {
        owned.Push(resource);
        return resource;
    }

    /// <summary>A cube one metre on a side, each face with its own corners so its edges stay sharp under the lamp.</summary>
    private (MeshResource Mesh, Appearance Appearance) Cube(Color color, bool shines)
    {
        Material material = Own(engine.Graphics.CreateMaterial(new MaterialRequest(color, default, .85f, new Color(1, 1, 1, 1), new(color.R, color.G, color.B), shines ? 1 : 0, false)));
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
        Appearance appearance = Own(engine.Graphics.CreateMeshAppearance(mesh));
        colors.Add((color, shines), appearance);
        return (mesh, appearance);
    }
}
