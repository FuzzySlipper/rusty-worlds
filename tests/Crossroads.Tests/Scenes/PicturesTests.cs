using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Trade;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Scenes;

public sealed class PicturesTests
{
    /// <summary>One that is named and isn't there would leave only a name, and nobody would notice.</summary>
    [Fact]
    public void Every_picture_that_is_named_is_there_and_no_other() =>
        Assert.Equal(Pictures.Things.Order(), Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "content", "pictures")).Select(Path.GetFileNameWithoutExtension).Order());

    [Fact]
    public void Whatever_the_villages_sell_and_pay_with_and_the_land_gives_has_a_picture() =>
        Assert.All([.. TradeGoods.ForSale, TradeGoods.Copper.Id, TradeGoods.Silver.Id, StreetGoods.Bread.Id, StreetGoods.HouseKey.Id, StreetGoods.Ring.Id, TradeGoods.Berries.Id, TradeGoods.Meat.Id, TradeGoods.Hide.Id, TradeGoods.Antlers.Id], item => Assert.Contains(item.Value, Pictures.Things));

    [Fact]
    public void A_request_has_the_picture_of_the_thing_it_is_about()
    {
        Assert.Equal("pictures/apple.svg", Pictures.Of(new Asked("eat", "apple"), null));
        Assert.Null(Pictures.Of(new Asked("talk", "Anna"), null));
        Assert.Null(Pictures.Of(new Asked("pack"), null));
        Assert.Null(Pictures.Of(null, null));
    }
}
