namespace Crossroads.Containers;

/// <summary>What the pack, chest and corpse hold, as plain values any save can write.</summary>
internal sealed record Saved(SavedContainer Pack, SavedContainer Chest, SavedContainer Corpse)
{
    /// <summary>How the scene always starts: the chest is nearly full, and the corpse holds more than the pack can take.</summary>
    internal static Saved Start { get; } = new(
        new([new("slot.1", "apple", 9), new("slot.2", "coin", 5), new("slot.3", "torch", 2, 25)], []),
        new([new("hole.1", "apple", 4), new("hole.2", "torch", 6, 60), new("hole.3", "torch", 6, 10)], []),
        new([new("a", "apple", 3), new("b", "coin", 4), new("c", "torch", 1, 25), new("d", "torch", 2, 60)], [new(100, "lantern", 40)]));
}

internal sealed record SavedContainer(SavedStack[] Stacks, SavedItem[] Items);

/// <summary>One stack, with the minutes each torch in it has left to burn.</summary>
internal sealed record SavedStack(string Id, string Item, ulong Quantity, int? Minutes = null);

/// <summary>One lantern, with the minutes of oil in it.</summary>
internal sealed record SavedItem(ulong Entity, string Item, int Oil);
