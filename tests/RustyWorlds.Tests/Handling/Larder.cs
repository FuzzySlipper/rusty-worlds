using System.Globalization;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace RustyWorlds.Tests.Handling;

/// <summary>What the cottage has to eat and to carry, and how it writes it down. It knows of a stack who made it, and keeps those apart.</summary>
internal sealed class Larder : IContentRules, IHistoryRules
{
    internal static readonly CapacityMetricId Weight = CapacityMetricId.Parse("weight");
    internal static readonly ItemDefinition Apple = Stacked("apple", 10), Coin = Stacked("coin", 100, 0), Anvil = Stacked("anvil", 1, 50),
        Hammer = new(ItemDefinitionId.Parse("hammer"), ItemKind.Unique, 1, capacityCosts: [new(Weight, 4)], equipment: new ItemEquipmentPolicy(1)), Torch = Stacked("torch", 5),
        Drug = new(ItemDefinitionId.Parse("drug"), ItemKind.Unique, 1), Book = new(ItemDefinitionId.Parse("book"), ItemKind.Unique, 1);

    /// <summary>What is worn and held: a ring of which nobody wears two, a pike that takes both hands, and lights.</summary>
    internal static readonly ItemDefinition Coat = Worn("coat", "clothes"), Cloak = Worn("cloak", "clothes"), Sword = Worn("sword", "weapon"), Pike = Worn("pike", "weapon light", 2), Ring = Worn("ring", "ring", group: "ring"),
        Brand = Worn("brand", "light"), Lantern = Worn("lantern", "light"), Oil = Stacked("oil", 10), Stub = Stacked("stub", 10, 0);
    private static readonly Dictionary<ItemDefinitionId, ItemDefinition> Kinds = new[] { Apple, Coin, Anvil, Hammer, Torch, Drug, Book, Coat, Cloak, Sword, Pike, Ring, Brand, Lantern, Oil, Stub }.ToDictionary(item => item.Id);

    private static ItemDefinition Worn(string id, string sort, ushort takes = 1, string? group = null) => new(ItemDefinitionId.Parse(id), ItemKind.Unique, 1, sort.Split(' ').Select(ItemClassificationId.Parse),
        [new(Weight, 2)], new ItemEquipmentPolicy(takes, group is null ? null : EquipmentExclusivityId.Parse(group)));

    internal static readonly Use Look = new(new("search", "Looks what is in it."), "Look inside"), Empty = Look with { Words = "Look inside (empty)" }, Search = new(new("search", "Looks what they have."), "Search"),
        Whole = new(new("take", "Takes it along."), "Take it");

    private readonly Cottage game;
    private ulong made = 1000;

    internal Larder(Cottage game, bool counts, bool told, IReadOnlyList<History>? histories = null, bool follows = true)
    {
        (this.game, Tally) = (game, new(() => Day));
        // A torch burns for five hours and a lantern for ten, and each oil is good for four.
        Lights = new Lights(() => game.Village.Roster.Now, item => item == Torch.Id ? new(5) { Becomes = Brand.Id } : item == Brand.Id ? new(5) { IsUsedUp = true, Leaves = Stub.Id }
            : item == Lantern.Id ? new(10) { Burns = Oil.Id, Each = 4 } : null) { Told = told ? BurntDown.Add : null };
        Histories = new Histories(this, histories);
        Containers = new ItemContainers(Store, id => Kinds[id], Makers, Marks, counts ? Tally : null, [Wear, Lights]) { Histories = follows ? Histories : null };
    }

    /// <summary>What has come and gone, in a game that counts it.</summary>
    internal Tally Tally { get; }
    internal long Day { get; set; }

    /// <summary>What has become of whatever a test follows.</summary>
    internal Histories Histories { get; }

    internal string? NameOf(in Lot lot) => lot.Unique is EntityId item ? Histories.NameOf(item) : Histories.NameOf(new StackPlace(lot.In, lot.Stack!));

