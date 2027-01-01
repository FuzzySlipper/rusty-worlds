using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Towns;
using RustyWorlds.Tests.Weather;
using RustyWorlds.Towns;
using RustyWorlds.Weather;
using AllTowns = RustyWorlds.Towns.Towns;
using Stay = RustyWorlds.Days.Stay;
using static RustyWorlds.Tests.Towns.Shire;

namespace RustyWorlds.Tests.Days;

/// <summary>
/// Living-world town routines (#13397): <see cref="OpeningHours"/>, <see cref="WeatherShelter"/>,
/// <see cref="SocialVisits"/>, and composable <see cref="DayOverrides"/> across capacity limits, overnight windows,
/// time jumps, saves, and zero-allocation steady-state queries.
/// </summary>
public sealed class TownRoutinesTests
{
    private static readonly ActorId[] Villagers = [.. Enumerable.Range(1, 15).Select(Person)];

    [Fact]
    public void OpeningHours_handles_daytime_overnight_closed_always_open_and_midnight_continuity()
    {
        OpeningHours shop = new(8, 20);
        Assert.False(shop.WrapsOvernight);
        Assert.False(shop.IsOpen(7.99));
        Assert.True(shop.IsOpen(8.0));
        Assert.True(shop.IsOpen(19.99));
        Assert.False(shop.IsOpen(20.0));
        Assert.Equal((8.0, 20.0), shop.CurrentWindow(12.0));
        Assert.Null(shop.CurrentWindow(21.0));
        Assert.Equal(8.0, shop.NextChange(6.0));
        Assert.Equal(20.0, shop.NextChange(8.0));
        Assert.Equal(32.0, shop.NextChange(20.0));

        // Overnight tavern: 18:00 -> 02:00 stays open across midnight and exposes the same continuous interval on both sides.
        OpeningHours tavern = new(18, 2);
        Assert.True(tavern.WrapsOvernight);
        Assert.False(tavern.IsOpen(17.5));
        Assert.True(tavern.IsOpen(18.0));
        Assert.True(tavern.IsOpen(23.5));
        Assert.True(tavern.IsOpen(24.0));
        Assert.True(tavern.IsOpen(25.5));
        Assert.False(tavern.IsOpen(26.0));
        Assert.Equal((18.0, 26.0), tavern.CurrentWindow(23.5));
        Assert.Equal((18.0, 26.0), tavern.CurrentWindow(24.5));
        Assert.Equal(26.0, tavern.NextChange(18.0));
        Assert.Equal(26.0, tavern.NextChange(25.0));
        Assert.Equal(42.0, tavern.NextChange(26.0));

        // Custom day length in seconds (86400s/day) formats to 24-hour HH:mm cleanly.
        OpeningHours inSeconds = new(8 * 3600, 20 * 3600, 86400);
        Assert.True(inSeconds.IsOpen(10 * 3600));
        Assert.False(inSeconds.IsOpen(21 * 3600));
        Assert.Equal("08:00", OpeningHours.FormatTime(inSeconds.Opens, inSeconds.DayLength));
        Assert.Equal("20:30", OpeningHours.FormatTime(20.5));

        // Closed and AlwaysOpen edge cases.
        OpeningHours closed = OpeningHours.Closed();
        Assert.True(closed.IsAlwaysClosed);
        Assert.False(closed.IsOpen(12.0));
        Assert.Equal(double.PositiveInfinity, closed.NextChange(12.0));

        OpeningHours open = OpeningHours.AlwaysOpen();
        Assert.True(open.IsAlwaysOpen);
        Assert.True(open.IsOpen(0.0));
        Assert.True(open.IsOpen(23.99));
        Assert.Equal(double.PositiveInfinity, open.NextChange(12.0));

        // Negative clock times still split deterministically.
        Assert.Equal(-1, shop.DayOf(-4.0));
        Assert.Equal(20.0, shop.TimeOfDay(-4.0));
        Assert.True(shop.IsOpen(-12.0)); // -12 is day -1, 12:00.

        // Validation guards.
        Assert.Throws<ArgumentOutOfRangeException>(() => new OpeningHours(8, 20, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OpeningHours(24, 6));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OpeningHours(8, 25));
    }

