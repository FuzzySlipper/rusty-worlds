using System.Globalization;
using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace RustyWorlds.Roads;

/// <summary>
/// Read-only planner that extends <see cref="RoadNetwork"/> with open-ground field legs searched by Rusty Engine
/// (<see cref="ISpatialService.RequestWeightedNavigationPath"/> in a dedicated <see cref="SpatialSession"/>), without
/// mutating live terrain, clock, supplies, or the caller's <see cref="RoadNetwork"/>.
/// <para>
/// A game using W2a alone for road-only travel never needs this type. A game adding off-road travel supplies an
/// <see cref="IOpenGround"/> coarse terrain contract and an <see cref="IFieldRoutePolicy"/>; resulting
/// <see cref="RoutePreview"/>s run directly through <see cref="RoadTravel"/> with identical piecewise arithmetic.
/// </para>
/// </summary>
public sealed class FieldNetwork : IDisposable
{
    private const double SameJoinMetres = 0.05;

    private readonly ISpatialService spatial;
    private readonly IOpenGround ground;
    private readonly RoadNetwork? roads;
    private readonly Dictionary<string, CoarseEngineGrid> gridsByMode = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (ulong GroundRev, ulong PolicyRev, List<RoadJoinCandidate> Joins)> cachedStaticJoins = new(StringComparer.Ordinal);
    private bool disposed;

    public FieldNetwork(ISpatialService spatial, IOpenGround ground, RoadNetwork? roads = null)
    {
        ArgumentNullException.ThrowIfNull(spatial);
        ArgumentNullException.ThrowIfNull(ground);
        this.spatial = spatial;
        this.ground = ground;
        this.roads = roads;
    }

    public IOpenGround Ground => ground;
    public RoadNetwork? Roads => roads;

    /// <summary>Finds up to <paramref name="maxRoutes"/> permitted routes from <paramref name="from"/> to named road place <paramref name="destinationPlace"/>.</summary>
    public RouteChoices Routes(TravelPoint from, string destinationPlace, double startTime, IFieldRoutePolicy policy, int maxRoutes = 4) =>
        Routes(from, TravelPoint.Place(destinationPlace), startTime, policy, maxRoutes);

    /// <summary>Finds the single best permitted route from <paramref name="from"/> to <paramref name="to"/>, or null when none exists.</summary>
    public RoutePreview? BestRoute(TravelPoint from, TravelPoint to, double startTime, IFieldRoutePolicy policy) =>
        Routes(from, to, startTime, policy, maxRoutes: 1).Best;

    /// <summary>Finds the single best permitted route from <paramref name="from"/> to named road place <paramref name="destinationPlace"/>, or null when none exists.</summary>
    public RoutePreview? BestRoute(TravelPoint from, string destinationPlace, double startTime, IFieldRoutePolicy policy) =>
        Routes(from, TravelPoint.Place(destinationPlace), startTime, policy, maxRoutes: 1).Best;

    /// <summary>Finds a permitted route from <paramref name="from"/> to <paramref name="to"/> passing through <paramref name="waypoint"/>.</summary>
    public RouteChoices RoutesVia(TravelPoint from, TravelPoint waypoint, TravelPoint to, double startTime, IFieldRoutePolicy policy, int maxRoutes = 4) =>
        RoutesVia(from, [waypoint], to, startTime, policy, maxRoutes);

    /// <summary>Finds the single best route from <paramref name="from"/> to <paramref name="to"/> passing through <paramref name="waypoint"/>.</summary>
    public RoutePreview? BestRouteVia(TravelPoint from, TravelPoint waypoint, TravelPoint to, double startTime, IFieldRoutePolicy policy) =>
        RoutesVia(from, [waypoint], to, startTime, policy, maxRoutes: 1).Best;

