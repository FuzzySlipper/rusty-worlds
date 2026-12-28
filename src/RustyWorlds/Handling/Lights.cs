using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>What a game says of one kind of light, such as a torch or a lantern. All times are on the clock that <see cref="Lights"/> was given.</summary>
/// <param name="Lasts">How long a new one burns, or one that is full.</param>
public sealed record KindOfLight(double Lasts)
{
    /// <summary>
    /// What one of a pile becomes when it is lit, or null for what is a single thing already. New torches are all alike and lie in
    /// a pile, and one that has burnt for a while is like no other. It is that one that <see cref="Lights"/> is asked about from then on.
    /// </summary>
    public ItemDefinitionId? Becomes { get; init; }

    /// <summary>Whether it is gone when it has burnt down, as a torch is. A lantern stays, and is dark.</summary>
    public bool IsUsedUp { get; init; }

    /// <summary>What is left of one that is gone then, such as a stub, or null for nothing. It lies in the same pack, if it has room there.</summary>
    public ItemDefinitionId? Leaves { get; init; }

    /// <summary>What can be poured in, such as oil, or null for nothing.</summary>
    public ItemDefinitionId? Burns { get; init; }

    /// <summary>For how long one of that is enough.</summary>
    public double Each { get; init; }
}

/// <summary>How a light is, for a save. All of its times are on the game's clock, so nothing has to be reckoned up when it is saved.</summary>
/// <param name="IsLit">Whether it has been lit, and not put out since. One without oil is still lit, and shines again as soon as there is some.</param>
/// <param name="Left">How long it still had to burn at <paramref name="Since"/>.</param>
/// <param name="Since">Since when it burns, or when that was last reckoned.</param>
/// <param name="DarkUntil">Until when something keeps it dark that has nothing to do with its oil.</param>
public readonly record struct LightState(bool IsLit, double Left, double Since = 0, double DarkUntil = 0)
{
    private double Burns => Math.Max(Since, DarkUntil);

    /// <summary>When it will have burnt down, or null while it doesn't burn.</summary>
    internal double? Ends => IsLit && Left > 0 ? Burns + Left : null;
    internal double LeftAt(double now) => IsLit ? Math.Max(0, Left - Math.Max(0, now - Burns)) : Left;
    internal bool ShinesAt(double now) => IsLit && now >= DarkUntil && LeftAt(now) > 0;
}

/// <summary>A light that shines, and where it is.</summary>
/// <param name="Item">Which one.</param>
/// <param name="Kind">What it is.</param>
/// <param name="In">Who holds it or what it stands as, or null for a container of the game's own.</param>
public readonly record struct Shining(EntityId Item, ItemDefinitionId Kind, HoldsThings? In);

/// <summary>A light has burnt down.</summary>
/// <param name="Of">Which, and where it is or was.</param>
/// <param name="At">When.</param>
/// <param name="IsGone">Whether there is nothing left of it.</param>
public readonly record struct BurntDown(Shining Of, double At, bool IsGone);

/// <summary>
/// Lights that somebody carries or has set down: torches, lanterns, candles. A light burns down while it is lit, and at no other time.
/// When it is put out it keeps what it had left. It goes out by itself when it leaves whoever holds it, unless it is set down
/// where it goes on burning (<see cref="Container.KeepsLit"/>).
/// <para>When one will have burnt down is known as soon as it is lit. So nothing has to be done in a step, and it comes out the same watched,
/// slept through and loaded in the middle. On the clock's list it is a <see cref="Time.Due"/> of <see cref="NextAt"/> and
/// <see cref="SettleAt"/>. What stands in a place that isn't here is settled as soon as it is again,
/// if what it stands in is <see cref="HoldsThings.KnownAtOnce"/>.</para>
/// <para>How a light is seen is up to the game, which draws it. To have others notice whoever carries one, give the same lights to
/// <see cref="Noticing.INoticingRules.Lights"/>.</para>
/// </summary>
/// <param name="now">The time, on whichever clock lights burn by. A game whose torches last only as long as somebody plays gives that one.</param>
/// <param name="of">What kind of light something is, or null for what isn't any.</param>
public sealed class Lights(Func<double> now, Func<ItemDefinitionId, KindOfLight?> of) : IFollowsItems
{
    private struct One
    {
        internal ItemDefinitionId Kind;
        internal Container In;
        internal LightState Is;
    }

