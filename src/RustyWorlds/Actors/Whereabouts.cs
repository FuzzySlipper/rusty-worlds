using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>
/// Where a body is and which way it is turned, in a place's own coordinates, which stay put when the scene's origin moves.
/// </summary>
/// <param name="Place">The game's name for the place.</param>
/// <param name="Feet">Where the feet stand; a flyer's are the bottom of its body.</param>
/// <param name="Turn">How the body is turned from upright and facing -Z. One that clings to a wall is turned to it.</param>
public readonly record struct Spot(string Place, Vector3 Feet, Quaternion Turn)
{
    /// <summary>An upright body facing along a yaw, in radians: 0 is -Z and a quarter turn is +X (<see cref="Facing"/>).</summary>
    public Spot(string place, Vector3 feet, float yaw = 0) : this(place, feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw)) { }

    /// <summary>Which way it faces across the floor.</summary>
    public float Yaw => Facing.Yaw(Vector3.Transform(-Vector3.UnitZ, Turn));
}

public enum WhereKind
{
    /// <summary>At a spot, in the place they belong to or another.</summary>
    At,

    /// <summary>In someone's company, such as the player's: wherever that one is.</summary>
    Company,

    /// <summary>Something in the game directs them, such as a caravan. It hands them back before the player arrives.</summary>
    Directed,

    /// <summary>Out of the story for now, for a reason the game gives. They aren't dead.</summary>
    Nowhere,
}

/// <summary>Where someone is when it isn't simply at home, which needs no words.</summary>
public sealed record Whereabouts(WhereKind Kind, Spot? Spot = null, ActorId? With = null, string? Why = null)
{
    public static Whereabouts At(Spot spot) => new(WhereKind.At, spot);
    public static Whereabouts InCompanyOf(ActorId leader) => new(WhereKind.Company, With: leader);
    public static Whereabouts DirectedBy(string director) => new(WhereKind.Directed, Why: director);
    public static Whereabouts Nowhere(string why) => new(WhereKind.Nowhere, Why: why);

    /// <summary>Where the dead are once their body has been cleared away.</summary>
    internal static Whereabouts Cleared { get; } = Nowhere("cleared");
}
