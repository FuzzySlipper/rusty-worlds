namespace RustyWorlds.Actors;

/// <summary>
/// How one feels about another: what they hold toward that one in particular, and otherwise what their side thinks of the
/// other's. Someone without a side is nobody's friend or enemy but by a grudge.
/// </summary>
/// <param name="ledger">Who holds what toward whom.</param>
/// <param name="roster">Who is here. The side of someone away isn't known, so only a grudge counts.</param>
/// <param name="between">What the first side thinks of the second, one way: the game's own table. It is asked of a side about itself too.</param>
public sealed class Sides(Ledger ledger, Roster roster, Func<string, string, Attitude> between)
{
    public Attitude Of(ActorId who, ActorId toward)
    {
        if (who == toward) return Attitude.Friendly;
        if (ledger.Knows(who) && ledger.Holds(who, toward) is Attitude held) return held;
        return SideOf(who) is Side own && SideOf(toward) is Side other ? between(own.Name, other.Name) : Attitude.Neutral;
    }

    private Side? SideOf(ActorId who) => roster.TryGet(who, out Rusty.Engine.Entities.Actor? actor) && actor.TryGet(out Side? side) ? side : null;
}
