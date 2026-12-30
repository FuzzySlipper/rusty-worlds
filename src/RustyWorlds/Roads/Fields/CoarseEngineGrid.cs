using System.Globalization;
using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace RustyWorlds.Roads;

/// <summary>
/// Internal coarse-land adapter over Rusty Engine's <see cref="ISpatialService.ReplaceNavigation"/> and
/// <see cref="ISpatialService.RequestWeightedNavigationPath"/> in a dedicated <see cref="SpatialSession"/>.
/// <para>
/// Encapsulates the current 3x-stride edge-gate encoding (so bridges over underpasses never leak vertically and
/// blocked bank edges stay separated) plus build-time connected-component labels (for O(1) unreachable rejection during
/// map pointer previews). When the Engine exposes directed edges, diagonals, and components on <c>ReplaceNavigation</c>
/// (rusty-engine #13209), only this single internal class changes.
/// </para>
/// </summary>
internal sealed class CoarseEngineGrid : IDisposable
{
    private const int Stride = 3;
    private const double CostScale = 10.0;
    private const int MaxCachedQueries = 256;

    internal readonly record struct NodeKey(int Cx, int Cz, int Layer);

    internal sealed record CoarseNode(NodeKey Key, int Index, GroundPoint Point, double CostWeight, PlanarNavCell EngineCell);

    internal readonly record struct AnchorLink(CoarseNode Node, double LocalDistance, double LocalWeightCost);

    internal sealed record FieldPathResult(
        bool Reached,
        IReadOnlyList<Vector3> Points,
        IReadOnlyList<Gate> Gates,
        double SmoothedLength,
        string? WhyNot,
        IReadOnlyList<RouteRefusal> Refusals);

    private sealed record CrossingSpan(
        FieldCrossing Crossing,
        CoarseNode NodeA,
        CoarseNode NodeB,
        PlanarNavCell[] Cells);

    private readonly ISpatialService spatial;
    private readonly SpatialSession session;
    private readonly IOpenGround ground;
    private readonly double cellSize;
    private readonly int minCx, maxCx, minCz, maxCz;

    private readonly List<CoarseNode> nodes = [];
    private readonly Dictionary<NodeKey, CoarseNode> nodeByKey = [];
    private readonly Dictionary<PlanarNavCell, CoarseNode> nodeByEngineCell = [];
    private readonly Dictionary<PlanarNavCell, CrossingSpan> crossingByEngineCell = [];
    private readonly HashSet<NodeKey> splitCells = [];
    private readonly List<CrossingSpan> admittedCrossings = [];
    private readonly List<RouteRefusal> crossingRefusals = [];
    private readonly HashSet<(string Where, string Why)> seenCrossingRefusals = [];
    private readonly Dictionary<(int From, int To), PlanarNavCell[]?> pathCache = [];
    private readonly Queue<(int From, int To)> pathCacheOrder = new();
    private int[] componentOf = [];
    private uint maxVisited;
    private bool disposed;

    internal CoarseEngineGrid(ISpatialService spatial, IOpenGround ground)
    {
        this.spatial = spatial;
        this.ground = ground;
        cellSize = ground.CellSize;
        if (!(cellSize > 0) || double.IsInfinity(cellSize))
            throw new ArgumentOutOfRangeException(nameof(ground), $"IOpenGround.CellSize must be positive and finite, not {cellSize}.");
        minCx = (int)Math.Floor(Math.Min(ground.Min.X, ground.Max.X) / cellSize);
        maxCx = (int)Math.Ceiling(Math.Max(ground.Min.X, ground.Max.X) / cellSize) - 1;
        minCz = (int)Math.Floor(Math.Min(ground.Min.Y, ground.Max.Y) / cellSize);
        maxCz = (int)Math.Ceiling(Math.Max(ground.Min.Y, ground.Max.Y) / cellSize) - 1;
        if (maxCx < minCx || maxCz < minCz)
            throw new ArgumentException("IOpenGround bounds must cover at least one coarse cell.", nameof(ground));

        session = spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
    }

    internal ulong GroundRevision { get; private set; }
    internal ulong PolicyRevision { get; private set; }
    internal string ModeKey { get; private set; } = "";
    internal bool IsBuilt { get; private set; }
    internal int NodeCount => nodes.Count;
    internal IReadOnlyList<RouteRefusal> CrossingRefusals => crossingRefusals;

    internal bool Matches(IFieldRoutePolicy policy) =>
        IsBuilt
        && GroundRevision == ground.Revision
        && PolicyRevision == policy.PolicyRevision
        && string.Equals(ModeKey, policy.ModeKey, StringComparison.Ordinal);

    internal void Build(IFieldRoutePolicy policy, double queryTime)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        nodes.Clear();
        nodeByKey.Clear();
        nodeByEngineCell.Clear();
        crossingByEngineCell.Clear();
        splitCells.Clear();
        admittedCrossings.Clear();
        crossingRefusals.Clear();
        seenCrossingRefusals.Clear();
        pathCache.Clear();
        pathCacheOrder.Clear();

        List<PlanarNavCell> engineCells = [];
        List<NavigationTraversalCell> overlay = [];
        HashSet<PlanarNavCell> emitted = [];

        SurfaceBuffer surfaceBuf = default;

