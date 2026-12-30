using RustyWorlds.Questing;

namespace RustyWorlds.Tests.Questing;

/// <summary>Somebody asks for something: what the player can say to it, and that done and known are two moments.</summary>
public sealed class AskedTests : IQuestRules
{
    private readonly List<string> told = [];
    private readonly HashSet<string> so = [];
    private readonly Quests quests;

    public AskedTests() => quests = Made();

    bool IQuestRules.Knows(string asker, Quest quest) => so.Contains($"{asker} knows");

    // She misses it and asks. If the player says no, the smith goes. It is done when it is there, and she pays once she knows.
    private Quests Made() => new(
    [
        new QuestKind("flour", ["paid"],
        [
            new("she misses it", _ => so.Contains("late"), _ => told.Add("asks")) { Offers = _ => "baker", Opens = ["the smith goes"] },
            new("the smith goes", quest => quest.Answer is QuestAnswer.No or QuestAnswer.GivenBack, _ => told.Add("the smith goes")) { AtFirst = false, On = ["never told"] },
            new("it is there", _ => so.Contains("there"), _ => told.Add("done")) { Opens = ["she pays"] },
            new("she pays", quest => quest.IsKnown, _ => told.Add("pays")) { AtFirst = false, Ends = "paid" },
        ]),
    ], _ => Assert.Fail("Nothing breaks here."), this);

    private void Settled(double at)
    {
        for (int i = 0; quests.Look(at); i++) Assert.True(i < 100, "It never ends.");
    }

    private Quest Asked()
    {
        Quest quest = quests.Take("flour", 0);
        so.Add("late");
        Settled(10);
        return quest;
    }

    [Fact]
    public void Nobody_can_answer_before_they_are_asked()
    {
        Quest quest = quests.Take("flour", 0);
        Assert.Equal("Nobody has asked you.", quests.Answers(quest, QuestAnswer.Yes, 1));
        Assert.Equal((null, QuestAnswer.None), (quest.Asker, quest.Answer));
        so.Add("late");
        Settled(10);
        Assert.Equal(("baker", 10d, QuestAnswer.None), (quest.Asker, quest.AskedAt, quest.Answer));
        Assert.Null(quests.Answers(quest, QuestAnswer.Yes, 11));
        Assert.Equal((QuestAnswer.Yes, 11d), (quest.Answer, quest.AnsweredAt));
    }

    [Theory]
    [InlineData(new[] { QuestAnswer.Later, QuestAnswer.Yes }, null)]
    [InlineData(new[] { QuestAnswer.No, QuestAnswer.Yes }, null)]
    [InlineData(new[] { QuestAnswer.Yes, QuestAnswer.GivenBack, QuestAnswer.Yes }, null)]
    [InlineData(new[] { QuestAnswer.Yes, QuestAnswer.Yes }, "You have said so already.")]
    [InlineData(new[] { QuestAnswer.Yes, QuestAnswer.No }, "You have said yes. You can only give it back.")]
    [InlineData(new[] { QuestAnswer.Yes, QuestAnswer.Later }, "You have said yes. You can only give it back.")]
    [InlineData(new[] { QuestAnswer.GivenBack }, "You haven't said that you would.")]
    [InlineData(new[] { QuestAnswer.No, QuestAnswer.GivenBack }, "You haven't said that you would.")]
    public void One_can_change_ones_mind_but_not_take_back_a_yes_as_if_it_had_never_been(QuestAnswer[] said, string? why)
    {
        Quest quest = Asked();
        for (int i = 0; i < said.Length - 1; i++) Assert.Null(quests.Answers(quest, said[i], 11 + i));
        QuestAnswer before = quest.Answer;
        Assert.Equal(why, quests.Answers(quest, said[^1], 20));
        Assert.Equal(why is null ? said[^1] : before, quest.Answer);
    }

    /// <summary>Also where the wait goes by something else that nobody has told.</summary>
    [Theory]
    [InlineData(QuestAnswer.No)]
    [InlineData(QuestAnswer.GivenBack)]
    public void What_waits_for_an_answer_is_asked_after_it(QuestAnswer last)
    {
        Quest quest = Asked();
        if (last == QuestAnswer.GivenBack) quests.Answers(quest, QuestAnswer.Yes, 11);
        Settled(11);
        Assert.Equal(["asks"], told);
        quests.Answers(quest, last, 12);
        Settled(12);
        Assert.Equal(["asks", "the smith goes"], told);
    }

    [Fact]
    public void Done_and_known_are_two_moments_and_what_she_gives_comes_once()
    {
        Quest quest = Asked();
        so.Add("there");
        Settled(12);
        Assert.Equal(["asks", "done"], told);
        Assert.False(quest.IsKnown);
        so.Add("baker knows");
        Settled(17);
        Settled(18);
        Assert.Equal(["asks", "done", "pays"], told);
        Assert.Equal(("paid", 17d), (quest.End, quest.EndedAt));
        Assert.Equal("That is over.", quests.Answers(quest, QuestAnswer.Yes, 19));
    }

    /// <summary>It can be done before anybody asks, and then nobody has asked, so nobody knows either.</summary>
    [Fact]
    public void What_is_done_before_anybody_has_asked_is_known_to_nobody()
    {
        Quest quest = quests.Take("flour", 0);
        so.UnionWith(["there", "baker knows"]);
        Settled(5);
        Assert.Equal(["done"], told);
        Assert.False(quest.IsKnown);
    }

    [Fact]
    public void A_save_has_who_asked_and_what_was_said()
    {
        Quest quest = Asked();
        quests.Answers(quest, QuestAnswer.Later, 11);
        QuestsState saved = quests.Read();
        Quests after = Made();
        after.Restore(saved);
        Quest its = Assert.Single(after.All);
        Assert.Equal(("baker", 10d, QuestAnswer.Later, 11d), (its.Asker, its.AskedAt, its.Answer, its.AnsweredAt));
        so.UnionWith(["there", "baker knows"]);
        while (after.Look(12)) { }
        Assert.Equal("paid", its.End);
        Assert.Contains("  asked for by baker 10, the player will say later 11. They know that it is done", Quests.Why(its, at => $"{at}"));
    }
}
