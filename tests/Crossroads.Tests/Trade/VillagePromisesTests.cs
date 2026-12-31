using System.Numerics;
using Crossroads.Containers;
using Crossroads.Tests.Towns;
using Crossroads.Towns;
using Crossroads.Trade;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Trading;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace Crossroads.Tests.Trade;

/// <summary>A sword that a smith mends by the next noon, money in a strongbox at an inn, and an empty house that one buys, in both villages, with everything there is counted after each.</summary>
public sealed class VillagePromisesTests(ITestOutputHelper output)
{
    private const double Tomorrow = 24 + VillagePromises.Noon;

    /// <summary>The same in each village and however the night goes by. It is mended when the time has come, lies there as the player's, and is still the same sword.</summary>
    [Theory]
    [InlineData("old", "slept")]
    [InlineData("old", "watched")]
    [InlineData("old", "far")]
    [InlineData("old", "saved")]
    [InlineData("walled", "slept")]
    [InlineData("walled", "far")]
    [InlineData("walled", "saved")]
    public void A_sword_is_ready_the_next_noon(string village, string night) => Play(village, game =>
    {
        Shop smithy = AtTheSmith(game);
        string bench = smithy.Bench;
        Lot sword = Notched(game, 5);
        ulong coins = Coins(game), till = TradeGoods.Money.In(Lots(game, smithy.Till));
        Use use = Offered(game, bench, "mend", new(sword));
        output.WriteLine(use.Words);
        Assert.Null(use.WhyNot);
        Assert.Null(Begin(game, bench, "mend", new(sword)));
        output.WriteLine(game.Life.Happened.Last[^1].Why);
        Assert.Equal((coins - 6, till + 6), (Coins(game), TradeGoods.Money.In(Lots(game, smithy.Till))));
        Assert.DoesNotContain(Pack(game).Lots, lot => lot.Item == TradeGoods.Sword.Id);
        // It isn't good again because it was handed over, and it isn't the smith's.
        Lot lies = Assert.Single(Lots(game, bench));
        Assert.Equal((5ul, Owner.Of(game.Life.Player)), (Used(game, lies), game.Life.Trade.Whose.Of(lies)));
        Assert.Equal(Tomorrow, game.Life.Trade.Promised.Promises.NextAt);
        Whole(game, "left there");

        if (night == "saved")
        {
            game.Life.PassTo(23);
            game.Reload();
        }
        if (night == "far") game.Life.BeNear(false, deferred: false);
        To(game, Tomorrow - .01);
        Assert.Equal(5ul, Used(game, Assert.Single(Lots(game, bench))));
        if (night == "watched") while (game.Life.Clock.Now < Tomorrow + .01) game.Step(1);
        else To(game, Tomorrow + .5);
        if (night == "far") game.Life.BeNear(true, deferred: false);
        game.Step(.1);
        Assert.Equal(0ul, Used(game, Assert.Single(Lots(game, bench))));
        Assert.Equal((null, Tomorrow), (game.Life.Trade.Promised.Promises.NextAt, Assert.Single(game.Life.Trade.Promised.Promises.Open).KeptAt));

        // It waits, and is still mended after loading, where it was left.
        game.Life.PassTo(3);
        game.Reload();
        game.Step(.1);
        smithy = Assert.Single(game.Life.Trade.Promised.Smithies);
        StandBefore(game, smithy.Stands, smithy.House);
        Assert.Null(Begin(game, bench, "take", new(Assert.Single(Lots(game, bench)))));
        output.WriteLine(game.Life.Happened.Last[^1].Why);
        Assert.Contains("good as new", game.Life.Happened.Last[^1].Why);
        Assert.Equal(0ul, Used(game, Mine(game, TradeGoods.Sword)));
        Assert.Empty(game.Life.Trade.Promised.Promises.Open);
        Whole(game, "fetched");
    });

