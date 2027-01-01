using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Presentation;

namespace Crossroads.Bodily;

/// <summary>What a hand holds, as whoever holds it sees it: X is to their right, Y up from their feet and Z ahead of them, in metres.</summary>
/// <param name="At">The middle of the fist.</param>
/// <param name="Along">Which way whatever is held comes out of the fist by the thumb.</param>
/// <param name="Weight">How much of it is so, from 0 to 1. What is left the motion has.</param>
/// <param name="TooFar">What happens where the arm is too short.</param>
/// <param name="ElbowUp">Whether the elbow is out to the side at the height of the shoulder, as when a bow is drawn. Else it hangs.</param>
/// <param name="Elbow">Where the elbow points, if it is somewhere else than those two, as when one saws. It is a place, and not a way.</param>
/// <param name="Fingers">Which way the fingers point, as near as they can, where it matters how what is held is turned. Else as the forearm has it.</param>
internal readonly record struct Grip(Vector3 At, Vector3 Along, float Weight = 1, TooFar TooFar = TooFar.ComesAfter, bool ElbowUp = false, Vector3 Fingers = default, Vector3 Elbow = default)
{
    /// <summary>One grip on its way into another.</summary>
    internal static Grip Mix(in Grip had, in Grip to, float far)
    {
        // A hand that nothing leads has no place of its own.
        if (had.Along == default) return to with { Weight = to.Weight * far };
        if (to.Along == default) return had with { Weight = had.Weight * (1 - far) };
        return to with
        {
            At = Vector3.Lerp(had.At, to.At, far), Along = Vector3.Normalize(Vector3.Lerp(had.Along, to.Along, far)), Weight = had.Weight + (to.Weight - had.Weight) * far, Fingers = Vector3.Lerp(had.Fingers, to.Fingers, far),
            Elbow = had.Elbow == default || to.Elbow == default ? to.Elbow : Vector3.Lerp(had.Elbow, to.Elbow, far),
        };
    }
}

/// <summary>What somebody does whose arm is too short: the whole body comes after the hand, the hand lets go, or the arm is only stretched out that way.</summary>
internal enum TooFar { ComesAfter, LetsGo, Stretches }

/// <summary>
/// What somebody who fights is at, as the fight has it. The fight decides when everything is and where the hands are. The motion carries the rest of
/// the body, and never the other way round.
/// </summary>
/// <param name="Move">What they do.</param>
/// <param name="Into">How far along it is, from 0 to 1. For a move that only goes on, such as standing ready, there is none, and the clock plays it.</param>
internal readonly record struct Fighting(Move Move, float? Into = null)
{
    /// <summary>How far along a blow is, whose motion has three parts of the same length: 0 back, 1 the strike, 2 the recovery.</summary>
    internal static float Part(int part, float far) => (part + Math.Clamp(far, 0, 1)) / 3;

    /// <summary>What their hands hold. One that holds nothing goes along with the motion.</summary>
    internal Grip Right { get; init; }
    internal Grip Left { get; init; }

    /// <summary>How the whole body is tipped over its feet.</summary>
    internal Quaternion Tips { get; init; } = Quaternion.Identity;

    /// <summary>How much of a flinch lies over it, from 0 to 1, for a blow that has met them and stopped nothing, and how far along that is.</summary>
    internal (float Much, float Into) Jolt { get; init; }

    /// <summary>How much larger they are than their body was made.</summary>
    internal float Large { get; init; } = 1;
}

/// <summary>
/// How a humanoid hand holds something, expressed in anatomical <see cref="MotionBankHandFrame"/> coordinates
/// (thumb-side, fingers, palm) so it works identically across canonical <c>ue5-core-82</c>, <c>fp-view-68</c>,
/// and legacy <c>mpfb-123</c> skeletons without hardcoding hand-bone axes.
/// </summary>
internal static class Fist
{
    /// <summary>
    /// Where the middle of a handle sits in a closed fist, in metres from the wrist in anatomical
    /// <c>(thumbSide, fingers, palm)</c> coordinates, and which way the handle exits by the thumb.
    /// </summary>
    internal static readonly Vector3 Middle = new(.005f, .0849f, .0297f);
    internal static readonly Vector3 Out = Vector3.Normalize(new(.9625f, .268f, .0423f));
    private static readonly Vector3 AnatomicalMiddle = Middle;
    private static readonly Vector3 AnatomicalOut = Out;

