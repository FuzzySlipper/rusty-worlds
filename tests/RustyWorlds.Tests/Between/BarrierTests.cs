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
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 100; i++) Ask(); }));

        void Ask()
        {
            barriers.Stops(Reaching.Look, Before, Behind with { Z = -5 });
            barriers.Heard(Before, Behind);
        }
    });

    /// <summary>
    /// #13395 / Wandering #13273: excluding only the relevant endpoint actor collider (such as a shopkeeper's 1.7 m
    /// solid walking box) lets their own Look ray see out and lets a Hand reach them over a counter while still
    /// honoring real walls behind them, third-party solids, and keeping Reaching.Body solid.
    /// </summary>
    [Fact]
    public void Endpoint_collider_helper_excludes_only_keeper_collider_and_keeps_wall_behind_and_body_solid() => Bed.Run([], bed =>
    {
        const ulong KeeperBoxId = 501, BystanderBoxId = 502, RealWallId = 503, CounterId = 504, GateEntity = 505;

        // Low shop counter at Z = -1.2 (height 0.9 m, below eye height 1.56 m).
        bed.Add(CounterId, Vector3.Zero, new Solid(new(-1.5f, 0f, -1.5f), new(1.5f, 0.9f, -1.0f)));
        // Keeper's 1.7 m solid walking box behind the counter at Z = -2.0.
        bed.Add(KeeperBoxId, Vector3.Zero, new Solid(new(-0.35f, 0f, -2.35f), new(0.35f, 1.7f, -1.65f)));
        // Real solid wall directly behind the keeper at Z = -2.8.
        bed.Add(RealWallId, Vector3.Zero, new Solid(new(-4f, 0f, -3.1f), new(4f, 3f, -2.7f)));
        // Third-party bystander's 1.7 m solid walking box off to the side at X = 2.0, Z = -1.2.
        bed.Add(BystanderBoxId, Vector3.Zero, new Solid(new(1.65f, 0f, -1.55f), new(2.35f, 1.7f, -0.85f)));

        TestDoors doors = new(new Door(GateEntity, new(-0.5f, 0f, 1.5f), new(0.5f, 2.2f, 1.7f), Shut: true));
        Barriers barriers = new(bed.Engine.Spatial, bed.Session, new ShutDoors(doors));

        Vector3 playerEyes = new(0f, 1.56f, 0f);
        Vector3 keeperEyes = new(0f, 1.56f, -2.0f); // Inside keeper's own 1.7 m box!
        Vector3 behindWall = new(0f, 1.56f, -3.8f);
        Vector3 beyondBystander = new(3.5f, 1.56f, -1.2f);
        Vector3 sideOrigin = new(0.5f, 1.56f, -1.2f);

        EndpointCollider keeper = EndpointCollider.StaticMesh(KeeperBoxId);

        // 1. Without endpoint exclusion, the keeper's own walking box blinds their own Look ray and blocks Hand reach!
        Assert.True(barriers.Stops(Reaching.Look, keeperEyes, playerEyes));
        Assert.True(barriers.Stops(Reaching.Hand, playerEyes, keeperEyes));

        // 2. Excluding ONLY the keeper's collider lets keeper Look out to player and lets player Hand reach keeper over the counter!
        Assert.False(barriers.Stops(Reaching.Look, keeperEyes, playerEyes, keeper));
        Assert.False(barriers.Stops(Reaching.Hand, playerEyes, keeperEyes, default, keeper));

        // 3. The real wall right behind the keeper STILL blocks Look and Hand even when the keeper collider is excluded!
        Assert.True(barriers.Stops(Reaching.Look, keeperEyes, behindWall, keeper));
        Assert.True(barriers.Stops(Reaching.Look, playerEyes, behindWall, default, keeper));
        Assert.True(barriers.Stops(Reaching.Hand, playerEyes, behindWall, default, keeper));
        barriers.Clear(Reaching.Look, playerEyes, behindWall, default, keeper, out SpatialHit wallHit);
        Assert.Equal((SpatialHitKind.StaticMesh, RealWallId), (wallHit.Kind, wallHit.Instance));

        // 4. A third-party solid collider (bystander) is NOT excluded when only keeper is excluded.
        Assert.True(barriers.Stops(Reaching.Look, sideOrigin, beyondBystander, keeper));
        Assert.True(barriers.Stops(Reaching.Hand, sideOrigin, beyondBystander, keeper));

        // 5. Reaching.Body is NEVER excluded, even for the matching endpoint collider.
        Assert.True(barriers.Stops(Reaching.Body, playerEyes, keeperEyes, default, keeper));
        Assert.True(barriers.Stops(Reaching.Body, keeperEyes, playerEyes, keeper));

        // 6. Entity endpoint collider (e.g. a door/entity collider) can also be excluded cleanly while walls behind still stop.
        EndpointCollider gate = EndpointCollider.Entity(GateEntity);
        Assert.True(barriers.Stops(Reaching.Look, playerEyes, new(0f, 1.56f, 2.5f)));
        Assert.False(barriers.Stops(Reaching.Look, playerEyes, new(0f, 1.56f, 2.5f), default, gate));
        Assert.True(barriers.Stops(Reaching.Body, playerEyes, new(0f, 1.56f, 2.5f), default, gate));

        // 7. Zero steady-state allocations when querying with EndpointCollider.
        for (int i = 0; i < 2; i++) Query();
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 100; i++) Query(); }));

        void Query()
        {
            barriers.Stops(Reaching.Look, keeperEyes, playerEyes, keeper);
            barriers.Stops(Reaching.Hand, playerEyes, keeperEyes, default, keeper);
            barriers.Stops(Reaching.Look, playerEyes, behindWall, default, keeper);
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

    /// <summary>
    /// With the gate open a sound goes through the gateway, and otherwise over the wall, which is further. The gate here is two leaves with the same key,
    /// and in one case they stand askew. The Engine works out its air on a thread of its own, and nobody is told of the way as it was before.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(.6f)]
    public void A_sound_goes_round_by_an_open_door_and_not_through_a_shut_one(float turn)
    {
        // Off the edges of the pieces of 16 metres in which the Engine keeps the air. Right on one it takes a way through a doorway for longer than it is.
        Vector3 off = new(6, 0, 7);
        Bed.Run([.. Yard.Select(one => new Solid(one.Min + off, one.Max + off))], bed =>
        {
            // Askew they are as wide as they have to be to close the gateway.
            Vector3 half = new(.35f / MathF.Cos(turn) + .1f, 1.5f, .05f), left = off + new Vector3(-.35f, 1.5f, 0), right = off + new Vector3(.35f, 1.5f, 0);
            TestDoors gate = new(new Door(Gate, left - half, left + half, Shut: false, turn), new Door(Gate, right - half, right + half, Shut: false, turn));
            Barriers barriers = new(bed.Engine.Spatial, bed.Session, new ShutDoors(gate), audio: bed.Engine.Audio);
            Vector3 here = off + new Vector3(1.2f, 1.2f, 1);
            Vector3[] to = [here with { Z = off.Z - 1 }];
            float[] metres = new float[2];
            float open = Around();
            Assert.InRange(open, 2, 4);
            float shut = 0;
            for (int i = 0; i < 10; i++)
            {
                gate.Shut(true);
                Assert.InRange(Around(), open + 1, 7);
                if (i == 0) shut = metres[0];
                Assert.Equal(shut, metres[0]);
                gate.Shut(false);
                Assert.Equal(open, Around());
            }
            Assert.NotEqual(TimeSpan.Zero, barriers.StoodStill);
            gate.Shut(true);
            // Whoever knocks at it is heard on both sides of it, from about as far as they are.
            barriers.Around(off + new Vector3(-.3f, 1.2f, 0), new[] { off + new Vector3(0, 1.2f, -1.5f), off + new Vector3(0, 1.2f, 1.5f) }, 10, metres);
            Assert.All(metres, one => Assert.InRange(one, 1, 2.6f));
            // It isn't told of what is further than it may be.
            barriers.Around(here, to, open, metres);
            Assert.Equal(float.PositiveInfinity, metres[0]);
            gate.Shut(false);
            // Said ahead, and asked when the Engine has had the time, it has nothing to wait for.
            barriers.Readies(here);
            Thread.Sleep(2000);
            TimeSpan stood = barriers.StoodStill;
            Assert.Equal((open, stood, 0), (Around(), barriers.StoodStill, barriers.GaveUp));
            // Without the Engine's sound there is only the straight way.
            new Barriers(bed.Engine.Spatial, bed.Session, new ShutDoors(gate)).Around(here, to, 30, metres);
            Assert.Equal(float.PositiveInfinity, metres[0]);

            float Around()
            {
                barriers.Around(here, to, 30, metres);
                return metres[0];
            }
        });
    }

    /// <summary>
    /// A door may be of several boxes, all with its key, and the Engine knows each box by a number of its own. No two may have the same one, or it would leave
    /// one of them out, and a sound would come through a shut door.
    /// </summary>
    [Fact]
    public void Every_box_of_every_door_is_told_to_the_engine_by_a_number_of_its_own() => Bed.Run(Yard, bed =>
    {
        TestDoors gates = new([.. from key in Enumerable.Range(1, 40)
                                  from box in Enumerable.Range(0, 1 + key % 4)
                                  select new Door((ulong)key, new(key * .5f, box * .5f, 5), new(key * .5f + .4f, box * .5f + .4f, 5.1f), Shut: true)]);
        Asked asked = Asked.Of(bed.Engine.Spatial);
        Barriers barriers = new(asked.Service, bed.Session, new ShutDoors(gates));
        Dictionary<ulong, SpatialBox> known = [];
        Tell();
        for (ulong key = 1; key <= 40; key++)
        {
            gates.Set(key, shut: false);
            Tell();
            gates.Set(key, shut: true);
            Tell();
        }

        // What the Engine has afterwards is what is shut, and nothing else.
        void Tell()
        {
            barriers.TellDoors();
            foreach (ulong gone in asked.Solids[^1].Removed.Span) Assert.True(known.Remove(gone));
            foreach (SpatialBox box in asked.Solids[^1].Solids.Span) known[box.Id] = box;
            Assert.Equal(gates.All.Where(door => door.Shut).Select(door => (door.Min, door.Max)).ToHashSet(), known.Values.Select(box => (box.Min, box.Max)).ToHashSet());
        }
    });

    /// <summary>The Engine takes the doors along by itself when the origin moves, and saying again where they are now changes nothing.</summary>
    [Fact]
    public void Only_a_door_that_has_moved_is_told_to_the_engine() => Bed.Run(Yard, bed =>
    {
        TestDoors gates = new([.. Enumerable.Range(0, 50).Select(i => new Door((ulong)i + 1, new(i * .2f, 0, 5), new(i * .2f + .1f, 2, 5.1f), Shut: true))]);
        Asked asked = Asked.Of(bed.Engine.Spatial);
        Barriers barriers = new(asked.Service, bed.Session, new ShutDoors(gates));
        for (int i = 0; i < 3; i++) barriers.TellDoors();
        gates.Set(7, shut: false);
        for (int i = 0; i < 3; i++) barriers.TellDoors();
        gates.Set(7, shut: true);
        barriers.TellDoors();
        Assert.Equal(["50 set, 0 gone", "0 set, 1 gone", "1 set, 0 gone"], asked.Solids.Select(one => $"{one.Solids.Length} set, {one.Removed.Length} gone"));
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