    /// <summary>The town doesn't even stand while one is on another island. What was promised there is kept all the same.</summary>
    [Fact]
    public void It_is_mended_while_the_town_is_not_there() => Play("old", game =>
    {
        Shop smithy = AtTheSmith(game);
        string bench = smithy.Bench;
        Assert.Null(Begin(game, bench, "mend", new(Notched(game, 5))));
        LaidTown town = game.Life.Laid!;
        game.Life.Stand();
        Assert.False(game.Life.Trade.IsHere(bench));
        game.Life.Trade.Promised.Promises.SettleAt(Tomorrow);
        game.Life.MoveInto(town);
        game.Life.BeNear(true, deferred: false);
        game.Step(.1);
        Assert.Equal(0ul, Used(game, Assert.Single(Lots(game, bench))));
        Whole(game, "back again");
    });

    [Fact]
    public void Whoever_fetches_it_too_early_has_it_as_it_was() => Play("old", game =>
    {
        string bench = AtTheSmith(game).Bench;
        Assert.Null(Begin(game, bench, "mend", new(Notched(game, 5))));
        ulong coins = Coins(game);
        Assert.Null(Begin(game, bench, "take", new(Assert.Single(Lots(game, bench)))));
        Assert.Contains("isn't mended", game.Life.Happened.Last[^1].Why);
        Assert.Equal((5ul, coins), (Used(game, Mine(game, TradeGoods.Sword)), Coins(game)));
        Assert.Empty(game.Life.Trade.Promised.Promises.Open);
        To(game, Tomorrow + .5);
        Assert.Equal(5ul, Used(game, Mine(game, TradeGoods.Sword)));
        Whole(game, "fetched early");
    });

    /// <summary>Whatever the reason, nothing has gone over and the sword is as it was.</summary>
    [Fact]
    public void A_refusal_mends_nothing_and_takes_nothing() => Play("old", game =>
    {
        Shop smithy = AtTheSmith(game);
        string bench = smithy.Bench;
        Give(game, TradeGoods.Sword);
        Assert.Equal("It is as good as new.", Begin(game, bench, "mend", new(Mine(game, TradeGoods.Sword))));
        Lot sword = Notched(game, 12, isNew: false);
        // Broken, it costs more.
        Assert.Contains("1 silver", Offered(game, bench, "mend", new(sword)).Words);
        ulong had = Coins(game);
        TakeCoins(game, had - 9);
        Assert.Equal("You have only 9 copper.", Begin(game, bench, "mend", new(sword)));
        Give(game, TradeGoods.Copper, 40);
        game.Life.PassTo(2);
        game.Step(1);
        Assert.Equal("The smith isn't at work.", Begin(game, bench, "mend", new(sword)));
        Assert.Equal((12ul, 49ul), (Used(game, Mine(game, TradeGoods.Sword)), Coins(game)));
        Assert.Empty(game.Life.Trade.Promised.Promises.Open);

        game.Life.PassTo(10);
        game.Step(60);
        Assert.Null(Begin(game, bench, "mend", new(sword)));
        Assert.Contains("One thing at a time", Begin(game, bench, "mend", new(Notched(game, 3))));
        Whole(game, "refused");
    });

    /// <summary>What lies there can be stolen. It isn't mended then, and is still the player's.</summary>
    [Fact]
    public void What_was_stolen_from_the_bench_is_not_mended() => Play("old", game =>
    {
        string bench = AtTheSmith(game).Bench;
        Assert.Equal("Nothing lies at a smithy here.", game.Life.Trade.Promised.Steal());
        Assert.Null(Begin(game, bench, "mend", new(Notched(game, 5))));
        VillagePromises promised = game.Life.Trade.Promised;
        Assert.DoesNotContain("no longer lies there", promised.Says(Assert.Single(promised.Promises.Open)));
        Assert.Null(promised.Steal());
        Assert.Contains("no longer lies there", promised.Says(Assert.Single(promised.Promises.Open)));
        ActorId thief = game.Life.People.Single(who => Pack(game, who).Lots.Any(lot => lot.Item == TradeGoods.Sword.Id));
        Assert.Equal(Owner.Of(game.Life.Player), game.Life.Trade.Whose.Of(Pack(game, thief).Lots.First(lot => lot.Item == TradeGoods.Sword.Id)));
        To(game, Tomorrow + .5);
        Assert.Contains(game.Life.Happened.Last, one => one.Why?.Contains("no longer lies there") == true);
        Assert.Equal(5ul, Used(game, Pack(game, thief).Lots.First(lot => lot.Item == TradeGoods.Sword.Id)));
        Assert.Empty(game.Life.Trade.Promised.Promises.Open);
        Whole(game, "stolen");
    });

