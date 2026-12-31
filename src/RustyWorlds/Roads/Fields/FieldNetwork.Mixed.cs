using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Roads;

public sealed partial class FieldNetwork
{
    /// <summary>
    /// Looks for ways over roads and fields together with as few searches over the ground as it can. Every field leg there could be starts with a guess that no real
    /// one can beat: the straight line at the best pace the rules give. A small search over roads and guesses picks a way, only the field legs on it are searched
    /// for, and what they really take stands in for the guess from then on. That goes on until no way that is left could be much better than the best real one.
    /// <see cref="RoadNetwork"/> then prices what was found, as exactly as ever.
    /// </summary>
    private sealed class MixedSearch
    {
        /// <summary>How much better than the best real way a guess has to be to be worth a search, for the best way of all and for the best by road.</summary>
        private const double WorthIt = 1.03, WorthItByRoad = 1.1;

        /// <summary>How many field legs are searched for at most: for the best way, for the best by road after that, and for either while there is none at all.</summary>
        private const int MostLegs = 24, MostLegsByRoad = 8, MostLegsWithoutWay = 96;

        /// <summary>
        /// How much of what a leg took a better one might take. The Engine looks for the way that is cheapest by the weights of the ground, on a grid, and by the pace
        /// of the rules there can be a slightly quicker one.
        /// </summary>
        private const double Surely = 0.92;

        private const int Start = 0, Goal = 1;

        /// <summary>A place along the ways: the start, the goal, a spot where one can step on or off a road, or a junction.</summary>
        private readonly record struct Node(OnRoad? On, GroundPoint? Ground, int Component);

        /// <summary>What a field leg or a stretch of road takes: infinitely much where one can't go.</summary>
        private readonly record struct Price(double Score, double Time)
        {
            internal static Price None => new(double.PositiveInfinity, double.PositiveInfinity);
        }

        /// <summary>A time in which the best a metre over fields can cost stays the same, up to the next spell.</summary>
        private readonly record struct Spell(double From, Price PerMetre);

        /// <summary>A field leg that was searched for.</summary>
        private readonly record struct Found(string Tag, Road Road, int From, int To);

        private readonly FieldNetwork network;
        private readonly CoarseEngineGrid grid;
        private readonly Ends ends;
        private readonly double startTime;
        private readonly IFieldRoutePolicy policy;
        private readonly int maxRoutes;
        private readonly FieldPolicyAdapter rules;
        private readonly Unpaid strict, hopeful;
        private readonly List<RoadJoinCandidate> joins;
        private readonly List<Node> nodes = [];
        private readonly int[] before, after, junction;
        private readonly HashSet<int> stops = [];
        // The roads that meet at a junction each have a join there. Field legs go to and from one of them only, which stands here for all.
        private readonly int[] same;
        private readonly List<List<int>> junctions = [];
        private readonly Price[] ahead, back;
        // When the prices above hold: at any time where this is no number, only at that moment otherwise, and never again when a gate has turned out to be shut.
        private readonly double[] aheadAt, backAt;
        private readonly double[] score, time;
        // The least that a leg from the start to a join, and from a join to the goal, can take, from what was searched for beside it.
        private readonly Price[] atLeastTo, atLeastFrom;
        private readonly Queue<(int Join, Price Walk)> beside = new();
        private readonly HashSet<int> seen = [];
        private readonly int[] camefrom;
        // The way last found, last step first, and when one sets out from each node on it.
        private readonly List<(int From, int To)> steps = [];
        private readonly double[] setOut;
        private readonly bool[] settled;
        private readonly PriorityQueue<int, (double Score, int Node)> queue = new();
        private readonly Dictionary<(int From, int To), Price> searched = [];
        private readonly HashSet<string> names = new(StringComparer.Ordinal);
        private readonly List<Found> found = [];
        private readonly List<RouteRefusal> refusals = [];
        private readonly HashSet<string> shut = new(StringComparer.Ordinal);
        private readonly List<Spell> spells;
        private int[]? components;
        private HashSet<int> startComponents = [], goalComponents = [];
        private readonly List<int> anchors = [];
        private readonly bool[] isAnchor;
        private bool stoppedEarly;

