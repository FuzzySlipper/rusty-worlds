using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace RustyWorlds.Towns;

/// <summary>
/// Looks at a spot on real ground: whether there is floor and room for a body, and whether it looks at something open. If need be it is moved a
/// little, and turned.
/// </summary>
/// <param name="roster">Knows where a place lies in the scene, and whether its ground is there.</param>
/// <param name="room">
/// Finds floor and room. What else it wants of a spot counts here too (<see cref="ClearSpots.Accepts"/>), such as that one can walk there from the
/// street. It is asked for nobody in particular.
/// </param>
/// <param name="ground">What is solid, so that a spot stays on its side of a wall.</param>
/// <param name="outlook">Finds something open to look at. None, that is done by what stands in the way on this ground.</param>
public sealed class SpotCheck(Roster roster, ClearSpots room, WalkGround ground, Outlook? outlook = null) : ISpotCheck
{
    /// <summary>What still finds room wherever it isn't solid, in metres.</summary>
    private const float Thin = .02f;

    private readonly Outlook outlook = outlook ?? new Outlook(ground.Barriers);

    /// <summary>How far a spot may be moved, in metres. Whoever is moved further is no longer where the game meant them to be.</summary>
    public float Within { get; init; } = 1;

    public bool IsReady(in Spot at) => roster.IsReady(at);

    public Spot? Check(TownSpot spot, Func<Spot, bool> mayMoveTo)
    {
        ArgumentNullException.ThrowIfNull(spot);
        BodySize body = spot.Size ?? throw new ArgumentException($"How much room does '{spot.Name}' need?", nameof(spot));
        Vector3 named = roster.InScene(spot.At.Place, spot.At.Feet);
        // One that reaches into a wall comes out on the side it was named on. One that was named inside something solid has no such side.
        bool inside = ground.InWall(new BodySize(Thin, body.Height), named) > 0;
        if (room.ForAnyone(spot.At, body, Within, to => mayMoveTo(to) && (inside || !ground.Walled(body, named, roster.InScene(to.Place, to.Feet)))) is not Spot at) return null;
        float meant = at.Yaw, yaw = outlook.From(body, roster.InScene(at.Place, at.Feet), meant);
        return yaw == meant ? at : new Spot(at.Place, at.Feet, yaw);
    }
}
