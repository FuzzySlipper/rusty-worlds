using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using Rusty.Engine.Mechanics;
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

    /// <summary>
    /// Its picture, as a file of the game's content: "pictures/apple.png" (<see cref="Pictures"/>). Null is none, and then the name alone stands there. The name stays on the page
    /// with a picture too, for whoever can't see it. The same picture follows the pointer in a drag.
    /// </summary>
    string? Picture(in SearchLine line) => null;

    /// <summary>What there is to say of it besides, such as whose it is, and what all of a pile weigh. Nothing is "".</summary>
    string About(in SearchLine line) => "";

    /// <summary>Optional richer hover/focus tooltip (stat comparisons, effects, lore). Nothing is "".</summary>
    string Tooltip(in SearchLine line) => "";

    /// <summary>Optional rarity tag (`common`, `uncommon`, `rare`, `unique`, or game-defined). Nothing is "".</summary>
    string Rarity(in SearchLine line) => "";

    /// <summary>Optional currency readout shown beside a side's header (such as "142 gp"). Nothing is "".</summary>
    string Currency(Search search, bool own) => "";

    /// <summary>How full a side is: "7 of 12". Nothing is "".</summary>
    string Holds(Search search, bool own) => "";

    /// <summary>How much of what a side can hold is in it, for a bar beside those words: (7, 12). Null is no bar. With more than it can hold the bar is full, and has the class <c>over</c>.</summary>
    (double Has, double Most)? Load(Search search, bool own) => null;

    /// <summary>
    /// What stands in the corner of a place whatever lies there, counted from 0, such as its number on the hotbar. Nothing is "".
    /// </summary>
    string Mark(Search search, bool own, int place) => "";

    /// <summary>
    /// What stands beside the places for what they wear (<see cref="Search.Gear"/>), line by line, such as "Armour 12" and "Warmth 3".
    /// </summary>
    IReadOnlyList<string> Wears(Search search) => [];

    /// <summary>What the button for sorting a side says. With "" the page has its own word. Say there what it leaves alone.</summary>
    string Sort(Search search, bool own) => "";
}

