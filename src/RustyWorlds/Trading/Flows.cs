using RustyWorlds.Handling;

namespace RustyWorlds.Trading;

/// <summary>How far one flow has come.</summary>
/// <param name="Name">Which (<see cref="Flow.Name"/>).</param>
/// <param name="Reached">The time up to which its moments have been.</param>
/// <param name="Waiting">The moment that is still to be made up for, or null.</param>
public sealed record FlowState(string Name, double Reached, double? Waiting = null);

/// <summary>
/// The flows of a game, in the order in which they are done when several have the same moment: what is made before what is eaten.
/// <para>On the clock's list they are a <see cref="Time.Due"/> of <see cref="NextAt"/> and <see cref="SettleAt"/>, and with flows that
/// wait a <see cref="Time.LooksAgain"/> of <see cref="Look"/>. So they come out the same watched, slept through and far away. Stores
/// that nothing else depends on can be left off the list and worked out when somebody looks (<see cref="Settle"/>).</para>
/// </summary>
/// <param name="contents">Where the goods are.</param>
public sealed class Flows(Contents contents)
{
    private sealed class Line(Flow flow)
    {
        internal Flow Flow => flow;
        internal double Reached;
        internal double? Next, Waiting;
        internal Flowed? Last;
    }

    private readonly Contents contents = contents ?? throw new ArgumentNullException(nameof(contents));
    private readonly List<Line> lines = [];

    /// <summary>The next moment at which something is done, or null while there is none.</summary>
    public double? NextAt { get; private set; }

    /// <summary>Adds one, after those that are there.</summary>
    /// <param name="flow">Which.</param>
    /// <param name="now">The time now. Its first moment is a later one.</param>
    /// <param name="saved">How far it had come, from a save or from <see cref="Remove"/>. What it has missed since then is still to be done.</param>
    public void Add(Flow flow, double now, FlowState? saved = null)
    {
        ArgumentNullException.ThrowIfNull(flow);
        if (Find(flow.Name) is not null) throw new ArgumentException($"There is a flow '{flow.Name}' already.", nameof(flow));
        if (saved is not null && saved.Name != flow.Name) throw new ArgumentException($"That is how far '{saved.Name}' has come, and not '{flow.Name}'.", nameof(saved));
        Line line = new(flow) { Reached = saved?.Reached ?? now, Waiting = saved?.Waiting };
        line.Next = After(line);
        lines.Add(line);
        LookAhead();
    }

    /// <summary>Takes one off, and says how far it has come. Null when there is none of that name.</summary>
    public FlowState? Remove(string name)
    {
        if (Find(name) is not Line line) return null;
        lines.Remove(line);
        LookAhead();
        return Of(line);
    }

    /// <summary>How far each has come, for a save.</summary>
    public IReadOnlyList<FlowState> Read() => [.. lines.Select(Of)];

    /// <summary>What came of one the last time, or null when it hasn't been since it was added. A save doesn't have it.</summary>
    public Flowed? Last(string name) => Find(name)?.Last;

    /// <summary>Does everything whose moment has come, one moment after another.</summary>
    public void Settle(double now)
    {
        while (NextAt is double at && at <= now) SettleAt(at);
    }

    /// <summary>Does what is to be done at this moment, which is <see cref="NextAt"/>.</summary>
    public void SettleAt(double at)
    {
        // Whoever is told may add one or take one off.
        foreach (Line line in lines.ToArray())
        {
            if (line.Next is not double its || its > at || !lines.Contains(line)) continue;
            (line.Reached, line.Waiting) = (its, null);
            line.Next = After(line);
            LookAhead();
            Do(line, its, its);
        }
    }

    /// <summary>Makes up for what waited, if somebody is there to do it now.</summary>
    /// <returns>Whether anything was made up for.</returns>
    public bool Look(double now)
    {
        bool any = false;
        for (int i = 0; i < lines.Count; i++)
        {
            Line line = lines[i];
            if (line.Waiting is not double at || line.Flow.WhyNot?.Invoke(now) is not null) continue;
            line.Waiting = null;
            Do(line, at, now);
            any = true;
        }
        return any;
    }

    private void Do(Line line, double at, double now)
    {
        Flow flow = line.Flow;
        ulong wanted = flow.Many(at), went = 0;
        string? why = flow.WhyNot?.Invoke(now);
        Refused? stop = null;
        if (why is not null) line.Waiting = flow.Waits ? at : null;
        else if (wanted > 0) went = AsOftenAsItGoes(flow, wanted, out stop);
        Flowed its = new(flow, at, went, wanted - went, why, stop, line.Waiting is not null);
        line.Last = its;
        flow.Told?.Invoke(its);
    }

    private ulong AsOftenAsItGoes(Flow flow, ulong wanted, out Refused? stop)
    {
        // Nearly always there is enough, so all of it is tried first.
        if (contents.Do(flow.Deal(wanted), out stop) is not null) return wanted;
        ulong goes = 0, not = wanted;
        while (not - goes > 1)
        {
            ulong half = goes + (not - goes) / 2;
            if (contents.WhyNot(flow.Deal(half)) is null) goes = half;
            else not = half;
        }
        return goes > 0 && contents.Do(flow.Deal(goes), out _) is not null ? goes : 0;
    }

    private Line? Find(string name) => lines.Find(line => line.Flow.Name == name);
    private static FlowState Of(Line line) => new(line.Flow.Name, line.Reached, line.Waiting);

    private static double? After(Line line)
    {
        double? next = line.Flow.After(line.Reached);
        if (next <= line.Reached) throw new InvalidOperationException($"The next moment of '{line.Flow.Name}' after {line.Reached} has to be a later one, and not {next}.");
        return next;
    }

    private void LookAhead()
    {
        NextAt = null;
        foreach (Line line in lines) if (line.Next is double next && !(NextAt <= next)) NextAt = next;
    }
}
