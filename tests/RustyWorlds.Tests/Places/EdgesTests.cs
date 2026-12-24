using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using Xunit;

namespace RustyWorlds.Tests.Places;

/// <summary>
/// Walking over an edge from one joined place to another is no departure for anyone. Each case is played over the edge of a
/// house and over that of a square of the land, and once with no edge there at all, and has to come out the same.
/// </summary>
public sealed class EdgesTests
{
    /// <summary>Somewhere to play, and the names of what lies west and east of the line x = 0 there.</summary>
    public enum Ground { NoEdge, House, Square }

    public static TheoryData<Ground> Grounds => [Ground.NoEdge, Ground.House, Ground.Square];

    [Fact]
    public void The_game_is_told_of_every_place_left_and_entered_in_the_order_of_its_one_list()
    {
        List<string> told = [];
        Parish parish = new();
        ParishGame game = new(parish, told:
        [
            new Leaves("the map closes", edge => told.Add($"map: left {edge.Place}")),
            new Enters("music", edge => told.Add($"music: in {edge.Place}, from {edge.From} to {edge.To}")),
            new Leaves("weather", edge => told.Add($"weather: left {edge.Place}")),
        ]);
        ActorId walker = game.Put("guard", new Spot(Parish.House, new(1, 0, 1)));
        game.Go(walker, new(-2, 0, 0));
        Assert.Equal(["map: left house", "weather: left house"], told);
        told.Clear();
        game.Go(walker, new(2, 0, 0));
        Assert.Equal(["music: in house, from village to house"], told);
        told.Clear();
        // Out of both at once, and into the cave's mouth. The land lies around either end, so it is neither left nor entered.
        game.Go(walker, new(-25, -5, 9));
        Assert.Equal(["map: left house", "weather: left house", "map: left village", "weather: left village", "music: in cave, from house to cave"], told);
        told.Clear();
        game.Go(walker, new(25, 5, -9));
        Assert.Equal(["map: left cave", "weather: left cave", "music: in village, from cave to house", "music: in house, from cave to house"], told);
        told.Clear();
        game.Go(walker, new(.5f, 0, .5f));
        Assert.Empty(told);
    }

    /// <summary>As the list in time does: nothing is caught, so that whoever has the game step on hears of it.</summary>
    [Fact]
    public void A_line_that_throws_stops_the_list_there()
    {
        List<string> told = [];
        ParishGame game = new(new Parish(), told: [new Enters("first", _ => told.Add("first")), new Enters("broken", _ => throw new InvalidOperationException("out of tune")), new Enters("last", _ => told.Add("last"))]);
        ActorId walker = game.Put("guard", new Spot(Parish.Village, new(9, 0, 12)));
        Assert.Equal("out of tune", Assert.Throws<InvalidOperationException>(() => game.Go(walker, new(2, 0, 0))).Message);
        Assert.Equal((Parish.House, "first"), (game.PlaceOf(walker), Assert.Single(told)));
    }

    /// <summary>Wandering #10889: a cave is walked down into and out of again, with no wait.</summary>
    [Fact]
    public void A_cave_is_walked_down_into_under_the_village_and_out_of_again_without_a_break()
    {
        List<string> way = [];
        ParishGame game = new(new Parish(), told: [new Enters("where", edge => way.Add(edge.To.Name))]);
        ActorId walker = game.Put("guard", new Spot("land -1,0", new(64 - 30, 0, 20)));
        game.Roster.TryGet(walker, out Actor? before);
        for (float x = -30; x < 20; x += .05f) To(x);
        Assert.Equal((Parish.Cave, -8f), (game.PlaceOf(walker), game.Roster.StandingOf(walker).Feet.Y));
        for (float x = 20; x > -30; x -= .05f) To(x);
        Assert.Equal(["cave", "land -1,0"], way);
        game.Roster.TryGet(walker, out Actor? after);
        Assert.Equal((before!.Entity, Presence.Awake), (after!.Entity, game.Roster.PresenceOf(walker)));

        void To(float x)
        {
            game.Roster.Walk(walker, new(x, Math.Clamp(-(x + 20) / 2, -8, 0), 20), 0);
            game.Step();
        }
    }

