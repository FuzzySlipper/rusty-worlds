using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>One line of what a container holds: a stack, or a single item that is like no other.</summary>
/// <param name="In">Whose container it is in (<see cref="Container.Owner"/>).</param>
/// <param name="Item">What it is.</param>
/// <param name="Count">How many there are of it.</param>
public readonly record struct Lot(EntityId In, ItemDefinitionId Item, ulong Count)
{
    /// <summary>Which stack, or null for a single item.</summary>
    public InventoryStackId? Stack { get; init; }

    /// <summary>Which single item, or null for a stack.</summary>
    public EntityId? Unique { get; init; }

    /// <summary>Whether this is the same lot, however many there are of it now.</summary>
    public bool Is(in Lot other) => In == other.In && Item == other.Item && Stack == other.Stack && Unique == other.Unique;

    internal static Lot Of(EntityId owner, InventoryStack stack) => new(owner, stack.Definition, stack.Quantity) { Stack = stack.Id };
    internal static Lot Of(EntityId owner, UniqueInventoryItem item) => new(owner, item.Definition, 1) { Unique = item.Entity };
}

/// <summary>How much somebody means of what a container holds: so many of one lot, or everything in it.</summary>
/// <param name="Of">Which lot, or null for everything.</param>
/// <param name="Many">How many of it.</param>
public readonly record struct Portion(Lot? Of, ulong Many)
{
    /// <summary>All of a lot.</summary>
    public Portion(Lot of) : this(of, of.Count) { }

    public static Portion Everything => default;
}

/// <summary>So many of one kind of item that went from one container to another.</summary>
public readonly record struct Handed(ItemDefinitionId Item, ulong Count, EntityId From, EntityId To)
{
    /// <summary>Which stack it is now, or which single item.</summary>
    public InventoryStackId? Stack { get; init; }
    public EntityId? Unique { get; init; }
}

/// <summary>What changed hands in one use, and what didn't.</summary>
public sealed class Handover
{
    private readonly List<Handed> went = [];

    public IReadOnlyList<Handed> Went => went;

    /// <summary>How many stayed where they were though they were meant to go, and why, in a sentence.</summary>
    public ulong Stayed { get; private set; }
    public string? WhyStayed { get; private set; }

    /// <summary>What was put down, by <see cref="Playing.Thing.Id"/>, if anything was.</summary>
    public string? PutDown { get; internal set; }

    internal bool Any => went.Count > 0 || Stayed > 0;

    /// <summary>A part of the game's own tells of what it hands over, such as an apple shaken from a tree.</summary>
    public void Add(in Handed handed) => went.Add(handed);

    public void Stay(ulong count, string why) => (Stayed, WhyStayed) = (Stayed + count, why);

    internal void Add(ContainerMove move, EntityId from, EntityId to)
    {
        foreach (StackMove stack in move.Stacks) went.Add(new Handed(stack.Item, stack.Quantity, from, to) { Stack = stack.To });
        foreach (UniqueInventoryItem item in move.UniqueItems) went.Add(new Handed(item.Definition, 1, from, to) { Unique = item.Entity });
    }
}
