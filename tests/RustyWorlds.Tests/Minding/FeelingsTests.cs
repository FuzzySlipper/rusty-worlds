using System.Diagnostics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Minding;
using RustyWorlds.Noticing;
using RustyWorlds.Time;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Minding;

/// <summary>What people feel about one another, and from what reasons. The clock counts days.</summary>
public sealed class FeelingsTests(ITestOutputHelper output)
{
    private const string Shot = "the shot";

    [Fact]
    public void Nobody_minds_what_they_have_not_heard_of()
    {
        Hamlet game = new();
        game.Learns("mara", Shot, "you", 1);
        Assert.Equal(-6, game.Feelings.Of("mara", "you", 1).Liking);
        Assert.Equal(default, game.Feelings.Of("wife", "you", 1));
        Cause why = Assert.Single(game.Feelings.Why("mara", "you", 1));
        Assert.Equal(("you did the shot", How.Saw, null, 1.0), (why.What, why.How, why.From, why.Since));
        // She was told, and says by whom.
        game.Learns("wife", Shot, "you", 2, from: "mara");
        Assert.Equal((How.Told, "mara"), (game.Feelings.Why("wife", "you", 2)[0].How, game.Feelings.Why("wife", "you", 2)[0].From));
        Assert.Equal(["1 mara you Hostile", "2 wife you Hostile"], game.Changed);
    }

    [Fact]
    public void Whoever_loves_somebody_minds_what_is_done_to_them()
    {
        Hamlet game = new() { Usual = (who, toward) => (who, toward) == ("wife", "the smith") ? new(10, 0) : default };
        game.Learns("wife", Shot, "you", 1, whom: "the smith");
        game.Learns("mara", Shot, "you", 1, whom: "the smith");
        Assert.True(game.Feelings.Of("wife", "you", 1).Liking < game.Feelings.Of("mara", "you", 1).Liking);
    }

    [Fact]
    public void Whoever_is_blamed_by_mistake_has_the_trouble_until_they_know_better()
    {
        Hamlet game = new();
        game.Learns("mara", Shot, "the pedlar", 1, from: "guest");
        Assert.Equal(Attitude.Hostile, game.Feelings.AttitudeOf("mara", "the pedlar"));
        // Somebody less sure changes nothing.
        game.Learns("mara", Shot, "the guard", 2, from: "wife", sure: Sure.Fairly);
        Assert.Equal(Attitude.Hostile, game.Feelings.AttitudeOf("mara", "the pedlar"));
        Assert.Empty(game.Feelings.Why("mara", "the guard", 2));
        game.Learns("mara", Shot, "you", 3, from: "the guard");
        Assert.Empty(game.Feelings.Why("mara", "the pedlar", 3));
        Assert.Equal(["1 mara the pedlar Hostile", "3 mara the pedlar neither", "3 mara you Hostile"], game.Changed);
    }

    [Fact]
    public void A_reason_outlasts_what_they_remember_and_counts_once()
    {
        Hamlet game = new();
        game.Learns("mara", Shot, "you", 1);
        game.Learns("mara", Shot, "you", 2, from: "wife");
        Assert.Equal(1, Assert.Single(game.Feelings.Why("mara", "you", 2)).Since);
        Assert.Equal(-5.4, game.Feelings.Of("mara", "you", 2).Liking, 9);
        game.Knows.Forget("mara");
        Assert.Equal(-3, game.Feelings.Of("mara", "you", 6).Liking, 9);
    }

    /// <summary>They have got over it, and somebody tells them the same once more. Only when they had forgotten all of it is it news to them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Whoever_is_over_it_does_not_begin_to_mind_it_anew(bool saves)
    {
        Hamlet game = new();
        game.Learns("mara", Shot, "you", 1);
        game.PassTo(15);
        if (saves) game = game.Loaded();
        game.Learns("mara", Shot, "you", 15, from: "wife");
        Assert.Equal(default, game.Feelings.Of("mara", "you", 15));
        Assert.Empty(game.Feelings.Why("mara", "you", 15));
        game.Knows.Forget("mara");
        if (saves) game = game.Loaded();
        game.Learns("mara", Shot, "you", 16, from: "wife");
        Assert.Equal(-6, game.Feelings.Of("mara", "you", 16).Liking);
    }

