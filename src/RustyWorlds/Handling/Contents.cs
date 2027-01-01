using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Lasting;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>What a game decides about what things and people hold.</summary>
public interface IContentRules
{
    /// <summary>
    /// The container of a thing, for a game that wants more of it than <see cref="Container"/> does by itself, such as a limit.
    /// It isn't registered anywhere yet.
    /// </summary>
    /// <param name="owner">Whose it is to be in the store.</param>
    /// <param name="thing">The thing, by <see cref="Playing.Thing.Id"/>.</param>
    Container Make(EntityId owner, string thing) => new(owner);

    /// <summary>What a container holds, in words of the game's own, with all it knows of each. Nothing is "".</summary>
    string Write(Container container);

    /// <summary>Puts back what was written. The container isn't registered yet (<see cref="ItemContainers.Restore"/>).</summary>
    void Read(Container container, string written);

    /// <summary>These single items aren't in the store any more, because what held them has gone with its place. The game destroys their entities.</summary>
    void Gone(IReadOnlyList<EntityId> items) { }

    /// <summary>What a lot is called, in one word, for whoever types: "apple".</summary>
    string Call(in Lot lot) => lot.Item.Value;

    /// <summary>What else there is to know of a lot, for whoever types and has only words: ", in your hand, lit". Left out, there is nothing.</summary>
    string More(in Lot lot) => "";

    /// <summary>Which of two comes first when a pack is sorted. Left out, it goes by what they are called.</summary>
    int Compare(in Lot one, in Lot other) => string.CompareOrdinal(Call(one), Call(other));

    /// <summary>What becomes of a lot that somebody puts down, as a kind of thing (<see cref="Things.Put"/>), or null for what can't be put down.</summary>
    string? KindOf(in Lot lot) => null;

    /// <summary>
    /// Why something doesn't go where it should, in a sentence. The words for what is offered and the answer when it is asked
    /// for are the same.
    /// </summary>
    /// <param name="asking">Who asks, about what.</param>
    /// <param name="stop">What keeps it.</param>
    /// <param name="intoPack">Whether it should go into their own pack.</param>
    string Why(in Asking asking, ContainerStop stop, bool intoPack) => stop switch
    {
        ContainerStop.Limit => intoPack ? "You can't carry any more." : "It doesn't hold any more.",
        ContainerStop.Slots => intoPack ? "You have no room for it." : "There is no room for it.",
        ContainerStop.NotTaken => intoPack ? "You can't carry that." : "That doesn't go in there.",
        ContainerStop.Kept => "It has to stay where it is.",
        ContainerStop.NotThere => "Nobody is there to deal with.",
        ContainerStop.Equipped => "It is in use.",
        _ => "There is nothing left of it.",
    };

    /// <summary>Something went wrong and is left out.</summary>
    void Warn(string what);
}

/// <summary>Where something is: in a thing, or with somebody. Neither needs to be here.</summary>
public readonly record struct Holder(string? Thing, ActorId? Person);

/// <summary>
/// What everything holds: chests, bags and bodies, and everybody's pack. It moves things from one to another for whoever takes,
/// puts in or puts down, and finds and changes what is in a place that isn't loaded.
/// <para>What a thing holds is in the game's store only while the thing is here and somebody has asked for it. Otherwise it is
/// a line of words in <see cref="Things"/>, and there is no other place that knows of it.</para>
/// </summary>
public sealed class Contents
{
    private readonly Things things;
    private readonly Ledger ledger;
    private readonly Roster roster;
    private readonly ItemContainers containers;
    private readonly IContentRules rules;

    /// <param name="things">What there is that may hold something.</param>
    /// <param name="ledger">Everybody there is.</param>
    /// <param name="roster">Who is here, and the clock.</param>
    /// <param name="containers">The game's containers. Everybody's pack is among them.</param>
    /// <param name="rules">What the game decides.</param>
    public Contents(Things things, Ledger ledger, Roster roster, ItemContainers containers, IContentRules rules)
    {
        (this.things, this.ledger, this.roster, this.containers, this.rules) = (things, ledger, roster, containers, rules);
        // Whatever holds something and goes for good says so to them.
        containers.Histories?.Belongs(this);
        things.Belongs(containers.Histories);
        roster.Histories = containers.Histories;
    }

    private static readonly Part timedAs = new("containers");

    private readonly List<HoldsThings> here = [];
    private Dealing Dealing => field ??= new(this, things, ledger, roster, containers);
    private readonly Trial[] trials = new Trial[8];
    private int nextTrial;
    private ulong emptiedAt = ulong.MaxValue;
    private bool look = true;

    /// <summary>To take something out, and to put something in.</summary>
    public Use Take { get; init; } = new(new Verb("take", "Takes something along, or as many of it as you say.") { Portions = true }, "Take");
    public Use Put { get; init; } = new(new Verb("put", "Puts something from your pack into what you have open.") { Portions = true }, "Put in");

    /// <summary>To put something down. Null in a game where nobody ever does, and then the player is offered no such word.</summary>
    public Use? Drop { get; init; } = new(new Verb("drop", "Puts something from your pack down.") { Portions = true }, "Put down");

    /// <summary>The words for everything at once, and what is said of something with its lid shut.</summary>
    public string TakeAll { get; init; } = "Take everything";
    public string PutAll { get; init; } = "Put everything in";
    public string IsShut { get; init; } = "It is shut.";

    /// <summary>Optional wording when somebody shut a lid (<see cref="Openable.ClosedBy"/>), such as "The keeper has shut it." Null falls back to <see cref="IsShut"/>.</summary>
    public Func<Asking, ActorId, string?>? ShutBy { get; init; }

    /// <summary>
    /// How many places stand in a row, and how many there are at least, in whatever a game says nothing of
    /// (<see cref="HoldsThings.Layout"/>). What only gives things away has no more rows than it needs.
    /// </summary>
    public int InARow { get; init; } = 4;
    public int AtLeast { get; init; } = 12;

    /// <summary>What is said of a place that something else lies in, of one in which nothing can lie, and of a pack with no free place left.</summary>
    public string IsTaken { get; init; } = "Something else lies there.";
    public string IsNoPlace { get; init; } = "It has no place there.";
    public string IsFull { get; init; } = "There is no free place left.";

    /// <summary>What is said when something should lie elsewhere in the pack that somebody wears.</summary>
    public string IsWorn { get; init; } = "You are wearing it.";

    /// <summary>What is said of a place that would take some of what is only handed over all together, as a sale is.</summary>
    public string IsTooSmall { get; init; } = "Not all of it fits there.";

    /// <summary>What is said of the pack of somebody who can still hold on to it.</summary>
    public string IsAlive { get; init; } = "They wouldn't let you.";

    /// <summary>How near another thing of the same kind lies that takes in what is put down, in metres, so that not every apple lies by itself. Nothing, each does.</summary>
    public float JoinsWithin { get; init; }

