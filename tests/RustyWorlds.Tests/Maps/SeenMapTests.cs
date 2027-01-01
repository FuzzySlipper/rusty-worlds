using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Maps;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Maps;

public sealed class SeenMapTests
{
    private const ulong Gate = 7;
    private static readonly SeenRules Rules = new() { Fine = .5f, Far = 12, Looks = 60, Enough = 1200 };

    /// <summary>A room from -4 to 4 with a gateway in the north and another room behind it. The walls are thin.</summary>
    private static readonly Solid[] Rooms =
    [
        new(new(-4, 0, 4), new(4, 3, 4.2f)), new(new(-4.2f, 0, -9), new(-4, 3, 4)), new(new(4, 0, -9), new(4.2f, 3, 4)),
        new(new(-4, 0, -4.2f), new(-.7f, 3, -4)), new(new(.7f, 0, -4.2f), new(4, 3, -4)), new(new(-4, 0, -9.2f), new(4, 3, -9)),
        new(new(-4.2f, 3, -9.2f), new(4.2f, 3.2f, 4.2f)),
    ];

    [Fact]
    public void It_draws_only_what_they_have_looked_at() => Play((bed, barriers, gate) =>
    {
        SeenMap map = new(Rules);
        Stare(map, barriers, new(0, 0, 0), 0);
        Assert.Equal(SeenMap.Open, map.At(new(0, 0, -2.2f)));
        Assert.Equal(SeenMap.Solid, map.At(new(-2, 0, -4.1f)));
        // Behind their back, and behind the shut gate, is nothing yet.
        Assert.Equal(SeenMap.Unseen, map.At(new(0, 0, 2)));
        Assert.Equal(SeenMap.Unseen, map.At(new(0, 0, 4.1f)));
        Assert.Equal(SeenMap.Unseen, map.At(new(0, 0, -6)));
        Stare(map, barriers, new(0, 0, 0), MathF.PI);
        Assert.Equal(SeenMap.Open, map.At(new(0, 0, 2)));
        Assert.Equal(SeenMap.Solid, map.At(new(0, 0, 4.1f)));
        // The ceiling is on no map.
        Assert.All(map.Read(), tile => Assert.Equal(0, tile.At.Storey));
    });

    [Fact]
    public void A_door_that_opens_lets_them_see_on_and_is_no_wall_any_more() => Play((bed, barriers, gate) =>
    {
        SeenMap map = new(Rules);
        Stare(map, barriers, default, 0);
        Assert.Equal(SeenMap.Solid, map.At(new(.25f, 0, -4.1f)));
        gate.Set(Gate, shut: false);
        Stare(map, barriers, default, 0);
        Assert.Equal(SeenMap.Open, map.At(new(.25f, 0, -4.1f)));
        Assert.Equal(SeenMap.Open, map.At(new(0, 0, -6)));
        // The walls beside it stay, although one sees past them through the gateway.
        Assert.Equal(SeenMap.Solid, map.At(new(-2, 0, -4.1f)));
    });

    /// <summary>Someone who looks up doesn't have what stands low before them on the map, and has it once they lower their eyes.</summary>
    [Fact]
    public void What_lies_below_their_view_stays_unseen_until_they_look_there() => Bed.Run([new(new(-6, -.2f, -6), new(6, 0, 6)), new(new(-2, 0, -4), new(2, 1, -3))], bed =>
    {
        Barriers barriers = new(bed.Engine.Spatial, bed.Session, new ShutDoors(new TestDoors()));
        foreach (float far in new[] { 6f, 40f })
        {
            SeenMap map = new(Rules with { Far = far });
            // They look 35 degrees up and see 40 to each side of that, so 5 below the level.
            Stand(35);
            Assert.Equal(SeenMap.Unseen, map.At(new(.2f, 0, -3.2f)));
            Stand(0);
            Assert.Equal(SeenMap.Low, map.At(new(.2f, 0, -3.2f)));

            void Stand(float up)
            {
                (float sin, float cos) = MathF.SinCos(up * MathF.PI / 180);
                for (int i = 0; i < 40; i++) map.Look(barriers, new(new(0, 1.6f, 0), new(0, sin, -cos)), default, default);
            }
        }
    });

