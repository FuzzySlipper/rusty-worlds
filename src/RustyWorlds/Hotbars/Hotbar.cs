using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Hotbars;

/// <summary>What a save has of a hotbar.</summary>
/// <param name="Places">What each place holds, from the first on, or null for an empty one.</param>
/// <param name="Chosen">Which place is chosen, counted from 1.</param>
public sealed record HotbarState(IReadOnlyList<Asked?> Places, int? Chosen = null);

/// <summary>One place of the hotbar as it is now, for whoever shows it.</summary>
/// <param name="Asks">What it asks for, or null when it is empty.</param>
/// <param name="Lot">What lies there, when it asks for a place of the pack.</param>
/// <param name="WhyNot">Why that can't be done now, or null when it can. An empty place has no reason.</param>
/// <param name="Chosen">Whether it is the chosen one.</param>
public readonly record struct HotbarPlace(Asked? Asks, Lot? Lot, Refusal? WhyNot, bool Chosen);

/// <summary>
/// A row of places, each of which holds one request, just as it would be typed: "eat bread", "rest 6", "strike hard", or "use place 3"
/// for whatever lies in the third place of the pack (<see cref="PackPlaces"/>). Pressing one asks for exactly what the key or
/// the word would, with the same checks and the same reasons.
/// <para>What is used up or done happens at once when its place is pressed. What one holds only goes into the hand
/// (<see cref="GoesInHand"/>), and so does everything that is chosen by going along the row. A game can have it otherwise
/// (<see cref="DoesAtOnce"/>).</para>
/// <para>It keeps no reasons and no numbers of its own. Whoever shows it reads each place anew (<see cref="Look"/>), and while
/// nobody does, it does nothing.</para>
/// </summary>
/// <example><code>
/// Hotbar hotbar = new(9, presses.Press, actions.WouldRefuse, saved)
/// {
///     Pack = new PackPlaces(actions, words, uses, player),
///     GoesInHand = (asked, lot) => lot is Lot one &amp;&amp; goods.IsHeld(one),
/// };
/// </code></example>
public sealed class Hotbar
{
    private readonly Asked?[] places;
    private readonly Action<Asked> press;
    private readonly Func<Asked, Refusal?> wouldRefuse;
    private int? chosen;

    /// <param name="count">How many places there are.</param>
    /// <param name="press">Asks for something as the press of a key does, so that one that is a moment too early is kept: <see cref="Pressing.Presses.Press"/>.</param>
    /// <param name="wouldRefuse">Why something wouldn't be done now, or null, without asking for it: <see cref="Actions.WouldRefuse"/>.</param>
    /// <param name="saved">What a save had of it, or what it begins with. Places that it hasn't got any more are left out.</param>
    public Hotbar(int count, Action<Asked> press, Func<Asked, Refusal?> wouldRefuse, HotbarState? saved = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentNullException.ThrowIfNull(press);
        ArgumentNullException.ThrowIfNull(wouldRefuse);
        (places, this.press, this.wouldRefuse) = (new Asked?[count], press, wouldRefuse);
        if (saved is null) return;
        for (int i = 0; i < Math.Min(count, saved.Places.Count); i++) places[i] = saved.Places[i];
        chosen = saved.Chosen is >= 1 and int one && one <= count ? one : null;
    }

    /// <summary>The places of the pack, in a game where a pack has some.</summary>
    public PackPlaces? Pack { get; init; }

    /// <summary>
    /// How many of the first places are the pack's own, one for one: what lies in the third place of the pack is on the third of
    /// the hotbar. None, unless a game says so.
    /// <para>One of these can hold another request only while nothing lies there. When something comes to lie there after all, it
    /// takes the place of that request, so that nothing ever hides behind one. A pack fills those places last when it asks
    /// <see cref="IsTaken"/>. Sorting leaves them alone when the pack's layout says so (<see cref="PackLayout.SortsFrom"/>).</para>
    /// </summary>
    public int OfThePack { get; init; }

    /// <summary>
    /// Whether something is held in the hand, such as a torch or a pickaxe, and not used up or done. It is given what the place
    /// asks for, and what lies there if that is a place of the pack. Left out, nothing is.
    /// </summary>
    public Func<Asked, Lot?, bool> GoesInHand { get; init; } = static (_, _) => false;

    /// <summary>
    /// Whether pressing a place also does what it asks for, or only chooses it. Left out, it does everything but what goes into
    /// the hand. A game can answer the same for all, or go by what lies there.
    /// </summary>
    public Func<Asked, Lot?, bool>? DoesAtOnce { get; init; }

    public int Count => places.Length;

    /// <summary>The chosen place, counted from 1, or null before any was chosen.</summary>
    public int? Chosen => chosen;

