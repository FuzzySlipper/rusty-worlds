using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Questing;

/// <summary>Whom and what a quest needs: how they are found, what comes of it when one is lost, and that everything is given back once.</summary>
public sealed class QuestPartsTests
{
    private readonly List<string> told = [], warned = [];
    private readonly HashSet<string> so = [], lost = [], blocked = [];

    private Quests Of(params QuestKind[] kinds) => new(kinds, warned.Add, new Rules());

    private Wait Waits(string name) => new(name, _ => so.Contains(name), quest => told.Add($"{quest.Name}: {name}"));

    private QuestPart Needs(string name, params string[] fits) => new(name, _ => fits.Where(one => !lost.Contains(one)), (quest, what) =>
    {
        if (blocked.Contains(what)) return $"{what} can't be reached.";
        told.Add($"{quest.Name}: back {what}");
        return null;
    })
    {
        Then = (quest, what) => told.Add($"{quest.Name}: has {what}"), IsLost = (_, what) => lost.Contains(what),
    };

    private QuestLoss Then(string name) => new(name, null, quest => told.Add($"{quest.Name}: {name}"));

    private static void Settled(Quests quests, double at = 0)
    {
        for (int i = 0; quests.Look(at); i++) Assert.True(i < 100_000, "It never ends.");
    }

    private List<string> Told()
    {
        List<string> all = [.. told];
        told.Clear();
        return all;
    }

    [Fact]
    public void What_it_needs_is_found_in_order_and_the_quest_isnt_begun_without_it()
    {
        Quests quests = Of(new QuestKind("letter", ["given", "came to nothing"], [Waits("given") with { Ends = "given" }])
        {
            Parts = [Needs("sister", "weaver"), Needs("house", "mill", "barn") with { Fits = quest => [$"{quest["sister"]}'s house"] }, Needs("cart", "cart") with { MayLack = true }],
        });
        lost.UnionWith(["cart", "weaver"]);
        Assert.Null(quests.TryTake("letter", 0, out string? lacks));
        Assert.Equal("sister", lacks);
        Assert.Contains("nothing for 'sister'", Assert.Throws<InvalidOperationException>(() => quests.Take("letter", 0)).Message);
        Assert.Empty(quests.All);
        Assert.Empty(told);
        lost.Remove("weaver");
        Quest quest = quests.TryTake("letter", 3, out lacks)!;
        Assert.Null(lacks);
        // The name wasn't used up by the ones that never began.
        Assert.Equal(["letter, 1: has weaver", "letter, 1: has weaver's house"], Told());
        Assert.Equal(("weaver", "weaver's house", null), (quest["sister"], quest["house"], quest["cart"]));
        Assert.Equal((true, false), (quest.Holds("sister"), quest.Holds("cart")));
        Assert.Throws<ArgumentException>(() => quest["brother"]);
        // Going without somebody from the start isn't a loss.
        Settled(quests, 4);
        Assert.True(quest.IsOpen);
    }

    [Fact]
    public void What_one_has_for_itself_no_other_gets_and_whoever_is_only_talked_to_belongs_to_all()
    {
        Quests quests = Of(new QuestKind("wait", ["done", "came to nothing"], [Waits("done") with { Ends = "done" }]) { Parts = [Needs("steward", "ann") with { Shared = true }, Needs("waits", "ann", "bob")] });
        Quest first = quests.Take("wait", 0), second = quests.Take("wait", 0);
        Assert.Equal(("ann", "ann", "ann", "bob"), (first["steward"], first["waits"], second["steward"], second["waits"]));
        Assert.Equal((first, second, null), (quests.NeededBy("ann"), quests.NeededBy("bob"), quests.NeededBy("cid")));
        Assert.Null(quests.TryTake("wait", 0, out string? lacks));
        Assert.Equal("waits", lacks);
        // As long as she can't be given back she is still the first one's.
        blocked.Add("ann");
        so.Add("done");
        quests.Look(1);
        Assert.Equal("done", first.End);
        Assert.Equal(first, quests.NeededBy("ann"));
        blocked.Clear();
        so.Clear();
        Settled(quests, 2);
        Assert.Null(quests.NeededBy("ann"));
        Assert.Equal("ann", quests.Take("wait", 3)["waits"]);
    }

