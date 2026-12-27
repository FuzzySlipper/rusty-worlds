using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Developing;
using static Crossroads.Tests.Scenes.Window;

namespace Crossroads.Tests.Scenes;

/// <summary>What made Crossroads slow is found and named, and to look for it changes nothing.</summary>
public sealed class SlowTests
{
    /// <summary>What is slowed down is so much slower than anything else that a busy machine doesn't take its place.</summary>
    [Fact]
    public void A_part_that_is_slow_on_purpose_is_found_and_named() => Loaded.InTheWindow("village", (product, window) =>
    {
        window.Tap(KeyboardControl.KeyT);
        product.Timings.Switch(true);
        window.Update(30);
        product.Stage.Dawdles = 1500;
        window.Update(30);
        SlowMoment slow = product.Timings.Slowest()[0];
        Assert.Equal("the scene > something slow on purpose", string.Join(" > ", slow.Most!.Path));
        Assert.StartsWith("village, after ", slow.Where);
        Assert.InRange(slow.Milliseconds, 1499, 60_000);
        Assert.Equal(1, slow.Most.Calls);
        // It ran once, and everything else in each step.
        string[] parts = [.. product.Timings.Parts().Select(part => string.Join(" > ", part.Path))];
        Assert.All((string[])["keys", "the player", "the scene > deciding > choosing", "the scene > fighting", "the page", "drawing"], one => Assert.Contains(one, parts));
        Assert.Equal(60, product.Timings.Parts().Single(part => part.Path is ["the scene"]).Updates);
    });

    /// <summary>A stop is often in the walking, so it says which part of that.</summary>
    [Theory]
    [InlineData("raid", "deciding > acting > going after somebody > walking > looking for a way")]
    [InlineData("raid", "deciding > acting > going after somebody > walking > keeping apart")]
    [InlineData("raid", "deciding > sensing > what stands between")]
    [InlineData("walking", "keeping up the map for walking")]
    public void Walking_has_names_for_its_parts(string scene, string part) => Loaded.InTheWindow(scene, (product, window) =>
    {
        window.Tap(KeyboardControl.KeyT);
        product.Timings.Switch(true);
        window.Update(300);
        Assert.Contains($"the scene > {part}", product.Timings.Parts().Select(one => string.Join(" > ", one.Path)));
    });

    [Theory]
    [InlineData("raid")]
    [InlineData("night")]
    [InlineData("downpour")]
    public void The_world_goes_on_as_if_nothing_were_timed(string scene)
    {
        Assert.Equal(Lived(timed: false), Lived(timed: true));

        string Lived(bool timed)
        {
            string lived = "";
            Loaded.InTheWindow(scene, (product, window) =>
            {
                product.Timings.Switch(timed);
                window.Tap(KeyboardControl.KeyT);
                Assert.False(product.Stage.Play.Waits);
                for (int second = 0; second < 10; second++)
                {
                    window.Update(60);
                    lived += $"{All(product.Stage)}\n{product.Stage.Scene.Written()}\n";
                }
                Assert.Equal(timed, product.Timings.Updates > 0);
            });
            return lived;
        }
    }
}
