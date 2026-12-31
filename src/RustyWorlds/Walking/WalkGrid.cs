using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using RustyWorlds.Developing;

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

/// <summary>
/// A cell of a grid that its body can stand on, and where its feet stand there: the cell's middle, or aside of it beside a
/// wall or a shut door.
/// </summary>
public readonly record struct GridSupport(PlanarNavCell Cell, Vector3 Stand)
{
    /// <summary>The height its feet stand at.</summary>
    public float StandingY => Stand.Y;
}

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
    private readonly List<NavigationArea> solids = [], dear = [];

    internal GridCells(WalkGrid grid) => this.grid = grid;

    internal ulong? Revision { get; set; }
    internal ReadOnlySpan<NavigationTraversalCell> Handed => CollectionsMarshal.AsSpan(cells);
    internal IReadOnlyList<NavigationArea> Solids => solids;
    internal IReadOnlyList<NavigationArea> Boxes => dear;

    internal void Clear()
    {
        cells.Clear();
        solids.Clear();
        dear.Clear();
    }

    /// <summary>What was handed in lies this much further on, and in cells numbered so much higher.</summary>
    internal void Move(Vector3 by, PlanarNavCell cellsBy)
    {
        for (int i = 0; i < cells.Count; i++) cells[i] = cells[i] with { Cell = WalkGrid.Plus(cells[i].Cell, cellsBy) };
        for (int i = 0; i < solids.Count; i++) solids[i] = WalkGrid.Moved(solids[i], by);
        for (int i = 0; i < dear.Count; i++) dear[i] = WalkGrid.Moved(dear[i], by);
    }

    internal ulong GridId => grid.Id;

    /// <inheritdoc cref="WalkGrid.Ground"/>
    internal ulong Ground => grid.Ground;

    /// <inheritdoc cref="WalkGrid.Past"/>
    internal Vector3? Past(Vector3 from, Vector3 way) => grid.Past(this, from, way);

    /// <summary>The columns the grid covers: the first, and the one past the last.</summary>
    public (long X, long Z) First => grid.First;
    public (long X, long Z) End => grid.End;

    /// <summary>The column a point stands in, and the middle of a column on the ground plane.</summary>
    public (long X, long Z) ColumnAt(Vector3 point) => grid.ColumnAt(point);
    public Vector3 Middle(long x, long z) => grid.Middle(x, z, 0f);

    /// <inheritdoc cref="WalkGrid.Column"/>
    public ReadOnlySpan<GridSupport> Column(long x, long z) => grid.Column(x, z);

    /// <summary>No route enters this cell.</summary>
    public void Block(PlanarNavCell cell) => cells.Add(new NavigationTraversalCell(cell, Allowed: false, TraversalCost: 1));

    /// <summary>
    /// This box closes what a wall of its shape would for the body the grid is for, cells and steps between them, however thin
    /// it is: the leaf of a shut door. It is turned about the vertical through its middle, in radians (<see cref="Facing"/>).
    /// </summary>
    public void Solid(Vector3 min, Vector3 max, float turn = 0f) => solids.Add(NavigationArea.Solid(0, min, max, -turn));

    /// <summary>
    /// This box closes every column it reaches into, wherever feet would stand between its bottom and its top. A lake is closed so
    /// by a box over all of it whose top lies as far under its surface as one may wade: the shore stays open, and nobody has to go
    /// through its columns one by one.
    /// </summary>
    public void Closed(Vector3 min, Vector3 max) => solids.Add(NavigationArea.Closed(0, min, max));

    /// <summary>
    /// Entering this cell costs so many plain cells, and routes go round it where that is cheaper. While a grid has costly
    /// cells a search that must cross them visits many more, so allow for it in <see cref="WalkRequest.MostVisited"/>.
    /// </summary>
    public void Cost(PlanarNavCell cell, ulong cost) => cells.Add(new NavigationTraversalCell(cell, Allowed: true, cost));

    /// <summary>The first number of its own that a part may give a box. The grid numbers what else is closed by boxes below it.</summary>
    public const ulong FirstNumber = 1UL << 32;

    /// <summary>
    /// The same for every cell this box reaches into, wherever feet would stand between its bottom and its top. It has a number, and whoever
    /// says it takes no notice of the box (<see cref="WalkRules.LeavesOut"/>): their ways go through it as if it weren't there.
    /// </summary>
    /// <param name="number">The part's own number for it, from <see cref="FirstNumber"/> up. No other box on the grid has it, of whichever part.</param>
    /// <param name="min">Its least corner.</param>
    /// <param name="max">Its greatest corner.</param>
    /// <param name="cost">How many plain cells entering one of its cells costs.</param>
    public void Cost(ulong number, Vector3 min, Vector3 max, uint cost)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, FirstNumber);
        dear.Add(NavigationArea.Dear(number, min, max, cost));
    }
}