    [Fact]
    public void Another_takes_the_place_of_whoever_is_lost_and_then_nobody_is_left()
    {
        Quests quests = Of(new QuestKind("report", ["given", "came to nothing"], [Waits("given") with { Ends = "given" }])
        {
            Parts = [Needs("factor", "ann") with { Losses = [Then("the deputy takes it") with { Another = _ => ((string[])["ann", "bob", "cid"]).Where(one => !lost.Contains(one)) }] }],
        });
        Quest quest = quests.Take("report", 0);
        Told();
        lost.Add("ann");
        Settled(quests, 1);
        // She is given back before he is asked, and the step comes after both.
        Assert.Equal(["report, 1: back ann", "report, 1: has bob", "report, 1: the deputy takes it"], Told());
        lost.Add("bob");
        Settled(quests, 2);
        Assert.Equal("cid", quest["factor"]);
        Told();
        lost.Add("cid");
        Settled(quests, 3);
        Assert.Equal(["report, 1: back cid"], Told());
        Assert.Equal(("came to nothing", 3d, true), (quest.End, quest.EndedAt, quest.Has("factor: lost")));
        Assert.Equal([("ann", 1), ("bob", 2), ("cid", 3)], quest.Parts.Select(one => (one.What!, one.GivenBack!.Value)));
        // Who it was last can still be read.
        Assert.Equal("cid", quest["factor"]);
    }

    /// <summary>Nobody takes a place in a quest that is over with the same step, whether it says so for a loss or for whatever else it holds.</summary>
    [Fact]
    public void Nobody_is_held_by_a_quest_that_is_over_with_that_step()
    {
        QuestKind kind = new("report", ["given", "too late"], [Waits("given") with { Ends = "given" }])
        {
            Parts = [Needs("factor", "ann") with { Losses = [Then("too late") with { Another = _ => ["bob"], Holds = ["cart"], Ends = "too late" }] }, Needs("cart", "cart") with { AtFirst = false }],
        };
        Quests quests = Of(kind);
        Quest quest = quests.Take("report", 0);
        Told();
        lost.Add("ann");
        Settled(quests, 1);
        Assert.Equal(["report, 1: back ann", "report, 1: too late"], Told());
        Assert.Equal(("too late", false, false), (quest.End, quest.Holds("factor"), quest.Holds("cart")));
        Assert.Equal((null, null), (quests.NeededBy("bob"), quests.NeededBy("cart")));
        // After loading it is the same.
        Quests after = Of(kind);
        after.Restore(quests.Read());
        Settled(after, 2);
        Assert.Empty(Told());
        Assert.Contains("'report' is over with 'too late', and nobody takes the place of what is lost then.", QuestKind.Check([kind], []));
    }

    /// <summary>What a quest has let go of can be somebody else's when it needs it again, even if it can't be lost otherwise.</summary>
    [Fact]
    public void What_is_needed_again_and_isnt_free_any_more_is_a_loss()
    {
        QuestPart cart = Needs("cart", "cart") with { IsLost = null, Losses = [Then("on foot") with { Ends = "walked" }] };
        QuestKind Kind(QuestPart part, params string[] ends) => new("trip", ends, [Waits("there") with { Lets = ["cart"], Opens = ["home"] }, Waits("home") with { AtFirst = false, Holds = ["cart"], Opens = ["back"] }, Waits("back") with { AtFirst = false, Ends = "back" }]) { Parts = [part] };
        QuestKind trip = Kind(cart, "back", "walked"), other = new("market", ["sold"], [Waits("sold") with { Ends = "sold" }]) { Parts = [Needs("cart", "cart") with { IsLost = null }] };
        Assert.Empty(QuestKind.Check([trip, other], []));
        Assert.Equal(["'trip' comes to 'came to nothing' when 'cart' is lost, and that isn't among its ends."], QuestKind.Check([Kind(cart with { Losses = [] }, "back")], []));
        // As long as it is never let go of, or may be lacking, it can't be lost.
        Assert.Contains("'trip' says what comes of it when 'cart' is lost, and that can't be.", QuestKind.Check([Kind(cart with { MayLack = true }, "back", "walked")], []));

        Quests quests = Of(trip, other);
        Quest quest = quests.Take("trip", 0);
        so.Add("there");
        Settled(quests, 1);
        Quest has = quests.Take("market", 1);
        so.Add("home");
        Settled(quests, 2);
        Assert.Equal(("walked", has), (quest.End, quests.NeededBy("cart")));
    }

