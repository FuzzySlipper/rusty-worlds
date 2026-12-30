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

    /// <summary>Whether the coarse open-ground search grid is already built and up to date for <paramref name="policy"/>.</summary>
    public bool IsPrepared(IFieldRoutePolicy policy)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(policy);
        return gridsByMode.TryGetValue(policy.ModeKey, out CoarseEngineGrid? grid) && grid.Matches(policy);
    }

    /// <summary>
    /// Builds (or finishes building) the coarse open-ground search grid ahead of time (for example when a place loads)
    /// so the first map pointer hover does not stall waiting for coarse cell sampling.
    /// </summary>
    public void Prepare(IFieldRoutePolicy policy, double startTime)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(policy);
        if (!double.IsFinite(startTime))
            throw new ArgumentOutOfRangeException(nameof(startTime), $"Start time must be finite, not {startTime}.");
        if (!policy.MayUseField(out _)) return;
        CoarseEngineGrid grid = GetOrCreateGrid(policy);
        grid.EnsureBuilt(policy, startTime);
    }

    /// <summary>
    /// Advances coarse open-ground grid preparation by up to <paramref name="maxCells"/> cells (or edge-nodes),
    /// returning <c>true</c> once the grid is published and ready. Call across update frames while a place loads or
    /// runs so large maps never hitch on the first pointer preview (works on single-threaded browser builds as well).
    /// </summary>
    public bool PrepareStep(IFieldRoutePolicy policy, double startTime, int maxCells = 256)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(policy);
        if (!double.IsFinite(startTime))
            throw new ArgumentOutOfRangeException(nameof(startTime), $"Start time must be finite, not {startTime}.");
        if (!policy.MayUseField(out _)) return true;
        CoarseEngineGrid grid = GetOrCreateGrid(policy);
        return grid.PrepareStep(policy, startTime, maxCells);
    }

    /// <summary>
    /// Marks only the coarse cells overlapping [<paramref name="min"/> .. <paramref name="max"/>] (plus a 1-cell border
    /// for adjacent edges) dirty after a localized ground or hazard-area change. Call this after applying the change to
    /// <see cref="Ground"/> so the next query or <see cref="PrepareStep"/> re-samples only that patch instead of rebuilding
    /// the entire map. Changes made without calling this method fall back safely to a full rebuild on revision change.
    /// </summary>
    public void InvalidateRegion(Vector2 min, Vector2 max)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        foreach (CoarseEngineGrid grid in gridsByMode.Values)
            grid.MarkDirtyRegion(min, max);
        cachedStaticJoins.Clear();
    }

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
        Dictionary<string, Road> fieldRoadsByName = new(StringComparer.Ordinal);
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
            foreach (RouteLegPreview legPreview in best.Legs)
            {
                Road r = legPreview.Leg.Road;
                if (FieldRoad.IsFieldRoad(r))
                {
                    if (fieldRoadsByName.TryGetValue(r.Name, out Road? existing) && !ReferenceEquals(existing, r))
                    {
                        string uniqueName = string.Create(CultureInfo.InvariantCulture, $"{r.Name}-s{i}");
                        Road renamed = new(uniqueName, r.Place, r.Points, r.Gates);
                        fieldRoadsByName[uniqueName] = renamed;
                        RouteLeg oldLeg = legPreview.Leg;
                        RouteLeg newLeg = new(renamed, oldLeg.FromMetres, oldLeg.ToMetres, oldLeg.Direction, oldLeg.ViaJunction);
                        combinedLegs.Add(legPreview with { Leg = newLeg });
                        continue;
                    }
                    fieldRoadsByName[r.Name] = r;
                }
                combinedLegs.Add(legPreview);
            }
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
            List<Road> directRoads = [];
            List<RouteRefusal> directRefusals = [];
            AddFieldLegsWithCrossingFallbacks(
                grid, "direct", fromGround!.Value, aRoad: null, toGround!.Value, bRoad: null,
                startTime, policy, directRoads, directRefusals, out bool zeroLength, out _);

            if (zeroLength)
            {
                double zeroScore = policy.Score(0, 0, []);
                return new RouteChoices([new RoutePreview([], startTime, startTime, 0, [], zeroScore)], []);
            }
            if (directRoads.Count == 0)
            {
                List<RouteRefusal> refusals = DeduplicateRefusals(directRefusals);
                string why = refusals.Count > 0
                    ? $"No permitted route: {string.Join("; ", refusals.Select(r => $"{r.Where} ({r.Why})"))}"
                    : "No permitted route reaches the destination.";
                return new RouteChoices([], refusals, why);
            }

            JunctionBuilder tempJunctions = new([]);
            for (int i = 1; i < directRoads.Count; i++)
            {
                tempJunctions.Link(new OnRoad(directRoads[0], 0), new OnRoad(directRoads[i], 0));
                tempJunctions.Link(new OnRoad(directRoads[0], directRoads[0].Length), new OnRoad(directRoads[i], directRoads[i].Length));
            }

            FieldPolicyAdapter adapter = new(ground, policy);
            RoadNetwork temp = new(directRoads, tempJunctions.Build());
            RouteChoices res = temp.Routes(new OnRoad(directRoads[0], 0), new OnRoad(directRoads[0], directRoads[0].Length), startTime, adapter, maxRoutes);
            if (res.HasRoute) return res;

            List<RouteRefusal> mergedRefusals = [];
            foreach (RouteRefusal r in res.Refusals)
                if (!r.Where.StartsWith(FieldRoad.Prefix, StringComparison.Ordinal)) mergedRefusals.Add(r);
            mergedRefusals.AddRange(directRefusals);
            mergedRefusals.AddRange(grid.CrossingRefusals);
            List<RouteRefusal> finalRefusals = DeduplicateRefusals(mergedRefusals);
            string finalWhy = finalRefusals.Count > 0
                ? $"No permitted route: {string.Join("; ", finalRefusals.Select(r => $"{r.Where} ({r.Why})"))}"
                : res.WhyNot ?? "No permitted route reaches the destination.";
            return new RouteChoices([], finalRefusals, finalWhy);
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

        bool TryAddConnector(
            string tag,
            in GroundPoint aGround,
            OnRoad? aRoad,
            bool aIsStart,
            in GroundPoint bGround,
            OnRoad? bRoad,
            bool bIsGoal,
            bool keepRefusedOnly = true)
        {
            if (aRoad is OnRoad ar && bRoad is OnRoad br && ar.Road == br.Road && Math.Abs(ar.Metres - br.Metres) <= SameJoinMetres)
                return false;
            if (aGround.Layer == bGround.Layer && Road.Flat(aGround.Feet, bGround.Feet) <= TravelMath.SameMetres)
                return false;

            string key = string.Create(CultureInfo.InvariantCulture,
                $"{aGround.Feet.X:0.00},{aGround.Feet.Y:0.00},{aGround.Feet.Z:0.00},{aGround.Layer}->{bGround.Feet.X:0.00},{bGround.Feet.Y:0.00},{bGround.Feet.Z:0.00},{bGround.Layer}");
            if (!connectorKeys.Add(key)) return true;

            List<Road> generated = [];
            AddFieldLegsWithCrossingFallbacks(
                grid, tag, aGround, aRoad, bGround, bRoad,
                startTime, policy, generated, extraRefusals, out _, out bool hasUnrefusedLeg);

            if (generated.Count == 0) return false;
            if (!hasUnrefusedLeg && !keepRefusedOnly) return false;
            foreach (Road fieldRoad in generated)
            {
                localRoads.Add(fieldRoad);
                connectors.Add(new GeneratedConnector(tag, fieldRoad, aGround, aRoad, bGround, bRoad, aIsStart, bIsGoal));
            }
            return hasUnrefusedLeg;
        }

        // 6a. Direct field leg from start -> goal (when both can step onto open ground).
        if (fromGround is GroundPoint fg && toGround is GroundPoint tg)
            TryAddConnector("direct", fg, fromRoad, aIsStart: fromRoad is null, tg, toRoad, bIsGoal: toRoad is null);

        // 6b. Field entry legs from start to reachable road joins: filter wrong-bank components in O(1) and continue
        //     along each road until up to 2 genuinely passable joins succeed (so wrong-bank marks or marks reachable only
        //     across a known-closed crossing never starve an upstream road bridge).
        if (fromGround is GroundPoint fgEntry)
        {
            HashSet<int> fromComponents = ComponentsOf(grid, fgEntry, policy);
            AddBestRoadJoins(roadJoins, fgEntry, fromComponents, maxPerRoad: 2,
                (join, keepRefusedOnly) => TryAddConnector("join", fgEntry, fromRoad, aIsStart: fromRoad is null, join.Ground, join.Position, bIsGoal: false, keepRefusedOnly));
        }

        // 6c. Field exit legs from reachable road leaves to goal.
        if (toGround is GroundPoint tgExit)
        {
            HashSet<int> toComponents = ComponentsOf(grid, tgExit, policy);
            AddBestRoadJoins(roadJoins, tgExit, toComponents, maxPerRoad: 2,
                (leave, keepRefusedOnly) => TryAddConnector("leave", leave.Ground, leave.Position, aIsStart: false, tgExit, toRoad, bIsGoal: toRoad is null, keepRefusedOnly));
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

        // If W2a pricing refused a scheduled FieldCrossing after accounting for preceding legs or mid-leg speed changes,
        // retry affected connectors AND rescan road joins/exits/cross-branch anchors with those refused crossings excluded
        // so open alternate crossings or upstream road bridges are discovered while retaining scheduled options.
        if (ground.Crossings.Count > 0 && choices.Refusals.Count > 0)
        {
            HashSet<string> knownCrossingNames = new(ground.Crossings.Select(c => c.Name), StringComparer.Ordinal);
            HashSet<string> retriedExclusions = new(StringComparer.Ordinal);
            HashSet<string> seenRoadNames = new(localRoads.Select(r => r.Name), StringComparer.Ordinal);
            int maxRetries = ground.Crossings.Count;

            for (int retry = 0; retry < maxRetries; retry++)
            {
                List<string> newlyRefusedCrossings = [];
                foreach (RouteRefusal refusal in choices.Refusals)
                    if (knownCrossingNames.Contains(refusal.Where) && retriedExclusions.Add(refusal.Where))
                        newlyRefusedCrossings.Add(refusal.Where);
                if (newlyRefusedCrossings.Count == 0) break;

                int[] excludedComp = grid.ComputeComponentsExcluding(retriedExclusions);
                Dictionary<string, bool> retryResults = new(StringComparer.Ordinal);
                bool addedAlternate = false;

                bool TryAddRetryConnector(
                    string tag,
                    in GroundPoint aGround,
                    OnRoad? aRoad,
                    bool aIsStart,
                    in GroundPoint bGround,
                    OnRoad? bRoad,
                    bool bIsGoal,
                    bool keepRefusedOnly)
                {
                    if (aRoad is OnRoad ar && bRoad is OnRoad br && ar.Road == br.Road && Math.Abs(ar.Metres - br.Metres) <= SameJoinMetres)
                        return false;
                    if (aGround.Layer == bGround.Layer && Road.Flat(aGround.Feet, bGround.Feet) <= TravelMath.SameMetres)
                        return false;

                    string key = string.Create(CultureInfo.InvariantCulture,
                        $"{aGround.Feet.X:0.00},{aGround.Feet.Y:0.00},{aGround.Feet.Z:0.00},{aGround.Layer}->{bGround.Feet.X:0.00},{bGround.Feet.Y:0.00},{bGround.Feet.Z:0.00},{bGround.Layer}");
                    if (retryResults.TryGetValue(key, out bool cachedOutcome))
                        return cachedOutcome;

                    List<Road> generated = [];
                    AddFieldLegsWithCrossingFallbacks(
                        grid, tag, aGround, aRoad, bGround, bRoad,
                        startTime, policy, generated, extraRefusals, out _, out bool hasUnrefusedLeg,
                        initialExcluded: retriedExclusions, initialExcludedComponents: excludedComp);

                    if (generated.Count == 0 || (!hasUnrefusedLeg && !keepRefusedOnly))
                    {
                        retryResults[key] = false;
                        return false;
                    }

                    foreach (Road altRoad in generated)
                    {
                        if (!seenRoadNames.Add(altRoad.Name)) continue;
                        localRoads.Add(altRoad);
                        connectors.Add(new GeneratedConnector(tag, altRoad, aGround, aRoad, bGround, bRoad, aIsStart, bIsGoal));

                        OnRoad altStart = new(altRoad, 0);
                        OnRoad altEnd = new(altRoad, altRoad.Length);
                        if (aRoad is OnRoad fra) junctionBuilder.Link(new OnRoad(fra.Road, fra.Metres), altStart);
                        else if (aIsStart) junctionBuilder.Link(queryStart.Value, altStart);
                        if (bRoad is OnRoad trb) junctionBuilder.Link(new OnRoad(trb.Road, trb.Metres), altEnd);
                        else if (bIsGoal) junctionBuilder.Link(queryGoal.Value, altEnd);
                        addedAlternate = true;
                    }

                    retryResults[key] = hasUnrefusedLeg;
                    return hasUnrefusedLeg;
                }

                // 1. Retry existing connectors whose field legs relied on any refused crossing.
                int existingCount = connectors.Count;
                for (int i = 0; i < existingCount; i++)
                {
                    GeneratedConnector conn = connectors[i];
                    bool carriesRefused = false;
                    for (int g = 0; g < conn.FieldRoad.Gates.Count; g++)
                        if (retriedExclusions.Contains(conn.FieldRoad.Gates[g].Name)) { carriesRefused = true; break; }
                    if (!carriesRefused) continue;

                    TryAddRetryConnector(
                        conn.Tag, conn.FromGround, conn.FromRoad, conn.FromIsStart,
                        conn.ToGround, conn.ToRoad, conn.ToIsGoal, keepRefusedOnly: true);
                }

                // 2. Rescan road joins from start using the reduced component table so joins hidden behind a
                //    closing crossing discover upstream same-bank joins while keeping scheduled options intact.
                if (fromGround is GroundPoint fgRetryEntry)
                {
                    HashSet<int> fromExcludedComps = ComponentsOf(grid, fgRetryEntry, policy, excludedComp);
                    AddBestRoadJoins(roadJoins, fgRetryEntry, fromExcludedComps, maxPerRoad: 2,
                        (join, keepRefusedOnly) => TryAddRetryConnector(
                            "join", fgRetryEntry, fromRoad, aIsStart: fromRoad is null,
                            join.Ground, join.Position, bIsGoal: false, keepRefusedOnly),
                        excludedComp);
                }

                // 3. Rescan road exits to goal using the reduced component table so exits hidden behind a crossing
                //    that closes during the road approach (e.g. an upstream road bridge) are added cleanly.
                if (toGround is GroundPoint tgRetryExit)
                {
                    HashSet<int> toExcludedComps = ComponentsOf(grid, tgRetryExit, policy, excludedComp);
                    AddBestRoadJoins(roadJoins, tgRetryExit, toExcludedComps, maxPerRoad: 2,
                        (leave, keepRefusedOnly) => TryAddRetryConnector(
                            "leave", leave.Ground, leave.Position, aIsStart: false,
                            tgRetryExit, toRoad, bIsGoal: toRoad is null, keepRefusedOnly),
                        excludedComp);
                }

                // 4. Rescan cross-branch cuts and road detours per reduced component in case removing the refused
                //    crossing split a road across banks and exposed a new bank anchor.
                List<RoadJoinCandidate> excludedAnchors = SelectCrossBranchAnchors(roadJoins, excludedComp);
                for (int i = 0; i < excludedAnchors.Count; i++)
                {
                    RoadJoinCandidate a = excludedAnchors[i];
                    int compA = excludedComp[a.AnchorNode.Index];
                    for (int j = i + 1; j < excludedAnchors.Count; j++)
                    {
                        RoadJoinCandidate b = excludedAnchors[j];
                        if (a.Position.Road == b.Position.Road) continue;
                        if (compA != excludedComp[b.AnchorNode.Index]) continue;
                        TryAddRetryConnector("cut", a.Ground, a.Position, aIsStart: false, b.Ground, b.Position, bIsGoal: false, keepRefusedOnly: true);
                        TryAddRetryConnector("cut", b.Ground, b.Position, aIsStart: false, a.Ground, a.Position, bIsGoal: false, keepRefusedOnly: true);
                    }
                }
                if (fromRoad is OnRoad frRetry && fromGround is GroundPoint frRetryGp)
                {
                    HashSet<int> fromExcludedComps = ComponentsOf(grid, frRetryGp, policy, excludedComp);
                    foreach (RoadJoinCandidate other in excludedAnchors)
                    {
                        if (!fromExcludedComps.Contains(excludedComp[other.AnchorNode.Index])) continue;
                        if (other.Position.Road == frRetry.Road && Math.Abs(other.Position.Metres - frRetry.Metres) <= SameJoinMetres)
                            continue;
                        TryAddRetryConnector("detour", frRetryGp, frRetry, aIsStart: false, other.Ground, other.Position, bIsGoal: false, keepRefusedOnly: true);
                    }
                }

                if (!addedAlternate) break;
                combined = new RoadNetwork(localRoads, junctionBuilder.Build());
                choices = combined.Routes(queryStart.Value, queryGoal.Value, startTime, adapter, maxRoutes);
            }
        }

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

    private void AddFieldLegsWithCrossingFallbacks(
        CoarseEngineGrid grid,
        string tag,
        in GroundPoint aGround,
        OnRoad? aRoad,
        in GroundPoint bGround,
        OnRoad? bRoad,
        double startTime,
        IFieldRoutePolicy policy,
        List<Road> targetRoads,
        List<RouteRefusal> refusals,
        out bool zeroLength,
        out bool hasUnrefusedLeg,
        HashSet<string>? initialExcluded = null,
        int[]? initialExcludedComponents = null)
    {
        zeroLength = false;
        hasUnrefusedLeg = false;
        Dictionary<string, FieldCrossing>? crossingsByName = null;
        HashSet<string>? excluded = initialExcluded;
        int[]? excludedComp = initialExcludedComponents;
        bool ownsExcluded = false;
        int maxAttempts = Math.Max(1, ground.Crossings.Count - (initialExcluded?.Count ?? 0) + 1);

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            CoarseEngineGrid.FieldPathResult path = grid.FindPath(aGround, bGround, policy, excluded, excludedComp);
            if (!path.Reached)
            {
                if (attempt == 0 && initialExcluded is null) refusals.AddRange(path.Refusals);
                break;
            }
            if (path.Points.Count < 2)
            {
                if (attempt == 0)
                {
                    zeroLength = true;
                    hasUnrefusedLeg = true;
                }
                break;
            }

            Vector3[] pts = [.. path.Points];
            if (aRoad is OnRoad ra) pts[0] = ra.At().Feet;
            if (bRoad is OnRoad rb) pts[^1] = rb.At().Feet;
            if (Road.Flat(pts[0], pts[^1]) <= TravelMath.SameMetres && pts.Length == 2)
            {
                if (attempt == 0)
                {
                    zeroLength = true;
                    hasUnrefusedLeg = true;
                }
                break;
            }

            Road fieldRoad = new(FieldRoad.MakeName(tag, pts, path.Gates), ground.Place, pts, path.Gates);
            targetRoads.Add(fieldRoad);

            // Keep this leg in the graph so RoadNetwork evaluates KnownMayPass at the exact arrival moment (e.g., opening
            // after startTime). If a crossing gate on this leg is closed at the direct-arrival estimate, ALSO search with
            // that crossing excluded so an open alternate crossing is offered alongside it.
            if (path.Gates.Count == 0 || ground.Crossings.Count == 0)
            {
                hasUnrefusedLeg = true;
                break;
            }

            crossingsByName ??= ground.Crossings.ToDictionary(c => c.Name, StringComparer.Ordinal);
            string? closedCrossingName = FindClosedCrossingAtDirectArrival(fieldRoad, startTime, policy, crossingsByName);
            if (closedCrossingName is null)
            {
                hasUnrefusedLeg = true;
                break;
            }

            if (!ownsExcluded)
            {
                excluded = excluded is null
                    ? new HashSet<string>(StringComparer.Ordinal)
                    : new HashSet<string>(excluded, StringComparer.Ordinal);
                ownsExcluded = true;
            }
            excludedComp = null;
            if (!excluded!.Add(closedCrossingName)) break;
        }
    }

    private string? FindClosedCrossingAtDirectArrival(
        Road fieldRoad,
        double startTime,
        IFieldRoutePolicy policy,
        Dictionary<string, FieldCrossing> crossingsByName)
    {
        // Use exact W2a piecewise leg simulation so mid-leg condition boundaries (rain, mud, terrain changes)
        // compute exact arrival moments at every scheduled FieldCrossing gate.
        FieldPolicyAdapter adapter = new(ground, policy);
        RouteLeg leg = new(fieldRoad, 0, fieldRoad.Length, RoadDirection.Forward);
        if (!TravelMath.SimulateLeg(leg, startTime, startPassed: 0, adapter, out _, out RouteRefusal? refusal, out _)
            && refusal is RouteRefusal r
            && crossingsByName.ContainsKey(r.Where))
        {
            return r.Where;
        }
        return null;
    }

    private static HashSet<int> ComponentsOf(
        CoarseEngineGrid grid,
        in GroundPoint point,
        IFieldRoutePolicy policy,
        int[]? componentOverrides = null)
    {
        HashSet<int> comps = [];
        List<CoarseEngineGrid.AnchorLink> anchors = grid.AnchorPoint(point, policy);
        for (int i = 0; i < anchors.Count; i++)
            comps.Add(componentOverrides is null ? grid.ComponentOf(anchors[i].Node) : componentOverrides[anchors[i].Node.Index]);
        return comps;
    }

    private void AddBestRoadJoins(
        List<RoadJoinCandidate> all,
        in GroundPoint anchor,
        HashSet<int> anchorComponents,
        int maxPerRoad,
        Func<RoadJoinCandidate, bool, bool> tryAdd,
        int[]? componentOverrides = null)
    {
        Dictionary<Road, List<RoadJoinCandidate>> byRoad = [];
        foreach (RoadJoinCandidate c in all)
        {
            if (!byRoad.TryGetValue(c.Position.Road, out List<RoadJoinCandidate>? list))
                byRoad[c.Position.Road] = list = [];
            list.Add(c);
        }

        Vector3 anchorFeet = anchor.Feet;
        double shortDirectLimit = ground.CellSize * 2.5;
        foreach (List<RoadJoinCandidate> list in byRoad.Values)
        {
            list.Sort((a, b) =>
            {
                int cmp = Road.Flat(anchorFeet, a.Ground.Feet).CompareTo(Road.Flat(anchorFeet, b.Ground.Feet));
                return cmp != 0 ? cmp : a.Position.Metres.CompareTo(b.Position.Metres);
            });

            List<double> acceptedMetres = [];
            int wrongCompAttempts = 0;
            int refusedScheduledKept = 0;
            for (int i = 0; i < list.Count && acceptedMetres.Count < maxPerRoad; i++)
            {
                RoadJoinCandidate cand = list[i];
                int candComp = componentOverrides is null ? cand.Component : componentOverrides[cand.AnchorNode.Index];
                bool inSameComponent = anchorComponents.Contains(candComp);
                // Skip wrong-bank components in O(1) unless within short direct-step range on the same bank,
                // and cap wrong-bank short probes independently so they never suppress reachable same-component joins.
                if (!inSameComponent)
                {
                    if (Road.Flat(anchorFeet, cand.Ground.Feet) > shortDirectLimit || wrongCompAttempts >= 4)
                        continue;
                }

                bool tooClose = false;
                for (int k = 0; k < acceptedMetres.Count; k++)
                    if (Math.Abs(cand.Position.Metres - acceptedMetres[k]) < 2.0) { tooClose = true; break; }
                if (tooClose) continue;

                // Keep up to 2 refused-only scheduled crossing connectors (in case a later arrival opens that crossing),
                // but keep scanning until up to maxPerRoad genuinely passable joins succeed so a washed-out crossing
                // never crowds out an upstream road bridge!
                bool keepRefusedOnly = refusedScheduledKept < maxPerRoad;
                if (tryAdd(cand, keepRefusedOnly))
                {
                    acceptedMetres.Add(cand.Position.Metres);
                }
                else if (!inSameComponent)
                {
                    wrongCompAttempts++;
                }
                else if (keepRefusedOnly)
                {
                    refusedScheduledKept++;
                }
            }
        }
    }

    private static List<RoadJoinCandidate> SelectCrossBranchAnchors(
        List<RoadJoinCandidate> all,
        int[]? componentOverrides = null)
    {
        Dictionary<(Road Road, int Component), List<RoadJoinCandidate>> byRoadAndComp = [];
        foreach (RoadJoinCandidate c in all)
        {
            int comp = componentOverrides is null ? c.Component : componentOverrides[c.AnchorNode.Index];
            (Road, int) key = (c.Position.Road, comp);
            if (!byRoadAndComp.TryGetValue(key, out List<RoadJoinCandidate>? list))
                byRoadAndComp[key] = list = [];
            list.Add(c);
        }

        List<RoadJoinCandidate> anchors = [];
        foreach (List<RoadJoinCandidate> list in byRoadAndComp.Values)
        {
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

    private CoarseEngineGrid GetOrCreateGrid(IFieldRoutePolicy policy)
    {
        string key = policy.ModeKey;
        if (!gridsByMode.TryGetValue(key, out CoarseEngineGrid? grid))
        {
            grid = new CoarseEngineGrid(spatial, ground);
            gridsByMode[key] = grid;
        }
        return grid;
    }

    private CoarseEngineGrid GetGrid(IFieldRoutePolicy policy, double queryTime)
    {
        CoarseEngineGrid grid = GetOrCreateGrid(policy);
        grid.EnsureBuilt(policy, queryTime);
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
        string Tag,
        Road FieldRoad,
        GroundPoint FromGround,
        OnRoad? FromRoad,
        GroundPoint ToGround,
        OnRoad? ToRoad,
        bool FromIsStart,
        bool ToIsGoal);

    private sealed class FieldPolicyAdapter(IOpenGround ground, IFieldRoutePolicy inner) : IRoutePolicy
    {
        private readonly Dictionary<string, FieldCrossing> crossingsByName =
            ground.Crossings.ToDictionary(c => c.Name, StringComparer.Ordinal);
        private readonly Dictionary<ulong, FieldArea> areasById =
            ground.Areas.ToDictionary(a => a.Id);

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
            if (FieldRoad.IsFieldRoad(road))
            {
                if (crossingsByName.TryGetValue(gate.Name, out FieldCrossing? crossing))
                    return inner.KnownMayCross(crossing, moment, out whyNot);
                if (FieldRoad.TryParseAreaGate(gate.Name, out ulong areaId)
                    && areasById.TryGetValue(areaId, out FieldArea? area))
                {
                    if (area.Closed && inner.KnowsArea(area))
                    {
                        whyNot = string.IsNullOrWhiteSpace(area.Reason) ? $"area {area.Id} is closed" : area.Reason;
                        return false;
                    }
                    whyNot = null;
                    return true;
                }
            }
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
