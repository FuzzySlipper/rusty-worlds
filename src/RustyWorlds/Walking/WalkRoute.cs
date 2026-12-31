using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;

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
    private static readonly Part search = new("looking for a way");

    private readonly List<Vector3> points = [];
    // Separate reusable cell buffers for every search made within one Wayfinder step, so alternative candidate searches never overwrite an earlier live Way's path.
    private readonly List<PlanarNavCell[]> cellSlots = [];
    private int usedSlots;
    private NavigationPathEdge[] pathEdges = [];
    private ulong revision;
    private Vector3 plannedFrom, plannedFor;
    // Where the cells it begins and ends in are stood in.
    private Vector3 firstStand, lastStand;
    // A line the walker's body was found to be clear on.
    private (Vector3 From, Vector3 To)? clear;
    private RouteEnd end;
    // Where it was to end before shut doors were thought of, if not at the goal itself.
    private Vector3? beside;
    private RouteStop? settled;
    // Whether it was planned to a spot, beside which no ground is looked for.
    private bool spot;
    // What its walker left out when it was planned.
    private ulong[] without = [];
    private int leaves;

    public WalkGrid Grid => grid;

    /// <summary>Where the feet go, one point for each cell and the goal last, in the session's coordinates.</summary>
    public IReadOnlyList<Vector3> Points => points;

    /// <summary>The point it is making for: those before it are behind the walker.</summary>
    public int Index { get; private set; }

    /// <summary>Whether it was planned and nothing has changed the grid since.</summary>
    public bool Planned => points.Count > 0 && revision == grid.Revision;

    /// <summary>Plans the whole route now, without a walker's step. What the Engine said is returned; there are points only when it reached.</summary>
    /// <param name="spatial">The Engine's spatial service.</param>
    /// <param name="from">Where it begins.</param>
    /// <param name="goal">Where it goes.</param>
    /// <param name="mostVisited">The most cells the search may visit.</param>
    /// <param name="leavesOut">What its walker leaves out, as <see cref="WalkRules.LeavesOut"/> has it. A walker who leaves out something else plans it again.</param>
    public NavigationPathOutcome Plan(ISpatialService spatial, Vector3 from, Vector3 goal, uint mostVisited, ReadOnlyMemory<ulong> leavesOut = default)
    {
        using Timing timing = search.Time();
        ResetScratch();
        NavigationStepResult found = Evaluate(spatial, new NavigationStepRequest(grid.Session, from, goal, float.MaxValue, mostVisited, grid.Id) { IgnoredAreas = leavesOut });
        if (found.Outcome == NavigationPathOutcome.Reached) Take(found.Path.Span, found.Start, from, goal, goal, RouteEnd.Goal, leavesOut.Span);
        else Clear();
        return found.Outcome;
    }

    internal void ResetScratch() => usedSlots = 0;

    internal NavigationStepResult Evaluate(ISpatialService spatial, in NavigationStepRequest request)
    {
        int slot = usedSlots++;
        if (slot == cellSlots.Count) cellSlots.Add([]);
        PlanarNavCell[] pathCells = cellSlots[slot];
        NavigationStepResult found = spatial.EvaluateNavigationStep(request, pathCells, pathEdges);
        if (found.Path.Length > pathCells.Length) cellSlots[slot] = new PlanarNavCell[found.Path.Length * 2];
        if (found.Edges.Length > pathEdges.Length) pathEdges = new NavigationPathEdge[found.Edges.Length * 2];
        return found;
    }

    public void Clear()
    {
        points.Clear();
        clear = null;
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
        firstStand += by;
        lastStand += by;
        clear = null;
    }

    /// <summary>
    /// Takes the cells the Engine found from a floor as this route, ending at a point, for a walker that asked for a goal, and
    /// where the first of them is stood in.
    /// </summary>
    internal void Take(ReadOnlySpan<PlanarNavCell> cells, Vector3 start, Vector3 from, Vector3 last, Vector3 goal, RouteEnd ends, ReadOnlySpan<ulong> leavesOut, Vector3? instead = null, RouteStop? stop = null, bool toSpot = false)
    {
        Clear();
        if (without.Length < leavesOut.Length) without = new ulong[leavesOut.Length * 2];
        leavesOut.CopyTo(without);
        leaves = leavesOut.Length;
        PlanarNavCell ahead = grid.Ahead;
        // The first cell is the one it stands in.
        for (int i = 1; i < cells.Length - 1; i++) points.Add(PointOf(WalkGrid.Plus(cells[i], ahead)));
        points.Add(last);
        (revision, plannedFrom, plannedFor, end, beside, settled, spot) = (grid.Revision, from, goal, ends, instead, stop, toSpot);
        // The Engine says of the first on which side of a thin wall it is.
        (firstStand, lastStand) = (start, cells.Length > 1 ? PointOf(WalkGrid.Plus(cells[^1], ahead)) : start);
    }

    /// <summary>The next point for a walker standing here, or none when the route no longer serves and must be planned again.</summary>
    internal Vector3? Next(Vector3 floor, Vector3 goal, ReadOnlySpan<ulong> leavesOut, bool nearest = false, bool toSpot = false)
    {
        // Its walker has learnt of a fire since, or needn't mind it any more.
        if (!leavesOut.SequenceEqual(without.AsSpan(0, leaves))) return null;
        // Ground beside someone is no way to a spot.
        if (end == RouteEnd.Beside && spot != toSpot) return null;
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
        return grid.ColumnAt(goal) == grid.ColumnAt(plannedFor) && Level(goal.Y, lastStand.Y, lastStand.Y) ? goal : null;
    }

    /// <summary>Where the cell of a walker standing here is stood in, once <see cref="Next"/> has given it a point.</summary>
    internal Vector3 OwnStand(Vector3 floor) => Index == points.Count - 1 && grid.ColumnAt(floor) == grid.ColumnAt(lastStand) ? lastStand
        : Index == 0 ? firstStand : points[Index - 1];

    /// <summary>Where the cell it ends in is stood in.</summary>
    internal Vector3 LastStand => lastStand;

    /// <summary>
    /// Whether a walker is still on a line to a point that its body was found to be clear on: one it kept, or the one the
    /// Engine checked between two cells, and straight on from there.
    /// </summary>
    internal bool OnClearLine(Vector3 floor, Vector3 own, Vector3 to, bool ends, float within)
    {
        if (clear is { } line && Bodies.FromLine(floor, line.From, line.To) <= within
            && (line.To == to || !ends && line.To == own && Bodies.FromLine(own, floor, to) <= within)) clear = (line.To == to ? line.From : floor, to);
        else if (!ends && Bodies.FromLine(floor, own, to) <= within) clear = (own, to);
        else return false;
        return true;
    }

    /// <summary>Keeps a line that its walker's body was found to be clear on.</summary>
    internal void KeepClearLine(Vector3 from, Vector3 to) => clear = (from, to);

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
            if (support.Cell == cell) return support.Stand;
        return grid.Middle(cell.X, cell.Z, (float)(cell.Y * grid.Config.CellSize));
    }
}
