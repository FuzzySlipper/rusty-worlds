using RustyWorlds.Maps;
using RustyWorlds.Playing;

namespace RustyWorlds.Reading;

/// <summary>A line of the journal: something they have read, a note, or a mark on a map.</summary>
/// <param name="Id">The <see cref="Text.Id"/>, "note-3", or <see cref="MapMark.Id"/>.</param>
/// <param name="Name">What it is called. Of a note that is its first line.</param>
/// <param name="Under">The heading it stands under.</param>
/// <param name="Note">Which note it is, or null.</param>
/// <param name="Mark">Which mark on a map it is, or null.</param>
public readonly record struct JournalLine(string Id, string Name, string Under, int? Note = null, int? Mark = null);

/// <summary>
/// The journal as the player has it open: the list, a text they read page by page, or a note they write. A book or a notice opens on its own
/// too, and closing that is closing it all.
/// <para>What they are writing lives here and not on the page, so it outlasts a refusal, a redraw and going back, until it is kept or they
/// begin on another note.</para>
/// <para>It takes no time in the world. What the world does behind it the game says (<see cref="Time.PlayTime.Screen(string, Func{bool}, Time.Behind)"/>).</para>
/// </summary>
public sealed class JournalView(Journal journal)
{
    /// <summary>The headings for what is the player's own.</summary>
    public const string OwnNotes = "Your notes", OnMaps = "On your maps";

    private readonly List<JournalLine> lines = [];
    private IReadOnlyList<int> starts = [0];
    private string? chosen;
    private (long, long)? looked;
    private bool fromList;
    private (int? Note, string Words)? draft;

    public Journal Journal => journal;
    public bool IsOpen { get; private set; }

    /// <summary>Whether they write, and which note, or null for a new one.</summary>
    public bool IsWriting { get; private set; }
    public int? Writes => IsWriting ? draft?.Note : null;

    /// <summary>What they have written so far.</summary>
    public string Draft => draft?.Words ?? "";

    /// <summary>The letters they choose from when they have no keyboard before them.</summary>
    public LetterPad Letters { get; init; } = new();

    /// <summary>The line they are asked about, whether it shall go, or null.</summary>
    public string? Asks { get; private set; }

    /// <summary>What they read, or null while they look at the list or write.</summary>
    public Text? Text { get; private set; }

    /// <summary>Whether whoever draws it has said where its pages begin (<see cref="Breaks"/>).</summary>
    public bool IsDrawn { get; private set; }

    /// <summary>Whether what they read is a note of their own, in which they can write.</summary>
    public bool IsOwn => Text is Text open && journal.Notes.Any(note => note.Id == open.Id);

    /// <summary>Whether going back leads from what they read to the list.</summary>
    public bool IsFromList => fromList;

    public int PageCount => starts.Count;
    public int Page => Text is null ? 0 : Pages.At(starts, journal.SpotIn(Text.Id));

    /// <summary>What stands on the open page.</summary>
    public string OnPage => Text is null ? "" : Pages.Read(Text.Words, starts, Page);

    /// <summary>The list, by its headings.</summary>
    public IReadOnlyList<JournalLine> Lines => lines;

    /// <summary>The line they are on, or null in an empty one.</summary>
    public JournalLine? Line => lines.FindIndex(one => one.Id == chosen) is >= 0 and int at ? lines[at] : null;

    /// <summary>Opens the list.</summary>
    public void Open()
    {
        End();
        (IsOpen, Text, fromList, looked) = (true, null, true, null);
        Look();
    }

    /// <summary>Opens a text where they stopped the last time. It is in the journal from then on. Why it can't, or null.</summary>
    public Refusal? Open(string id)
    {
        if (journal.Find(id) is not Text text) return new(RefusalKind.Changed, "It isn't there to read any more.");
        End();
        // Whoever opens a book out of the list comes back to it, and whoever opens one on a table goes on playing.
        if (!IsOpen) fromList = false;
        (IsOpen, Text, chosen) = (true, text, id);
        // Until the page says how much fits, and for whoever has none, it is so many letters.
        (starts, IsDrawn) = (Pages.Of(text.Words), false);
        journal.Reads(id, Math.Min(journal.SpotIn(id), text.Words.Length));
        return null;
    }

    public void Close()
    {
        End();
        (IsOpen, Text) = (false, null);
    }

    /// <summary>One step back: from a question, from writing, from a text to the list it came from, and otherwise out.</summary>
    public void Back()
    {
        if (Asks is not null || IsWriting) End();
        else if (Text is not null && fromList) Open();
        else Close();
    }

    /// <summary>Takes in what has changed while it is open. Given at every update.</summary>
    public void Look()
    {
        if (!IsOpen || Text is not null || looked == (journal.Revision, journal.Maps?.Revision ?? 0)) return;
        looked = (journal.Revision, journal.Maps?.Revision ?? 0);
        int was = Math.Max(0, lines.FindIndex(one => one.Id == chosen));
        lines.Clear();
        IReadOnlyList<string> headings = journal.Rules.Headings;
        foreach (Text one in journal.Read.OrderBy(one => Place(headings, one.Under))) lines.Add(new(one.Id, one.Title, one.Under));
        foreach (Note note in journal.Notes) lines.Add(new(note.Id, First(note.Words), OwnNotes, Note: note.Number));
        foreach (MapMark mark in journal.Maps?.Marks ?? []) lines.Add(new(mark.Id, mark.Words, OnMaps, Mark: mark.Number));
        // Where the line they were on is gone they are on the next.
        if (Line is null) chosen = lines.Count == 0 ? null : lines[Math.Min(was, lines.Count - 1)].Id;
        if (Asks is string asks && !lines.Exists(one => one.Id == asks)) Asks = null;

        static int Place(IReadOnlyList<string> headings, string under)
        {
            for (int i = 0; i < headings.Count; i++) if (headings[i] == under) return i;
            return headings.Count;
        }
    }

