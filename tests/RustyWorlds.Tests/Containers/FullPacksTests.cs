using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using static RustyWorlds.Tests.Containers.Shelf;

namespace RustyWorlds.Tests.Containers;

/// <summary>What the Engine's one edit can do for two packs that are both full.</summary>
public sealed class FullPacksTests
{
    [Fact]
    public void One_after_the_other_the_first_transfer_is_refused()
    {
        Shelf shelf = new();
        Container one = shelf.Add(1, weight: 10), other = shelf.Add(2, weight: 10);
        shelf.Put(one, Gold, "a", 10);
        shelf.Put(other, Amber, "b", 10);
        using InventoryEdit edit = shelf.Store.Prepare();
        Assert.Equal(MechanicsRefusal.Capacity, Assert.Throws<MechanicsException>(() => edit.TransferFungible(one.Owner, other.Owner, Stack("a"), 10)).Reason);
    }

    [Fact]
    public void Both_leave_and_then_both_arrive_in_one_edit()
    {
        Shelf shelf = new();
        Container one = shelf.Add(1, weight: 30), other = shelf.Add(2, weight: 30);
        shelf.Put(one, Gold, "a", 10);
        shelf.Put(other, Amber, "b", 10);
        EntityId his = shelf.PutSword(one, 40), hers = shelf.PutSword(other, 41);
        ItemState was = shelf.Store.TryGetItem(his, out ItemState? a) ? a! : null!, its = shelf.Store.TryGetItem(hers, out ItemState? b) ? b! : null!;

        using InventoryEdit edit = shelf.Store.Prepare();
        edit.Consume(one.Owner, Stack("a"), 10);
        edit.DestroyUnique(his);
        edit.Consume(other.Owner, Stack("b"), 10);
        edit.DestroyUnique(hers);
        edit.Grant(other.Owner, Gold, Stack("a"), 10);
        edit.MaterializeUnique(was, other.Owner);
        edit.Grant(one.Owner, Amber, Stack("b"), 10);
        edit.MaterializeUnique(its, one.Owner);
        Assert.Equal(("gold a:10, sword 40", "amber b:10, sword 41"), (shelf.Read(one), shelf.Read(other)));
        edit.Publish();
        Assert.Equal(("amber b:10, sword 41", "gold a:10, sword 40"), (shelf.Read(one), shelf.Read(other)));
    }
}
