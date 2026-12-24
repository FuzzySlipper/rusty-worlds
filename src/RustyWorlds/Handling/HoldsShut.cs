using System.Numerics;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>The part of a thing that opens from one side only, whatever is tried on the other: a gate that a tower is left by.</summary>
/// <param name="side">Which side that is, as the thing has it before it is turned.</param>
/// <param name="why">What is said to whoever stands on the other.</param>
public sealed class OpensFrom(Vector3 side, string why) : IHoldsShut
{
    public string? WhyShut(in Asking asking) => asking.Of.Placed.IsOn(side, asking.From) ? null : why;
}

/// <summary>A bar across a door, on one side of it. While it is up, nobody opens the door, and only from that side is it put up or taken off.</summary>
/// <param name="side">Which side it is on, as the thing has it before it is turned.</param>
/// <param name="up">What is done to put it up.</param>
/// <param name="off">What is done to take it off.</param>
/// <param name="why">What is said to whoever would open the door while it is up.</param>
public sealed class Bar(Vector3 side, Use up, Use off, string why) : IHoldsShut, IOffersUses, IKeeps, IShows
{
    /// <summary>Whether it is up.</summary>
    public bool Up { get; private set; }

    public string Part => "bar";
    public IReadOnlyList<Verb> Verbs { get; } = up.Verb == off.Verb ? [up.Verb] : [up.Verb, off.Verb];
    public string? WhyShut(in Asking asking) => Up ? why : null;

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        if (!asking.Of.Placed.IsOn(side, asking.From)) return;
        // Up, it is what has to be seen to first. A door that stands open has nothing to bar.
        if (Up) uses.Insert(0, off);
        else if (!asking.Of.Actor.TryGet(out Openable? its) || its.Shut) uses.Add(up);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        Up = !Up;
        return null;
    }

    /// <summary>It gives way, as when the door is broken in.</summary>
    public void Break() => Up = false;

    public void Show(List<Fact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (Up) facts.Add(new Fact("barred", true, "barred"));
    }

    public string? Read() => Up ? "up" : null;
    public void Restore(string kept) => Up = kept == "up";
}
