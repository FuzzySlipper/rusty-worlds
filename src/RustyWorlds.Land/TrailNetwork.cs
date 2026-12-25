namespace RustyWorlds.Land;

/// <summary>A way that was laid from one place to another, by their names.</summary>
/// <param name="Nodes">The grid's nodes it runs through, each a neighbour of the one before.</param>
/// <param name="Length">In metres.</param>
/// <param name="Streams">How many rivers it crosses, by how it gets over them.</param>
public sealed record TrailRoute(string From, string To, int[] Nodes, double Length, int Streams, int Fords, int Wades, int Bridges);

/// <summary>
/// The trails of a land: the routes that were laid, and what they come to on the grid, since many run together. <see cref="TrailRouter"/>
/// finds and lays them, and a game can lay one of its own. <see cref="TrailPaths"/> says what they look like.
/// </summary>
public sealed class TrailNetwork(LandGrid grid)
{
    private readonly Dictionary<(int, int), int> uses = [];
    private readonly Dictionary<int, HashSet<int>> beside = [];
    private readonly List<TrailRoute> routes = [];
    private readonly Dictionary<string, int> places = [];

    public LandGrid Grid => grid;
    /// <summary>In the order in which they were laid.</summary>
    public IReadOnlyList<TrailRoute> Routes => routes;
    /// <summary>Every node with a trail through it or a place's trails to begin at.</summary>
    public IReadOnlyCollection<int> Nodes => beside.Keys;
    /// <summary>The node that each place's trails begin at.</summary>
    public IReadOnlyDictionary<string, int> Places => places;
    /// <summary>Every step that a trail takes, once, and how many routes take it.</summary>
    public IEnumerable<(int A, int B, int Uses)> Steps => uses.Select(step => (step.Key.Item1, step.Key.Item2, step.Value));

    /// <summary>In how many directions trails go from a node.</summary>
    public int Arms(int node) => beside.TryGetValue(node, out HashSet<int>? next) ? next.Count : 0;

    /// <summary>How many routes take the step between two neighbours, either way.</summary>
    public int Uses(int a, int b) => uses.GetValueOrDefault(Step(a, b));

    /// <summary>The nodes from which trails go in at least so many directions, in the grid's order.</summary>
    public IReadOnlyList<int> Crossroads(int arms = 3) => [.. beside.Where(node => node.Value.Count >= arms).Select(node => node.Key).Order()];

    /// <summary>Every node one can get to from another along trails, and that one itself.</summary>
    public HashSet<int> JoinedTo(int node)
    {
        HashSet<int> joined = [node];
        Queue<int> open = new([node]);
        while (open.TryDequeue(out int at))
            if (beside.TryGetValue(at, out HashSet<int>? next))
                foreach (int n in next)
                    if (joined.Add(n)) open.Enqueue(n);
        return joined;
    }

    /// <summary>Says at which node a place's trails begin.</summary>
    public void Begin(string place, int node)
    {
        places[place] = node;
        if (!beside.ContainsKey(node)) beside[node] = [];
    }

    /// <summary>Forgets a place again. Trails that run to it stay.</summary>
    public void Forget(string place)
    {
        if (places.Remove(place, out int node) && Arms(node) == 0 && !places.ContainsValue(node)) beside.Remove(node);
    }

    /// <summary>Lays a route. Each step it takes has one user more.</summary>
    public void Add(TrailRoute route)
    {
        routes.Add(route);
        for (int i = 1; i < route.Nodes.Length; i++)
        {
            (int a, int b) = (route.Nodes[i - 1], route.Nodes[i]);
            uses[Step(a, b)] = Uses(a, b) + 1;
            From(a).Add(b);
            From(b).Add(a);
        }

        HashSet<int> From(int node) => beside.TryGetValue(node, out HashSet<int>? next) ? next : beside[node] = [];
    }

    private static (int, int) Step(int a, int b) => a < b ? (a, b) : (b, a);
}
