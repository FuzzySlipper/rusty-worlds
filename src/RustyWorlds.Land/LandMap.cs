namespace RustyWorlds.Land;

/// <summary>
/// Finished land: all that has to be saved of it, with one value for each node of the grid. Everything else follows from these and
/// the seed. They are rounded to single precision when they are made, so land that was saved and restored is the same land.
/// </summary>
/// <param name="Elevation">Metres. Lakes are hollows in it.</param>
/// <param name="Temperature">From 0 in the ice to 1 in the tropics.</param>
/// <param name="Moisture">From 0, the driest, to 1.</param>
/// <param name="Hardness">Of the rock, 0 to 1.</param>
/// <param name="Discharge">The rain of all the land that drains through a node: how many nodes with rain 1 would give as much.</param>
/// <param name="Sinks">The nodes of closed lakes, where water ends.</param>
public sealed record LandFields(LandGrid Grid, float[] Elevation, float[] Temperature, float[] Moisture, float[] Hardness, float[] Discharge, bool[] Sinks);

/// <summary>What <see cref="LandMap"/> makes of the ground between the nodes.</summary>
public sealed record GroundSettings
{
    /// <summary>Slopes (rise over run) begin to be bare rock at the first and are so altogether at the second.</summary>
    public double BareFrom { get; init; } = 0.45;
    public double Bare { get; init; } = 0.95;
    /// <summary>Hard rock shows on gentler slopes too: up to this much of it, from this slope on.</summary>
    public double HardRock { get; init; } = 0.45;
    public double HardRockSlope { get; init; } = 0.2;
    /// <summary>Level ground is this uneven, and slopes steeper than the second in full.</summary>
    public double LeastUneven { get; init; } = 0.2;
    public double UnevenFrom { get; init; } = 0.02;
    public double Uneven { get; init; } = 0.35;
    /// <summary>Rivers level the ground beside them, from the first catchment on and altogether at the second, in square kilometres.</summary>
    public double FloodPlainFrom { get; init; } = 0.5;
    public double FloodPlain { get; init; } = 6;
}

/// <summary>The land at one point.</summary>
/// <param name="Elevation">The ground's height in metres, under water too.</param>
/// <param name="Rock">How much of it is bare rock, 0 to 1.</param>
/// <param name="Uneven">How much small unevenness of its own a game may give the ground here, 0 to 1.</param>
/// <param name="RiverSurface">The river's surface where the point lies in its channel, or else negative infinity.</param>
/// <param name="LakeSurface">The level of the lake whose basin the point lies in, or negative infinity. The ground may stand above it.</param>
/// <param name="FlowX">With <paramref name="FlowZ"/>, the way the river runs here, for a mean speed of 1: faster in the middle, still at the banks.</param>
public readonly record struct Ground(double Elevation, double Temperature, double Moisture, double Rock, double Uneven,
    double RiverSurface = double.NegativeInfinity, double LakeSurface = double.NegativeInfinity, int Reach = -1, double FlowX = 0, double FlowZ = 0)
{
    public bool InRiver => !double.IsNegativeInfinity(RiverSurface);
    /// <summary>Whether the point is under a lake.</summary>
    public bool InLake => Elevation < LakeSurface;
}

/// <summary>
/// Land that can be asked about any point: smooth between the nodes, with rivers cut into it to the metre. It is made from the
/// saved fields and never changes.
/// </summary>
public sealed class LandMap
{
    // Water in the middle of a channel shaped like a parabola runs this much faster than all of it on average.
    private const double MiddleCurrent = 1.5;

    private readonly double[] rock, uneven;
    private readonly Dictionary<int, double> lakeLevel = [];
    private readonly HeightSettings heights;
    private readonly WaterSettings water;

