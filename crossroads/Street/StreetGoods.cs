using System.Globalization;
using Crossroads.Containers;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace Crossroads.Street;

/// <summary>
/// What there is in the street to eat, to spend and to carry, in everybody's pack and in whatever holds things. Of each stack
/// it knows whose it is, and so somebody else's apples never get mixed up with your own.
/// </summary>
internal sealed class StreetGoods(EntityStore entities, Action<string> warn) : IContentRules
{
    internal static readonly ItemDefinition Bread = new(ItemDefinitionId.Parse("bread"), ItemKind.Fungible, 10, capacityCosts: [new(Goods.Weight, 1)]),
        HouseKey = new(ItemDefinitionId.Parse("house-key"), ItemKind.Unique, 1), Ring = new(ItemDefinitionId.Parse("ring"), ItemKind.Unique, 1);

    /// <summary>What becomes of anything that is put down.</summary>
    internal const string Bag = "bag";

    /// <summary>How much somebody can carry.</summary>
    internal const ulong Carries = 12;

    private readonly ItemDetails<string> whose = new();
    private readonly Dictionary<EntityId, string> whoseOne = [];
    private readonly InventoryStore store = new();
    private ItemContainers? containers;

    internal ItemContainers Containers => containers ??= new ItemContainers(store, Of, whose);

    /// <summary>A pack with what was written of it.</summary>
    internal Container Open(EntityId owner, string written)
    {
        Pack pack = new(owner);
        Read(pack, written);
        return pack;
    }

    /// <summary>Lets go of a pack along with whoever carried it.</summary>
    internal void Close(Container pack) => Gone(Containers.Retire(pack));

    /// <summary>Puts new things into something, as many as fit, that belong to somebody or to nobody.</summary>
    internal void Put(ContainerEdit edit, Container into, ItemDefinition item, ulong count, string? of = null)
    {
        if (item.Kind == ItemKind.Fungible)
        {
            edit.Add(into, item.Id, count, WhenFull.MoveWhatFits, of);
            return;
        }
        for (ulong i = 0; i < count; i++) edit.Inventory.MaterializeUnique(One(item, of), into.Owner);
    }

    internal string? WhoseIs(in Lot lot) => lot.Unique is EntityId one ? whoseOne.GetValueOrDefault(one) : whose.TryGet(new(lot.In, lot.Stack!), out string? of) ? of : null;

    internal static bool IsFood(in Lot lot) => lot.Item == Bread.Id || lot.Item == Goods.Apple.Id;

    /// <summary>A lot for a line of a list, such as "apple 5, the keeper's".</summary>
    internal string Say(in Lot lot) => $"{lot.Item.Value}{(lot.Unique is null ? $" {lot.Count}" : "")}{(WhoseIs(lot) is string of ? $", the {of}'s" : "")}";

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
        return string.Join(';', contents.Stacks.Select(stack => $"{stack.Id.Value},{stack.Definition.Value},{stack.Quantity},{(whose.TryGet(new(container.Owner, stack.Id), out string? of) ? of : "")}")
            .Concat(contents.UniqueItems.Select(item => $"*,{item.Definition.Id.Value},1,{whoseOne.GetValueOrDefault(item.Entity)}")));
    }

    public void Read(Container container, string written)
    {
        string[][] rows = [.. written.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split(','))];
        Containers.Restore(container, new(
            [.. rows.Where(row => row[0] != "*").Select(row => new InventoryStack(InventoryStackId.Parse(row[0]), ItemDefinitionId.Parse(row[1]), ulong.Parse(row[2], CultureInfo.InvariantCulture)))],
            [.. rows.Where(row => row[0] == "*").Select(row => One(Of(ItemDefinitionId.Parse(row[1])), row[3].Length > 0 ? row[3] : null))]));
        foreach (string[] row in rows) if (row[0] != "*" && row[3].Length > 0) whose.Set(new(container.Owner, InventoryStackId.Parse(row[0])), row[3]);
    }

    public void Gone(IReadOnlyList<EntityId> items)
    {
        foreach (EntityId item in items)
        {
            whoseOne.Remove(item);
            entities.Destroy(item);
        }
    }

    public string? KindOf(in Lot lot) => Bag;
    public void Warn(string what) => warn(what);

    private ItemState One(ItemDefinition item, string? of)
    {
        EntityId one = entities.Create();
        if (of is not null) whoseOne[one] = of;
        return new ItemState(one, item);
    }

    private static ItemDefinition Of(ItemDefinitionId id) => id == Bread.Id ? Bread : id == HouseKey.Id ? HouseKey : id == Ring.Id ? Ring : Goods.Of(id);

    private sealed class Pack(EntityId owner) : Container(owner)
    {
        public override ulong? Limit(CapacityMetricId measure) => measure == Goods.Weight ? Carries : null;
    }
}
