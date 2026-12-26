using System.Globalization;
using Crossroads.Containers;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace Crossroads.Street;

/// <summary>What there is in the street to eat, to spend and to carry, in everybody's pack and in whatever holds things.</summary>
/// <param name="entities">Where a thing like no other gets its number.</param>
/// <param name="whose">Whose everything is. Somebody else's apples never get mixed up with your own.</param>
/// <param name="marks">Where that is marked.</param>
/// <param name="warn">Told when something goes wrong.</param>
internal sealed class StreetGoods(EntityStore entities, Ownership whose, ItemMarks marks, Action<string> warn) : IContentRules
{
    internal static readonly ItemDefinition Bread = new(ItemDefinitionId.Parse("bread"), ItemKind.Fungible, 10, capacityCosts: [new(Goods.Weight, 1)]),
        HouseKey = new(ItemDefinitionId.Parse("house-key"), ItemKind.Unique, 1), Ring = new(ItemDefinitionId.Parse("ring"), ItemKind.Unique, 1);

    /// <summary>What becomes of anything that is put down.</summary>
    internal const string Bag = "bag";

    /// <summary>How much somebody can carry.</summary>
    internal const ulong Carries = 12;

    /// <summary>How many places the player's pack has. That is more than ever are full.</summary>
    internal const int Places = 12;

    /// <summary>How many of them stand in a row.</summary>
    internal const int InARow = 4;

    internal static ulong Weighs(ItemDefinitionId item) => Of(item).CapacityCosts.Where(cost => cost.Metric == Goods.Weight).Aggregate(0ul, (sum, cost) => sum + cost.Units);

    /// <summary>What one of it is worth in the shop, in coins.</summary>
    internal static ulong Worth(ItemDefinitionId item) => item == Bread.Id || item == Goods.Apple.Id ? Counter.ForGoods : item == Ring.Id ? Counter.ForARing : 0;

    internal ItemContainers Containers { get; } = new(new InventoryStore(), Of, marks: marks);

    /// <summary>Somebody's pack with what was written of it, and with so many places if it has any. What lies in one that is laid ready is spent last, and one on which the hotbar has something else is filled last.</summary>
    internal Container Open(EntityId owner, ActorId who, string written, int places = 0, Func<int, bool>? laidReady = null, Func<int, bool>? isTaken = null)
    {
        // They are named as stacks are anywhere else, so one that goes into a chest is nothing special there.
        Pack pack = new(owner, who, whose, laidReady, isTaken) { Slots = places == 0 ? null : [.. Enumerable.Range(1, places).Select(place => InventoryStackId.Parse($"stack.{place}"))] };
        Read(pack, written);
        return pack;
    }

    /// <summary>Lets go of a pack along with whoever carried it.</summary>
    internal void Close(Container pack) => Gone(Containers.Retire(pack));

    /// <summary>Puts new things into something, as many as fit. They are whoever's that is.</summary>
    internal void Put(ContainerEdit edit, Container into, ItemDefinition item, ulong count)
    {
        if (item.Kind == ItemKind.Fungible) edit.Add(into, item.Id, count, WhenFull.MoveWhatFits);
        else for (ulong i = 0; i < count; i++) edit.Inventory.MaterializeUnique(new ItemState(entities.Create(), item), into.Owner);
    }

    /// <summary>How many of a kind there are that are whoever's the container is.</summary>
    internal ulong Unmarked(Container container, ItemDefinition item) =>
        Containers.Read(container).Stacks.Where(stack => stack.Definition == item.Id && marks.Of(new StackPlace(container.Owner, stack.Id)) == Mark.None).Aggregate(0ul, (sum, stack) => sum + stack.Quantity);

    internal static bool IsFood(in Lot lot) => lot.Item == Bread.Id || lot.Item == Goods.Apple.Id;

    /// <summary>Everything in a container by its kinds, such as "2 bread, 5 coin".</summary>
    internal static string Say(IEnumerable<(ItemDefinitionId Item, ulong Count)> lots)
    {
        string all = string.Join(", ", lots.GroupBy(lot => lot.Item.Value).OrderBy(kind => kind.Key, StringComparer.Ordinal).Select(kind => $"{kind.Aggregate(0UL, (sum, lot) => sum + lot.Count)} {kind.Key}"));
        return all.Length == 0 ? "nothing" : all;
    }

    // What a save has of it: each stack with its name, what it is, how many and whose, and each single thing with a star.

    public string Write(Container container)
    {
        ContainerContents contents = Containers.Read(container);
        return string.Join(';', contents.Stacks.Select(stack => $"{stack.Id.Value},{stack.Definition.Value},{stack.Quantity},{whose.Write(marks.Of(new StackPlace(container.Owner, stack.Id)))}")
            .Concat(contents.UniqueItems.Select(item => $"*,{item.Definition.Id.Value},1,{whose.Write(marks.Of(item.Entity))}")));
    }

    public void Read(Container container, string written)
    {
        string[][] rows = [.. written.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split(','))];
        Containers.Restore(container, new(
            [.. rows.Where(row => row[0] != "*").Select(row => new InventoryStack(InventoryStackId.Parse(row[0]), ItemDefinitionId.Parse(row[1]), ulong.Parse(row[2], CultureInfo.InvariantCulture)))],
            [.. rows.Where(row => row[0] == "*").Select(One)]));
        foreach (string[] row in rows) if (row[0] != "*") marks.Set(new StackPlace(container.Owner, InventoryStackId.Parse(row[0])), whose.ReadMark(row[3]));

        ItemState One(string[] row)
        {
            ItemState one = new(entities.Create(), Of(ItemDefinitionId.Parse(row[1])));
            marks.Set(one.Entity, whose.ReadMark(row[3]));
            return one;
        }
    }

    public void Gone(IReadOnlyList<EntityId> items)
    {
        foreach (EntityId item in items) entities.Destroy(item);
    }

    public string? KindOf(in Lot lot) => Bag;
    public void Warn(string what) => warn(what);

    private static ItemDefinition Of(ItemDefinitionId id) => id == Bread.Id ? Bread : id == HouseKey.Id ? HouseKey : id == Ring.Id ? Ring : Goods.Of(id);

    private sealed class Pack(EntityId owner, ActorId who, Ownership whose, Func<int, bool>? laidReady, Func<int, bool>? isTaken) : Container(owner)
    {
        /// <summary>A thing never hides behind what they have put on the hotbar, as long as there is another place for it.</summary>
        public override IEnumerable<InventoryStackId> FillOrder(InventoryView contents, InventoryStack arriving) =>
            isTaken is null || Slots is not { } places ? base.FillOrder(contents, arriving) : base.FillOrder(contents, arriving).OrderBy(stack => Enumerable.Range(1, places.Count).Any(place => places[place - 1] == stack && isTaken(place)));

        public override ulong? Limit(CapacityMetricId measure) => measure == Goods.Weight ? Carries : null;

        /// <summary>They pay with their own, and feed the fox with it. What the hotbar asks for by its place is the last of it to go.</summary>
        public override IEnumerable<InventoryStack> EmptyOrder(InventoryView contents) =>
            whose.OwnFirst(who, this, laidReady is null || Slots is not { } places ? contents.Stacks
                : [.. contents.Stacks.OrderBy(stack => Enumerable.Range(1, places.Count).Any(place => places[place - 1] == stack.Id && laidReady(place)))]);
    }
}
