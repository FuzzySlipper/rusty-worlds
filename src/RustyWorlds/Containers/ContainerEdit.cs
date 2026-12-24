using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>
/// One change to any number of containers: moves, items used up, and whatever the game adds. All of it happens on
/// <see cref="Publish"/>, item details included, or none of it. Once any part is refused the edit won't publish, so a
/// payment can't go through without the move it pays for.
/// </summary>
/// <example><code>
/// using ContainerEdit edit = containers.Edit();
/// ContainerMove bought = edit.Move(shop, pack, arrow, 20, WhenFull.MoveWhatFits);
/// edit.Use(pack, coin, price * bought.Moved);
/// bool paid = edit.Publish();
/// </code></example>
public sealed class ContainerEdit : IDisposable
{
    private readonly InventoryStore store;
    private readonly Func<ItemDefinitionId, ItemDefinition> definitions;
    private readonly IItemDetails? details;
    private readonly ulong startedAt;
    // Stacks this edit made, each with the stack whose details it has, and stacks it used up.
    private readonly Dictionary<StackPlace, StackPlace> made = [];
    private readonly HashSet<StackPlace> gone = [];

    internal ContainerEdit(InventoryStore store, Func<ItemDefinitionId, ItemDefinition> definitions, IItemDetails? details)
    {
        this.store = store;
        this.definitions = definitions;
        this.details = details;
        startedAt = store.Revision;
        Inventory = store.Prepare();
    }

    /// <summary>
    /// The Engine edit all of this happens in, for what the game adds: unequipping before a move, a grant, a payment.
    /// The Engine throws <see cref="MechanicsException"/> for a call it refuses and then drops the edit, so nothing changes.
    /// </summary>
    public InventoryEdit Inventory { get; }

    /// <summary>Why this edit won't publish, or None while it will.</summary>
    public ContainerStop Refusal { get; private set; }

    /// <summary>Moves a number of one kind of item, from as many stacks and into as many as it takes.</summary>
    public ContainerMove Move(Container from, Container to, ItemDefinitionId item, ulong quantity, WhenFull whenFull)
    {
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        return Move(from, to, quantity, contents => from.EmptyOrder(contents).Where(stack => stack.Definition == item), _ => [], null, whenFull);
    }

    /// <summary>Moves some of one stack. With <paramref name="onto"/> it goes to that stack only, new or not.</summary>
    public ContainerMove MoveStack(Container from, Container to, InventoryStackId stack, ulong quantity, WhenFull whenFull, InventoryStackId? onto = null)
    {
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        return Move(from, to, quantity, contents => contents.Stacks.Where(held => held.Id == stack), _ => [], onto, whenFull);
    }

    /// <summary>Moves one unique item.</summary>
    public ContainerMove MoveUnique(Container from, Container to, EntityId item, WhenFull whenFull) =>
        Move(from, to, 1, _ => [], contents => contents.UniqueItems.Where(held => held.Entity == item), null, whenFull);

    /// <summary>Moves everything. Under <see cref="WhenFull.MoveWhatFits"/>, what doesn't fit doesn't hold up the rest.</summary>
    public ContainerMove MoveAll(Container from, Container to, WhenFull whenFull) =>
        Move(from, to, null, from.EmptyOrder, contents => contents.UniqueItems, null, whenFull);

    /// <summary>
    /// Uses up a number of one kind of item where it is, from as many stacks as it takes. False, and the edit is refused,
    /// when the container holds fewer.
    /// </summary>
    public bool Use(Container from, ItemDefinitionId item, ulong quantity)
    {
        if (Refusal != ContainerStop.None) return false;
        foreach (InventoryStack stack in from.EmptyOrder(Inventory.View(from.Owner)).Where(stack => stack.Definition == item))
        {
            if (quantity == 0) break;
            ulong used = Math.Min(quantity, stack.Quantity);
            UseUp(from, stack.Id, used);
            quantity -= used;
        }
        return quantity == 0 || Refuse(ContainerStop.SourceShort);
    }

