using System.Globalization;
using RustyWorlds.Playing;

namespace RustyWorlds.Reading;

/// <summary>
/// The journal by typing: what is in it, reading it page by page, and the player's notes. None of it takes time in the world. A page has as many
/// letters as <see cref="Pages.Letters"/>, however large somebody else has them drawn, so that a script reads the same everywhere.
/// </summary>
internal static class JournalWords
{
    internal const string Journal = "journal";
    private const string Write = "write", Change = "change", Remove = "remove", Up = "up", Down = "down", Next = "next", Back = "back";

    /// <summary>What there is to type in a game with a journal.</summary>
    internal static IEnumerable<Command> For(ITypedGame game)
    {
        if (game.Journal is null) yield break;
        yield return new($"{Journal} [which] [page]", "Tells what is in your journal, or reads one thing in it where you stopped: 'journal note-2'. With 'next', 'back' or a number after it, another page.");
        yield return new($"{Journal} {Write} <words>", "Writes a note: 'journal write Ask the clerk about the key'.");
        yield return new($"{Journal} {Change} <number> <words>", "Writes something else in a note of yours: 'journal change 2 The clerk has it'.");
        yield return new($"{Journal} {Up} <number>", "Puts a note further up among your notes, and 'journal down 2' further down.");
        yield return new($"{Journal} {Remove} <number>", "Asks whether to take a note of yours out for good. 'journal remove 2 yes' does it.");
    }

    /// <summary>Whether a line changes anything, as also reading does, for they go on where they stopped. Only the list doesn't, nor what asks first.</summary>
    internal static bool Changes(string[] words) => words.Length > 1 && words[0].Equals(Journal, StringComparison.OrdinalIgnoreCase) && !Certain.Asks(words, Remove);

    /// <summary>A page as it is told, which they have read up to then.</summary>
    internal static string Page(Text text, IReadOnlyList<int> starts, int page) =>
        $"{text.Title}{(text.By.Length > 0 ? $", by {text.By}" : "")}{(starts.Count > 1 ? $", page {page + 1} of {starts.Count}" : "")}: {Pages.Read(text.Words, starts, page)}";

