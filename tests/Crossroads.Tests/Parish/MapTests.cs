using System.Numerics;
using System.Text;
using System.Text.Json;
using Crossroads.Parish;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Commands;
using RustyWorlds.Maps;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Tests.Parish;

/// <summary>The compass and the maps in the real game, as docs/screens.md has them.</summary>
public sealed class MapTests
{
    /// <summary>
    /// With the keys alone, a controller alone, the mouse alone and in words the same comes of it: a mark a little to the east of where they
    /// stand, which then says something else, and is taken out again.
    /// </summary>
    [Fact]
    public void A_mark_is_put_worded_and_taken_out_the_same_in_all_four_ways() => InTheWindow((product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(30);
        MapBook book = stage.Scene.Maps!;
        MapView map = stage.Map!;
        Vector3 feet = stage.Player.Feet;
        foreach (string how in (string[])["keys", "controller", "mouse", "words"])
        {
            Vector3 from = book.Rules.Here.Feet;
            int number = book.Save().Last + 1;
            switch (how)
            {
                case "keys":
                    Keys_(KeyboardControl.KeyM);
                    Assert.Equal(new Vector2(from.X, from.Z), map.Centre);
                    Keys_(KeyboardControl.ArrowRight, KeyboardControl.ArrowRight, KeyboardControl.Equal, KeyboardControl.Space);
                    // On a keyboard the words are typed on the page, which has the keys meanwhile. The line at the bottom says so.
                    Assert.Contains("Enter: write that", stage.MapKeysHelp);
                    Page(new { act = "mark", map = ParishMaps.Land, words = "Danger" });
                    break;
                case "controller":
                    Buttons(ControllerButton.Button7);
                    window.Send(Stick(1));
                    window.Update(10);
                    window.Send(Stick(0));
                    Buttons(ControllerButton.Button7, ControllerButton.Button0);
                    Assert.Contains("A: write that", stage.MapKeysHelp);
                    Buttons(ControllerButton.Button15, ControllerButton.Button15, ControllerButton.Button0);
                    break;
                case "mouse":
                    // The ring opens with a button of the mouse, and its line for the map is clicked on.
                    window.Send(Window.Edge(PointerButton.Back, InputEdge.Pressed), Window.Edge(PointerButton.Back, InputEdge.Released));
                    int line = stage.Quick!.Commands.Shown().ToList().FindIndex(one => one?.Words == "Your map");
                    window.Send(Payload("commands", new { act = "choose", line, words = "Your map" }));
                    Page(new { act = "zoom", map = ParishMaps.Land, steps = 1, about = true, x = from.X, y = from.Z });
                    Page(new { act = "spot", map = ParishMaps.Land, x = from.X + 4, y = from.Z });
                    Page(new { act = "mark", map = ParishMaps.Land });
                    Page(new { act = "word", map = ParishMaps.Land, steps = 2 });
                    Page(new { act = "mark", map = ParishMaps.Land, words = "" });
                    break;
                default:
                    Types("map mark 4 east Danger");
                    break;
            }
            MapMark mark = Assert.Single(book.Marks);
            Assert.Equal((how, number, "Danger", ParishMaps.Land), (how, mark.Number, mark.Words, mark.Map));
            Assert.True(mark.At.X - from.X is > .5f and < 40 && MathF.Abs(mark.At.Z - from.Z) < .01f, $"{how}: {mark.At} from {from}");
            stage.Compass!.Look();
            Assert.Contains(stage.Compass.Marks.ToArray(), one => one.Point.Id == mark.Id && one.Says.EndsWith("east"));
            switch (how)
            {
                case "keys":
                    Keys_(KeyboardControl.Space);
                    Page(new { act = "mark", map = ParishMaps.Land, words = "Way on" });
                    break;
                case "controller":
                    Buttons(ControllerButton.Button0, ControllerButton.Button15, ControllerButton.Button0);
                    break;
                case "mouse":
                    Page(new { act = "point", map = ParishMaps.Land, id = mark.Id });
                    Page(new { act = "mark", map = ParishMaps.Land });
                    // The word that stands ready is taken with the arrow beside it, and then the page sends none of its own.
                    Page(new { act = "word", map = ParishMaps.Land, steps = 1 });
                    Page(new { act = "mark", map = ParishMaps.Land, words = "" });
                    break;
                default:
                    Types($"map change {number} Way on");
                    break;
            }
            Assert.Equal((how, "Way on"), (how, Assert.Single(book.Marks).Words));
            switch (how)
            {
                case "keys": Keys_(KeyboardControl.Delete, KeyboardControl.Delete, KeyboardControl.KeyM); break;
                case "controller": Buttons(ControllerButton.Button3, ControllerButton.Button3, ControllerButton.Button1); break;
                case "mouse":
                    Page(new { act = "remove", map = ParishMaps.Land });
                    Page(new { act = "remove", map = ParishMaps.Land });
                    Page(new { act = "close", map = ParishMaps.Land });
                    break;
                default:
                    // It asks first.
                    Types($"map remove {number}");
                    Types($"map remove {number} no");
                    Assert.Single(book.Marks);
                    Types($"map remove {number} yes");
                    break;
            }
            Assert.Equal((how, 0, false), (how, book.Marks.Count, map.IsOpen));
        }
        // Nobody walked with the keys that moved the map.
        Assert.Equal(new Vector2(feet.X, feet.Z), new Vector2(stage.Player.Feet.X, stage.Player.Feet.Z));

        void Types(string line)
        {
            stage.Typist = new Typist(stage);
            Assert.Null(stage.Typist.Do(line, NoStep).Refused);
            stage.Typist = null;
        }

        void Page(object data) => window.Send(Payload("map", data));
        void Keys_(params KeyboardControl[] keys)
        {
            foreach (KeyboardControl key in keys) window.Send(Window.Edge(key, InputEdge.Pressed), Window.Edge(key, InputEdge.Released));
        }
        void Buttons(params ControllerButton[] buttons)
        {
            foreach (ControllerButton button in buttons) window.Send(Window.Edge(button, InputEdge.Pressed), Window.Edge(button, InputEdge.Released));
        }
    });

