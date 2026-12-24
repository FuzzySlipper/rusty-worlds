using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Places;
using RustyWorlds.Tests.Walking;

namespace RustyWorlds.Tests.Places;

/// <summary>Which ground is loaded, where it lies in the scene, and what comes along when the scene's origin moves.</summary>
public sealed class GroundsTests
{
    /// <summary>Three hundred kilometres out, where the scene's coordinates are right to three centimetres.</summary>
    private static readonly Vector3 Far = new(300_000, 0, -240_000);

    /// <summary>A floor, and a wall east of its middle that stands between two whole metres.</summary>
    private const float Wall = 5.41f;
    private static readonly Solid[] Yard = [new(new(-20, -1, -20), new(20, 0, 20)), new(new(Wall, 0, -20), new(6.7f, 3, 20))];

    [Fact]
    public void The_far_part_of_a_land_is_ready_beside_the_near_one_and_exact_once_the_origin_has_moved() => Bed.Run([], bed =>
    {
        Atlas atlas = new();
        Place land = atlas.Outermost(Parish.Land, squares: 256);
        Grounds grounds = new(atlas, bed.Engine.WorldOrigin);
        ParishGame game = new(atlas, grounds);
        List<Vector3> told = [];
        SceneOrigin origin = new(grounds, bed.Session, game.Roster, new AlsoMoves("lamps", moved => told.Add(moved.LocalDelta)));
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        using Stretch near = grounds.Load(land, bed.Session), far = grounds.Load(land, bed.Session);
        near.Around(new Spot(Parish.Land, Vector3.Zero), 20);
        near.Ready = true;
        ActorId player = game.Put("captain", InSquare(new(.3f, 0, .7f)));
        ActorId stays = game.Put("guard", InSquare(new(3.1f, 0, 2.3f)));

        // It is loaded while the player walks on, and nobody is there before it is.
        Spot there = InSquare(Far + new Vector3(1, 0, 1)), exact = there with { Feet = there.Feet + new Vector3(.123f, 0, .456f) };
        far.Around(there, 20);
        Assert.Equal([Ground.Ready, Ground.Loading, Ground.Elsewhere], new[] { InSquare(default), there, InSquare(Far / 2) }.Select(spot => grounds.GroundAt(spot)));
        ActorId waits = game.Roster.Make(ActorOrigin.Made("child"), exact);
        game.Step();
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(waits));
        bed.Add(7, grounds.InScene(new Spot(Parish.Land, Far)), Yard);
        far.Ready = true;
        game.Step();
        Assert.Equal((Presence.Awake, exact), (game.Roster.PresenceOf(waits), game.Roster.Where(waits)!.Value));

        // One can stand there already, a little beside where one means to.
        Assert.InRange(ToTheWall(exact), Wall - 1.123f - .04f, Wall - 1.123f + .04f);
        Spot stayed = game.Roster.Where(stays)!.Value;
        using (OriginMove move = origin.Prepare(there)) move.Commit();
        Assert.InRange(ToTheWall(exact), Wall - 1.123f - .0005f, Wall - 1.123f + .0005f);
        Assert.Equal(exact, game.Roster.Where(waits));
        // Their spot counts from the corner of a square of 256 metres, so it is right to a hundredth of a millimetre itself.
        Assert.InRange(Vector3.Distance(game.Roster.StandingOf(waits).Feet, new(.123f, 0, .456f)), 0, 1e-5f);
        Assert.Equal([-Far - new Vector3(1, 0, 1)], told);

        // What was left is loaded still, and whoever stands there hasn't been moved by a hair.
        Assert.Equal(Ground.Ready, grounds.GroundAt(InSquare(default)));
        Assert.Equal((Presence.Awake, stayed), (game.Roster.PresenceOf(stays), game.Roster.Where(stays)!.Value));
        Assert.True(barriers.Stops(Reaching.Body, grounds.InScene(InSquare(new(2, 1, 2))), grounds.InScene(InSquare(new(2, 1, 2))) - Vector3.UnitY * 2));

        Spot InSquare(Vector3 feet)
        {
            Spot spot = new(Parish.Land, feet);
            return atlas.In(atlas.At(spot).Name, spot);
        }

        float ToTheWall(Spot from)
        {
            Vector3 eyes = grounds.InScene(from) + Vector3.UnitY * 1.5f;
            return barriers.Clear(Reaching.Look, eyes, eyes + Vector3.UnitX * 10);
        }
    });

    /// <summary>
    /// Someone walks twelve kilometres, with the origin at their feet every few hundred metres. They end where they would have
    /// with no origin to move, and what they walk past is exact all the way.
    /// </summary>
    [Fact]
    public void The_origin_follows_the_player_and_nobody_goes_anywhere_by_it() => Bed.Run([], bed =>
    {
        Atlas atlas = new();
        Place land = atlas.Outermost(Parish.Land, squares: 256);
        Grounds grounds = new(atlas, bed.Engine.WorldOrigin);
        ParishGame game = new(atlas, grounds);
        int moves = 0;
        Vector3 all = default, last = default;
        SceneOrigin origin = new(grounds, bed.Session, game.Roster, new AlsoMoves("the sum", moved => (moves, all, last) = (moves + 1, all + moved.LocalDelta, moved.LocalDelta)));
        using Stretch stretch = grounds.Load(land, bed.Session);
        stretch.Ready = true;
        ActorId player = game.Put("captain", new Spot("land 0,0", new(1, 0, 1)));
        for (int i = 0; i < 12_000; i++)
        {
            game.Go(player, new(1, 0, -.5f));
            Vector3 feet = game.Roster.StandingOf(player).Feet;
            bool moved = origin.Follow(game.Roster.Where(player)!.Value, 300);
            Assert.Equal(MathF.Abs(feet.X) > 300 || MathF.Abs(feet.Z) > 300, moved);
            // A lamp that is moved by the list is where it was beside them.
            if (moved) Assert.Equal(feet + last, game.Roster.StandingOf(player).Feet);
        }
        Assert.Equal(new Vector3(12_001, 0, -5_999), atlas.In(Parish.Land, game.Roster.Where(player)!.Value).Feet);
        Assert.Equal(39, moves);
        Assert.Equal(all, grounds.SceneOffset(Parish.Land));
        // It keeps its height unless that is what has gone too far.
        game.Go(player, new(0, 299, 0));
        Assert.False(origin.Follow(game.Roster.Where(player)!.Value, 300));
        game.Go(player, new(0, 2, 0));
        Assert.True(origin.Follow(game.Roster.Where(player)!.Value, 300));
        Assert.Equal(-301, grounds.SceneOffset(Parish.Land).Y);
    });

    /// <summary>A ruin may be loaded in a session of the Engine that is its own, and the land's origin is no business of it.</summary>
    [Fact]
    public void Each_session_has_an_origin_and_a_list_of_its_own() => Bed.Run([], bed =>
    {
        Atlas atlas = new Parish().Atlas;
        Grounds grounds = new(atlas, bed.Engine.WorldOrigin);
        ParishGame game = new(atlas, grounds);
        List<string> told = [];
        using SpatialSession below = bed.Engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
        SceneOrigin above = new(grounds, bed.Session, game.Roster, new AlsoMoves("above", _ => told.Add("above")));
        SceneOrigin under = new(grounds, below, game.Roster, new AlsoMoves("under", _ => told.Add("under")));
        using Stretch land = grounds.Load(atlas[Parish.Land], bed.Session), cellar = grounds.Load(atlas[Parish.Cellar], below, new(0, -64, 0));
        land.Ready = cellar.Ready = true;
        ActorId outside = game.Put("guard", new Spot(Parish.Village, new(30, 0, 3))), inside = game.Put("captain", new Spot(Parish.Cellar, new(1.5f, 0, 1.5f)));
        Assert.Equal(new(1.5f, -64, 1.5f), game.Roster.StandingOf(inside).Feet);
        // A game says both of them at every step, and only the one whose ground the player is on follows.
        Assert.Throws<ArgumentException>(() => above.Prepare(game.Roster.Where(inside)!.Value));
        Assert.False(above.Follow(game.Roster.Where(inside)!.Value, 10));
        using (OriginMove move = above.Prepare(game.Roster.Where(outside)!.Value)) move.Commit();
        Assert.Equal((new Vector3(0, 0, 0), new Vector3(1.5f, -64, 1.5f)), (game.Roster.StandingOf(outside).Feet, game.Roster.StandingOf(inside).Feet));
        using (OriginMove move = under.Prepare(game.Roster.Where(inside)!.Value)) move.Commit();
        Assert.Equal((new Vector3(0, 0, 0), new Vector3(.5f, 0, .5f)), (game.Roster.StandingOf(outside).Feet, game.Roster.StandingOf(inside).Feet));
        Assert.Equal(["above", "under"], told);
        Assert.Equal((new Spot(Parish.Village, new(30, 0, 3)), new Spot(Parish.Cellar, new(1.5f, 0, 1.5f))), (game.Roster.Where(outside)!.Value, game.Roster.Where(inside)!.Value));
    });

    /// <summary>It is tried at both points where the Engine can refuse, and once called off by the game itself.</summary>
    [Fact]
    public void A_move_that_is_refused_or_called_off_leaves_everything_as_it_was()
    {
        Atlas atlas = new Parish().Atlas;
        TestOrigins origins = new();
        Grounds grounds = new(atlas, origins);
        ParishGame game = new(atlas, grounds);
        List<string> told = [];
        using SpatialSession session = TestOrigins.Session();
        SceneOrigin origin = new(grounds, session, game.Roster, new AlsoMoves("the list", _ => told.Add("told")));
        using Stretch land = grounds.Load(atlas[Parish.Land], session);
        land.Ready = true;
        ActorId player = game.Put("captain", new Spot(Parish.Village, new(30, 0, 3)));
        Standing was = game.Roster.StandingOf(player);
        Spot at = game.Roster.Where(player)!.Value;

        origins.RefusesToPrepare = true;
        Assert.Throws<EngineCallException>(() => origin.Prepare(at));
        Assert.Throws<EngineCallException>(() => origin.Follow(at, 10));
        AsItWas();
        origins.RefusesToPrepare = false;
        origins.RefusesToCommit = true;
        using (OriginMove move = origin.Prepare(at)) Assert.Throws<EngineCallException>(move.Commit);
        Assert.Throws<EngineCallException>(() => origin.Follow(at, 10));
        AsItWas();
        origins.RefusesToCommit = false;
        OriginMove calledOff = origin.Prepare(at);
        calledOff.Dispose();
        Assert.Throws<ObjectDisposedException>(calledOff.Commit);
        AsItWas();
        Assert.True(origin.Follow(at, 10));
        Assert.Equal((new Vector3(0, 0, 0), at), (game.Roster.StandingOf(player).Feet, game.Roster.Where(player)!.Value));

        void AsItWas()
        {
            Assert.Equal((was, at, Vector3.Zero, 0), (game.Roster.StandingOf(player), game.Roster.Where(player)!.Value, grounds.SceneOffset(Parish.Land), origins.Ready));
            Assert.Empty(told);
        }
    }

    /// <summary>There is one list, in the game's own order. What throws there isn't caught, as for a clock's.</summary>
    [Fact]
    public void What_else_moves_does_so_in_order_after_everyone_stands_where_they_stood()
    {
        Atlas atlas = new Parish().Atlas;
        Grounds grounds = new(atlas, new TestOrigins());
        ParishGame game = new(atlas, grounds);
        List<string> told = [];
        bool wrong = true;
        ActorId player = default;
        using SpatialSession session = TestOrigins.Session();
        SceneOrigin origin = new(grounds, session, game.Roster,
            new AlsoMoves("things", moved => told.Add($"things {moved.LocalDelta}, and the player at {game.Roster.StandingOf(player).Feet}")),
            new AlsoMoves("paths", _ => { if (wrong) throw new InvalidOperationException("no paths"); told.Add("paths"); }),
            new AlsoMoves("sparks", _ => told.Add("sparks")));
        using Stretch land = grounds.Load(atlas[Parish.Land], session);
        land.Ready = true;
        player = game.Put("captain", new Spot(Parish.Village, new(30, 0, 3)));
        Assert.Equal("no paths", Assert.Throws<InvalidOperationException>(() => origin.Follow(game.Roster.Where(player)!.Value, 10)).Message);
        Assert.Equal([$"things {new Vector3(-30, 0, -3)}, and the player at {Vector3.Zero}"], told);
        (wrong, told) = (false, []);
        game.Go(player, new(20, 0, 0));
        Assert.True(origin.Follow(game.Roster.Where(player)!.Value, 10));
        Assert.Equal([$"things {new Vector3(-20, 0, 0)}, and the player at {Vector3.Zero}", "paths", "sparks"], told);
        Assert.Throws<ArgumentException>(() => new AlsoMoves(" ", _ => { }));
    }

    /// <summary>What a body was thrown with, and what the Engine remembers of the floor under it, isn't lost on the way.</summary>
    [Fact]
    public void A_body_that_the_Engine_pushes_keeps_its_speed()
    {
        Atlas atlas = new Parish().Atlas;
        Grounds grounds = new(atlas, new TestOrigins());
        ParishGame game = new(atlas, grounds);
        game.Game.Store.Register(EngineComponentTypes.CharacterMotion);
        using SpatialSession session = TestOrigins.Session();
        SceneOrigin origin = new(grounds, session, game.Roster);
        using Stretch land = grounds.Load(atlas[Parish.Land], session);
        land.Ready = true;
        ActorId player = game.Put("captain", new Spot(Parish.Village, new(30, 5, 3)));
        CharacterMotion motion = new(new(3, 0, 1), new(0, 4, 0), false, CharacterStance.Crouched, 0, 0, .4f, false, 9, new(31, 4, 3), new(31, 4, 3), Quaternion.Identity, Vector3.UnitX, 5, 5, 7, 8);
        Assert.True(game.Roster.TryGet(player, out Actor? actor));
        game.Game.Store.Set(actor.Entity, EngineComponentTypes.CharacterMotion, motion);
        Assert.True(origin.Follow(game.Roster.Where(player)!.Value with { Feet = new(30, 0, 3) }, 10));
        Assert.Equal(motion.Rebased(new(-30, 0, -3)), game.Game.Store.Get(actor.Entity, EngineComponentTypes.CharacterMotion));
        Assert.Equal((new Vector3(3, 0, 1), new Vector3(0, 4, 0)), (motion.ControlledVelocity, motion.ExternalVelocity));
    }

    /// <summary>Each cave counts its lamps from one. Both burn, and one that goes out takes nothing of the other's with it.</summary>
    [Fact]
    public void What_belongs_to_a_place_replaces_nothing_of_anothers_and_goes_with_it() => Bed.Run([], bed =>
    {
        Atlas atlas = new();
        Place land = atlas.Outermost(Parish.Land), ruin = atlas.Apart("ruin", land, default);
        Grounds grounds = new(atlas, bed.Engine.WorldOrigin);
        using Stretch near = grounds.Load(land, bed.Session);
        Stretch below = grounds.Load(ruin, bed.Session, new(0, -500, 0));
        Belongings cave = grounds.Furnish(), other = grounds.Furnish();
        Light first = Lamp(cave, 1), second = Lamp(other, 2), third = Lamp(below.Belongings, 3);
        Assert.Equal([1f, 2, 3], new[] { first, second, third }.Select(Burns));
        Assert.Equal(3, new[] { cave, other, below.Belongings }.Select(place => place.Number(1)).Distinct().Count());

        List<string> gone = [];
        cave.Keep(new Going("water", gone));
        cave.Keep(new Going("moss on it", gone));
        cave.Dispose();
        cave.Dispose();
        Assert.Equal(["moss on it", "water"], gone);
        Assert.ThrowsAny<Exception>(() => Burns(first));
        Assert.Equal((2f, 3f), (Burns(second), Burns(third)));
        below.Dispose();
        Assert.ThrowsAny<Exception>(() => Burns(third));
        Assert.Equal((Ground.Elsewhere, 2f), (grounds.GroundAt(new Spot("ruin", default)), Burns(second)));
        // Whoever comes later gets no number that was in use before.
        Assert.DoesNotContain(grounds.Furnish().Number(1), new[] { cave, other, below.Belongings }.Select(place => place.Number(1)));
        other.Dispose();

        Light Lamp(Belongings place, float bright) => place.Keep(bed.Engine.Graphics.CreateLight(new LightRequest(place.Number(1), false, 0,
            new LightDescriptor(LightKind.Point, Vector3.One, bright, true, Vector3.Zero, Vector3.Zero, true, 14, 2, 0, 0, LightShadowIntent.Disabled))));
        float Burns(Light lamp) => bed.Engine.Graphics.ReadLight(lamp).Descriptor.Intensity;
    });

    private sealed class Going(string what, List<string> gone) : IDisposable
    {
        public void Dispose() => gone.Add(what);
    }

    /// <summary>What the Engine keeps by a point of the world follows the origin by itself, however far out it lies.</summary>
    [Fact]
    public void A_spot_can_be_given_to_the_Engine_as_a_point_that_never_moves()
    {
        Atlas atlas = new();
        atlas.Outermost(Parish.Land, squares: 256);
        TestOrigins origins = new();
        Grounds grounds = new(atlas, origins);
        ParishGame game = new(atlas, grounds);
        using SpatialSession session = TestOrigins.Session();
        using Stretch land = grounds.Load(atlas[Parish.Land], session, new(0, 100, 0));
        Spot spot = new("land -1172,937", new(3.25f, -.5f, 7.75f));
        WorldOriginGlobalPosition world = grounds.InWorld(spot);
        Assert.Equal(new WorldOriginGlobalPosition(-1172 * 256 + 3, 99, 937 * 256 + 7, .25, .5, .75), world);
        new SceneOrigin(grounds, session, game.Roster).Follow(spot, 10);
        Assert.Equal(world, grounds.InWorld(spot));
        Assert.Equal(new Vector3(.25f, .5f, .75f), grounds.InScene(spot));
    }

    [Fact]
    public void A_ground_lies_at_whole_metres_in_one_session_and_nowhere_once_it_is_let_go()
    {
        Atlas atlas = new Parish().Atlas;
        Grounds grounds = new(atlas, new TestOrigins());
        using SpatialSession session = TestOrigins.Session(), other = TestOrigins.Session();
        Assert.Throws<ArgumentException>(() => grounds.Load(atlas[Parish.House], session));
        Assert.Throws<ArgumentException>(() => grounds.Load(atlas[Parish.Cellar], session, new(0, -.5f, 0)));
        Assert.Throws<InvalidOperationException>(() => grounds.SceneOffset(Parish.Cellar));
        Stretch cellar = grounds.Load(atlas[Parish.Cellar], session, new(0, -50, 0));
        Assert.Throws<ArgumentException>(() => grounds.Load(atlas[Parish.Cellar], other));
        Assert.Throws<ArgumentException>(() => grounds.Load(atlas[Parish.Cellar], session, new(0, -60, 0)));
        Stretch again = grounds.Load(atlas[Parish.Cellar], session);
        cellar.Dispose();
        Assert.Equal((Ground.Loading, new Vector3(0, -50, 0)), (grounds.GroundAt(new Spot(Parish.Cellar, default)), grounds.SceneOffset(Parish.Cellar)));
        again.Dispose();
        Assert.Equal(Ground.Elsewhere, grounds.GroundAt(new Spot(Parish.Cellar, default)));
        using Stretch elsewhere = grounds.Load(atlas[Parish.Cellar], other);
        Assert.Equal(Vector3.Zero, grounds.SceneOffset(Parish.Cellar));
    }

    [Fact]
    public void Asking_where_ground_lies_uses_no_new_memory()
    {
        Atlas atlas = new Parish().Atlas;
        Grounds grounds = new(atlas, new TestOrigins());
        ParishGame game = new(atlas, grounds);
        using SpatialSession session = TestOrigins.Session();
        SceneOrigin origin = new(grounds, session, game.Roster);
        using Stretch near = grounds.Load(atlas[Parish.Land], session), far = grounds.Load(atlas[Parish.Land], session);
        near.Around(new Spot(Parish.Village, new(10, 0, 10)), 200);
        far.Around(new Spot("land 900,3", default), 200);
        near.Ready = far.Ready = true;
        ActorId player = game.Put("captain", new Spot(Parish.House, new(1, 0, 1)));
        Spot[] spots = [new(Parish.House, new(1, 0, 1)), new("land 900,3", new(5, 0, 5)), new("land 400,3", default), new(Parish.Cellar, default)];
        float sum = Ask();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) sum += Ask();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(sum > 0);

        float Ask()
        {
            float all = 0;
            foreach (ref readonly Spot spot in spots.AsSpan())
                if (grounds.GroundAt(spot) == Ground.Ready) all += grounds.InScene(spot).X;
            return all + (origin.Follow(game.Roster.Where(player)!.Value, 300) ? 1 : 0);
        }
    }
}