        internal MixedSearch(FieldNetwork network, CoarseEngineGrid grid, Ends ends, double startTime, IFieldRoutePolicy policy, int maxRoutes)
        {
            (this.network, this.grid, this.ends, this.startTime, this.policy, this.maxRoutes) = (network, grid, ends, startTime, policy, maxRoutes);
            rules = new FieldPolicyAdapter(network.ground, policy);
            joins = network.CollectReachableRoadJoins(grid, ends.FromGround, ends.ToGround, policy);
            nodes.Add(new Node(ends.FromRoad, ends.FromGround, -1));
            nodes.Add(new Node(ends.ToRoad, ends.ToGround, -1));
            foreach (RoadJoinCandidate join in joins) nodes.Add(new Node(join.Position, join.Ground, join.Component));
            foreach (RoadJunction meeting in network.roads!.Junctions)
            {
                List<int> links = [];
                foreach (OnRoad link in meeting.Links)
                {
                    links.Add(nodes.Count);
                    nodes.Add(new Node(link, null, -1));
                }
                junctions.Add(links);
            }
            (before, after, junction) = (new int[nodes.Count], new int[nodes.Count], new int[nodes.Count]);
            (ahead, back, setOut, isAnchor) = (new Price[nodes.Count], new Price[nodes.Count], new double[nodes.Count], new bool[nodes.Count]);
            (score, time, camefrom, settled) = (new double[2 * nodes.Count], new double[2 * nodes.Count], new int[2 * nodes.Count], new bool[2 * nodes.Count]);
            same = [.. Enumerable.Range(0, nodes.Count)];
            (atLeastTo, atLeastFrom) = (new Price[nodes.Count], new Price[nodes.Count]);
            (aheadAt, backAt) = (new double[nodes.Count], new double[nodes.Count]);
            Array.Fill(aheadAt, double.NegativeInfinity);
            Array.Fill(backAt, double.NegativeInfinity);
            Array.Fill(before, -1);
            Array.Fill(after, -1);
            Array.Fill(junction, -1);
            for (int i = 0; i < junctions.Count; i++) foreach (int link in junctions[i]) junction[link] = i;
            foreach (IGrouping<Road, int> along in Enumerable.Range(0, nodes.Count).Where(i => nodes[i].On is not null).GroupBy(i => nodes[i].On!.Value.Road))
            {
                int last = -1;
                foreach (int node in along.OrderBy(i => nodes[i].On!.Value.Metres))
                {
                    before[node] = last;
                    if (last >= 0) after[last] = node;
                    last = node;
                }
            }
            foreach (List<int> links in junctions)
            {
                int first = -1;
                foreach (int link in links)
                {
                    foreach (int[] next in (int[][])[before, after])
                        for (int other = next[link]; other >= 0 && SameSpot(link, other); other = next[other])
                            if (other > Goal && nodes[other].Ground is not null) same[other] = first < 0 ? first = other : first;
                }
            }
            double trip = ends is { FromGround: GroundPoint a, ToGround: GroundPoint b } ? Road.Flat(a.Feet, b.Feet) : Vector2.Distance(network.ground.Min, network.ground.Max);
            spells = BestOnFields(trip);
            strict = new Unpaid(rules, 0);
            hopeful = new Unpaid(rules, trip * spells[0].PerMetre.Time / 4);
            LookAtLand(null);
        }

