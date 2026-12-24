using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;

namespace RustyWorlds.Walking;

/// <summary>
/// The questions walking asks about the ground: what a grid lets a walker do, whether a wall parts two floors, and
/// where the floor is. The rules a game can replace are given it, so theirs ask the same way.
/// </summary>
/// <param name="barriers">What stands in the way of a body. Its session is the one walked in, and every point is in its coordinates.</param>
public sealed class WalkGround(Barriers barriers)
{
    /// <summary>How far from a body's foot and top it is felt for walls, in metres: at its shins and its chest.</summary>
    private const float ProbeInset = .3f;

    private static readonly SpatialQueryFilter Anything = new(uint.MaxValue, uint.MaxValue);

    private readonly ISpatialService spatial = barriers.Spatial;
    private readonly SpatialSession session = barriers.Session;
    private readonly ShutDoors? doors = barriers.Doors;

    // The session's grids as last read, and the step that was for: everyone in a step shares one reading.
    private ReadOnlyMemory<NavigationGridInfo> published;
    private ulong? publishedAt;

    /// <summary>What stands between two points here, for a body and for everything else.</summary>
    public Barriers Barriers => barriers;

    /// <summary>Changes when a door does.</summary>
    public ulong Revision => barriers.Revision;

    /// <summary>One step of the Engine's route over a grid, without the cells of it. It allocates nothing.</summary>
    public NavigationWaypointReadout Ask(ulong grid, Vector3 from, Vector3 to, float stride, uint visited) =>
        spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(session, from, to, stride, visited, grid));

    /// <summary>The same step with every cell of the route, which the Engine copies into its answer.</summary>
    public NavigationStepResult AskWhole(ulong grid, Vector3 from, Vector3 to, float stride, uint visited) =>
        spatial.EvaluateNavigationStep(new NavigationStepRequest(session, from, to, stride, visited, grid));

    /// <summary>Whether a grid has a cell to stand on at a point, blocked or not.</summary>
    public bool Holds(ulong grid, Vector3 point) => Ask(grid, point, point, 1f, 1).Outcome
        is not (NavigationPathOutcome.StartNotWalkable or NavigationPathOutcome.GoalNotWalkable or NavigationPathOutcome.ProjectionUnavailable);

    /// <summary>Whether a grid lets a walker stand at a point: a cell it has and nothing blocks.</summary>
    public bool Admits(ulong grid, Vector3 point) => Ask(grid, point, point, 1f, 1).Outcome == NavigationPathOutcome.Reached;

    public bool Routes(ulong grid, Vector3 from, Vector3 to, uint visited) => Ask(grid, from, to, 1f, visited).Outcome == NavigationPathOutcome.Reached;

    /// <summary>Whether the scene or a shut door stands between two floors, for a body of this height.</summary>
    public bool Walled(BodySize body, Vector3 first, Vector3 second)
    {
        float foot = MathF.Max(first.Y, second.Y), low = MathF.Min(ProbeInset, body.Height / 2f), high = MathF.Max(low, body.Height - ProbeInset);
        return barriers.Stops(Reaching.Body, first with { Y = foot + low }, second with { Y = foot + low })
            || high > low && barriers.Stops(Reaching.Body, first with { Y = foot + high }, second with { Y = foot + high });
    }

    /// <summary>
    /// The nearest place to a point where a body stands clear of every shut door: the point itself, when none reaches into
    /// it. A point inside a door's own leaf is given back as it is, because either side of it might be meant.
    /// </summary>
    public Vector3 ClearOfDoors(BodySize body, Vector3 floor)
    {
        if (doors is null) return floor;
        foreach (ref readonly SpatialEntityCollider leaf in doors.Colliders.Span)
        {
            if (floor.Y >= leaf.Max.Y || floor.Y + body.Height <= leaf.Min.Y) continue;
            Vector3 off = (floor - Vector3.Clamp(floor, leaf.Min, leaf.Max)) with { Y = 0f };
            float distance = off.Length();
            if (distance < body.Radius && distance > .0001f) floor += off * ((body.Radius - distance) / distance);
        }
        return floor;
    }

    /// <summary>
    /// Open ground for a walker to make for when only a shut door closes its goal's cell: straight out from the leaf, on
    /// the goal's side of it. None when anything else closes that ground, or a wall stands before it.
    /// </summary>
    internal Vector3? BesideDoor(ulong grid, BodySize body, Vector3 goal) =>
        doors?.OpenBeside(grid, body, goal) is Vector3 beside && !Walled(body, goal, beside) ? beside : null;

    /// <summary>How far a body standing at a point reaches into a shut door, in metres.</summary>
    internal float InDoor(BodySize body, Vector3 floor) => Vector3.Distance(ClearOfDoors(body, floor), floor);

    /// <summary>The height of the scene's floor under a point, looked for from <paramref name="above"/> over it to <paramref name="below"/> under it.</summary>
    public float? FloorUnder(Vector3 point, float above, float below)
    {
        SpatialHit floor = Cast(point + Vector3.UnitY * above, -Vector3.UnitY, above + below);
        return floor.Present && !floor.StartSolid ? floor.Point.Y : null;
    }

    /// <summary>How much room there is over a floor, up to a height.</summary>
    public float Headroom(Vector3 floor, float height)
    {
        const float lift = .05f;
        SpatialHit ceiling = Cast(floor + Vector3.UnitY * lift, Vector3.UnitY, height);
        return ceiling.Present && !ceiling.StartSolid ? lift + (float)ceiling.Distance : height;
    }

    /// <summary>
    /// Changes whenever one of these grids is derived again or has other cells blocked or costly, whoever published them,
    /// and whenever a door moves.
    /// </summary>
    internal ulong Published(IReadOnlyList<ulong> grids, ulong step)
    {
        if (publishedAt != step) (published, publishedAt) = (spatial.ReadNavigationGrids(new NavigationGridsRequest(session)), step);
        ulong hash = Revision;
        foreach (NavigationGridInfo info in published.Span)
            for (int i = 0; i < grids.Count; i++)
                if (grids[i] == info.GridId) hash = (hash * 31 + info.GridId) * 31 + info.NavigationRevision;
        return hash;
    }

    /// <summary>The nearest of the scene's own collision. A shut door is neither floor nor ceiling.</summary>
    private SpatialHit Cast(Vector3 from, Vector3 along, float length) =>
        spatial.CastRay(new SpatialRaycastRequest(session, from, along, length, Anything, default, default, default));
}
