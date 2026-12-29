using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// A walker's step, tried grid by grid: around a wall on a derived grid, across from one grid to another that overlaps
/// it, and straight for its goal where no grid has it. Each with the walker put where it is told and pushed there.
/// </summary>
public sealed class RoutingTests
{
    /// <summary>The first grid a step tries, as a town's is: out in the wilds there is none.</summary>
    private const ulong Absent = 1;
    private const ulong Derived = 2;
    private const float Seconds = 1f / 30;

    private static readonly Vector3 Start = new(0, 0, 5), Goal = new(0, 0, -5);
    private static readonly Solid[] Wall = [new(new(-3, 0, -.2f), new(3, 3, .2f))];

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void A_walker_goes_around_a_wall_on_the_derived_grid_when_the_first_does_not_hold_it(bool pushed, bool wholeRoute) => Bed.Run(Wall, bed =>
    {
        WalkGrid grid = bed.Grid(Derived, new(-12, -2, -12), new(12, 4, 12));
        Wayfinder ways = Ways(bed);
        WalkRoute? route = wholeRoute ? new(grid, drift: 1) : null;
        Figure figure = new(42, Start, Bed.Person);
        float widest = 0;
        for (ulong step = 1; step <= 300 && Figures.Planar(figure.Feet - Goal) > .6f; step++)
        {
            WalkStep next = ways.Step(figure.Walker, Request(Goal, step, Absent, Derived) with { Route = route });
            Assert.Equal((WalkKind.Walk, Derived, true), (next.Kind, next.Grid, next.Joined));
            Move(bed, figure, next, pushed);
            widest = MathF.Max(widest, MathF.Abs(figure.Feet.X));
        }
        Assert.True(Figures.Planar(figure.Feet - Goal) <= .6f, $"The walker stopped at {figure.Feet}.");
        Assert.True(widest > 3, $"The walker went no wider than {widest} m, through the wall's 3 m half-width.");
    });

