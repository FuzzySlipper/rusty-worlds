using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace RustyWorlds.Land;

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
/// <param name="RiverSurface">The river's surface where the point lies in its water, or else negative infinity.</param>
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
public sealed class LandMap : ILand
{
    // Water in the middle of a channel shaped like a parabola runs this much faster than all of it on average.
    private const double MiddleCurrent = 1.5;

    private readonly double[] rock, uneven;
    private readonly Lazy<Rivers> rivers;
    // The lake at each node of a basin; where two basins share one, that with the higher level.
    private readonly Dictionary<int, Lake> lakeAt = [];

    /// <param name="seed">The one the land was made from.</param>
    public LandMap(LandFields fields, ulong seed, HeightSettings heights, WaterSettings water, GroundSettings ground)
        : this(fields, seed, heights, water, ground, Land.Lakes.Find(fields.Grid, fields.Elevation, fields.Discharge, fields.Temperature, fields.Sinks, heights.WaterLevel, water)) { }

    /// <summary>Land whose lakes are known, or belong to a larger map.</summary>
    internal LandMap(LandFields fields, ulong seed, HeightSettings heights, WaterSettings water, GroundSettings ground, IReadOnlyList<Lake> lakes)
    {
        (Fields, Seed, Heights, Water, GroundNumbers, Lakes) = (fields, seed, heights, water, ground, lakes);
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

        foreach (Lake lake in Lakes)
            foreach (int i in lake.Basin)
                if (!(lake.Level <= lakeAt.GetValueOrDefault(i)?.Level)) lakeAt[i] = lake;

        rivers = new(TraceRivers);
    }

    private Rivers TraceRivers()
    {
        LandGrid grid = Fields.Grid;
        double[] filled = [.. Fields.Elevation.Select(v => (double)v)], even = new double[grid.Count];
        Array.Fill(even, 1);
        Flow flow = Flow.Route(grid, filled, Land.Lakes.Outlets(grid, filled, Fields.Sinks, Heights.WaterLevel), even);
        return Rivers.Trace(grid, flow, Land.Lakes.Rounded(filled), Fields.Discharge, Heights.WaterLevel, Water, Seed);
    }

    public LandFields Fields { get; }
    public ulong Seed { get; }
    public HeightSettings Heights { get; }
    public WaterSettings Water { get; }
    internal GroundSettings GroundNumbers { get; }
    public IReadOnlyList<Lake> Lakes { get; }
    /// <summary>
    /// Its rivers, traced when they are first asked for, as <see cref="At"/> does. On a large map they are long and take much memory. One
    /// whose rivers come from a <see cref="RiverNetwork"/> never needs them.
    /// </summary>
    public Rivers Rivers => rivers.Value;

    /// <summary>The land at a point. One outside gets what is at the border.</summary>
    public Ground At(double x, double z)
    {
        Ground land = WithoutRivers(x, z);
        return RiverAt(x, z) is NearRiver river ? Cut(land, river) : land;
    }

    /// <summary>
    /// The river whose channel, banks or quiet ground a point is in, if any. Near a lake or the sea its water has come down to theirs
    /// (<see cref="WaterSettings.LevelsOut"/>), which <see cref="Rivers"/> by itself doesn't know of.
    /// </summary>
    public NearRiver? RiverAt(double x, double z)
    {
        double radius = Fields.Grid.Radius;
        return Rivers.Nearest(Math.Clamp(x, -radius, radius), Math.Clamp(z, -radius, radius)) is not NearRiver river ? null
            : Water.LevelsOut > 0 ? Levelled(river, WithoutRivers(river.MiddleX, river.MiddleZ)) : river;
    }

    private NearRiver? RiverAt(double x, double z, ref Rivers.Square square, ref Cell middle)
    {
        double radius = Fields.Grid.Radius;
        return Rivers.Nearest(Math.Clamp(x, -radius, radius), Math.Clamp(z, -radius, radius), ref square) is not NearRiver river ? null
            : Water.LevelsOut > 0 ? Levelled(river, WithoutRivers(river.MiddleX, river.MiddleZ, ref middle)) : river;
    }

    /// <summary>
    /// A river with its water brought down to that of the lake or the sea it runs into. That goes by the land at its middle line. By the
    /// land at each point its water would lean where a steep shore runs slantwise.
    /// </summary>
    internal NearRiver Levelled(in NearRiver river, in Ground middle)
    {
        double still = Math.Max(Heights.WaterLevel, middle.LakeSurface);
        return river.Surface <= still || middle.Elevation >= still + Water.LevelsOut ? river
            : river with { Surface = still + (river.Surface - still) * LandNoise.Ease(0, Water.LevelsOut, middle.Elevation - still) };
    }

