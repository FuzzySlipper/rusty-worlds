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
public readonly record struct Placing(ActorOrigin Who, Spot At);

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
    /// again. Nobody else is there to be hurt by it. It is never told of the same stretch of time twice.
    /// </summary>
    void CatchUp(ActorId who, Actor actor, double elapsed, double now);

    /// <summary>What to add to a place's own coordinates to get the scene's. It changes when the scene's origin moves.</summary>
    Vector3 SceneOffset(string place) => Vector3.Zero;

    /// <summary>Where whatever directs someone has them now, if anywhere.</summary>
    Spot? Directed(ActorId who, string director) => null;

    /// <summary>
    /// The roster has set someone down without their walking there: as they came, after a jump in time, when they were sent or
    /// changed bodies. Any motion they had is no longer true.
    /// </summary>
    void Placed(ActorId who, Actor actor) { }

    /// <summary>Someone is here: they stand where they will take their first step. The game draws them.</summary>
    void Came(ActorId who, Actor actor) { }

    /// <summary>There was no room. Someone made for this is forgotten; anyone else stays away until they are asked for again.</summary>
    void NoRoom(ActorId who) { }

    /// <summary>Someone is about to fall asleep or go. Their parts can still be read.</summary>
    void Going(ActorId who, Actor actor, Parting parting) { }
}
