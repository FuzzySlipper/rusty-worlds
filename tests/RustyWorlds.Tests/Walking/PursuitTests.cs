using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>What a walker does about its target, step by step, on the real Engine: the game decides, and is told when a strike is due.</summary>
public sealed class PursuitTests
{
    private const float Seconds = 1f / 30, Stride = Bed.Speed * Seconds;
    private static readonly PursuitOrder Chase = new(PursuitMove.Chase, 1.5f);

    [Theory]
    [InlineData(20, true)]
    [InlineData(2, false)]
    public void The_reach_the_game_gives_decides_whether_a_strike_is_due(float reach, bool due) => Field((_, pursuit) =>
    {
        PursuitMemory memory = default;
        PursuitStep step = pursuit.Step(At(0, 0), ref memory, Seen(0, -8), Chase with { Reach = reach }, Gait(1));
        Assert.Equal((due ? PursuitState.Strike : PursuitState.Chase, due), (step.State, step.StrikeDue));
        Assert.Equal(due ? WalkKind.Stay : WalkKind.Walk, step.Walk.Kind);
        Assert.Equal(step.State, memory.State);
    });

    [Fact]
    public void A_strike_waits_for_a_clear_line_and_for_the_game_to_allow_it() => Field((_, pursuit) =>
    {
        PursuitMemory memory = default;
        PursuitStep hidden = pursuit.Step(At(0, 0), ref memory, Seen(0, -1) with { InSight = false }, Chase, Gait(1));
        Assert.Equal((PursuitState.Chase, false), (hidden.State, hidden.StrikeDue));
        PursuitStep refused = pursuit.Step(At(0, 0), ref memory, Seen(0, -1), Chase with { MayStrike = false }, Gait(2));
        Assert.False(refused.StrikeDue);
        // Holding, it strikes from where it stands but doesn't close in.
        PursuitStep holds = pursuit.Step(At(0, 0), ref memory, Seen(0, -1), Chase with { Move = PursuitMove.Hold }, Gait(3));
        Assert.True(holds.StrikeDue);
        PursuitStep far = pursuit.Step(At(0, 0), ref memory, Seen(0, -8), Chase with { Move = PursuitMove.Hold }, Gait(4));
        Assert.Equal((PursuitState.Idle, WalkKind.Stay, false), (far.State, far.Walk.Kind, far.StrikeDue));
    });

    [Fact]
    public void With_no_target_or_no_reach_or_nothing_noticed_it_stays_idle() => Field((_, pursuit) =>
    {
        PursuitMemory memory = default;
        Assert.Equal(PursuitState.Idle, pursuit.Step(At(0, 0), ref memory, null, Chase, Gait(1)).State);
        Assert.Equal(PursuitState.Idle, pursuit.Step(At(0, 0), ref memory, Seen(0, -8), Chase with { Reach = null }, Gait(2)).State);
        Assert.Equal(PursuitState.Idle, pursuit.Step(At(0, 0), ref memory, Seen(0, -8) with { Noticed = false }, Chase, Gait(3)).State);
        // Down, it forgets everyone.
        pursuit.Step(At(0, 0), ref memory, Seen(0, -8), Chase, Gait(4));
        PursuitStep down = pursuit.Step(At(0, 0) with { Down = true }, ref memory, Seen(0, -8), Chase, Gait(5));
        Assert.Equal((PursuitState.Idle, WalkKind.Stay), (down.State, down.Walk.Kind));
        Assert.Equal(default, memory);
    });

    [Theory]
    [InlineData(PursuitMove.Retreat)]
    [InlineData(PursuitMove.Strafe)]
    public void Backing_off_and_circling_it_faces_its_target(PursuitMove move) => Field((_, pursuit) =>
    {
        PursuitMemory memory = default;
        Figure figure = new(1, new(0, 0, 3), Bed.Person);
        for (ulong step = 1; step <= 30; step++)
        {
            PursuitStep next = pursuit.Step(figure.Walker, ref memory, Seen(figure.Feet, 0, 0), Chase with { Move = move }, Gait(step));
            Assert.Equal((move == PursuitMove.Retreat ? PursuitState.Retreat : PursuitState.Strafe, WalkKind.Walk), (next.State, next.Walk.Kind));
            figure.Place(next.Walk);
            Assert.True(Vector3.Dot(Facing.Forward(figure.Yaw), Vector3.Normalize(-figure.Feet)) > .98f);
        }
        float away = Figures.Planar(figure.Feet);
        if (move == PursuitMove.Retreat) Assert.InRange(away, 5.5f, 6.1f);
        else
        {
            // It keeps its distance, all the way round to its side.
            Assert.InRange(away, 2.8f, 3.1f);
            Assert.True(figure.Feet.X is > 1.5f or < -1.5f, $"It went to {figure.Feet}.");
        }
    });

