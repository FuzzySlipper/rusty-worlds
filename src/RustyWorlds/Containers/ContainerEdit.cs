using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>
/// One change to any number of containers: moves, items used up, and whatever the game adds. All of it happens on
/// <see cref="Publish"/>, item details included, or none of it. Once any part is refused the edit won't publish, so a
/// payment can't go through without the move it pays for.
/// <para>What moves keeps its mark (<see cref="ItemMarks"/>). So what has none belongs to whoever has it then, as after a sale
/// or a gift, and what isn't the seller's to sell stays whose it is. Whoever moves it for another reason says how it arrives.</para>
/// </summary>
/// <example><code>
/// using ContainerEdit edit = containers.Edit();
/// ContainerMove bought = edit.Move(shop, pack, arrow, 20, WhenFull.MoveWhatFits);
/// edit.Use(pack, coin, price * bought.Moved);
/// bool paid = edit.Publish();
/// </code></example>
public sealed class ContainerEdit : IDisposable
{
    private readonly InventoryStore store;
    private readonly Func<ItemDefinitionId, ItemDefinition> definitions;
    private readonly IItemDetails? details;
    private readonly ItemMarks? marks;
    private readonly ulong startedAt;
    // What is in the world more or less for it by kind, for whoever counts that.
    private readonly Tally? tally;
    private readonly Dictionary<ItemDefinitionId, long>? change;
    // Stacks this edit made, each with where its details come from, and stacks it used up.
    private readonly Dictionary<StackPlace, DetailsSource> made = [];
    private readonly HashSet<StackPlace> gone = [];
    // Whose they are after it: every stack it made, and whatever it marked.
    private readonly Dictionary<StackPlace, Mark> marked = [];
    private readonly Dictionary<EntityId, Mark> markedItems = [];
    // What each container held before the edit, of those with a limit.
    private readonly Dictionary<EntityId, IReadOnlyList<CapacityUsage>> before = [];
    // The unique items that have left a container, and where each is now, for whatever follows them.
    private readonly IReadOnlyList<IFollowsItems> follows;
    private readonly Dictionary<EntityId, (Container From, Container? To)> went = [];
    // What is worn after it and wasn't before, or the other way round.
    private readonly Dictionary<EntityId, bool> worn = [];

    // What is followed: what lies beside each stack and item after this edit if that isn't what lay there before, and where each has gone.
    private readonly Histories? histories;
    private Dictionary<StackPlace, string?>? names;
    private Dictionary<EntityId, string>? itemNames;
    private Dictionary<string, Way>? ways;
    private List<(string Name, Container In, Cause Cause)>? begins;

    private readonly record struct Way(Container From, Container? To, Cause? Cause, bool IsMade = false);

    /// <summary>
    /// What is said of whatever moves or is used up from here on, for the history of anything in it that is followed. Left out, a
    /// history says only that it went from here to there, or was used up.
    /// </summary>
    public Cause? Cause { get; set; }

    /// <summary>What the containers were asked and what they answered, for whoever wants to know later whether they still would.</summary>
    internal List<Answered>? Answers { get; init; }

    internal ContainerEdit(InventoryStore store, Func<ItemDefinitionId, ItemDefinition> definitions, IItemDetails? details, ItemMarks? marks, Tally? tally, IReadOnlyList<IFollowsItems> follows, Histories? histories)
    {
        (this.follows, this.histories) = (follows, histories);
        this.tally = tally;
        if (tally is not null) change = [];
        this.store = store;
        this.definitions = definitions;
        this.details = details;
        this.marks = marks;
        startedAt = store.Revision;
        Inventory = store.Prepare();
    }

    /// <summary>
    /// The Engine edit all of this happens in, for what the game adds: unequipping before a move, a grant, a payment.
    /// The Engine throws <see cref="MechanicsException"/> for a call it refuses and then drops the edit, so nothing changes.
    /// </summary>
    public InventoryEdit Inventory { get; }

    /// <summary>Why this edit won't publish, or None while it will.</summary>
    public ContainerStop Refusal { get; private set; }

    /// <summary>Moves a number of one kind of item, from as many stacks and into as many as it takes.</summary>
    public ContainerMove Move(Container from, Container to, ItemDefinitionId item, ulong quantity, WhenFull whenFull)
    {
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        return Move(from, to, quantity, contents => from.EmptyOrder(contents).Where(stack => stack.Definition == item), _ => [], null, whenFull, null);
    }

    /// <summary>
    /// Moves some of one stack. With <paramref name="onto"/> it goes to that stack only, new or not, which has to be one of
    /// the container's slots if it has any. With <paramref name="mark"/> it arrives marked like that, and else as it was.
    /// </summary>
    public ContainerMove MoveStack(Container from, Container to, InventoryStackId stack, ulong quantity, WhenFull whenFull, InventoryStackId? onto = null, Mark? mark = null)
    {
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        NeedMarks(mark);
        return Move(from, to, quantity, contents => contents.Stacks.Where(held => held.Id == stack), _ => [], onto, whenFull, mark);
    }

    /// <summary>Moves one unique item. With <paramref name="mark"/> it arrives marked like that, and else as it was.</summary>
    public ContainerMove MoveUnique(Container from, Container to, EntityId item, WhenFull whenFull, Mark? mark = null)
    {
        NeedMarks(mark);
        ContainerMove move = Move(from, to, 1, _ => [], contents => contents.UniqueItems.Where(held => held.Entity == item), null, whenFull, null);
        if (move.Moved > 0 && mark is Mark now) markedItems[item] = now;
        return move;
    }

