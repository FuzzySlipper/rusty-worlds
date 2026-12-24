using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Walkers on a grid keep their bodies apart: a pack chasing one point closes in around it without jostling back and
/// forth, and queues through a doorway only one fits through at a time rather than stalling in it. Each case runs with
/// the walkers put where they are told and with them pushed there as bodies.
/// </summary>
public sealed class SeparationTests
{
    /// <summary>How near the goal a walker stops to strike, as a foe does within its reach.</summary>
    private const float Reach = 1.5f;
    private const float Seconds = 1f / 60, DoorHalfWidth = .7f;

    /// <summary>How far bodies may overlap: hardly at all when put in place, and about as far as one slides to a stop when pushed.</summary>
    private static float Overlap(bool pushed) => pushed ? .11f : .05f;

    // A body reaches further than the capsule its grid was derived for, as an authored one does.
    private static readonly BodySize Wide = new(.4f, 1.8f);

    private static readonly Solid[] WallWithAGap = [new(new(-12, 0, -.2f), new(-DoorHalfWidth, 3, .2f)), new(new(DoorHalfWidth, 0, -.2f), new(12, 3, .2f))];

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

    [Fact]
    public void Walkers_whose_game_keeps_no_one_apart_overlap() => Bed.Run([], bed =>
    {
        Pack pack = new(bed, pushed: false, apart: false);
        for (int step = 0; step < 300; step++) pack.Step(new(0, 0, -6));
        Assert.True(pack.Figures.Closest() < -.4f, pack.Figures.Where());
    });

    /// <summary>Six walkers knotted together at z 6, each within the others' bodies.</summary>
    private sealed class Pack
    {
        private readonly Bed bed;
        private readonly bool pushed;
        private readonly WalkGrid grid;
        private ulong step;

        internal Pack(Bed bed, bool pushed, IDoors? doors = null, bool apart = true, float startX = 0)
        {
            (this.bed, this.pushed) = (bed, pushed);
            Figures = new([.. Enumerable.Range(0, 6).Select(index => new Figure(100 + (ulong)index, new(startX - .3f + index % 3 * .3f, 0, 6 + index / 3 * .3f), Wide))]);
            ShutDoors? shut = doors is null ? null : new(doors);
            grid = bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), .5, shut is null ? [] : [shut]);
            Way = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { KeepApart = apart ? new BodiesApart(Figures, new()) : null });
        }

        internal Figures Figures { get; }
        internal Wayfinder Way { get; }

        internal void Step(Vector3 goal)
        {
            step++;
            grid.Update();
            foreach (Figure figure in Figures.All)
            {
                WalkStep next = Figures.Planar(figure.Feet - goal) <= Reach
                    ? new(WalkKind.Stay, figure.Feet, figure.Yaw, NavigationPathOutcome.Reached, null)
                    : Way.Step(figure.Walker, new WalkRequest(goal, Bed.Speed * Seconds, Seconds, [1], 4096, step));
                if (pushed) figure.Push(bed, next, Seconds);
                else figure.Place(next);
            }
        }
    }
}
