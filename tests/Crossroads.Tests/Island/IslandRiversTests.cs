using System.Buffers.Binary;
using System.IO.Compression;
using Crossroads.Island;
using RustyWorlds.Land;
using Xunit.Abstractions;

namespace Crossroads.Tests.Island;

/// <summary>The picture that shows the rivers where the ground is drawn too coarsely to have them.</summary>
public class IslandRiversTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void The_picture_has_every_river_from_its_spring_to_its_mouth_and_nothing_else(ulong seed)
    {
        MadeIsland made = KeptIslands.Made(seed);
        LandMap map = made.Land.Map;
        byte[,] left = Red(made.Rivers);
        int side = left.GetLength(0), marked = left.Cast<byte>().Count(v => v < 255);
        double pixel = IslandRecipe.Size / side, metres = 0;
        byte At(double x, double z) => left[(int)((z + IslandRecipe.Size / 2) / pixel), (int)((x + IslandRecipe.Size / 2) / pixel)];

        foreach (RiverPoint[] reach in map.Rivers.Reaches)
            for (int k = 1; k < reach.Length; k++)
            {
                (RiverPoint a, RiverPoint b) = (reach[k - 1], reach[k]);
                Ground land = map.WithoutRivers(b.X, b.Z);
                if (land.Elevation < Math.Max(map.Heights.WaterLevel, land.LakeSurface)) continue;
                metres += Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Z - a.Z, 2));
                // The river's middle lies up to 2.8 m from that of the pixel, which it then covers by a little more than half.
                Assert.True(At(b.X, b.Z) < 145, $"No river at {b.X:F0}, {b.Z:F0}, where one runs.");
            }
        output.WriteLine($"Island {seed}: {map.Rivers.Reaches.Count} reaches, {metres:F0} m over land, {marked} pixels of {pixel:F0} m");
        Assert.True(metres > 1000, $"The island has only {metres:F0} m of rivers.");
        // A river six metres wide touches three pixels of four metres across. More would be something else.
        Assert.InRange(marked * pixel * pixel / metres, 6, 16);
    }

    /// <summary>How much red each pixel has, row by row, from a file whose rows aren't filtered.</summary>
    private static byte[,] Red(byte[] file)
    {
        int side = 0;
        using MemoryStream packed = new();
        for (int at = 8; at < file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            string kind = System.Text.Encoding.ASCII.GetString(file, at + 4, 4);
            if (kind == "IHDR") side = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at + 8));
            if (kind == "IDAT") packed.Write(file, at + 8, length);
            at += length + 12;
        }
        packed.Position = 0;
        using ZLibStream open = new(packed, CompressionMode.Decompress);
        byte[] row = new byte[side * 3 + 1];
        byte[,] red = new byte[side, side];
        for (int j = 0; j < side; j++)
        {
            open.ReadExactly(row);
            for (int i = 0; i < side; i++) red[j, i] = row[1 + 3 * i];
        }
        return red;
    }
}
