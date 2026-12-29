using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// A pack after one target, taking turns to strike. On open ground four close in and the rest stand on the ring outside
/// them, facing the fight, and keep pace when it moves. In a corridor one fights and the rest line up behind it.
/// </summary>
public sealed class PackTests
{
    private const float Reach = 1.5f, Radius = .4f, TargetRadius = .25f, Seconds = 1f / 60;
    private const ulong Target = 1;
    private static readonly MeleeCircleTuning Tuning = new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2f, KeepPace: .75f, PatienceSeconds: 4f);

    /// <summary>Where the circle's ring stands and where its waiting ring does, for these bodies.</summary>
    private const float Ring = 1.35f, Waiting = Ring + 2 * Radius + .1f + .5f;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_open_ground_four_strike_and_the_rest_wait_outside_facing_the_fight_and_keep_pace(bool pushed) => Run(corridor: false, pushed, pack =>
    {
        pack.Steps(360);
        (Figure[] holders, Figure[] waiters) = pack.Settled();
        Assert.Equal((4, 4), (holders.Length, waiters.Length));
        Assert.All(holders, holder => Assert.True(pack.Distance(holder) <= Reach + .05f, $"{holder.Id} holds a turn {pack.Distance(holder):0.00} m off, beyond its reach: {pack}"));
        Assert.All(waiters, waiter =>
        {
            Assert.True(pack.Distance(waiter) >= Ring + Radius - .05f, $"{waiter.Id} waits {pack.Distance(waiter):0.00} m off, inside the circle: {pack}");
            Assert.True(Vector3.Dot(Facing.Forward(waiter.Yaw), Vector3.Normalize(pack.At - waiter.Feet)) > .9f, $"{waiter.Id} does not face the fight.");
        });
        // Standing, no one shuffles.
        Vector3[] before = [.. waiters.Select(waiter => waiter.Feet)];
        pack.Steps(60);
        Assert.All(waiters.Zip(before), stood => Assert.True(Vector3.Distance(stood.First.Feet, stood.Second) < .01f, $"{stood.First.Id} shuffled while it waited."));
        Assert.All(pack.Figures.All, figure => Assert.True(pack.Reversals[figure.Id] <= (pushed ? 12 : 4), $"{figure.Id} turned back {pack.Reversals[figure.Id]} times."));

        // The fight moves off 3 m: the waiters keep pace, still outside the circle.
        for (int step = 0; step < 180; step++)
        {
            pack.At += new Vector3(-3f / 180, 0, 0);
            pack.Steps(1);
        }
        pack.Steps(180);
        (_, waiters) = pack.Settled();
        Assert.All(waiters, waiter => Assert.True(pack.Distance(waiter) >= Ring + Radius - .05f && pack.Distance(waiter) <= Waiting + Tuning.KeepPace + .3f,
            $"{waiter.Id} stands {pack.Distance(waiter):0.00} m off after the fight moved, not on the waiting ring: {pack}"));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void In_a_corridor_one_strikes_and_the_rest_line_up_behind_it(bool pushed) => Run(corridor: true, pushed, pack =>
    {
        pack.Steps(480);
        (Figure[] holders, Figure[] waiters) = pack.Settled();
        Assert.Single(holders);
        Assert.All(pack.Figures.All, figure => Assert.True(figure.Feet.X > pack.At.X, $"{figure.Id} got past the target: {pack}"));
        Assert.All(waiters, waiter => Assert.True(pack.Distance(waiter) >= Ring + Radius - .05f, $"{waiter.Id} waits inside the circle: {pack}"));
    });

    /// <summary>
    /// After a save is loaded mid-fight in a corridor, the circle starts empty and walkers may claim in any order. Even when
    /// everyone behind claims first, the one standing in reach takes the turn instead of being told to wait and walk back.
    /// </summary>
    [Fact]
    public void After_a_corridor_load_with_furthest_claiming_first_the_striker_keeps_the_turn() => Run(corridor: true, pushed: false, pack =>
    {
        pack.Steps(480);
        (Figure[] beforeHolders, _) = pack.Settled();
        Figure striker = Assert.Single(beforeHolders);
        Assert.True(pack.Distance(striker) <= Reach + .05f, $"Striker {striker.Id} is {pack.Distance(striker):0.00} m off before reload: {pack}");
        Vector3 strikerFeet = striker.Feet;

        pack.Reload();
        pack.Steps(120, furthestFirst: true);
        (Figure[] afterHolders, Figure[] afterWaiters) = pack.Settled();
        Assert.Equal([striker], afterHolders);
        Assert.Equal(pack.Figures.Count - 1, afterWaiters.Length);
        Assert.True(Vector3.Distance(striker.Feet, strikerFeet) < .05f, $"Striker {striker.Id} backed away from {strikerFeet} to {striker.Feet}: {pack}");
    });

    /// <summary>
    /// Two stand side by side in a doorway and reach a target in the room. The passage behind them is too shallow to wait in, and their
    /// bodies are a little too wide for two slots there. Without a turn the second would stand in the doorway for good.
    /// </summary>
    [Fact]
    public void Two_that_reach_their_target_from_a_doorway_with_no_room_to_wait_both_strike() =>
        Bed.Run([new(new(-9, 0, -.2f), new(-1.2f, 3, 0)), new(new(1.2f, 0, -.2f), new(9, 3, 0)), new(new(-9, 0, 1.8f), new(9, 3, 2))], bed =>
        {
            bed.Grid(1, new(-8, -1, -8), new(8, 3, 3), .5, new BodySize(.25f, 1.8f));
            BodySize wide = new(.58f, .9f) { WalksIn = .25f };
            Vector3 target = new(0, 0, -2.4f);
            Figures two = new(new Figure(100, new(.8f, 0, .1f), wide), new Figure(101, new(-.3f, 0, 0), wide));
            Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { KeepApart = new BodiesApart(two, new()) });
            Pursuit pursuit = new(ways, new MeleeCircle(Tuning, (at, place, radius) => ways.Reaches(at.Feet, place, wide with { Radius = radius }, [1])));
            PursuitMemory[] memories = new PursuitMemory[2];
            int[] strikes = new int[2];
            for (ulong step = 1; step <= 120; step++)
                for (int i = 0; i < 2; i++)
                {
                    Figure one = two.All[i];
                    // A strike lands on the near side of the body it is meant for, from the front of the one that strikes.
                    float distance = MathF.Max(0, Figures.Planar(target - one.Feet) - .7f);
                    PursuitStep next = pursuit.Step(one.Walker, ref memories[i], new Quarry(Target, target, TargetRadius, true, true, distance),
                        new PursuitOrder(PursuitMove.Chase, 2) { TakesTurn = true }, new Gait(Bed.Speed * Seconds, Seconds, [1], 8192, step));
                    one.Place(next.Walk);
                    if (next.StrikeDue) strikes[i]++;
                }
            Assert.True(strikes.All(count => count > 100), $"Of 120 steps they stood to strike in {strikes[0]} and {strikes[1]}: {two.Where()}");
        });

    /// <summary>
    /// Eight walkers 6 to 9 m east of a target at the origin. With <paramref name="corridor"/>, walls along x at z ±0.8
    /// make a corridor with room for one abreast at the target.
    /// </summary>
    private static void Run(bool corridor, bool pushed, Action<Pack> test) =>
        Bed.Run(corridor ? [new(new(-15, 0, -1.2f), new(15, 3, -.8f)), new(new(-15, 0, .8f), new(15, 3, 1.2f))] : [], bed =>
        {
            bed.Grid(1, new(-14, -2, -14), new(14, 4, 14), .25);
            test(new Pack(bed, pushed, corridor ? .5f : 2.5f));
        });

    private sealed class Pack
    {
        private readonly Bed bed;
        private readonly bool pushed;
        private readonly Wayfinder ways;
        private MeleeCircle circle;
        private Pursuit pursuit;
        private readonly Dictionary<ulong, PursuitMemory> memories = [];
        private readonly Dictionary<ulong, PursuitState> last = [];
        private readonly Dictionary<ulong, Vector3> going = [];
        private ulong step;

        internal Pack(Bed bed, bool pushed, float abreast)
        {
            (this.bed, this.pushed) = (bed, pushed);
            Figures = new([.. Enumerable.Range(0, 8).Select(index => new Figure(100 + (ulong)index, new(6 + index / 2, 0, (index % 2 - .5f) * abreast), new(Radius, 1.8f)))]);
            ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { KeepApart = new BodiesApart(Figures, new()) });
            circle = new(Tuning, (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, 1.8f), [1]));
            pursuit = new(ways, circle);
            Reversals = Figures.All.ToDictionary(figure => figure.Id, _ => 0);
        }

        internal Figures Figures { get; }
        internal Vector3 At { get; set; }
        internal Dictionary<ulong, int> Reversals { get; }

        /// <summary>Starts a fresh circle and pursuit memory at the pack's present places, as after loading a save.</summary>
        internal void Reload()
        {
            circle = new(Tuning, (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, 1.8f), [1]));
            pursuit = new(ways, circle);
            memories.Clear();
            last.Clear();
            going.Clear();
            step = 0;
        }

        internal void Steps(int count, bool furthestFirst = false)
        {
            for (int index = 0; index < count; index++)
            {
                step++;
                IEnumerable<Figure> order = furthestFirst ? Figures.All.OrderByDescending(Distance) : Figures.All;
                foreach (Figure figure in order)
                {
                    Vector3 before = figure.Feet;
                    PursuitMemory memory = memories.GetValueOrDefault(figure.Id);
                    PursuitStep next = pursuit.Step(figure.Walker, ref memory, new Quarry(Target, At, TargetRadius, true, true, Distance(figure)),
                        new PursuitOrder(PursuitMove.Chase, Reach) { TakesTurn = true }, new Gait(Bed.Speed * Seconds, Seconds, [1], 8192, step));
                    (memories[figure.Id], last[figure.Id]) = (memory, next.State);
                    if (pushed) figure.Push(bed, next.Walk, Seconds);
                    else figure.Place(next.Walk);
                    Vector3 moved = (figure.Feet - before) with { Y = 0 };
                    if (moved.Length() < .002f) continue;
                    // Past the first seconds, in which the pack closes in, one that turns back on its way is jostling.
                    if (step > 160 && going.TryGetValue(figure.Id, out Vector3 way) && Vector3.Dot(Vector3.Normalize(moved), way) < -.5f) Reversals[figure.Id]++;
                    going[figure.Id] = Vector3.Normalize(moved);
                }
            }
        }

        /// <summary>Who holds a turn and who waits: everyone, once the pack has closed in.</summary>
        internal (Figure[] Holders, Figure[] Waiters) Settled()
        {
            Figure[] holders = [.. Figures.All.Where(figure => circle.Holds(figure.Id, Target))], waiters = [.. Figures.All.Where(figure => last[figure.Id] == PursuitState.Wait)];
            Assert.True(holders.Length + waiters.Length == Figures.Count, $"Not everyone holds a turn or waits: {this}");
            return (holders, waiters);
        }

        internal float Distance(Figure figure) => Figures.Planar(figure.Feet - At);

        public override string ToString() => string.Join("; ", Figures.All.Select(figure =>
            $"{figure.Id} {last[figure.Id]}{(circle.Holds(figure.Id, Target) ? " holds" : "")} at ({figure.Feet.X:0.00},{figure.Feet.Z:0.00}) {Distance(figure):0.00} m"));
    }
}
