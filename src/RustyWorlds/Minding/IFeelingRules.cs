using System.Text.Json.Serialization;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;

namespace RustyWorlds.Minding;

/// <summary>What one feels about another. Liking and fear are two things: a town can hate its lord and still do as he says.</summary>
/// <param name="Liking">Above 0 they like them, below 0 they don't, in the game's own measure.</param>
/// <param name="Fear">0 or more.</param>
public readonly record struct Feeling(double Liking, double Fear)
{
    /// <summary>Both together.</summary>
    public static Feeling operator +(Feeling one, Feeling other) => new(one.Liking + other.Liking, one.Fear + other.Fear);
}

/// <summary>What something does to how somebody feels.</summary>
/// <param name="Toward">About whom: a person, a family, a town, by the name that the record of what people know has for them.</param>
/// <param name="What">What it was, in a few words that they could say: "you shot Kaya".</param>
/// <param name="Liking">How much it weighs for or against them.</param>
/// <param name="Fear">How much it frightens.</param>
/// <param name="Fades">After how long, by the game's clock, it weighs nothing any more. It gets less evenly until then. Null when it never does.</param>
public sealed record Felt(string Toward, string What, double Liking, double Fear = 0, double? Fades = null);

/// <summary>From where on somebody is a foe or a friend.</summary>
/// <param name="Foe">With so little liking, or less, they are a foe.</param>
/// <param name="Friend">With so much, or more, a friend.</param>
public readonly record struct Limits(double Foe, double Friend);

/// <summary>What a game decides about what people feel.</summary>
public interface IFeelingRules
{
    /// <summary>
    /// What it does to somebody that they know this, or null when it leaves them cold. It is asked with what they know and never with what
    /// is so. How much they mind what was done to somebody else can go by how they feel about that one (<see cref="Feelings.Of"/>), so that
    /// whoever loves the smith minds what is done to him.
    /// </summary>
    /// <param name="who">Who has learned it.</param>
    /// <param name="learned">What they know. Somebody is named in it who did it.</param>
    /// <param name="feelings">What everybody feels by now.</param>
    /// <param name="at">The moment, by the game's clock.</param>
    Felt? Feels(string who, Learned learned, Feelings feelings, double at);

    /// <summary>
    /// What somebody feels before anything has happened between the two: about those of their house, about a stranger, about one of the other
    /// side. It is always the same for the same two. Alone it makes nobody a foe or a friend, for that is what their sides are for.
    /// </summary>
    Feeling Usual(string who, string toward) => default;

    /// <summary>From where on somebody is a foe or a friend to them.</summary>
    Limits Limits(string who, string toward);

    /// <summary>So many reasons about one other are told by themselves (<see cref="Feelings.Why"/>). When there are more, the least of them are told as one.</summary>
    int Most(string who) => 5;

    /// <summary>What many small things together are called.</summary>
    /// <param name="who">Who feels it.</param>
    /// <param name="toward">About whom.</param>
    /// <param name="many">How many they are.</param>
    /// <param name="good">Whether they speak for that one.</param>
    string Melted(string who, string toward, int many, bool good) => good ? "many small kindnesses" : "many small wrongs";

    /// <summary>What the record of what people know calls a moment of the clock, for a game whose record counts in seconds and its clock in hours.</summary>
    double Moment(double at) => at;
}

/// <summary>A reason to feel something about somebody. It outlasts what they remember of the evening itself.</summary>
/// <param name="Matter">What it is about, as the record of what they know has it (<see cref="Account.Matter"/>), or a name of the game's.</param>
/// <param name="What">What it was, in a few words.</param>
/// <param name="Since">Since when they feel it, by the game's clock.</param>
/// <param name="Liking">What it weighed then.</param>
/// <param name="Fear">How much it frightened then.</param>
/// <param name="Fades">After how long it weighs nothing any more, or null.</param>
public sealed record Cause(string Matter, string What, double Since, double Liking, double Fear, double? Fades)
{
    /// <summary>How they know of it, or null when it was between the two.</summary>
    public How? How { get; init; }

    /// <summary>From whom, if they were told.</summary>
    public string? From { get; init; }

    /// <summary>By what it was settled, such as "paid for", or null. A settled one weighs nothing, and they can still speak of it.</summary>
    public string? Settled { get; init; }

    /// <summary>Of what matters it is, when many are told as one, and otherwise none. No save has such a one, for each is kept by itself.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Melted { get; init; } = [];

    /// <summary>What it weighs at a moment.</summary>
    public Feeling At(double at) => Settled is not null ? default : new(Liking * Left(at), Fear * Left(at));

    /// <summary>Whether it speaks for them. What only frightens doesn't.</summary>
    [JsonIgnore]
    public bool IsFor => Liking > 0;

    internal bool IsGone(double at) => Fades is double all && at >= Since + all;
    private double Left(double at) => Fades is not double all ? 1 : Math.Clamp(1 - (at - Since) / all, 0, 1);
}

/// <summary>All the reasons that one has to feel something about another, for a save.</summary>
public sealed record Relation(string Who, string Toward, IReadOnlyList<Cause> Causes, Attitude? Attitude);
