using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Noticing;

namespace RustyWorlds.Answering;

/// <summary>
/// Somebody who knows of something and has to decide what they do about it. Nothing is in here that they couldn't know: not what is true, only what they take to be so.
/// </summary>
/// <param name="Who">Who it is.</param>
/// <param name="Learned">What they know of it at this moment, and from where.</param>
/// <param name="At">The moment, by the game's clock.</param>
/// <param name="Others">What others do about the same, as far as they can see it (<see cref="IResponseRules.Sees"/>), in the order in which those decided.</param>
public sealed record Concern(ActorId Who, Learned Learned, double At, IReadOnlyList<Responded> Others)
{
    /// <summary>How many others are at one of the responses, or have done it.</summary>
    public int Doing(string response) => Others.Count(other => other.Response == response);
}

/// <summary>
/// One thing that somebody can do about something they have learned: look, run in, help, go for the guard. The game has a list of them, and says what each is worth to whom.
/// </summary>
/// <param name="Name">The game's word for it, which no other on the list has: "goes for the guard".</param>
/// <param name="Weighs">
/// How likely it is beside the others on the list, for whoever is concerned. 0 is never. If one weighs 3 and one 1, the first is chosen three times out of four. It has to give the same answer each
/// time it is asked about the same.
/// </param>
/// <param name="Does">Where they are for it, what they do there, and until when. Null when they let it be and go on with their day.</param>
public sealed record Response(string Name, Func<Concern, double> Weighs, Func<Concern, Stay?> Does)
{
    /// <summary>How many it takes. When somebody sees that so many are at it already, they do something else. Null is any number.</summary>
    public int? Takes { get; init; }
}

/// <summary>What one of the responses was worth to somebody when they decided.</summary>
/// <param name="Response">Which one.</param>
/// <param name="Weight">What it weighed. 0 when it didn't suit them.</param>
/// <param name="Enough">Whether it suited them, and they saw that enough others were at it.</param>
public readonly record struct Option(string Response, double Weight, bool Enough);

/// <summary>What somebody has decided to do about something, and why. A save has it as it is here.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Matter">What it is about (<see cref="Account.Matter"/>).</param>
/// <param name="Response">The name of what they do, or null when nothing suited them.</param>
/// <param name="At">When they decided.</param>
/// <param name="By">What they went by. Whoever is asked about it later may know better by then.</param>
/// <param name="Options">What each response on the list was worth to them.</param>
public sealed record Responded(ActorId Who, string Matter, string? Response, double At, Learned By, IReadOnlyList<Option> Options)
{
    /// <summary>How often they have decided about this before. Each time has its own dice.</summary>
    public int Before { get; init; }

    /// <summary>What the dice said, from 0 to 1.</summary>
    public double Dice { get; init; }

    /// <summary>What all that were open to them weighed together.</summary>
    internal double All => Options.Where(one => !one.Enough).Sum(one => one.Weight);
}

/// <summary>Somebody who has learned of something and hasn't got over the fright yet.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Matter">What it is about.</param>
/// <param name="At">When they will decide. Until then they go on with what they are at.</param>
/// <param name="Before">How often they have decided about it before.</param>
public sealed record Deciding(ActorId Who, string Matter, double At, int Before);

/// <summary>What a save has of all of it. Where somebody is for it is in <see cref="SetOut"/>'s part, and what they know in the <see cref="Knowledge"/>'s.</summary>
public sealed record ResponsesState(IReadOnlyList<Deciding> Deciding, IReadOnlyList<Responded> Responded);

/// <summary>What a game says of how its people take things.</summary>
public interface IResponseRules
{
    /// <summary>What somebody takes to be so of a matter, or null when they know nothing of it any more (<see cref="Knowledge.GoesBy"/>). It is asked when they decide, so they go by whatever they have learned until then.</summary>
    Learned? Knows(ActorId who, string matter, double at);

    /// <summary>Between which two lengths of time somebody needs to get over the fright. Which one it is, is their own and the matter's.</summary>
    (double Least, double Most) Fright(ActorId who, Learned learned);

    /// <summary>Whether somebody can know what another does about it: they see them run. Left alone everybody sees everybody.</summary>
    bool Sees(ActorId who, Responded other, double at) => true;

    /// <summary>Whether somebody who has decided already thinks it over again, because they have learned more: a bang was all they had heard, and now they are told that somebody lies there. Left alone nobody does.</summary>
    bool Again(ActorId who, Learned learned, Responded was) => false;

    /// <summary>For how long it counts who has done what about a matter, from when they decided. After that nobody can say any more why they did it, and whoever hears of it then takes it as new.</summary>
    double Lasts(string matter);
}
