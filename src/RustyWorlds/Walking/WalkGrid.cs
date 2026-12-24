using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;

namespace RustyWorlds.Walking;

/// <summary>
/// The box a grid that follows someone covers, in metres. Its height stays put while they climb or drop within
/// <paramref name="Slack"/>, because the Engine derives every column again when the height it covers changes.
/// </summary>
/// <param name="Across">How far the box reaches about them each way across the floor.</param>
/// <param name="Below">How far it always reaches below them.</param>
/// <param name="Above">How far it always reaches above them.</param>
/// <param name="Slack">How much higher the box is than that, which is how far they may climb or drop inside it.</param>
/// <param name="MoveDistance">How far they go across the floor before the box has been left behind.</param>
public readonly record struct GridReach(float Across, float Below, float Above, float Slack, float MoveDistance);

/// <summary>A cell of a grid that its body can stand on, and the height its feet stand at there.</summary>
public readonly record struct GridSupport(PlanarNavCell Cell, float StandingY);

/// <summary>One part of what a grid refuses or makes costly: shut doors, deep water, a sealed doorway.</summary>
public interface IGridCells
{
    /// <summary>Changes whenever this part would hand in other cells for the same grid.</summary>
    ulong Revision { get; }

    /// <summary>Hands in this part's cells. It runs when the part or the grid has changed, not every step.</summary>
    void AddTo(GridCells cells);
}

/// <summary>
/// Where one part hands in its cells. It sees every height a column can be stood on, so a lake overhead needn't close
/// the cave under it.
/// </summary>
public sealed class GridCells
{
    private readonly WalkGrid grid;
    private readonly List<NavigationTraversalCell> cells = [];

    internal GridCells(WalkGrid grid) => this.grid = grid;

    internal ulong? Revision { get; set; }
    internal ReadOnlySpan<NavigationTraversalCell> Handed => CollectionsMarshal.AsSpan(cells);
    internal void Clear() => cells.Clear();

    /// <summary>How wide a cell is, and how far the grid's body reaches about its feet, in metres.</summary>
    internal float Size => (float)grid.Config.CellSize;
    internal float Radius => (float)grid.Config.Character.Shape.Radius;
    internal ulong GridId => grid.Id;

    /// <inheritdoc cref="WalkGrid.Past"/>
    internal Vector3? Past(Vector3 from, Vector3 way) => grid.Past(this, from, way);

    /// <summary>The columns the grid covers: the first, and the one past the last.</summary>
    public (long X, long Z) First => grid.ColumnAt(grid.Min);
    public (long X, long Z) End => ((long)Math.Ceiling(grid.Max.X / grid.Config.CellSize), (long)Math.Ceiling(grid.Max.Z / grid.Config.CellSize));

    /// <summary>The column a point stands in, and the middle of a column on the ground plane.</summary>
    public (long X, long Z) ColumnAt(Vector3 point) => grid.ColumnAt(point);
    public Vector3 Middle(long x, long z) => grid.Middle(x, z, 0f);

    /// <inheritdoc cref="WalkGrid.Column"/>
    public ReadOnlySpan<GridSupport> Column(long x, long z) => grid.Column(x, z);

    /// <summary>No route enters this cell.</summary>
    public void Block(PlanarNavCell cell) => cells.Add(new NavigationTraversalCell(cell, Allowed: false, TraversalCost: 1));

    /// <summary>
    /// Entering this cell costs so many plain cells, and routes go round it where that is cheaper. While a grid has costly
    /// cells a search that must cross them visits many more, so allow for it in <see cref="WalkRequest.MostVisited"/>.
    /// </summary>
    public void Cost(PlanarNavCell cell, ulong cost) => cells.Add(new NavigationTraversalCell(cell, Allowed: true, cost));
}