/// <summary>
/// A navigation grid the Engine derives from live collision for one size of body, and the only writer of its blocked
/// and costly cells. The Engine replaces all of those at once, so every part that has some hands them in here
/// (<see cref="IGridCells"/>): a cell any part blocks is blocked, and otherwise the highest cost counts. What a part closes as
/// a wall would, or as a whole, goes to the Engine as boxes (<see cref="GridCells.Solid"/>, <see cref="GridCells.Closed"/>), and it
/// finds their cells itself. A game lays no areas of its own on this grid: their numbers are the parts' too.
/// <para>
/// Nothing is derived unless the game says so. It asks whether the grid is out of date (<see cref="Usable"/>,
/// <see cref="Left"/>, <see cref="CollisionChanged"/>), derives it again (<see cref="Derive(Vector3, Vector3, bool)"/>),
/// and calls <see cref="Update"/> each update, which takes up a finished derivation and replaces the cells alone when a
/// part has changed. Everything is in the session's own coordinates.
/// </para>
/// </summary>
public sealed class WalkGrid
{
    private static readonly Part updating = new("keeping up the map for walking"), making = new("making the map for walking"), blocking = new("what is blocked on that map"),
        column = new("reading a column of that map"), search = new("looking for a way");

    private readonly ISpatialService spatial;
    private readonly IGridCells[] parts;
    private readonly GridCells[] handed;
    // What the Engine said about each column asked of it, until the ground has changed there. Beyond the grid's box it answers too, but doesn't say what has changed, so that is
    // kept only until the grid is derived again.
    private readonly Dictionary<(long X, long Z), GridSupport[]> columns = [], beyond = [];
    private readonly Dictionary<PlanarNavCell, Rule> merged = [];
    // The boxes the Engine has from the parts, numbered from 1. What it said of the columns near them, null for one that isn't,
    // and which cells there they close, holds until the cells are published again.
    private NavigationArea[] solids = [];
    // The boxes that only cost more, by the parts' own numbers.
    private ulong[] dear = [];
    private readonly Dictionary<(long X, long Z), GridSupport[]?> besideSolid = [];
    private readonly HashSet<PlanarNavCell> inSolid = [];
    private bool derived;
    // Lists that searches have done with. What accepts a place may search again itself, so there can be several.
    private readonly Stack<List<(float Distance, Vector3 At)>> spare = [];
    private PlanarNavCell[] leadCells = [];
    private NavigationPathEdge[] leadEdges = [];
    private Vector3 about, pendingMin, pendingMax, pendingAbout;
    // How much higher the cells are numbered here than in the Engine's installed grid, which keeps its numbers when the origin
    // moves until another takes its place.
    private PlanarNavCell ahead;

    /// <summary>What the parts say of a cell together, and whose word it is: none, more than one of them blocks it.</summary>
    private readonly record struct Rule(NavigationTraversalCell Cell, GridCells? By);

