using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Answering;
using RustyWorlds.Days;
using RustyWorlds.Noticing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Answering;

/// <summary>Each person has a moment of fright, and then does something about what they know, by what suits them, by their own dice and by what others are doing already.</summary>
public sealed class ResponsesTests
{
    private const string Shot = "shot 1", Runs = "runs in", Helps = "helps", Fetches = "goes for the guard", Looks = "looks";

    [Fact]
    public void The_same_people_who_know_the_same_do_the_same_in_one_go_in_pieces_and_over_a_save()
    {
        List<string>[] all = [.. new[] { 1, 50, 200 }.Select(pieces =>
        {
            Square game = new();
            for (ulong i = 1; i <= 12; i++) game.Learns(i);
            for (int piece = 0; piece < pieces; piece++)
            {
                game.Pass(100.0 / pieces);
                if (pieces == 200 && piece % 3 == 0) game = game.Loaded();
            }
            Assert.Empty(game.SetOut.Read());
            return game.Told;
        })];
        // Everybody has decided, not all in one moment and not all alike, and whoever set out is back.
        Assert.Equal(12, all[0].Count(line => line.Contains(" decides ", StringComparison.Ordinal)));
        Assert.Equal(12, all[0].Where(line => line.Contains(" decides ", StringComparison.Ordinal)).Select(line => line[..line.IndexOf(' ')]).Distinct().Count());
        Assert.Equal(12, all[0].Count(line => line.EndsWith(" is done", StringComparison.Ordinal)));
        Assert.True(all[0].Where(line => line.Contains(" decides ", StringComparison.Ordinal)).Select(line => line[line.LastIndexOf(':')..]).Distinct().Count() >= 3);
        foreach (List<string> other in all[1..])
            Assert.Null(all[0].Zip(other).Where(pair => pair.First != pair.Second).Select(pair => $"'{pair.First}' and then '{pair.Second}'").FirstOrDefault());
        Assert.All(all, told => Assert.Equal(all[0].Count, told.Count));
    }

    [Fact]
    public void When_enough_are_at_it_the_others_do_something_else_unless_they_cannot_see_it()
    {
        // All of them would go for the guard, and nothing else.
        Square game = new() { Weighs = (_, response) => response == Fetches ? 1 : 0 };
        for (ulong i = 1; i <= 5; i++) game.Learns(i);
        game.Pass(10);
        Assert.Equal([1, 4], Many(game));
        Assert.Equal(1, game.Responses.To(Shot, 10).Count(one => one.Options.Any(option => option is { Response: Fetches, Enough: true }) == false));

        game = new() { Weighs = (_, response) => response == Fetches ? 1 : 0, Sees = (_, _) => false };
        for (ulong i = 1; i <= 5; i++) game.Learns(i);
        game.Pass(10);
        Assert.Equal([5, 0], Many(game));

        // Whoever falls on the way is no help to anybody, and the next one goes.
        game = new() { Weighs = (_, response) => response == Fetches ? 1 : 0 };
        game.Learns(1);
        game.Pass(10);
        game.Responses.EndAll(new(1));
        game.Learns(2);
        game.Pass(10);
        Assert.Equal(Fetches, game.Responses.Of(new(2), Shot, 20)?.Response);

        static int[] Many(Square game) => [game.Responses.To(Shot, 10).Count(one => one.Response == Fetches), game.Responses.To(Shot, 10).Count(one => one.Response is null)];
    }

    [Fact]
    public void How_often_something_is_chosen_goes_by_what_it_weighs()
    {
        Square game = new() { Weighs = (_, response) => response == Runs ? 3 : response == Looks ? 1 : 0 };
        for (ulong i = 1; i <= 2000; i++) game.Learns(i);
        game.Pass(10);
        Assert.InRange(game.Responses.To(Shot, 10).Count(one => one.Response == Runs), 1440, 1560);
        // Their fright is spread over the time that the game gives it.
        Assert.InRange(game.Responses.To(Shot, 10).Average(one => one.At), 1.9, 2.1);
        // Another happening has other dice.
        Responded[] first = [.. game.Responses.To(Shot, 10)];
        for (ulong i = 1; i <= 2000; i++) game.Learns(i, "shot 2");
        game.Pass(10);
        Assert.InRange(first.Count(one => game.Responses.Of(one.Who, "shot 2", 20)!.Response == one.Response), 1150, 1350);
    }

