using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Scenes;

/// <summary>
/// One named place in Crossroads. A scene builds its known starting state when it is made, so resetting one is making
/// it again: it keeps nothing anywhere else. What it says of itself for those who can't see it is <see cref="ISightRules"/>.
/// </summary>
internal interface IScene : ISightRules, IDisposable
{
    /// <summary>What the scene's bodies, the player's among them, collide with, and what stands between two points of it.</summary>
    SpatialSession Session { get; }
    WalkGround Ground { get; }

    /// <summary>The grid the player is shown the way by.</summary>
    WalkGrid Grid { get; }

    /// <summary>Where the player's feet start, and which way they face: 0 is -Z, a quarter turn is +X.</summary>
    Vector3 PlayerFeet { get; }
    float PlayerYawDegrees { get; }

    /// <summary>What the player's body meets that isn't among the session's still boxes, such as a shut door.</summary>
    ReadOnlyMemory<CharacterObstacle> Obstacles => default;

    /// <summary>Which way the player looks, given before each step.</summary>
    void Look(Vector3 forward) { }

    /// <summary>Why the player can't move or do anything, in a sentence, or null when they can.</summary>
    string? Held => null;

    /// <summary>What came of an action the player just did here, when it isn't what they asked for.</summary>
    string? CameOf(string action) => null;

    /// <summary>Adds what the player can do here and nowhere else, and says which keys ask for it.</summary>
    void Offer(Actions actions) { }
    IReadOnlyList<Key> Keys => [];

    /// <summary>What there is to use here and who the player is among those who use it, or null for a scene with nothing of the kind.</summary>
    (Uses Uses, ActorId Player)? Usable => null;

    /// <summary>Has the scene move this with its origin, if it ever moves that: the player's body, and what they go by.</summary>
    void MovesWithOrigin(Action<Vector3> player) { }

    /// <summary>One admitted step of everything in the scene but the player.</summary>
    void Step(float seconds, Vector3 playerFeet);

    /// <summary>Draws the scene as it stands.</summary>
    void Publish();

    /// <summary>How many things have happened here so far that a player would want to be told of.</summary>
    long Happened => 0;

    /// <summary>Words the page shows for the scene, if it has any.</summary>
    string Notice => "";

    /// <summary>What a tool reads of the scene, or null when there is nothing to say.</summary>
    JsonObject? Observe();

    /// <summary>Everything there is to the scene but the player's body, to the last digit, so that two games can be told apart.</summary>
    string Everything() => Observe()?.ToJsonString() ?? "";

    /// <summary>Whether someone is in the middle of an attack, which no save keeps.</summary>
    bool Strikes(string id) => false;

    /// <summary>Makes the scene again from what its own save has of it, or null when it has none.</summary>
    Func<IEngineContext, PlayTime, IScene>? Kept() => null;

    string ISightRules.Self => "player";
}
