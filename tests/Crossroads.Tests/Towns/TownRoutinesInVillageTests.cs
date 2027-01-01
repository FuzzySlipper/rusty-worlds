using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Crossroads.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Days;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Time;
using RustyWorlds.Towns;
using RustyWorlds.Walking;
using AllTowns = RustyWorlds.Towns.Towns;

namespace Crossroads.Tests.Towns;

internal sealed record VillageRoutinesSave(
    ClockState Clock,
    ThingsState Things,
    IReadOnlyList<TownState> Towns,
    WeatherShelterState Shelter,
    double RoutineSince,
    long RoutineDay,
    bool Raining,
    double? RainSince,
    double? RainUntil,
    double? RainEnded,
    IReadOnlyList<ActorId> PhysicallyIndoors);

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(VillageRoutinesSave))]
internal sealed partial class VillageRoutinesJson : JsonSerializerContext;

/// <summary>
/// End-to-end Crossroads village proof (#13397): exercises scheduled opening-hours door locking (including intraday curfew),
/// rain sheltering (with indoor retention), off-duty evening tavern attendance, and a holiday day override through the public
/// Worlds API on Crossroads' <see cref="OldVillage"/> across <see cref="Clock"/> time jumps and source-generated JSON saves.
/// </summary>
public sealed class TownRoutinesInVillageTests
{
    private const int Inn = 1, Shop = 4;
    private static readonly OpeningHours ShopHours = new(8, 20), EarlyWorkHours = new(8, 17), TavernHours = new(18, 2);
    private static readonly Verb Opens = new("open", "Opens it."), Shuts = new("shut", "Shuts it."),
        Locking = new("lock", "Locks it."), Unlocking = new("unlock", "Unlocks it.");
    private static readonly Shape DoorLeaf = new(new Extent(new(-.6f, 0, -.05f), new(.6f, 2.2f, .05f)));

    [Fact]
    public void Village_routines_cover_door_hours_rain_shelter_tavern_visits_and_holiday_across_time_jumps_and_saves()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using VillageHarness village = new(engine);

            // 1. Opening hours (10:00 Day 0): shop door is unlocked and opens cleanly; keeper works in shop, bean workers work outdoors.
            Assert.False(village.ShopLock.Locked);
            Assert.Null(village.TryOpenShop(village.Player));
            village.StepDoors(12);
            Assert.Equal(Opened.Open, village.ShopDoor.State);
            Assert.Equal(("their day", Shop), village.StateOf(village.ShopKeeper));
            Assert.All(village.OutdoorWorkers, who => Assert.Equal(("their day", Building.OpenAir), village.StateOf(who)));

            // 2. Intraday curfew (12:00..15:00 Day 0): jumping directly from 10:00 -> 13:00 shuts & locks the open shop door;
            // jumping from 13:00 -> 15:30 unlocks it again.
            village.Jump(3.0); // 10:00 -> 13:00
            Assert.Equal(13.0, village.Clock.Now);
            Assert.True(village.ShopLock.Locked);
            Assert.Equal(Opened.Shut, village.ShopDoor.State);
            Assert.Equal("Locked under curfew.", village.WhyShopRefused(village.Player));

            village.Jump(2.5); // 13:00 -> 15:30
            Assert.Equal(15.5, village.Clock.Now);
            Assert.False(village.ShopLock.Locked);
            Assert.Null(village.TryOpenShop(village.Player));
            village.StepDoors(12);
            Assert.Equal(Opened.Open, village.ShopDoor.State);

            // 3. Rain sheltering (15:30..17:00 Day 0): outdoor workers seek shelter inside The Kettle / homes and STAY sheltered
            // after physically arriving indoors, while the shopkeeper already indoors remains unaffected; survives save/reload.
            village.StartRain(since: 15.5, until: 17.0);
            village.Jump(0.25); // 15:45 (past enter jitter)
            village.BeginPart();

            Assert.Equal(("their day", Shop), village.StateOf(village.ShopKeeper));
            foreach (ActorId worker in village.OutdoorWorkers)
            {
                (string reason, int building) = village.StateOf(worker);
                Assert.Equal("weather shelter", reason);
                Assert.NotEqual(Building.OpenAir, building);
                // Simulate the walker physically arriving indoors (NeedsShelter now returns false): they must stay sheltered!
                village.PhysicallyIndoors.Add(worker);
                Assert.Equal("weather shelter", village.Reasons.Now(worker, village.Clock.Now)!.Reason);
            }

