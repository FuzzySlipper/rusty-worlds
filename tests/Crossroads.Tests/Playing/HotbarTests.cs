using System.Text.Json;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using Wares = Crossroads.Containers.Goods;

namespace Crossroads.Tests.Playing;

/// <summary>The hotbar in the real game: the number keys, the wheel and a controller ask for the same as a key or a word, and a save has it.</summary>
public sealed class HotbarTests
{
    /// <summary>
    /// The same moment in two games, and then a place of the hotbar in one of them and a typed line in the other. A thing by its
    /// name, one by its place in the pack, blows, a rest and something that is only an answer.
    /// </summary>
    [Theory]
    [InlineData("street", KeyboardControl.Digit1, "eat apple", false)]
    [InlineData("street", KeyboardControl.Digit1, "eat apple", true)]
    [InlineData("street", KeyboardControl.Digit2, "use place 1", false)]
    [InlineData("street", KeyboardControl.Digit2, "eat apple", true)]
    [InlineData("street", KeyboardControl.Digit3, "pack", false)]
    [InlineData("village", KeyboardControl.Digit1, "strike hard", false)]
    [InlineData("village", KeyboardControl.Digit1, "strike hard", true)]
    [InlineData("village", KeyboardControl.Digit2, "shoot", false)]
    [InlineData("village", KeyboardControl.Digit2, "shoot", true)]
    [InlineData("village", KeyboardControl.Digit3, "rest 6", true)]
    public void A_place_does_what_the_words_do(string scene, KeyboardControl number, string line, bool waits) => InTheWindow(scene, (product, window) => Play(scene, stage =>
    {
        product.Stage.Play.Waits = stage.Play.Waits = waits;
        GiveApples(product.Stage, 2);
        GiveApples(stage, 2);
        window.Update(61);
        KeepUp();
        Assert.Equal(Window.All(stage), Window.All(product.Stage));
        string before = Window.All(stage);
        window.Send(Edge(number, InputEdge.Pressed), Edge(number, InputEdge.Released));
        Assert.Null(stage.Ask(stage.Actions.Read(line)!.Value));
        window.Update(150);
        KeepUp();
        Assert.Equal((null, null), (product.Stage.Refused?.Why, stage.Refused?.Why));
        Assert.Equal(Window.All(stage), Window.All(product.Stage));
        if (line != "pack") Assert.NotEqual(before, Window.All(stage));

        void KeepUp()
        {
            while (stage.Played < product.Stage.Played - .001) Assert.True(stage.Step(default, 1f / 60));
        }
    }));

    /// <summary>One that acts comes a moment too early, and one long before it can be done.</summary>
    [Theory]
    [InlineData(35, true)]
    [InlineData(5, false)]
    public void A_place_pressed_just_before_a_blow_is_over_is_kept_and_one_long_before_is_not(int after, bool struck) => InTheWindow("village", (product, window) =>
    {
        window.Update(60);
        Tap(window, KeyboardControl.KeyJ);
        window.Update(after);
        Tap(window, KeyboardControl.Digit1);
        window.Update(120);
        List<Happening> all = [];
        product.Stage.Scene.HappenedSince(0, all);
        Assert.Equal(struck ? ["sword", "heavy sword"] : ["sword"], all.Where(one => one.By == "player" && one.What is "hit" or "miss").Select(one => one.With));
        Assert.Equal(struck, product.Stage.Refused is null);
    });