    /// <summary>Whether this game forgets to write a name down.</summary>
    internal bool Forgets { get; set; }
    string IHistoryRules.Call(in Holder who) => who.Thing ?? game.Names.GetValueOrDefault(who.Person!.Value, "somebody");
    string IHistoryRules.Call(in Spot where) => where.Place;

    internal InventoryStore Store { get; } = new();
    internal ItemDetails<string> Makers { get; } = new();
    internal ItemMarks Marks { get; } = new();

    /// <summary>A sword takes ten blows, and a lantern three.</summary>
    internal WearsOut Wear { get; } = new(item => item == Sword.Id ? 10 : item == Lantern.Id ? 3 : null);
    internal Lights Lights { get; }
    internal List<BurntDown> BurntDown { get; } = [];

    /// <summary>Things in which a light goes on burning.</summary>
    internal HashSet<string> Stands { get; } = [];
    internal ItemContainers Containers { get; }

    /// <summary>What nobody may part with, as a quest has it.</summary>
    internal HashSet<string> Needed { get; } = [];
    internal List<EntityId> Destroyed { get; } = [];

    /// <summary>How much a thing holds, of those that don't hold any amount.</summary>
    internal Dictionary<string, ulong> Most { get; } = [];
    /// <summary>Whether what was written of a thing has been spoilt.</summary>
    internal bool Unreadable { get; set; }
    public Container Make(EntityId owner, string thing) => Most.TryGetValue(thing, out ulong most) ? new Pack(owner, this) { Carries = most } : new Container(owner) { KeepsLit = Stands.Contains(thing) };

    /// <summary>A new thing like no other, for a deal.</summary>
    internal ItemState New(ItemDefinition item) => new(new EntityId(++made), item);

    /// <summary>Gives somebody a pack that carries so much, with so many places if it has any.</summary>
    internal Pack PackFor(ActorId who, ulong carries = 20, int places = 0, PackLayout? layout = null, string written = "", bool apart = false)
    {
        Pack pack = new(game.Of(who).Entity, this) { WearsApart = apart, Carries = carries, Whose = who, Slots = places == 0 ? null : [.. Enumerable.Range(1, places).Select(place => InventoryStackId.Parse($"place.{place}"))] };
        if (written.Length == 0) Containers.Restore(pack, new([], []));
        else Read(pack, written);
        game.Of(who).Give(pack.Its = new HoldsThings(game.Contents, pack, who) { Look = Search, Layout = layout, IsList = layout is null });
        return pack;
    }

    /// <summary>Something that lights are set down in, and that is known as soon as it is here.</summary>
    internal HoldsThings Post() => new(game.Contents) { Look = Look, IsList = true, GoesWhenEmpty = true, KnownAtOnce = true };

    /// <summary>A chest that is shown as a list, and one with places, as they are when a game says nothing.</summary>
    internal HoldsThings Chest(params (ItemDefinition Item, ulong Count)[] first) => new(game.Contents) { Look = Look, LookEmpty = Empty, IsList = true, Fills = filling => Put(filling, first) };
    internal HoldsThings Placed(params (ItemDefinition Item, ulong Count)[] first) => new(game.Contents) { Look = Look, LookEmpty = Empty, Fills = filling => Put(filling, first) };
    internal HoldsThings Bag(params (ItemDefinition Item, ulong Count)[] first) => new(game.Contents) { Look = Look, Whole = Whole, GoesWhenEmpty = true, Fills = first.Length == 0 ? null : filling => Put(filling, first) };

    internal void Put(in Filling filling, params (ItemDefinition Item, ulong Count)[] first)
    {
        foreach ((ItemDefinition item, ulong count) in first) Put(filling.Edit, filling.Container, item, count);
    }

    internal void Put(ContainerEdit edit, Container into, ItemDefinition item, ulong count, string? by = null, Mark? mark = null)
    {
        if (item.Kind == ItemKind.Unique)
        {
            edit.Inventory.MaterializeUnique(new ItemState(new EntityId(++made), item), into.Owner);
            if (mark is Mark its) edit.SetMark(new EntityId(made), its);
        }
        else edit.Add(into, item.Id, count, WhenFull.RefuseAll, by, mark);
    }