    /// <summary>Says anew whose a stack is, where it lies. It stays a stack of its own. False, and the edit is refused, when it isn't there.</summary>
    public bool SetMark(Container of, InventoryStackId stack, Mark mark)
    {
        ArgumentNullException.ThrowIfNull(of);
        NeedMarks(mark);
        if (Refusal != ContainerStop.None) return false;
        if (Inventory.View(of.Owner).Stacks.All(held => held.Id != stack)) return Refuse(ContainerStop.SourceShort);
        marked[new StackPlace(of.Owner, stack)] = mark;
        return true;
    }

    /// <summary>Says whose a unique item is, also one that is new in this edit.</summary>
    public void SetMark(EntityId item, Mark mark)
    {
        NeedMarks(mark);
        markedItems[item] = mark;
    }

    /// <summary>Moves everything. Under <see cref="WhenFull.MoveWhatFits"/>, what doesn't fit doesn't hold up the rest.</summary>
    public ContainerMove MoveAll(Container from, Container to, WhenFull whenFull) =>
        Move(from, to, null, from.EmptyOrder, contents => contents.UniqueItems, null, whenFull, null);

    /// <summary>
    /// Puts new items of one stacked kind into a container, by its own <see cref="Container.FillOrder"/> and under its own
    /// limits: something found, made or bought. A new unique item goes in with <see cref="AddUnique"/>.
    /// With <paramref name="given"/> the game says what it knows about these items. The containers' <see cref="IItemDetails"/>
    /// gets that as <see cref="DetailsSource.Given"/>, and decides by it which stacks they join. With <paramref name="mark"/>
    /// they belong to somebody else than the container does.
    /// </summary>
    /// <exception cref="ArgumentException">Something is given, but these containers were made without item details, or without marks.</exception>
    public ContainerAddition Add(Container to, ItemDefinitionId item, ulong quantity, WhenFull whenFull, object? given = null, Mark? mark = null)
    {
        NeedMarks(mark);
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        if (given is not null && details is null) throw new ArgumentException("These containers keep no item details.", nameof(given));
        if (Refusal != ContainerStop.None) return new ContainerAddition(quantity, 0, ContainerStop.EditRefused, []);

        ItemDefinition definition = definitions(item);
        if (definition.Kind == ItemKind.Unique) throw new ArgumentException($"'{item.Value}' is like no other, and goes in with its entity.", nameof(item));
        IReadOnlyList<InventoryStack> held = Inventory.View(to.Owner).Stacks;
        InventoryStack arriving = new(Container.NumberedStacks().First(id => held.All(stack => stack.Id != id)), item, quantity);
        List<InventoryStack> stacks = [];
        ContainerStop stop = ContainerStop.None;
        ulong added = Place(to, arriving, quantity, new DetailsSource(null, given), mark ?? Mark.None, null, null, (id, amount) =>
        {
            stacks.Add(new InventoryStack(id, item, amount));
            Count(item, (long)amount);
            return Inventory.Grant(to.Owner, definition, id, amount).AfterQuantity;
        }, ref stop);

        if (added < quantity && whenFull == WhenFull.RefuseAll)
        {
            Refuse(stop);
            return new ContainerAddition(quantity, 0, stop, []);
        }
        return new ContainerAddition(quantity, added, stop, stacks);
    }

    /// <summary>
    /// Puts a new unique item into a container under its own limits. The game makes its entity, and destroys that again when
    /// this is false: then it isn't taken there, or doesn't fit, and the edit is refused.
    /// </summary>
    public bool AddUnique(Container to, ItemState item, Mark? mark = null)
    {
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(item);
        NeedMarks(mark);
        if (Refusal != ContainerStop.None) return false;
        ContainerStop stop = ContainerStop.None;
        if (!HasRoom(to, item, ref stop)) return Refuse(stop);
        Inventory.MaterializeUnique(item, to.Owner);
        Came(item.Entity, to);
        Count(item.Definition.Id, 1);
        if (mark is Mark its) markedItems[item.Entity] = its;
        return true;
    }

    /// <summary>
    /// Uses up a number of one kind of item where it is, from as many stacks as it takes. False, and the edit is refused,
    /// when the container holds fewer.
    /// </summary>
    public bool Use(Container from, ItemDefinitionId item, ulong quantity)
    {
        if (Refusal != ContainerStop.None) return false;
        bool keeps = false;
        foreach (InventoryStack stack in from.EmptyOrder(Inventory.View(from.Owner)).Where(stack => stack.Definition == item))
        {
            if (quantity == 0) break;
            if (!LetsGo(from, stack))
            {
                keeps = true;
                continue;
            }
            ulong used = Math.Min(quantity, stack.Quantity);
            UseUp(from, stack, used);
            quantity -= used;
        }
        return quantity == 0 || Refuse(keeps ? ContainerStop.Kept : ContainerStop.SourceShort);
    }

    /// <summary>
    /// Uses up some of one stack where it is, and nothing of any other. False, and the edit is refused, when it holds fewer
    /// or isn't there.
    /// </summary>
    public bool UseStack(Container from, InventoryStackId stack, ulong quantity)
    {
        if (Refusal != ContainerStop.None) return false;
        if (quantity == 0) return true;
        InventoryStack held = Inventory.View(from.Owner).Stacks.FirstOrDefault(held => held.Id == stack);
        if (held.Quantity < quantity) return Refuse(ContainerStop.SourceShort);
        if (!LetsGo(from, held)) return Refuse(ContainerStop.Kept);
        UseUp(from, held, quantity);
        return true;
    }

