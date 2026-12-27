using System.Collections;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using AllTowns = RustyWorlds.Towns.Towns;
using static RustyWorlds.Tests.Towns.Shire;

namespace RustyWorlds.Tests.Towns;

/// <summary>A game that throws, that says something more when it is told of something, or that changes its mind while a town still waits.</summary>
public sealed class TownTroubleTests
{
    private static readonly Choice[] nearest = [new(GuestBed, Near: Vector3.Zero)];
    private readonly Shire shire = new();
    private readonly AllTowns towns;
    private readonly Town town;

    public TownTroubleTests()
    {
        towns = shire.Make();
        town = towns[Village];
    }

    private static string At(Town town, params int[] people) => string.Join(' ', people.Select(i => town.Of(Person(i)) is Seat seat ? $"{seat.Building}{seat.For.What}{seat.Index}" : "nowhere"));

    /// <summary>The same with the plan there and with the plan coming at the end.</summary>
    private static void Same(Action<Shire, Town> happens, params int[] people)
    {
        string[] came = [.. new[] { true, false }.Select(planned =>
        {
            Shire own = new() { Planned = planned };
            AllTowns all = own.Make();
            happens(own, all[Village]);
            own.Planned = true;
            all.Step();
            Assert.False(all[Village].Waits);
            return At(all[Village], people);
        })];
        Assert.Equal(came[0], came[1]);
    }

    /// <summary>The aunt has a bed, so nobody at the inn has to get up, though that is the nearer one or comes first on the list.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nobody_makes_room_while_something_else_is_free(bool near)
    {
        town.Share(0, [new Seeker(Person(1), near ? [new(Bed, Forge), .. nearest] : [new(Bed, Forge), new(GuestBed, Inn), new(GuestBed, Aunt)])]);
        for (int i = 10; i < 16; i++) town.Ask(Person(i), [new(GuestBed, Inn), new(Chair, Inn)], 1);
        town.Say(new BuildingChange(Forge) { Gone = true });
        Assert.Equal("4sleep0 1sleep5", At(town, 1, 15));
        Assert.Equal(["BuildingChange", "1001 2 to 4"], shire.Told);
    }

    [Fact]
    public void Whoever_is_named_later_takes_nobodys_place_also_after_loading()
    {
        Seeker first = new(Person(1), [new(Bed, Inn)]), other = new(Person(2), [new(Bed, Inn)], 1);
        town.Share(18, [other]);
        town.Share(18, [first, other]);
        Assert.Equal("1sleep1 1sleep0", At(town, 1, 2));
        AllTowns loaded = shire.Loads(towns);
        loaded[Village].Share(18, [first, other]);
        Assert.Equal("1sleep1 1sleep0", At(loaded[Village], 1, 2));
        town.Share(18, [first]);
        towns.LetGo(Village);
        town.Share(18, [first]);
        Assert.Equal("1sleep1", At(town, 1));
    }

    [Fact]
    public void Being_named_twice_and_the_next_part_of_the_day_wait_for_the_plan_in_their_order()
    {
        Choice[] far = [new(GuestBed, Near: new(80, 0, 0)), new(GuestBed)];
        Same((_, one) =>
        {
            one.Share(18, [new Seeker(Person(2), far, 1)]);
            one.Share(18, [new Seeker(Person(1), far), new Seeker(Person(2), far, 1)]);
        }, 1, 2);
        // Being named again moves a guest, and the next part of the day finds them there.
        Same((own, one) =>
        {
            own.Lists[Village] = [new(1, "a", "", [new(Bed, 1), new(GuestBed, 1)]), new(2, "b", "", [new(Chair, 5)])];
            one.Share(18, []);
            one.Ask(Person(9), [new(Bed), new(Chair)], 19);
            one.Ask(Person(8), nearest, 19);
            one.Share(18, [new Seeker(Person(1), [new(Bed, 1)])]);
            one.Share(22, []);
        }, 1, 8, 9);
    }

    [Fact]
    public void Whoever_asked_before_a_house_was_moved_is_measured_against_where_it_was() => Same((own, one) =>
    {
        one.Ask(Person(1), [new(GuestBed, Near: new(80, 0, 0))], 0);
        own.Sites[Inn] = House(Inn, new(80, 0, 0));
        own.Sites[Aunt] = House(Aunt, new(300, 0, 0));
        foreach (int house in new[] { Inn, Aunt }) one.Say(new BuildingChange(house) { Kind = "elsewhere" });
    }, 1);

