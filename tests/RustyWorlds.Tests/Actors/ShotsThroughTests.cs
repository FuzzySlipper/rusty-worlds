using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>A game may let a shot go on through what it has met. It stays one shot, and comes to the same however fast it flies and however long a step is.</summary>
public sealed class ShotsThroughTests
{
    private const string Shoots = "shoot";
    private const float Girth = .05f;

    private readonly List<ShotEnd> asked = [];

    public static TheoryData<float, int> Flights => HowShotsEndTests.Flights;

    [Theory]
    [MemberData(nameof(Flights))]
    public void Through_one_thing_it_does_less_harm_to_whoever_stands_behind(float speed, int steps)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 12);
        Seal(game, 7, 5, .3f);
        Goes(game, end => new(.4f, end.Shot.Attack.Force * .5f));
        ShotEnd end = Shot(game, guard, speed, 1f / steps);
        Assert.Equal((EndedOn.Somebody, met, .5f), (end.On, end.Who!.Value, end.Shot.Attack.Force));
        Assert.Equal(12 - .35f, end.Shot.Gone, .01f);
        Assert.Equal(20 - 5, game.LifeOf(met));
        // The game was asked where it met that, by the flight alone, and after it was told that it struck it.
        ShotEnd through = Assert.Single(asked);
        Assert.Equal((EndedOn.Breakable, 7ul, 1), (through.On, through.Thing!.Value.Key, through.Shot.Attack.Force));
        Assert.Equal(5 - Girth, through.Shot.Gone, .01f);
        Assert.Equal([$"{guard} began: bow", $"{guard} struck thing 7: bow", "asked"], game.Told.Where(told => told.Contains("bow") || told == "asked"));
        LoggedStrike logged = Assert.Single(game.Log.Last);
        Assert.Equal(["something that breaks"], logged.Through);
        Assert.Equal((1, 5), (logged.Struck.Count, logged.Struck[0].Harm));
        Assert.EndsWith("5 health, after it went through something that breaks", logged.Says);
    }

    [Theory]
    [MemberData(nameof(Flights))]
    public void Through_two_things_and_a_wall_it_is_still_one_shot(float speed, int steps)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 20);
        OneWish mind = new("nothing");
        if (game.Roster.TryGet(guard, out var actor)) actor.Add<IMind>(mind);
        Seal(game, 1, 5, .2f);
        Seal(game, 2, 6, .2f);
        // Thicker than a step of the slower ones, so that they are inside it for some steps.
        Wall(game, 10, 1.5f);
        Goes(game, end => new(end.On == EndedOn.Wall ? 1.5f : .3f, end.Shot.Attack.Force * .5f));
        ShotEnd end = Shot(game, guard, speed, 1f / steps);
        Assert.Equal([(EndedOn.Breakable, 1), (EndedOn.Breakable, .5f), (EndedOn.Wall, .25f)], asked.Select(one => (one.On, one.Shot.Attack.Force)));
        Assert.Equal(new[] { 5 - Girth, 6 - Girth, 10 }, asked.Select(one => one.Shot.Gone), new Near(.01f));
        Assert.Equal((EndedOn.Somebody, met, .125f), (end.On, end.Who!.Value, end.Shot.Attack.Force));
        Assert.Equal(20 - .35f, end.Shot.Gone, .01f);
        Assert.Equal(-end.Shot.Gone, end.Shot.At.Z, .001f);
        Assert.Equal(20 - 1.25, game.LifeOf(met));
        Assert.Equal(["something that breaks", "something that breaks", "a wall"], Assert.Single(game.Log.Last).Through);
        Assert.EndsWith(", after it went through something that breaks and a wall", game.Log.Last[0].Says);
        // Whoever shot hears of its end alone, and it cost them one shot.
        Assert.Equal([NewsKind.Began, NewsKind.Landed], mind.Heard.Select(news => news.Kind));
    }

    /// <summary>It takes as long as without them: what it goes through uses up its time, and the rest of the step is still flown.</summary>
    [Theory]
    [InlineData(.5f)]
    [InlineData(.05f)]
    [InlineData(.004f)]
    public void It_is_no_sooner_and_no_later_there(float step)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0);
        Seal(game, 1, 3, .2f);
        Wall(game, 5, 2);
        Goes(game, end => new(end.On == EndedOn.Wall ? 2 : .3f, 1));
        Assert.True(game.Strikes.Begin(guard, Shoots, -Vector3.UnitZ));
        while (game.Strikes.Shots.Length == 0) game.Strikes.Step(.1f);
        for (int i = 0; i < MathF.Round(.5f / step); i++) game.Strikes.Step(step);
        Assert.Equal(10, game.Strikes.Shots[0].Gone, .001f);
        Assert.Equal(2, asked.Count);
    }

    [Theory]
    [MemberData(nameof(Flights))]
    public void Stone_stops_it_with_what_it_has_left(float speed, int steps)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 12);
        Seal(game, 1, 5, .2f);
        Wall(game, 8, .4f);
        Goes(game, end => end.On == EndedOn.Wall ? null : new(.3f, .5f));
        ShotEnd end = Shot(game, guard, speed, 1f / steps);
        Assert.Equal((EndedOn.Wall, .5f, 2, 20), (end.On, end.Shot.Attack.Force, asked.Count, game.LifeOf(met)));
        Assert.Equal(8, end.Shot.Gone, .01f);
        Assert.NotNull(end.Wall);
    }

    /// <summary>A game may open the wall as it is asked, or answer for as little of it as one cube. Where it comes out in something solid it is asked again.</summary>
    [Theory]
    [InlineData(20, 60)]
    [InlineData(3000, 60)]
    public void It_goes_on_from_where_it_comes_out(float speed, int steps)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 12);
        Wall(game, 5, .5f);
        Goes(game, _ =>
        {
            game.Walls.Clear();
            return new(.5f, 1);
        });
        Assert.Equal((met, 1), (Shot(game, guard, speed, 1f / steps).Who!.Value, asked.Count));
        asked.Clear();
        Wall(game, 5, .5f);
        Goes(game, end => new(.2f, end.Shot.Attack.Force * .5f));
        ShotEnd end = Shot(game, guard, speed, 1f / steps);
        Assert.Equal((met, .125f), (end.Who!.Value, end.Shot.Attack.Force));
        Assert.Equal(new[] { 5, 5.205f, 5.41f }, asked.Select(one => one.Shot.Gone), new Near(.01f));
    }

    /// <summary>What can be struck is struck once by one shot, also when the game has it come out before the far side of that. Another shot strikes it again.</summary>
    [Theory]
    [MemberData(nameof(Flights))]
    public void It_strikes_nothing_twice(float speed, int steps)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 12);
        Seal(game, 1, 5, 2);
        // It stands in the first one.
        Seal(game, 2, 6, .2f);
        Goes(game, end => new(.1f, end.Shot.Attack.Force * .5f));
        for (int shot = 1; shot <= 2; shot++)
        {
            asked.Clear();
            Assert.Equal((met, .25f), Met(Shot(game, guard, speed, 1f / steps)));
            Assert.Equal([1ul, 2ul], asked.Select(one => one.Thing!.Value.Key));
            Assert.Equal(2 * shot, game.Told.Count(told => told.Contains("struck thing")));
        }

        static (ActorId, float) Met(ShotEnd end) => (end.Who!.Value, end.Shot.Attack.Force);
    }

    [Theory]
    [InlineData(20, 60)]
    [InlineData(3000, 60)]
    public void It_goes_through_so_many_things_at_most(float speed, int steps)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0);
        Wall(game, 5, 3);
        Goes(game, _ => new(1e-6f, 1));
        ShotEnd end = Shot(game, guard, speed, 1f / steps);
        Assert.Equal((EndedOn.Wall, 32), (end.On, asked.Count));
        Assert.Equal(5, end.Shot.Gone, .2f);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(float.NaN, 1)]
    [InlineData(float.PositiveInfinity, 1)]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    [InlineData(1, float.NaN)]
    [InlineData(1, float.PositiveInfinity)]
    public void An_answer_that_is_none_is_refused(float comesOut, float force)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0);
        Wall(game, 5, .4f);
        Goes(game, _ => new(comesOut, force));
        Assert.Contains("\"bow\"", Assert.Throws<InvalidOperationException>(() => Shot(game, guard, 20, 1f / 60)).Message);
    }

    /// <summary>Nobody knows what it would meet where the ground isn't ready, and that is so inside a wall too.</summary>
    [Theory]
    [MemberData(nameof(Flights))]
    public void It_ends_where_the_ground_is_not_ready(float speed, int steps)
    {
        ((float From, float To) Gap, float After)[] cases = [((20.3f, 99), 20.3f), ((20.6f, 20.9f), 20.805f)];
        foreach (((float From, float To) gap, float after) in cases)
        {
            bool gone = false;
            Hamlet game = Field(spot => gone && -spot.Feet.Z > gap.From && -spot.Feet.Z < gap.To ? Ground.Elsewhere : Ground.Ready);
            ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 24);
            gone = true;
            Wall(game, 19.8f, 1);
            Goes(game, _ => new(1, 1));
            ShotEnd end = Shot(game, guard, speed, 1f / steps);
            Assert.Equal((EndedOn.NoGround, 20), (end.On, game.LifeOf(met)));
            Assert.Equal(after, end.Shot.Gone, .01f);
            Assert.Contains("nobody knows", game.Log.Last[^1].Says);
        }
    }

    [Theory]
    [MemberData(nameof(Flights))]
    public void It_ends_as_far_as_it_flies_and_be_it_in_a_wall(float speed, int steps)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0);
        Wall(game, 39, 3);
        Goes(game, _ => new(3, 1));
        ShotEnd end = Shot(game, guard, speed, 1f / steps);
        Assert.Equal((EndedOn.Reach, 1), (end.On, asked.Count));
        Assert.Equal(40, end.Shot.Gone, .01f);
    }

    /// <summary>Whoever only wants to know what it would meet changes nothing, also for one that is inside a wall just now.</summary>
    [Fact]
    public void Nobody_but_the_flight_asks()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 12);
        Wall(game, 5, 2);
        Goes(game, _ => new(2, 1));
        Attack bow = game.Attacks[Shoots];
        Assert.Equal((null, 5), Rounded(game.Strikes.Meets(new Shot(guard, bow, Hamlet.Gate, new(0, .9f, 0), -Vector3.UnitZ, 0), 30)));
        game.Strikes.InReach(guard, bow, new(0, 1.5f, 0), -Vector3.UnitZ, 1, _ => true, []);
        game.Strikes.Ahead(guard, bow, -Vector3.UnitZ);
        Assert.Empty(asked);
        Assert.True(game.Strikes.Begin(guard, Shoots, -Vector3.UnitZ));
        while (game.Strikes.Shots.Length == 0 || game.Strikes.Shots[0].Gone < 6) game.Strikes.Step(1f / 60);
        Shot inside = game.Strikes.Shots[0];
        Assert.Null(game.Strikes.Meets(inside, .5f));
        Assert.Equal((met, MathF.Round(11.65f - inside.Gone, 2)), Rounded(game.Strikes.Meets(inside, 20)));
        Assert.Single(asked);

        static (ActorId?, float) Rounded(Meeting? meets) => (meets!.Value.Who, MathF.Round(meets.Value.After, 2));
    }

    /// <summary>What is left of its force is left of its push too.</summary>
    [Fact]
    public void It_pushes_less()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0);
        Put(game, "captain", 12);
        float pushed = 0;
        game.Steps = new();
        game.AsksGuard = (ref Impact<BlowAt> hit) => pushed = hit.Push;
        game.Attacks[Shoots] = game.Attacks[Shoots] with { Push = 2 };
        Wall(game, 5, .4f);
        Goes(game, _ => new(.4f, .25f));
        Shot(game, guard, 20, 1f / 60);
        Assert.Equal(.5f, pushed);
    }

    /// <summary>On the Engine's own collision, with an answer that is just as thick as the wall: it comes out behind it, and doesn't meet the back of it.</summary>
    [Theory]
    [MemberData(nameof(Flights))]
    public void It_leaves_a_wall_of_the_Engine_behind(float speed, int steps) => Bed.Run([new(new(-8, 0, -5.4f), new(8, 3, -5)), new(new(-8, 0, -9.1f), new(8, 3, -9))], bed =>
    {
        Hamlet game = new(barriers: new Barriers(bed.Engine.Spatial, bed.Session));
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 12);
        foreach (Vector3 aim in (Vector3[])[-Vector3.UnitZ, Vector3.Normalize(new(.02f, .01f, -1))])
        {
            asked.Clear();
            Goes(game, end => new((end.Shot.Gone < 7 ? .4f : .1f) / -end.Shot.Way.Z, 1));
            ShotEnd end = Shot(game, guard, speed, 1f / steps, aim);
            Assert.Equal((met, 2), (end.Who, asked.Count));
        }
    });

    private Hamlet Field(Func<Spot, Ground>? ground = null) => new() { Half = ground ?? (_ => Ground.Ready), HarmOf = static attack => 10 * attack.Force };

    private void Goes(Hamlet game, Func<ShotEnd, GoesOn?> how) => game.GoesThrough = end =>
    {
        asked.Add(end);
        game.Told.Add("asked");
        return how(end);
    };

    private static void Seal(Hamlet game, ulong key, float ahead, float thick) => game.Seals.Add(new Breakable(key, new(-1, 0, -ahead - thick), new(1, 3, -ahead)));
    private static void Wall(Hamlet game, float ahead, float thick) => game.Walls.Add((new(-9, 0, -ahead - thick), new(9, 3, -ahead)));

    private static ActorId Put(Hamlet game, string kind, float ahead)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, new Vector3(0, 0, -ahead)));
        game.Roster.Step(game.Roster.Now);
        return who;
    }

    /// <summary>One shot, from its beginning until long after it, and how it ended.</summary>
    private static ShotEnd Shot(Hamlet game, ActorId who, float speed, float step, Vector3? aim = null)
    {
        game.Ended.Clear();
        game.Log.Switch(true);
        game.Attacks[Shoots] = game.Attacks[Shoots] with { Speed = speed };
        Assert.True(game.Strikes.Begin(who, Shoots, aim ?? -Vector3.UnitZ));
        for (float passed = 0; passed < 1 + 40 / speed; passed += step) game.Strikes.Step(step);
        Assert.Equal(0, game.Strikes.Shots.Length);
        return Assert.Single(game.Ended);
    }

    private sealed class Near(float by) : IEqualityComparer<float>
    {
        public bool Equals(float one, float other) => MathF.Abs(one - other) <= by;
        public int GetHashCode(float one) => 0;
    }
}
