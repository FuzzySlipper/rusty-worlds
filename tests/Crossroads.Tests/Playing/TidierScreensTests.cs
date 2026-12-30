using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Island;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Time;

namespace Crossroads.Tests.Playing;

/// <summary>
/// End-to-end Crossroads checks for all four parts of task #13150:
/// Escape/controller Back across every scene, live help in the developer menu with none over the picture,
/// the always-present lower-left text &amp; input panel without <c>--live-debug</c>, and easier talking + interactive use menu.
/// </summary>
public sealed class TidierScreensTests
{
    public static TheoryData<string> EveryScene => new(SceneList.All.Select(scene => scene.Name));

    private static ProductInputEvent Intent(string name, string contract, string json) => new()
    {
        Kind = InputEventKind.DirectProductPayload,
        ValueKind = InputValueKind.ProductPayload,
        Intent = Encoding.UTF8.GetBytes(name),
        PayloadContract = Encoding.UTF8.GetBytes(contract),
        PayloadData = Encoding.UTF8.GetBytes(json),
    };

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

    /// <summary>
    /// In every scene in Crossroads, Escape and controller Back take one step back at a time through whatever is open
    /// (typing line, command ring + sub-ring, hotbar filling, pack, map + writing mark, journal + reading, ring look-from-above),
    /// and leave Escape free for the Engine's options menu only when nothing is open.
    /// </summary>
    [Theory]
    [MemberData(nameof(EveryScene))]
    public void Escape_and_controller_Back_step_back_one_layer_at_a_time_in_every_scene(string scene) => Loaded.InTheWindow(scene, (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(3);

        // Nothing open at start: Back returns false so Escape is free for the Engine's options menu.
        Assert.Null(stage.Opened);
        Assert.False(product.Back());

        // Lower-left typing line opens and closes via worlds.words intent without --live-debug.
        window.Send(Intent("worlds.words", "worlds.words.v1", """{"act":"open"}"""));
        Assert.True(product.Console.IsOpen);
        window.Send(Intent("worlds.words", "worlds.words.v1", """{"act":"back"}"""));
        Assert.False(product.Console.IsOpen);
        Assert.False(product.Back());

        // Command ring: main ring -> "More" sub-ring -> Escape steps back to main ring -> Escape closes ring.
        if (stage.Quick is { } quick)
        {
            quick.Commands.Open();
            IReadOnlyList<RustyWorlds.Commands.ShownLine?> shown = quick.Commands.Shown();
            int more = -1;
            string moreWords = "";
            for (int i = 0; i < shown.Count; i++)
                if (shown[i] is { Asks: null, WhyNot: null } entry) { more = i; moreWords = entry.Words; break; }
            Assert.True(more >= 0, $"{scene} command ring has no sub-ring.");
            Assert.True(quick.Commands.Point(more, moreWords));
            Assert.Null(quick.Commands.Choose());
            string subTitle = quick.Commands.Title;
            Assert.NotEqual("Commands", subTitle);
            window.Update(1);

            TapKey(window, KeyboardControl.Escape);
            Assert.True(quick.Commands.IsOpen);
            Assert.Equal("Commands", quick.Commands.Title);

            TapKey(window, KeyboardControl.Escape);
            Assert.False(quick.Commands.IsOpen);
            Assert.False(product.Back());

            // Same with controller Back (Button1).
            quick.Commands.Open();
            Assert.True(quick.Commands.Point(more, moreWords));
            Assert.Null(quick.Commands.Choose());
            window.Update(1);
            TapButton(window, ControllerButton.Button1);
            Assert.True(quick.Commands.IsOpen);
            Assert.Equal("Commands", quick.Commands.Title);
            TapButton(window, ControllerButton.Button1);
            Assert.False(quick.Commands.IsOpen);
        }

        // Hotbar filling (where present).
        if (stage.Quick?.Fills is { } fills)
        {
            fills.Open();
            window.Update(1);
            TapKey(window, KeyboardControl.Escape);
            Assert.False(fills.IsOpen);

            fills.Open();
            window.Update(1);
            TapButton(window, ControllerButton.Button1);
            Assert.False(fills.IsOpen);
        }

        // Pack (where present).
        if (stage.Hands?.Search is { } search)
        {
            Assert.Null(stage.Ask(new("pack")));
            Assert.True(search.IsOpen);
            window.Update(1);
            TapKey(window, KeyboardControl.Escape);
            Assert.False(search.IsOpen);

            Assert.Null(stage.Ask(new("pack")));
            Assert.True(search.IsOpen);
            window.Update(1);
            TapButton(window, ControllerButton.Button1);
            Assert.False(search.IsOpen);
        }

        // Map + writing a mark (where present): first Escape leaves writing, second closes map.
        if (stage.Map is { } map)
        {
            map.Open();
            Assert.Null(map.Mark());
            Assert.True(map.IsWriting);
            window.Update(1);

            TapKey(window, KeyboardControl.Escape);
            Assert.True(map.IsOpen);
            Assert.False(map.IsWriting);

            TapKey(window, KeyboardControl.Escape);
            Assert.False(map.IsOpen);

            // Same via controller Back.
            map.Open();
            Assert.Null(map.Mark());
            window.Update(1);
            TapButton(window, ControllerButton.Button1);
            Assert.True(map.IsOpen);
            Assert.False(map.IsWriting);
            TapButton(window, ControllerButton.Button1);
            Assert.False(map.IsOpen);
        }

        // Journal + writing a note (where present): first Escape leaves writing, second closes journal.
        if (stage.Notebook is { } notebook)
        {
            notebook.View.Open();
            Assert.Null(notebook.View.Write());
            Assert.True(notebook.View.IsWriting);
            window.Update(1);

            TapKey(window, KeyboardControl.Escape);
            Assert.True(notebook.View.IsOpen);
            Assert.False(notebook.View.IsWriting);

            TapKey(window, KeyboardControl.Escape);
            Assert.False(notebook.View.IsOpen);

            // Same via controller Back.
            notebook.View.Open();
            Assert.Null(notebook.View.Write());
            window.Update(1);
            TapButton(window, ControllerButton.Button1);
            Assert.True(notebook.View.IsOpen);
            Assert.False(notebook.View.IsWriting);
            TapButton(window, ControllerButton.Button1);
            Assert.False(notebook.View.IsOpen);
        }

        // Ring look-from-above: Escape and controller Back both leave Looking.
        if (stage.Scene is RingScene ring)
        {
            ring.Looking = true;
            window.Update(1);
            TapKey(window, KeyboardControl.Escape);
            Assert.False(ring.Looking);

            ring.Looking = true;
            window.Update(1);
            TapButton(window, ControllerButton.Button1);
            Assert.False(ring.Looking);
        }

        Assert.Null(stage.Opened);
        Assert.False(product.Back());
    });