    /// <summary>The inn is said to be another one twice, and stands elsewhere the second time. Whoever asked in between knew it at its first place.</summary>
    [Fact]
    public void Whoever_asked_between_two_changes_is_measured_against_the_first() => Same((own, one) =>
    {
        one.Say(new BuildingChange(Inn) { Kind = "white inn" });
        one.Ask(Person(1), nearest, 0);
        own.Sites[Inn] = House(Inn, new(300, 0, 0));
        one.Say(new BuildingChange(Inn) { Kind = "far inn" });
        Assert.True(!own.Planned || At(one, 1) == "1sleep0");
        one.Ask(Person(2), nearest, 0);
    }, 1, 2);

    /// <summary>The same when the game threw while they were asking, and made the whole town anew before it was their turn again.</summary>
    [Fact]
    public void Whoever_asked_before_the_town_was_made_anew_is_measured_against_the_old_one()
    {
        string[] came = [.. new[] { false, true }.Select(throws =>
        {
            Shire own = new();
            AllTowns all = own.Make();
            Town one = all[Village];
            one.Say(new BuildingChange(Aunt) { Kind = "aunt" });
            Assert.NotNull(one.Plan);
            if (throws) own.May = (_, _, _) => throw new TimeoutException();
            Exception? thrown = Record.Exception(() => one.Ask(Person(1), [new(GuestBed, Near: new(81, 0, 0))], 0));
            Assert.Equal(throws, thrown is TimeoutException);
            Record.Exception(() => one.Ask(Person(2), [new(Bed, Near: new(59, 0, 0))], 0));
            // The houses have changed places, and nobody has to move for it.
            own.Plans[Village] = new TownPlan([.. own.Lists[Village].Where(house => house.Number != 0).Select(house => House(house.Number, new(100 - house.Number * 20, 0, 0)))], [], []);
            own.Sites[Aunt] = House(Aunt, new(20, 0, 0));
            Record.Exception(() => one.Say(new MadeAnew([])));
            own.May = (_, _, _) => true;
            all.Step();
            one.Ask(Person(3), [new(GuestBed, Near: new(81, 0, 0))], 0);
            return At(one, 1, 2, 3);
        })];
        Assert.Equal(["4sleep0 3sleep0 1sleep0", "4sleep0 3sleep0 1sleep0"], came);
    }

    /// <summary>A game that says the same in every step until it counts doesn't have it done over and over.</summary>
    [Fact]
    public void To_say_the_same_again_while_it_waits_changes_nothing()
    {
        shire.Planned = false;
        for (int i = 0; i < 9; i++) Assert.False(town.Share(18, [new Seeker(Person(1), [.. nearest])]));
        shire.Planned = true;
        Assert.True(town.Share(18, [new Seeker(Person(1), [.. nearest])]));
        Assert.Equal(1, shire.Shared);
    }

    [Fact]
    public void Whoever_gives_up_and_asks_again_while_the_town_waits_is_told()
    {
        town.Ask(Person(1), [new(GuestBed, Inn)], 0);
        shire.Planned = false;
        town.Ask(Person(2), nearest, 1);
        town.GiveUp(Person(1));
        Assert.Null(town.Ask(Person(1), [new(Chair, Inn)], 1));
        town.Ask(Person(3), nearest, 1);
        town.GiveUp(Person(3));
        Assert.Null(town.Ask(Person(3), [new(Well, Inn)], 1));
        shire.Told.Clear();
        shire.Planned = true;
        towns.Step();
        Assert.Equal(["1001 nowhere to 1", "1002 nowhere to 1", "1003 nowhere to nowhere"], shire.Told.Order());
    }

