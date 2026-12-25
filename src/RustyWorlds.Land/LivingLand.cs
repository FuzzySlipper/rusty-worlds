namespace RustyWorlds.Land;

/// <summary>What people want of the land they live on.</summary>
public sealed record LivingLandSettings
{
    /// <summary>It lies at least so many metres above the sea.</summary>
    public double AboveSea { get; init; } = 1;
    /// <summary>
    /// Whether people may live where a lake is, as if it weren't there. Leave it off for new land. It is for a world whose places were
    /// chosen without a thought for lakes, and which have to stay where they are.
    /// </summary>
    public bool InLakes { get; init; }
    /// <summary>Nobody lives higher than this. Over the share of it below, there are fewer and fewer.</summary>
    public double Highest { get; init; } = 1400;
    public double HighEases { get; init; } = 0.25;
    /// <summary>It is flat up to the first gradient, and too steep from the second.</summary>
    public double Flat { get; init; } = 0.02;
    public double Steep { get; init; } = 0.12;
    /// <summary>Too dry at the first moisture, and as good as any from the second, both 0 to 1.</summary>
    public double Dry { get; init; } = 0.12;
    public double Moist { get; init; } = 0.4;
    /// <summary>Too cold at the first temperature, and as good as any from the second, both 0 to 1.</summary>
    public double Frozen { get; init; } = 0.12;
    public double Mild { get; init; } = 0.3;
    /// <summary>A river for boats is near up to the first distance, and far from the second, where this share of the land's worth is left.</summary>
    public double NearRiver { get; init; } = 3_000;
    public double FarFromRiver { get; init; } = 25_000;
    public double FarShare { get; init; } = 0.25;
    /// <summary>The distance to a river is measured in squares so many metres wide.</summary>
    public double RiverSquare { get; init; } = 2_000;
}

/// <summary>
/// How good a large land is to live on. The answer is for a node of its rivers' grid (<see cref="Waterways.Grid"/>) and goes from 0,
/// where nobody would live, to 1. A game multiplies its own reasons with it, such as where its people came ashore.
/// </summary>
public sealed class LivingLand
{
    private readonly Waterways water;
    private readonly LivingLandSettings s;
    private readonly Func<double, double, (double Temperature, double Moisture)> climate;
    private readonly LandGrid grid;
    private readonly float[] height;
    private readonly double seaLevel;
    private readonly int squares;
    private readonly float[] toRiver;

    /// <param name="climate">How warm and how damp a place is, 0 to 1, or null for what the map says.</param>
    public LivingLand(Waterways water, LivingLandSettings settings, Func<double, double, (double Temperature, double Moisture)>? climate = null)
    {
        (this.water, s, grid, height) = (water, settings, water.Grid, water.Rivers.Elevation);
        LandMap map = water.Rivers.Map;
        seaLevel = map.Heights.WaterLevel;
        this.climate = climate ?? OfTheMap;
        squares = (int)Math.Ceiling(2 * grid.Radius / s.RiverSquare) + 1;
        toRiver = ToRivers();

        (double, double) OfTheMap(double x, double z)
        {
            Ground land = map.WithoutRivers(x, z);
            return (land.Temperature, land.Moisture);
        }
    }

    /// <summary>Whether a node is land and stays dry when the rivers are high. With <see cref="LivingLandSettings.InLakes"/>, a lake's bed counts as dry.</summary>
    public bool IsDry(int node) => height[node] >= seaLevel + s.AboveSea && !water.OnFloodPlain(node)
        && (s.InLakes || !(water.Rivers.Map.LakeAt(grid.X(node), grid.Z(node)) is Lake lake && height[node] < lake.Level));

    /// <summary>How good a node is to live on.</summary>
    public double At(int node)
    {
        if (!IsDry(node)) return 0;
        double low = 1 - LandNoise.Ease(s.Highest * (1 - s.HighEases), s.Highest, height[node]);
        if (low <= 0) return 0;
        (double x, double z) = (grid.X(node), grid.Z(node));
        (double temperature, double moisture) = climate(x, z);
        double flat = 1 - LandNoise.Ease(s.Flat, s.Steep, Gradient(node));
        double moist = LandNoise.Ease(s.Dry, s.Moist, moisture);
        double warm = LandNoise.Ease(s.Frozen, s.Mild, temperature);
        double near = 1 - (1 - s.FarShare) * LandNoise.Ease(s.NearRiver, s.FarFromRiver, ToRiver(x, z));
        return low * flat * moist * warm * near;
    }

    /// <summary>The steepest way from a node to one of its neighbours, up or down.</summary>
    public double Gradient(int node)
    {
        double steepest = 0;
        for (int k = 0; k < 8; k++)
            if (grid.Neighbour(node, k) is int beside and >= 0)
                steepest = Math.Max(steepest, Math.Abs(height[beside] - (double)height[node]) / (grid.Spacing * LandGrid.StepLengths[k]));
        return steepest;
    }

