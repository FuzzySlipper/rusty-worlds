using System.Numerics;
using Rusty.Engine.Interaction;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Handling;

/// <summary>How the view is held on to what somebody means, and when it is left alone.</summary>
public sealed class ViewHelpTests
{
    private const float Update = 1f / 60, Degree = MathF.PI / 180;
    private static readonly Shape Knob = new(new Extent(new(-.05f), new(.05f)));
    private static readonly Vector3 Ring = new(0, 1.6f, -1.5f);

    // It only slows down, and it only follows.
    private static readonly AimAssistConfig Slows = new(8 * Degree, .4f, 0, 0, 0), Follows = new(0, 1, 40 * Degree, 0, 0);
    private readonly Cottage game = new();
    private readonly ViewHelp view;

    public ViewHelpTests()
    {
        view = new(game.Pointing) { Foes = (from, beside, into) => game.Village.Strikes.InReach(game.Player, bow, from.Eyes, from.Forward, beside, who => game.Names[who] == "wolf", into) };
        game.Add("ring", Ring, Knob, 0, new Lid());
    }

    private Attack bow = new("bow", 20, .1f, .1f) { Speed = 30, Starts = .92f };

    private static PointingTuning Help(AimAssistConfig? things = null, AimAssistConfig? people = null, AimAssistConfig? foes = null) =>
        new() { Things = new() { View = things }, People = new() { View = people }, Foes = new() { View = foes } };

    /// <summary>Looks so many degrees to the left of a point.</summary>
    private void Left(float degrees, Vector3 of)
    {
        Vector3 way = of - game.Eyes;
        (float sin, float cos) = MathF.SinCos(-degrees * Degree);
        game.LookAt(game.Eyes + new Vector3(way.X * cos - way.Z * sin, way.Y, way.X * sin + way.Z * cos));
    }

    private Vector2 Turn(float right, bool active = true) => view.Turn(game.Gaze, new(right * Degree, 0), Update, active);

    [Fact]
    public void It_turns_more_slowly_the_nearer_it_comes_and_never_holds_anybody_back()
    {
        game.Pointing.Tuning = Help(things: Slows);
        float far = Toward(5), near = Toward(1);
        Assert.True(near < far && far < 1, $"{near} then {far}");
        // Away from it the view goes as fast as ever, and so it does where there is nothing.
        Left(3, Ring);
        Assert.Equal(new(-1 * Degree, 0), Turn(-1));
        Assert.Equal(1, Toward(20));

        float Toward(float degrees)
        {
            Left(degrees, Ring);
            return Turn(1).X / Degree;
        }
    }

    /// <summary>It is set for people, for things and for foes apart, and at nothing the view goes to the last digit where they turn it.</summary>
    [Fact]
    public void Each_kind_has_its_own_down_to_nothing()
    {
        game.Of(game.Put("keeper", new(2, 0, 0))).Give(new Tells(Tells.One("talk")));
        game.Put("wolf", new(-9, 0, 0));
        Vector3 keeper = new(2, .9f, 0), wolf = new(-9, .4f, 0);
        foreach ((PointingTuning tuning, string helps) in ((PointingTuning, string)[])[(Help(), ""), (Help(things: Slows), "ring"), (Help(people: Slows), "keeper"), (Help(foes: Slows), "wolf"), (Help(Slows, Slows, Slows), "ring keeper wolf")])
        {
            game.Pointing.Tuning = tuning;
            List<string> helped = [];
            foreach ((string name, Vector3 at) in ((string, Vector3)[])[("ring", Ring), ("keeper", keeper), ("wolf", wolf)])
            {
                Left(2, at);
                if (Turn(1) != new Vector2(Degree, 0)) helped.Add(name);
            }
            Assert.Equal(helps, string.Join(' ', helped));
        }
    }

