using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Reading;

namespace Crossroads.Street;

/// <summary>What the well has told the player once, in its words of then.</summary>
/// <param name="About">Of what.</param>
/// <param name="At">When, in seconds of play.</param>
/// <param name="Words">What it said.</param>
internal sealed record Told(string About, double At, string Words);

/// <summary>
/// What becomes of the ring and of the neighbour's key, and how the well tells it. Worlds has what happened (<see cref="Histories"/>), and every sentence is
/// said here. What the player was told is something else than what is so: it stays in their journal as they were told it.
/// </summary>
/// <param name="street">The street.</param>
/// <param name="time">Its hours.</param>
/// <param name="saved">What the player has been told, as a save has it.</param>
internal sealed class StreetTales(Street street, StreetTime time, IReadOnlyList<Told>? saved = null) : IHistoryRules
{
    internal const string Ring = "ring", Key = "key", Box = "box";

    /// <summary>What happens to things in the street beside what Worlds has a word for.</summary>
    internal const string LayThere = "lay there", Sold = "sold", Cleared = "put away", TakenAway = "taken away with what lay about";

    private static readonly (string Phrase, Vector3 At)[] inTheStreet =
    [
        ("by the well", StreetMap.AtWell), ("before the gate", new(0, 0, -5)), ("under the board", StreetMap.AtBoard), ("by the shop's door", StreetMap.Rooms[0].Out), ("before the shop's counter", StreetMap.AtCounter),
        ("by the barrel", StreetMap.AtBarrel), ("by the house's door", StreetMap.Rooms[1].Out), ("by the inn's door", StreetMap.Rooms[2].Out), ("by the small door in the wall", new(3.5f, 0, -5)), ("in the middle of the street", new(0, 0, 2)), ("at the end of the street", StreetMap.PlayerStart),
    ],
    outside = [("outside the wall, before the gate", new(0, 0, -7.5f)), ("outside, where the dead traveller lies", StreetMap.Lies), ("outside, by the fox's den", StreetMap.Den)];

    private readonly List<Told> told = [.. saved ?? []];
    internal IReadOnlyList<Told> Told => told;

    string IHistoryRules.Call(in Holder who) => who.Person is ActorId one ? street.NameOf(one) : who.Thing!.Split('#', '-')[0] == StreetGoods.Bag ? StreetGoods.Bag : who.Thing!;

    /// <summary>A place that somebody can go to and find it.</summary>
    public string Call(in Spot where)
    {
        Vector3 at = where.Feet;
        foreach (Room room in StreetMap.Rooms) if (room.Has(at)) return room.Whose == StreetOwners.Shop ? "in the shop" : room.Whose == StreetOwners.House ? "in the house" : "in the inn";
        return (at.Z < StreetMap.WallZ ? outside : inTheStreet).MinBy(one => Vector2.DistanceSquared(new(one.At.X, one.At.Z), new(at.X, at.Z))).Phrase;
    }

    void IHistoryRules.Warn(string what) => street.Warned.Add(what);

    /// <summary>Has the well tell of one of them, and keeps what it said.</summary>
    internal string Tell(string about)
    {
        string words = Say(about);
        // Asked twice in a row it says the same, and that is no news.
        if (told.FindLast(one => one.About == about)?.Words != words) told.Add(new(about, street.Played, words));
        string id = IdOf(about);
        string all = Text(id)!.Words;
        street.Journal.Reads(id, all.LastIndexOf(When(told.FindLast(one => one.About == about)!.At), StringComparison.Ordinal));
        return $"The well says: \"{words}\"";
    }

    private static string IdOf(string about) => $"well-{about}";

    /// <summary>Everything that the well has said of one of them, as the journal has it.</summary>
    internal Text? Text(string id)
    {
        Told[] its = [.. told.Where(one => IdOf(one.About) == id)];
        return its.Length == 0 ? null : new(id, $"The {its[0].About}, as the well tells it", string.Join("\n\n", its.Select(one => $"{When(one.At)}\n{one.Words}"))) { By = "the well", Under = StreetTexts.FromTheWell };
    }

