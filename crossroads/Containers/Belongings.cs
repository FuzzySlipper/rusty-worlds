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
/// <param name="food">Up to which day food is good, in a scene where it goes off.</param>
/// <param name="wear">How worn single things are, in a scene where people wear and hold them. What is worn takes no place in the pack then.</param>
/// <param name="histories">What becomes of whatever is followed, in a scene where anything is.</param>
/// <param name="lights">The lights, in a scene where they burn down.</param>
internal class Belongings(EntityStore entities, Ownership whose, ItemMarks marks, Func<ItemDefinitionId, ItemDefinition> of, ulong carries, Action<string> warn, Tally? tally = null, GoesOff? food = null, WearsOut? wear = null, Lights? lights = null, Histories? histories = null) : IContentRules
{
    /// <summary>What becomes of anything that is put down.</summary>
    internal const string Bag = "bag";

    internal ItemContainers Containers { get; } = new(new InventoryStore(), of, food, marks, tally, [.. new IFollowsItems?[] { wear, lights }.OfType<IFollowsItems>()]) { Histories = histories };

    /// <summary>What else there is to say of something, for whoever types.</summary>
    internal Func<Lot, string>? Says { get; set; }
    string IContentRules.More(in Lot lot) => Says?.Invoke(lot) ?? "";

    /// <summary>How much more somebody can carry than anybody else, for what they wear.</summary>
    internal Func<ActorId, ulong>? Pockets { get; set; }

    /// <inheritdoc/>
    public virtual Container Make(EntityId owner, string thing) => new(owner);

    /// <summary>What new food is given along, so that it is fresh today, or null for whatever keeps.</summary>
    internal object? Fresh(ItemDefinitionId item) => food?.Fresh(item);

    /// <summary>Whether something has gone off.</summary>
    internal bool IsOff(in Lot lot) => GoodUntil(lot) is not null && food!.IsOff(new(lot.In, lot.Stack!));

    /// <summary>Whether a stack that lies somewhere has gone off.</summary>
    internal bool HasGoneOff(Container container, InventoryStack stack) => food?.IsOff(new(container.Owner, stack.Id)) == true;

    /// <summary>The last day on which something is good, or null when it keeps. Of several on one line it is the one that is used first.</summary>
    internal long? GoodUntil(in Lot lot) => lot.Stack is null ? null : food?.GoodUntil(new(lot.In, lot.Stack));

    internal ulong Weighs(ItemDefinitionId item) => of(item).CapacityCosts.Where(cost => cost.Metric == Goods.Weight).Aggregate(0ul, (sum, cost) => sum + cost.Units);

    /// <summary>Somebody's pack with what was written of it, and with so many places if it has any. What lies in one that is laid ready is spent last, and one on which the hotbar has something else is filled last.</summary>
    internal Container Open(EntityId owner, ActorId who, string written, int places = 0, Func<int, bool>? laidReady = null, Func<int, bool>? isTaken = null)
    {
        // They are named as stacks are anywhere else, so one that goes into a chest is nothing special there.
        Pack pack = new(owner, who, whose, () => carries + (Pockets?.Invoke(who) ?? 0), food, laidReady, isTaken) { WearsApart = wear is not null, Slots = places == 0 ? null : [.. Enumerable.Range(1, places).Select(place => InventoryStackId.Parse($"stack.{place}"))] };
        Read(pack, written);
        return pack;
    }

    /// <summary>Lets go of a pack along with whoever carried it.</summary>
    internal void Close(Container pack) => Gone(Containers.Retire(pack));

