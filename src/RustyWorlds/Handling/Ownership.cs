using System.Globalization;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>What a game decides about whose things are.</summary>
public interface IOwnerRules
{
    /// <summary>
    /// Whose a thing is that doesn't say so itself: whoever's the house is that it began in, or the shop or the town around it.
    /// In the wilds, nobody's. Asked at every step while someone points at it, so it makes nothing new.
    /// </summary>
    /// <param name="thing">The thing, by <see cref="Playing.Thing.Id"/>.</param>
    /// <param name="began">Where its place had it when that began, wherever it is now.</param>
    Owner Around(string thing, in Spot began);

    /// <summary>
    /// Whose a thing is in a place that isn't loaded, for goods that go there or come from there meanwhile
    /// (<see cref="Contents.Do(Deal, out Refused?)"/>). Whoever it was sold or left to is known without asking. Left out, it is
    /// nobody's, and what is brought there has its owner said with it.
    /// </summary>
    Owner Away(string thing) => Owner.Nobody;

    /// <summary>
    /// What its owner says to somebody who would do this with it: open it, sit down on it, take it along. It is asked each time,
    /// because a bed may be theirs since they paid for it, and as often as <see cref="Around"/>. What nobody owns, what is their
    /// own and what is their household's isn't asked about.
    /// </summary>
    /// <param name="asking">Who would do it, with what, and how much of it.</param>
    /// <param name="verb">What they would do.</param>
    /// <param name="owner">Whose it is now (<see cref="Ownership.Now"/>).</param>
    Leave May(in Asking asking, Verb verb, in Owner owner);

    /// <summary>Whether somebody is of a household, a shop or a town, so that they may use what belongs to it. What they take of it, they have in trust.</summary>
    bool IsOf(ActorId who, string group);

    /// <summary>Whether nobody is left of a household or a shop. Of somebody the ledger knows it.</summary>
    bool IsGone(string group) => false;

    /// <summary>
    /// Who has a claim to somebody's things once they are dead or gone for good: their household, and after that their town.
    /// Nobody for a wolf or a bandit, whose things are free to all from then on. Null when nobody is known who could have
    /// them, and then they stay theirs. Asked also of somebody whom the ledger has forgotten.
    /// </summary>
    Owner? After(in Owner gone);

    /// <summary>How an owner is said of a thing: "Mara's", "the shop's". The same words each time, because it is asked at every step.</summary>
    string Says(in Owner owner);

    /// <summary>Puts that behind the words of a use: "Take (Mara's)". Asked once for each of them.</summary>
    string Say(string words, string whose) => $"{words} ({whose})";

    /// <summary>
    /// Formats a use's words with its owner and whether somebody would mind (for example naming forbidden taking
    /// "Steal the bread (the shop's)" via <see cref="Ownership.StealWords"/>). Defaults to <see cref="Say(string, string)"/>.
    /// </summary>
    string Say(Verb verb, string words, string whose, bool minded) => Say(words, whose);

    /// <summary>How many of a line of what somebody carries aren't theirs: "apple 8 (3 not yours)", or "ring (not yours)" when none is.</summary>
    /// <param name="many">So many.</param>
    /// <param name="of">Out of how many.</param>
    string SaysNotYours(ulong many, ulong of) => many < of ? $"{many} not yours" : "not yours";

    /// <summary>Whether nobody can tell one of these from another, so that whoever has it in their pack owns it, as with coins.</summary>
    bool AreAllAlike(ItemDefinitionId item) => false;
}

/// <summary>
/// Whose everything is. A thing that says nothing belongs to whoever has the place around it, and what lies in a chest or in
/// a pack to whoever the chest or the pack belongs to. Only what differs from that is marked (<see cref="Mark"/>) and saved.
/// <para>A thing stays its owner's when somebody takes it, and is known by it wherever it turns up. That ends with a gift, a
/// sale, a loan paid back or a word of the court, and never with time. When its owner is gone, somebody else has the claim.</para>
/// <para>It only says whose things are and what the owner would say. Whoever breaks that has done so, and it is told
/// (<see cref="Used"/>): what follows is the game's.</para>
/// </summary>
/// <param name="things">The things there are.</param>
/// <param name="ledger">Who is still alive.</param>
/// <param name="marks">What is marked in the game's containers.</param>
/// <param name="rules">What the game decides.</param>
public sealed class Ownership(Things things, Ledger ledger, ItemMarks marks, IOwnerRules rules)
{
    // More than anybody's heirs, and than one thing on another. Whoever goes round in a circle stops there.
    private const int Furthest = 16;

