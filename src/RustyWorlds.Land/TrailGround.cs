namespace RustyWorlds.Land;

/// <summary>What a trail goes over or through to get to the other side of a river.</summary>
public enum TrailCrossing : byte { None, Stream, Ford, Wade, Bridge }

/// <summary>
/// The ground that trails are laid on: a few arrays with one value for each node of a grid. <see cref="Of"/> fills them from the rivers of
/// a map. A game can change them before the first trail, or fill them itself.
/// </summary>
/// <param name="grid">Its border is closed.</param>
/// <param name="height">In metres.</param>
public sealed class TrailGround(LandGrid grid, float[] height)
{
    public LandGrid Grid => grid;
    public float[] Height => height;
    /// <summary>Where no trail may go.</summary>
    public bool[] Closed { get; } = [.. Enumerable.Range(0, grid.Count).Select(grid.IsEdge)];
    /// <summary>What a step to a node crosses, and what that costs.</summary>
    public TrailCrossing[] Crossing { get; } = new TrailCrossing[grid.Count];
    public float[] CrossingCost { get; } = new float[grid.Count];
    /// <summary>What else a step to a node costs, such as the way down into a gorge, or null for nothing anywhere.</summary>
    public float[]? Harder { get; set; }

    /// <summary>The ground of a large map. The sea and the lakes are closed, and so is a boat's river away from the bridges.</summary>
    /// <param name="bridges">The places that have bridges.</param>
    /// <param name="closed">Whether a node is closed for a reason of the game's. It is asked by several threads at once, as is the next.</param>
    /// <param name="harder">What a step to a node costs besides its length, its slope and its river.</param>
    public static TrailGround Of(Waterways water, TrailSettings settings, IReadOnlyList<(double X, double Z)> bridges, Func<int, bool>? closed = null, Func<int, double>? harder = null)
    {
        LandGrid grid = water.Grid;
        LandMap map = water.Rivers.Map;
        TrailGround ground = new(grid, water.Rivers.Elevation);
        float[] height = ground.Height;
        if (harder is not null) ground.Harder = new float[grid.Count];
        Parallel.For(0, grid.Count, i =>
        {
            ground.Closed[i] |= height[i] < map.Heights.WaterLevel + settings.AboveSea || closed?.Invoke(i) == true
                || map.LakeAt(grid.X(i), grid.Z(i)) is Lake lake && height[i] < lake.Level;
            if (harder is not null) ground.Harder![i] = (float)harder(i);
        });
        foreach (Reach reach in water.Reaches)
        {
            if (reach.Flow < settings.StreamFrom) continue;
            for (int k = 0; k < reach.Nodes.Length; k++)
            {
                int node = reach.Nodes[k];
                if (ground.Closed[node]) continue;
                (TrailCrossing kind, double cost) = reach.Class switch
                {
                    Navigability.None => (TrailCrossing.Stream, settings.Stream),
                    Navigability.Canoe => water.CanFord(reach, k) ? (TrailCrossing.Ford, settings.Ford) : (TrailCrossing.Wade, settings.Wade),
                    _ => (TrailCrossing.Bridge, settings.Bridge),
                };
                if (kind == TrailCrossing.Bridge && !HasBridge(node)) ground.Closed[node] = true;
                // Where two rivers share a node, the harder one counts. One that costs nothing is still crossed.
                else if (ground.Crossing[node] == TrailCrossing.None || cost > ground.CrossingCost[node]) (ground.Crossing[node], ground.CrossingCost[node]) = (kind, (float)cost);
            }
        }
        return ground;

        bool HasBridge(int node)
        {
            (double x, double z) = (grid.X(node), grid.Z(node));
            foreach ((double bx, double bz) in bridges)
                if ((bx - x) * (bx - x) + (bz - z) * (bz - z) <= settings.BridgeReach * settings.BridgeReach) return true;
            return false;
        }
    }

    /// <summary>What a step from a node to its neighbour crosses. A step across a corner can slip between two nodes of a river, and then goes over the easier of them.</summary>
    public TrailCrossing CrossingOf(int from, int to)
    {
        if (Crossing[to] != TrailCrossing.None) return Crossing[to];
        (int one, int other) = Beside(from, to);
        if (one < 0 || Crossing[one] == TrailCrossing.None || Crossing[other] == TrailCrossing.None) return TrailCrossing.None;
        return CrossingCost[one] <= CrossingCost[other] ? Crossing[one] : Crossing[other];
    }

    /// <summary>How many rivers a way crosses, by how. One that is several nodes wide counts once.</summary>
    public (int Streams, int Fords, int Wades, int Bridges) CrossingsOf(IReadOnlyList<int> nodes)
    {
        Span<int> count = stackalloc int[5];
        TrailCrossing last = TrailCrossing.None;
        for (int i = 1; i < nodes.Count; i++)
        {
            TrailCrossing here = CrossingOf(nodes[i - 1], nodes[i]);
            if (here != last) count[(int)here]++;
            last = here;
        }
        return (count[(int)TrailCrossing.Stream], count[(int)TrailCrossing.Ford], count[(int)TrailCrossing.Wade], count[(int)TrailCrossing.Bridge]);
    }

    /// <summary>What a step costs, or infinity where it can't be taken.</summary>
    /// <param name="direction">One of the eight of <see cref="LandGrid.Neighbour"/>, from a node that is not on the border.</param>
    internal double Step(int from, int to, int direction, TrailSettings s)
    {
        if (Closed[to]) return double.PositiveInfinity;
        double length = LandGrid.StepLengths[direction] * grid.Spacing;
        double gradient = Math.Abs(height[to] - height[from]) / length;
        if (gradient > s.Steepest) return double.PositiveInfinity;
        double steep = gradient / s.DoubleAt;
        double cost = length * (1 + steep * steep) + CrossingCost[to];
        if (direction >= 4)
        {
            // Across a corner it slips between two nodes. If both are a river, it crosses that, and it can't slip past one that is closed.
            (int one, int other) = Beside(from, to);
            if (Wet(one) && Wet(other))
            {
                if (Closed[one] || Closed[other]) return double.PositiveInfinity;
                cost += Math.Min(CrossingCost[one], CrossingCost[other]);
            }
        }
        if (Harder is not null && Harder[to] > 0) cost += Harder[to];
        return cost;

        bool Wet(int node) => Closed[node] || Crossing[node] != TrailCrossing.None;
    }

    /// <summary>The two nodes that a step across a corner slips between, or -1 for a step along the grid.</summary>
    private (int, int) Beside(int from, int to)
    {
        int dx = to % grid.Side - from % grid.Side, dz = to / grid.Side - from / grid.Side;
        return dx == 0 || dz == 0 ? (-1, -1) : (from + dx, from + dz * grid.Side);
    }
}