    internal void Put(Container into, ItemDefinition item, ulong count, string? by = null, Mark? mark = null)
    {
        using ContainerEdit edit = Containers.Edit();
        Put(edit, into, item, count, by, mark);
        Assert.True(edit.Publish());
    }

    /// <summary>Puts one in that is counted, whatever it is.</summary>
    internal void PutNew(Container into, ItemDefinition item)
    {
        using ContainerEdit edit = Containers.Edit();
        if (item.Kind == ItemKind.Unique) edit.AddUnique(into, New(item));
        else edit.Add(into, item.Id, 1, WhenFull.RefuseAll);
        Assert.True(edit.Publish());
    }

    /// <summary>What is in it, such as "apple 3, apple 2 by Mara, hammer".</summary>
    internal string In(Container container)
    {
        ContainerContents contents = Containers.Read(container);
        return string.Join(", ", contents.Stacks.Select(stack => $"{stack.Definition.Value} {stack.Quantity}{(Makers.TryGet(new(container.Owner, stack.Id), out string? by) ? $" by {by}" : "")}")
            .Concat(contents.UniqueItems.Select(item => item.Definition.Id.Value)));
    }

    internal string In(string thing) => game.Contents.TryGet(thing, out HoldsThings? its) ? In(its.Container) : "nothing here";

    /// <summary>One of its lots, by what it is and who made it.</summary>
    internal Lot Lot(Pack pack, string item, string? by = null) => Lot(pack.Its!, item, by);
    internal Lot Lot(HoldsThings holds, string item, string? by = null)
    {
        return holds.Lots.First(lot => lot.Item.Value == item && (lot.Stack is null ? null : Makers.TryGet(new(lot.In, lot.Stack), out string? its) ? its : null) == by);
    }

    internal Lot Lot(string thing, string item, string? by = null) => game.Contents.TryGet(thing, out HoldsThings? its) ? Lot(its, item, by) : throw new InvalidOperationException($"'{thing}' isn't here.");

    public string Write(Container container)
    {
        ContainerContents contents = Containers.Read(container);
        return string.Join(';', contents.Stacks.Select(stack => $"{stack.Id.Value},{stack.Definition.Value},{stack.Quantity},{(Makers.TryGet(new(container.Owner, stack.Id), out string? by) ? by : "")}{Written(Marks.Of(new StackPlace(container.Owner, stack.Id)))}{Called(Histories.NameOf(new StackPlace(container.Owner, stack.Id)))}")
            .Concat(contents.UniqueItems.Select(item => $"*,{item.Definition.Id.Value}{Written(Marks.Of(item.Entity))}{Known(item.Entity)}{Called(Histories.NameOf(item.Entity))}")));

        string Called(string? name) => name is null || Forgets ? "" : $"!{name}";

        // What else is known of a single thing, for the few that have anything of the kind.
        string Known(EntityId item)
        {
            string places = string.Join(' ', contents.Worn.Where(one => one.Item == item).Select(one => one.Slot.Value));
            string light = Lights.Read(item) is LightState its ? string.Create(CultureInfo.InvariantCulture, $"{its.IsLit} {its.Left:R} {its.Since:R} {its.DarkUntil:R}") : "";
            return places.Length == 0 && light.Length == 0 && Wear.Used(item) == 0 ? "" : $"~{places}~{Wear.Used(item)}~{light}";
        }

        string Written(Mark mark) => mark == Mark.None ? "" : $",{game.Ownership!.Write(mark)}";
    }

