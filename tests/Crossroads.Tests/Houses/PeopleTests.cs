using Crossroads.Houses;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Testing;

namespace Crossroads.Tests.Houses;

public sealed class PeopleTests
{
    /// <summary>Whoever goes back and forth between scenes would otherwise have the Engine keep the people of every visit.</summary>
    [Theory, InlineData("houses"), InlineData("letter")]
    public void Whoever_lives_there_is_let_go_when_the_scene_is_left(string name)
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, name);
        host.Call(_ =>
        {
            stage.Player.Publish(1);
            stage.Scene.Publish();
            HousesScene scene = Assert.IsType<HousesScene>(stage.Scene);
            Assert.True(scene.HasBodies);
            stage.Dispose();
            Assert.False(scene.HasBodies);
        });
    }
}
