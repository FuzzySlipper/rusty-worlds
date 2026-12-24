using RustyWorlds.Containers;
using static RustyWorlds.Tests.Containers.Shelf;

namespace RustyWorlds.Tests.Containers;

/// <summary>What a game knows about a stack goes where the stack goes.</summary>
public sealed class ItemDetailsTests
{
    private readonly ItemDetails<string> details = new();
    private readonly Shelf shelf;
    private readonly Container chest, pack;

    public ItemDetailsTests()
    {
        shelf = new Shelf(details);
        chest = shelf.Add(1);
        pack = shelf.Add(2);
    }

    [Fact]
    public void A_split_stack_has_its_details_on_both_sides()
    {
        Put(chest, "a", 5, "worn");
        Move(edit => edit.Move(chest, pack, Gold.Id, 2, WhenFull.RefuseAll));
        Assert.Equal(("worn", "worn"), (Of(chest, "a"), Of(pack, "a")));

        Move(edit => edit.Move(chest, pack, Gold.Id, 3, WhenFull.RefuseAll));
        Assert.Equal((null, "worn"), (Of(chest, "a"), Of(pack, "a")));
        Assert.Equal("gold a:5", shelf.Read(pack));
    }

    [Fact]
    public void Stacks_join_only_when_their_details_are_the_same()
    {
        Put(chest, "a", 2, "worn");
        Put(chest, "b", 2, null);
        Put(pack, "c", 1, "worn");
        Put(pack, "d", 1, "new");

        Move(edit => edit.MoveAll(chest, pack, WhenFull.RefuseAll));

        Assert.Equal("gold b:2, gold c:3, gold d:1", shelf.Read(pack));
        Assert.Equal((null, "worn", "new"), (Of(pack, "b"), Of(pack, "c"), Of(pack, "d")));
    }

    [Fact]
    public void Two_containers_can_swap_stacks_of_one_id()
    {
        Put(chest, "a", 2, "worn");
        Put(pack, "a", 3, "new");

        // The chest's stack goes by way of a third container, so each id is free when the other arrives.
        Container table = shelf.Add(3);
        Move(edit =>
        {
            edit.MoveAll(chest, table, WhenFull.RefuseAll);
            edit.MoveAll(pack, chest, WhenFull.RefuseAll);
            edit.MoveAll(table, pack, WhenFull.RefuseAll);
        });

        Assert.Equal(("gold a:3", "gold a:2", ""), (shelf.Read(chest), shelf.Read(pack), shelf.Read(table)));
        Assert.Equal(("new", "worn", null), (Of(chest, "a"), Of(pack, "a"), Of(table, "a")));
    }

    [Fact]
    public void A_refused_edit_leaves_details_where_they_were()
    {
        Put(chest, "a", 2, "worn");
        using ContainerEdit edit = shelf.Containers.Edit();
        edit.MoveAll(chest, pack, WhenFull.RefuseAll);
        edit.Use(pack, Amber.Id, 1);
        Assert.False(edit.Publish());
        Assert.Equal(("worn", null), (Of(chest, "a"), Of(pack, "a")));
    }

    [Fact]
    public void A_change_made_directly_during_an_edit_stops_it_details_and_all()
    {
        Put(chest, "a", 2, "worn");
        using ContainerEdit edit = shelf.Containers.Edit();
        edit.MoveAll(chest, pack, WhenFull.RefuseAll);
        shelf.Put(chest, Amber, "b", 1);

        Assert.Throws<Rusty.Engine.Mechanics.MechanicsException>(() => edit.Publish());
        Assert.Equal(("worn", null), (Of(chest, "a"), Of(pack, "a")));
        Assert.Equal(("amber b:1, gold a:2", ""), (shelf.Read(chest), shelf.Read(pack)));
    }

    [Fact]
    public void Items_stay_put_when_a_game_s_own_details_refuse_to_follow()
    {
        Shelf strict = new(new Stubborn());
        Container from = strict.Add(1), to = strict.Add(2);
        strict.Put(from, Gold, "a", 2);
        using ContainerEdit edit = strict.Containers.Edit();
        edit.MoveAll(from, to, WhenFull.RefuseAll);
        Assert.Throws<NotSupportedException>(() => edit.Publish());
        Assert.Equal(("gold a:2", ""), (strict.Read(from), strict.Read(to)));
    }

    [Fact]
    public void A_stack_used_up_or_destroyed_takes_its_details_with_it()
    {
        Put(chest, "a", 2, "worn");
        Put(pack, "a", 2, "new");
        Move(edit =>
        {
            edit.Use(chest, Gold.Id, 2);
            edit.Empty(pack);
        });
        Assert.Equal((null, null), (Of(chest, "a"), Of(pack, "a")));
    }

    private void Put(Container container, string stack, ulong quantity, string? detail)
    {
        shelf.Put(container, Gold, stack, quantity);
        if (detail is not null) details.Set(new StackPlace(container.Owner, Stack(stack)), detail);
    }

    private string? Of(Container container, string stack) => details.TryGet(new StackPlace(container.Owner, Stack(stack)), out string? detail) ? detail : null;

    private void Move(Action<ContainerEdit> change)
    {
        using ContainerEdit edit = shelf.Containers.Edit();
        change(edit);
        Assert.True(edit.Publish());
    }

    private sealed class Stubborn : IItemDetails
    {
        public bool CanJoin(StackPlace moving, StackPlace onto) => true;
        public void Carry(IReadOnlyList<(StackPlace From, StackPlace To)> made, IReadOnlyCollection<StackPlace> gone) => throw new NotSupportedException();
    }
}