/// <summary>
/// A navigation grid the Engine derives from live collision for one size of body, and the only writer of its blocked
/// and costly cells. The Engine replaces all of those at once, so every part that has some hands them in here
/// (<see cref="IGridCells"/>): a cell any part blocks is blocked, and otherwise the highest cost counts.
/// <para>
/// Nothing is derived unless the game says so. It asks whether the grid is out of date (<see cref="Usable"/>,
/// <see cref="Left"/>, <see cref="CollisionChanged"/>), derives it again (<see cref="Derive(Vector3, Vector3, bool)"/>),
/// and calls <see cref="Update"/> each update, which takes up a finished derivation and replaces the cells alone when a
/// part has changed. Everything is in the session's own coordinates.
/// </para>
/// </summary>
public sealed class WalkGrid
{
    private readonly ISpatialService spatial;
    private readonly IGridCells[] parts;
    private readonly GridCells[] handed;
    // What the Engine said about each column asked of it, until the grid is derived again.
    private readonly Dictionary<(long X, long Z), GridSupport[]> columns = [];
    private readonly Dictionary<PlanarNavCell, Rule> merged = [];
    // Lists that searches have done with. What accepts a place may search again itself, so there can be several.
    private readonly Stack<List<(float Distance, Vector3 At)>> spare = [];
    private Vector3 about, pendingMin, pendingMax, pendingAbout;

    /// <summary>What the parts say of a cell together, and whose word it is: none, more than one of them blocks it.</summary>
    private readonly record struct Rule(NavigationTraversalCell Cell, GridCells? By);

    private ulong collision, pendingCollision;

    /// <param name="config">
    /// The Engine's own settings: the grid's id, its cells, the body that walks it, and how far above or below a floor a
    /// point may lie and still stand on it. A game whose walkers aim for the middle of a body sets SnapAbove past that.
    /// </param>
    /// <param name="spatial">The Engine's spatial service.</param>
    /// <param name="session">The session whose collision the grid is derived from.</param>
    /// <param name="parts">Everything that blocks cells or makes them costly on this grid.</param>
    public WalkGrid(ISpatialService spatial, SpatialSession session, CollisionNavigationConfig config, params IGridCells[] parts)
    {
        this.spatial = spatial;
        Session = session;
        Config = config;
        this.parts = parts;
        handed = Array.ConvertAll(parts, _ => new GridCells(this));
    }

    public SpatialSession Session { get; }
    public CollisionNavigationConfig Config { get; }
    public ulong Id => Config.GridId;

    /// <summary>Whether there is a grid to walk on, and the game hasn't declared it invalid since.</summary>
    public bool Usable { get; private set; }

    /// <summary>Whether a derivation is running or waiting to be taken up.</summary>
    public bool Pending { get; private set; }

    /// <summary>Goes up whenever routes may have changed: another derivation, or other cells. A route asked before is stale.</summary>
    public ulong Revision { get; private set; }

    /// <summary>The box the grid covers.</summary>
    public Vector3 Min { get; private set; }
    public Vector3 Max { get; private set; }

    /// <summary>What the last derivation taken up cost and covered.</summary>
    public CollisionNavigationReplaceReceipt Installed { get; private set; }

    /// <summary>How many cells are blocked now, and how many only cost more.</summary>
    public int Blocked { get; private set; }
    public int Costly { get; private set; }

    /// <summary>Whether a point has left the box behind, or the grid isn't usable at all.</summary>
    public bool Left(in GridReach reach, Vector3 feet)
    {
        if (Pending) return LeftFrom(pendingAbout, pendingMin.Y, reach, feet);
        return !Usable || LeftFrom(about, Min.Y, reach, feet);
    }

    /// <summary>Whether the session's collision has changed since the grid was derived. It asks the Engine.</summary>
    public bool CollisionChanged => CollisionRevision != (Pending ? pendingCollision : collision);

    /// <summary>
    /// Declares the grid invalid, as when what it covered has gone: it is out of date until derived again, and what the
    /// Engine said about its columns is forgotten.
    /// </summary>
    public void Invalidate()
    {
        Usable = Pending = false;
        columns.Clear();
        Revision++;
    }

