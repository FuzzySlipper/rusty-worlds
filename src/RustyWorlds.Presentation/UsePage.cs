using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts that <c>ui/worlds-use.ts</c> draws when the player opens the list of things they can do with a person or object
/// (<see cref="UseKey.Showing"/>): numbered lines that can be clicked, chosen by number key, arrow key or controller, with
/// dimmed lines still reachable and saying why.
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.use"
/// Value="payload:worlds.use.v1" /&gt;</c>.</para>
/// </summary>
public sealed class UsePage
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.use", "worlds.use.v1");

    /// <summary>What is said to a mere click on what somebody would mind (<see cref="UseKey.HoldForIt"/>).</summary>
    public string HoldForIt { get; init; } = "Somebody would mind that. Hold the button if you mean it.";

    private uint[] lines = [];

    /// <summary>Writes the menu's facts into the projection, or null while no list is open.</summary>
    public uint Write(UiValueBuilder values, UseKey? key, string title, Func<string, string, Refusal?> wouldRefuse, Func<int, string>? numberLabel = null, string said = "", string keys = "")
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(wouldRefuse);
        if (key?.Showing is not string thing || key.Shown.Count == 0) return values.Null();
        IReadOnlyList<Use> shown = key.Shown;
        if (lines.Length != shown.Count) lines = new uint[shown.Count];
        string chosenWhy = "";
        for (int i = 0; i < shown.Count; i++)
        {
            Use one = shown[i];
            string whyNot = wouldRefuse(thing, one.Verb.Name)?.Why ?? "";
            if (i == key.Chosen) chosenWhy = whyNot;
            string label = i < 9 ? (numberLabel?.Invoke(i + 1) ?? $"{i + 1}") : "";
            lines[i] = values.Object(
                ("label", values.String(label)),
                ("verb", values.String(one.Verb.Name)),
                ("words", values.String(one.Words)),
                ("whyNot", values.String(whyNot)),
                ("minded", values.Boolean(one.Minded)));
        }
        return values.Object(
            ("thing", values.String(thing)),
            ("title", values.String(title)),
            ("chosen", values.Number(key.Chosen)),
            ("lines", values.Array(lines)),
            ("said", values.String(said.Length > 0 ? said : chosenWhy)),
            ("keys", values.String(keys)));
    }

    /// <summary>Handles what the player asked for on the use menu page. True when the input belonged to this page.</summary>
    public bool Do(UseKey? key, in ProductInputEvent input, out Refusal? refused)
    {
        refused = null;
        if (!Intent.TryRead(input, UseJson.Default.UseRequest, out UseRequest? asked)) return false;
        if (key?.Showing is not string thing) return true;
        switch (asked.Act)
        {
            case "back" or "close":
                key.Close();
                return true;
            case "point":
                if (asked.Thing == thing && asked.Line >= 0 && asked.Line < key.Shown.Count) key.Move(asked.Line - key.Chosen);
                return true;
            case "choose":
                if (asked.Thing != thing)
                {
                    refused = new(RefusalKind.Changed, "It isn't as it was any more.");
                    return true;
                }
                int index = -1;
                if (asked.Verb is not null && asked.Words is not null)
                {
                    for (int i = 0; i < key.Shown.Count; i++)
                        if (key.Shown[i].Verb.Name == asked.Verb && key.Shown[i].Words == asked.Words)
                        {
                            index = i;
                            break;
                        }
                }
                else if (asked.Line >= 0 && asked.Line < key.Shown.Count)
                {
                    index = asked.Line;
                }
                if (index < 0)
                {
                    refused = new(RefusalKind.Changed, "It isn't as it was any more.");
                    return true;
                }
                if (key.Shown[index].Minded && !asked.Held && key.WouldRefuse?.Invoke(thing, key.Shown[index].Verb.Name) is null)
                {
                    refused = new(RefusalKind.AgainstTheRules, HoldForIt);
                    return true;
                }
                refused = key.Choose(index);
                return true;
            default:
                throw new JsonException($"The use menu page asked for '{asked.Act}'.");
        }
    }
}

/// <summary>What the use menu page asks for.</summary>
/// <param name="Act">"choose", "point", "back", or "close".</param>
/// <param name="Thing">The thing id shown when the player clicked.</param>
/// <param name="Line">Zero-based line index.</param>
/// <param name="Verb">The verb name shown on that line.</param>
/// <param name="Words">The label shown on that line.</param>
/// <param name="Held">Whether the button was held down for a minded action.</param>
internal sealed record UseRequest(string Act, string? Thing = null, int Line = -1, string? Verb = null, string? Words = null, bool Held = false);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(UseRequest))]
internal sealed partial class UseJson : JsonSerializerContext;