    /// <summary>
    /// A niche open only where the walker comes from, with the ground beyond its end a way round. Whoever backs or circles into it could
    /// go no further, was sent a step back out on that way, and found its own way free again.
    /// </summary>
    [Theory]
    [InlineData(PursuitMove.Retreat, 0f, .5)]
    [InlineData(PursuitMove.Retreat, .3f, .5)]
    [InlineData(PursuitMove.Retreat, 0f, .8)]
    [InlineData(PursuitMove.Strafe, 0f, .5)]
    [InlineData(PursuitMove.Strafe, .3f, .5)]
    [InlineData(PursuitMove.Strafe, 0f, .8)]
    public void One_that_backs_or_circles_into_a_niche_stands_still_at_its_end(PursuitMove move, float aside, double cell)
    {
        // Three walls about the walker, who stands at 3 m from its target: behind it, or on the side it circles to.
        Solid[] niche = move == PursuitMove.Retreat
            ? [new(new(-1.2f, 0, 4.5f), new(1.2f, 3, 4.7f)), new(new(-1.2f, 0, 2), new(-1, 3, 4.5f)), new(new(1, 0, 2), new(1.2f, 3, 4.5f))]
            : [new(new(1.5f, 0, 1.6f), new(1.7f, 3, 4.2f)), new(new(-1.5f, 0, 4), new(1.5f, 3, 4.2f)), new(new(-1.5f, 0, 1.6f), new(1.5f, 3, 1.8f))];
        Bed.Run(niche, bed =>
        {
            bed.Grid(1, new(-8, -2, -8), new(8, 4, 8), cell);
            bed.Grid(2, new(-8.3f, -2, -8.3f), new(8, 4, 8), .6);
            Pursuit pursuit = new(new Wayfinder(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules()));
            // Where a second grid lies over the first, the one takes it on and the other back.
            foreach (ulong[] grids in new ulong[][] { [1], [1, 2] })
            {
                PursuitMemory memory = default;
                Figure figure = new(1, new(aside, 0, 3), Bed.Person);
                List<Vector3> stood = [];
                for (ulong step = 1; step <= 240; step++)
                {
                    PursuitStep next = pursuit.Step(figure.Walker, ref memory, Seen(figure.Feet, 0, 0), Chase with { Move = move }, Gait(step) with { Grids = grids });
                    figure.Place(next.Walk);
                    stood.Add(figure.Feet);
                    Assert.True(Vector3.Dot(Facing.Forward(figure.Yaw), Vector3.Normalize(-figure.Feet)) > .98f, $"It turned away at {figure.Feet}.");
                }
                Assert.True(Figures.Planar(figure.Feet - new Vector3(aside, 0, 3)) > .5f, $"It went only to {figure.Feet}.");
                Assert.True(stood.TakeLast(60).All(feet => feet == figure.Feet), $"It goes to and fro: {string.Join(" ", stood.TakeLast(6).Select(feet => $"{feet.X:0.000}/{feet.Z:0.000}"))}");
            }
        });
    }

    [Fact]
    public void It_looks_where_it_last_saw_its_target_then_on_the_way_it_was_going_and_says_once_that_it_has_lost_it() => Field((_, pursuit) =>
    {
        PursuitMemory memory = default;
        PursuitOrder order = Chase with { Search = new(Distance: 4, Stride: 1) };
        Figure figure = new(1, new(0, 0, 0), Bed.Person);
        pursuit.Step(figure.Walker, ref memory, Seen(figure.Feet, 5, 0), order, Gait(1));
        pursuit.Step(figure.Walker, ref memory, Seen(figure.Feet, 6, 0), order, Gait(2));
        Quarry hidden = new(99, new(-50, 0, -50), .3f, Noticed: false, InSight: false, 80);
        ulong step = 2;
        PursuitState state = PursuitState.Search;
        while (state == PursuitState.Search && step < 300)
        {
            PursuitStep next = pursuit.Step(figure.Walker, ref memory, hidden, order, Gait(++step));
            state = next.State;
            figure.Place(next.Walk);
            Assert.InRange(MathF.Abs(figure.Feet.Z), 0, .3f);
        }
        // Six metres to where it was last, four beyond, less its reach.
        Assert.InRange(figure.Feet.X, 8.4f, 9);
        Assert.Equal(PursuitState.Lost, state);
        Assert.Null(memory.Target);
        Assert.Equal(PursuitState.Idle, pursuit.Step(figure.Walker, ref memory, hidden, order, Gait(++step)).State);
    });

