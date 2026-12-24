using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Tests.Containers;

/// <summary>What a container doesn't let go of, such as what a quest still needs, goes out by no way at all.</summary>
public sealed class KeptTests
{
    private readonly Shelf shelf = new();
    private readonly Pack pack;
    private readonly Container chest;
    private readonly EntityId sword;

    public KeptTests()
    {
        pack = shelf.Add(new Pack(new EntityId(1)));
        chest = shelf.Add(2);
        shelf.Put(pack, Shelf.Gold, "a", 4);
        shelf.Put(pack, Shelf.Gold, "b", 5);
        shelf.Put(pack, Shelf.Amber, "c", 2);
        sword = shelf.PutSword(pack, 40);
        pack.Needed.Add("b");
        pack.Needed.Add("sword");
    }

    /// <summary>Dagger #10830.</summary>
    [Fact]
    public void It_is_neither_moved_nor_used_up_nor_destroyed()
    {
        Refused(edit => edit.MoveStack(pack, chest, Shelf.Stack("b"), 1, WhenFull.RefuseAll).Stop);
        Refused(edit => edit.MoveUnique(pack, chest, sword, WhenFull.RefuseAll).Stop);
        Refused(edit => edit.MoveAll(pack, chest, WhenFull.RefuseAll).Stop);
        Refused(edit => edit.Move(pack, chest, Shelf.Gold.Id, 5, WhenFull.RefuseAll).Stop);
        Refused(edit => edit.UseStack(pack, Shelf.Stack("b"), 1));
        Refused(edit => edit.Use(pack, Shelf.Gold.Id, 5));
        Refused(edit => edit.Empty(pack));
        Assert.Equal("amber c:2, gold a:4, gold b:5, sword 40", shelf.Read(pack));

        void Refused(Func<ContainerEdit, object> way)
        {
            using ContainerEdit edit = shelf.Containers.Edit();
            object came = way(edit);
            if (came is ContainerStop stop) Assert.Equal(ContainerStop.Kept, stop);
            Assert.Equal((ContainerStop.Kept, false), (edit.Refusal, edit.Publish()));
        }
    }

    [Fact]
    public void The_rest_goes_without_it_and_it_goes_once_it_is_let_go()
    {
        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            ContainerMove move = edit.MoveAll(pack, chest, WhenFull.MoveWhatFits);
            Assert.Equal((12UL, 6UL, ContainerStop.Kept, 0), (move.Wanted, move.Moved, move.Stop, move.UniqueItems.Count));
            Assert.True(edit.Publish());
        }
        Assert.Equal("gold b:5, sword 40", shelf.Read(pack));
        pack.Needed.Clear();
        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            Assert.Equal(6UL, edit.MoveAll(pack, chest, WhenFull.RefuseAll).Moved);
            Assert.True(edit.Publish());
        }
        Assert.Equal("", shelf.Read(pack));
    }

    private sealed class Pack(EntityId owner) : Container(owner)
    {
        internal HashSet<string> Needed { get; } = [];
        public override bool LetsGo(InventoryStack stack) => !Needed.Contains(stack.Id.Value);
        public override bool LetsGo(UniqueInventoryItem item) => !Needed.Contains(item.Definition.Value);
    }
}
