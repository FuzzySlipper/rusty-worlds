using RustyWorlds.Handling;
using RustyWorlds.Time;

namespace RustyWorlds.Trading;

/// <summary>
/// Goods that go from one store to another again and again: the wagon that is unloaded every morning, what a baker makes, what
/// a town eats. It is a <see cref="Deal"/> that is done so many times at a moment, as far as there is enough of everything and
/// it fits, and the game is told how often it was missing.
/// <para>No store in it has to be here. <see cref="Flows"/> does it when its moment has come.</para>
/// </summary>
/// <example><code>
/// new Flow("bakes", Flow.EachDay(7, 24), _ => 3, times => new Deal(new Goes("flour bin", Party.Nobody, flour, times), new Goes(Party.Nobody, "counter", bread, 4 * times)))
/// { WhyNot = _ => baker is null ? "nobody bakes" : null, Told = its => hungry += its.Missing };
/// </code></example>
/// <param name="name">What a save knows it by. No other one of the same <see cref="Flows"/> has it.</param>
/// <param name="after">The first of its moments later than the time given, or null when there is none. It goes by that time and nothing else.</param>
/// <param name="many">How many times it is to be done at that moment.</param>
/// <param name="deal">What goes when it is done so many times. Whatever can be done so often can also be done less often.</param>
public sealed class Flow(string name, Func<double, double?> after, Func<double, ulong> many, Func<ulong, Deal> deal)
{
    public string Name { get; } = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A flow needs a name.", nameof(name)) : name;

    /// <summary>Why nobody does it at this moment, in words for whoever asks, or null when somebody does. Left out, it always is done.</summary>
    public Func<double, string?>? WhyNot { get; init; }

    /// <summary>
    /// Whether it is made up for as soon as somebody does it again (<see cref="Flows.Look"/>). Otherwise that time is left out.
    /// Only the last time waits: a baker who was ill for a week doesn't bake for seven days at once.
    /// </summary>
    public bool Waits { get; init; }

    /// <summary>Is told what came of it, each time. The goods have gone by then.</summary>
    public Action<Flowed>? Told { get; init; }

    internal double? After(double time) => after(time);
    internal ulong Many(double at) => many(at);
    internal Deal Deal(ulong times) => deal(times);

    /// <summary>Moments that come round once a day.</summary>
    /// <param name="at">How long after the beginning of the day.</param>
    /// <param name="day">How long a day is, by the same clock.</param>
    public static Func<double, double?> EachDay(double at, double day)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(day);
        return time => Every.After(time, day, at);
    }
}

/// <summary>What came of a <see cref="Flow"/> at one of its moments.</summary>
/// <param name="Of">Which.</param>
/// <param name="At">The moment it was for.</param>
/// <param name="Went">How many times it was done.</param>
/// <param name="Missing">How many times more it was to be done.</param>
/// <param name="Why">Why nobody did it, or null when somebody did.</param>
/// <param name="Stop">What kept it from being done more often, or null when nothing did or nobody was there to do it.</param>
/// <param name="Waits">Whether it will be made up for.</param>
public readonly record struct Flowed(Flow Of, double At, ulong Went, ulong Missing, string? Why = null, Refused? Stop = null, bool Waits = false);
