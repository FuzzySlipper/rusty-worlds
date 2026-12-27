using System.Numerics;
using Rusty.Engine;

namespace Crossroads.Cubes;

/// <summary>One of the ways to draw models of small cubes. What stands for good is given once, and the rest anew each time the scene is drawn.</summary>
internal abstract class CubeWay : IDisposable
{
    /// <summary>Shows a model this time only.</summary>
    internal abstract void Show(CubeModel model, Vector3 foot, float yaw, ReadOnlySpan<Turn> turned);

    /// <summary>Everything has been shown. What the scene has to send to the Engine itself goes into the list.</summary>
    internal abstract void Publish(List<AppearanceFact> into);

    public abstract void Dispose();

    internal static float YawOf(int quarters) => quarters * MathF.PI / 2;
}

/// <summary>A mesh for each part of a model, drawn as often as it is there.</summary>
internal sealed class MeshWay : CubeWay
{
    private const ulong FirstStanding = 2_000_000, FirstShown = 3_000_000, EachModel = 10_000;

    private readonly IEngineContext engine;
    private readonly Surfaces surfaces;
    private readonly Stack<IDisposable> owned = [];
    private readonly Dictionary<CubeModel, Looks> looks = [];
    private readonly List<AppearanceFact> standing = [], shown = [];

    /// <summary>
    /// What a model's parts look like, and the numbers that the Engine knows those by which are shown this time. Every model has numbers of its own,
    /// so that a bag that is gone doesn't give its number to whatever is shown after it.
    /// </summary>
    private sealed class Looks(Appearance[] parts, ulong first)
    {
        internal readonly Appearance[] Parts = parts;
        internal readonly ulong First = first;
        internal ulong Next = first;
    }

    internal MeshWay(IEngineContext engine, Surfaces surfaces, IEnumerable<(CubeModel Model, Fixture At)> still, IEnumerable<CubeModel> others)
    {
        (this.engine, this.surfaces) = (engine, surfaces);
        foreach ((CubeModel model, Fixture at) in still)
        {
            ulong id = FirstStanding + (ulong)standing.Count;
            Add(standing, ref id, model, Look(model), at.Foot, YawOf(at.Quarters), default);
        }
        // Made now, and not in the moment in which one is seen for the first time.
        foreach (CubeModel model in others) Look(model);
    }

    internal override void Show(CubeModel model, Vector3 foot, float yaw, ReadOnlySpan<Turn> turned)
    {
        Looks look = Look(model);
        Add(shown, ref look.Next, model, look, foot, yaw, turned);
    }

    internal override void Publish(List<AppearanceFact> into)
    {
        into.AddRange(standing);
        into.AddRange(shown);
        shown.Clear();
        foreach (Looks look in looks.Values) look.Next = look.First;
    }

    private static void Add(List<AppearanceFact> to, ref ulong id, CubeModel model, Looks look, Vector3 foot, float yaw, ReadOnlySpan<Turn> turned)
    {
        for (int part = 0; part < look.Parts.Length; part++)
            to.Add(new AppearanceFact(id++, false, 0, model.PoseOf(part, foot, yaw, turned), look.Parts[part], true, RenderLayer.Scene));
    }

    private Looks Look(CubeModel model)
    {
        if (looks.TryGetValue(model, out Looks? look)) return look;
        Appearance[] parts = new Appearance[model.Parts.Length];
        for (int part = 0; part < parts.Length; part++)
        {
            MeshResource mesh = engine.Graphics.CreateCubeMesh(new CubeMeshRequest(model.Parts[part].Size, model.CellSize, default, model.Cells(part), surfaces.Bindings) with { CornerOcclusion = Surfaces.CornerShade, Relief = true });
            owned.Push(mesh);
            owned.Push(parts[part] = engine.Graphics.CreateMeshAppearance(mesh));
        }
        looks.Add(model, look = new(parts, FirstShown + (ulong)looks.Count * EachModel));
        return look;
    }

