using System.Diagnostics;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using AllTowns = RustyWorlds.Towns.Towns;
using Xunit.Abstractions;
using static RustyWorlds.Tests.Towns.Shire;

namespace RustyWorlds.Tests.Towns;

/// <summary>What a town says about itself, who has which place in it, and what is told and saved when something changes.</summary>
public sealed class TownsTests(ITestOutputHelper output)
{
    private readonly Shire shire = new();

    [Fact]
    public void A_question_about_a_thousand_towns_loads_none_of_them()
    {
        AllTowns towns = shire.Make();
        int beds = 0, inns = 0;
        for (int i = 0; i < 1000; i++)
        {
            Town town = towns[$"town {i}"];
            beds += town.RoomFor(GuestBed);
            inns += town.Buildings.Count(building => building.Kind == "inn");
        }
        Assert.Equal((6000, 1000), (beds, inns));
        Assert.Equal((1000, 0, 0), (shire.ListsAsked, shire.PlansAsked, shire.SpotsAsked));
        Assert.Empty(towns.Read());
    }

    [Fact]
    public void Where_things_stand_is_asked_without_the_spots()
    {
        Town town = shire.Make()[Village];
        Assert.Equal(new Vector3(20, 0, 0), town.Plan!.SiteOf(Inn)!.Middle);
        Assert.Equal("front", town.Plan!.SiteOf(Inn)!.Doors.Single().Name);
        Assert.Null(town.Plan!.SiteOf(Building.OpenAir));
        Assert.Equal((1, 0), (shire.PlansAsked, shire.SpotsAsked));
        // A farm has no streets, and a camp no buildings.
        shire.Lists["camp"] = [new(Building.OpenAir, "The fire", "camp", [new(GuestBed, 3)])];
        shire.Plans["camp"] = TownPlan.Empty;
        Town camp = shire.Make()["camp"];
        Assert.True(camp.Share(0, [new Seeker(Person(1), [new(GuestBed, Near: Vector3.One)])]));
        Assert.Empty(camp.Without);
        Assert.NotNull(camp.SpotOf(Person(1)));
        Assert.Empty(camp.WaysIn(.75f)!);
    }

    [Fact]
    public void Everybody_sleeps_at_home_and_whose_home_is_gone_goes_down_their_list()
    {
        Town town = shire.Make()[Village];
        Seeker[] family = [.. Enumerable.Range(1, 4).Select(i => Sleeper(i, Home))];
        Assert.True(town.Share(0, family));
        Assert.Empty(town.Without);
        Assert.All(family, one => Assert.Equal(Home, town.Of(one.Who)!.Value.Building));
        Assert.Equal(4, family.Select(one => town.Of(one.Who)!.Value.Index).Distinct().Count());

        // The house still stands there and has no beds. One goes to the aunt, and the others to the inn.
        town.Say(new BuildingChange(Home) { Rooms = [new(Window, 2)] });
        Assert.Equal([Inn, Inn, Inn, Aunt], family.Select(one => town.Of(one.Who)!.Value.Building).Order());
        Assert.Equal("BuildingChange", shire.Told[0]);
        Assert.Equal(4, shire.Told.Count(line => line.Contains(" 3 to ")));
        Assert.Equal(2, town.BuildingOf(Home)!.RoomFor(Window));
        Assert.Equal("Hill house", town.BuildingOf(Home)!.Name);
    }

    [Fact]
    public void A_house_is_lost_and_rebuilt_with_a_save_in_between_and_the_same_people_live_in_it()
    {
        Seeker[] all = [.. Enumerable.Range(1, 4).Select(i => Sleeper(i, Home)), .. Enumerable.Range(5, 3).Select(i => Sleeper(i, Forge))];
        AllTowns first = shire.Make();
        first[Village].Share(0, all);
        Dictionary<ActorId, Seat?> home = all.ToDictionary(one => one.Who, one => first[Village].Of(one.Who));
        first[Village].Say(new BuildingChange(Home) { Gone = true });
        Assert.Null(first[Village].BuildingOf(Home));
        Assert.Null(first[Village].Plan!.SiteOf(Home));
        first[Village].Share(1, all);
        Dictionary<ActorId, Seat?> away = all.ToDictionary(one => one.Who, one => first[Village].Of(one.Who));

        Town loaded = Loaded(first)[Village];
        loaded.Share(1, all);
        Assert.Equal(away, all.ToDictionary(one => one.Who, one => loaded.Of(one.Who)));
        // It is built again a storey higher, under another name. It still has its number.
        loaded.Say(new BuildingChange(Home) { Name = "New Hill house", Rooms = [new(Bed, 6)] });
        loaded.Share(2, all);
        Assert.Equal(home, all.ToDictionary(one => one.Who, one => loaded.Of(one.Who)));
        loaded.Say(new BuildingChange(Home));
        Assert.Equal("Hill house", loaded.BuildingOf(Home)!.Name);
    }

