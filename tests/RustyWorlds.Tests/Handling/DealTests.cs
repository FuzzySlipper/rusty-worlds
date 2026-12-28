using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Handling;

/// <summary>What docs/goods.md says of a deal: it can't half happen, wherever those are who take part in it.</summary>
public sealed class DealTests
{
    private readonly Folk folk = new();
    private readonly Cottage game;
    private readonly Larder larder;
    private readonly ActorId you, mara;
    private readonly Larder.Pack yours, maras;

    public DealTests()
    {
        game = new(owners: folk);
        larder = game.Larder;
        you = game.Player;
        mara = game.Put("keeper", new(4, 0, 0), "Mara");
        (yours, maras) = (larder.PackFor(you), larder.PackFor(mara));
    }

    private static readonly Vector3 There = new(0, 0, -1);
    private HoldsThings In(string thing) => game.Contents.TryGet(thing, out HoldsThings? its) ? its : throw new InvalidOperationException(thing);

    /// <summary>A store with this in it, in a place that isn't loaded.</summary>
    private void Away(string thing, ulong? most = null, params (ItemDefinition Item, ulong Count)[] with)
    {
        if (most is ulong some) larder.Most[thing] = some;
        game.Add(thing, There, new HoldsThings(game.Contents) { Look = Larder.Look });
        foreach ((ItemDefinition item, ulong count) in with) larder.Put(In(thing).Container, item, count);
        game.Things.Leave(thing);
    }