    // The words of uses with an owner behind them, made once.
    private readonly Dictionary<(string Verb, string Words, string Whose, bool Minded), string> said = [];

    /// <summary>
    /// Helper for <see cref="IOwnerRules.Say(Verb, string, string, bool)"/> that names forbidden taking as stealing
    /// (for example "Take the bread" -> "Steal the bread (the shop's)", "Take" -> "Steal (the shop's)").
    /// </summary>
    public static string StealWords(Verb verb, string words, string whose, bool minded)
    {
        if (minded && string.Equals(verb.Name, "take", StringComparison.Ordinal))
        {
            if (words.StartsWith("Take ", StringComparison.Ordinal)) words = $"Steal {words[5..]}";
            else if (string.Equals(words, "Take", StringComparison.Ordinal)) words = "Steal";
        }
        return string.IsNullOrEmpty(whose) ? words : $"{words} ({whose})";
    }

    internal ItemMarks Marks => marks;
    internal IOwnerRules Rules => rules;

    /// <summary>Whose a thing is that is here. What somebody has put down there is nobody's: what is in it is theirs.</summary>
    public Owner Of(string thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        string about = thing;
        for (int i = 0; i < Furthest; i++)
        {
            if (!things.TryGet(about, out Actor? actor))
            {
                if (i > 0 || things.KindOf(about) is not null || things.IsGone(about)) break;
                return things.KeptOf(about, Belongs.Kept) is string kept ? ReadOwner(kept) : rules.Away(about);
            }
            thing = about;
            if (!actor.TryGet(out Belongs? its)) break;
            if (its.To is Owner said) return said;
            about = its.Like!;
        }
        return things.KindOf(thing) is null && things.Began(thing) is Spot began ? rules.Around(thing, began) : Owner.Nobody;
    }

    /// <summary>Whose it is what a chest or a pack holds, if nothing else is said of it.</summary>
    internal Owner Of(HoldsThings its) => its.Person is ActorId who ? Owner.Of(who) : its.Thing is string thing ? Of(thing) : Owner.Nobody;

    /// <summary>Whose something in a chest or a pack is. Of several stacks on one line it is the first one's.</summary>
    public Owner Of(in Lot lot)
    {
        Mark mark = MarkOf(lot);
        return !mark.Of.IsNobody ? mark.Of : lot.Its is HoldsThings its ? Of(its) : Owner.Nobody;
    }

    /// <summary>What is known of it that differs from where it is, or <see cref="Mark.None"/>.</summary>
    public Mark MarkOf(in Lot lot) => lot.Unique is EntityId item ? marks.Of(item) : lot.Stack is InventoryStackId stack ? marks.Of(new StackPlace(lot.In, stack)) : Mark.None;

    /// <summary>
    /// Who has the claim now to what belongs to this one: they themselves, or whoever comes after them (<see cref="IOwnerRules.After"/>).
    /// When nobody is left it stays with the last there was.
    /// </summary>
    public Owner Now(Owner owner)
    {
        for (int i = 0; i < Furthest && !owner.IsNobody && IsGone(owner); i++)
        {
            if (rules.After(owner) is not Owner next || next == owner) break;
            owner = next;
        }
        return owner;
    }

    private bool IsGone(in Owner owner) => owner.Person is ActorId who ? ledger.FateIfKnown(who) is null or Fate.Dead or Fate.Removed : rules.IsGone(owner.Group!);

    /// <summary>Whether something is somebody's own, or belongs to their household, shop or town.</summary>
    public bool IsTheirs(ActorId who, in Owner owner) => owner.Person is ActorId one ? one == who : owner.Group is string group && rules.IsOf(who, group);

