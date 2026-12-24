using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine;

namespace Crossroads.Scenes;

/// <summary>
/// One named place in Crossroads. A scene builds its known starting state when it is made, so resetting one is making
/// it again: it keeps nothing anywhere else.
/// </summary>
internal interface IScene : IDisposable
{
    /// <summary>What the scene's bodies, the player's among them, collide with.</summary>
    SpatialSession Session { get; }

    /// <summary>Where the player's feet start, and which way they face: 0 is -Z, a quarter turn is +X.</summary>
    Vector3 PlayerFeet { get; }
    float PlayerYawDegrees { get; }

    /// <summary>What the player's body meets that isn't among the session's still boxes, such as a shut door.</summary>
    ReadOnlyMemory<CharacterObstacle> Obstacles => default;

    /// <summary>Which way the player looks, given before each step, and whether something holds them where they are.</summary>
    void Look(Vector3 forward) { }
    bool Held => false;

    /// <summary>One admitted step of everything in the scene but the player.</summary>
    void Step(float seconds, Vector3 playerFeet);

    /// <summary>Draws the scene as it stands.</summary>
    void Publish();

    /// <summary>What the player does to whatever is at hand: E takes from it, F puts into it.</summary>
    void Take() { }
    void Stow() { }

    /// <summary>The player attacks: the left button strikes, the right one shoots.</summary>
    void Strike() { }
    void Shoot() { }

    /// <summary>How many things have happened here so far that a player would want to be told of.</summary>
    long Happened => 0;

    /// <summary>Words the page shows for the scene, if it has any.</summary>
    string Notice => "";

    /// <summary>What a tool reads of the scene, or null when there is nothing to say.</summary>
    JsonObject? Observe();
}