    /// <summary>
    /// Uses up one unique item where it is. The game destroys its entity once the edit is published. False, and the edit is
    /// refused, when it isn't there or has to stay.
    /// </summary>
    public bool UseUnique(Container from, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(from);
        if (Refusal != ContainerStop.None) return false;
        if (Inventory.View(from.Owner).UniqueItems.Where(held => held.Entity == item).ToArray() is not [UniqueInventoryItem its]) return Refuse(ContainerStop.SourceShort);
        if (!LetsGo(from, its)) return Refuse(ContainerStop.Kept);
        try
        {
            ComesOff(from, its);
            Inventory.DestroyUnique(item);
            Went(item, from, null);
            Count(its.Definition, -1);
        }
        catch (MechanicsException refusal) when (refusal.Reason == MechanicsRefusal.Equipped)
        {
            return Refuse(ContainerStop.Equipped);
        }
        if (marks is not null) markedItems[item] = Mark.None;
        return true;
    }

    /// <summary>
    /// From now on it is written down what becomes of an item (<see cref="Histories"/>), under a name that is given once and never
    /// again. False, and nothing is any different, when that name was given before or the item isn't there: so whatever a place has a second time,
    /// because it began anew, goes without.
    /// </summary>
    /// <param name="in">Where it is after what this edit has done so far.</param>
    /// <param name="item">Which.</param>
    /// <param name="name">What it goes by, such as "the smith's ring".</param>
    /// <param name="first">What the first line says. Left out, that it is followed.</param>
    public bool Follow(Container @in, EntityId item, string name, Cause? first = null)
    {
        if (!CanFollow(@in, name) || Inventory.View(@in.Owner).UniqueItems.All(held => held.Entity != item) || NameOf(item) is not null) return false;
        (itemNames ??= [])[item] = name;
        (begins ??= []).Add((name, @in, first ?? new(Became.Followed)));
        return true;
    }

    /// <summary>
    /// The same for one piece of a stack, which is a stack of its own from then on and never joins another. False too when there is no place for that.
    /// For a whole heap that belongs together one follows what it is in, which can't be done yet.
    /// </summary>
    /// <inheritdoc cref="Follow(Container, EntityId, string, Cause?)"/>
    public bool Follow(Container @in, InventoryStackId stack, string name, Cause? first = null)
    {
        if (!CanFollow(@in, name)) return false;
        InventoryView contents = Inventory.View(@in.Owner);
        InventoryStack held = contents.Stacks.FirstOrDefault(one => one.Id == stack);
        StackPlace place = new(@in.Owner, stack);
        if (held.Quantity == 0 || NameOf(place) is not null) return false;
        if (held.Quantity > 1)
        {
            if (@in.IsFull(contents.Stacks.Count, InPlaces(@in, contents))) return false;
            InventoryStackId? free = (@in.Slots ?? Container.NumberedStacks()).FirstOrDefault(id => contents.Stacks.All(one => one.Id != id) && !@in.IsLainOn(contents, id));
            if (free is null) return false;
            StackPlace apart = new(@in.Owner, free);
            (DetailsSource Source, Mark Mark) its = (Origin(place), MarkOf(place));
            Inventory.SplitFungible(@in.Owner, stack, free, 1);
            (made[apart], marked[apart]) = its;
            place = apart;
        }
        SetName(place, name);
        (begins ??= []).Add((name, @in, first ?? new(Became.Followed)));
        return true;
    }

    private bool CanFollow(Container @in, string name)
    {
        ArgumentNullException.ThrowIfNull(@in);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (histories is null) throw new InvalidOperationException("These containers keep no histories.");
        return Refusal == ContainerStop.None && histories.Of(name) is null && begins?.Exists(one => one.Name == name) != true;
    }

    /// <summary>
    /// What is followed has been made into something else in this edit, and that goes by its name from here on: a torch out of a heap that
    /// is lit, a sword that is forged anew. False when nobody follows it, or the new item isn't there.
    /// </summary>
    /// <param name="name">What it goes by, or null for what may not be followed at all.</param>
    /// <param name="in">Where the new item is.</param>
    /// <param name="item">The new item.</param>
    /// <param name="how">What the line says.</param>
    public bool Becomes(string? name, Container @in, EntityId item, Cause? how = null)
    {
        ArgumentNullException.ThrowIfNull(@in);
        if (Refusal != ContainerStop.None || name is null || histories?.Of(name) is not { IsOver: false } || Inventory.View(@in.Owner).UniqueItems.All(held => held.Entity != item)) return false;
        (itemNames ??= [])[item] = name;
        Container from = ways?.TryGetValue(name, out Way had) == true ? had.From : @in;
        (ways ??= [])[name] = new(from, @in, how ?? new(Became.MadeInto), IsMade: true);
        return true;
    }

    /// <summary>What something is followed as, by what this edit has done so far, or null.</summary>
    public string? NameOf(EntityId item) => histories is null ? null : itemNames?.TryGetValue(item, out string? name) == true ? name : histories.NameOf(item);

    /// <inheritdoc cref="NameOf(EntityId)"/>
    public string? NameOf(StackPlace stack) => histories is null ? null : names?.TryGetValue(stack, out string? name) == true ? name : histories.NameOf(stack);

