using Rusty.Engine.Debugging;
using RustyWorlds.Developing;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Developing;

/// <summary>The world goes faster by more steps in an update, slower by fewer updates with one, and stands still but for single ones.</summary>
public sealed class PaceTests
{
    private const double Step = 1.0 / 60;
    private readonly PlayTime play = new();
    private readonly Meddling meddling = new();
    private readonly Pace pace;
    private readonly PaceDebugModule commands;
    private bool menu;
    private double slowed = 1;

    public PaceTests()
    {
        pace = new(meddling);
        play.Holds("a menu", () => menu);
        play.Changes("a heavy blow", () => slowed);
        pace.Governs(play);
        commands = new(pace, () => play);
    }

    /// <summary>So many updates with one step's time each, on a machine on which one takes this long. Returns how many steps were taken.</summary>
    private int Update(int updates, double seconds = Step)
    {
        int took = 0;
        for (int i = 0; i < updates; i++)
        {
            uint steps = pace.Steps(play, play.Rate > 0 ? 1u : 0, seconds);
            for (; steps > 0 && play.Goes; steps--, took++) play.Passed(Step);
        }
        return took;
    }

    [Theory]
    [InlineData(1, 60)]
    [InlineData(1.5, 90)]
    [InlineData(8.1, 486)]
    [InlineData(60, 3600)]
    public void Faster_is_more_steps_and_none_is_lost(double times, int steps)
    {
        commands.Speed(times);
        Assert.Equal((1, steps), (play.Rate, Update(60)));
    }

    [Fact]
    public void Slower_is_left_to_the_Engine_and_what_else_slows_the_world_counts_as_well()
    {
        commands.Speed(.25);
        Assert.Equal((.25, 1u), (play.Rate, play.Steps(1)));
        commands.Speed(8);
        slowed = .25;
        Assert.Equal((1, 2u), (play.Rate, play.Steps(1)));
        slowed = .1;
        Assert.Equal((.8, 1u), (Math.Round(play.Rate, 6), play.Steps(1)));
    }

    [Fact]
    public void A_world_that_stands_still_goes_on_by_the_steps_that_are_asked_for()
    {
        Assert.Equal("The world stands still, and goes on by single steps.", commands.Speed(0).Message);
        Assert.Equal((0, "a developer", 0), (play.Rate, play.HeldBy, Update(10)));
        Assert.Equal("The world stands still, but for one step.", commands.Step(1).Message);
        Assert.Equal(1, Update(10));
        commands.Step(100);
        Assert.Equal((100, 0), (Update(200), Update(10)));
        menu = true;
        Assert.Equal((DebugCommandStatus.InvalidArguments, "The world stands still, and goes on by single steps. Now a menu holds it."), (commands.Step(1).Status, commands.Step(1).Message));
        menu = false;
        Assert.False(meddling.Happened);
        // A step stops a world that runs.
        commands.Speed(1);
        commands.Step(3);
        Assert.Equal(3, Update(10));
    }

    [Fact]
    public void A_machine_that_cannot_keep_up_takes_only_so_many_steps_at_once_and_it_is_said_how_fast_it_goes()
    {
        commands.Speed(60);
        Assert.Equal((60u, 100u), (play.Steps(5), play.Steps(100)));
        Update(20, seconds: .1);
        Assert.Equal("The world goes 60 times as fast, or would: it reaches 10 times.", commands.Now().Message);
        Assert.Equal("{\"speed\":60,\"reached\":10,\"goes\":true,\"heldBy\":null}", commands.Data().Message);
        Update(120);
        Assert.Equal("The world goes 60 times as fast.", commands.Now().Message);
    }

    /// <summary>At 55 updates a second one of eleven has time for two steps, and the most in one update is sixty.</summary>
    [Fact]
    public void A_speed_that_is_nearly_reached_is_said_as_it_is()
    {
        commands.Speed(60);
        for (int i = 1; i <= 110; i++) pace.Steps(play, i % 11 == 0 ? 2u : 1, 1.0 / 55);
        Assert.Equal("The world goes 60 times as fast, or would: it reaches 55 times.", commands.Now().Message);
    }

    /// <summary>The scenes say what holds them after the developer's own line.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_keeps_a_stopped_world_from_a_step_is_named(bool screen)
    {
        bool holds = true;
        if (screen) play.Screen("your pack", () => holds, Behind.Held);
        else play.Holds("loading ground", () => holds);
        string by = screen ? "your pack" : "loading ground", held = $"The world stands still, and goes on by single steps. Now {by} holds it.";
        Assert.Equal((DebugCommandStatus.InvalidArguments, held), (commands.Step(1).Status, commands.Step(1).Message));
        Assert.Equal(held, commands.Now().Message);
        Assert.Contains($"\"heldBy\":\"{by}\"", commands.Data().Message);
        holds = false;
        Assert.Equal("The world stands still, and goes on by single steps.", commands.Now().Message);
        Assert.Equal((DebugCommandStatus.Success, 1), (commands.Step(1).Status, Update(5)));
    }

    [Fact]
    public void Only_a_game_that_went_faster_is_marked_and_the_next_one_goes_at_its_own_pace()
    {
        commands.Speed(.5);
        Assert.Equal("The world goes at its own pace.", commands.Speed(1).Message);
        Assert.False(meddling.Happened);
        Assert.Equal($"The world goes 2 times as fast. {Meddling.Says}", commands.Speed(2).Message);
        Assert.Equal("The world goes 3 times as fast.", commands.Speed(3).Message);
        pace.Begin();
        Assert.Equal((1, "time.speed"), (pace.Speed, meddling.By));
        Assert.Equal("It goes from 0 to 60 times as fast.", commands.Speed(61).Message);
        Assert.Equal("It goes from 0 to 60 times as fast.", commands.Speed(double.NaN).Message);
        Assert.Equal("It takes from 1 to 3600 steps.", commands.Step(0).Message);
    }
}
