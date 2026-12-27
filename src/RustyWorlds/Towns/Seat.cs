using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>One person's place in a building, or in the open air of the town. Which spot that is comes out up close (<see cref="Town.SpotOf"/>).</summary>
/// <param name="Building">The number of the building.</param>
/// <param name="For">What it is for.</param>
/// <param name="Index">Which of the building's spots for that, counted from 0 in their order.</param>
public readonly record struct Seat(int Building, GoodFor For, int Index);

/// <summary>One line of somebody's list of where they would be. If there is nothing free, the next line counts.</summary>
/// <param name="For">What they want there, and as whom.</param>
/// <param name="In">Only in this building. Null is any building that is good for it.</param>
/// <param name="Near">Then the nearest to this point, in the town's own coordinates. Without it the one with the lowest number comes first.</param>
public readonly record struct Choice(GoodFor For, int? In = null, Vector3? Near = null);

/// <summary>Somebody whose day brings them somewhere in this part of it.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Choices">Where they would be, the best first. A home of their own at the end sees to it that nobody is left over.</param>
/// <param name="Turn">Whoever has the lower one is asked first: those who live in a house before its guests, the shopkeeper before the help.</param>
/// <param name="Draw">Decides among those with the same turn, the lowest first. <see cref="DrawOf"/> gives everyone another each day.</param>
public readonly record struct Seeker(ActorId Who, IReadOnlyList<Choice> Choices, int Turn = 0, ulong Draw = 0)
{
    /// <summary>Somebody's own number for a day. It is the same whenever it is asked, and tomorrow somebody else is first.</summary>
    public static ulong DrawOf(ActorId who, long day)
    {
        ulong hash = who.Value ^ unchecked((ulong)day * 0x9E3779B97F4A7C15);
        hash = unchecked((hash ^ hash >> 30) * 0xbf58476d1ce4e5b9);
        hash = unchecked((hash ^ hash >> 27) * 0x94d049bb133111eb);
        return hash ^ hash >> 31;
    }
}

/// <summary>A spot as it was named, and what was found there.</summary>
/// <param name="Named">What the game said.</param>
/// <param name="Checked">Whether anybody has looked since the ground there was loaded or changed.</param>
/// <param name="At">Where one stands, or null where nobody can. Before it is checked this is what the game said.</param>
public readonly record struct SeenSpot(TownSpot Named, bool Checked, Spot? At);

/// <summary>The places for one thing in one building, and which are taken.</summary>
internal sealed class Slots
{
    private readonly HashSet<int> taken = [];
    private readonly IReadOnlyCollection<int> bad;
    private readonly int last;
    // Nothing below this is free. Those who come first take the first ones, so it hardly ever goes back.
    private int from;

    internal Slots(Building building, int said, Less? less)
    {
        (Building, bad) = (building, less?.Bad ?? []);
        Many = less?.Many(said) ?? said;
        // Whoever named more spots than they said has some to spare for those that nobody can stand at.
        for (int index = 0, good = 0; good < Many; index++)
            if (!bad.Contains(index)) (good, last) = (good + 1, index);
    }

    internal Building Building { get; }
    internal int Many { get; }
    internal int Free => Many - taken.Count;

    internal bool Take(int index)
    {
        if (Many == 0 || index < 0 || index > last || bad.Contains(index)) return false;
        return taken.Add(index);
    }

    internal int TakeFirst()
    {
        while (!Take(from)) from++;
        return from++;
    }

    internal void Leave(int index)
    {
        if (taken.Remove(index)) from = Math.Min(from, index);
    }
}

/// <summary>What was found up close of one building's spots for one thing.</summary>
internal sealed class Less
{
    /// <summary>How many there are, or null when nobody has looked.</summary>
    internal int? Spots { get; set; }

    /// <summary>Which of them nobody can stand at.</summary>
    internal SortedSet<int> Bad { get; init; } = [];

    internal int Many(int said) => Spots is int spots ? Math.Min(said, spots - Bad.Count) : said;
}