    [Fact]
    public void Where_there_is_less_room_up_close_the_last_to_come_goes_on_and_it_stays_so()
    {
        // The game said six, and there are five.
        shire.SpotsOf[(Village, Inn)] = [.. Named(Village, GuestBed, 5, Inn)];
        Seeker[] guests = [.. Enumerable.Range(1, 6).Select(i => new Seeker(Person(i), [new(GuestBed, Inn), new(GuestBed, Aunt)], 0, (ulong)i))];
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        Assert.True(town.Share(0, guests));
        Assert.Empty(town.Without);
        Assert.All(guests, one => Assert.Equal(Inn, town.Of(one.Who)!.Value.Building));
        Assert.Equal(6, town.BuildingOf(Inn)!.RoomFor(GuestBed));

        Assert.NotNull(town.SpotOf(Person(1)));
        Assert.Equal(["1006 1 to 4"], shire.Told);
        Assert.Equal(5, town.BuildingOf(Inn)!.RoomFor(GuestBed));
        Assert.NotNull(town.SpotOf(Person(6)));

        // From afar, after loading, it still is five.
        Town loaded = Loaded(towns)[Village];
        int asked = shire.SpotsAsked;
        Assert.Equal(5, loaded.BuildingOf(Inn)!.RoomFor(GuestBed));
        Assert.True(loaded.Share(0, guests));
        Assert.Empty(loaded.Without);
        Assert.All(guests, one => Assert.Equal(town.Of(one.Who), loaded.Of(one.Who)));
        Assert.Equal(asked, shire.SpotsAsked);
        // Until the game says that something has changed there.
        loaded.Say(new BuildingChange(Inn) { Rooms = [new(GuestBed, 7)] });
        Assert.Equal(7, loaded.BuildingOf(Inn)!.RoomFor(GuestBed));
    }

    [Fact]
    public void Nobody_is_sent_to_a_spot_where_nobody_can_stand_and_nobody_is_left_over()
    {
        Seeker[] guests = [.. Enumerable.Range(1, 6).Select(i => new Seeker(Person(i), [new(GuestBed, Inn), new(GuestBed, Aunt)], 0, (ulong)i))];
        shire.Bad.Add($"{Inn} {GuestBed} 2");
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        town.Share(0, guests);
        Assert.Equal([0, 1, 2, 3, 4, 5], guests.Select(one => town.Of(one.Who)!.Value.Index));
        List<Spot?> spots = [.. guests.Select(one => town.SpotOf(one.Who))];
        Assert.DoesNotContain(null, spots);
        spots = [.. guests.Select(one => town.SpotOf(one.Who))];
        Assert.Equal(6, spots.Distinct().Count());
        // The last to come goes on, whoever had the bad one gets theirs, and nobody else gets up.
        Assert.Equal([0, 1, 5, 3, 4], guests.Take(5).Select(one => town.Of(one.Who)!.Value.Index));
        Assert.Equal(["1003 1 to 1", "1006 1 to 4"], shire.Told);
        Assert.Equal(Aunt, town.Of(Person(6))!.Value.Building);

        Town loaded = Loaded(towns)[Village];
        loaded.Share(0, guests);
        Assert.Equal(spots, guests.Select(one => loaded.SpotOf(one.Who)));
    }

