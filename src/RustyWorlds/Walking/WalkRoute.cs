using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Walking;

/// <summary>What the end of a planned route is to the goal that was asked for.</summary>
internal enum RouteEnd
{
    /// <summary>The goal itself.</summary>
    Goal,
    /// <summary>Ground beside a goal no grid holds: there is no nearer to come.</summary>
    Beside,
    /// <summary>Where another grid takes the walker on: it asks again from there.</summary>
    Crossing,
    /// <summary>As near as it can come to a goal nothing joins it to.</summary>
    Nearest,
}

/// <summary>
/// One walker's whole route over a grid, for a game that plans one and follows it. Give it with each request
/// (<see cref="WalkRequest.Route"/>) and the walker keeps to it, searching again only when the grid or its goal has
/// changed or it is no longer on it; without one, every step is a search. The object is used again for each route.
/// </summary>
/// <param name="grid">The grid it runs over.</param>
/// <param name="arrival">How near a point of it counts as there, in metres.</param>
/// <param name="drift">
/// How far the goal may go before the route is planned again, in metres. On the last leg it is planned again as soon as
/// the goal leaves the cell the route ends in.
/// </param>
public sealed class WalkRoute(WalkGrid grid, float arrival, float drift)
{
    private readonly List<Vector3> points = [];
    private ulong revision;
    private Vector3 plannedFrom, plannedFor;
    // The floor of the cell it ends in.
    private float lastFloor;
    private RouteEnd end;

    public WalkGrid Grid => grid;

    /// <summary>Where the feet go, one point for each cell and the goal last, in the session's coordinates.</summary>
    public IReadOnlyList<Vector3> Points => points;

    /// <summary>The point it is making for: those before it are behind the walker.</summary>
    public int Index { get; private set; }

    /// <summary>Whether it was planned and nothing has changed the grid since.</summary>
    public bool Planned => points.Count > 0 && revision == grid.Revision;

    /// <summary>Plans the whole route now, without a walker's step. What the Engine said is returned; there are points only when it reached.</summary>
    public NavigationPathOutcome Plan(ISpatialService spatial, Vector3 from, Vector3 goal, uint mostVisited)
    {
        NavigationStepResult found = spatial.EvaluateNavigationStep(new NavigationStepRequest(grid.Session, from, goal, float.MaxValue, mostVisited, grid.Id));
        if (found.Outcome == NavigationPathOutcome.Reached) Take(found.Path.Span, from, goal, goal, RouteEnd.Goal);
        else Clear();
        return found.Outcome;
    }

    public void Clear()
    {
        points.Clear();
        Index = 0;
    }

    /// <summary>Moves every point with the world's origin.</summary>
    public void MoveOrigin(Vector3 by)
    {
        for (int i = 0; i < points.Count; i++) points[i] += by;
        plannedFrom += by;
        plannedFor += by;
        lastFloor += by.Y;
    }

    /// <summary>Takes the cells the Engine found from a floor as this route, ending at a point, for a walker that asked for a goal.</summary>
    internal void Take(ReadOnlySpan<PlanarNavCell> cells, Vector3 from, Vector3 last, Vector3 goal, RouteEnd ends)
    {
        Clear();
        // The first cell is the one it stands in.
        for (int i = 1; i < cells.Length - 1; i++) points.Add(PointOf(cells[i]));
        points.Add(last);
        (revision, plannedFrom, plannedFor, end) = (grid.Revision, from, goal, ends);
        lastFloor = cells.IsEmpty ? last.Y : PointOf(cells[^1]).Y;
    }

    /// <summary>The next point for a walker standing here, or none when the route no longer serves and must be planned again.</summary>
    internal Vector3? Next(Vector3 floor, Vector3 goal, bool nearest = false)
    {
        if (!Planned || end == RouteEnd.Nearest != nearest || Vector3.DistanceSquared(plannedFor, goal) > drift * drift) return null;
        // Past a point once near it, or nearer the one after than the point itself is.
        while (Index < points.Count - 1 && (Bodies.Planar(points[Index] - floor) <= arrival
            || Bodies.Planar(points[Index + 1] - floor) <= Bodies.Planar(points[Index + 1] - points[Index]))) Index++;
        // Only the way from point to point was searched. A walker carried off it, or a goal gone on past its end, may have
        // a wall or a shut door before it, or the walker stand in a cell that is closed.
        if (!OnLeg(floor)) return null;
        if (Index < points.Count - 1) return points[Index];
        if (end == RouteEnd.Crossing && Bodies.Planar(points[Index] - floor) <= arrival) return null;
        if (end != RouteEnd.Goal) return points[Index];
        // Within its cell the goal is walked to as it stands now, not as it stood.
        return grid.ColumnAt(goal) == grid.ColumnAt(plannedFor) && Level(goal.Y, lastFloor, lastFloor) ? goal : null;
    }

    /// <summary>
    /// Whether a walker is on the way to its next point and on the floor of it: no more than half a cell to its side, which
    /// is as wide as the cells it runs through, or as near as counted as there when it turned.
    /// </summary>
    private bool OnLeg(Vector3 floor)
    {
        Vector3 from = Index == 0 ? plannedFrom : points[Index - 1], to = points[Index];
        Vector3 leg = (to - from) with { Y = 0f }, gone = (floor - from) with { Y = 0f };
        float along = leg.LengthSquared() > 0f ? Math.Clamp(Vector3.Dot(gone, leg) / leg.LengthSquared(), 0f, 1f) : 0f;
        return Bodies.Planar(gone - leg * along) <= MathF.Max(arrival, (float)grid.Config.CellSize / 2f)
            && Level(floor.Y, MathF.Min(from.Y, to.Y), MathF.Max(from.Y, to.Y));
    }

    /// <summary>Whether a height still stands on floors this low to this high, by the grid's own reckoning.</summary>
    private bool Level(float height, float low, float high) => height >= low - grid.Config.SnapBelow && height <= high + grid.Config.SnapAbove;

    private Vector3 PointOf(PlanarNavCell cell)
    {
        foreach (GridSupport support in grid.Column(cell.X, cell.Z))
            if (support.Cell == cell) return grid.Middle(cell.X, cell.Z, support.StandingY);
        return grid.Middle(cell.X, cell.Z, (float)(cell.Y * grid.Config.CellSize));
    }
}
