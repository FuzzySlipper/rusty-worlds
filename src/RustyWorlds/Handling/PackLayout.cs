using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>
/// The places in which a pack or a chest shows what it holds, in rows. A thing stays where it was put, and what is new gets the next
/// free place.
/// <para>In a container with slots (<see cref="Container.Slots"/>) the first places are those slots, and when they are full no
/// further stack fits. In any other the places are only for keeping order, and there is another row when they are full. Nothing is
/// ever left out: a single item, which takes no slot, lies after them.</para>
/// </summary>
/// <param name="columns">How many places stand in a row.</param>
/// <param name="least">How many there are at least. It is made up to whole rows.</param>
public sealed class PackLayout(int columns, int least = 0)
{
    // Where everything lies that has no slot for a place, by its stack or by itself.
    private readonly Dictionary<(InventoryStackId? Stack, EntityId? Unique), int> at = [];
    private readonly List<Lot?> places = [];
    private readonly List<(InventoryStackId?, EntityId?)> gone = [];
    private ((ulong, ulong) Contents, int Own)? laidAt;

    public int Columns { get; } = columns > 0 ? columns : throw new ArgumentOutOfRangeException(nameof(columns));

    /// <summary>How many places at the front sorting leaves alone, such as those that lie on the hotbar.</summary>
    public int SortsFrom { get; init; }

    /// <summary>Changes when something gets another place without the container knowing.</summary>
    internal int Revision { get; private set; }

    /// <summary>What lies in each place, or null where nothing does.</summary>
    internal IReadOnlyList<Lot?> Of(HoldsThings its, (ulong, ulong) contents)
    {
        if (laidAt == (contents, Revision)) return places;
        IReadOnlyList<Lot> lots = its.Lots;
        IReadOnlyList<InventoryStackId>? slots = its.Container.Slots;
        int fixedOnes = slots?.Count ?? 0;
        places.Clear();
        Upto(Math.Max(least, fixedOnes));
        foreach ((InventoryStackId?, EntityId?) known in at.Keys) if (!Holds(lots, known)) gone.Add(known);
        foreach ((InventoryStackId?, EntityId?) known in gone) at.Remove(known);
        gone.Clear();
        // Whatever has its place first, and then what is new.
        foreach (Lot lot in lots)
        {
            int place = SlotOf(slots, lot) is >= 0 and int slot ? slot : at.GetValueOrDefault(Key(lot), -1);
            if (place < 0) continue;
            Upto(place + 1);
            if (places[place] is null) places[place] = lot;
            else at.Remove(Key(lot));
        }
        foreach (Lot lot in lots)
        {
            if (SlotOf(slots, lot) >= 0 || at.ContainsKey(Key(lot))) continue;
            int free = Free(fixedOnes);
            Upto(free + 1);
            (places[free], at[Key(lot)]) = (lot, free);
        }
        // Where only the weight counts there is always room to put something down.
        if (slots is null && Free(0) == places.Count) Upto(places.Count + 1);
        laidAt = (contents, Revision);
        return places;
    }

    private void Upto(int count)
    {
        int rows = (count + Columns - 1) / Columns;
        while (places.Count < rows * Columns) places.Add(null);
    }

    /// <summary>The first place from there on in which nothing lies. It may be one past the last.</summary>
    internal int Free(int from)
    {
        int place = from;
        while (place < places.Count && places[place] is not null) place++;
        return place;
    }

    private static bool Holds(IReadOnlyList<Lot> lots, (InventoryStackId?, EntityId?) known)
    {
        for (int i = 0; i < lots.Count; i++) if (Key(lots[i]) == known) return true;
        return false;
    }

    private static int SlotOf(IReadOnlyList<InventoryStackId>? slots, in Lot lot)
    {
        if (slots is not null && lot.Stack is not null) for (int i = 0; i < slots.Count; i++) if (slots[i] == lot.Stack) return i;
        return -1;
    }

    private static (InventoryStackId? Stack, EntityId? Unique) Key(in Lot lot) => (lot.Stack, lot.Unique);

    /// <summary>Something without a slot lies there from now on.</summary>
    internal void Put(InventoryStackId? stack, EntityId? unique, int place)
    {
        at[(stack, unique)] = place;
        Revision++;
    }

    internal void Swap(in Lot one, in Lot other)
    {
        (at[Key(one)], at[Key(other)]) = (at[Key(other)], at[Key(one)]);
        Revision++;
    }

    /// <summary>
    /// Where everything lies, for a save: the places from 0 on, in the order of <see cref="HoldsThings.Lots"/>. A stack in a slot
    /// has it by itself, so a game whose pack holds only those needn't save this.
    /// </summary>
    public IReadOnlyList<int> Read(HoldsThings its)
    {
        ArgumentNullException.ThrowIfNull(its);
        IReadOnlyList<Lot?> laid = its.Places;
        return [.. its.Lots.Select(lot => laid.TakeWhile(there => there is not Lot one || !one.Is(lot)).Count())];
    }

    /// <summary>
    /// Puts everything back where it was, once the pack holds the same again in the same order. What isn't among it, or lies where
    /// something else does, gets the next free place.
    /// </summary>
    public void Restore(HoldsThings its, IReadOnlyList<int> saved)
    {
        ArgumentNullException.ThrowIfNull(its);
        ArgumentNullException.ThrowIfNull(saved);
        IReadOnlyList<Lot> lots = its.Lots;
        IReadOnlyList<InventoryStackId>? slots = its.Container.Slots;
        at.Clear();
        // No save can ask for so many rows that the screen stands still.
        for (int i = 0; i < Math.Min(lots.Count, saved.Count); i++)
            if (SlotOf(slots, lots[i]) < 0 && saved[i] >= (slots?.Count ?? 0) && saved[i] < 10_000) at[Key(lots[i])] = saved[i];
        Revision++;
    }
}
