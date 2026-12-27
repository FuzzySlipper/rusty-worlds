using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using AllTowns = RustyWorlds.Towns.Towns;
using static RustyWorlds.Tests.Towns.Shire;

namespace RustyWorlds.Tests.Towns;

/// <summary>
/// Whatever happens to a town, in whatever order: no two have one place, nobody moves whom it doesn't touch, and whoever does is told. It is the same after loading, and when the plan comes late
/// and the game throws now and then.
/// </summary>
public sealed class AnyTownTests
{
    private const int All = 30;
    private readonly Shire shire = new(), slow = new();
    private readonly AllTowns towns, late;
    private readonly Dictionary<ActorId, Seat?> told = [];
    private readonly Random dice;
    private Seeker[] people = [];
    private double since;
    private bool isThrowing;
    private string log = "";

    public AnyTownTests() : this(0) { }

    private AnyTownTests(int seed)
    {
        dice = new Random(seed);
        log = $"game {seed}:";
        (towns, late) = (shire.Make(), slow.Make(askedAtOnce: dice.Next(2) == 0 ? 3 : 1000));
        Random luck = new(seed);
        slow.Trouble = () =>
        {
            if (isThrowing && luck.Next(6) == 0) throw new TimeoutException();
        };
        shire.OnMoved = who => told[who] = towns[Village].Of(who);
    }

    [Fact]
    public void Any_town_says_the_same_however_it_is_run()
    {
        for (int seed = 0; seed < 300; seed++) new AnyTownTests(seed).Play(14);
    }

    private void Play(int length)
    {
        Begin();
        for (int step = 0; step < length; step++) Next();
        CatchUp();
        Same(Where(towns), Where(late), "late");
    }

    private void Next()
    {
        int who = dice.Next(1, All), house = dice.Next(1, 5), what = dice.Next(14);
        log += $" {what}:{who}/{house}";
        slow.Planned = dice.Next(3) == 0;
        Seat?[] before = Where(towns);
        GuestEntry[] guests = [.. towns.Read().SelectMany(state => state.Guests)];
        switch (what)
        {
            case 0: Begin(); break;
            case 1 or 2: Ask(who); break;
            case 3:
                Both(all => all[Village].GiveUp(Person(who)));
                told.Remove(Person(who));
                break;
            case 4 when shire.Lists[Village].Any(one => one.Number == house):
                BuildingChange change = new(house) { Rooms = dice.Next(3) == 0 ? null : [new(Bed, dice.Next(5)), new(GuestBed, dice.Next(5))], Gone = dice.Next(4) == 0 };
                if (dice.Next(3) == 0)
                {
                    float x = dice.Next(100);
                    change = change with { Kind = $"at {x}" };
                    shire.Sites[(house, change.Kind)] = slow.Sites[(house, change.Kind)] = Shire.House(house, new(x, 0, 0));
                }
                SayRightAfterLoading(change);
                Both(all => all[Village].Say(change));
                break;
            case 5:
                string bad = $"{house} {(dice.Next(2) == 0 ? Bed : GuestBed)} {dice.Next(5)}";
                CatchUp();
                shire.Bad.Add(bad);
                slow.Bad.Add(bad);
                break;
            case 6 or 7:
                CatchUp();
                Both(all => all[Village].SpotOf(Person(who)), mayThrow: false);
                break;
            case 8:
                CatchUp();
                shire.Bad.Clear();
                slow.Bad.Clear();
                int part = dice.Next(2);
                Both(all => all[Village].LookAgain(at => (int)at.Feet.X % 2 == part), mayThrow: false);
                break;
            case 9:
                CatchUp();
                Both(all => all.Step(3), mayThrow: false);
                break;
            case 10:
                // They are named again in the same part of the day, and some are others.
                people = [.. people.Where(_ => dice.Next(5) > 0)];
                people = [.. people, .. Enumerable.Range(1, All).Where(i => people.All(one => one.Who != Person(i)) && dice.Next(8) == 0).Select(Somebody)];
                Both(all => all[Village].Share(since, people));
                break;
            case 11: MakeAnew(house); break;
            case 12:
                CatchUp();
                Both(all =>
                {
                    all.LetGo(Village);
                    all[Village].Share(since, people);
                }, mayThrow: false);
                break;
            case 13: Both(all => all[Village].Free(house, Bed)); break;
        }
        Seat?[] now = Where(towns);
        IsValid(towns, now);
        if (what is >= 4 and not (10 or 12)) MovesOnlyWhoMust(before, now, guests);
        for (int i = 0; i < All; i++) Assert.True(what is 0 or 12 || !told.TryGetValue(Person(i + 1), out Seat? last) || last == now[i], $"{i + 1} wasn't told. {log}");
        for (int i = 0; i < All; i++) told[Person(i + 1)] = now[i];

        shire.Planned = dice.Next(3) > 0;
        Same(now, Where(Loaded(shire, towns, dice.Next(2) == 0 ? 3 : 1000)), "loaded");
        // One that waits comes out as it will, but nobody is lost and no two have one place.
        if (!late[Village].Waits) Same(now, Where(late), "late");
        else IsValid(late, Where(Loaded(slow, late, 1000)));
    }

    private void Begin()
    {
        people = [.. Enumerable.Range(1, dice.Next(4, 22)).Select(Somebody)];
        since++;
        Both(all => all[Village].Share(since, people));
        told.Clear();
    }