    private void SetName(StackPlace stack, string? name)
    {
        if (name is not null || NameOf(stack) is not null) (names ??= [])[stack] = name;
    }

    /// <summary>However often it changes hands in this edit, it left the first and is with the last.</summary>
    private void Goes(string? name, Container from, Container? to)
    {
        if (name is null) return;
        Way had = (ways ??= []).GetValueOrDefault(name, new(from, to, null));
        ways[name] = had with { To = to, Cause = had.IsMade && to is not null ? had.Cause : Cause };
    }

    /// <summary>
    /// Destroys everything in a container. Returns the unique items that end with it, whose entities the game destroys
    /// once the edit is published.
    /// </summary>
    public IReadOnlyList<EntityId> Empty(Container container)
    {
        if (Refusal != ContainerStop.None) return [];
        InventoryView contents = Inventory.View(container.Owner);
        if (!contents.Stacks.All(stack => LetsGo(container, stack)) || !contents.UniqueItems.All(item => LetsGo(container, item)))
        {
            Refuse(ContainerStop.Kept);
            return [];
        }
        try
        {
            foreach (InventoryStack stack in contents.Stacks) UseUp(container, stack, stack.Quantity);
            foreach (UniqueInventoryItem item in contents.UniqueItems)
            {
                ComesOff(container, item);
                Inventory.DestroyUnique(item.Entity);
                Went(item.Entity, container, null);
                Count(item.Definition, -1);
                if (marks is not null) markedItems[item.Entity] = Mark.None;
            }
        }
        catch (MechanicsException refusal) when (refusal.Reason == MechanicsRefusal.Equipped)
        {
            Refuse(ContainerStop.Equipped);
            return [];
        }
        return [.. contents.UniqueItems.Select(item => item.Entity)];
    }

    /// <summary>
    /// Takes an empty container out of the store. False, and the edit is refused, when it still holds something:
    /// <see cref="Empty"/> it first if its contents should go with it.
    /// </summary>
    public bool Remove(Container container)
    {
        if (Refusal != ContainerStop.None) return false;
        InventoryView contents = Inventory.View(container.Owner);
        if (contents.Stacks.Count + contents.UniqueItems.Count > 0) return Refuse(ContainerStop.NotEmpty);
        Inventory.RetireOwner(container.Owner);
        return true;
    }

    /// <summary>
    /// Moves some of one stack to another place of the same container. Onto nothing it is a stack there, onto one that it can join
    /// as many go as fit, and with <paramref name="swaps"/> two whole stacks that can't join change places. What isn't let go of
    /// (<see cref="Container.LetsGo(InventoryStack)"/>) may be moved too: it stays in here. When nothing goes, the edit is refused.
    /// </summary>
    /// <param name="within">The container.</param>
    /// <param name="stack">What is moved.</param>
    /// <param name="onto">Where to.</param>
    /// <param name="quantity">How many.</param>
    /// <param name="swaps">Whether two whole stacks may change places.</param>
    /// <param name="joins">Whether it may join what lies there. Without that two whole stacks of the same change places like any others.</param>
    public ContainerMove Rearrange(Container within, InventoryStackId stack, InventoryStackId onto, ulong quantity, bool swaps = true, bool joins = true)
    {
        ArgumentNullException.ThrowIfNull(within);
        ArgumentNullException.ThrowIfNull(onto);
        ArgumentOutOfRangeException.ThrowIfZero(quantity);
        if (Refusal != ContainerStop.None) return new ContainerMove(quantity, 0, ContainerStop.EditRefused, [], []);

        EntityId owner = within.Owner;
        InventoryView contents = Inventory.View(owner);
        IReadOnlyList<InventoryStack> held = contents.Stacks;
        InventoryStack moving = held.FirstOrDefault(one => one.Id == stack), there = held.FirstOrDefault(one => one.Id == onto);
        if (moving.Quantity < quantity) return No(ContainerStop.SourceShort);
        if (stack == onto) return new ContainerMove(quantity, quantity, ContainerStop.None, [], []);
        if (within.Slots is not null && !within.Slots.Contains(onto) || within.IsLainOn(contents, onto)) return No(ContainerStop.Slots);

        StackPlace from = new(owner, stack), to = new(owner, onto);
        (DetailsSource Source, Mark Mark, string? Name) its = (Origin(from), MarkOf(from), NameOf(from)), other = (Origin(to), MarkOf(to), NameOf(to));
        ulong goes = quantity;
        try
        {
            if (there.Quantity == 0)
            {
                Shift(moving, onto, quantity);
                Arrive(to, its);
            }
            else if (joins && Joins() is > 0 and ulong fits)
            {
                goes = Math.Min(quantity, fits);
                if (goes == moving.Quantity) Inventory.MergeFungible(owner, stack, onto);
                else
                {
                    InventoryStackId between = Unused();
                    Inventory.SplitFungible(owner, stack, between, goes);
                    Inventory.MergeFungible(owner, between, onto);
                }
            }
            else if (swaps && quantity == moving.Quantity)
            {
                InventoryStackId between = Unused();
                Shift(moving, between, quantity);
                Shift(there, stack, there.Quantity);
                Shift(new InventoryStack(between, moving.Definition, quantity), onto, quantity);
                Gone(from);
                Gone(to);
                Arrive(to, its);
                Arrive(from, other);
                return new ContainerMove(quantity, quantity, ContainerStop.None, [new(moving.Definition, stack, onto, quantity), new(there.Definition, onto, stack, there.Quantity)], []);
            }
            else return No(ContainerStop.Slots);
        }
        catch (MechanicsException refusal) when (refusal.Reason == MechanicsRefusal.Capacity)
        {
            // A single item is put there anew, and the Engine doesn't take it again into what holds too much already.
            return No(ContainerStop.Limit);
        }
        if (goes == moving.Quantity) Gone(from);
        return new ContainerMove(quantity, goes, goes < quantity ? ContainerStop.Slots : ContainerStop.None, [new(moving.Definition, stack, onto, goes)], []);

        ulong Joins()
        {
            ItemDefinition item = definitions(moving.Definition);
            ulong most = Math.Min(StackLimit(within, item), item.MaximumQuantity);
            return there.Definition == moving.Definition && most > there.Quantity && its.Mark == other.Mark && its.Name is null && other.Name is null && CanJoin(its.Source, other.Source) ? most - there.Quantity : 0;
        }

        InventoryStackId Unused() => Container.NumberedStacks().First(id => held.All(one => one.Id != id));
        void Arrive(StackPlace place, (DetailsSource Source, Mark Mark, string? Name) arriving)
        {
            (made[place], marked[place]) = (arriving.Source, arriving.Mark);
            SetName(place, arriving.Name);
        }

        // The Engine splits and merges, and has no word for a whole stack that gets another id.
        void Shift(InventoryStack what, InventoryStackId id, ulong many)
        {
            if (many < what.Quantity) Inventory.SplitFungible(owner, what.Id, id, many);
            else if (many > 1)
            {
                Inventory.SplitFungible(owner, what.Id, id, many - 1);
                Inventory.MergeFungible(owner, what.Id, id);
            }
            else
            {
                Inventory.Consume(owner, what.Id, 1);
                Inventory.Grant(owner, definitions(what.Definition), id, 1);
            }
        }

        ContainerMove No(ContainerStop why)
        {
            Refuse(why);
            return new ContainerMove(quantity, 0, why, [], []);
        }
    }

