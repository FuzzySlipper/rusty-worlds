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
internal sealed class Standing(int building)
{
    internal int Building => building;

    /// <summary>Where it is, or null when it stands nowhere or that isn't known.</summary>
    internal Site? Site { get; set; }
    internal bool IsKnown { get; set; }

    /// <summary>Whether it was asked for as soon as somebody had to wait. If the game couldn't tell then, it is asked again when the plan is in.</summary>
    internal bool WasAsked { get; set; }
}
