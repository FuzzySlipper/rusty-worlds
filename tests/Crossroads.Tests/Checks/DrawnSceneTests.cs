using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Testing;

namespace Crossroads.Tests.Checks;

/// <summary>The scenes that <c>scripts/drawn.py</c> takes pictures of can be started and are offered to nobody. What is drawn in them only that script sees.</summary>
public sealed class DrawnSceneTests
{
    [Fact]
    public void Each_starts_by_its_name_says_where_to_look_and_is_in_no_list()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "street");
        foreach ((string name, _, _) in SceneList.ForChecks)
            host.Call(_ =>
            {
                stage.Start(name);
                stage.Scene.Publish();
                Assert.Equal(name, stage.Name);
                Assert.DoesNotContain(SceneList.All, scene => scene.Name == name);
                JsonObject views = stage.Scene.Observe()!;
                Assert.All(views["perspective"]!.AsObject(), point => Assert.InRange((double)point.Value![0]!, .01, .49));
                Assert.All(views["orthographic"]!.AsObject(), point => Assert.InRange((double)point.Value![0]!, .51, .99));
                Assert.All(views.SelectMany(view => view.Value!.AsObject()), point => Assert.InRange((double)point.Value![1]!, .01, .99));
            });
        // The next scene has the player's own eyes again.
        host.Call(_ =>
        {
            stage.Start("street");
            stage.Scene.Publish();
            stage.Dispose();
        });
    }
}
