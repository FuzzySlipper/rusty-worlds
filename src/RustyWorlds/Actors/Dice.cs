namespace RustyWorlds.Actors;

/// <summary>
/// The dice of one person. They are thrown once for each thing that person decides, and never once a step, so how the time is cut changes nothing that is decided.
/// A save keeps <see cref="State"/>, and then the next throw is what it would have been.
/// </summary>
/// <param name="state">What they begin with. Two people who begin with the same always throw the same, and with numbers close together the first
/// throws are close together too. So give them numbers far apart.</param>
public sealed class Dice(uint state)
{
    /// <summary>All there is to them.</summary>
    public uint State { get; set; } = state;

    /// <summary>The next throw, from 0 to just under 1.</summary>
    public float Next()
    {
        State = unchecked(State * 1664525 + 1013904223);
        return (State >> 8) / (float)(1 << 24);
    }
}
