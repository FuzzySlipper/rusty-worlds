using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;

namespace Crossroads.Tests.Scenes;

/// <summary>A scene that is left takes its lights with it. One that stayed would shine in every scene after it, brighter with each time.</summary>
public sealed class LightsTests
{
    public static TheoryData<string> Scenes => [.. SceneList.All.Select(scene => scene.Name)];

    [Theory]
    [MemberData(nameof(Scenes))]
    public void No_light_is_left_of_a_scene_that_was_left(string name)
    {
        using EngineTestHost host = Loaded.Host();
        ulong before = BoxWorld.NextLight();
        Stage stage = Loaded.Begin(host, name);
        ulong after = BoxWorld.NextLight();
        host.Call(engine =>
        {
            Assert.NotEmpty(Taken(engine));
            stage.Dispose();
            Assert.Empty(Taken(engine));
        });

        // The Engine has no two lights of one number.
        List<ulong> Taken(IEngineContext engine)
        {
            List<ulong> taken = [];
            for (ulong id = before + 1; id < after; id++)
            {
                try
                {
                    engine.Graphics.CreateLight(new LightRequest(id, false, 0, LightDescriptor.Hemisphere(Vector3.One, Vector3.One, 1))).Dispose();
                }
                catch (Exception)
                {
                    taken.Add(id);
                }
            }
            return taken;
        }
    }
}