    [Fact]
    public void OpeningHours_fractional_boundaries_stay_consistent_on_later_days()
    {
        OpeningHours shop = new(8, 20 + 20.0 / 60.0);
        double close = shop.NextCloseAfter(34.0);
        Assert.False(shop.IsOpen(close));
        Assert.True(shop.IsOpen(shop.NextOpenAfter(close)));

        // Stress across many days and non-dyadic fractional boundaries (daytime and overnight).
        OpeningHours[] cases =
        [
            new(8, 20 + 20.0 / 60.0),
            new(8 + 10.0 / 60.0, 19 + 40.0 / 60.0),
            new(18 + 20.0 / 60.0, 2 + 10.0 / 60.0),
            new(7 + 1.0 / 7.0, 21 + 5.0 / 7.0),
        ];
        foreach (OpeningHours hours in cases)
        {
            for (int day = 0; day < 40; day++)
            {
                double probe = day * 24.0 + 10.0;
                double nextClose = hours.NextCloseAfter(probe);
                double nextOpen = hours.NextOpenAfter(probe);
                Assert.False(hours.IsOpen(nextClose), $"{hours} still open at NextCloseAfter({probe}) = {nextClose:R}");
                Assert.True(hours.IsOpen(nextOpen), $"{hours} not open at NextOpenAfter({probe}) = {nextOpen:R}");
                Assert.True(hours.NextChange(nextClose) > nextClose);
                Assert.True(hours.NextChange(nextOpen) > nextOpen);
            }
        }
    }

    [Fact]
    public void Weather_sheltering_staggers_entry_and_leave_respects_threshold_and_falls_back_when_inn_is_full()
    {
        Shire shire = new();
        // Give village 15 home beds + 10 inn chairs so all 15 outdoor walkers have fallback shelter at home when the inn fills.
        shire.Lists[Village] =
        [
            new(Building.OpenAir, "The green", "green", [new(Well, 15)]),
            new(Inn, "The Heron", "inn", [new(Chair, 10)]),
            new(Home, "Row houses", "house", [new(Bed, 15)]),
        ];
        AllTowns towns = shire.Make();
        WeatherReading reading = new(0.1, Since: 14.0, Until: 16.0);
        HashSet<ActorId> indoorsAlready = [Villagers[0]];
        InTown shelterWish = new(Village, [new(Chair, Inn), new(Bed, Home)]);
        InTown streetWish = new(Village, [new(Well, Building.OpenAir)]);

        WeatherShelter shelter = new(
            new PlainWeatherRules(
                needsShelter: (who, _) => !indoorsAlready.Contains(who),
                shelterFor: (_, _) => shelterWish),
            _ => reading)
        {
            Threshold = 0.3,
            MaxEnterJitter = 0.2,
            MaxLeaveJitter = 0.1,
        };

        Reasons reasons = new(towns,
            shelter.AsReason(),
            new Reason("street", (_, _) => new Stay("walks the street", Ends.On(18.0)) { InTown = streetWish }) { IsUsual = true });

        // 1. Light drizzle below threshold (0.1 < 0.3): nobody shelters.
        reasons.Begin(Village, Villagers, 14.5, day: 1);
        Assert.All(Villagers, who => Assert.Equal("street", reasons.Now(who, 14.5)!.Reason));

        // 2. Heavy rain begins at 14.0 with MaxEnterJitter = 0.2: people react at distinct individual delays (not lockstep).
        reading = new WeatherReading(0.8, Since: 14.0, Until: 16.0);
        double[] delays = [.. Villagers.Skip(1).Select(who => shelter.EnterDelayOf(who, day: 0))];
        Assert.True(delays.Distinct().Count() == delays.Length, "Each villager should have a distinct deterministic delay.");
        Assert.All(delays, d => Assert.InRange(d, 0.0, 0.2));

        // Mid-jitter (14.08): some outdoor villagers are sheltering already while slower ones are still walking outside.
        double mid = 14.08;
        int midSheltering = Villagers.Skip(1).Count(who => shelter.IsSheltering(who, mid));
        Assert.InRange(midSheltering, 1, Villagers.Length - 2);
        // NextChange finds the next individual jitter transition strictly after mid.
        double? nextJitter = shelter.NextChange(Villagers, mid);
        Assert.NotNull(nextJitter);
        Assert.True(nextJitter > mid && nextJitter <= 14.2);

        // Once full enter jitter has elapsed (14.25): all 14 exposed walkers shelter; Villagers[0] (already indoors) stays untouched.
        reasons.Begin(Village, Villagers, 14.25, day: 1);
        Assert.Equal("street", reasons.Now(Villagers[0], 14.25)!.Reason);
        Seat[] shelterSeats = [.. Villagers.Skip(1).Select(who =>
        {
            Being being = reasons.Now(who, 14.25)!;
            Assert.Equal("weather shelter", being.Reason);
            Assert.NotNull(being.Seat);
            return being.Seat!.Value;
        })];
        // No two people share a seat; 10 fill the inn chairs, remaining 4 fall back cleanly to home beds.
        Assert.Equal(shelterSeats.Length, shelterSeats.Distinct().Count());
        Assert.Equal(10, shelterSeats.Count(s => s.Building == Inn && s.For == Chair));
        Assert.Equal(4, shelterSeats.Count(s => s.Building == Home && s.For == Bed));

        // Determinism across save/reload.
        AllTowns loaded = shire.Loads(towns);
        Reasons afterLoad = new(loaded,
            shelter.AsReason(),
            new Reason("street", (_, _) => new Stay("walks the street", Ends.On(18.0)) { InTown = streetWish }) { IsUsual = true });
        afterLoad.Resume(Village, Villagers, 14.25, day: 1);
        for (int i = 0; i < Villagers.Length; i++)
            Assert.Equal(reasons.Now(Villagers[i], 14.25)!.Seat, afterLoad.Now(Villagers[i], 14.25)!.Seat);

        // 3. Rain stops at 16.0: MaxLeaveJitter = 0.1 means some villagers linger briefly at 16.04, and all are back out by 16.11.
        reading = new WeatherReading(0.0, LastEnded: 16.0);
        int lingering = Villagers.Skip(1).Count(who => shelter.IsSheltering(who, 16.04));
        Assert.InRange(lingering, 1, Villagers.Length - 2);
        Assert.All(Villagers.Skip(1), who => Assert.False(shelter.IsSheltering(who, 16.11)));
    }

