using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// No body stands in a shut door. Its leaf closes the ground a wall in its place would, and no step takes a walker into
/// it: come up to it in a crowd, sent to a point beside it, or closing in on and circling someone with their back to it,
/// who is reached all the same. Each case runs with the walkers put where they are told and pushed there as bodies.
/// </summary>
public sealed class ShutDoorTests
{
    private const float Seconds = 1f / 60, Stride = Bed.Speed * Seconds, HalfWidth = .7f, HalfThick = .05f;
    // A pushed body is held off by the leaf itself, and by the Engine's own tolerance.
    private const float Touching = .005f;
    private static readonly Vector3 Min = new(-8, -2, -8), Max = new(8, 4, 8);

    private static readonly Solid Floor = new(new(-20, -1, -20), new(20, 0, 20));

    // A wall across the floor at z 0 with a doorway 1.4 m wide.
    private static readonly Solid[] Wall = [new(new(-20, 0, -.2f), new(-HalfWidth, 3, .2f)), new(new(HalfWidth, 0, -.2f), new(20, 3, .2f))];

    // The Engine leads along x first, so this door stands across that. It is as thick as its wall, and people stand close before it.
    private static readonly Solid[] ThinWall = [new(new(-HalfThick, 0, -20), new(HalfThick, 3, -HalfWidth)), new(new(-HalfThick, 0, HalfWidth), new(HalfThick, 3, 20))];
    private static readonly Door ThinLeaf = new(7, new(-HalfThick, 0, -HalfWidth), new(HalfThick, 2.5f, HalfWidth), Shut: true);

    // A body that reaches further than the capsule its grid was derived for, as an authored one does.
    private static readonly BodySize Wide = new(.4f, 1.8f);

    private static Door Leaf(float z, bool shut = true) => new(7, new(-HalfWidth, 0, z - HalfThick), new(HalfWidth, 2.5f, z + HalfThick), shut);