    /// <summary>
    /// The world's origin has moved, so everything lies this much further on, and the same ground is walked. The Engine has
    /// moved its grid too, but numbers the cells anew once it is derived again, and drops one it was still deriving. So both are
    /// asked for again: the one there is at once, which takes next to nothing as long as the origin moves by whole cells,
    /// and the other on the Engine's workers as before. What the parts hand in has to have moved by then.
    /// </summary>
    public void MoveOrigin(Vector3 by)
    {
        (bool usable, bool pending) = (Usable, Pending);
        (Vector3 min, Vector3 max, Vector3 at) = (Min + by, Max + by, about + by);
        (Vector3 nextMin, Vector3 nextMax, Vector3 nextAt) = (pendingMin + by, pendingMax + by, pendingAbout + by);
        Invalidate();
        if (usable) Derive(min, max, at, deferred: false);
        if (pending) Derive(nextMin, nextMax, nextAt, deferred: true);
    }

    /// <summary>Derives the grid over a box that follows a point, keeping the box's height if that still suits it.</summary>
    public void Derive(in GridReach reach, Vector3 feet, bool deferred = false)
    {
        float cell = (float)Config.CellSize;
        float x = MathF.Floor(feet.X / cell) * cell, z = MathF.Floor(feet.Z / cell) * cell;
        float bottom = Usable && KeepsHeight(Min.Y, reach, feet) ? Min.Y : MathF.Floor(feet.Y) - reach.Below - reach.Slack / 2f;
        Derive(new Vector3(x - reach.Across, bottom, z - reach.Across),
            new Vector3(x + reach.Across, bottom + reach.Below + reach.Slack + reach.Above, z + reach.Across), feet, deferred);
    }

    /// <summary>
    /// Derives the grid over a box. Deferred, the Engine derives it on its workers, the grid there is answers until it
    /// is done, and <see cref="Update"/> takes it up.
    /// </summary>
    public void Derive(Vector3 min, Vector3 max, bool deferred = false) => Derive(min, max, (min + max) / 2f, deferred);

    private void Derive(Vector3 min, Vector3 max, Vector3 feet, bool deferred)
    {
        ulong revision = CollisionRevision;
        CollisionNavigationReplaceReceipt receipt = spatial.ReplaceCollisionNavigation(new CollisionNavigationReplaceRequest(Session, min, max, Config, deferred));
        (pendingMin, pendingMax, pendingAbout, pendingCollision) = (min, max, feet, revision);
        Pending = receipt.Pending;
        if (!Pending) TakeUp(receipt);
    }

    /// <summary>
    /// Call it each update before anyone walks. It takes up a finished derivation, and replaces the blocked and costly
    /// cells if that or a part has changed. Returns whether routes may have.
    /// </summary>
    public bool Update()
    {
        if (Pending)
        {
            CollisionNavigationReadout readout = spatial.ReadCollisionNavigation(new CollisionNavigationReadRequest(Session, Id));
            if (!readout.Pending)
            {
                Pending = false;
                if (!readout.Refused)
                {
                    TakeUp(readout.Installed);
                    return true;
                }
            }
        }
        if (!Usable) return false;
        for (int i = 0; i < parts.Length; i++)
            if (handed[i].Revision != parts[i].Revision)
            {
                PublishCells();
                return true;
            }
        return false;
    }

    /// <summary>
    /// Replaces the grid's blocked and costly cells with what the parts hand in now, and derives nothing. Only parts that
    /// have changed are asked again.
    /// </summary>
    public void PublishCells()
    {
        merged.Clear();
        for (int i = 0; i < parts.Length; i++)
        {
            GridCells part = handed[i];
            if (part.Revision != parts[i].Revision)
            {
                part.Clear();
                part.Revision = parts[i].Revision;
                parts[i].AddTo(part);
            }
            foreach (NavigationTraversalCell cell in part.Handed)
                if (!merged.TryGetValue(cell.Cell, out Rule other) || other.Cell.Allowed && (!cell.Allowed || cell.TraversalCost > other.Cell.TraversalCost))
                    merged[cell.Cell] = new(cell, part);
                else if (!cell.Allowed && other.By != part) merged[cell.Cell] = other with { By = null };
        }
        NavigationTraversalCell[] cells = [.. merged.Values.Select(rule => rule.Cell)];
        if (cells.Length == 0) spatial.ClearNavigationTraversal(new NavigationTraversalClearRequest(Session, Id));
        else spatial.ReplaceNavigationTraversal(new NavigationTraversalReplaceRequest(Session, cells, Id));
        Blocked = cells.Count(cell => !cell.Allowed);
        Costly = cells.Length - Blocked;
        Revision++;
    }

