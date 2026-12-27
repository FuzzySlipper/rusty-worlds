using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Tests.Towns;
using RustyWorlds.Towns;
using AllTowns = RustyWorlds.Towns.Towns;
using static RustyWorlds.Tests.Towns.Shire;

namespace RustyWorlds.Tests.Days;

/// <summary>Whoever is called away and wants a place for that gets one if there is one, and nobody keeps one they don't need.</summary>
public sealed class PlacesForReasonsTests
{
    private static readonly ActorId A = Person(1), B = Person(2);
    private readonly Shire shire = new();
    private readonly AllTowns towns;
    private readonly SetOut setOut;
    private readonly HashSet<ActorId> dead = [];
    private Reasons reasons;
    private double now;

    public PlacesForReasonsTests()
    {
        towns = shire.Make();
        setOut = new SetOut(over => reasons!.Settle(now, over.Select(one => one.Entry.Who)));
        reasons = new Reasons(towns, Lines(towns, setOut));
    }

    private Reason[] Lines(AllTowns all, SetOut errands) =>
    [
        new("dead", (who, _) => dead.Contains(who) ? new Stay("is dead", Ends.When("nothing ends it")) { KeepsPlace = false } : null),
        errands.AsReason(),
        new("homeless", (_, at) => all[Village].BuildingOf(Home) is null && IsNight(at) ? new Stay("sleeps", Ends.When("the house stands again")) { InTown = new InTown(Village, [new(GuestBed, Aunt), new(GuestBed)]) } : null),
        new("day", (_, at) => IsNight(at) ? new Stay("sleeps", Ends.On(1e6)) { InTown = new InTown(Village, [new(Bed, Home)]) } : new Stay("sits", Ends.On(1e6)) { InTown = new InTown(Village, [new(Counter, Inn), new(Chair, Inn)]) }) { IsUsual = true },
    ];

    private static bool IsNight(double at) => at % 24 is >= 22 or < 6;
    private static Stay Hides(double until, int turn = 0) => new("hides", Ends.On(until)) { InTown = new InTown(Village, [new(GuestBed, Aunt)], turn) };
    private Seat? SeatOf(ActorId who) => reasons.Now(who, now)!.Seat;
    private int FreeAtTheAunts => towns[Village].Free(Aunt, GuestBed)!.Value;

    private void SetsOut(ActorId who, Stay stay) => setOut.Begin(who, "to hide", stay, now);

    private void Begin(double at, params ActorId[] people)
    {
        now = at;
        Assert.True(reasons.Begin(Village, people, at, 1));
    }

    [Fact]
    public void When_an_errand_is_over_its_bed_is_free_and_they_are_back_where_they_were()
    {
        Begin(18, A);
        Seat had = SeatOf(A)!.Value;
        SetsOut(A, Hides(19));
        reasons.Settle(now, A);
        Assert.Equal((0, Aunt, had), (FreeAtTheAunts, SeatOf(A)!.Value.Building, towns[Village].UsualOf(A)));
        now = 19;
        setOut.SettleAt(now);
        Assert.Equal((1, had, had), (FreeAtTheAunts, SeatOf(A), towns[Village].Of(A)));
    }

    [Fact]
    public void Whoever_lost_their_house_in_the_evening_has_a_bed_at_night()
    {
        Begin(18, A, B);
        towns[Village].Say(new BuildingChange(Home) { Gone = true });
        reasons.SettleAll(now);
        Assert.Equal((Counter, Chair), (SeatOf(A)!.Value.For, SeatOf(B)!.Value.For));
        Begin(22, A, B);
        Assert.Equal((Aunt, Inn), (SeatOf(A)!.Value.Building, SeatOf(B)!.Value.Building));
    }

    /// <summary>One leaves the only bed at the moment at which the other wants it, or later.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void A_bed_that_somebody_leaves_is_there_for_whoever_wants_it(bool leaverIsLower, bool atOnce)
    {
        (ActorId leaver, ActorId comer) = leaverIsLower ? (A, B) : (B, A);
        Begin(18, A, B);
        SetsOut(leaver, Hides(40));
        reasons.Settle(now, leaver);
        SetsOut(comer, Hides(40));
        if (!atOnce) reasons.Settle(now, comer);
        if (!atOnce) Assert.Null(SeatOf(comer));
        // Its end settles the one who leaves, and whoever had asked in vain asks again.
        Assert.True(setOut.End(leaver, "to hide"));
        reasons.Settle(now, A, B);
        Assert.Equal(Aunt, SeatOf(comer)!.Value.Building);
    }

    [Fact]
    public void Of_two_who_want_one_bed_the_one_whose_turn_it_is_gets_it_whoever_is_named_first()
    {
        Begin(18, A, B);
        SetsOut(A, Hides(40, turn: 5));
        SetsOut(B, Hides(40));
        reasons.Settle(now, A, B);
        Assert.Null(SeatOf(A));
        Assert.Equal(Aunt, SeatOf(B)!.Value.Building);
    }