        // 1. Inspect every coarse cell and each surface layer within it.
        for (int cz = minCz; cz <= maxCz; cz++)
        {
            double midZ = (cz + 0.5) * cellSize;
            for (int cx = minCx; cx <= maxCx; cx++)
            {
                double midX = (cx + 0.5) * cellSize;
                int count = ground.SurfacesAt(midX, midZ, surfaceBuf);
                for (int s = 0; s < count; s++)
                {
                    GroundSurface surface = surfaceBuf[s];
                    if (surface.Layer < 0) continue;
                    GroundPoint center = new(new Vector3((float)midX, surface.Elevation, (float)midZ), surface.Layer, surface.Kind);

                    if (!IsSurfaceAllowed(surface, center, policy, out _, out double areaCost))
                        continue;

                    // A coarse cell containing both banks of a river or split by a barrier must NOT connect them.
                    if (IsCellSplitByBarrier(cx, cz, center, policy, out _))
                    {
                        splitCells.Add(new NodeKey(cx, cz, surface.Layer));
                        continue;
                    }

                    double weight = Math.Max(1.0, policy.FieldCostWeight(surface) * areaCost);
                    PlanarNavCell engineCell = new((long)cx * Stride, (long)surface.Layer * Stride, (long)cz * Stride);
                    CoarseNode node = new(new NodeKey(cx, cz, surface.Layer), nodes.Count, center, weight, engineCell);
                    nodes.Add(node);
                    nodeByKey[node.Key] = node;
                    nodeByEngineCell[engineCell] = node;
                    AddEngineCell(engineCell, ScaleCost(weight), engineCells, overlay, emitted);
                }
            }
        }

        DisjointSet dsu = new(nodes.Count);

        // 2. Admit cardinal edges between neighboring coarse nodes when local checks pass in BOTH directions.
        //    (Until Engine exposes directed edges on ReplaceNavigation, steep one-way drops are refused both ways.)
        ReadOnlySpan<(int Dx, int Dz)> dirs = [(1, 0), (0, 1)];
        for (int i = 0; i < nodes.Count; i++)
        {
            CoarseNode a = nodes[i];
            for (int d = 0; d < dirs.Length; d++)
            {
                int nx = a.Key.Cx + dirs[d].Dx;
                int nz = a.Key.Cz + dirs[d].Dz;
                if (nx > maxCx || nz > maxCz) continue;

                // Same-layer neighbor first, then adjacent layer (+/-1) for real bridge ramps.
                for (int dl = -1; dl <= 1; dl++)
                {
                    int targetLayer = a.Key.Layer + dl;
                    if (targetLayer < 0) continue;
                    if (!nodeByKey.TryGetValue(new NodeKey(nx, nz, targetLayer), out CoarseNode? b)) continue;

                    // Prevent cross-layer ramp cells from sharing an axis edge with a same-layer underpass edge.
                    if (dl != 0 && (nodeByKey.ContainsKey(new NodeKey(nx, nz, a.Key.Layer)) || nodeByKey.ContainsKey(new NodeKey(a.Key.Cx, a.Key.Cz, targetLayer))))
                        continue;

                    if (!CheckBidirectionalStep(a.Point, b.Point, policy, out _))
                        continue;

                    long y0 = a.EngineCell.Y;
                    long y1 = b.EngineCell.Y;
                    int stepY = Math.Sign(y1 - y0);
                    PlanarNavCell gate1 = new(a.EngineCell.X + dirs[d].Dx, y0 + stepY, a.EngineCell.Z + dirs[d].Dz);
                    PlanarNavCell gate2 = new(a.EngineCell.X + 2 * dirs[d].Dx, y0 + 2 * stepY, a.EngineCell.Z + 2 * dirs[d].Dz);
                    ulong edgeCost = ScaleCost((a.CostWeight + b.CostWeight) * 0.5);
                    AddEngineCell(gate1, edgeCost, engineCells, overlay, emitted);
                    AddEngineCell(gate2, edgeCost, engineCells, overlay, emitted);
                    dsu.Union(a.Index, b.Index);
                }
            }
        }

        // 3. Admit permitted FieldCrossings (narrow footbridges, fords, crossing decks spanning split cells).
        IReadOnlyList<FieldCrossing> crossings = ground.Crossings;
        for (int c = 0; c < crossings.Count; c++)
        {
            FieldCrossing crossing = crossings[c];
            if (crossing.Width < policy.BodyWidth)
            {
                RecordCrossingRefusal(crossing.Name, string.Create(CultureInfo.InvariantCulture,
                    $"too narrow ({crossing.Width:0.##} m < {policy.BodyWidth:0.##} m)"));
                continue;
            }
            if (!policy.KnownMayCross(crossing, queryTime, out string? knownWhy))
            {
                RecordCrossingRefusal(crossing.Name, string.IsNullOrWhiteSpace(knownWhy) ? $"{crossing.Name} is closed" : knownWhy);
                continue;
            }
            if (IsCrossingBlockedByKnownArea(crossing, policy, out string? areaWhy))
            {
                RecordCrossingRefusal(crossing.Name, areaWhy!);
                continue;
            }

            List<AnchorLink> anchorsA = AnchorPoint(new GroundPoint(crossing.ApproachA, crossing.LayerA, crossing.Kind), policy);
            List<AnchorLink> anchorsB = AnchorPoint(new GroundPoint(crossing.ApproachB, crossing.LayerB, crossing.Kind), policy);
            if (anchorsA.Count == 0 || anchorsB.Count == 0)
            {
                RecordCrossingRefusal(crossing.Name, "approach is not locally reachable");
                continue;
            }

            // Prefer a crossing anchor pair aligned along X or Z so the crossing bridge runs straight across split cells.
            (CoarseNode nodeA, CoarseNode nodeB) = PickBestCrossingNodes(anchorsA, anchorsB);
            if (nodeA.Index == nodeB.Index) continue;

            PlanarNavCell[] spanCells = BuildCrossingBridgeCells(nodeA.EngineCell, nodeB.EngineCell, crossing.CrossingLayer, emitted);
            if (spanCells.Length == 0)
            {
                RecordCrossingRefusal(crossing.Name, "crossing span could not be placed on coarse grid");
                continue;
            }

            CrossingSpan span = new(crossing, nodeA, nodeB, spanCells);
            admittedCrossings.Add(span);
            ulong spanCost = ScaleCost(crossing.CostFactor);
            for (int k = 0; k < spanCells.Length; k++)
            {
                crossingByEngineCell[spanCells[k]] = span;
                AddEngineCell(spanCells[k], spanCost, engineCells, overlay, emitted);
            }
            dsu.Union(nodeA.Index, nodeB.Index);
        }