    /// <summary>Takes the grid away, as when a game leaves the place it covered.</summary>
    public void Clear()
    {
        if (Usable || Pending || Revision > 0) spatial.ClearNavigation(new NavigationClearRequest(Session, Id));
        Invalidate();
        Installed = default;
        Blocked = Costly = 0;
    }

    public bool Covers(Vector3 point) => Usable
        && point.X >= Min.X && point.X <= Max.X && point.Y >= Min.Y && point.Y <= Max.Y && point.Z >= Min.Z && point.Z <= Max.Z;

    public (long X, long Z) ColumnAt(Vector3 point) => ((long)Math.Floor(point.X / Config.CellSize), (long)Math.Floor(point.Z / Config.CellSize));

    /// <summary>The middle of a column at a height.</summary>
    public Vector3 Middle(long x, long z, float height) => new((float)((x + .5) * Config.CellSize), height, (float)((z + .5) * Config.CellSize));

    /// <summary>
    /// Everywhere in a column that the grid's body can stand, whether or not a part blocks it. The Engine is asked once
    /// for each derivation.
    /// </summary>
    public ReadOnlySpan<GridSupport> Column(long x, long z)
    {
        if (columns.TryGetValue((x, z), out GridSupport[]? known)) return known;
        List<GridSupport> supports = [];
        foreach (CollisionNavigationSample sample in spatial.ExplainCollisionNavigationColumn(new CollisionNavigationColumnRequest(Session, x, z, Id)).Samples.Span)
            if (sample.Outcome == CollisionNavigationSampleOutcome.Support && !supports.Exists(support => support.Cell == sample.Cell))
                supports.Add(new GridSupport(sample.Cell, (float)sample.StandingY));
        return columns[(x, z)] = [.. supports];
    }

    /// <summary>
    /// The nearest ground to a point that nothing blocks and the game accepts, or none. Candidates are offered nearest
    /// first, until one is accepted.
    /// </summary>
    public Vector3? StandIn(Vector3 near, in StandInSearch search, Func<Vector3, bool>? accepts = null) =>
        StandIn(near, search, accepts, static (accepts, at) => accepts is null || accepts(at));

    /// <summary>
    /// The same, for a rule asked every step: it is handed what it needs to know, so a <c>static</c> one allocates nothing.
    /// </summary>
    public Vector3? StandIn<T>(Vector3 near, in StandInSearch search, T with, Func<T, Vector3, bool> accepts)
    {
        List<(float Distance, Vector3 At)> found = Candidates(near, search);
        try
        {
            foreach ((_, Vector3 at) in found)
                if (accepts(with, at)) return at;
            return null;
        }
        finally
        {
            spare.Push(found);
        }
    }

