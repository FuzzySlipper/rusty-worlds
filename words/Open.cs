using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using RustyWorlds.Playing;

namespace Crossroads.Words;

/// <summary>
/// A game that stays open between commands: a program of its own in the background, which is sent one line at a time and
/// closes itself when nobody has typed for a while.
/// </summary>
internal static class Open
{
    /// <summary>For how many minutes a game waits for the next line, unless it was told how long.</summary>
    internal const double LeftAlone = 15;
    private static readonly TimeSpan ToOpen = TimeSpan.FromSeconds(30);
    private static string Folder => Path.Combine(Path.GetTempPath(), $"crossroads-{Environment.UserName}");
    private static string SocketOf(string name) => Path.Combine(Folder, $"{name}.sock");
    internal static string ScriptOf(string name) => Path.Combine(Folder, $"{name}.txt");

    /// <summary>Opens a game in the background and answers with its name once it listens.</summary>
    /// <param name="scene">Which scene.</param>
    /// <param name="from">A script to play first, so that the game goes on from where that ends.</param>
    /// <param name="marks">Whether each command adds a mark of the world.</param>
    /// <param name="log">A file for the fuller log.</param>
    /// <param name="alone">For how many minutes it waits for a line before it closes itself.</param>
    internal static string Begin(string scene, string? from, bool marks, string? log, double alone)
    {
        if (from is not null && !File.Exists(from)) throw new InvalidOperationException($"There is no script {from}.");
        Directory.CreateDirectory(Folder);
        int number = 1;
        while (File.Exists(SocketOf(number.ToString())) || File.Exists(ScriptOf(number.ToString()))) number++;
        string name = number.ToString();
        ProcessStartInfo start = new(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet") start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        foreach (string word in (string[])["serve", name, scene, from is null ? "" : Path.GetFullPath(from), marks ? "marks" : "", log is null ? "" : Path.GetFullPath(log), $"{alone}"]) start.ArgumentList.Add(word);
        using Process process = Process.Start(start)!;
        Stopwatch waited = Stopwatch.StartNew();
        while (!File.Exists(SocketOf(name)))
        {
            if (process.HasExited || waited.Elapsed > ToOpen) throw new InvalidOperationException($"The game didn't open. {(process.HasExited ? process.StandardError.ReadToEnd() : "")}");
            Thread.Sleep(5);
        }
        return name;
    }

    /// <summary>Types a line in an open game, and returns what it answers.</summary>
    internal static string Type(string name, string line, bool json)
    {
        if (!File.Exists(SocketOf(name))) throw new InvalidOperationException($"No game {name} is open.{(File.Exists(ScriptOf(name)) ? $" Its script is {ScriptOf(name)}." : "")}");
        using Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint(SocketOf(name)));
        }
        catch (SocketException)
        {
            File.Delete(SocketOf(name));
            throw new InvalidOperationException($"Game {name} ended without closing. Its script is {ScriptOf(name)}.");
        }
        using NetworkStream stream = new(socket);
        stream.Write(Encoding.UTF8.GetBytes($"{(json ? "json" : "words")} {line.ReplaceLineEndings(" ")}\n"));
        socket.Shutdown(SocketShutdown.Send);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>The background program: one game, and one line at a time.</summary>
    internal static void Serve(string name, string scene, string? from, bool marks, string? log, double alone)
    {
        using Table table = new(marks, log);
        string first = from is null ? table.Say($"start {scene}", json: false) : table.GoOn(File.ReadLines(from));
        File.WriteAllText(ScriptOf(name), table.Script);
        using Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        // It is there under another name until it listens, so nobody finds it too early.
        string socket = SocketOf(name), early = socket + ".new";
        File.Delete(early);
        listener.Bind(new UnixDomainSocketEndPoint(early));
        listener.Listen(8);
        File.Move(early, socket);
        try
        {
            while (listener.Poll(TimeSpan.FromMinutes(alone), SelectMode.SelectRead))
            {
                using Socket caller = listener.Accept();
                using NetworkStream stream = new(caller);
                using StreamReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
                string[] asked = (reader.ReadLine() ?? "").Split(' ', 2);
                if (asked.Length < 2) continue;
                bool close = asked[1] == "close";
                string answer = close ? $"Game {name} is closed. Its script is {ScriptOf(name)}." : asked[1] == "first" ? first : table.Say(asked[1], asked[0] == "json");
                // Written after every line, so that a game that breaks leaves the way to break it again.
                File.WriteAllText(ScriptOf(name), table.Script);
                try
                {
                    stream.Write(Encoding.UTF8.GetBytes(answer));
                }
                catch (IOException)
                {
                    // Whoever asked has gone. The game stays.
                }
                if (close) return;
            }
        }
        finally
        {
            File.Delete(socket);
        }
    }
}

/// <summary>One game and what is written down of it.</summary>
internal sealed class Table(bool marks, string? log) : IDisposable
{
    private readonly Game game = new(marks);
    internal string Script => game.Script;
    internal double Played => game.Played;

    internal Answer Do(string line)
    {
        Answer answer = game.Do(line);
        // The fuller log: every answer has what the player knew and what was on offer, and so the choice after it is explained.
        if (log is not null) File.AppendAllText(log, AnswerWords.Json(answer) + "\n");
        return answer;
    }

    /// <summary>Plays a script to its end and says how things are then, and first what in it wasn't as it says.</summary>
    internal string GoOn(IEnumerable<string> lines)
    {
        string faults = "";
        foreach (string line in lines)
            if (line.Trim() is not ("" or ['#', ..]) && Fault(Do(line)) is string fault) faults += $"{line}\n  {fault}\n";
        return faults + Say("look", json: false);
    }

    /// <summary>What was wrong with a line of a script: it was refused, or something isn't as expected. Null when nothing was.</summary>
    internal static string? Fault(Answer answer) => answer.Refused is Refusal refused ? refused.Why : answer.Holds == false ? answer.Came : null;

    internal string Say(string line, bool json) => json ? AnswerWords.Json(Do(line)) : AnswerWords.Of(Do(line));
    public void Dispose() => game.Dispose();
}
