using System.Collections;
using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>A closed box of solid ground or wall.</summary>
internal readonly record struct Solid(Vector3 Min, Vector3 Max);

/// <summary>Plain collision on the real Engine to walk about on, and grids derived from it.</summary>
internal sealed class Bed : IDisposable
{
    internal static readonly BodySize Person = new(.3f, 1.8f);

    private Bed(IEngineContext engine, double cube = 1, uint edge = 16)
    {
        Engine = engine;
        Session = engine.Spatial.CreateSession(new SpatialSessionConfig(cube, edge, VoxelSurfaceMode.GreedyCubes));
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        Body = standard with
        {
            Shape = standard.Shape with { StandingHeight = Person.Height, Radius = Person.Radius },
            Ground = standard.Ground with { ForwardSpeed = Speed, BackwardSpeed = Speed, StrafeSpeed = Speed, Acceleration = 40, Braking = 40 },
            Air = standard.Air with { MaximumSpeed = Speed, WishSpeedCap = Speed },
        };
    }

    /// <summary>How fast a pushed body goes, in metres a second.</summary>
    internal const float Speed = 3;

    internal IEngineContext Engine { get; }
    internal SpatialSession Session { get; }
    internal CharacterControllerConfig Body { get; }

    /// <summary>Runs a test on a floor 40 m square, its top at 0, with these boxes on it.</summary>
    internal static void Run(Solid[] solids, Action<Bed> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Bed bed = On(engine, solids);
            test(bed);
        });
    }

    /// <summary>A floor 40 m square, its top at 0, with these boxes on it, for a test that spans several calls.</summary>
    internal static Bed On(IEngineContext engine, Solid[] solids)
    {
        Bed bed = new(engine);
        bed.Lay([new(new(-20, -1, -20), new(20, 0, 20)), .. solids]);
        return bed;
    }

    /// <summary>Nothing at all, for ground of cubes of this size that the test makes itself (<see cref="IEngineContext.Voxel"/>).</summary>
    internal static Bed InCubes(IEngineContext engine, double cube, uint edge) => new(engine, cube, edge);

    /// <summary>Waits for what the Engine does on a thread of its own, such as finding the open air that a sound goes through.</summary>
    internal static void Wait(Func<bool> done)
    {
        System.Diagnostics.Stopwatch waits = System.Diagnostics.Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(waits.Elapsed < TimeSpan.FromSeconds(30), "It never came to that.");
            Thread.Sleep(2);
        }
    }

    private Solid[] laid = [];

    /// <summary>Lays the same ground again where it lies once the origin has moved, and tells the session's bodies.</summary>
    internal void Shift(Vector3 by, params Figure[] figures)
    {
        Lay([.. laid.Select(solid => new Solid(solid.Min + by, solid.Max + by))]);
        foreach (Figure figure in figures) figure.MoveOrigin(by);
    }

    /// <summary>Has the Engine itself move the session's origin, so that everything lies this much further on.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        WorldOriginReadout now = Engine.WorldOrigin.Read(new WorldOriginReadRequest(Session));
        using WorldOriginPrepared move = Engine.WorldOrigin.Prepare(new WorldOriginPrepareRequest(Session, now.CellX - (long)by.X, now.CellY - (long)by.Y, now.CellZ - (long)by.Z, default));
        Engine.WorldOrigin.Commit(new WorldOriginCommitRequest(move));
    }

    /// <summary>Makes these boxes, and nothing else, what is solid.</summary>
    internal void Lay(params Solid[] solids)
    {
        laid = solids;
        (Vector3[] vertices, Triangle[] triangles) = Mesh(solids);
        Lay(vertices, triangles);
    }

    /// <summary>Stands these boxes on what is laid already, turned about the middle of the floor.</summary>
    internal void Stand(Quaternion turn, params Solid[] solids)
    {
        (Vector3[] vertices, Triangle[] triangles) = Mesh(solids);
        Engine.Spatial.ApplyCollisionResidency(new CollisionResidencyRequest(Session, new[] { new StaticMeshAsset(3, 0, (uint)vertices.Length, 0, (uint)triangles.Length) },
            vertices, triangles, new[] { new StaticMeshInstance(4, 3, new Transform(Vector3.Zero, turn, Vector3.One)) }, default, default));
    }

    /// <summary>Loads these boxes beside what is laid already, each counted from here, as a game loads a piece of ground.</summary>
    internal void Add(ulong id, Vector3 at, params Solid[] solids)
    {
        (Vector3[] vertices, Triangle[] triangles) = Mesh(solids);
        Engine.Spatial.ApplyCollisionResidency(new CollisionResidencyRequest(Session, new[] { new StaticMeshAsset(id, 0, (uint)vertices.Length, 0, (uint)triangles.Length) },
            vertices, triangles, new[] { new StaticMeshInstance(id, id, new Transform(at, Quaternion.Identity, Vector3.One)) }, default, default));
    }

    private static (Vector3[] Vertices, Triangle[] Triangles) Mesh(Solid[] solids)
    {
        List<Vector3> vertices = [];
        List<Triangle> triangles = [];
        int[][] faces = [[0, 2, 1], [0, 3, 2], [4, 5, 6], [4, 6, 7], [0, 1, 5], [0, 5, 4], [3, 7, 6], [3, 6, 2], [0, 4, 7], [0, 7, 3], [1, 2, 6], [1, 6, 5]];
        foreach ((Vector3 min, Vector3 max) in solids)
        {
            uint first = (uint)vertices.Count;
            vertices.AddRange([
                new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z),
                new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z)]);
            foreach (int[] face in faces) triangles.Add(new(first + (uint)face[0], first + (uint)face[1], first + (uint)face[2]));
        }
        return ([.. vertices], [.. triangles]);
    }

    /// <summary>Makes the ground a slope 40 m square that rises toward -z, from 0 at z 20 to so many metres: by itself 1 m for every 10.</summary>
    internal void LaySlope(float top = 4) => Lay([new(-20, 0, 20), new(20, 0, 20), new(20, top, -20), new(-20, top, -20)], [new(0, 2, 1), new(0, 3, 2)]);

    /// <summary>Makes these triangles, and nothing else, what is solid.</summary>
    internal void Lay(Vector3[] vertices, Triangle[] triangles) => Engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(Session,
        new[] { new StaticMeshAsset(1, 0, (uint)vertices.Length, 0, (uint)triangles.Length) }, vertices, triangles,
        new[] { new StaticMeshInstance(2, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

    internal WalkGrid Grid(ulong id, Vector3 min, Vector3 max, double cell = .5, params IGridCells[] parts) => Grid(id, min, max, cell, Person, parts);

    /// <summary>A grid for a body of another size.</summary>
    internal WalkGrid Grid(ulong id, Vector3 min, Vector3 max, double cell, BodySize body, params IGridCells[] parts) => Grid(id, min, max, cell, body, false, parts);

    /// <summary>A grid whose routes may go across the corners of cells.</summary>
    internal WalkGrid Grid(ulong id, Vector3 min, Vector3 max, double cell, BodySize body, bool corners, params IGridCells[] parts)
    {
        CharacterControllerConfig its = Body with { Shape = Body.Shape with { StandingHeight = body.Height, Radius = body.Radius } };
        WalkGrid grid = new(Engine.Spatial, Session, Engine.Spatial.DefaultCollisionNavigationConfig() with { GridId = id, CellSize = cell, Character = its, DiagonalNeighbors = corners }, parts);
        grid.Derive(min, max);
        return grid;
    }

    public void Dispose() => Session.Dispose();
}

/// <summary>A test's own walker: one the test puts where it is told, or pushes there as a body that collides.</summary>
internal sealed class Figure(ulong id, Vector3 feet, BodySize body)
{
    private CharacterMotion? motion;
    private Vector3 centre;

    internal ulong Id { get; } = id;
    internal Vector3 Feet { get; set; } = feet;
    internal float Yaw { get; set; }
    internal bool Down { get; set; }
    internal BodySize Body { get; } = body;
    internal Walker Walker => new(Id, Feet, Yaw, Body, Down);

    internal void MoveOrigin(Vector3 by) => (Feet, centre) = (Feet + by, centre + by);

    internal void Place(in WalkStep step) => (Feet, Yaw) = (step.Feet, step.Yaw);

    /// <summary>Pushes the body toward the step for its time. The Engine's controller owns what it meets. It is the bed's own body unless another is given.</summary>
    internal void Push(Bed bed, in WalkStep step, float seconds, ReadOnlyMemory<CharacterObstacle> obstacles = default, CharacterControllerConfig? body = null)
    {
        CharacterControllerConfig its = body ?? bed.Body;
        Vector3 up = Vector3.UnitY * (its.Shape.StandingHeight / 2 + its.Shape.ContactSkin);
        Vector3 way = (step.Feet - Feet) with { Y = 0 };
        if (motion is null || step.Kind == WalkKind.SetDown)
        {
            if (step.Kind == WalkKind.SetDown) (Feet, way) = (step.Feet, Vector3.Zero);
            centre = Feet + up;
            motion = new CharacterMotion(Vector3.Zero, Vector3.Zero, false, CharacterStance.Standing, 0, 0, 0, false, 0,
                Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, centre.Y, centre.Y, 0, 0);
        }
        Yaw = step.Yaw;
        float share = step.Kind == WalkKind.Stay ? 0 : MathF.Min(1, way.Length() / (Bed.Speed * seconds));
        CharacterStepReceipt moved = bed.Engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(bed.Session, centre, motion.Value, default,
            obstacles, ReadOnlyMemory<CharacterMeshInstance>.Empty, its,
            new CharacterControllerCommand(new Vector2(0, share), Facing.Yaw(way, Yaw), false, false, false, Vector3.Zero, Vector3.Zero, seconds, motion.Value.LastCommandSequence + 1)));
        (centre, motion) = (moved.Transform.Translation, moved.Motion);
        Feet = centre - up;
    }
}

/// <summary>Figures as walking reads them: always as they stand now.</summary>
internal sealed class Figures(params Figure[] all) : IReadOnlyList<Walker>
{
    internal Figure[] All { get; } = all;
    public Walker this[int index] => All[index].Walker;
    public int Count => All.Length;
    public IEnumerator<Walker> GetEnumerator() => All.Select(figure => figure.Walker).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>How far the nearest two bodies stand outside each other: negative when they overlap.</summary>
    internal float Closest()
    {
        float closest = float.MaxValue;
        for (int first = 0; first < All.Length; first++)
            for (int second = first + 1; second < All.Length; second++)
                closest = MathF.Min(closest, Planar(All[first].Feet - All[second].Feet) - All[first].Body.Radius - All[second].Body.Radius);
        return closest;
    }

    internal string Where() => string.Join(" ", All.Select(figure => $"{figure.Id}({figure.Feet.X:0.00},{figure.Feet.Y:0.00},{figure.Feet.Z:0.00})"));

    internal static float Planar(Vector3 way) => new Vector2(way.X, way.Z).Length();
}

/// <summary>Doors a test opens and shuts.</summary>
internal sealed class TestDoors(params Door[] doors) : IDoors
{
    internal void Move(Vector3 by)
    {
        for (int i = 0; i < doors.Length; i++) doors[i] = doors[i] with { Min = doors[i].Min + by, Max = doors[i].Max + by };
        Revision++;
    }

    public ulong Revision { get; private set; } = 1;
    public IReadOnlyList<Door> All => doors;

    /// <summary>Opens or shuts all of them.</summary>
    internal void Shut(bool shut)
    {
        for (int i = 0; i < doors.Length; i++) doors[i] = doors[i] with { Shut = shut };
        Revision++;
    }

    internal void Set(ulong key, bool shut)
    {
        for (int i = 0; i < doors.Length; i++)
            if (doors[i].Key == key) doors[i] = doors[i] with { Shut = shut };
        Revision++;
    }
}
