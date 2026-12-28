using System.Numerics;
using Crossroads.Containers;
using Crossroads.Tests.Towns;
using Crossroads.Towns;
using Crossroads.Trade;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace Crossroads.Tests.Trade;

/// <summary>Buying, selling, swapping and stealing in the shops of both villages, with everything there is counted after each.</summary>
public sealed class VillageShopTests(ITestOutputHelper output)
{
    private static LaidTown Village(string which) => which == "old" ? OldVillage.Lay(default) : WalledVillage.Lay(WalledVillageTests.Slope(), 1, out _)!;

    /// <summary>The same in each: whoever has their work there sells, at the price they say, and the goods are all still there afterwards, also after a save.</summary>
    [Theory]
    [InlineData("old")]
    [InlineData("walled")]
    public void One_buys_sells_and_swaps(string village) => TownPlay.Play(Village(village), game =>
    {
        Assert.NotEmpty(game.Life.Trade.Shops);
        game.Life.PassTo(10);
        game.Step(60);
        output.WriteLine(string.Join('\n', game.Life.Trade.Shops.Select(one => $"{one.Key} {one.House.Name}: {(game.Life.Trade.KeeperOf(one) is ActorId who ? game.Life.NameOf(who) : "nobody")}")));
        Shop shop = game.Life.Trade.Shops.First(one => game.Life.Trade.KeeperOf(one) is not null && one.House.Kind is "shop" or "corner shop");
        string key = shop.Key;
        StandBefore(game, shop);
        Whole(game, "at first");

        // One look at it, and what it says is what is paid.
        Assert.Null(Begin("search", shop.Counter, null));
        Lot apples = On(shop.Counter, "apple");
        Use buy = Offered(shop.Counter, "buy", new(apples, 3));
        output.WriteLine($"{buy.Words}: {game.Life.Trade.About(apples)}");
        ulong price = TradeGoods.Buying(apples.Item, 3, 0).Total, had = Coins(), till = Till();
        Assert.Contains(TradeGoods.Say(price), buy.Words);
        Assert.Null(Begin("buy", shop.Counter, new(apples, 3)));
        Assert.Equal((had - price, till + price, 3UL), (Coins(), Till(), Has("apple")));
        Whole(game, "after buying");

        // Sold straight back they bring less.
        Assert.Null(Begin("sell", shop.Counter, new(Mine("apple"), 3)));
        Assert.True(Coins() < had && Has("apple") == 0, $"{Coins()} of {had}");
        Assert.Equal(had + till, Coins() + Till());
        Whole(game, "after selling");

        // The cup goes for the knife, and coins only make up what is left between them.
        Lot cup = Mine("cup");
        Assert.Null(Begin("offer", shop.Counter, new(cup)));
        Assert.Equal(1UL, Has("cup"));
        Lot knife = On(shop.Counter, "knife");
        output.WriteLine(Offered(shop.Counter, "buy", new(knife)).Words);
        ulong all = Coins() + Till();
        Assert.Null(Begin("buy", shop.Counter, new(knife)));
        Assert.Equal((0UL, 1UL, all), (Has("cup"), Has("knife"), Coins() + Till()));
        Assert.Empty(game.Life.Trade.OffersAt(shop));
        Whole(game, "after the swap");
        output.WriteLine(string.Join('\n', game.Life.Happened.Last.Select(one => one.Why)));

        ulong mine = Coins();
        game.Reload();
        game.Step(1);
        shop = game.Life.Trade.Shops.Single(one => one.Key == key);
        Assert.Equal((mine, 1UL), (Coins(), Has("knife")));
        On(shop.Counter, "cup");
        Whole(game, "after loading");

        string? Begin(string verb, string thing, Portion? what) => game.Life.Uses.Begin(game.Life.Player, thing, verb, what)?.Why;
        Use Offered(string thing, string verb, Portion what) => VillageShopTests.Offered(game, thing, verb, what);
        Lot On(string thing, string item) => Lots(thing).First(lot => lot.Item.Value == item);
        IReadOnlyList<Lot> Lots(string thing) => game.Life.Trade.Contents.TryGet(thing, out HoldsThings? its) ? its.Lots : throw new InvalidOperationException($"There is no {thing}.");
        ulong Till() => TradeGoods.Money.In(Lots(shop.Till));
        ulong Coins() => TradeGoods.Money.In(Pack(game).Lots);
        ulong Has(string item) => Pack(game).Lots.Where(lot => lot.Item.Value == item).Aggregate(0UL, (sum, lot) => sum + lot.Count);
        Lot Mine(string item) => Pack(game).Lots.First(lot => lot.Item.Value == item);
    });