        internal IEnumerable<RouteChoices?> Work()
        {
            if (ends is { FromGround: not null, ToGround: not null })
            {
                SearchLeg(Start, Goal, startTime);
                yield return null;
            }

            RouteChoices? choices = null;
            RoadNetwork? combined = null;
            OnRoad from = default, to = default;
            for (int round = 0; round <= network.ground.Crossings.Count; round++)
            {
                foreach (bool byRoad in maxRoutes > 1 ? (bool[])[false, true] : [false])
                    foreach (int _ in Narrow(byRoad)) yield return null;

                if (Combine(out from, out to) is not RoadNetwork now)
                {
                    yield return Without(new RouteChoices([], []), from == default ? "No open-ground route leaves the start point." : "No open-ground route reaches the destination.");
                    yield break;
                }
                yield return null;
                combined = now;
                choices = combined.Routes(from, to, startTime, rules, maxRoutes);

                // A crossing may be shut by the time one gets there. Then look for ways without it as well, and keep those with it for whoever comes later.
                bool more = false;
                foreach (RouteRefusal refusal in choices.Refusals)
                    if (network.ground.Crossings.Any(crossing => crossing.Name == refusal.Where)) more |= shut.Add(refusal.Where);
                if (!more) break;
                LookAtLand(grid.ComputeComponentsExcluding(shut));
                foreach ((int From, int To) leg in searched.Keys.ToList())
                    if (!found.Exists(it => (it.From, it.To) == leg && !it.Road.Gates.Any(gate => shut.Contains(gate.Name)))) searched.Remove(leg);
            }
            yield return null;
            yield return choices!.HasRoute ? WithWhatMatters(choices, combined!, from, to) : Without(choices, null);
        }

        /// <summary>
        /// Searches for field legs until no guess is left that could be much better than the best real way. With <paramref name="byRoad"/>, only ways count that
        /// go along a road and cross no field but to get to the first road and from the last.
        /// </summary>
        private IEnumerable<int> Narrow(bool byRoad)
        {
            List<(int From, int To)> way = [];
            int legs = 0;
            while (true)
            {
                double real = Best(guess: false, byRoad, way);
                double hoped = Best(guess: true, byRoad, way);
                if (double.IsPositiveInfinity(hoped) || real <= hoped * (byRoad ? WorthItByRoad : WorthIt)) yield break;
                if (way.TrueForAll(searched.ContainsKey))
                {
                    // Nothing on it is a guess any more, but a gate is shut by the time one really gets there.
                    if (!ShutGates()) yield break;
                    continue;
                }
                foreach ((int a, int b) in way)
                {
                    if (searched.ContainsKey((a, b))) continue;
                    if (++legs > (double.IsPositiveInfinity(real) ? MostLegsWithoutWay : byRoad ? MostLegsByRoad : MostLegs))
                    {
                        stoppedEarly |= !byRoad;
                        yield break;
                    }
                    SearchLeg(a, b, setOut[a]);
                    yield return legs;
                }
            }
        }

        /// <summary>
        /// The best way from start to goal, over the field legs that were searched for and with <paramref name="guess"/> also over those that weren't. Puts its field
        /// legs into <paramref name="way"/>.
        /// </summary>
        private double Best(bool guess, bool byRoad, List<(int From, int To)> way)
        {
            // Each node counts twice: for those who come to it over a field, and have to pay for setting out on the road, and for those who come along the road.
            Array.Fill(score, double.PositiveInfinity);
            Array.Clear(settled);
            queue.Clear();
            (score[Start], time[Start], camefrom[Start]) = (0, startTime, -1);
            queue.Enqueue(Start, (0, Start));
            int end = -1;
            while (queue.TryDequeue(out int at, out _))
            {
                if (settled[at]) continue;
                settled[at] = true;
                int node = at % nodes.Count, been = at - node;
                if (node == Goal && (!byRoad || been > 0))
                {
                    end = at;
                    break;
                }
                if (!byRoad && NeedNotGoOn(at)) continue;
                Node here = nodes[node];
                if (after[node] >= 0) TakeRoad(at, after[node], RoadDirection.Forward, guess);
                if (before[node] >= 0) TakeRoad(at, before[node], RoadDirection.Backward, guess);
                if (junction[node] >= 0)
                    foreach (int other in junctions[junction[node]])
                        if (other != node) Take(at, been + other, new Price(0, 0));
                if (here.Ground is null) continue;
                if (node == Start)
                {
                    if (byRoad && here.On is not null) continue;
                    if (!byRoad && nodes[Goal].Ground is not null) Cross(at, Goal, guess);
                    for (int i = 0; i < joins.Count; i++)
                        if (same[i + 2] == i + 2 && Reaches(startComponents, here, i + 2)) Cross(at, i + 2, guess);
                    continue;
                }
                if (same[node] != node) continue;
                if (nodes[Goal].Ground is not null && !(byRoad && (nodes[Goal].On is not null || been == 0)) && Reaches(goalComponents, nodes[Goal], node)) Cross(at, Goal, guess);
                if (byRoad || !isAnchor[node]) continue;
                foreach (int other in anchors)
                    if (other != node && (nodes[other].On!.Value.Road != here.On!.Value.Road || AtJunction(node) || AtJunction(other)) && ComponentOf(other) == ComponentOf(node)) Cross(at, other, guess);
            }
            way.Clear();
            steps.Clear();
            if (end < 0) return double.PositiveInfinity;
            for (int at = end; camefrom[at] >= 0; at = camefrom[at])
            {
                (int from, int to) = (camefrom[at] % nodes.Count, at % nodes.Count);
                steps.Add((from, to));
                if (IsField(from, to)) way.Add((from, to));
                setOut[from] = time[camefrom[at]];
            }
            way.Reverse();
            return score[end];
        }

