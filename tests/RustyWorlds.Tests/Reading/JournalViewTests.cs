using RustyWorlds.Playing;
using RustyWorlds.Reading;

namespace RustyWorlds.Tests.Reading;

/// <summary>The journal as the player has it open: reading page by page, the list, and writing.</summary>
public sealed class JournalViewTests
{
    private sealed class Shelf : IJournalRules
    {
        public Text Book = new("tides", "On tides", string.Join(' ', Enumerable.Repeat("The tide comes in.", 200))) { Under = "Books" };
        public Text? Find(string id) => id == "tides" ? Book : id == "fox" ? new("fox", "A notice", "Keep the gate down.") { Under = "Notices" } : null;
        public IReadOnlyList<string> Headings => ["Notices", "Books"];
        public int MostLetters => 40;
    }

    private readonly Shelf shelf = new();
    private readonly Journal journal;
    private readonly JournalView view;

    public JournalViewTests() => view = new(journal = new(shelf));

    [Fact]
    public void A_book_opens_where_they_stopped_also_after_a_load_and_with_larger_letters()
    {
        Assert.Null(view.Open("tides"));
        int plain = view.PageCount;
        Assert.True(plain > 3);
        Assert.Contains("first page", view.Turn(-1)!.Why);
        Assert.Null(view.Turn(1));
        Assert.Null(view.Turn(1));
        int spot = journal.SpotIn("tides");
        // Read on its own, so going back closes it.
        view.Back();
        Assert.False(view.IsOpen);

        JournalView later = new(new(shelf, journal.Save()));
        Assert.Null(later.Open("tides"));
        Assert.Equal(2, later.Page);
        // With larger letters there are more pages, and the spot is on the open one.
        int[] small = [.. Enumerable.Range(0, shelf.Book.Words.Length / 100).Select(page => page * 100)];
        Assert.True(later.Breaks("tides", small));
        Assert.Equal((spot, spot / 100), (later.Journal.SpotIn("tides"), later.Page));
        Assert.False(later.Breaks("fox", [0]));
        Assert.False(later.Breaks("tides", [0, 5, 5]));
        Assert.False(later.Breaks("tides", [0, 100_000]));
        Assert.Equal(small.Length, later.PageCount);
        while (later.Turn(1) is null) { }
        Assert.Equal(small.Length - 1, later.Page);
    }

    /// <summary>The book was shortened in a later version of the game.</summary>
    [Fact]
    public void A_text_that_has_become_shorter_opens_on_its_last_page()
    {
        view.Open("tides");
        while (view.Turn(1) is null) { }
        view.Close();
        shelf.Book = shelf.Book with { Words = "Short." };
        Assert.Null(view.Open("tides"));
        Assert.Equal((0, 1, "Short."), (view.Page, view.PageCount, view.OnPage));
    }

    [Fact]
    public void Whatever_was_read_stands_in_the_list_under_its_heading()
    {
        view.Open();
        Assert.Contains("nothing", view.Enter()!.Why);
        view.Close();
        view.Open("tides");
        view.Close();
        view.Open("fox");
        view.Close();
        journal.Add("rope\nand a lamp");
        view.Open();
        Assert.Equal(["Notices: A notice", "Books: On tides", "Your notes: rope"], view.Lines.Select(one => $"{one.Under}: {one.Name}"));
        // They are on what they read last, and come back to it out of the text.
        Assert.Equal("fox", view.Line?.Id);
        view.Go(1);
        Assert.Null(view.Enter());
        Assert.Equal("tides", view.Text?.Id);
        view.Back();
        Assert.Equal((true, "tides"), (view.IsOpen, view.Line?.Id));
        Assert.Contains("stays", view.TakeOut()!.Why);
        Assert.Contains("Only your notes", view.Shift(1)!.Why);
    }

