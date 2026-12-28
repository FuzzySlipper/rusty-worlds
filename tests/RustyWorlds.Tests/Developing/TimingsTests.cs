using System.Diagnostics;
using System.Text.Json.Nodes;
using Rusty.Engine;
using RustyWorlds.Developing;

namespace RustyWorlds.Tests.Developing;

/// <summary>What took the time in an update, by a clock that the test moves on.</summary>
public sealed class TimingsTests
{
    private const double Step = 1 / 60.0;

    private static readonly Part people = new("people"), errands = new("errands"), paths = new("paths"), weather = new("weather");

    private long now = 1;
    private ulong step;

    private Timings On(Func<string>? where = null)
    {
        Timings timings = new(where, () => now);
        timings.Switch(true);
        return timings;
    }

    private void Pass(double milliseconds) => now += (long)(milliseconds * Stopwatch.Frequency / 1000);

    private static ProductUpdateFacts Facts(ulong step, double hostSeconds) => new(ProductLifecycleState.Running, 1, 1, 0, step, 60, 1, 0, Step, false, 1, 0, hostSeconds);

    /// <summary>What isn't in an update is timed by nobody: a part that was never met before would be written down.</summary>
    private static void NobodyTimes()
    {
        Part[] others = [.. Enumerable.Range(0, 5).Select(i => new Part($"outside {i}"))];
        int next = 0;
        Assert.Equal(0, Memory.Least(others.Length, () => { using (others[next++].Time()) { } }));
    }

    /// <summary>An update, and then the time until the next is due.</summary>
    private void Update(Timings timings, Action does, double hostSeconds = Step)
    {
        long began = now;
        using (timings.Begin(Facts(step++, hostSeconds))) does();
        now = Math.Max(now, began + (long)(Step * Stopwatch.Frequency));
    }

    [Fact]
    public void A_moment_says_which_part_inside_which_took_the_time_and_how_often_it_ran()
    {
        Timings timings = On(() => "in the town");
        for (int i = 0; i < 100; i++) Update(timings, () => Town(1, .1));
        Update(timings, () => Town(40, 7));
        for (int i = 0; i < 20; i++) Update(timings, () => Town(1, .1));

        SlowMoment slow = timings.Slowest()[0];
        Assert.Equal(("in the town", 100UL, 0.0), (slow.Where, slow.Step, slow.Outside));
        Assert.Equal(40 * 7 + 3, slow.Milliseconds, 3);
        Assert.Equal(["people", "people > errands", "people > errands > paths", "weather"], slow.Parts.Select(part => string.Join(" > ", part.Path)));
        TimedPart most = slow.Most!;
        Assert.Equal(["people", "errands", "paths"], most.Path);
        Assert.Equal(40, most.Calls);
        Assert.Equal(280, most.Milliseconds, 3);
        // What a part takes as a rule is kept roughly.
        Assert.InRange(most.Usual, .1 * .87, .1 * 1.13);
        // What was in none of the parts inside it.
        Assert.Equal((1, 0), (Math.Round(slow.Parts[0].Itself, 3), Math.Round(slow.Parts[1].Itself, 3)));

        // The one that holds the world up once in a while is told from those that take as long each time.
        Assert.Equal(["people > errands > paths", "people > errands", "people"], timings.Parts().Where(part => part.Seldom).Select(part => string.Join(" > ", part.Path)).Reverse());
        Assert.InRange(timings.Usual, 3.1 * .87, 3.1 * 1.13);

        void Town(int asks, double each)
        {
            using (people.Time())
            {
                Pass(1);
                using (errands.Time())
                    for (int i = 0; i < asks; i++) using (paths.Time()) Pass(each);
            }
            using (weather.Time()) Pass(1);
            Pass(1);
        }
    }

    [Fact]
    public void What_a_busy_machine_does_to_any_part_is_not_called_slow_and_a_part_that_seldom_runs_is()
    {
        Timings timings = On();
        for (int i = 0; i < 100; i++)
            Update(timings, () =>
            {
                using (people.Time()) Pass(i == 50 ? 3 : .1);
                using (weather.Time()) Pass(12);
                if (i % 20 == 0) using (errands.Time()) Pass(40);
            });
        Assert.Equal([false, false, true], timings.Parts().OrderBy(part => part.Longest).Select(part => part.Seldom));
    }

    [Fact]
    public void Of_several_that_share_the_time_none_is_blamed()
    {
        Timings timings = On();
        Update(timings, () =>
        {
            using (people.Time())
            {
                using (errands.Time()) Pass(40);
                using (paths.Time()) Pass(40);
            }
            using (weather.Time()) Pass(10);
        });
        Assert.Equal(["people"], timings.Slowest()[0].Most!.Path);
        Update(timings, () =>
        {
            using (errands.Time()) Pass(40);
            using (paths.Time()) Pass(40);
            using (weather.Time()) Pass(40);
        });
        Assert.Null(timings.Slowest()[0].Most);
    }

