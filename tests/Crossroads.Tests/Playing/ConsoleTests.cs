using System.Reflection;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Crossroads.Words;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>The console in Crossroads' own window: whatever can be typed without a window can be typed there, and comes to the same.</summary>
public sealed class ConsoleTests
{
    private const float Step = 1f / 60;

    public static TheoryData<string> Names => new(SceneList.All.Select(scene => scene.Name));

    /// <summary>
    /// A script plays to the same end in a window, whatever comes with each update: nothing for a while and then several steps at
    /// once, as on a slow machine, and a pace that changes on the way.
    /// </summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void A_script_of_a_quick_game_ends_the_same_in_the_window(string scene)
    {
        string[] lines = ScriptTests.Script(scene), quick;
        string end;
        using (Game game = new())
        {
            foreach (string line in lines) game.Do(line);
            game.Seal();
            (quick, end) = ([.. game.Script.Skip(1)], game.Everything());
        }
        InTheWindowByCalls((host, product, window) =>
        {
            // Whatever the player did here before has no part in it.
            Type(host, product, window, "world runs");
            int before = host.Call(_ =>
            {
                window.GoOn();
                // Closing it ends that part of the script with a mark, so that the next one is ten commands from here.
                product.Console.Close();
                product.Console.Open();
                product.Stage.Play.Waits = false;
                window.Update(20);
                int turn = 0, said = product.Console.Script.Count;
                window.Uneven = () => (uint)(turn++ * 7 % 5);
                product.Console.Play([Heading.Now.Line, .. quick], new ScriptPace { Fast = 7, Until = $"{lines.Length / 2}" });
                return said;
            });
            Until(host, product, window, () => product.Console.Since(long.MaxValue).Script is null);
            host.Call(_ =>
            {
                Assert.Equal("The script is over, and everything was as it says.", product.Console.Since(0).Entries[^1].Says);
                Assert.Equal(end, ((ITypedGame)product.Stage).Everything());
                // From there on the window wrote the very same script, marks of the world included.
                product.Console.Close();
                Assert.StartsWith("! by hand 0.3", product.Console.Script[before]);
                Assert.Equal(quick, product.Console.Script.Skip(before + 1));
            });
        });
    }

    /// <summary>Every action and everything else that can be typed, by itself, to someone and with an amount: the whole answer is the same.</summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void Whatever_can_be_typed_without_a_window_can_be_typed_in_it(string scene)
    {
        List<string> lines = [], quick = [];
        using (Game game = new())
        {
            Stage stage = game.Stage;
            lines.Add($"start {scene}");
            Do(lines[0]);
            foreach (PlayerAction action in stage.Actions.All.ToArray())
            {
                // These would end the scene for the rest.
                if (action.Name is "start" or "restart") continue;
                string? to = stage.Sight.Known.Select(one => one.Thing).Where(thing => action.On is ActsOn.WhatIsSeen or ActsOn.WhatIsKnown && action.Fits?.Invoke(thing) != false).Select(thing => thing.Name).FirstOrDefault() ?? action.Choices?.Invoke().FirstOrDefault();
                foreach (string line in ((string[])[action.Name, $"{action.Name} {to}", $"{action.Name} 0.2", $"{action.Name} {to} 0.2"]).Select(line => line.Trim().Replace("  ", " ")).Distinct())
                {
                    lines.Add(line);
                    Do(line);
                }
            }
            foreach (string line in (string[])["look", "map", "compass", "map mark Here", "map remove 1", "map remove 1 yes", "help", "help go", "note a word", "mark", "within 0.1 wait 3", "expect not dragon", "dance", "restart"])
            {
                lines.Add(line);
                Do(line);
            }

            void Do(string line) => quick.Add(Same(game.Do(line)));
        }
        HashSet<string> typed = [.. lines.Select(line => line.Split(' ')[0])];
        InTheWindowByCalls((host, product, window) =>
        {
            Assert.Equal(quick[0], Same(Type(host, product, window, lines[0])));
            Assert.Empty(product.Stage.Actions.All.Select(action => action.Name).Concat(Typist.Asides.Select(aside => aside.Form.Split(' ')[0])).Except(typed));
            for (int i = 1; i < lines.Count; i++) Assert.Equal(quick[i], Same(Type(host, product, window, lines[i])));
        });

        // What happened is with the next answer in a quick game, and in a window a line that only reads leaves it for the one after.
        static string Same(Answer answer) => AnswerWords.Json(answer with { Happened = [] });
    }

