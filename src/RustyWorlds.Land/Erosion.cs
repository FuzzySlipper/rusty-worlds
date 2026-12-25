namespace RustyWorlds.Land;

/// <summary>The numbers <see cref="Erosion"/> works with.</summary>
public sealed record ErosionSettings
{
    /// <summary>How fast rivers cut down.</summary>
    public double Cutting { get; init; } = 0.08;
    /// <summary>How much of that the hardest rock withstands, 0 to 1.</summary>
    public double HardRock { get; init; } = 0.8;
    /// <summary>
    /// How much of that is lost along great rivers, 0 to 1, so that they cut valleys through a hard range while its ridges stand. It
    /// begins at the first catchment and is reached at the second, in square kilometres.
    /// </summary>
    public double RiversSoften { get; init; }
    public double SoftensFrom { get; init; } = 30;
    public double SoftensInFull { get; init; } = 3000;
    /// <summary>How fast soil creeps downhill and rounds the slopes off. It has to stay below 0.125.</summary>
    public double Creep { get; init; } = 0.04;
    /// <summary>How much a filled hollow falls from node to node, in the erosion's own units.</summary>
    public double FillStep { get; init; } = 1e-4;
}

/// <summary>What wears the land down: rivers and creeping soil while it rises, and slides at the end.</summary>
public static class Erosion
{
    private const int ManyNodes = 65_536;

    /// <summary>
    /// Lets the land rise and rivers cut into it for so many steps. A river cuts faster the more water it carries and the steeper it
    /// falls, so great rivers end up nearly level and their headwaters steep, which makes branching valleys with ridges between them.
    /// (Stream power against uplift with the implicit solver of Braun and Willett, 2013, which is stable at any step.)
    /// </summary>
    /// <param name="rainfall">
    /// How much rain each node gets for the heights it is given: mountains that grow change the weather. It is asked at the start and
    /// then every <paramref name="rainEvery"/> steps.
    /// </param>
    /// <returns>Where the water runs in the end, and how much of it.</returns>
    public static Flow Evolve(Relief relief, Func<double[], double[]> rainfall, int steps, int rainEvery, ErosionSettings s)
    {
        LandGrid grid = relief.Grid;
        double[] h = relief.Height, hardness = relief.Hardness, uplift = relief.Uplift;
        bool[] outlet = relief.Outlet;
        double[] rain = rainfall(h), next = new double[grid.Count];
        Flow.Scratch scratch = new(grid);
        Flow flow = Flow.Route(grid, h, outlet, rain, s.FillStep);
        for (int step = 0; step < steps; step++)
        {
            if (step > 0 && step % rainEvery == 0) rain = rainfall(h);
            // From the outlets up, so that the node below already has its new height.
            foreach (int i in flow.Order)
            {
                if (outlet[i]) continue;
                double withstands = s.HardRock * hardness[i];
                if (s.RiversSoften > 0) withstands *= 1 - s.RiversSoften * Softened(flow.Discharge[i] * grid.NodeArea, s);
                double cutting = s.Cutting * (1 - withstands);
                double f = cutting * Math.Sqrt(flow.Discharge[i]) / flow.Distance[i];
                // Somewhere between the risen node and the one below it, and so never lower than that.
                h[i] = (h[i] + uplift[i] + f * h[flow.Receiver[i]]) / (1 + f);
            }
            Creep(grid, h, outlet, next, s.Creep);
            flow.Update(h, outlet, rain, s.FillStep, scratch);
        }
        return flow;
    }

    private static double Softened(double catchment, ErosionSettings s) =>
        LandNoise.Smooth(Math.Clamp(Math.Log(catchment / s.SoftensFrom) / Math.Log(s.SoftensInFull / s.SoftensFrom), 0, 1));

    /// <summary>
    /// Lets slopes steeper than <paramref name="steepest"/> (rise over run) slide, so that ridges become scree a person can climb.
    /// Heights are in metres.
    /// </summary>
    public static void Slide(LandGrid grid, double[] height, bool[] still, double steepest, int passes)
    {
        const double Share = 0.25;
        int[] offsets = grid.Offsets();
        double[] limits = [.. LandGrid.StepLengths.Select(length => steepest * grid.Spacing * length)];
        int side = grid.Side, segments = grid.Segments;
        for (int pass = 0; pass < passes; pass++)
        {
            bool moved = false;
            for (int i = 0; i < grid.Count; i++)
            {
                if (still[i]) continue;
                int x = i % side, z = i / side;
                bool interior = x > 0 && z > 0 && x < segments && z < segments;
                for (int k = 0; k < 8; k++)
                {
                    int n = interior ? i + offsets[k] : grid.Neighbour(i, k);
                    if (n < 0) continue;
                    double excess = height[i] - height[n] - limits[k];
                    if (excess <= 0) continue;
                    double amount = excess * Share;
                    height[i] -= amount;
                    if (!still[n]) height[n] += amount;
                    moved = true;
                }
            }
            if (!moved) break;
        }
    }

    /// <summary>Moves every node a little towards the mean of its neighbours, the nearer ones counting more.</summary>
    private static void Creep(LandGrid grid, double[] h, bool[] still, double[] next, double rate)
    {
        int[] offsets = grid.Offsets();
        double[] weights = [.. LandGrid.StepLengths.Select(length => 1 / length)];
        int side = grid.Side, segments = grid.Segments;

        void Row(int z)
        {
            bool between = z > 0 && z < segments;
            for (int x = 0; x < side; x++)
            {
                int i = z * side + x;
                if (still[i]) { next[i] = h[i]; continue; }
                bool interior = between && x > 0 && x < segments;
                double sum = 0, weight = 0;
                for (int k = 0; k < 8; k++)
                {
                    int n = interior ? i + offsets[k] : grid.Neighbour(i, k);
                    if (n < 0) continue;
                    sum += weights[k] * (h[n] - h[i]);
                    weight += weights[k];
                }
                next[i] = h[i] + rate * sum / weight * 4;
            }
        }

        if (grid.Count >= ManyNodes) Parallel.For(0, side, Row);
        else for (int z = 0; z < side; z++) Row(z);
        next.CopyTo(h, 0);
    }
}