    /// <param name="config">
    /// The Engine's own settings: the grid's id, its cells, the body that walks it, and how far above or below a floor a
    /// point may lie and still stand on it. A game whose walkers aim for the middle of a body sets SnapAbove past that.
    /// The Engine's MaximumDrop stays at 0.4 m whatever step the body has, so a game that sets the step sets the drop with it.
    /// It also looks for the next floor only one cell up or down: cells lower than a step need more VerticalSearchCells.
    /// Where there are slopes, pass it through <see cref="ForSlopes"/>.
    /// </param>
    /// <param name="spatial">The Engine's spatial service.</param>
    /// <param name="session">The session whose collision the grid is derived from.</param>
    /// <param name="parts">Everything that blocks cells or makes them costly on this grid.</param>
    /// <exception cref="ArgumentException">The grid drops less far than its body steps up, so that walkers would climb what they can't come down.</exception>
    public WalkGrid(ISpatialService spatial, SpatialSession session, CollisionNavigationConfig config, params IGridCells[] parts)
    {
        float step = config.Character.Surface.MaximumStepHeight;
        // As floats, because a game that gives both the same number means the same.
        if ((float)config.MaximumDrop < step)
            throw new ArgumentException(FormattableString.Invariant($"Walkers on grid {config.GridId} step up {step} m and drop only {config.MaximumDrop:0.###} m, so they would climb what they can't come down. Set MaximumDrop to at least the MaximumStepHeight of its Character."), nameof(config));
        this.spatial = spatial;
        Session = session;
        Config = config;
        this.parts = parts;
        handed = Array.ConvertAll(parts, _ => new GridCells(this));
    }

