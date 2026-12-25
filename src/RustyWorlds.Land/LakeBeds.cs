namespace RustyWorlds.Land;

/// <summary>A lake that was dug, and what became of it.</summary>
/// <param name="X">About its middle.</param>
/// <param name="Lake">Null if no water stands there.</param>
/// <param name="Why">Why not, in a sentence. Empty if there is water.</param>
public sealed record DugLake(double X, double Z, Lake? Lake, string Why);

/// <summary>
/// Digs beds for lakes into heights that are in metres already. Make one before the first lake, dig, and call
/// <see cref="LandFields.Finish"/>. The water comes by itself, if it can: <see cref="Check"/> says which beds hold a lake and what
/// keeps the others from it.
/// </summary>
public sealed class LakeBeds
{
    // A basin is stretched one way by up to this much, and its shore waved by three and by five lobes, so that it is no crater.
    private const double MostStretch = 1.8, ThreeLobes = 0.22, FiveLobes = 0.12;
    // Its rim is looked for between these shares of its radius.
    private const double RimFrom = 0.9, RimTo = 1.15;
    private const ulong ShapeSalt = 0x9E3779B97F4A7C15UL;

    /// <param name="NotDug">Why nothing was dug, if so. Otherwise there are nodes.</param>
    private readonly record struct Bed(int Middle, int[] Nodes, string? NotDug = null);

    private readonly LandGrid grid;
    private readonly double[] height, rain, hardness;
    private readonly bool[] sea;
    private readonly HeightSettings heights;
    private readonly ulong seed;
    private readonly double lowest;
    // Where the water went before anything was dug.
    private readonly Flow flow;
    private readonly List<Bed> beds = [];
    // The nodes that further lakes keep away from, how high each node was that has been dug since, and all the digging in its order.
    private readonly List<int> taken = [];
    private readonly Dictionary<int, double> undug = [];
    private readonly List<(int Node, double To, int Bed)> digs = [];

    /// <param name="height">Metres. Digging changes this.</param>
    /// <param name="rain">What <see cref="Climate.Rainfall"/> makes of these heights.</param>
    /// <param name="lowest">
    /// No ground is dug lower than this. Without it that is the sea's level, because ground below it counts as sea and holds no lake.
    /// </param>
    public LakeBeds(Relief relief, double[] height, double[] rain, HeightSettings heights, ulong seed, double? lowest = null)
    {
        (grid, sea, hardness) = (relief.Grid, relief.Sea, relief.Hardness);
        (this.height, this.rain, this.heights, this.seed, this.lowest) = (height, rain, heights, seed, lowest ?? SeaLevel(heights.WaterLevel));
        flow = Flow.Route(grid, (double[])height.Clone(), Flow.Outlets(grid, height, heights.WaterLevel), rain);
    }

    /// <summary>
    /// Digs one lake at a place, on any slope: all within its outline is dug below the lowest point of its rim, deepest in the middle.
    /// The outline is an ellipse with a waved shore, turned by the seed and up to 1.8 times as long as it is wide.
    /// </summary>
    /// <param name="radius">Metres from the middle to the shore on the narrow side.</param>
    /// <param name="depth">Metres below the lowest point of the rim.</param>
    public void SinkAt(double x, double z, double radius, double depth) => Sink(grid.Nearest(x, z), radius, depth);

