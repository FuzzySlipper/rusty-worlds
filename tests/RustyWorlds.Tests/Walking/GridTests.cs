using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>A derived grid is the one writer of its blocked cells: doors, water and seals all hand theirs in to it.</summary>
public sealed class GridTests
{
    private static readonly Vector3 North = new(0, 0, -3), South = new(0, 0, 3), Min = new(-6, -2, -6), Max = new(6, 4, 6);

    // A wall across the floor at z 0 with a doorway 1.4 m wide, and the door that fills it.
    private static readonly Solid[] Wall = [new(new(-20, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(20, 3, .2f))];

    private static TestDoors OneDoor(bool shut) => new(new Door(7, new(-.7f, 0, -.05f), new(.7f, 2.5f, .05f), shut));

    [Fact]
    public void A_shut_door_refuses_its_doorway_until_it_opens() => Bed.Run(Wall, bed =>
    {
        TestDoors doors = OneDoor(shut: true);
        WalkGrid grid = bed.Grid(1, Min, Max, .5, new ShutDoors(doors));
        NavigationStepResult shut = Route(bed, North, South);
        Assert.Equal(NavigationPathOutcome.NoPath, shut.Outcome);
        Assert.True(shut.NearestPresent && Vector3.Distance(shut.Nearest, Vector3.Zero) < 1.5f, $"It should come as near as the shut door; it ends at {shut.Nearest}.");

        doors.Set(7, shut: false);
        Assert.True(grid.Update());
        Assert.Equal(NavigationPathOutcome.Reached, Route(bed, North, South).Outcome);
        Assert.False(grid.Update());
    });

    [Fact]
    public void A_grid_derived_while_the_door_stood_open_refuses_the_doorway_once_it_shuts() => Bed.Run(Wall, bed =>
    {
        TestDoors doors = OneDoor(shut: false);
        WalkGrid grid = bed.Grid(1, Min, Max, .5, new ShutDoors(doors));
        Assert.Equal(NavigationPathOutcome.Reached, Route(bed, North, South).Outcome);
        CollisionNavigationReplaceReceipt derived = grid.Installed;
        doors.Set(7, shut: true);
        grid.Update();
        Assert.Equal(NavigationPathOutcome.NoPath, Route(bed, North, South).Outcome);
        Assert.Equal(derived, grid.Installed);
    });

    /// <summary>The Engine keeps every column it had, so it takes next to nothing.</summary>
    [Fact]
    public void The_same_ground_is_walked_after_the_origin_has_moved() => Bed.Run(Wall, bed =>
    {
        TestDoors doors = OneDoor(shut: true);
        WalkGrid grid = bed.Grid(1, Min, Max, .5, new ShutDoors(doors));
        ulong cells = grid.Installed.WalkableCellCount;
        Assert.Equal(1, grid.Solids);
        Vector3 by = new(-64, 0, 1032);
        bed.MoveOrigin(by);
        doors.Move(by);
        grid.MoveOrigin(by);
        Assert.Equal((true, false, Min + by, Max + by), (grid.Usable, grid.Pending, grid.Min, grid.Max));
        Assert.Equal((cells, 1, 0ul), (grid.Installed.WalkableCellCount, grid.Solids, grid.Installed.DerivedColumnCount));
        Assert.Equal(NavigationPathOutcome.NoPath, Route(bed, North + by, South + by).Outcome);
        doors.Set(7, shut: false);
        Assert.True(grid.Update());
        Assert.Equal(NavigationPathOutcome.Reached, Route(bed, North + by, South + by).Outcome);
    });

    /// <summary>The Engine drops a grid it is still deriving when the origin moves, so it is asked for again where it lies now.</summary>
    [Fact]
    public void A_grid_that_was_being_derived_when_the_origin_moved_still_comes()
    {
        Vector3 by = new(-64, 0, 32), more = new(4, 0, 4);
        using EngineTestHost host = EngineTestHost.Create();
        (Bed bed, WalkGrid grid, ulong cells) = host.Call(engine =>
        {
            Bed bed = Bed.On(engine, Wall);
            WalkGrid grid = bed.Grid(1, Min, Max);
            ulong cells = grid.Installed.WalkableCellCount;
            grid.Derive(Min - more, Max + more, deferred: true);
            bed.MoveOrigin(by);
            grid.MoveOrigin(by);
            Assert.Equal((true, true, Min + by), (grid.Usable, grid.Pending, grid.Min));
            Assert.Equal(NavigationPathOutcome.Reached, Route(bed, North + by, South + by).Outcome);
            return (bed, grid, cells);
        });
        for (int updates = 0; updates < 500 && host.Call(_ => { grid.Update(); return grid.Pending; }); updates++) Thread.Sleep(2);
        host.Call(_ =>
        {
            Assert.Equal((true, false, Min + by - more, Max + by + more), (grid.Usable, grid.Pending, grid.Min, grid.Max));
            Assert.True(grid.Installed.WalkableCellCount > cells);
            bed.Dispose();
        });
    }

    [Fact]
    public void A_patch_stays_blocked_when_the_door_opens_and_the_door_stays_shut_when_the_patch_clears() => Bed.Run(Wall, bed =>
    {
        TestDoors doors = OneDoor(shut: true);
        // The patch fills the room beyond the door from wall to wall of the grid, a metre deep.
        Patch patch = new(new(-20, 0, 1.5f), new(20, 1, 2.5f)) { Closed = true };
        WalkGrid grid = bed.Grid(1, Min, Max, .5, new ShutDoors(doors), patch);
        Vector3 doorway = new(0, 0, 1);
        Assert.Equal(NavigationPathOutcome.NoPath, Route(bed, North, South).Outcome);

        doors.Set(7, shut: false);
        grid.Update();
        Assert.Equal(NavigationPathOutcome.Reached, Route(bed, North, doorway).Outcome);
        Assert.Equal(NavigationPathOutcome.NoPath, Route(bed, North, South).Outcome);

        doors.Set(7, shut: true);
        patch.Closed = false;
        grid.Update();
        Assert.Equal(NavigationPathOutcome.NoPath, Route(bed, North, South).Outcome);
        Assert.Equal(NavigationPathOutcome.Reached, Route(bed, doorway, South).Outcome);

        doors.Set(7, shut: false);
        grid.Update();
        Assert.Equal(NavigationPathOutcome.Reached, Route(bed, North, South).Outcome);
        Assert.Equal((0, 0), (grid.Blocked, grid.Solids));
        // Only the part that changed was asked again.
        Assert.Equal(2, patch.Asked);
    });

    [Fact]
    public void A_part_judges_each_floor_of_a_column_by_its_height() =>
        // A slab 3 m up over half the room: a pool on it doesn't close the floor under it.
        Bed.Run([new(new(-20, 3, 0), new(20, 3.2f, 20))], bed =>
        {
            Patch pool = new(new(-6, 3, 0), new(6, 4, 6)) { Closed = true };
            WalkGrid grid = bed.Grid(1, Min, new(6, 7, 6), .5, pool);
            Assert.True(grid.Blocked > 0);
            Assert.Equal(NavigationPathOutcome.Reached, Route(bed, North, South).Outcome);
            Assert.NotEqual(NavigationPathOutcome.Reached, Route(bed, South with { Y = 3.2f }, new Vector3(2, 3.2f, 4)).Outcome);
        });

    [Fact]
    public void A_cell_one_part_blocks_is_blocked_whatever_another_says_and_the_highest_cost_counts() => Bed.Run([], bed =>
    {
        Vector3 spot = new(.25f, 0, .25f);
        Patch cheap = new(spot, spot) { Closed = true, Price = 3 }, dear = new(spot, spot) { Closed = true, Price = 8 }, shut = new(spot, spot);
        WalkGrid grid = bed.Grid(1, Min, Max, .5, dear, shut, cheap);
        Assert.Equal((0, 1), (grid.Blocked, grid.Costly));
        PlanarNavCell cell = grid.Column(0, 0)[0].Cell;
        PlanarNavCell beside = grid.Column(1, 0)[0].Cell;
        Assert.Equal(8UL, bed.Engine.Spatial.RequestWeightedNavigationPath(new NavigationWeightedPathRequest(bed.Session, beside, cell, 64, 1)).TotalTraversalCost);
        shut.Closed = true;
        grid.Update();
        Assert.Equal((1, 0), (grid.Blocked, grid.Costly));
        Assert.True(grid.Blocks(cell));
    });

    [Fact]
    public void The_game_is_told_when_the_grid_is_out_of_date_and_height_alone_does_not_make_it_so_within_the_slack() => Bed.Run([], bed =>
    {
        WalkGrid grid = new(bed.Engine.Spatial, bed.Session, bed.Engine.Spatial.DefaultCollisionNavigationConfig() with { GridId = 3, CellSize = .5, Character = bed.Body });
        GridReach reach = new(Across: 8, Below: 2, Above: 4, Slack: 4, MoveDistance: 3);
        Assert.True(grid.Left(reach, Vector3.Zero));
        grid.Derive(reach, Vector3.Zero);
        Assert.False(grid.Left(reach, Vector3.Zero));
        Assert.False(grid.Left(reach, new(2, 1.5f, 0)));
        Assert.True(grid.Left(reach, new(3.5f, 0, 0)));
        Assert.True(grid.Left(reach, new(0, 3, 0)));

        // Moved on at another height within the slack, the box keeps its height, so the Engine derives only what is new.
        ulong all = grid.Installed.DerivedColumnCount;
        grid.Derive(reach, new(3.5f, 1.5f, 0));
        Assert.True(grid.Installed.ReusedColumnCount > 0 && grid.Installed.DerivedColumnCount < all, $"{grid.Installed.DerivedColumnCount} of {all} columns were derived again.");

        Assert.False(grid.CollisionChanged);
        bed.Lay(new Solid(new(-20, -1, -20), new(20, 0, 20)), new Solid(new(1, 0, 1), new(2, 2, 2)));
        Assert.True(grid.CollisionChanged);

        ulong before = grid.Revision;
        grid.Invalidate();
        Assert.True(!grid.Usable && grid.Left(reach, new(3.5f, 1.5f, 0)) && grid.Revision > before);
    });

    [Fact]
    public void A_deferred_derivation_leaves_the_grid_there_is_answering_until_it_is_taken_up()
    {
        // The Engine installs a finished one as it next calls into the product, so this takes several updates.
        using EngineTestHost host = EngineTestHost.Create();
        Bed bed = host.Call(engine => Bed.On(engine, Wall));
        TestDoors doors = OneDoor(shut: true);
        WalkGrid grid = host.Call(_ => bed.Grid(1, Min, Max, .5, new ShutDoors(doors)));
        host.Call(_ =>
        {
            grid.Derive(new(-8, -2, -8), new(8, 4, 8), deferred: true);
            Assert.True(grid.Usable && grid.Pending);
            Assert.Equal(NavigationPathOutcome.NoPath, Route(bed, North, South).Outcome);
        });
        for (int updates = 0; updates < 500 && host.Call(_ => { grid.Update(); return grid.Pending; }); updates++) Thread.Sleep(2);
        host.Call(_ =>
        {
            Assert.False(grid.Pending);
            Assert.Equal(-8, grid.Min.X);
            // The door is shut on the new grid too, which the Engine installs with nothing blocked.
            Assert.Equal(NavigationPathOutcome.NoPath, Route(bed, North, South).Outcome);
            Assert.Equal(NavigationPathOutcome.Reached, Route(bed, new(-7, 0, -7), North).Outcome);
            bed.Dispose();
        });
    }

    /// <summary>A lake on a slope, up to a height of 1 m, that can be waded to half a metre: the shore stays open and the deep doesn't.</summary>
    [Fact]
    public void One_box_closes_all_the_ground_that_lies_too_deep_under_water() => Bed.Run([], bed =>
    {
        bed.LaySlope();
        Lake lake = new(new(-20, -5, -20), new(20, .5f, 20));
        WalkGrid grid = bed.Grid(1, new(-6, -2, -12), new(6, 5, 18), .5, lake);
        Assert.Equal((1, 0), (grid.Solids, grid.Blocked));
        Vector3 dry = new(0, 2.8f, -8), waded = new(0, .7f, 13), deep = new(0, .3f, 17);
        Assert.Equal(NavigationPathOutcome.Reached, Route(bed, dry, waded).Outcome);
        Assert.NotEqual(NavigationPathOutcome.Reached, Route(bed, dry, deep).Outcome);
        Assert.True(Closes(deep));
        Assert.False(Closes(waded));
        // Nobody asked for the cells one by one, and the lake is gone as soon as it is drained.
        lake.Drained = true;
        Assert.True(grid.Update());
        Assert.Equal(NavigationPathOutcome.Reached, Route(bed, dry, deep).Outcome);

        bool Closes(Vector3 at)
        {
            (long x, long z) = grid.ColumnAt(at);
            return grid.Blocks(Assert.Single(grid.Column(x, z).ToArray()).Cell);
        }
    });

    private sealed class Lake(Vector3 min, Vector3 max) : IGridCells
    {
        private bool drained;
        public ulong Revision { get; private set; } = 1;
        internal bool Drained
        {
            set => (drained, Revision) = (value, Revision + 1);
        }

        public void AddTo(GridCells cells)
        {
            if (!drained) cells.Closed(min, max);
        }
    }

    private static NavigationStepResult Route(Bed bed, Vector3 from, Vector3 to) =>
        bed.Engine.Spatial.EvaluateNavigationStep(new NavigationStepRequest(bed.Session, from, to, 1, 8192, 1));
}

/// <summary>A box of cells a test closes, or makes costly, and opens again: a flood, a pool, a seal.</summary>
internal sealed class Patch(Vector3 min, Vector3 max) : IGridCells
{
    private bool closed;

    public ulong Revision { get; private set; } = 1;
    internal ulong Price { get; init; }
    internal int Asked { get; private set; }

    internal bool Closed
    {
        get => closed;
        set
        {
            if (closed == value) return;
            closed = value;
            Revision++;
        }
    }

    public void AddTo(GridCells cells)
    {
        Asked++;
        if (!closed) return;
        (long x, long z) first = cells.ColumnAt(min), last = cells.ColumnAt(max);
        for (long z = Math.Max(first.z, cells.First.Z); z <= last.z && z < cells.End.Z; z++)
            for (long x = Math.Max(first.x, cells.First.X); x <= last.x && x < cells.End.X; x++)
                foreach (GridSupport support in cells.Column(x, z))
                {
                    if (support.StandingY < min.Y - .1f || support.StandingY > max.Y + .1f) continue;
                    if (Price > 0) cells.Cost(support.Cell, Price);
                    else cells.Block(support.Cell);
                }
    }
}