    /// <summary>
    /// Takes some of a stack out of its container without putting it anywhere yet, so that several containers can give before any
    /// of them gets. Null, and the edit is refused, when it isn't there or has to stay.
    /// </summary>
    internal Lifted? Lift(Container from, InventoryStackId stack, ulong quantity)
    {
        StackPlace place = new(from.Owner, stack);
        (DetailsSource Details, Mark Mark, string? Name) its = (Origin(place), MarkOf(place), NameOf(place));
        InventoryStack held = Inventory.View(from.Owner).Stacks.FirstOrDefault(held => held.Id == stack);
        return UseStack(from, stack, quantity) ? new Lifted(held, null, quantity, its.Details, its.Mark, its.Name) : null;
    }

    /// <inheritdoc cref="Lift(Container, InventoryStackId, ulong)"/>
    internal Lifted? Lift(Container from, EntityId item)
    {
        if (Refusal != ContainerStop.None) return null;
        Mark mark = MarkOf(item);
        _ = Inventory.TryGetItem(item, out ItemState? state);
        return UseUnique(from, item) ? new Lifted(default, state, 1, default, mark) : null;
    }

    /// <summary>Puts as many as fit of what was taken out into a container, and says how many those were and in which stacks.</summary>
    internal ulong SetDown(Container to, in Lifted lifted, ulong quantity, Mark mark, InventoryStackId? onto, List<InventoryStack> stacks, ref ContainerStop stop)
    {
        if (lifted.One is ItemState one)
        {
            if (!HasRoom(to, one, ref stop)) return 0;
            Inventory.MaterializeUnique(one, to.Owner);
            Came(one.Entity, to);
            Count(one.Definition.Id, 1);
            if (marks is not null) markedItems[one.Entity] = mark;
            return 1;
        }
        ItemDefinition item = definitions(lifted.Stack.Definition);
        ulong put = Place(to, lifted.Stack, quantity, lifted.Details, mark, lifted.Name, onto, (id, amount) =>
        {
            stacks.Add(new InventoryStack(id, item.Id, amount));
            Count(item.Id, (long)amount);
            return Inventory.Grant(to.Owner, item, id, amount).AfterQuantity;
        }, ref stop);
        if (put > 0) Goes(lifted.Name, to, to);
        return put;
    }

    /// <summary>
    /// Whether a container holds no more than it may of anything, however it came to that in this edit. What is too much already
    /// may stay, as long as it doesn't get any more. The edit is refused when it isn't so.
    /// </summary>
    internal bool IsWithin(Container container)
    {
        if (Refusal != ContainerStop.None) return false;
        foreach (CapacityUsage usage in Inventory.View(container.Owner).Capacity)
            if (usage.Used > (Limit(container, usage.Metric) ?? ulong.MaxValue) && usage.Used > Before(container, usage.Metric)) return Refuse(ContainerStop.Limit);
        return true;
    }

    /// <summary>
    /// How many a container still has of a stack that was there before this edit, or 1 while it has a unique item. When all of a
    /// stack has left, something else may have arrived since under the same name.
    /// </summary>
    internal ulong Holds(Container container, InventoryStackId? stack, EntityId? item)
    {
        if (stack is not null && gone.Contains(new StackPlace(container.Owner, stack))) return 0;
        InventoryView contents = Inventory.View(container.Owner);
        return item is EntityId one ? contents.UniqueItems.Any(held => held.Entity == one) ? 1ul : 0 : contents.Stacks.FirstOrDefault(held => held.Id == stack).Quantity;
    }

