using RustyWorlds.Commands;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Hotbars;

/// <summary>A row of places that the player fills: the hotbar, or the ring of commands of their own.</summary>
/// <param name="Name">What it is called in a sentence: "the hotbar".</param>
/// <param name="Row">Its places.</param>
public sealed record ArrangedRow(string Name, Hotbar Row);

/// <summary>What the player has in their hand to lay on a row.</summary>
/// <param name="Asks">The request it is there, or null for something with which nothing can be done.</param>
/// <param name="Lot">The pile of their pack that it is, if it comes from there.</param>
/// <param name="From">Where on the rows it was picked up, or null for something from elsewhere.</param>
/// <param name="WhyNot">Why it asks for nothing.</param>
public sealed record Laying(Asked? Asks, Lot? Lot = null, (int Row, int Place)? From = null, string? WhyNot = null)
{
    /// <summary>Which it is, for a page that says what it showed.</summary>
    public string Key => Lot?.Key ?? Asks?.ToString() ?? "";
}

/// <summary>
/// Filling the hotbar and the ring of one's own. The player comes with something in their hand, from the pack or from a ring, or picks
/// up what lies on a place, goes to another and puts it down. Two places of the same or of two rows change with each other, and what a
/// new request takes the place of leaves the row, which they are told beforehand (<see cref="Says"/>).
/// <para>None of it does what lies there, and it takes no time in the world. While it is open it has all the keys, and whatever it was
/// opened from is still there when it closes.</para>
/// </summary>
/// <example><code>
/// Arranging arranging = new(new("the hotbar", hotbar), new("your own commands", own)) { Search = search };
/// arranging.Open();                             // to change what lies where
/// arranging.Take();                             // with what they have chosen in their pack
/// arranging.Take(new Asked("rest", Much: 6));   // with a line of the ring
/// </code></example>
public sealed class Arranging
{
    private readonly ArrangedRow[] rows;
    // Whether they came with something, and are done once it lies there.
    private bool brought;

    public Arranging(params ArrangedRow[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Length == 0) throw new ArgumentException("There is no row to fill.", nameof(rows));
        this.rows = rows;
    }

    public IReadOnlyList<ArrangedRow> Rows => rows;

    /// <summary>What they have open of a pack, from which something can be laid here, in a game where a pack has a page.</summary>
    public Search? Search { get; init; }

    /// <summary>What a request or a pile is called in a sentence. Left out, a request is what would be typed.</summary>
    public Func<Asked?, Lot?, string> Call { get; init; } = static (asked, lot) => lot?.Item.Value ?? asked?.ToString() ?? "";

    /// <summary>
    /// The picture of a request or a pile, as a file of the game's content: "pictures/apple.png". Null is none, and then it is only named. Left out, nothing has one.
    /// </summary>
    public Func<Asked?, Lot?, string?> Picture { get; init; } = static (_, _) => null;

    public bool IsOpen { get; private set; }

    /// <summary>Which row they are on, counted from 0, and which place of it, counted from 1.</summary>
    public int Row { get; private set; }
    public int Place { get; private set; } = 1;

    /// <summary>What they carry, or null.</summary>
    public Laying? Carried { get; private set; }

    /// <summary>What they have in their hand that could be laid here: what they carry on the rows, or else in their pack, which needn't be opened here for it.</summary>
    public Laying? InHand => Carried ?? (Search is { Carried: not null } ? Of(Search) : null);

    /// <summary>Opens it with nothing in hand.</summary>
    public void Open()
    {
        if (!IsOpen) (Row, Place) = (0, 1);
        (IsOpen, brought, Carried) = (true, false, null);
    }

    /// <summary>
    /// Opens it with what they have chosen or carry in their pack. The pile stays in the pack, and what is laid here asks for it, or
    /// it lies on one of the pack's own places after that.
    /// </summary>
    public Refusal? Take()
    {
        if (Of(Search) is not Laying laying) return new(RefusalKind.AgainstTheRules, "There is nothing there to put on the hotbar.");
        if (laying.Asks is null && !Array.Exists(rows, one => Lays(one.Row, laying))) return new(RefusalKind.AgainstTheRules, laying.WhyNot!);
        Search!.LetGo();
        Take(laying);
        return null;
    }

