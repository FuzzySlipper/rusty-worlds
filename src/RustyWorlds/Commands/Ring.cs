using RustyWorlds.Hotbars;
using RustyWorlds.Playing;

namespace RustyWorlds.Commands;

/// <summary>One line of a ring: something from the list of actions, just as it would be typed, or another ring.</summary>
/// <param name="Words">What stands there.</param>
/// <param name="Asks">What it asks for, or null when it opens another ring.</param>
public sealed record RingLine(string Words, Asked? Asks)
{
    /// <summary>The ring that opens from here.</summary>
    public Ring? Opens { get; private init; }

    /// <summary>A line that opens another ring.</summary>
    public static RingLine To(Ring ring) => new((ring ?? throw new ArgumentNullException(nameof(ring))).Title, null) { Opens = ring };
}

/// <summary>
/// Some commands round a middle, the first one straight up and the others clockwise. Each keeps its direction, so that a hand always
/// finds the same there: a direction in which there is nothing stays empty.
/// </summary>
public sealed class Ring
{
    private readonly Func<IReadOnlyList<RingLine?>> lines;

    private Ring(string title, Func<IReadOnlyList<RingLine?>> lines) => (Title, this.lines) = (title, lines);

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

    /// <summary>Its lines as they are now, or null for a direction in which there is nothing.</summary>
    public IReadOnlyList<RingLine?> Lines => lines();
}
