using System.Globalization;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>What is left of something that was broken.</summary>
public enum Leaves
{
    /// <summary>It hangs open for good.</summary>
    Open,

    /// <summary>It is gone.</summary>
    Nothing,
}

/// <summary>
/// The part of a thing that can be broken, by somebody who goes at it with whatever they have or by a blow or a spell of the
/// game's (<see cref="Hit"/>, from <see cref="IStrikeRules.Struck"/>). The game says what each blow does, so it wears down little by little or gives way by chance.
/// </summary>
/// <param name="things">Where the thing is.</param>
/// <param name="use">One blow at it: in what words, how long it takes and how far off it is heard.</param>
/// <param name="blow">What a blow by whoever asks does, as a share of what it takes to break it: nothing when it holds, and 1 when it gives way at once.</param>
/// <param name="leaves">What is left of it.</param>
public sealed class Breaks(Things things, Use use, Func<Asking, float> blow, Leaves leaves = Leaves.Open) : IOffersUses, IKeeps, IShows, IStands
{
    private Usable its;

    /// <summary>How far it is broken, from 0 to 1.</summary>
    public float Worn { get; private set; }

    /// <summary>What is said when a blow has done nothing.</summary>
    public string Holds { get; init; } = "It holds.";

    public string Part => "worn";
    public IReadOnlyList<Verb> Verbs { get; } = [use.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        // Nobody breaks down what stands open or opens for them, and what is broken can't be broken again.
        if (Worn < 1 && (!asking.Of.Actor.Has<Openable>() || asking.WhyShut() is not null)) uses.Add(use);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        float share = blow(asking);
        if (share <= 0) return Holds;
        Hit(share, asking.Who);
        return null;
    }

    /// <summary>Something has struck it. True when that broke it.</summary>
    /// <param name="share">What that does to it, as a share of all it takes.</param>
    /// <param name="by">Who struck it. The history of anything in it that is followed says so (<see cref="Histories"/>).</param>
    public bool Hit(float share, ActorId? by = null)
    {
        if (Worn >= 1 || !(share > 0)) return false;
        // Ten blows of a tenth are the whole of it, whatever the last digit says.
        Worn = Worn + share > .9999f ? 1 : Worn + share;
        if (Worn < 1) return false;
        if (its.Actor.TryGet(out Bar? bar)) bar.Break();
        if (leaves == Leaves.Nothing || !its.Actor.TryGet(out Openable? door)) things.Remove(its.Id, new(Became.BrokenToPieces, by));
        else door.Open(forGood: true);
        return true;
    }

    void IStands.Stood(in Usable thing) => its = thing;
    void IStands.Gone() { }

    public void Show(List<Fact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (Worn > 0) facts.Add(new Fact("worn", Worn >= 1 ? "broken" : "damaged", Worn >= 1 ? "broken" : "damaged"));
    }

    public string? Read() => Worn > 0 ? Worn.ToString("R", CultureInfo.InvariantCulture) : null;
    public void Restore(string kept) => Worn = float.Parse(kept, CultureInfo.InvariantCulture);
}