    [Theory]
    [MemberData(nameof(Grounds))]
    public void A_blow_and_an_arrow_land_across_the_edge(Ground ground)
    {
        (ParishGame game, Func<float, Spot> at) = Play(ground);
        ActorId striker = game.Put("guard", at(-.6f)), struck = game.Put("captain", at(.6f)), archer = game.Put("guard", at(-12));
        Edged(ground, game, striker, struck);
        game.Game.Strikes.Begin(striker, "cut", at: struck);
        game.Step(40);
        Assert.Equal(17, game.Game.LifeOf(struck));
        game.Roster.Leave(striker);
        game.Game.Strikes.Begin(archer, "shoot", at: struck);
        game.Step(90);
        Assert.Equal(14, game.Game.LifeOf(struck));
    }

    [Theory]
    [MemberData(nameof(Grounds))]
    public void A_hold_holds_across_the_edge(Ground ground)
    {
        (ParishGame game, Func<float, Spot> at) = Play(ground);
        ActorId held = game.Put("guard", at(-.6f)), wolf = game.Put("captain", at(-1.6f)), friend = game.Put("captain", at(2));
        Hold hold = new();
        game.Roster.Ties.Bind(held, hold);
        for (int i = 0; i < 40; i++)
        {
            game.Go(held, new(i < 20 ? .1f : -.1f, 0, 0));
            game.Step();
        }
        // Whoever joins company with someone over there walks to them, and so stays in the wolf's jaws.
        game.Roster.Send(held, Whereabouts.InCompanyOf(friend));
        game.Step(5);
        Edged(ground, game, held, friend);
        Assert.Empty(hold.Heard);
        Assert.Equal([hold], game.Roster.Ties.Of(held));

        // Being sent off is something else, with an edge on the way or without one.
        game.Roster.Send(held, Whereabouts.At(at(6)));
        game.Step();
        Assert.Equal([Loosening.Moved], hold.Heard);
        Assert.NotEqual(Presence.Away, game.Roster.PresenceOf(wolf));
    }

    [Theory]
    [MemberData(nameof(Grounds))]
    public void A_companion_walks_on_across_the_edge_and_is_not_sent_for(Ground ground)
    {
        ActorId leader = default;
        (ParishGame game, Func<float, Spot> at) = Play(ground, trade => trade == "captain" ? new Follower(() => leader) : null);
        leader = game.Put("guard", at(4));
        ActorId companion = game.Put("captain", at(-8));
        game.Roster.Send(companion, Whereabouts.InCompanyOf(leader));
        Edged(ground, game, companion, leader);
        Vector3 last = game.Roster.StandingOf(companion).Feet;
        game.Step(300, () =>
        {
            Vector3 feet = game.Roster.StandingOf(companion).Feet;
            Assert.InRange(Vector3.Distance(feet, last), 0, 3.001f * ParishGame.Seconds);
            last = feet;
        });
        Assert.InRange(Vector3.Distance(last, game.Roster.StandingOf(leader).Feet), 0, 1.6f);
        Assert.Equal(game.PlaceOf(leader), game.PlaceOf(companion));
    }

    /// <summary>Everyone keeps to the middle of those they see, and drifts east. With an edge on their way they go exactly as without.</summary>
    [Theory]
    [InlineData(Ground.House)]
    [InlineData(Ground.Square)]
    public void A_herd_stays_together_across_the_edge(Ground ground)
    {
        (Vector3[] feet, HashSet<string> places) without = Graze(Ground.NoEdge), with = Graze(ground);
        Assert.Single(without.places);
        Assert.Equal(2, with.places.Count);
        for (int i = 0; i < without.feet.Length; i++) Assert.InRange(Vector3.Distance(without.feet[i], with.feet[i]), 0, .01f);

        static (Vector3[], HashSet<string>) Graze(Ground ground)
        {
            Grazer grazer = new();
            (ParishGame game, Func<float, Spot> at) = Play(ground, _ => grazer);
            ActorId[] herd = [.. Enumerable.Range(0, 6).Select(i => game.Put("child", at(-6 + i % 3 * 2) is var spot ? spot with { Feet = spot.Feet + new Vector3(0, 0, i / 3 * 1.5f) } : default))];
            HashSet<string> places = [];
            Vector3 origin = game.Roster.InScene(at(0).Place, at(0).Feet);
            game.Step(300, () =>
            {
                Assert.Equal(5, grazer.Fewest);
                foreach (ActorId deer in herd) places.Add(game.PlaceOf(deer));
            });
            return ([.. herd.Select(deer => game.Roster.StandingOf(deer).Feet - origin)], places);
        }
    }