    /// <summary>
    /// Destroys everything in a container. Returns the unique items that end with it, whose entities the game destroys
    /// once the edit is published.
    /// </summary>
    public IReadOnlyList<EntityId> Empty(Container container)
    {
        if (Refusal != ContainerStop.None) return [];
        InventoryView contents = Inventory.View(container.Owner);
        try
        {
            foreach (InventoryStack stack in contents.Stacks) UseUp(container, stack.Id, stack.Quantity);
            foreach (UniqueInventoryItem item in contents.UniqueItems) Inventory.DestroyUnique(item.Entity);
        }
        catch (MechanicsException refusal) when (refusal.Reason == MechanicsRefusal.Equipped)
        {
            Refuse(ContainerStop.Equipped);
            return [];
        }
        return [.. contents.UniqueItems.Select(item => item.Entity)];
    }

    /// <summary>
    /// Takes an empty container out of the store. False, and the edit is refused, when it still holds something:
    /// <see cref="Empty"/> it first if its contents should go with it.
    /// </summary>
    public bool Remove(Container container)
    {
        if (Refusal != ContainerStop.None) return false;
        InventoryView contents = Inventory.View(container.Owner);
        if (contents.Stacks.Count + contents.UniqueItems.Count > 0) return Refuse(ContainerStop.NotEmpty);
        Inventory.RetireOwner(container.Owner);
        return true;
    }

    /// <summary>Makes every part happen. False, and nothing changes, when any part was refused.</summary>
    /// <exception cref="MechanicsException">The store was changed directly after this edit began. Nothing changes.</exception>
    public bool Publish()
    {
        if (Refusal != ContainerStop.None)
        {
            Inventory.Cancel();
            return false;
        }
        // Reading the edit's revision throws if it was published or dropped. With that and an unchanged store, publishing
        // can't fail, so the details may go first: a details class that refuses then leaves the items where they are.
        _ = Inventory.Revision;
        if (details is not null && store.Revision == startedAt) details.Carry([.. made.Select(stack => (stack.Value, stack.Key))], gone);
        Inventory.Publish();
        return true;
    }

    public void Dispose() => Inventory.Dispose();

    /// <summary>Moves what the source offers, up to a number wanted, or all of it when that is null.</summary>
    private ContainerMove Move(Container from, Container to, ulong? wanted, Func<InventoryView, IEnumerable<InventoryStack>> offeredStacks,
        Func<InventoryView, IEnumerable<UniqueInventoryItem>> offeredItems, InventoryStackId? onto, WhenFull whenFull)
    {
        if (from.Owner == to.Owner) throw new ArgumentException("A move needs two containers. Within one, use the Engine's split and merge.", nameof(to));
        if (Refusal != ContainerStop.None) return new ContainerMove(wanted ?? 0, 0, ContainerStop.EditRefused, [], []);

        InventoryView source = Inventory.View(from.Owner);
        InventoryStack[] stacks = [.. offeredStacks(source)];
        UniqueInventoryItem[] items = [.. offeredItems(source)];
        ulong left = wanted ??= stacks.Aggregate((ulong)items.Length, (total, stack) => checked(total + stack.Quantity));
        List<StackMove> movedStacks = [];
        List<UniqueInventoryItem> movedItems = [];
        ContainerStop stop = ContainerStop.None;
        try
        {
            foreach (InventoryStack stack in stacks)
            {
                if (left == 0) break;
                left -= Place(from, to, stack, Math.Min(left, stack.Quantity), onto, movedStacks, ref stop);
            }
            foreach (UniqueInventoryItem item in items)
            {
                if (!Place(from, to, item, ref stop)) continue;
                movedItems.Add(item);
                left--;
            }
        }
        catch (MechanicsException refusal) when (refusal.Reason == MechanicsRefusal.Equipped)
        {
            // The Engine has dropped the edit, so this can't be left behind like something that doesn't fit.
            Refuse(ContainerStop.Equipped);
            return new ContainerMove(wanted.Value, 0, ContainerStop.Equipped, [], []);
        }

        if (left > 0 && stop == ContainerStop.None) stop = ContainerStop.SourceShort;
        if (left == 0) stop = ContainerStop.None;
        if (left > 0 && whenFull == WhenFull.RefuseAll)
        {
            Refuse(stop);
            return new ContainerMove(wanted.Value, 0, stop, [], []);
        }
        return new ContainerMove(wanted.Value, wanted.Value - left, stop, movedStacks, movedItems);
    }

