namespace Crossroads.Skirmish;

/// <summary>
/// What gives a soldier in a row heart and what takes it. It belongs to the kind of person, not to the battle. Where a heart wavers and breaks is the same for everybody
/// (<see cref="RustyWorlds.Actors.CourageValues"/>). A man alone in the ring goes by the ring's own numbers.
/// </summary>
/// <param name="Steady">How steady they are, from a mob at 0 to old soldiers at 1.</param>
/// <param name="Starts">What they begin with.</param>
/// <param name="Own">So much more or less somebody has by nature, so that they don't all break at once.</param>
/// <param name="Wounds">What all the wounds they can bear take from somebody who stands alone.</param>
/// <param name="Shares">What share of that nobody feels who has <see cref="Enough"/> of theirs beside them.</param>
/// <param name="Beside">What each who stands beside them gives, up to <see cref="Enough"/>.</param>
/// <param name="Loses">What it takes that one of theirs falls or runs, if they were a hundred. Of ten each takes ten times that.</param>
/// <param name="Leader">What it takes besides that their leader is gone.</param>
/// <param name="WithLeader">What it gives that their leader is near.</param>
/// <param name="Wavers">For how long they waver and give ground at least before they run, in seconds.</param>
internal readonly record struct SoldiersHeart(float Steady, float Starts, float Own, float Wounds, float Shares, float Beside, float Loses, float Leader, float WithLeader, float Wavers)
{
    /// <summary>How many beside somebody are as good as any number.</summary>
    internal const int Enough = 4;

    internal static readonly SoldiersHeart
        Mob = new(0, 30, 10, 35, .3f, 7, .5f, 12, 10, 3),
        Soldiers = new(.5f, 30, 10, 30, .5f, 10, .5f, 10, 10, 8),
        Old = new(1, 30, 10, 25, .6f, 12, .3f, 8, 10, 10);

    /// <summary>How steady they are, from a mob at 0 over soldiers in the middle to old soldiers at 1.</summary>
    internal static SoldiersHeart Of(float steady) => steady <= .5f ? Between(Mob, Soldiers, Math.Clamp(steady * 2, 0, 1)) : Between(Soldiers, Old, Math.Clamp(steady * 2 - 1, 0, 1));

    private static SoldiersHeart Between(in SoldiersHeart one, in SoldiersHeart other, float at) => new(
        float.Lerp(one.Steady, other.Steady, at), float.Lerp(one.Starts, other.Starts, at), float.Lerp(one.Own, other.Own, at), float.Lerp(one.Wounds, other.Wounds, at), float.Lerp(one.Shares, other.Shares, at),
        float.Lerp(one.Beside, other.Beside, at), float.Lerp(one.Loses, other.Loses, at), float.Lerp(one.Leader, other.Leader, at), float.Lerp(one.WithLeader, other.WithLeader, at), float.Lerp(one.Wavers, other.Wavers, at));
}
