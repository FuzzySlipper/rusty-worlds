using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Living;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;
using static RustyWorlds.Tests.Living.Ward;

namespace RustyWorlds.Tests.Living;

/// <summary>Zones lie on a grid as boxes, because somebody can leave out a box and not a cell. The boxes have the zone's own cells and no others.</summary>
public sealed class ZoneBoxesTests
{
    private static readonly EffectKind Burns = new("burns") { Every = 60, AtOnce = true, Takes = static (_, _) => 1 };
    private static readonly Vector3 Least = new(-14, -2, -14), Most = new(14, 9, 14);
    private static readonly Solid Floor = new(new(-20, -1, -20), new(20, 0, 20));

    [Theory]
    [InlineData("walls"), InlineData("bridges"), InlineData("steps"), InlineData("slope")]
    public void They_have_just_the_cells_that_the_zone_is_in(string ground) => Bed.Run([], bed =>
    {
        if (ground == "walls") bed.Lay(Floor, new(new(-5, 0, -6), new(-2, 3, 6)), new(new(2.13f, 0, -6), new(5, 3, 6)), new(new(-1.1f, 0, 2), new(.37f, 3, 2.2f)));
        else if (ground == "bridges") bed.Lay(Floor, new(new(-14, 2.6f, -3), new(14, 3, 3)), new(new(-14, 5.6f, -1), new(14, 6, 1)));
        else if (ground == "steps") bed.Lay([Floor, .. Enumerable.Range(1, 9).Select(static i => new Solid(new(-10 + i, 0, -8), new(10, i * .2f, 8)))]);
        else bed.LaySlope(10);
        Random random = new(13208);
        float R(float least, float most) => least + random.NextSingle() * (most - least);
        int costly = 0;
        ulong id = 0;
        foreach (double cell in (double[])[.25, .4, .5, 1])
            for (int turn = 0; turn < 6; turn++)
            {
                ZoneKind[] kinds = [.. Enumerable.Range(0, 4).Select(i => new ZoneKind($"kind{i}", Burns, i % 2 == 0 ? ZoneShape.Round(R(.2f, 4), R(.5f, 4)) : ZoneShape.Box(new(R(.1f, 5), R(.1f, 3)), R(.5f, 4))))];
                Ward ward = new([Burns], zones: kinds);
                // Every third time they burn at some spots only, and every second time some lie up in the air or along the grid.
                if (turn % 3 == 2) ward.Burns = static feet => MathF.Sin(feet.X * 3) + MathF.Cos(feet.Z * 2.3f) > .2f;
                foreach (ZoneKind kind in kinds) ward.Zones.Lay(kind, Place, new(R(-10, 10), turn % 2 == 0 ? 0 : R(-1, 6), R(-10, 10)), yaw: turn % 2 == 0 ? R(-3, 3) : 0);
                WalkGrid listed = bed.Grid(++id, Least, Most, cell, new CellByCell(ward)), boxes = bed.Grid(++id, Least, Most, cell, new ZoneCells(ward.Zones, ward.Roster));
                Assert.Equal((0, 0), (boxes.Costly, listed.CostlyBoxes));
                Dictionary<PlanarNavCell, ulong> should = Costs(bed, listed), are = Costs(bed, boxes);
                Assert.Equal(should, are);
                costly += should.Values.Count(static cost => cost > 1);
            }
        Assert.True(costly > 400, $"Only {costly} cells were in a zone.");
    });

    [Fact]
    public void One_that_lies_along_the_grid_is_one_box_and_it_goes_with_the_zone() => Bed.Run([], bed =>
    {
        ZoneKind trench = new("trench", Burns, ZoneShape.Box(new(3.1f, .9f), 1.5f));
        Ward ward = new([Burns], zones: [trench]);
        WalkGrid grid = bed.Grid(1, Least, Most, .5, new ZoneCells(ward.Zones, ward.Roster));
        Zone one = ward.Zones.Lay(trench, Place, default), other = ward.Zones.Lay(trench, Place, new(0, 0, 8));
        grid.Update();
        Assert.Equal(2, grid.CostlyBoxes);
        ward.Zones.End(one);
        grid.Update();
        Assert.Equal(1, grid.CostlyBoxes);
        Assert.Equal([8], Costs(bed, grid).Where(static cell => cell.Value > 1).Select(static cell => (int)MathF.Round((cell.Key.Z + .5f) * .5f / 8) * 8).Distinct());
        ward.Zones.End(other);
        grid.Update();
        Assert.Equal(0, grid.CostlyBoxes);
        Assert.All(Costs(bed, grid).Values, static cost => Assert.Equal(1ul, cost));
    });

