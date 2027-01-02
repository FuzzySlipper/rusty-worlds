using System.Text;
using System.Text.Json;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using Wares = Crossroads.Containers.Goods;

namespace Crossroads.Tests.Playing;

/// <summary>
/// Filling the hotbar and the ring of commands in the real game, as docs/screens.md has them: with the mouse alone, the keys alone, a
/// controller alone and in words the same comes of it.
/// </summary>
public sealed class QuickTests
{
    /// <summary>
    /// An apple in the first place of the pack is asked for by the seventh place, by its name. Then that changes places with the fifth,
    /// which goes on the ring of their own, and the seventh is emptied. Nobody eats an apple of it.
    /// </summary>
    [Fact]
    public void The_hotbar_is_filled_the_same_in_all_four_ways() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        Assert.True(Street(stage).Contents.Change(Street(stage).Player, (edit, pack) => Street(stage).Goods.Put(edit, pack, Wares.Apple, 3)));
        Assert.Null(stage.Hotbar!.Put(5, new("wait", Much: 2)));
        foreach (string how in (string[])["keys", "controller", "mouse", "words"])
        {
            Put(how);
            Assert.Equal((how, "eat apple", "wait 2"), (how, stage.Hotbar[7]?.ToString(), stage.Hotbar[5]?.ToString()));
            Swap(how);
            Assert.Equal((how, "wait 2", "eat apple"), (how, stage.Hotbar[7]?.ToString(), stage.Hotbar[5]?.ToString()));
            Swap(how);
            Empty(how);
            Assert.Equal((how, null, "wait 2", false), (how, stage.Hotbar[7]?.ToString(), stage.Hotbar[5]?.ToString(), stage.Quick!.IsOpen));
            Assert.Equal((how, "3 apple"), (how, Street(stage).Carries(Street(stage).Player)));
            Assert.False(stage.Hands!.IsOpen);
        }

        void Put(string how)
        {
            switch (how)
            {
                case "keys":
                    Keys_(KeyboardControl.KeyI, KeyboardControl.KeyB);
                    // It names what would happen before they let go of it.
                    Assert.Equal((true, "eat apple"), (stage.Quick!.Fills!.IsOpen, stage.Quick.Fills!.Carried?.Asks?.ToString()));
                    GoTo(7, KeyboardControl.ArrowRight);
                    Keys_(KeyboardControl.Space, KeyboardControl.KeyI);
                    break;
                case "controller":
                    Buttons(ControllerButton.Button8, ControllerButton.Button11);
                    GoTo(7, ControllerButton.Button15);
                    Buttons(ControllerButton.Button0, ControllerButton.Button8);
                    break;
                case "mouse":
                    // With its button on the side they open the ring, where their pack is straight up.
                    window.Send(Window.Edge(PointerButton.Back, InputEdge.Pressed), Window.Edge(PointerButton.Back, InputEdge.Released));
                    window.Send(Page("commands", new { act = "choose", line = 0, words = "Your pack" }));
                    string key = stage.Hands!.Search!.Mine.Places[0]!.Value.Lot.Key;
                    window.Send(Page("pack", new { act = "pick", own = true, place = 0, key }));
                    window.Send(Page("hotbar", new { act = "put", row = 0, place = 7, carries = key }));
                    Assert.Null(stage.Hands.Search.Carried);
                    window.Send(Page("pack", new { act = "close" }));
                    break;
                default: Types("hotbar 7 eat apple"); break;
            }
        }

        void Swap(string how)
        {
            if (how == "words")
            {
                Types("hotbar 5 swap 7");
                return;
            }
            Opens(how);
            if (how == "mouse")
            {
                string five = stage.Quick!.Fills!.KeyOf(0, 5)!;
                window.Send(Page("hotbar", new { act = "pick", row = 0, place = 5, key = five }));
                window.Send(Page("hotbar", new { act = "put", row = 0, place = 7, key = stage.Quick.Fills!.KeyOf(0, 7), carries = five }));
                window.Send(Page("hotbar", new { act = "close" }));
                return;
            }
            GoTo(5, how == "keys" ? KeyboardControl.ArrowRight : ControllerButton.Button15);
            Presses(how, KeyboardControl.Space, ControllerButton.Button0);
            GoTo(7, how == "keys" ? KeyboardControl.ArrowRight : ControllerButton.Button15);
            Presses(how, KeyboardControl.Space, ControllerButton.Button0);
            Presses(how, KeyboardControl.Backspace, ControllerButton.Button1);
        }

