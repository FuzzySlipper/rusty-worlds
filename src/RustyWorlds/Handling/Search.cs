using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>One line of what the player has before them.</summary>
/// <param name="Name">What it is called, in one word. No other line of the same side has that name, and it keeps it for as long as they look.</param>
/// <param name="Lot">What it is, and how many there are now.</param>
public readonly record struct SearchLine(string Name, Lot Lot);

/// <summary>
/// What the player has open: a chest, a bag or somebody who is dead, and beside it their own pack, or their pack alone. A
/// screen shows it, the keys go through it, and whoever plays in words names what is in it.
/// <para>It opens by itself when they look into something, by whichever way they asked for that, and closes when that has gone
/// or they have left it. Turning away doesn't close it. Whatever they take is asked for like everything else.</para>
/// <para>One line or place is chosen, on one of the two sides, and one of the things they can do with it. That is what the key does
/// (<see cref="UseKey.Search"/>).</para>
/// <para>They can pick up what is there, some of it or all, go to another place and put it down (<see cref="PickUp"/>). Until then
/// it lies where it was. On the other side that is a use like any other, and on the same side it only tidies up.</para>
/// <para>Beside their pack there may be places for what they wear (<see cref="Gear"/>). To put something there is to put it on.</para>
/// </summary>
/// <param name="uses">What there is to use.</param>
/// <param name="contents">What it holds.</param>
/// <param name="who">The player.</param>
/// <param name="ask">The game's one way to ask for anything, as <see cref="UseKey"/> has it.</param>
public sealed class Search(Uses uses, Contents contents, ActorId who, Func<Asked, Refusal?> ask)
{
    private readonly SearchSide inside = new(), own = new();
    private readonly List<Use> offered = [], asked = [], single = [];
    // For each of what is offered, what it would be asked for with, and what they were told it is.
    private readonly List<(Asked Asked, Named Told)> asks = [];
    private EntityId made;
    private bool wantsOwn, wantsWorn;
    private int chosen, way;
    private ulong? many;
    // Which lot the chosen line is, and whether somebody else has taken it from under their hand.
    private Lot? meant;
    private bool lost;
    // While the key or radial asks for a line by its name, which the other side may have too, and another place of the same side.
    private Named? pointed;
    private string? pointedName;
    // What would hand over what they carry, wherever on the other side they put it.
    private Use? across;
    // What they have picked up, how many of it, and from which side.
    private (Lot Lot, ulong Many, bool OfOwn)? carried;

    /// <summary>What they are told when they put something down as somebody would mind (<see cref="PutDown"/>).</summary>
    public string HoldForIt { get; init; } = "Somebody would mind that. Hold the key for using things if you mean it.";

    /// <summary>The places for what the player wears, in a game that shows them beside the pack. Left out, there are none.</summary>
    public Gear? Gear { get; init; }

    /// <summary>The kinds of things that they can look for, one at a time, in the order in which they are gone through. Left out, there are none.</summary>
    public IReadOnlyList<PackFilter> Filters { get; init; } = [];

    /// <summary>Whether the filter they chose is still on when they open it the next time. Else it is off then.</summary>
    public bool KeepsFilter { get; init; }

