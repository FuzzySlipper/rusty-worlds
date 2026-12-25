using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Between;

public sealed class BarrierTests
{
    private const ulong Gate = 7;

    /// <summary>A wall across the yard with a gateway in it, and a low fence further on.</summary>
    private static readonly Solid[] Yard = [new(new(-8, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(8, 3, .2f)), new(new(-8, 0, -4), new(8, 2, -3.6f))];

    private static readonly Vector3 Before = new(0, 1.2f, 3), Behind = new(0, 1.2f, -3), BesideIt = new(4, 1.2f, 3), OverThere = new(4, 1.2f, -3);

    public static TheoryData<Reaching> Everything => [.. Enum.GetValues<Reaching>()];

    /// <summary>Dagger #11460 and Wandering #10961, #10985: a shut door, a wall and a floor stop everything alike.</summary>
    [Theory]
    [MemberData(nameof(Everything))]
    public void Walls_floors_and_shut_doors_stop_everything_alike(Reaching what) => Play(null, (barriers, gate) =>
    {
        Assert.False(barriers.Stops(what, Before, Behind));
        Assert.Equal(6, barriers.Clear(what, Before, Behind));
        gate.Set(Gate, shut: true);
        Assert.True(barriers.Stops(what, Before, Behind));
        Assert.Equal(2.95f, barriers.Clear(what, Before, Behind, out SpatialHit met), .001f);
        Assert.Equal((SpatialHitKind.Entity, Gate), (met.Kind, met.Entity));

        Assert.True(barriers.Stops(what, BesideIt, OverThere));
        Assert.Equal(2.8f, barriers.Clear(what, BesideIt, OverThere, out met), .001f);
        Assert.Equal(SpatialHitKind.StaticMesh, met.Kind);
        Assert.Equal(1, met.Normal.Z, .001f);
        Assert.True(barriers.Stops(what, Before, Before with { Y = -.5f }));
    });

    [Fact]
    public void The_game_says_what_gets_past_and_a_body_is_never_asked_about() => Play(new Loose(), (barriers, gate) =>
    {
        gate.Set(Gate, shut: true);
        Vector3 beyond = Behind with { Z = -5 };
        // The gate is a grating that lets a look and a blow by, and the fence behind it lets by only the look.
        Assert.False(barriers.Stops(Reaching.Look, Before, beyond));
        Assert.Equal(8, barriers.Clear(Reaching.Look, Before, beyond));
        Assert.Equal(6.6f, barriers.Clear(Reaching.Blow, Before, beyond), .01f);
        Assert.Equal(2.95f, barriers.Clear(Reaching.Hand, Before, beyond), .01f);
        Assert.Equal(2.95f, barriers.Clear(Reaching.Body, Before, beyond), .01f);
        // Someone right in the gateway looks out of it, and a look ends inside what it goes through.
        Assert.False(barriers.Stops(Reaching.Look, new(0, 1.2f, 0), beyond));
        Assert.False(barriers.Stops(Reaching.Look, Before, Before with { Z = -3.8f }));
        // The wall lets nothing by.
        Assert.True(barriers.Stops(Reaching.Look, BesideIt, OverThere));
    });

    /// <summary>Steps aren't heard through a door, and a knock is: both are deadened, and the louder one carries further.</summary>
    [Fact]
    public void Walls_and_shut_doors_deaden_a_sound_and_never_silence_it() => Play(null, (barriers, gate) =>
    {
        Assert.Equal(1, barriers.Heard(Before, Behind));
        gate.Set(Gate, shut: true);
        Assert.Equal(.5f, barriers.Heard(Before, Behind));
        Assert.Equal(.5f, barriers.Heard(Behind, Before));
        Assert.Equal(.5f, barriers.Heard(BesideIt, OverThere));
    });

    [Fact]
    public void The_game_says_how_much_of_a_sound_is_left() => Play(new Loose(), (barriers, gate) =>
    {
        gate.Set(Gate, shut: true);
        Assert.Equal(.8f, barriers.Heard(Before, Behind));
        Assert.Equal(.8f, barriers.Heard(Behind, Before));
        Assert.Equal(.1f, barriers.Heard(BesideIt, OverThere));
        // Behind the gate and the fence.
        Assert.Equal(.1f, barriers.Heard(Before, Behind with { Z = -5 }));
    });

    [Fact]
    public void Asking_allocates_nothing() => Play(new Loose(), (barriers, gate) =>
    {
        gate.Set(Gate, shut: true);
        for (int i = 0; i < 2; i++) Ask();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) Ask();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - bytes);

        void Ask()
        {
            barriers.Stops(Reaching.Look, Before, Behind with { Z = -5 });
            barriers.Heard(Before, Behind);
        }
    });

    /// <summary>
    /// #12744: the Engine goes through every box it is given with a line, and a town has hundreds of doors. A line gets only
    /// those near it, and meets just what it met with all of them, doors that stand askew and lines along a leaf among it.
    /// </summary>
    [Fact]
    public void A_line_is_given_only_the_doors_near_it_and_meets_what_it_met_with_all() => Bed.Run(Yard, bed =>
    {
        const int Side = 20;
        ShutDoors town = new(new TestDoors([.. Enumerable.Range(0, Side * Side).Select(i =>
        {
            Vector3 at = new((i % Side - Side / 2) * .8f, i % 3 * .5f, (i / Side - Side / 2) * .8f);
            return new Door((ulong)i + 1, at - new Vector3(.3f, 0, .05f), at + new Vector3(.3f, 2, .05f), Shut: i % 7 != 0, Turn: i % 4 * .4f);
        })]));
        Asked asked = Asked.Of(bed.Engine.Spatial);
        Barriers barriers = new(asked.Service, bed.Session, town);
        Random random = new(12744);
        int doors = 0, most = 0;
        Vector3 Place() => new(random.NextSingle() * 16 - 8, random.NextSingle() * 3, random.NextSingle() * 16 - 8);
        for (int i = 0; i < 2000; i++)
        {
            Vector3 from = Place(), to = i % 2 == 0 ? Place() : from + (Place() - from) * .1f;
            if (i % 5 == 0) from.Z = to.Z = MathF.Round(from.Z / .8f) * .8f + .05f; // along the face of a row of leaves
            barriers.Clear(Reaching.Body, from, to, out SpatialHit met);
            SpatialRaycastRequest given = asked.Rays[^1];
            Assert.Equal(bed.Engine.Spatial.CastRay(given with { Entities = town.Colliders }), met);
            if (met.Kind == SpatialHitKind.Entity) doors++;
            if (i % 2 == 1) most = Math.Max(most, given.Entities.Length);
        }
        Assert.True(doors > 500, $"Only {doors} lines met a door.");
        Assert.InRange(most, 1, town.Colliders.Length / 10);
    });

    /// <summary>The gate is a grating and the fence has gaps.</summary>
    private sealed class Loose : IBarrierRules
    {
        public bool Lets(Reaching what, in SpatialHit met) => met.Entity == Gate ? what is Reaching.Look or Reaching.Blow : what == Reaching.Look && met.Point.Z < -3;
        public float Left(in SpatialHit first, in SpatialHit last) => first.Entity == Gate && last.Entity == Gate ? .8f : .1f;
    }

    private static void Play(IBarrierRules? rules, Action<Barriers, TestDoors> play) => Bed.Run(Yard, bed =>
    {
        TestDoors gate = new(new Door(Gate, new(-.7f, 0, -.05f), new(.7f, 3, .05f), Shut: false));
        play(new Barriers(bed.Engine.Spatial, bed.Session, new ShutDoors(gate), rules), gate);
    });
}
