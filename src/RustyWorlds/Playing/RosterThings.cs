using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

/// <summary>
/// Turns everyone a roster has here into things the player might notice, so that a scene adds only its places and objects.
/// Where they stand, whether they lie there, whether they go along with the player and whether they draw back to strike at
/// them comes from the roster. Whoever is out of sight, such as indoors, is left out.
/// <para>When <see cref="Locations"/> is wired, observes nothing while the player has no live resident body (such as during
/// <see cref="Roads.RoadTravel"/>), preventing entities near an abandoned departure body from leaking into observations.</para>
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
    /// <summary>
    /// Optional unified location authority. When set, actors are only reported while the player has a live resident body and
    /// shares live ground with them (emitting nothing during map travel).
    /// </summary>
    public Locations? Locations { get; init; }

    public void About(List<Thing> things)
    {
        ArgumentNullException.ThrowIfNull(things);
        if (Locations is not null && !Locations.HasLiveBody(player)) return;
        foreach (ActorId one in roster.Here)
        {
            if (one == player || !roster.TryGet(one, out Actor? actor) || actor.Has<OutOfSight>()) continue;
            if (Locations is not null ? !Locations.ShareLiveGround(one, player) : !roster.OnOneGround(one, player)) continue;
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
