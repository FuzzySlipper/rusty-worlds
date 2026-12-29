using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Roads;

/// <summary>
/// A real place along a <see cref="Road"/>, optionally preserving which side of a gate at <see cref="Metres"/>
/// the traveller stands on (<see cref="Passed"/>).
/// </summary>
public readonly record struct OnRoad
{
    public OnRoad(Road road, double metres, int? passed = null)
    {
        ArgumentNullException.ThrowIfNull(road);
        if (!double.IsFinite(metres) || metres < 0 || metres > road.Length)
            throw new ArgumentOutOfRangeException(nameof(metres), $"Metres {metres} lies outside '{road.Name}' (0..{road.Length}).");
        if (passed is int count)
        {
            if (count < 0 || count > road.Gates.Count)
                throw new ArgumentOutOfRangeException(nameof(passed), $"Passed gates {count} is out of range for '{road.Name}' ({road.Gates.Count} gates).");
            if (count > 0 && road.Gates[count - 1].Metres > metres)
                throw new ArgumentOutOfRangeException(nameof(passed), $"Gate '{road.Gates[count - 1].Name}' at {road.Gates[count - 1].Metres} m cannot lie behind {metres} m.");
            if (count < road.Gates.Count && road.Gates[count].Metres < metres)
                throw new ArgumentOutOfRangeException(nameof(passed), $"Gate '{road.Gates[count].Name}' at {road.Gates[count].Metres} m cannot lie ahead of {metres} m.");
        }
        (Road, Metres, Passed) = (road, metres, passed);
    }

    public Road Road { get; }
    public double Metres { get; }

    /// <summary>
    /// Optional explicit count of gates on the 0-side of this position. Preserve this when rerouting from a shut gate
    /// so retreating away from the gate never attempts to cross it while heading forward still checks it.
    /// </summary>
    public int? Passed { get; }

    /// <summary>Where this position stands in world space facing <paramref name="direction"/>.</summary>
    public Spot At(RoadDirection direction = RoadDirection.Forward) => Road.At(Metres, direction);

    /// <summary>How many gates lie on the 0-side when setting out from this position in <paramref name="direction"/>.</summary>
    public int PassedFor(RoadDirection direction) => Passed ?? Road.PassedAt(Metres, direction);
}

/// <summary>A named junction joining two or more real road positions (<see cref="OnRoad"/>) where travellers may switch roads.</summary>
public sealed class RoadJunction
{
    public RoadJunction(string name, IEnumerable<OnRoad> links)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(links);
        List<OnRoad> list = [];
        foreach (OnRoad link in links)
        {
            if (link.Road is null) throw new ArgumentException($"Junction '{name}' contains an uninitialized OnRoad position.", nameof(links));
            if (link.Passed is not null) throw new ArgumentException($"Junction '{name}' link on '{link.Road.Name}' must not carry a traveller Passed count.", nameof(links));
            if (list.Any(existing => existing.Road == link.Road && Math.Abs(existing.Metres - link.Metres) <= TravelMath.SameMetres))
                throw new ArgumentException($"Junction '{name}' lists '{link.Road.Name}' at {link.Metres} m more than once.", nameof(links));
            list.Add(link);
        }
        if (list.Count < 2)
            throw new ArgumentException($"Junction '{name}' must connect at least two road positions.", nameof(links));
        (Name, Links) = (name, list);
    }

    public string Name { get; }
    public IReadOnlyList<OnRoad> Links { get; }
}

/// <summary>A named landmark or destination on a <see cref="RoadNetwork"/>.</summary>
public readonly record struct RoadPlace
{
    public RoadPlace(string name, OnRoad position)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (position.Road is null) throw new ArgumentException($"Place '{name}' has an uninitialized OnRoad position.", nameof(position));
        (Name, Position) = (name, position);
    }

    public string Name { get; }
    public OnRoad Position { get; }
}

/// <summary>
/// Read-only road connection graph supplied by a game: named <see cref="Road"/>s, <see cref="RoadJunction"/>s at real
/// positions along those roads, and optional named <see cref="RoadPlace"/>s.
/// <para>Every route query (<see cref="Routes(OnRoad, OnRoad, double, IRoutePolicy, int)"/>,
/// <see cref="BestRoute(OnRoad, OnRoad, double, IRoutePolicy)"/>, <see cref="Price"/>) is purely read-only and never mutates
/// the network, clock, land, or supplies. Ordering is deterministic and independent of the order in which roads or junctions were supplied.</para>
/// </summary>
public sealed class RoadNetwork
{
    private readonly Dictionary<string, Road> roadsByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RoadJunction> junctionsByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RoadPlace> placesByName = new(StringComparer.Ordinal);
    private readonly Dictionary<Road, List<(double Metres, int JunctionIndex)>> junctionsByRoad = [];
    private readonly Road[] sortedRoads;

