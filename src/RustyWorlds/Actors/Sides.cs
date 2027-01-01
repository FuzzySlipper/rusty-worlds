namespace RustyWorlds.Actors;

/// <summary>
/// What one actor takes another for when clothes, face or deeds count instead of their true <see cref="Side"/>.
/// Leave both <see cref="Attitude"/> and <see cref="Side"/> null for someone taken for nobody's side or not yet made out.
/// <see cref="IdentityExposed"/> is true when the watcher saw through a disguise (known face, spotted clothes change,
/// close-up memory, or witnessed deed) rather than judging purely by worn clothes.
/// </summary>
public readonly record struct PerceivedSide(Attitude? Attitude, string? Side, bool IdentityExposed = false)
{
    /// <summary>Taken for nobody's side, or not yet made out (treated as <see cref="Actors.Attitude.Neutral"/>).</summary>
    public static PerceivedSide Unidentified => default;

    /// <summary>Taken for members of <paramref name="side"/> (set <paramref name="identityExposed"/> when recognized through face, spotted change, or close look).</summary>
    public static PerceivedSide OfSide(string side, bool identityExposed = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(side);
        return new(null, side, identityExposed);
    }

    /// <summary>Judged directly to this attitude, such as turning hostile after witnessing a deed.</summary>
    public static PerceivedSide ByDeed(Attitude attitude) => new(attitude, null, IdentityExposed: true);
}

/// <summary>
/// How one feels about another: what they hold toward that one in particular, and otherwise what their side thinks of the
/// other's (or of whom they take the other for, when <see cref="TakenFor"/> is set). Someone without a side is nobody's
/// friend or enemy but by a grudge or a witnessed deed.
/// </summary>
/// <param name="ledger">Who holds what toward whom.</param>
/// <param name="roster">Who is here. The side of someone away isn't known, so only a grudge counts.</param>
/// <param name="between">What the first side thinks of the second, one way: the game's own table. It is asked of a side about itself too.</param>
public sealed class Sides(Ledger ledger, Roster roster, Func<string, string, Attitude> between)
{
    /// <summary>
    /// Optional hook that says what <c>who</c> takes <c>toward</c> for, from clothes, face and what they saw them do.
    /// Returning <see langword="null"/> means clothes do not apply to this pair (such as animals, turrets or the player)
    /// and <see cref="Of"/> falls back to <c>toward</c>'s true <see cref="Side"/>.
    /// </summary>
    public Func<ActorId, ActorId, PerceivedSide?>? TakenFor { get; init; }

    public Attitude Of(ActorId who, ActorId toward)
    {
        if (who == toward) return Attitude.Friendly;
        if (ledger.Knows(who) && ledger.Holds(who, toward) is Attitude held) return held;
        if (TakenFor is not null && TakenFor(who, toward) is PerceivedSide seen)
        {
            if (seen.Attitude is Attitude decided) return decided;
            return seen.Side is string perceived && SideOf(who) is Side own ? between(own.Name, perceived) : Attitude.Neutral;
        }
        return SideOf(who) is Side ownSide && SideOf(toward) is Side other ? between(ownSide.Name, other.Name) : Attitude.Neutral;
    }

    private Side? SideOf(ActorId who) => roster.TryGet(who, out Rusty.Engine.Entities.Actor? actor) && actor.TryGet(out Side? side) ? side : null;
}
