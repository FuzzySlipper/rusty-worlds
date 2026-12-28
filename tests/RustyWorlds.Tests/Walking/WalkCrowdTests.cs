using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>Walkers that the Engine's crowd walks together, and a game that puts each where it is told, or doesn't.</summary>
public sealed class WalkCrowdTests
{
    private const float Seconds = 1f / 60, Speed = 3;
    private static readonly BodySize Rat = new(.4f, .8f);

    /// <summary>How near its goal the crowd leaves one that stands still there, in metres.</summary>
    private const float Near = .35f;

    /// <summary>A place for each beyond the wall, well apart.</summary>
    private static Vector3 Place(Figure figure) => new(-5 + 2 * ((int)figure.Id - 100), 0, -5);

    /// <summary>A wall across the floor with a doorway a metre wide in it.</summary>
    private static readonly Solid[] Doorway = [new(new(-12, 0, -.2f), new(-.5f, 3, .2f)), new(new(.5f, 0, -.2f), new(12, 3, .2f))];

    [Fact]
    public void A_pack_comes_through_a_doorway_and_nobody_stands_in_another() => Bed.Run(Doorway, bed =>
    {
        Pack pack = new(bed, [.. Enumerable.Range(0, 6).Select(i => new Vector3(-1 + i % 3, 0, 3 + i / 3))]);
        float closest = float.MaxValue;
        for (int step = 0; step < 600; step++)
        {
            pack.Step(figure => pack.Goes(figure, Place(figure)));
            closest = MathF.Min(closest, pack.Figures.Closest());
        }
        Assert.All(pack.Figures.All, figure => Assert.True(Figures.Planar(figure.Feet - Place(figure)) < Near, pack.Figures.Where()));
        Assert.Equal(0, pack.TimesStuck);
        Assert.True(closest > -.05f, $"Two stood {-closest:0.00} m in each other.");
    });

    [Fact]
    public void One_that_asks_and_is_not_put_there_holds_its_ground_and_goes_on_from_there() => Bed.Run([], bed =>
    {
        Pack pack = new(bed, new Vector3(0, 0, 3), new Vector3(0, 0, 5));
        Figure strikes = pack.Figures.All[0];
        for (int step = 0; step < 30; step++) pack.Step(figure => pack.Goes(figure, new(0, 0, -6)));
        Vector3 stood = strikes.Feet;
        float closest = float.MaxValue;
        for (int step = 0; step < 120; step++)
        {
            pack.Step(figure =>
            {
                WalkStep next = pack.Goes(figure, new(0, 0, -6), put: figure != strikes);
                if (figure == strikes) Assert.True(Vector3.Distance(next.Feet, stood) < Speed * Seconds * 1.5f, $"Told to go {Vector3.Distance(next.Feet, stood):0.00} m at once after {step} steps.");
            });
            closest = MathF.Min(closest, pack.Figures.Closest());
        }
        Assert.Equal(stood, strikes.Feet);
        Assert.True(closest > -.05f, $"The other went {-closest:0.00} m into it.");
        Assert.True(pack.Figures.All[1].Feet.Z < stood.Z - 1, $"The other never got by: {pack.Figures.Where()}");
        Vector3 before = strikes.Feet;
        for (int step = 0; step < 30; step++) pack.Step(figure => pack.Goes(figure, new(0, 0, -6)));
        Assert.InRange(Vector3.Distance(before, strikes.Feet), 1f, Speed * .5f + .05f);
    });