    /// <summary>The first price that is asked opens the till. That is no change, and what was shown is what is then paid, worked out once.</summary>
    [Fact]
    public void The_first_price_asked_is_the_one_that_is_paid() => AtTheShop((game, shop, counter) =>
    {
        Lot apples = On(game, shop.Counter, "apple");
        Use shown = Offered(game, shop.Counter, "buy", new(apples, 3));
        Assert.Equal(1, counter.WorkedOut);
        Assert.Equal(shown.Words, Offered(game, shop.Counter, "buy", new(apples, 3)).Words);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "buy", new(apples, 3)));
        Assert.Equal(1, counter.WorkedOut);
        Offered(game, shop.Counter, "buy", new(On(game, shop.Counter, "apple"), 3));
        Assert.Equal(2, counter.WorkedOut);
    });

    /// <summary>What was offered and has gone another way is no longer offered, and what one buys next is paid in coins.</summary>
    [Fact]
    public void What_has_left_the_pack_is_no_longer_offered() => AtTheShop((game, shop, _) =>
    {
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "search"));
        Lot cup = Pack(game).Lots.First(lot => lot.Item.Value == "cup");
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "offer", new(cup)));
        Assert.Single(game.Life.Trade.OffersAt(shop));
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "sell", new(cup)));
        Assert.Null(game.Life.Trade.Offering);
        ulong had = TradeGoods.Money.In(Pack(game).Lots);
        Lot apple = On(game, shop.Counter, "apple");
        ulong price = TradeGoods.Buying(apple.Item, 1, 0).Total;
        Assert.Equal($"Buy ({TradeGoods.Say(price)})", Offered(game, shop.Counter, "buy", new(apple, 1)).Words);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "buy", new(apple, 1)));
        Assert.Equal(had - price, TradeGoods.Money.In(Pack(game).Lots));
        Whole(game, "after all that");
    });

    /// <summary>The key stays down for many updates, with money and apples enough for more. That is one press, and the next one buys again.</summary>
    [Fact]
    public void One_press_buys_once_and_the_next_one_again() => AtTheShop((game, shop, _) =>
    {
        TownLife life = game.Life;
        Search search = null!;
        search = new(life.Uses, life.Trade.Contents, life.Player, asked => life.Uses.Begin(life.Player, shop.Counter, asked.Do, new Portion(search.Open.Places[search.Chosen]!.Value.Lot, search.Many)));
        life.Trade.Search = search;
        UseKey key = new(life.Uses, new Pointing(life.Uses, life.Player), life.Player, _ => throw new InvalidOperationException("Only the counter is meant.")) { Search = search };
        Assert.Null(life.Uses.Begin(life.Player, shop.Counter, "search"));
        search.Choose(ofOwn: false, search.Open.Places.ToList().FindIndex(line => line?.Lot.Item.Value == "apple"));
        ulong had = TradeGoods.Money.In(Pack(game).Lots), price = TradeGoods.Buying(search.Open.Places[search.Chosen]!.Value.Lot.Item, 1, 0).Total;
        Assert.True(had >= 2 * price && search.Open.Places[search.Chosen]!.Value.Lot.Count >= 2);
        for (ulong presses = 1; presses <= 2; presses++)
        {
            search.More(1 - (int)search.Many);
            for (int updates = 0; updates < 60; updates++) Assert.Null(key.Update(isDown: true, 1 / 60f));
            Assert.Null(key.Update(isDown: false, 1 / 60f));
            Assert.Equal((presses, had - presses * price), (Mine(game).Count, TradeGoods.Money.In(Pack(game).Lots)));
        }
        Whole(game, "after two presses");

        static Lot Mine(TownPlay game) => Pack(game).Lots.Single(lot => lot.Item.Value == "apple");
    });

    /// <summary>At night nobody is there to deal with. What one takes then is stolen, and is still counted.</summary>
    [Fact]
    public void Without_a_keeper_one_can_only_steal() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.PassTo(2);
        game.Step(5);
        Shop shop = game.Life.Trade.Shops[0];
        Assert.Null(game.Life.Trade.KeeperOf(shop));
        StandBefore(game, shop);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "search"));
        Assert.True(game.Life.Trade.Contents.TryGet(shop.Counter, out HoldsThings? counter));
        Lot first = counter.Lots[0];
        Assert.Equal("Nobody is here to deal with.", game.Life.Uses.Begin(game.Life.Player, shop.Counter, "buy", new Portion(first, 1))?.Why);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "take", new Portion(first, 1)));
        Assert.Contains(game.Life.Happened.Last, one => one.What == "take" && one.Why!.Contains("without paying"));
        Assert.Contains(Pack(game).Lots, lot => lot.Item == first.Item && game.Life.Trade.IsOf(shop, lot));
        Whole(game, "after stealing");
    });

    /// <summary>Days go by, slept through or lived through, and a counter fills up again. Everything that came is still counted, and the till has only what was earned.</summary>
    [Fact]
    public void Days_go_by_and_nothing_is_lost() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Whole(game, "at first");
        for (int day = 0; day < 4; day++)
        {
            game.Life.PassTo(10);
            game.Step(1);
            Shop shop = game.Life.Trade.Shops[day % game.Life.Trade.Shops.Count];
            StandBefore(game, shop);
            Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "search"));
            Assert.True(game.Life.Trade.Contents.TryGet(shop.Counter, out HoldsThings? counter));
            foreach ((ItemDefinition item, ulong count) in TradeGoods.StockOf(shop.House.Kind))
                Assert.True(counter.Lots.Where(lot => lot.Item == item.Id).Aggregate(0UL, (sum, lot) => sum + lot.Count) >= count, $"{shop.House.Name} has too little {item.Id.Value} on day {day}.");
            game.Life.Uses.Begin(game.Life.Player, shop.Counter, "take", new Portion(counter.Lots[0], 1));
            Whole(game, $"on day {day}");
            game.Reload();
            Whole(game, $"on day {day}, loaded");
        }
        output.WriteLine(string.Join('\n', game.Life.Trade.Tally.Days));
    });

    /// <summary>A counter burns with its house, and is there again with the house. Another village has goods of its own, whatever it is called.</summary>
    [Fact]
    public void A_shop_goes_with_its_house_and_its_village() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        VillageTrade trade = game.Life.Trade;
        Shop shop = trade.Shops[0];
        Whole(game, "at first");
        game.Life.Burn(shop.House.Number, true);
        game.Step(.1);
        Assert.False(trade.Contents.TryGet(shop.Counter, out _));
        Whole(game, "burnt");
        game.Life.Burn(shop.House.Number, false);
        game.Step(.1);
        Assert.True(trade.Contents.TryGet(shop.Counter, out _));
        Whole(game, "built again");
        // Nothing is gone, and what is on the counter comes into the world when somebody first looks.
        Assert.DoesNotContain(trade.Tally.All, one => one.Went > 0);
        StandBefore(game, shop);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "search"));
        Whole(game, "looked at");
        game.Life.MoveInto(OldVillage.Lay(new(30, 0, 10)));
        game.Step(.1);
        Assert.Contains(trade.Tally.All, one => one.Went > 0);
        Whole(game, "in another village");
    });

    /// <summary>By day in the old village, before a counter with somebody behind it.</summary>
    private void AtTheShop(Action<TownPlay, Shop, Counter> then) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.PassTo(10);
        game.Step(60);
        Shop shop = game.Life.Trade.Shops.First(one => game.Life.Trade.KeeperOf(one) is not null && one.House.Kind is "shop" or "corner shop");
        StandBefore(game, shop);
        Assert.True(game.Life.Uses.TryGet(shop.Counter, out Usable at));
        Assert.True(at.Actor.TryGet(out IOffersUses? counter));
        then(game, shop, Assert.IsType<Counter>(counter));
    });

    private static Lot On(TownPlay game, string thing, string item) => game.Life.Trade.Contents.TryGet(thing, out HoldsThings? its) ? its.Lots.First(lot => lot.Item.Value == item) : throw new InvalidOperationException($"There is no {thing}.");

    private static HoldsThings Pack(TownPlay game) => game.Life.Roster.TryGet(game.Life.Player, out Actor? player) ? Contents.PackOf(player)! : throw new InvalidOperationException("The player isn't here.");

    private static Use Offered(TownPlay game, string thing, string verb, Portion what)
    {
        Assert.True(game.Life.Uses.TryGet(thing, out Usable at));
        List<Use> uses = [];
        game.Life.Uses.Of(game.Life.Player, at, uses, what);
        return uses.First(use => use.Verb.Name == verb);
    }

    /// <summary>Has the player stand before a counter, on the side of the door. Whoever serves is behind it.</summary>
    private static void StandBefore(TownPlay game, Shop shop)
    {
        game.Player = shop.Stands.Centre - Vector3.UnitY * (shop.Stands.Size.Y / 2) + Facing.Forward(shop.House.Yaw) * (shop.Stands.Size.Z / 2 + .5f);
        game.Step(.1);
    }

    /// <summary>What there is now of everything is what came less what went.</summary>
    private static void Whole(TownPlay game, string when)
    {
        IReadOnlyDictionary<ItemDefinitionId, ulong> now = game.Life.Trade.Count();
        Assert.NotEmpty(now);
        foreach (Counted one in game.Life.Trade.Tally.All)
            Assert.True(now.GetValueOrDefault(one.Item) + one.Went == one.Came, $"{when}: {now.GetValueOrDefault(one.Item)} {one.Item.Value}, and {one.Came} came and {one.Went} went.");
        Assert.All(now.Keys, item => Assert.Contains(game.Life.Trade.Tally.All, one => one.Item == item));
    }
}
