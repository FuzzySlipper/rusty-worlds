namespace Crossroads.Village;

/// <summary>One thing that happened, and when by the village's time.</summary>
/// <param name="Number">Counts up and never comes again, also after a save, so that a reader can tell new from old.</param>
/// <param name="At">When, in the village's seconds.</param>
/// <param name="What">Of what kind it is, in a word.</param>
/// <param name="Said">The whole of it in words.</param>
internal sealed record Happening(long Number, double At, string What, string Said)
{
    internal const int Kept = 80;

    /// <summary>Whom it happened to, who did it, and what with or for what reason, where there is such a thing.</summary>
    public string? Who { get; init; }
    public string? By { get; init; }
    public string? Why { get; init; }
}
