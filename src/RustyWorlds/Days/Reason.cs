using RustyWorlds.Actors;

namespace RustyWorlds.Days;

/// <summary>
/// One line of a game's list of reasons to be somewhere. It is asked about a person and a moment, and answers null when it doesn't apply to them then. It goes by what is saved, by their number and by
/// the hour, so it doesn't matter who asks or when.
/// </summary>
/// <param name="Name">The game's word for it, which no other line has.</param>
/// <param name="Asks">What it says of somebody at a moment.</param>
public sealed record Reason(string Name, Func<ActorId, double, Stay?> Asks)
{
    /// <summary>
    /// Whether it is their usual day, as is a feast or going in when it rains. Then their place is shared out with everybody else's. Any other reason calls them away: their usual place stays
    /// theirs and empty, and what they want there they ask for in addition.
    /// </summary>
    public bool IsUsual { get; init; }

    /// <summary>
    /// Optional hook invoked during <see cref="Reasons.Begin"/> and <see cref="Reasons.Settle"/> to commit stateful reason updates
    /// (such as weather-shelter retention) while keeping <see cref="Reasons.Now"/> and <see cref="Asks"/> strictly read-only.
    /// Not called during <see cref="Reasons.Resume"/> so restored save state is preserved.
    /// </summary>
    public Action<double, IEnumerable<ActorId>>? OnSettle { get; init; }

    /// <summary>
    /// What became of them: whoever is dead, down or gone does nothing any more, where they are. The dead and the gone leave their place to others. It goes at the top.
    /// </summary>
    public static Reason WhatBecame(Ledger ledger, string name = "what became of them")
    {
        ArgumentNullException.ThrowIfNull(ledger);
        return new(name, (who, _) => ledger.FateIfKnown(who) switch
        {
            Fate.Down => new Stay("is down", Ends.When("they are healed")),
            Fate.Dead => new Stay("is dead", Ends.When("nothing ends it")) { KeepsPlace = false },
            Fate.Removed => new Stay("is gone", Ends.When("nothing ends it")) { KeepsPlace = false },
            _ => null,
        });
    }

    /// <summary>
    /// They are with somebody, on a journey, or out of the story, as the ledger has it. It ends when whoever took them along lets them go. That somebody is merely at a spot is no reason to stay there.
    /// </summary>
    public static Reason WithSomebody(Ledger ledger, string name = "with somebody or on the way")
    {
        ArgumentNullException.ThrowIfNull(ledger);
        return new(name, (who, _) => (ledger.Knows(who) ? ledger.WhereaboutsOf(who) : null) is not { Kind: not WhereKind.At } where ? null : new Stay(where.Kind switch
        {
            WhereKind.Company => "keeps somebody company",
            WhereKind.Directed => "is on the way",
            _ => "is away",
        }, Ends.When(where.Kind == WhereKind.Company ? "they part" : where.Why is string why ? $"'{why}' is over" : "they come back")) { Where = where });
    }
}
