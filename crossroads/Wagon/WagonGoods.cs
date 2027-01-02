using System.Globalization;
using Crossroads.Containers;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace Crossroads.Wagon;

/// <summary>What there is to carry on the road: the wagon's grain, the player's beans, logs, and shots for a gun. All of it is weighed.</summary>
internal sealed class WagonGoods(Action<string> warn) : IContentRules
{
    internal static readonly ItemDefinition Grain = Of("grain", 40, 1), Beans = Of("beans", 40, 1), Log = Of("log", 1, 6), Shot = Of("shot", 40, 4), Flour = Of("flour", 40, 1);

    /// <summary>How much the store has room for, which is just what the wagon brings. The player can put something else there first.</summary>
    internal const ulong Room = 14;

    /// <summary>What the player can carry: all of the grain, their beans and one log, and not another.</summary>
    internal const ulong Carries = 34;

    /// <summary>How many places of the player's pack stand in a row. There is another row when they are full, because only the weight counts.</summary>
    internal const int InARow = 8;

    internal static ulong Weighs(ItemDefinitionId item) => item == Log.Id ? 6ul : item == Shot.Id ? 4ul : 1ul;

    internal ItemContainers Containers { get; } = new(new InventoryStore(), id => id == Grain.Id ? Grain : id == Flour.Id ? Flour : id == Beans.Id ? Beans : id == Log.Id ? Log : id == Shot.Id ? Shot : throw new ArgumentException($"There is no '{id.Value}' on the road."));

    internal Container Pack(EntityId owner, string written)
    {
        Container pack = new Weighed(owner, Carries);
        Read(pack, written);
        return pack;
    }

    internal ulong Count(Container container, ItemDefinition item) => Containers.Read(container).Stacks.Where(stack => stack.Definition == item.Id).Aggregate(0ul, (sum, stack) => sum + stack.Quantity);

    /// <summary>Such as "8 grain, 1 log".</summary>
    internal static string Say(IEnumerable<(ItemDefinitionId Item, ulong Count)> lots)
    {
        string all = string.Join(", ", lots.GroupBy(lot => lot.Item.Value).OrderBy(kind => kind.Key, StringComparer.Ordinal).Select(kind => $"{kind.Aggregate(0UL, (sum, lot) => sum + lot.Count)} {kind.Key}"));
        return all.Length == 0 ? "nothing" : all;
    }

    Container IContentRules.Make(EntityId owner, string thing) => new Weighed(owner, thing is WagonMap.Store or Crossroads.Flour.FlourMap.Bin ? Room : ulong.MaxValue);

    public string Write(Container container) => string.Join(';', Containers.Read(container).Stacks.Select(stack => string.Create(CultureInfo.InvariantCulture, $"{stack.Id.Value},{stack.Definition.Value},{stack.Quantity}")));

    public void Read(Container container, string written) => Containers.Restore(container, new(
        [.. written.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split(',')).Select(row => new InventoryStack(InventoryStackId.Parse(row[0]), ItemDefinitionId.Parse(row[1]), ulong.Parse(row[2], CultureInfo.InvariantCulture)))], []));

    string? IContentRules.KindOf(in Lot lot) => lot.Item == Log.Id ? WagonMap.Log : WagonMap.Sack;
    void IContentRules.Warn(string what) => warn(what);

    private static ItemDefinition Of(string id, ulong most, ulong weight) => new(ItemDefinitionId.Parse(id), ItemKind.Fungible, most, capacityCosts: [new(Goods.Weight, weight)]);

    private sealed class Weighed(EntityId owner, ulong most) : Container(owner)
    {
        public override ulong? Limit(CapacityMetricId measure) => measure == Goods.Weight && most < ulong.MaxValue ? most : null;
    }
}