    [Fact]
    public void They_stop_being_a_foe_at_the_moment_when_it_has_faded_enough()
    {
        // 6 less 0.6 a day comes to the limit of 4 after 3⅓ days.
        Hamlet game = new();
        game.Learns("mara", Shot, "you", 1);
        Assert.Equal(1 + 10 / 3.0, game.Feelings.NextAt!.Value, 9);
        game.PassTo(20);
        Assert.Equal(2, game.Changed.Count);
        Assert.EndsWith("mara you neither", game.Changed[1]);
        Assert.Empty(game.Feelings.Why("mara", "you", 20));
        Assert.Null(game.Feelings.NextAt);
    }

    [Fact]
    public void They_turn_foe_again_when_only_the_kindness_has_faded()
    {
        Hamlet game = new();
        game.Feelings.Feels("mara", "theft", new("you", "you stole from her", -5), 0);
        game.Feelings.Feels("mara", "water", new("you", "you carried her water", 3, Fades: 9), 0);
        Assert.Null(game.Feelings.AttitudeOf("mara", "you"));
        // The kindness holds as long as it weighs more than 1: until two thirds of its time are over.
        game.PassTo(20);
        Assert.Equal(["0 mara you Hostile", "0 mara you neither", "6 mara you Hostile"], game.Changed);
    }

    [Fact]
    public void A_kindness_makes_nobody_a_foe_whatever_their_sides_think()
    {
        Hamlet game = new() { Usual = (_, _) => new(-8, 0) };
        game.Feelings.Feels("mara", "water", new("you", "you carried her water", 1), 0);
        Assert.Empty(game.Changed);
        game.Feelings.Feels("mara", "theft", new("you", "you stole from her", -2), 0);
        Assert.Equal(["0 mara you Hostile"], game.Changed);
    }

    [Fact]
    public void What_is_settled_no_longer_weighs_and_is_still_known()
    {
        Hamlet game = new();
        game.Learns("mara", Shot, "you", 1);
        Assert.Equal("you did the shot", Assert.Single(game.Feelings.Settle("mara", "you", "paid for", 2)).What);
        Assert.Equal(default, game.Feelings.Of("mara", "you", 2));
        Assert.Null(game.Feelings.AttitudeOf("mara", "you"));
        Assert.Equal("paid for", Assert.Single(game.Feelings.Why("mara", "you", 2)).Settled);
        // It doesn't begin anew when somebody speaks of it, and can't be settled twice.
        game.Learns("mara", Shot, "you", 3, from: "wife");
        Assert.Equal(default, game.Feelings.Of("mara", "you", 3));
        Assert.Empty(game.Feelings.Settle("mara", "you", "paid for", 3));
    }

    [Fact]
    public void They_can_fear_somebody_whom_they_like()
    {
        Hamlet game = new();
        game.Feelings.Feels("mara", "the axe", new("the guard", "he came with an axe", 0, 7, 10), 0);
        game.Feelings.Feels("mara", "water", new("the guard", "he carried her water", 5), 0);
        Assert.Equal(new Feeling(5, 3.5), game.Feelings.Of("mara", "the guard", 5));
        Assert.Equal(Attitude.Friendly, game.Feelings.AttitudeOf("mara", "the guard"));
        // What frightened can be settled too, and the liking stays.
        game.Feelings.Settle("mara", "the guard", "he explained it", 5);
        Assert.Equal(new Feeling(5, 0), game.Feelings.Of("mara", "the guard", 5));
    }

    [Fact]
    public void Many_small_things_are_told_as_one_and_the_weighty_ones_by_themselves()
    {
        Hamlet game = new();
        game.Learns("mara", Shot, "you", 0);
        for (int day = 0; day < 6; day++) game.Feelings.Feels("mara", $"water {day}", new("you", "you carried her water", 0.5), 0);
        IReadOnlyList<Cause> why = game.Feelings.Why("mara", "you", 0);
        Assert.Equal(3, why.Count);
        Assert.Equal("you did the shot", why[0].What);
        Assert.Equal(("many small kindnesses", 5, 2.5), (why[1].What, why[1].Melted.Count, why[1].Liking));
        Assert.Equal(-3, game.Feelings.Of("mara", "you", 0).Liking, 9);
        // What is told as one doesn't count again either.
        game.Feelings.Feels("mara", "water 0", new("you", "you carried her water", 0.5), 0);
        Assert.Equal(-3, game.Feelings.Of("mara", "you", 0).Liking, 9);
    }

