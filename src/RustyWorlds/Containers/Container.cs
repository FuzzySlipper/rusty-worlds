using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>
/// One inventory owner that items move into and out of: a pack, corpse, chest, wagon, sled or store. The items are in the
/// Engine's <see cref="InventoryStore"/>, where the game registers the owner; this says how they go in and come out.
/// Used as it is, a container takes anything, up to the capacity limits its owner was registered with. A game derives
/// from it to change one part.
/// </summary>
public class Container(EntityId owner)
{
    public EntityId Owner { get; } = owner;

    /// <summary>
    /// The only stacks this container may hold, in the order they fill, or null for as many as arrive. Unique items take
    /// no slot; limit them with a measure. Where things lie in places (<see cref="Handling.HoldsThings.Layout"/>) each of them
    /// takes one like a stack does, and when the slots are full nothing more goes in.
    /// </summary>
    public IReadOnlyList<InventoryStackId>? Slots { get; init; }

    /// <summary>
    /// What this is the inside of, or who carries it, for the histories of what is followed (<see cref="Histories"/>). Where a thing or a
    /// person holds it (<see cref="Handling.HoldsThings"/>) it is known without being said.
    /// </summary>
    public Handling.Holder? Holder { get; set; }

    /// <summary>What shows it in places, in which a unique item takes a slot too, or null for a container by itself.</summary>
    internal Handling.HoldsThings? ShownBy { get; set; }

    /// <summary>Whether a unique item lies in one of the slots.</summary>
    internal bool IsLainOn(InventoryView contents, InventoryStackId slot)
    {
        if (Slots is null || contents.UniqueItems.Count == 0 || ShownBy?.Layout is not { } layout) return false;
        foreach (UniqueInventoryItem item in contents.UniqueItems) if (layout.PlaceOf(item.Entity) is >= 0 and int at && at < Slots.Count && Slots[at] == slot) return true;
        return false;
    }

    /// <summary>Whether every slot is taken, by so many stacks and so many unique items that need one.</summary>
    internal bool IsFull(int stacks, int items) => Slots is not null && ShownBy?.Layout is not null && stacks + items >= Slots.Count;

    /// <summary>
    /// Whether what somebody wears of what is in here (<see cref="Handling.Wearing"/>) lies apart from the rest. It weighs as much as
    /// before, but takes none of the places and is shown after them. And it comes off by itself when it leaves, whichever way it goes, so a
    /// coat can be sold off one's back or taken off a body. Left out, it lies among the rest and has to be taken off before it goes
    /// anywhere (<see cref="ContainerStop.Equipped"/>).
    /// </summary>
    public bool WearsApart { get; init; }

    /// <summary>
    /// Whether a light that comes in here goes on burning (<see cref="Handling.Lights"/>), as where somebody has set it down. In a
    /// pack or a chest it goes out.
    /// </summary>
    public bool KeepsLit { get; init; }

    /// <summary>Whether this kind of item may go in at all.</summary>
    public virtual bool Takes(ItemDefinition item) => true;

    /// <summary>
    /// Whether some of a stack may go out, whichever way: to another container, used up or destroyed. A game says no for what
    /// a quest still needs. It stops only what goes through a <see cref="ContainerEdit"/>.
    /// </summary>
    public virtual bool LetsGo(InventoryStack stack) => true;

    /// <summary>The same for a unique item.</summary>
    public virtual bool LetsGo(UniqueInventoryItem item) => true;

    /// <summary>
    /// The most this container may hold of one measure, such as weight, or null for no limit. It is asked at every move,
    /// so it can change with the game, and it only stops items going in: a container already over it keeps what it has.
    /// A limit the owner was registered with in the Engine holds as well.
    /// </summary>
    public virtual ulong? Limit(CapacityMetricId measure) => null;

    /// <summary>The most of an item one stack may hold here. The item's own maximum holds as well.</summary>
    public virtual ulong StackLimit(ItemDefinition item) => item.MaximumQuantity;

    /// <summary>
    /// The stacks an arriving stack is offered to, in order, until all of it has a place. A stack that is full, holds
    /// something else, may not be joined or isn't one of <see cref="Slots"/> is passed over, and an unused id becomes a new
    /// stack. Unless a game says otherwise, stacks of the same kind fill up first. New items arrive as a stack of all of
    /// them, with an id that nothing in here has.
    /// </summary>
    public virtual IEnumerable<InventoryStackId> FillOrder(InventoryView contents, InventoryStack arriving)
    {
        Dictionary<InventoryStackId, ItemDefinitionId> held = contents.Stacks.ToDictionary(stack => stack.Id, stack => stack.Definition);
        IEnumerable<InventoryStackId> places = Slots ?? contents.Stacks.Select(stack => stack.Id);
        foreach (InventoryStackId place in places)
            if (held.TryGetValue(place, out ItemDefinitionId? kind) && kind == arriving.Definition) yield return place;

        if (Slots is not null)
        {
            foreach (InventoryStackId slot in Slots)
                if (!held.ContainsKey(slot) && !IsLainOn(contents, slot)) yield return slot;
            yield break;
        }

        // A stack keeps its id where it can. Numbered ids are used again once free, so they don't grow as items travel.
        if (!held.ContainsKey(arriving.Id)) yield return arriving.Id;
        foreach (InventoryStackId unused in NumberedStacks())
            if (!held.ContainsKey(unused) && unused != arriving.Id) yield return unused;
    }

    /// <summary>The ids a stack gets when it brings none of its own, or that one is taken.</summary>
    internal static IEnumerable<InventoryStackId> NumberedStacks()
    {
        for (int number = 1; ; number++) yield return InventoryStackId.Parse($"stack.{number}");
    }

    /// <summary>This container's stacks in the order they give items up.</summary>
    public virtual IEnumerable<InventoryStack> EmptyOrder(InventoryView contents) => contents.Stacks;
}
