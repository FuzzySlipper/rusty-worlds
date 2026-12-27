using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Towns;
using RustyWorlds.Time;
using RustyWorlds.Towns;
using AllTowns = RustyWorlds.Towns.Towns;
using static RustyWorlds.Tests.Towns.Shire;

namespace RustyWorlds.Tests.Days;

/// <summary>Where somebody is follows from a list of reasons, of which the first that applies wins.</summary>
public sealed class ReasonsTests
{
    private const double Evening = 18, Night = 22, Morning = 30;
    private const string BecameOfThem = "what became of them", With = "with somebody or on the way", Errand = "something they have set out to do", Homeless = "no home any more", Day = "their day";

    private static readonly ActorId Mara = Known("Mara"), Osk = Known("Osk"), Tilde = Known("Tilde");
    private static readonly ActorId[] household = [Mara, Osk, Tilde];
    private static ActorId Known(string name) => new Hamlet().Ledger.Know(ActorOrigin.Named(name));

    [Fact]
    public void The_first_reason_that_applies_wins_and_the_day_goes_on_when_it_is_over()
    {
        Small game = new();
        game.Begin(Evening);
        Assert.Equal((Day, "sits at the inn", Chair), game.Is(Mara));
        Seat chair = game.Reasons.Now(Mara, Evening)!.Seat!.Value;

        game.SetOut.Begin(Mara, "the guard", new Stay("goes for the guard", Ends.On(20)) { Where = Whereabouts.At(new Spot(Village, Vector3.One)) }, Evening);
        Assert.Equal((Errand, "goes for the guard", null), game.Is(Mara));
        game.Hamlet.Roster.Send(Mara, Whereabouts.InCompanyOf(Osk));
        Assert.Equal((With, "keeps somebody company", null), game.Is(Mara));
        game.Hamlet.Harm.KillOnPurpose(Mara, "a test");
        Assert.Equal((BecameOfThem, "is dead", null), game.Is(Mara));

        // The other one's errand is over at eight, whoever asks or doesn't, and their chair has been theirs all the while.
        game = new();
        game.Begin(Evening);
        game.SetOut.Begin(Mara, "the guard", new Stay("goes for the guard", Ends.On(20)), Evening);
        Assert.Equal(chair, game.Towns[Village].UsualOf(Mara));
        Assert.Null(game.Reasons.Now(Mara, 19.9)!.Seat);
        Assert.Equal(chair, game.Reasons.Now(Mara, 20)!.Seat);
        Assert.Equal("sits at the inn", game.Reasons.Usual(Mara, 19)!.Does);
    }

    [Fact]
    public void Whoever_has_no_home_any_more_asks_once_and_goes_back_when_it_stands_again()
    {
        Small game = new();
        game.Begin(Night);
        Assert.Equal((Day, "sleeps", Bed), game.Is(Osk, Night));
        game.Towns[Village].Say(new BuildingChange(Home) { Gone = true });
        game.Reasons.SettleAll(23);
        // There is one bed at the aunt's, and whoever has the lower number is asked first.
        ActorId first = household.Min();
        Assert.All(household, who => Assert.Equal((Homeless, "sleeps", GuestBed), game.Is(who, 23)));
        Assert.Equal(first, Assert.Single(household, who => game.Reasons.Now(who, 23)!.Seat!.Value.Building == Aunt));
        Seat?[] seats = [.. household.Select(who => game.Reasons.Now(who, 23)!.Seat)];
        // To ask again hands out nothing.
        game.Reasons.SettleAll(23.5);
        Assert.Equal(seats, household.Select(who => game.Reasons.Now(who, 23.5)!.Seat));

        Small loaded = game.Loaded(Night);
        Assert.Equal(seats, household.Select(who => loaded.Reasons.Now(who, 24)!.Seat));
        loaded.Towns[Village].Say(new BuildingChange(Home));
        loaded.Reasons.SettleAll(25);
        Assert.All(household, who => Assert.Equal((Day, "sleeps", Bed), loaded.Is(who, 25)));
        Assert.Equal(1, loaded.Towns[Village].Free(Aunt, GuestBed));
        Assert.All(household, who => Assert.Null(loaded.Towns.GuestIn(who)));
    }

    /// <summary>One night in one go, in pieces, and with a save in the middle. Nobody goes on waiting for a quest that is over.</summary>
    [Fact]
    public void What_they_set_out_to_do_ends_by_itself_and_comes_out_the_same_over_a_save()
    {
        List<string>[] all = [.. new[] { 1, 32, 64 }.Select(pieces =>
        {
            Small game = new();
            game.Begin(Evening);
            game.SetOut.Begin(Osk, "the smith's quest", new Stay("waits for you", Ends.When("the quest is over", 26)), 18);
            game.SetOut.Begin(Osk, "the guard", new Stay("goes for the guard", Ends.On(19)), 18);
            game.SetOut.Begin(Tilde, "the smith's quest", new Stay("waits for you", Ends.When("the quest is over", 28)), 18);
            Assert.Equal(19, game.SetOut.NextAt);
            for (int piece = 0; piece < pieces; piece++)
            {
                game.Clock.Begin("waiting", 8.0 / pieces);
                game.Clock.Pass();
                if (pieces == 64 && piece is 20 or 40) game = game.Loaded(game.Clock.Now < Night ? Evening : Night);
            }
            Assert.Equal((Errand, "waits for you", null), game.Is(Tilde));
            Assert.Equal((Day, "sleeps", Bed), game.Is(Osk));
            // The quest is over, and with it all that anybody did for it.
            Assert.Equal((0, 1), (game.SetOut.EndFor("the smiths quest"), game.SetOut.EndFor("the smith's quest")));
            Assert.Equal((Day, "sleeps", Bed), game.Is(Tilde));
            Assert.Null(game.SetOut.NextAt);
            Assert.Empty(game.SetOut.Read());
            return game.Told;
        })];
        Assert.Equal(["19 Osk: the guard", "26 Osk: the smith's quest", "26 Tilde: the smith's quest, ended"], all[0]);
        Assert.All(all, told => Assert.Equal(all[0], told));
    }

