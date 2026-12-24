using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace RustyWorlds.Playing;

/// <summary>
/// A game's <see cref="PlayConsole"/> for a program outside of it: it types in a window that is open, or has it play a script
/// and takes the pictures. It speaks to the Engine's host, which takes commands only when it was started for that.
/// <para>It types only what a player can. A developer's command is <see cref="Developer"/>, so that a program can leave those to
/// whoever asked for them.</para>
/// </summary>
/// <param name="http">What it asks with.</param>
/// <param name="window">Where the window is, such as http://127.0.0.1:41234.</param>
public sealed class OutsideConsole(HttpClient http, Uri window)
{
    private const string Runtime = "/__rusty/product/runtime/";
    private const uint PictureBegins = 0x31465352; // RSF1
    private static readonly TimeSpan Glance = TimeSpan.FromMilliseconds(40);

    /// <summary>
    /// How long it looks on while nothing at all goes on in the window, before it says so. That is a window which is paused or
    /// has no page. It has no part in how the game goes.
    /// </summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How the console stands, and what is new in it since the entry with this number.</summary>
    public async Task<ConsoleState> Since(long number, CancellationToken stop = default) =>
        JsonSerializer.Deserialize<ConsoleState>(await Ask($"words.since {number}", stop), AnswerWords.Plain)!;

