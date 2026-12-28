using RustyWorlds.Noticing;

namespace RustyWorlds.Telling;

/// <summary>How something gets about in a place: slowly at first, then fast, and the last hear of it late.</summary>
/// <param name="Half">After how long half of those have heard who will ever hear of it, by the game's clock.</param>
/// <param name="Most">What share of the people there will ever hear of it, above 0 and up to 1.</param>
/// <param name="Lasts">For how long they talk about it there. After that nobody hears of it any more, and whoever is only a number knows nothing of it.</param>
public readonly record struct Spread(double Half, double Most, double Lasts);

/// <summary>What a game decides about the talk of a place.</summary>
public interface IRumourRules
{
    /// <summary>How something gets about there. It is asked once, when the place comes to hear of it.</summary>
    /// <param name="place">The place, by the name that the record of what people know has for it.</param>
    /// <param name="learned">What is said there, and from whom they have it.</param>
    Spread Spreads(string place, Learned learned);

    /// <summary>
    /// Whom of that place it concerns: kin and friends of those in it, and whoever holds a post that has to do with it. They are told by name, so they hear of it for certain, before half of the others have and while it is still talked about. Each is somebody
    /// from then on. That should be a few, and it has to be the same whenever it is asked.
    /// </summary>
    IEnumerable<string> Concerns(string place, Learned learned) => [];

    /// <summary>What the record of what people know calls a moment of the clock, for a game whose record counts in seconds and its clock in hours.</summary>
    double Moment(double at) => at;
}

/// <summary>Something that is said in a place.</summary>
/// <param name="Place">Where.</param>
/// <param name="Learned">What the place knows of it, and from whom.</param>
/// <param name="At">Since when, by the game's clock.</param>
/// <param name="Spread">How it gets about.</param>
/// <param name="Concerns">Whom it concerns.</param>
public sealed record Rumour(string Place, Learned Learned, double At, Spread Spread, IReadOnlyList<string> Concerns)
{
    internal bool IsOver(double at) => at >= At + Spread.Lasts;
}

/// <summary>Somebody who has come out of the number.</summary>
/// <param name="Who">Their name in the record of what people know.</param>
/// <param name="Place">Where they belong.</param>
/// <param name="Until">Up to when they have heard what is said there.</param>
public sealed record OutOfMany(string Who, string Place, double Until);

/// <summary>What a save has of the talk of all places.</summary>
public sealed record RumourState(IReadOnlyList<Rumour> Said, IReadOnlyList<OutOfMany> People);