    [Fact]
    public void What_it_remembers_can_be_kept_and_moves_with_the_origin() => Field((_, pursuit) =>
    {
        PursuitMemory memory = default;
        PursuitOrder order = Chase with { Search = new(4, 1) };
        pursuit.Step(At(0, 0), ref memory, Seen(5, 0), order, Gait(1));
        PursuitMemory restored = new(memory.State, memory.Target, memory.LastSeen, memory.Heading, memory.Searched, memory.Failures) { Stood = memory.Stood };
        Assert.Equal(memory, restored);
        restored = restored.MoveOrigin(new(-3, 0, 0));
        PursuitStep next = pursuit.Step(At(-3, 0), ref restored, new(99, default, .3f, false, false, 0), order, Gait(2));
        Assert.Equal(PursuitState.Search, next.State);
        Assert.Equal(new(2, 0, 0), restored.LastSeen);
        Assert.True(next.Walk.Feet.X > -3);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void It_flees_to_its_refuge_without_striking_whether_or_not_its_target_is_noticed(bool noticed) => Field((_, pursuit) =>
    {
        PursuitMemory memory = default;
        Figure figure = new(1, new(0, 0, 0), Bed.Person);
        Vector3 refuge = Fleeing.Refuge(figure.Feet, new(0, 0, 1), 6, 0);
        for (ulong step = 1; step <= 40; step++)
        {
            PursuitStep next = pursuit.Step(figure.Walker, ref memory, Seen(figure.Feet, 0, 1) with { Noticed = noticed }, Chase with { Move = PursuitMove.Flee, Refuge = refuge }, Gait(step));
            Assert.Equal((PursuitState.Flee, false), (next.State, next.StrikeDue));
            figure.Place(next.Walk);
        }
        Assert.InRange(figure.Feet.Z, -4.2f, -3.5f);
    });

    /// <summary>
    /// Where it runs to, backs off to or circles to lies in a corner's walls or right against them. Ground is found beside someone who
    /// stands so, but not beside a mere spot: it would go there and never hear that it is cornered.
    /// </summary>
    [Theory]
    [InlineData(PursuitMove.Flee, -4.25f, -4.25f, -2.75f, -2.75f)]
    [InlineData(PursuitMove.Retreat, -4.25f, -4.25f, -2.75f, -2.75f)]
    [InlineData(PursuitMove.Strafe, -4.6f, -4.6f, -3.6f, -4.6f)]
    public void One_that_is_cornered_is_told_so_and_can_try_another_way(PursuitMove move, float x, float z, float threatX, float threatZ) =>
        Bed.Run([new(new(-5.2f, 0, -5.2f), new(-5, 3, 6)), new(new(-5.2f, 0, -5.2f), new(6, 3, -5))], bed =>
        {
            WalkGrid grid = bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            Pursuit pursuit = new(new Wayfinder(ground, new WalkRules { Footing = new Footing(ground, [grid], new(6, 1), 0, 0) }));
            PursuitMemory memory = default;
            Figure figure = new(1, new(x, 0, z), Bed.Person);
            Vector3 threat = new(threatX, 0, threatZ);
            int attempt = 0;
            Vector3 refuge = Fleeing.Refuge(figure.Feet, threat, 1, attempt);
            for (ulong step = 1; step <= 100; step++)
            {
                PursuitOrder order = Chase with { Move = move, Refuge = refuge, Aside = 1, MayStrike = false };
                PursuitStep next = pursuit.Step(figure.Walker, ref memory, Seen(figure.Feet, threat.X, threat.Z), order, Gait(step));
                figure.Place(next.Walk);
                if (next.State == PursuitState.Blocked)
                {
                    if (move != PursuitMove.Flee) return;
                    Assert.True(++attempt < Fleeing.Ways, $"It tried every way, and stands at {figure.Feet}.");
                    refuge = Fleeing.Refuge(figure.Feet, threat, 1, attempt);
                }
                // By a wall its body comes no nearer.
                else if (attempt > 0 && Figures.Planar(figure.Feet - refuge) < .3f) return;
            }
            Assert.Fail($"After {attempt} refuges given up it stands at {figure.Feet}, and heard nothing more.");
        });

    [Fact]
    public void A_flyer_chases_strikes_and_waits_at_its_height_and_lands_when_told() => Field((_, pursuit) =>
    {
        PursuitMemory memory = default;
        Figure flyer = new(1, new(0, 0, 0), new(.3f, .6f));
        ulong step = 0;
        PursuitState Fly(Vector3 target, PursuitMove move, float height, int steps)
        {
            PursuitState last = default;
            for (int i = 0; i < steps; i++)
            {
                // A game measures its strike from the flyer's middle to the target's.
                Quarry quarry = new(99, target, .3f, true, true, Vector3.Distance(flyer.Feet with { Y = 0 }, target with { Y = 0 }));
                PursuitStep next = pursuit.Step(flyer.Walker, ref memory, quarry, Chase with { Move = move }, Gait(++step) with { Height = height });
                flyer.Place(next.Walk);
                last = next.State;
            }
            return last;
        }
        // The target's own point may be its middle, off the floor.
        Assert.Equal(PursuitState.Chase, Fly(new(0, .9f, -6), PursuitMove.Chase, 1.2f, 20));
        Assert.Equal(1.2f, flyer.Feet.Y, .01);
        Assert.Equal(PursuitState.Strike, Fly(new(0, .9f, -6), PursuitMove.Chase, 1.2f, 60));
        Assert.Equal(1.2f, flyer.Feet.Y, .01);
        Assert.Equal(PursuitState.Idle, Fly(new(0, 0, 6), PursuitMove.Hold, 0, 60));
        Assert.Equal(0, flyer.Feet.Y, .01);
        Assert.Equal(PursuitState.Retreat, Fly(new(0, 0, -6), PursuitMove.Retreat, 1.2f, 20));
        Assert.Equal(1.2f, flyer.Feet.Y, .01);
    });

    [Fact]
    public void It_is_blocked_once_nothing_has_joined_it_to_its_target_for_the_steps_the_game_allows() =>
        Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            bed.Grid(1, new(-10, -2, -10), new(10, 4, 10));
            Pursuit pursuit = new(new Wayfinder(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new()));
            PursuitMemory memory = default;
            List<PursuitState> states = [];
            for (ulong step = 1; step <= 4; step++)
                states.Add(pursuit.Step(At(0, 5), ref memory, Seen(At(0, 5).Feet, 0, -5), Chase with { BlockedAfter = 3 }, Gait(step)).State);
            Assert.Equal([PursuitState.Chase, PursuitState.Chase, PursuitState.Blocked, PursuitState.Blocked], states);
            Assert.Equal(4U, memory.Failures);
        });

