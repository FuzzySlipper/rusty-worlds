using System.Numerics;
using System.Text;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Walkers on a grid keep their bodies apart: a pack chasing one point closes in around it without jostling back and
/// forth, and queues through a doorway only one fits through at a time rather than stalling in it. Each case runs with
/// the walkers put where they are told and with them pushed there as bodies.
/// </summary>
public sealed class SeparationTests(ITestOutputHelper output)
{
    /// <summary>How near the goal a walker stops to strike, as a foe does within its reach.</summary>
    private const float Reach = 1.5f;
    private const float Seconds = 1f / 60, DoorHalfWidth = .7f;

    /// <summary>How far bodies may overlap: hardly at all when put in place, and about as far as one slides to a stop when pushed.</summary>
    private static float Overlap(bool pushed) => pushed ? .11f : .05f;

    // A body reaches further than the capsule its grid was derived for, as an authored one does.
    private static readonly BodySize Wide = new(.4f, 1.8f);

    private static readonly Solid[] WallWithAGap = [new(new(-12, 0, -.2f), new(-DoorHalfWidth, 3, .2f)), new(new(DoorHalfWidth, 0, -.2f), new(12, 3, .2f))];

    // A bent passage 1.6 m wide, with a room at each end.
    private static readonly Solid[] BentPassage = [new(new(-12, 0, -.2f), new(-.8f, 3, 2)), new(new(.8f, 0, -4), new(12, 3, 2)), new(new(-12, 0, -4.2f), new(-5, 3, -.2f)), new(new(-3.4f, 0, -6), new(12, 3, -1.8f))];

    private static readonly Solid[] InsideCorner = [new(new(-.4f, 0, -.4f), new(0, 3, 10)), new(new(-.4f, 0, -.4f), new(10, 3, 0))];