    /// <summary>
    /// Drowns valleys: where a river crosses hard rock, the valley above is dug out below the river's height there, which becomes the
    /// sill the lake spills over.
    /// </summary>
    /// <returns>How many it found a place for.</returns>
    public int DrownValleys(LakeSettings s)
    {
        double area = grid.NodeArea;
        int[] fromSea = StepsFromSea(grid, sea);
        List<int>?[] above = new List<int>[grid.Count];
        for (int i = 0; i < grid.Count; i++)
            if (flow.Receiver[i] >= 0) (above[flow.Receiver[i]] ??= []).Add(i);
        IEnumerable<int> sills = Enumerable.Range(0, grid.Count)
            .Where(i => !sea[i] && flow.Discharge[i] * area >= s.ValleyCatchment && height[i] >= s.ValleyLowest
                && hardness[i] >= s.ValleyHardness && fromSea[i] * grid.Spacing >= s.FromSea / 2)
            .OrderByDescending(i => hardness[i] * Math.Log10(flow.Discharge[i] * area)).ThenBy(i => i);
        int made = 0;
        foreach (int sill in sills)
        {
            if (made >= s.Valleys) break;
            if (!Apart(grid, taken, sill, s.Apart)) continue;
            // Up the river, always the way most water comes from.
            List<int> valley = [];
            for (int n = sill; valley.Count * grid.Spacing < s.ValleyLength && above[n] is { } up;)
            {
                n = up.MaxBy(i => flow.Discharge[i]);
                valley.Add(n);
            }
            if (valley.Count < 2) continue;
            Drown(valley, height[sill], s);
            taken.Add(sill);
            made++;
        }
        return made;
    }

    /// <summary>Sinks basins into dry country away from the sea and the rivers. Few of them fill, so most hold salt lakes.</summary>
    /// <returns>How many it found a place for.</returns>
    public int SinkBasins(LakeSettings s)
    {
        int[] fromSea = StepsFromSea(grid, sea);
        IEnumerable<int> dry = Enumerable.Range(0, grid.Count)
            .Where(i => !sea[i] && rain[i] <= s.BasinRain && fromSea[i] * grid.Spacing >= s.FromSea && flow.Discharge[i] * grid.NodeArea <= s.BasinCatchment)
            .OrderBy(i => rain[i]).ThenByDescending(i => fromSea[i]).ThenBy(i => i);
        int made = 0;
        foreach (int middle in dry)
        {
            if (made >= s.Basins) break;
            if (!Apart(grid, taken, middle, s.Apart)) continue;
            Sink(middle, s.BasinRadius, s.BasinDepth);
            made++;
        }
        return made;
    }

    /// <summary>What became of each lake that was dug, in the order they were dug.</summary>
    /// <param name="fields">What <see cref="LandFields.Finish"/> made of the heights.</param>
    public IReadOnlyList<DugLake> Check(LandFields fields, WaterSettings water)
    {
        IReadOnlyList<Lake> lakes = Lakes.Find(grid, fields.Elevation, fields.Discharge, fields.Temperature, fields.Sinks, heights.WaterLevel, water);
        double[] ground = [.. fields.Elevation.Select(v => (double)v)];
        HashSet<int> hollows = DeepEnough(ground, Filled(ground), water);
        int[] last = new int[grid.Count];
        foreach ((int node, _, int bed) in digs) last[node] = bed;
        return [.. beds.Select((bed, number) =>
        {
            // Where a later bed cut into this one, the water there is the later one's.
            HashSet<int> own = [.. bed.Nodes.Where(i => last[i] == number)];
            Lake? lake = lakes.FirstOrDefault(l => l.Nodes.Any(own.Contains));
            string why = lake is not null ? "" : bed.NotDug ?? (own.Overlaps(hollows) ? "So little water runs in that it dries up." : WhyNoHollow(bed, number, ground, water));
            return new DugLake(grid.X(bed.Middle), grid.Z(bed.Middle), lake, why);
        })];
    }

