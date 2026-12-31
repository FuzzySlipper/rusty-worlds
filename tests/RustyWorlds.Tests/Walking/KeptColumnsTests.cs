using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>What a grid keeps of its columns when it is derived again: all of them but those where the ground has changed.</summary>
public sealed class KeptColumnsTests
{
    private static readonly Solid Floor = new(new(-20, -1, -20), new(20, 0, 20));
    private static readonly Vector3 Least = new(-10, -2, -10), Most = new(10, 4, 10);

    /// <summary>
    /// Whatever has happened, the grid says of every column what one made afresh says: after meshes that come, move and go, another box, a grid from the Engine's workers, one that nobody took up, a
    /// move of the origin by whole cells and by part of one, and a door that is as solid as a wall.
    /// </summary>
    [Theory]
    [InlineData(.5), InlineData(.375)]
    public void They_are_what_a_grid_made_afresh_has(double cell)
    {
        using EngineTestHost host = EngineTestHost.Create();
        Bed bed = host.Call(engine => Bed.On(engine, []));
        TestDoors doors = new(new Door(7, new(-.05f, 0, -1), new(.05f, 2.5f, 1), Shut: false));
        WalkGrid kept = host.Call(_ => bed.Grid(1, Least, Most, cell, new ShutDoors(doors)));
        Random random = new(13363);
        float R(float least, float most) => least + random.NextSingle() * (most - least);
        Vector3 origin = default, least = Least, most = Most;
        ulong id = 100;
        int floors = 0, alike = 0;
        for (int turn = 0; turn < 48; turn++)
        {
            bool deferred = turn % 3 == 1;
            host.Call(_ =>
            {
                switch (turn % 8)
                {
                    case 0 or 4:
                        // The same crate, somewhere else than before.
                        bed.Add(50, new Vector3(R(-9, 7), 0, R(-9, 7)) + origin, new Solid(default, new(R(.5f, 2), R(.1f, 1.5f), R(.5f, 2))));
                        break;
                    case 1:
                        bed.Add(51 + (ulong)(turn % 3), origin, new Solid(new(R(-9, 0), 0, R(-9, 9)), new(R(1, 9), 3, R(9, 10))));
                        break;
                    case 2:
                        Vector3 more = new(MathF.Round(R(-4, 4)), 0, MathF.Round(R(-4, 4)));
                        (least, most) = (Least + more, Most + more);
                        break;
                    case 3:
                        doors.Shut(turn % 16 == 3);
                        break;
                    case 5:
                        // Changed twice before the grid hears of it, and asked about in between.
                        bed.Add(50, new Vector3(R(-9, 7), 0, R(-9, 7)) + origin, new Solid(default, new(1, .15f, 1)));
                        All(kept);
                        bed.Add(50, new Vector3(R(-9, 7), 0, R(-9, 7)) + origin, new Solid(default, new(1, 2, 1)));
                        break;
                    case 6:
                        Vector3 by = new(random.Next(2) == 0 ? 8 : -3, 0, 0);
                        bed.MoveOrigin(by);
                        doors.Move(by);
                        kept.MoveOrigin(by);
                        origin += by;
                        break;
                    default:
                        bed.Lay(Moved(Floor), Moved(new(new(R(-9, 0), 0, R(-9, 0)), new(R(1, 9), .2f, R(1, 9)))));
                        break;
                }
                All(kept);
                kept.Derive(least + origin, most + origin, deferred);
                // The ground goes on changing while the grid is on its way.
                if (deferred && turn % 2 == 0) bed.Add(60, new Vector3(R(-9, 7), 0, R(-9, 7)) + origin, new Solid(default, new(1.5f, .3f, 1.5f)));
            });
            // Now and then nobody takes up the one that has come, and another is derived after it.
            if (turn % 4 == 1) Bed.Wait(() => host.Call(engine => !engine.Spatial.ReadCollisionNavigation(new CollisionNavigationReadRequest(bed.Session, kept.Id)).Pending));
            else Bed.Wait(() => host.Call(_ => { kept.Update(); return !kept.Pending; }));
            host.Call(_ =>
            {
                All(kept);
                if (kept.Pending || kept.CollisionChanged) kept.Derive(least + origin, most + origin);
                kept.Update();
                Assert.False(kept.CollisionChanged);
                WalkGrid fresh = bed.Grid(++id, least + origin, most + origin, cell, new ShutDoors(doors));
                fresh.Update();
                (GridSupport[] now, GridSupport[] should) = (All(kept), All(fresh));
                Assert.True(should.SequenceEqual(now), $"After change {turn} it keeps {now.Except(should).Count()} places that aren't there, and lacks {should.Except(now).Count()}.");
                floors += should.Length;
                alike += should.Count(static support => support.StandingY < .05f);
                fresh.Clear();
            });
        }
        // There were enough places that aren't simply the floor.
        Assert.True(floors - alike > 500, $"Only {floors - alike} of {floors} places lay higher than the floor.");
        host.Call(_ => bed.Dispose());

        Solid Moved(Solid solid) => new(solid.Min + origin, solid.Max + origin);
    }

