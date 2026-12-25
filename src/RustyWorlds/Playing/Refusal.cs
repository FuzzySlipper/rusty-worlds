namespace RustyWorlds.Playing;

/// <summary>Of what kind a refusal is. The first three are faults of the words, and the rest belong to the game.</summary>
public enum RefusalKind
{
    /// <summary>There is no such action, or it isn't asked for in this way.</summary>
    NoSuchCommand,

    /// <summary>The player knows of nothing here by that name, or doesn't see it now.</summary>
    NothingByThatName,

    /// <summary>The word fits more than one.</summary>
    WhichOne,

    TooFar,
    AgainstTheRules,

    /// <summary>Not yet: they are still at something else.</summary>
    NotReady,

    /// <summary>The world is held: it is paused, or the game has asked the player something and goes on once they answer.</summary>
    QuestionWaiting,

    /// <summary>What they were told they would do has gone or changed since, and nothing else is done in its place.</summary>
    Changed,
}

/// <summary>Why something asked for wasn't done. Nothing has changed and no time has passed.</summary>
/// <param name="Kind">Of what kind it is.</param>
/// <param name="Why">The reason, in a sentence for the player.</param>
public sealed record Refusal(RefusalKind Kind, string Why)
{
    /// <summary>What they may have meant, or can say instead.</summary>
    public IReadOnlyList<string> Meant { get; init; } = [];

    /// <summary>Whether it was the words that were wrong, and not that the game wouldn't have it.</summary>
    public bool OfTheWords => Kind <= RefusalKind.WhichOne;
}
