namespace RustyWorlds.Land;

/// <summary>A point on the middle line of a river, in metres. The surface never rises downstream.</summary>
/// <param name="Wet">1 where the river runs, 0 where its bed is dry, and between them on the way from one to the other.</param>
public readonly record struct RiverPoint(double X, double Z, double Surface, double HalfWidth, double Depth, double Wet = 1);

/// <summary>The river nearest a point.</summary>
/// <param name="Reach">Its place in <see cref="Rivers.Reaches"/>, or the number it was given.</param>
/// <param name="Distance">Metres from its middle line.</param>
/// <param name="Surface">How high the water stands in a full bed.</param>
/// <param name="DownX">With <paramref name="DownZ"/>, the way it runs, one long.</param>
/// <param name="Full">How much of the bed's depth the water fills, 0 to 1.</param>
public readonly record struct NearRiver(int Reach, double Distance, double Surface, double HalfWidth, double Depth, double Bank, double DownX, double DownZ, double Full = 1)
{
    /// <summary>The point of its middle line that is nearest.</summary>
    public double MiddleX { get; init; }
    public double MiddleZ { get; init; }

    public bool InChannel => Distance < HalfWidth;
    /// <summary>How high the water stands, for a bed that isn't dry.</summary>
    public double WaterSurface => Surface - Depth * (1 - Full);
}

/// <summary>
/// Rivers as winding lines and not as steps from node to node. Each reach runs from a spring or a confluence to the next confluence,
/// a lake without an outflow or the sea, and winds more the wider and the flatter it is, but not at its ends, where it has to meet others.
/// </summary>
public sealed class Rivers
{
    // Squares of this many metres that say which stretches of river come near them.
    private const double SquareSide = 32;
    /// <summary>
    /// A river dwindles between a node where it runs and one where it is dry. It fills its bed down to the first <see cref="RiverPoint.Wet"/>,
    /// and from the second on nothing is left.
    /// </summary>
    public const double StillFull = 0.9, RunsOut = 0.5;
    private readonly RiverPoint[][] reaches;
    private readonly int[]? numbers;
    private readonly WaterSettings water;
    private readonly (int Reach, int Point)[] near;
    private readonly Dictionary<(int X, int Z), (int Start, int Count)> squares;

    /// <summary>Rivers from lines a game has, for example some of its own beside those of <see cref="Trace"/>.</summary>
    /// <param name="numbers">What <see cref="NearRiver.Reach"/> calls each, if not by its place.</param>
    public Rivers(IEnumerable<RiverPoint[]> lines, WaterSettings water, int[]? numbers = null)
    {
        (reaches, this.water, this.numbers) = ([.. lines], water, numbers);
        Dictionary<(int, int), List<(int, int)>> lists = [];
        for (int r = 0; r < reaches.Length; r++)
            for (int p = 0; p + 1 < reaches[r].Length; p++)
            {
                RiverPoint a = reaches[r][p], b = reaches[r][p + 1];
                double reach = water.Quiet(Math.Max(a.HalfWidth, b.HalfWidth));
                for (int z = SquareOf(Math.Min(a.Z, b.Z) - reach); z <= SquareOf(Math.Max(a.Z, b.Z) + reach); z++)
                    for (int x = SquareOf(Math.Min(a.X, b.X) - reach); x <= SquareOf(Math.Max(a.X, b.X) + reach); x++)
                    {
                        if (!lists.TryGetValue((x, z), out List<(int, int)>? list)) lists[(x, z)] = list = [];
                        list.Add((r, p));
                    }
            }
        List<(int, int)> all = [];
        squares = new(lists.Count);
        foreach (((int, int) square, List<(int, int)> list) in lists)
        {
            squares[square] = (all.Count, list.Count);
            all.AddRange(list);
        }
        near = [.. all];
    }

    public IReadOnlyList<RiverPoint[]> Reaches => reaches;

