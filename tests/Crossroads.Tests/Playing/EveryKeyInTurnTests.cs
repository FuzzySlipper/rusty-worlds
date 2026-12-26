using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;
using static Crossroads.Tests.Playing.KeysAndWordsTests;

namespace Crossroads.Tests.Playing;

/// <summary>The longest of the tests with keys and words, in a class of its own so that the others go on beside it.</summary>
public sealed class EveryKeyInTurnTests
{
    private const float Step = 1f / 60;

    public static TheoryData<string, bool> NamesTwice
    {
        get
        {
            TheoryData<string, bool> both = [];
            foreach ((string Name, string, Func<Making, IScene>) scene in SceneList.All)
            {
                both.Add(scene.Name, false);
                both.Add(scene.Name, true);
            }
            return both;
        }
    }

    /// <summary>
    /// Each key in turn in the window, and what it stands for in words beside it, in a world that waits. The keys that start
    /// scenes are the same everywhere, so one scene tries them for all. The same once the player has given everything another key.
    /// </summary>
    [Theory]
    [MemberData(nameof(NamesTwice))]
    public void The_same_by_key_and_in_words_ends_the_same(string scene, bool changed)
    {
        const int While = 45;
        using EngineTestHost keys = Loaded.Host(), words = Loaded.Host();
        (CrossroadsProduct product, Window window) = Loaded.Open(keys, scene);
        Stage stage = Loaded.Begin(words, scene);
        stage.Play.Waits = true;
        Dictionary<string, ActionControl> given = changed ? keys.Call(_ => GiveOthers(product.Stage)) : [];
        Both("they land", [], null);
        foreach ((InputAction way, Asked held) in stage.WalkingKeys)
        {
            ActionControl key = Of(way).First();
            keys.Call(_ =>
            {
                window.GoOn();
                window.Send(Edge(key, InputEdge.Pressed));
                window.Update(While);
                window.Send(Edge(key, InputEdge.Released));
            });
            words.Call(_ =>
            {
                Update(held with { Much = While * Step });
                Live(While + 1);
            });
            Both(way.Name, [], null);
        }
        foreach ((string name, ActionControl control) in stage.Keys.OrderBy(key => key.Actions is ["start"]).SelectMany(key => Of(key.Action).Select(control => (key.Name, control))).ToArray())
        {
            // The key as the scene now playing has it, since one of them began the scene again.
            Key key = Array.Find(stage.Keys, key => key.Name == name)!;
            bool starts = key.Actions is ["start"];
            if (starts && scene != "room") continue;
            // One that can also be held does nothing until it is let go.
            ProductInputEvent[] tap = [Edge(control, InputEdge.Pressed), Edge(control, InputEdge.Released)];
            if (starts) tap = [Edge(Of(Keys.Scenes).First(), InputEdge.Pressed), .. tap, Edge(Of(Keys.Scenes).First(), InputEdge.Released)];
            // A guard is up for as long as its key is held, and a tap of it is the plain word.
            Both(key.Name, tap, key.Actions is ["guard"] ? new Asked("guard") : words.Call(_ => key.Asks()), late: key.Actions.Count > 1 && key.Stands is not null, ahead: starts ? 1 : 0);
            // On the morning of the note nothing happens for so long that they would still be waiting while the next keys are tried.
            if (key.Name == Keys.UntilNews.Name && scene == "note")
            {
                keys.Call(_ => product.Stage.Play.Stop());
                words.Call(_ => stage.Play.Stop());
            }
            // The map that it opens has keys of its own.
            if (key.Name == Keys.Journal.Name)
            {
                keys.Call(_ => product.Stage.Notebook!.View.Close());
                words.Call(_ => stage.Notebook!.View.Close());
            }
            if (key.Name == Keys.Map.Name)
            {
                keys.Call(_ => product.Stage.Map!.Close());
                words.Call(_ => stage.Map!.Close());
            }
            // A key that begins the scene again, or another island, has them wait for that.
            if (!stage.Scene.Loads) continue;
            Loaded.Wait(keys, () => product.Stage);
            // The Engine hears from the first update after it that the world goes on.
            keys.Call(_ =>
            {
                window.GoOn();
                window.Send();
            });
            Loaded.Wait(words, () => stage);
            Both($"{key.Name} and then", [], null);
        }
        keys.Call(_ => product.Dispose());
        words.Call(_ => stage.Dispose());

        // What they have given it, and then its other keys as they were.
        IEnumerable<ActionControl> Of(InputAction action) => given.TryGetValue(action.Name, out ActionControl other) ? [other] : Window.Of(action);

        void Both(string what, ProductInputEvent[] taps, Asked? asked, bool late = false, int ahead = 0)
        {
            int sent = 0;
            bool begins = false;
            keys.Call(_ =>
            {
                window.GoOn();
                foreach (ProductInputEvent tap in taps)
                {
                    window.Send(tap);
                    // On the way to another scene no update counts.
                    if (!begins) sent++;
                    begins |= product.Stage.Loading!.IsOpen;
                }
            });
            Loaded.Arrive(keys, product, window);
            string byKey = keys.Call(_ =>
            {
                window.GoOn();
                window.Update(90 - sent);
                return All(product.Stage);
            });
            words.Call(_ =>
            {
                if (late) ahead++;
                Live(ahead);
                Update(asked);
            });
            // In words the next scene is there at once, and its ground comes after it.
            if (begins) Loaded.Wait(words, () => stage);
            string inWords = words.Call(_ =>
            {
                Live(89 - ahead);
                return All(stage);
            });
            Assert.True(byKey == inWords, $"{what}: by key\n{byKey}\nand by '{asked}'\n{inWords}");
        }

        void Live(int updates)
        {
            for (int i = 0; i < updates; i++) Update(null);
        }

        // The Engine sends a step along when the world was going on at the end of the update before.
        void Update(Asked? asked)
        {
            bool goes = stage.Play.Goes;
            IScene before = stage.Scene;
            stage.Hold(default);
            if (asked is Asked one) stage.Ask(one);
            if (stage.Scene != before) return;
            if (goes) stage.Step(Step);
            else stage.Scene.Meanwhile();
        }
    }

    /// <summary>Gives every single action another key than it has, as the options menu would, and says which.</summary>
    private static Dictionary<string, ActionControl> GiveOthers(Stage stage)
    {
        Dictionary<string, ActionControl> given = [];
        KeyboardControl[] keys = [.. Enum.GetValues<KeyboardControl>().Where(key => key is not (KeyboardControl.None or KeyboardControl.Escape))];
        foreach (PlayerActionEntry one in stage.Controls.All.ToArray())
        {
            string[] had = one.Controls.Split('\n');
            KeyboardControl other = Array.Find(keys, key => !had.Contains(NameOf(key)) && stage.Controls.TryBind(one.Name, NameOf(key), PlayerBindingClash.Refuse, out _));
            Assert.True(other != default, $"No other key can be given to {one.Name}.");
            Assert.Equal([NameOf(other), .. had[1..]], One(stage, one.Name).Controls.Split('\n'));
            given.Add(one.Name, other);
        }
        return given;
    }

    /// <summary>What the Engine calls a key: "key-w", "digit-1", "arrow-up".</summary>
    private static string NameOf(KeyboardControl key) => string.Concat($"{key}".Select((letter, i) => (i > 0 && (char.IsUpper(letter) || char.IsDigit(letter) && !char.IsDigit($"{key}"[i - 1])) ? "-" : "") + char.ToLowerInvariant(letter)));

    private static ProductInputEvent Edge(ActionControl control, InputEdge edge) => Window.Edge(control, edge);
}
