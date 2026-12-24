using System.Globalization;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace RustyWorlds.Tests.Handling;

/// <summary>What the cottage has to eat and to carry, and how it writes it down. It knows of a stack who made it, and keeps those apart.</summary>
internal sealed class Larder : IContentRules
{
    internal static readonly CapacityMetricId Weight = CapacityMetricId.Parse("weight");
    internal static readonly ItemDefinition Apple = Stacked("apple", 10), Coin = Stacked("coin", 100, 0), Anvil = Stacked("anvil", 1, 50),
        Hammer = new(ItemDefinitionId.Parse("hammer"), ItemKind.Unique, 1, capacityCosts: [new(Weight, 4)]);
    private static readonly Dictionary<ItemDefinitionId, ItemDefinition> Kinds = new[] { Apple, Coin, Anvil, Hammer }.ToDictionary(item => item.Id);

    internal static readonly Use Look = new(new("search", "Looks what is in it."), "Look inside"), Empty = Look with { Words = "Look inside (empty)" }, Search = new(new("search", "Looks what they have."), "Search"),
        Whole = new(new("take", "Takes it along."), "Take it");

    private readonly Cottage game;
    private ulong made = 1000;

    internal Larder(Cottage game) => (this.game, Containers) = (game, new ItemContainers(Store, id => Kinds[id], Makers));

    internal InventoryStore Store { get; } = new();
    internal ItemDetails<string> Makers { get; } = new();
    internal ItemContainers Containers { get; }

    /// <summary>What nobody may part with, as a quest has it.</summary>
    internal HashSet<string> Needed { get; } = [];
    internal List<EntityId> Destroyed { get; } = [];

    /// <summary>Gives somebody a pack that carries so much.</summary>
    internal Pack PackFor(ActorId who, ulong carries = 20)
    {
        Pack pack = new(game.Of(who).Entity, this) { Carries = carries };
        Containers.Restore(pack, new([], []));
        game.Of(who).Give(new HoldsThings(game.Contents, pack) { Look = Search });
        return pack;
    }

    internal HoldsThings Chest(params (ItemDefinition Item, ulong Count)[] first) => new(game.Contents) { Look = Look, LookEmpty = Empty, Fills = filling => Put(filling, first) };
    internal HoldsThings Bag(params (ItemDefinition Item, ulong Count)[] first) => new(game.Contents) { Look = Look, Whole = Whole, GoesWhenEmpty = true, Fills = first.Length == 0 ? null : filling => Put(filling, first) };

    internal void Put(in Filling filling, params (ItemDefinition Item, ulong Count)[] first)
    {
        foreach ((ItemDefinition item, ulong count) in first) Put(filling.Edit, filling.Container, item, count);
    }

    internal void Put(ContainerEdit edit, Container into, ItemDefinition item, ulong count, string? by = null)
    {
        if (item.Kind == ItemKind.Unique) edit.Inventory.MaterializeUnique(new ItemState(new EntityId(++made), item), into.Owner);
        else edit.Add(into, item.Id, count, WhenFull.RefuseAll, by);
    }

    internal void Put(Container into, ItemDefinition item, ulong count, string? by = null)
    {
        using ContainerEdit edit = Containers.Edit();
        Put(edit, into, item, count, by);
        Assert.True(edit.Publish());
    }

    /// <summary>What is in it, such as "apple 3, apple 2 by Mara, hammer".</summary>
    internal string In(Container container)
    {
        List<Lot> lots = [];
        game.Contents.Fill(container, lots);
        return string.Join(", ", lots.Select(lot => lot.Stack is null ? lot.Item.Value : $"{lot.Item.Value} {lot.Count}{(Makers.TryGet(new(lot.In, lot.Stack), out string? by) ? $" by {by}" : "")}"));
    }

    internal string In(string thing) => game.Contents.TryGet(thing, out HoldsThings? its) ? In(its.Container) : "nothing here";

    /// <summary>One of its lots, by what it is and who made it.</summary>
    internal Lot Lot(Container container, string item, string? by = null)
    {
        List<Lot> lots = [];
        game.Contents.Fill(container, lots);
        return lots.First(lot => lot.Item.Value == item && (lot.Stack is null ? null : Makers.TryGet(new(lot.In, lot.Stack), out string? its) ? its : null) == by);
    }

    internal Lot Lot(string thing, string item, string? by = null) => game.Contents.TryGet(thing, out HoldsThings? its) ? Lot(its.Container, item, by) : throw new InvalidOperationException($"'{thing}' isn't here.");

    public string Write(Container container)
    {
        ContainerContents contents = Containers.Read(container);
        return string.Join(';', contents.Stacks.Select(stack => $"{stack.Id.Value},{stack.Definition.Value},{stack.Quantity},{(Makers.TryGet(new(container.Owner, stack.Id), out string? by) ? by : "")}")
            .Concat(contents.UniqueItems.Select(item => $"*,{item.Definition.Id.Value}")));
    }

    public void Read(Container container, string written)
    {
        string[][] rows = [.. written.Split(';').Select(row => row.Split(','))];
        Containers.Restore(container, new(
            [.. rows.Where(row => row[0] != "*").Select(row => new InventoryStack(InventoryStackId.Parse(row[0]), ItemDefinitionId.Parse(row[1]), ulong.Parse(row[2], CultureInfo.InvariantCulture)))],
            [.. rows.Where(row => row[0] == "*").Select(row => new ItemState(new EntityId(++made), Kinds[ItemDefinitionId.Parse(row[1])]))]));
        foreach (string[] row in rows) if (row[0] != "*" && row[3].Length > 0) Makers.Set(new(container.Owner, InventoryStackId.Parse(row[0])), row[3]);
    }

    public void Gone(IReadOnlyList<EntityId> items) => Destroyed.AddRange(items);
    public string? KindOf(in Lot lot) => lot.Item == Anvil.Id ? null : "bag";
    public void Warn(string what) => game.Warned.Add(what);

    private static ItemDefinition Stacked(string id, ulong most, ulong weight = 1) => new(ItemDefinitionId.Parse(id), ItemKind.Fungible, most, capacityCosts: weight == 0 ? null : [new(Weight, weight)]);

    internal sealed class Pack(EntityId owner, Larder larder) : Container(owner)
    {
        internal ulong Carries { get; set; }
        public override ulong? Limit(CapacityMetricId measure) => Carries;
        public override bool LetsGo(InventoryStack stack) => !larder.Needed.Contains(stack.Definition.Value);
        public override bool LetsGo(UniqueInventoryItem item) => !larder.Needed.Contains(item.Definition.Value);
    }
}
