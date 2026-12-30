using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Conversing;
using RustyWorlds.Playing;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts that <c>ui/worlds-talk.ts</c> draws of an open conversation (<see cref="TalkView"/>), and what the player chooses
/// there by mouse, number key or keyboard.
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.talk"
/// Value="payload:worlds.talk.v1" /&gt;</c>.</para>
/// </summary>
public sealed class TalkPage
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.talk", "worlds.talk.v1");

    private uint[] items = [];

    /// <summary>Writes the conversation screen's facts into the projection, or null while closed.</summary>
    public uint Write(UiValueBuilder values, TalkView? view, Func<int, string>? numberLabel = null, string said = "", string keys = "")
    {
        ArgumentNullException.ThrowIfNull(values);
        if (view is not { IsOpen: true }) return values.Null();
        IReadOnlyList<TalkTopic> topics = view.Topics;
        if (items.Length != topics.Count) items = new uint[topics.Count];
        for (int i = 0; i < topics.Count; i++)
        {
            TalkTopic one = topics[i];
            string label = i < 9 ? (numberLabel?.Invoke(i + 1) ?? $"{i + 1}") : "";
            items[i] = values.Object(
                ("id", values.String(one.Id)),
                ("label", values.String(label)),
                ("words", values.String(one.Words)),
                ("whyNot", values.String(one.WhyNot ?? "")),
                ("asked", values.Boolean(one.Asked)));
        }
        return values.Object(
            ("who", values.String(view.Who!)),
            ("title", values.String(view.Title)),
            ("chosen", values.Number(view.Chosen)),
            ("topics", values.Array(items)),
            ("said", values.String(said.Length > 0 ? said : view.Said)),
            ("keys", values.String(keys)));
    }

    /// <summary>Handles what the player asked for on the conversation page. True when the input belonged to this page.</summary>
    public bool Do(TalkView? view, in ProductInputEvent input, out Refusal? refused)
    {
        refused = null;
        if (!Intent.TryRead(input, TalkJson.Default.TalkRequest, out TalkRequest? asked)) return false;
        if (view is not { IsOpen: true }) return true;
        switch (asked.Act)
        {
            case "back" or "close":
                view.Back();
                return true;
            case "point":
                if (asked.Who == view.Who && asked.Line >= 0) view.Point(asked.Line);
                return true;
            case "choose":
                if (asked.Who != view.Who)
                {
                    refused = new(RefusalKind.Changed, "The conversation has changed.");
                    return true;
                }
                refused = asked.Id is not null && asked.Words is not null
                    ? view.Choose(asked.Id, asked.Words)
                    : asked.Line >= 0 ? view.Choose(asked.Line) : view.Choose();
                return true;
            default:
                throw new JsonException($"The conversation page asked for '{asked.Act}'.");
        }
    }
}

/// <summary>What the conversation page asks for.</summary>
/// <param name="Act">"choose", "point", "back", or "close".</param>
/// <param name="Who">Who the player was talking to when they pressed.</param>
/// <param name="Line">Zero-based topic index.</param>
/// <param name="Id">The topic's id.</param>
/// <param name="Words">The topic's label as shown on the page.</param>
internal sealed record TalkRequest(string Act, string? Who = null, int Line = -1, string? Id = null, string? Words = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TalkRequest))]
internal sealed partial class TalkJson : JsonSerializerContext;
