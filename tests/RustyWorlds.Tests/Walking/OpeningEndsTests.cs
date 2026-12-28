using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>A pack after someone close behind a doorway, with the Engine's crowd.</summary>
public sealed class OpeningEndsTests
{
    private const float Seconds = 1f / 60, Speed = 3, Reach = 1.95f;
    private const ulong Player = 1;
    private static readonly BodySize Rat = new(.35f, .8f);

    private static Solid[] Doorway(float wide) => [new(new(-12, 0, -.2f), new(-wide / 2, 3, .2f)), new(new(wide / 2, 0, -.2f), new(12, 3, .2f))];

    [Theory]
    [InlineData(1.6f, 2)]
    [InlineData(1f, 1)]
    public void As_many_strike_at_once_through_a_doorway_as_fit_beside_each_other(float wide, int fit) => Bed.Run(Doorway(wide), bed =>
    {
        Fight fight = new(bed, new(0, 0, 1.6f), [.. Enumerable.Range(0, 4).Select(i => new Vector3(-.6f + i % 2 * 1.2f, 0, -3 - i / 2))]);
        int most = 0, both = 0;
        for (int step = 0; step < 900; step++)
        {
            int strike = fight.Step();
            most = Math.Max(most, strike);
            if (step >= 600 && strike == fit) both++;
        }
        Assert.True(most == fit && both > 240, $"{most} at most, {fit} at once in {both} of the last 300 steps: {fight.Figures.Where()}");
        Assert.True(fight.Figures.Closest() > -.06f, fight.Figures.Where());
    });

    [Fact]
    public void One_that_strikes_steps_to_the_end_that_nobody_waits_beside() => Bed.Run(Doorway(1.6f), bed =>
    {
        // The first strikes a little to the left, and the second waits close by on that side.
        Fight fight = new(bed, new(0, 0, 1.6f), new Vector3(-.12f, 0, -.25f), new Vector3(-.85f, 0, -.6f));
        int both = 0;
        for (int step = 0; step < 480; step++) if (fight.Step() == 2 && step >= 240) both++;
        Assert.True(both > 200, $"Both struck in {both} of 240 steps: {fight.Figures.Where()}");
    });

    [Fact]
    public void One_that_has_lost_sight_of_its_target_comes_as_fast_as_before() => Bed.Run([], bed =>
    {
        Fight fight = new(bed, new(0, 0, 0), new Vector3(0, 0, -6));
        for (int step = 0; step < 30; step++) fight.Step();
        fight.Noticed = false;
        for (int step = 0; step < 90; step++) fight.Step();
        Assert.True(Figures.Planar(fight.Figures.All[1].Feet) < 1.7f, fight.Figures.Where());
    });

    [Fact]
    public void In_the_open_nobody_steps_aside() => Bed.Run([], bed =>
    {
        Fight fight = new(bed, new(0, 0, 0), [new Vector3(0, 0, -4)]);
        for (int step = 0; step < 300; step++) fight.Step();
        Assert.True(MathF.Abs(fight.Figures.All[1].Feet.X) < .05f, fight.Figures.Where());
    });

    [Fact]
    public void A_fight_in_a_doorway_goes_on_as_it_was_when_the_origin_moves() => Bed.Run(Doorway(1.6f), bed =>
    {
        Fight fight = new(bed, new(0, 0, 1.6f), new Vector3(-.6f, 0, -3), new Vector3(.6f, 0, -3));
        for (int step = 0; step < 600; step++) fight.Step();
        Vector3[] stood = [.. fight.Figures.All.Select(figure => figure.Feet)];
        Vector3 by = new(16, 0, 0);
        fight.MoveOrigin(by);
        int both = 0;
        for (int step = 0; step < 120; step++) if (fight.Step() == 2) both++;
        Assert.True(both > 100, $"Both struck in {both} of 120 steps: {fight.Figures.Where()}");
        for (int i = 0; i < stood.Length; i++) Assert.True(Figures.Planar(fight.Figures.All[i].Feet - by - stood[i]) < .15f, fight.Figures.Where());
    });

    [Fact]
    public void A_fight_in_a_doorway_allocates_nothing() => Bed.Run(Doorway(1.6f), bed =>
    {
        Fight fight = new(bed, new(0, 0, 1.6f), [.. Enumerable.Range(0, 6).Select(i => new Vector3(-.6f + i % 2 * 1.2f, 0, -3 - i / 2))]);
        for (int step = 0; step < 300; step++) fight.Step();
        int none = 0;
        for (int step = 0; step < 120; step++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            fight.Step();
            if (GC.GetAllocatedBytesForCurrentThread() == before) none++;
        }
        Assert.True(none > 110, $"Only {none} of 120 steps allocated nothing.");
    });

    private sealed class Fight
    {
        private readonly Bed bed;
        private readonly WalkGrid grid;
        private readonly WalkCrowd crowd;
        private readonly Wayfinder ways;
        private readonly Barriers barriers;
        private readonly Pursuit pursuit;
        private readonly PursuitMemory[] memories;
        private readonly ulong[] grids = [1];
        private ulong step;

        internal Fight(Bed bed, Vector3 player, params Vector3[] feet)
        {
            this.bed = bed;
            Figures = new([new Figure(Player, player, Rat), .. feet.Select((at, index) => new Figure(100 + (ulong)index, at, Rat))]);
            memories = new PursuitMemory[Figures.All.Length];
            grid = bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), .5, []);
            crowd = new(bed.Engine.Crowd, bed.Session, Figures, new());
            ways = new(new WalkGround(barriers = new Barriers(bed.Engine.Spatial, bed.Session, null)), new WalkRules { Crowd = crowd });
            MeleeCircle circle = new(new(4, .1f, .3f, 2f, .3f, 2f), (target, at, radius) => ways.Reaches(target.Feet, at, new(radius, Rat.Height), grids));
            pursuit = new(ways, circle);
        }

        internal Figures Figures { get; }
        internal bool Noticed { get; set; } = true;

        /// <summary>One step of everyone, and how many of them could strike in it.</summary>
        internal int Step()
        {
            step++;
            grid.Update();
            Figure player = Figures.All[0];
            int strike = 0;
            for (int i = 1; i < Figures.All.Length; i++)
            {
                Figure figure = Figures.All[i];
                float off = Figures.Planar(player.Feet - figure.Feet) - Rat.Radius;
                Vector3 high = Vector3.UnitY * (Rat.Height * .9f);
                bool sees = !barriers.Stops(Reaching.Blow, figure.Feet + high, player.Feet + high);
                Quarry quarry = new(Player, player.Feet, Rat.Radius, Noticed: Noticed, InSight: sees, Distance: off);
                PursuitStep next = pursuit.Step(figure.Walker, ref memories[i], quarry, new(PursuitMove.Chase, Reach - Rat.Radius) { TakesTurn = true, Search = new(3f, 1f) }, new(Speed * Seconds, Seconds, grids, 8192, step));
                if (next.StrikeDue) strike++;
                figure.Place(next.Walk);
            }
            crowd.Step(Seconds);
            return strike;
        }

        internal void MoveOrigin(Vector3 by)
        {
            bed.MoveOrigin(by);
            foreach (Figure figure in Figures.All) figure.MoveOrigin(by);
            for (int i = 0; i < memories.Length; i++) memories[i] = memories[i].MoveOrigin(by);
            grid.MoveOrigin(by);
            ways.MoveOrigin(by);
            pursuit.MoveOrigin(by);
        }
    }
}