    [Fact]
    public void One_at_rest_in_a_passage_makes_way_and_one_that_asks_for_nothing_does_not() => Bed.Run([new(new(-1.2f, 0, -8), new(-1, 3, 8)), new(new(1, 0, -8), new(1.2f, 3, 8))], bed =>
    {
        foreach (bool rests in new[] { true, false })
        {
            Pack pack = new(bed, new Vector3(0, 0, 0), new Vector3(0, 0, 4));
            (Figure stands, Figure comes) = (pack.Figures.All[0], pack.Figures.All[1]);
            float aside = 0;
            for (int step = 0; step < 600; step++)
            {
                pack.Step(figure =>
                {
                    if (figure == comes) pack.Goes(figure, new(0, 0, -5));
                    else if (rests) figure.Place(pack.Ways.Rest(figure.Walker, comes.Feet, Seconds));
                });
                aside = MathF.Max(aside, Figures.Planar(stands.Feet));
            }
            if (rests) Assert.True(aside > .1f && comes.Feet.Z < -4.5f, $"Nobody made way: {pack.Figures.Where()}");
            else Assert.True(aside == 0 && comes.Feet.Z > 0, $"It gave ground, or was gone through: {pack.Figures.Where()}");
        }
    });

    [Theory]
    [InlineData(null, false)]
    [InlineData(.5f, true)]
    public void One_stuck_behind_others_who_hold_their_ground_looks_for_a_gap_once_it_is_out_of_patience(float? restless, bool looks) => Bed.Run(Doorway, bed =>
    {
        // Who asks for nothing holds its ground: one stands in the doorway, and the other wants to go through.
        Pack pack = new(bed, null, new(Narrows: .9f, Restless: restless), [new(0, 0, .3f), new(.1f, 0, 3)]);
        Figure waits = pack.Figures.All[1];
        float walked = 0f, left = float.MaxValue, right = float.MinValue;
        for (int step = 0; step < 600; step++)
        {
            Vector3 stood = waits.Feet;
            pack.Step(figure => { if (figure == waits) pack.Goes(figure, new(0, 0, -4)); });
            if (step < 240) continue;
            walked += Figures.Planar(waits.Feet - stood);
            (left, right) = (MathF.Min(left, waits.Feet.X), MathF.Max(right, waits.Feet.X));
        }
        Assert.True(looks ? walked > 1f && right - left > .5f : walked < .1f, $"It went {walked:0.00} m, from {left:0.00} to {right:0.00}.");
        Assert.True(waits.Feet.Z > 0f, "It came through one who holds its ground.");
        Assert.True(pack.Figures.Closest() > -.1f, pack.Figures.Where());
    });

    [Fact]
    public void In_a_press_everyone_faces_where_it_heads_and_not_where_it_is_shoved() => Bed.Run([], bed =>
    {
        Pack pack = new(bed, [.. Enumerable.Range(0, 6).Select(i => new Vector3(-1 + i % 3, 0, 3 + i / 3))]);
        Vector3 goal = new(0, 0, -4);
        for (int step = 0; step < 180; step++)
            pack.Step(figure =>
            {
                Vector3 way = goal - figure.Feet;
                Assert.True(Vector3.Dot(Facing.Forward(pack.Goes(figure, goal).Yaw), way) >= 0, $"{figure.Id} turned its back on the way after {step} steps.");
            });
    });

    [Fact]
    public void One_that_its_game_throws_back_goes_on_from_where_it_lands() => Bed.Run([], bed =>
    {
        Pack pack = new(bed, new Vector3(0, 0, 5));
        Figure thrown = pack.Figures.All[0];
        for (int step = 0; step < 40; step++) pack.Step(figure => pack.Goes(figure, new(0, 0, -5)));
        thrown.Feet += new Vector3(2, 0, 1.5f);
        Vector3 landed = thrown.Feet;
        pack.Step(figure => pack.Goes(figure, new(0, 0, -5)));
        Assert.True(Vector3.Distance(landed, thrown.Feet) < Speed * Seconds * 1.5f, $"It was drawn {Vector3.Distance(landed, thrown.Feet):0.00} m back.");
        for (int step = 0; step < 300; step++) pack.Step(figure => pack.Goes(figure, new(0, 0, -5)));
        Assert.True(Figures.Planar(thrown.Feet - new Vector3(0, 0, -5)) < .1f, pack.Figures.Where());
    });

