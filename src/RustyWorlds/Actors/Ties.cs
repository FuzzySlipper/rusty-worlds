using Rusty.Engine.Entities;

namespace RustyWorlds.Actors;

/// <summary>What has happened to someone that may loosen what is bound to them.</summary>
public enum Loosening { Asleep, Died, Left, Cleared, Removed,

    /// <summary>They were taken somewhere else, whole: sent to another place, or to a spot some way off in the same one. Walking never says this, whatever edge they walk over.</summary>
    Moved,
}

/// <summary>Something bound to an actor: a hold on another, a light they stole, a seal they are making, a spell they keep up.</summary>
public interface ITie
{
    /// <summary>
    /// Told while the one it is bound to can still be read. It answers whether that ends the tie, and undoes what it did
    /// if so. A tie that goes on is told again next time.
    /// </summary>
    bool Ends(ActorId who, Actor actor, Loosening why);
}

/// <summary>What is bound to whom. The roster and harm tell the ties, so that no way of going is missed.</summary>
public sealed class Ties
{
    private readonly Dictionary<ActorId, List<ITie>> bound = [];

    public void Bind(ActorId to, ITie tie)
    {
        ArgumentNullException.ThrowIfNull(tie);
        if (!bound.TryGetValue(to, out List<ITie>? ties)) bound.Add(to, ties = []);
        if (!ties.Contains(tie)) ties.Add(tie);
    }

    /// <summary>Takes a tie off without telling it.</summary>
    public void Unbind(ActorId from, ITie tie)
    {
        if (bound.TryGetValue(from, out List<ITie>? ties) && ties.Remove(tie) && ties.Count == 0) bound.Remove(from);
    }

    public IReadOnlyList<ITie> Of(ActorId who) => bound.TryGetValue(who, out List<ITie>? ties) ? ties : [];

    internal void Tell(ActorId who, Actor actor, Loosening why)
    {
        if (!bound.TryGetValue(who, out List<ITie>? ties)) return;
        // Gone through as they were when it happened: one that ends may bind or free another.
        foreach (ITie tie in ties.ToArray())
            if (tie.Ends(who, actor, why)) Unbind(who, tie);
        if (why is Loosening.Cleared or Loosening.Removed) bound.Remove(who);
    }
}