    /// <summary>A deer belongs to the land and someone of the village to the village, wherever in it they are.</summary>
    [Fact]
    public void Whoever_strays_over_an_edge_and_comes_back_leaves_nothing_behind_in_the_ledger()
    {
        Parish parish = new();
        ParishGame game = new(parish);
        ActorOrigin deer = ActorOrigin.Seeded(Parish.Land, "captain"), keeper = ActorOrigin.Seeded(Parish.Village, "guard"), child = ActorOrigin.Seeded(Parish.Village, "child");
        Spot field = new("land 2,2", new(60, 0, 5)), stall = new(Parish.Village, new(9, 0, 12));
        void Come()
        {
            game.Roster.Belong(Parish.Land, [new(deer, field, Home: Parish.Land)]);
            game.Roster.Belong(Parish.Village, [new(keeper, stall), new(child, stall with { Feet = new(2, 0, 12) })]);
            game.Step();
        }

        Come();
        ActorId strays = game.Game.Ledger.Know(deer), inside = game.Game.Ledger.Know(keeper), out_ = game.Game.Ledger.Know(child);
        game.Go(strays, new(20, 0, 0));
        game.Go(inside, new(3, 0, 0));
        game.Go(out_, new(-10, 0, 0));
        Assert.Equal(("land 3,2", Parish.House, "land -1,0"), (game.PlaceOf(strays), game.PlaceOf(inside), game.PlaceOf(out_)));
        // Only the child is away from where it belongs. The other two are at home, though over an edge.
        Assert.Equal(out_, Assert.Single(game.Game.Ledger.Read().Entries).Id);
        game.Go(out_, new(10, 0, 0));
        Assert.Empty(game.Game.Ledger.Read().Entries);

        // The ground goes while they are over the edge, and comes again.
        game.Roster.LeaveAll(Parish.Land);
        game.Step();
        Assert.Empty(game.Roster.Here);
        Assert.True(game.Game.Ledger.AtHome(strays) && game.Game.Ledger.AtHome(inside));
        Assert.Empty(game.Game.Ledger.Read().Entries);
        Come();
        Assert.Equal(3, game.Roster.Here.Count);
        Assert.Equal((field, stall), (game.Roster.Where(strays), game.Roster.Where(inside)));
    }

    /// <summary>A joined house has no ground of its own, and a cellar with a space of its own has.</summary>
    [Fact]
    public void Those_in_a_joined_place_come_and_go_with_the_ground_around_it_and_those_apart_do_not()
    {
        ParishGame game = new(new Parish());
        Spot room = new(Parish.House, new(1, 0, 1)), cellar = new(Parish.Cellar, Vector3.Zero), field = new("land 9,9", Vector3.One);
        ActorId inRoom = game.Put("guard", room), below = game.Put("guard", cellar), far = game.Put("guard", field), with = game.Put("captain", field);
        game.Roster.Send(with, Whereabouts.InCompanyOf(inRoom));
        game.Roster.LeaveAll(Parish.House);
        game.Roster.LeaveAll(Parish.Village);
        // They walk out of the house before the step, but not out of the village.
        game.Go(inRoom, new(-2, 0, 0));
        game.Step();
        Assert.Equal([Presence.Away, Presence.Awake, Presence.Awake], new[] { inRoom, below, far }.Select(game.Roster.PresenceOf));
        game.Roster.LeaveAll(Parish.Land);
        game.Step();
        Assert.Equal([below], game.Roster.Here);

        game.Roster.Belong(Parish.Village, []);
        game.Step(2);
        Assert.Equal((Parish.Village, Presence.Away, Presence.Awake), (game.PlaceOf(inRoom), game.Roster.PresenceOf(far), game.Roster.PresenceOf(with)));
    }

    /// <summary>Whoever went down into their own cellar is still at home, though it is no part of the village's ground.</summary>
    [Fact]
    public void Someone_in_the_cellar_of_their_own_village_is_at_home_there()
    {
        ParishGame game = new(new Parish());
        ActorOrigin keeper = ActorOrigin.Seeded(Parish.Village, "guard");
        game.Roster.Belong(Parish.Village, [new(keeper, new(Parish.Village, new(9, 0, 12)))]);
        game.Step();
        ActorId who = game.Game.Ledger.Know(keeper);
        game.Roster.Send(who, Whereabouts.At(new(Parish.Cellar, Vector3.One)));
        game.Step();
        Assert.True(game.Game.Ledger.AtHome(who));
        game.Roster.Send(who, Whereabouts.At(new("land -1,0", Vector3.One)));
        game.Step();
        Assert.False(game.Game.Ledger.AtHome(who));
    }

