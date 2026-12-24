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
/// changed or it has strayed; without one, every step is a search. The object is used again for each route.
/// </summary>
/// <param name="grid">The grid it runs over.</param>
/// <param name="arrival">How near a point of it counts as there, in metres.</param>
/// <param name="drift">How far the goal may go before the route is planned again, in metres.</param>
/// <param name="stray">How far off its next point a walker pushed aside plans again, in metres.</param>
public sealed class WalkRoute(WalkGrid grid, float arrival, float drift, float stray = 4f)
{
    private readonly List<Vector3> points = [];
    private ulong revision;
    private Vector3 plannedFor;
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
        if (found.Outcome == NavigationPathOutcome.Reached) Take(found.Path.Span, goal, goal, RouteEnd.Goal);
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
        plannedFor += by;
    }

    /// <summary>Takes the cells the Engine found as this route, ending at a point, for a walker that asked for a goal.</summary>
    internal void Take(ReadOnlySpan<PlanarNavCell> cells, Vector3 last, Vector3 goal, RouteEnd ends)
    {
        Clear();
        // The first cell is the one it stands in.
        for (int i = 1; i < cells.Length - 1; i++) points.Add(PointOf(cells[i]));
        points.Add(last);
        (revision, plannedFor, end) = (grid.Revision, goal, ends);
    }

    /// <summary>The next point for a walker standing here, or none when the route no longer serves and must be planned again.</summary>
    internal Vector3? Next(Vector3 floor, Vector3 goal, bool nearest = false)
    {
        if (!Planned || end == RouteEnd.Nearest != nearest || Vector3.DistanceSquared(plannedFor, goal) > drift * drift) return null;
        // Past a point once near it, or nearer the one after than the point itself is.
        while (Index < points.Count - 1 && (Bodies.Planar(points[Index] - floor) <= arrival
            || Bodies.Planar(points[Index + 1] - floor) <= Bodies.Planar(points[Index + 1] - points[Index]))) Index++;
        if (Bodies.Planar(points[Index] - floor) > stray + (float)grid.Config.CellSize) return null;
        if (Index < points.Count - 1) return points[Index];
        if (end == RouteEnd.Crossing && Bodies.Planar(points[Index] - floor) <= arrival) return null;
        // The goal is walked to as it stands now, not as it stood.
        return end == RouteEnd.Goal ? goal : points[Index];
    }

    private Vector3 PointOf(PlanarNavCell cell)
    {
        foreach (GridSupport support in grid.Column(cell.X, cell.Z))
            if (support.Cell == cell) return grid.Middle(cell.X, cell.Z, support.StandingY);
        return grid.Middle(cell.X, cell.Z, (float)(cell.Y * grid.Config.CellSize));
    }
}
