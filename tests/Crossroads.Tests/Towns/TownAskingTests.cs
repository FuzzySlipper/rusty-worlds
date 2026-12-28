using System.Numerics;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Conversing;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using Xunit.Abstractions;

namespace Crossroads.Tests.Towns;

/// <summary>One asks the people of the old village what they know of a shot, from whom, and who still minds it.</summary>
public sealed class TownAskingTests(ITestOutputHelper output)
{
    /// <summary>You fire at ten. The next morning you ask each by themselves, and a week later who still minds.</summary>
    [Fact]
    public void The_next_day_each_says_what_they_saw_and_from_whom_they_have_the_rest_and_a_week_later_who_still_minds() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        game.Player = new(0, 0, 9);
        game.Step(1);
        life.Answers.Shoot(life.Player);
        game.Step(3 / TownLife.Pace);
        Days(game, 1);
        string[] knows = Each("ask"), minds = Each("mind");
        // Whoever turned away has told you nothing, so there is nothing to ask further.
        ActorId kaya = life.Answers.Find("Kaya")!.Value;
        Assert.Equal("They haven't told you anything yet.", Beside(game, kaya, "who-told")?.Why);
        string[] from = [.. life.People.Where(who => life.Feelings.TurnsAway(who) is null).Select(who => Do(game, who, "who-told"))];
        Assert.Contains(knows, one => one.Contains("I saw it. Kaya was shot. It was you.", StringComparison.Ordinal));
        Assert.Contains(knows, one => one.Contains("I heard a bang at the well. The rest I was told: Kaya was shot.", StringComparison.Ordinal));
        Assert.Contains(knows, one => one.Contains("looks away", StringComparison.Ordinal));
        Assert.Contains(knows, one => one.Contains("Kaya turns away.", StringComparison.Ordinal));
        Assert.Contains(from, one => one.Contains("From Holm, yesterday at ", StringComparison.Ordinal));
        Assert.Contains(from, one => one.Contains("It stood at the well, ", StringComparison.Ordinal));
        Assert.Contains("Kaya: \"You shot me. I haven't forgotten it.\"", minds);
        // The same question gets the same answer.
        Assert.Equal(knows, Each("ask"));
        // The player knows whom they have it from.
        foreach (string line in life.Asking.Heard()) output.WriteLine($"You know: {line}");
        Assert.Contains(life.Asking.Heard(), line => line.Contains("Told by Cora", StringComparison.Ordinal));
        Days(game, 7);
        string[] later = Each("mind");
        Assert.True(later.Count(IsMinding) is > 0 and var still && still < minds.Count(IsMinding), $"{later.Count(IsMinding)} of {minds.Count(IsMinding)} still mind it.");
        Assert.Contains(life.Inspector.Of(kaya).Lines, line => line.Line.Contains("asked by player (mind)", StringComparison.Ordinal));

        string[] Each(string verb) => [.. life.People.Select(who => Do(game, who, verb))];
        static bool IsMinding(string one) => one.Contains("I haven't forgotten it", StringComparison.Ordinal);
    });

    /// <summary>One was told of a bang, and another saw somebody shoot and hit nobody. Neither of them says that they heard it themselves and know no more.</summary>
    [Fact]
    public void Nobody_says_that_they_heard_themselves_what_they_were_told() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        life.Answers.TakesIn = false;
        string matter = life.Answers.Shoot(life.Player, null).Matter;
        ActorId[] people = [.. life.People.Where(who => who != life.Answers.Guard && life.Answers.BoldnessOf(who) >= .5).Take(3)];
        (string heard, string told, string saw) = (life.NameOf(people[0]), life.NameOf(people[1]), life.NameOf(people[2]));
        double now = TownAnswers.Seconds(life.Clock.Now);
        life.Answers.Knows.Learns(heard, new Account(matter, TownAnswers.ABang) { At = now, Sure = Sure.Fairly }, How.Heard, now);
        life.Answers.Knows.Learns(saw, new Account(matter, "somebody shot, and hit nobody") { At = now, By = "player" }, How.Saw, now);
        life.Talk.Talk.Tell(heard, told, life.Clock.Now, matter);
        Assert.Equal($"{heard}: \"I heard a bang at the well, and that is all I know.\"", Do(game, people[0], "ask"));
        Assert.Equal($"{told}: \"I wasn't there. I was told: There was a bang at the well.\"", Do(game, people[1], "ask"));
        Assert.StartsWith($"{told}: \"From {heard}, today at ", Do(game, people[1], "who-told"));
        Assert.Contains($"\"{heard} says that there was a bang at the well.\"", Do(game, people[1], "talk"));
        Assert.Equal($"{saw}: \"I saw it. Somebody shot, and hit nobody. It was you.\"", Do(game, people[2], "ask"));
        Assert.Contains("\"I saw it. Somebody shot, and hit nobody. It was you.\"", Do(game, people[2], "talk"));
    });

    [Fact]
    public void Whoever_runs_cannot_be_asked_and_whoever_is_held_up_will_not_be() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        game.Player = new(0, 0, 9);
        game.Step(1);
        Assert.Equal("You can't do that with it as it is now.", Beside(game, life.People[0], "ask")?.Why);
        life.Answers.Shoot(life.Player);
        ActorId runs = default;
        for (int i = 0; i < 200 && runs == default; i++)
        {
            game.Step(.25);
            runs = life.People.FirstOrDefault(life.IsRunning);
        }
        Assert.Equal("They run past. Talk to them, and they stop.", Beside(game, runs, "ask")?.Why);
        Assert.Null(Beside(game, runs, "talk"));
        Assert.True(life.IsHeldUp(runs));
        Assert.Contains("Not now. Let me by!", Do(game, runs, "ask"));
        // They are still held up, and not only for as long as an answer takes.
        game.Step(20);
        Assert.True(life.IsHeldUp(runs));
        // What has been asked goes on after a save, and so does whom one can ask after that.
        ActorId stands = life.People.First(who => life.Answers.IsUp(who) && !life.IsRunning(who));
        Do(game, stands, "ask");
        game.Reload();
        game.Step();
        Assert.Single(game.Life.Asking.Conversations.With(game.Life.NameOf(stands), "player"));
        Do(game, stands, "who-told");
    });

    private string Do(TownPlay game, ActorId who, string verb)
    {
        Refusal? no = Beside(game, who, verb);
        Assert.True(no is null, $"{verb} {game.Life.NameOf(who)}: {no?.Why}");
        output.WriteLine($"{verb}: {game.Life.Heard}");
        return game.Life.Heard!;
    }

    private static Refusal? Beside(TownPlay game, ActorId who, string verb)
    {
        game.Player = game.Of(who).Feet + Vector3.UnitX * .8f;
        game.Step();
        return game.Life.Uses.Begin(game.Life.Player, game.Life.NameOf(who), verb);
    }

    private static void Days(TownPlay game, int days)
    {
        game.Life.Answers.GoAway();
        game.Life.Clock.Begin("waits", (Math.Floor(game.Life.Clock.Now / 24) + days) * 24 + 10 - game.Life.Clock.Now);
        game.Life.Clock.Pass();
        game.Life.PassTo(10);
        game.Step(1);
    }
}