    [Fact]
    public void It_goes_another_way_by_the_first_that_holds()
    {
        QuestKind kind = new("letter", ["given", "brought back", "burnt"], [Waits("given") with { Ends = "given" }, Waits("brought back") with { AtFirst = false, Ends = "brought back" }])
        {
            Parts =
            [
                Needs("sister", "weaver") with { Losses = [new("nobody knows", _ => so.Contains("secret"), quest => told.Add("secret")), Then("take it back") with { Opens = ["brought back"] }] },
                Needs("letter", "letter") with { Losses = [Then("it is no more") with { Ends = "burnt" }] },
            ],
        };
        Quests quests = Of(kind);
        Quest quest = quests.Take("letter", 0);
        Told();
        lost.Add("weaver");
        Settled(quests, 1);
        Assert.Equal(["letter, 1: back weaver", "letter, 1: take it back"], Told());
        Assert.Equal((false, true, "weaver"), (quest.Holds("sister"), quest.Holds("letter"), quest["sister"]));
        Assert.Equal(["given", "brought back"], quest.Waits);
        // She can't be lost a second time, and the letter still can.
        Settled(quests, 2);
        Assert.Empty(told);
        lost.Add("letter");
        so.Add("brought back");
        Settled(quests, 3);
        // What is lost is asked before what is waited for, so that a wait can count on everybody.
        Assert.Equal(["letter, 1: back letter", "letter, 1: it is no more"], Told());
        Assert.Equal("burnt", quest.End);

        so.Add("secret");
        lost.Clear();
        Quest other = quests.Take("letter", 4);
        so.Remove("brought back");
        lost.Add("weaver");
        Settled(quests, 5);
        Assert.Equal((true, true, false), (other.IsOpen, other.Has("nobody knows"), other.Has("take it back")));
    }

    [Fact]
    public void A_step_can_need_somebody_from_then_on_and_let_go_of_others()
    {
        Quests quests = Of(new QuestKind("escort", ["there", "came to nothing"],
        [
            Waits("she joins") with { Holds = ["merchant", "shop"], Opens = ["she is there"] },
            Waits("she is there") with { AtFirst = false, Lets = ["merchant"], Opens = ["paid"] },
            Waits("paid") with { AtFirst = false, Ends = "there" },
        ]) { Parts = [Needs("cave", "cave"), Needs("merchant", "mara", "nils") with { AtFirst = false }, Needs("shop", "shop") with { AtFirst = false, Shared = true }] });
        Quest quest = quests.Take("escort", 0), other = quests.TryTake("escort", 0, out _)!;
        Assert.Null(other);
        Assert.Equal((null, false), (quest["merchant"], quest.Holds("merchant")));
        so.Add("she joins");
        Settled(quests, 1);
        Assert.Equal(["escort, 1: has cave", "escort, 1: has mara", "escort, 1: has shop", "escort, 1: she joins"], Told());
        so.Add("she is there");
        Settled(quests, 2);
        Assert.Equal(["escort, 1: back mara", "escort, 1: she is there"], Told());
        // What becomes of her now is no matter of the quest's.
        lost.Add("mara");
        Settled(quests, 3);
        Assert.True(quest.IsOpen);
        so.Add("paid");
        Settled(quests, 4);
        Assert.Equal(["escort, 1: back cave", "escort, 1: back shop", "escort, 1: paid"], Told());
    }

