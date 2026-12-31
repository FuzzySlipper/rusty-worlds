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
    private const int MaxFoundPaths = 1024;
    private const int SamplesPerKind = 8;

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

    private readonly record struct PathEnds(Vector3 From, int FromLayer, Vector3 To, int ToLayer);

    private sealed record CrossingSpan(
        FieldCrossing Crossing,
        CoarseNode NodeA,
        CoarseNode NodeB,
        PlanarNavCell[] Cells);

    private readonly record struct AdmittedEdge(
        NodeKey A,
        NodeKey B,
        PlanarNavCell Gate1,
        PlanarNavCell Gate2,
        ulong Cost);

    private enum BuildPhase { SamplingCells, LinkingEdges, Finalizing }

    private sealed class PendingBuildState(string modeKey, ulong groundRev, ulong policyRev, double queryTime)
    {
        public string ModeKey { get; } = modeKey;
        public ulong GroundRev { get; } = groundRev;
        public ulong PolicyRev { get; } = policyRev;
        public double QueryTime { get; set; } = queryTime;
        public BuildPhase Phase { get; set; } = BuildPhase.SamplingCells;
        public int NextCellIndex { get; set; }
        public int NextEdgeIndex { get; set; }
        public List<CoarseNode> Nodes { get; } = [];
        public Dictionary<NodeKey, CoarseNode> NodeByKey { get; } = [];
        public HashSet<NodeKey> SplitCells { get; } = [];
        public List<AdmittedEdge> Edges { get; } = [];
    }

    private readonly ISpatialService spatial;
    private readonly SpatialSession session;
    private readonly IOpenGround ground;
    private readonly double cellSize;
    private readonly int minCx, maxCx, minCz, maxCz, widthCells, totalCells;

    private readonly List<CoarseNode> nodes = [];
    private readonly Dictionary<NodeKey, CoarseNode> nodeByKey = [];
    private readonly Dictionary<PlanarNavCell, CoarseNode> nodeByEngineCell = [];
    private readonly Dictionary<PlanarNavCell, CrossingSpan> crossingByEngineCell = [];
    private readonly HashSet<NodeKey> splitCells = [];
    private readonly List<AdmittedEdge> edges = [];
    private readonly List<CrossingSpan> admittedCrossings = [];
    private readonly List<RouteRefusal> crossingRefusals = [];
    private readonly HashSet<(string Where, string Why)> seenCrossingRefusals = [];
    private readonly Dictionary<(int From, int To), PlanarNavCell[]?> pathCache = [];
    private readonly Queue<(int From, int To)> pathCacheOrder = new();
    // Finished ways, smoothed and all, between points that are asked about again: a pointer over the map asks about the same start each time.
    private readonly Dictionary<PathEnds, FieldPathResult> foundPaths = [];
    private readonly Queue<PathEnds> foundPathOrder = new();
    private readonly List<GroundPoint> samples = [];
    private readonly List<(Vector2 Min, Vector2 Max)> dirtyRegions = [];
    private NavigationTraversalCell[] baseOverlay = [];
    private PendingBuildState? pendingBuild;
    private ulong dirtyTargetGroundRev;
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
        widthCells = maxCx - minCx + 1;
        totalCells = widthCells * (maxCz - minCz + 1);

        session = spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
    }

    internal ulong GroundRevision { get; private set; }
    internal ulong PolicyRevision { get; private set; }
    internal string ModeKey { get; private set; } = "";
    internal bool IsBuilt { get; private set; }

    /// <summary>How often the grid was laid. What was found on an earlier one may lead through what has changed since.</summary>
    internal int Laid { get; private set; }
    internal int NodeCount => nodes.Count;
    internal IReadOnlyList<RouteRefusal> CrossingRefusals => crossingRefusals;

    internal bool Matches(IFieldRoutePolicy policy) =>
        IsBuilt
        && dirtyRegions.Count == 0
        && GroundRevision == ground.Revision
        && PolicyRevision == policy.PolicyRevision
        && string.Equals(ModeKey, policy.ModeKey, StringComparison.Ordinal);

    internal void MarkDirtyRegion(Vector2 min, Vector2 max)
    {
        if (!IsBuilt)
        {
            pendingBuild = null;
            return;
        }
        dirtyRegions.Add((min, max));
        dirtyTargetGroundRev = ground.Revision;
        pendingBuild = null;
    }

    internal void EnsureBuilt(IFieldRoutePolicy policy, double queryTime)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Matches(policy)) return;
        while (!PrepareStep(policy, queryTime, int.MaxValue)) { }
    }

    /// <summary>
    /// Advances coarse-grid preparation by at most <paramref name="maxCells"/> cells or edge-nodes, returning true once
    /// the Engine navigation grid is published and ready for queries. Spreads first-build cost cleanly across frames.
    /// </summary>
    internal bool PrepareStep(IFieldRoutePolicy policy, double queryTime, int maxCells)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (maxCells < 1)
            throw new ArgumentOutOfRangeException(nameof(maxCells), $"maxCells must be at least 1, not {maxCells}.");
        if (Matches(policy)) return true;

        // Fast localized update when the caller marked a specific changed region after building this mode
        // AND the policy revision is unchanged (policy changes can alter global surface/area permissions anywhere).
        if (IsBuilt
            && dirtyRegions.Count > 0
            && ground.Revision == dirtyTargetGroundRev
            && PolicyRevision == policy.PolicyRevision
            && string.Equals(ModeKey, policy.ModeKey, StringComparison.Ordinal))
        {
            ApplyDirtyRegions(policy, queryTime);
            return true;
        }

        dirtyRegions.Clear();

        if (pendingBuild is null
            || pendingBuild.GroundRev != ground.Revision
            || pendingBuild.PolicyRev != policy.PolicyRevision
            || !string.Equals(pendingBuild.ModeKey, policy.ModeKey, StringComparison.Ordinal))
        {
            pendingBuild = new PendingBuildState(policy.ModeKey, ground.Revision, policy.PolicyRevision, queryTime);
        }
        else
        {
            pendingBuild.QueryTime = queryTime;
        }

        PendingBuildState state = pendingBuild;
        int budget = maxCells;

        if (state.Phase == BuildPhase.SamplingCells)
        {
            SurfaceBuffer surfaceBuf = default;
            int end = budget >= totalCells - state.NextCellIndex ? totalCells : state.NextCellIndex + budget;
            for (int idx = state.NextCellIndex; idx < end; idx++)
            {
                int cz = minCz + idx / widthCells;
                int cx = minCx + idx % widthCells;
                SampleCellInto(cx, cz, policy, surfaceBuf, state.Nodes, state.NodeByKey, state.SplitCells);
            }
            budget -= end - state.NextCellIndex;
            state.NextCellIndex = end;
            if (state.NextCellIndex >= totalCells)
                state.Phase = BuildPhase.LinkingEdges;
            else
                return false;
        }

        if (state.Phase == BuildPhase.LinkingEdges && budget > 0)
        {
            int end = budget >= state.Nodes.Count - state.NextEdgeIndex ? state.Nodes.Count : state.NextEdgeIndex + budget;
            for (int i = state.NextEdgeIndex; i < end; i++)
                LinkCardinalEdgesFor(state.Nodes[i], policy, state.NodeByKey, state.Edges);
            budget -= end - state.NextEdgeIndex;
            state.NextEdgeIndex = end;
            if (state.NextEdgeIndex >= state.Nodes.Count)
                state.Phase = BuildPhase.Finalizing;
            else
                return false;
        }

        if (state.Phase == BuildPhase.Finalizing && (budget > 0 || maxCells == int.MaxValue))
        {
            nodes.Clear();
            nodeByKey.Clear();
            splitCells.Clear();
            edges.Clear();

            nodes.AddRange(state.Nodes);
            foreach (KeyValuePair<NodeKey, CoarseNode> kv in state.NodeByKey) nodeByKey[kv.Key] = kv.Value;
            foreach (NodeKey split in state.SplitCells) splitCells.Add(split);
            edges.AddRange(state.Edges);

            pendingBuild = null;
            FinalizeAndPublish(policy, state.QueryTime);
            return true;
        }

        return false;
    }

    internal void Build(IFieldRoutePolicy policy, double queryTime) => EnsureBuilt(policy, queryTime);

    private void ApplyDirtyRegions(IFieldRoutePolicy policy, double queryTime)
    {
        HashSet<(int Cx, int Cz)> dirtyCells = [];
        HashSet<(int Cx, int Cz)> edgeWindow = [];
        for (int r = 0; r < dirtyRegions.Count; r++)
        {
            (Vector2 min, Vector2 max) = dirtyRegions[r];
            int cx0 = Math.Clamp((int)Math.Floor(Math.Min(min.X, max.X) / cellSize), minCx, maxCx);
            int cx1 = Math.Clamp((int)Math.Ceiling(Math.Max(min.X, max.X) / cellSize) - 1, minCx, maxCx);
            int cz0 = Math.Clamp((int)Math.Floor(Math.Min(min.Y, max.Y) / cellSize), minCz, maxCz);
            int cz1 = Math.Clamp((int)Math.Ceiling(Math.Max(min.Y, max.Y) / cellSize) - 1, minCz, maxCz);
            for (int cz = cz0; cz <= cz1; cz++)
                for (int cx = cx0; cx <= cx1; cx++)
                    dirtyCells.Add((cx, cz));

            int ex0 = Math.Max(minCx, cx0 - 1), ex1 = Math.Min(maxCx, cx1 + 1);
            int ez0 = Math.Max(minCz, cz0 - 1), ez1 = Math.Min(maxCz, cz1 + 1);
            for (int cz = ez0; cz <= ez1; cz++)
                for (int cx = ex0; cx <= ex1; cx++)
                    edgeWindow.Add((cx, cz));
        }
        dirtyRegions.Clear();

        // Remove stale nodes and split markers inside dirty cells only.
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            NodeKey k = nodes[i].Key;
            if (dirtyCells.Contains((k.Cx, k.Cz)))
            {
                nodeByKey.Remove(k);
                nodes.RemoveAt(i);
            }
        }
        splitCells.RemoveWhere(k => dirtyCells.Contains((k.Cx, k.Cz)));

        // Remove stale cardinal edges that start inside the 1-cell expanded edge window or terminate in a dirty cell.
        for (int i = edges.Count - 1; i >= 0; i--)
        {
            AdmittedEdge e = edges[i];
            if (edgeWindow.Contains((e.A.Cx, e.A.Cz)) || dirtyCells.Contains((e.B.Cx, e.B.Cz)))
                edges.RemoveAt(i);
        }

        // Re-sample only the dirty cells.
        SurfaceBuffer surfaceBuf = default;
        foreach ((int cx, int cz) in dirtyCells)
            SampleCellInto(cx, cz, policy, surfaceBuf, nodes, nodeByKey, splitCells);

        // Re-index nodes cleanly so every node's Index matches its slot in `nodes`.
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].Index != i)
            {
                CoarseNode reindexed = nodes[i] with { Index = i };
                nodes[i] = reindexed;
                nodeByKey[reindexed.Key] = reindexed;
            }
        }

        // Re-link only cardinal edges originating inside the expanded edge window.
        for (int i = 0; i < nodes.Count; i++)
        {
            CoarseNode n = nodes[i];
            if (edgeWindow.Contains((n.Key.Cx, n.Key.Cz)))
                LinkCardinalEdgesFor(n, policy, nodeByKey, edges);
        }

        FinalizeAndPublish(policy, queryTime);
    }

    private void SampleCellInto(
        int cx,
        int cz,
        IFieldRoutePolicy policy,
        SurfaceBuffer surfaceBuf,
        List<CoarseNode> targetNodes,
        Dictionary<NodeKey, CoarseNode> targetByKey,
        HashSet<NodeKey> targetSplits)
    {
        double midX = (cx + 0.5) * cellSize;
        double midZ = (cz + 0.5) * cellSize;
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
                targetSplits.Add(new NodeKey(cx, cz, surface.Layer));
                continue;
            }

            double weight = Math.Max(1.0, policy.FieldCostWeight(surface) * areaCost);
            PlanarNavCell engineCell = new((long)cx * Stride, (long)surface.Layer * Stride, (long)cz * Stride);
            CoarseNode node = new(new NodeKey(cx, cz, surface.Layer), targetNodes.Count, center, weight, engineCell);
            targetNodes.Add(node);
            targetByKey[node.Key] = node;
        }
    }

    private void LinkCardinalEdgesFor(
        CoarseNode a,
        IFieldRoutePolicy policy,
        Dictionary<NodeKey, CoarseNode> lookup,
        List<AdmittedEdge> targetEdges)
    {
        ReadOnlySpan<(int Dx, int Dz)> dirs = [(1, 0), (0, 1)];
        for (int d = 0; d < dirs.Length; d++)
        {
            int nx = a.Key.Cx + dirs[d].Dx;
            int nz = a.Key.Cz + dirs[d].Dz;
            if (nx > maxCx || nz > maxCz) continue;

            for (int dl = -1; dl <= 1; dl++)
            {
                int targetLayer = a.Key.Layer + dl;
                if (targetLayer < 0) continue;
                if (!lookup.TryGetValue(new NodeKey(nx, nz, targetLayer), out CoarseNode? b)) continue;

                // Prevent cross-layer ramp cells from sharing an axis edge with a same-layer underpass edge.
                if (dl != 0 && (lookup.ContainsKey(new NodeKey(nx, nz, a.Key.Layer)) || lookup.ContainsKey(new NodeKey(a.Key.Cx, a.Key.Cz, targetLayer))))
                    continue;

                if (!CheckBidirectionalStep(a.Point, b.Point, policy, out _))
                    continue;

                long y0 = a.EngineCell.Y;
                long y1 = b.EngineCell.Y;
                int stepY = Math.Sign(y1 - y0);
                PlanarNavCell gate1 = new(a.EngineCell.X + dirs[d].Dx, y0 + stepY, a.EngineCell.Z + dirs[d].Dz);
                PlanarNavCell gate2 = new(a.EngineCell.X + 2 * dirs[d].Dx, y0 + 2 * stepY, a.EngineCell.Z + 2 * dirs[d].Dz);
                ulong edgeCost = ScaleCost((a.CostWeight + b.CostWeight) * 0.5);
                targetEdges.Add(new AdmittedEdge(a.Key, b.Key, gate1, gate2, edgeCost));
            }
        }
    }

    private void FinalizeAndPublish(IFieldRoutePolicy policy, double queryTime)
    {
        nodeByEngineCell.Clear();
        crossingByEngineCell.Clear();
        admittedCrossings.Clear();
        crossingRefusals.Clear();
        seenCrossingRefusals.Clear();
        pathCache.Clear();
        pathCacheOrder.Clear();
        Laid++;
        foundPaths.Clear();
        foundPathOrder.Clear();
        samples.Clear();

        List<PlanarNavCell> engineCells = new(nodes.Count + edges.Count * 2);
        List<NavigationTraversalCell> overlay = new(nodes.Count + edges.Count * 2);
        HashSet<PlanarNavCell> emitted = new(nodes.Count + edges.Count * 2);

        for (int i = 0; i < nodes.Count; i++)
        {
            CoarseNode node = nodes[i];
            nodeByEngineCell[node.EngineCell] = node;
            AddEngineCell(node.EngineCell, ScaleCost(node.CostWeight), engineCells, overlay, emitted);
        }

        DisjointSet dsu = new(nodes.Count);
        for (int i = 0; i < edges.Count; i++)
        {
            AdmittedEdge e = edges[i];
            if (!nodeByKey.TryGetValue(e.A, out CoarseNode? na) || !nodeByKey.TryGetValue(e.B, out CoarseNode? nb))
                continue;
            AddEngineCell(e.Gate1, e.Cost, engineCells, overlay, emitted);
            AddEngineCell(e.Gate2, e.Cost, engineCells, overlay, emitted);
            dsu.Union(na.Index, nb.Index);
        }

        // Admit permitted FieldCrossings (narrow footbridges, fords, crossing decks spanning split cells).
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
            // Note: time-dependent KnownMayCross(crossing, moment) is NOT baked into cached grid topology
            // so scheduled openings/closures stay exact at expected passage time across queries and waypoints.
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

        // Snapshot component labels for O(1) unreachable rejection.
        componentOf = new int[nodes.Count];
        for (int i = 0; i < nodes.Count; i++) componentOf[i] = dsu.Find(i);

        // Publish to Engine's Spatial.ReplaceNavigation + ReplaceNavigationTraversal.
        baseOverlay = overlay.ToArray();
        if (engineCells.Count > 0)
        {
            spatial.ReplaceNavigation(new NavigationReplaceRequest(
                session,
                new PlanarNavConfig(1, cellSize / Stride, 16, 1),
                engineCells.ToArray()));
            spatial.ReplaceNavigationTraversal(new NavigationTraversalReplaceRequest(session, baseOverlay, 1));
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
    /// Computes connected component IDs per coarse node with all crossings in <paramref name="excludedCrossings"/> removed.
    /// Used during crossing-refusal retries so wrong-bank joins and exits reject in O(1) without exhaustive Engine searches.
    /// </summary>
    internal int[] ComputeComponentsExcluding(HashSet<string> excludedCrossings)
    {
        if (excludedCrossings.Count == 0 || admittedCrossings.Count == 0)
            return componentOf;

        DisjointSet dsu = new(nodes.Count);
        for (int i = 0; i < edges.Count; i++)
        {
            AdmittedEdge e = edges[i];
            if (nodeByKey.TryGetValue(e.A, out CoarseNode? na) && nodeByKey.TryGetValue(e.B, out CoarseNode? nb))
                dsu.Union(na.Index, nb.Index);
        }
        for (int i = 0; i < admittedCrossings.Count; i++)
        {
            CrossingSpan span = admittedCrossings[i];
            if (excludedCrossings.Contains(span.Crossing.Name)) continue;
            dsu.Union(span.NodeA.Index, span.NodeB.Index);
        }
        int[] result = new int[nodes.Count];
        for (int i = 0; i < nodes.Count; i++) result[i] = dsu.Find(i);
        return result;
    }

    /// <summary>A few points of every kind of ground there is, spread over the land, to ask the rules how fast one gets on there at best.</summary>
    internal IReadOnlyList<GroundPoint> Samples()
    {
        if (samples.Count > 0) return samples;
        Dictionary<string, List<GroundPoint>> kinds = new(StringComparer.Ordinal);
        foreach (CoarseNode node in nodes)
        {
            if (!kinds.TryGetValue(node.Point.Kind, out List<GroundPoint>? of)) kinds[node.Point.Kind] = of = [];
            of.Add(node.Point);
        }
        foreach (List<GroundPoint> of in kinds.Values)
            for (int i = 0; i < Math.Min(of.Count, SamplesPerKind); i++) samples.Add(of[(int)((long)i * of.Count / Math.Min(of.Count, SamplesPerKind))]);
        return samples;
    }

    /// <summary>
    /// Finds a smoothed, locally verified open-ground path between two legal <see cref="GroundPoint"/>s using the Engine's
    /// weighted A* search (<see cref="ISpatialService.RequestWeightedNavigationPath"/>).
    /// </summary>
    internal FieldPathResult FindPath(
        in GroundPoint from,
        in GroundPoint to,
        IFieldRoutePolicy policy,
        HashSet<string>? excludedCrossings = null,
        int[]? excludedComponents = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        PathEnds ends = new(from.Feet, from.Layer, to.Feet, to.Layer);
        bool known = foundPaths.TryGetValue(ends, out FieldPathResult? before);
        if (excludedCrossings is { Count: > 0 })
        {
            // The best way stays the best when what is taken out of the land isn't on it.
            return known && before!.Reached && !before.Gates.Any(gate => excludedCrossings.Contains(gate.Name))
                ? before
                : SearchPath(from, to, policy, excludedCrossings, excludedComponents);
        }
        if (known) return before!;

        FieldPathResult found = SearchPath(from, to, policy, null, null);
        if (foundPathOrder.Count >= MaxFoundPaths) foundPaths.Remove(foundPathOrder.Dequeue());
        foundPaths[ends] = found;
        foundPathOrder.Enqueue(ends);
        return found;
    }

    private FieldPathResult SearchPath(
        in GroundPoint from,
        in GroundPoint to,
        IFieldRoutePolicy policy,
        HashSet<string>? excludedCrossings,
        int[]? excludedComponents)
    {
        bool hasExclusions = excludedCrossings is { Count: > 0 };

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
                return BuildDirectChordResult(from, to, flatDistance, policy);
            string why = startAnchors.Count == 0
                ? "start point cannot reach connected open ground"
                : "destination cannot be reached from connected open ground";
            return new FieldPathResult(false, [], [], 0, why, BuildUnreachableRefusals(from, to, policy, why));
        }

        // Fast O(1) connected-component check across anchor pairs BEFORE any long-range probe or Engine search.
        int[] activeComponents = hasExclusions
            ? excludedComponents ?? ComputeComponentsExcluding(excludedCrossings!)
            : componentOf;
        (AnchorLink Start, AnchorLink Goal)? bestPair = null;
        double bestPairHeuristic = double.PositiveInfinity;
        int startLimit = Math.Min(startAnchors.Count, 3);
        int goalLimit = Math.Min(goalAnchors.Count, 3);
        for (int i = 0; i < startLimit; i++)
        {
            for (int j = 0; j < goalLimit; j++)
            {
                if (activeComponents[startAnchors[i].Node.Index] != activeComponents[goalAnchors[j].Node.Index]) continue;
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
                return BuildDirectChordResult(from, to, flatDistance, policy);
            string why = "no connected open-ground path reaches the destination";
            return new FieldPathResult(false, [], [], 0, why, BuildUnreachableRefusals(from, to, policy, why));
        }

        // Query Engine weighted A* (reusing cached coarse cell path for repeated pointer previews when no crossing is excluded).
        PlanarNavCell[]? rawPath = hasExclusions
            ? QueryEnginePathExcluding(bestPair.Value.Start.Node, bestPair.Value.Goal.Node, excludedCrossings!)
            : QueryEnginePath(bestPair.Value.Start.Node, bestPair.Value.Goal.Node);
        if (rawPath is null)
        {
            if (shortDirect)
                return BuildDirectChordResult(from, to, flatDistance, policy);
            string why = "Engine navigation search found no open-ground path";
            return new FieldPathResult(false, [], [], 0, why, BuildUnreachableRefusals(from, to, policy, why));
        }

        // Decode Engine cell path into real ground points, preserving pinned FieldCrossing approaches & midpoints.
        (List<GroundPoint> decoded, List<(int PointIndex, FieldCrossing Crossing)> crossingsOnPath) = DecodePath(from, to, rawPath);

        // Smooth away 4-neighbor staircase inflation using local-checked, cost-preserving string pulling,
        // while preserving vertical ground elevation profile and area-entry gates.
        (List<Vector3> smoothed, List<Gate> gates, double length, double smoothedWeightCost) =
            SmoothPath(decoded, crossingsOnPath, policy);

        // If a direct clear straight chord is strictly no worse in weighted terrain cost (e.g. straight diagonal walk
        // across uniform open ground), prefer the exact straight line (zero horizontal grid distortion) while keeping
        // the sampled elevation profile and any area-entry gates.
        if (crossingsOnPath.Count == 0 && from.Layer == to.Layer && smoothed.Count > 2
            && CheckBidirectionalStep(from, to, policy, out _))
        {
            double directWeightCost = IntegrateWeightedCost(from, to, policy);
            if (directWeightCost <= smoothedWeightCost + 1e-6)
                return BuildDirectChordResult(from, to, flatDistance, policy);
        }

        return new FieldPathResult(true, smoothed, gates, length, null, []);
    }

    private FieldPathResult BuildDirectChordResult(in GroundPoint from, in GroundPoint to, double flatDistance, IFieldRoutePolicy policy)
    {
        List<Vector3> pts = [from.Feet];
        List<int> layers = [from.Layer];
        AppendElevationProfileSegment(pts, layers, from.Feet, to.Feet, from.Layer, Math.Min(0.2, policy.MaxJoinElevationDiff * 0.3), depth: 0);
        pts.Add(to.Feet);
        layers.Add(to.Layer);
        List<Gate> gates = [];
        AttachAreaEntryGates(pts, layers, gates, coveredCrossingAreas: []);
        return new FieldPathResult(true, pts, gates, flatDistance, null, []);
    }

    private PlanarNavCell[]? QueryEnginePathExcluding(CoarseNode start, CoarseNode goal, HashSet<string> excludedCrossings)
    {
        if (start.Index == goal.Index) return [start.EngineCell];

        HashSet<PlanarNavCell> blocked = [];
        for (int i = 0; i < admittedCrossings.Count; i++)
        {
            CrossingSpan span = admittedCrossings[i];
            if (!excludedCrossings.Contains(span.Crossing.Name)) continue;
            for (int k = 0; k < span.Cells.Length; k++)
                blocked.Add(span.Cells[k]);
        }
        if (blocked.Count == 0)
            return QueryEnginePath(start, goal);

        NavigationTraversalCell[] temp = new NavigationTraversalCell[baseOverlay.Length];
        for (int i = 0; i < baseOverlay.Length; i++)
        {
            NavigationTraversalCell cell = baseOverlay[i];
            temp[i] = blocked.Contains(cell.Cell)
                ? new NavigationTraversalCell(cell.Cell, Allowed: false, TraversalCost: cell.TraversalCost)
                : cell;
        }

        spatial.ReplaceNavigationTraversal(new NavigationTraversalReplaceRequest(session, temp, 1));
        try
        {
            NavigationWeightedPathResult result = spatial.RequestWeightedNavigationPath(
                new NavigationWeightedPathRequest(session, start.EngineCell, goal.EngineCell, maxVisited, 1));
            return result.Outcome == NavigationPathOutcome.Reached ? result.Path.ToArray() : null;
        }
        finally
        {
            spatial.ReplaceNavigationTraversal(new NavigationTraversalReplaceRequest(session, baseOverlay, 1));
        }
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

        // Convert to flat polyline (preserving ground elevation profile via collinear XZ vertices) + crossing & area Gates.
        List<Vector3> worldPts = [];
        List<int> worldLayers = [];
        List<Gate> resultGates = [];
        HashSet<ulong> coveredCrossingAreas = [];
        double totalLength = 0;
        double totalWeight = 0;
        double maxElevDeviation = Math.Min(0.2, policy.MaxJoinElevationDiff * 0.3);

        for (int i = 0; i < kept.Count; i++)
        {
            if (i > 0)
            {
                double segLen = Road.Flat(kept[i - 1].Feet, kept[i].Feet);
                if (segLen <= TravelMath.SameMetres)
                {
                    if (crossingAtKept.TryGetValue(i, out FieldCrossing? sameSpotCrossing))
                    {
                        resultGates.Add(new Gate(sameSpotCrossing.Name, totalLength));
                        if (sameSpotCrossing.AreaId is ulong sameAid) coveredCrossingAreas.Add(sameAid);
                    }
                    continue;
                }
                bool crossingSegment = crossingAtKept.ContainsKey(i - 1)
                    || (i >= 2 && crossingAtKept.ContainsKey(i - 2));
                if (!crossingSegment && kept[i - 1].Layer == kept[i].Layer)
                    AppendElevationProfileSegment(worldPts, worldLayers, kept[i - 1].Feet, kept[i].Feet, kept[i].Layer, maxElevDeviation, depth: 0);

                totalLength += segLen;
                totalWeight += IntegrateWeightedCost(kept[i - 1], kept[i], policy);
            }
            worldPts.Add(kept[i].Feet);
            worldLayers.Add(kept[i].Layer);
            if (crossingAtKept.TryGetValue(i, out FieldCrossing? crossing))
            {
                resultGates.Add(new Gate(crossing.Name, totalLength));
                if (crossing.AreaId is ulong aid) coveredCrossingAreas.Add(aid);
            }
        }

        AttachAreaEntryGates(worldPts, worldLayers, resultGates, coveredCrossingAreas);
        return (worldPts, resultGates, totalLength, totalWeight);
    }

    /// <summary>
    /// Samples ground elevation along the straight XZ chord between <paramref name="a"/> and <paramref name="b"/> at
    /// full <see cref="IOpenGround.LocalCheckStep"/> resolution (with no sample-count cap that could skip hills on long
    /// chords) and inserts strictly collinear XZ vertices via Douglas-Peucker simplification wherever ground Y deviates
    /// from linear interpolation by more than <paramref name="maxDeviation"/>. Preserves exact flat Euclidean distance
    /// while keeping <see cref="Road.At(double)"/> on the real terrain surface across hills and valleys of any length.
    /// </summary>
    private void AppendElevationProfileSegment(List<Vector3> into, List<int> intoLayers, Vector3 a, Vector3 b, int layer, double maxDeviation, int depth)
    {
        double segFlat = Road.Flat(a, b);
        double step = Math.Max(0.25, ground.LocalCheckStep);
        if (segFlat <= step * 1.25) return;

        int samples = Math.Max(2, (int)Math.Ceiling(segFlat / step));
        float[] heights = new float[samples + 1];
        heights[0] = a.Y;
        heights[samples] = b.Y;
        SurfaceBuffer buf = default;

        for (int i = 1; i < samples; i++)
        {
            double t = (double)i / samples;
            float x = (float)(a.X + ((double)b.X - a.X) * t);
            float z = (float)(a.Z + ((double)b.Z - a.Z) * t);
            float lerpY = (float)(a.Y + ((double)b.Y - a.Y) * t);
            int count = ground.SurfacesAt(x, z, buf);
            ReadOnlySpan<GroundSurface> span = buf;
            heights[i] = TryPickTransitionSurface(span[..count], layer, layer, lerpY, out GroundSurface surface)
                ? surface.Elevation
                : lerpY;
        }

        SimplifyElevationProfile(into, intoLayers, a, b, layer, heights, samples, lo: 0, hi: samples, maxDeviation);
    }

    private static void SimplifyElevationProfile(
        List<Vector3> into,
        List<int> intoLayers,
        Vector3 a,
        Vector3 b,
        int layer,
        float[] heights,
        int totalSamples,
        int lo,
        int hi,
        double maxDeviation)
    {
        if (hi - lo <= 1) return;

        double bestErr = maxDeviation;
        int bestIdx = -1;
        double yLo = heights[lo];
        double yHi = heights[hi];
        double span = hi - lo;

        for (int i = lo + 1; i < hi; i++)
        {
            double interpY = yLo + (yHi - yLo) * ((i - lo) / span);
            double err = Math.Abs(heights[i] - interpY);
            if (err > bestErr)
            {
                bestErr = err;
                bestIdx = i;
            }
        }

        if (bestIdx < 0) return;

        SimplifyElevationProfile(into, intoLayers, a, b, layer, heights, totalSamples, lo, bestIdx, maxDeviation);
        double t = (double)bestIdx / totalSamples;
        float x = (float)(a.X + ((double)b.X - a.X) * t);
        float z = (float)(a.Z + ((double)b.Z - a.Z) * t);
        into.Add(new Vector3(x, heights[bestIdx], z));
        intoLayers.Add(layer);
        SimplifyElevationProfile(into, intoLayers, a, b, layer, heights, totalSamples, bestIdx, hi, maxDeviation);
    }

    /// <summary>
    /// Places area-entry <see cref="Gate"/>s on legal ground strictly outside each <see cref="FieldArea"/> the polyline
    /// enters so undiscovered closed areas stop live <see cref="RoadTravel"/> cleanly before entry without leaking into previews.
    /// </summary>
    private void AttachAreaEntryGates(List<Vector3> worldPts, List<int> worldLayers, List<Gate> gates, HashSet<ulong> coveredCrossingAreas)
    {
        IReadOnlyList<FieldArea> areas = ground.Areas;
        if (areas.Count == 0 || worldPts.Count < 2) return;

        double probeStep = Math.Max(0.25, Math.Min(0.5, ground.LocalCheckStep));
        bool addedAny = false;

        for (int aIdx = 0; aIdx < areas.Count; aIdx++)
        {
            FieldArea area = areas[aIdx];
            if (coveredCrossingAreas.Contains(area.Id)) continue;

            double acc = 0;
            bool wasInside = area.Contains(new GroundPoint(worldPts[0], worldLayers[0], ""));
            for (int i = 0; i + 1 < worldPts.Count; i++)
            {
                Vector3 p0 = worldPts[i], p1 = worldPts[i + 1];
                int segLayer = worldLayers[i];
                double segLen = Road.Flat(p0, p1);
                if (segLen <= TravelMath.SameMetres) continue;

                int steps = Math.Max(1, (int)Math.Ceiling(segLen / probeStep));
                double prevT = 0;
                for (int s = 1; s <= steps; s++)
                {
                    double t = (double)s / steps;
                    Vector3 pt = Vector3.Lerp(p0, p1, (float)t);
                    bool inside = area.Contains(new GroundPoint(pt, segLayer, ""));
                    if (!wasInside && inside)
                    {
                        // Bisect [prevT, t] to land strictly outside the area boundary on legal ground.
                        double lo = prevT, hi = t;
                        for (int b = 0; b < 10; b++)
                        {
                            double mid = (lo + hi) * 0.5;
                            if (area.Contains(new GroundPoint(Vector3.Lerp(p0, p1, (float)mid), segLayer, ""))) hi = mid;
                            else lo = mid;
                        }
                        double gateMetres = Math.Max(0, acc + segLen * lo - Math.Min(0.05, segLen * lo));
                        if (gateMetres > acc && area.Contains(new GroundPoint(Vector3.Lerp(p0, p1, (float)((gateMetres - acc) / segLen)), segLayer, "")))
                            gateMetres = acc;
                        gates.Add(new Gate(FieldRoad.AreaGateName(area.Id), gateMetres));
                        addedAny = true;
                    }
                    wasInside = inside;
                    prevT = t;
                }
                acc += segLen;
            }
        }

        if (addedAny && gates.Count > 1)
            gates.Sort(static (x, y) => x.Metres.CompareTo(y.Metres));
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
        double maxDrop = Math.Min(policy.MaxDrop, policy.MaxStepUp);
        SurfaceBuffer buf = default;

        GroundPoint prev = a;
        int monoDir = 0;
        double monoDy = 0;
        double monoFlat = 0;
        int monoSteps = 0;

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
            if (-dy > maxDrop && (segFlat <= TravelMath.SameMetres || -dy / segFlat > maxTanSlope))
            {
                whyNot = "too steep to come down";
                return false;
            }

            // Sustained slope check independent of isolated MaxStepUp/MaxDrop so fine LocalCheckStep probes never bypass MaxSlopeRadians.
            if (Math.Abs(dy) > 1e-5)
            {
                int dir = Math.Sign(dy);
                if (dir == monoDir)
                {
                    monoDy += dy;
                    monoFlat += segFlat;
                    monoSteps++;
                }
                else
                {
                    monoDir = dir;
                    monoDy = dy;
                    monoFlat = segFlat;
                    monoSteps = 1;
                }

                if (monoSteps >= 2 && monoFlat > TravelMath.SameMetres && Math.Abs(monoDy) / monoFlat > maxTanSlope + 1e-6)
                {
                    whyNot = monoDir > 0 ? "too steep to climb" : "too steep to come down";
                    return false;
                }
            }
            else
            {
                monoDir = 0;
                monoDy = 0;
                monoFlat = 0;
                monoSteps = 0;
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

        if (ProbeDirectBarrier(to, from, policy, out string? where, out string? why) && where is not null && why is not null)
            refusals.Add(new RouteRefusal(where, why));
        else if (ProbeDirectBarrier(from, to, policy, out where, out why) && where is not null && why is not null)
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