    /// <summary>
    /// The same settings for ground with slopes. A cell is stood in at the height of its middle, and a slope is higher at one edge of the
    /// cell and lower at the other. The Engine's own 0.1 m leaves whoever stands there off the grid. This raises SnapAbove and SnapBelow to
    /// what the steepest slope the body walks rises from a cell's middle to its corner. A game that asks for more keeps its own.
    /// </summary>
    public static CollisionNavigationConfig ForSlopes(in CollisionNavigationConfig config)
    {
        double rise = config.CellSize / 2 * Math.Sqrt(2) * Math.Tan(config.Character.Surface.MaximumSlopeRadians);
        return config with { SnapAbove = Math.Max(config.SnapAbove, rise), SnapBelow = Math.Max(config.SnapBelow, rise) };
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

    /// <summary>Goes up whenever <see cref="Column"/> may answer otherwise than before: another derivation, or other boxes as solid as a wall.</summary>
    internal ulong Ground { get; private set; }

    /// <summary>The box the grid covers.</summary>
    public Vector3 Min { get; private set; }
    public Vector3 Max { get; private set; }

    /// <summary>What the last derivation taken up cost and covered.</summary>
    public CollisionNavigationReplaceReceipt Installed { get; private set; }

    /// <summary>How many cells the parts block now one by one, how many only cost more, how many boxes close cells, and in how many a cell costs more.</summary>
    public int Blocked { get; private set; }
    public int Costly { get; private set; }
    public int Solids => solids.Length;
    public int CostlyBoxes => dear.Length;

    /// <summary>Whether a point has left the box behind, or the grid isn't usable at all.</summary>
    public bool Left(in GridReach reach, Vector3 feet)
    {
        if (Pending) return LeftFrom(pendingAbout, pendingMin.Y, reach, feet);
        return !Usable || LeftFrom(about, Min.Y, reach, feet);
    }

    /// <summary>
    /// Whether the ground has changed in the grid's box, or within about a cell of it, since the grid was derived, or since that was asked for if it isn't done yet. It asks the
    /// Engine. Solid meshes count and voxel ground too: what is dug, built, loaded or let go there. What changes elsewhere doesn't. Deriving the same box again then derives only the
    /// columns that have changed. A grid that isn't there hasn't changed: see <see cref="Usable"/>.
    /// </summary>
    public bool CollisionChanged => spatial.ReadCollisionNavigation(new CollisionNavigationReadRequest(Session, Id)).ChangedColumnCount > 0;

    /// <summary>
    /// Declares the grid invalid, as when what it covered has gone: it is out of date until derived again, and what the
    /// Engine said about its columns is forgotten.
    /// </summary>
    public void Invalidate()
    {
        Usable = Pending = false;
        columns.Clear();
        beyond.Clear();
        besideSolid.Clear();
        inSolid.Clear();
        Ground++;
        Revision++;
    }

    /// <summary>
    /// The world's origin has moved, so everything lies this much further on, and the same ground is walked. The Engine has to
    /// have moved it already. It moved its grid too, so when that is by whole cells nothing is asked of it, however large the grid,
    /// and only the cells are numbered anew here. Ground that changed since the grid was derived isn't taken in: that is for
    /// whoever derives it, as at any other time. A grid still being derived the Engine drops, so that one is asked for again.
    /// When the origin moves by a part of a cell, the whole grid is derived at once, which takes as long as the first time.
    /// </summary>
    public void MoveOrigin(Vector3 by)
    {
        // One that came just before the move is the one the Engine has moved.
        CollisionNavigationReplaceReceipt? came = Pending ? Arrived : null;
        if (came is { } arrived) Install(arrived);
        (bool usable, bool pending) = (Usable, Pending);
        (Vector3 nextMin, Vector3 nextMax, Vector3 nextAt) = (pendingMin + by, pendingMax + by, pendingAbout + by);
        (Vector3 min, Vector3 max, Vector3 at) = (Min + by, Max + by, about + by);
        Invalidate();
        if (usable && InCells(by) is PlanarNavCell cells)
        {
            (Min, Max, about, ahead, Usable) = (min, max, at, Plus(ahead, cells), true);
            foreach (GridCells part in handed) part.Move(by, cells);
            solids = Array.ConvertAll(solids, box => Moved(box, by));
            if (came is not null) PublishCells();
            else Merge();
        }
        else if (usable) Derive(min, max, at, deferred: false);
        if (pending) Derive(nextMin, nextMax, nextAt, deferred: true);
    }

    /// <summary>A way in whole cells, or none when it isn't that.</summary>
    private PlanarNavCell? InCells(Vector3 by)
    {
        (double x, double y, double z) = (by.X / Config.CellSize, by.Y / Config.CellSize, by.Z / Config.CellSize);
        return double.IsInteger(x) && double.IsInteger(y) && double.IsInteger(z) ? new((long)x, (long)y, (long)z) : null;
    }

    internal static PlanarNavCell Plus(PlanarNavCell cell, PlanarNavCell by) => new(cell.X + by.X, cell.Y + by.Y, cell.Z + by.Z);

    internal static NavigationArea Moved(NavigationArea box, Vector3 by) => box with { Min = box.Min + by, Max = box.Max + by };

    internal ISpatialService Spatial => spatial;

    /// <summary>What to add to the number of a cell that the Engine names on a way, to have the number it goes by here.</summary>
    internal PlanarNavCell Ahead => ahead != default && Pending && Arrived is not null ? default : ahead;

    /// <summary>A deferred grid that the Engine has put in the place of the one known here, and that isn't taken up yet.</summary>
    private CollisionNavigationReplaceReceipt? Arrived =>
        spatial.ReadCollisionNavigation(new CollisionNavigationReadRequest(Session, Id)).Installed is var installed
        && installed.NavigationRevision != Installed.NavigationRevision ? installed : null;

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
        using Timing timing = making.Time();
        // The last one asked for may have come already, and lies elsewhere than the one asked for now.
        if (deferred && Pending && Arrived is { } came) TakeUp(came);
        // The Engine keeps the boxes of whoever had this grid's number before.
        if (!derived) spatial.ClearNavigation(new NavigationClearRequest(Session, Id));
        derived = true;
        CollisionNavigationReplaceReceipt receipt = spatial.ReplaceCollisionNavigation(new CollisionNavigationReplaceRequest(Session, min, max, Config, deferred));
        (pendingMin, pendingMax, pendingAbout) = (min, max, feet);
        Pending = receipt.Pending;
        if (!Pending) TakeUp(receipt);
    }