    [Fact]
    public void If_nobody_is_there_once_a_step_needs_them_that_is_a_loss()
    {
        QuestPart carter = Needs("carter", "carter") with { AtFirst = false, IsLost = null, Losses = [Then("the smith goes") with { Another = _ => ["smith"] }] };
        Quests quests = Of(new QuestKind("sent", ["there", "came to nothing"], [Waits("goes") with { Holds = ["carter"] }]) { Parts = [carter] },
            new QuestKind("alone", ["there", "came to nothing"], [Waits("goes") with { Holds = ["carter"] }]) { Parts = [carter with { Losses = [] }] },
            new QuestKind("without", ["there"], [Waits("goes") with { Holds = ["carter"] }]) { Parts = [carter with { Losses = [], MayLack = true }] });
        lost.Add("carter");
        foreach (string kind in (string[])["sent", "alone", "without"]) quests.Take(kind, 0);
        so.Add("goes");
        Settled(quests, 1);
        Assert.Equal((true, "smith"), (quests.All[0].IsOpen, quests.All[0]["carter"]));
        Assert.Equal("came to nothing", quests.All[1].End);
        Assert.True(quests.All[2].IsOpen);
        Assert.Equal(["sent, 1: goes", "sent, 1: has smith", "sent, 1: the smith goes", "alone, 2: goes", "without, 3: goes"], Told());
    }

    [Fact]
    public void What_cant_be_given_back_just_now_is_kept_as_still_to_do_also_over_a_save()
    {
        QuestKind kind = new("wait", ["done"], [Waits("done") with { Ends = "done" }]) { Parts = [Needs("one", "ann"), Needs("other", "bob"), Needs("third", "cid")] };
        Quests quests = Of(kind);
        Quest quest = quests.Take("wait", 0);
        Told();
        blocked.Add("bob");
        so.Add("done");
        Settled(quests, 1);
        Assert.Equal(["wait, 1: back ann", "wait, 1: back cid", "wait, 1: done"], Told());
        Assert.Equal(("done", "bob can't be reached."), (quest.End, quest.Parts.ElementAt(1).StillToDo));
        Assert.Contains("  had 'bob' for 'other' since t0, still to be given back: bob can't be reached.", Quests.Why(quest, at => $"t{at}"));
        Quests after = Of(kind);
        after.Restore(quests.Read());
        Settled(after, 5);
        Assert.Empty(told);
        Assert.NotNull(after.NeededBy("bob"));
        blocked.Clear();
        Settled(after, 6);
        Settled(after, 7);
        Assert.Equal(["wait, 1: back bob"], Told());
        Assert.Equal((6d, null), (after.All[0].Parts.ElementAt(1).GivenBack, after.All[0].Parts.ElementAt(1).StillToDo));
    }

    [Fact]
    public void One_that_breaks_gives_everything_back_and_what_breaks_there_is_told_and_not_tried_again()
    {
        QuestPart breaks = new("bad", _ => ["door"], (_, _) => throw new InvalidOperationException("no hinge"));
        Quests quests = Of(new QuestKind("step", ["e"], [new("comes", _ => true, _ => throw new InvalidOperationException("no chest"))]) { Parts = [Needs("one", "ann"), breaks, Needs("other", "bob")] },
            new QuestKind("holding", ["e"], [Waits("comes")]) { Parts = [Needs("one", "cid"), Needs("other", "dan") with { Then = (_, _) => throw new InvalidOperationException("not here") }] },
            new QuestKind("asking", ["e"], [Waits("comes")]) { Parts = [Needs("one", "eve") with { IsLost = (_, _) => throw new InvalidOperationException("who?") }] });
        quests.Take("step", 0);
        quests.Take("holding", 0);
        quests.Take("asking", 0);
        Told();
        Settled(quests, 1);
        Settled(quests, 2);
        Assert.Equal(["step, 1: back ann", "step, 1: back bob", "asking, 3: back eve"], Told());
        Assert.All(quests.All, quest => Assert.All(quest.Parts, one => Assert.NotNull(one.GivenBack)));
        Assert.Equal(["The quest 'holding, 2' has broken and stands still: what it needs couldn't be held: not here", "The quest 'step, 1' has broken and stands still: 'comes' couldn't be done: no chest",
            "The quest 'step, 1' couldn't give back 'door': no hinge", "The quest 'asking, 3' has broken and stands still: whether 'one' is lost, and what comes of that, couldn't be told: who?"], warned);
    }

