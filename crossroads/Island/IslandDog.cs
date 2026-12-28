using System.Numerics;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>
/// The dog that comes along on an island. It walks as every creature of Crossroads does, by the grid about the player. It doesn't
/// swim: it waits on the shore, and once the player is on land again too far off for it, it has found its own way round.
/// </summary>
internal sealed class IslandDog(WalkGround ground, WalkGrid grid)
{
    private const ulong Id = 1;
    private const float Heels = 2, Run = 6.5f, Behind = 5, Lost = 26;
    private const uint MostVisited = 1 << 13;
    internal static readonly BodySize Body = new(.25f, .7f);

    private readonly Wayfinder ways = new(ground, new WalkRules { Footing = new Footing(ground, [grid], new(4, 2), within: 0, againAfter: 30), Backoff = new(4, 60) });
    private readonly ulong[] grids = [grid.Id];

    internal Vector3 Feet { get; private set; }
    internal float Yaw { get; private set; }

    /// <summary>Puts it beside somebody who has just come here.</summary>
    internal void Place(Vector3 feet, float yaw)
    {
        ways.ForgetPlaces();
        (Feet, Yaw) = (Beside(feet - Facing.Forward(yaw + .9f) * Heels, feet), yaw);
    }

    /// <summary>It stands there from now on, for something has come up where it stood.</summary>
    /// <param name="feet">Where.</param>
    /// <param name="yaw">Which way it faces, or null for the way it does.</param>
    internal void StandAt(Vector3 feet, float? yaw = null)
    {
        ways.ForgetPlaces();
        (Feet, Yaw) = (feet, yaw ?? Yaw);
    }

    internal void Step(float seconds, Vector3 master, float yaw, bool swims, ulong step)
    {
        float off = Vector2.Distance(new(master.X, master.Z), new(Feet.X, Feet.Z));
        if (off > Lost)
        {
            if (!swims) Place(master - Facing.Forward(yaw) * Behind, yaw);
            return;
        }
        if (off <= Heels) return;
        WalkStep next = ways.Step(new Walker(Id, Feet, Yaw, Body), new WalkRequest(master, MathF.Min(Run * seconds, off - Heels + .01f), seconds, grids, MostVisited, step));
        // A step nothing has checked is only for bodies that collide.
        if (next.Kind == WalkKind.Straight) return;
        (Feet, Yaw) = (OnGround(next.Feet), next.Yaw);
    }

    private Vector3 Beside(Vector3 spot, Vector3 master) => OnGround(grid.StandIn(spot, new StandInSearch(6, 4)) ?? master);

    /// <summary>The grid knows a height for each metre. The paws are on the ground itself.</summary>
    private Vector3 OnGround(Vector3 feet) => ground.FloorUnder(feet, 1.5f, 1.5f) is float floor ? feet with { Y = floor } : feet;
}
