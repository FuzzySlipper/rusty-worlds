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

    /// <summary>
    /// Where they stand, with their doors, the streets and the ways in. If that takes long, begin with it when you are first asked and answer null, for not yet. As long as
    /// somebody waits for it you are asked again in every step.
    /// </summary>
    TownPlan? Plan(string town);

    /// <summary>
    /// Where a building stands of which this was said, or null when it stands nowhere. It is asked for those only, once the plan is in, and usually it is where the plan has it.
    /// <para>Go by the change and the plan that you are given, and not by how the building is now: by then you may have said something else of it, or made the town anew, and somebody may still wait who
    /// asked before that. So a house that is somewhere else afterwards says so in the change, such as by its <see cref="BuildingChange.Kind"/>.</para>
    /// </summary>
    /// <param name="town">The town.</param>
    /// <param name="change">What was said of the building.</param>
    /// <param name="plan">The town's plan, as <see cref="Plan"/> has given it.</param>
    Site? SiteOf(string town, BuildingChange change, TownPlan plan) => plan.SiteOf(change.Number);

    /// <summary>
    /// The spots in a building, or in the open air of the town, in the order in which they are taken: the counter first. Null while that
    /// can't be said yet, such as for a house that isn't loaded.
    /// <para>They are as the building is now: once the game has said that it differs, these are the spots that it has left, or has got.</para>
    /// </summary>
    IReadOnlyList<TownSpot>? Spots(string town, int building);
}

/// <summary>What a game decides about its towns, and what it is told.</summary>
public interface ITownRules
{
    /// <summary>
    /// Whether this person may use a building for this at that hour: not a stranger's bed, nor a shop that has closed. It goes by what is saved, or somebody has another place after loading.
    /// <para>It is asked while the places are being shared out. So it can't ask what is free or say anything of a town itself, and that throws.</para>
    /// </summary>
    bool MayUse(ActorId who, Town town, Building building, GoodFor what, double at) => true;

    /// <summary>Something in a town isn't as it was. Those who were counting on it are told right after this, each by themselves.</summary>
    void Changed(Town town, TownChange change) { }

    /// <summary>Somebody relied on a street or a way in (<see cref="Town.Rely"/>), and it has changed.</summary>
    void ReliedOn(ActorId who, Town town, TownChange change) { }

    /// <summary>
    /// The places have been shared out for a part of the day (<see cref="Town.Share"/>), and from now on everybody has theirs. Usually that is at once. It is later when the town's plan wasn't in, or in a very large town.
    /// </summary>
    void Shared(Town town) { }

    /// <summary>
    /// Somebody's place has changed in the middle of a part of the day, because something in the town has. They have the next one on their list instead, or none if nothing on it is
    /// free. Whoever had to wait after they asked (<see cref="Town.Ask"/>) is told too, also when nothing was free. Then both are the same.
    /// </summary>
    void Moved(ActorId who, Town town, Seat? was, Seat? now) { }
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
