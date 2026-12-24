using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>Whatever can be done with a key can be asked for in words, and comes to the same.</summary>
public sealed class KeysAndWordsTests
{
    private const float Step = 1f / 60;

    public static TheoryData<string> Names => new(SceneList.All.Select(scene => scene.Name));

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_key_has_its_action_and_every_action_its_key(string scene) => Play(scene, stage =>
    {
        string[] asked = [.. stage.Keys.SelectMany(key => key.Actions), .. Keys.Held.Select(held => held.Asked.Do)];
        string[] listed = [.. stage.Actions.All.Select(action => action.Name), .. Typist.Asides.Select(aside => aside.Form.Split(' ')[0])], left = [.. Keys.LeftOut.Select(one => one.Name)];
        Assert.Empty(asked.Except(listed));
        Assert.Empty(listed.Except(asked).Except(left));
        Assert.Empty(left.Intersect(asked));
        Assert.All(Keys.LeftOut, one => Assert.True(listed.Contains(one.Name) || Enum.IsDefined(Enum.Parse<KeyboardControl>(one.Name)), one.Name));
        Assert.Distinct(stage.Keys.Select(key => key.Name).Concat(Keys.Held.Select(held => held.Name)));
    });

    /// <summary>Presses every key there is but those on the list. One that did anything would be a way to play that has no words.</summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void No_key_does_anything_that_the_list_does_not_have(string scene) => InTheWindow(scene, (product, window) =>
    {
        string[] listed = [.. product.Stage.Keys.Select(key => key.Name), .. Keys.Held.Select(held => held.Name)];
        window.Update(600);
        string stood = All(product.Stage);
        foreach (KeyboardControl key in Enum.GetValues<KeyboardControl>())
        {
            if (listed.Contains(key.ToString())) continue;
            window.Tap(key);
            window.Update(2);
            Assert.True(All(product.Stage) == stood, $"{key} does something, and no action does.");
        }
        foreach (PointerButton button in Enum.GetValues<PointerButton>())
        {
            if (listed.Contains($"{button} button")) continue;
            window.Send(new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = button, Edge = InputEdge.Pressed });
            window.Send(new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = button, Edge = InputEdge.Released });
            window.Update(2);
            Assert.True(All(product.Stage) == stood, $"The {button} button does something, and no action does.");
        }
    });

    /// <summary>
    /// Each key in turn in the window, and what it stands for in words beside it, in a world that waits. The number keys are the
    /// same everywhere, so one scene tries them for all.
    /// </summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void The_same_by_key_and_in_words_ends_the_same(string scene) => InTheWindow(scene, (product, window) => Play(scene, stage =>
    {
        const int While = 45;
        stage.Play.Waits = true;
        Both("they land", [], null);
        foreach ((string name, Asked held) in Keys.Held)
        {
            if (!Enum.TryParse(name, out KeyboardControl key)) continue;
            bool walks = held.Do == "hold";
            window.Send(Edge(key, InputEdge.Pressed));
            window.Update(walks ? While : 1);
            window.Send(Edge(key, InputEdge.Released));
            Update(walks ? held with { Much = While * Step } : held);
            Live(walks ? While + 1 : 2);
            Both(name, [], null);
        }
        foreach (Key key in stage.Keys.OrderBy(key => key.Actions[0] == "start"))
        {
            if (key.Actions[0] == "start" && scene != "room") continue;
            ProductInputEvent[] taps = [.. ((InputEdge[])[InputEdge.Pressed, InputEdge.Released]).Select(edge => key.Name.EndsWith(" button")
                ? new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = Enum.Parse<PointerButton>(key.Name.Split(' ')[0]), Edge = edge }
                : Edge(Enum.Parse<KeyboardControl>(key.Name), edge))];
            Both(key.Name, taps, key.Asks());
        }

        void Both(string what, ProductInputEvent[] taps, Asked? asked)
        {
            foreach (ProductInputEvent tap in taps) window.Send(tap);
            window.Update(90 - taps.Length);
            Update(asked);
            Live(89);
            Assert.True(All(product.Stage) == All(stage), $"{what}: by key\n{All(product.Stage)}\nand by '{asked}'\n{All(stage)}");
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
            if (goes && stage.Scene == before) stage.Step(Step);
        }
    }));

    [Fact]
    public void The_view_turns_as_far_in_words_as_with_the_mouse() => InTheWindow("room", (product, window) => Play("room", stage =>
    {
        window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 100, Y = 30 });
        PlayerBody seen = product.Stage.Player;
        Assert.True(seen.YawDegrees > 5 && seen.PitchDegrees < -1, $"{seen.YawDegrees} {seen.PitchDegrees}");
        Assert.Null(stage.Ask(new("turn", Much: seen.YawDegrees)));
        Assert.Null(stage.Ask(new("turn", "down", -seen.PitchDegrees)));
        Assert.Equal((seen.YawDegrees, seen.PitchDegrees), (stage.Player.YawDegrees, stage.Player.PitchDegrees), (one, other) => MathF.Abs(one.Item1 - other.Item1) + MathF.Abs(one.Item2 - other.Item2) < .001f);
        Assert.Null(stage.Ask(new("turn", "left", seen.YawDegrees)));
        Assert.Equal(0, stage.Player.YawDegrees, .001);
    }));

    /// <summary>
    /// Every action where it can be done, in a world that waits: it goes on because of what the list says and of nothing else,
    /// and for an action that takes no time it doesn't go on at all.
    /// </summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void The_list_says_truly_what_an_action_takes_time_for(string scene) => Play(scene, stage =>
    {
        stage.Play.Waits = true;
        Settle();
        foreach (PlayerAction action in stage.Actions.All.ToArray())
        {
            Asked asked = action.Name switch
            {
                "hold" => new("hold", "back", .5),
                "turn" => new("turn", Much: 15),
                "wait" => new("wait", Much: .5),
                "go" => new("go", "south", 1),
                // Whether the world waits is what the rest is measured by, and another scene begins in the air.
                "world" or "pause" or "start" or "restart" or "reload" => default,
                _ => new(action.Name),
            };
            if (asked == default) continue;
            string? by = action.Name switch { "take" or "stow" => "chest", "deal" => "keeper", "room" => "inn-door", "travel" => "gateway", _ => null };
            if (by is not null) StandBy(by);
            // A room costs a coin.
            if (action.Name == "room") Village().Take(Village().Keeper, "coin", 1);
            string before = All(stage);
            if (scene == "raid" && action.Name is ("rest" or "travel") && stage.Actions.WouldRefuse(asked) is Refusal near)
            {
                Assert.Equal((RefusalKind.AgainstTheRules, $"You can't {(action.Name == "rest" ? "rest" : "set out")} with an enemy so near."), (near.Kind, near.Why));
                continue;
            }
            Assert.True(stage.Ask(asked) is null, $"{asked}: {stage.Refused?.Why}");
            Assert.Equal((asked, action.Takes), (asked, stage.Play.ByHand ? "time by hand" : stage.Play.TakenBy));
            Assert.Equal((asked, action.Takes is not null), (asked, Settle() > 0));
            Assert.NotEqual((asked, before), (asked, All(stage)));
        }

        Crossroads.Village.Village Village() => ((VillageScene)stage.Scene).Village;

        int Settle()
        {
            int steps = 0;
            while (stage.Step(default, Step)) Assert.True(++steps < 5000, "The world never waits again.");
            return steps;
        }

        // A step's length from it, on the side from which the player came.
        void StandBy(string name)
        {
            stage.Sight.Look(stage.Player.Eyes, 0);
            Assert.True(stage.Sight.Knows(name, out Sighting there), $"They never saw the {name}.");
            Vector3 way = stage.Player.Feet - there.Thing.Feet with { Y = 0 };
            stage.Player.Place(there.Thing.Feet with { Y = .05f } + Vector3.Normalize(way) * (there.Thing.Body.Radius + .8f), 0);
            Assert.Null(stage.Ask(new("wait", Much: .5)));
            Settle();
        }
    });

    [Theory]
    [InlineData("village", "deal", RefusalKind.TooFar)]
    [InlineData("village", "deal keeper", RefusalKind.TooFar)]
    [InlineData("village", "room", RefusalKind.TooFar)]
    [InlineData("village", "travel", RefusalKind.TooFar)]
    [InlineData("village", "strike gateway", RefusalKind.AgainstTheRules)]
    [InlineData("village", "strike wolf", RefusalKind.NothingByThatName)]
    [InlineData("containers", "take", RefusalKind.TooFar)]
    [InlineData("containers", "take corpse", RefusalKind.TooFar)]
    [InlineData("containers", "strike", RefusalKind.NoSuchCommand)]
    [InlineData("room", "wait", RefusalKind.NoSuchCommand)]
    [InlineData("room", "hold forward 31", RefusalKind.NoSuchCommand)]
    [InlineData("room", "start moon", RefusalKind.NothingByThatName)]
    [InlineData("room", "start walking-pushed 3", RefusalKind.NoSuchCommand)]
    public void A_refusal_costs_no_time_and_changes_nothing(string scene, string line, RefusalKind kind) => Play(scene, stage =>
    {
        stage.Play.Waits = true;
        while (stage.Step(default, Step)) { }
        string stood = All(stage);
        Assert.Equal(kind, stage.Ask(Asked.Read(line)!.Value)?.Kind);
        Assert.Equal(kind, stage.Refused!.Kind);
        Assert.False(stage.Step(default, Step));
        Assert.Equal(stood, All(stage));
    });

    private static ProductInputEvent Edge(KeyboardControl key, InputEdge edge) => new() { Kind = InputEventKind.Key, Keyboard = key, Edge = edge };

    /// <summary>Everything a key could change: the scene and the player in it, which scene it is, how its time goes, and the view.</summary>
    private static string All(Stage stage) => $"{stage.Name}: {stage.TimeInWords} {stage.Play.Waits} {stage.Paused} {stage.Played:R} {stage.Player.YawDegrees} {stage.Player.PitchDegrees} {Window.All(stage)}";

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, atOnce: 1);
            product.Start();
            product.Stage.Play.Waits = true;
            product.Stage.Start(scene);
            // From here on the Engine knows whether the world goes on.
            window.Send();
            product.Stage.Start(scene);
            play(product, window);
        });
    }

    private static void Play(string scene, Action<Stage> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), scene);
            play(stage);
        });
    }
}
