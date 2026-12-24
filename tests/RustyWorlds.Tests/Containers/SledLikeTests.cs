using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Tests.Containers;

/// <summary>
/// A survival game's pack and sled, with the rules Rusty Wandering has today: 36 numbered slots and a load limit for the
/// pack, a plain count of 400 for the sled, and a move that takes what fits. Every item is a stack.
/// </summary>
public sealed class SledLikeTests
{
    private const ulong PackLoad = 120, SledItems = 400;

    // One item counts one on the sled and one to three in the pack; each container limits only its own measure.
    private static readonly CapacityMetricId Load = CapacityMetricId.Parse("load"), Items = CapacityMetricId.Parse("items");
    private static readonly ItemDefinition Hide = Kind("hide", 1), Ration = Kind("ration", 1), Coat = Kind("coat", 3, stack: 1);
    private static readonly Dictionary<ItemDefinitionId, ItemDefinition> Kinds = new[] { Hide, Ration, Coat }.ToDictionary(item => item.Id);

    private readonly InventoryStore store = new();
    private readonly ItemContainers containers;
    private readonly NumberedPack pack = new(new EntityId(1));
    private readonly Container sled = new(new EntityId(2));

    public SledLikeTests()
    {
        containers = new ItemContainers(store, id => Kinds[id]);
        store.RegisterInventory(new InventoryState(pack.Owner, PackLimits));
        store.RegisterInventory(new InventoryState(sled.Owner, SledLimits));
    }

    private static InventoryCapacityLimit[] PackLimits => [new(Load, PackLoad)];
    private static InventoryCapacityLimit[] SledLimits => [new(Items, SledItems)];

    [Fact]
    public void The_sled_holds_four_hundred_of_one_thing_and_shows_one_count()
    {
        for (int trip = 0; trip < 4; trip++)
        {
            Give(Hide, 9, 99);
            Assert.Equal(99UL, Move(pack, sled, Hide, 99).Moved);
        }
        Give(Hide, 9, 10);

        ContainerMove last = Move(pack, sled, Hide, 10);

        Assert.Equal((10UL, 4UL, ContainerStop.Limit), (last.Wanted, last.Moved, last.Stop));
        Assert.Equal((400UL, 6UL), (Count(sled, Hide), Count(pack, Hide)));
        Assert.Equal(5, store.View(sled.Owner).Stacks.Count);
    }

    [Fact]
    public void Stowing_empties_the_pack_from_the_back_and_the_hotbar_last()
    {
        Give(Hide, 0, 5);
        Give(Hide, 12, 5);
        Give(Hide, 30, 5);

        Move(pack, sled, Hide, 7);
        Assert.Equal([(0, 5UL), (12, 3UL)], Slots(Hide));

        ContainerMove rest = Move(pack, sled, Hide, 50);
        Assert.Equal((8UL, ContainerStop.SourceShort), (rest.Moved, rest.Stop));
        Assert.Empty(Slots(Hide));
    }

    [Fact]
    public void Taking_fills_open_stacks_first_and_then_free_slots()
    {
        Load400(Hide);
        Give(Hide, 20, 90);
        pack.Bound = [0, 2];

        Assert.Equal(20UL, Move(sled, pack, Hide, 20).Moved);
        Assert.Equal([(1, 11UL), (20, 99UL)], Slots(Hide));
        Assert.Equal(380UL, Count(sled, Hide));
    }

    [Fact]
    public void A_hotbar_slot_tied_to_an_action_fills_only_when_no_other_is_free()
    {
        Load400(Hide);
        for (int slot = 0; slot < NumberedPack.Slots36; slot++)
            if (slot is not (0 or 20)) Give(Ration, slot, 1);
        pack.Bound = [0];

        Move(sled, pack, Hide, 5);
        Assert.Equal([(20, 5UL)], Slots(Hide));

        store.Consume(pack.Owner, NumberedPack.Stack(20), 5);
        Give(Ration, 20, 1);
        Move(sled, pack, Hide, 5);
        Assert.Equal([(0, 5UL)], Slots(Hide));
    }

    [Fact]
    public void Taking_stops_at_the_load_the_pack_can_carry()
    {
        for (int coat = 0; coat < 3; coat++) store.Grant(sled.Owner, Coat, InventoryStackId.Parse($"coat.{coat}"), 1);
        Give(Hide, 9, 99);
        Give(Hide, 10, 14);

        ContainerMove taken = Move(sled, pack, Coat, 3);

        Assert.Equal((3UL, 2UL, ContainerStop.Limit), (taken.Wanted, taken.Moved, taken.Stop));
        Assert.Equal((1UL, 2UL), (Count(sled, Coat), Count(pack, Coat)));
        Assert.Equal(119UL, store.View(pack.Owner).Capacity.Single(used => used.Metric == Load).Used);
    }

    [Fact]
    public void Taking_stops_when_every_slot_is_in_use()
    {
        store.Grant(sled.Owner, Coat, InventoryStackId.Parse("coat"), 1);
        for (int slot = 0; slot < NumberedPack.Slots36; slot++) Give(Ration, slot, 1);

        ContainerMove taken = Move(sled, pack, Coat, 1);

        Assert.Equal((0UL, ContainerStop.Slots), (taken.Moved, taken.Stop));
        Assert.Equal(1UL, Count(sled, Coat));
    }

