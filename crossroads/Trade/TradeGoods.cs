using Crossroads.Containers;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Trading;

namespace Crossroads.Trade;

/// <summary>What people buy and sell in the villages, what each is worth, and which kind of shop has what.</summary>
internal sealed class TradeGoods(EntityStore entities, Ownership whose, ItemMarks marks, Action<string> warn, Tally tally, GoesOff food, WearsOut wear, Lights lights) : Belongings(entities, whose, marks, Of, Carries, warn, tally, food, wear, lights)
{
    /// <summary>How much somebody can carry, how many places the player's pack has, and how many of them stand in a row.</summary>
    internal const ulong Carries = 16;
    internal const int Places = 48, InARow = 8;

    /// <summary>How much more goes into the pockets of a coat, which weighs something itself.</summary>
    internal const ulong InPockets = 8;

    internal static readonly ItemDefinition Copper = new(ItemDefinitionId.Parse("copper"), ItemKind.Fungible, 100), Silver = new(ItemDefinitionId.Parse("silver"), ItemKind.Fungible, 100),
        Bread = new(ItemDefinitionId.Parse("bread"), ItemKind.Fungible, 10, capacityCosts: [new(Goods.Weight, 1)]), Knife = new(ItemDefinitionId.Parse("knife"), ItemKind.Unique, 1, capacityCosts: [new(Goods.Weight, 1)]),
        Flour = new(ItemDefinitionId.Parse("flour"), ItemKind.Fungible, 6, capacityCosts: [new(Goods.Weight, 4)]), Cup = new(ItemDefinitionId.Parse("cup"), ItemKind.Unique, 1, capacityCosts: [new(Goods.Weight, 1)]),
        Berries = new(ItemDefinitionId.Parse("berries"), ItemKind.Fungible, 20), Meat = new(ItemDefinitionId.Parse("meat"), ItemKind.Fungible, 5, capacityCosts: [new(Goods.Weight, 2)]),
        Hide = new(ItemDefinitionId.Parse("hide"), ItemKind.Fungible, 3, capacityCosts: [new(Goods.Weight, 4)]), Antlers = new(ItemDefinitionId.Parse("antlers"), ItemKind.Fungible, 2, capacityCosts: [new(Goods.Weight, 2)]);

    /// <summary>What is worn and held, and what lights burn. A torch out of the pile is one of its own once it has been lit.</summary>
    internal static readonly ItemDefinition Coat = Goods.Worn("coat", Goods.Clothes, 3), Sword = Goods.Worn("sword", Goods.Weapon, 3), UsedTorch = Goods.Worn("used-torch", Goods.Light, 2),
        Oil = new(ItemDefinitionId.Parse("oil"), ItemKind.Fungible, 10, capacityCosts: [new(Goods.Weight, 1)]);

    /// <summary>How much a thing takes until it is broken, or null for what doesn't wear out.</summary>
    internal static ulong? Lasts(ItemDefinitionId item) => item == Sword.Id ? 12 : null;

    private static readonly KindOfLight torch = new(3) { Becomes = UsedTorch.Id }, used = new(3) { IsUsedUp = true }, lantern = new(12) { Burns = Oil.Id, Each = 4 };

    /// <summary>How long a light burns, in hours: a torch for three and is gone then, a lantern for twelve, and each oil is good for another four.</summary>
    internal static KindOfLight? LightOf(ItemDefinitionId item) => item == Goods.Torch.Id ? torch : item == UsedTorch.Id ? used : item == Goods.Lantern.Id ? lantern : null;

    /// <summary>What was set down burns on there.</summary>
    public override Container Make(EntityId owner, string thing) => thing.StartsWith(VillagePromises.Account, StringComparison.Ordinal) ? new Strongbox(owner) : new Container(owner) { KeepsLit = VillageGear.IsStanding(thing) };

    /// <summary>It is for coins, and only so many go into it.</summary>
    private sealed class Strongbox : Container
    {
        internal Strongbox(EntityId owner) : base(owner) => Slots = [InventoryStackId.Parse("1"), InventoryStackId.Parse("2")];
        public override bool Takes(ItemDefinition item) => Money.Is(item.Id);
        public override ulong StackLimit(ItemDefinition item) => InAStrongbox;
    }

    /// <summary>How many coins of a kind a strongbox has room for. It has two places.</summary>
    internal const ulong InAStrongbox = 50;

    /// <summary>For how many days after the one on which it was had something is good, or null for what keeps. Bread and berries keep here.</summary>
    internal static int? Keeps(ItemDefinitionId item) => item == Meat.Id ? 1 : null;

    internal static readonly Money Money = new(new(Silver.Id, 10), new(Copper.Id, 1));