    [Fact]
    public void What_passed_between_two_updates_is_told_apart_and_a_pause_is_none()
    {
        Timings timings = On();
        for (int i = 0; i < 10; i++) Update(timings, () => Pass(2));
        Assert.All(timings.Slowest(), one => Assert.Equal(0, one.Outside));
        Pass(180);
        Update(timings, () => Pass(2), hostSeconds: .18 + Step);
        Assert.Equal((180, 182), (Math.Round(timings.Slowest()[0].Outside, 1), Math.Round(timings.Slowest()[0].Milliseconds, 1)));

        // The Engine counts no time while the game is paused.
        timings.Forget();
        Update(timings, () => Pass(2));
        Pass(60_000);
        Update(timings, () => Pass(2), hostSeconds: 0);
        Assert.All(timings.Slowest(), one => Assert.Equal(0, one.Outside));

        // The update after a slow one comes late because of that one, and isn't blamed for it again.
        Update(timings, () => Pass(300));
        Update(timings, () => Pass(2), hostSeconds: .3);
        Assert.Equal(1, timings.Slowest().Count(one => one.Milliseconds > 10));
    }

    [Fact]
    public void The_slowest_of_each_minute_are_kept_for_ten()
    {
        Timings timings = On();
        // A bad minute, and then one stop in each.
        for (int i = 0; i < 30; i++) Update(timings, () => Pass(200 + i));
        for (int minute = 1; minute < 5; minute++)
        {
            Pass(60_000);
            Update(timings, () => Pass(50 + minute), hostSeconds: 0);
        }
        Assert.Equal([229, 228, 227, 226, 225, 224, 54, 53, 52, 51], timings.Slowest().Select(one => (int)Math.Round(one.Milliseconds)));
        long first = timings.Slowest()[0].Number;
        Assert.NotNull(timings.Find(first));
        Pass(6 * 60_000);
        Assert.Equal([54, 53, 52, 51], timings.Slowest().Select(one => (int)Math.Round(one.Milliseconds)));
        Assert.Null(timings.Find(first));
        Pass(60 * 60_000);
        Assert.Empty(timings.Slowest());
    }

    [Fact]
    public void Off_it_does_nothing_and_neither_way_does_it_make_memory()
    {
        Timings timings = new(clock: () => now);
        Action once = () =>
        {
            using (timings.Begin(Facts(step, Step))) Many();
        };
        Assert.Equal(0, Memory.Least(20, once));
        Assert.Equal((0, 0), (timings.Updates, timings.Parts().Count));

        timings.Switch(true);
        // The slowest of a minute are kept, and these are all alike.
        for (int i = 0; i < 10; i++) once();
        Assert.Equal(0, Memory.Least(20, once));
        Assert.Equal(30, timings.Updates);

        // Off again, what was found can still be read.
        timings.Switch(false);
        once();
        Assert.Equal((30, 6), (timings.Updates, timings.Slowest().Count));
        timings.Switch(true);
        Assert.Equal((0, 0), (timings.Updates, timings.Slowest().Count));

        static void Many()
        {
            for (int i = 0; i < 50; i++)
                using (people.Time())
                using (errands.Time())
                    using (paths.Time()) { }
        }
    }

    [Fact]
    public void New_memory_and_the_clearing_up_of_it_are_told_with_the_part_they_fell_into()
    {
        Timings timings = On();
        byte[]? made = null;
        Update(timings, () =>
        {
            using (people.Time())
            {
                using (errands.Time()) made = new byte[100_000];
                using (paths.Time()) GC.Collect(0);
            }
            using (weather.Time()) { }
        });
        Dictionary<string, TimedPart> parts = timings.Slowest()[0].Parts.ToDictionary(part => part.Path[^1]);
        GC.KeepAlive(made);
        Assert.InRange(parts["errands"].Bytes, 100_000, 101_000);
        // Clearing up gives away what is left of a started block of 8 KB, and .NET counts it as used.
        Assert.InRange(parts["people"].Bytes, 100_000, 125_000);
        Assert.Equal(0, parts["weather"].Bytes);
        Assert.True(parts["paths"].Clearing > 0);
        Assert.True(parts["people"].Clearing >= parts["paths"].Clearing && timings.Slowest()[0].Whole.Clearing >= parts["people"].Clearing);
    }

    [Fact]
    public void One_that_throws_is_over_and_what_other_threads_do_is_no_part_of_it()
    {
        Timings timings = On();
        Assert.Throws<InvalidOperationException>(() => Update(timings, () =>
        {
            using (people.Time())
            using (errands.Time())
            {
                Pass(5);
                throw new InvalidOperationException();
            }
        }));
        NobodyTimes();
        Assert.Equal(5, timings.Slowest()[0].Most!.Milliseconds, 3);

        timings.Forget();
        Update(timings, () =>
        {
            Thread beside = new(() => { using (weather.Time()) { } });
            beside.Start();
            beside.Join();
            using (people.Time()) Pass(1);
        });
        Assert.Equal(["people"], timings.Slowest()[0].Parts.Select(part => part.Path[^1]));
    }

