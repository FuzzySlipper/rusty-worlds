using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// What walking allocates each step: nothing, whatever a walker is doing, but the list of grids that everyone waiting
/// without a route shares. A walker that keeps to a whole route asks the Engine for nothing at all once it goes straight on.
/// </summary>
[Collection(ByThemselves.Name)]
public sealed class AllocationTests
{
    private const float Seconds = 1f / 60, Stride = Bed.Speed * Seconds;

    [Fact]
    public void A_walker_on_a_whole_route_allocates_nothing_and_asks_the_engine_nothing() => Bed.Run([], bed =>
    {
        WalkGrid grid = bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
        Asked asked = Asked.Of(bed.Engine.Spatial);
        Wayfinder ways = new(new WalkGround(new Barriers(asked.Service, bed.Session)), new WalkRules { Backoff = new(8, 256) });
        WalkRoute route = new(grid, drift: 1);
        Figure figure = new(1, new(-10, 0, -10), Bed.Person);
        ulong[] grids = [1];
        ulong step = 0;
        void Walk(int steps)
        {
            for (int i = 0; i < steps; i++) figure.Place(ways.Step(figure.Walker, new WalkRequest(new(10, 0, 10), Stride, Seconds, grids, 8192, ++step) { Route = route }));
        }
        // It begins off the middle of its cells, and comes nearer it with each.
        Walk(120);
        asked.Clear();
        AssertNothing(200, () => Bytes(() => Walk(1)));
        Assert.Empty(asked.Steps);
        Assert.Empty(asked.Rays);
        Assert.Equal(0, asked.Sweeps);
        Assert.True(figure.Feet.X > -2, $"It stands at {figure.Feet}.");
    });

