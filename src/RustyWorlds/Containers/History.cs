using System.Text.Json.Serialization;
using RustyWorlds.Actors;
using RustyWorlds.Handling;

namespace RustyWorlds.Containers;

/// <summary>One line of a history: something has become of what is followed.</summary>
/// <param name="What">In one word: the game's own, or one of <see cref="Became"/>.</param>
/// <param name="At">When, on the game's clock.</param>
public sealed record Happened(string What, double At)
{
    /// <summary>Whether that was the end of it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsEnd { get; init; }

    /// <summary>What has it from then on, or who. Null at its end.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Holder? In { get; init; }

    /// <summary>What that was called then (<see cref="IHistoryRules.Call(in Holder)"/>). At an end it is what it was in last.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public string? InName { get; init; }

    /// <summary>Where that was, or null when nobody knows, and how the place was called.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Spot? Where { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public string? WhereName { get; init; }

    /// <summary>Who did it, or null when nobody did, and what they were called.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public ActorId? By { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public string? ByName { get; init; }

    /// <summary>What else the game said of it (<see cref="Cause.Because"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public string? Because { get; init; }
}

/// <summary>What has become of one that is followed, the first line first.</summary>
/// <param name="Name">What it goes by.</param>
/// <param name="Lines">The first line, and after it the last ones.</param>
public sealed record History(string Name, IReadOnlyList<Happened> Lines)
{
    /// <summary>How many lines are missing after the first.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Missing { get; init; }

    /// <summary>Whether somebody still waits for it, so that all of its lines are kept after its end (<see cref="Histories.Await"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsAwaited { get; init; }

    /// <summary>Where it is, or how it ended.</summary>
    [JsonIgnore] public Happened Last => Lines[^1];
    [JsonIgnore] public bool IsOver => Last.IsEnd;

    /// <summary>How many lines there ever were.</summary>
    [JsonIgnore] public int Ever => Lines.Count + Missing;
}