    /// <summary>
    /// No scene shows key help over the game picture; the first page of the developer menu carries a live help panel reflecting
    /// the current scene, input device, and walking/flying/following mode; and the text log opens with one short line naming the developer menu key.
    /// </summary>
    [Fact]
    public void Help_lives_in_the_developer_menu_and_reflects_live_scene_device_and_mode() => Loaded.InTheWindow("street", (product, window) =>
    {
        Commands commands = new();
        product.RegisterDebugCommands(commands);
        MenuDebugModule menu = commands.All.OfType<MenuDebugModule>().Single();
        window.Update(2);

        // Opening line in the lower-left text panel names the developer menu key.
        IReadOnlyList<TextEntry> opening = product.TextLog.Read();
        Assert.Contains(opening, one => one.Kind == TextKind.Notice && one.Text.Contains("developer menu", StringComparison.OrdinalIgnoreCase));

        // Verify across every scene that Notice has no key-help footer and Scenes page starts with a live help panel.
        foreach ((string name, _, _) in SceneList.All)
        {
            product.Stage.Start(name);
            window.Update(2);
            string notice = product.Stage.Notice;
            Assert.DoesNotContain("WASD", notice);
            Assert.DoesNotContain("Right stick", notice);
            Assert.DoesNotContain("developer menu", notice, StringComparison.OrdinalIgnoreCase);

            JsonNode panel = ScenesPanel();
            Assert.Equal("panel", (string)panel["kind"]!);
            Assert.Contains(name, (string)panel["text"]!);
            Assert.Contains("keyboard & mouse", (string)panel["text"]!);
            Assert.Contains("walking", (string)panel["text"]!);
            Assert.NotEmpty(panel["lines"]!.AsArray());
        }

        // Switching to flying updates the help panel to flight controls.
        product.Stage.Start("village");
        window.Update(2);
        product.Stage.View.Lift();
        window.Update(2);
        JsonNode flying = ScenesPanel();
        Assert.Contains("flying", (string)flying["text"]!);
        Assert.Contains(flying["lines"]!.AsArray().Select(line => (string)line!), line => line.Contains("flies", StringComparison.OrdinalIgnoreCase));
        product.Stage.View.Return();

        // Touching a controller switches the panel to controller controls.
        TapButton(window, ControllerButton.Button0);
        window.Update(1);
        JsonNode onPad = ScenesPanel();
        Assert.Contains("controller", (string)onPad["text"]!);

        // Following someone updates the mode to following.
        FollowDebugModule follow = commands.All.OfType<FollowDebugModule>().Single();
        Assert.True(follow.Behind("nearest").Succeeded);
        window.Update(1);
        JsonNode following = ScenesPanel();
        Assert.Contains("following", (string)following["text"]!);

        JsonNode ScenesPanel() => JsonNode.Parse(menu.Data("scenes").Message)!["lines"]![0]!;
    });

