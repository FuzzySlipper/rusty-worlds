using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>Everything in one container, as values a game can save its own way.</summary>
public sealed record ContainerContents(IReadOnlyList<InventoryStack> Stacks, IReadOnlyList<ItemState> UniqueItems);

/// <summary>
/// Moves items between containers in one Engine <see cref="InventoryStore"/>. The store stays the game's: it registers
/// owners there, and reads, counts and grants through it directly.
/// </summary>
/// <param name="store">Where every container's items are.</param>
/// <param name="definitions">The game's item for an id, the same one it grants with.</param>
/// <param name="details">What travels with a stack beyond its kind and quantity, if the game keeps anything.</param>
public sealed class ItemContainers(InventoryStore store, Func<ItemDefinitionId, ItemDefinition> definitions, IItemDetails? details = null)
{
    /// <summary>
    /// Starts a change to any number of containers. Nothing happens until it is published, and the store must not be
    /// changed directly in between.
    /// </summary>
    public ContainerEdit Edit() => new(store, definitions, details);

    public ContainerContents Read(Container container)
    {
        InventoryView view = store.View(container.Owner);
        return new ContainerContents(view.Stacks, [.. view.UniqueItems.Select(item =>
            store.TryGetItem(item.Entity, out ItemState? state) ? state! : throw new InvalidOperationException($"Item {item.Entity.Value} is contained but not registered."))]);
    }

    /// <summary>
    /// Registers a container with the contents it had. Stacks come back even above a limit that has since been lowered,
    /// as the Engine restores them. The game sets their details itself.
    /// </summary>
    /// <param name="container">A container whose owner isn't registered yet.</param>
    /// <param name="contents">What it held, its unique items under the entities they have now.</param>
    /// <param name="limits">The Engine capacity limits to register it with. Unlike stacks, unique items don't come back above
    /// one, so give a limit that may be lowered later through <see cref="Container.Limit"/> instead.</param>
    /// <exception cref="MechanicsException">The owner or an item is already registered, or the unique items don't fit
    /// the limits. The store is as it was.</exception>
    public void Restore(Container container, ContainerContents contents, IEnumerable<InventoryCapacityLimit>? limits = null)
    {
        EntityId owner = container.Owner;
        store.RegisterInventory(InventoryState.Restore(owner,
            [.. contents.Stacks.Select(stack => new InventoryStackCapture(stack.Id, definitions(stack.Definition), stack.Quantity))], limits));
        if (contents.UniqueItems.Count == 0) return;
        try
        {
            using InventoryEdit edit = store.Prepare();
            foreach (ItemState item in contents.UniqueItems) edit.MaterializeUnique(item, owner);
            edit.Publish();
        }
        catch
        {
            using InventoryEdit undo = store.Prepare();
            foreach (InventoryStack stack in contents.Stacks) undo.Consume(owner, stack.Id, stack.Quantity);
            undo.RetireOwner(owner);
            undo.Publish();
            throw;
        }
    }
}