    /// <summary>The bodies of a village are those in its street and in its joined houses, and not those in a cellar.</summary>
    [Fact]
    public void Clearing_the_oldest_bodies_counts_those_in_a_joined_house_and_not_those_apart()
    {
        ParishGame game = new(new Parish());
        Spot street = new(Parish.Village, new(5, 0, 5)), room = new(Parish.House, new(1, 0, 1)), cellar = new(Parish.Cellar, Vector3.Zero);
        ActorId[] died = [.. new[] { cellar, room, street, room, street }.Select(at =>
        {
            ActorId who = game.Put("child", at);
            game.Game.Harm.Hurt(who, Blow.Everything("bite"));
            game.Step();
            return who;
        })];
        game.Roster.ClearOldest(Parish.Village, 2);
        game.Step();
        Assert.Equal([died[0], died[3], died[4]], game.Roster.Here.Order());
    }

    /// <summary>Time has passed at once, and their day has taken them indoors. Joined, that is a walk across the floor like any other.</summary>
    [Fact]
    public void Someone_whose_day_has_taken_them_over_an_edge_is_there_as_soon_as_time_is_over()
    {
        Spot bed = new(Parish.House, new(4, 0, 4));
        ParishGame game = new(new Parish(), _ => new AtBed(bed));
        ActorId keeper = game.Put("guard", new Spot(Parish.Village, new(5, 0, 5)));
        Hold hold = new();
        game.Roster.Ties.Bind(keeper, hold);
        game.Roster.Jump(3600);
        Assert.Equal((bed, Presence.Awake), (game.Roster.Where(keeper), game.Roster.PresenceOf(keeper)));
        Assert.Equal([Loosening.Moved], hold.Heard);
    }

    /// <summary>
    /// A hair's breadth before an edge the one place still has them before it, and the other has rounded them onto it. They are
    /// in one of the two then, and don't change places at every step while they stand still.
    /// </summary>
    [Theory]
    [InlineData("land 0,0", 0)]
    [InlineData("land 7,0", 448)]
    [InlineData(Parish.House, 10)]
    public void Whoever_stands_right_on_an_edge_does_not_waver(string place, float corner)
    {
        List<string> told = [];
        ParishGame game = new(new Parish(village: place == Parish.House ? default : new(-5000, 0, 0)), told: [new Leaves("list", edge => told.Add(edge.Place.Name))]);
        // The scene begins right at the corner of the place, where the smallest numbers are.
        game.Game.Offset = new(-corner, 0, 0);
        ActorId who = game.Put("guard", new Spot(place, new(1, 0, 2)));
        foreach (float east in new[] { -1e-9f, -4.4e-8f, -1e-6f, 0 })
        {
            game.Roster.Walk(who, game.Roster.StandingOf(who).Feet with { X = east }, 0);
            game.Edges.Step();
            told.Clear();
            for (int i = 0; i < 5; i++) game.Edges.Step();
            Assert.Empty(told);
        }
        game.Roster.Walk(who, game.Roster.StandingOf(who).Feet with { X = -.001f }, 0);
        game.Edges.Step();
        Assert.Single(told);
    }

    [Theory]
    [MemberData(nameof(Grounds))]
    public void Neither_asking_nor_walking_over_an_edge_uses_new_memory(Ground ground)
    {
        int leaves = 0;
        Parish parish = new();
        ParishGame game = new(parish, told: [new Leaves("count", _ => leaves++), new Enters("count again", _ => leaves++)]);
        parish.Atlas.SpotFirst(Parish.Roof, static (in Spot at, out bool roof) => (roof = false, at.Feet.X > 1000).Item2);
        ActorId walker = game.Put("guard", ground switch { Ground.NoEdge => new(Parish.Village, new(5, 0, 5)), Ground.House => new(Parish.Village, new(9.95f, 0, 12)), _ => new("land 2,2", new(63.95f, 0, 1)) });
        float dark = 0;
        Pace();
        Pace();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) Pace();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(ground == Ground.NoEdge ? 0 : ground == Ground.House ? 2004 : 4008, leaves);
        Assert.True(dark >= 0);