    /// <summary>
    /// Everything here that is somebody's own or their household's, by <see cref="Playing.Thing.Id"/>: which bed is mine, and
    /// where are my tools? It goes through all there is here, so it is for now and then.
    /// </summary>
    public IReadOnlyList<string> TheirsOf(ActorId who) => [.. things.Here.Where(thing => IsTheirs(who, Now(Of(thing)))).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Fills a list with whatever is somebody's or their household's among what someone else has, or what lies in a chest that
    /// isn't theirs. So Mara knows her ring when she sees it.
    /// </summary>
    public void Claimed(ActorId by, HoldsThings among, List<Lot> into)
    {
        ArgumentNullException.ThrowIfNull(among);
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (among.Person == by || IsTheirs(by, Of(among))) return;
        IReadOnlyList<Lot> lots = among.Lots;
        for (int i = 0; i < lots.Count; i++) if (IsTheirs(by, Now(Of(lots[i])))) into.Add(lots[i]);
    }

    /// <summary>How many of a line aren't the own of whoever carries them, nor their household's.</summary>
    public ulong NotTheirs(ActorId who, in Lot lot)
    {
        ulong others = 0;
        for (int i = 0; i < lot.Stacks; i++) if (Rank(who, lot.At(i), null) == Others) others += lot.At(i).Count;
        return others;
    }

    /// <summary>How an owner is said of a thing, or null of what is somebody's own or nobody's.</summary>
    public string? Says(ActorId to, in Lot lot) => Now(Of(lot)) is { IsNobody: false } owner && !IsTheirs(to, owner) ? rules.Says(owner) : null;

    /// <summary>A line of what they see or carry with whose it is behind it: "apple 3 (the smith's)", or "apple 8 (3 not yours)" of their own pack.</summary>
    public string Says(ActorId to, string line, in Lot lot)
    {
        if (lot.Its?.Person != to) return Says(to, lot) is string whose ? rules.Say(line, whose) : line;
        return NotTheirs(to, lot) is > 0 and ulong many ? rules.Say(line, rules.SaysNotYours(many, lot.Count)) : line;
    }

    /// <summary>
    /// A container's stacks with somebody's own first, for the pack of a game (<see cref="Container.EmptyOrder"/>): what they use
    /// or pay with is theirs as long as there is any.
    /// </summary>
    public IEnumerable<InventoryStack> OwnFirst(ActorId who, Container pack, IReadOnlyList<InventoryStack> stacks) =>
        stacks.OrderBy(stack => marks.Of(new StackPlace(pack.Owner, stack.Id)).Of is { IsNobody: false } owner && !IsTheirs(who, Now(owner)));

    /// <summary>Which of several stacks on one line go first: those that belong where they are put, then somebody's own, and last what is anybody else's.</summary>
    internal const int Others = 2;

    internal int Rank(ActorId who, in Lot lot, HoldsThings? to)
    {
        Owner owner = Now(Of(lot));
        return !owner.IsNobody && to is not null && to.Person != who && owner == Now(Of(to)) ? 0 : owner.IsNobody || IsTheirs(who, owner) ? 1 : Others;
    }

    /// <summary>With what leave somebody does this with something of an owner's.</summary>
    internal Leave May(in Asking asking, Verb verb, Owner owner)
    {
        owner = Now(owner);
        return owner.IsNobody || owner.Person == asking.Who ? Leave.Free : IsTheirs(asking.Who, owner) ? Leave.InTrust : rules.May(asking, verb, owner);
    }

    /// <summary>With what leave somebody does this with a thing. Of a bag they are asked for by whoever's the things in it are, and one who minds is enough.</summary>
    internal Leave May(in Asking asking, Verb verb)
    {
        if (InIt(asking, verb) is not HoldsThings its) return May(asking, verb, Of(asking.Of.Id));
        Leave all = Leave.Free;
        IReadOnlyList<Lot> lots = its.Lots;
        for (int i = 0; i < lots.Count; i++)
        {
            Leave leave = May(asking, verb, lots[i], out _, out bool minded);
            if (minded) return Leave.No;
            if (all == Leave.Free) all = leave;
        }
        return all;
    }

    /// <summary>
    /// What a thing holds, if what is done with the thing is done with that: a bag, or a single thing that is taken whole. What
    /// is in it isn't decided for that, and then this is null.
    /// </summary>
    private static HoldsThings? InIt(in Asking asking, Verb verb) =>
        asking.Of.Actor.TryGet(out HoldsThings? its) && its.IsEmpty is not null && (its.GoesWhenEmpty || verb.Name == its.Whole?.Verb.Name) ? its : null;

    /// <summary>
    /// With what leave somebody takes something from where it is. Whoever has it there may mind as well, though it isn't theirs:
    /// a shop that has bought it in good faith. Whoever comes back for what they had, lent or stolen, to where nobody else has
    /// it, has it as they had it, and takes it from nobody again. Anybody else who finds it there has no part in that leave:
    /// its owner is asked about them.
    /// </summary>
    /// <param name="asking">Who takes it.</param>
    /// <param name="verb">How.</param>
    /// <param name="lot">What it is.</param>
    /// <param name="say">Who has the say about it: its owner, or whoever has it there.</param>
    /// <param name="minded">Whether they mind.</param>
    private Leave May(in Asking asking, Verb verb, in Lot lot, out Owner say, out bool minded)
    {
        say = Now(Of(lot));
        Leave leave = May(asking, verb, say);
        minded = leave == Leave.No;
        if (!say.IsNobody && IsTheirs(asking.Who, say)) return leave;
        Owner holder = lot.Its is HoldsThings its ? Now(Of(its)) : Owner.Nobody;
        if (holder.IsNobody || IsTheirs(asking.Who, holder))
        {
            if (!minded || HadBy(lot) != asking.Who || MarkOf(lot).With is not Leave had) return leave;
            minded = false;
            return had;
        }
        if (minded || holder == say) return leave;
        Leave theirs = May(asking, verb, holder);
        if (theirs != Leave.No && !say.IsNobody) return leave;
        (say, minded) = (holder, theirs == Leave.No);
        return theirs;
    }

    /// <summary>Who had it with the leave it is marked with: whoever put it there, or else whoever's pack it is in.</summary>
    private ActorId? HadBy(in Lot lot) => MarkOf(lot) is { With: not null } mark ? mark.By ?? lot.Its?.Person : null;

    /// <summary>
    /// Says of each use whose it is about, and whether they mind. What is their own, or free to them, is left as it is.
    /// </summary>
    internal void Arrange(in Asking asking, List<Use> uses)
    {
        for (int i = 0; i < uses.Count; i++)
        {
            Use use = uses[i];
            (Owner owner, bool minded) = About(asking, use);
            if (!owner.IsNobody)
            {
                bool isMinded = use.Minded || minded;
                uses[i] = use with { Words = Say(use.Verb, use.Words, owner, isMinded), Minded = isMinded, Whose = owner };
            }
        }
    }

    private string Say(Verb verb, string words, in Owner owner, bool minded) => Say(verb, words, rules.Says(owner), minded);

    private string Say(Verb verb, string words, string whose, bool minded)
    {
        (string, string, string, bool) key = (verb.Name, words, whose, minded);
        if (!said.TryGetValue(key, out string? all)) said.Add(key, all = rules.Say(verb, words, whose, minded));
        return all;
    }

    /// <summary>Whom a use concerns who isn't whoever asks, and whether they mind it. Nobody when there is nothing to say.</summary>
    private (Owner Of, bool Minded) About(in Asking asking, in Use use)
    {
        asking.Of.Actor.TryGet(out HoldsThings? its);
        if (asking.What is Portion some)
        {
            bool puts = its is not null && its.IsToPut(use.Verb);
            if (some.Of is not Lot lot) return its is null || asking.OfTheirOwn || puts ? default : AboutAll(asking, use.Verb, its);
            if (lot.Its?.Person != asking.Who) return About(asking, use.Verb, lot);
            // What they carry they have already. They are only told when it isn't all their own that goes.
            ulong left = some.Many;
            for (int rank = 0; rank <= Others; rank++)
                for (int i = 0; i < lot.Stacks && left > 0; i++)
                {
                    Lot one = lot.At(i);
                    if (Rank(asking.Who, one, puts ? its : null) != rank) continue;
                    if (Rank(asking.Who, one, null) == Others) return (Now(Of(one)), false);
                    left -= Math.Min(left, one.Count);
                }
            return default;
        }
        if (asking.Of.Person is ActorId person)
        {
            if (person == asking.Who || ledger.FateIfKnown(person) != Fate.Alive) return default;
            Owner personOwner = Now(Owner.Of(person));
            if (personOwner.IsNobody || IsTheirs(asking.Who, personOwner)) return default;
            Leave personMay = May(asking, use.Verb, personOwner);
            return personMay == Leave.Free ? default : (personOwner, personMay == Leave.No);
        }
        if (InIt(asking, use.Verb) is HoldsThings all) return AboutAll(asking, use.Verb, all);
        Owner whose = Now(Of(asking.Of.Id));
        if (whose.IsNobody || IsTheirs(asking.Who, whose)) return default;
        Leave may = May(asking, use.Verb, whose);
        return may == Leave.Free ? default : (whose, may == Leave.No);
    }

    /// <summary>The same of everything in it: the first who minds, or else the first who is told of.</summary>
    private (Owner Of, bool Minded) AboutAll(in Asking asking, Verb verb, HoldsThings its)
    {
        Owner first = default;
        IReadOnlyList<Lot> lots = its.Lots;
        for (int i = 0; i < lots.Count; i++)
        {
            (Owner owner, bool minded) = About(asking, verb, lots[i]);
            if (minded) return (owner, true);
            if (first.IsNobody) first = owner;
        }
        return (first, false);
    }

    /// <summary>The same of something that isn't in their own pack.</summary>
    private (Owner Of, bool Minded) About(in Asking asking, Verb verb, in Lot lot)
    {
        Leave leave = May(asking, verb, lot, out Owner say, out bool minded);
        return leave == Leave.Free || IsTheirs(asking.Who, say) ? default : (say, minded);
    }

    /// <summary>
    /// How something is marked where it arrives when somebody takes it, puts it in or puts it down, and with what leave whoever
    /// has it then has it. It stays whose it is. Only what they take changes how they have it, and what they put somewhere says
    /// that it was they who had it so.
    /// </summary>
    internal (Mark Mark, Leave? With) Arrives(in Asking asking, Verb verb, in Lot lot, HoldsThings to)
    {
        Owner owner = Of(lot);
        if (to.Person != asking.Who) return NeedsNone(owner, lot, to) ? (Mark.None, null) : (new Mark(owner, MarkOf(lot).With, HadBy(lot)), MarkOf(lot).With);
        Leave leave = May(asking, verb, lot, out Owner say, out _);
        if (leave == Leave.Free) return (Mark.None, null);
        // What was nobody's any more is whoever's who had it there.
        if (Now(owner).IsNobody) owner = say;
        return (NeedsNone(owner, lot, to) ? Mark.None : new Mark(owner, leave), leave);
    }

    /// <summary>
    /// How something is marked with whoever is given it, for a game that moves it in an edit of its own
    /// (<see cref="ContainerEdit.MoveStack"/>), such as with what is paid for it. A gift or a sale makes it theirs, if it was the
    /// giver's to give. What wasn't stays its owner's, and they have found it. Whoever tells afterwards whose it was
    /// (<see cref="Handed.Of"/>) asks that before the edit is published.
    /// </summary>
    /// <param name="lot">What is given.</param>
    /// <param name="from">What it is in. A shop's shelf gives what is the shop's, whoever stands at the counter.</param>
    /// <param name="to">Where it goes.</param>
    /// <param name="with">With what leave they have it: lent, or in trust. With <see cref="Leave.Free"/> it is theirs from then on.</param>
    public Mark Given(in Lot lot, HoldsThings from, HoldsThings to, Leave with = Leave.Free)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        Owner owner = Of(lot), giver = Of(from);
        if (NeedsNone(owner, lot, to)) return Mark.None;
        if (with != Leave.Free) return new Mark(owner, with);
        // Nobody can give away what isn't theirs to give.
        return owner == giver || giver.Person is ActorId who && IsTheirs(who, Now(owner)) ? Mark.None : new Mark(owner, Leave.Found);
    }

