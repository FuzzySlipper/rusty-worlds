using System.Text.Json;
using RustyWorlds.Conversing;
using RustyWorlds.Handling;

namespace RustyWorlds.Tests.Conversing;

/// <summary>What one can ask Mara and say to her. The clock counts minutes, and after five without a word the conversation is over.</summary>
public sealed class ConversationsTests : IConversationRules
{
    private readonly Conversations talk;
    private bool isShot = true, hurries;
    private int answered;

    public ConversationsTests() => talk = new(this, Topics(), kept: 4);

    private Topic[] Topics() =>
    [
        new(Of("ask"), _ => isShot ? "What do you know of the shot?" : null, spoken => { answered++; return $"{spoken.Who} saw it"; }),
        new(Of("who-told"), _ => isShot ? "From whom do you have it?" : null, _ => new Reply("From her brother") { KeepsBack = true }) { After = "ask", First = "Ask her first." },
        new(Of("sorry"), _ => "Say that you are sorry", _ => new Reply("Go now") { Ends = true }) { WhyNot = spoken => spoken.By == "stranger" ? "You have done nothing." : null },
    ];

    [Fact]
    public void What_is_offered_says_why_not_and_what_there_is_nothing_of_is_not_offered()
    {
        Assert.Equal([("ask", null), ("who-told", "Ask her first."), ("sorry", null)], Offered("you", 0));
        Assert.Equal("You have done nothing.", Offered("stranger", 0)[2].WhyNot);
        isShot = false;
        Assert.Equal([("sorry", null)], Offered("you", 0));
        Assert.Null(Ask("ask", 0));
        Assert.Null(Ask("nonsense", 0));
        Assert.Equal(0, answered);
    }

    [Fact]
    public void One_question_comes_after_another_as_long_as_they_talk()
    {
        Assert.Null(Ask("who-told", 0));
        Assert.Equal("mara saw it", Ask("ask", 0)!.Words);
        Assert.True(Ask("who-told", 4)!.KeepsBack);
        // The conversation goes on for as long as somebody says something.
        Assert.NotNull(Ask("who-told", 8));
        Assert.Null(Ask("who-told", 13.5));
        // Somebody else has not asked her.
        Ask("ask", 14);
        Assert.Equal("Ask her first.", Offered("stranger", 14)[1].WhyNot);
        Assert.Null(Offered("you", 14)[1].WhyNot);
        talk.Part("mara", "you");
        Assert.Equal("Ask her first.", Offered("you", 14)[1].WhyNot);
        // After some answers it is over as well.
        Ask("ask", 15);
        Assert.True(Ask("sorry", 15)!.IsLast);
        Assert.Null(Ask("who-told", 15));
    }

    [Fact]
    public void Whoever_will_not_be_asked_says_so_and_nothing_comes_of_it()
    {
        hurries = true;
        Said no = Ask("ask", 0)!;
        Assert.Equal(("Let me by", true, 0), (no.Words, no.Refused, answered));
        Assert.Null(Ask("who-told", 0));
        hurries = false;
        Ask("ask", 1);
        Assert.NotNull(Ask("who-told", 1));
    }

    [Fact]
    public void The_latest_is_kept_and_goes_on_after_a_save()
    {
        Ask("ask", 0, by: "stranger");
        for (int i = 0; i < 6; i++) Ask("ask", i);
        Assert.Equal([2, 3, 4, 5], talk.With("mara", "you").Select(one => one.At));
        Assert.Single(talk.With("mara", "stranger"));
        Conversations loaded = new(this, Topics());
        loaded.Restore(JsonSerializer.Deserialize<Said[]>(JsonSerializer.Serialize(talk.Read()))!);
        Assert.Equal(talk.Read(), loaded.Read());
        Assert.NotNull(loaded.Ask(new("mara", "you", 6), "who-told"));
        loaded.Forget("mara");
        Assert.Empty(loaded.Read());
    }

    /// <summary>However often one asks the rest, what they told first isn't forgotten as long as they talk.</summary>
    [Fact]
    public void What_a_question_hangs_on_is_kept_however_much_is_said_after_it()
    {
        Ask("ask", 0);
        for (int i = 1; i < 30; i++)
        {
            hurries = i % 3 == 0;
            Assert.NotNull(Ask("who-told", i));
        }
        Assert.Equal(4, talk.With("mara", "you").Count());
        Assert.Equal(1, Assert.Single(talk.With("mara", "you").Select(one => one.Conversation).Distinct()));
        talk.Part("mara", "you");
        Assert.Equal(2, Ask("ask", 30)!.Conversation);
    }

    /// <summary>The clock may stand still while they talk, and then the same question gets the very same answer.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_a_question_hangs_on_is_kept_while_the_clock_stands_still(bool saves)
    {
        Conversations its = talk;
        its.Ask(new("mara", "you", 0), "ask");
        for (int i = 0; i < 12; i++)
        {
            Assert.NotNull(its.Ask(new("mara", "you", 0), "who-told"));
            if (!saves) continue;
            Said[] saved = JsonSerializer.Deserialize<Said[]>(JsonSerializer.Serialize(its.Read()))!;
            its = new(this, Topics(), kept: 4);
            its.Restore(saved);
        }
        Assert.Equal(4, its.Read().Count);
        Assert.Contains(its.Read(), one => one.Topic == "ask");
    }

    [Fact]
    public void A_list_that_cannot_work_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new Conversations(this, [.. Topics(), .. Topics()]));
        Assert.Throws<ArgumentException>(() => new Conversations(this, [Topics()[1]]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Conversations(this, Topics(), kept: 3));
    }

    private Said? Ask(string topic, double at, string by = "you") => talk.Ask(new("mara", by, at), topic);
    private (string Name, string? WhyNot)[] Offered(string by, double at) => [.. talk.Of(new("mara", by, at)).Select(one => (one.Verb.Name, one.WhyNot))];
    private static Verb Of(string name) => new(name, "");

    Reply? IConversationRules.Refuses(Spoken spoken, Topic topic) => hurries ? new Reply("Let me by") : null;
    double IConversationRules.Lasts => 5;
}
