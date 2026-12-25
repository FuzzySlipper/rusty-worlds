namespace RustyWorlds.Land;

/// <summary>
/// The square grid of nodes that land is worked out on. Its middle is 0, 0; x runs east and z south, in metres. A field is an array
/// with one value for each node, row by row from the north-west corner.
/// </summary>
/// <param name="Segments">Steps along each side; there is one node more.</param>
/// <param name="Spacing">Metres from one node to the next.</param>
/// <param name="Radius">Metres from the middle to each side.</param>
public readonly record struct LandGrid(int Segments, double Spacing, double Radius)
{
    private static readonly double Diagonal = Math.Sqrt(2);

    // The eight neighbours: east, west, south, north, then the corners.
    private static ReadOnlySpan<int> NeighbourX => [1, -1, 0, 0, 1, 1, -1, -1];
    private static ReadOnlySpan<int> NeighbourZ => [0, 0, 1, -1, 1, -1, 1, -1];

    /// <summary>How far each of the eight neighbours is, in steps.</summary>
    internal static readonly double[] StepLengths = [1, 1, 1, 1, Diagonal, Diagonal, Diagonal, Diagonal];

    /// <summary>
    /// A grid for land of this many metres a side, with nodes about <paramref name="spacing"/> metres apart. The distance is what stays
    /// the same, so larger land has more in it and not the same things stretched. Only land that would need more than
    /// <paramref name="most"/> steps gets them further apart.
    /// </summary>
    public static LandGrid For(double size, double spacing = 32, int least = 8, int most = 512)
    {
        int segments = Math.Clamp((int)Math.Round(size / spacing), least, most);
        return new(segments, size / segments, size / 2d);
    }

    /// <summary>The same land at half as many steps, or this grid itself if that would be fewer than <paramref name="least"/>.</summary>
    public LandGrid Coarser(int least = 8) => Segments / 2 < least ? this : new(Segments / 2, Radius * 2 / (Segments / 2), Radius);

    public int Side => Segments + 1;
    public int Count => Side * Side;
    /// <summary>The square kilometres one node stands for.</summary>
    public double NodeArea => Spacing * Spacing / 1e6;

    public double X(int node) => -Radius + node % Side * Spacing;
    public double Z(int node) => -Radius + node / Side * Spacing;

    public bool IsEdge(int node)
    {
        int x = node % Side, z = node / Side;
        return x == 0 || z == 0 || x == Segments || z == Segments;
    }

    /// <summary>The node nearest a point, which is brought inside first.</summary>
    public int Nearest(double x, double z) =>
        (Math.Clamp((int)Math.Round((z + Radius) / Spacing), 0, Side - 1) * Side) + Math.Clamp((int)Math.Round((x + Radius) / Spacing), 0, Side - 1);

    /// <summary>The nearest node to one for which something holds, which may be itself. It is looked for up to so many nodes away along x and z; null if there is none.</summary>
    public int? NearestWhere(int node, Func<int, bool> holds, int within)
    {
        int cx = node % Side, cz = node / Side, least = int.MaxValue;
        int? nearest = null;
        for (int z = Math.Max(0, cz - within); z <= Math.Min(Segments, cz + within); z++)
            for (int x = Math.Max(0, cx - within); x <= Math.Min(Segments, cx + within); x++)
            {
                int distance = (x - cx) * (x - cx) + (z - cz) * (z - cz);
                if (distance < least && holds(z * Side + x)) (nearest, least) = (z * Side + x, distance);
            }
        return nearest;
    }

    /// <summary>The neighbour in one of the eight directions, the first four being east, west, south and north; -1 outside the grid.</summary>
    public int Neighbour(int node, int direction)
    {
        int x = node % Side + NeighbourX[direction], z = node / Side + NeighbourZ[direction];
        return x < 0 || z < 0 || x > Segments || z > Segments ? -1 : z * Side + x;
    }

    /// <summary>A field between its nodes, in straight lines. A point outside gets the border's value.</summary>
    public double Between(double[] field, double x, double z)
    {
        (int i, double tx, double tz) = Cell((x + Radius) / Spacing, (z + Radius) / Spacing);
        double near = field[i] + (field[i + 1] - field[i]) * tx;
        double far = field[i + Side] + (field[i + Side + 1] - field[i + Side]) * tx;
        return near + (far - near) * tz;
    }

    /// <inheritdoc cref="Between(double[], double, double)"/>
    public double Between(float[] field, double x, double z)
    {
        (int i, double tx, double tz) = Cell((x + Radius) / Spacing, (z + Radius) / Spacing);
        double near = field[i] + ((double)field[i + 1] - field[i]) * tx;
        double far = field[i + Side] + ((double)field[i + Side + 1] - field[i + Side]) * tx;
        return near + (far - near) * tz;
    }

    /// <summary>What to add to a node that is not on the edge to get each of its eight neighbours.</summary>
    internal int[] Offsets() => [1, -1, Side, -Side, Side + 1, -Side + 1, Side - 1, -Side - 1];

    private (int Node, double X, double Z) Cell(double gx, double gz)
    {
        gx = Math.Clamp(gx, 0, Segments);
        gz = Math.Clamp(gz, 0, Segments);
        int ix = Math.Min((int)gx, Segments - 1), iz = Math.Min((int)gz, Segments - 1);
        return (iz * Side + ix, gx - ix, gz - iz);
    }

    /// <summary>
    /// How many metres each node is from the nearest of some others, going from node to node: from the sea, for land that rises from the
    /// shore it has. It is infinite where there are none.
    /// </summary>
    public double[] DistanceFrom(bool[] nodes)
    {
        double[] distance = new double[Count];
        Array.Fill(distance, double.PositiveInfinity);
        PriorityQueue<int, double> open = new();
        for (int i = 0; i < Count; i++)
            if (nodes[i]) { distance[i] = 0; open.Enqueue(i, 0); }
        while (open.TryDequeue(out int node, out double metres))
        {
            if (metres > distance[node]) continue;
            for (int k = 0; k < 8; k++)
            {
                int beside = Neighbour(node, k);
                if (beside < 0) continue;
                double next = metres + Spacing * StepLengths[k];
                if (next < distance[beside]) { distance[beside] = next; open.Enqueue(beside, next); }
            }
        }
        return distance;
    }
}