    /// <summary>The grid loses the cell under one on its way, as beside a wall in a press, while the crowd has thought of its next step already.</summary>
    [Fact]
    public void One_that_walks_goes_on_where_the_grid_has_no_cell_for_it_and_one_put_there_does_not() => Bed.Run([], bed =>
    {
        foreach (bool put in new[] { false, true })
        {
            Pack pack = new(bed, new Vector3(0, 0, 5));
            Figure walks = pack.Figures.All[0];
            for (int step = 0; step < 30; step++) pack.Step(figure => pack.Goes(figure, new(0, 0, -5)));
            if (put) walks.Feet += new Vector3(1, 0, 0);
            Vector3 stood = walks.Feet;
            // The grid is derived again and ends a little before it.
            pack.Ends(stood.Z - 1.5f);
            WalkStep next = default;
            pack.Step(figure => next = pack.Goes(figure, new(0, 0, -5)));
            Assert.Equal(put ? WalkKind.Straight : WalkKind.Walk, next.Kind);
            if (!put) Assert.InRange(stood.Z - walks.Feet.Z, Speed * Seconds * .8f, Speed * Seconds * 1.2f);
        }
    });

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void One_that_circles_its_target_keeps_its_distance(int side) => Bed.Run([], bed =>
    {
        Pack pack = new(bed, new Vector3(0, 0, 3));
        Pursuit pursuit = new(pack.Ways);
        Figure circles = pack.Figures.All[0];
        PursuitMemory memory = default;
        float nearest = float.MaxValue, farthest = 0f, round = 0f;
        for (ulong step = 1; step <= 240; step++)
        {
            Vector3 stood = circles.Feet;
            pack.Step(figure => figure.Place(pursuit.Step(figure.Walker, ref memory, new Quarry(99, Vector3.Zero, .3f, Noticed: true, InSight: true, Figures.Planar(figure.Feet)),
                new PursuitOrder(PursuitMove.Strafe, 1.5f) { Side = side }, new Gait(Speed * Seconds, Seconds, [1], 8192, step)).Walk));
            round += Figures.Planar(circles.Feet - stood);
            (nearest, farthest) = (MathF.Min(nearest, Figures.Planar(circles.Feet)), MathF.Max(farthest, Figures.Planar(circles.Feet)));
        }
        Assert.True(nearest > 2.8f && farthest < 3.2f, $"It came from 3 m to between {nearest:0.00} and {farthest:0.00} m.");
        Assert.True(round > 10f, $"In four seconds it went {round:0.0} m.");
    });

    [Fact]
    public void Two_put_into_each_other_walk_apart_and_do_not_jump() => Bed.Run([], bed =>
    {
        Pack pack = new(bed, new Vector3(-.1f, 0, 0), new Vector3(.1f, 0, 0));
        float most = 0f;
        for (int step = 0; step < 60; step++)
        {
            Vector3[] stood = [.. pack.Figures.All.Select(figure => figure.Feet)];
            pack.Step(figure => pack.Goes(figure, figure.Feet + new Vector3(0, 0, -5)));
            foreach ((Figure figure, Vector3 at) in pack.Figures.All.Zip(stood)) most = MathF.Max(most, Figures.Planar(figure.Feet - at));
        }
        Assert.True(most < Speed * Seconds + .005f, $"One went {most:0.000} m in a step.");
        Assert.True(pack.Figures.Closest() > -.01f, pack.Figures.Where());
    });

    [Fact]
    public void One_that_is_down_is_in_nobodys_way() => Bed.Run(Doorway, bed =>
    {
        Pack pack = new(bed, new Vector3(0, 0, 0), new Vector3(0, 0, 4));
        pack.Figures.All[0].Down = true;
        for (int step = 0; step < 240; step++) pack.Step(figure => pack.Goes(figure, new(0, 0, -5)));
        Assert.True(Figures.Planar(pack.Figures.All[1].Feet - new Vector3(0, 0, -5)) < .1f, pack.Figures.Where());
    });