    [Fact]
    public void A_ration_is_eaten_from_the_sled_without_passing_through_the_pack()
    {
        store.Grant(sled.Owner, Ration, InventoryStackId.Parse("food"), 1);
        ulong before = store.View(pack.Owner).InventoryRevision;

        Assert.True(Eat());
        Assert.False(Eat());

        Assert.Equal(0UL, Count(sled, Ration));
        Assert.Equal(before, store.View(pack.Owner).InventoryRevision);

        bool Eat()
        {
            using ContainerEdit edit = containers.Edit();
            edit.Use(sled, Ration.Id, 1);
            return edit.Publish();
        }
    }

    [Fact]
    public void Pack_and_sled_come_back_from_one_save_with_nothing_doubled_or_lost()
    {
        Load400(Hide);
        Move(sled, pack, Hide, 100);
        (ContainerContents Pack, ContainerContents Sled) save = (containers.Read(pack), containers.Read(sled));

        InventoryStore later = new();
        ItemContainers restored = new(later, id => Kinds[id]);
        restored.Restore(pack, save.Pack, PackLimits);
        restored.Restore(sled, save.Sled, SledLimits);

        Assert.Equal(store.View(pack.Owner).Stacks, later.View(pack.Owner).Stacks);
        Assert.Equal(store.View(sled.Owner).Stacks, later.View(sled.Owner).Stacks);
        using ContainerEdit edit = restored.Edit();
        Assert.Equal(20UL, edit.Move(sled, pack, Hide.Id, 300, WhenFull.MoveWhatFits).Moved);
        edit.Publish();
        Assert.Equal((280UL, 120UL), (Count(later, sled, Hide), Count(later, pack, Hide)));
    }

    [Fact]
    public void What_is_found_fills_the_same_slots_as_what_is_taken_from_the_sled()
    {
        Give(Hide, 20, 90);
        pack.Bound = [0, 2];

        using ContainerEdit edit = containers.Edit();
        ContainerAddition found = edit.Add(pack, Hide.Id, 200, WhenFull.MoveWhatFits);
        edit.Publish();

        Assert.Equal((30UL, ContainerStop.Limit), (found.Added, found.Stop));
        Assert.Equal([(1, 21UL), (20, 99UL)], Slots(Hide));
    }

    private ContainerMove Move(Container from, Container to, ItemDefinition item, ulong count)
    {
        using ContainerEdit edit = containers.Edit();
        ContainerMove move = edit.Move(from, to, item.Id, count, WhenFull.MoveWhatFits);
        Assert.True(edit.Publish());
        return move;
    }

    private void Give(ItemDefinition item, int slot, ulong count) => store.Grant(pack.Owner, item, NumberedPack.Stack(slot), count);

    private void Load400(ItemDefinition item)
    {
        for (ulong left = SledItems, stack = 0; left > 0; stack++)
        {
            ulong count = Math.Min(left, item.MaximumQuantity);
            store.Grant(sled.Owner, item, InventoryStackId.Parse($"load.{stack}"), count);
            left -= count;
        }
    }

    private ulong Count(Container container, ItemDefinition item) => Count(store, container, item);

    // Counting needs nothing from Worlds.
    private static ulong Count(InventoryStore store, Container container, ItemDefinition item) =>
        new InventoryComponent(store, container.Owner).TryGetQuantity(item.Id, out ulong count) ? count : 0;

    private (int Slot, ulong Count)[] Slots(ItemDefinition item) => [.. store.View(pack.Owner).Stacks
        .Where(stack => stack.Definition == item.Id).Select(stack => (NumberedPack.SlotOf(stack.Id), stack.Quantity)).OrderBy(slot => slot.Item1)];

    private static ItemDefinition Kind(string id, ulong load, ulong stack = 99) =>
        new(ItemDefinitionId.Parse(id), ItemKind.Fungible, stack, capacityCosts: [new(Load, load), new(Items, 1)]);

    /// <summary>Nine hotbar slots and 27 pack slots in one numbering. What is on the hotbar is spent last.</summary>
    private sealed class NumberedPack : Container
    {
        internal const int Slots36 = 36;
        private const int Hotbar = 9;
        private static readonly InventoryStackId[] All = [.. Enumerable.Range(0, Slots36).Select(slot => InventoryStackId.Parse($"slot.{slot}"))];

        internal NumberedPack(EntityId owner) : base(owner) => Slots = All;

        /// <summary>Hotbar slots tied to an action, which are filled only when no other is free.</summary>
        internal HashSet<int> Bound { get; set; } = [];

        internal static InventoryStackId Stack(int slot) => All[slot];
        internal static int SlotOf(InventoryStackId stack) => Array.IndexOf(All, stack);

        public override IEnumerable<InventoryStackId> FillOrder(InventoryView contents, InventoryStack arriving)
        {
            HashSet<InventoryStackId> used = [.. contents.Stacks.Select(stack => stack.Id)];
            return base.FillOrder(contents, arriving).OrderBy(slot => !used.Contains(slot) && Bound.Contains(SlotOf(slot)));
        }

        public override IEnumerable<InventoryStack> EmptyOrder(InventoryView contents) =>
            contents.Stacks.OrderBy(stack => SlotOf(stack.Id) < Hotbar).ThenByDescending(stack => SlotOf(stack.Id));
    }
}