        void Empty(string how)
        {
            if (how == "words")
            {
                Types("hotbar 7 empty");
                return;
            }
            Opens(how);
            if (how == "mouse")
            {
                window.Send(Page("hotbar", new { act = "empty", row = 0, place = 7, key = stage.Quick!.Fills!.KeyOf(0, 7) }));
                window.Send(Page("hotbar", new { act = "close" }));
                return;
            }
            GoTo(7, how == "keys" ? KeyboardControl.ArrowRight : ControllerButton.Button15);
            Presses(how, KeyboardControl.Delete, ControllerButton.Button3);
            Presses(how, KeyboardControl.Backspace, ControllerButton.Button1);
        }

        // From the ring, where filling the hotbar is one of the lines.
        void Opens(string how)
        {
            Presses(how == "mouse" ? "keys" : how, KeyboardControl.KeyQ, ControllerButton.Button10);
            if (how == "mouse") window.Send(Page("commands", new { act = "choose", line = 3, words = "Fill the hotbar" }));
            else
            {
                for (int i = 0; i < 4; i++) Presses(how, KeyboardControl.ArrowRight, ControllerButton.Button15);
                Presses(how, KeyboardControl.KeyE, ControllerButton.Button2);
            }
            Assert.Equal((how, true, false), (how, stage.Quick!.Fills!.IsOpen, stage.Quick.Commands.IsOpen));
        }

        void GoTo(int place, ActionControl right)
        {
            for (int i = 0; i < 9 && stage.Quick!.Fills!.Place != place; i++) window.Send(Window.Edge(right, InputEdge.Pressed), Window.Edge(right, InputEdge.Released));
            Assert.Equal((0, place), (stage.Quick!.Fills!.Row, stage.Quick.Fills!.Place));
        }

        void Presses(string how, KeyboardControl key, ControllerButton button)
        {
            if (how == "keys") Keys_(key);
            else Buttons(button);
        }

        void Keys_(params KeyboardControl[] keys)
        {
            foreach (KeyboardControl key in keys) window.Send(Window.Edge(key, InputEdge.Pressed), Window.Edge(key, InputEdge.Released));
        }

        void Buttons(params ControllerButton[] buttons)
        {
            foreach (ControllerButton button in buttons) window.Send(Window.Edge(button, InputEdge.Pressed), Window.Edge(button, InputEdge.Released));
        }