    /// <summary>The game throws once from each of its answers. What it had said happens all the same, at once or in the next step.</summary>
    [Fact]
    public void A_game_that_throws_finds_the_town_whole_afterwards()
    {
        shire.May = (_, _, _) => throw new TimeoutException();
        Seeker[] all = [new(Person(1), [new(Bed, Inn), new(Chair, Inn)]), new(Person(2), [new(Bed, Home), new(Chair, Inn)])];
        Assert.Throws<TimeoutException>(() => town.Share(0, all));
        shire.May = (_, _, _) => true;
        towns.Step();
        Assert.Equal("1sleep0 3sleep0", At(town, 1, 2));

        shire.Lists[Village] = [.. shire.Lists[Village].Where(one => one.Number != Home)];
        shire.May = (_, _, _) => throw new TimeoutException();
        Assert.Throws<TimeoutException>(() => town.Say(new MadeAnew()));
        Assert.Equal("1sleep0 nowhere", At(town, 1, 2));
        shire.May = (_, _, _) => true;
        towns.Step();
        Assert.Equal("1sleep0 1sit0", At(town, 1, 2));

        town.LookUpClose(Inn);
        // Whoever moves and whoever relied on something hears of it in the next step.
        shire.Told.Clear();
        town.Rely(Person(9), "lane", "west gate");
        shire.SpotsOf[(Village, Inn)] = new Throws<TownSpot>();
        Assert.Throws<TimeoutException>(() => town.Say(new BuildingChange(Inn) { Rooms = [new(Chair, 3)] }));
        shire.SpotsOf.Clear();
        Assert.Empty(shire.Told);
        Assert.Equal("1sit1 1sit0", At(town, 1, 2));
        towns.Step();
        Assert.Equal(["BuildingChange", "1001 1 to 1"], shire.Told);
        shire.May = (_, _, _) => throw new TimeoutException();
        Assert.Throws<TimeoutException>(() => town.Say(new MadeAnew()));
        shire.May = (_, _, _) => true;
        towns.Step();
        Assert.Equal(["MadeAnew", "1009 relied on it"], shire.Told[2..]);
        Assert.NotNull(town.SpotOf(Person(1)));

        IReadOnlyList<Building> right = shire.Lists[Village];
        shire.Lists[Village] = [right[1], right[1]];
        Assert.Throws<InvalidOperationException>(() => town.Say(new MadeAnew()));
        Assert.Equal("1sit1 1sit0", At(town, 1, 2));
        AllTowns others = shire.Make();
        Assert.Throws<InvalidOperationException>(() => others[Village].Share(0, all));
        shire.Lists[Village] = right;
        Assert.True(others[Village].Share(0, all));
        Assert.Equal("1sleep0 1sit0", At(others[Village], 1, 2));
    }

    /// <summary>To see whether there is such a gate the town asks for its plan. If that goes wrong, the gate is shut all the same.</summary>
    [Theory]
    [InlineData("west gate")]
    [InlineData("lane")]
    public void What_was_said_of_a_gate_or_a_street_counts_though_the_game_throws(string what)
    {
        town.Rely(Person(9), what);
        shire.Trouble = () => throw new TimeoutException();
        Assert.Throws<TimeoutException>(() => town.Say(what == "lane" ? new StreetChange("a cart", what, new Narrow(0, 5, 1)) : new WayInChange(what) { Open = false }));
        Assert.Empty(shire.Told);
        shire.Trouble = null;
        towns.Step();
        Assert.Equal([what == "lane" ? "StreetChange" : "WayInChange", "1009 relied on it"], shire.Told);
        Assert.True(what == "lane" ? town.Plan!.Streets[0].Narrows.Count == 1 : !town.Plan!.WaysIn[0].Open);
        // Once it can be seen, what isn't there is refused.
        Assert.Throws<KeyNotFoundException>(() => town.Say(new WayInChange("no gate") { Open = false }));
    }

    [Fact]
    public void When_the_first_who_is_told_throws_the_others_are_told_in_the_next_step()
    {
        town.Share(0, Enumerable.Range(1, 3).Select(i => new Seeker(Person(i), [new(Bed, Home), new(Chair, Inn)], i)));
        shire.OnMoved = _ =>
        {
            shire.OnMoved = null;
            throw new TimeoutException();
        };
        Assert.Throws<TimeoutException>(() => town.Say(new BuildingChange(Home) { Gone = true }));
        towns.Step();
        Assert.Equal(["BuildingChange", "1001 3 to 1", "1002 3 to 1", "1003 3 to 1"], shire.Told);
    }