    [Fact]
    public void Nothing_they_write_is_lost_by_a_refusal_or_by_going_back()
    {
        view.Open();
        Assert.Null(view.Write());
        view.Type(new string('a', 41));
        Assert.Contains("too long", view.Keep()!.Why);
        Assert.Equal((true, 41), (view.IsWriting, view.Draft.Length));
        view.Back();
        Assert.Equal((true, false), (view.IsOpen, view.IsWriting));
        view.Close();
        view.Open();
        view.Write();
        Assert.Equal(41, view.Draft.Length);
        view.Type("left is water");
        Assert.Null(view.Keep());
        Assert.Equal("note-1", view.Line?.Id);
        // The next one begins empty, and one that is there with what it says.
        view.Write();
        Assert.Equal("", view.Draft);
        view.Back();
        Assert.Null(view.Change());
        Assert.Equal((1, "left is water"), (view.Writes, view.Draft));
        view.Type("left is deep water");
        Assert.Null(view.Keep());
        Assert.Equal("left is deep water", journal.Notes.Single().Words);
    }

    [Fact]
    public void Taking_out_asks_first_and_another_line_ends_the_question()
    {
        foreach (string words in (string[])["one", "two", "three"]) journal.Add(words);
        view.Open();
        view.Choose("note-2");
        Assert.Null(view.TakeOut());
        Assert.Equal((3, "Take out 'two'?"), (journal.Notes.Count, view.Said));
        view.Go(1);
        Assert.Equal("", view.Said);
        view.TakeOut();
        view.Back();
        Assert.Equal((true, null, 3), (view.IsOpen, view.Asks, journal.Notes.Count));
        view.Go(-1);
        view.TakeOut();
        view.TakeOut();
        Assert.Equal(["one", "three"], journal.Notes.Select(one => one.Words));
        Assert.Equal("note-3", view.Line?.Id);
        Assert.Null(view.Shift(-1));
        Assert.Equal(["three", "one"], journal.Notes.Select(one => one.Words));
        Assert.Equal("note-3", view.Line?.Id);
        // It goes while they are asked about it.
        view.TakeOut();
        journal.Remove(3);
        view.Look();
        Assert.Equal((null, "note-1"), (view.Asks, view.Line?.Id));
        Assert.Equal(RefusalKind.Changed, view.Choose("note-3")?.Kind);

    }

    /// <summary>A note of one's own is a text like any other.</summary>
    [Fact]
    public void A_note_is_read_page_by_page_too()
    {
        journal.Add("one\ftwo");
        view.Open();
        Assert.Null(view.Enter());
        Assert.Equal((2, "one"), (view.PageCount, view.OnPage));
        Assert.Null(view.Turn(1));
        view.Close();
        view.Open("note-1");
        Assert.Equal("two", view.OnPage);
        // What they have read of their own isn't among what they have read, and goes with the note.
        Assert.Empty(journal.Read);
        Assert.Null(view.Change());
        Assert.Equal((null, 1), (view.Text, view.Writes));
        view.Back();
        view.TakeOut();
        view.TakeOut();
        Assert.Empty(journal.Save().Read);
        Assert.NotNull(view.Open("note-1"));
    }

    /// <summary>With a controller alone: "Go 2\n", with the second letter taken back once.</summary>
    [Fact]
    public void A_note_is_written_letter_by_letter()
    {
        view.Open();
        view.Write();
        On("large");
        Letter('g');
        Letter('x');
        On("back");
        Letter('o');
        On("space");
        Letter('2');
        On("line");
        Assert.Equal("Go 2\n", view.Draft);
        Assert.Null(view.Keep());
        Assert.Equal("Go 2", journal.Notes.Single().Words);
        Assert.Equal("", LetterPad.Back(""));
        Assert.Equal("a", LetterPad.Back("a\U0001F98A"));

        void Letter(char letter)
        {
            int row = 0;
            while (!view.Letters.Rows[row].Contains(letter)) row++;
            To(row, view.Letters.Rows[row].IndexOf(letter));
        }

        void On(string what) => To(view.Letters.Rows.Count, LetterPad.Below.ToList().IndexOf(what));

        // By single steps, as with a controller, and round the edge where that is shorter.
        void To(int row, int column)
        {
            for (int i = 0; view.Letters.Row != row; i++)
            {
                Assert.True(i < 10);
                view.Letters.Move(0, -1);
            }
            for (int i = 0; view.Letters.Column != column; i++)
            {
                Assert.True(i < 12);
                view.Letters.Move(-1, 0);
            }
            view.Press();
        }
    }
}
