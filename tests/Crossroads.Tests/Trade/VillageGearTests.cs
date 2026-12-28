using System.Globalization;
using System.Numerics;
using Crossroads.Containers;
using Crossroads.Scenes;
using Crossroads.Tests.Towns;
using Crossroads.Towns;
using Crossroads.Trade;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Trading;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace Crossroads.Tests.Trade;

/// <summary>A coat with pockets, a sword that breaks, torches that burn down and a lantern with oil, bought, worn, set down, saved and slept with, and all of it counted.</summary>
public sealed class VillageGearTests(ITestOutputHelper output)
{
    private static readonly CountryPlaces Land = new("island 1", [new(-60, 0, -40), new(-60, 0, -30)], new(-52, 0, 50), new Box(new(50, .24f, -55), new(.5f, .48f, .8f), default),
        static at => MathF.Abs(at.X) < 66 && MathF.Abs(at.Z) < 66 ? at with { Y = 0 } : null);

    /// <summary>All of it is for sale in the shops, and what the page says is what is paid. A coat from the shop makes room for more.</summary>
    [Fact]
    public void One_buys_a_coat_and_carries_more_in_it() => Play(game =>
    {
        game.Life.PassTo(10);
        game.Step(60);
        Shop shop = game.Life.Trade.Shops.First(one => game.Life.Trade.KeeperOf(one) is not null && one.House.Kind == "shop");
        game.Player = shop.Stands.Centre - Vector3.UnitY * (shop.Stands.Size.Y / 2) + Facing.Forward(shop.House.Yaw) * (shop.Stands.Size.Z / 2 + .5f);
        game.Step(.1);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "search"));
        Assert.True(game.Life.Trade.Contents.TryGet(shop.Counter, out HoldsThings? counter));
        foreach (ItemDefinition one in (ItemDefinition[])[TradeGoods.Coat, TradeGoods.Sword, Goods.Lantern, TradeGoods.Oil, Goods.Torch]) Assert.Contains(counter.Lots, lot => lot.Item == one.Id);
        Give(game, TradeGoods.Silver, 6);
        Lot coat = counter.Lots.First(lot => lot.Item == TradeGoods.Coat.Id);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, shop.Counter, "buy", new Portion(coat)));
        Whole(game, "bought");

        ulong Limit() => Pack(game).Container.Limit(Goods.Weight)!.Value;
        Assert.Equal(TradeGoods.Carries, Limit());
        Assert.Null(Use(game, "wear", TradeGoods.Coat));
        Assert.Equal(TradeGoods.Carries + TradeGoods.InPockets, Limit());
        output.WriteLine(game.Life.Trade.HowFull);
        Assert.Contains("24 (16 and 8 in your coat)", game.Life.Trade.HowFull);
        Assert.Contains(", worn", game.Life.Trade.Line(Mine(game, TradeGoods.Coat)));
        Give(game, Goods.Torch, 8);
        // With the pockets full it can't come off.
        Assert.Equal("You couldn't carry what is in its pockets.", Use(game, "take-off", TradeGoods.Coat));
        Reload(game);
        Assert.Equal(TradeGoods.Carries + TradeGoods.InPockets, Limit());
        Assert.True(game.Life.Trade.Gear.Wearing.IsWorn(Mine(game, TradeGoods.Coat)));
        Whole(game, "worn and loaded");
    });

    /// <summary>Everybody in the village wears a coat, in the same way, and still does after loading.</summary>
    [Fact]
    public void The_people_wear_theirs() => Play(game =>
    {
        void Worn() => Assert.All(game.Life.People, who => Assert.Contains(game.Life.Trade.Gear.Wearing.Of(Pack(game, who)), one => one.Lot.Item == TradeGoods.Coat.Id));
        Worn();
        Reload(game);
        Worn();
        Whole(game, "loaded");
    });

    /// <summary>A sword that breaks comes off once, and is the same sword after loading. A shop pays less for it.</summary>
    [Fact]
    public void A_sword_breaks_once_and_is_still_the_same_one() => Play(game =>
    {
        Give(game, TradeGoods.Sword);
        Assert.Null(Use(game, "wear", TradeGoods.Sword));
        VillageGear gear = game.Life.Trade.Gear;
        gear.Struck(5, "You strike.");
        Assert.Contains(", notched", game.Life.Trade.Line(Mine(game, TradeGoods.Sword)));
        (decimal good, _) = gear.Good(Mine(game, TradeGoods.Sword));
        Assert.InRange(good, .5m, .9m);
        Reload(game);
        gear = game.Life.Trade.Gear;
        Assert.NotNull(gear.Sword);
        Assert.Equal(good, gear.Good(Mine(game, TradeGoods.Sword)).Good);
        for (int i = 0; i < 9; i++) gear.Struck(VillageGear.AtWood, "You strike a tree.");
        Assert.Null(gear.Sword);
        Assert.Single(game.Life.Happened.Last, one => one.Why?.Contains("breaks") == true);
        Reload(game);
        gear = game.Life.Trade.Gear;
        Assert.Contains(", broken", game.Life.Trade.Line(Mine(game, TradeGoods.Sword)));
        Assert.Equal((.2m, "it is broken"), gear.Good(Mine(game, TradeGoods.Sword)));
        Assert.NotNull(Use(game, "wear", TradeGoods.Sword));
        Whole(game, "broken");
    });

    /// <summary>One torch out of the pile burns for three hours and is gone, whether one watches it, sleeps, or saves in the middle.</summary>
    [Theory]
    [InlineData("watched")]
    [InlineData("slept")]
    [InlineData("saved")]
    public void A_torch_burns_down(string how) => Play(game =>
    {
        Give(game, Goods.Torch, 3);
        Assert.Null(Use(game, "light", Goods.Torch));
        Assert.Equal((2ul, 1ul), (Has(game, Goods.Torch), Has(game, TradeGoods.UsedTorch)));
        Whole(game, "lit");
        double lit = game.Life.Clock.Now;
        if (how == "saved")
        {
            game.Life.PassTo((game.Life.Hour + 1) % 24);
            Reload(game);
            Assert.Equal(lit + 3, game.Life.Trade.Gear.Lights.NextAt!.Value, 6);
        }
        if (how == "watched") while (game.Life.Trade.Gear.Lights.NextAt is not null) { Assert.InRange(game.Life.Clock.Now, lit, lit + 3.1); game.Step(5); }
        else game.Life.PassTo((lit + 4) % 24);
        game.Step(.1);
        Assert.Equal((2ul, 0ul), (Has(game, Goods.Torch), Has(game, TradeGoods.UsedTorch)));
        Assert.Contains(game.Life.Happened.Last, one => one.Why == "Your torch has burnt down.");
        Whole(game, how);
    });

    /// <summary>A lantern goes dark when its oil is gone and is still there. Oil has it shine again, and put away it keeps what it has.</summary>
    [Fact]
    public void A_lantern_takes_oil() => Play(game =>
    {
        Give(game, Goods.Lantern);
        Give(game, TradeGoods.Oil, 4);
        Assert.Equal("You have no lantern with room for it.", Use(game, "pour", TradeGoods.Oil, 1));
        Assert.Null(Use(game, "light", Goods.Lantern));
        game.Life.PassTo((game.Life.Hour + 5) % 24);
        game.Step(.1);
        Assert.Null(Use(game, "pour", TradeGoods.Oil, 1));
        Assert.Equal(3ul, Has(game, TradeGoods.Oil));
        Assert.Null(Use(game, "take-off", Goods.Lantern));
        Lights lights = game.Life.Trade.Gear.Lights;
        Assert.Null(lights.NextAt);
        double left = lights.Left(Mine(game, Goods.Lantern));
        Assert.InRange(left, 10.5, 11.1);
        game.Life.PassTo((game.Life.Hour + 20) % 24);
        Assert.Equal(left, lights.Left(Mine(game, Goods.Lantern)));
        Assert.Null(Use(game, "light", Goods.Lantern));
        game.Life.PassTo((game.Life.Hour + 12) % 24);
        game.Step(.1);
        Assert.Contains(game.Life.Happened.Last, one => one.Why == "Your lantern goes dark. There is no oil left in it.");
        Assert.Equal(1ul, Has(game, Goods.Lantern));
        Whole(game, "dark");
        Reload(game);
        Assert.Null(Use(game, "pour", TradeGoods.Oil, 2));
        Assert.True(game.Life.Trade.Gear.HasLight);
        Whole(game, "filled up");
    });

    /// <summary>Whoever is told that the lantern is full can pour as soon as enough of its oil has burnt, though nothing else has changed since.</summary>
    [Fact]
    public void Oil_goes_in_as_soon_as_there_is_room_for_it() => Play(game =>
    {
        game.Life.PassTo(.5);
        Give(game, Goods.Lantern);
        Give(game, TradeGoods.Oil, 4);
        Assert.Null(Use(game, "light", Goods.Lantern));
        var then = game.Life.Trade.Contents.Revision;
        Assert.Equal("You have no lantern with room for it.", Use(game, "pour", TradeGoods.Oil, 1));
        game.Life.PassTo(4.6);
        Assert.Equal(then, game.Life.Trade.Contents.Revision);
        Assert.Null(Use(game, "pour", TradeGoods.Oil, 1));
        Assert.Equal(3ul, Has(game, TradeGoods.Oil));
    });

    /// <summary>A machine that writes a comma in its numbers saves the same as any other.</summary>
    [Fact]
    public void How_a_light_burns_is_saved_the_same_in_every_language()
    {
        CultureInfo was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            Play(game =>
            {
                Assert.Equal("1,5", $"{1.5}");
                Give(game, Goods.Lantern);
                Assert.Null(Use(game, "light", Goods.Lantern));
                game.Step(1);
                Assert.True(game.Life.Trade.Gear.Darken(.3));
                LightState before = game.Life.Trade.Gear.Lights.Read(Mine(game, Goods.Lantern).Unique!.Value)!.Value;
                Assert.NotEqual(Math.Floor(before.Left), before.Left);
                Assert.NotEqual(Math.Floor(before.DarkUntil), before.DarkUntil);
                Reload(game);
                Assert.Equal(before, game.Life.Trade.Gear.Lights.Read(Mine(game, Goods.Lantern).Unique!.Value));
            });
        }
        finally { CultureInfo.CurrentCulture = was; }
    }

    /// <summary>
    /// Night falls, and somebody on their way home sees the player fire twelve metres in front of them. By the light of a lantern they can tell who it was, in the
    /// hand or on the ground, and in the dark they can't.
    /// </summary>
    [Theory]
    [InlineData("has none", false)]
    [InlineData("holds it", true)]
    [InlineData("holds it dark", false)]
    [InlineData("has set it down", true)]
    [InlineData("has set it down and gone on", false)]
    public void By_a_light_the_people_can_tell_who_fired(string lantern, bool known) => Play(game =>
    {
        const float off = 12;
        TownLife life = game.Life;
        life.PassTo(21.49);
        ActorId? sees = null;
        for (int i = 0; i < 2000 && sees is null; i++)
        {
            game.Step();
            if (TownDay.At(life.Clock.Now).Part != DayPart.Night) continue;
            foreach (ActorId who in life.People) if (!life.IsAtPlace(who) && IsClear(game.Of(who))) sees = who;
        }
        Assert.NotNull(sees);
        Standing one = game.Of(sees.Value);
        game.Player = one.Feet + Facing.Forward(one.Yaw) * off;
        game.Step(.05);
        Give(game, Goods.Lantern);
        if (lantern != "has none") Assert.Null(Use(game, "light", Goods.Lantern));
        if (lantern == "holds it dark") Assert.True(life.Trade.Gear.Darken(.5));
        if (lantern.StartsWith("has set it down", StringComparison.Ordinal)) Assert.Null(Use(game, "set-down", Goods.Lantern));
        if (lantern.EndsWith("gone on", StringComparison.Ordinal))
        {
            // It stands where it stood, and the light of it reaches nine metres.
            string thing = Assert.Single(life.Things.Lying, VillageGear.IsStanding);
            life.Things.Move(thing, life.Things.WhereIs(thing)!.Value with { Feet = game.Player + Facing.Forward(one.Yaw) * 15 });
        }
        Crossroads.Towns.Shot shot = life.Answers.Shoot(life.Player, null);
        game.Step(1);
        Learned? learned = life.Answers.Knows.GoesBy(life.NameOf(sees.Value), shot.Matter, TownAnswers.Seconds(life.Clock.Now)).Goes;
        output.WriteLine($"{life.NameOf(sees.Value)}: {learned?.How} {learned?.Account.What}, by {learned?.Account.By}");
        Assert.Equal(known ? life.NameOf(life.Player) : null, learned?.Account.By);

        bool IsClear(Standing at) => !game.Ground.Barriers.Stops(Reaching.Hand, at.Middle, at.Middle + Facing.Forward(at.Yaw) * (off + 1));
    });

    /// <summary>A lit lantern is set down and burns on there, also through a save, and one takes it along again. In a shop it goes out.</summary>
    [Fact]
    public void A_light_is_set_down_and_burns_on() => Play(game =>
    {
        Give(game, Goods.Lantern);
        Assert.Null(Use(game, "light", Goods.Lantern));
        double until = game.Life.Trade.Gear.Lights.NextAt!.Value;
        Assert.Null(Use(game, "set-down", Goods.Lantern));
        Assert.Equal(0ul, Has(game, Goods.Lantern));
        Whole(game, "set down");
        List<Vector3> flames = [];
        game.Life.Trade.Gear.Flames(flames);
        Assert.InRange(Assert.Single(flames).Y, .3f, .5f);
        for (int i = 0; i < 2; i++)
        {
            Reload(game);
            game.Step(.2);
            Assert.Equal(until, game.Life.Trade.Gear.Lights.NextAt!.Value, 6);
            Whole(game, "loaded");
        }
        string thing = Assert.Single(game.Life.Things.Lying, VillageGear.IsStanding);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, thing, "take"));
        game.Step(.1);
        Assert.Equal(1ul, Has(game, Goods.Lantern));
        Assert.DoesNotContain(game.Life.Things.Lying, VillageGear.IsStanding);
        // It is in the pack now, and not in the hand, and nothing burns in a pack.
        Assert.Null(game.Life.Trade.Gear.Lights.NextAt);
        Whole(game, "taken along");
    });

    /// <summary>Whoever stands before a wall sets a light down at their own feet, and not in it.</summary>
    [Fact]
    public void A_light_is_not_set_down_in_a_wall() => Play(game =>
    {
        // They look north over the counter from its south side, whichever way the shop stands.
        Shop shop = game.Life.Trade.Shops[0];
        (float sin, float cos) = MathF.SinCos(shop.House.Yaw);
        game.Player = shop.Stands.Centre with { Y = 0 } + Vector3.UnitZ * (MathF.Min(shop.Stands.Size.Z / MathF.Abs(cos), shop.Stands.Size.X / MathF.Abs(sin)) / 2 + .4f);
        game.Step(.1);
        Give(game, Goods.Lantern);
        Assert.Null(Use(game, "set-down", Goods.Lantern));
        string thing = Assert.Single(game.Life.Things.Lying, VillageGear.IsStanding);
        Vector3 stands = game.Life.Things.WhereIs(thing)!.Value.Feet;
        Assert.True(Vector3.Distance(stands, game.Player) < .1f, $"It stands at {stands}, and you at {game.Player}.");
    });

    /// <summary>A torch that is set down is gone when it has burnt down, and leaves nothing behind that one could look into.</summary>
    [Fact]
    public void A_torch_burns_down_where_it_stands() => Play(game =>
    {
        Give(game, Goods.Torch, 1);
        Assert.Null(Use(game, "light", Goods.Torch));
        Assert.Null(Use(game, "set-down", TradeGoods.UsedTorch));
        game.Life.PassTo((game.Life.Hour + 5) % 24);
        game.Step(.2);
        Assert.DoesNotContain(game.Life.Things.Lying, VillageGear.IsStanding);
        Assert.Null(game.Life.Trade.Gear.Lights.NextAt);
        Whole(game, "burnt down");
    });

    /// <summary>One goes to another island while it burns. Whoever comes back later finds nothing there, and an hour later it still burns.</summary>
    [Fact]
    public void A_torch_burns_down_while_one_is_on_another_island() => Play(game =>
    {
        Give(game, Goods.Torch, 2);
        Assert.Null(Use(game, "light", Goods.Torch));
        Assert.Null(Use(game, "set-down", TradeGoods.UsedTorch));
        double until = game.Life.Trade.Gear.Lights.NextAt!.Value;
        foreach (int hours in (int[])[1, 4])
        {
            game.Life.Trade.Country.Stand(null);
            game.Step(.1);
            Whole(game, "elsewhere");
            game.Life.PassTo((game.Life.Hour + hours) % 24);
            game.Life.Trade.Country.Stand(Land);
            game.Step(.3);
            Assert.Equal(hours == 1 ? until : null, game.Life.Trade.Gear.Lights.NextAt);
            Assert.Equal(hours == 1, game.Life.Things.Lying.Any(VillageGear.IsStanding));
            Whole(game, $"back after {hours}");
        }
    });

    /// <summary>Something darkens a light for a while without taking its oil, and water puts it out.</summary>
    [Fact]
    public void Lights_go_dark_and_go_out() => Play(game =>
    {
        Give(game, Goods.Lantern);
        Assert.Null(Use(game, "light", Goods.Lantern));
        VillageGear gear = game.Life.Trade.Gear;
        Assert.True(gear.Darken(.5));
        Assert.False(gear.HasLight);
        Assert.Contains("lit but dark", game.Life.Trade.Line(Mine(game, Goods.Lantern)));
        game.Life.PassTo((game.Life.Hour + 1) % 24);
        Assert.True(gear.HasLight);
        Assert.InRange(gear.Lights.Left(Mine(game, Goods.Lantern)), 11.4, 11.6);
        gear.Swims = true;
        Assert.False(gear.HasLight);
        Assert.Equal("Nothing burns in the water.", Use(game, "light", Goods.Lantern));
        gear.Swims = false;
        Assert.Null(Use(game, "light", Goods.Lantern));
    });

    /// <summary>What is asked of the lights and the coat at every step and every frame makes no new memory.</summary>
    [Fact]
    public void A_light_that_burns_makes_no_new_memory() => Play(game =>
    {
        Give(game, Goods.Lantern);
        Give(game, TradeGoods.Coat);
        Assert.Null(Use(game, "light", Goods.Lantern));
        Assert.Null(Use(game, "wear", TradeGoods.Coat));
        game.Life.PassTo(21);
        VillageGear gear = game.Life.Trade.Gear;
        Container pack = Pack(game).Container;
        INoticingRules rules = game.Life.Answers;
        List<Vector3> flames = new(4);
        Assert.True(gear.IsSeenByLight);
        long least = long.MaxValue;
        for (int i = 0; i < 50; i++)
        {
            flames.Clear();
            long before = GC.GetAllocatedBytesForCurrentThread();
            gear.Swims = false;
            _ = gear.IsSeenByLight;
            gear.Flames(flames);
            _ = gear.Lights.NextAt;
            _ = rules.Lights;
            _ = pack.Limit(Goods.Weight);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Single(flames);
        Assert.Equal(0, least);
    });

    /// <summary>Neither does drawing more of them than there are lights for, where the nearest are picked out in every frame.</summary>
    [Fact]
    public void Picking_out_the_nearest_flames_makes_no_new_memory()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Flames flames = new(engine);
            Vector3[] burn = [.. Enumerable.Range(0, 7).Select(i => new Vector3(7 - i, 0, 0))];
            List<Vector3> at = new(burn.Length);
            long least = long.MaxValue;
            for (int i = 0; i < 50; i++)
            {
                at.Clear();
                at.AddRange(burn);
                long before = GC.GetAllocatedBytesForCurrentThread();
                flames.Show(at, Vector3.Zero);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.Equal([1, 2, 3, 4], at.Take(4).Select(one => (int)one.X));
            Assert.Equal(0, least);
        });
    }

    private static void Play(Action<TownPlay> play) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.Trade.Country.Stand(Land);
        game.Step(.1);
        play(game);
    });

    private static void Reload(TownPlay game)
    {
        game.Reload();
        game.Life.Trade.Country.Stand(Land);
        game.Step(.1);
    }

    private static void Give(TownPlay game, ItemDefinition item, ulong many = 1) => Assert.NotNull(game.Life.Trade.Contents.Do(new Deal(item.Kind == ItemKind.Unique ? new Goes(game.Life.Player, ((IWearRules)game.Life.Trade.Gear).Make(item.Id))
        : new Goes(Party.Nobody, game.Life.Player, item.Id, many) { Given = game.Life.Trade.Goods.Fresh(item.Id) }), out _));

    private static string? Use(TownPlay game, string verb, ItemDefinition item, ulong? many = null)
    {
        Lot lot = Mine(game, item);
        TownLife life = game.Life;
        return life.Uses.Begin(life.Player, life.NameOf(life.Player), verb, many is ulong some ? new Portion(lot, some) : new Portion(lot, verb == "light" ? 1 : lot.Count))?.Why;
    }

    private static HoldsThings Pack(TownPlay game, ActorId? who = null) => game.Life.Roster.TryGet(who ?? game.Life.Player, out Actor? actor) ? Contents.PackOf(actor)! : throw new InvalidOperationException("They aren't here.");
    private static Lot Mine(TownPlay game, ItemDefinition item) => Pack(game).Lots.First(lot => lot.Item == item.Id);
    private static ulong Has(TownPlay game, ItemDefinition item) => Pack(game).Lots.Where(lot => lot.Item == item.Id).Aggregate(0ul, (sum, lot) => sum + lot.Count);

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
