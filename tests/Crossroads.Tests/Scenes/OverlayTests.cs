using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Developing;
using static Crossroads.Tests.Scenes.Window;

namespace Crossroads.Tests.Scenes;

/// <summary>A developer has things drawn over a scene, and nothing in it goes otherwise for that.</summary>
public sealed class OverlayTests
{
    [Theory]
    [InlineData("raid", "people, bodies, blows, things, grid, ways, days")]
    [InlineData("street", "people, bodies, things, doors, grid, ways")]
    [InlineData("night", "people, bodies, things, doors, grid, ways, noticing")]
    [InlineData("parish", "people, bodies, blows, things, doors, grid, ways")]
    [InlineData("wagon", "people, bodies, blows, things, doors, grid, ways")]
    [InlineData("ring", "grid, blows")]
    [InlineData("barrels", "people, bodies, blows, blasts, doors, grid")]
    [InlineData("market", "people, bodies, zones, doors, grid, ways")]
    [InlineData("walking", "doors, grid, ways")]
    public void The_world_goes_on_as_if_nothing_were_drawn(string scene, string overlays)
    {
        Assert.Equal(Lived(drawn: false), Lived(drawn: true));

        string Lived(bool drawn)
        {
            string lived = "";
            Loaded.InTheWindow(scene, (product, window) =>
            {
                Assert.Equal(overlays, string.Join(", ", product.Overlays.Here.Select(one => one.Name)));
                if (drawn) foreach (IOverlay one in product.Overlays.Here) product.Overlays.Switch(one.Name, true);
                window.Tap(KeyboardControl.KeyT);
                Assert.False(product.Stage.Play.Waits);
                for (int second = 0; second < 10; second++)
                {
                    window.Update(60);
                    lived += $"{All(product.Stage)}\n{product.Stage.Scene.Written()}\n";
                }
            });
            return lived;
        }
    }

    [Fact]
    public void At_night_what_each_has_taken_in_is_the_overlay() => Loaded.InTheWindow("night", (product, window) =>
    {
        window.Update(1);
        Assert.True(product.Console.Do("heads").Done);
        window.Update(2);
        Assert.Equal(["noticing"], product.Overlays.On);
        Assert.True(product.Console.Do("heads").Done);
        window.Update(2);
        Assert.Empty(product.Overlays.On);
    });

    [Fact]
    public void What_is_on_stays_on_in_the_next_scene_as_far_as_that_has_it() => Loaded.InTheWindow("street", (product, window) =>
    {
        product.Overlays.Switch("people", true);
        product.Overlays.Switch("grid", true);
        window.Update(2);
        product.Stage.Start("walking");
        window.Update(2);
        Assert.Equal(["grid"], product.Overlays.On);
        product.Stage.Start("street");
        window.Update(2);
        Assert.Equal(["people", "grid"], product.Overlays.On);
    });
}
