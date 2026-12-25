using System.Security.Cryptography;
using System.Text;

namespace RustyWorlds.Land.Tests;

/// <summary>
/// What the generator that this package came from made of some seeds, as short fingerprints: the start of the SHA-256 of the values'
/// bytes. recorded.txt has one line for each case and part. The program that wrote it is kept with the evidence of Den task #12632.
/// Where a river runs through a lake or into the sea, that generator goes on with its banks. This package doesn't, so for 12 worlds the
/// ground was recorded again, with the biomes that go by it (#12642). A river also comes down to the level of the lake or the sea at its
/// mouth, which changed the ground of four worlds once more (#12714). With both turned off in the settings all are as they were.
/// </summary>
internal static class Recorded
{
    private static readonly Dictionary<string, Dictionary<string, string>> Cases = Read();

    internal static IEnumerable<string> Names => Cases.Keys;

    internal static ulong Seed(string name) => ulong.Parse(Cases[name]["noise-seed"]);

    internal static int Size(string name) => int.Parse(name.Split('-')[1]);

    /// <summary>The parts of a case that come out differently from the recording, in the order they are given.</summary>
    internal static string[] Differences(string name, IEnumerable<(string Part, string Fingerprint)> made) =>
        [.. made.Where(m => Cases[name][m.Part] != m.Fingerprint).Select(m => m.Part)];

    internal static string Of(double[] values) => Of(w => { foreach (double v in values) w.Write(v); });
    internal static string Of(float[] values) => Of(w => { foreach (float v in values) w.Write(v); });
    internal static string Of(bool[] values) => Of(w => { foreach (bool v in values) w.Write(v); });

    internal static string Of(Action<BinaryWriter> write)
    {
        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true)) write(writer);
        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()))[..16];
    }

    private static Dictionary<string, Dictionary<string, string>> Read()
    {
        using StreamReader reader = new(typeof(Recorded).Assembly.GetManifestResourceStream("recorded.txt")!);
        Dictionary<string, Dictionary<string, string>> cases = [];
        while (reader.ReadLine() is string line)
        {
            string[] words = line.Split(' ');
            if (!cases.TryGetValue(words[0], out Dictionary<string, string>? parts)) cases[words[0]] = parts = [];
            parts[words[1]] = words[2];
        }
        return cases;
    }
}