    // A passage 70 cm wide and 2 m long: the body its grid was derived for fits it, and a wide one doesn't.
    private static readonly Solid[] NarrowPassage = [new(new(-12, 0, -1), new(-.35f, 3, 1)), new(new(.35f, 0, -1), new(12, 3, 1))];

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1.3f)]
    [InlineData(false, 3)]
    [InlineData(true, 0)]
    [InlineData(true, 1.3f)]
    [InlineData(true, 3)]
    public void A_pack_chasing_one_point_closes_in_around_it_each_body_clear_of_the_others_without_jostling(bool pushed, float startX) => Bed.Run([], bed =>
    {
        Vector3 goal = new(0, 0, -6);
        Pack pack = new(bed, pushed, startX: startX);
        Vector3[] last = [.. pack.Figures.All.Select(figure => figure.Feet)];
        Vector3?[] going = new Vector3?[last.Length];
        int[] reversals = new int[last.Length];
        float closest = float.MaxValue, lastSecond = 0;
        for (int step = 0; step < 600; step++)
        {
            pack.Step(goal);
            for (int index = 0; index < last.Length; index++)
            {
                Vector3 at = pack.Figures.All[index].Feet, moved = (at - last[index]) with { Y = 0 };
                last[index] = at;
                if (step >= 540) lastSecond = MathF.Max(lastSecond, moved.Length());
                if (moved.Length() < .002f) continue;
                // Past the first second, in which the pack eases out of the knot it started in, a walker that turns
                // back on the way it was going is jostling.
                if (step > 60 && going[index] is { } before && Vector3.Dot(Vector3.Normalize(moved), before) < 0f) reversals[index]++;
                going[index] = Vector3.Normalize(moved);
            }
            if (step > 60) closest = MathF.Min(closest, pack.Figures.Closest());
        }
        Assert.All(pack.Figures.All, figure => Assert.True(Figures.Planar(figure.Feet - goal) <= Reach + 2 * Wide.Radius + .1f, $"One stopped outside the ring about the goal: {pack.Figures.Where()}"));
        Assert.True(closest >= -Overlap(pushed), $"Two bodies came {-closest:0.###} m into each other.");
        // One that is pushed slides past where it is told to stop, so it takes a few steps to settle.
        Assert.True(reversals.Max() <= (pushed ? 12 : 3), $"A walker turned back on its way: [{string.Join(", ", reversals)}]; the last stand at {pack.Figures.Where()}.");
        Assert.True(lastSecond < .002f, $"Someone still moved {lastSecond} m a step in the last second: {pack.Figures.Where()}.");
    });

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1.3f)]
    [InlineData(false, 4.5f)]
    [InlineData(true, 0)]
    [InlineData(true, 1.3f)]
    [InlineData(true, 4.5f)]
    public void A_pack_queues_through_a_doorway_one_body_wide_and_every_walker_comes_through(bool pushed, float startX) => Bed.Run(WallWithAGap, bed =>
    {
        Pack pack = new(bed, pushed, startX: startX);
        float closest = float.MaxValue;
        for (int step = 0; step < 900 && pack.Figures.All.Any(figure => figure.Feet.Z > -1); step++)
        {
            float[] before = [.. pack.Figures.All.Select(figure => figure.Feet.Z)];
            pack.Step(new(0, 0, -8));
            for (int index = 0; index < before.Length; index++)
                if (before[index] > 0 && pack.Figures.All[index].Feet is { Z: <= 0 } crossed)
                    Assert.True(MathF.Abs(crossed.X) < DoorHalfWidth, $"One crossed the wall at {crossed}, not in the doorway.");
            if (step > 60) closest = MathF.Min(closest, pack.Figures.Closest());
        }
        Assert.All(pack.Figures.All, figure => Assert.True(figure.Feet.Z <= -1, $"Not everyone came through: {pack.Figures.Where()}"));
        Assert.True(closest >= -Overlap(pushed), $"Two bodies came {-closest:0.###} m into each other.");
    });

    // A route goes through the middles of its cells, and on wide ones a middle by the doorway is as good as in the wall.
    [Theory]
    [InlineData(.25, 6, false, 330)]
    [InlineData(.25, 6, true, 330)]
    [InlineData(.25, 20, false, 600)]
    [InlineData(.25, 20, true, 800)]
    [InlineData(.5, 6, false, 330)]
    [InlineData(.5, 6, true, 330)]
    [InlineData(.5, 20, false, 600)]
    [InlineData(.5, 20, true, 800)]
    [InlineData(.8, 6, false, 330)]
    [InlineData(.8, 6, true, 330)]
    [InlineData(.8, 20, false, 600)]
    [InlineData(.8, 20, true, 800)]
    public void A_crowd_keeps_its_bodies_out_of_the_walls_and_still_comes_through_a_doorway(double cell, int count, bool wide, int within) => Bed.Run(WallWithAGap, bed =>
    {
        Pack pack = new(bed, pushed: false, cell: cell, count: count, body: wide ? Wide : Bed.Person, walls: WallWithAGap);
        int through = pack.Through(within);
        Assert.True(through <= within, $"Not everyone came through in {within} steps: {pack.Figures.Where()}");
        Assert.True(pack.Crowded > 0, "No one stepped in a crowd.");
        Assert.True(pack.Deeper <= .001f, $"A step in a crowd went {pack.Deeper * 100:0.0} cm further into a wall than its walker stood.");
    });

    [Theory]
    [InlineData(.25, 6, false)]
    [InlineData(.25, 6, true)]
    [InlineData(.25, 20, false)]
    [InlineData(.25, 20, true)]
    [InlineData(.5, 6, false)]
    [InlineData(.5, 6, true)]
    [InlineData(.5, 20, false)]
    [InlineData(.5, 20, true)]
    [InlineData(.8, 6, false)]
    [InlineData(.8, 6, true)]
    [InlineData(.8, 20, false)]
    [InlineData(.8, 20, true)]
    public void A_crowd_keeps_its_bodies_out_of_the_walls_around_a_bend(double cell, int count, bool wide) => Bed.Run(BentPassage, bed =>
    {
        Pack pack = new(bed, pushed: false, cell: cell, count: count, body: wide ? Wide : Bed.Person, walls: BentPassage);
        int through = pack.Through(900, new(-9, 0, -8), past: -4.2f);
        Assert.True(through <= 900, $"Not everyone came around it: {pack.Figures.Where()}");
        Assert.True(pack.Deeper <= .001f, $"A step in a crowd went {pack.Deeper * 100:0.0} cm further into a wall than its walker stood.");
    });

    // Two walls that meet leave a body room beside both. On cells of 0.5 m the one in the corner is closed, so no walker
    // starts there.
    [Theory]
    [InlineData(.25, .41f, .38f)]
    [InlineData(.25, .41f, .2f)]
    [InlineData(.25, 1.6f, .2f)]
    [InlineData(.5, 1.6f, .38f)]
    [InlineData(.5, 1.6f, .2f)]
    [InlineData(.8, .41f, .38f)]
    [InlineData(.8, .41f, .2f)]
    [InlineData(.8, 1.6f, .2f)]
    public void One_pressed_into_an_inside_corner_stays_out_of_both_walls(double cell, float start, float goal) => Bed.Run(InsideCorner, bed =>
    {
        Pack pack = new(bed, pushed: false, cell: cell, count: 2, walls: InsideCorner) { StopsWithin = 0f };
        pack.Figures.All[0].Feet = new(start, 0, start);
        pack.Figures.All[1].Feet = new(start + .59f, 0, start + .59f);
        for (int step = 0; step < 300; step++) pack.Step(new(goal, 0, goal));
        Assert.True(pack.Crowded > 0, "No one stepped in a crowd.");
        Assert.True(pack.Deeper <= .001f, $"A step in a crowd went {pack.Deeper * 100:0.0} cm further into a wall than its walker stood.");
    });

    [Theory]
    [InlineData(6)]
    [InlineData(20)]
    public void A_pack_of_wide_bodies_that_walk_in_their_grids_capsule_comes_through_a_passage_narrower_than_they_are(int count) => Bed.Run(NarrowPassage, bed =>
    {
        Pack pack = new(bed, pushed: false, cell: .25, count: count, body: Wide with { WalksIn = Bed.Person.Radius }, walls: NarrowPassage);
        int through = pack.Through(800);
        Assert.True(through <= 800, $"Not everyone came through: {pack.Figures.Where()}");
        Assert.True(pack.Deeper <= .001f, $"A step in a crowd took a capsule {pack.Deeper * 100:0.0} cm further into a wall than it stood.");
    });

    [Fact]
    public void In_a_crowd_a_body_that_walks_in_all_its_width_does_not_squeeze_into_a_passage_too_narrow_for_it() => Bed.Run(NarrowPassage, bed =>
    {
        Pack pack = new(bed, pushed: false, cell: .25, walls: NarrowPassage);
        for (int step = 0; step < 600; step++) pack.Step(new(0, 0, -8));
        Assert.True(pack.Crowded > 0, "No one stepped in a crowd.");
        Assert.True(pack.Deeper <= .001f, $"A step in a crowd went {pack.Deeper * 100:0.0} cm further into a wall than its walker stood.");
    });

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1.3f)]
    [InlineData(true, 0)]
    [InlineData(true, 1.3f)]
    public void A_pack_waits_at_a_shut_door_out_of_its_cells_and_comes_through_once_it_opens(bool pushed, float startX) => Bed.Run(WallWithAGap, bed =>
    {
        TestDoors doors = new(new Door(7, new(-DoorHalfWidth, 0, -.1f), new(DoorHalfWidth, 2.5f, .1f), Shut: true));
        Pack pack = new(bed, pushed, doors, startX: startX);
        Vector3 goal = new(0, 0, -8);
        for (int step = 0; step < 420; step++)
        {
            pack.Step(goal);
            Assert.All(pack.Figures.All, figure => Assert.True(pack.Way.Ground.Admits(1, figure.Feet), $"{figure.Id} stands in a cell the shut door refuses at step {step}: {pack.Figures.Where()}"));
        }
        Assert.All(pack.Figures.All, figure => Assert.InRange(figure.Feet.Z, .1f, 3.5f));
        Assert.True(pack.Figures.Closest() >= -Overlap(pushed), pack.Figures.Where());

        doors.Set(7, shut: false);
        for (int step = 0; step < 900 && pack.Figures.All.Any(figure => figure.Feet.Z > -1); step++) pack.Step(goal);
        Assert.All(pack.Figures.All, figure => Assert.True(figure.Feet.Z <= -1, $"Not everyone came through once it opened: {pack.Figures.Where()}"));
    });

    /// <summary>Those who have come to rest round someone stay so when the world's origin moves, and don't begin to push again.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pack_at_rest_doesnt_stir_when_the_origin_moves(bool pushed) => Bed.Run([], bed =>
    {
        Vector3 goal = new(0, 0, -6);
        Pack pack = new(bed, pushed, count: 9);
        for (int step = 0; step < 900; step++) pack.Step(goal);
        float before = Moves(60);
        Vector3 by = new(-64, 0, 32);
        pack.MoveOrigin(by);
        goal += by;
        float after = Moves(60);
        Assert.True(before < .002f && after < .002f, $"In a second one went {before:0.0000} m a step at most, and {after:0.0000} m once the origin had moved: {pack.Figures.Where()}.");

        float Moves(int steps)
        {
            float most = 0;
            for (int i = 0; i < steps; i++)
            {
                Vector3[] stood = [.. pack.Figures.All.Select(figure => figure.Feet)];
                pack.Step(goal);
                most = MathF.Max(most, pack.Figures.All.Zip(stood).Max(pair => Figures.Planar(pair.First.Feet - pair.Second)));
            }
            return most;
        }
    });

    [Fact]
    public void In_a_crowd_of_20_bodies_stay_within_5_cm_overlap_across_doorway_bend_wall_and_narrow_passage()
    {
        StringBuilder failures = new();
        float worstOverlap = 0f;
        int over5 = 0;
        (string Name, Solid[] Walls, Vector3 Goal)[] cases =
        [
            ("gap", WallWithAGap, new(0, 0, -8)),
            ("bend", BentPassage, new(-9, 0, -8)),
            ("by the wall", WallWithAGap, new(6, 0, .55f)),
            ("slot", NarrowPassage, new(0, 0, -8)),
        ];
        foreach (double cell in new[] { .25, .5, .8 })
            foreach ((string name, Solid[] walls, Vector3 goal) in cases)
                foreach (bool wide in new[] { false, true })
                    Bed.Run(walls, bed =>
                    {
                        BodySize body = wide ? Wide : Bed.Person;
                        Figures crowd = new([.. Enumerable.Range(0, 20).Select(i => new Figure(100 + (ulong)i, new(i % 5 * .7f - 1.4f, 0, 6 + i / 5 * .7f), body))]);
                        bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), cell);
                        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { KeepApart = new BodiesApart(crowd, new()) });
                        float closest = float.MaxValue;
                        for (ulong step = 1; step <= 900; step++)
                        {
                            if (step > 60) closest = MathF.Min(closest, crowd.Closest());
                            foreach (Figure figure in crowd.All)
                                figure.Place(ways.Step(figure.Walker, new WalkRequest(goal, Bed.Speed * Seconds, Seconds, [1], 4096, step)));
                        }
                        float overlap = MathF.Max(0f, -closest);
                        worstOverlap = MathF.Max(worstOverlap, overlap);
                        output.WriteLine($"cell {cell,-4} {name,-11} 20 {(wide ? "wide" : "same")}: max overlap {overlap * 100:0.0} cm");
                        if (overlap > .05f)
                        {
                            over5++;
                            failures.AppendLine($"cell {cell} {name} {(wide ? "wide" : "same")}: {overlap * 100:0.0} cm");
                        }
                    });
        output.WriteLine($"summary: worst {worstOverlap * 100:0.0} cm, over 5 cm: {over5}/24");
        Assert.True(over5 == 0, $"{over5}/24 cases exceeded 5 cm overlap (worst {worstOverlap * 100:0.0} cm):\n{failures}");
    }

    [Fact]
    public void Walkers_whose_game_keeps_no_one_apart_overlap() => Bed.Run([], bed =>
    {
        Pack pack = new(bed, pushed: false, apart: false);
        for (int step = 0; step < 300; step++) pack.Step(new(0, 0, -6));
        Assert.True(pack.Figures.Closest() < -.4f, pack.Figures.Where());
    });

    /// <summary>A pack knotted together at z 6 and behind it, each within the others' bodies: six, unless told.</summary>
    private sealed class Pack
    {
        private static readonly BodiesApartTuning Apart = new();
        private readonly Bed bed;
        private readonly bool pushed;
        private readonly WalkGrid grid;
        private readonly Solid[] walls;
        private ulong step;

        internal Pack(Bed bed, bool pushed, IDoors? doors = null, bool apart = true, float startX = 0, double cell = .5, int count = 6, BodySize? body = null, Solid[]? walls = null)
        {
            (this.bed, this.pushed) = (bed, pushed);
            this.walls = walls ?? [];
            Figures = new([.. Enumerable.Range(0, count).Select(index => new Figure(100 + (ulong)index, new(startX - .3f + index % 3 * .3f, 0, 6 + index / 3 * .3f), body ?? Wide))]);
            ShutDoors? shut = doors is null ? null : new(doors);
            grid = bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), cell, shut is null ? [] : [shut]);
            Way = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { KeepApart = apart ? new BodiesApart(Figures, Apart) : null });
        }

        internal Figures Figures { get; }
        internal Wayfinder Way { get; }

        /// <summary>How near its goal a walker stays where it is, in metres.</summary>
        internal float StopsWithin { get; init; } = Reach;

        /// <summary>How many steps were taken with another body near enough to matter.</summary>
        internal int Crowded { get; private set; }

        /// <summary>How much further into a wall than its walker stood such a step took the capsule it walks in at most, in metres.</summary>
        internal float Deeper { get; private set; }

        /// <summary>Walks everyone to a goal, and says after how many steps the last was past the walls.</summary>
        internal int Through(int within, Vector3? goal = null, float past = -1)
        {
            for (int taken = 1; taken <= within; taken++)
            {
                Step(goal ?? new(0, 0, -8));
                if (Figures.All.All(figure => figure.Feet.Z < past)) return taken;
            }
            return within + 1;
        }

        internal void MoveOrigin(Vector3 by)
        {
            bed.MoveOrigin(by);
            foreach (Figure figure in Figures.All) figure.MoveOrigin(by);
            grid.MoveOrigin(by);
            Way.MoveOrigin(by);
        }

        internal void Step(Vector3 goal)
        {
            step++;
            grid.Update();
            foreach (Figure figure in Figures.All)
            {
                WalkStep next = Figures.Planar(figure.Feet - goal) <= StopsWithin
                    ? new(WalkKind.Stay, figure.Feet, figure.Yaw, NavigationPathOutcome.Reached, null)
                    : Way.Step(figure.Walker, new WalkRequest(goal, Bed.Speed * Seconds, Seconds, [1], 4096, step));
                float stood = InWall(figure.Body, figure.Feet), ends = InWall(figure.Body, next.Feet);
                if (Figures.All.Any(other => other != figure && Figures.Planar(other.Feet - figure.Feet) < other.Body.Radius + figure.Body.Radius + Apart.Gap + Apart.Near - .01f))
                {
                    Crowded++;
                    Deeper = MathF.Max(Deeper, ends - stood);
                }
                if (pushed) figure.Push(bed, next, Seconds);
                else figure.Place(next);
            }
        }

        private float InWall(BodySize body, Vector3 at) => walls.Length == 0 ? 0f : MathF.Max(0f, walls.Max(wall =>
            (body.WalksIn ?? body.Radius) - Figures.Planar(at - Vector3.Clamp(at, wall.Min, wall.Max))));
    }
}
