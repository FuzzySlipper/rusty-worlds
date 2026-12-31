namespace RustyWorlds.Settling;

/// <summary>Who speaks and who listens when two stand together, for whoever shows them. It says nothing of what is said, which is <see cref="Telling.Talk"/>'s.</summary>
/// <param name="Speaks">For how long one of them speaks at a time, in seconds.</param>
/// <param name="Rests">How often neither does, from 0 to 1.</param>
public sealed record Exchange(float Speaks = 5, float Rests = .2f)
{
    /// <summary>Whether the first of two is speaking now, or the other, or nobody. It is the same whichever of them is asked about first.</summary>
    /// <param name="one">The number of the one who is asked about,</param>
    /// <param name="other">and of the one beside them.</param>
    /// <param name="now">The game's own time, in seconds.</param>
    public (bool One, bool Other) At(ulong one, ulong other, double now)
    {
        (ulong first, ulong second) = one < other ? (one, other) : (other, one);
        ulong mixed = Mix(first * 0x9E3779B97F4A7C15 ^ second);
        // Not every pair changes over at the same moment.
        double turn = now / Speaks + (mixed >> 11) / (double)(1UL << 53);
        ulong says = Mix(mixed ^ (ulong)(long)Math.Floor(turn));
        if ((says >> 11) / (double)(1UL << 53) < Rests) return default;
        // Mostly they take turns, and now and then one goes on.
        bool firsts = ((long)Math.Floor(turn) & 1) == 0 ^ says % 5 == 0;
        return firsts == (one == first) ? (true, false) : (false, true);
    }

    private static ulong Mix(ulong mixed)
    {
        mixed = (mixed ^ mixed >> 30) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ mixed >> 27) * 0x94D049BB133111EB;
        return mixed ^ mixed >> 31;
    }
}