    /// <summary>Makes every part happen. False, and nothing changes, when any part was refused.</summary>
    /// <exception cref="MechanicsException">The store was changed directly after this edit began. Nothing changes.</exception>
    public bool Publish()
    {
        if (Refusal != ContainerStop.None)
        {
            Inventory.Cancel();
            return false;
        }
        // Reading the edit's revision throws if it was published or dropped. With that and an unchanged store, publishing
        // can't fail, so the details may go first: a details class that refuses then leaves the items where they are.
        _ = Inventory.Revision;
        if (store.Revision == startedAt)
        {
            details?.Carry([.. made.Select(stack => (stack.Value, stack.Key))], gone);
            if (marks is not null)
            {
                foreach (StackPlace stack in gone) marks.Set(stack, Mark.None);
                foreach ((StackPlace stack, Mark mark) in marked) marks.Set(stack, mark);
                foreach ((EntityId item, Mark mark) in markedItems) marks.Set(item, mark);
            }
        }
        Inventory.Publish();
        if (change is not null) tally!.Count(change);
        if (follows.Count > 0)
            foreach ((EntityId item, (Container from, Container? to)) in went)
                if (from.Owner != to?.Owner) foreach (IFollowsItems one in follows) one.Left(item, from, to);
        Tell();
        return true;
    }

    /// <summary>The histories hear what has become of whatever is followed, now that it has.</summary>
    private void Tell()
    {
        if (begins is null && names is null && ways is null) return;
        if (begins is not null) foreach ((string name, Container @in, Cause cause) in begins) histories!.Begin(name, @in, cause);
        foreach ((string name, Way way) in ways ?? [])
            if (way.IsMade || way.From.Owner != way.To?.Owner) histories!.Went(name, way.To, way.Cause);
        // Two that have changed places are taken from both before either is put down.
        foreach (string? name in names?.Values.ToArray() ?? []) if (name is not null) histories!.Unname(name);
        foreach ((StackPlace stack, string? name) in names ?? []) if (name is not null && histories!.Of(name)?.IsOver == false) histories.Name(name, null, stack);
        foreach ((EntityId item, string name) in itemNames ?? []) if (histories!.Of(name)?.IsOver == false) histories.Name(name, item, default);
    }

    public void Dispose() => Inventory.Dispose();

    /// <summary>Moves what the source offers, up to a number wanted, or all of it when that is null.</summary>
    private ContainerMove Move(Container from, Container to, ulong? wanted, Func<InventoryView, IEnumerable<InventoryStack>> offeredStacks,
        Func<InventoryView, IEnumerable<UniqueInventoryItem>> offeredItems, InventoryStackId? onto, WhenFull whenFull, Mark? mark)
    {
        if (from.Owner == to.Owner) throw new ArgumentException("A move needs two containers. Within one, use Rearrange.", nameof(to));
        if (Refusal != ContainerStop.None) return new ContainerMove(wanted ?? 0, 0, ContainerStop.EditRefused, [], []);

        InventoryView offered = Inventory.View(from.Owner);
        InventoryStack[] stacks = [.. offeredStacks(offered)];
        UniqueInventoryItem[] items = [.. offeredItems(offered)];
        ulong left = wanted ??= stacks.Aggregate((ulong)items.Length, (total, stack) => checked(total + stack.Quantity));
        List<StackMove> movedStacks = [];
        List<UniqueInventoryItem> movedItems = [];
        ContainerStop stop = ContainerStop.None;
        try
        {
            foreach (InventoryStack stack in stacks)
            {
                if (left == 0) break;
                if (!LetsGo(from, stack))
                {
                    Note(ref stop, ContainerStop.Kept);
                    continue;
                }
                StackPlace source = new(from.Owner, stack.Id);
                string? name = NameOf(source);
                ulong put = Place(to, stack, Math.Min(left, stack.Quantity), Origin(source), mark ?? MarkOf(source), name, onto, (id, amount) =>
                {
                    InventoryTransferReceipt receipt = Inventory.TransferFungible(from.Owner, to.Owner, stack.Id, id, amount);
                    movedStacks.Add(new StackMove(stack.Definition, stack.Id, id, amount));
                    if (receipt.FromAfter == 0) Gone(source);
                    return receipt.ToAfter;
                }, ref stop);
                left -= put;
                if (put > 0) Goes(name, from, to);
            }
            foreach (UniqueInventoryItem item in items)
            {
                if (!LetsGo(from, item))
                {
                    Note(ref stop, ContainerStop.Kept);
                    continue;
                }
                if (!Place(from, to, item, ref stop)) continue;
                movedItems.Add(item);
                left--;
            }
        }
        catch (MechanicsException refusal) when (refusal.Reason == MechanicsRefusal.Equipped)
        {
            // The Engine has dropped the edit, so this can't be left behind like something that doesn't fit.
            Refuse(ContainerStop.Equipped);
            return new ContainerMove(wanted.Value, 0, ContainerStop.Equipped, [], []);
        }

        if (left > 0 && stop == ContainerStop.None) stop = ContainerStop.SourceShort;
        if (left == 0) stop = ContainerStop.None;
        if (left > 0 && whenFull == WhenFull.RefuseAll)
        {
            Refuse(stop);
            return new ContainerMove(wanted.Value, 0, stop, [], []);
        }
        return new ContainerMove(wanted.Value, wanted.Value - left, stop, movedStacks, movedItems);
    }

