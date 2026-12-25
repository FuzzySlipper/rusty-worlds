using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;

namespace RustyWorlds.Tests.Containers;

/// <summary>Whose a stack or an item is goes where it goes, and is forgotten with it.</summary>
public sealed class ItemMarksTests
{
    private static readonly ItemDefinition Apple = new(ItemDefinitionId.Parse("apple"), ItemKind.Fungible, 10), Ring = new(ItemDefinitionId.Parse("ring"), ItemKind.Unique, 1);
    private static readonly Mark Shops = new(Owner.Of("shop")), Stolen = new(Owner.Of("shop"), Leave.No);
    private readonly InventoryStore store = new();
    private readonly ItemMarks marks = new();
    private readonly ItemContainers containers;
    private readonly Container pack = new(new EntityId(1)), chest = new(new EntityId(2));

    public ItemMarksTests()
    {
        containers = new(store, id => id == Apple.Id ? Apple : Ring, null, marks);
        containers.Restore(pack, new([], []));
        containers.Restore(chest, new([], []));
    }

    private void Do(Action<ContainerEdit> what)
    {
        using ContainerEdit edit = containers.Edit();
        what(edit);
        Assert.True(edit.Publish());
    }

    private string In(Container container) => string.Join(", ", store.View(container.Owner).Stacks.Select(stack => $"{stack.Quantity} {Say(marks.Of(new StackPlace(container.Owner, stack.Id)))}")
        .Concat(store.View(container.Owner).UniqueItems.Select(item => $"ring {Say(marks.Of(item.Entity))}")));
    private static string Say(Mark mark) => mark == Mark.None ? "-" : mark.With is Leave with ? $"{mark.Of} {with}" : $"{mark.Of}";

    [Fact]
    public void They_go_along_and_keep_stacks_apart()
    {
        Do(edit =>
        {
            edit.Add(chest, Apple.Id, 4, WhenFull.RefuseAll);
            edit.Add(chest, Apple.Id, 3, WhenFull.RefuseAll, mark: Shops);
            edit.Add(chest, Apple.Id, 2, WhenFull.RefuseAll, mark: Shops);
        });
        Assert.Equal("4 -, 5 shop", In(chest));
        Do(edit => edit.Move(chest, pack, Apple.Id, 6, WhenFull.RefuseAll));
        Assert.Equal(("3 shop", "4 -, 2 shop"), (In(chest), In(pack)));
        Do(edit => edit.MoveAll(pack, chest, WhenFull.RefuseAll));
        Assert.Equal(("4 -, 5 shop", ""), (In(chest), In(pack)));
    }

    [Fact]
    public void A_move_may_say_how_it_arrives()
    {
        Do(edit => edit.Add(chest, Apple.Id, 4, WhenFull.RefuseAll));
        InventoryStackId stack = store.View(chest.Owner).Stacks[0].Id;
        Do(edit =>
        {
            edit.MoveStack(chest, pack, stack, 1, WhenFull.RefuseAll, mark: Stolen);
            edit.MoveStack(chest, pack, stack, 1, WhenFull.RefuseAll);
            edit.MoveStack(chest, pack, stack, 1, WhenFull.RefuseAll, mark: Stolen);
        });
        Assert.Equal(("1 -", "2 shop No, 1 -"), (In(chest), In(pack)));
    }

    [Fact]
    public void An_item_of_its_own_has_one_too_until_it_is_destroyed()
    {
        EntityId ring = new(50);
        Do(edit =>
        {
            edit.Inventory.MaterializeUnique(new ItemState(ring, Ring), chest.Owner);
            edit.SetMark(ring, Shops);
        });
        Do(edit => edit.MoveUnique(chest, pack, ring, WhenFull.RefuseAll, Stolen));
        Assert.Equal("ring shop No", In(pack));
        Do(edit => edit.MoveUnique(pack, chest, ring, WhenFull.RefuseAll));
        Assert.Equal("ring shop No", In(chest));
        Do(edit => edit.Empty(chest));
        Assert.Equal(Mark.None, marks.Of(ring));
    }

    [Fact]
    public void It_is_said_anew_of_what_is_there_and_of_nothing_else()
    {
        Do(edit => edit.Add(chest, Apple.Id, 4, WhenFull.RefuseAll, mark: Stolen));
        InventoryStackId stack = store.View(chest.Owner).Stacks[0].Id;
        Do(edit => Assert.True(edit.SetMark(chest, stack, Mark.None)));
        Assert.Equal("4 -", In(chest));
        using ContainerEdit edit = containers.Edit();
        Assert.False(edit.SetMark(pack, stack, Shops));
        Assert.Equal((ContainerStop.SourceShort, false), (edit.Refusal, edit.Publish()));
    }

    /// <summary>A stack's name is given again. Whose the old one was says nothing about the new one.</summary>
    [Fact]
    public void What_has_gone_leaves_none_behind()
    {
        Do(edit => edit.Add(chest, Apple.Id, 4, WhenFull.RefuseAll, mark: Stolen));
        Do(edit => edit.Use(chest, Apple.Id, 4));
        Do(edit => edit.Add(chest, Apple.Id, 1, WhenFull.RefuseAll));
        Assert.Equal("1 -", In(chest));
        Do(edit => edit.Add(chest, Apple.Id, 1, WhenFull.RefuseAll, mark: Stolen));
        containers.Retire(chest);
        containers.Restore(chest, new([new(InventoryStackId.Parse("stack.1"), Apple.Id, 1), new(InventoryStackId.Parse("stack.2"), Apple.Id, 1)], []));
        Assert.Equal("1 -, 1 -", In(chest));
    }

    [Fact]
    public void An_edit_that_is_refused_changes_none()
    {
        Do(edit => edit.Add(chest, Apple.Id, 4, WhenFull.RefuseAll));
        InventoryStackId stack = store.View(chest.Owner).Stacks[0].Id;
        using ContainerEdit edit = containers.Edit();
        edit.SetMark(chest, stack, Stolen);
        edit.Use(chest, Apple.Id, 5);
        Assert.False(edit.Publish());
        Assert.Equal("4 -", In(chest));
    }

    [Fact]
    public void Containers_without_marks_take_none()
    {
        ItemContainers plain = new(new InventoryStore(), _ => Apple);
        plain.Restore(pack, new([], []));
        using ContainerEdit edit = plain.Edit();
        Assert.Throws<ArgumentException>(() => edit.Add(pack, Apple.Id, 1, WhenFull.RefuseAll, mark: Shops));
        Assert.Throws<ArgumentException>(() => edit.SetMark(new EntityId(7), Shops));
        Assert.Equal(1UL, edit.Add(pack, Apple.Id, 1, WhenFull.RefuseAll).Added);
    }

    [Fact]
    public void An_owner_is_somebody_or_a_group_or_nobody()
    {
        Assert.True(Owner.Nobody.IsNobody);
        Assert.Equal((new ActorId(3), null, false), (Owner.Of(new ActorId(3)).Person, Owner.Of(new ActorId(3)).Group, Owner.Of(new ActorId(3)).IsNobody));
        Assert.NotEqual(Owner.Of("shop"), Owner.Of("town"));
        Assert.Throws<ArgumentException>(() => Owner.Of(" "));
        marks.Set(new EntityId(9), new Mark(Owner.Nobody, Leave.Found));
        Assert.Equal(Mark.None, marks.Of(new EntityId(9)));
    }
}