    /// <summary>The Engine is asked again only about the ground near a change. Before, one crate had a grid ask about all of its columns again.</summary>
    [Fact]
    public void Only_those_near_a_change_are_asked_about_again() => Bed.Run([], bed =>
    {
        // The three rows beyond the box are asked about again each time.
        const int Beyond = 46 * 46 - 40 * 40;
        Asked asked = Asked.Of(bed.Engine.Spatial);
        CollisionNavigationConfig config = bed.Engine.Spatial.DefaultCollisionNavigationConfig() with { GridId = 1, CellSize = .5, Character = bed.Body };
        WalkGrid grid = new(asked.Service, bed.Session, config);
        grid.Derive(Least, Most);
        Assert.Equal(40 * 40 + Beyond, Look());
        Assert.Equal(0, Look());

        grid.Derive(Least, Most);
        Assert.Equal(Beyond, Look());

        // A crate a metre wide lies on 4 columns, and a body of .3 m that stands within a cell of it could touch it.
        bed.Add(50, new(2, 0, 2), new Solid(default, new(1, 1, 1)));
        grid.Derive(Least, Most);
        Assert.InRange(Look() - Beyond, 4, 36);

        // Its old place and its new one.
        bed.Add(50, new(-6, 0, 3), new Solid(default, new(1, 1, 1)));
        grid.Derive(Least, Most);
        Assert.InRange(Look() - Beyond, 8, 72);

        int Look()
        {
            asked.Clear();
            All(grid);
            return asked.Columns;
        }
    });

    /// <summary>Ground of cubes that is dug and built up again, as a house does that burns down.</summary>
    [Fact]
    public void Ground_of_cubes_is_asked_about_again_where_it_was_dug_and_built()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            const int edge = 16;
            using Bed bed = Bed.InCubes(engine, .5, edge);
            uint[] ground = new uint[edge * edge * edge];
            for (int z = 0; z < edge; z++)
                for (int x = 0; x < edge; x++) ground[x + edge * (edge - 1 + edge * z)] = 1;
            VoxelResidencyOperation[] chunks = [.. from x in Enumerable.Range(-1, 3) from z in Enumerable.Range(-1, 3) select new VoxelResidencyOperation(VoxelResidencyOperationKind.Admit, new(x, -1, z), 0, (uint)ground.Length)];
            engine.Voxel.ApplyResidency(new VoxelResidencyTransaction(bed.Session, chunks, ground));
            Asked asked = Asked.Of(engine.Spatial);
            CollisionNavigationConfig config = engine.Spatial.DefaultCollisionNavigationConfig() with { GridId = 1, CellSize = .5, Character = bed.Body };
            Vector3 least = new(-6, -2, -6), most = new(12, 4, 12);
            WalkGrid kept = new(asked.Service, bed.Session, config);
            kept.Derive(least, most);
            int all = Look(kept).Asks, beyond = 42 * 42 - 36 * 36;
            Random random = new(1);
            for (int turn = 0; turn < 20; turn++)
            {
                VoxelAddress at = new(random.Next(-10, 22), random.Next(-1, 3), random.Next(-10, 22));
                engine.Voxel.ApplyEdits(new VoxelEditTransaction(bed.Session, new VoxelEdit[] { turn % 3 == 0 ? new(VoxelEditKind.Clear, at, 0) : new(VoxelEditKind.Set, at, 1) }));
                kept.Derive(least, most);
                WalkGrid fresh = new(asked.Service, bed.Session, config with { GridId = 2 + (ulong)turn });
                fresh.Derive(least, most);
                (GridSupport[] should, int afresh) = Look(fresh);
                (GridSupport[] now, int asks) = Look(kept);
                Assert.Equal(should, now);
                Assert.Equal(all, afresh);
                Assert.InRange(asks - beyond, 0, 36);
            }

            (GridSupport[] All, int Asks) Look(WalkGrid grid)
            {
                asked.Clear();
                return (KeptColumnsTests.All(grid), asked.Columns);
            }
        });
    }

    /// <summary>Where one can stand in every column of the grid's box, and in three rows beyond it.</summary>
    private static GridSupport[] All(WalkGrid grid)
    {
        ((long left, long back), (long right, long front)) = (grid.ColumnAt(grid.Min), grid.ColumnAt(grid.Max - new Vector3(.01f)));
        List<GridSupport> all = [];
        for (long x = left - 3; x <= right + 3; x++)
            for (long z = back - 3; z <= front + 3; z++) all.AddRange(grid.Column(x, z));
        return [.. all];
    }
}