    /// <summary>
    /// Goes through the digging again, from this bed on. If it was no good by itself, no other is to blame. Otherwise it is the one
    /// after which its hollow is gone.
    /// </summary>
    private string WhyNoHollow(Bed bed, int number, double[] ground, WaterSettings water)
    {
        double[] then = (double[])ground.Clone();
        foreach ((int node, double height) in undug) then[node] = height;
        HashSet<int> own = [.. bed.Nodes];
        int next = 0;
        void DigUpTo(int until)
        {
            for (; next < digs.Count && digs[next].Bed <= until; next++)
            {
                then[digs[next].Node] = (float)digs[next].To;
                if (digs[next].Bed > number) own.Remove(digs[next].Node);
            }
        }

        DigUpTo(number);
        double below = heights.WaterLevel - own.Min(i => then[i]);
        if (below > 0) return FormattableString.Invariant($"Its bed lies {below:F1} m below the sea's level, so it counts as sea. Leave out `lowest`, or choose higher ground.");
        double[] filled = Filled(then);
        if (!own.Overlaps(DeepEnough(then, filled, water)))
        {
            string mend = own.Any(i => then[i] <= lowest) ? "It can't be dug deeper, so choose a place where the whole rim stands higher." : "Dig it deeper.";
            return FormattableString.Invariant($"Its hollow is only {own.Max(i => filled[i] - then[i]):F1} m deep up to where it would spill. LeastLakeDepth asks for {water.LeastLakeDepth:F1} m, so it was filled with ground. {mend}");
        }
        for (int later = number + 1; later < beds.Count; later++)
        {
            DigUpTo(later);
            if (own.Overlaps(DeepEnough(then, Filled(then), water))) continue;
            string does = own.Count == 0 ? "covers the last of its bed" : "cuts into it, so its water runs out there";
            return FormattableString.Invariant($"The lake dug later about {grid.X(beds[later].Middle):F0}, {grid.Z(beds[later].Middle):F0} {does}. Keep the two further apart.");
        }
        return "LandFields.Finish was told to leave no lakes, so its hollow was filled with ground.";
    }

    private double[] Filled(double[] ground)
    {
        double[] filled = (double[])ground.Clone();
        Flow.Fill(grid, filled, Flow.Outlets(grid, ground, heights.WaterLevel));
        return filled;
    }

    /// <summary>The nodes of all hollows that are deep enough for a lake.</summary>
    private HashSet<int> DeepEnough(double[] ground, double[] filled, WaterSettings water) =>
        [.. Lakes.Hollows(grid, ground, filled, water).SelectMany(hollow => hollow)];

    private void Sink(int middle, double radius, double depth)
    {
        ulong shape = seed ^ ShapeSalt;
        double stretch = 1 + ((MostStretch - 1) * LandNoise.Unit(shape, middle, 0));
        double turn = Math.PI * LandNoise.Unit(shape, middle, 1);
        double three = 2 * Math.PI * LandNoise.Unit(shape, middle, 2), five = 2 * Math.PI * LandNoise.Unit(shape, middle, 3);
        // How far out a point is: 0 in the middle, 1 on the shore.
        double Out(double x, double z)
        {
            double u = (x * Math.Cos(turn)) + (z * Math.Sin(turn)), v = (-x * Math.Sin(turn)) + (z * Math.Cos(turn));
            double r = Math.Sqrt((u * u / (stretch * stretch)) + (v * v)) / radius;
            double angle = Math.Atan2(v, u);
            return r / (1 + (ThreeLobes * Math.Sin((3 * angle) + three)) + (FiveLobes * Math.Sin((5 * angle) + five)));
        }

        int reach = Math.Max(1, (int)Math.Ceiling(radius * stretch * RimTo * (1 + ThreeLobes + FiveLobes) / grid.Spacing));
        double rim = double.MaxValue;
        List<(int Node, double Out)> inside = [];
        foreach ((int i, int dx, int dz) in Around(grid, middle, reach))
        {
            double r = Out(dx * grid.Spacing, dz * grid.Spacing);
            if (sea[i]) continue;
            if (r is >= RimFrom and <= RimTo) rim = Math.Min(rim, height[i]);
            if (r < 1) inside.Add((i, r));
        }
        taken.Add(middle);
        if (rim == double.MaxValue || inside.Count == 0)
        {
            beds.Add(new(middle, [], sea[middle] ? "The sea is there, so there was nothing to dig."
                : FormattableString.Invariant($"No rim was found on land, so nothing was dug. Points of the grid are {grid.Spacing:F0} m apart: a radius of {radius:F0} m may be too small, or the border too near.")));
            return;
        }
        foreach ((int i, double r) in inside) Dig(i, rim - 1 - (depth * (1 - (r * r))));
        beds.Add(new(middle, [.. inside.Select(n => n.Node)]));
    }