    /// <summary>Whose things are, in a game where they belong to anyone. It has the marks of the same containers.</summary>
    public Ownership? Ownership
    {
        get;
        init => field = value is null || value.Marks == containers.Marks ? value : throw new ArgumentException("The containers keep other marks than this ownership knows of.", nameof(value));
    }

    internal double Now => roster.Now;
    internal Things Things => things;
    internal IContentRules Rules => rules;
    internal ItemContainers Containers => containers;
    internal Stashes? Stashes { get; set; }

    internal void NotifyGone(IReadOnlyList<EntityId> items)
    {
        if (items.Count > 0) rules.Gone(items);
    }

    /// <summary>What has become of whatever is followed, or null in a game that follows nothing.</summary>
    public Histories? Histories => containers.Histories;

    /// <summary>
    /// Changes with everything that any container holds, with whose that is, with what else is known of it
    /// (<see cref="IFollowsItems.Revision"/>), and with the day where something can go off by then (<see cref="IItemDetails.Turns"/>). Whatever is worked out from that, such as a price, holds until then.
    /// </summary>
    public (ulong Store, ulong Marks) Revision => (containers.Store.Revision, unchecked((containers.Marks?.Revision ?? 0) + (ulong)containers.Turns + containers.Known));

    /// <summary>Everything a container holds, as a list to show: stacks first, and then what is like no other.</summary>
    internal void Fill(Container container, List<Lot> into, HoldsThings its)
    {
        into.Clear();
        InventoryView view = containers.Store.View(container.Owner);
        foreach (InventoryStack stack in view.Stacks) into.Add(Lot.Of(container.Owner, stack, its));
        foreach (UniqueInventoryItem item in view.UniqueItems) into.Add(Lot.Of(container.Owner, item, its));
    }

    /// <summary>The same with what is alike on one line, whoever's it is, for what somebody carries.</summary>
    internal void Line(HoldsThings its, List<Lot> lots, List<Lot> into)
    {
        into.Clear();
        if (its.Person is not ActorId who)
        {
            into.AddRange(lots);
            return;
        }
        List<List<Lot>> grouped = [];
        foreach (Lot lot in lots)
        {
            if (lot.Stack is not null && grouped.Find(line => line[0].Stack is not null && line[0].Item == lot.Item && containers.IsOneLine(new(lot.In, line[0].Stack!), new(lot.In, lot.Stack))) is List<Lot> line) line.Add(lot);
            else grouped.Add([lot]);
        }
        foreach (List<Lot> line in grouped)
        {
            if (line.Count == 1) into.Add(line[0]);
            else
            {
                Lot[] all = [.. InOrder(its.Container, line, lot => Rank(who, lot, null))];
                into.Add(all[0] with { Count = all.Aggregate(0ul, (sum, lot) => sum + lot.Count), Together = all });
            }
        }
    }

    /// <summary>
    /// Merges stacks in a container into one summed lot only when item kind, marks, resolved owner, condition/details
    /// (<see cref="ItemContainers.AreAlike"/>), and kept state all match, so radial Take never mixes free and minded
    /// or differently conditioned stacks.
    /// </summary>
    internal void MergeAlike(HoldsThings its, IReadOnlyList<Lot> lots, List<Lot> into)
    {
        into.Clear();
        List<List<Lot>> grouped = [];
        foreach (Lot lot in lots)
        {
            if (lot.Stack is not null && grouped.Find(line => SameStack(its, line[0], lot)) is List<Lot> line) line.Add(lot);
            else grouped.Add([lot]);
        }
        foreach (List<Lot> line in grouped)
        {
            if (line.Count == 1) into.Add(line[0]);
            else
            {
                Lot[] all = [.. InOrder(its.Container, line, static _ => 0)];
                into.Add(all[0] with { Count = all.Aggregate(0ul, (sum, lot) => sum + lot.Count), Together = all, StrictMerge = true });
            }
        }
    }

    private bool SameStack(HoldsThings its, in Lot one, in Lot other) =>
        one.Stack is not null
        && other.Stack is not null
        && one.Item == other.Item
        && Its(one) == Its(other)
        && (Ownership is null || Ownership.Now(Ownership.Of(one)) == Ownership.Now(Ownership.Of(other)))
        && containers.AreAlike(new(one.In, one.Stack), new(other.In, other.Stack))
        && LetsGo(its.Container, one) == LetsGo(its.Container, other);

    /// <summary>
    /// From now on it is written down what becomes of this (<see cref="Histories"/>), under a name that is given once and never again. Of a
    /// stack it is one piece, which lies by itself from then on. False, and nothing is any different, when it isn't there any more, that name was given before, or there
    /// is no place to lay one piece apart.
    /// </summary>
    /// <param name="name">What it goes by, such as "the smith's ring".</param>
    /// <param name="lot">Which.</param>
    /// <param name="first">What the first line says, such as who gave it to whom. Left out, that it is followed.</param>
    public bool Follow(string name, in Lot lot, Cause? first = null)
    {
        if (lot.Its is not HoldsThings its || !its.TryFind(lot, out Lot now)) return false;
        using ContainerEdit edit = containers.Edit();
        Lot one = now.At(0);
        if (!(one.Unique is EntityId item ? edit.Follow(its.Container, item, name, first) : edit.Follow(its.Container, one.Stack!, name, first)) || !edit.Publish()) return false;
        its.Touch();
        return true;
    }

    /// <summary>Where something is that holds things, or somebody, wherever that is. Null when nobody knows, or it is gone.</summary>
    public Spot? WhereIs(in Holder holder) => holder.Person is ActorId who ? ledger.Knows(who) ? roster.Where(who) : null : holder.Thing is string thing ? things.WhereIs(thing) : null;

    /// <summary>Whether something is gone, or holds nothing though it should. If it is awake, what it holds is in here.</summary>
    internal bool IsLost(in Holder holder, out Container? awake)
    {
        awake = null;
        if (holder.Person is ActorId who)
        {
            if (!ledger.Knows(who)) return true;
            if (roster.TryGet(who, out Actor? actor)) awake = PackOf(actor)?.Container;
            else return ledger.IsOver(who);
            return false;
        }
        if (holder.Thing is not string thing) return false;
        if (TryGet(thing, out HoldsThings? its))
        {
            if (its.Awake) awake = its.Wake();
            return !its.Awake && its.IsEmpty != false;
        }
        return things.IsHere(thing) || things.IsGone(thing) || things.KeptOf(thing, "holds") is not string kept || HoldsThings.Hear(kept).Written.Length == 0;
    }

    /// <summary>Whether it was only filled because somebody looked, so that no save has it and the next look fills it in the same way.</summary>
    internal bool IsAsAtFirst(in Holder holder) => holder.Thing is string thing && TryGet(thing, out HoldsThings? its) && its.IsAsAtFirst;

    /// <summary>What is in it stays as it is from now on, also when nobody has touched it.</summary>
    internal void Touch(in Holder holder)
    {
        if (holder.Thing is string thing && TryGet(thing, out HoldsThings? its)) its.Touch();
    }