    [Fact]
    public void Walker_stays_sheltered_after_arriving_indoors_until_weather_clears_while_indoor_worker_stays_put()
    {
        Shire shire = new();
        AllTowns towns = shire.Make();
        ActorId walker = Villagers[0], smith = Villagers[1];
        ActorId[] people = [walker, smith];

        // Track live physical indoor status: smith starts indoors at the forge; walker starts outdoors on the green.
        HashSet<ActorId> physicallyIndoors = [smith];
        WeatherReading reading = new(0.8, Since: 14.0, Until: 16.0);
        InTown innWish = new(Village, [new(Chair, Inn)]);
        InTown streetWish = new(Village, [new(Well, Building.OpenAir)]);
        InTown forgeWish = new(Village, [new(Bench, Forge)]);

        WeatherShelter shelter = new(
            new PlainWeatherRules(
                needsShelter: (who, _) => !physicallyIndoors.Contains(who),
                shelterFor: (_, _) => innWish),
            _ => reading)
        {
            Threshold = 0.3,
            MaxEnterJitter = 0.0,
            MaxLeaveJitter = 0.1,
        };

        Reasons reasons = new(towns,
            shelter.AsReason(),
            new Reason("work", (who, _) => who == smith
                ? new Stay("works at forge", Ends.On(18.0)) { InTown = forgeWish }
                : new Stay("walks the street", Ends.On(18.0)) { InTown = streetWish }) { IsUsual = true });

        // Rain begins: walker seeks shelter at the inn; smith (already indoors) stays at the forge.
        reasons.Begin(Village, people, 14.05, day: 0);
        Assert.Equal(("weather shelter", Inn), (reasons.Now(walker, 14.05)!.Reason, reasons.Now(walker, 14.05)!.Seat!.Value.Building));
        Assert.Equal(("work", Forge), (reasons.Now(smith, 14.05)!.Reason, reasons.Now(smith, 14.05)!.Seat!.Value.Building));

        // Walker physically arrives inside the inn -> NeedsShelter now returns false, yet repeated lookups MUST keep them sheltered!
        physicallyIndoors.Add(walker);
        for (double t = 14.1; t < 15.9; t += 0.25)
        {
            Being stillInside = reasons.Now(walker, t)!;
            Assert.Equal(("weather shelter", Inn), (stillInside.Reason, stillInside.Seat!.Value.Building));
            Assert.Equal(("work", Forge), (reasons.Now(smith, t)!.Reason, reasons.Now(smith, t)!.Seat!.Value.Building));
        }

        // Save and reload while walker is physically indoors: active shelter state persists without pulling in the smith.
        WeatherShelterState savedShelter = shelter.Read();
        AllTowns reloadedTowns = shire.Loads(towns);
        WeatherShelter reloadedShelter = new(
            new PlainWeatherRules(
                needsShelter: (who, _) => !physicallyIndoors.Contains(who),
                shelterFor: (_, _) => innWish),
            _ => reading)
        {
            Threshold = 0.3,
            MaxEnterJitter = 0.0,
            MaxLeaveJitter = 0.1,
        };
        reloadedShelter.Restore(savedShelter);
        Reasons reloadedReasons = new(reloadedTowns,
            reloadedShelter.AsReason(),
            new Reason("work", (who, _) => who == smith
                ? new Stay("works at forge", Ends.On(18.0)) { InTown = forgeWish }
                : new Stay("walks the street", Ends.On(18.0)) { InTown = streetWish }) { IsUsual = true });
        reloadedReasons.Resume(Village, people, 14.05, day: 0);
        Assert.Equal(("weather shelter", Inn), (reloadedReasons.Now(walker, 15.0)!.Reason, reloadedReasons.Now(walker, 15.0)!.Seat!.Value.Building));
        Assert.Equal(("work", Forge), (reloadedReasons.Now(smith, 15.0)!.Reason, reloadedReasons.Now(smith, 15.0)!.Seat!.Value.Building));

        // Rain clears at 16.0; after leave jitter expires (16.15), walker leaves the inn and returns to walking the street.
        reading = new WeatherReading(0.0, LastEnded: 16.0);
        reloadedReasons.Begin(Village, people, 16.15, day: 0);
        Assert.Equal(("work", Building.OpenAir), (reloadedReasons.Now(walker, 16.15)!.Reason, reloadedReasons.Now(walker, 16.15)!.Seat!.Value.Building));
        Assert.False(reloadedShelter.IsActivelySheltering(walker));
    }

