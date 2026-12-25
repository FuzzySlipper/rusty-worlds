namespace RustyWorlds.Land;

/// <summary>The numbers <see cref="SeededLand"/> works with. Lengths are in metres.</summary>
public sealed record SeededLandSettings
{
    /// <summary>The size of land masses and bays.</summary>
    public double LandWavelength { get; init; } = 7000;
    public int LandOctaves { get; init; } = 5;
    /// <summary>How far, and over what distance, coasts and ranges are bent so that they follow no pattern.</summary>
    public double WarpWavelength { get; init; } = 3500;
    public double WarpDistance { get; init; } = 1400;
    /// <summary>How much weaker each finer octave is, in all this but the ranges.</summary>
    public double Persistence { get; init; } = 0.5;

    /// <summary>How much of the land is under the sea: at least the first, and up to the second more, as the seed has it.</summary>
    public double LeastSea { get; init; } = 0.12;
    public double MoreSea { get; init; } = 0.16;
    /// <summary>From the shore inland, how much of the land's own rise and fall until it is lifted in full.</summary>
    public double CoastRamp { get; init; } = 0.12;

    /// <summary>How likely each of the four sides is open sea. The others are closed by mountains; one side at least is sea.</summary>
    public double SeaSideChance { get; init; } = 0.55;
    /// <summary>How far in from its side the sea reaches: so many metres, or this share of the land if that is less.</summary>
    public double SeaReach { get; init; } = 2600;
    public double SeaReachShare { get; init; } = 0.24;
    public double SeaStrength { get; init; } = 0.9;
    /// <summary>The same for the mountains that close a side, and how much they favour land and lift it.</summary>
    public double RimReach { get; init; } = 1100;
    public double RimReachShare { get; init; } = 0.1;
    public double RimLand { get; init; } = 0.5;
    public double RimUplift { get; init; } = 0.55;
    /// <summary>How much those distances vary along a side, so that it is no ruled line.</summary>
    public double BorderWobble { get; init; } = 0.45;

    /// <summary>How fast plains rise, and how much hills add to it.</summary>
    public double PlainUplift { get; init; } = 0.06;
    public double HillUplift { get; init; } = 0.3;
    public double HillWavelength { get; init; } = 1700;
    /// <summary>How fast mountain ranges rise, how far apart they are and how sharp.</summary>
    public double RangeUplift { get; init; } = 1.5;
    public double RangeWavelength { get; init; } = 3200;
    public int RangeOctaves { get; init; } = 4;
    public double RangePersistence { get; init; } = 0.55;
    public double RangeSharpness { get; init; } = 1.6;
    /// <summary>Ranges stand only in some country: a broad noise says where, none below the first number and in full above the second.</summary>
    public double RangeCountryWavelength { get; init; } = 5200;
    public double RangesFrom { get; init; } = -0.15;
    public double RangesInFull { get; init; } = 0.35;

    /// <summary>Around the middle, where a game often begins, land is likelier and rises less.</summary>
    public double MiddleRadius { get; init; } = 420;
    public double MiddleLand { get; init; } = 0.8;
    public double MiddleCalm { get; init; } = 0.75;
}

/// <summary>What <see cref="Relief.Start"/> needs to know of the land to be: a game can work it out in any way it likes.</summary>
/// <param name="Land">For each node, sea at 0 and below, down to -1; land above, up to 1 where it is lifted in full.</param>
/// <param name="Uplift">For each node, how fast it rises.</param>
/// <param name="SeaSides">West, east, north and south: whether that border is open sea.</param>
public sealed record LandShape(double[] Land, double[] Uplift, bool[] SeaSides);

/// <summary>Land drawn by the seed alone: coasts, ranges and hills from noise, with sea or mountains along each side.</summary>
public static class SeededLand
{
    private const ulong LandSalt = 0x6A09E667F3BCC908UL;
    internal const ulong WarpXSalt = 0xBB67AE8584CAA73BUL, WarpZSalt = 0x3C6EF372FE94F82BUL;
    private const ulong RangeSalt = 0xA54FF53A5F1D36F1UL;
    private const ulong RangeCountrySalt = 0x510E527FADE682D1UL;
    private const ulong BorderSalt = 0x5BE0CD19137E2179UL;
    private const ulong SeaShareSalt = 0xCBBB9D5DC1059ED8UL;
    private const ulong WobbleSalt = 0x629A292A367CD507UL;
    private const ulong HillSalt = 0x9159015A3070DD17UL;

