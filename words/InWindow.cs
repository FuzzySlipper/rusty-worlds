using System.Text.Json;
using Crossroads.Saving;
using RustyWorlds.Playing;

namespace Crossroads.Words;

/// <summary>
/// A game that somebody has open in its window, typed in from outside. It gets a number like the games without a window, so that
/// whoever plays needs to know nothing else, and its script is where theirs are.
/// </summary>
internal static class InWindow
{
    /// <summary>What is kept of it between two lines. The game itself is in the window's own program.</summary>
    /// <param name="Address">Where the window is.</param>
    /// <param name="From">Which checkout types in it.</param>
    /// <param name="Developer">Whether whoever opened it wanted developer commands.</param>
    private sealed record Place(string Address, string From, bool Developer);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    private static string FileOf(string name) => Path.Combine(Open.Folder, $"{name}.window");

    internal static bool Has(string name) => File.Exists(FileOf(name));

    /// <summary>Gives the window a number to type at, once it has answered.</summary>
    internal static string Begin(string address, bool developer)
    {
        Wait(To(address).Since(long.MaxValue));
        string name = ScriptFile.Claim(Open.Folder);
        File.WriteAllText(FileOf(name), JsonSerializer.Serialize(new Place(address, Open.Here, developer), AsJson.Plain));
        return name;
    }

    /// <summary>Types a line in the window, and returns what it answers. "close" closes the console there and gives the number up.</summary>
    internal static string Type(string name, string line, bool json)
    {
        Place place = JsonSerializer.Deserialize<Place>(File.ReadAllText(FileOf(name)), AsJson.Plain)!;
        if (place.From != Open.Here) throw new InvalidOperationException(Open.NotYours(name, place.From, Open.Here));
        OutsideConsole console = To(place.Address);
        bool command = OutsideConsole.IsDeveloper(line), close = line == "close";
        if (command && !place.Developer) throw new InvalidOperationException($"'{line.Split(' ')[0]}' is a developer's command, which no player has. Whoever wants those opens the window with --developer.");
        string answer;
        try
        {
            if (close) Wait(console.Close());
            answer = close ? json ? Open.About(name, "closed") : $"The line in the window is closed, and the game goes on there. {Open.After(name)}" : Wait(command ? console.Developer(line) : console.Type(line, json));
            File.WriteAllText(Open.ScriptOf(name), Wait(console.Script()) + "\n" + (close ? "# Closed by whoever played it.\n" : ""));
        }
        catch (InvalidOperationException gone) when (gone.InnerException is HttpRequestException)
        {
            File.AppendAllText(Open.ScriptOf(name), "# Closed, because the window had gone.\n");
            File.Delete(FileOf(name));
            throw new InvalidOperationException($"{gone.Message} {Open.After(name)}");
        }
        if (close) File.Delete(FileOf(name));
        return answer;
    }

    /// <summary>Plays a script in a window, says what the window says, and saves the pictures. True when everything was as the script expects.</summary>
    internal static bool Watch(string file, string address, ScriptPace pace, string? pictures)
    {
        string[] script = File.ReadAllLines(file);
        using CancellationTokenSource stop = new();
        ConsoleCancelEventHandler stopped = (_, press) =>
        {
            // The window is told first.
            press.Cancel = true;
            stop.Cancel();
        };
        Console.CancelKeyPress += stopped;
        try
        {
            bool fine = Wait(To(address).Watch(script, pace, Say, pictures is null ? null : Save, stop.Token));
            Console.WriteLine($"{file}: {(fine ? "as expected" : "NOT as expected")}.");
            return fine;
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine($"{file}: stopped.");
            return false;
        }
        finally
        {
            Console.CancelKeyPress -= stopped;
        }

        static void Say(ConsoleEntry entry) => Console.WriteLine(entry.Kind == EntryKind.Typed ? $"> {entry.Says}" : entry.Says);

        async Task Save(string what, byte[] picture)
        {
            Directory.CreateDirectory(pictures);
            string path = Path.GetFullPath(Path.Combine(pictures, $"{Path.GetFileNameWithoutExtension(file)}-{what}.png"));
            await File.WriteAllBytesAsync(path, picture);
            Console.WriteLine($"Picture: {path}");
        }
    }

    private static OutsideConsole To(string address) => Uri.TryCreate(address, UriKind.Absolute, out Uri? window) && window.Scheme == Uri.UriSchemeHttp ? new(Http, window)
        : throw new InvalidOperationException($"'{address}' is no address of a window. It looks like http://127.0.0.1:41234.");

    private static T Wait<T>(Task<T> task) => task.GetAwaiter().GetResult();
    private static void Wait(Task task) => task.GetAwaiter().GetResult();
}
