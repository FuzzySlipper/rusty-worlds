using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Tests.Places;
using RustyWorlds.Tests.Saving;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// Unit and real-Engine integration tests for <see cref="Companions"/> and <see cref="CompanionMind"/> (#13400):
/// orders (Follow/Stay/Guard), dismissal &amp; voluntary departure, friendly fire, atomic pack exchange via Contents+Deal,
/// Crossings + holdback + failed-crossing coherence, safe same-ground regrouping, mortal vs. protected mortality,
/// DefeatRecovery extraction, combat/morale coexistence, zero-allocation steady stepping, and save/reload round-trips.
/// </summary>
public sealed class CompanionsTests
{
    private sealed class TestCompanionRules : ICompanionRules
    {
        public Func<ActorId, int, string?>? OnMayJoin { get; set; }
        public Func<ActorId, CompanionMortality>? OnMortality { get; set; }
        public Func<ActorId, ActorId, string?>? OnServiceSide { get; set; }
        public Func<ActorId, string?>? OnHostileSide { get; set; }
        public Func<ActorId, Trip, bool>? OnMayCross { get; set; }
        public Func<ActorId, Trip, bool>? OnMustFit { get; set; }
        public Func<ActorId, Spot, BodySize, bool, Spot?>? OnFindRegroup { get; set; }
        public Func<ActorId, Spot, Spot, bool>? OnAcceptsRegroup { get; set; }
        public Func<ActorId, double, string?>? OnDepartureReason { get; set; }
        public Func<ActorId, CompanionDepartureKind, Spot?, Whereabouts?>? OnDepartureWhereabouts { get; set; }
        public Func<ActorId, int, double, double, double, FriendlyFireReaction>? OnFriendlyFireRule { get; set; }
        public Func<ActorId, ActorId, string?>? OnMayExchange { get; set; }
        public Func<ActorId, ActorId, Location, double, DefeatPlan?>? OnPlanExtraction { get; set; }

        public List<string> Events { get; } = [];
        public List<CompanionDeparture> Departures { get; } = [];

        public string? MayJoin(ActorId companion, int currentPartySize) => OnMayJoin?.Invoke(companion, currentPartySize);
        public CompanionMortality Mortality(ActorId companion) => OnMortality?.Invoke(companion) ?? CompanionMortality.Mortal;
        public string? ServiceSide(ActorId leader, ActorId companion) => OnServiceSide?.Invoke(leader, companion);
        public string? HostileSide(ActorId companion) => OnHostileSide?.Invoke(companion);
        public bool MayCross(ActorId companion, Trip trip) => OnMayCross?.Invoke(companion, trip) ?? true;
        public bool MustFitOnCrossing(ActorId companion, Trip trip) => OnMustFit?.Invoke(companion, trip) ?? false;
        public Spot? FindRegroupSpot(ActorId companion, in Spot leaderSpot, BodySize body, bool isCrossingFallback) => OnFindRegroup?.Invoke(companion, leaderSpot, body, isCrossingFallback);
        public bool AcceptsRegroupSpot(ActorId companion, in Spot leaderSpot, in Spot candidate) => OnAcceptsRegroup?.Invoke(companion, leaderSpot, candidate) ?? true;
        public string? DepartureReason(ActorId companion, double now) => OnDepartureReason?.Invoke(companion, now);
        public Whereabouts? DepartureWhereabouts(ActorId companion, CompanionDepartureKind kind, Spot? currentSpot) =>
            OnDepartureWhereabouts is not null ? OnDepartureWhereabouts(companion, kind, currentSpot) : (currentSpot is Spot s ? Whereabouts.At(s) : null);
        public FriendlyFireReaction OnFriendlyFire(ActorId companion, int totalHits, double totalDamage, double hitDamage, double now) =>
            OnFriendlyFireRule is not null ? OnFriendlyFireRule(companion, totalHits, totalDamage, hitDamage, now) : (totalHits > 2 ? FriendlyFireReaction.TurnHostile : FriendlyFireReaction.Warn);
        public string? MayExchange(ActorId leader, ActorId companion) => OnMayExchange?.Invoke(leader, companion);
        public DefeatPlan? PlanExtraction(ActorId leader, ActorId rescuer, in Location leaderLocation, double now) => OnPlanExtraction?.Invoke(leader, rescuer, leaderLocation, now);

        public void OnJoined(ActorId companion, CompanionOrder order, double now) => Events.Add($"joined:{companion.Value}:{order}");
        public void OnOrderChanged(ActorId companion, CompanionOrder was, CompanionOrder nowOrder, double at) => Events.Add($"order:{companion.Value}:{was}->{nowOrder}");
        public void OnHeldBack(ActorId companion, Trip trip, in Spot waitingAt) => Events.Add($"held:{companion.Value}:{waitingAt.Place}");
        public void OnRejoined(ActorId companion, in Spot at) => Events.Add($"rejoined:{companion.Value}:{at.Place}");
        public void OnRegrouped(ActorId companion, in Spot from, in Spot to) => Events.Add($"regrouped:{companion.Value}:{to.Place}");
        public void OnFriendlyFireWarning(ActorId companion, int hits, double totalDamage, double now) => Events.Add($"warn:{companion.Value}:{hits}");
        public void OnDeparted(in CompanionDeparture departure)
        {
            Departures.Add(departure);
            Events.Add($"departed:{departure.Who.Value}:{departure.Kind}");
        }
    }

    [Fact]
    public void Small_party_joins_shares_side_respects_cap_and_reverts_on_dismissal()
    {
        Hamlet game = new();
        ActorId leader = Put(game, "captain", new(0, 0, 0), "party");
        ActorId a = Put(game, "guard", new(2, 0, 0), "watch");
        ActorId b = Put(game, "guard", new(3, 0, 0), "watch");
        ActorId c = Put(game, "guard", new(4, 0, 0), "guild");
        ActorId d = Put(game, "guard", new(5, 0, 0), "watch");

        TestCompanionRules rules = new();
        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, rules, tuning: new CompanionTuning { MaxPartySize = 3 });

        Assert.Throws<ArgumentException>(() => companions.Join(leader, 1.0));
        Assert.Null(companions.Join(a, 1.0));
        Assert.Equal("Already in service.", companions.Join(a, 1.5));
        Assert.Null(companions.Join(b, 2.0));
        Assert.Null(companions.Join(c, 3.0));
        Assert.Equal("The party is full.", companions.Join(d, 4.0));

        Assert.Equal(3, companions.Count);
        Assert.Equal([a, b, c], companions.Active);
        Assert.Equal(Attitude.Friendly, game.Sides.Of(a, leader));
        Assert.Equal(Attitude.Friendly, game.Sides.Of(c, leader));
        Assert.Equal(WhereKind.Company, game.Ledger.WhereaboutsOf(a)?.Kind);
        Assert.Equal(leader, game.Ledger.WhereaboutsOf(a)?.With);

        // Dismiss c and verify prior side ("guild") is restored and slot opens for d.
        Assert.True(companions.Dismiss(c, 5.0, "paid off"));
        Assert.False(companions.Contains(c));
        Assert.Equal(2, companions.Count);
        Assert.True(game.Roster.TryGet(c, out Actor? cActor));
        Assert.Equal("guild", cActor!.Get<Side>().Name);
        Assert.Equal(Attitude.Neutral, game.Sides.Of(c, leader));
        Assert.Equal(WhereKind.At, game.Ledger.WhereaboutsOf(c)?.Kind);

