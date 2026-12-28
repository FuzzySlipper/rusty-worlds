using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace Crossroads.Tests.Scenes;

/// <summary>The developer menu over the scenes of Crossroads: everything on each of its pages is a command that there is.</summary>
public sealed class MenuTests
{
    [Fact]
    public void Every_line_of_every_page_is_a_command_of_the_game() => Loaded.InTheWindow("room", (product, window) =>
    {
        Commands commands = new();
        product.RegisterDebugCommands(commands);
        MenuDebugModule menu = commands.All.OfType<MenuDebugModule>().Single();
        HashSet<string> names = [.. commands.All.SelectMany(module => module.GetType().GetMethods()).SelectMany(method => method.GetCustomAttributes(typeof(DebugCommandAttribute), false)).Cast<DebugCommandAttribute>().Select(one => one.Name)];
        foreach (string scene in (string[])["village", "walking", "parish", "night", "downpour", "ring"])
        {
            Assert.True(product.Console.Do($"start {scene}").Done);
            for (int i = 0; i < 2000 && product.Stage.Loading!.IsOpen; i++) window.Update(1);
            Assert.Equal((scene, false), (product.Stage.Name, product.Stage.Loading!.IsOpen));
            window.Update(5);
            string stood = Window.All(product.Stage);
            foreach (string page in menu.List().Message.Split('\n').Select(line => line.Split(':')[0]))
            {
                JsonNode shown = JsonNode.Parse(menu.Data(page).Message)!;
                Assert.Equal(page, (string)shown["page"]!);
                Assert.NotEmpty(shown["lines"]!.AsArray());
                foreach (string command in GivenIn(shown["lines"]!))
                {
                    string name = command.Split(' ')[0];
                    Assert.True(name.StartsWith("engine.") || names.Contains(name), $"There is no command '{command}'.");
                    if (name == "words.do") Assert.NotNull(product.Stage.Actions.Read(command["words.do ".Length..].Trim('"')) is { } asked ? product.Stage.Actions.Find(asked.Do) : null);
                }
            }
            // To look at them changes nothing.
            Assert.Equal((stood, false), (Window.All(product.Stage), product.Stage.Meddling.Happened));
        }
    }, () => new(1, 1, 0, 0));

    /// <summary>What became of every blow of a raid is on a page of its own, which is there where somebody strikes.</summary>
    [Fact]
    public void Why_blows_missed_is_switched_on_and_read_from_its_page() => Loaded.InTheWindow("raid", (product, window) =>
    {
        Commands commands = new();
        product.RegisterDebugCommands(commands);
        MenuDebugModule menu = commands.All.OfType<MenuDebugModule>().Single();
        window.Update(5);
        JsonNode tick = Assert.Single(Lines())!;
        Assert.Equal((false, "overlays.on blows"), ((bool)tick["isOn"]!, (string)tick["on"]!));
        Assert.True(commands.All.OfType<OverlaysDebugModule>().Single().On("blows").Succeeded);
        window.Tap(KeyboardControl.KeyT);
        StrikeLog log = product.Stage.Scene.Blows!;
        for (int i = 0; i < 90 && log.Last.Count < 25; i++) window.Update(60);
        Assert.Contains(log.Last, one => one.Landed);
        Assert.All(log.Last, one => Assert.True(one.Landed || one.Why.Length > 0, $"{one}"));
        Assert.Equal(log.Last.Count, Lines().Count(line => (string)line!["kind"]! == "row"));
        // The street has nobody who strikes, and so no such page.
        Assert.True(product.Console.Do("start street").Done);
        window.Update(5);
        Assert.DoesNotContain("blows:", menu.List().Message);

        JsonArray Lines() => JsonNode.Parse(menu.Data("blows").Message)!["lines"]!.AsArray();
    });

    /// <summary>What is to be tried with the weather can all be done from its page: the time shortly before the rain, and to push the storm away.</summary>
    [Fact]
    public void The_downpour_can_be_tried_from_its_page() => Loaded.InTheWindow("downpour", (product, window) =>
    {
        Commands commands = new();
        product.RegisterDebugCommands(commands);
        MenuDebugModule menu = commands.All.OfType<MenuDebugModule>().Single();
        window.Update(5);
        JsonNode before = Line("Just before the rain");
        Assert.Null((string?)before["whyNot"]);
        string[] command = ((string)before["command"]!).Split(' ');
        Assert.Equal("jump.hour", command[0]);
        Assert.True(commands.All.OfType<JumpDebugModule>().Single().Hour(double.Parse(command[1], System.Globalization.CultureInfo.InvariantCulture)).Succeeded);
        window.Update(5);
        Assert.Equal("It is about to rain.", (string?)Line("Just before the rain")["whyNot"]);

        Assert.False((bool)Line("Somebody pushes the storm away")["isOn"]!);
        Assert.True(product.Console.Do("push").Done);
        Assert.True((bool)Line("Somebody pushes the storm away")["isOn"]!);

        // Its weather has a page too, with which one it is now.
        JsonNode weather = Weather();
        Assert.Equal("fine", (string?)weather["now"]);
        Assert.Equal(["jump.weather fine", "jump.weather rain", "jump.weather cloudburst"], GivenIn(new JsonArray(weather.DeepClone())));
        Assert.True(commands.All.OfType<JumpDebugModule>().Single().Weather("cloudburst").Succeeded);
        Assert.Equal("cloudburst", (string?)Weather()["now"]);

        // The next scene has none of it, and whoever looked at it sees the first page.
        window.Start("room");
        Assert.DoesNotContain("weather:", menu.List().Message);
        Assert.Equal("scenes", (string)JsonNode.Parse(menu.Data("downpour").Message)!["page"]!);

        JsonNode Weather() => JsonNode.Parse(menu.Data("weather").Message)!["lines"]!.AsArray().Single(line => (string)line!["kind"]! == "choice")!;
        JsonNode Line(string text) => JsonNode.Parse(menu.Data("downpour").Message)!["lines"]!.AsArray().Single(line => (string)line!["text"]! == text)!;
    }, () => new(1, 1, 0, 0));