    /// <summary>What lay there mended is stolen. Nothing is owed any more then, in a save neither, and the bench is free for the next.</summary>
    [Fact]
    public void Nothing_is_owed_once_what_was_mended_is_stolen() => Play("old", game =>
    {
        string bench = AtTheSmith(game).Bench;
        VillagePromises promised = game.Life.Trade.Promised;
        Assert.Null(Begin(game, bench, "mend", new(Notched(game, 5))));
        To(game, Tomorrow + .5);
        Assert.Contains("lies mended", promised.Says(Assert.Single(promised.Promises.Open)));
        Assert.Null(promised.Steal());
        Assert.Empty(Lots(game, bench));
        Assert.Empty(promised.Promises.Open);
        Assert.Empty(promised.Save().Promises.Open);
        ActorId thief = game.Life.People.Single(who => Pack(game, who).Lots.Any(lot => lot.Item == TradeGoods.Sword.Id));
        Assert.Equal(0ul, Used(game, Pack(game, thief).Lots.First(lot => lot.Item == TradeGoods.Sword.Id)));
        Whole(game, "stolen when mended");
    });

    /// <summary>In a smithy that has burnt down nothing is mended until it stands again. What was left there is still there then.</summary>
    [Fact]
    public void A_smithy_that_burnt_down_is_late() => Play("old", game =>
    {
        Shop smithy = AtTheSmith(game);
        string bench = smithy.Bench;
        Assert.Null(Begin(game, bench, "mend", new(Notched(game, 5))));
        game.Life.Burn(smithy.House.Number, true);
        To(game, Tomorrow + .5);
        Assert.Contains(game.Life.Happened.Last, one => one.Why?.Contains("burnt down") == true);
        Assert.Equal(Tomorrow + 24, game.Life.Trade.Promised.Promises.NextAt);
        game.Life.Burn(smithy.House.Number, false);
        game.Step(.1);
        Assert.Equal(5ul, Used(game, Assert.Single(Lots(game, bench))));
        To(game, Tomorrow + 24.5);
        Assert.Equal(0ul, Used(game, Assert.Single(Lots(game, bench))));
        Whole(game, "mended late");
    });

    [Theory]
    [InlineData("old")]
    [InlineData("walled")]
    public void An_inn_keeps_your_money(string village) => Play(village, game =>
    {
        Shop inn = AtTheInn(game);
        string box = inn.Account;
        ulong had = Coins(game);
        Assert.Null(Begin(game, box, "search"));
        // It is for coins, and nobody pays in what they don't have.
        Assert.NotNull(Begin(game, box, "put", new(Mine(game, TradeGoods.Cup))));
        Assert.NotNull(Begin(game, box, "put", new(Mine(game, TradeGoods.Copper), 1000)));
        Assert.Equal((had, 0), (Coins(game), Lots(game, box).Count));
        Assert.Null(Begin(game, box, "put", new(Mine(game, TradeGoods.Copper), 4)));
        Assert.Equal((had - 4, 4ul), (Coins(game), TradeGoods.Money.In(Lots(game, box))));

        // Once it is full it takes nothing more, and nothing is gone for that.
        Give(game, TradeGoods.Copper, 99);
        ulong all = Coins(game);
        Assert.Null(Begin(game, box, "put", new(Mine(game, TradeGoods.Copper), 97)));
        Assert.Equal((all - 96, 100ul), (Coins(game), TradeGoods.Money.In(Lots(game, box))));
        Assert.Equal("There is no room for it.", Begin(game, box, "put", new(Mine(game, TradeGoods.Silver), 1)));
        Assert.Equal((all - 96, 100ul), (Coins(game), TradeGoods.Money.In(Lots(game, box))));

        // At night nobody opens it, and after loading it is all there.
        game.Life.PassTo(2);
        game.Step(1);
        Assert.Contains("Nobody is here to open it", Begin(game, box, "search"));
        Assert.Contains("Nobody is here to open it", Begin(game, box, "take", new(Lots(game, box)[0])));
        game.Reload();
        AtTheInn(game);
        Assert.All(Lots(game, box), mine => Assert.Equal(Owner.Of(game.Life.Player), game.Life.Trade.Whose.Of(mine)));
        while (Lots(game, box) is [var next, ..]) Assert.Null(Begin(game, box, "take", new(next, next.Count)));
        Assert.Equal(all + 4, Coins(game));
        Whole(game, "paid out");
    });