    [Fact]
    public void A_pack_waits_at_a_shut_door_and_all_of_it_comes_through_once_somebody_opens_it() => Bed.Run(Doorway, bed =>
    {
        TestDoors door = new(new Door(7, new(-.5f, 0, -.05f), new(.5f, 2.5f, .05f), true));
        Pack pack = new(bed, new ShutDoors(door), new(), [.. Enumerable.Range(0, 6).Select(i => new Vector3(-1 + i % 3, 0, 3 + i / 3))]);
        for (int step = 0; step < 240; step++) pack.Step(figure => pack.Goes(figure, Place(figure)));
        Assert.All(pack.Figures.All, figure => Assert.True(figure.Feet.Z > 0, pack.Figures.Where()));
        Assert.True(pack.Figures.Closest() > -.05f, pack.Figures.Where());
        // They only wait, however long it takes.
        Assert.Equal(0, pack.TimesStuck);
        door.Shut(false);
        for (int step = 0; step < 600; step++) pack.Step(figure => pack.Goes(figure, Place(figure)));
        Assert.All(pack.Figures.All, figure => Assert.True(Figures.Planar(figure.Feet - Place(figure)) < Near, pack.Figures.Where()));
    });

    /// <summary>
    /// A town's own grid may know nothing of its doors. The leaf stops whoever comes to it all the same, from close behind it and in a lunge as
    /// well, and nobody is shoved through it who stands there.
    /// </summary>
    [Theory]
    [InlineData(1.3f)]
    [InlineData(4.8f)]
    [InlineData(14f)]
    public void Nobody_goes_through_a_shut_door_that_the_grid_does_not_know(float speed) => Bed.Run(Doorway, bed =>
    {
        ShutDoors shut = new(new TestDoors(new Door(7, new(-.5f, 0, -.05f), new(.5f, 2.5f, .05f), true)));
        foreach (float from in new[] { 3f, .6f, -.6f })
            foreach (bool rests in new[] { false, true })
            {
                float side = MathF.Sign(from);
                Pack pack = new(bed, shut, new(Narrows: .9f), [new(.1f, 0, from), .. rests ? [new Vector3(0, 0, side * .5f), new(.2f, 0, from + side)] : Array.Empty<Vector3>()], knows: false);
                for (int step = 0; step < 180; step++)
                {
                    pack.Step(figure =>
                    {
                        if (rests && figure.Id == 101) figure.Place(pack.Ways.Rest(figure.Walker, Vector3.Zero, Seconds));
                        else pack.Goes(figure, new(0, 0, -side * 2), speed: speed);
                    });
                    Assert.All(pack.Figures.All, figure => Assert.True(figure.Feet.Z * side > .05f, $"From {from}, step {step}: {pack.Figures.Where()}"));
                }
            }
    });

    /// <summary>A wall with a place close by its end, where a body has room but the nearest cell the crowd can take one to is most of a metre off.</summary>
    private static readonly Solid ByTheEnd = new(new(-1.1f, 0, 2.8f), new(1.9f, 3, 3.1f));
    private static readonly Vector3 PastTheCells = new(1.8f, 0, 2.45f);

    [Fact]
    public void One_whose_goal_lies_past_the_cells_goes_all_the_way_and_rests_there() => Bed.Run([ByTheEnd], bed =>
    {
        Pack pack = new(bed, .8, Bed.Person, new Vector3(-1, 0, 4.5f));
        Figure figure = pack.Figures.All[0];
        Walks(pack, 600, _ => PastTheCells);
        Assert.True(Figures.Planar(figure.Feet - PastTheCells) < .06f, $"It stands at {figure.Feet}.");
        for (int step = 0; step < 300; step++)
        {
            pack.Step(one => one.Place(pack.Ways.Rest(one.Walker, PastTheCells, Seconds)));
            Assert.True(Figures.Planar(figure.Feet - PastTheCells) < .06f, $"At rest it was drawn off to {figure.Feet}.");
        }
        Vector3 back = new(-1, 0, 4.5f);
        Walks(pack, 600, _ => back);
        Assert.True(Figures.Planar(figure.Feet - back) < Near, $"It never got away again, and stands at {figure.Feet}.");
    });

