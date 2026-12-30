using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>What a game decides about what people wear and hold in their hands.</summary>
public interface IWearRules
{
    /// <summary>
    /// The places somebody has for it, such as head, body, right hand and left hand, and what goes in each. Of several that would do, the
    /// first free one is taken, and else the first.
    /// </summary>
    IReadOnlyList<EquipmentSlotDefinition> PlacesOf(ActorId who);

    /// <summary>Why somebody can't wear a thing that would go somewhere, in a sentence, or null when they can: "It is much too small for you."</summary>
    string? WhyNot(ActorId who, in Lot lot) => null;

    /// <summary>Why they can't take it off, or null when they can: "The ring doesn't come off." What breaks comes off all the same.</summary>
    string? WhyNotOff(ActorId who, in Lot lot) => null;

    /// <summary>Makes a new single thing, for one of a pile that becomes one when it is lit (<see cref="KindOfLight.Becomes"/>).</summary>
    ItemState Make(ItemDefinitionId item) => throw new NotSupportedException($"This game doesn't say how to make '{item.Value}'.");
}

/// <summary>Something that somebody wears, and where.</summary>
/// <param name="Place">In which place. What takes two is there twice.</param>
/// <param name="Lot">What it is.</param>
public readonly record struct Worn(EquipmentSlotId Place, Lot Lot);

/// <summary>What one thing somebody wears adds to a sum.</summary>
public readonly record struct WornPart(Lot Lot, decimal Amount);

/// <summary>What all that somebody wears does for them in one respect, and what that is made of. The parts add up to it exactly.</summary>
public sealed record WornSum(decimal Total, IReadOnlyList<WornPart> Parts);

/// <summary>
/// What people wear and hold in their hands: coats, helmets, swords, lanterns. Everybody does it in the same way, the player like a guard.
/// <para>It is the Engine's own worn places underneath, and a thing that is worn is still in the pack: it weighs what it weighs, is
/// saved with it, and goes with it when they die. For a pack whose worn things take no place in it and come off as they are sold or
/// taken off a body, say <see cref="Container.WearsApart"/>.</para>
/// <para>A thing goes in its place and what was there goes into the pack, in one edit. If there is no room for that, nothing changes.</para>
/// </summary>
/// <param name="contents">What everybody carries.</param>
/// <param name="rules">What the game decides.</param>
public sealed class Wearing(Contents contents, IWearRules rules)
{
    private readonly Dictionary<EntityId, Worn[]> known = [];
    private ulong knownAt = ulong.MaxValue;

    /// <summary>How worn everything is, in a game where things wear out. What is broken can't be put on.</summary>
    public WearsOut? Wear { get; init; }

    /// <summary>The lights, in a game that has any. What is put away goes out, and so does what breaks.</summary>
    public Lights? Lights { get; init; }

    /// <summary>What is said when something can't be worn.</summary>
    public string IsNotWorn { get; init; } = "That can't be worn.";
    public string IsWornAlready { get; init; } = "You are wearing it already.";
    public string IsOff { get; init; } = "You aren't wearing it.";
    public string IsBroken { get; init; } = "It is broken.";
    public string IsBurntOut { get; init; } = "It has nothing left to burn.";
    public string IsLitAlready { get; init; } = "It is lit already.";

    /// <summary>All that somebody wears, by its places in the order of their names. It is worked out again only when something in any container has moved.</summary>
    public IReadOnlyList<Worn> Of(HoldsThings pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        InventoryStore store = contents.Containers.Store;
        if (store.Revision != knownAt)
        {
            known.Clear();
            knownAt = store.Revision;
        }
        EntityId owner = pack.Container.Owner;
        return known.TryGetValue(owner, out Worn[]? all) ? all : known[owner] = store.TryGetEquipment(owner, out EquipmentState? its) ? All(pack, its!) : [];
    }

    private static Worn[] All(HoldsThings pack, EquipmentState its) => [.. its.Assignments.Select(one => new Worn(one.Slot, pack.Lots.First(lot => lot.Unique == one.Item)))];

    /// <summary>What somebody has in one place, or null for nothing.</summary>
    public Lot? In(HoldsThings pack, EquipmentSlotId place)
    {
        IReadOnlyList<Worn> all = Of(pack);
        for (int i = 0; i < all.Count; i++) if (all[i].Place == place) return all[i].Lot;
        return null;
    }