    /// <summary>One town throws in every step, first for somebody in it and then for its spots. The others go on, and so does it once it can.</summary>
    [Fact]
    public void One_town_that_throws_holds_up_no_other()
    {
        Town other = towns["other"];
        shire.Planned = false;
        town.Ask(Person(1), nearest, 0);
        other.Ask(Person(2), nearest, 0);
        shire.Planned = true;
        shire.May = (who, _, _) => who == Person(1) ? throw new TimeoutException() : true;
        for (int i = 0; i < 2; i++) Assert.Throws<TimeoutException>(() => towns.Step());
        Assert.Equal("nowhere", At(town, 1));
        Assert.Equal("1sleep0", At(other, 2));
        shire.May = (_, _, _) => true;
        towns.Step();
        Assert.Equal("1sleep0", At(town, 1));

        shire.Lists["third"] = [new(Building.OpenAir, "green", "", [new(Well, 1)]), new(1, "Inn", "", [new(GuestBed, 1)])];
        shire.SpotsOf[("third", 0)] = new Throws<TownSpot>();
        shire.Bad.Add($"{Inn} {GuestBed} 0");
        towns["third"].LookUpClose(1);
        town.LookUpClose(Inn);
        Assert.Throws<TimeoutException>(() => towns.Step(100));
        Assert.Equal("1sleep1", At(town, 1));
        shire.SpotsOf.Clear();
        // What stands in the open is asked for with the first house, and then waits its turn.
        for (int i = 0; i < 2; i++) towns.Step(100);
        Assert.Equal(0, towns.Waiting);
        Assert.True(towns["third"].LookUpClose(1)![0].Checked);
    }

    [Fact]
    public void The_list_of_spots_is_the_games_and_may_grow()
    {
        List<TownSpot> mine = [.. Named(Village, Well, 2, 0)];
        shire.SpotsOf[(Village, Building.OpenAir)] = mine;
        town.LookUpClose(Building.OpenAir);
        towns.Step(100);
        mine.Add(new("gap", Window, new Spot(Village, new(50, 0, -20))));
        Assert.Equal(2, town.LookUpClose(Building.OpenAir)!.Count);
        town.Say(new BuildingChange(Building.OpenAir) { Rooms = [new(Well, 2), new(Window, 1)] });
        Assert.Equal(3, town.LookUpClose(Building.OpenAir)!.Count);
    }

    [Fact]
    public void Everybody_is_told_also_when_the_first_has_the_town_let_go_of()
    {
        town.Share(0, []);
        for (int i = 1; i < 4; i++) town.Ask(Person(i), [new(GuestBed, Inn), new(Bed, Home)], 1);
        shire.OnMoved = _ => towns.LetGo(Village);
        town.Say(new BuildingChange(Inn) { Gone = true });
        town.Share(0, []);
        Assert.Equal("3sleep0 3sleep1 3sleep2", At(town, 1, 2, 3));
        Assert.Equal(["BuildingChange", "1001 1 to 3", "1002 1 to 3", "1003 1 to 3"], shire.Told);
    }

    [Fact]
    public void A_house_may_be_said_anew_by_whoever_is_told_of_its_bad_beds()
    {
        TownSpot Bunk(string name, float x) => new(name, Bed, new Spot(Village, new(x, 0, 0)));
        town.Share(0, Enumerable.Range(1, 2).Select(i => new Seeker(Person(i), [new(Bed, Inn), new(Chair, Inn)], i)));
        shire.SpotsOf[(Village, Inn)] = [Bunk("old", 1), .. Named(Village, Chair, 10, Inn)];
        shire.Bad.Add("old");
        shire.OnMoved = _ =>
        {
            shire.OnMoved = null;
            shire.SpotsOf[(Village, Inn)] = [Bunk("new 0", 9), Bunk("new 1", 10), .. Named(Village, Chair, 10, Inn)];
            town.Say(new BuildingChange(Inn) { Kind = "new", Rooms = [new(Bed, 2), new(Chair, 10)] });
        };
        Assert.Equal(9, town.SpotOf(Person(1))!.Value.Feet.X);
        Assert.Equal("1sleep0", At(town, 1));
        Assert.All(towns.Read().Single().Less, less => Assert.Empty(less.Bad));
    }

