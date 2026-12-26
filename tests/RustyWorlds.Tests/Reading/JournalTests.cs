using RustyWorlds.Playing;
using RustyWorlds.Reading;

namespace RustyWorlds.Tests.Reading;

/// <summary>What docs/screens.md says under "Books, notes and the journal", without a page to draw it on.</summary>
public sealed class JournalTests
{
    private sealed class Shelf(params Text[] all) : IJournalRules
    {
        public Text? Find(string id) => Array.Find(all, one => one.Id == id);
        public int MostNotes => 3;
        public int MostLetters => 20;
    }

    private static readonly Text Book = new("tides", "On tides", "One.\n\nTwo.") { By = "A clerk", Under = "Books" }, Notice = new("fox", "A notice", "Keep the gate down.");

    [Fact]
    public void What_was_read_is_found_again_where_they_stopped()
    {
        Journal journal = new(new Shelf(Book, Notice));
        journal.Reads("tides", 0);
        journal.Reads("fox", 0);
        journal.Reads("tides", 6);
        long revision = journal.Revision;
        journal.Reads("tides", 6);
        Assert.Equal(revision, journal.Revision);
        Assert.Equal(["tides", "fox"], journal.Read.Select(one => one.Id));
        // The notice is gone from the board and from the game, and comes back in a later version.
        Journal later = new(new Shelf(Book), journal.Save());
        Assert.Equal(("tides", 6, 0), (later.Read.Single().Id, later.SpotIn("tides"), later.SpotIn("fox")));
        Assert.True(new Journal(new Shelf(Book, Notice), later.Save()).HasRead("fox"));
    }

    [Fact]
    public void Notes_are_written_changed_put_in_order_and_taken_out()
    {
        Journal journal = new(new Shelf());
        Assert.Null(journal.Add("  left is water\n"));
        Assert.Null(journal.Add("ask the clerk"));
        Assert.Null(journal.Add("rope"));
        Assert.Contains("no room", journal.Add("more")!.Why);
        Assert.Null(journal.Move(3, -5));
        Assert.Contains("first already", journal.Move(3, -1)!.Why);
        Assert.Null(journal.Change(1, "left is water, right is not"[..18]));
        long revision = journal.Revision;
        Assert.Contains("too long", journal.Change(1, new string('a', 21))!.Why);
        Assert.Contains("nothing written", journal.Change(1, " \n ")!.Why);
        Assert.Equal(RefusalKind.Changed, journal.Remove(9)!.Kind);
        Assert.Equal(revision, journal.Revision);
        Assert.Null(journal.Remove(3));
        Assert.True(journal.Revision > revision);
        // A new one never gets the number of one that is gone, also after a load.
        journal = new(new Shelf(), journal.Save());
        Assert.Null(journal.Add("lamp"));
        Assert.Equal(["1 left is water, rig", "2 ask the clerk", "4 lamp"], journal.Notes.Select(one => $"{one.Number} {one.Words}"));
    }

    /// <summary>Every letter is on one page, no page has too many, and a spot stays on the page that has it when the pages become smaller.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(40)]
    [InlineData(400)]
    public void Pages_leave_nothing_out(int letters)
    {
        Random random = new(12793);
        string[] bits = ["a", "word", " ", " ", ". ", "? ", "\n", "\n\n", "\f", "averyveryverylongwordwithoutanyend", "\U0001F98A"];
        for (int round = 0; round < 200; round++)
        {
            string text = string.Concat(Enumerable.Range(0, random.Next(0, 60)).Select(_ => bits[random.Next(bits.Length)]));
            IReadOnlyList<int> starts = Pages.Of(text, letters);
            Assert.True(Pages.Fit(text, starts), $"{letters}: {string.Join(',', starts)} in {text.Length}");
            for (int page = 0; page < starts.Count; page++)
            {
                int to = page + 1 < starts.Count ? starts[page + 1] : text.Length;
                Assert.True(Pages.Read(text, starts, page).Length <= letters + 1);
                if (page > 0) Assert.False(text[starts[page] - 1] is not Pages.Break && starts[page] == text.Length, "There is nothing on the last page.");
                Assert.Equal(page, Pages.At(starts, starts[page]));
                if (to < text.Length) Assert.False(char.IsLowSurrogate(text[to]), "A letter is torn in two.");
                Assert.DoesNotContain(Pages.Break, Pages.Read(text, starts, page));
            }
            Assert.Equal(text.Where(char.IsLetter), string.Concat(starts.Select((_, page) => Pages.Read(text, starts, page))).Where(char.IsLetter));
        }
    }

    [Fact]
    public void A_page_ends_after_a_paragraph_or_a_sentence_or_a_word()
    {
        string text = "The tide comes in twice a day.\nIt goes out twice too. Mind the causeway then and there.";
        Assert.Equal(["The tide comes in twice a day.", "It goes out twice too.", "Mind the causeway then and there."], Read(40));
        Assert.Equal("The tide comes", Read(16)[0]);
        // They stopped at "Mind", and with larger letters it is still on the open page.
        int spot = text.IndexOf("Mind", StringComparison.Ordinal);
        foreach (int letters in (int[])[12, 40, 60, 500])
        {
            IReadOnlyList<int> starts = Pages.Of(text, letters);
            Assert.Contains("Mind", Pages.Read(text, starts, Pages.At(starts, spot)));
        }

        string[] Read(int letters)
        {
            IReadOnlyList<int> starts = Pages.Of(text, letters);
            return [.. starts.Select((_, page) => Pages.Read(text, starts, page))];
        }
    }
}