    private static string First(string words) => words.IndexOf('\n') is > 0 and int end ? words[..end].TrimEnd() : words;

    /// <summary>So many lines down, or up when it is less than 0. It ends at the first and the last.</summary>
    public void Go(int by)
    {
        if (!IsOpen || IsWriting || Text is not null || lines.Count == 0) return;
        Asks = null;
        chosen = lines[Math.Clamp(Math.Max(0, lines.FindIndex(one => one.Id == chosen)) + by, 0, lines.Count - 1)].Id;
    }

    /// <summary>They mean that line.</summary>
    public Refusal? Choose(string id)
    {
        if (!lines.Exists(one => one.Id == id)) return Gone;
        if (chosen != id) Asks = null;
        chosen = id;
        return null;
    }

    /// <summary>Opens the line they are on, to read it.</summary>
    public Refusal? Enter()
    {
        if (!IsOpen || Text is not null || IsWriting) return null;
        if (Line is not JournalLine line) return new(RefusalKind.AgainstTheRules, "There is nothing in your journal yet.");
        return line.Mark is null ? Open(line.Id) : OnTheMap;
    }

    /// <summary>Another page. Why there is none, or null.</summary>
    public Refusal? Turn(int by)
    {
        if (Text is not Text text) return null;
        int to = Page + by;
        if (to < 0) return new(RefusalKind.AgainstTheRules, "That is the first page.");
        if (to >= starts.Count) return new(RefusalKind.AgainstTheRules, "That is the last page.");
        journal.Reads(text.Id, starts[to]);
        return null;
    }

    /// <summary>
    /// Whoever draws the text says where its pages begin, as large as the letters are now. They stay at their spot in it. False when that
    /// can't be, or isn't for what is open.
    /// </summary>
    public bool Breaks(string id, IReadOnlyList<int> where)
    {
        if (Text is not Text text || text.Id != id || !Pages.Fit(text.Words, where)) return false;
        (starts, IsDrawn) = ([.. where], true);
        return true;
    }

    /// <summary>Begins to write: in one of their notes, or a new one for null. What they began and didn't keep is still there.</summary>
    public Refusal? Write(int? number = null)
    {
        if (!IsOpen || IsWriting) return null;
        string was = "";
        if (number is int which)
        {
            if (journal.Notes.FirstOrDefault(one => one.Number == which) is not Note note) return Gone;
            was = note.Words;
        }
        if (Text is not null) Open();
        if (number is int on) chosen = $"note-{on}";
        Asks = null;
        if (draft is null || draft.Value.Note != number) draft = (number, was);
        IsWriting = true;
        return null;
    }

    /// <summary>Begins to write in the note that they are on or read.</summary>
    public Refusal? Change()
    {
        string? id = Text?.Id ?? Line?.Id;
        foreach (Note note in journal.Notes) if (note.Id == id) return Write(note.Number);
        return Text is null && Line is { Mark: not null } ? OnTheMap : new(RefusalKind.AgainstTheRules, "You can write only in your own notes.");
    }

    /// <summary>What they have written so far, from a keyboard.</summary>
    public void Type(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (IsWriting && draft is { } now) draft = (now.Note, words);
    }

    /// <summary>They press the letter that they are on (<see cref="Letters"/>).</summary>
    public void Press() => Type(Letters.Press(Draft));

    /// <summary>Keeps what they have written, and they are on that note. Why it can't, or null. After that nothing they wrote is lost.</summary>
    public Refusal? Keep()
    {
        if (!IsWriting || draft is not { } now) return null;
        if ((now.Note is int number ? journal.Change(number, now.Words) : journal.Add(now.Words)) is Refusal no) return no;
        chosen = now.Note is int kept ? $"note-{kept}" : journal.Notes[^1].Id;
        (IsWriting, draft) = (false, null);
        Look();
        return null;
    }

    /// <summary>Puts the note they are on further up or down.</summary>
    public Refusal? Shift(int by)
    {
        if (!IsOpen || IsWriting || Text is not null || Line is not JournalLine line) return null;
        if (line.Note is not int number) return new(RefusalKind.AgainstTheRules, "Only your notes can be put in another order.");
        Asks = null;
        Refusal? no = journal.Move(number, by);
        Look();
        return no;
    }

    /// <summary>Asks whether the note or mark they are on shall go, and the second time takes it out.</summary>
    public Refusal? TakeOut()
    {
        if (!IsOpen || IsWriting || Text is not null || Line is not JournalLine line) return null;
        if (line.Note is null && line.Mark is null) return new(RefusalKind.AgainstTheRules, "What you have read stays in your journal.");
        if (Asks != line.Id)
        {
            Asks = line.Id;
            return null;
        }
        Asks = null;
        Refusal? no = line.Note is int note ? journal.Remove(note) : journal.Maps!.Remove(line.Mark!.Value);
        if (no is null && line.Note is int gone && draft?.Note == gone) draft = null;
        Look();
        return no;
    }

    /// <summary>What they are asked, or "".</summary>
    public string Said => Asks is string id && lines.Find(one => one.Id == id) is { Name: string name } ? $"Take out '{name}'?" : "";

    private void End() => (Asks, IsWriting) = (null, false);

    private static Refusal OnTheMap => new(RefusalKind.AgainstTheRules, "That stands on your map, and is changed there.");
    private static Refusal Gone => new(RefusalKind.Changed, "It isn't in your journal any more.");
}
