using RustyWorlds.Questing;

namespace RustyWorlds.Tests.Questing;

/// <summary>What can never come, found without playing.</summary>
public sealed class QuestKindTests
{
    private static readonly string[] Told = ["goods moved"];

    private static Wait Waits(string name) => new(name, _ => throw new InvalidOperationException("Nobody plays."));

    private static QuestKind Good => new("flour", ["done", "late"], [Waits("asked") with { Opens = ["brought"], Starts = ["noon"] }, Waits("brought") with { AtFirst = false, Ends = "done", On = ["goods moved"] }])
    {
        Limits = [new("noon", _ => 12, "they bake then") { Ends = "late" }],
    };

    [Fact]
    public void One_in_which_everything_can_come_has_no_fault() => Assert.Empty(QuestKind.Check([Good], Told));

    [Fact]
    public void Each_fault_is_named()
    {
        QuestKind good = Good;
        Wait asked = good.Waits[0], brought = good.Waits[1];
        Limit noon = good.Limits[0];
        Finds(good with { Waits = [asked with { Opens = [] }, brought] }, "never waits for 'brought', because nothing opens it", "can't come to 'done', because nothing leads there");
        Finds(good with { Waits = [asked, brought with { On = ["goods mooved"] }] }, "asks for 'brought' once 'goods mooved' is told, and nobody tells that");
        Finds(good with { Limits = [noon with { Ends = null }] }, "has a limit 'noon' from which nothing follows", "can't come to 'late', because nothing leads there");
        Finds(good with { Waits = [asked with { Starts = [] }, brought] }, "has a limit 'noon' that nothing starts", "can't come to 'late', because nothing leads there");
        Finds(good with { Ends = ["done", "late", "given back"] }, "can't come to 'given back', because nothing leads there");
        Finds(good with { Ends = ["done"] }, "comes to 'late' with 'noon', and that isn't among its ends");
        Finds(good with { Ends = [], Limits = [], Waits = [asked with { Opens = [], Starts = [] }] }, "has no way to an end");
        Finds(good with { Waits = [asked with { Opens = ["brought", "bought"] }, brought] }, "has no wait 'bought' for 'asked' to open");
        Finds(good with { Waits = [asked with { Starts = ["noon", "dusk"] }, brought] }, "has no limit 'dusk' for 'asked' to start");
        Finds(good with { Waits = [asked with { Closes = ["missing"] }, brought] }, "has no wait 'missing' for 'asked' to close");
        Finds(good with { Waits = [asked with { Stops = ["missing"] }, brought] }, "has no limit 'missing' for 'asked' to stop");
        Finds(good with { Waits = [.. good.Waits, Waits("asked")] }, "has 2 steps called 'asked'");
        // Nothing comes after the end, whatever the step that ends it says it opens and starts.
        Finds(good with { Waits = [asked with { Ends = "done" }, brought] }, "is over with 'asked', and nothing that this opens or starts can come",
            "never waits for 'brought', because nothing opens it", "has a limit 'noon' that nothing starts", "can't come to 'late', because nothing leads there");
        // Also when something else leads to the same, or tries to close/stop on an ending step.
        Finds(good with { Waits = [asked, brought with { Starts = ["noon"] }] }, "is over with 'brought', and nothing that this opens or starts can come");
        Finds(good with { Waits = [asked, brought with { Closes = ["asked"] }] }, "is over with 'brought', and nothing that this opens or starts can come");
        Finds(good with { Waits = [asked, brought with { Stops = ["noon"] }] }, "is over with 'brought', and nothing that this opens or starts can come");
        // A limit that closes a wait or stops another limit is doing something (not a no-op).
        QuestKind closesOnly = new("flour", ["done"], [asked with { Opens = ["brought"], Starts = ["noon"] }, brought])
        {
            Limits = [new("noon", _ => 12, "they bake then") { Closes = ["brought"] }],
        };
        Assert.Empty(QuestKind.Check([closesOnly], Told));
        QuestKind stopsOnly = new("flour", ["done", "late"], [asked with { Opens = ["brought"], Starts = ["noon", "dusk"] }, brought])
        {
            Limits = [new("noon", _ => 12, "window closes") { Stops = ["dusk"] }, new("dusk", _ => 18, "too late") { Ends = "late" }],
        };
        Assert.Empty(QuestKind.Check([stopsOnly], Told));
        // Two that only open each other are never reached.
        Finds(good with { Waits = [.. good.Waits, Waits("to") with { AtFirst = false, Opens = ["fro"] }, Waits("fro") with { AtFirst = false, Opens = ["to"] }] },
            "never waits for 'to', because nothing opens it", "never waits for 'fro', because nothing opens it");
        Assert.Equal(["There are two kinds called 'flour'."], QuestKind.Check([good, good], Told));

        static void Finds(QuestKind kind, params string[] faults) => Assert.Equal(faults.Select(fault => $"'flour' {fault}."), QuestKind.Check([kind], Told));
    }
}