    /// <summary>Does what a line asks that begins with "journal".</summary>
    internal static Answer Do(Answer answer, Journal journal, string[] words)
    {
        if (words.Length == 1)
        {
            Command[] all = [.. journal.Read.Select(one => new Command($"{Journal} {one.Id}", one.Under.Length > 0 ? $"{one.Title} ({one.Under})" : one.Title)), .. journal.Notes.Select(one => new Command($"{Journal} {one.Id}", one.Words))];
            return all.Length == 0 ? answer with { Came = "There is nothing in your journal yet.", Commands = [] } : answer with { Commands = all };
        }
        string what = words[1].ToLowerInvariant();
        if (what == Write) return journal.Add(string.Join(' ', words[2..])) is Refusal no ? Refuse(no with { Meant = [$"{Journal} {Write} Left is water"] }) : Came($"In your journal: {Of(journal.Notes[^1])}.");
        if (what is Change or Remove or Up or Down && words.Length > 2)
        {
            string name = words[2].StartsWith("note-", StringComparison.OrdinalIgnoreCase) ? words[2][5..] : words[2];
            if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || journal.Notes.FirstOrDefault(one => one.Number == number) is not Note was)
                return Refuse(new(RefusalKind.NothingByThatName, $"There is no note '{words[2]}' of yours.") { Meant = [Journal] });
            bool? sure = Certain.Answer(words, out bool known);
            if (what != Change && (what == Remove ? !known : words.Length > 3)) return Refuse(new(RefusalKind.NoSuchCommand, "It isn't asked for in this way.") { Meant = [$"{Journal} {what} {number}"] });
            // It can't be written back, so a wrong number mustn't cost them another note.
            if (what == Remove && sure is null) return Came($"Take {Of(was)} out of your journal for good? '{Journal} {Remove} {number} {Certain.Yes}' does it, and '{Journal} {Remove} {number} {Certain.No}' leaves it.");
            if (what == Remove && sure is false) return Came($"It stays in your journal: {Of(was)}.");
            Refusal? why = what switch { Change => journal.Change(number, string.Join(' ', words[3..])), Remove => journal.Remove(number), _ => journal.Move(number, what == Up ? -1 : 1) };
            if (why is not null) return Refuse(why);
            return Came(what switch
            {
                Remove => $"No longer in your journal: {Of(was)}.",
                Change => $"In your journal: {Of(journal.Notes.First(one => one.Number == number))}.",
                _ => $"Your notes: {string.Join(", ", journal.Notes.Select(Of))}.",
            });
        }
        // The name may be of several words, and what comes after it says which page.
        string[] rest = words[1..];
        int? to = null;
        string last = rest[^1].ToLowerInvariant();
        int by = last == Next ? 1 : last == Back ? -1 : 0;
        if (rest.Length > 1 && (by != 0 || int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            if (by == 0) to = int.Parse(last, CultureInfo.InvariantCulture) - 1;
            rest = rest[..^1];
        }
        string which = string.Join(' ', rest);
        // Only what they have read is there, or whoever types would find what they have never seen.
        string[] ids = [.. journal.Read.Where(one => Is(one.Id) || Is(one.Title)).Select(one => one.Id), .. journal.Notes.Where(one => Is(one.Id)).Select(one => one.Id)];
        if (ids.Length == 0 || journal.Find(ids[0]) is not Text text)
            return Refuse(new(RefusalKind.NothingByThatName, $"There is no '{which}' in your journal.") { Meant = [.. journal.Read.Select(one => $"{Journal} {one.Id}"), .. journal.Notes.Select(one => $"{Journal} {one.Id}"), $"{Journal} {Write} "] });
        IReadOnlyList<int> starts = Pages.Of(text.Words);
        int page = to ?? Pages.At(starts, journal.SpotIn(text.Id)) + by;
        if (page < 0) return Refuse(new(RefusalKind.AgainstTheRules, by < 0 ? "That is the first page." : "The first page is 1."));
        if (page >= starts.Count) return Refuse(new(RefusalKind.AgainstTheRules, by > 0 ? "That is the last page." : $"It has {starts.Count} page{(starts.Count == 1 ? "" : "s")}."));
        // Where they already are on that page they stay at their spot.
        if (page != Pages.At(starts, journal.SpotIn(text.Id)) || !journal.HasRead(text.Id)) journal.Reads(text.Id, starts[page]);
        return Came(Page(text, starts, page));

        bool Is(string name) => name.Equals(which, StringComparison.OrdinalIgnoreCase) || name.Equals(which.Replace(' ', '-'), StringComparison.OrdinalIgnoreCase);
        Answer Refuse(Refusal why) => answer with { Refused = why };
        // The world is as it was, so nothing more is said of it.
        Answer Came(string said) => answer with { Came = said, Commands = [] };
        static string Of(Note note) => $"{note.Id}, '{note.Words}'";
    }

    /// <summary>What fits a line that begins with "journal", as somebody types it.</summary>
    internal static IEnumerable<Offer> Offers(Journal journal, string line)
    {
        IEnumerable<Offer> all =
        [
            new($"{Journal} {Write} ", "Writes a note."),
            .. journal.Read.Select(one => new Offer($"{Journal} {one.Id}", one.Title)),
            .. journal.Notes.SelectMany(one => (Offer[])[new($"{Journal} {one.Id}", one.Words), new($"{Journal} {Change} {one.Number} ", one.Words), new($"{Journal} {Remove} {one.Number}", one.Words)]),
        ];
        return all.Where(one => one.Line.StartsWith(line, StringComparison.OrdinalIgnoreCase));
    }
}