    /// <summary>What a place asks for, counted from 1, or null when it is empty.</summary>
    public Asked? this[int place]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(place, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(place, Count);
            if (place > OfThePack) return places[place - 1];
            if (places[place - 1] is Asked other && Pack?.At(place) is null) return other;
            places[place - 1] = null;
            return Own(place);
        }
    }

    /// <summary>What they hold in the hand: what the chosen place asks for and what lies there, or null when that is nothing that is held.</summary>
    public (Asked Asks, Lot? Lot)? InHand
    {
        get
        {
            if (chosen is not int place || this[place] is not Asked asked || IsNothing(asked)) return null;
            Lot? lot = LotOf(asked);
            return GoesInHand(asked, lot) ? (asked, lot) : null;
        }
    }

    /// <summary>
    /// Whether one of the pack's own places holds another request. A pack that has another place free puts what arrives there
    /// (<see cref="Containers.Container.FillOrder"/>).
    /// </summary>
    public bool IsTaken(int place) => place >= 1 && place <= Math.Min(OfThePack, Count) && this[place] != Own(place);

    /// <summary>
    /// Whether any place of the hotbar asks for this place of the pack. A pack gives up last what lies there
    /// (<see cref="Containers.Container.EmptyOrder"/>), so that "eat apple" leaves alone the apples that were laid ready.
    /// </summary>
    public bool AsksFor(int place)
    {
        for (int i = 1; i <= Count; i++) if (this[i] is { Do: PackPlaces.Name, Much: double other } && other == place) return true;
        return false;
    }

    /// <summary>What is said when something of the pack lies on a place and there is no other in the pack for it.</summary>
    public string IsFull { get; init; } = "Something of your pack lies there, and there is no free place to put it.";

    /// <summary>
    /// Has a place ask for something else, or for nothing. Whether that can be done now doesn't matter. When something of the pack lies
    /// there it goes to a free place of the pack first (<see cref="MovesTo"/>). Without one everything stays as it was, and this is why.
    /// </summary>
    public Refusal? Put(int place, Asked? asked)
    {
        if (WhyNotPut(place, asked) is Refusal why) return why;
        if (MovesTo(place, asked) is int free && !Pack!.Shift(place, free)) return Full;
        places[place - 1] = At(place, asked);
        return null;
    }

    /// <summary>Why <see cref="Put"/> wouldn't, or null. It changes nothing.</summary>
    public Refusal? WhyNotPut(int place, Asked? asked) => Pile(place) is null || IsOwn(place, asked) || FreeBeside(place) is not null ? null : Full;

    /// <summary>To which place of the pack what lies here would go to make room, or null when nothing would.</summary>
    public int? MovesTo(int place, Asked? asked) => Pile(place) is null || IsOwn(place, asked) ? null : FreeBeside(place);

    /// <summary>
    /// Two places change with each other. Of the pack's own places the piles themselves do. One of those and one that isn't change what
    /// they ask for, and for that the pile goes to a free place of the pack, as with <see cref="Put"/>. Why not, or null.
    /// </summary>
    public Refusal? Swap(int one, int other)
    {
        if (WhyNotSwap(one, other) is Refusal why) return why;
        if (one == other) return null;
        bool pile = Pile(one) is not null, otherPile = Pile(other) is not null;
        (Asked? first, Asked? second) = (Request(one), Request(other));
        if (pile || otherPile)
        {
            if (one <= OfThePack && other <= OfThePack)
            {
                if (!(pile ? Pack!.Shift(one, other) : Pack!.Shift(other, one))) return Full;
            }
            else
            {
                (int lies, int asks) = pile ? (one, other) : (other, one);
                // It asks for that very place already.
                if (IsOwn(lies, Request(asks))) return null;
                int free = FreeBeside(lies)!.Value;
                if (!Pack!.Shift(lies, free)) return Full;
                if (pile) first = Own(free);
                else second = Own(free);
            }
        }
        (places[one - 1], places[other - 1]) = (At(one, second), At(other, first));
        return null;
    }

    /// <summary>Why <see cref="Swap"/> wouldn't, or null. It changes nothing.</summary>
    public Refusal? WhyNotSwap(int one, int other)
    {
        // Both are read, so that a number that is none is a mistake here as anywhere.
        (Lot? pile, Lot? otherPile) = (Pile(one), Pile(other));
        if (one <= OfThePack && other <= OfThePack) return null;
        int? lies = pile is not null ? one : otherPile is not null ? other : null;
        int asks = lies == one ? other : one;
        return lies is int place && !IsOwn(place, Request(asks)) && FreeBeside(place) is null ? Full : null;
    }

    /// <summary>Has a pile lie on one of the pack's own places, in exchange for what does. A request that stood there leaves the hotbar.</summary>
    /// <param name="from">In which place of the pack it lies now.</param>
    /// <param name="place">Which of the pack's own places it goes to.</param>
    internal Refusal? Bring(int from, int place)
    {
        if (from != place && !Pack!.Shift(from, place)) return Full;
        places[place - 1] = null;
        return null;
    }

    /// <summary>What of the pack lies on a place because that is the pack's own, or null.</summary>
    public Lot? Pile(int place) => this[place] is not null && place <= OfThePack ? Pack?.At(place) : null;

    /// <summary>Whether there is nothing on a place: no request, and nothing of the pack either.</summary>
    public bool IsEmpty(int place) => Request(place) is null && Pile(place) is null;

    /// <summary>What a place asks for that isn't only the pack's own, or null.</summary>
    internal Asked? Request(int place) => this[place] is Asked asked && !(place <= OfThePack && asked == Own(place)) ? asked : null;

    private Refusal Full => new(RefusalKind.AgainstTheRules, IsFull);
    private bool IsOwn(int place, Asked? asked) => place <= OfThePack && asked is Asked one && one with { Id = null } == Own(place);

    // What only is the pack's own needs no saying.
    private Asked? At(int place, Asked? asked) => asked is not Asked one || IsOwn(place, one) ? null : one with { Id = null };

    /// <summary>A free place of the pack for what lies on this one: first one that isn't on the hotbar, and none that asks for something else.</summary>
    private int? FreeBeside(int place)
    {
        if (Pack is not PackPlaces pack) return null;
        for (int free = OfThePack + 1; free <= pack.Count; free++) if (pack.At(free) is null) return free;
        for (int free = 1; free <= Math.Min(OfThePack, pack.Count); free++) if (free != place && pack.At(free) is null && !IsTaken(free)) return free;
        return null;
    }

    /// <summary>
    /// A place as it is now, and why what it asks for couldn't be done. That costs about as much as asking for it, so it is for
    /// a hotbar that is on the screen, and is best asked of all places together (<see cref="Actions.AtOneLook"/>). When something has
    /// run out its place stays, and says so.
    /// </summary>
    public HotbarPlace Look(int place)
    {
        if (this[place] is not Asked asked) return new(null, null, null, place == chosen);
        Lot? lot = LotOf(asked);
        return new(asked, lot, wouldRefuse(asked), place == chosen);
    }

    /// <summary>
    /// The key of a place goes down. What goes into the hand is chosen, and the rest is asked for and leaves in the hand what is
    /// there. An empty place empties the hand. Why nothing was asked for, or null.
    /// </summary>
    public Refusal? Press(int place)
    {
        if (place < 1 || place > Count) return new(RefusalKind.NothingByThatName, $"There is no place {place}.");
        if (this[place] is not Asked asked || IsNothing(asked))
        {
            chosen = place;
            return new(RefusalKind.NothingByThatName, $"Nothing lies on place {place}.");
        }
        Lot? lot = LotOf(asked);
        bool held = GoesInHand(asked, lot), does = DoesAtOnce?.Invoke(asked, lot) ?? !held;
        if (held || !does) chosen = place;
        if (does) Do(asked);
        return null;
    }

    /// <summary>Goes along the row by so many places, round its ends, as a wheel or two buttons do. It only chooses, whatever lies there.</summary>
    public void Go(int by)
    {
        if (by == 0) return;
        int from = (chosen ?? (by > 0 ? 0 : 1)) - 1;
        chosen = ((from + by) % Count + Count) % Count + 1;
    }

    /// <summary>Asks for what the chosen place holds. Why nothing was asked for, or null.</summary>
    public Refusal? Use()
    {
        if (chosen is not int place) return new(RefusalKind.NothingByThatName, "You have chosen no place.");
        if (this[place] is not Asked asked || IsNothing(asked)) return new(RefusalKind.NothingByThatName, $"Nothing lies on place {place}.");
        Do(asked);
        return null;
    }

    public HotbarState Save()
    {
        Asked?[] all = new Asked?[Count];
        // What only is the pack's own needs no saying.
        for (int i = 0; i < Count; i++) all[i] = i < OfThePack && !IsTaken(i + 1) ? null : places[i];
        return new(all, chosen);
    }

    // A press may wait for the end of a blow. It means what lies there now.
    private void Do(in Asked asked) => press(Pack?.Meaning(asked) ?? asked);

    private static Asked Own(int place) => new(PackPlaces.Name, Much: place);
    private Lot? LotOf(in Asked asked) => asked is { Do: PackPlaces.Name, Much: double place } ? Pack?.At((int)place) : null;
    private bool IsNothing(in Asked asked) => asked.Do == PackPlaces.Name && LotOf(asked) is null;
}