    [Fact]
    public void A_part_that_begins_itself_again_is_one_and_there_are_no_more_than_can_be_read()
    {
        Timings timings = On();
        Update(timings, () => Down(5));
        TimedPart only = Assert.Single(timings.Slowest()[0].Parts);
        Assert.Equal((6, 6), (only.Calls, Math.Round(only.Milliseconds, 3)));

        Update(timings, () =>
        {
            for (int i = 0; i < Timings.MostParts + 100; i++) using (new Part($"number {i}").Time()) { }
        });
        Assert.True(timings.TooMany);
        Assert.Equal(Timings.MostParts, timings.Parts().Count);

        void Down(int left)
        {
            using Timing timing = people.Time();
            Pass(1);
            if (left > 0) Down(left - 1);
        }
    }

    [Fact]
    public void It_can_be_switched_and_forgotten_in_the_middle_of_an_update()
    {
        Timings timings = On();
        Update(timings, () =>
        {
            using (people.Time())
            {
                timings.Forget();
                using (errands.Time()) Pass(1);
            }
        });
        Assert.Equal((0, 0), (timings.Updates, timings.Slowest().Count));
        NobodyTimes();
        Update(timings, () =>
        {
            using (people.Time())
            {
                timings.Switch(false);
                timings.Switch(true);
                // As when a tool has the game update itself.
                using (timings.Begin(Facts(0, Step))) using (weather.Time()) Pass(1);
            }
            using (errands.Time()) Pass(1);
        });
        Assert.Equal(1, timings.Updates);
        Assert.Equal(["weather"], timings.Parts().Select(part => part.Path[^1]));
        Update(timings, () => { using (people.Time()) Pass(1); });
        Assert.Equal(["weather", "people"], timings.Parts().Select(part => part.Path[^1]));
    }

    [Fact]
    public void The_commands_tell_it_in_words_and_as_data_and_the_page_opens_a_moment()
    {
        Timings timings = On(() => "in the town");
        SlowDebugModule slow = new(timings);
        Assert.Equal("No update is over yet.", slow.List().Message);
        for (int i = 0; i < 9; i++) Update(timings, () => { using (people.Time()) Pass(1); });
        Update(timings, () =>
        {
            using (people.Time())
            {
                Pass(1);
                for (int i = 0; i < 3; i++) using (errands.Time()) Pass(100);
            }
            using (weather.Time()) Pass(1);
        });
        Pass(3000);
        long number = timings.Slowest()[0].Number;
        string[] list = slow.List().Message.Split('\n');
        Assert.Matches(@"^An update takes (0\.9\d|1\.\d) ms as a rule, by 10 of them\.$", list[0]);
        Assert.StartsWith($"{number}: 302 ms, 3 s ago, in the town. people > errands: 300 ms in 3 calls, and it ran only then", list[1]);

        string[] whole = slow.Show(number).Message.Split('\n');
        Assert.StartsWith($"{number}: 302 ms, 3 s ago, in the town, simulation step 9", whole[0]);
        Assert.Equal(["update", "people", "errands"], whole[2..5].Select(line => line.Split(' ')[^1]));
        Assert.All(whole, line => Assert.InRange(line.Length, 1, 70));
        Assert.Contains("and 1 more that took next to nothing", whole);
        Assert.False(slow.Show(999).Succeeded);
        Assert.False(slow.Moment(999).Succeeded);

        JsonNode data = JsonNode.Parse(slow.Data().Message)!;
        Assert.Equal((true, 10, (int)number), ((bool)data["on"]!, (int)data["updates"]!, (int)data["moments"]![0]!["number"]!));
        Assert.Equal("""["people","errands"]""", data["moments"]![0]!["most"]!.ToJsonString());
        Assert.Equal(["people", "errands", "weather"], data["parts"]!.AsArray().Select(part => (string)part!["path"]!.AsArray()[^1]!));
        JsonNode moment = JsonNode.Parse(slow.Moment(number).Message)!;
        Assert.Equal((9, 3, 302), ((int)moment["simulationStep"]!, (int)moment["parts"]![1]!["calls"]!, (int)Math.Round((double)moment["ms"]!)));

        JsonArray page = JsonNode.Parse(new MenuDebugModule(() => [EveryGamesPages.Slow(timings)]).Data("slow").Message)!["lines"]!.AsArray();
        JsonNode row = page.First(line => (string)line!["kind"]! == "row")!;
        Assert.Equal(($"{number}: 302 ms", $"slow.show {number}"), ((string)row["text"]!, (string)row["choices"]![0]!["command"]!));

        Assert.True(slow.Forget().Succeeded);
        Assert.True(slow.Off().Succeeded);
        Assert.Equal("Nothing is timed.", slow.Parts().Message);
        Assert.True(slow.On().Succeeded && timings.IsOn);
    }
}
