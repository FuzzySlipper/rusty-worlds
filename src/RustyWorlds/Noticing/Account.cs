using System.Text.Json.Serialization;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace RustyWorlds.Noticing;

/// <summary>By which way somebody came to know something.</summary>
public enum How
{
    Saw,
    Heard,
    Smelled,

    /// <summary>They touched it, or were touched.</summary>
    Felt,

    /// <summary>They came upon what was left of it, or upon something missing.</summary>
    Found,

    /// <summary>They put it together from other things they know.</summary>
    Reasoned,

    /// <summary>It stood on a board, in a letter, in a book.</summary>
    Read,

    /// <summary>Somebody told them.</summary>
    Told,
}

/// <summary>How sure somebody is of something.</summary>
public enum Sure
{
    Hardly,
    Fairly,
    Certain,
}

/// <summary>
/// What there is to say of something: what somebody who knows of it can hand on. It never says more than reached them, so
/// what they don't know is null.
/// </summary>
/// <param name="Matter">
/// What it is about, in the game's words or as a <see cref="Thing.Id"/>: "store", "player", "shot 12". Of one matter there can be
/// several accounts, and <see cref="Knowledge.GoesBy"/> says which of them somebody takes to be so.
/// One matter is one question with one answer, and a later account takes the place of an earlier one. What somebody has to compare is
/// two matters: how much was sent, and how much arrived.
/// </param>
/// <param name="What">What is said of it, in a word of the game's: "empty", "delivery", "stolen".</param>
public sealed record Account(string Matter, string What)
{
    /// <summary>Which account it is. It keeps its number however often it is told, and a changed one gets its own (<see cref="Knowledge.Retells"/>).</summary>
    public long Number { get; init; }

    /// <summary>Who it began with: whoever took it in with their own senses, or whoever made it up.</summary>
    public string Began { get; init; } = "";

    /// <summary>The <see cref="Playing.Happening.Number"/> of what it tells of, for a developer to follow. Null for what never happened, or didn't happen at one moment.</summary>
    public long? Happening { get; init; }

    /// <summary>To whom it happened and who did it, by <see cref="Thing.Id"/>, as far as that is known.</summary>
    public string? Who { get; init; }
    public string? By { get; init; }

    /// <summary>How much or how many, in whatever this kind counts in.</summary>
    public double? Much { get; init; }

    /// <summary>When it was so by the game's clock, give or take so many seconds.</summary>
    public double At { get; init; }
    public double GiveOrTake { get; init; }

    /// <summary>Where that was, and within how many metres.</summary>
    public Spot? Where { get; init; }
    public float Within { get; init; }

    public Sure Sure { get; init; } = Sure.Certain;

    /// <summary>How much of what can be known of it is in here.</summary>
    [JsonIgnore]
    internal int Tells => (Who is null ? 0 : 1) + (By is null ? 0 : 1) + (Much is null ? 0 : 1) + (Where is null ? 0 : 1);
}

/// <summary>One thing that somebody knows.</summary>
/// <param name="Account">What they can say of it.</param>
/// <param name="How">How they came to know it.</param>
/// <param name="Since">When they learned it, by the game's clock. That says nothing about when it happened.</param>
public sealed record Learned(Account Account, How How, double Since)
{
    /// <summary>From whom or out of what they have it, for what was told or read.</summary>
    public string? From { get; init; }

    /// <summary>When they last had it before them. Until then it fades no further.</summary>
    public double Fresh { get; init; } = Since;

    /// <summary>Whether they took it in themselves, rather than being told.</summary>
    [JsonIgnore]
    public bool Own => How < How.Reasoned;
}

/// <summary>What somebody takes to be so, and what they know that says otherwise.</summary>
/// <param name="Goes">What they go by, or null when they know nothing of the matter.</param>
/// <param name="Others">Everything else they know of it, the latest first.</param>
public readonly record struct Weighed(Learned? Goes, IReadOnlyList<Learned> Others);

/// <summary>Somebody who knows of a happening, below whoever they have it from.</summary>
/// <param name="Holder">Who or what that is.</param>
/// <param name="Learned">What they know of it.</param>
/// <param name="Deep">Through how many others it came to them.</param>
public readonly record struct Followed(string Holder, Learned Learned, int Deep);

/// <summary>What a save has of one who knows something.</summary>
public sealed record Knows(string Holder, IReadOnlyList<Learned> Learned);

/// <summary>What a save has of everything that anybody knows.</summary>
public sealed record KnowledgeState(long Count, IReadOnlyList<Knows> Holders);