    /// <summary>Opens it with a line of the ring. One that opens another ring asks for nothing and can't lie here.</summary>
    public Refusal? Take(RingLine? line)
    {
        if (line is not { Asks: Asked asked }) return new(RefusalKind.AgainstTheRules, line is null ? "There is nothing there to put on the hotbar." : "It only opens another ring, so there is nothing to put on the hotbar.");
        Take(asked);
        return null;
    }

    /// <summary>Opens it with a request.</summary>
    public void Take(Asked asked) => Take(new Laying(asked));

    private void Take(Laying laying)
    {
        (IsOpen, brought, Carried, Row, Place) = (true, true, laying, 0, 1);
        // The first empty place there is, since nothing has to give way there.
        for (int row = 0; row < rows.Length; row++)
            for (int place = 1; place <= rows[row].Row.Count; place++)
                if (Nothing(row, place))
                {
                    (Row, Place) = (row, place);
                    return;
                }
    }

    /// <summary>What they carry in their pack, or have chosen there, as it would lie here. Null when that is nothing.</summary>
    internal static Laying? Of(Search? search)
    {
        if (search is not { IsOpen: true }) return null;
        Lot? meant = search.Carried;
        if (meant is null)
        {
            SearchSide side = search.OnOwn ? search.Mine : search.Open;
            if (search.Chosen < 0 || search.Chosen >= side.Places.Count || side.Places[search.Chosen] is not SearchLine line) return null;
            meant = line.Lot;
        }
        Asked? asks = search.Request(meant.Value, out string? whyNot);
        return new(asks, meant, WhyNot: whyNot);
    }

    /// <summary>Goes along the row, round its ends, or over to the other one.</summary>
    /// <param name="right">1 to the right, -1 to the left.</param>
    /// <param name="down">1 to the next row, -1 to the one before.</param>
    /// <param name="goesOn">Whether they still hold the key. Then it stops at the ends.</param>
    public void Go(int right, int down, bool goesOn = false)
    {
        if (!IsOpen) return;
        int count = rows[Row].Row.Count;
        if (right != 0)
        {
            int next = Place + Math.Sign(right);
            if (next >= 1 && next <= count) Place = next;
            else if (!goesOn) Place = right > 0 ? 1 : count;
        }
        else if (down != 0 && rows.Length > 1)
        {
            int next = Row + Math.Sign(down);
            if (goesOn && (next < 0 || next >= rows.Length)) return;
            Row = (next + rows.Length) % rows.Length;
            Place = Math.Min(Place, rows[Row].Row.Count);
        }
    }

    /// <summary>Goes to a place as a pointer does, which says what it saw there. When that is something else by now, they are told.</summary>
    /// <param name="row">Which row, counted from 0.</param>
    /// <param name="place">Which place, counted from 1.</param>
    /// <param name="key">What was shown there (<see cref="KeyOf"/>).</param>
    public Refusal? Point(int row, int place, string? key)
    {
        if (Shows(row, place, key) is Refusal gone) return gone;
        (Row, Place) = (row, place);
        return null;
    }

    /// <summary>
    /// Puts down on a place, as a pointer does, what they have in their hand (<see cref="InHand"/>). It says what it saw there, and what
    /// they carried by its <see cref="Laying.Key"/>. From the pack that needs nothing opened here, and they carry it no longer.
    /// </summary>
    public Refusal? Drop(int row, int place, string? key, string? carries)
    {
        if (InHand is not Laying laying || laying.Key != carries) return Gone;
        if (Shows(row, place, key) is Refusal gone) return gone;
        if (Carried is null)
        {
            if (Lay(laying, row, place) is Refusal why) return why;
            Search!.LetGo();
            return null;
        }
        (Row, Place) = (row, place);
        return PutDown();
    }

