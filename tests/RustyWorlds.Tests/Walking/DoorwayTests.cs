using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Walkers who come along a wall to an open doorway in it go through, and those who come to a post in the open go past, wherever
/// on the cells it lies. The line to the next cell is free at one spot and not a hair beside it, and where a route goes across the
/// corner of two cells, it leads by a third whose own route may lead back. Nobody may go to and fro there for ever.
/// </summary>
public sealed class DoorwayTests
{
    private const float Seconds = 1f / 60, Stride = 1.3f * Seconds, Radius = .25f;

    /// <summary>How far one that turns by and by turns in a step, in radians, and how much of its pace it gains in one.</summary>
    private const float Turns = 4 * Seconds, Gains = 2.5f * Seconds;

    [Theory]
    [InlineData(1, 1.5f, .1f, true, false, false)]
    [InlineData(1, 1.5f, .1f, false, false, false)]
    [InlineData(1, 1.5f, .1f, true, true, false)]
    [InlineData(.5, 1.2f, .6f, true, false, false)]
    [InlineData(.5, 1.2f, .6f, false, false, false)]
    [InlineData(1, 1.2f, .3f, true, false, true)]
    [InlineData(1, 1.2f, .3f, false, false, true)]
    [InlineData(1, 1.2f, .3f, true, true, true)]
    public void A_walker_along_a_wall_goes_through_an_open_doorway_in_it(double cell, float wide, float thick, bool turns, bool keeps, bool corners) => Bed.Run([], bed =>
    {
        const int places = 5;
        BodySize body = new(Radius, 1.8f);
        for (int place = 0; place < places * places; place++)
        {
            float lies = place / places * (float)cell / places, middle = place % places * (float)cell / places;
            bed.Lay([new(new(-20, -1, -20), new(20, 0, 20)), new(new(-20, 0, lies - thick / 2), new(middle - wide / 2, 3, lies + thick / 2)),
                new(new(middle + wide / 2, 0, lies - thick / 2), new(20, 3, lies + thick / 2))]);
            WalkGrid grid = bed.Grid(1, new(-5, -2, -4), new(6, 4, 5), cell, body, corners);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            foreach (int side in new[] { -1, 1 })
                foreach (float off in new[] { .05f, .35f, .95f, 1.25f })
                    foreach (float beyond in new[] { -2, -1, 1, 2 })
                    {
                        Vector3 from = new(middle + side * 2.5f, 0, lies + thick / 2 + Radius + off), to = new(middle + beyond, 0, lies - 1.5f);
                        Figure figure = new(1, from, body);
                        float walked = Walk(figure, to, turns, new Wayfinder(ground, new WalkRules()), keeps ? new WalkRoute(grid, drift: .5f) : null);
                        string way = $"from {from} to {to}, through a doorway at {middle} in a wall at {lies}";
                        Assert.True(Figures.Planar(figure.Feet - to) < .05f, $"It ended at {figure.Feet} {way}.");
                        // Cell by cell, a route is longer than need be anywhere.
                        float least = Figures.Planar(new Vector3(middle, 0, lies) - from) + Figures.Planar(to - new Vector3(middle, 0, lies));
                        Assert.True(walked <= least * 1.5f, $"It walked {walked} m {way}, where {least} m would do.");
                    }
        }
    });

    [Theory]
    [InlineData(1, .1f, true, false)]
    [InlineData(.5, .6f, true, false)]
    [InlineData(.5, .6f, false, false)]
    [InlineData(1, .3f, true, true)]
    [InlineData(1, .3f, false, true)]
    public void A_walker_goes_past_a_post_in_the_open(double cell, float thick, bool turns, bool corners) => Bed.Run([], bed =>
    {
        const int places = 5;
        BodySize body = new(Radius, 1.8f);
        for (int place = 0; place < places * places; place++)
        {
            Vector3 post = new(place % places * (float)cell / places, 0, place / places * (float)cell / places), half = new(thick / 2, 0, thick / 2);
            bed.Lay([new(new(-20, -1, -20), new(20, 0, 20)), new(post - half, post + half + Vector3.UnitY * 3)]);
            bed.Grid(1, new(-4, -2, -4), new(5, 4, 5), cell, body, corners);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            for (int from = 0; from < 8; from++)
                for (int aside = -2; aside <= 2; aside++)
                {
                    float angle = from * MathF.PI / 4 + .2f;
                    Vector3 at = post + Round(angle) * 2.3f, to = post + Round(angle + MathF.PI + aside * .3f) * 2.1f;
                    Figure figure = new(1, at, body);
                    Walk(figure, to, turns, new Wayfinder(ground, new WalkRules()), null);
                    Assert.True(Figures.Planar(figure.Feet - to) < .05f, $"It ended at {figure.Feet} from {at} to {to}, past a post at {post}.");
                }
        }

        static Vector3 Round(float angle) => new(MathF.Sin(angle), 0, MathF.Cos(angle));
    });

