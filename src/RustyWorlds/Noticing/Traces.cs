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
/// looks, from what has happened at that spot since. So it comes out the same after a save, and when nobody was there to see the storm. Nor does a save
/// tell whether anybody has looked: a trace leaves it when it is mended or old enough (<see cref="Forget"/>), and not when it is found to be gone.
/// </summary>
/// <param name="left">
/// How much is left of one by a moment, from 0 to 1. The game says what wears which away, such as from the weather of the hours in between. One of which nothing is left never comes back.
/// </param>
public sealed class Traces(Func<Trace, double, float> left)
{
    private readonly List<Left> each = [];
    private long count;

    public Trace Leaves(string what, double at, Spot where, long? happening = null, string? on = null)
    {
        Trace trace = new(++count, what, at, where) { Happening = happening, On = on };
        each.Add(new(trace));
        return trace;
    }

    /// <summary>What is still to be found, the oldest first, and how much of each. It never asks again about one of which nothing was left.</summary>
    public void Find(double now, List<(Trace Trace, float Left)> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        foreach (Left one in each)
        {
            if (one.IsGone) continue;
            float still = left(one.Trace, now);
            if (still > 0) into.Add((one.Trace, still));
            else one.IsGone = true;
        }
    }

    /// <summary>
    /// Lets go of all that were made before a moment, without asking what is left of them. A game calls it before it saves, with how long a trace lasts at
    /// the most, or what it keeps grows for ever.
    /// </summary>
    public void Forget(double before) => each.RemoveAll(one => one.Trace.At < before);

    /// <summary>It is made good: the shelf is full again, the lock is mended.</summary>
    public void Mend(string on) => each.RemoveAll(one => one.Trace.On == on);

    public TracesState Read() => new(count, [.. each.Select(static one => one.Trace)]);

    public void Restore(TracesState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        each.Clear();
        each.AddRange(state.Each.Select(static trace => new Left(trace)));
        count = state.Count;
    }

    private sealed class Left(Trace trace)
    {
        internal Trace Trace => trace;

        /// <summary>Somebody has looked, and nothing was left of it.</summary>
        internal bool IsGone { get; set; }
    }
}