    internal string When(double at) => $"Day {Day(at)}, {Clock(at)}";
    private int Day(double at) => (int)Math.Floor(time.At(at) / 24) + 1;
    private string Clock(double at) => StreetWords.Time(time.At(at) % 24);

    /// <summary>What has become of it, from the first to the last, and where it is.</summary>
    private string Say(string about)
    {
        // It is followed from the first time that somebody looks at it, and until it is moved there is nothing more to tell.
        if (street.Goods.Containers.Histories!.Of(about) is not { Ever: > 1 } its) return $"The {about} lies where it always lay, {(about == Ring ? "on the table in the house" : "on my edge")}, and nobody has touched it.";
        List<string> says = [$"The {about} lay {(about == Ring ? "on the table in the house" : "on my edge")}."];
        int day = 0;
        for (int i = 1; i < its.Lines.Count; i++)
        {
            if (i == 1 && its.Missing > 0)
            {
                says.Add(its.Missing == 1 ? "Then it changed hands once." : $"Then it changed hands {its.Missing} times.");
                day = 0;
            }
            Happened line = its.Lines[i];
            string words = $"{(Day(line.At) == day ? "at" : $"on day {Day(line.At)} at")} {Clock(line.At)} {Does(line, its.Lines[i - 1])}.";
            says.Add(char.ToUpperInvariant(words[0]) + words[1..]);
            day = Day(line.At);
        }
        says.Add(its.IsOver ? "Nobody will see it again." : its.Last.In switch
        {
            { Person: ActorId who } => who == street.Player ? "You have it." : $"The {its.Last.InName} has it now.",
            { Thing: string thing } => its.Last.InName is StreetGoods.Bag || thing == about ? $"It lies {its.Last.WhereName} now." : $"It is {Inside(thing, its.Last.WhereName)} now.",
            _ => "",
        });
        return string.Join(' ', says);
    }

    private string Does(Happened line, Happened before)
    {
        string? by = line.By is not ActorId who ? null : who == street.Player ? "you" : $"the {line.ByName}";
        string from = before.In is { Thing: string thing } && thing is not (Ring or Key) ? before.InName == StreetGoods.Bag ? " out of a bag" : $" from the {before.InName}" : before.In is { Person: ActorId had } && had != line.By ? $" from {(had == street.Player ? "you" : $"the {before.InName}")}" : "";
        string to = line.In is { Person: ActorId gets } ? gets == street.Player ? "you" : $"the {line.InName}" : $"the {line.InName}";
        return line.What switch
        {
            Became.Taken when by is not null => $"{by} took it{from}",
            Became.Stolen when by is not null => $"{by} took it{from}, and it wasn't {(by == "you" ? "yours" : "theirs")} to take",
            Became.PutIn when by is not null => $"{by} put it into {to}",
            Became.PutDown when by is not null => $"{by} put it down {line.WhereName}",
            Became.Given when by is not null => $"{by} gave it to {to}",
            Sold when by is not null => $"{by} sold it to the shop",
            Cleared when by is not null => $"{by} put it into the box at the inn",
            _ when line.IsEnd => $"it was {line.What}",
            _ => $"it went to {to}",
        };
    }

    private static string Inside(string thing, string? where) => thing switch { "shelf" => "on the shelf in the shop", Box => "in the box at the inn", _ => $"in the {thing} {where}" };
}

/// <summary>The well, which knows what has become of the ring and of the key, and tells whoever plays.</summary>
internal sealed class WellAsked(Street street) : IOffersUses
{
    private static readonly Use Ring = new(new("ask-ring", "Asks the well what has become of the ring."), "Ask the well about the ring"), Key = new(new("ask-key", "Asks the well what has become of the neighbour's key."), "Ask the well about the key");
    public IReadOnlyList<Verb> Verbs { get; } = [Ring.Verb, Key.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (asking.Who != street.Player) return;
        uses.Add(Ring);
        uses.Add(Key);
    }

    public string? Do(in Asking asking, Verb verb) => street.AsksWell(asking, verb == Ring.Verb ? StreetTales.Ring : StreetTales.Key);
}
