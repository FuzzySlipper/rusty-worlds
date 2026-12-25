using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Crossroads.Tests.Village;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;

namespace Crossroads.Tests.Playing;

/// <summary>From the finger to the deed in the real game: what the window sends comes out as the same blows, whatever the machine is doing.</summary>
public sealed class PressesTests
{
    /// <summary>How many steps the blow with the sword and the hard one keep the player from anything else.</summary>
    private const int Blow = 36, Hard = 60;

    /// <summary>
    /// A tap, a press just before the end of that blow, one that is held, and one long before its end. Each frame rate gets the
    /// keys at the same moments of play, and the village ends the same to the last digit.
    /// </summary>
    [Fact]
    public void The_same_blows_at_ten_updates_a_second_at_three_hundred_and_unevenly()
    {
        string ten = Fight(6, null), sixty = Fight(1, null), many = Fight(1, random => random.Next(5) == 0 ? 1u : 0u), uneven = Fight(1, random => (uint)random.Next(0, 4));
        Assert.Equal(sixty, ten);
        Assert.Equal(sixty, many);
        Assert.Equal(sixty, uneven);

        string Fight(uint atOnce, Func<Random, uint>? pace)
        {
            string end = "";
            InTheWindow("village", atOnce, (product, window) =>
            {
                Queue<(int At, Control Control, InputEdge[] Edges)> keys = new([
                    (60, PointerButton.Primary, [InputEdge.Pressed, InputEdge.Released]),
                    (90, KeyboardControl.KeyJ, [InputEdge.Pressed, InputEdge.Released]),
                    (150, PointerButton.Primary, [InputEdge.Pressed]),
                    (180, PointerButton.Primary, [InputEdge.Released]),
                    (192, ControllerButton.Button7, [InputEdge.Pressed, InputEdge.Released])]);
                Random random = new(5);
                int steps = 0;
                // At no pace is a step made beyond a moment at which something is pressed.
                window.Uneven = () => Math.Min(pace?.Invoke(random) ?? atOnce, (uint)((keys.TryPeek(out var next) ? next.At : 300) - steps));
                List<string> blows = [];
                while (steps < 300)
                {
                    double played = product.Stage.Played;
                    ProductInputEvent[] now = keys.TryPeek(out var key) && key.At == steps ? [.. keys.Dequeue().Edges.Select(edge => Edge(key.Control, edge))] : [];
                    window.Send(now);
                    steps += (int)Math.Round((product.Stage.Played - played) * 60);
                    Assert.True(product.Stage.Play.Goes);
                }
                Assert.Equal(["sword", "sword", "heavy sword"], Blows(product));
                Assert.Equal((new Asked("strike"), RefusalKind.NotReady), (product.Stage.Presses.Last!.Value.Asked, product.Stage.Refused!.Kind));
                end = Window.All(product.Stage);
            });
            return end;
        }
    }

    /// <summary>Half a second with the button down and then let go, against the same half second and the same blow typed.</summary>
    [Theory]
    [InlineData(false, 30, "strike hard")]
    [InlineData(true, 30, "strike hard")]
    [InlineData(false, 12, "strike")]
    [InlineData(true, 12, "strike")]
    public void Holding_the_key_and_typing_the_name_come_to_the_same_blow(bool waits, int held, string line) => InTheWindow("village", 1, (product, window) => Play("village", stage =>
    {
        product.Stage.Play.Waits = stage.Play.Waits = waits;
        window.Update(61);
        while (stage.Played < product.Stage.Played - .001) Assert.True(stage.Step(default, 1f / 60));
        Assert.Equal(Window.All(stage), Window.All(product.Stage));
        window.Send(Edge(PointerButton.Primary, InputEdge.Pressed));
        // A waiting world hears of it one update later, and goes on for as long as it is held.
        window.Update(waits ? held : held - 1);
        if (waits) Assert.Equal("The world waits, but for drawing back.", product.Stage.TimeInWords);
        window.Send(Edge(PointerButton.Primary, InputEdge.Released));
        window.Update(90);
        Assert.Null(stage.Ask(new("wait", Much: held / 60d)));
        for (int i = 0; i < held; i++) Assert.True(stage.Step(default, 1f / 60));
        Assert.Null(stage.Ask(stage.Actions.Read(line)!.Value));
        while (stage.Played < product.Stage.Played - .001) Assert.True(stage.Step(default, 1f / 60));
        Assert.Equal(line == "strike" ? ["sword"] : ["heavy sword"], Blows(product));
        Assert.Equal(Window.All(stage), Window.All(product.Stage));
    }));