    public override void Dispose()
    {
        while (owned.TryPop(out IDisposable? one)) one.Dispose();
    }
}

/// <summary>
/// What stands for good as voxels, in one scene for each size of cube, which nothing collides with. A model comes to lie on the scene's grid, and so
/// up to half a cube beside where its box is. What moves is drawn as meshes.
/// </summary>
internal sealed class VoxelWay : CubeWay
{
    private const int Edge = 32;

    private readonly MeshWay moving;
    private readonly Stack<IDisposable> owned = [];

    internal VoxelWay(IEngineContext engine, Surfaces surfaces, IEnumerable<(CubeModel Model, Fixture At)> still, IEnumerable<CubeModel> others)
    {
        moving = new(engine, surfaces, [], others);
        foreach (var sameSize in still.GroupBy(one => one.Model.CellSize))
        {
            Dictionary<(int X, int Y, int Z), uint[]> chunks = [];
            foreach ((CubeModel model, Fixture at) in sameSize) Put(chunks, model, at);
            SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(sameSize.Key, Edge, VoxelSurfaceMode.GreedyCubes));
            owned.Push(session);
            engine.Voxel.ConfigureVertexOcclusion(new VoxelVertexOcclusionRequest(session, Surfaces.CornerShade));
            uint[] slots = new uint[chunks.Count * Edge * Edge * Edge];
            VoxelResidencyOperation[] admits = new VoxelResidencyOperation[chunks.Count];
            int count = 0;
            foreach (((int x, int y, int z), uint[] cells) in chunks)
            {
                cells.CopyTo(slots, count * cells.Length);
                admits[count] = new(VoxelResidencyOperationKind.Admit, new(x, y, z), (uint)(count * cells.Length), (uint)cells.Length);
                count++;
            }
            engine.Voxel.ApplyResidency(new VoxelResidencyTransaction(session, admits, slots));
            owned.Push(engine.VoxelScenePresentation.ProjectScene(new(session, surfaces.Bindings)));
        }
    }

    internal override void Show(CubeModel model, Vector3 foot, float yaw, ReadOnlySpan<Turn> turned) => moving.Show(model, foot, yaw, turned);
    internal override void Publish(List<AppearanceFact> into) => moving.Publish(into);

    private static void Put(Dictionary<(int, int, int), uint[]> chunks, CubeModel model, in Fixture at)
    {
        for (int part = 0; part < model.Parts.Length; part++)
        {
            VoxelBodyCell size = model.Parts[part].Size;
            uint[] cells = model.Cells(part);
            Transform pose = model.PoseOf(part, at.Foot, YawOf(at.Quarters), default);
            // To the grid: a corner of the part to the nearest corner of a voxel. A quarter turn leaves cubes in line with it.
            Vector3 corner = pose.Translation / model.CellSize;
            corner = new(MathF.Round(corner.X), MathF.Round(corner.Y), MathF.Round(corner.Z));
            int from = 0;
            for (int z = 0; z < size.Z; z++)
                for (int y = 0; y < size.Y; y++)
                    for (int x = 0; x < size.X; x++)
                    {
                        if (cells[from++] is not (> 0 and uint slot)) continue;
                        Vector3 middle = corner + Vector3.Transform(new Vector3(x + .5f, y + .5f, z + .5f), pose.Rotation);
                        (int X, int Y, int Z) voxel = ((int)MathF.Floor(middle.X), (int)MathF.Floor(middle.Y), (int)MathF.Floor(middle.Z));
                        (int, int, int) chunk = (voxel.X >> 5, voxel.Y >> 5, voxel.Z >> 5);
                        if (!chunks.TryGetValue(chunk, out uint[]? filled)) chunks.Add(chunk, filled = new uint[Edge * Edge * Edge]);
                        filled[(voxel.X & 31) + Edge * ((voxel.Y & 31) + Edge * (voxel.Z & 31))] = slot;
                    }
        }
    }

    public override void Dispose()
    {
        while (owned.TryPop(out IDisposable? one)) one.Dispose();
        moving.Dispose();
    }
}