    [Fact]
    public void A_guest_who_was_just_loaded_loses_their_bed_like_anybody_else()
    {
        town.Ask(Person(1), [new(GuestBed, Inn), new(GuestBed, Aunt)], 0);
        AllTowns loaded = shire.Loads(towns);
        loaded[Village].Say(new BuildingChange(Inn) { Gone = true });
        Assert.Equal("4sleep0", At(loaded[Village], 1));
        Assert.Equal(["BuildingChange", "1001 1 to 4"], shire.Told);
    }

    /// <summary>The bed they would rather have is free by now. Whoever only has to take another in the same house stays there all the same.</summary>
    [Theory]
    [InlineData("a bad bed")]
    [InlineData("fewer beds")]
    [InlineData("nobody is let in")]
    public void A_guest_who_was_just_loaded_moves_as_if_they_hadnt_been(string how)
    {
        town.Ask(Person(9), [new(GuestBed, Aunt)], 0);
        for (int i = 1; i < 6; i++) town.Ask(Person(i), [new(GuestBed, Aunt), new(GuestBed, Inn)], 0);
        foreach (int gone in new[] { 1, 2, 3, 4, 9 }) town.GiveUp(Person(gone));
        AllTowns loaded = shire.Loads(towns);
        Assert.Equal("1sleep4", At(loaded[Village], 5));
        if (how == "a bad bed") shire.Bad.Add($"{Inn} {GuestBed} 4");
        shire.May = (_, building, _) => building.Kind != "ruin";
        foreach (Town one in (Town[])[town, loaded[Village]])
        {
            if (how == "a bad bed") one.SpotOf(Person(5));
            else one.Say(how == "fewer beds" ? new BuildingChange(Inn) { Rooms = [new(GuestBed, 3)] } : new BuildingChange(Inn) { Kind = "ruin" });
            Assert.Equal(how == "nobody is let in" ? "4sleep0" : "1sleep0", At(one, 5));
        }
    }

    /// <summary>Two who wait are loaded, and there is nothing for the first. A part of the day begins, and the next one before the plan is in.</summary>
    [Fact]
    public void Nobody_who_waits_is_lost_when_they_are_loaded_and_the_day_goes_on()
    {
        shire.Planned = false;
        town.Share(1, []);
        town.Ask(Person(1), nearest, 1);
        town.Ask(Person(2), [new(Chair, Inn)], 1);
        town.Ask(Person(3), nearest, 1);
        town.GiveUp(Person(1));
        towns.LetGo(Village);
        town.Share(6, Enumerable.Range(10, 10).Select(i => new Seeker(Person(i), [new(Chair, Inn)])));
        town.Share(12, []);
        shire.Planned = true;
        towns.Step();
        Assert.Equal("1sit0 1sleep0", At(town, 2, 3));
        Assert.Equal(9, town.Free(Inn, Chair));
        town.Say(new BuildingChange(Inn) { Kind = "inn again" });
        Assert.Equal("1sit0 1sleep0", At(town, 2, 3));

        // The same where nobody has a day, and the first gets nothing. They are told.
        shire.Planned = false;
        AllTowns others = shire.Make();
        others[Village].Ask(Person(2), nearest, 0);
        others[Village].Ask(Person(4), [new(Well, Inn)], 0);
        others[Village].Ask(Person(3), nearest, 0);
        AllTowns loaded = shire.Loads(others);
        loaded.Step();
        shire.Told.Clear();
        shire.Planned = true;
        loaded.Step();
        Assert.Equal(["1002 nowhere to 1", "1003 nowhere to 1", "1004 nowhere to nowhere"], shire.Told.Order());
    }

    [Fact]
    public void A_part_of_the_day_isnt_lost_when_the_game_throws_for_somebody_who_was_loaded()
    {
        shire.Planned = false;
        town.Ask(Person(1), nearest, 0);
        AllTowns loaded = shire.Loads(towns);
        shire.Planned = true;
        shire.May = (_, _, _) => throw new TimeoutException();
        Assert.Throws<TimeoutException>(() => loaded[Village].Share(6, [new Seeker(Person(2), [new(Bed, Home)])]));
        shire.May = (_, _, _) => true;
        loaded.Step();
        Assert.Equal("1sleep0 3sleep0", At(loaded[Village], 1, 2));
    }

