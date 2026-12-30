using System.Globalization;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>A container is being filled by the game: it is opened for the first time, or fills up again.</summary>
/// <param name="Edit">What it is filled by. All of it goes in or nothing does.</param>
/// <param name="Container">What is filled.</param>
/// <param name="Now">When that is, on the game's clock (<see cref="Roster.Now"/>).</param>
/// <param name="Before">When it was filled before, or null for the first time.</param>
public readonly record struct Filling(ContainerEdit Edit, Container Container, double Now, double? Before);

/// <summary>
/// The part of a thing or a person that holds things: a chest, a bag, a shelf, a body, a sled, or a pack. Others look inside,
/// take out of it and put into it. Whether that is so of a single hammer on a bench is only a matter of what it offers: that
/// is a thing with one item in it, which is taken as a whole and is then gone.
/// <para>What is in it is decided when somebody first opens it. A thing that nobody has touched costs nothing.</para>
/// </summary>
public sealed class HoldsThings : IOffersUses, IBringsUses, IKeeps, IShows, IStands
{
    private readonly Contents contents;
    private bool IsPack => Person is not null;
    private Container? container;
    // What was in it when it was put away, in the game's own words, and in which places, until somebody asks.
    private string? written, laid;
    // Whether anybody has opened it or anything has gone in or out. Until then it is saved as it was, though the words may have
    // had to know what is in it.
    private bool touched;
    private string? untouched;
    private Verb[]? verbs;

    /// <summary>For a thing. It gets a container of its own as soon as it needs one.</summary>
    public HoldsThings(Contents contents) => this.contents = contents ?? throw new ArgumentNullException(nameof(contents));

    /// <summary>For a person, whose pack the game makes along with them, saves and lets go of. Others get at it once they are dead.</summary>
    public HoldsThings(Contents contents, Container pack, ActorId whose) : this(contents)
    {
        Person = whose;
        container = Lays(pack ?? throw new ArgumentNullException(nameof(pack)));
        pack.Holder = Holder;
        contents.Containers.Histories?.Check(pack);
    }

    /// <summary>What a thing holds that isn't here, for as long as somebody has it open there.</summary>
    internal static HoldsThings Elsewhere(Contents contents, string thing, Container container) => new(contents) { container = container, Thing = thing, IsList = true };

    internal Holder Holder => new(Thing, Person);

    /// <summary>To look inside, which moves nothing. Left out, nobody looks into it: it is a single thing, or something that is only taken whole.</summary>
    public Use? Look { get; init; }

    /// <summary>The same once somebody has looked and nothing is left in it, such as "Search (empty)". Left out, the words stay as they are.</summary>
    public Use? LookEmpty { get; init; }

    /// <summary>To take it whole, with whatever fits of what is in it, without looking first. Left out, there is no such use.</summary>
    public Use? Whole { get; init; }

    /// <summary>
    /// The places it shows what it holds in, where things lie as they were put. Each thing or person has one of its own. Left out,
    /// it has as many as <see cref="Contents.InARow"/> and <see cref="Contents.AtLeast"/> say. Null where it is a list
    /// (<see cref="IsList"/>).
    /// </summary>
    public PackLayout? Layout
    {
        get => IsList ? null : field ??= new PackLayout(contents.InARow, TakesIn ? contents.AtLeast : 0);
        init;
    }

    /// <summary>
    /// Whether it is shown as a list, one line for each thing, in an order of its own and without places: for a shop with a hundred
    /// goods, say.
    /// </summary>
    public bool IsList { get; init; }

    /// <summary>The slots of its container in the order in which something new of a kind would be offered them.</summary>
    internal IEnumerable<InventoryStackId> FillOrder(ItemDefinitionId item)
    {
        Container its = Container;
        return its.FillOrder(contents.Containers.Store.View(its.Owner), new InventoryStack(Container.NumberedStacks().First(), item, 1));
    }

    internal Mark MarkOf(in Lot lot) => contents.Its(lot);

    /// <summary>Whether somebody wears it and it lies apart from the rest.</summary>
    internal bool IsApart(in Lot lot) => lot.Unique is EntityId one && Container.WearsApart && contents.Containers.IsWorn(lot.In, one);
    internal int PlaceOf(in Lot lot)
    {
        IReadOnlyList<Lot?> places = Places;
        for (int i = 0; i < places.Count; i++) if (places[i] is Lot there && there.Is(lot)) return i;
        return -1;
    }

    internal bool Shift(in Lot lot, int place) => contents.Shift(this, lot, place);

