using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>
/// One change to any number of containers: moves, items used up, and whatever the game adds. All of it happens on
/// <see cref="Publish"/>, item details included, or none of it. Once any part is refused the edit won't publish, so a
/// payment can't go through without the move it pays for.
/// <para>What moves keeps its mark (<see cref="ItemMarks"/>). So what has none belongs to whoever has it then, as after a sale
/// or a gift, and what isn't the seller's to sell stays whose it is. Whoever moves it for another reason says how it arrives.</para>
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
    private readonly ItemMarks? marks;
    private readonly ulong startedAt;
    // Stacks this edit made, each with where its details come from, and stacks it used up.
    private readonly Dictionary<StackPlace, DetailsSource> made = [];
    private readonly HashSet<StackPlace> gone = [];
    // Whose they are after it: every stack it made, and whatever it marked.
    private readonly Dictionary<StackPlace, Mark> marked = [];
    private readonly Dictionary<EntityId, Mark> markedItems = [];

    internal ContainerEdit(InventoryStore store, Func<ItemDefinitionId, ItemDefinition> definitions, IItemDetails? details, ItemMarks? marks)
    {
        this.store = store;
        this.definitions = definitions;
        this.details = details;
        this.marks = marks;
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
        return Move(from, to, quantity, contents => from.EmptyOrder(contents).Where(stack => stack.Definition == item), _ => [], null, whenFull, null);
    }

    /// <summary>
    /// Moves some of one stack. With <paramref name="onto"/> it goes to that stack only, new or not, which has to be one of
    /// the container's slots if it has any. With <paramref name="mark"/> it arrives marked like that, and else as it was.
    /// </summary>
    public ContainerMove MoveStack(Container from, Container to, InventoryStackId stack, ulong quantity, WhenFull whenFull, InventoryStackId? onto = null, Mark? mark = null)
    {
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        NeedMarks(mark);
        return Move(from, to, quantity, contents => contents.Stacks.Where(held => held.Id == stack), _ => [], onto, whenFull, mark);
    }

    /// <summary>Moves one unique item. With <paramref name="mark"/> it arrives marked like that, and else as it was.</summary>
    public ContainerMove MoveUnique(Container from, Container to, EntityId item, WhenFull whenFull, Mark? mark = null)
    {
        NeedMarks(mark);
        ContainerMove move = Move(from, to, 1, _ => [], contents => contents.UniqueItems.Where(held => held.Entity == item), null, whenFull, null);
        if (move.Moved > 0 && mark is Mark now) markedItems[item] = now;
        return move;
    }

    /// <summary>Says anew whose a stack is, where it lies. It stays a stack of its own. False, and the edit is refused, when it isn't there.</summary>
    public bool SetMark(Container of, InventoryStackId stack, Mark mark)
    {
        ArgumentNullException.ThrowIfNull(of);
        NeedMarks(mark);
        if (Refusal != ContainerStop.None) return false;
        if (Inventory.View(of.Owner).Stacks.All(held => held.Id != stack)) return Refuse(ContainerStop.SourceShort);
        marked[new StackPlace(of.Owner, stack)] = mark;
        return true;
    }

    /// <summary>Says whose a unique item is, also one that is new in this edit.</summary>
    public void SetMark(EntityId item, Mark mark)
    {
        NeedMarks(mark);
        markedItems[item] = mark;
    }

    /// <summary>Moves everything. Under <see cref="WhenFull.MoveWhatFits"/>, what doesn't fit doesn't hold up the rest.</summary>
    public ContainerMove MoveAll(Container from, Container to, WhenFull whenFull) =>
        Move(from, to, null, from.EmptyOrder, contents => contents.UniqueItems, null, whenFull, null);

    /// <summary>
    /// Puts new items of one stacked kind into a container, by its own <see cref="Container.FillOrder"/> and under its own
    /// limits: something found, made or bought. A new unique item goes in through <see cref="Inventory"/>, with its entity.
    /// With <paramref name="given"/> the game says what it knows about these items. The containers' <see cref="IItemDetails"/>
    /// gets that as <see cref="DetailsSource.Given"/>, and decides by it which stacks they join. With <paramref name="mark"/>
    /// they belong to somebody else than the container does.
    /// </summary>
    /// <exception cref="ArgumentException">Something is given, but these containers were made without item details, or without marks.</exception>
    public ContainerAddition Add(Container to, ItemDefinitionId item, ulong quantity, WhenFull whenFull, object? given = null, Mark? mark = null)
    {
        NeedMarks(mark);
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        if (given is not null && details is null) throw new ArgumentException("These containers keep no item details.", nameof(given));
        if (Refusal != ContainerStop.None) return new ContainerAddition(quantity, 0, ContainerStop.EditRefused, []);

        ItemDefinition definition = definitions(item);
        IReadOnlyList<InventoryStack> held = Inventory.View(to.Owner).Stacks;
        InventoryStack arriving = new(Container.NumberedStacks().First(id => held.All(stack => stack.Id != id)), item, quantity);
        List<InventoryStack> stacks = [];
        ContainerStop stop = ContainerStop.None;
        ulong added = Place(to, arriving, quantity, new DetailsSource(null, given), mark ?? Mark.None, null, (id, amount) =>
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
        bool keeps = false;
        foreach (InventoryStack stack in from.EmptyOrder(Inventory.View(from.Owner)).Where(stack => stack.Definition == item))
        {
            if (quantity == 0) break;
            if (!from.LetsGo(stack))
            {
                keeps = true;
                continue;
            }
            ulong used = Math.Min(quantity, stack.Quantity);
            UseUp(from, stack.Id, used);
            quantity -= used;
        }
        return quantity == 0 || Refuse(keeps ? ContainerStop.Kept : ContainerStop.SourceShort);
    }

    /// <summary>
    /// Uses up some of one stack where it is, and nothing of any other. False, and the edit is refused, when it holds fewer
    /// or isn't there.
    /// </summary>
    public bool UseStack(Container from, InventoryStackId stack, ulong quantity)
    {
        if (Refusal != ContainerStop.None) return false;
        if (quantity == 0) return true;
        InventoryStack held = Inventory.View(from.Owner).Stacks.FirstOrDefault(held => held.Id == stack);
        if (held.Quantity < quantity) return Refuse(ContainerStop.SourceShort);
        if (!from.LetsGo(held)) return Refuse(ContainerStop.Kept);
        UseUp(from, stack, quantity);
        return true;
    }

    /// <summary>
    /// Uses up one unique item where it is. The game destroys its entity once the edit is published. False, and the edit is
    /// refused, when it isn't there or has to stay.
    /// </summary>
    public bool UseUnique(Container from, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(from);
        if (Refusal != ContainerStop.None) return false;
        if (Inventory.View(from.Owner).UniqueItems.Where(held => held.Entity == item).ToArray() is not [UniqueInventoryItem its]) return Refuse(ContainerStop.SourceShort);
        if (!from.LetsGo(its)) return Refuse(ContainerStop.Kept);
        try
        {
            Inventory.DestroyUnique(item);
        }
        catch (MechanicsException refusal) when (refusal.Reason == MechanicsRefusal.Equipped)
        {
            return Refuse(ContainerStop.Equipped);
        }
        if (marks is not null) markedItems[item] = Mark.None;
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
        if (!contents.Stacks.All(container.LetsGo) || !contents.UniqueItems.All(container.LetsGo))
        {
            Refuse(ContainerStop.Kept);
            return [];
        }
        try
        {
            foreach (InventoryStack stack in contents.Stacks) UseUp(container, stack.Id, stack.Quantity);
            foreach (UniqueInventoryItem item in contents.UniqueItems)
            {
                Inventory.DestroyUnique(item.Entity);
                if (marks is not null) markedItems[item.Entity] = Mark.None;
            }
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

    /// <summary>
    /// Moves some of one stack to another place of the same container. Onto nothing it is a stack there, onto one that it can join
    /// as many go as fit, and with <paramref name="swaps"/> two whole stacks that can't join change places. What isn't let go of
    /// (<see cref="Container.LetsGo(InventoryStack)"/>) may be moved too: it stays in here. When nothing goes, the edit is refused.
    /// </summary>
    /// <param name="within">The container.</param>
    /// <param name="stack">What is moved.</param>
    /// <param name="onto">Where to.</param>
    /// <param name="quantity">How many.</param>
    /// <param name="swaps">Whether two whole stacks may change places.</param>
    /// <param name="joins">Whether it may join what lies there. Without that two whole stacks of the same change places like any others.</param>
    public ContainerMove Rearrange(Container within, InventoryStackId stack, InventoryStackId onto, ulong quantity, bool swaps = true, bool joins = true)
    {
        ArgumentNullException.ThrowIfNull(within);
        ArgumentNullException.ThrowIfNull(onto);
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        if (Refusal != ContainerStop.None) return new ContainerMove(quantity, 0, ContainerStop.EditRefused, [], []);

        EntityId owner = within.Owner;
        InventoryView contents = Inventory.View(owner);
        IReadOnlyList<InventoryStack> held = contents.Stacks;
        InventoryStack moving = held.FirstOrDefault(one => one.Id == stack), there = held.FirstOrDefault(one => one.Id == onto);
        if (moving.Quantity < quantity) return No(ContainerStop.SourceShort);
        if (stack == onto) return new ContainerMove(quantity, quantity, ContainerStop.None, [], []);
        if (within.Slots is not null && !within.Slots.Contains(onto) || within.IsLainOn(contents, onto)) return No(ContainerStop.Slots);

        StackPlace from = new(owner, stack), to = new(owner, onto);
        (DetailsSource Source, Mark Mark) its = (Origin(from), MarkOf(from)), other = (Origin(to), MarkOf(to));
        ulong goes = quantity;
        try
        {
            if (there.Quantity == 0)
            {
                Shift(moving, onto, quantity);
                Arrive(to, its);
            }
            else if (joins && Joins() is > 0 and ulong fits)
            {
                goes = Math.Min(quantity, fits);
                if (goes == moving.Quantity) Inventory.MergeFungible(owner, stack, onto);
                else
                {
                    InventoryStackId between = Unused();
                    Inventory.SplitFungible(owner, stack, between, goes);
                    Inventory.MergeFungible(owner, between, onto);
                }
            }
            else if (swaps && quantity == moving.Quantity)
            {
                InventoryStackId between = Unused();
                Shift(moving, between, quantity);
                Shift(there, stack, there.Quantity);
                Shift(new InventoryStack(between, moving.Definition, quantity), onto, quantity);
                Gone(from);
                Gone(to);
                Arrive(to, its);
                Arrive(from, other);
                return new ContainerMove(quantity, quantity, ContainerStop.None, [new(moving.Definition, stack, onto, quantity), new(there.Definition, onto, stack, there.Quantity)], []);
            }
            else return No(ContainerStop.Slots);
        }
        catch (MechanicsException refusal) when (refusal.Reason == MechanicsRefusal.Capacity)
        {
            // A single item is put there anew, and the Engine doesn't take it again into what holds too much already.
            return No(ContainerStop.Limit);
        }
        if (goes == moving.Quantity) Gone(from);
        return new ContainerMove(quantity, goes, goes < quantity ? ContainerStop.Slots : ContainerStop.None, [new(moving.Definition, stack, onto, goes)], []);

        ulong Joins()
        {
            ItemDefinition item = definitions(moving.Definition);
            ulong most = Math.Min(within.StackLimit(item), item.MaximumQuantity);
            return there.Definition == moving.Definition && most > there.Quantity && its.Mark == other.Mark && CanJoin(its.Source, other.Source) ? most - there.Quantity : 0;
        }

        InventoryStackId Unused() => Container.NumberedStacks().First(id => held.All(one => one.Id != id));
        void Arrive(StackPlace place, (DetailsSource Source, Mark Mark) arriving) => (made[place], marked[place]) = arriving;

        // The Engine splits and merges, and has no word for a whole stack that gets another id.
        void Shift(InventoryStack what, InventoryStackId id, ulong many)
        {
            if (many < what.Quantity) Inventory.SplitFungible(owner, what.Id, id, many);
            else if (many > 1)
            {
                Inventory.SplitFungible(owner, what.Id, id, many - 1);
                Inventory.MergeFungible(owner, what.Id, id);
            }
            else
            {
                Inventory.Consume(owner, what.Id, 1);
                Inventory.Grant(owner, definitions(what.Definition), id, 1);
            }
        }

        ContainerMove No(ContainerStop why)
        {
            Refuse(why);
            return new ContainerMove(quantity, 0, why, [], []);
        }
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
        if (store.Revision == startedAt)
        {
            details?.Carry([.. made.Select(stack => (stack.Value, stack.Key))], gone);
            if (marks is not null)
            {
                foreach (StackPlace stack in gone) marks.Set(stack, Mark.None);
                foreach ((StackPlace stack, Mark mark) in marked) marks.Set(stack, mark);
                foreach ((EntityId item, Mark mark) in markedItems) marks.Set(item, mark);
            }
        }
        Inventory.Publish();
        return true;
    }

    public void Dispose() => Inventory.Dispose();

    /// <summary>Moves what the source offers, up to a number wanted, or all of it when that is null.</summary>
    private ContainerMove Move(Container from, Container to, ulong? wanted, Func<InventoryView, IEnumerable<InventoryStack>> offeredStacks,
        Func<InventoryView, IEnumerable<UniqueInventoryItem>> offeredItems, InventoryStackId? onto, WhenFull whenFull, Mark? mark)
    {
        if (from.Owner == to.Owner) throw new ArgumentException("A move needs two containers. Within one, use Rearrange.", nameof(to));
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
                if (!from.LetsGo(stack))
                {
                    Note(ref stop, ContainerStop.Kept);
                    continue;
                }
                StackPlace source = new(from.Owner, stack.Id);
                left -= Place(to, stack, Math.Min(left, stack.Quantity), Origin(source), mark ?? MarkOf(source), onto, (id, amount) =>
                {
                    InventoryTransferReceipt receipt = Inventory.TransferFungible(from.Owner, to.Owner, stack.Id, id, amount);
                    movedStacks.Add(new StackMove(stack.Definition, stack.Id, id, amount));
                    if (receipt.FromAfter == 0) Gone(source);
                    return receipt.ToAfter;
                }, ref stop);
            }
            foreach (UniqueInventoryItem item in items)
            {
                if (!from.LetsGo(item))
                {
                    Note(ref stop, ContainerStop.Kept);
                    continue;
                }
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

    /// <summary>
    /// Puts as much of a stack as fits into a container, and returns how much that was. <paramref name="put"/> puts a number
    /// into one of the container's stacks, and returns how many that then holds.
    /// </summary>
    private ulong Place(Container to, InventoryStack stack, ulong quantity, DetailsSource source, Mark mark, InventoryStackId? onto,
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
            if (!joins && (to.IsFull(held.Count, contents) || to.IsLainOn(contents, id))) continue;
            if (joins && (there.Definition != stack.Definition || there.Quantity >= stackLimit || mark != MarkOf(target) || !CanJoin(source, Origin(target)))) continue;

            ulong amount = Math.Min(left, stackLimit - there.Quantity);
            held[id] = new InventoryStack(id, stack.Definition, put(id, amount));
            if (!joins) (made[target], marked[target]) = (source, mark);
            left -= amount;
            if (left == 0) break;
        }
        if (left > 0) Note(ref stop, ContainerStop.Slots);
        return fits - left;
    }

    private bool Place(Container from, Container to, UniqueInventoryItem item, ref ContainerStop stop)
    {
        if (!to.Takes(definitions(item.Definition)))
        {
            Note(ref stop, ContainerStop.NotTaken);
            return false;
        }

        // The edit knows what the item weighs now, also when it was added or given another weight in this same edit.
        _ = Inventory.TryGetItem(item.Entity, out ItemState? state);
        InventoryView contents = Inventory.View(to.Owner);
        if (Room(to, contents, state!.CapacityCosts) == 0)
        {
            Note(ref stop, ContainerStop.Limit);
            return false;
        }
        if (to.IsFull(contents.Stacks.Count, contents))
        {
            Note(ref stop, ContainerStop.Slots);
            return false;
        }
        Inventory.TransferUnique(item.Entity, from.Owner, to.Owner);
        return true;
    }

    /// <summary>How many items with these costs fit under every limit on them, the game's and the Engine's.</summary>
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

    private bool CanJoin(DetailsSource moving, DetailsSource onto) => details is null || details.CanJoin(moving, onto);

    /// <summary>Where the details come from that a stack has now.</summary>
    private DetailsSource Origin(StackPlace stack) => made.TryGetValue(stack, out DetailsSource source) ? source : stack;

    /// <summary>Whose a stack is as this edit has it now.</summary>
    private Mark MarkOf(StackPlace stack) => marked.TryGetValue(stack, out Mark mark) ? mark : marks?.Of(stack) ?? Mark.None;

    private void Gone(StackPlace stack)
    {
        made.Remove(stack);
        marked.Remove(stack);
        gone.Add(stack);
    }

    private void NeedMarks(Mark? mark)
    {
        if (mark is not null && marks is null) throw new ArgumentException("These containers keep no marks.", nameof(mark));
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