    /// <summary>The rivers of finished land, each reach already winding.</summary>
    /// <param name="flow">Where the water of the filled heights goes.</param>
    /// <param name="filled">Those heights.</param>
    /// <param name="discharge">The saved discharge.</param>
    public static Rivers Trace(LandGrid grid, Flow flow, float[] filled, float[] discharge, double waterLevel, WaterSettings water, ulong seed) =>
        new(Paths(grid, flow, filled, discharge, waterLevel, water).Select((path, number) =>
            RiverLine.Wind(grid.Spacing, Points(grid, path, filled, discharge, waterLevel, water), water, seed, number)), water);

    /// <summary>A reach from node to node, before it winds.</summary>
    /// <param name="dry">The nodes where its bed has no water.</param>
    public static RiverPoint[] Points(LandGrid grid, int[] path, float[] filled, float[] discharge, double waterLevel, WaterSettings water, bool[]? dry = null) =>
    [
        .. path.Select(i =>
        {
            double running = water.FlowFrom(Catchment(grid, discharge[i]));
            return new RiverPoint(grid.X(i), grid.Z(i), Math.Max(waterLevel, filled[i]), water.HalfWidth(running), water.Depth(running), dry is not null && dry[i] ? 0 : 1);
        }),
    ];

    /// <summary>Square kilometres with rain 1 that would give this discharge.</summary>
    public static double Catchment(LandGrid grid, double discharge) => discharge * grid.Spacing * grid.Spacing / 1e6;

    /// <summary>The nodes of each reach from its top down. Their order gives each its number, and that its bends.</summary>
    public static List<int[]> Paths(LandGrid grid, Flow flow, float[] filled, float[] discharge, double waterLevel, WaterSettings water)
    {
        bool[] river = new bool[grid.Count];
        int[] inflows = new int[grid.Count];
        for (int i = 0; i < grid.Count; i++) river[i] = filled[i] >= waterLevel && Catchment(grid, discharge[i]) >= water.RiverFrom;
        for (int i = 0; i < grid.Count; i++)
            if (river[i] && flow.Receiver[i] != Flow.Leaves) inflows[flow.Receiver[i]]++;

        List<int[]> paths = [];
        for (int n = grid.Count - 1; n >= 0; n--)
        {
            int start = flow.Order[n];
            if (!river[start] || inflows[start] == 1) continue;
            List<int> path = [start];
            for (int i = flow.Receiver[start]; i != Flow.Leaves; i = flow.Receiver[i])
            {
                path.Add(i);
                if (!river[i] || inflows[i] != 1) break;
            }
            if (path.Count >= 2) paths.Add([.. path]);
        }
        return paths;
    }

    /// <summary>The river whose channel, banks or quiet ground a point is in, if any: where several meet, the one it is deepest inside.</summary>
    public NearRiver? Nearest(double x, double z)
    {
        Square square = default;
        return Nearest(x, z, ref square);
    }

    /// <summary>The square that was asked about last, and where its stretches are.</summary>
    internal struct Square
    {
        internal bool Known;
        internal int X, Z, Start, Count;
    }

