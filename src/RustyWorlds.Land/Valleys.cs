namespace RustyWorlds.Land;

/// <summary>How deep rivers cut below a large map's land, and how wide their valleys open. Catchments are in square kilometres.</summary>
public sealed record ValleySettings
{
    /// <summary>How much of what follows is done. With 0 rivers cut no deeper than the hills are high, and nothing opens the valleys.</summary>
    public double Share { get; init; } = 1;

    /// <summary>
    /// A river may cut down this share of the difference between the highest and the lowest land about it. That begins at the first
    /// catchment and is reached at the second.
    /// </summary>
    public double ReliefShare { get; init; } = 0.45;
    public double ReliefFrom { get; init; } = 2;
    public double ReliefInFull { get; init; } = 200;
    /// <summary>How many metres about it that land reaches.</summary>
    public double ReliefReach { get; init; } = 3000;

    /// <summary>In level land a river with this catchment cuts so many metres, and larger ones more, by this power.</summary>
    public double LevelDepth { get; init; } = 25;
    public double LevelCatchment { get; init; } = 1000;
    public double LevelPower { get; init; } = 0.4;
    public double Deepest { get; init; } = 900;

    /// <summary>How steep a valley's sides are, rise over run: gentle in level country, and steeper for each metre its hills are high.</summary>
    public double GentlestSide { get; init; } = 0.12;
    public double SidePerRough { get; init; } = 1.0 / 1200;
    public double SteepestSide { get; init; } = 0.5;
    /// <summary>The network's sides have this share of that, so that its rivers never lie on the sides that finer land gets.</summary>
    public double NetworkSide { get; init; } = 0.8;
    /// <summary>A river opens a valley from this catchment on.</summary>
    public double OpensFrom { get; init; } = 1;
}

public static class Valleys
{
    /// <summary>How far below the map's land a river may lie.</summary>
    /// <param name="relief">Metres between the highest and the lowest land about it.</param>
    public static double Depth(double relief, double catchment, ValleySettings s)
    {
        if (s.Share <= 0 || catchment <= 0) return 0;
        double share = LandNoise.Smooth(Math.Clamp(Math.Log(catchment / s.ReliefFrom) / Math.Log(s.ReliefInFull / s.ReliefFrom), 0, 1));
        double level = s.LevelDepth * Math.Pow(catchment / s.LevelCatchment, s.LevelPower);
        return s.Share * Math.Min(s.Deepest, (s.ReliefShare * Math.Max(0, relief) * share) + level);
    }

    /// <summary>How steep a valley's sides are where the hills are this many metres high.</summary>
    public static double Side(double rough, ValleySettings s) => Math.Clamp(s.GentlestSide + (rough * s.SidePerRough), s.GentlestSide, s.SteepestSide);

    /// <summary>
    /// How high land may stand so that every river lies in a valley and not in a slot: at each node the lowest that any river allows,
    /// whose surface it is there and from where the valley's side climbs. Infinity where no river reaches.
    /// </summary>
    /// <param name="river">The surface at each node with a river, and NaN at the others.</param>
    /// <param name="side">How steep a valley's side is at each node.</param>
    public static double[] Open(LandGrid grid, double[] river, double[] side)
    {
        int across = grid.Side;
        double straight = grid.Spacing, diagonal = straight * Math.Sqrt(2);
        double[] open = [.. river.Select(surface => double.IsNaN(surface) ? double.PositiveInfinity : surface)];

        void From(int i, int neighbour, double length)
        {
            double climbed = open[neighbour] + (0.5 * (side[i] + side[neighbour]) * length);
            if (climbed < open[i]) open[i] = climbed;
        }

        // Twice south-eastwards and back, each node from those already done. (A chamfer distance: Borgefors, 1986.)
        for (int round = 0; round < 2; round++)
        {
            for (int z = 0; z < across; z++)
                for (int x = 0; x < across; x++)
                {
                    int i = z * across + x;
                    if (x > 0) From(i, i - 1, straight);
                    if (z == 0) continue;
                    From(i, i - across, straight);
                    if (x > 0) From(i, i - across - 1, diagonal);
                    if (x < across - 1) From(i, i - across + 1, diagonal);
                }
            for (int z = across - 1; z >= 0; z--)
                for (int x = across - 1; x >= 0; x--)
                {
                    int i = z * across + x;
                    if (x < across - 1) From(i, i + 1, straight);
                    if (z == across - 1) continue;
                    From(i, i + across, straight);
                    if (x < across - 1) From(i, i + across + 1, diagonal);
                    if (x > 0) From(i, i + across - 1, diagonal);
                }
        }
        return open;
    }

    /// <summary>The difference between the highest and the lowest node in a square about each, <paramref name="reach"/> nodes to either side.</summary>
    public static double[] Relief(LandGrid grid, double[] height, int reach)
    {
        int side = grid.Side;
        double[] high = new double[grid.Count], low = new double[grid.Count];
        // Along the rows and then down the columns of what that gave.
        Parallel.For(0, side, z =>
        {
            Highest(height, high, z * side, 1, side, reach, 1);
            Highest(height, low, z * side, 1, side, reach, -1);
        });
        double[] highest = new double[grid.Count], lowest = new double[grid.Count];
        Parallel.For(0, side, x =>
        {
            Highest(high, highest, x, side, side, reach, 1);
            Highest(low, lowest, x, side, side, reach, -1);
        });
        for (int i = 0; i < grid.Count; i++) highest[i] -= lowest[i];
        return highest;
    }

    /// <summary>The highest value within reach of each place on a line, or the lowest with <paramref name="sign"/> -1.</summary>
    private static void Highest(double[] from, double[] to, int start, int step, int length, int reach, int sign)
    {
        // Places that may still be the highest for one further on, each lower than the one before it.
        int[] waiting = new int[length];
        int first = 0, end = 0, next = 0;
        for (int k = 0; k < length; k++)
        {
            for (; next < length && next <= k + reach; next++)
            {
                double value = from[start + next * step];
                while (end > first && sign * from[start + waiting[end - 1] * step] <= sign * value) end--;
                waiting[end++] = next;
            }
            while (waiting[first] < k - reach) first++;
            to[start + k * step] = from[start + waiting[first] * step];
        }
    }
}