    /// <summary>They lie where they did when the world's origin moves, by whole cells or not.</summary>
    [Theory]
    [InlineData(8f), InlineData(-3f)]
    public void They_go_along_when_the_origin_moves(float by) => Bed.Run([], bed =>
    {
        ZoneKind oil = new("oil", Burns, ZoneShape.Round(2.2f, 1.5f));
        Ward ward = new([Burns], zones: [oil]);
        // Eight metres is a whole number of cells of .8 m, and three is not.
        WalkGrid grid = bed.Grid(1, Least, Most, .8, new ZoneCells(ward.Zones, ward.Roster));
        ward.Zones.Lay(oil, Place, default);
        grid.Update();
        Vector3[] before = Dear(default);
        Vector3 moved = new(by, 0, 0);
        bed.MoveOrigin(moved);
        ward.Offset = moved;
        grid.MoveOrigin(moved);
        grid.Update();
        Vector3[] after = Dear(moved);
        Assert.True(before.Length > 20);
        if (by == 8) Assert.Equal(before, after);
        else Assert.InRange(after.Length, before.Length - 8, before.Length + 8);
        Assert.All(after, static at => Assert.True(at.Length() < 2.2f + 1.2f, $"{at}"));

        // Where they are, as seen from the zone's own middle.
        Vector3[] Dear(Vector3 by) => [.. Costs(bed, grid, by).Where(static cell => cell.Value > 1).Select(cell => grid.Middle(cell.Key.X, cell.Key.Z, 0) - by).Select(static at => new Vector3(MathF.Round(at.X, 2), 0, MathF.Round(at.Z, 2)))];
    });

    private static Dictionary<PlanarNavCell, ulong> Costs(Bed bed, WalkGrid grid, Vector3 by = default)
    {
        Dictionary<PlanarNavCell, ulong> all = [];
        (long X, long Z) first = grid.ColumnAt(Least + by), last = grid.ColumnAt(Most + by);
        for (long z = first.Z; z <= last.Z; z++)
            for (long x = first.X; x <= last.X; x++)
                foreach (CollisionNavigationSample sample in bed.Engine.Spatial.ExplainCollisionNavigationColumn(new CollisionNavigationColumnRequest(bed.Session, x, z, grid.Id)).Samples.Span)
                    if (sample.Outcome == CollisionNavigationSampleOutcome.Support) all[sample.Cell] = sample.Allowed ? sample.TraversalCost : 0;
        return all;
    }

    /// <summary>A zone's cells one by one: each whose middle or edge the zone's shape covers, and that burns at one of nine spots or at none within the shape.</summary>
    private sealed class CellByCell(Ward ward) : IGridCells
    {
        public ulong Revision => 1;

        public void AddTo(GridCells cells)
        {
            float half = Vector3.Distance(cells.Middle(0, 0), cells.Middle(1, 0)) / 2;
            foreach (Zone zone in ward.Zones.All)
                for (long z = cells.First.Z; z < cells.End.Z; z++)
                    for (long x = cells.First.X; x < cells.End.X; x++)
                        foreach (GridSupport support in cells.Column(x, z))
                        {
                            Vector3 feet = cells.Middle(x, z) with { Y = support.StandingY };
                            if (!zone.Holds(feet, half)) continue;
                            Vector3[] spots = [.. from dx in (float[])[-half, 0, half] from dz in (float[])[-half, 0, half] let spot = feet + new Vector3(dx, 0, dz) where zone.Holds(spot) select spot];
                            if (spots.Length == 0 || spots.Any(ward.Burns)) cells.Cost(support.Cell, 50);
                        }
        }
    }
}