    [Theory]
    [InlineData(Blow - 1, true)]
    [InlineData(Blow - 17, true)]
    [InlineData(Blow - 20, false)]
    [InlineData(1, false)]
    public void A_blow_pressed_just_before_the_last_one_is_over_is_struck_and_one_long_before_is_not(int after, bool struck) => InTheWindow("village", 1, (product, window) =>
    {
        window.Update(60);
        Tap(window, KeyboardControl.KeyJ);
        window.Update(after);
        Tap(window, KeyboardControl.KeyJ);
        window.Update(2 * Hard);
        Assert.Equal(struck ? ["sword", "sword"] : ["sword"], Blows(product));
    });

    /// <summary>The arrow is asked for first and then the blow, and the other way round.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Two_keys_in_one_update_are_done_in_the_order_in_which_they_went_down(bool arrowFirst) => InTheWindow("village", 1, (product, window) =>
    {
        window.Update(60);
        ProductInputEvent[] blow = [Edge(KeyboardControl.KeyJ, InputEdge.Pressed), Edge(KeyboardControl.KeyJ, InputEdge.Released)], arrow = [Edge(KeyboardControl.KeyK, InputEdge.Pressed), Edge(KeyboardControl.KeyK, InputEdge.Released)];
        window.Send(arrowFirst ? [.. arrow, .. blow] : [.. blow, .. arrow]);
        Crossroads.Village.Village village = ((VillageScene)product.Stage.Scene).Village;
        window.Update(4);
        Assert.Equal(arrowFirst ? "bow" : "sword", village.Roster.TryGet(village.Player, out Rusty.Engine.Entities.Actor? player) ? player.Get<RustyWorlds.Actors.Doing>().Attack?.Name : null);
        Assert.Equal(arrowFirst ? "strike" : "shoot", product.Stage.Presses.Kept?.Do);
    });

    /// <summary>
    /// Each way to lose the keys, with a blow drawn back, another kept, W held and the stick pushed. Afterwards nobody walks and
    /// nothing is struck.
    /// </summary>
    [Theory]
    [InlineData("the console opens")]
    [InlineData("a script begins")]
    [InlineData("the window loses the keyboard")]
    [InlineData("the game pauses")]
    public void Nothing_sticks_when_the_keys_are_lost(string how) => InTheWindow("village", 1, (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        Tap(window, KeyboardControl.KeyK);
        window.Update(20);
        window.Send(Edge(KeyboardControl.KeyW, InputEdge.Pressed), Edge(PointerButton.Primary, InputEdge.Pressed), Edge(KeyboardControl.KeyJ, InputEdge.Pressed), Edge(KeyboardControl.KeyK, InputEdge.Pressed), Stick(-1));
        window.Update(5);
        Assert.NotNull(stage.Presses.Drawing);
        Assert.Equal("shoot", stage.Presses.Kept?.Do);
        switch (how)
        {
            case "the console opens": product.Console.Open(); break;
            case "a script begins": product.Console.Play([Heading.Now.Line, "start village", "wait 1"], new ScriptPace()); break;
            case "the window loses the keyboard": window.Send(new ProductInputEvent { Kind = InputEventKind.Clear, ClearReason = InputClearReason.FocusLoss }); break;
            case "the game pauses": product.Pause(); break;
        }
        window.Update(5);
        Assert.Equal((null, null), (stage.Presses.Kept, stage.Presses.Drawing));
        if (how == "the console opens") Assert.Equal("That came to nothing, because the console took the keys.", stage.Refused?.Why);
        product.Console.Close();
        if (how == "the game pauses") product.Resume();
        Vector3 stood = Vector3.Zero;
        for (int i = 0; i < 200; i++)
        {
            if (i == 100) stood = stage.Player.Feet;
            // The fingers are still where they were, and are lifted now.
            window.Send(i == 110 ? [Edge(KeyboardControl.KeyW, InputEdge.Released), Edge(PointerButton.Primary, InputEdge.Released), Edge(KeyboardControl.KeyJ, InputEdge.Released), Stick(0)] : []);
        }
        Assert.Equal(stood, stage.Player.Feet);
        Assert.DoesNotContain("sword", Blows(product));
        Tap(window, KeyboardControl.KeyJ);
        window.Update(Blow);
        Assert.Contains("sword", Blows(product));
    });

    /// <summary>They walk and open their pack, and stop. With the pack shut they stand there until they press the key or push the stick anew.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Whoever_walks_stops_when_they_open_their_pack(bool stick, bool waits) => InTheWindow("street", 1, (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = waits;
        window.Update(60);
        Assert.True(Goes(Push(true)));
        Tap(window, KeyboardControl.KeyI);
        window.Update(30);
        Assert.True(stage.Hands!.IsOpen);
        Assert.False(Goes());
        Tap(window, KeyboardControl.KeyI);
        window.Update(30);
        Assert.False(stage.Hands.IsOpen);
        Assert.False(Goes());
        window.Send(Push(false));
        Assert.False(Goes());
        Assert.True(Goes(Push(true)));

        ProductInputEvent Push(bool on) => stick ? Stick(on ? -1 : 0) : Edge(KeyboardControl.KeyW, on ? InputEdge.Pressed : InputEdge.Released);

        bool Goes(params ProductInputEvent[] input)
        {
            Vector3 from = stage.Player.Feet;
            window.Send(input);
            window.Update(20);
            return Vector3.Distance(from, stage.Player.Feet) > .3f;
        }
    });

    /// <summary>A list that opens under their finger has the mouse, so the button that was drawn back with strikes nobody when it comes up.</summary>
    [Fact]
    public void What_opens_takes_the_buttons_and_gives_no_blow_back() => InTheWindow("village", 1, (product, window) =>
    {
        Stage stage = product.Stage;
        // Before the keeper at her stall.
        stage.Player.Place(new(6, .02f, 14.5f), 0);
        window.Update(60);
        window.Send(Edge(PointerButton.Primary, InputEdge.Pressed));
        window.Update(5);
        Assert.NotNull(stage.Presses.Drawing);
        Assert.Null(stage.Ask(new("deal", "keeper")));
        window.Update(5);
        Assert.Null(stage.Presses.Drawing);
        Assert.Equal("That came to nothing, because what you look into took the keys.", stage.Refused?.Why);
        window.Send(Edge(PointerButton.Primary, InputEdge.Released));
        window.Update(60);
        Assert.Empty(Blows(product));
    });

    /// <summary>The place on the hotbar opens the list, and the mouse button comes up in the same update. That isn't for the world any more.</summary>
    [Fact]
    public void What_comes_after_the_opening_in_the_same_update_strikes_nobody() => InTheWindow("village", 1, (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Player.Place(new(6, .02f, 14.5f), 0);
        window.Update(60);
        Assert.Null(stage.Hotbar!.Put(5, new Asked("deal", "keeper")));
        window.Send(Edge(PointerButton.Primary, InputEdge.Pressed));
        window.Update(5);
        Assert.NotNull(stage.Presses.Drawing);
        window.Send(Edge(KeyboardControl.Digit5, InputEdge.Pressed), Edge(PointerButton.Primary, InputEdge.Released), Edge(KeyboardControl.KeyK, InputEdge.Pressed), Edge(KeyboardControl.KeyW, InputEdge.Pressed));
        Assert.True(stage.Hands!.IsOpen);
        Vector3 stood = stage.Player.Feet;
        window.Update(60);
        Assert.Equal(stood, stage.Player.Feet);
        Assert.Empty(Blows(product));
    });

    /// <summary>While the list is open neither the sword nor the bow, the hotbar or the feet hear a key, and each is told why. Once it is shut they hear those that are pressed then.</summary>
    [Fact]
    public void While_a_list_is_open_no_key_reaches_the_world() => InTheWindow("village", 1, (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Player.Place(new(6, .02f, 14.5f), 0);
        window.Update(60);
        Assert.Null(stage.Ask(new("deal", "keeper")));
        window.Update(5);
        Vector3 stood = stage.Player.Feet;
        foreach (KeyboardControl key in (KeyboardControl[])[KeyboardControl.KeyJ, KeyboardControl.KeyK, KeyboardControl.Digit1, KeyboardControl.Space])
        {
            Tap(window, key);
            window.Update(2);
            Assert.Equal("The keys belong to what you look into now.", stage.Refused?.Why);
        }
        // The console has them for a while, and gives them back to the list and not to the world.
        product.Console.Open();
        window.Update(5);
        product.Console.Close();
        window.Update(5);
        window.Send(Edge(KeyboardControl.KeyW, InputEdge.Pressed), Stick(-1), Edge(KeyboardControl.KeyK, InputEdge.Pressed));
        window.Update(60);
        Assert.True(stage.Hands!.IsOpen);
        Tap(window, KeyboardControl.KeyQ);
        window.Update(60);
        Assert.False(stage.Hands.IsOpen);
        Assert.Equal(stood, stage.Player.Feet);
        Assert.Empty(Blows(product));
        Tap(window, KeyboardControl.KeyJ);
        window.Send(Edge(KeyboardControl.KeyS, InputEdge.Pressed));
        window.Update(Blow);
        Assert.Contains("sword", Blows(product));
        Assert.NotEqual(stood, stage.Player.Feet);
    });

    /// <summary>
    /// They shut the list and walk away at once, all in one update. What went down after the list shut has them walk, with a key or
    /// with the stick, and what was down before it doesn't.
    /// </summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public void Whoever_shuts_a_list_and_walks_away_at_once_walks(bool after, bool stick, bool walks) => InTheWindow("village", 1, (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Player.Place(new(6, .02f, 14.5f), 0);
        window.Update(60);
        Assert.Null(stage.Ask(new("deal", "keeper")));
        window.Update(5);
        Vector3 stood = stage.Player.Feet;
        float yaw = stage.Player.YawDegrees;
        ProductInputEvent back = stick ? Stick(1) : Edge(KeyboardControl.KeyS, InputEdge.Pressed);
        ProductInputEvent[] shut = [Edge(KeyboardControl.KeyQ, InputEdge.Pressed), Edge(KeyboardControl.KeyQ, InputEdge.Released)];
        window.Send(after ? [.. shut, back] : [back, .. shut]);
        window.Update(60);
        Assert.False(stage.IsOpen);
        Assert.Equal(walks, Vector3.Distance(stood, stage.Player.Feet) > 1);
        Assert.Equal(yaw, stage.Player.YawDegrees);
    });

    /// <summary>All in one update they open their pack and set off, or open it, shut it and set off. Only an open pack keeps them where they are.</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void Whoever_sets_off_in_the_update_that_opens_the_pack_stays(int taps, bool walks) => InTheWindow("village", 1, (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        Vector3 stood = stage.Player.Feet;
        window.Send([.. Enumerable.Range(0, taps * 2).Select(i => Edge(KeyboardControl.KeyI, i % 2 == 0 ? InputEdge.Pressed : InputEdge.Released)), Edge(KeyboardControl.KeyS, InputEdge.Pressed)]);
        window.Update(60);
        Assert.Equal(!walks, stage.IsOpen);
        Assert.Equal(walks, Vector3.Distance(stood, stage.Player.Feet) > 1);
    });

    /// <summary>J is still down from before the console opened. Letting go of it leaves alone the blow that they draw back for with the mouse.</summary>
    [Fact]
    public void A_key_from_before_the_console_lets_go_of_no_blow_since() => InTheWindow("village", 1, (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        window.Send(Edge(KeyboardControl.KeyJ, InputEdge.Pressed));
        window.Update(3);
        product.Console.Open();
        window.Update(3);
        product.Console.Close();
        window.Update(3);
        window.Send(Edge(PointerButton.Primary, InputEdge.Pressed));
        window.Update(5);
        window.Send(Edge(KeyboardControl.KeyJ, InputEdge.Released));
        window.Update(40);
        Assert.NotNull(stage.Presses.Drawing);
        Assert.Empty(Blows(product));
        window.Send(Edge(PointerButton.Primary, InputEdge.Released));
        window.Update(2 * Blow);
        Assert.Equal(["heavy sword"], Blows(product).Distinct());
    });

    /// <summary>At ten updates a second the use key goes down and comes up in one of them.</summary>
    [Fact]
    public void A_quick_tap_of_the_use_key_is_heard_on_a_slow_machine() => InTheWindow("street", 6, (product, window) =>
    {
        product.Stage.Player.Place(StreetMap.PlayerStart with { Y = .05f }, 0);
        window.Update(10);
        Asked use = Assert.Single(product.Stage.Keys, key => key.Name == nameof(KeyboardControl.KeyE)).Asks()!.Value;
        long before = product.Stage.Scene.Happened;
        Refusal? said = product.Stage.Actions.WouldRefuse(use);
        window.Send(Edge(KeyboardControl.KeyE, InputEdge.Pressed), Edge(KeyboardControl.KeyE, InputEdge.Released));
        window.Update(2);
        Assert.True(said is not null ? product.Stage.Refused is not null : product.Stage.Scene.Happened > before, $"{use}: {said?.Why}");
    });

    private static string[] Blows(CrossroadsProduct product)
    {
        List<Happening> all = [];
        product.Stage.Scene.HappenedSince(0, all);
        return [.. all.Where(one => one.By == "player" && one.What is "hit" or "miss").Select(one => one.With!)];
    }

    private static void Tap(Window window, KeyboardControl key) => window.Send(Edge(key, InputEdge.Pressed), Edge(key, InputEdge.Released));

    private static ProductInputEvent Stick(float back) => new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis1, X = back };

    private static ProductInputEvent Edge(Control control, InputEdge edge) => new()
    {
        Kind = control.Key != default ? InputEventKind.Key : control.Mouse != default ? InputEventKind.PointerButton : InputEventKind.ControllerButton,
        Keyboard = control.Key, PointerButton = control.Mouse, ControllerButton = control.Pad, Edge = edge,
    };

    private static void InTheWindow(string scene, uint atOnce, Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, atOnce);
            product.Start();
            product.Stage.Start(scene);
            play(product, window);
        });
    }

    private static void Play(string scene, Action<Stage> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new Crossroads.Player.PlayerTuning(), scene);
            play(stage);
        });
    }
}
