namespace RustyWorlds.Actors;

/// <summary>Somebody who has yielded.</summary>
/// <param name="Who">Who.</param>
/// <param name="To">To whom, or null when it was to nobody in particular.</param>
/// <param name="At">Since when, by the game's clock.</param>
public readonly record struct Yielded(ActorId Who, ActorId? To, double At);

/// <summary>
/// Who has yielded, to whom and since when (docs/minds.md, "Yielding"). It stands beside the ledger and is no <see cref="Fate"/>: whoever has yielded is alive, and <see cref="Harm"/> alone decides who
/// goes down or dies. Whoever is given it knows whom to leave alone: <see cref="Strikes.Yields"/> has a blow go past them that is meant for somebody else. A shot or a blast can still hurt them.
/// <para>Everything that follows is the game's: whom it lets yield, that they drop what they hold and pick nobody as a foe, what may be done with them, and when it is over.</para>
/// </summary>
public sealed class Yields
{
    private readonly Dictionary<ActorId, Yielded> all = [];

    /// <summary>Everybody who has, in no particular order. A save keeps them, and <see cref="Restore"/> puts them back.</summary>
    public IReadOnlyCollection<Yielded> All => all.Values;

    /// <summary>Whether they have yielded, and to whom and since when.</summary>
    public bool Has(ActorId who) => all.ContainsKey(who);
    public Yielded? Of(ActorId who) => all.TryGetValue(who, out Yielded one) ? one : null;

    /// <summary>They yield. Whoever has already keeps to the one they have yielded to first. False then.</summary>
    /// <param name="who">Who.</param>
    /// <param name="to">To whom, or null when it is to nobody in particular.</param>
    /// <param name="now">What the game's clock says.</param>
    public bool Add(ActorId who, ActorId? to, double now) => all.TryAdd(who, new(who, to, now));

    /// <summary>It is over: they got up and left, were let go, were struck and fight again, or are dead. False if they hadn't yielded.</summary>
    public bool Ends(ActorId who) => all.Remove(who);

    /// <summary>Puts back what a save has. Whoever was in it before is gone.</summary>
    public void Restore(IEnumerable<Yielded> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        all.Clear();
        foreach (Yielded one in saved) all.Add(one.Who, one);
    }
}
