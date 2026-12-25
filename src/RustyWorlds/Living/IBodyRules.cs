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

    /// <summary>An effect has begun. It is told once, and not again after loading.</summary>
    void Began(ActorId who, Actor actor, Effect effect) { }

    /// <summary>An effect is over, and nothing it changed is left.</summary>
    void Ended(ActorId who, Actor actor, Effect effect, Ending why) { }
}