    [Fact]
    public void A_place_is_only_said_if_it_is_one_for_what_they_do()
    {
        Begin(18, A);
        Assert.Equal(Counter, reasons.Now(A, 18)!.Seat!.Value.For);
        Being later = reasons.Now(A, 22)!;
        Assert.Equal(("sleeps", null, false), (later.Stay.Does, later.Seat, later.Waits));
    }

    [Fact]
    public void Somebody_else_stands_behind_the_counter_of_the_dead()
    {
        Begin(8, A, B);
        Assert.Equal((Counter, Chair), (SeatOf(A)!.Value.For, SeatOf(B)!.Value.For));
        dead.Add(A);
        reasons.Settle(now, A);
        Assert.Null(towns[Village].Of(A));
        // For the rest of this part of the day everybody stays where they are.
        Assert.Equal(Chair, SeatOf(B)!.Value.For);
        Begin(12, A, B);
        Assert.Equal(Counter, SeatOf(B)!.Value.For);
        dead.Clear();
        reasons.Settle(now, A);
        Assert.Equal((Chair, Counter), (SeatOf(A)!.Value.For, SeatOf(B)!.Value.For));
    }

    [Fact]
    public void Nobody_has_a_place_in_a_house_that_is_gone_and_one_can_tell_that_nothing_is_known_yet()
    {
        Begin(18, A, B);
        SetsOut(A, Hides(40));
        reasons.Settle(now, A);
        shire.Planned = false;
        towns.LetGo(Village);
        reasons.Resume(Village, [A, B], 18, 1);
        towns[Village].Ask(Person(9), [new(GuestBed, Near: default(System.Numerics.Vector3))], now);
        towns[Village].Say(new BuildingChange(Aunt) { Gone = true });
        Assert.True(towns[Village].Waits);
        Being being = reasons.Now(A, now)!;
        Assert.Equal((null, true), (being.Seat, being.Waits));
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void Nothing_ends_at_a_moment_that_never_comes(double at)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ends.On(at));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ends.When("the quest is over", at));
    }

    [Fact]
    public void All_that_ends_at_one_moment_is_told_at_once_whatever_is_done_about_it()
    {
        List<string> told = [];
        SetOut errands = null!;
        errands = new SetOut(over =>
        {
            told.Add(string.Join(", ", over.Select(one => $"{one.Entry.Who.Value} {one.Entry.Stay.Does} {one.Why}")));
            if (told.Count == 1) errands.Begin(B, "the smith's quest", new Stay("goes on", Ends.On(50)), 20);
        });
        foreach (ActorId who in (ActorId[])[B, A]) errands.Begin(who, "the smith's quest", new Stay("waits", Ends.On(20)), 1);
        errands.SettleAt(20);
        Assert.Equal(["1001 waits InTime, 1002 waits InTime"], told);
        Assert.Equal((0, 1), (errands.EndAll(A), errands.EndAll(B)));
        Assert.Equal("1002 goes on Ended", told[^1]);
    }

    /// <summary>Both want the one bed at the aunt's, and both are kept from it by an errand that needs no place. When these are over, by the clock or by the game, the one whose turn it is gets it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void When_two_errands_end_together_the_turn_decides(bool byTheClock)
    {
        Begin(18, A, B);
        SetsOut(A, Hides(40, turn: 5));
        SetsOut(B, Hides(40));
        foreach (ActorId who in (ActorId[])[A, B]) setOut.Begin(who, "the guard", new Stay("goes for the guard", Ends.On(20)), now);
        reasons.Settle(now, A, B);
        Assert.Equal(1, FreeAtTheAunts);
        now = 20;
        if (byTheClock) setOut.SettleAt(now);
        else Assert.Equal(2, setOut.EndFor("the guard"));
        Assert.Equal((null, Aunt), (SeatOf(A), SeatOf(B)?.Building));
    }

    /// <summary>One stands behind the counter for a reason of their own until noon, and from then on it is the other's work. They are of one town, or the first is counted in another.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whoever_is_done_with_a_place_has_left_it_before_the_next_part_of_the_day_is_shared_out(bool isOneTown)
    {
        reasons = new Reasons(towns, new Reason("helps out", (who, at) => who == A ? new Stay("serves", Ends.On(12)) { InTown = new InTown(Village, [new(Counter, Inn)]) } : null),
            new Reason("day", (who, at) => who == B ? new Stay("serves", Ends.On(99)) { InTown = new InTown(Village, [at < 12 ? new(Chair, Inn) : new(Counter, Inn)]) } : null) { IsUsual = true });
        now = 8;
        if (!isOneTown) reasons.Begin("other", [A], now, 1);
        reasons.Begin(Village, isOneTown ? [A, B] : [B], now, 1);
        Assert.Equal((Counter, Chair), (SeatOf(A)!.Value.For, SeatOf(B)!.Value.For));
        now = 12;
        reasons.Begin(Village, isOneTown ? [A, B] : [B], now, 1);
        Assert.Equal(Counter, SeatOf(B)?.For);
        Assert.Null(towns.GuestIn(A));
    }

    /// <summary>
    /// Whatever happens to them: no two have one place, whoever wants one has it if there is one, nobody keeps one they don't want, and it all comes out the same after loading.
    /// </summary>
    [Fact]
    public void Any_days_come_out_the_same_after_loading()
    {
        for (int seed = 0; seed < 200; seed++) new PlacesForReasonsTests().Play(seed);
    }

    private void Play(int seed)
    {
        Random dice = new(seed);
        ActorId[] people = [.. Enumerable.Range(1, 9).Select(i => Person(i))];
        string log = $"days {seed}:";
        double since = now = 18;
        reasons.Begin(Village, people, now, 0);
        for (int step = 0; step < 25; step++)
        {
            ActorId who = people[dice.Next(people.Length)];
            int what = dice.Next(9);
            log += $" {what}:{who.Value - 1000}";
            switch (what)
            {
                case 0 or 1:
                    double next = now % 24 < 6 ? Math.Floor(now / 24) * 24 + 6 : now % 24 < 22 ? Math.Floor(now / 24) * 24 + 22 : Math.Floor(now / 24) * 24 + 30;
                    now = next;
                    // Errands that end at this very moment may be told before it or after.
                    bool before = dice.Next(2) == 0;
                    if (before) setOut.SettleAt(now);
                    reasons.Begin(Village, people, since = now, (long)(now / 24));
                    if (!before) setOut.SettleAt(now);
                    foreach (ActorId one in people)
                        if (reasons.Now(one, now) is { Reason: "day", Seat: null, Stay.InTown: InTown wish }) Assert.True(IsFull(wish), $"{one.Value - 1000} has nowhere to be. {log}");
                    break;
                case 2 or 3:
                    setOut.Begin(who, $"errand {dice.Next(3)}", new Stay("hides", Ends.On(now + dice.Next(1, 30))) { InTown = dice.Next(4) == 0 ? null : new InTown(Village, [dice.Next(4) switch { 0 => new(GuestBed, Aunt), 1 => new(Chair), 2 => new(Counter), _ => new(Bed, Home) }, new(Bed, Forge)], dice.Next(2)) }, now);
                    reasons.Settle(now, who);
                    break;
                case 4: setOut.EndFor($"errand {dice.Next(3)}"); break;
                case 5:
                    if (!dead.Remove(who)) dead.Add(who);
                    reasons.Settle(now, who);
                    break;
                case 6 or 7:
                    towns[Village].Say(new BuildingChange(dice.Next(2) == 0 ? Home : Aunt) { Gone = dice.Next(2) == 0 });
                    reasons.SettleAll(now);
                    break;
                case 8:
                    double end = Math.Min(now + dice.NextDouble() * 5, Math.Floor(now / 24) * 24 + (now % 24 < 6 ? 5.9 : now % 24 < 22 ? 21.9 : 29.9));
                    while (setOut.NextAt is double at && at <= end) setOut.SettleAt(now = at);
                    now = end;
                    break;
            }
            Being?[] all = [.. people.Select(one => reasons.Now(one, now))];
            Seat[] taken = [.. people.SelectMany(one => (Seat?[])[towns[Village].UsualOf(one), towns[Village].GuestOf(one)?.Seat]).OfType<Seat>()];
            Assert.True(taken.Length == taken.Distinct().Count(), $"Two have one place. {log}");
            for (int i = 0; i < people.Length; i++)
            {
                bool isAway = all[i]!.Reason != "day" && all[i]!.Stay.InTown is not null;
                if (isAway && all[i]!.Seat is null)
                    Assert.True(IsFull(all[i]!.Stay.InTown!), $"{i + 1} has none. {log}");
                Assert.True(isAway || towns.GuestIn(people[i]) is null, $"{i + 1} keeps one. {log}");
            }
            JsonSerializerOptions fields = new() { IncludeFields = true };
            AllTowns loaded = shire.Loads(towns);
            SetOut errands = new(_ => { });
            errands.Restore(JsonSerializer.Deserialize<SetOutEntry[]>(JsonSerializer.Serialize(setOut.Read(), fields), fields)!);
            Reasons after = new(loaded, Lines(loaded, errands));
            after.Resume(Village, people, since, (long)(since / 24));
            for (int i = 0; i < people.Length; i++) Assert.True(all[i]!.Seat == after.Now(people[i], now)!.Seat, $"{i + 1} is elsewhere after loading: {all[i]!.Seat} {after.Now(people[i], now)!.Seat}. {log}");
        }
    }

    private bool IsFull(InTown wish) => wish.Choices.All(choice => towns[Village].Buildings.All(building => choice.In is int only && only != building.Number || towns[Village].Free(building.Number, choice.For) == 0));
}
