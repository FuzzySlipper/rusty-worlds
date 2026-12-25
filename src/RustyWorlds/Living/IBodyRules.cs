using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace RustyWorlds.Living;

/// <summary>What the game decides about bodies.</summary>
public interface IBodyRules
{
    /// <summary>
    /// How much health someone gets back in one unit of the clock's time, just now: more asleep, none while a poison is in them.
    /// It has to hold until something comes of an effect or the clock stops anyway, so it goes by what they do, what is on them
    /// and the weather, and not by what grows meanwhile.
    /// </summary>
    double Mends(ActorId who, Actor actor);

    /// <summary>
    /// How much health someone who is down needs to get up by themselves, or null when mending alone doesn't do it. When they
    /// have it, <see cref="IHarmRules.GetsUp"/> has to agree. A game in which they get up after so many hours gives them an effect
    /// that lasts as long, and heals them when it ends.
    /// </summary>
    double? UpWith(ActorId who, Actor actor, Track health) => null;

    /// <summary>
    /// How much more of this they have after one unit of the clock's time, or how much less. It goes by the same things as
    /// <see cref="Mends"/>, and so by what they do, never by how the time passes. Only one that is asked for
    /// <see cref="GaugeKind.Every"/> so often may go by another amount. What a deed costs isn't in it
    /// (<see cref="Bodies.Change"/>).
    /// </summary>
    /// <param name="who">Whose it is.</param>
    /// <param name="actor">Their parts.</param>
    /// <param name="gauge">Which.</param>
    /// <param name="at">The moment from which on it holds.</param>
    double Rate(ActorId who, Actor actor, GaugeKind gauge, double at) => 0;

    /// <summary>They have reached a mark. It is told once, and again only after it was over in between.</summary>
    void Reached(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark) { }

    /// <summary>A mark they had reached is over.</summary>
    void Recovered(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark) { }

    /// <summary>An effect has begun. It is told once, and not again after loading.</summary>
    void Began(ActorId who, Actor actor, Effect effect) { }

    /// <summary>An effect is over, and nothing it changed is left.</summary>
    void Ended(ActorId who, Actor actor, Effect effect, Ending why) { }
}