    /// <summary>One buys an empty house as one buys bread. The door that was locked opens then, what lies in it is the buyer's, and what they leave there stays.</summary>
    [Theory]
    [InlineData("old")]
    [InlineData("walled")]
    public void An_empty_house_is_yours_once_you_have_paid(string village) => Play(village, game =>
    {
        TownLife life = game.Life;
        Home home = Assert.Single(life.Trade.Promised.Homes);
        output.WriteLine($"{home.House.Name}, a {home.House.Kind}, sold at {home.Inn.House.Name}");
        Vector3 before = home.DoorAt with { Y = home.House.Foot.Y } + Facing.Forward(home.House.Yaw) * .8f, inside = home.House.At(new(0, HouseKind.Floor, 1));
        game.Player = before;
        game.Step(.1);
        Assert.Contains("It is locked", Begin(game, home.Door, "open"));
        Assert.True(game.Ground.Barriers.Stops(Reaching.Body, before + Vector3.UnitY, inside + Vector3.UnitY));
        Assert.False(life.Trade.Contents.TryGet(home.Trunk, out HoldsThings? trunk) && life.Trade.Whose.IsTheirs(life.Player, life.Trade.Whose.Of(home.Trunk)));

        string bar = AtTheInn(game).Bar;
        Assert.Contains("You have only", Begin(game, bar, "buy-house"));
        Give(game, TradeGoods.Silver, 2);
        ulong had = Coins(game), till = TradeGoods.Money.In(Lots(game, home.Inn.Till));
        // Nobody sells it at night.
        game.Life.PassTo(2);
        game.Step(1);
        Assert.Contains("isn't at the bar", Begin(game, bar, "buy-house"));
        Assert.Equal(had, Coins(game));
        AtTheInn(game);
        Assert.Null(Begin(game, bar, "buy-house"));
        output.WriteLine(life.Happened.Last[^1].Why);
        Assert.Equal((had - VillagePromises.House, till + VillagePromises.House), (Coins(game), TradeGoods.Money.In(Lots(game, home.Inn.Till))));
        game.Step(.1);
        Assert.False(life.Trade.IsHere(bar));
        Whole(game, "bought");

        game.Reload();
        life = game.Life;
        home = Assert.Single(life.Trade.Promised.Homes);
        game.Player = before;
        game.Step(.1);
        Assert.False(life.Trade.IsHere(bar));
        Assert.Null(Begin(game, home.Door, "open"));
        game.Step(1.5);
        Assert.False(game.Ground.Barriers.Stops(Reaching.Body, before + Vector3.UnitY, inside + Vector3.UnitY));
        // What was in it has been sold with it, and nobody minds.
        game.Player = home.TrunkBox.Centre with { Y = home.House.Foot.Y + HouseKind.Floor } - Facing.Forward(home.House.Yaw) * .9f;
        game.Step(.1);
        Assert.Null(Begin(game, home.Trunk, "search"));
        Assert.Contains(Lots(game, home.Trunk), lot => lot.Item == Goods.Torch.Id);
        Assert.False(Offered(game, home.Trunk, "take", Portion.Everything).Minded);
        Assert.Null(Begin(game, home.Trunk, "put", new(Mine(game, TradeGoods.Cup))));
        life.PassTo(9);
        life.PassTo(8);
        game.Reload();
        game.Step(.1);
        Assert.Contains(Lots(game, home.Trunk), lot => lot.Item == TradeGoods.Cup.Id);
        Whole(game, "lived in");
    });

