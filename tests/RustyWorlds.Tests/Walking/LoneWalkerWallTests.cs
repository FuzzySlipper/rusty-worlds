using System.Diagnostics;
using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// A lone walker's route slides away from walls on wide cells (0.25, 0.5, and 0.8 m) so grid-width bodies do not clip
/// walls they can pass beside, wider bodies using <see cref="BodySize.WalksIn"/> still arrive at every reachable goal,
/// and 100 lone walkers stay fast with zero per-step allocations (#12517).
/// </summary>
public sealed class LoneWalkerWallTests(ITestOutputHelper output)
{
    private const float Seconds = 1f / 60, Stride = Bed.Speed * Seconds;
    private static readonly BodySize WideWithWalksIn = new(.4f, 1.8f) { WalksIn = Bed.Person.Radius };

    [Theory]
    [InlineData(.25)]
    [InlineData(.5)]
    [InlineData(.8)]
    public void A_lone_walker_slides_clear_of_walls_and_arrives_across_randomized_obstacle_rooms(double cell)
    {
        (int Routes, int Arrived, float Deepest, int Over2Cm, float AvgSteps) same = RunRooms(cell, Bed.Person);
        (int Routes, int Arrived, float Deepest, int Over2Cm, float AvgSteps) wideWalksIn = RunRooms(cell, WideWithWalksIn);

        output.WriteLine($"cell {cell,-4} same (30 cm):             {same.Arrived}/{same.Routes} arrived, {same.AvgSteps:0} steps avg, deepest {same.Deepest * 100:0.00} cm, {same.Over2Cm} steps > 2 cm");
        output.WriteLine($"cell {cell,-4} wide (40 cm, WalksIn 30): {wideWalksIn.Arrived}/{wideWalksIn.Routes} arrived, {wideWalksIn.AvgSteps:0} steps avg, deepest(WalksIn) {wideWalksIn.Deepest * 100:0.00} cm, {wideWalksIn.Over2Cm} steps > 2 cm");

        Assert.True(same.Routes > 0, "No reachable routes were generated.");
        Assert.Equal(same.Routes, same.Arrived);
        Assert.True(same.Deepest <= .001f, $"Grid-width walker penetrated {same.Deepest * 100:0.2} cm into a wall on {cell} m cells.");
        Assert.Equal(wideWalksIn.Routes, wideWalksIn.Arrived);
        Assert.True(wideWalksIn.Deepest <= .001f, $"Wide walker with WalksIn penetrated {wideWalksIn.Deepest * 100:0.2} cm (WalksIn capsule) into a wall on {cell} m cells.");
    }

    [Fact]
    public void One_hundred_lone_walkers_stay_fast_and_do_not_allocate() => Bed.Run(
        [new(new(-12, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(12, 3, .2f))], bed =>
        {
            const int Count = 100, Steps = 180;
            bed.Grid(1, new(-14, -2, -14), new(14, 4, 14), .5);
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            Wayfinder ways = new(ground, new WalkRules());
            Figure[] walkers = [.. Enumerable.Range(0, Count).Select(i => new Figure(100 + (ulong)i, new(-4.5f + i % 10, 0, 3 + i / 10), Bed.Person))];
            Vector3[] goals = [.. walkers.Select(w => w.Feet with { Z = -w.Feet.Z })];
            ulong[] grids = [1];

            // Warmup
            for (ulong step = 1; step <= 30; step++)
                for (int i = 0; i < Count; i++)
                    walkers[i].Place(ways.Step(walkers[i].Walker, new WalkRequest(goals[i], Stride, Seconds, grids, 4096, step)));

            double[] ms = new double[Steps];
            int zeroAllocSteps = 0;
            for (int s = 0; s < Steps; s++)
            {
                ulong step = (ulong)(31 + s);
                long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < Count; i++)
                    walkers[i].Place(ways.Step(walkers[i].Walker, new WalkRequest(goals[i], Stride, Seconds, grids, 4096, step)));
                ms[s] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (GC.GetAllocatedBytesForCurrentThread() - beforeBytes == 0) zeroAllocSteps++;
            }
            Array.Sort(ms);
            output.WriteLine($"100 lone walkers: median {ms[Steps / 2]:0.000} ms/step, p95 {ms[Steps * 95 / 100]:0.000} ms/step, zero-alloc steps {zeroAllocSteps}/{Steps}");
            Assert.True(zeroAllocSteps > Steps / 2, $"Expected zero-allocation hot loop, only {zeroAllocSteps}/{Steps} steps allocated 0 bytes.");
        });

    private static (int Routes, int Arrived, float Deepest, int Over2Cm, float AvgSteps) RunRooms(double cell, BodySize body)
    {
        float capsule = body.WalksIn ?? body.Radius;
        int routes = 0, arrived = 0, over = 0;
        long totalSteps = 0;
        float deepest = 0f;
        ulong[] grids = [1];
        for (int seed = 0; seed < 40; seed++)
        {
            Random random = new(seed);
            Solid[] boxes = [.. Enumerable.Range(0, 26).Select(_ =>
            {
                Vector3 at = new(random.NextSingle() * 16 - 8, 0, random.NextSingle() * 14 - 7);
                Vector3 size = new(.3f + random.NextSingle() * 3, 3, .3f + random.NextSingle() * 3);
                return new Solid(at, at + size);
            })];
            Bed.Run(boxes, bed =>
            {
                bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), cell);
                WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
                for (int way = 0; way < 4; way++)
                {
                    Vector3 goal = new(way * 6 - 9, 0, -10);
                    Figure figure = new(1, new(9 - way * 6, 0, 11), body);
                    if (ground.Ask(1, figure.Feet, goal, .05f, 8192).Outcome != NavigationPathOutcome.Reached) continue;
                    routes++;
                    Wayfinder ways = new(ground, new WalkRules());
                    for (ulong step = 1; step <= 1500; step++)
                    {
                        figure.Place(ways.Step(figure.Walker, new WalkRequest(goal, Stride, Seconds, grids, 8192, step)));
                        float into = Into(figure.Feet, capsule, body.Height, boxes);
                        if (into > deepest) deepest = into;
                        if (into > .02f) over++;
                        if (Figures.Planar(figure.Feet - goal) < .1f)
                        {
                            arrived++;
                            totalSteps += (long)step;
                            break;
                        }
                    }
                }
            });
        }
        return (routes, arrived, deepest, over, totalSteps / MathF.Max(1, arrived));
    }

    private static float Into(Vector3 at, float radius, float height, Solid[] walls)
    {
        float worst = 0f;
        foreach (Solid w in walls)
            if (at.Y < w.Max.Y && at.Y + height > w.Min.Y)
                worst = MathF.Max(worst, radius - Vector2.Distance(new(at.X, at.Z), Vector2.Clamp(new(at.X, at.Z), new(w.Min.X, w.Min.Z), new(w.Max.X, w.Max.Z))));
        return worst;
    }
}
