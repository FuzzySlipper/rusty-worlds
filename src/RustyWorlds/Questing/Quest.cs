using System.Collections.ObjectModel;

namespace RustyWorlds.Questing;

/// <summary>What the player has said to somebody who asked them for something.</summary>
public enum QuestAnswer
{
    /// <summary>Nothing yet, or they haven't been asked.</summary>
    None,

    /// <summary>They will say it another time. It can still be yes or no.</summary>
    Later,

    /// <summary>They will see to it.</summary>
    Yes,
    No,

    /// <summary>They had said yes, and have said since that they won't.</summary>
    GivenBack,
}

/// <summary>What a game decides about quests that somebody asks for.</summary>
public interface IQuestRules
{
    /// <summary>
    /// Whether whoever asked knows by now that what they asked for is done. Mostly it is what they go by in the record of what people know
    /// (<see cref="Noticing.Knowledge.GoesBy"/>), with the quest's name as the matter. It is asked often, and changes nothing.
    /// </summary>
    bool Knows(string asker, Quest quest);

    /// <summary>
    /// A save has a quest that its kind doesn't fit any more, because the game has changed since. The game says how it goes on: with other waits or
    /// parts, or over at no cost to the player (<see cref="QuestState.End"/>), and then all that it held and its kind still knows is given back at the
    /// next look. Null leaves it out with a warning, and the save goes on having it.
    /// </summary>
    /// <param name="saved">As it was saved.</param>
    /// <param name="why">What doesn't fit, in a sentence.</param>
    QuestState? Changed(QuestState saved, string why) => null;
}

/// <summary>One quest, under way or over. The game reads it. What becomes of it is written in its kind, and <see cref="Quests"/> carries that out.</summary>
public sealed class Quest
{
    internal sealed class Open(Wait wait, double since)
    {
        internal Wait Wait => wait;
        internal double Since => since;

        /// <summary>Whether it is to be asked at the next look.</summary>
        internal bool Asks = true;

        /// <summary>For a wait that <see cref="Questing.Wait.Retriggers"/>: whether it is ready to fire the next time <see cref="Questing.Wait.IsSo"/> is true.</summary>
        internal bool Armed = true;
    }

    /// <summary>Something it needs or has needed. While it is held it can be lost, and once it has been let go it is only still to be given back.</summary>
    internal sealed class Held(QuestPart part, string? what, double since)
    {
        internal QuestPart Part => part;
        internal string? What => what;
        internal double Since => since;
        internal double? GivenBack;
        internal string? StillToDo;

        /// <summary>Whether the quest has let go of it.</summary>
        internal bool IsLet;
        internal bool Asks = true;
    }

    internal readonly record struct Runs(Limit Limit, double Until, double Since);

    internal readonly List<Open> Waiting = [];
    internal readonly List<QuestCame> Before = [];
    internal readonly List<Runs> Running = [];
    internal readonly List<Held> Needs = [];

    private Dictionary<string, string>? facts;
    private ReadOnlyDictionary<string, string>? readOnlyFacts;

    // How much has come about at one moment, for a round that never ends.
    internal double RoundAt = double.NaN;
    internal double RoundPlayAt = double.NaN;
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

    /// <summary>Who has asked the player for it, or null while nobody has, and when.</summary>
    public string? Asker { get; internal set; }
    public double? AskedAt { get; internal set; }

    /// <summary>What the player has said to that, and when.</summary>
    public QuestAnswer Answer { get; internal set; }
    public double? AnsweredAt { get; internal set; }

    /// <summary>
    /// Whether whoever asked knows that it is done. That it is done and that they know it are two moments, and what they give for it belongs to
    /// the second. False while nobody has asked.
    /// </summary>
    public bool IsKnown => Asker is string asker && Rules is not null && Rules.Knows(asker, this);

    internal IQuestRules? Rules;
    internal Quests? Owner;

    /// <summary>What broke in it, or null. It stands still from then on: nothing more is asked, and its limits don't come.</summary>
    public string? Fault { get; internal set; }

    /// <summary>What holds this quest back (such as a prompt waiting for the player), or null while it runs freely.</summary>
    public string? HeldBy { get; internal set; }

    /// <summary>Whether this quest is currently held back by <see cref="Quests.Hold"/>.</summary>
    public bool IsHeld => HeldBy is not null;

    internal double? HeldAt;
    internal double? HeldPlayAt;

    /// <summary>Whether something is still waited for in it.</summary>
    public bool IsOpen => End is null && Fault is null;