    /// <summary>What costs is the number of looks, and it is a count, so that it can be tested.</summary>
    [Fact]
    public void So_many_looks_go_out_at_a_step_and_none_once_there_is_nothing_new() => Play((bed, barriers, gate) =>
    {
        SeenMap map = new(Rules);
        Look(map, barriers, default, 0);
        Assert.Equal(Rules.Looks, map.Looked);
        for (int i = 0; i < 100; i++) Look(map, barriers, default, 0);
        long still = map.Looked;
        Assert.InRange(still, Rules.Enough, Rules.Enough + 200);
        Look(map, barriers, default, 0);
        Assert.Equal(still, map.Looked);
        Look(map, barriers, default, 1);
        Assert.InRange(map.Looked - still, 1, Rules.Looks);
    });

    [Fact]
    public void It_is_the_same_after_a_save_and_when_the_origin_has_moved() => Play((bed, barriers, gate) =>
    {
        SeenMap map = new(Rules), moved = new(Rules);
        Stare(map, barriers, default, .3f);
        Vector3 zero = new(-1000, -30, 500);
        Gaze gaze = new(new(0, 1.6f, 0), Facing.Forward(.3f));
        for (int i = 0; i < 40; i++) moved.Look(barriers, gaze, default, zero);
        SeenMap again = new(Rules, map.Read());
        Assert.Equal(map.Read(), again.Read());
        for (float x = -5; x < 5; x += .5f)
            for (float z = -5; z < 5; z += .5f)
            {
                Vector3 point = new(x + .1f, 0, z + .1f);
                Assert.Equal(map.At(point), again.At(point));
                Assert.Equal(map.At(point), moved.At(point - zero));
            }
    });

    [Fact]
    public void Past_so_many_tiles_the_one_drawn_on_longest_ago_goes()
    {
        SeenTile[] was = [.. Enumerable.Range(0, 5).Select(i => new SeenTile(new(i, 0, 0), new string(SeenMap.Open, SeenMap.Side * SeenMap.Side)))];
        SeenMap map = new(Rules with { MostTiles = 3 }, was);
        Assert.Equal([2, 3, 4], map.Read().Select(tile => tile.At.X));
    }

    /// <summary>A page is given only what is new, and never more than so much at once.</summary>
    [Fact]
    public void Whoever_shows_it_gets_only_what_has_changed()
    {
        SeenTile[] was = [.. Enumerable.Range(0, 5).Select(i => new SeenTile(new(i, 0, 0), new string(SeenMap.Open, SeenMap.Side * SeenMap.Side)))];
        SeenMap map = new(Rules, was);
        List<SeenTile> first = [], second = [], third = [];
        long has = map.Since(0, 3, first);
        has = map.Since(has, 3, second);
        Assert.Equal([0, 1, 2, 3, 4], first.Concat(second).Select(tile => tile.At.X));
        Assert.Equal(map.Revision, has);
        map.Since(has, 3, third);
        Assert.Empty(third);
    }

    [Fact]
    public void Passages_over_each_other_are_kept_apart()
    {
        SeenMap map = new(Rules);
        Assert.Equal((0, 1, -1, -2), (map.StoreyOf(0), map.StoreyOf(3), map.StoreyOf(-3), map.StoreyOf(-4)));
    }

    [Fact]
    public void Looking_where_everything_is_known_uses_no_new_memory() => Memory.None(() =>
    {
        long used = 0;
        Play((bed, barriers, gate) =>
        {
            SeenMap map = new(Rules);
            for (int i = 0; i < 400; i++) Look(map, barriers, default, i * .02f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) Look(map, barriers, default, i * .02f);
            used = GC.GetAllocatedBytesForCurrentThread() - before;
        });
        return used;
    });

    private static void Look(SeenMap map, Barriers barriers, Vector3 feet, float yaw) => map.Look(barriers, new(feet + Vector3.UnitY * 1.6f, Facing.Forward(yaw)), feet, default);

    private static void Stare(SeenMap map, Barriers barriers, Vector3 feet, float yaw)
    {
        for (int i = 0; i < 40; i++) Look(map, barriers, feet, yaw);
    }

    private static void Play(Action<Bed, Barriers, TestDoors> test) => Bed.Run(Rooms, bed =>
    {
        TestDoors gate = new(new Door(Gate, new(-.7f, 0, -4.15f), new(.7f, 3, -4.05f), Shut: true));
        test(bed, new Barriers(bed.Engine.Spatial, bed.Session, new ShutDoors(gate)), gate);
    });
}
