using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using static RustyWorlds.Tests.Containers.Shelf;

namespace RustyWorlds.Tests.Containers;

/// <summary>Food that is good for some days. Amber goes off here after two, and gold never does.</summary>
public sealed class GoesOffTests
{
    private readonly GoesOff food;
    private readonly Shelf shelf;
    private readonly Container chest, pack;
    private long today = 10;

    public GoesOffTests()
    {
        food = new GoesOff(() => today, item => item == Amber.Id ? 2 : null);
        shelf = new Shelf(food);
        (chest, pack) = (shelf.Add(1), shelf.Add(2));
    }

    [Fact]
    public void It_is_good_until_its_day_is_over_wherever_it_lies()
    {
        Add(chest, Amber, 5);
        Add(chest, Gold, 5);
        Assert.Equal([12L, null], All(chest).Select(stack => food.GoodUntil(stack)));
        today = 12;
        Assert.DoesNotContain(All(chest), food.IsOff);

        // It goes elsewhere on its last day, and is no fresher for that.
        Move(edit => edit.MoveAll(chest, pack, WhenFull.RefuseAll));
        today = 13;
        Assert.Equal([true, false], All(pack).Select(food.IsOff));
    }

    [Fact]
    public void Those_of_one_day_join_and_those_of_two_do_not()
    {
        Add(pack, Amber, 1);
        Add(pack, Amber, 2);
        Assert.Equal([3ul], shelf.Store.View(pack.Owner).Stacks.Select(stack => stack.Quantity));
        today = 11;
        Add(pack, Amber, 1);
        Assert.Equal([3ul, 1], shelf.Store.View(pack.Owner).Stacks.Select(stack => stack.Quantity));
    }

    [Fact]
    public void Both_lie_on_one_line_until_one_has_gone_off()
    {
        Add(pack, Amber, 1);
        today = 11;
        Add(pack, Amber, 1);
        StackPlace[] both = All(pack);
        long turns = food.Turns;
        Assert.True(food.IsOneLine(both[0], both[1]));
        today = 13;
        Assert.False(food.IsOneLine(both[0], both[1]));
        Assert.True(food.Turns > turns);
        today = 14;
        Assert.True(food.IsOneLine(both[0], both[1]));
    }

    [Fact]
    public void The_oldest_comes_first_and_what_keeps_comes_last()
    {
        today = 11;
        Add(pack, Gold, 1);
        Add(pack, Amber, 2);
        today = 10;
        Add(pack, Amber, 1);
        Assert.Equal([(Amber.Id, 1ul), (Amber.Id, 2), (Gold.Id, 1)], food.OldestFirst(pack.Owner, shelf.Store.View(pack.Owner).Stacks).Select(stack => (stack.Definition, stack.Quantity)));
    }

    private void Add(Container into, ItemDefinition item, ulong many) => Move(edit => edit.Add(into, item.Id, many, WhenFull.RefuseAll, food.Fresh(item.Id)));

    private void Move(Action<ContainerEdit> what)
    {
        using ContainerEdit edit = shelf.Containers.Edit();
        what(edit);
        Assert.True(edit.Publish());
    }

    private StackPlace[] All(Container container) => [.. shelf.Store.View(container.Owner).Stacks.Select(stack => new StackPlace(container.Owner, stack.Id))];
}
