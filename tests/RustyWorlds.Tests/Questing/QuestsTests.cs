using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Questing;

/// <summary>What comes about in a quest and in which order, and that one that breaks takes nobody along.</summary>
public sealed class QuestsTests
{
    private readonly List<string> told = [], warned = [];
    private readonly HashSet<string> so = [];
    private int asked;

    private Quests Of(params QuestKind[] kinds) => new(kinds, warned.Add);

    private Wait Waits(string name, Action<Quest>? then = null) => new(name, _ =>
    {
        asked++;
        return so.Contains(name);
    }, then ?? (quest => told.Add($"{quest.Name}: {name}")));

    private static void Settled(Quests quests, double at = 0)
    {
        for (int i = 0; quests.Look(at); i++) Assert.True(i < 100_000, "It never ends.");
    }

    [Fact]
    public void One_step_opens_the_next_and_the_last_ends_it()
    {
        Quests quests = Of(new QuestKind("flour", ["done"], [Waits("asked") with { Opens = ["brought"] }, Waits("brought") with { AtFirst = false, Ends = "done" }]));
        Quest quest = quests.Take("flour", 5);
        so.Add("brought");
        Settled(quests, 6);
        Assert.Empty(told);
        so.Add("asked");
        quests.Look(7);
        // One at a time: whatever else is due at that moment comes in between.
        Assert.Equal(["flour, 1: asked"], told);
        Assert.Equal(["brought"], quest.Waits);
        Settled(quests, 7);
        Assert.Equal(["flour, 1: asked", "flour, 1: brought"], told);
        Assert.Equal(("done", 7, false, 7), (quest.End, quest.EndedAt, quest.IsOpen, quest.CameAt("asked")));
        Settled(quests, 8);
        Assert.Equal(2, told.Count);
    }

    [Fact]
    public void What_is_told_of_one_thing_asks_nobody_who_waits_for_another()
    {
        Quests quests = Of(new QuestKind("flour", ["done"], [Waits("brought") with { On = ["moved"], Of = quest => $"bin {quest.Name[^1]}", Ends = "done" }, Waits("any") with { On = ["moved"] }]));
        Quest one = quests.Take("flour", 0), two = quests.Take("flour", 0);
        Settled(quests);
        int Asked(string what, string? thing = null)
        {
            asked = 0;
            quests.Tell(what, thing);
            Settled(quests);
            return asked;
        }
        Assert.Equal(4, Asked("moved"));
        Assert.Equal(3, Asked("moved", "bin 1"));
        Assert.Equal(2, Asked("moved", "wagon"));
        Assert.Equal(0, Asked("rained", "bin 1"));
        so.Add("brought");
        Asked("moved", "bin 2");
        Assert.Equal((null, "done"), (one.End, two.End));
    }

    [Fact]
    public void One_that_cannot_say_what_it_is_about_breaks_alone()
    {
        Quests quests = Of(new QuestKind("lost", ["done"], [Waits("brought") with { On = ["moved"], Of = _ => throw new InvalidOperationException("no bin"), Ends = "done" }]),
            new QuestKind("flour", ["done"], [Waits("brought") with { On = ["moved"], Of = _ => "bin", Ends = "done" }]));
        Quest flour = quests.Take("flour", 0), lost = quests.Take("lost", 0), last = quests.Take("flour", 0);
        Settled(quests);
        so.Add("brought");
        quests.Tell("moved", "bin");
        Settled(quests);
        Assert.Equal(("done", null, "done"), (flour.End, lost.End, last.End));
        Assert.Contains("no bin", Assert.Single(warned));
    }

    [Fact]
    public void Whoever_was_taken_first_comes_first_and_in_each_the_waits_come_in_the_order_of_the_kind()
    {
        Quests quests = Of(new QuestKind("a", ["e"], [Waits("first") with { AtFirst = false }, Waits("second") with { Opens = ["first"] }, Waits("third")]), new QuestKind("b", ["e"], [Waits("second")]));
        foreach (string kind in (string[])["b", "a", "b"]) quests.Take(kind, 0);
        so.UnionWith(["first", "second", "third"]);
        Settled(quests);
        // The one that was opened last is the first in its kind.
        Assert.Equal(["b, 1: second", "a, 2: second", "a, 2: first", "a, 2: third", "b, 3: second"], told);
    }