    [Fact]
    public void Whoever_takes_up_the_asking_knows_what_was_agreed_on()
    {
        Quests quests = Of(new QuestKind("letter", ["given", "came to nothing"], [Waits("asks") with { Offers = _ => "smith" }, Waits("given") with { Ends = "given" }])
        {
            Parts = [Needs("asker", "smith") with { Losses = [Then("his wife asks now") with { Another = _ => ["wife"], TakenUpBy = quest => quest["asker"]! }] }],
        });
        Quest quest = quests.Take("letter", 0);
        so.Add("asks");
        Settled(quests, 1);
        Assert.Null(quests.Answers(quest, QuestAnswer.Yes, 2));
        lost.Add("smith");
        Settled(quests, 3);
        Assert.Equal(("wife", 1d, QuestAnswer.Yes, 2d), (quest.Asker, quest.AskedAt, quest.Answer, quest.AnsweredAt));
        Assert.True(quest.IsKnown);
    }

    [Fact]
    public void What_is_lost_can_be_had_anew_and_nothing_stays_of_a_step_that_breaks_before_it()
    {
        int written = 1;
        QuestPart letter = Needs("letter") with { Fits = _ => [$"letter {written}"], Losses = [new("he writes another", _ => written < 3, _ => told.Add("written")) { Holds = ["letter"] }] };
        Quests quests = Of(new QuestKind("letter", ["came to nothing"], [Waits("never")]) { Parts = [letter] },
            new QuestKind("bad", ["came to nothing"], [Waits("never")]) { Parts = [Needs("one", "ann") with { Losses = [new("worse") { Another = _ => ["bob"], Starts = ["noon"] }] }], Limits = [new("noon", _ => double.NaN, "why")] });
        Quest quest = quests.Take("letter", 0), bad = quests.Take("bad", 0);
        Told();
        lost.Add("letter 1");
        written = 2;
        Settled(quests, 1);
        Assert.Equal(["letter, 1: back letter 1", "letter, 1: has letter 2", "written"], Told());
        lost.Add("ann");
        Settled(quests, 2);
        Assert.Equal(["bad, 2: back ann"], Told());
        Assert.Equal(("ann", false), (bad["one"], bad.Has("worse")));
        Assert.Contains("'noon' can't be until NaN", Assert.Single(warned));
        lost.Add("letter 2");
        written = 3;
        Settled(quests, 3);
        Assert.Equal("came to nothing", quest.End);
    }

    [Fact]
    public void Only_what_is_told_of_the_very_one_has_it_asked_again()
    {
        int asked = 0;
        QuestPart Watches(string name, string what) => new(name, _ => [what], null) { On = ["died"], IsLost = (_, _) => { asked++; return false; } };
        Quests quests = Of(new QuestKind("a", ["done", "came to nothing"], [new Wait("done", _ => false) { On = ["moved"] }]) { Parts = [Watches("one", "ann"), Watches("other", "bob")] });
        quests.Take("a", 0);
        Assert.Equal((2, 0, 1, 2, 0), (Asks(null, null), Asks(null, null), Asks("died", "bob"), Asks("died", null), Asks("moved", null)));

        int Asks(string? what, string? thing)
        {
            asked = 0;
            if (what is not null) quests.Tell(what, thing);
            Settled(quests);
            return asked;
        }
    }