    /// <summary>What lies in each place of <see cref="Layout"/>, row by row, or null where nothing does. Without one there are no places.</summary>
    public IReadOnlyList<Lot?> Places => Layout?.Of(this, contents.Revision) ?? [];

    /// <summary>Whether something may be put into it.</summary>
    public bool TakesIn { get; init; } = true;

    /// <summary>Whether it goes when the last thing has left it, whichever way that went. A bag does, and a chest stays.</summary>
    public bool GoesWhenEmpty { get; init; }

    /// <summary>
    /// Whether what it holds is known as soon as it is here, and not only once somebody asks for it. A lamp that stands about has to
    /// be, for it burns on whether anybody looks into it or not (<see cref="Lights"/>).
    /// </summary>
    public bool KnownAtOnce { get; init; }

    /// <summary>Puts in what there is to begin with, when somebody opens it first. Left out, there is nothing.</summary>
    public Action<Filling>? Fills { get; init; }

    /// <summary>Whether it fills up again when somebody opens it now, given when it was filled last. Left out, it never does.</summary>
    public Func<double, bool>? FillsAgain { get; init; }

    /// <summary>
    /// Whether whoever asks can get at what is in it. Left out, they can unless a lid is shut over it (<see cref="Openable"/>),
    /// and get at somebody's pack only once that one is dead. A mule lets them do so while it is alive.
    /// </summary>
    public Func<Asking, bool>? OpenTo { get; init; }

    /// <summary>
    /// Why it isn't open to whoever asks, in a sentence, or null when it is: an account at a bank that only the bank opens, and nobody is
    /// there. Whoever has it open meanwhile gets the same answer. It is asked as often as <see cref="IOffersUses.Offer"/>.
    /// </summary>
    public Func<Asking, string?>? WhyShut { get; init; }

    /// <summary>The thing it belongs to, by <see cref="Thing.Id"/>, once that stands somewhere. Null for a person.</summary>
    public string? Thing { get; private set; }

    /// <summary>Whose pack it is, or null for a thing.</summary>
    public ActorId? Person { get; }

    /// <summary>When it was filled last, on the game's clock, or null while nobody has opened it.</summary>
    public double? Filled { get; private set; }

    /// <summary>Whether somebody has looked into it since it is here.</summary>
    internal bool Seen { get; private set; }

    // What is in the container, as of this state of the store. The store copies whatever it is asked for, and this is asked at every step.
    private readonly List<Lot> lots = [], lines = [], merged = [];
    private (ulong, ulong)? readAt, linedAt, mergedAt;

    /// <summary>What it holds now, one line for each stack and each single item. Asked for the first time, what that is gets decided. The same list is filled again when something has changed.</summary>
    public IReadOnlyList<Lot> Lots => Of(Container);

    /// <summary>
    /// The same as whoever carries it is shown it: what differs only in whose it is stands on one line. How many of those aren't
    /// theirs is asked of <see cref="Ownership.NotTheirs"/>, and of any that are used their own go first.
    /// </summary>
    public IReadOnlyList<Lot> Lines
    {
        get
        {
            List<Lot> all = Of(Container);
            if (linedAt != readAt)
            {
                contents.Line(this, all, lines);
                linedAt = readAt;
            }
            return lines;
        }
    }

    /// <summary>Identical stacks (same item, marks, owner, condition, and kept state) merged into one summed lot for radial Take menus.</summary>
    internal IReadOnlyList<Lot> Merged
    {
        get
        {
            List<Lot> all = Of(Container);
            if (mergedAt != readAt)
            {
                contents.MergeAlike(this, all, merged);
                mergedAt = readAt;
            }
            return merged;
        }
    }

    private List<Lot> Of(Container its)
    {
        if (readAt != contents.Revision)
        {
            contents.Fill(its, lots, this);
            readAt = contents.Revision;
        }
        return lots;
    }

    /// <summary>What it holds is in here. Asked for the first time, what that is gets decided.</summary>
    public Container Container
    {
        get
        {
            Container its = Wake();
            if (Filled is null && Fills is not null)
            {
                untouched = Read();
                Fill(its);
            }
            return its;
        }
    }

    bool IOffersUses.ForTheDead => true;
    IReadOnlyList<Verb> IUsePart.Verbs => verbs ??= [.. new[] { contents.Take.Verb, TakesIn ? contents.Put.Verb : null, IsPack ? contents.Drop?.Verb : null, Look?.Verb, LookEmpty?.Verb, Whole?.Verb }.OfType<Verb>().DistinctBy(verb => verb.Name)];