    /// <summary>
    /// Finds a permitted route from <paramref name="from"/> to <paramref name="to"/> visiting each point in
    /// <paramref name="waypoints"/> in order, advancing expected start time across each segment so time-dependent
    /// weather and gate beliefs stay exact throughout.
    /// </summary>
    public RouteChoices RoutesVia(
        TravelPoint from,
        IReadOnlyList<TravelPoint> waypoints,
        TravelPoint to,
        double startTime,
        IFieldRoutePolicy policy,
        int maxRoutes = 4)
    {
        ArgumentNullException.ThrowIfNull(waypoints);
        ArgumentNullException.ThrowIfNull(policy);
        if (waypoints.Count == 0) return Routes(from, to, startTime, policy, maxRoutes);

        List<TravelPoint> stops = new(waypoints.Count + 2) { from };
        stops.AddRange(waypoints);
        stops.Add(to);

        List<RouteLegPreview> combinedLegs = [];
        List<TravelCost> totalCosts = [];
        List<RouteRefusal> allRefusals = [];
        double now = startTime;
        double totalDistance = 0;

        for (int i = 0; i + 1 < stops.Count; i++)
        {
            RouteChoices part = Routes(stops[i], stops[i + 1], now, policy, maxRoutes: 1);
            allRefusals.AddRange(part.Refusals);
            if (!part.HasRoute)
            {
                string why = part.WhyNot ?? $"No permitted route on segment {i + 1}.";
                return new RouteChoices([], DeduplicateRefusals(allRefusals), why);
            }
            RoutePreview best = part.Best!;
            combinedLegs.AddRange(best.Legs);
            now = best.ArrivalTime;
            totalDistance += best.Distance;
            TravelMath.AddCosts(totalCosts, best.Costs);
        }

        double score = policy.Score(now - startTime, totalDistance, totalCosts);
        RoutePreview combined = new(combinedLegs, startTime, now, totalDistance, totalCosts, score);
        return new RouteChoices([combined], DeduplicateRefusals(allRefusals));
    }

    /// <summary>
    /// Searches both open ground (via Rusty Engine weighted pathfinding) and existing <see cref="RoadNetwork"/> roads
    /// for up to <paramref name="maxRoutes"/> permitted routes from <paramref name="from"/> to <paramref name="to"/>.
    /// Completely read-only: leaves live ground, clock, supplies, and <see cref="Roads"/> untouched.
    /// </summary>
    public RouteChoices Routes(TravelPoint from, TravelPoint to, double startTime, IFieldRoutePolicy policy, int maxRoutes = 4)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(policy);
        if (!double.IsFinite(startTime))
            throw new ArgumentOutOfRangeException(nameof(startTime), $"Start time must be finite, not {startTime}.");
        if (maxRoutes < 1)
            throw new ArgumentOutOfRangeException(nameof(maxRoutes), $"maxRoutes must be at least 1, not {maxRoutes}.");

        // 1. Resolve named RoadPlace endpoints.
        if (!TryResolveEndpoint(from, out OnRoad? fromRoad, out Spot fromSpot, out int? fromLayer, out string? fromErr))
            return new RouteChoices([], [new RouteRefusal("start", fromErr!)], $"Invalid start: {fromErr}");
        if (!TryResolveEndpoint(to, out OnRoad? toRoad, out Spot toSpot, out int? toLayer, out string? toErr))
            return new RouteChoices([], [new RouteRefusal("destination", toErr!)], $"Invalid destination: {toErr}");

        // Trivial same-position arrival.
        if (fromRoad is OnRoad fr0 && toRoad is OnRoad tr0 && fr0.Road == tr0.Road && Math.Abs(fr0.Metres - tr0.Metres) <= TravelMath.SameMetres)
        {
            double zeroScore = policy.Score(0, 0, []);
            return new RouteChoices([new RoutePreview([], startTime, startTime, 0, [], zeroScore)], []);
        }

        // 2. Check travel-mode open-ground permission.
        if (!policy.MayUseField(out string? fieldForbidden))
        {
            string reason = string.IsNullOrWhiteSpace(fieldForbidden) ? "open ground is not permitted for this travel mode" : fieldForbidden;
            RouteRefusal fieldRefusal = new("open ground", reason);
            if (fromRoad is OnRoad fr && toRoad is OnRoad tr && roads is not null)
            {
                RouteChoices roadOnly = roads.Routes(fr, tr, startTime, policy, maxRoutes);
                if (roadOnly.HasRoute) return roadOnly;
                List<RouteRefusal> merged = [.. roadOnly.Refusals, fieldRefusal];
                string why = $"{roadOnly.WhyNot}; {reason}";
                return new RouteChoices([], DeduplicateRefusals(merged), why);
            }
            return new RouteChoices([], [fieldRefusal], $"No permitted route: {reason}");
        }

        // 3. Build or reuse cached Engine coarse grid for this mode and knowledge revision.
        CoarseEngineGrid grid = GetGrid(policy, startTime);