    /// <summary>Which of <see cref="Filters"/> is on, or -1 for none. A game can choose one too, for example after it has opened the pack.</summary>
    public int Filter
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(value, Math.Max(1, Filters.Count));
            field = Filters.Count == 0 ? -1 : value;
        }
    } = -1;

    /// <summary>Goes on to the next filter, and after the last one to none.</summary>
    /// <param name="by">1 for the next one, -1 for the one before.</param>
    public void NextFilter(int by = 1)
    {
        int all = Filters.Count + 1;
        Filter = ((Filter + 1 + by) % all + all) % all - 1;
    }

    /// <summary>Whether something isn't what they are looking for. It lies where it did, and everything can be done with it as before.</summary>
    public bool Fades(in Lot lot) => Filter >= 0 && !Filters[Filter].Has(lot);

    /// <summary>How far off what they have open may be, in metres. A little more than they reach, so that half a step back doesn't close it.</summary>
    public float Far { get; init; } = 3.5f;

    /// <summary>The thing or person they have open, by <see cref="Thing.Id"/>, or null when it is their own pack alone, or nothing.</summary>
    public string? Showing { get; private set; }

    /// <summary>Whether anything is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>What is in it, and what they carry themselves. The same lists are filled again whenever something has changed.</summary>
    public IReadOnlyList<SearchLine> Inside => inside.Lines;
    public IReadOnlyList<SearchLine> Own => own.Lines;

    /// <summary>The same two as they are shown: what is open, and their own pack.</summary>
    public SearchSide Open => inside;
    public SearchSide Mine => own;

    /// <summary>
    /// Whether the chosen line is one of their own pack. Taking the last thing out of a chest doesn't go over to it, or pressing
    /// the key once too often would put something in.
    /// </summary>
    public bool OnOwn => wantsOwn || Showing is null;

    /// <summary>
    /// Which line is chosen, or which place (<see cref="SearchSide.Places"/>), on the side it is on. None, -1, when there is no
    /// line, when somebody else took the one they had chosen, or when they are on a place for what is worn (<see cref="ChosenWorn"/>).
    /// </summary>
    public int Chosen => lost || !IsOpen || OnWorn ? -1 : Math.Min(chosen, Side.Places.Count - 1);

    /// <summary>Which of the places for what is worn is chosen (<see cref="SearchSide.Worn"/> of their own side), or -1 for none of them.</summary>
    public int ChosenWorn => IsOpen && OnWorn ? Math.Min(chosen, own.Worn.Count - 1) : -1;
    private bool OnWorn => wantsWorn && OnOwn && own.Worn.Count > 0;
    private SearchSide Side => OnOwn ? own : inside;

    /// <summary>What is chosen, wherever it is, or null for a free place or none.</summary>
    public SearchLine? Line => ChosenWorn is >= 0 and int worn ? own.Worn[worn].Line : Chosen < 0 ? null : Side.Places[Chosen];

    /// <summary>What didn't go along the last time and why, in a sentence, or null when all of it did. It is said until they go on to something else.</summary>
    public string? Stayed { get; private set; }

    /// <summary>What they have picked up and carry, or null. It still lies where it was.</summary>
    public Lot? Carried => carried?.Lot;

    /// <summary>Whether that is from their own pack, or worn.</summary>
    public bool CarriesOwn => carried?.OfOwn == true;
    private bool CarriesWorn => carried is { OfOwn: true } up && own.FindWorn(up.Lot) >= 0;

    // Whether to put down what they carry where they are would be to put something on or take it off, and not to tidy up.
    private bool Dresses => CarriesOwn && OnOwn && (OnWorn || CarriesWorn);

    /// <summary>How many of the chosen line they mean, or of what they carry: until they say so, all of it, or one if the key would use it up (<see cref="Verb.OneAtATime"/>).</summary>
    public ulong Many => carried is { } up ? up.Many : Line is SearchLine line ? many ?? (Doing < offered.Count && offered[Doing].Verb.OneAtATime ? 1 : line.Lot.Count) : 0;

    /// <summary>
    /// What they can do with so many of the chosen line, and last with everything on its side, and which of it the key does. While
    /// they carry something it is what they can do with that where they are.
    /// </summary>
    public IReadOnlyList<Use> Offered => offered;
    public int Doing => Math.Clamp(way, 0, Math.Max(0, offered.Count - 1));

    /// <summary>One of <see cref="Offered"/> as it is put to the player, with how many go: "Take 6 (the neighbour's)".</summary>
    public string Says(int use)
    {
        string words = offered[use].Words;
        if (Many < 2 || asks[use].Asked is { To: All, Much: null }) return words;
        // How many goes before whose they are, or what they cost.
        int whose = words.EndsWith(')') ? words.LastIndexOf(" (", StringComparison.Ordinal) : -1;
        return whose < 0 ? $"{words} {Many}" : $"{words[..whose]} {Many}{words[whose..]}";
    }

    /// <summary>What the key does now, or null when nothing is offered.</summary>
    internal (Lot? Lot, int? Onto, EquipmentSlotId? Worn, Asked Asked, Use Use)? Meant => Doing < offered.Count ? (carried?.Lot ?? Line?.Lot, asks[Doing].Told.What?.Onto, asks[Doing].Told.What?.Worn, asks[Doing].Asked, offered[Doing]) : null;

    internal ActorId Who => who;

    /// <summary>
    /// Stable world reference (<see cref="LotRef"/>) for the currently chosen or carried line and its target world
    /// thing, or null when nothing is offered. Pass to <see cref="UseBridge"/> to submit and track the live world use.
    /// </summary>
    public LotRef? ChosenRef => Doing < asks.Count && asks[Doing].Told is Named told
        ? new LotRef(told.Thing, told.Made, told.What?.Of) { Onto = told.What?.Onto, Worn = told.What?.Worn }
        : null;

    /// <summary>
    /// Stable world reference (<see cref="LotRef"/>) for the line at <paramref name="place"/> on either side, bound to
    /// <paramref name="targetThing"/> (defaulting to the open thing when <paramref name="ofOwn"/> is false, or the open
    /// thing / player's own id when <paramref name="ofOwn"/> is true). Returns null when the place is empty or unavailable.
    /// </summary>
    public LotRef? RefOf(bool ofOwn, int place, string? targetThing = null)
    {
        if (!IsOpen) return null;
        SearchSide side = ofOwn ? own : inside;
        if (place < 0 || place >= side.Places.Count || side.Places[place] is not SearchLine line) return null;
        return RefOf(line, targetThing ?? (ofOwn ? Showing ?? Self : Showing));
    }

    /// <summary>
    /// Stable world reference (<see cref="LotRef"/>) for a projected <see cref="SearchLine"/>, bound to
    /// <paramref name="targetThing"/> (defaulting to the lot's own thing, <see cref="Showing"/>, or the player's own id).
    /// </summary>
    public LotRef? RefOf(in SearchLine line, string? targetThing = null)
    {
        string? about = targetThing ?? line.Lot.Its?.Thing ?? Showing ?? Self;
        return about is not null && uses.TryGet(about, out Usable usable) ? LotRef.Of(usable, line.Lot) : null;
    }

    /// <summary>Whether the key does it with everything on that side, and not with so many (<see cref="Many"/>) of the chosen line.</summary>
    public bool MeansAll => Doing < asks.Count && asks[Doing].Asked is { To: All, Much: null };

    /// <summary>
    /// Whoever uses something is told of it, and this has to hear of what the player does (<see cref="IUseRules.Told"/>). What
    /// they have looked into is open from now on, and a chest from the moment its lid begins to rise.
    /// </summary>
    public void Told(in Used used)
    {
        if (used.Who != who || used.How != UsedHow.Done) return;
        if (used.Hands is not null || used.What is not null)
        {
            // Whoever takes the last thing out of a bag has closed it.
            if (used.Thing == Showing && !uses.TryGet(used.Thing, out _)) Close();
            else if (IsOpen)
            {
                // They have what they meant. Of the rest they mean all again.
                many = null;
                Stayed = used.Hands is { Stayed: > 0 } hands ? $"{hands.Stayed} stayed where they were. {hands.WhyStayed}" : null;
                bool dressed = used.What is { Of: Lot, Worn: not null } && CarriesOwn;
                if (carried is { } up && used.What is { Of: Lot lot } && (dressed || lot.Is(up.Lot))) carried = null;
                // It comes off to where they put it, if that is still free.
                if (Gear is not null && used.What is { Of: Lot off, Onto: int onto } && used.Verb.Name == Gear.TakesOff.Name && off.Its is HoldsThings { Layout: not null } pack && onto < pack.Places.Count && pack.Places[onto] is null) contents.Arrange(off, 1, onto);
                Read(byThem: true);
                // Over there it leaves its place free, and they go on with the next, as in a list that moves up.
                if (used.Thing == Showing && Side.HasPlaces && carried is null && Line is null) GoOn();
            }
        }
        else if (uses.TryGet(used.Thing, out Usable thing) && thing.Actor.TryGet(out HoldsThings? its) && its.Look is Use look
            && (used.Verb.Name == look.Verb.Name || used.Verb.Name == its.LookEmpty?.Verb.Name
                || thing.Actor.TryGet(out Openable? lid) && lid.State is Opened.Opening or Opened.Open or Opened.ForGood && lid.Opens(used.Verb)))
        {
            Close();
            its.Open();
            (Showing, made, IsOpen) = (thing.Id, thing.Actor.Entity, true);
            Read(byThem: true);
            Choose(ofOwn: false, First(inside));
        }
    }

    /// <summary>The next place with something in it, round the end, or where they are when there is none.</summary>
    private void GoOn()
    {
        int count = Side.Places.Count, from = Math.Clamp(chosen, 0, Math.Max(0, count - 1));
        for (int i = 1; i < count; i++)
        {
            if (Side.Places[(from + i) % count] is null) continue;
            string? stayed = Stayed;
            Choose(OnOwn, (from + i) % count);
            Stayed = stayed;
            return;
        }
    }

    /// <summary>Where they begin on a side: at the first thing there. Whoever carries something begins where it can be put, on a pile of the same if there is one.</summary>
    private int First(SearchSide side)
    {
        int free = -1;
        for (int i = 0; i < side.Places.Count; i++)
        {
            bool taken = side.Places[i] is not null;
            if (carried is not { } up)
            {
                if (taken) return i;
            }
            else if ((taken ? side.Places[i]!.Value.Lot.Item == up.Lot.Item : free < 0) && WhyNotThere(side == own, i) is null)
            {
                if (taken) return i;
                free = i;
            }
        }
        return Math.Max(0, free);
    }

    /// <summary>Opens their own pack, and leaves open what is open besides.</summary>
    public Refusal? ShowPack()
    {
        if (!uses.IsUp(who)) return new(RefusalKind.AgainstTheRules, "You can't while you are down.");
        if (Pack is null) return new(RefusalKind.AgainstTheRules, "You carry nothing to look into.");
        IsOpen = true;
        Read(byThem: true);
        Choose(ofOwn: true, First(own));
        return null;
    }

    public void Close()
    {
        (Showing, IsOpen, wantsOwn, wantsWorn, chosen, way, many, meant, lost, carried, Stayed) = (null, false, false, false, 0, 0, null, null, false, null, null);
        if (!KeepsFilter) Filter = -1;
        inside.Clear();
        own.Clear();
        offered.Clear();
        asks.Clear();
    }

    /// <summary>One step back: they let go of what they carry, or close what is open.</summary>
    public void Back()
    {
        if (carried is null) Close();
        else LetGo();
    }

    /// <summary>
    /// Called at every update before it is shown, also while the world stands still. It has what is there now, and closes when
    /// that can't be searched any more. Answers why.
    /// </summary>
    public Refusal? Update()
    {
        if (!IsOpen) return null;
        if (!uses.IsUp(who))
        {
            Close();
            return null;
        }
        if (Showing is string about && Lost(about) is string why)
        {
            Close();
            return new(RefusalKind.Changed, why);
        }
        Read(byThem: false);
        return null;
    }

    private string? Lost(string thing)
    {
        if (!uses.TryGet(thing, out Usable usable) || usable.Actor.Entity != made || !usable.Actor.TryGet(out HoldsThings? its)) return "It isn't there any more.";
        if (uses.Off(who, usable) > Far) return "You are too far away from it now.";
        return uses.AskingOf(who, usable) is Asking asking ? its.Shut(asking) : usable.Person is null ? contents.IsShut : contents.IsAlive;
    }

    /// <summary>Chooses another line of the same side, and goes round at its ends.</summary>
    public void Move(int by)
    {
        if (OnWorn)
        {
            ChooseWorn(((ChosenWorn + by) % own.Worn.Count + own.Worn.Count) % own.Worn.Count);
            return;
        }
        int count = Side.Places.Count;
        if (count == 0) return;
        // From where somebody took a line away it goes on with the next. In a place there is still the place.
        int from = lost && !Side.HasPlaces ? chosen - (by > 0 ? 1 : 0) : Math.Min(chosen, count - 1);
        Choose(OnOwn, ((from + by) % count + count) % count);
    }

    /// <summary>
    /// Goes one further to the right or left, or down or up, as an arrow key says it. Up and down goes through a list or a column and
    /// round at its ends. To the side it goes along the row, and from its end over to the other side: what is open lies to the left of
    /// their own pack, and what they wear to the right of it.
    /// </summary>
    /// <param name="right">1 to the right, -1 to the left.</param>
    /// <param name="down">1 down, -1 up.</param>
    /// <param name="goesOn">Whether they still hold the key. Then it stops at the ends.</param>
    public void Go(int right, int down, bool goesOn = false)
    {
        if (!IsOpen) return;
        if (OnWorn)
        {
            GoWorn(Math.Sign(right), right == 0 ? Math.Sign(down) : 0, goesOn);
            return;
        }
        SearchSide side = Side;
        int columns = side.Columns, count = side.Places.Count, at = Math.Clamp(chosen, 0, Math.Max(0, count - 1)), column = at % columns, row = at / columns;
        if (right != 0)
        {
            int next = column + Math.Sign(right);
            if (next >= 0 && next < columns && row * columns + next < count) Choose(OnOwn, row * columns + next);
            else if (OnOwn && right > 0 && own.Worn.Count > 0)
            {
                if (!goesOn) ChooseWorn(NearestWorn(place => place.Column, place => Math.Abs(place.Row - row)));
            }
            else if (Showing is not null && right > 0 != OnOwn && !goesOn) Choose(!OnOwn, Beside(right > 0 ? own : inside, row, right > 0));
        }
        else if (down != 0 && count > 0)
        {
            if (columns == 1)
            {
                if (!goesOn || (down > 0 ? at < count - 1 : at > 0)) Move(Math.Sign(down));
                return;
            }
            int next = at + Math.Sign(down) * columns;
            if (next >= 0 && next < count) Choose(OnOwn, next);
            else if (!goesOn) Choose(OnOwn, down > 0 ? column : column + (count - 1 - column) / columns * columns);
        }

        // As far down as they are, or the last row there is.
        static int Beside(SearchSide to, int row, bool first) => first ? Math.Clamp(row * to.Columns, 0, Math.Max(0, (to.Places.Count - 1) / to.Columns * to.Columns))
            : Math.Clamp(row * to.Columns + to.Columns - 1, 0, Math.Max(0, to.Places.Count - 1));
    }

    /// <summary>From one place for what is worn to the next one that way. To the left of all of them is their pack.</summary>
    private void GoWorn(int right, int down, bool goesOn)
    {
        GearPlace at = own.Worn[ChosenWorn].Place;
        int next = right != 0 ? NearestWorn(place => Ahead((place.Column - at.Column) * right), place => Math.Abs(place.Row - at.Row))
            : NearestWorn(place => Ahead((place.Row - at.Row) * down), place => Math.Abs(place.Column - at.Column));
        if (next >= 0) ChooseWorn(next);
        else if (goesOn) return;
        else if (right < 0) Choose(ofOwn: true, Math.Clamp((at.Row + 1) * own.Columns - 1, 0, Math.Max(0, own.Places.Count - 1)));
        // Round to the other end.
        else if (down != 0) ChooseWorn(NearestWorn(place => place.Row * down, place => Math.Abs(place.Column - at.Column)));

        static int? Ahead(int far) => far > 0 ? far : null;
    }

    /// <summary>The nearest place one way, and of several the one least far to the side. -1 when there is none that way.</summary>
    private int NearestWorn(Func<GearPlace, int?> far, Func<GearPlace, int> aside)
    {
        int best = -1;
        for (int i = 0; i < own.Worn.Count; i++)
            if (far(own.Worn[i].Place) is int its && (best < 0 || (its, aside(own.Worn[i].Place)).CompareTo((far(own.Worn[best].Place)!.Value, aside(own.Worn[best].Place))) < 0)) best = i;
        return best;
    }

    /// <summary>Goes over to the other side: from what is open to their own pack, or back. With nothing open that is from their pack to what they wear.</summary>
    public void Turn()
    {
        if (Showing is null && own.Worn.Count > 0)
        {
            if (OnWorn) Choose(ofOwn: true, First(own));
            else ChooseWorn(FirstWorn());
        }
        else if (Showing is not null) Choose(!OnOwn, First(OnOwn ? inside : own));
    }

    /// <summary>Where they begin among what they wear: where what they carry goes, or at the first thing there.</summary>
    private int FirstWorn()
    {
        for (int i = 0; i < own.Worn.Count; i++) if (carried is null ? own.Worn[i].Line is not null : WhyNotThere(i) is null) return i;
        return 0;
    }

    /// <summary>Chooses one line, or one place.</summary>
    public void Choose(bool ofOwn, int line) => Choose(ofOwn, line, ofWorn: false);

    /// <summary>Chooses one of the places for what is worn (<see cref="SearchSide.Worn"/>).</summary>
    public void ChooseWorn(int place) => Choose(ofOwn: true, place, ofWorn: true);

    private void Choose(bool ofOwn, int line, bool ofWorn)
    {
        (wantsOwn, wantsWorn, chosen, many, way, lost, Stayed) = (ofOwn, ofWorn, Math.Max(0, line), null, 0, false, null);
        meant = Line?.Lot;
        Offer();
    }

    /// <summary>
    /// Chooses one line or place as a pointer does, which says what it saw there. When something else is there by now nothing is
    /// chosen, and they are told. On what is chosen already it changes nothing.
    /// </summary>
    /// <param name="ofOwn">Whether it is one of their own pack.</param>
    /// <param name="place">Which one, counted from 0. Of a list without any line, -1 means the list.</param>
    /// <param name="key">What was shown there (<see cref="Lot.Key"/>), or null for a free place.</param>
    public Refusal? Point(bool ofOwn, int place, string? key)
    {
        if (!IsOpen) return new(RefusalKind.Changed, "It is closed already.");
        Read(byThem: false);
        SearchSide side = ofOwn ? own : inside;
        if (!ofOwn && Showing is null || place < -1 || place >= side.Places.Count || (place < 0 ? null : side.Places[place]?.Lot.Key) != key) return new(RefusalKind.Changed, "It isn't there any more.");
        if (ofOwn != OnOwn || OnWorn || Math.Max(0, place) != chosen || lost) Choose(ofOwn, place);
        return null;
    }

    /// <summary>The same for a place for what is worn.</summary>
    /// <param name="worn">Which one.</param>
    /// <param name="key">What was shown there, or null for nothing.</param>
    public Refusal? Point(EquipmentSlotId worn, string? key)
    {
        if (!IsOpen) return new(RefusalKind.Changed, "It is closed already.");
        Read(byThem: false);
        int place = 0;
        while (place < own.Worn.Count && own.Worn[place].Place.Id != worn) place++;
        if (place == own.Worn.Count || own.Worn[place].Line?.Lot.Key != key) return new(RefusalKind.Changed, "It isn't there any more.");
        if (ChosenWorn != place) ChooseWorn(place);
        return null;
    }

    /// <summary>More of the chosen line or of what they carry, or fewer: at least one, and at most all.</summary>
    public void More(int by)
    {
        if (carried is { } up)
        {
            carried = up with { Many = (ulong)Math.Clamp((long)up.Many + by, 1, (long)up.Lot.Count) };
            Offer();
            return;
        }
        if (Line is not SearchLine line) return;
        many = (ulong)Math.Clamp((long)Math.Min(Many, line.Lot.Count) + by, 1, (long)line.Lot.Count);
        // All of it stays all of it, also when there is more of it later.
        if (many == line.Lot.Count && !(Doing < offered.Count && offered[Doing].Verb.OneAtATime)) many = null;
        Offer();
    }

    /// <summary>
    /// Picks up the chosen line, as many of it as they have said, or half of that and the odd one too. With something in their hand
    /// already it puts that down.
    /// </summary>
    public Refusal? PickUp(bool half = false)
    {
        if (carried is not null) return PutDown();
        if (lost) return Do();
        if (Line is not SearchLine line) return new(RefusalKind.AgainstTheRules, "There is nothing there to pick up.");
        ulong all = Math.Min(many ?? line.Lot.Count, line.Lot.Count);
        carried = (line.Lot, half ? (all + 1) / 2 : all, OnOwn);
        way = 0;
        Offer();
        return null;
    }

    /// <summary>
    /// Puts down what they carry where they are. On the side it is from it lies there from now on, and a list, which has an order of
    /// its own, has it back. On the other side it is taken, put in, bought or whatever is offered (<see cref="Offered"/>). When that
    /// can't be done they go on carrying it.
    /// <para>What somebody would mind isn't done by putting it down, or a hasty drag would be a theft. They go on carrying it there,
    /// and the key for using things does it once it is held (<see cref="UseKey"/>), as everywhere.</para>
    /// <para>In a place for what is worn it goes on, and from there it comes off, in exchange for what lies where it is put if that goes on there.</para>
    /// </summary>
    public Refusal? PutDown()
    {
        if (carried is not { } up) return new(RefusalKind.AgainstTheRules, "You have picked nothing up.");
        // Back where it was.
        if (OnWorn && own.Worn[ChosenWorn].Line is SearchLine same && same.Lot.Is(up.Lot))
        {
            LetGo();
            return null;
        }
        if (up.OfOwn != OnOwn || Dresses)
        {
            if (offered.Count == 0) return new(RefusalKind.AgainstTheRules, (OnWorn ? WhyNotThere(ChosenWorn) : Dresses ? WhyNotThere(true, Chosen) : null) ?? contents.IsNoPlace);
            return offered[Doing] is { Minded: true, WhyNot: null } ? new(RefusalKind.AgainstTheRules, HoldForIt) : Do();
        }
        if (Side.HasPlaces && Side.Places.Count > 0)
        {
            if (contents.Arrange(up.Lot, up.Many, Math.Clamp(chosen, 0, Side.Places.Count - 1)) is string why) return new(RefusalKind.AgainstTheRules, why);
        }
        LetGo();
        Read(byThem: true);
        return null;
    }

    /// <summary>Lets go of what they carry. It lies where it was.</summary>
    public void LetGo()
    {
        if (carried is null) return;
        (carried, way, many) = (null, 0, null);
        Offer();
    }

    /// <summary>
    /// Why a place wouldn't take what they carry, or null when it would, or when they carry nothing. A screen marks every place by it.
    /// The one they are on may have more against it, which its use says (<see cref="Use.WhyNot"/>).
    /// </summary>
    public string? WhyNotThere(bool ofOwn, int place)
    {
        if (carried is not { } up) return null;
        SearchSide side = ofOwn ? own : inside;
        if (ofOwn && CarriesWorn) return !IsPlaceOfOwn(place) ? contents.IsNoPlace : Undresses(up.Lot, place, out _, out string? stays) is Use use ? use.WhyNot : stays;
        if (up.OfOwn == ofOwn) return side.HasPlaces ? contents.WhyNotThere(up.Lot, up.Many, place) : null;
        if (across is not { } over) return contents.IsNoPlace;
        if (over.WhyNot is not null || !side.HasPlaces || side.Its is not HoldsThings to) return over.WhyNot;
        return Showing is string about && uses.TryGet(about, out Usable usable) && uses.AskingOf(who, usable) is Asking asking ? contents.WhyNotThere(asking, over.Verb, up.Lot, up.Many, to, place) : contents.IsNoPlace;
    }

    /// <summary>Why one of the places for what is worn wouldn't take what they carry, or null when it would.</summary>
    /// <param name="worn">Which of <see cref="SearchSide.Worn"/>.</param>
    public string? WhyNotThere(int worn)
    {
        if (carried is not { } up || Gear is null || own.Worn[worn].Line is SearchLine line && line.Lot.Is(up.Lot)) return null;
        if (!up.OfOwn) return Gear.TakeItFirst;
        if (CarriesWorn) return Gear.IsWornAlready;
        return PutsOn(up.Lot, worn, out _) is Use use ? use.WhyNot : Gear.DoesNotGo;
    }

    /// <summary>What puts one of their own things in a place for what is worn, as the game offers it, or null when it doesn't go there.</summary>
    private Use? PutsOn(in Lot lot, int worn, out Portion what)
    {
        what = new Portion(lot, 1) { Worn = own.Worn[worn].Place.Id };
        return Gear!.PutsOn(lot, worn) is Verb verb ? OfOwn(verb, what) : null;
    }

    /// <summary>
    /// What puts something that they wear in a place of their pack: it comes off, or what lies there goes on instead of it. Null when that can't be, and then why.
    /// </summary>
    private Use? Undresses(in Lot lot, int place, out Portion what, out string? why)
    {
        why = contents.IsTaken;
        // A list has an order of its own, and it goes in there wherever they put it.
        if (!own.HasPlaces || own.Places[place] is null)
        {
            what = new Portion(lot, 1) { Onto = own.HasPlaces ? place : null };
            return OfOwn(Gear!.TakesOff, what);
        }
        // What is worn in two places may give way in either.
        Lot instead = own.Places[place]!.Value.Lot;
        int worn = own.FindWorn(lot);
        for (int i = worn + 1; i < own.Worn.Count && Gear!.PutsOn(instead, worn) is null; i++) if (own.Worn[i].Line is SearchLine line && line.Lot.Is(lot)) worn = i;
        return PutsOn(instead, worn, out what);
    }

    /// <summary>Whether something that they wear can be put there. A list takes it wherever that is, also with nothing in it.</summary>
    private bool IsPlaceOfOwn(int place) => !own.HasPlaces || place >= 0 && place < own.Places.Count;

    private Use? OfOwn(Verb verb, in Portion what)
    {
        if (Self is not string self || !uses.TryGet(self, out Usable usable)) return null;
        uses.Of(who, usable, single, what);
        foreach (Use use in single) if (use.Verb.Name == verb.Name) return use;
        return null;
    }

    /// <summary>From which place on sorting changes anything on a side, counted from 1, or null when it is all of them.</summary>
    public int? OnlySortsFrom(bool ofOwn) => (ofOwn ? own : inside).SortsFrom is > 0 and int first ? first + 1 : null;

    /// <summary>
    /// Sorts the side they are on, in the game's order. Whoever carries something lets go of it first. A list has an order already.
    /// </summary>
    public Refusal? Sort()
    {
        if (!IsOpen || !Side.HasPlaces) return new(RefusalKind.AgainstTheRules, "There are no places here to sort.");
        LetGo();
        contents.Sort(Side.Its!);
        // They stay where they are, and what lies there now is what they mean.
        meant = null;
        Read(byThem: true);
        return null;
    }

    /// <summary>Has the key do another of the things that are offered.</summary>
    public void Another(int by = 1)
    {
        if (offered.Count > 0) way = ((Doing + by) % offered.Count + offered.Count) % offered.Count;
    }

    /// <summary>
    /// Does what is chosen, or another of the things that are offered. When that can't be done, everything stays as they had
    /// chosen it. When somebody else has taken what they meant, nothing happens, and they aren't given the next line for it.
    /// Nothing happens either when it would be something else now than they were told, or when somebody has come to mind it.
    /// </summary>
    public Refusal? Do(int? use = null)
    {
        if (carried is { } up && up.OfOwn == OnOwn && !(Dresses && offered.Count > 0)) return PutDown();
        if (lost && carried is null)
        {
            Choose(OnOwn, chosen);
            return new(RefusalKind.Changed, "It isn't there any more.");
        }
        int at = use ?? Doing;
        if (at < 0 || at >= asks.Count) return new(RefusalKind.NoSuchCommand, "There is nothing there to choose.");
        // They get what they were shown. If there is less of it now, they are told.
        (Asked shown, Named told) = asks[at];
        Read(byThem: false);
        if (lost && carried is null) return Do();
        if (uses.Changed(who, told) is Refusal changed) return changed;
        pointed = told;
        try
        {
            return ask(shown);
        }
        finally
        {
            pointed = null;
        }
    }

    /// <summary>The word for everything there is.</summary>
    internal const string All = "all";
    internal static bool IsAll(string name) => name.Equals(All, StringComparison.OrdinalIgnoreCase);

    /// <summary>The names for which something can be done with what is before them, as whoever types says them.</summary>
    internal IEnumerable<string> Names(Verb verb)
    {
        if (pointed is Named told && told.Verb.Name == verb.Name && pointedName is string direct)
        {
            yield return direct;
            yield break;
        }
        Refresh();
        bool any = false;
        foreach (SearchLine line in inside.Lines.Concat(own.Lines).ToArray())
            if (Find(verb, line.Name, null) is not null)
            {
                any = true;
                yield return line.Name;
            }
        if (any && Showing is not null && (verb.Name == contents.Take.Verb.Name || verb.Name == contents.Put.Verb.Name)) yield return All;
    }

    /// <summary>How many of a named pile can be handled by this verb right now, or null when no finite count applies (such as "all").</summary>
    internal double? Available(Verb verb, string? name)
    {
        if (name is null || IsAll(name)) return null;
        Refresh();
        return Find(verb, name, null) is Named { What.Of: Lot lot } ? lot.Count : null;
    }

    /// <summary>Whether doing this verb to a named pile (and optional count) would be minded by somebody.</summary>
    internal bool IsMinded(Verb verb, string? name, double? much)
    {
        if (name is null) return false;
        Refresh();
        return Find(verb, name, much) is Named { Minded: true };
    }

    /// <summary>True when <paramref name="thing"/> is an open container with at least one pile that can be taken via the radial.</summary>
    public bool HasTakeOptions(string thing) => TakeOptions(thing, out _, out _, out _).Count > 0;

    /// <summary>Why <paramref name="thing"/> cannot currently be taken from via the radial (e.g. shut or gone), or null when open.</summary>
    internal string? WhyCannotTake(string thing)
    {
        if (!uses.TryGet(thing, out Usable usable) || !usable.Actor.TryGet(out HoldsThings? its) || its.Look is null) return "It isn't there any more.";
        if (uses.AskingOf(who, usable) is not Asking asking) return usable.Person is null ? contents.IsShut : contents.IsAlive;
        return its.Shut(asking);
    }

    /// <summary>
    /// Piles that can be taken directly from an open container <paramref name="thing"/> (e.g. via the unified radial when
    /// holding Use on a wagon or open chest). Identical stacks are merged into one entry with their sum; distinct items sharing a
    /// base name are labelled with what sets them apart. Empty when <paramref name="thing"/> is shut, not a container, or empty.
    /// </summary>
    internal List<(string Name, string Label, Lot Lot, bool Minded, string VerbLabel)> TakeOptions(string thing, out bool canTakeAll, out bool takeAllMinded, out string takeAllVerbLabel)
    {
        (canTakeAll, takeAllMinded, takeAllVerbLabel) = (false, false, "Take");
        List<(string Name, string Label, Lot Lot, bool Minded, string VerbLabel)> result = [];
        if (!uses.TryGet(thing, out Usable usable) || !usable.Actor.TryGet(out HoldsThings? its) || its.Look is null) return result;
        if (uses.AskingOf(who, usable) is not Asking asking || its.Shut(asking) is not null) return result;
        IReadOnlyList<Lot> merged = its.Merged;
        Dictionary<string, int> byCall = new(StringComparer.OrdinalIgnoreCase);
        foreach (Lot lot in merged)
        {
            string baseCall = contents.Rules.Call(lot);
            byCall[baseCall] = byCall.TryGetValue(baseCall, out int count) ? count + 1 : 1;
        }
        List<string> usedNames = new(merged.Count);
        List<string> usedLabels = new(merged.Count);
        foreach (Lot lot in merged)
        {
            uses.Of(who, usable, asked, new Portion(lot, lot.Count));
            foreach (Use use in asked)
            {
                if (use.Verb.Name != contents.Take.Verb.Name) continue;
                string baseCall = contents.Rules.Call(lot);
                string name = baseCall;
                for (int n = 2; usedNames.Exists(one => one.Equals(name, StringComparison.OrdinalIgnoreCase)); n++) name = $"{baseCall}-{n}";
                usedNames.Add(name);
                string baseLabel = Commands.Radial.Humanize(baseCall);
                string label;
                if (byCall[baseCall] == 1)
                {
                    label = baseLabel;
                }
                else
                {
                    string more = contents.Rules.More(lot).Trim().TrimStart(',').Trim();
                    string? whose = contents.Ownership?.Says(who, lot);
                    string qualifier = (more.Length > 0, !string.IsNullOrEmpty(whose)) switch
                    {
                        (true, true) => $"{more}, {whose}",
                        (true, false) => more,
                        (false, true) => whose!,
                        _ => "",
                    };
                    string candidate = qualifier.Length > 0 ? $"{baseLabel} ({qualifier})" : baseLabel;
                    label = candidate;
                    for (int n = 2; usedLabels.Exists(one => one.Equals(label, StringComparison.OrdinalIgnoreCase)); n++) label = $"{candidate} {n}";
                }
                usedLabels.Add(label);
                result.Add((name, label, lot, use.Minded, VerbLabelOf(use)));
                break;
            }
        }
        if (result.Count > 1)
        {
            uses.Of(who, usable, asked, Portion.Everything);
            foreach (Use use in asked)
            {
                if (use.Verb.Name != contents.Take.Verb.Name) continue;
                (canTakeAll, takeAllMinded, takeAllVerbLabel) = (true, use.Minded, VerbLabelOf(use));
                break;
            }
        }
        return result;

        static string VerbLabelOf(in Use use) => use.Words.StartsWith("Steal", StringComparison.Ordinal) ? "Steal" : "Take";
    }

    /// <summary>Why taking <paramref name="many"/> of <paramref name="lot"/> (or everything when null) from <paramref name="thing"/> would be refused now, or null.</summary>
    internal Refusal? WouldRefuseTake(string thing, Lot? lot, ulong? many)
    {
        if (!uses.TryGet(thing, out Usable usable)) return new(RefusalKind.Changed, "It isn't there any more.");
        Portion portion = lot is Lot pile ? new(pile, many ?? pile.Count) : Portion.Everything;
        uses.Of(who, usable, asked, portion);
        foreach (Use use in asked)
        {
            if (use.Verb.Name != contents.Take.Verb.Name) continue;
            return uses.WouldRefuse(who, new Named(thing, usable.Actor.Entity, use.Verb, use.Words, use.Minded) { What = portion });
        }
        return new(RefusalKind.Changed, "It isn't there any more.");
    }

    /// <summary>Takes <paramref name="many"/> of <paramref name="lot"/> (or everything when <paramref name="lot"/> is null) from <paramref name="thing"/> through the game's action path.</summary>
    internal Refusal? TakeFrom(string thing, string name, Lot? lot, ulong? many)
    {
        if (!uses.TryGet(thing, out Usable usable)) return new(RefusalKind.Changed, "It isn't there any more.");
        Portion portion = lot is Lot pile ? new(pile, many ?? pile.Count) : Portion.Everything;
        uses.Of(who, usable, asked, portion);
        Use? found = null;
        foreach (Use use in asked) if (use.Verb.Name == contents.Take.Verb.Name) { found = use; break; }
        if (found is not Use take) return new(RefusalKind.Changed, "It isn't there any more.");
        string targetName = lot is null ? All : name;
        pointed = new Named(thing, usable.Actor.Entity, take.Verb, take.Words, take.Minded) { What = portion };
        pointedName = targetName;
        try
        {
            return ask(new Asked(take.Verb.Name, targetName, lot is null ? null : (double?)portion.Many));
        }
        finally
        {
            (pointed, pointedName) = (null, null);
        }
    }

    /// <summary>What somebody means who says a verb, a name and a number, as it stands now. Null when that can't be done with any such thing here.</summary>
    internal Named? Find(Verb verb, string name, double? much)
    {
        // Whoever has it before them means that one, and where they put it.
        if (pointed is Named told && told.Verb.Name == verb.Name && told.What is Portion shown)
            return shown.Of is not Lot was ? Offers(told.Thing, shown) : Now(was) is Lot now ? Offers(told.Thing, shown with { Of = now }) : null;
        // The same name may be on both sides, and what they say they would do with it tells which one they mean.
        return (OfInside() ?? OfOwn()) ?? (much is null && IsAll(name) ? Offers(Showing, Portion.Everything) : null);

        Named? OfInside()
        {
            foreach (SearchLine line in inside.Lines) if (Same(line) && Offers(Showing, Some(line)) is Named found) return found;
            return null;
        }

        Named? OfOwn()
        {
            foreach (SearchLine line in own.Lines) if (Same(line) && (Offers(Showing, Some(line)) ?? Offers(Self, Some(line))) is Named found) return found;
            return null;
        }

        Lot? Now(in Lot was) => own.FindWorn(was) is >= 0 and int worn ? own.Worn[worn].Line?.Lot
            : own.Find(was) is >= 0 and int mine ? own.Places[mine]?.Lot
            : inside.Find(was) is >= 0 and int there ? inside.Places[there]?.Lot
            : pointedName is not null && uses.TryGet(told.Thing, out Usable container) && container.Actor.TryGet(out HoldsThings? its) && its.TryFind(was, out Lot fresh) ? fresh
            : null;
        bool Same(in SearchLine line) => line.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        Portion Some(in SearchLine line) => new(line.Lot, much is double number ? (ulong)number : verb.OneAtATime ? 1 : line.Lot.Count);
        Named? Offers(string? about, in Portion some)
        {
            if (about is null || !uses.TryGet(about, out Usable usable)) return null;
            uses.Of(who, usable, asked, some);
            foreach (Use use in asked) if (use.Verb.Name == verb.Name) return new Named(about, usable.Actor.Entity, use.Verb, use.Words, use.Minded) { What = some };
            return null;
        }
    }

    /// <summary>What there is, in words, for whoever can't see it.</summary>
    internal string Says(string about) => Says(about, inside.Lines);
    internal string SaysPack() => Says("You carry", own.Lines);

    private string Says(string about, IReadOnlyList<SearchLine> lines)
    {
        return $"{about}: {(lines.Count == 0 ? "nothing" : string.Join(", ", lines.Select(Says)))}.";

        string Says(SearchLine line)
        {
            string said = line.Lot.Unique is null ? $"{line.Name} {line.Lot.Count}" : line.Name;
            return (contents.Ownership?.Says(who, said, line.Lot) ?? said) + contents.Rules.More(line.Lot);
        }
    }

    /// <summary>The same as whole lines that can be typed.</summary>
    internal List<Offer> Lines()
    {
        Refresh();
        List<Offer> lines = [];
        foreach (SearchLine line in inside.Lines) Add(line, Showing);
        foreach (SearchLine line in own.Lines)
        {
            Add(line, Showing);
            Add(line, Self);
        }
        return lines;

        void Add(in SearchLine line, string? about)
        {
            if (about is null || !uses.TryGet(about, out Usable usable)) return;
            Ask(usable, line.Lot, null);
            foreach (Use use in asked) lines.Add(new Offer($"{use.Verb.Name} {line.Name}", use.Words) { Refused = use.WhyNot });
        }
    }

    /// <summary>For whoever types: the pile of that name in their own pack that lies first, or in what is open when they have no such thing. It opens nothing.</summary>
    internal Lot? Pile(string name)
    {
        Refresh();
        foreach (SearchSide side in (SearchSide[])[own, inside])
            if (side.HasPlaces) foreach (SearchLine? there in side.Places.Concat(side.Worn.Select(static worn => worn.Line))) if (there is SearchLine line && line.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return line.Lot;
        return null;
    }

    /// <summary>The names of everything that lies in a place.</summary>
    internal IEnumerable<string> Piles()
    {
        Refresh();
        return own.Places.Concat(own.Worn.Select(static worn => worn.Line)).Concat(inside.Places).Where(there => there is SearchLine { Lot.Its.Layout: not null }).Select(there => there!.Value.Name).Distinct().ToArray();
    }

    /// <summary>Whether they carry a pack in which things lie in places.</summary>
    internal bool PackHasPlaces => Pack?.Layout is not null;

    /// <summary>Tidies up their own pack, whether or not it is open.</summary>
    internal void SortPack()
    {
        LetGo();
        contents.Sort(Pack!);
        if (!IsOpen) return;
        if (OnOwn) meant = null;
        Read(byThem: OnOwn);
    }

    /// <summary>What lies in each place where that is, or in their pack, for whoever can't see it: "1 bread 3, 4 apple 2".</summary>
    internal string SaysPlaces(Lot? about)
    {
        Refresh();
        bool other = about is Lot one && own.Its?.Container.Owner != one.In;
        string there = string.Join(", ", (other ? inside : own).Places.Select((line, place) => line is SearchLine its ? $"{place + 1} {its.Name}{(its.Lot.Unique is null ? $" {its.Lot.Count}" : "")}" : null).OfType<string>());
        return $"{(other ? "There" : "In your pack")}, by place: {(there.Length == 0 ? "nothing" : there)}.";
    }

    /// <summary>
    /// What would be typed to do the plainest thing there is to do with one of a pile in their own pack, such as "eat bread", for the
    /// hotbar or a ring of commands. It is never to put it down. Null when there is no such thing, and then why.
    /// </summary>
    public Asked? Request(in Lot lot, out string? whyNot)
    {
        whyNot = "There is nothing to do with it but carry it.";
        Refresh();
        if (own.Its is not HoldsThings pack || own.Find(lot) < 0 && own.FindWorn(lot) < 0 && !Holds(own.Lines, lot))
        {
            whyNot = "You don't carry it yet.";
            return null;
        }
        if (Self is not string self || !uses.TryGet(self, out Usable usable)) return null;
        Lot meant = lot;
        string name = own.Lines.FirstOrDefault(line => line.Lot.Is(meant)).Name ?? own.Places[own.Find(lot)]!.Value.Name;
        uses.Of(who, usable, asked, new Portion(lot, 1));
        foreach (Use use in asked)
        {
            if (use.Verb.Name == pack.OfTheirOwn?.Name) continue;
            whyNot = null;
            return new Asked(use.Verb.Name, name);
        }
        return null;

        static bool Holds(IReadOnlyList<SearchLine> lines, in Lot lot)
        {
            foreach (SearchLine line in lines) if (line.Lot.Is(lot)) return true;
            return false;
        }
    }

    /// <summary>Whether they still have some of a pile in their own pack.</summary>
    internal bool Carries(in Lot lot) => Pack is HoldsThings pack && pack.TryFind(lot, out _);

    private string? Self => uses.IdOf(who);
    private HoldsThings? Pack => uses.Asks(who) is Actor self ? Contents.PackOf(self) : null;

    /// <summary>Has what is there now. With nothing open that is what they carry, and its names count only for as long as it takes to say them.</summary>
    private void Refresh()
    {
        if (IsOpen) Read(byThem: false);
        else own.Read(Pack, merged: true, contents.Rules, Gear);
    }

    /// <summary>
    /// Reads both sides again, and keeps to the line that was chosen, wherever that is now. Whoever is on a place stays there when
    /// they have done something with it themselves, whatever lies in it then.
    /// </summary>
    /// <param name="byThem">Whether they have just done something with it themselves. Then the next line is chosen when that one has gone.</param>
    private void Read(bool byThem)
    {
        inside.Read(Showing is string thing && uses.TryGet(thing, out Usable usable) && usable.Actor.TryGet(out HoldsThings? its) ? its : null, merged: false, contents.Rules);
        own.Read(Pack, merged: true, contents.Rules, Gear);
        if (carried is { } up)
        {
            // It is what they carry as long as it lies there.
            SearchSide from = up.OfOwn ? own : inside;
            carried = (from.FindWorn(up.Lot) is >= 0 and int on ? from.Worn[on].Line : from.Find(up.Lot) is >= 0 and int at ? from.Places[at] : null) is SearchLine there ? (there.Lot, Math.Min(up.Many, there.Lot.Count), up.OfOwn) : null;
            if (carried is null) way = 0;
        }
        // Among what they wear they stay on the place, whatever is in it.
        if (meant is Lot was && !lost && !OnWorn && !(byThem && Side.HasPlaces))
        {
            int now = Side.Find(was);
            if (now >= 0) chosen = now;
            else (many, way, lost) = (null, 0, !byThem);
        }
        if (Line is SearchLine line)
        {
            // There may be fewer now than they meant.
            if (many > line.Lot.Count) many = null;
            meant = line.Lot;
        }
        else if (!lost) meant = null;
        Offer();
    }

    private void Offer()
    {
        offered.Clear();
        asks.Clear();
        across = null;
        if (carried is { } up)
        {
            Across(up.Lot, up.Many, up.OfOwn);
            if (Dresses) Dress(up.Lot);
            return;
        }
        // In a free place there is still everything else to take. What they carry they mean by itself.
        if (Line is SearchLine line)
        {
            Add(Showing, line);
            if (OnOwn) Add(Self, line);
            // The plainest thing to do with what is worn is to take it off, and with what can be, with nothing else open, to put it on.
            if (OnOwn && Gear is not null && (OnWorn || Showing is null) && (OnWorn ? Gear.TakesOff : Gear.PutsOn(line.Lot)) is Verb plainest) First(plainest);
        }
        else if (lost || OnOwn) return;
        if (Side.Lines.Count < (Line is null ? 1 : 2) || Showing is not string about || !uses.TryGet(about, out Usable open)) return;
        uses.Of(who, open, asked, Portion.Everything);
        foreach (Use use in asked) if (use.Verb.Name == (OnOwn ? contents.Put : contents.Take).Verb.Name) Add(about, open, use, Portion.Everything, All, null);
    }

    private void First(Verb verb)
    {
        int at = offered.FindIndex(use => use.Verb.Name == verb.Name);
        if (at <= 0) return;
        (Use use, var its) = (offered[at], asks[at]);
        offered.RemoveAt(at);
        asks.RemoveAt(at);
        offered.Insert(0, use);
        asks.Insert(0, its);
    }

    /// <summary>What can be done with what they carry once it is over on the other side: first what nobody minds.</summary>
    private void Across(in Lot lot, ulong some, bool ofOwn)
    {
        if (Showing is not string about || !uses.TryGet(about, out Usable open)) return;
        // Whether it can be carried over at all is the same for every place, and is known before they are there.
        bool there = ofOwn != OnOwn;
        Portion what = new(lot, some);
        uses.Of(who, open, asked, what);
        across = First(asked);
        // Out of a chest it goes into the pack first, and not straight on.
        if (!there || OnWorn) return;
        if (Side.HasPlaces && Chosen >= 0)
        {
            what = what with { Onto = Chosen };
            uses.Of(who, open, asked, what);
        }
        Lot carries = lot;
        string name = (ofOwn ? own : inside).Lines.FirstOrDefault(line => line.Lot.Is(carries)).Name ?? "";
        for (int minded = 0; minded < 2; minded++)
            foreach (Use use in asked) if (GoesOver(use) && use.Minded == (minded == 1)) Add(about, open, use, what, name, some);
    }

    /// <summary>What puts what they carry on, or takes it off, where they are.</summary>
    private void Dress(in Lot lot)
    {
        Portion what = default;
        Use? use = null;
        if (!OnWorn) use = IsPlaceOfOwn(Chosen) ? Undresses(lot, Chosen, out what, out _) : null;
        else if (!CarriesWorn) use = PutsOn(lot, ChosenWorn, out what);
        if (use is not Use does || Self is not string self || !uses.TryGet(self, out Usable usable)) return;
        Lot moves = what.Of!.Value;
        Add(self, usable, does, what, own.Lines.FirstOrDefault(line => line.Lot.Is(moves)).Name ?? "", null);
    }

    private Use? First(List<Use> all)
    {
        Use? first = null;
        foreach (Use use in all) if (GoesOver(use) && (first is not Use one || one.Minded && !use.Minded)) first = use;
        return first;
    }

    private bool GoesOver(in Use use) => use.Verb.HandsOver || use.Verb.Name == contents.Take.Verb.Name || use.Verb.Name == contents.Put.Verb.Name;

    private void Add(string? about, in SearchLine line)
    {
        if (about is null || !uses.TryGet(about, out Usable usable)) return;
        Ask(usable, line.Lot, many);
        foreach (Use use in asked)
        {
            ulong some = many ?? (use.Verb.OneAtATime ? 1 : line.Lot.Count);
            Add(about, usable, use, new(line.Lot, some), line.Name, some);
        }
    }

    private void Add(string about, in Usable usable, in Use use, in Portion some, string to, double? much)
    {
        offered.Add(use);
        asks.Add((new Asked(use.Verb.Name, to, much), new Named(about, usable.Actor.Entity, use.Verb, use.Words, use.Minded) { What = some }));
    }

    /// <summary>Asks what they can do with so many of a lot. When they haven't said how many, that is all of it, or one where the use goes <see cref="Verb.OneAtATime"/>.</summary>
    private void Ask(in Usable usable, in Lot lot, ulong? many)
    {
        uses.Of(who, usable, asked, new Portion(lot, many ?? lot.Count));
        if (many is not null || lot.Count == 1 || !asked.Exists(static use => use.Verb.OneAtATime)) return;
        uses.Of(who, usable, single, new Portion(lot, 1));
        for (int i = 0; i < asked.Count; i++)
            if (asked[i].Verb.OneAtATime)
                foreach (Use one in single) if (one.Verb.Name == asked[i].Verb.Name) asked[i] = one;
    }
}
