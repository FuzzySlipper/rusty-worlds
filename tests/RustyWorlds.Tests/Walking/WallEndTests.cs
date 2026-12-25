using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// The straight way from where a walker stands to the next cell of its route may lead through the end of a wall. Walkers go
/// round it, wherever on a cell the wall lies and ends.
/// </summary>
public sealed class WallEndTests
{
    private const float Seconds = 1f / 30, Stride = Bed.Speed * Seconds;

    /// <summary>How far into a wall a body may reach for rounding alone, in metres.</summary>
    private const float Rounding = .003f;

    [Theory]
    [InlineData(.5, .2f, .2f, false)]
    [InlineData(.5, .3f, .2f, true)]
    [InlineData(.8, .2f, .2f, true)]
    [InlineData(.8, .3f, .2f, false)]
    [InlineData(.8, .3f, 1, false)]
    [InlineData(.8, .4f, 1, true)]
    [InlineData(1, .2f, .2f, false)]
    [InlineData(1, .2f, 1, false)]
    [InlineData(1, .3f, 1, true)]
    [InlineData(1, .4f, .4f, true)]
    public void A_walker_goes_round_the_end_of_a_wall_without_touching_it(double cell, float radius, float thick, bool keeps) => Bed.Run([], bed =>
    {
        BodySize body = new(radius, 1.8f);
        foreach (Wall wall in Walls(bed, cell, thick, body, 5))
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 to = new(0, 0, wall.Lies - side * 2.2f);
                Figure figure = new(1, new(0, 0, wall.Lies + side * 2.2f), body);
                float walked = wall.Walk(figure, _ => to, keeps, 120);
                Assert.True(Figures.Planar(figure.Feet - to) < .05f, $"To {to} it ended at {figure.Feet}, with {wall}.");
                float least = Shortest(wall.End, 2.2f - thick / 2, radius) * 2 + thick;
                // Cell by cell, a route is longer than need be anywhere.
                Assert.True(walked <= least * 1.5f, $"It walked {walked} m to {to}, where {least} m would do, with {wall}.");
            }
    });

    [Theory]
    [InlineData(.5, .2f, false)]
    [InlineData(.8, .1f, false)]
    [InlineData(.8, 1, true)]
    [InlineData(1, .1f, true)]
    [InlineData(1, .4f, false)]
    public void A_walker_comes_to_a_goal_close_behind_the_end_of_a_wall_without_touching_it(double cell, float thick, bool keeps) => Bed.Run([], bed =>
    {
        int sent = 0;
        foreach (Wall wall in Walls(bed, cell, thick, Bed.Person, 3))
            for (float across = -.5f; across <= .5f; across += .25f)
                for (float behind = 0; behind <= .6f; behind += .2f)
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 to = new(wall.End + across, 0, wall.Lies - side * (thick / 2 + behind));
                        if (!wall.Ground.Fits(new(Bed.Person.Radius + .005f, 1.8f), to) || !wall.Ground.Admits(1, to)) continue;
                        Figure figure = new(1, new(0, 0, wall.Lies + side * 2.2f), Bed.Person);
                        wall.Walk(figure, _ => to, keeps, 100);
                        Assert.True(Figures.Planar(figure.Feet - to) < .05f, $"To {to} it ended at {figure.Feet}, with {wall}.");
                        sent++;
                    }
        Assert.True(sent > 100, $"Only {sent} were sent.");
    });

    [Theory]
    [InlineData(.5, false)]
    [InlineData(.8, false)]
    [InlineData(.8, true)]
    [InlineData(1, true)]
    public void A_walker_after_someone_who_runs_round_the_end_of_a_wall_doesnt_touch_it(double cell, bool keeps) => Bed.Run([], bed =>
    {
        int rounds = 0;
        foreach (Wall wall in Walls(bed, cell, .2f, Bed.Person, 4))
        {
            // Faster than who follows, from one side of the wall to the other and back.
            Vector3 Runs(int step)
            {
                float turn = MathF.PI * .8f * MathF.Cos(step * Seconds * 1.5f);
                return new(wall.End + MathF.Cos(turn) * 1.4f, 0, wall.Lies + MathF.Sin(turn) * 1.4f);
            }
            Figure figure = new(1, new(0, 0, wall.Lies + 2.2f), Bed.Person);
            float last = figure.Feet.Z;
            wall.Walk(figure, step =>
            {
                if ((figure.Feet.Z - wall.Lies) * (last - wall.Lies) < 0) rounds++;
                last = figure.Feet.Z;
                return Runs(step);
            }, keeps, 300);
        }
        Assert.True(rounds > 32, $"Only {rounds} times it went round.");
    });

    [Theory]
    [InlineData(.25)]
    [InlineData(.8)]
    [InlineData(1)]
    public void One_that_circles_someone_by_the_end_of_a_wall_doesnt_touch_it(double cell) => Bed.Run([], bed =>
    {
        int rounds = 0;
        foreach (Wall wall in Walls(bed, cell, .2f, Bed.Person, 3))
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 him = new(wall.End + .4f, 0, wall.Lies - 1);
                Pursuit pursuit = new(new Wayfinder(wall.Ground, new WalkRules { Backoff = new(8, 64) }));
                PursuitMemory memory = default;
                Figure figure = new(1, him + new Vector3(1.6f, 0, 0), Bed.Person);
                float walked = 0, before = 0;
                for (ulong step = 1; step <= 90; step++)
                {
                    if (step == 61) before = walked;
                    PursuitStep next = pursuit.Step(figure.Walker, ref memory, new Quarry(2, him, .3f, true, true, Figures.Planar(figure.Feet - him)),
                        new PursuitOrder(PursuitMove.Strafe, 1.5f) { Side = side }, new Gait(Stride, Seconds, [1], 8192, step));
                    walked += Figures.Planar(next.Walk.Feet - figure.Feet);
                    figure.Place(next.Walk);
                    wall.AssertClear(figure);
                }
                // On one side the wall is in its way, and there it stands still rather than go to and fro.
                Assert.True(walked > 5 || walked == before, $"It went {walked} m, to {figure.Feet}, with {wall}.");
                rounds += walked > 5 ? 1 : 0;
            }
        Assert.True(rounds > 6, $"Only {rounds} times it went round.");
    });

    /// <summary>The way straight on is clear there, so nothing about a step may differ, down to its last digit: a fight goes another way for less.</summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(.8)]
    public void In_the_open_a_step_is_the_engines_own(double cell) => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-4, -2, -4), new(4, 4, 4), cell);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules());
        Random random = new(12675);
        float Somewhere() => random.NextSingle() * 6 - 3;
        for (ulong step = 1; step <= 2000; step++)
        {
            // Every other goal lies close by, in the walker's own cell or in the next.
            Vector3 from = new(Somewhere(), 0, Somewhere()), to = step % 2 == 0 ? new(Somewhere(), 0, Somewhere()) : from + new Vector3(Somewhere(), 0, Somewhere()) / 10;
            Vector3 engines = bed.Engine.Spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(bed.Session, from, to, Stride, 8192, 1)).NextWaypoint;
            Assert.Equal(engines, ways.Step(new Figure(1, from, Bed.Person).Walker, new WalkRequest(to, Stride, Seconds, [1], 8192, step)).Feet);
        }
    });

    /// <summary>A wall from far off to its end, with a grid about it.</summary>
    private sealed record Wall(WalkGround Ground, WalkGrid Grid, float Lies, float End, float Thick)
    {
        /// <summary>Walks someone after a goal that may move, and says how far they went. Nothing has checked a step straight on, so it is left undone.</summary>
        internal float Walk(Figure figure, Func<int, Vector3> goal, bool keeps, int steps)
        {
            Wayfinder ways = new(Ground, new WalkRules { WayOut = new NearestOut(Ground, [Grid], new(6, 1)), Footing = new Footing(Ground, [Grid], new(6, 1), within: 1, againAfter: 600), Backoff = new(8, 64) });
            WalkRoute? kept = keeps ? new(Grid, drift: .5f) : null;
            float walked = 0;
            for (int step = 1; step <= steps; step++)
            {
                WalkStep next = ways.Step(figure.Walker, new WalkRequest(goal(step), Stride, Seconds, [1], 8192, (ulong)step) { Route = kept });
                Assert.NotEqual(WalkKind.Straight, next.Kind);
                walked += Figures.Planar(next.Feet - figure.Feet);
                figure.Place(next);
                AssertClear(figure);
            }
            return walked;
        }

        internal void AssertClear(Figure figure) =>
            Assert.True(Ground.Fits(figure.Body with { Radius = figure.Body.Radius - Rounding }, figure.Feet), $"At {figure.Feet} it is in {this}.");

        public override string ToString() => $"a wall {Thick} m thick at {Lies} that ends at {End}";
    }

    /// <summary>The same wall laid at different places on a cell, with its end at different places on one.</summary>
    private static IEnumerable<Wall> Walls(Bed bed, double cell, float thick, BodySize body, int places)
    {
        for (int place = 0; place < places * places; place++)
        {
            float lies = place / places * (float)cell / places, end = 1 + place % places * (float)cell / places;
            bed.Lay([new(new(-20, -1, -20), new(20, 0, 20)), new(new(-20, 0, lies - thick / 2), new(end, 3, lies + thick / 2))]);
            WalkGrid grid = bed.Grid(1, new(-4, -2, -4), new(5, 4, 5), cell, body);
            yield return new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), grid, lies, end, thick);
        }
    }

    /// <summary>The shortest way for a body from a point to where it is level with a corner so far along and across from it, and just clear of it.</summary>
    private static float Shortest(float along, float across, float radius)
    {
        float far = MathF.Sqrt(along * along + across * across);
        return MathF.Sqrt(far * far - radius * radius) + radius * (MathF.Atan2(along, across) + MathF.Asin(radius / far));
    }
}
