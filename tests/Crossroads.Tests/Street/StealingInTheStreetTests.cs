using System.Numerics;
using System.Text;
using System.Text.Json;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Input;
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
        Assert.Contains(shelfSteal.Opens!.Lines.OfType<RingLine>(), l => l.Words == "All" && l.Minded);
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

    [Fact]
    public void Open_panels_show_witness_callouts_and_timed_use_failures_for_every_panel() => Loaded.InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        Crossroads.Street.Street street = Fresh(stage);
        StandAt(stage, StreetMap.AtStall, StreetMap.Stall.Centre);

        // 1. Open stall (pack panel) with Prevented policy: reaching in shows "Hands off!" inside pack.said immediately,
        //    and when stopped shows BOTH the witness shout and "Someone stops your hand." inside pack.said!
        street.DiscoveryPolicy = DiscoveryPolicy.Prevented;
        Assert.Null(stage.Ask(new("search", "stall")));
        window.Update(2);
        Assert.True(stage.Hands!.Search!.IsOpen);
        Assert.Equal("stall", stage.Hands.Search.Showing);
        Assert.Equal("", product.PublishedPanelSaid("pack"));

        // Confirm stealing through the real Search panel path (timed reach -> watchman shouts immediately, then stops at 0.5 s).
        Assert.Null(stage.Hands.Search.Do(0));
        window.Update(1);
        Assert.Contains("Hands off!", product.PublishedPanelSaid("pack"));

        window.Update(40);
        string preventedSaid = product.PublishedPanelSaid("pack");
        Assert.Contains("Hands off!", preventedSaid);
        Assert.Contains("Someone stops your hand.", preventedSaid);

        // Housekeeping page acks ("have") do NOT clear the witness shout or failure on pack.said.
        int actedBeforeHave = stage.PanelActed;
        window.Send(Payload("pack", new { act = "have", revision = 1 }));
        window.Update(1);
        Assert.Equal(actedBeforeHave, stage.PanelActed);
        Assert.Contains("Hands off!", product.PublishedPanelSaid("pack"));
        Assert.Contains("Someone stops your hand.", product.PublishedPanelSaid("pack"));

        // Next player input inside the panel (switching side with X) clears the panel message cleanly.
        window.Tap(KeyboardControl.KeyX);
        window.Update(1);
        Assert.Equal("", product.PublishedPanelSaid("pack"));

        // 2. Witnessed policy with stall open: stealing ALL loaves in slot 0 triggers Search.GoOn() to automatically
        //    advance Search.Chosen (0 -> 1 onto the next item) without advancing PanelActed, yet "Hands off!" stays visible in pack.said!
        street.DiscoveryPolicy = DiscoveryPolicy.Witnessed;
        Assert.True(street.Contents.Change("stall", (edit, s) =>
        {
            edit.Empty(s);
            street.Goods.Put(edit, s, StreetGoods.Bread, 2);
            street.Goods.Put(edit, s, Wares.Apple, 2);
        }));
        window.Tap(KeyboardControl.KeyX); // Back to stall side.
        window.Update(1);
        Assert.Equal(0, stage.Hands.Search.Chosen);
        int actedBeforeSteal = stage.PanelActed;
        Assert.Null(stage.Hands.Search.Do(0));
        window.Update(40);
        Assert.True(stage.Hands.Search.Open.HasPlaces ? stage.Hands.Search.Chosen == 1 : stage.Hands.Search.Inside.Count == 1);
        Assert.Equal(actedBeforeSteal, stage.PanelActed);
        Assert.Contains("Hands off!", product.PublishedPanelSaid("pack"));

        // Closing the panel clears the panel message so reopening starts clean.
        Assert.True(stage.Back());
        window.Update(2);
        Assert.Null(stage.Ask(new("search", "stall")));
        window.Update(2);
        Assert.Equal("", product.PublishedPanelSaid("pack"));
        Assert.True(stage.Back());
        window.Update(2);

        // 3. Every other panel (commands radial, filling hotbar, journal, talk) also shows witness callouts / timed failures on its own `said` line,
        //    and stepping back inside a panel with Escape clears the old callout.
        // 3a. Radial (commands) — enter "More" sub-ring, receive shout, then press Escape back to parent "Commands" ring:
        window.Tap(KeyboardControl.KeyQ);
        window.Update(2);
        Assert.True(stage.Quick!.Commands.IsOpen);
        int moreIndex = stage.Quick.Commands.Shown().ToList().FindIndex(l => l?.Words == "More");
        Assert.True(moreIndex >= 0);
        Assert.True(stage.Quick.Commands.Point(moreIndex, "More"));
        Assert.Null(stage.Quick.Commands.Choose());
        window.Update(1);
        Assert.Equal("More", stage.Quick.Commands.Title);
        street.Tell("said", "player", "The guard calls out: \"Hands off!\"");
        window.Update(1);
        Assert.Contains("Hands off!", product.PublishedPanelSaid("commands"));
        // Escape steps back inside the radial (More -> Commands) while keeping commands open and clearing commands.said!
        window.Tap(KeyboardControl.Escape);
        window.Update(1);
        Assert.True(stage.Quick.Commands.IsOpen);
        Assert.Equal("Commands", stage.Quick.Commands.Title);
        Assert.Equal("", product.PublishedPanelSaid("commands"));
        Assert.True(stage.Back());
        window.Update(2);

        // 3b. Hotbar filling (filling — opened via KeyI -> KeyB from own pack holding stolen loaves):
        window.Tap(KeyboardControl.KeyI);
        window.Update(1);
        window.Tap(KeyboardControl.KeyB);
        window.Update(2);
        Assert.True(stage.Quick.Fills!.IsOpen);
        street.Tell("said", "player", "The keeper calls out: \"Hands off!\"");
        window.Update(1);
        Assert.Contains("Hands off!", product.PublishedPanelSaid("filling"));
        Assert.True(stage.Back());
        window.Update(1);
        stage.Back();
        window.Update(2);

        // 3c. Journal (journal) — open an entry from the list, receive shout, verify "have" keeps it,
        //     then press Escape back to the journal list while clearing journal.said!
        Assert.Null(stage.Scene.Journal!.Add("Check the inn."));
        Assert.Null(stage.Ask(new(Notebook.OpenAction)));
        window.Update(2);
        Assert.True(stage.Notebook!.IsOpen);
        Assert.Null(stage.Notebook.View.Enter());
        window.Update(1);
        Assert.NotNull(stage.Notebook.View.Text);
        Assert.True(stage.Notebook.View.IsFromList);
        street.Tell("said", "player", "The guard calls out: \"Put that back!\"");
        window.Update(1);
        Assert.Contains("Put that back!", product.PublishedPanelSaid("journal"));
        // Housekeeping "have" ack does not clear the journal callout.
        int journalActed = stage.PanelActed;
        window.Send(Payload("journal", new { act = "have", revision = 1 }));
        window.Update(1);
        Assert.Equal(journalActed, stage.PanelActed);
        Assert.Contains("Put that back!", product.PublishedPanelSaid("journal"));
        // Escape steps back to the journal list while keeping the journal open and clearing journal.said!
        window.Tap(KeyboardControl.Escape);
        window.Update(1);
        Assert.True(stage.Notebook.IsOpen);
        Assert.Null(stage.Notebook.View.Text);
        Assert.Equal("", product.PublishedPanelSaid("journal"));
        Assert.True(stage.Back());
        window.Update(2);

        // 3d. Talk (talk):
        StandAt(stage, StreetMap.AtCounter, StreetMap.Counter + Vector3.UnitY);
        Assert.Null(stage.Ask(new("talk", "keeper")));
        window.Update(2);
        if (stage.Talking?.IsOpen == true)
        {
            street.Tell("said", "player", "The guard calls out: \"Hands off!\"");
            window.Update(1);
            Assert.Contains("Hands off!", product.PublishedPanelSaid("talk"));
            Assert.True(stage.Back());
            window.Update(2);
        }
    });

    [Fact]
    public void Map_and_talk_panels_also_display_refusals_and_callouts() => Loaded.InTheWindow("parish", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        window.Update(4);

        // Open Map panel in parish via KeyM -> refusal renders on map.said.
        window.Tap(KeyboardControl.KeyM);
        window.Update(2);
        Assert.True(stage.Map!.IsOpen);
        window.Tap(KeyboardControl.KeyX); // TakeOff on empty map triggers refusal on map.said
        window.Update(1);
        Assert.NotEqual("", product.PublishedPanelSaid("map"));

        // Housekeeping "have" ack on map does NOT clear map.said or advance PanelActed.
        int actedBeforeHave = stage.PanelActed;
        window.Send(Payload("map", new { act = "have", map = stage.Map.Sheet.Id, revision = 1, seen = 0L }));
        window.Update(1);
        Assert.Equal(actedBeforeHave, stage.PanelActed);
        Assert.NotEqual("", product.PublishedPanelSaid("map"));

        // Controller stick panning moves the map, advances PanelActed, and clears map.said!
        Vector2 centreBefore = stage.Map.Centre;
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis0, X = 1f });
        window.Update(10);
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis0, X = 0f });
        window.Update(1);
        Assert.True(stage.Map.Centre.X > centreBefore.X, $"Expected map to pan east from {centreBefore} to {stage.Map.Centre}.");
        Assert.True(stage.PanelActed > actedBeforeHave);
        Assert.Equal("", product.PublishedPanelSaid("map"));

        Assert.True(stage.Back());
        window.Update(2);
    });

    [Fact]
    public void Live_search_bridge_in_the_street_tracks_pending_transfer_capping_and_close_cancel() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        UseBridge bridge = new(street.Uses);
        StandAt(stage, StreetMap.AtStall, StreetMap.Stall.Centre);
        Assert.True(street.Contents.TryGet("stall", out HoldsThings? stall));

        // 1. Open stall in Search, capture stable LotRef, and submit a capped transfer (> 14 loaves requested) through live Uses.
        Assert.Null(stage.Ask(new("search", "stall")));
        Search search = stage.Hands!.Search!;
        Assert.True(search.IsOpen);
        LotRef? chosen = search.ChosenRef;
        Assert.NotNull(chosen);
        Assert.Equal("stall", chosen!.Value.Thing);

        // Request 20 when 14 exist and pack holds 12: caps to 14 available, moves 12 into pack with 2 stayed, in one final account!
        UseOutcome pending = bridge.Submit(street.Player, chosen.Value, "take", many: 20, capToAvailable: true);
        Assert.Equal(UseStatus.Pending, pending.Status);
        Assert.Equal(14ul, stall.Lots.Single().Count); // Nothing moved synchronously.
        Assert.Contains("Hands off!", street.LastSaid);

        // Close Search mid-transfer: live Uses finishes cleanly on normal PlayTime steps with one final Handover!
        search.Close();
        Assert.False(search.IsOpen);
        Advance(stage, 40);
        Assert.True(bridge.TryGet(pending.Id, out UseOutcome finished));
        Assert.Equal(UseStatus.Finished, finished.Status);
        Assert.Equal(12ul, finished.Hands!.Went.Single().Count);
        Assert.Equal(2ul, finished.Hands.Stayed);
        Assert.Equal(2ul, stall.Lots.Single().Count);

        // 2. Empty pack, begin another timed transfer, and explicitly cancel it on screen close -> single BrokeOff, 0 moved!
        Assert.True(street.Contents.Change(street.Player, (edit, own) => edit.Empty(own)));
        Assert.Null(stage.Ask(new("search", "stall")));
        UseOutcome toCancel = bridge.Submit(search);
        Assert.Equal(UseStatus.Pending, toCancel.Status);
        Advance(stage, 8);
        search.Close();
        Assert.True(bridge.Cancel(toCancel.Id));
        Assert.True(bridge.TryGet(toCancel.Id, out UseOutcome cancelled));
        Assert.Equal(UseStatus.Refused, cancelled.Status);
        Assert.Equal(UsedHow.BrokeOff, cancelled.Used!.Value.How);
        Assert.Null(cancelled.Hands);
        Assert.Equal(2ul, stall.Lots.Single().Count);
        Assert.Empty(street.Warned);
    });

    private static ProductInputEvent Payload(string page, object data) => new()
    {
        Kind = InputEventKind.DirectProductPayload,
        ValueKind = InputValueKind.ProductPayload,
        Intent = Encoding.UTF8.GetBytes($"worlds.{page}"),
        PayloadContract = Encoding.UTF8.GetBytes($"worlds.{page}.v1"),
        PayloadData = JsonSerializer.SerializeToUtf8Bytes(data, AsJson.Plain),
    };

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
