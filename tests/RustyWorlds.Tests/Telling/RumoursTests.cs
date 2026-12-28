using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using RustyWorlds.Noticing;
using RustyWorlds.Telling;
using RustyWorlds.Time;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Telling;

/// <summary>What is said on the farms, where so many live that they are only a number. The clock counts hours.</summary>
public sealed class RumoursTests(ITestOutputHelper output)
{
    private const string Farms = "the farms", Shot = "the shot";

    [Fact]
    public void As_many_have_heard_as_the_line_says()
    {
        Country game = new();
        Rumour shot = game.Tells(Shot, 0);
        string[] all = [.. Enumerable.Range(0, 5000).Select(i => $"farmer {i}")];
        double[] moments = [.. all.Select(who => Rumours.HearsAt(shot, who)).OfType<double>()];
        foreach (double at in (double[])[0, 1, 2, 4, 8, 16, 40, 71])
            Assert.Equal(Rumours.HowFar(shot, at), moments.Count(one => one <= at) / (double)all.Length, .025);
        // Of the eight tenths who will ever hear of it, half have after four hours. After three days nobody talks about it.
        Assert.Equal(.4, Rumours.HowFar(shot, 4), 9);
        Assert.Equal(0, Rumours.HowFar(shot, 72));
        Assert.All(moments, one => Assert.InRange(one, 0, 72));
        Assert.Equal(.3, all.Count(who => Rumours.IsAmong(who, "stays in", .3)) / (double)all.Length, .025);
        // Whoever hears of it early isn't one of those who stay in for that alone.
        Assert.Equal(.3, all.Where(who => Rumours.HearsAt(shot, who) < 2).Average(who => Rumours.IsAmong(who, "stays in", .3) ? 1 : 0), .05);
    }

    /// <summary>One of them hears of it at the same moment whether you met them before, after or never.</summary>
    [Fact]
    public void When_somebody_hears_of_it_does_not_depend_on_when_you_meet_them()
    {
        Country first = new(), last = new();
        first.Rumours.ComesOut("farmer 7", Farms, 0);
        foreach (Country game in (Country[])[first, last])
        {
            game.Tells(Shot, 1);
            game.Tells("the fire", 3);
            game.PassTo(60);
        }
        Assert.Empty(last.Learnt);
        last.Rumours.ComesOut("farmer 7", Farms, 60);
        Assert.Equal(2, first.Learnt.Count);
        Assert.Equal(first.Learnt, last.Learnt);
        Assert.Equal(first.Known("farmer 7"), last.Known("farmer 7"));
        // They have it from the farms, and those have it from Mara.
        Assert.All(first.Knows.Of("farmer 7", 60), one => Assert.Equal((How.Told, Farms, "mara"), (one.How, one.From, one.Account.Began)));
    }

    [Fact]
    public void Whoever_goes_back_into_the_number_comes_out_of_it_the_same()
    {
        Country game = new();
        game.Tells(Shot, 0);
        game.Rumours.ComesOut("farmer 7", Farms, 50);
        string knows = game.Known("farmer 7");
        Assert.True(game.Rumours.GoesBack("farmer 7", 50));
        Assert.Empty(game.Rumours.People);
        Assert.Empty(game.Knows.Of("farmer 7", 50));
        game.Rumours.ComesOut("farmer 7", Farms, 50);
        Assert.Equal(knows, game.Known("farmer 7"));
        // They have seen something themselves, and stay somebody.
        game.Knows.Learns("farmer 7", new Account("a wolf", "a wolf in the yard") { At = 51 }, How.Saw, 51);
        Assert.False(game.Rumours.GoesBack("farmer 7", 52));
        Assert.Single(game.Rumours.People);
        // Whoever moves away hears no more of what is said there, and keeps what they know.
        game.Rumours.Leaves("farmer 7");
        game.Tells("the fire", 53);
        Assert.Null(game.Rumours.NextAt);
        Assert.Equal(2, game.Knows.Of("farmer 7", 60).Count);
    }

