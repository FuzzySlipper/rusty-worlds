using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using AllTowns = RustyWorlds.Towns.Towns;
using static RustyWorlds.Tests.Towns.Shire;

namespace RustyWorlds.Tests.Towns;

/// <summary>Who has which place when something changes in the middle of a part of the day: few move, it is the same after loading, and it doesn't hang on when the plan came.</summary>
public sealed class SharingTests
{
    private readonly Shire shire = new();

    /// <summary>People who want a bed at the inn, one after the other, and otherwise one at the aunt's.</summary>
    private static Seeker[] Guests(int many) => [.. Enumerable.Range(1, many).Select(i => new Seeker(Person(i), [new(GuestBed, Inn), new(GuestBed, Aunt), new(Chair, Inn)], 0, (ulong)i))];
    private static Seat?[] Where(Town town, int many) => [.. Enumerable.Range(1, many).Select(i => town.Of(Person(i)))];
    private static int[] Beds(Town town, params int[] people) => [.. people.Select(i => town.Of(Person(i)) is { Building: Inn } seat ? seat.Index : -1)];

    [Fact]
    public void Whoever_is_called_away_moves_nobody_else()
    {
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        Seeker[] all = Guests(6);
        town.Share(18, all);
        // The second has been called away and is counted all the same. Their bed isn't anybody's.
        Assert.Equal(0, town.Free(Inn, GuestBed));
        Assert.Equal(Aunt, town.Ask(Person(9), [new(GuestBed, Inn), new(GuestBed, Aunt)], 19)!.Value.Building);
        town.Share(20, all);
        Assert.Equal([0, 1, 2, 3, 4, 5], Beds(town, 1, 2, 3, 4, 5, 6));
        Assert.Empty(shire.Told);
    }

    /// <summary>A bed that somebody took at ten past eight changes nothing about who sat where from six, whenever the game is saved and whatever is found out later.</summary>
    [Fact]
    public void Whoever_came_in_addition_since_counts_only_from_the_next_part_of_the_day()
    {
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        Seeker[] all = Guests(5);
        town.Ask(Person(9), [new(GuestBed, Aunt)], 15);
        town.Share(18, all);
        AllTowns early = shire.Loads(towns);
        early[Village].Share(18, all);
        foreach (AllTowns one in (AllTowns[])[towns, early])
        {
            Assert.Equal(new Seat(Inn, GuestBed, 5), one[Village].Ask(Person(8), [new(GuestBed, Inn), new(Chair, Inn)], 20.17));
            Assert.Equal([0, 1, 2, 3, 4], Beds(one[Village], 1, 2, 3, 4, 5));
        }
        AllTowns late = shire.Loads(towns);
        late[Village].Share(18, all);
        // At nine it comes out that nobody can lie in the third bed. The one who has it gets the bed that was free at six, and whoever took that one since asks again.
        shire.Bad.Add($"{Inn} {GuestBed} 2");
        foreach (AllTowns one in (AllTowns[])[towns, early, late])
        {
            Assert.NotNull(one[Village].SpotOf(Person(1)));
            Assert.Equal([0, 1, 5, 3, 4], Beds(one[Village], 1, 2, 3, 4, 5));
            Assert.Equal((Chair, Aunt), (one[Village].Of(Person(8))!.Value.For, one[Village].Of(Person(9))!.Value.Building));
            AllTowns after = shire.Loads(one);
            after[Village].Share(18, all);
            Assert.Equal(Where(one[Village], 9), Where(after[Village], 9));
        }
        // From the next part of the day on they have theirs before the others.
        Assert.Equal(Chair, town.Of(Person(8))!.Value.For);
        town.Share(22, Guests(7));
        Assert.Equal((Chair, 0), (town.Of(Person(8))!.Value.For, town.Of(Person(8))!.Value.Index));
        Assert.Equal([Chair, Chair], new[] { 6, 7 }.Select(i => town.Of(Person(i))!.Value.For));
    }

