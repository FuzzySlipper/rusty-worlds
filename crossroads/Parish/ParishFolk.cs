using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace Crossroads.Parish;

/// <summary>
/// Who walks about in the parish beside the player. The dog stays at their heels. A wolf on the heath and a guard in the cottage go
/// after them, and through a door too when they are close enough behind. The wolf keeps out of the reeve's land, and the guard
/// minds the cellar, though he is too tall to go further into it than the foot of the ladder. Neither does any harm.
/// </summary>
/// <param name="player">Whom they go after.</param>
/// <param name="dog">Who keeps the player company.</param>
/// <param name="wolf">The wolf.</param>
/// <param name="guard">The guard.</param>
/// <param name="atlas">The parish's places.</param>
/// <param name="ground">The ground they walk on, and the ways about it.</param>
/// <param name="roster">Where they are.</param>
internal sealed class ParishFolk(ActorId player, ActorId dog, ActorId wolf, ActorId guard, Atlas atlas, ParishGround ground, Roster roster) : IExplains
{
    public void Explain(Inspected of)
    {
        if (of.Who == dog) of.Add(About.Why, $"it keeps within {Heels} m of {of.Name(player)}");
        if (of.Actor is null || Array.Find(chasers, one => one.Who == of.Who) is not One one) return;
        if (one.After) of.Add(About.After, of.Name(player));
        of.Add(About.Why, one.After ? one.Door is Spot door ? $"{of.Name(player)} went through the door in {door.Place}" : $"{of.Name(player)} came within {Notices} m, on ground that is theirs to mind" : "nobody is near whom they mind, so they are at home or on their way there");
        if (one.After) of.Add(About.Next, $"they give up {Loses} m from {of.Name(player)}");
    }

    /// <summary>How near the player has to come to be noticed, how far they have to get to be lost again, and from how far off a door somebody still comes through it, in metres.</summary>
    internal const float Notices = 7, Loses = 12, Follows = 6;
    private const float Heels = 1.8f, Beside = 1.3f, AtHome = .4f, Run = 5.5f;

    /// <summary>How long somebody waits for room on the other side, in seconds.</summary>
    internal const double Patience = 5;

    internal static readonly BodySize Hound = new(.25f, .7f), Beast = new(.3f, .85f);

    /// <summary>A head taller than the player, and than the cellar.</summary>
    internal static readonly BodySize Tall = new(.35f, 2.05f);
    internal static readonly ActorOrigin Wolf = ActorOrigin.Seeded(ParishMap.Heath, "wolf"), Guard = ActorOrigin.Seeded(ParishMap.Heath, "guard");

    /// <summary>Those who belong on the heath, and where they are when nothing happens.</summary>
    internal static readonly Placing[] Living = [new(Wolf, new(ParishMap.Heath, new(-33, 0, 26))), new(Guard, new(ParishMap.Heath, new(13.6f, 0, 23.4f), -MathF.PI / 2))];

    private readonly One[] chasers =
    [
        new(wolf, Living[0].At, 4.3f, at => atlas.Ask(ParishMap.Law, at) != "the reeve"), new(guard, Living[1].At, 3, at => atlas.Ask(ParishMap.Called, at) is ParishMap.Cottage or ParishMap.Cellar),
    ];

    private sealed class One(ActorId who, Spot home, float speed, Func<Spot, bool> minds)
    {
        internal ActorId Who => who;
        internal Spot Home => home;
        internal float Speed => speed;

        /// <summary>Whether somebody at a spot is any business of theirs.</summary>
        internal bool Minds(in Spot at) => minds(at);

        /// <summary>Whether they are after the player.</summary>
        internal bool After { get; set; }

        /// <summary>The door they went through, for whoever is about to come after them.</summary>
        internal Spot? Door { get; set; }
    }

    internal bool IsAfterYou(ActorId who) => Array.Find(chasers, one => one.Who == who) is { After: true };

    /// <summary>Whoever is after the player and close behind comes through the door as soon as they have run there.</summary>
    internal double? Comes(Spot door, ActorId who, float far)
    {
        if (Array.Find(chasers, one => one.Who == who) is not { After: true } one || far > Follows) return null;
        one.Door = door;
        return .3 + far / one.Speed;
    }

    /// <summary>They have waited long enough, or the door has been bolted meanwhile. They go home then.</summary>
    internal bool GivesUp(ActorId who, double waited, Func<Spot, bool> bolted)
    {
        One one = Array.Find(chasers, one => one.Who == who)!;
        // Whoever isn't at the door any more has given up already.
        if (waited < Patience && one.Door is Spot door && !bolted(door)) return false;
        (one.After, one.Door) = (false, null);
        return true;
    }

    internal void Step(float seconds, Vector3 playerFeet, ulong step)
    {
        if (roster.PresenceOf(dog) == Presence.Awake) Walk(dog, playerFeet, Heels, Run);
        Spot at = roster.Where(player)!.Value;
        foreach (One one in chasers)
        {
            if (roster.PresenceOf(one.Who) != Presence.Awake)
            {
                (one.After, one.Door) = (false, null);
                continue;
            }
            Spot own = roster.Where(one.Who)!.Value;
            if (atlas.Together(own.Place, at.Place))
            {
                one.Door = null;
                one.After = one.Minds(at) && Vector3.Distance(roster.StandingOf(one.Who).Feet, playerFeet) < (one.After ? Loses : Notices);
            }
            // On the ground the player has left they go to the door, if they are coming, and home again if not.
            else if (one.Door is null) one.After = false;
            if (one.After) Walk(one.Who, one.Door is Spot door ? roster.InScene(door.Place, door.Feet + Facing.Forward(door.Yaw) * Beside) : playerFeet, Beside, one.Speed);
            else if (ParishMap.PartOf(atlas, own) == ParishMap.PartOf(atlas, one.Home)) Walk(one.Who, roster.InScene(one.Home.Place, one.Home.Feet), AtHome, one.Speed);
        }

        void Walk(ActorId who, Vector3 to, float near, float speed)
        {
            Walker walker = roster.WalkerOf(who);
            if (Vector3.Distance(walker.Feet, to) <= near || ground.Under(roster.Where(who)!.Value) is not ParishGround.Piece piece) return;
            WalkStep next = piece.Ways.Step(walker, new WalkRequest(to, speed * seconds, seconds, piece.Grids, 8192, step));
            // A step nothing has checked is only for bodies that collide.
            if (next.Kind == WalkKind.Straight || who == guard && !ground.Fits(walker.Body, next.Feet) && ground.Fits(walker.Body, walker.Feet)) return;
            roster.Walk(who, next.Feet, next.Yaw);
        }
    }
}
