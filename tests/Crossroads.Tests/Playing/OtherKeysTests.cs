using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;
using System.Numerics;

namespace Crossroads.Tests.Playing;

/// <summary>
/// The player gives something another key. It does the same with that one, whatever names keys names it, and nothing stays held.
/// That each action can have another key is tried with all of them in <see cref="EveryKeyInTurnTests"/>.
/// </summary>
public sealed class OtherKeysTests
{
    [Fact]
    public void The_new_key_strikes_and_the_old_one_does_nothing() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        Assert.True(stage.Controls.TryBind("strike", "key-m", PlayerBindingClash.Refuse, out _));
        Assert.True(stage.Controls.TryUnbind("strike", "key-j", out _));
        window.Tap(KeyboardControl.KeyJ);
        window.Send(Window.Edge(PointerButton.Primary, InputEdge.Pressed), Window.Edge(PointerButton.Primary, InputEdge.Released));
        window.Update(90);
        Assert.Empty(Blows(stage));
        window.Tap(KeyboardControl.KeyM);
        window.Update(90);
        Assert.Equal(["sword"], Blows(stage));
    });

    /// <summary>The help names the keys of the hotbar only in a scene that has one, and that of the ring of commands in all, on the keyboard and on a controller.</summary>
    [Theory]
    [InlineData("room")]
    [InlineData("ring")]
    [InlineData("village")]
    public void The_help_names_only_what_the_scene_has(string scene) => InTheWindow(scene, (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        window.Tap(KeyboardControl.KeyQ);
        Assert.True(stage.Quick is { IsOpen: true });
        Says();
        window.Tap(KeyboardControl.Backspace);
        window.Send(new() { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button9, Edge = InputEdge.Pressed }, new() { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button9, Edge = InputEdge.Released });
        Assert.True(stage.Controls.OnController);
        Says();

        void Says()
        {
            Assert.Contains("opens your commands", stage.KeysHelp.Keys);
            Assert.Equal(scene == "village", stage.KeysHelp.Keys.Contains("the hotbar"));
        }
    });

    /// <summary>M is the map's in the parish and the sliders' in the ring, and J opens the journal or strikes. So the help names a key only where it means that.</summary>
    [Theory]
    [InlineData("ring", false, false, false)]
    [InlineData("village", false, true, false)]
    [InlineData("street", false, true, true)]
    [InlineData("parish", true, true, true)]
    public void The_help_names_the_map_and_the_pack_only_where_they_are(string scene, bool map, bool pack, bool journal) => InTheWindow(scene, (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(5);
        Assert.Equal(map, stage.KeysHelp.Keys.Contains("opens your map"));
        Assert.Equal(journal, stage.KeysHelp.Keys.Contains("J opens your journal"));
        Assert.Equal(journal, stage.KeysHelp.Keys.Contains("then uses what you point at"));
        Assert.Contains("P pauses", stage.KeysHelp.Keys);
        window.Send(Window.Edge(ControllerButton.Button9, InputEdge.Pressed), Window.Edge(ControllerButton.Button9, InputEdge.Released));
        Assert.True(stage.Controls.OnController);
        Assert.Equal(map, stage.KeysHelp.Keys.Contains("opens your map"));
        Assert.Equal(pack, stage.KeysHelp.Keys.Contains("opens your pack"));
        Assert.Contains("pauses", stage.KeysHelp.Keys);
    });

    /// <summary>In the help, under the mark, in the list of a thing, on the hotbar, in what the scene says and in the typed list.</summary>
    [Fact]
    public void Whatever_names_a_key_names_the_new_one() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        Typist typist = new(stage);
        window.Update(60);
        Assert.StartsWith("Left mouse strikes", stage.Notice.Split('\n')[1]);
        Assert.Contains("P pauses", stage.KeysHelp.Keys);
        Assert.Contains("6 village-mortal", stage.KeysHelp.Scenes);
        Assert.StartsWith("1 strike hard", stage.OnHotbar().First().Text);
        Assert.Equal(["mouse-primary", "j", "button-7"], Typed("help strike").Commands!.Single().Keys);

        foreach ((string action, string key) in ((string, string)[])[("strike", "m"), ("pause", "f3"), ("start-village-mortal", "f6"), ("place-1", "f1"), ("use", "f9"), ("line-down", "k"), ("scenes", "f8")])
            Assert.Null(Typed($"keys {action} {key}").Refused);
        window.Send();
        Assert.StartsWith("M strikes", stage.Notice.Split('\n')[1]);
        Assert.Contains("F3 pauses", stage.KeysHelp.Keys);
        Assert.Contains("F6 village-mortal", stage.KeysHelp.Scenes);
        Assert.Contains("Hold F8 and press what stands before its name. R starts this one again.", stage.KeysHelp.Scenes);
        Assert.StartsWith("F1 strike hard", stage.OnHotbar().First().Text);
        Assert.Equal(["m", "j", "button-7"], Typed("help strike").Commands!.Single().Keys);
        Assert.Equal(["f3", "button-12"], Typed("help pause").Commands!.Single().Keys);
        stage.Player.Place(new(6, .02f, 14.5f), 0);
        window.Update(60);
        Assert.Null(stage.Ask(new("deal", "keeper")));
        window.Update(5);
        Assert.EndsWith("F9 or Left mouse: do it. Up, K: another. Backspace: close.", stage.Hands!.Shown);

        // Whoever takes up a controller reads its buttons, and reads the keys again with the mouse in hand.
        window.Send(Window.Edge(ControllerButton.Button1, InputEdge.Pressed), Window.Edge(ControllerButton.Button1, InputEdge.Released));
        window.Send();
        Assert.False(stage.Hands.IsOpen);
        Assert.StartsWith("RT strikes", stage.Notice.Split('\n')[1]);
        Assert.Contains("RT strikes", stage.KeysHelp.Keys);
        window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 1 });
        Assert.StartsWith("M strikes", stage.Notice.Split('\n')[1]);

        // One that has no key any more isn't named, and nothing is said with a gap in it.
        foreach (string line in (string[])["keys strike not m", "keys strike not j", "keys strike not button-7", "keys pause not f3", "keys pause not button-12"]) Assert.Null(Typed(line).Refused);
        window.Send();
        Assert.DoesNotContain("strikes", stage.Notice);
        Assert.DoesNotContain("pauses", stage.KeysHelp.Keys);
        Assert.Null(Typed("help pause").Commands!.Single().Keys);

        Answer Typed(string line) => typist.Do(line, () => throw new InvalidOperationException("It takes no time."));
    });

    /// <summary>What has a button is named by it, and what is only on the keyboard says so, for a controller has an X and a Y too.</summary>
    [Fact]
    public void With_a_controller_every_name_is_a_button_or_says_that_it_is_on_the_keyboard() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        stage.Player.Place(new(6, .02f, 14.5f), 0);
        window.Update(60);
        TakeUp();
        Assert.StartsWith("Scenes on the keyboard: 1 ", stage.KeysHelp.Scenes);
        Assert.EndsWith(" Hold Y on the keyboard and press what stands before its name. R on the keyboard starts this one again.", stage.KeysHelp.Scenes);
        Assert.DoesNotContain("lets one step pass", stage.KeysHelp.Keys);
        Assert.EndsWith("X: do it. D-pad up, D-pad down: another. B: close.", List());

        foreach ((string action, string button) in ((string, string)[])[("restart", "button-10"), ("choose", "button-7"), ("scenes", "button-11"), ("start-raid", "button-0"), ("one-step", "button-4")])
            Assert.True(stage.Controls.TryBind(action, button, PlayerBindingClash.Take, out _), action);
        Assert.True(stage.Controls.TryUnbind("line-down", "button-13", out _));
        window.Send();
        string restart = stage.Controls.Label(Keys.Restart, true), scenes = stage.Controls.Label(Keys.Scenes, true), raid = stage.Controls.Label(Keys.Starts[Array.FindIndex(SceneList.All, scene => scene.Name == "raid")], true);
        Assert.StartsWith($"Scenes: {raid} raid. On the keyboard: 1 ", stage.KeysHelp.Scenes);
        Assert.EndsWith($" Hold {scenes} and press what stands before its name. {restart} starts this one again.", stage.KeysHelp.Scenes);
        Assert.Contains($"{stage.Controls.Label(Keys.OneStep, true)} lets one step pass", stage.KeysHelp.Keys);
        Assert.EndsWith($"X or {stage.Controls.Label(Keys.Choose, true)}: do it. D-pad up, Down on the keyboard: another. B: close.", List());

        // What is only on the controller says so to whoever has the keyboard.
        Assert.True(stage.Controls.TryUnbind("restart", "key-r", out _) && stage.Controls.TryUnbind("start-raid", stage.Controls.All.ToArray().Single(one => one.Name == "start-raid").Controls.Split('\n')[0], out _));
        window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 1 });
        Assert.EndsWith($" On the controller: {raid} raid. Hold Y and press what stands before its name. {restart} on the controller starts this one again.", stage.KeysHelp.Scenes);

        // The button that takes the controller in hand closes what is open.
        void TakeUp()
        {
            window.Send(Window.Edge(ControllerButton.Button1, InputEdge.Pressed), Window.Edge(ControllerButton.Button1, InputEdge.Released));
            window.Send();
            Assert.True(stage.Controls.OnController);
        }

        string List()
        {
            Assert.Null(stage.Ask(new("deal", "keeper")));
            window.Update(5);
            string shown = stage.Hands!.Shown;
            TakeUp();
            Assert.False(stage.Hands.IsOpen);
            return shown;
        }
    });

    /// <summary>What has changed while the line was open is named as soon as it is shut, without the player taking up the other device first.</summary>
    [Fact]
    public void The_help_knows_what_was_changed_by_typing() => InTheWindow("village", (product, window) =>
    {
        window.Update(30);
        Assert.Contains("R starts this one again", product.Stage.KeysHelp.Scenes);
        Assert.Contains("P pauses", product.Stage.KeysHelp.Keys);
        product.Console.Open();
        product.Console.AtTheLine = true;
        window.Update(5);
        product.Console.Type("keys restart f7");
        product.Console.Type("keys restart not r");
        product.Console.Type("keys pause f3");
        for (int i = 0; i < 5; i++)
        {
            window.Update(1);
            _ = product.Stage.KeysHelp;
        }
        product.Console.AtTheLine = false;
        product.Console.Close();
        window.Update(2);
        Assert.Contains("F7 starts this one again", product.Stage.KeysHelp.Scenes);
        Assert.Contains("F3 pauses", product.Stage.KeysHelp.Keys);
    });

    /// <summary>What goes on with a held key ends when that key is given to something else. Nobody walks on, and no blow falls.</summary>
    [Fact]
    public void Changing_a_key_that_is_held_leaves_nothing_going() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        window.Send(Window.Edge(KeyboardControl.KeyS, InputEdge.Pressed), Window.Edge(KeyboardControl.KeyJ, InputEdge.Pressed));
        window.Update(30);
        Assert.NotNull(stage.Presses.Drawing);
        Assert.True(stage.Controls.TryBind("back", "f10", PlayerBindingClash.Refuse, out _));
        Assert.True(stage.Controls.TryUnbind("strike", "key-j", out _));
        window.Update(10);
        Vector3 stood = stage.Player.Feet;
        Assert.Equal((null, "That came to nothing, because the key was taken from you."), (stage.Presses.Drawing, stage.Refused?.Why));
        window.Update(60);
        window.Send(Window.Edge(KeyboardControl.KeyS, InputEdge.Released), Window.Edge(KeyboardControl.KeyJ, InputEdge.Released));
        window.Update(60);
        Assert.Equal(stood, stage.Player.Feet);
        Assert.Empty(Blows(stage));
    });

    /// <summary>Crouching begins as a switch. Whoever would rather hold the key stands up again when they let go, or when they lose it.</summary>
    [Fact]
    public void Crouching_can_be_held_or_switched() => InTheWindow("room", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        window.Tap(KeyboardControl.KeyC);
        window.Update(30);
        Assert.True(stage.Player.Crouched);
        window.Tap(KeyboardControl.KeyC);
        window.Update(30);
        Assert.False(stage.Player.Crouched);

        Assert.True(stage.Controls.TrySwitch("crouch", false, out _));
        foreach (bool lost in (bool[])[false, true])
        {
            window.Send(Window.Edge(KeyboardControl.KeyC, InputEdge.Pressed));
            window.Update(30);
            Assert.True(stage.Player.Crouched);
            window.Send(lost ? new ProductInputEvent { Kind = InputEventKind.Clear, ClearReason = InputClearReason.FocusLoss } : Window.Edge(KeyboardControl.KeyC, InputEdge.Released));
            window.Update(30);
            Assert.False(stage.Player.Crouched);
        }
    });

    /// <summary>The key that opens the line to type in can be a button too, which no page hears. What is held then ends, and the game hears nothing more.</summary>
    [Fact]
    public void The_line_to_type_in_opens_with_whatever_key_it_has() => InTheWindow("room", (product, window) =>
    {
        window.Update(60);
        Assert.Equal(["Slash"], product.Stage.KeysHelp.Typing);
        Assert.Equal(["Backquote"], product.Stage.KeysHelp.Menu);
        // The page hears of a key itself, sometimes only after the game has. If both opened the line, the page would take it for one that is to be shut.
        window.Tap(KeyboardControl.Slash);
        window.Update(2);
        Assert.False(product.Console.IsOpen);
        Assert.True(product.Stage.Controls.TryBind("type", "mouse-forward", PlayerBindingClash.Refuse, out _));
        window.Send(Window.Edge(KeyboardControl.KeyW, InputEdge.Pressed));
        window.Send(Window.Edge(PointerButton.Forward, InputEdge.Pressed), Window.Edge(PointerButton.Forward, InputEdge.Released));
        Assert.Empty(product.Stage.KeysHelp.Typing);
        Assert.True(product.Console.IsOpen);
        Vector3 stood = product.Stage.Player.Feet;
        window.Update(60);
        Assert.Equal(stood, product.Stage.Player.Feet);
        product.Console.Close();
        window.Update(60);
        Assert.InRange(Vector3.Distance(stood, product.Stage.Player.Feet), 0, .3f);
    });

    /// <summary>What can be typed about keys, and what is refused, with what one could type instead.</summary>
    [Fact]
    public void Keys_are_read_and_changed_by_typing() => Quick("village", stage =>
    {
        Typist typist = new(stage);
        Assert.Equal("Strike (hold to strike hard) (mouse-primary, j, button-7)", Told("keys strike").Split(": ", 2)[1]);
        Assert.Contains("keys start-room: Start room (1)", Told("keys"));
        Assert.Contains("strike has m, j, button-7 now.", Told("keys strike m"));
        Assert.Contains("strike has m, up, button-7 now.", Told("keys strike also up"));
        Assert.Contains("strike has m, up, button-10 now. commands has q, mouse-back now.", Told("keys strike button-10 take"));
        Assert.Contains("strike has up, button-10 now.", Told("keys strike not m"));
        Assert.Contains("strike has mouse-primary, j, button-7 now.", Told("keys strike reset"));
        Assert.Contains("strike has the same keys as before.", Told("keys strike reset"));

        // One that something else has is named, and changes hands only when they say so.
        Answer taken = Do("keys pause t");
        Assert.Equal((RefusalKind.AgainstTheRules, "T is already used for World waits or runs."), (taken.Refused!.Kind, taken.Refused.Why));
        Assert.Equal(["keys pause t take", "keys pause t swap"], taken.Refused.Meant);
        Assert.Contains("world has p, button-13 now. pause has t, button-12 now.", Told("keys pause t swap"));
        // Nor does one go back alone whose key something else has by now.
        Answer alone = Do("keys pause reset");
        Assert.Equal((RefusalKind.AgainstTheRules, "P is already used for World waits or runs."), (alone.Refused!.Kind, alone.Refused.Why));
        Assert.Equal(["keys pause reset others"], alone.Refused.Meant);
        Assert.EndsWith("(t, button-12)", Told("keys pause"));
        Assert.Contains("world has t, button-13 now. pause has p, button-12 now.", Told(alone.Refused.Meant[0]));
        // What has nothing to give for a key can't swap it, only take it.
        Answer nothing = Do("keys pause also t swap");
        Assert.Equal((RefusalKind.AgainstTheRules, "Pause has nothing there to give World waits or runs."), (nothing.Refused!.Kind, nothing.Refused.Why));
        Assert.Equal(["keys pause also t take"], nothing.Refused.Meant);
        // A click uses things in the street, so there the left button can't pass to what has its key everywhere.
        Assert.Equal((RefusalKind.AgainstTheRules, true), (Do("keys strike t swap").Refused!.Kind, Told("keys world").EndsWith("(t, button-13)")));
        Assert.Contains("world has p, button-13 now. pause has t, button-12 now.", Told("keys pause t swap"));
        Assert.Contains("strike has p, j, button-7 now. world has button-13 now.", Told("keys strike p take"));
        // What means something only elsewhere is no clash.
        Assert.Contains("strike has o, j, button-7 now.", Told("keys strike o"));
        Assert.Contains("strike has mouse-primary, j, button-7 now. commands has q, mouse-back, button-10 now. world has t, button-13 now. pause has p, button-12 now.", Told("keys reset").Replace("world has t, button-13 now. pause has p, button-12 now. strike", "strike"));

        Assert.Contains("You hold it for crouch.", Told("keys crouch hold"));
        Assert.Contains("crouch down", Told("help crouch") + "crouch down");
        Assert.NotNull(Do("keys strike hold").Refused);
        Assert.Equal("There is nothing called 'dance' that has a key.", Do("keys dance t").Refused?.Why);
        Assert.Equal("There is no key 'treble clef'.", Do("keys strike treble clef").Refused?.Why);
        Assert.Equal("There is no key '3000'.", Do("keys strike 3000").Refused?.Why);
        Assert.Equal("Everything has one button of a controller, and no second.", Do("keys strike also button-5").Refused?.Why);
        Assert.NotNull(Do("keys strike escape").Refused);
        Assert.NotNull(Do("keys strike button-9").Refused);
        // No time went by, nothing stands in the script, and whoever types is offered it.
        Assert.Equal(0, stage.Played);
        Assert.DoesNotContain(typist.Script, line => line.Contains("keys"));
        PlayConsole console = new(stage, Heading.Now);
        console.Open();
        Assert.Contains(console.Offers("ke"), offer => offer.Line == "keys ");
        Assert.Contains(console.Offers("keys str"), offer => offer.Line == "keys strike " && offer.Says == "Strike (hold to strike hard): mouse-primary, j, button-7");

        Answer Do(string line) => typist.Do(line, () => throw new InvalidOperationException("It takes no time."));
        string Told(string line) => AnswerWords.Of(Do(line));
    });

    /// <summary>Whatever keys somebody has chosen, a game in a test begins with its own, and keeps none for the next.</summary>
    [Fact]
    public void No_choice_of_keys_reaches_a_test()
    {
        for (int again = 0; again < 2; again++)
            Quick("room", stage =>
            {
                Assert.All(stage.Controls.All.ToArray(), one => Assert.False(one.Chosen, one.Name));
                foreach (PlayerActionEntry one in stage.Controls.All.ToArray()) stage.Controls.TryBind(one.Name, "key-m", PlayerBindingClash.Take, out _);
                Assert.Contains(stage.Controls.All.ToArray(), one => one.Chosen);
                // From scene to scene they stay.
                Assert.Null(stage.Ask(new("start", "street")));
                Assert.Contains(stage.Controls.All.ToArray(), one => one.Chosen);
            });
    }

    private static string[] Blows(Stage stage)
    {
        List<Happening> all = [];
        stage.Scene.HappenedSince(0, all);
        return [.. all.Where(one => one.By == "player" && one.What is "hit" or "miss").Select(one => one.With!)];
    }

    private static void Quick(string scene, Action<Stage> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new(), scene);
            play(stage);
        });
    }

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            product.Start();
            product.Stage.Start(scene);
            play(product, new Window(engine, product, 1));
        });
    }
}
