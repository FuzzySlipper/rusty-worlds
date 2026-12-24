using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// No body stands in a shut door, though the grid leaves open cells nearer its leaf than a body fits: come up to it alone
/// or in a crowd, sent to a point beside it, or closing in on and circling someone who has their back to it.
/// </summary>
public sealed class ShutDoorTests
{
    private const float Seconds = 1f / 60, Stride = Bed.Speed * Seconds, HalfWidth = .7f, HalfThick = .05f;
    // A pushed body is held off by the leaf itself, and by the Engine's own tolerance.
    private const float Touching = .005f;
    private static readonly Vector3 Min = new(-8, -2, -8), Max = new(8, 4, 8);

    // A wall across the floor at z 0 with a doorway 1.4 m wide.
    private static readonly Solid[] Wall = [new(new(-20, 0, -.2f), new(-HalfWidth, 3, .2f)), new(new(HalfWidth, 0, -.2f), new(20, 3, .2f))];

    // A body that reaches further than the capsule its grid was derived for, as an authored one does.
    private static readonly BodySize Wide = new(.4f, 1.8f);

    private static Door Leaf(float z, bool shut = true) => new(7, new(-HalfWidth, 0, z - HalfThick), new(HalfWidth, 2.5f, z + HalfThick), shut);

    [Theory]
    [InlineData(.25, 0, false)]
    [InlineData(.25, .1f, false)]
    [InlineData(.5, 0, false)]
    [InlineData(.5, .1f, false)]
    [InlineData(.25, .1f, true)]
    [InlineData(.5, 0, true)]
    public void A_crowd_come_up_to_a_shut_door_stands_clear_of_it(double cell, float z, bool pushed) => Bed.Run(Wall, bed =>
    {
        Door leaf = Leaf(z);
        ShutDoors shut = new(new TestDoors(leaf));
        bed.Grid(1, Min, Max, cell, shut);
        Figures crowd = new([.. Enumerable.Range(0, 6).Select(i => new Figure((ulong)i + 1, new(i % 3 - 1, 0, 4 + i / 3), i == 1 ? Wide : Bed.Person))]);
        Wayfinder ways = new(new WalkGround(bed.Engine.Spatial, bed.Session, shut), new WalkRules { KeepApart = new BodiesApart(crowd, new()), Backoff = new(8, 64) });
        for (ulong step = 1; step <= 600; step++)
            foreach (Figure figure in crowd.All)
            {
                Go(bed, figure, ways.Step(figure.Walker, To(new(0, 0, -5), step)), pushed, leaf);
                AssertClear(figure, leaf, step, pushed);
            }
        Assert.True(crowd.All.Min(figure => Room(figure.Feet, figure.Body, leaf)) < (float)cell, $"None came up to the door: {crowd.Where()}");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_sent_to_a_point_right_beside_a_shut_door_stops_as_near_as_its_body_fits(bool wide) => Bed.Run(Wall, bed =>
    {
        foreach (double cell in new[] { .25, .5 })
            for (float beside = .1f; beside < .7f; beside += .06f)
            {
                Door leaf = Leaf(.1f);
                ShutDoors shut = new(new TestDoors(leaf));
                bed.Grid(1, Min, Max, cell, shut);
                Wayfinder ways = new(new WalkGround(bed.Engine.Spatial, bed.Session, shut), new WalkRules { Backoff = new(8, 64) });
                Figure figure = new(1, new(.3f, 0, 4), wide ? Wide : Bed.Person);
                Vector3 goal = new(.1f, 0, leaf.Max.Z + beside);
                if (!ways.Ground.Admits(1, goal)) continue;
                WalkStep next = default;
                for (ulong step = 1; step <= 200; step++)
                {
                    next = ways.Step(figure.Walker, To(goal, step));
                    figure.Place(next);
                    AssertClear(figure, leaf, step);
                }
                Assert.Equal(WalkKind.Stay, next.Kind);
                Assert.True(Figures.Planar(figure.Feet - goal) <= MathF.Max(0, figure.Body.Radius - beside) + (float)cell, $"Sent to {goal}, it stopped at {figure.Feet}.");
            }
    });

    [Theory]
    [InlineData(PursuitMove.Chase, false)]
    [InlineData(PursuitMove.Chase, true)]
    [InlineData(PursuitMove.Strafe, false)]
    public void Someone_with_their_back_to_a_shut_door_is_reached_by_attackers_who_keep_out_of_it(PursuitMove move, bool turns) => Bed.Run(Wall, bed =>
    {
        foreach (double cell in new[] { .25, .5 })
            for (float back = .31f; back < .8f; back += .08f)
            {
                Door leaf = Leaf(.1f);
                ShutDoors shut = new(new TestDoors(leaf));
                bed.Grid(1, Min, Max, cell, shut);
                Vector3 target = new(0, 0, leaf.Max.Z + back);
                // On wide cells one right against the door stands in the door's own cell, where no route ends.
                if (!new WalkGround(bed.Engine.Spatial, bed.Session, shut).Admits(1, target)) continue;
                Figures pack = new([.. Enumerable.Range(0, turns ? 4 : 1).Select(i => new Figure((ulong)i + 1, new(i - 1.5f, 0, 5), Bed.Person))]);
                Wayfinder ways = new(new WalkGround(bed.Engine.Spatial, bed.Session, shut), new WalkRules { KeepApart = new BodiesApart(pack, new()), Backoff = new(8, 64) });
                ulong[] grids = [1];
                Pursuit pursuit = new(ways, turns ? new MeleeCircle(new(Slots: 3, Gap: .1f, WaitMargin: .6f, Approach: 2, KeepPace: .75f, PatienceSeconds: 4),
                    (quarry, place, radius) => ways.Reaches(quarry.Feet, place, new(radius, Bed.Person.Height), grids)) : null);
                PursuitMemory[] memories = new PursuitMemory[pack.Count];
                int[] struck = new int[pack.Count];
                for (ulong step = 1; step <= 400; step++)
                    for (int i = 0; i < pack.Count; i++)
                    {
                        Figure figure = pack.All[i];
                        float distance = Figures.Planar(figure.Feet - target);
                        PursuitMove now = distance <= 1 ? move : PursuitMove.Chase;
                        PursuitStep next = pursuit.Step(figure.Walker, ref memories[i], new Quarry(100, target, .3f, Noticed: true, InSight: true, distance),
                            new PursuitOrder(now, 1.2f) { TakesTurn = turns, Aside = .5f, Side = step % 200 < 100 ? 1 : -1 }, new Gait(Stride, Seconds, grids, 4096, step));
                        if (next.StrikeDue) struck[i]++;
                        // One in reach strikes; to circle, it comes nearer than that.
                        if (move == PursuitMove.Strafe && now == PursuitMove.Chase && next.StrikeDue)
                            next = next with { Walk = ways.Step(figure.Walker, To(target, step)) };
                        figure.Place(next.Walk);
                        AssertClear(figure, leaf, step);
                    }
                Assert.True(struck.Count(strikes => strikes > 30) >= (turns ? 2 : 1), $"Backed {back} from the door on cells of {cell}, they struck {string.Join(", ", struck)}: {pack.Where()}");
            }
    });

    [Theory]
    [InlineData(.25)]
    [InlineData(.5)]
    public void One_a_door_did_shut_on_gets_clear_of_it_a_stride_at_a_time(double cell) => Bed.Run(Wall, bed =>
    {
        Door leaf = Leaf(0);
        ShutDoors shut = new(new TestDoors(leaf));
        WalkGrid grid = bed.Grid(1, Min, Max, cell, shut);
        WalkGround ground = new(bed.Engine.Spatial, bed.Session, shut);
        Wayfinder ways = new(ground, new WalkRules { WayOut = new NearestOut(ground, [grid], new(4, 1.5f)) });
        Figure figure = new(1, new(.1f, 0, .1f), Bed.Person);
        for (ulong step = 1; step <= 60; step++)
        {
            Vector3 before = figure.Feet;
            float room = Room(before, figure.Body, leaf);
            figure.Place(ways.Step(figure.Walker, To(new(0, 0, -5), step)));
            // The Engine rounds a route's next point to a millimetre.
            Assert.True(figure.Feet.Z > 0 && Figures.Planar(figure.Feet - before) <= Stride + .001f, $"It went from {before} to {figure.Feet}.");
            Assert.True(Room(figure.Feet, figure.Body, leaf) >= MathF.Min(0, room) - .001f, $"It went back into the door at {figure.Feet}.");
        }
        AssertClear(figure, leaf, 60);
    });

    private static WalkRequest To(Vector3 goal, ulong step) => new(goal, Stride, Seconds, [1], 4096, step);

    private static void Go(Bed bed, Figure figure, WalkStep step, bool pushed, Door leaf)
    {
        if (!pushed) figure.Place(step);
        else figure.Push(bed, step, Seconds, new[] { new CharacterObstacle(leaf.Key, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), leaf.Min, leaf.Max, true, Vector3.Zero, Vector3.Zero) });
    }

    // Pushed, every body is the capsule the Engine moves, however far it reaches.
    private static void AssertClear(Figure figure, Door leaf, ulong step, bool pushed = false)
    {
        float room = Room(figure.Feet, pushed ? Bed.Person : figure.Body, leaf);
        Assert.True(room >= -Touching, $"{figure.Id} stands {-room:0.000} m into the shut door at {figure.Feet}, at step {step}.");
    }

    /// <summary>How far a body stands from a door's leaf: negative when it stands in it.</summary>
    private static float Room(Vector3 feet, BodySize body, Door leaf) => Figures.Planar(feet - Vector3.Clamp(feet, leaf.Min, leaf.Max)) - body.Radius;
}