    /// <summary>How something is marked where it is only brought, for whoever has it there. It stays whose it is, and how they had it.</summary>
    internal Mark Brought(in Lot lot, HoldsThings to)
    {
        Owner owner = Of(lot);
        return NeedsNone(owner, lot, to) ? Mark.None : new Mark(owner, MarkOf(lot).With, to.Person is null ? HadBy(lot) : null);
    }

    /// <summary>Whether it is with its owner there, or with whoever has the claim now, or is nobody's. A coin in a pack is always its owner's.</summary>
    private bool NeedsNone(Owner owner, in Lot lot, HoldsThings to) => Now(owner) is not { IsNobody: false } now || now == Now(Of(to)) || to.Person is not null && rules.AreAllAlike(lot.Item);

    // What a save has of it: "shop No", "@Seeded/0/street/neighbour Lent", or in a bag "shop No @Seeded/0/street/player".

    /// <summary>A mark as text for a save, without a comma, a semicolon or a line's end in it. Nothing for no mark.</summary>
    public string Write(in Mark mark) => mark.Of.IsNobody ? "" : mark.With is not Leave with ? Write(mark.Of) : mark.By is ActorId by ? $"{Write(mark.Of)} {with} {Write(Owner.Of(by))}" : $"{Write(mark.Of)} {with}";

