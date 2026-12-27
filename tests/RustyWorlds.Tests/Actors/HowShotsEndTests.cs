using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>A shot ends once, the game is told where, on what and why, and it is the same however fast it flies.</summary>
public sealed class HowShotsEndTests
{
    /// <summary>The ground is ready as far as this ahead.</summary>
    private const float Edge = 20.3f;

    // Where it is now. Everybody is put in their place before the ground beyond it goes.
    private float edge = float.PositiveInfinity;
    private const string Shoots = "shoot";

    /// <summary>From an arrow that takes many steps over a metre to a ball that takes the whole way in one.</summary>
    public static TheoryData<float, int> Flights => new() { { 7, 60 }, { 20, 60 }, { 60, 20 }, { 200, 60 }, { 450, 60 }, { 450, 10 }, { 3000, 60 } };

    /// <summary>What there is on the way: how far ahead somebody stands, how far ahead a wall is, and what comes of it.</summary>
    private static readonly (float? Stands, float? Wall, EndedOn On, float After)[] ways =
    [
        (null, null, EndedOn.NoGround, Edge),
        // Well before the edge, just before it, and across it with their skin on the near side.
        (12, null, EndedOn.Somebody, 11.65f),
        (19.9f, null, EndedOn.Somebody, 19.55f),
        (20.5f, null, EndedOn.Somebody, 20.15f),
        // Beyond it nobody and nothing is there for a shot, however far it goes in one step.
        (20.8f, null, EndedOn.NoGround, Edge),
        (null, 18, EndedOn.Wall, 18),
        (null, 20.2f, EndedOn.Wall, 20.2f),
        (null, 20.5f, EndedOn.NoGround, Edge),
        (19.9f, 18, EndedOn.Wall, 18),
        (19, 20.2f, EndedOn.Somebody, 18.65f),
        (20.8f, 20.5f, EndedOn.NoGround, Edge),
    ];

    [Theory]
    [MemberData(nameof(Flights))]
    public void The_same_shot_comes_to_the_same_end_at_any_speed(float speed, int steps)
    {
        foreach ((float? stands, float? wall, EndedOn on, float after) in ways)
        {
            edge = float.PositiveInfinity;
            Hamlet game = Field();
            if (wall is float at) game.Walls.Add((new(-9, 0, -at - .4f), new(9, 3, -at)));
            ActorId guard = Put(game, "guard", 0);
            ActorId? met = stands is float far ? Put(game, "captain", far) : null;
            OneWish mind = new("nothing");
            if (game.Roster.TryGet(guard, out var actor)) actor.Add<IMind>(mind);
            edge = Edge;
            ShotEnd end = Shot(game, guard, speed, 1f / steps);
            string which = $"{stands} {wall}";
            Assert.True(on == end.On, $"{which}: {end}");
            Assert.True(MathF.Abs(after + end.Shot.At.Z) < .01f && MathF.Abs(after - end.Shot.Gone) < .01f, $"{which}: {end}");
            Assert.Equal((on == EndedOn.Somebody ? met : null, on == EndedOn.Wall), (end.Who, end.Wall is not null));
            if (met is ActorId one) Assert.Equal(on == EndedOn.Somebody ? 17 : 20, game.LifeOf(one));
            // Who shot is told the same, and never of a miss when nobody knows.
            Assert.Equal(on switch { EndedOn.Somebody => NewsKind.Landed, EndedOn.NoGround => NewsKind.Lost, _ => NewsKind.Missed }, mind.Heard[^1].Kind);
            LoggedStrike logged = game.Log.Last[^1];
            Assert.Equal(on switch { EndedOn.Somebody => "", EndedOn.NoGround => WhyMissed.NoGround, _ => WhyMissed.Between }, logged.Why);
        }
    }

