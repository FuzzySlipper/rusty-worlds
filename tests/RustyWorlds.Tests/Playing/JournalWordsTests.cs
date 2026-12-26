using RustyWorlds.Playing;
using RustyWorlds.Reading;

namespace RustyWorlds.Tests.Playing;

/// <summary>Whoever plays in words reads the same texts page by page, goes on where they stopped, and writes the same notes.</summary>
public sealed class JournalWordsTests
{
    private sealed class Shelf : IJournalRules
    {
        public Text? Find(string id) => id switch
        {
            "tides" => new("tides", "On tides", "The first page.\fThe second.\fThe last.") { By = "a clerk", Under = "Books" },
            "secret" => new("secret", "A secret", "Nobody has read this."),
            _ => null,
        };
    }

    [Fact]
    public void A_book_is_read_page_by_page_and_goes_on_where_they_stopped() => YardGame.Play(new(3, 0, 6), game =>
    {
        Journal journal = game.Journal = new(new Shelf());
        Assert.Contains("nothing in your journal", game.Type("journal").Came);
        // What they have never read isn't there, and isn't given away.
        Answer none = game.Type("journal secret");
        Assert.Equal(RefusalKind.NothingByThatName, none.Refused!.Kind);
        Assert.DoesNotContain(none.Refused.Meant, one => one.Contains("secret"));
        journal.Reads("tides", 0);
        Answer first = game.Type("journal tides");
        Assert.Equal((0, "On tides, by a clerk, page 1 of 3: The first page."), (first.Took, first.Came));
        Assert.Contains("page 2 of 3: The second.", game.Type("journal on tides next").Came);
        Assert.Contains("page 2 of 3", game.Type("journal tides").Came);
        Assert.Contains("The last.", game.Type("journal tides 3").Came);
        Assert.Equal("That is the last page.", game.Type("journal tides next").Refused!.Why);
        Assert.Equal("It has 3 pages.", game.Type("journal tides 4").Refused!.Why);
        Assert.NotNull(game.Type("journal tides 0").Refused);
        Assert.Contains("page 2 of 3", game.Type("journal tides back").Came);
        Assert.Contains(game.Type("journal").Commands!, one => one == new Command("journal tides", "On tides (Books)"));
        // How far they have read is in a save, so it is in the script.
        Assert.Contains("journal tides 3", game.Typist.Script);
        Assert.DoesNotContain("journal", game.Typist.Script);
    });

    [Fact]
    public void Notes_are_written_changed_moved_and_taken_out() => YardGame.Play(new(3, 0, 6), game =>
    {
        Journal journal = game.Journal = new(new Shelf());
        Assert.Equal("In your journal: note-1, 'Left is water'.", game.Type("journal write Left is water").Came);
        game.Type("journal write Ask the clerk");
        Assert.Equal("Your notes: note-2, 'Ask the clerk', note-1, 'Left is water'.", game.Type("journal up 2").Came);
        Assert.Equal("It is the first already.", game.Type("journal up note-2").Refused!.Why);
        game.Type("journal change 1 Dry now");
        Assert.Equal("Your note: Dry now", game.Type("journal note-1").Came);
        // It asks first, and nothing is lost by a wrong number, by saying no, or by what isn't an answer.
        Assert.Equal("Take note-2, 'Ask the clerk' out of your journal for good? 'journal remove 2 yes' does it, and 'journal remove 2 no' leaves it.", game.Type("journal remove 2").Came);
        Assert.Equal("It stays in your journal: note-2, 'Ask the clerk'.", game.Type("journal remove 2 no").Came);
        Assert.Equal(RefusalKind.NoSuchCommand, game.Type("journal remove 2 perhaps").Refused!.Kind);
        Assert.Equal(["Ask the clerk", "Dry now"], journal.Notes.Select(one => one.Words));
        Assert.DoesNotContain(game.Typist.Script, line => line.Contains("journal remove"));
        Assert.Equal("No longer in your journal: note-2, 'Ask the clerk'.", game.Type("journal remove 2 yes").Came);
        Assert.Contains("journal remove 2 yes", game.Typist.Script);
        Assert.Equal(RefusalKind.NothingByThatName, game.Type("journal remove 2 yes").Refused!.Kind);
        Assert.NotNull(game.Type("journal write").Refused);
        Assert.Equal(["Dry now"], journal.Notes.Select(one => one.Words));
        Assert.Contains(game.Typist.Script, line => line.StartsWith("# journal remove 2 yes:"));
    });

    [Fact]
    public void A_game_without_a_journal_has_no_word_for_it() => YardGame.Play(new(3, 0, 6), game =>
    {
        Assert.NotNull(game.Type("journal").Refused);
        Assert.DoesNotContain(game.Type("help").Commands!, one => one.Form.StartsWith("journal"));
    });
}