    /// <summary>Every button, tick and choice of the page with the barrels does what it says, asked for in the very words that the page sends.</summary>
    [Fact]
    public void The_barrels_can_be_tried_from_their_page() => Loaded.InTheWindow("barrels", (product, window) =>
    {
        Commands commands = new();
        product.RegisterDebugCommands(commands);
        MenuDebugModule menu = commands.All.OfType<MenuDebugModule>().Single();
        for (int i = 0, all = Lines().Count; i < all; i++)
            foreach (string command in GivenIn(new JsonArray(Lines()[i]!.DeepClone())).Distinct())
            {
                Assert.StartsWith("words.do ", command);
                string line = command["words.do ".Length..].Trim('"');
                bool stood = (bool?)Lines()[i]!["isOn"] ?? false;
                Send(line);
                JsonNode after = Lines()[i]!;
                if ((string)after["kind"]! == "choice") Assert.Equal(line, $"wide {(string?)after["now"]}");
                if (line.StartsWith("set-off")) Assert.NotNull((string?)after["whyNot"]);
                if (after["isOn"] is JsonNode on) Assert.NotEqual(stood, (bool)on);
                Send("restart");
            }

        JsonArray Lines() => JsonNode.Parse(menu.Data("barrels").Message)!["lines"]!.AsArray();
        void Send(string line)
        {
            Assert.True(product.Console.Do(line).Done, line);
            for (int i = 0; i < 2000 && product.Stage.Loading!.IsOpen; i++) window.Update(1);
            window.Update(5);
        }
    }, () => new(1, 1, 0, 0));

    /// <summary>The same for the page of the market.</summary>
    [Fact]
    public void The_market_can_be_tried_from_its_page() => Loaded.InTheWindow("market", (product, window) =>
    {
        Commands commands = new();
        product.RegisterDebugCommands(commands);
        MenuDebugModule menu = commands.All.OfType<MenuDebugModule>().Single();
        List<string> given = [];
        for (int i = 0, all = Lines().Count; i < all; i++)
            foreach (string command in GivenIn(new JsonArray(Lines()[i]!.DeepClone())).Distinct())
            {
                Assert.StartsWith("words.do ", command);
                string line = command["words.do ".Length..].Trim('"');
                bool stood = (bool?)Lines()[i]!["isOn"] ?? false;
                double now = Now();
                Send(line);
                given.Add(line);
                JsonNode after = Lines()[i]!;
                if (line == "ring-of-fire") Assert.NotNull((string?)after["whyNot"]);
                if (line == "minute") Assert.InRange(Now() - now, 60, 61);
                if (after["isOn"] is JsonNode on) Assert.NotEqual(stood, (bool)on);
                Send("restart");
            }
        Assert.Equal(["ring-of-fire", "minute", "restart", "carts", "patient", "fireproof"], given);

        double Now() => ((Crossroads.Market.MarketScene)product.Stage.Scene).Game.Now;
        JsonArray Lines() => JsonNode.Parse(menu.Data("market").Message)!["lines"]!.AsArray();
        void Send(string line)
        {
            Assert.True(product.Console.Do(line).Done, line);
            for (int i = 0; i < 2000 && product.Stage.Loading!.IsOpen; i++) window.Update(1);
            window.Update(5);
        }
    }, () => new(1, 1, 0, 0));

    /// <summary>Everything in a page that can be given as a command.</summary>
    private static IEnumerable<string> GivenIn(JsonNode lines) => lines.AsArray().SelectMany(line => (string?[])
        [(string?)line!["command"], (string?)line["on"], (string?)line["off"], .. line["choices"]?.AsArray().Select(one => (string?)one!["command"]) ?? []]).OfType<string>();

    private sealed class Commands : IDebugCommandModuleRegistrar
    {
        internal List<IDebugCommandModule> All { get; } = [];
        public DebugCommandRegistrationResult Register<TModule>(TModule module) where TModule : class, IDebugCommandModule
        {
            All.Add(module);
            return default;
        }
    }
}