    [Fact]
    public void Whoever_named_more_spots_than_they_said_has_some_to_spare()
    {
        shire.SpotsOf[(Village, Inn)] = [.. Named(Village, GuestBed, 8, Inn)];
        shire.Bad.Add($"{Inn} {GuestBed} 0");
        Town town = shire.Make()[Village];
        Seeker[] guests = [.. Enumerable.Range(1, 8).Select(i => new Seeker(Person(i), [new(GuestBed, Inn)], 0, (ulong)i))];
        Assert.True(town.Share(0, guests));
        Assert.Equal([Person(7), Person(8)], town.Without);
        foreach (Seeker one in guests) town.SpotOf(one.Who);
        Assert.Equal([6, 1, 2, 3, 4, 5], guests.Take(6).Select(one => town.Of(one.Who)!.Value.Index));
        Assert.Equal(6, town.BuildingOf(Inn)!.RoomFor(GuestBed));
    }

    [Fact]
    public void The_full_inn_is_shared_out_by_each_guests_number_for_that_day_and_the_rest_go_home()
    {
        Town town = shire.Make()[Village];
        Seeker[] Evening(long day) => [.. Enumerable.Range(1, 14).Select(i => new Seeker(Person(i), [new(Chair, Inn), new(Bed)], 0, Seeker.DrawOf(Person(i), day)))];
        ActorId[] AtTheInn(long day)
        {
            Assert.True(town.Share(day, Evening(day)));
            Assert.Empty(town.Without);
            return [.. Evening(day).Select(one => one.Who).Where(who => town.Of(who)!.Value.For == Chair)];
        }
        ActorId[] monday = AtTheInn(1), tuesday = AtTheInn(2);
        Assert.Equal(10, monday.Length);
        Assert.NotEqual(monday, tuesday);
        Assert.Equal(monday, AtTheInn(1));
        // In whatever order they are named.
        town.Share(3, [.. Evening(1).Reverse()]);
        Assert.Equal(monday, Evening(1).Select(one => one.Who).Where(who => town.Of(who)!.Value.For == Chair));
    }

    [Fact]
    public void Two_workers_who_want_the_same_spot_are_sorted_out_by_a_fixed_order()
    {
        Town town = shire.Make()[Village];
        // The counter first, then a helper's place, and then anything nearby.
        Choice[] work = [new(Counter, Inn), new(Help, Inn), new(Help, Near: new(20, 0, 0)), new(Well)];
        Seeker[] staff = [.. Enumerable.Range(1, 6).Select(i => new Seeker(Person(i), work, i))];
        Assert.True(town.Share(0, staff.Reverse()));
        Assert.Empty(town.Without);
        Assert.Equal([new(Inn, Counter, 0), new(Inn, Help, 0), new(Inn, Help, 1), new(Forge, Help, 0), new(Building.OpenAir, Well, 0), new Seat(Building.OpenAir, Well, 1)], staff.Select(one => town.Of(one.Who)!.Value));
    }

    [Fact]
    public void Whoever_may_not_use_a_house_at_that_hour_isnt_sent_there()
    {
        shire.May = (who, building, at) => building.Number != Inn || at < 22 && who != Person(2);
        Town town = shire.Make()[Village];
        Seeker[] two = [new(Person(1), [new(GuestBed)]), new(Person(2), [new(GuestBed)])];
        Assert.True(town.Share(20, two));
        Assert.Empty(town.Without);
        Assert.Equal([Inn, Aunt], two.Select(one => town.Of(one.Who)!.Value.Building));
        Assert.True(town.Share(23, two));
        Assert.Equal([Person(2)], town.Without);
        Assert.Null(town.NearestFree(Person(3), GuestBed, Vector3.Zero, 23));
        Assert.Equal(Inn, town.NearestFree(Person(3), GuestBed, Vector3.Zero, 20)!.Number);
    }

