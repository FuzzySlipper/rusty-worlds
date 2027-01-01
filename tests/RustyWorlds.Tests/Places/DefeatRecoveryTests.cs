using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Roads;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Places;

/// <summary>
/// World-keeps-moving defeat/captivity recovery (#13393): deterministic clock advance without freezing ongoing fires,
/// journeys, or deals; cancelling competing crossings/road travel; atomic <see cref="DefeatRecovery.Strip"/> respecting
/// protected items; relocation failure/redirect/retry; save/reload safety; and zero idle allocations.
/// </summary>
public sealed class DefeatRecoveryTests
{
    private static readonly Spot CellarSpot = new(Parish.Cellar, new(1, 0, 2));
    private static readonly Spot VillageSpot = new(Parish.Village, new(20, 0, 10));
    private static readonly Spot FallbackSpot = new(Parish.Village, new(5, 0, 5));

    [Fact]
    public void Defeat_advances_clock_without_freezing_fires_journeys_or_deals_and_relocates_cleanly()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Begin(CellarSpot);
        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);

        // Start a competing far crossing AND simulate ongoing fire, wagon journey, and deal expiry on the single clock.
        game.AtOnce = Readiness.NotYet;
        Assert.Null(game.Crossings.Ask(game.To(TripGame.Moor, "old-journey")));
        Assert.NotNull(game.Crossings.UnderWay);

        double startAt = game.Roster.Now;
        double? fireSpreadAt = startAt + 120;
        double? dealExpiredAt = startAt + 300;
        List<(string Event, double At)> timeline = [];

        Road road = new("post-road", Parish.Land, [new(0, 0, 0), new(200, 0, 0)]);
        Journeys journeys = new(game.Game.Game.Ledger, game.Roster, new SimpleJourneyRules((j, at) => timeline.Add(($"{j.Name}-arrived", at))));
        ActorId driver = game.Game.Game.Ledger.Know(ActorOrigin.Named("guard"));
        journeys.SetOut("mail-wagon", road, speed: 1.0, [driver]);

        PlayTime play = new();
        DefeatRecovery? recovery = null;
        Clock clock = null!;
        TimeRules timeRules = new(play);
        clock = new Clock(timeRules,
        [
            new Due("fire", () => fireSpreadAt, at =>
            {
                fireSpreadAt = null;
                timeline.Add(("fire-burned-shop", at));
            }),
            new Due("journeys", () => journeys.NextAt, journeys.SettleAt),
            new Due("deal", () => dealExpiredAt, at =>
            {
                dealExpiredAt = null;
                timeline.Add(("deal-expired", at));
            }),
        ], now: startAt);

        List<string> hooks = [];
        Spot? recoveredAt = null;
        CaptureRules defeatRules = new(
            onCaptured: (plan, at) => hooks.Add($"captured:{plan.Doing}@{Math.Round(at - startAt):0}"),
            onBeforeRelocate: (plan, at) => hooks.Add($"before-relocate@{Math.Round(at - startAt):0}"),
            onRecovered: (plan, landed, at) =>
            {
                recoveredAt = landed;
                hooks.Add($"recovered:{landed.Place}@{Math.Round(at - startAt):0}");
            },
            onFailed: (_, end) => hooks.Add($"failed:{end.How}"));

        recovery = new DefeatRecovery(clock, game.Crossings, defeatRules);
        play.Holds("defeat-recovery", () => recovery.HoldsPlay);

        // Begin 600 s captivity recovery from inside cellar -> village depot.
        recovery.Begin(new DefeatPlan("captive", Duration: 600, Destination: VillageSpot));

        // Competing crossing was called off immediately so it cannot hijack the player later.
        Assert.Contains("old-journey: CalledOff, captive", game.Told);
        Assert.Equal(DefeatPhase.Advancing, recovery.Phase);
        Assert.Equal(["captured:captive@0"], hooks);

        // Step advances the entire 600 s captivity deterministically while fire, wagon (at +200 s), and deal (at +300 s) all run!
        DefeatStep step = recovery.Step();
        Assert.Equal(Passing.Over, step.ClockOutcome);
        Assert.Equal(600d, step.Elapsed, 6);
        Assert.Equal(startAt + 600d, clock.Now, 6);
        Assert.Equal(DefeatPhase.Relocating, recovery.Phase);
        Assert.Equal(3, timeline.Count);
        Assert.Equal(("fire-burned-shop", startAt + 120d), timeline[0]);
        Assert.Equal("mail-wagon-arrived", timeline[1].Event);
        Assert.Equal(Math.Round(startAt + 200d, RoadCourse.TimeDigits), timeline[1].At, 3);
        Assert.Equal(("deal-expired", startAt + 300d), timeline[2]);

        // Complete the Crossings relocation onto VillageSpot.
        game.Makings[^1].Now = Readiness.Ready;
        game.Crossings.Step();

        Assert.Equal(DefeatPhase.Idle, recovery.Phase);
        Assert.False(recovery.IsActive);
        Assert.Equal(VillageSpot, recoveredAt);
        Assert.Equal(Parish.Village, locations.Of(game.Player).PlaceName);
        Assert.False(locations.Of(game.Player).InApartPlace);
        Assert.Null(locations.ReturnSpotOf(game.Player));
        Assert.Equal(["captured:captive@0", "before-relocate@600", "recovered:village@600"], hooks);
    }

    [Fact]
    public void Defeat_aborts_active_road_travel_so_clock_never_freezes()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Begin(VillageSpot);

        Road road = new("turnpike", Parish.Village, [new(0, 0, 0), new(100, 0, 0)]);
        PlayTime play = new();
        RoadTravel? travel = null;
        DefeatRecovery? recovery = null;
        Clock clock = new(new TimeRules(play), [new Due("travel", () => travel?.NextAt, at => travel!.SettleAt(at))], now: 0);
        travel = new RoadTravel(game.Player, game.Roster, clock, game.Crossings, new SimpleTravelRules());
        recovery = new DefeatRecovery(clock, game.Crossings, travel: travel);

        play.Holds("travelling", () => travel.HoldsPlay);
        play.Holds("loading", () => travel.HoldsLoading);
        play.Holds("defeat", () => recovery.HoldsPlay);

        Assert.Null(travel.SetOut(road, RoadDirection.Forward, speed: 2.0));
        travel.Advance(10);
        Assert.True(travel.IsActive);
        Assert.True(travel.HoldsPlay);

        // Player is ambushed/captured while on a road trip: recovery aborts travel cleanly and advances clock without freezing.
        recovery.Begin(new DefeatPlan("ambushed", Duration: 50, Destination: FallbackSpot));
        Assert.False(travel.IsActive);
        Assert.False(travel.HoldsPlay);
        Assert.False(travel.HoldsLoading);

        DefeatStep step = recovery.Step();
        Assert.Equal(Passing.Over, step.ClockOutcome);
        Assert.Equal(60d, clock.Now, 6);
        game.Crossings.Step();
        Assert.False(recovery.IsActive);
        Assert.Equal(FallbackSpot, game.Roster.Where(game.Player));
    }

    [Fact]
    public void Strip_moves_and_unequips_matching_items_while_preserving_protected_items_and_recording_history()
    {
        InventoryStore store = new();
        ItemDefinition coin = new(ItemDefinitionId.Parse("coin"), ItemKind.Fungible, 999);
        ItemDefinition rations = new(ItemDefinitionId.Parse("rations"), ItemKind.Fungible, 99);
        ItemDefinition heirloom = new(ItemDefinitionId.Parse("heirloom"), ItemKind.Unique, 1);
        ItemDefinition sword = new(ItemDefinitionId.Parse("sword"), ItemKind.Unique, 1,
            classifications: [ItemClassificationId.Parse("blade")], equipment: new ItemEquipmentPolicy(1));
        Dictionary<ItemDefinitionId, ItemDefinition> defs = new()
        {
            [coin.Id] = coin,
            [rations.Id] = rations,
            [heirloom.Id] = heirloom,
            [sword.Id] = sword,
        };

        Hamlet hamlet = new();
        RustyWorlds.Handling.Things things = new(hamlet.Store, hamlet, warned => throw new InvalidOperationException(warned));
        Histories histories = new(new SimpleHistoryRules());
        ItemContainers containers = new(store, id => defs[id]) { Histories = histories };
        _ = new RustyWorlds.Handling.Contents(things, hamlet.Ledger, hamlet.Roster, containers, new SimpleContentRules());

        EntityId playerOwner = new(1);
        EntityId captorOwner = new(2);
        EntityId swordEntity = new(100);
        EntityId heirloomEntity = new(101);

        store.RegisterInventory(new InventoryState(playerOwner));
        store.RegisterInventory(new InventoryState(captorOwner));
        store.RegisterEquipment(new EquipmentState(playerOwner));

        ProtectedContainer playerPack = new(playerOwner, keptItem: heirloomEntity);
        Container captorChest = new(captorOwner);

        // Seed player pack with coins, rations, equipped sword, and protected quest heirloom.
        using (ContainerEdit setup = containers.Edit())
        {
            setup.Add(playerPack, coin.Id, 50, WhenFull.RefuseAll);
            setup.Add(playerPack, rations.Id, 4, WhenFull.RefuseAll);
            setup.AddUnique(playerPack, new ItemState(swordEntity, sword));
            setup.AddUnique(playerPack, new ItemState(heirloomEntity, heirloom));
            setup.Inventory.Equip(playerOwner, swordEntity, [new EquipmentSlotDefinition(EquipmentSlotId.Parse("hand"))]);
            setup.Follow(playerPack, swordEntity, "captains-blade");
            Assert.True(setup.Publish());
        }
        Assert.True(containers.IsWorn(playerOwner, swordEntity));

        // Confiscate coins and unique items into captorChest, leaving rations (filtered out) and heirloom (protected by LetsGo).
        Cause cause = new("confiscated", Because: "captured on the road");
        StripResult result = DefeatRecovery.Strip(
            containers,
            playerPack,
            captorChest,
            takeStack: stack => stack.Definition == coin.Id,
            takeUnique: _ => true,
            cause: cause);

        Assert.True(result.Published);
        Assert.Equal(1, result.StacksAffected);
        Assert.Equal(1, result.UniqueMoved);
        Assert.Empty(result.DestroyedUnique);

        // Player keeps rations and protected heirloom; sword was cleanly unequipped and moved with history!
        ContainerContents playerAfter = containers.Read(playerPack);
        ContainerContents captorAfter = containers.Read(captorChest);
        Assert.Single(playerAfter.Stacks, s => s.Definition == rations.Id && s.Quantity == 4);
        Assert.Single(playerAfter.UniqueItems, u => u.Entity == heirloomEntity);
        Assert.False(containers.IsWorn(playerOwner, swordEntity));
        Assert.Single(captorAfter.Stacks, s => s.Definition == coin.Id && s.Quantity == 50);
        Assert.Single(captorAfter.UniqueItems, u => u.Entity == swordEntity);
        Assert.Equal("confiscated", histories.Of("captains-blade")!.Last.What);
    }

    [Fact]
    public void Failed_relocation_redirect_and_save_reload_never_double_charge_time_or_capture()
    {
        int captures = 0, beforeRelocates = 0, recoveries = 0, failures = 0;
        CaptureRules rules = new(
            onCaptured: (_, _) => captures++,
            onBeforeRelocate: (_, _) => beforeRelocates++,
            onRecovered: (_, _, _) => recoveries++,
            onFailed: (_, _) => failures++);

        ClockState savedClock;
        DefeatRecoveryState savedRecovery;
        LedgerState<Kept, string> savedLedger;

        // 1) Begin 100 s recovery, advance 40 s, save mid-Advancing.
        using (TripGame first = new() { AtOnce = Readiness.Ready })
        {
            first.Begin(CellarSpot);
            Clock clock = new(new SimpleTravelRules(), [], now: 0);
            DefeatRecovery recovery = new(clock, first.Crossings, rules);
            recovery.Begin(new DefeatPlan("unconscious", Duration: 100, Destination: VillageSpot));

            DefeatStep partial = recovery.Step(piece: 40);
            Assert.Equal(DefeatPhase.Advancing, partial.Phase);
            Assert.Equal(Passing.GoesOn, partial.ClockOutcome);
            Assert.Equal(40d, clock.Now, 6);
            Assert.Equal(1, captures);

            savedClock = clock.Read();
            savedRecovery = recovery.Read()!;
            savedLedger = first.Game.Game.Ledger.Read();
        }

        // 2) Reload mid-Advancing: finishes remaining 60 s (clock == 100, NOT 140), never re-runs OnCaptured.
        JsonSerializerOptions jsonOptions = new() { IncludeFields = true };
        string json = JsonSerializer.Serialize(savedRecovery, jsonOptions);
        DefeatRecoveryState? restored = JsonSerializer.Deserialize<DefeatRecoveryState>(json, jsonOptions);

        using (TripGame second = new(saved: savedLedger, now: savedClock.Now) { AtOnce = Readiness.Ready })
        {
            Clock clock = new(new SimpleTravelRules(), [], savedClock);
            DefeatRecovery recovery = new(clock, second.Crossings, rules);
            recovery.Restore(restored);
            Assert.Equal(DefeatPhase.Advancing, recovery.Phase);

            // Force NoRoom on primary destination so relocation fails.
            second.Finds = (_, _, _) => null;
            DefeatStep doneAdvancing = recovery.Step();
            Assert.Equal(Passing.Over, doneAdvancing.ClockOutcome);
            Assert.Equal(60d, doneAdvancing.Elapsed, 6);
            Assert.Equal(100d, clock.Now, 6);
            Assert.Equal(DefeatPhase.Relocating, recovery.Phase);

            second.Crossings.Step();
            Assert.Equal(DefeatPhase.Relocating, recovery.Phase);
            Assert.Equal(TripOutcome.NoRoom, recovery.LastFailure?.How);
            Assert.Equal((1, 1, 0, 1), (captures, beforeRelocates, recoveries, failures));

            // Save while in Relocating after failure, reload into a third session, redirect to FallbackSpot and land!
            savedClock = clock.Read();
            savedRecovery = recovery.Read()!;
            savedLedger = second.Game.Game.Ledger.Read();
        }

        using (TripGame third = new(saved: savedLedger, now: savedClock.Now) { AtOnce = Readiness.Ready })
        {
            Clock clock = new(new SimpleTravelRules(), [], savedClock);
            DefeatRecovery recovery = new(clock, third.Crossings, rules);
            recovery.Restore(savedRecovery);
            Assert.Equal(DefeatPhase.Relocating, recovery.Phase);

            recovery.Redirect(FallbackSpot);
            DefeatStep queued = recovery.Step();
            Assert.Equal(DefeatPhase.Relocating, queued.Phase);
            Assert.False(queued.Completed);
            third.Crossings.Step();

            // Ordinary Step -> Crossings.Step -> Step sequence surfaces Completed == true once, then returns idle default with 0 allocations.
            DefeatStep finished = recovery.Step();
            Assert.True(finished.Completed);
            Assert.Equal(DefeatPhase.Idle, finished.Phase);
            Assert.Equal(TripOutcome.Arrived, finished.RelocationEnd?.How);
            DefeatStep afterDone = recovery.Step();
            Assert.False(afterDone.Completed);
            Assert.Null(afterDone.RelocationEnd);

            Assert.Equal(DefeatPhase.Idle, recovery.Phase);
            Assert.Equal(100d, clock.Now, 6);
            Assert.Equal(FallbackSpot, third.Roster.Where(third.Player));
            Assert.Equal((1, 1, 1, 1), (captures, beforeRelocates, recoveries, failures));

            // Zero allocations when idle.
            Assert.Equal(0, Memory.Least(5, () => _ = recovery.Step()));
        }
    }

    [Fact]
    public void Nested_clock_passage_during_captivity_does_not_release_early_including_across_reload()
    {
        double? nestedTriggerAt = 10;
        int nestedStarted = 0;
        int relocationsStarted = 0;
        int recoveriesCompleted = 0;

        CaptureRules rules = new(
            onBeforeRelocate: (_, _) => relocationsStarted++,
            onRecovered: (_, _, _) => recoveriesCompleted++);

        ClockState savedClock;
        DefeatRecoveryState savedRecovery;
        LedgerState<Kept, string> savedLedger;

        // 1) Begin 100-unit captivity; at t=10 a Due starts a 20-unit nested passage. Calling Step(15) stops at t=15 inside the child passage!
        using (TripGame first = new() { AtOnce = Readiness.Ready })
        {
            first.Begin(CellarSpot);
            Clock clock = null!;
            clock = new Clock(new SimpleTravelRules(),
            [
                new Due("interrogation", () => nestedTriggerAt, _ =>
                {
                    nestedTriggerAt = null;
                    nestedStarted++;
                    clock.Begin("interrogation", length: 20);
                }),
            ], now: 0);

            DefeatRecovery recovery = new(clock, first.Crossings, rules);
            recovery.Begin(new DefeatPlan("captive", Duration: 100, Destination: VillageSpot));

            DefeatStep midNested = recovery.Step(piece: 15);
            Assert.Equal(1, nestedStarted);
            Assert.Equal(15d, clock.Now, 6);
            Assert.Equal("interrogation", clock.Passage?.Doing);
            Assert.Equal(Passing.GoesOn, midNested.ClockOutcome);
            // Captivity must stay Advancing and NOT queue relocation early!
            Assert.Equal(DefeatPhase.Advancing, midNested.Phase);
            Assert.Equal(DefeatPhase.Advancing, recovery.Phase);
            Assert.Null(first.Crossings.UnderWay);
            Assert.Equal(0, relocationsStarted);

            savedClock = clock.Read();
            savedRecovery = recovery.Read()!;
            savedLedger = first.Game.Game.Ledger.Read();
        }

        // 2) Reload while still inside the child passage: Restore must follow Passage.Within back to the parent captivity passage!
        JsonSerializerOptions jsonOptions = new() { IncludeFields = true };
        DefeatRecoveryState? restored = JsonSerializer.Deserialize<DefeatRecoveryState>(JsonSerializer.Serialize(savedRecovery, jsonOptions), jsonOptions);

        using (TripGame second = new(saved: savedLedger, now: savedClock.Now) { AtOnce = Readiness.Ready })
        {
            Clock clock = new(new SimpleTravelRules(), [], savedClock);
            DefeatRecovery recovery = new(clock, second.Crossings, rules);
            recovery.Restore(restored);

            Assert.Equal(DefeatPhase.Advancing, recovery.Phase);
            Assert.Equal("interrogation", clock.Passage?.Doing);
            Assert.Equal("captive", recovery.Passage?.Doing);

            // Passing another 20 units finishes the remaining 15 of "interrogation" (t=30) plus 5 of "captive" (t=35), leaving 85 of captivity.
            DefeatStep afterChild = recovery.Step(piece: 20);
            Assert.Equal(35d, clock.Now, 6);
            Assert.Equal("captive", clock.Passage?.Doing);
            Assert.Equal(DefeatPhase.Advancing, afterChild.Phase);
            Assert.Equal(0, relocationsStarted);

            // Finishing the remaining 85 units reaches t=120 (100 captive + 20 nested) and only now requests relocation.
            DefeatStep doneAdvancing = recovery.Step();
            Assert.Equal(120d, clock.Now, 6);
            Assert.Equal(Passing.Over, doneAdvancing.ClockOutcome);
            Assert.Equal(DefeatPhase.Relocating, doneAdvancing.Phase);
            Assert.Equal(1, relocationsStarted);

            second.Crossings.Step();
            DefeatStep completed = recovery.Step();
            Assert.True(completed.Completed);
            Assert.Equal(TripOutcome.Arrived, completed.RelocationEnd?.How);
            Assert.Equal(VillageSpot, second.Roster.Where(second.Player));
            Assert.Equal(1, recoveriesCompleted);
        }
    }

    private sealed class TimeRules(PlayTime play) : ITimeRules
    {
        public string? HeldBy => play.HeldBy;
    }

    private sealed class SimpleJourneyRules(Action<Journey, double> arrived) : IJourneyRules
    {
        public bool MayPass(Journey journey, Gate gate, double moment) => true;
        public Rolled Roll(Journey journey, double from, double to) => Rolled.There;
        public bool StaysInTheWay(Journey journey, string what) => false;
        public Takeover? TakesOver(Journey journey, double moment) => null;
        public void Arrived(Journey journey, double moment) => arrived(journey, moment);
        public void Ended(Journey journey, in Spot stands, double moment) { }
    }

    private sealed class SimpleTravelRules : ITravelRules, ITimeRules
    {
        public bool MayPass(RoadCourse course, Gate gate, double moment) => true;
    }

    private sealed class ProtectedContainer(EntityId owner, EntityId keptItem) : Container(owner)
    {
        public override bool LetsGo(UniqueInventoryItem item) => item.Entity != keptItem;
    }

    private sealed class SimpleHistoryRules : IHistoryRules
    {
        public string Call(in RustyWorlds.Handling.Holder who) => who.ToString();
        public void Warn(string what) => throw new InvalidOperationException(what);
    }

    private sealed class SimpleContentRules : RustyWorlds.Handling.IContentRules
    {
        public string Write(Container container) => "";
        public void Read(Container container, string written) { }
        public void Warn(string what) => throw new InvalidOperationException(what);
    }

    private sealed class CaptureRules(
        Action<DefeatPlan, double>? onCaptured = null,
        Action<DefeatPlan, double>? onBeforeRelocate = null,
        Action<DefeatPlan, Spot, double>? onRecovered = null,
        Action<DefeatPlan, TripEnd>? onFailed = null) : IDefeatRules
    {
        public void OnCaptured(DefeatPlan plan, double at) => onCaptured?.Invoke(plan, at);
        public void OnBeforeRelocate(DefeatPlan plan, double at) => onBeforeRelocate?.Invoke(plan, at);
        public void OnRecovered(DefeatPlan plan, in Spot landed, double at) => onRecovered?.Invoke(plan, landed, at);
        public void OnRelocationFailed(DefeatPlan plan, in TripEnd end) => onFailed?.Invoke(plan, end);
    }
}
