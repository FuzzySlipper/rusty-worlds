using System.Text.Json.Nodes;
using Crossroads.Saving;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Minding;
using RustyWorlds.Noticing;
using Xunit.Abstractions;
using Shot = Crossroads.Towns.Shot;

namespace Crossroads.Tests.Towns;

/// <summary>What the people of the old village hold against whoever has fired, from when they know who it was, and what one can do about it.</summary>
public sealed class TownFeelingsTests(ITestOutputHelper output)
{
    [Fact]
    public void Whoever_knows_minds_it_those_of_the_house_the_most_and_whoever_does_not_know_does_not() => Play(game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        game.Step(1);
        (Shot shot, string hit, string kin, string neighbour) = Fired(life);
        double at = life.Clock.Now;
        Assert.Empty(life.Feelings.Tells());
        foreach (string who in (string[])[hit, kin, neighbour]) Told(life, who, shot, "player", at);
        foreach (string line in life.Feelings.Tells()) output.WriteLine(line);
        double[] liking = [.. new[] { hit, kin, neighbour }.Select(who => life.Feelings.Feelings.Of(who, "player", at).Liking)];
        Assert.Equal([-8, -6, -3], liking);
        Assert.Equal([hit, kin], Against(life).Order().Order(Comparer<string>.Create((a, b) => (a == kin).CompareTo(b == kin))));
        Assert.Equal(3, life.Feelings.Tells().Count());
        // The next day only the neighbours mind it less, a week later not at all, and whoever was hit never forgets it.
        Days(life, 7);
        Assert.Empty(life.Feelings.Feelings.Why(neighbour, "player", life.Clock.Now));
        Assert.Equal([hit], Against(life));
        Assert.Equal("you shot me", Assert.Single(life.Feelings.Feelings.Why(hit, "player", life.Clock.Now)).What);
        string told = string.Join('\n', life.Inspector.Of(life.Answers.Find(hit)!.Value).Lines.Select(line => line.Line));
        output.WriteLine(told);
        Assert.Contains("about player: liking -8", told);
        Assert.Contains("you shot me, from Edda, since day 1, 10:00", told);
    });

    [Fact]
    public void Whoever_is_blamed_by_mistake_has_the_trouble_until_they_know_better() => Play(game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        (Shot shot, _, string kin, string neighbour) = Fired(life);
        double at = life.Clock.Now;
        ActorId blamed = life.Answers.Find(neighbour)!.Value, minds = life.Answers.Find(kin)!.Value;
        Told(life, kin, shot, neighbour, at);
        Assert.Equal((Attitude.Hostile, null), (life.Ledger.Holds(minds, blamed), life.Ledger.Holds(minds, life.Player)));
        Told(life, kin, shot, "player", at + .1);
        Assert.Equal((null, Attitude.Hostile), (life.Ledger.Holds(minds, blamed), life.Ledger.Holds(minds, life.Player)));
    });

    /// <summary>Whoever is against you says why and nothing else. Say that you are sorry too soon, and they won't hear of it. The next day they will.</summary>
    [Fact]
    public void Whoever_is_against_you_turns_away_until_you_have_said_that_you_are_sorry() => Play(game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        game.Step(1);
        (Shot shot, _, string kin, string neighbour) = Fired(life);
        Assert.Contains("What for?", Do(kin, "sorry"));
        Told(life, kin, shot, "player", life.Clock.Now);
        Told(life, neighbour, shot, "player", life.Clock.Now);
        Assert.Contains("I have nothing to say to you.", Do(kin, "talk"));
        Assert.Contains("Not today.", Do(kin, "sorry"));
        // One who minds it less is content at once.
        Assert.Contains("Let it be, then.", Do(neighbour, "sorry"));
        Days(life, 1);
        game.Step(1);
        Assert.Contains("Let it be, then.", Do(kin, "sorry"));
        Assert.Empty(Against(life));
        Assert.DoesNotContain("nothing to say", Do(kin, "talk"));
        Assert.Equal("you said that you were sorry", Assert.Single(life.Feelings.Feelings.Why(kin, "player", life.Clock.Now)).Settled);

        string Do(string who, string verb)
        {
            game.Player = game.Of(life.Answers.Find(who)!.Value).Feet + System.Numerics.Vector3.UnitX;
            game.Step();
            Assert.Null(life.Uses.Begin(life.Player, who, verb));
            output.WriteLine($"{verb} {who}: {life.Heard}");
            return life.Heard!;
        }
    });

    [Fact]
    public void Whoever_was_hit_is_helped_up_and_is_not_against_you_for_it() => Play(game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        game.Step(1);
        (Shot shot, string hit, _, _) = Fired(life);
        ActorId who = life.Answers.Find(hit)!.Value;
        Assert.False(life.Answers.IsUp(who));
        game.Player = game.Of(who).Feet + System.Numerics.Vector3.UnitX;
        game.Step();
        Assert.Null(life.Uses.Begin(life.Player, hit, "raise"));
        Assert.True(life.Answers.IsUp(who));
        game.Step(1);
        Assert.NotNull(life.Uses.Begin(life.Player, hit, "raise"));
        Told(life, hit, shot, "player", life.Clock.Now);
        Assert.Equal(-4, life.Feelings.Feelings.Of(hit, "player", life.Clock.Now).Liking, 1);
        Assert.Empty(Against(life));
        // The kindness is forgotten first, and what is left of it is that they were shot.
        Days(life, 20);
        Assert.Equal([hit], Against(life));
    });

    /// <summary>With nobody near, everybody feels the same about you at the same moment, in one go, in pieces and with a save every few hours.</summary>
    [Fact]
    public void Far_away_it_is_the_same_in_one_go_in_pieces_and_over_a_save()
    {
        List<string>[] all = [.. new (double Piece, bool Saves)[] { (24, false), (1.7, false), (5, true) }.Select(how =>
        {
            List<string> days = [];
            Play(game =>
            {
                game.Life.BeNear(false, deferred: false);
                game.Life.PassTo(10);
                // By the rule nobody sees who fires, for the player is away. One of those who saw it knows it all the same.
                TownAnswers answers = game.Life.Answers;
                Shot shot = answers.Shoot(game.Life.Player);
                (ActorId who, Learned saw) = game.Life.People.SelectMany(who => answers.Knows.Of(game.Life.NameOf(who), TownAnswers.Seconds(shot.At)).Select(one => (who, one))).First(one => one.one.How == How.Saw);
                answers.Reaches(who, answers.Knows.Learns(game.Life.NameOf(who), saw.Account with { Number = 0, By = "player" }, How.Saw, TownAnswers.Seconds(shot.At)), shot.At);
                for (int day = 0; day < 9; day++)
                {
                    for (double left = 24; left > 1e-9; left -= how.Piece)
                    {
                        game.Life.Clock.Begin("waits", Math.Min(left, how.Piece));
                        game.Life.Clock.Pass();
                        if (how.Saves) game.Reload();
                    }
                    days.AddRange(game.Life.Feelings.Tells().Select(line => $"day {day + 1}, {line}"));
                    days.AddRange(game.Life.Feelings.Feelings.Read(game.Life.Clock.Now).SelectMany(one => one.Causes.Select(cause => $"{one.Who} about {one.Toward}: {one.Attitude}, {cause.What}, since {cause.Since:0.000000}, from {cause.From}")));
                }
            });
            return days;
        })];
        foreach (string line in all[0].Where(line => line.StartsWith("day", StringComparison.Ordinal))) output.WriteLine(line);
        Assert.Contains(all[0], line => line.Contains("against you", StringComparison.Ordinal));
        foreach (List<string> other in all[1..])
            Assert.Null(all[0].Zip(other).Where(pair => pair.First != pair.Second).Select(pair => $"'{pair.First}' and then '{pair.Second}'").FirstOrDefault());
        Assert.All(all, days => Assert.Equal(all[0].Count, days.Count));
    }

    /// <summary>A save from before they felt anything still loads. They know what they knew, and mind what they learn from then on.</summary>
    [Fact]
    public void An_older_save_has_no_feelings_and_loads_all_the_same() => Play(game =>
    {
        game.Life.PassTo(10);
        game.Step(1);
        (Shot shot, _, string kin, string neighbour) = Fired(game.Life);
        Told(game.Life, kin, shot, "player", game.Life.Clock.Now);
        game.Reload(text =>
        {
            JsonNode saved = JsonNode.Parse(text)!;
            Assert.True(saved["Life"]!["Answers"]!.AsObject().Remove("Feels"));
            return saved.ToJsonString(AsJson.Whole);
        });
        Assert.Empty(game.Life.Feelings.Tells());
        Told(game.Life, neighbour, shot, "player", game.Life.Clock.Now);
        Assert.StartsWith(neighbour, Assert.Single(game.Life.Feelings.Tells()));
    });

    /// <summary>You fire at the well among them. Whoever knows who it was minds it, more of them by the evening than at first, and after a month only Kaya does.</summary>
    [Fact]
    public void You_fire_and_few_still_mind_it_in_the_end() => Play(game =>
    {
        TownLife life = game.Life;
        life.PassTo(10);
        game.Player = new(0, 0, 9);
        game.Step(1);
        Shot shot = life.Answers.Shoot(life.Player);
        game.Step(20);
        List<int> many = [Tell("at once")];
        life.PassTo(20);
        many.Add(Tell("in the evening"));
        foreach ((int days, string when) in new[] { (1, "the next day"), (6, "a week later"), (30, "a month later") })
        {
            Days(life, days);
            many.Add(Tell(when));
            // Nobody minds it who doesn't know who it was, or didn't when they still knew of it.
            Assert.All(life.People, who => Assert.True(life.Feelings.Feelings.Why(life.NameOf(who), "player", life.Clock.Now).All(one => one.How is not null)));
        }
        Assert.True(many[1] > many[0] && many[3] < many[1], string.Join(' ', many));
        Assert.Equal([life.NameOf(shot.Hit!.Value)], life.Feelings.Tells().Select(line => line.Split(':')[0]));

        int Tell(string when)
        {
            string[] all = [.. life.Feelings.Tells()];
            foreach (string line in all) output.WriteLine($"{when}, {line}");
            return all.Length;
        }
    });

    private static void Play(Action<TownPlay> play) => TownPlay.Play(OldVillage.Lay(default), play);

    // The player fires, and nobody learns by themselves who it was: whom it hit, one who shares their house, and one who doesn't.
    private static (Shot Shot, string Hit, string Kin, string Neighbour) Fired(TownLife life)
    {
        life.Answers.TakesIn = false;
        IFeelingRules rules = life.Feelings;
        string[] names = [.. life.People.Where(who => who != life.Answers.Guard).Select(life.NameOf)];
        string hit = names.First(one => names.Any(other => IsKin(one, other))), kin = names.First(one => IsKin(hit, one)), neighbour = names.First(one => one != hit && !IsKin(hit, one) && one != "Edda");
        return (life.Answers.Shoot(life.Player, life.Answers.Find(hit)), hit, kin, neighbour);

        bool IsKin(string one, string other) => one != other && rules.Usual(one, other).Liking > 0;
    }

    private static void Told(TownLife life, string who, Shot shot, string by, double at)
    {
        Account said = new(shot.Matter, "somebody was shot") { Number = by == "player" ? 901 : 902, Began = "Edda", At = TownAnswers.Seconds(shot.At), Happening = shot.Number, Who = life.NameOf(shot.Hit!.Value), By = by, Where = shot.Where };
        life.Answers.Reaches(life.Answers.Find(who)!.Value, life.Answers.Knows.Hears(who, "Edda", said, How.Told, TownAnswers.Seconds(at))!, at);
    }

    private static string[] Against(TownLife life) => [.. life.People.Where(who => life.Ledger.Holds(who, life.Player) == Attitude.Hostile).Select(life.NameOf)];

    private static void Days(TownLife life, int days)
    {
        life.Answers.GoAway();
        life.Clock.Begin("waits", (Math.Floor(life.Clock.Now / 24) + days) * 24 + 10 - life.Clock.Now);
        life.Clock.Pass();
        life.PassTo(10);
    }
}