    [Fact]
    public void A_reason_says_when_it_is_over()
    {
        Small game = new();
        Assert.Throws<ArgumentException>(() => game.SetOut.Begin(Mara, "nothing", new Stay("waits", default), 0));
        Assert.Throws<ArgumentException>(() => game.SetOut.Begin(Mara, "nothing", new Stay("waits", Ends.On(1)), 2));
        Assert.Throws<ArgumentException>(() => Ends.When(" "));
        Assert.Throws<InvalidOperationException>(() => new Reasons(game.Towns, new Reason("a whim", (_, _) => new Stay("waits", default))).Now(Mara, 0));
        Assert.Throws<ArgumentException>(() => new Reasons(game.Towns, new Reason("a whim", (_, _) => null), new Reason("a whim", (_, _) => null)));
        Assert.Null(new Reasons(game.Towns).Now(Mara, 0));
    }

    /// <summary>The smallest game with a list: people who sit at the inn from six, sleep from ten, and have a home that may be lost.</summary>
    private sealed class Small
    {
        private readonly Shire shire;
        private double begun = Evening;

        internal Small(Shire? shire = null, IEnumerable<TownState>? towns = null, IEnumerable<SetOutEntry>? setOut = null, double now = Evening, List<string>? told = null)
        {
            this.shire = shire ?? new Shire();
            Told = told ?? [];
            Hamlet = new Hamlet();
            foreach (string name in new[] { "Mara", "Osk", "Tilde" })
            {
                Hamlet.Kinds[name] = Hamlet.Kinds["guard"];
                Hamlet.Names[Hamlet.Ledger.Know(ActorOrigin.Named(name))] = name;
            }
            Towns = this.shire.Make(towns);
            SetOut = new SetOut((entry, why) =>
            {
                Told.Add($"{Clock!.Now} {Hamlet.Names[entry.Who]}: {entry.What}{(why == Over.Ended ? ", ended" : "")}");
                OnOver?.Invoke(entry);
                Reasons!.Settle(Clock.Now, entry.Who);
            });
            if (setOut is not null) SetOut.Restore(setOut);
            Reasons = new Reasons(Towns, Reason.WhatBecame(Hamlet.Ledger), Reason.WithSomebody(Hamlet.Ledger), SetOut.AsReason(),
                new Reason(Homeless, (_, at) => Towns[Village].BuildingOf(Home) is null && at >= Night ? new Stay("sleeps", Ends.When("the house stands again")) { InTown = new InTown(Village, [new(GuestBed, Aunt), new(GuestBed)]) } : null),
                new Reason(Day, (_, at) => at < Night ? new Stay("sits at the inn", Ends.On(Night)) { InTown = new InTown(Village, [new(Chair, Inn)]) } : new Stay("sleeps", Ends.On(Morning)) { InTown = new InTown(Village, [new(Bed, Home)]) }) { IsUsual = true });
            Clock = new Clock(new Rules(), [new Due("set out", () => SetOut.NextAt, SetOut.SettleAt), new Due("the night", () => begun < Night ? Night : null, Begin)], now);
        }

        internal Hamlet Hamlet { get; }
        internal AllTowns Towns { get; }
        internal SetOut SetOut { get; }
        internal Reasons Reasons { get; }
        internal Clock Clock { get; }
        internal List<string> Told { get; }
        internal Action<SetOutEntry>? OnOver { get; set; }

        internal void Begin(double since)
        {
            begun = since;
            Assert.True(Reasons.Begin(Village, household, since, 1));
        }

        internal (string, string, GoodFor?) Is(ActorId who, double? at = null) => Reasons.Now(who, at ?? Clock.Now) is Being being ? (being.Reason, being.Stay.Does, being.Seat?.For) : throw new InvalidOperationException("They are nowhere.");

        internal Small Loaded(double since)
        {
            JsonSerializerOptions fields = new() { IncludeFields = true };
            Small loaded = new(shire, Again(Towns.Read()), Again(SetOut.Read()), Clock.Now, Told);
            loaded.begun = since;
            loaded.Reasons.Resume(Village, household, since, 1);
            return loaded;

            T Again<T>(T saved) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(saved, fields), fields)!;
        }

        private sealed class Rules : ITimeRules;
    }
}
