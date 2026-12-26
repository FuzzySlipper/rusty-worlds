using Crossroads.Containers;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace Crossroads.Village;

/// <summary>What someone carries, as plain values: how many of each thing, and each tool with its maker's mark.</summary>
internal sealed record Held(HeldStack[] Stacks, HeldTool[] Tools)
{
    internal static Held Nothing { get; } = new([], []);

    // Compared by what is in it, so that a pack nobody has touched isn't saved.
    public bool Equals(Held? other) => other is not null && Stacks.AsSpan().SequenceEqual(other.Stacks) && Tools.AsSpan().SequenceEqual(other.Tools);
    public override int GetHashCode() => HashCode.Combine(Stacks.Length, Tools.Length);
    public override string ToString() => this == Nothing ? "nothing" : string.Join(", ", [.. Stacks.Select(stack => $"{stack.Quantity} {stack.Item}"), .. Tools.Select(tool => $"{tool.Item} no. {tool.Mark}")]);
}


/// <summary>So many of one kind. A pile that isn't called after what it is has its own name, by which it is found again where it lay.</summary>
internal readonly record struct HeldStack(string Item, ulong Quantity, string? Pile = null);
internal readonly record struct HeldTool(string Item, int Mark);

/// <summary>
/// Everyone's packs, in one Engine store, so that a body can be searched like any other container. Nothing else here holds
/// anything, so what there is to write down of a pack is in the ledger with whoever has it.
/// </summary>
internal sealed class Packs : IContentRules
{
    internal static readonly ItemDefinition Bandage = new(ItemDefinitionId.Parse("bandage"), ItemKind.Fungible, 20), Venom = new(ItemDefinitionId.Parse("venom"), ItemKind.Fungible, 20),
        Venison = new(ItemDefinitionId.Parse("venison"), ItemKind.Fungible, 100);
    private static readonly ItemDefinition Hammer = new(ItemDefinitionId.Parse("hammer"), ItemKind.Unique, 1);

    private readonly InventoryStore store = new();
    private readonly ItemContainers containers;
    private readonly Dictionary<EntityId, int> marks = [];
    private readonly Action<string> warn;
    private ulong tools = 1UL << 40;

    internal Packs(Action<string> warn) => (this.warn, containers) = (warn, new ItemContainers(store, Of));

    internal ItemContainers Containers => containers;
    void IContentRules.Warn(string what) => warn(what);
    string IContentRules.Write(Container container) => throw OnlyPeople();
    void IContentRules.Read(Container container, string written) => throw OnlyPeople();
    private static NotSupportedException OnlyPeople() => new("In the village only people hold anything, and the ledger has what they do.");

    /// <summary>Makes the pack of someone whose parts are being made, with these things in it.</summary>
    internal Container Open(EntityId owner, Held held)
    {
        Container pack = new(owner);
        List<ItemState> made = [];
        foreach (HeldTool tool in held.Tools)
        {
            EntityId entity = new(++tools);
            marks.Add(entity, tool.Mark);
            made.Add(new ItemState(entity, Of(ItemDefinitionId.Parse(tool.Item))));
        }
        containers.Restore(pack, new ContainerContents([.. held.Stacks.Select(stack => new InventoryStack(InventoryStackId.Parse(stack.Pile ?? stack.Item), ItemDefinitionId.Parse(stack.Item), stack.Quantity))], made));
        return pack;
    }

    internal Held Read(Container pack)
    {
        ContainerContents contents = containers.Read(pack);
        return new Held(
            [.. contents.Stacks.GroupBy(stack => stack.Definition.Value).OrderBy(kind => kind.Key, StringComparer.Ordinal).Select(kind => new HeldStack(kind.Key, kind.Aggregate(0UL, (sum, stack) => sum + stack.Quantity)))],
            [.. contents.UniqueItems.Select(item => new HeldTool(item.Definition.Id.Value, marks[item.Entity])).OrderBy(tool => tool.Mark)]);
    }

    /// <summary>The same pile by pile, and everything in the order in which it lies there again once this has been opened.</summary>
    internal Held ReadPiles(Container pack)
    {
        ContainerContents contents = containers.Read(pack);
        return new Held([.. contents.Stacks.Select(stack => new HeldStack(stack.Definition.Value, stack.Quantity, stack.Id.Value == stack.Definition.Value ? null : stack.Id.Value))],
            [.. contents.UniqueItems.Select(item => new HeldTool(item.Definition.Id.Value, marks[item.Entity]))]);
    }

    internal bool Has(Container pack, string tool) => store.View(pack.Owner).UniqueItems.Any(item => item.Definition.Value == tool);

    /// <summary>Moves one kind of thing.</summary>
    internal bool Move(Container from, Container to, string item, ulong quantity)
    {
        using ContainerEdit edit = containers.Edit();
        edit.Move(from, to, ItemDefinitionId.Parse(item), quantity, WhenFull.RefuseAll);
        return edit.Publish();
    }

    /// <summary>Uses up one of a kind of thing. False when there is none.</summary>
    internal bool Use(Container pack, string item)
    {
        if (Count(pack, item) == 0) return false;
        using ContainerEdit edit = containers.Edit();
        return edit.Use(pack, ItemDefinitionId.Parse(item), 1) && edit.Publish();
    }

    internal ulong Count(Container pack, string item) => containers.Read(pack).Stacks.Where(stack => stack.Definition.Value == item).Aggregate(0UL, (sum, stack) => sum + stack.Quantity);

    /// <summary>Fills up one kind of thing to this many, out of nowhere. False when there were as many.</summary>
    internal bool FillUp(Container pack, string item, ulong most)
    {
        ulong had = Count(pack, item);
        if (had >= most) return false;
        using ContainerEdit edit = containers.Edit();
        edit.Inventory.Grant(pack.Owner, Of(ItemDefinitionId.Parse(item)), InventoryStackId.Parse(item), most - had);
        return edit.Publish();
    }

    /// <summary>Lets go of the pack of someone whose parts are.</summary>
    internal void Close(Container pack)
    {
        using ContainerEdit edit = containers.Edit();
        foreach (EntityId tool in edit.Empty(pack)) marks.Remove(tool);
        edit.Remove(pack);
        edit.Publish();
    }

    private static ItemDefinition Of(ItemDefinitionId id) => id == Hammer.Id ? Hammer : id == Venison.Id ? Venison : id == Bandage.Id ? Bandage : id == Venom.Id ? Venom : Goods.Of(id);
}