    [Fact]
    public void Of_those_who_came_since_the_first_is_asked_first()
    {
        shire.Lists[Village] = [new(1, "a", "", [new(GuestBed, 3)]), new(2, "b", "", [new(Bed, 1)]), new(3, "c", "", [new(Chair, 1)]), new(4, "d", "", [new(Window, 1)])];
        foreach (int gone in new[] { 8, 9 }) town.Ask(Person(gone), [new(GuestBed, 1)], 0);
        town.Share(1, [new Seeker(Person(1), [new(Bed, 2), new(Window, 4)])]);
        town.Ask(Person(20), [new(GuestBed, 1), new(Chair, 3)], 2);
        town.Ask(Person(10), [new(Window, 4), new(Chair, 3)], 3);
        shire.Lists[Village] = [.. shire.Lists[Village].Skip(2)];
        town.Say(new MadeAnew());
        Assert.Equal("4look out0 3sit0 nowhere", At(town, 1, 20, 10));
    }

    [Fact]
    public void Whoever_has_a_spare_bed_stays_in_it_when_the_bad_one_is_good_again()
    {
        shire.SpotsOf[(Village, Home)] = [.. Named(Village, Bed, 6, Home)];
        shire.Bad.Add($"{Home} {Bed} 0");
        town.LookUpClose(Home);
        towns.Step(100);
        Seeker[] all = [.. Enumerable.Range(1, 4).Select(i => new Seeker(Person(i), [new(Bed, Home)], i))];
        town.Share(1, all);
        shire.Bad.Clear();
        town.LookAgain(_ => true);
        towns.Step(100);
        AllTowns loaded = shire.Loads(towns);
        loaded[Village].Share(1, all);
        foreach (Town one in (Town[])[town, loaded[Village]]) Assert.Equal("3sleep1 3sleep2 3sleep3 3sleep4", At(one, 1, 2, 3, 4));
    }

    [Fact]
    public void A_step_in_the_middle_of_another_does_nothing()
    {
        shire.Planned = false;
        town.Ask(Person(1), nearest, 0);
        towns["other"].Ask(Person(2), nearest, 0);
        shire.OnMoved = _ => towns.Step();
        shire.Planned = true;
        towns.Step();
        Assert.False(town.Waits || towns["other"].Waits);
        // Nor does one from within who may go where, in a town that takes a few of them.
        AllTowns large = shire.Make(askedAtOnce: 1);
        shire.May = (_, _, _) =>
        {
            large.Step();
            return true;
        };
        shire.OnMoved = null;
        large[Village].Ask(Person(4), nearest, 0);
        large[Village].Share(0, Enumerable.Range(1, 3).Select(i => new Seeker(Person(i), [new(Bed, Home)], i)));
        while (large[Village].Waits) large.Step();
        Assert.Equal("3sleep0 3sleep1 3sleep2 1sleep0", At(large[Village], 1, 2, 3, 4));
    }

    [Fact]
    public void To_look_up_where_somebody_is_allocates_nothing()
    {
        town.Share(0, [new Seeker(Person(1), [new(Bed, Home)])]);
        town.SpotOf(Person(1));
        Assert.Equal((0, 0), (Memory.Least(20, () => town.Of(Person(1))), Memory.Least(20, () => town.SpotOf(Person(1)))));
    }

