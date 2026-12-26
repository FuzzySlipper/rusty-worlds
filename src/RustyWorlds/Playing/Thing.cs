using System.Numerics;
using System.Text.Json.Serialization;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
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
/// <param name="Id">
/// Which one it is, in the game's own way of telling them apart. Nothing else here has it, and it stays the same all game. The
/// player is never told it, unless it is also the thing's name.
/// </param>
/// <param name="Kind">What it is.</param>
/// <param name="Feet">The bottom of its middle.</param>
/// <param name="Body">The room it takes. A door in a wall reaches out of the wall on both sides, so that it can be seen from there.</param>
public readonly record struct Thing(string Id, ThingKind Kind, Vector3 Feet, BodySize Body)
{
    private readonly string? name;

    /// <summary>
    /// What sort of thing it is in a word, such as "wolf", for one of many without a name of its own. The first of them that the
    /// player sees is wolf-1 to them from then on.
    /// </summary>
    public string? Sort { get; init; }

    /// <summary>
    /// What it is called, in one word. A scene gives a name only to what has one of its own. Without either a name or a sort the
    /// name is <see cref="Id"/>. Whatever <see cref="Sight"/> hands on is called what the player calls it.
    /// </summary>
    public string Name { get => name ?? Sort ?? Id; init => name = value; }

    /// <summary>Whether it has a name that no other thing has.</summary>
    internal bool HasName => name is not null || Sort is null;

    /// <summary>
    /// The place it is in, for a game with places. The player then remembers it by where it is in that place, and only while they are
    /// on the same ground (<see cref="ISightRules.BeginningOf"/>).
    /// </summary>
    public string? Place { get; init; }

    /// <summary>
    /// Whether the player knows where it is without having seen it, as from a map: a town, a lake, a coast. They can go there by its
    /// name, and are told of it as of something they have seen before. A game may give it anew after each step, as the river that is the
    /// nearest from there. A walk goes to where it was when it began.
    /// </summary>
    public bool OnMap { get => onMap || OnMapOnly; init => onMap = value; }
    private readonly bool onMap;

    /// <summary>
    /// Whether it is on the player's map and nowhere else, such as a mark of their own. Nobody sees it, and they know of it for as long as
    /// the game gives it.
    /// </summary>
    public bool OnMapOnly { get; init; }

    /// <summary>Whether they are up and would harm the player.</summary>
    public bool Hostile { get; init; }

    /// <summary>Whether they go along with the player, so that their coming near is nothing new.</summary>
    public bool InCompany { get; init; }

    /// <summary>Whether they can be seen to begin an attack on the player: a wolf drawing back to leap.</summary>
    public bool Attacks { get; init; }

    /// <summary>
    /// Where its own boxes are, for a thing that has them. A look then goes to those, and to a board on a wall only from the
    /// side it faces. What the player remembers of a thing goes without them.
    /// </summary>
    [JsonIgnore]
    public Placed? Stands { get; init; }

    /// <summary>Where a look falls and a blow is aimed.</summary>
    public Vector3 Middle => Feet + Vector3.UnitY * (Body.Height / 2);
}

/// <summary>One thing that is so, for a tool and in words. A script asks for it by its name and value.</summary>
/// <param name="Name">What it is about, in a word: "health", "hour", "door".</param>
/// <param name="Value">How it stands: a word, a number, or whether it is so.</param>
/// <param name="Words">How a player would put it: "badly hurt". Empty when it isn't worth saying.</param>
public readonly record struct Fact(string Name, object Value, string Words);
