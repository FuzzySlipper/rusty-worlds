using System.Diagnostics;
using RustyWorlds.Questing;
using RustyWorlds.Time;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Questing;

/// <summary>What a thousand quests under way cost.</summary>
[Collection(ByThemselves.Name)]
public sealed class ManyQuestsTests(ITestOutputHelper output)
{
    [Fact]
    public void A_thousand_cost_nothing_until_something_is_told_and_then_only_whoever_waits_for_it_is_asked()
    {
        int asked = 0, missed = 0;
        QuestPart Needs(string name, string on) => new(name, _ => ["ann"], null) { Shared = true, On = [on], IsLost = (_, _) => { missed++; return false; } };
        Wait Waits(string name, string on) => new(name, _ => { asked++; return false; }) { On = [on], Ends = "done" };
        Quests quests = new([new("flour", ["done", "late", "came to nothing"], [Waits("goods", "goods moved"), Waits("word", "word came")]) { Limits = [new("noon", _ => 1e9, "why") { Ends = "late" }], Parts = [Needs("asker", "somebody died"), Needs("goods", "goods moved")] },
            new("deer", ["done"], [Waits("dead", "somebody died"), Waits("word", "word came")]) { Parts = [Needs("asker", "somebody died")] }], warn => Assert.Fail(warn));
        for (int i = 0; i < 1000; i++) quests.Take(i % 10 == 0 ? "flour" : "deer", 0);
        bool daily = false;
        Clock clock = new(new Rules(), [new Due("what quests wait for", () => quests.NextAt, quests.SettleAt), new Every("a second", 1, _ => { if (daily) quests.Tell("goods moved"); }), new LooksAgain("quests", quests.Look)], 0);
        clock.Look();
        Assert.Equal((2000, 1100), (asked, missed));

        (asked, missed) = (0, 0);
        clock.Step(1.0 / 60);
        // Six seconds of play, in which the clock looks six times and nobody has told anything.
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 360; i++) clock.Step(1.0 / 60); }));
        Assert.Equal((0, 0), (asked, missed));
        double nothing = Micros(100_000, () => clock.Step(1.0 / 6000));

        daily = true;
        clock.Step(1);
        Assert.Equal((100, 100), (asked, missed));
        daily = false;
        double told = Micros(2000, () => { quests.Tell("goods moved"); clock.Look(); });
        Assert.Equal(0, Memory.Least(5, () => { quests.Tell("goods moved"); clock.Look(); }));
        output.WriteLine($"A step in which nothing is told: {nothing:0.000} µs. One thing told that a hundred wait for, and the look after it: {told:0.0} µs.");

        static double Micros(int times, Action once)
        {
            for (int i = 0; i < 500; i++) once();
            long began = Stopwatch.GetTimestamp();
            for (int i = 0; i < times; i++) once();
            return Stopwatch.GetElapsedTime(began).TotalMicroseconds / times;
        }
    }

    private sealed class Rules : ITimeRules;
}
