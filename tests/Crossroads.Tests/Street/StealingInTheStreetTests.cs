using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using Wares = Crossroads.Containers.Goods;

namespace Crossroads.Tests.Street;

/// <summary>
/// Crossroads proof for #13174 in daytime <c>street</c>: stealing from a stack of 14 on the market stall and an
/// unattended loaf on top, partial transfer and full-pack refusal, radial "Steal" naming, permitted transfer from an
/// inn crate, guard in sight vs behind shut door vs looking away, absent keeper learning only when told, both
/// Witnessed and Prevented policies, immediate "Hands off!" on timed reach and cancelled break-off, carrying off a
/// loose crate past its owner's boundary, giving/putting stolen goods back, and save/reload without duplicates.
/// </summary>
public sealed class StealingInTheStreetTests
{
    private const float Step = 1f / 60f;

    [Fact]
    public void Stack_of_fourteen_partial_transfer_full_pack_radial_steal_naming_and_permitted_transfer() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);

        // 1. Unattended bread basket on top of the market stall names forbidden taking explicitly ("Steal ...").
        StandAt(stage, StreetMap.AtStall, StreetMap.Loaf.Centre);
        Assert.Equal("E: Steal the bread basket (the shop's) (hold for more)", stage.Hands!.Shown);

        // 2. Unified radial on the market stall offers "Steal" -> "Bread" -> "Steal bread" (1, Half 7, All 14, Number…).
        StandAt(stage, StreetMap.AtStall, StreetMap.Stall.Centre);
        Assert.Null(stage.Hands.Key.Show("stall"));
        RustyWorlds.Commands.Ring ring = Radial.OfUses("Stall", stage.Hands.Key, out _, new Dictionary<string, int> { ["search"] = 1, ["take"] = 3 }, search: stage.Hands.Search);
        RingLine stealSub = Assert.Single(ring.Lines.OfType<RingLine>(), l => l.Words == "Steal");
        Assert.NotNull(stealSub.Opens);
        RingLine breadLine = Assert.Single(stealSub.Opens!.Lines.OfType<RingLine>(), l => l.Words == "Bread");
        Assert.NotNull(breadLine.Opens);
        Assert.Equal("Steal bread", breadLine.Opens!.Title);
        Assert.All(breadLine.Opens.Lines.OfType<RingLine>(), l =>
        {
            if (l.NumberPicker is NumberPrompt picker)
            {
                Assert.Equal("Steal bread", picker.Title);
                Assert.NotNull(picker.Minded);
            }
            else
            {
                Assert.True(l.Minded);
            }
        });
        stage.Hands.Key.Close();

        // 2b. Existing shop shelf also names forbidden taking "Steal" on the radial while keeping "Buy" permitted.
        StandAt(stage, StreetMap.AtCounter, StreetMap.Shelf.Centre);
        Assert.Null(stage.Hands.Key.Show("shelf"));
        RustyWorlds.Commands.Ring shelfRing = Radial.OfUses("Shelf", stage.Hands.Key, out _, new Dictionary<string, int> { ["search"] = 1, ["take"] = 3 }, search: stage.Hands.Search);
        RingLine shelfSteal = Assert.Single(shelfRing.Lines.OfType<RingLine>(), l => l.Words == "Steal");
        Assert.NotNull(shelfSteal.Opens);
        Assert.Contains(shelfSteal.Opens!.Lines.OfType<RingLine>(), l => l.Words == "Steal all" && l.Minded);
        stage.Hands.Key.Close();

        // 2c. Mixed container (player-owned weightless ring + shop's 14 bread inside stall):
        //     radial keeps permitted ring as "Ring" (not minded), forbidden bread as "Steal bread", and aggregate as "Steal all" (minded).
        //     With pack at weight limit, "take all" recovers only the weightless ring and records ZERO completed theft deeds!
        StandAt(stage, StreetMap.AtStall, StreetMap.Stall.Centre);
        Assert.True(street.Contents.TryGet("stall", out HoldsThings? stall));
        Assert.True(street.Contents.Change(street.Player, (edit, own) => street.Goods.Put(edit, own, StreetGoods.Ring, 1)));
        HoldsThings pack = PlayerPack(street);
        Assert.Null(street.Uses.Begin(street.Player, "stall", "put", new Portion(pack.Lots.Single(l => l.Item == StreetGoods.Ring.Id), 1)));
        Assert.Null(stage.Hands.Key.Show("stall"));
        RustyWorlds.Commands.Ring mixedRing = Radial.OfUses("Stall", stage.Hands.Key, out _, new Dictionary<string, int> { ["search"] = 1, ["take"] = 3 }, search: stage.Hands.Search);
        RingLine mixedSub = Assert.Single(mixedRing.Lines.OfType<RingLine>(), l => l.Words == "Take");
        Assert.NotNull(mixedSub.Opens);
        Assert.Contains(mixedSub.Opens!.Lines.OfType<RingLine>(), l => l.Words == "Ring" && !l.Minded);
        Assert.Contains(mixedSub.Opens.Lines.OfType<RingLine>(), l => l.Words == "Steal bread" && l.Opens is { Title: "Steal bread" });
        Assert.Contains(mixedSub.Opens.Lines.OfType<RingLine>(), l => l.Words == "Steal all" && l.Minded);
        stage.Hands.Key.Close();

        Assert.True(street.Contents.Change(street.Player, (edit, own) => street.Goods.Put(edit, own, Wares.Apple, StreetGoods.Carries)));
        Assert.Null(street.Uses.Begin(street.Player, "stall", "take", Portion.Everything));
        Advance(stage, 40);
        Assert.Equal(14ul, stall.Lots.Single(l => l.Item == StreetGoods.Bread.Id).Count);
        Assert.Contains(pack.Lots, l => l.Item == StreetGoods.Ring.Id);
        Assert.DoesNotContain(street.DayKnowledge!.Of(Night.Guard, street.Played), l => l.Account.What.Contains("stole", StringComparison.Ordinal));
        Assert.True(street.Contents.Change(street.Player, (edit, own) => edit.Empty(own)));

        // 3. Transfer 6 from the stack of 14: 8 remain in stall, 6 arrive marked as shop's (Leave.No).
        Assert.Equal(14ul, stall.Lots.Single().Count);
        Assert.Null(street.Uses.Begin(street.Player, "stall", "take", new Portion(stall.Lots[0], 6)));
        Advance(stage, 40);
        Assert.Equal(8ul, stall.Lots.Single().Count);
        Assert.Equal(6ul, pack.Lines.Single(l => l.Item == StreetGoods.Bread.Id).Count);
        Assert.Equal(new Mark(StreetOwners.Shop, Leave.No), street.Whose.MarkOf(pack.Lots.Single(l => l.Item == StreetGoods.Bread.Id)));

        // 4. Fill remaining capacity so only room for 4 more (6 bread + 2 apple = 8 of 12), ask for 6: 4 transfer, 4 remain.
        Assert.True(street.Contents.Change(street.Player, (edit, own) => street.Goods.Put(edit, own, Wares.Apple, 2)));
        Assert.Null(street.Uses.Begin(street.Player, "stall", "take", new Portion(stall.Lots[0], 6)));
        Advance(stage, 40);
        Assert.Equal(4ul, stall.Lots.Single().Count);
        Assert.Equal(10ul, pack.Lines.Single(l => l.Item == StreetGoods.Bread.Id).Count);

        // 5. Pack is now full (12/12): requesting 1 more refuses upfront and creates NO new witness deed.
        int witnessCountBefore = street.DayKnowledge!.Of(Night.Guard, street.Played).Count;
        Refusal? full = street.Uses.Begin(street.Player, "stall", "take", new Portion(stall.Lots[0], 1));
        Assert.NotNull(full);
        Assert.Equal("You can't carry any more.", full.Why);
        Assert.Equal(4ul, stall.Lots.Single().Count);
        Assert.Equal(witnessCountBefore, street.DayKnowledge.Of(Night.Guard, street.Played).Count);

        // 6. Permitted transfer from inn-owned crate-2 (Leave.Free): make room, take 1 apple -> unmarked, zero new witness deeds.
        Assert.True(street.Contents.Change(street.Player, (edit, own) => edit.Empty(own)));
        StandAt(stage, new(-2.2f, 0, 7.4f), StreetMap.CrateUpper.Centre);
        Assert.True(street.Contents.TryGet(Crossroads.Street.Street.CrateUpperId, out HoldsThings? crate));
        int guardBeforeInn = street.DayKnowledge.Of(Night.Guard, street.Played).Count;
        Assert.Null(street.Uses.Begin(street.Player, Crossroads.Street.Street.CrateUpperId, "take", new Portion(crate.Lots[0], 1)));
        Advance(stage, 5);
        Assert.Equal(1ul, crate.Lots.Single().Count);
        Assert.Equal(Mark.None, street.Whose.MarkOf(pack.Lots.Single()));
        Assert.Equal(guardBeforeInn, street.DayKnowledge.Of(Night.Guard, street.Played).Count);
        Assert.Empty(street.Warned);
    });

    [Fact]
    public void Watchman_in_sight_behind_shut_door_looking_away_absent_keeper_and_both_policies() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        ActorId guard = street.Of(Night.Guard);

        // 1. Prevented policy: watchman watching stall stops taking the unattended bread basket before anything moves.
        Assert.Null(stage.Ask(new("stealing", "prevented")));
        Assert.Equal(DiscoveryPolicy.Prevented, street.DiscoveryPolicy);
        StandAt(stage, StreetMap.AtStall, StreetMap.Loaf.Centre);
        Assert.Null(stage.Ask(new("take", "basket")));
        Assert.Contains("Someone stops your hand.", street.ForThePlayer);
        Assert.True(street.Things.TryGet("basket", out Usable _));
        Assert.Equal("nothing", street.Carries(street.Player));
        Learned triedDeed = Assert.Single(street.DayKnowledge!.Of(Night.Guard, street.Played));
        Assert.Contains("tried to steal", triedDeed.Account.What);
        Assert.DoesNotContain("stole", triedDeed.Account.What);
        // Direct Uses.Begin also returns the refusal cleanly.
        Assert.Equal("Someone stops your hand.", street.Uses.Begin(street.Player, "basket", "take")?.Why);

        // 2. Witnessed policy: basket transfers marked and watchman witnesses "stole"; absent keeper knows nothing yet.
        Assert.Null(stage.Ask(new("stealing", "witnessed")));
        Assert.Equal(DiscoveryPolicy.Witnessed, street.DiscoveryPolicy);
        Assert.Null(stage.Ask(new("take", "basket")));
        Assert.False(street.Things.TryGet("basket", out Usable _));
        Assert.Equal("1 bread", street.Carries(street.Player));
        TakenAs guardKnows = street.DayUniforms!.TakenFor(Night.Guard, "player", street.Played);
        Assert.Equal(TakenKind.Deed, guardKnows.Kind);
        Assert.Equal(Attitude.Hostile, guardKnows.Attitude);
        Assert.Contains("stole", guardKnows.Learned!.Account.What);
        Assert.Empty(street.DayKnowledge.Of("keeper", street.Played));

        // 3. Watchman looking AWAY does not witness taking 2 bread from the stall.
        street.Roster.Walk(guard, StreetMap.WatchPost, Facing.Yaw(new(-1, 0, -1)));
        Advance(stage, 2);
        int deedsBeforeAway = street.DayKnowledge.Of(Night.Guard, street.Played).Count;
        Assert.True(street.Contents.TryGet("stall", out HoldsThings? stall));
        Assert.Null(street.Uses.Begin(street.Player, "stall", "take", new Portion(stall.Lots[0], 2)));
        Advance(stage, 40);
        Assert.Equal(12ul, stall.Lots.Single().Count);
        Assert.Equal(deedsBeforeAway, street.DayKnowledge.Of(Night.Guard, street.Played).Count);

        // 4. Watchman behind the closed house door (facing stall through solid wall/shut door) does not witness taking 2 more.
        street.Opening(StreetLocks.House).Close();
        Advance(stage, 60);
        street.Roster.Walk(guard, StreetMap.Rooms[1].In, Facing.Yaw(StreetMap.Stall.Centre - StreetMap.Rooms[1].In));
        Advance(stage, 2);
        Assert.Null(street.Uses.Begin(street.Player, "stall", "take", new Portion(stall.Lots[0], 2)));
        Advance(stage, 40);
        Assert.Equal(10ul, stall.Lots.Single().Count);
        Assert.Equal(deedsBeforeAway, street.DayKnowledge.Of(Night.Guard, street.Played).Count);

        // 5. Absent keeper still knows nothing despite 4 missing loaves on the stall + missing unattended loaf.
        Assert.Empty(street.DayKnowledge.Of("keeper", street.Played));

        // 6. Watchman tells keeper through Knowledge -> keeper now knows from watchman and becomes hostile!
        Assert.Null(stage.Ask(new("stealing", "tell")));
        TakenAs keeperKnows = street.DayUniforms.TakenFor("keeper", "player", street.Played);
        Assert.Equal(TakenKind.Deed, keeperKnows.Kind);
        Assert.Equal(Attitude.Hostile, keeperKnows.Attitude);
        Assert.Equal(Night.Guard, keeperKnows.Learned!.From);
        Assert.Empty(street.Warned);
    });

    [Fact]
    public void Timed_reach_immediate_Hands_off_interrupted_carrying_off_giving_back_and_save_reload() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        StandAt(stage, StreetMap.AtStall, StreetMap.Stall.Centre);
        Assert.True(street.Contents.TryGet("stall", out HoldsThings? stall));

        // 1. Begin timed reach on stall: watchman reacts IMMEDIATELY on Began with "Hands off!" before anything moves.
        Assert.Null(street.Uses.Begin(street.Player, "stall", "take", new Portion(stall.Lots[0], 6)));
        Assert.Contains("Hands off!", street.LastSaid);
        Assert.Equal(14ul, stall.Lots.Single().Count);

        // 2. Player lets go before 0.5 s -> BrokeOff, nothing moved, no "stole", watchman not hostile.
        Advance(stage, 10);
        street.Uses.Stop(street.Player);
        Assert.Equal(14ul, stall.Lots.Single().Count);
        Assert.Equal("nothing", street.Carries(street.Player));
        IReadOnlyList<Learned> afterStop = street.DayKnowledge!.Of(Night.Guard, street.Played);
        Assert.Contains(afterStop, l => l.Account.What.Contains("reached for", StringComparison.Ordinal));
        Assert.Contains(afterStop, l => l.Account.What.Contains("fumbled at", StringComparison.Ordinal));
        Assert.DoesNotContain(afterStop, l => l.Account.What.Contains("stole", StringComparison.Ordinal));
        Assert.NotEqual(TakenKind.Deed, street.DayUniforms!.TakenFor(Night.Guard, "player", street.Played).Kind);

        // 2b. Save and reload BEFORE completing any transfer: initial 14 bread remain, pack empty, zero "stole" deeds.
        stage.Reload();
        street = Fresh(stage);
        Assert.True(street.Contents.TryGet("stall", out stall));
        Assert.Equal(14ul, stall.Lots.Single().Count);
        Assert.Equal("nothing", street.Carries(street.Player));
        IReadOnlyList<Learned> afterPreReload = street.DayKnowledge!.Of(Night.Guard, street.Played);
        Assert.Contains(afterPreReload, l => l.Account.What.Contains("reached for", StringComparison.Ordinal));
        Assert.Contains(afterPreReload, l => l.Account.What.Contains("fumbled at", StringComparison.Ordinal));
        Assert.DoesNotContain(afterPreReload, l => l.Account.What.Contains("stole", StringComparison.Ordinal));
        Assert.NotEqual(TakenKind.Deed, street.DayUniforms!.TakenFor(Night.Guard, "player", street.Played).Kind);

        // 3. Complete stealing 6 loaves, then save and reload: exact counts, marks, single "stole" deed, zero duplicates.
        StandAt(stage, StreetMap.AtStall, StreetMap.Stall.Centre);
        Assert.Null(street.Uses.Begin(street.Player, "stall", "take", new Portion(stall.Lots[0], 6)));
        Advance(stage, 40);
        Assert.Equal(8ul, stall.Lots.Single().Count);
        Assert.Equal("6 bread", street.Carries(street.Player));
        Assert.Equal(new Mark(StreetOwners.Shop, Leave.No), street.Whose.MarkOf(PlayerPack(street).Lots.Single(l => l.Item == StreetGoods.Bread.Id)));
        Assert.Equal(1, street.DayKnowledge.Of(Night.Guard, street.Played).Count(l => l.Account.What.Contains("stole", StringComparison.Ordinal)));
        long happenedBeforeReload = street.Happened;
        int guardEntriesBeforeReload = street.DayKnowledge.Of(Night.Guard, street.Played).Count;

        stage.Reload();
        street = Fresh(stage);
        Assert.True(street.Contents.TryGet("stall", out stall));
        Assert.Equal(8ul, stall.Lots.Single().Count);
        Assert.Equal("6 bread", street.Carries(street.Player));
        Assert.Equal(new Mark(StreetOwners.Shop, Leave.No), street.Whose.MarkOf(PlayerPack(street).Lots.Single(l => l.Item == StreetGoods.Bread.Id)));
        Assert.Equal(1, street.DayKnowledge!.Of(Night.Guard, street.Played).Count(l => l.Account.What.Contains("stole", StringComparison.Ordinal)));
        List<Happening> afterReload = [];
        street.HappenedSince(happenedBeforeReload, afterReload);
        Assert.DoesNotContain(afterReload, h => h.By == "player" || h.Who == "player");
        Assert.Equal(guardEntriesBeforeReload, street.DayKnowledge.Of(Night.Guard, street.Played).Count);
        Assert.Equal(Attitude.Hostile, street.DayUniforms!.TakenFor(Night.Guard, "player", street.Played).Attitude);

        // 4. Put 2 stolen loaves back into the stall in front of the watchman -> mark clears and watchman records "returned" (Neutral).
        StandAt(stage, StreetMap.AtStall, StreetMap.Stall.Centre);
        HoldsThings pack = PlayerPack(street);
        Assert.Null(street.Uses.Begin(street.Player, "stall", "put", new Portion(pack.Lots.Single(l => l.Item == StreetGoods.Bread.Id), 2)));
        Advance(stage, 5);
        Assert.Equal(10L, stall.Lots.Sum(l => (long)l.Count));
        Assert.All(stall.Lots, lot => Assert.Equal(Mark.None, street.Whose.MarkOf(lot)));
        TakenAs guardAfterReturn = street.DayUniforms.TakenFor(Night.Guard, "player", street.Played);
        Assert.Equal(TakenKind.Deed, guardAfterReturn.Kind);
        Assert.Equal(Attitude.Neutral, guardAfterReturn.Attitude);
        Assert.Contains("returned", guardAfterReturn.Learned!.Account.What);

        // 5. Give the remaining 4 stolen loaves back to the keeper -> pack empty, keeper records "returned" (Neutral).
        StandAt(stage, StreetMap.AtCounter, StreetMap.Counter + Vector3.UnitY);
        Assert.Null(stage.Ask(new("give", "keeper")));
        Assert.Equal("nothing", street.Carries(street.Player));
        TakenAs keeperAfterGive = street.DayUniforms.TakenFor("keeper", "player", street.Played);
        Assert.Equal(TakenKind.Deed, keeperAfterGive.Kind);
        Assert.Equal(Attitude.Neutral, keeperAfterGive.Attitude);

        // 6. Carrying off an inn crate past the boundary in front of the watchman triggers "carried off" once (even across reload).
        StandAt(stage, new(-2.2f, 0, 7.6f), StreetMap.CrateUpper.Centre);
        Assert.Null(stage.Ask(new("lift", Crossroads.Street.Street.CrateUpperId)));
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);
        // Move crate around near the inn doorway (<= 3.5 m) -> nobody's loss yet.
        stage.Player.Place(new(-1.5f, .02f, 6.8f), 90f, onFloor: true);
        stage.Look();
        Advance(stage, 10);
        Assert.DoesNotContain(street.DayKnowledge.Of(Night.Guard, street.Played), l => l.Account.What.Contains("carried off", StringComparison.Ordinal));

        // Carry it across the street into the watchman's sight past 3.5 m -> watchman calls out "Put that back!" and records "carried off".
        for (int i = 0; i < 60; i++)
        {
            float x = float.Lerp(-1.5f, 4.8f, (i + 1) / 60f);
            float z = float.Lerp(6.8f, 5.2f, (i + 1) / 60f);
            stage.Player.Place(new(x, .02f, z), 0f, onFloor: true);
            stage.Look();
            stage.Step(default, Step);
        }
        Assert.Contains("Put that back!", street.LastSaid);
        int carryOffCount = street.DayKnowledge.Of(Night.Guard, street.Played).Count(l => l.Account.What.Contains("carried off", StringComparison.Ordinal));
        Assert.Equal(1, carryOffCount);

        // Save and reload while still holding the carried-off crate -> NO duplicate carry-off witness!
        stage.Reload();
        street = ((StreetScene)stage.Scene).Street;
        stage.Player.Place(new(5.1f, .02f, 5.2f), 0f, onFloor: true);
        stage.Look();
        Advance(stage, 10);
        Assert.Equal(1, street.DayKnowledge!.Of(Night.Guard, street.Played).Count(l => l.Account.What.Contains("carried off", StringComparison.Ordinal)));
        Assert.Empty(street.Warned);
    });

    private static void Play(Action<Stage> run) => Loaded.Play("street", run);

    private static Crossroads.Street.Street Fresh(Stage stage)
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        // Hold keeper and neighbour in place so daytime patrols never accidentally wander into witness checks.
        foreach (string name in (ReadOnlySpan<string>)["keeper", "neighbour", "fox"])
            if (street.Roster.TryGet(street.Of(name), out Actor? actor) && actor.Has<IMind>()) actor.Remove<IMind>();
        Advance(stage, 5);
        return street;
    }

    private static HoldsThings PlayerPack(Crossroads.Street.Street street) =>
        street.Roster.TryGet(street.Player, out Actor? you) && Contents.PackOf(you) is HoldsThings pack
            ? pack
            : throw new InvalidOperationException("No player pack.");

    private static void StandAt(Stage stage, Vector3 at, Vector3 looks)
    {
        stage.Player.Place(at with { Y = .02f }, 0, onFloor: true);
        stage.Step(default, Step);
        stage.Player.LookAt(looks);
        stage.Look();
    }

    private static void Advance(Stage stage, int steps)
    {
        for (int i = 0; i < steps; i++) stage.Step(default, Step);
    }
}
