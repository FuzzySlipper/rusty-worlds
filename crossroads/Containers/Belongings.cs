using System.Globalization;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace Crossroads.Containers;

/// <summary>What people carry and things hold in one of Crossroads' scenes, with whose it is, and how a save writes it.</summary>
/// <param name="entities">Where a thing like no other gets its number.</param>
/// <param name="whose">Whose everything is. Somebody else's apples never get mixed up with your own.</param>
/// <param name="marks">Where that is marked.</param>
/// <param name="of">What there is in the scene, by its id.</param>
/// <param name="carries">How much somebody can carry, by weight.</param>
/// <param name="warn">Told when something goes wrong.</param>
/// <param name="tally">Counts what comes into the scene and what leaves it, if anybody wants to know.</param>
internal class Belongings(EntityStore entities, Ownership whose, ItemMarks marks, Func<ItemDefinitionId, ItemDefinition> of, ulong carries, Action<string> warn, Tally? tally = null) : IContentRules
{
    /// <summary>What becomes of anything that is put down.</summary>
    internal const string Bag = "bag";

    internal ItemContainers Containers { get; } = new(new InventoryStore(), of, marks: marks, tally: tally);

    internal ulong Weighs(ItemDefinitionId item) => of(item).CapacityCosts.Where(cost => cost.Metric == Goods.Weight).Aggregate(0ul, (sum, cost) => sum + cost.Units);

    /// <summary>Somebody's pack with what was written of it, and with so many places if it has any. What lies in one that is laid ready is spent last, and one on which the hotbar has something else is filled last.</summary>
    internal Container Open(EntityId owner, ActorId who, string written, int places = 0, Func<int, bool>? laidReady = null, Func<int, bool>? isTaken = null)
    {
        // They are named as stacks are anywhere else, so one that goes into a chest is nothing special there.
        Pack pack = new(owner, who, whose, carries, laidReady, isTaken) { Slots = places == 0 ? null : [.. Enumerable.Range(1, places).Select(place => InventoryStackId.Parse($"stack.{place}"))] };
        Read(pack, written);
        return pack;
    }

    /// <summary>Lets go of a pack along with whoever carried it.</summary>
    internal void Close(Container pack) => Gone(Containers.Retire(pack));

    /// <summary>Puts new things into something, as many as fit. They are whoever's that is.</summary>
    internal void Put(ContainerEdit edit, Container into, ItemDefinition item, ulong count)
    {
        if (item.Kind == ItemKind.Fungible) edit.Add(into, item.Id, count, WhenFull.MoveWhatFits);
        else for (ulong i = 0; i < count; i++) edit.AddUnique(into, new ItemState(entities.Create(), item));
    }

    /// <summary>How many of a kind there are that are whoever's the container is.</summary>
    internal ulong Unmarked(Container container, ItemDefinition item) =>
        Containers.Read(container).Stacks.Where(stack => stack.Definition == item.Id && marks.Of(new StackPlace(container.Owner, stack.Id)) == Mark.None).Aggregate(0ul, (sum, stack) => sum + stack.Quantity);

    /// <summary>How many of a kind there are, whoever's they are.</summary>
    internal ulong Has(Container container, ItemDefinition item)
    {
        ContainerContents its = Containers.Read(container);
        return its.Stacks.Where(stack => stack.Definition == item.Id).Aggregate((ulong)its.UniqueItems.Count(one => one.Definition.Id == item.Id), (sum, stack) => sum + stack.Quantity);
    }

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
            ItemState one = new(entities.Create(), of(ItemDefinitionId.Parse(row[1])));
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

    private sealed class Pack(EntityId owner, ActorId who, Ownership whose, ulong carries, Func<int, bool>? laidReady, Func<int, bool>? isTaken) : Container(owner)
    {
        /// <summary>A thing never hides behind what they have put on the hotbar, as long as there is another place for it.</summary>
        public override IEnumerable<InventoryStackId> FillOrder(InventoryView contents, InventoryStack arriving) =>
            isTaken is null || Slots is not { } places ? base.FillOrder(contents, arriving) : base.FillOrder(contents, arriving).OrderBy(stack => Enumerable.Range(1, places.Count).Any(place => places[place - 1] == stack && isTaken(place)));

        public override ulong? Limit(CapacityMetricId measure) => measure == Goods.Weight ? carries : null;

        /// <summary>They pay with their own, and feed the fox with it. What the hotbar asks for by its place is the last of it to go.</summary>
        public override IEnumerable<InventoryStack> EmptyOrder(InventoryView contents) =>
            whose.OwnFirst(who, this, laidReady is null || Slots is not { } places ? contents.Stacks
                : [.. contents.Stacks.OrderBy(stack => Enumerable.Range(1, places.Count).Any(place => places[place - 1] == stack.Id && laidReady(place)))]);
    }
}
