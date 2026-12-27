namespace RustyWorlds.Towns;

/// <summary>
/// How a town is laid out from one moment on, until the game makes it anew. Whoever asked for the nearest before that and still waits is measured against the one they knew.
/// </summary>
/// <param name="elsewhere">Where those buildings are of which the game had said something when it began.</param>
internal sealed class Laying(IReadOnlyDictionary<int, Standing> elsewhere)
{
    /// <summary>The plan, once it is in. It stays null if the town was made anew before that.</summary>
    internal TownPlan? Plan { get; set; }
    internal IReadOnlyDictionary<int, Standing> Elsewhere => elsewhere;
}

/// <summary>Where a building is after the game has said something of it, until it says something else.</summary>
internal sealed class Standing(BuildingChange change)
{
    /// <summary>What it has said.</summary>
    internal BuildingChange Change => change;

    /// <summary>Where it is, or null when it stands nowhere.</summary>
    internal Site? Site { get; set; }
    internal bool IsKnown { get; set; }
}