    /// <summary>However many places turn out bad, and in whatever order, only those who had one move, and the last to come leave.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    [InlineData(3, 0, 1)]
    [InlineData(5, 1, 4, 0)]
    public void One_bad_place_after_another_moves_only_whoever_had_it(params int[] bad)
    {
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        Seeker[] all = Guests(6);
        town.Share(0, all);
        town.LookUpClose(Inn);
        towns.Step(100);
        for (int found = 0; found < bad.Length; found++)
        {
            Seat?[] before = Where(town, 6);
            shire.Bad.Add($"{Inn} {GuestBed} {bad[found]}");
            town.LookAgain(_ => true);
            towns.Step(100);
            Seat?[] now = Where(town, 6);
            int left = 5 - found, had = Array.IndexOf(before, new Seat(Inn, GuestBed, bad[found]));
            Assert.All(now.Take(left), seat => Assert.Equal(Inn, seat!.Value.Building));
            Assert.NotEqual(GuestBed == now[left]!.Value.For, now[left]!.Value.Building == Inn);
            for (int i = 0; i < left; i++) Assert.Equal(i == had, before[i] != now[i]);
            Assert.Equal(6, now.Distinct().Count());
            AllTowns loaded = shire.Loads(towns);
            loaded[Village].Share(0, all);
            Assert.Equal(now, Where(loaded[Village], 6));
        }
    }

    [Fact]
    public void A_house_that_burns_moves_only_those_who_were_in_it()
    {
        Town town = shire.Make()[Village];
        // Those from the hill house would be asked before the others at the inn.
        Seeker[] all = [.. Enumerable.Range(1, 4).Select(i => Sleeper(i, Home)), .. Enumerable.Range(5, 3).Select(i => new Seeker(Person(i), [new(GuestBed, Inn)], 1))];
        town.Share(0, all);
        Seat?[] before = Where(town, 7);
        town.Say(new BuildingChange(Home) { Gone = true });
        Assert.Equal(before[4..], Where(town, 7)[4..]);
        Assert.Equal(4, shire.Told.Count(line => line.Contains(" 3 to ")));
    }

    [Fact]
    public void A_wish_for_the_nearest_waits_for_the_plan_and_comes_out_as_if_it_had_been_there()
    {
        Seeker[] all = [.. Enumerable.Range(1, 9).Select(i => new Seeker(Person(i), i % 2 == 0 ? [new(GuestBed, Near: new(80, 0, 0)), new(Bed)] : [new(Bed, Forge), new(GuestBed, Near: Vector3.Zero)], 0, (ulong)i))];
        Choice[] list = [new(GuestBed, Near: Vector3.Zero), new(Chair)];
        AllTowns early = shire.Make();
        Assert.True(early[Village].Share(18, all));
        early[Village].Ask(Person(20), list, 19);
        early[Village].Ask(Person(21), [new(Chair)], 19.5);

        shire.Planned = false;
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        Assert.False(town.Share(18, all));
        Assert.True(town.Waits);
        Assert.Null(town.Plan);
        Assert.Null(town.Free(Inn, GuestBed));
        Assert.Null(town.WaysIn(1));
        Assert.All(Where(town, 9), seat => Assert.Null(seat));
        Assert.Null(town.Ask(Person(20), list, 19));
        // Whoever would take any chair waits too, since the one before them may.
        Assert.Null(town.Ask(Person(21), [new(Chair)], 19.5));
        AllTowns loaded = shire.Loads(towns);
        loaded[Village].Share(18, all);
        towns.Step();
        Assert.Equal((true, 1), (town.Waits, shire.Shared));
        Assert.Equal(0, Memory.Least(5, () => towns.Step()));

        shire.Planned = true;
        foreach (AllTowns one in (AllTowns[])[towns, loaded])
        {
            one.Step();
            Assert.False(one[Village].Waits);
            Assert.Equal(Where(early[Village], 21), Where(one[Village], 21));
        }
        Assert.Equal(3, shire.Shared);
        // Those whose day it is are for the game to ask. The others are told what they have now.
        Assert.Equal(["1020 nowhere to 1", "1021 nowhere to 1", "1020 nowhere to 1", "1021 nowhere to 1"], shire.Told);
        towns.Step();
        Assert.Equal(3, shire.Shared);
    }