    /// <summary>A thing, a place in the pack, an action and an empty place are the same after a load, and shown at once.</summary>
    [Theory]
    [InlineData("street")]
    [InlineData("village")]
    [InlineData("parish")]
    public void After_a_load_it_is_the_same_and_a_new_game_begins_with_its_own(string scene) => Play(scene, stage =>
    {
        while (stage.Scene.Loads) stage.Scene.Meanwhile();
        string first = Of(stage);
        Assert.Null(stage.Hotbar!.Put(5, new("wait", Much: 2)));
        Assert.Null(stage.Hotbar.Put(1, null));
        stage.GoAlong(2);
        GiveApples(stage, 2);
        string changed = Of(stage);
        Assert.NotEqual(first, changed);
        stage.Reload();
        // The parish's ground loads first, and the world is held for it.
        while (stage.Scene.Loads) stage.Scene.Meanwhile();
        Assert.Equal(changed, Of(stage));
        Assert.Equal(new Asked("wait", Much: 2), stage.Hotbar!.Save().Places[4]);
        Assert.Null(stage.Ask(new("restart")));
        while (stage.Scene.Loads) stage.Scene.Meanwhile();
        Assert.Equal(first, Of(stage));

        static string Of(Stage stage) => JsonSerializer.Serialize(new { Saved = stage.Hotbar!.Save(), Shown = stage.OnHotbar().Select(place => $"{place}") });
    });

    /// <summary>A place reads as one would say it, and is asked for as it is typed.</summary>
    [Fact]
    public void What_lies_on_it_reads_as_one_would_say_it() => Play("village", stage =>
    {
        Hotbar hotbar = stage.Hotbar!;
        foreach ((int place, Asked asked) in ((int, Asked)[])[(5, new("rest", Much: 1)), (6, new("wait", Much: .5)), (7, new("go", "north", 20)), (8, new("strike-hard", "keeper")), (9, new("apply", "bandage", 2))]) Assert.Null(hotbar.Put(place, asked));
        Assert.Equal(["1 strike hard", "2 shoot", "3 rest six hours", "4 apply bandage", "5 rest one hour", "6 wait 0.5 seconds", "7 go north 20 metres", "8 strike hard keeper", "9 apply two bandage"], stage.OnHotbar().Select(place => place.Text));
        Assert.Equal((new Asked("strike-hard"), new Asked("rest", Much: 6)), (hotbar[1], hotbar[3]));
    });

