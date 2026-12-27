using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Developing;

/// <summary>Everybody of a roster, to be followed (<see cref="Following"/>).</summary>
/// <param name="inspector">Who knows them by name.</param>
/// <param name="minds">Who tells what they decide, or null where nobody does.</param>
public sealed class FollowedPeople(Inspector inspector, Minds? minds) : IFollowed
{
    /// <summary>How near a point counts as there, and how near to somebody counts as having caught up with them, in metres.</summary>
    private const float There = .75f, CaughtUp = 3;

    private readonly Roster roster = inspector.Roster;
    private readonly Ledger ledger = inspector.Ledger;

    public IEnumerable<(ulong Who, string Name)> Everybody => inspector.Everybody.Where(who => who != inspector.Player && roster.PresenceOf(who) != Presence.Away).Select(who => (who.Value, inspector.NameOf(who)));

    public string Now => inspector.TimeOf(roster.Now);

    public ulong? Find(string said) => inspector.Find(said)?.Value;

    public FollowedNow Of(ulong who) => How(new(who)) with { Silent = minds?.Followed != new ActorId(who) };

    private FollowedNow How(ActorId who)
    {
        if (!ledger.Knows(who)) return new(null) { State = "is gone" };
        Fate fate = ledger.FateOf(who);
        if (!roster.TryGet(who, out Actor? actor)) return new(null) { State = Away(who, fate) };
        Standing one = roster.StandingOf(who);
        // On other ground the same numbers are another spot.
        if (roster.PresenceOf(inspector.Player) != Presence.Away && !roster.SameGround(roster.StandingOf(inspector.Player).Place, one.Place)) return new(null) { State = $"is in {one.Place}, which can't be seen from here", Place = one.Place };
        bool awake = roster.PresenceOf(who) == Presence.Awake;
        string? state = fate switch
        {
            Fate.Alive when actor.TryGet(out OutOfSight? hidden) => $"is out of sight: {hidden.Why}",
            Fate.Alive => awake ? null : "takes no part now, for the player is too far off",
            Fate.Dead => "is dead",
            _ => "is down",
        };
        return new(one.Feet, one.Yaw, fate == Fate.Alive ? one.Body.Height : .3f) { State = state, Place = one.Place, Goes = state is null && Goes(who, one, actor) };
    }

    public void Tells(ulong who, Action<FollowedDecision>? to)
    {
        if (to is not null)
            minds?.Follow(new(who), inspector.NameOf, made => to(new(inspector.TimeOf(made.At), Minds.Say(made.Wish, inspector.NameOf), made.Why)
            {
                Kind = Minds.Say(made.Wish, inspector.NameOf, where: false),
                Toward = made.Wish.Way == Way.To ? made.Wish.Toward : null,
            }));
        // Somebody may have asked for another one's decisions since.
        else if (minds?.Followed == new ActorId(who)) minds.Follow(null);
    }

    /// <summary>Whether they want to be somewhere where they aren't. Whoever is at something, such as a blow, stands still for that.</summary>
    private bool Goes(ActorId who, in Standing one, Actor actor)
    {
        if (minds?.Followed != who || minds.Wants is not { Do: null, Way: not Way.Stay, Pace: > 0 } wish || actor.TryGet(out Doing? doing) && doing.Attack is not null) return false;
        return wish.Way switch
        {
            Way.To => Across(roster.InPlace(one.Place, one.Feet), wish.Toward) > There,
            Way.After => wish.At is ActorId after && roster.PresenceOf(after) != Presence.Away && Across(one.Feet, roster.StandingOf(after).Feet) > CaughtUp,
            _ => true,
        };
    }

    private string Away(ActorId who, Fate fate)
    {
        if (ledger.WhereaboutsOf(who) is { Kind: WhereKind.Nowhere } gone) return $"is gone: {gone.Why}";
        string where = roster.Where(who) is Spot spot && spot.Place.Length > 0 ? $", in {spot.Place}" : "";
        if (fate == Fate.Removed) return "is gone for good";
        return fate == Fate.Dead ? $"is dead{where}" : $"is away{where}";
    }

    private static float Across(Vector3 one, Vector3 other) => Vector2.Distance(new(one.X, one.Z), new(other.X, other.Z));
}
