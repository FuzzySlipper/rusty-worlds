using System.Globalization;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>
/// The places in which a pack or a chest shows what it holds, in rows. A thing stays where it was put, and what is new gets the next
/// free place. Every place takes everything alike, a pile or a single thing.
/// <para>In a container with slots (<see cref="Container.Slots"/>) the places are those slots, and when they are full nothing more
/// fits. In any other the places are only for keeping order, and there is another row when they are full. Nothing is ever left out:
/// a single item that the game put into a full container lies after the slots, until one of them is free. What somebody wears lies there
/// too, if it lies apart (<see cref="Container.WearsApart"/>), and gets a slot once it is taken off.</para>
/// </summary>
/// <param name="columns">How many places stand in a row.</param>
/// <param name="least">How many there are at least, where there are no slots. It is made up to whole rows.</param>
public sealed class PackLayout(int columns, int least = 0)
{
    // Where everything lies that has no slot for a place, by its stack or by itself.
    private readonly Dictionary<(InventoryStackId? Stack, EntityId? Unique), int> at = [];
    private readonly List<Lot?> places = [];
    private readonly List<(InventoryStackId?, EntityId?)> gone = [];
    private ((ulong, ulong) Contents, int Own)? laidAt;

    public int Columns { get; } = columns > 0 ? columns : throw new ArgumentOutOfRangeException(nameof(columns));

    /// <summary>
    /// How many places at the front sorting leaves alone, such as those that lie on the hotbar. A screen should say so there, or the
    /// pack looks like two.
    /// </summary>
    public int SortsFrom { get; init; }

    /// <summary>Changes when something gets another place without the container knowing.</summary>
    internal int Revision { get; private set; }

    /// <summary>What lies in each place, or null where nothing does.</summary>
    internal IReadOnlyList<Lot?> Of(HoldsThings its, (ulong, ulong) contents)
    {
        if (laidAt == (contents, Revision)) return places;
        IReadOnlyList<Lot> lots = its.Lots;
        IReadOnlyList<InventoryStackId>? slots = its.Container.Slots;
        // Whoever is asked below where something new should go may ask what lies here, and gets what is laid by then.
        laidAt = (contents, Revision);
        places.Clear();
        Upto(slots?.Count ?? least, slots is not null);
        foreach ((InventoryStackId?, EntityId?) known in at.Keys) if (!Holds(lots, known)) gone.Add(known);
        foreach ((InventoryStackId?, EntityId?) known in gone) at.Remove(known);
        gone.Clear();
        // Whatever has its place first, and then what is new.
        foreach (Lot lot in lots) if (SlotOf(slots, lot) is >= 0 and int slot) places[slot] = lot;
        foreach (Lot lot in lots)
        {
            if (slots is not null && its.IsApart(lot)) at.Remove(Key(lot));
            if (SlotOf(slots, lot) >= 0 || !at.TryGetValue(Key(lot), out int place)) continue;
            // What has found no slot gets the first that is free.
            if (slots is null) Upto(place + 1, false);
            if (place < places.Count && places[place] is null) places[place] = lot;
            else at.Remove(Key(lot));
        }
        foreach (Lot lot in lots)
        {
            if (SlotOf(slots, lot) >= 0 || at.ContainsKey(Key(lot)) || slots is not null && its.IsApart(lot)) continue;
            int free = Free(its, lot);
            Upto(free + 1, slots is not null);
            (places[free], at[Key(lot)]) = (lot, free);
        }
        if (slots is not null) foreach (Lot lot in lots) if (its.IsApart(lot)) places.Add(lot);
        // Where only the weight counts there is always room to put something down.
        if (slots is null && its.TakesIn && Free() == places.Count) Upto(places.Count + 1, false);
        return places;
    }

    /// <summary>In which place a single item lies, or -1 for one that has none yet.</summary>
    internal int PlaceOf(EntityId item) => at.GetValueOrDefault((null, item), -1);

    private void Upto(int count, bool exactly)
    {
        if (!exactly) count = (count + Columns - 1) / Columns * Columns;
        while (places.Count < count) places.Add(null);
    }

    /// <summary>
    /// The place that something new gets: the first free one in the order in which the container fills
    /// (<see cref="Container.FillOrder"/>), or one past the last.
    /// </summary>
    internal int Free(HoldsThings its, in Lot lot)
    {
        if (its.Container.Slots is not { } slots) return Free();
        foreach (InventoryStackId slot in its.FillOrder(lot.Item))
            for (int i = 0; i < slots.Count; i++) if (slots[i] == slot && places[i] is null) return i;
        return places.Count;
    }

    private int Free()
    {
        int place = 0;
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

    /// <summary>Something without a slot of its own lies there from now on.</summary>
    internal void Put(InventoryStackId? stack, EntityId? unique, int place)
    {
        at[(stack, unique)] = place;
        Revision++;
    }

    /// <summary>It gets a place like something new.</summary>
    internal void Forget(in Lot lot)
    {
        at.Remove(Key(lot));
        Revision++;
    }

    internal void Swap(in Lot one, in Lot other)
    {
        (at[Key(one)], at[Key(other)]) = (at[Key(other)], at[Key(one)]);
        Revision++;
    }

    /// <summary>
    /// Where everything lies, for a save: the places from 0 on, in the order of <see cref="HoldsThings.Lots"/>. A stack in a slot
    /// has it by itself, so a game whose pack holds only those needn't save this. What a thing holds saves it by itself.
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
        Restore(its.Lots, its.Container.Slots, saved);
    }

    /// <summary>
    /// The same in one word for a save, or null when there is nothing to say: everything lies one after the other, or has its place by
    /// its slot. A game saves it for whoever's pack can be opened, the player's and everybody else's.
    /// </summary>
    public string? Write(HoldsThings its)
    {
        ArgumentNullException.ThrowIfNull(its);
        // A stack in a slot has its place by itself. A single thing doesn't, and where it goes by itself is up to the game.
        if (its.Container.Slots is not null) return its.Lots.Any(lot => lot.Unique is not null) ? string.Join(',', Read(its)) : null;
        return Said(Read(its));
    }

    /// <summary>Puts everything back where <see cref="Write"/> has it, or one after the other for null.</summary>
    public void Restore(HoldsThings its, string? written) => Restore(its, Heard(written));

    /// <summary>Places in one word, or null when they are one after the other.</summary>
    internal static string? Said(IReadOnlyList<int> places)
    {
        for (int i = 0; i < places.Count; i++) if (places[i] != i) return string.Join(',', places);
        return null;
    }

    internal static int[] Heard(string? written) => written is null ? [] : [.. written.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(place => int.Parse(place, CultureInfo.InvariantCulture))];

    internal void Restore(IReadOnlyList<Lot> lots, IReadOnlyList<InventoryStackId>? slots, IReadOnlyList<int> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        at.Clear();
        // No save can ask for so many rows that the screen stands still.
        for (int i = 0; i < Math.Min(lots.Count, saved.Count); i++)
            if (SlotOf(slots, lots[i]) < 0 && saved[i] >= 0 && saved[i] < (slots?.Count ?? 10_000)) at[Key(lots[i])] = saved[i];
        Revision++;
    }
}
