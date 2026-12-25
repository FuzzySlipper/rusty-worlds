using System.Numerics;

namespace RustyWorlds.Land;

/// <summary>
/// Noise over the plane that depends only on a seed and a place. It is gradient noise, which has no flat squares, so land bent by it
/// doesn't show the grid it was made on. Places are given in wavelengths: metres divided by the size of the features wanted.
/// </summary>
public static class LandNoise
{
    private const int GradientCount = 16;
    private const double GradientTurn = 2 * Math.PI / GradientCount;
    private static readonly double[] GradientX = [.. Enumerable.Range(0, GradientCount).Select(i => Math.Cos(i * GradientTurn))];
    private static readonly double[] GradientZ = [.. Enumerable.Range(0, GradientCount).Select(i => Math.Sin(i * GradientTurn))];
    /// <summary>How much finer each octave is than the one before. A little over two, so that their grids never line up.</summary>
    public const double Lacunarity = 2.03;
    private const ulong OctaveSalt = 0xD1B54A32D192ED03UL;

    // The multipliers and shifts of SplitMix64 (Steele, Lea and Flood, 2014).
    internal const ulong Spread = 0x9E37_79B9_7F4A_7C15UL;
    private const ulong SecondSpread = 0xBF58_476D_1CE4_E5B9UL, ThirdSpread = 0x94D0_49BB_1331_11EBUL;

    /// <summary>One octave, about -1 to 1.</summary>
    public static double Gradient(ulong seed, double x, double z)
    {
        long cx = (long)Math.Floor(x), cz = (long)Math.Floor(z);
        double fx = x - cx, fz = z - cz;
        double u = Fade(fx), v = Fade(fz);
        double a = Corner(seed, cx, cz, fx, fz), b = Corner(seed, cx + 1, cz, fx - 1, fz);
        double c = Corner(seed, cx, cz + 1, fx, fz - 1), d = Corner(seed, cx + 1, cz + 1, fx - 1, fz - 1);
        // The square root of two stretches what unit gradients reach to about -1 to 1.
        return Math.Sqrt(2) * (a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v);
    }

    /// <summary>Octaves laid over each other, each finer and weaker by <paramref name="persistence"/> than the last. About -1 to 1.</summary>
    /// <param name="shown">Only so many of them, each as strong as with all: what a coarser grid can show of the same land.</param>
    public static double Fbm(ulong seed, double x, double z, int octaves, double persistence, int shown = int.MaxValue)
    {
        double sum = 0, weight = 1, total = 0, frequency = 1;
        for (int i = 0; i < octaves; i++)
        {
            if (i < shown) sum += weight * Gradient(seed + (ulong)i * OctaveSalt, x * frequency, z * frequency);
            total += weight;
            weight *= persistence;
            frequency *= Lacunarity;
        }
        return sum / total;
    }

    /// <summary>Sharp crests, 0 to 1: each octave is folded about nought and squared, and finer crests ride on the coarser ones.</summary>
    public static double Ridged(ulong seed, double x, double z, int octaves, double persistence)
    {
        double sum = 0, weight = 1, total = 0, frequency = 1, previous = 1;
        for (int i = 0; i < octaves; i++)
        {
            double ridge = 1 - Math.Abs(Gradient(seed + (ulong)i * OctaveSalt, x * frequency, z * frequency));
            ridge *= ridge;
            sum += weight * ridge * previous;
            total += weight;
            previous = ridge;
            weight *= persistence;
            frequency *= Lacunarity;
        }
        return sum / total;
    }

    /// <summary>One number from 0 to 1 for a pair of whole numbers.</summary>
    public static double Unit(ulong seed, long a, long b) => (Hash(seed, a, b) >> 11) / (double)((1UL << 53) - 1UL);

    /// <summary>Eases 0 to 1 in and out.</summary>
    public static double Smooth(double v) => v * v * (3 - 2 * v);

    /// <summary>0 up to <paramref name="start"/>, 1 from <paramref name="end"/>, and eased between them.</summary>
    public static double Ease(double start, double end, double value) => Smooth(Math.Clamp((value - start) / (end - start), 0, 1));

    private static ulong Hash(ulong seed, long x, long z)
    {
        unchecked
        {
            ulong value = seed ^ ((ulong)x * Spread);
            value ^= BitOperations.RotateLeft((ulong)z, 29) * SecondSpread;
            value ^= value >> 30;
            value *= SecondSpread;
            value ^= value >> 27;
            return (value * ThirdSpread) ^ (value >> 31);
        }
    }

    private static double Corner(ulong seed, long cx, long cz, double dx, double dz)
    {
        int g = (int)(Hash(seed, cx, cz) % GradientCount);
        return GradientX[g] * dx + GradientZ[g] * dz;
    }

    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);
}
