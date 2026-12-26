namespace RustyWorlds.Saving;

/// <summary>
/// The slots that are for autosaves alone: "auto-1", "auto-2" and so on. A game keeps its other saves, made by hand or by a key,
/// under other names, so that none of these ever takes their place.
/// </summary>
public sealed class AutosaveSlots
{
    private readonly string[] names;

    /// <param name="name">What their names begin with.</param>
    /// <param name="keeps">How many the game keeps.</param>
    public AutosaveSlots(string name, int keeps)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(keeps, 1);
        names = [.. Enumerable.Range(1, keeps).Select(number => $"{name}-{number}")];
    }

    public IReadOnlyList<string> Names => names;

    /// <summary>
    /// The slot for the next one: the first that is free, or else the one with the oldest save. That save has to stay until the new one is
    /// written whole. If it never is, the same slot is next again.
    /// </summary>
    /// <param name="used">The game's slots that hold a save, the oldest first. Any that isn't one of these is passed over, such as one from when the game kept more.</param>
    public string Next(IReadOnlyList<string> used)
    {
        ArgumentNullException.ThrowIfNull(used);
        return Array.Find(names, name => !used.Contains(name)) ?? used.First(names.Contains);
    }
}