        void Types(string line)
        {
            Assert.Null(new Typist(stage).Do(line, NoStep).Refused);
        }
    });

    /// <summary>In words the row can be read, and a slip is said to be one and changes nothing. A script keeps what was changed.</summary>
    [Fact]
    public void In_words_the_rows_are_read_and_a_slip_changes_nothing() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        Crossroads.Street.Street street = Street(stage);
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, Wares.Apple, 3)));
        Typist typist = new(stage);
        Assert.Equal(["hotbar 1: apple 3, which lies in place 1 of your pack", "hotbar 2: nothing", "hotbar 3: nothing", "hotbar 4: nothing", "hotbar 5: eat apple", "hotbar 6: pack"], Do("hotbar").Commands!.Take(6).Select(one => $"{one.Form}: {one.Says}"));
        Assert.Equal(8, Do("commands").Commands!.Count);
        double played = stage.Played;
        foreach ((string line, string why) in ((string, string)[])[("hotbar 12 pack", "There is no place '12'. The places are 1 to 9."), ("hotbar 2 dance", "There is no command 'dance' here."), ("hotbar 2 empty", "There is nothing on place 2."), ("commands 1 swap 9", "There is no place '9'. The places are 1 to 8.")])
            Assert.Equal((line, why), (line, Do(line).Refused?.Why));
        Assert.Equal("On place 1: pack.", Do("hotbar 1 pack").Came);
        // The apples made room, went to the first place that isn't on the hotbar, and are there once after a load.
        Assert.Null(stage.Ask(new("reload")));
        Assert.Equal(("pack", "3 apple", "apple"), (stage.Hotbar![1]?.ToString(), Street(stage).Carries(Street(stage).Player), stage.Hotbar.Pack!.At(5)?.Item.Value));
        Assert.Equal("On place 2: wait 2.", Do("commands 2 wait 2").Came);
        Assert.Equal("wait 2", stage.Quick!.Own![2]?.ToString());
        Assert.Equal(["hotbar 1 pack", "commands 2 wait 2"], typist.Script.Where(line => line.StartsWith("hotbar") || line.StartsWith("commands")));
        Assert.True(stage.Played <= played);
        // Half a line finds the rest of itself.
        product.Console.Open();
        Assert.Contains(product.Console.Offers("hotbar 3 wa"), one => one.Line == "hotbar 3 wait ");
        Assert.Contains(product.Console.Offers("hotbar 3 "), one => one.Line == "hotbar 3 empty");

        Answer Do(string line) => typist.Do(line, NoStep);
    });

    /// <summary>Pausing is straight down on the ring. A tap and then a choice, or held, pointed and let go.</summary>
    [Fact]
    public void The_ring_does_the_same_in_every_way() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        string stood = "";
        Dictionary<string, Action> ways = new()
        {
            ["words"] = () => Assert.Null(stage.Ask(new("pause"))),
            ["keys"] = () =>
            {
                Tap(KeyboardControl.KeyQ);
                for (int i = 0; i < 5; i++) Tap(KeyboardControl.ArrowRight);
                Tap(KeyboardControl.KeyE);
            },
            ["the stick, held"] = () =>
            {
                window.Send(Window.Edge(ControllerButton.Button10, InputEdge.Pressed));
                window.Send(Stick(1));
                window.Send(Stick(0));
                window.Send(Window.Edge(ControllerButton.Button10, InputEdge.Released));
            },
            ["the stick after a tap"] = () =>
            {
                Tap(ControllerButton.Button10);
                window.Send(Stick(1));
                window.Send(Stick(0));
                Tap(ControllerButton.Button2);
            },
            ["the mouse, held"] = () =>
            {
                window.Send(Window.Edge(PointerButton.Back, InputEdge.Pressed));
                window.Send(Page("commands", new { act = "point", line = 4, words = "Pause" }));
                // The page has the pointer, and tells of the button that came up. The Engine's own page then takes back all that was held.
                window.Send(Page("commands", new { act = "let-go" }), new() { Kind = InputEventKind.Clear, ClearReason = InputClearReason.InteractionModeLoss });
            },
            ["the mouse after a tap"] = () =>
            {
                Tap(PointerButton.Back);
                window.Send(Page("commands", new { act = "choose", line = 4, words = "Pause" }));
            },
        };
        foreach ((string how, Action does) in ways)
        {
            stage.Play.Waits = true;
            window.Update(2);
            if (stood.Length == 0) stood = Window.All(stage);
            does();
            Assert.Equal((how, true, false, null), (how, stage.Paused, stage.Quick!.IsOpen, stage.Refused?.Why));
            Assert.Null(stage.Ask(new("pause")));
            Assert.Equal((how, stood), (how, Window.All(stage)));
        }

        void Tap(ActionControl key) => window.Send(Window.Edge(key, InputEdge.Pressed), Window.Edge(key, InputEdge.Released));
    });

    /// <summary>What can't be done now leaves the ring open and says why there. The same can lie on their own ring, and is chosen from that.</summary>
    [Fact]
    public void A_line_that_can_not_be_done_says_why_and_one_of_their_own_is_two_steps_away() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        Quick quick = stage.Quick!;
        window.Tap(KeyboardControl.KeyQ);
        // Nobody walks while they point.
        Assert.Null(stage.Refused);
        window.Send(Page("commands", new { act = "choose", line = 7, words = "Bandage yourself" }));
        Assert.Equal((true, "You aren't hurt."), (quick.Commands.IsOpen, stage.Refused?.Why));
        // Their own has nothing on it yet. So they put this line there, as with the hotbar.
        window.Send(Page("commands", new { act = "choose", line = 2, words = "Your own" }));
        Assert.Equal("There is nothing on it yet.", stage.Refused?.Why);
        for (int i = 0; i < 7; i++) if (quick.Commands.Pointed != 1) window.Tap(KeyboardControl.ArrowRight);
        window.Tap(KeyboardControl.KeyB);
        Assert.Equal((true, "rest 6"), (quick.Fills!.IsOpen, quick.Fills!.Carried?.Asks?.ToString()));
        window.Tap(KeyboardControl.KeyX);
        for (int i = 0; i < 9 && quick.Fills!.Place != 2; i++) window.Tap(KeyboardControl.ArrowRight);
        window.Tap(KeyboardControl.Space);
        // The ring is still there, on the same line.
        Assert.Equal((false, true, 1, "rest 6"), (quick.Fills!.IsOpen, quick.Commands.IsOpen, quick.Commands.Pointed, quick.Own![2]?.ToString()));
        window.Send(Page("commands", new { act = "choose", line = 2, words = "Your own" }));
        Assert.Equal("Your own", quick.Commands.Title);
        window.Send(Page("commands", new { act = "take", line = 1, words = "rest six hours" }));
        Assert.True(quick.Fills!.IsOpen);
        window.Send(Page("hotbar", new { act = "let-go" }));
        window.Tap(KeyboardControl.Backspace);
        Assert.Equal(("Commands", true), (quick.Commands.Title, quick.Commands.IsOpen));
        window.Tap(KeyboardControl.Backspace);
        Assert.False(quick.IsOpen);
        // The game has the keys at once.
        window.Tap(KeyboardControl.KeyP);
        Assert.True(stage.Paused);
    });

    /// <summary>Why the last line couldn't be done isn't said of the next one, however they get there: by the stick, by a key, or by one that is held.</summary>
    [Fact]
    public void A_reason_goes_with_the_line_it_was_about() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        CommandRing ring = stage.Quick!.Commands;
        window.Tap(KeyboardControl.KeyQ);
        Fails();
        window.Send(Stick(.8f), new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis0, X = .1f });
        Assert.Equal((4, null), (ring.Pointed, stage.Refused));
        window.Send(Stick(0));
        // It says so for as long as they stay.
        Fails();
        window.Update(30);
        Assert.Equal("You aren't hurt.", stage.Refused?.Why);
        window.Tap(KeyboardControl.ArrowRight);
        Assert.Equal((0, null), (ring.Pointed, stage.Refused));
        window.Send(Window.Edge(KeyboardControl.ArrowRight, InputEdge.Pressed));
        Fails();
        window.Update(60);
        Assert.NotEqual(7, ring.Pointed);
        Assert.Null(stage.Refused);

        void Fails()
        {
            window.Send(Page("commands", new { act = "choose", line = 7, words = "Bandage yourself" }));
            Assert.Equal((7, "You aren't hurt."), (ring.Pointed, stage.Refused?.Why));
        }
    });

    /// <summary>
    /// Each of the three lines in time's list, for the ring and for the filling, and only that is changed between them. From a ring
    /// that holds the world to a pack that does, no step is made in between, and its lines aren't dim because of itself.
    /// </summary>
    [Theory]
    [InlineData(Behind.GoesOn, 60)]
    [InlineData(Behind.Waits, 0)]
    [InlineData(Behind.Held, 0)]
    public void The_world_behind_it_is_what_the_one_line_says(Behind behind, int steps) => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        stage.BehindCommands = stage.BehindLooking = behind;
        foreach (string open in (string[])["ring", "filling"])
        {
            if (open == "ring") window.Send(Window.Edge(KeyboardControl.KeyQ, InputEdge.Pressed), Window.Edge(KeyboardControl.KeyQ, InputEdge.Released));
            else Assert.Null(stage.Ask(new("arrange")));
            window.Send();
            double before = stage.Played;
            window.Update(60);
            Assert.Equal((open, steps), (open, (int)Math.Round((stage.Played - before) * 60)));
            if (open == "filling") Assert.Null(stage.Ask(new("arrange")));
            else
            {
                Assert.Null(stage.Quick!.Commands.Shown()[0]!.Value.WhyNot);
                window.Send(Page("commands", new { act = "choose", line = 0, words = "Your pack" }));
                window.Update(30);
                Assert.True(stage.Hands!.IsLooking);
                if (behind != Behind.GoesOn) Assert.Equal(before, stage.Played);
                stage.Hands.Search!.Close();
            }
        }
        window.Update(2);
        double shut = stage.Played;
        window.Update(10);
        Assert.Equal(10, Math.Round((stage.Played - shut) * 60));
    });

    /// <summary>Whoever falls finds no ring in front of it, and whoever begins to type has chosen nothing by that.</summary>
    [Fact]
    public void It_closes_when_they_fall_and_when_the_keys_go_elsewhere() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        window.Send(Window.Edge(KeyboardControl.KeyQ, InputEdge.Pressed));
        window.Tap(KeyboardControl.ArrowRight);
        product.Console.Open();
        window.Send(Window.Edge(KeyboardControl.KeyQ, InputEdge.Released));
        product.Console.Close();
        window.Update(2);
        Assert.Equal((false, null), (stage.Quick!.IsOpen, stage.Refused));

        window.Tap(KeyboardControl.KeyQ);
        window.Send(Page("commands", new { act = "take", line = 1, words = "Rest six hours" }));
        Assert.True(stage.Quick.Fills!.IsOpen);
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        village.Harm.Hurt(village.Player, Blow.Everything("a fall"));
        window.Update(2);
        Assert.False(stage.Quick.IsOpen);
    });

    /// <summary>A direction held in the pack does nothing on the rows that open over it, nor in the pack again until it has come up.</summary>
    [Fact]
    public void A_direction_that_is_held_counts_for_one_screen() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        Assert.True(Street(stage).Contents.Change(Street(stage).Player, (edit, pack) => Street(stage).Goods.Put(edit, pack, Wares.Apple, 3)));
        window.Tap(KeyboardControl.KeyI);
        window.Send(Stick(-1));
        window.Send(Stick(0));
        int chosen = stage.Hands!.Search!.Chosen;
        window.Send(Window.Edge(KeyboardControl.ArrowRight, InputEdge.Pressed));
        window.Send(Window.Edge(KeyboardControl.ArrowLeft, InputEdge.Pressed), Window.Edge(KeyboardControl.ArrowLeft, InputEdge.Released));
        Assert.Equal(chosen, stage.Hands.Search.Chosen);
        window.Send(Stick(1));
        int down = stage.Hands.Search.Chosen;
        window.Send(Page("hotbar", new { act = "choose", row = 0, place = 6, key = "pack" }));
        window.Update(60);
        Assert.Equal((0, 6), (stage.Quick!.Fills!.Row, stage.Quick.Fills!.Place));
        window.Tap(KeyboardControl.Backspace);
        window.Update(60);
        Assert.Equal((false, true, down), (stage.Quick.IsOpen, stage.Hands.IsLooking, stage.Hands.Search.Chosen));
    });

    /// <summary>
    /// Everything that the page is sent is looked at, for the hotbar stands under the pack and there is a row of it on the screen besides. Whoever goes
    /// through their pack, or along the hotbar, has no picture sent again, until something else lies there.
    /// </summary>
    [Fact]
    public void A_step_in_the_pack_or_along_the_hotbar_sends_no_picture_again() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        Street(stage).Contents.Change(Street(stage).Player, (edit, pack) => Street(stage).Goods.Put(edit, pack, Crossroads.Containers.Goods.Apple, 2));
        // Nothing is open, and the row on the screen follows the wheel, an empty place included.
        window.Update(1);
        Assert.Contains("pictures/apple.svg", product.Sent);
        window.Send(Page("hotbar", new { act = "have", revision = 1 }, "crossroads"));
        // Two apples went into the pack, so what lies there has changed since that was sent first.
        Assert.Contains("pictures/apple.svg", product.Sent);
        window.Send(Page("hotbar", new { act = "have", revision = 2 }, "crossroads"));
        foreach (ActionControl along in (ActionControl[])[WheelDirection.Down, WheelDirection.Down, ControllerButton.Button15, WheelDirection.Up])
        {
            int? before = stage.Hotbar!.Chosen;
            window.Send(Window.Edge(along, InputEdge.Pressed));
            window.Send(Window.Edge(along, InputEdge.Released));
            Assert.NotEqual(before, stage.Hotbar.Chosen);
            Assert.DoesNotContain("pictures/", product.Sent);
        }
        Assert.Null(stage.Hotbar!.Put(8, new("eat", "bread")));
        window.Update(1);
        Assert.Contains("pictures/bread.svg", product.Sent);
        window.Send(Page("hotbar", new { act = "have", revision = 3 }, "crossroads"));
        Assert.DoesNotContain("pictures/", product.Sent);
        // A page that is loaded again asks for it.
        window.Send(Page("hotbar", new { act = "want" }, "crossroads"));
        Assert.Contains("pictures/bread.svg", product.Sent);
        window.Send(Page("hotbar", new { act = "have", revision = 3 }, "crossroads"));
        Assert.Null(stage.Hotbar.Put(8, null));
        Assert.Null(stage.Ask(new("pack")));
        window.Update(2);
        Assert.Contains("pictures/apple.svg", product.Sent);
        window.Send(Page("pack", new { act = "have", revision = 1 }), Page("hotbar", new { act = "have", revision = 1 }));
        foreach (KeyboardControl arrow in (KeyboardControl[])[KeyboardControl.ArrowRight, KeyboardControl.ArrowDown, KeyboardControl.ArrowLeft, KeyboardControl.ArrowUp])
        {
            int before = stage.Hands!.Search!.Chosen;
            window.Tap(arrow);
            Assert.NotEqual(before, stage.Hands.Search.Chosen);
            Assert.DoesNotContain("pictures/", product.Sent);
        }
        // Something else on the hotbar brings its rows again, and only those.
        Assert.Null(stage.Hotbar!.Put(7, new("eat", "bread")));
        window.Update(1);
        Assert.Contains("pictures/bread.svg", product.Sent);
        window.Send(Page("hotbar", new { act = "have", revision = 2 }));
        Assert.DoesNotContain("pictures/", product.Sent);
        // The same with something in the hand, while the hotbar is filled.
        Assert.Null(stage.Ask(new("arrange")));
        RustyWorlds.Hotbars.Arranging fills = stage.Quick!.Fills!;
        Assert.Null(fills.Point(0, 7, fills.KeyOf(0, 7)));
        Assert.Null(fills.PickUp());
        window.Update(1);
        Assert.Contains("pictures/bread.svg", product.Sent);
        window.Send(Page("hotbar", new { act = "have", revision = 3 }));
        for (int step = 0; step < 3; step++)
        {
            window.Tap(KeyboardControl.ArrowRight);
            Assert.DoesNotContain("pictures/", product.Sent);
        }
        Assert.NotEqual(7, fills.Place);
    });

    /// <summary>Unlocking pointer lock (<see cref="InputClearReason.PointerLockLoss"/>) or entering the Ringed control set (<see cref="InputClearReason.ControlRevisionChange"/>) keeps a held radial open for page keyup/let-go, while <see cref="InputClearReason.FocusLoss"/> still cancels it.</summary>
    [Fact]
    public void Pointer_lock_loss_keeps_a_held_radial_open_until_let_go_while_focus_loss_cancels_it() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(10);
        // Hold Q, then receive ControlRevisionChange + PointerLockLoss as desktop-shell sends when switching to Ringed and unlocking the cursor.
        window.Send(Window.Edge(KeyboardControl.KeyQ, InputEdge.Pressed));
        window.Update(1);
        Assert.True(stage.Quick!.Commands.IsOpen);
        Assert.Contains("KeyQ", product.Sent);
        window.Send(new ProductInputEvent { Kind = InputEventKind.Clear, ClearReason = InputClearReason.ControlRevisionChange });
        window.Send(new ProductInputEvent { Kind = InputEventKind.Clear, ClearReason = InputClearReason.PointerLockLoss });
        window.Update(2);
        Assert.True(stage.Quick.Commands.IsOpen);
        // Sweep to Pause and let go via the unlocked UI page.
        window.Send(Page("commands", new { act = "point", line = 4, words = "Pause" }));
        window.Send(Page("commands", new { act = "let-go" }));
        window.Update(1);
        Assert.False(stage.Quick.Commands.IsOpen);
        Assert.True(stage.Paused);
        Assert.Null(stage.Ask(new("pause")));
        // Focus loss (e.g. Alt-Tab) still cancels and closes a held radial cleanly.
        window.Send(Window.Edge(KeyboardControl.KeyQ, InputEdge.Pressed));
        window.Update(1);
        Assert.True(stage.Quick.Commands.IsOpen);
        window.Send(new ProductInputEvent { Kind = InputEventKind.Clear, ClearReason = InputClearReason.FocusLoss });
        window.Update(1);
        Assert.False(stage.Quick.Commands.IsOpen);
    });

    private static Crossroads.Street.Street Street(Stage stage) => ((StreetScene)stage.Scene).Street;

    private static bool NoStep() => throw new InvalidOperationException("It takes no time.");

    /// <summary>The left stick, pushed down the page by so much.</summary>
    private static ProductInputEvent Stick(float down) => new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis1, X = down };

    private static ProductInputEvent Page(string page, object data, string of = "worlds") => new()
    {
        Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes($"{of}.{page}"),
        PayloadContract = Encoding.UTF8.GetBytes($"{of}.{page}.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data, AsJson.Plain),
    };

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, 1);
            product.Start();
            product.Stage.Start(scene);
            play(product, window);
        });
    }
}