    /// <summary>
    /// A save doesn't keep which step a walker was on. Loaded just where that makes the most difference, in a third cell on the way
    /// across a corner, it comes through all the same and hardly later.
    /// </summary>
    [Theory]
    [InlineData(1, .3f)]
    [InlineData(.5, .3f)]
    public void A_walker_loaded_in_the_middle_of_a_corner_comes_through(double cell, float thick) => Bed.Run([], bed =>
    {
        const int places = 5;
        BodySize body = new(Radius, 1.8f);
        int loaded = 0;
        for (int place = 0; place < places * places; place++)
        {
            Vector3 post = new(place % places * (float)cell / places, 0, place / places * (float)cell / places), half = new(thick / 2, 0, thick / 2);
            bed.Lay([new(new(-20, -1, -20), new(20, 0, 20)), new(post - half, post + half + Vector3.UnitY * 3)]);
            WalkGrid grid = bed.Grid(1, new(-4, -2, -4), new(5, 4, 5), cell, body, corners: true);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            Wayfinder New() => new(ground, new WalkRules { Footing = new Footing(ground, [grid], new(6, 1), within: 0, againAfter: 0) });
            for (int from = 0; from < 16; from++)
            {
                float angle = from * MathF.PI / 8 + .2f;
                Vector3 way = new(MathF.Sin(angle), 0, MathF.Cos(angle)), at = post + way * 2.3f, to = post - way * 2.1f;
                (int whole, _) = Go(at, to, loads: false);
                (int steps, bool did) = Go(at, to, loads: true);
                if (!did) continue;
                loaded++;
                Assert.True(whole < 900 && steps < whole + 60, $"Loaded on the way it takes {steps} steps and else {whole}, from {at} to {to}, past a post at {post}.");
            }

            (int Steps, bool Loaded) Go(Vector3 feet, Vector3 to, bool loads)
            {
                Wayfinder ways = New();
                bool did = false;
                int step = 1;
                for (; step <= 900 && Figures.Planar(feet - to) >= .05f; step++)
                {
                    Walker walker = new(1, feet, 0, body, false);
                    WalkRequest request = new(to, Stride, Seconds, [1], 8192, (ulong)step);
                    WalkStep next = ways.Step(walker, request);
                    if (loads && !did)
                    {
                        Wayfinder fresh = New();
                        WalkStep other = fresh.Step(walker, request);
                        if (did = Vector3.Distance(other.Feet, next.Feet) > .002f) (ways, next) = (fresh, other);
                    }
                    feet = next.Feet;
                }
                return (step, did);
            }
        }
        Assert.True(loaded >= 10, $"Only {loaded} were loaded where it matters.");
    });

    /// <summary>Walks someone to a goal, and says how far they went. One that turns by and by goes as fast as it faces its way, so its first steps round a corner are tiny.</summary>
    private static float Walk(Figure figure, Vector3 to, bool turns, Wayfinder ways, WalkRoute? kept)
    {
        float course = Facing.Yaw(to - figure.Feet, 0), pace = 0, walked = 0;
        figure.Yaw = course;
        for (int step = 1; step <= 900 && Figures.Planar(figure.Feet - to) >= .05f; step++)
        {
            float yaw = turns ? Toward(figure.Yaw, course) : course;
            pace = turns ? MathF.Min(MathF.Max(0, MathF.Cos(course - yaw)), pace + Gains) : 1;
            figure.Yaw = yaw;
            if (pace == 0) continue;
            WalkStep next = ways.Step(figure.Walker, new WalkRequest(to, Stride * pace, Seconds, [1], 8192, (ulong)step) { Route = kept });
            if (next.Feet != figure.Feet) course = next.Yaw;
            walked += Figures.Planar(next.Feet - figure.Feet);
            figure.Feet = next.Feet;
        }
        return walked;
    }

    private static float Toward(float yaw, float course) => yaw + Math.Clamp(MathF.IEEERemainder(course - yaw, MathF.Tau), -Turns, Turns);
}
