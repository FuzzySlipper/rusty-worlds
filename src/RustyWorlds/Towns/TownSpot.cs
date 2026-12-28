using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Towns;

/// <summary>What there is over somebody's head. In light rain nobody leaves a spot that has a roof.</summary>
public enum Cover { None, Roof, Indoors }

/// <summary>
/// A place for one person: a chair, the keeper's side of the counter, the bench at the well. Where a counter has room for two, there are two of
/// these. For a bed it is where one gets out of it. It is good for one thing, because two people may come for two things at once.
/// </summary>
/// <param name="Name">The game's word for it, which no other spot of the building has.</param>
/// <param name="For">What it is good for, and for whom.</param>
/// <param name="At">Where one stands, in the coordinates of the place it names, and which way one looks.</param>
/// <param name="Cover">What there is overhead.</param>
/// <param name="Size">How much room it needs, for one that isn't for a person on foot, such as a wagon's.</param>
public sealed record TownSpot(string Name, GoodFor For, Spot At, Cover Cover = Cover.None, BodySize? Size = null)
{
    /// <summary>Where one sits or lies who has come here, or null where one stands.</summary>
    public Rest? Rest { get; init; }
}