    /// <summary>Everything there is anywhere, with whose it is and who made it.</summary>
    private static string All(Cottage game)
    {
        List<string> all = [];
        foreach (ThingState thing in game.Changed) all.Add($"{thing.Id} {string.Join(' ', thing.Parts.OrderBy(part => part.Key, StringComparer.Ordinal))}");
        foreach (ActorId who in game.Village.Roster.Here.Order())
            if (Contents.PackOf(game.Of(who)) is HoldsThings pack) all.Add($"{game.Names[who]} {game.Larder.Write(pack.Container)}");
        return string.Join('\n', all.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Goods_and_money_change_hands_together()
    {
        larder.Put(maras, Larder.Apple, 5);
        larder.Put(yours, Larder.Coin, 3);
        Goes apples = new(mara, you, Larder.Apple.Id, 3), coins = new(you, mara, Larder.Coin.Id, 3) { WhenShort = "You haven't enough coins." };
        Deal deal = new(apples, coins);

        Assert.Null(game.Contents.WhyNot(deal));
        Assert.Equal(("coin 3", "apple 5"), (larder.In(yours), larder.In(maras)));
        Handover done = game.Contents.Do(deal, out Refused? why)!;
        Assert.Null(why);
        Assert.Equal((3UL, 3UL), (done.Count(apples), done.Count(coins)));
        Assert.Equal(("apple 3", "apple 2, coin 3"), (larder.In(yours), larder.In(maras)));

        // The same press twice buys nothing twice.
        Assert.Null(game.Contents.Do(deal, out why));
        Assert.Equal((ContainerStop.SourceShort, apples, new Holder(null, mara)), (why!.Value.Stop, why.Value.Part, why.Value.At));
        larder.Put(maras, Larder.Apple, 5);
        Assert.Null(game.Contents.Do(deal, out why));
        Assert.Equal("You haven't enough coins.", why!.Value.Said);
        Assert.Equal(("apple 3", "apple 7, coin 3"), (larder.In(yours), larder.In(maras)));
    }

    /// <summary>Each carries as much as they can, with an amount and a thing like no other in both, and what each gives makes room for what they get.</summary>
    [Fact]
    public void Two_full_packs_can_swap()
    {
        larder.Put(yours, Larder.Apple, 10, "Ada");
        larder.Put(yours, Larder.Apple, 6);
        larder.Put(yours, Larder.Hammer, 1);
        larder.Put(maras, Larder.Torch, 5);
        larder.Put(maras, Larder.Torch, 5);
        larder.Put(maras, Larder.Torch, 5);
        larder.Put(maras, Larder.Torch, 1);
        larder.Put(maras, Larder.Hammer, 1);
        EntityId mine = larder.Lot(yours, "hammer").Unique!.Value, hers = larder.Lot(maras, "hammer").Unique!.Value;
        string you1 = larder.In(yours), mara1 = larder.In(maras);

        Deal deal = new(new Goes(you, mara, Portion.Everything), new Goes(mara, you, Portion.Everything));
        Assert.Null(game.Contents.WhyNot(deal));
        Handover done = game.Contents.Do(deal, out _)!;
        Assert.Equal((17UL, 17UL), (done.Count(deal.Parts[0]), done.Count(deal.Parts[1])));
        Assert.Equal((mara1, you1), (larder.In(yours), larder.In(maras)));
        // They are still the same hammers.
        Assert.Equal((hers, mine), (larder.Lot(yours, "hammer").Unique!.Value, larder.Lot(maras, "hammer").Unique!.Value));
    }

    [Fact]
    public void Whoever_carries_too_much_can_always_get_lighter()
    {
        larder.Put(yours, Larder.Apple, 10);
        larder.Put(yours, Larder.Hammer, 1);
        larder.Put(maras, Larder.Torch, 5);
        yours.Carries = 3;
        // Fourteen, of which ten go and five come: still too much, and less than before.
        Deal lighter = new(new Goes(you, mara, Larder.Apple.Id, 10), new Goes(mara, you, Larder.Torch.Id, 5));
        Assert.NotNull(game.Contents.Do(lighter, out _));
        Assert.Equal("torch 5, hammer", larder.In(yours));
        // Any more than they had, and be it by one, is refused.
        Deal heavier = new(new Goes(you, mara, Larder.Torch.Id, 4), new Goes(mara, you, Larder.Apple.Id, 5));
        Assert.Null(game.Contents.Do(heavier, out Refused? why));
        Assert.Equal((ContainerStop.Limit, new Holder(null, you)), (why!.Value.Stop, why.Value.At));
        Assert.Equal("torch 5, hammer", larder.In(yours));
        // The same for a thing that becomes heavier where it is.
        EntityId hammer = larder.Lot(yours, "hammer").Unique!.Value;
        Assert.Null(game.Contents.Do(Weighing(5), out why));
        Assert.Equal((ContainerStop.Limit, new Holder(null, you)), (why!.Value.Stop, why.Value.At));
        Assert.NotNull(game.Contents.Do(Weighing(3), out why));

        Deal Weighing(ulong much) => new(new Goes(mara, Party.Nobody, Larder.Apple.Id, 1), new Goes(Party.Nobody, you, Larder.Coin.Id, 1)) { Also = edit => edit.Inventory.SetCapacityCosts(hammer, [new(Larder.Weight, much)]) };
    }

    [Fact]
    public void Several_give_in_order_and_several_get_in_order()
    {
        Away("account", null, (Larder.Coin, 40));
        Away("wagon", 100);
        larder.Put(yours, Larder.Coin, 7);
        larder.Put(maras, Larder.Hammer, 1);
        larder.Put(maras, Larder.Hammer, 1);
        yours.Carries = 5;
        Goes pays = new(Party.Of(new Holder(null, you), new Holder("account", null)), mara, Larder.Coin.Id, 30), gets = new(mara, Party.Of(new Holder(null, you), new Holder("wagon", null)), Larder.Hammer.Id, 2);
        Handover done = game.Contents.Do(new Deal(gets, pays), out Refused? why)!;
        Assert.Null(why);
        Assert.Equal((30UL, 2UL), (done.Count(pays), done.Count(gets)));
        Assert.Equal(("hammer", "coin 30"), (larder.In(yours), larder.In(maras)));
        Assert.Equal(("coin 17", "hammer"), (Holds("account"), Holds("wagon")));
        // All of them together haven't as much.
        Assert.Null(game.Contents.Do(new Deal(new Goes(pays.From, mara, Larder.Coin.Id, 18)), out why));
        Assert.Equal(ContainerStop.SourceShort, why!.Value.Stop);
        Assert.Equal("coin 17", Holds("account"));
    }

    /// <summary>What a thing holds, here or not.</summary>
    private string Holds(string thing)
    {
        string held = "";
        Assert.True(game.Contents.Change(thing, (_, its) => held = larder.In(its)));
        return held;
    }

    [Fact]
    public void A_recipe_takes_from_somebody_and_nobody_gives_what_comes_of_it()
    {
        larder.Put(yours, Larder.Apple, 6);
        larder.Put(yours, Larder.Hammer, 1);
        EntityId hammer = larder.Lot(yours, "hammer").Unique!.Value;
        ItemState book = larder.New(Larder.Book);
        // Two kinds of apple are needed, and both come from one pile.
        Goes uses = new(you, Party.Nobody, Larder.Apple.Id, 4), more = new(you, Party.Nobody, Larder.Apple.Id, 2), breaks = new(you, Party.Nobody, Larder.Hammer.Id, 1);
        Goes torches = new(Party.Nobody, you, Larder.Torch.Id, 8) { Given = "Ada" }, writes = new(you, book) { Mark = new Mark(Owner.Of(mara), Leave.Lent) };
        Deal recipe = new(uses, more, breaks, torches, writes);
        Handover done = game.Contents.Do(recipe, out Refused? why)!;
        Assert.Null(why);
        Assert.Equal("torch 5 by Ada, torch 3 by Ada, book", larder.In(yours));
        Assert.Equal([4UL, 2, 1, 8, 1], recipe.Parts.Select(done.Count));
        Assert.Equal(new Mark(Owner.Of(mara), Leave.Lent), larder.Marks.Of(book.Entity));
        // The game destroys what is used up and is like no other.
        Assert.Equal([hammer], larder.Destroyed);
        Assert.Null(game.Contents.Do(recipe, out why));
        Assert.Equal((ContainerStop.SourceShort, uses), (why!.Value.Stop, why.Value.Part));
    }

    /// <summary>A wagon is unloaded into a barn, neither is here, and the goods have a maker and an owner.</summary>
    [Fact]
    public void Goods_go_between_two_places_that_are_not_loaded()
    {
        larder.Most["barn"] = 12;
        Away("wagon", 100, (Larder.Apple, 9), (Larder.Hammer, 1));
        Away("barn", 12, (Larder.Torch, 2));
        Assert.True(game.Contents.Change("wagon", (edit, its) => larder.Put(edit, its, Larder.Apple, 4, "Ada", new Mark(Owner.Of(mara)))));
        folk.Elsewhere["wagon"] = Owner.Of("carter");
        folk.Elsewhere["barn"] = Owner.Of("town");

        Goes load = new("wagon", "barn", Portion.Everything) { AsFarAsItFits = true };
        Handover done = game.Contents.Do(new Deal(load), out Refused? rest)!;
        // Ten more go in. What is lighter still fits beside what doesn't.
        Assert.Equal((10UL, ContainerStop.Limit, new Holder("barn", null)), (done.Count(load), rest!.Value.Stop, rest.Value.At));
        Assert.Equal("apple 9, apple 1 by Ada, torch 2", Holds("barn"));
        Assert.Equal("apple 3 by Ada, hammer", Holds("wagon"));
        Assert.Equal(1UL, done.Went.Single(one => one.Of == Owner.Of(mara)).Count);
        // Nothing of either stays in the store or among the entities.
        Assert.Equal(2, larder.Store.InventoryOwners.Count);

        // All of it or none: the hammer doesn't fit any more, so nothing goes.
        string before = All(game);
        Assert.Null(game.Contents.Do(new Deal(new Goes("wagon", "barn", Portion.Everything)), out rest));
        Assert.Equal(ContainerStop.Limit, rest!.Value.Stop);
        Assert.Equal(before, All(game));
    }

    /// <summary>What a carter unloads stays whose it was, what is given is theirs, and what is sold to a fence is nobody's else.</summary>
    [Fact]
    public void Whose_it_is_goes_with_it()
    {
        Away("wagon", null, (Larder.Apple, 9));
        Away("barn");
        folk.Elsewhere["wagon"] = Owner.Of("carter");
        folk.Elsewhere["barn"] = Owner.Of("town");
        game.Contents.Do(new Deal(new Goes("wagon", "barn", Larder.Apple.Id, 2) { StaysTheirs = true }), out _);
        Assert.Contains("carter", Kept("barn"));
        game.Contents.Do(new Deal(new Goes("wagon", "barn", Larder.Apple.Id, 3)), out _);
        Assert.Equal("apple 2, apple 3", Holds("barn"));
        // Brought back to whoever's it is, it needs no mark.
        game.Contents.Do(new Deal(new Goes("barn", "wagon", Portion.Everything) { StaysTheirs = true }), out _);
        Assert.Equal("apple 6, apple 3", Holds("wagon"));
        Assert.Equal(1, Kept("wagon").Split("town").Length - 1);
        // What isn't theirs to give is found by whoever gets it, unless that ends it.
        game.Contents.Do(new Deal(new Goes("wagon", you, Portion.Everything)), out _);
        Assert.Equal([Mark.None, new Mark(Owner.Of("town"), Leave.Found)], yours.Its!.Lots.Select(lot => game.Ownership!.MarkOf(lot)).OrderBy(mark => mark.Of.Group));
        Lot found = yours.Its!.Lots.Single(lot => lot.Count == 3);
        game.Contents.Do(new Deal(new Goes(you, mara, new Portion(found)) { Ends = true }), out _);
        Assert.Equal(Mark.None, game.Ownership!.MarkOf(Assert.Single(maras.Its!.Lots)));
    }

    private string Kept(string thing) => game.Changed.Single(state => state.Id == thing).Parts["holds"];

    /// <summary>A meal that nobody finishes, a wagon with less on it than was ordered, and a barn that takes in no more.</summary>
    [Fact]
    public void As_much_goes_as_there_is_and_as_fits_and_the_rest_is_told()
    {
        Away("mill", null, (Larder.Apple, 5));
        Away("town", 8);
        Goes flour = new("mill", "town", Larder.Apple.Id, 14) { AsFarAsItFits = true }, eaten = new("town", Party.Nobody, Larder.Apple.Id, 12) { AsFarAsItFits = true };
        Handover done = game.Contents.Do(new Deal(flour), out Refused? rest)!;
        Assert.Equal((5UL, ContainerStop.SourceShort, new Holder("mill", null)), (done.Count(flour), rest!.Value.Stop, rest.Value.At));
        Handover meal = game.Contents.Do(new Deal(eaten), out rest)!;
        Assert.Equal((5UL, ContainerStop.SourceShort), (meal.Count(eaten), rest!.Value.Stop));
        // Nothing left is nothing done.
        Assert.Null(game.Contents.Do(new Deal(eaten), out rest));
        Assert.Equal(ContainerStop.SourceShort, rest!.Value.Stop);
        Goes grown = new(Party.Nobody, "town", Larder.Apple.Id, 20) { AsFarAsItFits = true };
        done = game.Contents.Do(new Deal(grown), out rest)!;
        Assert.Equal((8UL, ContainerStop.Limit), (done.Count(grown), rest!.Value.Stop));
        Assert.Equal("apple 8", Holds("town"));
    }

    /// <summary>
    /// All the coins of a pile leave, torches arrive under the name that it had, and then the same deal looks for more coins
    /// there. Chance found this, and two torches were taken for coins.
    /// </summary>
    [Fact]
    public void What_arrives_under_the_name_of_what_has_left_is_not_taken_for_it()
    {
        Away("till", null, (Larder.Coin, 4));
        Away("wagon", null, (Larder.Torch, 2));
        Goes paid = new("till", Party.Nobody, Larder.Coin.Id, 4), brought = new("wagon", "till", Larder.Torch.Id, 2), more = new("till", Party.Nobody, Larder.Coin.Id, 3) { AsFarAsItFits = true };
        Handover done = game.Contents.Do(new Deal(paid, brought, more), out Refused? rest)!;
        Assert.Equal([4UL, 2, 0], new[] { paid, brought, more }.Select(done.Count));
        Assert.Equal((ContainerStop.SourceShort, more), (rest!.Value.Stop, rest.Value.Part));
        Assert.Equal(("torch 2", ""), (Holds("till"), Holds("wagon")));
    }

    [Fact]
    public void The_same_part_twice_is_so_much_twice()
    {
        Away("wagon", null, (Larder.Apple, 5));
        Away("barn");
        Goes unit = new("wagon", "barn", Larder.Apple.Id, 1);
        Assert.Equal(2UL, game.Contents.Do(new Deal(unit, unit), out _)!.Count(unit));
        Assert.Equal(("apple 3", "apple 2"), (Holds("wagon"), Holds("barn")));
        Goes many = new("wagon", "barn", Larder.Apple.Id, 2) { AsFarAsItFits = true };
        Assert.Equal(3UL, game.Contents.Do(new Deal(many, many), out _)!.Count(many));
        Assert.Equal(("", "apple 5"), (Holds("wagon"), Holds("barn")));
    }

    /// <summary>Whether something is short or has to stay goes by what is left of it in the deal, and not by what there was before.</summary>
    [Theory]
    // Five coins that may go, and two payments of three.
    [InlineData(false, 3, false, ContainerStop.SourceShort, "You haven't enough.")]
    // Five that have to stay.
    [InlineData(true, 3, false, ContainerStop.Kept, null)]
    [InlineData(true, 3, true, ContainerStop.Kept, null)]
    // There wouldn't be seven, whether they have to stay or not. As far as it goes, it is that they have to stay which keeps them.
    [InlineData(true, 7, false, ContainerStop.SourceShort, "You haven't enough.")]
    [InlineData(true, 7, true, ContainerStop.Kept, null)]
    public void Short_or_kept_goes_by_what_is_left(bool stays, ulong many, bool asFar, ContainerStop stop, string? said)
    {
        Away("purse", 50, (Larder.Coin, 5));
        Away("till");
        Away("box");
        if (stays) larder.Needed.Add("coin");
        Goes first = Pays("till"), second = Pays("box");
        Assert.Null(game.Contents.Do(stays ? new Deal(second) : new Deal(first, second), out Refused? why));
        Assert.Equal((stop, second, said), (why!.Value.Stop, why.Value.Part, why.Value.Said));
        Assert.Equal(("coin 5", "", ""), (Holds("purse"), Holds("till"), Holds("box")));

        Goes Pays(string to) => new("purse", to, Larder.Coin.Id, many) { WhenShort = "You haven't enough.", AsFarAsItFits = asFar };
    }

    /// <summary>
    /// A deal in which two people, a chest and a store that isn't here all take part, with amounts and things like no other, is
    /// broken off wherever anything can say no. All there is anywhere is as before.
    /// </summary>
    [Theory]
    [InlineData("asks", ContainerStop.EditRefused)]
    [InlineData("nobody", ContainerStop.NotThere)]
    [InlineData("gone", ContainerStop.NotThere)]
    [InlineData("short of money", ContainerStop.SourceShort)]
    [InlineData("short of goods", ContainerStop.SourceShort)]
    [InlineData("chosen is gone", ContainerStop.SourceShort)]
    [InlineData("amount has to stay", ContainerStop.Kept)]
    [InlineData("single has to stay", ContainerStop.Kept)]
    [InlineData("is worn", ContainerStop.Equipped)]
    [InlineData("too heavy", ContainerStop.Limit)]
    [InlineData("too heavy far away", ContainerStop.Limit)]
    [InlineData("no place", ContainerStop.Slots)]
    [InlineData("last part", ContainerStop.Limit)]
    [InlineData("also refuses", ContainerStop.SourceShort)]
    [InlineData("also makes it heavy", ContainerStop.Limit)]
    [InlineData("also throws", null)]
    [InlineData("details throw", null)]
    [InlineData("can't be read", null)]
    public void Broken_off_anywhere_nothing_has_changed(string where, ContainerStop? stop)
    {
        Away("barn", 60, (Larder.Torch, 4), (Larder.Hammer, 1));
        game.Add("chest", There, larder.Chest((Larder.Apple, 3), (Larder.Drug, 1)));
        larder.Put(yours, Larder.Coin, 9);
        larder.Put(yours, Larder.Hammer, 1);
        larder.Put(maras, Larder.Apple, 8, "Ada", new Mark(Owner.Of("smiths"), Leave.Lent));
        larder.Put(maras, Larder.Book, 1);
        _ = In("chest").Lots;
        EntityId hammer = larder.Lot(yours, "hammer").Unique!.Value;
        Lot apples = larder.Lot(maras, "apple", "Ada");
        Action<ContainerEdit> also = edit => edit.Add(maras, Larder.Coin.Id, 1, WhenFull.RefuseAll);
        string? asks = null;
        object? given = null;
        Party last = "chest";
        switch (where)
        {
            case "asks": asks = "Nobody is at the counter."; break;
            case "nobody": last = new ActorId(999); break;
            case "gone": last = "bag#7"; break;
            case "short of money": Assert.True(game.Contents.UseUp(you, new(larder.Lot(yours, "coin"), 5))); break;
            case "short of goods": Assert.True(game.Contents.Change("barn", (edit, its) => edit.Use(its, Larder.Torch.Id, 2))); break;
            case "chosen is gone": Assert.True(game.Contents.UseUp(mara, new(apples, 7))); break;
            case "amount has to stay": larder.Needed.Add("coin"); break;
            case "single has to stay": larder.Needed.Add("hammer"); break;
            case "is worn": Wear(hammer); break;
            case "too heavy": yours.Carries = 5; break;
            case "too heavy far away": larder.Most["barn"] = 0; Assert.True(game.Contents.Change("barn", (edit, its) => edit.Use(its, Larder.Torch.Id, 1))); break;
            case "no place": yours.Only = 1; break;
            case "last part": larder.Most["barn"] = 9; break;
            case "also refuses": also = edit => edit.Use(maras, Larder.Anvil.Id, 1); break;
            case "also makes it heavy": also = edit => edit.Inventory.SetCapacityCosts(larder.Lot(maras, "book").Unique!.Value, [new(Larder.Weight, 50)]); break;
            case "also throws": also = _ => throw new InvalidOperationException("broken"); break;
            case "details throw": given = 7; break;
            case "can't be read": larder.Unreadable = true; break;
        }
        Deal deal = new(
            new Goes(mara, you, new Portion(apples, 6)),
            new Goes(you, mara, Larder.Coin.Id, 7),
            new Goes(you, "barn", Larder.Hammer.Id, 1),
            new Goes("barn", you, Larder.Torch.Id, 3),
            new Goes(last, Party.Nobody, Larder.Drug.Id, 1),
            new Goes(Party.Nobody, "barn", Larder.Apple.Id, 2) { Given = given }) { Asks = () => asks, Also = also };
        string before = All(game);
        int entities = larder.Store.InventoryOwners.Count;
        if (stop is ContainerStop why)
        {
            Assert.Equal(why, game.Contents.WhyNot(deal)?.Stop);
            Assert.Equal(before, All(game));
            Assert.Null(game.Contents.Do(deal, out Refused? refused));
            Assert.Equal(why, refused!.Value.Stop);
        }
        else Assert.ThrowsAny<Exception>(() => game.Contents.Do(deal, out _));
        Assert.Equal(before, All(game));
        Assert.Equal(entities, larder.Store.InventoryOwners.Count);
    }

    private void Wear(EntityId item)
    {
        EquipmentSlotDefinition hand = new(EquipmentSlotId.Parse("hand"));
        larder.Store.RegisterEquipment(new EquipmentState(yours.Owner));
        larder.Store.Equip(yours.Owner, item, [hand]);
    }

    /// <summary>Asked at every step it is tried once, until something changes that it depends on, also when nothing has moved.</summary>
    [Fact]
    public void As_long_as_nothing_changes_it_is_not_tried_again()
    {
        larder.Put(maras, Larder.Apple, 5);
        larder.Put(yours, Larder.Coin, 3);
        Deal deal = new(new Goes(mara, you, Larder.Apple.Id, 3), new Goes(you, mara, Larder.Coin.Id, 3));
        Assert.Null(game.Contents.WhyNot(deal));
        Assert.Null(game.Contents.WhyNot(deal));
        long least = long.MaxValue;
        for (int i = 0; i < 20; i++)
        {
            long was = GC.GetAllocatedBytesForCurrentThread();
            for (int j = 0; j < 50; j++) game.Contents.WhyNot(deal);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - was);
        }
        Assert.Equal(0, least);
        yours.Carries = 2;
        Assert.Equal(ContainerStop.Limit, game.Contents.WhyNot(deal)?.Stop);
        yours.Carries = 20;
        larder.Needed.Add("coin");
        Assert.Equal(ContainerStop.Kept, game.Contents.WhyNot(deal)?.Stop);
        larder.Needed.Clear();
        Assert.Null(game.Contents.WhyNot(deal));
    }

    /// <summary>Whose what isn't here is, as only the game knows, and nothing else belongs to anybody but whoever has it.</summary>
    private sealed class Folk : IOwnerRules
    {
        internal Dictionary<string, Owner> Elsewhere { get; } = [];
        public Owner Around(string thing, in Spot began) => Owner.Nobody;
        public Owner Away(string thing) => Elsewhere.GetValueOrDefault(thing);
        public Leave May(in Asking asking, Verb verb, in Owner owner) => Leave.No;
        public bool IsOf(ActorId who, string group) => false;
        public bool IsGone(string group) => false;
        public Owner? After(in Owner gone) => null;
        public string Says(in Owner owner) => "somebody's";
    }
}
