using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Tests.Containers;

/// <summary>
/// A role-playing game's pack and wagon, with the rules Rusty Dagger has today: the wagon has a weight limit the game
/// tunes, refuses a move that doesn't fit, takes no transport, and keeps what the game knows about each item.
/// </summary>
public sealed class WagonLikeTests
{
    private static readonly CapacityMetricId Weight = CapacityMetricId.Parse("weight");
    private static readonly ItemClassificationId Transport = ItemClassificationId.Parse("transport");
    private static readonly ItemDefinition Arrow = Stacked("arrow", 1), Ingot = Stacked("ingot", 40);
    private static readonly ItemDefinition Cuirass = Single("cuirass", 200), Horse = Single("horse", 0, Transport);
    private static readonly Dictionary<ItemDefinitionId, ItemDefinition> Kinds = new[] { Arrow, Ingot, Cuirass, Horse }.ToDictionary(item => item.Id);

    private readonly InventoryStore store = new();
    private readonly StackMeaning meanings = new();
    private readonly Dictionary<EntityId, Meaning> uniqueMeanings = [];
    private readonly ItemContainers containers;
    // The player has no limit in this layer, as in Dagger, where the caller checks encumbrance.
    private readonly Container player = new(new EntityId(1));
    private readonly Wagon wagon = new(new EntityId(2)) { Capacity = 300 };

    public WagonLikeTests()
    {
        containers = new ItemContainers(store, id => Kinds[id], meanings);
        store.RegisterInventory(new InventoryState(player.Owner));
        store.RegisterInventory(new InventoryState(wagon.Owner));
    }

    [Fact]
    public void Part_of_a_stack_joins_one_like_it_and_is_kept_apart_from_one_that_is_not()
    {
        Give(player, Arrow, "quiver", 50, new Meaning("steel"));
        Give(wagon, Arrow, "bundle", 10, new Meaning("steel"));
        Give(player, Arrow, "stolen", 5, new Meaning("steel", Stolen: true));

        Assert.True(Transfer(player, wagon, "quiver", 20));
        Assert.True(Transfer(player, wagon, "stolen", 5));

        Assert.Equal([("bundle", 30UL, new Meaning("steel")), ("stolen", 5UL, new Meaning("steel", Stolen: true))], Read(wagon));
        Assert.Equal([("quiver", 30UL, new Meaning("steel"))], Read(player));
    }

    [Fact]
    public void A_load_too_heavy_for_the_wagon_is_refused_whole_until_the_wagon_holds_more()
    {
        Give(player, Ingot, "ingots", 8, new Meaning("iron"));
        ulong revision = store.Revision;

        Assert.False(Transfer(player, wagon, "ingots", 8));
        Assert.Equal(revision, store.Revision);
        Assert.Equal([("ingots", 8UL, new Meaning("iron"))], Read(player));

        wagon.Capacity = 320;
        Assert.True(Transfer(player, wagon, "ingots", 8));
        Assert.Equal([("ingots", 8UL, new Meaning("iron"))], Read(wagon));
        Assert.Empty(Read(player));
    }

    [Fact]
    public void More_than_the_stack_holds_is_refused()
    {
        Give(player, Arrow, "quiver", 3, new Meaning("steel"));
        Assert.False(Transfer(player, wagon, "quiver", 4));
        Assert.Equal([("quiver", 3UL, new Meaning("steel"))], Read(player));
    }

    [Fact]
    public void A_transfer_goes_to_one_stack_and_is_refused_when_that_one_would_overflow()
    {
        wagon.Capacity = 1100;
        Give(wagon, Arrow, "bundle", 999, new Meaning("steel"));
        Give(player, Arrow, "quiver", 2, new Meaning("steel"));
        ulong revision = store.Revision;

        Assert.False(Transfer(player, wagon, "quiver", 2));
        Assert.Equal(revision, store.Revision);
        Assert.Equal([("bundle", 999UL, new Meaning("steel"))], Read(wagon));
        Assert.Equal([("quiver", 2UL, new Meaning("steel"))], Read(player));

        Assert.True(Transfer(player, wagon, "quiver", 1));
        Assert.Equal([("bundle", 1000UL, new Meaning("steel"))], Read(wagon));
    }