    /// <summary>Someone who walks by stays in view as long as the player turns or walks. Without that, the view stands still.</summary>
    [Fact]
    public void It_follows_whoever_moves_and_only_while_they_do_something()
    {
        ActorId wolf = game.Put("wolf", new(-1, 0, -6));
        game.Pointing.Tuning = Help(foes: Follows);
        foreach (bool active in (bool[])[true, false])
        {
            Vector3 feet = new(-1, 0, -6);
            game.Walk(wolf, feet);
            game.LookAt(Middle());
            for (int i = 0; i < 90; i++)
            {
                game.Walk(wolf, feet += new Vector3(1.5f * Update, 0, 0));
                Vector2 by = Turn(0, active);
                float yaw = MathF.Atan2(game.Forward.X, -game.Forward.Z) + by.X, pitch = MathF.Asin(game.Forward.Y) + by.Y;
                game.Forward = new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));
            }
            float off = MathF.Acos(Vector3.Dot(Vector3.Normalize(Middle() - game.Eyes), game.Forward)) / Degree;
            Assert.InRange(off, active ? 0 : 15, active ? .5f : 90);
        }

        Vector3 Middle() => game.Village.Roster.StandingOf(wolf).Middle;
    }

    /// <summary>
    /// Whoever looks somebody in the face from close by has their middle far below the view. They hold on to them all the same, where
    /// they look: the view isn't drawn down to the belt.
    /// </summary>
    [Theory]
    [InlineData(1.4f, false)]
    [InlineData(2, false)]
    [InlineData(1.4f, true)]
    [InlineData(8, true)]
    public void Somebody_holds_the_view_at_the_height_they_are_looked_at(float away, bool fought)
    {
        game.Of(game.Put("keeper", new(0, 0, -away))).Give(new Tells(Tells.One("talk")));
        ViewHelp help = fought ? new(game.Pointing) { Foes = (from, beside, into) => game.Village.Strikes.InReach(game.Player, bow, from.Eyes, from.Forward, beside, who => game.Names[who] == "keeper", into) } : view;
        // At their face, at their chest, and at their legs, from which it goes up to the middle as it always did.
        foreach ((float height, bool stays) in ((float, bool)[])[(game.Eyes.Y, true), (1.2f, true), (away > 3 ? .3f : .8f, false)])
        {
            Left(4, new Vector3(0, height, -away));
            game.Pointing.Tuning = fought ? Help(foes: Slows) : Help(people: Slows);
            Vector2 slowed = help.Turn(game.Gaze, new(1 * Degree, 0), Update, active: true);
            Assert.InRange(slowed.X / Degree, .4f, .95f);
            Assert.Equal(0, slowed.Y);
            game.Pointing.Tuning = fought ? Help(foes: Follows) : Help(people: Follows);
            Vector2 follows = help.Turn(game.Gaze, Vector2.Zero, Update, active: true);
            Assert.True(follows.X > 0);
            if (stays) Assert.InRange(follows.Y / Degree, -.001f, .001f);
            else Assert.True(follows.Y > 0);
        }
    }

    /// <summary>Whoever they fight comes first. Behind a wall, out of reach of their weapon, dead or hidden nobody holds the view, and a thing doesn't either.</summary>
    [Fact]
    public void Nothing_behind_a_wall_or_out_of_reach_holds_the_view()
    {
        game.Pointing.Tuning = Help(Follows, Follows, Follows);
        ActorId wolf = game.Put("wolf", new(.5f, 0, -14));
        Vector3 middle = game.Village.Roster.StandingOf(wolf).Middle;
        Left(2, Ring);
        // The ring is straight to the right, and the wolf down to the right.
        Assert.True(Turn(0).Y < 0);
        game.Village.Walls.Add((new(-5, 0, -5), new(5, 3, -4.9f)));
        Left(2, Ring);
        Assert.True(Turn(0).X > 0);
        game.Things.Remove("ring");
        Left(2, middle);
        Assert.Equal(Vector2.Zero, Turn(0));
        game.Village.Walls.Clear();
        Assert.NotEqual(Vector2.Zero, Turn(0));
        bow = bow with { Reach = 5 };
        Assert.Equal(Vector2.Zero, Turn(0));
        bow = bow with { Reach = 20 };
        Assert.NotEqual(Vector2.Zero, Turn(0));
        game.Village.Harm.Hurt(wolf, Blow.Everything("a trap"));
        Assert.Equal(Vector2.Zero, Turn(0));

        game.Add("chest", new(0, 0, -2.6f), new Lid());
        game.LookAt(new(.2f, .5f, -2.6f));
        Assert.Equal(("chest", InHand.TooFar, Vector2.Zero), (game.Pointing.At?.Id, game.Pointing.InHand, Turn(0)));
        game.Walk(game.Player, new(0, 0, -1));
        game.LookAt(new(.2f, .5f, -2.6f));
        Assert.NotEqual(Vector2.Zero, Turn(0));
    }

    /// <summary>A swing would go through under the wall, but the eyes don't. So nothing says that a wolf is there, and what they can see has the view.</summary>
    [Fact]
    public void Whoever_only_a_blow_could_get_to_doesnt_hold_the_view()
    {
        Vector3 cup = new(0, 1.2f, -1);
        game.Add("cup", cup, Knob, 0, new Lid());
        bow = new("sword", 3, .1f, .1f);
        game.Pointing.Tuning = Help(Follows, Follows, Follows);
        Left(2, cup);
        Vector2 toCup = Turn(0);
        Assert.NotEqual(Vector2.Zero, toCup);

        Vector3 wolf = game.Village.Roster.StandingOf(game.Put("wolf", new(.2f, 0, -2.6f))).Middle;
        Vector2 toWolf = Turn(0);
        Assert.NotEqual(toCup, toWolf);
        game.Village.Walls.Add((new(-5, .7f, -1.8f), new(5, 3, -1.7f)));
        Assert.False(game.Barriers.Stops(Reaching.Blow, new(0, Hamlet.Person.Height * bow.Starts, 0), wolf));
        Assert.Equal(toCup, Turn(0));
        game.Village.Walls.Clear();
        Assert.Equal(toWolf, Turn(0));
    }

    /// <summary>The help is with looking. An arrow goes the way it was sent, past the wolf that the view is held on to.</summary>
    [Fact]
    public void No_arrow_is_bent()
    {
        game.Pointing.Tuning = Help(foes: Follows with { ShotConeRadians = 1, MaximumShotCorrectionRadians = 1 });
        game.Village.Attacks["shoot"] = bow;
        ActorId wolf = game.Put("wolf", new(0, 0, -8));
        Left(5, game.Village.Roster.StandingOf(wolf).Middle);
        Assert.NotEqual(Vector2.Zero, Turn(0));
        Vector3 way = game.Forward;
        Assert.True(game.Village.Strikes.Begin(game.Player, "shoot", way));
        while (game.Village.Strikes.Shots.Length == 0) game.Village.Strikes.Step(Update);
        Assert.InRange(Vector3.Distance(way, game.Village.Strikes.Shots[0].Way), 0, .0001f);
        for (int i = 0; i < 120; i++) game.Village.Strikes.Step(Update);
        Assert.Equal(10, game.Village.LifeOf(wolf));
    }

    [Fact]
    public void A_view_that_is_left_alone_uses_no_new_memory()
    {
        game.Put("wolf", new(0, 0, -8));
        Left(2, Ring);
        game.Pointing.Tuning = Help();
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 50; i++) Turn(1); }));
        game.Pointing.Tuning = Help(Slows, Slows, Slows);
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 50; i++) Turn(1, active: false); }));
    }
}