    [Fact]
    public void They_go_by_what_they_know_when_they_decide_and_think_again_when_they_learn_more()
    {
        Square game = new() { Weighs = (concern, response) => response == (concern.Learned.Account.What == "a bang" ? Looks : Helps) ? 1 : 0, Again = (learned, was) => learned.Account.What != was.By.Account.What };
        // The first is told while the fright lasts, and the second when it is over.
        foreach (ulong who in new ulong[] { 1, 2 }) game.Learns(who, what: "a bang");
        game.Learns(1, what: "somebody is hurt");
        game.Pass(3);
        Assert.Equal((Helps, Looks), (game.Responses.Of(new(1), Shot, 3)!.Response, game.Responses.Of(new(2), Shot, 3)!.Response));
        // The same once more is nothing new.
        game.Learns(2, what: "a bang");
        Assert.Null(game.Responses.NextAt);
        game.Learns(2, what: "somebody is hurt");
        Assert.NotNull(game.Responses.NextAt);
        game.Pass(3);
        Responded now = game.Responses.Of(new(2), Shot, 6)!;
        Assert.Equal((Helps, 1, "somebody is hurt"), (now.Response, now.Before, now.By.Account.What));
        // It takes the place of what they were at.
        Assert.Equal(Helps, Assert.Single(game.SetOut.Read(), one => one.Who == new ActorId(2)).Stay.Does);
        // Whoever has forgotten it by then does nothing.
        game.Learns(3);
        game.Known.Remove((new(3), Shot));
        game.Pass(3);
        Assert.Null(game.Responses.Of(new(3), Shot, 9));
    }

    [Fact]
    public void Who_is_told_while_they_wonder_decides_sooner_and_nobody_later()
    {
        Square game = new() { Fright = learned => learned.Account.What == "a bang" ? (20, 30) : (1, 3) };
        game.Learns(1, what: "a bang");
        double wonders = game.Responses.NextAt!.Value;
        Assert.InRange(wonders, 20, 30);
        game.Pass(5);
        game.Learns(1, what: "somebody is hurt");
        double goes = game.Responses.NextAt!.Value;
        Assert.InRange(goes, 6, 8);
        game.Learns(1, what: "a bang");
        Assert.Equal(goes, game.Responses.NextAt);
        game.Pass(30);
        // Once, and not a second time when the first fright would have been over.
        Assert.Single(game.Told, line => line.Contains("decides"));
    }

