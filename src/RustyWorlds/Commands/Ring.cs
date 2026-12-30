using RustyWorlds.Hotbars;
using RustyWorlds.Playing;

namespace RustyWorlds.Commands;

/// <summary>An open question waiting on a heading of the radial: what the prompt says and which heading the key opens straight onto.</summary>
/// <param name="Heading">Title of the heading on the ring (such as "Meeting").</param>
/// <param name="Text">Short prompt shown beside the radial key (such as "Meet the wagon or pass").</param>
public readonly record struct RadialPrompt(string Heading, string Text);

/// <summary>Parameters for an inline "Number…" picker opened from an amount ring.</summary>
public sealed record NumberPrompt(
    string Title,
    string Action,
    string? Choice,
    string Unit,
    double Least,
    double Most,
    double Start,
    bool Whole,
    Func<Asked, bool>? Minded = null,
    Func<double, Refusal?>? Run = null);

/// <summary>Live state of an open inline "Number…" picker inside <see cref="CommandRing"/>.</summary>
public sealed record NumberPick(
    string Title,
    string Unit,
    double Least,
    double Most,
    double? Value,
    bool Whole,
    bool Minded,
    string? Typed,
    string Verb = "");

/// <summary>One line of a ring: something from the list of actions, just as it would be typed, another ring, or a number picker.</summary>
/// <param name="Words">What stands there.</param>
/// <param name="Asks">What it asks for, or null when it opens another ring or a number picker.</param>
public sealed record RingLine(string Words, Asked? Asks)
{
    /// <summary>The ring that opens from here.</summary>
    public Ring? Opens { get; private init; }

    /// <summary>The inline number picker that opens from here ("Number…").</summary>
    public NumberPrompt? NumberPicker { get; private init; }

    /// <summary>Whether somebody would mind doing this (must be held on the entry; never done by letting go).</summary>
    public bool Minded { get; init; }

    /// <summary>Optional refusal override when this line knows its own reason (such as a <see cref="Handling.UseKey"/> use).</summary>
    public Func<Refusal?>? WhyNot { get; init; }

    /// <summary>Optional direct execution callback (such as <see cref="Handling.UseKey.Choose"/>) instead of the ring's default press.</summary>
    public Func<Refusal?>? Run { get; init; }

    /// <summary>Optional source index (such as into <see cref="Handling.UseKey.Shown"/>) for keeping selection in sync.</summary>
    public int? Tag { get; init; }

    /// <summary>A line that opens another ring (defaulting its words to that ring's title).</summary>
    public static RingLine To(Ring ring, string? words = null) => new(words ?? (ring ?? throw new ArgumentNullException(nameof(ring))).Title, null) { Opens = ring ?? throw new ArgumentNullException(nameof(ring)) };

    /// <summary>A line that opens an inline number picker in the centre of the ring.</summary>
    public static RingLine PickNumber(string words, NumberPrompt picker) => new(words, null) { NumberPicker = picker ?? throw new ArgumentNullException(nameof(picker)) };
}

/// <summary>
/// Some commands round a middle, the first one straight up and the others clockwise. Each keeps its direction, so that a hand always
/// finds the same there: a direction in which there is nothing stays empty.
/// </summary>
public sealed class Ring
{
    /// <summary>How many directions fit on one ring before overflow goes under "More" at the eighth place.</summary>
    public const int Places = 8;

    private readonly Func<IReadOnlyList<RingLine?>> lines;

    internal Ring(string title, Func<IReadOnlyList<RingLine?>> lines) => (Title, this.lines) = (title, lines);

    /// <summary>A ring as the game makes it, which stays like that.</summary>
    public Ring(string title, params RingLine?[] lines) : this(title, () => lines)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Length == 0) throw new ArgumentException("A ring has at least one line.", nameof(lines));
    }

    /// <summary>A ring of the player's own, which they fill as they do the hotbar (<see cref="Arranging"/>). Each of its places has a direction.</summary>
    /// <param name="title">What it is called.</param>
    /// <param name="own">Its places.</param>
    /// <param name="words">What a request is called there.</param>
    public static Ring Of(string title, Hotbar own, Func<Asked, string> words)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(words);
        return new Ring(title, () => [.. Enumerable.Range(1, own.Count).Select(place => own[place] is Asked asked ? new RingLine(words(asked), asked) : null)]);
    }

    public string Title { get; }

    /// <summary>What is said of a ring on which there is nothing.</summary>
    public string IsEmpty { get; init; } = "There is nothing on it yet.";

    /// <summary>Why an open sub-ring can no longer stay open (for example because its container was shut), or null while it stays.</summary>
    public Func<string?>? WhyGone { get; init; }

    /// <summary>Its lines as they are now, or null for a direction in which there is nothing.</summary>
    public IReadOnlyList<RingLine?> Lines => lines();
}
