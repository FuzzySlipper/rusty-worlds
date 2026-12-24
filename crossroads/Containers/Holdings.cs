using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace Crossroads.Containers;

/// <summary>
/// A pack, a chest and a corpse, and what may be done with them. The chest takes or gives all that is asked or nothing,
/// and wants a coin for each thing taken out; the corpse gives and takes what fits.
/// </summary>
internal sealed class Holdings
{
    private const ulong PackWeight = 20, CorpseWeight = 16;

    private readonly InventoryStore store = new();
    private readonly ItemContainers containers;
    // How long torches last is a matter of the stack. A lantern is one thing, so its oil goes by its entity.
    private readonly ItemDetails<int> minutes = new();
    private readonly Dictionary<EntityId, int> oil = [];

    internal Holdings(Saved saved)
    {
        containers = new ItemContainers(store, Goods.Of, minutes);
        Restore(Pack, saved.Pack, PackWeight);
        Restore(Chest, saved.Chest, null);
        Restore(Corpse, saved.Corpse, CorpseWeight);
    }

    internal Container Pack { get; } = new(new EntityId(1)) { Slots = Places("slot", 6) };
    internal Container Chest { get; } = new Pigeonholes(new EntityId(2)) { Slots = Places("hole", 3) };
    internal Container Corpse { get; } = new(new EntityId(3));

    /// <summary>Changes whenever anything held does.</summary>
    internal ulong Revision => store.Revision;

    /// <summary>What came of the last thing done.</summary>
    internal string Outcome { get; private set; } = "";

    internal Saved Save() => new(Read(Pack), Read(Chest), Read(Corpse));

    /// <summary>The next stack out of the chest, whole and paid for, or everything the pack can take from the corpse.</summary>
    internal void Take(Container from)
    {
        if (from == Chest)
        {
            if (store.View(Chest.Owner).Stacks is [InventoryStack next, ..]) Move(Chest, Pack, Goods.Of(next.Definition), next.Quantity, WhenFull.RefuseAll, 1);
            else Outcome = "The chest is empty.";
            return;
        }
        using ContainerEdit edit = containers.Edit();
        ContainerMove move = edit.MoveAll(from, Pack, WhenFull.MoveWhatFits);
        edit.Publish();
        Outcome = move.Wanted == 0 ? "There is nothing on the corpse." : Say(move);
    }

    /// <summary>Two apples from the pack, as the chest's rule or the corpse's has it.</summary>
    internal void Stow(Container to) => Move(Pack, to, Goods.Apple, 2, to == Chest ? WhenFull.RefuseAll : WhenFull.MoveWhatFits);

    /// <summary>Moves some of one kind of item, for so many coins from the pack for each that goes.</summary>
    internal ContainerMove Move(Container from, Container to, ItemDefinition item, ulong quantity, WhenFull whenFull, ulong price = 0)
    {
        using ContainerEdit edit = containers.Edit();
        ContainerMove move = edit.Move(from, to, item.Id, quantity, whenFull);
        bool paid = price == 0 || edit.Refusal != ContainerStop.None || edit.Use(Pack, Goods.Coin.Id, price * move.Moved);
        edit.Publish();
        Outcome = paid ? Say(move) : $"That costs {price * move.Moved} coins.";
        return move;
    }

    private static string Say(ContainerMove move) => (move.Moved == move.Wanted ? $"Moved {move.Moved}." : $"Moved {move.Moved} of {move.Wanted}.") + move.Stop switch
    {
        ContainerStop.Limit => " It is too heavy.",
        ContainerStop.Slots => " There is no space.",
        ContainerStop.SourceShort => " There are no more.",
        _ => "",
    };

    private void Restore(Container container, SavedContainer saved, ulong? weight)
    {
        containers.Restore(container, new ContainerContents(
            [.. saved.Stacks.Select(stack => new InventoryStack(InventoryStackId.Parse(stack.Id), ItemDefinitionId.Parse(stack.Item), stack.Quantity))],
            [.. saved.Items.Select(item => new ItemState(new EntityId(item.Entity), Goods.Of(ItemDefinitionId.Parse(item.Item))))]),
            weight is ulong most ? [new InventoryCapacityLimit(Goods.Weight, most)] : null);
        foreach (SavedStack stack in saved.Stacks)
            if (stack.Minutes is int left) minutes.Set(new StackPlace(container.Owner, InventoryStackId.Parse(stack.Id)), left);
        foreach (SavedItem item in saved.Items) oil[new EntityId(item.Entity)] = item.Oil;
    }

    private SavedContainer Read(Container container)
    {
        ContainerContents contents = containers.Read(container);
        return new SavedContainer(
            [.. contents.Stacks.Select(stack => new SavedStack(stack.Id.Value, stack.Definition.Value, stack.Quantity,
                minutes.TryGet(new StackPlace(container.Owner, stack.Id), out int left) ? left : null))],
            [.. contents.UniqueItems.Select(item => new SavedItem(item.Entity.Value, item.Definition.Id.Value, oil[item.Entity]))]);
    }

    private static InventoryStackId[] Places(string name, int count) => [.. Enumerable.Range(1, count).Select(number => InventoryStackId.Parse($"{name}.{number}"))];

    /// <summary>The chest's own rule for how much fits: six of anything to a hole, however many would stack elsewhere.</summary>
    private sealed class Pigeonholes(EntityId owner) : Container(owner)
    {
        public override ulong StackLimit(ItemDefinition item) => 6;
    }
}