    /// <summary>
    /// In the clerk's note scene, earlier answers from the factor, the board and the storekeeper all accumulate in the lower-left
    /// text log so they can be scrolled back and compared, and typing commands works through intents alone without --live-debug.
    /// </summary>
    [Fact]
    public void Text_panel_accumulates_speech_in_note_and_types_without_live_debug() => Loaded.InTheWindow("note", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = true;
        window.Update(2);

        // Talk to the factor first (same sequence as words/scripts/note.txt, with speech flowing into TextLog).
        Assert.Null(stage.Ask(new("go", "factor")));
        RunUntilReady();
        Assert.Null(stage.Ask(new("ask", "factor")));
        window.Update(1);

        // Pass time so the bells ring and the note arrives on the board, then ask the factor again and read the board.
        Assert.Null(stage.Ask(new("rest", Much: 315)));
        RunUntilReady();
        Assert.Null(stage.Ask(new("ask", "factor")));
        window.Update(1);
        Assert.Null(stage.Ask(new("go", "board")));
        RunUntilReady();
        Assert.Null(stage.Ask(new("read", "board")));
        window.Update(1);

        // Earlier answers stay in the log in chronological order; nothing overwrites them, and upper-left HUD Notice does NOT duplicate them.
        TextEntry[] speeches = [.. product.TextLog.Read().Where(one => one.Kind == TextKind.Speech)];
        Assert.Contains(speeches, one => one.Text.Contains("heard nothing from the store yet", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(speeches, one => one.Text.Contains("heard the bell ring twice", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(speeches, one => one.Text.Contains("In the store at 09:25:00", StringComparison.OrdinalIgnoreCase));
        int firstFactor = Array.FindIndex(speeches, one => one.Text.Contains("heard nothing", StringComparison.OrdinalIgnoreCase));
        int secondFactor = Array.FindIndex(speeches, one => one.Text.Contains("bell ring twice", StringComparison.OrdinalIgnoreCase));
        int boardRead = Array.FindIndex(speeches, one => one.Text.Contains("In the store at 09:25:00", StringComparison.OrdinalIgnoreCase));
        Assert.True(firstFactor >= 0 && firstFactor < secondFactor && secondFactor < boardRead);

        // Persistent scene status remains in upper-left Notice without duplicating dialogue or refusals.
        string noteNotice = stage.Notice;
        Assert.Contains("It is ", noteNotice);
        Assert.Contains("The gate is open.", noteNotice);
        Assert.DoesNotContain("heard the bell ring twice", noteNotice, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("In the store at 09:25:00", noteNotice, StringComparison.OrdinalIgnoreCase);

        // A refusal enters TextLog as TextKind.Refusal and is NOT duplicated into upper-left Notice.
        Refusal? tooFar = stage.Ask(new("ask", "storekeeper"));
        Assert.NotNull(tooFar);
        window.Update(1);
        Assert.DoesNotContain(tooFar.Why, stage.Notice);
        Assert.Contains(product.TextLog.Read(), one => one.Kind == TextKind.Refusal && one.Text == tooFar.Why);

        // Developer lines are omitted by default.
        Assert.False(product.TextLog.Shows(TextKind.Developer));

        // Typing commands via worlds.words intent works completely without --live-debug.
        window.Send(Intent("worlds.words", "worlds.words.v1", """{"act":"open"}"""));
        Assert.True(product.Console.IsOpen);
        window.Send(Intent("worlds.words", "worlds.words.v1", """{"act":"suggest","line":"lo","offerSeq":1}"""));
        Assert.Contains("look", product.Sent);
        window.Send(Intent("worlds.words", "worlds.words.v1", """{"act":"type","line":"look"}"""));
        window.Update(3);
        Assert.Contains(product.TextLog.Read(), one => one.Kind == TextKind.Typed && one.Text == "look");
        Assert.Contains(product.TextLog.Read(), one => one.Kind == TextKind.Answer);
        window.Send(Intent("worlds.words", "worlds.words.v1", """{"act":"close"}"""));
        Assert.False(product.Console.IsOpen);

        // Idle updates add no spurious entries to the text log.
        long lastBefore = product.TextLog.Last;
        window.Update(10);
        Assert.Equal(lastBefore, product.TextLog.Last);

        void RunUntilReady()
        {
            // First update switches GameplayTime rate on; subsequent updates step until walking or resting ends.
            window.Update(1);
            for (int i = 0; i < 6000 && (stage.Play.BusyWith is not null || stage.Play.TakenBy is not null); i++) window.Update(1);
            Assert.Null(stage.Play.BusyWith);
            Assert.Null(stage.Play.TakenBy);
        }
    });

    /// <summary>
    /// In the island's village, holding Use opens the interactive numbered use menu; tapping Use on a villager opens the
    /// stable conversation screen where questions stay in place across answers, speech flows into the lower-left text log,
    /// numbers/keys/clicks/controller all select topics, LT/RT scroll the log, Escape/B leave, and BehindTalking controls the world.
    /// </summary>
    [Fact]
    public void Island_village_talking_opens_stable_conversation_and_honours_use_menu_and_BehindTalking()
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
            // Step so villagers spawn and settle, then fire one shot so follow-up topics exist.
            window.Update(10);
            life.Answers.Shoot(life.Player, null);
            window.Update(3);

            // Stand beside an upright, non-running villager with clear line of sight so Pointing hits them.
            Vector3[] offsets = [new(0, 0, 1.2f), new(0, 0, -1.2f), new(1.2f, 0, 0), new(-1.2f, 0, 0)];
            foreach (ActorId who in life.People.Where(who => life.Answers.IsUp(who) && !life.IsRunning(who) && life.Feelings.TurnsAway(who) is null))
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
            using (product)
            {
                Stage stage = product.Stage;
                IslandScene island = (IslandScene)stage.Scene;
                TownLife life = island.Life;
                // Re-aim at the villager in case they stepped slightly while ground finished loading.
                ActorId target = life.Answers.Find(personName)!.Value;
                Vector3 targetAt = life.Roster.StandingOf(target).Feet;
                stage.Player.LookAt(targetAt + Vector3.UnitY * 1.1f);
                window.Update(2);
                Assert.Equal(personName, stage.Hands!.Pointing.At?.Id);

                // Hold Use key -> opens the unified radial (`commands`) with numbered verb-table slices (`1` = Talk).
                window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Pressed });
                for (int i = 0; i < 40; i++) window.Send();
                window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Released });
                Assert.Equal(personName, stage.Hands.Key.Showing);
                Assert.True(stage.Quick!.Commands.IsOpen);
                Assert.Contains("commands", product.Sent);
                Assert.Contains("Talk", product.Sent);

                // Pressing number 1 on the radial picks "Talk" (fixed verb slot 0), closing the radial and opening the conversation list.
                TapKey(window, KeyboardControl.Digit1);
                window.Update(2);
                Assert.Null(stage.Hands.Key.Showing);
                Assert.False(stage.Quick.Commands.IsOpen);
                Assert.NotNull(stage.Talking);
                Assert.True(stage.Talking.IsOpen);
                Assert.Equal(personName, stage.Talking.View.Who);
                Assert.Equal(Talking.TheTalking, stage.Opened);
                Assert.Contains("talk", product.Sent);

                // Greeting entered the lower-left text log as Speech, and is NOT duplicated in upper-left Notice.
                TextEntry[] greetingSpeeches = [.. product.TextLog.Read().Where(one => one.Kind == TextKind.Speech)];
                int speechAfterGreeting = greetingSpeeches.Length;
                Assert.True(speechAfterGreeting >= 1);
                Assert.DoesNotContain(greetingSpeeches[^1].Text, stage.Notice);

                // Topic order stays stable: topic 0 is "ask" ("What do you know of the shot?"), topic 1 is "who-told" (initially disabled).
                string[] beforeIds = [.. stage.Talking.View.Topics.Select(t => t.Id)];
                Assert.Equal("ask", beforeIds[0]);
                Assert.Equal("who-told", beforeIds[1]);
                Assert.False(string.IsNullOrEmpty(stage.Talking.View.Topics[1].WhyNot));

                // Choosing topic 1 by number key answers it, marks it asked, unlocks topic 2, and does NOT jump selection.
                TapKey(window, KeyboardControl.Digit1);
                window.Update(2);
                Assert.Equal(beforeIds, stage.Talking.View.Topics.Select(t => t.Id));
                Assert.Equal(0, stage.Talking.View.Chosen);
                Assert.True(stage.Talking.View.Topics[0].Asked);
                Assert.Null(stage.Talking.View.Topics[1].WhyNot);
                Assert.True(product.TextLog.Read().Count(one => one.Kind == TextKind.Speech) > speechAfterGreeting);

                // Clicking topic 2 via TalkPage intent asks who told them and appends another Speech entry without overwriting the first.
                int speechBeforeSecond = product.TextLog.Read().Count(one => one.Kind == TextKind.Speech);
                string whoToldWords = stage.Talking.View.Topics[1].Words;
                string chooseJson = $"{{\"act\":\"choose\",\"who\":\"{personName}\",\"line\":1,\"id\":\"who-told\",\"words\":\"{whoToldWords}\"}}";
                window.Send(Intent("worlds.talk", "worlds.talk.v1", chooseJson));
                window.Update(2);
                Assert.True(stage.Talking.View.Topics[1].Asked);
                Assert.True(product.TextLog.Read().Count(one => one.Kind == TextKind.Speech) > speechBeforeSecond);

                // Controller D-pad down + A selects and asks topic 3 ("mind"), and LT scrolls the lower-left log.
                TapButton(window, ControllerButton.Button13);
                window.Update(1);
                Assert.Equal(2, stage.Talking.View.Chosen);
                TapButton(window, ControllerButton.Button0);
                window.Update(2);
                Assert.True(stage.Talking.View.Topics[2].Asked);

                TapButton(window, ControllerButton.Button6);
                window.Update(1);
                Assert.Contains("scroll", product.Sent);

                // BehindTalking honours GoesOn, Waits, and Holds via PlayTime.
                stage.BehindTalking = Behind.GoesOn;
                Assert.True(stage.Play.Goes);
                stage.BehindTalking = Behind.Waits;
                Assert.False(stage.Play.Goes);
                Assert.Null(stage.Play.HeldBy);
                stage.BehindTalking = Behind.Held;
                Assert.Equal(Talking.TheTalking, stage.Play.HeldBy);
                stage.BehindTalking = Behind.GoesOn;

                // Controller Back leaves the conversation cleanly.
                TapButton(window, ControllerButton.Button1);
                window.Update(1);
                Assert.False(stage.Talking.IsOpen);
                Assert.Null(stage.Opened);

                // Reopen by tapping Use and verify Escape closes it.
                TapKey(window, KeyboardControl.KeyE);
                window.Update(2);
                Assert.True(stage.Talking.IsOpen);
                TapKey(window, KeyboardControl.Escape);
                window.Update(1);
                Assert.False(stage.Talking.IsOpen);

                // Controller: hold X (Button2) to open the radial on a villager — conversation topics stay in the talk list,
                // so only Talk sits on the radial (slot 0), and confirming with A (Button0) opens TalkView.
                window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Pressed });
                for (int i = 0; i < 40; i++) window.Send();
                window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Released });
                Assert.Equal(personName, stage.Hands.Key.Showing);
                Assert.Equal(["Talk"], stage.Quick!.Commands.Shown().Where(one => one is not null).Select(one => one!.Value.Words));
                Assert.Equal(0, stage.Quick.Commands.Pointed);
                TapButton(window, ControllerButton.Button0);
                window.Update(2);
                Assert.Null(stage.Hands.Key.Showing);
                Assert.True(stage.Talking.IsOpen);
                TapButton(window, ControllerButton.Button1);
                window.Update(1);
                Assert.False(stage.Talking.IsOpen);
            }
        });
    }

    /// <summary>
    /// On a minded action in the numbered use menu (such as opening the neighbour's chest in street), a single tap of E, a number key (1–9),
    /// or controller A (Button0) refuses with HoldForIt and leaves the item untouched; moving selection mid-hold spoils the hold; and a real
    /// hold on the same choice executes it.
    /// </summary>
    [Fact]
    public void Minded_use_in_list_requires_real_hold_across_keys_numbers_and_controller_A() => Loaded.InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        stage.Player.Place(Crossroads.Street.StreetMap.AtChest with { Y = .02f }, 0);
        window.Update(20);
        stage.Player.LookAt(Crossroads.Street.StreetMap.Chest.Centre);
        window.Update(2);

        // Hold E to open the radial on the neighbour's chest ("Open" sits at fixed verb slot 2 -> Digit3),
        // keep E down, tap and release Digit3, then wait > 350 ms with E still down:
        // the tapped digit must cancel on its own release and never let the held opener E complete the minded action.
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        Assert.Equal("chest", stage.Hands!.Key.Showing);
        Assert.True(stage.Quick!.Commands.IsOpen);
        Assert.Equal(2, stage.Quick.Commands.Pointed);
        Assert.True(stage.Hands.Key.Shown[0].Minded);
        Assert.False(stage.Hands.Search!.IsOpen);

        TapKey(window, KeyboardControl.Digit3);
        for (int i = 0; i < 40; i++) window.Send();
        Assert.Equal(stage.Quick.Commands.HoldForIt, stage.Refused?.Why);
        Assert.Equal("chest", stage.Hands.Key.Showing);
        Assert.False(stage.Hands.Search.IsOpen);
        Assert.DoesNotContain(product.TextLog.Read(), one => one.Text.Contains("Hands off", StringComparison.Ordinal));

        // Same while E stays down: tapping Space (PickUp) and waiting > 350 ms leaves the radial open and chest untouched.
        TapKey(window, KeyboardControl.Space);
        for (int i = 0; i < 40; i++) window.Send();
        Assert.Equal(stage.Quick.Commands.HoldForIt, stage.Refused?.Why);
        Assert.Equal("chest", stage.Hands.Key.Showing);
        Assert.False(stage.Hands.Search.IsOpen);
        Assert.DoesNotContain(product.TextLog.Read(), one => one.Text.Contains("Hands off", StringComparison.Ordinal));

        // Releasing the menu-opening E afterwards keeps the radial open with no action.
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Released });
        window.Update(2);
        Assert.Equal("chest", stage.Hands.Key.Showing);
        Assert.False(stage.Hands.Search.IsOpen);

        // Single tap of E in the open radial leaves chest untouched and says HoldForIt.
        TapKey(window, KeyboardControl.KeyE);
        window.Update(2);
        Assert.Equal(stage.Quick.Commands.HoldForIt, stage.Refused?.Why);
        Assert.Equal("chest", stage.Hands.Key.Showing);
        Assert.False(stage.Hands.Search.IsOpen);

        // Single tap of Digit3 in the open radial leaves chest untouched and says HoldForIt.
        TapKey(window, KeyboardControl.Digit3);
        window.Update(2);
        Assert.Equal(stage.Quick.Commands.HoldForIt, stage.Refused?.Why);
        Assert.Equal("chest", stage.Hands.Key.Showing);
        Assert.False(stage.Hands.Search.IsOpen);

        // Single tap of controller A (Button0) in the open radial leaves chest untouched and says HoldForIt.
        TapButton(window, ControllerButton.Button0);
        window.Update(2);
        Assert.Equal(stage.Quick.Commands.HoldForIt, stage.Refused?.Why);
        Assert.Equal("chest", stage.Hands.Key.Showing);
        Assert.False(stage.Hands.Search.IsOpen);

        // Holding controller A (Button0) >= HoldFor executes the minded action (reading the painted warning into TextLog, NOT HUD Notice).
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Released });
        window.Update(2);
        Assert.DoesNotContain("Hands off", stage.Notice);
        Assert.Contains(product.TextLog.Read(), one => one.Text.Contains("Hands off", StringComparison.Ordinal));
        Assert.Null(stage.Hands.Key.Showing);

        // Controller: hold X (Button2) to open the radial, keep X down, tap A (Button0), and wait > 350 ms:
        // radial remains open and chest untouched until an actual confirmation hold of A completes it.
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        Assert.Equal("chest", stage.Hands.Key.Showing);
        TapButton(window, ControllerButton.Button0);
        for (int i = 0; i < 40; i++) window.Send();
        Assert.Equal(stage.Quick.Commands.HoldForIt, stage.Refused?.Why);
        Assert.Equal("chest", stage.Hands.Key.Showing);
        Assert.False(stage.Hands.Search.IsOpen);

        // Actual confirmation hold of controller A (Button0) while X stays down opens the chest.
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Released });
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Released });
        window.Update(2);
        Assert.True(stage.Hands.Search.IsOpen);
        Assert.Equal("chest", stage.Hands.Search.Showing);

        // Close chest, reopen radial by holding E (chest is open now: "Look inside" at slot 1 -> Digit2, "Shut" at slot 2 -> Digit3),
        // and verify an actual hold of Digit2 while E stays down re-opens Search on the chest.
        TapKey(window, KeyboardControl.Escape);
        window.Update(2);
        Assert.False(stage.Hands.Search.IsOpen);
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        Assert.Equal("chest", stage.Hands.Key.Showing);
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.Digit2, Edge = InputEdge.Pressed });
        for (int i = 0; i < 30; i++) window.Send();
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.Digit2, Edge = InputEdge.Released });
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyE, Edge = InputEdge.Released });
        window.Update(2);
        Assert.True(stage.Hands.Search.IsOpen);
        Assert.Equal("chest", stage.Hands.Search.Showing);
    });

    private sealed class Commands : IDebugCommandModuleRegistrar
    {
        internal List<IDebugCommandModule> All { get; } = [];
        public DebugCommandRegistrationResult Register<TModule>(TModule module) where TModule : class, IDebugCommandModule
        {
            All.Add(module);
            return default;
        }
    }
}