    [Fact]
    public void Intervening_lookup_at_another_time_leaves_shelter_snapshot_and_active_shelter_unchanged()
    {
        Shire shire = new();
        AllTowns towns = shire.Make();
        ActorId walker = Villagers[0], other = Villagers[1];
        ActorId[] people = [walker, other];

        HashSet<ActorId> physicallyIndoors = [];
        InTown innWish = new(Village, [new(Chair, Inn)]);
        InTown streetWish = new(Village, [new(Well, Building.OpenAir)]);

        // Time-dependent weather: raining from 14..16, dry at 17; default MaxLeaveJitter = 0.
        WeatherShelter shelter = new(
            new PlainWeatherRules(
                needsShelter: (who, _) => !physicallyIndoors.Contains(who),
                shelterFor: (_, _) => innWish),
            at => at is >= 14.0 and < 16.0
                ? new WeatherReading(0.8, Since: 14.0, Until: 16.0)
                : new WeatherReading(0.0, LastEnded: at >= 16.0 ? 16.0 : null))
        {
            Threshold = 0.3,
        };

        Reasons reasons = new(towns,
            shelter.AsReason(),
            new Reason("street", (_, _) => new Stay("walks the street", Ends.On(20.0)) { InTown = streetWish }) { IsUsual = true });

        // Admit walker at 15 during rain, then move walker physically indoors.
        reasons.Begin(Village, people, 15.0, day: 0);
        Assert.Equal(("weather shelter", Inn), (reasons.Now(walker, 15.0)!.Reason, reasons.Now(walker, 15.0)!.Seat!.Value.Building));
        physicallyIndoors.Add(walker);

        WeatherShelterState snapshotBefore = shelter.Read();
        Assert.Contains(walker, snapshotBefore.Sheltering);

        // Read-only lookup for another villager at 17 (dry) must NOT clear retention or mutate Read().
        Being otherAt17 = reasons.Now(other, 17.0)!;
        Assert.Equal("street", otherAt17.Reason);
        Assert.False(shelter.IsSheltering(other, 17.0));

        WeatherShelterState snapshotAfter = shelter.Read();
        Assert.Equal(snapshotBefore.SpellSince, snapshotAfter.SpellSince);
        Assert.Equal(snapshotBefore.Sheltering, snapshotAfter.Sheltering);

        // Indoor walker at 15 MUST still hold the shelter reason and inn seat!
        Being walkerStillAt15 = reasons.Now(walker, 15.0)!;
        Assert.Equal(("weather shelter", Inn), (walkerStillAt15.Reason, walkerStillAt15.Seat!.Value.Building));

        // Only actual settlement / advancement at 17 clears retention and returns walker to the street.
        reasons.Begin(Village, people, 17.0, day: 0);
        Assert.Empty(shelter.Read().Sheltering);
        Assert.Equal(("street", Building.OpenAir), (reasons.Now(walker, 17.0)!.Reason, reasons.Now(walker, 17.0)!.Seat!.Value.Building));
    }