    /// <summary>How many metres a place is from the nearest river that a canoe can use, to about the size of a square.</summary>
    public double ToRiver(double x, double z) => toRiver[Square(z) * squares + Square(x)];

    /// <summary>How well a harbour is sheltered, from 0 on the open sea to 1.</summary>
    /// <param name="node">A node in the sea, such as <see cref="Reach.SeaNode"/>.</param>
    /// <param name="openSea">Water so many metres wide is as rough as any.</param>
    public double Shelter(int node, double openSea = 40_000, int bearings = 32)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(node);
        LandMap map = water.Rivers.Map;
        double open = 0;
        for (int b = 0; b < bearings; b++)
        {
            double angle = 2 * Math.PI * b / bearings, dx = Math.Cos(angle), dz = Math.Sin(angle), metres = grid.Spacing;
            for (; metres <= openSea; metres += grid.Spacing)
            {
                double x = grid.X(node) + dx * metres, z = grid.Z(node) + dz * metres;
                if (Math.Abs(x) > grid.Radius || Math.Abs(z) > grid.Radius) { metres = openSea; break; }
                // By the map, because the rivers' grid has hills of its own that would stand in the sea.
                if (map.WithoutRivers(x, z).Elevation >= seaLevel) break;
            }
            open += Math.Min(metres, openSea);
        }
        return 1 - open / bearings / openSea;
    }

    /// <summary>Which share of the land about a node is flat enough to build on.</summary>
    /// <param name="within">How many nodes away it still counts.</param>
    public double FlatShare(int node, double gradient = 0.03, int within = 8)
    {
        int cx = node % grid.Side, cz = node / grid.Side, land = 0, flat = 0;
        int[] beside = grid.Offsets();
        for (int dz = -within; dz <= within; dz++)
            for (int dx = -within; dx <= within; dx++)
            {
                int x = cx + dx, z = cz + dz;
                if (x <= 0 || z <= 0 || x >= grid.Segments || z >= grid.Segments || dx * dx + dz * dz > within * within) continue;
                int i = z * grid.Side + x;
                if (height[i] < seaLevel) continue;
                land++;
                // The diagonal ones count as if they were as near as the others.
                double most = beside.Max(o => Math.Abs(height[i + o] - height[i]));
                if (most / grid.Spacing <= gradient) flat++;
            }
        return land == 0 ? 0 : flat / (double)land;
    }

    private int Square(double metres) => Math.Clamp((int)((metres + grid.Radius) / s.RiverSquare), 0, squares - 1);

    // Two sweeps over the squares, there and back, each square asking those that the sweep has passed.
    private float[] ToRivers()
    {
        float[] distance = new float[squares * squares];
        Array.Fill(distance, float.MaxValue);
        foreach (Reach reach in water.Reaches)
            if (reach.Class >= Navigability.Canoe)
                foreach (int node in reach.Nodes) distance[Square(grid.Z(node)) * squares + Square(grid.X(node))] = 0;

        float straight = (float)s.RiverSquare, diagonal = (float)(s.RiverSquare * Math.Sqrt(2));
        for (int z = 0; z < squares; z++)
            for (int x = 0; x < squares; x++) From(x, z, -1);
        for (int z = squares - 1; z >= 0; z--)
            for (int x = squares - 1; x >= 0; x--) From(x, z, 1);
        return distance;

        void From(int x, int z, int back)
        {
            float least = distance[z * squares + x];
            least = Math.Min(least, At(x + back, z) + straight);
            least = Math.Min(least, At(x, z + back) + straight);
            least = Math.Min(least, At(x + back, z + back) + diagonal);
            distance[z * squares + x] = Math.Min(least, At(x - back, z + back) + diagonal);
        }

        float At(int x, int z) => x < 0 || z < 0 || x >= squares || z >= squares ? float.MaxValue : distance[z * squares + x];
    }
}

/// <summary>
/// Settled country in pockets with emptier country between them, 0 to 1. A game multiplies it with how good the land is, because people
/// live where others do.
/// </summary>
public sealed record Pockets(ulong Seed)
{
    /// <summary>What is left between them.</summary>
    public double Between { get; init; } = 0.15;
    /// <summary>One begins where the noise (<see cref="LandNoise.Fbm"/>) reaches the first value, and is whole at the second.</summary>
    public double Begins { get; init; } = -0.15;
    public double Whole { get; init; } = 0.25;
    public int Octaves { get; init; } = 2;
    public double Persistence { get; init; } = 0.5;

    /// <summary>How settled the country is at a place, given in widths of a pocket and not in metres.</summary>
    public double At(double x, double z) => Between + (1 - Between) * LandNoise.Ease(Begins, Whole, LandNoise.Fbm(Seed, x, z, Octaves, Persistence));
}
