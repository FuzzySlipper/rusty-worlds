using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Roads;

/// <summary>How far a body got that was to roll along its way.</summary>
/// <param name="By">What stopped it, by the game's word for it, or null when it got there.</param>
/// <param name="Metres">If it was stopped, how far along its way.</param>
public readonly record struct Rolled(string? By, double Metres)
{
    public static Rolled There => default;
    public static Rolled StoppedBy(string what, double metres) => new(what, metres);
}

/// <summary>Who takes the reins, and how long it takes them, in the game's time.</summary>
public readonly record struct Takeover(ActorId Who, double After);

/// <summary>What a game decides about its journeys.</summary>
public interface IJourneyRules
{
    /// <summary>
    /// Whether it may pass this gate, at the moment it comes to it. If not, it waits there until the game says
    /// <see cref="Journeys.TryAgain"/> with the gate's name.
    /// <para>A gate that shuts later is shut for everyone else. Near you it closes behind whoever has passed, and not on them.</para>
    /// </summary>
    bool MayPass(Journey journey, Gate gate, double moment);

    /// <summary>
    /// Rolls the body along its way, with whoever holds the reins, and says whether it got there or what stopped it. It is asked in
    /// every step of play, before the clock goes on, and also while something is in the way.
    /// <para>Being stopped makes the journey late, near and far, so name only what is really there: the player, somebody else, a
    /// thing somebody put there. Never its own people, a gate, or ground that isn't ready.</para>
    /// <para>Its line is rarely as high as the real floor, so the game puts the body on that.</para>
    /// </summary>
    /// <param name="journey">Whose body. Where that is at so many metres is <see cref="Journey.SpotAt"/>.</param>
    /// <param name="from">How far along its way its body is.</param>
    /// <param name="to">
    /// How far it is to go. That is rarely further than one step of play takes it, never past a stop, and never round a bend: the way
    /// there is straight, and at a bend it is asked about each side of it in turn.
    /// </param>
    Rolled Roll(Journey journey, double from, double to);

    /// <summary>It is here now, at <see cref="Journey.Body"/>, and is about to roll on from there. Whoever holds the reins stands there.</summary>
    void Came(Journey journey) { }

    /// <summary>It is only on its road again. Its people are about to go.</summary>
    void Went(Journey journey) { }

    /// <summary>
    /// Nobody is near any more. Whether what stopped it is in its way all the same: a tree across the road is, the player isn't. If
    /// so it waits until the game says <see cref="Journeys.TryAgain"/>, or until it is seen to get past.
    /// </summary>
    bool StaysInTheWay(Journey journey, string what);

    /// <summary>
    /// The way back to its road for a journey that was pushed off: the points on the way, none if it leads straight there, or null
    /// when there is no way. Then it waits until it is pushed somewhere else.
    /// </summary>
    IReadOnlyList<Vector3>? WayBack(Journey journey, Vector3 from, Vector3 to) => [];

    /// <summary>
    /// Whoever held the reins has been lost. Who of those left (<see cref="Journey.People"/>) takes them from that moment on, or null
    /// when nobody does, and then the journey is over.
    /// </summary>
    Takeover? TakesOver(Journey journey, double moment);

    /// <summary>
    /// It has come to the end of its road, and is over. Whoever holds the reins is written down as being there, with the others in
    /// their company. The game says where they go now.
    /// </summary>
    void Arrived(Journey journey, double moment);

    /// <summary>
    /// It is over before the end of its road, either because nobody holds the reins any more (<see cref="Journey.People"/> is empty)
    /// or because the game ended it with <see cref="Journeys.End(Journey)"/>. What travelled stands here since then.
    /// </summary>
    void Ended(Journey journey, in Spot stands, double moment);
}