    [Fact]
    public void One_gone_past_the_cells_is_back_with_the_crowd_when_its_goal_creeps_away() => Bed.Run([ByTheEnd], bed =>
    {
        Pack pack = new(bed, .8, Bed.Person, new Vector3(-1, 0, 4.5f));
        Walks(pack, 600, _ => PastTheCells);
        Figure figure = pack.Figures.All[0];
        // A goal that only trembles leaves it where it is.
        for (int step = 0; step < 120; step++)
        {
            Walks(pack, 1, _ => PastTheCells + Vector3.UnitX * (step % 2 == 0 ? .03f : -.03f));
            Assert.True(Figures.Planar(figure.Feet - PastTheCells) < .06f, $"It was drawn off to {figure.Feet}.");
        }
        Vector3 goal = PastTheCells;
        for (int step = 0; step < 200; step++)
        {
            // Four centimetres a step: never far from where it was the step before.
            goal.Z -= .04f;
            Walks(pack, 1, _ => goal);
        }
        // By itself it would stand on the goal in every step. The crowd has it gain speed and slow down behind it.
        Assert.InRange(Figures.Planar(figure.Feet - goal), .2f, 2f);
        Vector3 stood = figure.Feet;
        Walks(pack, 300, _ => goal);
        Assert.True(Figures.Planar(figure.Feet - goal) < Near && figure.Feet != stood, $"It stands at {figure.Feet}.");
    });

    [Fact]
    public void Two_who_change_places_where_one_place_lies_past_the_cells_get_there() => Bed.Run([ByTheEnd], bed =>
    {
        Vector3 other = new(-1, 0, 4.5f);
        Pack pack = new(bed, .8, Bed.Person, other, new Vector3(3, 0, 0));
        (Figure first, Figure second) = (pack.Figures.All[0], pack.Figures.All[1]);
        Walks(pack, 600, figure => figure == first ? PastTheCells : new(3, 0, 0));
        Assert.True(Figures.Planar(first.Feet - PastTheCells) < .06f, $"The first stands at {first.Feet}.");
        Walks(pack, 900, figure => figure == first ? new(3, 0, 0) : PastTheCells);
        Assert.True(Figures.Planar(second.Feet - PastTheCells) < .06f && Figures.Planar(first.Feet - new Vector3(3, 0, 0)) < Near, pack.Figures.Where());
    });

    [Fact]
    public void One_whose_place_past_the_cells_is_taken_stands_still_beside_it() => Bed.Run([ByTheEnd], bed =>
    {
        Pack pack = new(bed, .8, Bed.Person, new Vector3(-1, 0, 4.5f), new Vector3(3, 0, 0));
        Walks(pack, 900, _ => PastTheCells);
        float went = 0;
        Assert.True(pack.Figures.All.Count(figure => Figures.Planar(figure.Feet - PastTheCells) < .06f) == 1, pack.Figures.Where());
        for (int step = 0; step < 300; step++)
        {
            Vector3[] stood = [.. pack.Figures.All.Select(figure => figure.Feet)];
            Walks(pack, 1, _ => PastTheCells);
            for (int i = 0; i < stood.Length; i++) went += Figures.Planar(pack.Figures.All[i].Feet - stood[i]);
        }
        Assert.True(went < .1f, $"They went {went:0.00} m in five seconds, and stand at {pack.Figures.Where()}.");
        Assert.True(pack.Figures.Closest() > -.05f, pack.Figures.Where());
    });

