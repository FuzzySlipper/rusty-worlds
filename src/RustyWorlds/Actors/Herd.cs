namespace RustyWorlds.Actors;

/// <summary>A herd as plain values. A herd that nothing has happened to isn't saved.</summary>
/// <param name="Key">The game's name for it.</param>
/// <param name="Began">How many it began with.</param>
/// <param name="Born">How many have ever been in it, so that no number is given twice.</param>
/// <param name="Members">The numbers of those in it now.</param>
/// <param name="Since">Since when it has been recovering, by the game's clock; none when it is whole.</param>
public sealed record HerdEntry(string Key, int Began, ulong Born, IReadOnlyList<ulong> Members, double? Since)
{
    /// <summary>When one was last born to it, by the game's clock; none when none ever was.</summary>
    public double? LastBorn { get; init; }
}

/// <summary>
/// A herd in the ledger. It loses an animal when that one dies or is removed for good, wherever that happens. Only animals
/// that something has happened to have an entry of their own beside it.
/// </summary>
public sealed class Herd
{
    private readonly List<ulong> members;
    private ulong born;
    private double? lastBorn;

    internal Herd(string key, int began)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegative(began);
        (Key, Began, born) = (key, began, (ulong)began);
        members = [.. Enumerable.Range(0, began).Select(number => (ulong)number)];
    }

    internal Herd(HerdEntry entry) => (Key, Began, born, members, Since, lastBorn) = (entry.Key, entry.Began, entry.Born, [.. entry.Members], entry.Since, entry.LastBorn);

    public string Key { get; }

    /// <summary>How many it began with.</summary>
    public int Began { get; }

    /// <summary>Everyone in it now, here or away. One born to it has a number of its own.</summary>
    public IEnumerable<ActorOrigin> Members => members.Select(number => ActorOrigin.Born(Key, number));

    public int Count => members.Count;
    public int Lost => Math.Max(0, Began - members.Count);

    /// <summary>When it lost its first or last got one back, by the game's clock; none when it is whole.</summary>
    public double? Since { get; private set; }

    /// <summary>One is born to it, someone new. The game says when, and then where they are.</summary>
    public ActorOrigin Bear(double now)
    {
        ulong number = born++;
        members.Add(number);
        lastBorn = now;
        Since = Lost > 0 ? now : null;
        return ActorOrigin.Born(Key, number);
    }

    internal bool Touched => born != (ulong)Began || members.Count != Began;

    /// <summary>
    /// One is lost, at a time that may be long past: those who are away are worked out one by one, so an earlier loss can be
    /// heard of after a later one. What passed before the last birth went into that birth, and isn't counted again.
    /// </summary>
    internal void Lose(ulong number, double when)
    {
        if (!members.Remove(number) || Lost == 0) return;
        double from = Math.Max(when, lastBorn ?? when);
        Since = Since is double since ? Math.Min(since, from) : from;
    }

    internal bool Had(ulong number) => number < born;
    internal HerdEntry Read() => new(Key, Began, born, [.. members], Since) { LastBorn = lastBorn };
}
