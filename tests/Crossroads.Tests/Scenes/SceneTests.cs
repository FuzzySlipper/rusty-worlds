using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;

namespace Crossroads.Tests.Scenes;

public sealed class SceneTests
{
    private const float Step = 1f / 60;

    public static TheoryData<string> Names => new(SceneList.All.Select(scene => scene.Name));

    [Theory]
    [MemberData(nameof(Names))]
    public void A_reset_scene_starts_where_it_started_and_runs_the_same(string name)
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, name);
        Vector3 start = stage.Player.Feet;
        (Vector3 Feet, string? Facts) first = host.Call(_ => Run(stage));
        Assert.NotEqual(start, first.Feet);

        host.Call(_ => stage.Reset());
        Loaded.Wait(host, () => stage);
        Assert.Equal(name, stage.Name);
        Assert.Equal(start, stage.Player.Feet);
        Assert.Equal(first, host.Call(_ => Run(stage)));
        host.Call(_ => stage.Dispose());
    }

    /// <summary>What the page gets of a scene, from its first moment on. Only the room has nothing to tell.</summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void Every_scene_but_the_room_says_something_on_the_page(string name)
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = host.Call(engine => new Stage(engine, new PlayerTuning(), name));
        Assert.Equal(name == "room", host.Call(_ => stage.Notice) is "");
        Loaded.Wait(host, () => stage);
        Assert.Equal(name == "room", host.Call(_ => stage.Notice) is "");
        host.Call(_ => stage.Dispose());
    }

    [Fact]
    public void An_unknown_name_is_refused_and_the_scene_plays_on()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "room");
            ArgumentException refusal = Assert.Throws<ArgumentException>(() => stage.Start("nowhere"));
            Assert.Contains("room", refusal.Message);
            Assert.Equal("room", stage.Name);
            Run(stage);
        });
    }

    private static (Vector3, string?) Run(Stage stage)
    {
        FpsInputFrame forward = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
        for (int i = 0; i < 60; i++) stage.Step(forward, Step);
        stage.Player.Publish(1);
        stage.Scene.Publish();
        return (stage.Player.Feet, stage.Scene.Observe()?.ToJsonString());
    }
}
