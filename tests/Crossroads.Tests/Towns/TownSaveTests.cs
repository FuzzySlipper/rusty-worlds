using System.Diagnostics;
using System.Numerics;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using Xunit.Abstractions;
using Shot = Crossroads.Towns.Shot;

namespace Crossroads.Tests.Towns;

/// <summary>A village is saved in the middle of what has happened there, and goes on from that.</summary>
public sealed class TownSaveTests(ITestOutputHelper output)
{
    /// <summary>With nobody near, a village that is saved and loaded goes on line by line like one that isn't: while they run, before the guard has come, while they talk at noon, in the evening and at night.</summary>
    [Fact]
    public void Far_away_it_goes_on_like_one_that_was_never_saved()
    {
        double[] all = [.01, .04, .1, .3, 1.1, 2.2, 2.6, 8, 14, 21, 26, 40];
        List<string> once = Lines([]);
        foreach (string line in once) output.WriteLine(line);
        Assert.Contains(once, line => line.Contains("Read it", StringComparison.Ordinal));
        foreach (double[] saves in (double[][])[.. all.Select(at => new[] { at }), all])
        {
            List<string> other = Lines(saves);
            string? first = once.Zip(other).Where(pair => pair.First != pair.Second).Select(pair => $"'{pair.First}' and then '{pair.Second}'").FirstOrDefault();
            Assert.True(first is null, $"Saved {string.Join(", ", saves)} hours after the shot: {first}");
            Assert.Equal(once.Count, other.Count);
        }

        static List<string> Lines(double[] saves)
        {
            List<string> lines = [];
            TownPlay.Play(OldVillage.Lay(default), game =>
            {
                game.Life.BeNear(false, deferred: false);
                game.Life.PassTo(10);
                game.Life.Answers.Shoot();
                double from = game.Life.Clock.Now;
                foreach (double at in (double[])[.. saves, 50])
                {
                    game.Life.Clock.Begin("waits", from + at - game.Life.Clock.Now);
                    game.Life.Clock.Pass();
                    if (at < 50) game.Reload();
                }
                lines.AddRange(game.Life.Happened.Last.Select(one => $"{one}"));
                lines.AddRange(game.Life.Answers.Tells());
                lines.AddRange(game.Life.Talk.Went());
                lines.Add(game.Life.Talk.Reads());
                lines.AddRange(game.Life.People.Select(who => $"{game.Life.Answer(who)} {game.Life.Talk.Says(who)}"));
            });
            return lines;
        }
    }

    /// <summary>Near the player everybody is where they were, whoever runs runs on, and all of them have decided the same in the end.</summary>
    [Theory]
    [InlineData(.5)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(30)]
    [InlineData(130)]
    public void Near_the_player_they_stand_where_they_stood_and_do_the_same(double seconds)
    {
        string[] once = Decided(reload: false), other = Decided(reload: true);
        foreach (string line in once) output.WriteLine(line);
        Assert.Null(once.Zip(other).Where(pair => pair.First != pair.Second).Select(pair => $"'{pair.First}' and then '{pair.Second}'").FirstOrDefault());
        Assert.Equal(once.Length, other.Length);

        string[] Decided(bool reload)
        {
            string[] all = [];
            TownPlay.Play(OldVillage.Lay(default), game =>
            {
                game.Life.PassTo(10);
                game.Player = new(0, 0, 9);
                game.Step(1);
                Shot shot = game.Life.Answers.Shoot(game.Life.Player);
                game.Step(seconds);
                Vector3[] stood = [.. game.Life.People.Select(who => game.Of(who).Feet)];
                if (reload) game.Reload();
                game.Step();
                foreach ((ActorId who, Vector3 feet) in game.Life.People.Zip(stood))
                    Assert.True(Vector3.Distance(game.Of(who).Feet, feet) <= TownAnswers.Runs * TownPlay.Seconds * 2 + .01f, $"{game.Life.NameOf(who)} stood at {feet} and is at {game.Of(who).Feet}.");
                game.Step(240);
                // A step more or less on the way is nothing, so it goes without the moments.
                all = [.. game.Life.Answers.Responses.To(shot.Matter, game.Life.Clock.Now).OrderBy(one => one.Who).Select(one => $"{game.Life.NameOf(one.Who)}: {one.Response ?? "nothing"}, having {one.By.How} {one.By.Account.What} by {one.By.Account.By}"),
                    .. game.Life.People.Select(who => $"{game.Life.NameOf(who)} {(game.Life.Answers.IsUp(who) ? "is up" : "lies there")}"), game.Life.Talk.Reads()];
            });
            return all;
        }
    }

    [Fact]
    public void What_was_done_to_the_village_and_whoever_is_held_up_stay_so() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.PassTo(10);
        int burnt = game.Life.Laid!.Houses[2].Number;
        game.Life.Burn(burnt, true);
        game.Life.Shut(true);
        game.Player = new(0, 0, 9);
        game.Step(1);
        Shot shot = game.Life.Answers.Shoot(game.Life.Player);
        ActorId? runs = null;
        for (int i = 0; i < 400 && runs is null; i++)
        {
            game.Step();
            runs = game.Life.People.Where(who => game.Life.Answers.Shows(game.Life.NameOf(who)) is "runs").Select(who => (ActorId?)who).FirstOrDefault();
        }
        string name = game.Life.NameOf(runs!.Value);
        game.Player = game.Of(runs.Value).Feet + Vector3.UnitX;
        game.Step();
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, name, "talk"));
        game.Step();
        string heard = game.Life.Heard!;
        Vector3 stood = game.Of(runs.Value).Feet;
        game.Reload();
        game.Step(5);
        Assert.Equal((heard, "wants to get past you"), (game.Life.Heard, game.Life.Answers.Shows(name)));
        Assert.True(Vector3.Distance(stood, game.Of(runs.Value).Feet) < .1f);
        Assert.True(game.Life.IsBurnt(burnt) && game.Life.IsShut);
        Assert.False(game.Life.Answers.IsUp(shot.Hit!.Value));
        // Once they are let go, they run on.
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, name, "talk"));
        game.Step(2);
        Assert.True(Vector3.Distance(stood, game.Of(runs.Value).Feet) > 2);

        // The notice hangs there, and can be torn down.
        game.Life.PassTo(12.5);
        Assert.True(game.Life.Talk.Hangs);
        string reads = game.Life.Talk.Reads();
        game.Reload();
        Assert.True(game.Life.Talk.Hangs);
        Assert.Equal(reads, game.Life.Talk.Reads());
        game.Life.Talk.TearDown();
        game.Reload();
        Assert.False(game.Life.Talk.Hangs);

        for (int i = 0; i < 20; i++) game.Written();
        long began = Stopwatch.GetTimestamp();
        string text = game.Written();
        output.WriteLine($"A save of {text.Length / 1024f:0} KB takes {Stopwatch.GetElapsedTime(began).TotalMilliseconds:0.00} ms.");
    });
}