    /// <param name="seed">The one the land was made from.</param>
    public LandMap(LandFields fields, ulong seed, HeightSettings heights, WaterSettings water, GroundSettings ground)
    {
        (Fields, this.heights, this.water) = (fields, heights, water);
        LandGrid grid = fields.Grid;
        rock = new double[grid.Count];
        uneven = new double[grid.Count];
        for (int i = 0; i < grid.Count; i++)
        {
            double slope = Slope(i);
            double hard = ground.HardRock * fields.Hardness[i] * LandNoise.Ease(0, ground.HardRockSlope, slope);
            rock[i] = fields.Elevation[i] < heights.WaterLevel ? 0 : Math.Clamp(Math.Max(LandNoise.Ease(ground.BareFrom, ground.Bare, slope), hard), 0, 1);
            double levelled = LandNoise.Ease(ground.FloodPlainFrom, ground.FloodPlain, Rivers.Catchment(grid, fields.Discharge[i]));
            uneven[i] = (ground.LeastUneven + (1 - ground.LeastUneven) * LandNoise.Ease(ground.UnevenFrom, ground.Uneven, slope)) * (1 - levelled);
        }

        Lakes = Land.Lakes.Find(grid, fields.Elevation, fields.Discharge, fields.Temperature, fields.Sinks, heights.WaterLevel, water);
        foreach (Lake lake in Lakes)
            foreach (int i in lake.Basin) lakeLevel[i] = Math.Max(lake.Level, lakeLevel.GetValueOrDefault(i, double.NegativeInfinity));

        double[] filled = [.. fields.Elevation.Select(v => (double)v)], even = new double[grid.Count];
        Array.Fill(even, 1);
        Flow flow = Flow.Route(grid, filled, Land.Lakes.Outlets(grid, filled, fields.Sinks, heights.WaterLevel), even);
        Rivers = Rivers.Trace(grid, flow, Land.Lakes.Rounded(filled), fields.Discharge, heights.WaterLevel, water, seed);
    }

    public LandFields Fields { get; }
    public IReadOnlyList<Lake> Lakes { get; }
    public Rivers Rivers { get; }

    /// <summary>The land at a point. One outside gets what is at the border.</summary>
    public Ground At(double x, double z)
    {
        double radius = Fields.Grid.Radius;
        Ground land = Smooth(x, z) with { LakeSurface = LakeLevel(x, z) };
        return Rivers.Nearest(Math.Clamp(x, -radius, radius), Math.Clamp(z, -radius, radius)) is NearRiver river ? Cut(land, river) : land;
    }

    /// <summary>
    /// A game's own field with one value for each node, at a point: as smooth as the land itself. So a game can have, say, damper
    /// country about a town, or ground that stays as it is around a gate, without this knowing of either.
    /// </summary>
    public double Between(double[] field, double x, double z)
    {
        Span<int> nodes = stackalloc int[16];
        Span<double> weights = stackalloc double[16];
        Weigh(x, z, nodes, weights);
        double sum = 0;
        for (int k = 0; k < 16; k++) sum += weights[k] * field[nodes[k]];
        return sum;
    }

    private Ground Smooth(double x, double z)
    {
        Span<int> nodes = stackalloc int[16];
        Span<double> weights = stackalloc double[16];
        Weigh(x, z, nodes, weights);
        double height = 0, temperature = 0, moisture = 0, bare = 0, rough = 0;
        for (int k = 0; k < 16; k++)
        {
            (int i, double w) = (nodes[k], weights[k]);
            height += w * Fields.Elevation[i];
            temperature += w * Fields.Temperature[i];
            moisture += w * Fields.Moisture[i];
            bare += w * rock[i];
            rough += w * uneven[i];
        }
        return new(height, temperature, moisture, bare, rough);
    }

    /// <summary>The sixteen nodes about a point and how much each counts there, by a cubic B-spline.</summary>
    private void Weigh(double x, double z, Span<int> nodes, Span<double> weights)
    {
        if (!double.IsFinite(x) || !double.IsFinite(z)) throw new ArgumentOutOfRangeException(nameof(x), $"{x}, {z} is no place.");
        LandGrid grid = Fields.Grid;
        double gx = (Math.Clamp(x, -grid.Radius, grid.Radius) + grid.Radius) / grid.Spacing, gz = (Math.Clamp(z, -grid.Radius, grid.Radius) + grid.Radius) / grid.Spacing;
        int ix = Math.Min((int)gx, grid.Segments - 1), iz = Math.Min((int)gz, grid.Segments - 1);
        Span<double> wx = stackalloc double[4], wz = stackalloc double[4];
        Spline(gx - ix, wx);
        Spline(gz - iz, wz);
        for (int b = 0; b < 4; b++)
            for (int a = 0; a < 4; a++)
            {
                nodes[b * 4 + a] = Math.Clamp(iz - 1 + b, 0, grid.Segments) * grid.Side + Math.Clamp(ix - 1 + a, 0, grid.Segments);
                weights[b * 4 + a] = wx[a] * wz[b];
            }
    }