    private Refusal? Shows(int row, int place, string? key)
    {
        if (row < 0 || row >= rows.Length || place < 1 || place > rows[row].Row.Count || KeyOf(row, place) != key) return Gone;
        return null;
    }

    /// <summary>What lies on a place, for a page to say what it showed. Null is nothing.</summary>
    public string? KeyOf(int row, int place) => rows[row].Row.Pile(place)?.Key ?? rows[row].Row.Request(place)?.ToString();

    private bool Nothing(int row, int place) => rows[row].Row.IsEmpty(place);

    /// <summary>What a place holds, in a sentence. Nothing is "".</summary>
    public string Says(int row, int place) => Held(row, place, Call) ?? "";

    /// <summary>The picture of what a place holds, or null.</summary>
    public string? PictureOn(int row, int place) => Held(row, place, Picture);

    /// <summary>The picture of what they have in their hand, or null. It is the one that its place had, if it was picked up here.</summary>
    public string? PictureOf(Laying laying)
    {
        ArgumentNullException.ThrowIfNull(laying);
        return laying.From is (int row, int place) && KeyOf(row, place) == laying.Key ? PictureOn(row, place) : Picture(laying.Asks, laying.Lot);
    }

    /// <summary>What the game has to say of what a place holds, or null for an empty one.</summary>
    private string? Held(int row, int place, Func<Asked?, Lot?, string?> says)
    {
        Hotbar bar = rows[row].Row;
        if (bar.Pile(place) is Lot pile) return says(null, pile);
        return bar.Request(place) is not Asked asked ? null : says(asked, asked is { Do: PackPlaces.Name, Much: double lies } ? bar.Pack?.At((int)lies) : null);
    }

    /// <summary>Picks up what lies on the place they are on. With something in hand already it puts that down.</summary>
    public Refusal? PickUp()
    {
        if (!IsOpen) return Gone;
        if (Carried is not null) return PutDown();
        if (Nothing(Row, Place)) return new(RefusalKind.AgainstTheRules, "There is nothing there to pick up.");
        (Carried, brought) = (new(rows[Row].Row[Place], rows[Row].Row.Pile(Place), (Row, Place)), false);
        return null;
    }

    /// <summary>Puts down what they carry on the place they are on. When it can't lie there they go on carrying it.</summary>
    public Refusal? PutDown()
    {
        if (!IsOpen || Carried is not Laying laying) return new(RefusalKind.AgainstTheRules, "You have picked nothing up.");
        if (!IsStill(laying))
        {
            LetGo();
            return Gone;
        }
        if (Lay(laying, Row, Place) is Refusal why) return why;
        Carried = null;
        if (brought) Close();
        return null;
    }

    /// <summary>Lays something on a place at once, as whoever drags it does.</summary>
    public Refusal? Lay(Laying laying, int row, int place)
    {
        ArgumentNullException.ThrowIfNull(laying);
        if (WhyNot(laying, row, place) is string why) return new(RefusalKind.AgainstTheRules, why);
        Hotbar bar = rows[row].Row;
        if (Lays(bar, laying) && place <= bar.OfThePack) return bar.Bring(bar.Pack!.PlaceOf(laying.Lot!.Value)!.Value, place);
        if (laying.From is not (int fromRow, int from)) return bar.Put(place, laying.Asks);
        if (fromRow == row) return bar.Swap(from, place);
        // A pile stays where it is, and the other row asks for it.
        Hotbar was = rows[fromRow].Row;
        if (was.Pile(from) is not null) return bar.Put(place, laying.Asks);
        Asked? there = bar.Request(place);
        return bar.Put(place, laying.Asks) ?? was.Put(from, there);
    }

    /// <summary>Why what they carry can't lie on a place, or null when it can, or when they carry nothing.</summary>
    public string? WhyNot(int row, int place) => Carried is Laying laying ? WhyNot(laying, row, place) : null;

