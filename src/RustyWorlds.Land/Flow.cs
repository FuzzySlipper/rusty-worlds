namespace RustyWorlds.Land;

/// <summary>
/// Where the water of every node goes. Hollows are filled first, with a slight fall across them, so that all water reaches an outlet
/// (Priority-Flood with an epsilon: Barnes, Lehman and Mulla, 2014).
/// </summary>
public sealed class Flow
{
    /// <summary>The <see cref="Receiver"/> of a node whose water leaves the land there.</summary>
    public const int Leaves = -1;

    /// <summary>
    /// How much a filled hollow falls from one node to the next, for heights in metres. It is more than single precision loses at such
    /// heights, so that heights rounded for a save still fall.
    /// </summary>
    public const double FillStep = 0.002;

    // How unevenly it falls, so that water crossing a filled hollow winds.
    private const double Jitter = 1.5;
    private const ulong JitterSalt = 0xE7037ED1A0B428DBUL;
    private const int ManyNodes = 65_536;

    private Flow(LandGrid grid)
    {
        Grid = grid;
        Receiver = new int[grid.Count];
        Distance = new double[grid.Count];
        Order = new int[grid.Count];
        Discharge = new double[grid.Count];
    }

    public LandGrid Grid { get; }
    /// <summary>The lower neighbour that each node's water runs to, or <see cref="Leaves"/>.</summary>
    public int[] Receiver { get; }
    /// <summary>How far that neighbour is, in steps.</summary>
    public double[] Distance { get; }
    /// <summary>All nodes from the lowest up, so that each comes after the one its water runs to.</summary>
    public int[] Order { get; }
    /// <summary>The rain of each node and of all above it: how many nodes with rain 1 would give as much.</summary>
    public double[] Discharge { get; }

    /// <summary>Where water leaves land whose heights are in metres: in the sea, and on the border where it is barely above the sea.</summary>
    public static bool[] Outlets(LandGrid grid, double[] height, double waterLevel, double clearance = 1) =>
        [.. height.Select((h, i) => h < waterLevel || grid.IsEdge(i) && h <= waterLevel + clearance)];

    /// <summary>
    /// Fills the hollows of <paramref name="height"/>, which changes it, and works out where the water goes.
    /// <paramref name="fillStep"/> is how much a filled hollow falls from one node to the next.
    /// </summary>
    public static Flow Route(LandGrid grid, double[] height, bool[] outlet, double[] rain, double fillStep = FillStep)
    {
        Flow flow = new(grid);
        flow.Update(height, outlet, rain, fillStep, new Scratch(grid));
        return flow;
    }

    /// <summary>Raises every hollow to where it would spill, with a slight fall across it.</summary>
    public static void Fill(LandGrid grid, double[] height, bool[] outlet, double step = FillStep) => Fill(grid, height, outlet, step, new Scratch(grid));

    /// <summary>Room to work in, kept from one step of the erosion to the next.</summary>
    internal sealed class Scratch(LandGrid grid)
    {
        internal readonly double[] Keys = new double[grid.Count];
        internal readonly bool[] Closed = new bool[grid.Count];
        internal readonly PriorityQueue<int, double> Open = new(grid.Side * 4);
        internal readonly Queue<int> Pit = new();
    }

    internal void Update(double[] height, bool[] outlet, double[] rain, double fillStep, Scratch scratch)
    {
        LandGrid grid = Grid;
        Fill(grid, height, outlet, fillStep, scratch);
        int[] offsets = grid.Offsets();
        double[] lengths = LandGrid.StepLengths, keys = scratch.Keys;
        int side = grid.Side, segments = grid.Segments;
        int stuck = 0;

        void Row(int z)
        {
            bool between = z > 0 && z < segments;
            for (int x = 0; x < side; x++)
            {
                int i = z * side + x;
                Order[i] = i;
                keys[i] = height[i];
                Receiver[i] = Leaves;
                if (outlet[i]) continue;
                bool interior = between && x > 0 && x < segments;
                double steepest = 0, length = 0;
                int lower = Leaves;
                for (int k = 0; k < 8; k++)
                {
                    int n = interior ? i + offsets[k] : grid.Neighbour(i, k);
                    if (n < 0) continue;
                    double slope = (height[i] - height[n]) / lengths[k];
                    if (slope > steepest) (steepest, lower, length) = (slope, n, lengths[k]);
                }
                if (lower == Leaves) Interlocked.Exchange(ref stuck, 1);
                Receiver[i] = lower;
                Distance[i] = length;
            }
        }

        if (grid.Count >= ManyNodes) Parallel.For(0, side, Row);
        else for (int z = 0; z < side; z++) Row(z);
        if (stuck != 0) throw new InvalidOperationException("A node of filled land has no lower neighbour.");

        Array.Sort(keys, Order);
        rain.CopyTo(Discharge, 0);
        for (int n = grid.Count - 1; n >= 0; n--)
        {
            int i = Order[n], to = Receiver[i];
            if (to != Leaves) Discharge[to] += Discharge[i];
        }
    }

    private static void Fill(LandGrid grid, double[] height, bool[] outlet, double step, Scratch scratch)
    {
        (PriorityQueue<int, double> open, Queue<int> pit, bool[] closed) = (scratch.Open, scratch.Pit, scratch.Closed);
        open.Clear();
        pit.Clear();
        int[] offsets = grid.Offsets();
        double[] lengths = LandGrid.StepLengths;
        int side = grid.Side, segments = grid.Segments;
        for (int i = 0; i < grid.Count; i++)
            if (closed[i] = outlet[i]) open.Enqueue(i, height[i]);
        if (open.Count == 0) throw new InvalidOperationException("Land needs at least one place where water leaves it.");
        while (open.Count > 0 || pit.Count > 0)
        {
            int c = pit.Count > 0 ? pit.Dequeue() : open.Dequeue();
            int cz = Math.DivRem(c, side, out int cx);
            bool interior = cx > 0 && cz > 0 && cx < segments && cz < segments;
            for (int k = 0; k < 8; k++)
            {
                int n = interior ? c + offsets[k] : grid.Neighbour(c, k);
                if (n < 0 || closed[n]) continue;
                closed[n] = true;
                double floor = height[c] + step * lengths[k] * (1 + Jitter * LandNoise.Unit(JitterSalt, c, n));
                if (height[n] <= floor) { height[n] = floor; pit.Enqueue(n); }
                else open.Enqueue(n, height[n]);
            }
        }
    }
}