    [Theory]
    [InlineData(20)]
    [InlineData(450)]
    public void One_that_flies_as_far_as_it_goes_and_one_that_breaks_something_say_so(float speed)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0);
        ShotEnd end = Shot(game, guard, speed, 1f / 60);
        Assert.Equal((EndedOn.Reach, null, null, null), (end.On, end.Who, end.Thing, end.Wall));
        Assert.Equal(-40, end.Shot.At.Z, .01f);
        game.Seals.Add(new Breakable(7, new(-1, 0, -10.2f), new(1, 3, -10)));
        end = Shot(game, guard, speed, 1f / 60);
        Assert.Equal((EndedOn.Breakable, 7ul), (end.On, end.Thing!.Value.Key));
        Assert.Equal(-10 + .05f, end.Shot.At.Z, .01f);
        // It has struck already by the time that it is told.
        Assert.Equal($"{guard} struck thing 7: bow", game.Told[^1]);
    }

    /// <summary>The rules may say that somebody whom it met was missed after all. It ended there all the same.</summary>
    [Fact]
    public void One_that_somebody_turned_aside_has_still_ended_at_them()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 5);
        game.Misses = _ => "guarded";
        ShotEnd end = Shot(game, guard, 20, 1f / 60);
        Assert.Equal((EndedOn.Somebody, met, 20), (end.On, end.Who!.Value, game.LifeOf(met)));
    }

    /// <summary>A body is round. Beside its middle a shot goes further until it meets the skin, and no speed makes that another spot.</summary>
    [Theory]
    [MemberData(nameof(Flights))]
    public void A_shot_ends_at_the_skin_of_whom_it_meets(float speed, int steps)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 10, aside: .3f);
        ShotEnd end = Shot(game, guard, speed, 1f / steps);
        Assert.Equal(met, end.Who);
        Assert.Equal(10 - MathF.Sqrt(.35f * .35f - .3f * .3f), end.Shot.Gone, .001f);
        // The wall that hides the far half of them from the side doesn't come before them, and one before their skin does.
        game.Walls.Add((new(-9, 0, -9.95f), new(9, 3, -9.75f)));
        Assert.Equal(EndedOn.Wall, Shot(game, guard, speed, 1f / steps).On);
    }

    /// <summary>The ground may go from under a shot while it flies.</summary>
    [Fact]
    public void One_whose_ground_goes_while_it_flies_ends_where_it_is()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0);
        Assert.True(game.Strikes.Begin(guard, Shoots, -Vector3.UnitZ));
        for (int i = 0; i < 40; i++) game.Strikes.Step(1f / 60);
        float at = game.Strikes.Shots[0].At.Z;
        edge = 1;
        game.Strikes.Step(1f / 60);
        Assert.Equal((EndedOn.NoGround, at), (Assert.Single(game.Ended).On, game.Ended[0].Shot.At.Z));
        Assert.Equal(0, game.Strikes.Shots.Length);
    }

    /// <summary>
    /// Ground with gaps in it, as where a shot clips the corner of a stretch that isn't loaded. One that is crossed between two spots at which it is asked
    /// stops no shot, and one that lies over such a spot stops every shot at the same place.
    /// </summary>
    [Theory]
    [MemberData(nameof(Flights))]
    public void A_gap_in_the_ground_comes_to_the_same_at_any_speed(float speed, int steps)
    {
        ((float From, float To)[] Gaps, EndedOn On, float After)[] cases =
        [
            ([(20.25f, 20.75f)], EndedOn.Somebody, 21.65f),
            ([(5.1f, 5.9f), (20.02f, 20.98f)], EndedOn.Somebody, 21.65f),
            ([(20.25f, 21.1f)], EndedOn.NoGround, 20.25f),
            // Two gaps, of which the second lies over such a spot.
            ([(20.4f, 20.55f), (20.9f, 21.2f)], EndedOn.NoGround, 20.4f),
        ];
        foreach (((float From, float To)[] gaps, EndedOn on, float after) in cases)
            foreach (bool stands in (bool[])[true, false])
            {
                bool gone = false;
                Hamlet game = new() { Half = spot => gone && gaps.Any(gap => -spot.Feet.Z > gap.From && -spot.Feet.Z < gap.To) ? Ground.Elsewhere : Ground.Ready };
                ActorId guard = Put(game, "guard", 0);
                ActorId? met = stands ? Put(game, "captain", 22) : null;
                OneWish mind = new("nothing");
                if (game.Roster.TryGet(guard, out var actor)) actor.Add<IMind>(mind);
                gone = true;
                ShotEnd end = Shot(game, guard, speed, 1f / steps);
                (EndedOn whatOn, float where) = stands || on == EndedOn.NoGround ? (on, after) : (EndedOn.Reach, 40);
                string which = $"{gaps[0]} {stands}: {end}";
                Assert.True(whatOn == end.On && MathF.Abs(where - end.Shot.Gone) < .01f, which);
                if (met is ActorId one) Assert.Equal(on == EndedOn.Somebody ? 17 : 20, game.LifeOf(one));
                Assert.Equal(whatOn switch { EndedOn.Somebody => NewsKind.Landed, EndedOn.NoGround => NewsKind.Lost, _ => NewsKind.Missed }, mind.Heard[^1].Kind);
            }
    }

    /// <summary>What goes from behind a shot doesn't stop it.</summary>
    [Fact]
    public void One_that_has_left_ground_that_goes_flies_on()
    {
        float behind = 0;
        Hamlet game = new() { Half = spot => -spot.Feet.Z > 1 && -spot.Feet.Z < behind ? Ground.Elsewhere : Ground.Ready };
        ActorId guard = Put(game, "guard", 0);
        Assert.True(game.Strikes.Begin(guard, Shoots, -Vector3.UnitZ));
        for (int i = 0; i < 40; i++) game.Strikes.Step(1f / 60);
        behind = -game.Strikes.Shots[0].At.Z - .01f;
        for (int i = 0; i < 200; i++) game.Strikes.Step(1f / 60);
        Assert.Equal(EndedOn.Reach, Assert.Single(game.Ended).On);
    }

    private Hamlet Field() => new() { Half = spot => spot.Feet.Z < -edge ? Ground.Elsewhere : Ground.Ready };

    private static ActorId Put(Hamlet game, string kind, float ahead, float aside = 0)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, new Vector3(aside, 0, -ahead)));
        game.Roster.Step(game.Roster.Now);
        return who;
    }

    /// <summary>One shot straight ahead, from its beginning until long after it, and how it ended.</summary>
    private static ShotEnd Shot(Hamlet game, ActorId who, float speed, float step)
    {
        game.Ended.Clear();
        game.Log.Switch(true);
        game.Attacks[Shoots] = game.Attacks[Shoots] with { Speed = speed };
        Assert.True(game.Strikes.Begin(who, Shoots, -Vector3.UnitZ));
        for (float passed = 0; passed < 1 + 40 / speed; passed += step) game.Strikes.Step(step);
        Assert.Equal(0, game.Strikes.Shots.Length);
        return Assert.Single(game.Ended);
    }
}