    /// <summary>The same, by somebody who asks about many points close together.</summary>
    internal NearRiver? Nearest(double x, double z, ref Square last)
    {
        (int sx, int sz) = (SquareOf(x), SquareOf(z));
        if (!last.Known || last.X != sx || last.Z != sz)
            last = squares.TryGetValue((sx, sz), out (int Start, int Count) found) ? new() { Known = true, X = sx, Z = sz, Start = found.Start, Count = found.Count } : new() { Known = true, X = sx, Z = sz };
        if (last.Count == 0) return null;
        NearRiver? best = null;
        double least = double.MaxValue;
        foreach ((int r, int p) in near.AsSpan(last.Start, last.Count))
        {
            RiverPoint a = reaches[r][p], b = reaches[r][p + 1];
            (double t, double distance, double length) = Off(a, b, x, z);
            double halfWidth = a.HalfWidth + (b.HalfWidth - a.HalfWidth) * t, bank = water.Bank(halfWidth);
            double outside = (distance - halfWidth) / bank;
            if (distance >= water.Quiet(halfWidth) || outside >= least) continue;
            least = outside;
            // Downstream is where the surface falls. Where it is level, the line itself runs downstream.
            double way = b.Surface > a.Surface ? -1 : 1;
            (double downX, double downZ) = length > 0 ? (way * (b.X - a.X) / length, way * (b.Z - a.Z) / length) : (0, 0);
            best = new(numbers is null ? r : numbers[r], distance, a.Surface + (b.Surface - a.Surface) * t, halfWidth, a.Depth + (b.Depth - a.Depth) * t, bank, downX, downZ,
                Full(a.Wet + (b.Wet - a.Wet) * t)) { MiddleX = a.X + (b.X - a.X) * t, MiddleZ = a.Z + (b.Z - a.Z) * t };
        }
        return best;
    }

    /// <summary>
    /// How far the nearest middle line is from a point, up to <paramref name="radius"/> metres, and its surface there. Unlike
    /// <see cref="Nearest(double, double)"/> it finds a brook as far off as a great river.
    /// </summary>
    public (double Distance, double Surface)? Closest(double x, double z, double radius)
    {
        (double Distance, double Surface)? best = null;
        for (int sz = SquareOf(z - radius); sz <= SquareOf(z + radius); sz++)
            for (int sx = SquareOf(x - radius); sx <= SquareOf(x + radius); sx++)
            {
                if (!squares.TryGetValue((sx, sz), out (int Start, int Count) found)) continue;
                foreach ((int r, int p) in near.AsSpan(found.Start, found.Count))
                {
                    RiverPoint a = reaches[r][p], b = reaches[r][p + 1];
                    (double t, double distance, _) = Off(a, b, x, z);
                    if (distance <= radius && !(distance >= best?.Distance)) best = (distance, a.Surface + (b.Surface - a.Surface) * t);
                }
            }
        return best;
    }

    /// <summary>How far along a stretch the nearest point to a place is, 0 to 1, how far off that is, and how long the stretch is.</summary>
    private static (double Along, double Distance, double Length) Off(RiverPoint a, RiverPoint b, double x, double z)
    {
        double dx = b.X - a.X, dz = b.Z - a.Z, squared = dx * dx + dz * dz;
        double t = squared > 0 ? Math.Clamp(((x - a.X) * dx + (z - a.Z) * dz) / squared, 0, 1) : 0;
        double ox = x - a.X - dx * t, oz = z - a.Z - dz * t;
        return (t, Math.Sqrt(ox * ox + oz * oz), Math.Sqrt(squared));
    }

    private static double Full(double wet) => wet >= StillFull ? 1 : wet <= RunsOut ? 0 : LandNoise.Smooth((wet - RunsOut) / (StillFull - RunsOut));

    private static int SquareOf(double v) => (int)Math.Floor(v / SquareSide);
}

/// <summary>Turns a path from node to node into a river's winding line.</summary>
public static class RiverLine
{
    // The line gets a point every so many metres.
    private const double Step = 6;
    // Any river strays a little, over this many metres and by this share of a grid step, less where it is steep.
    private const double StrayLength = 300, Stray = 0.45, SteepStray = 0.6;
    // Bends reach no further than this share of a grid step, and begin over so many metres from the ends.
    private const double MostBend = 0.33, EndMetres = 90;
    private const double Swing = 2.2;
    private const ulong BendSalt = 0x8CB92BA72F3D8DD7UL;

