using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

public enum Moves { Walks, Flies, Swims, Crawls, Hangs, Rooted }

/// <summary>
/// The part that says what room someone takes and how they get about. Change it through <see cref="Roster.Reshape"/>, which
/// keeps their feet where they are.
/// </summary>
/// <param name="Size">How far the body reaches about its feet, and how tall it stands.</param>
/// <param name="Moves">How it gets about.</param>
public sealed record Body(BodySize Size, Moves Moves = Moves.Walks)
{
    /// <summary>
    /// How far from the feet the Engine's transform lies, along the body: half the height, the middle of the capsule that the
    /// Engine's character controller moves.
    /// </summary>
    public float Middle { get; init; } = Size.Height / 2;
}

/// <summary>The part that says whose side someone is on, by the game's name for it.</summary>
public sealed record Side(string Name);
