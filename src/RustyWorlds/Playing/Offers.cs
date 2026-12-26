using System.Globalization;
using System.Numerics;
using RustyWorlds.Hotbars;
using RustyWorlds.Maps;
using RustyWorlds.Reading;

namespace RustyWorlds.Playing;

/// <summary>A whole line that somebody who has begun to type may mean.</summary>
/// <param name="Line">The line. It ends with a space when there is more to say.</param>
/// <param name="Says">What it does, or where the one it is done to is.</param>
public sealed record Offer(string Line, string Says)
{
    /// <summary>Why it wouldn't be done now, or null when it would.</summary>
    public string? Refused { get; init; }
}

/// <summary>
/// What fits a line that somebody has begun to type. Every name in it is one the player has for something they have seen, so it
/// gives away nothing else: neither who is behind a wall nor how many there are. It asks for nothing and changes nothing.
/// </summary>
internal static class Offers
{
    internal const int Most = 12;
    private const string Within = "within";

    internal static IReadOnlyList<Offer> For(ITypedGame game, string line)
    {
        string[] words = Typist.Words(line);
        if (words.Length > 0 && words[0].Equals(Within, StringComparison.OrdinalIgnoreCase) && words.Length + (line.EndsWith(' ') ? 1 : 0) > 2)
        {
            string before = $"{Within} {words[1]} ";
            return [.. For(game, string.Join(' ', words[2..]) + (line.EndsWith(' ') && words.Length > 2 ? " " : "")).Select(one => one with { Line = before + one.Line })];
        }
        if (words.Length == 0) return [.. Here(game).Take(Most)];
        if (game.Actions.Joined(words) is string joined) return For(game, string.Join(' ', [joined, .. words[2..]]) + (line.EndsWith(' ') ? " " : ""));
        string name = words[0].ToLowerInvariant();
        PlayerAction? action = game.Actions.Find(name);
        if (words.Length > 1 || line.EndsWith(' ')) return [.. (action is null ? Aside(game, name, words, line.EndsWith(' ')) : Whole(game, action, words)).Take(Most)];
        PlayerAction[] begin = [.. game.Actions.All.Where(one => one.Name.StartsWith(name, StringComparison.Ordinal))];
        Command[] asides = [.. Typist.AsidesOf(game).Where(one => First(one).StartsWith(name, StringComparison.Ordinal))];
        // Whole lines that can be done now come first. There is always room left for the commands themselves.
        IEnumerable<Offer> offers = [.. Here(game).Where(one => one.Line.StartsWith(name, StringComparison.Ordinal)).Take(Math.Max(Most / 2, Most - begin.Length - asides.Length)),
            .. begin.Select(one => Alone(game, one)), .. asides.Select(one => new Offer(one.Form.Contains(' ') ? $"{First(one)} " : First(one), Short(one.Says)))];
        // With only one command left, whom it can be done to is what there is still to say.
        if (begin.Length == 1 && asides.Length == 0 && begin[0].On != ActsOn.Nothing) offers = offers.Concat(Whole(game, begin[0], [begin[0].Name]));
        if (begin.Length + asides.Length == 0) offers = Known(game, name).SelectMany(one => ToIt(game, one.Thing));
        return [.. offers.DistinctBy(one => one.Line).Take(Most)];
    }

    /// <summary>What can be done here now: everything to whoever and whatever is in view, the nearest first, and then the rest.</summary>
    private static IEnumerable<Offer> Here(ITypedGame game) =>
        Known(game, "").Where(one => one.InView).SelectMany(one => ToIt(game, one.Thing))
            .Concat(game.Actions.All.Where(action => !action.Plain && action.On is ActsOn.Nothing or ActsOn.AChoice && !action.Plain).Select(action => Alone(game, action)).Where(offer => offer.Refused is null));

    /// <summary>What can be done to one thing now.</summary>
    private static IEnumerable<Offer> ToIt(ITypedGame game, Thing thing) =>
        game.Actions.For(thing).Where(action => action.On == ActsOn.WhatIsSeen || action.Plain).Where(action => game.Actions.WouldRefuse(new Asked(action.Name, thing.Name)) is null)
            .Select(action => new Offer($"{action.Name} {thing.Name}", Where(game, thing)));

    /// <summary>An action by itself, before it is said to whom or how much.</summary>
    private static Offer Alone(ITypedGame game, PlayerAction action)
    {
        bool more = action.On != ActsOn.Nothing || action.Much is not null;
        return new Offer(more ? $"{action.Name} " : action.Name, Short(action.Says))
        {
            Refused = action.NeedsMuch || action.NeedsOne || more && !action.Nearest ? null : game.Actions.WouldRefuse(new Asked(action.Name))?.Why,
        };
    }