        // 4. Snapshot component labels for O(1) unreachable rejection.
        componentOf = new int[nodes.Count];
        for (int i = 0; i < nodes.Count; i++) componentOf[i] = dsu.Find(i);

        // 5. Publish to Engine's Spatial.ReplaceNavigation + ReplaceNavigationTraversal.
        if (engineCells.Count > 0)
        {
            spatial.ReplaceNavigation(new NavigationReplaceRequest(
                session,
                new PlanarNavConfig(1, cellSize / Stride, 16, 1),
                engineCells.ToArray()));
            spatial.ReplaceNavigationTraversal(new NavigationTraversalReplaceRequest(session, overlay.ToArray(), 1));
        }
        else
        {
            spatial.ClearNavigation(new NavigationClearRequest(session, 1));
        }

        maxVisited = (uint)Math.Clamp(engineCells.Count * 2 + 256, 1024, 2_000_000);
        GroundRevision = ground.Revision;
        PolicyRevision = policy.PolicyRevision;
        ModeKey = policy.ModeKey;
        IsBuilt = true;
    }

    /// <summary>Validates that a real world <paramref name="spot"/> stands on legal open ground for <paramref name="policy"/>.</summary>
    internal bool TryResolveLegalPoint(in Spot spot, int? preferredLayer, IFieldRoutePolicy policy, out GroundPoint resolved, out string? whyNot)
    {
        if (!string.Equals(spot.Place, ground.Place, StringComparison.Ordinal))
        {
            resolved = default;
            whyNot = $"spot lies in '{spot.Place}', not '{ground.Place}'";
            return false;
        }
        float minX = MathF.Min(ground.Min.X, ground.Max.X);
        float maxX = MathF.Max(ground.Min.X, ground.Max.X);
        float minZ = MathF.Min(ground.Min.Y, ground.Max.Y);
        float maxZ = MathF.Max(ground.Min.Y, ground.Max.Y);
        if (spot.Feet.X < minX || spot.Feet.X > maxX || spot.Feet.Z < minZ || spot.Feet.Z > maxZ)
        {
            resolved = default;
            whyNot = "point lies outside open ground";
            return false;
        }

        SurfaceBuffer buf = default;
        int count = ground.SurfacesAt(spot.Feet.X, spot.Feet.Z, buf);
        if (count == 0)
        {
            resolved = default;
            whyNot = "no ground surface exists here";
            return false;
        }

        int chosen = -1;
        if (preferredLayer is int targetLayer)
        {
            for (int i = 0; i < count; i++)
                if (buf[i].Layer == targetLayer) { chosen = i; break; }
            if (chosen < 0)
            {
                resolved = default;
                whyNot = $"no ground surface at layer {targetLayer}";
                return false;
            }
        }
        else
        {
            float bestDiff = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                float diff = MathF.Abs(buf[i].Elevation - spot.Feet.Y);
                if (diff < bestDiff) { bestDiff = diff; chosen = i; }
            }
            // Check surface legality first when only one surface exists (e.g. a water bed below y=0 reports "deep water").
            GroundSurface nearest = buf[chosen];
            GroundPoint nearestPt = new(spot.Feet with { Y = nearest.Elevation }, nearest.Layer, nearest.Kind);
            if (!IsSurfaceAllowed(nearest, nearestPt, policy, out string? surfaceWhy, out _))
            {
                if (count == 1 || bestDiff <= policy.MaxJoinElevationDiff)
                {
                    resolved = default;
                    whyNot = surfaceWhy;
                    return false;
                }
            }
            if (bestDiff > policy.MaxJoinElevationDiff)
            {
                resolved = default;
                whyNot = string.Create(CultureInfo.InvariantCulture,
                    $"elevation {spot.Feet.Y:0.##} m does not meet ground at {nearest.Elevation:0.##} m");
                return false;
            }
        }

        GroundSurface surface = buf[chosen];
        GroundPoint point = new(spot.Feet with { Y = surface.Elevation }, surface.Layer, surface.Kind);
        if (!IsSurfaceAllowed(surface, point, policy, out whyNot, out _))
        {
            resolved = default;
            return false;
        }

        resolved = point;
        whyNot = null;
        return true;
    }

    /// <summary>Finds locally reachable intact coarse nodes on the same bank and layer as <paramref name="point"/>.</summary>
    internal List<AnchorLink> AnchorPoint(in GroundPoint point, IFieldRoutePolicy policy)
    {
        List<AnchorLink> result = [];
        int cx = (int)Math.Floor(point.Feet.X / cellSize);
        int cz = (int)Math.Floor(point.Feet.Z / cellSize);

        // Check containing cell and its 8 neighbors (crucial when standing on a bank inside a river-split cell).
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                NodeKey key = new(cx + dx, cz + dz, point.Layer);
                if (!nodeByKey.TryGetValue(key, out CoarseNode? node)) continue;
                if (!CheckBidirectionalStep(point, node.Point, policy, out _)) continue;
                double dist = Road.Flat(point.Feet, node.Point.Feet);
                double wCost = IntegrateWeightedCost(point, node.Point, policy);
                result.Add(new AnchorLink(node, dist, wCost));
            }
        }

        result.Sort(static (a, b) =>
        {
            int cmp = a.LocalWeightCost.CompareTo(b.LocalWeightCost);
            if (cmp != 0) return cmp;
            cmp = a.LocalDistance.CompareTo(b.LocalDistance);
            return cmp != 0 ? cmp : a.Node.Index.CompareTo(b.Node.Index);
        });
        return result;
    }

    /// <summary>Whether two anchored coarse nodes belong to the same connected component (O(1)).</summary>
    internal bool SameComponent(CoarseNode a, CoarseNode b) => componentOf[a.Index] == componentOf[b.Index];

    /// <summary>Component id of an anchored coarse node.</summary>
    internal int ComponentOf(CoarseNode node) => componentOf[node.Index];

    /// <summary>
    /// Finds a smoothed, locally verified open-ground path between two legal <see cref="GroundPoint"/>s using the Engine's
    /// weighted A* search (<see cref="ISpatialService.RequestWeightedNavigationPath"/>).
    /// </summary>
    internal FieldPathResult FindPath(in GroundPoint from, in GroundPoint to, IFieldRoutePolicy policy)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        // Same spot on the same layer: trivial 0-length arrival.
        double flatDistance = Road.Flat(from.Feet, to.Feet);
        if (from.Layer == to.Layer && flatDistance <= TravelMath.SameMetres)
            return new FieldPathResult(true, [from.Feet], [], 0, null, []);

        // Local short-range direct check (e.g. same bank inside one split coarse cell) before touching coarse anchors.
        bool shortDirect = from.Layer == to.Layer && flatDistance <= cellSize * 2.5
            && CheckBidirectionalStep(from, to, policy, out _);

        List<AnchorLink> startAnchors = AnchorPoint(from, policy);
        List<AnchorLink> goalAnchors = AnchorPoint(to, policy);

        if (startAnchors.Count == 0 || goalAnchors.Count == 0)
        {
            if (shortDirect)
                return new FieldPathResult(true, [from.Feet, to.Feet], [], flatDistance, null, []);
            string why = startAnchors.Count == 0
                ? "start point cannot reach connected open ground"
                : "destination cannot be reached from connected open ground";
            return new FieldPathResult(false, [], [], 0, why, BuildUnreachableRefusals(from, to, policy, why));
        }

        // Fast O(1) connected-component check across anchor pairs BEFORE any long-range probe or Engine search.
        (AnchorLink Start, AnchorLink Goal)? bestPair = null;
        double bestPairHeuristic = double.PositiveInfinity;
        int startLimit = Math.Min(startAnchors.Count, 3);
        int goalLimit = Math.Min(goalAnchors.Count, 3);
        for (int i = 0; i < startLimit; i++)
        {
            for (int j = 0; j < goalLimit; j++)
            {
                if (!SameComponent(startAnchors[i].Node, goalAnchors[j].Node)) continue;
                double est = startAnchors[i].LocalWeightCost + goalAnchors[j].LocalWeightCost
                    + Road.Flat(startAnchors[i].Node.Point.Feet, goalAnchors[j].Node.Point.Feet);
                if (est < bestPairHeuristic)
                {
                    bestPairHeuristic = est;
                    bestPair = (startAnchors[i], goalAnchors[j]);
                }
            }
        }

        if (bestPair is null)
        {
            if (shortDirect)
                return new FieldPathResult(true, [from.Feet, to.Feet], [], flatDistance, null, []);
            string why = "no connected open-ground path reaches the destination";
            return new FieldPathResult(false, [], [], 0, why, BuildUnreachableRefusals(from, to, policy, why));
        }

        // Query Engine weighted A* (reusing cached coarse cell path for repeated pointer previews).
        PlanarNavCell[]? rawPath = QueryEnginePath(bestPair.Value.Start.Node, bestPair.Value.Goal.Node);
        if (rawPath is null)
        {
            if (shortDirect)
                return new FieldPathResult(true, [from.Feet, to.Feet], [], flatDistance, null, []);
            string why = "Engine navigation search found no open-ground path";
            return new FieldPathResult(false, [], [], 0, why, BuildUnreachableRefusals(from, to, policy, why));
        }

        // Decode Engine cell path into real ground points, preserving pinned FieldCrossing approaches & midpoints.
        (List<GroundPoint> decoded, List<(int PointIndex, FieldCrossing Crossing)> crossingsOnPath) = DecodePath(from, to, rawPath);

        // Smooth away 4-neighbor staircase inflation using local-checked, cost-preserving string pulling.
        (List<Vector3> smoothed, List<Gate> gates, double length, double smoothedWeightCost) =
            SmoothPath(decoded, crossingsOnPath, policy);

        // If a direct clear straight chord is strictly no worse in weighted terrain cost (e.g. straight diagonal walk
        // across uniform open ground), prefer the exact straight line (zero grid distortion).
        if (crossingsOnPath.Count == 0 && from.Layer == to.Layer && smoothed.Count > 2
            && CheckBidirectionalStep(from, to, policy, out _))
        {
            double directWeightCost = IntegrateWeightedCost(from, to, policy);
            if (directWeightCost <= smoothedWeightCost + 1e-6)
                return new FieldPathResult(true, [from.Feet, to.Feet], [], flatDistance, null, []);
        }

        return new FieldPathResult(true, smoothed, gates, length, null, []);
    }

    private PlanarNavCell[]? QueryEnginePath(CoarseNode start, CoarseNode goal)
    {
        if (start.Index == goal.Index) return [start.EngineCell];
        (int From, int To) key = (start.Index, goal.Index);
        if (pathCache.TryGetValue(key, out PlanarNavCell[]? cached)) return cached;

        NavigationWeightedPathResult result = spatial.RequestWeightedNavigationPath(
            new NavigationWeightedPathRequest(session, start.EngineCell, goal.EngineCell, maxVisited, 1));
        PlanarNavCell[]? path = result.Outcome == NavigationPathOutcome.Reached ? result.Path.ToArray() : null;

        if (pathCacheOrder.Count >= MaxCachedQueries)
        {
            (int, int) oldest = pathCacheOrder.Dequeue();
            pathCache.Remove(oldest);
        }
        pathCache[key] = path;
        pathCacheOrder.Enqueue(key);
        return path;
    }

    private (List<GroundPoint> Points, List<(int Index, FieldCrossing Crossing)> Crossings) DecodePath(
        in GroundPoint from,
        in GroundPoint to,
        PlanarNavCell[] raw)
    {
        List<GroundPoint> pts = [from];
        List<(int Index, FieldCrossing Crossing)> gates = [];
        CrossingSpan? activeSpan = null;
        CoarseNode? lastNode = null;

        for (int i = 0; i < raw.Length; i++)
        {
            PlanarNavCell cell = raw[i];
            if (crossingByEngineCell.TryGetValue(cell, out CrossingSpan? span))
            {
                if (!ReferenceEquals(span, activeSpan))
                {
                    activeSpan = span;
                    bool forward = lastNode is not null && lastNode.Index == span.NodeA.Index;
                    FieldCrossing c = span.Crossing;
                    GroundPoint entry = new(forward ? c.ApproachA : c.ApproachB, forward ? c.LayerA : c.LayerB, c.Kind);
                    GroundPoint mid = new(c.Midpoint, c.CrossingLayer, c.Kind);
                    GroundPoint exit = new(forward ? c.ApproachB : c.ApproachA, forward ? c.LayerB : c.LayerA, c.Kind);

                    AppendDistinct(pts, entry);
                    // Place the Gate on the dry entry bank so an unexpected washout stops the traveller before water.
                    gates.Add((pts.Count - 1, c));
                    AppendDistinct(pts, mid);
                    AppendDistinct(pts, exit);
                }
                continue;
            }

            activeSpan = null;
            if (nodeByEngineCell.TryGetValue(cell, out CoarseNode? node))
            {
                lastNode = node;
                AppendDistinct(pts, node.Point);
            }
        }

        AppendDistinct(pts, to);
        return (pts, gates);
    }

    private (List<Vector3> Points, List<Gate> Gates, double Length, double WeightCost) SmoothPath(
        List<GroundPoint> rawPoints,
        List<(int Index, FieldCrossing Crossing)> crossings,
        IFieldRoutePolicy policy)
    {
        // Pin start, end, every crossing entry/midpoint/exit, and every layer transition.
        HashSet<int> pinned = [0, rawPoints.Count - 1];
        Dictionary<int, FieldCrossing> crossingAtRaw = [];
        foreach ((int idx, FieldCrossing crossing) in crossings)
        {
            pinned.Add(idx);
            crossingAtRaw[idx] = crossing;
            if (idx + 1 < rawPoints.Count) pinned.Add(idx + 1);
            if (idx + 2 < rawPoints.Count) pinned.Add(idx + 2);
        }
        for (int i = 1; i < rawPoints.Count; i++)
        {
            if (rawPoints[i].Layer != rawPoints[i - 1].Layer)
            {
                pinned.Add(i - 1);
                pinned.Add(i);
            }
        }

        List<int> pinOrder = [.. pinned];
        pinOrder.Sort();

        List<GroundPoint> kept = [rawPoints[0]];
        Dictionary<int, FieldCrossing> crossingAtKept = [];
        if (crossingAtRaw.TryGetValue(0, out FieldCrossing? atZero)) crossingAtKept[0] = atZero;

        for (int p = 0; p + 1 < pinOrder.Count; p++)
        {
            int segStart = pinOrder[p];
            int segEnd = pinOrder[p + 1];
            bool insideCrossing = crossingAtRaw.ContainsKey(segStart)
                || (segStart > 0 && crossingAtRaw.ContainsKey(segStart - 1));

            if (insideCrossing || segEnd <= segStart + 1 || rawPoints[segStart].Layer != rawPoints[segEnd].Layer)
            {
                for (int k = segStart + 1; k <= segEnd; k++)
                {
                    int addedIdx = AppendKept(kept, rawPoints[k]);
                    if (crossingAtRaw.TryGetValue(k, out FieldCrossing? c)) crossingAtKept[addedIdx] = c;
                }
                continue;
            }

            // Precompute cumulative local weighted cost along this pinned stretch so string pulling never drags a path
            // across costly mud/marsh just to shorten geometric distance.
            double[] cumCost = new double[segEnd - segStart + 1];
            for (int k = segStart; k < segEnd; k++)
                cumCost[k - segStart + 1] = cumCost[k - segStart] + IntegrateWeightedCost(rawPoints[k], rawPoints[k + 1], policy);

            int cur = segStart;
            while (cur < segEnd)
            {
                int next = cur + 1;
                for (int cand = segEnd; cand >= cur + 2; cand--)
                {
                    if (!CheckBidirectionalStep(rawPoints[cur], rawPoints[cand], policy, out _)) continue;
                    double chordCost = IntegrateWeightedCost(rawPoints[cur], rawPoints[cand], policy);
                    double subPathCost = cumCost[cand - segStart] - cumCost[cur - segStart];
                    if (chordCost <= subPathCost + 1e-6)
                    {
                        next = cand;
                        break;
                    }
                }
                int addedIdx = AppendKept(kept, rawPoints[next]);
                if (crossingAtRaw.TryGetValue(next, out FieldCrossing? c)) crossingAtKept[addedIdx] = c;
                cur = next;
            }
        }

        // Convert to flat polyline + crossing Gates placed at exact cumulative flat metres along the smoothed way.
        List<Vector3> worldPts = [];
        List<Gate> resultGates = [];
        double totalLength = 0;
        double totalWeight = 0;

        for (int i = 0; i < kept.Count; i++)
        {
            if (i > 0)
            {
                double segLen = Road.Flat(kept[i - 1].Feet, kept[i].Feet);
                if (segLen <= TravelMath.SameMetres)
                {
                    if (crossingAtKept.TryGetValue(i, out FieldCrossing? sameSpotCrossing))
                        resultGates.Add(new Gate(sameSpotCrossing.Name, totalLength));
                    continue;
                }
                totalLength += segLen;
                totalWeight += IntegrateWeightedCost(kept[i - 1], kept[i], policy);
            }
            worldPts.Add(kept[i].Feet);
            if (crossingAtKept.TryGetValue(i, out FieldCrossing? crossing))
                resultGates.Add(new Gate(crossing.Name, totalLength));
        }

        return (worldPts, resultGates, totalLength, totalWeight);
    }

    private static int AppendKept(List<GroundPoint> kept, in GroundPoint pt)
    {
        if (kept.Count > 0 && kept[^1].Layer == pt.Layer && Road.Flat(kept[^1].Feet, pt.Feet) <= TravelMath.SameMetres)
            return kept.Count - 1;
        kept.Add(pt);
        return kept.Count - 1;
    }

    private static void AppendDistinct(List<GroundPoint> pts, in GroundPoint pt)
    {
        if (pts.Count > 0 && pts[^1].Layer == pt.Layer && Road.Flat(pts[^1].Feet, pt.Feet) <= TravelMath.SameMetres)
            return;
        pts.Add(pt);
    }

    private bool IsCellSplitByBarrier(int cx, int cz, in GroundPoint center, IFieldRoutePolicy policy, out string? whyNot)
    {
        double minX = cx * cellSize;
        double maxX = (cx + 1) * cellSize;
        double minZ = cz * cellSize;
        double maxZ = (cz + 1) * cellSize;
        double inset = cellSize * 0.12;
        double midX = (minX + maxX) * 0.5;
        double midZ = (minZ + maxZ) * 0.5;

        ReadOnlySpan<(double X, double Z)> probes =
        [
            (minX + inset, midZ),
            (maxX - inset, midZ),
            (midX, minZ + inset),
            (midX, maxZ - inset),
        ];

        SurfaceBuffer buf = default;
        for (int i = 0; i < probes.Length; i++)
        {
            int count = ground.SurfacesAt(probes[i].X, probes[i].Z, buf);
            for (int s = 0; s < count; s++)
            {
                if (buf[s].Layer != center.Layer) continue;
                GroundPoint edgePt = new(new Vector3((float)probes[i].X, buf[s].Elevation, (float)probes[i].Z), buf[s].Layer, buf[s].Kind);
                if (!IsSurfaceAllowed(buf[s], edgePt, policy, out _, out _)) continue;
                // A passable bank inside this coarse cell cannot reach the cell center -> the cell spans a barrier!
                if (!CheckBidirectionalStep(center, edgePt, policy, out string? splitReason))
                {
                    whyNot = splitReason ?? "water or barrier splits cell";
                    return true;
                }
            }
        }

        whyNot = null;
        return false;
    }

    /// <summary>
    /// Verifies local traversability along the segment between <paramref name="a"/> and <paramref name="b"/>
    /// in a single pass enforcing both directions (checking water, closed known areas, mode surface rules, slope,
    /// symmetric climb/drop limits, and game local rules).
    /// </summary>
    internal bool CheckBidirectionalStep(in GroundPoint a, in GroundPoint b, IFieldRoutePolicy policy, out string? whyNot)
    {
        double flat = Road.Flat(a.Feet, b.Feet);
        if (flat <= TravelMath.SameMetres)
        {
            double dy0 = (double)b.Feet.Y - a.Feet.Y;
            if (Math.Abs(dy0) > policy.MaxStepUp)
            {
                whyNot = dy0 < 0 ? "too steep to come down" : "too steep to climb";
                return false;
            }
            whyNot = null;
            return true;
        }

        double step = Math.Max(0.2, ground.LocalCheckStep);
        int samples = Math.Max(2, (int)Math.Ceiling(flat / step));
        double maxTanSlope = Math.Tan(Math.Clamp(policy.MaxSlopeRadians, 0.01, Math.PI * 0.49));
        SurfaceBuffer buf = default;

        GroundPoint prev = a;
        for (int i = 1; i <= samples; i++)
        {
            double t = (double)i / samples;
            double x = a.Feet.X + (b.Feet.X - a.Feet.X) * t;
            double z = a.Feet.Z + (b.Feet.Z - a.Feet.Z) * t;
            float expectedY = (float)(a.Feet.Y + (b.Feet.Y - a.Feet.Y) * t);

            GroundPoint cur;
            if (i == samples)
            {
                cur = b;
            }
            else
            {
                int count = ground.SurfacesAt(x, z, buf);
                ReadOnlySpan<GroundSurface> surfaceSpan = buf;
                if (!TryPickTransitionSurface(surfaceSpan[..count], a.Layer, b.Layer, expectedY, out GroundSurface surface))
                {
                    whyNot = "no continuous surface across step";
                    return false;
                }
                cur = new GroundPoint(new Vector3((float)x, surface.Elevation, (float)z), surface.Layer, surface.Kind);
                if (!IsSurfaceAllowed(surface, cur, policy, out whyNot, out _))
                    return false;
            }

            double segFlat = Road.Flat(prev.Feet, cur.Feet);
            double dy = (double)cur.Feet.Y - prev.Feet.Y;
            if (dy > policy.MaxStepUp && (segFlat <= TravelMath.SameMetres || dy / segFlat > maxTanSlope))
            {
                whyNot = "too steep to climb";
                return false;
            }
            // Symmetric check: drops steeper than MaxStepUp are blocked both ways until Engine exposes directed edges
            // on ReplaceNavigation (rusty-engine #13209).
            if (-dy > Math.Min(policy.MaxDrop, policy.MaxStepUp) && (segFlat <= TravelMath.SameMetres || -dy / segFlat > maxTanSlope))
            {
                whyNot = "too steep to come down";
                return false;
            }
            if (!ground.AllowsLocalStep(prev, cur, out string? localWhy))
            {
                whyNot = string.IsNullOrWhiteSpace(localWhy) ? "blocked by local terrain check" : localWhy;
                return false;
            }
            if (!ground.AllowsLocalStep(cur, prev, out string? revWhy))
            {
                whyNot = string.IsNullOrWhiteSpace(revWhy) ? "too steep to come down" : revWhy;
                return false;
            }
            prev = cur;
        }

        whyNot = null;
        return true;
    }

    private static bool TryPickTransitionSurface(
        ReadOnlySpan<GroundSurface> surfaces,
        int layerA,
        int layerB,
        float expectedY,
        out GroundSurface chosen)
    {
        int best = -1;
        float bestDiff = float.PositiveInfinity;
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i].Layer != layerA && surfaces[i].Layer != layerB) continue;
            float diff = MathF.Abs(surfaces[i].Elevation - expectedY);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                best = i;
            }
        }
        if (best < 0)
        {
            chosen = default;
            return false;
        }
        chosen = surfaces[best];
        return true;
    }

    private double IntegrateWeightedCost(in GroundPoint a, in GroundPoint b, IFieldRoutePolicy policy)
    {
        double flat = Road.Flat(a.Feet, b.Feet);
        if (flat <= TravelMath.SameMetres) return 0;
        double step = Math.Max(0.25, ground.LocalCheckStep);
        int samples = Math.Max(1, (int)Math.Ceiling(flat / step));
        double segLen = flat / samples;
        SurfaceBuffer buf = default;

        double total = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = (i + 0.5) / samples;
            double x = a.Feet.X + (b.Feet.X - a.Feet.X) * t;
            double z = a.Feet.Z + (b.Feet.Z - a.Feet.Z) * t;
            float expectedY = (float)(a.Feet.Y + (b.Feet.Y - a.Feet.Y) * t);
            int count = ground.SurfacesAt(x, z, buf);
            ReadOnlySpan<GroundSurface> surfaceSpan = buf;
            if (TryPickTransitionSurface(surfaceSpan[..count], a.Layer, b.Layer, expectedY, out GroundSurface surface))
            {
                GroundPoint mid = new(new Vector3((float)x, surface.Elevation, (float)z), surface.Layer, surface.Kind);
                double areaMult = KnownAreaMultiplier(mid, policy);
                total += segLen * Math.Max(1.0, policy.FieldCostWeight(surface) * areaMult);
            }
            else
            {
                total += segLen;
            }
        }
        return total;
    }

    private bool IsSurfaceAllowed(in GroundSurface surface, in GroundPoint point, IFieldRoutePolicy policy, out string? whyNot, out double areaCost)
    {
        areaCost = 1.0;
        if (!policy.MayCrossSurface(surface, out whyNot))
        {
            whyNot = string.IsNullOrWhiteSpace(whyNot) ? $"{surface.Kind} is not permitted" : whyNot;
            return false;
        }
        IReadOnlyList<FieldArea> areas = ground.Areas;
        for (int i = 0; i < areas.Count; i++)
        {
            FieldArea area = areas[i];
            if (!policy.KnowsArea(area) || !area.Contains(point)) continue;
            if (area.Closed)
            {
                whyNot = string.IsNullOrWhiteSpace(area.Reason) ? $"area {area.Id} is closed" : area.Reason;
                return false;
            }
            areaCost = Math.Max(areaCost, area.CostFactor);
        }
        whyNot = null;
        return true;
    }

    private double KnownAreaMultiplier(in GroundPoint point, IFieldRoutePolicy policy)
    {
        double mult = 1.0;
        IReadOnlyList<FieldArea> areas = ground.Areas;
        for (int i = 0; i < areas.Count; i++)
        {
            FieldArea area = areas[i];
            if (!policy.KnowsArea(area) || area.Closed || !area.Contains(point)) continue;
            mult = Math.Max(mult, area.CostFactor);
        }
        return mult;
    }

    private bool IsCrossingBlockedByKnownArea(FieldCrossing crossing, IFieldRoutePolicy policy, out string? whyNot)
    {
        if (crossing.AreaId is ulong aid)
        {
            IReadOnlyList<FieldArea> areas = ground.Areas;
            for (int i = 0; i < areas.Count; i++)
            {
                FieldArea area = areas[i];
                if (area.Id != aid || !policy.KnowsArea(area)) continue;
                if (area.Closed)
                {
                    whyNot = string.IsNullOrWhiteSpace(area.Reason) ? $"{crossing.Name} is closed" : area.Reason;
                    return true;
                }
            }
        }
        whyNot = null;
        return false;
    }

    private static (CoarseNode A, CoarseNode B) PickBestCrossingNodes(List<AnchorLink> anchorsA, List<AnchorLink> anchorsB)
    {
        CoarseNode bestA = anchorsA[0].Node;
        CoarseNode bestB = anchorsB[0].Node;
        double bestScore = double.PositiveInfinity;
        int limA = Math.Min(anchorsA.Count, 4);
        int limB = Math.Min(anchorsB.Count, 4);
        for (int i = 0; i < limA; i++)
        {
            for (int j = 0; j < limB; j++)
            {
                CoarseNode a = anchorsA[i].Node, b = anchorsB[j].Node;
                if (a.Index == b.Index) continue;
                bool aligned = a.Key.Cx == b.Key.Cx || a.Key.Cz == b.Key.Cz;
                double score = anchorsA[i].LocalDistance + anchorsB[j].LocalDistance + (aligned ? 0 : 100.0);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestA = a;
                    bestB = b;
                }
            }
        }
        return (bestA, bestB);
    }

    private static PlanarNavCell[] BuildCrossingBridgeCells(
        PlanarNavCell from,
        PlanarNavCell to,
        int crossingLayer,
        HashSet<PlanarNavCell> existing)
    {
        PlanarNavCell[] xFirst = TryTraceCrossingBridge(from, to, crossingLayer, existing, xFirst: true);
        if (xFirst.Length > 0) return xFirst;
        return TryTraceCrossingBridge(from, to, crossingLayer, existing, xFirst: false);
    }

    private static PlanarNavCell[] TryTraceCrossingBridge(
        PlanarNavCell from,
        PlanarNavCell to,
        int crossingLayer,
        HashSet<PlanarNavCell> existing,
        bool xFirst)
    {
        // Walk a cardinal 3x-stride chain from `from` to `to` (staying off already-occupied cells).
        List<PlanarNavCell> chain = [];
        long cx = from.X, cy = from.Y, cz = from.Z;
        long targetY = (long)crossingLayer * Stride;

        int guard = 0;
        while ((cx != to.X || cz != to.Z) && ++guard < 256)
        {
            long dx, dz;
            if (xFirst)
            {
                dx = Math.Sign(to.X - cx);
                dz = dx == 0 ? Math.Sign(to.Z - cz) : 0;
            }
            else
            {
                dz = Math.Sign(to.Z - cz);
                dx = dz == 0 ? Math.Sign(to.X - cx) : 0;
            }
            cx += dx;
            cz += dz;
            if (cx == to.X && cz == to.Z) break;

            long stepsLeft = Math.Abs(to.X - cx) + Math.Abs(to.Z - cz);
            long desiredY = stepsLeft <= Math.Abs(to.Y - cy) ? to.Y : targetY;
            cy += Math.Sign(desiredY - cy);

            PlanarNavCell next = new(cx, cy, cz);
            if (existing.Contains(next)) return [];
            chain.Add(next);
        }

        // Verify the final step reaches `to` within MaxStepCells == 1.
        if (Math.Abs(to.Y - cy) > 1) return [];
        return [.. chain];
    }

    private static void AddEngineCell(
        PlanarNavCell cell,
        ulong cost,
        List<PlanarNavCell> engineCells,
        List<NavigationTraversalCell> overlay,
        HashSet<PlanarNavCell> emitted)
    {
        if (!emitted.Add(cell)) return;
        engineCells.Add(cell);
        if (cost > 1)
            overlay.Add(new NavigationTraversalCell(cell, Allowed: true, TraversalCost: cost));
    }

    private static ulong ScaleCost(double weight) =>
        (ulong)Math.Clamp(Math.Round(Math.Max(1.0, weight) * CostScale), 1, 100_000);

    private void RecordCrossingRefusal(string where, string why)
    {
        if (seenCrossingRefusals.Add((where, why)))
            crossingRefusals.Add(new RouteRefusal(where, why));
    }

    private List<RouteRefusal> BuildUnreachableRefusals(in GroundPoint from, in GroundPoint to, IFieldRoutePolicy policy, string primaryWhy)
    {
        List<RouteRefusal> refusals = [];
        foreach (RouteRefusal r in crossingRefusals)
            if (refusals.Count < 4) refusals.Add(r);

        if (ProbeDirectBarrier(from, to, policy, out string? where, out string? why) && where is not null && why is not null)
            refusals.Add(new RouteRefusal(where, why));

        if (refusals.Count == 0)
            refusals.Add(new RouteRefusal("open ground", primaryWhy));
        return refusals;
    }

    /// <summary>Bounded probe (at most 48 samples) along the direct corridor to identify the concrete terrain barrier between two disconnected points.</summary>
    private bool ProbeDirectBarrier(in GroundPoint from, in GroundPoint to, IFieldRoutePolicy policy, out string? where, out string? why)
    {
        double dist = Road.Flat(from.Feet, to.Feet);
        int samples = Math.Clamp((int)Math.Ceiling(dist / Math.Max(0.5, ground.LocalCheckStep)), 2, 48);
        SurfaceBuffer buf = default;
        GroundPoint prev = from;
        for (int i = 1; i <= samples; i++)
        {
            double t = (double)i / samples;
            double x = from.Feet.X + ((double)to.Feet.X - from.Feet.X) * t;
            double z = from.Feet.Z + ((double)to.Feet.Z - from.Feet.Z) * t;
            int count = ground.SurfacesAt(x, z, buf);
            if (count == 0)
            {
                where = "open ground";
                why = "no ground surface";
                return true;
            }
            ReadOnlySpan<GroundSurface> surfaceSpan = buf;
            if (!TryPickTransitionSurface(surfaceSpan[..count], from.Layer, to.Layer, prev.Feet.Y, out GroundSurface s))
                s = buf[0];
            GroundPoint next = new(new Vector3((float)x, s.Elevation, (float)z), s.Layer, s.Kind);
            if (!IsSurfaceAllowed(s, next, policy, out string? sWhy, out _))
            {
                where = s.Kind;
                why = sWhy ?? $"{s.Kind} is impassable";
                return true;
            }
            double dy = next.Feet.Y - prev.Feet.Y;
            double stepDist = Road.Flat(prev.Feet, next.Feet);
            if (Math.Abs(dy) > policy.MaxStepUp || Math.Abs(dy) > policy.MaxDrop)
            {
                where = string.IsNullOrEmpty(next.Kind) ? "open ground" : next.Kind;
                why = "too steep to come down";
                return true;
            }
            if (stepDist > 1e-4 && Math.Atan2(Math.Abs(dy), stepDist) > policy.MaxSlopeRadians)
            {
                where = string.IsNullOrEmpty(next.Kind) ? "open ground" : next.Kind;
                why = "too steep to come down";
                return true;
            }
            if (!ground.AllowsLocalStep(prev, next, out string? localWhy))
            {
                where = "open ground";
                why = localWhy ?? "blocked locally";
                return true;
            }
            prev = next;
        }
        where = null;
        why = null;
        return false;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        session.Dispose();
    }

    private sealed class DisjointSet
    {
        private readonly int[] parent;
        private readonly int[] rank;

        public DisjointSet(int count)
        {
            parent = new int[count];
            rank = new int[count];
            for (int i = 0; i < count; i++) parent[i] = i;
        }

        public int Find(int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        public void Union(int a, int b)
        {
            int ra = Find(a), rb = Find(b);
            if (ra == rb) return;
            if (rank[ra] < rank[rb]) (ra, rb) = (rb, ra);
            parent[rb] = ra;
            if (rank[ra] == rank[rb]) rank[ra]++;
        }
    }
}