    [Fact]
    public void Whoever_comes_in_addition_gets_what_is_free_and_that_is_so_after_loading()
    {
        Seeker[] guests = [.. Enumerable.Range(1, 5).Select(i => new Seeker(Person(i), [new(GuestBed, Inn), new(Bed)], 0, (ulong)i))];
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        town.Share(0, guests);
        Choice[] list = [new(GuestBed, Inn), new(GuestBed, Aunt)];
        Assert.Equal(new Seat(Inn, GuestBed, 5), town.Ask(Person(10), list, 1));
        Assert.Equal(new Seat(Aunt, GuestBed, 0), town.Ask(Person(11), list, 1));
        Assert.Null(town.Ask(Person(12), list, 1));
        Assert.Equal(0, town.Free(Inn, GuestBed));

        // They keep it in the next part of the day, and then one of the others goes home.
        Seeker[] six = [.. guests, new(Person(6), [new(GuestBed, Inn), new(Bed)], 0, 6)];
        town.Share(2, six);
        Assert.Equal(new Seat(Inn, GuestBed, 5), town.Of(Person(10)));
        Assert.Equal(Bed, town.Of(Person(6))!.Value.For);
        // When they leave it is free, and nobody moves up in the middle of the evening. Nor does anybody after loading.
        town.GiveUp(Person(10));
        Assert.Null(town.Of(Person(10)));
        Assert.Equal(1, town.Free(Inn, GuestBed));
        Town loaded = Loaded(towns)[Village];
        loaded.Share(2, six);
        foreach (int i in Enumerable.Range(1, 12)) Assert.Equal(town.Of(Person(i)), loaded.Of(Person(i)));
        Assert.Equal(new Seat(Inn, GuestBed, 5), loaded.Ask(Person(12), list, 3));
        loaded.Share(4, six);
        Assert.Equal(new Seat(Inn, GuestBed, 5), loaded.Of(Person(12)));
        loaded.GiveUp(Person(12));
        loaded.Share(5, six);
        Assert.Equal(new Seat(Inn, GuestBed, 5), loaded.Of(Person(6)));
    }

    [Fact]
    public void A_guest_whose_place_is_lost_goes_down_their_list_too()
    {
        Town town = shire.Make()[Village];
        town.Share(0, []);
        town.Ask(Person(1), [new(GuestBed, Aunt), new(GuestBed, Inn)], 0);
        town.Ask(Person(2), [new(GuestBed, Inn)], 0);
        town.Say(new BuildingChange(Aunt) { Rooms = [] });
        Assert.Equal(new Seat(Inn, GuestBed, 1), town.Of(Person(1)));
        town.Say(new BuildingChange(Inn) { Gone = true });
        Assert.Null(town.Of(Person(1)));
        Assert.Equal(["BuildingChange", "1001 4 to 1", "BuildingChange", "1001 1 to nowhere", "1002 1 to nowhere"], shire.Told);
    }

    [Fact]
    public void A_gate_shuts_and_a_wall_gets_a_hole_and_whoever_relied_on_them_is_told()
    {
        const float person = .75f, wagon = 1.25f;
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        ActorId carter = Person(1), stroller = Person(2);
        town.Rely(carter, "west gate", "lane");
        town.Rely(stroller, "lane");
        Assert.Equal(["west gate"], town.WaysIn(wagon, 2.5f)!.Select(way => way.Name));
        Assert.Empty(town.WaysIn(wagon, 4.5f)!);

        town.Say(new WayInChange("west gate") { Open = false });
        Assert.Empty(town.WaysIn(person)!);
        town.Say(new WayInChange("gap") { At = new Spot(Village, new(50, 0, -20), MathF.PI), Width = 1 });
        Assert.Equal(["gap"], town.WaysIn(person)!.Select(way => way.Name));
        Assert.Empty(town.WaysIn(wagon)!);
        // Rubble lies in one place, and before it one still gets through.
        town.Say(new StreetChange("rubble", "lane", new Narrow(40, 46, .8f)));
        Assert.Equal((.8f, 4, 4), (town.Plan!.Streets.Single().WidthBetween(), town.Plan!.Streets.Single().WidthBetween(0, 39), town.Plan!.Streets.Single().WidthBetween(100, 47)));
        Assert.Equal(["WayInChange", "1001 relied on it", "WayInChange", "StreetChange", "1001 relied on it", "1002 relied on it"], shire.Told);

        Town loaded = Loaded(towns)[Village];
        Assert.Equal(["gap"], loaded.WaysIn(person)!.Select(way => way.Name));
        Assert.Equal(.8f, loaded.Plan!.Streets.Single().WidthBetween(90, 45));
        loaded.Say(new StreetChange("cart", "lane", new Narrow(10, 12, 2)));
        loaded.Say(new StreetChange("rubble", "lane", null));
        Assert.Equal(2, loaded.Plan!.Streets.Single().WidthBetween());
        loaded.Say(new StreetChange("cart", "lane", null));
        // A gap stays where it is when it gets wider.
        loaded.Say(new WayInChange("gap") { Width = 2 });
        Assert.Equal((2, 50f), loaded.WaysIn(wagon)!.Select(way => (way.Width, way.At.Feet.X)).Single());
        loaded.Say(new WayInChange("gap"));
        loaded.Say(new WayInChange("west gate"));
        Assert.Equal(["west gate"], loaded.WaysIn(wagon)!.Select(way => way.Name));
        Assert.Equal(4, loaded.Plan!.Streets.Single().WidthBetween());
        Assert.Throws<ArgumentException>(() => loaded.Say(new StreetChange("rubble", "lane", new Narrow(4, 2, 1))));
        Assert.Throws<KeyNotFoundException>(() => loaded.Say(new WayInChange("east gate") { Open = false }));
        Assert.Throws<KeyNotFoundException>(() => loaded.Say(new BuildingChange(77) { Gone = true }));
        // Whether or not anybody has asked where things stand.
        AllTowns others = shire.Make();
        Assert.Throws<KeyNotFoundException>(() => others[Village].Say(new StreetChange("rubble", "no such street", new Narrow(0, 1, 0))));
        Assert.Throws<ArgumentException>(() => others[Village].Say(new BuildingChange(Home) { Rooms = [new(Bed, -1)] }));
        Assert.Throws<ArgumentException>(() => others[Village].Say(new BuildingChange(Home) { Rooms = [new(Bed, 1), new(Bed, 1)] }));
        Assert.Empty(others.Read());
    }

