using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Two walkers meeting head-on in a doorway under <see cref="BodiesApart"/> break symmetry and yield cleanly
/// instead of treading in place indefinitely (#13378 item 8).
/// </summary>
public sealed class DoorwayMeetingTests(ITestOutputHelper output)
{
    private const float Seconds = 1f / 60, Stride = Bed.Speed * Seconds;

    [Theory]
    [InlineData(.9f, false, 1UL, 2UL)]
    [InlineData(1.0f, false, 1UL, 2UL)]
    [InlineData(1.0f, false, 2UL, 1UL)]
    [InlineData(1.0f, false, 1UL, 3UL)]
    [InlineData(1.2f, false, 1UL, 2UL)]
    [InlineData(1.4f, false, 1UL, 2UL)]
    [InlineData(1.0f, true, 1UL, 2UL)]
    [InlineData(1.2f, true, 1UL, 2UL)]
    [InlineData(1.4f, true, 1UL, 2UL)]
    public void Two_walkers_meeting_head_on_at_a_doorway_pass_cleanly_without_treading_in_place(float width, bool pushed, ulong firstId, ulong secondId) => Bed.Run(
        [new(new(-8, 0, -.2f), new(-width / 2, 3, .2f)), new(new(width / 2, 0, -.2f), new(8, 3, .2f))], bed =>
        {
            bed.Grid(1, new(-6, -2, -6), new(6, 4, 6), .25);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            Figure north = new(firstId, new(0, 0, 3.5f), Bed.Person);
            Figure south = new(secondId, new(0, 0, -3.5f), Bed.Person);
            Figures crowd = new([north, south]);
            BodiesApart apart = new(crowd, new());
            Wayfinder ways = new(ground, new WalkRules { KeepApart = apart });
            Vector3 northGoal = new(0, 0, -3.5f), southGoal = new(0, 0, 3.5f);
            ulong[] grids = [1];

            int arrivedAt = -1;
            float worstOverlap = 0f;
            for (int step = 1; step <= 600; step++)
            {
                Move(north, northGoal, (ulong)step);
                Move(south, southGoal, (ulong)step);
                float overlap = 2f * Bed.Person.Radius - Figures.Planar(north.Feet - south.Feet);
                if (overlap > worstOverlap) worstOverlap = overlap;
                if (Figures.Planar(north.Feet - northGoal) < .15f && Figures.Planar(south.Feet - southGoal) < .15f)
                {
                    arrivedAt = step;
                    break;
                }
            }

            output.WriteLine($"width={width:0.0}m pushed={pushed} ids=({firstId},{secondId}): arrived step={arrivedAt}, worstOverlap={MathF.Max(0f, worstOverlap) * 100:0.0} cm, north={north.Feet}, south={south.Feet}");
            Assert.True(arrivedAt > 0, $"Walkers treaded in place at {width:0.0}m doorway (pushed={pushed}): north={north.Feet}, south={south.Feet}");
            Assert.True(worstOverlap <= (pushed ? .20f : .05f), $"Bodies overlapped {worstOverlap * 100:0.0} cm at {width:0.0}m doorway.");

            void Move(Figure figure, Vector3 goal, ulong step)
            {
                if (Figures.Planar(figure.Feet - goal) < .05f) return;
                WalkStep next = ways.Step(figure.Walker, new WalkRequest(goal, Stride, Seconds, grids, 4096, step));
                if (pushed) figure.Push(bed, next, Seconds);
                else figure.Place(next);
            }
        });