    /// <summary>Someone stands in the passage to its place on the waiting ring. It waits behind them, and still says where its route goes.</summary>
    [Fact]
    public void One_that_waits_in_a_queue_still_names_the_next_point_of_its_route() => Bed.Run([new(new(-6, 0, -8), new(-.5f, 3, 8)), new(new(.5f, 0, -8), new(6, 3, 8))], bed =>
    {
        bed.Grid(1, new(-6, -2, -8), new(6, 4, 8), .25);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Figures both = new(new Figure(1, new(0, 0, 4), Bed.Person), new Figure(2, new(0, 0, 1), Bed.Person));
        Vector3 place = new(0, 0, -1);
        Pursuit pursuit = new(new Wayfinder(ground, new WalkRules { KeepApart = new BodiesApart(both, new()) }), new WaitsAt(place));
        PursuitMemory memory = default;
        Figure figure = both.All[0];
        PursuitStep next = default;
        for (ulong step = 1; step <= 60; step++)
        {
            NavigationWaypointReadout route = ground.Ask(1, figure.Feet, place, Stride, 8192);
            next = pursuit.Step(figure.Walker, ref memory, Seen(figure.Feet, 0, -3), Chase with { TakesTurn = true }, Gait(step));
            Assert.Equal(route.NextWaypoint, next.Walk.Waypoint);
            figure.Place(next.Walk);
        }
        Assert.Equal((PursuitState.Wait, WalkKind.Stay), (next.State, next.Walk.Kind));
        Assert.InRange(figure.Feet.Z, 1.6f, 2);
    });