    public Mark ReadMark(string written)
    {
        ArgumentNullException.ThrowIfNull(written);
        if (written.Length == 0) return Mark.None;
        string[] parts = written.Split(' ');
        return new Mark(ReadOwner(parts[0]), parts.Length > 1 ? Enum.Parse<Leave>(parts[1]) : null, parts.Length > 2 ? ReadOwner(parts[2]).Person : null);
    }

    /// <summary>
    /// An owner as text for a save. Somebody is written as where they come from, so that they are known again after a load even if
    /// nothing else was kept of them. Nobody is "".
    /// </summary>
    public string Write(in Owner owner)
    {
        if (owner.Person is not ActorId who) return owner.Group is string group ? Uri.EscapeDataString(group) : "";
        // Whoever was made on the spot has a number of their own, and may be forgotten already.
        if (!ledger.Knows(who) || ledger.OriginOf(who) is not { Kind: not OriginKind.Made } origin) return $"@{who.Value.ToString(CultureInfo.InvariantCulture)}";
        return $"@{origin.Kind}/{origin.Seed.ToString(CultureInfo.InvariantCulture)}/{Uri.EscapeDataString(origin.Place ?? "")}/{Uri.EscapeDataString(origin.Name)}";
    }

    public Owner ReadOwner(string written)
    {
        ArgumentNullException.ThrowIfNull(written);
        if (written.Length == 0) return Owner.Nobody;
        if (written[0] != '@') return Owner.Of(Uri.UnescapeDataString(written));
        string[] parts = written[1..].Split('/');
        return parts.Length switch
        {
            1 => Owner.Of(new ActorId(ulong.Parse(parts[0], CultureInfo.InvariantCulture))),
            4 => Owner.Of(ledger.Know(new ActorOrigin(Enum.Parse<OriginKind>(parts[0]), Uri.UnescapeDataString(parts[3]), parts[2].Length == 0 ? null : Uri.UnescapeDataString(parts[2]), ulong.Parse(parts[1], CultureInfo.InvariantCulture)))),
            _ => throw new FormatException($"nobody is \"{written}\""),
        };
    }
}

