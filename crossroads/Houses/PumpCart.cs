using System.Numerics;
using Crossroads.Bodily;
using RustyWorlds.Walking;

namespace Crossroads.Houses;

/// <summary>
/// The firemen's pump on its cart as it is seen, with three at each side of it. The rules only say where its middle is and which way it goes. It can be pushed from
/// either end, so where they turn back it stays as it stands and they turn round, and round a corner it comes no faster than they get along beside it.
/// </summary>
internal sealed class PumpCart
{
    /// <summary>How far each bar is from its middle, and how far apart those stand who have it, in metres.</summary>
    internal const float Bar = .54f, Elbows = .85f;

    // How fast it turns, in radians a second. From a longer time, or over a longer way, nobody saw how it got there: in seconds and metres.
    private const float Turns = .7f, Unseen = 1, Afar = 2;

    private (Vector3 Feet, double At)? last;
    private float walks;
    private bool pumps;

    /// <summary>Which way it stands.</summary>
    internal float Yaw { get; private set; }

    /// <summary>How far its bars go now, from 0 to 1. They come to rest in the middle.</summary>
    internal float Goes { get; private set; }

    /// <summary>It is here now, for this picture.</summary>
    /// <param name="way">Which way they go. While it runs that is where its water goes, and has nothing to do with how it stands.</param>
    internal void Step(Vector3 feet, Vector3 way, bool runs, double now)
    {
        float seconds = last is { } was && now >= was.At && now - was.At < Unseen && Vector3.Distance(was.Feet, feet) < Afar ? (float)(now - was.At) : -1;
        (last, walks, pumps) = ((feet, now), Facing.Yaw(way), runs);
        Goes = Math.Clamp(Goes + (runs ? 1 : -1) * MathF.Max(0, seconds) * 2, 0, 1);
        if (seconds < 0) Yaw = walks;
        else if (!runs)
        {
            // Whichever end is nearer to it goes first.
            float off = MathF.IEEERemainder(walks - Yaw, MathF.PI);
            Yaw = MathF.IEEERemainder(Yaw + Math.Clamp(off, -Turns * seconds, Turns * seconds), MathF.Tau);
        }
    }

    /// <summary>Which side of it somebody has, 1 for its right and -1 for its left.</summary>
    internal static float SideOf(int who) => who % 2 == 0 ? 1 : -1;

    private Vector3 Aside => Facing.Forward(Yaw + MathF.PI / 2);

    /// <summary>Where somebody at it stands, and which way they look: to its bar while it runs, and else where they go.</summary>
    internal (Vector3 Feet, float Yaw) Of(int who) =>
        (last!.Value.Feet + Aside * SideOf(who) * (Bar + Pumping.Ahead) + Facing.Forward(Yaw) * (who / 2 - 1) * Elbows, pumps ? Faces(who) : walks);

    /// <summary>Which way somebody looks who has the bar before them.</summary>
    internal float Faces(int who) => Facing.Yaw(Aside * -SideOf(who));

    /// <summary>Where the middle of a bar is over the ground.</summary>
    internal Vector3 BarAt(float side) => last!.Value.Feet + Aside * side * Bar;
}
