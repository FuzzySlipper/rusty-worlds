using System.Globalization;
using System.Numerics;
using RustyWorlds.Playing;

namespace RustyWorlds.Maps;

/// <summary>
/// The compass and the maps by typing: what there is to point to and which way it lies, and the player's own marks. None of it takes time in
/// the world.
/// </summary>
internal static class MapWords
{
    internal const string Compass = "compass", Map = "map";
    private const string Mark = "mark", Change = "change", Remove = "remove", At = "at";

    /// <summary>What there is to type in a game with maps, besides "map" by itself.</summary>
    internal static IEnumerable<Command> For(ITypedGame game)
    {
        if (game.Maps is null) yield break;
        yield return new(Compass, "Tells which way you face, and which way everything lies that your compass points to.");
        yield return new($"{Map} [which]", "Tells what is on one of your maps: 'map cellar'.");
        yield return new($"{Map} {Mark} [where] <words>", "Puts a mark of your own on the map, with what you write on it: 'map mark Left is water' where you stand, 'map mark 20 north Way on' so many metres off, or 'map mark at well Good water'.");
        yield return new($"{Map} {Change} <number> <words>", "Writes something else on a mark of yours: 'map change 2 Dry now'.");
        yield return new($"{Map} {Remove} <number>", "Asks whether to take a mark of yours off the map for good. 'map remove 2 yes' does it.");
    }

    /// <summary>Whether a line changes what is on a map, and doesn't only read it.</summary>
    internal static bool Changes(string[] words) => words.Length > 1 && words[0].Equals(Map, StringComparison.OrdinalIgnoreCase) && words[1].ToLowerInvariant() is Mark or Change or Remove && !Certain.Asks(words, Remove);

