using System.Text.Json;
using System.Text.Json.Serialization;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Presentation;

namespace Crossroads;

/// <summary>
/// The row of the hotbar that is on the screen while they play. The wheel sends only which place is chosen now: what lies there, with its
/// pictures, is sent until the page has it, and again when it changes.
/// </summary>
internal sealed class HotbarRow
{
    internal static UiIntent Intent { get; } = new("crossroads.hotbar", "crossroads.hotbar.v1");

    private readonly KeptPart lies = new();

    /// <summary>Writes the row, or null in a scene without a hotbar.</summary>
    internal uint Write(UiValueBuilder values, Stage stage)
    {
        if (stage.Hotbar is null) return values.Null();
        (string Text, string WhyNot, bool Chosen, string? Picture, bool Empty)[] places = [.. stage.AllOnHotbar()];
        lies.Now.Clear();
        Lies(lies.Now);
        bool sends = lies.IsToBeSent();
        return values.Object(
            ("revision", values.Number(lies.Revision)),
            ("lies", sends ? Lies(values) : values.Null()),
            ("chosen", values.Number(Array.FindIndex(places, place => place.Chosen))),
            ("whyNot", values.Array(Array.ConvertAll(places, place => values.String(place.WhyNot)))));

        uint Lies(UiValueBuilder into) => into.Array(Array.ConvertAll(places, place => into.Object(
            ("text", into.String(place.Text)), ("empty", into.Boolean(place.Empty)), ("picture", into.String(RustyWorlds.Presentation.Pictures.AddressOf(place.Picture))))));
    }

    /// <summary>Hears what the page has of it. That is nothing the player did.</summary>
    internal void Hear(in ProductInputEvent input)
    {
        if (Intent.TryRead(input, HotbarRowJson.Default.Kept, out Kept? page)) lies.Has(page.Act == "have" ? page.Revision : null);
    }

    /// <param name="Act">"have", or "want" when the page lacks it.</param>
    /// <param name="Revision">For "have", which.</param>
    internal sealed record Kept(string Act, int? Revision = null);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(HotbarRow.Kept))]
internal sealed partial class HotbarRowJson : JsonSerializerContext;
