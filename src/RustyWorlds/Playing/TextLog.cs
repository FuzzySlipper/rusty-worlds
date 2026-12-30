namespace RustyWorlds.Playing;

/// <summary>What kind of line stands in the player's text panel. Each kind is told apart without colour alone, and a game can leave kinds out.</summary>
public enum TextKind
{
    /// <summary>What somebody said to the player.</summary>
    Speech,

    /// <summary>Something that happened in the world.</summary>
    Happened,

    /// <summary>Something the player did.</summary>
    Deed,

    /// <summary>Why something the player asked for couldn't be done.</summary>
    Refusal,

    /// <summary>A short note from the game itself, such as the opening line naming the key for help.</summary>
    Notice,

    /// <summary>A line the player typed into the panel.</summary>
    Typed,

    /// <summary>What came of a typed line.</summary>
    Answer,

    /// <summary>A remark from a script that is playing.</summary>
    Script,

    /// <summary>A developer command. Omitted by default in ordinary play.</summary>
    Developer,
}

/// <summary>One line in the player's text panel, once and in order.</summary>
/// <param name="Number">Each entry gets the next number and never repeats.</param>
/// <param name="Kind">What kind of line it is.</param>
/// <param name="Text">The text shown to the player.</param>
public sealed record TextEntry(long Number, TextKind Kind, string Text)
{
    /// <summary>Who spoke, when <see cref="Kind"/> is <see cref="TextKind.Speech"/> and the text doesn't name them itself.</summary>
    public string? Speaker { get; init; }

    /// <summary>Whether it is bad news, such as a refusal, a fault or a wrong expectation.</summary>
    public bool Wrong { get; init; }

    /// <summary>For an answer, the number of the typed line it answers, or null.</summary>
    public long? To { get; init; }
}

/// <summary>
/// One scrolling feed of everything the player reads in the lower-left text panel: speech, what happened, deeds, refusals,
/// short notices, and typed commands with their answers.
/// <para>By default it keeps the newest <see cref="DefaultKept"/> lines, leaves out <see cref="TextKind.Developer"/> lines so
/// ordinary play stays clean, and is transient rather than saved. Any game can change how much is kept, choose which kinds to
/// omit or include, and save/restore it with <see cref="Read"/> and <see cref="Restore"/> if it wants to.</para>
/// </summary>
public sealed class TextLog
{
    /// <summary>How many lines are kept by default.</summary>
    public const int DefaultKept = 300;

    private readonly List<TextEntry> entries = [];
    private readonly HashSet<TextKind> omitted = [TextKind.Developer];
    private readonly int kept;

    /// <param name="kept">How many lines to keep before the oldest drops off.</param>
    public TextLog(int kept = DefaultKept)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(kept, 1);
        this.kept = kept;
    }

    /// <summary>How many lines are kept at most.</summary>
    public int Kept => kept;

    /// <summary>How many lines are kept right now.</summary>
    public int Count => entries.Count;

    /// <summary>The number of the newest entry, or 0 before any has been added.</summary>
    public long Last { get; private set; }

    /// <summary>Goes up whenever the log is cleared or restored, so a page knows to start its view afresh.</summary>
    public int Generation { get; private set; }

    /// <summary>Whether lines of this kind are kept and shown.</summary>
    public bool Shows(TextKind kind) => !omitted.Contains(kind);

    /// <summary>Leaves these kinds out from now on.</summary>
    public void Omit(params ReadOnlySpan<TextKind> kinds)
    {
        foreach (TextKind kind in kinds) omitted.Add(kind);
    }

    /// <summary>Includes these kinds from now on (for example <see cref="TextKind.Developer"/>).</summary>
    public void Include(params ReadOnlySpan<TextKind> kinds)
    {
        foreach (TextKind kind in kinds) omitted.Remove(kind);
    }

    /// <summary>Adds a line if its kind is shown and its text isn't empty. Returns the number of the new entry, or <see cref="Last"/> if skipped.</summary>
    public long Add(TextKind kind, string text, string? speaker = null, bool wrong = false, long? to = null)
    {
        if (string.IsNullOrWhiteSpace(text) || !Shows(kind)) return Last;
        if (entries.Count == kept) entries.RemoveAt(0);
        TextEntry entry = new(++Last, kind, text.Trim())
        {
            Speaker = string.IsNullOrWhiteSpace(speaker) ? null : speaker.Trim(),
            Wrong = wrong || kind == TextKind.Refusal,
            To = to,
        };
        entries.Add(entry);
        return entry.Number;
    }

    /// <summary>Appends every kept entry newer than <paramref name="number"/> into <paramref name="into"/>, at most <paramref name="atMost"/>.</summary>
    public void Since(long number, List<TextEntry> into, int atMost = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (number >= Last || entries.Count == 0 || atMost <= 0) return;
        for (int i = 0; i < entries.Count && into.Count < atMost; i++)
            if (entries[i].Number > number) into.Add(entries[i]);
    }

    /// <summary>Empties the log, as when starting a new scene.</summary>
    public void Clear()
    {
        entries.Clear();
        Generation++;
    }

    /// <summary>Plain snapshot for a game that chooses to keep its text log in a save.</summary>
    public IReadOnlyList<TextEntry> Read() => [.. entries];

    /// <summary>Restores a saved snapshot, keeping at most <see cref="Kept"/> newest entries of shown kinds.</summary>
    public void Restore(IEnumerable<TextEntry> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        entries.Clear();
        long max = Last;
        foreach (TextEntry one in saved)
        {
            if (string.IsNullOrWhiteSpace(one.Text) || !Shows(one.Kind)) continue;
            if (entries.Count == kept) entries.RemoveAt(0);
            entries.Add(one);
            if (one.Number > max) max = one.Number;
        }
        Last = max;
        Generation++;
    }
}
