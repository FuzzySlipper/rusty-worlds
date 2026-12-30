namespace RustyWorlds.Lasting;

/// <summary>How much of a part is left, from all of it to nothing. What each lets through and still holds is the game's to say (<see cref="ISiteRules.Is"/>).</summary>
public enum Left
{
    Whole,
    Damaged,

    /// <summary>There is a hole through it.</summary>
    Through,
    Gone,
}

/// <summary>
/// One part of a site, as large as what one would talk about: the stair, the door, half of the roof. The game knows which cubes belong to it.
/// </summary>
/// <param name="Name">The game's word for it, which no other part of the site has.</param>
public sealed record PartPlan(string Name)
{
    /// <summary>
    /// What holds it up. It needs every one of these: when one is gone, so is this, at the same moment, near and far. What should stand on either of two
    /// is better two parts.
    /// </summary>
    public IReadOnlyList<string> RestsOn { get; init; } = [];

    /// <summary>Where something that spreads can go from here. Nothing goes there by itself.</summary>
    public IReadOnlyList<string> SpreadsTo { get; init; } = [];

    /// <summary>What others want to know of it, by the game's words, such as whether a wagon can get through. They are told when an answer changes (<see cref="ISiteRules.Answers"/>).</summary>
    public IReadOnlyList<string> Asked { get; init; } = [];
}

/// <summary>A house, a gate, a bridge or a stretch of wall, and its parts.</summary>
/// <param name="Name">The game's word for it, which no other site has.</param>
/// <param name="Parts">Its parts. Those that hold others up come before them.</param>
public sealed record SitePlan(string Name, params IReadOnlyList<PartPlan> Parts);

/// <summary>What the game knows of its sites.</summary>
public interface ISiteRules
{
    /// <summary>The answer to a question about a part as it is now (<see cref="PartPlan.Asked"/>): can a wagon get through, is there still a bed.</summary>
    bool Is(SitePart part, string asked);

    /// <summary>
    /// A part is another now, at this moment of the clock: hit, burnt through, mended, or gone because what held it up is. If the site is near, this is where its cubes
    /// are made so.
    /// </summary>
    /// <param name="part">Which, as it is now.</param>
    /// <param name="was">What was left of it before.</param>
    /// <param name="moment">When.</param>
    void Changed(SitePart part, Left was, double moment);

    /// <summary>An answer has changed, at this moment of the clock. Whoever waits for it can go on, however far away they are.</summary>
    void Answers(SitePart part, string asked, bool now, double moment);
}

/// <summary>What goes on finer near the player than on the clock's list, such as a fire that burns cube by cube.</summary>
public interface INearSites
{
    /// <summary>The site has come near. From now on this goes on with these, and the clock's list leaves them alone.</summary>
    void Takes(Site site, IReadOnlyList<Ongoing> ongoing);

    /// <summary>
    /// How far all of that has come by now, for the list to go on with or for a save. Asking changes nothing: what goes on near the player goes on as if nobody had asked.
    /// Whatever it has done to a part by then and hasn't told, it tells now, with <see cref="Sites.Saw"/>. Otherwise a wall that fell in the last moment would stand again.
    /// </summary>
    IReadOnlyList<NearState> Reads(Site site);

    /// <summary>The site is near no more, and the list has what was read of it.</summary>
    void Leaves(Site site);
}

/// <summary>How far something near the player has come.</summary>
/// <param name="Part">The part it goes on with.</param>
/// <param name="What">Its kind.</param>
/// <param name="Since">Since when. For what was on the list as the site came near it is what the list said: by that it is known to be the same.</param>
/// <param name="Next">When it would go on with nobody near.</param>
/// <param name="Much">The game's own number for how far it has come.</param>
/// <param name="Times">How often it has gone on.</param>
public readonly record struct NearState(string Part, string What, double Since, double Next, double Much = 0, int Times = 0);
