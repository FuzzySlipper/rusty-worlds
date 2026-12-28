using Rusty.Engine.Mechanics;
using RustyWorlds.Handling;

namespace RustyWorlds.Trading;

/// <summary>A kind of coin and what one of it is worth in the smallest kind.</summary>
public readonly record struct Coin(ItemDefinitionId Item, ulong Worth);

/// <summary>Why something can't be paid.</summary>
public enum Unpaid
{
    /// <summary>It can.</summary>
    No,

    /// <summary>They haven't that much.</summary>
    NotEnough,

    /// <summary>They have enough, but not in coins that come to it, and the till can't give the change.</summary>
    NoChange,
}

/// <summary>
/// Coins are goods: they lie in a purse and in a till, weigh something and can run out. This says which of them go over for a price,
/// and which come back. It finds a way whenever there is one, and hands over no more than it has to.
/// <para>Each kind must be worth a whole number of the next smaller one, as 1, 10 and 100 are. A game whose money isn't like that
/// puts the parts of the deal together itself.</para>
/// </summary>
public sealed class Money
{
    // The most valuable first.
    private readonly Coin[] kinds;

    public Money(params Coin[] kinds)
    {
        ArgumentOutOfRangeException.ThrowIfZero(kinds.Length);
        this.kinds = [.. kinds.OrderByDescending(kind => kind.Worth)];
        if (this.kinds.DistinctBy(kind => kind.Item).Count() != kinds.Length) throw new ArgumentException("The same coin is in it twice.", nameof(kinds));
        for (int i = 0; i < kinds.Length; i++)
            if (this.kinds[i].Worth == 0 || i > 0 && (this.kinds[i - 1].Worth == this.kinds[i].Worth || this.kinds[i - 1].Worth % this.kinds[i].Worth != 0))
                throw new ArgumentException($"{this.kinds[i].Item.Value} has to be worth something, and each coin a whole number of the next smaller one.", nameof(kinds));
    }

    /// <summary>The kinds of coin, the most valuable first.</summary>
    public IReadOnlyList<Coin> Kinds => kinds;

    public bool Is(ItemDefinitionId item) => Array.Exists(kinds, kind => kind.Item == item);

    /// <summary>What the coins among these are worth together.</summary>
    public ulong In(IReadOnlyList<Lot> lots)
    {
        ulong all = 0;
        foreach (Coin kind in kinds) all = checked(all + kind.Worth * Of(kind, lots));
        return all;
    }

    /// <summary>The parts of a deal in which somebody pays a price and gets their change, or null with the reason.</summary>
    /// <param name="price">What is to be paid.</param>
    /// <param name="from">Who pays.</param>
    /// <param name="has">What they have.</param>
    /// <param name="to">Who is paid, which is also where the change comes from.</param>
    /// <param name="till">What is in there.</param>
    /// <param name="why">Why it can't be paid.</param>
    public Goes[]? Pay(ulong price, Party from, IReadOnlyList<Lot> has, Party to, IReadOnlyList<Lot> till, out Unpaid why)
    {
        ulong[] theirs = [.. kinds.Select(kind => Of(kind, has))], change = [.. kinds.Select(kind => Of(kind, till))];
        if (Count(price, theirs, change, out why) is not long[] go) return null;
        List<Goes> parts = [];
        for (int i = 0; i < kinds.Length; i++)
            if (go[i] > 0) parts.Add(new(from, to, kinds[i].Item, (ulong)go[i]));
            else if (go[i] < 0) parts.Add(new(to, from, kinds[i].Item, (ulong)-go[i]));
        return [.. parts];
    }

    /// <summary>How many of each kind go over, in the order of <see cref="Kinds"/>. Fewer than none are change.</summary>
    public long[]? Count(ulong price, IReadOnlyList<ulong> has, IReadOnlyList<ulong> till, out Unpaid why)
    {
        Int128 left = price, all = 0;
        for (int i = 0; i < kinds.Length; i++) all += (Int128)kinds[i].Worth * has[i];
        why = all < left ? Unpaid.NotEnough : Unpaid.No;
        if (why != Unpaid.No) return null;
        long[] go = new long[kinds.Length];
        for (int i = 0; i < kinds.Length; i++)
        {
            if (Most(i, left, has, till) is not Int128 most)
            {
                why = Unpaid.NoChange;
                return null;
            }
            // All numbers between the least and the most that work do work too: whatever the smaller coins add beyond one of
            // these can be left out again. So one can look for the least by halving.
            Int128 none = -(Int128)till[i] - 1, least = most;
            while (least - none > 1)
            {
                Int128 middle = none + (least - none) / 2;
                if (Comes(i + 1, left - middle * kinds[i].Worth, has, till)) least = middle;
                else none = middle;
            }
            go[i] = checked((long)Int128.Clamp(left / kinds[i].Worth, least, most));
            left -= (Int128)go[i] * kinds[i].Worth;
        }
        return go;
    }

    /// <summary>The most of a kind that can go over so that it and the smaller ones come to this exactly, or null when they can't.</summary>
    private Int128? Most(int kind, Int128 sum, IReadOnlyList<ulong> has, IReadOnlyList<ulong> till)
    {
        // Counted from a till that has given out all it has, everything is a payment, and taking the largest coins first finds a way
        // whenever there is one.
        Int128 left = sum;
        for (int i = kind; i < kinds.Length; i++) left += (Int128)kinds[i].Worth * till[i];
        if (left < 0) return null;
        Int128? first = null;
        for (int i = kind; i < kinds.Length; i++)
        {
            Int128 many = Int128.Min(left / kinds[i].Worth, (Int128)has[i] + till[i]);
            first ??= many - till[i];
            left -= many * kinds[i].Worth;
        }
        return left == 0 ? first ?? 0 : null;
    }

    private bool Comes(int kind, Int128 sum, IReadOnlyList<ulong> has, IReadOnlyList<ulong> till) => Most(kind, sum, has, till) is not null;

    private static ulong Of(Coin kind, IReadOnlyList<Lot> lots)
    {
        ulong all = 0;
        for (int i = 0; i < lots.Count; i++) if (lots[i].Item == kind.Item) all += lots[i].Count;
        return all;
    }
}
