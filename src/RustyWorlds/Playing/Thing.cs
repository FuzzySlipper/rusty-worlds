using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

public enum ThingKind
{
    /// <summary>Someone, on their feet or not: a person, an animal, a creature.</summary>
    Someone,

    /// <summary>Something that stays where it is and can be used, such as a chest.</summary>
    Something,

    /// <summary>Somewhere to go: a door, stairs, an exit, an opening.</summary>
    Place,
}

/// <summary>One thing in a scene that the player might notice, in the scene's coordinates.</summary>
/// <param name="Name">
/// The game's name for it in one word, such as "wolf-1". Nothing else here has it, and it stays the same all game, whoever
/// else turns up.
/// </param>
/// <param name="Kind">What it is.</param>
/// <param name="Feet">The bottom of its middle.</param>
/// <param name="Body">The room it takes. A door in a wall reaches out of the wall on both sides, so that it can be seen from there.</param>
public readonly record struct Thing(string Name, ThingKind Kind, Vector3 Feet, BodySize Body)
{
    /// <summary>Someone here as the roster has them.</summary>
    public Thing(string name, in Standing standing) : this(name, ThingKind.Someone, standing.Feet, standing.Body) { }

    /// <summary>Whether they are up and would harm the player.</summary>
    public bool Hostile { get; init; }

    /// <summary>Whether they go along with the player, so that their coming near is nothing new.</summary>
    public bool InCompany { get; init; }

    /// <summary>Whether they can be seen to begin an attack on the player: a wolf drawing back to leap.</summary>
    public bool Attacks { get; init; }

    /// <summary>Where a look falls and a blow is aimed.</summary>
    public Vector3 Middle => Feet + Vector3.UnitY * (Body.Height / 2);
}

/// <summary>One thing that is so, for a tool and in words. A script asks for it by its name and value.</summary>
/// <param name="Name">What it is about, in a word: "health", "hour", "door".</param>
/// <param name="Value">How it stands: a word, a number, or whether it is so.</param>
/// <param name="Words">How a player would put it: "badly hurt". Empty when it isn't worth saying.</param>
public readonly record struct Fact(string Name, object Value, string Words);
