using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Footwork;

/// <summary>One foot on the ground.</summary>
/// <param name="At">The point under the ankle.</param>
/// <param name="Yaw">Which way it points, in radians, as <see cref="Facing"/> counts.</param>
public readonly record struct Footprint(Vector3 At, float Yaw)
{
    /// <summary>One given for somebody at the origin who faces a yaw of 0, for somebody who is here.</summary>
    public Footprint Under(Vector3 feet, float yaw) => new(feet + Vector3.Transform(At, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw)), Yaw + yaw);

    internal static Footprint Mix(in Footprint one, in Footprint other, float part) =>
        new(Vector3.Lerp(one.At, other.At, part), one.Yaw + Turn(one.Yaw, other.Yaw) * part);

    /// <summary>The short way round from one yaw to another.</summary>
    internal static float Turn(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);
}

/// <summary>What there is of each foot.</summary>
public readonly record struct OfFeet<T>(T Left, T Right)
{
    public T this[int side] => side == 0 ? Left : Right;
}

/// <summary>How a body walks: what its walking clip was made for, and where its feet are in it. Bodies with the same bones and the same clip share one.</summary>
/// <param name="Far">How far two steps go, in metres,</param>
/// <param name="Seconds">and how long they take.</param>
/// <param name="Lifts">When each foot leaves the ground, as a part of the clip from 0 to 1,</param>
/// <param name="Lands">and when it comes down again.</param>
/// <param name="Stands">Both feet of one who stands at the origin and faces a yaw of 0,</param>
/// <param name="Walks">and of one who walks, each in the middle of the time it is on the ground.</param>
public sealed record Stride(float Far, float Seconds, OfFeet<float> Lifts, OfFeet<float> Lands, OfFeet<Footprint> Stands, OfFeet<Footprint> Walks)
{
    /// <summary>A grown person, for where nobody is drawn.</summary>
    public static readonly Stride Usual = new(1.38f, 1.067f, new(.87f, .39f), new(.33f, .83f),
        new(new(new(-.12f, 0, .05f), -.15f), new(new(.12f, 0, .05f), .15f)), new(new(new(-.08f, 0, .04f), -.08f), new(new(.08f, 0, .04f), .08f)));

    /// <summary>How fast the clip walks, in metres a second.</summary>
    public float Pace => Far / Seconds;

    /// <summary>How high over the ground the clip has a foot that is down, in metres. Only a run needs it, because its feet are the clip's (<see cref="Steps.Above"/>).</summary>
    public float Above { get; init; }

    /// <summary>The same for a body that is drawn so many times as large as its model. It takes longer steps in the same time.</summary>
    public Stride Scaled(float by) => this with { Far = Far * by, Above = Above * by, Stands = Larger(Stands, by), Walks = Larger(Walks, by) };

    private static OfFeet<Footprint> Larger(in OfFeet<Footprint> feet, float by) => new(feet.Left with { At = feet.Left.At * by }, feet.Right with { At = feet.Right.At * by });
}