    /// <summary>Types a line and waits for its answer, which it returns whole: in words, or as data. An empty line stops what goes on.</summary>
    public async Task<string> Type(string line, bool asData = false, CancellationToken stop = default)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.Trim().Length == 0)
        {
            await Ask("words.stop", stop);
            return "";
        }
        using JsonDocument typed = JsonDocument.Parse(await Ask($"words.type {Quoted(line)}", stop));
        long number = typed.RootElement.GetProperty("number").GetInt64();
        string? brief = null;
        await Follow(number - 1, now =>
        {
            brief ??= now.Entries.FirstOrDefault(entry => entry.Kind == EntryKind.Answer && entry.To == number)?.Says;
            return Task.FromResult(brief is not null);
        }, stop);
        // The whole answer is gone if somebody has typed something else by now.
        (bool fine, string said) = await Execute($"words.answer {number} {(asData ? "true" : "false")}", stop);
        return fine ? said : asData ? JsonSerializer.Serialize(new { asked = line, came = brief }, AnswerWords.Plain) : brief!;
    }

    /// <summary>Gives a developer's command, and has the game's script say so first. It returns what the command says, also when it was refused.</summary>
    public async Task<string> Developer(string line, CancellationToken stop = default)
    {
        await Ask($"words.developer {Quoted(line)}", stop);
        return (await Execute(line, stop)).Said;
    }

    /// <summary>Whether a line is a developer's command and none of a player's. Theirs have a dot in the first word.</summary>
    public static bool IsDeveloper(string line) => Typist.Words(line) is [string first, ..] && first.Contains('.') && !double.TryParse(first, out _);

    /// <summary>The game in the window so far, as a script.</summary>
    public async Task<string> Script(CancellationToken stop = default) => await Ask("words.script", stop);

    /// <summary>Closes the console in the window.</summary>
    public async Task Close(CancellationToken stop = default) => await Ask("words.close", stop);

    /// <summary>
    /// Has the window play a script and looks on to its end. It goes on past whatever isn't as the script says. True when
    /// everything was.
    /// </summary>
    /// <param name="script">Its lines.</param>
    /// <param name="pace">How fast it goes. It rests at the marks whenever there is something to do with a picture.</param>
    /// <param name="says">Told of each thing the console says, as it does.</param>
    /// <param name="picture">Given a picture of the world (PNG) at each mark and at whatever isn't as the script says, with a name for it: "mark-2" or "line-14". Null takes none.</param>
    /// <param name="stop">Stops the script in the window too.</param>
    public async Task<bool> Watch(IEnumerable<string> script, ScriptPace pace, Action<ConsoleEntry> says, Func<string, byte[], Task>? picture, CancellationToken stop = default)
    {
        ArgumentNullException.ThrowIfNull(pace);
        ArgumentNullException.ThrowIfNull(says);
        long last = (await Since(long.MaxValue, stop)).Last;
        await Ask(FormattableString.Invariant($"words.play {Quoted(string.Join('\n', script))} {pace.Fast} {Quoted(pace.Until ?? "")} {pace.Then} {(picture is not null || pace.RestsAtMarks ? "true" : "false")}"), stop);
        ScriptEnd? end = null;
        try
        {
            await Follow(last, async now =>
            {
                foreach (ConsoleEntry entry in now.Entries) says(entry);
                if (now.Script is { Rests: not null } rests)
                {
                    if (picture is not null) await picture(rests.Mark is int mark ? $"mark-{mark}" : $"line-{rests.Line}", await Picture(1280, 720, stop));
                    await Ask("words.go-on", stop);
                }
                end = now.Ended;
                return now.Script is null;
            }, stop);
        }
        catch (OperationCanceledException)
        {
            await Ask("words.stop", CancellationToken.None);
            throw;
        }
        return end is { Whole: true, Wrong: 0 };
    }

    /// <summary>A picture of the world as it is in the window now, as a PNG of this size. The words and buttons on the page aren't in it.</summary>
    public async Task<byte[]> Picture(int width, int height, CancellationToken stop = default)
    {
        using HttpResponseMessage response = await Reach(() => http.GetAsync(new Uri(window, $"{Runtime}frames/capture?format=png&width={width}&height={height}"), stop));
        byte[] answer = await response.Content.ReadAsByteArrayAsync(stop);
        if (response.StatusCode != HttpStatusCode.OK) throw new InvalidOperationException($"The window at {window} gave no picture: {(int)response.StatusCode} {Encoding.UTF8.GetString(answer)}");
        // The Engine puts a few numbers in front of it, and says itself how long they are.
        if (answer.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(answer) != PictureBegins) throw new InvalidOperationException($"What the window at {window} gave is no picture.");
        return answer[(int)BinaryPrimitives.ReadUInt32LittleEndian(answer.AsSpan(4))..];
    }

    /// <summary>Looks again and again until it is done, and gives up once nothing at all has gone on for too long.</summary>
    private async Task Follow(long last, Func<ConsoleState, Task<bool>> done, CancellationToken stop)
    {
        (double, int?) stood = default;
        Stopwatch still = Stopwatch.StartNew();
        while (true)
        {
            ConsoleState now = await Since(last, stop);
            if (now.Entries.Count > 0 || now.Loads || (now.Played, now.Script?.Line) != stood) still.Restart();
            (last, stood) = (Math.Max(last, now.Last), (now.Played, now.Script?.Line));
            if (await done(now)) return;
            if (still.Elapsed > Patience) throw new InvalidOperationException($"Nothing goes on in the window at {window}. It may be paused, or no page of it is open.");
            await Task.Delay(Glance, stop);
        }
    }

    private async Task<string> Ask(string command, CancellationToken stop)
    {
        (bool fine, string said) = await Execute(command, stop);
        return fine ? said : throw new InvalidOperationException(said.StartsWith("Unknown debug command", StringComparison.Ordinal) ? $"The game in the window at {window} has no console to type in." : said);
    }

    private async Task<(bool Fine, string Said)> Execute(string command, CancellationToken stop)
    {
        StringContent body = new(command, Encoding.UTF8);
        body.Headers.ContentType = MediaTypeHeaderValue.Parse("text/plain; charset=utf-8");
        using HttpResponseMessage response = await Reach(() => http.PostAsync(new Uri(window, $"{Runtime}debug/execute"), body, stop));
        string said = await response.Content.ReadAsStringAsync(stop);
        return response.StatusCode switch
        {
            HttpStatusCode.OK => (true, said),
            HttpStatusCode.UnprocessableEntity => (false, said),
            HttpStatusCode.NotFound => throw new InvalidOperationException($"The window at {window} takes no commands from outside. Start it with 'rusty dev --live-debug'."),
            _ => throw new InvalidOperationException($"The window at {window} answered {(int)response.StatusCode}: {said}"),
        };
    }

    private async Task<HttpResponseMessage> Reach(Func<Task<HttpResponseMessage>> ask)
    {
        try
        {
            return await ask();
        }
        catch (HttpRequestException gone)
        {
            throw new InvalidOperationException($"There is no window at {window}, or it has closed.", gone);
        }
    }

    private static string Quoted(string word) => $"\"{word.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
}