        // 4. Validate off-road endpoints stand on legal open ground.
        GroundPoint? fromGround = null;
        if (fromRoad is null)
        {
            if (!grid.TryResolveLegalPoint(fromSpot, fromLayer, policy, out GroundPoint gp, out string? whyStart))
                return new RouteChoices([], [new RouteRefusal("start", whyStart!)], $"Start is not on legal ground: {whyStart}");
            fromGround = gp;
        }
        else if (grid.TryResolveLegalPoint(fromSpot, fromLayer, policy, out GroundPoint roadStartGp, out _))
        {
            fromGround = roadStartGp;
        }

        GroundPoint? toGround = null;
        if (toRoad is null)
        {
            if (!grid.TryResolveLegalPoint(toSpot, toLayer, policy, out GroundPoint gp, out string? whyGoal))
                return new RouteChoices([], [new RouteRefusal("destination", whyGoal!)], $"Destination is not on legal ground: {whyGoal}");
            toGround = gp;
        }
        else if (grid.TryResolveLegalPoint(toSpot, toLayer, policy, out GroundPoint roadGoalGp, out _))
        {
            toGround = roadGoalGp;
        }

        // Same off-road spot on same layer.
        if (fromGround is GroundPoint fg0 && toGround is GroundPoint tg0
            && fg0.Layer == tg0.Layer && Road.Flat(fg0.Feet, tg0.Feet) <= TravelMath.SameMetres)
        {
            double zeroScore = policy.Score(0, 0, []);
            return new RouteChoices([new RoutePreview([], startTime, startTime, 0, [], zeroScore)], []);
        }

        // 5. Pure off-road query when there is no RoadNetwork.
        if (roads is null)
        {
            CoarseEngineGrid.FieldPathResult direct = grid.FindPath(fromGround!.Value, toGround!.Value, policy);
            if (!direct.Reached)
            {
                List<RouteRefusal> refusals = DeduplicateRefusals(direct.Refusals);
                string why = refusals.Count > 0
                    ? $"No permitted route: {string.Join("; ", refusals.Select(r => $"{r.Where} ({r.Why})"))}"
                    : $"No permitted route: {direct.WhyNot}";
                return new RouteChoices([], refusals, why);
            }
            if (direct.Points.Count < 2)
            {
                double zeroScore = policy.Score(0, 0, []);
                return new RouteChoices([new RoutePreview([], startTime, startTime, 0, [], zeroScore)], []);
            }
            Road fieldLegRoad = new(FieldRoad.MakeName("direct", 0), ground.Place, direct.Points, direct.Gates);
            FieldPolicyAdapter adapter = new(ground, policy);
            RoadNetwork temp = new([fieldLegRoad]);
            return temp.Routes(new OnRoad(fieldLegRoad, 0), new OnRoad(fieldLegRoad, fieldLegRoad.Length), startTime, adapter, maxRoutes);
        }