    [Fact]
    public void A_town_made_otherwise_is_asked_again_and_what_was_said_of_it_holds()
    {
        Town town = shire.Make()[Village];
        Seeker[] all = [.. Enumerable.Range(1, 3).Select(i => Sleeper(i, Forge))];
        town.Share(0, all);
        town.Say(new BuildingChange(Inn) { Name = "The Crane" });
        shire.Lists[Village] = [.. shire.Lists[Village].Select(one => one.Number == Home ? one with { Kind = "workshop", Rooms = [new(Bed, 4), new(Bench, 2)] } : one)];
        town.Say(new MadeAnew([Home]));
        Assert.Equal(("workshop", 2, "The Crane"), (town.BuildingOf(Home)!.Kind, town.BuildingOf(Home)!.RoomFor(Bench), town.BuildingOf(Inn)!.Name));
        Assert.All(all, one => Assert.Equal(Forge, town.Of(one.Who)!.Value.Building));
        Assert.Equal(["BuildingChange", "MadeAnew"], shire.Told);
    }

    [Fact]
    public void Spots_are_looked_at_a_few_at_a_time_and_only_where_ground_is()
    {
        shire.Loaded = false;
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        town.Share(0, [new Seeker(Person(1), [new(GuestBed, Inn)])]);
        Assert.Null(town.SpotOf(Person(1)));
        Assert.Equal(21, towns.Waiting);
        towns.Step(4);
        Assert.Empty(shire.Checked);
        shire.Loaded = true;
        towns.Step(4);
        Assert.Equal(4, shire.Checked.Count);
        // Whoever needs theirs at once doesn't wait for their turn. All the beds beside it are looked at too, before anybody lies down.
        Assert.NotNull(town.SpotOf(Person(1)));
        Assert.All(town.LookUpClose(Inn)!.Where(spot => spot.Named.For == GuestBed), spot => Assert.True(spot.Checked));
        Assert.Contains(town.LookUpClose(Inn)!, spot => !spot.Checked);
        towns.Step(int.MaxValue);
        // With the two that lie in the open, since they may be right beside one that is moved.
        Assert.Equal((23, 0), (shire.Checked.Distinct().Count(), towns.Waiting));
        Assert.Equal(23, shire.Checked.Count);
        Assert.All(town.LookUpClose(Inn)!, spot => Assert.True(spot.Checked));
        Assert.Equal(0, Memory.Least(5, () => towns.Step()));
    }