    /// <summary>The land at a point as it would be if no river had cut into it.</summary>
    public Ground WithoutRivers(double x, double z) => Smooth(x, z) with { LakeSurface = LakeAt(x, z)?.Level ?? double.NegativeInfinity };

    private Ground WithoutRivers(double x, double z, ref Cell cell)
    {
        Ground land = Smooth(x, z, ref cell);
        // All of a cell lies in the same lake's basin.
        if (!cell.KnowsLake) (cell.Lake, cell.KnowsLake) = (LakeAt(x, z), true);
        return land with { LakeSurface = cell.Lake?.Level ?? double.NegativeInfinity };
    }

    /// <summary>One node's land as it is, where <see cref="At"/> smooths it with its neighbours'. Rivers aren't in it. It is for a picture of the whole map.</summary>
    public Ground AtNode(int node) => new(Fields.Elevation[node], Fields.Temperature[node], Fields.Moisture[node], rock[node], uneven[node],
        LakeSurface: lakeAt.GetValueOrDefault(node)?.Level ?? double.NegativeInfinity);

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

    /// <summary>The land alone, without rivers and lakes.</summary>
    internal Ground Smooth(double x, double z)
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

    /// <summary>
    /// The same to the last digit, by somebody who asks about many points close together and keeps the cell they are in. For a single point
    /// it takes longer.
    /// </summary>
    internal Ground Smooth(double x, double z, ref Cell cell)
    {
        (int ix, int iz, double tx, double tz) = CellOf(x, z);
        if (!cell.Holds(ix, iz)) Gather(ix, iz, ref cell);
        Span<double> wx = stackalloc double[4], wz = stackalloc double[4];
        Spline(tx, wx);
        Spline(tz, wz);
        // Four of the five sums side by side, each in the order in which it always was: another order gives other last digits.
        Vector256<double> four = Vector256<double>.Zero;
        double rough = 0;
        for (int b = 0, k = 0; b < 4; b++)
            for (int a = 0; a < 4; a++, k++)
            {
                double w = wx[a] * wz[b];
                four += Vector256.Create(w) * cell.Four[k];
                rough += w * cell.Uneven[k];
            }
        return new(four[0], four[1], four[2], four[3], rough);
    }

    private void Gather(int ix, int iz, ref Cell cell)
    {
        (LandGrid grid, LandFields fields) = (Fields.Grid, Fields);
        for (int b = 0, k = 0; b < 4; b++)
            for (int a = 0; a < 4; a++, k++)
            {
                int i = Math.Clamp(iz - 1 + b, 0, grid.Segments) * grid.Side + Math.Clamp(ix - 1 + a, 0, grid.Segments);
                cell.Four[k] = Vector256.Create((double)fields.Elevation[i], fields.Temperature[i], fields.Moisture[i], rock[i]);
                cell.Uneven[k] = uneven[i];
            }
        cell.Hold(ix, iz);
    }

    /// <summary>What the sixteen nodes about one cell of the grid have, and the lake there.</summary>
    internal struct Cell
    {
        private int x, z;
        private bool held;
        internal Fours Four;
        internal Ones Uneven;
        internal bool KnowsLake;
        internal Lake? Lake;

        internal readonly bool Holds(int ix, int iz) => held && ix == x && iz == z;
        internal void Hold(int ix, int iz) => (x, z, held, KnowsLake) = (ix, iz, true, false);

        [InlineArray(16)] internal struct Fours { private Vector256<double> first; }
        [InlineArray(16)] internal struct Ones { private double first; }
    }

    /// <summary>
    /// Asks the map about many points close together. What it finds for one often holds for the next, and it answers the same as the map
    /// does by itself. It is for one thread.
    /// </summary>
    internal struct Near
    {
        private Cell here, middle;
        private Rivers.Square square;

        internal Ground WithoutRivers(LandMap map, double x, double z) => map.WithoutRivers(x, z, ref here);

        internal NearRiver? RiverAt(LandMap map, double x, double z) => map.RiverAt(x, z, ref square, ref middle);
    }

    /// <summary>The sixteen nodes about a point and how much each counts there, by a cubic B-spline.</summary>
    private void Weigh(double x, double z, Span<int> nodes, Span<double> weights)
    {
        LandGrid grid = Fields.Grid;
        (int ix, int iz, double tx, double tz) = CellOf(x, z);
        Span<double> wx = stackalloc double[4], wz = stackalloc double[4];
        Spline(tx, wx);
        Spline(tz, wz);
        for (int b = 0; b < 4; b++)
            for (int a = 0; a < 4; a++)
            {
                nodes[b * 4 + a] = Math.Clamp(iz - 1 + b, 0, grid.Segments) * grid.Side + Math.Clamp(ix - 1 + a, 0, grid.Segments);
                weights[b * 4 + a] = wx[a] * wz[b];
            }
    }