    public RoadNetwork(
        IEnumerable<Road> roads,
        IEnumerable<RoadJunction>? junctions = null,
        IEnumerable<RoadPlace>? places = null)
    {
        ArgumentNullException.ThrowIfNull(roads);
        List<Road> roadList = [];
        foreach (Road road in roads)
        {
            ArgumentNullException.ThrowIfNull(road);
            if (!roadsByName.TryAdd(road.Name, road))
                throw new ArgumentException($"Duplicate road name '{road.Name}' in RoadNetwork.", nameof(roads));
            roadList.Add(road);
            junctionsByRoad[road] = [];
        }
        Roads = roadList;
        sortedRoads = [.. roadList.OrderBy(one => one.Name, StringComparer.Ordinal)];

        List<RoadJunction> junctionList = [];
        if (junctions is not null)
        {
            foreach (RoadJunction junction in junctions)
            {
                ArgumentNullException.ThrowIfNull(junction);
                if (!junctionsByName.TryAdd(junction.Name, junction))
                    throw new ArgumentException($"Duplicate junction name '{junction.Name}' in RoadNetwork.", nameof(junctions));
                int index = junctionList.Count;
                foreach (OnRoad link in junction.Links)
                {
                    if (!junctionsByRoad.TryGetValue(link.Road, out List<(double Metres, int JunctionIndex)>? onRoad))
                        throw new ArgumentException($"Junction '{junction.Name}' references road '{link.Road.Name}' which is not in this RoadNetwork.", nameof(junctions));
                    if (onRoad.Any(existing => Math.Abs(existing.Metres - link.Metres) <= TravelMath.SameMetres))
                        throw new ArgumentException($"Two junctions occupy '{link.Road.Name}' at {link.Metres} m.", nameof(junctions));
                    onRoad.Add((link.Metres, index));
                }
                junctionList.Add(junction);
            }
        }
        foreach (List<(double Metres, int JunctionIndex)> list in junctionsByRoad.Values)
            list.Sort(static (a, b) => a.Metres.CompareTo(b.Metres));
        Junctions = junctionList;

        List<RoadPlace> placeList = [];
        if (places is not null)
        {
            foreach (RoadPlace place in places)
            {
                if (!junctionsByRoad.ContainsKey(place.Position.Road))
                    throw new ArgumentException($"Place '{place.Name}' references road '{place.Position.Road.Name}' which is not in this RoadNetwork.", nameof(places));
                if (!placesByName.TryAdd(place.Name, place))
                    throw new ArgumentException($"Duplicate place name '{place.Name}' in RoadNetwork.", nameof(places));
                placeList.Add(place);
            }
        }
        Places = placeList;
    }

    public IReadOnlyList<Road> Roads { get; }
    public IReadOnlyList<RoadJunction> Junctions { get; }
    public IReadOnlyList<RoadPlace> Places { get; }

    public Road RoadNamed(string name) => roadsByName.TryGetValue(name, out Road? road)
        ? road
        : throw new KeyNotFoundException($"No road named '{name}' exists in this RoadNetwork.");

    public bool TryGetRoad(string name, out Road? road) => roadsByName.TryGetValue(name, out road);

    public RoadJunction? JunctionNamed(string name) => junctionsByName.TryGetValue(name, out RoadJunction? junction) ? junction : null;

    public OnRoad PlaceNamed(string name) => placesByName.TryGetValue(name, out RoadPlace place)
        ? place.Position
        : throw new KeyNotFoundException($"No place named '{name}' exists in this RoadNetwork.");

    public bool TryGetPlace(string name, out OnRoad position)
    {
        if (placesByName.TryGetValue(name, out RoadPlace place))
        {
            position = place.Position;
            return true;
        }
        position = default;
        return false;
    }

    /// <summary>The junction sitting at <paramref name="metres"/> along <paramref name="road"/>, or null if none does.</summary>
    public RoadJunction? JunctionAt(Road road, double metres, double tolerance = TravelMath.SameMetres)
    {
        ArgumentNullException.ThrowIfNull(road);
        if (!junctionsByRoad.TryGetValue(road, out List<(double Metres, int JunctionIndex)>? onRoad)) return null;
        foreach ((double at, int index) in onRoad)
            if (Math.Abs(at - metres) <= tolerance) return Junctions[index];
        return null;
    }

    /// <summary>Every junction along <paramref name="road"/>, ordered from 0 to <see cref="Road.Length"/>.</summary>
    public IReadOnlyList<RoadJunction> JunctionsOn(Road road)
    {
        ArgumentNullException.ThrowIfNull(road);
        if (!junctionsByRoad.TryGetValue(road, out List<(double Metres, int JunctionIndex)>? onRoad)) return [];
        return [.. onRoad.Select(one => Junctions[one.JunctionIndex])];
    }