    /// <summary>Every container that is awake, of things and of people.</summary>
    internal IEnumerable<Container> Open() => here.Where(its => its.Awake).Select(its => its.Wake())
        .Concat(roster.Here.Select(who => roster.TryGet(who, out Actor? actor) ? PackOf(actor)?.Container : null).OfType<Container>());

    /// <summary>What somebody carries things in, or null when they have nothing of the kind.</summary>
    public static HoldsThings? PackOf(Actor who) => who is not null && who.TryGet(out HoldsThings? pack) ? pack : null;

    /// <summary>The part of a thing or of somebody here that holds things.</summary>
    public bool TryGet(string thing, [NotNullWhen(true)] out HoldsThings? its)
    {
        its = null;
        return things.TryGet(thing, out Actor? actor) && actor.TryGet(out its);
    }

    /// <summary>
    /// Takes away whatever has nothing left in it and goes then, however its last thing left it. Called once a step.
    /// </summary>
    public void Step()
    {
        using Timing timing = timedAs.Time();
        containers.Histories?.Step();
        Stashes?.FlushRemovals();
        if (!look && containers.Store.Revision == emptiedAt) return;
        look = false;
        for (int i = here.Count - 1; i >= 0; i--) if (i < here.Count) GoIfEmpty(here[i]);
        emptiedAt = containers.Store.Revision;
    }

    internal void GoIfEmpty(HoldsThings its)
    {
        if (its is { Goes: true, Thing: string thing }) things.Remove(thing);
    }

    /// <summary>
    /// Changes what a thing holds wherever it is, for the game itself: a quest puts something into a chest in another town, or
    /// takes it back out of the bag it was put in. What nobody has opened yet still gets what belongs in it, and has this
    /// besides. False, and nothing has changed, when the change was refused or there is no such thing.
    /// </summary>
    /// <param name="thing">The thing, by <see cref="Playing.Thing.Id"/>.</param>
    /// <param name="change">What to do. The edit is published afterwards.</param>
    /// <param name="cause">What is said of it, if anything in it is followed (<see cref="Histories"/>).</param>
    public bool Change(string thing, Action<ContainerEdit, Container> change, Cause? cause = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (TryGet(thing, out HoldsThings? its))
        {
            if (!Change(its.Wake(), change, cause)) return false;
            its.Touch();
            GoIfEmpty(its);
            return true;
        }
        if (things.IsHere(thing) || things.IsGone(thing)) return false;
        Away away = Open(thing, out HoldsThings held);
        try
        {
            InventoryView before = containers.Store.View(held.Container.Owner);
            if (!Change(held.Container, change, cause)) return false;
            Keep(away, held.Container, before);
            return true;
        }
        finally
        {
            Close(away, held.Container);
        }
    }

    /// <summary>A thing that isn't here, opened for a moment, and what was kept of it.</summary>
    internal readonly record struct Away(string Thing, EntityId Owner, double? Filled, string Written, string? Places);

    internal Away Open(string thing, out HoldsThings held)
    {
        (double? filled, string written, string? places) = things.KeptOf(thing, "holds") is string kept ? HoldsThings.Hear(kept) : (null, "", null);
        EntityId owner = things.Store.Create();
        try
        {
            held = HoldsThings.Elsewhere(this, thing, Register(rules.Make(owner, thing), written, thing));
            return new(thing, owner, filled, written, places);
        }
        catch
        {
            things.Store.Destroy(owner);
            throw;
        }
    }

    /// <summary>Writes down what a thing holds now that isn't here.</summary>
    internal void Keep(in Away away, Container container, InventoryView before)
    {
        string now = rules.Write(container);
        // One that somebody put down and that has nothing in it any more is gone.
        if (now.Length == 0 && away.Written.Length > 0 && Things.WasPutDown(away.Thing)) things.Remove(away.Thing);
        else things.Keep(away.Thing, "holds", away.Filled is null && now.Length == 0 ? null : HoldsThings.Say(away.Filled, now, away.Places is null ? null : Stay(away.Places, before, containers.Store.View(container.Owner))));
    }

    internal void Close(in Away away, Container container)
    {
        Retire(container);
        things.Store.Destroy(away.Owner);
    }

    /// <summary>What is still there lies where it did, and what is new gets a place when somebody looks. Null when that says nothing, as when nothing is left.</summary>
    private static string? Stay(string places, InventoryView before, InventoryView now)
    {
        int[] were = PackLayout.Heard(places);
        List<object> all = [.. before.Stacks.Select(stack => (object)stack.Id), .. before.UniqueItems.Select(item => (object)item.Entity)];
        return PackLayout.Said([.. now.Stacks.Select(stack => (object)stack.Id).Concat(now.UniqueItems.Select(item => (object)item.Entity)).Select(one => all.IndexOf(one) is >= 0 and int at && at < were.Length ? were[at] : -1)]);
    }

    /// <summary>The same for what somebody carries, wherever they are. False too when they carry nothing at all to put it in.</summary>
    public bool Change(ActorId who, Action<ContainerEdit, Container> change, Cause? cause = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        using Visit visit = roster.Visit(who);
        return PackOf(visit.Actor) is HoldsThings pack && Change(pack.Wake(), change, cause);
    }

    private bool Change(Container container, Action<ContainerEdit, Container> change, Cause? cause)
    {
        using ContainerEdit edit = containers.Edit();
        edit.Cause = cause;
        change(edit, container);
        return edit.Publish();
    }

    /// <summary>
    /// Everything and everybody that holds what is looked for, here or anywhere. It goes through all there is, so it is for
    /// now and then: a quest that wants its ring back, and not for a step of the game. What nobody has opened yet holds only
    /// what was put there.
    /// </summary>
    public IReadOnlyList<Holder> Find(Func<Container, bool> has)
    {
        ArgumentNullException.ThrowIfNull(has);
        List<Holder> found = [];
        foreach (HoldsThings its in here.ToArray())
        {
            bool awake = its.Awake;
            if (!awake && its.IsEmpty != false) continue;
            if (has(its.Wake())) found.Add(new(its.Thing, null));
            if (!awake) its.Sleep();
        }
        foreach ((string thing, string kept) in things.AllKept("holds"))
            if (HoldsThings.Hear(kept).Written is { Length: > 0 } written && For(thing, written, has)) found.Add(new(thing, null));
        foreach (ActorId who in ledger.Lines.Where(line => line.Fate != Fate.Removed && !line.Over).Select(line => line.Id).ToArray())
        {
            using Visit visit = roster.Visit(who);
            if (PackOf(visit.Actor) is HoldsThings pack && has(pack.Wake())) found.Add(new(null, who));
        }
        return found;
    }

    /// <summary>Opens what a thing holds that isn't here, for as long as this takes.</summary>
    private bool For(string thing, string written, Func<Container, bool> ask)
    {
        EntityId owner = things.Store.Create();
        Container container = Register(rules.Make(owner, thing), written, thing);
        try
        {
            return ask(container);
        }
        finally
        {
            Retire(container);
            things.Store.Destroy(owner);
        }
    }

