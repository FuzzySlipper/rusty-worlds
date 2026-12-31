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

    /// <summary>
    /// What a grid has of a zone it keeps for as long as nothing has changed there. Whatever happens, one zone at a time and with the ground under them, it has the same cells as one
    /// that works everything out each time.
    /// </summary>
    [Theory]
    [InlineData(.25, null), InlineData(.5, null), InlineData(.5, 3), InlineData(.8, null)]
    public void They_are_what_they_would_be_if_worked_out_anew_after_each_change(double cell, int? keepsFor) => Bed.Run([], bed =>
    {
        ZoneKind tile = new("tile", Burns, ZoneShape.Box(new(3, 3), 4)), oil = new("oil", Burns, ZoneShape.Round(1.9f, 1.4f));
        Ward ward = new([Burns], zones: [tile, oil]);
        Dictionary<Zone, float> phases = [];
        ward.BurnsIn = (zone, feet) => MathF.Sin(feet.X * 2 + phases.GetValueOrDefault(zone)) + MathF.Cos(feet.Z * 1.7f - phases.GetValueOrDefault(zone)) > .3f;
        TestDoors doors = new(new Door(7, new(-.05f, 0, -1), new(.05f, 2.5f, 1), Shut: false));
        CellByCell anew = new(ward);
        WalkGrid listed = bed.Grid(1, Least, Most, cell, new ShutDoors(doors), anew), boxes = bed.Grid(2, Least, Most, cell, new ShutDoors(doors), new ZoneCells(ward.Zones, ward.Roster) { KeepsFor = keepsFor });
        Random random = new(13347);
        float R(float least, float most) => least + random.NextSingle() * (most - least);
        Zone Any() => ward.Zones.All[random.Next(ward.Zones.All.Length)];
        void Lay() => ward.Zones.Lay(random.Next(2) == 0 ? tile : oil, Place, new(MathF.Round(R(-9, 9)), 0, MathF.Round(R(-9, 9))), yaw: random.Next(2) == 0 ? 0 : R(-3, 3));
        for (int i = 0; i < 6; i++) Lay();
        HashSet<int> looks = [];
        for (int turn = 0; turn < 60; turn++)
        {
            Zone one = Any();
            switch (turn % 6)
            {
                case 0 or 3:
                    phases[one] = R(0, 6);
                    ward.Zones.Changed(one);
                    break;
                case 1:
                    // Not so far that the grids hear of it. It counts from the next change on, whosever that is.
                    ward.Zones.Move(one, one.At + new Vector3(.2f, 0, 0), one.Yaw);
                    ward.Zones.Move(Any(), new(R(-9, 9), 0, R(-9, 9)), R(-3, 3));
                    break;
                case 2:
                    ward.Zones.End(one);
                    Lay();
                    break;
                case 4:
                    // Something to climb that lies elsewhere than before, and once in a while all the ground anew, with a wall.
                    if (turn % 12 == 4) bed.Add(50, new(R(-9, 7), 0, R(-9, 7)), new Solid(default, new(R(1, 2), R(.1f, .3f), R(1, 2))));
                    else bed.Lay(Floor, new(new(R(-9, 0), 0, R(-9, 0)), new(R(1, 9), 3, R(1, 2))), new(new(R(-9, -5), 0, R(3, 5)), new(R(-3, 0), .2f, R(6, 9))));
                    foreach (WalkGrid grid in (WalkGrid[])[listed, boxes]) grid.Derive(Least, Most);
                    break;
                default:
                    doors.Shut(turn % 12 == 5);
                    break;
            }
            anew.Revision++;
            listed.Update();
            boxes.Update();
            Dictionary<PlanarNavCell, ulong> should = Costs(bed, listed), are = Costs(bed, boxes);
            Assert.True(should.Count == are.Count && should.All(cost => are.TryGetValue(cost.Key, out ulong other) && other == cost.Value), $"Something else lies there after change {turn}.");
            looks.Add(should.Values.Count(static cost => cost > 1));
        }
        Assert.True(looks.Count > 20, $"It looked {looks.Count} ways only.");
    });

    /// <summary>
    /// A game's fire has cubes with edges of its own. The edge between two cells of .4 m comes out a hair lower from one side than from the other, and a cube may end between the two. Then
    /// the game says something else for each, and neither cell may go by what was said to the other.
    /// </summary>
    [Theory]
    [InlineData(.3), InlineData(.4), InlineData(.5), InlineData(.8)]
    public void They_are_the_same_where_a_cube_ends_on_the_edge_of_a_cell(double cell) => Bed.Run([], bed =>
    {
        bed.Lay(Floor);
        ZoneKind tile = new("tile", Burns, ZoneShape.Box(new(5, .5f), 4));
        ulong id = 0;
        for (int i = -32; i < 32; i++)
        {
            float from = i * .125f;
            Ward ward = new([Burns], zones: [tile]) { Burns = feet => feet.X >= from && feet.X < from + .125f };
            ward.Zones.Lay(tile, Place, default);
            Vector3 least = new(-5, -1, -1), most = new(5, 2, 1);
            WalkGrid listed = bed.Grid(++id, least, most, cell, new CellByCell(ward)), boxes = bed.Grid(++id, least, most, cell, new ZoneCells(ward.Zones, ward.Roster));
            Assert.Equal(Costs(bed, listed), Costs(bed, boxes));
        }
    });

    /// <summary>A game's own fire is dear to ask. Eight that burn side by side, as the tiles of a burning house do, are asked about where something has changed, and once at each spot.</summary>
    [Fact]
    public void The_game_is_asked_only_about_the_zone_that_changed_and_once_about_each_spot() => Bed.Run([], bed =>
    {
        ZoneKind tile = new("tile", Burns, ZoneShape.Box(new(3, 3), 4));
        Ward ward = new([Burns], zones: [tile]);
        List<(Zone Zone, Vector3 Feet)> asked = [];
        float reach = .8f;
        ward.BurnsIn = (zone, feet) =>
        {
            asked.Add((zone, feet));
            return Vector3.Distance(feet, zone.At) < reach;
        };
        Zone[] zones = [.. Enumerable.Range(0, 8).Select(i => ward.Zones.Lay(tile, Place, new(i % 4 * 4 - 6, 0, i / 4 * 4 - 2)))];
        WalkGrid grid = bed.Grid(1, Least, Most, .5, new ZoneCells(ward.Zones, ward.Roster) { KeepsFor = null });
        int all = Asked(zones);
        // Fourteen cells each way have 27 edges and middles each way within the zone's shape, where nine for every cell would be 1,764.
        Assert.InRange(all, 8 * 500, 8 * 27 * 27);

        reach = 1.6f;
        ward.Zones.Changed(zones[2]);
        Assert.True(grid.Update());
        Assert.InRange(Asked(zones[2]), 1, 27 * 27);

        // The Engine derives the same ground again, and then a step lies under the last.
        grid.Derive(Least, Most);
        Assert.Equal(0, Asked());
        bed.Lay(Floor, new(new(7.5f, 0, 3), new(9, .2f, 5)));
        grid.Derive(Least, Most);
        Assert.InRange(Asked(zones[7]), 1, 27 * 27 * 2);

        ward.Zones.End(zones[0]);
        grid.Update();
        Assert.Equal(0, Asked());

        int Asked(params Zone[] about)
        {
            int count = asked.Count;
            Assert.Equal(about.Order(Comparer<Zone>.Create(static (one, other) => one.Number.CompareTo(other.Number))), asked.Select(static one => one.Zone).Distinct());
            Assert.Equal(count, asked.Select(static one => (one.Zone, MathF.Round(one.Feet.X, 2), one.Feet.Y, MathF.Round(one.Feet.Z, 2))).Distinct().Count());
            asked.Clear();
            return count;
        }
    });

    /// <summary>Heat creeps on where the game has said nothing. Each zone has its turn, so none goes on for longer than it may with the edge that it had.</summary>
    [Fact]
    public void One_that_nothing_is_said_of_is_worked_out_anew_after_a_while() => Bed.Run([], bed =>
    {
        ZoneKind tile = new("tile", Burns, ZoneShape.Box(new(1.4f, 1.4f), 4));
        Ward ward = new([Burns], zones: [tile]);
        List<Zone> asked = [];
        float reach = .4f;
        ward.BurnsIn = (zone, feet) =>
        {
            if (asked.Count == 0 || asked[^1] != zone) asked.Add(zone);
            return Vector3.Distance(feet, zone.At) < reach;
        };
        Zone[] zones = [.. Enumerable.Range(0, 10).Select(i => ward.Zones.Lay(tile, Place, new(i % 5 * 4 - 8, 0, i / 5 * 4 - 2)))];
        WalkGrid grid = bed.Grid(1, Least, Most, .5, new ZoneCells(ward.Zones, ward.Roster) { KeepsFor = 3 });
        int before = Costs(bed, grid).Values.Count(static cost => cost > 1);
        reach = 1.3f;
        HashSet<Zone> had = [];
        for (int laying = 0; laying < 3; laying++)
        {
            asked.Clear();
            ward.Zones.Changed(zones[0]);
            grid.Update();
            // The one that has changed, and a third of the ten.
            Assert.Equal(5, asked.Count);
            had.UnionWith(asked);
        }
        Assert.Equal(10, had.Count);
        WalkGrid anew = bed.Grid(2, Least, Most, .5, new CellByCell(ward));
        Dictionary<PlanarNavCell, ulong> now = Costs(bed, grid);
        Assert.Equal(Costs(bed, anew), now);
        Assert.True(now.Values.Count(static cost => cost > 1) > before);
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
        public ulong Revision { get; internal set; } = 1;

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
                            if (spots.Length == 0 || spots.Any(spot => ward.BurnsIn?.Invoke(zone, spot) ?? ward.Burns(spot))) cells.Cost(support.Cell, 50);
                        }
        }
    }
}
