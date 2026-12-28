using Crossroads.Tests.Towns;
using Crossroads.Towns;
using Crossroads.Trade;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Trading;
using Xunit.Abstractions;

namespace Crossroads.Tests.Trade;

/// <summary>The flour that comes to the villages, the bread that is baked of it and those who eat it, with everything counted.</summary>
public sealed class DailyBreadTests(ITestOutputHelper output)
{
    private static LaidTown Village(string which) => which == "old" ? OldVillage.Lay(default) : WalledVillage.Lay(WalledVillageTests.Slope(), Walled, out _)!;

    /// <summary>The first walled village with a bakery in it. Not every one has got one.</summary>
    private static int Walled { get; } = Enumerable.Range(1, 40).First(number => WalledVillage.Lay(WalledVillageTests.Slope(), number, out _)?.Houses.Any(house => house.Kind == "oven house") == true);

    [Theory]
    [InlineData("old")]
    [InlineData("walled")]
    public void A_wagon_comes_the_baker_bakes_and_everybody_eats(string village) => TownPlay.Play(Village(village), game =>
    {
        VillageTrade trade = game.Life.Trade;
        Shop[] bakeries = [.. trade.Shops.Where(DailyBread.IsBakery)];
        string wagon = DailyBread.WagonOf(bakeries[0].In);
        ulong many = (ulong)bakeries.Length;
        game.Life.PassTo(5);
        game.Step(.1);
        Assert.False(trade.IsHere(wagon));
        ulong bread = Bread();
        game.Life.PassTo(7);
        game.Step(.1);
        Assert.Equal(DailyBread.Full * many, trade.Has(wagon, TradeGoods.Flour));
        Whole(game, "with the wagon");
        ulong flour = Flour();
        game.Life.PassTo(8);
        Assert.Equal(DailyBread.Full * many, Flour());
        Assert.Equal(flour, trade.Has(wagon, TradeGoods.Flour));
        game.Life.PassTo(9);
        // As many loaves as came of the flour that is gone.
        Assert.Equal((DailyBread.Full * many - Flour()) * DailyBread.OfASack, Bread() - bread);
        Assert.True(Bread() > (DailyBread.Loaves - DailyBread.OfASack) * many);
        bread = Bread();
        game.Life.PassTo(11);
        game.Step(.1);
        Assert.False(trade.IsHere(wagon));
        game.Life.PassTo(19);
        Assert.Equal(12ul, bread - Bread());
        Whole(game, "in the evening");
        output.WriteLine(string.Join('\n', trade.Tally.Days));

        ulong Bread() => bakeries.Aggregate(0ul, (sum, shop) => sum + trade.Has(shop.Counter, TradeGoods.Bread));
        ulong Flour() => bakeries.Aggregate(0ul, (sum, shop) => sum + trade.Has(shop.Bin, TradeGoods.Flour));
    });

    /// <summary>Whether somebody is by, sleeps, is far away or loads the game in the middle: the same goods in the same places, and the same has come and gone.</summary>
    [Fact]
    public void It_comes_out_the_same_however_the_time_passes()
    {
        string slept = After(30, static (game, _) => Sleep(game));
        Assert.Equal(slept, After(30, static (game, _) => Sleep(game), near: false));
        Assert.Equal(slept, After(30, static (game, day) =>
        {
            foreach (double hour in new[] { 1.5, 6, 6.2, 7.5, 8, 8.5, 13, 18.1, 23 }) game.Life.PassTo(hour);
            game.Life.PassTo(0);
        }));
        Assert.Equal(slept, After(30, static (game, day) =>
        {
            if (day % 7 == 3)
            {
                game.Life.PassTo(day % 2 == 0 ? 7 : 12);
                game.Reload();
            }
            Sleep(game);
        }));
        Assert.Contains("flour", slept);

        static void Sleep(TownPlay game)
        {
            game.Life.PassTo(12);
            game.Life.PassTo(0);
        }
    }

