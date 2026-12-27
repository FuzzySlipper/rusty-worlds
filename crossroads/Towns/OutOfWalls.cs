using System.Numerics;
using RustyWorlds.Walking;

namespace Crossroads.Towns;

/// <summary>Room for somebody who stands where something solid has come up. The Engine refuses to move a body that is in a wall.</summary>
internal static class OutOfWalls
{
    /// <summary>What is no higher than this is a step for whoever walks, and so what comes up under their feet lifts them.</summary>
    private const float Step = .35f;

    /// <param name="ground">What is solid.</param>
    /// <param name="body">How large they are.</param>
    /// <param name="feet">Where they stand.</param>
    /// <param name="towards">Of two spots that are as near they get the one on this side.</param>
    /// <returns>The nearest spot with room for them, or null where they can stay as they are, and where there is none far and wide.</returns>
    internal static Vector3? For(WalkGround ground, BodySize body, Vector3 feet, Vector3 towards)
    {
        const float near = .25f, far = 30;
        const int ways = 16;
        if (Stands(ground, body, feet)) return null;
        // The ground can rise and fall on the way there.
        for (float off = 0; off <= far; off += near)
        {
            (Vector3? best, float least) = (null, float.PositiveInfinity);
            for (int way = 0; way < (off == 0 ? 1 : ways); way++)
            {
                Vector3 at = feet + Facing.Forward(way * MathF.Tau / ways) * off;
                if (ground.FloorUnder(at, Step + off / 4, 1.5f + off / 4) is not float floor || !Stands(ground, body, at with { Y = floor })) continue;
                float left = Vector3.DistanceSquared(at, towards);
                if (left < least) (best, least) = (at with { Y = floor }, left);
            }
            if (best is not null) return best;
        }
        return null;
    }

    /// <summary>Whether nothing is in them, neither about them nor about their feet.</summary>
    private static bool Stands(WalkGround ground, BodySize body, Vector3 feet)
    {
        const float off = .02f;
        return ground.Fits(body, feet + Vector3.UnitY * off) && !(ground.FloorUnder(feet, Step, 0) > feet.Y + off);
    }
}