    [Fact]
    public void Two_walkers_trapped_head_on_in_a_narrow_dead_end_corridor_squeeze_past_after_patience() => Bed.Run(
        [
            new(new(-1.5f, 0, -4), new(-.5f, 3, 4)),
            new(new(.5f, 0, -4), new(1.5f, 3, 4)),
            new(new(-1.5f, 0, -4.5f), new(1.5f, 3, -4)),
            new(new(-1.5f, 0, 4), new(1.5f, 3, 4.5f)),
        ], bed =>
        {
            bed.Grid(1, new(-2, -2, -5), new(2, 4, 5), .25);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            Figure a = new(1, new(0, 0, 2.5f), Bed.Person);
            Figure b = new(2, new(0, 0, -2.5f), Bed.Person);
            Figures crowd = new([a, b]);
            Wayfinder ways = new(ground, new WalkRules { KeepApart = new BodiesApart(crowd, new()) });
            Vector3 goalA = new(0, 0, -3.5f), goalB = new(0, 0, 3.5f);
            ulong[] grids = [1];

            int arrivedAt = -1;
            for (int step = 1; step <= 600; step++)
            {
                if (Figures.Planar(a.Feet - goalA) >= .05f) a.Place(ways.Step(a.Walker, new WalkRequest(goalA, Stride, Seconds, grids, 4096, (ulong)step)));
                if (Figures.Planar(b.Feet - goalB) >= .05f) b.Place(ways.Step(b.Walker, new WalkRequest(goalB, Stride, Seconds, grids, 4096, (ulong)step)));
                if (Figures.Planar(a.Feet - goalA) < .15f && Figures.Planar(b.Feet - goalB) < .15f)
                {
                    arrivedAt = step;
                    break;
                }
            }

            output.WriteLine($"dead-end corridor: arrived step={arrivedAt}, a={a.Feet}, b={b.Feet}");
            Assert.True(arrivedAt > 0, $"Walkers stalled indefinitely in dead-end corridor: a={a.Feet}, b={b.Feet}");
        });

    [Fact]
    public void A_pair_and_an_oncoming_walker_pass_through_a_narrow_doorway() => Bed.Run(
        [new(new(-8, 0, -.2f), new(-.5f, 3, .2f)), new(new(.5f, 0, -.2f), new(8, 3, .2f))], bed =>
        {
            bed.Grid(1, new(-6, -2, -6), new(6, 4, 6), .25);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            Figure north = new(1, new(0, 0, 3.5f), Bed.Person);
            Figure south1 = new(2, new(0, 0, -3.0f), Bed.Person);
            Figure south2 = new(3, new(0, 0, -4.0f), Bed.Person);
            Figures crowd = new([north, south1, south2]);
            Wayfinder ways = new(ground, new WalkRules { KeepApart = new BodiesApart(crowd, new()) });
            Vector3 northGoal = new(0, 0, -3.5f), southGoal1 = new(-1.2f, 0, 3.5f), southGoal2 = new(1.2f, 0, 3.5f);
            ulong[] grids = [1];

            int arrivedAt = -1;
            for (int step = 1; step <= 700; step++)
            {
                if (Figures.Planar(north.Feet - northGoal) >= .05f) north.Place(ways.Step(north.Walker, new WalkRequest(northGoal, Stride, Seconds, grids, 4096, (ulong)step)));
                if (Figures.Planar(south1.Feet - southGoal1) >= .05f) south1.Place(ways.Step(south1.Walker, new WalkRequest(southGoal1, Stride, Seconds, grids, 4096, (ulong)step)));
                if (Figures.Planar(south2.Feet - southGoal2) >= .05f) south2.Place(ways.Step(south2.Walker, new WalkRequest(southGoal2, Stride, Seconds, grids, 4096, (ulong)step)));
                if (Figures.Planar(north.Feet - northGoal) < .15f && Figures.Planar(south1.Feet - southGoal1) < .15f && Figures.Planar(south2.Feet - southGoal2) < .15f)
                {
                    arrivedAt = step;
                    break;
                }
            }

            output.WriteLine($"1 vs 2 doorway: arrived step={arrivedAt}, north={north.Feet}, south1={south1.Feet}, south2={south2.Feet}");
            Assert.True(arrivedAt > 0, $"Walkers deadlocked at doorway: north={north.Feet}, south1={south1.Feet}, south2={south2.Feet}");
        });
}