    /// <summary>Durable per-quest facts set by the game, saved with the quest.</summary>
    public IReadOnlyDictionary<string, string> Facts => facts is null ? ReadOnlyDictionary<string, string>.Empty : readOnlyFacts ??= new(facts);

    /// <summary>The stored fact for <paramref name="key"/>, or null if not set.</summary>
    public string? Fact(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return facts is not null && facts.TryGetValue(key, out string? value) ? value : null;
    }

    /// <summary>Stores or overwrites a durable per-quest fact. Cannot be called while a read-only predicate is being evaluated.</summary>
    public void SetFact(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        RefuseChecking();
        (facts ??= [])[key] = value;
    }

    /// <summary>Removes a durable per-quest fact. Cannot be called while a read-only predicate is being evaluated.</summary>
    public bool ClearFact(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        RefuseChecking();
        return facts is not null && facts.Remove(key);
    }

    internal void RestoreFact(string key, string value) => (facts ??= [])[key] = value;

    internal IReadOnlyDictionary<string, string>? CopyFacts() => facts is { Count: > 0 } ? new Dictionary<string, string>(facts) : null;

    internal void ClearHold() => (HeldBy, HeldAt, HeldPlayAt) = (null, null, null);

    private void RefuseChecking()
    {
        if (Owner?.Checking == true)
            throw new InvalidOperationException("Quest facts cannot be modified while a read-only predicate is being evaluated.");
    }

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

    /// <summary>
    /// Who or what a part of it is, or was last when the quest doesn't have it any more, by the game's name. Null when nobody has been found for it, or when it
    /// hasn't been needed yet.
    /// </summary>
    public string? this[string part]
    {
        get
        {
            for (int i = Needs.Count - 1; i >= 0; i--) if (Needs[i].Part.Name == part) return Needs[i].What;
            return Kind.PartOf(part) is null ? throw new ArgumentException($"'{Kind.Name}' has no part '{part}'.", nameof(part)) : null;
        }
    }

    /// <summary>Whether it has somebody or something for this part now.</summary>
    public bool Holds(string part) => HeldAs(part) is { What: not null };

    /// <summary>Whom and what it has needed so far, those that it doesn't have any more as well, in the order in which they came.</summary>
    public IEnumerable<QuestHolds> Parts => Needs.Select(static held => new QuestHolds(held.Part.Name, held.What, held.Since) { GivenBack = held.GivenBack, StillToDo = held.StillToDo, Asks = held.Asks });

    internal Held? HeldAs(string part)
    {
        foreach (Held held in Needs) if (!held.IsLet && held.Part.Name == part) return held;
        return null;
    }

    internal bool HasToGiveBack
    {
        get
        {
            foreach (Held held in Needs) if (held is { IsLet: true, GivenBack: null }) return true;
            return false;
        }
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
public sealed record QuestWaits(string Name, double Since, bool Asks)
{
    /// <summary>For a wait that <see cref="Wait.Retriggers"/>: whether it is ready to fire the next time <see cref="Wait.IsSo"/> is true.</summary>
    public bool Armed { get; init; } = true;
}

/// <summary>A limit that is running: until when, and since when.</summary>
public sealed record QuestRuns(string Name, double Until, double Since)
{
    /// <summary>Which clock this limit counts by.</summary>
    public LimitCounts Counts { get; init; } = LimitCounts.Hours;
}

/// <summary>A quest as plain values, for a save.</summary>
public sealed record QuestState(string Name, string Kind, double Began)
{
    public IReadOnlyList<QuestWaits> Waits { get; init; } = [];
    public IReadOnlyList<QuestRuns> Limits { get; init; } = [];
    public IReadOnlyList<QuestCame> Came { get; init; } = [];
    public IReadOnlyList<QuestHolds> Parts { get; init; } = [];
    public IReadOnlyDictionary<string, string>? Facts { get; init; }
    public string? End { get; init; }
    public double? EndedAt { get; init; }
    public string? Fault { get; init; }
    public string? Asker { get; init; }
    public double? AskedAt { get; init; }
    public QuestAnswer Answer { get; init; }
    public double? AnsweredAt { get; init; }
    public string? HeldBy { get; init; }
    public double? HeldAt { get; init; }
    public double? HeldPlayAt { get; init; }
}

/// <summary>All quests as plain values, for a save.</summary>
/// <param name="Taken">How many have ever been taken. The next one's name goes by it.</param>
/// <param name="Quests">Each of them, in the order in which they were taken.</param>
public sealed record QuestsState(long Taken, IReadOnlyList<QuestState> Quests);