    [Fact]
    public void Whoever_loses_their_place_while_the_plan_isnt_in_has_none_until_it_is()
    {
        Town town = shire.Make()[Village];
        AllTowns towns = shire.Make();
        town = towns[Village];
        shire.Planned = false;
        Assert.True(town.Share(0, [new Seeker(Person(1), [new(Bed, Home), new(GuestBed, Near: Vector3.Zero)]), new Seeker(Person(2), [new(Bed, Forge)])]));
        town.Say(new BuildingChange(Home) { Gone = true });
        Assert.Equal((null, Forge), (town.Of(Person(1)), town.Of(Person(2))!.Value.Building));
        shire.Planned = true;
        towns.Step();
        Assert.Equal(["BuildingChange", "1001 3 to nowhere", "1001 nowhere to 1"], shire.Told);
    }

    /// <summary>A town that is too large for one step: it comes out the same and counts all at once, and whoever says or asks something in the meantime finds it finished.</summary>
    [Fact]
    public void A_large_town_takes_a_few_steps_and_counts_from_one_moment_on()
    {
        AllTowns quick = shire.Make(), towns = shire.Make(askedAtOnce: 2);
        Town town = towns[Village];
        quick[Village].Share(18, Guests(7));
        Assert.False(town.Share(18, Guests(7)));
        for (int step = 0; step < 3; step++) towns.Step();
        Assert.All(Where(town, 9), seat => Assert.Null(seat));
        towns.Step();
        Assert.False(town.Waits);
        Assert.Equal(Where(quick[Village], 9), Where(town, 9));
        Assert.False(town.Share(19, Guests(8)));
        quick[Village].Share(19, Guests(8));
        Assert.Equal(quick[Village].Ask(Person(9), [new(Chair)], 19), town.Ask(Person(9), [new(Chair)], 19));
        Assert.False(town.Waits);
        foreach (int lost in new[] { Forge, Inn })
            foreach (Town one in (Town[])[quick[Village], town]) one.Say(new BuildingChange(lost) { Gone = true });
        Assert.Equal(1, Where(town, 9).Count(seat => seat is not null));
        Assert.Equal(Where(quick[Village], 9), Where(town, 9));
    }

    /// <summary>A guest who came before six has the first bed, and nobody can lie in it.</summary>
    [Fact]
    public void An_earlier_guest_with_a_bad_bed_moves_nobody_else()
    {
        Town town = shire.Make()[Village];
        town.Ask(Person(20), [new(GuestBed, Inn)], 17);
        town.Share(18, Guests(4));
        Assert.Equal([0, 1, 2, 3, 4], Beds(town, 20, 1, 2, 3, 4));
        shire.Bad.Add($"{Inn} {GuestBed} 0");
        Assert.NotNull(town.SpotOf(Person(20)));
        Assert.Equal([5, 1, 2, 3, 4], Beds(town, 20, 1, 2, 3, 4));
        Assert.Equal(["1020 1 to 1"], shire.Told);
    }