/// <summary>
/// The facts that <c>ui/worlds-pack.ts</c> draws of what the player has open (<see cref="Search"/>), and what they do there with the
/// pointer. The page knows nothing by itself: it shows which place is chosen, and a click or a drag asks for the same as the keys.
/// <para>What lies on the two sides is sent until the page says that it has it, and then not again before it changes. So a step from
/// one place to the next sends the new line and not the whole pack. A page that has just come asks for it.</para>
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.pack"
/// Value="payload:worlds.pack.v1" /&gt;</c>.</para>
/// </summary>
public sealed class PackPage(IPackWords words)
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.pack", "worlds.pack.v1");

    /// <summary>What is said to a mere click on what somebody would mind (<see cref="UseKey.HoldForIt"/>).</summary>
    public string HoldForIt { get; init; } = "Somebody would mind that. Hold the button if you mean it.";

    private readonly KnownPictures pictures = new();
    private uint[] cells = [], corners = [], marks = [], uses = [], filters = [], worn = [], wornMarks = [];
    // What lies on the two sides.
    private readonly KeptPart sides = new();
    // The last press on one of its buttons for a use, and what came of it.
    private (long Number, Refusal? Refused)? heard;

    /// <summary>Writes the page's facts into the game's own projection and returns their index there. With nothing open that is null, and nothing is worked out.</summary>
    /// <param name="values">What is written into.</param>
    /// <param name="search">What the player has open, or null in a scene where nothing holds anything.</param>
    /// <param name="said">What has to be said to them on the page itself, such as why nothing came of the last thing they did. Nothing is "".</param>
    /// <param name="keys">What the keys do, by the names they have now.</param>
    public uint Write(UiValueBuilder values, Search? search, string said = "", string keys = "")
    {
        ArgumentNullException.ThrowIfNull(values);
        if (search is not { IsOpen: true })
        {
            sides.Has(null);
            return values.Null();
        }
        sides.Now.Clear();
        Sides(sides.Now, search);
        bool sends = sides.IsToBeSent();
        if (uses.Length != search.Offered.Count) uses = new uint[search.Offered.Count];
        for (int i = 0; i < uses.Length; i++)
        {
            Use use = search.Offered[i];
            uses[i] = values.Object(("verb", values.String(use.Verb.Name)), ("words", values.String(search.Says(i))), ("whyNot", values.String(use.WhyNot ?? "")), ("minded", values.Boolean(use.Minded)));
        }
        if (filters.Length != search.Filters.Count) filters = new uint[search.Filters.Count];
        for (int i = 0; i < filters.Length; i++) filters[i] = values.String(search.Filters[i].Name);
        return values.Object(
            ("revision", values.Number(sides.Revision)),
            ("sides", sends ? Sides(values, search) : values.Null()),
            ("onOwn", values.Boolean(search.OnOwn)),
            ("chosen", values.Number(search.Chosen)),
            ("chosenWorn", values.Number(search.ChosenWorn)),
            ("many", values.Number(search.Many)),
            ("carried", search.Carried is Lot lot ? values.Object(("own", values.Boolean(search.CarriesOwn)), ("key", values.String(lot.Key)), ("words", values.String(Call(search, lot)))) : values.Null()),
            ("uses", values.Array(uses)),
            ("doing", values.Number(search.Doing)),
            ("filters", values.Array(filters)),
            ("filter", values.Number(search.Filter)),
            ("said", values.String(said)),
            ("keys", values.String(keys)));
    }

    private uint Sides(UiValueBuilder values, Search search) => values.Object(
        ("open", search.Showing is null ? values.Null() : Side(values, search, own: false)),
        ("own", Side(values, search, own: true)),
        ("worn", search.Mine.Worn.Count == 0 ? values.Null() : Worn(values, search)));

    private uint Worn(UiValueBuilder values, Search search)
    {
        IReadOnlyList<WornPlace> places = search.Mine.Worn;
        if (worn.Length != places.Count) (worn, wornMarks) = (new uint[places.Count], new uint[places.Count]);
        for (int i = 0; i < worn.Length; i++)
        {
            GearPlace at = places[i].Place;
            worn[i] = values.Object(("id", values.String(at.Id.Value)), ("name", values.String(at.Name)), ("column", values.Number(at.Column)), ("row", values.Number(at.Row)), ("holds", places[i].Line is SearchLine line ? Cell(values, search, line) : values.Null()));
            if (search.Carried is not null) wornMarks[i] = values.String(search.WhyNotThere(i) ?? "");
        }
        IReadOnlyList<string> lines = words.Wears(search);
        uint[] says = new uint[lines.Count];
        for (int i = 0; i < says.Length; i++) says[i] = values.String(lines[i]);
        return values.Object(("places", values.Array(worn)), ("lines", values.Array(says)), ("whyNot", values.Array(search.Carried is null ? [] : wornMarks)));
    }

    private uint Cell(UiValueBuilder values, Search search, SearchLine line)
    {
        string tooltip = words.Tooltip(line);
        string rarity = words.Rarity(line);
        return values.Object(
            ("key", values.String(line.Lot.Key)),
            ("text", values.String(words.Call(line))),
            ("picture", values.String(pictures.AddressOf(words.Picture(line)))),
            ("count", values.Number(line.Lot.Unique is null ? line.Lot.Count : 0)),
            ("about", values.String(words.About(line))),
            ("tooltip", values.String(tooltip)),
            ("rarity", values.String(rarity)),
            ("faded", values.Boolean(search.Fades(line.Lot))));
    }

    private string Call(Search search, in Lot lot)
    {
        foreach (WornPlace on in search.Mine.Worn) if (on.Line is SearchLine line && line.Lot.Is(lot)) return words.Call(line);
        foreach (SearchLine? there in (search.CarriesOwn ? search.Mine : search.Open).Places) if (there is SearchLine line && line.Lot.Is(lot)) return words.Call(line);
        return "";
    }

    private uint Side(UiValueBuilder values, Search search, bool own)
    {
        SearchSide side = own ? search.Mine : search.Open;
        int count = side.Places.Count;
        if (cells.Length != count) (cells, corners, marks) = (new uint[count], new uint[count], new uint[count]);
        for (int i = 0; i < count; i++)
        {
            cells[i] = side.Places[i] is SearchLine line ? Cell(values, search, line) : values.Null();
            corners[i] = values.String(side.HasPlaces ? words.Mark(search, own, i) : "");
            if (search.Carried is not null) marks[i] = values.String(search.WhyNotThere(own, i) ?? "");
        }
        return values.Object(
            ("title", values.String(words.Title(search, own))),
            ("currency", values.String(words.Currency(search, own))),
            ("holds", values.String(words.Holds(search, own))),
            ("load", words.Load(search, own) is (double has, double most) ? values.Object(("has", values.Number(has)), ("most", values.Number(most))) : values.Null()),
            ("columns", values.Number(side.Columns)),
            ("hasPlaces", values.Boolean(side.HasPlaces)),
            ("sort", values.String(side.HasPlaces ? words.Sort(search, own) : "")),
            ("places", values.Array(cells)),
            ("marks", values.Array(corners)),
            // Only while they carry something: why each place won't take it, or "".
            ("whyNot", values.Array(search.Carried is null ? [] : marks)));
    }

    /// <summary>
    /// Does what the player asked for on the page, if the input is that. True when it was, and then why nothing came of it is in
    /// <paramref name="refused"/>. It says which thing it saw in the place it means, and what they carried, and when that has gone by now
    /// nothing is done. When the page itself says what it has or asks for what it lacks, that is heard here too, but it is nothing the
    /// player did, and the answer is false.
    /// </summary>
    public bool Do(Search? search, in ProductInputEvent input, out Refusal? refused)
    {
        refused = null;
        if (!Intent.TryRead(input, PackJson.Default.PackRequest, out PackRequest? asked)) return false;
        if (asked.Act is "have" or "want")
        {
            sides.Has(asked.Act == "have" ? asked.Revision : null);
            return false;
        }
        // A game's own menu opens it with its tab.
        if (asked.Act == "open")
        {
            if (search is { IsOpen: false }) refused = search.ShowPack();
            return true;
        }
        // Something may have closed it since they clicked.
        if (search is not { IsOpen: true }) return true;
        // One press is done once, however often it arrives: there may be enough left to do the same again.
        if (asked.Press is long again && heard is { } last && last.Number == again) refused = last.Refused;
        else
        {
            refused = Do(search, asked);
            if (asked.Press is long number) heard = (number, refused);
        }
        return true;
    }

    private Refusal? Do(Search search, PackRequest asked)
    {
        switch (asked.Act)
        {
            case "back": search.Back(); return null;
            case "close": search.Close(); return null;
            case "let-go": search.LetGo(); return null;
            case "more": search.More(asked.Many); return null;
            case "filter":
                if (asked.Filter < search.Filters.Count) search.Filter = Math.Max(-1, asked.Filter);
                return null;
        }
        if (asked.Act == "sort")
        {
            if (search.OnOwn != asked.Own) search.Choose(asked.Own, 0);
            return search.Sort();
        }
        // They may have let go of it by now, or carry something else.
        if (asked.Act is "put" or "use" && search.Carried?.Key != asked.Carries) return new(RefusalKind.Changed, "It isn't there any more.");
        if ((asked.Worn is string on ? search.Point(EquipmentSlotId.Parse(on), asked.Key) : search.Point(asked.Own, asked.Place, asked.Key)) is Refusal gone)
        {
            if (asked.Dragged) search.LetGo();
            return gone;
        }
        switch (asked.Act)
        {
            case "choose": return null;
            case "pick": return search.Carried is null ? search.PickUp(asked.Half) : null;
            // What somebody would mind stays in their hand, and the button for it is there to be held.
            case "put" when search.Offered.Count > 0 && IsMinded(search.Offered[search.Doing]): return new(RefusalKind.AgainstTheRules, HoldForIt);
            case "put":
                Refusal? refused = search.PutDown();
                // The button of the mouse is up, so what was dragged can't stay in their hand: it lies where it was.
                if (refused is not null && asked.Dragged) search.LetGo();
                return refused;
            case "use":
                int use = 0;
                while (use < search.Offered.Count && (search.Offered[use].Verb.Name != asked.Verb || search.Says(use) != asked.Words)) use++;
                if (use == search.Offered.Count) return new(RefusalKind.Changed, "It isn't as it was any more.");
                return IsMinded(search.Offered[use]) && !asked.Held ? new(RefusalKind.AgainstTheRules, HoldForIt) : search.Do(use);
            default: throw new JsonException($"The page of the pack asked for '{asked.Act}'.");
        }

        static bool IsMinded(in Use use) => use is { Minded: true, WhyNot: null };
    }
}

