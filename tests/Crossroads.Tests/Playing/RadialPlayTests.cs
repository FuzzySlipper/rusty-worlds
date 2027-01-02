using System.Numerics;
using System.Text;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Towns;
using Crossroads.Trade;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Handling;
using RustyWorlds.Roads;

namespace Crossroads.Tests.Playing;

/// <summary>
/// End-to-end Crossroads checks for task #13199 (one easy radial):
/// playing the whole wagon meeting without typing (set out, meeting prompt + meet/pass, halt and let go, search via hold-E
/// radial, take sacks via 1/Half/All/Number…, travel on), plus an island villager and shelter chest via hold-E and amounts.
/// </summary>
public sealed class RadialPlayTests
{
    private static void TapKey(Window window, KeyboardControl key)
    {
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed });
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released });
    }

    private static void TapButton(Window window, ControllerButton button)
    {
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = InputEdge.Pressed });
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = InputEdge.Released });
    }

    private static ProductInputEvent Page(string json) => new()
    {
        Kind = InputEventKind.DirectProductPayload,
        ValueKind = InputValueKind.ProductPayload,
        Intent = Encoding.UTF8.GetBytes("worlds.commands"),
        PayloadContract = Encoding.UTF8.GetBytes("worlds.commands.v1"),
        PayloadData = Encoding.UTF8.GetBytes(json),
    };

    /// <summary>
    /// On the island, holding E on a villager opens the unified radial with Talk in fixed slot 0 (hold-point-let-go opens
    /// the conversation list cleanly), and holding E on the shelter chest opens with Look into the chest in fixed slot 1
    /// so items can be taken via the radial's 1/Half/All/Number… amounts.
    /// </summary>
    [Fact]
    public void Island_villager_and_chest_work_through_the_unified_radial_with_hold_point_let_go_and_amounts()
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = Loaded.Open(host, "island");
        host.Call(_ =>
        {
            window.GoOn();
            IslandScene island = (IslandScene)product.Stage.Scene;
            Assert.True(island.GoToVillage());
        });
        Loaded.Wait(host, () => product.Stage);
        string personName = "";
        host.Call(_ =>
        {
            window.GoOn();
            Stage stage = product.Stage;
            stage.Play.Waits = false;
            IslandScene island = (IslandScene)stage.Scene;
            TownLife life = island.Life;
            window.Update(10);
            Vector3[] offsets = [new(0, 0, 1.2f), new(0, 0, -1.2f), new(1.2f, 0, 0), new(-1.2f, 0, 0)];
            foreach (ActorId who in life.People.Where(who => life.Roster.Here.Contains(who) && life.Answers.IsUp(who) && !life.IsRunning(who) && life.Feelings.TurnsAway(who) is null))
            {
                string name = life.NameOf(who);
                Vector3 at = life.Roster.StandingOf(who).Feet;
                foreach (Vector3 offset in offsets)
                {
                    stage.Player.Place(at + offset, 0, onFloor: true);
                    stage.Player.LookAt(at + Vector3.UnitY * 1.1f);
                    window.Update(2);
                    if (stage.Hands!.Pointing.At?.Id == name) { personName = name; break; }
                }
                if (personName.Length > 0) break;
            }
            Assert.NotEqual("", personName);
        });
        Loaded.Wait(host, () => product.Stage);
        host.Call(_ =>
        {
            window.GoOn();
            Stage stage = product.Stage;
            stage.Play.Waits = false;
            IslandScene island = (IslandScene)stage.Scene;
            CommandRing ring = stage.Quick!.Commands;
            ActorId target = island.Life.Answers.Find(personName)!.Value;
            stage.Player.LookAt(island.Life.Roster.StandingOf(target).Feet + Vector3.UnitY * 1.1f);
            window.Update(2);

            // Hold E -> villager radial keeps conversation topics in the talk list (only Talk on the radial at fixed slot 0).
            // Point at Talk -> release E -> opens the conversation list in one movement!
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Pressed });
            for (int i = 0; i < 30; i++) window.Send();
            Assert.True(ring.IsOpen);
            Assert.Equal(["Talk"], ring.Shown().Where(one => one is not null).Select(one => one!.Value.Words));
            string talkWords = ring.Shown()[0]!.Value.Words;
            Assert.Contains("Talk", talkWords);
            window.Send(Page($"{{\"act\":\"point\",\"line\":0,\"words\":\"{talkWords}\"}}"));
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Released });
            window.Update(2);
            Assert.False(ring.IsOpen);
            Assert.True(stage.Talking!.IsOpen);
            TapKey(window, KeyboardControl.Escape);
            window.Update(1);
            Assert.False(stage.Talking.IsOpen);

            // Now move to the shelter chest on the island (`land.go chest`).
            Assert.True(island.GoToLand(Countryside.Chest));
        });
        Loaded.Wait(host, () => product.Stage);
        host.Call(_ =>
        {
            window.GoOn();
            using (product)
            {
                Stage stage = product.Stage;
                CommandRing ring = stage.Quick!.Commands;
                window.Update(4);
                Assert.NotNull(stage.Hands!.Pointing.At);

                // Hold controller X (Button2) -> open radial -> Look into the chest sits at fixed search verb slot 1,
                // and Take sits at fixed take verb slot 3! Release without pointing stays open on slot 1; confirm with A to look inside.
                window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Pressed });
                for (int i = 0; i < 30; i++) window.Send();
                Assert.True(ring.IsOpen);
                Assert.Equal(1, ring.Pointed);
                Assert.Contains("chest", ring.Shown()[1]?.Words ?? "", StringComparison.OrdinalIgnoreCase);
                Assert.Equal("Take", ring.Shown()[3]?.Words);
                window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Released });
                window.Update(1);
                Assert.True(ring.IsOpen); // Released without pointing -> stays open!
                TapButton(window, ControllerButton.Button0);
                window.Update(2);
                Assert.False(ring.IsOpen);
                Assert.True(stage.Hands.Search!.IsOpen);
                Assert.NotEmpty(stage.Hands.Search.Inside);

                // Close pack screen, then hold X on the chest -> pick Take (slot 3) -> take 1 of the first item via radial!
                ulong beforeTotal = (ulong)stage.Hands.Search.Inside.Sum(one => (long)one.Lot.Count);
                bool multi = stage.Hands.Search.Inside[0].Lot.Count > 1;
                TapButton(window, ControllerButton.Button1);
                window.Update(1);
                Assert.False(stage.Hands.Search.IsOpen);

                window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Pressed });
                for (int i = 0; i < 30; i++) window.Send();
                window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Released });
                Assert.Equal("Take", ring.Shown()[3]?.Words);
                TapKey(window, KeyboardControl.Digit4); // Take
                Assert.Equal("Take", ring.Title);
                TapKey(window, KeyboardControl.Digit1); // First item
                if (multi)
                {
                    Assert.Equal("1", ring.Shown()[0]?.Words);
                    TapKey(window, KeyboardControl.Digit1);
                }
                Assert.False(ring.IsOpen, $"Radial stayed open: title={ring.Title}, refused={stage.Refused?.Why}");
                window.Update(60);
                // Re-search chest to confirm total decreased by 1.
                TapKey(window, KeyboardControl.KeyE);
                window.Update(10);
                Assert.True(stage.Hands.Search.IsOpen, $"Search did not reopen: showing={stage.Hands.Key.Showing}, ring={ring.IsOpen}, pointing={stage.Hands.Pointing.At?.Id}, refused={stage.Refused?.Why}");
                ulong afterTotal = (ulong)stage.Hands.Search.Inside.Sum(one => (long)one.Lot.Count);
                Assert.Equal(beforeTotal - 1, afterTotal);
            }
        });
    }

    /// <summary>
    /// In the street, identical split stacks in a barrel merge into one summed Take entry (20 apples -> Half 10 / All 20),
    /// an open chest with distinct items lists each by name (Bread, Apple, Coin, All), and a minded hold-to-confirm hint
    /// stays in the radial rather than duplicating into the lower-left text log.
    /// </summary>
    [Fact]
    public void Street_barrel_merges_identical_stacks_chest_lists_distinct_items_and_hold_hint_stays_in_ring() => Loaded.InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        CommandRing ring = stage.Quick!.Commands;
        stage.Play.Waits = false;
        window.Update(4);

        // 1. Open the shop's barrel (20 apples split across two 10-stacks) -> Take merges them into one Apple entry (Half 10, All 20).
        stage.Player.Place(Crossroads.Street.StreetMap.AtBarrel with { Y = .02f }, 0);
        window.Update(10);
        stage.Player.LookAt(Crossroads.Street.StreetMap.Barrel.Centre);
        window.Update(2);
        Assert.Null(stage.Ask(new("open", "barrel")));
        window.Update(30);
        stage.Hands!.Search!.Close();
        window.Update(2);

        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Released });
        Assert.True(ring.IsOpen);
        TapKey(window, KeyboardControl.Digit4); // Steal
        Assert.Equal("Steal", ring.Title);
        Assert.Equal(["Apple"], ring.Shown().Where(one => one is not null).Select(one => one!.Value.Words));
        TapKey(window, KeyboardControl.Digit1); // Apple
        Assert.Equal(["1", "Half (10)", "All (20)", "Number…"], ring.Shown().Select(one => one?.Words));
        TapKey(window, KeyboardControl.Escape); // Back to Take

        // 1b. Keeper shuts the barrel while Take is open: radial steps back to Barrel and says "The keeper has shut it."
        Crossroads.Street.Street street = ((Crossroads.Street.StreetScene)stage.Scene).Street;
        Assert.Null(street.Uses.Begin(street.Of("keeper"), "barrel", "shut"));
        window.Update(2);
        Assert.Equal("Barrel", ring.Title);
        Assert.Equal("The keeper has shut it.", stage.Refused?.Why);
        Assert.Equal("Open", ring.Shown()[2]?.Words);
        TapKey(window, KeyboardControl.Escape);
        Assert.False(ring.IsOpen);

        // 2. Neighbour's chest: tapping minded Open shows HoldForIt inside the ring without duplicating it into TextLog.
        stage.Player.Place(Crossroads.Street.StreetMap.AtChest with { Y = .02f }, 0);
        window.Update(10);
        stage.Player.LookAt(Crossroads.Street.StreetMap.Chest.Centre);
        window.Update(2);
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Released });
        Assert.True(ring.IsOpen);
        TapKey(window, KeyboardControl.Digit3); // Tap minded Open -> refuses with HoldForIt
        window.Update(2);
        Assert.Equal(ring.HoldForIt, stage.Refused?.Why);
        Assert.DoesNotContain(product.TextLog.Read(), one => one.Text == ring.HoldForIt);

        // 3. Open the chest (two asks: warning then open) -> Steal lists all three distinct items + All,
        //    and minded Number… reports Verb="Take", Title="Steal apple", and "Hold Enter: confirm." in the help line.
        TapKey(window, KeyboardControl.Escape);
        Assert.Null(stage.Ask(new("open", "chest")));
        Assert.Null(stage.Ask(new("open", "chest")));
        window.Update(30);
        stage.Hands.Search.Close();
        window.Update(2);
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Released });
        TapKey(window, KeyboardControl.Digit4); // Steal
        Assert.Equal(["Apple", "Bread", "Coin", "All"], ring.Shown().Where(one => one is not null).Select(one => one!.Value.Words));
        TapKey(window, KeyboardControl.Digit1); // Apple -> amounts
        TapKey(window, KeyboardControl.Digit4); // Number…
        Assert.NotNull(ring.Picking);
        Assert.Equal("Take", ring.Picking!.Verb);
        Assert.Equal("Steal apple", ring.Picking.Title);
        Assert.True(ring.Picking.Minded);
        Assert.Contains("Hold Enter: confirm.", stage.Quick.KeysHelp);
    });
}
