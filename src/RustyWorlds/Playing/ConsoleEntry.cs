namespace RustyWorlds.Playing;

public enum EntryKind
{
    /// <summary>A line somebody typed.</summary>
    Typed,

    /// <summary>What came of a line.</summary>
    Answer,

    /// <summary>Something that happened, told as it did.</summary>
    Told,

    /// <summary>Something about the script that is played.</summary>
    Script,

    /// <summary>A developer's command, which no player has.</summary>
    Developer,
}

/// <summary>One thing the console has to say, once and in order.</summary>
/// <param name="Number">Each has the next one, and none ever comes again.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Says">The whole of it in words.</param>
public sealed record ConsoleEntry(long Number, EntryKind Kind, string Says)
{
    /// <summary>For an answer, the number of the line it answers, or null for a line of a script.</summary>
    public long? To { get; init; }

    /// <summary>Whether it is no good news: a line that was refused, a script that isn't as it says, or a fault the game noticed. Null when it is none of these.</summary>
    public bool? Wrong { get; init; }
}

/// <summary>How a script is played where somebody watches.</summary>
public sealed record ScriptPace
{
    /// <summary>How many steps there are at once where there would be one, up to the moment that matters. They stay ordinary steps, so it comes out the same.</summary>
    public int Fast { get; init; } = 20;

    /// <summary>
    /// The moment that matters: "mark 2", the number of a line, "start" or "end". Left out, it is the last mark, or the start in a
    /// script without marks.
    /// </summary>
    public string? Until { get; init; }

    /// <summary>How fast it goes from there on. 1 is as fast as the clock on the wall, and it can't be faster.</summary>
    public double Then { get; init; } = 1;

    /// <summary>Whether it rests at each mark until it is told to go on, so that somebody can take a picture.</summary>
    public bool RestsAtMarks { get; init; }
}

/// <summary>Where a script that is played now is.</summary>
/// <param name="Line">The number of the line that was typed last.</param>
/// <param name="Says">What it says.</param>
/// <param name="Of">How many lines it has.</param>
/// <param name="Speed">How many times as fast as the clock on the wall it goes.</param>
public sealed record ScriptState(int Line, string Says, int Of, double Speed)
{
    /// <summary>Why it rests, or null while it goes on, and which mark it rests at if it is one.</summary>
    public string? Rests { get; init; }
    public int? Mark { get; init; }

    /// <summary>How many things weren't as it says so far.</summary>
    public int Wrong { get; init; }
}

/// <summary>How a script ended.</summary>
/// <param name="Whole">Whether it was played to its last line.</param>
/// <param name="Wrong">How many things weren't as it says up to there.</param>
public sealed record ScriptEnd(bool Whole, int Wrong);

/// <summary>How the console stands, and what is new in it.</summary>
/// <param name="Open">Whether it is open.</param>
/// <param name="AtTheLine">Whether the keys belong to the line and not to the game.</param>
/// <param name="Last">The number of the newest entry. Asked for what came after it, the console says only what is new.</param>
/// <param name="Entries">The entries asked for, in order.</param>
public sealed record ConsoleState(bool Open, bool AtTheLine, long Last, IReadOnlyList<ConsoleEntry> Entries)
{
    /// <summary>What was typed for what goes on now, or null.</summary>
    public string? Doing { get; init; }

    /// <summary>Whether the world waits for the player, what holds it, and what keeps the player from acting.</summary>
    public bool Waits { get; init; }
    public string? HeldBy { get; init; }
    public string? Busy { get; init; }
    public bool Loads { get; init; }

    /// <summary>How many seconds have been played in this scene, which is how one can tell from outside that anything goes on.</summary>
    public double Played { get; init; }

    /// <summary>The script that is played now, or null, and then how the last one ended.</summary>
    public ScriptState? Script { get; init; }
    public ScriptEnd? Ended { get; init; }
}