    /// <summary>Whether whoever has it wears it.</summary>
    public bool IsWorn(in Lot lot) => lot.Unique is EntityId item && contents.Containers.IsWorn(lot.In, item);

    /// <summary>What all that somebody wears does for them in one respect, such as how well it protects them or how much more they can carry in it, thing by thing.</summary>
    /// <param name="pack">Who.</param>
    /// <param name="does">What one thing does in that respect, by the game's rules, or 0 for nothing.</param>
    public WornSum Sum(HoldsThings pack, Func<Lot, decimal> does)
    {
        ArgumentNullException.ThrowIfNull(does);
        List<WornPart> parts = [];
        IReadOnlyList<Worn> all = Of(pack);
        for (int i = 0; i < all.Count; i++)
            if (IsFirst(all, i) && does(all[i].Lot) is not 0 and decimal amount) parts.Add(new(all[i].Lot, amount));
        return new(parts.Sum(part => part.Amount), parts);
    }

    /// <summary>The same without its parts, which makes nothing new, for whatever is asked at every blow and every step.</summary>
    public decimal Total(HoldsThings pack, Func<Lot, decimal> does)
    {
        ArgumentNullException.ThrowIfNull(does);
        decimal sum = 0;
        IReadOnlyList<Worn> all = Of(pack);
        for (int i = 0; i < all.Count; i++) if (IsFirst(all, i)) sum += does(all[i].Lot);
        return sum;
    }

    // What takes two places does what it does once.
    private static bool IsFirst(IReadOnlyList<Worn> all, int at)
    {
        for (int i = 0; i < at; i++) if (all[i].Lot.Unique == all[at].Lot.Unique) return false;
        return true;
    }

    /// <summary>Whether something of theirs belongs in one of somebody's places, whatever is there now and whoever forbids it. One of a pile that becomes something else once it is lit goes where that does.</summary>
    public bool Goes(in Lot lot, EquipmentSlotId place)
    {
        if (lot.Its?.Person is not ActorId who) return false;
        ItemDefinition item = contents.Containers.Define(lot.Unique is null && Lights?.KindOf(lot.Item)?.Becomes is ItemDefinitionId lit ? lit : lot.Item);
        if (item.Equipment is null) return false;
        IReadOnlyList<EquipmentSlotDefinition> places = rules.PlacesOf(who);
        for (int i = 0; i < places.Count; i++) if (places[i].Id == place) return Takes(places[i], item);
        return false;
    }

    private static bool Takes(EquipmentSlotDefinition its, ItemDefinition item) => its.AllowedClassifications.Count == 0 || its.AllowedClassifications.Any(item.Classifications.Contains);

    // Putting on and taking off.

    /// <summary>Why somebody couldn't put on something of their own, or null when they could. Nothing changes by it.</summary>
    /// <param name="lot">What, out of somebody's pack.</param>
    /// <param name="place">Where, or null for wherever it goes.</param>
    public Refused? WhyNot(in Lot lot, EquipmentSlotId? place = null) => WhyNot(lot, lot.Item, place, out _, out _);

    /// <summary>Somebody puts on something of their own, and what was there goes into their pack, where the new one lay if it lay in a place. Null when that is done, or else why not, and then nothing has changed.</summary>
    /// <inheritdoc cref="WhyNot(in Lot, EquipmentSlotId?)"/>
    public Refused? PutOn(in Lot lot, EquipmentSlotId? place = null) => lot.Unique is null ? No(IsNotWorn) : PutOn(lot, null, place);

