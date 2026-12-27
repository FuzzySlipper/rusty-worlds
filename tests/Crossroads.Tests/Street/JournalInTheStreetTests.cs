using System.Numerics;
using System.Text;
using System.Text.Json;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Handling;
using RustyWorlds.Maps;
using RustyWorlds.Playing;
using RustyWorlds.Reading;
using RustyWorlds.Time;

namespace Crossroads.Tests.Street;

/// <summary>The book in the inn, the board and the player's notes in the real game, as docs/screens.md has them.</summary>
public sealed class JournalInTheStreetTests
{
    /// <summary>
    /// With the keys alone, a controller alone, the mouse alone and in words: they read the book and turn a page, write a note, read that,
    /// write something else in it, and take it out.
    /// </summary>
    [Fact]
    public void The_book_and_a_note_are_the_same_in_all_four_ways() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(5);
        Journal journal = stage.Scene.Journal!;
        JournalView view = stage.Notebook!.View;
        string book = StreetTexts.Tides.Id;
        foreach (string how in (string[])["keys", "controller", "mouse", "words"])
        {
            At(stage, StreetMap.Book.Centre, new(-7.1f, .05f, 7.7f));
            window.Update(3);
            Vector3 feet = stage.Player.Feet;
            int from = Pages.At(Pages.Of(StreetTexts.Tides.Words), journal.SpotIn(book)), number = journal.Save().Last + 1;
            switch (how)
            {
                case "keys":
                    Keys_(KeyboardControl.KeyE);
                    window.Update(2);
                    Assert.Equal((book, false), (view.Text?.Id, view.IsFromList));
                    Keys_(KeyboardControl.ArrowRight, KeyboardControl.Backspace);
                    Assert.False(view.IsOpen);
                    Keys_(KeyboardControl.KeyJ, KeyboardControl.KeyN);
                    // The note is typed on the page, which has the keys meanwhile. The line at the bottom says so.
                    Assert.Contains("Ctrl and Enter", stage.Notebook.KeysHelp);
                    Page(new { act = "type", words = "Ask the cow" });
                    Page(new { act = "keep" });
                    break;
                case "controller":
                    Buttons(ControllerButton.Button2);
                    window.Update(2);
                    Buttons(ControllerButton.Button15, ControllerButton.Button1);
                    // The ring opens with a push on the stick, and the journal is one of its lines.
                    window.Send(Window.Edge(ControllerButton.Button10, InputEdge.Pressed));
                    window.Send(Stick(ControllerAxis.Axis0, .7f), Stick(ControllerAxis.Axis1, -.7f));
                    window.Update(1);
                    window.Send(Window.Edge(ControllerButton.Button10, InputEdge.Released));
                    window.Send(Stick(ControllerAxis.Axis0, 0), Stick(ControllerAxis.Axis1, 0));
                    window.Update(1);
                    Assert.True(view.IsOpen, "The ring's line up to the right opens the journal.");
                    Buttons(ControllerButton.Button5);
                    Assert.Contains("A: take it", stage.Notebook.KeysHelp);
                    Letters("Ask the cow");
                    Buttons(ControllerButton.Button5);
                    break;
                case "mouse":
                    // A click uses what they point at, where nothing is struck.
                    window.Send(Window.Edge(PointerButton.Primary, InputEdge.Pressed), Window.Edge(PointerButton.Primary, InputEdge.Released));
                    window.Update(2);
                    Assert.Equal((book, false), (view.Text?.Id, view.IsFromList));
                    Page(new { act = "turn", steps = 1 });
                    Page(new { act = "close" });
                    window.Send(Window.Edge(PointerButton.Back, InputEdge.Pressed), Window.Edge(PointerButton.Back, InputEdge.Released));
                    int at = stage.Quick!.Commands.Shown().ToList().FindIndex(one => one?.Words == "Your journal");
                    window.Send(Payload("commands", new { act = "choose", line = at, words = "Your journal" }));
                    Page(new { act = "new" });
                    Page(new { act = "type", words = "Ask the co" });
                    Page(new { act = "letter", row = 2, column = 2 });
                    Page(new { act = "keep" });
                    break;
                default:
                    Types("read book");
                    Assert.False(view.IsOpen);
                    Types($"journal {book} next");
                    Types("journal write Ask the cow");
                    break;
            }
            Assert.Equal((how, from + 1), (how, Pages.At(Pages.Of(StreetTexts.Tides.Words), journal.SpotIn(book))));
            Assert.Equal((how, number, "Ask the cow"), (how, Assert.Single(journal.Notes).Number, journal.Notes[0].Words));
            switch (how)
            {
                case "keys":
                    Keys_(KeyboardControl.Space);
                    Assert.Equal("Ask the cow", view.OnPage);
                    Keys_(KeyboardControl.KeyE);
                    Page(new { act = "type", words = "Asked her" });
                    Page(new { act = "keep" });
                    break;
                case "controller":
                    Buttons(ControllerButton.Button0);
                    Assert.Equal("Ask the cow", view.OnPage);
                    Buttons(ControllerButton.Button2, ControllerButton.Button2, ControllerButton.Button2, ControllerButton.Button2, ControllerButton.Button2, ControllerButton.Button2, ControllerButton.Button2, ControllerButton.Button2, ControllerButton.Button2);
                    Letters("ed her");
                    Buttons(ControllerButton.Button5);
                    break;
                case "mouse":
                    Page(new { act = "choose", id = $"note-{number}" });
                    Page(new { act = "open" });
                    Page(new { act = "change" });
                    Page(new { act = "type", words = "Asked her" });
                    Page(new { act = "keep" });
                    break;
                default: Types($"journal change {number} Asked her"); break;
            }
            Assert.Equal((how, "Asked her"), (how, Assert.Single(journal.Notes).Words));
            switch (how)
            {
                case "keys": Keys_(KeyboardControl.Delete, KeyboardControl.Delete, KeyboardControl.KeyJ); break;
                case "controller": Buttons(ControllerButton.Button3, ControllerButton.Button3, ControllerButton.Button1); break;
                case "mouse":
                    Page(new { act = "remove" });
                    Page(new { act = "remove" });
                    Page(new { act = "close" });
                    break;
                default:
                    // It asks first.
                    Types($"journal remove {number}");
                    Types($"journal remove {number} no");
                    Assert.Single(journal.Notes);
                    Types($"journal remove {number} yes");
                    break;
            }
            Assert.Equal((how, 0, false), (how, journal.Notes.Count, view.IsOpen));
            // Nobody walked with the keys that turned the pages.
            Assert.Equal((how, feet.X, feet.Z), (how, stage.Player.Feet.X, stage.Player.Feet.Z));
        }

