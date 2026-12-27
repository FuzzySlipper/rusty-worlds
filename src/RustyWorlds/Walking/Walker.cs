using System.Numerics;

namespace RustyWorlds.Walking;

/// <summary>
/// Everything Worlds knows of a walker. A game makes one from its own actor, creature or townsperson when it asks, in
/// the coordinates of the spatial session it walks in.
/// </summary>
/// <param name="Id">Who it is: the same number for as long as it lives, and no other walker's.</param>
/// <param name="Feet">Where its feet stand; a flyer's are the bottom of its body.</param>
/// <param name="Yaw">Which way it faces, in radians: 0 is -Z and a quarter turn is +X (<see cref="Facing"/>).</param>
/// <param name="Body">The room its body takes.</param>
/// <param name="Down">Whether it is dead or otherwise out of the way: it takes no steps and no one walks round it.</param>
public readonly record struct Walker(ulong Id, Vector3 Feet, float Yaw, BodySize Body, bool Down = false)
{
    /// <summary>Whether two bodies' heights meet, so they can stand in each other's way; a flyer passes over a head.</summary>
    internal bool MeetsHeight(in Walker other) => Feet.Y < other.Feet.Y + other.Body.Height && other.Feet.Y < Feet.Y + Body.Height;
}

/// <summary>How far a body reaches about its feet across the floor, and how tall it stands, in metres.</summary>
public readonly record struct BodySize(float Radius, float Height)
{
    /// <summary>
    /// The radius of the capsule it walks in, for a body wider than the one its grid is made for: a big creature that is to
    /// pass every doorway its grid leads through. In a crowd walls stop that capsule, and other bodies keep clear of all of
    /// it. All of it keeps clear of a shut door too where there is room. Along a passage too narrow for that it goes by a
    /// door in the side as far off as it can, and it stops there only where all of it is clear, a little way on or back,
    /// unless those ahead hold it up or it strikes from there. None, it walks in its whole body, and waits in front of a gap
    /// too narrow for that while others are about.
    /// </summary>
    public float? WalksIn { get; init; }

    /// <summary>The least of it that a wall or a shut door stops: the capsule it walks in, or all of it.</summary>
    internal BodySize Least => WalksIn is float walks && walks < Radius ? new(walks, Height) : this;
}

/// <summary>How near someone, and no nearer, a place has to be, in metres across the floor.</summary>
internal readonly record struct Within(Vector3 Of, float Least, float Most);

/// <summary>Which way a yaw looks: 0 is -Z and a quarter turn is +X, as the Engine's character controller counts it.</summary>
public static class Facing
{
    /// <summary>The yaw that looks along a way across the floor, or <paramref name="still"/> for one that goes nowhere.</summary>
    public static float Yaw(Vector3 way, float still = 0f) => way.X == 0f && way.Z == 0f ? still : MathF.Atan2(way.X, -way.Z);

    public static Vector3 Forward(float yaw) => new(MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
}