    private static void Spline(double t, Span<double> w)
    {
        double t2 = t * t, t3 = t2 * t, u = 1 - t;
        w[0] = u * u * u / 6;
        w[1] = (3 * t3 - 6 * t2 + 4) / 6;
        w[2] = (-3 * t3 + 3 * t2 + 3 * t + 1) / 6;
        w[3] = t3 / 6;
    }

    /// <summary>The highest level among the lakes that one of the four nodes about a point belongs to.</summary>
    private double LakeLevel(double x, double z)
    {
        if (lakeLevel.Count == 0) return double.NegativeInfinity;
        LandGrid grid = Fields.Grid;
        double gx = (Math.Clamp(x, -grid.Radius, grid.Radius) + grid.Radius) / grid.Spacing, gz = (Math.Clamp(z, -grid.Radius, grid.Radius) + grid.Radius) / grid.Spacing;
        int corner = Math.Min((int)gz, grid.Segments - 1) * grid.Side + Math.Min((int)gx, grid.Segments - 1);
        double level = double.NegativeInfinity;
        foreach (int node in (ReadOnlySpan<int>)[corner, corner + 1, corner + grid.Side, corner + grid.Side + 1])
            level = Math.Max(level, lakeLevel.GetValueOrDefault(node, double.NegativeInfinity));
        return level;
    }

    /// <summary>A river's channel, shaped like a parabola, with low banks and level ground beyond them.</summary>
    private Ground Cut(Ground land, NearRiver river)
    {
        if (river.InChannel)
        {
            double across = river.Distance / river.HalfWidth;
            double bed = Math.Max(heights.Lowest, river.Surface - river.Depth * (1 - across * across));
            double current = MiddleCurrent * (1 - across * across);
            return land with
            {
                Elevation = Math.Min(land.Elevation, bed), Rock = 0, Uneven = 0, RiverSurface = river.Surface, Reach = river.Reach,
                FlowX = river.DownX * current, FlowZ = river.DownZ * current,
            };
        }
        double bank = LandNoise.Ease(river.HalfWidth, river.HalfWidth + river.Bank, river.Distance);
        double quiet = LandNoise.Ease(river.HalfWidth + river.Bank, water.Quiet(river.HalfWidth), river.Distance);
        double shore = river.Surface + water.BankHeight;
        double height = shore + (land.Elevation - shore) * bank;
        // The land beside a river may dip below its water between two nodes. It is held up there, but not a sea's or a lake's bed.
        if (height < river.Surface && land.Elevation >= heights.WaterLevel && double.IsNegativeInfinity(land.LakeSurface))
            height += (river.Surface - height) * (1 - quiet);
        return land with { Elevation = height, Rock = land.Rock * bank, Uneven = land.Uneven * quiet };
    }

    /// <summary>How steep a node is, rise over run, between the neighbours either side.</summary>
    private double Slope(int node)
    {
        LandGrid grid = Fields.Grid;
        float[] h = Fields.Elevation;
        int side = grid.Side, x = node % side, z = node / side;
        int west = Math.Max(0, x - 1), east = Math.Min(grid.Segments, x + 1), north = Math.Max(0, z - 1), south = Math.Min(grid.Segments, z + 1);
        double dx = (h[z * side + east] - h[z * side + west]) / ((east - west) * grid.Spacing);
        double dz = (h[south * side + x] - h[north * side + x]) / ((south - north) * grid.Spacing);
        return Math.Sqrt(dx * dx + dz * dz);
    }
}