    /// <summary>Wandering #12696: water that rises has only the quay looked at again, and when it falls the quay is there again.</summary>
    [Fact]
    public void When_water_rises_only_what_it_touches_is_looked_at_again()
    {
        AllTowns towns = shire.Make();
        Town town = towns[Village];
        town.LookUpClose(Inn);
        town.LookUpClose(Forge);
        for (int i = 0; i < 40; i++) towns.Step();
        shire.Checked.Clear();
        Spot low = town.LookUpClose(Inn)!.First(spot => spot.Named.For == GuestBed).Named.At;
        shire.Bad.Add($"{Inn} {GuestBed} 0");
        town.LookAgain(at => at == low);
        towns.Step(100);
        Assert.Equal([$"{Inn} {GuestBed} 0"], shire.Checked);
        Assert.Equal(5, town.BuildingOf(Inn)!.RoomFor(GuestBed));
        // Also when the game was loaded in between.
        shire.Bad.Clear();
        towns = Loaded(towns);
        town = towns[Village];
        Assert.Equal(5, town.BuildingOf(Inn)!.RoomFor(GuestBed));
        town.LookAgain(at => at == low);
        towns.Step(100);
        // Once more, and this time it is saved before anybody has looked.
        AllTowns again = Loaded(towns);
        town.LookUpClose(Inn);
        towns.Step(100);
        again[Village].LookUpClose(Inn);
        again.Step(100);
        Assert.Equal((6, 6), (town.BuildingOf(Inn)!.RoomFor(GuestBed), again[Village].BuildingOf(Inn)!.RoomFor(GuestBed)));
        Assert.Empty(towns.Read());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_is_to_be_looked_at_again_waits_until_somebody_is_near(bool saved)
    {
        AllTowns towns = shire.Make();
        shire.Bad.Add($"{Inn} {GuestBed} 0");
        Spot low = towns[Village].LookUpClose(Inn)!.First(spot => spot.Named.For == GuestBed).Named.At;
        towns.Step(100);
        shire.Bad.Clear();
        if (!saved) towns.LetGo(Village);
        shire.SpotsOf[(Village, Inn)] = null;
        towns[Village].LookAgain(at => at == low);
        if (saved) towns = Loaded(towns);
        shire.SpotsOf.Clear();
        Assert.Equal(5, towns[Village].BuildingOf(Inn)!.RoomFor(GuestBed));
        towns[Village].LookUpClose(Inn);
        towns.Step(100);
        Assert.Equal(6, towns[Village].BuildingOf(Inn)!.RoomFor(GuestBed));
    }

    [Fact]
    public void What_is_told_may_lead_to_the_next_change()
    {
        Town town = shire.Make()[Village];
        Seeker[] all = [.. Enumerable.Range(1, 4).Select(i => Sleeper(i, Home))];
        town.Share(0, all);
        shire.OnChanged = it =>
        {
            shire.OnChanged = null;
            it.Say(new BuildingChange(Aunt) { Gone = true });
        };
        town.Say(new BuildingChange(Home) { Gone = true });
        Assert.All(all, one => Assert.Equal(Inn, town.Of(one.Who)!.Value.Building));
        // Each hears it once, and only where they are in the end.
        Assert.Equal(["1001 3 to 1", "1002 3 to 1", "1003 3 to 1", "1004 3 to 1"], shire.Told.Where(line => line.Contains(" to ")).Order());
    }

    [Fact]
    public void A_town_nobody_is_near_to_is_let_go_and_keeps_what_has_changed()
    {
        AllTowns towns = shire.Make();
        Seeker[] all = [.. Enumerable.Range(1, 4).Select(i => Sleeper(i, Home))];
        towns[Village].Share(0, all);
        towns[Village].Say(new BuildingChange(Home) { Gone = true });
        Seat?[] before = [.. all.Select(one => towns[Village].Of(one.Who))];
        towns.LetGo(Village);
        Assert.Null(towns[Village].Of(all[0].Who));
        Assert.Null(towns[Village].BuildingOf(Home));
        towns[Village].Share(0, all);
        Assert.Equal(before, all.Select(one => towns[Village].Of(one.Who)));
        // Somebody may have kept hold of it, and rely on its street.
        Town kept = towns["far away"];
        shire.Lists["far away"] = shire.Lists[Village];
        kept.Rely(Person(1), "lane");
        towns.LetGo("far away");
        Assert.Same(kept, towns["far away"]);
        kept.Say(new StreetChange("rubble", "lane", new Narrow(0, 1, 0)));
        Assert.Equal("1001 relied on it", shire.Told[^1]);
    }

    /// <summary>
    /// A town the size of the largest in Dagger. How long each takes is in the test's output. The limits are loose, because the machine may be
    /// busy, and only say that nothing here grows with the square of the town.
    /// </summary>
    [Fact]
    public void A_days_change_of_places_in_a_very_large_town_isnt_felt()
    {
        const int houses = 1200, inns = 40, people = 4000;
        shire.Lists["city"] = [.. Enumerable.Range(1, houses).Select(i => new Building(i, $"{i}", "house", i <= inns ? [new(Bed, 4), new(GuestBed, 6), new(Chair, 20)] : [new(Bed, 4), new(Bench, 2)]))];
        shire.Plans["city"] = new TownPlan([.. Enumerable.Range(1, houses).Select(i => House(i, new(i % 40 * 16, 0, i / 40 * 16)))], [], []);
        AllTowns towns = shire.Make();
        Town town = towns["city"];
        double quickest = 0;
        Seeker[] Part(int day) => [.. Enumerable.Range(0, people).Select(i => new Seeker(Person(i), i % 4 == day % 4
            ? [new(Chair, Near: town.Plan!.SiteOf(1 + i % houses)!.Middle), new(Bed, 1 + i / 4)] : [new(Bed, 1 + i / 4), new(Bed)], 0, Seeker.DrawOf(Person(i), day)))];
        Seeker[][] parts = [.. Enumerable.Range(0, 6).Select(Part)];
        Assert.False(town.Share(0, parts[0]));
        int steps = Finish().Steps;
        Assert.InRange(steps, 1, 6);
        Assert.Empty(town.Without);
        double share = Least(part => town.Share(part, parts[part])), longest = quickest;
        double bed = Least(_ => town.NearestFree(Person(9999), GuestBed, new(300, 0, 200), 0));
        double lost = Least(part => town.Say(new BuildingChange(500 + part) { Gone = true }));
        for (int inn = 1; inn <= inns; inn++) shire.Bad.Add($"{inn} {Chair} 3");
        double less = Least(part =>
        {
            town.LookUpClose(part);
            towns.Step(100);
        });
        double thirty = Least(part =>
        {
            for (int i = 0; i < 30; i++) town.Say(new BuildingChange(600 + part * 30 + i) { Gone = true });
        });
        double saved = Least(_ => towns.Read());
        output.WriteLine($"{people} people in {houses} buildings: sharing out {share:F2} ms, then {steps} steps of {longest:F2} ms at most, the nearest free bed {bed:F4} ms, a house lost {lost:F2} ms, thirty of them {thirty:F2} ms, a chair missing in an inn {less:F2} ms, a save {saved:F2} ms");
        Assert.InRange(share, 0, 100);
        Assert.InRange(bed, 0, 5);
        Assert.InRange(lost, 0, 50);
        Assert.InRange(thirty, 0, 500);
        Assert.InRange(less, 0, 50);
        Assert.InRange(saved, 0, 200);

        // How many steps it takes until all of it counts, and how long the longest is.
        (int Steps, double Longest) Finish()
        {
            (int steps, double longest) = (0, 0);
            for (; town.Waits; steps++)
            {
                long from = Stopwatch.GetTimestamp();
                towns.Step(0);
                longest = Math.Max(longest, Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            }
            return (steps, longest);
        }

        // Also how long the longest step was that went on with it, the time that was the least.
        double Least(Action<int> once)
        {
            double least = quickest = double.MaxValue;
            for (int part = 1; part <= 5; part++)
            {
                long from = Stopwatch.GetTimestamp();
                once(part);
                least = Math.Min(least, Stopwatch.GetElapsedTime(from).TotalMilliseconds);
                quickest = Math.Min(quickest, Finish().Longest);
            }
            return least;
        }
    }

    private AllTowns Loaded(AllTowns towns) => shire.Loads(towns);
}
