using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// A walker that has a route (<see cref="WalkStep.Joined"/>) yet gets no nearer along it for <see cref="WalkRules.StuckAfter"/>
/// seconds is told so via <see cref="WalkStep.Stuck"/> (leaving <see cref="WalkStep.Route"/> untouched), in ordinary walking and
/// in a crowd alike, without flagging doorway queues or allocating per step.
/// </summary>
public sealed class NoNearerTests
{
    private const float Seconds = 1f / 60, Speed = 3;
    private static readonly Solid[] Doorway = [new(new(-12, 0, -.2f), new(-.5f, 3, .2f)), new(new(.5f, 0, -.2f), new(12, 3, .2f))];

    [Fact]
    public void Ordinary_walker_with_a_route_that_gets_no_nearer_is_told_stuck_and_pursuit_reports_blocked() => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), .5);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { StuckAfter = 1f });
        Pursuit pursuit = new(ways);
        Figure walker = new(100, new(0, 0, 5), Bed.Person);
        Vector3 goal = new(0, 0, -5);
        PursuitMemory memory = default;

        // Body is held in place (doesn't advance despite having a clear route).
        int stuckSteps = 0;
        PursuitState lastState = default;
        for (ulong step = 1; step <= 120; step++)
        {
            PursuitStep next = pursuit.Step(walker.Walker, ref memory,
                new Quarry(1, goal, .3f, Noticed: true, InSight: true, Figures.Planar(goal - walker.Feet)),
                new PursuitOrder(PursuitMove.Chase, 1.5f), new Gait(Speed * Seconds, Seconds, [1], 8192, step));
            Assert.Equal(NavigationPathOutcome.Reached, next.Walk.Route);
            if (step < 58) Assert.False(next.Walk.Stuck, $"Told stuck too early on step {step}.");
            if (next.Walk.Stuck) stuckSteps++;
            lastState = next.State;
        }
        Assert.True(stuckSteps > 50, $"Expected Stuck after 1 s, saw {stuckSteps} stuck steps.");
        Assert.Equal(PursuitState.Blocked, lastState);

        // Picking a new spot resets Stuck immediately and lets the walker reach it.
        Vector3 other = new(4, 0, 5);
        WalkStep fresh = ways.Step(walker.Walker, new(other, Speed * Seconds, Seconds, [1], 8192, 121));
        Assert.False(fresh.Stuck);
        Assert.Equal(NavigationPathOutcome.Reached, fresh.Route);
    });

    [Fact]
    public void Walking_around_a_long_wall_where_straight_line_distance_increases_is_never_told_stuck() => Bed.Run([new(new(-10, 0, -.2f), new(8, 3, .2f))], bed =>
    {
        bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), .5);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { StuckAfter = 1.5f });
        Figure walker = new(100, new(-6, 0, 3), Bed.Person);
        Vector3 goal = new(-6, 0, -3);
        // Walking east past x = 8 increases straight-line distance from 6 m to >14 m for ~5 seconds (> StuckAfter).
        for (ulong step = 1; step <= 900; step++)
        {
            WalkStep next = ways.Step(walker.Walker, new(goal, Speed * Seconds, Seconds, [1], 8192, step));
            Assert.False(next.Stuck, $"Falsely told stuck while rounding wall at step {step}, feet {walker.Feet}.");
            walker.Place(next);
            if (Figures.Planar(goal - walker.Feet) < .2f) break;
        }
        Assert.True(Figures.Planar(goal - walker.Feet) < .2f, $"Never rounded wall: {walker.Feet}");
    });

    [Fact]
    public void Oscillating_without_getting_nearer_is_told_stuck() => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), .5);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { StuckAfter = 1f });
        Figure walker = new(100, new(0, 0, 5), Bed.Person);
        Vector3 goal = new(0, 0, -5);

        bool sawStuck = false;
        for (ulong step = 1; step <= 120; step++)
        {
            // Bounce back and forth by 0.6 m sideways without making any progress along the route.
            walker.Feet = new((step % 20 < 10 ? .3f : -.3f), 0, 5);
            WalkStep next = ways.Step(walker.Walker, new(goal, Speed * Seconds, Seconds, [1], 8192, step));
            Assert.Equal(NavigationPathOutcome.Reached, next.Route);
            if (next.Stuck) sawStuck = true;
        }
        Assert.True(sawStuck, "Oscillating walker with a route was never told stuck.");
    });

    [Fact]
    public void In_a_crowd_the_escape_tries_first_and_stuck_fires_only_when_that_does_not_help() => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), .5);
        Figures figures = new(new Figure(100, new(0, 0, 5), Bed.Person));
        using WalkCrowd crowd = new(bed.Engine.Crowd, bed.Session, figures, new WalkCrowdTuning(StuckAfter: 1.5f));
        // A walker held in place by physics (CrowdMover.Steered) is told stuck after WalkRules.StuckAfter.
        Wayfinder heldWays = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { Crowd = crowd, StuckAfter = .5f });
        Figure walker = figures.All[0];
        Vector3 goal = new(0, 0, -5);
        ulong firstHeldStuck = 0;
        for (ulong step = 1; step <= 120; step++)
        {
            WalkStep next = heldWays.Step(walker.Walker, new(goal, Speed * Seconds, Seconds, [1], 8192, step));
            crowd.Step(Seconds);
            Assert.Equal(NavigationPathOutcome.Reached, next.Route);
            if (next.Stuck && firstHeldStuck == 0) firstHeldStuck = step;
        }
        Assert.InRange(firstHeldStuck, 28UL, 40UL);

        // A CrowdMover.Crowd walker that keeps moving slightly (oscillating in place without approaching goal):
        // WalkCrowd's lone-walker escape (#13073) tries first even when WalkRules.StuckAfter is shorter, and once that fails too,
        // Stuck fires on consecutive steps so a stroller or Pursuit (BlockedAfter = 2) becomes Blocked rather than resetting after one step.
        Figures figures2 = new(new Figure(101, new(0, 0, 5), Bed.Person));
        using WalkCrowd crowd2 = new(bed.Engine.Crowd, bed.Session, figures2, new WalkCrowdTuning(StuckAfter: 1.5f));
        // MayStep refuses crossing z < 4 so neither crowd nor ordinary escape can approach z = -5, while Route remains Reached.
        Wayfinder ways2 = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { Crowd = crowd2, StuckAfter = .5f, MayStep = (_, to) => to.Z >= 4f });
        Pursuit pursuit2 = new(ways2);
        PursuitMemory memory2 = default;
        Figure walker2 = figures2.All[0];
        bool sawStuckBeforeEscape = false;
        ulong firstStuck = 0;
        int run = 0, maxConsecutiveStuck = 0;
        bool sawBlocked = false;
        for (ulong step = 1; step <= 420; step++)
        {
            PursuitStep pstep = pursuit2.Step(walker2.Walker, ref memory2,
                new Quarry(1, goal, .3f, Noticed: true, InSight: true, Figures.Planar(goal - walker2.Feet)),
                new PursuitOrder(PursuitMove.Chase, 1.5f) { BlockedAfter = 2 }, new Gait(Speed * Seconds, Seconds, [1], 8192, step));
            WalkStep next = pstep.Walk;
            // Let walker follow crowd up to z = 4, then jitter slightly laterally so the crowd keeps Mover == Crowd without advancing toward goal.
            if (next.Kind == WalkKind.Walk) walker2.Place(next);
            else walker2.Feet = walker2.Feet with { X = step % 2 == 0 ? .01f : -.01f };
            crowd2.Step(Seconds);
            Assert.Equal(NavigationPathOutcome.Reached, next.Route);
            if (next.Stuck)
            {
                if (firstStuck == 0) firstStuck = step;
                if (crowd2.TimesStuck == 0) sawStuckBeforeEscape = true;
                run++;
                if (run > maxConsecutiveStuck) maxConsecutiveStuck = run;
            }
            else run = 0;
            if (pstep.State == PursuitState.Blocked) sawBlocked = true;
        }
        Assert.True(crowd2.TimesStuck > 0, "Expected WalkCrowd's lone-walker escape (#13073) to try first.");
        Assert.False(sawStuckBeforeEscape, "WalkStep.Stuck fired before WalkCrowd's lone-walker escape tried.");
        Assert.True(firstStuck > 0, "WalkStep.Stuck never fired after WalkCrowd's escape did not help.");
        Assert.True(maxConsecutiveStuck >= 10, $"Expected consecutive Stuck steps after failed escape, max run was {maxConsecutiveStuck}.");
        Assert.True(sawBlocked, "Expected Pursuit to report Blocked after consecutive Stuck steps following failed crowd escape.");
    });

    [Fact]
    public void A_pacing_quarry_does_not_keep_a_stationary_pursuer_from_becoming_blocked_while_chasing_a_departing_quarry_is_not_stuck() => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-24, -2, -24), new(24, 4, 24), .5);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { StuckAfter = 1f });
        Pursuit pursuit = new(ways);
        Figure held = new(100, new(0, 0, 5), Bed.Person);
        PursuitMemory heldMem = default;
        PursuitState lastHeld = default;
        int stuckSteps = 0;
        for (ulong step = 1; step <= 180; step++)
        {
            // Quarry paces sideways between x = -0.3 and +0.3 at z = -5 every tick.
            float phase = (step % 40) / 20f;
            float x = phase <= 1f ? -.3f + .6f * phase : .3f - .6f * (phase - 1f);
            Vector3 quarryPos = new(x, 0, -5);
            PursuitStep next = pursuit.Step(held.Walker, ref heldMem,
                new Quarry(1, quarryPos, .3f, Noticed: true, InSight: true, Figures.Planar(quarryPos - held.Feet)),
                new PursuitOrder(PursuitMove.Chase, 1.5f), new Gait(Speed * Seconds, Seconds, [1], 8192, step));
            Assert.Equal(NavigationPathOutcome.Reached, next.Walk.Route);
            if (next.Walk.Stuck) stuckSteps++;
            lastHeld = next.State;
        }
        Assert.True(stuckSteps > 60, $"Stationary pursuer with pacing quarry was only stuck {stuckSteps} steps.");
        Assert.Equal(PursuitState.Blocked, lastHeld);

        // A walker genuinely keeping up with a departing quarry (moving straight away at the same speed) is never flagged stuck.
        Figure chaser = new(101, new(0, 0, 10), Bed.Person);
        Vector3 departing = new(0, 0, 5);
        for (ulong step = 1; step <= 240; step++)
        {
            departing = departing with { Z = departing.Z - Speed * Seconds };
            WalkStep next = ways.Step(chaser.Walker, new(departing, Speed * Seconds, Seconds, [1], 8192, step));
            Assert.False(next.Stuck, $"Chaser keeping up with departing quarry falsely flagged stuck on step {step}.");
            chaser.Place(next);
        }
    });

    [Fact]
    public void A_queue_at_a_doorway_is_not_told_stuck_within_the_games_time() => Bed.Run(Doorway, bed =>
    {
        bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), .5);
        Figures figures = new([.. Enumerable.Range(0, 6).Select(i => new Figure(100 + (ulong)i, new(-1 + i % 3, 0, 3 + i / 3), Bed.Person))]);
        using WalkCrowd crowd = new(bed.Engine.Crowd, bed.Session, figures, new WalkCrowdTuning(Narrows: .9f, Restless: .5f, StuckAfter: 1.5f));
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { Crowd = crowd, StuckAfter = 5f });

        for (ulong step = 1; step <= 600; step++)
        {
            foreach (Figure figure in figures.All)
            {
                Vector3 goal = new(-5 + 2 * ((int)figure.Id - 100), 0, -5);
                WalkStep next = ways.Step(figure.Walker, new(goal, Speed * Seconds, Seconds, [1], 8192, step));
                Assert.False(next.Stuck, $"{figure.Id} was told stuck while queuing through a doorway on step {step} at {figure.Feet}.");
                figure.Place(next);
            }
            crowd.Step(Seconds);
        }
        Assert.All(figures.All, figure => Assert.True(Figures.Planar(figure.Feet - new Vector3(-5 + 2 * ((int)figure.Id - 100), 0, -5)) < .35f, figures.Where()));
    });

    [Fact]
    public void Tracking_stuck_walkers_allocates_nothing_per_step() => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-20, -2, -20), new(20, 4, 20), .5);
        Figures figures = new([.. Enumerable.Range(0, 40).Select(i => new Figure(100 + (ulong)i, new(-10 + i % 10 * 2, 0, 5 + i / 10 * 2), Bed.Person))]);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { StuckAfter = 1f });
        ulong[] grids = [1];

        // Warm up dictionary slots and hit both progressing and stuck states.
        for (ulong step = 1; step <= 90; step++)
            foreach (Figure figure in figures.All)
                ways.Step(figure.Walker, new(new(figure.Feet.X, 0, -8), Speed * Seconds, Seconds, grids, 8192, step));

        int zero = 0;
        for (ulong step = 91; step <= 190; step++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (Figure figure in figures.All)
                ways.Step(figure.Walker, new(new(figure.Feet.X, 0, -8), Speed * Seconds, Seconds, grids, 8192, step));
            if (GC.GetAllocatedBytesForCurrentThread() - before == 0) zero++;
        }
        Assert.True(zero >= 95, $"Only {zero} of 100 steps allocated nothing.");
    });
}
