using Crossroads.Containers;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Trading;

namespace Crossroads.Trade;

/// <summary>What people buy and sell in the villages, what each is worth, and which kind of shop has what.</summary>
internal sealed class TradeGoods(EntityStore entities, Ownership whose, ItemMarks marks, Action<string> warn, Tally tally, GoesOff food) : Belongings(entities, whose, marks, Of, Carries, warn, tally, food)
{
    /// <summary>How much somebody can carry, how many places the player's pack has, and how many of them stand in a row.</summary>
    internal const ulong Carries = 16;
    internal const int Places = 12, InARow = 4;

    internal static readonly ItemDefinition Copper = new(ItemDefinitionId.Parse("copper"), ItemKind.Fungible, 100), Silver = new(ItemDefinitionId.Parse("silver"), ItemKind.Fungible, 100),
        Bread = new(ItemDefinitionId.Parse("bread"), ItemKind.Fungible, 10, capacityCosts: [new(Goods.Weight, 1)]), Knife = new(ItemDefinitionId.Parse("knife"), ItemKind.Unique, 1, capacityCosts: [new(Goods.Weight, 1)]),
        Flour = new(ItemDefinitionId.Parse("flour"), ItemKind.Fungible, 6, capacityCosts: [new(Goods.Weight, 4)]), Cup = new(ItemDefinitionId.Parse("cup"), ItemKind.Unique, 1, capacityCosts: [new(Goods.Weight, 1)]),
        Berries = new(ItemDefinitionId.Parse("berries"), ItemKind.Fungible, 20), Meat = new(ItemDefinitionId.Parse("meat"), ItemKind.Fungible, 5, capacityCosts: [new(Goods.Weight, 2)]),
        Hide = new(ItemDefinitionId.Parse("hide"), ItemKind.Fungible, 3, capacityCosts: [new(Goods.Weight, 4)]), Antlers = new(ItemDefinitionId.Parse("antlers"), ItemKind.Fungible, 2, capacityCosts: [new(Goods.Weight, 2)]);

    /// <summary>For how many days after the one on which it was had something is good, or null for what keeps. Bread and berries keep here.</summary>
    internal static int? Keeps(ItemDefinitionId item) => item == Meat.Id ? 1 : null;

    internal static readonly Money Money = new(new(Silver.Id, 10), new(Copper.Id, 1));

    private static readonly (ItemDefinition Item, ulong Worth)[] worth = [(Goods.Apple, 1), (Bread, 2), (Goods.Torch, 3), (Flour, 4), (Knife, 12), (Goods.Lantern, 20), (Cup, 30), (Meat, 4), (Hide, 10), (Antlers, 16)];

    /// <summary>What a shop has on its counter in the morning, by the kind of house it is in. Any house with a counter that isn't here has nothing.</summary>
    private static readonly Dictionary<string, (ItemDefinition Item, ulong Count)[]> stock = new()
    {
        ["shop"] = [(Goods.Apple, 10), (Goods.Torch, 6), (Knife, 1), (Goods.Lantern, 1)], ["corner shop"] = [(Goods.Apple, 8), (Goods.Torch, 4), (Knife, 1)],
        ["bakery"] = [(Bread, 20)], ["oven house"] = [(Bread, 20)],
    };

    /// <summary>What is in a till on the first day. It isn't filled again: what a shop earns stays in it, and what it pays out is gone.</summary>
    internal static readonly (ItemDefinition Item, ulong Count)[] InTill = [(Silver, 1), (Copper, 14)];

    /// <summary>What the player has with them on the first day, and what everybody else has.</summary>
    internal static readonly (ItemDefinition Item, ulong Count)[] Player = [(Silver, 1), (Copper, 6), (Cup, 1)], Villager = [(Copper, 5)];

    internal static ulong Worth(ItemDefinitionId item) => Array.Find(worth, one => one.Item.Id == item).Worth;
    internal static IReadOnlyList<ItemDefinitionId> ForSale { get; } = [.. worth.Select(one => one.Item.Id)];
    internal static IReadOnlyList<(ItemDefinition Item, ulong Count)> StockOf(string kind) => stock.GetValueOrDefault(kind) ?? [];

    /// <summary>What so many of a kind cost in a shop.</summary>
    /// <param name="liking">How well whoever sells likes them, from nothing to about ten either way.</param>
    /// <param name="dearth">How many times its worth it has because flour is short.</param>
    internal static Price Buying(ItemDefinitionId item, ulong many, double liking, decimal dearth = 1) => Liked(Dear(new Pricing("worth", Worth(item) * many), dearth).Times("the shop's share", 1.25m), liking, -1).Round(atLeast: 1);

    /// <summary>What a shop gives for so many.</summary>
    internal static Price Selling(ItemDefinitionId item, ulong many, double liking, decimal dearth = 1) => Liked(Dear(new Pricing("worth", Worth(item) * many), dearth).Times("the shop's share", .5m), liking, 1).Round();

    private static Pricing Dear(Pricing price, decimal dearth) => dearth == 1 ? price : price.Times("flour is short", dearth);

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

    internal static ItemDefinition Of(ItemDefinitionId id) => Array.Find([Copper, Silver, Bread, Flour, Knife, Cup, Berries, Meat, Hide, Antlers], item => item.Id == id) ?? Goods.Of(id);
}
