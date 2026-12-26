using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using RustyWorlds.Developing;

namespace RustyWorlds.Tests.Developing;

/// <summary>Named overlays that a developer switches on and off, and to which anything can add its own.</summary>
public sealed class OverlaysTests
{
    private readonly List<string> asked = [];

    private sealed class Counted(string name, List<string> asked) : IOverlay
    {
        public string Name => name;
        public string Shows => $"What {name} shows.";

        public void Draw(Drawing on)
        {
            asked.Add($"{name} at {on.At.X}, {on.Steps} steps, {on.Place}");
            on.Mark(on.At, 1, Ink.Fine);
        }

        public void Off() => asked.Add($"{name} off");
    }

    [Fact]
    public void Nothing_is_worked_out_or_drawn_while_it_is_off()
    {
        Seen seen = new(new Counted("one", asked), new Counted("other", asked));
        seen.Draw();
        Assert.Empty(asked);
        Assert.Empty(seen.Told);
        Assert.True(seen.Overlays.Switch("one", true));
        // Also in a world that is held, without a step.
        seen.Draw(steps: 0, "gate", new(3, 0, 0));
        Assert.Equal(["one at 3, 0 steps, gate"], asked);
        Assert.Equal(["one something"], seen.Told);
        Assert.Equal(new(3, 0, 0), Assert.Single(seen.Sets["one"]).A);
        seen.Overlays.Switch("one", false);
        seen.Draw();
        Assert.Equal(["one at 3, 0 steps, gate", "one off"], asked);
        Assert.Equal(["one something", "one nothing"], seen.Told);
    }

    [Fact]
    public void One_that_is_on_stays_on_from_scene_to_scene_and_the_old_one_is_let_go()
    {
        Seen seen = new(new Counted("one", asked), new Counted("other", asked));
        seen.Overlays.Switch("one", true);
        IReadOnlyList<string> on = seen.Overlays.On;
        Assert.Same(on, seen.Overlays.On);
        seen.Draw();
        seen.Overlays.Are(new Counted("other", asked));
        Assert.Empty(seen.Overlays.On);
        seen.Draw();
        seen.Overlays.Are(new Counted("one", asked));
        Assert.Equal(["one"], seen.Overlays.On);
        seen.Draw(at: new(1, 0, 0));
        Assert.Equal(["one at 0, 1 steps, ", "one off", "one at 1, 1 steps, "], asked);
        Assert.Equal(["one something", "one nothing", "one something"], seen.Told);
        // Switched off for good, wherever it was switched on.
        seen.Overlays.Are();
        seen.Overlays.AllOff();
        seen.Overlays.Are(new Counted("one", asked));
        Assert.Empty(seen.Overlays.On);
    }

    /// <summary>The Engine is told once each time one is switched, and not at every update nor for every scene: a developer may have hidden the set themselves meanwhile.</summary>
    [Fact]
    public void The_Engine_is_told_what_to_show_when_it_is_switched_and_not_again()
    {
        Seen seen = new(new Counted("one", asked), new Counted("other", asked));
        seen.Overlays.Switch("one", false);
        Assert.Empty(seen.Shown);
        seen.Overlays.Switch("one", true);
        seen.Overlays.Switch("one", true);
        for (int i = 0; i < 3; i++) seen.Draw();
        seen.Overlays.Are(new Counted("other", asked));
        seen.Overlays.Are(new Counted("one", asked), new Counted("other", asked));
        seen.Draw();
        Assert.Equal(["one shown"], seen.Shown);
        seen.Overlays.Switch("one", false);
        seen.Overlays.Switch("other", true);
        seen.Overlays.Are();
        seen.Overlays.AllOff();
        Assert.Equal(["one shown", "one hidden", "other shown", "other hidden"], seen.Shown);
    }

    [Fact]
    public void The_commands_name_them_all_and_say_what_there_is_instead_of_one_that_is_missing()
    {
        Seen seen = new(new Counted("one", asked), new Counted("other", asked));
        Assert.Equal("On: one.", seen.Commands.On("one").Message);
        Assert.Equal("one (on): What one shows.\nother (off): What other shows.", seen.Commands.List().Message);
        Assert.Equal("""[{"name":"one","shows":"What one shows.","on":true},{"name":"other","shows":"What other shows.","on":false}]""", seen.Commands.Data().Message);
        DebugCommandResult missing = seen.Commands.On("third");
        Assert.Equal((DebugCommandStatus.InvalidArguments, "There is no overlay 'third' here. There is one, other."), (missing.Status, missing.Message));
        Assert.Equal("On: one, other.", seen.Commands.On("all").Message);
        Assert.Equal("On: one.", seen.Commands.Off("other").Message);
        Assert.Equal("No overlay is on.", seen.Commands.Off("all").Message);
        seen.Overlays.Are();
        Assert.Equal("There are no overlays here.", seen.Commands.List().Message);
        Assert.Equal("There is no overlay 'one' here. There are none.", seen.Commands.On("one").Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData("all")]
    public void A_name_is_one_word_that_can_be_typed(string name) => Assert.Throws<ArgumentException>(() => new Seen(new Counted(name, asked)));

    [Fact]
    public void Two_of_one_name_are_a_mistake() => Assert.Throws<ArgumentException>(() => new Seen(new Counted("one", asked), new Counted("one", asked)));

    /// <summary>Everything turned is turned as walking counts it: a quarter turn takes -Z to +X.</summary>
    [Fact]
    public void A_box_and_a_circle_are_turned_as_whoever_walks_is()
    {
        Seen seen = new(new Overlay("shapes", "Shapes.", on =>
        {
            on.Box(new(-1, 0, -.1f), new(1, 2, .1f), Ink.Fine, MathF.PI / 2 - .2f);
            on.Circle(default, 2, Ink.Room, MathF.PI / 2, .3f);
        }));
        seen.Overlays.Switch("shapes", true);
        seen.Draw();
        OverlayItem box = Assert.Single(seen.Of("shapes", Ink.Fine));
        Vector3 along = Vector3.Transform(Vector3.UnitX, box.Rotation);
        Assert.Equal((0, 1, 0), (box.A.X, box.A.Y, box.A.Z));
        Assert.True(Vector3.Distance(along, new(MathF.Cos(MathF.PI / 2 - .2f), 0, MathF.Sin(MathF.PI / 2 - .2f))) < .001f, $"It lies along {along}.");
        Assert.All(seen.Of("shapes", Ink.Room), line => Assert.True(line.A.X > 1.9f && MathF.Abs(line.A.Z) < .6f && MathF.Abs(line.A.Length() - 2) < .001f, $"{line.A}"));
    }
}
