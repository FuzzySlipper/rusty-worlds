using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Commands;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts that <c>ui/worlds-commands.ts</c> draws of the ring of commands (<see cref="CommandRing"/>), and what the player does there
/// with the pointer. The page works out only in which direction the pointer is. What a line does, and why it can't, comes from the game.
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.commands"
/// Value="payload:worlds.commands.v1" /&gt;</c>.</para>
/// </summary>
public sealed class CommandsPage
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.commands", "worlds.commands.v1");

    /// <summary>Writes the page's facts into the game's own projection and returns their index there. While the ring is closed that is null, and nothing is worked out.</summary>
    /// <param name="values">What is written into.</param>
    /// <param name="ring">The ring, or null in a scene without one.</param>
    /// <param name="said">What has to be said to them in the middle, such as why nothing came of the last thing they did. Left out, it is why the line they point at can't be done.</param>
    /// <param name="keys">What the keys do, by the names they have now.</param>
    /// <param name="opens">The mouse buttons that open the ring. The page hears of the mouse in the game's place while the ring is there, and says when one of them comes up.</param>
    public uint Write(UiValueBuilder values, CommandRing? ring, string said = "", string keys = "", IEnumerable<PointerButton>? opens = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (ring is not { IsOpen: true }) return values.Null();
        IReadOnlyList<ShownLine?> shown = ring.Shown();
        uint[] lines = new uint[shown.Count];
        for (int i = 0; i < lines.Length; i++)
            lines[i] = shown[i] is ShownLine line
                ? values.Object(("words", values.String(line.Words)), ("whyNot", values.String(line.WhyNot ?? "")), ("opens", values.Boolean(line.Opens)), ("key", line.Asks is Asked asks ? values.String(asks.ToString()) : values.Null()))
                : values.Null();
        string middle = said.Length > 0 ? said : ring.Pointed is int at && at < shown.Count ? shown[at]?.WhyNot ?? "" : "";
        return values.Object(
            ("title", values.String(ring.Title)),
            ("hasBack", values.Boolean(ring.HasBack)),
            ("lines", values.Array(lines)),
            ("pointed", values.Number(ring.Pointed ?? -1)),
            ("said", values.String(middle)),
            ("keys", values.String(keys)),
            ("buttons", values.Array([.. (opens ?? []).Select(InTheBrowser).OfType<int>().Select(button => values.Number(button))])));
    }

    private static int? InTheBrowser(PointerButton button) => button switch
    {
        PointerButton.Primary => 0, PointerButton.Middle => 1, PointerButton.Secondary => 2, PointerButton.Back => 3, PointerButton.Forward => 4, _ => null,
    };

    /// <summary>
    /// Does what the player asked for on the page, if the input is that. True when it was, and then why nothing came of it is in
    /// <paramref name="refused"/>. It says what it showed in the direction it means, and when something else stands there by now nothing is
    /// done.
    /// </summary>
    /// <param name="ring">The ring.</param>
    /// <param name="arranging">Where a line can be dragged to, or null when it can't.</param>
    /// <param name="input">What came in.</param>
    /// <param name="refused">Why nothing came of it, or null.</param>
    public bool Do(CommandRing? ring, Arranging? arranging, in ProductInputEvent input, out Refusal? refused)
    {
        refused = null;
        if (!Intent.TryRead(input, CommandsJson.Default.CommandsRequest, out CommandsRequest? asked)) return false;
        // Something may have closed it since they clicked.
        if (ring is { IsOpen: true }) refused = Do(ring, arranging, asked);
        return true;
    }

    private static Refusal? Do(CommandRing ring, Arranging? arranging, CommandsRequest asked)
    {
        switch (asked.Act)
        {
            case "back": ring.Back(); return null;
            case "close": ring.Close(); return null;
            case "let-go": return ring.LetGo();
            case "point" or "choose" or "take":
                if (!ring.Point(asked.Line, asked.Words)) return new(RefusalKind.Changed, "It isn't there any more.");
                return asked.Act == "choose" ? ring.Choose() : asked.Act == "take" && arranging is not null ? arranging.Take(ring.Line) : null;
            default: throw new JsonException($"The page of the ring asked for '{asked.Act}'.");
        }
    }
}

/// <summary>What the page asks for.</summary>
/// <param name="Act">"point", "choose" or "take" for the line it names, or "back", "close" and "let-go", which is that the button came up that opened the ring.</param>
/// <param name="Line">Which one, counted from 0 clockwise from the top.</param>
/// <param name="Words">What the page showed there, or null for nothing.</param>
internal sealed record CommandsRequest(string Act, int Line = -1, string? Words = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CommandsRequest))]
internal sealed partial class CommandsJson : JsonSerializerContext;
