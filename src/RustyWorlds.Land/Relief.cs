namespace RustyWorlds.Land;

/// <summary>The numbers <see cref="Relief"/> begins with. Heights are in the erosion's own units, not in metres.</summary>
public sealed record ReliefSettings
{
    /// <summary>How high land stands before erosion for how fast it rises, and how rough it is.</summary>
    public double StartRelief { get; init; } = 14;
    public double StartTexture { get; init; } = 3;
    /// <summary>How much new roughness a finer grid gets, enough for finer valleys to begin on.</summary>
    public double FinerTexture { get; init; } = 0.4;
    public double TextureWavelength { get; init; } = 260;
    public int TextureOctaves { get; init; } = 4;
    public double Persistence { get; init; } = 0.5;
    /// <summary>How much higher land begins for every so many metres inland, so that water finds its way to the sea.</summary>
    public double InlandRise { get; init; } = 1.6;
    public double InlandMetres { get; init; } = 1000;
    public double SeaFloor { get; init; } = 1;
}

/// <summary>Land while it is being eroded. <see cref="Erosion.Evolve"/> changes the heights and leaves the rest.</summary>
public sealed class Relief(LandGrid grid)
{
    private const ulong TextureSalt = 0x1F83D9ABFB41BD6BUL;

    public LandGrid Grid { get; } = grid;
    /// <summary>In units of its own, which <see cref="Heights.InMetres"/> turns into metres at the end.</summary>
    public double[] Height { get; } = new double[grid.Count];
    /// <summary>How much each node rises in one step.</summary>
    public double[] Uplift { get; } = new double[grid.Count];
    /// <summary>0 for rock that wears away easily, 1 for rock that stands as ridges.</summary>
    public double[] Hardness { get; } = new double[grid.Count];
    public bool[] Sea { get; } = new bool[grid.Count];
    /// <summary>Where water leaves the land: the sea, and the border on a side that is sea. These nodes keep their height.</summary>
    public bool[] Outlet { get; } = new bool[grid.Count];
    /// <summary>West, east, north and south: whether that border is open sea.</summary>
    public bool[] SeaSides { get; } = new bool[4];

    /// <summary>The land before erosion: higher where it will rise faster and further from the sea, and rough all over.</summary>
    /// <param name="hardness">0 to 1 for each node, for example from <see cref="Rock.Hardness(LandGrid, ulong, RockSettings)"/>.</param>
    public static Relief Start(LandGrid grid, ulong seed, LandShape shape, double[] hardness, ReliefSettings s)
    {
        Relief relief = new(grid);
        shape.SeaSides.CopyTo(relief.SeaSides, 0);
        hardness.CopyTo(relief.Hardness, 0);
        for (int i = 0; i < grid.Count; i++)
        {
            double land = shape.Land[i];
            if (land <= 0)
            {
                relief.Sea[i] = relief.Outlet[i] = true;
                relief.Height[i] = -s.SeaFloor * (1 - land);
                continue;
            }
            relief.Uplift[i] = shape.Uplift[i] * LandNoise.Smooth(land);
            relief.Height[i] = Texture(seed, grid.X(i), grid.Z(i), s) * s.StartTexture;
            relief.Height[i] += relief.Uplift[i] * s.StartRelief + 1;
            relief.OpenBorder(i);
        }
        double[] inland = FromOutlets(grid, relief.Outlet);
        for (int i = 0; i < grid.Count; i++)
            if (!relief.Sea[i]) relief.Height[i] += s.InlandRise * inland[i] / s.InlandMetres;
        return relief;
    }

    /// <summary>
    /// Eroded land on a finer grid, to be eroded a little more. Most of the work is done on a coarse grid because it is much quicker.
    /// The coast is where the coarse heights cross the sea.
    /// </summary>
    /// <param name="sea">
    /// The coast drawn anew for the finer grid, with bays the coarse one couldn't show. Land then ends only there, and no border of it
    /// is a shore by itself.
    /// </param>
    public static Relief Refine(Relief coarse, LandGrid grid, ulong seed, ReliefSettings s, bool[]? sea = null)
    {
        Relief relief = new(grid);
        if (sea is null) coarse.SeaSides.CopyTo(relief.SeaSides, 0);
        for (int i = 0; i < grid.Count; i++)
        {
            double x = grid.X(i), z = grid.Z(i);
            double height = coarse.Grid.Between(coarse.Height, x, z);
            relief.Hardness[i] = coarse.Grid.Between(coarse.Hardness, x, z);
            if (sea is null ? height < 0 : sea[i])
            {
                relief.Sea[i] = relief.Outlet[i] = true;
                relief.Height[i] = sea is null ? height : Math.Min(height, -s.SeaFloor);
                continue;
            }
            if (sea is not null) height = Math.Max(height, 0);
            relief.Uplift[i] = coarse.Grid.Between(coarse.Uplift, x, z);
            relief.Height[i] = height + s.FinerTexture * (1 + Texture(seed, x, z, s));
            relief.OpenBorder(i);
        }
        return relief;
    }

    /// <summary>Land that reaches a border with the sea beyond it ends there in a shore.</summary>
    private void OpenBorder(int i)
    {
        if (!Grid.IsEdge(i)) return;
        int x = i % Grid.Side, z = i / Grid.Side;
        if (!SeaSides[x == 0 ? 0 : x == Grid.Segments ? 1 : z == 0 ? 2 : 3]) return;
        Outlet[i] = true;
        Uplift[i] = 0;
        Height[i] = 0;
    }

    private static double Texture(ulong seed, double x, double z, ReliefSettings s) =>
        LandNoise.Fbm(seed ^ TextureSalt, x / s.TextureWavelength, z / s.TextureWavelength, s.TextureOctaves, s.Persistence);

    /// <summary>How many metres each node is from the nearest outlet, going from node to node.</summary>
    private static double[] FromOutlets(LandGrid grid, bool[] outlet)
    {
        double[] distance = new double[grid.Count];
        Array.Fill(distance, double.PositiveInfinity);
        PriorityQueue<int, double> open = new();
        for (int i = 0; i < grid.Count; i++)
            if (outlet[i]) { distance[i] = 0; open.Enqueue(i, 0); }
        while (open.TryDequeue(out int c, out double d))
        {
            if (d > distance[c]) continue;
            for (int k = 0; k < 8; k++)
            {
                int n = grid.Neighbour(c, k);
                if (n < 0) continue;
                double next = d + grid.Spacing * LandGrid.StepLengths[k];
                if (next < distance[n]) { distance[n] = next; open.Enqueue(n, next); }
            }
        }
        return distance;
    }
}
