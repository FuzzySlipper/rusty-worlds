using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Tests.Roads;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places;

/// <summary>
/// Unified location authority in <see cref="Locations"/> (#13393): current place, live resident body vs. map travel,
/// apart-room return/continuation spots, atomic crossing commit/rollback with carried goods and companions,
/// zero abandoned-body observation leaks, and zero steady-state allocations.
/// </summary>
public sealed class LocationsTests
{
    private static readonly Spot Street = new(Parish.Village, new(30, 0, 3));
    private static readonly Spot HouseDoor = new(Parish.House, new(2, 0, 2));
    private static readonly Spot CellarEntry = new(Parish.Cellar, new(1, 0, 2));

    [Fact]
    public void Single_query_tracks_resident_apart_nested_return_continuation_and_reload()
    {
        Parish parish = new();
        Place cellar = parish.Atlas[Parish.Cellar];
        Place vault = parish.Atlas.Apart("vault", cellar, new(4, 0, 5));
        Place ruin = parish.Atlas.Apart("ruin", parish.Atlas[Parish.Land], new(200, 0, -150));

        LocationState savedLocation;
        LedgerState<Kept, string> savedLedger;
        double savedNow;
        Spot vaultSpot = new("vault", new(1, 0, 1));
        Spot cellarDoor = new(Parish.Cellar, new(3, 0, 4));
        Spot ruinSpot = new("ruin", new(2, 0, 2));

        using (TripGame game = new(parish.Atlas) { AtOnce = Readiness.Ready })
        {
            Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);
            game.Begin(HouseDoor);
            ActorId guard = game.Hire("guard", new(1, 0, 0));

            // On outermost/joined ground: resident with live body, not apart, no return spot, continuation == current spot.
            Location onFoot = locations.Of(game.Player);
            Assert.Equal(LocationKind.Resident, onFoot.Kind);
            Assert.True(onFoot.HasLiveBody);
            Assert.False(onFoot.IsTravelling);
            Assert.False(onFoot.InApartPlace);
            Assert.Same(parish.Atlas[Parish.House], onFoot.Place);
            Assert.Equal(HouseDoor, onFoot.Spot);
            Assert.Null(onFoot.ReturnSpot);
            Assert.Equal(HouseDoor, onFoot.ContinuationSpot);
            Assert.True(locations.ShareLiveGround(game.Player, guard));

            // Enter cellar through door: return and continuation point to the house door.
            Assert.Null(game.Crossings.Ask(new Trip("door", CellarEntry) { Through = HouseDoor, HoldsWorld = true }));
            game.Crossings.Step();
            Location inCellar = locations.Of(game.Player);
            Assert.Equal(LocationKind.Resident, inCellar.Kind);
            Assert.True(inCellar.HasLiveBody);
            Assert.True(inCellar.InApartPlace);
            Assert.Same(cellar, inCellar.Place);
            Assert.Equal(HouseDoor, inCellar.ReturnSpot);
            Assert.Equal(HouseDoor, inCellar.ContinuationSpot);

            // Companion in company shares the same apart-place return/continuation spot.
            Location guardInCellar = locations.Of(guard);
            Assert.True(guardInCellar.HasLiveBody);
            Assert.True(guardInCellar.InApartPlace);
            Assert.Equal(HouseDoor, guardInCellar.ReturnSpot);
            Assert.Equal(HouseDoor, guardInCellar.ContinuationSpot);

            // Unstick within the same apart place preserves the recorded return spot.
            Spot shiftedCellar = CellarEntry with { Feet = new(2, 0, 2) };
            Assert.Null(game.Crossings.Ask(new Trip("unstick", shiftedCellar) { HoldsWorld = true }));
            game.Crossings.Step();
            Assert.Equal(HouseDoor, locations.ReturnSpotOf(game.Player));
            Assert.Equal(HouseDoor, locations.ContinuationSpotOf(game.Player));

            // Descend into nested apart place (vault inside cellar): immediate return is cellarDoor, continuation is HouseDoor!
            Assert.Null(game.Crossings.Ask(new Trip("hatch", vaultSpot) { Through = cellarDoor, HoldsWorld = true }));
            game.Crossings.Step();
            Location inVault = locations.Of(game.Player);
            Assert.True(inVault.InApartPlace);
            Assert.Same(vault, inVault.Place);
            Assert.Equal(cellarDoor, inVault.ReturnSpot);
            Assert.Equal(HouseDoor, inVault.ContinuationSpot);
            Assert.Equal(2, game.Crossings.Returns.Count);

            savedLocation = locations.Read();
            savedLedger = game.Game.Game.Ledger.Read();
            savedNow = game.Roster.Now;
        }

