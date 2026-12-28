using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Tests.Containers;

public sealed class TallyTests
{
    private static readonly ItemDefinition Loaf = new(ItemDefinitionId.Parse("loaf"), ItemKind.Fungible, 20), Flour = new(ItemDefinitionId.Parse("flour"), ItemKind.Fungible, 20), Knife = new(ItemDefinitionId.Parse("knife"), ItemKind.Unique, 1);
    private readonly InventoryStore store = new();
    private readonly Tally tally;
    private readonly ItemContainers containers;
    private readonly Container shelf = new(new(1)), pack = new(new(2));
    private long day = 5;

    public TallyTests()
    {
        tally = new(() => day, keeps: 2);
        containers = new(store, id => id == Loaf.Id ? Loaf : id == Flour.Id ? Flour : Knife, tally: tally);
        foreach (Container one in new[] { shelf, pack }) containers.Restore(one, new([], []));
    }

    [Fact]
    public void What_comes_and_goes_is_counted_by_kind_and_day_and_what_only_moves_is_not()
    {
        Do(edit => edit.Add(shelf, Flour.Id, 9, WhenFull.RefuseAll));
        Do(edit => edit.AddUnique(shelf, new ItemState(new(10), Knife)));
        long before = tally.Changes;
        Do(edit => edit.MoveAll(shelf, pack, WhenFull.RefuseAll));
        Do(edit => edit.Rearrange(pack, containers.Read(pack).Stacks[0].Id, InventoryStackId.Parse("elsewhere"), 4));
        Assert.Equal(before, tally.Changes);
        day++;
        // Flour becomes bread, and what is used and added again in one change was never gone.
        Do(edit => { edit.Use(pack, Flour.Id, 6); edit.Add(pack, Loaf.Id, 2, WhenFull.RefuseAll); edit.Add(pack, Flour.Id, 1, WhenFull.RefuseAll); });
        Do(edit => edit.UseUnique(pack, new(10)));
        Assert.Equal("5 flour +9-0, 5 knife +1-0, 6 flour +0-5, 6 knife +0-1, 6 loaf +2-0", Said(tally.Days));
        Assert.Equal("6 flour +9-5, 6 knife +1-1, 6 loaf +2-0", Said(tally.All));
    }

    [Fact]
    public void What_comes_to_nothing_or_is_only_put_away_is_not_counted()
    {
        Do(edit => edit.Add(pack, Loaf.Id, 3, WhenFull.RefuseAll));
        using (ContainerEdit edit = containers.Edit())
        {
            edit.Add(pack, Loaf.Id, 5, WhenFull.RefuseAll);
            edit.Use(pack, Flour.Id, 1);
            Assert.False(edit.Publish());
        }
        using (ContainerEdit edit = containers.Edit()) edit.Use(pack, Loaf.Id, 1);
        ContainerContents had = containers.Read(pack);
        containers.Retire(pack);
        containers.Restore(pack, had);
        Assert.Equal("5 loaf +3-0", Said(tally.All));
    }

    [Fact]
    public void Old_days_are_added_up_and_a_save_goes_on_from_there()
    {
        for (; day < 10; day++) Do(edit => { edit.Add(pack, Loaf.Id, 3, WhenFull.RefuseAll); });
        Do(edit => edit.Use(pack, Loaf.Id, 1));
        Assert.Equal(("9 loaf +3-0, 10 loaf +0-1", "10 loaf +15-1", "8 loaf +12-0"), (Said(tally.Days), Said(tally.All), string.Join(", ", tally.State.Before.Select(one => $"{one.Day} {one.Item} +{one.Came}-{one.Went}"))));
        Tally again = new(() => day, keeps: 2);
        // As a game writes it and reads it again.
        again.Restore(System.Text.Json.JsonSerializer.Deserialize<TallyState>(System.Text.Json.JsonSerializer.Serialize(tally.State)));
        Assert.Equal((Said(tally.Days), Said(tally.All)), (Said(again.Days), Said(again.All)));
        again.Restore(null);
        Assert.Empty(again.All);
    }

    private void Do(Action<ContainerEdit> change)
    {
        using ContainerEdit edit = containers.Edit();
        change(edit);
        Assert.True(edit.Publish());
    }

    private static string Said(IReadOnlyList<Counted> counted) => string.Join(", ", counted.Select(one => $"{one.Day} {one.Item.Value} +{one.Came}-{one.Went}"));
}