        // The stick isn't needed: the cross goes from letter to letter.
        void Letters(string words)
        {
            LetterPad pad = view.Letters;
            foreach (char letter in words)
            {
                if (letter == ' ')
                {
                    Buttons(ControllerButton.Button3);
                    continue;
                }
                if (char.IsUpper(letter)) To(pad.Rows.Count, LetterPad.Below.ToList().IndexOf("large"));
                char small = char.ToLowerInvariant(letter);
                int row = pad.Rows.ToList().FindIndex(one => one.Contains(small));
                To(row, pad.Rows[row].IndexOf(small));
            }

            void To(int row, int column)
            {
                for (int i = 0; pad.Row != row && i < 9; i++) Buttons(ControllerButton.Button13);
                for (int i = 0; pad.Column != column && i < 12; i++) Buttons(ControllerButton.Button15);
                Buttons(ControllerButton.Button0);
            }
        }

        void Types(string line)
        {
            stage.Typist = new Typist(stage);
            Assert.Null(stage.Typist.Do(line, () => stage.Step(default, 1f / 60)).Refused);
            stage.Typist = null;
        }

        void Page(object data) => window.Send(Payload("journal", data));
        void Keys_(params KeyboardControl[] keys)
        {
            foreach (KeyboardControl key in keys) window.Send(Window.Edge(key, InputEdge.Pressed), Window.Edge(key, InputEdge.Released));
        }
        void Buttons(params ControllerButton[] buttons)
        {
            foreach (ControllerButton button in buttons) window.Send(Window.Edge(button, InputEdge.Pressed), Window.Edge(button, InputEdge.Released));
        }
    });

    /// <summary>Each notice is in the journal once it was read, and only then. After a load everything is there, and the book opens where they stopped.</summary>
    [Fact]
    public void What_was_read_and_written_is_there_after_a_load() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(5);
        At(stage, StreetMap.Board.Centre, StreetMap.AtBoard with { Y = .05f });
        window.Update(2);
        // With a click, as the mouse alone reads it.
        window.Send(Window.Edge(PointerButton.Primary, InputEdge.Pressed), Window.Edge(PointerButton.Primary, InputEdge.Released));
        window.Update(2);
        Assert.Equal((StreetTexts.Gate.Id, StreetTexts.Gate.Words), (stage.Notebook!.View.Text?.Id, stage.Notebook.View.OnPage));
        Assert.Equal([StreetTexts.Gate.Id], stage.Scene.Journal!.Read.Select(one => one.Id));
        stage.Notebook.View.Close();
        Journal journal = stage.Scene.Journal;
        journal.Reads(StreetTexts.Tides.Id, StreetTexts.Tides.Words.IndexOf("OF THE ROAD", StringComparison.Ordinal));
        journal.Add("first");
        journal.Add("second");
        journal.Move(2, -1);

        stage.Reload();
        window.Update(2);
        Journal after = stage.Scene.Journal!;
        Assert.NotSame(journal, after);
        Assert.Equal(["second", "first"], after.Notes.Select(one => one.Words));
        JournalView view = stage.Notebook!.View;
        Assert.False(view.IsOpen);
        view.Open();
        Assert.Equal([("Notices", "About the gate"), ("Books", StreetTexts.Tides.Title), (JournalView.OwnNotes, "second"), (JournalView.OwnNotes, "first")], view.Lines.Select(one => (one.Under, one.Name)));
        view.Open(StreetTexts.Tides.Id);
        Assert.StartsWith("OF THE ROAD", view.OnPage);
    });

    /// <summary>What the world does behind a book is the one line that says so, and a note that is written while it stands still is kept all the same.</summary>
    [Fact]
    public void The_world_goes_on_behind_it_or_waits_or_is_held() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        window.Update(5);
        foreach ((Behind behind, bool goes) in ((Behind, bool)[])[(Behind.GoesOn, true), (Behind.Waits, false), (Behind.Held, false)])
        {
            stage.BehindJournal = behind;
            window.Tap(KeyboardControl.KeyJ);
            Assert.True(stage.Notebook!.IsOpen);
            window.Update(2);
            double before = stage.Played;
            long revision = stage.Scene.Journal!.Revision;
            window.Update(20);
            window.Tap(KeyboardControl.KeyN);
            window.Send(Payload("journal", new { act = "type", words = $"{behind}" }));
            window.Send(Payload("journal", new { act = "keep" }));
            Assert.Equal((behind, goes), (behind, stage.Played > before));
            Assert.True(stage.Scene.Journal.Revision > revision);
            Assert.Contains($"{behind}", stage.Scene.Written());
            window.Tap(KeyboardControl.Backspace);
            Assert.False(stage.Notebook.IsOpen);
        }
    });

    /// <summary>In the parish the player's marks are notes too, with a place, and going from the journal they are off the map.</summary>
    [Fact]
    public void Marks_on_the_maps_stand_in_the_journal() => InTheWindow("parish", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(30);
        MapBook maps = stage.Scene.Maps!;
        maps.Add(maps.Rules.Here.Map!, maps.Rules.Here.Feet, "Left is water");
        window.Tap(KeyboardControl.KeyJ);
        window.Update(1);
        JournalView view = stage.Notebook!.View;
        Assert.Equal((JournalView.OnMaps, "Left is water"), (view.Line!.Value.Under, view.Line.Value.Name));
        window.Tap(KeyboardControl.Space);
        Assert.Contains("on your map", stage.Refused!.Why);
        window.Tap(KeyboardControl.Delete);
        window.Tap(KeyboardControl.Delete);
        Assert.Empty(maps.Marks);
    });

    private static void At(Stage stage, Vector3 thing, Vector3 from)
    {
        stage.Player.Place(from, 0);
        stage.Player.LookAt(thing);
    }

    private static ProductInputEvent Stick(ControllerAxis axis, float far) => new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = axis, X = far };

    private static ProductInputEvent Payload(string page, object data) => new()
    {
        Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes($"worlds.{page}"),
        PayloadContract = Encoding.UTF8.GetBytes($"worlds.{page}.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data, AsJson.Plain),
    };

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play) => Loaded.InTheWindow(scene, play);
}
