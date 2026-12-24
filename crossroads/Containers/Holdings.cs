using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace Crossroads.Containers;

/// <summary>
/// A pack, a chest and a corpse, and what may be done with them. The chest takes or gives all that is asked or nothing,
/// and wants a coin for each thing taken out; the corpse gives and takes what fits.
/// </summary>
internal sealed class Holdings
{
    private const ulong PackWeight = 20, CorpseWeight = 16;

    private readonly InventoryStore store = new();
    private readonly ItemContainers containers;
    // How long torches last is a matter of the stack. A lantern is one thing, so its oil goes by its entity.
    private readonly ItemDetails<int> minutes = new();
    private readonly Dictionary<EntityId, int> oil = [];

    internal Holdings(Saved saved)
    {
        containers = new ItemContainers(store, Goods.Of, minutes);
        Restore(Pack, saved.Pack, PackWeight);
        Restore(Chest, saved.Chest, null);
        Restore(Corpse, saved.Corpse, CorpseWeight);
    }

    internal Container Pack { get; } = new(new EntityId(1)) { Slots = Places("slot", 6) };
    internal Container Chest { get; } = new Pigeonholes(new EntityId(2)) { Slots = Places("hole", 3) };
    internal Container Corpse { get; } = new(new EntityId(3));

    /// <summary>Changes whenever anything held does.</summary>
    internal ulong Revision => store.Revision;

    /// <summary>What came of the last thing done.</summary>
    internal string Outcome { get; private set; } = "";

    /// <summary>Why some of what was meant to go over then stayed where it was, or null when all of it went.</summary>
    internal string? Rest { get; private set; }

    internal Saved Save() => new(Read(Pack), Read(Chest), Read(Corpse));

    /// <summary>The next stack out of the chest, whole and paid for, or everything the pack can take from the corpse.</summary>
    internal void Take(Container from) => (_, Outcome, Rest) = Taking(from, really: true);

    /// <summary>Two apples from the pack, as the chest's rule or the corpse's has it.</summary>
    internal void Stow(Container to) => (_, Outcome, Rest) = Stowing(to, really: true);

    /// <summary>Why nothing at all would change hands, or null. It is tried in an edit that is then thrown away, so nothing changes.</summary>
    internal string? WhyNotTake(Container from) => WhyNot(Taking(from, really: false));
    internal string? WhyNotStow(Container to) => WhyNot(Stowing(to, really: false));

    /// <summary>Moves some of one kind of item, for so many coins from the pack for each that goes.</summary>
    internal ContainerMove Move(Container from, Container to, ItemDefinition item, ulong quantity, WhenFull whenFull, ulong price = 0)
    {
        ContainerMove move = Moving(from, to, item, quantity, whenFull, price, really: true, out Dealt dealt);
        (_, Outcome, Rest) = dealt;
        return move;
    }

    /// <summary>What came of a deal, or would have: whether anything changes hands, and why the rest doesn't.</summary>
    private readonly record struct Dealt(bool Goes, string Said, string? Rest = null);

    private Dealt Taking(Container from, bool really)
    {
        if (from == Chest)
        {
            if (store.View(Chest.Owner).Stacks is not [InventoryStack next, ..]) return new(false, "The chest is empty.");
            Moving(Chest, Pack, Goods.Of(next.Definition), next.Quantity, WhenFull.RefuseAll, 1, really, out Dealt dealt);
            return dealt;
        }
        using ContainerEdit edit = containers.Edit();
        ContainerMove move = edit.MoveAll(from, Pack, WhenFull.MoveWhatFits);
        if (really) edit.Publish();
        return new(move.Moved > 0, move.Wanted == 0 ? "There is nothing on the corpse." : Say(move, Pack), StaysBehind(move));
    }

    private Dealt Stowing(Container to, bool really)
    {
        Moving(Pack, to, Goods.Apple, 2, to == Chest ? WhenFull.RefuseAll : WhenFull.MoveWhatFits, 0, really, out Dealt dealt);
        return dealt;
    }

    private ContainerMove Moving(Container from, Container to, ItemDefinition item, ulong quantity, WhenFull whenFull, ulong price, bool really, out Dealt dealt)
    {
        using ContainerEdit edit = containers.Edit();
        ContainerMove move = edit.Move(from, to, item.Id, quantity, whenFull);
        bool paid = price == 0 || edit.Refusal != ContainerStop.None || edit.Use(Pack, Goods.Coin.Id, price * move.Moved);
        if (really) edit.Publish();
        dealt = new(paid && move.Moved > 0, paid ? Say(move, to) : $"That costs {price * move.Moved} coins, and you haven't got them.", StaysBehind(move));
        return move;
    }

    private static string? WhyNot(Dealt dealt) => dealt.Goes ? null : dealt.Said;

    private string Say(ContainerMove move, Container to) =>
        move.Moved == move.Wanted ? $"Moved {move.Moved}." : move.Moved > 0 ? $"Moved {move.Moved} of {move.Wanted} things. {StaysBehind(move)}" : $"{(to == Pack ? "You can take nothing more" : "Nothing more goes in")}: {move.Stop switch
        {
            ContainerStop.Limit => "it is too heavy",
            ContainerStop.Slots => "there is no space",
            _ => "there is none left",
        }}.";

    private static string? StaysBehind(ContainerMove move) => move.Moved == move.Wanted ? null : move.Stop switch
    {
        ContainerStop.Limit => "The rest is too heavy.",
        ContainerStop.Slots => "There is no space for the rest.",
        _ => "There are no more.",
    };

    private void Restore(Container container, SavedContainer saved, ulong? weight)
    {
        containers.Restore(container, new ContainerContents(
            [.. saved.Stacks.Select(stack => new InventoryStack(InventoryStackId.Parse(stack.Id), ItemDefinitionId.Parse(stack.Item), stack.Quantity))],
            [.. saved.Items.Select(item => new ItemState(new EntityId(item.Entity), Goods.Of(ItemDefinitionId.Parse(item.Item))))]),
            weight is ulong most ? [new InventoryCapacityLimit(Goods.Weight, most)] : null);
        foreach (SavedStack stack in saved.Stacks)
            if (stack.Minutes is int left) minutes.Set(new StackPlace(container.Owner, InventoryStackId.Parse(stack.Id)), left);
        foreach (SavedItem item in saved.Items) oil[new EntityId(item.Entity)] = item.Oil;
    }

    private SavedContainer Read(Container container)
    {
        ContainerContents contents = containers.Read(container);
        return new SavedContainer(
            [.. contents.Stacks.Select(stack => new SavedStack(stack.Id.Value, stack.Definition.Value, stack.Quantity,
                minutes.TryGet(new StackPlace(container.Owner, stack.Id), out int left) ? left : null))],
            [.. contents.UniqueItems.Select(item => new SavedItem(item.Entity.Value, item.Definition.Id.Value, oil[item.Entity]))]);
    }

    private static InventoryStackId[] Places(string name, int count) => [.. Enumerable.Range(1, count).Select(number => InventoryStackId.Parse($"{name}.{number}"))];

    /// <summary>The chest's own rule for how much fits: six of anything to a hole, however many would stack elsewhere.</summary>
    private sealed class Pigeonholes(EntityId owner) : Container(owner)
    {
        public override ulong StackLimit(ItemDefinition item) => 6;
    }
}