    /// <summary>The lot as it is now, if it is still there.</summary>
    internal bool TryFind(in Lot lot, out Lot now)
    {
        IReadOnlyList<Lot> its = container is null ? [] : lot.StrictMerge ? Merged : lot.Together is null ? Of(container) : Lines;
        for (int i = 0; i < its.Count; i++)
            if (its[i].Is(lot))
            {
                now = its[i];
                return true;
            }
        now = default;
        return false;
    }

    /// <summary>
    /// Whether nothing is in it, or null while that hasn't been decided. Ask this first in a part of your own that offers something
    /// by what is in here (<see cref="IOffersUses.Offer"/>): an offer is only looked at, and <see cref="Lots"/> would decide it.
    /// </summary>
    public bool? IsEmpty => container is not null ? IsPack || Filled is not null || Fills is null ? Of(container).Count == 0 : null : written is not null ? written.Length == 0 : Fills is null ? true : null;

    /// <summary>Its container as it is, without deciding anything.</summary>
    internal Container Wake()
    {
        if (container is not null) return container;
        container = Lays(contents.Make(this, written));
        (written, readAt) = (null, null);
        if (laid is not null) Layout?.Restore(Of(container), container.Slots, PackLayout.Heard(laid));
        laid = null;
        return container;
    }

    private Container Lays(Container its)
    {
        its.ShownBy = this;
        return its;
    }

    /// <summary>Where everything lies in it, as a save has it, or null when that is one after the other or it is a list.</summary>
    private string? SaysPlaces()
    {
        if (container is null) return laid;
        // Nothing has been put anywhere in what nobody has opened.
        return IsList || Filled is null && Fills is not null ? null : Layout!.Write(this);
    }

    internal bool Awake => container is not null;

    /// <summary>Whether it was only filled because somebody looked. No save has that, and it is filled anew after one.</summary>
    internal bool IsAsAtFirst => Filled is not null && !touched && !contents.Counts;

    /// <summary>Something has gone in or out.</summary>
    internal void Touch() => touched = true;

    /// <summary>Whether it has nothing left and goes for that.</summary>
    internal bool Goes => GoesWhenEmpty && (touched || Fills is null) && IsEmpty == true;

    /// <summary>Puts what it holds away until somebody asks for it again.</summary>
    internal void Sleep()
    {
        if (container is null || IsPack) return;
        (written, laid) = (contents.Write(container), SaysPlaces());
        contents.Retire(container);
        container = null;
    }

    private void Fill(Container its)
    {
        double? before = Filled;
        // Whatever goes wrong, it isn't tried anew at every look.
        Filled = contents.Now;
        contents.Fill(this, its, before);
    }

    /// <summary>Somebody opens it, and it may have filled up again since the last time.</summary>
    internal void Open()
    {
        Container its = Container;
        if (!IsPack && Fills is not null && Filled is double last && last != contents.Now && FillsAgain?.Invoke(last) == true) Fill(its);
        Seen = touched = true;
    }

    /// <summary>Why somebody doesn't get at what is in it now, or null when they do.</summary>
    internal string? Shut(in Asking asking) => WhyShut?.Invoke(asking)
        ?? (IsOpen(asking) ? null
            : asking.Of.Person is not null ? contents.IsAlive
            : asking.Of.Actor.TryGet(out Openable? lid) && lid.ClosedBy is ActorId by && contents.ShutBy?.Invoke(asking, by) is string said ? said
            : contents.IsShut);