    /// <summary>An action with everything it can be done to that fits what was typed after it. What would be refused comes last, with the reason.</summary>
    private static IEnumerable<Offer> Whole(ITypedGame game, PlayerAction action, string[] words)
    {
        double? much = null;
        List<string> to = [];
        foreach (string word in Asked.Named(words))
        {
            if (much is null && double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) much = number;
            else to.Add(word);
        }
        string rest = string.Join('-', to), amount = action.Much is not Amount of ? "" : double.IsInfinity(of.Most) ? of.Unit : string.Create(CultureInfo.InvariantCulture, $"{of.Unit}, from {of.Least:0.##} to {of.Most:0.##}");
        List<Offer> offers = [];
        if (action.On is ActsOn.WhatIsSeen or ActsOn.WhatIsKnown)
            foreach (Sighting one in Known(game, rest))
                if (action.Fits?.Invoke(one.Thing) != false && offers.Count < 2 * Most) offers.Add(Of(one.Thing.Name, one.InView ? Where(game, one.Thing) : string.Create(CultureInfo.InvariantCulture, $"last seen {game.Played - one.SeenAt:0} s ago")));
        foreach (string choice in action.Choices?.Invoke() ?? [])
            // "Everything" is a choice too, and takes no number.
            if (Fits(choice, rest) && offers.Count < 2 * Most) offers.Add(Of(choice, action.Much is Amount many && game.Actions.WouldRefuse(new(action.Name, choice, many.Least)) is null ? amount : action.Says));
        if (offers.Count == 0 && rest.Length == 0) offers.Add(Of(null, amount.Length > 0 ? amount : action.Says));
        return offers.Where(offer => offer.Refused is null).Concat(offers.Where(offer => offer.Refused is not null));

        Offer Of(string? name, string says)
        {
            Asked asked = new(action.Name, name, much);
            bool more = action.NeedsMuch && much is null || action.NeedsOne && name is null;
            return new Offer(more ? $"{asked} " : asked.ToString(), says) { Refused = more ? null : game.Actions.WouldRefuse(asked)?.Why };
        }
    }

    /// <summary>What is typed besides the actions, with whatever it can be about.</summary>
    private static IEnumerable<Offer> Aside(ITypedGame game, string name, string[] words, bool ended)
    {
        if (Typist.AsidesOf(game).FirstOrDefault(one => First(one) == name) is not Command aside) return [];
        string rest = string.Join('-', Asked.Named(words));
        return name switch
        {
            "look" => Known(game, rest).Select(one => new Offer($"look {one.Thing.Name}", Where(game, one.Thing))),
            "help" => [.. game.Actions.All.Where(one => Fits(one.Name, rest)).Select(one => new Offer($"help {one.Name}", Short(one.Says))), .. Typist.AsidesOf(game).Where(one => Fits(First(one), rest)).Select(one => new Offer($"help {First(one)}", Short(one.Says)))],
            KeyWords.Name => KeyWords.For(game.Controls!, words),
            HotbarWords.Hotbar or HotbarWords.Commands => HotbarWords.For(game, name, words, ended),
            JournalWords.Journal => JournalWords.Offers(game.Journal!, string.Join(' ', words) + (ended ? " " : "")),
            MapWords.Map when game.Maps is not null => MapWords.Offers(game, string.Join(' ', words) + (ended ? " " : "")),
            _ => [new Offer(string.Join(' ', words) + (words.Length == 1 ? " " : ""), $"{aside.Form}: {aside.Says}")],
        };
    }

    /// <summary>Everything the player has seen whose name fits, what is in view first, and the nearest of it.</summary>
    private static IEnumerable<Sighting> Known(ITypedGame game, string rest) =>
        game.Sight.Known.Where(one => Fits(one.Thing.Name, rest)).OrderBy(one => !one.InView).ThenBy(one => Vector3.DistanceSquared(one.Thing.Feet, game.Feet));

    /// <summary>Whether a name begins so, or a part of it does, as "door" does in inn-door.</summary>
    private static bool Fits(string name, string rest) => name.StartsWith(rest, StringComparison.OrdinalIgnoreCase) || name.Contains($"-{rest}", StringComparison.OrdinalIgnoreCase);

    /// <summary>The first sentence, which is enough to choose by. "help" has the rest.</summary>
    private static string Short(string says) => says.IndexOf(". ", StringComparison.Ordinal) is int end and >= 0 ? says[..(end + 1)] : says;

    private static string Where(ITypedGame game, Thing thing) => AnswerWords.Where(Bearing.Of(thing.Feet - game.Feet, game.Yaw, thing.Body.Radius));
    private static string First(Command command) => command.Form.Split(' ')[0];
}
