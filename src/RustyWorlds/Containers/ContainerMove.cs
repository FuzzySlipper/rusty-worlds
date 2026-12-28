using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>What a move or an addition does when not everything fits, or a move's source holds less than was asked for.</summary>
public enum WhenFull
{
    /// <summary>All of it goes or none does, and the edit it belongs to isn't published.</summary>
    RefuseAll,

    /// <summary>As much as fits goes. The rest stays where it is, or isn't added.</summary>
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

    /// <summary>The container doesn't let go of it (<see cref="Container.LetsGo(InventoryStack)"/>).</summary>
    Kept,

    /// <summary>A container still holds something, so it can't be removed.</summary>
    NotEmpty,

    /// <summary>An earlier part of the same edit was refused.</summary>
    EditRefused,

    /// <summary>There is no such container, or nobody who carries one.</summary>
    NotThere,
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

/// <summary>What putting new items into a container does once its edit is published.</summary>
public sealed class ContainerAddition
{
    internal ContainerAddition(ulong wanted, ulong added, ContainerStop stop, IReadOnlyList<InventoryStack> stacks)
    {
        Wanted = wanted;
        Added = added;
        Stop = stop;
        Stacks = stacks;
    }

    /// <summary>How many the game wanted to put in.</summary>
    public ulong Wanted { get; }

    /// <summary>How many go in. It is zero when the addition was refused.</summary>
    public ulong Added { get; }

    /// <summary>The first thing that kept the rest out, or None when all of them go in.</summary>
    public ContainerStop Stop { get; }

    /// <summary>Which stacks they go to, new or not, each with how many it gets, in the order they fill.</summary>
    public IReadOnlyList<InventoryStack> Stacks { get; }
}
