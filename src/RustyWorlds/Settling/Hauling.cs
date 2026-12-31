namespace RustyWorlds.Settling;

/// <summary>What somebody is at who carries things from one place to another.</summary>
public enum Hauls { Nothing, Comes, TakesUp, Carries, PutsDown }

/// <summary>How a load is taken up and put down.</summary>
/// <param name="TakesUp">How long it takes to take it up, in seconds,</param>
/// <param name="PutsDown">and to put it down.</param>
/// <param name="Holds">The part of taking it up after which it is in their hands,</param>
/// <param name="LetsGo">and the part of putting it down after which it isn't any more.</param>
public readonly record struct Load(float TakesUp, float PutsDown, float Holds = .5f, float LetsGo = .5f);

/// <summary>
/// Somebody who fetches a crate, a sack or a bucket, carries it somewhere and puts it down. The game says in every step whether they are to do so and whether they stand where they have
/// to, and this says what they are at. It walks nobody: the game has them go to whichever of the two places <see cref="Stage"/> says. Nobody breaks off with a load
/// half taken up, and whoever has one brings it to its place first, whatever else they are wanted for. It is the game's to keep, and so is how many loads there are and where each of them lies.
/// </summary>
public struct Hauling
{
    /// <summary>What they are at. They go to where the load lies while they <see cref="Hauls.Comes"/>, and to where it belongs while they <see cref="Hauls.Carries"/>.</summary>
    public Hauls Stage { get; private set; }

    /// <summary>How far along they are in taking it up or putting it down, from 0 to 1.</summary>
    public float Into { get; private set; }

    /// <summary>Whether they have to go somewhere now.</summary>
    public readonly bool Walks => Stage is Hauls.Comes or Hauls.Carries;

    /// <summary>Whether the load is in their hands. Until then it lies where it lay, and afterwards where it belongs.</summary>
    /// <param name="load">How it is taken up and put down.</param>
    public readonly bool Has(in Load load) => Stage switch
    {
        Hauls.TakesUp => Into >= load.Holds,
        Hauls.Carries => true,
        Hauls.PutsDown => Into < load.LetsGo,
        _ => false,
    };

    /// <summary>Whether they can't be called away: they take it up, have it or put it down.</summary>
    public readonly bool IsBusy => Stage is Hauls.TakesUp or Hauls.Carries or Hauls.PutsDown;

    /// <summary>They are so far at once: when a save is gone on from, or somebody who has a load falls and lets go of it.</summary>
    /// <param name="stage">What they are at.</param>
    /// <param name="into">How far along, for one who takes it up or puts it down.</param>
    public void Put(Hauls stage, float into = 0) => (Stage, Into) = (stage, stage is Hauls.TakesUp or Hauls.PutsDown ? Math.Clamp(into, 0, 1) : 0);

    /// <param name="load">How it is taken up and put down.</param>
    /// <param name="wants">Whether there is a load for them to fetch, and they are to do it now.</param>
    /// <param name="ready">Whether they stand where they have to go now, turned as they have to be.</param>
    /// <param name="kept">Whether something keeps them from it for now, such as somebody who speaks to them. What they have begun they do to its end, and then they wait.</param>
    /// <param name="seconds">How long after the time before.</param>
    /// <returns>Whether they have put a load down in this step.</returns>
    public bool Step(in Load load, bool wants, bool ready, bool kept, float seconds)
    {
        if (Stage == Hauls.Nothing && wants && !kept) Stage = Hauls.Comes;
        if (Stage == Hauls.Comes && !wants) Stage = Hauls.Nothing;
        if (Walks && ready && !kept) (Stage, Into) = (Stage == Hauls.Comes ? Hauls.TakesUp : Hauls.PutsDown, 0);
        if (Stage is not (Hauls.TakesUp or Hauls.PutsDown)) return false;
        Into += seconds / (Stage == Hauls.TakesUp ? load.TakesUp : load.PutsDown);
        if (Into < 1) return false;
        bool isPutDown = Stage == Hauls.PutsDown;
        (Stage, Into) = (isPutDown ? Hauls.Nothing : Hauls.Carries, 0);
        return isPutDown;
    }
}
