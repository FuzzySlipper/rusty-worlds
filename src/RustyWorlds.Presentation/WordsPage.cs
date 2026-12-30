using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Playing;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts that <c>ui/words-console.ts</c> draws for the lower-left text and input panel (<see cref="TextLog"/> and
/// <see cref="PlayConsole"/>), and what the player types or presses there. It works through the Engine's projection and input
/// intents alone, so typing, autocomplete, time controls and scrollback all work without <c>--live-debug</c>.
/// <para>Only entries newer than what the page has acknowledged are sent, so updates with nothing new send an empty list.</para>
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.words"
/// Value="payload:worlds.words.v1" /&gt;</c>.</para>
/// </summary>
public sealed class WordsPage
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.words", "worlds.words.v1");

    /// <summary>How many new entries go to the page in one update at most.</summary>
    public int EntriesAtOnce { get; init; } = 64;

    private readonly List<TextEntry> pending = [];
    private int generation = -1;
    private long sentToPage;
    private long consoleSeen;
    // The last autocomplete list the page asked for, sent until the page acknowledges or asks for another.
    private int offerSeq, offerAck;
    private IReadOnlyList<Offer> offered = [];
    // Pending scroll pulses requested by gameplay controls (such as controller LT/RT while talking).
    private int scrollSeq, scrollDelta;

    /// <summary>Asks the page to scroll the text panel by so many lines (negative scrolls up into history, positive scrolls down).</summary>
    public void Scroll(int lines)
    {
        if (lines == 0) return;
        scrollSeq++;
        scrollDelta = lines;
    }

    /// <summary>Copies any new entries from <paramref name="console"/> into <paramref name="log"/> without allocating when nothing changed.</summary>
    public void Sync(TextLog log, PlayConsole? console)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (console is null || console.Last == consoleSeen) return;
        if (console.Last < consoleSeen) consoleSeen = 0;
        ConsoleState state = console.Since(consoleSeen);
        consoleSeen = state.Last;
        foreach (ConsoleEntry entry in state.Entries)
        {
            if (entry.Says.Length == 0) continue;
            TextKind kind = entry.Kind switch
            {
                EntryKind.Typed => TextKind.Typed,
                EntryKind.Answer => TextKind.Answer,
                EntryKind.Script => TextKind.Script,
                EntryKind.Developer => TextKind.Developer,
                _ => TextKind.Happened,
            };
            log.Add(kind, entry.Says, wrong: entry.Wrong == true, to: entry.To);
        }
    }

    /// <summary>Writes the panel's facts into the game's projection and returns their index there.</summary>
    /// <param name="values">What is written into.</param>
    /// <param name="log">The player's text log.</param>
    /// <param name="console">Optional console for typing commands and controlling time.</param>
    /// <param name="hidden">Whether the panel is hidden right now (for example beneath a loading screen when the console is closed).</param>
    public uint Write(UiValueBuilder values, TextLog log, PlayConsole? console = null, bool hidden = false)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(log);
        Sync(log, console);
        if (hidden) return values.Null();
        if (generation != log.Generation)
        {
            generation = log.Generation;
            sentToPage = 0;
        }
        pending.Clear();
        if (sentToPage < log.Last) log.Since(sentToPage, pending, EntriesAtOnce);
        uint[] items = pending.Count == 0 ? [] : new uint[pending.Count];
        for (int i = 0; i < pending.Count; i++)
        {
            TextEntry one = pending[i];
            items[i] = values.Object(
                ("number", values.Number(one.Number)),
                ("kind", values.String(KindName(one.Kind))),
                ("text", values.String(one.Text)),
                ("speaker", one.Speaker is string speaker ? values.String(speaker) : values.Null()),
                ("wrong", values.Boolean(one.Wrong)));
        }
        ConsoleState? state = console is not null && (console.IsOpen || console.PlaysScript) ? console.Since(long.MaxValue) : null;
        return values.Object(
            ("generation", values.Number(generation)),
            ("last", values.Number(log.Last)),
            ("kept", values.Number(log.Kept)),
            ("entries", values.Array(items)),
            ("open", values.Boolean(console?.IsOpen == true)),
            ("atTheLine", values.Boolean(console?.AtTheLine == true)),
            ("waits", values.Boolean(state?.Waits ?? false)),
            ("loads", values.Boolean(state?.Loads ?? false)),
            ("doing", state?.Doing is string doing ? values.String(doing) : values.Null()),
            ("heldBy", state?.HeldBy is string held ? values.String(held) : values.Null()),
            ("script", state?.Script is ScriptState script ? values.Object(
                ("line", values.Number(script.Line)),
                ("says", values.String(script.Says)),
                ("of", values.Number(script.Of)),
                ("speed", values.Number(script.Speed)),
                ("rests", script.Rests is string rests ? values.String(rests) : values.Null()),
                ("wrong", values.Number(script.Wrong))) : values.Null()),
            ("offers", offerSeq > offerAck ? Offers(values) : values.Null()),
            ("scroll", scrollSeq == 0 ? values.Null() : values.Object(("seq", values.Number(scrollSeq)), ("lines", values.Number(scrollDelta)))));
    }

    private uint Offers(UiValueBuilder values)
    {
        uint[] list = new uint[offered.Count];
        for (int i = 0; i < offered.Count; i++)
        {
            Offer one = offered[i];
            list[i] = values.Object(
                ("line", values.String(one.Line)),
                ("description", values.String(one.Says)),
                ("refusal", one.Refused is string why ? values.String(why) : values.Null()));
        }
        return values.Object(("seq", values.Number(offerSeq)), ("items", values.Array(list)));
    }

    /// <summary>
    /// Handles what the player asked for on the text panel, if the input is that. True when the player did something, false for
    /// page housekeeping (<c>have</c>, <c>want</c>, <c>suggest</c>) or unrelated inputs.
    /// </summary>
    public bool Do(TextLog log, PlayConsole? console, in ProductInputEvent input)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (!Intent.TryRead(input, WordsJson.Default.WordsRequest, out WordsRequest? asked)) return false;
        switch (asked.Act)
        {
            case "have":
                if (asked.Generation == generation && asked.Last > sentToPage) sentToPage = asked.Last;
                if (asked.OfferSeq > offerAck) offerAck = asked.OfferSeq;
                return false;
            case "want":
                sentToPage = 0;
                return false;
            case "suggest":
                offerSeq = Math.Max(offerSeq + 1, asked.OfferSeq);
                offered = console is { IsOpen: true } ? console.Offers(asked.Line ?? "") : [];
                return false;
            case "open":
                console?.Open();
                if (console is not null)
                {
                    console.AtTheLine = true;
                    offerSeq++;
                    offered = console.Offers("");
                }
                return true;
            case "back" or "close":
                console?.Close();
                return true;
            case "at-the-line":
                if (console is not null) console.AtTheLine = asked.So;
                return true;
            case "type":
                if (console is not null)
                {
                    console.Type(asked.Line ?? "");
                    offerSeq++;
                    offered = console.Offers("");
                }
                return true;
            case "stop":
                console?.Stop();
                return true;
            case "go-on":
                console?.GoOn();
                return true;
            default:
                throw new JsonException($"The words panel asked for '{asked.Act}'.");
        }
    }

    private static string KindName(TextKind kind) => kind switch
    {
        TextKind.Speech => "speech",
        TextKind.Happened => "happened",
        TextKind.Deed => "deed",
        TextKind.Refusal => "refusal",
        TextKind.Notice => "notice",
        TextKind.Typed => "typed",
        TextKind.Answer => "answer",
        TextKind.Script => "script",
        TextKind.Developer => "developer",
        _ => "happened",
    };
}

/// <summary>What the words panel asks of the game.</summary>
/// <param name="Act">"open", "close", "at-the-line", "type", "suggest", "stop", "go-on", or housekeeping "have" and "want".</param>
/// <param name="Line">What was typed or begun for suggestions.</param>
/// <param name="So">For "at-the-line", whether the line has the keys.</param>
/// <param name="Generation">For "have", which generation of the log the page has.</param>
/// <param name="Last">For "have", the newest entry number the page has drawn.</param>
/// <param name="OfferSeq">For "suggest" and "have", which suggestion request this is.</param>
internal sealed record WordsRequest(string Act, string? Line = null, bool So = false, int Generation = 0, long Last = 0, int OfferSeq = 0);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WordsRequest))]
internal sealed partial class WordsJson : JsonSerializerContext;