    /// <summary>A burnt house can't be bought, and nothing is paid for it.</summary>
    [Fact]
    public void A_house_that_has_burnt_down_is_not_for_sale() => Play("old", game =>
    {
        Home home = Assert.Single(game.Life.Trade.Promised.Homes);
        string bar = AtTheInn(game).Bar;
        Give(game, TradeGoods.Silver, 2);
        ulong had = Coins(game);
        game.Life.Burn(home.House.Number, true);
        game.Step(.1);
        Assert.Equal("It has burnt down.", Begin(game, bar, "buy-house"));
        Assert.Equal((had, false, false), (Coins(game), game.Life.Trade.Promised.IsYours(home.Key), game.Life.Trade.IsHere(home.Door)));
    });

    /// <summary>Another village of the same name is another one: what was promised in the last is over, and no house in it is anybody's.</summary>
    [Fact]
    public void A_town_that_is_no_more_owes_nothing() => Play("old", game =>
    {
        string bench = AtTheSmith(game).Bench;
        Assert.Null(Begin(game, bench, "mend", new(Notched(game, 5))));
        AtTheInn(game);
        Give(game, TradeGoods.Silver, 3);
        Assert.Null(Begin(game, game.Life.Trade.Promised.Inns[0].Bar, "buy-house"));
        game.Life.MoveInto(OldVillage.Lay(new(3, 0, 0)));
        game.Life.BeNear(true, deferred: false);
        game.Step(.1);
        Assert.Empty(game.Life.Trade.Promised.Promises.Open);
        Assert.False(game.Life.Trade.Promised.IsYours(Assert.Single(game.Life.Trade.Promised.Homes).Key));
        Assert.Empty(Lots(game, bench));
        Whole(game, "another village");
    });

