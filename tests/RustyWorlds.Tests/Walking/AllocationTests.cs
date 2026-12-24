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
    private const int Rounds = 40;

    [Fact]
    public void A_walker_on_a_whole_route_allocates_nothing_and_asks_the_engine_nothing() => Bed.Run([], bed =>
    {
        WalkGrid grid = bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
        Asked asked = Asked.Of(bed.Engine.Spatial);
        Wayfinder ways = new(new WalkGround(asked.Service, bed.Session), new WalkRules { Backoff = new(8, 256) });
        WalkRoute route = new(grid, .3f, 1);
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
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Empty(asked.Steps);
        Assert.Empty(asked.Rays);
        Assert.True(figure.Feet.X > -2, $"It stands at {figure.Feet}.");
    });

    [Fact]
    public void A_pack_in_a_crowd_taking_turns_allocates_only_the_engines_own_answers() => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
        Asked asked = Asked.Of(bed.Engine.Spatial);
        // Two alike, one through the recorder and one straight to the Engine, stepped from the same places.
        Pack recorded = new(bed, asked.Service), direct = new(bed, bed.Engine.Spatial);
        for (int i = 0; i < 90; i++)
        {
            recorded.Step(place: true);
            direct.Step(place: true);
        }
        Assert.Equal(recorded.Figures.Where(), direct.Figures.Where());

        // A step decided and not taken asks the same things each time.
        asked.Clear();
        recorded.Step(place: false);
        NavigationStepRequest[] steps = [.. asked.Steps];
        SpatialRaycastRequest[] rays = [.. asked.Rays];
        Assert.True(steps.Length >= recorded.Figures.Count && rays.Length > 0);
        for (int i = 0; i < Rounds; i++) direct.Step(place: false);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Rounds; i++)
        {
            foreach (NavigationStepRequest step in steps) bed.Engine.Spatial.EvaluateNavigationStep(step);
            foreach (SpatialRaycastRequest ray in rays) bed.Engine.Spatial.CastRay(ray);
        }
        long engines = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Rounds; i++) direct.Step(place: false);
        long all = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(all == engines, $"Worlds allocated {(all - engines) / (double)(Rounds * direct.Figures.Count):0.0} bytes a walker a step, beside the Engine's {engines / (Rounds * direct.Figures.Count)}.");
    });

    private sealed class Pack
    {
        private readonly Pursuit pursuit;
        private readonly PursuitMemory[] memories = new PursuitMemory[12];
        private readonly ulong[] grids = [1];
        private ulong step;

        internal Pack(Bed bed, ISpatialService spatial)
        {
            Figures = new([.. Enumerable.Range(0, memories.Length).Select(index => new Figure(100 + (ulong)index, new(4 + index % 4, 0, index / 4 - 1), new(.4f, 1.8f)))]);
            Wayfinder ways = new(new WalkGround(spatial, bed.Session), new WalkRules { KeepApart = new BodiesApart(Figures, new()), Backoff = new(8, 256) });
            MeleeCircle circle = new(new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2f, KeepPace: .75f, PatienceSeconds: 4f),
                (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, 1.8f), grids));
            pursuit = new(ways, circle);
        }

        internal Figures Figures { get; }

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