    [Theory]
    [InlineData(300, 350, false)]
    [InlineData(300, 300, true)]
    [InlineData(150, 151, false)]
    [InlineData(150, 100, true)]
    public void An_item_made_in_the_same_edit_is_weighed_as_it_was_made(ulong capacity, ulong weight, bool fits)
    {
        wagon.Capacity = capacity;
        Give(player, Arrow, "quiver", 1, new Meaning("steel"));
        EntityId cuirass = new(50);
        ItemState made = new(cuirass, Cuirass, [new(Weight, weight)]);

        using (ContainerEdit edit = containers.Edit())
        {
            edit.Inventory.MaterializeUnique(made, player.Owner);
            Assert.Equal(fits ? ContainerStop.None : ContainerStop.Limit, edit.MoveUnique(player, wagon, cuirass, WhenFull.RefuseAll).Stop);
            if (!fits) Assert.False(edit.Publish());
        }
        Assert.Empty(store.ItemEntities);

        // Moving what fits, it is made all the same, and stays behind if it's too heavy.
        using (ContainerEdit edit = containers.Edit())
        {
            edit.Inventory.MaterializeUnique(made, player.Owner);
            Assert.Equal(fits ? 1UL : 0UL, edit.MoveUnique(player, wagon, cuirass, WhenFull.MoveWhatFits).Moved);
            Assert.True(edit.Publish());
        }
        Assert.Equal(cuirass, Assert.Single(store.View((fits ? wagon : player).Owner).UniqueItems).Entity);
        Assert.Equal(fits ? weight : 0, store.View(wagon.Owner).Capacity.Aggregate(0UL, (total, used) => total + used.Used));
    }

    [Fact]
    public void An_item_made_heavier_in_the_same_edit_is_weighed_as_it_is_now()
    {
        EntityId cuirass = Give(player, Cuirass, 50, new Meaning("iron"));
        using ContainerEdit edit = containers.Edit();
        edit.Inventory.SetCapacityCosts(cuirass, [new(Weight, 350)]);
        ContainerMove move = edit.MoveUnique(player, wagon, cuirass, WhenFull.MoveWhatFits);

        Assert.Equal((0UL, ContainerStop.Limit), (move.Moved, move.Stop));
        Assert.True(edit.Publish());
        Assert.Equal(350UL, store.View(player.Owner).Capacity.Single().Used);
    }

    [Fact]
    public void Transport_does_not_go_in_the_wagon()
    {
        EntityId horse = Give(player, Horse, 50, new Meaning("brown"));
        using ContainerEdit edit = containers.Edit();
        Assert.Equal(ContainerStop.NotTaken, edit.MoveUnique(player, wagon, horse, WhenFull.RefuseAll).Stop);
        Assert.False(edit.Publish());
        Assert.Equal(horse, Assert.Single(store.View(player.Owner).UniqueItems).Entity);
    }

    [Fact]
    public void A_worn_cuirass_comes_back_the_same_item_with_the_same_wear()
    {
        Meaning worn = new("dwarven", Condition: 37);
        EntityId cuirass = Give(player, Cuirass, 50, worn);

        foreach ((Container from, Container to) in new[] { (player, wagon), ((Container)wagon, player) })
        {
            using ContainerEdit edit = containers.Edit();
            edit.MoveUnique(from, to, cuirass, WhenFull.RefuseAll);
            Assert.True(edit.Publish());
            Assert.Equal(cuirass, Assert.Single(store.View(to.Owner).UniqueItems).Entity);
        }
        Assert.Equal(worn, uniqueMeanings[cuirass]);
    }