    /// <summary>Puts new things into something, as many as fit. They are whoever's that is.</summary>
    internal void Put(ContainerEdit edit, Container into, ItemDefinition item, ulong count)
    {
        if (item.Kind == ItemKind.Fungible) edit.Add(into, item.Id, count, WhenFull.MoveWhatFits, Fresh(item.Id));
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

    /// <summary>How many there are that somebody would buy for new: none that is worn or has been lit.</summary>
    internal ulong HasNew(Container container, ItemDefinition item) => item.Kind == ItemKind.Fungible ? Has(container, item)
        : (ulong)Containers.Read(container).UniqueItems.Count(one => one.Definition.Id == item.Id && wear?.Used(one.Entity) is null or 0 && lights?.Read(one.Entity) is null);

    /// <summary>Everything in a container by its kinds, such as "2 bread, 5 coin".</summary>
    internal static string Say(IEnumerable<(ItemDefinitionId Item, ulong Count)> lots)
    {
        string all = string.Join(", ", lots.GroupBy(lot => lot.Item.Value).OrderBy(kind => kind.Key, StringComparer.Ordinal).Select(kind => $"{kind.Aggregate(0UL, (sum, lot) => sum + lot.Count)} {kind.Key}"));
        return all.Length == 0 ? "nothing" : all;
    }

    // What a save has of it: each stack with its name, what it is, how many, whose and until which day it is good, and each single thing with a star. One that is worn or not as new has
    // more: in which places it is worn, how much of it is used up, and for a light whether it is lit, how long it burns and since when, and until when it is dark. What is followed has its name at the very end, after an exclamation mark.

    public string Write(Container container)
    {
        ContainerContents contents = Containers.Read(container);
        return string.Join(';', contents.Stacks.Select(stack => $"{stack.Id.Value},{stack.Definition.Value},{stack.Quantity},{whose.Write(marks.Of(new StackPlace(container.Owner, stack.Id)))}{(food?.GoodUntil(new(container.Owner, stack.Id)) is long day ? $",{day}" : "")}{Called(histories?.NameOf(new StackPlace(container.Owner, stack.Id)))}")
            .Concat(contents.UniqueItems.Select(item => $"*,{item.Definition.Id.Value},1,{whose.Write(marks.Of(item.Entity))}{Known(contents, item.Entity)}{Called(histories?.NameOf(item.Entity))}")));

        static string Called(string? name) => name is null ? "" : $"!{name}";
    }

    private string Known(ContainerContents contents, EntityId item)
    {
        string worn = string.Join(' ', contents.Worn.Where(one => one.Item == item).Select(one => one.Slot.Value));
        ulong used = wear?.Used(item) ?? 0;
        LightState? light = lights?.Read(item);
        // Each part by itself, for one text inside another goes by the language of the machine, and there a comma may stand in a number.
        string burns = light is LightState its ? string.Create(CultureInfo.InvariantCulture, $",{(its.IsLit ? 1 : 0)} {its.Left:R} {its.Since:R} {its.DarkUntil:R}") : "";
        return worn.Length == 0 && used == 0 && light is null ? "" : string.Create(CultureInfo.InvariantCulture, $",{worn},{used}{burns}");
    }

    public void Read(Container container, string written)
    {
        string[][] named = [.. written.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split('!', 2))];
        string[][] rows = [.. named.Select(row => row[0].Split(','))];
        string[][] single = [.. rows.Where(row => row[0] == "*")];
        ItemState[] ones = [.. single.Select(One)];
        Containers.Restore(container, new(
            [.. rows.Where(row => row[0] != "*").Select(row => new InventoryStack(InventoryStackId.Parse(row[0]), ItemDefinitionId.Parse(row[1]), ulong.Parse(row[2], CultureInfo.InvariantCulture)))],
            ones)
        {
            Worn = [.. single.SelectMany((row, i) => row.Length < 5 ? [] : row[4].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(place => new EquipmentAssignment(EquipmentSlotId.Parse(place), ones[i].Entity)))],
        });
        for (int i = 0; i < single.Length; i++)
        {
            if (single[i].Length > 5) wear?.Set(ones[i].Entity, ulong.Parse(single[i][5], CultureInfo.InvariantCulture));
            if (single[i].Length > 6 && single[i][6].Split(' ') is [string lit, .. string[] times] && times.Select(time => double.Parse(time, CultureInfo.InvariantCulture)).ToArray() is [double left, double since, double dark])
                lights?.Set(container, ones[i].Entity, ones[i].Definition.Id, new(lit == "1", left, since, dark));
        }
        int next = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            string[] row = rows[i];
            string? name = named[i].Length > 1 ? named[i][1] : null;
            if (row[0] == "*")
            {
                histories?.Set(ones[next++].Entity, name);
                continue;
            }
            StackPlace stack = new(container.Owner, InventoryStackId.Parse(row[0]));
            histories?.Set(stack, name);
            marks.Set(stack, whose.ReadMark(row[3]));
            if (row.Length > 4) food?.Set(stack, long.Parse(row[4], CultureInfo.InvariantCulture));
        }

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

    private sealed class Pack(EntityId owner, ActorId who, Ownership whose, Func<ulong> carries, GoesOff? food, Func<int, bool>? laidReady, Func<int, bool>? isTaken) : Container(owner)
    {
        /// <summary>A thing never hides behind what they have put on the hotbar, as long as there is another place for it.</summary>
        public override IEnumerable<InventoryStackId> FillOrder(InventoryView contents, InventoryStack arriving) =>
            isTaken is null || Slots is not { } places ? base.FillOrder(contents, arriving) : base.FillOrder(contents, arriving).OrderBy(stack => Enumerable.Range(1, places.Count).Any(place => places[place - 1] == stack && isTaken(place)));

        public override ulong? Limit(CapacityMetricId measure) => measure == Goods.Weight ? carries() : null;

        /// <summary>They pay with their own, and feed the fox with it, the oldest first. What the hotbar asks for by its place is the last of it to go.</summary>
        public override IEnumerable<InventoryStack> EmptyOrder(InventoryView contents) =>
            whose.OwnFirst(who, this, laidReady is null || Slots is not { } places ? food is null ? contents.Stacks : [.. food.OldestFirst(Owner, contents.Stacks)]
                : [.. (food?.OldestFirst(Owner, contents.Stacks) ?? contents.Stacks).OrderBy(stack => Enumerable.Range(1, places.Count).Any(place => places[place - 1] == stack.Id && laidReady(place)))]);
    }
}