    [Fact]
    public void A_limit_comes_at_its_own_moment_and_what_is_waited_for_no_longer_counts()
    {
        Quests quests = Of(new QuestKind("flour", ["done", "late"], [Waits("asked") with { Starts = ["noon"] }, Waits("brought") with { Ends = "done" }])
        {
            Limits = [new("noon", quest => quest.Began + 12, "they bake then") { Ends = "late", Then = quest => told.Add($"late at {quest.EndedAt}") }],
        });
        Quest quest = quests.Take("flour", 3);
        Assert.Null(quests.NextAt);
        so.Add("asked");
        Settled(quests, 4);
        Assert.Equal((15d, 15d), (quests.NextAt, quest.Until("noon")));
        quests.SettleAt(14);
        Assert.True(quest.IsOpen);
        so.Add("brought");
        quests.SettleAt(15);
        Settled(quests, 15);
        Assert.Equal(("late", "late at 15"), (quest.End, told[^1]));
        Assert.Null(quests.NextAt);
    }

    [Fact]
    public void Nobody_is_asked_again_until_they_are_told_and_then_only_whoever_goes_by_that()
    {
        Quests quests = Of(new QuestKind("a", ["e"], [Waits("goods") with { On = ["goods moved"] }]), new QuestKind("b", ["e"], [Waits("word") with { On = ["word came", "goods moved"] }]), new QuestKind("c", ["e"], [Waits("light")]));
        quests.Take("a", 0);
        quests.Take("b", 0);
        // What is newly waited for may be so already.
        Assert.Equal(2, Asks());
        Assert.Equal(0, Asks());
        quests.Tell("word came");
        Assert.Equal(1, Asks());
        quests.Tell("goods moved");
        Assert.Equal(2, Asks());
        quests.Tell("rain");
        Assert.Equal(0, Asks());
        // What nobody tells is asked at every look, and the others aren't for that.
        quests.Take("c", 0);
        Assert.Equal((1, 1), (Asks(), Asks()));

        int Asks()
        {
            asked = 0;
            Settled(quests);
            return asked;
        }
    }

    /// <summary>What becomes of the quest is written down first and whole, and only then does the game do its part.</summary>
    [Fact]
    public void A_step_that_breaks_is_written_down_whole_and_only_that_quest_stands_still()
    {
        Quests quests = Of(new QuestKind("bad", ["e"], [Waits("comes", _ => throw new InvalidOperationException("no such chest")) with { Opens = ["next"], Starts = ["noon"] }, Waits("next") with { AtFirst = false }]) { Limits = [new("noon", _ => 9, "why") { Ends = "e" }] },
            new QuestKind("end", ["e"], [Waits("comes", _ => throw new InvalidOperationException("nobody there")) with { Ends = "e" }]), new QuestKind("good", ["e"], [Waits("comes")]));
        foreach (string kind in (string[])["bad", "end", "good"]) quests.Take(kind, 0);
        so.UnionWith(["comes", "next"]);
        Settled(quests);
        Quest bad = quests.All[0], end = quests.All[1];
        Assert.Equal(["good, 3: comes"], told);
        Assert.Equal((true, 9d, false), (bad.Has("comes"), bad.Until("noon"), bad.IsOpen));
        Assert.Equal(["next"], bad.Waits);
        Assert.Equal("e", end.End);
        Assert.Equal(["The quest 'bad, 1' has broken and stands still: 'comes' couldn't be done: no such chest", "The quest 'end, 2' has broken and stands still: 'comes' couldn't be done: nobody there"], warned);
        // Its limit doesn't come any more.
        Assert.Null(quests.NextAt);
        Assert.Equal("'bad, 1' has broken: 'comes' couldn't be done: no such chest", quests.Make("bad, 1", "next", 1));
    }

