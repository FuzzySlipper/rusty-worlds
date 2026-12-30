using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rusty.Engine;
using RustyWorlds.Conversing;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Conversing;

/// <summary>The conversation screen (<see cref="TalkView"/> and <see cref="TalkPage"/>): stable topic order, reachable disabled lines, rule-9 safety, and parting.</summary>
public sealed class TalkViewTests
{
    private sealed class Rules : ITalkViewRules
    {
        public bool AskedShot { get; set; }
        public string? Lost { get; set; }
        public List<string> Parted { get; } = [];
        public int ExtraTopics { get; set; }

        public string Name(string id) => id == "baker" ? "Baker" : id;

        public void Topics(string id, List<TalkTopic> into)
        {
            into.Add(new TalkTopic("shot", "What do you know of the shot?") { Asked = AskedShot });
            into.Add(new TalkTopic("from", "From whom do you have it?") { WhyNot = AskedShot ? null : "They haven't told you anything yet." });
            into.Add(new TalkTopic("bye", "Farewell"));
            for (int i = 0; i < ExtraTopics; i++)
                into.Add(new TalkTopic($"extra-{i}", $"Extra question {i + 1}"));
        }

        public TalkReply Ask(string id, string topicId) => topicId switch
        {
            "shot" => new TalkReply("I heard a bang.") { Ends = false },
            "from" => new TalkReply("From the miller."),
            "bye" => new TalkReply("Safe travels.") { Ends = true },
            _ => new TalkReply("Well."),
        };

        public string? WhyLost(string id) => Lost;
        public void Part(string id) => Parted.Add(id);
    }

    private static ProductInputEvent Asks(object data) => new()
    {
        Kind = InputEventKind.DirectProductPayload,
        ValueKind = InputValueKind.ProductPayload,
        Intent = Encoding.UTF8.GetBytes("worlds.talk"),
        PayloadContract = Encoding.UTF8.GetBytes("worlds.talk.v1"),
        PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
    };

    [Fact]
    public void Keeps_stable_order_and_selection_across_answers_and_lets_disabled_lines_be_reached()
    {
        Rules rules = new();
        TalkView view = new(rules);

        Assert.Null(view.Open("baker"));
        Assert.True(view.IsOpen);
        Assert.Equal("Baker", view.Title);
        Assert.Equal(0, view.Chosen);

        // Moving onto a disabled line shows its reason in Said and refuses if chosen.
        view.Go(1);
        Assert.Equal(1, view.Chosen);
        Assert.Equal("They haven't told you anything yet.", view.Said);
        Assert.Equal("They haven't told you anything yet.", view.Choose()?.Why);

        // Tapping wraps; holding at an end stops there.
        view.Go(-1, goesOn: true);
        Assert.Equal(0, view.Chosen);
        view.Go(-1, goesOn: true);
        Assert.Equal(0, view.Chosen);
        view.Go(-1, goesOn: false);
        Assert.Equal(2, view.Chosen);

        // Answering topic 1 (by 1-based number) unlocks topic 2 without jumping selection off topic 1.
        rules.AskedShot = true;
        Assert.Null(view.ChooseNumber(1));
        Assert.Equal(0, view.Chosen);
        Assert.True(view.Topics[0].Asked);
        Assert.Null(view.Topics[1].WhyNot);

        // Rule 9: stale words or id is refused without doing the wrong topic.
        Assert.Equal(RefusalKind.Changed, view.Choose("shot", "Something else")?.Kind);

        // Choosing an ending reply closes the conversation and notifies Part.
        Assert.Null(view.Choose("bye", "Farewell"));
        Assert.False(view.IsOpen);
        Assert.Equal(["baker"], rules.Parted);
    }

    [Fact]
    public void Losing_the_speaker_closes_with_the_reason_and_Back_parts()
    {
        Rules rules = new();
        TalkView view = new(rules);

        Assert.Null(view.Open("baker"));
        rules.Lost = "You are too far away to talk.";
        Refusal? lost = view.Look();
        Assert.Equal((RefusalKind.Changed, "You are too far away to talk."), (lost?.Kind, lost?.Why));
        Assert.False(view.IsOpen);
        Assert.Equal(["baker"], rules.Parted);

        // Refuses opening while lost, then opens and closes cleanly on Back.
        Assert.Equal("You are too far away to talk.", view.Open("baker")?.Why);
        rules.Lost = null;
        Assert.Null(view.Open("baker"));
        view.Back();
        Assert.False(view.IsOpen);
        Assert.Equal(["baker", "baker"], rules.Parted);
    }

    [Fact]
    public void TalkPage_writes_labels_safely_past_nine_topics_and_checks_rule_nine()
    {
        Rules rules = new() { ExtraTopics = 8 };
        TalkView view = new(rules);
        TalkPage page = new();
        Assert.Null(view.Open("baker"));

        List<int> labelled = [];
        UiValueBuilder values = new();
        page.Write(values, view, n =>
        {
            labelled.Add(n);
            return $"[{n}]";
        });
        string text = Encoding.UTF8.GetString(values.Utf8);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9], labelled);
        Assert.Contains("Baker", text);
        Assert.Contains("[9]", text);
        Assert.Contains("Extra question 8", text);
        Assert.DoesNotContain("[10]", text);

        // Wrong speaker is refused.
        Assert.True(page.Do(view, Asks(new { act = "choose", who = "miller", line = 0, id = "shot", words = "What do you know of the shot?" }), out Refusal? refused));
        Assert.Equal(RefusalKind.Changed, refused?.Kind);

        // Point moves selection; choose asks; back closes.
        Assert.True(page.Do(view, Asks(new { act = "point", who = "baker", line = 2 }), out refused));
        Assert.Null(refused);
        Assert.Equal(2, view.Chosen);

        Assert.True(page.Do(view, Asks(new { act = "back" }), out refused));
        Assert.Null(refused);
        Assert.False(view.IsOpen);
    }
}
