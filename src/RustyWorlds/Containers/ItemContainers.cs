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
/// <param name="marks">Whose things are, in a game where they belong to anyone.</param>
/// <param name="tally">Counts what comes into the world and what leaves it, if the game wants to know.</param>
public sealed class ItemContainers(InventoryStore store, Func<ItemDefinitionId, ItemDefinition> definitions, IItemDetails? details = null, ItemMarks? marks = null, Tally? tally = null)
{
    /// <summary>Whether everything that comes into the world is counted. Then nothing that has come may be forgotten and come again.</summary>
    internal bool Counts => tally is not null;

    /// <summary>
    /// Starts a change to any number of containers. Nothing happens until it is published, and the store must not be
    /// changed directly in between.
    /// </summary>
    public ContainerEdit Edit() => new(store, definitions, details, marks, tally);

    /// <summary>The same for trying something, which keeps what the containers were asked and what they said.</summary>
    internal ContainerEdit Try(List<Answered> answers) => new(store, definitions, details, marks, null) { Answers = answers };

    public ContainerContents Read(Container container)
    {
        InventoryView view = store.View(container.Owner);
        return new ContainerContents(view.Stacks, [.. view.UniqueItems.Select(item =>
            store.TryGetItem(item.Entity, out ItemState? state) ? state! : throw new InvalidOperationException($"Item {item.Entity.Value} is contained but not registered."))]);
    }

    internal InventoryStore Store => store;
    internal ItemMarks? Marks => marks;

    /// <summary>Whether two stacks of one kind differ in nothing but whose they are.</summary>
    internal bool AreAlike(StackPlace one, StackPlace other) => details is null || details.CanJoin(one, other);

    /// <summary>Whether they are shown on one line, whoever's they are.</summary>
    internal bool IsOneLine(StackPlace one, StackPlace other) => details is null || details.IsOneLine(one, other);

    /// <summary>Goes up when that has changed though nothing has moved.</summary>
    internal long Turns => details?.Turns ?? 0;

    internal ItemDefinition Define(ItemDefinitionId item) => definitions(item);

    /// <summary>
    /// Takes a container out of the store with everything in it, also what it wouldn't let go of, because whatever it belongs
    /// to isn't here any more. Whoever wants it again has read it before. Returns the unique items, whose entities the game destroys.
    /// </summary>
    public IReadOnlyList<EntityId> Retire(Container container)
    {
        InventoryView contents = store.View(container.Owner);
        using InventoryEdit edit = store.Prepare();
        foreach (InventoryStack stack in contents.Stacks) edit.Consume(container.Owner, stack.Id, stack.Quantity);
        foreach (UniqueInventoryItem item in contents.UniqueItems) edit.DestroyUnique(item.Entity);
        edit.RetireOwner(container.Owner);
        edit.Publish();
        details?.Carry([], [.. contents.Stacks.Select(stack => new StackPlace(container.Owner, stack.Id))]);
        foreach (InventoryStack stack in contents.Stacks) marks?.Set(new StackPlace(container.Owner, stack.Id), Mark.None);
        foreach (UniqueInventoryItem item in contents.UniqueItems) marks?.Set(item.Entity, Mark.None);
        return [.. contents.UniqueItems.Select(item => item.Entity)];
    }

    /// <summary>
    /// Registers a container with the contents it had. They come back even above a limit that has since been lowered, as
    /// the Engine restores them. The game sets the details of the stacks and the marks itself.
    /// </summary>
    /// <param name="container">A container whose owner isn't registered yet.</param>
    /// <param name="contents">What it held, its unique items under the entities they have now.</param>
    /// <param name="limits">The Engine capacity limits to register it with.</param>
    /// <exception cref="MechanicsException">The owner or an item is already registered. The store is as it was.</exception>
    public void Restore(Container container, ContainerContents contents, IEnumerable<InventoryCapacityLimit>? limits = null)
    {
        EntityId owner = container.Owner;
        store.RegisterInventory(InventoryState.Restore(owner,
            [.. contents.Stacks.Select(stack => new InventoryStackCapture(stack.Id, definitions(stack.Definition), stack.Quantity))], limits));
        if (contents.UniqueItems.Count == 0) return;
        try
        {
            using InventoryEdit edit = store.Prepare();
            foreach (ItemState item in contents.UniqueItems) edit.RestoreUnique(item, owner);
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
