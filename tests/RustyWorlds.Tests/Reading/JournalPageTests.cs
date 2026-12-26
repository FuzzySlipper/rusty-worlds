using System.Text;
using System.Text.Json;
using Rusty.Engine;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Reading;

namespace RustyWorlds.Tests.Reading;

/// <summary>What the page of the journal is told, and what comes of what the player does there.</summary>
public sealed class JournalPageTests
{
    private sealed class Shelf : IJournalRules
    {
        public Text? Find(string id) => id == "tides" ? new("tides", "On tides", "The tide comes in. It goes out.") { By = "a clerk", Under = "Books" } : null;
        public int MostLetters => 12;
    }

    private readonly Journal journal = new(new Shelf());
    private readonly JournalView view;
    private readonly JournalPage page = new();
    private readonly UiValueBuilder values = new();

    public JournalPageTests() => view = new(journal);

    [Fact]
    public void The_words_are_sent_until_the_page_has_them_and_again_when_it_asks()
    {
        view.Open("tides");
        Assert.Contains("tide comes", Write());
        Assert.False(Do(new { act = "have", revision = 1 }));
        Assert.DoesNotContain("tide comes", Write());
        // It turns pages, and still has them.
        Do(new { act = "breaks", revision = 1, where = new[] { 0, 19 } });
        Assert.True(Do(new { act = "turn", steps = 1, number = 3 }));
        Assert.Equal((19, 1), (journal.SpotIn("tides"), view.Page));
        Assert.DoesNotContain("tide comes", Write());
        Do(new { act = "want" });
        Assert.Contains("tide comes", Write());
        // Opened again it is said afresh, for the page has put it away.
        Do(new { act = "have", revision = 1 });
        view.Close();
        Assert.Equal("null", Write());
        view.Open("tides");
        Assert.Contains("tide comes", Write());
        Assert.Equal((1, "It goes out."), (journal.SpotIn("tides") / 19, Pages.Read(view.Text!.Words, [0, 19], 1)));
    }

    /// <summary>What a page says of a text that was open before it doesn't break the one that is.</summary>
    [Fact]
    public void Where_the_pages_begin_counts_only_for_the_text_that_is_open()
    {
        view.Open("tides");
        Write();
        Do(new { act = "breaks", revision = 0, where = new[] { 0, 4 } });
        Do(new { act = "breaks", revision = 1, where = new[] { 0, 400 } });
        Do(new { act = "breaks", revision = 1 });
        Assert.False(view.IsDrawn);
        Do(new { act = "breaks", revision = 1, where = new[] { 0, 4 } });
        Assert.Equal((true, 2), (view.IsDrawn, view.PageCount));
    }

    [Fact]
    public void Whoever_has_only_the_pointer_can_do_all_of_it()
    {
        view.Open();
        Do(new { act = "new" });
        // Letter by letter, and what they typed before that stays.
        Do(new { act = "type", words = "rop" });
        Do(new { act = "letter", row = 0, column = 4 });
        Do(new { act = "letter", row = 9, column = 9 });
        Assert.Equal("rope", view.Draft);
        Do(new { act = "keep" });
        Do(new { act = "new" });
        Do(new { act = "type", words = "far too long for a note" });
        Assert.True(Do(new { act = "keep" }, out Refusal? no));
        Assert.Contains("too long", no!.Why);
        Assert.Equal("far too long for a note", view.Draft);
        Do(new { act = "type", words = "lamp" });
        Do(new { act = "keep" });
        Do(new { act = "shift", steps = -1 });
        Assert.Equal(["lamp", "rope"], journal.Notes.Select(one => one.Words));
        Do(new { act = "choose", id = "note-1" });
        Do(new { act = "open" });
        Assert.True(view.IsOwn);
        Do(new { act = "change" });
        Do(new { act = "type", words = "long rope" });
        Do(new { act = "keep" });
        Do(new { act = "choose", id = "note-2" });
        Do(new { act = "remove" });
        Assert.Contains("Take out 'lamp'?", Write());
        Do(new { act = "remove" });
        Assert.Equal("long rope", journal.Notes.Single().Words);
        Do(new { act = "close" });
        Assert.False(view.IsOpen);
        Assert.Throws<JsonException>(() => { view.Open(); Do(new { act = "burn" }); });
    }

    private string Write()
    {
        values.Clear();
        view.Look();
        page.Write(values, view);
        return Encoding.UTF8.GetString(values.Utf8);
    }

    private bool Do(object data) => Do(data, out _);
    private bool Do(object data, out Refusal? refused) => page.Do(view, new ProductInputEvent
    {
        Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes("worlds.journal"),
        PayloadContract = Encoding.UTF8.GetBytes("worlds.journal.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
    }, out refused);
}