    /// <summary>
    /// Whether a route runs from one point to another. Asked both ways, it tells a place on the way from a ledge someone
    /// could only drop from.
    /// </summary>
    public bool Joined(Vector3 from, Vector3 to, uint mostVisited) =>
        spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(Session, from, to, 1f, mostVisited, Id)).Outcome == NavigationPathOutcome.Reached;

    /// <summary>
    /// Whether a place is open floor rather than a pocket at the foot of a wall: routes from it reach at least a share of
    /// the farthest ground about it.
    /// </summary>
    /// <param name="at">The place asked about.</param>
    /// <param name="search">How far about it to look.</param>
    /// <param name="samples">How many of the farthest places are tried.</param>
    /// <param name="share">The share of those it must reach.</param>
    /// <param name="mostVisited">The most cells one search may visit.</param>
    public bool Open(Vector3 at, in StandInSearch search, int samples, float share, uint mostVisited)
    {
        List<(float Distance, Vector3 At)> found = Candidates(at, search);
        int tried = 0, reached = 0;
        for (int i = found.Count - 1; i >= 0 && tried < samples; i--)
        {
            if (found[i].Distance < Config.CellSize / 2) continue;
            tried++;
            if (Joined(at, found[i].At, mostVisited)) reached++;
        }
        spare.Push(found);
        return tried > 0 && reached >= Math.Max(1f, tried * share);
    }

    /// <summary>The unblocked ground about a point, nearest first, in a list to be handed back to the spare ones.</summary>
    private List<(float Distance, Vector3 At)> Candidates(Vector3 near, in StandInSearch search)
    {
        if (!spare.TryPop(out List<(float Distance, Vector3 At)>? found)) found = [];
        found.Clear();
        if (!Usable) return found;
        (long X, long Z) middle = ColumnAt(near);
        for (long z = middle.Z - search.Rings; z <= middle.Z + search.Rings; z++)
            for (long x = middle.X - search.Rings; x <= middle.X + search.Rings; x++)
                foreach (GridSupport support in Column(x, z))
                {
                    if (MathF.Abs(support.StandingY - near.Y) > search.Level || Blocks(support.Cell)) continue;
                    Vector3 at = Middle(x, z, support.StandingY);
                    float distance = Vector3.Distance(at, near);
                    if (distance <= search.Within) found.Add((distance, at));
                }
        found.Sort(static (first, second) => first.Distance.CompareTo(second.Distance));
        return found;
    }

    /// <summary>Whether a part blocks this cell now.</summary>
    public bool Blocks(PlanarNavCell cell) => merged.TryGetValue(cell, out Rule rule) && !rule.Cell.Allowed;

    /// <summary>
    /// The first open ground along a way from a point whose cell a part closes, through cells that part alone closes. None
    /// when something else closes one of them, or the ground ends first.
    /// </summary>
    internal Vector3? Past(GridCells part, Vector3 from, Vector3 way)
    {
        float stride = (float)Config.CellSize / 2f;
        for (Vector3 at = from; ; at += way * stride)
        {
            if (StandsAt(at) is not GridSupport support) return null;
            at.Y = support.StandingY;
            if (!merged.TryGetValue(support.Cell, out Rule rule) || rule.Cell.Allowed) return at;
            if (rule.By != part) return null;
        }
    }

    /// <summary>What a point stands on in its column, as the Engine would take it.</summary>
    private GridSupport? StandsAt(Vector3 point)
    {
        (long x, long z) = ColumnAt(point);
        foreach (GridSupport support in Column(x, z))
            if (point.Y <= support.StandingY + Config.SnapAbove && point.Y >= support.StandingY - Config.SnapBelow) return support;
        return null;
    }

    private ulong CollisionRevision => spatial.ReadProjection(new SpatialProjectionReadRequest(Session)).CollisionRevision;

    private void TakeUp(CollisionNavigationReplaceReceipt receipt)
    {
        (Min, Max, about, collision) = (pendingMin, pendingMax, pendingAbout, pendingCollision);
        Installed = receipt;
        Usable = true;
        columns.Clear();
        foreach (GridCells part in handed) part.Revision = null;
        PublishCells();
    }

    private static bool LeftFrom(Vector3 about, float bottom, in GridReach reach, Vector3 feet) =>
        Bodies.Planar(feet - about) >= reach.MoveDistance || !KeepsHeight(bottom, reach, feet);

    /// <summary>Whether a box with this bottom still reaches far enough below and above a point.</summary>
    private static bool KeepsHeight(float bottom, in GridReach reach, Vector3 feet) =>
        feet.Y - bottom >= reach.Below && feet.Y - bottom <= reach.Below + reach.Slack;
}
