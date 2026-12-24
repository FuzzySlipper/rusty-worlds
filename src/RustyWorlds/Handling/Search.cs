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
/// </summary>
/// <param name="uses">What there is to use.</param>
/// <param name="contents">What it holds.</param>
/// <param name="who">The player.</param>
/// <param name="ask">The game's one way to ask for anything, as <see cref="UseKey"/> has it.</param>
public sealed class Search(Uses uses, Contents contents, ActorId who, Func<Asked, Refusal?> ask)
{
    private readonly List<SearchLine> inside = [], own = [];
    private readonly List<Use> offered = [], asked = [];
    private EntityId made;
    private bool wantsOwn;
    private int chosen;
    private ulong? many;

    /// <summary>How far off what they have open may be, in metres. A little more than they reach, so that half a step back doesn't close it.</summary>
    public float Far { get; init; } = 3.5f;

    /// <summary>The thing or person they have open, by <see cref="Thing.Id"/>, or null when it is their own pack alone, or nothing.</summary>
    public string? Showing { get; private set; }

    /// <summary>Whether anything is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>What is in it, and what they carry themselves. The same lists are filled again whenever something has changed.</summary>
    public IReadOnlyList<SearchLine> Inside => inside;
    public IReadOnlyList<SearchLine> Own => own;

    /// <summary>Whether the chosen line is one of their own pack.</summary>
    public bool OnOwn => wantsOwn || inside.Count == 0 && own.Count > 0;

    /// <summary>Which line is chosen, on the side it is on.</summary>
    public int Chosen => Math.Clamp(chosen, 0, Math.Max(0, Side.Count - 1));
    private List<SearchLine> Side => OnOwn ? own : inside;
    private SearchLine? Line => IsOpen && Side.Count > 0 ? Side[Chosen] : null;

    /// <summary>How many of the chosen line they mean: all of it, until they say fewer.</summary>
    public ulong Many => many ?? Line?.Lot.Count ?? 0;

    /// <summary>What they can do with so many of the chosen line, what a press of the key does first.</summary>
    public IReadOnlyList<Use> Offered => offered;

    /// <summary>
    /// Whoever uses something is told of it, and this has to hear of what the player does (<see cref="IUseRules.Told"/>). What
    /// they have looked into is open from now on, and a chest from the moment its lid begins to rise.
    /// </summary>
    public void Told(in Used used)
    {
        // Whoever takes the last thing out of a bag has closed it.
        if (used.Who == who && used.Thing == Showing && used.Hands is not null && !uses.TryGet(used.Thing, out _)) Close();
        else if (IsOpen && used.Hands is not null) Read();
        if (used.Who != who || used.How != UsedHow.Done || used.What is not null || !uses.TryGet(used.Thing, out Usable thing) || !thing.Actor.TryGet(out HoldsThings? its) || its.Look is not Use look) return;
        if (used.Verb.Name == look.Verb.Name || used.Verb.Name == its.LookEmpty?.Verb.Name) Show(thing, its);
        else if (thing.Actor.TryGet(out Openable? lid) && lid.State is Opened.Opening or Opened.Open or Opened.ForGood && lid.Opens(used.Verb)) Show(thing, its);
    }

    private void Show(in Usable thing, HoldsThings its)
    {
        Close();
        its.Open();
        (Showing, made, IsOpen) = (thing.Id, thing.Actor.Entity, true);
        Read();
    }

    /// <summary>Opens their own pack, and leaves open what is open besides.</summary>
    public Refusal? ShowPack()
    {
        if (!uses.IsUp(who)) return new(RefusalKind.AgainstTheRules, "You can't while you are down.");
        if (Pack is null) return new(RefusalKind.AgainstTheRules, "You carry nothing to look into.");
        (IsOpen, wantsOwn) = (true, true);
        Read();
        return null;
    }

    public void Close()
    {
        (Showing, IsOpen, wantsOwn, chosen, many) = (null, false, false, 0, null);
        inside.Clear();
        own.Clear();
        offered.Clear();
    }

