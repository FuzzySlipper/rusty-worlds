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
    private const string Elsewhere = "That game isn't yours.";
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
    private static string Here => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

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
        string answer = reader.ReadToEnd();
        if (answer.StartsWith(Elsewhere, StringComparison.Ordinal)) throw new InvalidOperationException(answer);
        return answer.Length > 0 ? answer : throw new InvalidOperationException($"Game {name} broke at that line, which is the last one of its script. {After(name)}");
    }

    /// <summary>Why a game that was open isn't any more, as it wrote down itself.</summary>
    private static string Ended(string name) => File.ReadLines(ScriptOf(name)).LastOrDefault() is string last && last.StartsWith("# Closed", StringComparison.Ordinal) ? $"{last[2..]} " : "";

    /// <summary>The background program: one game, and one line at a time.</summary>
    internal static void Serve(string name, string scene, string? from, bool marks, string? log, double alone)
    {
        using ScriptFile script = ScriptFile.Open(Folder, name);
        using Table table = new(marks, log, script);
        string first = from is null ? table.Say($"start {scene}", json: false) : table.GoOn(File.ReadLines(from));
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
            while (listener.Poll(TimeSpan.FromMinutes(alone), SelectMode.SelectRead))
            {
                using Socket caller = listener.Accept();
                using NetworkStream stream = new(caller);
                using StreamReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
                string? sender = reader.ReadLine();
                string[] asked = (reader.ReadLine() ?? "").Split(' ', 2);
                if (asked.Length < 2) continue;
                if (sender != Here)
                {
                    Answer(stream, $"{Elsewhere} Game {name} was opened from {Here}, and you type from {sender}. Nothing was done.");
                    continue;
                }
                bool close = asked[1] == "close";
                string answer;
                try
                {
                    if (close) table.Leave();
                    answer = close ? $"Game {name} is closed. {After(name)}" : asked[1] == "first" ? first : table.Say(asked[1], asked[0] == "json");
                }
                catch (Exception broken)
                {
                    // The game is no longer to be trusted, and its script has the line at its end.
                    (answer, close, why) = ($"The game broke at that line, which is the last one of its script: {broken.Message} {After(name)}", true, "Closed, because it broke at the line above.");
                    script.Remark(broken.ToString().ReplaceLineEndings("\n# "));
                }
                Answer(stream, answer);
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

        static void Answer(NetworkStream stream, string answer)
        {
            try
            {
                stream.Write(Encoding.UTF8.GetBytes(answer));
            }
            catch (IOException)
            {
                // Whoever asked has gone. The game stays.
            }
        }
    }
}
