using System.Globalization;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Hotbars;

/// <summary>
/// The hotbar and the ring of one's own by typing: what lies where, and putting something there, swapping and emptying. Nothing of it
/// does what lies there, and it takes no time. "hotbar" and "commands" are the same words for the two of them.
/// </summary>
internal static class HotbarWords
{
    internal const string Hotbar = "hotbar", Commands = "commands";
    private const string Swap = "swap", Empty = "empty";

    internal static bool Has(string name) => name is Hotbar or Commands;

    internal static Hotbar? Of(ITypedGame game, string name) => name switch { Hotbar => game.Hotbar, Commands => game.OwnCommands, _ => null };

    /// <summary>The two of them, as far as the game has them.</summary>
    internal static IEnumerable<Command> For(ITypedGame game)
    {
        if (game.Hotbar is not null)
            yield return new($"{Hotbar} [place] [command]", "Tells what lies on your hotbar, or puts something there: 'hotbar 3 eat bread'. 'hotbar 3 swap 5' has two places change with each other, and 'hotbar 3 empty' takes off what is there. None of it does what lies there.");
        if (game.OwnCommands is not null)
            yield return new($"{Commands} [place] [command]", "The same for the commands of your own on the ring: 'commands 2 rest 6', 'commands 2 swap 4', 'commands 2 empty'.");
    }

    /// <summary>Does what a line asks that begins with one of the two.</summary>
    internal static Answer Do(Answer answer, ITypedGame game, string name, string[] words)
    {
        Hotbar bar = Of(game, name)!;
        if (words.Length == 1) return answer with { Commands = [.. Enumerable.Range(1, bar.Count).Select(place => Line(bar, name, place))] };
        if (Place(words[1]) is not int at) return Refuse(NoPlace(words[1]));
        if (words.Length == 2) return answer with { Commands = [Line(bar, name, at)] };
        string what = words[2].ToLowerInvariant();
        if (what == Empty && words.Length == 3)
        {
            if (bar.IsEmpty(at)) return Refuse(new(RefusalKind.AgainstTheRules, $"There is nothing on place {at}."));
            return bar.Put(at, null) is Refusal no ? Refuse(no) : Now(at);
        }
        if (what == Swap && words.Length == 4)
        {
            if (Place(words[3]) is not int other) return Refuse(NoPlace(words[3]));
            return bar.Swap(at, other) is Refusal no ? Refuse(no) : Now(at, other);
        }
        Asked asked = game.Actions.Read(string.Join(' ', words[2..]))!.Value;
        // Whether it can be done just now doesn't matter, but something that nobody could ever ask for is only a slip.
        if (game.Actions.WouldRefuse(asked) is Refusal why && (why.Kind is RefusalKind.NoSuchCommand or RefusalKind.WhichOne || why.Kind == RefusalKind.NothingByThatName && asked.To is not null))
            return Refuse(why with { Meant = [.. why.Meant.Select(meant => $"{name} {at} {meant}")] });
        return bar.Put(at, asked) is Refusal full ? Refuse(full) : Now(at);

        Answer Refuse(Refusal why) => answer with { Refused = why };
        // The world is as it was, so nothing more is said of it.
        Answer Now(params int[] places) => answer with { Came = string.Join(' ', places.Distinct().Select(place => $"On place {place}: {Says(bar, place)}.")), Commands = [] };
        int? Place(string word) => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int place) && place >= 1 && place <= bar.Count ? place : null;
        Refusal NoPlace(string word) => new(RefusalKind.NoSuchCommand, $"There is no place '{word}'. The places are 1 to {bar.Count}.") { Meant = [$"{name} 1"] };
    }

    /// <summary>What fits a line that begins with one of the two, as somebody types it.</summary>
    internal static IEnumerable<Offer> For(ITypedGame game, string name, string[] words, bool ended)
    {
        Hotbar bar = Of(game, name)!;
        if (words.Length == 1 || words.Length == 2 && !ended)
            return Enumerable.Range(1, bar.Count).Where(place => words.Length == 1 || $"{place}".StartsWith(words[1], StringComparison.Ordinal)).Select(place => new Offer($"{name} {place} ", Says(bar, place)));
        string before = $"{name} {words[1]} ", rest = string.Join(' ', words[2..]);
        return ((Offer[])[new($"{before}{Swap} ", "Has two places change with each other."), new($"{before}{Empty}", "Takes off what is there.")]).Where(one => one.Line.StartsWith(before + rest, StringComparison.OrdinalIgnoreCase))
            .Concat(rest.StartsWith($"{Swap} ", StringComparison.OrdinalIgnoreCase) ? [] : Offers.For(game, ended ? $"{rest} " : rest).Select(one => one with { Line = before + one.Line, Refused = null }));
    }

    private static Command Line(Hotbar bar, string name, int place) => new($"{name} {place}", Says(bar, place) + (bar.IsEmpty(place) || bar.Look(place).WhyNot is not Refusal why ? "" : $". {why.Why}"));

    private static string Says(Hotbar bar, int place)
    {
        if (bar.Pile(place) is Lot pile) return $"{Name(pile)}, which lies in place {place} of your pack";
        if (bar.Request(place) is not Asked asked) return "nothing";
        return asked is { Do: PackPlaces.Name, Much: double at } && bar.Pack?.At((int)at) is Lot lot ? $"{asked}, where {Name(lot)} lies" : asked.ToString();

        static string Name(Lot lot) => lot.Unique is null ? $"{lot.Item.Value} {lot.Count}" : lot.Item.Value;
    }
}