    private Refused? PutOn(in Lot lot, ItemState? made, EquipmentSlotId? place)
    {
        if (WhyNot(lot, made?.Definition.Id ?? lot.Item, place, out List<EquipmentSlotDefinition> goes, out List<Lot> off) is Refused why) return why;
        HoldsThings pack = lot.Its!;
        Container container = pack.Container;
        contents.Containers.Wears(container.Owner);
        // The place that is free afterwards: that of a single thing, or of the last of a pile. What lay behind the slots of a full pack had none.
        int leaves = off.Count > 0 && container.WearsApart && pack.Layout is not null && (made is null || lot.Count == 1) ? pack.PlaceOf(lot) : -1;
        if (container.Slots is { } slots && leaves >= slots.Count) leaves = -1;
        // Of two things that make room for one it is the one from the place that was meant.
        Lot changes = leaves < 0 ? default : In(pack, place ?? goes[0].Id) ?? off[0];
        using (ContainerEdit edit = contents.Containers.Edit())
        {
            foreach (Lot one in off) edit.TakeOff(container, one.Unique!.Value);
            string? name = lot.Stack is null ? null : edit.NameOf(new StackPlace(container.Owner, lot.Stack));
            if (made is null) edit.PutOn(container, lot.Unique!.Value, goes);
            else if (edit.UseStack(container, lot.Stack!, 1)) {
                if (edit.AddWorn(container, made, goes, pack.MarkOf(lot))) edit.Becomes(name, container, made.Entity, new(Became.MadeInto, pack.Person));
            }
            ContainerStop stop = edit.Refusal;
            if (!edit.Publish()) return new(stop, null, new(null, pack.Person));
        }
        foreach (Lot one in off) Lights?.PutOut(one.Unique!.Value);
        // Its place is free from now on, also for what comes before anybody looks into the pack.
        if (made is null && container.WearsApart) pack.Layout?.Forget(lot);
        // That may be a place which the container fills last (Container.FillOrder). Something lay there before too.
        if (leaves >= 0) pack.Layout!.Put(null, changes.Unique, leaves);
        pack.Touch();
        return null;
    }

    private Refused? WhyNot(in Lot lot, ItemDefinitionId kind, EquipmentSlotId? place, out List<EquipmentSlotDefinition> goes, out List<Lot> off)
    {
        (goes, off) = ([], []);
        if (lot.Its is not { Person: ActorId who } pack || contents.Containers.Define(kind) is not { Equipment: ItemEquipmentPolicy policy } item) return No(IsNotWorn);
        if (IsWorn(lot)) return No(IsWornAlready);
        if (lot.Unique is EntityId one && Wear?.IsBroken(one, lot.Item) == true) return No(IsBroken);
        if (rules.WhyNot(who, lot) is string why) return No(why);

        IReadOnlyList<Worn> worn = Of(pack);
        // Of some things nobody wears two, wherever those would go.
        if (policy.ExclusiveGroup is not null) foreach (Worn other in worn) if (contents.Containers.Define(other.Lot.Item).Equipment?.ExclusiveGroup == policy.ExclusiveGroup) Add(off, other.Lot);
        EquipmentSlotDefinition[] would = [.. rules.PlacesOf(who).Where(its => (place is null || policy.RequiredSlots > 1 || its.Id == place) && Takes(its, item))];
        if (would.Length < policy.RequiredSlots || place is EquipmentSlotId meant && !would.Any(its => its.Id == meant)) return No(IsNotWorn);
        List<Lot> comes = off;
        goes.AddRange(would.OrderBy(its => its.Id == place ? 0 : There(its) is null ? 1 : 2).Take(policy.RequiredSlots));
        foreach (EquipmentSlotDefinition its in goes) if (There(its) is Lot had) Add(off, had);
        foreach (Lot had in off) if (rules.WhyNotOff(who, had) is string stays) return No(stays);
        // What is put on leaves its place, and so does the last of a pile.
        return HasRoom(pack, off.Count - (lot.Unique is not null || lot.Count == 1 ? 1 : 0)) ? null : Full(who);

        Lot? There(EquipmentSlotDefinition its)
        {
            foreach (Worn other in worn) if (other.Place == its.Id && !comes.Exists(had => had.Unique == other.Lot.Unique)) return other.Lot;
            return null;
        }

        static void Add(List<Lot> all, Lot had)
        {
            if (!all.Exists(other => other.Unique == had.Unique)) all.Add(had);
        }
    }

    /// <summary>Why somebody couldn't take something off, or null when they could.</summary>
    public Refused? WhyNotOff(in Lot lot) => lot.Its is not { Person: ActorId who } pack || !IsWorn(lot) ? No(IsOff) : rules.WhyNotOff(who, lot) is string why ? No(why) : HasRoom(pack, 1) ? null : Full(who);

