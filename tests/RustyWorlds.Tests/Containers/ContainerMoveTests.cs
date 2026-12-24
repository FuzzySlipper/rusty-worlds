using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using static RustyWorlds.Tests.Containers.Shelf;

namespace RustyWorlds.Tests.Containers;

/// <summary>What one edit does to the containers in it, whole or not at all.</summary>
public sealed class ContainerMoveTests
{
    [Fact]
    public void A_move_changes_both_sides_together_and_only_when_published()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2);
        shelf.Put(chest, Gold, "a", 8);

        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerMove move = edit.Move(chest, pack, Gold.Id, 3, WhenFull.RefuseAll);
        Assert.Equal(("gold a:8", ""), (shelf.Read(chest), shelf.Read(pack)));

        Assert.True(edit.Publish());
        Assert.Equal(("gold a:5", "gold a:3"), (shelf.Read(chest), shelf.Read(pack)));
        Assert.Equal((3UL, ContainerStop.None), (move.Moved, move.Stop));
        Assert.Equal([new StackMove(Gold.Id, Stack("a"), Stack("a"), 3)], move.Stacks);
    }

    [Fact]
    public void An_edit_that_is_dropped_changes_nothing()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2);
        shelf.Put(chest, Gold, "a", 8);
        ulong revision = shelf.Store.Revision;

        using (ContainerEdit edit = shelf.Containers.Edit()) edit.MoveAll(chest, pack, WhenFull.RefuseAll);

        Assert.Equal(revision, shelf.Store.Revision);
        Assert.Equal("gold a:8", shelf.Read(chest));
    }

    [Theory]
    [InlineData(WhenFull.RefuseAll, 0, "gold a:8", "amber b:6")]
    [InlineData(WhenFull.MoveWhatFits, 4, "gold a:4", "amber b:6, gold a:4")]
    public void The_game_chooses_what_happens_when_not_everything_fits(WhenFull rule, ulong moved, string left, string arrived)
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2, weight: 10);
        shelf.Put(chest, Gold, "a", 8);
        shelf.Put(pack, Amber, "b", 6);

        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerMove move = edit.Move(chest, pack, Gold.Id, 8, rule);

        Assert.Equal(rule == WhenFull.MoveWhatFits, edit.Publish());
        Assert.Equal((8UL, moved, ContainerStop.Limit), (move.Wanted, move.Moved, move.Stop));
        Assert.Equal((left, arrived), (shelf.Read(chest), shelf.Read(pack)));
    }

    [Theory]
    [InlineData(WhenFull.RefuseAll, 0)]
    [InlineData(WhenFull.MoveWhatFits, 8)]
    public void Asking_for_more_than_there_is_follows_the_same_rule(WhenFull rule, ulong moved)
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2);
        shelf.Put(chest, Gold, "a", 8);

        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerMove move = edit.Move(chest, pack, Gold.Id, 20, rule);

        Assert.Equal((moved, ContainerStop.SourceShort), (move.Moved, move.Stop));
        Assert.Equal(moved > 0, edit.Publish());
    }

    [Fact]
    public void A_move_takes_from_several_stacks_and_fills_several()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2, null, Stack("s1"), Stack("s2"), Stack("s3"));
        shelf.Put(chest, Gold, "a", 9);
        shelf.Put(chest, Gold, "b", 9);
        shelf.Put(pack, Amber, "s1", 1);
        shelf.Put(pack, Gold, "s3", 7);

        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerMove move = edit.Move(chest, pack, Gold.Id, 15, WhenFull.MoveWhatFits);
        edit.Publish();

        // The stack already there fills first, then the empty slot, which the last of them then share.
        Assert.Equal("gold b:5", shelf.Read(chest));
        Assert.Equal("amber s1:1, gold s2:10, gold s3:10", shelf.Read(pack));
        Assert.Equal((13UL, ContainerStop.Slots), (move.Moved, move.Stop));
    }

    [Fact]
    public void Moving_everything_leaves_only_what_does_not_fit()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2, weight: 14);
        shelf.Put(chest, Amber, "a", 2);
        shelf.Put(chest, Iron, "b", 3);
        shelf.Put(chest, Gold, "c", 1);
        shelf.PutSword(chest, 40);

        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerMove move = edit.MoveAll(chest, pack, WhenFull.MoveWhatFits);
        edit.Publish();

        Assert.Equal(("iron b:1, sword 40", "amber a:2, gold c:1, iron b:2"), (shelf.Read(chest), shelf.Read(pack)));
        Assert.Equal((7UL, 5UL, ContainerStop.Limit), (move.Wanted, move.Moved, move.Stop));
    }

    [Fact]
    public void A_stack_dragged_onto_another_goes_there_or_nowhere()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2, null, Stack("s1"), Stack("s2"), Stack("s3"));
        shelf.Put(chest, Gold, "a", 9);
        shelf.Put(pack, Gold, "s2", 6);
        shelf.Put(pack, Amber, "s3", 1);

        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            Assert.Equal(ContainerStop.Slots, edit.MoveStack(chest, pack, Stack("a"), 1, WhenFull.MoveWhatFits, Stack("s3")).Stop);
            Assert.Equal(4UL, edit.MoveStack(chest, pack, Stack("a"), 9, WhenFull.MoveWhatFits, Stack("s2")).Moved);
            edit.Publish();
        }
        Assert.Equal(("gold a:5", "amber s3:1, gold s2:10"), (shelf.Read(chest), shelf.Read(pack)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_stack_is_made_outside_the_slots(bool named)
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1);
        Container pack = shelf.Add(new Overreaching(new EntityId(2)) { Slots = [Stack("s1"), Stack("s2")] });
        shelf.Put(chest, Gold, "a", 3);
        shelf.Put(pack, Amber, "s1", 1);
        shelf.Put(pack, Amber, "s2", 1);

        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            ContainerMove move = edit.MoveStack(chest, pack, Stack("a"), 3, WhenFull.MoveWhatFits, named ? Stack("s3") : null);
            Assert.Equal((0UL, ContainerStop.Slots), (move.Moved, move.Stop));
            Assert.True(edit.Publish());
        }
        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            edit.MoveStack(chest, pack, Stack("a"), 3, WhenFull.RefuseAll, named ? Stack("s3") : null);
            Assert.False(edit.Publish());
        }
        Assert.Equal(("gold a:3", "amber s1:1, amber s2:1"), (shelf.Read(chest), shelf.Read(pack)));
    }

    [Fact]
    public void A_stack_whose_id_is_taken_gets_a_short_one_of_its_own()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2);
        shelf.Put(chest, Gold, "a", 4);
        shelf.Put(pack, Amber, "a", 1);

        MoveAll(shelf, chest, pack);
        Assert.Equal("amber a:1, gold stack.1:4", shelf.Read(pack));
        MoveAll(shelf, pack, chest);
        Assert.Equal("amber a:1, gold stack.1:4", shelf.Read(chest));
    }

    [Fact]
    public void Two_unique_items_of_one_kind_stay_the_entities_they_were()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2);
        shelf.PutSword(chest, 40);
        EntityId second = shelf.PutSword(chest, 41);

        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerMove move = edit.MoveUnique(chest, pack, second, WhenFull.RefuseAll);
        edit.Publish();

        Assert.Equal(("sword 40", "sword 41"), (shelf.Read(chest), shelf.Read(pack)));
        Assert.Equal(second, Assert.Single(move.UniqueItems).Entity);
    }

    [Fact]
    public void A_unique_item_is_weighed_by_its_own_cost()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2, weight: 10);
        EntityId heavy = shelf.PutSword(chest, 40), light = shelf.PutSword(chest, 41);
        shelf.Store.SetCapacityCosts(light, [new(Weight, 3)]);

        using ContainerEdit edit = shelf.Containers.Edit();
        Assert.Equal(ContainerStop.Limit, edit.MoveUnique(chest, pack, heavy, WhenFull.MoveWhatFits).Stop);
        Assert.Equal(1UL, edit.MoveUnique(chest, pack, light, WhenFull.MoveWhatFits).Moved);
        edit.Publish();
        Assert.Equal("sword 41", shelf.Read(pack));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_item_made_too_heavy_for_an_Engine_limit_in_the_same_edit_stays_behind(bool added)
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2, weight: 30);
        shelf.Put(chest, Gold, "a", 2);
        EntityId sword = added ? new EntityId(40) : shelf.PutSword(chest, 40);

        using ContainerEdit edit = shelf.Containers.Edit();
        if (added) edit.Inventory.MaterializeUnique(new ItemState(sword, Sword, [new(Weight, 35)]), chest.Owner);
        else edit.Inventory.SetCapacityCosts(sword, [new(Weight, 35)]);
        ContainerMove move = edit.MoveAll(chest, pack, WhenFull.MoveWhatFits);

        Assert.Equal((2UL, ContainerStop.Limit), (move.Moved, move.Stop));
        Assert.True(edit.Publish());
        Assert.Equal(("sword 40", "gold a:2"), (shelf.Read(chest), shelf.Read(pack)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_item_made_light_enough_for_an_Engine_limit_in_the_same_edit_goes_in(bool added)
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2, weight: 10);
        EntityId sword = added ? new EntityId(40) : shelf.PutSword(chest, 40);

        using ContainerEdit edit = shelf.Containers.Edit();
        if (added) edit.Inventory.MaterializeUnique(new ItemState(sword, Sword, [new(Weight, 10)]), chest.Owner);
        else edit.Inventory.SetCapacityCosts(sword, [new(Weight, 10)]);

        Assert.Equal(1UL, edit.MoveUnique(chest, pack, sword, WhenFull.RefuseAll).Moved);
        Assert.True(edit.Publish());
        Assert.Equal(("", "sword 40"), (shelf.Read(chest), shelf.Read(pack)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unequipping_happens_with_the_move_or_not_at_all(bool full)
    {
        Shelf shelf = new();
        Container actor = shelf.Add(1), corpse = shelf.Add(2, weight: full ? 21UL : 22UL);
        EntityId sword = shelf.PutSword(actor, 40);
        shelf.Put(actor, Gold, "a", 2);
        shelf.Store.RegisterEquipment(new EquipmentState(actor.Owner));
        shelf.Store.Equip(actor.Owner, sword, [new EquipmentSlotDefinition(EquipmentSlotId.Parse("hand"), [ItemClassificationId.Parse("blade")])]);

        using ContainerEdit edit = shelf.Containers.Edit();
        edit.Inventory.Unequip(actor.Owner, sword);
        edit.MoveAll(actor, corpse, WhenFull.RefuseAll);

        Assert.Equal(!full, edit.Publish());
        Assert.True(shelf.Store.TryGetEquipment(actor.Owner, out EquipmentState? worn));
        Assert.Equal(full, worn!.ContainsItem(sword));
        Assert.Equal(full ? ("gold a:2, sword 40", "") : ("", "gold a:2, sword 40"), (shelf.Read(actor), shelf.Read(corpse)));
    }

    [Fact]
    public void An_item_still_equipped_refuses_the_whole_edit()
    {
        Shelf shelf = new();
        Container actor = shelf.Add(1), corpse = shelf.Add(2);
        EntityId sword = shelf.PutSword(actor, 40);
        shelf.Put(actor, Gold, "a", 2);
        shelf.Store.RegisterEquipment(new EquipmentState(actor.Owner));
        shelf.Store.Equip(actor.Owner, sword, [new EquipmentSlotDefinition(EquipmentSlotId.Parse("hand"), [ItemClassificationId.Parse("blade")])]);

        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerMove move = edit.MoveAll(actor, corpse, WhenFull.MoveWhatFits);
        Assert.Equal((0UL, ContainerStop.Equipped), (move.Moved, move.Stop));
        Assert.False(edit.Publish());
        Assert.Equal(("gold a:2, sword 40", ""), (shelf.Read(actor), shelf.Read(corpse)));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(4, false)]
    public void A_payment_goes_through_with_the_move_or_not_at_all(ulong purse, bool paid)
    {
        Shelf shelf = new();
        Container shop = shelf.Add(1), pack = shelf.Add(2);
        shelf.Put(shop, Iron, "a", 3);
        shelf.Put(pack, Gold, "purse", purse);

        using ContainerEdit edit = shelf.Containers.Edit();
        edit.Move(shop, pack, Iron.Id, 1, WhenFull.RefuseAll);
        edit.Use(pack, Gold.Id, 5);

        Assert.Equal(paid, edit.Publish());
        Assert.Equal(paid ? ("iron a:2", "iron a:1") : ("iron a:3", "gold purse:4"), (shelf.Read(shop), shelf.Read(pack)));
    }

    [Fact]
    public void A_payment_is_not_taken_for_a_move_that_was_refused()
    {
        Shelf shelf = new();
        Container shop = shelf.Add(1), pack = shelf.Add(2, weight: 11);
        shelf.Put(shop, Iron, "a", 3);
        shelf.Put(pack, Gold, "purse", 10);

        using ContainerEdit edit = shelf.Containers.Edit();
        edit.Move(shop, pack, Iron.Id, 1, WhenFull.RefuseAll);
        Assert.False(edit.Use(pack, Gold.Id, 5));
        Assert.Equal(ContainerStop.EditRefused, edit.Move(shop, pack, Iron.Id, 1, WhenFull.MoveWhatFits).Stop);

        Assert.False(edit.Publish());
        Assert.Equal(ContainerStop.Limit, edit.Refusal);
        Assert.Equal(("iron a:3", "gold purse:10"), (shelf.Read(shop), shelf.Read(pack)));
    }

    [Fact]
    public void A_call_the_Engine_refuses_leaves_every_container_as_it_was()
    {
        Shelf shelf = new();
        Container shop = shelf.Add(1), pack = shelf.Add(2);
        shelf.Put(shop, Iron, "a", 3);

        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            edit.MoveAll(shop, pack, WhenFull.RefuseAll);
            Assert.Throws<MechanicsException>(() => edit.Inventory.Consume(pack.Owner, Stack("purse"), 5));
            Assert.Throws<InvalidOperationException>(() => edit.Publish());
        }
        Assert.Equal(("iron a:3", ""), (shelf.Read(shop), shelf.Read(pack)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_new_item_and_a_move_happen_together_or_not_at_all(bool refused)
    {
        Shelf shelf = new();
        Container actor = shelf.Add(1), corpse = shelf.Add(2, weight: refused ? 39UL : 40UL);
        EntityId carried = shelf.PutSword(actor, 40);

        using ContainerEdit edit = shelf.Containers.Edit();
        edit.Inventory.MaterializeUnique(new ItemState(new EntityId(41), Sword), corpse.Owner);
        edit.MoveUnique(actor, corpse, carried, WhenFull.RefuseAll);

        Assert.Equal(!refused, edit.Publish());
        Assert.Equal(refused ? ("sword 40", "") : ("", "sword 40, sword 41"), (shelf.Read(actor), shelf.Read(corpse)));
        Assert.Equal(!refused, shelf.Store.TryGetItem(new EntityId(41), out _));
    }

    [Fact]
    public void A_corpse_is_looted_in_parts_and_can_receive_again_once_empty()
    {
        Shelf shelf = new();
        Container corpse = shelf.Add(1), pack = shelf.Add(2);
        shelf.Put(corpse, Gold, "a", 2);

        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            edit.Move(corpse, pack, Gold.Id, 1, WhenFull.MoveWhatFits);
            edit.Publish();
        }
        Assert.Equal(("gold a:1", "gold a:1"), (shelf.Read(corpse), shelf.Read(pack)));

        Assert.Equal(1UL, MoveAll(shelf, corpse, pack).Moved);
        Assert.Equal(("", "gold a:2"), (shelf.Read(corpse), shelf.Read(pack)));
        ContainerMove nothing = MoveAll(shelf, corpse, pack);
        Assert.Equal((0UL, ContainerStop.None), (nothing.Moved, nothing.Stop));

        shelf.Put(corpse, Amber, "b", 1);
        Assert.Equal("amber b:1", shelf.Read(corpse));
    }

    [Fact]
    public void Using_up_takes_from_several_stacks_or_from_none()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1);
        shelf.Put(chest, Gold, "a", 3);
        shelf.Put(chest, Gold, "b", 3);

        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            Assert.True(edit.Use(chest, Gold.Id, 4));
            Assert.True(edit.Publish());
        }
        Assert.Equal("gold b:2", shelf.Read(chest));

        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            Assert.False(edit.Use(chest, Gold.Id, 3));
            Assert.False(edit.Publish());
            Assert.Equal(ContainerStop.SourceShort, edit.Refusal);
        }
        Assert.Equal("gold b:2", shelf.Read(chest));
    }

    [Fact]
    public void Using_up_one_stack_leaves_the_others_of_its_kind()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1);
        shelf.Put(chest, Gold, "a", 3);
        shelf.Put(chest, Gold, "b", 3);
        shelf.Put(chest, Gold, "c", 3);

        using ContainerEdit edit = shelf.Containers.Edit();
        Assert.True(edit.UseStack(chest, Stack("b"), 3));
        Assert.True(edit.UseStack(chest, Stack("c"), 1));
        Assert.True(edit.UseStack(chest, Stack("a"), 0));
        Assert.True(edit.Publish());
        Assert.Equal("gold a:3, gold c:2", shelf.Read(chest));
    }

    [Theory]
    [InlineData("b", 4)]
    [InlineData("elsewhere", 1)]
    public void A_stack_that_holds_too_little_refuses_the_edit_whatever_else_there_is(string stack, ulong quantity)
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = shelf.Add(2);
        shelf.Put(chest, Gold, "a", 9);
        shelf.Put(chest, Gold, "b", 3);

        using ContainerEdit edit = shelf.Containers.Edit();
        edit.MoveStack(chest, pack, Stack("a"), 2, WhenFull.RefuseAll);
        Assert.False(edit.UseStack(chest, Stack(stack), quantity));

        Assert.False(edit.Publish());
        Assert.Equal(ContainerStop.SourceShort, edit.Refusal);
        Assert.Equal(("gold a:9, gold b:3", ""), (shelf.Read(chest), shelf.Read(pack)));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(4, false)]
    public void One_stack_is_used_up_with_a_move_and_a_payment_or_not_at_all(ulong purse, bool paid)
    {
        Shelf shelf = new();
        Container shop = shelf.Add(1), pack = shelf.Add(2);
        shelf.Put(shop, Iron, "a", 3);
        shelf.Put(pack, Gold, "purse", purse);
        shelf.Put(pack, Amber, "letter", 1);
        shelf.Put(pack, Amber, "own", 1);

        using ContainerEdit edit = shelf.Containers.Edit();
        edit.UseStack(pack, Stack("letter"), 1);
        edit.Move(shop, pack, Iron.Id, 1, WhenFull.RefuseAll);
        edit.Use(pack, Gold.Id, 5);

        Assert.Equal(paid, edit.Publish());
        Assert.Equal(paid ? "amber own:1, iron a:1" : "amber letter:1, amber own:1, gold purse:4", shelf.Read(pack));
        Assert.Equal(paid ? "iron a:2" : "iron a:3", shelf.Read(shop));
    }

    [Fact]
    public void New_items_fill_the_stacks_there_and_then_new_ones()
    {
        Shelf shelf = new();
        Container pack = shelf.Add(1);
        shelf.Put(pack, Gold, "a", 7);
        shelf.Put(pack, Amber, "stack.1", 1);

        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerAddition found = edit.Add(pack, Gold.Id, 15, WhenFull.RefuseAll);
        Assert.Equal("amber stack.1:1, gold a:7", shelf.Read(pack));

        Assert.True(edit.Publish());
        Assert.Equal((15UL, 15UL, ContainerStop.None), (found.Wanted, found.Added, found.Stop));
        Assert.Equal([new InventoryStack(Stack("a"), Gold.Id, 3), new InventoryStack(Stack("stack.2"), Gold.Id, 10), new InventoryStack(Stack("stack.3"), Gold.Id, 2)], found.Stacks);
        Assert.Equal("amber stack.1:1, gold a:10, gold stack.2:10, gold stack.3:2", shelf.Read(pack));
    }

    [Theory]
    [InlineData(WhenFull.RefuseAll, false, 0, ContainerStop.Limit)]
    [InlineData(WhenFull.MoveWhatFits, false, 4, ContainerStop.Limit)]
    [InlineData(WhenFull.RefuseAll, true, 0, ContainerStop.Slots)]
    [InlineData(WhenFull.MoveWhatFits, true, 7, ContainerStop.Slots)]
    public void New_items_that_do_not_all_fit_follow_the_same_rule_as_a_move(WhenFull rule, bool slots, ulong added, ContainerStop stop)
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1);
        Container pack = slots ? shelf.Add(2, null, Stack("s1"), Stack("s2")) : shelf.Add(2, weight: 14);
        shelf.Put(chest, Amber, "a", 1);
        shelf.Put(pack, Amber, "s1", 6);
        shelf.Put(pack, Gold, "s2", 3);
        string before = shelf.Read(pack);

        using ContainerEdit edit = shelf.Containers.Edit();
        edit.Move(chest, pack, Amber.Id, 1, WhenFull.RefuseAll);
        ContainerAddition found = edit.Add(pack, Gold.Id, 8, rule);

        Assert.Equal((8UL, added, stop), (found.Wanted, found.Added, found.Stop));
        Assert.Equal(added, found.Stacks.Aggregate(0UL, (total, stack) => total + stack.Quantity));
        Assert.Equal(rule == WhenFull.MoveWhatFits, edit.Publish());
        Assert.Equal(added > 0 ? ("", $"amber s1:7, gold s2:{3 + added}") : ("amber a:1", before), (shelf.Read(chest), shelf.Read(pack)));
    }

    [Fact]
    public void A_container_that_does_not_take_an_item_gets_none_of_it_new_either()
    {
        Shelf shelf = new();
        Container purse = shelf.Add(new GoldOnly(new EntityId(1)));

        using ContainerEdit edit = shelf.Containers.Edit();
        Assert.Equal(ContainerStop.NotTaken, edit.Add(purse, Amber.Id, 1, WhenFull.MoveWhatFits).Stop);
        Assert.Equal(1UL, edit.Add(purse, Gold.Id, 1, WhenFull.MoveWhatFits).Added);
        Assert.True(edit.Publish());
        Assert.Equal("gold stack.1:1", shelf.Read(purse));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(4, false)]
    public void Something_is_made_from_what_was_moved_and_paid_for_or_not_at_all(ulong purse, bool paid)
    {
        Shelf shelf = new();
        Container store = shelf.Add(1), pack = shelf.Add(2, weight: 20);
        shelf.Put(store, Iron, "a", 3);
        shelf.Put(pack, Gold, "purse", purse);

        // Three iron come to 15, so what is made from them fits only because they are used up in the same edit.
        using ContainerEdit edit = shelf.Containers.Edit();
        edit.Move(store, pack, Iron.Id, 3, WhenFull.RefuseAll);
        edit.Use(pack, Iron.Id, 3);
        edit.Use(pack, Gold.Id, 5);
        ContainerAddition made = edit.Add(pack, Amber.Id, 12, WhenFull.RefuseAll);

        Assert.Equal(paid, edit.Publish());
        Assert.Equal(paid ? (12UL, ContainerStop.None) : (0UL, ContainerStop.EditRefused), (made.Added, made.Stop));
        Assert.Equal(paid ? ("", "amber stack.1:10, amber stack.2:2") : ("iron a:3", "gold purse:4"), (shelf.Read(store), shelf.Read(pack)));
    }

    [Fact]
    public void A_pile_goes_with_the_last_of_its_items_and_never_before()
    {
        Shelf shelf = new();
        Container pile = shelf.Add(1), pack = shelf.Add(2, weight: 3);
        shelf.Put(pile, Gold, "a", 5);

        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            edit.MoveAll(pile, pack, WhenFull.MoveWhatFits);
            Assert.False(edit.Remove(pile));
            Assert.False(edit.Publish());
            Assert.Equal(ContainerStop.NotEmpty, edit.Refusal);
        }
        Assert.Equal(("gold a:5", ""), (shelf.Read(pile), shelf.Read(pack)));

        using (ContainerEdit edit = shelf.Containers.Edit())
        {
            edit.Move(pile, pack, Gold.Id, 3, WhenFull.RefuseAll);
            edit.Empty(pile);
            Assert.True(edit.Remove(pile));
            Assert.True(edit.Publish());
        }
        Assert.Equal([pack.Owner], shelf.Store.InventoryOwners);
    }

    [Fact]
    public void Emptying_a_corpse_says_which_unique_items_ended()
    {
        Shelf shelf = new();
        Container corpse = shelf.Add(1);
        shelf.Put(corpse, Gold, "a", 5);
        EntityId sword = shelf.PutSword(corpse, 40);

        using ContainerEdit edit = shelf.Containers.Edit();
        Assert.Equal([sword], edit.Empty(corpse));
        edit.Publish();
        Assert.Equal("", shelf.Read(corpse));
        Assert.Empty(shelf.Store.ItemEntities);
    }

    [Fact]
    public void Contents_come_back_as_they_were()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1, weight: 100);
        shelf.Put(chest, Gold, "a", 5);
        shelf.Put(chest, Gold, "b", 7);
        shelf.Store.SetCapacityCosts(shelf.PutSword(chest, 40), [new(Weight, 3)]);
        ContainerContents saved = shelf.Containers.Read(chest);

        Shelf later = new();
        later.Containers.Restore(chest, saved, [new InventoryCapacityLimit(Weight, 100)]);

        Assert.Equal("gold a:5, gold b:7, sword 40", later.Read(chest));
        Assert.Equal(shelf.Store.View(chest.Owner).Capacity, later.Store.View(chest.Owner).Capacity);
    }

    [Fact]
    public void Contents_come_back_above_a_limit_that_was_lowered_and_nothing_more_goes_in()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1, weight: 100);
        shelf.Put(chest, Gold, "a", 5);
        EntityId first = shelf.PutSword(chest, 40);
        shelf.PutSword(chest, 41);
        ContainerContents saved = shelf.Containers.Read(chest);

        Shelf later = new();
        later.Containers.Restore(chest, saved, [new InventoryCapacityLimit(Weight, 30)]);
        Container pack = later.Add(2);
        later.Put(pack, Gold, "b", 1);

        Assert.Equal("gold a:5, sword 40, sword 41", later.Read(chest));
        using ContainerEdit edit = later.Containers.Edit();
        Assert.Equal(ContainerStop.Limit, edit.Move(pack, chest, Gold.Id, 1, WhenFull.MoveWhatFits).Stop);
        Assert.Equal(1UL, edit.MoveUnique(chest, pack, first, WhenFull.RefuseAll).Moved);
        Assert.True(edit.Publish());
        Assert.Equal(("gold a:5, sword 41", "gold b:1, sword 40"), (later.Read(chest), later.Read(pack)));
    }

    [Fact]
    public void Contents_that_cannot_come_back_leave_nothing_behind()
    {
        Shelf shelf = new();
        Container chest = shelf.Add(1), pack = new(new EntityId(2));
        ItemState sword = new(shelf.PutSword(chest, 40), Sword);

        Assert.Throws<MechanicsException>(() => shelf.Containers.Restore(pack,
            new ContainerContents([new InventoryStack(Stack("a"), Gold.Id, 5)], [new ItemState(new EntityId(41), Sword), sword])));

        Assert.Equal([chest.Owner], shelf.Store.InventoryOwners);
        Assert.Equal([sword.Entity], shelf.Store.ItemEntities);
    }

    /// <summary>Offers a stack its own id, whether or not that is one of the slots.</summary>
    private sealed class Overreaching(EntityId owner) : Container(owner)
    {
        public override IEnumerable<InventoryStackId> FillOrder(InventoryView contents, InventoryStack arriving) => [arriving.Id];
    }

    private sealed class GoldOnly(EntityId owner) : Container(owner)
    {
        public override bool Takes(ItemDefinition item) => item.Id == Gold.Id;
    }

    private static ContainerMove MoveAll(Shelf shelf, Container from, Container to)
    {
        using ContainerEdit edit = shelf.Containers.Edit();
        ContainerMove move = edit.MoveAll(from, to, WhenFull.RefuseAll);
        Assert.True(edit.Publish());
        return move;
    }
}