    [Fact]
    public void Whom_it_concerns_is_somebody_from_then_on_and_hears_of_it_before_the_others()
    {
        string[] kin = [.. Enumerable.Range(0, 20).Select(i => $"kin {i}")];
        Country game = new() { Kin = kin };
        Rumour shot = game.Tells(Shot, 0);
        Assert.Equal(kin.Order(), game.Rumours.People.Select(one => one.Who).Order());
        Assert.Empty(game.Learnt);
        game.PassTo(4);
        Assert.Equal(20, game.Learnt.Count);
        Assert.Equal(kin.Order(), shot.Concerns.Order());
        Assert.Null(game.Rumours.NextAt);
    }

    /// <summary>They talk about it for one hour only, and half of the others would have heard of it after four. Whom it concerns hears of it all the same.</summary>
    [Fact]
    public void Whom_it_concerns_hears_of_it_however_short_they_talk_about_it()
    {
        string[] kin = [.. Enumerable.Range(0, 200).Select(i => $"kin {i}")];
        Country game = new() { Kin = kin, Pace = new(4, .8, 1) };
        Rumour shot = game.Tells(Shot, 0);
        Assert.All(kin, who => Assert.InRange(Rumours.HearsAt(shot, who) ?? -1, double.Epsilon, 1));
        game.PassTo(1);
        Assert.Equal(200, game.Learnt.Count);
        Assert.All(kin, who => Assert.Single(game.Knows.Of(who, 1)));
    }