    /// <summary>
    /// A door closes the cells a wall in its place would and no others, wherever its leaf lies across them and however its
    /// house is turned, and no route goes through it.
    /// </summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(.4)]
    [InlineData(.5)]
    [InlineData(.8)]
    public void A_shut_door_closes_the_ground_a_wall_in_its_place_would(double cell) => Bed.Run([], bed =>
    {
        foreach (float turn in new[] { 0, .5f, 1.35f })
            for (float z = -.193f; z < .2f; z += turn == 0 ? .031f : .13f)
            {
                Quaternion turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -turn);
                Door leaf = Leaf(z), its = leaf with { Turn = turn };
                Vector3 aside = Vector3.Transform(new(0, 0, z), turned) - new Vector3(0, 0, z), front = Vector3.Transform(new(0, 0, 4), turned);
                TestDoors doors = new(its with { Min = its.Min + aside, Max = its.Max + aside });
                bed.Lay(Floor);
                bed.Stand(turned, [.. Wall, new(leaf.Min, leaf.Max)]);
                HashSet<(long X, long Z)> beside = Open(bed.Grid(2, Min, Max, cell));
                bed.Lay(Floor);
                bed.Stand(turned, Wall);
                WalkGrid grid = bed.Grid(1, Min, Max, cell, new ShutDoors(doors));
                HashSet<(long X, long Z)> open = Open(grid);
                Assert.True(open.SetEquals(beside), $"With the leaf at {z}, turned by {turn}, a wall would close {string.Join(", ", open.Except(beside))} too, and leave {string.Join(", ", beside.Except(open))} open.");
                Assert.False(grid.Joined(front, -front, 20_000) || grid.Joined(-front, front, 20_000), $"A route goes through the leaf at {z}, turned by {turn}.");
                doors.Set(7, shut: false);
                grid.Update();
                Assert.True(grid.Joined(front, -front, 20_000), $"No route goes through the doorway at {z}, turned by {turn}.");
            }
    });

    /// <summary>
    /// The grid knows nothing of the door here, so only the leaf itself stops anybody, however long their stride. One of exactly the
    /// body's radius ends on the face of the leaf from where the body is held off it. One the door has shut on comes out of it.
    /// </summary>
    [Theory]
    [InlineData(.25f, .25f)]
    [InlineData(.3f, .3f)]
    [InlineData(.4f, .4f)]
    [InlineData(.3f, .1f)]
    [InlineData(.3f, .15f)]
    [InlineData(.3f, .299f)]
    [InlineData(.3f, .301f)]
    [InlineData(.3f, .9f)]
    public void No_stride_goes_through_a_shut_door(float radius, float stride) => Bed.Run(Wall, bed =>
    {
        bed.Grid(1, Min, Max, .5);
        BodySize body = new(radius, 1.8f);
        // Whether a stride just reaches the leaf hangs on how its numbers are rounded, so the leaf hangs in many places.
        for (float hangs = -.15f; hangs <= .15f; hangs += .0137f)
        {
            Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, new ShutDoors(new TestDoors(Leaf(hangs))))), new WalkRules());
            foreach (float side in new[] { -1f, 1f })
                for (float from = .8f; from < 1.6f; from += .1f)
                {
                    Figure figure = new(1, new(.1f, 0, side * from), body);
                    for (ulong step = 1; step <= 40; step++)
                    {
                        figure.Place(ways.Step(figure.Walker, new WalkRequest(new(.1f, 0, side * -3), stride, Seconds, [1], 8192, step)));
                        float off = (figure.Feet.Z - hangs) * side - HalfThick;
                        Assert.True(off >= radius - .001f, $"With the leaf at {hangs}, from {from:0.0} m on side {side}, step {step} ended {off:0.000} m from it.");
                    }
                }
            // In the leaf itself, on either side of its middle and on its very faces.
            foreach (float at in new[] { -HalfThick, -.02f, .02f, HalfThick })
            {
                Figure caught = new(1, new(0, 0, hangs + at), body);
                for (ulong step = 1; step <= 60; step++) caught.Place(ways.Step(caught.Walker, new WalkRequest(new(0, 0, MathF.Sign(at) * 3), stride, Seconds, [1], 8192, step)));
                Assert.True(caught.Feet.Z * MathF.Sign(at) > 1, $"One the door at {hangs} shut on at {at} got no further out than {caught.Feet.Z:0.00}.");
            }
        }
    });

    /// <summary>
    /// A gate shuts on whoever is on their way through its house: a wall now, whose cells the first grid closes at once. The second
    /// still has the way through, until it is derived again. They walk out on their own side, and don't stand at the gate.
    /// </summary>
    [Theory]
    [InlineData(.5, false)]
    [InlineData(1, false)]
    [InlineData(.5, true)]
    [InlineData(1, true)]
    public void Someone_a_gate_shuts_on_walks_out_on_their_own_side_though_a_later_grid_still_has_the_way_through(double cell, bool pushed) => Bed.Run([], bed =>
    {
        Solid[] house = [new(new(-20, 0, -4), new(-1.6f, 3, 4)), new(new(1.6f, 0, -4), new(20, 3, 4))];
        for (float at = -3.6f; at <= 3.6f; at += .4f)
        {
            if (MathF.Abs(at) < .7f) continue;
            TestDoors doors = new(new Door(7, new(-1.6f, 0, -.3f), new(1.6f, 3, .3f), Shut: false));
            bed.Lay([Floor, .. house]);
            WalkGrid first = bed.Grid(1, Min, Max, cell, new ShutDoors(doors));
            bed.Grid(2, Min, Max, 1);
            Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { Backoff = new(8, 64) });
            Figure figure = new(1, new(.2f, 0, at), Bed.Person);
            doors.Set(7, shut: true);
            bed.Lay([Floor, .. house, new(new(-1.6f, 0, -.3f), new(1.6f, 3, .3f))]);
            first.Update();
            ulong step = 0;
            // First they want through it, and then back.
            foreach (float side in new[] { -MathF.Sign(at), MathF.Sign(at) })
            {
                WalkStep next = default;
                for (int i = 0; i < 400; i++)
                {
                    next = ways.Step(figure.Walker, new WalkRequest(new(0, 0, side * 7), Stride, Seconds, [1, 2], 4096, ++step));
                    if (pushed) figure.Push(bed, next, Seconds);
                    else figure.Place(next);
                    Assert.True(figure.Feet.Z * at > 0, $"From {at} it went through the gate to {figure.Feet}.");
                }
                bool through = side * at < 0;
                Assert.Equal(through ? NavigationPathOutcome.NoPath : NavigationPathOutcome.Reached, next.Route);
                Assert.True(through || MathF.Abs(figure.Feet.Z - side * 7) < .3f, $"From {at} it got no further than {figure.Feet}.");
            }
        }
    });

    /// <summary>
    /// Round the corner of a wall a walker comes through a cell with no way on, and keeps to the way it was on. A door that shuts
    /// across that way just then ends it: the walker goes round by the other side of the leaf, and doesn't stand before it.
    /// </summary>
    [Fact]
    public void A_door_that_shuts_across_the_way_round_a_corner_holds_nobody_there() =>
        Bed.Run([new(new(1.529f, 0, -4.802f), new(3.061f, 3, -2.729f))], bed =>
        {
            Vector3 from = new(4.41f, 0, -4.069f), to = -from, middle = new(2.912f, 0, -2.124f), half = new(.8f, 0, .05f);
            TestDoors doors = new(new Door(7, middle - half, middle + half + Vector3.UnitY * 2.5f, Shut: false));
            ShutDoors shut = new(doors);
            WalkGrid grid = bed.Grid(1, Min, Max, .8, Bed.Person, corners: true, shut);
            Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { Backoff = new(8, 64) });
            Figure figure = new(1, from, Bed.Person);
            for (int step = 1; step <= 700; step++)
            {
                if (step == 42)
                {
                    doors.Set(7, shut: true);
                    grid.Update();
                }
                figure.Place(ways.Step(figure.Walker, new WalkRequest(to, Stride, Seconds, [1], 8192, (ulong)step)));
            }
            Assert.True(Figures.Planar(figure.Feet - to) < .3f, $"It stands at {figure.Feet}, the leaf at {middle}.");
        });

    /// <summary>What a door closes never cuts off a passage as narrow as 1 m with the door in its side.</summary>
    [Theory]
    [InlineData(.5)]
    [InlineData(.8)]
    [InlineData(1)]
    public void A_passage_along_a_shut_door_stays_open(double cell)
    {
        for (float x = 0; x < (float)cell; x += .1f)
            foreach (float setIn in new[] { 0, .05f })
            {
                float west = x - .5f, east = x + .5f;
                Bed.Run([new(new(west - .2f, 0, -9), new(west, 3, 9)), new(new(east, 0, -9), new(east + .2f, 3, -HalfWidth)), new(new(east, 0, HalfWidth), new(east + .2f, 3, 9))], bed =>
                {
                    Door leaf = new(7, new(east + setIn, 0, -HalfWidth), new(east + setIn + 2 * HalfThick, 2.5f, HalfWidth), true);
                    WalkGrid grid = bed.Grid(1, new(-6, -2, -10), new(6, 4, 10), cell, new ShutDoors(new TestDoors(leaf)));
                    Assert.Equal(1, grid.Solids);
                    Assert.Equal(NavigationPathOutcome.Reached, bed.Engine.Spatial.EvaluateNavigationWaypoint(
                        new NavigationStepRequest(bed.Session, new(x, 0, 6), new(x, 0, -6), Stride, 8192, 1)).Outcome);
                });
            }
    }

    [Theory]
    [InlineData(.25, 0, false)]
    [InlineData(.25, .1f, false)]
    [InlineData(.5, 0, false)]
    [InlineData(.5, .1f, false)]
    [InlineData(.25, .1f, true)]
    [InlineData(.5, 0, true)]
    public void A_crowd_come_up_to_a_shut_door_stands_clear_of_it(double cell, float z, bool pushed) => Bed.Run(Wall, bed =>
    {
        Door leaf = Leaf(z);
        ShutDoors shut = new(new TestDoors(leaf));
        bed.Grid(1, Min, Max, cell, shut);
        Figures crowd = new([.. Enumerable.Range(0, 6).Select(i => new Figure((ulong)i + 1, new(i % 3 - 1, 0, 4 + i / 3), i == 1 ? Wide : Bed.Person))]);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { KeepApart = new BodiesApart(crowd, new()), Backoff = new(8, 64) });
        for (ulong step = 1; step <= 600; step++)
            foreach (Figure figure in crowd.All)
            {
                Go(bed, figure, ways.Step(figure.Walker, To(new(0, 0, -5), step)), pushed, leaf);
                AssertClear(figure, leaf, step, pushed);
            }
        Assert.True(crowd.All.Min(figure => Room(figure.Feet, figure.Body, leaf)) < (float)cell, $"None came up to the door: {crowd.Where()}");
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void One_sent_to_a_point_right_beside_a_shut_door_stops_as_near_as_its_body_fits(bool wide, bool pushed) => Bed.Run(Wall, bed =>
    {
        foreach (double cell in new[] { .25, .5 })
            for (float beside = .1f; beside < .7f; beside += .06f)
            {
                Door leaf = Leaf(.1f);
                ShutDoors shut = new(new TestDoors(leaf));
                bed.Grid(1, Min, Max, cell, shut);
                Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { Backoff = new(8, 64) });
                Figure figure = new(1, new(.3f, 0, 4), wide ? Wide : Bed.Person);
                Vector3 goal = new(.1f, 0, leaf.Max.Z + beside);
                WalkStep next = default;
                for (ulong step = 1; step <= 200; step++)
                {
                    next = ways.Step(figure.Walker, To(goal, step));
                    Go(bed, figure, next, pushed, leaf);
                    AssertClear(figure, leaf, step, pushed);
                }
                // One that is pushed never stops quite where it is told.
                if (!pushed) Assert.Equal(WalkKind.Stay, next.Kind);
                Assert.True(Figures.Planar(figure.Feet - goal) <= MathF.Max(0, figure.Body.Radius - beside) + (float)cell, $"Sent to {goal}, it stopped at {figure.Feet}.");
            }
    });

    /// <summary>Someone in a cell that the door closes is gone up to. A mere spot there is given up, so that one who flees tries another.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_refuge_right_beside_a_shut_door_is_told_to_have_no_way(bool keeps) => Bed.Run(Wall, bed =>
    {
        Door leaf = Leaf(.1f);
        ShutDoors shut = new(new TestDoors(leaf));
        WalkGrid grid = bed.Grid(1, Min, Max, .5, shut);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules());
        Walker walker = new Figure(1, new(.3f, 0, 4), Bed.Person).Walker;
        Vector3 refuge = new(.1f, 0, leaf.Max.Z + .1f);
        WalkRequest someone = To(refuge, 1) with { Route = keeps ? new WalkRoute(grid, drift: .5f) : null };
        Assert.True(ways.Step(walker, someone).Joined);
        Assert.Equal(NavigationPathOutcome.GoalBlocked, ways.Step(walker, someone with { ToSpot = true, Step = 2 }).Route);
        PursuitMemory memory = default;
        PursuitOrder flees = new(PursuitMove.Flee, null) { Refuge = refuge, BlockedAfter = 2 };
        Pursuit pursuit = new(ways);
        for (ulong step = 3; step <= 4; step++)
            Assert.Equal(step == 3 ? PursuitState.Flee : PursuitState.Blocked, pursuit.Step(walker, ref memory, null, flees, new Gait(Stride, Seconds, [1], 4096, step) { Route = someone.Route }).State);
    });

    /// <summary>
    /// A second grid that knows nothing of the door has a way through it, where the first ends. One that flees there is told at the door that
    /// there is none, and goes on being told. Someone behind it is still gone up to.
    /// </summary>
    [Theory]
    [InlineData(.3f, false)]
    [InlineData(.3f, true)]
    [InlineData(.99f, false)]
    [InlineData(.99f, true)]
    public void One_that_flees_through_a_shut_door_its_grid_does_not_know_is_told_so_before_it(float radius, bool keeps) => Bed.Run(Wall, bed =>
    {
        BodySize body = new(radius, 1.8f) { WalksIn = radius > Bed.Person.Radius ? Bed.Person.Radius : null };
        Vector3 behind = new(.1f, 0, -5);
        foreach (double cell in new[] { .5, .8, 1 })
            foreach (float at in new[] { -.1f, 0, .1f })
            {
                ShutDoors shut = new(new TestDoors(Leaf(at)));
                WalkGrid first = bed.Grid(1, Min with { Z = -.8f }, Max, .8, shut);
                bed.Grid(2, Min, Max, cell);
                Assert.True(Flees(before: 150), $"With cells of {cell} and the leaf at {at} it stands before the door and isn't told.");
                Assert.Equal(PursuitState.Chase, Goes(new PursuitOrder(PursuitMove.Chase, 1), new Quarry(2, behind, .3f, Noticed: true, InSight: false, 9), 150).Last());

                bool Flees(int before) => Goes(new(PursuitMove.Flee, null) { Refuge = behind, BlockedAfter = 4 }, null, before + 60).Skip(before).Count(state => state == PursuitState.Blocked) > 30;

                IEnumerable<PursuitState> Goes(PursuitOrder order, Quarry? quarry, int steps)
                {
                    WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, shut));
                    Pursuit pursuit = new(new Wayfinder(ground, new WalkRules { Backoff = new(8, 64) }));
                    Figure figure = new(1, new(.3f, 0, 4), body);
                    PursuitMemory memory = default;
                    WalkRoute? route = keeps ? new(first, drift: .5f) : null;
                    List<PursuitState> states = [];
                    for (ulong step = 1; step <= (ulong)steps; step++)
                    {
                        PursuitStep next = pursuit.Step(figure.Walker, ref memory, quarry, order, new Gait(Stride, Seconds, [1, 2], 4096, step) { Route = route });
                        figure.Place(next.Walk);
                        states.Add(next.State);
                    }
                    Assert.True(figure.Feet.Z is > 0 and < 2.2f, $"It stands at {figure.Feet}.");
                    return states;
                }
            }
    });

    /// <summary>
    /// A spot before a shut door that the grid doesn't know, with room for all of a wide body. The way there may lead towards the door for a cell
    /// and then aside. It isn't told that there is none.
    /// </summary>
    [Theory]
    [InlineData(.3f, false)]
    [InlineData(.3f, true)]
    [InlineData(.45f, false)]
    [InlineData(.45f, true)]
    [InlineData(.99f, false)]
    [InlineData(.99f, true)]
    public void One_that_goes_to_a_spot_before_a_shut_door_its_grid_does_not_know_arrives(float radius, bool keeps) =>
        Bed.Run(ThinWall, bed =>
    {
        BodySize body = new(radius, 1.8f) { WalksIn = radius > Bed.Person.Radius ? Bed.Person.Radius : null };
        ShutDoors shut = new(new TestDoors(ThinLeaf));
        List<string> not = [];
        foreach (double cell in new[] { .5, .8, 1 })
        {
            WalkGrid grid = bed.Grid(1, Min, Max, cell);
            for (float room = radius + .1f; room < radius + .9f; room += .1f)
                foreach (Vector3 from in new Vector3[] { new(4, 0, 0), new(radius + .3f, 0, -2), new(radius + .7f, 0, 1.7f), new(radius + 1.1f, 0, -1.2f), new(radius + .5f, 0, 2.6f) })
                    foreach (float aside in new[] { -.3f, .2f })
                    {
                        Vector3 spot = new(HalfThick + room, 0, aside);
                        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { Backoff = new(8, 64) });
                        Figure figure = new(1, from, body);
                        WalkRoute? route = keeps ? new(grid, drift: .5f) : null;
                        for (ulong step = 1; step <= 200; step++) figure.Place(ways.Step(figure.Walker, To(spot, step) with { ToSpot = true, Route = route }));
                        if (Figures.Planar(figure.Feet - spot) > .1f) not.Add($"cells {cell}, from {from} to {spot}: at {figure.Feet}");
                    }
        }
        Assert.True(not.Count == 0, $"{not.Count} don't arrive:\n{string.Join("\n", not.Take(12))}");
    });

    /// <summary>One of .45 m that walks in .25 m, on cells of .8 m: it arrives .75 m before the door, and is told that a spot across it has no way.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_that_walks_in_less_than_its_body_is_told_of_a_spot_behind_the_door_and_not_before_it(bool keeps) => Bed.Run(ThinWall, bed =>
    {
        BodySize body = new(.45f, 1.8f) { WalksIn = .25f };
        ShutDoors shut = new(new TestDoors(ThinLeaf));
        WalkGrid grid = bed.Grid(1, Min, Max, .8, new BodySize(.25f, 1.8f));
        (Vector3 before, NavigationPathOutcome arrives) = Goes(new(.75f, 0, -.3f));
        Assert.True(Figures.Planar(before - new Vector3(.75f, 0, -.3f)) < .1f, $"It stands at {before}.");
        Assert.Equal(NavigationPathOutcome.Reached, arrives);
        (Vector3 held, NavigationPathOutcome told) = Goes(new(-2, 0, -.3f));
        Assert.True(held.X is > HalfThick and < 2, $"It stands at {held}.");
        Assert.Equal(NavigationPathOutcome.GoalBlocked, told);

        (Vector3 Feet, NavigationPathOutcome Route) Goes(Vector3 spot)
        {
            Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { Backoff = new(8, 64) });
            Figure figure = new(1, new(4, 0, .3f), body);
            WalkRoute? route = keeps ? new(grid, drift: .5f) : null;
            WalkStep last = default;
            for (ulong step = 1; step <= 300; step++) figure.Place(last = ways.Step(figure.Walker, To(spot, step) with { ToSpot = true, Route = route }));
            return (figure.Feet, last.Route);
        }
    });

    [Theory]
    [InlineData(PursuitMove.Chase, false, false)]
    [InlineData(PursuitMove.Chase, true, false)]
    [InlineData(PursuitMove.Strafe, false, false)]
    [InlineData(PursuitMove.Chase, false, true)]
    [InlineData(PursuitMove.Chase, true, true)]
    [InlineData(PursuitMove.Strafe, false, true)]
    public void Someone_with_their_back_to_a_shut_door_is_reached_by_attackers_who_keep_out_of_it(PursuitMove move, bool turns, bool pushed) => Bed.Run(Wall, bed =>
    {
        foreach (double cell in new[] { .25, .5, .8 })
            for (float back = .31f; back < .8f; back += .08f)
            {
                Door leaf = Leaf(.1f);
                ShutDoors shut = new(new TestDoors(leaf));
                bed.Grid(1, Min, Max, cell, shut);
                Vector3 target = new(0, 0, leaf.Max.Z + back);
                Figures pack = new([.. Enumerable.Range(0, turns ? 4 : 1).Select(i => new Figure((ulong)i + 1, new(i - 1.5f, 0, 5), Bed.Person))]);
                Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { KeepApart = new BodiesApart(pack, new()), Backoff = new(8, 64) });
                Pursuit pursuit = Taking(ways, turns);
                PursuitMemory[] memories = new PursuitMemory[pack.Count];
                int[] struck = new int[pack.Count];
                for (ulong step = 1; step <= 400; step++)
                    for (int i = 0; i < pack.Count; i++)
                    {
                        Figure figure = pack.All[i];
                        float distance = Figures.Planar(figure.Feet - target);
                        PursuitMove now = distance <= 1 ? move : PursuitMove.Chase;
                        PursuitStep next = pursuit.Step(figure.Walker, ref memories[i], new Quarry(100, target, .3f, Noticed: true, InSight: true, distance),
                            new PursuitOrder(now, 1.2f) { TakesTurn = turns, Aside = .5f, Side = step % 200 < 100 ? 1 : -1 }, new Gait(Stride, Seconds, [1], 4096, step));
                        if (next.StrikeDue) struck[i]++;
                        // One in reach strikes; to circle, it comes nearer than that.
                        if (move == PursuitMove.Strafe && now == PursuitMove.Chase && next.StrikeDue)
                            next = next with { Walk = ways.Step(figure.Walker, To(target, step)) };
                        Go(bed, figure, next.Walk, pushed, leaf);
                        AssertClear(figure, leaf, step, pushed);
                    }
                Assert.True(struck.Count(strikes => strikes > 30) >= (turns ? 2 : 1), $"Backed {back} from the door on cells of {cell}, they struck {string.Join(", ", struck)}: {pack.Where()}");
            }
    });

    [Theory]
    [InlineData(.25, false)]
    [InlineData(.5, false)]
    [InlineData(.8, false)]
    [InlineData(.25, true)]
    [InlineData(.8, true)]
    public void Someone_right_against_the_far_side_of_a_shut_door_draws_attackers_up_to_it_and_no_further(double cell, bool pushed) => Bed.Run(Wall, bed =>
    {
        Door leaf = Leaf(.1f);
        ShutDoors shut = new(new TestDoors(leaf));
        bed.Grid(1, Min, Max, cell, shut);
        Vector3 target = new(0, 0, leaf.Min.Z - .31f);
        Figures pack = new([.. Enumerable.Range(0, 4).Select(i => new Figure((ulong)i + 1, new(i - 1.5f, 0, 5), Bed.Person))]);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { KeepApart = new BodiesApart(pack, new()), Backoff = new(8, 64) });
        Pursuit pursuit = Taking(ways, turns: true);
        PursuitMemory[] memories = new PursuitMemory[pack.Count];
        for (ulong step = 1; step <= 400; step++)
            for (int i = 0; i < pack.Count; i++)
            {
                Figure figure = pack.All[i];
                bool clear = !ways.Ground.Barriers.Stops(Reaching.Look, figure.Feet + Vector3.UnitY, target + Vector3.UnitY);
                PursuitStep next = pursuit.Step(figure.Walker, ref memories[i], new Quarry(100, target, .3f, Noticed: true, clear, Figures.Planar(figure.Feet - target)),
                    new PursuitOrder(PursuitMove.Chase, 1.2f) { TakesTurn = true }, new Gait(Stride, Seconds, [1], 4096, step));
                Assert.False(next.StrikeDue);
                Go(bed, figure, next.Walk, pushed, leaf);
                AssertClear(figure, leaf, step, pushed);
                Assert.True(figure.Feet.Z > leaf.Max.Z, $"It went through the door to {figure.Feet}.");
            }
        Assert.True(pack.All.Min(figure => Room(figure.Feet, figure.Body, leaf)) < cell, $"None came up to the door: {pack.Where()}");
    });

    /// <summary>Only a cell the door alone closes is got round: nobody comes to the water's edge for someone in it because a door is near.</summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(.5)]
    [InlineData(.8)]
    public void Someone_in_closed_water_beside_a_shut_door_draws_no_one_nearer_than_with_no_door(double cell) => Bed.Run(Wall, bed =>
    {
        Door leaf = Leaf(.1f);
        // Water over the door's own cells too, a narrow strip of it there, and only beyond them.
        foreach ((float from, float to) in new[] { (.2f, 2.6f), (.2f, .7f), (1.25f, 2.6f) })
        {
            float first = MathF.Floor(from / (float)cell) * (float)cell, last = (MathF.Floor(to / (float)cell) + 1) * (float)cell;
            ShutDoors shut = new(new TestDoors(leaf));
            bed.Grid(1, Min, Max, cell, shut, new Patch(new(-7, 0, from), new(7, 1, to)) { Closed = true });
            Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules());
            Vector3 stands = new(.3f, 0, 5);
            for (float back = .31f; back < 2; back += .1f)
            {
                if (leaf.Max.Z + back <= first || leaf.Max.Z + back >= last) continue;
                WalkStep next = ways.Step(new(1, stands, 0, Bed.Person), To(new(0, 0, leaf.Max.Z + back), 1));
                Assert.Equal((WalkKind.Stay, stands, NavigationPathOutcome.GoalBlocked), (next.Kind, next.Feet, next.Route));
            }
        }
    });

    /// <summary>On large cells the leaf cuts a cell in two that stays open, and the Engine has the walker stand in the other half of it.</summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(.5)]
    [InlineData(.8)]
    public void One_a_door_did_shut_on_gets_clear_of_it_on_its_own_side_a_stride_at_a_time(double cell) => Bed.Run([], bed =>
    {
        foreach (float lies in new[] { 0, .2f, .4f, .6f })
        {
            Vector3 there = new(0, 0, lies);
            bed.Lay([Floor, .. Wall.Select(wall => new Solid(wall.Min + there, wall.Max + there))]);
            Door leaf = Leaf(lies);
            ShutDoors shut = new(new TestDoors(leaf));
            WalkGrid grid = bed.Grid(1, Min, Max, cell, shut);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, shut));
            foreach (float off in new[] { -.15f, -.06f, .06f, .15f })
                foreach (float to in new[] { -5, 5 })
                {
                    Wayfinder ways = new(ground, new WalkRules { WayOut = new NearestOut(ground, [grid], new(4, 1.5f)) });
                    Figure figure = new(1, there + new Vector3(.1f, 0, off), Bed.Person);
                    for (ulong step = 1; step <= 60; step++)
                    {
                        Vector3 before = figure.Feet;
                        float room = Room(before, figure.Body, leaf);
                        figure.Place(ways.Step(figure.Walker, To(new(0, 0, to), step)));
                        // The Engine rounds a route's next point to a millimetre.
                        Assert.True((figure.Feet.Z - lies) * off > 0 && Figures.Planar(figure.Feet - before) <= Stride + .001f, $"It went from {before} to {figure.Feet}, with the leaf at {lies}.");
                        Assert.True(Room(figure.Feet, figure.Body, leaf) >= MathF.Min(0, room) - .001f, $"It went back into the door at {figure.Feet}.");
                    }
                    AssertClear(figure, leaf, 60);
                }
        }
    });

    /// <summary>On large cells the leaf cuts a cell in two, and somebody small stands in the half that is closed to them. That is still their own side.</summary>
    [Theory]
    [InlineData(.8)]
    [InlineData(1)]
    public void Somebody_small_right_beside_a_shut_door_goes_round_to_its_other_side_and_is_come_for_on_theirs(double cell) => Bed.Run([], bed =>
    {
        BodySize small = new(.2f, 1.8f);
        for (int tenth = 0; tenth < cell * 10; tenth++)
        {
            float lies = tenth / 10f;
            // The way round is through a gap in the wall, 4 m along.
            bed.Lay([Floor, new(new(-20, 0, lies - .2f), new(-HalfWidth, 3, lies + .2f)), new(new(HalfWidth, 0, lies - .2f), new(4, 3, lies + .2f)), new(new(5.4f, 0, lies - .2f), new(20, 3, lies + .2f))]);
            ShutDoors shut = new(new TestDoors(Leaf(lies)));
            WalkGrid grid = bed.Grid(1, Min, Max, cell, small, shut);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, shut));
            foreach (int side in new[] { -1, 1 })
                foreach (float gap in new[] { .001f, .05f, .1f })
                {
                    Vector3 beside = new(-.1f, 0, lies + side * (HalfThick + small.Radius + gap)), beyond = new(0, 0, lies - side * 3);
                    foreach ((Vector3 from, Vector3 to) in new[] { (beside, beyond), (beyond, beside) })
                    {
                        Wayfinder ways = new(ground, new WalkRules { WayOut = new NearestOut(ground, [grid], new(6, 1)), Footing = new Footing(ground, [grid], new(6, 1), within: 1, againAfter: 600), Backoff = new(8, 64) });
                        Figure figure = new(1, from, small);
                        for (ulong step = 1; step <= 300; step++)
                        {
                            Vector3 before = figure.Feet;
                            WalkStep next = ways.Step(figure.Walker, To(to, step));
                            if (next.Kind != WalkKind.Straight) figure.Place(next);
                            Assert.False((before.Z - lies) * (figure.Feet.Z - lies) < 0 && MathF.Abs(figure.Feet.X) < HalfWidth, $"It went through the door at {figure.Feet}.");
                        }
                        Assert.True((figure.Feet.Z - lies) * (to.Z - lies) > 0 && Figures.Planar(figure.Feet - to) < cell, $"From {from} to {to} it ended at {figure.Feet}, with the door at {lies}.");
                    }
                }
        }
    });

    private static Pursuit Taking(Wayfinder ways, bool turns) => new(ways, turns ? new MeleeCircle(new(Slots: 3, Gap: .1f, WaitMargin: .6f, Approach: 2, KeepPace: .75f, PatienceSeconds: 4),
        (quarry, place, radius) => ways.Reaches(quarry.Feet, place, new(radius, Bed.Person.Height), [1])) : null);

    private static WalkRequest To(Vector3 goal, ulong step) => new(goal, Stride, Seconds, [1], 4096, step);

    private static void Go(Bed bed, Figure figure, WalkStep step, bool pushed, Door leaf)
    {
        if (!pushed) figure.Place(step);
        else figure.Push(bed, step, Seconds, new[] { new CharacterObstacle(leaf.Key, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), leaf.Min, leaf.Max, true, Vector3.Zero, Vector3.Zero) });
    }

    // Pushed, every body is the capsule the Engine moves, however far it reaches.
    private static void AssertClear(Figure figure, Door leaf, ulong step, bool pushed = false)
    {
        float room = Room(figure.Feet, pushed ? Bed.Person : figure.Body, leaf);
        Assert.True(room >= -Touching, $"{figure.Id} stands {-room:0.000} m into the shut door at {figure.Feet}, at step {step}.");
    }

    /// <summary>How far a body stands from a door's leaf: negative when it stands in it.</summary>
    private static float Room(Vector3 feet, BodySize body, Door leaf) => Room(feet, body, leaf.Min, leaf.Max);
    private static float Room(Vector3 feet, BodySize body, Vector3 min, Vector3 max) => Figures.Planar(feet - Vector3.Clamp(feet, min, max)) - body.Radius;

    private static HashSet<(long X, long Z)> Open(WalkGrid grid)
    {
        HashSet<(long X, long Z)> open = [];
        for (long x = grid.ColumnAt(new(-1.5f, 0, 0)).X; x <= grid.ColumnAt(new(1.5f, 0, 0)).X; x++)
            for (long z = grid.ColumnAt(new(0, 0, -2)).Z; z <= grid.ColumnAt(new(0, 0, 2)).Z; z++)
                foreach (GridSupport support in grid.Column(x, z))
                    if (MathF.Abs(support.StandingY) < .5f && !grid.Blocks(support.Cell)) open.Add((x, z));
        return open;
    }
}