    /// <summary>
    /// Thin walls at an angle to the grid, and somebody who goes round the end of one. At each the Engine's crowd once had a walker step to and fro
    /// for good (rusty-engine #13033), where one walking by itself gets by.
    /// </summary>
    public static TheoryData<double, float[]> Ends => new()
    {
        { .8, [-.610f, -1.845f, 2.384f, .601f, .257f, .206f, 2.243f, -3.435f] },
        { .8, [-2.270f, -1.147f, 1.546f, .715f, -2.954f, .179f, 2.965f, -2.214f] },
        { 1, [-2.0950f, -2.7242f, 1.2140f, 1.8795f, -1.9125f, 3.1600f, 2.2175f, -1.2555f] },
        { 1, [1.887f, -1.947f, -.886f, .343f, -.994f, -.451f, .409f, 1.402f] },
    };

    [Theory]
    [MemberData(nameof(Ends))]
    public void Nobody_is_left_standing_at_the_end_of_a_wall(double cell, float[] at) => Bed.Run([], bed =>
    {
        (Figure figure, WalkCrowd crowd) = RoundTheEnd(bed, cell, at, new());
        Vector3 goal = new(at[6], 0, at[7]);
        Assert.True(Figures.Planar(figure.Feet - goal) < Near, $"It stands at {figure.Feet}, and was stuck {crowd.TimesStuck} times.");
        // However often that was, whoever makes the game can see it, with the place.
        Assert.Equal(crowd.TimesStuck, crowd.LastStuck().Count());
        Assert.All(crowd.LastStuck(), time => Assert.True(time.Walker == figure.Id && Figures.Planar(time.Goal - goal) < .01f && Figures.Planar(time.Feet - goal) > Near, $"{time}"));
    });

    [Theory]
    [MemberData(nameof(Ends))]
    public void With_the_way_out_switched_off_the_crowd_is_seen_as_it_is(double cell, float[] at) => Bed.Run([], bed =>
    {
        (_, WalkCrowd crowd) = RoundTheEnd(bed, cell, at, new(StuckAfter: null));
        Assert.Equal(0, crowd.TimesStuck);
        Assert.Empty(crowd.LastStuck());
    });