    [Fact]
    public void Many_told_as_one_weigh_what_they_do_and_say_when_the_last_was_and_when_the_last_is_gone()
    {
        Hamlet game = new();
        for (int day = 0; day < 5; day++) game.Feelings.Feels("mara", $"water {day}", new("you", "you carried her water", 1 + day, Fades: 20), day);
        IReadOnlyList<Cause> why = game.Feelings.Why("mara", "you", 10);
        Cause many = Assert.Single(why, one => one.Melted.Count > 0);
        Assert.Equal((3, 2.0, 22.0), (many.Melted.Count, many.Since, many.Since + many.Fades!.Value));
        Assert.Equal(game.Feelings.Of("mara", "you", 10).Liking, why.Sum(one => one.At(10).Liking), 9);
    }

    /// <summary>She was told that it was the pedlar. It is one of many small things to her by the time she learns better.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_was_said_of_somebody_by_mistake_is_put_right_among_many_small_things_too(bool saves)
    {
        Hamlet game = new() { Weight = 1 };
        game.Learns("mara", Shot, "the pedlar", 0, from: "guest");
        for (int i = 0; i < 3; i++) game.Feelings.Feels("mara", $"thing {i}", new("the pedlar", "he was rude", -1.1), 0);
        Assert.Contains(game.Feelings.Why("mara", "the pedlar", 0), one => one.Melted.Contains(Shot));
        Assert.Equal(Attitude.Hostile, game.Feelings.AttitudeOf("mara", "the pedlar"));
        if (saves) game = game.Loaded();
        game.Learns("mara", Shot, "you", 1, from: "the guard");
        Assert.Equal(-3.3, game.Feelings.Of("mara", "the pedlar", 1).Liking, 9);
        Assert.Equal(-1, game.Feelings.Of("mara", "you", 1).Liking);
        Assert.Null(game.Feelings.AttitudeOf("mara", "the pedlar"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_is_settled_stays_settled_however_much_comes_after_it(bool saves)
    {
        Hamlet game = new();
        for (int i = 0; i < 3; i++) game.Learns("mara", $"shot {i}", "you", 0);
        Assert.Equal(3, game.Feelings.Settle("mara", "you", "paid for", 0).Count);
        for (int i = 0; i < 3; i++) game.Feelings.Feels("mara", $"water {i}", new("you", "you carried her water", 1), 0);
        Assert.Equal(3, game.Feelings.Why("mara", "you", 0).Count);
        if (saves) game = game.Loaded();
        for (int i = 0; i < 3; i++) game.Learns("mara", $"shot {i}", "you", 1, from: "wife");
        Assert.Equal(3, game.Feelings.Of("mara", "you", 1).Liking);
    }

    /// <summary>Their sides are at odds, and only a kindness has kept her from minding it. It weighs less than the wrong after five days.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void They_turn_foe_when_a_fading_kindness_no_longer_outweighs_a_wrong(bool saves)
    {
        Hamlet game = new() { Usual = (_, _) => new(-8, 0) };
        game.Feelings.Feels("mara", "water", new("you", "you carried her water", 4, Fades: 10), 0);
        game.Feelings.Feels("mara", "theft", new("you", "you stole from her", -2), 0);
        if (saves)
        {
            game.PassTo(6);
            game = game.Loaded();
        }
        game.PassTo(20);
        Assert.Equal(["5 mara you Hostile"], game.Changed);
    }

    /// <summary>A kindness and a wrong that are gone at the same moment leave nothing, and a kindness alone doesn't either, wherever the numbers are rounded.</summary>
    [Fact]
    public void What_fades_to_nothing_makes_nobody_a_foe_or_a_friend()
    {
        for (int i = 1; i < 200; i++)
        {
            double since = i * 0.37, fades = 1 + i * 0.73;
            Hamlet game = new(since) { Usual = (_, toward) => new(toward == "you" ? -8 : 8, 0) };
            game.Feelings.Feels("mara", "water", new("you", "you carried her water", 0.3 * i, Fades: fades), since);
            game.Feelings.Feels("mara", "theft", new("the guard", "he stole from her", -0.3 * i, Fades: fades), since);
            game.Changed.Clear();
            game.PassTo(since + fades * 0.999999999);
            game.PassTo(since + fades + 1);
            Assert.All(game.Changed, line => Assert.EndsWith("neither", line));
        }
    }

    /// <summary>Whatever comes together, somebody is at every moment what their reasons make them, and nobody has to look for it.</summary>
    [Fact]
    public void At_every_moment_they_are_what_their_reasons_make_them()
    {
        Random random = new(13041);
        int foes = 0, friends = 0;
        for (int round = 0; round < 300; round++)
        {
            double usual = random.Next(-9, 10);
            Hamlet game = new() { Usual = (_, _) => new(usual, 0) };
            int many = random.Next(1, 7);
            for (int i = 0; i < many; i++)
                game.Feelings.Feels("mara", $"thing {i}", new("you", $"thing {i}", random.Next(-6, 7), 0, random.Next(4) == 0 ? null : random.Next(1, 20)), 0);
            for (double at = 0.113; at < 22; at += 0.25)
            {
                game.PassTo(at);
                if (random.Next(20) == 0) game = game.Loaded();
                double liking = game.Feelings.Of("mara", "you", at).Liking, reasons = liking - usual;
                if (Math.Abs(reasons) < 1e-6 || Math.Abs(liking + 4) < 1e-6 || Math.Abs(liking - 4) < 1e-6) continue;
                Attitude? should = reasons < 0 && liking < -4 ? Attitude.Hostile : reasons > 0 && liking > 4 ? Attitude.Friendly : null;
                Assert.True(should == game.Feelings.AttitudeOf("mara", "you"), $"round {round}, at {at}: {liking}, of it {reasons} from reasons, should be {should}");
                if (should is Attitude.Hostile) foes++;
                else if (should is not null) friends++;
            }
        }
        Assert.True(foes > 1000 && friends > 1000, $"{foes} foes, {friends} friends");
    }

    [Fact]
    public void A_save_from_before_the_limits_were_others_is_put_right_when_time_passes()
    {
        Hamlet game = new();
        game.Feelings.Feels("mara", "theft", new("you", "you stole from her", -3), 0);
        Relation saved = Assert.Single(game.Feelings.Read(0));
        game.Feelings.Restore([saved with { Attitude = Attitude.Hostile }], 0);
        game.PassTo(1);
        Assert.Equal(["0 mara you neither"], game.Changed);
        Assert.Null(game.Feelings.NextAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_is_the_same_in_one_go_in_pieces_and_over_a_save(bool saves)
    {
        Hamlet whole = Told(), pieces = Told();
        whole.PassTo(40);
        for (double at = 0.37; at < 40; at += 0.37)
        {
            pieces.PassTo(at);
            if (saves) pieces = pieces.Loaded();
        }
        pieces.PassTo(40);
        Assert.True(whole.Changed.Count > 6);
        for (int i = 0; i < Math.Max(whole.Changed.Count, pieces.Changed.Count); i++)
            Assert.True(whole.Changed.ElementAtOrDefault(i) == pieces.Changed.ElementAtOrDefault(i), $"line {i}: {whole.Changed.ElementAtOrDefault(i)}, in pieces {pieces.Changed.ElementAtOrDefault(i)}");
        Assert.Equal(Copy(whole.Feelings.Read(40)), Copy(pieces.Feelings.Read(40)));

        static Hamlet Told()
        {
            Hamlet game = new();
            string[] who = ["mara", "wife", "guest", "brother"];
            for (int i = 0; i < 24; i++)
                game.Feelings.Feels(who[i % 4], $"thing {i}", new(i % 3 == 0 ? "the guard" : "you", $"thing {i}", (i * 7 % 11) - 5, i % 2, i % 5 == 0 ? null : 1 + i * 1.3), 0);
            return game;
        }
    }

    [Fact]
    public void Whoever_is_gone_feels_nothing_and_what_cannot_be_felt_is_refused()
    {
        Hamlet game = new();
        game.Learns("mara", Shot, "you", 0);
        game.Feelings.Forget("mara", 1);
        Assert.Equal("1 mara you neither", game.Changed[^1]);
        Assert.Null(game.Feelings.NextAt);
        Assert.Empty(game.Feelings.Read(0));
        Assert.Throws<ArgumentException>(() => game.Feelings.Feels("mara", "x", new("you", "x", double.NaN), 0));
        Assert.Throws<ArgumentException>(() => game.Feelings.Feels("mara", "x", new("you", "x", 1, -1), 0));
        Assert.Throws<ArgumentException>(() => game.Feelings.Feels("mara", "x", new("you", "x", 1, 0, 0), 0));
        Assert.Empty(game.Feelings.Read(0));
    }

    /// <summary>Three hundred people with three reasons each about somebody: asking makes nothing new, and what is asked in every step is only looked up.</summary>
    [Fact]
    public void Asking_costs_no_new_memory_however_many_there_are()
    {
        Hamlet game = new();
        string[] who = [.. Enumerable.Range(0, 300).Select(i => $"villager {i}")];
        long began = Stopwatch.GetTimestamp();
        foreach (string one in who)
            for (int i = 0; i < 3; i++) game.Feelings.Feels(one, $"thing {i}", new("you", $"thing {i}", i - 3, 1, 5 + i), 0);
        output.WriteLine($"{who.Length * 3} new reasons: {Stopwatch.GetElapsedTime(began).TotalMicroseconds / who.Length / 3:0.0} µs each");
        double all = 0;
        Assert.Equal(0, Memory.Least(20, () =>
        {
            all += game.Feelings.NextAt ?? 0;
            foreach (string one in who) all += game.Feelings.Of(one, "you", 1).Liking + (game.Feelings.AttitudeOf(one, "you") is null ? 0 : 1);
        }));
        began = Stopwatch.GetTimestamp();
        for (int i = 0; i < 100; i++) foreach (string one in who) all += game.Feelings.Of(one, "you", 1).Liking;
        output.WriteLine($"asking one: {Stopwatch.GetElapsedTime(began).TotalMicroseconds / 100 / who.Length:0.00} µs. A save of all: {Copy(game.Feelings.Read(1)).Length / 1024} KB. {all:0}");
    }

    private static string Copy<T>(T what) => JsonSerializer.Serialize(what);

    /// <summary>Some people who learn who did something, and mind it: 6, gone after ten days, and 3 more when it was done to somebody they like.</summary>
    private sealed class Hamlet : IFeelingRules, IKnowingRules
    {
        internal Hamlet(double now = 0)
        {
            Knows = new Knowledge(this);
            Feelings = new Feelings(this, Knows, (who, toward, attitude, at) => Changed.Add(FormattableString.Invariant($"{at:R} {who} {toward} {(attitude is Attitude held ? held : "neither")}")));
            Clock = new Clock(new Rules(), [new Due("feelings", () => Feelings.NextAt, Feelings.SettleAt)], now);
        }

        internal Knowledge Knows { get; }
        internal Feelings Feelings { get; }
        internal Clock Clock { get; }
        internal List<string> Changed { get; private init; } = [];
        internal Func<string, string, Feeling> Usual { get; init; } = (_, _) => default;
        internal double Weight { get; init; } = 6;

        internal void Learns(string who, string matter, string by, double at, string? from = null, string? whom = null, Sure sure = Sure.Certain)
        {
            Account account = new(matter, "somebody was shot") { At = 0, By = by, Who = whom, Sure = sure };
            if (from is null) Knows.Learns(who, account, How.Saw, at);
            else Knows.Hears(who, from, account with { Began = from, Number = 100 + (long)at }, How.Told, at);
            Feelings.Learns(who, matter, at);
        }

        internal void PassTo(double at)
        {
            if (at <= Clock.Now) return;
            Clock.Begin("waiting", at - Clock.Now);
            Clock.Pass();
        }

        internal Hamlet Loaded()
        {
            Hamlet loaded = new(Clock.Now) { Changed = Changed, Usual = Usual, Weight = Weight };
            loaded.Knows.Restore(JsonSerializer.Deserialize<KnowledgeState>(Copy(Knows.Read(Clock.Now)))!);
            loaded.Feelings.Restore(JsonSerializer.Deserialize<Relation[]>(Copy(Feelings.Read(Clock.Now)))!, Clock.Now);
            return loaded;
        }

        Felt? IFeelingRules.Feels(string who, Learned learned, Feelings feelings, double at) =>
            new(learned.Account.By!, $"{learned.Account.By} did {learned.Account.Matter}", learned.Account.Who is string whom && feelings.Of(who, whom, at).Liking > 5 ? -Weight - 3 : -Weight, Fades: 10);

        Feeling IFeelingRules.Usual(string who, string toward) => Usual(who, toward);
        double IKnowingRules.Lasts(string holder, Learned learned) => 1000;
        Limits IFeelingRules.Limits(string who, string toward) => new(-4, 4);
        int IFeelingRules.Most(string who) => 3;

        private sealed class Rules : ITimeRules;
    }
}
