using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Tests.Towns;
using Crossroads.Towns;
using Crossroads.Trade;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Trading;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace Crossroads.Tests.Trade;

/// <summary>Berries that grow back, deer that one shoots, a chest and raw meat, on flat ground beside the old village and with everything counted.</summary>
public sealed class CountrysideTests(ITestOutputHelper output)
{
    /// <summary>The ground of a test is so far across, and the village takes the middle of it.</summary>
    private static readonly CountryPlaces Land = new("island 1", [new(-60, 0, -40), new(-60, 0, -30)], new(-52, 0, 50), new Box(new(50, .24f, -55), new(.5f, .48f, .8f), default),
        static at => MathF.Abs(at.X) < 66 && MathF.Abs(at.Z) < 66 ? at with { Y = 0 } : null);
    private static readonly string Bush = Countryside.BushOf(Land, 1), Chest = Countryside.ChestOf(Land);

    [Fact]
    public void What_is_picked_grows_back() => Play(game =>
    {
        Countryside country = game.Life.Trade.Country;
        Assert.Equal(Countryside.Berries.Many, country.Growing.On(Bush));
        Pick(game);
        Assert.Equal(0ul, country.Growing.On(Bush));
        Assert.Equal(Countryside.Berries.Many, Carried(game, TradeGoods.Berries));
        Assert.Contains(game.Life.Happened.Last, one => one.Why == "You pick 6 berries.");
        Assert.Equal("There is nothing on it now. It grows back.", game.Life.Uses.Begin(game.Life.Player, Bush, "pick")?.Why);
        // Of another bush nothing is known, because nothing has become of it.
        Assert.Single(country.Save().Picked);
        Days(game, 7);
        Assert.Equal(Countryside.Berries.Many, country.Growing.On(Bush));
        Assert.Empty(country.Save().Picked);
        Whole(game, "a week later");
    });