        // Custom MayJoin refusal.
        rules.OnMayJoin = (_, _) => "Needs guild rank.";
        Assert.Equal("Needs guild rank.", companions.Join(d, 6.0));
        rules.OnMayJoin = null;
        Assert.Null(companions.Join(d, 6.5));
        Assert.Equal(3, companions.Count);
    }

    [Fact]
    public void Follow_stay_guard_orders_and_CompanionMind_ignore_yielded_foes_and_note_leader_down()
    {
        Hamlet game = new();
        ActorId leader = Put(game, "captain", new(0, 0, 0), "party");
        ActorId follower = Put(game, "guard", new(5, 0, 0), "watch");
        ActorId waiter = Put(game, "guard", new(1, 0, 2), "watch");
        ActorId bodyguard = Put(game, "guard", new(1, 0, -1), "watch");
        ActorId raider = Put(game, "guard", new(2, 0, -2), "wild");
        ActorId yieldedRaider = Put(game, "guard", new(1, 0, -1.5f), "wild");

        game.Yields.Add(yieldedRaider, leader, now: 1.0);

        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, yields: game.Yields);
        Assert.Null(companions.Join(follower, 1.0, CompanionOrder.Follow));
        Spot waitPost = new(Hamlet.Gate, new(1, 0, 2));
        Assert.Null(companions.Join(waiter, 1.0, CompanionOrder.Stay, post: waitPost));
        Spot guardPost = new(Hamlet.Gate, new(0, 0, -3));
        Assert.Null(companions.Join(bodyguard, 1.0, CompanionOrder.Guard, post: guardPost));

        CompanionMind followerMind = new(companions, attackAction: "slash", attackReach: 2.5f);
        CompanionMind waiterMind = new(companions, attackAction: "slash", attackReach: 2.5f);
        CompanionMind guardMind = new(companions, attackAction: "slash", attackReach: 2.5f);
        if (game.Roster.TryGet(follower, out Actor? fActor)) fActor.Add<IMind>(followerMind);
        if (game.Roster.TryGet(waiter, out Actor? wActor)) wActor.Add<IMind>(waiterMind);
        if (game.Roster.TryGet(bodyguard, out Actor? gActor)) gActor.Add<IMind>(guardMind);

        // Place bodyguard near guardPost so Minds senses both yielded and active raiders.
        game.Roster.Send(bodyguard, Whereabouts.At(guardPost));
        game.Roster.Step(2.0);
        game.Minds.Step(0.05f);

        // Guard skips yieldedRaider (even though closer!) and picks active raider.
        Seen[] visibleFoes =
        [
            new(yieldedRaider, new(1, 0, -1.5f), Clear: true, Attitude.Hostile, Fate.Alive),
            new(raider, new(2, 0, -2), Clear: true, Attitude.Hostile, Fate.Alive),
        ];
        CompanionDirective guardDir = companions.Evaluate(bodyguard, guardPost, visibleFoes);
        Assert.Equal(CompanionIntent.EngageThreat, guardDir.Intent);
        Assert.Equal(raider, guardDir.TargetActor);
        Assert.False(guardDir.LeaderDown);
        Assert.Equal("slash", game.Wishes[bodyguard].Do);
        Assert.Equal(raider, game.Wishes[bodyguard].At);

        // Waiter stays at waitPost and holds position.
        CompanionDirective waitDir = companions.Evaluate(waiter, waitPost, visibleFoes);
        Assert.Equal(CompanionIntent.HoldPosition, waitDir.Intent);
        Assert.Equal(default, game.Wishes[waiter]);

        // Follower also engages the active raider threatening the leader when it sees them, and follows when clear.
        Assert.Equal(Way.After, game.Wishes[follower].Way);
        Assert.Equal(raider, game.Wishes[follower].At);

        // Once the active raider is defeated (only yielded raider remains), follower returns to following the leader!
        Assert.True(game.Harm.Hurt(raider, Blow.Everything("sword")).Died);
        game.Roster.Step(2.5);
        game.Minds.Step(0.05f);
        CompanionDirective followDir = companions.Evaluate(follower, new(Hamlet.Gate, new(5, 0, 0)), []);
        Assert.Equal(CompanionIntent.FollowLeader, followDir.Intent);
        Assert.Equal(Way.To, game.Wishes[follower].Way);

        // When leader goes down, LeaderDown is exposed for morale/Courage integration!
        game.Ledger.Protect(leader, true);
        Assert.True(game.Harm.Hurt(leader, Blow.Everything("ambush")).WentDown);
        CompanionDirective afterLeaderDown = companions.Evaluate(follower, new(Hamlet.Gate, new(5, 0, 0)), []);
        Assert.True(afterLeaderDown.LeaderDown);

        // Guarding another companion falls back to leader cleanly if that guarded companion departs.
        Assert.True(companions.OrderGuard(bodyguard, 3.0, actor: follower));
        Assert.True(companions.TryGetStatus(bodyguard, out CompanionStatus beforeDepart));
        Assert.Equal(follower, beforeDepart.GuardActor);
        Assert.True(companions.Dismiss(follower, 4.0));
        Assert.True(companions.TryGetStatus(bodyguard, out CompanionStatus afterDepart));
        Assert.Equal(leader, afterDepart.GuardActor);
        Assert.Equal(leader, game.Ledger.WhereaboutsOf(bodyguard)?.With);
    }

    [Fact]
    public void Voluntary_departure_and_friendly_fire_betrayal_persist_across_save()
    {
        Hamlet game = new();
        ActorId leader = Put(game, "captain", new(0, 0, 0), "party");
        ActorId sellsword = Put(game, "guard", new(2, 0, 0), "guild");
        ActorId scout = Put(game, "guard", new(3, 0, 0), "scouts");

        bool wagesUnpaid = false;
        TestCompanionRules rules = new()
        {
            OnDepartureReason = (who, _) => who == scout && wagesUnpaid ? "two days without pay" : null,
            OnDepartureWhereabouts = (_, kind, spot) => kind == CompanionDepartureKind.Voluntary ? null : (spot is Spot s ? Whereabouts.At(s) : null),
        };

        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, rules);
        Assert.Null(companions.Join(sellsword, 1.0));
        Assert.Null(companions.Join(scout, 1.0));

        // 1st and 2nd friendly fire hits warn; companion stays in service.
        Assert.Equal(FriendlyFireReaction.Warn, companions.NoteFriendlyFire(sellsword, 2.0, 2.0));
        Assert.Equal(FriendlyFireReaction.Warn, companions.NoteFriendlyFire(sellsword, 3.0, 3.0));
        Assert.True(companions.Contains(sellsword));
        Assert.True(companions.TryGetStatus(sellsword, out CompanionStatus status));
        Assert.Equal(2, status.FriendlyFireHits);
        Assert.Equal(5.0, status.FriendlyFireDamage);

        // 3rd hit triggers TurnHostile: leaves party, reverts side, holds Hostile grudge in Ledger.
        Assert.Equal(FriendlyFireReaction.TurnHostile, companions.NoteFriendlyFire(sellsword, 4.0, 4.0, "struck thrice"));
        Assert.False(companions.Contains(sellsword));
        Assert.Equal(Attitude.Hostile, game.Sides.Of(sellsword, leader));
        Assert.Equal(Attitude.Hostile, game.Ledger.Holds(sellsword, leader));
        Assert.Equal(WhereKind.At, game.Ledger.WhereaboutsOf(sellsword)?.Kind);

        // Unpaid wages cause scout to leave voluntarily on Step and head home (null whereabouts).
        wagesUnpaid = true;
        companions.Step(10.0, 0.05f);
        Assert.False(companions.Contains(scout));
        Assert.Contains(rules.Departures, d => d.Who == scout && d.Kind == CompanionDepartureKind.Voluntary && d.Reason == "two days without pay");
        Assert.Null(game.Ledger.WhereaboutsOf(scout));

        // Save and reload Ledger: betrayed sellsword stays hostile after reload (Dagger #11101).
        LedgerState<Kept, string> savedLedger = game.Ledger.Read();
        Hamlet reloaded = new(savedLedger, now: 10.0);
        reloaded.Roster.Step(10.0);
        Assert.Equal(Attitude.Hostile, reloaded.Ledger.Holds(sellsword, leader));
        Assert.Equal(Attitude.Hostile, reloaded.Sides.Of(sellsword, leader));
    }

    [Fact]
    public void Pack_exchange_uses_Contents_and_Deal_respecting_capacity_kept_and_histories()
    {
        Cottage game = new();
        ActorId leader = game.Player;
        ActorId porter = game.Put("keeper", new(1, 0, 0));
        game.Names[leader] = "player";
        game.Names[porter] = "porter";

        // Give leader and porter packs with tight weight limits so capacity & full-pack swap are tested.
        Larder.Pack leaderPack = game.Larder.PackFor(leader, carries: 8);
        Larder.Pack porterPack = game.Larder.PackFor(porter, carries: 6);

        // Leader carries 3 apples (weight 3) + 1 hammer (weight 4) = 7/8. Porter carries 2 torches (weight 2) = 2/6.
        game.Larder.Put(leaderPack, Larder.Apple, 3);
        game.Larder.Put(leaderPack, Larder.Hammer, 1);
        game.Larder.Put(porterPack, Larder.Torch, 2);

        // Follow the hammer in Histories to prove companion handover records History via Contents/Deal!
        Lot hammerLot = game.Larder.Lot(leaderPack, "hammer");
        Assert.True(game.Contents.Follow("relic-hammer", hammerLot, new Cause("found")));

        Companions companions = new(leader, game.Village.Ledger, game.Village.Roster, game.Village.Sides, contents: game.Contents);
        Assert.Null(companions.Join(porter, 1.0));

        // Give the followed hammer (weight 4) to porter (2 + 4 = 6/6) with a Cause.
        CompanionExchangeResult gaveHammer = companions.GiveItem(porter, new Portion(hammerLot, 1), new Cause("entrusted", leader));
        Assert.True(gaveHammer.Succeeded);
        Assert.Equal(0ul, CountOf(game.Larder.Containers.Read(leaderPack), Larder.Hammer.Id));
        Assert.Equal(1ul, CountOf(game.Larder.Containers.Read(porterPack), Larder.Hammer.Id));

        History history = game.Larder.Histories.Of("relic-hammer")!;
        Assert.Contains(history.Lines, line => line.What == "entrusted");

        // Capacity refusal: porter is now at 6/6 weight, so giving apples fails atomically with ContainerStop.Limit.
        CompanionExchangeResult tooHeavy = companions.GiveItem(porter, Larder.Apple.Id, 2);
        Assert.False(tooHeavy.Succeeded);
        Assert.Equal(ContainerStop.Limit, tooHeavy.Refused?.Stop);
        Assert.Equal(3ul, CountOf(game.Larder.Containers.Read(leaderPack), Larder.Apple.Id));

        // Kept refusal: mark torch as needed on Larder -> Container.LetsGo returns false -> ContainerStop.Kept.
        game.Larder.Needed.Add("torch");
        CompanionExchangeResult keptRefused = companions.TakeItem(porter, Larder.Torch.Id, 1);
        Assert.False(keptRefused.Succeeded);
        Assert.Equal(ContainerStop.Kept, keptRefused.Refused?.Stop);
        game.Larder.Needed.Remove("torch");

        // Simultaneous atomic swap between two full/near-full packs using Exchange(companion, Deal):
        // leader gives 3 apples (weight 3), porter gives back the hammer (weight 4) and 2 torches (weight 2) in one atomic Deal!
        Lot porterHammer = game.Larder.Lot(porterPack, "hammer");
        Deal swap = new(
            new Goes(leader, porter, Larder.Apple.Id, 3),
            new Goes(porter, leader, new Portion(porterHammer, 1)),
            new Goes(porter, leader, Larder.Torch.Id, 2))
        {
            Cause = new Cause("repacked", leader),
        };
        CompanionExchangeResult swapped = companions.Exchange(porter, swap);
        Assert.True(swapped.Succeeded);
        Assert.Equal(1ul, CountOf(game.Larder.Containers.Read(leaderPack), Larder.Hammer.Id));
        Assert.Equal(2ul, CountOf(game.Larder.Containers.Read(leaderPack), Larder.Torch.Id));
        Assert.Equal(3ul, CountOf(game.Larder.Containers.Read(porterPack), Larder.Apple.Id));

        // Non-companion exchange is refused cleanly.
        Assert.True(companions.Dismiss(porter, 5.0));
        CompanionExchangeResult afterDismiss = companions.TakeItem(porter, Larder.Apple.Id, 1);
        Assert.False(afterDismiss.Succeeded);
    }

    [Fact]
    public void Crossings_hold_back_restricted_companions_rejoin_on_exit_and_keep_failed_crossings_coherent()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Game.Game.OnCatchUp = (_, _) => { };
        Spot outside = new(Parish.Land, new(5, 0, 5));
        Spot doorSpot = new(Parish.Land, new(8, 0, 5));
        Spot cellarSpot = new(Parish.Cellar, new(2, 0, 2));
        game.Begin(outside);

        ActorId knight = game.Game.Put("guard", new(Parish.Land, new(6, 0, 5)));
        ActorId roadGuard = game.Game.Put("guard", new(Parish.Land, new(4, 0, 5)));
        ActorId waiter = game.Game.Put("guard", new(Parish.Land, new(3, 0, 5)));
        game.Game.Step();

        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);
        TestCompanionRules rules = new()
        {
            // Road guards refuse to enter the cellar/dungeon; knights come inside.
            OnMayCross = (who, trip) => !(who == roadGuard && trip.Place == Parish.Cellar),
        };
        Companions companions = new(game.Player, game.Game.Game.Ledger, game.Roster, game.Game.Game.Sides, rules, locations);
        game.Along = companions.FilterCrossingParty;
        game.OnMoved = companions.OnCrossingMoved;

        Assert.Null(companions.Join(knight, 1.0, CompanionOrder.Follow));
        Assert.Null(companions.Join(roadGuard, 1.0, CompanionOrder.Follow));
        Spot stayAt = game.Roster.Where(waiter)!.Value;
        Assert.Null(companions.Join(waiter, 1.0, CompanionOrder.Stay, post: stayAt));
        game.Game.Step();

        // 1. FAILED CROSSING (NoRoom) with roadGuard holdback policy: NOBODY moves and roadGuard is NOT marked HeldBack!
        Func<Traveller, Spot, IReadOnlyList<Arrival>, Spot?> normalRoom = game.Finds;
        game.Finds = (_, _, _) => null;
        Trip? failedTrip = null;
        failedTrip = new("door", cellarSpot) { Through = doorSpot, Then = end => { if (!end.Arrived) companions.OnCrossingFailed(failedTrip!); } };
        Assert.Null(game.Crossings.Ask(failedTrip));
        game.Update();

        Assert.Equal(game.Innermost(outside).Place, game.Roster.Where(game.Player)?.Place);
        Assert.Equal(WhereKind.Company, game.Game.Game.Ledger.WhereaboutsOf(roadGuard)?.Kind);
        Assert.Equal(WhereKind.Company, game.Game.Game.Ledger.WhereaboutsOf(knight)?.Kind);
        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus afterFail));
        Assert.False(afterFail.HeldBack);
        Assert.Null(afterFail.HeldBackAt);

        // Also test Refused after readiness!
        game.Finds = normalRoom;
        bool refuseSecondCheck = false;
        game.Refusing = _ => refuseSecondCheck ? "barred" : null;
        Trip refusedTrip = new("door", cellarSpot) { Through = doorSpot };
        Assert.Null(game.Crossings.Ask(refusedTrip));
        refuseSecondCheck = true;
        game.Update();
        game.Refusing = _ => null;
        Assert.Equal(game.Innermost(outside).Place, game.Roster.Where(game.Player)?.Place);
        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus afterRefused));
        Assert.False(afterRefused.HeldBack);
        Assert.Equal(WhereKind.Company, game.Game.Game.Ledger.WhereaboutsOf(roadGuard)?.Kind);

        // 2. SUCCESSFUL CROSSING into cellar: knight crosses, roadGuard is cleanly held back at doorSpot, waiter stays at stayAt.
        Trip enterCellar = new("door", cellarSpot) { Through = doorSpot };
        Assert.Null(game.Crossings.Ask(enterCellar));
        game.Update(2);

        Assert.Equal(Parish.Cellar, game.Roster.Where(game.Player)?.Place);
        Assert.Equal(Parish.Cellar, game.Roster.Where(knight)?.Place);
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(knight));

        // Road guard stays active in service, held back at doorSpot!
        Assert.True(companions.Contains(roadGuard));
        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus heldStatus));
        Assert.True(heldStatus.HeldBack);
        Assert.Equal(game.Innermost(doorSpot), heldStatus.HeldBackAt);
        Assert.Equal(WhereKind.At, game.Game.Game.Ledger.WhereaboutsOf(roadGuard)?.Kind);

        // Waiter remains at stayAt (not held back, just Stay).
        Assert.True(companions.TryGetStatus(waiter, out CompanionStatus stayStatus));
        Assert.False(stayStatus.HeldBack);
        Assert.Equal(CompanionOrder.Stay, stayStatus.Order);
        Assert.Equal(game.Innermost(stayAt), game.Game.Game.Ledger.WhereaboutsOf(waiter)?.Spot);

        // 3. EXIT CELLAR back outside: roadGuard automatically rejoins in company; waiter stays at stayAt!
        Trip exitCellar = new("door", doorSpot);
        Assert.Null(game.Crossings.Ask(exitCellar));
        game.Update(2);

        Assert.Equal(game.Innermost(doorSpot).Place, game.Roster.Where(game.Player)?.Place);
        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus rejoinedStatus));
        Assert.False(rejoinedStatus.HeldBack);
        Assert.Null(rejoinedStatus.HeldBackAt);
        Assert.Equal(WhereKind.Company, game.Game.Game.Ledger.WhereaboutsOf(roadGuard)?.Kind);
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(roadGuard));
        Assert.Contains(rules.Events, e => e.StartsWith($"rejoined:{roadGuard.Value}:", StringComparison.Ordinal));

        // Waiter was NOT yanked into company — still waiting at stayAt!
        Assert.Equal(CompanionOrder.Stay, companions.OrderOf(waiter));
        Assert.Equal(WhereKind.At, game.Game.Game.Ledger.WhereaboutsOf(waiter)?.Kind);
    }

    [Fact]
    public void Safe_regrouping_places_companion_on_clear_floor_and_never_teleports_through_walls_or_into_blocked_space() => Bed.Run(
    [
        // Open floor from (-40,-1,-40) to (40,0,40), plus a tiny sealed booth around (25, 0, 0) with walls all around it.
        new Solid(new(-40, -1, -40), new(40, 0, 40)),
        new Solid(new(24.2f, 0, -0.8f), new(24.5f, 3, 0.8f)),
        new Solid(new(25.5f, 0, -0.8f), new(25.8f, 3, 0.8f)),
        new Solid(new(24.2f, 0, -0.8f), new(25.8f, 3, -0.5f)),
        new Solid(new(24.2f, 0, 0.5f), new(25.8f, 3, 0.8f)),
    ], bed =>
    {
        Atlas atlas = new();
        atlas.Outermost("field");
        Hamlet game = new() { Atlas = atlas };
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        ClearSpots spots = new(atlas, game.Roster, ground);
        Locations locations = new(atlas, game.Ledger, game.Roster);

        ActorId leader = Put(game, "captain", new(0, 0, 0), "party", place: "field");
        ActorId companion = Put(game, "guard", new(-25, 0, 0), "watch", place: "field");

        TestCompanionRules rules = new();
        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, rules, locations, spots,
            tuning: new CompanionTuning { RegroupDistance = 15f, StuckDistance = 4f, StuckSeconds = 2f, RegroupRetrySeconds = 1f });
        Assert.Null(companions.Join(companion, 1.0));
        game.Roster.Step(1.0);

        // 1. Companion is 25m away (> RegroupDistance 15m) on open floor -> Step regroups to clear floor near leader!
        companions.Step(2.0, 0.05f);
        Spot regrouped = game.Roster.Where(companion)!.Value;
        float distAfter = Vector3.Distance(regrouped.Feet, Vector3.Zero);
        Assert.InRange(distAfter, 0.5f, 4.5f);
        Assert.InRange(MathF.Abs(regrouped.Feet.Y), 0f, 0.05f);
        Assert.Contains(rules.Events, e => e == $"regrouped:{companion.Value}:field");

        // 2. Move leader on foot inside the tiny sealed booth (25, 0, 0) where NO clear unwalled spot exists for a second body.
        game.Roster.Walk(leader, new(25, 0, 0), 0);
        game.Roster.Step(4.0);
        Spot companionBefore = game.Roster.Where(companion)!.Value;

        // TryRegroup (same-ground, allowLeaderSpotFallback: false) MUST refuse to teleport through walls or into solid space!
        Assert.False(companions.TryRegroup(companion, now: 5.0));
        Assert.Equal(companionBefore, game.Roster.Where(companion)!.Value);

        // Stepping past RegroupRetrySeconds also stays safe and never puts companion behind walls or inside booth walls.
        companions.Step(7.0, 0.05f);
        Assert.Equal(companionBefore, game.Roster.Where(companion)!.Value);

        // 3. Move leader on foot back to open floor, test AcceptsRegroupSpot veto (e.g. unreachable nav grid) -> refuses cleanly.
        game.Roster.Walk(leader, new(-20, 0, 0), 0);
        game.Roster.Step(8.0);
        rules.OnAcceptsRegroup = (_, _, _) => false;
        Assert.False(companions.TryRegroup(companion, now: 9.0));
        Assert.Equal(companionBefore, game.Roster.Where(companion)!.Value);

        // Allow again -> regroups cleanly!
        rules.OnAcceptsRegroup = null;
        Assert.True(companions.TryRegroup(companion, now: 10.5));
        Assert.InRange(Vector3.Distance(game.Roster.Where(companion)!.Value.Feet, new(-20, 0, 0)), 0.5f, 4.5f);

        // 4. Stuck detection: move leader on foot 8m away (> StuckDistance 4m, < RegroupDistance 15m), companion doesn't move for StuckSeconds (2s).
        game.Roster.Walk(leader, new(-12, 0, 0), 0);
        game.Roster.Step(12.0);
        companions.Step(12.5, 0.5f);
        companions.Step(13.5, 1.0f);
        Assert.True(Vector3.Distance(game.Roster.Where(companion)!.Value.Feet, new(-12, 0, 0)) > 4f);
        companions.Step(14.5, 1.0f); // total stuck elapsed >= 2s -> triggers safe regroup!
        Assert.InRange(Vector3.Distance(game.Roster.Where(companion)!.Value.Feet, new(-12, 0, 0)), 0.5f, 4.5f);
    });

    [Fact]
    public void Mortal_companions_die_and_leave_service_while_protected_companions_go_down_and_recover()
    {
        Hamlet game = new();
        ActorId leader = Put(game, "captain", new(0, 0, 0), "party");
        ActorId hireling = Put(game, "guard", new(2, 0, 0), "watch");
        ActorId ally = Put(game, "guard", new(3, 0, 0), "watch");

        TestCompanionRules rules = new()
        {
            OnMortality = who => who == ally ? CompanionMortality.Protected : CompanionMortality.Mortal,
        };
        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, rules);

        Assert.Null(companions.Join(hireling, 1.0));
        Assert.Null(companions.Join(ally, 1.0));
        Assert.False(companions.IsProtected(hireling));
        Assert.True(companions.IsProtected(ally));

        // Lethal blow to mortal hireling kills them, keeps them dead in Ledger, and removes them from active service.
        HarmDone mortalDone = game.Harm.Hurt(hireling, Blow.Everything("blade"));
        Assert.True(mortalDone.Died);
        companions.OnFateChanged(new FateChange(hireling, Fate.Alive, Fate.Dead, "blade", null, false));
        Assert.False(companions.Contains(hireling));
        Assert.Equal(Fate.Dead, game.Ledger.FateOf(hireling));
        Assert.Contains(rules.Departures, d => d.Who == hireling && d.Kind == CompanionDepartureKind.Died);

        // Lethal blow to protected companion downs them instead of killing them; they stay in service as incapacitated.
        HarmDone protectedDone = game.Harm.Hurt(ally, Blow.Everything("blade"));
        Assert.True(protectedDone.WentDown);
        companions.OnFateChanged(new FateChange(ally, Fate.Alive, Fate.Down, "blade", null, false));
        Assert.True(companions.Contains(ally));
        Assert.Equal(Fate.Down, game.Ledger.FateOf(ally));
        Assert.True(companions.TryGetStatus(ally, out CompanionStatus downStatus));
        Assert.True(downStatus.IsIncapacitated);
        Assert.False(downStatus.AccompaniesLeader);

        // Healing revives the protected companion and restores active status.
        HarmDone healed = game.Harm.Heal(ally, 5.0, "bandage");
        Assert.True(healed.GotUp);
        companions.OnFateChanged(new FateChange(ally, Fate.Down, Fate.Alive, "bandage", leader, false));
        Assert.True(companions.TryGetStatus(ally, out CompanionStatus upStatus));
        Assert.False(upStatus.IsIncapacitated);
        Assert.True(upStatus.AccompaniesLeader);
    }

    [Fact]
    public void Companion_assisted_defeat_extraction_feeds_DefeatRecovery_and_falls_back_when_none_capable()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        Spot wilds = new(Parish.Land, new(40, 0, 40));
        Spot camp = new(Parish.Land, new(5, 0, 5));
        game.Begin(wilds);

        // Protect leader so lethal harm downs them instead of killing them.
        game.Game.Game.Ledger.Protect(game.Player, true);
        ActorId rescuer = game.Game.Put("guard", new(Parish.Land, new(41, 0, 40)));
        game.Game.Step();

        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);
        Clock clock = new(new TestTimeRules(), [], now: 100.0);
        bool recoveredCalled = false;
        TestDefeatRules defeatRules = new()
        {
            OnRecoveredAction = (_, _, _) =>
            {
                recoveredCalled = true;
                game.Game.Game.Harm.Heal(game.Player, 10.0, "extracted");
            },
        };
        DefeatRecovery recovery = new(clock, game.Crossings, defeatRules);

        TestCompanionRules rules = new()
        {
            OnPlanExtraction = (_, who, _, _) => new DefeatPlan("extracted by companion", Duration: 120.0, Destination: camp),
        };
        Companions companions = new(game.Player, game.Game.Game.Ledger, game.Roster, game.Game.Game.Sides, rules, locations);
        game.Along = companions.FilterCrossingParty;
        game.OnMoved = companions.OnCrossingMoved;

        Assert.Null(companions.Join(rescuer, 100.0, CompanionOrder.Follow));
        game.Game.Step();

        // Leader falls in the wilds; surviving rescuer initiates companion-assisted extraction via DefeatRecovery!
        Assert.True(game.Game.Game.Harm.Hurt(game.Player, Blow.Everything("wolf")).WentDown);
        Assert.True(companions.BeginExtraction(recovery, clock.Now, out CompanionExtraction extraction));
        Assert.Equal(rescuer, extraction.Rescuer);
        Assert.Equal(DefeatPhase.Advancing, recovery.Phase);

        // Advance DefeatRecovery through clock + Crossings relocation.
        DefeatStep step1 = recovery.Step();
        Assert.Equal(220.0, clock.Now);
        Assert.Equal(DefeatPhase.Relocating, step1.Phase);

        game.Update(2);
        DefeatStep step2 = recovery.Step();
        Assert.True(step2.Completed);
        Assert.True(recoveredCalled);
        Assert.Equal(Fate.Alive, game.Game.Game.Ledger.FateOf(game.Player));
        Assert.InRange(Vector3.Distance(game.InLand(game.Player), camp.Feet), 0f, 1f);
        // Rescuer accompanied the leader to the safe camp!
        Assert.InRange(Vector3.Distance(game.InLand(rescuer), camp.Feet), 0f, 3f);

        // If the mortal rescuer dies, TryPlanExtraction returns false so the game falls back to solo defeat!
        Assert.True(game.Game.Game.Harm.Hurt(rescuer, Blow.Everything("ambush")).Died);
        companions.Step(clock.Now, 0.05f);
        Assert.False(companions.TryPlanExtraction(clock.Now, out _));
    }

    [Fact]
    public void Steady_state_stepping_and_evaluation_allocate_zero_bytes()
    {
        Memory.None(() =>
        {
            Hamlet game = new();
            Atlas atlas = new();
            atlas.Outermost(Hamlet.Gate);
            ActorId leader = Put(game, "captain", new(0, 0, 0), "party");
            ActorId c1 = Put(game, "guard", new(1, 0, 1), "watch");
            ActorId c2 = Put(game, "guard", new(-1, 0, 1), "watch");
            ActorId c3 = Put(game, "guard", new(0, 0, 2), "watch");
            ActorId foe = Put(game, "guard", new(5, 0, 0), "wild");

            Locations locations = new(atlas, game.Ledger, game.Roster);
            Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, locations: locations, yields: game.Yields);
            companions.Join(c1, 1.0, CompanionOrder.Follow);
            companions.Join(c2, 1.0, CompanionOrder.Stay, post: new Spot(Hamlet.Gate, new(-1, 0, 1)));
            companions.Join(c3, 1.0, CompanionOrder.Guard, guardActor: leader);
            game.Roster.Step(1.0);

            Spot c1Spot = new(Hamlet.Gate, new(1, 0, 1));
            Spot c2Spot = new(Hamlet.Gate, new(-1, 0, 1));
            Spot c3Spot = new(Hamlet.Gate, new(0, 0, 2));
            Seen[] seen = [new(foe, new(5, 0, 0), Clear: true, Attitude.Hostile, Fate.Alive)];
            Span<ActorId> buffer = stackalloc ActorId[4];

            // Warm up JIT & caches.
            for (int i = 0; i < 10; i++)
            {
                companions.Step(2.0 + i * 0.05, 0.05f);
                companions.Evaluate(c1, c1Spot, seen);
                companions.Evaluate(c2, c2Spot, seen);
                companions.Evaluate(c3, c3Spot, seen);
                companions.TryGetStatus(c1, out _);
                companions.CopyActive(buffer);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                double now = 10.0 + i * 0.05;
                companions.Step(now, 0.05f);
                companions.Evaluate(c1, c1Spot, seen);
                companions.Evaluate(c2, c2Spot, seen);
                companions.Evaluate(c3, c3Spot, seen);
                companions.TryGetStatus(c1, out _);
                companions.CopyActive(buffer);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    }

    [Fact]
    public void Save_and_reload_round_trips_orders_holdbacks_friendly_fire_and_mortality()
    {
        Hamlet game = new();
        ActorId leader = Put(game, "captain", new(0, 0, 0), "party");
        ActorId a = Put(game, "guard", new(1, 0, 0), "watch");
        ActorId b = Put(game, "guard", new(2, 0, 0), "guild");
        ActorId c = Put(game, "guard", new(3, 0, 0), "watch");

        TestCompanionRules rules = new()
        {
            OnMortality = who => who == b ? CompanionMortality.Protected : CompanionMortality.Mortal,
        };
        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, rules);
        Assert.Null(companions.Join(a, 10.0, CompanionOrder.Follow));
        Spot waitSpot = new(Hamlet.Gate, new(2, 0, 4), 1.0f);
        Assert.Null(companions.Join(b, 12.0, CompanionOrder.Stay, post: waitSpot));
        Spot guardSpot = new(Hamlet.Gate, new(6, 0, 1), 0.5f);
        Assert.Null(companions.Join(c, 15.0, CompanionOrder.Guard, post: guardSpot));
        companions.NoteFriendlyFire(a, 4.5, 20.0);

        CompanionsState saved = StateSnapshot.RoundTrip(companions.Read(), SavedJson.Default.CompanionsState);
        LedgerState<Kept, string> savedLedger = game.Ledger.Read();

        Hamlet reloaded = new(savedLedger, now: 20.0);
        reloaded.Roster.Step(20.0);
        Companions restored = new(leader, reloaded.Ledger, reloaded.Roster, reloaded.Sides, rules);
        restored.Restore(saved);

        Assert.Equal(3, restored.Count);
        Assert.True(restored.TryGetStatus(a, out CompanionStatus aStatus));
        Assert.Equal(CompanionOrder.Follow, aStatus.Order);
        Assert.Equal(CompanionMortality.Mortal, aStatus.Mortality);
        Assert.Equal(1, aStatus.FriendlyFireHits);
        Assert.Equal(4.5, aStatus.FriendlyFireDamage);

        Assert.True(restored.TryGetStatus(b, out CompanionStatus bStatus));
        Assert.Equal(CompanionOrder.Stay, bStatus.Order);
        Assert.Equal(CompanionMortality.Protected, bStatus.Mortality);
        Assert.Equal(waitSpot, bStatus.WaitSpot);

        Assert.True(restored.TryGetStatus(c, out CompanionStatus cStatus));
        Assert.Equal(CompanionOrder.Guard, cStatus.Order);
        Assert.Equal(guardSpot, cStatus.GuardSpot);

        Assert.Equal(
            StateSnapshot.Write(saved, SavedJson.Default.CompanionsState),
            StateSnapshot.Write(restored.Read(), SavedJson.Default.CompanionsState));
    }

    [Fact]
    public void Friendly_fire_peaceful_departure_inspector_and_crossing_fallback_work_cleanly()
    {
        Hamlet game = new();
        Atlas atlas = new();
        atlas.Outermost(Hamlet.Gate);
        Locations locations = new(atlas, game.Ledger, game.Roster);

        ActorId leader = Put(game, "captain", new(0, 0, 0), "party");
        ActorId pacific = Put(game, "guard", new(2, 0, 0), "watch");
        ActorId loyal = Put(game, "guard", new(3, 0, 0), "watch");
        game.Names[leader] = "Captain";
        game.Names[pacific] = "Mira";
        game.Names[loyal] = "Toby";

        TestCompanionRules rules = new()
        {
            OnFriendlyFireRule = (who, hits, _, _, _) =>
                who == pacific ? FriendlyFireReaction.Leave : FriendlyFireReaction.Tolerate,
        };
        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, rules, locations);
        Assert.Null(companions.Join(pacific, 1.0));
        Assert.Null(companions.Join(loyal, 1.0));

        // Peaceful departure on friendly fire leaves without Hostile grudge!
        Assert.Equal(FriendlyFireReaction.Leave, companions.NoteFriendlyFire(pacific, 3.0, 2.0, "careless swing"));
        Assert.False(companions.Contains(pacific));
        Assert.Null(game.Ledger.Holds(pacific, leader));
        Assert.Contains(rules.Departures, d => d.Who == pacific && d.Kind == CompanionDepartureKind.LeftOverHarm);

        // Tolerate keeps companion in service and records hit count for Inspector.
        Assert.Equal(FriendlyFireReaction.Tolerate, companions.NoteFriendlyFire(loyal, 1.5, 3.0));
        Assert.True(companions.Contains(loyal));

        // Inspector explanation via IExplains.
        RustyWorlds.Developing.Inspector inspector = new(game.Roster, game.Ledger, id => game.Names[id], t => $"{t:0}s", () => leader, companions);
        RustyWorlds.Developing.Inspected inspected = inspector.Of(loyal);
        Assert.Contains(inspected.Lines, l => l.Line.Contains("companion of Captain", StringComparison.Ordinal));
        Assert.Contains(inspected.Lines, l => l.Line.Contains("struck by leader 1 time(s)", StringComparison.Ordinal));

        // Explicit crossing fallback regroups onto leader's validated spot even without ClearSpots.
        game.Roster.Walk(leader, new(25, 0, 0), 0);
        game.Roster.Step(4.0);
        Assert.False(companions.TryRegroup(loyal, 5.0, allowLeaderSpotFallback: false));
        Assert.True(companions.TryRegroup(loyal, 6.5, allowLeaderSpotFallback: true));
        Assert.Equal(game.Roster.Where(leader), game.Roster.Where(loyal));
    }

    [Fact]
    public void Downed_protected_companion_is_held_back_on_crossing_and_rejoins_when_healed_on_shared_ground()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Game.Game.OnCatchUp = (_, _) => { };
        Spot outside = new(Parish.Land, new(5, 0, 5));
        Spot doorSpot = new(Parish.Land, new(8, 0, 5));
        Spot cellarSpot = new(Parish.Cellar, new(2, 0, 2));
        game.Begin(outside);

        ActorId ally = game.Game.Put("guard", new(Parish.Land, new(6, 0, 5)));
        game.Game.Step();

        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);
        TestCompanionRules rules = new() { OnMortality = _ => CompanionMortality.Protected };
        Companions companions = new(game.Player, game.Game.Game.Ledger, game.Roster, game.Game.Game.Sides, rules, locations);
        game.Along = companions.FilterCrossingParty;
        game.OnMoved = companions.OnCrossingMoved;

        Assert.Null(companions.Join(ally, 1.0, CompanionOrder.Follow));
        game.Game.Step();

        // Down the protected companion before crossing into the cellar.
        Assert.True(game.Game.Game.Harm.Hurt(ally, Blow.Everything("wolf")).WentDown);
        companions.OnFateChanged(new FateChange(ally, Fate.Alive, Fate.Down, "wolf", null, false));

        // Leader enters cellar: downed companion does not cross into cellar, stays held back outside!
        Assert.Null(game.Crossings.Ask(new Trip("door", cellarSpot) { Through = doorSpot }));
        game.Update(2);
        Assert.Equal(Parish.Cellar, game.Roster.Where(game.Player)?.Place);
        Assert.True(companions.TryGetStatus(ally, out CompanionStatus downHeld));
        Assert.True(downHeld.HeldBack);
        Assert.True(downHeld.IsIncapacitated);

        // Leader returns outside while companion is still down -> stays held back until healed.
        Assert.Null(game.Crossings.Ask(new Trip("door", doorSpot)));
        game.Update(2);
        Assert.True(companions.TryGetStatus(ally, out CompanionStatus stillDown));
        Assert.True(stillDown.HeldBack);

        // Heal companion back to Alive -> OnFateChanged rejoins automatically on shared ground!
        Assert.True(game.Game.Game.Harm.Heal(ally, 10.0, "bandage").GotUp);
        companions.OnFateChanged(new FateChange(ally, Fate.Down, Fate.Alive, "bandage", game.Player, false));
        Assert.True(companions.TryGetStatus(ally, out CompanionStatus recovered));
        Assert.False(recovered.HeldBack);
        Assert.Equal(WhereKind.Company, game.Game.Game.Ledger.WhereaboutsOf(ally)?.Kind);
    }

    [Fact]
    public void Automatic_and_manual_regroup_refuse_to_teleport_through_sealed_wall_even_when_room_fits_two_bodies() => Bed.Run(
    [
        // Open floor from (-40,-1,-40) to (40,0,40), plus a LARGE 6m x 6m sealed room around (25, 0, 0) that easily fits two bodies.
        new Solid(new(-40, -1, -40), new(40, 0, 40)),
        new Solid(new(22f, 0, -3.2f), new(22.3f, 3, 3.2f)),
        new Solid(new(27.7f, 0, -3.2f), new(28f, 3, 3.2f)),
        new Solid(new(22f, 0, -3.2f), new(28f, 3, -2.9f)),
        new Solid(new(22f, 0, 2.9f), new(28f, 3, 3.2f)),
    ], bed =>
    {
        Atlas atlas = new();
        atlas.Outermost("field");
        Hamlet game = new() { Atlas = atlas };
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        ClearSpots spots = new(atlas, game.Roster, ground);
        Locations locations = new(atlas, game.Ledger, game.Roster);

        // Leader stands inside the large sealed room; companion stands outside well beyond RegroupDistance (15m).
        ActorId leader = Put(game, "captain", new(25, 0, 0), "party", place: "field");
        ActorId companion = Put(game, "guard", new(-5, 0, 0), "watch", place: "field");
        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, locations: locations, clearSpots: spots,
            tuning: new CompanionTuning { RegroupDistance = 15f, RegroupRetrySeconds = 1f });
        Assert.Null(companions.Join(companion, 1.0));
        game.Roster.Step(1.0);

        // Prove the room genuinely has a clear landing spot beside the leader (it easily fits two bodies).
        Spot leaderSpot = game.Roster.Where(leader)!.Value;
        Assert.NotNull(spots.Near(companion, leaderSpot, Hamlet.Person));

        Spot outsideBefore = game.Roster.Where(companion)!.Value;

        // Neither automatic Step nor manual TryRegroup may teleport the follower through the sealed wall!
        companions.Step(2.0, 0.05f);
        Assert.Equal(outsideBefore, game.Roster.Where(companion)!.Value);

        Assert.False(companions.TryRegroup(companion, now: 4.0));
        Assert.Equal(outsideBefore, game.Roster.Where(companion)!.Value);
    });

    [Fact]
    public void Regroup_succeeds_around_wall_when_published_nav_grid_routes_through_open_doorway() => Bed.Run(
    [
        // Open floor plus a 6m x 6m room around (25, 0, 0) WITH a 2m-wide doorway on the +Z wall (x = 24..26).
        new Solid(new(-40, -1, -40), new(40, 0, 40)),
        new Solid(new(22f, 0, -3.2f), new(22.3f, 3, 3.2f)),
        new Solid(new(27.7f, 0, -3.2f), new(28f, 3, 3.2f)),
        new Solid(new(22f, 0, -3.2f), new(28f, 3, -2.9f)),
        new Solid(new(22f, 0, 2.9f), new(24f, 3, 3.2f)),
        new Solid(new(26f, 0, 2.9f), new(28f, 3, 3.2f)),
    ], bed =>
    {
        // Derive a real Engine navigation grid covering both outside and inside through the doorway.
        WalkGrid grid = bed.Grid(1, new(-10, -1, -10), new(32, 4, 10));
        Atlas atlas = new();
        atlas.Outermost("field");
        Hamlet game = new() { Atlas = atlas };
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        ClearSpots spots = new(atlas, game.Roster, ground);
        Locations locations = new(atlas, game.Ledger, game.Roster);

        ActorId leader = Put(game, "captain", new(25, 0, 0), "party", place: "field");
        ActorId companion = Put(game, "guard", new(2, 0, 0), "watch", place: "field");
        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, locations: locations, clearSpots: spots,
            tuning: new CompanionTuning { RegroupDistance = 15f, RegroupRetrySeconds = 1f });
        Assert.Null(companions.Join(companion, 1.0));
        game.Roster.Step(1.0);

        // Straight line hits the west wall, yet the published nav grid routes cleanly through the open doorway!
        Assert.True(ground.Walled(Hamlet.Person, new(2, 0, 0), new(25, 0, 0)));
        Assert.True(ground.Routes(grid.Id, new(2, 0, 0), new(25, 0, 0), 8192));

        companions.Step(2.0, 0.05f);
        Assert.InRange(Vector3.Distance(game.Roster.Where(companion)!.Value.Feet, new(25, 0, 0)), 0.5f, 4.5f);
    });

    [Fact]
    public void BeginExtraction_switches_rescuer_guarding_stationary_companion_into_leader_company()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        Spot wilds = new(Parish.Land, new(40, 0, 40));
        Spot camp = new(Parish.Land, new(5, 0, 5));
        game.Begin(wilds);

        game.Game.Game.Ledger.Protect(game.Player, true);
        ActorId waiter = game.Game.Put("guard", new(Parish.Land, new(38, 0, 40)));
        ActorId rescuer = game.Game.Put("guard", new(Parish.Land, new(39, 0, 40)));
        game.Game.Step();

        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);
        Clock clock = new(new TestTimeRules(), [], now: 100.0);
        TestDefeatRules defeatRules = new()
        {
            OnRecoveredAction = (_, _, _) => game.Game.Game.Harm.Heal(game.Player, 10.0, "extracted"),
        };
        DefeatRecovery recovery = new(clock, game.Crossings, defeatRules);

        TestCompanionRules rules = new()
        {
            // Only the guard watching the stationary companion is chosen to extract.
            OnPlanExtraction = (_, who, _, _) => who == rescuer ? new DefeatPlan("dragged to camp", Duration: 60.0, Destination: camp) : null,
        };
        Companions companions = new(game.Player, game.Game.Game.Ledger, game.Roster, game.Game.Game.Sides, rules, locations);
        game.Along = companions.FilterCrossingParty;
        game.OnMoved = companions.OnCrossingMoved;

        Spot waitSpot = game.Roster.Where(waiter)!.Value;
        Assert.Null(companions.Join(waiter, 100.0, CompanionOrder.Stay, post: waitSpot));
        Assert.Null(companions.Join(rescuer, 100.0, CompanionOrder.Guard, guardActor: waiter));
        game.Game.Step();

        // Rescuer is guarding a Stay companion, so they are NOT in the leader's company chain yet!
        Assert.True(companions.TryGetStatus(rescuer, out CompanionStatus beforeStatus));
        Assert.False(beforeStatus.AccompaniesLeader);
        Assert.Equal(waiter, game.Game.Game.Ledger.WhereaboutsOf(rescuer)?.With);

        // Leader falls -> BeginExtraction must re-anchor rescuer into leader's company so rescuer actually crosses!
        Assert.True(game.Game.Game.Harm.Hurt(game.Player, Blow.Everything("ambush")).WentDown);
        Assert.True(companions.BeginExtraction(recovery, clock.Now, out CompanionExtraction extraction));
        Assert.Equal(rescuer, extraction.Rescuer);
        Assert.Equal(game.Player, game.Game.Game.Ledger.WhereaboutsOf(rescuer)?.With);

        recovery.Step();
        game.Update(2);
        DefeatStep done = recovery.Step();
        Assert.True(done.Completed);
        Assert.InRange(Vector3.Distance(game.InLand(game.Player), camp.Feet), 0f, 1f);
        Assert.InRange(Vector3.Distance(game.InLand(rescuer), camp.Feet), 0f, 3f);
        // Stationary waiter stayed behind at waitSpot.
        Assert.Equal(WhereKind.At, game.Game.Game.Ledger.WhereaboutsOf(waiter)?.Kind);
        Assert.Equal(game.Innermost(waitSpot), game.Game.Game.Ledger.WhereaboutsOf(waiter)?.Spot);
    }

    [Fact]
    public void BeginExtraction_detaches_rescuer_from_downed_guarded_follower_and_skips_crossing_restricted_candidates()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Game.Game.OnCatchUp = (_, _) => { };
        Spot wilds = new(Parish.Land, new(40, 0, 40));
        Spot camp = new(Parish.Land, new(5, 0, 5));
        game.Begin(wilds);

        game.Game.Game.Ledger.Protect(game.Player, true);
        ActorId restrictedCandidate = game.Game.Put("guard", new(Parish.Land, new(37, 0, 40)));
        ActorId protectedFollower = game.Game.Put("guard", new(Parish.Land, new(38, 0, 40)));
        ActorId guardOfFollower = game.Game.Put("guard", new(Parish.Land, new(39, 0, 40)));
        game.Game.Step();

        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);
        Clock clock = new(new TestTimeRules(), [], now: 100.0);
        TestDefeatRules defeatRules = new()
        {
            OnRecoveredAction = (_, _, _) => game.Game.Game.Harm.Heal(game.Player, 10.0, "extracted"),
        };
        DefeatRecovery recovery = new(clock, game.Crossings, defeatRules);

        TestCompanionRules rules = new()
        {
            OnMortality = who => who == protectedFollower ? CompanionMortality.Protected : CompanionMortality.Mortal,
            // First candidate is refused by MayCross for the extraction destination, so TryPlanExtraction must skip them.
            OnMayCross = (who, trip) => !(who == restrictedCandidate && trip.Why == "extracted to camp"),
            OnPlanExtraction = (_, _, _, _) => new DefeatPlan("extracted to camp", Duration: 60.0, Destination: camp),
        };
        Companions companions = new(game.Player, game.Game.Game.Ledger, game.Roster, game.Game.Game.Sides, rules, locations);
        game.Along = companions.FilterCrossingParty;
        game.OnMoved = companions.OnCrossingMoved;

        Assert.Null(companions.Join(restrictedCandidate, 100.0, CompanionOrder.Follow));
        Assert.Null(companions.Join(protectedFollower, 100.0, CompanionOrder.Follow));
        Assert.Null(companions.Join(guardOfFollower, 100.0, CompanionOrder.Guard, guardActor: protectedFollower));
        game.Game.Step();

        // Down BOTH the leader and the protected follower; guardOfFollower's chain was guard -> downed follower -> leader!
        Assert.True(game.Game.Game.Harm.Hurt(game.Player, Blow.Everything("ambush")).WentDown);
        Assert.True(game.Game.Game.Harm.Hurt(protectedFollower, Blow.Everything("ambush")).WentDown);
        companions.OnFateChanged(new FateChange(protectedFollower, Fate.Alive, Fate.Down, "ambush", null, false));
        Spot downedSpot = game.Roster.Where(protectedFollower)!.Value;

        Assert.True(companions.TryGetStatus(guardOfFollower, out CompanionStatus beforeStatus));
        Assert.False(beforeStatus.AccompaniesLeader);

        // BeginExtraction skips restrictedCandidate (MayCross == false) and selects guardOfFollower,
        // re-anchoring guardOfFollower directly onto leader so they travel independently of downed protectedFollower!
        Assert.True(companions.BeginExtraction(recovery, clock.Now, out CompanionExtraction extraction));
        Assert.Equal(guardOfFollower, extraction.Rescuer);
        Assert.Equal(CompanionOrder.Follow, companions.OrderOf(guardOfFollower));
        Assert.Equal(game.Player, game.Game.Game.Ledger.WhereaboutsOf(guardOfFollower)?.With);

        recovery.Step();
        game.Update(2);
        DefeatStep done = recovery.Step();
        Assert.True(done.Completed);

        // Leader and rescuer arrive together at camp!
        Assert.InRange(Vector3.Distance(game.InLand(game.Player), camp.Feet), 0f, 1f);
        Assert.InRange(Vector3.Distance(game.InLand(guardOfFollower), camp.Feet), 0f, 3f);

        // Downed follower stayed behind (held back in the wilds), NOT moved to camp!
        Assert.True(companions.TryGetStatus(protectedFollower, out CompanionStatus followerAfter));
        Assert.True(followerAfter.HeldBack);
        Assert.True(followerAfter.IsIncapacitated);
        Assert.InRange(Vector3.Distance(game.InLand(protectedFollower), downedSpot.Feet), 0f, 1f);
    }

    [Fact]
    public void Dependent_guard_stays_held_back_with_guarded_actor_on_crossing_and_preserves_orders_on_failure_and_return()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Game.Game.OnCatchUp = (_, _) => { };
        Spot outside = new(Parish.Land, new(5, 0, 5));
        Spot doorSpot = new(Parish.Land, new(8, 0, 5));
        Spot cellarSpot = new(Parish.Cellar, new(2, 0, 2));
        game.Begin(outside);

        ActorId roadGuard = game.Game.Put("guard", new(Parish.Land, new(6, 0, 5)));
        ActorId bodyguard = game.Game.Put("guard", new(Parish.Land, new(7, 0, 5)));
        game.Game.Step();

        Locations locations = new(game.Atlas, game.Game.Game.Ledger, game.Roster, game.Crossings);
        TestCompanionRules rules = new()
        {
            OnMortality = _ => CompanionMortality.Protected,
            // Only roadGuard is barred from the cellar; bodyguard (who guards roadGuard!) WOULD be allowed on its own.
            OnMayCross = (who, trip) => !(who == roadGuard && trip.Place == Parish.Cellar),
        };
        Companions companions = new(game.Player, game.Game.Game.Ledger, game.Roster, game.Game.Game.Sides, rules, locations);
        game.Along = companions.FilterCrossingParty;
        game.OnMoved = companions.OnCrossingMoved;

        Assert.Null(companions.Join(roadGuard, 1.0, CompanionOrder.Follow));
        Assert.Null(companions.Join(bodyguard, 1.0, CompanionOrder.Guard, guardActor: roadGuard));
        game.Game.Step();

        // 1. FAILED CROSSING (NoRoom): neither moves, neither is HeldBack, both orders and company links stay intact!
        Func<Traveller, Spot, IReadOnlyList<Arrival>, Spot?> normalRoom = game.Finds;
        game.Finds = (_, _, _) => null;
        Trip? failed = null;
        failed = new("door", cellarSpot) { Through = doorSpot, Then = end => { if (!end.Arrived) companions.OnCrossingFailed(failed!); } };
        Assert.Null(game.Crossings.Ask(failed));
        game.Update();
        game.Finds = normalRoom;

        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus aFail));
        Assert.True(companions.TryGetStatus(bodyguard, out CompanionStatus bFail));
        Assert.False(aFail.HeldBack);
        Assert.False(bFail.HeldBack);
        Assert.Equal(CompanionOrder.Follow, aFail.Order);
        Assert.Equal(CompanionOrder.Guard, bFail.Order);
        Assert.Equal(roadGuard, bFail.GuardActor);
        Assert.Equal(game.Player, game.Game.Game.Ledger.WhereaboutsOf(roadGuard)?.With);
        Assert.Equal(roadGuard, game.Game.Game.Ledger.WhereaboutsOf(bodyguard)?.With);

        // 2. SUCCESSFUL CROSSING into cellar: bodyguard MUST stay held back with roadGuard outside (NOT enter cellar)!
        Assert.Null(game.Crossings.Ask(new Trip("door", cellarSpot) { Through = doorSpot }));
        game.Update(2);

        Assert.Equal(Parish.Cellar, game.Roster.Where(game.Player)?.Place);
        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus aHeld));
        Assert.True(companions.TryGetStatus(bodyguard, out CompanionStatus bHeld));
        Assert.True(aHeld.HeldBack);
        Assert.True(bHeld.HeldBack);
        Assert.Equal(roadGuard, bHeld.GuardActor);
        Assert.Equal(WhereKind.At, game.Game.Game.Ledger.WhereaboutsOf(roadGuard)?.Kind);
        Assert.Equal(WhereKind.Company, game.Game.Game.Ledger.WhereaboutsOf(bodyguard)?.Kind);
        Assert.Equal(roadGuard, game.Game.Game.Ledger.WhereaboutsOf(bodyguard)?.With);
        Assert.NotEqual(Parish.Cellar, game.Roster.Where(bodyguard)?.Place);

        // Manual TryRegroup on held-back roadGuard or bodyguard inside the cellar MUST fail without moving either!
        Assert.False(companions.TryRegroup(roadGuard, now: 10.0));
        Assert.False(companions.TryRegroup(bodyguard, now: 10.0));
        Assert.False(companions.TryRegroup(roadGuard, now: 11.0, allowLeaderSpotFallback: true));
        Assert.False(companions.TryRegroup(bodyguard, now: 11.0, allowLeaderSpotFallback: true));
        Assert.NotEqual(Parish.Cellar, game.Roster.Where(roadGuard)?.Place);
        Assert.NotEqual(Parish.Cellar, game.Roster.Where(bodyguard)?.Place);

        // 3. RETURN outside: both roadGuard AND dependent bodyguard rejoin cleanly!
        Assert.Null(game.Crossings.Ask(new Trip("door", doorSpot)));
        game.Update(2);

        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus aBack));
        Assert.True(companions.TryGetStatus(bodyguard, out CompanionStatus bBack));
        Assert.False(aBack.HeldBack);
        Assert.False(bBack.HeldBack);
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(roadGuard));
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(bodyguard));
        Assert.Equal(game.Player, game.Game.Game.Ledger.WhereaboutsOf(roadGuard)?.With);
        Assert.Equal(roadGuard, game.Game.Game.Ledger.WhereaboutsOf(bodyguard)?.With);

        // 4. Downed anchor A held back on crossing: B stays held back with downed A until A heals!
        rules.OnMayCross = null;
        Assert.True(game.Game.Game.Harm.Hurt(roadGuard, Blow.Everything("wolf")).WentDown);
        companions.OnFateChanged(new FateChange(roadGuard, Fate.Alive, Fate.Down, "wolf", null, false));
        Assert.Null(game.Crossings.Ask(new Trip("door", cellarSpot) { Through = doorSpot }));
        game.Update(2);
        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus aDownHeld) && aDownHeld.HeldBack);
        Assert.True(companions.TryGetStatus(bodyguard, out CompanionStatus bDownHeld) && bDownHeld.HeldBack);

        // Leader returns while A is still down -> BOTH remain held back!
        Assert.Null(game.Crossings.Ask(new Trip("door", doorSpot)));
        game.Update(2);
        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus aStillDown) && aStillDown.HeldBack);
        Assert.True(companions.TryGetStatus(bodyguard, out CompanionStatus bStillDown) && bStillDown.HeldBack);

        // Heal A back to Alive -> BOTH A and dependent guard B rejoin together!
        Assert.True(game.Game.Game.Harm.Heal(roadGuard, 10.0, "bandage").GotUp);
        companions.OnFateChanged(new FateChange(roadGuard, Fate.Down, Fate.Alive, "bandage", game.Player, false));
        Assert.True(companions.TryGetStatus(roadGuard, out CompanionStatus aHealed) && !aHealed.HeldBack);
        Assert.True(companions.TryGetStatus(bodyguard, out CompanionStatus bHealed) && !bHealed.HeldBack);
    }

    [Fact]
    public void CompanionMind_respects_MeleeCircle_turn_denial_and_Courage_morale_on_leader_loss()
    {
        Hamlet game = new();
        ActorId leader = Put(game, "captain", new(0, 0, 0), "party");
        ActorId first = Put(game, "guard", new(1.2f, 0, 0), "watch");
        ActorId second = Put(game, "guard", new(1.2f, 0, 1.0f), "watch");
        ActorId raider = Put(game, "guard", new(2.4f, 0, 0.5f), "wild");

        Companions companions = new(leader, game.Ledger, game.Roster, game.Sides, yields: game.Yields);
        Assert.Null(companions.Join(first, 1.0, CompanionOrder.Guard, guardActor: leader));
        Assert.Null(companions.Join(second, 1.0, CompanionOrder.Guard, guardActor: leader));
        game.Roster.Step(1.0);

        // Real MeleeCircle with 1 slot around raider so only one companion may strike at a time.
        MeleeCircle circle = new(new MeleeCircleTuning(Slots: 1, Gap: 0.2f, WaitMargin: 0.6f, Approach: 6f, KeepPace: 0.4f, PatienceSeconds: 4f), static (_, _, _) => true);
        ulong stepNo = 1;
        bool ClaimTurn(ActorId attacker, ActorId target)
        {
            Standing a = game.Roster.StandingOf(attacker), t = game.Roster.StandingOf(target);
            float dist = Vector3.Distance(a.Feet, t.Feet);
            MeleeTurn turn = circle.Claim(new MeleeClaim(
                new MeleeBody(attacker.Value, a.Feet, a.Body.Radius),
                new MeleeBody(target.Value, t.Feet, t.Body.Radius),
                Reach: 2.5f,
                InReach: dist <= 2.5f,
                Step: stepNo,
                Seconds: 0.05f));
            return turn.Kind == MeleeTurnKind.Slot;
        }

        // Real Courage morale owner for `first`: base 42, -25 when leader falls => 17 (< Breaks 20).
        Courage firstCourage = new(new CourageValues { Wavers = 40, Breaks = 20, WaversFor = 0.2f });
        firstCourage.Look(Worth.Of(42, "steady hireling"));

        CompanionMind firstMind = new(companions, attackAction: "slash", attackReach: 2.5f)
        {
            MayStrike = ClaimTurn,
            Courage = firstCourage,
        };
        CompanionMind secondMind = new(companions, attackAction: "slash", attackReach: 2.5f)
        {
            MayStrike = ClaimTurn,
        };
        if (game.Roster.TryGet(first, out Actor? a1)) a1.Add<IMind>(firstMind);
        if (game.Roster.TryGet(second, out Actor? a2)) a2.Add<IMind>(secondMind);

        // Step 1: `first` claims the single MeleeCircle slot and strikes; `second` is denied a turn and does NOT strike!
        game.Minds.Step(0.05f);
        Assert.Equal("slash", game.Wishes[first].Do);
        Assert.Equal(raider, game.Wishes[first].At);
        Assert.Null(game.Wishes[second].Do);
        Assert.Equal(Way.Stay, game.Wishes[second].Way);

        // Release `first`'s turn: `second` now claims the slot and strikes!
        circle.Release(first.Value);
        stepNo++;
        firstMind = new CompanionMind(companions, attackAction: "slash", attackReach: 2.5f)
        {
            MayStrike = (_, _) => false, // hold first back so second claims first
            Courage = firstCourage,
        };
        if (game.Roster.TryGet(first, out Actor? a1Again)) a1Again.Replace<IMind>(firstMind);
        game.Minds.Step(0.05f);
        Assert.Equal("slash", game.Wishes[second].Do);
        Assert.Equal(raider, game.Wishes[second].At);

        // Now leader falls: CompanionMind forwards Loss.Leader to Courage; after WaversFor, Courage breaks and companion retreats!
        game.Ledger.Protect(leader, true);
        Assert.True(game.Harm.Hurt(leader, Blow.Everything("ambush")).WentDown);

        // Restore MayStrike on first so only morale prevents attacking.
        firstMind = new CompanionMind(companions, attackAction: "slash", attackReach: 2.5f)
        {
            MayStrike = (_, _) => true,
            Courage = firstCourage,
        };
        if (game.Roster.TryGet(first, out Actor? a1Morale)) a1Morale.Replace<IMind>(firstMind);

        game.Minds.Step(0.05f); // notices leader down -> Courage.Sees(Loss.Leader)
        Assert.Equal(1, firstCourage.Of(Loss.Leader));
        firstCourage.Look(Worth.Of(42, "hireling").And(-25 * firstCourage.Of(Loss.Leader), "leader fell"));
        Assert.Equal(Heart.Wavering, firstCourage.Is);

        // Advance past WaversFor (0.2s) so morale breaks!
        Assert.True(firstCourage.Step(0.25f));
        firstCourage.Look(Worth.Of(42, "hireling").And(-25 * firstCourage.Of(Loss.Leader), "leader fell"));
        Assert.Equal(Heart.Broken, firstCourage.Is);

        // CompanionMind MUST respect Broken morale: retreats (Way.From) with no attack instead of overriding morale!
        game.Minds.Step(0.05f);
        Assert.Equal(Way.From, game.Wishes[first].Way);
        Assert.Null(game.Wishes[first].Do);
    }

    private static ulong CountOf(ContainerContents snapshot, ItemDefinitionId id)
    {
        ulong total = 0;
        foreach (InventoryStack stack in snapshot.Stacks)
            if (stack.Definition == id) total += stack.Quantity;
        foreach (ItemState item in snapshot.UniqueItems)
            if (item.Definition.Id == id) total++;
        return total;
    }

    private static ActorId Put(Hamlet game, string kind, Vector3 feet, string side, string place = Hamlet.Gate)
    {
        ActorId id = game.Roster.Make(ActorOrigin.Made(kind), new Spot(place, feet));
        game.Roster.Step(game.Roster.Now);
        if (game.Roster.TryGet(id, out Actor? actor)) actor.Add(new Side(side));
        return id;
    }

    private sealed class TestTimeRules : ITimeRules
    {
        public string? HeldBy => null;
        public void Passing(Passage passage, double elapsed, double now) { }
    }

    private sealed class TestDefeatRules : IDefeatRules
    {
        public Action<DefeatPlan, Spot, double>? OnRecoveredAction { get; set; }
        public void OnRecovered(DefeatPlan plan, in Spot landed, double at) => OnRecoveredAction?.Invoke(plan, landed, at);
    }
}
