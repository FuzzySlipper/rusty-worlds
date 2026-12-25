using System.Buffers.Binary;
using System.IO.Compression;
using RustyWorlds.Land;

namespace Crossroads.Island;

/// <summary>
/// The island's rivers as one picture that lies over all of it. Far off the ground is drawn in cells wider than any river, and has none.
/// There the picture darkens it along their lines, so that from high up a river can be followed from its spring to the sea.
/// </summary>
internal static class IslandRivers
{
    /// <summary>How wide a pixel is on the ground, in metres. A brook is hardly wider.</summary>
    private const double Pixel = 4;

    /// <summary>What is left of the ground's own red, green and blue where a river covers it. That is how one looks from a few hundred metres off.</summary>
    private static readonly (double Red, double Green, double Blue) Left = (.16, .26, .42);

    /// <summary>The picture as a PNG file, <see cref="IslandRecipe.Size"/> metres from side to side, with north at the top. Where no river runs it is white.</summary>
    internal static byte[] Picture(LandMap map)
    {
        int side = (int)(IslandRecipe.Size / Pixel);
        double[] covered = new double[side * side];
        foreach (RiverPoint[] reach in map.Rivers.Reaches)
            for (int k = 1; k < reach.Length; k++) Draw(map, covered, side, reach[k - 1], reach[k]);

        // Each row begins with a zero, which says that its pixels are as they are.
        byte[] rows = new byte[side * (side * 3 + 1)];
        int next = 0;
        for (int at = 0; at < covered.Length; at++)
        {
            if (at % side == 0) next++;
            foreach (double left in (ReadOnlySpan<double>)[Left.Red, Left.Green, Left.Blue]) rows[next++] = (byte)Math.Round(255 * (1 - (1 - left) * covered[at]));
        }
        return Png(side, rows);
    }

    /// <summary>One stretch of a river, up to where it has come into a lake or the sea.</summary>
    private static void Draw(LandMap map, double[] covered, int side, RiverPoint a, RiverPoint b)
    {
        Ground end = map.WithoutRivers(b.X, b.Z);
        if (end.Elevation < Math.Max(map.Heights.WaterLevel, end.LakeSurface)) return;
        double half = Math.Max(a.HalfWidth, b.HalfWidth), reach = half + Pixel, dx = b.X - a.X, dz = b.Z - a.Z, squared = dx * dx + dz * dz;
        for (int j = Row(Math.Min(a.Z, b.Z) - reach); j <= Row(Math.Max(a.Z, b.Z) + reach); j++)
            for (int i = Row(Math.Min(a.X, b.X) - reach); i <= Row(Math.Max(a.X, b.X) + reach); i++)
            {
                double x = (i + .5) * Pixel - IslandRecipe.Size / 2 - a.X, z = (j + .5) * Pixel - IslandRecipe.Size / 2 - a.Z, t = squared > 0 ? Math.Clamp((x * dx + z * dz) / squared, 0, 1) : 0;
                double off = Math.Sqrt(Math.Pow(x - dx * t, 2) + Math.Pow(z - dz * t, 2));
                covered[j * side + i] = Math.Max(covered[j * side + i], Math.Clamp((half - off) / Pixel + .5, 0, 1));
            }

        int Row(double metres) => Math.Clamp((int)Math.Floor((metres + IslandRecipe.Size / 2) / Pixel), 0, side - 1);
    }

    private static byte[] Png(int side, byte[] rows)
    {
        using MemoryStream file = new(), packed = new();
        using (ZLibStream pack = new(packed, CompressionLevel.Fastest, leaveOpen: true)) pack.Write(rows);
        byte[] head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, side);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), side);
        (head[8], head[9]) = (8, 2);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Part("IHDR"u8, head);
        Part("IDAT"u8, packed.ToArray());
        Part("IEND"u8, []);
        return file.ToArray();

        void Part(ReadOnlySpan<byte> kind, ReadOnlySpan<byte> data)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            file.Write(number);
            byte[] body = [.. kind, .. data];
            file.Write(body);
            BinaryPrimitives.WriteUInt32BigEndian(number, Sum(body));
            file.Write(number);
        }
    }

    /// <summary>The sum over a part of the file that PNG asks for, a CRC-32.</summary>
    private static uint Sum(ReadOnlySpan<byte> data)
    {
        uint sum = uint.MaxValue;
        foreach (byte one in data)
        {
            sum ^= one;
            for (int k = 0; k < 8; k++) sum = (sum & 1) != 0 ? sum >> 1 ^ 0xEDB88320 : sum >> 1;
        }
        return ~sum;
    }
}