    /// <summary>
    /// Finds the nearest real position (<see cref="OnRoad"/>) on any road in this network lying in <paramref name="spot"/>'s place.
    /// Returns null if no road in the network belongs to that place.
    /// </summary>
    public OnRoad? Nearest(in Spot spot)
    {
        Road? bestRoad = null;
        double bestMetres = 0;
        double bestDistSq = double.PositiveInfinity;

        foreach (Road road in sortedRoads)
        {
            if (!string.Equals(road.Place, spot.Place, StringComparison.Ordinal)) continue;
            IReadOnlyList<Vector3> pts = road.Points;
            double acc = 0;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                double dx = (double)b.X - a.X, dz = (double)b.Z - a.Z;
                double lenSq = dx * dx + dz * dz;
                double len = Math.Sqrt(lenSq);
                double t = lenSq > 0 ? Math.Clamp((((double)spot.Feet.X - a.X) * dx + ((double)spot.Feet.Z - a.Z) * dz) / lenSq, 0, 1) : 0;
                double px = a.X + dx * t, pz = a.Z + dz * t;
                double ex = (double)spot.Feet.X - px, ez = (double)spot.Feet.Z - pz;
                double dSq = ex * ex + ez * ez;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestRoad = road;
                    bestMetres = Math.Clamp(acc + len * t, 0, road.Length);
                }
                acc += len;
            }
        }
        return bestRoad is null ? null : new OnRoad(bestRoad, bestMetres);
    }

    /// <summary>Finds up to <paramref name="maxRoutes"/> distinct permitted simple routes from <paramref name="from"/> to named <paramref name="destinationPlace"/>.</summary>
    public RouteChoices Routes(OnRoad from, string destinationPlace, double startTime, IRoutePolicy policy, int maxRoutes = 4) =>
        Routes(from, PlaceNamed(destinationPlace), startTime, policy, maxRoutes);

    /// <summary>Finds the single best permitted route from <paramref name="from"/> to <paramref name="to"/>, or null when none exists.</summary>
    public RoutePreview? BestRoute(OnRoad from, OnRoad to, double startTime, IRoutePolicy policy) =>
        Routes(from, to, startTime, policy, maxRoutes: 1).Best;

    /// <summary>Finds the single best permitted route from <paramref name="from"/> to named <paramref name="destinationPlace"/>, or null when none exists.</summary>
    public RoutePreview? BestRoute(OnRoad from, string destinationPlace, double startTime, IRoutePolicy policy) =>
        Routes(from, PlaceNamed(destinationPlace), startTime, policy, maxRoutes: 1).Best;

    /// <summary>
    /// Prices an explicit sequence of legs from <paramref name="startTime"/> using the exact same piecewise arithmetic
    /// as <see cref="RoadTravel"/>. Throws if any leg or gate is refused by <paramref name="policy"/>; use
    /// <see cref="TryPrice"/> to receive refusals without throwing.
    /// </summary>
    public RoutePreview Price(IReadOnlyList<RouteLeg> legs, double startTime, IRoutePolicy policy, int? startPassed = null)
    {
        if (TryPrice(legs, startTime, policy, out RoutePreview? preview, out RouteRefusal? refusal, startPassed))
            return preview!;
        throw new InvalidOperationException($"Route refused at {refusal!.Where}: {refusal.Why}");
    }

    /// <summary>Prices an explicit sequence of legs using the exact same arithmetic as <see cref="RoadTravel"/>.</summary>
    public bool TryPrice(
        IReadOnlyList<RouteLeg> legs,
        double startTime,
        IRoutePolicy policy,
        out RoutePreview? preview,
        out RouteRefusal? refusal,
        int? startPassed = null)
    {
        ArgumentNullException.ThrowIfNull(legs);
        ArgumentNullException.ThrowIfNull(policy);
        if (!double.IsFinite(startTime))
            throw new ArgumentOutOfRangeException(nameof(startTime), $"Start time must be finite, not {startTime}.");

        List<RouteLegPreview> legPreviews = [];
        List<TravelCost> totalCosts = [];
        double now = startTime;
        double distance = 0;

        for (int i = 0; i < legs.Count; i++)
        {
            RouteLeg leg = legs[i];
            if (!policy.MayUse(leg, out string? whyNot))
            {
                preview = null;
                refusal = new RouteRefusal(leg.Road.Name, string.IsNullOrWhiteSpace(whyNot) ? $"{leg.Road.Name} is not permitted." : whyNot);
                return false;
            }
            int passed = i == 0 && startPassed is int p ? p : leg.Road.PassedAt(leg.FromMetres, leg.Direction);
            if (!TravelMath.SimulateLeg(leg, now, passed, policy, out RouteLegPreview? legPreview, out refusal, out _))
            {
                preview = null;
                return false;
            }
            legPreviews.Add(legPreview!);
            now = legPreview!.EndTime;
            distance += legPreview.Distance;
            TravelMath.AddCosts(totalCosts, legPreview.Costs);
        }

        double score = CheckScore(policy.Score(now - startTime, distance, totalCosts));
        preview = new RoutePreview(legPreviews, startTime, now, distance, totalCosts, score);
        refusal = null;
        return true;
    }

    /// <summary>
    /// Searches the network for up to <paramref name="maxRoutes"/> distinct permitted simple routes from <paramref name="from"/>
    /// to <paramref name="to"/>, ranked by <see cref="IRoutePolicy.Score"/> (then arrival time, distance, and canonical road order).
    /// Completely read-only: leaves the network, clock, land, and supplies untouched.
    /// </summary>
    public RouteChoices Routes(OnRoad from, OnRoad to, double startTime, IRoutePolicy policy, int maxRoutes = 4)
    {
        if (from.Road is null) throw new ArgumentException("Start position has no road.", nameof(from));
        if (to.Road is null) throw new ArgumentException("Destination position has no road.", nameof(to));
        ArgumentNullException.ThrowIfNull(policy);
        if (!double.IsFinite(startTime))
            throw new ArgumentOutOfRangeException(nameof(startTime), $"Start time must be finite, not {startTime}.");
        if (maxRoutes < 1)
            throw new ArgumentOutOfRangeException(nameof(maxRoutes), $"maxRoutes must be at least 1, not {maxRoutes}.");
        if (!junctionsByRoad.ContainsKey(from.Road))
            throw new ArgumentException($"Start road '{from.Road.Name}' is not in this RoadNetwork.", nameof(from));
        if (!junctionsByRoad.ContainsKey(to.Road))
            throw new ArgumentException($"Destination road '{to.Road.Name}' is not in this RoadNetwork.", nameof(to));

        // Build a query-local graph over junctions plus the start/goal points without mutating the network.
        int startNode = FindJunctionIndex(from.Road, from.Metres);
        int goalNode = FindJunctionIndex(to.Road, to.Metres);
        int nodeCount = Junctions.Count;
        bool samePoint = from.Road == to.Road && Math.Abs(from.Metres - to.Metres) <= TravelMath.SameMetres;

        if (startNode < 0) startNode = nodeCount++;
        if (goalNode < 0) goalNode = samePoint ? startNode : nodeCount++;

        if (startNode == goalNode)
        {
            double zeroScore = CheckScore(policy.Score(0, 0, []));
            return new RouteChoices([new RoutePreview([], startTime, startTime, 0, [], zeroScore)], []);
        }

        List<GraphEdge>[] adjacency = new List<GraphEdge>[nodeCount];
        for (int i = 0; i < nodeCount; i++) adjacency[i] = [];
        int nextEdgeId = 0;

        foreach (Road road in sortedRoads)
        {
            List<(double Metres, int NodeId, string? JunctionName)> stops = [];
            foreach ((double m, int jIdx) in junctionsByRoad[road])
                stops.Add((m, jIdx, Junctions[jIdx].Name));

            if (road == from.Road && !stops.Any(s => Math.Abs(s.Metres - from.Metres) <= TravelMath.SameMetres))
                stops.Add((from.Metres, startNode, null));
            if (road == to.Road && !stops.Any(s => Math.Abs(s.Metres - to.Metres) <= TravelMath.SameMetres))
                stops.Add((to.Metres, goalNode, null));

            if (stops.Count < 2) continue;
            stops.Sort(static (a, b) => a.Metres.CompareTo(b.Metres));

            for (int i = 0; i + 1 < stops.Count; i++)
            {
                var a = stops[i];
                var b = stops[i + 1];
                if (b.Metres - a.Metres <= TravelMath.SameMetres) continue;

                RouteLeg forward = new(road, a.Metres, b.Metres, RoadDirection.Forward, b.JunctionName);
                adjacency[a.NodeId].Add(new GraphEdge(nextEdgeId++, a.NodeId, b.NodeId, forward));

                RouteLeg backward = new(road, b.Metres, a.Metres, RoadDirection.Backward, a.JunctionName);
                adjacency[b.NodeId].Add(new GraphEdge(nextEdgeId++, b.NodeId, a.NodeId, backward));
            }
        }

        for (int i = 0; i < nodeCount; i++)
            adjacency[i].Sort(static (a, b) => CompareEdgeCanonical(a.Leg, b.Leg));

        List<RouteRefusal> refusals = [];
        HashSet<(string Where, string Why)> seenRefusals = [];
        void RecordRefusal(RouteRefusal refusal)
        {
            if (seenRefusals.Add((refusal.Where, refusal.Why))) refusals.Add(refusal);
        }

        // Yen's k-shortest loopless multigraph paths using exact time-dependent leg simulation.
        FoundPath? first = FindShortest(
            adjacency, nodeCount, startNode, goalNode, startTime, startTime, 0, [], from,
            blockedNodes: null, blockedEdges: null, policy, RecordRefusal);

        refusals.Sort(static (a, b) =>
        {
            int cmp = string.CompareOrdinal(a.Where, b.Where);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.Why, b.Why);
        });

        if (first is null)
        {
            string why = refusals.Count > 0
                ? $"No permitted route: {string.Join("; ", refusals.Select(r => $"{r.Where} ({r.Why})"))}"
                : "No road connection reaches the destination.";
            return new RouteChoices([], refusals, why);
        }

        List<FoundPath> accepted = [first];
        List<FoundPath> explored = [first];
        List<FoundPath> candidates = [];
        HashSet<string> candidateKeys = [first.Key];
        int maxExplore = Math.Max(maxRoutes * 4, 16);

        while (accepted.Count < maxRoutes && explored.Count < maxExplore)
        {
            FoundPath prev = explored[^1];
            int legCount = prev.Edges.Length;

            for (int spurIndex = 0; spurIndex < legCount; spurIndex++)
            {
                int spurNode = prev.Nodes[spurIndex];
                HashSet<int> blockedNodes = [];
                for (int i = 0; i < spurIndex; i++) blockedNodes.Add(prev.Nodes[i]);

                HashSet<int> blockedEdges = [];
                foreach (FoundPath prior in explored)
                {
                    if (prior.Edges.Length > spurIndex && SharesPrefix(prior.Edges, prev.Edges, spurIndex))
                        blockedEdges.Add(prior.Edges[spurIndex].Id);
                }

                double rootEndTime = spurIndex == 0 ? startTime : prev.Legs[spurIndex - 1].EndTime;
                double rootDistance = 0;
                List<TravelCost> rootCosts = [];
                for (int i = 0; i < spurIndex; i++)
                {
                    rootDistance += prev.Legs[i].Distance;
                    TravelMath.AddCosts(rootCosts, prev.Legs[i].Costs);
                }

                FoundPath? spur = FindShortest(
                    adjacency, nodeCount, spurNode, goalNode, startTime, rootEndTime, rootDistance, rootCosts, from,
                    blockedNodes, blockedEdges, policy, RecordRefusal);
                if (spur is null) continue;

                int totalLegs = spurIndex + spur.Edges.Length;
                GraphEdge[] edges = new GraphEdge[totalLegs];
                RouteLegPreview[] legs = new RouteLegPreview[totalLegs];
                int[] nodes = new int[totalLegs + 1];

                for (int i = 0; i < spurIndex; i++)
                {
                    edges[i] = prev.Edges[i];
                    legs[i] = prev.Legs[i];
                    nodes[i] = prev.Nodes[i];
                }
                for (int i = 0; i < spur.Edges.Length; i++)
                {
                    edges[spurIndex + i] = spur.Edges[i];
                    legs[spurIndex + i] = spur.Legs[i];
                    nodes[spurIndex + i] = spur.Nodes[i];
                }
                nodes[totalLegs] = spur.Nodes[^1];

                List<TravelCost> totalCosts = [.. rootCosts];
                double totalDist = rootDistance;
                for (int i = 0; i < spur.Legs.Length; i++)
                {
                    totalDist += spur.Legs[i].Distance;
                    TravelMath.AddCosts(totalCosts, spur.Legs[i].Costs);
                }
                double arrival = legs[^1].EndTime;
                double totalScore = CheckScore(policy.Score(arrival - startTime, totalDist, totalCosts));
                FoundPath combined = new(nodes, edges, legs, startTime, arrival, totalDist, totalCosts, totalScore);

                if (candidateKeys.Add(combined.Key)) candidates.Add(combined);
            }

            if (candidates.Count == 0) break;
            candidates.Sort(ComparePaths);
            FoundPath best = candidates[0];
            candidates.RemoveAt(0);
            explored.Add(best);

            // Drop routes that only leave a road and rejoin the same road via a strictly worse detour when the direct stretch is open and gate-free.
            if (!IsDominatedSameRoadBypass(best, policy))
                accepted.Add(best);
        }

        refusals.Sort(static (a, b) =>
        {
            int cmp = string.CompareOrdinal(a.Where, b.Where);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.Why, b.Why);
        });

        List<RoutePreview> options = [.. accepted.Select(one => one.ToPreview())];
        return new RouteChoices(options, refusals);
    }

    private int FindJunctionIndex(Road road, double metres)
    {
        foreach ((double m, int jIdx) in junctionsByRoad[road])
            if (Math.Abs(m - metres) <= TravelMath.SameMetres) return jIdx;
        return -1;
    }

    /// <summary>
    /// Detects detours that leave a road and later return to the same road even though the direct uninterrupted stretch
    /// between those two positions on that road is open, passes no gate, and is no worse on time, distance, or any cost.
    /// </summary>
    private static bool IsDominatedSameRoadBypass(FoundPath path, IRoutePolicy policy)
    {
        RouteLegPreview[] legs = path.Legs;
        for (int i = 0; i < legs.Length; i++)
        {
            Road leftRoad = legs[i].Leg.Road;
            double leftAt = legs[i].Leg.ToMetres;
            double leftTime = legs[i].EndTime;

            for (int j = i + 2; j < legs.Length; j++)
            {
                if (legs[j].Leg.Road != leftRoad) continue;
                // Only consider a true off-road detour between i and j.
                bool leftTheRoad = false;
                for (int m = i + 1; m < j; m++)
                {
                    if (legs[m].Leg.Road != leftRoad)
                    {
                        leftTheRoad = true;
                        break;
                    }
                }
                if (!leftTheRoad) continue;

                double rejoinAt = legs[j].Leg.FromMetres;
                if (Math.Abs(rejoinAt - leftAt) <= TravelMath.SameMetres) continue;

                RoadDirection dir = rejoinAt >= leftAt ? RoadDirection.Forward : RoadDirection.Backward;
                RouteLeg direct = new(leftRoad, leftAt, rejoinAt, dir);
                if (!policy.MayUse(direct, out _)) continue;
                if (!TravelMath.SimulateLeg(direct, leftTime, leftRoad.PassedAt(leftAt, dir), policy, out RouteLegPreview? directPreview, out _, out int directGates))
                    continue;
                if (directGates > 0) continue;

                double bypassEnd = legs[j - 1].EndTime;
                double bypassDist = 0;
                List<TravelCost> bypassCosts = [];
                for (int m = i + 1; m < j; m++)
                {
                    bypassDist += legs[m].Distance;
                    TravelMath.AddCosts(bypassCosts, legs[m].Costs);
                }

                if (directPreview!.EndTime <= bypassEnd && directPreview.Distance <= bypassDist && CostsNoWorse(directPreview.Costs, bypassCosts))
                    return true;
            }
        }
        return false;
    }

    private static bool CostsNoWorse(IReadOnlyList<TravelCost> direct, IReadOnlyList<TravelCost> bypass)
    {
        for (int i = 0; i < direct.Count; i++)
            if (direct[i].Amount > TravelMath.CostOf(bypass, direct[i].Kind)) return false;
        return true;
    }

    private static bool SharesPrefix(GraphEdge[] a, GraphEdge[] b, int length)
    {
        for (int i = 0; i < length; i++)
            if (a[i].Id != b[i].Id) return false;
        return true;
    }

    private static FoundPath? FindShortest(
        List<GraphEdge>[] adjacency,
        int nodeCount,
        int originNode,
        int goalNode,
        double tripStartTime,
        double originTime,
        double originDistance,
        List<TravelCost> originCosts,
        OnRoad tripFrom,
        HashSet<int>? blockedNodes,
        HashSet<int>? blockedEdges,
        IRoutePolicy policy,
        Action<RouteRefusal> recordRefusal)
    {
        // Precompute which nodes can reach goalNode via permitted edges without touching blockedNodes/blockedEdges.
        // Also exclude originNode from the backward traversal so dead-end components behind originNode are never entered.
        bool[] canReachGoal = ComputeReachableToGoal(adjacency, nodeCount, originNode, goalNode, blockedNodes, blockedEdges, policy, recordRefusal);
        if (!canReachGoal[originNode]) return null;

        // Phase 1: fast single-label Dijkstra (visits every node at most once) — exact whenever no time-dependent gate refusal occurs.
        HashSet<int> gateRefusalNodes = [];
        FoundPath? phase1 = FindShortestSingleLabel(
            adjacency, nodeCount, originNode, goalNode, tripStartTime, originTime, originDistance, originCosts, tripFrom,
            blockedNodes, blockedEdges, canReachGoal, policy, recordRefusal, gateRefusalNodes);

        if (gateRefusalNodes.Count == 0) return phase1;

        // Phase 2: at least one gate refused an earlier arrival; run a time-bucketed simple-path search bounded by phase1's best score
        // and restricted to nodes that can still reach goalNode without revisiting the current prefix.
        FoundPath? phase2 = FindShortestTimedGates(
            adjacency, nodeCount, originNode, goalNode, tripStartTime, originTime, originDistance, originCosts, tripFrom,
            blockedNodes, blockedEdges, canReachGoal, phase1?.Score ?? double.PositiveInfinity, policy, recordRefusal);

        if (phase2 is null) return phase1;
        if (phase1 is null) return phase2;
        return ComparePaths(phase2, phase1) < 0 ? phase2 : phase1;
    }

    private static bool[] ComputeReachableToGoal(
        List<GraphEdge>[] adjacency,
        int nodeCount,
        int originNode,
        int goalNode,
        HashSet<int>? blockedNodes,
        HashSet<int>? blockedEdges,
        IRoutePolicy policy,
        Action<RouteRefusal> recordRefusal)
    {
        List<int>[] reverse = new List<int>[nodeCount];
        for (int i = 0; i < nodeCount; i++) reverse[i] = [];

        for (int u = 0; u < nodeCount; u++)
        {
            if (blockedNodes is not null && blockedNodes.Contains(u)) continue;
            foreach (GraphEdge edge in adjacency[u])
            {
                if (blockedNodes is not null && blockedNodes.Contains(edge.To)) continue;
                if (blockedEdges is not null && blockedEdges.Contains(edge.Id)) continue;
                if (!policy.MayUse(edge.Leg, out string? whyNot))
                {
                    recordRefusal(new RouteRefusal(edge.Leg.Road.Name, string.IsNullOrWhiteSpace(whyNot) ? $"{edge.Leg.Road.Name} is not permitted." : whyNot));
                    continue;
                }
                reverse[edge.To].Add(u);
            }
        }

        bool[] reachable = new bool[nodeCount];
        if (blockedNodes is not null && blockedNodes.Contains(goalNode)) return reachable;

        Queue<int> bfs = new();
        reachable[goalNode] = true;
        bfs.Enqueue(goalNode);
        while (bfs.Count > 0)
        {
            int cur = bfs.Dequeue();
            foreach (int prev in reverse[cur])
            {
                if (reachable[prev]) continue;
                reachable[prev] = true;
                // Do not walk backward THROUGH originNode: simple paths cannot revisit originNode to reach goalNode.
                if (prev != originNode) bfs.Enqueue(prev);
            }
        }
        return reachable;
    }

    private static FoundPath? FindShortestSingleLabel(
        List<GraphEdge>[] adjacency,
        int nodeCount,
        int originNode,
        int goalNode,
        double tripStartTime,
        double originTime,
        double originDistance,
        List<TravelCost> originCosts,
        OnRoad tripFrom,
        HashSet<int>? blockedNodes,
        HashSet<int>? blockedEdges,
        bool[] canReachGoal,
        IRoutePolicy policy,
        Action<RouteRefusal> recordRefusal,
        HashSet<int> gateRefusalNodes)
    {
        NodeState?[] best = new NodeState?[nodeCount];
        bool[] settled = new bool[nodeCount];
        double initialScore = CheckScore(policy.Score(originTime - tripStartTime, originDistance, originCosts));
        NodeState startState = new(originNode, originTime, originDistance, [.. originCosts], initialScore, "", Parent: null, Edge: default, Leg: null);
        best[originNode] = startState;

        PriorityQueue<NodeState, SearchRank> queue = new();
        queue.Enqueue(startState, startState.Rank);

        while (queue.TryDequeue(out NodeState? current, out _))
        {
            if (settled[current.Node]) continue;
            if (!ReferenceEquals(best[current.Node], current)) continue;
            settled[current.Node] = true;

            if (current.Node == goalNode) return Reconstruct(current, tripStartTime);

            foreach (GraphEdge edge in adjacency[current.Node])
            {
                if (!canReachGoal[edge.To] || settled[edge.To]) continue;
                if (blockedNodes is not null && blockedNodes.Contains(edge.To)) continue;
                if (blockedEdges is not null && blockedEdges.Contains(edge.Id)) continue;

                if (!policy.MayUse(edge.Leg, out string? whyNot))
                {
                    recordRefusal(new RouteRefusal(edge.Leg.Road.Name, string.IsNullOrWhiteSpace(whyNot) ? $"{edge.Leg.Road.Name} is not permitted." : whyNot));
                    continue;
                }

                int startPassed = current.Parent is null && originDistance == 0 && tripFrom.Passed is int p
                    && edge.Leg.Road == tripFrom.Road && Math.Abs(edge.Leg.FromMetres - tripFrom.Metres) <= TravelMath.SameMetres
                    ? p
                    : edge.Leg.Road.PassedAt(edge.Leg.FromMetres, edge.Leg.Direction);

                if (!TravelMath.SimulateLeg(edge.Leg, current.Time, startPassed, policy, out RouteLegPreview? legPreview, out RouteRefusal? gateRefusal, out _))
                {
                    gateRefusalNodes.Add(current.Node);
                    if (gateRefusal is not null) recordRefusal(gateRefusal);
                    continue;
                }

                double nextTime = legPreview!.EndTime;
                double nextDistance = current.Distance + legPreview.Distance;
                List<TravelCost> nextCosts = [.. current.Costs];
                TravelMath.AddCosts(nextCosts, legPreview.Costs);
                double nextScore = CheckScore(policy.Score(nextTime - tripStartTime, nextDistance, nextCosts));
                string nextKey = string.Create(CultureInfo.InvariantCulture,
                    $"{current.TieKey}|{edge.Leg.Road.Name}:{edge.Leg.FromMetres:R}->{edge.Leg.ToMetres:R}");

                NodeState candidate = new(edge.To, nextTime, nextDistance, nextCosts, nextScore, nextKey, current, edge, legPreview);
                if (best[edge.To] is not { } prior || candidate.Rank.CompareTo(prior.Rank) < 0)
                {
                    best[edge.To] = candidate;
                    queue.Enqueue(candidate, candidate.Rank);
                }
            }
        }

        return null;
    }

    private static FoundPath? FindShortestTimedGates(
        List<GraphEdge>[] adjacency,
        int nodeCount,
        int originNode,
        int goalNode,
        double tripStartTime,
        double originTime,
        double originDistance,
        List<TravelCost> originCosts,
        OnRoad tripFrom,
        HashSet<int>? blockedNodes,
        HashSet<int>? blockedEdges,
        bool[] canReachGoal,
        double maxScore,
        IRoutePolicy policy,
        Action<RouteRefusal> recordRefusal)
    {
        const int maxExpanded = 10_000;
        Dictionary<long, SearchRank>[] bestByTime = new Dictionary<long, SearchRank>[nodeCount];
        HashSet<long>[] settledByTime = new HashSet<long>[nodeCount];
        for (int i = 0; i < nodeCount; i++)
        {
            bestByTime[i] = [];
            settledByTime[i] = [];
        }

        double initialScore = CheckScore(policy.Score(originTime - tripStartTime, originDistance, originCosts));
        if (initialScore > maxScore) return null;
        NodeState startState = new(originNode, originTime, originDistance, [.. originCosts], initialScore, "", Parent: null, Edge: default, Leg: null);
        bestByTime[originNode][TimeBucket(originTime)] = startState.Rank;

        PriorityQueue<NodeState, SearchRank> queue = new();
        queue.Enqueue(startState, startState.Rank);

        int expanded = 0;
        while (queue.TryDequeue(out NodeState? current, out _))
        {
            if (current.Score > maxScore) break;
            long bucket = TimeBucket(current.Time);
            if (!settledByTime[current.Node].Add(bucket)) continue;
            if (++expanded > maxExpanded) break;

            if (current.Node == goalNode) return Reconstruct(current, tripStartTime);

            foreach (GraphEdge edge in adjacency[current.Node])
            {
                if (!canReachGoal[edge.To]) continue;
                if (blockedNodes is not null && blockedNodes.Contains(edge.To)) continue;
                if (blockedEdges is not null && blockedEdges.Contains(edge.Id)) continue;
                if (PathContains(current, edge.To)) continue;

                if (!policy.MayUse(edge.Leg, out string? whyNot))
                {
                    recordRefusal(new RouteRefusal(edge.Leg.Road.Name, string.IsNullOrWhiteSpace(whyNot) ? $"{edge.Leg.Road.Name} is not permitted." : whyNot));
                    continue;
                }

                int startPassed = current.Parent is null && originDistance == 0 && tripFrom.Passed is int p
                    && edge.Leg.Road == tripFrom.Road && Math.Abs(edge.Leg.FromMetres - tripFrom.Metres) <= TravelMath.SameMetres
                    ? p
                    : edge.Leg.Road.PassedAt(edge.Leg.FromMetres, edge.Leg.Direction);

                if (!TravelMath.SimulateLeg(edge.Leg, current.Time, startPassed, policy, out RouteLegPreview? legPreview, out RouteRefusal? gateRefusal, out _))
                {
                    if (gateRefusal is not null) recordRefusal(gateRefusal);
                    continue;
                }

                double nextTime = legPreview!.EndTime;
                long nextBucket = TimeBucket(nextTime);
                if (settledByTime[edge.To].Contains(nextBucket)) continue;

                double nextDistance = current.Distance + legPreview.Distance;
                List<TravelCost> nextCosts = [.. current.Costs];
                TravelMath.AddCosts(nextCosts, legPreview.Costs);
                double nextScore = CheckScore(policy.Score(nextTime - tripStartTime, nextDistance, nextCosts));
                if (nextScore > maxScore) continue;
                string nextKey = string.Create(CultureInfo.InvariantCulture,
                    $"{current.TieKey}|{edge.Leg.Road.Name}:{edge.Leg.FromMetres:R}->{edge.Leg.ToMetres:R}");

                NodeState candidate = new(edge.To, nextTime, nextDistance, nextCosts, nextScore, nextKey, current, edge, legPreview);
                if (!bestByTime[edge.To].TryGetValue(nextBucket, out SearchRank prior) || candidate.Rank.CompareTo(prior) < 0)
                {
                    bestByTime[edge.To][nextBucket] = candidate.Rank;
                    queue.Enqueue(candidate, candidate.Rank);
                }
            }
        }

        return null;
    }

    private static long TimeBucket(double time) => (long)Math.Round(time * 1_000_000.0);

    private static bool PathContains(NodeState? state, int node)
    {
        for (NodeState? cur = state; cur is not null; cur = cur.Parent)
            if (cur.Node == node) return true;
        return false;
    }

    private static FoundPath Reconstruct(NodeState goal, double tripStartTime)
    {
        List<NodeState> chain = [];
        for (NodeState? cur = goal; cur is not null; cur = cur.Parent) chain.Add(cur);
        chain.Reverse();

        int legCount = chain.Count - 1;
        int[] nodes = new int[chain.Count];
        GraphEdge[] edges = new GraphEdge[legCount];
        RouteLegPreview[] legs = new RouteLegPreview[legCount];

        nodes[0] = chain[0].Node;
        for (int i = 0; i < legCount; i++)
        {
            nodes[i + 1] = chain[i + 1].Node;
            edges[i] = chain[i + 1].Edge;
            legs[i] = chain[i + 1].Leg!;
        }

        return new FoundPath(nodes, edges, legs, tripStartTime, goal.Time, goal.Distance, goal.Costs, goal.Score);
    }

    private static double CheckScore(double score)
    {
        if (!double.IsFinite(score))
            throw new InvalidOperationException($"IRoutePolicy.Score must return a finite number, not {score}.");
        return score;
    }

    private static int CompareEdgeCanonical(RouteLeg a, RouteLeg b)
    {
        int cmp = string.CompareOrdinal(a.Road.Name, b.Road.Name);
        if (cmp != 0) return cmp;
        cmp = a.FromMetres.CompareTo(b.FromMetres);
        if (cmp != 0) return cmp;
        return a.ToMetres.CompareTo(b.ToMetres);
    }

    private static int ComparePaths(FoundPath a, FoundPath b)
    {
        int cmp = a.Score.CompareTo(b.Score);
        if (cmp != 0) return cmp;
        cmp = a.Arrival.CompareTo(b.Arrival);
        if (cmp != 0) return cmp;
        cmp = a.Distance.CompareTo(b.Distance);
        if (cmp != 0) return cmp;
        return string.CompareOrdinal(a.CanonicalKey, b.CanonicalKey);
    }

    private readonly record struct GraphEdge(int Id, int From, int To, RouteLeg Leg);

    private readonly record struct SearchRank(double Score, double Time, double Distance, string TieKey) : IComparable<SearchRank>
    {
        public int CompareTo(SearchRank other)
        {
            int cmp = Score.CompareTo(other.Score);
            if (cmp != 0) return cmp;
            cmp = Time.CompareTo(other.Time);
            if (cmp != 0) return cmp;
            cmp = Distance.CompareTo(other.Distance);
            if (cmp != 0) return cmp;
            return string.CompareOrdinal(TieKey, other.TieKey);
        }
    }

    private sealed record NodeState(
        int Node,
        double Time,
        double Distance,
        List<TravelCost> Costs,
        double Score,
        string TieKey,
        NodeState? Parent,
        GraphEdge Edge,
        RouteLegPreview? Leg)
    {
        public SearchRank Rank => new(Score, Time, Distance, TieKey);
    }

    private sealed class FoundPath(
        int[] nodes,
        GraphEdge[] edges,
        RouteLegPreview[] legs,
        double startTime,
        double arrival,
        double distance,
        List<TravelCost> costs,
        double score)
    {
        public int[] Nodes { get; } = nodes;
        public GraphEdge[] Edges { get; } = edges;
        public RouteLegPreview[] Legs { get; } = legs;
        public double StartTime { get; } = startTime;
        public double Arrival { get; } = arrival;
        public double Distance { get; } = distance;
        public List<TravelCost> Costs { get; } = costs;
        public double Score { get; } = score;
        public string Key { get; } = string.Join(";", edges.Select(e => e.Id.ToString(CultureInfo.InvariantCulture)));
        public string CanonicalKey { get; } = string.Join("|", legs.Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.Leg.Road.Name}:{l.Leg.FromMetres:R}->{l.Leg.ToMetres:R}")));

        public RoutePreview ToPreview() => new(Legs, StartTime, Arrival, Distance, [.. Costs], Score);
    }
}