            // Save & reload mid-rainstorm: shelter seats and active sheltering persist identically.
            string rainSave = village.SaveJson();
            using (VillageHarness reloadedRain = new(engine, rainSave))
            {
                Assert.Equal(("their day", Shop), reloadedRain.StateOf(reloadedRain.ShopKeeper));
                foreach (ActorId worker in reloadedRain.OutdoorWorkers)
                    Assert.Equal(village.Reasons.Now(worker, village.Clock.Now)!.Seat, reloadedRain.Reasons.Now(worker, reloadedRain.Clock.Now)!.Seat);
            }

            // Rain clears at 17:00 -> advance to 17:20 (past leave jitter) -> outdoor workers are no longer sheltering.
            village.StopRain(ended: 17.0);
            village.Jump(1.55); // 15:45 -> 17:20
            village.BeginPart();
            Assert.All(village.OutdoorWorkers, worker => Assert.False(village.Shelter.IsActivelySheltering(worker)));

            // 4. Evening off-duty tavern attendance & shop closing (18:30 -> 20:30 -> 00:30):
            // At 18:30, early workers (done at 17:00) visit The Kettle while the shopkeeper (08..20) stays behind the counter.
            village.Jump(18.5 - village.Clock.Now);
            village.BeginPart();
            Assert.Equal(("their day", Shop), village.StateOf(village.ShopKeeper));
            Assert.All(village.EarlyWorkers, worker => Assert.Equal("evening tavern", village.Reasons.Now(worker, village.Clock.Now)!.Reason));

            // Jump to 20:30: shop door shuts & locks via Clock Due, AND the now off-duty shopkeeper joins evening tavern visits;
            // all 12 villagers hold unique seats with clean fallback when The Kettle's seats fill.
            village.Jump(2.0); // 18:30 -> 20:30
            village.BeginPart();
            Assert.True(village.ShopLock.Locked);
            Assert.Equal(Opened.Shut, village.ShopDoor.State);
            Assert.Equal("Locked. Opens at 08:00.", village.WhyShopRefused(village.Player));
            Assert.Equal("evening tavern", village.Reasons.Now(village.ShopKeeper, village.Clock.Now)!.Reason);
            Seat[] eveningSeats = [.. village.People.Select(who => village.Reasons.Now(who, village.Clock.Now)!.Seat!.Value)];
            Assert.Equal(village.People.Count, eveningSeats.Distinct().Count());
            Assert.Contains(eveningSeats, s => s.Building == Inn && s.For == Good.Seat);

            // Save & reload at 20:30, then jump across midnight to 00:30 (24.5) and verify overnight continuity + door still locked.
            string eveningSave = village.SaveJson();
            using (VillageHarness reloadedEvening = new(engine, eveningSave))
            {
                Assert.True(reloadedEvening.ShopLock.Locked);
                Assert.Equal(Opened.Shut, reloadedEvening.ShopDoor.State);
                for (int i = 0; i < village.People.Count; i++)
                    Assert.Equal(eveningSeats[i], reloadedEvening.Reasons.Now(reloadedEvening.People[i], reloadedEvening.Clock.Now)!.Seat);

                reloadedEvening.Jump(4.0); // 20:30 -> 00:30 (24.5)
                reloadedEvening.BeginPart();
                Assert.Equal("evening tavern", reloadedEvening.Reasons.Now(reloadedEvening.ShopKeeper, reloadedEvening.Clock.Now)!.Reason);
                Assert.True(reloadedEvening.ShopLock.Locked);
            }

            // 5. Holiday override (Day 1 = Harvest Day, 24.0..48.0): single DayOverrides closes shop door all day AND shifts villagers
            // onto the holiday celebration routine, surviving a time jump and save/reload cleanly.
            village.Jump(34.0 - village.Clock.Now); // Day 1, 10:00
            village.BeginPart();
            Assert.True(village.ShopLock.Locked);
            Assert.Equal("Closed for Harvest Day.", village.WhyShopRefused(village.Player));
            Assert.All(village.People, who => Assert.Equal(("holiday", "celebrates Harvest Day"), (village.Reasons.Now(who, village.Clock.Now)!.Reason, village.Reasons.Now(who, village.Clock.Now)!.Stay.Does)));