    /// <summary>Puts as much of a stack as fits into the other container, and returns how much that was.</summary>
    private ulong Place(Container from, Container to, InventoryStack stack, ulong quantity, InventoryStackId? onto, List<StackMove> moves, ref ContainerStop stop)
    {
        ItemDefinition item = definitions(stack.Definition);
        ulong stackLimit = Math.Min(to.StackLimit(item), item.MaximumQuantity);
        if (stackLimit == 0 || !to.Takes(item))
        {
            Note(ref stop, ContainerStop.NotTaken);
            return 0;
        }

        InventoryView contents = Inventory.View(to.Owner);
        ulong fits = Math.Min(quantity, Room(to, contents, item.CapacityCosts)), left = fits;
        if (fits < quantity) Note(ref stop, ContainerStop.Limit);
        if (left == 0) return 0;

        StackPlace source = new(from.Owner, stack.Id);
        Dictionary<InventoryStackId, InventoryStack> held = contents.Stacks.ToDictionary(there => there.Id);
        foreach (InventoryStackId id in onto is null ? to.FillOrder(contents, stack) : [onto])
        {
            StackPlace target = new(to.Owner, id);
            bool joins = held.TryGetValue(id, out InventoryStack there);
            if (joins && (there.Definition != stack.Definition || there.Quantity >= stackLimit || !CanJoin(source, target))) continue;

            ulong amount = Math.Min(left, stackLimit - there.Quantity);
            InventoryTransferReceipt receipt = Inventory.TransferFungible(from.Owner, to.Owner, stack.Id, id, amount);
            held[id] = new InventoryStack(id, stack.Definition, receipt.ToAfter);
            moves.Add(new StackMove(stack.Definition, stack.Id, id, amount));
            if (!joins) made[target] = Origin(source);
            if (receipt.FromAfter == 0) Gone(source);
            left -= amount;
            if (left == 0) break;
        }
        if (left > 0) Note(ref stop, ContainerStop.Slots);
        return fits - left;
    }

    private bool Place(Container from, Container to, UniqueInventoryItem item, ref ContainerStop stop)
    {
        ItemDefinition definition = definitions(item.Definition);
        IReadOnlyList<ItemCapacityCost> costs = store.TryGetItem(item.Entity, out ItemState? state) ? state!.CapacityCosts : definition.CapacityCosts;
        if (!to.Takes(definition)) Note(ref stop, ContainerStop.NotTaken);
        else if (Room(to, Inventory.View(to.Owner), costs) == 0) Note(ref stop, ContainerStop.Limit);
        else
        {
            Inventory.TransferUnique(item.Entity, from.Owner, to.Owner);
            return true;
        }
        return false;
    }

    /// <summary>How many items with these costs fit under every limit on them.</summary>
    private static ulong Room(Container to, InventoryView contents, IReadOnlyList<ItemCapacityCost> costs)
    {
        ulong room = ulong.MaxValue;
        foreach (IGrouping<CapacityMetricId, ItemCapacityCost> cost in costs.GroupBy(cost => cost.Metric))
        {
            CapacityUsage usage = contents.Capacity.FirstOrDefault(used => used.Metric == cost.Key);
            ulong limit = Math.Min(usage.Maximum ?? ulong.MaxValue, to.Limit(cost.Key) ?? ulong.MaxValue);
            ulong each = cost.Aggregate(0UL, (total, part) => checked(total + part.Units));
            room = Math.Min(room, limit > usage.Used ? (limit - usage.Used) / each : 0);
        }
        return room;
    }

    private void UseUp(Container from, InventoryStackId stack, ulong quantity)
    {
        if (Inventory.Consume(from.Owner, stack, quantity).AfterQuantity == 0) Gone(new StackPlace(from.Owner, stack));
    }

    private bool CanJoin(StackPlace moving, StackPlace onto) => details is null || details.CanJoin(Origin(moving), Origin(onto));

    /// <summary>The stack, as it was before this edit, whose details a stack has now.</summary>
    private StackPlace Origin(StackPlace stack) => made.GetValueOrDefault(stack, stack);

    private void Gone(StackPlace stack)
    {
        made.Remove(stack);
        gone.Add(stack);
    }

    private bool Refuse(ContainerStop why)
    {
        if (Refusal == ContainerStop.None) Refusal = why;
        return false;
    }

    private static void Note(ref ContainerStop stop, ContainerStop why)
    {
        if (stop == ContainerStop.None) stop = why;
    }
}