    [Fact]
    public void The_game_says_how_one_goes_on_whose_kind_has_changed()
    {
        QuestKind old = new("letter", ["given", "came to nothing"], [Waits("asked"), Waits("given") with { Ends = "given" }]) { Parts = [Needs("sister", "weaver"), Needs("horse", "horse")] };
        Quests before = Of(old);
        before.Take("letter", 0);
        QuestKind now = new("letter", ["given", "called off", "came to nothing"], [Waits("given") with { Ends = "given" }]) { Parts = [Needs("sister", "weaver"), Needs("house", "mill")] };
        Told();

        // Nobody says anything.
        Quests left = new([now], warned.Add);
        left.Restore(before.Read());
        Assert.Equal("The quest 'letter, 1' is left out: 'letter' has no wait 'asked'.", Assert.Single(warned));
        warned.Clear();

        // It is over at no cost, and what the new kind still knows is given back.
        List<string> why = [];
        Quests over = new([now], warned.Add, new Rules { Mends = (saved, says) => { why.Add(says); return saved with { End = "called off", EndedAt = 7, Waits = [], Parts = [.. saved.Parts.Where(one => one.Part != "horse")] }; } });
        over.Restore(before.Read());
        Assert.Empty(told);
        Settled(over, 8);
        Assert.Equal(["letter, 1: back weaver"], Told());
        Assert.Equal(("called off", "letter, 1"), (over.All[0].End, over.All[0].Name));
        Assert.Equal(["'letter' has no wait 'asked'."], why);

        // It goes on, and has what it was never given.
        Quests on = new([now], warned.Add, new Rules { Mends = (saved, _) => saved with { Waits = [new("given", 0, true)], Parts = [saved.Parts[0], new("house", "mill", 7)] } });
        on.Restore(before.Read());
        Assert.Equal(["given"], on.All[0].Waits);
        Assert.Equal("mill", on.All[0]["house"]);
        Assert.Empty(warned);

        // Something that doesn't fit either is left out as it was.
        Quests never = new([now], warned.Add, new Rules { Mends = (saved, _) => saved with { Waits = [] } });
        never.Restore(before.Read());
        Assert.Equal("The quest 'letter, 1' is left out: 'letter' has no part 'horse'.", Assert.Single(warned));
        Assert.Equal("asked", never.Read().Quests[0].Waits[0].Name);
        Assert.Equal("'letter' needs 'house', and the quest has never had it.", Missing());

        string Missing()
        {
            warned.Clear();
            new Quests([now], warned.Add, new Rules { Mends = (saved, _) => saved with { Waits = [], Parts = [saved.Parts[0]] } }).Restore(before.Read());
            return Assert.Single(warned)["The quest 'letter, 1' is left out: ".Length..];
        }
    }

    [Fact]
    public void A_developer_sees_who_is_held_and_has_them_lost()
    {
        Quests quests = Of(new QuestKind("letter", ["given", "came to nothing"], [Waits("given") with { Ends = "given" }])
        {
            Parts = [Needs("sister", "weaver") with { Loses = (_, what) => what == "weaver" && lost.Add(what) ? null : "She can't be." }, Needs("well", "well") with { Shared = true, IsLost = null }],
        });
        Quest quest = quests.Take("letter", 1);
        Assert.Equal(["  has 'weaver' for 'sister' since t1", "  has 'well' for 'well' since t1, and others may too"], Quests.Why(quest, at => $"t{at}").Skip(3));
        Assert.Equal("Nothing says how 'well' could be lost.", quests.Make("letter, 1", "well", 2));
        Assert.Equal("'letter, 1' doesn't wait for 'brother' now, but for: given. It can lose: sister.", quests.Make("letter, 1", "brother", 2));
        Assert.Null(quests.Make("letter, 1", "sister", 2));
        Settled(quests, 2);
        Assert.Equal("came to nothing", quest.End);
        Assert.Contains("  had 'weaver' for 'sister' since t1, given back t2", Quests.Why(quest, at => $"t{at}"));
    }

