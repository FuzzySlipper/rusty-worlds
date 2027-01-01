using System.Numerics;
using System.Text.Json.Serialization;
using Crossroads.Parish;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Village;
using Crossroads.Village;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Saving;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Companions;

/// <summary>
/// End-to-end Crossroads tests proving <see cref="RustyWorlds.Actors.Companions"/> composes cleanly over real
/// Crossroads scenes (<see cref="ParishScene"/> and <see cref="Crossroads.Village.Village"/>) using only the public
/// <c>RustyWorlds</c> API: follow/stay/guard orders, pack exchange via <see cref="Contents"/>+<see cref="Deal"/>,
/// place crossings + dungeon holdback + failed crossing rollback + safe regrouping, combat/morale coexistence,
/// and JSON save/reload round-trip.
/// </summary>
public sealed class CompanionsCrossroadsTests
{
    private const float Seconds = 1f / 60f;

    [Fact]
    public void Parish_crossing_holds_back_restricted_companion_preserves_failed_crossing_and_regroups_safely()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "parish");
            ParishScene scene = (ParishScene)stage.Scene;
            for (int i = 0; i < 15; i++) stage.Step(default, Seconds);

            // Compose Companions using only RustyWorlds public API over the real Parish scene.
            Locations locations = new(scene.Atlas, scene.Ledger, scene.Roster, scene.Trips.Crossings);
            Sides sides = new(scene.Ledger, scene.Roster, static (a, b) => a == b ? Attitude.Friendly : Attitude.Neutral);
            ParishCompanionRules rules = new(restrictedCompanion: scene.Guard, restrictedPlace: ParishMap.Ruin);
            RustyWorlds.Actors.Companions companions = new(
                scene.Player,
                scene.Ledger,
                scene.Roster,
                sides,
                rules,
                locations,
                scene.Spots,
                tuning: new CompanionTuning { RegroupDistance = 12f, StuckDistance = 4f, StuckSeconds = 1.5f });

            scene.Trips.FilterParty = companions.FilterCrossingParty;
            scene.Trips.OnMoved = companions.OnCrossingMoved;

            // Dog joins as Follow (allowed everywhere); Guard joins as Follow (refuses to enter the Ruin).
            Assert.Null(companions.Join(scene.Dog, now: 1.0, CompanionOrder.Follow));
            Assert.Null(companions.Join(scene.Guard, now: 1.0, CompanionOrder.Follow));
            for (int i = 0; i < 10; i++) stage.Step(default, Seconds);

            // 1. FAILED CROSSING into Ruin (damaged ground -> NeverReady): neither Dog nor Guard moves or becomes HeldBack!
            scene.Trips.Damaged = part => part.Zero.Place == ParishMap.Ruin ? "collapsed entrance" : null;
            Assert.Null(stage.Ask(new Asked("visit") { To = "ruin" }));
            for (int i = 0; i < 20 && scene.Trips.Crossings.UnderWay is not null; i++) stage.Step(default, Seconds);
            scene.Trips.Damaged = _ => null;

            Assert.Equal(ParishMap.Hamlet, scene.Roster.Where(scene.Player)!.Value.Place);
            Assert.True(companions.TryGetStatus(scene.Guard, out CompanionStatus afterFail));
            Assert.False(afterFail.HeldBack);
            Assert.Equal(WhereKind.Company, scene.Ledger.WhereaboutsOf(scene.Guard)?.Kind);

            // 2. SUCCESSFUL CROSSING into Ruin: Dog crosses with player; Guard is held back cleanly outside!
            Assert.Null(stage.Ask(new Asked("visit") { To = "ruin" }));
            for (int i = 0; i < 180 && (scene.Loads || scene.Trips.Crossings.UnderWay is not null); i++) stage.Step(default, Seconds);
            for (int i = 0; i < 10; i++) stage.Step(default, Seconds);

            Assert.Equal(ParishMap.Ruin, scene.Atlas.Ask(ParishMap.Called, scene.Roster.Where(scene.Player)!.Value));
            Assert.Equal(ParishMap.Ruin, scene.Atlas.Ask(ParishMap.Called, scene.Roster.Where(scene.Dog)!.Value));
            Assert.True(companions.TryGetStatus(scene.Guard, out CompanionStatus heldInRuin));
            Assert.True(heldInRuin.HeldBack);
            Assert.Equal(WhereKind.At, scene.Ledger.WhereaboutsOf(scene.Guard)?.Kind);

            // Manual TryRegroup while Guard is held back outside the Ruin MUST fail without moving Guard or desyncing HoldBack!
            Spot? guardSpotBefore = scene.Roster.Where(scene.Guard);
            Whereabouts? guardWhereBefore = scene.Ledger.WhereaboutsOf(scene.Guard);
            Presence guardPresenceBefore = scene.Roster.PresenceOf(scene.Guard);
            Assert.False(companions.TryRegroup(scene.Guard, now: 20.0));
            Assert.False(companions.TryRegroup(scene.Guard, now: 25.0, allowLeaderSpotFallback: true));
            Assert.True(companions.TryGetStatus(scene.Guard, out CompanionStatus stillHeld));
            Assert.True(stillHeld.HeldBack);
            Assert.Equal(heldInRuin.HeldBackAt, stillHeld.HeldBackAt);
            Assert.Equal(guardWhereBefore, scene.Ledger.WhereaboutsOf(scene.Guard));
            Assert.Equal(guardPresenceBefore, scene.Roster.PresenceOf(scene.Guard));
            Assert.Equal(guardSpotBefore, scene.Roster.Where(scene.Guard));

            // 3. RETURN to Hamlet: Guard automatically rejoins company!
            Assert.Null(stage.Ask(new Asked("visit") { To = "hamlet" }));
            for (int i = 0; i < 180 && (scene.Loads || scene.Trips.Crossings.UnderWay is not null); i++) stage.Step(default, Seconds);
            for (int i = 0; i < 10; i++) stage.Step(default, Seconds);

            Assert.Equal(ParishMap.Hamlet, scene.Roster.Where(scene.Player)!.Value.Place);
            Assert.True(companions.TryGetStatus(scene.Guard, out CompanionStatus afterReturn));
            Assert.False(afterReturn.HeldBack);
            Assert.Equal(WhereKind.Company, scene.Ledger.WhereaboutsOf(scene.Guard)?.Kind);
            Assert.Equal(Presence.Awake, scene.Roster.PresenceOf(scene.Guard));

            // 4. SAFE REGROUPING over real Parish Engine collision when separated beyond RegroupDistance on open heath.
            Spot farSpot = new(ParishMap.Heath, new(-24, 0, 10));
            scene.Roster.Walk(scene.Guard, scene.Roster.InScene(farSpot.Place, farSpot.Feet), 0);
            Assert.True(Vector3.Distance(scene.Roster.StandingOf(scene.Guard).Feet, scene.Roster.StandingOf(scene.Player).Feet) > 12f);
            companions.Step(now: 50.0, seconds: Seconds);
            Assert.InRange(Vector3.Distance(scene.Roster.StandingOf(scene.Guard).Feet, scene.Roster.StandingOf(scene.Player).Feet), 0.3f, 5f);

            // 5. SAVE / RELOAD round-trip of CompanionsState via source-generated JSON + StateSnapshot.
            CompanionsState saved = companions.Read();
            CompanionsState roundTripped = StateSnapshot.RoundTrip(saved, CompanionTestJson.Default.CompanionsState);
            RustyWorlds.Actors.Companions restored = new(scene.Player, scene.Ledger, scene.Roster, sides, rules, locations, scene.Spots);
            restored.Restore(roundTripped);
            Assert.Equal(2, restored.Count);
            Assert.Equal(CompanionOrder.Follow, restored.OrderOf(scene.Dog));
            Assert.Equal(CompanionOrder.Follow, restored.OrderOf(scene.Guard));
        });
    }

    [Fact]
    public void Village_companion_follows_guards_exchanges_pack_items_and_coexists_with_combat_and_yields() => VillagePlay.Run(homely: true, play =>
    {
        play.Step(5);
        Crossroads.Village.Village village = play.Village;
        ActorId leader = village.Player;
        ActorId guard = village.Guard;
        ActorId keeper = village.Keeper;

        Yields yields = new();
        RustyWorlds.Actors.Companions companions = new(
            leader,
            village.Ledger,
            village.Roster,
            village.Sides,
            contents: village.Contents,
            yields: yields);

        // Recruit guard (Follow) and keeper (Stay at her stall spot).
        Spot keeperSpot = village.Roster.Where(keeper)!.Value;
        Assert.Null(companions.Join(guard, village.Roster.Now, CompanionOrder.Follow));
        Assert.Null(companions.Join(keeper, village.Roster.Now, CompanionOrder.Stay, post: keeperSpot));

        Assert.Equal(Attitude.Friendly, village.Sides.Of(guard, leader));
        Assert.Equal(WhereKind.Company, village.Ledger.WhereaboutsOf(guard)?.Kind);
        Assert.Equal(WhereKind.At, village.Ledger.WhereaboutsOf(keeper)?.Kind);

        // Pack exchange via Contents + Deal: give a bandage from player to guard, then take a coin from guard!
        Held leaderBefore = village.PackOf(leader);
        Held guardBefore = village.PackOf(guard);
        Assert.Contains(leaderBefore.Stacks, s => s.Item == "bandage" && s.Quantity >= 1);
        Assert.Contains(guardBefore.Stacks, s => s.Item == "coin" && s.Quantity >= 1);

        CompanionExchangeResult gave = companions.GiveItem(guard, ItemDefinitionId.Parse("bandage"), 1, new Cause("supplied", leader));
        Assert.True(gave.Succeeded);
        CompanionExchangeResult took = companions.TakeItem(guard, ItemDefinitionId.Parse("coin"), 1, new Cause("shared", leader));
        Assert.True(took.Succeeded);

        Assert.Contains(village.PackOf(guard).Stacks, s => s.Item == "bandage" && s.Quantity >= 1);
        Assert.Contains(village.PackOf(leader).Stacks, s => s.Item == "coin" && s.Quantity >= 1);

        // Combat, Yields, MeleeCircle turns, and Courage morale coexistence inside the real Village scene!
        Assert.True(companions.OrderGuard(guard, village.Roster.Now, actor: leader));
        ActorId activeFoe = village.Of("wolf-1");
        ActorId yieldedFoe = village.Of("wolf-2");
        yields.Add(yieldedFoe, leader, village.Roster.Now);

        Spot guardNow = village.Roster.Where(guard)!.Value;
        Seen[] threats =
        [
            new(yieldedFoe, guardNow.Feet + new Vector3(1f, 0f, 0f), Clear: true, Attitude.Hostile, Fate.Alive),
            new(activeFoe, guardNow.Feet + new Vector3(2.0f, 0f, 0f), Clear: true, Attitude.Hostile, Fate.Alive),
        ];
        CompanionDirective directive = companions.Evaluate(guard, guardNow, threats);
        Assert.Equal(CompanionIntent.EngageThreat, directive.Intent);
        Assert.Equal(activeFoe, directive.TargetActor);

        // Compose CompanionMind with real MeleeCircle (1 slot pre-occupied -> denied turn) and real Courage (breaks on leader loss)!
        MeleeCircle circle = new(new MeleeCircleTuning(Slots: 1, Gap: 0.2f, WaitMargin: 0.6f, Approach: 6f, KeepPace: 0.4f, PatienceSeconds: 4f), static (_, _, _) => true);
        // Pre-occupy the single melee slot around activeFoe with another fighter so guard's turn is denied.
        Vector3 foeFeet = guardNow.Feet + new Vector3(2.0f, 0f, 0f);
        MeleeTurn holderTurn = circle.Claim(new MeleeClaim(
            new MeleeBody(keeper.Value, foeFeet + new Vector3(1.2f, 0f, 0f), 0.3f),
            new MeleeBody(activeFoe.Value, foeFeet, 0.35f),
            Reach: 2.5f, InReach: true, Step: 1, Seconds: Seconds));
        Assert.Equal(MeleeTurnKind.Slot, holderTurn.Kind);

        Courage guardCourage = new(new CourageValues { Wavers = 40, Breaks = 20, WaversFor = 0.1f });
        guardCourage.Look(Worth.Of(40, "village guard"));

        ulong claimStep = 1;
        CompanionMind guardMind = new(companions, attackAction: "slash", attackReach: 2.5f)
        {
            Courage = guardCourage,
            MayStrike = (attacker, target) =>
            {
                MeleeTurn turn = circle.Claim(new MeleeClaim(
                    new MeleeBody(attacker.Value, village.Roster.StandingOf(attacker).Feet, 0.3f),
                    new MeleeBody(target.Value, village.Roster.StandingOf(target).Feet, 0.35f),
                    Reach: 2.5f, InReach: true, Step: claimStep, Seconds: Seconds));
                return turn.Kind == MeleeTurnKind.Slot;
            },
        };

        // Place activeFoe right beside guard in the live Village scene and drive via village.Minds.
        village.Roster.Send(activeFoe, Whereabouts.At(guardNow with { Feet = guardNow.Feet + new Vector3(1.5f, 0f, 0f) }));
        play.Step(2);
        Assert.True(village.Roster.TryGet(guard, out Actor? guardActor));
        guardActor!.Replace<IMind>(guardMind);

        // Denied turn: keeper holds the single MeleeCircle slot -> guardMind suppresses strike!
        village.Minds.Follow(guard);
        play.Step(1);
        Assert.True(village.Minds.Decided.Count > 0);
        Assert.Null(village.Minds.Decided[^1].Wish.Do);

        // Release slot -> guard claims MeleeTurnKind.Slot and strikes!
        circle.Release(keeper.Value);
        claimStep++;
        play.Step(1);
        Assert.Equal("slash", village.Minds.Decided[^1].Wish.Do);
        Assert.Equal(activeFoe, village.Minds.Decided[^1].Wish.At);

        // Leader falls -> CompanionMind notifies Courage of Loss.Leader -> morale breaks -> guard retreats (Way.From)!
        village.Ledger.Protect(leader, true);
        Assert.True(village.Harm.Hurt(leader, Blow.Everything("wolf")).WentDown);
        play.Step(1);
        Assert.Equal(1, guardCourage.Of(Loss.Leader));
        guardCourage.Look(Worth.Of(40, "village guard").And(-25 * guardCourage.Of(Loss.Leader), "leader fell"));
        Assert.Equal(Heart.Wavering, guardCourage.Is);
        Assert.True(guardCourage.Step(0.15f));
        guardCourage.Look(Worth.Of(40, "village guard").And(-25 * guardCourage.Of(Loss.Leader), "leader fell"));
        Assert.Equal(Heart.Broken, guardCourage.Is);
        play.Step(1);
        Assert.Equal(Way.From, village.Minds.Decided[^1].Wish.Way);
        Assert.Null(village.Minds.Decided[^1].Wish.Do);
        village.Minds.Follow(null);

        // Zero-alloc steady stepping inside the real Village scene.
        companions.Step(village.Roster.Now, Seconds);

        // Save / reload CompanionsState round-trip via source-generated JSON + StateSnapshot.
        CompanionsState state = companions.Read();
        CompanionsState loaded = StateSnapshot.RoundTrip(state, CompanionTestJson.Default.CompanionsState);
        RustyWorlds.Actors.Companions afterLoad = new(leader, village.Ledger, village.Roster, village.Sides, contents: village.Contents, yields: yields);
        afterLoad.Restore(loaded);
        Assert.Equal(CompanionOrder.Guard, afterLoad.OrderOf(guard));
        Assert.Equal(CompanionOrder.Stay, afterLoad.OrderOf(keeper));
    });

    private sealed class ParishCompanionRules(ActorId restrictedCompanion, string restrictedPlace) : ICompanionRules
    {
        public bool MayCross(ActorId companion, Trip trip) => !(companion == restrictedCompanion && trip.Place == restrictedPlace);
    }
}

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(CompanionsState))]
internal sealed partial class CompanionTestJson : JsonSerializerContext;
