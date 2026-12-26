using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Presentation;

/// <summary>What a game calls the things on the page of the pack. It is asked again whenever the page is written.</summary>
public interface IPackWords
{
    /// <summary>What stands above a side: "Your pack", "In the chest".</summary>
    string Title(Search search, bool own);

    /// <summary>What stands in a place, without how many: "Apples".</summary>
    string Call(in SearchLine line) => line.Name;

    /// <summary>What there is to say of it besides, such as whose it is, and what all of a pile weigh. Nothing is "".</summary>
    string About(in SearchLine line) => "";

    /// <summary>How full a side is: "7 of 12". Nothing is "".</summary>
    string Holds(Search search, bool own) => "";
}

/// <summary>
/// The facts that <c>ui/worlds-pack.ts</c> draws of what the player has open (<see cref="Search"/>), and what they do there with the
/// pointer. The page knows nothing by itself: it shows which place is chosen, and a click or a drag asks for the same as the keys.
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.pack"
/// Value="payload:worlds.pack.v1" /&gt;</c>.</para>
/// </summary>
public sealed class PackPage(IPackWords words)
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.pack", "worlds.pack.v1");

    /// <summary>What is said to a mere click on what somebody would mind (<see cref="UseKey.HoldForIt"/>).</summary>
    public string HoldForIt { get; init; } = "Somebody would mind that. Hold the button if you mean it.";

    private uint[] cells = [], marks = [], uses = [];

    /// <summary>Writes the page's facts into the game's own projection and returns their index there. With nothing open that is null, and nothing is worked out.</summary>
    /// <param name="values">What is written into.</param>
    /// <param name="search">What the player has open, or null in a scene where nothing holds anything.</param>
    /// <param name="said">What has to be said to them on the page itself, such as why nothing came of the last thing they did. Nothing is "".</param>
    /// <param name="keys">What the keys do, by the names they have now.</param>
    public uint Write(UiValueBuilder values, Search? search, string said = "", string keys = "")
    {
        ArgumentNullException.ThrowIfNull(values);
        if (search is not { IsOpen: true }) return values.Null();
        if (uses.Length != search.Offered.Count) uses = new uint[search.Offered.Count];
        for (int i = 0; i < uses.Length; i++)
        {
            Use use = search.Offered[i];
            uses[i] = values.Object(("verb", values.String(use.Verb.Name)), ("words", values.String(search.Says(i))), ("whyNot", values.String(use.WhyNot ?? "")), ("minded", values.Boolean(use.Minded)));
        }
        return values.Object(
            ("open", search.Showing is null ? values.Null() : Side(values, search, own: false)),
            ("own", Side(values, search, own: true)),
            ("onOwn", values.Boolean(search.OnOwn)),
            ("chosen", values.Number(search.Chosen)),
            ("many", values.Number(search.Many)),
            ("carried", search.Carried is Lot lot ? values.Object(("own", values.Boolean(search.CarriesOwn)), ("key", values.String(lot.Key)), ("words", values.String(Call(search, lot)))) : values.Null()),
            ("uses", values.Array(uses)),
            ("doing", values.Number(search.Doing)),
            ("said", values.String(said)),
            ("keys", values.String(keys)));
    }

    private string Call(Search search, in Lot lot)
    {
        foreach (SearchLine? there in (search.CarriesOwn ? search.Mine : search.Open).Places) if (there is SearchLine line && line.Lot.Is(lot)) return words.Call(line);
        return "";
    }

    private uint Side(UiValueBuilder values, Search search, bool own)
    {
        SearchSide side = own ? search.Mine : search.Open;
        int count = side.Places.Count;
        if (cells.Length != count) (cells, marks) = (new uint[count], new uint[count]);
        for (int i = 0; i < count; i++)
        {
            cells[i] = side.Places[i] is SearchLine line
                ? values.Object(("key", values.String(line.Lot.Key)), ("text", values.String(words.Call(line))), ("count", values.Number(line.Lot.Unique is null ? line.Lot.Count : 0)), ("about", values.String(words.About(line))))
                : values.Null();
            if (search.Carried is not null) marks[i] = values.String(search.WhyNotThere(own, i) ?? "");
        }
        return values.Object(
            ("title", values.String(words.Title(search, own))),
            ("holds", values.String(words.Holds(search, own))),
            ("columns", values.Number(side.Columns)),
            ("hasPlaces", values.Boolean(side.HasPlaces)),
            ("places", values.Array(cells)),
            // Only while they carry something: why each place won't take it, or "".
            ("whyNot", values.Array(search.Carried is null ? [] : marks)));
    }

    /// <summary>
    /// Does what the player asked for on the page, if the input is that. True when it was, and then why nothing came of it is in
    /// <paramref name="refused"/>. It says which thing it saw in the place it means, and when that has gone by now nothing is done.
    /// </summary>
    public bool Do(Search? search, in ProductInputEvent input, out Refusal? refused)
    {
        refused = null;
        if (!Intent.TryRead(input, PackJson.Default.PackRequest, out PackRequest? asked)) return false;
        // Something may have closed it since they clicked.
        if (search is { IsOpen: true }) refused = Do(search, asked);
        return true;
    }

    private Refusal? Do(Search search, PackRequest asked)
    {
        switch (asked.Act)
        {
            case "close": search.Close(); return null;
            case "let-go": search.LetGo(); return null;
            case "more": search.More(asked.Many); return null;
        }
        if (asked.Act == "sort")
        {
            if (search.OnOwn != asked.Own) search.Choose(asked.Own, 0);
            return search.Sort();
        }
        if (search.Point(asked.Own, asked.Place, asked.Key) is Refusal gone) return gone;
        switch (asked.Act)
        {
            case "choose": return null;
            case "pick": return search.Carried is null ? search.PickUp(asked.Half) : null;
            case "put": return search.PutDown();
            case "use":
                int use = 0;
                while (use < search.Offered.Count && (search.Offered[use].Verb.Name != asked.Verb || search.Says(use) != asked.Words)) use++;
                if (use == search.Offered.Count) return new(RefusalKind.Changed, "It isn't as it was any more.");
                return search.Offered[use] is { Minded: true, WhyNot: null } && !asked.Held ? new(RefusalKind.AgainstTheRules, HoldForIt) : search.Do(use);
            default: throw new JsonException($"The page of the pack asked for '{asked.Act}'.");
        }
    }
}

/// <summary>What the page asks for.</summary>
/// <param name="Act">"choose", "pick", "put" or "use" for the place it names, or "more", "let-go", "sort" and "close".</param>
/// <param name="Own">Whether that place is in their own pack.</param>
/// <param name="Place">Which one, counted from 0, or -1 for a list with nothing in it.</param>
/// <param name="Key">What the page showed there, or null for nothing.</param>
/// <param name="Many">How many more or fewer.</param>
/// <param name="Half">Whether to pick up half of it.</param>
/// <param name="Verb">Which of the uses, and in what words the page had it.</param>
/// <param name="Words">See there.</param>
/// <param name="Held">Whether they held the button down, as they have to for what somebody would mind.</param>
internal sealed record PackRequest(string Act, bool Own = false, int Place = -1, string? Key = null, int Many = 0, bool Half = false, string? Verb = null, string? Words = null, bool Held = false);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PackRequest))]
internal sealed partial class PackJson : JsonSerializerContext;