    [Fact]
    public void Whoever_has_still_to_hear_what_concerns_them_does_not_go_back_into_the_number()
    {
        Country game = new() { Kin = ["kin 1"] };
        double at = Rumours.HearsAt(game.Tells(Shot, 0), "kin 1")!.Value;
        Assert.False(game.Rumours.GoesBack("kin 1", at / 2));
        game.PassTo(4);
        Assert.Single(game.Learnt);
        Assert.True(game.Rumours.GoesBack("kin 1", 4));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_is_the_same_in_one_go_in_pieces_and_over_a_save(bool saves)
    {
        Country whole = Begun(), pieces = Begun();
        whole.PassTo(80);
        for (double at = .7; at < 80; at += .7)
        {
            pieces.PassTo(at);
            if (saves) pieces = pieces.Loaded();
        }
        pieces.PassTo(80);
        Assert.True(whole.Learnt.Count > 30);
        for (int i = 0; i < Math.Max(whole.Learnt.Count, pieces.Learnt.Count); i++)
            Assert.True(whole.Learnt.ElementAtOrDefault(i) == pieces.Learnt.ElementAtOrDefault(i), $"line {i}: {whole.Learnt.ElementAtOrDefault(i)}, in pieces {pieces.Learnt.ElementAtOrDefault(i)}");

        static Country Begun()
        {
            Country game = new() { Kin = ["kin 1", "kin 2"] };
            for (int i = 0; i < 12; i++) game.Rumours.ComesOut($"farmer {i}", Farms, 0);
            for (int i = 0; i < 4; i++) game.Tells($"thing {i}", 0);
            return game;
        }
    }

    /// <summary>Mara heard a bang first, and only later saw who it was. Whoever has heard of the bang hears the rest as well, and nobody hears it backwards.</summary>
    [Fact]
    public void A_better_account_goes_about_too()
    {
        Country game = new();
        for (int i = 0; i < 40; i++) game.Rumours.ComesOut($"farmer {i}", Farms, 0);
        Learned hers = game.Knows.Learns("mara", new Account(Shot, "a bang") { At = 0, Happening = 1, Sure = Sure.Fairly }, How.Heard, 0);
        game.Rumours.Learns(Farms, game.Knows.Hears(Farms, "mara", hers.Account, How.Told, 0)!, 0);
        game.PassTo(4);
        hers = game.Knows.Learns("mara", new Account(Shot, "the smith was shot") { At = 0, Happening = 1, Who = "the smith", By = "the pedlar" }, How.Saw, 4);
        game.Rumours.Learns(Farms, game.Knows.Hears(Farms, "mara", hers.Account, How.Told, 4)!, 4);
        game.PassTo(70);
        Learned[] all = [.. Enumerable.Range(0, 40).SelectMany(i => game.Knows.Of($"farmer {i}", 70))];
        Assert.InRange(all.Length, 25, 39);
        Assert.All(all, one => Assert.Equal("the pedlar", one.Account.By));
        Assert.Contains(game.Learnt, line => line.Contains("a bang", StringComparison.Ordinal));
    }

    [Fact]
    public void After_a_while_nobody_talks_about_it_any_more()
    {
        Country game = new();
        game.Tells(Shot, 0);
        Assert.Single(game.Rumours.Of(Farms, 71));
        Assert.Empty(game.Rumours.Of(Farms, 72));
        Assert.Empty(game.Rumours.Of("the coast", 1));
        game.Rumours.ComesOut("farmer 7", Farms, 72);
        Assert.Empty(game.Knows.Of("farmer 7", 72));
        Assert.Empty(game.Rumours.Read(72).Said);
        game.Pace = new(4, 0, 72);
        Assert.Throws<InvalidOperationException>(() => game.Tells("the fire", 73));
    }

    /// <summary>Two hundred places with twenty things each, and twenty people out of three hundred.</summary>
    [Fact]
    public void Asking_for_the_next_moment_costs_nothing_however_much_is_said()
    {
        Country game = new();
        for (int place = 0; place < 200; place++) for (int i = 0; i < 20; i++) game.Tells($"thing {place} {i}", 0, $"place {place}");
        long began = Stopwatch.GetTimestamp();
        for (int i = 0; i < 20; i++) game.Rumours.ComesOut($"farmer {i}", $"place {i}", 1);
        output.WriteLine($"20 come out of the number among {200 * 20} lines: {Stopwatch.GetElapsedTime(began).TotalMicroseconds / 20:0} µs each");
        Rumour[] here = [.. game.Rumours.Of("place 3", 1)];
        double all = 0;
        Assert.Equal(0, Memory.Least(20, () => all += game.Rumours.NextAt ?? 0));
        began = Stopwatch.GetTimestamp();
        for (int i = 0; i < 300; i++) foreach (Rumour one in here) all += Rumours.HearsAt(one, "farmer 1") ?? 0;
        output.WriteLine($"whether one has heard of one thing: {Stopwatch.GetElapsedTime(began).TotalMicroseconds / 300 / here.Length:0.00} µs. A save of all: {JsonSerializer.Serialize(game.Rumours.Read(1)).Length / 1024} KB. {all:0}");
    }

    /// <summary>Places where something gets about to eight tenths of the people, half of them within four hours, and is talked about for three days.</summary>
    private sealed class Country : IRumourRules, IKnowingRules
    {
        internal Country(double now = 0)
        {
            Knows = new Knowledge(this);
            Rumours = new Rumours(this, Knows, (who, learned, at) => Learnt.Add(string.Create(CultureInfo.InvariantCulture, $"{at:R} {who} {learned.Account.Matter} {learned.Account.What}")));
            Clock = new Clock(new Rules(), [new Due("what is said", () => Rumours.NextAt, Rumours.SettleAt)], now);
        }

        internal Knowledge Knows { get; }
        internal Rumours Rumours { get; }
        internal Clock Clock { get; }
        internal List<string> Learnt { get; private init; } = [];
        internal string[] Kin { get; init; } = [];
        internal Spread Pace { get; set; } = new(4, .8, 72);

        internal Rumour Tells(string matter, double at, string place = Farms)
        {
            Learned hers = Knows.Learns("mara", new Account(matter, "it happened") { At = at }, How.Saw, at);
            return Rumours.Learns(place, Knows.Hears(place, "mara", hers.Account, How.Told, at)!, at);
        }

        internal string Known(string who) => JsonSerializer.Serialize(Knows.Of(who, 60));

        internal void PassTo(double at)
        {
            if (at <= Clock.Now) return;
            Clock.Begin("waiting", at - Clock.Now);
            Clock.Pass();
        }

        internal Country Loaded()
        {
            Country loaded = new(Clock.Now) { Learnt = Learnt, Kin = Kin, Pace = Pace };
            loaded.Knows.Restore(JsonSerializer.Deserialize<KnowledgeState>(JsonSerializer.Serialize(Knows.Read(Clock.Now)))!);
            loaded.Rumours.Restore(JsonSerializer.Deserialize<RumourState>(JsonSerializer.Serialize(Rumours.Read(Clock.Now)))!);
            return loaded;
        }

        Spread IRumourRules.Spreads(string place, Learned learned) => Pace;
        IEnumerable<string> IRumourRules.Concerns(string place, Learned learned) => Kin;
        double IKnowingRules.Lasts(string holder, Learned learned) => 1000;

        private sealed class Rules : ITimeRules;
    }
}