    /// <summary>The same in play, step by step, for the hours in which it all happens.</summary>
    [Fact]
    public void Whoever_watches_sees_what_whoever_sleeps_finds()
    {
        Assert.Equal(Morning(static game => game.Life.PassTo(10.5)), Morning(static game => { while (game.Life.Hour < 10.5) game.Step(); }));

        static string Morning(Action<TownPlay> passes)
        {
            string found = "";
            TownPlay.Play(OldVillage.Lay(default), game =>
            {
                game.Life.PassTo(5.9);
                passes(game);
                game.Step();
                found = Goods(game);
            });
            return found;
        }
    }

    [Fact]
    public void Without_the_wagon_bread_gets_dear_and_some_go_without_until_it_comes_again() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        VillageTrade trade = game.Life.Trade;
        Shop bakery = trade.Shops.First(DailyBread.IsBakery);
        List<decimal> dearth = [];
        trade.Bread.NoWagon = true;
        for (int day = 0; day < 5; day++) Day();
        output.WriteLine(string.Join(", ", dearth));
        Assert.Equal(2, dearth[^1]);
        Assert.Equal(0ul, trade.Has(bakery.Counter, TradeGoods.Bread));
        Assert.Single(game.Life.Happened.Last, one => one.What == "hungry");
        Price dear = TradeGoods.Buying(TradeGoods.Bread.Id, 1, 0, trade.Dearth(bakery, TradeGoods.Bread.Id)), usual = TradeGoods.Buying(TradeGoods.Bread.Id, 1, 0);
        Assert.True(dear.Total > usual.Total);
        Assert.Contains("flour is short", dear.ToString());
        game.Reload();
        trade = game.Life.Trade;
        Assert.True(trade.Bread.NoWagon);
        trade.Bread.NoWagon = false;
        Day();
        Day();
        Assert.Equal(1, dearth[^1]);
        Assert.Equal(2, game.Life.Happened.Last.Count(one => one.What == "hungry"));
        Whole(game, "with bread again");