    private static readonly (ItemDefinition Item, ulong Worth)[] worth = [(Goods.Apple, 1), (Bread, 2), (Goods.Torch, 3), (Flour, 4), (Knife, 12), (Goods.Lantern, 20), (Cup, 30), (Meat, 4), (Hide, 10), (Antlers, 16), (Coat, 24), (Sword, 30), (UsedTorch, 3), (Oil, 2)];

    /// <summary>What a shop has on its counter in the morning, by the kind of house it is in. Any house with a counter that isn't here has nothing.</summary>
    private static readonly Dictionary<string, (ItemDefinition Item, ulong Count)[]> stock = new()
    {
        ["shop"] = [(Goods.Apple, 10), (Goods.Torch, 6), (Knife, 1), (Goods.Lantern, 1), (Oil, 6), (Coat, 1), (Sword, 1)], ["corner shop"] = [(Goods.Apple, 8), (Goods.Torch, 4), (Knife, 1), (Oil, 4), (Coat, 1)],
        ["bakery"] = [(Bread, 20)], ["oven house"] = [(Bread, 20)],
    };

    /// <summary>What is in a till on the first day. It isn't filled again: what a shop earns stays in it, and what it pays out is gone.</summary>
    internal static readonly (ItemDefinition Item, ulong Count)[] InTill = [(Silver, 1), (Copper, 14)];

    /// <summary>What the player has with them on the first day, and what everybody else has.</summary>
    internal static readonly (ItemDefinition Item, ulong Count)[] Player = [(Silver, 1), (Copper, 6), (Cup, 1)], Villager = [(Copper, 5), (Coat, 1)];

    internal static ulong Worth(ItemDefinitionId item) => Array.Find(worth, one => one.Item.Id == item).Worth;
    internal static IReadOnlyList<ItemDefinitionId> ForSale { get; } = [.. worth.Select(one => one.Item.Id)];
    internal static IReadOnlyList<(ItemDefinition Item, ulong Count)> StockOf(string kind) => stock.GetValueOrDefault(kind) ?? [];

    /// <summary>What so many of a kind cost in a shop.</summary>
    /// <param name="liking">How well whoever sells likes them, from nothing to about ten either way.</param>
    /// <param name="dearth">How many times its worth it has because flour is short.</param>
    /// <param name="good">What part of its worth it still has, and why, for a single thing that isn't as new.</param>
    internal static Price Buying(ItemDefinitionId item, ulong many, double liking, decimal dearth = 1, (decimal Good, string Why)? good = null) => Liked(Worn(Dear(new Pricing("worth", Worth(item) * many), dearth), good).Times("the shop's share", 1.25m), liking, -1).Round(atLeast: 1);

    /// <summary>What a shop gives for so many.</summary>
    internal static Price Selling(ItemDefinitionId item, ulong many, double liking, decimal dearth = 1, (decimal Good, string Why)? good = null) => Liked(Worn(Dear(new Pricing("worth", Worth(item) * many), dearth), good).Times("the shop's share", .5m), liking, 1).Round();

    /// <summary>What a smith asks for mending something, whichever thing it is. It is more when it is broken.</summary>
    internal static Price Mending(bool isBroken, double liking) => Liked(new Pricing(isBroken ? "forging it anew" : "taking out the notches", isBroken ? 10 : 6), liking, -1).Round(atLeast: 1);

    private static Pricing Dear(Pricing price, decimal dearth) => dearth == 1 ? price : price.Times("flour is short", dearth);

    private static Pricing Worn(Pricing price, (decimal Good, string Why)? good) => good is (not 1, var why) and var (share, _) ? price.Times(why, share) : price;

    /// <summary>A price goes by whole steps of liking, five at the most either way.</summary>
    internal static double Step(double liking) => Math.Clamp(Math.Round(liking), -5, 5);

    private static Pricing Liked(Pricing price, double liking, int way)
    {
        // A tenth at the most, so that nobody ever gets more for a thing than it costs.
        decimal by = (decimal)Step(liking) * .02m;
        return by == 0 ? price : price.Times(by > 0 ? "they like you" : "they don't like you", 1 + way * by);
    }

    /// <summary>A sum in coins, such as "1 silver 4 copper". It is what it is worth, whichever coins somebody has.</summary>
    internal static string Say(ulong sum)
    {
        if (sum == 0) return "nothing";
        ulong silver = sum / 10, copper = sum % 10;
        return silver == 0 ? $"{copper} copper" : copper == 0 ? $"{silver} silver" : $"{silver} silver {copper} copper";
    }

    internal static ItemDefinition Of(ItemDefinitionId id) => Array.Find([Copper, Silver, Bread, Flour, Knife, Cup, Berries, Meat, Hide, Antlers, Coat, Sword, UsedTorch, Oil], item => item.Id == id) ?? Goods.Of(id);
}