    /// <summary>Does what a line asks that begins with one of the two.</summary>
    /// <param name="answer">The answer so far.</param>
    /// <param name="game">The game that is typed at.</param>
    /// <param name="words">The line, word by word.</param>
    /// <param name="drawn">The ground they have seen, drawn with letters.</param>
    internal static Answer Do(Answer answer, ITypedGame game, string[] words, Map? drawn)
    {
        MapBook book = game.Maps!;
        // Which way they face the game itself says: it may have turned them since the last step.
        MapPlace here = book.Rules.Here with { Yaw = game.Yaw };
        if (words[0].Equals(Compass, StringComparison.OrdinalIgnoreCase))
        {
            string faces = $"You face {Bearing.WindOf(here.Yaw)}.";
            if (words.Length > 1) return Refuse(new(RefusalKind.NoSuchCommand, "It isn't asked for in this way.") { Meant = [Compass] });
            return book.Sheet(here.Map) is null ? answer with { Came = $"{faces} {book.Rules.WhyNone}", Points = [] } : answer with { Came = faces, Points = Points(here.Map!, all: false) };
        }
        if (words.Length == 1)
            return book.Sheet(here.Map) is MapSheet on ? answer with { Came = $"Your map: {on.Name}.", Map = drawn, Points = Points(on.Id, all: true) }
                : drawn is null ? Refuse(new(RefusalKind.AgainstTheRules, book.Rules.WhyNone)) : answer with { Came = book.Rules.WhyNone, Map = drawn };
        string what = words[1].ToLowerInvariant();
        if (what == Mark)
        {
            if (book.Sheet(here.Map) is null) return Refuse(new(RefusalKind.AgainstTheRules, book.Rules.WhyNone));
            (Vector3 at, int from) = Where(words);
            return book.Add(here.Map!, at, string.Join(' ', words[from..])) is Refusal no ? Refuse(no with { Meant = [$"{Map} {Mark} Left is water"] }) : answer with { Came = $"On your map: {Of(book.Marks[^1])}.", Points = [] };
        }
        if (what is Change or Remove && words.Length > 2)
        {
            if (!int.TryParse(words[2].StartsWith("mark-", StringComparison.OrdinalIgnoreCase) ? words[2][5..] : words[2], NumberStyles.None, CultureInfo.InvariantCulture, out int number)) return Refuse(NoMark(words[2]));
            MapMark? was = book.Marks.FirstOrDefault(one => one.Number == number);
            if (was is null) return Refuse(NoMark(words[2]));
            bool? sure = Certain.Answer(words, out bool known);
            if (what == Remove && !known) return Refuse(new(RefusalKind.NoSuchCommand, "It isn't asked for in this way.") { Meant = [$"{Map} {Remove} {number}"] });
            // As with a note: it can't be put back, so a wrong number mustn't cost them another mark.
            if (what == Remove && sure is null) return answer with { Came = $"Take {Of(was)} off your map for good? '{Map} {Remove} {number} {Certain.Yes}' does it, and '{Map} {Remove} {number} {Certain.No}' leaves it.", Points = [] };
            if (what == Remove && sure is false) return answer with { Came = $"It stays on your map: {Of(was)}.", Points = [] };
            if (what == Remove) return book.Remove(number) is Refusal gone ? Refuse(gone) : answer with { Came = $"No longer on your map: {Of(was)}.", Points = [] };
            return book.Change(number, string.Join(' ', words[3..])) is Refusal no ? Refuse(no) : answer with { Came = $"On your map: {Of(book.Marks.First(one => one.Number == number))}.", Points = [] };
        }
        string name = string.Join(' ', words[1..]);
        MapSheet[] meant = [.. book.Rules.Maps.Where(one => one.Id.Equals(name, StringComparison.OrdinalIgnoreCase) || one.Name.Equals(name, StringComparison.OrdinalIgnoreCase))];
        if (meant.Length == 0) return Refuse(new(RefusalKind.NothingByThatName, $"You have no map '{name}'.") { Meant = [.. book.Rules.Maps.Select(one => $"{Map} {one.Id}"), $"{Map} {Mark} "] });
        return answer with { Came = $"{meant[0].Name}{(meant[0].Id == here.Map ? "" : ", where you aren't now")}.", Points = Points(meant[0].Id, all: true) };

        Answer Refuse(Refusal why) => answer with { Refused = why };

        IReadOnlyList<Pointed> Points(string map, bool all)
        {
            List<MapPoint> on = [];
            book.All(map, on);
            IEnumerable<Pointed> points = on.Where(one => all || book.PointsTo(one, here.Feet, out _))
                .Select(one => new Pointed(one.Id, one.Kind) { Called = one.Name.Equals(one.Id, StringComparison.OrdinalIgnoreCase) ? null : one.Name, At = map == here.Map ? Bearing.Of(one.At - here.Feet, here.Yaw) : null });
            return [.. points.OrderBy(one => one.At?.Far)];
        }

        // How far and toward which wind, or beside something they know of, or else where they stand.
        (Vector3 At, int From) Where(string[] words)
        {
            if (words.Length > 3 && double.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double far) && double.IsFinite(far) && Bearing.Winds.Contains(words[3].ToLowerInvariant()))
                return (here.Feet + Bearing.Toward(words[3].ToLowerInvariant()) * (float)far, 4);
            if (words.Length > 3 && words[2].Equals(At, StringComparison.OrdinalIgnoreCase))
            {
                List<MapPoint> on = [];
                book.All(here.Map!, on);
                foreach (MapPoint one in on) if (one.Id.Equals(words[3], StringComparison.OrdinalIgnoreCase)) return (one.At, 4);
                if (Sight.Meant(words[3], game.Sight.Known.Select(one => one.Thing.Name)) is [string known] && game.Sight.Knows(known, out Sighting there)) return (there.Thing.Feet - game.Feet + here.Feet, 4);
            }
            return (here.Feet, 2);
        }

        static string Of(MapMark mark) => $"{mark.Id}, '{mark.Words}'";
        static Refusal NoMark(string word) => new(RefusalKind.NothingByThatName, $"There is no mark '{word}' of yours.") { Meant = [Map] };
    }

    /// <summary>What fits a line that begins with "map", as somebody types it.</summary>
    internal static IEnumerable<Offer> Offers(ITypedGame game, string line)
    {
        MapBook book = game.Maps!;
        IEnumerable<Offer> all =
        [
            new($"{Map} {Mark} ", "Puts a mark of your own where you stand, with what you write on it."),
            .. book.Rules.Maps.Select(one => new Offer($"{Map} {one.Id}", one.Name)),
            .. book.Marks.SelectMany(one => (Offer[])[new($"{Map} {Change} {one.Number} ", one.Words), new($"{Map} {Remove} {one.Number}", one.Words)]),
        ];
        return all.Where(one => one.Line.StartsWith(line, StringComparison.OrdinalIgnoreCase));
    }
}