    /// <summary>
    /// Call it each update before anyone walks. It takes up a finished derivation, and replaces the blocked and costly
    /// cells if that or a part has changed. Returns whether routes may have.
    /// </summary>
    public bool Update()
    {
        using Timing timing = updating.Time();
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
        using Timing timing = blocking.Time();
        for (int i = 0; i < parts.Length; i++)
        {
            GridCells part = handed[i];
            if (part.Revision == parts[i].Revision) continue;
            part.Clear();
            part.Revision = parts[i].Revision;
            parts[i].AddTo(part);
        }
        Merge();
        PlanarNavCell ours = Ahead, back = new(-ours.X, -ours.Y, -ours.Z);
        NavigationTraversalCell[] cells = [.. merged.Values.Select(rule => rule.Cell with { Cell = Plus(rule.Cell.Cell, back) })];
        if (cells.Length == 0) spatial.ClearNavigationTraversal(new NavigationTraversalClearRequest(Session, Id));
        else spatial.ReplaceNavigationTraversal(new NavigationTraversalReplaceRequest(Session, cells, Id));
        NavigationArea[] boxes = [.. handed.SelectMany(part => part.Solids).Select((box, i) => box with { Id = (ulong)i + 1 })];
        NavigationArea[] costs = [.. handed.SelectMany(part => part.Boxes)];
        ulong[] numbers = Array.ConvertAll(costs, box => box.Id);
        // It looks only at what lies elsewhere than before, whatever its number was.
        if (boxes.Length + solids.Length + costs.Length + dear.Length > 0)
            spatial.SetNavigationAreas(new NavigationAreasRequest(Session, (NavigationArea[])[.. boxes, .. costs], (ulong[])[.. solids.Skip(boxes.Length).Select(box => box.Id), .. dear.Except(numbers)], Id));
        if (!boxes.AsSpan().SequenceEqual(solids)) Ground++;
        solids = boxes;
        dear = numbers;
        besideSolid.Clear();
        inSolid.Clear();
        Blocked = cells.Count(cell => !cell.Allowed);
        Costly = cells.Length - Blocked;
        Revision++;
    }

    /// <summary>Puts what each part handed in together.</summary>
    private void Merge()
    {
        merged.Clear();
        foreach (GridCells part in handed)
            foreach (NavigationTraversalCell cell in part.Handed)
                if (!merged.TryGetValue(cell.Cell, out Rule other) || other.Cell.Allowed && (!cell.Allowed || cell.TraversalCost > other.Cell.TraversalCost))
                    merged[cell.Cell] = new(cell, part);
                else if (!cell.Allowed && other.By != part) merged[cell.Cell] = other with { By = null };
    }

    /// <summary>Takes the grid away, as when a game leaves the place it covered.</summary>
    public void Clear()
    {
        if (Usable || Pending || Revision > 0) spatial.ClearNavigation(new NavigationClearRequest(Session, Id));
        Invalidate();
        Installed = default;
        Blocked = Costly = 0;
        solids = [];
        dear = [];
    }

    public bool Covers(Vector3 point) => Usable
        && point.X >= Min.X && point.X <= Max.X && point.Y >= Min.Y && point.Y <= Max.Y && point.Z >= Min.Z && point.Z <= Max.Z;

    public (long X, long Z) ColumnAt(Vector3 point) => ((long)Math.Floor(point.X / Config.CellSize), (long)Math.Floor(point.Z / Config.CellSize));

    /// <summary>The first column of the grid's box, and the one after its last. It holds the whole of a cell the box ends in.</summary>
    internal (long X, long Z) First => ColumnAt(Min);
    internal (long X, long Z) End => ((long)Math.Ceiling(Max.X / Config.CellSize), (long)Math.Ceiling(Max.Z / Config.CellSize));

    /// <summary>The middle of a column at a height.</summary>
    public Vector3 Middle(long x, long z, float height) => new((float)((x + .5) * Config.CellSize), height, (float)((z + .5) * Config.CellSize));