    /// <summary>Why something in particular can't lie on a place, or null when it can.</summary>
    public string? WhyNot(Laying laying, int row, int place)
    {
        Hotbar bar = rows[row].Row;
        if (Lays(bar, laying) && place <= bar.OfThePack) return null;
        if (laying.Asks is null) return laying.WhyNot;
        return (laying.From is (int fromRow, int from) && fromRow == row ? bar.WhyNotSwap(from, place) : bar.WhyNotPut(place, laying.Asks))?.Why;
    }

    /// <summary>Whether a pile of the pack itself can lie on a row, on the pack's own places.</summary>
    private static bool Lays(Hotbar bar, Laying laying) => laying.From is null && laying.Lot is Lot lot && bar is { OfThePack: > 0, Pack: PackPlaces pack } && pack.PlaceOf(lot) is not null;

    /// <summary>What would become of what lies on a place if they put down there what they carry. Nothing is "".</summary>
    public string Becomes(int row, int place) => Carried is Laying laying ? Becomes(laying, row, place) : "";

    /// <summary>The same for something in particular.</summary>
    public string Becomes(Laying laying, int row, int place)
    {
        if (WhyNot(laying, row, place) is string why) return why;
        if (Nothing(row, place) || laying.From == (row, place)) return "";
        Hotbar bar = rows[row].Row;
        string there = Says(row, place);
        bool pile = bar.Pile(place) is not null;
        if (Lays(bar, laying) && place <= bar.OfThePack) return pile ? Changes(Call(laying.Asks, laying.Lot)) : Leaves();
        if (laying.From is (int fromRow, int from) && (fromRow == row ? !pile || from <= bar.OfThePack : !pile && rows[fromRow].Row.Pile(from) is null)) return Changes(Says(fromRow, from));
        return pile ? bar.MovesTo(place, laying.Asks) is int free ? $"There is {there}. It goes to place {free} of your pack." : "" : Leaves();

        string Changes(string with) => $"There is {there}. It changes places with {with}.";
        string Leaves() => $"There is {there}. It leaves {rows[row].Name}.";
    }

    /// <summary>What there is to say of the place they are on: what would become of what lies there, or what it is.</summary>
    public string Said => !IsOpen ? "" : Carried is not null ? Becomes(Row, Place) : Says(Row, Place);

    /// <summary>
    /// Has the place they are on ask for nothing any more. Of the pack's own places, what lies there goes to a free one that isn't on
    /// the row. Whoever carries something lets go of it first.
    /// </summary>
    public Refusal? Empty()
    {
        if (!IsOpen) return Gone;
        if (Carried is not null)
        {
            LetGo();
            return null;
        }
        return Nothing(Row, Place) ? new(RefusalKind.AgainstTheRules, "There is nothing there.") : rows[Row].Row.Put(Place, null);
    }

    /// <summary>One step back: first they let go of what they carry, and then it closes. What they came with goes with it at once.</summary>
    public void Back()
    {
        if (Carried is null || brought) Close();
        else Carried = null;
    }

    /// <summary>Lets go of what they carry. Everything lies where it was.</summary>
    public void LetGo()
    {
        if (brought) Close();
        else Carried = null;
    }

    public void Close() => (IsOpen, brought, Carried) = (false, false, null);

    /// <summary>Told at every update: what they carry may have gone, eaten by somebody or taken away. Then they are told so.</summary>
    public Refusal? Update()
    {
        if (!IsOpen || Carried is not Laying laying || IsStill(laying)) return null;
        LetGo();
        return Gone;
    }

    private bool IsStill(Laying laying) =>
        laying.From is (int row, int place) ? KeyOf(row, place) == laying.Key || rows[row].Row.Pile(place) is Lot now && laying.Lot is Lot was && now.Is(was)
            : laying.Lot is not Lot lot || Search is null || Search.Carries(lot);

    private static Refusal Gone => new(RefusalKind.Changed, "It isn't there any more.");
}