            string holidaySave = village.SaveJson();
            using (VillageHarness reloadedHoliday = new(engine, holidaySave))
            {
                Assert.True(reloadedHoliday.ShopLock.Locked);
                Assert.Equal("Closed for Harvest Day.", reloadedHoliday.WhyShopRefused(reloadedHoliday.Player));
                Assert.All(reloadedHoliday.People, who => Assert.Equal("holiday", reloadedHoliday.Reasons.Now(who, reloadedHoliday.Clock.Now)!.Reason));

                // Next normal day (Day 2, 09:00 = 57.0): holiday is over, shop unlocks automatically and regular routines resume.
                reloadedHoliday.Jump(57.0 - reloadedHoliday.Clock.Now);
                reloadedHoliday.BeginPart();
                Assert.False(reloadedHoliday.ShopLock.Locked);
                Assert.Null(reloadedHoliday.WhyShopRefused(reloadedHoliday.Player));
                Assert.Equal(("their day", Shop), reloadedHoliday.StateOf(reloadedHoliday.ShopKeeper));
            }
        });
    }

    /// <summary>Public-API harness wiring Crossroads' real <see cref="OldVillage"/> with Wave 2 town routines and a scheduled shop door.</summary>
    private sealed class VillageHarness : IActorMaker<object, object>, IRosterRules, ITownRules, IUseRules, ITimeRules, IScheduledDoorRules, IWeatherShelterRules, ISocialVisitRules, IDisposable
    {
        private const string ShopDoorId = "shop-door", PlaceName = "village-ground";
        private readonly BoxWorld world;
        private readonly EntityStore store = new();
        private readonly Atlas atlas = new();
        private readonly LaidTowns laid = new();
        private readonly Ledger<object, object> ledger;
        private readonly Roster roster;
        private readonly AllTowns towns;
        private readonly TownDay townDay;
        private readonly Things things;
        private readonly Doorways doorways;
        private readonly Uses uses;
        private readonly ScheduledDoors scheduledDoors;
        private readonly DayOverrides overrides;
        private readonly SocialVisits tavernVisits;
        private readonly Dictionary<ActorId, int> homeOf = [];
        private readonly Dictionary<ActorId, int> workOf = [];
        private readonly Vector3 shopDoorPos;

        private double routineSince;
        private long routineDay;
        private bool raining;
        private double? rainSince, rainUntil, rainEnded;

        internal VillageHarness(IEngineContext engine, string? savedJson = null)
        {
            VillageRoutinesSave? saved = savedJson is null ? null : JsonSerializer.Deserialize(savedJson, VillageRoutinesJson.Default.VillageRoutinesSave);

            world = new BoxWorld(engine, [new(new(0, -1, 0), new(140, 2, 140), new(.3f, .5f, .3f, 1))]);
            ClosedWays closed = new();
            Barriers barriers = new(engine.Spatial, world.Session, new ShutDoors(closed));
            WalkGround ground = new(barriers);
            store.Register(EngineComponentTypes.Transform);
            atlas.Outermost(PlaceName);

            ledger = new Ledger<object, object>(this);
            roster = new Roster(store, ledger, this, saved?.Clock.Now ?? 10.0);
            Player = ledger.Know(ActorOrigin.Named("player"));
            People = [.. TownLife.Names.Select(name => ledger.Know(ActorOrigin.Named(name)))];

            LaidTown village = OldVillage.Lay(default);
            laid.Add(village);
            ClearSpots clearSpots = new(atlas, roster, ground);
            towns = new AllTowns(laid, this, new SpotCheck(roster, clearSpots, ground)) { OnFoot = TownLife.Person };
            if (saved is not null) towns.Restore(saved.Towns);

            townDay = new TownDay(() => towns[OldVillage.Name]);
            townDay.MoveIn(People, towns[OldVillage.Name].Buildings);
            foreach (ActorId who in People)
            {
                if (townDay.HomeOf(who) is int home) homeOf[who] = home;
                if (townDay.PostOf(who) is int post) workOf[who] = post;
            }
            ShopKeeper = People.First(who => workOf.TryGetValue(who, out int post) && post == Shop);
            OutdoorWorkers = [.. People.Where(who => workOf.TryGetValue(who, out int post) && post == Building.OpenAir)];
            EarlyWorkers = [.. People.Where(who => who != ShopKeeper)];

            if (saved is not null)
            {
                (raining, rainSince, rainUntil, rainEnded) = (saved.Raining, saved.RainSince, saved.RainUntil, saved.RainEnded);
                foreach (ActorId who in saved.PhysicallyIndoors) PhysicallyIndoors.Add(who);
            }
            else
            {
                foreach (ActorId who in People)
                    if (!OutdoorWorkers.Contains(who)) PhysicallyIndoors.Add(who);
            }

            // Day overrides: midday curfew on Day 0 (12..15) + Harvest Holiday all day on Day 1 (24..48).
            overrides = new DayOverrides(
                new DayOverride(
                    "midday curfew",
                    hoursFor: (id, at, _) => id == ShopDoorId && at is >= 12.0 and < 15.0
                        ? new HoursOverride(OpeningHours.Closed(), "Locked under curfew.")
                        : null,
                    nextHoursChange: (id, at) => id != ShopDoorId ? null : at < 12.0 ? 12.0 : at < 15.0 ? 15.0 : null),
                new DayOverride(
                    "holiday",
                    stayFor: (who, at, day) => day == 1 && at is >= 32.0 and < 44.0
                        ? new Stay("celebrates Harvest Day", Ends.On(44.0)) { InTown = new InTown(OldVillage.Name, [new(Good.Seat, Inn), new(Good.Stand, Building.OpenAir)]) }
                        : null,
                    hoursFor: (id, _, day) => day == 1 && id == ShopDoorId
                        ? new HoursOverride(OpeningHours.Closed(), "Closed for Harvest Day.")
                        : null));

            things = new Things(store, this, msg => throw new InvalidOperationException(msg));
            RustyWorlds.Handling.People bodies = new(roster, TownLife.Lying, who => who == Player ? "player" : $"{who}");
            doorways = new Doorways(closed, things, bodies, barriers, PlaceName);
            uses = new Uses(ledger, roster, barriers, this, things, bodies);

            Clock? clockRef = null;
            scheduledDoors = new ScheduledDoors(things, () => clockRef!.Now, this, (new(Locking, "Lock"), new(Unlocking, "Unlock"))) { Overrides = overrides };
            Clock = new Clock(this, [new Due("opening hours", () => scheduledDoors.NextAt, scheduledDoors.SettleAt)], saved?.Clock ?? new ClockState(10.0));
            clockRef = Clock;
            doorways.Schedule = scheduledDoors;

            ShopLock = scheduledDoors.Register(ShopDoorId, ShopHours);
            ShopDoor = new Openable(doorways, new(Opens, "Open"), new(Shuts, "Shut")) { Takes = .5f, WhenOpen = DoorLeaf.Swung(new(-.6f, 0, 0), right: false) };
            Site shopSite = towns[OldVillage.Name].Plan!.SiteOf(Shop)!;
            shopDoorPos = shopSite.Doors[0].Step.Feet;
            Assert.True(things.Add(ShopDoorId, new Spot(PlaceName, shopDoorPos, 0), DoorLeaf, actor => actor.Give(ShopDoor).Give(new ClosesWay(doorways)).Give(ShopLock)));
            if (saved is not null)
            {
                things.Restore(saved.Things);
                scheduledDoors.ResetObserved();
            }

            // Place the player right in front of the shop door so Use reaches cleanly.
            roster.Send(Player, Whereabouts.At(new Spot(PlaceName, shopDoorPos + new Vector3(0, 0, 1.0f), 0)));
            roster.Step(Clock.Now);

            Shelter = new WeatherShelter(this, ReadWeather) { Threshold = 0.3, MaxEnterJitter = 0.15, MaxLeaveJitter = 0.1 };
            if (saved is not null) Shelter.Restore(saved.Shelter);

            tavernVisits = new SocialVisits(TavernHours, this) { Overrides = overrides, HubId = "tavern-door" };

            Reasons = new Reasons(towns,
                Reason.WhatBecame(ledger),
                Reason.WithSomebody(ledger),
                overrides.AsReason("holiday"),
                Shelter.AsReason(),
                tavernVisits.AsReason("evening tavern"),
                new Reason("their day", RegularDay) { IsUsual = true });

            if (saved is not null)
            {
                (routineSince, routineDay) = (saved.RoutineSince, saved.RoutineDay);
                Reasons.Resume(OldVillage.Name, People, routineSince, routineDay);
            }
            else
            {
                BeginPart();
            }
        }

        internal ActorId Player { get; }
        internal IReadOnlyList<ActorId> People { get; }
        internal ActorId ShopKeeper { get; }
        internal IReadOnlyList<ActorId> OutdoorWorkers { get; }
        internal IReadOnlyList<ActorId> EarlyWorkers { get; }
        internal HashSet<ActorId> PhysicallyIndoors { get; } = [];
        internal Clock Clock { get; }
        internal Reasons Reasons { get; }
        internal WeatherShelter Shelter { get; }
        internal KeyLock ShopLock { get; }
        internal Openable ShopDoor { get; }

        internal void BeginPart()
        {
            routineSince = Clock.Now;
            routineDay = OpeningHours.DayOf(Clock.Now);
            Assert.True(Reasons.Begin(OldVillage.Name, People, routineSince, routineDay));
        }

        internal void Jump(double hours)
        {
            Clock.Begin("pass", hours);
            Clock.Pass();
        }

        internal void StepDoors(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                doorways.Step(0.05f);
                things.Step(0.05f);
                uses.Step(0.05f);
            }
        }

        internal void StartRain(double since, double until) => (raining, rainSince, rainUntil, rainEnded) = (true, since, until, null);
        internal void StopRain(double ended) => (raining, rainSince, rainUntil, rainEnded) = (false, null, null, ended);

        internal string? TryOpenShop(ActorId who) => uses.Begin(who, ShopDoorId, "open")?.Why;
        internal string? WhyShopRefused(ActorId who) => uses.WouldRefuse(who, ShopDoorId, "open")?.Why;

        internal (string Reason, int Building) StateOf(ActorId who)
        {
            Being being = Reasons.Now(who, Clock.Now)!;
            Assert.NotNull(being.Seat);
            return (being.Reason, being.Seat!.Value.Building);
        }

        internal string SaveJson() => JsonSerializer.Serialize(
            new VillageRoutinesSave(Clock.Read(), things.Read(), towns.Read(), Shelter.Read(), routineSince, routineDay, raining, rainSince, rainUntil, rainEnded, [.. PhysicallyIndoors.Order()]),
            VillageRoutinesJson.Default.VillageRoutinesSave);

        private WeatherReading ReadWeather(double at) => raining
            ? new WeatherReading(0.8, rainSince, rainUntil)
            : new WeatherReading(0.0, LastEnded: rainEnded);

        private Stay RegularDay(ActorId who, double at)
        {
            OpeningHours hours = who == ShopKeeper ? ShopHours : EarlyWorkHours;
            if (!SocialVisits.IsOffDuty(hours, at, overrides, who == ShopKeeper ? ShopDoorId : null) && workOf.TryGetValue(who, out int post))
                return new Stay("works", Ends.On(hours.NextCloseAfter(at))) { InTown = new InTown(OldVillage.Name, [new(Good.Work, post), new(Good.Stand, Building.OpenAir)]) };
            return new Stay("rests at home", Ends.On(hours.NextOpenAfter(at))) { InTown = new InTown(OldVillage.Name, [new(Good.Bed, homeOf[who]), new(Good.HomeSeat, homeOf[who]), new(Good.Stand, Building.OpenAir)]) };
        }

        // IWeatherShelterRules
        public bool NeedsShelter(ActorId who, double at) => !PhysicallyIndoors.Contains(who);
        public InTown? ShelterFor(ActorId who, double at) => new(OldVillage.Name, [new(Good.Seat, Inn), new(Good.HomeSeat, homeOf[who]), new(Good.Bed, homeOf[who])]);

        // ISocialVisitRules
        public bool MayVisit(ActorId who, double at) => SocialVisits.IsOffDuty(who == ShopKeeper ? ShopHours : EarlyWorkHours, at, overrides, who == ShopKeeper ? ShopDoorId : null);
        public InTown? HubFor(ActorId who, double at) => new(OldVillage.Name, [new(Good.Seat, Inn), new(Good.HomeSeat, homeOf[who]), new(Good.Bed, homeOf[who])]);

        // IScheduledDoorRules
        public bool HasKey(in Asking asking, KeyLock its) => asking.Who == ShopKeeper;

        // Boilerplate engine/roster/use rules
        public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, object? notes) => actor.Add(new Body(TownLife.Person));
        public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
        public Ground GroundAt(in Spot spot) => RustyWorlds.Actors.Ground.Ready;
        public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
        public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
        public float Reach(ActorId who, Actor actor) => 2.5f;
        public void Told(in Used used) { }
        public void Warn(string what) => throw new InvalidOperationException(what);
        public void Dispose() => world.Dispose();
    }
}
