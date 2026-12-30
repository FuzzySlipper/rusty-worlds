using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts that <c>ui/worlds-hotbar.ts</c> draws while the player can fill their hotbar and the ring of their own
/// (<see cref="Arranging"/>): all places with the empty ones, what would become of each, and what they carry. It is shown while they
/// fill them, and also over an open pack or ring, for something can be dragged there from both.
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.hotbar"
/// Value="payload:worlds.hotbar.v1" /&gt;</c>.</para>
/// <para>What lies on the rows is sent only until the page says that it has it, as with the pack.</para>
/// </summary>
public sealed class HotbarPage
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.hotbar", "worlds.hotbar.v1");

    private readonly KnownPictures pictures = new();
    // What lies on the rows and in their hand.
    private readonly KeptPart kept = new();

    /// <summary>Writes the page's facts into the game's own projection and returns their index there, which is null while it isn't shown.</summary>
    /// <param name="values">What is written into.</param>
    /// <param name="arranging">The rows, or null in a scene without a hotbar.</param>
    /// <param name="shows">Whether they are shown although nobody is filling them, because the pack or the ring is open.</param>
    /// <param name="label">What stands before a place, by its row, counted from 0, and its number, such as the key it has.</param>
    /// <param name="said">What has to be said to them there, such as why nothing came of the last thing they did. Nothing is "".</param>
    /// <param name="keys">What the keys do, by the names they have now.</param>
    public uint Write(UiValueBuilder values, Arranging? arranging, bool shows, Func<int, int, string> label, string said = "", string keys = "")
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(label);
        if (arranging is null || !arranging.IsOpen && !shows)
        {
            kept.Has(null);
            return values.Null();
        }
        kept.Now.Clear();
        Rows(kept.Now, arranging, label);
        bool sends = kept.IsToBeSent();
        return values.Object(
            ("revision", values.Number(kept.Revision)),
            ("lies", sends ? Rows(values, arranging, label) : values.Null()),
            ("open", values.Boolean(arranging.IsOpen)),
            ("row", values.Number(arranging.Row)),
            ("place", values.Number(arranging.Place)),
            ("said", values.String(said.Length > 0 ? said : arranging.Said)),
            ("keys", values.String(keys)));
    }

    private uint Rows(UiValueBuilder values, Arranging arranging, Func<int, int, string> label)
    {
        Laying? inHand = arranging.InHand;
        uint[] rows = new uint[arranging.Rows.Count];
        for (int row = 0; row < rows.Length; row++)
        {
            uint[] places = new uint[arranging.Rows[row].Row.Count];
            for (int i = 0; i < places.Length; i++)
                places[i] = values.Object(
                    ("label", values.String(label(row, i + 1))),
                    ("key", arranging.KeyOf(row, i + 1) is string key ? values.String(key) : values.Null()),
                    ("text", values.String(arranging.Says(row, i + 1))),
                    ("picture", values.String(pictures.AddressOf(arranging.PictureOn(row, i + 1)))),
                    // The same request can lie on two places, and only one of them is in their hand.
                    ("carried", values.Boolean(inHand is not null && (inHand.From is (int, int) from ? from == (row, i + 1) : inHand.Lot is Lot lot && arranging.Rows[row].Row.Pile(i + 1)?.Key == lot.Key))),
                    ("whyNot", values.String(inHand is null ? "" : arranging.WhyNot(inHand, row, i + 1) ?? "")),
                    // What lies there now is named before they let go.
                    ("becomes", values.String(inHand is null ? "" : arranging.Becomes(inHand, row, i + 1))));
            rows[row] = values.Object(("name", values.String(arranging.Rows[row].Name)), ("places", values.Array(places)));
        }
        return values.Object(
            ("rows", values.Array(rows)),
            ("carried", inHand is null ? values.Null() : values.Object(("key", values.String(inHand.Key)), ("words", values.String(arranging.Call(inHand.Asks, inHand.Lot))), ("picture", values.String(pictures.AddressOf(arranging.PictureOf(inHand)))))));
    }

    /// <summary>
    /// Does what the player asked for on the page, if the input is that. True when it was, and then why nothing came of it is in
    /// <paramref name="refused"/>. It says what it saw on the place it means, and when that has changed by now nothing is done.
    /// When the page itself says what it has or asks for what it lacks, that is heard here too, but it is nothing the player did, and the answer is false.
    /// </summary>
    public bool Do(Arranging? arranging, in ProductInputEvent input, out Refusal? refused)
    {
        refused = null;
        if (!Intent.TryRead(input, HotbarJson.Default.HotbarRequest, out HotbarRequest? asked)) return false;
        if (asked.Act is "have" or "want")
        {
            kept.Has(asked.Act == "have" ? asked.Revision : null);
            return false;
        }
        if (arranging is not null) refused = Do(arranging, asked);
        return true;
    }

    private static Refusal? Do(Arranging arranging, HotbarRequest asked)
    {
        switch (asked.Act)
        {
            case "back": arranging.Back(); return null;
            case "close": arranging.Close(); return null;
            case "let-go": arranging.LetGo(); return null;
            case "put": return arranging.Drop(asked.Row, asked.Place, asked.Key, asked.Carries);
            case "choose" or "pick" or "empty":
                if (arranging.Point(asked.Row, asked.Place, asked.Key) is Refusal gone) return gone;
                if (!arranging.IsOpen)
                {
                    arranging.Open();
                    arranging.Point(asked.Row, asked.Place, asked.Key);
                }
                return asked.Act == "pick" ? arranging.Carried is null ? arranging.PickUp() : null : asked.Act == "empty" ? arranging.Empty() : null;
            default: throw new JsonException($"The page of the hotbar asked for '{asked.Act}'.");
        }
    }
}

/// <summary>What the page asks for.</summary>
/// <param name="Act">"choose", "pick", "put" or "empty" for the place it names, or "let-go", "back" and "close". "have" and "want" are the page's own: which revision of what lies there it has, or that it lacks it.</param>
/// <param name="Row">Which row, counted from 0.</param>
/// <param name="Place">Which place of it, counted from 1.</param>
/// <param name="Key">What the page showed there, or null for nothing.</param>
/// <param name="Carries">For "put", what they carried by its key.</param>
/// <param name="Revision">For "have", which.</param>
internal sealed record HotbarRequest(string Act, int Row = 0, int Place = 0, string? Key = null, string? Carries = null, int? Revision = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(HotbarRequest))]
internal sealed partial class HotbarJson : JsonSerializerContext;