    [Fact]
    public void It_can_be_told_why_they_did_it_until_it_no_longer_counts()
    {
        Square game = new() { Weighs = (_, response) => response switch { Fetches => 2, Runs => 1, Helps => 1, _ => 0 } };
        ActorId mara = game.Hamlet.Ledger.Know(ActorOrigin.Named("Mara"));
        game.Hamlet.Kinds["Mara"] = game.Hamlet.Kinds["guard"];
        game.Learns(mara.Value);
        RustyWorlds.Developing.Inspector inspector = new(game.Hamlet.Roster, game.Hamlet.Ledger, _ => "Mara", at => at.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), () => default, game.Responses);
        Assert.Contains("decides what to do about shot 1 at ", inspector.Of(mara).ToString());
        game.Pass(10);
        string said = inspector.Of(mara).ToString();
        Assert.Contains($"shot 1: {game.Responses.Of(mara, Shot, 10)!.Response}, decided ", said);
        Assert.Contains("having heard 'somebody is hurt'", said);
        Assert.Contains("out of runs in 25%, helps 25%, goes for the guard 50%; the dice said ", said);
        Assert.NotNull(game.Responses.Of(mara, Shot, 1000));
        Assert.Null(game.Responses.Of(mara, Shot, 1010));
        Assert.Empty(game.Responses.Read(1010).Responded);
    }

    [Fact]
    public void What_makes_no_sense_is_refused()
    {
        Square game = new() { Weighs = (_, _) => double.NaN };
        game.Learns(1);
        Assert.Throws<InvalidOperationException>(() => game.Pass(10));
        Assert.Throws<ArgumentException>(() => new Responses(game, [new(Runs, _ => 1, _ => null), new(Runs, _ => 1, _ => null)], game.SetOut, _ => { }));
    }

    /// <summary>Some people about a square, and nothing else.</summary>
    private sealed class Square : IResponseRules
    {
        internal Square(double now = 0)
        {
            SetOut = new SetOut(over => { foreach (SetOutOver one in over) Told.Add($"{Clock!.Now:R} {one.Entry.Who}: {one.Entry.Stay.Does} is done"); });
            Responses = new Responses(this, [Can(Runs), Can(Helps) with { Takes = 2 }, Can(Fetches) with { Takes = 1 }, Can(Looks)], SetOut,
                decided => { foreach (Responded one in decided) Told.Add($"{one.At:R} {one.Who} decides : {one.Response}"); });
            Clock = new Clock(new Rules(), [new Due("set out", () => SetOut.NextAt, SetOut.SettleAt), new Due("what they do about it", () => Responses.NextAt, Responses.SettleAt)], now);

            Response Can(string name) => new(name, concern => Weighs(concern, name), concern => new Stay(name, Ends.On(concern.At + 5 + concern.Who.Value)));
        }

        internal Hamlet Hamlet { get; private init; } = new();
        internal SetOut SetOut { get; }
        internal Responses Responses { get; }
        internal Clock Clock { get; }
        internal List<string> Told { get; private init; } = [];
        internal Dictionary<(ActorId, string), Learned> Known { get; private init; } = [];
        internal Func<Concern, string, double> Weighs { get; init; } = (_, response) => response switch { Runs => 4, Helps => 3, Fetches => 3, _ => 2 };
        internal Func<ActorId, Responded, bool> Sees { get; init; } = (_, _) => true;
        internal Func<Learned, (double Least, double Most)> Fright { get; init; } = _ => (1, 3);
        internal Func<Learned, Responded, bool> Again { get; init; } = (_, _) => false;

        internal void Learns(ulong who, string matter = Shot, string what = "somebody is hurt")
        {
            Learned learned = Known[(new(who), matter)] = new(new Account(matter, what) { At = Clock.Now }, How.Heard, Clock.Now);
            Responses.Learns(new(who), learned, Clock.Now);
        }

        internal void Pass(double time)
        {
            Clock.Begin("waiting", time);
            Clock.Pass();
        }

        internal Square Loaded()
        {
            JsonSerializerOptions fields = new() { IncludeFields = true };
            Square loaded = new(Clock.Now) { Told = Told, Known = Known, Weighs = Weighs, Sees = Sees, Again = Again, Fright = Fright };
            loaded.SetOut.Restore(Copy(SetOut.Read()));
            loaded.Responses.Restore(Copy(Responses.Read(Clock.Now)));
            return loaded;

            T Copy<T>(T saved) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(saved, fields), fields)!;
        }

        Learned? IResponseRules.Knows(ActorId who, string matter, double at) => Known.GetValueOrDefault((who, matter));
        (double Least, double Most) IResponseRules.Fright(ActorId who, Learned learned) => Fright(learned);
        bool IResponseRules.Sees(ActorId who, Responded other, double at) => Sees(who, other);
        bool IResponseRules.Again(ActorId who, Learned learned, Responded was) => Again(learned, was);
        double IResponseRules.Lasts(string matter) => 1000;

        private sealed class Rules : ITimeRules;
    }
}