        private bool IsField(int from, int to) =>
            after[from] != to && before[from] != to && (junction[from] < 0 || junction[from] != junction[to]);

        /// <summary>Whether somebody has been here sooner who can go on just as well from here.</summary>
        private bool NeedNotGoOn(int at)
        {
            int node = at % nodes.Count;
            if (at == node) return settled[nodes.Count + node];
            return settled[node]
                && (after[node] < 0 || Entry(node, RoadDirection.Forward, time[node]) == 0)
                && (before[node] < 0 || Entry(node, RoadDirection.Backward, time[node]) == 0);
        }

        private void TakeRoad(int at, int to, RoadDirection direction, bool guess)
        {
            int node = at % nodes.Count, been = at - node;
            if (SameSpot(node, to))
            {
                Take(at, been + to, new Price(0, 0));
                return;
            }
            Price price = Along(node, time[at], direction, guess);
            if (been == 0 || IsStop(node)) price = price with { Score = price.Score + Entry(node, direction, time[at]) };
            Take(at, nodes.Count + to, price);
        }

        private bool SameSpot(int node, int other) => Math.Abs(nodes[node].On!.Value.Metres - nodes[other].On!.Value.Metres) <= TravelMath.SameMetres;

        /// <summary>Whether <see cref="RoadNetwork"/> ends a leg here: at a junction, and where a field leg that was found joins or leaves the road.</summary>
        private bool IsStop(int node) => AnyHere(node, other => junction[other] >= 0 || stops.Contains(other));

        private bool AtJunction(int node) => AnyHere(node, other => junction[other] >= 0);

        private bool AnyHere(int node, Func<int, bool> holds)
        {
            if (holds(node)) return true;
            for (int other = before[node]; other >= 0 && SameSpot(node, other); other = before[other])
                if (holds(other)) return true;
            for (int other = after[node]; other >= 0 && SameSpot(node, other); other = after[other])
                if (holds(other)) return true;
            return false;
        }

        /// <summary>What one pays to set out along a road from a node, up to where the next leg begins.</summary>
        private double Entry(int node, RoadDirection direction, double moment)
        {
            int[] next = direction == RoadDirection.Forward ? after : before;
            int end = next[node];
            while (SameSpot(node, end) && next[end] >= 0) end = next[end];
            while (next[end] >= 0 && !IsStop(end)) end = next[end];
            OnRoad from = nodes[node].On!.Value;
            RouteLeg leg = new(from.Road, from.Metres, nodes[end].On!.Value.Metres, direction);
            return policy.ExpectedEntryCosts(leg, moment) is { Count: > 0 } costs ? policy.Score(0, 0, costs) : 0;
        }

