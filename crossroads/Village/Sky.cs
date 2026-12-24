namespace Crossroads.Village;

/// <summary>
/// The weather, worked out from the time alone: every storm comes two hours of the day earlier than the last and lasts three.
/// </summary>
internal static class Sky
{
    private const double Lasts = 3 * 3600;

    internal static bool Raining(double now) => now >= Begins(DayOf(now)) && now < Begins(DayOf(now)) + Lasts || now < Begins(DayOf(now) - 1) + Lasts;

    /// <summary>When a storm next begins or ends, later than this.</summary>
    internal static double NextChange(double now)
    {
        for (double day = DayOf(now) - 1; ; day++)
        {
            double begins = Begins(day);
            if (begins > now) return begins;
            if (begins + Lasts > now) return begins + Lasts;
        }
    }

    private static double DayOf(double now) => Math.Floor(now / VillageMap.Day);
    private static double Begins(double day) => day * VillageMap.Day + (3 + 22 * day) % 24 * 3600;
}

/// <summary>
/// Chance that can be asked for again: it goes by what is asked and not by how often anyone has rolled, so neither a save nor the
/// way time was cut can change it. What comes at a fixed moment goes by that moment, and a blow by whose it is and which.
/// </summary>
internal static class Dice
{
    /// <summary>Whether something that happens once in so many times happens at this moment.</summary>
    internal static bool Falls(string what, double moment, int onceIn)
    {
        return Mix((ulong)BitConverter.DoubleToInt64Bits(moment), what) % (ulong)onceIn == 0;
    }

    /// <summary>
    /// What a die with so many sides shows, from 1, for one question about one blow. Every question has a roll of its own, so one
    /// more that is asked some day doesn't change the others.
    /// </summary>
    /// <param name="seed">The game's.</param>
    /// <param name="who">Whose blow it is.</param>
    /// <param name="number">Which of theirs.</param>
    /// <param name="asked">What is asked: whether it hits, or how much the second die of a sword does.</param>
    /// <param name="sides">How many sides the die has.</param>
    internal static int Roll(int seed, string who, int number, string asked, int sides) => 1 + (int)(Mix(0xCBF29CE484222325, $"{seed} {who} {number} {asked}") % (ulong)sides);

    private static ulong Mix(ulong mixed, string what)
    {
        foreach (char letter in what) mixed = (mixed ^ letter) * 0x100000001B3;
        mixed = (mixed ^ mixed >> 30) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ mixed >> 27) * 0x94D049BB133111EB;
        return mixed ^ mixed >> 31;
    }
}
