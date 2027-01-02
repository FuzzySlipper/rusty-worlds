using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Commands;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts that <c>ui/worlds-commands.ts</c> draws of the unified radial (<see cref="CommandRing"/>) — both commands on Q and
/// uses when holding E on a thing or person — and what the player does there with the pointer or keyboard. The page works out only
/// in which direction the pointer is (and hold timing for minded clicks/Enter). What a line does, and why it can't, comes from the game.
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
    /// <param name="numberLabel">Short key label for slice 1–8 (defaults to "1".."8").</param>
    /// <param name="types">Whether an open "Number…" picker should take keyboard focus (false while using a controller).</param>
    /// <param name="openKeys">Keyboard <c>KeyboardEvent.code</c> values that opened the ring (such as <c>"KeyQ"</c> or <c>"KeyE"</c>), so releasing the opener over the unlocked page sends <c>let-go</c>.</param>
    public uint Write(
        UiValueBuilder values,
        CommandRing? ring,
        string said = "",
        string keys = "",
        IEnumerable<PointerButton>? opens = null,
        Func<int, string>? numberLabel = null,
        bool types = true,
        IEnumerable<string>? openKeys = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (ring is not { IsOpen: true }) return values.Null();
        IReadOnlyList<ShownLine?> shown = ring.Shown();
        int? holding = ring.HoldingLine;
        uint[] lines = new uint[shown.Count];
        for (int i = 0; i < lines.Length; i++)
        {
            if (shown[i] is not ShownLine line)
            {
                lines[i] = values.Null();
                continue;
            }
            string label = i < Ring.Places ? (numberLabel?.Invoke(i + 1) ?? $"{i + 1}") : "";
            lines[i] = values.Object(
                ("words", values.String(line.Words)),
                ("whyNot", values.String(line.WhyNot ?? "")),
                ("opens", values.Boolean(line.Opens)),
                ("key", line.CanDrag && line.Asks is Asked asks ? values.String(asks.ToString()) : values.Null()),
                ("label", values.String(label)),
                ("minded", values.Boolean(line.Minded)),
                ("holding", values.Boolean(holding == i)));
        }
        string middle = said.Length > 0 ? said : ring.Pointed is int at && at < shown.Count ? shown[at]?.WhyNot ?? "" : "";
        uint number = ring.Picking is not { } pick ? values.Null()
            : values.Object(
                ("title", values.String(pick.Title)),
                ("unit", values.String(pick.Unit)),
                ("least", values.Number(pick.Least)),
                ("most", double.IsFinite(pick.Most) ? values.Number(pick.Most) : values.Null()),
                ("value", pick.Value is double v && double.IsFinite(v) ? values.Number(v) : values.Null()),
                ("whole", values.Boolean(pick.Whole)),
                ("minded", values.Boolean(pick.Minded)),
                ("typed", pick.Typed is string raw ? values.String(raw) : values.Null()),
                ("verb", values.String(pick.Verb)),
                ("types", values.Boolean(types)));
        return values.Object(
            ("title", values.String(ring.Title)),
            ("hasBack", values.Boolean(ring.HasBack)),
            ("lines", values.Array(lines)),
            ("pointed", values.Number(ring.Pointed ?? -1)),
            ("said", values.String(middle)),
            ("keys", values.String(keys)),
            ("buttons", values.Array([.. (opens ?? []).Select(InTheBrowser).OfType<int>().Select(button => values.Number(button))])),
            ("openKeys", values.Array([.. (openKeys ?? []).Where(static code => !string.IsNullOrEmpty(code)).Select(values.String)])),
            ("number", number));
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
                return asked.Act == "choose" ? ring.Choose(held: asked.Held) : asked.Act == "take" && arranging is not null ? arranging.Take(ring.Line) : null;
            case "number-step":
                ring.StepNumber(asked.Step);
                return null;
            case "number-set":
                ring.SetNumber(asked.Value, asked.Typed ?? "");
                return null;
            case "number-confirm":
                if (asked.Value is not null || asked.Typed is not null) ring.SetNumber(asked.Value, asked.Typed);
                return ring.ConfirmNumber(held: asked.Held);
            default: throw new JsonException($"The page of the ring asked for '{asked.Act}'.");
        }
    }
}

/// <summary>What the page asks for.</summary>
/// <param name="Act">"point", "choose" or "take" for the line it names; "back", "close" or "let-go"; or "number-step", "number-set", "number-confirm" for the inline number picker.</param>
/// <param name="Line">Which one, counted from 0 clockwise from the top.</param>
/// <param name="Words">What the page showed there, or null for nothing.</param>
/// <param name="Held">Whether the button/key was held down for a minded action.</param>
/// <param name="Step">Delta for "number-step".</param>
/// <param name="Value">Numeric value for "number-set" / "number-confirm".</param>
/// <param name="Typed">Raw typed text for "number-set" / "number-confirm".</param>
internal sealed record CommandsRequest(string Act, int Line = -1, string? Words = null, bool Held = false, int Step = 0, double? Value = null, string? Typed = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CommandsRequest))]
internal sealed partial class CommandsJson : JsonSerializerContext;