        private void Take(int from, int to, Price price)
        {
            double sum = score[from] + price.Score;
            if (settled[to] || !(sum < score[to])) return;
            (score[to], time[to], camefrom[to]) = (sum, time[from] + price.Time, from);
            queue.Enqueue(to, (sum, to));
        }

        private void Cross(int at, int to, bool guess)
        {
            // Whoever comes to a road over a field sets out on it anew. At the goal it counts how they came to the last road.
            int from = at % nodes.Count, been = to == Goal ? at - from : 0;
            if (after[from] == to || before[from] == to) return;
            if (searched.TryGetValue((from, to), out Price price)) Take(at, been + to, price);
            else if (guess)
            {
                Price straight = Straight(from, to, time[at]), least = from == Start && to != Goal ? atLeastTo[to] : to == Goal && from != Start ? atLeastFrom[from] : default;
                Take(at, been + to, least.Score > straight.Score ? least : straight);
            }
        }

        /// <summary>What a field leg would take in a straight line on the best ground, for somebody who sets out on it at a moment.</summary>
        private Price Straight(int from, int to, double moment)
        {
            double metres = Road.Flat(nodes[from].Ground!.Value.Feet, nodes[to].Ground!.Value.Feet), worth = 0, takes = 0;
            for (int i = 0; i < spells.Count; i++)
            {
                double left = i + 1 < spells.Count ? spells[i + 1].From - moment - takes : double.PositiveInfinity;
                if (left <= 0) continue;
                Price each = spells[i].PerMetre;
                double part = each.Time > 0 ? Math.Min(metres, left / each.Time) : metres;
                (worth, takes, metres) = (worth + part * each.Score, takes + part * each.Time, metres - part);
                if (metres <= 0) break;
            }
            return new Price(worth, takes);
        }

        /// <summary>
        /// What a leg to or from a join took says something about the joins beside it: whoever can walk over from one to the other can't be there much sooner, or a way
        /// by the other would have been found. So a hill or a river in between is searched around once and not for each join behind it.
        /// </summary>
        private void LearnBeside(int join, Price took, bool toJoin)
        {
            Price[] least = toJoin ? atLeastTo : atLeastFrom;
            seen.Clear();
            seen.Add(join);
            beside.Clear();
            beside.Enqueue((join, new Price(0, 0)));
            while (beside.TryDequeue(out (int Join, Price Walk) at))
            {
                Next(before[at.Join]);
                Next(after[at.Join]);

                void Next(int other)
                {
                    // A junction is a node of its own beside the joins of the roads that meet there.
                    if (other < 2 || !seen.Add(other)) return;
                    if (nodes[other].Ground is not GroundPoint there)
                    {
                        if (Math.Abs(nodes[other].On!.Value.Metres - nodes[at.Join].On!.Value.Metres) > TravelMath.SameMetres) return;
                        beside.Enqueue((other, at.Walk));
                        foreach (int link in junctions[junction[other]])
                            if (seen.Add(link)) beside.Enqueue((link, at.Walk));
                        return;
                    }
                    Price walk = at.Walk;
                    if (nodes[at.Join].Ground is null && Math.Abs(nodes[other].On!.Value.Metres - nodes[at.Join].On!.Value.Metres) > TravelMath.SameMetres) return;
                    if (nodes[at.Join].Ground is GroundPoint here)
                    {
                        if (!grid.CheckBidirectionalStep(here, there, policy, out _)) return;
                        double metres = Road.Flat(here.Feet, there.Feet);
                        Price one = PerMetre(here), two = PerMetre(there);
                        walk = new Price(walk.Score + metres * Math.Max(one.Score, two.Score), walk.Time + metres * Math.Max(one.Time, two.Time));
                    }
                    Price rest = new(took.Score * Surely - walk.Score, Math.Max(0, took.Time * Surely - walk.Time));
                    if (rest.Score <= (toJoin ? Straight(Start, other, startTime) : Straight(other, Goal, startTime)).Score) return;
                    if (rest.Score > least[other].Score) least[other] = rest;
                    beside.Enqueue((other, walk));
                }
            }
        }