/// <summary>
/// The part of a thing that says whose it is, where that isn't whoever has the place around it: a barrel in the street that
/// is the shop's, a guest's chest at an inn. It may change hands, and that is saved.
/// </summary>
public sealed class Belongs : IKeeps
{
    private readonly Ownership ownership;
    private bool changed;

    /// <summary>It is this one's.</summary>
    public Belongs(Ownership ownership, Owner to) => (this.ownership, To) = (ownership ?? throw new ArgumentNullException(nameof(ownership)), to);

    /// <summary>It is whoever's another thing is, as a cup is whoever's the table is. When that has gone, it goes by the place around it.</summary>
    public Belongs(Ownership ownership, string like) => (this.ownership, Like) = (ownership ?? throw new ArgumentNullException(nameof(ownership)), like ?? throw new ArgumentNullException(nameof(like)));

    /// <summary>Whose it is, or null while it goes by another thing.</summary>
    public Owner? To { get; private set; }

    /// <summary>The thing it goes by, or null.</summary>
    public string? Like { get; }

    /// <summary>It belongs to someone else from now on: it was sold, given away or left to them.</summary>
    public void Becomes(Owner owner) => (To, changed) = (owner, true);

    internal const string Kept = "belongs";
    string IKeeps.Part => Kept;
    string? IKeeps.Read() => changed ? ownership.Write(To!.Value) : null;
    void IKeeps.Restore(string kept) => Becomes(ownership.ReadOwner(kept));
}
