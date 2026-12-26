using System.Numerics;

namespace Crossroads.Ring;

/// <summary>The kinds of blow there are in the ring, an enemy's and your own.</summary>
internal enum Blow { Above, FromRight, FromLeft, Thrust, Bite }

/// <summary>What they are called.</summary>
internal static class Words
{
    internal static (string Name, string Says) Of(Blow blow) => blow switch
    {
        Blow.Above => ("above", "From above"),
        Blow.FromRight => ("side", "From the side"),
        Blow.FromLeft => ("left", "From the left"),
        Blow.Bite => ("bite", "Bite"),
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

    /// <summary>One arm on the way to another. The blade turns with it.</summary>
    internal static Arm Between(in Arm from, in Arm to, float far)
    {
        Vector3 blade = Vector3.Lerp(from.Blade, to.Blade, far);
        return new(Vector3.Lerp(from.Hand, to.Hand, far), blade.LengthSquared() < .0001f ? to.Blade : Vector3.Normalize(blade));
    }

    internal static float Eased(float far) => Math.Clamp(far, 0, 1) is float t ? t * t * (3 - 2 * t) : 0;

    /// <summary>A hand, with the weapon turned so far to the right and raised so far, in degrees.</summary>
    internal static Arm Posed(Vector3 hand, float right, float up)
    {
        (float sinUp, float cosUp) = MathF.SinCos(up * MathF.PI / 180);
        (float sin, float cos) = MathF.SinCos(right * MathF.PI / 180);
        return new(hand, new(sin * cosUp, sinUp, cos * cosUp));
    }
}

/// <summary>One blow of one body: where the hand goes, and how far the weapon is turned to the right and raised, in degrees, from all the way back to the hit point.</summary>
internal readonly record struct Path(Vector3 From, Vector3 To, float Right, float Up, float EndsUp = 0);

/// <summary>How a body holds its weapon and moves it. A rat's weapon is its jaws.</summary>
internal sealed class Form(Swing.Arm atRest, IReadOnlyDictionary<Blow, Path> paths)
{
    internal static readonly Form Man = new(Swing.Posed(new(.28f, 1.05f, .32f), 0, 48), new Dictionary<Blow, Path>
    {
        [Blow.Above] = new(new(.2f, 1.95f, -.05f), new(.05f, 1.4f, .55f), 0, 140, -8),
        [Blow.FromRight] = new(new(.62f, 1.4f, -.1f), new(.05f, 1.3f, .5f), 125, 12),
        [Blow.FromLeft] = new(new(-.45f, 1.4f, .05f), new(0, 1.3f, .5f), -125, 12),
        [Blow.Thrust] = new(new(.3f, 1.25f, -.25f), new(.05f, 1.35f, .6f), 0, 2),
    });

    /// <summary>His hands are far above you, and come down to where you are.</summary>
    internal static readonly Form Giant = new(Swing.Posed(new(.8f, 2.2f, .7f), 0, 40), new Dictionary<Blow, Path>
    {
        [Blow.Above] = new(new(.5f, 4.3f, -.1f), new(.1f, 2.1f, .9f), 0, 130, -22),
        [Blow.FromRight] = new(new(1.4f, 2.6f, -.2f), new(.1f, 1.9f, .9f), 115, 10, -15),
    });

    internal static readonly Form Rat = new(Swing.Posed(new(0, .26f, .24f), 0, 0), new Dictionary<Blow, Path> { [Blow.Bite] = new(new(0, .22f, .1f), new(0, .3f, .26f), 0, 0) });

    internal Swing.Arm AtRest => atRest;
    internal Swing.Arm Back(Blow blow) => Struck(blow, 0);

    /// <summary>
    /// The arm this far into the strike. At 1 the weapon points ahead, and past that the swing runs on without counting.
    /// It goes evenly: what counts begins halfway, so a swing that only sped up at the end would hit while the weapon is still in the air.
    /// </summary>
    internal Swing.Arm Struck(Blow blow, float into)
    {
        float far = into <= 1 ? into : 1 + (into - 1) * 2;
        Path path = paths[blow];
        return Swing.Posed(Vector3.Lerp(path.From, path.To, far), path.Right * (1 - far), path.Up + (path.EndsUp - path.Up) * far);
    }

    /// <summary>After the hit point the swing runs on a little, and then the arm comes back to rest.</summary>
    internal Swing.Arm Runs(Blow blow, float into) => into < .25f ? Struck(blow, 1 + into) : Swing.Between(Struck(blow, 1.25f), AtRest, Swing.Eased((into - .25f) / .75f));

    /// <summary>How long the weapon is, so that its tip is as far out at the hit point as the curve has it drawn.</summary>
    internal float LengthOf(Blow blow, float drawn)
    {
        Swing.Arm at = Struck(blow, 1);
        return MathF.Max(.05f, (drawn - at.Hand.Z) / MathF.Max(.3f, at.Blade.Z));
    }
}
