using System.Text;
using System.Text.Json;
using Crossroads.Island;
using Crossroads.Player;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Scenes;

/// <summary>The screen between two scenes, as docs/screens.md has it: answered at once, there until the first picture, and nothing lost when it fails.</summary>
public sealed class LoadingTests
{
    /// <summary>
    /// Whichever step fails, they are where they were, in the very same scene, read why, and can play on and try again. What was made of the
    /// new scene is let go: another try makes all of it anew.
    /// </summary>
    [Fact]
    public void A_load_that_fails_at_any_step_leaves_them_where_they_were() => Loaded.InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        window.Update(30);
        IScene street = stage.Scene;
        PlayerBody player = stage.Player;
        object? journal = stage.Notebook;
        foreach (string step in (string[])[Stage.FailsMaking, Stage.FailsOnGround, Stage.FailsArriving])
        {
            stage.FailsAt = step;
            Go(window);
            string stood = Window.All(stage), written = street.Written()!;
            double played = stage.Played;
            Assert.True(stage.Loading!.IsOpen);
            Assert.InRange(UntilGone(stage, window), 1, 4);
            Assert.Equal((step, "street"), (step, stage.Name));
            Assert.Same(street, stage.Scene);
            Assert.Same(player, stage.Player);
            Assert.Same(journal, stage.Notebook);
            Assert.Equal((step, stood, written, played), (step, Window.All(stage), street.Written(), stage.Played));
            Assert.Contains("you are still in the street", stage.Refused!.Why);
            Assert.Contains("you are still in the street", stage.Notice);
            // They walk on, and can save. Behind them is a wall.
            KeyboardControl walks = step == Stage.FailsOnGround ? KeyboardControl.KeyS : KeyboardControl.KeyW;
            float x = player.Feet.X, z = player.Feet.Z;
            window.Send(Window.Edge(walks, InputEdge.Pressed));
            window.Update(20);
            window.Send(Window.Edge(walks, InputEdge.Released));
            Assert.True(stage.Played > played);
            Assert.True(MathF.Abs(player.Feet.X - x) + MathF.Abs(player.Feet.Z - z) > .2f, step);
            Assert.True(stage.Saves.Save());
            Assert.Equal("street", stage.Saves.In(Saves.ByHand)!.Scene);
        }
        Go(window);
        UntilGone(stage, window);
        Assert.Equal(("village", (string?)null), (stage.Name, stage.Refused?.Why));
    });

    /// <summary>A save that can be read, but not be made a scene of, is found out in the middle of making it.</summary>
    [Fact]
    public void A_damaged_save_leaves_them_where_they_were()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            SavedGame game;
            using (Stage first = new(engine, new PlayerTuning(), "street"))
            {
                Assert.True(first.Saves.Save());
                game = first.Saves.In(Saves.ByHand)!;
            }
            InMemory store = new();
            // Nobody is in it.
            store.Begin(Saves.ByHand, (game with { Text = "{}" }).Bytes);
            foreach (bool shows in (bool[])[true, false])
            {
                using Stage stage = new(engine, new PlayerTuning(), "room", store) { Loading = shows ? new() : null };
                IScene room = stage.Scene;
                if (shows)
                {
                    Assert.Null(stage.Ask(new("load", Saves.ByHand)));
                    while (stage.Loads([], 1d / 60)) { }
                    Assert.Contains("you are still in the room", stage.Refused!.Why);
                }
                // Without anybody who looks there is no screen, and whoever asked hears of it.
                else Assert.ThrowsAny<Exception>(() => stage.Ask(new("load", Saves.ByHand)));
                Assert.Same(room, stage.Scene);
                Assert.True(stage.Step(default, 1f / 60) || stage.Play.Waits);
            }
        });
    }

    /// <summary>What was made before it failed is let go, or its lamps would shine on into the scene they are in.</summary>
    [Fact]
    public void Half_a_scene_is_let_go()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            BoxWorld world;
            using (Making making = new(engine, new()))
            {
                world = making.World([new(default, new(4, 1, 4), new(1, 1, 1, 1))]);
                _ = world.Ways(new(-2, -1, -2), new(2, 2, 2));
            }
            Assert.ThrowsAny<Exception>(() => world.Ways(new(-2, -1, -2), new(2, 2, 2)));
        });
    }

    /// <summary>
    /// The update in which they press shows the screen. While it is there no time passes, no key, click or save does anything, and whoever quits
    /// has the scene they were in saved.
    /// </summary>
    [Fact]
    public void Nothing_else_goes_on_meanwhile() => Loaded.InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        window.Update(30);
        stage.LoadsSlowly = true;
        double played = stage.Played;
        string stood = Window.All(stage);
        float yaw = stage.Player.YawDegrees;
        Go(window, updates: 1);
        Assert.Equal("To the village: It is made ready.", stage.Loading!.InWords);
        played = stage.Played;
        stood = Window.All(stage);
        window.Send(Window.Edge(KeyboardControl.KeyW, InputEdge.Pressed), new() { Kind = InputEventKind.PointerDelta, X = 40, Y = 5 });
        foreach (KeyboardControl key in (KeyboardControl[])[KeyboardControl.KeyJ, KeyboardControl.KeyQ, KeyboardControl.KeyI, KeyboardControl.KeyR, KeyboardControl.KeyP]) window.Tap(key);
        window.Send(Page(new { act = "choose", line = 0, words = "Your journal" }));
        window.Update(5);
        Assert.True(stage.Loading.IsOpen);
        Assert.Equal(("street", played, stood, yaw, false), (stage.Name, stage.Played, Window.All(stage), stage.Player.YawDegrees, stage.Paused));
        Assert.Equal((false, false, false), (stage.Notebook!.IsOpen, stage.Quick!.IsOpen, stage.Hands!.IsOpen));
        product.Shutdown();
        Assert.Equal((Saves.Quitting, "street"), (stage.Saves.Kept[^1].Reasons[0], stage.Saves.Kept[^1].Scene));
    });

    /// <summary>
    /// With the mouse alone, a controller alone, the keys alone and in words they go to another scene, from one with a hotbar and from one
    /// without. The update in which they choose shows the screen.
    /// </summary>
    [Theory]
    [InlineData("room")]
    [InlineData("street")]
    public void Another_scene_is_reached_in_all_four_ways(string from) => Loaded.InTheWindow(from, (product, window) =>
    {
        Stage stage = product.Stage;
        foreach (string how in (string[])["mouse", "controller", "keys", "words"])
        {
            window.Update(5);
            switch (how)
            {
                case "mouse":
                    Tap(PointerButton.Back);
                    foreach (string line in (string[])["More", "Another scene", "containers"]) window.Send(Page(new { act = "choose", line = Line(line), words = line }));
                    break;
                case "controller":
                    Tap(ControllerButton.Button10);
                    foreach (string line in (string[])["More", "Another scene", "containers"])
                    {
                        for (int i = 0; i < 20 && stage.Quick!.Commands.Pointed != Line(line); i++) Tap(ControllerButton.Button15);
                        Tap(ControllerButton.Button2);
                    }
                    break;
                case "keys":
                    window.Send(Window.Edge(Keys.Scenes.Key, InputEdge.Pressed));
                    Tap(KeyboardControl.Digit2);
                    break;
                default:
                    product.Console.Type("start containers");
                    window.Send();
                    break;
            }
            Assert.Equal((how, "To the containers"), (how, stage.Loading!.Facts?.Title));
            window.Send(Window.Edge(Keys.Scenes.Key, InputEdge.Released));
            UntilGone(stage, window);
            Assert.Equal((how, "containers"), (how, stage.Name));
            if (how == "words") return;
            stage.Start(from);
        }

        void Tap(ActionControl key) => window.Send(Window.Edge(key, InputEdge.Pressed), Window.Edge(key, InputEdge.Released));
        int Line(string words) => stage.Quick!.Commands.Shown().ToList().FindIndex(one => one?.Words == words);
    });

    /// <summary>
    /// What was open isn't on the page beneath the screen, where a key could still reach it and what the page asks for is lost. It is there again
    /// when nothing came of the loading, and then the page asks anew (tests/ui/worlds-map.test.mjs).
    /// </summary>
    [Fact]
    public void What_is_open_is_put_aside_meanwhile() => Loaded.InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(5);
        window.Tap(KeyboardControl.KeyJ);
        Assert.Same(stage.Notebook!.View, product.OnPage.Journal);
        (stage.LoadsSlowly, stage.FailsAt) = (true, Stage.FailsOnGround);
        Assert.Null(stage.Ask(new("start", "village")));
        window.Update(1);
        Assert.Equal((true, true), (stage.Loading!.IsOpen, stage.Notebook.IsOpen));
        Assert.Equal(default, product.OnPage);
        UntilGone(stage, window);
        Assert.Equal(("street", true), (stage.Name, stage.Refused is not null));
        Assert.Same(stage.Notebook.View, product.OnPage.Journal);
    });

    /// <summary>
    /// When the Engine's count stands still, the screen stays and says so, and the fault is in the log and in the console. They can go on all the same
    /// with the key, with a click and by typing. It goes by itself when the count comes after all, and one that is slow is only waited for.
    /// </summary>
    [Fact]
    public void An_Engine_that_stops_getting_on_locks_nobody_out()
    {
        ulong drawn = 514;
        List<string> log = [];
        Loaded.InTheWindow("room", (product, window) =>
        {
            Stage stage = product.Stage;
            PlayConsole console = product.Console;
            product.Log = log.Add;
            int stood = 0;
            foreach (string how in (string[])["key", "controller", "click", "words", "by itself"])
            {
                string to = stage.Name == "village" ? "street" : "village";
                Assert.Null(stage.Ask(new("start", to)));
                window.Update(29 * 60);
                // Before it says anything, no key goes on.
                window.Tap(KeyboardControl.KeyE);
                Assert.Equal((2 * stood, null), (log.Count, stage.Loading!.Facts!.Trouble));
                window.Update(3 * 60);
                Assert.Matches("^The picture has been standing still for 3[12] seconds\\.", stage.Loading.Facts!.Trouble);
                Assert.Equal(2 * stood++ + 1, log.Count);
                Assert.StartsWith($"The loading screen of '{to}' waits for the Engine to have drawn the scene, and its count has stood at 514 of 631 for 30.0 s", log[^1]);
                Assert.Equal($"{log[^1]} \"go on\" goes on all the same.", console.Since(0).Entries.Last(one => one.Wrong == true).Says);
                window.Tap(KeyboardControl.KeyJ);
                Assert.NotNull(stage.Loading.Facts!.Trouble);
                switch (how)
                {
                    case "key": window.Tap(KeyboardControl.KeyE); break;
                    case "controller": window.Send(Window.Edge(ControllerButton.Button2, InputEdge.Pressed), Window.Edge(ControllerButton.Button2, InputEdge.Released)); break;
                    case "click": window.Send(Page(new { act = "go-on" }, "worlds.loading")); break;
                    case "words":
                        Assert.Contains("Type \"go on\" to do that.", ((ITypedGame)stage).Loading);
                        Assert.Equal("E", stage.GoesOnBy);
                        console.Open();
                        // Now an E is a letter in the line.
                        window.Tap(KeyboardControl.KeyE);
                        Assert.Equal("", stage.GoesOnBy);
                        Assert.NotNull(stage.Loading.Facts!.Trouble);
                        long line = console.Type("Go on");
                        Assert.Equal("You go on without it.", console.Since(0).Entries.Single(one => one.To == line).Says);
                        break;
                    default: drawn = 631; break;
                }
                Assert.InRange(UntilGone(stage, window), 1, 12);
                Assert.StartsWith(how == "by itself" ? $"The Engine gets on with '{to}' again: its count had stood for 3" : $"The loading screen of '{to}' was left without", log[^1]);
                Assert.Equal(log[^1], console.Since(0).Entries.Last(one => one.Wrong == true).Says);
                console.Close();
                Assert.Equal((how, to, null, null), (how, stage.Name, stage.Refused?.Why, stage.Hands?.Search is { IsOpen: true } ? "a list opened" : null));
                stage.Play.Waits = false;
                double played = stage.Played;
                window.Update(20);
                Assert.True(stage.Played > played);
            }

            // What fails by the game's own doing is still a failure, and no fault of the Engine's.
            drawn = 625;
            stage.FailsAt = Stage.FailsOnGround;
            Assert.Null(stage.Ask(new("start", "street")));
            Assert.InRange(UntilGone(stage, window), 1, 4);
            Assert.Contains("you are still in the village", stage.Refused!.Why);

            // It gets on by one a little sooner than they lose patience.
            Assert.Null(stage.Ask(new("start", "street")));
            for (; drawn < 631; drawn++)
            {
                window.Update(29 * 60);
                Assert.Equal((true, null), (stage.Loading!.IsOpen, stage.Loading.Facts!.Trouble));
            }
            Assert.InRange(UntilGone(stage, window), 1, 20);
            Assert.Equal(("street", stood), (stage.Name, log.Count / 2));
        }, () => new(drawn, 631, 0, 0));
    }

    /// <summary>The console can be shut and opened again while the screen stands there, whichever scene they came from. The screen is there all the same.</summary>
    [Fact]
    public void The_console_can_be_shut_while_it_stands() => Loaded.InTheWindow("room", (product, window) =>
    {
        Stage stage = product.Stage;
        PlayConsole console = product.Console;
        foreach (string to in (string[])["parish", "street", "village", "parish"])
        {
            console.Type($"start {to}");
            window.Update(33 * 60);
            Assert.NotNull(stage.Loading!.Facts?.Trouble);
            console.Close();
            window.Update(5);
            Assert.Equal((false, true), (console.IsOpen, stage.Loading.IsOpen));
            console.Open();
            window.Update(5);
            console.Close();
            window.Tap(KeyboardControl.KeyE);
            Assert.InRange(UntilGone(stage, window), 1, 4);
            Assert.Equal(to, stage.Name);
            window.Update(20);
        }
    }, () => new(514, 631, 0, 0));

    /// <summary>The Engine's own way of beginning anew doesn't wait for a scene that was on its way in.</summary>
    [Fact]
    public void Beginning_anew_calls_it_off() => Loaded.InTheWindow("room", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.LoadsSlowly = true;
        Go(window);
        window.Update(5);
        Assert.True(stage.Loading!.IsOpen);
        product.Restart();
        Assert.Equal(("room", false), (stage.Name, stage.Loading.IsOpen));
        window.Update(5);
        Assert.Equal("room", stage.Name);
    });

    /// <summary>In words they are told that it is loading, and what. What they typed meanwhile, also what only reads, comes after it.</summary>
    [Fact]
    public void Typed_lines_wait_for_it() => Loaded.InTheWindow("room", (product, window) =>
    {
        Stage stage = product.Stage;
        PlayConsole console = product.Console;
        stage.LoadsSlowly = true;
        long start = console.Type("start street");
        window.Update(2);
        Assert.True(stage.Loading!.IsOpen);
        long look = console.Type("look"), go = console.Type("journal write Here at last");
        Assert.Contains(console.Since(0).Entries, one => one.Says.Contains("To the street: It is made ready."));
        Assert.True(console.Since(0).Loads);
        window.Update(5);
        Assert.DoesNotContain(console.Since(0).Entries, one => one.To is not null);
        for (int i = 0; i < 400 && !console.Since(0).Entries.Any(one => one.To == go); i++) window.Update(1);
        ConsoleEntry[] said = [.. console.Since(0).Entries];
        Assert.Equal([start, look, go], said.Where(one => one.To is not null).Select(one => one.To!.Value));
        Assert.StartsWith("A street inside", said.First(one => one.To == start).Says);
        Assert.Contains("Now: street", said.First(one => one.To == look).Says);
        Assert.Single(stage.Scene.Journal!.Notes);

        // One that fails is over too, and says why.
        stage.FailsAt = Stage.FailsOnGround;
        long village = console.Type("start village");
        for (int i = 0; i < 400 && !console.Since(0).Entries.Any(one => one.To == village); i++) window.Update(1);
        Assert.Contains("you are still in the street", console.Since(0).Entries.First(one => one.To == village).Says);
    });

    /// <summary>An island takes many updates. The screen is there until its ground carries and everything about them is drawn, and the old scene until then.</summary>
    [Fact]
    public void It_stays_until_there_is_ground_to_stand_on()
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = Loaded.Open(host, "room");
        Stage stage = product.Stage;
        bool asked = false;
        for (int i = 0; i < 60_000; i++)
        {
            bool over = host.Call(_ =>
            {
                window.GoOn();
                if (!asked)
                {
                    asked = true;
                    window.Start(KeyboardControl.Digit0, arrives: false);
                }
                else window.Update(1);
                if (stage.Loading!.IsOpen) return false;
                IslandScene island = Assert.IsType<IslandScene>(stage.Scene);
                Assert.Equal((false, true), (island.Loads, island.IsDrawn));
                Assert.NotNull(island.Ground.FloorUnder(stage.Player.Feet, 1, 2));
                return true;
            });
            if (over)
            {
                host.Call(_ => product.Dispose());
                return;
            }
            Thread.Sleep(1);
        }
        Assert.Fail("It never came.");
    }

    /// <summary>To the village, with the keys. Counted in updates, for no clock says how long it may take.</summary>
    private static void Go(Window window, int updates = 0)
    {
        window.Send(Window.Edge(Keys.Scenes.Key, InputEdge.Pressed));
        window.Send(Window.Edge(KeyboardControl.Digit5, InputEdge.Pressed), Window.Edge(KeyboardControl.Digit5, InputEdge.Released), Window.Edge(Keys.Scenes.Key, InputEdge.Released));
        window.Update(updates);
    }

    /// <summary>What a page sends for a click, and that of the ring if nothing else is said.</summary>
    private static ProductInputEvent Page(object click, string intent = "worlds.commands") => new()
    {
        Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes(intent),
        PayloadContract = Encoding.UTF8.GetBytes($"{intent}.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(click),
    };

    private static int UntilGone(Stage stage, Window window)
    {
        for (int i = 1; i < 1000; i++)
        {
            window.Update(1);
            if (!stage.Loading!.IsOpen) return i;
        }
        throw new InvalidOperationException("It never went.");
    }
}
