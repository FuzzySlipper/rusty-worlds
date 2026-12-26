using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;

namespace RustyWorlds.Tests.Containers;

/// <summary>Order within one container: what docs/screens.md says of places, piles and changing places.</summary>
public sealed class RearrangeTests
{
    private static readonly InventoryStackId A = Shelf.Stack("a"), B = Shelf.Stack("b"), C = Shelf.Stack("c");
    private readonly ItemDetails<string> makers = new();
    private readonly Shelf shelf;

    public RearrangeTests() => shelf = new(makers);

    /// <summary>Two piles of the same change places when nobody wants them joined, and each stays as large as it was.</summary>
    [Fact]
    public void Two_piles_of_the_same_change_places_without_joining()
    {
        Container pack = shelf.Add(1, null, A, B);
        shelf.Put(pack, Shelf.Gold, "a", 2);
        shelf.Put(pack, Shelf.Gold, "b", 3);
        using ContainerEdit edit = shelf.Containers.Edit();
        Assert.Equal(2, edit.Rearrange(pack, A, B, 2, joins: false).Stacks.Count);
        Assert.True(edit.Publish());
        Assert.Equal("gold a:3, gold b:2", shelf.Read(pack));
    }

    private ContainerMove Do(Container of, InventoryStackId from, InventoryStackId to, ulong many, bool swaps = true)
    {
        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerMove move = edit.Rearrange(of, from, to, many, swaps);
        Assert.Equal(move.Moved > 0, edit.Publish());
        return move;
    }

    [Theory]
    // Into a free place, all of it, one that was alone, or some.
    [InlineData(5, 0, 5, "gold b:5")]
    [InlineData(1, 0, 1, "gold b:1")]
    [InlineData(5, 0, 2, "gold a:3, gold b:2")]
    // Onto the same, as many as fit.
    [InlineData(3, 4, 3, "gold b:7")]
    [InlineData(3, 4, 2, "gold a:1, gold b:6")]
    [InlineData(5, 8, 5, "gold a:3, gold b:10")]
    // Onto a full one of the same: all of it changes places, and some of it stays.
    [InlineData(5, 10, 5, "gold a:10, gold b:5")]
    [InlineData(5, 10, 2, "gold a:5, gold b:10")]
    public void Piles_move_join_and_divide(int from, int to, int many, string then)
    {
        Container pack = shelf.Add(1, null, A, B);
        shelf.Put(pack, Shelf.Gold, "a", (ulong)from);
        if (to > 0) shelf.Put(pack, Shelf.Gold, "b", (ulong)to);
        Do(pack, A, B, (ulong)many);
        Assert.Equal(then, shelf.Read(pack));
    }

    [Fact]
    public void Two_different_things_change_places_with_all_that_is_known_of_them()
    {
        Container pack = shelf.Add(1, null, A, B);
        shelf.Put(pack, Shelf.Gold, "a", 1);
        shelf.Put(pack, Shelf.Iron, "b", 4);
        makers.Set(new(pack.Owner, A), "Mara");
        Assert.Equal(2, Do(pack, A, B, 1).Stacks.Count);
        Assert.Equal("iron a:4, gold b:1", string.Join(", ", shelf.Read(pack).Split(", ").Order().Reverse()));
        Assert.True(makers.TryGet(new(pack.Owner, B), out string? by));
        Assert.Equal(("Mara", false), (by, makers.TryGet(new(pack.Owner, A), out _)));
        // Some of a pile can't change places with anything, and whoever only wants to join them says so.
        Assert.Equal((0ul, ContainerStop.Slots), (Do(pack, A, B, 2).Moved, Do(pack, A, B, 4, swaps: false).Stop));
    }

    [Fact]
    public void What_is_known_goes_along_and_keeps_piles_apart()
    {
        Container pack = shelf.Add(1, null, A, B, C);
        shelf.Put(pack, Shelf.Gold, "a", 4);
        shelf.Put(pack, Shelf.Gold, "b", 3);
        makers.Set(new(pack.Owner, A), "Mara");
        Do(pack, A, C, 1);
        Assert.Equal(("Mara", 1), (makers.TryGet(new(pack.Owner, C), out string? by) ? by : null, Do(pack, C, A, 1).Stacks.Count));
        Assert.Equal("gold a:4, gold b:3", shelf.Read(pack));
        // They can't join, so they change places.
        Do(pack, A, B, 4);
        Assert.Equal(("gold a:3, gold b:4", false), (shelf.Read(pack), makers.TryGet(new(pack.Owner, A), out _)));
    }

    [Fact]
    public void Whose_it_is_goes_along_too()
    {
        ItemMarks marks = new();
        InventoryStore store = new();
        ItemContainers containers = new(store, _ => Shelf.Gold, null, marks);
        Container pack = new(new EntityId(1)) { Slots = [A, B] };
        containers.Restore(pack, new([new(A, Shelf.Gold.Id, 4), new(B, Shelf.Gold.Id, 2)], []));
        Mark shops = new(Owner.Of("shop"));
        marks.Set(new StackPlace(pack.Owner, A), shops);
        using ContainerEdit edit = containers.Edit();
        edit.Rearrange(pack, A, B, 4);
        Assert.True(edit.Publish());
        Assert.Equal((Mark.None, shops), (marks.Of(new StackPlace(pack.Owner, A)), marks.Of(new StackPlace(pack.Owner, B))));
    }

    [Fact]
    public void Several_in_one_edit_come_to_the_same_as_one_by_one()
    {
        Container pack = shelf.Add(1, null, A, B, C);
        shelf.Put(pack, Shelf.Gold, "a", 4);
        shelf.Put(pack, Shelf.Iron, "b", 3);
        makers.Set(new(pack.Owner, A), "Mara");
        makers.Set(new(pack.Owner, B), "Tom");
        using ContainerEdit edit = shelf.Containers.Edit();
        edit.Rearrange(pack, A, B, 4);
        edit.Rearrange(pack, A, C, 3);
        edit.Rearrange(pack, B, A, 4);
        Assert.True(edit.Publish());
        Assert.Equal("gold a:4, iron c:3", shelf.Read(pack));
        Assert.Equal(("Mara", false, "Tom"), (makers.TryGet(new(pack.Owner, A), out string? one) ? one : null, makers.TryGet(new(pack.Owner, B), out _), makers.TryGet(new(pack.Owner, C), out string? other) ? other : null));
    }

    /// <summary>What has to stay in the pack may still lie somewhere else in it.</summary>
    [Fact]
    public void Nothing_leaves_so_nobody_is_asked_to_let_go()
    {
        Container pack = shelf.Add(new Keeps(new EntityId(1)) { Slots = [A, B] });
        shelf.Put(pack, Shelf.Gold, "a", 4);
        Assert.Equal(4ul, Do(pack, A, B, 4).Moved);
    }

    [Fact]
    public void What_is_not_there_or_has_no_place_changes_nothing()
    {
        Container pack = shelf.Add(1, null, A, B);
        shelf.Put(pack, Shelf.Gold, "a", 4);
        Assert.Equal(ContainerStop.SourceShort, Do(pack, A, B, 5).Stop);
        Assert.Equal(ContainerStop.SourceShort, Do(pack, B, A, 1).Stop);
        Assert.Equal(ContainerStop.Slots, Do(pack, A, C, 4).Stop);
        Assert.Equal("gold a:4", shelf.Read(pack));
    }

    private sealed class Keeps(EntityId owner) : Container(owner)
    {
        public override bool LetsGo(InventoryStack stack) => false;
    }
}
