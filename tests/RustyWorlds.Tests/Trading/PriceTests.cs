using RustyWorlds.Trading;

namespace RustyWorlds.Tests.Trading;

public sealed class PriceTests
{
    [Fact]
    public void It_is_rounded_once_and_its_parts_add_up_to_it()
    {
        Price price = new Pricing("worth", 3 * 1.5m).Times("the shop's share", 1.4m).Plus("carried here", .3m).Times("she likes you", .9m).Round();
        // 4.5, 6.3, 6.6, 5.94. Rounding each step on its own would come to 7.
        Assert.Equal((6UL, "6: worth 5, the shop's share 1, carried here 1, she likes you -1"), (price.Total, price.ToString()));
        Assert.Equal((long)price.Total, price.Parts.Sum(part => part.Amount));
    }

    [Fact]
    public void Whatever_the_parts_they_add_up()
    {
        Random dice = new(1);
        for (int i = 0; i < 2000; i++)
        {
            Pricing pricing = new("worth", dice.Next(0, 5000) / 100m);
            for (int part = dice.Next(6); part > 0; part--)
                _ = dice.Next(3) switch
                {
                    0 => pricing.Plus($"plus {part}", dice.Next(-900, 900) / 100m),
                    1 => pricing.Times($"times {part}", dice.Next(0, 250) / 100m),
                    _ => pricing.Secretly(dice.Next(-900, 900) / 100m),
                };
            Price price = pricing.Round(atLeast: (ulong)dice.Next(3));
            Assert.Equal((long)price.Total, price.Parts.Sum(part => part.Amount));
        }
    }

    [Fact]
    public void A_part_that_nobody_may_know_of_is_in_the_price_and_not_in_the_list()
    {
        Price price = new Pricing("worth", 40).Secretly(-25).Times("the shop's share", 1.2m).Round();
        Assert.Equal((18UL, "18: worth 15, the shop's share 3"), (price.Total, price.ToString()));
    }

    [Fact]
    public void What_is_cheap_is_not_free_and_no_price_is_below_nothing()
    {
        Assert.Equal("1: worth 0, at least 1", new Pricing("worth", .2m).Round(atLeast: 1).ToString());
        Assert.Equal(0UL, new Pricing("worth", 2).Plus("owed to you", -5).Round().Total);
        Assert.Equal("3", new Pricing("worth", 3).Round().ToString());
    }

    [Fact]
    public void Buying_and_selling_back_that_earns_is_found_also_where_only_rounding_does_it()
    {
        // Bread costs 1.4 and brings 0.6: rounded for ten at once that is 14, and rounded one at a time it brings 10. Rope costs 1.1 and
        // brings 0.9, so ten cost 11, and one at a time 10. A ring simply brings too much. Nobody buys ash.
        (string Name, decimal Buy, decimal? Sell)[] goods = [("bread", 1.4m, .6m), ("rope", 1.1m, .9m), ("nail", .24m, .5m), ("ring", 5, 6), ("ash", 1, null)];
        IReadOnlyList<Earns<string>> found = BackAndForth.Of(goods.Select(one => one.Name), (what, many) => Round(goods.First(one => one.Name == what).Buy * many),
            (what, many) => goods.First(one => one.Name == what).Sell is decimal each ? Round(each * many) : null);
        Assert.Equal([new("nail", 1, 0, 1), new("ring", 1, 5, 6)], found);

        // Cheaper by the dozen, and dear one at a time.
        Assert.Equal([new Earns<string>("egg", 12, 10, 12)], BackAndForth.Of(["egg"], (_, many) => many == 12 ? 10UL : 2UL * (ulong)many, (_, many) => (ulong)many));

        static ulong? Round(decimal sum) => new Pricing("worth", sum).Round().Total;
    }
}