        // 6. Mixed open-ground + RoadNetwork routing:
        //    Collect locally reachable, elevation-matched road join points, generate Engine-searched field legs,
        //    compose a query-local RoadNetwork, and price everything through W2a's exact RoadNetwork / TravelMath.
        return RouteMixed(grid, fromRoad, fromGround, toRoad, toGround, startTime, policy, maxRoutes);
    }

    private RouteChoices RouteMixed(
        CoarseEngineGrid grid,
        OnRoad? fromRoad,
        GroundPoint? fromGround,
        OnRoad? toRoad,
        GroundPoint? toGround,
        double startTime,
        IFieldRoutePolicy policy,
        int maxRoutes)
    {
        List<RouteRefusal> extraRefusals = [];
        List<Road> localRoads = [.. roads!.Roads];
        List<RoadJoinCandidate> roadJoins = CollectReachableRoadJoins(grid, fromGround, toGround, policy);

        // Track field road endpoints that attach to permanent roads or to synthetic start/goal anchor nodes.
        List<GeneratedConnector> connectors = [];
        HashSet<string> connectorKeys = new(StringComparer.Ordinal);
        int fieldCounter = 0;

        void TryAddConnector(
            string tag,
            in GroundPoint aGround,
            OnRoad? aRoad,
            bool aIsStart,
            in GroundPoint bGround,
            OnRoad? bRoad,
            bool bIsGoal)
        {
            if (aRoad is OnRoad ar && bRoad is OnRoad br && ar.Road == br.Road && Math.Abs(ar.Metres - br.Metres) <= SameJoinMetres)
                return;
            if (aGround.Layer == bGround.Layer && Road.Flat(aGround.Feet, bGround.Feet) <= TravelMath.SameMetres)
                return;

            string key = string.Create(CultureInfo.InvariantCulture,
                $"{aGround.Feet.X:0.00},{aGround.Feet.Y:0.00},{aGround.Feet.Z:0.00},{aGround.Layer}->{bGround.Feet.X:0.00},{bGround.Feet.Y:0.00},{bGround.Feet.Z:0.00},{bGround.Layer}");
            if (!connectorKeys.Add(key)) return;

            CoarseEngineGrid.FieldPathResult path = grid.FindPath(aGround, bGround, policy);
            if (!path.Reached)
            {
                extraRefusals.AddRange(path.Refusals);
                return;
            }
            if (path.Points.Count < 2) return;

            // Ensure exact endpoint coordinates match road spots when connecting to roads so RoadTravel.ValidateConnectedLegs
            // sees zero horizontal gap at joins.
            Vector3[] pts = [.. path.Points];
            if (aRoad is OnRoad ra) pts[0] = ra.At().Feet;
            if (bRoad is OnRoad rb) pts[^1] = rb.At().Feet;
            if (Road.Flat(pts[0], pts[^1]) <= TravelMath.SameMetres && pts.Length == 2) return;

            Road fieldRoad = new(FieldRoad.MakeName(tag, fieldCounter++), ground.Place, pts, path.Gates);
            localRoads.Add(fieldRoad);
            connectors.Add(new GeneratedConnector(fieldRoad, aRoad, bRoad, aIsStart, bIsGoal));
        }

        // 6a. Direct field leg from start -> goal (when both can step onto open ground).
        if (fromGround is GroundPoint fg && toGround is GroundPoint tg)
            TryAddConnector("direct", fg, fromRoad, aIsStart: fromRoad is null, tg, toRoad, bIsGoal: toRoad is null);

        // 6b. Field entry legs from start to reachable road joins (nearest per road + junctions/places).
        if (fromGround is GroundPoint fgEntry)
        {
            foreach (RoadJoinCandidate join in SelectBestJoinsFor(roadJoins, fgEntry, maxPerRoad: 2))
                TryAddConnector("join", fgEntry, fromRoad, aIsStart: fromRoad is null, join.Ground, join.Position, bIsGoal: false);
        }

        // 6c. Field exit legs from reachable road leaves to goal.
        if (toGround is GroundPoint tgExit)
        {
            foreach (RoadJoinCandidate leave in SelectBestJoinsFor(roadJoins, tgExit, maxPerRoad: 2))
                TryAddConnector("leave", leave.Ground, leave.Position, aIsStart: false, tgExit, toRoad, bIsGoal: toRoad is null);
        }

        // 6d. Cross-branch field connectors between distinct permanent roads (e.g., leaving the road at a fork or
        //     before a shut gate to cross a field and join another branch on the right bank).
        List<RoadJoinCandidate> branchAnchors = SelectCrossBranchAnchors(roadJoins);
        for (int i = 0; i < branchAnchors.Count; i++)
        {
            RoadJoinCandidate a = branchAnchors[i];
            for (int j = i + 1; j < branchAnchors.Count; j++)
            {
                RoadJoinCandidate b = branchAnchors[j];
                if (a.Position.Road == b.Position.Road) continue;
                // Only connect branches that share a connected coarse component (O(1)).
                if (a.Component != b.Component) continue;
                TryAddConnector("cut", a.Ground, a.Position, aIsStart: false, b.Ground, b.Position, bIsGoal: false);
                TryAddConnector("cut", b.Ground, b.Position, aIsStart: false, a.Ground, a.Position, bIsGoal: false);
            }
        }

        // Also allow leaving a road right before a known-closed gate to rejoin past it or on another branch.
        if (fromRoad is OnRoad frKnown && fromGround is GroundPoint frGp)
        {
            foreach (RoadJoinCandidate other in branchAnchors)
            {
                if (other.Position.Road == frKnown.Road && Math.Abs(other.Position.Metres - frKnown.Metres) <= SameJoinMetres)
                    continue;
                TryAddConnector("detour", frGp, frKnown, aIsStart: false, other.Ground, other.Position, bIsGoal: false);
            }
        }

        // 6e. Build query-local RoadJunctions merging any links that land on the same (Road, Metres).
        JunctionBuilder junctionBuilder = new(roads.Junctions);

        // If start or goal is off-road, link all outgoing/incoming field connectors together at a shared anchor junction
        // and pick the start/goal OnRoad on the first matching connector.
        OnRoad? queryStart = fromRoad;
        OnRoad? queryGoal = toRoad;

        List<OnRoad> startLinks = [];
        List<OnRoad> goalLinks = [];

        foreach (GeneratedConnector conn in connectors)
        {
            OnRoad connStart = new(conn.FieldRoad, 0);
            OnRoad connEnd = new(conn.FieldRoad, conn.FieldRoad.Length);

            if (conn.FromRoad is OnRoad ra)
                junctionBuilder.Link(new OnRoad(ra.Road, ra.Metres), connStart);
            else if (conn.FromIsStart)
                startLinks.Add(connStart);

            if (conn.ToRoad is OnRoad rb)
                junctionBuilder.Link(new OnRoad(rb.Road, rb.Metres), connEnd);
            else if (conn.ToIsGoal)
                goalLinks.Add(connEnd);
        }

        if (queryStart is null)
        {
            if (startLinks.Count == 0)
            {
                extraRefusals.AddRange(grid.CrossingRefusals);
                List<RouteRefusal> dedup = DeduplicateRefusals(extraRefusals);
                string why = dedup.Count > 0
                    ? $"No permitted route: {string.Join("; ", dedup.Select(r => $"{r.Where} ({r.Why})"))}"
                    : "No open-ground route leaves the start point.";
                return new RouteChoices([], dedup, why);
            }
            queryStart = startLinks[0];
            for (int i = 1; i < startLinks.Count; i++)
                junctionBuilder.Link(startLinks[0], startLinks[i]);
        }

        if (queryGoal is null)
        {
            if (goalLinks.Count == 0)
            {
                extraRefusals.AddRange(grid.CrossingRefusals);
                List<RouteRefusal> dedup = DeduplicateRefusals(extraRefusals);
                string why = dedup.Count > 0
                    ? $"No permitted route: {string.Join("; ", dedup.Select(r => $"{r.Where} ({r.Why})"))}"
                    : "No open-ground route reaches the destination.";
                return new RouteChoices([], dedup, why);
            }
            queryGoal = goalLinks[0];
            for (int i = 1; i < goalLinks.Count; i++)
                junctionBuilder.Link(goalLinks[0], goalLinks[i]);
        }

        RoadNetwork combined = new(localRoads, junctionBuilder.Build());
        FieldPolicyAdapter adapter = new(ground, policy);
        RouteChoices choices = combined.Routes(queryStart.Value, queryGoal.Value, startTime, adapter, maxRoutes);

        if (choices.HasRoute)
            return choices;

        List<RouteRefusal> allRefusals = [];
        foreach (RouteRefusal r in choices.Refusals)
            if (!r.Where.StartsWith(FieldRoad.Prefix, StringComparison.Ordinal)) allRefusals.Add(r);
        allRefusals.AddRange(extraRefusals);
        allRefusals.AddRange(grid.CrossingRefusals);
        List<RouteRefusal> finalRefusals = DeduplicateRefusals(allRefusals);
        string finalWhy = finalRefusals.Count > 0
            ? $"No permitted route: {string.Join("; ", finalRefusals.Select(r => $"{r.Where} ({r.Why})"))}"
            : choices.WhyNot ?? "No permitted route reaches the destination.";
        return new RouteChoices([], finalRefusals, finalWhy);
    }

    private List<RoadJoinCandidate> CollectReachableRoadJoins(
        CoarseEngineGrid grid,
        GroundPoint? fromGround,
        GroundPoint? toGround,
        IFieldRoutePolicy policy)
    {
        if (!cachedStaticJoins.TryGetValue(policy.ModeKey, out var cached)
            || cached.GroundRev != ground.Revision
            || cached.PolicyRev != policy.PolicyRevision)
        {
            List<RoadJoinCandidate> staticJoins = BuildStaticRoadJoins(grid, policy);
            cached = (ground.Revision, policy.PolicyRevision, staticJoins);
            cachedStaticJoins[policy.ModeKey] = cached;
        }

        List<RoadJoinCandidate> candidates = [.. cached.Joins];
        if (fromGround is null && toGround is null) return candidates;

        foreach (Road road in roads!.Roads)
        {
            if (!string.Equals(road.Place, ground.Place, StringComparison.Ordinal)) continue;
            if (fromGround is GroundPoint fg) TryAddDynamicJoin(candidates, grid, road, ProjectNearestAlongRoad(road, fg.Feet), policy);
            if (toGround is GroundPoint tg) TryAddDynamicJoin(candidates, grid, road, ProjectNearestAlongRoad(road, tg.Feet), policy);
        }
        return candidates;
    }

    private List<RoadJoinCandidate> BuildStaticRoadJoins(CoarseEngineGrid grid, IFieldRoutePolicy policy)
    {
        List<RoadJoinCandidate> candidates = [];
        double sampleStep = Math.Max(ground.CellSize, 4.0);

        foreach (Road road in roads!.Roads)
        {
            if (!string.Equals(road.Place, ground.Place, StringComparison.Ordinal)) continue;

            SortedSet<double> marks = [0.0, road.Length];
            foreach (RoadJunction j in roads.JunctionsOn(road))
            {
                foreach (OnRoad link in j.Links)
                    if (link.Road == road) marks.Add(link.Metres);
            }
            foreach (RoadPlace p in roads.Places)
                if (p.Position.Road == road) marks.Add(p.Position.Metres);
            foreach (Gate g in road.Gates)
            {
                if (g.Metres > 0.5) marks.Add(g.Metres - 0.5);
                if (g.Metres + 0.5 < road.Length) marks.Add(g.Metres + 0.5);
            }
            for (double m = sampleStep; m < road.Length - 0.5; m += sampleStep)
                marks.Add(m);

            double lastKept = -1e9;
            foreach (double rawMark in marks)
            {
                double m = Math.Clamp(rawMark, 0, road.Length);
                if (m - lastKept < 0.25 && m < road.Length - TravelMath.SameMetres) continue;
                if (TryBuildJoin(grid, road, m, policy, out RoadJoinCandidate candidate))
                {
                    candidates.Add(candidate);
                    lastKept = m;
                }
            }
        }
        return candidates;
    }

    private void TryAddDynamicJoin(List<RoadJoinCandidate> list, CoarseEngineGrid grid, Road road, double rawMark, IFieldRoutePolicy policy)
    {
        double m = Math.Clamp(rawMark, 0, road.Length);
        for (int i = 0; i < list.Count; i++)
            if (list[i].Position.Road == road && Math.Abs(list[i].Position.Metres - m) < 0.25) return;
        if (TryBuildJoin(grid, road, m, policy, out RoadJoinCandidate candidate))
            list.Add(candidate);
    }

    private bool TryBuildJoin(CoarseEngineGrid grid, Road road, double m, IFieldRoutePolicy policy, out RoadJoinCandidate candidate)
    {
        Spot roadSpot = road.At(m);
        // Road joins must match real ground elevation (prevents joining a bridge deck from an underpass).
        if (!grid.TryResolveLegalPoint(roadSpot, preferredLayer: null, policy, out GroundPoint gp, out _)
            || Math.Abs(roadSpot.Feet.Y - gp.Feet.Y) > policy.MaxJoinElevationDiff)
        {
            candidate = default;
            return false;
        }
        List<CoarseEngineGrid.AnchorLink> anchors = grid.AnchorPoint(gp, policy);
        if (anchors.Count == 0)
        {
            candidate = default;
            return false;
        }
        bool isLandmark = m <= TravelMath.SameMetres
            || m >= road.Length - TravelMath.SameMetres
            || roads!.JunctionAt(road, m) is not null;
        candidate = new RoadJoinCandidate(new OnRoad(road, m), gp, anchors[0].Node, grid.ComponentOf(anchors[0].Node), isLandmark);
        return true;
    }

    private static List<RoadJoinCandidate> SelectBestJoinsFor(
        List<RoadJoinCandidate> all,
        in GroundPoint anchor,
        int maxPerRoad)
    {
        Dictionary<Road, List<RoadJoinCandidate>> byRoad = [];
        foreach (RoadJoinCandidate c in all)
        {
            if (!byRoad.TryGetValue(c.Position.Road, out List<RoadJoinCandidate>? list))
                byRoad[c.Position.Road] = list = [];
            list.Add(c);
        }

        Vector3 anchorFeet = anchor.Feet;
        List<RoadJoinCandidate> selected = [];
        foreach (List<RoadJoinCandidate> list in byRoad.Values)
        {
            list.Sort((a, b) =>
            {
                int cmp = Road.Flat(anchorFeet, a.Ground.Feet).CompareTo(Road.Flat(anchorFeet, b.Ground.Feet));
                return cmp != 0 ? cmp : a.Position.Metres.CompareTo(b.Position.Metres);
            });
            int taken = 0;
            for (int i = 0; i < list.Count && taken < maxPerRoad; i++)
            {
                // Avoid near-duplicate join marks on the same road.
                if (taken > 0 && Math.Abs(list[i].Position.Metres - selected[^1].Position.Metres) < 2.0) continue;
                selected.Add(list[i]);
                taken++;
            }
        }
        return selected;
    }

    private static List<RoadJoinCandidate> SelectCrossBranchAnchors(List<RoadJoinCandidate> all)
    {
        Dictionary<Road, List<RoadJoinCandidate>> byRoad = [];
        foreach (RoadJoinCandidate c in all)
        {
            if (!byRoad.TryGetValue(c.Position.Road, out List<RoadJoinCandidate>? list))
                byRoad[c.Position.Road] = list = [];
            list.Add(c);
        }

        List<RoadJoinCandidate> anchors = [];
        foreach (List<RoadJoinCandidate> list in byRoad.Values)
        {
            // Keep landmarks (endpoints / junctions) plus the midpoint mark on each road so cross-branch shortcuts can
            // leave and join naturally without O(N^2) connector explosion.
            int added = 0;
            foreach (RoadJoinCandidate c in list)
            {
                if (!c.IsLandmark) continue;
                anchors.Add(c);
                added++;
                if (added >= 3) break;
            }
            if (list.Count > 2)
            {
                RoadJoinCandidate mid = list[list.Count / 2];
                if (!anchors.Contains(mid)) anchors.Add(mid);
            }
            else if (added == 0 && list.Count > 0)
            {
                anchors.Add(list[0]);
            }
        }
        return anchors;
    }

    private static double ProjectNearestAlongRoad(Road road, Vector3 feet)
    {
        IReadOnlyList<Vector3> pts = road.Points;
        double acc = 0;
        double bestMetres = 0;
        double bestDistSq = double.PositiveInfinity;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            Vector3 a = pts[i], b = pts[i + 1];
            double dx = (double)b.X - a.X, dz = (double)b.Z - a.Z;
            double lenSq = dx * dx + dz * dz;
            double len = Math.Sqrt(lenSq);
            double t = lenSq > 0 ? Math.Clamp((((double)feet.X - a.X) * dx + ((double)feet.Z - a.Z) * dz) / lenSq, 0, 1) : 0;
            double px = a.X + dx * t, pz = a.Z + dz * t;
            double ex = (double)feet.X - px, ez = (double)feet.Z - pz;
            double dSq = ex * ex + ez * ez;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestMetres = Math.Clamp(acc + len * t, 0, road.Length);
            }
            acc += len;
        }
        return bestMetres;
    }

    private bool TryResolveEndpoint(
        in TravelPoint point,
        out OnRoad? onRoad,
        out Spot spot,
        out int? layer,
        out string? error)
    {
        switch (point.Kind)
        {
            case TravelPointKind.Road:
                if (roads is null || !roads.TryGetRoad(point.OnRoad.Road.Name, out _))
                {
                    onRoad = null;
                    spot = default;
                    layer = null;
                    error = $"road '{point.OnRoad.Road.Name}' is not in this network";
                    return false;
                }
                onRoad = point.OnRoad;
                spot = point.OnRoad.At();
                layer = null;
                error = null;
                return true;

            case TravelPointKind.Place:
                if (roads is null || !roads.TryGetPlace(point.PlaceName!, out OnRoad named))
                {
                    onRoad = null;
                    spot = default;
                    layer = null;
                    error = $"unknown road place '{point.PlaceName}'";
                    return false;
                }
                onRoad = named;
                spot = named.At();
                layer = null;
                error = null;
                return true;

            case TravelPointKind.Field:
                onRoad = null;
                spot = point.Spot;
                layer = point.Layer;
                error = null;
                return true;

            default:
                onRoad = null;
                spot = default;
                layer = null;
                error = "uninitialized travel point";
                return false;
        }
    }

    private CoarseEngineGrid GetGrid(IFieldRoutePolicy policy, double queryTime)
    {
        string key = policy.ModeKey;
        if (!gridsByMode.TryGetValue(key, out CoarseEngineGrid? grid))
        {
            grid = new CoarseEngineGrid(spatial, ground);
            gridsByMode[key] = grid;
        }
        if (!grid.Matches(policy))
            grid.Build(policy, queryTime);
        return grid;
    }

    private static List<RouteRefusal> DeduplicateRefusals(IReadOnlyList<RouteRefusal> raw)
    {
        List<RouteRefusal> unique = [];
        HashSet<(string, string)> seen = [];
        foreach (RouteRefusal r in raw)
            if (seen.Add((r.Where, r.Why))) unique.Add(r);
        unique.Sort(static (a, b) =>
        {
            int cmp = string.CompareOrdinal(a.Where, b.Where);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.Why, b.Why);
        });
        return unique;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (CoarseEngineGrid grid in gridsByMode.Values)
            grid.Dispose();
        gridsByMode.Clear();
    }

    private readonly record struct RoadJoinCandidate(
        OnRoad Position,
        GroundPoint Ground,
        CoarseEngineGrid.CoarseNode AnchorNode,
        int Component,
        bool IsLandmark);

    private readonly record struct GeneratedConnector(
        Road FieldRoad,
        OnRoad? FromRoad,
        OnRoad? ToRoad,
        bool FromIsStart,
        bool ToIsGoal);

    private sealed class FieldPolicyAdapter(IOpenGround ground, IFieldRoutePolicy inner) : IRoutePolicy
    {
        private readonly Dictionary<string, FieldCrossing> crossingsByName =
            ground.Crossings.ToDictionary(c => c.Name, StringComparer.Ordinal);

        public bool MayUse(RouteLeg leg, out string? whyNot)
        {
            if (FieldRoad.IsFieldRoad(leg.Road))
            {
                if (leg.Direction != RoadDirection.Forward)
                {
                    whyNot = "field leg is directed forward";
                    return false;
                }
                whyNot = null;
                return true;
            }
            return inner.MayUse(leg, out whyNot);
        }

        public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
        {
            if (FieldRoad.IsFieldRoad(road) && crossingsByName.TryGetValue(gate.Name, out FieldCrossing? crossing))
                return inner.KnownMayCross(crossing, moment, out whyNot);
            return inner.KnownMayPass(road, gate, moment, out whyNot);
        }

        public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment)
        {
            if (FieldRoad.IsFieldRoad(road))
            {
                return FieldRoad.ConditionAt(
                    ground, road, direction, along, moment, inner.MaxJoinElevationDiff,
                    (pt, a, m, nextBoundary) => inner.ExpectedFieldConditionAt(pt, a, m, nextBoundary));
            }
            return inner.ExpectedConditionAt(road, direction, along, moment);
        }

        public IReadOnlyList<TravelCost>? ExpectedEntryCosts(RouteLeg leg, double moment) =>
            inner.ExpectedEntryCosts(leg, moment);

        public double Score(double duration, double distance, IReadOnlyList<TravelCost> costs) =>
            inner.Score(duration, distance, costs);
    }

    private sealed class JunctionBuilder
    {
        private sealed class Group(string name, List<OnRoad> links)
        {
            public string Name { get; } = name;
            public List<OnRoad> Links { get; } = links;
        }

        private readonly List<Group> groups = [];
        private int syntheticCount;

        public JunctionBuilder(IReadOnlyList<RoadJunction> existing)
        {
            foreach (RoadJunction j in existing)
                groups.Add(new Group(j.Name, [.. j.Links]));
        }

        public void Link(OnRoad a, OnRoad b)
        {
            Group? ga = Find(a);
            Group? gb = Find(b);
            if (ga is null && gb is null)
            {
                groups.Add(new Group(string.Create(CultureInfo.InvariantCulture, $"field-join-{syntheticCount++}"), [a, b]));
            }
            else if (ga is not null && gb is null)
            {
                AddUnique(ga, b);
            }
            else if (ga is null && gb is not null)
            {
                AddUnique(gb, a);
            }
            else if (!ReferenceEquals(ga, gb))
            {
                foreach (OnRoad link in gb!.Links) AddUnique(ga!, link);
                groups.Remove(gb);
            }
        }

        public List<RoadJunction> Build()
        {
            List<RoadJunction> result = new(groups.Count);
            foreach (Group g in groups)
                result.Add(new RoadJunction(g.Name, g.Links));
            return result;
        }

        private Group? Find(OnRoad point)
        {
            foreach (Group g in groups)
                foreach (OnRoad existing in g.Links)
                    if (existing.Road == point.Road && Math.Abs(existing.Metres - point.Metres) <= TravelMath.SameMetres)
                        return g;
            return null;
        }

        private static void AddUnique(Group g, OnRoad point)
        {
            foreach (OnRoad existing in g.Links)
                if (existing.Road == point.Road && Math.Abs(existing.Metres - point.Metres) <= TravelMath.SameMetres)
                    return;
            g.Links.Add(point);
        }
    }
}