    /// <summary>Digs out a stretch of valley, deepest in the middle of its length and of its width.</summary>
    private void Drown(List<int> valley, double sill, LakeSettings s)
    {
        int reach = Math.Max(1, (int)Math.Ceiling(s.ValleyHalfWidth / grid.Spacing));
        HashSet<int> nodes = [];
        for (int k = 0; k < valley.Count; k++)
        {
            double along = Math.Sqrt(Math.Sin(Math.PI * (k + 1) / (valley.Count + 1)));
            foreach ((int i, int dx, int dz) in Around(grid, valley[k], reach))
            {
                double across = Math.Sqrt((dx * dx) + (dz * dz)) * grid.Spacing / s.ValleyHalfWidth;
                if (sea[i] || across >= 1 || height[i] > sill + s.ValleyRise) continue;
                Dig(i, sill - 1 - (s.ValleyDepth * along * (1 - (across * across))));
                nodes.Add(i);
            }
        }
        beds.Add(new(valley[valley.Count / 2], [.. nodes], nodes.Count > 0 ? null
            : FormattableString.Invariant($"The whole valley lies along the border or more than {s.ValleyRise:F0} m above its sill, which is all that ValleyRise allows, so nothing was dug.")));
    }

    /// <summary>The sea's level as it can be saved without ending up a hair below it, where ground would count as sea.</summary>
    private static double SeaLevel(double level) => (float)level < level ? MathF.BitIncrement((float)level) : level;

    /// <summary>Digs for the bed that is about to be added.</summary>
    private void Dig(int node, double to)
    {
        to = Math.Max(lowest, Math.Min(height[node], to));
        if (undug.TryAdd(node, height[node]) || to != height[node]) digs.Add((node, to, beds.Count));
        height[node] = to;
    }

    /// <summary>The nodes up to so many steps from one along both axes, without the border.</summary>
    private static IEnumerable<(int Node, int X, int Z)> Around(LandGrid grid, int middle, int reach)
    {
        int cx = middle % grid.Side, cz = middle / grid.Side;
        for (int dz = -reach; dz <= reach; dz++)
            for (int dx = -reach; dx <= reach; dx++)
            {
                int x = cx + dx, z = cz + dz;
                if (x > 0 && z > 0 && x < grid.Segments && z < grid.Segments) yield return (z * grid.Side + x, dx, dz);
            }
    }

    /// <summary>How many steps north, south, east or west each node is from the sea.</summary>
    private static int[] StepsFromSea(LandGrid grid, bool[] sea)
    {
        int[] steps = [.. Enumerable.Repeat(int.MaxValue, grid.Count)];
        Queue<int> open = new();
        for (int i = 0; i < grid.Count; i++)
            if (sea[i]) { steps[i] = 0; open.Enqueue(i); }
        while (open.TryDequeue(out int c))
            for (int k = 0; k < 4; k++)
            {
                int n = grid.Neighbour(c, k);
                if (n < 0 || steps[n] != int.MaxValue) continue;
                steps[n] = steps[c] + 1;
                open.Enqueue(n);
            }
        return steps;
    }

    private static bool Apart(LandGrid grid, List<int> taken, int node, double metres) =>
        taken.TrueForAll(t => Math.Sqrt(Math.Pow(grid.X(t) - grid.X(node), 2) + Math.Pow(grid.Z(t) - grid.Z(node), 2)) >= metres);
}
