using Rusty.Engine.Mechanics;

namespace RustyWorlds.Handling;

/// <summary>One line of a list of chances: how often there is something, and how many there are then.</summary>
/// <param name="Item">What there is.</param>
/// <param name="Often">How often, from never (0) to always (1).</param>
/// <param name="Least">How many there are at the least, if there are any.</param>
/// <param name="Most">How many at the most.</param>
public readonly record struct Chance(ItemDefinitionId Item, double Often = 1, ulong Least = 1, ulong Most = 1);

/// <summary>
/// A list of chances: what there may be in a chest or on a body. What there is follows from the name of that thing alone, so it is the
/// same after loading, on every machine and whoever looks first. Each line is drawn by itself: another line on the list changes nothing
/// about what the others give.
/// </summary>
/// <example><code>Fills = filling => { foreach ((ItemDefinitionId item, ulong many) in chest.Of("chest.shelter")) Put(filling, item, many); }</code></example>
public sealed class Chances
{
    private readonly Chance[] lines;

    /// <param name="lines">The list. A kind may stand on it more than once, and then each of its lines is drawn.</param>
    public Chances(params Chance[] lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        foreach (Chance line in lines)
        {
            ArgumentNullException.ThrowIfNull(line.Item);
            if (!(line.Often is >= 0 and <= 1)) throw new ArgumentException($"{line.Item.Value} is there {line.Often} times in one. Say something from 0 to 1.", nameof(lines));
            if (line.Least == 0 || line.Most < line.Least) throw new ArgumentException($"There can't be {line.Least} to {line.Most} {line.Item.Value}.", nameof(lines));
        }
        this.lines = [.. lines];
    }

    /// <summary>What there is in this one, in the order of the list.</summary>
    /// <param name="name">What it is called, and no other thing in the world is.</param>
    /// <param name="turn">Which time it is, for something that is filled again, such as the day. Each has a draw of its own.</param>
    public IReadOnlyList<(ItemDefinitionId Item, ulong Many)> Of(string name, long turn = 0)
    {
        ArgumentNullException.ThrowIfNull(name);
        List<(ItemDefinitionId, ulong)> all = [];
        for (int i = 0; i < lines.Length; i++)
        {
            Chance line = lines[i];
            int before = 0;
            for (int j = 0; j < i; j++) if (lines[j].Item == line.Item) before++;
            ulong draw = Mixed(Mixed(Mixed(Mixed(name), Mixed(line.Item.Value)), (ulong)before), unchecked((ulong)turn));
            if ((draw >> 11) * (1.0 / (1ul << 53)) >= line.Often) continue;
            // Another draw, or a rare thing would always come in small numbers.
            ulong span = line.Most - line.Least;
            all.Add((line.Item, line.Least + (span == ulong.MaxValue ? Mixed(draw, 1) : Mixed(draw, 1) % (span + 1))));
        }
        return all;
    }

    // The same on every machine and in every run, which HashCode isn't.
    private static ulong Mixed(string word)
    {
        ulong hash = 14695981039346656037;
        foreach (char letter in word) hash = unchecked((hash ^ letter) * 1099511628211);
        return hash;
    }

    private static ulong Mixed(ulong with, ulong number)
    {
        ulong mixed = unchecked(with * 0x9E3779B97F4A7C15 + number + 1);
        mixed = unchecked((mixed ^ mixed >> 30) * 0xBF58476D1CE4E5B9);
        mixed = unchecked((mixed ^ mixed >> 27) * 0x94D049BB133111EB);
        return mixed ^ mixed >> 31;
    }
}
