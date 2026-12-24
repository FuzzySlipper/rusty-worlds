using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>What a move does when not everything fits, or the source holds less than was asked for.</summary>
public enum WhenFull
{
    /// <summary>All of it moves or none does, and the edit it belongs to isn't published.</summary>
    RefuseAll,

    /// <summary>As much as fits moves, and the rest stays where it is.</summary>
    MoveWhatFits,
}

/// <summary>Why a move stopped short, or why an edit won't be published.</summary>
public enum ContainerStop
{
    None,

    /// <summary>The source holds less than was asked for.</summary>
    SourceShort,

    /// <summary>The container doesn't take this kind of item.</summary>
    NotTaken,

    /// <summary>The container is at its limit for a measure, such as weight.</summary>
    Limit,

    /// <summary>No stack has space, and there is no slot for another.</summary>
    Slots,

    /// <summary>A unique item is equipped. Unequip it first, in the same edit.</summary>
    Equipped,

    /// <summary>A container still holds something, so it can't be removed.</summary>
    NotEmpty,

    /// <summary>An earlier part of the same edit was refused.</summary>
    EditRefused,
}

/// <summary>Part or all of one stack going to one stack in the other container.</summary>
public readonly record struct StackMove(ItemDefinitionId Item, InventoryStackId From, InventoryStackId To, ulong Quantity);

/// <summary>What one move does once its edit is published.</summary>
public sealed class ContainerMove
{
    internal ContainerMove(ulong wanted, ulong moved, ContainerStop stop, IReadOnlyList<StackMove> stacks, IReadOnlyList<UniqueInventoryItem> uniqueItems)
    {
        Wanted = wanted;
        Moved = moved;
        Stop = stop;
        Stacks = stacks;
        UniqueItems = uniqueItems;
    }

    /// <summary>How many were asked for, counting each unique item as one.</summary>
    public ulong Wanted { get; }

    /// <summary>How many go. It is zero when the move was refused.</summary>
    public ulong Moved { get; }

    /// <summary>The first thing that kept the rest from going, or None when everything asked for goes.</summary>
    public ContainerStop Stop { get; }

    /// <summary>Which stacks gave and received, in the order it was done.</summary>
    public IReadOnlyList<StackMove> Stacks { get; }

    /// <summary>The unique items that go, still the same entities.</summary>
    public IReadOnlyList<UniqueInventoryItem> UniqueItems { get; }
}