    [Fact]
    public void Nothing_is_written_down_of_a_step_whose_limit_cant_be_told_and_a_wait_that_cant_be_asked_breaks_only_its_own()
    {
        Quests quests = Of(new QuestKind("when", ["e"], [Waits("comes") with { Starts = ["noon"], Ends = "e" }]) { Limits = [new("noon", _ => double.NaN, "why")] },
            new QuestKind("is it", ["e"], [new("comes", _ => throw new InvalidOperationException("whose door?"))]), new QuestKind("good", ["e"], [Waits("comes")]));
        foreach (string kind in (string[])["when", "is it", "good"]) quests.Take(kind, 0);
        so.Add("comes");
        Settled(quests);
        Assert.Equal((false, null), (quests.All[0].Has("comes"), quests.All[0].End));
        Assert.Equal(["good, 3: comes"], told);
        Assert.Equal(["The quest 'when, 1' has broken and stands still: 'comes' couldn't be done: 'noon' can't be until NaN.", "The quest 'is it, 2' has broken and stands still: whether 'comes' is so couldn't be told: whose door?"], warned);
    }

    /// <summary>Two waits that open each other, a limit that is always due again, and two kinds that take one another, on a real clock.</summary>
    [Theory]
    [InlineData("to and fro")]
    [InlineData("again")]
    [InlineData("long past")]
    [InlineData("takes")]
    public void A_round_that_never_ends_stops_that_quest_alone(string kind)
    {
        Quests quests = null!;
        quests = Of(new QuestKind("to and fro", ["e"], [Waits("to", _ => { }) with { Opens = ["fro"] }, Waits("fro", _ => { }) with { AtFirst = false, Opens = ["to"] }]),
            new QuestKind("again", ["e"], [Waits("to", _ => { }) with { Starts = ["now"] }]) { Limits = [new("now", _ => 2, "why") { Starts = ["now"] }] },
            new QuestKind("long past", ["e"], [Waits("to", _ => { }) with { Starts = ["one"] }]) { Limits = [new("one", _ => 1, "why") { Starts = ["other"] }, new("other", _ => 0, "why") { Starts = ["one"] }] },
            new QuestKind("takes", ["e"], [Waits("to", _ => quests.Take("takes", 2)) with { Ends = "e" }]),
            new QuestKind("good", ["e"], [Waits("good")]));
        Clock clock = new(new Rules(), [new Due("quests", () => quests.NextAt, quests.SettleAt), new LooksAgain("quests", quests.Look)], 0);
        clock.Step(2);
        quests.Take(kind, 2);
        quests.Take("good", 2);
        so.UnionWith(["to", "fro", "good"]);
        clock.Look();
        string warning = Assert.Single(warned);
        Assert.Contains("goes round for ever", warning);
        Assert.StartsWith($"The quest '{kind}, ", warning);
        Assert.Equal(["good, 2: good"], told);
        Assert.Single(quests.All, quest => quest.Fault is not null);
        clock.Step(5);
        Assert.Equal(7, clock.Now);
        Assert.Single(warned);
    }

    /// <summary>Not in the past, where nothing can come any more.</summary>
    [Fact]
    public void A_limit_that_is_past_already_when_it_begins_comes_at_that_moment()
    {
        Quests quests = Of(new QuestKind("flour", ["late"], [Waits("asked") with { Starts = ["noon"] }]) { Limits = [new("noon", _ => 12, "they bake then") { Ends = "late" }] });
        Quest quest = quests.Take("flour", 0);
        so.Add("asked");
        Settled(quests, 15);
        Assert.Equal(15, quests.NextAt);
        quests.SettleAt(15);
        Assert.Equal(("late", 15d), (quest.End, quest.EndedAt));
    }

    [Fact]
    public void A_save_has_all_of_it_and_loading_tells_nobody_anything()
    {
        QuestKind kind = new("flour", ["done", "late"], [Waits("asked") with { Opens = ["brought"], Starts = ["noon"] }, Waits("brought") with { AtFirst = false, Ends = "done", On = ["goods moved"] }]) { Limits = [new("noon", _ => 12, "they bake then") { Ends = "late" }] };
        Quests before = Of(kind, new QuestKind("bad", ["e"], [Waits("asked", _ => throw new InvalidOperationException("broken"))]));
        foreach (string which in (string[])["flour", "bad", "flour"]) before.Take(which, 1);
        so.Add("asked");
        Settled(before, 2);
        before.Make("flour, 1", "brought", 3);
        before.Tell("goods moved");
        QuestsState saved = before.Read();
        told.Clear();
        warned.Clear();

        Quests after = Of(kind);
        after.Restore(saved);
        Assert.Empty(told);
        Assert.Equal(["The quest 'bad, 2' is left out: there is no kind 'bad'."], warned);
        Assert.Equal(["flour, 1", "flour, 3"], after.All.Select(quest => quest.Name));
        Assert.Equal(("done", 3, 12d), (after.All[0].End, after.All[0].EndedAt, after.NextAt));
        // What had been told and not asked yet is asked now.
        asked = 0;
        Settled(after, 4);
        Assert.Equal(1, asked);
        // Nothing gets a name that has been used, and what couldn't be read is still in the save.
        Assert.Equal("flour, 4", after.Take("flour", 5).Name);
        Quests again = Of(kind, new QuestKind("bad", ["e"], [Waits("asked")]));
        again.Restore(after.Read());
        Assert.Contains("broken", again.Of("bad, 2")!.Fault);
        Assert.False(again.Of("bad, 2")!.IsOpen);
    }