/// <summary>What the page asks for.</summary>
/// <param name="Act">"choose", "pick", "put" or "use" for the place it names, or "more", "filter", "let-go", "sort", "back", "close" and "open". By itself the page says "have" and "want".</param>
/// <param name="Own">Whether that place is in their own pack.</param>
/// <param name="Place">Which one, counted from 0, or -1 for a list with nothing in it.</param>
/// <param name="Key">What the page showed there, or null for nothing.</param>
/// <param name="Many">How many more or fewer.</param>
/// <param name="Half">Whether to pick up half of it.</param>
/// <param name="Verb">Which of the uses, and in what words the page had it.</param>
/// <param name="Words">See there.</param>
/// <param name="Held">Whether they held the button down, as they have to for what somebody would mind.</param>
/// <param name="Carries">What they carried then, by its key, for "put" and "use", or null for nothing.</param>
/// <param name="Dragged">Whether "put" is the end of a drag. What can't lie there goes back then.</param>
/// <param name="Revision">For "have", the number of the two sides that the page has now.</param>
/// <param name="Worn">Which of the places for what is worn it is, by its id, and then <paramref name="Place"/> is none. Null for all others.</param>
/// <param name="Filter">For "filter", which one is on from now on, or -1 for none.</param>
/// <param name="Press">For "use", which press on a button it is. No two have the same number.</param>
internal sealed record PackRequest(string Act, bool Own = false, int Place = -1, string? Key = null, int Many = 0, bool Half = false, string? Verb = null, string? Words = null, bool Held = false,
    string? Carries = null, bool Dragged = false, int Revision = 0, string? Worn = null, int Filter = -1, long? Press = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PackRequest))]
internal sealed partial class PackJson : JsonSerializerContext;
