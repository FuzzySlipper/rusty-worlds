using RustyWorlds.Actors;

namespace RustyWorlds.Days;

/// <summary>Something that somebody has set out to do, as a save has it.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="What">The game's word for it: "the smith's quest".</param>
/// <param name="Since">When they set out.</param>
/// <param name="Stay">Where they are for it, and until when.</param>
public sealed record SetOutEntry(ActorId Who, string What, double Since, Stay Stay);

/// <summary>Why something that somebody had set out to do is over.</summary>
public enum Over
{
    /// <summary>The time for it is up: the messenger is there, or has waited long enough.</summary>
    InTime,

    /// <summary>The game has ended it: they gave it up, or what they did it for is gone.</summary>
    Ended,
}

/// <summary>Something that somebody had set out to do, and that is over.</summary>
/// <param name="Entry">What it was.</param>
/// <param name="Why">Why it is over.</param>
public readonly record struct SetOutOver(SetOutEntry Entry, Over Why);

/// <summary>
/// What people have set out to do: go for the guard, wait for you about a quest. It is one line on the list of reasons (<see cref="AsReason"/>), and the only one that has something of its own to save.
/// </summary>
/// <example><code>
/// // They have somewhere else to be then, so they settle.
/// Reasons reasons = null!;
/// SetOut setOut = new(over => reasons.Settle(clock.Now, over.Select(one => one.Entry.Who)));
/// reasons = new(towns, setOut.AsReason(), new Reason("their day", DayOf) { IsUsual = true });
/// // On the clock's list:
/// new Due("what they set out to do", () => setOut.NextAt, setOut.SettleAt),
/// </code></example>
/// <param name="over">Told once of all that is over at one moment, in the order of the people's numbers. It says <see cref="Reasons.Settle"/> for all of them in one go, or the places they had for it
/// stay taken.</param>
public sealed class SetOut(Action<IReadOnlyList<SetOutOver>> over)
{
    // What was begun last comes last.
    private readonly Dictionary<ActorId, List<SetOutEntry>> all = [];
    private double? next;
    private bool known = true;

    /// <summary>The next moment at which the time for something is over.</summary>
    public double? NextAt
    {
        get
        {
            if (known) return next;
            next = null;
            foreach (List<SetOutEntry> one in all.Values)
                foreach (SetOutEntry entry in one)
                    if (entry.Stay.Until.At is double at && !(at >= next)) next = at;
            known = true;
            return next;
        }
    }

    /// <summary>
    /// Somebody sets out to do something. It comes before whatever they had set out to do already, and that goes on when this is over. If it has the same name as something of theirs, it takes its place.
    /// </summary>
    public void Begin(ActorId who, string what, Stay stay, double now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(what);
        ArgumentNullException.ThrowIfNull(stay);
        if (stay.Until is { At: null, With: null }) throw new ArgumentException($"When is '{what}' over?", nameof(stay));
        if (stay.Until.Over(now)) throw new ArgumentException($"'{what}' is over before it has begun.", nameof(stay));
        if (!all.TryGetValue(who, out List<SetOutEntry>? theirs)) all.Add(who, theirs = []);
        theirs.RemoveAll(entry => entry.What == what);
        theirs.Add(new SetOutEntry(who, what, now, stay));
        known = false;
    }

    /// <summary>One of them is done with it, or gives it up.</summary>
    /// <returns>Whether they were at it.</returns>
    public bool End(ActorId who, string what) => EndWhere(entry => entry.Who == who && entry.What == what, Over.Ended) > 0;

    /// <summary>One of them does nothing of it all any more. Say it for whoever has died, or their errand goes on to its end.</summary>
    /// <returns>How much that was.</returns>
    public int EndAll(ActorId who) => EndWhere(entry => entry.Who == who, Over.Ended);

    /// <summary>What they did it for is gone: a quest is over, so nobody waits for it any more.</summary>
    /// <returns>How many were at it. If that is none, the name may be misspelt.</returns>
    public int EndFor(string what) => EndWhere(entry => entry.What == what, Over.Ended);

    /// <summary>Ends whatever its time is over for at a moment.</summary>
    public void SettleAt(double moment) => EndWhere(entry => entry.Stay.Until.Over(moment), Over.InTime);

    /// <summary>What somebody is at, or null when it is nothing. What they have to go back to comes after it.</summary>
    public SetOutEntry? Of(ActorId who, double moment)
    {
        if (all.TryGetValue(who, out List<SetOutEntry>? theirs))
            for (int i = theirs.Count - 1; i >= 0; i--)
                if (!theirs[i].Stay.Until.Over(moment)) return theirs[i];
        return null;
    }

    /// <summary>This as a line of the list.</summary>
    public Reason AsReason(string name = "something they have set out to do") => new(name, (who, at) => Of(who, at)?.Stay);

    /// <summary>What a save needs.</summary>
    public IReadOnlyList<SetOutEntry> Read() => [.. all.OrderBy(one => one.Key).SelectMany(one => one.Value)];

    /// <summary>Takes up a save, instead of all there is.</summary>
    public void Restore(IEnumerable<SetOutEntry> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        all.Clear();
        known = false;
        foreach (SetOutEntry entry in saved)
        {
            if (!all.TryGetValue(entry.Who, out List<SetOutEntry>? theirs)) all.Add(entry.Who, theirs = []);
            theirs.Add(entry);
        }
    }

    private int EndWhere(Func<SetOutEntry, bool> ends, Over why)
    {
        SetOutEntry[] these = [.. Read().Where(ends)];
        foreach (SetOutEntry entry in these)
        {
            List<SetOutEntry> theirs = all[entry.Who];
            theirs.Remove(entry);
            if (theirs.Count == 0) all.Remove(entry.Who);
        }
        if (these.Length == 0) return 0;
        known = false;
        // Whoever is told may begin or end something else.
        over([.. these.Select(entry => new SetOutOver(entry, why))]);
        return these.Length;
    }
}
