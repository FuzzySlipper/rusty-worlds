using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Time;

/// <summary>How the clock meets the roster: whoever is here is told of every stretch, and set where their day has taken them once.</summary>
public sealed class PeopleTests
{
    [Fact]
    public void People_are_caught_up_at_every_moment_of_the_night_and_placed_once_by_all_of_it()
    {
        Stroller stroller = new();
        Hamlet game = new() { MindOf = _ => stroller };
        ActorId guard = game.PutGuard();
        List<double> seen = [];
        Clock clock = Follow(game, () => seen.Add(game.Roster.Now));
        clock.Begin("sleep", 8);
        while (clock.Pass(.75) == Passing.GoesOn) Assert.Equal(Hamlet.Post.Feet, game.Roster.StandingOf(guard).Feet);
        // It was stopped at three, and seen to stand where three hours had taken them. Then five more.
        Assert.Equal(3, clock.Now);
        Assert.Equal([3.0], stroller.Asked);
        Assert.Equal(Hamlet.Post.Feet + 3 * Vector3.UnitX, game.Roster.StandingOf(guard).Feet);
        clock.Pass();
        Assert.Equal([3.0, 5.0], stroller.Asked);
        Assert.Equal(Hamlet.Post.Feet + 8 * Vector3.UnitX, game.Roster.StandingOf(guard).Feet);
        // What was due found the roster's clock at that moment.
        Assert.Equal([3.0], seen);
        Assert.Equal(8, game.Told.Where(line => line.Contains("caught up")).Sum(line => double.Parse(line.Split(' ')[^2], System.Globalization.CultureInfo.InvariantCulture)), 9);
    }

    [Fact]
    public void In_play_only_those_awake_live_through_the_time_and_what_is_due_in_a_step_has_its_own_moment()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        game.Roster.Sleep(guard);
        game.Roster.Step(0);
        game.Told.Clear();
        List<double> seen = [];
        Clock clock = Follow(game, () => seen.Add(game.Roster.Now));
        for (int i = 0; i < 8; i++)
        {
            Assert.True(clock.Step(.4));
            game.Roster.Step(clock.Now);
        }
        Assert.Equal([3.0], seen);
        // Nobody who sleeps costs anything until they wake, and then all of it is made up at once.
        Assert.Empty(game.Told);
        game.Roster.Wake(guard);
        game.Roster.Step(clock.Now);
        Assert.Equal([$"{guard} caught up {clock.Now} here"], game.Told);
    }

    /// <summary>Someone asleep who is looked at in between has still been away from their day for all of it.</summary>
    [Fact]
    public void Someone_looked_at_while_they_slept_is_placed_by_all_the_time_they_slept()
    {
        Stroller stroller = new();
        Hamlet game = new() { MindOf = _ => stroller };
        ActorId guard = game.PutGuard();
        game.Roster.Sleep(guard);
        game.Roster.Step(0);
        game.Roster.Step(2);
        game.Roster.Visit(guard).Dispose();
        game.Roster.Step(3);
        game.Roster.Wake(guard);
        game.Roster.Step(3);
        Assert.Equal([3.0], stroller.Asked);
    }

    /// <summary>The three lines a game needs for its people.</summary>
    private static Clock Follow(Hamlet game, Action atThree)
    {
        double? visit = 3;
        Clock clock = null!;
        clock = new Clock(new Quiet(),
        [
            new Steady("people", stretch => { if (stretch.Doing is null) game.Roster.Lived(stretch.To); else game.Roster.Pass(stretch.To); }),
            new Due("visitor", () => visit, _ => { visit = null; atThree(); clock.Interrupt("visitor", "Someone comes."); }),
            new AtAStop("people", _ => game.Roster.Place()),
        ], game.Roster.Now);
        return clock;
    }

    private sealed class Quiet : ITimeRules;

    /// <summary>Goes a metre an hour, and remembers for how long it was asked about.</summary>
    private sealed class Stroller : IMind
    {
        internal List<double> Asked { get; } = [];
        public Wish Choose(Knowing knowing) => new();

        public Spot? WhereBy(in Spot last, double elapsed, double now)
        {
            Asked.Add(elapsed);
            return last with { Feet = last.Feet + (float)elapsed * Vector3.UnitX };
        }
    }
}
