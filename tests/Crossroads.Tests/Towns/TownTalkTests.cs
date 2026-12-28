using System.Numerics;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Telling;
using Xunit.Abstractions;
using Shot = Crossroads.Towns.Shot;

namespace Crossroads.Tests.Towns;

/// <summary>Word of a shot goes about in the old village: in the houses, at the well, by whoever runs for the guard, and by the notice that the guard puts up.</summary>
public sealed class TownTalkTests(ITestOutputHelper output)
{
    [Fact]
    public void The_guard_puts_up_a_notice_and_some_lie_and_some_keep_something_back() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        game.Player = new(0, 0, 9);
        game.Step(1);
        Shot shot = life.Answers.Shoot(life.Player);
        Hours(game, 1.75);
        // One who ran home from somebody who lay there is ashamed of it, and says to the player that it was only a bang. At noon whoever was hit says at home who it was, and then there is nothing left to hide.
        ActorId ashamed = life.People.First(who => life.Talk.Says(who).Contains("heard a bang", StringComparison.Ordinal) && Knows(life, who, shot).Any(one => one.Own && one.Account.Who is not null));
        Lie lie = life.Talk.Talk.Lies.First(one => one.Teller == life.NameOf(ashamed));
        Assert.Equal((shot.Number, life.NameOf(ashamed), null), (lie.Account.Happening, lie.Account.Began, lie.Account.Who));
        output.WriteLine($"{life.NameOf(ashamed)}: {life.Talk.Says(ashamed)}");
        Hours(game, 1.25);
        foreach (string line in life.Talk.Went()) output.WriteLine(line);
        Assert.Contains(All(life, shot), one => one.How == How.Told && one.Account.By == "player");
        // The guard has put up a notice, and whoever has read it knows it as well as the guard does.
        Assert.True(life.Talk.Hangs);
        Assert.Contains("It was the stranger", life.Talk.Reads());
        life.PassTo(9);
        Learned[] read = [.. All(life, shot).Where(one => one.How == How.Read && one.Since > shot.At / TownLife.Pace)];
        output.WriteLine($"{read.Length} have read it by the next morning.");
        Assert.NotEmpty(read);
        Assert.All(read, one => Assert.Equal((TownTalk.Notice, "player"), (one.From, one.Account.By)));

        // Another doesn't lie, and can be seen to keep something back.
        Assert.Contains(life.People, who => life.Talk.Says(who).Contains("looks away", StringComparison.Ordinal));