        private Price PerMetre(in GroundPoint at) => PerMetre(policy.ExpectedFieldConditionAt(at, 0, startTime, null));

        private Price PerMetre(TravelCondition here)
        {
            const double Part = 100;
            List<TravelCost> costs = [];
            TravelMath.Accrue(costs, here.Rates, Part, Part / here.Speed);
            return new Price(policy.Score(Part / here.Speed, Part, costs) / Part, 1 / here.Speed);
        }

        /// <summary>
        /// The stretch of road from a node to the next one. Hopefully, a gate counts as open that opens at some time of the trip; for a real way it has to be open when
        /// one gets there.
        /// </summary>
        private Price Along(int node, double moment, RoadDirection direction, bool guess)
        {
            Price[] kept = direction == RoadDirection.Forward ? ahead : back;
            OnRoad from = nodes[node].On!.Value, to = nodes[direction == RoadDirection.Forward ? after[node] : before[node]].On!.Value;
            // Weather that changes makes the stretch take another time later on. Without that, one price is good for the whole question.
            double[] at = direction == RoadDirection.Forward ? aheadAt : backAt;
            if (kept[node] == default || at[node] != moment && !double.IsNaN(at[node]))
            {
                if (double.IsPositiveInfinity(at[node])) return Price.None;
                kept[node] = Stretch(node, moment, from, to, direction, hopeful);
                at[node] = policy.ExpectedConditionAt(from.Road, direction, from.Metres, moment).Until is null && from.Road.Gates.Count == 0 ? double.NaN : moment;
            }
            if (guess || double.IsPositiveInfinity(kept[node].Score) || from.Road.Gates.Count == 0) return kept[node];
            return Stretch(node, moment, from, to, direction, strict);
        }

        private Price Stretch(int node, double moment, OnRoad from, OnRoad to, RoadDirection direction, IRoutePolicy by)
        {
            RouteLeg leg = new(from.Road, from.Metres, to.Metres, direction);
            if (!by.MayUse(leg, out _)) return Price.None;
            int passed = node == Start ? from.PassedFor(direction) : from.Road.PassedAt(from.Metres, direction);
            if (!TravelMath.SimulateLeg(leg, moment, passed, by, out RouteLegPreview? taken, out _, out _)) return Price.None;
            return new Price(policy.Score(taken!.Duration, taken.Distance, taken.Costs), taken.Duration);
        }

        /// <summary>Counts the gates as shut that the way last found can't really go through.</summary>
        private bool ShutGates()
        {
            bool any = false;
            foreach ((int from, int to) in steps)
            {
                if (after[from] != to && before[from] != to || SameSpot(from, to)) continue;
                RoadDirection direction = after[from] == to ? RoadDirection.Forward : RoadDirection.Backward;
                if (!double.IsPositiveInfinity(Along(from, setOut[from], direction, guess: false).Score)) continue;
                (direction == RoadDirection.Forward ? ahead : back)[from] = Price.None;
                (direction == RoadDirection.Forward ? aheadAt : backAt)[from] = double.PositiveInfinity;
                any = true;
            }
            return any;
        }