    /// <summary>
    /// Everywhere in a column that the grid's body can stand, whether or not a part blocks it. The Engine is asked once,
    /// and again after a derivation that found other ground there. Beyond the grid's box that is after each one. Near a box
    /// that is as solid as a wall it is once for each time the cells are published: who passes the box stands aside of it.
    /// </summary>
    public ReadOnlySpan<GridSupport> Column(long x, long z)
    {
        if (BesideSolid(x, z) is GridSupport[] beside) return beside;
        if (columns.TryGetValue((x, z), out GridSupport[]? known) || beyond.TryGetValue((x, z), out known)) return known;
        ((long X, long Z) first, (long X, long Z) end) = (First, End);
        bool within = x >= first.X && x < end.X && z >= first.Z && z < end.Z;
        return (within ? columns : beyond)[(x, z)] = Supports(x, z, null);
    }

    /// <summary>What the Engine says of a column, and which cells of it are closed.</summary>
    private GridSupport[] Supports(long x, long z, HashSet<PlanarNavCell>? closed)
    {
        using Timing timing = column.Time();
        List<GridSupport> supports = [];
        foreach (CollisionNavigationSample sample in spatial.ExplainCollisionNavigationColumn(new CollisionNavigationColumnRequest(Session, x, z, Id)).Samples.Span)
        {
            if (sample.Outcome != CollisionNavigationSampleOutcome.Support || supports.Exists(support => support.Cell == sample.Cell)) continue;
            supports.Add(new GridSupport(sample.Cell, sample.Stand));
            if (!sample.Allowed) closed?.Add(sample.Cell);
        }
        return [.. supports];
    }

    /// <summary>A column so near a box that is as solid as a wall that a body in it could touch the box; none for any other.</summary>
    private GridSupport[]? BesideSolid(long x, long z)
    {
        if (solids.Length == 0) return null;
        if (!besideSolid.TryGetValue((x, z), out GridSupport[]? supports))
            besideSolid[(x, z)] = supports = NearSolid(Middle(x, z, 0f)) ? Supports(x, z, inSolid) : null;
        return supports;
    }

