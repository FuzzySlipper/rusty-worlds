using System.Text.Json;
using RustyWorlds.Noticing;
using RustyWorlds.Telling;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Telling;

/// <summary>Word goes from one to another as people meet. It loses something on the way, never gets better, and keeps whoever it began with.</summary>
public sealed class TalkTests
{
    private const string Shot = "shot 1", Home = "the last house", Inn = "the inn", Board = "the board";

    [Fact]
    public void Word_goes_from_house_to_house_the_same_in_one_go_in_pieces_and_over_a_save()
    {
        List<string>[] all = [.. new[] { 1, 40, 160 }.Select(pieces =>
        {
            Hamlet game = new();
            game.Sees("mara", Shot, "the pedlar");
            // Mara is at home with her brother, he goes to the inn, and the innkeeper goes up to his wife.
            (double At, string Who, string Company)[] ways = [(0, "mara", Home), (0, "brother", Home), (0, "innkeeper", Inn), (0, "guest", Inn), (3, "brother", Inn), (6, "innkeeper", "upstairs"), (6, "wife", "upstairs")];
            double now = 0;
            foreach (IGrouping<double, (double At, string Who, string Company)> each in ways.GroupBy(one => one.At).Append(null!))
            {
                double until = each?.Key ?? 10;
                for (int piece = 1; piece <= pieces && until > now; piece++)
                {
                    game.PassTo(now + (until - now) * piece / pieces);
                    if (pieces == 160 && piece % 7 == 0) game = game.Loaded();
                }
                now = until;
                foreach ((_, string who, string company) in each ?? Enumerable.Empty<(double, string, string)>()) game.Talk.Joins(who, company, now);
            }
            return game.Learnt;
        })];
        Assert.Equal(["brother", "guest", "innkeeper", "wife"], all[0].Select(line => line.Split(' ')[1]).Order());
        Assert.Equal("wife", all[0][^1].Split(' ')[1]);
        foreach (List<string> other in all[1..]) Assert.Equal(all[0], other);
    }

    [Fact]
    public void Whoever_is_told_knows_no_more_than_they_were_told_and_where_it_began()
    {
        // To their own they say who it was, and to others only that it was somebody.
        Hamlet game = new() { Says = (_, to, known) => to == "brother" ? known.Account : known.Account with { By = null } };
        Learned hers = game.Sees("mara", Shot, "the pedlar");
        game.Talk.Tell("mara", "brother", 1);
        game.Talk.Tell("brother", "guest", 2);
        game.Talk.Tell("guest", "innkeeper", 3);
        Assert.Equal("the pedlar", game.Its("brother").Account.By);
        foreach (string who in (string[])["guest", "innkeeper"])
        {
            Assert.Null(game.Its(who).Account.By);
            Assert.Equal((hers.Account.Number, "mara", "the smith"), (game.Its(who).Account.Number, game.Its(who).Account.Began, game.Its(who).Account.Who));
        }
        Assert.Equal("guest", game.Its("innkeeper").From);
        Assert.Empty(game.Talk.Lies);
        // The same word from another is still the same word, and one that says more is news.
        Assert.Empty(game.Talk.Tell("brother", "innkeeper", 4).New);
        game.Says = (_, _, known) => known.Account;
        Assert.Equal("the pedlar", Assert.Single(game.Talk.Tell("brother", "innkeeper", 5).New).Account.By);
        // Nobody is told by those whom they have told.
        Assert.Empty(game.Talk.Tell("innkeeper", "brother", 6).New);
    }

    /// <summary>A messenger who isn't of the house tells one of those who sit there, and the others hear it from that one.</summary>
    [Fact]
    public void Whoever_is_told_by_a_messenger_passes_it_on_to_their_company()
    {
        Hamlet game = new() { Says = (_, _, known) => known.Account };
        game.Talk.Joins("innkeeper", Home, 0);
        game.Talk.Joins("wife", Home, 0);
        Assert.Null(game.Talk.NextAt);
        game.Sees("brother", Shot, "the pedlar");
        game.Talk.Tell("brother", "innkeeper", 1);
        Assert.NotNull(game.Talk.NextAt);
        game.PassTo(100);
        Assert.Equal("innkeeper", Assert.Single(game.Knows.Of("wife", 100)).From);
    }

    [Fact]
    public void A_lie_is_an_account_of_its_own_however_many_repeat_it()
    {
        Hamlet game = new() { Says = (teller, _, known) => teller == "guest" && known.Own ? known.Account with { By = "the pedlar" } : known.Account };
        game.Sees("guest", Shot, "the guest");
        game.Talk.Tell("guest", "innkeeper", 1);
        // By then the guest isn't so sure any more when it was, and it is the same lie.
        game.Talk.Tell("guest", "wife", 300);
        Account late = Assert.Single(game.Knows.Of("wife", 300)).Account, first = Assert.Single(game.Knows.Of("innkeeper", 1)).Account;
        Assert.Equal((first.Number, "guest"), (late.Number, late.Began));
        Assert.True(late.GiveOrTake > first.GiveOrTake && late.GiveOrTake == Assert.Single(game.Knows.Of("guest", 300)).Account.GiveOrTake, $"The wife was told it within {late.GiveOrTake}, and the innkeeper within {first.GiveOrTake}.");
        game.Talk.Tell("innkeeper", "guard", 301);
        Assert.Empty(game.Talk.Tell("wife", "guard", 302).New);
        Lie lie = Assert.Single(game.Talk.Lies);
        Assert.Equal(("guest", "the pedlar"), (lie.Teller, lie.Account.By));
        Learned told = Assert.Single(game.Knows.Of("guard", 302));
        Assert.Equal((lie.Account.Number, "guest", "innkeeper", "the pedlar"), (told.Account.Number, told.Account.Began, told.From, told.Account.By));
        // What the guest knows is as it was, and it is still about the same shot.
        Assert.Equal("the guest", Assert.Single(game.Knows.Of("guest", 302)).Account.By);
        Assert.Equal(1, told.Account.Happening);
        // Somebody else saw it, and that is another voice.
        game.Sees("mara", Shot, "the guest");
        game.Talk.Tell("mara", "guard", 303);
        Assert.Equal(2, game.Knows.Of("guard", 303).Select(one => one.Account.Began).Distinct().Count());
    }

