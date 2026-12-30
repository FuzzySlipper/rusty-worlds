namespace RustyWorlds.Questing;

/// <summary>One quest, under way or over. The game reads it. What becomes of it is written in its kind, and <see cref="Quests"/> carries that out.</summary>
public sealed class Quest
{
    internal sealed class Open(Wait wait, double since)
    {
        internal Wait Wait => wait;
        internal double Since => since;

        /// <summary>Whether it is to be asked at the next look.</summary>
        internal bool Asks = true;
    }

    internal readonly record struct Runs(Limit Limit, double Until, double Since);

    internal readonly List<Open> Waiting = [];
    internal readonly List<QuestCame> Before = [];
    internal readonly List<Runs> Running = [];

    // How much has come about at one moment, for a round that never ends.
    internal double RoundAt = double.NaN;
    internal int Rounds;

    internal Quest(string name, QuestKind kind, double began) => (Name, Kind, Began) = (name, kind, began);

    /// <summary>Its own name, such as "flour, 12". No other ever has it, before or after.</summary>
    public string Name { get; }
    public QuestKind Kind { get; }

    /// <summary>When it was taken.</summary>
    public double Began { get; }

    /// <summary>Which end it has come to, or null while it is under way, and when.</summary>
    public string? End { get; internal set; }
    public double? EndedAt { get; internal set; }

    /// <summary>What broke in it, or null. It stands still from then on: nothing more is asked, and its limits don't come.</summary>
    public string? Fault { get; internal set; }

    /// <summary>Whether something is still waited for in it.</summary>
    public bool IsOpen => End is null && Fault is null;

    /// <summary>What is waited for now, and which limits run, by name.</summary>
    public IEnumerable<string> Waits => Waiting.Select(static waits => waits.Wait.Name);
    public IEnumerable<string> Limits => Running.Select(static runs => runs.Limit.Name);

    /// <summary>Whether a wait or a limit of this name has come about.</summary>
    public bool Has(string step) => CameAt(step) is not null;

    /// <summary>When it last came about, or null.</summary>
    public double? CameAt(string step)
    {
        foreach (QuestCame came in Before) if (came.Name == step) return came.At;
        return null;
    }

    /// <summary>The moment of a limit that is running, or null.</summary>
    public double? Until(string limit)
    {
        foreach (Runs runs in Running) if (runs.Limit.Name == limit) return runs.Until;
        return null;
    }

    internal Open? WaitsFor(string name)
    {
        foreach (Open open in Waiting) if (open.Wait.Name == name) return open;
        return null;
    }

    public override string ToString() => Name;
}

/// <summary>A step that has come about, and when it last did.</summary>
public sealed record QuestCame(string Name, double At);

/// <summary>Something that is waited for, and since when.</summary>
/// <param name="Name">Which.</param>
/// <param name="Since">Since when.</param>
/// <param name="Asks">Whether something has been told that it hasn't been asked about yet.</param>
public sealed record QuestWaits(string Name, double Since, bool Asks);

/// <summary>A limit that is running: until when, and since when.</summary>
public sealed record QuestRuns(string Name, double Until, double Since);

/// <summary>A quest as plain values, for a save.</summary>
public sealed record QuestState(string Name, string Kind, double Began)
{
    public IReadOnlyList<QuestWaits> Waits { get; init; } = [];
    public IReadOnlyList<QuestRuns> Limits { get; init; } = [];
    public IReadOnlyList<QuestCame> Came { get; init; } = [];
    public string? End { get; init; }
    public double? EndedAt { get; init; }
    public string? Fault { get; init; }
}

/// <summary>All quests as plain values, for a save.</summary>
/// <param name="Taken">How many have ever been taken. The next one's name goes by it.</param>
/// <param name="Quests">Each of them, in the order in which they were taken.</param>
public sealed record QuestsState(long Taken, IReadOnlyList<QuestState> Quests);