    private bool IsOpen(in Asking asking) => OpenTo is not null ? OpenTo(asking)
        : asking.Of.Person is ActorId whose ? contents.IsDead(whose) : !(asking.Of.Actor.TryGet(out Openable? lid) && lid.Shut);

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        string? shut = Shut(asking);
        if (asking.What is Portion some)
        {
            HoldsThings? own = Contents.PackOf(asking.By);
            if (some.Of is not Lot lot)
            {
                if (IsEmpty != true) uses.Add(contents.Take with { Words = contents.TakeAll, WhyNot = shut ?? contents.WhyNot(asking, contents.Take.Verb, this, own, some) });
                if (TakesIn && own?.IsEmpty == false) uses.Add(contents.Put with { Words = contents.PutAll, WhyNot = shut ?? contents.WhyNot(asking, contents.Put.Verb, own, this, some) });
            }
            else if (container?.Owner == lot.In)
            {
                if (TryFind(lot, out Lot now)) uses.Add(contents.Take with { WhyNot = shut ?? Contents.TooMany(some, now) ?? contents.WhyNot(asking, contents.Take.Verb, this, own, some) });
            }
            else if (TakesIn && own is not null && own.container!.Owner == lot.In && own.TryFind(lot, out Lot now))
                uses.Add(contents.Put with { WhyNot = shut ?? Contents.TooMany(some, now) ?? contents.WhyNot(asking, contents.Put.Verb, own, this, some) });
            return;
        }
        // One can see that it is there, and is told why it stays shut.
        if (shut is not null)
        {
            if (WhyShut?.Invoke(asking) is string why && Look is Use at) uses.Add(at with { WhyNot = why });
            return;
        }
        if (Look is Use look) uses.Add(LookEmpty is Use nothing && (Seen || touched) && IsEmpty == true ? nothing : look);
        // What is taken whole is known before: the words say whether it can be carried.
        if (Whole is Use whole && IsEmpty != true) uses.Add(whole with { WhyNot = whole.WhyNot ?? contents.WhyNot(asking, whole.Verb, this, Contents.PackOf(asking.By), Portion.Everything) });
    }

    /// <summary>What somebody can do with their own pack before they know of anything else, if there is anything.</summary>
    internal Verb? OfTheirOwn => contents.Drop?.Verb;

    internal bool IsToPut(Verb verb) => verb.Name == contents.Put.Verb.Name;

    /// <summary>Whoever carries this can put things from it down.</summary>
    public void Bring(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        if (!IsPack || !asking.OfTheirOwn || asking.What is not { Of: Lot lot } some || lot.In != container!.Owner || !TryFind(lot, out Lot now) || contents.Drop is not Use drop || contents.KindOf(now) is null) return;
        uses.Add(drop with { WhyNot = Contents.TooMany(some, now) ?? contents.WhyKept(asking, this, now) });
    }

    public string? Do(in Asking asking, Verb verb)
    {
        ArgumentNullException.ThrowIfNull(verb);
        HoldsThings? own = Contents.PackOf(asking.By);
        if (asking.What is Portion some)
            return asking.OfTheirOwn ? contents.PutDown(asking, verb, this, some)
                : IsToPut(verb) ? contents.Move(asking, verb, own, this, some) : contents.Move(asking, verb, this, own, some);
        if (Whole is Use whole && verb.Name == whole.Verb.Name) return contents.Move(asking, verb, this, own, Portion.Everything);
        Open();
        return null;
    }

    public string Part => "holds";

    public string? Read()
    {
        if (IsPack) return null;
        if (IsAsAtFirst) return untouched;
        string? now = container is not null ? contents.Write(container) : written;
        // As long as nobody has opened it there is nothing to say, but for what somebody has put there.
        return Filled is null && string.IsNullOrEmpty(now) ? null : Say(Filled, now ?? "", SaysPlaces());
    }

    public void Restore(string kept)
    {
        (double? filled, string its, string? places) = Hear(kept);
        if (container is not null) contents.Retire(container);
        (Filled, written, laid, container, touched) = (filled, its, places, null, filled is not null);
        // Nothing lies where it did before.
        Layout?.Restore([], null, []);
        if (KnownAtOnce && Thing is not null) Wake();
        contents.LookAgain();
    }

    // When it was filled, in which places everything lies if that needs saying, and what it is: "12.5@3,0 ...".
    internal static string Say(double? filled, string written, string? places) =>
        $"{filled?.ToString("R", CultureInfo.InvariantCulture) ?? "-"}{(places is null ? "" : $"@{places}")} {written}";

    internal static (double? Filled, string Written, string? Places) Hear(string kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        int space = kept.IndexOf(' ');
        if (space < 1) throw new FormatException($"nothing holds \"{kept}\"");
        int at = kept.IndexOf('@', 0, space), when = at < 0 ? space : at;
        return (when == 1 && kept[0] == '-' ? null : double.Parse(kept.AsSpan(0, when), CultureInfo.InvariantCulture), kept[(space + 1)..], at < 0 ? null : kept[(at + 1)..space]);
    }

    public void Show(List<Fact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (Seen && IsEmpty == true) facts.Add(new Fact("inside", "nothing", "empty"));
    }

    void IStands.Stood(in Usable thing)
    {
        if (Thing is not null) return;
        Thing = thing.Id;
        contents.Here(this);
        if (KnownAtOnce) Wake();
    }

    void IStands.Gone()
    {
        // It is filled anew when it is here again, and whatever is followed in it is followed from then.
        if (IsAsAtFirst) contents.Histories?.NeverMind(Holder);
        contents.NotHere(this);
        if (container is not null) contents.Retire(container);
        container = null;
    }
}
