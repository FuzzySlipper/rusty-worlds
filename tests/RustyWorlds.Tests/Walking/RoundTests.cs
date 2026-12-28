using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Hunters whose target stands on the far side of something: near as a straight line goes, and a way off as they have to
/// walk. The bodies and distances are those of a wolf and a deer that once stood still for ever either side of a rock.
/// </summary>
public sealed class RoundTests
{
    private const float Seconds = 1f / 60, Stride = 6.4f * Seconds, Reach = 1.1f, TargetRadius = .4f;
    private const ulong Target = 1;
    private static readonly BodySize Wolf = new(.35f, .9f);
    private static readonly Solid Rock = new(new(-1, 0, -1.2f), new(1, 1.8f, 1.2f));
    private static readonly Vector3 Behind = new(.2f, 0, -1.6f), Before = new(2.4f, 0, 1.6f);

    [Theory]
    [InlineData("a rock")]
    [InlineData("a wall")]
    [InlineData("a stream")]
    public void A_hunter_near_its_target_with_something_between_them_comes_round_it_and_strikes(string between) =>
        Bed.Run(between switch { "a rock" => [Rock], "a wall" => [new(new(-6, 0, -.2f), new(9, 3, .2f))], _ => [] }, bed =>
        {
            // The stream can be seen across but not struck across, and has a ford at one end.
            Patch stream = new(new(-6, 0, -.4f), new(17, 1, 1.4f)) { Closed = between == "a stream" };
            Hunt hunt = new(bed, between == "a rock" ? Behind : new(0, 0, -.8f), slots: 4, [stream], between == "a rock" ? Before : new(1, 0, 2));
            Assert.True(hunt.Until(() => hunt.Last[0].StrikeDue, 360), $"It never struck: {hunt}");
        });

