using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Playing;
using RustyWorlds.Reading;

namespace RustyWorlds.Presentation;

/// <summary>
/// What the page is told of the journal the player has open, and what comes of what they do there. The page is <c>worlds-journal.ts</c>.
/// <para>It knows how much of a text fits, so it breaks it into pages and says where (<see cref="JournalView.Breaks"/>). The words of a long book
/// go to it once and not at every update. A page that has only just been loaded says that it lacks them.</para>
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.journal"
/// Value="payload:worlds.journal.v1" /&gt;</c>.</para>
/// </summary>
public sealed class JournalPage
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.journal", "worlds.journal.v1");

    private Text? text;
    private int revision, asked;
    private int? has;

    /// <summary>Writes the page's facts into the game's own projection and returns their index there. With no journal open that is null, and nothing is worked out.</summary>
    /// <param name="values">What is written into.</param>
    /// <param name="view">The journal, after its <see cref="JournalView.Look"/>, or null in a scene without.</param>
    /// <param name="said">What has to be said to them there, such as why nothing came of the last thing they did. Nothing is "".</param>
    /// <param name="keys">What the keys do, by the names they have now.</param>
    /// <param name="types">Whether they have a keyboard before them, so that a note is typed at once. Letters to choose from are there either way.</param>
    public uint Write(UiValueBuilder values, JournalView? view, string said = "", string keys = "", bool types = true)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (view is not { IsOpen: true })
        {
            (text, has) = (null, null);
            return values.Null();
        }
        if (view.Text != text) (text, revision, has) = (view.Text, revision + 1, null);
        return values.Object(
            ("asked", values.Number(asked)),
            ("lines", view.Text is not null || view.IsWriting ? values.Null() : Lines(values, view)),
            ("chosen", view.Line is { } line ? values.String(line.Id) : values.Null()),
            ("kind", values.String(view.Line is not { } on ? "" : on.Note is not null ? "note" : on.Mark is not null ? "mark" : "text")),
            ("asks", values.Boolean(view.Asks is not null)),
            // From a book that lies on a table there is nowhere to go back to.
            ("back", values.Boolean(view.IsWriting || view.IsFromList)),
            ("text", text is null ? values.Null() : values.Object(
                ("id", values.String(text.Id)),
                ("revision", values.Number(revision)),
                ("title", values.String(text.Title)),
                ("by", values.String(text.By)),
                ("words", has == revision ? values.Null() : values.String(text.Words)),
                ("spot", values.Number(view.Journal.SpotIn(text.Id))),
                ("drawn", values.Boolean(view.IsDrawn)),
                ("own", values.Boolean(view.IsOwn)))),
            ("writing", view.IsWriting ? Writing(values, view, types) : values.Null()),
            // The question comes before what was refused.
            ("said", values.String(said.Length > 0 && view.Asks is null ? said : view.Said)),
            ("keys", values.String(keys)));
    }

    private static uint Lines(UiValueBuilder values, JournalView view)
    {
        uint[] all = new uint[view.Lines.Count];
        for (int i = 0; i < all.Length; i++)
            all[i] = values.Object(("id", values.String(view.Lines[i].Id)), ("name", values.String(view.Lines[i].Name)), ("under", values.String(view.Lines[i].Under)));
        return values.Array(all);
    }

    private static uint Writing(UiValueBuilder values, JournalView view, bool types)
    {
        LetterPad pad = view.Letters;
        return values.Object(
            ("words", values.String(view.Draft)),
            ("most", values.Number(view.Journal.Rules.MostLetters)),
            ("types", values.Boolean(types)),
            ("isNew", values.Boolean(view.Writes is null)),
            ("rows", values.Array([.. pad.Rows.Select(row => values.String(row))])),
            ("row", values.Number(pad.Row)),
            ("column", values.Number(pad.Column)),
            ("large", values.Boolean(pad.IsLarge)));
    }

    /// <summary>
    /// Does what the player asked for on the page, if the input is that. True when it was, and then why nothing came of it is in
    /// <paramref name="refused"/>. When the page only says what it has, lacks or how much fits on it, the answer is false.
    /// </summary>
    public bool Do(JournalView? view, in ProductInputEvent input, out Refusal? refused)
    {
        refused = null;
        if (!Intent.TryRead(input, JournalJson.Default.JournalRequest, out JournalRequest? wanted)) return false;
        switch (wanted.Act)
        {
            case "have":
                if (wanted.Revision == revision) has = revision;
                return false;
            case "want":
                has = null;
                return false;
            case "breaks":
                // A page of before that has other words is about nothing here.
                if (wanted.Revision == revision && text is not null) view?.Breaks(text.Id, wanted.Where ?? []);
                return false;
        }
        asked = wanted.Number;
        // Something may have closed it since they clicked.
        if (view is { IsOpen: true }) refused = Do(view, wanted);
        // What they are typing is no answer to what was refused before, which stays to be read.
        return wanted.Act != "type";
    }

    private static Refusal? Do(JournalView view, JournalRequest wanted)
    {
        switch (wanted.Act)
        {
            case "close": view.Close(); return null;
            case "back": view.Back(); return null;
            case "choose": return view.Choose(wanted.Id ?? "");
            case "open": return view.Enter();
            case "turn": return view.Turn(wanted.Steps);
            case "new": return view.Write();
            case "change": return view.Change();
            case "shift": return view.Shift(wanted.Steps);
            case "remove": return view.TakeOut();
            case "type": view.Type(wanted.Words ?? ""); return null;
            case "letter":
                if (view.Letters.Point(wanted.Row, wanted.Column)) view.Press();
                return null;
            case "keep": return view.Keep();
            default: throw new JsonException($"The page of the journal asked for '{wanted.Act}'.");
        }
    }
}

/// <summary>What the page asks for.</summary>
/// <param name="Act">"choose", "open", "turn", "new", "change", "shift", "remove", "type", "letter", "keep", "back" or "close". By itself the page says "have", "want" and "breaks".</param>
/// <param name="Number">Counts what the page has asked for, so that it knows when that is done.</param>
/// <param name="Id">Which line.</param>
/// <param name="Steps">How many pages further, or lines further down.</param>
/// <param name="Words">What they have typed so far.</param>
/// <param name="Row">Which letter to choose from.</param>
/// <param name="Column">See there.</param>
/// <param name="Revision">Which text the page has, or has broken into pages.</param>
/// <param name="Where">For "breaks", the letters with which its pages begin.</param>
internal sealed record JournalRequest(string Act, int Number = 0, string? Id = null, int Steps = 0, string? Words = null, int Row = 0, int Column = 0, int Revision = 0, int[]? Where = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(JournalRequest))]
internal sealed partial class JournalJson : JsonSerializerContext;