        // Reload cold into vault: before landing completes, player is Away (no live body) yet return & continuation spots survive.
        JsonSerializerOptions jsonOptions = new() { IncludeFields = true };
        string json = JsonSerializer.Serialize(savedLocation, jsonOptions);
        LocationState? restoredLocation = JsonSerializer.Deserialize<LocationState>(json, jsonOptions);
        using (TripGame reloaded = new(parish.Atlas, savedLedger, savedNow) { AtOnce = Readiness.NotYet })
        {
            Locations locations = new(reloaded.Atlas, reloaded.Game.Game.Ledger, reloaded.Roster, reloaded.Crossings);
            locations.Restore(restoredLocation);

            Location cold = locations.Of(reloaded.Player);
            Assert.Equal(LocationKind.Away, cold.Kind);
            Assert.False(cold.HasLiveBody);
            Assert.True(cold.InApartPlace);
            Assert.Same(vault, cold.Place);
            Assert.Equal(cellarDoor, cold.ReturnSpot);
            Assert.Equal(HouseDoor, cold.ContinuationSpot);

            // Cold landing completes and preserves the full nested return stack.
            Assert.Null(reloaded.Crossings.Ask(new Trip("save-load", cold.Spot!.Value) { HoldsWorld = true }));
            reloaded.Makings[0].Now = Readiness.Ready;
            reloaded.Crossings.Step();

            Location landed = locations.Of(reloaded.Player);
            Assert.Equal(LocationKind.Resident, landed.Kind);
            Assert.True(landed.HasLiveBody);
            Assert.Equal(cellarDoor, landed.ReturnSpot);
            Assert.Equal(HouseDoor, landed.ContinuationSpot);

            // Climb back from vault to cellar: pops vault, keeps HouseDoor!
            reloaded.AtOnce = Readiness.Ready;
            Assert.Null(reloaded.Crossings.Ask(new Trip("ladder", cellarDoor) { HoldsWorld = true }));
            reloaded.Crossings.Step();
            Location backInCellar = locations.Of(reloaded.Player);
            Assert.Same(cellar, backInCellar.Place);
            Assert.Equal(HouseDoor, backInCellar.ReturnSpot);
            Assert.Equal(HouseDoor, backInCellar.ContinuationSpot);
            Assert.Single(reloaded.Crossings.Returns);

            // Teleport directly to an unrelated apart ruin without ReturnTo: clears stale cellar return and uses Atlas structural fallback.
            Assert.Null(reloaded.Crossings.Ask(new Trip("spell", ruinSpot) { HoldsWorld = true }));
            reloaded.Crossings.Step();
            Location inRuin = locations.Of(reloaded.Player);
            Assert.Same(ruin, inRuin.Place);
            Assert.True(inRuin.InApartPlace);
            Assert.Empty(reloaded.Crossings.Returns);
            Assert.Equal(new Spot(Parish.Land, new(200, 0, -150)), inRuin.ReturnSpot);
            Assert.Equal(new Spot(Parish.Land, new(200, 0, -150)), inRuin.ContinuationSpot);

            // Moving/unsticking within the same apart ruin (with no recorded entry) preserves the structural fallback, never making ruin its own exit!
            Spot ruinInnerSpot = new("ruin", new(5, 0, 6));
            Assert.Null(reloaded.Crossings.Ask(new Trip("unstick", ruinInnerSpot) { HoldsWorld = true }));
            reloaded.Crossings.Step();
            Location unstuckInRuin = locations.Of(reloaded.Player);
            Assert.Same(ruin, unstuckInRuin.Place);
            Assert.Equal(ruinInnerSpot, unstuckInRuin.Spot);
            Assert.Empty(reloaded.Crossings.Returns);
            Assert.Equal(new Spot(Parish.Land, new(200, 0, -150)), unstuckInRuin.ReturnSpot);
            Assert.Equal(new Spot(Parish.Land, new(200, 0, -150)), unstuckInRuin.ContinuationSpot);

            // Reloading after an intra-ruin unstick still preserves the structural fallback outside ruin.
            LocationState ruinState = locations.Read();
            Assert.Empty(ruinState.Returns);
            LedgerState<Kept, string> ruinLedger = reloaded.Game.Game.Ledger.Read();
            using (TripGame ruinReloaded = new(parish.Atlas, ruinLedger, reloaded.Roster.Now) { AtOnce = Readiness.Ready })
            {
                Locations ruinLoc = new(ruinReloaded.Atlas, ruinReloaded.Game.Game.Ledger, ruinReloaded.Roster, ruinReloaded.Crossings);
                ruinLoc.Restore(ruinState);
                Assert.Null(ruinReloaded.Crossings.Ask(new Trip("save-load", ruinInnerSpot) { HoldsWorld = true }));
                ruinReloaded.Crossings.Step();
                Assert.Equal(new Spot(Parish.Land, new(200, 0, -150)), ruinLoc.ReturnSpotOf(ruinReloaded.Player));
                Assert.Equal(new Spot(Parish.Land, new(200, 0, -150)), ruinLoc.ContinuationSpotOf(ruinReloaded.Player));
            }

            // Explicit ReturnTo on Trip overrides structural fallback.
            Spot campReturn = new(Parish.Village, new(12, 0, 5));
            Assert.Null(reloaded.Crossings.Ask(new Trip("portal", CellarEntry) { ReturnTo = campReturn, HoldsWorld = true }));
            reloaded.Crossings.Step();
            Assert.Equal(campReturn, locations.ReturnSpotOf(reloaded.Player));

            // Returning to outermost ground clears all apart return state.
            Assert.Null(reloaded.Crossings.Ask(new Trip("exit", Street) { HoldsWorld = true }));
            reloaded.Crossings.Step();
            Location outside = locations.Of(reloaded.Player);
            Assert.False(outside.InApartPlace);
            Assert.Null(outside.ReturnSpot);
            Assert.Equal(Street, outside.ContinuationSpot);
            Assert.Empty(reloaded.Crossings.Returns);
        }
    }

    [Fact]
    public void Nested_explicit_return_to_outside_reports_that_spot_as_both_return_and_continuation()
    {
        Parish parish = new();
        Place cellar = parish.Atlas[Parish.Cellar];
        Place vault = parish.Atlas.Apart("vault", cellar, new(4, 0, 5));

        Spot cellarDoor = new(Parish.Cellar, new(3, 0, 4));
        Spot vaultSpot = new("vault", new(1, 0, 1));
        Spot outdoorCamp = new(Parish.Village, new(18, 0, 9));

        using TripGame game = new(parish.Atlas) { AtOnce = Readiness.Ready };
        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);
        game.Begin(HouseDoor);

        // Enter cellar through HouseDoor, then enter nested vault with explicit outdoor ReturnTo = outdoorCamp.
        Assert.Null(game.Crossings.Ask(new Trip("door", CellarEntry) { Through = HouseDoor, HoldsWorld = true }));
        game.Crossings.Step();
        Assert.Equal(HouseDoor, locations.ReturnSpotOf(game.Player));
        Assert.Equal(HouseDoor, locations.ContinuationSpotOf(game.Player));

        Assert.Null(game.Crossings.Ask(new Trip("scripted-hatch", vaultSpot) { ReturnTo = outdoorCamp, HoldsWorld = true }));
        game.Crossings.Step();

        Location scriptedVault = locations.Of(game.Player);
        Assert.Same(vault, scriptedVault.Place);
        Assert.Equal(outdoorCamp, scriptedVault.ReturnSpot);
        Assert.Equal(outdoorCamp, scriptedVault.ContinuationSpot);
        Assert.Equal(outdoorCamp, game.Crossings.ReturnSpot);
        Assert.Equal(outdoorCamp, game.Crossings.ContinuationSpot);

        // Stepping back to cellar and descending normally via Through = cellarDoor still continues at HouseDoor.
        Assert.Null(game.Crossings.Ask(new Trip("back", cellarDoor) { HoldsWorld = true }));
        game.Crossings.Step();
        Assert.Null(game.Crossings.Ask(new Trip("normal-hatch", vaultSpot) { Through = cellarDoor, HoldsWorld = true }));
        game.Crossings.Step();

        Location normalVault = locations.Of(game.Player);
        Assert.Equal(cellarDoor, normalVault.ReturnSpot);
        Assert.Equal(HouseDoor, normalVault.ContinuationSpot);
        Assert.Equal(cellarDoor, game.Crossings.ReturnSpot);
        Assert.Equal(HouseDoor, game.Crossings.ContinuationSpot);
    }

    [Fact]
    public void Climbing_via_two_way_door_into_parent_without_recorded_entry_retains_structural_exit()
    {
        Parish parish = new();
        Place cellar = parish.Atlas[Parish.Cellar];
        Place vault = parish.Atlas.Apart("vault", cellar, new(4, 0, 5));

        Spot cellarHatch = new(Parish.Cellar, new(3, 0, 4));
        Spot vaultLadder = new("vault", new(1, 0, 1));
        Spot expectedHouseExit = new(Parish.House, new(2, 0, 2));

        using TripGame game = new(parish.Atlas) { AtOnce = Readiness.Ready };
        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);

        // Cold start directly in cellar with an empty return stack.
        game.Begin(CellarEntry);
        Assert.Empty(game.Crossings.Returns);
        Assert.Equal(expectedHouseExit, locations.ReturnSpotOf(game.Player));
        Assert.Equal(expectedHouseExit, locations.ContinuationSpotOf(game.Player));

        // Two-way LeadsTo doors between cellar and nested vault.
        Use goDown = new(new("go-down", "Descend into vault."), "Go down");
        Use goUp = new(new("go-up", "Climb back to cellar."), "Go up");
        LeadsTo downDoor = new(game.Crossings, goDown, here: cellarHatch, there: vaultLadder);
        LeadsTo upDoor = new(game.Crossings, goUp, here: vaultLadder, there: cellarHatch);

        Assert.True(game.Roster.TryGet(game.Player, out Rusty.Engine.Entities.Actor? playerActor));
        Asking asking = new(game.Player, playerActor, default);

        // Descend into vault: cellarHatch is recorded as vault's return, and continuation resolves through cellar's structural fallback to house!
        Assert.Null(downDoor.Do(asking, goDown.Verb));
        game.Crossings.Step();
        Location inVault = locations.Of(game.Player);
        Assert.Same(vault, inVault.Place);
        Assert.Equal(cellarHatch, inVault.ReturnSpot);
        Assert.Equal(expectedHouseExit, inVault.ContinuationSpot);
        Assert.Equal(expectedHouseExit, game.Crossings.ContinuationSpot);

        // Climb back up to cellar via two-way door (Through = vaultLadder): vault entry is discarded, cellar NEVER records vaultLadder as its exit!
        Assert.Null(upDoor.Do(asking, goUp.Verb));
        game.Crossings.Step();
        Location backInCellar = locations.Of(game.Player);
        Assert.Same(cellar, backInCellar.Place);
        Assert.Empty(game.Crossings.Returns);
        Assert.Equal(expectedHouseExit, backInCellar.ReturnSpot);
        Assert.Equal(expectedHouseExit, backInCellar.ContinuationSpot);
    }

    [Fact]
    public void Failed_crossings_preserve_carried_goods_companions_return_stack_and_survive_reload()
    {
        using TripGame game = new();
        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);
        Things things = new(game.Game.Game.Store, game.Game.Game, warned => throw new InvalidOperationException(warned))
        {
            Makes = (_, _) => Cottage.Bag,
        };
        game.Things = things;
        game.Begin(HouseDoor);
        ActorId guard = game.Hire("guard", new(1, 0, 0));

        // Put a carried crate in the house and move it atomically ONLY inside ICrossingRules.Moved.
        string crate = things.Put("crate", HouseDoor with { Feet = HouseDoor.Feet + new Vector3(0.5f, 0, 0) });
        things.ComeAll();
        int movedHookCalls = 0;
        game.OnMoved = (_, arrivals) =>
        {
            movedHookCalls++;
            Spot playerArrival = arrivals[0].At;
            things.Move(crate, playerArrival with { Feet = playerArrival.Feet + new Vector3(0.5f, 0, 0) });
        };

        // 1) Immediate refused exit leaves crate, guard, player, and return stack completely intact.
        game.Refusing = _ => "Exit is barred.";
        Assert.Equal("Exit is barred.", game.Crossings.Ask(new Trip("door", CellarEntry) { Through = HouseDoor, HoldsWorld = true }));
        game.Crossings.Step();
        Assert.Equal(0, movedHookCalls);
        Assert.Equal(HouseDoor, game.Roster.Where(game.Player));
        Assert.Equal(Parish.House, things.WhereIs(crate)!.Value.Place);
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(guard));
        Assert.Empty(game.Crossings.Returns);

        // 2) Late refused exit (after ground is ready) leaves everything intact.
        int asks = 0;
        game.Refusing = _ => asks++ == 0 ? null : "A guard blocks the stairs.";
        Assert.Null(game.Crossings.Ask(new Trip("door", CellarEntry) { Through = HouseDoor, HoldsWorld = true }));
        game.Makings[^1].Now = Readiness.Ready;
        game.Crossings.Step();
        Assert.Equal(0, movedHookCalls);
        Assert.Equal(HouseDoor, game.Roster.Where(game.Player));
        Assert.Equal(Parish.House, things.WhereIs(crate)!.Value.Place);
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(guard));
        Assert.Empty(game.Crossings.Returns);

        // 3) NoRoom for MustFit companion rolls back cleanly without moving crate or touching return stack.
        game.Refusing = _ => null;
        game.Along = (_, along) => along[0] = along[0] with { MustFit = true };
        game.Finds = (who, near, _) => who.Who == game.Player ? near : null;
        Assert.Null(game.Crossings.Ask(new Trip("door", CellarEntry) { Through = HouseDoor, HoldsWorld = true }));
        game.Makings[^1].Now = Readiness.Ready;
        game.Crossings.Step();
        Assert.Equal(0, movedHookCalls);
        Assert.Equal(HouseDoor, game.Roster.Where(game.Player));
        Assert.Equal(Parish.House, things.WhereIs(crate)!.Value.Place);
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(guard));
        Assert.Empty(game.Crossings.Returns);

        // 4) Succeeding crossing moves player, companion, AND carried crate BEFORE old ground unloads!
        game.Along = (_, _) => { };
        game.Finds = (_, near, taken) => near with { Feet = near.Feet + new Vector3(taken.Count, 0, 0) };
        Assert.Null(game.Crossings.Ask(new Trip("door", CellarEntry) { Through = HouseDoor, HoldsWorld = true }));
        game.Makings[^1].Now = Readiness.Ready;
        game.Crossings.Step();

        Assert.Equal(1, movedHookCalls);
        Assert.Equal(Parish.Cellar, locations.Of(game.Player).PlaceName);
        Assert.Equal(HouseDoor, locations.ReturnSpotOf(game.Player));
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(guard));
        Assert.Equal(Parish.Cellar, locations.Of(guard).PlaceName);
        // Crate is still live in cellar — oldGround.LetGo did NOT unload it!
        Assert.True(things.TryGet(crate, out Usable _));
        Assert.Equal(Parish.Cellar, things.WhereIs(crate)!.Value.Place);

        // 5) Save and reload with a failing cold landing first, then retry cleanly.
        LedgerState<Kept, string> savedLedger = game.Game.Game.Ledger.Read();
        ThingsState savedThings = things.Read();
        LocationState savedLoc = locations.Read();
        double savedNow = game.Roster.Now;

        using TripGame cold = new(saved: savedLedger, now: savedNow);
        Locations coldLoc = new(cold.Atlas, cold.Game.Game.Ledger, cold.Roster, cold.Crossings);
        coldLoc.Restore(savedLoc);
        Things coldThings = new(cold.Game.Game.Store, cold.Game.Game, warned => throw new InvalidOperationException(warned))
        {
            Makes = (_, _) => Cottage.Bag,
        };
        coldThings.Restore(savedThings);
        cold.Things = coldThings;

        // First cold landing fails (NoRoom): player stays Away, HoldsWorld stays true, return stack and crate state remain intact.
        cold.Finds = (_, _, _) => null;
        Spot savedPlayerSpot = coldLoc.SpotOf(cold.Player)!.Value;
        Assert.Null(cold.Crossings.Ask(new Trip("save-load", savedPlayerSpot) { HoldsWorld = true }));
        cold.Makings[0].Now = Readiness.Ready;
        cold.Crossings.Step();
        Assert.True(cold.Crossings.HoldsWorld);
        Assert.Equal(LocationKind.Away, coldLoc.Of(cold.Player).Kind);
        Assert.Equal(HouseDoor, coldLoc.ReturnSpotOf(cold.Player));
        Assert.Equal(Parish.Cellar, coldThings.WhereIs(crate)!.Value.Place);

        // Retry cold landing once room exists: player, companion, crate, and return spot all come in together.
        cold.Finds = (_, near, taken) => near with { Feet = near.Feet + new Vector3(taken.Count, 0, 0) };
        Assert.Null(cold.Crossings.Ask(new Trip("save-load", savedPlayerSpot) { HoldsWorld = true }));
        cold.Makings[1].Now = Readiness.Ready;
        cold.Crossings.Step();
        coldThings.ComeAll();

        Assert.False(cold.Crossings.HoldsWorld);
        Assert.Equal(LocationKind.Resident, coldLoc.Of(cold.Player).Kind);
        Assert.Equal(Parish.Cellar, coldLoc.Of(cold.Player).PlaceName);
        Assert.Equal(HouseDoor, coldLoc.ReturnSpotOf(cold.Player));
        Assert.Equal(Presence.Awake, cold.Roster.PresenceOf(guard));
        Assert.Equal(Parish.Cellar, coldLoc.Of(guard).PlaceName);
        Assert.True(coldThings.TryGet(crate, out Usable _));
        Assert.Equal(Parish.Cellar, coldThings.WhereIs(crate)!.Value.Place);
    }

    [Fact]
    public void Map_travel_reports_non_resident_and_leaks_zero_entities_or_sounds_at_abandoned_body()
    {
        Road road = RoadTests.Bent;
        Atlas atlas = new();
        atlas.Outermost(road.Place);

        using TestGround ground = new();
        Hamlet hamlet = new() { Atlas = atlas };
        Edges edges = new(atlas, hamlet.Roster);
        ActorId player = hamlet.Ledger.Know(ActorOrigin.Named("captain"));
        Spot startSpot = road.At(0, RoadDirection.Forward);
        hamlet.Roster.Send(player, Whereabouts.At(startSpot));
        hamlet.Roster.Step(0);

        ActorId guard = hamlet.Roster.Make(ActorOrigin.Made("guard"), startSpot with { Feet = new(2, 0, 0) });
        hamlet.Roster.Send(guard, Whereabouts.InCompanyOf(player));
        ActorId villager = hamlet.Roster.Make(ActorOrigin.Made("child"), startSpot with { Feet = new(0, 0, -3) });
        hamlet.Roster.Step(0);

        Things things = new(hamlet.Store, hamlet, warned => throw new InvalidOperationException(warned))
        {
            Makes = (_, _) => Cottage.Bag,
        };
        string crate = things.Put("crate", startSpot with { Feet = new(1, 0, -2) });
        things.ComeAll();

        TravelTestRules travelRules = new();
        Crossings crossings = new(player, atlas, hamlet.Roster, edges, travelRules);
        Clock clock = null!;
        RoadTravel travel = null!;
        clock = new Clock(travelRules, [new Due("travel", () => travel?.NextAt, at => travel!.SettleAt(at))], 0);
        travel = new RoadTravel(player, hamlet.Roster, clock, crossings, travelRules);
        Locations locations = new(atlas, hamlet.Ledger, hamlet.Roster, crossings, travel);

        RosterThings rosterThings = new(hamlet.Ledger, hamlet.Roster, player, new(.3f, .3f), (who, _) =>
            new Thing(who == villager ? "villager" : "guard", ThingKind.Someone, default, default))
        {
            Locations = locations,
        };

        List<Happening> events = [];
        SightTestRules sightRules = new(player, locations, things, rosterThings, events);
        Sight sight = new(sightRules, ground.Walkable);

        Inspector inspector = new(hamlet.Roster, hamlet.Ledger,
            who => who == player ? "player" : who == villager ? "villager" : "guard",
            at => $"{at:0.0}s",
            () => player)
        {
            Locations = locations,
        };

        // On foot: player has a live body, sees villager + crate, and Inspector finds nearest villager.
        sight.Look(new Gaze(startSpot.Feet + Vector3.UnitY * 1.6f, -Vector3.UnitZ), clock.Now);
        Assert.True(locations.HasLiveBody(player));
        Assert.True(sight.Sees("villager"));
        Assert.True(sight.Sees(crate));
        Assert.NotNull(inspector.Find(Inspector.Nearest));

        // Set out on map travel (note: deliberately leaving villager & crate loaded at old departure spot!).
        Assert.Null(travel.SetOut(road, RoadDirection.Forward, speed: 2.0));
        travel.Advance(10); // 20 m along road, far from old body at (0,0,0)

        Location playerLoc = locations.Of(player);
        Location guardLoc = locations.Of(guard);
        Assert.Equal(LocationKind.Travelling, playerLoc.Kind);
        Assert.False(playerLoc.HasLiveBody);
        Assert.True(playerLoc.IsTravelling);
        Assert.Equal(travel.Where(), playerLoc.Spot);

        // Companion in company also reports travelling at leader's road spot, not abandoned body!
        Assert.Equal(LocationKind.Travelling, guardLoc.Kind);
        Assert.False(guardLoc.HasLiveBody);
        Assert.Equal(travel.Where(), guardLoc.Spot);

        // Live-ground checks never connect travelling player to villager at departure spot.
        Assert.False(locations.ShareLiveGround(player, villager));
        Assert.False(locations.IsResidentOn(player, road.Place));

        // RosterThings and Things.About(things, observer) emit ZERO entities while travelling.
        List<Thing> emitted = [];
        rosterThings.About(emitted);
        things.About(emitted, playerLoc);
        Assert.Empty(emitted);

        // Sight emits ZERO physical entities and suppresses physical sounds at the old body, while map-only items and player news work!
        sightRules.MapPin = new Thing("town-pin", ThingKind.Place, new(50, 0, 0), new(.5f, 2)) { OnMap = true, OnMapOnly = true };
        events.Add(new Happening(1, clock.Now, "bell") { Who = "villager", Sound = "a loud bell", Where = startSpot.Feet, Carries = 50 });
        events.Add(new Happening(2, clock.Now, "travel-note") { Who = "player" });
        sight.Look(new Gaze(startSpot.Feet + Vector3.UnitY * 1.6f, -Vector3.UnitZ), clock.Now);

        Assert.Equal(0, sight.InView.Length);
        Assert.False(sight.Sees("villager"));
        Assert.False(sight.Sees(crate));
        Assert.DoesNotContain(sight.Known, one => one.Thing.Id == "villager" || one.Thing.Id == crate);
        Assert.Contains(sight.Known, one => one.Thing.Id == "town-pin");
        Assert.DoesNotContain(sight.News, n => n.Happening.What == "sound");
        Assert.DoesNotContain(sight.News, n => n.Happening.What == "bell");
        Assert.Single(sight.News, n => n.Happening.What == "travel-note");

        // Inspector reports travelling (here == false) and never matches abandoned-body neighbors via nearest/ahead.
        JsonObject playerData = inspector.Data(player);
        Assert.False((bool)playerData["here"]!);
        Assert.Equal(20f, (float)playerData["inPlace"]![0]!, 2);
        Assert.Contains(inspector.Of(player).Lines, line => line.About == About.Where && line.Line.StartsWith("travelling", StringComparison.Ordinal));
        Assert.Null(inspector.Find(Inspector.Nearest));
        Assert.Null(inspector.Find(Inspector.Ahead));
        Assert.Null(inspector.Data(villager)["feet"]);

        // Step down back onto live ground: live resident body and observations resume cleanly.
        Assert.Null(travel.StepDown());
        crossings.Step();
        Assert.False(travel.IsActive);
        Assert.True(locations.HasLiveBody(player));
        Assert.Equal(LocationKind.Resident, locations.Of(player).Kind);
        Assert.True(locations.ShareLiveGround(player, villager));
    }

    [Fact]
    public void Authoritative_location_queries_allocate_nothing_in_steady_state()
    {
        Parish parish = new();
        Place cellar = parish.Atlas[Parish.Cellar];
        parish.Atlas.Apart("vault", cellar, new(4, 0, 5));

        using TripGame game = new(parish.Atlas) { AtOnce = Readiness.Ready };
        game.Begin(HouseDoor);
        ActorId guard = game.Hire("guard", new(1, 0, 0));

        Road road = new("lane", Parish.Village, [new(5, 0, 5), new(35, 0, 5)]);
        Clock clock = null!;
        RoadTravel travel = null!;
        TravelTestRules travelRules = new();
        clock = new Clock(travelRules, [new Due("travel", () => travel?.NextAt, at => travel!.SettleAt(at))], 0);
        travel = new RoadTravel(game.Player, game.Roster, clock, game.Crossings, travelRules);
        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings, travel);

        // 1) Resident on foot + unmade square check: 0 bytes allocated and 0 new squares created.
        Spot farSquare = new("land 99,99", new(1, 0, 1));
        ActorId distant = game.Roster.Make(ActorOrigin.Made("child"), farSquare);
        game.Game.Step();
        int squaresBefore = game.Atlas.SquareCount;
        Assert.Equal(0, Memory.Least(5, () =>
        {
            _ = locations.Of(game.Player);
            _ = locations.Of(guard);
            _ = locations.Of(distant);
            _ = locations.HasLiveBody(game.Player);
            _ = locations.ShareLiveGround(game.Player, guard);
            _ = locations.SceneBeginningOf(game.Player, Parish.House, game.Grounds);
        }));
        Assert.Equal(squaresBefore, game.Atlas.SquareCount);

        // 2) Inside nested apart places (house -> cellar -> vault): 0 bytes allocated.
        Assert.Null(game.Crossings.Ask(new Trip("door", CellarEntry) { Through = HouseDoor, HoldsWorld = true }));
        game.Crossings.Step();
        Assert.Null(game.Crossings.Ask(new Trip("hatch", new Spot("vault", new(1, 0, 1))) { Through = new Spot(Parish.Cellar, new(3, 0, 4)), HoldsWorld = true }));
        game.Crossings.Step();
        Assert.Equal(0, Memory.Least(5, () =>
        {
            _ = locations.Of(game.Player);
            _ = locations.ReturnSpotOf(game.Player);
            _ = locations.ContinuationSpotOf(game.Player);
            _ = locations.Of(guard);
        }));

        // 3) Active RoadTravel: 0 bytes allocated.
        Assert.Null(travel.SetOut(road, RoadDirection.Forward, speed: 2.0));
        travel.Advance(5);
        Assert.Equal(0, Memory.Least(5, () =>
        {
            _ = locations.Of(game.Player);
            _ = locations.Of(game.Player, clock.Now);
            _ = locations.Of(guard);
            _ = locations.IsTravelling(game.Player);
            _ = locations.HasLiveBody(game.Player);
            _ = locations.ShareLiveGround(game.Player, guard);
        }));
    }

    private sealed class TravelTestRules : ICrossingRules, ITravelRules, ITimeRules
    {
        public string? Refuses(Trip trip) => null;
        public IGetsReady MakeReady(Trip trip) => new ReadyNow();
        public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => near;
        public bool MayPass(RoadCourse course, Gate gate, double moment) => true;

        private sealed class ReadyNow : IGetsReady
        {
            public Readiness Look() => Readiness.Ready;
            public void Arrived() { }
            public void LetGo() { }
        }
    }

    private sealed class SightTestRules(
        ActorId player,
        Locations locations,
        Things things,
        RosterThings rosterThings,
        List<Happening> events) : ISightRules
    {
        public Thing? MapPin { get; set; }
        public string Self => "player";
        public bool HasLiveBody => locations.HasLiveBody(player);

        public void About(List<Thing> into)
        {
            if (MapPin is Thing pin) into.Add(pin);
            Location here = locations.Of(player);
            things.About(into, here);
            rosterThings.About(into);
        }

        public Vector3? BeginningOf(string place) => locations.IsResidentOn(player, place) ? Vector3.Zero : null;

        public void HappenedSince(long number, List<Happening> happenings)
        {
            foreach (Happening one in events)
                if (one.Number > number) happenings.Add(one);
        }
    }

    private sealed class TestGround : IDisposable
    {
        private readonly Rusty.Engine.Testing.EngineTestHost host = Rusty.Engine.Testing.EngineTestHost.Create();
        private readonly Rusty.Engine.SpatialSession session;

        public TestGround()
        {
            Rusty.Engine.SpatialSession? s = null;
            WalkGround? w = null;
            host.Call(engine =>
            {
                s = engine.Spatial.CreateSession(new Rusty.Engine.SpatialSessionConfig(1, 16, Rusty.Engine.VoxelSurfaceMode.GreedyCubes));
                w = new WalkGround(new Barriers(engine.Spatial, s));
            });
            session = s!;
            Walkable = w!;
        }

        public WalkGround Walkable { get; }

        public void Dispose()
        {
            host.Call(_ => session.Dispose());
            host.Dispose();
        }
    }
}