    [Fact]
    public void A_walker_on_a_whole_route_has_its_way_looked_at_once_in_a_cell_at_most_and_not_when_it_goes_straight_on() => Bed.Run([], bed =>
    {
        WalkGrid grid = bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
        Asked asked = Asked.Of(bed.Engine.Spatial);
        Wayfinder ways = new(new WalkGround(new Barriers(asked.Service, bed.Session)), new WalkRules());
        WalkRoute route = new(grid, drift: 1);
        Vector3 goal = new(10, 0, 3);
        Figure figure = new(1, new(-10, 0, -10), Bed.Person);
        for (ulong step = 1; step <= 700; step++) figure.Place(ways.Step(figure.Walker, new WalkRequest(goal, Stride, Seconds, [1], 8192, step) { Route = route }));
        Assert.True(Figures.Planar(figure.Feet - goal) < .01f, $"It stands at {figure.Feet}.");
        Assert.Single(asked.Steps);
        Assert.True(route.Points.Count > 60 && asked.Sweeps is > 0 and < 30, $"{asked.Sweeps} looks for {route.Points.Count} cells.");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_walker_round_the_end_of_a_wall_allocates_nothing(bool keeps) => Bed.Run([new(new(-20, 0, -.1f), new(1.3f, 3, .1f))], bed =>
    {
        WalkGrid grid = bed.Grid(1, new(-6, -2, -6), new(6, 4, 6), .8);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules());
        Figure figure = new(1, default, Bed.Person);
        WalkRoute? route = keeps ? new(grid, drift: 1) : null;
        ulong[] grids = [1];
        ulong step = 0;
        void Step() => figure.Place(ways.Step(figure.Walker, new WalkRequest(new(0, 0, -2.2f), Stride, Seconds, grids, 8192, ++step) { Route = route }));
        void Begin()
        {
            figure.Feet = new(0, 0, 2.2f);
            for (int i = 0; i < 5; i++) Step();
        }
        Begin();
        for (int i = 0; i < 200; i++) Step();
        Begin();
        AssertNothing(140, () => Bytes(Step));
        Assert.True(figure.Feet.Z < -1, $"It stands at {figure.Feet}.");
    });

    [Theory]
    [InlineData(12, 8)]
    [InlineData(100, 80)]
    public void A_pack_in_a_crowd_taking_turns_allocates_nothing(int count, int waiting) => Bed.Run([], bed =>
    {
        bed.Grid(1, new(-14, -2, -14), new(14, 4, 14));
        Pack pack = new(bed, bed.Engine.Spatial, count);
        for (int i = 0; i < 90; i++) pack.Step();
        Assert.True(pack.Waiting >= waiting, $"Only {pack.Waiting} wait their turn.");
        AssertNothing(60, () => Bytes(pack.Step));
    });

    /// <summary>A file of them in a passage too narrow for all of a body: going by the door, held up beside it, and one stopped there.</summary>
    [Fact]
    public void Wide_bodies_by_a_shut_door_allocate_nothing() => Bed.Run([new(new(-.9f, 0, -16), new(-.6f, 3, 16)), new(new(.6f, 0, -16), new(.9f, 3, -.7f)), new(new(.6f, 0, .7f), new(.9f, 3, 16))], bed =>
    {
        ShutDoors doors = new(new TestDoors(new Door(7, new(.6f, 0, -.7f), new(.7f, 2.5f, .7f), true)));
        bed.Grid(1, new(-2, -2, -14), new(2, 4, 14), .5, doors);
        Figures file = new([.. Enumerable.Range(0, 3).Select(i => new Figure((ulong)i + 1, new(0, 0, 3 + i * 2.2f), new(.99f, 1.8f) { WalksIn = .3f }))]);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, doors)), new WalkRules { KeepApart = new BodiesApart(file, new()), Backoff = new(8, 256) });
        Pursuit pursuit = new(ways);
        PursuitMemory[] memories = new PursuitMemory[file.Count];
        ulong[] grids = [1];
        ulong step = 0;
        int beside = 0;
        void Step()
        {
            step++;
            for (int i = 0; i < file.All.Length; i++)
            {
                Figure figure = file.All[i];
                Vector3 target = new(0, 0, -2.5f);
                Quarry quarry = new(100, target, .3f, true, true, Figures.Planar(figure.Feet - target));
                figure.Place(pursuit.Step(figure.Walker, ref memories[i], quarry, new PursuitOrder(PursuitMove.Chase, 1.8f), new Gait(Stride, Seconds, grids, 8192, step)).Walk);
                // So near, some of its body is beside the leaf.
                if (MathF.Abs(figure.Feet.Z) < .7f + .99f) beside++;
            }
        }
        for (int i = 0; i < 30; i++) Step();
        AssertNothing(200, () => Bytes(Step));
        Assert.True(beside > 300, $"They were beside the door {beside} times: {file.Where()}");
    });

    /// <summary>On a route the game planned to a place beside the door: it is searched once more, for where all of the body is clear.</summary>
    [Fact]
    public void A_wide_body_on_a_planned_route_past_a_shut_door_allocates_nothing() => Bed.Run([new(new(-.9f, 0, -16), new(-.6f, 3, 16)), new(new(.6f, 0, -16), new(.9f, 3, -.7f)), new(new(.6f, 0, .7f), new(.9f, 3, 16))], bed =>
    {
        ShutDoors doors = new(new TestDoors(new Door(7, new(.6f, 0, -.7f), new(.7f, 2.5f, .7f), true)));
        WalkGrid grid = bed.Grid(1, new(-2, -2, -14), new(2, 4, 14), .5, doors);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, doors)), new WalkRules());
        Figure figure = new(1, new(0, 0, 4), new(.99f, 1.8f) { WalksIn = .3f });
        WalkRoute route = new(grid, drift: 1);
        Vector3 goal = new(0, 0, -.9f);
        Assert.Equal(NavigationPathOutcome.Reached, route.Plan(bed.Engine.Spatial, figure.Feet, goal, 8192));
        ulong[] grids = [1];
        ulong step = 0;
        void Step() => figure.Place(ways.Step(figure.Walker, new(goal, Stride, Seconds, grids, 8192, ++step) { Route = route }));
        for (int i = 0; i < 5; i++) Step();
        AssertNothing(200, () => Bytes(Step));
        Assert.True(Figures.Planar(figure.Feet - new Vector3(.6f, 0, -.7f)) >= .988f && figure.Feet.Z < -.9f, $"It stands at {figure.Feet}.");
    });

    [Theory]
    [InlineData("flooded")]
    [InlineData("off the grid")]
    [InlineData("shut in")]
    public void A_walker_in_trouble_allocates_nothing_but_the_list_of_grids_it_waits_on(string trouble) =>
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
                WalkGround ground = new(new Barriers(spatial, bed.Session));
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

            AssertNothing(200, () =>
            {
                step++;
                asked.Clear();
                Step(recorded);
                Assert.True(asked.Grids.Count <= 1);
                long list = Bytes(() =>
                {
                    for (int each = 0; each < asked.Grids.Count; each++) bed.Engine.Spatial.ReadNavigationGrids(asked.Grids[each]);
                });
                return Bytes(() => Step(direct)) - list;
            });
        });

    /// <summary>
    /// Whether a step allocates nothing, going by most of them. One object made each step leaves none that do. .NET's count
    /// for a thread is out by up to thousands of bytes when the collector works during a step, and the tests that run
    /// beside this one set it off, so a few steps, and what they add up to, say nothing.
    /// </summary>
    private static void AssertNothing(int steps, Func<long> allocated)
    {
        long[] each = [.. Enumerable.Range(0, steps).Select(_ => allocated())];
        int none = each.Count(bytes => bytes == 0);
        Assert.True(none > steps / 2, $"Only {none} of {steps} steps allocated nothing; the middle one {each.Order().ElementAt(steps / 2)} bytes.");
    }

    private static long Bytes(Action work)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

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
            Wayfinder ways = new(new WalkGround(new Barriers(spatial, bed.Session)), new WalkRules { KeepApart = new BodiesApart(Figures, new()), Backoff = new(8, 256) });
            circle = new(new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2f, KeepPace: .75f, PatienceSeconds: 4f),
                (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, 1.8f), grids));
            pursuit = new(ways, circle);
        }

        internal Figures Figures { get; }
        internal int Waiting => circle.WaitingFor(1).Count;

        internal void Step()
        {
            step++;
            for (int i = 0; i < Figures.All.Length; i++)
            {
                Figure figure = Figures.All[i];
                Quarry quarry = new(1, default, .25f, true, true, Figures.Planar(figure.Feet));
                PursuitStep next = pursuit.Step(figure.Walker, ref memories[i], quarry, new PursuitOrder(PursuitMove.Chase, 1.5f) { TakesTurn = true }, new Gait(Stride, Seconds, grids, 8192, step));
                figure.Place(next.Walk);
            }
        }
    }
}