    /// <summary>While something is promised, a step costs no more memory than without.</summary>
    [Fact]
    public void Waiting_for_a_promise_makes_no_new_memory() => Play("old", game =>
    {
        Assert.Null(Begin(game, AtTheSmith(game).Bench, "mend", new(Notched(game, 5))));
        for (int i = 0; i < 100; i++) game.Life.Trade.Promised.Step();
        Memory.None(() =>
        {
            long was = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                game.Life.Trade.Promised.Step();
                _ = game.Life.Trade.Promised.Promises.NextAt;
            }
            return GC.GetAllocatedBytesForCurrentThread() - was;
        });
    });

    /// <summary>Whatever number a walled village has, a house is for sale in it only if nobody lives there, and then there is an inn that sells it.</summary>
    [Fact]
    public void Nobody_is_sold_out_of_their_home()
    {
        int sold = 0, all = 0;
        for (int number = 1; number <= 40; number++)
        {
            if (WalledVillage.Lay(WalledVillageTests.Slope(), number, out _) is not LaidTown town) continue;
            all++;
            if (TownDay.Empty(town.Buildings, TownLife.Names.Count) is not int empty) continue;
            sold++;
            TownDay day = new(() => null);
            ActorId[] people = [.. Enumerable.Range(1, TownLife.Names.Count).Select(i => new ActorId((ulong)i))];
            day.MoveIn(people, town.Buildings);
            Assert.All(people, who => Assert.NotEqual(empty, day.HomeOf(who)));
            Assert.All(people, who => Assert.NotEqual(empty, day.PostOf(who)));
        }
        output.WriteLine($"{sold} of {all} walled villages have an empty house.");
        Assert.True(sold > 0);
    }

    // What the tests do over and over.

    private static void Play(string village, Action<TownPlay> play) => TownPlay.Play(village == "old" ? OldVillage.Lay(default) : WalledVillage.Lay(WalledVillageTests.Slope(), 1, out _)!, play);

    private static Shop AtTheSmith(TownPlay game) => At(game, game.Life.Trade.Promised.Smithies);
    private static Shop AtTheInn(TownPlay game) => At(game, game.Life.Trade.Promised.Inns);

    /// <summary>Stands there at ten, when somebody is at work.</summary>
    private static Shop At(TownPlay game, IReadOnlyList<Shop> all)
    {
        game.Player = new(-55, 0, -55);
        game.Life.PassTo(10);
        game.Step(60);
        Shop shop = all.First(one => game.Life.Trade.KeeperOf(one) is not null);
        StandBefore(game, shop.Stands, shop.House);
        return shop;
    }

    /// <summary>Passes the time until then, a few hours at once, as somebody does who sleeps.</summary>
    private static void To(TownPlay game, double at)
    {
        while (at - game.Life.Clock.Now is > 1e-6 and var left) game.Life.PassTo((game.Life.Clock.Now + Math.Min(left, 9)) % 24);
    }

    private static void StandBefore(TownPlay game, Crossroads.Scenes.Box box, LaidHouse house)
    {
        game.Player = box.Centre - Vector3.UnitY * (box.Size.Y / 2) + Facing.Forward(house.Yaw) * (box.Size.Z / 2 + .5f);
        game.Step(.1);
    }

    private static Lot Notched(TownPlay game, ulong used, bool isNew = true)
    {
        if (isNew) Give(game, TradeGoods.Sword);
        Lot sword = Mine(game, TradeGoods.Sword);
        game.Life.Trade.Gear.Wear.Set(sword.Unique!.Value, used);
        return sword;
    }

    private static string? Begin(TownPlay game, string thing, string verb, Portion? what = null) => game.Life.Uses.Begin(game.Life.Player, thing, verb, what)?.Why;

    private static Use Offered(TownPlay game, string thing, string verb, Portion what)
    {
        Assert.True(game.Life.Uses.TryGet(thing, out Usable at));
        List<Use> uses = [];
        game.Life.Uses.Of(game.Life.Player, at, uses, what);
        return uses.First(use => use.Verb.Name == verb);
    }

    private static void Give(TownPlay game, ItemDefinition item, ulong many = 1) => Assert.NotNull(game.Life.Trade.Contents.Do(new Deal(item.Kind == ItemKind.Unique ? new Goes(game.Life.Player, ((IWearRules)game.Life.Trade.Gear).Make(item.Id))
        : new Goes(Party.Nobody, game.Life.Player, item.Id, many)), out _));

    private static void TakeCoins(TownPlay game, ulong worth)
    {
        Lot silver = Mine(game, TradeGoods.Silver);
        Assert.NotNull(game.Life.Trade.Contents.Do(new Deal(new Goes(game.Life.Player, Party.Nobody, TradeGoods.Silver.Id, silver.Count)), out _));
        if (Coins(game) is var left && left != 9) Give(game, TradeGoods.Copper, 9 - left);
        Assert.True(worth > 0);
    }

    private static ulong Used(TownPlay game, Lot lot) => game.Life.Trade.Gear.Wear.Used(lot.Unique!.Value);
    private static ulong Coins(TownPlay game) => TradeGoods.Money.In(Pack(game).Lots);
    private static IReadOnlyList<Lot> Lots(TownPlay game, string thing) => game.Life.Trade.Contents.TryGet(thing, out HoldsThings? its) ? its.Lots : throw new InvalidOperationException($"There is no {thing}.");
    private static HoldsThings Pack(TownPlay game, ActorId? who = null) => game.Life.Roster.TryGet(who ?? game.Life.Player, out Actor? actor) ? Contents.PackOf(actor)! : throw new InvalidOperationException("They aren't here.");
    private static Lot Mine(TownPlay game, ItemDefinition item) => Pack(game).Lots.First(lot => lot.Item == item.Id);

    /// <summary>What there is now of everything is what came less what went.</summary>
    private static void Whole(TownPlay game, string when)
    {
        IReadOnlyDictionary<ItemDefinitionId, ulong> now = game.Life.Trade.Count();
        foreach (Counted one in game.Life.Trade.Tally.All)
            Assert.True(now.GetValueOrDefault(one.Item) + one.Went == one.Came, $"{when}: {now.GetValueOrDefault(one.Item)} {one.Item.Value}, and {one.Came} came and {one.Went} went.");
    }
}
