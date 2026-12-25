namespace RustyWorlds.Land;

/// <summary>Somewhere to look for a place, such as a ford or a point on a ring about a town.</summary>
/// <param name="Node">It is looked for around this node, the nearest first.</param>
/// <param name="Weight">How much speaks for it, besides how good the land is.</param>
/// <param name="Within">How many nodes away, along x and z, it may still stand.</param>
/// <param name="Reach">The river it is about, or -1.</param>
/// <param name="Why">A number of the game's own for what is there. The place that is found gets it back.</param>
public readonly record struct PlaceCandidate(int Node, double Weight, int Within, int Reach = -1, int Why = 0);

/// <summary>Where a place was found.</summary>
/// <param name="Good">How good the land is there, by the rules.</param>
/// <param name="Near">The place it was looked for near to, or null where the rules name none.</param>
public readonly record struct PlaceFound<T>(int Node, double X, double Z, double Good, T? Near, PlaceCandidate Candidate) where T : class;

/// <summary>What one kind of place needs. Distances are in metres.</summary>
/// <typeparam name="T">What the game calls a place.</typeparam>
public sealed record PlaceRules<T> where T : class
{
    /// <summary>How many are chosen at most.</summary>
    public required int Most { get; init; }

    /// <summary>How good a node is for it, and between which values it stands. A trading post in the wild has a high value it must not reach.</summary>
    public required Func<int, double> Good { get; init; }
    public double LeastGood { get; init; }
    public double MostGood { get; init; } = double.PositiveInfinity;

    /// <summary>Whether it can stand on a node at all, or null for all of them.</summary>
    public Func<int, bool>? Fits { get; init; }

    /// <summary>How far it keeps from each place that is there already, or null for no distance.</summary>
    public Func<T, double>? Apart { get; init; }

    /// <summary>The places of which it needs one near, or null for none. The nearest of them is no closer and no further than this.</summary>
    public Func<T, bool>? Near { get; init; }
    public double NearLeast { get; init; }
    public double NearMost { get; init; } = double.PositiveInfinity;

    /// <summary>
    /// Whether the candidates come in the game's own order of preference. Where several of them lead to the same node, the first then
    /// counts, and otherwise the one for which most speaks.
    /// </summary>
    public bool FirstCounts { get; init; }

    /// <summary>By what share, up or down, chance changes what speaks for a node, so that another seed prefers others.</summary>
    public double Chance { get; init; }
    /// <summary>What chance comes from besides the seed and the node. Kinds with the same number prefer the same nodes.</summary>
    public long Draw { get; init; }
}

/// <summary>
/// Chooses where places stand, one kind after the other. A game begins with the kind that matters most, since each keeps its distance
/// from all that are there, and small ones can look for a large one near them.
/// </summary>
/// <param name="at">Where one of the game's places stands.</param>
public sealed class PlaceFinder<T>(LandGrid grid, ulong seed, Func<T, (double X, double Z)> at) where T : class
{
    /// <summary>All that are there. A game can add its own and take some away again.</summary>
    public List<T> Places { get; } = [];

    /// <summary>The nearest of some places and how far it is: none and <see cref="double.MaxValue"/> if there is none.</summary>
    public (T? Place, double Metres) Nearest(Func<T, bool> which, double x, double z)
    {
        (T? nearest, double least) = (null, double.MaxValue);
        foreach (T place in Places)
        {
            if (!which(place)) continue;
            double metres = Metres(place, x, z);
            if (metres < least) (nearest, least) = (place, metres);
        }
        return (nearest, least);
    }

    /// <summary>
    /// Chooses places of one kind. For each candidate it looks for the nearest node that will do. Then it takes them in order, the one
    /// first for which most speaks, and leaves out what has come too close to an earlier one.
    /// </summary>
    /// <param name="make">Makes the game's place of what was found. It joins <see cref="Places"/> before the next one is chosen.</param>
    public IReadOnlyList<T> Choose(PlaceRules<T> rules, IEnumerable<PlaceCandidate> candidates, Func<PlaceFound<T>, T> make)
    {
        List<T> chosen = [];
        if (rules.Most <= 0) return chosen;
        // What was found at each node. Where several candidates lead to the same one, one of them counts.
        Dictionary<int, (int Node, double Good, double Score, PlaceCandidate Candidate)> found = [];
        foreach (PlaceCandidate candidate in candidates)
        {
            if (candidate.Node < 0 || candidate.Node >= grid.Count) continue;
            // Where nothing it needs is near, no node around will do, and there is no need to ask each.
            if (rules.Near is not null && rules.NearMost < double.PositiveInfinity
                && Nearest(rules.Near, grid.X(candidate.Node), grid.Z(candidate.Node)).Metres > rules.NearMost + candidate.Within * grid.Spacing * Math.Sqrt(2)) continue;
            if (grid.NearestWhere(candidate.Node, WillDo, candidate.Within) is not int node) continue;
            bool again = found.TryGetValue(node, out (int Node, double Good, double Score, PlaceCandidate Candidate) before);
            if (again && rules.FirstCounts) continue;
            double good = again ? before.Good : rules.Good(node), score = candidate.Weight * good * (1 + rules.Chance * (2 * LandNoise.Unit(seed, rules.Draw, node) - 1));
            if (!again || score > before.Score) found[node] = (node, good, score, candidate);
        }

        foreach ((int node, double good, _, PlaceCandidate candidate) in found.Values.OrderByDescending(one => one.Score).ThenBy(one => one.Node))
        {
            if (chosen.Count >= rules.Most) break;
            (double x, double z) = (grid.X(node), grid.Z(node));
            // An earlier one may have come too close since, or be the nearest now.
            if (!KeepsApart(x, z) || !HasNear(x, z, out T? near)) continue;
            T place = make(new(node, x, z, good, near, candidate));
            Places.Add(place);
            chosen.Add(place);
        }
        return chosen;

        bool WillDo(int node)
        {
            (double x, double z) = (grid.X(node), grid.Z(node));
            return rules.Fits?.Invoke(node) != false && HasNear(x, z, out _) && KeepsApart(x, z) && rules.Good(node) is double good && good >= rules.LeastGood && good <= rules.MostGood;
        }

        bool KeepsApart(double x, double z) => rules.Apart is null || Places.All(place => Metres(place, x, z) >= rules.Apart(place));

        bool HasNear(double x, double z, out T? near)
        {
            near = null;
            if (rules.Near is null) return true;
            (near, double metres) = Nearest(rules.Near, x, z);
            return near is not null && metres >= rules.NearLeast && metres <= rules.NearMost;
        }
    }

    /// <summary>
    /// Nodes on rings about a point, from the inner to the outer. Each ring is turned half a step from the last, so that they don't
    /// stand in rows.
    /// </summary>
    /// <param name="turn">Where the first ring begins, in radians.</param>
    public IEnumerable<int> Rings(double x, double z, double inner, double outer, int rings, int bearings, double turn)
    {
        for (int ring = 0; ring < rings; ring++)
        {
            double distance = inner + (outer - inner) * (ring + 0.5) / rings;
            for (int b = 0; b < bearings; b++)
            {
                double angle = turn + 2 * Math.PI * (b + 0.5 * (ring % 2)) / bearings;
                double px = x + Math.Cos(angle) * distance, pz = z + Math.Sin(angle) * distance;
                if (Math.Abs(px) < grid.Radius && Math.Abs(pz) < grid.Radius) yield return grid.Nearest(px, pz);
            }
        }
    }

    private double Metres(T place, double x, double z)
    {
        (double px, double pz) = at(place);
        return Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z));
    }
}
