using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>Walkers standing where they shouldn't, or sent where they can't: each has an answer other than standing still for good.</summary>
public sealed class RecoveryTests
{
    /// <summary>
    /// Someone right against a wall is gone up to, and a mere spot there has no way. Each answer holds for its own kind of goal, though the
    /// walker keeps its route, or waits before it asks again.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_spot_off_the_grid_has_no_way_after_someone_there_was_gone_up_to(bool keeps) => Bed.Run([new(new(-7, 0, -8), new(-4.8f, 3, 8))], bed =>
    {
        WalkGrid grid = bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Wayfinder ways = new(ground, new WalkRules { Footing = new Footing(ground, [grid], new(6, 1), 0, 0), Backoff = new(8, 64) });
        Figure figure = new(1, new(0, 0, 0), Bed.Person);
        WalkRequest someone = To(new(-4.7f, 0, 0), 1) with { Route = keeps ? new WalkRoute(grid, drift: .5f) : null };
        for (ulong step = 1; step <= 200; step++)
        {
            WalkStep next = ways.Step(figure.Walker, someone with { Step = step });
            Assert.True(next.Joined);
            figure.Place(next);
        }
        Assert.InRange(figure.Feet.X, -4.7f, -4);
        Assert.Equal(NavigationPathOutcome.GoalNotWalkable, ways.Step(figure.Walker, someone with { Step = 201, ToSpot = true }).Route);
        Assert.True(ways.Step(figure.Walker, someone with { Step = 202 }).Joined);
    });

    /// <summary>
    /// Among walls that stand anyhow, a way leads from one cell to the next across the corner of a third that nobody can stand in.
    /// Whoever cuts across that one goes on, and isn't sent back to the ground they came from.
    /// </summary>
    [Theory]
    [InlineData(.5, false)]
    [InlineData(.8, false)]
    [InlineData(1, true)]
    public void Nobody_with_a_footing_turns_back_at_a_corner_between_cells(double cell, bool pushed)
    {
        for (int seed = 0; seed < 4; seed++)
        {
            Random random = new(seed);
            float Between(float least, float most) => least + random.NextSingle() * (most - least);
            Solid[] walls = [.. Enumerable.Range(0, 28).Select(i =>
            {
                Vector3 at = new(Between(-9, 9), 0, Between(-9, 9)), reach = i % 2 == 0 ? new(Between(1, 3), 3, .2f) : new(.2f, 3, Between(1, 3));
                return new Solid(at, at + reach);
            })];
            Bed.Run(walls, bed =>
            {
                WalkGrid grid = bed.Grid(1, new(-10, -1, -10), new(10, 3, 10), cell, Bed.Person, corners: true);
                WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
                for (int walk = 0; walk < 15; walk++)
                {
                    (Vector3 from, Vector3 to) = (Spot(), Spot());
                    if (!grid.Joined(from, to, 8192)) continue;
                    Wayfinder ways = new(ground, new WalkRules { Footing = new Footing(ground, [grid], new(6, 1), 0, 0) });
                    Figure figure = new(1, from, Bed.Person);
                    ulong step = 0;
                    for (; step < 2400 && Figures.Planar(figure.Feet - to) > .2f; step++)
                    {
                        WalkStep next = ways.Step(figure.Walker, new WalkRequest(to, Bed.Speed / 60, 1f / 60, [1], 8192, step + 1));
                        Assert.True(next.Kind == WalkKind.Walk, $"Among the walls {seed}, on the walk {walk} from {from} to {to}, the step at {figure.Feet} was {next.Kind}.");
                        if (pushed) figure.Push(bed, next, 1f / 60);
                        else figure.Place(next);
                    }
                    Assert.True(step < 2400, $"Among the walls {seed}, the walk {walk} from {from} to {to} ended at {figure.Feet}.");
                }

                Vector3 Spot()
                {
                    while (true)
                    {
                        Vector3 at = new(Between(-9.5f, 9.5f), 0, Between(-9.5f, 9.5f));
                        if (ground.Admits(1, at) && ground.Fits(Bed.Person, at)) return at;
                    }
                }
            });
        }
    }

    /// <summary>
    /// A body that collides rides up over the edge of a step while its middle is still in the cell below, and may rest lower than the grid
    /// has anybody stand by such an edge. That is on its way all the same, and no reason to look for ground.
    /// </summary>
    [Theory]
    [InlineData(.5, .15f)]
    [InlineData(.5, .25f)]
    [InlineData(.5, .35f)]
    [InlineData(.8, .35f)]
    [InlineData(1, .35f)]
    public void One_pushed_as_a_body_goes_up_and_down_low_steps_with_a_footing(double cell, float high)
    {
        List<string> stuck = [];
        for (float off = 0; off < .5f; off += .2f)
        {
            Vector3 middle = new(off, 0, off / 2);
            Solid[] tiers = [.. Enumerable.Range(0, 3).Select(tier => new Solid(middle - new Vector3(4 - 1.5f * tier, 0, 4 - 1.5f * tier), middle + new Vector3(4 - 1.5f * tier, high * (tier + 1), 4 - 1.5f * tier)))];
            Bed.Run(tiers, bed =>
            {
                WalkGrid grid = bed.Grid(1, new(-9, -1, -9), new(9, 4, 9), cell);
                WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
                for (int side = 0; side < 12; side++)
                {
                    Vector3 from = Vector3.Transform(new(0, 0, 7), Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * MathF.Tau / 12)), top = middle with { Y = high * 3 };
                    foreach ((Vector3 start, Vector3 goal) in new[] { (from, top), (top, from) })
                    {
                        Wayfinder ways = new(ground, new WalkRules { Footing = new Footing(ground, [grid], new(6, 1), 0, 0) });
                        Figure figure = new(1, start, Bed.Person);
                        ulong step = 0;
                        for (; step < 600 && Figures.Planar(figure.Feet - goal) > .3f; step++)
                            figure.Push(bed, ways.Step(figure.Walker, new WalkRequest(goal, Bed.Speed / 60, 1f / 60, [1], 8192, step + 1)), 1f / 60);
                        if (step == 600) stuck.Add($"off {off:0.0}, side {side}, to {(goal == top ? "the top" : "the floor")}: at {figure.Feet}");
                    }
                }
            });
        }
        Assert.True(stuck.Count == 0, $"{stuck.Count} of 72: {string.Join("; ", stuck.Take(6))}");
    }

    /// <summary>One knocked off a walkway is no longer on their way, though it is right over them: they look for ground.</summary>
    [Fact]
    public void One_that_falls_off_its_way_looks_for_ground_again() => Bed.Run([new(new(-6, 2.8f, -.6f), new(6, 3, .6f)), new(new(-6, 0, -.6f), new(-5.8f, 2.8f, .6f))], bed =>
    {
        WalkGrid grid = bed.Grid(1, new(-7, -1, -4), new(7, 6, 4), .5);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Wayfinder ways = new(ground, new WalkRules { Footing = new Footing(ground, [grid], new(3, 2), 0, 0) });
        Figure figure = new(1, new(-4, 3, 0), Bed.Person);
        WalkStep Next(ulong step) => ways.Step(figure.Walker, new WalkRequest(new(4, 3, 0), Bed.Speed / 60, 1f / 60, [1], 8192, step));
        for (ulong step = 1; step <= 20; step++) figure.Place(Next(step));
        Assert.Equal((WalkKind.Walk, 3f), (Next(21).Kind, figure.Feet.Y));
        figure.Feet += new Vector3(0, -1.5f, 1);
        Assert.Equal(WalkKind.Straight, Next(22).Kind);
        figure.Feet += new Vector3(0, 0, -1);
        Assert.Equal(WalkKind.Straight, Next(23).Kind);
    });

    private const float Seconds = 1f / 30;
    private static readonly Vector3 Min = new(-8, -2, -8), Max = new(8, 4, 8);

    [Fact]
    public void A_walker_off_the_grid_is_set_on_the_nearest_ground_once_and_walks_there_the_next_time() =>
        // Hard against a wall, nearer than its grid's body can stand.
        Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            WalkGrid grid = bed.Grid(1, Min, Max);
            Wayfinder ways = Ways(bed, new WalkRules { Footing = new Footing(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), [grid], new(4, 1.5f), within: 2, againAfter: 600) });
            Figure figure = new(1, new(0, 0, .3f), Bed.Person);
            WalkStep first = ways.Step(figure.Walker, To(new(0, 0, 5), 1));
            Assert.Equal((WalkKind.SetDown, 1UL), (first.Kind, first.Grid));
            Assert.InRange(first.Feet.Z, .4f, 1);
            figure.Place(first);
            Assert.Equal(WalkKind.Walk, ways.Step(figure.Walker, To(new(0, 0, 5), 2)).Kind);

            // Shoved back there soon after, it goes by itself rather than be set down again.
            figure.Feet = new(0, 0, .3f);
            WalkStep again = ways.Step(figure.Walker, To(new(0, 0, 5), 100));
            Assert.Equal(WalkKind.Straight, again.Kind);
            Assert.True(again.Feet.Z > .3f && Vector3.Distance(again.Feet, figure.Feet) <= Bed.Speed * Seconds + .001f);
            Assert.Equal(WalkKind.SetDown, ways.Step(figure.Walker, To(new(0, 0, 5), 601)).Kind);
        });

    /// <summary>A cell's middle may lie nearer a wall, or a door that has shut since, than a body fits.</summary>
    [Theory]
    [InlineData(.5)]
    [InlineData(.8)]
    [InlineData(1)]
    public void Everybody_fits_where_they_are_stood_in_for_and_where_a_route_leads_them(double cell) => Bed.Run([], bed =>
    {
        BodySize least = Bed.Person with { Radius = Bed.Person.Radius - .003f };
        for (int place = 0; place < 9; place++)
        {
            float lies = place / 3 * (float)cell / 3, aside = place % 3 * (float)cell / 3;
            bed.Lay([new(new(-20, -1, -20), new(20, 0, 20)), new(new(-20, 0, lies - .2f), new(aside - .9f, 3, lies + .2f)), new(new(aside + .9f, 0, lies - .2f), new(3, 3, lies + .2f))]);
            // A door left half open, in a doorway wide enough to pass it.
            TestDoors doors = new(new Door(7, new(aside - .9f, 0, lies - .05f), new(aside - .1f, 2.5f, lies + .05f), Shut: false, Turn: .6f));
            ShutDoors shut = new(doors);
            WalkGrid grid = bed.Grid(1, Min, Max, cell, shut);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, shut));
            Footing footing = new(ground, [grid], new(3, 1), within: 2, againAfter: 600);
            ulong walker = 0;
            foreach (bool closes in new[] { false, true })
            {
                doors.Set(7, closes);
                grid.Update();
                int found = 0;
                for (float x = -2.5f; x <= 3.5f; x += .25f)
                    for (float z = -1; z <= 1.5f; z += .25f)
                        if (footing.StandIn(new(1, new(++walker, new(x, 0, z), 0, Bed.Person), new(x, 0, z), new(0, 0, 5), FootingFor.Start)) is Vector3 stands)
                        {
                            found++;
                            Assert.True(ground.Fits(least, stands), $"For {x}, {z} that is {stands}, with a wall at {lies}, a doorway at {aside} and the door {(closes ? "in" : "out of")} the way.");
                        }
                Assert.True(found > 200, $"Only {found} were stood in for.");
                WalkRoute route = new(grid, drift: 1);
                Assert.Equal(NavigationPathOutcome.Reached, route.Plan(bed.Engine.Spatial, new(0, 0, lies + 3), new(0, 0, lies - 3), 4096));
                Assert.All(route.Points, point => Assert.True(ground.Fits(least, point), $"The route leads to {point}, with a wall at {lies} and a doorway at {aside}."));
            }
        }
    });

    /// <summary>The ground goes on beyond the box a grid is made for, and no route does.</summary>
    [Theory]
    [InlineData(.5)]
    [InlineData(.8)]
    [InlineData(1)]
    public void Nobody_is_stood_in_for_beyond_the_box_of_a_grid(double cell) => Bed.Run([], bed =>
    {
        Vector3 min = new(-3.3f, -1, -3.3f), max = new(3.3f, 3, 3.3f);
        WalkGrid grid = bed.Grid(1, min, max, cell);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        int found = 0;
        for (float x = -5; x <= 5; x += .35f)
            for (float z = -5; z <= 5; z += .35f)
                if (grid.StandIn(new(x, 0, z), new(4, 1)) is Vector3 stands)
                {
                    found++;
                    Assert.True(ground.Admits(1, stands), $"For {x}, {z} that is {stands}.");
                }
        Assert.True(found > 400, $"Only {found} were stood in for.");
        // It holds the whole of a cell its box ends in, and offers that.
        Vector3 last = grid.Middle(grid.ColumnAt(max).X, 0, 0);
        Assert.Equal(last, grid.StandIn(last, new(1, 1)));
    });

    /// <summary>A grid is made for one body, and may be walked by a wider or a taller one.</summary>
    [Theory]
    [InlineData(.4f, null, 1.8f)]
    [InlineData(.5f, null, 1.8f)]
    [InlineData(.5f, .35f, 1.8f)]
    [InlineData(.3f, null, 2.3f)]
    public void Nobody_is_set_down_where_they_dont_fit_though_the_grids_own_body_would(float radius, float? walksIn, float height) => Bed.Run([], bed =>
    {
        BodySize body = new(radius, height) { WalksIn = walksIn }, least = new((walksIn ?? radius) - .004f, height);
        int set = 0;
        foreach (double cell in new[] { .5, .8, 1 })
            for (int place = 0; place < 8; place++)
            {
                // A wall with a shut door in it, and a beam along its top too low for a tall body.
                float face = .39f + place * (float)cell / 8;
                bed.Lay([new(new(-20, -1, -20), new(20, 0, 20)), new(new(-20, 0, face - .4f), new(-.7f, 3, face)), new(new(.7f, 0, face - .4f), new(20, 3, face)), new(new(-20, 2.1f, face), new(20, 3, face + .5f))]);
                ShutDoors shut = new(new TestDoors(new Door(7, new(-.7f, 0, face - .1f), new(.7f, 2, face), Shut: true)));
                WalkGrid grid = bed.Grid(1, Min, Max, cell, shut);
                WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, shut));
                Wayfinder ways = new(ground, new WalkRules { Footing = new Footing(ground, [grid], new(3, 1), within: 2, againAfter: 600) });
                ulong walker = 0;
                for (float x = -1.5f; x <= 1.5f; x += .25f)
                {
                    Figure figure = new(++walker, new(x, 0, face + .06f), body);
                    WalkStep first = ways.Step(figure.Walker, To(new(x, 0, 6), 1));
                    if (first.Kind != WalkKind.SetDown) continue;
                    set++;
                    Assert.True(ground.Fits(least, first.Feet), $"From {figure.Feet} it is set on {first.Feet}, with the wall's face at {face} and cells of {cell} m.");
                }
            }
        Assert.True(set > 60, $"Only {set} were set down.");
    });

    [Fact]
    public void Whoever_fits_nowhere_near_walks_to_the_nearest_ground_and_isnt_set_there() =>
        // A passage for the grid's body, too narrow for this one.
        Bed.Run([new(new(-20, 0, -1.35f), new(20, 3, -.35f)), new(new(-20, 0, .4f), new(20, 3, 1.4f))], bed =>
        {
            WalkGrid grid = bed.Grid(1, Min, Max);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            Wayfinder ways = Ways(bed, new WalkRules { Footing = new Footing(ground, [grid], new(1, 1), within: 2, againAfter: 600) });
            Vector3 feet = new(.25f, 0, -.2f);
            Assert.Equal(WalkKind.SetDown, ways.Step(new(1, feet, 0, Bed.Person), To(new(5, 0, 0), 1)).Kind);
            WalkStep wide = ways.Step(new(2, feet, 0, Bed.Person with { Radius = .4f }), To(new(5, 0, 0), 1));
            Assert.Equal(WalkKind.Straight, wide.Kind);
            Assert.InRange(Vector3.Distance(wide.Feet, feet), .001f, Bed.Speed * Seconds + .001f);
        });

    [Fact]
    public void The_game_may_refuse_a_place_and_the_next_nearest_is_offered() => Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
    {
        WalkGrid grid = bed.Grid(1, Min, Max);
        FootingAsk ask = new(1, new(1, new(0, 0, .3f), 0, Bed.Person), new(0, 0, .3f), new(0, 0, -5), FootingFor.Start);
        Footing Rule(Func<Vector3, bool> takes, bool orNearest = false) =>
            new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), [grid], new(4, 1.5f), within: 2, againAfter: 600, (_, _, place) => takes(place), orNearest);
        // The nearer ground is taken, and the wall's far side is no one's stand-in.
        Vector3? found = Rule(place => place.X > .5f).StandIn(ask);
        Assert.True(found is { X: > .5f and < 1, Z: > .2f and < 1 }, $"{found}");
        Assert.Null(Rule(place => place.Z < 0).StandIn(ask));
        Assert.Null(Rule(_ => false).StandIn(ask));
        Assert.True(Rule(_ => false, orNearest: true).StandIn(ask) is { Z: > .2f });
    });

    [Fact]
    public void A_goal_no_one_could_stand_at_is_walked_to_as_near_as_the_ground_beside_it() =>
        // Someone stands on a crate 1.2 m tall and too small to stand on by the grid's reckoning.
        Bed.Run([new(new(-.3f, 0, -.3f), new(.3f, 1.2f, .3f))], bed =>
        {
            WalkGrid grid = bed.Grid(1, Min, Max);
            Wayfinder ways = Ways(bed, new WalkRules { Footing = new Footing(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), [grid], new(4, 1.5f), 2, 600) });
            Figure figure = new(1, new(0, 0, 5), Bed.Person);
            for (ulong step = 1; step <= 120; step++) figure.Place(ways.Step(figure.Walker, To(new(0, 1.2f, 0), step)));
            Assert.InRange(Figures.Planar(figure.Feet), .4f, 1.3f);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_walker_whose_cell_closes_around_it_gets_out_and_no_failure_is_held_against_it(bool pushed) => Bed.Run([], bed =>
    {
        Patch flood = new(new(-2, 0, -2), new(2, 1, 2));
        WalkGrid grid = bed.Grid(1, Min, Max, .5, flood);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Wayfinder ways = new(ground, new WalkRules { WayOut = new NearestOut(ground, [grid], new(8, 1.5f)), Backoff = new(64, 256) });
        Figure figure = new(1, new(0, 0, 1), Bed.Person);
        flood.Closed = true;
        grid.Update();
        ulong step = 0;
        WalkStep next = ways.Step(figure.Walker, To(new(0, 0, -5), ++step));
        Assert.Equal((WalkKind.WayOut, NavigationPathOutcome.StartBlocked), (next.Kind, next.Route));
        bool walked = false;
        for (; step < 300 && Figures.Planar(figure.Feet - new Vector3(0, 0, -5)) > .3f; next = ways.Step(figure.Walker, To(new(0, 0, -5), ++step)))
        {
            // Out, it walks at once, around the flood it stood in.
            if (walked) Assert.True(next.Kind == WalkKind.Walk && next.Joined, $"{next} at step {step}");
            walked |= next.Kind == WalkKind.Walk;
            if (pushed) figure.Push(bed, next, Seconds);
            else figure.Place(next);
        }
        Assert.True(Figures.Planar(figure.Feet - new Vector3(0, 0, -5)) <= .3f, $"It stopped at {figure.Feet}.");
    });

    [Fact]
    public void A_walker_a_door_shuts_on_goes_out_the_side_it_stands_on() =>
        Bed.Run([new(new(-20, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            TestDoors doors = new(new Door(7, new(-.7f, 0, -.05f), new(.7f, 2.5f, .05f), Shut: true));
            ShutDoors shut = new(doors);
            WalkGrid grid = bed.Grid(1, Min, Max, .5, shut);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, shut));
            Wayfinder ways = new(ground, new WalkRules { WayOut = new NearestOut(ground, [grid], new(4, 1.5f)) });
            Figure figure = new(1, new(0, 0, .1f), Bed.Person);
            WalkStep next = default;
            for (ulong step = 1; step <= 60; step++)
            {
                figure.Place(next = ways.Step(figure.Walker, To(new(0, 0, -5), step)));
                Assert.True(figure.Feet.Z > 0, $"It went through the shut door to {figure.Feet}.");
            }
            Assert.True(next.Kind == WalkKind.Stay && !next.Joined, $"{next}");
            Assert.InRange(figure.Feet.Z, .35f, 1);
        });

    [Fact]
    public void One_making_straight_for_its_goal_from_a_closed_cell_stops_at_the_shut_door_before_it() =>
        Bed.Run([new(new(-20, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            TestDoors doors = new(new Door(7, new(-.7f, 0, -.1f), new(.7f, 2.5f, .1f), Shut: false));
            ShutDoors shut = new(doors);
            WalkGrid grid = bed.Grid(1, Min, Max, .25, shut);
            Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules());
            // Its cell closes with the door, though the leaf is still before it.
            Figure figure = new(1, new(.05f, 0, .2f), Bed.Person);
            ulong[] grids = [1];
            ulong step = 0;
            void Walk(int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    grid.Update();
                    figure.Place(ways.Step(figure.Walker, new WalkRequest(new(0, 0, -6), Bed.Speed / 60, 1f / 60, grids, 8192, ++step)));
                }
            }
            doors.Set(7, shut: true);
            grid.Update();
            Assert.False(ways.Ground.Admits(1, figure.Feet));
            Walk(120);
            Assert.True(figure.Feet.Z > .1f, $"It went through the shut door to {figure.Feet}.");
            doors.Set(7, shut: false);
            Walk(180);
            Assert.True(figure.Feet.Z < -5, $"It stands at {figure.Feet}.");
        });

    [Fact]
    public void With_no_route_it_asks_less_often_each_time_until_a_door_moves()
    {
        // A wall right across, its doorway shut.
        Bed.Run([new(new(-20, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            TestDoors doors = new(new Door(7, new(-.7f, 0, -.05f), new(.7f, 2.5f, .05f), Shut: true));
            ShutDoors shut = new(doors);
            WalkGrid grid = bed.Grid(1, Min, Max, .5, shut);
            Asked asked = Asked.Of(bed.Engine.Spatial);
            Wayfinder ways = new(new WalkGround(new Barriers(asked.Service, bed.Session, shut)), new WalkRules { Backoff = new(4, 16) });
            Walker walker = new(1, new(0, 0, 5), 0, Bed.Person);
            List<ulong> searched = [];
            ulong step = 0;
            for (; step < 60;)
            {
                asked.Clear();
                WalkStep next = ways.Step(walker, To(new(0, 0, -5), ++step) with { NoRoute = NoRoute.Wait });
                Assert.Equal((WalkKind.Stay, false), (next.Kind, next.Joined));
                if (asked.Steps.Count > 0) searched.Add(step);
            }
            Assert.Equal([1UL, 5, 13, 29, 45], searched);

            doors.Set(7, shut: false);
            grid.Update();
            WalkStep open = ways.Step(walker, To(new(0, 0, -5), ++step) with { NoRoute = NoRoute.Wait });
            Assert.Equal((WalkKind.Walk, true), (open.Kind, open.Joined));
        });
    }

    [Theory]
    [InlineData(NoRoute.GoNear, false)]
    [InlineData(NoRoute.Wait, false)]
    [InlineData(NoRoute.GoNear, true)]
    [InlineData(NoRoute.Wait, true)]
    public void One_waiting_with_no_route_gets_out_at_once_when_it_is_flooded_or_pushed_into_a_flood(NoRoute choice, bool pushed) =>
        Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            Patch flood = new(new(-3, 0, .2f), new(3, 1, 3)) { Closed = pushed };
            WalkGrid grid = bed.Grid(1, Min, Max, .5, flood);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            Wayfinder ways = new(ground, new WalkRules { WayOut = new NearestOut(ground, [grid], new(8, 1.5f)), Backoff = new(600, 600) });
            Figure figure = new(1, new(0, 0, pushed ? 5 : 1), Bed.Person);
            WalkRequest Behind(ulong step) => To(new(0, 0, -5), step) with { NoRoute = choice };
            ulong step = 0;
            // It has come as near as it can, round the flood if there is one, and won't ask again for twenty seconds.
            for (; step < 150; figure.Place(ways.Step(figure.Walker, Behind(++step)))) { }
            Assert.Equal(WalkKind.Stay, ways.Step(figure.Walker, Behind(++step)).Kind);
            if (pushed) figure.Feet = new(0, 0, 2);
            flood.Closed = true;
            grid.Update();
            for (int wading = 0; wading < 60 && !ground.Admits(1, figure.Feet); wading++)
            {
                WalkStep next = ways.Step(figure.Walker, Behind(++step));
                Assert.Equal((WalkKind.WayOut, NavigationPathOutcome.StartBlocked), (next.Kind, next.Route));
                figure.Place(next);
            }
            Assert.True(ground.Admits(1, figure.Feet), $"It still stands in the flood at {figure.Feet}.");
        });

    [Theory]
    [InlineData(NoRoute.GoNear, false)]
    [InlineData(NoRoute.Wait, false)]
    [InlineData(NoRoute.GoNear, true)]
    [InlineData(NoRoute.Wait, true)]
    public void One_waiting_with_no_route_gets_out_however_short_the_shove_that_put_it_in_a_flood(NoRoute choice, bool goalOffTheGrid) =>
        Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            // It waits by the wall, or where it stands when its goal is off the grid, and the flood begins at its side.
            Patch flood = new(new(.5f, 0, .2f), new(3, 1, 3)) { Closed = true };
            WalkGrid grid = bed.Grid(1, Min, Max, .5, flood);
            Asked asked = Asked.Of(bed.Engine.Spatial);
            WalkGround ground = new(new Barriers(asked.Service, bed.Session));
            Wayfinder ways = new(ground, new WalkRules { WayOut = new NearestOut(ground, [grid], new(8, 1.5f)), Backoff = new(600, 600) });
            Figure figure = new(1, new(.49f, 0, .75f), Bed.Person);
            WalkRequest Behind(ulong step) => To(new(.49f, 0, goalOffTheGrid ? -30 : -5), step) with { NoRoute = choice };
            ulong step = 0;
            for (; step < 60; figure.Place(ways.Step(figure.Walker, Behind(++step)))) { }
            Assert.Equal(WalkKind.Stay, ways.Step(figure.Walker, Behind(++step)).Kind);
            Vector3 stood = figure.Feet;
            // Shoved about its own open cell it goes on waiting, and looks for no route.
            figure.Feet = stood - Vector3.UnitX * .02f;
            asked.Clear();
            Assert.Equal(WalkKind.Stay, ways.Step(figure.Walker, Behind(++step)).Kind);
            Assert.DoesNotContain(asked.Steps, asks => asks.Target.Z < 0);

            figure.Feet = stood with { X = .51f };
            WalkStep next = ways.Step(figure.Walker, Behind(++step));
            Assert.Equal((WalkKind.WayOut, NavigationPathOutcome.StartBlocked), (next.Kind, next.Route));
        });

    [Theory]
    [InlineData(.501f)]
    [InlineData(.51f)]
    [InlineData(.6f)]
    [InlineData(.9f)]
    public void One_shoved_off_its_whole_route_into_a_flood_beside_it_gets_out(float x) => Bed.Run([], bed =>
    {
        // The way runs down the middle of a column of cells, and the flood begins at the column's edge.
        Patch flood = new(new(.5f, 0, -7), new(3, 1, 7)) { Closed = true };
        WalkGrid grid = bed.Grid(1, Min, Max, .5, flood);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Wayfinder ways = new(ground, new WalkRules { WayOut = new NearestOut(ground, [grid], new(8, 1.5f)) });
        WalkRoute route = new(grid, drift: 1);
        Figure figure = new(1, new(.25f, 0, 5), Bed.Person);
        WalkRequest On(ulong step) => To(new(.25f, 0, -5), step) with { Route = route };
        ulong step = 0;
        for (; step < 20; figure.Place(ways.Step(figure.Walker, On(++step)))) { }
        Assert.True(route.Planned && route.Index > 0);
        // Wherever along the leg it is.
        Vector3 from = route.Points[route.Index - 1], to = route.Points[route.Index];
        for (float along = 0; along <= 1; along += .25f)
        {
            Vector3 feet = Vector3.Lerp(from, to, along) with { X = x };
            WalkStep next = ways.Step(new(1, feet, 0, Bed.Person), On(++step));
            Assert.Equal((WalkKind.WayOut, NavigationPathOutcome.StartBlocked), (next.Kind, next.Route));
        }
    });

    [Theory]
    [InlineData(.25)]
    [InlineData(.5)]
    [InlineData(1)]
    public void One_on_a_whole_route_never_cuts_a_corner_over_closed_cells(double cell) => Bed.Run([], bed =>
    {
        // Its way bends round two floods, one after the other from either side, with room between.
        Patch left = new(new(-8, 0, 1), new(2, 1, 3)) { Closed = true }, right = new(new(-2, 0, -3), new(8, 1, -1.01f)) { Closed = true };
        WalkGrid grid = bed.Grid(1, Min, Max, cell, left, right);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Wayfinder ways = new(ground, new WalkRules());
        foreach (float x in new[] { -3.1f, -.6f, .05f, 1.4f, 2.9f })
        {
            WalkRoute route = new(grid, drift: 1);
            Figure figure = new(1, new(x, 0, 5.1f), Bed.Person);
            Vector3 goal = new(.3f, 0, -6);
            for (ulong step = 1; step <= 400 && Figures.Planar(figure.Feet - goal) > .05f; step++)
            {
                WalkStep next = ways.Step(figure.Walker, To(goal, step) with { Route = route });
                Assert.True(next is { Kind: WalkKind.Walk, Joined: true } && ground.Admits(1, next.Feet), $"{next} from {figure.Feet}, having set out at x {x}");
                figure.Place(next);
            }
            Assert.True(Figures.Planar(figure.Feet - goal) <= .05f, $"It stopped at {figure.Feet}.");
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_in_a_flood_gets_out_though_no_grid_holds_where_it_is_going(bool second) => Bed.Run([], bed =>
    {
        Patch flood = new(new(-2, 0, 0), new(2, 1, 3)) { Closed = true };
        WalkGrid grid = bed.Grid(1, Min, Max, .5, flood);
        if (second) bed.Grid(2, new(9, -2, 9), new(12, 4, 12));
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Wayfinder ways = new(ground, new WalkRules { WayOut = new NearestOut(ground, [grid], new(8, 1.5f)), Backoff = new(600, 600) });
        Figure figure = new(1, new(0, 0, 1), Bed.Person);
        WalkRequest request = To(new(0, 0, -15), 0) with { Grids = second ? [1, 2] : [1] };
        Assert.Equal(NavigationPathOutcome.GoalNotWalkable, ground.Ask(1, new(0, 0, 5), request.Goal, 1, 8192).Outcome);
        for (ulong step = 1; step <= 60 && !ground.Admits(1, figure.Feet); step++)
        {
            WalkStep next = ways.Step(figure.Walker, request with { Step = step });
            Assert.Equal((WalkKind.WayOut, NavigationPathOutcome.StartBlocked), (next.Kind, next.Route));
            figure.Place(next);
        }
        Assert.True(ground.Admits(1, figure.Feet), $"It still stands in the flood at {figure.Feet}.");
    });

    [Fact]
    public void A_flyer_is_set_down_no_higher_than_the_ceiling_leaves_room_for() =>
        // A wall to stand too near, and a ceiling 2.4 m up.
        Bed.Run([new(new(-20, 0, -.2f), new(20, 2.4f, .2f)), new(new(-20, 2.4f, -20), new(20, 3, 20))], bed =>
        {
            WalkGrid grid = bed.Grid(1, Min, new(8, 2.3f, 8));
            Wayfinder ways = Ways(bed, new WalkRules { Footing = new Footing(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), [grid], new(4, 1.5f), 2, 600) });
            BodySize body = new(.3f, .8f);
            WalkStep next = ways.Step(new(1, new(0, 1, .3f), 0, body), To(new(0, 0, 5), 1) with { Height = 2 });
            Assert.Equal(WalkKind.SetDown, next.Kind);
            Assert.InRange(next.Feet.Y + body.Height, 2.3f, 2.401f);
        });

    [Fact]
    public void One_off_the_grid_is_never_set_down_past_a_wall() => Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
    {
        WalkGrid grid = bed.Grid(1, Min, Max);
        // Only the wall's far side is joined to the street, though the near side is nearer.
        Vector3 street = new(0, 0, -5);
        bool near = false;
        Footing footing = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), [grid], new(4, 1.5f), within: 2, againAfter: 600, (on, _, place) => near || on.Joined(place, street, 4096));
        // Nor when the game's own rule says to.
        foreach (IFooting rule in new IFooting[] { footing, new Always(new(0, 0, -.75f)) })
        {
            Wayfinder ways = Ways(bed, new WalkRules { Footing = rule });
            Figure figure = new(1, new(0, 0, .3f), Bed.Person);
            Assert.Equal(WalkKind.Straight, ways.Step(figure.Walker, To(street, 1)).Kind);
        }
        // Nothing was set down, so nothing keeps it from the ground on its own side.
        near = true;
        WalkStep beside = Ways(bed, new WalkRules { Footing = footing }).Step(new(1, new(0, 0, .3f), 0, Bed.Person), To(street, 2));
        Assert.Equal(WalkKind.SetDown, beside.Kind);
        Assert.InRange(beside.Feet.Z, .4f, 1);
    });

    [Theory]
    [InlineData(NoRoute.GoNear)]
    [InlineData(NoRoute.Wait)]
    public void With_no_route_it_goes_near_or_waits_as_the_game_chose(NoRoute choice) =>
        Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            WalkGrid grid = bed.Grid(1, Min, Max);
            Wayfinder ways = Ways(bed, new WalkRules { Backoff = new(8, 64) });
            Figure step = new(1, new(3, 0, 5), Bed.Person), whole = new(2, new(3, 0, 5), Bed.Person);
            WalkRoute route = new(grid, drift: 1);
            for (ulong count = 1; count <= 150; count++)
            {
                step.Place(ways.Step(step.Walker, To(new(0, 0, -5), count) with { NoRoute = choice }));
                whole.Place(ways.Step(whole.Walker, To(new(0, 0, -5), count) with { NoRoute = choice, Route = route }));
            }
            Assert.All(new[] { step, whole }, figure =>
            {
                if (choice == NoRoute.Wait) Assert.Equal(new(3, 0, 5), figure.Feet);
                else Assert.InRange(figure.Feet.Z, .4f, 1.1f);
                // Either way it faces what it waits for.
                Assert.True(Vector3.Dot(Facing.Forward(figure.Yaw), Vector3.Normalize(new Vector3(0, 0, -5) - figure.Feet)) > .99f);
            });
        });

    /// <summary>A game's rule that sets everyone down at one place.</summary>
    private sealed class Always(Vector3 place) : IFooting
    {
        public Vector3? StandIn(in FootingAsk ask) => place;
        public bool SetDown(in Walker walker, Vector3 floor, Vector3 footing, ulong step) => true;
        public void Forget(ulong walker) { }
    }

    private static Wayfinder Ways(Bed bed, WalkRules rules) => new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), rules);
    private static WalkRequest To(Vector3 goal, ulong step) => new(goal, Bed.Speed * Seconds, Seconds, [1], 8192, step);
}