        private void SearchLeg(int a, int b, double at)
        {
            string tag = a == Start ? b == Goal ? "direct" : "join" : b == Goal ? "leave" : "cut";
            List<Road> ways = [];
            network.AddFieldLegsWithCrossingFallbacks(
                grid, tag, nodes[a].Ground!.Value, nodes[a].On, nodes[b].Ground!.Value, nodes[b].On, startTime, policy, ways, refusals, out _, out _,
                shut.Count > 0 ? shut : null, shut.Count > 0 ? components : null);
            Price best = Price.None;
            foreach (Road way in ways)
            {
                if (names.Add(way.Name)) found.Add(new Found(tag, way, a, b));
                if (nodes[a].On is not null) stops.Add(a);
                if (nodes[b].On is not null) stops.Add(b);
                RouteLeg leg = new(way, 0, way.Length, RoadDirection.Forward);
                if (!TravelMath.SimulateLeg(leg, at, 0, rules, out RouteLegPreview? taken, out _, out _)) continue;
                double worth = policy.Score(taken!.Duration, taken.Distance, taken.Costs);
                if (worth < best.Score) best = new Price(worth, taken.Duration);
            }
            searched[(a, b)] = best;
            if (double.IsPositiveInfinity(best.Score)) return;
            if (a == Start && b != Goal) LearnBeside(b, best, toJoin: true);
            // One who leaves the road later may have better weather than this one had.
            else if (b == Goal && a != Start && spells.Count == 1) LearnBeside(a, best, toJoin: false);
        }