    [Fact]
    public void One_whose_kind_has_changed_is_left_out_and_kept()
    {
        Quests before = Of(new QuestKind("flour", ["e"], [Waits("asked")]));
        before.Take("flour", 0);
        Quests after = Of(new QuestKind("flour", ["e"], [Waits("begged")]));
        after.Restore(before.Read());
        Assert.Equal(["The quest 'flour, 1' is left out: 'flour' has no wait 'asked'."], warned);
        Assert.Empty(after.All);
        Assert.Single(after.Read().Quests);
    }

    [Fact]
    public void A_developer_sees_what_it_waits_for_and_has_each_come_about()
    {
        List<string> brought = [];
        Quests quests = Of(new QuestKind("flour", ["done", "late"],
        [
            Waits("asked") with { Opens = ["brought"], Starts = ["noon"], Needs = "a good night" },
            Waits("brought") with { AtFirst = false, Ends = "done", Needs = "two sacks", On = ["goods moved"], Brings = _ => so.Contains("a door is shut") ? "The door is shut." : Brought() },
        ]) { Limits = [new("noon", _ => 12, "they bake then") { Ends = "late" }] });
        quests.Take("flour", 1);
        quests.Take("flour", 1);
        Assert.Equal(["flour, 1: under way, taken t1", "  waits for 'asked' since t1: a good night", "    asked at every look"], Quests.Why(quests.All[0], at => $"t{at}"));
        Assert.Equal("'flour, 1' doesn't wait for 'brought' now, but for: asked.", quests.Make("flour, 1", "brought", 2));
        Assert.Null(quests.Make("flour, 1", "asked", 2));
        Assert.Equal(["flour, 1: under way, taken t1", "  waits for 'brought' since t2: two sacks", "    asked when told of: goods moved, and so at the next look", "  'noon' comes t12, and runs since t2: they bake then", "  'asked' came about t2"], Quests.Why(quests.All[0], at => $"t{at}"));
        so.Add("a door is shut");
        Assert.Equal("The door is shut.", quests.Make("flour, 1", "brought", 3));
        Assert.True(quests.All[0].IsOpen);
        so.Clear();
        Assert.Null(quests.Make("flour, 1", "brought", 3));
        Assert.Equal(["sacks"], brought);
        Assert.Equal("'flour, 1' is over: done.", quests.Make("flour, 1", "noon", 4));
        Assert.Equal("There is no quest called 'bread'.", quests.Make("bread", "noon", 4));
        quests.Make("flour, 2", "asked", 5);
        Assert.Null(quests.Make("flour, 2", "noon", 6));
        Assert.Equal(["flour, 2: over since t6: late, taken t1", "  'asked' came about t5", "  'noon' came about t6"], Quests.Why(quests.All[1], at => $"t{at}"));

        string? Brought()
        {
            brought.Add("sacks");
            return null;
        }
    }

    [Fact]
    public void A_save_from_inside_of_a_step_is_refused()
    {
        Quests quests = null!;
        quests = Of(new QuestKind("flour", ["e"], [Waits("asked", _ => quests.Read())]));
        quests.Take("flour", 0);
        so.Add("asked");
        Settled(quests);
        Assert.Contains("Save when it is done", quests.All[0].Fault);
        Assert.Single(quests.Read().Quests);
    }

    private sealed class Rules : ITimeRules;
}
