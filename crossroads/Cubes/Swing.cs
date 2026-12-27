using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Cubes;

/// <summary>How far everybody's legs have swung, worked out from how far they have gone. It is for the eye alone.</summary>
internal sealed class Swing
{
    // A step is some 75 cm long, and a leg swings about half a radian each way at a walk.
    private const float PerMetre = MathF.PI / .75f, Widest = .55f, Walking = 1.2f, Settles = 6;

    private readonly Dictionary<ActorId, (Vector3 Feet, float Phase, float Far)> each = [];

    /// <summary>One step of the world, in which somebody has come to stand here.</summary>
    internal void Step(ActorId who, Vector3 feet, float seconds)
    {
        if (!each.TryGetValue(who, out (Vector3 Feet, float Phase, float Far) was)) was = (feet, 0, 0);
        float gone = Vector2.Distance(new(feet.X, feet.Z), new(was.Feet.X, was.Feet.Z)), wants = seconds > 0 ? MathF.Min(1, gone / seconds / Walking) * Widest : 0;
        each[who] = (feet, (was.Phase + gone * PerMetre) % MathF.Tau, was.Far + (wants - was.Far) * MathF.Min(1, seconds * Settles));
    }

    /// <summary>The left leg's swing in radians, more than 0 being forward. The right leg's is the opposite, and the arms go against the legs.</summary>
    internal float Of(ActorId who) => each.TryGetValue(who, out (Vector3, float Phase, float Far) one) ? MathF.Sin(one.Phase) * one.Far : 0;
}