    [Fact]
    public void Weather_shelter_FromSkies_tracks_real_weather_front_arrival_and_clearing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            engine.Weather.SetFair(WeatherFair.Mild);
            Front storm = new("storm-1", Kinds.Downpour, born: 10, step: 4, [new(0, 0, 1), new(0, 0, 1)], radius: 5000);
            PushedFronts fronts = new(new StaticFronts([storm]));
            Skies skies = new(engine.Weather, fronts, hour: 1.0, every: 0.05);

            InTown shelterWish = new(Village, [new(Chair, Inn)]);
            WeatherShelter shelter = new(
                new PlainWeatherRules((_, _) => true, (_, _) => shelterWish),
                WeatherShelter.FromSkies(skies, x: 0, z: 0, covers: 0.2))
            {
                Threshold = 0.5,
                MaxEnterJitter = 0.2,
            };

            // Before storm (09:00): dry.
            Assert.False(shelter.IsSheltering(Villagers[0], 9.0));
            // During storm past enter jitter (10.5): sheltering with expected end at 14.0.
            Assert.True(shelter.IsSheltering(Villagers[0], 10.5, out double? until));
            Assert.Equal(14.0, until!.Value, 0.05);
            // After storm passes (14.5): back outside.
            Assert.False(shelter.IsSheltering(Villagers[0], 14.5));
        });
    }

    [Fact]
    public void Evening_tavern_visits_respect_off_hours_overnight_continuity_and_full_tavern_fallback()
    {
        Shire shire = new();
        shire.Lists[Village] =
        [
            new(Inn, "The Heron", "inn", [new(Chair, 10)]),
            new(Forge, "The shops", "shop", [new(Counter, 15)]),
            new(Home, "Homes", "house", [new(Bed, 15)]),
        ];
        AllTowns towns = shire.Make();

        OpeningHours earlyShop = new(8, 17); // Closes at 17:00
        OpeningHours lateShop = new(8, 20);  // Closes at 20:00
        OpeningHours tavernWindow = new(18, 2); // Overnight 18:00 -> 02:00

        // First 5 villagers run late shops (close at 20:00); remaining 10 finish at 17:00.
        HashSet<ActorId> lateKeepers = [.. Villagers.Take(5)];
        InTown tavernWish = new(Village, [new(Chair, Inn), new(Bed, Home)]);
        InTown workWish = new(Village, [new(Counter, Forge)]);
        InTown sleepWish = new(Village, [new(Bed, Home)]);

        SocialVisits tavern = new(
            tavernWindow,
            new PlainSocialRules(
                mayVisit: (who, at) => SocialVisits.IsOffDuty(lateKeepers.Contains(who) ? lateShop : earlyShop, at),
                hubFor: (_, _) => tavernWish,
                does: (_, _) => "drinks at the inn"))
        {
            MaxArrivalJitter = 0.0,
            MaxDepartureJitter = 0.0,
        };

        Reasons reasons = new(towns,
            tavern.AsReason("evening tavern"),
            new Reason("their day", (who, at) =>
                !SocialVisits.IsOffDuty(lateKeepers.Contains(who) ? lateShop : earlyShop, at)
                    ? new Stay("keeps shop", Ends.On(lateKeepers.Contains(who) ? 20.0 : 17.0)) { InTown = workWish }
                    : new Stay("rests at home", Ends.On(32.0)) { InTown = sleepWish }) { IsUsual = true });

        // At 18:30: early workers are off-duty and fill all 10 tavern chairs; late shopkeepers are still on duty behind counters.
        reasons.Begin(Village, Villagers, 18.5, day: 0);
        Assert.All(lateKeepers, who => Assert.Equal(("their day", Forge), (reasons.Now(who, 18.5)!.Reason, reasons.Now(who, 18.5)!.Seat!.Value.Building)));
        Assert.All(Villagers.Skip(5), who => Assert.Equal(("evening tavern", Inn), (reasons.Now(who, 18.5)!.Reason, reasons.Now(who, 18.5)!.Seat!.Value.Building)));

        // At 20:30: all 15 villagers are off-duty and want the tavern. 10 get unique tavern chairs; 5 fall back cleanly to home.
        reasons.Begin(Village, Villagers, 20.5, day: 0);
        Seat[] seatsAt2030 = [.. Villagers.Select(who =>
        {
            Being being = reasons.Now(who, 20.5)!;
            Assert.Equal("evening tavern", being.Reason);
            Assert.Equal(26.0, being.Stay.Until.At);
            Assert.NotNull(being.Seat);
            return being.Seat!.Value;
        })];
        Assert.Equal(15, seatsAt2030.Distinct().Count());
        Assert.Equal(10, seatsAt2030.Count(s => s.Building == Inn && s.For == Chair));
        Assert.Equal(5, seatsAt2030.Count(s => s.Building == Home && s.For == Bed));

        // Overnight continuity: at 00:30 (24.5) the exact same session [18, 26) holds without rolling a new day!
        SocialVisits partialAttendance = new(
            tavernWindow,
            new PlainSocialRules(
                mayVisit: (_, _) => true,
                hubFor: (_, _) => tavernWish,
                chanceOf: (_, _) => 0.5))
        {
            MaxArrivalJitter = 0.25,
            MaxDepartureJitter = 0.25,
        };
        foreach (ActorId who in Villagers)
            Assert.Equal(partialAttendance.SessionFor(who, 23.5), partialAttendance.SessionFor(who, 24.5));

        // At 02:00 (26.0): tavern closes and everyone moves to resting at home.
        reasons.Begin(Village, Villagers, 26.0, day: 1);
        Assert.All(Villagers, who => Assert.Equal(("their day", Home), (reasons.Now(who, 26.0)!.Reason, reasons.Now(who, 26.0)!.Seat!.Value.Building)));
    }

    [Fact]
    public void Day_overrides_layer_holidays_and_curfews_over_schedules_and_social_visits_without_duplicating_engine()
    {
        Shire shire = new();
        shire.Lists[Village] =
        [
            new(Building.OpenAir, "The square", "green", [new(Well, 10)]),
            new(Inn, "The Heron", "inn", [new(Chair, 10)]),
            new(Forge, "The shops", "shop", [new(Counter, 10)]),
            new(Home, "Homes", "house", [new(Bed, 10)]),
        ];
        AllTowns towns = shire.Make();

        ActorId guard = Villagers[0], baker = Villagers[1], smith = Villagers[2];
        ActorId[] people = [guard, baker, smith];
        OpeningHours shopHours = new(8, 20);
        OpeningHours tavernHours = new(18, 23);

        InTown squareWish = new(Village, [new(Well, Building.OpenAir)]);
        InTown homeWish = new(Village, [new(Bed, Home)]);
        InTown shopWish = new(Village, [new(Counter, Forge)]);
        InTown tavernWish = new(Village, [new(Chair, Inn), new(Bed, Home)]);

        // Day 1 is Harvest Holiday: shops closed all day, tavern open all day, civilians celebrate in the square.
        const long holidayDay = 1;
        bool curfewActive = false;

        DayOverrides overrides = new(
            new DayOverride(
                "harvest holiday",
                stayFor: (who, at, day) => day == holidayDay && who != guard && at % 24 is >= 9 and < 18
                    ? new Stay("celebrates Harvest Day", Ends.On(day * 24.0 + 18.0)) { InTown = squareWish }
                    : null,
                hoursFor: (id, _, day) => day != holidayDay ? null : id switch
                {
                    "shop-door" => new HoursOverride(OpeningHours.Closed(), "Closed for Harvest Day."),
                    "tavern-door" => new HoursOverride(OpeningHours.AlwaysOpen()),
                    _ => null,
                }));

        SocialVisits tavern = new(
            tavernHours,
            new PlainSocialRules(
                mayVisit: (who, at) => who != guard && SocialVisits.IsOffDuty(shopHours, at, overrides, "shop-door"),
                hubFor: (_, _) => tavernWish))
        {
            Overrides = overrides,
            HubId = "tavern-door",
        };

        Reasons reasons = new(towns,
            overrides.AsReason("special day"),
            tavern.AsReason("evening tavern"),
            new Reason("their day", (who, at) =>
                who == guard
                    ? new Stay("walks watch", Ends.On(Math.Floor(at / 24.0) * 24.0 + 24.0)) { InTown = squareWish }
                    : !SocialVisits.IsOffDuty(shopHours, at, overrides, "shop-door")
                        ? new Stay("keeps shop", Ends.On(Math.Floor(at / 24.0) * 24.0 + 20.0)) { InTown = shopWish }
                        : new Stay("rests at home", Ends.On(Math.Floor(at / 24.0) * 24.0 + 32.0)) { InTown = homeWish }) { IsUsual = true });

        // Normal day 0 at 10:00: shopkeepers are at work, guard is on watch.
        reasons.Begin(Village, people, 10.0, day: 0);
        Assert.Equal(("their day", "walks watch"), (reasons.Now(guard, 10.0)!.Reason, reasons.Now(guard, 10.0)!.Stay.Does));
        Assert.Equal(("their day", "keeps shop"), (reasons.Now(baker, 10.0)!.Reason, reasons.Now(baker, 10.0)!.Stay.Does));

        // Holiday day 1 at 10:00 (at = 34.0): shopkeepers celebrate Harvest Day instead of working, shop hours resolve to Closed.
        reasons.Begin(Village, people, 34.0, day: holidayDay);
        Assert.Equal(("special day", "celebrates Harvest Day"), (reasons.Now(baker, 34.0)!.Reason, reasons.Now(baker, 34.0)!.Stay.Does));
        Assert.Equal(("their day", "walks watch"), (reasons.Now(guard, 34.0)!.Reason, reasons.Now(guard, 34.0)!.Stay.Does));
        OpeningHours effectiveShop = overrides.ResolveHours("shop-door", shopHours, 34.0, out string? shopWhy);
        Assert.True(effectiveShop.IsAlwaysClosed);
        Assert.Equal("Closed for Harvest Day.", shopWhy);

        // Holiday evening (day 1, 19:00 -> at = 43.0): tavern is open all day and shopkeepers visit freely.
        reasons.Begin(Village, people, 43.0, day: holidayDay);
        Assert.Equal("evening tavern", reasons.Now(baker, 43.0)!.Reason);

        // Emergency curfew prepended with higher priority than holiday: closes tavern & sends civilians home, guard stays on watch!
        curfewActive = true;
        overrides.Prepend(new DayOverride(
            "curfew",
            stayFor: (who, at, _) => curfewActive && who != guard
                ? new Stay("shelters under curfew", Ends.When("the curfew lifts")) { InTown = homeWish }
                : null,
            hoursFor: (_, _, _) => curfewActive
                ? new HoursOverride(OpeningHours.Closed(), "Locked under curfew.")
                : null));

        reasons.Begin(Village, people, 43.5, day: holidayDay);
        Assert.Equal(("special day", "shelters under curfew", Home), (reasons.Now(baker, 43.5)!.Reason, reasons.Now(baker, 43.5)!.Stay.Does, reasons.Now(baker, 43.5)!.Seat!.Value.Building));
        Assert.Equal(("their day", "walks watch"), (reasons.Now(guard, 43.5)!.Reason, reasons.Now(guard, 43.5)!.Stay.Does));
        // Tavern social visits also see the curfew closure and stop firing.
        Assert.False(tavern.IsVisiting(baker, 43.5));

        // Removing the curfew immediately restores holiday/normal behavior.
        Assert.True(overrides.Remove("curfew"));
        reasons.Begin(Village, people, 44.0, day: holidayDay);
        Assert.Equal("evening tavern", reasons.Now(baker, 44.0)!.Reason);
    }

    [Fact]
    public void Routine_hot_path_queries_allocate_nothing()
    {
        OpeningHours shop = new(8, 20);
        OpeningHours tavernHours = new(18, 2);
        ActorId who = Villagers[3];

        DayOverrides overrides = new(
            new DayOverride(
                "holiday",
                stayFor: (_, _, day) => day == 99 ? null : null,
                hoursFor: (id, _, day) => day == 5 && id == "shop-door" ? new HoursOverride(OpeningHours.Closed(), "Closed for Harvest Day.") : null));

        WeatherReading weather = new(0.1);
        InTown shelterWish = new(Village, [new(Chair, Inn)]);
        WeatherShelter shelter = new(
            new PlainWeatherRules((_, _) => true, (_, _) => shelterWish),
            _ => weather)
        {
            Threshold = 0.3,
            MaxEnterJitter = 0.2,
            MaxLeaveJitter = 0.1,
        };

        InTown tavernWish = new(Village, [new(Chair, Inn)]);
        SocialVisits tavern = new(
            tavernHours,
            new PlainSocialRules((_, at) => SocialVisits.IsOffDuty(shop, at, overrides, "shop-door"), (_, _) => tavernWish))
        {
            Overrides = overrides,
            HubId = "tavern-door",
            MaxArrivalJitter = 0.2,
            MaxDepartureJitter = 0.2,
        };

        // Warm up JIT (both fair weather and active-sheltering hot path)
        QueryAll();
        WeatherReading storm = new(0.8, Since: 14.0, Until: 16.0);
        WeatherShelter activeShelter = new(
            new PlainWeatherRules((_, _) => false, (_, _) => shelterWish),
            _ => storm)
        {
            Threshold = 0.3,
        };
        activeShelter.Restore(new WeatherShelterState(14.0, [who]));
        _ = activeShelter.IsSheltering(who, 14.5);

        Memory.None(() => Memory.Least(5, () =>
        {
            for (int i = 0; i < 200; i++)
            {
                QueryAll();
                _ = activeShelter.IsSheltering(who, 14.5);
            }
        }));

        void QueryAll()
        {
            _ = shop.IsOpen(12.5);
            _ = tavernHours.CurrentWindow(24.5);
            _ = tavernHours.NextChange(24.5);
            _ = overrides.ResolveHours("shop-door", shop, 12.5, out _);
            _ = overrides.ResolveHours("shop-door", shop, 5 * 24 + 12.5, out _);
            _ = overrides.StayFor(who, 12.5, 0);
            _ = shelter.IsSheltering(who, 12.5);
            _ = shelter.Ask(who, 12.5); // fair weather -> null
            _ = tavern.IsVisiting(who, 12.5); // daytime -> false
            _ = tavern.IsVisiting(who, 21.0); // evening off-duty -> true
            _ = tavern.Ask(who, 12.5); // daytime -> null
        }
    }

    private sealed class PlainWeatherRules(Func<ActorId, double, bool> needsShelter, Func<ActorId, double, InTown?> shelterFor) : IWeatherShelterRules
    {
        public bool NeedsShelter(ActorId who, double at) => needsShelter(who, at);
        public InTown? ShelterFor(ActorId who, double at) => shelterFor(who, at);
    }

    private sealed class PlainSocialRules(
        Func<ActorId, double, bool> mayVisit,
        Func<ActorId, double, InTown?> hubFor,
        Func<ActorId, long, double>? chanceOf = null,
        Func<ActorId, double, string>? does = null) : ISocialVisitRules
    {
        public bool MayVisit(ActorId who, double at) => mayVisit(who, at);
        public InTown? HubFor(ActorId who, double at) => hubFor(who, at);
        public double ChanceOf(ActorId who, long sessionDay) => chanceOf is not null ? chanceOf(who, sessionDay) : 1.0;
        public string Does(ActorId who, double at) => does is not null ? does(who, at) : "spends the evening out";
    }

    private sealed class StaticFronts(Front[] all) : IFronts
    {
        public void Near(double x, double z, double about, double from, double to, List<Front> into)
        {
            foreach (Front one in all)
                if (one.Touches(x, z, about, from, to)) into.Add(one);
        }

        public Front? Find(string id) => Array.Find(all, one => one.Id == id);
    }
}
