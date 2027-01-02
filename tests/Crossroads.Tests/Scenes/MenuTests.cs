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
    public void Every_line_of_every_page_is_a_command_of_the_game() => Loaded.InTheWindow("street", (product, window) =>
    {
        Commands commands = new();
        product.RegisterDebugCommands(commands);
        MenuDebugModule menu = commands.All.OfType<MenuDebugModule>().Single();
        HashSet<string> names = [.. commands.All.SelectMany(module => module.GetType().GetMethods()).SelectMany(method => method.GetCustomAttributes(typeof(DebugCommandAttribute), false)).Cast<DebugCommandAttribute>().Select(one => one.Name)];
        foreach (string scene in (string[])["street", "village", "parish", "ring", "yard", "hands", "water"])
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