    /// <summary>
    /// While the keys belong to the line, no letter does anything in the game. A key that was held when it opened is let go, and
    /// one that is held when it closes isn't taken for the game's.
    /// </summary>
    [Fact]
    public void No_key_reaches_the_game_while_somebody_types() => InTheWindow((product, window) =>
    {
        product.Stage.Start("village");
        window.Update(60);
        window.Send(Key(KeyboardControl.KeyW, InputEdge.Pressed));
        window.Update(10);
        Assert.True(product.Stage.Player.Moving);
        product.Console.Open();
        // The key that was held is let go, and nothing else comes of it.
        window.Update(2);
        string stood = All(product);
        foreach (KeyboardControl key in Enum.GetValues<KeyboardControl>()) window.Tap(key);
        window.Send(new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed });
        window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 300, Y = 40 });
        window.Send(Key(KeyboardControl.KeyD, InputEdge.Pressed));
        window.Update(30);
        Assert.Equal(stood, All(product));

        // Closed, the world goes on, and nobody walks although both keys are still down.
        product.Console.Close();
        window.Update(30);
        System.Numerics.Vector3 feet = product.Stage.Player.Feet;
        window.Update(60);
        Assert.Equal(feet, product.Stage.Player.Feet);
        window.Send(Key(KeyboardControl.KeyW, InputEdge.Released));
        window.Send(Key(KeyboardControl.KeyW, InputEdge.Pressed));
        window.Update(30);
        Assert.NotEqual(feet, product.Stage.Player.Feet);
    });

    /// <summary>Another scene by a key or a tool ends the line that was under way, and the script says where it went on by hand.</summary>
    [Fact]
    public void A_scene_begun_by_hand_ends_the_line_and_is_in_the_script() => InTheWindow((product, window) =>
    {
        product.Console.Type("start village");
        long number = product.Console.Type("go keeper");
        // The village loads first, and then they are on their way.
        window.Update(30);
        product.Stage.Start("raid");
        window.Update(5);
        Assert.Contains(product.Console.Since(number).Entries, entry => entry.To == number && entry.Says.StartsWith("Another scene began before that was done."));
        Assert.Null(product.Console.Since(0).Doing);
        // It is open all the same, the world stands, and nobody of the other village is known here.
        Assert.True(product.Console.TakesKeys);
        double played = product.Stage.Played;
        window.Update(20);
        Assert.Equal(played, product.Stage.Played);
        Assert.DoesNotContain(product.Console.Offers("go "), offer => offer.Line == "go deer-1");
        Type(product, window, "wait 0.5");
        Assert.Contains(product.Console.Offers("go raider"), offer => offer.Line == "go raider-1");
        Assert.Equal("wait 0.5", product.Console.Script[^1]);
        Assert.Contains("start raid", product.Console.Script);

        // While a script plays, the same ends it.
        product.Console.Play(["start village", "wait 5", "wait 5"], new ScriptPace { Until = "start" });
        window.Update(40);
        product.Stage.Start("hands");
        window.Update(5);
        Assert.Null(product.Console.Since(0).Script);
        Assert.Contains(product.Console.Since(0).Entries, entry => entry.Says == "The script ends at line 2, because another scene was begun by hand.");
        Assert.Equal("hands", product.Stage.Name);
    });

    /// <summary>What was seen and named is still known after a reload, and the line stays where it is.</summary>
    [Fact]
    public void After_a_reload_the_console_goes_on_as_it_was() => InTheWindow((product, window) =>
    {
        Type(product, window, "start raid");
        Type(product, window, "wait 1");
        Offer[] before = [.. product.Console.Offers("go raider")];
        Assert.NotEmpty(before);
        Assert.StartsWith("You go on from the save.", Type(product, window, "reload").Came);
        Assert.Equal(before.Select(offer => offer.Line).Order(), product.Console.Offers("go raider").Select(offer => offer.Line).Order());
        Assert.True(product.Console.TakesKeys);
        window.Update(30);
        Assert.False(product.Stage.Play.Goes);
        // A script goes on across one as well.
        product.Console.Play(["start raid", "wait 1", "reload", "wait 1"], new ScriptPace());
        Until(product, window, () => product.Console.Since(0).Script is null);
        Assert.Equal("The script is over, and everything was as it says.", product.Console.Since(0).Entries[^1].Says);
    });

    /// <summary>Also a script that has the world run moves nothing at its marks, and has the same end as without a window.</summary>
    [Fact]
    public void A_script_that_has_the_world_run_still_rests_at_its_marks()
    {
        string[] script = ["start village", "world runs", "wait 0.5", "mark", "expect dragon", "wait 1"];
        string end = "";
        Quick(stage =>
        {
            foreach (string line in script) stage.Typist!.Do(line, () => stage.Step(Step));
            end = ((ITypedGame)stage).Everything();
        });
        InTheWindow((product, window) =>
        {
            product.Console.Play(script, new ScriptPace { RestsAtMarks = true });
            foreach (int line in (int[])[4, 5])
            {
                Until(product, window, () => product.Console.Since(0).Script!.Rests is not null);
                Assert.Equal(line, product.Console.Since(0).Script!.Line);
                string stood = All(product);
                window.Update(30);
                Assert.Equal(stood, All(product));
                product.Console.GoOn();
            }
            Until(product, window, () => product.Console.Since(0).Script is null);
            Assert.Equal(new ScriptEnd(Whole: true, Wrong: 1), product.Console.Since(0).Ended);
            Assert.Equal(end, ((ITypedGame)product.Stage).Everything());
        });
    }

    /// <summary>However many steps came with the update in which it ends, and although the world runs on after it.</summary>
    [Theory]
    [InlineData(1u)]
    [InlineData(4u)]
    public void Where_a_script_ends_does_not_depend_on_the_machine(uint atOnce)
    {
        string[] script = ["start street", "world runs", "wait step"];
        (string, double) end = default;
        Quick(stage =>
        {
            foreach (string line in script) stage.Typist!.Do(line, () => stage.Step(Step));
            end = (((ITypedGame)stage).Everything(), stage.Played);
        });
        InTheWindow((product, window) =>
        {
            window.Uneven = () => atOnce;
            product.Console.Play(script, new ScriptPace { Until = "start" });
            Until(product, window, () => product.Console.Since(0).Script is null);
            Assert.Equal(end, (((ITypedGame)product.Stage).Everything(), product.Stage.Played));
            // From the next update on the world runs, as the script wanted.
            window.Update(1);
            Assert.True(product.Stage.Played > end.Item2);
        });
    }

    /// <summary>
    /// What the window writes plays again from its first line to its last, whatever was done by hand in between: a scene that begins
    /// afresh has nothing of that but whether the world waits, and that is in the script.
    /// </summary>
    [Fact]
    public void The_whole_script_of_a_window_plays_again()
    {
        string[] script = [];
        string end = "";
        InTheWindow((product, window) =>
        {
            Type(product, window, "world runs");
            window.Update(20);
            product.Console.Play(["start street", "wait 0.5"], new ScriptPace());
            Until(product, window, () => product.Console.Since(0).Script is null);
            // The key that has the world run, and another scene after it.
            product.Console.AtTheLine = false;
            window.Tap(KeyboardControl.KeyT);
            window.Update(10);
            product.Console.AtTheLine = true;
            Type(product, window, "start village");
            Type(product, window, "wait 0.5");
            end = ((ITypedGame)product.Stage).Everything();
            product.Console.Close();
            script = [.. product.Console.Script];
        });
        Assert.Contains("! by hand 0.333 waits", script);
        Assert.Contains(script, line => line.StartsWith("! by hand 0.") && line.EndsWith(" runs"));
        Assert.StartsWith("= ", script[^1]);
        Quick(stage =>
        {
            ScriptRun run = new(script, Heading.Now);
            while (run.Next() is string line) run.Came(stage.Typist!.Do(line, () => stage.Step(Step)));
            Assert.DoesNotContain(run.Remarks, remark => remark.Wrong);
            Assert.Equal(end, ((ITypedGame)stage).Everything());
        });
    }

    /// <summary>Whoever asks what can be done with a thing finds that at the top of the empty line, for as long as nothing has moved.</summary>
    [Fact]
    public void What_was_listed_is_offered_first() => InTheWindow((product, window) =>
    {
        Type(product, window, "start street");
        Type(product, window, "wait 0.5");
        Assert.DoesNotContain(product.Console.Offers("").Take(2), offer => offer.Line.EndsWith(" barrel"));
        Type(product, window, "deal barrel");
        string[] offered = [.. product.Console.Offers("").Select(offer => offer.Line)];
        Assert.Equal(["open barrel", "kick barrel"], offered[..2]);
        Assert.Equal(offered.Distinct(), offered);
        Assert.StartsWith("go ", product.Console.Offers("g")[0].Line);
        Type(product, window, "wait step");
        Assert.NotEqual("open barrel", product.Console.Offers("")[0].Line);
    });

    /// <summary>How many there can be of a thing has no end, so none is named, and "all" takes no number.</summary>
    [Fact]
    public void How_many_is_offered_where_a_number_can_be_said() => InTheWindow((product, window) =>
    {
        Type(product, window, "start street");
        Type(product, window, "go bag");
        Type(product, window, "search bag");
        Assert.Equal("how many", Says("take bread"));
        Assert.DoesNotContain("how many", Says("take all"));
        Assert.Equal("seconds, from 0 to 600", Says("wait step"));
        Assert.Equal("It takes at least 1.", Type(product, window, "take bread 0").Refused?.Why);
        Assert.Equal("There is only one left.", Type(product, window, "take bread 1e300").Refused?.Why);

        string Says(string line) => Assert.Single(product.Console.Offers(line), offer => offer.Line == line).Says;
    });

    /// <summary>The dead can still look, and are told why nothing else can be done. A script rests at the first thing it can't do any more.</summary>
    [Fact]
    public void Whoever_dies_with_the_line_open_is_told_and_can_begin_again() => InTheWindow((product, window) =>
    {
        Type(product, window, "start village");
        Type(product, window, "mortal on");
        long number = product.Console.Type("wait 20");
        window.Update(30);
        Kill();
        Until(product, window, () => product.Console.Since(0).Doing is null);
        Assert.Contains("You are dead", string.Join('\n', product.Console.Since(number).Entries.Select(entry => entry.Says)) + Type(product, window, "go keeper").Refused!.Why);
        Assert.Contains(product.Console.Offers("go kee"), offer => offer.Refused == "You are dead.");
        Assert.Null(Type(product, window, "look").Refused);
        Assert.Null(Type(product, window, "restart").Refused);
        Assert.Null(Type(product, window, "go north 1").Refused);

        product.Console.Play(["start village", "mortal on", "wait 20", "go north 2", "wait 1"], new ScriptPace());
        Until(product, window, () => product.Console.Since(0).Script?.Line == 3);
        window.Update(5);
        Kill();
        Until(product, window, () => product.Console.Since(0).Script?.Rests is not null);
        Assert.Equal(4, product.Console.Since(0).Script!.Line);
        Assert.Contains(product.Console.Since(0).Entries, entry => entry is { Kind: EntryKind.Script, Wrong: true } && entry.Says.Contains("You are dead."));

        void Kill()
        {
            Crossroads.Village.Village village = ((VillageScene)product.Stage.Scene).Village;
            village.Harm.KillOnPurpose(village.Player, "a fall");
            Assert.Equal(Fate.Dead, village.Ledger.FateOf(village.Player));
        }
    });

    /// <summary>A blow begun with the button hangs in the air while the console is open, and runs to its end with what is typed next.</summary>
    [Fact]
    public void A_blow_that_had_begun_hangs_until_something_is_typed() => InTheWindow((product, window) =>
    {
        product.Stage.Start("village");
        window.Update(30);
        foreach (InputEdge edge in (InputEdge[])[InputEdge.Pressed, InputEdge.Released]) window.Send(new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = edge });
        window.Update(5);
        string? blow = product.Stage.Play.BusyWith;
        Assert.NotNull(blow);
        product.Console.Open();
        window.Update(120);
        Assert.Equal(blow, product.Stage.Play.BusyWith);
        Assert.Null(Type(product, window, "wait ready").Refused);
        Assert.Null(product.Stage.Play.BusyWith);
    });

    [Fact]
    public void The_player_can_have_the_world_run_with_the_line_open_and_the_script_says_what_that_cost() => InTheWindow((product, window) =>
    {
        Type(product, window, "start village");
        Assert.Equal("The world runs.", Type(product, window, "world runs").Came);
        double played = product.Stage.Played;
        window.Update(61);
        Assert.Equal(1, product.Stage.Played - played, .001);
        Type(product, window, "note a minute passes");
        Assert.Equal(["world runs", "! by hand 1", "note a minute passes"], product.Console.Script.Skip(4));
        // Closed, it goes on running, as they chose last.
        product.Console.Close();
        Assert.False(product.Stage.Play.Waits);
    });

    /// <summary>The line takes both kinds, so nobody may ever have to guess which one a word is: a developer's command has a dot in it, and nothing a player types does.</summary>
    [Fact]
    public void Nothing_a_player_types_looks_like_a_developers_command()
    {
        string[] commands = [.. new[] { typeof(CrossroadsProduct), typeof(PlayConsole) }.SelectMany(type => type.Assembly.GetTypes()).SelectMany(type => type.GetMethods())
            .Select(method => method.GetCustomAttribute<DebugCommandAttribute>()?.Name).OfType<string>()];
        Assert.Contains("scene.start", commands);
        Assert.Contains("words.type", commands);
        Assert.All(commands, name => Assert.Contains('.', name));
        foreach (string scene in SceneList.All.Select(scene => scene.Name))
            Quick(stage =>
            {
                stage.Start(scene);
                Assert.All(stage.Actions.All.Select(action => action.Name).Concat(Typist.Asides.Select(aside => aside.Form.Split(' ')[0])), word => Assert.DoesNotContain('.', word));
            });
    }

    private static Answer Type(CrossroadsProduct product, Window window, string line)
    {
        long number = product.Console.Type(line);
        Until(product, window, () => product.Console.LastAnswer is { } last && last.To == number);
        return product.Console.LastAnswer!.Value.Answer;
    }

    private static Answer Type(EngineTestHost host, CrossroadsProduct product, Window window, string line)
    {
        long number = host.Call(_ => product.Console.Type(line));
        Until(host, product, window, () => product.Console.LastAnswer is { } last && last.To == number);
        return product.Console.LastAnswer!.Value.Answer;
    }

    /// <summary>With a new call of the Engine every now and then, for a scene that loads as one goes.</summary>
    private static void Until(EngineTestHost host, CrossroadsProduct product, Window window, Func<bool> done)
    {
        const int atOnce = 20;
        for (int i = 0; !host.Call(_ => Goes()); i++)
        {
            // How long the ground takes to load is up to the machine, and no step of the game.
            Loaded.Wait(host, () => product.Stage);
            Assert.True(i < 40000 / atOnce, $"It never ended: {product.Console.Since(0).Entries[^1]}");
        }

        bool Goes()
        {
            window.GoOn();
            for (int i = 0; i < atOnce && !done(); i++) window.Send();
            return done();
        }
    }

    private static void Until(CrossroadsProduct product, Window window, Func<bool> done)
    {
        for (int i = 0; !done(); i++)
        {
            Assert.True(i < 40000, $"It never ended: {product.Console.Since(0).Entries[^1]}");
            window.Send();
        }
    }

    private static ProductInputEvent Key(KeyboardControl key, InputEdge edge) => new() { Kind = InputEventKind.Key, Keyboard = key, Edge = edge };
    private static string All(CrossroadsProduct product) => $"{product.Stage.Name} {((ITypedGame)product.Stage).Everything()}";

    internal static void Quick(Action<Stage> play)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "hands");
            stage.Play.Waits = true;
            stage.Typist = new Typist(stage, "# quick");
            play(stage);
        });
    }

    private static void InTheWindowByCalls(Action<EngineTestHost, CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = host.Call(engine =>
        {
            CrossroadsProduct product = new(engine);
            product.Start();
            return (product, new Window(engine, product, atOnce: 1));
        });
        play(host, product, window);
        host.Call(_ => product.Dispose());
    }

    internal static void InTheWindow(Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            product.Start();
            play(product, new Window(engine, product, atOnce: 1));
        });
    }
}