    /// <summary>What the world does behind the map is the one line that says so.</summary>
    [Fact]
    public void The_world_goes_on_behind_it_or_waits_or_is_held() => InTheWindow((product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        window.Update(30);
        foreach ((Behind behind, bool goes) in ((Behind, bool)[])[(Behind.GoesOn, true), (Behind.Waits, false), (Behind.Held, false)])
        {
            stage.BehindMap = behind;
            window.Tap(KeyboardControl.KeyM);
            Assert.True(stage.Map!.IsOpen);
            window.Update(2);
            double before = stage.Played;
            window.Update(30);
            Assert.Equal((behind, goes), (behind, stage.Played > before));
            // The keys for the map work all the same.
            Vector2 centre = stage.Map.Centre;
            window.Tap(KeyboardControl.ArrowLeft);
            Assert.True(stage.Map.Centre.X < centre.X);
            window.Tap(KeyboardControl.Backspace);
            Assert.False(stage.Map.IsOpen);
        }
    });

    /// <summary>
    /// The cellar's map has only what they have looked at, on it and after a save. Those of the parish aren't on the compass down there, nor is
    /// what lies above in the cave, which is on the same ground.
    /// </summary>
    [Fact]
    public void The_cellar_draws_itself_as_they_look_and_stays_so_after_a_save() => TripsTests.Play((stage, scene) =>
    {
        Visit("cellar");
        for (int i = 0; i < 90; i++) stage.Step(default, 1f / 60);
        MapBook book = scene().Maps;
        SeenMap cellar = book.Seen(ParishMap.Cellar)!;
        // They face west, to the foot of the ladder, and the east of it is behind them.
        Vector3 zero = ParishMap.Down.Zero.Feet;
        Assert.Equal((SeenMap.Open, SeenMap.Solid, SeenMap.Unseen), (cellar.At(zero + new Vector3(.8f, 0, 2)), cellar.At(zero + new Vector3(-.1f, 0, 2)), cellar.At(zero + new Vector3(5.1f, 0, 2))));
        // The beam in front of the ladder is over their heads and no wall.
        Assert.Equal(SeenMap.Open, cellar.At(zero + new Vector3(1.25f, 0, 2)));
        Assert.Equal(["ladder"], Pointed());
        Assert.Equal([ParishMaps.Land, ParishMap.Cellar], book.Rules.Maps.Select(one => one.Id));
        Assert.Null(book.Add(ParishMap.Cellar, book.Rules.Here.Feet, "Turnips"));
        string[] drawn = Tiles(book);

        stage.Reload();
        for (int i = 0; i < 600 && scene().Loads; i++) stage.Meanwhile();
        Assert.Equal(drawn, Tiles(scene().Maps));
        Assert.Equal("Turnips", Assert.Single(scene().Maps.Marks).Words);
        stage.Player.LookBy(180, 0);
        for (int i = 0; i < 90; i++) stage.Step(default, 1f / 60);
        Assert.Equal(SeenMap.Solid, scene().Maps.Seen(ParishMap.Cellar)!.At(zero + new Vector3(5.1f, 0, 2)));

        Visit("cave");
        Assert.Equal(["cave-mouth"], Pointed());
        Visit("hamlet");
        Assert.Contains("pump", Pointed());
        Assert.DoesNotContain("mark-1", Pointed());
        // The mark is on the map of the cellar still, and can be looked at from here.
        stage.Ask(new(Stage.MapAction));
        stage.Map!.Open(ParishMap.Cellar);
        Assert.Contains(stage.Map.Shown, one => one.Name == "Turnips");

        void Visit(string place)
        {
            Assert.Null(stage.Ask(new("visit", place)));
            for (int i = 0; i < 600 && scene().Loads; i++) stage.Meanwhile();
            Assert.False(scene().Loads);
            stage.Step(default, 1f / 60);
        }

        string[] Pointed()
        {
            stage.Compass!.Look();
            return [.. stage.Compass.Marks.ToArray().Select(one => one.Point.Id)];
        }

        static string[] Tiles(MapBook of) => [.. of.Save().Seen[ParishMap.Cellar].Select(tile => $"{tile.At} {tile.Squares}")];
    });

    private static bool NoStep() => throw new InvalidOperationException("It takes no time.");

    private static ProductInputEvent Stick(float right) => new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis0, X = right };

    private static ProductInputEvent Payload(string page, object data) => new()
    {
        Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes($"worlds.{page}"),
        PayloadContract = Encoding.UTF8.GetBytes($"worlds.{page}.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data, AsJson.Plain),
    };

    private static void InTheWindow(Action<CrossroadsProduct, Window> play) => Loaded.InTheWindow("parish", play);
}