    [Fact]
    public void With_no_way_round_it_comes_as_near_as_it_can_and_says_that_it_is_blocked() =>
        Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            Hunt hunt = new(bed, new(0, 0, -.8f), slots: 4, [], new Vector3(2.5f, 0, 2.5f));
            hunt.Until(() => false, 180);
            Assert.Equal((PursuitState.Blocked, false), (hunt.Last[0].State, hunt.Last[0].StrikeDue));
            Assert.InRange(hunt.Wolves.All[0].Feet.X, -.6f, .6f);
            Assert.InRange(hunt.Wolves.All[0].Feet.Z, .2f, 1);
        });

    [Fact]
    public void With_every_turn_taken_it_still_comes_round_to_wait_where_it_sees_the_fight() => Bed.Run([Rock], bed =>
    {
        // One in front of the target has the only turn, and there is room beside it.
        Hunt hunt = new(bed, Behind, slots: 1, [], new(.2f, 0, -3), Before);
        Assert.True(hunt.Until(() => hunt.Last[1].State == PursuitState.Wait && hunt.Sees[1], 360), $"It never came round: {hunt}");
        Assert.True(hunt.Last[0].StrikeDue && !hunt.Last[1].StrikeDue, $"It took a turn that was taken: {hunt}");
        Vector3 waits = hunt.Wolves.All[1].Feet;
        hunt.Until(() => !hunt.Sees[1], 120);
        Assert.True(hunt.Sees[1] && Vector3.Distance(waits, hunt.Wolves.All[1].Feet) < .5f, $"It left its place at {waits}: {hunt}");
    });

    [Theory]
    [InlineData(1.5f)]
    [InlineData(1.8f)]
    [InlineData(2.1f)]
    public void One_whose_waiting_place_lies_behind_it_backs_to_it_and_stands(float off) => Bed.Run([], bed =>
    {
        // The only turn is taken, and it sees no more of its target than what it faces.
        Hunt hunt = new(bed, new(.25f, 0, .25f), slots: 1, [], new(.25f, 0, -.9f), new(.25f, 0, .25f + off)) { ByEye = true };
        Figure waits = hunt.Wolves.All[1];
        hunt.Until(() => false, 1);
        List<Vector3> stood = [];
        for (int i = 0; i < 180; i++)
        {
            hunt.Until(() => false, 1);
            stood.Add(waits.Feet);
            Assert.True(hunt.Faces(waits), $"It turned its back at step {i}: {hunt}");
        }
        Assert.Equal(PursuitState.Wait, hunt.Last[1].State);
        Assert.True(stood.TakeLast(60).All(feet => feet == waits.Feet), $"It never stood still: {hunt}");
    });

    [Theory]
    [InlineData(.6f)]
    [InlineData(.8f)]
    [InlineData(1f)]
    public void One_too_near_its_target_between_two_strikes_backs_to_its_slot_and_strikes_again(float off) => Bed.Run([], bed =>
    {
        Hunt hunt = new(bed, new(.25f, 0, .25f), slots: 1, [], new Vector3(.25f, 0, .25f + off)) { ByEye = true, MayStrike = false };
        List<Vector3> stood = [];
        for (int i = 0; i < 60; i++)
        {
            hunt.Until(() => false, 1);
            stood.Add(hunt.Wolves.All[0].Feet);
            Assert.True(hunt.Faces(hunt.Wolves.All[0]), $"It turned its back at step {i}: {hunt}");
        }
        Assert.True(stood.TakeLast(30).All(feet => feet == stood[^1]), $"It never stood still: {hunt}");
        hunt.MayStrike = true;
        Assert.True(hunt.Until(() => hunt.Last[0].StrikeDue, 1), $"It forgot its target: {hunt}");
    });

    [Fact]
    public void One_that_strikes_from_where_no_slot_fits_stays_there_between_two_strikes() => Bed.Run([], bed =>
    {
        // Closed ground begins just behind the hunter, where its place on the ring would be.
        Patch ledge = new(new(1.6f, 0, -4), new(8, 1, 4)) { Closed = true };
        Vector3 stands = new(1.25f, 0, .25f);
        Hunt hunt = new(bed, new(.25f, 0, .25f), slots: 4, [ledge], stands);
        hunt.Until(() => false, 5);
        Assert.True(hunt.Last[0].StrikeDue);
        hunt.MayStrike = false;
        for (int i = 0; i < 60; i++)
        {
            hunt.Until(() => false, 1);
            Assert.True(hunt.Last[0].State == PursuitState.Chase && hunt.Wolves.All[0].Feet == stands, $"It went for a place it can't stand on: {hunt}");
        }
        hunt.MayStrike = true;
        Assert.True(hunt.Until(() => hunt.Last[0].StrikeDue, 1));
    });

    /// <summary>Those who can't get on are asked about every step like anyone, so a few of them mustn't slow the game.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_that_cannot_get_there_asks_little_more_of_the_engine_than_one_closing_in(bool free) =>
        Bed.Run([new(new(-20, 0, -.2f), new(20, 3, .2f))], bed =>
        {
            Vector3 target = new(0, 0, -.8f);
            // With no turn free, another on the target's side of the wall has the only one.
            double Asks(Vector3 from, int after, int steps)
            {
                Hunt hunt = free ? new(bed, target, slots: 1, [], from) : new(bed, target, slots: 1, [], from, target - Vector3.UnitZ * 1.4f);
                hunt.Until(() => false, after);
                int asked = 0;
                for (int i = 0; i < steps; i++) asked += hunt.Asks(0);
                Assert.False(hunt.Last[0].StrikeDue);
                return asked / (double)steps;
            }
            double closing = Asks(new(3.5f, 0, -3), 0, 15), stuck = Asks(new(2.5f, 0, 2.5f), 120, 60);
            Assert.True(stuck <= closing * 2, $"One closing in asks {closing:0.0} questions a step, and one that is stuck {stuck:0.0}.");
        });

    /// <summary>
    /// A piece of the floor beside the target stands by itself, with a deep trench about it. One could strike from it, but nobody gets onto it. Whoever
    /// comes from that side has its first place there.
    /// </summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(4, 2)]
    public void One_that_finds_no_way_to_its_place_is_given_another(int hunters, int slots) => Bed.Run([], bed =>
    {
        const float near = .7f, far = 2.6f, wide = 1.4f, trench = .5f;
        bed.Lay([new(new(-18, -1, -14), new(near, 0, 14)), new(new(far, -1, -14), new(18, 0, 14)), new(new(near, -1, -14), new(far, 0, -wide)), new(new(near, -1, wide), new(far, 0, 14)),
            new(new(near + trench, -1, -wide + trench), new(far - trench, 0, wide - trench)), new(new(-18, -5, -14), new(18, -4, 14))]);
        Hunt hunt = new(bed, Vector3.Zero, slots, [], [.. Enumerable.Range(0, hunters).Select(i => new Vector3(5 + i / 2 * 1.5f, 0, (i % 2 - .5f) * 1.5f))]);
        int longest = 0, lost = 0;
        Assert.True(hunt.Until(() =>
        {
            for (int i = 0; i < hunters; i++) longest = Math.Max(longest, lost = i == 0 && hunt.Last[i].State == PursuitState.Blocked ? lost + 1 : i == 0 ? 0 : lost);
            return hunt.Last.Count(one => one.State == PursuitState.Strike) == slots;
        }, 360), hunt.ToString());
        Assert.True(longest < 30, $"One was held up for {longest} steps.");
    });

    /// <summary>
    /// The next place may be less than a metre from the one it found no way to. A way to that one is looked for all the same, and at once.
    /// Where a game's own turns keep to the first place, it asks for the way there no more often than for any other it can't go.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_given_another_place_close_by_goes_there(bool another) => Bed.Run([], bed =>
    {
        Vector3 cutOff = new(1.4f, 0, 0), open = new(.45f, 0, 0);
        const float near = .7f, far = 2.6f, wide = 1.4f, trench = .5f;
        bed.Lay([new(new(-18, -1, -14), new(near, 0, 14)), new(new(far, -1, -14), new(18, 0, 14)), new(new(near, -1, -14), new(far, 0, -wide)), new(new(near, -1, wide), new(far, 0, 14)),
            new(new(near + trench, -1, -wide + trench), new(far - trench, 0, wide - trench)), new(new(-18, -5, -14), new(18, -4, 14))]);
        bed.Grid(1, new(-18, -2, -14), new(18, 4, 14), .5);
        Asked asked = Asked.Of(bed.Engine.Spatial);
        Wayfinder ways = new(new WalkGround(new Barriers(asked.Service, bed.Session)), new WalkRules { Backoff = new(8, 64) });
        PlacesInTurn turns = new(cutOff, open);
        Pursuit pursuit = new(ways, another ? turns : new OnePlace(cutOff));
        Figure wolf = new(100, new(5, 0, 0), Wolf);
        PursuitMemory memory = default;
        int searches = 0;
        for (ulong step = 1; step <= 240 && Figures.Planar(wolf.Feet - open) > .3f; step++)
        {
            asked.Clear();
            wolf.Place(pursuit.Step(wolf.Walker, ref memory, new Quarry(Target, new(-.6f, 0, 0), TargetRadius, Noticed: true, InSight: true, 3), new PursuitOrder(PursuitMove.Chase, Reach) { TakesTurn = true, BlockedAfter = 2 }, new Gait(Stride, Seconds, [1], 8192, step)).Walk);
            if (asked.Steps.Any(ask => Figures.Planar(ask.Target - cutOff) < .01f)) searches++;
        }
        if (!another)
        {
            Assert.InRange(searches, 1, 8);
            return;
        }
        Assert.True(Figures.Planar(wolf.Feet - open) <= .3f, $"It stands at {wolf.Feet}.");
        Assert.Equal(1, turns.GivenUp);
    });

    /// <summary>Turns that give one place after another, the next each time there is no way to the last.</summary>
    private sealed class PlacesInTurn(params Vector3[] places) : IMeleeTurns
    {
        internal int GivenUp { get; private set; }

        public MeleeTurn Claim(in MeleeClaim claim) => new(MeleeTurnKind.Slot, places[Math.Min(GivenUp, places.Length - 1)]);
        public void Release(ulong attacker) { }
        public bool NoWay(ulong attacker) => ++GivenUp < places.Length;
    }

    /// <summary>Turns that know nothing of ways, and always give the same place.</summary>
    private sealed class OnePlace(Vector3 place) : IMeleeTurns
    {
        public MeleeTurn Claim(in MeleeClaim claim) => new(MeleeTurnKind.Slot, place);
        public void Release(ulong attacker) { }
    }

    /// <summary>A few hunters after one target that stands still, each put where walking says.</summary>
    private sealed class Hunt
    {
        private readonly Pursuit pursuit;
        private readonly Asked asked;
        private readonly Barriers sight;
        private readonly Vector3 target;
        private readonly PursuitMemory[] memories;
        private ulong step;

        internal Hunt(Bed bed, Vector3 target, int slots, IGridCells[] parts, params Vector3[] hunters)
        {
            this.target = target;
            bed.Grid(1, new(-18, -2, -14), new(18, 4, 14), .5, parts);
            (asked, sight) = (Asked.Of(bed.Engine.Spatial), new(bed.Engine.Spatial, bed.Session));
            Wolves = new([.. hunters.Select((feet, i) => new Figure(100 + (ulong)i, feet, Wolf) { Yaw = Facing.Yaw(target - feet) })]);
            Wayfinder ways = new(new WalkGround(new Barriers(asked.Service, bed.Session)), new WalkRules { KeepApart = new BodiesApart(Wolves, new()), Backoff = new(8, 64) });
            pursuit = new(ways, new MeleeCircle(new(slots, Gap: .1f, WaitMargin: .6f, Approach: 2, KeepPace: .75f, PatienceSeconds: 4),
                (body, place, radius) => ways.Reaches(body.Feet, place, new(radius, Wolf.Height), [1])));
            (memories, Last, Sees) = (new PursuitMemory[hunters.Length], new PursuitStep[hunters.Length], new bool[hunters.Length]);
        }

        internal Figures Wolves { get; }
        internal PursuitStep[] Last { get; }

        /// <summary>Whether their attacks are ready.</summary>
        internal bool MayStrike { get; set; } = true;

        /// <summary>Who has a clear line to the target.</summary>
        internal bool[] Sees { get; }

        /// <summary>Whether they notice their target only while they face it, and look for it where it last was.</summary>
        internal bool ByEye { get; init; }

        internal bool Until(Func<bool> so, int steps)
        {
            for (int i = 0; i < steps && !so(); i++) Step();
            return so();
        }

        /// <summary>One step, and how many questions this hunter's part of it put to the Engine.</summary>
        internal int Asks(int hunter)
        {
            int asks = 0;
            Step((one, count) => asks = one == hunter ? count : asks);
            return asks;
        }

        private void Step(Action<int, int>? told = null)
        {
            step++;
            for (int i = 0; i < Last.Length; i++)
            {
                asked.Clear();
                Figure wolf = Wolves.All[i];
                // A blow needs a clear line, and lands on the near side of the body it is meant for.
                Sees[i] = !sight.Stops(Reaching.Look, wolf.Feet + Vector3.UnitY * .45f, target + Vector3.UnitY * .45f);
                Quarry quarry = new(Target, target, TargetRadius, Noticed: !ByEye || Faces(wolf), Sees[i], MathF.Max(0, Figures.Planar(target - wolf.Feet) - TargetRadius));
                Last[i] = pursuit.Step(wolf.Walker, ref memories[i], quarry, new PursuitOrder(PursuitMove.Chase, Reach) { TakesTurn = true, MayStrike = MayStrike, Search = ByEye ? new(4, 1) : null }, new Gait(Stride, Seconds, [1], 8192, step));
                told?.Invoke(i, asked.Steps.Count + asked.Rays.Count + asked.Grids.Count);
                wolf.Place(Last[i].Walk);
            }
        }

        internal bool Faces(Figure wolf) => Vector3.Dot(Facing.Forward(wolf.Yaw), target - wolf.Feet) > 0;

        public override string ToString() => string.Join("; ", Wolves.All.Select((wolf, i) => $"{wolf.Id} {Last[i].State} {Last[i].Turn?.Kind} at ({wolf.Feet.X:0.00},{wolf.Feet.Z:0.00})"));
    }
}
