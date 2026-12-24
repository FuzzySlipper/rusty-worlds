using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Walking;

/// <summary>What the end of a planned route is to the goal that was asked for.</summary>
internal enum RouteEnd
{
    /// <summary>The goal itself.</summary>
    Goal,
    /// <summary>Ground beside a goal no grid holds, or one that a shut door closes or leaves no room to stop at: there is no nearer to come.</summary>
    Beside,
    /// <summary>Where another grid takes the walker on: it asks again from there.</summary>
    Crossing,
    /// <summary>As near as it can come to a goal nothing joins it to.</summary>
    Nearest,
}

/// <summary>What the place a route ends in was settled for: one body, one goal, and the doors as they stood.</summary>
internal readonly record struct RouteStop(BodySize Body, Vector3 Goal, bool ClosesIn, ulong Doors);

/// <summary>
/// One walker's whole route over a grid, for a game that plans one and follows it. Give it with each request
/// (<see cref="WalkRequest.Route"/>) and the walker keeps to it, searching again only when the grid or its goal has
/// changed or it is no longer on it; without one, every step is a search. The object is used again for each route.
/// <para>
/// It is followed cell by cell, as the Engine searched it: it serves a walker only while that stands in the cell its leg
/// starts from or the one it leads to, and the walker turns for the next as it enters a cell.
/// </para>
/// <para>
/// One that walks in less than its whole body (<see cref="BodySize.WalksIn"/>) stops only where all of it is clear of shut
/// doors. Its route is searched again when that is no longer where it ends.
/// </para>
/// </summary>
/// <param name="grid">The grid it runs over.</param>
/// <param name="drift">
/// How far the goal may go before the route is planned again, in metres. On the last leg it is planned again as soon as
/// the goal leaves the cell the route ends in.
/// </param>
public sealed class WalkRoute(WalkGrid grid, float drift)
{
    private readonly List<Vector3> points = [];
    private ulong revision;
    private Vector3 plannedFrom, plannedFor;
    // The floor of the cell it ends in.
    private float lastFloor;
    private RouteEnd end;
    // Where it was to end before shut doors were thought of, if not at the goal itself.
    private Vector3? beside;
    private RouteStop? settled;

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
        beside += by;
        settled = null;
        lastFloor += by.Y;
    }

    /// <summary>Takes the cells the Engine found from a floor as this route, ending at a point, for a walker that asked for a goal.</summary>
    internal void Take(ReadOnlySpan<PlanarNavCell> cells, Vector3 from, Vector3 last, Vector3 goal, RouteEnd ends, Vector3? instead = null, RouteStop? stop = null)
    {
        Clear();
        // The first cell is the one it stands in.
        for (int i = 1; i < cells.Length - 1; i++) points.Add(PointOf(cells[i]));
        points.Add(last);
        (revision, plannedFrom, plannedFor, end, beside, settled) = (grid.Revision, from, goal, ends, instead, stop);
        lastFloor = cells.IsEmpty ? last.Y : PointOf(cells[^1]).Y;
    }

    /// <summary>The next point for a walker standing here, or none when the route no longer serves and must be planned again.</summary>
    internal Vector3? Next(Vector3 floor, Vector3 goal, bool nearest = false)
    {
        if (!Planned || end == RouteEnd.Nearest != nearest || Vector3.DistanceSquared(plannedFor, goal) > drift * drift) return null;
        (long X, long Z) cell = grid.ColumnAt(floor);
        // In a point's cell it makes for the one after. A long step may have taken it a cell further.
        for (int i = Math.Min(Index + 1, points.Count - 1); i >= Index; i--)
        {
            if (grid.ColumnAt(points[i]) != cell) continue;
            Index = Math.Min(i + 1, points.Count - 1);
            break;
        }
        // Between those two cells nothing is closed and nothing stands. From any other there may be a wall or a shut door
        // on the way, or it may be closed itself.
        Vector3 from = Index == 0 ? plannedFrom : points[Index - 1], to = points[Index];
        if (cell != grid.ColumnAt(from) && cell != grid.ColumnAt(to) || !Level(floor.Y, MathF.Min(from.Y, to.Y), MathF.Max(from.Y, to.Y))) return null;
        if (Index < points.Count - 1) return to;
        if (end == RouteEnd.Crossing && cell == grid.ColumnAt(to)) return null;
        if (end != RouteEnd.Goal) return to;
        // Within its cell the goal is walked to as it stands now, not as it stood.
        return grid.ColumnAt(goal) == grid.ColumnAt(plannedFor) && Level(goal.Y, lastFloor, lastFloor) ? goal : null;
    }

    /// <summary>Where it takes one that asked for a goal: there, or to where it ends instead.</summary>
    internal Vector3 EndFor(Vector3 goal) => end == RouteEnd.Goal ? goal : points[^1];

    /// <summary>Whether it only leads to another grid, which has the rest of the way.</summary>
    internal bool Crosses => end == RouteEnd.Crossing;

    /// <summary>The place it leads to for one that asked for a goal, before shut doors are thought of.</summary>
    internal Vector3 PlaceFor(Vector3 goal) => beside ?? goal;

    /// <summary>
    /// Whether where it ends is settled for a stop. A goal that moves counts only on the last leg if the route ends beside
    /// it: until then the walker is let off as many searches as its drift allows.
    /// </summary>
    internal bool Settled(in RouteStop stop) => settled is RouteStop was
        && (was == stop || end == RouteEnd.Beside && Index < points.Count - 1 && was == stop with { Goal = was.Goal });

    internal void Settle(in RouteStop stop) => settled = stop;

    /// <summary>Whether a height still stands on floors this low to this high, by the grid's own reckoning.</summary>
    private bool Level(float height, float low, float high) => height >= low - grid.Config.SnapBelow && height <= high + grid.Config.SnapAbove;

    private Vector3 PointOf(PlanarNavCell cell)
    {
        foreach (GridSupport support in grid.Column(cell.X, cell.Z))
            if (support.Cell == cell) return grid.Middle(cell.X, cell.Z, support.StandingY);
        return grid.Middle(cell.X, cell.Z, (float)(cell.Y * grid.Config.CellSize));
    }
}