    public void Read(Container container, string written)
    {
        if (Unreadable) throw new FormatException("ink on it");
        // What is followed has its name at the end.
        string?[] names = [.. written.Split(';').Select(row => row.Split('!') is [_, string name] ? name : null)];
        written = string.Join(';', written.Split(';').Select(row => row.Split('!')[0]));
        string[][] rows = [.. written.Split(';').Select(row => row.Split('~')[0].Split(','))];
        string[][] known = [.. written.Split(';').Where(row => row[0] == '*').Select(row => row.Split('~'))];
        ItemState[] ones = [.. rows.Where(row => row[0] == "*").Select(One)];
        Containers.Restore(container, new(
            [.. rows.Where(row => row[0] != "*").Select(row => new InventoryStack(InventoryStackId.Parse(row[0]), ItemDefinitionId.Parse(row[1]), ulong.Parse(row[2], CultureInfo.InvariantCulture)))],
            ones) { Worn = [.. ones.SelectMany((one, i) => known[i].Length < 2 ? [] : known[i][1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(place => new EquipmentAssignment(EquipmentSlotId.Parse(place), one.Entity)))] });
        for (int i = 0; i < ones.Length; i++)
        {
            if (known[i].Length < 2) continue;
            Wear.Set(ones[i].Entity, ulong.Parse(known[i][2], CultureInfo.InvariantCulture));
            if (known[i][3].Split(' ') is [var lit, var left, var since, var dark])
                Lights.Set(container, ones[i].Entity, ones[i].Definition.Id, new(bool.Parse(lit), double.Parse(left, CultureInfo.InvariantCulture), double.Parse(since, CultureInfo.InvariantCulture), double.Parse(dark, CultureInfo.InvariantCulture)));
        }
        int single = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            string[] row = rows[i];
            if (row[0] == "*")
            {
                Histories.Set(ones[single++].Entity, names[i]);
                continue;
            }
            StackPlace stack = new(container.Owner, InventoryStackId.Parse(row[0]));
            Histories.Set(stack, names[i]);
            if (row[3].Length > 0) Makers.Set(stack, row[3]);
            if (row.Length > 4) Marks.Set(stack, game.Ownership!.ReadMark(row[4]));
        }

        ItemState One(string[] row)
        {
            ItemState item = new(new EntityId(++made), Kinds[ItemDefinitionId.Parse(row[1])]);
            if (row.Length > 2) Marks.Set(item.Entity, game.Ownership!.ReadMark(row[2]));
            return item;
        }
    }

    public void Gone(IReadOnlyList<EntityId> items) => Destroyed.AddRange(items);
    public string? KindOf(in Lot lot) => lot.Item == Anvil.Id ? null : "bag";
    public void Warn(string what) => game.Warned.Add(what);

    private static ItemDefinition Stacked(string id, ulong most, ulong weight = 1) => new(ItemDefinitionId.Parse(id), ItemKind.Fungible, most, capacityCosts: weight == 0 ? null : [new(Weight, weight)]);

    internal sealed class Pack(EntityId owner, Larder larder) : Container(owner)
    {
        internal ActorId? Whose { get; init; }
        internal HoldsThings? Its { get; set; }

        /// <summary>How many stacks it has room for, or null for any number.</summary>
        internal int? Only { get; set; }

        /// <summary>Which places are filled only when no other is free.</summary>
        internal Func<InventoryStackId, bool> Last { get; set; } = _ => false;

        /// <summary>Which places are emptied last.</summary>
        internal Func<InventoryStackId, bool> Ready { get; set; } = _ => false;
        public override IEnumerable<InventoryStackId> FillOrder(InventoryView contents, InventoryStack arriving) => (Slots is null ? base.FillOrder(contents, arriving) : base.FillOrder(contents, arriving).OrderBy(Last)).TakeWhile(id => Only is null || contents.Stacks.Count < Only || contents.Stacks.Any(held => held.Id == id));
        public override IEnumerable<InventoryStack> EmptyOrder(InventoryView contents) => larder.game.Ownership is Ownership those && Whose is ActorId who ? those.OwnFirst(who, this, contents.Stacks) : contents.Stacks.OrderBy(stack => Ready(stack.Id));
        internal ulong Carries { get; set; }
        public override ulong? Limit(CapacityMetricId measure) => Carries;

        /// <summary>One stack that has to stay, though others of the same kind may go.</summary>
        internal InventoryStackId? Stays { get; set; }
        public override bool LetsGo(InventoryStack stack) => !larder.Needed.Contains(stack.Definition.Value) && stack.Id != Stays;
        public override bool LetsGo(UniqueInventoryItem item) => !larder.Needed.Contains(item.Definition.Value);
    }
}