    // Only those that have ever been lit or darkened. Any other is as new.
    private readonly Dictionary<EntityId, One> all = [];
    private readonly List<EntityId> over = [];

    public ulong Revision { get; private set; }

    /// <summary>Is told of every light that has burnt down.</summary>
    public Action<BurntDown>? Told { get; init; }

    /// <summary>What kind of light something is, or null for what isn't any.</summary>
    public KindOfLight? KindOf(ItemDefinitionId item) => of(item);

    /// <summary>How long a light still burns, by the game's clock. For anything else it is nothing.</summary>
    public double Left(in Lot lot) => lot.Unique is EntityId one && all.TryGetValue(one, out One its) ? its.Is.LeftAt(now()) : of(lot.Item)?.Lasts ?? 0;

    /// <summary>Whether it has been lit and not put out since. It may still be dark (<see cref="Shines"/>).</summary>
    public bool IsLit(EntityId item) => all.TryGetValue(item, out One its) && its.Is.IsLit;

    /// <summary>Whether it gives any light: it is lit, there is something left to burn, and nothing keeps it dark.</summary>
    public bool Shines(EntityId item) => all.TryGetValue(item, out One its) && its.Is.ShinesAt(now());

    /// <summary>Adds all the lights that shine now, wherever they are. It makes nothing new, so it can be asked in every step.</summary>
    public void Add(List<Shining> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        double at = now();
        foreach ((EntityId item, One its) in all) if (its.Is.ShinesAt(at)) into.Add(new(item, its.Kind, its.In.ShownBy));
    }

    /// <summary>
    /// Lights one, where it is. False when it is no light, is lit already or has nothing left to burn. What lies in a pile has to become
    /// a single thing first, which <see cref="Wearing.Light"/> sees to.
    /// </summary>
    public bool Light(in Lot lot)
    {
        if (lot.Unique is not EntityId item || of(lot.Item) is null) return false;
        ref One its = ref Known(lot, item);
        double at = now();
        if (its.Is.IsLit || its.Is.Left <= 0) return false;
        its.Is = its.Is with { IsLit = true, Since = at };
        Revision++;
        return true;
    }

