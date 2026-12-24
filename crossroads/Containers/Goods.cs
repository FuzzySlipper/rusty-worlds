using Rusty.Engine.Mechanics;

namespace Crossroads.Containers;

/// <summary>The few things there are to carry in Crossroads.</summary>
internal static class Goods
{
    internal static readonly CapacityMetricId Weight = CapacityMetricId.Parse("weight");
    internal static readonly ItemDefinition Coin = Stack("coin", 100), Apple = Stack("apple", 10, 1), Torch = Stack("torch", 20, 2);
    internal static readonly ItemDefinition Lantern = new(ItemDefinitionId.Parse("lantern"), ItemKind.Unique, 1, capacityCosts: [new(Weight, 4)]);

    internal static ItemDefinition Of(ItemDefinitionId id) => Array.Find([Coin, Apple, Torch, Lantern], item => item.Id == id)
        ?? throw new ArgumentException($"Crossroads has no '{id.Value}'.", nameof(id));

    private static ItemDefinition Stack(string id, ulong most, ulong weight = 0) =>
        new(ItemDefinitionId.Parse(id), ItemKind.Fungible, most, capacityCosts: weight == 0 ? null : [new(Weight, weight)]);
}