    [Fact]
    public void When_a_thing_runs_out_its_places_say_so_and_when_there_is_more_they_are_as_before() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        (string, string, bool)[] none = [("1 eat apple", "There is no 'apple' here to eat.", false), ("2 place 1 of your pack", "Nothing lies in place 1 of your pack.", false), ("3 pack", "", false)];
        Assert.Equal(none, stage.OnHotbar());
        GiveApples(stage, 2);
        Assert.Equal([("1 eat apple", "", false), ("2 apple 2", "", false), ("3 pack", "", false)], stage.OnHotbar());
        Tap(window, KeyboardControl.Digit2);
        window.Update(300);
        Assert.Equal("2 apple 1", stage.OnHotbar().ElementAt(1).Text);
        Tap(window, KeyboardControl.Digit1);
        window.Update(300);
        Assert.Equal(none, stage.OnHotbar());
        foreach ((KeyboardControl number, string why) in ((KeyboardControl, string)[])[(KeyboardControl.Digit1, none[0].Item2), (KeyboardControl.Digit2, "Nothing lies on place 2."), (KeyboardControl.Digit9, "Nothing lies on place 9.")])
        {
            Tap(window, number);
            window.Update(2);
            Assert.Equal(why, stage.Refused?.Why);
        }
    });

    /// <summary>
    /// Eleven apples lie in two places, and the first is laid ready on the hotbar. By name they eat the others first, and only when
    /// those are gone the ones that were laid ready.
    /// </summary>
    [Fact]
    public void Eating_by_name_leaves_alone_what_was_laid_ready() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        GiveApples(stage, 11);
        Assert.Equal((10, 1), (In(1), In(2)));
        Eat(KeyboardControl.Digit1);
        Assert.Equal((10, 0), (In(1), In(2)));
        GiveApples(stage, 1);
        Assert.Equal((10, 1), (In(1), In(2)));
        Eat(KeyboardControl.Digit2);
        Assert.Equal((9, 1), (In(1), In(2)));
        Eat(KeyboardControl.Digit1);
        Eat(KeyboardControl.Digit1);
        Assert.Equal((8, 0), (In(1), In(2)));

        int In(int place) => (int)(stage.Hotbar!.Pack!.At(place)?.Count ?? 0);
        void Eat(KeyboardControl number)
        {
            Tap(window, number);
            window.Update(300);
        }
    });

    /// <summary>While a blow goes on the places for blows are dim and say why, also when a press would be kept, and afterwards they are bright again.</summary>
    [Fact]
    public void During_a_blow_the_places_for_blows_say_that_it_goes_on() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        // Beside striking hard and shooting there is a rest, and a bandage that they have no use for.
        string[] Whys() => [.. stage.OnHotbar().Take(3).Select(place => place.WhyNot)];
        Assert.Equal(["", "", ""], Whys());
        Tap(window, KeyboardControl.Digit1);
        window.Update(5);
        Assert.Equal(["You are still at your last attack.", "You are still at your last attack."], Whys().Take(2));
        window.Update(300);
        Assert.Equal(["", "", ""], Whys());
    });

    /// <summary>The wheel and the controller go along the row in a world that stands still, and only the button that does it takes time.</summary>
    [Fact]
    public void Choosing_takes_no_time_and_does_nothing() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = true;
        window.Update(60);
        string stood = Window.All(stage);
        Turn(120);
        Assert.Equal(1, stage.Hotbar!.Chosen);
        Turn(-120);
        Assert.Equal(9, stage.Hotbar.Chosen);
        foreach ((ControllerButton button, int place) in ((ControllerButton, int)[])[(ControllerButton.Button15, 1), (ControllerButton.Button15, 2), (ControllerButton.Button14, 1)])
        {
            window.Send(Edge(button, InputEdge.Pressed), Edge(button, InputEdge.Released));
            Assert.Equal(place, stage.Hotbar.Chosen);
        }
        window.Update(30);
        Assert.Equal(stood, Window.All(stage));
        window.Send(Edge(ControllerButton.Button3, InputEdge.Pressed), Edge(ControllerButton.Button3, InputEdge.Released));
        window.Update(120);
        List<Happening> all = [];
        stage.Scene.HappenedSince(0, all);
        Assert.Equal("heavy sword", Assert.Single(all, one => one.By == "player" && one.What is "hit" or "miss").With);

        void Turn(float by) => window.Send(new ProductInputEvent { Kind = InputEventKind.Wheel, Y = by });
    });

    /// <summary>With Y held the numbers start scenes. When the window loses the keyboard meanwhile they are the hotbar's again.</summary>
    [Fact]
    public void The_numbers_belong_to_the_hotbar_unless_Y_is_held() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        window.Send(Edge(Keys.ForScenes, InputEdge.Pressed));
        window.Send(new ProductInputEvent { Kind = InputEventKind.Clear, ClearReason = InputClearReason.FocusLoss });
        Tap(window, KeyboardControl.Digit5);
        window.Update(2);
        Assert.Equal(("village", "Nothing lies on place 5."), (stage.Name, stage.Refused?.Why));
        window.Start(KeyboardControl.Digit1);
        Assert.Equal((SceneList.All[0].Name, null), (stage.Name, stage.Hotbar));
        Tap(window, KeyboardControl.Digit2);
        window.Update(2);
        Assert.Equal((SceneList.All[0].Name, null), (stage.Name, stage.Refused));
    });

    private static void GiveApples(Stage stage, ulong many)
    {
        if (stage.Scene is not StreetScene { Street: var street }) return;
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, Wares.Apple, many)));
    }

    private static void Tap(Window window, KeyboardControl key) => window.Send(Edge(key, InputEdge.Pressed), Edge(key, InputEdge.Released));

    private static ProductInputEvent Edge(Control control, InputEdge edge) => new()
    {
        Kind = control.Key != default ? InputEventKind.Key : control.Mouse != default ? InputEventKind.PointerButton : InputEventKind.ControllerButton,
        Keyboard = control.Key, PointerButton = control.Mouse, ControllerButton = control.Pad, Edge = edge,
    };

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, 1);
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
