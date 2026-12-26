using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Developing;
using static Crossroads.Tests.Scenes.Window;

namespace Crossroads.Tests.Scenes;

/// <summary>A developer has the scenes go faster, and what happens in them stays the same.</summary>
public sealed class PaceTests
{
    [Theory]
    [InlineData("raid")]
    [InlineData("street")]
    [InlineData("night")]
    [InlineData("parish")]
    [InlineData("wagon")]
    [InlineData("downpour")]
    [InlineData("note")]
    public void The_same_happens_sixty_times_as_fast(string scene)
    {
        (string slow, double played) = Lived(1, 1200);
        Assert.Equal((slow, played), Lived(60, 20));
        Assert.Equal((slow, played), Lived(7.5, 160));

        (string, double) Lived(double speed, int updates)
        {
            (string, double) lived = default;
            Loaded.InTheWindow(scene, (product, window) =>
            {
                window.Tap(KeyboardControl.KeyT);
                product.Stage.Pace.Set(speed);
                window.Update(updates);
                lived = ($"{All(product.Stage)}\n{product.Stage.Scene.Written()}", Math.Round(product.Stage.Played * 60));
            });
            return lived;
        }
    }

    [Fact]
    public void It_stands_still_for_single_steps_and_goes_at_its_own_pace_in_the_next_game() => Loaded.InTheWindow("raid", (product, window) =>
    {
        window.Tap(KeyboardControl.KeyT);
        window.Update(5);
        Stage stage = product.Stage;
        PaceDebugModule commands = new(stage.Pace, () => stage.Play);
        commands.Speed(0);
        window.Update(1);
        double before = stage.Played;
        window.Update(10);
        Assert.Equal(before, stage.Played);
        commands.Step(4);
        window.Update(20);
        Assert.Equal(4, (stage.Played - before) * 60, .001);
        Assert.False(stage.Meddling.Happened);
        commands.Speed(20);
        Assert.True(stage.Meddling.Happened);
        stage.Reload();
        Assert.Equal((20, true), (stage.Pace.Speed, stage.Meddling.Happened));
        stage.Start("raid");
        Assert.Equal((1, false), (stage.Pace.Speed, stage.Meddling.Happened));
    });
}
