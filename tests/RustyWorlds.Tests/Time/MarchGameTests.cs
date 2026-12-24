using RustyWorlds.Time;
using static RustyWorlds.Tests.Time.MarchGame;

namespace RustyWorlds.Tests.Time;

/// <summary>A march of days shown frame by frame, every way of resting on it, and a river worked out on the side, as Rusty Wandering has them.</summary>
public sealed class MarchGameTests
{
    /// <summary>A frame of the map at two hours a second.</summary>
    private const double Frame = 2d / 60;

    /// <summary>
    /// A hundred kilometres with whatever stops the party: it sleeps at night, camps when it meets someone, goes round a flood
    /// and waits out the wind. In one go it is the same as by the frame, and also saved and loaded on the way. Food is eaten on
    /// the march and in camp (Wandering #9469), and the river goes on beside it and isn't started afresh (#9878).
    /// </summary>
    [Fact]
    public void A_march_by_the_frame_is_the_same_march_as_in_one_go()
    {
        string whole = Cross(_ => double.PositiveInfinity, saves: false, looks: false);
        foreach (string part in (string[])["eats at the march", "eats at the camp", "eats at the sleep", "camp is over", "sleep is over", "wait is over", "detour is over", "march is over"])
            Assert.Contains(part, whole);
        Assert.Equal(whole, Cross(_ => Frame, saves: false, looks: true));
        Assert.Equal(whole, Cross(_ => 1, saves: true, looks: false));
        Assert.Equal(whole, Cross(dice => dice.NextDouble() * 3, saves: true, looks: true));
        Assert.Equal(whole, Cross(dice => dice.NextDouble() / 10, saves: true, looks: true));
    }

    private static string Cross(Func<Random, double> piece, bool saves, bool looks)
    {
        Random dice = new(3);
        MarchGame game = new(8.1, new() { Ford = 62 });
        game.SetOut(100);
        Passing came = Passing.GoesOn;
        while (came != Passing.Over)
        {
            came = game.March(piece(dice));
            if (came == Passing.GoesOn) Between();
            // Too windy still: it waits an hour, and the wind is judged again.
            else if (came == Passing.Held) Do("wait", 1);
            else if (came == Passing.Stopped)
                switch (game.Clock.StoppedBy!.Value.By)
                {
                    case "night": Do("sleep", null); break;
                    case "event": Do("camp", 5); break;
                    case "flood": Do("detour", 3); break;
                    case "wind": Do("wait", 1); break;
                }
        }
        Assert.Null(game.Clock.Passage);
        return game.World();

        void Do(string what, double? hours)
        {
            game.Clock.Begin(what, hours);
            while (game.Clock.Pass(piece(dice)) == Passing.GoesOn) Between();
        }

        void Between()
        {
            if (looks) game.River.CatchUp(game.Now);
            // Snow is slow to work out, so there is a little of it in each frame.
            if (looks) game.Snow.CatchUp(game.Now, most: 1);
            if (saves && dice.Next(8) == 0) game = game.SaveAndLoad();
        }
    }

    /// <summary>Wandering #9553, and Dagger 5171ad638: a halt on the map doesn't tire you, and a camp rests you.</summary>
    [Theory]
    [InlineData("sleep", 40 - 12 * 2)]
    [InlineData("inn", 40 - 12 * 2)]
    [InlineData("camp", 40 - 6 * 2)]
    [InlineData("wait", 40 - 6 * 2)]
    [InlineData("halt", 40)]
    public void Every_way_of_resting_rests_you_and_a_halt_does_not_tire(string rest, double tired)
    {
        // On a calm night, so that nothing stops the march.
        MarchGame game = new(22, new() { Way = new(0, 22, Most: 1000), Tired = new(40, 22, Most: 100) });
        game.SetOut(100);
        game.Clock.Begin(rest, 2);
        Assert.Equal(Passing.Over, game.Clock.Pass());
        Assert.Equal(tired, game.State.Tired.At(game.Now), 9);
        // The march has only waited meanwhile. An hour of it tires.
        Assert.Equal(Passing.GoesOn, game.Clock.Pass(1));
        Assert.Equal((25, tired + 4), (game.Now, Math.Round(game.State.Tired.At(game.Now), 9)));
    }

    /// <summary>Wandering #9739: what follows from the time alone can be asked for times to come, so a forecast counts the storms on the way.</summary>
    [Fact]
    public void A_forecast_counts_the_storms_that_come_on_the_way()
    {
        List<double> took = [];
        foreach (double from in (double[])[31.2, 63.7, 95.4])
        {
            MarchGame game = new(from, new() { Way = new(0, from, Most: 1000) });
            game.SetOut(30);
            // Nothing stops this party.
            while (game.Clock.Pass(Frame) != Passing.Over) { }
            Assert.Equal(Forecast(from, 30), game.Now, 6);
            took.Add(game.Now - from);
        }
        Assert.True(took.Max() > took.Min() * 1.2, string.Join(", ", took));
    }

    /// <summary>Wandering #9738: the weather on the open map is that of the clock at every frame.</summary>
    [Fact]
    public void The_weather_shown_on_the_way_is_the_weather_now()
    {
        MarchGame game = new(8, new() { Way = new(0, 8, Most: 1000) });
        game.SetOut(20);
        HashSet<double> shown = [];
        while (game.Clock.Pass(Frame) != Passing.Over)
        {
            // What was marched in the last frame went by the weather that was shown.
            shown.Add(Sky(game.Now));
            Assert.Equal(Pace("march", Math.BitDecrement(game.Now)), game.State.Way.Rate);
        }
        Assert.True(shown.Count > 10, $"{shown.Count}");
    }

    /// <summary>Wandering #9902: after an hour it still blows, after twenty it has died down, and after forty another wind has come.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(20, false)]
    [InlineData(40, true)]
    public void After_waiting_out_a_wind_for_however_long_it_is_judged_again(double hours, bool blows)
    {
        MarchGame game = new(0, new());
        game.SetOut(10);
        Assert.Equal((Passing.Held, 0), (game.March(1), game.Now));
        game.Clock.Begin("wait", hours);
        game.Clock.Pass();
        Assert.Equal(hours, game.Now);
        Assert.Equal(blows, game.March(.01) == Passing.Held);
    }

    /// <summary>Wandering #10068: a week of snow, and no step does more than its share of it.</summary>
    [Fact]
    public void New_snow_is_worked_out_a_little_at_a_time()
    {
        MarchGame game = new(0, new()), atOnce = new(0, new());
        foreach (MarchGame each in (MarchGame[])[game, atOnce]) each.Clock.Step(7 * 24);
        int frames = 0;
        for (bool done = false; !done; frames++)
        {
            int before = game.SnowSteps;
            done = game.Snow.CatchUp(game.Now, most: 2);
            Assert.InRange(game.SnowSteps - before, 0, 2);
        }
        Assert.InRange(frames, 84, 86);
        atOnce.Snow.CatchUp(atOnce.Now);
        Assert.Equal(atOnce.State.Snow, game.State.Snow);
    }
}