    /// <summary>Puts one out. It keeps what it has left. False when it wasn't lit.</summary>
    public bool PutOut(EntityId item)
    {
        ref One its = ref CollectionsMarshal.GetValueRefOrNullRef(all, item);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref its) || !its.Is.IsLit) return false;
        double at = now();
        its.Is = its.Is with { IsLit = false, Left = its.Is.LeftAt(at), Since = at };
        Revision++;
        return true;
    }

    /// <summary>
    /// Something puts a light out for a while, such as a creature that drinks it dark. It burns nothing in that time, and shines again
    /// afterwards by itself, if it is lit by then. Twice at once isn't twice as long.
    /// </summary>
    public void Darken(in Lot lot, double forHowLong)
    {
        if (!double.IsFinite(forHowLong)) throw new ArgumentOutOfRangeException(nameof(forHowLong), "It has to come back at some time.");
        if (forHowLong <= 0 || lot.Unique is not EntityId item || of(lot.Item) is null) return;
        ref One its = ref Known(lot, item);
        double at = now();
        its.Is = its.Is with { Left = its.Is.LeftAt(at), Since = at, DarkUntil = Math.Max(its.Is.DarkUntil, at + forHowLong) };
        Revision++;
    }

    /// <summary>
    /// Which light in a pack some of what lights burn goes into: the one that is lit, and else the emptiest one. Null when there is
    /// none, or all of them are full. Something counts as full while less than a whole one of it would fit in.
    /// </summary>
    /// <param name="pack">Who has them.</param>
    /// <param name="oil">What is poured in.</param>
    public Lot? ToFill(HoldsThings pack, ItemDefinitionId oil)
    {
        ArgumentNullException.ThrowIfNull(pack);
        Lot? best = null;
        (bool Lit, double Left) had = default;
        foreach (Lot lot in pack.Lots)
        {
            if (lot.Unique is not EntityId item || Fits(lot, oil) == 0) continue;
            (bool lit, double left) = (IsLit(item), Left(lot));
            if (best is null || lit && !had.Lit || lit == had.Lit && left < had.Left) (best, had) = (lot, (lit, left));
        }
        return best;
    }

    /// <summary>How many of something can be poured into a light without spilling any.</summary>
    public ulong Fits(in Lot lot, ItemDefinitionId oil) =>
        of(lot.Item) is { Each: > 0 } kind && kind.Burns == oil && lot.Unique is not null ? (ulong)Math.Max(0, Math.Floor((kind.Lasts - Left(lot)) / kind.Each + 1e-9)) : 0;

    /// <summary>
    /// Pours so many in. One that is lit and had burnt dry shines again at once. False, and nothing has changed, when they don't fit. That they
    /// are used up is for whoever does it to see to, as <see cref="PackUses"/> does.
    /// </summary>
    public bool Pour(in Lot lot, ItemDefinitionId oil, ulong many = 1)
    {
        if (many == 0 || Fits(lot, oil) < many) return false;
        KindOfLight kind = of(lot.Item)!;
        ref One its = ref Known(lot, lot.Unique!.Value);
        double at = now();
        its.Is = its.Is with { Left = Math.Min(kind.Lasts, its.Is.LeftAt(at) + many * kind.Each), Since = at };
        Revision++;
        return true;
    }

    // Burning down.

    /// <summary>When the next one will have burnt down, or null while none burns.</summary>
    public double? NextAt
    {
        get
        {
            double? next = null;
            foreach (One its in all.Values) if (its.Is.Ends is double ends && !(next <= ends)) next = ends;
            return next;
        }
    }

    /// <summary>Everything that has burnt down by this moment is gone, or dark.</summary>
    /// <param name="at">The moment, which is <see cref="NextAt"/>.</param>
    /// <param name="contents">Where they are.</param>
    public void SettleAt(double at, Contents contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        // Whoever is told may light another one.
        over.Clear();
        foreach ((EntityId item, One its) in all) if (its.Is.Ends <= at) over.Add(item);
        foreach (EntityId item in over.ToArray())
        {
            if (!all.TryGetValue(item, out One its) || its.Is.Ends is not double ended || ended > at) continue;
            all[item] = its with { Is = its.Is with { Left = 0, Since = ended } };
            Revision++;
            KindOfLight? kind = of(its.Kind);
            Shining was = new(item, its.Kind, its.In.ShownBy);
            // It is used up whether or not anybody wants to be told.
            bool isGone = kind?.IsUsedUp == true && contents.IsUsedUp(its.In, item, kind.Leaves);
            Told?.Invoke(new(was, ended, isGone));
        }
    }

    // For a save.

    /// <summary>How a light is, or null for one that is as new.</summary>
    public LightState? Read(EntityId item) => all.TryGetValue(item, out One its) ? its.Is : null;

    /// <summary>Puts a light back as it was.</summary>
    /// <param name="in">What it is in now.</param>
    /// <param name="item">Which one.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="was">What <see cref="Read"/> said.</param>
    public void Set(Container @in, EntityId item, ItemDefinitionId kind, LightState was)
    {
        ArgumentNullException.ThrowIfNull(@in);
        all[item] = new One { Kind = kind, In = @in, Is = was };
        Revision++;
    }

    void IFollowsItems.Left(EntityId item, Container from, Container? to)
    {
        if (to is null)
        {
            if (all.Remove(item)) Revision++;
            return;
        }
        if (!all.TryGetValue(item, out One its)) return;
        all[item] = its with { In = to };
        if (!to.KeepsLit) PutOut(item);
    }

    private ref One Known(in Lot lot, EntityId item)
    {
        ref One its = ref CollectionsMarshal.GetValueRefOrAddDefault(all, item, out bool isKnown);
        if (!isKnown) its = new One { Kind = lot.Item, In = lot.Its!.Container, Is = new(false, of(lot.Item)!.Lasts) };
        return ref its;
    }
}