    /// <summary>
    /// Puts as much of a stack as fits into a container, and returns how much that was. <paramref name="put"/> puts a number
    /// into one of the container's stacks, and returns how many that then holds.
    /// </summary>
    private ulong Place(Container to, InventoryStack stack, ulong quantity, DetailsSource source, Mark mark, string? name, InventoryStackId? onto,
        Func<InventoryStackId, ulong, ulong> put, ref ContainerStop stop)
    {
        ItemDefinition item = definitions(stack.Definition);
        ulong stackLimit = Math.Min(StackLimit(to, item), item.MaximumQuantity);
        if (stackLimit == 0 || !Takes(to, item))
        {
            Note(ref stop, ContainerStop.NotTaken);
            return 0;
        }

        InventoryView contents = Inventory.View(to.Owner);
        ulong fits = Math.Min(quantity, Room(to, contents, item.CapacityCosts)), left = fits;
        if (fits < quantity) Note(ref stop, ContainerStop.Limit);
        if (left == 0) return 0;

        Dictionary<InventoryStackId, InventoryStack> held = contents.Stacks.ToDictionary(there => there.Id);
        foreach (InventoryStackId id in onto is null ? to.FillOrder(contents, stack) : [onto])
        {
            StackPlace target = new(to.Owner, id);
            if (to.Slots is not null && !to.Slots.Contains(id)) continue;
            bool joins = held.TryGetValue(id, out InventoryStack there);
            if (!joins && (to.IsFull(held.Count, InPlaces(to, contents)) || to.IsLainOn(contents, id))) continue;
            if (joins && (there.Definition != stack.Definition || there.Quantity >= stackLimit || mark != MarkOf(target) || name is not null || NameOf(target) is not null || !CanJoin(source, Origin(target)))) continue;

            ulong amount = Math.Min(left, stackLimit - there.Quantity);
            held[id] = new InventoryStack(id, stack.Definition, put(id, amount));
            if (!joins) (made[target], marked[target]) = (source, mark);
            SetName(target, name);
            left -= amount;
            if (left == 0) break;
        }
        if (left > 0) Note(ref stop, ContainerStop.Slots);
        return fits - left;
    }

    private bool Place(Container from, Container to, UniqueInventoryItem item, ref ContainerStop stop)
    {
        // The edit knows what the item weighs now, also when it was added or given another weight in this same edit.
        _ = Inventory.TryGetItem(item.Entity, out ItemState? state);
        if (!HasRoom(to, state!, ref stop)) return false;
        ComesOff(from, item);
        Inventory.TransferUnique(item.Entity, from.Owner, to.Owner);
        Went(item.Entity, from, to);
        return true;
    }

    /// <summary>What is worn comes off as it leaves, where the container says so. The Engine refuses it otherwise.</summary>
    private void ComesOff(Container from, in UniqueInventoryItem item)
    {
        if (from.WearsApart && IsWorn(from, item.Entity)) TakeOff(from, item.Entity);
    }

    /// <summary>Whether somebody wears it, as it is after what this edit has done so far.</summary>
    internal bool IsWorn(Container of, EntityId item) => worn.TryGetValue(item, out bool now) ? now : store.TryGetEquipment(of.Owner, out EquipmentState? had) && had!.ContainsItem(item);

    /// <summary>
    /// Somebody wears it from now on in these places. They are free, it is in the container already, and whoever's that is wears
    /// things (<see cref="ItemContainers.Wears"/>). <see cref="Handling.Wearing"/> sees to all that.
    /// </summary>
    internal void PutOn(Container of, EntityId item, IEnumerable<EquipmentSlotDefinition> places)
    {
        Inventory.Equip(of.Owner, item, places);
        worn[item] = true;
    }

    /// <summary>Somebody doesn't wear it any more. It is still in the container.</summary>
    internal void TakeOff(Container of, EntityId item)
    {
        Inventory.Unequip(of.Owner, item);
        worn[item] = false;
    }

    /// <summary>The same as <see cref="AddUnique"/> for what is worn at once, and so needs no place.</summary>
    internal bool AddWorn(Container to, ItemState item, IEnumerable<EquipmentSlotDefinition> places, Mark mark)
    {
        ContainerStop stop = ContainerStop.None;
        if (Refusal != ContainerStop.None) return false;
        if (!HasRoom(to, item, ref stop, apart: to.WearsApart)) return Refuse(stop);
        Inventory.MaterializeUnique(item, to.Owner);
        Came(item.Entity, to);
        Count(item.Definition.Id, 1);
        if (marks is not null) markedItems[item.Entity] = mark;
        PutOn(to, item.Entity, places);
        return true;
    }

    /// <summary>How many of the unique items need a place, where things lie in places.</summary>
    private int InPlaces(Container container, InventoryView contents)
    {
        if (!container.WearsApart) return contents.UniqueItems.Count;
        int many = 0;
        foreach (UniqueInventoryItem item in contents.UniqueItems) if (!IsWorn(container, item.Entity)) many++;
        return many;
    }

    /// <summary>However often it changes hands in this edit, it left the first and is with the last.</summary>
    private void Went(EntityId item, Container from, Container? to)
    {
        went[item] = (went.TryGetValue(item, out (Container From, Container?) had) ? had.From : from, to);
        Goes(NameOf(item), from, to);
    }