    public static LandShape Shape(LandGrid grid, ulong seed, SeededLandSettings s)
    {
        bool[] seaSides = SeaSides(seed, s.SeaSideChance);
        double seaReach = Math.Min(s.SeaReach, grid.Radius * 2 * s.SeaReachShare);
        double rimReach = Math.Min(s.RimReach, grid.Radius * 2 * s.RimReachShare);
        double[] land = new double[grid.Count], uplift = new double[grid.Count];
        for (int i = 0; i < grid.Count; i++)
        {
            double x = grid.X(i), z = grid.Z(i);
            (double wx, double wz) = Warp(seed, x, z, s.WarpWavelength, s.WarpDistance, s.Persistence);
            double height = LandNoise.Fbm(seed ^ LandSalt, wx / s.LandWavelength, wz / s.LandWavelength, s.LandOctaves, s.Persistence);
            double middle = Math.Exp(-(x * x + z * z) / (s.MiddleRadius * s.MiddleRadius));
            height += s.MiddleLand * middle;

            double rim = 0;
            ReadOnlySpan<double> inside = [x + grid.Radius, grid.Radius - x, z + grid.Radius, grid.Radius - z];
            double wobble = 1 + s.BorderWobble * LandNoise.Fbm(seed ^ WobbleSalt, x / s.WarpWavelength, z / s.WarpWavelength, 3, s.Persistence);
            for (int side = 0; side < 4; side++)
            {
                double near = 1 - LandNoise.Smooth(Math.Clamp(inside[side] * wobble / (seaSides[side] ? seaReach : rimReach), 0, 1));
                if (seaSides[side]) height -= s.SeaStrength * near;
                else
                {
                    height += s.RimLand * near;
                    rim = Math.Max(rim, s.RimUplift * near);
                }
            }
            land[i] = height;

            double range = Math.Pow(LandNoise.Ridged(seed ^ RangeSalt, wx / s.RangeWavelength, wz / s.RangeWavelength, s.RangeOctaves, s.RangePersistence), s.RangeSharpness);
            double country = LandNoise.Ease(s.RangesFrom, s.RangesInFull,
                LandNoise.Fbm(seed ^ RangeCountrySalt, x / s.RangeCountryWavelength, z / s.RangeCountryWavelength, 3, s.Persistence));
            double hills = s.HillUplift * (0.5 + 0.5 * LandNoise.Fbm(seed ^ HillSalt, wx / s.HillWavelength, wz / s.HillWavelength, 3, s.Persistence));
            uplift[i] = (s.PlainUplift + hills + s.RangeUplift * range * country) * (1 - s.MiddleCalm * middle) + rim;
        }
        return new(Flood(land, s.LeastSea + s.MoreSea * LandNoise.Unit(seed ^ SeaShareSalt, 0, 0), s.CoastRamp), uplift, seaSides);
    }

    /// <summary>
    /// Puts so much of a field under the sea: what is lowest in it becomes sea, and the rest land that is lifted in full where it
    /// stands <paramref name="ramp"/> above the shore. The result is what <see cref="LandShape.Land"/> asks for.
    /// </summary>
    public static double[] Flood(double[] field, double seaShare, double ramp)
    {
        double shore = Quantile(field, seaShare);
        return [.. field.Select(v => Math.Clamp((v - shore) / ramp, -1, 1))];
    }

    /// <summary>A place moved by noise. Coasts, ranges and rock that use the same numbers here are bent alike and stay in line.</summary>
    public static (double X, double Z) Warp(ulong seed, double x, double z, double wavelength, double distance, double persistence = 0.5) =>
        (x + distance * LandNoise.Fbm(seed ^ WarpXSalt, x / wavelength, z / wavelength, 3, persistence),
         z + distance * LandNoise.Fbm(seed ^ WarpZSalt, x / wavelength, z / wavelength, 3, persistence));

    /// <summary>The value that this share of a field's values lie below.</summary>
    public static double Quantile(double[] values, double share)
    {
        double[] sorted = (double[])values.Clone();
        Array.Sort(sorted);
        return sorted[Math.Clamp((int)(share * (sorted.Length - 1)), 0, sorted.Length - 1)];
    }

    private static bool[] SeaSides(ulong seed, double chance)
    {
        double[] drawn = [.. Enumerable.Range(0, 4).Select(side => LandNoise.Unit(seed ^ BorderSalt, side, 1))];
        bool[] sea = [.. drawn.Select(d => d < chance)];
        // Water has to leave the land somewhere, so the likeliest side opens if none did.
        if (!sea.Contains(true)) sea[Array.IndexOf(drawn, drawn.Min())] = true;
        return sea;
    }
}
