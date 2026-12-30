using System.Numerics;
using System.Text;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Towns;
using Crossroads.Trade;
using Crossroads.Wagon;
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
    /// Full wagon meeting played solely through the unified radial (Q, E, 1–8, arrows, Escape, mouse intents) with zero typing:
    /// watch -> set out -> travel on -> prompt names Q and opens straight on Meet it / Pass -> meet -> halt wagon ->
    /// hold E on wagon, point at Look inside, let go -> take 6 grain via Number… (starts at half = 7) -> let wagon go -> travel on.
    /// </summary>
    [Fact]
    public void Whole_wagon_meeting_is_played_through_the_radial_without_typing() => Loaded.InTheWindow("wagon", (product, window) =>
    {
        Stage stage = product.Stage;
        WagonScene wagon = (WagonScene)stage.Scene;
        CommandRing ring = stage.Quick!.Commands;
        stage.Play.Waits = false;
        window.Update(3);

        // 1. Open Q -> Meeting (slot 7 -> Digit8) -> Watch for wagon (slot 2 -> Digit3).
        TapKey(window, KeyboardControl.KeyQ);
        window.Update(1);
        Assert.True(ring.IsOpen);
        Assert.Equal("Wagon", ring.Shown()[1]?.Words);
        Assert.Equal("Meeting", ring.Shown()[7]?.Words);

        TapKey(window, KeyboardControl.Digit8);
        window.Update(1);
        Assert.Equal("Meeting", ring.Title);
        // No offer open yet: Meet it (0) and Pass (1) stay empty, Watch for wagon sits at slot 2 (Digit3).
        Assert.Null(ring.Shown()[0]);
        Assert.Null(ring.Shown()[1]);
        Assert.Equal("Watch for wagon", ring.Shown()[2]?.Words);
        TapKey(window, KeyboardControl.Digit3);
        window.Update(1);
        Assert.False(ring.IsOpen);
        Assert.True(wagon.Game.MeetingSetup.Enabled);

        // 2. Open Q -> Wagon (Digit2) -> Travel (Digit1) -> Set out forward (Digit1).
        TapKey(window, KeyboardControl.KeyQ);
        TapKey(window, KeyboardControl.Digit2);
        Assert.Equal("Wagon", ring.Title);
        Assert.Equal("Travel", ring.Shown()[0]?.Words);
        // Take (slot 1) is empty until the wagon is searched; Rest stays at 2 and Shoot at 3.
        Assert.Null(ring.Shown()[1]);
        Assert.Equal("Rest", ring.Shown()[2]?.Words);
        Assert.Equal("Shoot", ring.Shown()[3]?.Words);

        TapKey(window, KeyboardControl.Digit1);
        Assert.Equal("Travel", ring.Title);
        // 9 declared choices -> slot 7 is "More" even while only Forward & Back apply!
        Assert.Equal("Set out forward", ring.Shown()[0]?.Words);
        Assert.Equal("Set out back", ring.Shown()[1]?.Words);
        Assert.Null(ring.Shown()[2]);
        Assert.Equal("More", ring.Shown()[7]?.Words);

        TapKey(window, KeyboardControl.Digit1);
        window.Update(2);
        Assert.True(wagon.Game.Travel.IsActive);

        // 3. Advance travel via Q -> Wagon -> Travel -> Travel on (slot 2 -> Digit3) until the wagon enters meeting range.
        TapKey(window, KeyboardControl.KeyQ);
        TapKey(window, KeyboardControl.Digit2);
        TapKey(window, KeyboardControl.Digit1);
        Assert.Null(ring.Shown()[0]);
        Assert.Equal("Travel on", ring.Shown()[2]?.Words);
        TapKey(window, KeyboardControl.Digit3);
        window.Update(2);
        Assert.NotNull(wagon.Game.Meetings.Offer);

        // 4. Open question is one press away: prompt names Q, and pressing Q opens straight onto Meeting (Meet it / Pass).
        Assert.Contains("Q", stage.PromptText);
        Assert.Contains("Meet the wagon or pass", stage.PromptText);
        TapKey(window, KeyboardControl.KeyQ);
        window.Update(1);
        Assert.True(ring.IsOpen);
        Assert.Equal("Meeting", ring.Title);
        Assert.Equal("Meet it", ring.Shown()[0]?.Words);
        Assert.Equal("Pass", ring.Shown()[1]?.Words);
        Assert.Null(ring.Shown()[2]);

        // Choose Meet it (Digit1) and wait for landing beside the wagon.
        TapKey(window, KeyboardControl.Digit1);
        for (int i = 0; i < 40 && wagon.Game.Travel.IsActive; i++) window.Update(1);
        Assert.False(wagon.Game.Travel.IsActive);
        Assert.Null(wagon.Game.Meetings.Offer);

        // 5. Halt the wagon via Q -> Meeting (Digit8) -> Halt wagon (Digit4).
        TapKey(window, KeyboardControl.KeyQ);
        TapKey(window, KeyboardControl.Digit8);
        Assert.Equal("Halt wagon", ring.Shown()[3]?.Words);
        TapKey(window, KeyboardControl.Digit4);
        window.Update(2);
        Assert.Equal(0d, wagon.Game.Way!.Speed);

        // 6. Stand beside the wagon, aim at it, hold E, point at Look inside (verb slot 1 = search), and let go in one movement!
        Assert.True(wagon.Game.Things.TryGet(WagonMap.Wagon, out Usable wagonThing));
        stage.Player.LookAt(wagonThing.Placed.At + Vector3.UnitY * .7f);
        window.Update(2);
        Assert.Equal(WagonMap.Wagon, stage.Hands!.Pointing.At?.Id);

        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        Assert.True(ring.IsOpen);
        Assert.Equal("Look inside", ring.Shown()[1]?.Words);
        Assert.Equal("Take", ring.Shown()[3]?.Words);
        Assert.Equal("Shove it", ring.Shown()[4]?.Words);
        // Point at slot 1 ("Look inside") while E is still down, then release E -> executes immediately!
        window.Send(Page("""{"act":"point","line":1,"words":"Look inside"}"""));
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Released });
        window.Update(2);
        Assert.False(ring.IsOpen);
        Assert.True(stage.Hands.Search!.IsOpen);
        Assert.Equal(WagonMap.Wagon, stage.Hands.Search.Showing);

        // 7. Close the pack screen, hold E on the wagon -> Take (verb slot 3 -> Digit4) -> Grain (Digit1) -> Number… (Digit4).
        TapKey(window, KeyboardControl.Escape);
        window.Update(1);
        Assert.False(stage.Hands.Search.IsOpen);

        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Released });
        Assert.True(ring.IsOpen);
        Assert.Equal("Take", ring.Shown()[3]?.Words);

        TapKey(window, KeyboardControl.Digit4);
        Assert.Equal("Take", ring.Title);
        Assert.Equal("Grain", ring.Shown()[0]?.Words);

        TapKey(window, KeyboardControl.Digit1);
        Assert.Equal("Take grain", ring.Title);
        Assert.Equal(["1", "Half (7)", "All (14)", "Number…"], ring.Shown().Select(one => one?.Words));

        // Open Number… (starts at half = 7), press Escape to step back to Amounts first, reopen, step to 6, confirm!
        TapKey(window, KeyboardControl.Digit4);
        Assert.NotNull(ring.Picking);
        Assert.Equal(7, ring.Picking!.Value);
        TapKey(window, KeyboardControl.Escape);
        Assert.Null(ring.Picking);
        Assert.True(ring.IsOpen);
        Assert.Equal("Take grain", ring.Title);

        TapKey(window, KeyboardControl.Digit4);
        TapKey(window, KeyboardControl.ArrowDown); // 7 -> 6
        Assert.Equal(6, ring.Picking!.Value);
        TapKey(window, KeyboardControl.KeyE);
        window.Update(2);
        Assert.False(ring.IsOpen);
        Assert.Equal(8ul, wagon.Game.OnTheWagon);

        // 8. Let wagon go via Q -> Meeting -> Let wagon go (Digit5), then set out & travel on!
        TapKey(window, KeyboardControl.KeyQ);
        TapKey(window, KeyboardControl.Digit8);
        Assert.Equal("Let wagon go", ring.Shown()[4]?.Words);
        TapKey(window, KeyboardControl.Digit5);
        window.Update(2);
        Assert.True(wagon.Game.Way.Speed > 0);

        TapKey(window, KeyboardControl.KeyQ);
        TapKey(window, KeyboardControl.Digit2);
        TapKey(window, KeyboardControl.Digit1);
        TapKey(window, KeyboardControl.Digit1); // Set out forward
        window.Update(2);
        Assert.True(wagon.Game.Travel.IsActive);
    });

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
