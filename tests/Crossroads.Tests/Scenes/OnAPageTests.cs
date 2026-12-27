using System.Text.Json;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Scenes;

/// <summary>What is different for Crossroads on a page in the browser (<c>rusty build --web</c>), as far as that can be tried without one.</summary>
public sealed class OnAPageTests
{
    /// <summary>
    /// The page's build switches JSON by reflection off, and this project does too. So whatever a test here writes or reads would throw there as well, if it brought
    /// no resolver of its own.
    /// </summary>
    [Fact]
    public void These_tests_run_without_json_by_reflection() => Assert.False(JsonSerializer.IsReflectionEnabledByDefault);

    /// <summary>Until the Engine makes plants and fronts there (rusty-engine #12929).</summary>
    [Theory]
    [InlineData("island")]
    [InlineData("downpour")]
    [InlineData("downpour-by-day")]
    public void A_scene_that_cannot_run_there_says_so_and_the_game_goes_on(string scene)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "room") { OnAPage = true };
            Refusal refusal = Assert.IsType<Refusal>(stage.Actions.Ask(new Asked("start", scene)));
            Assert.Contains("can't be played in the browser yet", refusal.Why);
            SceneDebugModule tool = new(() => stage, () => throw new InvalidOperationException("Nothing has begun."));
            Assert.Equal(refusal.Why, tool.Start(scene).Message);
            Assert.Equal("room", stage.Name);
            Assert.Null(stage.WhyNot("village"));
        });
    }

    /// <summary>
    /// The Studio's buttons send these commands, and whoever presses one there should see the loading screen until there is something to see. Everywhere else
    /// it is a tool that asks, and has the scene at once.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_commands_show_the_loading_screen_there_and_nowhere_else(bool page)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "room") { OnAPage = page, Loading = new() };
            SceneDebugModule tool = new(() => stage, () => DebugCommandResult.Success(stage.Name));
            Assert.Equal(page ? "room" : "street", tool.Start("street").Message);
            Assert.Equal(page, stage.Loading!.IsOpen);
            while (stage.Loads([], 1d / 60)) { }
            Assert.Equal("street", stage.Name);
            IScene first = stage.Scene;
            tool.Reset();
            Assert.Equal(page, stage.Loading.IsOpen);
            while (stage.Loads([], 1d / 60)) { }
            Assert.Equal("street", stage.Name);
            Assert.NotSame(first, stage.Scene);
        });
    }

    [Fact]
    public void Everywhere_else_every_scene_can_run()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "room");
            Assert.All(SceneList.All, scene => Assert.Null(stage.WhyNot(scene.Name)));
        });
    }
}
