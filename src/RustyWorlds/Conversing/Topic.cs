using RustyWorlds.Handling;

namespace RustyWorlds.Conversing;

/// <summary>Somebody is spoken to.</summary>
/// <param name="Who">Whom one speaks to, by the name that the record of what people know has for them.</param>
/// <param name="By">Who speaks to them.</param>
/// <param name="At">Now, by the game's clock.</param>
public readonly record struct Spoken(string Who, string By, double At);

/// <summary>What somebody answers.</summary>
/// <param name="Words">In the game's words.</param>
public sealed record Reply(string Words)
{
    /// <summary>Whether they leave something out on purpose, and it shows.</summary>
    public bool KeepsBack { get; init; }

    /// <summary>Whether they have no more to say after this.</summary>
    public bool Ends { get; init; }

    public static implicit operator Reply(string words) => new(words);
}

/// <summary>Something one can ask or say, as a use is something one can do with a thing.</summary>
/// <param name="Verb">What it is called by whoever types, and in the list of what one can do.</param>
/// <param name="Words">How it stands in that list, or null when there is nothing of the kind to ask or say now.</param>
/// <param name="Answer">
/// What comes of it: the answer, and whatever else the game has happen by it, such as that the hearer knows it from then on. The same question
/// gets the same answer as long as they know and feel the same, so throw no dice for it that don't always fall the same for the two.
/// </param>
public sealed record Topic(Verb Verb, Func<Spoken, string?> Words, Func<Spoken, Reply> Answer)
{
    /// <summary>Why it can't be asked or said now, in a sentence, or null when it can.</summary>
    public Func<Spoken, string?>? WhyNot { get; init; }

    /// <summary>The name of what one has to have asked first in the same conversation, or null. "Who told you?" comes after "What do you know of it?"</summary>
    public string? After { get; init; }

    /// <summary>Why not, as long as that hasn't been asked.</summary>
    public string First { get; init; } = "You haven't talked about that yet.";
}

/// <summary>What a game decides about conversations.</summary>
public interface IConversationRules
{
    /// <summary>
    /// What somebody says to this instead of an answer, or null when they let themselves be asked: they are in a hurry, afraid, or want nothing
    /// to do with whoever asks.
    /// </summary>
    Reply? Refuses(Spoken spoken, Topic topic) => null;

    /// <summary>After how long without a word, by the game's clock, a conversation is over.</summary>
    double Lasts { get; }
}

/// <summary>Something that was asked or said, and what came of it.</summary>
/// <param name="Who">Who was asked.</param>
/// <param name="By">Who asked.</param>
/// <param name="Topic">The name of what it was.</param>
/// <param name="At">When.</param>
/// <param name="Words">What they answered.</param>
/// <param name="KeepsBack">Whether they left something out on purpose.</param>
/// <param name="Refused">Whether they wouldn't be asked.</param>
/// <param name="IsLast">Whether the conversation was over with it.</param>
/// <param name="Conversation">Which of their conversations it was, counted from 1.</param>
public sealed record Said(string Who, string By, string Topic, double At, string Words, bool KeepsBack, bool Refused, bool IsLast, int Conversation);
