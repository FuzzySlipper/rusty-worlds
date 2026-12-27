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
    private const float Step = 1f / 20;

    /// <summary>Chosen from the menu, in the middle of it: nothing begins again, and what was drawn before is gone.</summary>
    [Fact]
    public void Each_way_of_drawing_follows_any_other_while_the_street_goes_on() => Play(Way.Boxes, (stage, drawn) =>
    {
        Way[] all = Enum.GetValues<Way>();
        foreach (Way way in (Way[])[.. all, .. all.Reverse()])
        {
            Pass(stage, .5f);
            string before = stage.Scene.Everything();
            drawn.Now = way;
            drawn.Shadows = !drawn.Shadows;
            stage.Scene.Publish();
            stage.Scene.Publish();
            Assert.Equal(before, stage.Scene.Everything());
        }
    });

    /// <summary>The morning in the street with somebody who walks into the well, opens the chest and saves in the middle of it, the same to the last digit in each way.</summary>
    [Fact]
    public void The_same_happens_in_each_way()
    {
        string? inBoxes = null;
        foreach (Way way in Enum.GetValues<Way>())
        {
            Play(way, (stage, _) =>
            {
                stage.Player.Place(StreetMap.Well.Centre with { Y = .02f, Z = StreetMap.Well.Centre.Z + 2 }, 0);
                for (int i = 0; i < 40; i++) stage.Step(new(Vector2.UnitY, false, false, false, false, false, false, Vector2.Zero, Vector2.Zero), Step);
                Vector3 stopped = stage.Player.Feet;
                Assert.True(stopped.Z > StreetMap.Well.Centre.Z + StreetMap.Well.Size.Z / 2, $"{way}: {stopped}");
                ((StreetScene)stage.Scene).Street.Opening("shop-door").Open();
                Pass(stage, 5);
                Assert.True(stage.Saves.Save());
                stage.Reload();
                Pass(stage, 5);
                string everything = $"{stopped} {stage.Scene.Everything()}";
                Assert.Equal(inBoxes ??= everything, everything);
                stage.Reset();
                Assert.Equal(way, stage.Drawn.Now);
                stage.Scene.Publish();
            });
        }
    }

    private static void Pass(Stage stage, float seconds)
    {
        for (float gone = 0; gone < seconds; gone += Step)
        {
            stage.Step(default, Step);
            stage.Scene.Publish();
        }
    }

    private static void Play(Way way, Action<Stage, DrawnAs> play)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            DrawnAs drawn = new(way);
            using Stage stage = new(engine, new PlayerTuning(), "street", looks: drawn);
            play(stage, drawn);
        });
    }
}
