using Rusty.Engine.Entities;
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
/// <para>One line is chosen, on one of the two sides, and one of the things they can do with it. That is what the key does
/// (<see cref="UseKey.Search"/>).</para>
/// </summary>
/// <param name="uses">What there is to use.</param>
/// <param name="contents">What it holds.</param>
/// <param name="who">The player.</param>
/// <param name="ask">The game's one way to ask for anything, as <see cref="UseKey"/> has it.</param>
public sealed class Search(Uses uses, Contents contents, ActorId who, Func<Asked, Refusal?> ask)
{
    private readonly List<SearchLine> inside = [], own = [];
    private readonly List<Use> offered = [], asked = [], single = [];
    // For each of what is offered, what it would be asked for with, and what they were told it is.
    private readonly List<(Asked Asked, Named Told)> asks = [];
    private EntityId made;
    private bool wantsOwn;
    private int chosen, way;
    private ulong? many;
    // Which lot the chosen line is, and whether somebody else has taken it from under their hand.
    private Lot? meant;
    private bool lost;
    // While the key asks for a line by its name, which the other side may have too.
    private bool ownFirst;

    /// <summary>How far off what they have open may be, in metres. A little more than they reach, so that half a step back doesn't close it.</summary>
    public float Far { get; init; } = 3.5f;

    /// <summary>The thing or person they have open, by <see cref="Thing.Id"/>, or null when it is their own pack alone, or nothing.</summary>
    public string? Showing { get; private set; }

    /// <summary>Whether anything is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>What is in it, and what they carry themselves. The same lists are filled again whenever something has changed.</summary>
    public IReadOnlyList<SearchLine> Inside => inside;
    public IReadOnlyList<SearchLine> Own => own;

    /// <summary>
    /// Whether the chosen line is one of their own pack. Taking the last thing out of a chest doesn't go over to it, or pressing
    /// the key once too often would put something in.
    /// </summary>
    public bool OnOwn => wantsOwn || Showing is null;

    /// <summary>Which line is chosen, on the side it is on. None, -1, when there is no line, or when somebody else took the one they had chosen.</summary>
    public int Chosen => lost || !IsOpen ? -1 : Math.Min(chosen, Side.Count - 1);
    private List<SearchLine> Side => OnOwn ? own : inside;
    private SearchLine? Line => Chosen < 0 ? null : Side[Chosen];

    /// <summary>How many of the chosen line they mean: until they say so, all of it, or one if the key would use it up (<see cref="Verb.OneAtATime"/>).</summary>
    public ulong Many => Line is SearchLine line ? many ?? (Doing < offered.Count && offered[Doing].Verb.OneAtATime ? 1 : line.Lot.Count) : 0;

    /// <summary>What they can do with so many of the chosen line, and last with everything on its side, and which of it the key does.</summary>
    public IReadOnlyList<Use> Offered => offered;
    public int Doing => Math.Clamp(way, 0, Math.Max(0, offered.Count - 1));