    private Container Register(Container container, string? written, string thing)
    {
        container.Holder = new(thing, null);
        if (string.IsNullOrEmpty(written)) containers.Restore(container, new([], []));
        else rules.Read(container, written);
        // Everything that is followed and was in there when it was put away has to be there again.
        containers.Histories?.Check(container);
        return container;
    }

    internal Container Make(HoldsThings its, string? written)
    {
        string thing = its.Thing ?? throw new InvalidOperationException("What a thing holds can't be asked for before the thing is anywhere.");
        things.TryGet(thing, out Actor? actor);
        return Register(rules.Make(actor!.Entity, thing), written, thing);
    }

    internal string Write(Container container) => IsEmpty(container) ? "" : rules.Write(container);

    internal void Retire(Container container)
    {
        if (containers.Retire(container) is { Count: > 0 } items) rules.Gone(items);
    }

    internal void Here(HoldsThings its)
    {
        here.Add(its);
        look = true;
        Stashes?.OnLoaded(its);
    }

    internal void LookAgain() => look = true;

    internal void NotHere(HoldsThings its) => here.Remove(its);

    internal bool IsDead(ActorId who) => ledger.FateOf(who) == Fate.Dead;

    internal bool IsEmpty(Container container) => !containers.Store.TryGetInventory(container.Owner, out InventoryState? its) || its!.Stacks.Count == 0 && containers.Store.ContainedEntities(container.Owner).Count == 0;

    /// <summary>Has the game fill a container. When that goes wrong nothing is in it, and the game goes on.</summary>
    internal void Fill(HoldsThings its, Container container, double? before)
    {
        // What was in it before is in the save already, and what comes into it now isn't as long as nobody touches it.
        IReadOnlyList<History> had = before is null && containers.Histories is Histories histories ? histories.In(its.Holder) : [];
        try
        {
            // What is taken out when it fills up again is what nobody wants any more.
            using ContainerEdit edit = containers.Edit(new(Became.ThrownOut));
            its.Fills!(new Filling(edit, container, Now, before));
            if (!edit.Publish()) rules.Warn($"What belongs in '{its.Thing}' isn't there: {edit.Refusal}.");
            else if (before is null && containers.Histories?.Began(its.Holder, had) == false) its.Touch();
        }
        catch (Exception wrong)
        {
            rules.Warn($"What belongs in '{its.Thing}' isn't there: {wrong.Message}");
        }
    }

    internal string? KindOf(in Lot lot) => rules.KindOf(lot);
    internal bool Counts => containers.Counts;

    /// <summary>
    /// Why there isn't as much of a lot as somebody means, or null when there is. For a part of the game's own that uses what a
    /// container holds, such as one that eats it. The amount that they chose isn't changed for them.
    /// </summary>
    public string? Short(in Asking asking)
    {
        if (asking.What is not { Of: Lot lot } some) return null;
        if (asking.Of.Actor.TryGet(out HoldsThings? its) && its.TryFind(lot, out Lot now) || PackOf(asking.By) is HoldsThings own && own.TryFind(lot, out now)) return TooMany(some, now);
        return rules.Why(asking, ContainerStop.SourceShort, intoPack: false);
    }

    internal static string? TooMany(in Portion some, in Lot now) => some.Many <= now.Count ? null : now.Count == 1 ? "There is only one left." : $"There are only {now.Count} left.";

    /// <summary>What was found out by trying a move without doing it, and what that depended on besides the store.</summary>
    private struct Trial
    {
        internal (ulong, ulong)? At;
        internal int Laid;
        internal string Verb;
        internal EntityId From, To;
        internal Portion What;
        internal string? Why;
        internal (ItemDefinition Item, bool Takes, ulong Stack)[] Items;
        internal (CapacityMetricId Measure, ulong? Limit)[] Limits;
        internal bool[] Goes;
        internal Mark[] Marks;
    }

    /// <summary>
    /// Why nothing of this would go from one to the other, or null when some would. It is the same move that would be done, so
    /// the words and the deed can't differ. It is tried again only when something has changed that it depends on.
    /// <para>For a part of the game's own that hands things over (<see cref="Give"/>), such as a shop, too. With its verb
    /// (<see cref="Verb.HandsOver"/>) all of it has to fit.</para>
    /// </summary>
    public string? WhyNot(in Asking asking, Verb verb, HoldsThings? from, HoldsThings? to, in Portion what)
    {
        if (from is null || to is null) return "You have nothing to carry it in.";
        Container source = from.Container, target = to.Container;
        if (Where(to, what, out _) is string why) return why;
        int laid = to.Layout?.Revision ?? 0;
        for (int i = 0; i < trials.Length; i++)
            if (trials[i].At == Revision && trials[i].Laid == laid && trials[i].Verb == verb.Name && trials[i].From == source.Owner && trials[i].To == target.Owner && trials[i].What == what && Holds(trials[i], asking, verb, from, to)) return trials[i].Why;
        return Try(asking, verb, from, to, what);
    }

    private string? Try(in Asking asking, Verb verb, HoldsThings from, HoldsThings to, Portion what)
    {
        Container source = from.Container, target = to.Container;
        List<Mark> marks = [];
        foreach (Lot one in what.Of is Lot some ? some.Each : from.Lots) marks.Add(MarkOf(asking, verb, one, to));
        using ContainerEdit edit = containers.Edit();
        Moved move = Move(edit, asking, verb, from, to, what, null);
        string? why = move.Went > 0 && !(verb.HandsOver && move.Went < move.Wanted) ? null : rules.Why(asking, move.Wanted == 0 ? ContainerStop.SourceShort : move.Stop, to == PackOf(asking.By));
        ItemDefinition[] items = [.. Items(source, what).Distinct().Select(containers.Define)];
        trials[nextTrial] = new Trial
        {
            At = Revision, Laid = to.Layout?.Revision ?? 0, Verb = verb.Name, From = source.Owner, To = target.Owner, What = what, Why = why,
            Items = [.. items.Select(item => (item, target.Takes(item), target.StackLimit(item)))],
            Limits = [.. items.SelectMany(item => item.CapacityCosts).Select(cost => cost.Metric).Distinct().Select(measure => (measure, target.Limit(measure)))],
            Goes = [.. (what.Of is Lot lot ? lot.Each : from.Lots).Select(one => LetsGo(source, one))], Marks = [.. marks],
        };
        nextTrial = (nextTrial + 1) % trials.Length;
        return why;
    }

    private Mark MarkOf(in Asking asking, Verb verb, in Lot lot, HoldsThings to) => Ownership?.Arrives(asking, verb, lot, to).Mark ?? Mark.None;

