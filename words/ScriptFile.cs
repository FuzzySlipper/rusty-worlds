using System.Text;

namespace Crossroads.Words;

/// <summary>
/// The file a game writes itself down in, line by line. A line is there before it is played, so that a game which breaks leaves
/// the way to break it again, and when it has been played it is replaced by what the script has of it.
/// </summary>
internal sealed class ScriptFile : IDisposable
{
    private readonly FileStream file;
    private int written;

    private ScriptFile(string path)
    {
        Path = path;
        file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);
        file.SetLength(0);
    }

    internal string Path { get; }

    /// <summary>
    /// Takes the first number that no other game has, by making its file, and returns it. Of two games that begin at the same
    /// moment only one can make a file, and the other goes on to the next number.
    /// </summary>
    internal static string Claim(string folder)
    {
        Directory.CreateDirectory(folder);
        for (int number = 1; ; number++)
        {
            // A game of an earlier version may have left only the other of its two files.
            if (File.Exists(In(folder, $"{number}")) || File.Exists(System.IO.Path.Combine(folder, $"{number}.sock"))) continue;
            try
            {
                new FileStream(In(folder, $"{number}"), FileMode.CreateNew).Dispose();
                return $"{number}";
            }
            catch (IOException) when (File.Exists(In(folder, $"{number}")))
            {
                // Somebody else was quicker.
            }
        }
    }

    internal static string In(string folder, string name) => System.IO.Path.Combine(folder, $"{name}.txt");

    /// <summary>Opens the file of a number that was claimed.</summary>
    internal static ScriptFile Open(string folder, string name) => new(In(folder, name));

    /// <summary>
    /// Plays a line that is in the file before it begins, and then writes the rest of what has come to the script. When the game
    /// breaks at it, the line stays and is the last one.
    /// </summary>
    internal T During<T>(string line, Func<T> play, IReadOnlyList<string> script)
    {
        line = line.Trim().ReplaceLineEndings(" ");
        long before = file.Length;
        Write(line);
        T came = play();
        // Nearly always the script has the line just as it was typed. A refused one is there as a comment, and "look" not at all.
        if (written < script.Count && script[written] == line) written++;
        else file.SetLength(before);
        Follow(script);
        return came;
    }

    /// <summary>Writes what the script has that the file hasn't.</summary>
    internal void Follow(IReadOnlyList<string> script)
    {
        for (; written < script.Count; written++) Write(script[written]);
    }

    /// <summary>Writes a last word for whoever reads it.</summary>
    internal void Remark(string words) => Write($"# {words}");

    public void Dispose() => file.Dispose();

    private void Write(string line)
    {
        file.Seek(0, SeekOrigin.End);
        file.Write(Encoding.UTF8.GetBytes(line + "\n"));
        file.Flush();
    }
}
