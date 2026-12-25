using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Flying;

/// <summary>Why nobody can be set down somewhere.</summary>
public enum LandingStop
{
    /// <summary>They can.</summary>
    None,
    NoGround,
    TooSteep,

    /// <summary>Something solid is in the way where the body would be.</summary>
    NoRoom,

    /// <summary>The ground lies under water that is too deep to stand in. Only the game knows of water.</summary>
    TooDeep,
}

/// <summary>Where somebody comes to stand who is set down from a point in the air, or why they can't.</summary>
/// <param name="Feet">The spot under it.</param>
/// <param name="Stop">What is against it.</param>
public readonly record struct Landing(Vector3 Feet, LandingStop Stop)
{
    /// <summary>Looks on the solid ground of a scene, which has to be loaded there.</summary>
    /// <param name="ground">The scene's ground.</param>
    /// <param name="body">How much room they take.</param>
    /// <param name="eyes">The point in the air. The first thing solid under it is what they stand on, a table or a roof too.</param>
    /// <param name="within">How far down to look, in metres.</param>
    /// <param name="steepest">The steepest slope they can stand on, in radians.</param>
    public static Landing Under(WalkGround ground, BodySize body, Vector3 eyes, float within, float steepest)
    {
        if (ground.FloorUnder(eyes, 0, within, out float level) is not float floor) return new(eyes, LandingStop.NoGround);
        Vector3 feet = eyes with { Y = floor };
        return new(feet, level < MathF.Cos(steepest) ? LandingStop.TooSteep : ground.Fits(body, feet) ? LandingStop.None : LandingStop.NoRoom);
    }
}
