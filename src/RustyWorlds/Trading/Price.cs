using System.Globalization;

namespace RustyWorlds.Trading;

/// <summary>One line of what a price is made of: "the shop's share 4".</summary>
/// <param name="What">What it is for, in the game's words.</param>
/// <param name="Amount">How much it adds, or takes off.</param>
public readonly record struct PricePart(string What, long Amount);

/// <summary>
/// What something costs, and what that is made of. The parts add up to it exactly. It is worked out once, for all of what is
/// bought, and is what is shown, asked for and paid.
/// </summary>
public sealed record Price(ulong Total, IReadOnlyList<PricePart> Parts)
{
    public static Price Nothing { get; } = new(0, []);

    /// <summary>The same in one line, such as "12: worth 10, the shop's share 4, she likes you -2".</summary>
    public override string ToString() => Parts.Count < 2 ? Total.ToString(CultureInfo.InvariantCulture)
        : $"{Total.ToString(CultureInfo.InvariantCulture)}: {string.Join(", ", Parts.Select(part => $"{part.What} {part.Amount.ToString(CultureInfo.InvariantCulture)}"))}";
}

/// <summary>
/// Works out a price from the parts that a game brings, one after the other: what it is worth, this shop, this region, how worn it
/// is, how well they like you. Each adds something or is a share of what there is so far. Only the end is rounded, half a coin up,
/// and each part shows by how much it changed the rounded sum.
/// </summary>
/// <example><code>
/// Price price = new Pricing("worth", loaf.Worth * 3).Times("the shop's share", 1.4m).Times("she likes you", .9m).Round(atLeast: 1);
/// </code></example>
public sealed class Pricing
{
    private readonly List<(string What, decimal Sum)> steps = [];
    private decimal sum;

    /// <summary>Begins with what all of it is worth together.</summary>
    public Pricing(string what, decimal worth) => Add(what, worth);

    /// <summary>Adds something, or takes it off.</summary>
    public Pricing Plus(string what, decimal amount) => Add(what, amount);

    /// <summary>Makes it so many times what it is so far: 1.2 for a fifth more, .9 for a tenth less.</summary>
    public Pricing Times(string what, decimal factor) => Add(what, sum * factor - sum);

    /// <summary>
    /// The same with a part that whoever looks at the price mustn't know of, such as that the sword is cursed. It is in the price and
    /// not in the list: its amount goes with the part before it. A price that is odd without a reason can still be noticed, so a
    /// game that doesn't want that leaves it out of the price as well.
    /// </summary>
    public Pricing Secretly(decimal amount)
    {
        sum += amount;
        steps[^1] = steps[^1] with { Sum = sum };
        return this;
    }

    private Pricing Add(string what, decimal amount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(what);
        sum += amount;
        steps.Add((what, sum));
        return this;
    }

    /// <summary>The price in whole coins. It is never less than nothing.</summary>
    /// <param name="atLeast">What it costs at least, such as 1 for what shouldn't be free because it is cheap.</param>
    /// <param name="least">What the part is called that brings it up to that.</param>
    public Price Round(ulong atLeast = 0, string least = "at least")
    {
        List<PricePart> parts = [];
        decimal was = 0;
        foreach ((string what, decimal so) in steps)
        {
            decimal now = decimal.Round(so, MidpointRounding.AwayFromZero);
            if (now != was || parts.Count == 0) parts.Add(new(what, (long)(now - was)));
            was = now;
        }
        if (was < atLeast)
        {
            parts.Add(new(least, (long)(atLeast - was)));
            was = atLeast;
        }
        return new((ulong)was, parts);
    }
}