    /// <summary>Turns that have everyone wait at one place.</summary>
    private sealed class WaitsAt(Vector3 place) : IMeleeTurns
    {
        public MeleeTurn Claim(in MeleeClaim claim) => new(MeleeTurnKind.Wait, place);
        public void Release(ulong attacker) { }
    }

    /// <summary>
    /// A wall's end may leave its strike clear at its slot and not a few centimetres short of it, where a crowd has brought it. It goes there and
    /// stays there. Whoever is in the way of that isn't pushed.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_in_a_crowd_that_cant_strike_yet_goes_all_the_way_to_its_slot(bool taken) => Bed.Run([], bed =>
    {
        WalkGrid grid = bed.Grid(1, new(-6, -2, -8), new(6, 4, 8), 1);
        Vector3 place = new(.3f, 0, -1), beyond = place + new Vector3(0, 0, taken ? -2 * Bed.Person.Radius + .07f : -4);
        ComesToStrike(bed, grid, new(.3f, 0, 4), place, beyond, comes: !taken);
    });

    /// <summary>Beside a wall at an angle to the grid the slot may lie past the last cell that is open, and its route ends in the middle of that.</summary>
    [Fact]
    public void One_in_a_crowd_goes_on_to_its_slot_from_the_last_cell_before_it() => Bed.Run([], bed =>
    {
        Vector3 one = new(-1.17f, -1, -2.07f), end = new(2.13f, -1, 2.67f), up = new(0, 4, 0);
        bed.Lay([new(-8, 0, 8), new(8, 0, 8), new(8, 0, -8), new(-8, 0, -8), one, end, end + up, one + up], [new(0, 2, 1), new(0, 3, 2), new(0, 1, 2), new(0, 2, 3), new(4, 5, 6), new(4, 6, 7), new(6, 5, 4), new(7, 6, 4)]);
        WalkGrid grid = bed.Grid(1, new(-6, -2, -6), new(6, 4, 6), 1, Bed.Person, corners: true);
        ComesToStrike(bed, grid, new(-2.1f, 0, -3), new(0, 0, .43f), new(-5, 0, 5), comes: true);
    });

    /// <summary>One comes to a slot that it can strike from at the place itself only, and another stands about.</summary>
    private static void ComesToStrike(Bed bed, WalkGrid grid, Vector3 from, Vector3 place, Vector3 stands, bool comes)
    {
        Figures both = new(new Figure(1, from, Bed.Person), new Figure(2, stands, Bed.Person));
        using WalkCrowd crowd = new(bed.Engine.Crowd, bed.Session, both, new());
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Wayfinder ways = new(ground, new WalkRules { Crowd = crowd, Footing = new Footing(ground, [grid], new(6, 1), within: 0, againAfter: 0) });
        Pursuit pursuit = new(ways, new HasTheSlot(place));
        PursuitMemory memory = default;
        Figure figure = both.All[0], other = both.All[1];
        PursuitStep next = default;
        float trod = 0;
        for (ulong step = 1; step <= 600; step++)
        {
            Quarry quarry = Seen(figure.Feet, place.X, place.Z - 1.5f) with { InSight = Figures.Planar(figure.Feet - place) < .01f, Distance = 1 };
            next = pursuit.Step(figure.Walker, ref memory, quarry, Chase with { TakesTurn = true }, Gait(step));
            if (step > 480) trod += Figures.Planar(next.Walk.Feet - figure.Feet);
            figure.Place(next.Walk);
            other.Place(ways.Rest(other.Walker, other.Feet, Seconds));
            crowd.Step(Seconds);
        }
        Assert.True(comes == next.StrikeDue, $"It stands at {figure.Feet}, {Figures.Planar(figure.Feet - place):0.000} m off.");
        Assert.True(trod < .01f, $"It trod about for {trod} m.");
        Assert.True(Figures.Planar(other.Feet - stands) < .01f, $"The other was pushed to {other.Feet}.");
    }

    /// <summary>Turns that give everyone the same slot.</summary>
    private sealed class HasTheSlot(Vector3 place) : IMeleeTurns
    {
        public MeleeTurn Claim(in MeleeClaim claim) => new(MeleeTurnKind.Slot, place);
        public void Release(ulong attacker) { }
    }

    /// <summary>
    /// Off every grid, or given none, it goes straight on and its body finds out what stands there. It is on its way as long
    /// as the body gets on, along a wall too, and blocked where that is held.
    /// </summary>
    [Theory]
    [InlineData(PursuitMove.Chase, true, false)]
    [InlineData(PursuitMove.Chase, false, false)]
    [InlineData(PursuitMove.Flee, true, false)]
    [InlineData(PursuitMove.Flee, false, false)]
    [InlineData(PursuitMove.Chase, true, true)]
    [InlineData(PursuitMove.Chase, false, true)]
    public void One_that_goes_straight_on_is_on_its_way_until_its_body_no_longer_gets_on(PursuitMove move, bool grids, bool searches)
    {
        // A wall across its way, and one it meets at the end of that.
        Solid[] walls = [new(new(-8, 0, -.2f), new(8, 3, .2f)), new(new(3, 0, .2f), new(3.4f, 3, 6))];
        Bed.Run(walls, bed =>
        {
            bed.Grid(1, new(12, -2, 12), new(16, 4, 16));
            Pursuit pursuit = new(new Wayfinder(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new()));
            PursuitMemory memory = default;
            Figure figure = new(1, new(0, 0, 4), Bed.Person);
            Vector3 there = new(6, 0, -6);
            PursuitOrder order = Chase with { Move = move, Refuge = there, Search = new(4, 1) };
            PursuitState going = move == PursuitMove.Flee ? PursuitState.Flee : searches ? PursuitState.Search : PursuitState.Chase;
            ulong step = 0;
            if (searches) figure.Push(bed, pursuit.Step(figure.Walker, ref memory, Seen(figure.Feet, there.X, there.Z), order, Gait(++step)).Walk, Seconds);
            (int blocked, int still) = (0, 0);
            void Go(int steps)
            {
                blocked = 0;
                for (int i = 0; i < steps; i++)
                {
                    PursuitStep next = pursuit.Step(figure.Walker, ref memory, Seen(figure.Feet, there.X, there.Z) with { Noticed = !searches }, order, Gait(++step) with { Grids = grids ? [1] : [] });
                    Assert.Equal((WalkKind.Straight, !grids), (next.Walk.Kind, next.Walk.Joined));
                    Assert.Equal(still > 1 ? PursuitState.Blocked : going, next.State);
                    if (next.State == PursuitState.Blocked) blocked++;
                    Vector3 stood = figure.Feet;
                    figure.Push(bed, next.Walk, Seconds);
                    still = Figures.Planar(figure.Feet - stood) < .001f ? still + 1 : 0;
                }
            }
            Go(150);
            Assert.True(figure.Feet.X > 2.5f && figure.Feet.Z < .6f && blocked > 20, $"It stands at {figure.Feet}, and was blocked {blocked} times.");
            // Its way is free again.
            bed.Lay(new Solid(new(-20, -1, -20), new(20, 0, 20)));
            Go(20);
            Assert.True(blocked <= 1 && figure.Feet.Z < 0, $"It stands at {figure.Feet}, and was blocked {blocked} times.");
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_flyer_given_no_grids_goes_straight_to_its_height_over_its_goal_or_level_over_no_ground_until_something_stops_it(bool overGround) => Bed.Run([], bed =>
    {
        if (!overGround) bed.Lay(new Solid(new(-20, -1, -20), new(-19, 0, -19)));
        Pursuit pursuit = new(new Wayfinder(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new()));
        PursuitMemory memory = default;
        Figure flyer = new(1, new(0, 3, 4), new(.3f, .6f));
        Vector3 target = new(0, 0, -6), over = target with { Y = overGround ? 1.5f : flyer.Feet.Y };
        PursuitOrder order = Chase with { MayStrike = false };
        for (ulong step = 1; step <= 52; step++)
        {
            PursuitStep next = pursuit.Step(flyer.Walker, ref memory, Seen(flyer.Feet, target.X, target.Z), order, Gait(step) with { Height = 1.5f, Grids = [] });
            Assert.Equal((PursuitState.Chase, WalkKind.Straight, NavigationPathOutcome.Reached), (next.State, next.Walk.Kind, next.Walk.Route));
            Assert.Equal(Vector3.Distance(flyer.Feet, over) - Stride, Vector3.Distance(next.Walk.Feet, over), .001f);
            // Something it can't see holds it halfway.
            if (step <= 50) flyer.Place(next.Walk);
        }
        Assert.Equal(PursuitState.Blocked, pursuit.Step(flyer.Walker, ref memory, Seen(flyer.Feet, target.X, target.Z), order, Gait(53) with { Height = 1.5f, Grids = [] }).State);
        // Once it is there, it isn't told to go anywhere, and isn't blocked.
        flyer.Feet = over;
        for (ulong step = 54; step <= 60; step++)
        {
            PursuitStep hovers = pursuit.Step(flyer.Walker, ref memory, Seen(flyer.Feet, target.X, target.Z), order, Gait(step) with { Height = 1.5f, Grids = [] });
            Assert.Equal((PursuitState.Chase, over), (hovers.State, hovers.Walk.Feet));
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_target_up_or_down_a_slope_is_chased_on_its_own_floor(bool uphill) => Bed.Run([], bed =>
    {
        // A slope rising 1 m for every 10 m toward -z. A goal at the walker's own height would lie under the ground, or over it.
        bed.LaySlope();
        bed.Grid(1, new(-16, -2, -16), new(16, 8, 16), 1);
        Pursuit pursuit = new(new Wayfinder(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new()));
        PursuitMemory memory = default;
        Figure figure = new(1, uphill ? new(0, 1, 10) : new(0, 3, -10), Bed.Person);
        Vector3 target = uphill ? new(0, 3, -10) : new(0, 1, 10);
        for (ulong step = 1; step <= 300 && Figures.Planar(figure.Feet - target) > 2; step++)
        {
            PursuitStep next = pursuit.Step(figure.Walker, ref memory, new(99, target, .3f, true, true, 20), Chase, Gait(step));
            Assert.Equal((PursuitState.Chase, true), (next.State, next.Walk.Joined));
            figure.Place(next.Walk);
        }
        Assert.True(Figures.Planar(figure.Feet - target) <= 2, $"It stopped at {figure.Feet}.");
    });

    [Fact]
    public void Refuges_lie_straight_away_then_further_aside_each_attempt()
    {
        Vector3 from = new(0, 2, 0), threat = new(0, 0, 4);
        Vector3[] seen = [.. Enumerable.Range(0, Fleeing.Ways).Select(attempt => Fleeing.Refuge(from, threat, 10, attempt))];
        Assert.Equal(7, seen.Length);
        Assert.True(Vector3.Distance(new(0, 2, -10), seen[0]) < .001f);
        foreach ((int left, int right, float degrees) in new[] { (1, 2, 45f), (3, 4, 90f), (5, 6, 135f) })
        {
            foreach (Vector3 point in new[] { seen[left], seen[right] })
            {
                Assert.Equal(10, Vector3.Distance(from, point), 3);
                Assert.Equal(MathF.Cos(degrees * MathF.PI / 180), Vector3.Dot(Vector3.Normalize(point - from), -Vector3.UnitZ), 3);
            }
            Assert.Equal(-seen[left].X, seen[right].X, 3);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => Fleeing.Refuge(from, threat, 10, Fleeing.Ways));
        Assert.Equal(Fleeing.Refuge(from, from, 3, 0), Fleeing.Refuge(from, from, 3, 0));
    }

    [Fact]
    public void An_order_that_makes_no_sense_is_refused() => Field((_, pursuit) =>
    {
        PursuitMemory memory = default;
        foreach (PursuitOrder order in new[] { Chase with { Reach = 0 }, Chase with { Side = 0 }, Chase with { Aside = 0 }, Chase with { BlockedAfter = 0 }, Chase with { Move = PursuitMove.Flee, Refuge = new(float.NaN) } })
            Assert.ThrowsAny<ArgumentOutOfRangeException>(() => pursuit.Step(At(0, 0), ref memory, null, order, Gait(1)));
    });

    /// <summary>Open ground with a grid 28 m square about the middle.</summary>
    private static void Field(Action<Bed, Pursuit> test) => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
        test(bed, new Pursuit(new Wayfinder(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new())));
    });

    private static Walker At(float x, float z) => new(1, new(x, 0, z), 0, Bed.Person);
    private static Quarry Seen(float x, float z) => Seen(Vector3.Zero, x, z);
    private static Quarry Seen(Vector3 from, float x, float z) => new(99, new(x, 0, z), .3f, Noticed: true, InSight: true, Figures.Planar(new Vector3(x, 0, z) - from));
    private static Gait Gait(ulong step) => new(Stride, Seconds, [1], 8192, step);
}