    /// <summary>Canonical right-handed anatomical frame used where the bone frame cancels out (e.g. a tool lying at rest).</summary>
    internal static MotionBankHandFrame Canonical(bool right) =>
        new(right ? Vector3.UnitX : -Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, right);

    /// <summary>How far a wrist bends, in radians. Past that the handle lies askew in the fist.</summary>
    private const float Bends = .9f;

    /// <summary>About where the shoulders of a model are, and what the elbows point to. It is only for how a wrist looks.</summary>
    private static readonly Vector3 Shoulder = new(-.19f, 1.44f, .1f);
    internal static readonly Vector3 Elbow = new(-.9f, .85f, -.1f), ElbowUp = new(-.9f, 1.6f, -.2f);

    /// <summary>What an elbow points to, as the model has it.</summary>
    internal static Vector3 Points(bool right, bool elbowUp, Vector3 elbow) => elbow == default ? For(right, elbowUp ? ElbowUp : Elbow) : elbow;

    /// <summary>A point or a way that is given for a right hand, as it is for this one.</summary>
    internal static Vector3 For(bool right, Vector3 of) => right ? of : of with { X = -of.X };

    /// <summary>How a hand has to be turned and where its wrist has to be, both as the model has it, for the middle of its fist to be just there.</summary>
    internal static (Vector3 Wrist, Quaternion Turned) Holding(in MotionBankHandFrame frame, Vector3 at, Vector3 along, bool elbowUp = false, Vector3 pointing = default, Vector3 elbows = default)
    {
        Vector3 localMiddle = frame.ToBoneLocal(AnatomicalMiddle), localOut = frame.ToBoneLocal(AnatomicalOut), localFingers = frame.Fingers;
        // The way the forearm comes, from an elbow that is about half way and out to the side.
        Vector3 shoulder = For(frame.IsRight, Shoulder), elbow = (shoulder + at) / 2 + Vector3.Normalize(Points(frame.IsRight, elbowUp, elbows) - (shoulder + at) / 2) * .16f;
        Vector3 forearm = Vector3.Normalize(at - elbow);
        // Where a weapon goes on in line with the arm, the fingers point down.
        Quaternion turned = Basis(along, pointing == default ? forearm - Vector3.UnitY * .35f : pointing) * Quaternion.Conjugate(Basis(localOut, localFingers));
        Vector3 fingers = Vector3.Transform(localFingers, turned), about = Vector3.Cross(fingers, forearm);
        float bent = MathF.Acos(Math.Clamp(Vector3.Dot(fingers, forearm), -1, 1));
        if (bent > Bends && about.LengthSquared() > 1e-8f) turned = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Normalize(about), bent - Bends) * turned);
        return (at - Vector3.Transform(localMiddle, turned), turned);
    }

    /// <summary>What a hand holds that is turned so, as the model has it.</summary>
    internal static (Vector3 At, Vector3 Along) Held(in MotionBankHandFrame frame, Vector3 wrist, Quaternion turned) =>
        (wrist + Vector3.Transform(frame.ToBoneLocal(AnatomicalMiddle), turned), Vector3.Transform(frame.ToBoneLocal(AnatomicalOut), turned));

    /// <summary>Where something is and how it is turned as the hand has it that holds it. It is given as the handle has it: X goes along the handle and out by the thumb, and Y to where the fingers point.</summary>
    internal static (Vector3 At, Quaternion Turned) Holds(in MotionBankHandFrame frame, Vector3 part)
    {
        Quaternion turned = Basis(frame.ToBoneLocal(AnatomicalOut), frame.Fingers);
        return (frame.ToBoneLocal(AnatomicalMiddle) + Vector3.Transform(part, turned), turned);
    }

    /// <summary>The turn that has X go one way and Y as near as it can to another.</summary>
    private static Quaternion Basis(Vector3 x, Vector3 near)
    {
        Vector3 y = Vector3.Normalize(near - x * Vector3.Dot(near, x)), z = Vector3.Cross(x, y);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
    }
}
