using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Walking;

/// <summary>
/// The questions walking asks about the ground: what a grid lets a walker do, what stands between two points, and
/// where the floor is. The rules a game can replace are given it, so theirs ask the same way.
/// </summary>
/// <param name="spatial">The Engine's spatial service.</param>
/// <param name="session">The session walked in. Every point is in its coordinates.</param>
/// <param name="doors">The doors that block a clear line while shut; none, only the scene's collision does.</param>
public sealed class WalkGround(ISpatialService spatial, SpatialSession session, ShutDoors? doors = null)
{
    /// <summary>How far from a body's foot and top it is felt for walls, in metres: at its shins and its chest.</summary>
    private const float ProbeInset = .3f;

    private static readonly SpatialQueryFilter Anything = new(uint.MaxValue, uint.MaxValue);

    // The session's grids as last read, and the step that was for: everyone in a step shares one reading.
    private ReadOnlyMemory<NavigationGridInfo> published;
    private ulong? publishedAt;

    /// <summary>Changes when a door does.</summary>
    public ulong Revision => doors?.Revision ?? 0;

    /// <summary>One step of the Engine's route over a grid. The Engine copies the whole route into its answer.</summary>
    public NavigationStepResult Ask(ulong grid, Vector3 from, Vector3 to, float stride, uint visited) =>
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
        return Blocked(first with { Y = foot + low }, second with { Y = foot + low })
            || high > low && Blocked(first with { Y = foot + high }, second with { Y = foot + high });
    }

    /// <summary>Whether the scene or a shut door stands on the line between two points.</summary>
    public bool Blocked(Vector3 first, Vector3 second)
    {
        Vector3 way = second - first;
        float length = way.Length();
        return length > .0001f && Cast(first, way / length, length, doors?.Colliders ?? default).Present;
    }

    /// <summary>How far from one point toward another nothing of the scene and no shut door stands, in metres: all the way when nothing does.</summary>
    public float Clear(Vector3 first, Vector3 second) => Clear(first, second, out _);

    /// <param name="first">Where to look from.</param>
    /// <param name="second">How far to look.</param>
    /// <param name="facing">Which way whatever stands there faces. Zero when nothing does.</param>
    /// <inheritdoc cref="Clear(Vector3, Vector3)"/>
    public float Clear(Vector3 first, Vector3 second, out Vector3 facing)
    {
        Vector3 way = second - first;
        float length = way.Length();
        facing = default;
        if (length <= .0001f) return length;
        SpatialHit hit = Cast(first, way / length, length, doors?.Colliders ?? default);
        if (!hit.Present) return length;
        facing = hit.StartSolid ? default : hit.Normal;
        return hit.StartSolid ? 0 : (float)hit.Distance;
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
    /// Open ground for a walker to make for when its goal stands so near a shut door that the door closes its cell: straight
    /// out from the leaf, on the goal's side of it. None when no shut door is that near, or the ground there is closed too.
    /// </summary>
    internal Vector3? BesideDoor(ulong grid, BodySize body, Vector3 goal, ulong step)
    {
        if (doors is null) return null;
        Vector3 off = default;
        float nearest = float.MaxValue;
        foreach (ref readonly SpatialEntityCollider leaf in doors.Colliders.Span)
        {
            if (goal.Y >= leaf.Max.Y || goal.Y + body.Height <= leaf.Min.Y) continue;
            Vector3 from = (goal - Vector3.Clamp(goal, leaf.Min, leaf.Max)) with { Y = 0f };
            if (from.LengthSquared() < nearest) (off, nearest) = (from, from.LengthSquared());
        }
        if (off == default) return null;
        foreach (NavigationGridInfo info in Grids(step).Span)
        {
            if (info.GridId != grid) continue;
            // A door closes no cell further out than its body's radius and a cell more.
            float cell = (float)info.CellSize, most = info.AgentRadius + cell;
            nearest = MathF.Sqrt(nearest);
            for (float further = cell / 2f; nearest < most && further <= most; further += cell / 2f)
            {
                Vector3 beside = goal + off * (further / nearest);
                if (Walled(body, goal, beside)) return null;
                if (Admits(grid, beside)) return beside;
            }
        }
        return null;
    }

    /// <summary>How far a body standing at a point reaches into a shut door, in metres.</summary>
    internal float InDoor(BodySize body, Vector3 floor) => Vector3.Distance(ClearOfDoors(body, floor), floor);

    /// <summary>The height of the scene's floor under a point, looked for from <paramref name="above"/> over it to <paramref name="below"/> under it.</summary>
    public float? FloorUnder(Vector3 point, float above, float below)
    {
        SpatialHit floor = Cast(point + Vector3.UnitY * above, -Vector3.UnitY, above + below, default);
        return floor.Present && !floor.StartSolid ? floor.Point.Y : null;
    }

    /// <summary>How much room there is over a floor, up to a height.</summary>
    public float Headroom(Vector3 floor, float height)
    {
        const float lift = .05f;
        SpatialHit ceiling = Cast(floor + Vector3.UnitY * lift, Vector3.UnitY, height, default);
        return ceiling.Present && !ceiling.StartSolid ? lift + (float)ceiling.Distance : height;
    }

    /// <summary>
    /// Changes whenever one of these grids is derived again or has other cells blocked or costly, whoever published them,
    /// and whenever a door moves.
    /// </summary>
    internal ulong Published(IReadOnlyList<ulong> grids, ulong step)
    {
        ulong hash = Revision;
        foreach (NavigationGridInfo info in Grids(step).Span)
            for (int i = 0; i < grids.Count; i++)
                if (grids[i] == info.GridId) hash = (hash * 31 + info.GridId) * 31 + info.NavigationRevision;
        return hash;
    }

    private ReadOnlyMemory<NavigationGridInfo> Grids(ulong step)
    {
        if (publishedAt != step) (published, publishedAt) = (spatial.ReadNavigationGrids(new NavigationGridsRequest(session)), step);
        return published;
    }

    private SpatialHit Cast(Vector3 from, Vector3 along, float length, ReadOnlyMemory<SpatialEntityCollider> also) =>
        spatial.CastRay(new SpatialRaycastRequest(session, from, along, length, Anything, also, default, default));
}
