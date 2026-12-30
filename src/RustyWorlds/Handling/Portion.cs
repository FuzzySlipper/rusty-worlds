using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>
/// One line of what a container holds: a stack, or a single item that is like no other. In somebody's own pack
/// (<see cref="HoldsThings.Lines"/>) it may be several stacks that differ only in whose they are. One comes from there, because
/// it is known by that whose it is.
/// </summary>
public readonly record struct Lot
{
    private Lot(EntityId owner, ItemDefinitionId item, ulong count, HoldsThings its) => (In, Item, Count, Its) = (owner, item, count, its);

    /// <summary>Whose container it is in (<see cref="Container.Owner"/>).</summary>
    public EntityId In { get; }

    /// <summary>What it is.</summary>
    public ItemDefinitionId Item { get; }

    /// <summary>How many there are of it.</summary>
    public ulong Count { get; internal init; }

    /// <summary>Which stack, or null for a single item. Of several stacks it is the first.</summary>
    public InventoryStackId? Stack { get; private init; }

    /// <summary>Which single item, or null for a stack.</summary>
    public EntityId? Unique { get; private init; }

    /// <summary>
    /// What tells it from everything else, for a page that has to say which one it means. A place can have the same stack's name with
    /// other things in it a moment later, so this also has what it is, whose, and in which container.
    /// </summary>
    public string Key
    {
        get
        {
            if (Unique is EntityId one) return $"{In.Value}/{Item.Value}/#{one.Value}";
            Mark mark = Its?.MarkOf(this) ?? Mark.None;
            string key = $"{In.Value}/{Item.Value}/{Stack!.Value}";
            return mark == Mark.None ? key : $"{key}/{mark.Of.Person?.Value}/{mark.Of.Group}/{mark.With}/{mark.By?.Value}";
        }
    }

    /// <summary>What it is in, by which it is known whose it is.</summary>
    internal HoldsThings? Its { get; }

    /// <summary>The stacks of a line that has several.</summary>
    internal IReadOnlyList<Lot>? Together { get; init; }

    /// <summary>True when <see cref="Together"/> came from <see cref="HoldsThings.Merged"/> (strict owner, marks, and condition match) rather than <see cref="HoldsThings.Lines"/>.</summary>
    internal bool StrictMerge { get; init; }

    internal int Stacks => Together?.Count ?? 1;
    internal IReadOnlyList<Lot> Each => Together ?? [this];
    internal Lot At(int stack) => Together is null ? this : Together[stack];

    /// <summary>Whether this is the same lot, however many there are of it now. A line of several stacks is the same as long as one of them is.</summary>
    public bool Is(in Lot other)
    {
        if (In != other.In || Item != other.Item || Unique != other.Unique) return false;
        for (int i = 0; i < Stacks; i++)
            for (int j = 0; j < other.Stacks; j++)
                if (At(i).Stack == other.At(j).Stack) return true;
        return false;
    }

    internal static Lot Of(EntityId owner, InventoryStack stack, HoldsThings its) => new(owner, stack.Definition, stack.Quantity, its) { Stack = stack.Id };
    internal static Lot Of(EntityId owner, UniqueInventoryItem item, HoldsThings its) => new(owner, item.Definition, 1, its) { Unique = item.Entity };
}

/// <summary>How much somebody means of what a container holds: so many of one lot, or everything in it.</summary>
/// <param name="Of">Which lot, or null for everything (<see cref="Everything"/>).</param>
/// <param name="Many">How many of it.</param>
/// <exception cref="ArgumentException">It is so many of no lot. Whoever looked for one and found none doesn't mean everything.</exception>
public readonly record struct Portion(Lot? Of, ulong Many)
{
    public ulong Many { get; init; } = Of is null && Many > 0 ? throw new ArgumentException($"{Many} of what? Everything is said with Portion.Everything.", nameof(Of)) : Many;

    /// <summary>
    /// Into which place it should go of a pack or a chest that has some (<see cref="HoldsThings.Places"/>), counted from 0, and no
    /// other. Null for wherever it fits.
    /// </summary>
    public int? Onto { get; init; }

    /// <summary>In which of the places for what is worn it should go (<see cref="GearPlace"/>), or null for wherever it goes. It is one of it then, whatever lies in the pile.</summary>
    public EquipmentSlotId? Worn { get; init; }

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

    /// <summary>Whose it was, and with what leave whoever has it now has it. Null when they needed none: it is their own, or it was nobody's.</summary>
    public Owner Of { get; init; }
    public Leave? With { get; init; }

    /// <summary>For which part of a <see cref="Deal"/>, or null when it went some other way.</summary>
    public Goes? For { get; init; }
}

/// <summary>What changed hands in one use, and what didn't.</summary>
public sealed class Handover
{
    private readonly List<Handed> went = [];

    public IReadOnlyList<Handed> Went => went;

    /// <summary>How many went for one part of a <see cref="Deal"/>.</summary>
    public ulong Count(Goes part)
    {
        ulong all = 0;
        foreach (Handed one in went) if (one.For == part) all += one.Count;
        return all;
    }

    /// <summary>How many stayed where they were though they were meant to go, and why, in a sentence.</summary>
    public ulong Stayed { get; private set; }
    public string? WhyStayed { get; private set; }

    /// <summary>What was put down, by <see cref="Playing.Thing.Id"/>, if anything was.</summary>
    public string? PutDown { get; internal set; }

    internal bool Any => went.Count > 0 || Stayed > 0;

    /// <summary>A part of the game's own tells of what it hands over, such as an apple shaken from a tree.</summary>
    public void Add(in Handed handed) => went.Add(handed);

    public void Stay(ulong count, string why) => (Stayed, WhyStayed) = (Stayed + count, why);
}