    /// <summary>The cell of the grid that a point is in, and how far across it the point is.</summary>
    private (int X, int Z, double AcrossX, double AcrossZ) CellOf(double x, double z)
    {
        if (!double.IsFinite(x) || !double.IsFinite(z)) throw new ArgumentOutOfRangeException(nameof(x), $"{x}, {z} is no place.");
        LandGrid grid = Fields.Grid;
        double gx = (Math.Clamp(x, -grid.Radius, grid.Radius) + grid.Radius) / grid.Spacing, gz = (Math.Clamp(z, -grid.Radius, grid.Radius) + grid.Radius) / grid.Spacing;
        int ix = Math.Min((int)gx, grid.Segments - 1), iz = Math.Min((int)gz, grid.Segments - 1);
        return (ix, iz, gx - ix, gz - iz);
    }

    private static void Spline(double t, Span<double> w)
    {
        double t2 = t * t, t3 = t2 * t, u = 1 - t;
        w[0] = u * u * u / 6;
        w[1] = (3 * t3 - 6 * t2 + 4) / 6;
        w[2] = (-3 * t3 + 3 * t2 + 3 * t + 1) / 6;
        w[3] = t3 / 6;
    }

    /// <summary>
    /// The lake whose basin a point lies in, if any: of those that one of the four nodes about it belongs to, the one with the highest
    /// level. The ground may stand above that.
    /// </summary>
    public Lake? LakeAt(double x, double z)
    {
        if (lakeAt.Count == 0) return null;
        LandGrid grid = Fields.Grid;
        double gx = (Math.Clamp(x, -grid.Radius, grid.Radius) + grid.Radius) / grid.Spacing, gz = (Math.Clamp(z, -grid.Radius, grid.Radius) + grid.Radius) / grid.Spacing;
        int corner = Math.Min((int)gz, grid.Segments - 1) * grid.Side + Math.Min((int)gx, grid.Segments - 1);
        Lake? highest = null;
        foreach (int node in (ReadOnlySpan<int>)[corner, corner + 1, corner + grid.Side, corner + grid.Side + 1])
            if (lakeAt.TryGetValue(node, out Lake? lake) && !(lake.Level <= highest?.Level)) highest = lake;
        return highest;
    }

    /// <summary>
    /// The land at a point with a river cut into it: a channel shaped like a parabola, low banks, and level ground beyond them.
    /// <see cref="At"/> does this by itself. It is for a game that has changed the land there first.
    /// </summary>
    public Ground Cut(Ground land, NearRiver river)
    {
        if (river.InChannel)
        {
            double across = river.Distance / river.HalfWidth;
            double bed = Math.Max(Heights.Lowest, river.Surface - river.Depth * (1 - across * across));
            double current = MiddleCurrent * (1 - across * across);
            land = land with { Elevation = Math.Min(land.Elevation, bed), Rock = 0, Uneven = 0 };
            // A river that dwindles leaves the sides of its bed dry, and in the end all of it.
            if (river.Full <= 0 || (river.Full < 1 && river.WaterSurface <= land.Elevation)) return land;
            return land with { RiverSurface = river.WaterSurface, Reach = river.Reach, FlowX = river.DownX * current, FlowZ = river.DownZ * current };
        }
        double bank = LandNoise.Ease(river.HalfWidth, river.HalfWidth + river.Bank, river.Distance);
        double quiet = LandNoise.Ease(river.HalfWidth + river.Bank, Water.Quiet(river.HalfWidth), river.Distance);
        double shore = river.Surface + Water.BankHeight;
        double height = shore + (land.Elevation - shore) * bank;
        // The land beside a river may dip below its water between two nodes. It is held up there, but not a sea's or a lake's bed.
        if (height < river.Surface && land.Elevation >= Heights.WaterLevel && double.IsNegativeInfinity(land.LakeSurface))
            height += (river.Surface - height) * (1 - quiet);
        // Its banks run out where it has come into a lake or the sea. They don't go on through the water.
        double under = Math.Max(Heights.WaterLevel, land.LakeSurface) - land.Elevation;
        if (Water.BanksRunOut > 0 && under > 0 && height > land.Elevation) height -= (height - land.Elevation) * LandNoise.Ease(0, Water.BanksRunOut, under);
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
