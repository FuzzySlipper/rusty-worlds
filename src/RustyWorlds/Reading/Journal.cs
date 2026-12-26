using RustyWorlds.Maps;
using RustyWorlds.Playing;

namespace RustyWorlds.Reading;

/// <summary>A book, a letter, a notice on a board or a note of the player's own: whatever can be read page by page.</summary>
/// <param name="Id">Which one it is. A save has only this, so it must stay the same.</param>
/// <param name="Title">What it is called.</param>
/// <param name="Words">What stands in it. A form feed begins a new page wherever the last one ends.</param>
public sealed record Text(string Id, string Title, string Words)
{
    /// <summary>Who wrote it, or "" when that isn't known.</summary>
    public string By { get; init; } = "";

    /// <summary>Under which heading the journal has it, such as "Books".</summary>
    public string Under { get; init; } = "";
}

/// <summary>What a game says of what there is to read.</summary>
public interface IJournalRules
{
    /// <summary>A text by its <see cref="Text.Id"/>, wherever it lies, or null when there is none.</summary>
    Text? Find(string id);

    /// <summary>The headings in their order. What is under another comes after them.</summary>
    IReadOnlyList<string> Headings => [];

    /// <summary>How many notes they can have.</summary>
    int MostNotes => 200;

    /// <summary>How many letters fit into one.</summary>
    int MostLetters => 2000;
}

/// <summary>A note of the player's own.</summary>
/// <param name="Number">Which one it is. No other ever has the same, also when it is gone.</param>
/// <param name="Words">What it says.</param>
public sealed record Note(int Number, string Words)
{
    /// <summary>What it is called among the texts, so none of the game's may be called that.</summary>
    public string Id => $"note-{Number}";
}

/// <summary>What they have read, and the letter at which they stopped.</summary>
public sealed record WasRead(string Id, int Spot);

/// <summary>What a save has of the player's journal.</summary>
public sealed record JournalState(IReadOnlyList<WasRead> Read, IReadOnlyList<Note> Notes, int Last);

/// <summary>
/// What the player has read and what they have written. Whatever they read goes in by itself, and can be read again from here when the book is
/// long gone. Who has the book is none of its business.
/// <para>It keeps the spot in a text and not the number of a page, because the pages are others when the letters are larger.</para>
/// </summary>
/// <param name="rules">What the game says of what there is to read.</param>
/// <param name="was">What a save has, or null.</param>
/// <param name="maps">Their maps, whose marks are notes with a place, or null in a game without.</param>
public sealed class Journal(IJournalRules rules, JournalState? was = null, MapBook? maps = null)
{
    // One whose text the game doesn't know at the moment stays, so that a save doesn't lose it.
    private readonly List<WasRead> read = [.. was?.Read ?? []];
    private readonly List<Note> notes = [.. was?.Notes ?? []];
    private int last = was?.Last ?? 0;

    public IJournalRules Rules => rules;
    public MapBook? Maps => maps;

    /// <summary>Their notes in the order that they have put them in.</summary>
    public IReadOnlyList<Note> Notes => notes;

    /// <summary>Goes up whenever anything here changes, also while the world is held, so that a game which asks whether anything is unsaved hears of it.</summary>
    public long Revision { get; private set; }

    /// <summary>What they have read, in the order in which they first did, without what the game no longer has.</summary>
    public IEnumerable<Text> Read => read.Select(one => rules.Find(one.Id)).OfType<Text>();

    /// <summary>One of the game's texts or of their notes, or null.</summary>
    public Text? Find(string id) => notes.Find(one => one.Id == id) is Note note ? new(id, "Your note", note.Words) : rules.Find(id);

    public bool HasRead(string id) => read.Exists(one => one.Id == id);

    /// <summary>At which letter they stopped, or 0.</summary>
    public int SpotIn(string id) => read.Find(one => one.Id == id)?.Spot ?? 0;

    /// <summary>They read a text at that spot. The first time it goes into the journal.</summary>
    public void Reads(string id, int spot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spot);
        int at = read.FindIndex(one => one.Id == id);
        if (at >= 0 && read[at].Spot == spot) return;
        if (at < 0) read.Add(new(id, spot));
        else read[at] = new(id, spot);
        Revision++;
    }

    /// <summary>Writes a new note, which is then the last. Why it can't, or null.</summary>
    public Refusal? Add(string words)
    {
        if (Unfit(words) is Refusal unfit) return unfit;
        if (notes.Count >= rules.MostNotes) return new(RefusalKind.AgainstTheRules, $"You have {notes.Count} notes, and there is no room for more.");
        notes.Add(new(++last, words.Trim()));
        Revision++;
        return null;
    }

    /// <summary>Writes something else in a note.</summary>
    public Refusal? Change(int number, string words)
    {
        int at = notes.FindIndex(one => one.Number == number);
        if (at < 0) return Unknown(number);
        if (Unfit(words) is Refusal unfit) return unfit;
        notes[at] = notes[at] with { Words = words.Trim() };
        Revision++;
        return null;
    }

    /// <summary>Puts a note further up, below 0, or further down.</summary>
    public Refusal? Move(int number, int by)
    {
        int at = notes.FindIndex(one => one.Number == number);
        if (at < 0) return Unknown(number);
        int to = Math.Clamp(at + by, 0, notes.Count - 1);
        if (to == at) return new(RefusalKind.AgainstTheRules, by < 0 ? "It is the first already." : "It is the last already.");
        Note one = notes[at];
        notes.RemoveAt(at);
        notes.Insert(to, one);
        Revision++;
        return null;
    }

    /// <summary>Takes a note out. Whoever has a screen for that asks first.</summary>
    public Refusal? Remove(int number)
    {
        if (notes.Find(one => one.Number == number) is not Note gone) return Unknown(number);
        notes.Remove(gone);
        read.RemoveAll(one => one.Id == gone.Id);
        Revision++;
        return null;
    }

    public JournalState Save() => new([.. read], [.. notes], last);

    private Refusal? Unfit(string words) => string.IsNullOrWhiteSpace(words) ? new(RefusalKind.AgainstTheRules, "There is nothing written in it.")
        : words.Trim().Length > rules.MostLetters ? new(RefusalKind.AgainstTheRules, $"That is too long for a note. It holds {rules.MostLetters} letters.") : null;

    private static Refusal Unknown(int number) => new(RefusalKind.Changed, $"There is no note {number}.");
}