    [Fact]
    public void Whoever_keeps_something_back_is_seen_to_do_so()
    {
        Hamlet game = new() { Says = (_, to, known) => to == "stranger" ? known.Account.By is null ? Saying.Nothing : Saying.Keeps : known.Account };
        game.Sees("mara", Shot, "the pedlar");
        game.Sees("mara", "the rain", null);
        Told told = game.Talk.Tell("mara", "stranger", 1);
        Assert.Equal((0, 1), (told.New.Count, told.KeptBack));
        Assert.Equal(2, game.Talk.Tell("mara", "brother", 1).New.Count);
        Assert.Single(game.Talk.Tell("mara", "guest", 1, Shot).New);
    }

    [Fact]
    public void A_board_tells_whoever_comes_by_until_it_is_torn_down()
    {
        Hamlet game = new() { Says = (_, to, known) => to == Board ? known.Account with { By = null } : known.Account };
        game.Sees("guard", Shot, "the pedlar");
        game.Talk.Tell("guard", Board, 1);
        // They were together already when one of them read it, so it comes up.
        game.Talk.Joins("mara", Home, 2);
        game.Talk.Joins("brother", Home, 2);
        Learned read = Assert.Single(game.Talk.Reads("mara", Board, 2));
        Assert.Equal((How.Read, Board, "guard", null), (read.How, read.From, read.Account.Began, read.Account.By));
        Assert.Empty(game.Talk.Reads("mara", Board, 3));
        game.PassTo(5);
        Assert.Equal("mara", game.Its("brother").From);
        game.Knows.Forget(Board);
        Assert.Empty(game.Talk.Reads("guest", Board, 6));
    }

    [Fact]
    public void Who_goes_says_nothing_more_and_who_knows_nothing_has_no_turn()
    {
        Hamlet game = new();
        game.Talk.Joins("brother", Home, 0);
        game.Talk.Joins("wife", Home, 0);
        Assert.Null(game.Talk.NextAt);
        game.Sees("mara", Shot, null);
        game.Talk.Joins("mara", Home, 0);
        Assert.NotNull(game.Talk.NextAt);
        game.Talk.Leaves("mara");
        Assert.Null(game.Talk.NextAt);
        game.PassTo(10);
        Assert.Empty(game.Learnt);
        // Saying again where somebody is doesn't begin it anew.
        game.Talk.Joins("mara", Home, 10);
        double? at = game.Talk.NextAt;
        game.Talk.Joins("mara", Home, 10.1);
        Assert.Equal(at, game.Talk.NextAt);
        // Whoever is told and leaves at once hears the rest another time.
        game.Leaves = "wife";
        game.PassTo(20);
        Assert.Equal(["brother", "wife"], game.Learnt.Select(line => line.Split(' ')[1]));
        Assert.Null(game.Talk.CompanyOf("wife"));
    }

    /// <summary>Some people who know of a shot, and nothing else.</summary>
    private sealed class Hamlet : ITalkRules, IKnowingRules
    {
        internal Hamlet(double now = 0)
        {
            Knows = new Knowledge(this);
            Talk = new Talk(this, Knows, (who, learned, at) =>
            {
                Learnt.Add($"{at:R} {who} from {learned.From}: {learned.Account.What}");
                if (who == Leaves) Talk!.Leaves(who);
            });
            Clock = new Clock(new Rules(), [new Due("talk", () => Talk.NextAt, Talk.SettleAt)], now);
        }

        internal Knowledge Knows { get; }
        internal Talk Talk { get; }
        internal Clock Clock { get; }
        internal List<string> Learnt { get; private init; } = [];
        internal string? Leaves { get; set; }
        internal Func<string, string, Learned, Saying> Says { get; set; } = (_, _, known) => known.Account;

        internal Learned Sees(string who, string matter, string? by) =>
            Knows.Learns(who, new Account(matter, "somebody was shot") { At = 0, Happening = 1, Who = "the smith", By = by }, How.Saw, 0);

        internal Learned Its(string who) => Assert.Single(Knows.Of(who, 10));

        internal void PassTo(double at)
        {
            if (at <= Clock.Now) return;
            Clock.Begin("waiting", at - Clock.Now);
            Clock.Pass();
        }

        internal Hamlet Loaded()
        {
            JsonSerializerOptions fields = new() { IncludeFields = true };
            Hamlet loaded = new(Clock.Now) { Learnt = Learnt, Says = Says };
            loaded.Knows.Restore(Copy(Knows.Read(Clock.Now)));
            loaded.Talk.Restore(Copy(Talk.Read()));
            return loaded;

            T Copy<T>(T saved) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(saved, fields), fields)!;
        }

        Saying ITalkRules.Says(string teller, string to, Learned known, double at) => Says(teller, to, known);
        (double Least, double Most) ITalkRules.Until(string teller, string company) => (.2, 1.5);
        double IKnowingRules.Lasts(string holder, Learned learned) => 1000;

        private sealed class Rules : ITimeRules;
    }
}
