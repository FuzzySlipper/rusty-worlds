using Crossroads.Containers;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace Crossroads.Street;

/// <summary>What there is in the street to eat, to spend and to carry, in everybody's pack and in whatever holds things.</summary>
internal sealed class StreetGoods(EntityStore entities, Ownership whose, ItemMarks marks, Action<string> warn, Histories histories) : Belongings(entities, whose, marks, Of, Carries, warn, histories: histories)
{
    internal static readonly ItemDefinition Bread = new(ItemDefinitionId.Parse("bread"), ItemKind.Fungible, 20, capacityCosts: [new(Goods.Weight, 1)]),
        HouseKey = new(ItemDefinitionId.Parse("house-key"), ItemKind.Unique, 1), Ring = new(ItemDefinitionId.Parse("ring"), ItemKind.Unique, 1);

    /// <summary>How much somebody can carry.</summary>
    internal const ulong Carries = 12;

    /// <summary>How many places the player's pack has. That is more than ever are full.</summary>
    internal const int Places = 48;

    /// <summary>How many of them stand in a row.</summary>
    internal const int InARow = 8;

    /// <summary>How many places a barrel, chest, or stall shows in the transfer grid.</summary>
    internal const int ContainerPlaces = 48;

    /// <summary>What one of it is worth in the shop, in coins.</summary>
    internal static ulong Worth(ItemDefinitionId item) => item == Bread.Id || item == Goods.Apple.Id ? Trades.ForGoods : item == Ring.Id ? Trades.ForARing : 0;

    internal static bool IsFood(in Lot lot) => lot.Item == Bread.Id || lot.Item == Goods.Apple.Id;

    private static ItemDefinition Of(ItemDefinitionId id) => id == Bread.Id ? Bread : id == HouseKey.Id ? HouseKey : id == Ring.Id ? Ring : Goods.Of(id);
}
