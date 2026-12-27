using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Crossroads.Saving;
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

    // What an answer begins with: that a line was typed in the game, or that it couldn't be, and then the rest says why.
    private const string Fine = "fine", Failed = "failed";
    private static readonly TimeSpan ToOpen = TimeSpan.FromSeconds(30);

    /// <summary>Where the games of this user are. A socket's path can't be longer than about a hundred letters, and some have a longer one to their own temporary folder.</summary>
    internal static string Folder { get; } = Path.Combine(Path.GetTempPath().Length < 60 ? Path.GetTempPath() : "/tmp", $"crossroads-{Environment.UserName}");
    private static string SocketOf(string name) => Path.Combine(Folder, $"{name}.sock");
    internal static string ScriptOf(string name) => ScriptFile.In(Folder, name);

    /// <summary>What is said of a game that is over: where its script is, and how to go on from it.</summary>
    internal static string After(string name) => $"Its script is {ScriptOf(name)}. To go on from there: open --from {ScriptOf(name)}";

    /// <summary>
    /// The program that plays, which every checkout has its own of. Each line says which one sends it, so that a wrong number
    /// can't land in a game that somebody opened from another checkout.
    /// </summary>
    internal static string Here => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

    /// <summary>A game that has been opened or closed, as data.</summary>
    internal static string About(string name, string now) => JsonSerializer.Serialize(new { game = name, now, script = ScriptOf(name) }, AsJson.Plain);

    /// <summary>Opens a game in the background and answers with its name once it listens.</summary>
    /// <param name="scene">Which scene.</param>
    /// <param name="from">A script to play first, so that the game goes on from where that ends.</param>
    /// <param name="marks">Whether each command adds a mark of the world.</param>
    /// <param name="log">A file for the fuller log.</param>
    /// <param name="alone">For how many minutes it waits for a line before it closes itself.</param>
    internal static string Begin(string scene, string? from, bool marks, string? log, double alone)
    {
        if (from is not null && !File.Exists(from)) throw new InvalidOperationException($"There is no script {from}.");
        string name = ScriptFile.Claim(Folder);
        ProcessStartInfo start = new(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet") start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        foreach (string word in (string[])["serve", name, scene, from is null ? "" : Path.GetFullPath(from), marks ? "marks" : "", log is null ? "" : Path.GetFullPath(log), $"{alone}"]) start.ArgumentList.Add(word);
        using Process process = Process.Start(start)!;
        Stopwatch waited = Stopwatch.StartNew();
        while (!File.Exists(SocketOf(name)))
        {
            // To play a long script again takes as long as it takes.
            if (process.HasExited || from is null && waited.Elapsed > ToOpen) throw new InvalidOperationException($"Game {name} didn't open. {(process.HasExited ? process.StandardError.ReadToEnd() : "")}");
            Thread.Sleep(5);
        }
        return name;
    }

    /// <summary>Types a line in an open game, and returns what it answers.</summary>
    internal static string Type(string name, string line, bool json)
    {
        if (InWindow.Has(name)) return InWindow.Type(name, line, json);
        if (!File.Exists(SocketOf(name))) throw new InvalidOperationException($"No game {name} is open.{(File.Exists(ScriptOf(name)) ? $" {Ended(name)}{After(name)}" : " To open one: scripts/play.sh open")}");
        using Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint(SocketOf(name)));
        }
        catch (SocketException)
        {
            File.Delete(SocketOf(name));
            throw new InvalidOperationException($"Game {name} broke without a word, and the last line of its script is what it broke at. {After(name)}");
        }
        using NetworkStream stream = new(socket);
        stream.Write(Encoding.UTF8.GetBytes($"{Here}\n{(json ? "json" : "words")} {line.ReplaceLineEndings(" ")}\n"));
        socket.Shutdown(SocketShutdown.Send);
        using StreamReader reader = new(stream, Encoding.UTF8);
        string? came = reader.ReadLine();
        string answer = reader.ReadToEnd();
        if (came == Failed) throw new InvalidOperationException(answer);
        return came == Fine ? answer : throw new InvalidOperationException($"Game {name} broke at that line, which is the last one of its script. {After(name)}");
    }

    /// <summary>What whoever types in a game of another checkout is told.</summary>
    internal static string NotYours(string name, string from, string sender) => $"That game isn't yours. Game {name} was opened from {from}, and you type from {sender}. Nothing was done.";

    /// <summary>Why a game that was open isn't any more, as it wrote down itself.</summary>
    private static string Ended(string name) => File.ReadLines(ScriptOf(name)).LastOrDefault() is string last && last.StartsWith("# Closed", StringComparison.Ordinal) ? $"{last[2..]} " : "";

    /// <summary>Waits until somebody calls, and says whether anybody did. A socket can wait for 35 minutes at most, so a longer time is waited in pieces.</summary>
    internal static bool Called(Socket listener, TimeSpan alone)
    {
        TimeSpan piece = TimeSpan.FromMinutes(30);
        for (; alone > piece; alone -= piece) if (listener.Poll(piece, SelectMode.SelectRead)) return true;
        return listener.Poll(alone, SelectMode.SelectRead);
    }

    /// <summary>The background program: one game, and one line at a time.</summary>
    internal static void Serve(string name, string scene, string? from, bool marks, string? log, double alone)
    {
        using ScriptFile script = ScriptFile.Open(Folder, name);
        using Table table = new(marks, log, script);
        Answer first = from is null ? table.Do($"start {scene}") : table.GoOn(File.ReadLines(from));
        using Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        // It is there under another name until it listens, so nobody finds it too early.
        string socket = SocketOf(name), early = socket + ".new";
        File.Delete(early);
        listener.Bind(new UnixDomainSocketEndPoint(early));
        listener.Listen(8);
        File.Move(early, socket);
        string? why = null;
        try
        {
            while (Called(listener, TimeSpan.FromMinutes(alone)))
            {
                using Socket caller = listener.Accept();
                using NetworkStream stream = new(caller);
                using StreamReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
                string? sender = reader.ReadLine();
                string[] asked = (reader.ReadLine() ?? "").Split(' ', 2);
                if (asked.Length < 2) continue;
                if (sender != Here)
                {
                    Send(stream, Failed, NotYours(name, Here, $"{sender}"));
                    continue;
                }
                bool close = asked[1] == "close", json = asked[0] == "json";
                string answer, came = Fine;
                try
                {
                    if (close) table.Leave();
                    answer = !close ? Table.Written(asked[1] == "first" ? first : table.Do(asked[1]), json) : json ? About(name, "closed") : $"Game {name} is closed. {After(name)}";
                }
                catch (Exception broken)
                {
                    // The game is no longer to be trusted, and its script has the line at its end.
                    (came, answer, close, why) = (Failed, $"The game broke at that line, which is the last one of its script: {broken.Message} {After(name)}", true, "Closed, because it broke at the line above.");
                    script.Remark(broken.ToString().ReplaceLineEndings("\n# "));
                }
                Send(stream, came, answer);
                if (!close) continue;
                why ??= "Closed by whoever played it.";
                return;
            }
            table.Leave();
            why = $"Closed by itself, because nobody had typed for {alone:0.##} minutes.";
        }
        finally
        {
            script.Remark(why ?? "Closed, because the program itself broke.");
            File.Delete(socket);
        }

        static void Send(NetworkStream stream, string came, string answer)
        {
            try
            {
                stream.Write(Encoding.UTF8.GetBytes($"{came}\n{answer}"));
            }
            catch (IOException)
            {
                // Whoever asked has gone. The game stays.
            }
        }
    }
}