    /// <summary>Somebody takes something off, into their pack. A light goes out by it. Null when that is done, or else why not.</summary>
    public Refused? TakeOff(in Lot lot)
    {
        if (WhyNotOff(lot) is Refused why) return why;
        ComesOff(lot);
        return null;
    }

    private void ComesOff(in Lot lot)
    {
        // Whatever lies in the pack has its place before this comes to it, also when nobody has looked in yet.
        _ = lot.Its!.Places;
        using (ContainerEdit edit = contents.Containers.Edit())
        {
            edit.TakeOff(lot.Its.Container, lot.Unique!.Value);
            edit.Publish();
        }
        Lights?.PutOut(lot.Unique.Value);
        lot.Its.Touch();
    }

    /// <summary>
    /// Somebody has used a single thing, whether they wear it or not: they struck with it, or were struck where it is. When it breaks by that it
    /// comes off, once, and is in their pack even if that is full. A light goes out.
    /// </summary>
    /// <param name="lot">Which.</param>
    /// <param name="by">How much that costs, by the game's rules.</param>
    public Wore Use(in Lot lot, ulong by)
    {
        if (lot.Unique is not EntityId item || Wear is null) return Wore.Nothing;
        Wore how = Wear.Use(item, lot.Item, by);
        if (how != Wore.Nothing) lot.Its!.Touch();
        if (how != Wore.Broke) return how;
        if (contents.Containers.Histories is Histories histories && histories.NameOf(item) is string name) histories.Tells(name, new(Became.WornOut, lot.Its!.Person));
        if (IsWorn(lot)) ComesOff(lot);
        else Lights?.PutOut(item);
        return how;
    }

    // Lights.

    /// <summary>Why somebody couldn't light something of their own, or null when they could.</summary>
    /// <param name="lot">What, out of somebody's pack.</param>
    /// <param name="place">In which hand, or null for whichever it goes in. What is worn already stays where it is.</param>
    public Refused? WhyNotLight(in Lot lot, EquipmentSlotId? place = null)
    {
        if (Lights?.KindOf(lot.Item) is not KindOfLight kind) return No(IsNotWorn);
        if (lot.Unique is EntityId item)
        {
            if (Lights.IsLit(item)) return No(IsLitAlready);
            if (Wear?.IsBroken(item, lot.Item) == true) return No(IsBroken);
        }
        if (Lights.Left(lot) <= 0) return No(IsBurntOut);
        ItemDefinitionId lit = kind.Becomes ?? lot.Item;
        return IsWorn(lot) || contents.Containers.Define(lit).Equipment is null && lot.Unique is not null ? null : WhyNot(lot, lit, place, out _, out _);
    }

    /// <summary>
    /// Somebody takes a light in their hand and lights it. One out of a pile is a thing of its own from then on. Null when it burns,
    /// or else why not, and then nothing has changed.
    /// </summary>
    /// <inheritdoc cref="WhyNotLight"/>
    public Refused? Light(in Lot lot, EquipmentSlotId? place = null)
    {
        if (WhyNotLight(lot, place) is Refused why) return why;
        Lot burns = lot;
        if (lot.Unique is null)
        {
            ItemState made = rules.Make(Lights!.KindOf(lot.Item)!.Becomes ?? throw new InvalidOperationException($"What '{lot.Item.Value}' is once it is lit has to be said, because it lies in piles."));
            if (PutOn(lot, made, place) is Refused not)
            {
                contents.Rules.Gone([made.Entity]);
                return not;
            }
            burns = lot.Its!.Lots.First(one => one.Unique == made.Entity);
        }
        else if (!IsWorn(lot) && contents.Containers.Define(lot.Item).Equipment is not null && PutOn(lot, null, place) is Refused not) return not;
        Lights!.Light(burns);
        lot.Its!.Touch();
        return null;
    }

    private static bool HasRoom(HoldsThings pack, int more)
    {
        if (more <= 0 || pack is not { Layout: not null, Container: { WearsApart: true, Slots: { } slots } }) return true;
        int taken = 0;
        foreach (Lot lot in pack.Lots) if (!pack.IsApart(lot)) taken++;
        return taken + more <= slots.Count;
    }

    private static Refused No(string why) => new(ContainerStop.NotTaken, Said: why);
    private static Refused Full(ActorId who) => new(ContainerStop.Slots, null, new(null, who));
}