    /// <summary>
    /// The nearest ground to a point that nothing blocks and the game accepts, or none. Candidates are all on the grid, and are
    /// offered nearest first, until one is accepted.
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
    public bool Joined(Vector3 from, Vector3 to, uint mostVisited)
    {
        using Timing timing = search.Time();
        return spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(Session, from, to, 1f, mostVisited, Id)).Outcome == NavigationPathOutcome.Reached;
    }

    /// <summary>Whether a route runs from one point to another over no more than so many cells, so not round by another door.</summary>
    internal bool Leads(Vector3 from, Vector3 to, int cells, uint mostVisited)
    {
        using Timing timing = search.Time();
        NavigationStepResult found = spatial.EvaluateNavigationStep(new NavigationStepRequest(Session, from, to, 1f, mostVisited, Id), leadCells, leadEdges);
        if (found.Path.Length > leadCells.Length) leadCells = new PlanarNavCell[found.Path.Length * 2];
        if (found.Edges.Length > leadEdges.Length) leadEdges = new NavigationPathEdge[found.Edges.Length * 2];
        return found.Outcome == NavigationPathOutcome.Reached && found.Path.Length <= cells;
    }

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
        // The Engine tells of the ground beyond the box too, where no route goes.
        (long X, long Z) middle = ColumnAt(near), first = First, end = End;
        for (long z = Math.Max(first.Z, middle.Z - search.Rings); z < end.Z && z <= middle.Z + search.Rings; z++)
            for (long x = Math.Max(first.X, middle.X - search.Rings); x < end.X && x <= middle.X + search.Rings; x++)
                foreach (GridSupport support in Column(x, z))
                {
                    if (MathF.Abs(support.StandingY - near.Y) > search.Level || Blocks(support.Cell)) continue;
                    Vector3 at = support.Stand;
                    float distance = Vector3.Distance(at, near);
                    if (distance <= search.Within) found.Add((distance, at));
                }
        found.Sort(static (first, second) => first.Distance.CompareTo(second.Distance));
        return found;
    }

    /// <summary>Whether a part closes this cell now, by itself or with a box.</summary>
    public bool Blocks(PlanarNavCell cell) => merged.TryGetValue(cell, out Rule rule) && !rule.Cell.Allowed || InSolid(cell);

    /// <summary>Whether a box that is as solid as a wall closes a cell.</summary>
    private bool InSolid(PlanarNavCell cell) => BesideSolid(cell.X, cell.Z) is not null && inSolid.Contains(cell);

    /// <summary>Whether a column is so near a box that a body in it could touch the box.</summary>
    private bool NearSolid(Vector3 middle)
    {
        float reach = (float)(Config.Character.Shape.Radius + Config.CellSize);
        foreach (NavigationArea box in solids)
            if (Bodies.Planar(middle - (box.Min + box.Max) / 2f) <= Bodies.Planar(box.Max - box.Min) / 2f + reach) return true;
        return false;
    }

    /// <summary>
    /// The first open ground along a way from a point whose cell a part closes, through cells that part alone closes. None
    /// when another part blocks one of them, or the ground ends first. What a box closes is taken for the part's own.
    /// </summary>
    internal Vector3? Past(GridCells part, Vector3 from, Vector3 way)
    {
        float stride = (float)Config.CellSize / 2f;
        for (Vector3 at = from; ; at += way * stride)
        {
            if (StandsAt(at) is not GridSupport support) return null;
            at.Y = support.StandingY;
            bool listed = merged.TryGetValue(support.Cell, out Rule rule) && !rule.Cell.Allowed;
            if (!listed && !InSolid(support.Cell)) return at;
            if (listed && rule.By != part) return null;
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

    /// <summary>
    /// The feet of a body that moves by itself, at the height its cell is stood in. A round foot rides up over the edge of a step before
    /// its middle is past it, and is then higher or lower than the grid has anybody stand in that cell, by no more than the body can
    /// step. The feet as they are, when there is no such floor.
    /// </summary>
    internal Vector3 Settled(Vector3 feet)
    {
        if (StandsAt(feet) is not null) return feet;
        (long x, long z) = ColumnAt(feet);
        float off = (float)Config.Character.Surface.MaximumStepHeight, floor = feet.Y;
        foreach (GridSupport support in Column(x, z))
            if (MathF.Abs(support.StandingY - feet.Y) is float now && now <= off) (off, floor) = (now, support.StandingY);
        return feet with { Y = floor };
    }

    private void TakeUp(CollisionNavigationReplaceReceipt receipt)
    {
        Install(receipt);
        PublishCells();
    }

    /// <summary>Takes a grid for the one the Engine has now. It knows nothing of what the parts hand in until that is published.</summary>
    private void Install(CollisionNavigationReplaceReceipt receipt)
    {
        (Min, Max, about) = (pendingMin, pendingMax, pendingAbout);
        ForgetChanged();
        Installed = receipt;
        ahead = default;
        (Usable, Pending) = (true, false);
        Ground++;
        foreach (GridCells part in handed) part.Revision = null;
    }

    /// <summary>Forgets the columns where the ground is another than in the grid known until now, or all of them when the Engine can't say which those are.</summary>
    private void ForgetChanged()
    {
        beyond.Clear();
        if (columns.Count == 0) return;
        CollisionNavigationChangesResult changes = spatial.ReadCollisionNavigationChanges(new CollisionNavigationChangesRequest(Session, Installed.NavigationRevision, Id));
        if (changes.Everything) columns.Clear();
        else foreach (NavigationColumn changed in changes.Columns.Span) columns.Remove((changed.X, changed.Z));
    }

    private static bool LeftFrom(Vector3 about, float bottom, in GridReach reach, Vector3 feet) =>
        Bodies.Planar(feet - about) >= reach.MoveDistance || !KeepsHeight(bottom, reach, feet);

    /// <summary>Whether a box with this bottom still reaches far enough below and above a point.</summary>
    private static bool KeepsHeight(float bottom, in GridReach reach, Vector3 feet) =>
        feet.Y - bottom >= reach.Below && feet.Y - bottom <= reach.Below + reach.Slack;
}