    [Fact]
    public void What_can_never_be_is_found_without_playing()
    {
        QuestPart plain = new("sister", _ => [], null) { IsLost = (_, _) => false };
        Assert.Empty(Faults(plain));
        Assert.Empty(Faults(plain with { Losses = [new("to nothing") { Ends = "given" }] }, "given"));
        Assert.Equal(["'letter' comes to 'came to nothing' when 'sister' is lost, and that isn't among its ends."], Faults(plain, "given"));
        Assert.Equal(["'letter' comes to 'came to nothing' when 'sister' is lost, and that isn't among its ends."], Faults(plain with { Losses = [new("another") { Another = _ => [] }] }, "given"));
        Assert.Equal(["'letter' says what comes of it when 'sister' is lost, and that can't be.", "'letter' can't come to 'came to nothing', because nothing leads there."], Faults(plain with { IsLost = null, Losses = [new("never")] }));
        Assert.Equal(["'letter' never comes to 'second', because 'first' holds before it."], Faults(plain with { Losses = [new("first"), new("second")] }, "given"));
        Assert.Equal(["'letter' never needs 'sister', because nothing holds it."], Faults(plain with { AtFirst = false }, "given", "came to nothing").Take(1));
        Assert.Equal(["'letter' asks whether 'sister' is lost once 'rain' is told, and nobody tells that."], Faults(plain with { On = ["rain", "died"] }));
        Assert.Equal(["'letter' has 2 steps called 'given'."], Faults(plain with { Losses = [new("given")] }, "given"));
        Assert.Equal(["'letter' has no part 'brother' for 'gone' to hold or to let go."], Faults(plain with { Losses = [new("gone") { Lets = ["brother"] }] }, "given"));
        Assert.Equal(["'letter' has somebody ask anew and somebody else take it up, both with 'gone'."], Faults(plain with { Losses = [new("gone") { Offers = _ => "", TakenUpBy = _ => "" }] }, "given"));

        static IReadOnlyList<string> Faults(QuestPart part, params string[] ends) =>
            QuestKind.Check([new("letter", ends.Length > 0 ? ends : ["given", "came to nothing"], [new("given", _ => false) { Ends = "given" }]) { Parts = [part] }], ["died"]);
    }

    /// <summary>
    /// Forty days with a letter now and then, in which people, houses and letters are lost at any moment. In one go, by the hour and cut at random with
    /// saves on the way it is the same story, and whatever was held was given back exactly once.
    /// </summary>
    [Fact]
    public void However_it_is_cut_the_same_is_lost_at_the_same_moments_and_everything_comes_back_once()
    {
        HashSet<string> ends = [];
        for (int seed = 0; seed < 40; seed++)
        {
            List<string> whole = Live(seed, _ => double.PositiveInfinity, () => false);
            Assert.Equal(whole, Live(seed, _ => 1, () => true));
            for (int cut = 0; cut < 4; cut++)
            {
                Random dice = new(seed * 10 + cut);
                double most = Math.Pow(10, 1.3 - dice.NextDouble() * 2);
                Assert.Equal(whole, Live(seed, _ => dice.NextDouble() * most, () => dice.Next(3) == 0));
            }
            string[] had = [.. whole.Where(line => line.Contains(" has ")).Select(line => line[(line.IndexOf(' ') + 1)..].Replace(" has ", " ")).Order()];
            string[] back = [.. whole.Where(line => line.Contains(" back ")).Select(line => line[(line.IndexOf(' ') + 1)..].Replace(" back ", " ")).Order()];
            Assert.Equal(had, back);
            foreach (string line in whole) if (line.Contains(" ends ")) ends.Add(line.Split(" ends ")[1]);
        }
        Assert.Equal(["burnt", "came to nothing", "given", "too late"], ends.Order());
    }

    private static List<string> Live(int seed, Func<double, double> piece, Func<bool> saves)
    {
        List<string> told = [];
        World world = new(told, seed, null, new ClockState(0));
        world.Clock.Begin("sleep", 960);
        for (Passing came = Passing.GoesOn; came != Passing.Over;)
        {
            if (saves()) world = new World(told, seed, world.Save(), world.Clock.Read());
            came = world.Clock.Pass(piece(world.Clock.Now));
        }
        Assert.All(world.Quests.All, quest => Assert.False(quest.IsOpen));
        Assert.All(world.Quests.All, quest => Assert.Null(quest.Fault));
        return told;
    }

    /// <summary>Six people and three houses. Something goes every nine hours, and somebody new comes every twenty, by the number of the day alone.</summary>
    private sealed class World : ITimeRules
    {
        private readonly HashSet<string> there;
        private readonly int seed;

