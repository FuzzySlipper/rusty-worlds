using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

/// <summary>
/// Turns everyone a roster has here into things the player might notice, so that a scene adds only its places and objects.
/// Where they stand, whether they lie there, whether they go along with the player and whether they draw back to strike at
/// them comes from the roster. Whoever is out of sight, such as indoors, is left out.
/// </summary>
/// <param name="ledger">Who goes along with whom.</param>
/// <param name="roster">Who is here.</param>
/// <param name="player">The player, who is no thing to themselves.</param>
/// <param name="lying">The room somebody takes who is down or dead.</param>
/// <param name="who">
/// What the game says of someone: who they are, their sort or a name of their own, and whether they would harm the player if they
/// were up. It is asked for everyone at every step while someone plays in words. The place and the body in it are filled in here.
/// </param>
public sealed class RosterThings(Ledger ledger, Roster roster, ActorId player, BodySize lying, Func<ActorId, Actor, Thing> who)
{
    public void About(List<Thing> things)
    {
        ArgumentNullException.ThrowIfNull(things);
        foreach (ActorId one in roster.Here)
        {
            if (one == player || !roster.TryGet(one, out Actor? actor) || actor.Has<OutOfSight>() || !roster.OnOneGround(one, player)) continue;
            Standing standing = roster.StandingOf(one);
            bool up = standing.Fate == Fate.Alive;
            Thing thing = who(one, actor);
            things.Add(thing with
            {
                Feet = standing.Feet,
                Place = roster.Where(one)?.Place,
                Body = up ? standing.Body : lying,
                Hostile = up && thing.Hostile,
                InCompany = ledger.WhereaboutsOf(one)?.With == player,
                Attacks = up && DrawsBack(actor) is not null && actor.Get<Doing>().At == player,
            });
        }
    }

    /// <summary>For how long someone has been drawing back to strike or shoot, which anyone can see who sees them, or null when they aren't.</summary>
    public static float? DrawsBack(Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return actor.TryGet(out Doing? doing) && doing.Attack is Attack { IsHarmful: true } attack && doing.Into < attack.WindUp ? doing.Into : null;
    }
}