    [Fact]
    public void Whoever_has_been_rehoused_stays_there_when_the_next_house_is_lost()
    {
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        Seeker[] all = [.. Enumerable.Range(1, 4).Select(i => new Seeker(Person(i), [new(Bed, i < 3 ? Forge : Home), new(Chair, Inn)], i))];
        town.Share(0, all);
        town.Say(new BuildingChange(Home) { Gone = true });
        Assert.Equal([0, 1], Beds(town, 3, 4));
        shire.Bad.Add($"{Inn} {Chair} 1");
        town.SpotOf(Person(3));
        town.Say(new BuildingChange(Forge) { Gone = true });
        Assert.Equal([3, 4, 0, 2], Beds(town, 1, 2, 3, 4));
        shire.Lists[Village] = [.. shire.Lists[Village].Where(one => one.Number != Aunt)];
        town.Say(new MadeAnew());
        Assert.Equal([0, 2], Beds(town, 3, 4));
        // It stands again, and they go home when the next part of the day begins. It is the same after loading.
        town.Say(new BuildingChange(Home));
        AllTowns loaded = shire.Loads(towns);
        loaded[Village].Share(0, all);
        foreach (Town one in (Town[])[town, loaded[Village]])
        {
            Assert.Equal([0, 2], Beds(one, 3, 4));
            one.Share(8, all);
            Assert.Equal([Home, Home], new[] { 3, 4 }.Select(i => one.Of(Person(i))!.Value.Building));
        }
        Assert.Empty(towns.Read().Single().Placed);
    }

    [Fact]
    public void Whoever_is_told_may_ask_for_others_who_are_still_to_be_told()
    {
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        Seeker[] family = [.. Enumerable.Range(1, 4).Select(i => new Seeker(Person(i), [new(Bed, Home)], i))];
        town.Share(0, family);
        shire.OnMoved = _ =>
        {
            foreach (Seeker one in family)
                if (town.Of(one.Who) is null) town.Ask(one.Who, [new(Chair, Inn)], 1);
        };
        town.Say(new BuildingChange(Home) { Gone = true });
        Assert.Equal([0, 1, 2, 3], Beds(town, 1, 2, 3, 4));
        // Or let go of it all.
        shire.OnMoved = _ => towns.LetGo(Village);
        town.Say(new BuildingChange(Inn) { Gone = true });
        Assert.Null(town.Ask(Person(9), [new(Chair, Inn)], 1));
    }

    [Fact]
    public void Whoever_waited_and_gets_nothing_is_told_so()
    {
        shire.Planned = false;
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        town.Share(0, Guests(7));
        Assert.Null(town.Ask(Person(9), [new(GuestBed, Near: Vector3.Zero)], 1));
        shire.Planned = true;
        AllTowns loaded = shire.Loads(towns);
        loaded[Village].Share(0, Guests(7));
        towns.Step();
        Assert.Equal(["1009 nowhere to nowhere", "1009 nowhere to nowhere"], shire.Told);
        Assert.Empty(towns.Read());
    }

    [Fact]
    public void Who_may_go_where_is_answered_without_asking_the_town_for_places()
    {
        Town town = shire.Make()[Village];
        foreach (Action asks in (Action[])[() => town.Free(Inn, Chair), () => town.LookUpClose(Inn), () => town.Say(new BuildingChange(Inn) { Gone = true }), () => town.GiveUp(Person(9)), () => town.Share(1, [])])
        {
            shire.May = (_, _, _) =>
            {
                asks();
                return true;
            };
            Assert.Throws<InvalidOperationException>(() => town.Share(0, Guests(1)));
        }
        shire.May = (_, building, _) => town.BuildingOf(building.Number) is not null && town.Plan is not null;
        Assert.True(town.Share(0, Guests(1)));
        Assert.Equal([0], Beds(town, 1));
    }

