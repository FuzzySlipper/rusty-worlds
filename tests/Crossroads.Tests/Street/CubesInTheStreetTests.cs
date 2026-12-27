using System.Numerics;
using Crossroads.Cubes;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Testing;

namespace Crossroads.Tests.Street;

/// <summary>The street drawn in small cubes. However it is drawn, it is the same street to walk in and to use.</summary>
public sealed class CubesInTheStreetTests
{
    [Fact]
    public void Every_way_of_drawing_follows_the_other_while_it_goes_on() => Play((stage, drawn) =>
    {
        string before = stage.Scene.Everything();
        foreach (Way way in (Way[])[.. Enum.GetValues<Way>(), .. Enum.GetValues<Way>().Reverse()])
        {
            drawn.Now = way;
            stage.Scene.Publish();
            stage.Scene.Publish();
        }
        Assert.Equal(before, stage.Scene.Everything());
    });

    private static void Play(Action<Stage, DrawnAs> play)
    {
        using EngineTestHost host = Loaded.Host();
        DrawnAs drawn = new(Way.Boxes);
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "street", looks: drawn);
            play(stage, drawn);
        });
    }
}
