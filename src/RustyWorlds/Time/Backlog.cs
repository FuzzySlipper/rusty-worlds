namespace RustyWorlds.Time;

/// <summary>
/// Work that is done later than it happens, because it is slow or far away: a river's level, lying snow, a herd nobody sees. It
/// isn't on the clock's list. It knows how far it has got, and catches up when someone looks, in steps at fixed moments of the
/// clock, so that it comes out the same however often that is.
/// <para>It knows nothing of the clock, so a game may have it catch up beside the game's own steps, as long as nothing else
/// touches it meanwhile. If the game has to know a moment exactly, such as when a caravan arrives, that is <see cref="Due"/>.</para>
/// </summary>
/// <param name="period">How far apart its steps are, on the game's clock.</param>
/// <param name="reached">The time it has reached, for a new one or from a save.</param>
/// <param name="step">Does one step, and is given its moment. The weather and the like are to be asked for as they were then.</param>
public sealed class Backlog(double period, double reached, Action<double> step)
{
    private readonly double period = period > 0 ? period : throw new ArgumentOutOfRangeException(nameof(period));

    /// <summary>The time it has reached. Save it with what the steps have made.</summary>
    public double Reached { get; private set; } = reached;

    /// <summary>
    /// Does the steps up to this time, or only so many of them, so that a long absence doesn't hold up the game. Returns whether
    /// it has caught up.
    /// </summary>
    public bool CatchUp(double now, int most = int.MaxValue)
    {
        for (double at = Every.After(Reached, period, 0); at <= now; at = Every.After(Reached, period, 0))
        {
            if (most-- <= 0) return false;
            step(at);
            Reached = at;
        }
        return true;
    }
}