/// <summary>
/// Every part a voxel body, as the Engine's cube objects are. They are in no Dynamics world, so nobody walks into them, hits them or pushes them,
/// and what moves is set where it is each time.
/// </summary>
internal sealed class ObjectWay : CubeWay
{
    private readonly IEngineContext engine;
    private readonly VoxelBodyPresentation drawn;
    private readonly List<VoxelBody> standing = [];
    private readonly Dictionary<CubeModel, Pool> pools = [];

    /// <summary>The bodies of one thing, and where they were set last.</summary>
    private sealed class Shown(VoxelBody[] bodies, Transform[] at)
    {
        internal readonly VoxelBody[] Bodies = bodies;
        internal readonly Transform[] At = at;
        internal bool Visible = true;
    }

    /// <summary>As many of a model as were ever seen at once, and how many of them have been shown this time.</summary>
    private sealed class Pool
    {
        internal readonly List<Shown> All = [];
        internal int Used;
    }

    internal ObjectWay(IEngineContext engine, Surfaces surfaces, IEnumerable<(CubeModel Model, Fixture At)> still)
    {
        this.engine = engine;
        drawn = engine.VoxelBodies.CreatePresentation(new VoxelBodyPresentationCreateRequest(surfaces.Bindings) with { Drawing = VoxelBodyDrawing.Automatic, CornerOcclusion = Surfaces.CornerShade });
        foreach ((CubeModel model, Fixture at) in still) standing.AddRange(Place(model, at.Foot, YawOf(at.Quarters), default).Bodies);
    }

    internal override void Show(CubeModel model, Vector3 foot, float yaw, ReadOnlySpan<Turn> turned)
    {
        if (!pools.TryGetValue(model, out Pool? pool)) pools.Add(model, pool = new());
        if (pool.Used == pool.All.Count) pool.All.Add(Place(model, foot, yaw, turned));
        Shown one = pool.All[pool.Used++];
        for (int part = 0; part < one.Bodies.Length; part++)
        {
            Transform at = model.PoseOf(part, foot, yaw, turned);
            if (at != one.At[part]) engine.VoxelBodies.SetPose(new(one.Bodies[part], one.At[part] = at));
        }
        See(one, true);
    }

    internal override void Publish(List<AppearanceFact> into)
    {
        foreach (Pool pool in pools.Values)
        {
            for (int i = pool.Used; i < pool.All.Count; i++) See(pool.All[i], false);
            pool.Used = 0;
        }
    }

    private void See(Shown one, bool visible)
    {
        if (one.Visible == visible) return;
        one.Visible = visible;
        foreach (VoxelBody body in one.Bodies) engine.VoxelBodies.Show(new(drawn, body, visible));
    }

    private Shown Place(CubeModel model, Vector3 foot, float yaw, ReadOnlySpan<Turn> turned)
    {
        VoxelBody[] bodies = new VoxelBody[model.Parts.Length];
        Transform[] at = new Transform[bodies.Length];
        for (int part = 0; part < bodies.Length; part++)
        {
            bodies[part] = engine.VoxelBodies.Place(new(model.Handle, (uint)part, new(foot, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw), Vector3.One), false));
            engine.VoxelBodies.SetPose(new(bodies[part], at[part] = model.PoseOf(part, foot, yaw, turned)));
            engine.VoxelBodies.Show(new(drawn, bodies[part]));
        }
        return new(bodies, at);
    }

    public override void Dispose()
    {
        foreach (VoxelBody body in standing) body.Dispose();
        foreach (Shown one in pools.Values.SelectMany(pool => pool.All)) foreach (VoxelBody body in one.Bodies) body.Dispose();
        drawn.Dispose();
    }
}
