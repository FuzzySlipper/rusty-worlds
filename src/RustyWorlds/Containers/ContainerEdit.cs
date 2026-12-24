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
    // Stacks this edit made, each with where its details come from, and stacks it used up.
    private readonly Dictionary<StackPlace, DetailsSource> made = [];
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
    /// <remarks>
    /// An Engine edit doesn't say what its items weigh, so a unique item that this edit adds or gives another weight is
    /// weighed as it moves. No limit lets it past. But one too heavy for an Engine limit refuses the whole edit, even under
    /// <see cref="WhenFull.MoveWhatFits"/>, and one lighter than the store or its definition says may be refused although
    /// it fits. A new item is weighed exactly against <see cref="Container.Limit"/>.
    /// </remarks>
    public InventoryEdit Inventory { get; }

    /// <summary>Why this edit won't publish, or None while it will.</summary>
    public ContainerStop Refusal { get; private set; }

    /// <summary>Moves a number of one kind of item, from as many stacks and into as many as it takes.</summary>
    public ContainerMove Move(Container from, Container to, ItemDefinitionId item, ulong quantity, WhenFull whenFull)
    {
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        return Move(from, to, quantity, contents => from.EmptyOrder(contents).Where(stack => stack.Definition == item), _ => [], null, whenFull);
    }

    /// <summary>
    /// Moves some of one stack. With <paramref name="onto"/> it goes to that stack only, new or not, which has to be one of
    /// the container's slots if it has any.
    /// </summary>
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
    /// Puts new items of one stacked kind into a container, by its own <see cref="Container.FillOrder"/> and under its own
    /// limits: something found, made or bought. A new unique item goes in through <see cref="Inventory"/>, with its entity.
    /// With <paramref name="given"/> the game says what it knows about these items. The containers' <see cref="IItemDetails"/>
    /// gets that as <see cref="DetailsSource.Given"/>, and decides by it which stacks they join.
    /// </summary>
    /// <exception cref="ArgumentException">Something is given, but these containers were made without item details.</exception>
    public ContainerAddition Add(Container to, ItemDefinitionId item, ulong quantity, WhenFull whenFull, object? given = null)
    {
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        if (given is not null && details is null) throw new ArgumentException("These containers keep no item details.", nameof(given));
        if (Refusal != ContainerStop.None) return new ContainerAddition(quantity, 0, ContainerStop.EditRefused, []);

        ItemDefinition definition = definitions(item);
        IReadOnlyList<InventoryStack> held = Inventory.View(to.Owner).Stacks;
        InventoryStack arriving = new(Container.NumberedStacks().First(id => held.All(stack => stack.Id != id)), item, quantity);
        List<InventoryStack> stacks = [];
        ContainerStop stop = ContainerStop.None;
        ulong added = Place(to, arriving, quantity, new DetailsSource(null, given), null, (id, amount) =>
        {
            stacks.Add(new InventoryStack(id, item, amount));
            return Inventory.Grant(to.Owner, definition, id, amount).AfterQuantity;
        }, ref stop);

        if (added < quantity && whenFull == WhenFull.RefuseAll)
        {
            Refuse(stop);
            return new ContainerAddition(quantity, 0, stop, []);
        }
        return new ContainerAddition(quantity, added, stop, stacks);
    }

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
    /// Uses up some of one stack where it is, and nothing of any other. False, and the edit is refused, when it holds fewer
    /// or isn't there.
    /// </summary>
    public bool UseStack(Container from, InventoryStackId stack, ulong quantity)
    {
        if (Refusal != ContainerStop.None) return false;
        if (quantity == 0) return true;
        if (Inventory.View(from.Owner).Stacks.FirstOrDefault(held => held.Id == stack).Quantity < quantity) return Refuse(ContainerStop.SourceShort);
        UseUp(from, stack, quantity);
        return true;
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

        InventoryView offered = Inventory.View(from.Owner);
        InventoryStack[] stacks = [.. offeredStacks(offered)];
        UniqueInventoryItem[] items = [.. offeredItems(offered)];
        ulong left = wanted ??= stacks.Aggregate((ulong)items.Length, (total, stack) => checked(total + stack.Quantity));
        List<StackMove> movedStacks = [];
        List<UniqueInventoryItem> movedItems = [];
        ContainerStop stop = ContainerStop.None;
        try
        {
            foreach (InventoryStack stack in stacks)
            {
                if (left == 0) break;
                StackPlace source = new(from.Owner, stack.Id);
                left -= Place(to, stack, Math.Min(left, stack.Quantity), Origin(source), onto, (id, amount) =>
                {
                    InventoryTransferReceipt receipt = Inventory.TransferFungible(from.Owner, to.Owner, stack.Id, id, amount);
                    movedStacks.Add(new StackMove(stack.Definition, stack.Id, id, amount));
                    if (receipt.FromAfter == 0) Gone(source);
                    return receipt.ToAfter;
                }, ref stop);
            }
            foreach (UniqueInventoryItem item in items)
            {
                if (!Place(from, to, item, ref stop)) continue;
                movedItems.Add(item);
                left--;
            }
        }
        catch (MechanicsException refusal) when (refusal.Reason is MechanicsRefusal.Equipped or MechanicsRefusal.Capacity)
        {
            // The Engine has dropped the edit, so this can't be left behind like something that doesn't fit.
            stop = refusal.Reason == MechanicsRefusal.Equipped ? ContainerStop.Equipped : ContainerStop.Limit;
            Refuse(stop);
            return new ContainerMove(wanted.Value, 0, stop, [], []);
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

    /// <summary>
    /// Puts as much of a stack as fits into a container, and returns how much that was. <paramref name="put"/> puts a number
    /// into one of the container's stacks, and returns how many that then holds.
    /// </summary>
    private ulong Place(Container to, InventoryStack stack, ulong quantity, DetailsSource source, InventoryStackId? onto,
        Func<InventoryStackId, ulong, ulong> put, ref ContainerStop stop)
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

        Dictionary<InventoryStackId, InventoryStack> held = contents.Stacks.ToDictionary(there => there.Id);
        foreach (InventoryStackId id in onto is null ? to.FillOrder(contents, stack) : [onto])
        {
            StackPlace target = new(to.Owner, id);
            if (to.Slots is not null && !to.Slots.Contains(id)) continue;
            bool joins = held.TryGetValue(id, out InventoryStack there);
            if (joins && (there.Definition != stack.Definition || there.Quantity >= stackLimit || !CanJoin(source, Origin(target)))) continue;

            ulong amount = Math.Min(left, stackLimit - there.Quantity);
            held[id] = new InventoryStack(id, stack.Definition, put(id, amount));
            if (!joins) made[target] = source;
            left -= amount;
            if (left == 0) break;
        }
        if (left > 0) Note(ref stop, ContainerStop.Slots);
        return fits - left;
    }

    private bool Place(Container from, Container to, UniqueInventoryItem item, ref ContainerStop stop)
    {
        ItemDefinition definition = definitions(item.Definition);
        if (!to.Takes(definition))
        {
            Note(ref stop, ContainerStop.NotTaken);
            return false;
        }

        // The store knows what an item weighed before this edit. One this edit added may weigh something other than its
        // definition says, so the game's limit waits for the receipt, which shows what every item really added.
        InventoryView contents = Inventory.View(to.Owner);
        ulong room = store.TryGetItem(item.Entity, out ItemState? before)
            ? Room(to, contents, before!.CapacityCosts)
            : Room(null, contents, definition.CapacityCosts);
        if (room > 0)
        {
            if (!Overfills(to, Inventory.TransferUnique(item.Entity, from.Owner, to.Owner))) return true;
            Inventory.TransferUnique(item.Entity, to.Owner, from.Owner);
        }
        Note(ref stop, ContainerStop.Limit);
        return false;
    }

    /// <summary>Whether an item that arrived took the container over one of the game's limits.</summary>
    private static bool Overfills(Container to, ItemTransferReceipt arrived) => arrived.ToCapacityAfter.Any(after =>
        after.Used > (to.Limit(after.Metric) ?? ulong.MaxValue)
        && after.Used > arrived.ToCapacityBefore.FirstOrDefault(before => before.Metric == after.Metric).Used);

    /// <summary>How many items with these costs fit under every limit on them, or under the Engine's alone without a container.</summary>
    private static ulong Room(Container? to, InventoryView contents, IReadOnlyList<ItemCapacityCost> costs)
    {
        ulong room = ulong.MaxValue;
        foreach (IGrouping<CapacityMetricId, ItemCapacityCost> cost in costs.GroupBy(cost => cost.Metric))
        {
            CapacityUsage usage = contents.Capacity.FirstOrDefault(used => used.Metric == cost.Key);
            ulong limit = Math.Min(usage.Maximum ?? ulong.MaxValue, to?.Limit(cost.Key) ?? ulong.MaxValue);
            ulong each = cost.Aggregate(0UL, (total, part) => checked(total + part.Units));
            room = Math.Min(room, limit > usage.Used ? (limit - usage.Used) / each : 0);
        }
        return room;
    }

    private void UseUp(Container from, InventoryStackId stack, ulong quantity)
    {
        if (Inventory.Consume(from.Owner, stack, quantity).AfterQuantity == 0) Gone(new StackPlace(from.Owner, stack));
    }

    private bool CanJoin(DetailsSource moving, DetailsSource onto) => details is null || details.CanJoin(moving, onto);

    /// <summary>Where the details come from that a stack has now.</summary>
    private DetailsSource Origin(StackPlace stack) => made.TryGetValue(stack, out DetailsSource source) ? source : stack;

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