    private void Came(EntityId item, Container to)
    {
        if (!went.TryGetValue(item, out (Container From, Container?) had)) return;
        went[item] = (had.From, to);
        Goes(NameOf(item), to, to);
    }

    /// <summary>Whether a unique item goes into a container, whatever way it comes.</summary>
    private bool HasRoom(Container to, ItemState item, ref ContainerStop stop, bool apart = false)
    {
        InventoryView contents = Inventory.View(to.Owner);
        ContainerStop why = !Takes(to, item.Definition) ? ContainerStop.NotTaken
            : Room(to, contents, item.CapacityCosts) == 0 ? ContainerStop.Limit
            : !apart && to.IsFull(contents.Stacks.Count, InPlaces(to, contents)) ? ContainerStop.Slots : ContainerStop.None;
        if (why != ContainerStop.None) Note(ref stop, why);
        return why == ContainerStop.None;
    }

    /// <summary>
    /// How many items with these costs fit under every limit on them, the game's and the Engine's. What held too much before this
    /// edit and has given something in it may get as much again: whoever is overloaded can always swap for something lighter.
    /// </summary>
    private ulong Room(Container to, InventoryView contents, IReadOnlyList<ItemCapacityCost> costs)
    {
        ulong room = ulong.MaxValue;
        foreach (IGrouping<CapacityMetricId, ItemCapacityCost> cost in costs.GroupBy(cost => cost.Metric))
        {
            CapacityUsage usage = contents.Capacity.FirstOrDefault(used => used.Metric == cost.Key);
            ulong most = Limit(to, cost.Key) ?? ulong.MaxValue;
            if (most < ulong.MaxValue) most = Math.Max(most, Before(to, cost.Key));
            ulong limit = Math.Min(usage.Maximum ?? ulong.MaxValue, most);
            ulong each = cost.Aggregate(0UL, (total, part) => checked(total + part.Units));
            room = Math.Min(room, limit > usage.Used ? (limit - usage.Used) / each : 0);
        }
        return room;
    }

    /// <summary>How much of a measure a container held before this edit.</summary>
    private ulong Before(Container container, CapacityMetricId measure)
    {
        if (!before.TryGetValue(container.Owner, out IReadOnlyList<CapacityUsage>? held)) before.Add(container.Owner, held = store.View(container.Owner).Capacity);
        for (int i = 0; i < held.Count; i++) if (held[i].Metric == measure) return held[i].Used;
        return 0;
    }

    private bool Takes(Container to, ItemDefinition item) => Answer(new(to) { Item = item, Asked = Question.Takes }, to.Takes(item) ? 1ul : 0) == 1;
    private ulong StackLimit(Container to, ItemDefinition item) => Answer(new(to) { Item = item, Asked = Question.StackLimit }, to.StackLimit(item))!.Value;
    private ulong? Limit(Container to, CapacityMetricId measure) => Answer(new(to) { Measure = measure, Asked = Question.Limit }, to.Limit(measure));
    internal bool LetsGo(Container from, InventoryStack stack) => Answer(new(from) { Stack = stack, Asked = Question.LetsGoStack }, from.LetsGo(stack) ? 1ul : 0) == 1;
    internal bool LetsGo(Container from, UniqueInventoryItem item) => Answer(new(from) { One = item, Asked = Question.LetsGoOne }, from.LetsGo(item) ? 1ul : 0) == 1;

    private ulong? Answer(in Answered asked, ulong? answer)
    {
        Answers?.Add(asked with { Answer = answer });
        return answer;
    }

    private void UseUp(Container from, in InventoryStack stack, ulong quantity)
    {
        StackPlace place = new(from.Owner, stack.Id);
        Goes(NameOf(place), from, null);
        if (Inventory.Consume(from.Owner, stack.Id, quantity).AfterQuantity == 0) Gone(place);
        Count(stack.Definition, -(long)quantity);
    }

    private void Count(ItemDefinitionId item, long many)
    {
        if (change is not null) change[item] = checked(change.GetValueOrDefault(item) + many);
    }

    private bool CanJoin(DetailsSource moving, DetailsSource onto) => details is null || details.CanJoin(moving, onto);

    /// <summary>Where the details come from that a stack has now.</summary>
    private DetailsSource Origin(StackPlace stack) => made.TryGetValue(stack, out DetailsSource source) ? source : stack;

    /// <summary>Whose a stack is as this edit has it now.</summary>
    private Mark MarkOf(StackPlace stack) => marked.TryGetValue(stack, out Mark mark) ? mark : marks?.Of(stack) ?? Mark.None;
    private Mark MarkOf(EntityId item) => markedItems.TryGetValue(item, out Mark mark) ? mark : marks?.Of(item) ?? Mark.None;

    private void Gone(StackPlace stack)
    {
        made.Remove(stack);
        marked.Remove(stack);
        SetName(stack, null);
        gone.Add(stack);
    }

    private void NeedMarks(Mark? mark)
    {
        if (mark is not null && marks is null) throw new ArgumentException("These containers keep no marks.", nameof(mark));
    }

    private bool Refuse(ContainerStop why)
    {
        if (Refusal == ContainerStop.None) Refusal = why;
        return false;
    }

    private static void Note(ref ContainerStop stop, ContainerStop why)
    {
        if (stop == ContainerStop.None) stop = why;
    }
}
