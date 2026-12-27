namespace RustyWorlds.Developing;

/// <summary>
/// A part of an update that has a name, so that <see cref="Timings"/> can say what made the game slow: what Worlds does, or anything a game does itself.
/// A part that runs while another does is inside that one. Nothing else has to be said of it, and nothing has to be handed about.
/// <para>
/// Unless somebody has switched the timing on, and on any thread but the one the update runs on, it does nothing. What it measured can't be read
/// here, so that nothing in a game can go by it.
/// </para>
/// </summary>
/// <example><code>
/// private static readonly Part errands = new("errands");
///
/// using (errands.Time()) PlanErrands();
/// </code></example>
public sealed class Part
{
    /// <summary>Whoever times the update that runs on this thread. Between two updates, and while the timing is off, there is nobody.</summary>
    [ThreadStatic]
    internal static Timings? Timer;

    /// <param name="name">What it does, in a few words. Two of one name are the same part.</param>
    public Part(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        // So that two of them are the same by their reference alone.
        Name = string.Intern(name);
    }

    public string Name { get; }

    /// <summary>It begins now, and is over when what this returns is disposed of.</summary>
    public Timing Time() => Timer is { } timer ? timer.Enter(Name) : default;
}

/// <summary>A <see cref="Part"/> under way.</summary>
public readonly ref struct Timing
{
    private readonly Timings? timer;
    private readonly Timings.Node? node;

    internal Timing(Timings timer, Timings.Node node) => (this.timer, this.node) = (timer, node);

    public void Dispose() => timer?.Leave(node!);
}
