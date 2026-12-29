using RustyWorlds.Actors;

namespace RustyWorlds.Noticing;

/// <summary>Something that is left of what somebody did: a wheel mark, blood, an empty place on a shelf.</summary>
/// <param name="Number">Which one it is.</param>
/// <param name="What">What it is, in the game's own words.</param>
/// <param name="At">When it was made.</param>
/// <param name="Where">Where it is.</param>
public sealed record Trace(long Number, string What, double At, Spot Where)
{
    /// <summary>Whatever left it, by number, and what it was left on, by its <see cref="Playing.Thing.Id"/>.</summary>
    public long? Happening { get; init; }
    public string? On { get; init; }
}

/// <summary>The traces there are, for a save.</summary>
public sealed record TracesState(long Count, IReadOnlyList<Trace> Each);

/// <summary>
/// What has been left behind. A trace keeps when it was made and nothing else changes: how much there still is of it is worked out when somebody
/// looks, from what has happened at that spot since. So it comes out the same after a save, and when nobody was there to see the storm.
/// </summary>
/// <param name="left">
/// How much is left of one by a moment, from 0 to 1. The game says what wears which away, such as from the weather of the hours in between. One of which nothing is left never comes back.
/// </param>
public sealed class Traces(Func<Trace, double, float> left)
{
    private readonly List<Trace> each = [];
    private long count;

    public Trace Leaves(string what, double at, Spot where, long? happening = null, string? on = null)
    {
        Trace trace = new(++count, what, at, where) { Happening = happening, On = on };
        each.Add(trace);
        return trace;
    }

    /// <summary>What is still to be found, the oldest first, and how much of each. It lets go of those of which nothing is left.</summary>
    public void Find(double now, List<(Trace Trace, float Left)> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        for (int i = 0; i < each.Count; i++)
        {
            float still = left(each[i], now);
            if (still > 0) into.Add((each[i], still));
            else each.RemoveAt(i--);
        }
    }

    /// <summary>
    /// Lets go of all that were made before a moment, without asking what is left of them. It is for a save: a game that knows how long a trace lasts at the
    /// most needn't work out what has worn each away. Those that are gone sooner go when somebody looks (<see cref="Find"/>), before a save or after it.
    /// </summary>
    public void Forget(double before) => each.RemoveAll(one => one.At < before);

    /// <summary>It is made good: the shelf is full again, the lock is mended.</summary>
    public void Mend(string on) => each.RemoveAll(one => one.On == on);

    public TracesState Read() => new(count, [.. each]);

    public void Restore(TracesState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        each.Clear();
        each.AddRange(state.Each);
        count = state.Count;
    }
}
