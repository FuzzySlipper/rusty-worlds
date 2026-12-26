using System.Numerics;

namespace Crossroads.Ring;

/// <summary>The kinds of blow there are in the ring, an enemy's and your own.</summary>
internal enum Blow { Above, FromRight, FromLeft, Thrust }

/// <summary>What they are called.</summary>
internal static class Words
{
    internal static (string Name, string Says) Of(Blow blow) => blow switch
    {
        Blow.Above => ("above", "From above"),
        Blow.FromRight => ("side", "From the side"),
        Blow.FromLeft => ("left", "From the left"),
        _ => ("thrust", "Thrust"),
    };
}

/// <summary>
/// The motion of a blow, and what follows from it. Everything here is seen from the one who strikes, with his feet at nothing: X is
/// to his right, Y is up and Z is ahead of him.
/// </summary>
internal static class Swing
{
    /// <summary>Where the hand is and which way the weapon points from it, one metre long.</summary>
    internal readonly record struct Arm(Vector3 Hand, Vector3 Blade);

    /// <summary>
    /// Which way the weapon moves at the hit point. Whoever is struck is pushed and thrown that way. It is a value and isn't read
    /// from the motion, so that it holds with nothing drawn, and a test compares the two.
    /// </summary>
    internal static Vector3 WayOf(Blow blow) => blow switch
    {
        Blow.Above => new(0, -1, 0),
        Blow.FromRight => new(-1, 0, 0),
        Blow.FromLeft => new(1, 0, 0),
        _ => new(0, 0, 1),
    };

    /// <summary>The same in the ring's own directions, for somebody who faces this way.</summary>
    internal static Vector3 Turned(Vector3 way, float yaw)
    {
        (float sin, float cos) = MathF.SinCos(yaw);
        return new(way.X * cos + way.Z * sin, way.Y, way.X * sin - way.Z * cos);
    }

    /// <summary>
    /// How far the blow counts this far into the strike, from the middle of whoever strikes: nothing beyond the drawn weapon until it begins
    /// to grow, and then further until the hit point.
    /// </summary>
    /// <param name="curve">The curve of the blow.</param>
    /// <param name="growsFrom">When it begins to grow, from 0 to 1.</param>
    /// <param name="into">How far into the strike, from 0 to 1, which is the hit point.</param>
    internal static float Reaches(in Curve curve, float growsFrom, float into) =>
        into < growsFrom ? 0 : curve.Drawn + (curve.Climax - curve.Drawn) * Math.Clamp((into - growsFrom) / MathF.Max(.001f, 1 - growsFrom), 0, 1);

    /// <summary>Where the arm is while nothing goes on.</summary>
    internal static readonly Arm AtRest = Posed(new(.28f, 1.05f, .32f), 0, 48);

    /// <summary>The arm all the way back.</summary>
    internal static Arm Back(Blow blow) => blow switch
    {
        Blow.Above => Posed(new(.2f, 1.95f, -.05f), 0, 140),
        Blow.FromRight => Posed(new(.62f, 1.4f, -.1f), 125, 12),
        Blow.FromLeft => Posed(new(-.45f, 1.4f, .05f), -125, 12),
        _ => Posed(new(.3f, 1.25f, -.25f), 0, 2),
    };

    /// <summary>
    /// The arm this far into the strike. At 1 the weapon points ahead of him, and past that the swing runs on without counting.
    /// It goes evenly: what counts begins halfway, so a swing that only sped up at the end would hit while the weapon is still in the air.
    /// </summary>
    internal static Arm Struck(Blow blow, float into)
    {
        float far = into <= 1 ? into : 1 + (into - 1) * 2;
        return blow switch
        {
            Blow.Above => Posed(Vector3.Lerp(new(.2f, 1.95f, -.05f), new(.05f, 1.4f, .55f), far), 0, 140 + (-8 - 140) * far),
            Blow.FromRight => Posed(Vector3.Lerp(new(.62f, 1.4f, -.1f), new(.05f, 1.3f, .5f), far), 125 * (1 - far), 12 * (1 - far)),
            Blow.FromLeft => Posed(Vector3.Lerp(new(-.45f, 1.4f, .05f), new(0, 1.3f, .5f), far), -125 * (1 - far), 12 * (1 - far)),
            _ => Posed(Vector3.Lerp(new(.3f, 1.25f, -.25f), new(.05f, 1.35f, .6f), far), 0, 2 * (1 - far)),
        };
    }

    /// <summary>One arm on the way to another. The blade turns with it.</summary>
    internal static Arm Between(in Arm from, in Arm to, float far)
    {
        Vector3 blade = Vector3.Lerp(from.Blade, to.Blade, far);
        return new(Vector3.Lerp(from.Hand, to.Hand, far), blade.LengthSquared() < .0001f ? to.Blade : Vector3.Normalize(blade));
    }

    /// <summary>How long the weapon is, so that its tip is as far out at the hit point as the curve has it drawn.</summary>
    internal static float LengthOf(Blow blow, float drawn)
    {
        Arm at = Struck(blow, 1);
        return MathF.Max(.2f, (drawn - at.Hand.Z) / MathF.Max(.3f, at.Blade.Z));
    }

    /// <summary>A hand, with the weapon turned so far to the right and raised so far, in degrees.</summary>
    private static Arm Posed(Vector3 hand, float right, float up)
    {
        (float sinUp, float cosUp) = MathF.SinCos(up * MathF.PI / 180);
        (float sin, float cos) = MathF.SinCos(right * MathF.PI / 180);
        return new(hand, new(sin * cosUp, sinUp, cos * cosUp));
    }
}