    /// <summary>What the key does now, or null when nothing is offered.</summary>
    internal (Lot? Lot, Asked Asked, Use Use)? Meant => Doing < offered.Count ? (Line?.Lot, asks[Doing].Asked, offered[Doing]) : null;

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
                Read(byThem: true);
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
        }
    }

    /// <summary>Opens their own pack, and leaves open what is open besides.</summary>
    public Refusal? ShowPack()
    {
        if (!uses.IsUp(who)) return new(RefusalKind.AgainstTheRules, "You can't while you are down.");
        if (Pack is null) return new(RefusalKind.AgainstTheRules, "You carry nothing to look into.");
        IsOpen = true;
        Read(byThem: true);
        Choose(ofOwn: true, 0);
        return null;
    }

    public void Close()
    {
        (Showing, IsOpen, wantsOwn, chosen, way, many, meant, lost) = (null, false, false, 0, 0, null, null, false);
        inside.Clear();
        own.Clear();
        offered.Clear();
        asks.Clear();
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
        return uses.AskingOf(who, usable) is Asking asking && its.IsOpen(asking) ? null : usable.Person is null ? contents.IsShut : contents.IsAlive;
    }

    /// <summary>Chooses another line of the same side, and goes round at its ends.</summary>
    public void Move(int by)
    {
        if (Side.Count == 0) return;
        // From where somebody took a line away it goes on with the next.
        int from = lost ? chosen - (by > 0 ? 1 : 0) : Chosen;
        Choose(OnOwn, ((from + by) % Side.Count + Side.Count) % Side.Count);
    }

    /// <summary>Goes over to the other side: from what is open to their own pack, or back.</summary>
    public void Turn()
    {
        if (Showing is not null) Choose(!OnOwn, 0);
    }

    /// <summary>Chooses one line, as a pointer does.</summary>
    public void Choose(bool ofOwn, int line)
    {
        (wantsOwn, chosen, many, way, lost) = (ofOwn, Math.Max(0, line), null, 0, false);
        meant = Line?.Lot;
        Offer();
    }

    /// <summary>More of the chosen line, or fewer: at least one, and at most all.</summary>
    public void More(int by)
    {
        if (Line is not SearchLine line) return;
        many = (ulong)Math.Clamp((long)Math.Min(Many, line.Lot.Count) + by, 1, (long)line.Lot.Count);
        // All of it stays all of it, also when there is more of it later.
        if (many == line.Lot.Count && !(Doing < offered.Count && offered[Doing].Verb.OneAtATime)) many = null;
        Offer();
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
        if (lost)
        {
            Choose(OnOwn, chosen);
            return new(RefusalKind.Changed, "It isn't there any more.");
        }
        int at = use ?? Doing;
        if (at < 0 || at >= asks.Count) return new(RefusalKind.NoSuchCommand, "There is nothing there to choose.");
        // They get what they were shown. If there is less of it now, they are told.
        (Asked shown, Named told) = asks[at];
        Read(byThem: false);
        if (lost) return Do();
        if (uses.Changed(who, told) is Refusal changed) return changed;
        ownFirst = OnOwn;
        try
        {
            return ask(shown);
        }
        finally
        {
            ownFirst = false;
        }
    }

    /// <summary>The word for everything there is.</summary>
    internal const string All = "all";
    internal static bool IsAll(string name) => name.Equals(All, StringComparison.OrdinalIgnoreCase);

    /// <summary>The names for which something can be done with what is before them, as whoever types says them.</summary>
    internal IEnumerable<string> Names(Verb verb)
    {
        Refresh();
        bool any = false;
        foreach (SearchLine line in inside.Concat(own).ToArray())
            if (Find(verb, line.Name, null) is not null)
            {
                any = true;
                yield return line.Name;
            }
        if (any && Showing is not null && (verb.Name == contents.Take.Verb.Name || verb.Name == contents.Put.Verb.Name)) yield return All;
    }

    /// <summary>What somebody means who says a verb, a name and a number, as it stands now. Null when that can't be done with any such thing here.</summary>
    internal Named? Find(Verb verb, string name, double? much)
    {
        // The same name may be on both sides, and what they say they would do with it tells which one they mean.
        return (ownFirst ? OfOwn() ?? OfInside() : OfInside() ?? OfOwn()) ?? (much is null && IsAll(name) ? Offers(Showing, Portion.Everything) : null);

        Named? OfInside()
        {
            foreach (SearchLine line in inside) if (Same(line) && Offers(Showing, Some(line)) is Named found) return found;
            return null;
        }

        Named? OfOwn()
        {
            foreach (SearchLine line in own) if (Same(line) && (Offers(Showing, Some(line)) ?? Offers(Self, Some(line))) is Named found) return found;
            return null;
        }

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
    internal string Says(string about) => Says(about, inside);
    internal string SaysPack() => Says("You carry", own);

    private string Says(string about, List<SearchLine> lines)
    {
        return $"{about}: {(lines.Count == 0 ? "nothing" : string.Join(", ", lines.Select(Says)))}.";

        string Says(SearchLine line)
        {
            string said = line.Lot.Unique is null ? $"{line.Name} {line.Lot.Count}" : line.Name;
            return contents.Ownership?.Says(who, said, line.Lot) ?? said;
        }
    }

    /// <summary>The same as whole lines that can be typed.</summary>
    internal List<Offer> Lines()
    {
        Refresh();
        List<Offer> lines = [];
        foreach (SearchLine line in inside) Add(line, Showing);
        foreach (SearchLine line in own)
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

    private string? Self => uses.IdOf(who);
    private HoldsThings? Pack => uses.Asks(who) is Actor self ? Contents.PackOf(self) : null;

    /// <summary>Has what is there now. With nothing open that is what they carry, and its names count only for as long as it takes to say them.</summary>
    private void Refresh()
    {
        if (IsOpen) Read(byThem: false);
        else Read(Pack, own);
    }

    /// <summary>Reads both sides again, and keeps to the line that was chosen, wherever that is now.</summary>
    /// <param name="byThem">Whether they have just done something with it themselves. Then the next line is chosen when that one has gone.</param>
    private void Read(bool byThem)
    {
        Read(Showing is string thing && uses.TryGet(thing, out Usable usable) && usable.Actor.TryGet(out HoldsThings? its) ? its : null, inside);
        Read(Pack, own);
        if (meant is Lot was && !lost)
        {
            int now = Side.FindIndex(line => line.Lot.Is(was));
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

    private void Read(HoldsThings? its, List<SearchLine> into)
    {
        if (its is null)
        {
            into.Clear();
            return;
        }
        IReadOnlyList<Lot> lots = its.Person == who ? its.Lines : its.Lots;
        bool same = lots.Count == into.Count;
        for (int i = 0; same && i < lots.Count; i++) same = lots[i] == into[i].Lot;
        if (same) return;
        // Two of one name are told apart by a number. What was there before keeps its name, also when the first of them has gone:
        // else a line said twice would do something to another the second time.
        SearchLine[] before = [.. into];
        into.Clear();
        foreach (Lot lot in lots) into.Add(new(before.FirstOrDefault(line => line.Name is not null && line.Lot.Is(lot)).Name ?? "", lot));
        for (int i = 0; i < into.Count; i++)
        {
            if (into[i].Name.Length > 0) continue;
            string called = contents.Rules.Call(into[i].Lot), name = called;
            for (int number = 2; into.Exists(line => line.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); number++) name = $"{called}-{number}";
            into[i] = into[i] with { Name = name };
        }
    }

    private void Offer()
    {
        offered.Clear();
        asks.Clear();
        if (Line is not SearchLine line) return;
        Add(Showing, line);
        if (OnOwn) Add(Self, line);
        if (Side.Count < 2 || Showing is not string about || !uses.TryGet(about, out Usable open)) return;
        uses.Of(who, open, asked, Portion.Everything);
        foreach (Use use in asked) if (use.Verb.Name == (OnOwn ? contents.Put : contents.Take).Verb.Name) Add(about, open, use, Portion.Everything, All, null);
    }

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
