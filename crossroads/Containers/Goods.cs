using Rusty.Engine.Mechanics;

namespace Crossroads.Containers;

/// <summary>The few things there are to carry in Crossroads.</summary>
internal static class Goods
{
    internal static readonly CapacityMetricId Weight = CapacityMetricId.Parse("weight");
    internal static readonly ItemDefinition Coin = Stack("coin", 100), Apple = Stack("apple", 10, 1), Torch = Stack("torch", 20, 2);

    // What decides where a thing is worn.
    internal static readonly ItemClassificationId Clothes = ItemClassificationId.Parse("clothes"), Weapon = ItemClassificationId.Parse("weapon"), Light = ItemClassificationId.Parse("light");
    internal static readonly ItemDefinition Lantern = Worn("lantern", Light, 4);

    internal static ItemDefinition Of(ItemDefinitionId id) => Array.Find([Coin, Apple, Torch, Lantern], item => item.Id == id)
        ?? throw new ArgumentException($"Crossroads has no '{id.Value}'.", nameof(id));

    /// <summary>A single thing that is worn or held in one place.</summary>
    internal static ItemDefinition Worn(string id, ItemClassificationId sort, ulong weight) => new(ItemDefinitionId.Parse(id), ItemKind.Unique, 1, [sort], [new(Weight, weight)], new ItemEquipmentPolicy(1));
    internal static bool IsWorn(ItemDefinition item) => item.Equipment is not null;

    private static ItemDefinition Stack(string id, ulong most, ulong weight = 0) =>
        new(ItemDefinitionId.Parse(id), ItemKind.Fungible, most, capacityCosts: weight == 0 ? null : [new(Weight, weight)]);
}