        void Pace()
        {
            for (int way = 1; way >= -1; way -= 2)
            {
                game.Roster.Walk(walker, game.Roster.StandingOf(walker).Feet + new Vector3(.1f * way, 0, 0), 0);
                game.Edges.Step();
                Spot at = game.Roster.Where(walker)!.Value;
                dark += parish.Atlas.Ask(Parish.Dark, at);
                if (parish.Atlas.Ask(Parish.Roof, at) && parish.Atlas.Ask(Parish.Law, at) is null) throw new InvalidOperationException();
            }
        }
    }

    /// <summary>Through forty squares where nobody has been, one after another, with the squares made when the ground was loaded.</summary>
    [Fact]
    public void Walking_into_squares_where_nobody_has_been_uses_no_new_memory_where_the_ground_is_loaded()
    {
        int told = 0;
        Atlas atlas = new Parish(village: new(-5000, 0, 0)).Atlas;
        ParishGame game = new(atlas, told: [new Leaves("count", _ => told++), new Enters("count again", _ => told++)]);
        using SpatialSession session = TestOrigins.Session();
        using Stretch near = new Grounds(atlas, new TestOrigins()).Load(atlas[Parish.Land], session);
        near.Around(new Spot("land 50,7", new(32, 0, 32)), 50 * Parish.Side);
        ActorId walker = game.Put("guard", new Spot("land 1,7", new(1, 0, 1)));
        float dark = Walk(3);
        (int squares, told) = (atlas.SquareCount, 0);
        long before = GC.GetAllocatedBytesForCurrentThread();
        dark += Walk(40);
        atlas.Tidy(game.Roster);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(("land 44,7", 80, squares, 0), (game.PlaceOf(walker), told, atlas.SquareCount, dark));

        float Walk(int squares)
        {
            float all = 0;
            for (int i = 0; i < squares * 8; i++)
            {
                game.Roster.Walk(walker, game.Roster.StandingOf(walker).Feet + new Vector3(Parish.Side / 8, 0, 0), 0);
                game.Edges.Step();
                all += atlas.Ask(Parish.Dark, game.Roster.Where(walker)!.Value);
            }
            return all;
        }
    }

    /// <summary>A game with the ground asked for, and the spot at so many metres east of the edge there, as the place it is in has it.</summary>
    private static (ParishGame Game, Func<float, Spot> At) Play(Ground ground, Func<string, IMind?>? minds = null)
    {
        // The house stands far from the edges of the squares, and the square where nothing else lies.
        Parish parish = new(squares: ground == Ground.Square);
        Spot line = ground switch { Ground.House => new(Parish.Village, new(10, 0, 12)), Ground.Square => new("land 5,5", new(0, 0, 30)), _ => new(Parish.Land, new(320, 0, 350)) };
        return (new ParishGame(parish, minds), east =>
        {
            Spot spot = line with { Feet = line.Feet + new Vector3(east, 0, 0) };
            return parish.Atlas.In(parish.Atlas.At(spot).Name, spot);
        });
    }

    /// <summary>The edge is really there between them, where the case has one.</summary>
    private static void Edged(Ground ground, ParishGame game, ActorId one, ActorId other) => Assert.Equal(ground == Ground.NoEdge, game.PlaceOf(one) == game.PlaceOf(other));

    private sealed class Hold : ITie
    {
        internal List<Loosening> Heard { get; } = [];

        public bool Ends(ActorId who, Actor actor, Loosening why)
        {
            Heard.Add(why);
            return true;
        }
    }

    private sealed class AtBed(Spot bed) : IMind
    {
        public Wish Choose(Knowing knowing) => new();
        public Spot? WhereBy(in Spot last, double elapsed, double now) => bed;
    }

    /// <summary>Goes straight to its leader and stops beside them.</summary>
    private sealed class Follower(Func<ActorId> leader) : IMind
    {
        public Wish Choose(Knowing knowing)
        {
            foreach (Seen other in knowing.Others)
                if (other.Who == leader() && other.Feet - knowing.Here.Feet is var way && way.Length() > 1.5f) return new Wish(Way.Along, Vector3.Normalize(way));
            return new Wish();
        }
    }

    /// <summary>One mind for a whole herd: it drifts east and leans toward the middle of the others.</summary>
    private sealed class Grazer : IMind
    {
        internal int Fewest { get; private set; } = int.MaxValue;

        public Wish Choose(Knowing knowing)
        {
            Fewest = Math.Min(Fewest, knowing.Others.Count);
            Vector3 middle = Vector3.Zero;
            foreach (Seen other in knowing.Others) middle += other.Feet / knowing.Others.Count;
            return new Wish(Way.Along, Vector3.Normalize(Vector3.UnitX * 4 + middle - knowing.Here.Feet));
        }
    }
}
