using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Tests.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>What is thrown with a fuse: when it leaves the hand, how it flies and rolls, and when it goes off. On the Engine's own floor and walls where it touches any.</summary>
public sealed class FuseTests
{
    private const string Throws = "throw";
    private static readonly JsonSerializerOptions Whole = new() { IncludeFields = true };

    /// <summary>It is taken from them as it leaves the hand. Whoever is made to stagger before that has lost nothing but the time.</summary>
    [Fact]
    public void It_leaves_the_hand_at_its_moment_and_not_before()
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field();
        ActorId who = Throwing(game, powder);
        int taken = 0;
        game.LetsGo = _ => ++taken > 0;
        Assert.True(game.Strikes.Begin(who, Throws, -Vector3.UnitZ));
        for (int i = 0; i < 29; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal((0, 0), (taken, game.Blasts!.Lit.Length));
        game.Roster.TryGet(who, out var actor);
        Assert.True(actor!.Get<Doing>().Takes(HitDoes.Stagger, default, new()));
        for (int i = 0; i < 60; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal((0, 0), (taken, game.Blasts.Lit.Length));
        Assert.True(game.Strikes.Begin(who, Throws, -Vector3.UnitZ));
        for (int i = 0; i < 31; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal((1, 1, 0), (taken, game.Blasts.Lit.Length, game.Strikes.Shots.Length));
        Assert.Equal((who, 2f), (game.Blasts.Lit[0].By, MathF.Round(game.Blasts.Lit[0].Fuse, 1)));
        // With none left in the pack the arm goes through the motion, and nothing flies.
        game.LetsGo = _ => false;
        for (int i = 0; i < 60; i++) game.Strikes.Step(1 / 60f);
        Assert.True(game.Strikes.Begin(who, Throws, -Vector3.UnitZ));
        for (int i = 0; i < 40; i++) game.Strikes.Step(1 / 60f);
        Assert.Single(game.Blasts.Lit.ToArray());
    }

    /// <summary>Over a floor, against a wall and back, until it lies still on its skin. Long steps and short ones bring it to the same spot.</summary>
    [Fact]
    public void It_bounces_off_a_wall_rolls_and_lies_still_however_long_a_step_is() => Bed.Run([new(new(-8, 0, -6.4f), new(8, 3, -6))], bed =>
    {
        List<Vector3> ends = [];
        foreach (int steps in (int[])[30, 60, 144])
        {
            (Hamlet game, BlastTests.Powder powder) = BlastTests.Field(new Barriers(bed.Engine.Spatial, bed.Session));
            Lights(game, powder, new(0, 1.5f, 0), new(.5f, 2, -9), fuse: 8);
            float nearest = 0, highest = 0;
            for (int i = 0; i < 6 * steps; i++)
            {
                game.Strikes.Step(1f / steps);
                Lit one = game.Blasts!.Lit[0];
                Assert.InRange(one.At.Y, .055f, 3);
                (nearest, highest) = (MathF.Min(nearest, one.At.Z), MathF.Max(highest, one.At.Y));
            }
            Assert.InRange(nearest, -5.95f, -5.7f);
            Assert.True(highest > 1.6f);
            Assert.Equal((default, .06f), (game.Blasts!.Lit[0].Going, MathF.Round(game.Blasts.Lit[0].At.Y, 3)));
            ends.Add(game.Blasts.Lit[0].At);
        }
        Assert.True(ends[0].Z > -5.7f, "It came back from the wall.");
        Assert.Equal(ends[0], ends[1], new BlastTests.Close(.001f));
        Assert.Equal(ends[0], ends[2], new BlastTests.Close(.02f));
    });

    /// <summary>When its time is up it goes off where it is, and not before.</summary>
    [Fact]
    public void It_goes_off_when_its_time_is_up()
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field();
        ActorId by = BlastTests.Put(game, 0, 9), met = BlastTests.Put(game, 0, -2);
        game.Walls.Add((new(-9, -1, -9), new(9, 0, 20)));
        Assert.True(game.Blasts!.Lights(new Lit(powder.Barrel, Hamlet.Gate, new(0, .06f, 0), by) { Fuse = 1 }));
        for (int i = 0; i < 59; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal(0, powder.Over);
        game.Strikes.Step(1 / 60f);
        Assert.Equal((1, 0), (powder.Over, game.Blasts.Lit.Length));
        Assert.True(game.LifeOf(met) < 20);
        Assert.Equal(by, powder.Went[0].By);
    }

    /// <summary>One can light it and wait. Thrown then, it has less time left, and if one waits too long it goes off in the hand.</summary>
    [Fact]
    public void It_burns_in_the_hand_too()
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field();
        ActorId who = Throwing(game, powder);
        Assert.True(game.Blasts!.Lights(who, powder.Barrel));
        Assert.False(game.Blasts.Lights(who, powder.Barrel));
        for (int i = 0; i < 60; i++) game.Strikes.Step(1 / 60f);
        Assert.True(game.Strikes.Begin(who, Throws, -Vector3.UnitZ));
        for (int i = 0; i < 31; i++) game.Strikes.Step(1 / 60f);
        Lit flies = Assert.Single(game.Blasts.Lit.ToArray());
        Assert.Null(flies.Holder);
        Assert.Equal(.5f, flies.Fuse, .05f);
        for (int i = 0; i < 100; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal((1, 20), (powder.Over, game.LifeOf(who)));
        Assert.True(game.Blasts.Lights(who, powder.Barrel));
        for (int i = 0; i < 121; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal(2, powder.Over);
        Assert.Equal(11, game.LifeOf(who), 1.0);
    }

    /// <summary>Whoever dies with a lit one in their hand lets it fall, and it is still theirs.</summary>
    [Fact]
    public void The_dead_let_it_fall()
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field();
        ActorId who = Throwing(game, powder);
        game.Walls.Add((new(-9, -1, -9), new(9, 0, 9)));
        game.Blasts!.Lights(who, powder.Barrel);
        game.Strikes.Step(.1f);
        Assert.True(game.Blasts.Lit[0].At.Y > 1);
        game.Harm.Hurt(who, Blow.Everything("a stone"));
        for (int i = 0; i < 90; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal((null, who, .06f), (game.Blasts.Lit[0].Holder, game.Blasts.Lit[0].By, MathF.Round(game.Blasts.Lit[0].At.Y, 2)));
        for (int i = 0; i < 40; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal((1, who), (powder.Over, powder.Went[0].By));
    }

    /// <summary>A save in the middle of its flight changes nothing about where and when it goes off.</summary>
    [Fact]
    public void It_goes_on_from_a_save()
    {
        Vector3 straight = Ends(saves: false);
        Assert.Equal(straight, Ends(saves: true));

        static Vector3 Ends(bool saves)
        {
            (Hamlet game, BlastTests.Powder powder) = Floor();
            Lights(game, powder, new(0, 1.5f, 0), new(1, 3, -5), fuse: 2);
            for (int i = 0; i < 40; i++) game.Strikes.Step(1 / 60f);
            if (saves)
            {
                string text = JsonSerializer.Serialize(game.Blasts!.Save(), Whole);
                (game, powder) = Floor();
                game.Blasts!.Restore(JsonSerializer.Deserialize<LitState[]>(text, Whole)!, name => name == powder.Barrel.Name ? powder.Barrel : throw new KeyNotFoundException(name));
            }
            for (int i = 0; i < 79; i++) game.Strikes.Step(1 / 60f);
            Assert.Equal(0, powder.Over);
            for (int i = 0; i < 2; i++) game.Strikes.Step(1 / 60f);
            return Assert.Single(powder.Went).At;
        }

        static (Hamlet, BlastTests.Powder) Floor()
        {
            (Hamlet game, BlastTests.Powder powder) = BlastTests.Field();
            game.Walls.Add((new(-20, -1, -20), new(20, 0, 20)));
            return (game, powder);
        }
    }

    /// <summary>A game's loose crates are nowhere among the walls. It says itself where one stands.</summary>
    [Fact]
    public void The_game_says_what_else_it_bounces_off()
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field();
        powder.Crate = 3;
        Lights(game, powder, new(0, 10, 0), new(0, 0, -6), fuse: 2);
        for (int i = 0; i < 60; i++) game.Strikes.Step(1 / 60f);
        Assert.InRange(game.Blasts!.Lit[0].At.Z, -2.95f, 0);
        Assert.True(game.Blasts.Lit[0].Going.Z > 0);
    }

    /// <summary>Whoever it would reach is told of it once, whoever threw it too. Not whoever is behind a wall, until they come out.</summary>
    [Fact]
    public void Those_near_it_are_told()
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field();
        Dictionary<ActorId, OneWish> minds = [];
        ActorId by = Minded(0, 2), near = Minded(2, 0), behind = Minded(0, -2), far = Minded(9, 0);
        game.Walls.Add((new(-9, -1, -9), new(12, 0, 9)));
        game.Walls.Add((new(-1, 0, -1.4f), new(1, 3, -1.2f)));
        Lights(game, powder, new(0, .06f, 0), default, fuse: 2, by);
        for (int i = 0; i < 30; i++) game.Strikes.Step(1 / 60f);
        News told = Assert.Single(minds[near].Heard);
        Assert.Equal((NewsKind.AboutToGoOff, by), (told.Kind, told.Who));
        Assert.Equal(new Vector3(0, .06f, 0), told.Where!.Value, new BlastTests.Close(.001f));
        Assert.Single(minds[by].Heard);
        Assert.Empty(minds[behind].Heard);
        Assert.Empty(minds[far].Heard);
        game.Roster.Walk(behind, new(-2.5f, 0, -1), 0);
        for (int i = 0; i < 30; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal((1, 1), (minds[behind].Heard.Count, minds[near].Heard.Count));

        ActorId Minded(float x, float z)
        {
            ActorId who = BlastTests.Put(game, x, z);
            game.Roster.TryGet(who, out var actor);
            actor!.Add<IMind>(minds[who] = new("nothing"));
            return who;
        }
    }

    /// <summary>Many of them in the air at once take no new memory, once the lists have room.</summary>
    [Fact]
    public void Flying_takes_no_new_memory() => Bed.Run([], bed =>
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field(new Barriers(bed.Engine.Spatial, bed.Session));
        for (int i = 0; i < 20; i++)
        {
            BlastTests.Put(game, i - 10, 3);
            Lights(game, powder, new(i - 10, 2, 0), new(0, 3, -2), fuse: 9);
        }
        game.Strikes.Step(.1f);
        Assert.Equal(0, Memory.Least(20, () => game.Strikes.Step(1 / 60f)));
    });

    /// <summary>To tell a hundred people takes no new memory either, once there has been a fuse that so many heard of. Every round tells all of them anew.</summary>
    [Fact]
    public void Telling_a_crowd_takes_no_new_memory() => Bed.Run([], bed =>
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field(new Barriers(bed.Engine.Spatial, bed.Session));
        Counts counts = new();
        for (int i = 0; i < 100; i++)
        {
            game.Roster.TryGet(BlastTests.Put(game, i % 10 * .4f - 1.8f, i / 10 * .4f - 1.8f), out var actor);
            actor!.Add<IMind>(counts);
        }
        int rounds = 0;
        Assert.Equal(0, Memory.Least(8, () =>
        {
            rounds++;
            for (int i = 0; i < 2; i++) Lights(game, powder, new(i, 2.5f, 0), default, fuse: 9);
            for (int i = 0; i < 15; i++) game.Strikes.Step(1 / 60f);
            game.Blasts!.Restore([], static _ => throw new InvalidOperationException());
        }));
        Assert.Equal(200 * rounds, counts.Heard);
    });

    private sealed class Counts : IMind
    {
        internal int Heard { get; private set; }
        public Wish Choose(Knowing knowing) => default;
        public void Told(in News news) => Heard += news.Kind == NewsKind.AboutToGoOff ? 1 : 0;
    }

    private static ActorId Throwing(Hamlet game, BlastTests.Powder powder)
    {
        game.Attacks[Throws] = new Attack("throws a barrel", 15, .5f, .2f) { Speed = 8, Lift = 2, Throws = powder.Barrel };
        return BlastTests.Put(game, 0, 0);
    }

    private static void Lights(Hamlet game, BlastTests.Powder powder, Vector3 at, Vector3 going, float fuse, ActorId? by = null) =>
        game.Blasts!.Lights(new Lit(powder.Barrel, Hamlet.Gate, at, by) { Going = going, Fuse = fuse });
}