    [Fact]
    public void What_makes_no_sense_is_refused_and_leaves_nothing_behind()
    {
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        Spot at = new(Village, Vector3.One);
        foreach (TownChange wrong in (TownChange[])[new WayInChange("gap") { At = at, Width = float.NaN }, new WayInChange("gap") { At = at, Width = -3 }, new WayInChange("west gate") { Height = float.NaN },
            new WayInChange("gap") { At = at }, new StreetChange("rubble", "lane", new Narrow(double.NaN, 1, 0)), new StreetChange("rubble", "lane", new Narrow(0, 1, float.PositiveInfinity))])
            Assert.Throws<ArgumentException>(() => town.Say(wrong));
        Assert.Throws<ArgumentException>(() => town.Share(0, [new Seeker(Person(1), null!)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => town.Share(double.NaN, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => town.Ask(Person(1), [], double.NaN));
        Assert.Empty(towns.Read());
        // Whoever uses their list for something else afterwards changes nobody's wishes.
        List<Choice> list = [new(GuestBed, Inn), new(Chair, Inn)];
        town.Share(0, [new Seeker(Person(1), list)]);
        town.Ask(Person(2), list, 0);
        list.Clear();
        town.Say(new BuildingChange(Inn) { Rooms = [new(Chair, 2)] });
        Assert.Equal([0, 1], Beds(town, 1, 2));
    }

    /// <summary>However large a number the game says, only the spots there are cost anything.</summary>
    [Fact]
    public void A_field_that_is_good_for_a_million_costs_no_more_than_its_spots()
    {
        shire.Lists[Village] = [new(Building.OpenAir, "The field", "field", [new(Well, int.MaxValue)])];
        Town town = shire.Make()[Village];
        shire.SpotsOf[(Village, Building.OpenAir)] = [.. Named(Village, Well, 5, 0)];
        shire.Bad.Add($"0 {Well} 1");
        town.Share(0, Enumerable.Range(1, 6).Select(i => new Seeker(Person(i), [new(Well)], i)));
        town.SpotOf(Person(1));
        Assert.Equal([0, 4, 2, 3, null, null], Enumerable.Range(1, 6).Select(i => town.Of(Person(i))?.Index));
    }

    [Fact]
    public void Whoever_isnt_let_in_goes_to_the_next_on_their_list()
    {
        shire.May = (who, building, at) => building.Number != Aunt || at < 22;
        Town town = shire.Make()[Village];
        town.Share(12, []);
        Choice[] list = [new(GuestBed, Inn), new(GuestBed, Aunt), new(Chair)];
        Assert.Equal(Inn, town.Ask(Person(1), list, 14)!.Value.Building);
        town.Share(23, [new Seeker(Person(2), [new(GuestBed, Aunt), new(GuestBed, Inn)])]);
        Assert.Equal(new Seat(Inn, GuestBed, 1), town.Of(Person(2)));
        // At night the inn loses its beds. It goes by the hour it is and not by the one at which they came.
        town.Say(new BuildingChange(Inn) { Rooms = [new(Chair, 1)] });
        Assert.Equal(new Seat(Inn, Chair, 0), town.Of(Person(1)));
        Assert.Null(town.Of(Person(2)));
    }

    /// <summary>The wall falls, and there is something to shoot from on both sides of the gap. What was found of the well is still known.</summary>
    [Fact]
    public void A_change_brings_spots_too_and_only_the_new_ones_are_looked_at()
    {
        GoodFor post = new("shoot", "guard");
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        shire.Bad.Add($"0 {Well} 0");
        town.LookUpClose(Building.OpenAir);
        town.LookUpClose(Inn);
        towns.Step(100);
        shire.Checked.Clear();
        shire.Bad.Clear();
        shire.SpotsOf[(Village, Building.OpenAir)] = [new("left", post, new Spot(Village, new(48, 0, -20))), .. Named(Village, Well, 2, 0), new("right", post, new Spot(Village, new(52, 0, -20)))];
        town.Say(new BuildingChange(Building.OpenAir) { Rooms = [new(Well, 2), new(post, 2)] });
        towns.Step(100);
        Assert.Equal(["left", "right"], shire.Checked);
        Assert.Equal((1, 2), (town.RoomFor(Well), town.RoomFor(post)));

        // A building has its outline and its doors anew, and nobody else has.
        int plans = shire.PlansAsked;
        shire.Sites[Inn] = House(Inn, new(20, 0, 9)) with { Doors = [] };
        town.Say(new BuildingChange(Inn) { Kind = "ruin", Rooms = [new(post, 1)] });
        Assert.Equal((9, 0), (town.Plan!.SiteOf(Inn)!.Middle.Z, town.Plan.SiteOf(Inn)!.Doors.Count));
        Assert.Equal(new Vector3(40, 0, 0), town.Plan.SiteOf(Forge)!.Middle);
        Assert.InRange(shire.PlansAsked - plans, 0, 1);
        Assert.Equal(9, shire.Loads(towns)[Village].Plan!.SiteOf(Inn)!.Middle.Z);
    }

    [Fact]
    public void Streets_say_where_they_meet_each_other_and_the_ways_in()
    {
        Spot At(float x, float z) => new(Village, new(x, 0, z));
        TownPlan plan = new([], [new Street("high street", [new(0, 0, 0), new(100, 0, 0)], 6), new Street("lane", [new(30, 0, -20), new(30, 0, 20), new(60, 0, 20)], 3), new Street("alley", [new(60, 0, 2.5f), new(60, 0, 18.6f)], 2),
            new Street("bridge", [new(80, 5, -9), new(80, 5, 9)], 3), new Street("yard", [new(200, 0, 0), new(210, 0, 0)], 10)], [new WayIn("east gate", At(100, 1), 4), new WayIn("gap", At(50, -40), 2)]);
        // The high street crosses the lane, the alley leads from the one to the other, the bridge goes over it, and nothing leads to the yard.
        Assert.Equal([("high street", 30, "lane"), ("lane", 20, "high street"), ("high street", 60, "alley"), ("alley", 0, "high street"), ("high street", 100, "east gate"), ("lane", 70, "alley"), ("alley", 16.1, "lane")],
            plan.Meetings.Select(one => (one.Street, Math.Round(one.Along, 1), one.With)));
        // What a game says itself holds, and a gap that comes later in the middle of a street is added.
        shire.Plans[Village] = plan with { Meetings = [new StreetMeeting("yard", 0, "high street", new(200, 0, 0))] };
        Town town = shire.Make()[Village];
        town.Say(new WayInChange("breach") { At = At(205, 4), Width = 3 });
        Assert.Equal([("yard", 0, "high street"), ("yard", 5, "breach")], town.Plan!.Meetings.Select(one => (one.Street, one.Along, one.With)));
        Assert.Empty((plan with { Streets = [] }).Meetings);
        Assert.Equal(7, (plan with { Sites = [House(3, Vector3.One)] }).SiteOf(3)!.Middle.X + 6, .001f);
    }

    [Fact]
    public void A_guest_who_was_just_loaded_has_a_place_that_is_there_or_none()
    {
        AllTowns towns = shire.Make();
        towns[Village].Share(0, Guests(5));
        Assert.Equal(5, towns[Village].Ask(Person(10), [new(GuestBed, Inn), new(GuestBed, Aunt)], 0)!.Value.Index);
        shire.SpotsOf[(Village, Inn)] = [.. Named(Village, GuestBed, 5, Inn)];
        Town loaded = shire.Loads(towns)[Village];
        Assert.Null(loaded.SpotOf(Person(10)));
        loaded.Share(0, Guests(5));
        Assert.Equal(Aunt, loaded.Of(Person(10))!.Value.Building);
        Assert.NotNull(loaded.SpotOf(Person(10)));
    }

    /// <summary>
    /// Whatever happens in whatever order: no two have one place, nobody moves whom it doesn't touch, a game that is saved and loaded says the same, and so does one whose plan came late.
    /// </summary>
    [Fact]
    public void Any_game_says_the_same_after_loading()
    {
        for (int seed = 0; seed < 400; seed++) Play(seed, 14);
    }

    private static void Play(int seed, int length)
    {
        Random dice = new(seed);
        Shire own = new(), late = new();
        AllTowns towns = own.Make(), others = late.Make(askedAtOnce: dice.Next(2) == 0 ? 3 : 1000);
        Town town = towns[Village];
        Seeker[] people = [];
        double since = 0;
        string log = "";
        Share();
        for (int step = 0; step < length; step++)
        {
            int who = dice.Next(1, 30), house = dice.Next(1, 5), what = dice.Next(10);
            log += $" {what}:{who}/{house}";
            Seat?[] before = Where(town, 30);
            GuestEntry[] guests = [.. towns.Read().SelectMany(state => state.Guests)];
            HashSet<ActorId> sinceThen = [.. guests.Where(guest => !guest.Before).Select(guest => guest.Who)];
            late.Planned = what is not (5 or 6 or 7 or 8 or 9) && dice.Next(3) == 0;
            switch (what)
            {
                case 0: Share(); break;
                case 1 or 2:
                    Choice[] list = [new(GuestBed, Near: new(dice.Next(90), 0, 0)), new(Bed), new(Chair)];
                    Both(one => one.Ask(Person(who), list, since));
                    break;
                case 3: Both(one => one.GiveUp(Person(who))); break;
                case 4:
                    BuildingChange change = new(house) { Rooms = dice.Next(3) == 0 ? null : [new(Bed, dice.Next(5)), new(GuestBed, dice.Next(5))], Gone = dice.Next(4) == 0 };
                    Both(one => one.Say(change));
                    break;
                case 5:
                    string bad = $"{house} {(dice.Next(2) == 0 ? Bed : GuestBed)} {dice.Next(5)}";
                    own.Bad.Add(bad);
                    late.Bad.Add(bad);
                    break;
                case 6 or 7: Late(); Both(one => one.SpotOf(Person(who))); break;
                case 8:
                    Late();
                    own.Bad.Clear();
                    late.Bad.Clear();
                    int part = dice.Next(2);
                    Both(one => one.LookAgain(at => (int)at.Feet.X % 2 == part));
                    break;
                case 9: Late(); towns.Step(3); others.Step(3); break;
            }
            Seat?[] now = Where(town, 30);
            Seat[] taken = [.. now.OfType<Seat>()];
            Assert.Equal(taken.Length, taken.Distinct().Count());
            // Only those whose place is gone or whose house is too full. Guests are counted twice, since the place of their usual day stays empty.
            if (what is not (0 or 1 or 2 or 3))
                for (int i = 0; i < 30; i++)
                    if (before[i] is Seat had && now[i] != had && !sinceThen.Contains(Person(i + 1)))
                        Assert.True((town.BuildingOf(had.Building)?.RoomFor(had.For) ?? 0) <= guests.Length + taken.Count(seat => seat.Building == had.Building && seat.For == had.For) || taken.All(seat => seat != had), $"game {seed}: {i + 1} moved for nothing in step {step}: {log}");
            own.Planned = dice.Next(3) > 0;
            AllTowns loaded = own.Loads(towns, dice.Next(2) == 0 ? 3 : 1000);
            loaded[Village].Share(since, people);
            own.Planned = true;
            while (loaded[Village].Waits) loaded.Step(0);
            Same(now, loaded, "loaded", step);
        }
        Late();
        Same(Where(town, 30), others, "late", length);

        void Both(Action<Town> does)
        {
            does(town);
            does(others[Village]);
        }

        // Its plan is in now, and it has caught up.
        void Late()
        {
            late.Planned = true;
            while (others[Village].Waits) others.Step(0);
        }

        void Same(Seat?[] now, AllTowns other, string which, int step) => Assert.True(now.SequenceEqual(Where(other[Village], 30)),
            $"game {seed} differs after step {step}: {log} running {string.Join(' ', now)} {which} {string.Join(' ', Where(other[Village], 30))} {System.Text.Json.JsonSerializer.Serialize(towns.Read())}");

        void Share()
        {
            people = [.. Enumerable.Range(1, dice.Next(4, 22)).Select(i => new Seeker(Person(i),
                [new(dice.Next(2) == 0 ? Bed : GuestBed, dice.Next(1, 5)), new(GuestBed, Near: new(dice.Next(90), 0, 0)), new(Bed), new(Chair)], dice.Next(2), (ulong)dice.Next(50)))];
            since++;
            Both(one => one.Share(since, people));
        }
    }
}