    /// <summary>One takes the meat of a deer that lies there. With nothing left on it, it is gone, and some days later there are as many as before.</summary>
    [Fact]
    public void A_deer_lies_there_with_its_meat() => Play(game =>
    {
        Countryside country = game.Life.Trade.Country;
        Assert.Equal(Countryside.Herd, country.Alive.Count());
        Assert.DoesNotContain(TradeGoods.Meat.Id, game.Life.Trade.Tally.All.Select(one => one.Item));
        ActorId deer = Shoot(game, out string name);
        Assert.Equal(Countryside.Herd - 1, country.Alive.Count());
        Assert.Equal([deer], country.Dead);
        // As much as this one yields each time, and no other than what it was sure to.
        (ItemDefinitionId Item, ulong Many)[] yields = [.. Countryside.Yields.Of(name)];
        Assert.Equal(yields, game.Life.Trade.Tally.All.Where(one => yields.Any(its => its.Item == one.Item)).Select(one => (one.Item, one.Came)).OrderBy(one => Array.FindIndex(yields, its => its.Item == one.Item)));
        game.Player = game.Of(deer).Feet + new Vector3(1.2f, 0, 0);
        game.Step(.1);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, name, "search"));
        // It has nobody left who could mind.
        Lot[] lots = [.. Pack(game, deer).Lots];
        Assert.All(lots, lot => Assert.DoesNotContain("'s", game.Life.Trade.Line(lot)));
        foreach (Lot lot in lots) Assert.Null(game.Life.Uses.Begin(game.Life.Player, name, "take", new Portion(lot, lot.Count)));
        Assert.DoesNotContain(game.Life.Happened.Last, one => one.Why?.Contains("belongs") == true);
        foreach ((ItemDefinitionId item, ulong many) in yields) Assert.Equal(many, Carried(game, TradeGoods.Of(item)));
        Step(game, 1);
        Assert.Empty(country.Dead);
        Whole(game, "with the meat in the pack");
        Days(game, 6);
        Assert.Equal(Countryside.Herd, country.Alive.Count());
        Assert.Equal(Countryside.Herd, country.Alive.Distinct().Count());
        Whole(game, "with another deer");
    });

    /// <summary>A body that nobody takes anything from is gone after three days, and so is what was on it.</summary>
    [Fact]
    public void What_nobody_takes_goes_with_the_body() => Play(game =>
    {
        ActorId deer = Shoot(game, out string name);
        Days(game, 2);
        Assert.Equal([deer], game.Life.Trade.Country.Dead);
        Days(game, 2);
        Assert.Empty(game.Life.Trade.Country.Dead);
        Assert.Equal(0ul, game.Life.Trade.Count().GetValueOrDefault(TradeGoods.Meat.Id));
        Assert.DoesNotContain(name, game.Written() + string.Join(' ', game.Life.Trade.Save().Packs.Select(one => one.Who)));
        Whole(game, "without the body");
    });

    /// <summary>Whether it is saved right after the shot or not, there is one deer less, it lies there once, and it has what it had.</summary>
    [Fact]
    public void Loading_right_after_a_shot_neither_doubles_a_deer_nor_loses_it() => Play(game =>
    {
        ActorId deer = Shoot(game, out string name);
        string[] had = [.. Pack(game, deer).Lots.Select(lot => $"{lot.Item.Value} {lot.Count}")];
        Vector3 lies = game.Of(deer).Feet;
        for (int i = 0; i < 3; i++)
        {
            Reload(game);
            Countryside country = game.Life.Trade.Country;
            Assert.Equal(Countryside.Herd - 1, country.Alive.Count());
            ActorId again = Assert.Single(country.Dead);
            Assert.Equal(name, game.Life.NameOf(again));
            Assert.Equal(lies, game.Of(again).Feet);
            Assert.Equal(had, Pack(game, again).Lots.Select(lot => $"{lot.Item.Value} {lot.Count}"));
            Assert.DoesNotContain(again, country.Alive);
            Whole(game, $"loaded {i + 1} times");
        }
    });

    /// <summary>On the way to another island the twelve live nowhere, and a save from then still knows which deer was shot, and nothing of the people from the farms.</summary>
    [Fact]
    public void A_save_from_between_two_islands_still_knows_of_the_deer() => Play(game =>
    {
        ActorId deer = Shoot(game, out string name);
        game.Life.Ledger.KnowHerd("folk of nowhere", 3);
        TownSave between = game.Life.Save(stay: false);
        Assert.Null(between.Life);
        Assert.Equal(["deer.island 1"], between.Wild!.Herds.Select(herd => herd.Key));
        Assert.Equal([deer], between.Wild.Entries.Where(one => one.Fate == Fate.Dead).Select(one => one.Id));
        game.Reload(between);
        game.Life.Trade.Country.Stand(Land);
        game.Step(.1);
        Assert.Equal(name, game.Life.NameOf(Assert.Single(game.Life.Trade.Country.Dead)));
        Assert.Equal(Countryside.Herd - 1, game.Life.Trade.Country.Alive.Count());
        Assert.NotEmpty(Pack(game, deer).Lots);
        Whole(game, "after the way");
    });

    /// <summary>Slept through, in small steps, with nobody near, with another land in between, or loaded in the middle: the same berries, deer and goods.</summary>
    [Fact]
    public void It_comes_out_the_same_however_the_time_passes()
    {
        string slept = After(static (game, _) => Sleep(game));
        output.WriteLine(slept);
        Assert.Equal(slept, After(static (game, _) =>
        {
            foreach (double hour in new[] { 3, 7.5, 9, 14, 18.1, 22 }) game.Life.PassTo(hour);
            game.Life.PassTo(0);
        }));
        Assert.Equal(slept, After(static (game, day) =>
        {
            if (day == 0) game.Life.BeNear(false, deferred: false);
            Sleep(game);
        }));
        Assert.Equal(slept, After(static (game, day) =>
        {
            if (day == 1) game.Life.Trade.Country.Stand(null);
            Sleep(game);
            if (day == 7) game.Life.Trade.Country.Stand(Land);
        }));
        Assert.Equal(slept, After(static (game, _) =>
        {
            game.Life.PassTo(12);
            Reload(game);
            game.Life.PassTo(0);
        }));

        static void Sleep(TownPlay game)
        {
            game.Life.PassTo(12);
            game.Life.PassTo(0);
        }

        // Two deer are shot and one bush is picked, and then nine days pass.
        string After(Action<TownPlay, int> passes)
        {
            string found = "";
            Play(game =>
            {
                game.Life.PassTo(0);
                Shoot(game, out _);
                Pick(game);
                Step(game, 10);
                Shoot(game, out _);
                for (int day = 0; day < 9; day++)
                {
                    passes(game, day);
                    if (day is 2 or 5) Whole(game, $"on day {day}");
                    Countryside country = game.Life.Trade.Country;
                    if (day is 0 or 8) found += $"{country.Alive.Count()} alive, {country.Dead.Count()} dead, {country.Growing.On(Bush)} berries, next at {country.Growing.NextAt(Bush)}\n";
                }
                Whole(game, "at the end");
                found += string.Join('\n', game.Life.Trade.Tally.All) + '\n' + string.Join(' ', game.Life.Ledger.Read().Herds);
            });
            return found;
        }
    }

    /// <summary>They run from whoever comes near, all at once, and graze where they did when that is over. On tiptoe one comes nearer.</summary>
    [Fact]
    public void They_run_from_whoever_comes_near() => Play(game =>
    {
        Countryside country = game.Life.Trade.Country;
        Vector3[] grazed = Where();
        game.Player = Land.Pasture + new Vector3(16 + 6, 0, 0);
        Step(game, 2, quiet: true);
        Assert.Equal(grazed, Where());
        Step(game, 3);
        output.WriteLine($"{Where().Min(at => Vector3.Distance(at, game.Player)):0.0} m away");
        Assert.All(grazed.Zip(Where()), pair => Assert.True(Vector3.Distance(pair.Second, game.Player) > Vector3.Distance(pair.First, game.Player)));
        Assert.All(Where(), at => Assert.NotNull(Land.Stands(at)));
        // Saved while they run, they run on from there.
        Vector3[] ran = Where();
        Reload(game);
        Assert.Equal(ran, Where());
        game.Player = new(64, 0, -64);
        // The player is so far off that nobody sees them go back.
        Step(game, 15);
        Assert.Equal(grazed, Where());
        game.Player = Land.Pasture + new Vector3(16, 0, 0);
        Step(game, 3);
        Assert.NotEqual(grazed, Where());
        game.Player = Land.Pasture + new Vector3(60, 0, 0);
        Step(game, 90);
        Assert.All(grazed.Zip(Where()), pair => Assert.True(Vector3.Distance(pair.First, pair.Second) < 1, $"{pair.Second} and not {pair.First}"));

        Vector3[] Where() => [.. game.Life.Trade.Country.Alive.Select(who => game.Of(who).Feet)];
    });

    /// <summary>A shot in the country is none in the village: nobody there leaves what they are at, or hears of it.</summary>
    [Fact]
    public void The_village_goes_on_as_before() => Play(game =>
    {
        game.Life.PassTo(10);
        game.Step(20);
        string[] before = Doing();
        Shoot(game, out string name);
        Assert.Equal(before, Doing());
        Assert.Empty(game.Life.Answers.Shots);
        Assert.Empty(game.Life.Answers.Tells());
        Assert.DoesNotContain(game.Life.Happened.Last, one => one.Who == name);

        string[] Doing() => [.. game.Life.People.Select(who => $"{game.Life.NameOf(who)} {game.Life.Answer(who)}")];
    });

    [Fact]
    public void Nothing_is_hit_that_is_too_far_off_or_behind_something() => Play(game =>
    {
        Countryside country = game.Life.Trade.Country;
        ActorId one = country.Alive.First();
        Vector3 at = game.Of(one).Feet;
        country.Shoot(at + new Vector3(Countryside.Range + 3, 1.6f, 0), -Vector3.UnitX, game.Life.NameOf(one), game.Ground.Barriers);
        Assert.Empty(country.Dead);
        // From below the ground nothing is seen of them.
        country.Shoot(at + new Vector3(8, -1, 0), -Vector3.UnitX, game.Life.NameOf(one), game.Ground.Barriers);
        Assert.Empty(country.Dead);
        Assert.Equal(2, game.Life.Happened.Last.Count(known => known.Why == "You shoot, and hit nothing."));
    });

    /// <summary>Saved right after a shot, the others run on from whoever shot, as they do when nobody saves.</summary>
    [Fact]
    public void They_run_on_after_loading()
    {
        Vector3[] played = After(false), loaded = After(true);
        output.WriteLine($"{string.Join(' ', played)}\n{string.Join(' ', loaded)}");
        Assert.Equal(Countryside.Herd - 1, loaded.Length);
        Assert.All(played.Zip(loaded), pair => Assert.True(Vector3.Distance(pair.First, pair.Second) < .5f, $"{pair.Second} and not {pair.First}"));

        static Vector3[] After(bool loads)
        {
            Vector3[] found = [];
            Play(game =>
            {
                game.Player = Land.Pasture + new Vector3(33, 0, 0);
                Step(game, .1);
                ActorId one = game.Life.Trade.Country.Alive.First();
                game.Life.Trade.Country.Shoot(game.Player + new Vector3(0, 1.6f, 0), -Vector3.UnitX, game.Life.NameOf(one), game.Ground.Barriers);
                Assert.Single(game.Life.Trade.Country.Dead);
                Vector3[] stood = Where();
                if (loads) Reload(game);
                Step(game, 1.5);
                found = Where();
                Assert.All(stood.Zip(found), pair => Assert.True(Vector3.Distance(pair.First, pair.Second) > 3, $"One stands still at {pair.First}."));

                Vector3[] Where() => [.. game.Life.Trade.Country.Alive.Select(who => game.Of(who).Feet)];
            });
            return found;
        }
    }

    /// <summary>What is in the chest goes by its name, whoever looks into it first and when.</summary>
    [Fact]
    public void Somebody_has_left_something_in_the_chest()
    {
        string first = Opened(0);
        Assert.Equal(first, Opened(5));
        output.WriteLine(first);

        string Opened(int after)
        {
            string found = "";
            Play(game =>
            {
                if (after > 0) Days(game, after);
                game.Player = Land.Chest.Centre with { Y = 0 } + new Vector3(0, 0, 1.4f);
                game.Step(.1);
                Assert.Null(game.Life.Uses.Begin(game.Life.Player, Chest, "search"));
                Assert.True(game.Life.Trade.Contents.TryGet(Chest, out HoldsThings? its));
                found = string.Join(", ", its.Lots.Select(lot => game.Life.Trade.Line(lot)));
                Whole(game, "with the chest open");
                if (its.Lots.Count == 0) return;
                Lot some = its.Lots[0];
                Assert.Null(game.Life.Uses.Begin(game.Life.Player, Chest, "take", new Portion(some, some.Count)));
                string left = string.Join(", ", its.Lots.Select(lot => game.Life.Trade.Line(lot)));
                Reload(game);
                game.Step(.1);
                Assert.True(game.Life.Trade.Contents.TryGet(Chest, out its));
                Assert.Equal(left, string.Join(", ", its.Lots.Select(lot => game.Life.Trade.Line(lot))));
                Whole(game, "with something out of the chest");
            });
            return found;
        }
    }

    /// <summary>Raw meat is good for a day longer. The butcher's counter doesn't take it after that, and it can be eaten all the same.</summary>
    [Fact]
    public void Raw_meat_goes_off() => Play(game =>
    {
        VillageTrade trade = game.Life.Trade;
        game.Life.PassTo(10);
        Give(2);
        Lot meat = Meat();
        Assert.Equal("meat 2", trade.Line(meat));
        Assert.Contains("good for 1 more day", trade.About(meat));
        game.Life.PassTo(12);
        game.Life.PassTo(10);
        Assert.Contains("good until tonight", trade.About(Meat()));
        // Fresh and old lie on one line as long as both are good.
        Give(1);
        Assert.Equal("meat 3", trade.Line(Meat()));
        Reload(game);
        trade = game.Life.Trade;
        game.Life.PassTo(12);
        game.Life.PassTo(10);
        game.Step(.1);
        Assert.Equal(["meat 1", "meat 2, gone off"], Pack(game, game.Life.Player).Lines.Where(lot => lot.Item == TradeGoods.Meat.Id).Select(lot => trade.Line(lot)).Order());
        Lot off = Pack(game, game.Life.Player).Lots.First(lot => trade.Goods.IsOff(lot));
        Shop shop = trade.Shops.First(one => !DailyBread.IsBakery(one));
        game.Player = shop.Stands.Centre - Vector3.UnitY * (shop.Stands.Size.Y / 2) + Facing.Forward(shop.House.Yaw) * (shop.Stands.Size.Z / 2 + .5f);
        game.Step(.1);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "search"));
        Assert.Equal("It has gone off, and nobody deals in that.", game.Life.Uses.Begin(game.Life.Player, shop.Counter, "sell", new Portion(off, 1))?.Why);
        Whole(game, "with old meat");

        void Give(ulong many) => Assert.NotNull(trade.Contents.Do(new Deal(new Goes(Party.Nobody, game.Life.Player, TradeGoods.Meat.Id, many) { Given = trade.Goods.Fresh(TradeGoods.Meat.Id) }), out _));
        Lot Meat() => Pack(game, game.Life.Player).Lines.Single(lot => lot.Item == TradeGoods.Meat.Id);
    });

    /// <summary>Meat that goes off while it is on offer is no longer offered, and what one buys then is paid in coins alone. Of a pile that is only partly off, what is good stays on offer.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Meat_that_goes_off_is_no_longer_offered(bool withFresh) => Play(game =>
    {
        VillageTrade trade = game.Life.Trade;
        Shop shop = trade.Shops.First(one => !DailyBread.IsBakery(one));
        game.Life.PassTo(10);
        Give();
        game.Life.PassTo(9);
        if (withFresh) Give();
        game.Life.PassTo(10);
        Stand();
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "offer", new Portion(Pack(game, game.Life.Player).Lines.Single(lot => lot.Item == TradeGoods.Meat.Id), 1))?.Why);
        Assert.Single(trade.OffersAt(shop));
        game.Life.PassTo(9);
        game.Life.PassTo(10);
        Stand();
        Portion[] left = [.. trade.OffersAt(shop)];
        Assert.Equal(withFresh ? 1 : 0, left.Length);
        Assert.All(left, one => Assert.False(trade.Goods.IsOff(one.Of!.Value)));
        Assert.True(trade.Contents.TryGet(shop.Counter, out HoldsThings? counter));
        ulong coins = TradeGoods.Money.In(Pack(game, game.Life.Player).Lots);
        Lot apple = counter.Lots.First(lot => lot.Item.Value == "apple");
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "buy", new Portion(apple, 3))?.Why);
        Assert.Single(Pack(game, game.Life.Player).Lots, lot => trade.Goods.IsOff(lot));
        Assert.Equal(withFresh ? 1ul : 0, trade.Has(shop.Counter, TradeGoods.Meat));
        if (!withFresh) Assert.True(TradeGoods.Money.In(Pack(game, game.Life.Player).Lots) < coins);
        Whole(game, "after buying");

        void Give() => Assert.NotNull(trade.Contents.Do(new Deal(new Goes(Party.Nobody, game.Life.Player, TradeGoods.Meat.Id, 1) { Given = trade.Goods.Fresh(TradeGoods.Meat.Id) }), out _));
        void Stand()
        {
            game.Player = shop.Stands.Centre - Vector3.UnitY * (shop.Stands.Size.Y / 2) + Facing.Forward(shop.House.Yaw) * (shop.Stands.Size.Z / 2 + .5f);
            game.Step(20);
            Assert.NotNull(trade.KeeperOf(shop));
            Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "search")?.Why);
        }
    });

    [Fact]
    public void To_graze_makes_no_new_memory() => Memory.None(() =>
    {
        long used = 0;
        Play(game =>
        {
            Countryside country = game.Life.Trade.Country;
            Step(game, 5);
            game.Player = Land.Pasture + new Vector3(30, 0, 0);
            Step(game, 5);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) country.Step(TownPlay.Seconds, game.Player, false);
            used = GC.GetAllocatedBytesForCurrentThread() - before;
        });
        return used;
    });

    private static void Play(Action<TownPlay> play) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.Trade.Country.Stand(Land);
        game.Step(.1);
        play(game);
    });

    private static void Step(TownPlay game, double seconds, bool quiet = false)
    {
        for (double t = 0; t < seconds - 1e-6; t += TownPlay.Seconds)
        {
            game.Step();
            game.Life.Trade.Country.Step(TownPlay.Seconds, game.Player, quiet);
        }
    }

    private static void Days(TownPlay game, int many)
    {
        for (int day = 0; day < many; day++)
        {
            double hour = game.Life.Hour;
            game.Life.PassTo((hour + 12) % 24);
            game.Life.PassTo(hour);
        }
        Step(game, .1);
    }

    private static void Reload(TownPlay game)
    {
        game.Reload();
        game.Life.Trade.Country.Stand(Land);
        game.Step(.05);
    }

    private static void Pick(TownPlay game)
    {
        game.Player = Land.Bushes[0] + new Vector3(1.3f, 0, 0);
        game.Step(.1);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, Bush, "pick"));
    }

    private static ActorId Shoot(TownPlay game, out string name)
    {
        ActorId one = game.Life.Trade.Country.Alive.First();
        name = game.Life.NameOf(one);
        Vector3 at = game.Of(one).Feet;
        game.Life.Trade.Country.Shoot(at + new Vector3(8, 1.6f, 0), -Vector3.UnitX, name, game.Ground.Barriers);
        Assert.Equal(Fate.Dead, game.Life.Ledger.FateOf(one));
        game.Step(.05);
        return one;
    }

    private static HoldsThings Pack(TownPlay game, ActorId who) => game.Life.Roster.TryGet(who, out var actor) && Contents.PackOf(actor) is HoldsThings pack ? pack : throw new InvalidOperationException("They have no pack.");
    private static ulong Carried(TownPlay game, ItemDefinition item) => game.Life.Trade.Goods.Has(Pack(game, game.Life.Player).Container, item);

    private static void Whole(TownPlay game, string when)
    {
        IReadOnlyDictionary<ItemDefinitionId, ulong> now = game.Life.Trade.Count();
        foreach (Counted one in game.Life.Trade.Tally.All)
            Assert.True(now.GetValueOrDefault(one.Item) + one.Went == one.Came, $"{when}: {now.GetValueOrDefault(one.Item)} {one.Item.Value}, and {one.Came} came and {one.Went} went.");
    }
}