    /// <summary>Whichever is looked at first stays there: of two houses that name one point, and of a spot that is new and one that was there.</summary>
    [Theory]
    [InlineData(Inn, Forge)]
    [InlineData(Forge, Inn)]
    [InlineData(Building.OpenAir, Building.OpenAir)]
    public void No_two_stand_on_one_point_whichever_house_is_seen_first(int first, int second)
    {
        AllTowns all = new(shire, shire, new Mover());
        TownSpot Here(string name, GoodFor what) => new(name, what, new Spot(Village, new(5, 0, 5)));
        shire.SpotsOf[(Village, Inn)] = [Here("a", Chair)];
        shire.SpotsOf[(Village, Forge)] = [Here("b", Bench)];
        shire.SpotsOf[(Village, Building.OpenAir)] = first == Building.OpenAir ? [Here("c", Well)] : [];
        all[Village].LookUpClose(first);
        all.Step(100);
        Vector3 its = all[Village].LookUpClose(first)![0].At!.Value.Feet;
        if (first == second)
        {
            shire.SpotsOf[(Village, first)] = [Here("new", Window), Here("c", Well)];
            all[Village].Say(new BuildingChange(first) { Rooms = [new(Well, 1), new(Window, 1)] });
        }
        all[Village].LookUpClose(second);
        all.Step(100);
        Assert.Equal(its, all[Village].LookUpClose(first)![^1].At!.Value.Feet);
        Assert.Equal(2, new[] { first, second }.SelectMany(house => all[Village].LookUpClose(house)!).Select(spot => spot.At!.Value.Feet).Distinct().Count());
        // Also when all of them are looked at once more.
        all[Village].LookAgain(_ => true);
        all.Step(100);
        Assert.Equal(its, all[Village].LookUpClose(first)![^1].At!.Value.Feet);
    }

    /// <summary>
    /// A spot was moved off its point, because something stands there, before anybody knew of one that was named right where it is now: in another house, or a new one in the open. The first stays, and
    /// the second goes beside it, also when all are looked at again. Two chairs that were named close together stay where they are.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nobody_is_put_where_somebody_was_moved_to(bool inTheOpen)
    {
        AllTowns all = new(shire, shire, new Mover { Blocked = new(5, 0, 5) });
        Town one = all[Village];
        int first = inTheOpen ? Building.OpenAir : Inn, second = inTheOpen ? Building.OpenAir : Forge;
        TownSpot At(string name, GoodFor what, Vector3 feet) => new(name, what, new Spot(Village, feet));
        TownSpot porch = At("porch", first == Inn ? Chair : Well, new(5, 0, 5));
        shire.SpotsOf[(Village, Building.OpenAir)] = [];
        shire.SpotsOf[(Village, first)] = [porch];
        one.LookUpClose(first);
        all.Step(100);
        Vector3 moved = one.LookUpClose(first)![0].At!.Value.Feet;
        Assert.NotEqual(porch.At.Feet, moved);
        TownSpot[] later = [At("later", Bench, moved), At("chair 1", Bench, new(30, 0, 30)), At("chair 2", Bench, new(30.3f, 0, 30))];
        shire.SpotsOf[(Village, second)] = inTheOpen ? [porch, .. later] : later;
        if (inTheOpen) one.Say(new BuildingChange(second) { Rooms = [new(Well, 1), new(Bench, 3)] });
        one.LookUpClose(second);
        all.Step(100);
        for (int again = 0; again < 2; again++)
        {
            SeenSpot[] seen = [.. new[] { first, second }.Distinct().SelectMany(house => one.LookUpClose(house)!)];
            Assert.Equal(moved, seen[0].At!.Value.Feet);
            Assert.InRange(Vector3.Distance(moved, seen[1].At!.Value.Feet), .6f, 2);
            Assert.Equal(later[1..].Select(spot => spot.At), seen[2..].Select(spot => spot.At!.Value));
            one.LookAgain(_ => true);
            all.Step(100);
        }
    }

    /// <summary>Open ground, on which one may be moved a little to eight sides.</summary>
    private sealed class Mover : ISpotCheck
    {
        internal Vector3? Blocked { get; init; }

        public bool IsReady(in Spot at) => true;

        public Spot? Check(TownSpot spot, Func<Spot, bool> mayMoveTo)
        {
            for (int i = 0; i < 9; i++)
            {
                Spot to = spot.At with { Feet = spot.At.Feet + (i == 0 ? Vector3.Zero : new Vector3(MathF.Sin(i * MathF.PI / 4), 0, MathF.Cos(i * MathF.PI / 4)) * .9f) };
                if (to.Feet != Blocked && mayMoveTo(to)) return to;
            }
            return null;
        }
    }

    private sealed class Throws<T> : IReadOnlyList<T>
    {
        public T this[int index] => throw new TimeoutException();
        public int Count => throw new TimeoutException();
        public IEnumerator<T> GetEnumerator() => throw new TimeoutException();
        IEnumerator IEnumerable.GetEnumerator() => throw new TimeoutException();
    }
}
