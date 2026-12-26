using System.Numerics;
using RustyWorlds.Pressing;

namespace RustyWorlds.Tests.Pressing;

/// <summary>One line for each push, and on and on while it is held.</summary>
public sealed class HeldWayTests
{
    private readonly List<string> went = [];
    private readonly HeldWay way;

    public HeldWayTests() => way = new((right, down, on) => went.Add($"{(right, down) switch { (1, 0) => "right", (-1, 0) => "left", (0, 1) => "down", _ => "up" }}{(on ? "+" : "")}"));

    private string Went(float seconds = 0)
    {
        for (int i = 0; i < (int)MathF.Round(seconds / .01f); i++) way.Step(.01f);
        string all = string.Join(' ', went);
        went.Clear();
        return all;
    }

    [Fact]
    public void A_key_goes_once_and_after_a_while_on_and_on()
    {
        way.Press(0, 1);
        Assert.Equal("down", Went(.4f));
        Assert.Equal("down+ down+ down+", Went(.3f));
        way.Release(0, 1);
        Assert.Equal("", Went(1));
        // The other one was pressed before the first came up.
        way.Press(0, 1);
        way.Press(1, 0);
        way.Release(0, 1);
        Assert.Equal("down right right+", Went(.45f));
    }

    [Fact]
    public void A_stick_does_the_same_and_has_to_come_back_in_between()
    {
        way.Push(new(.3f, .5f), true);
        Assert.Equal("", Went(1));
        way.Push(new(.1f, .7f), true);
        Assert.Equal("up up+", Went(.45f));
        // Trembling about the point at which it counts doesn't make it many.
        way.Push(new(0, .5f), true);
        way.Push(new(0, .65f), true);
        Assert.Equal("up+", Went(.1f));
        way.Push(new(0, .2f), true);
        Assert.Equal("", Went(1));
        way.Push(new(-1, .2f), true);
        Assert.Equal("left", Went());
    }

    [Fact]
    public void What_is_still_held_from_before_does_nothing()
    {
        way.Push(new(0, 1), counts: false);
        way.Push(new(0, 1), counts: true);
        Assert.Equal("", Went(1));
        way.Press(0, 1);
        way.Stop();
        Assert.Equal("down", Went(1));
        // A picture that stood still for a second isn't nine lines.
        way.Press(0, 1);
        way.Step(1);
        Assert.Equal("down down+", Went());
    }
}
