using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Ground of cubes of 12.5 cm, broken up by a blast. Where many cubes stand by themselves the Engine makes other colliders than for whole ground, and one of its versions
/// could take no step on them (rusty-engine #13269).
/// </summary>
public sealed class CraterTests
{
    private const float Cube = .125f, Seconds = 1f / 30, Wide = 1.9f, Deep = .7f;
    private const int Edge = 32;
    // The middle of one chunk, so that all of the crater is in it.
    private static readonly Vector3 Middle = new(2, 0, 2), From = Middle + new Vector3(-3, 0, .1f), To = Middle + new Vector3(3, 0, .1f);

    /// <summary>The player is pushed straight on, down into it and up the other side.</summary>
    [Fact]
    public void The_player_walks_through_a_crater_in_fine_ground() => Ground(bed =>
    {
        Figure player = new(1, From, Bed.Person);
        float lowest = Walks(player, _ => player.Push(bed, new WalkStep { Feet = To, Kind = WalkKind.Walk }, Seconds));
        Assert.True(lowest < -.4f, $"They never were in it: {lowest:0.00}.");
    });

    /// <summary>Somebody else is after them, on a grid that was derived when the ground was broken already.</summary>
    [Fact]
    public void Somebody_who_is_after_them_walks_through_it_too() => Ground(bed =>
    {
        bed.Grid(1, new(-2, -2, 1), new(6, 3, 3), .25);
        Pursuit pursuit = new(new Wayfinder(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new()));
        PursuitMemory memory = default;
        Figure other = new(1, From, Bed.Person);
        float lowest = Walks(other, step => other.Push(bed, pursuit.Step(other.Walker, ref memory, new Quarry(99, To, .3f, true, true, Figures.Planar(To - other.Feet)),
            new PursuitOrder(PursuitMove.Chase, .1f), new Gait(Bed.Speed * Seconds, Seconds, [1], 8192, step)).Walk, Seconds));
        Assert.True(lowest < -.4f, $"They never were in it: {lowest:0.00}.");
    });

    /// <summary>Has somebody take steps until they are across, and says how far down they were.</summary>
    private static float Walks(Figure who, Action<ulong> step)
    {
        float lowest = 0;
        for (ulong i = 1; i <= 400 && Figures.Planar(To - who.Feet) > .7f; i++)
        {
            step(i);
            lowest = MathF.Min(lowest, who.Feet.Y);
        }
        Assert.True(Figures.Planar(To - who.Feet) <= .7f && MathF.Abs(who.Feet.Y) < .1f, $"They stand at {who.Feet}.");
        return lowest;
    }

    /// <summary>Solid ground from -4 to 8 m, 4 m deep, and a crater in it.</summary>
    private static void Ground(Action<Bed> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Bed bed = Bed.InCubes(engine, Cube, Edge);
            const int cubes = Edge * Edge * Edge;
            VoxelResidencyOperation[] chunks = [.. from x in Enumerable.Range(-1, 3) from z in Enumerable.Range(-1, 3) select new VoxelResidencyOperation(VoxelResidencyOperationKind.Admit, new(x, -1, z), 0, cubes)];
            engine.Voxel.ApplyResidency(new VoxelResidencyTransaction(bed.Session, chunks, Enumerable.Repeat(1u, cubes).ToArray()));
            engine.Voxel.ApplyEdits(new VoxelEditTransaction(bed.Session, Blown().Select(at => new VoxelEdit(VoxelEditKind.Clear, at, 0)).ToArray()));
            test(bed);
        });
    }

    /// <summary>What the blast takes: a bowl that one can walk through, and of the 25 cm under it every other cube.</summary>
    private static IEnumerable<VoxelAddress> Blown()
    {
        for (int z = 0; z < Edge; z++)
            for (int y = -Edge; y < 0; y++)
                for (int x = 0; x < Edge; x++)
                {
                    Vector3 at = (new Vector3(x, y, z) + new Vector3(.5f)) * Cube;
                    float along = Figures.Planar(at - Middle) / Wide, bottom = -Deep * (1 - along * along);
                    if (along < 1 && (at.Y > bottom || at.Y > bottom - .25f && (x + y + z) % 2 == 0)) yield return new(x, y, z);
                }
    }
}