        life.Talk.TearDown();
        Assert.False(life.Talk.Hangs);
        Assert.Equal("Nothing stands there.", life.Talk.Reads());
    });

    /// <summary>If somebody tears down the notice each time, some know only that there was a shot, though it began with one who saw who fired.</summary>
    [Fact]
    public void Without_the_notice_it_loses_who_it_was_on_the_way() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        game.Player = new(0, 0, 9);
        game.Step(1);
        Shot shot = life.Answers.Shoot(life.Player);
        for (double hour = 10.25; hour < 21; hour += .25)
        {
            life.PassTo(hour);
            life.Talk.TearDown();
        }
        foreach (string line in life.Talk.Went()) output.WriteLine(line);
        Learned[] all = All(life, shot);
        Learned lost = all.First(one => one.How == How.Told && one.Account.By is null && all.Any(other => other.Account.Number == one.Account.Number && other.Account.By == "player"));
        Assert.Equal("player", Assert.Single(all, one => one.Own && one.Account.Number == lost.Account.Number).Account.By);
    });

    /// <summary>With nobody near, word goes the same ways at the same moments, however the hours are cut up.</summary>
    [Fact]
    public void Far_away_it_goes_the_same_ways_in_one_go_and_in_pieces()
    {
        List<string>[] all = [.. new[] { 30, 1.7, .11 }.Select(piece =>
        {
            List<string> went = [];
            TownPlay.Play(OldVillage.Lay(default), game =>
            {
                game.Life.BeNear(false, deferred: false);
                game.Life.PassTo(10);
                game.Life.Answers.Shoot();
                for (double left = 30; left > 1e-9; left -= piece)
                {
                    game.Life.Clock.Begin("waits", Math.Min(left, piece));
                    game.Life.Clock.Pass();
                }
                went.AddRange(game.Life.Talk.Went());
                went.Add(game.Life.Talk.Reads());
            });
            return went;
        })];
        foreach (string line in all[0]) output.WriteLine(line);
        Assert.Contains(all[0], line => line.Contains("Told by", StringComparison.Ordinal));
        Assert.Contains(all[0], line => line.Contains("Read it", StringComparison.Ordinal));
        foreach (List<string> other in all[1..])
            Assert.Null(all[0].Zip(other).Where(pair => pair.First != pair.Second).Select(pair => $"'{pair.First}' and then '{pair.Second}'").FirstOrDefault());
        Assert.All(all, went => Assert.Equal(all[0].Count, went.Count));
    }

    /// <summary>Whoever runs for the guard brings a name. If the player stands in their way, the guard comes all the same for the bang, and has none.</summary>
    [Fact]
    public void Whoever_holds_up_the_messenger_keeps_the_name_from_the_guard()
    {
        string messenger = new[] { "Joss", "Dell", "Finn", "Ada", "Lorn", "Cora", "Edda" }.First(name => Runs(name, held: null) is not null);
        output.WriteLine($"{messenger} runs for the guard.");
        Assert.Equal((messenger, "player"), Runs(messenger, held: false));
        Assert.Equal((null, null), Runs(messenger, held: true));

        // Whom the guard has it from and who it was, or null when that one doesn't run for the guard.
        (string? From, string? By)? Runs(string name, bool? held)
        {
            (string?, string?)? known = null;
            TownPlay.Play(OldVillage.Lay(default), game =>
            {
                TownLife life = game.Life;
                TownAnswers answers = life.Answers;
                life.PassTo(10);
                game.Step(1);
                (ActorId guard, ActorId runs) = (answers.Guard!.Value, answers.Find(name)!.Value);
                // Only this one has seen it, and the guard has heard it.
                answers.TakesIn = false;
                Shot shot = answers.Shoot(life.Player, life.People.First(who => who != guard && who != runs));
                double at = life.Clock.Now;
                Account seen = new(shot.Matter, "somebody was shot") { At = at / TownLife.Pace, Happening = shot.Number, Who = life.NameOf(shot.Hit!.Value), By = "player", Where = shot.Where };
                answers.Reaches(runs, answers.Knows.Learns(name, seen, How.Saw, at / TownLife.Pace), at);
                answers.Reaches(guard, answers.Knows.Learns(life.NameOf(guard), seen with { What = "a bang", Who = null, By = null }, How.Heard, at / TownLife.Pace), at);
                game.Step(5);
                if (answers.Responses.Of(runs, shot.Matter, life.Clock.Now)?.Response != TownAnswers.Fetches) return;
                known = default((string?, string?));
                if (held is null) return;
                answers.TakesIn = true;
                if (held is true)
                {
                    game.Player = game.Of(runs).Feet + Vector3.UnitX;
                    game.Step();
                    Assert.Null(life.Uses.Begin(life.Player, name, "talk"));
                    game.Step();
                    Assert.Contains("wants to get past you", life.Heard);
                    Assert.Equal("wants to get past you", answers.Shows(name));
                }
                Vector3 stood = game.Of(runs).Feet;
                game.Step(40);
                Learned[] his = Knows(life, guard, shot);
                foreach (Learned one in his) output.WriteLine($"{(held is true ? "held up" : "let run")}: {answers.Knows.Say(one)}");
                known = his.Where(one => one.How == How.Told).Select(one => (one.From, one.Account.By)).FirstOrDefault();
                // The guard comes either way.
                Assert.Equal(TownAnswers.Comes, answers.Responses.Of(guard, shot.Matter, life.Clock.Now)?.Response);
                if (held is not true) return;
                Assert.True(Vector3.Distance(game.Of(runs).Feet, stood) < .5f);
                // Talked to again they are let go.
                Assert.Null(life.Uses.Begin(life.Player, name, "talk"));
                game.Step(2);
                Assert.True(Vector3.Distance(game.Of(runs).Feet, stood) > 2);
            });
            return known;
        }
    }

    private static void Hours(TownPlay game, double hours) => game.Step(hours / TownLife.Pace);
    private static Learned[] Knows(TownLife life, ActorId who, Shot shot) => [.. life.Answers.Knows.Of(life.NameOf(who), life.Clock.Now / TownLife.Pace).Where(one => one.Account.Matter == shot.Matter)];
    private static Learned[] All(TownLife life, Shot shot) => [.. life.People.SelectMany(who => Knows(life, who, shot))];
}
