using Crossroads.Trade;
using RustyWorlds.Trading;

namespace Crossroads.Tests.Trade;

/// <summary>What the shops in the villages ask and give.</summary>
public sealed class VillagePricesTests
{
    /// <summary>However well somebody is liked, and however they split it up: what they buy brings no more than it cost when they sell it straight back.</summary>
    [Fact]
    public void Nobody_earns_by_buying_and_selling_back()
    {
        Assert.NotEmpty(TradeGoods.ForSale);
        // They may have been liked less when they bought it, and never more than this.
        for (int liking = -12; liking <= 12; liking++)
            Assert.Empty(BackAndForth.Of(TradeGoods.ForSale, (what, many) => TradeGoods.Buying(what, (ulong)many, 12).Total, (what, many) => TradeGoods.Selling(what, (ulong)many, liking).Total, upTo: 30));
    }

    /// <summary>Whoever is liked pays less and gets more, and both can be read in the price.</summary>
    [Fact]
    public void Being_liked_shows_in_the_price()
    {
        var lantern = Crossroads.Containers.Goods.Lantern.Id;
        Price plain = TradeGoods.Buying(lantern, 1, 0), liked = TradeGoods.Buying(lantern, 1, 5), disliked = TradeGoods.Buying(lantern, 1, -5);
        Assert.True(liked.Total < plain.Total && plain.Total < disliked.Total, $"{liked.Total}, {plain.Total}, {disliked.Total}");
        Assert.True(TradeGoods.Selling(lantern, 1, 5).Total > TradeGoods.Selling(lantern, 1, -5).Total);
        Assert.Contains("they like you", $"{liked}");
        Assert.DoesNotContain("like you", $"{plain}");
    }
}
