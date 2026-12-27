using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>
/// Where a game's towns come from: old data, a seed, or a list somebody wrote by hand. Whoever asks about a town can't tell. It answers in three
/// steps, and each is only asked for when somebody needs it. The answers are kept, so it says the same each time, until the game says that it doesn't
/// (<see cref="MadeAnew"/>).
/// </summary>
public interface ITownSource
{
    /// <summary>
    /// Which buildings a town has, and what each is good for. It is asked about any town in the world, a thousand at once, so nothing is
    /// loaded for it.
    /// </summary>
    IReadOnlyList<Building> Buildings(string town);

    /// <summary>Where they stand, with their doors, the streets and the ways in. This may take longer.</summary>
    TownPlan Plan(string town);

    /// <summary>
    /// The spots in a building, or in the open air of the town, in the order in which they are taken: the counter first. Null while that
    /// can't be said yet, such as for a house that isn't loaded.
    /// <para>If the game has said that the building is good for less than it was, these are the spots that are left.</para>
    /// </summary>
    IReadOnlyList<TownSpot>? Spots(string town, int building);
}

/// <summary>What a game decides about its towns, and what it is told.</summary>
public interface ITownRules
{
    /// <summary>
    /// Whether this person may use a building for this at that hour: not a stranger's bed, nor a shop that has closed. It goes by what is saved, or somebody has another place after loading.
    /// </summary>
    bool MayUse(ActorId who, Town town, Building building, GoodFor what, double at) => true;

    /// <summary>Something in a town isn't as it was. Those who were counting on it are told right after this, each by themselves.</summary>
    void Changed(Town town, TownChange change) { }

    /// <summary>Somebody relied on a street or a way in (<see cref="Town.Rely"/>), and it has changed.</summary>
    void ReliedOn(ActorId who, Town town, TownChange change) { }

    /// <summary>
    /// Somebody's place isn't theirs any more, in the middle of a part of the day. They have the next one on their list instead, or none if
    /// nothing on it is free.
    /// </summary>
    void Moved(ActorId who, Town town, Seat was, Seat? now) { }
}

/// <summary>Looks whether a spot is as the game has said, once there is ground to look at.</summary>
public interface ISpotCheck
{
    /// <summary>Whether the ground at a spot is there to be looked at.</summary>
    bool IsReady(in Spot at);

    /// <summary>
    /// The spot itself if one can stand there, or the nearest one close by where one can, turned to something open. Null when there is none.
    /// </summary>
    /// <param name="spot">What the game has named.</param>
    /// <param name="mayMoveTo">Whether it may be moved to a point. It may not where it would come too near to another spot.</param>
    Spot? Check(TownSpot spot, Func<Spot, bool> mayMoveTo);
}