        internal World(List<string> told, int seed, (QuestsState Quests, string[] There)? saved, ClockState clock)
        {
            this.seed = seed;
            there = [.. saved?.There ?? ["ann", "bob", "cid", "dan", "eve", "fay", "mill", "barn", "inn"]];
            bool Gone(Quest _, string what) => !there.Contains(what);
            QuestPart Part(string name, params string[] fits) => new(name, _ => fits.Where(there.Contains), (quest, what) =>
            {
                // Some can only be given back in the evening.
                if (what.Length == 4 && Clock!.Now % 24 < 18) return "It is shut.";
                told.Add($"{Clock!.Now:0.###} {quest.Name} back {what}");
                return null;
            }) { Then = (quest, what) => told.Add($"{Clock!.Now:0.###} {quest.Name} has {what}"), IsLost = Gone, On = ["gone"] };
            Quests = new Quests([new("letter", ["given", "burnt", "too late", "came to nothing"],
            [
                new("asks", _ => true) { Offers = quest => quest["asker"]!, Starts = ["three days"], Opens = ["she is found"] },
                new("she is found", quest => Clock!.Now % 24 >= 12 && Throw(quest, 1) < .3) { AtFirst = false, Holds = ["house"], Opens = ["given"] },
                new("given", quest => Clock!.Now % 24 >= 20 && Throw(quest, 2) < .2) { AtFirst = false, Ends = "given" },
            ])
            {
                Parts =
                [
                    Part("asker", "ann", "bob") with { Losses = [new("kin ask on") { Another = _ => ((string[])["cid", "dan"]).Where(there.Contains), TakenUpBy = _ => "kin" }] },
                    Part("sister", "eve", "fay", "dan") with { Losses = [new("a daughter has it", quest => quest.Has("she is found")) { Another = _ => ((string[])["fay", "cid"]).Where(there.Contains) }] },
                    Part("house", "mill", "barn", "inn") with { AtFirst = false, Losses = [new("elsewhere") { Another = _ => ((string[])["barn", "inn"]).Where(there.Contains) }, new("it has burnt") { Ends = "burnt" }] },
                ],
                Limits = [new("three days", quest => quest.Began + 60, "she leaves then") { Ends = "too late", Then = quest => told.Add($"{Clock!.Now:0.###} {quest.Name} ends {quest.End}") }],
            }], why => throw new InvalidOperationException(why), new Rules());
            Clock = new Clock(this,
            [
                new Every("goes", 9, at => { if (Of("goes", at) is string one && there.Remove(one)) { told.Add($"{at:0.###} {one} gone"); Quests.Tell("gone", one); } }, 5),
                new Due("what quests wait for", () => Quests.NextAt, Quests.SettleAt),
                new Every("comes", 8, at => there.Add(Of("comes", at)), 7),
                new Every("an hour", 1, _ => { }),
                new Every("asks", 50, at => { if (at < 700) Quests.TryTake("letter", at, out _); }, 9),
                new LooksAgain("quests", at =>
                {
                    HashSet<Quest> before = [.. Quests.All.Where(quest => quest.IsOpen)];
                    bool came = Quests.Look(at);
                    foreach (Quest quest in before) if (!quest.IsOpen) told.Add($"{at:0.###} {quest.Name} ends {quest.End}");
                    return came;
                }),
            ], clock);
            if (saved is var (state, _)) Quests.Restore(state);
        }

        internal Clock Clock { get; }
        internal Quests Quests { get; }
        internal (QuestsState, string[]) Save() => (Quests.Read(), [.. there]);
        private double Throw(Quest quest, int which) => new Random(HashCode(seed, (int)Clock.Now, which, quest.Name.Length + (int)quest.Began)).NextDouble();
        private string Of(string what, double at) => ((string[])["ann", "bob", "cid", "dan", "eve", "fay", "mill", "barn", "inn"])[new Random(HashCode(seed, (int)at, what.Length, 5)).Next(9)];
        private static int HashCode(int a, int b, int c, int d) => ((a * 397 ^ b) * 397 ^ c) * 397 ^ d;
    }

    private sealed class Rules : IQuestRules
    {
        internal Func<QuestState, string, QuestState?>? Mends { get; init; }
        public bool Knows(string asker, Quest quest) => asker == "wife";
        public QuestState? Changed(QuestState saved, string why) => Mends?.Invoke(saved, why);
    }
}