    /// <param name="spacing">Metres between the nodes the path was made from.</param>
    /// <param name="number">Which river it is: with the seed, this decides its bends.</param>
    public static RiverPoint[] Wind(double spacing, IReadOnlyList<RiverPoint> path, WaterSettings water, ulong seed, int number)
    {
        if (path.Count == 0) return [];
        List<RiverPoint> smooth = [.. path];
        for (int pass = 0; pass < 3; pass++) smooth = CutCorners(smooth);
        List<RiverPoint> line = Even(smooth);
        double[] along = new double[line.Count];
        for (int k = 1; k < line.Count; k++) along[k] = along[k - 1] + Length(line[k - 1], line[k]);
        double length = along[^1], slope = length > 0 ? (line[0].Surface - line[^1].Surface) / length : 0;
        double calm = 1 - ((1 - water.StraightMeander) * LandNoise.Ease(water.MeanderSlope, water.StraightSlope, slope));
        double stray = Stray * spacing * Math.Max(calm, SteepStray);
        ulong bends = seed ^ BendSalt ^ ((ulong)number * LandNoise.Spread);
        RiverPoint[] wound = new RiverPoint[line.Count];
        for (int k = 0; k < line.Count; k++)
        {
            RiverPoint p = line[k], before = line[Math.Max(0, k - 1)], after = line[Math.Min(line.Count - 1, k + 1)];
            double tx = after.X - before.X, tz = after.Z - before.Z, tl = Math.Sqrt((tx * tx) + (tz * tz));
            if (tl == 0) { wound[k] = p; continue; }
            double bendLength = Math.Max(water.LeastMeanderLength, water.MeanderLength * p.HalfWidth);
            double bend = Math.Min(water.Meander * p.HalfWidth, MostBend * spacing) * calm;
            double ends = LandNoise.Smooth(Math.Clamp(Math.Min(along[k], length - along[k]) / Math.Min(EndMetres, length / 4), 0, 1));
            double aside = ends * ((bend * Swung(bends, along[k] / bendLength, 0.5)) + (stray * Swung(bends, along[k] / StrayLength, 3.5)));
            wound[k] = p with { X = p.X - (tz / tl * aside), Z = p.Z + (tx / tl * aside) };
        }
        return wound;
    }

    private static double Swung(ulong seed, double x, double z) => Math.Clamp(LandNoise.Gradient(seed, x, z) * Swing, -1, 1);

    /// <summary>Replaces each corner by two points a quarter of the way to its neighbours (Chaikin, 1974).</summary>
    private static List<RiverPoint> CutCorners(List<RiverPoint> points)
    {
        if (points.Count < 3) return points;
        List<RiverPoint> cut = [points[0]];
        for (int k = 0; k + 1 < points.Count; k++)
        {
            cut.Add(Mix(points[k], points[k + 1], 0.25));
            cut.Add(Mix(points[k], points[k + 1], 0.75));
        }
        cut.Add(points[^1]);
        return cut;
    }

    private static List<RiverPoint> Even(List<RiverPoint> points)
    {
        List<RiverPoint> even = [points[0]];
        double carried = 0;
        for (int k = 0; k + 1 < points.Count; k++)
        {
            double length = Length(points[k], points[k + 1]), at = Step - carried;
            for (; at < length; at += Step) even.Add(Mix(points[k], points[k + 1], at / length));
            carried = length - (at - Step);
        }
        if (even[^1] != points[^1]) even.Add(points[^1]);
        return even;
    }

    private static double Length(RiverPoint a, RiverPoint b)
    {
        double x = b.X - a.X, z = b.Z - a.Z;
        return Math.Sqrt(x * x + z * z);
    }

    private static RiverPoint Mix(RiverPoint a, RiverPoint b, double t) => new(a.X + ((b.X - a.X) * t), a.Z + ((b.Z - a.Z) * t),
        a.Surface + ((b.Surface - a.Surface) * t), a.HalfWidth + ((b.HalfWidth - a.HalfWidth) * t), a.Depth + ((b.Depth - a.Depth) * t), a.Wet + ((b.Wet - a.Wet) * t));
}