    private bool Holds(in Trial trial, in Asking asking, Verb verb, HoldsThings from, HoldsThings to)
    {
        Container target = to.Container;
        IReadOnlyList<Lot> lots = from.Lots;
        int count = trial.What.Of is Lot some ? some.Stacks : lots.Count;
        for (int i = 0; i < count; i++)
        {
            Lot lot = trial.What.Of is Lot line ? line.At(i) : lots[i];
            if (LetsGo(from.Container, lot) != trial.Goes[i] || MarkOf(asking, verb, lot, to) != trial.Marks[i]) return false;
        }
        foreach ((ItemDefinition item, bool takes, ulong stack) in trial.Items) if (target.Takes(item) != takes || target.StackLimit(item) != stack) return false;
        foreach ((CapacityMetricId measure, ulong? limit) in trial.Limits) if (target.Limit(measure) != limit) return false;
        return true;
    }

    private IEnumerable<ItemDefinitionId> Items(Container source, Portion what)
    {
        if (what.Of is Lot lot) return [lot.Item];
        InventoryView view = containers.Store.View(source.Owner);
        return view.Stacks.Select(stack => stack.Definition).Concat(view.UniqueItems.Select(item => item.Definition));
    }

    /// <summary>
    /// Why so many of something may not leave a pack, or null when they may. Of a line of several stacks some may have to stay.
    /// Whoever moves what they can asks for one, and whoever needs all they said asks for that many.
    /// </summary>
    internal string? WhyKept(in Asking asking, HoldsThings pack, in Lot lot, ulong many = 1)
    {
        ulong free = 0;
        for (int i = 0; i < lot.Stacks; i++) if (LetsGo(pack.Container, lot.At(i)) && (free += lot.At(i).Count) >= many) return null;
        return rules.Why(asking, ContainerStop.Kept, intoPack: false);
    }

    private static bool LetsGo(Container container, in Lot lot) =>
        lot.Unique is EntityId item ? container.LetsGo(new UniqueInventoryItem(item, lot.Item)) : container.LetsGo(new InventoryStack(lot.Stack!, lot.Item, lot.Count));

    /// <summary>What a move does of what was wanted, and what kept the rest from it first.</summary>
    private readonly record struct Moved(ulong Wanted, ulong Went, ContainerStop Stop);

    /// <summary>Has it decided what is in both, which an edit that has begun can't do any more.</summary>
    private static void Decide(HoldsThings from, HoldsThings to) => _ = (from.Container, to.Container);

    /// <summary>How something arrives where it goes: how it is marked, and with what leave whoever has it then has it.</summary>
    private delegate (Mark Mark, Leave? With) Arriving(in Lot lot);

    private Moved Move(ContainerEdit edit, Asking asking, Verb verb, HoldsThings from, HoldsThings to, in Portion what, List<Handed>? hands) =>
        Move(edit, asking.Who, from, to, what, hands, Ownership is Ownership ownership ? (in Lot lot) => ownership.Arrives(asking, verb, lot, to) : null,
            verb.Name == Drop?.Verb.Name ? Became.PutDown : from.Person is not null && from.Person == asking.Who ? Became.PutIn : Became.Taken);

    /// <summary>Moves what fits, each stack by itself. Of a line of several, those go first that <see cref="InOrder"/> says.</summary>
    private Moved Move(ContainerEdit edit, ActorId? who, HoldsThings from, HoldsThings to, in Portion what, List<Handed>? hands, Arriving? arrives, string says)
    {
        Container source = from.Container, target = to.Container;
        if (Where(to, what, out InventoryStackId? onto) is not null) return new(what.Many, 0, ContainerStop.Slots);
        List<(Lot Lot, ulong Many)> goes = [];
        ulong left = 0;
        if (what.Of is not Lot line)
        {
            InventoryView view = containers.Store.View(source.Owner);
            foreach (InventoryStack stack in source.EmptyOrder(view)) goes.Add((Lot.Of(source.Owner, stack, from), stack.Quantity));
            foreach (UniqueInventoryItem item in view.UniqueItems) goes.Add((Lot.Of(source.Owner, item, from), 1));
        }
        else left = Share(line, what.Many, source, who, to, goes);
        // More than there is was wanted.
        Moved all = new(left, 0, ContainerStop.None);
        foreach ((Lot lot, ulong many) in goes)
        {
            (Mark Mark, Leave? With)? arrived = arrives?.Invoke(lot);
            Owner of = Ownership?.Of(lot) ?? Owner.Nobody;
            edit.Cause = new(says == Became.Taken && arrived?.With == Leave.No ? Became.Stolen : says, who);
            ContainerMove move = lot.Unique is EntityId item ? edit.MoveUnique(source, target, item, WhenFull.MoveWhatFits, arrived?.Mark)
                : edit.MoveStack(source, target, lot.Stack!, many, WhenFull.MoveWhatFits, onto, arrived?.Mark);
            all = new(all.Wanted + move.Wanted, all.Went + move.Moved, all.Stop == ContainerStop.None ? move.Stop : all.Stop);
            foreach (StackMove stack in move.Stacks) hands?.Add(new Handed(stack.Item, stack.Quantity, source.Owner, target.Owner) { Stack = stack.To, Of = of, With = arrived?.With });
            foreach (UniqueInventoryItem one in move.UniqueItems) hands?.Add(new Handed(one.Definition, 1, source.Owner, target.Owner) { Unique = one.Entity, Of = of, With = arrived?.With });
        }
        return left > 0 && all.Stop == ContainerStop.None ? all with { Stop = ContainerStop.SourceShort } : all;
    }

    /// <summary>Says how many go of each stack of a line, and answers how many more were wanted than there are.</summary>
    private ulong Share(in Lot line, ulong many, Container source, ActorId? who, HoldsThings? to, List<(Lot Lot, ulong Many)> goes)
    {
        if (line.Stacks == 1)
        {
            goes.Add((line, many));
            return 0;
        }
        // What stays in any case is no reason for something else not to go.
        foreach (Lot lot in InOrder(source, line.Each, lot => LetsGo(source, lot) ? Rank(who ?? default, lot, to) : int.MaxValue))
        {
            ulong some = Math.Min(many, lot.Count);
            if (some > 0) goes.Add((lot, some));
            many -= some;
        }
        return many;
    }

    /// <summary>The same as a list.</summary>
    internal List<(Lot Lot, ulong Many)> Shared(in Lot line, ulong many, Container source, ActorId? who, HoldsThings? to)
    {
        List<(Lot, ulong)> goes = [];
        Share(line, many, source, who, to, goes);
        return goes;
    }

    /// <summary>Where nothing belongs to anybody all go alike.</summary>
    private int Rank(ActorId who, in Lot lot, HoldsThings? to) => Ownership?.Rank(who, lot, to) ?? 0;

    /// <summary>The stacks of a line in the order in which they go: by whose they are, and among those as the container gives them up.</summary>
    private IEnumerable<Lot> InOrder(Container source, IReadOnlyList<Lot> line, Func<Lot, int> rank)
    {
        List<InventoryStackId> order = [.. source.EmptyOrder(containers.Store.View(source.Owner)).Select(stack => stack.Id)];
        return line.OrderBy(rank).ThenBy(lot => order.IndexOf(lot.Stack!) is >= 0 and int at ? at : int.MaxValue);
    }

