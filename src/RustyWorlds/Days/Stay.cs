using RustyWorlds.Actors;
using RustyWorlds.Towns;

namespace RustyWorlds.Days;

/// <summary>
/// When a reason to be somewhere ends: at a moment, or with something that is named. Every reason has to say it, so that nobody waits for good because somebody forgot to send them home.
/// </summary>
/// <param name="At">The moment, or null when it isn't known.</param>
/// <param name="With">What ends it, in the game's words: "the quest is over". The line that gave the reason sees to it that this is so.</param>
public readonly record struct Ends(double? At, string? With)
{
    /// <summary>It is over at this moment, whatever happens.</summary>
    public static Ends On(double moment) => new(Real(moment), null);

    /// <summary>It is over when this is so, and at the latest at a moment, if there is one.</summary>
    public static Ends When(string cause, double? atTheLatest = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cause);
        return new(atTheLatest is double latest ? Real(latest) : null, cause);
    }

    private static double Real(double moment) => double.IsFinite(moment) ? moment : throw new ArgumentOutOfRangeException(nameof(moment), moment, "That moment never comes.");

    /// <summary>Whether the time for it is over.</summary>
    public bool Over(double moment) => At <= moment;
}

/// <summary>A place in a town that somebody would like, by what there is to do there. Which one they get is shared out (<see cref="Town"/>).</summary>
/// <param name="Town">The town.</param>
/// <param name="Choices">Where they would be there, the best first.</param>
/// <param name="Turn">Whoever has the lower one is asked first (<see cref="Seeker.Turn"/>).</param>
public sealed record InTown(string Town, IReadOnlyList<Choice> Choices, int Turn = 0);

/// <summary>What a reason says: what somebody does there, where that is, and until when.</summary>
/// <param name="Does">What they do, in the game's word: "sleeps", "goes for the guard".</param>
/// <param name="Until">When it ends.</param>
public sealed record Stay(string Does, Ends Until)
{
    /// <summary>A spot, somebody's company, or whatever directs them. Null when it is a place in a town, or where they are already.</summary>
    public Whereabouts? Where { get; init; }

    /// <summary>A place in a town.</summary>
    public InTown? InTown { get; init; }

    /// <summary>
    /// Whether the place of their usual day stays theirs meanwhile. It does for whoever is away for a while, and doesn't for the dead, so that somebody else can stand behind their counter.
    /// </summary>
    public bool KeepsPlace { get; init; } = true;
}

/// <summary>Where somebody is and why, as the list has it.</summary>
/// <param name="Reason">The name of the reason that won.</param>
/// <param name="Stay">What it says.</param>
/// <param name="Seat">The place in a town that they have for it. Null when the reason doesn't ask for one, when none was free, or while that isn't known.</param>
/// <param name="Waits">Whether it isn't known yet, because the town waits for its plan (<see cref="Town.Waits"/>).</param>
public sealed record Being(string Reason, Stay Stay, Seat? Seat, bool Waits);
