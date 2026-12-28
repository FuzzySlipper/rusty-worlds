using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>What came of using something that wears out.</summary>
public enum Wore
{
    /// <summary>It doesn't wear out, or that was too little to count.</summary>
    Nothing,

    /// <summary>It is a little more worn, and still good.</summary>
    Worn,

    /// <summary>That was the end of it. It is said once.</summary>
    Broke,

    /// <summary>It was broken before.</summary>
    WasBroken,
}

/// <summary>
/// How worn single things are: swords, coats, tools. The game says how much each kind takes and how much every use costs. What is
/// worn out is broken and no use to anybody, but it isn't gone: it is still the same thing, and good again once it is mended.
/// <para>What is as good as new isn't kept here at all. A game writes <see cref="Used"/> with the thing into its save, and puts it back
/// with <see cref="Set"/>.</para>
/// </summary>
/// <param name="lasts">How much a kind takes until it is broken, or null for what doesn't wear out.</param>
public sealed class WearsOut(Func<ItemDefinitionId, ulong?> lasts) : IFollowsItems
{
    private readonly Dictionary<EntityId, ulong> used = [];

    public ulong Revision { get; private set; }

    /// <summary>How much a kind takes until it is broken, or null for what doesn't wear out.</summary>
    public ulong? Lasts(ItemDefinitionId kind) => lasts(kind);

    /// <summary>How much of that has been used up.</summary>
    public ulong Used(EntityId item) => used.GetValueOrDefault(item);

    /// <summary>How good it still is, from 1 as new to 0 for broken.</summary>
    public double Good(EntityId item, ItemDefinitionId kind) => lasts(kind) is > 0 and ulong most ? 1 - Math.Min(1, (double)Used(item) / most) : 1;

    public bool IsBroken(EntityId item, ItemDefinitionId kind) => used.TryGetValue(item, out ulong by) && by >= lasts(kind);

    /// <summary>
    /// Somebody has used it. What it was good for this once it still was: a sword that breaks has struck. Of what somebody wears
    /// <see cref="Handling.Wearing.Use"/> says so, which takes it off when it breaks.
    /// </summary>
    /// <param name="item">Which one.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="by">How much that costs.</param>
    public Wore Use(EntityId item, ItemDefinitionId kind, ulong by)
    {
        if (lasts(kind) is not ulong most) return Wore.Nothing;
        ulong was = Used(item);
        if (was >= most && was > 0) return Wore.WasBroken;
        if (by == 0) return Wore.Nothing;
        Set(item, by >= most - was ? most : was + by);
        return used[item] >= most ? Wore.Broke : Wore.Worn;
    }

    /// <summary>It is mended, by so much or until it is as good as new.</summary>
    public void Mend(EntityId item, ulong by = ulong.MaxValue) => Set(item, Used(item) is var was && by >= was ? 0 : was - by);

    /// <summary>Says how much of it has been used up, as a save has it.</summary>
    public void Set(EntityId item, ulong much)
    {
        if (much == Used(item)) return;
        if (much == 0) used.Remove(item);
        else used[item] = much;
        Revision++;
    }

    void IFollowsItems.Left(EntityId item, Container from, Container? to)
    {
        if (to is null) Set(item, 0);
    }
}