    /// <summary>
    /// Called at every update, also while the world stands still. It has what is there now, and closes when that can't be
    /// searched any more. Answers why.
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
        Read();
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
        if (Side.Count > 0) Choose(OnOwn, ((Chosen + by) % Side.Count + Side.Count) % Side.Count);
    }

    /// <summary>Goes over to the other side: from what is open to their own pack, or back.</summary>
    public void Turn()
    {
        if (Showing is not null) Choose(!OnOwn, 0);
    }

    /// <summary>Chooses one line, as a pointer does.</summary>
    public void Choose(bool ofOwn, int line)
    {
        (wantsOwn, chosen, many) = (ofOwn, line, null);
        Offer();
    }

    /// <summary>More of the chosen line, or fewer: at least one, and at most all.</summary>
    public void More(int by)
    {
        if (Line is not SearchLine line) return;
        long now = (long)Math.Min(Many, line.Lot.Count) + by;
        many = (ulong)Math.Clamp(now, 1, (long)line.Lot.Count);
        if (many == line.Lot.Count) many = null;
        Offer();
    }

    /// <summary>Does one of the uses of the chosen line. When that can't be done, everything stays as they had chosen it.</summary>
    public Refusal? Do(int use = 0)
    {
        if (Line is not SearchLine line || use < 0 || use >= offered.Count) return new(RefusalKind.NoSuchCommand, "There is no such line.");
        return Then(ask(new Asked(offered[use].Verb.Name, line.Name, Many)));
    }

    /// <summary>Takes everything out of what is open, or puts in everything they carry.</summary>
    public Refusal? DoAll(bool put = false) =>
        Showing is null ? new(RefusalKind.NoSuchCommand, "There is nothing open.") : Then(ask(new Asked((put ? contents.Put : contents.Take).Verb.Name, All)));

    private Refusal? Then(Refusal? refusal)
    {
        if (refusal is null) many = null;
        if (IsOpen) Read();
        return refusal;
    }

    /// <summary>The word for everything there is.</summary>
    internal const string All = "all";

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
        foreach (SearchLine line in inside) if (Same(line) && Offers(Showing, Some(line)) is Named found) return found;
        foreach (SearchLine line in own) if (Same(line) && (Offers(Showing, Some(line)) ?? Offers(Self, Some(line))) is Named found) return found;
        return name.Equals(All, StringComparison.OrdinalIgnoreCase) ? Offers(Showing, Portion.Everything) : null;

        bool Same(in SearchLine line) => line.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        Portion Some(in SearchLine line) => new(line.Lot, much is double number ? (ulong)number : line.Lot.Count);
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

    private static string Says(string about, List<SearchLine> lines) =>
        $"{about}: {(lines.Count == 0 ? "nothing" : string.Join(", ", lines.Select(line => line.Lot.Unique is null ? $"{line.Name} {line.Lot.Count}" : line.Name)))}.";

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
            uses.Of(who, usable, asked, new Portion(line.Lot));
            foreach (Use use in asked) lines.Add(new Offer($"{use.Verb.Name} {line.Name}", use.Words) { Refused = use.WhyNot });
        }
    }

    private string? Self => uses.IdOf(who);
    private HoldsThings? Pack => uses.Asks(who) is Actor self ? Contents.PackOf(self) : null;

    /// <summary>Has what is there now. With nothing open that is what they carry, and its names count only for as long as it takes to say them.</summary>
    private void Refresh()
    {
        if (!IsOpen) Close();
        Read();
    }

    private void Read()
    {
        Read(Showing is string thing && uses.TryGet(thing, out Usable usable) && usable.Actor.TryGet(out HoldsThings? its) ? its : null, inside);
        Read(Pack, own);
        // There may be fewer now than they meant.
        if (Line is SearchLine line && many > line.Lot.Count) many = null;
        Offer();
    }

    private void Read(HoldsThings? its, List<SearchLine> into)
    {
        if (its is null)
        {
            into.Clear();
            return;
        }
        IReadOnlyList<Lot> lots = its.Lots;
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
        if (Line is not SearchLine line) return;
        Add(Showing, new(line.Lot, Many));
        if (OnOwn) Add(Self, new(line.Lot, Many));

        void Add(string? about, in Portion some)
        {
            if (about is null || !uses.TryGet(about, out Usable usable)) return;
            uses.Of(who, usable, asked, some);
            offered.AddRange(asked);
        }
    }
}
