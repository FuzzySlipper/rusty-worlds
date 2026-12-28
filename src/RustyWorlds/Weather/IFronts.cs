namespace RustyWorlds.Weather;

/// <summary>
/// Which fronts come. There are three ways: by the day (<see cref="FrontsByDay"/>), by the odds and passing over (<see cref="FrontsByOdds"/>), and by the
/// land (<see cref="FrontsByLand{TGround}"/>). A game may lay down its own (<see cref="FrontsByHand"/>). Whoever asks about the weather doesn't notice which it is.
/// </summary>
public interface IFronts
{
    /// <summary>Every front that touches a place, or what lies within so many metres of it, at any time between two hours. It says the same whenever it is asked.</summary>
    void Near(double x, double z, double about, double from, double to, List<Front> into);

    /// <summary>The front of that name, worked out again if need be, or null if there never was one.</summary>
    Front? Find(string id);

    /// <summary>Changes whenever fronts that were there already have become others.</summary>
    int Revision => 0;

    /// <summary>The hours, in order, at which somebody had other weather at once (<see cref="PushedFronts.Have"/>), and at which that was over. What there is then holds from just then, and not from the next fixed moment on.</summary>
    IReadOnlyList<double> Sudden => [];

    /// <summary>Changes whenever the weather was set outright: somebody had other weather at once, or it was read from a save. Then it is drawn at once
    /// as well (<see cref="Skies.Show"/>). Whatever is done to it in play leaves this as it is.</summary>
    int Outright => 0;

    /// <summary>What was earlier than this hour isn't known any more.</summary>
    double KnownSince => double.NegativeInfinity;
}

/// <summary>Fronts that a game lays down one by one, for a story or a trial.</summary>
public sealed class FrontsByHand(params IReadOnlyList<Front> fronts) : IFronts
{
    public void Near(double x, double z, double about, double from, double to, List<Front> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        foreach (Front front in fronts) if (front.Touches(x, z, about, from, to)) into.Add(front);
    }

    public Front? Find(string id) => fronts.FirstOrDefault(front => front.Id == id);
}

/// <summary>The kinds of weather of one climate and season, and how many times in a hundred each comes.</summary>
public sealed class WeatherOdds
{
    // What each number means.
    private readonly WeatherKind[] kinds;

    public WeatherOdds(params IEnumerable<(WeatherKind Kind, int Hundredths)> each)
    {
        kinds = [.. each.SelectMany(one => Enumerable.Repeat(one.Kind, one.Hundredths))];
        if (kinds.Length != 100) throw new ArgumentException("The odds have to come to a hundred.", nameof(each));
    }

    /// <summary>What a number from 0 to 99 means here.</summary>
    public WeatherKind Of(int number) => number is >= 0 and <= 99 ? kinds[number] : throw new ArgumentOutOfRangeException(nameof(number));
}

/// <summary>
/// What was worked out before, up to so many. When it is full it lets go of its oldest quarter and not of all: cleared whole, the next look at the
/// weather would have to work out everything near the player in one update.
/// </summary>
internal sealed class Remembered<TKey, TValue>(int most, Func<TKey, TValue> makes) where TKey : notnull
{
    private readonly Dictionary<TKey, TValue> known = [];
    private readonly Queue<TKey> order = new();

    internal TValue this[TKey key]
    {
        get
        {
            if (known.TryGetValue(key, out TValue? value)) return value;
            if (known.Count >= most) for (int i = 0; i < most / 4 && order.TryDequeue(out TKey? oldest); i++) known.Remove(oldest);
            order.Enqueue(key);
            return known[key] = makes(key);
        }
    }
}

/// <summary>One number for a seed and a pair of whole numbers, the same on every machine.</summary>
internal static class Draws
{
    // SplitMix64 (Steele, Lea and Flood, 2014), as the land's noise has it.
    internal const ulong Spread = 0x9E37_79B9_7F4A_7C15UL;
    private const ulong Second = 0xBF58_476D_1CE4_E5B9UL, Third = 0x94D0_49BB_1331_11EBUL;

    /// <summary>A word as a number to begin with. It is the same on every machine and in every run.</summary>
    internal static ulong Word(string word, ulong after = 14695981039346656037)
    {
        foreach (char letter in word) after = unchecked((after ^ letter) * 1099511628211);
        return after;
    }

    /// <summary>From 0 to 1.</summary>
    internal static double Unit(ulong seed, long a, long b)
    {
        unchecked
        {
            ulong value = seed ^ ((ulong)a * Spread);
            value ^= System.Numerics.BitOperations.RotateLeft((ulong)b, 29) * Second;
            value ^= value >> 30;
            value *= Second;
            value ^= value >> 27;
            return (((value * Third) ^ (value >> 31)) >> 11) / (double)((1UL << 53) - 1UL);
        }
    }
}