        void Day()
        {
            game.Life.PassTo(12);
            dearth.Add(trade.Dearth(bakery, TradeGoods.Bread.Id));
            game.Life.PassTo(20);
            game.Life.PassTo(1);
        }
    });

    [Fact]
    public void A_bakery_that_has_burnt_down_gets_no_flour_and_bakes_no_bread() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        VillageTrade trade = game.Life.Trade;
        Shop bakery = trade.Shops.First(DailyBread.IsBakery);
        game.Life.PassTo(5);
        game.Life.Burn(bakery.House.Number, true);
        game.Step(.1);
        string before = Goods(game);
        game.Life.PassTo(20);
        game.Step(.1);
        // The wagon came and left with all it had.
        Assert.Equal(DailyBread.Full, trade.Tally.All.Single(one => one.Item == TradeGoods.Flour.Id).Went);
        Whole(game, "burnt");
        game.Life.Burn(bakery.House.Number, false);
        game.Step(.1);
        game.Life.PassTo(9);
        Assert.True(trade.Has(bakery.Counter, TradeGoods.Bread) >= 12, before);
        Whole(game, "built again");
    });

    /// <summary>What somebody takes off the wagon is missing in the bakery.</summary>
    [Fact]
    public void Flour_that_is_stolen_is_not_baked() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        VillageTrade trade = game.Life.Trade;
        Shop bakery = trade.Shops.First(DailyBread.IsBakery);
        trade.Bread.NoWagon = true;
        game.Life.PassTo(8.8);
        Assert.Equal(0ul, trade.Has(bakery.Bin, TradeGoods.Flour));
        trade.Bread.NoWagon = false;
        game.Life.PassTo(6.5);
        game.Step(.1);
        string wagon = DailyBread.WagonOf(bakery.In);
        game.Player = DailyBread.PlaceOfTheWagon(bakery.In)!.Value.Feet + new System.Numerics.Vector3(1.4f, 0, 0);
        game.Step(.1);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, wagon, "search"));
        Assert.True(trade.Contents.TryGet(wagon, out HoldsThings? its));
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, wagon, "take", new Portion(its.Lots[0], 3)));
        Assert.Contains(game.Life.Happened.Last, one => one.What == "take" && one.Why!.EndsWith("It belongs to the carter."));
        game.Life.PassTo(8);
        // The bin was empty, and only three of six were left to come.
        Assert.Equal(DailyBread.Full - 3, trade.Has(bakery.Bin, TradeGoods.Flour));
        Whole(game, "after stealing");
    });

    /// <summary>Beside the way in there is a place for the wagon, whichever village has been made up.</summary>
    [Fact]
    public void There_is_room_for_the_wagon()
    {
        Assert.NotNull(DailyBread.PlaceOfTheWagon(OldVillage.Lay(default, 1)));
        LaidTown[] walled = [.. Enumerable.Range(1, 30).Select(number => WalledVillage.Lay(WalledVillageTests.Slope(), number, out _)).OfType<LaidTown>()];
        output.WriteLine(string.Join('\n', walled.Take(5).Prepend(OldVillage.Lay(default)).Select(town => $"{town.Name}: from {town.WaysIn[0].At.Feet:0.0} to {DailyBread.PlaceOfTheWagon(town)?.Feet:0.0}")));
        output.WriteLine($"{walled.Count(town => town.Houses.Any(house => house.Kind == "oven house"))} of {walled.Length} have a bakery");
        Assert.NotEmpty(walled);
        Assert.All(walled, town => Assert.True(DailyBread.PlaceOfTheWagon(town) is not null, $"{town.Name} has no place for a wagon"));
    }

    /// <summary>The page shows what a loaf costs at every frame. That makes no new memory while nothing changes, and what it says is right as soon as something does.</summary>
    [Fact]
    public void To_look_at_the_price_of_bread_makes_no_new_memory() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        VillageTrade trade = game.Life.Trade;
        Shop bakery = trade.Shops.First(DailyBread.IsBakery);
        game.Life.PassTo(10);
        game.Step(60);
        Assert.NotNull(trade.KeeperOf(bakery));
        Assert.True(trade.Contents.TryGet(bakery.Counter, out HoldsThings? counter));
        Lot loaf = counter.Lots.First(lot => lot.Item == TradeGoods.Bread.Id);
        string usual = trade.Costs(bakery, loaf);
        Assert.DoesNotContain("flour is short", usual);
        long least = long.MaxValue;
        for (int i = 0; i < 200; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            trade.Costs(bakery, loaf);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
        Assert.Same(usual, trade.Costs(bakery, loaf));

        Assert.NotNull(trade.Contents.Do(new Deal(new Goes(bakery.Bin, Party.Nobody, Portion.Everything)), out _));
        string dear = trade.Costs(bakery, loaf);
        Assert.Contains("flour is short", dear);
        Assert.Equal($"one costs {TradeGoods.Buying(TradeGoods.Bread.Id, 1, trade.Likes(trade.KeeperOf(bakery)!.Value), 2)}", dear);
        Assert.NotNull(trade.Contents.Do(new Deal(new Goes(Party.Nobody, bakery.Bin, TradeGoods.Flour.Id, 6)), out _));
        Assert.Equal(usual, trade.Costs(bakery, loaf));
    });

    private static string After(int days, Action<TownPlay, int> passes, bool near = true)
    {
        string found = "";
        TownPlay.Play(OldVillage.Lay(default), game =>
        {
            if (!near) game.Life.BeNear(false, deferred: false);
            game.Life.PassTo(0);
            for (int day = 0; day < days; day++) passes(game, day);
            Whole(game, $"after {days} days");
            found = Goods(game);
        });
        return found;
    }

    /// <summary>What lies where, and what came and went.</summary>
    private static string Goods(TownPlay game) => game.Life.Trade.Save() is var all ? string.Join('\n', [.. all.Tally.Before, .. all.Tally.Days, .. all.Things.Changed.OrderBy(one => one.Id, StringComparer.Ordinal).Select(one => $"{one.Id} {string.Join(' ', one.Parts.Select(part => What(part.Value)))}"), .. all.Bread!.Hungry]) : "";

    // Without when it was filled, which is when somebody first looked.
    private static string What(string holds) => holds[(holds.IndexOf(' ') + 1)..];

    private static void Whole(TownPlay game, string when)
    {
        IReadOnlyDictionary<ItemDefinitionId, ulong> now = game.Life.Trade.Count();
        foreach (Counted one in game.Life.Trade.Tally.All)
            Assert.True(now.GetValueOrDefault(one.Item) + one.Went == one.Came, $"{when}: {now.GetValueOrDefault(one.Item)} {one.Item.Value}, and {one.Came} came and {one.Went} went.");
    }
}