        /// <summary>
        /// The least a metre over fields can cost, on the best ground, in each spell of the time that the trip may take. The rules say themselves until when each
        /// condition holds.
        /// </summary>
        private List<Spell> BestOnFields(double metres)
        {
            const int MostSpells = 32;
            IReadOnlyList<GroundPoint> samples = grid.Samples();
            List<Spell> found = [];
            double moment = startTime, end = double.PositiveInfinity;
            while (found.Count < MostSpells && moment <= end)
            {
                (double worth, double pace, double next) = (double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
                foreach (GroundPoint point in samples)
                {
                    TravelCondition here = policy.ExpectedFieldConditionAt(point, 0, moment, null);
                    Price each = PerMetre(here);
                    (worth, pace) = (Math.Min(worth, each.Score), Math.Min(pace, each.Time));
                    if (here.Until is double until && until > moment) next = Math.Min(next, until);
                }
                if (samples.Count == 0) (worth, pace) = (0, 0);
                if (found.Count == 0) end = startTime + 2 * metres * pace;
                found.Add(new Spell(moment, new Price(Math.Max(0, worth), pace)));
                if (double.IsPositiveInfinity(next)) break;
                moment = next;
            }
            return found;
        }

        /// <summary>Takes in which parts of the land hang together, without the crossings that are shut.</summary>
        private void LookAtLand(int[]? without)
        {
            components = without;
            if (ends.FromGround is GroundPoint from) startComponents = ComponentsOf(grid, from, policy, without);
            if (ends.ToGround is GroundPoint to) goalComponents = ComponentsOf(grid, to, policy, without);
            anchors.Clear();
            Array.Clear(isAnchor);
            foreach (RoadJoinCandidate anchor in SelectCrossBranchAnchors(joins, without))
            {
                int node = same[joins.IndexOf(anchor) + 2];
                if (isAnchor[node]) continue;
                anchors.Add(node);
                isAnchor[node] = true;
            }
        }

        private int ComponentOf(int join) => components is null ? nodes[join].Component : components[joins[join - 2].AnchorNode.Index];

        /// <summary>Whether one can get across the fields from an end of the trip to a join: over the same part of the land, or by a few steps on one bank.</summary>
        private bool Reaches(HashSet<int> parts, Node end, int join) =>
            join >= 2 && join < joins.Count + 2
            && (parts.Contains(ComponentOf(join)) || Road.Flat(end.Ground!.Value.Feet, nodes[join].Ground!.Value.Feet) <= network.ground.CellSize * 2.5);

        /// <summary>The roads and the field legs that were found as one network, or null where no field leg leaves the start or gets to the goal.</summary>
        private RoadNetwork? Combine(out OnRoad from, out OnRoad to)
        {
            JunctionBuilder meetings = new(network.roads!.Junctions);
            OnRoad? start = ends.FromRoad, goal = ends.ToRoad;
            foreach (Found leg in found)
            {
                OnRoad first = new(leg.Road, 0), last = new(leg.Road, leg.Road.Length);
                if (nodes[leg.From].On is OnRoad off) meetings.Link(new OnRoad(off.Road, off.Metres), first);
                else if (start is OnRoad other) meetings.Link(other, first);
                else start = first;
                if (nodes[leg.To].On is OnRoad on) meetings.Link(new OnRoad(on.Road, on.Metres), last);
                else if (goal is OnRoad other) meetings.Link(other, last);
                else goal = last;
            }
            (from, to) = (start ?? default, goal ?? default);
            return start is null || goal is null ? null : new RoadNetwork([.. network.roads.Roads, .. found.Select(static leg => leg.Road)], meetings.Build());
        }

        /// <summary>
        /// The ways to offer: the best, the best straight across the fields, the best by road, and then what else there is, best first.
        /// </summary>
        private RouteChoices WithWhatMatters(RouteChoices choices, RoadNetwork combined, OnRoad from, OnRoad to)
        {
            List<RoutePreview> offers = [choices.Best!];
            Dictionary<Road, string> tags = found.ToDictionary(static leg => leg.Road, static leg => leg.Tag);
            Offer(road => tags.GetValueOrDefault(road) == "direct", static _ => true);
            Offer(road => tags.GetValueOrDefault(road) switch
            {
                null => true,
                "join" => ends.FromRoad is null,
                "leave" => ends.ToRoad is null,
                _ => false,
            }, static way => way.Legs.Any(static leg => !FieldRoad.IsFieldRoad(leg.Leg.Road)));
            foreach (RoutePreview other in choices.Options) Add(other);
            // Sorting keeps the order of ways that are equally good, and the best stays first.
            return choices with { Options = [.. offers.OrderBy(static offer => offer.Score)], StoppedEarly = stoppedEarly };

            void Offer(Func<Road, bool> only, Func<RoutePreview, bool> counts)
            {
                if (offers.Count >= maxRoutes) return;
                FieldPolicyAdapter some = new(network.ground, policy, only);
                RoutePreview? best = combined.Routes(from, to, startTime, some, 1).Best;
                // The best may only step across a road. Then one of the next goes along it.
                if (best is not null && !counts(best)) best = combined.Routes(from, to, startTime, some, 4).Options.FirstOrDefault(counts);
                if (best is not null) Add(best);
            }

            void Add(RoutePreview offer)
            {
                if (offers.Count < maxRoutes && !offers.Exists(other => other.RouteLegs.SequenceEqual(offer.RouteLegs))) offers.Add(offer);
            }
        }

        private RouteChoices Without(RouteChoices choices, string? why)
        {
            List<RouteRefusal> all = [.. choices.Refusals.Where(static refusal => !refusal.Where.StartsWith(FieldRoad.Prefix, StringComparison.Ordinal)), .. refusals, .. grid.CrossingRefusals];
            List<RouteRefusal> each = DeduplicateRefusals(all);
            why = each.Count > 0
                ? $"No permitted route: {string.Join("; ", each.Select(static refusal => $"{refusal.Where} ({refusal.Why})"))}"
                : why ?? choices.WhyNot ?? "No permitted route reaches the destination.";
            return new RouteChoices([], each, why) { StoppedEarly = stoppedEarly };
        }

        /// <summary>
        /// The rules for a stretch of road without what one pays to set out on it. With <paramref name="step"/>, a gate that is open at some time of the trip counts as
        /// open.
        /// </summary>
        private sealed class Unpaid(IRoutePolicy rules, double step) : IRoutePolicy
        {
            public bool MayUse(RouteLeg leg, out string? whyNot) => rules.MayUse(leg, out whyNot);

            public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
            {
                for (int i = 0; i <= (step > 0 ? 8 : 0); i++)
                    if (rules.KnownMayPass(road, gate, moment + i * step, out _)) return (whyNot = null) is null;
                return rules.KnownMayPass(road, gate, moment, out whyNot);
            }

            public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) => rules.ExpectedConditionAt(road, direction, along, moment);
            public double Score(double duration, double distance, IReadOnlyList<TravelCost> costs) => rules.Score(duration, distance, costs);
        }
    }
}