    /// <summary>Half a minute's walk of one person at a stroll, on a grid with steps across the corners of its cells.</summary>
    private static (Figure, WalkCrowd) RoundTheEnd(Bed bed, double cell, float[] at, WalkCrowdTuning tuning)
    {
        (Vector3 low, Vector3 high) = (new(0, -1, 0), new(0, 3, 0));
        (Vector3 a, Vector3 b) = (new(at[0], 0, at[1]), new(at[2], 0, at[3]));
        bed.Lay([new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20), new(-20, 0, -20), a + low, b + low, b + high, a + high],
            [new(0, 2, 1), new(0, 3, 2), new(0, 1, 2), new(0, 2, 3), new(4, 5, 6), new(4, 6, 7), new(6, 5, 4), new(7, 6, 4)]);
        bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), cell, Bed.Person, corners: true);
        Figure figure = new(100, new(at[4], 0, at[5]), Bed.Person);
        WalkCrowd crowd = new(bed.Engine.Crowd, bed.Session, new Figures([figure]), tuning);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { Crowd = crowd });
        for (ulong step = 1; step <= 1800; step++)
        {
            figure.Place(ways.Step(figure.Walker, new(new(at[6], 0, at[7]), 1.3f * Seconds, Seconds, [1], 8192, step)));
            crowd.Step(Seconds);
        }
        return (figure, crowd);
    }

    private static void Walks(Pack pack, int steps, Func<Figure, Vector3> to)
    {
        for (int step = 0; step < steps; step++) pack.Step(figure => pack.Goes(figure, to(figure)));
    }

    [Fact]
    public void They_walk_on_from_where_they_are_when_the_origin_moves() => Bed.Run(Doorway, bed =>
    {
        Pack pack = new(bed, [.. Enumerable.Range(0, 6).Select(i => new Vector3(-1 + i % 3, 0, 3 + i / 3))]);
        Vector3 by = default;
        for (int step = 0; step < 600; step++)
        {
            if (step == 60) pack.MoveOrigin(by = new(16, 0, 0));
            pack.Step(figure =>
            {
                Vector3 before = figure.Feet;
                pack.Goes(figure, Place(figure) + by);
                // The grid is made anew after the move, and one in the doorway is put on a cell of it: by a few centimetres, once.
                Assert.True(Vector3.Distance(before, figure.Feet) < .1f, $"{figure.Id} went {Vector3.Distance(before, figure.Feet):0.00} m in step {step}.");
            });
        }
        Assert.All(pack.Figures.All, figure => Assert.True(Figures.Planar(figure.Feet - Place(figure) - by) < Near, pack.Figures.Where()));
    });

    [Fact]
    public void The_same_fight_twice_is_the_same_to_the_last_bit() => Bed.Run(Doorway, bed =>
    {
        Vector3[] Walked()
        {
            Pack pack = new(bed, [.. Enumerable.Range(0, 6).Select(i => new Vector3(-1 + i % 3, 0, 3 + i / 3))]);
            for (int step = 0; step < 300; step++) pack.Step(figure => pack.Goes(figure, new(0, 0, -4), put: (step + (int)figure.Id) % 90 > 20));
            return [.. pack.Figures.All.Select(figure => figure.Feet)];
        }
        Assert.Equal(Walked(), Walked());
    });

    [Fact]
    public void Walking_together_allocates_nothing() => Bed.Run(Doorway, bed =>
    {
        Pack pack = new(bed, [.. Enumerable.Range(0, 24).Select(i => new Vector3(-3 + i % 6, 0, 3 + i / 6))]);
        Action<Figure> goes = figure => pack.Goes(figure, new(0, 0, -4));
        for (int step = 0; step < 60; step++) pack.Step(goes);
        int none = 0;
        for (int step = 0; step < 120; step++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            pack.Step(goes);
            if (GC.GetAllocatedBytesForCurrentThread() == before) none++;
        }
        Assert.True(none > 110, $"Only {none} of 120 steps allocated nothing.");
    });

    private sealed class Pack
    {
        private readonly WalkGrid grid;
        private readonly WalkCrowd crowd;
        private readonly ulong[] grids = [1];
        private ulong step;

        private readonly Bed bed;

        internal Pack(Bed bed, params Vector3[] feet) : this(bed, null, new(), feet) { }

        internal Pack(Bed bed, double cell, BodySize body, params Vector3[] feet) : this(bed, null, new(), feet, cell: cell, body: body) { }

        internal Pack(Bed bed, ShutDoors? doors, WalkCrowdTuning tuning, Vector3[] feet, bool knows = true, double cell = .5, BodySize? body = null)
        {
            this.bed = bed;
            Figures = new([.. feet.Select((at, index) => new Figure(100 + (ulong)index, at, body ?? Rat))]);
            grid = bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), cell, doors is null || !knows ? [] : [doors]);
            crowd = new(bed.Engine.Crowd, bed.Session, Figures, tuning);
            Ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, doors)), new WalkRules { Crowd = crowd });
        }

        internal Figures Figures { get; }
        internal Wayfinder Ways { get; }
        internal int TimesStuck => crowd.TimesStuck;

        internal WalkStep Goes(Figure figure, Vector3 goal, bool put = true, float speed = Speed)
        {
            WalkStep next = Ways.Step(figure.Walker, new(goal, speed * Seconds, Seconds, grids, 8192, step));
            if (put) figure.Place(next);
            return next;
        }

        internal void Ends(float z) => grid.Derive(new(-12, -2, -12), new(12, 4, z));

        internal void MoveOrigin(Vector3 by)
        {
            bed.MoveOrigin(by);
            foreach (Figure figure in Figures.All) figure.MoveOrigin(by);
            grid.MoveOrigin(by);
            Ways.MoveOrigin(by);
        }

        internal void Step(Action<Figure> each)
        {
            step++;
            grid.Update();
            foreach (Figure figure in Figures.All) each(figure);
            crowd.Step(Seconds);
        }
    }
}
