using System.Numerics;

namespace RustyWorlds.Towns;

/// <summary>How a body rests.</summary>
public enum Posture { Sits, Lies }

/// <summary>
/// Where a body rests at a spot: on the chair behind the one who stands there, or in the bed beside them. Feet stay on the spot, because there is no room for them where the chair is.
/// So this is for whoever shows them, and nothing else changes with it.
/// </summary>
/// <param name="How">Whether one sits there or lies.</param>
/// <param name="At">The middle of what one sits or lies on, at the height of its top, in the same coordinates as the spot.</param>
/// <param name="Yaw">Which way one looks who sits there, in radians. For one who lies it is the way from their head to their feet.</param>
public readonly record struct Rest(Posture How, Vector3 At, float Yaw);
