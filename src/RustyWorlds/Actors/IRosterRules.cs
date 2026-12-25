using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

public enum Presence
{
    /// <summary>Not here: at most a line in the ledger.</summary>
    Away,

    /// <summary>Here, perhaps in view, but taking no part in the steps.</summary>
    Asleep,

    /// <summary>Taking part in every step.</summary>
    Awake,
}

/// <summary>What the game says of the ground at a spot.</summary>
public enum Ground
{
    Ready,

    /// <summary>It will be ready soon, so whoever is to come waits for it.</summary>
    Loading,

    /// <summary>It isn't anywhere near the player, so whoever is to come stays away.</summary>
    Elsewhere,
}

/// <summary>Why someone stops taking part.</summary>
public enum Parting { Asleep, Left, Cleared, Removed }

/// <summary>Someone who belongs in a place, and where they would be now, going about their usual day.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="At">Where they would be now.</param>
/// <param name="Home">
/// The place they belong to, if it is a wider one than they would be in now: a deer belongs to the wilds, and not to the
/// square of them it grazes in. Nobody anywhere in it is away from home.
/// </param>
public readonly record struct Placing(ActorOrigin Who, Spot At, string? Home = null);

/// <summary>A stretch of time that someone took no part in.</summary>
/// <param name="Elapsed">How long it was.</param>
/// <param name="Now">When it ended, by the game's clock.</param>
/// <param name="Here">Whether they were here for it, asleep or while the player rested, and not away.</param>
public readonly record struct Lapse(double Elapsed, double Now, bool Here);

/// <summary>What the roster asks and tells the game.</summary>
public interface IRosterRules
{
    Ground GroundAt(in Spot spot);

    /// <summary>
    /// Where a body can stand by this spot, on the floor and clear of walls and other bodies, or null when there is no room.
    /// </summary>
    Spot? Room(ActorId who, in Spot near, BodySize body);

    /// <summary>
    /// Works out what time did to someone while they took no part: recovery, a poison if the game has it run on, getting up
    /// again. Nobody else is there to be hurt by it. It is never told of the same stretch of time twice, and is told of time
    /// spent here and time spent away one after the other.
    /// <para>If something in the stretch can bring them down, kill them or have them get up, go through it in order, and say
    /// <see cref="Roster.Reach"/> before each. Otherwise that is written as if it had happened when the stretch ended.</para>
    /// </summary>
    void CatchUp(ActorId who, Actor actor, in Lapse lapse);

    /// <summary>
    /// Whether two places are on the same ground, so that someone in one can be seen, struck or walked up to from the other,
    /// such as a town and the road beside it, or a field and a cave you walk down into. What stands between them is asked
    /// apart from this. A cellar with a space of its own behind a door is not.
    /// <para>Crossing from one to the other on foot is no departure for anyone.</para>
    /// </summary>
    bool Together(string place, string other) => place == other;

    /// <summary>
    /// Whether a place is this one or lies somewhere in it, joined or apart, such as a house in a village. Someone in the house
    /// is in the village too: they are at home there, and go when its ground goes if the two are <see cref="Together"/>.
    /// </summary>
    bool Within(string place, string around) => place == around;

    /// <summary>
    /// The same spot by the innermost place it is in. A thing belongs to that one wherever it was put, fell or was pushed to, and
    /// is remembered and forgotten with it.
    /// </summary>
    Spot Innermost(in Spot at) => at;

    /// <summary>What to add to a place's own coordinates to get the scene's. It changes when the scene's origin moves.</summary>
    Vector3 SceneOffset(string place) => Vector3.Zero;

    /// <summary>Where whatever directs someone has them at a moment, if anywhere.</summary>
    /// <param name="who">Whom it directs. Whoever keeps them company is asked about in the same way.</param>
    /// <param name="director">The game's word for it (<see cref="Whereabouts.DirectedBy"/>).</param>
    /// <param name="moment">
    /// Usually now. It is earlier for someone who is being caught up (<see cref="Roster.Reach"/>), so that a guard who dies on
    /// the second day lies where the wagon was then, though you come back on the tenth.
    /// </param>
    Spot? Directed(ActorId who, string director, double moment) => null;

    /// <summary>
    /// The roster has set someone down here without their walking there: as they came, went through a door, were sent, changed
    /// bodies or after a jump in time. Any motion they had is no longer true.
    /// </summary>
    void Placed(ActorId who, Actor actor, in Spot at) { }

    /// <summary>Someone is here: they stand where they will take their first step. The game draws them.</summary>
    void Came(ActorId who, Actor actor) { }

    /// <summary>
    /// There was no room where they were to come or go. Someone here stands where they stood, unless that place has been left.
    /// Someone away stays away until they are asked for again, and someone made for this is forgotten.
    /// </summary>
    void NoRoom(ActorId who) { }

    /// <summary>Someone is about to fall asleep or go. Their parts can still be read.</summary>
    void Going(ActorId who, Actor actor, Parting parting) { }

    /// <summary>Someone was taken out of the world for good, here or away, and why.</summary>
    void Removed(ActorId who, string reason) { }
}

internal static class PlacesInRules
{
    /// <summary>Whether a place is this one or joined to it, so that its ground comes and goes with it.</summary>
    internal static bool OnGroundOf(this IRosterRules rules, string place, string around) => place == around || rules.Within(place, around) && rules.Together(place, around);
}