    /// <summary>In a crowd, and round a shut door, the feet go elsewhere than the route does.</summary>
    [Fact]
    public void A_step_names_the_next_point_of_its_route_before_other_bodies_and_shut_doors_are_thought_of() => Bed.Run([new(new(-20, 0, -.2f), new(-1.5f, 3, .2f))], bed =>
    {
        const float stride = Bed.Speed * Seconds;
        // It stands open into their way, a leaf of its own.
        ShutDoors doors = new(new TestDoors(new Door(7, new(-1.5f, 0, -.05f), new(-.4f, 2.5f, .05f), true)));
        bed.Grid(Derived, new(-6, -2, -8), new(2, 4, 8), .5, doors);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, doors));
        Figures crowd = new([.. Enumerable.Range(0, 6).Select(i => new Figure((ulong)i + 1, new(i % 3 * .9f - 2.5f, 0, 4 + i / 3), i == 1 ? new(.7f, 1.8f) { WalksIn = .3f } : Bed.Person))]);
        Wayfinder ways = new(ground, new WalkRules { KeepApart = new BodiesApart(crowd, new()) });
        (int elsewhere, int waiting) = (0, 0);
        for (ulong step = 1; step <= 150; step++)
            foreach (Figure figure in crowd.All)
            {
                NavigationWaypointReadout route = ground.Ask(Derived, figure.Feet, Goal, stride, 4096);
                Assert.Equal(NavigationPathOutcome.Reached, route.Outcome);
                WalkStep next = ways.Step(figure.Walker, Request(Goal, step, Derived));
                Assert.Equal(route.NextWaypoint, next.Waypoint);
                if (Vector3.Distance(next.Feet, route.NextWaypoint) > .01f) elsewhere++;
                if (next.Kind == WalkKind.Stay) waiting++;
                figure.Place(next);
            }
        Assert.True(elsewhere > 100 && waiting > 10, $"Their feet went elsewhere {elsewhere} times, and they stood {waiting} times: {crowd.Where()}");
    });

    [Fact]
    public void A_step_by_no_route_names_no_next_point() => Bed.Run([new(new(-12, 0, -.2f), new(12, 3, .2f))], bed =>
    {
        Patch flood = new(new(4, 0, 4), new(6, 1, 6)) { Closed = true };
        bed.Grid(Derived, new(-12, -2, -12), new(12, 4, 12), .5, flood);
        Wayfinder ways = Ways(bed);
        (WalkKind, Vector3?) Of(Vector3 from, WalkRequest request)
        {
            WalkStep next = ways.Step(new(1, from, 0, Bed.Person), request);
            return (next.Kind, next.Waypoint);
        }
        // As near as it can come to someone behind the wall, it goes by a route, and then waits.
        Assert.NotNull(Of(Start, Request(Goal, 1, Derived)).Item2);
        Assert.Equal((WalkKind.Stay, null), Of(Start, Request(Goal, 1, Derived) with { NoRoute = NoRoute.Wait }));
        Assert.Equal((WalkKind.Straight, null), Of(Start, Request(Goal, 1, Absent)));
        Assert.Equal((WalkKind.Straight, null), Of(Start, Request(Goal, 1)));
        Assert.Equal((WalkKind.WayOut, null), Of(new(5, 0, 5), Request(Start, 1, Derived)));
        Vector3 aside = Start + Vector3.UnitX * .05f;
        Assert.Equal((WalkKind.Walk, null), Of(Start, Request(Start + Vector3.UnitX * 3, 1, Derived) with { Straight = aside }));
    });

    [Fact]
    public void Off_every_grid_the_step_is_straight_on_and_a_pushed_body_is_stopped_by_the_wall() => Bed.Run(Wall, bed =>
    {
        Wayfinder ways = Ways(bed);
        Figure figure = new(42, Start, Bed.Person);
        for (ulong step = 1; step <= 150; step++)
        {
            WalkStep next = ways.Step(figure.Walker, Request(Goal, step, Absent));
            Assert.Equal((WalkKind.Straight, null, false), (next.Kind, next.Grid, next.Joined));
            figure.Push(bed, next, Seconds);
        }
        Assert.InRange(figure.Feet.Z, .2f, 1);
    });

    [Fact]
    public void A_body_off_every_grid_walks_on_the_floor_and_comes_down_onto_it() => Bed.Run([], bed =>
    {
        Wayfinder ways = Ways(bed);
        Figure figure = new(42, new(0, .7f, 0), Bed.Person);
        for (ulong step = 1; step <= 60; step++) figure.Push(bed, ways.Step(figure.Walker, Request(new(0, 0, -10), step, Absent)), Seconds);
        Assert.InRange(figure.Feet.Y, -.05f, .05f);
        Assert.InRange(MathF.Abs(figure.Feet.X), 0, .01f);
        Assert.True(figure.Feet.Z < -3, $"The walker stayed at {figure.Feet}.");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_walker_crosses_from_the_grid_that_holds_it_to_an_overlapping_one_that_holds_its_goal(bool boxOnTheWay)
    {
        // As at a town's edge: the town's grid holds the walker (x -150 to 0), the one about the player its goal (x -76 to
        // 116), and they overlap between. With a box on the straight way across the whole overlap, the crossing lies
        // off that way, around either side of it.
        Solid ground = new(new(-200, -1, -20), new(200, 0, 20));
        Bed.Run([], bed =>
        {
            bed.Lay(boxOnTheWay ? [ground, new(new(-80, 0, -2), new(4, 8, 2))] : [ground]);
            bed.Grid(Absent, new(-150, -2, -6), new(0, 4, 6), 1);
            bed.Grid(Derived, new(-76, -2, -6), new(116, 4, 6), 1);
            Wayfinder ways = Ways(bed);
            Figure figure = new(42, new(-100, 0, 0), Bed.Person);
            Vector3 goal = new(20, 0, 0);
            List<ulong?> grids = [];
            float widest = 0;
            for (ulong step = 1; step <= 600 && Figures.Planar(figure.Feet - goal) > .6f; step++)
            {
                WalkStep next = ways.Step(figure.Walker, Request(goal, step, Absent, Derived) with { Stride = .5f });
                Assert.True(next.Joined, $"{next} at {figure.Feet}");
                if (grids.Count == 0 || grids[^1] != next.Grid) grids.Add(next.Grid);
                figure.Place(next);
                widest = MathF.Max(widest, MathF.Abs(figure.Feet.Z));
            }
            Assert.True(Figures.Planar(figure.Feet - goal) <= .6f, $"The walker stopped at {figure.Feet}.");
            Assert.Equal([Absent, Derived], grids);
            if (boxOnTheWay) Assert.True(widest > 2, $"The walker went no wider than {widest} m, through the box's 2 m half-width.");
        });
    }

    [Fact]
    public void A_crossing_kept_while_the_goal_creeps_away_is_checked_again_and_a_new_one_found_where_the_grids_now_meet() => Bed.Run([], bed =>
    {
        // The grid about the player first holds the way ahead of the walker. The goal creeps sideways under 2 m a step
        // while the walker barely moves, and that grid follows it, so the crossing first found leads nowhere.
        bed.Lay(new Solid(new(-200, -1, -60), new(200, 0, 60)));
        bed.Grid(Absent, new(-150, -2, -50), new(0, 4, 50), 1);
        bed.Grid(Derived, new(-76, -2, -6), new(116, 4, 6), 1);
        Wayfinder ways = Ways(bed);
        Figure figure = new(42, new(-100, 0, 0), Bed.Person);
        Vector3 goal = new(20, 0, 0);
        ulong step = 0;
        WalkStep first = ways.Step(figure.Walker, Request(goal, ++step, Absent, Derived) with { Stride = .01f });
        Assert.True(first.Joined);
        figure.Place(first);
        for (; goal.Z < 40; goal.Z = MathF.Min(40, goal.Z + 1.5f))
            figure.Place(ways.Step(figure.Walker, Request(goal, ++step, Absent, Derived) with { Stride = .01f }));
        bed.Grid(Derived, new(-76, -2, 30), new(116, 4, 50), 1);
        for (int more = 0; more < 600 && Figures.Planar(figure.Feet - goal) > .6f; more++)
            figure.Place(ways.Step(figure.Walker, Request(goal, ++step, Absent, Derived) with { Stride = .5f }));
        Assert.True(Figures.Planar(figure.Feet - goal) <= .6f, $"The walker stopped at {figure.Feet}.");
    });

    [Theory]
    [InlineData(20, false, false)]
    [InlineData(20, false, true)]
    [InlineData(20, true, false)]
    [InlineData(2, false, false)]
    public void A_walker_goes_round_costly_ground_where_that_is_cheaper(int price, bool wholeRoute, bool flies) => Bed.Run([], bed =>
    {
        // A pool 6 m wide across the straight way, 3 m through.
        Patch pool = new(new(-3, 0, -1.5f), new(2.9f, 1, 1.4f)) { Closed = true, Price = (ulong)price };
        WalkGrid grid = bed.Grid(Derived, new(-10, -2, -10), new(10, 6, 10), .5, pool);
        Assert.True(grid.Costly > 0 && grid.Blocked == 0);
        Wayfinder ways = Ways(bed);
        WalkRoute? route = wholeRoute ? new(grid, drift: 1) : null;
        Figure figure = new(42, new(.25f, 0, 6), Bed.Person);
        Vector3 goal = new(.25f, 0, -6);
        bool waded = false;
        for (ulong step = 1; step <= 600 && Figures.Planar(figure.Feet - goal) > .1f; step++)
        {
            figure.Place(ways.Step(figure.Walker, Request(goal, step, Derived) with { Route = route, Height = flies ? 1 : null }));
            waded |= figure.Feet is { X: > -3 and < 3, Z: > -1.5f and < 1.5f };
        }
        Assert.True(Figures.Planar(figure.Feet - goal) <= .1f, $"It stopped at {figure.Feet}.");
        // Going round is some 6 m further: worth it to spare 3 m at twenty times the cost, not at twice.
        Assert.Equal(price == 2, waded);
    });

    /// <summary>
    /// The wide grid has a hole beside the goal, where something stood when it was derived. The fine one covers the hole and ends
    /// before the goal, so in the hole no one grid holds both the walker and its goal. All of it is turned by quarters, so they
    /// come from every side.
    /// </summary>
    [Theory]
    [InlineData(.5, 0)]
    [InlineData(.5, 1)]
    [InlineData(.5, 2)]
    [InlineData(.5, 3)]
    [InlineData(.8, 0)]
    [InlineData(.8, 1)]
    [InlineData(.8, 2)]
    [InlineData(.8, 3)]
    public void A_walker_comes_to_a_goal_close_beside_a_hole_in_its_grid(double fine, int quarters) => Bed.Run([], bed =>
    {
        const int places = 4;
        BodySize body = new(.25f, 1.8f);
        Solid floor = new(new(-20, -1, -20), new(20, 0, 20));
        (int beside, int inside) = (0, 0);
        for (int place = 0; place < places * places; place++)
        {
            Vector3 hole = new(place % places / (float)places + .1f, 0, place / places / (float)places + .1f), half = new(1, 0, .3f);
            (Vector3 low, Vector3 high) = Box(hole - half, hole + half + Vector3.UnitY * 3);
            bed.Lay(floor, new(low, high));
            bed.Grid(2, new(-8, -2, -8), new(8, 4, 8), 1, body, corners: true);
            bed.Lay(floor);
            (low, high) = Box(new(-8, -2, hole.Z), new(8, 4, 8));
            bed.Grid(1, low, high, fine, body, corners: true);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            for (float across = -2; across <= 2; across += .5f)
            {
                Vector3 to = Turned(hole + new Vector3(across, 0, -1.1f));
                if (!ground.Routes(2, Turned(new(6, 0, 6)), to, 8192)) continue;
                for (int from = 0; from < 9; from++)
                {
                    bool within = from >= 6;
                    Vector3 at = Turned(within ? hole + new Vector3((from - 7) * .6f, 0, .1f) : hole + new Vector3(from * 1.4f - 3.5f, 0, 2.5f));
                    // In a hole's own corner the wide grid may still have a cell that nothing joins.
                    if (within && (!ground.Admits(1, at) || ground.Holds(2, at))) continue;
                    if (within) inside++;
                    else beside++;
                    Wayfinder ways = new(ground, new WalkRules { Backoff = new(8, 64) });
                    Figure figure = new(1, at, body);
                    for (ulong step = 1; step <= 700 && Figures.Planar(figure.Feet - to) >= .05f; step++)
                        figure.Place(ways.Step(figure.Walker, new WalkRequest(to, .022f, 1f / 60, [1, 2], 8192, step)));
                    Assert.True(Figures.Planar(figure.Feet - to) < .05f, $"It ended at {figure.Feet} from {at} to {to}, by a hole at {Turned(hole)}.");
                }
            }
        }
        Assert.True(beside > 200 && inside > 50, $"{beside} came by a hole and {inside} began in one.");

        Vector3 Turned(Vector3 at)
        {
            for (int i = 0; i < quarters; i++) at = new(at.Z, at.Y, -at.X);
            return at;
        }

        (Vector3 Min, Vector3 Max) Box(Vector3 one, Vector3 other) => (Vector3.Min(Turned(one), Turned(other)), Vector3.Max(Turned(one), Turned(other)));
    });

    /// <summary>
    /// The first grid knows of a wall, or of a shut door, and the second was made from the floor alone. Someone runs away from the
    /// middle of the room into its corner, always for a spot a little further on. Where that lies behind the wall there is no way,
    /// whatever the second grid says: they hear so, and don't walk against the wall.
    /// </summary>
    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    [InlineData(false, 6)]
    [InlineData(true, 6)]
    public void Someone_who_flees_into_a_corner_hears_that_there_is_no_way_on_whatever_a_later_grid_says(bool door, float on) => Bed.Run([], bed =>
    {
        Solid floor = new(new(-20, -1, -20), new(20, 0, 20));
        // A room 6 m square, and a doorway in the middle of its north side.
        Solid[] room = [new(new(-3.1f, 0, -3.1f), new(-3, 3, 3.1f)), new(new(3, 0, -3.1f), new(3.1f, 3, 3.1f)), new(new(-3.1f, 0, 3), new(3.1f, 3, 3.1f)),
            new(new(-3.1f, 0, -3.1f), new(-.7f, 3, -3)), new(new(.7f, 0, -3.1f), new(3.1f, 3, -3))];
        ShutDoors shut = new(new TestDoors(new Door(7, new(-.7f, 0, -3.1f), new(.7f, 2.5f, -3), Shut: true)));
        bed.Lay(floor);
        bed.Grid(2, new(-12, -2, -12), new(12, 4, 12), 1);
        bed.Lay([floor, .. room]);
        bed.Grid(1, new(-10, -2, -10), new(10, 4, 10), .5, shut);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, shut));
        for (int way = 0; way < (door ? 1 : 16); way++)
        {
            float turn = door ? 0 : way * MathF.Tau / 16;
            Vector3 along = new(MathF.Sin(turn), 0, -MathF.Cos(turn));
            Wayfinder ways = new(ground, new WalkRules { Backoff = new(8, 64) });
            Figure figure = new(1, along * .5f, Bed.Person);
            int none = 0;
            for (ulong step = 1; step <= 400; step++)
            {
                Vector3 to = figure.Feet + along * on;
                WalkStep next = ways.Step(figure.Walker, new WalkRequest(to, .05f, 1f / 60, [1, 2], 8192, step));
                figure.Place(next);
                bool within = MathF.Max(MathF.Abs(to.X), MathF.Abs(to.Z)) < 3;
                Assert.True(within || next.Route != NavigationPathOutcome.Reached, $"At {figure.Feet} it hears of a way to {to}, by grid {next.Grid}.");
                if (next.Route == NavigationPathOutcome.NoPath) none++;
                Assert.True(MathF.Max(MathF.Abs(figure.Feet.X), MathF.Abs(figure.Feet.Z)) < 2.75f, $"It is in the wall at {figure.Feet}.");
            }
            Assert.True(none > 300, $"Only {none} times it heard that there is no way.");
        }
    });

    [Fact]
    public void A_crossing_is_sought_again_once_cells_close_on_it() => Bed.Run([], bed =>
    {
        bed.Lay(new Solid(new(-200, -1, -20), new(200, 0, 20)));
        Patch flood = new(new(-24, 0, -6), new(0, 1, 6));
        WalkGrid town = bed.Grid(Absent, new(-150, -2, -6), new(0, 4, 6), 1, flood);
        bed.Grid(Derived, new(-76, -2, -6), new(116, 4, 6), 1);
        Wayfinder ways = Ways(bed);
        Figure figure = new(42, new(-100, 0, 0), Bed.Person);
        Vector3 goal = new(20, 0, 0);
        ulong step = 0;
        for (; step < 20; figure.Place(ways.Step(figure.Walker, Request(goal, ++step, Absent, Derived) with { Stride = .5f }))) { }
        // The grids met nearest the goal, where the first is now closed. The other takes it on from before that.
        flood.Closed = true;
        town.Update();
        for (; step < 600 && Figures.Planar(figure.Feet - goal) > .6f; figure.Place(ways.Step(figure.Walker, Request(goal, ++step, Absent, Derived) with { Stride = .5f }))) { }
        Assert.True(Figures.Planar(figure.Feet - goal) <= .6f, $"The walker stopped at {figure.Feet}.");
    });

    [Fact]
    public void A_goal_that_steps_past_a_shut_door_pulls_no_one_on_a_whole_route_through_it() =>
        Bed.Run([new(new(-20, 0, .15f), new(-.7f, 3, .35f)), new(new(.7f, 0, .15f), new(20, 3, .35f))], bed =>
        {
            ShutDoors shut = new(new TestDoors(new Door(7, new(-.7f, 0, .15f), new(.7f, 2.5f, .35f), Shut: true)));
            WalkGrid grid = bed.Grid(Derived, new(-8, -2, -8), new(8, 4, 8), .5, shut);
            Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new());
            WalkRoute route = new(grid, drift: 1);
            Figure figure = new(42, new(0, 0, -4), Bed.Person);
            ulong step = 0;
            void Walk(Vector3 goal, int steps)
            {
                for (int i = 0; i < steps; i++) figure.Place(ways.Step(figure.Walker, Request(goal, ++step, Derived) with { Route = route }));
            }
            Walk(new(0, 0, -.2f), 60);
            Assert.InRange(figure.Feet.Z, -.7f, 0);
            // Not a metre further on, but behind the door.
            Walk(new(0, 0, .7f), 60);
            Assert.True(figure.Feet.Z < .15f, $"It went through the shut door to {figure.Feet}.");
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_carried_off_its_whole_route_plans_again_from_where_it_is(bool fallen)
    {
        // A wall along the way, open at its far end; or the way runs over a deck nothing leads up to.
        Solid[] solids = fallen
            ? [new(new(-6, 3, -1), new(6, 3.2f, 1))]
            : [new(new(-8, 0, -.2f), new(5, 3, .2f))];
        Bed.Run(solids, bed =>
        {
            float deck = fallen ? 3.2f : 0;
            WalkGrid grid = bed.Grid(Derived, new(-8, -2, -8), new(8, 6, 8));
            Wayfinder ways = Ways(bed);
            WalkRoute route = new(grid, drift: 1);
            Figure figure = new(42, new(-5, deck, fallen ? 0 : 1), Bed.Person);
            Vector3 goal = new(4, deck, fallen ? 0 : 1);
            ulong step = 0;
            bool Through() => fallen ? figure.Feet.Y > .5f : MathF.Abs(figure.Feet.Z) < .2f && figure.Feet.X < 5;
            for (; step < 20; figure.Place(ways.Step(figure.Walker, Request(goal, ++step, Derived) with { Route = route }))) { }
            Assert.True(route.Planned);
            // Carried two metres over the wall, or dropped through the deck.
            figure.Feet = fallen ? figure.Feet with { Y = 0 } : figure.Feet with { Z = -1 };
            for (int more = 0; more < 200; more++)
            {
                figure.Place(ways.Step(figure.Walker, Request(goal, ++step, Derived) with { Route = route }));
                Assert.False(Through(), $"It went through the {(fallen ? "deck" : "wall")} at {figure.Feet}.");
            }
            if (!fallen) Assert.True(Figures.Planar(figure.Feet - goal) <= .4f, $"It stopped at {figure.Feet}.");
        });
    }

    [Fact]
    public void A_flyer_takes_the_walkers_route_at_its_height_and_comes_lower_under_a_lintel()
    {
        // A wall right across with a doorway 1.4 m wide and 2.4 m high.
        Solid[] wall = [new(new(-20, 0, -.2f), new(-.7f, 5, .2f)), new(new(.7f, 0, -.2f), new(20, 5, .2f)), new(new(-.7f, 2.4f, -.2f), new(.7f, 5, .2f))];
        Bed.Run(wall, bed =>
        {
            bed.Grid(Derived, new(-12, -2, -12), new(12, 6, 12));
            Wayfinder ways = Ways(bed);
            Figure flyer = new(42, Start, new(.3f, .8f));
            float under = float.MaxValue;
            for (ulong step = 1; step <= 300 && Figures.Planar(flyer.Feet - Goal) > .1f; step++)
            {
                flyer.Place(ways.Step(flyer.Walker, Request(Goal, step, Derived) with { Height = 2 }));
                if (MathF.Abs(flyer.Feet.Z) < .2f)
                {
                    under = MathF.Min(under, 2.4f - flyer.Feet.Y - flyer.Body.Height);
                    Assert.InRange(flyer.Feet.X, -.7f, .7f);
                }
            }
            Assert.True(Figures.Planar(flyer.Feet - Goal) <= .1f, $"The flyer stopped at {flyer.Feet}.");
            Assert.InRange(under, -.001f, 2);
            Assert.Equal(2, flyer.Feet.Y, .01);

            // With nowhere to go it holds its height, and comes down to the floor when the game says it lands.
            for (ulong step = 1; step <= 60; step++) flyer.Place(ways.Hover(flyer.Walker, Request(flyer.Feet, step, Derived) with { Height = 0 }));
            Assert.Equal(0, flyer.Feet.Y, .01);
        });
    }

    [Fact]
    public void A_step_the_game_refuses_is_not_taken() => Bed.Run([], bed =>
    {
        // A swimmer's pool ends at z 1: it comes to its edge after someone standing outside, and no further.
        bed.Grid(Derived, new(-12, -2, -12), new(12, 4, 12));
        Wayfinder ways = Ways(bed, new WalkRules { MayStep = (_, to) => to.Z >= 1 });
        Figure swimmer = new(42, Start, Bed.Person);
        WalkStep last = default;
        for (ulong step = 1; step <= 100; step++) swimmer.Place(last = ways.Step(swimmer.Walker, Request(Goal, step, Derived)));
        Assert.Equal(WalkKind.Stay, last.Kind);
        Assert.InRange(swimmer.Feet.Z, 1, 1.2f);
    });

    [Fact]
    public void A_warmed_whole_route_reversal_keeps_the_corner_waypoint_across_alternative_searches()
    {
        // A one-cell-wide right-angle corridor: B (0.5, 1.5) -> A (0.5, 0.5) -> C (1.5, 0.5) -> D (2.5, 0.5).
        Solid[] walls =
        [
            new(new(-4, 0, -4), new(0, 3, 4)),
            new(new(-4, 0, -4), new(4, 3, 0)),
            new(new(1, 0, 1), new(4, 3, 4)),
            new(new(-4, 0, 2), new(4, 3, 4)),
            new(new(3, 0, -4), new(4, 3, 4)),
        ];
        Bed.Run(walls, bed =>
        {
            WalkGrid grid = bed.Grid(Derived, new(-4, -2, -4), new(4, 4, 4), 1, new BodySize(.25f, 1.8f));
            Wayfinder ways = Ways(bed);
            WalkRoute route = new(grid, drift: .1f);
            Vector3 a = new(.5f, 0, .5f), b = new(.5f, 0, 1.5f), d = new(2.5f, 0, .5f);

            // Warm the route's reusable cell buffer first so subsequent searches write directly into it.
            Assert.Equal(NavigationPathOutcome.Reached, route.Plan(bed.Engine.Spatial, b, d, 8192));
            route.Clear();

            // Walk from A into adjacent B so legs holds leg.From == A.
            Figure figure = new(42, a, new(.25f, 1.8f));
            ulong step = 0;
            while (figure.Feet.Z < 1.15f && step < 120)
                figure.Place(ways.Step(figure.Walker, Request(b, ++step, Derived) with { Route = route }));
            Assert.True(figure.Feet.Z >= 1.15f, $"Never entered cell B: {figure.Feet}");

            // Reverse the goal to D: path [B, A, C, D] leads back to leg.From A, triggering a second search [A, C, D]
            // from leg.From while keeping the original [B, A, C, D] candidate because A->C is orthogonal.
            WalkStep reversed = ways.Step(figure.Walker, Request(d, ++step, Derived) with { Route = route });
            Assert.Equal(NavigationPathOutcome.Reached, reversed.Route);

            WalkRoute expected = new(grid, drift: .1f);
            Assert.Equal(NavigationPathOutcome.Reached, expected.Plan(bed.Engine.Spatial, figure.Feet, d, 8192));
            Assert.Equal(expected.Points, route.Points);
            Assert.Contains(route.Points, p => Figures.Planar(p - a) < .25f);
        });
    }

    private static Wayfinder Ways(Bed bed, WalkRules? rules = null) => new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), rules ?? new());

    private static WalkRequest Request(Vector3 goal, ulong step, params ulong[] grids) => new(goal, Bed.Speed * Seconds, Seconds, grids, 8192, step);

    private static void Move(Bed bed, Figure figure, WalkStep next, bool pushed)
    {
        if (pushed) figure.Push(bed, next, Seconds);
        else figure.Place(next);
    }
}