    /// <summary>
    /// Uses up so many of a line of somebody's pack, their own first, or a single item, which the game is then given to destroy
    /// (<see cref="IContentRules.Gone"/>). False, and nothing has changed, when there aren't as many or they can't part with it.
    /// </summary>
    public bool UseUp(ActorId who, Portion what)
    {
        if (what.Of is not Lot lot) throw new ArgumentException("Say what is used up.", nameof(what));
        if (!Change(who, (edit, pack) => _ = lot.Unique is EntityId one ? edit.UseUnique(pack, one) : UseUp(edit, what), new(Became.UsedUp, who))) return false;
        if (lot.Unique is EntityId item) rules.Gone([item]);
        return true;
    }

    /// <summary>
    /// Uses up so many of a line of somebody's pack or of something in a thing, in an edit of the game's own
    /// (<see cref="Change(ActorId, Action{ContainerEdit, Container}, Cause?)"/>), their own first. False, and the edit is refused, when
    /// there aren't as many. A single item is the game's to destroy.
    /// </summary>
    public bool UseUp(ContainerEdit edit, in Portion what)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (what.Of is not { Stack: not null, Its: HoldsThings its } line) throw new ArgumentException("Only stacks that a thing or a person holds are used up.", nameof(what));
        List<(Lot Lot, ulong Many)> goes = [];
        ulong left = Share(line, what.Many, its.Container, its.Person, null, goes);
        // More than there is: the last of them refuses it.
        if (left > 0) goes[^1] = goes[^1] with { Many = goes[^1].Many + left };
        foreach ((Lot lot, ulong many) in goes) if (!edit.UseStack(its.Container, lot.Stack!, many)) return false;
        return true;
    }

    /// <summary>A single thing has come to its end where it is, and may leave something behind if there is room for that. False when it has to stay.</summary>
    internal bool IsUsedUp(Container of, EntityId item, ItemDefinitionId? leaves)
    {
        using (ContainerEdit edit = containers.Edit(new Cause(Became.Burnt)))
        {
            // It comes out of their hand by that, also where what is worn takes up a place like everything else.
            if (edit.IsWorn(of, item)) edit.TakeOff(of, item);
            edit.UseUnique(of, item);
            if (leaves is not null) edit.Add(of, leaves, 1, WhenFull.MoveWhatFits);
            if (!edit.Publish()) return false;
        }
        rules.Gone([item]);
        of.ShownBy?.Touch();
        if (of.ShownBy is HoldsThings its) GoIfEmpty(its);
        return true;
    }

    /// <summary>Moves what fits, and says why the rest stays. When nothing goes, that is the answer.</summary>
    internal string? Move(in Asking asking, Verb verb, HoldsThings? from, HoldsThings? to, in Portion what)
    {
        if (from is null || to is null) return "You have nothing to carry it in.";
        bool intoPack = to == PackOf(asking.By);
        Decide(from, to);
        if (Where(to, what, out _) is string taken) return taken;
        List<Handed> hands = [];
        using ContainerEdit edit = containers.Edit();
        Moved move = Move(edit, asking, verb, from, to, what, hands);
        if (move.Went == 0 || !edit.Publish()) return rules.Why(asking, move.Wanted == 0 ? ContainerStop.SourceShort : move.Stop, intoPack);
        Lay(to, what, hands);
        from.Touch();
        to.Touch();
        foreach (Handed handed in hands) asking.Hands?.Add(handed);
        if (move.Went < move.Wanted) asking.Hands?.Stay(move.Wanted - move.Went, rules.Why(asking, move.Stop, intoPack));
        GoIfEmpty(from);
        return null;
    }

    /// <summary>
    /// Hands something over from one to another who are both here, for the game itself: a gift, a sale, a loan, or something
    /// given back. All of it goes, or nothing does and the answer is null. Whether the giver could give it away is seen to
    /// (<see cref="Ownership.Given"/>).
    /// </summary>
    /// <param name="from">What it is in now: somebody's pack, or a shop's shelf.</param>
    /// <param name="to">Where it goes.</param>
    /// <param name="what">What, and how much of it.</param>
    /// <param name="with">With what leave they have it then: lent, or in trust. With <see cref="Leave.Free"/> it is theirs.</param>
    /// <param name="ends">Whether it is theirs whoever else had a claim to it, because a fence bought it or a court says so.</param>
    /// <param name="along">What else has to happen with it or not at all, such as the payment. It refuses by leaving the edit refused.</param>
    public Handover? Give(HoldsThings from, HoldsThings to, in Portion what, Leave with = Leave.Free, bool ends = false, Action<ContainerEdit>? along = null)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        return Do(new Deal(new Goes(from, to, what) { With = with, Ends = ends, Cause = new(Became.Given, from.Person) }) { Also = along }, out _);
    }

    /// <summary>
    /// Why nothing would come of a deal, or null when it would. It is the same edit that would be done, so what is said and what
    /// happens can't differ. As long as nothing has changed it isn't tried again, so whoever is asked at every step keeps the
    /// deal and asks for that one. With somebody or something in it that isn't here it is tried each time, which is for now and then.
    /// </summary>
    public Refused? WhyNot(Deal deal)
    {
        ArgumentNullException.ThrowIfNull(deal);
        return Dealing.WhyNot(deal);
    }

    /// <summary>
    /// Does a deal: all of it, or nothing and the answer is null. It happens at one moment, wherever those are who take part in
    /// it, and whatever asks about it afterwards can't undo it: the dice fall between <see cref="WhyNot(Deal)"/> and this.
    /// </summary>
    /// <param name="deal">What goes from where to where.</param>
    /// <param name="why">Why nothing came of it. When something did, what kept the rest of a part that goes as far as it fits (<see cref="Goes.AsFarAsItFits"/>).</param>
    /// <returns>What went, part by part (<see cref="Handover.Count"/>).</returns>
    public Handover? Do(Deal deal, out Refused? why)
    {
        ArgumentNullException.ThrowIfNull(deal);
        return Dealing.Do(deal, out why);
    }

    internal ulong CountOf(Party party, ItemDefinitionId item) => Dealing.CountOf(party, item);

    /// <summary>Why nothing came of a deal, in a sentence for whoever asked.</summary>
    public string Say(in Asking asking, in Refused why) => why.Said ?? rules.Why(asking, why.Stop, intoPack: why.At?.Person == asking.Who);

    /// <summary>
    /// Why nothing gets into the place that somebody means, whatever it is and however much, or null when it may. It answers too
    /// which stack that place is, or null when any will do.
    /// </summary>
    internal string? Where(HoldsThings to, in Portion what, out InventoryStackId? onto)
    {
        onto = null;
        if (what is not { Of: Lot lot, Onto: int place } || to.Layout is null) return null;
        IReadOnlyList<Lot?> places = to.Places;
        if (IsNone(to, place)) return IsNoPlace;
        if (places[place] is Lot there)
        {
            onto = there.Stack;
            return there.Item == lot.Item && there.Stack is not null && lot.Stack is not null ? null : IsTaken;
        }
        if (lot.Stack is not null) onto = to.Container.Slots is { } slots ? slots[place] : Unused(to);
        return null;
    }

    /// <summary>In a container with slots everything lies in those. What the game has put there besides only waits for one.</summary>
    private static bool IsNone(HoldsThings its, int place) => place < 0 || place >= its.Places.Count || its.Container.Slots is { } slots && place >= slots.Count;

    private InventoryStackId Unused(HoldsThings its)
    {
        IReadOnlyList<Lot> lots = its.Lots;
        return Container.NumberedStacks().First(id => lots.All(lot => lot.Stack != id));
    }

    /// <summary>What has gone where somebody meant it to lies there. A stack in a slot does by itself.</summary>
    internal static void Lay(HoldsThings to, in Portion what, List<Handed> hands)
    {
        if (what.Onto is int place && to.Layout is PackLayout layout)
            foreach (Handed handed in hands) if (handed.Unique is not null || to.Container.Slots is null) layout.Put(handed.Stack, handed.Unique, place);
    }

    /// <summary>
    /// Whether one more of a lot, or so many more, go onto what lies in a place already. <paramref name="as"/> is whose it is once it is there. Whether
    /// the container can hold as much is another question.
    /// </summary>
    private bool Joins(in Lot lot, in Lot there, Mark @as, ulong many = 1)
    {
        if (lot.Stack is null || there.Stack is null || lot.Item != there.Item || there.Its is not HoldsThings its) return false;
        ItemDefinition item = containers.Define(lot.Item);
        return there.Count + many <= Math.Min(its.Container.StackLimit(item), item.MaximumQuantity) && (containers.Marks?.Of(new StackPlace(there.In, there.Stack)) ?? Mark.None) == @as
            && containers.AreAlike(new(lot.In, lot.Stack), new(there.In, there.Stack));
    }

    /// <summary>
    /// Why a place on the other side wouldn't take a lot that somebody carries over there, by what lies in it, or null. It is asked
    /// for every place there is, so it tries nothing: whether it can be carried at all is asked once for all of them.
    /// </summary>
    internal string? WhyNotThere(in Asking asking, Verb verb, in Lot lot, ulong many, HoldsThings to, int place)
    {
        if (Where(to, new Portion(lot) { Onto = place }, out _) is string why) return why;
        // What is handed over goes there all together, and what is only taken as far as it fits.
        if (to.Places[place] is Lot there)
        {
            Mark mark = MarkOf(asking, verb, lot.At(0), to);
            return !Joins(lot.At(0), there, mark) ? IsTaken : verb.HandsOver && !Joins(lot.At(0), there, mark, many) ? IsTooSmall : null;
        }
        return verb.HandsOver && lot.Stack is not null && containers.Define(lot.Item) is var item && many > Math.Min(to.Container.StackLimit(item), item.MaximumQuantity) ? IsTooSmall : null;
    }

    /// <summary>The same for a place on the side where it lies already.</summary>
    internal string? WhyNotThere(in Lot lot, ulong many, int place)
    {
        HoldsThings its = lot.Its!;
        if (IsNone(its, place)) return IsNoPlace;
        if (its.IsApart(lot)) return IsWorn;
        // What is worn has no place that anything could change with.
        if (its.Places[place] is Lot worn && its.IsApart(worn)) return IsTaken;
        if (its.Places[place] is not Lot there || there.Is(lot) || Joins(lot, there, Its(lot))) return null;
        // What lies there goes where this comes from, if that is a place at all.
        return many == lot.Count && !(there.Stack is not null && IsNone(its, its.PlaceOf(lot))) ? null : IsTaken;
    }

    internal Mark Its(in Lot lot) => containers.Marks is not ItemMarks marks ? Mark.None : lot.Unique is EntityId one ? marks.Of(one) : marks.Of(new StackPlace(lot.In, lot.Stack!));

    /// <summary>
    /// Puts so many of a lot into another place of the same pack or chest: onto nothing, onto a pile of the same as far as they fit,
    /// or all of it in exchange for what lies there. Nobody does anything by it but tidy up, so it takes no time. Null when that is
    /// done, or in a sentence why not.
    /// </summary>
    /// <param name="lot">One of <see cref="HoldsThings.Places"/>.</param>
    /// <param name="many">How many of it.</param>
    /// <param name="place">Where to, counted from 0.</param>
    public string? Arrange(in Lot lot, ulong many, int place)
    {
        if (lot.Its is not { Layout: PackLayout layout } its || lot.Together is not null) throw new ArgumentException("Only what lies in a place has another to go to.", nameof(lot));
        ArgumentOutOfRangeException.ThrowIfZero(many);
        if (!its.TryFind(lot, out Lot now)) return "There is nothing left of it.";
        if (TooMany(new(now, many), now) is string few) return few;
        if (WhyNotThere(now, many, place) is string why) return why;
        if (its.Places[place] is Lot same && same.Is(now)) return null;
        if (!Lie(its, layout, now, place, many, joins: true)) return IsTaken;
        its.Touch();
        return null;
    }

    /// <summary>All of a pile or a single thing goes to another place of the same pack, onto nothing or in exchange for what lies there, also when that is more of the same.</summary>
    internal bool Shift(HoldsThings its, in Lot lot, int place)
    {
        bool done = its.Layout is PackLayout layout ? !IsNone(its, place) && WhyNotThere(lot, lot.Count, place) is null && Lie(its, layout, lot, place, lot.Count, joins: false)
            : lot.Stack is not null && its.Container.Slots is { } slots && Rearrange(its, lot, slots[place], lot.Count, joins: false);
        if (done) its.Touch();
        return done;
    }

    /// <summary>Has so many of a lot lie in another place. A stack in a slot lies where its slot is, and the layout has the place of everything else.</summary>
    private bool Lie(HoldsThings its, PackLayout layout, in Lot lot, int place, ulong many, bool joins)
    {
        Lot? lies = its.Places[place];
        if (joins && lies is Lot same && Joins(lot, same, Its(lot))) return Rearrange(its, lot, same.Stack!, many);
        IReadOnlyList<InventoryStackId>? slots = its.Container.Slots;
        if (many < lot.Count)
        {
            InventoryStackId id = slots is null ? Unused(its) : slots[place];
            if (!Rearrange(its, lot, id, many)) return false;
            if (slots is null) layout.Put(id, null, place);
            return true;
        }
        if (slots is null || lot.Stack is null && lies?.Stack is null)
        {
            if (lies is Lot there) layout.Swap(lot, there);
            else layout.Put(lot.Stack, lot.Unique, place);
            return true;
        }
        if (lot.Stack is not null && lies?.Unique is null) return Rearrange(its, lot, slots[place], many, joins: joins);
        // A stack and a single thing change places. The single one goes first, or its slot isn't free.
        int from = its.PlaceOf(lot);
        (Lot stack, Lot single, int to, int back) = lot.Stack is null ? (lies!.Value, lot, from, from) : (lot, lies!.Value, place, place);
        layout.Put(null, single.Unique, lot.Stack is null ? place : from);
        if (Rearrange(its, stack, slots[to], stack.Count)) return true;
        layout.Put(null, single.Unique, back);
        return false;
    }

    private bool Rearrange(HoldsThings its, in Lot lot, InventoryStackId onto, ulong many, bool joins = true)
    {
        using ContainerEdit edit = containers.Edit();
        edit.Rearrange(its.Container, lot.Stack!, onto, many, joins: joins);
        return edit.Publish();
    }

    /// <summary>Divides a pile: so many of it go to the next free place. Null when that is done, or in a sentence why not.</summary>
    public string? Divide(in Lot lot, ulong many) => WhyNotDivide(lot, many) ?? Arrange(lot, many, lot.Its!.Layout!.Free(lot.Its, lot));

    internal string? WhyNotDivide(in Lot lot, ulong many)
    {
        if (lot.Its is not { Layout: PackLayout layout } its || lot.Together is not null) throw new ArgumentException("Only what lies in a place can be divided.", nameof(lot));
        if (lot.Count < 2) return "There is only one of it.";
        if (many == 0 || many >= lot.Count) return $"There are {lot.Count} of it, and at least one has to stay.";
        return IsNone(its, layout.Free(its, lot)) ? IsFull : null;
    }

    /// <summary>
    /// Sorts what lies in places, in the game's order (<see cref="IContentRules.Compare"/>), and puts piles of the same together. The
    /// first ones stay as they are when the layout says so (<see cref="PackLayout.SortsFrom"/>).
    /// </summary>
    public void Sort(HoldsThings its)
    {
        ArgumentNullException.ThrowIfNull(its);
        if (its.Layout is not PackLayout layout) throw new ArgumentException("It has no places to sort.", nameof(its));
        // Each onto the first that takes it.
        for (int place = its.Places.Count - 1; place > layout.SortsFrom; place--)
            for (int first = layout.SortsFrom; first < place && its.Places[place] is Lot lot; first++)
                if (its.Places[first] is Lot there && Joins(lot, there, Its(lot))) Rearrange(its, lot, there.Stack!, lot.Count);

        List<Lot> order = [.. its.Places.Skip(layout.SortsFrom).OfType<Lot>().Where(lot => !its.IsApart(lot)).Order(Comparer<Lot>.Create((one, other) =>
            rules.Compare(one, other) is not 0 and int by ? by : string.CompareOrdinal(one.Item.Value, other.Item.Value) is not 0 and int kind ? kind : other.Count.CompareTo(one.Count)))];
        IReadOnlyList<InventoryStackId>? slots = its.Container.Slots;
        // What is too much for the slots is a single thing, and waits behind them.
        for (int i = order.Count - 1; slots is not null && i >= 0 && order.Count > slots.Count - layout.SortsFrom; i--)
        {
            if (order[i].Unique is null) continue;
            layout.Forget(order[i]);
            order.RemoveAt(i);
        }
        for (int i = 0; i < order.Count; i++) if (slots is null || order[i].Stack is null) layout.Put(order[i].Stack, order[i].Unique, layout.SortsFrom + i);
        if (slots is not null)
        {
            using ContainerEdit edit = containers.Edit();
            Dictionary<InventoryStackId, InventoryStackId> now = [];
            HashSet<InventoryStackId> held = [.. its.Lots.Where(lot => lot.Stack is not null).Select(lot => lot.Stack!)];
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i] is not { Stack: InventoryStackId was } lot) continue;
                InventoryStackId from = Now(was), to = slots[layout.SortsFrom + i];
                if (from == to) continue;
                edit.Rearrange(its.Container, from, to, lot.Count);
                // What lay there lies where this came from. When both are the same thing, the fuller one is there and the other here, which comes to that as well.
                foreach (InventoryStackId id in held) if (id != was && Now(id) == to) now[id] = from;
                now[was] = to;
            }
            edit.Publish();

            InventoryStackId Now(InventoryStackId id) => now.GetValueOrDefault(id, id);
        }
        its.Touch();
    }

    /// <summary>
    /// Says anew whose something is that stays where it is: a fence had it already, somebody is left it, or a guard finds that
    /// it was stolen. False when it isn't there any more.
    /// </summary>
    public bool Becomes(in Lot lot, Mark mark)
    {
        if (lot.Its is not HoldsThings its || !its.TryFind(lot, out Lot now)) return false;
        using ContainerEdit edit = containers.Edit();
        foreach (Lot one in now.Each)
        {
            if (one.Unique is EntityId item) edit.SetMark(item, mark);
            else edit.SetMark(its.Container, one.Stack!, mark);
        }
        if (!edit.Publish()) return false;
        its.Touch();
        return true;
    }

    /// <summary>Puts something down before whoever asks, by itself or with what lies there already and their hand gets to.</summary>
    internal string? PutDown(in Asking asking, Verb verb, HoldsThings pack, in Portion what)
    {
        string kind = rules.KindOf(what.Of!.Value)!;
        Spot at = Before(asking.Who, out Vector3 hands);
        string? lies = Near(kind, at, hands);
        string id = lies ?? things.Put(kind, at);
        if (!TryGet(id, out HoldsThings? its))
        {
            things.Remove(id);
            return "It can't be put down here.";
        }
        string? why = Move(asking, verb, pack, its, what);
        if (why is null) asking.Hands?.PutDown = id;
        else if (lies is null) things.Remove(id);
        return why;
    }

    private string? Near(string kind, in Spot at, Vector3 hands)
    {
        if (JoinsWithin <= 0) return null;
        foreach (HoldsThings its in here)
            if (its.Thing is string id && things.KindOf(id) == kind && things.WhereIs(id) is Spot there && there.Place == at.Place
                && Vector2.DistanceSquared(new(there.Feet.X, there.Feet.Z), new(at.Feet.X, at.Feet.Z)) <= JoinsWithin * JoinsWithin && MathF.Abs(there.Feet.Y - at.Feet.Y) < 1.5f
                && things.TryGet(id, out Usable bag) && (things.Floor is not WalkGround floor || bag.Placed.OpenTo(floor.Barriers, Reaching.Hand, hands))) return id;
        return null;
    }

    /// <summary>A little before somebody at the height of their hands, or at their feet when a wall is there.</summary>
    private Spot Before(ActorId who, out Vector3 hands)
    {
        const float ahead = .6f;
        Standing own = roster.StandingOf(who);
        hands = own.Feet + Vector3.UnitY * (own.Body.Height * .5f);
        Vector3 before = hands + Facing.Forward(own.Yaw) * (own.Body.Radius + ahead);
        return things.InPlace(own.Place, things.Floor?.Barriers.Stops(Reaching.Hand, hands, before) == true ? hands : before, own.Yaw);
    }

    internal string Call(in Lot lot) => rules.Call(lot);
}
