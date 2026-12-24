using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Tests.Containers;

/// <summary>A store, its containers and a few kinds of item, with short ways to fill and read them.</summary>
internal sealed class Shelf
{
    internal static readonly CapacityMetricId Weight = CapacityMetricId.Parse("weight");
    internal static readonly ItemDefinition Amber = Stacked("amber", 10), Gold = Stacked("gold", 10), Iron = Stacked("iron", 10, 5);
    internal static readonly ItemDefinition Sword = new(ItemDefinitionId.Parse("sword"), ItemKind.Unique, 1,
        classifications: [ItemClassificationId.Parse("blade")], capacityCosts: [new(Weight, 20)], equipment: new ItemEquipmentPolicy(1));

    private static readonly Dictionary<ItemDefinitionId, ItemDefinition> Kinds = new[] { Amber, Gold, Iron, Sword }.ToDictionary(item => item.Id);

    internal Shelf(IItemDetails? details = null) => Containers = new ItemContainers(Store, id => Kinds[id], details);

    internal InventoryStore Store { get; } = new();
    internal ItemContainers Containers { get; }

    internal Container Add(ulong owner, ulong? weight = null, params InventoryStackId[] slots) =>
        Add(new Container(new EntityId(owner)) { Slots = slots.Length == 0 ? null : slots }, weight);

    internal T Add<T>(T container, ulong? weight = null) where T : Container
    {
        Store.RegisterInventory(new InventoryState(container.Owner, weight is ulong most ? [new InventoryCapacityLimit(Weight, most)] : []));
        return container;
    }

    internal void Put(Container container, ItemDefinition item, string stack, ulong quantity) =>
        Store.Grant(container.Owner, item, Stack(stack), quantity);

    internal EntityId PutSword(Container container, ulong entity)
    {
        Store.MaterializeUnique(new ItemState(new EntityId(entity), Sword), container.Owner);
        return new EntityId(entity);
    }

    /// <summary>What a container holds, such as "gold a:3, gold b:10, sword 40".</summary>
    internal string Read(Container container)
    {
        InventoryView view = Store.View(container.Owner);
        return string.Join(", ", view.Stacks.Select(stack => $"{stack.Definition.Value} {stack.Id.Value}:{stack.Quantity}")
            .Concat(view.UniqueItems.Select(item => $"{item.Definition.Value} {item.Entity.Value}")));
    }

    internal static InventoryStackId Stack(string id) => InventoryStackId.Parse(id);

    private static ItemDefinition Stacked(string id, ulong most, ulong weight = 1) =>
        new(ItemDefinitionId.Parse(id), ItemKind.Fungible, most, capacityCosts: [new(Weight, weight)]);
}
