namespace RustyWorlds.Trading;

/// <summary>Something that can be bought and sold straight back for more than it cost.</summary>
/// <param name="What">What it is.</param>
/// <param name="Many">How many it takes at least.</param>
/// <param name="Costs">The least that they cost, all at once or bit by bit.</param>
/// <param name="Brings">The most that they bring.</param>
public readonly record struct Earns<T>(T What, int Many, ulong Costs, ulong Brings);

/// <summary>
/// Whether anybody can earn by buying from a shop and selling straight back to it. It is for a game's tests, with its own goods and
/// prices. It also finds what only rounding does: ten bought together, and sold one at a time.
/// </summary>
public static class BackAndForth
{
    /// <summary>All goods with which somebody earns, each with the smallest number that does it. An empty list is what a game wants.</summary>
    /// <param name="goods">What the shop trades in.</param>
    /// <param name="buy">What so many cost, or null when they can't be bought like that.</param>
    /// <param name="sell">What so many bring, or null when the shop doesn't take them.</param>
    /// <param name="upTo">How many of a kind to try it with.</param>
    public static IReadOnlyList<Earns<T>> Of<T>(IEnumerable<T> goods, Func<T, int, ulong?> buy, Func<T, int, ulong?> sell, int upTo = 20)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(upTo, 1);
        List<Earns<T>> found = [];
        ulong?[] costs = new ulong?[upTo + 1], brings = new ulong?[upTo + 1];
        costs[0] = brings[0] = 0;
        foreach (T what in goods)
        {
            ulong?[] bought = [0, .. Enumerable.Range(1, upTo).Select(many => buy(what, many))], sold = [0, .. Enumerable.Range(1, upTo).Select(many => sell(what, many))];
            for (int many = 1; many <= upTo; many++)
            {
                costs[many] = brings[many] = null;
                for (int last = 1; last <= many; last++)
                {
                    if (bought[last] + costs[many - last] is ulong cost && !(costs[many] <= cost)) costs[many] = cost;
                    if (sold[last] + brings[many - last] is ulong gain && !(brings[many] >= gain)) brings[many] = gain;
                }
                if (costs[many] is not ulong least || brings[many] is not ulong most || most <= least) continue;
                found.Add(new(what, many, least, most));
                break;
            }
        }
        return found;
    }
}