    [Fact]
    public void The_wagon_comes_back_from_a_save_with_every_item_as_it_was()
    {
        Give(wagon, Arrow, "bundle", 10, new Meaning("steel"));
        Give(wagon, Arrow, "stolen", 5, new Meaning("steel", Stolen: true));
        store.SetCapacityCosts(Give(wagon, Cuirass, 50, new Meaning("dwarven", Condition: 37)), [new(Weight, 150)]);

        // The game's own save: plain values, with the item's lasting number rather than its entity.
        ContainerContents contents = containers.Read(wagon);
        var stacks = contents.Stacks.Select(stack => (Id: stack.Id.Value, Item: stack.Definition.Value, stack.Quantity,
            Meaning: meanings.TryGet(new StackPlace(wagon.Owner, stack.Id), out Meaning? meaning) ? meaning : null)).ToArray();
        var items = contents.UniqueItems.Select(item => (Number: item.Entity.Value, Item: item.Definition.Id.Value,
            Weight: item.CapacityCostOverride?.Single().Units, Meaning: uniqueMeanings[item.Entity])).ToArray();

        // A later run, where the entities have other ids.
        InventoryStore later = new();
        StackMeaning laterMeanings = new();
        ItemContainers restored = new(later, id => Kinds[id], laterMeanings);
        Wagon laterWagon = new(new EntityId(7)) { Capacity = 100 };
        restored.Restore(laterWagon, new ContainerContents(
            [.. stacks.Select(stack => new InventoryStack(InventoryStackId.Parse(stack.Id), ItemDefinitionId.Parse(stack.Item), stack.Quantity))],
            [.. items.Select(item => new ItemState(new EntityId(item.Number + 1000), Kinds[ItemDefinitionId.Parse(item.Item)],
                item.Weight is ulong own ? [new ItemCapacityCost(Weight, own)] : null))]));
        foreach (var stack in stacks) laterMeanings.Set(new StackPlace(laterWagon.Owner, InventoryStackId.Parse(stack.Id)), stack.Meaning!);

        // It is now over a limit that was lowered since: nothing is lost, nothing more goes in, and things still come out.
        Assert.Equal(165UL, later.View(laterWagon.Owner).Capacity.Single().Used);
        Container laterPlayer = new(new EntityId(8));
        later.RegisterInventory(new InventoryState(laterPlayer.Owner));
        later.Grant(laterPlayer.Owner, Arrow, InventoryStackId.Parse("quiver"), 1);
        using (ContainerEdit edit = restored.Edit()) Assert.Equal(ContainerStop.Limit, edit.MoveAll(laterPlayer, laterWagon, WhenFull.RefuseAll).Stop);
        using (ContainerEdit edit = restored.Edit())
        {
            edit.MoveAll(laterWagon, laterPlayer, WhenFull.RefuseAll);
            Assert.True(edit.Publish());
        }
        Assert.True(laterMeanings.TryGet(new StackPlace(laterPlayer.Owner, InventoryStackId.Parse("stolen")), out Meaning? came));
        Assert.Equal(new Meaning("steel", Stolen: true), came);
        Assert.Equal(1050UL, Assert.Single(later.View(laterPlayer.Owner).UniqueItems).Entity.Value);
    }

    /// <summary>Moves part of a stack as Dagger does: to the first stack like it, or a new one, and never to two.</summary>
    private bool Transfer(Container from, Container to, string stack, ulong quantity)
    {
        StackPlace source = new(from.Owner, InventoryStackId.Parse(stack));
        ItemDefinitionId item = store.View(from.Owner).Stacks.Single(held => held.Id == source.Stack).Definition;
        InventoryStackId onto = store.View(to.Owner).Stacks
            .FirstOrDefault(held => held.Definition == item && meanings.CanJoin(source, new StackPlace(to.Owner, held.Id))).Id ?? source.Stack;

        using ContainerEdit edit = containers.Edit();
        edit.MoveStack(from, to, source.Stack, quantity, WhenFull.RefuseAll, onto);
        return edit.Publish();
    }

    private void Give(Container container, ItemDefinition item, string stack, ulong quantity, Meaning meaning)
    {
        store.Grant(container.Owner, item, InventoryStackId.Parse(stack), quantity);
        meanings.Set(new StackPlace(container.Owner, InventoryStackId.Parse(stack)), meaning);
    }

    private EntityId Give(Container container, ItemDefinition item, ulong entity, Meaning meaning)
    {
        store.MaterializeUnique(new ItemState(new EntityId(entity), item), container.Owner);
        uniqueMeanings[new EntityId(entity)] = meaning;
        return new EntityId(entity);
    }

    private (string Stack, ulong Quantity, Meaning? Meaning)[] Read(Container container) => [.. store.View(container.Owner).Stacks
        .Select(stack => (stack.Id.Value, stack.Quantity, meanings.TryGet(new StackPlace(container.Owner, stack.Id), out Meaning? meaning) ? meaning : null))];

    private static ItemDefinition Stacked(string id, ulong weight) =>
        new(ItemDefinitionId.Parse(id), ItemKind.Fungible, 1000, capacityCosts: [new(Weight, weight)]);

    private static ItemDefinition Single(string id, ulong weight, params ItemClassificationId[] classes) =>
        new(ItemDefinitionId.Parse(id), ItemKind.Unique, 1, classes, weight == 0 ? null : [new(Weight, weight)]);

    private sealed record Meaning(string Material, int Condition = 100, bool Stolen = false);

    private sealed class StackMeaning : ItemDetails<Meaning>;

    private sealed class Wagon(EntityId owner) : Container(owner)
    {
        internal ulong Capacity { get; set; }
        public override bool Takes(ItemDefinition item) => !item.Classifications.Contains(Transport);
        public override ulong? Limit(CapacityMetricId measure) => measure == Weight ? Capacity : null;
    }
}