    private void Ask(int who)
    {
        Choice[] list = [dice.Next(3) == 0 ? new(GuestBed, dice.Next(1, 5)) : new(GuestBed, Near: new(dice.Next(90), 0, 0)), new(Bed), new(Chair)];
        list = list[..(dice.Next(4) == 0 ? 1 : 3)];
        Both(all => all[Village].Ask(Person(who), list, since));
        told.Remove(Person(who));
        if (late[Village].Waits) Assert.Contains(late.Read().Single().Guests, guest => guest.Who == Person(who));
    }

    /// <summary>It makes no difference whether it is said before or after those whose day it is are named again.</summary>
    private void SayRightAfterLoading(BuildingChange change)
    {
        Action<ActorId>? tells = shire.OnMoved;
        shire.OnMoved = null;
        // A town of which nothing was saved doesn't know that this part of the day had begun.
        bool isKnown = towns.Read().Any(state => state.Since is not null);
        AllTowns before = shire.Loads(towns), after = shire.Loads(towns);
        before[Village].Say(change);
        foreach (AllTowns all in (AllTowns[])[before, after]) all[Village].Share(since, people);
        after[Village].Say(change);
        shire.OnMoved = tells;
        IsValid(before, Where(before));
        if (isKnown) Same(Where(after), Where(before), "said right after loading");
    }

    private void MakeAnew(int house)
    {
        CatchUp();
        int lost = dice.Next(1, 6);
        Building[] left = [.. new Shire().Lists[Village].Where(one => one.Number != lost).Select(one => one with { Rooms = [.. one.Rooms.Select(room => room with { Many = Math.Max(0, room.Many - dice.Next(2)) })] })];
        // The game may forget to say which.
        int[]? named = dice.Next(2) == 0 ? null : [house];
        shire.Lists[Village] = slow.Lists[Village] = left;
        Both(all => all[Village].Say(new MadeAnew(named)));
    }

    private Seeker Somebody(int i) => new(Person(i), [new(dice.Next(2) == 0 ? Bed : GuestBed, dice.Next(1, 5)), new(GuestBed, Near: new(dice.Next(90), 0, 0)), new(Bed), new(Chair)], dice.Next(2), (ulong)dice.Next(50));

    /// <param name="does">What happens.</param>
    /// <param name="mayThrow">Whether the town goes on with it by itself if the game throws. Whoever wants to look at a spot or to let go of a town has to do that again.</param>
    private void Both(Action<AllTowns> does, bool mayThrow = true)
    {
        does(towns);
        isThrowing = mayThrow && dice.Next(2) == 0;
        try
        {
            does(late);
        }
        catch (TimeoutException) when (isThrowing)
        {
            // It goes on with it later.
        }
        isThrowing = false;
    }

    /// <summary>Its plan is in, and it is as far as the other one.</summary>
    private void CatchUp()
    {
        slow.Planned = true;
        Finish(late);
    }

    private AllTowns Loaded(Shire of, AllTowns all, int askedAtOnce)
    {
        (Action<ActorId>? tells, bool planned) = (of.OnMoved, of.Planned);
        of.OnMoved = null;
        AllTowns loaded = of.Loads(all, askedAtOnce);
        loaded[Village].Share(since, people);
        of.Planned = true;
        Finish(loaded);
        (of.OnMoved, of.Planned) = (tells, of == shire || planned);
        return loaded;
    }

    private void Finish(AllTowns all)
    {
        for (int i = 0; i < 100 && all[Village].Waits; i++) all.Step(0);
        Assert.False(all[Village].Waits, $"It never ends. {log}");
    }

    private void IsValid(AllTowns all, Seat?[] now)
    {
        Seat[] taken = [.. now.OfType<Seat>()];
        Assert.True(taken.Length == taken.Distinct().Count(), $"Two have one place. {log}");
        foreach (IGrouping<(int Building, GoodFor For), Seat> those in taken.GroupBy(seat => (seat.Building, seat.For)))
            Assert.True(those.Count() <= (all[Village].BuildingOf(those.Key.Building)?.RoomFor(those.Key.For) ?? 0), $"There are too many in {those.Key}. {log}");
    }

    /// <summary>
    /// Only those whose place is gone or whose house is too full, and whoever came since this part of the day began. Guests are counted twice, since the place of their usual day stays empty.
    /// </summary>
    private void MovesOnlyWhoMust(Seat?[] before, Seat?[] now, GuestEntry[] guests)
    {
        Seat[] taken = [.. now.OfType<Seat>()];
        for (int i = 0; i < All; i++)
            if (before[i] is Seat had && now[i] != had && !guests.Any(guest => guest.Who == Person(i + 1) && !guest.Before))
                Assert.True((towns[Village].BuildingOf(had.Building)?.RoomFor(had.For) ?? 0) <= guests.Length + taken.Count(seat => seat.Building == had.Building && seat.For == had.For) || !taken.Contains(had),
                    $"{i + 1} moved for nothing. {log}");
    }

    private void Same(Seat?[] one, Seat?[] other, string which) =>
        Assert.True(one.SequenceEqual(other), $"It differs when it is {which}. {log}\n{string.Join(' ', one)}\n{string.Join(' ', other)}\n{JsonSerializer.Serialize(towns.Read())}");

    private static Seat?[] Where(AllTowns all) => [.. Enumerable.Range(1, All).Select(i => all[Village].Of(Person(i)))];
}
