using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// What walking allocates each step. The Engine's own answers come in new arrays, which Worlds can't help; it adds nothing
/// to them, and a walker that keeps to a whole route asks the Engine for nothing at all.
/// </summary>
public sealed class AllocationTests
{
    private const float Seconds = 1f / 60, Stride = Bed.Speed * Seconds;
    private const int Compared = 20;

    /// <summary>
    /// Bytes a walker a step that count as none. .NET's count is out by up to 24 for every 8 KB a thread allocates, while
    /// the smallest object takes 24, so one for each walker each step is still far over this.
    /// </summary>
    private const double None = 4;

    [Fact]
    public void A_walker_on_a_whole_route_allocates_nothing_and_asks_the_engine_nothing() => Bed.Run([], bed =>
    {
        WalkGrid grid = bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
        Asked asked = Asked.Of(bed.Engine.Spatial);
        Wayfinder ways = new(new WalkGround(asked.Service, bed.Session), new WalkRules { Backoff = new(8, 256) });
        WalkRoute route = new(grid, drift: 1);
        Figure figure = new(1, new(-10, 0, -10), Bed.Person);
        ulong[] grids = [1];
        ulong step = 0;
        void Walk(int steps)
        {
            for (int i = 0; i < steps; i++) figure.Place(ways.Step(figure.Walker, new WalkRequest(new(10, 0, 10), Stride, Seconds, grids, 8192, ++step) { Route = route }));
        }
        Walk(60);
        asked.Clear();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Walk(200);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, None * 200);
        Assert.Empty(asked.Steps);
        Assert.Empty(asked.Rays);
        Assert.True(figure.Feet.X > -2, $"It stands at {figure.Feet}.");
    });

    [Theory]
    [InlineData(12, 8)]
    [InlineData(100, 80)]
    public void A_pack_in_a_crowd_taking_turns_allocates_only_the_engines_own_answers(int count, int waiting) => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
        Asked asked = Asked.Of(bed.Engine.Spatial);
        // Two alike, one through the recorder and one straight to the Engine, stepped from the same places.
        Pack recorded = new(bed, asked.Service, count), direct = new(bed, bed.Engine.Spatial, count);
        for (int i = 0; i < 90; i++)
        {
            recorded.Step(place: true);
            direct.Step(place: true);
        }
        Assert.Equal(recorded.Figures.Where(), direct.Figures.Where());

        Assert.True(direct.Waiting >= waiting, $"Only {direct.Waiting} wait their turn.");

        // What each step allocates is set beside what the same questions to the Engine allocate by themselves.
        long all = 0, engines = 0;
        for (int step = 0; step < Compared; step++)
        {
            asked.Clear();
            recorded.Step(place: false);
            long before = GC.GetAllocatedBytesForCurrentThread();
            direct.Step(place: false);
            long after = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < asked.Steps.Count; i++) bed.Engine.Spatial.EvaluateNavigationStep(asked.Steps[i]);
            for (int i = 0; i < asked.Rays.Count; i++) bed.Engine.Spatial.CastRay(asked.Rays[i]);
            Assert.True(asked.Steps.Count >= count && asked.Rays.Count > 0);
            (all, engines) = (all + after - before, engines + GC.GetAllocatedBytesForCurrentThread() - after);
        }
        double worlds = (all - engines) / (double)(count * Compared);
        Assert.True(worlds < None, $"Worlds allocated {worlds:0.0} bytes a walker a step, beside the Engine's {engines / (count * Compared)}.");
    });

    [Theory]
    [InlineData("flooded")]
    [InlineData("off the grid")]
    [InlineData("shut in")]
    public void A_walker_in_trouble_allocates_only_the_engines_own_answers(string trouble) =>
        Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            Patch flood = new(new(-2, 0, .2f), new(2, 1, 4)) { Closed = trouble == "flooded" };
            WalkGrid grid = bed.Grid(1, new(-8, -2, -8), new(8, 4, 8), .5, flood);
            Asked asked = Asked.Of(bed.Engine.Spatial);
            ulong[] grids = [1];
            Walker walker = new(1, new(0, 0, trouble == "off the grid" ? .3f : 2), 0, Bed.Person);
            Vector3 goal = new(0, 0, trouble == "shut in" ? -5 : 5);
            Wayfinder Of(ISpatialService spatial)
            {
                WalkGround ground = new(spatial, bed.Session);
                return new(ground, new WalkRules
                {
                    WayOut = new NearestOut(ground, [grid], new(8, 1.5f)),
                    // One set down there before now walks to its stand-in, and looks for it each step.
                    Footing = new Footing(ground, [grid], new(4, 1.5f), within: 0, againAfter: 0, static (_, _, _) => true),
                    Backoff = new(100_000, 100_000),
                });
            }
            Wayfinder recorded = Of(asked.Service), direct = Of(bed.Engine.Spatial);
            ulong step = 0;
            WalkStep Step(Wayfinder ways) => ways.Step(walker, new WalkRequest(goal, Stride, Seconds, grids, 8192, step) { NoRoute = NoRoute.Wait });
            WalkKind kind = trouble switch { "flooded" => WalkKind.WayOut, "off the grid" => WalkKind.Straight, _ => WalkKind.Stay };
            for (int i = 0; i < 200; i++)
            {
                step++;
                Assert.Equal((kind, kind), (Step(recorded).Kind, Step(direct).Kind));
            }

            const int steps = 200;
            long all = 0, engines = 0;
            for (int i = 0; i < steps; i++)
            {
                step++;
                asked.Clear();
                Step(recorded);
                long before = GC.GetAllocatedBytesForCurrentThread();
                Step(direct);
                long after = GC.GetAllocatedBytesForCurrentThread();
                for (int each = 0; each < asked.Steps.Count; each++) bed.Engine.Spatial.EvaluateNavigationStep(asked.Steps[each]);
                for (int each = 0; each < asked.Rays.Count; each++) bed.Engine.Spatial.CastRay(asked.Rays[each]);
                for (int each = 0; each < asked.Grids.Count; each++) bed.Engine.Spatial.ReadNavigationGrids(asked.Grids[each]);
                (all, engines) = (all + after - before, engines + GC.GetAllocatedBytesForCurrentThread() - after);
            }
            Assert.True((all - engines) / (double)steps < None, $"Worlds allocated {(all - engines) / steps} bytes a step, beside the Engine's {engines / steps}.");
        });

    private sealed class Pack
    {
        private readonly Pursuit pursuit;
        private readonly MeleeCircle circle;
        private readonly PursuitMemory[] memories;
        private readonly ulong[] grids = [1];
        private ulong step;

        internal Pack(Bed bed, ISpatialService spatial, int count)
        {
            memories = new PursuitMemory[count];
            Figures = new([.. Enumerable.Range(0, count).Select(index => new Figure(100 + (ulong)index, new(index % 10 - 4.5f, 0, index / 10 - count / 20f), new(.4f, 1.8f)))]);
            Wayfinder ways = new(new WalkGround(spatial, bed.Session), new WalkRules { KeepApart = new BodiesApart(Figures, new()), Backoff = new(8, 256) });
            circle = new(new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2f, KeepPace: .75f, PatienceSeconds: 4f),
                (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, 1.8f), grids));
            pursuit = new(ways, circle);
        }

        internal Figures Figures { get; }
        internal int Waiting => circle.WaitingFor(1).Count;

        internal void Step(bool place)
        {
            step++;
            for (int i = 0; i < Figures.All.Length; i++)
            {
                Figure figure = Figures.All[i];
                Quarry quarry = new(1, default, .25f, true, true, Figures.Planar(figure.Feet));
                PursuitStep next = pursuit.Step(figure.Walker, ref memories[i], quarry, new PursuitOrder(PursuitMove.Chase, 1.5f) { TakesTurn = true }, new Gait(Stride, Seconds, grids, 8192, step));
                if (place) figure.Place(next.Walk);
            }
        }
    }
}
