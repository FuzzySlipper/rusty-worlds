using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>
/// Does a <see cref="Deal"/>: opens whatever takes part, wherever it is, has everything leave and then arrive in one edit, and
/// puts away again what isn't here.
/// </summary>
internal sealed class Dealing(Contents contents, Things things, Ledger ledger, Roster roster, ItemContainers containers)
{
    /// <summary>What came of trying a deal, and all that it depended on besides the store.</summary>
    internal sealed class Trial
    {
        internal (ulong, ulong) At;
        internal Refused? Why;
        internal readonly List<Answered> Answers = [];
        internal readonly List<Marked> Marks = [];
        internal readonly List<(HoldsThings Its, int Laid)> Places = [];
    }

    /// <summary>How a lot is marked where it goes.</summary>
    internal readonly record struct Marked(Goes Part, Lot Lot, HoldsThings From, HoldsThings To, Mark Mark);

    /// <summary>One that takes part, opened for as long as the deal takes.</summary>
    private sealed class Open(Holder who, HoldsThings its)
    {
        internal Holder Who => who;
        internal HoldsThings Its => its;
        internal Container Container { get; } = its.Container;
        internal Visit? Visit { get; init; }

        /// <summary>For a thing that isn't here: what was kept of it.</summary>
        internal Contents.Away? Away { get; init; }
    }

    /// <summary>What has left one and is on its way.</summary>
    private readonly record struct OnItsWay(int Part, Open From, Lot Lot, Lifted What);

    internal Refused? WhyNot(Deal deal)
    {
        if (deal.Asks?.Invoke() is string said) return new(ContainerStop.EditRefused, Said: said);
        if (deal.Tried is Trial last && last.At == contents.Revision && Holds(last)) return last.Why;
        Trial trial = new();
        bool here = Run(deal, trial, out trial.Why, out _);
        trial.At = contents.Revision;
        // What isn't here may change without anybody seeing it, and what the game adds may depend on anything.
        deal.Tried = here && deal.Also is null ? trial : null;
        return trial.Why;
    }

    private bool Holds(Trial trial)
    {
        foreach (Answered one in trial.Answers) if (!one.Holds) return false;
        foreach (Marked one in trial.Marks) if (MarkOf(one.Part, one.Lot, one.From, one.To) != one.Mark) return false;
        foreach ((HoldsThings its, int laid) in trial.Places) if (its.Layout?.Revision != laid) return false;
        return true;
    }

    internal Handover? Do(Deal deal, out Refused? why)
    {
        why = null;
        if (deal.Asks?.Invoke() is string said)
        {
            why = new(ContainerStop.EditRefused, Said: said);
            return null;
        }
        Run(deal, null, out why, out Handover? done);
        return done;
    }

    /// <summary>Total count of an item kind across all holders of a party, including equipped/kept items.</summary>
    internal ulong CountOf(Party party, ItemDefinitionId item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (party.IsNobody) return 0;
        ulong total = 0;
        List<Open> open = [];
        try
        {
            foreach (Holder holder in party.Holders)
            {
                if (open.Exists(one => one.Who == holder)) continue;
                if (OpenUp(holder) is not Open one) continue;
                open.Add(one);
                InventoryView view = containers.Store.View(one.Container.Owner);
                foreach (InventoryStack stack in view.Stacks)
                    if (stack.Definition == item) total += stack.Quantity;
                foreach (UniqueInventoryItem unique in view.UniqueItems)
                    if (unique.Definition == item) total++;
            }
            return total;
        }
        finally
        {
            for (int i = open.Count - 1; i >= 0; i--)
            {
                if (open[i].Away is Contents.Away away) contents.Close(away, open[i].Container);
                open[i].Visit?.Dispose();
            }
        }
    }

    /// <summary>Tries a deal or does it, and says whether everybody who takes part is here.</summary>
    private bool Run(Deal deal, Trial? trial, out Refused? why, out Handover? done)
    {
        List<Open> open = [];
        done = null;
        bool here = true;
        try
        {
            // What is in them is decided before any of it moves.
            foreach (Goes part in deal.Parts)
                foreach (Holder holder in part.From.Holders.Concat(part.To.Holders))
                {
                    if (open.Exists(one => one.Who == holder)) continue;
                    if (OpenUp(holder) is not Open one)
                    {
                        why = new(ContainerStop.NotThere, part, holder);
                        return false;
                    }
                    open.Add(one);
                    here &= one.Away is null && (one.Visit is null || roster.TryGet(holder.Person!.Value, out _));
                }

            List<Handed> hands = [];
            List<EntityId> usedUp = [];
            List<(HoldsThings To, Portion What, List<Handed> Hands)> laid = [];
            using ContainerEdit edit = trial is null ? containers.Edit() : containers.Try(trial.Answers);
            if (!Change(deal, edit, open, trial, hands, usedUp, laid, out why)) return here;
            if (trial is not null)
            {
                // Some of it would go.
                why = null;
                return here;
            }
            Dictionary<Open, InventoryView> before = open.Where(one => one.Away is not null).ToDictionary(one => one, one => containers.Store.View(one.Container.Owner));
            edit.Publish();

            // Nothing from here on can say no.
            foreach (Open one in open) if (one.Away is Contents.Away away) contents.Keep(away, one.Container, before[one]);
            foreach ((HoldsThings to, Portion what, List<Handed> those) in laid) Contents.Lay(to, what, those);
            if (usedUp.Count > 0) contents.Rules.Gone(usedUp);
            foreach (Open one in open) if (one.Away is null) one.Its.Touch();
            done = new Handover();
            foreach (Handed handed in hands) done.Add(handed);
            foreach (Open one in open) if (one.Away is null) contents.GoIfEmpty(one.Its);
            return here;
        }
        finally
        {
            for (int i = open.Count - 1; i >= 0; i--)
            {
                if (open[i].Away is Contents.Away away) contents.Close(away, open[i].Container);
                open[i].Visit?.Dispose();
            }
        }
    }

    private Open? OpenUp(Holder holder)
    {
        if (holder.Person is ActorId who)
        {
            if (ledger.FateIfKnown(who) is null or Fate.Removed) return null;
            Visit visit = roster.Visit(who);
            if (Contents.PackOf(visit.Actor) is HoldsThings pack) return new Open(holder, pack) { Visit = visit };
            visit.Dispose();
            return null;
        }
        if (holder.Thing is not string thing) return null;
        if (contents.TryGet(thing, out HoldsThings? its)) return new Open(holder, its);
        if (things.IsHere(thing) || things.IsGone(thing)) return null;
        Contents.Away away = contents.Open(thing, out HoldsThings held);
        return new Open(holder, held) { Away = away };
    }

    /// <summary>Everything that changes, in an edit that isn't published yet. False when something refuses it, and otherwise why is what kept the rest of a part that goes as far as it fits.</summary>
    private bool Change(Deal deal, ContainerEdit edit, List<Open> open, Trial? trial, List<Handed> hands, List<EntityId> usedUp, List<(HoldsThings, Portion, List<Handed>)> laid, out Refused? why)
    {
        why = null;
        List<OnItsWay> onTheirWay = [];
        // By their numbers, for one and the same part may be in it twice.
        for (int i = 0; i < deal.Parts.Count; i++)
            if (Says(deal.Parts[i]) is { AsFarAsItFits: false, From.IsNobody: false } && Leaves(deal.Parts[i], i, edit, open, onTheirWay) is Refused no) return No(no, out why);
        for (int i = 0; i < deal.Parts.Count; i++)
            if (!Says(deal.Parts[i]).AsFarAsItFits && Arrives(deal.Parts[i], i, edit, open, onTheirWay, trial, hands, usedUp, laid) is Refused no) return No(no, out why);
        foreach (Goes part in deal.Parts)
            if (part.AsFarAsItFits)
            {
                Refused? rest = GoesAsFar(Says(part), edit, open, trial, hands, usedUp, laid);
                if (edit.Refusal != ContainerStop.None) return No(rest ?? new(edit.Refusal, part), out why);
                why ??= rest;
            }
        edit.Cause = deal.Cause;
        deal.Also?.Invoke(edit);
        if (edit.Refusal != ContainerStop.None) return No(new(edit.Refusal), out why);
        // Something may have been given another weight, or more may have gone in than was seen to here.
        foreach (Open one in open) if (!edit.IsWithin(one.Container)) return No(new(ContainerStop.Limit, At: one.Who), out why);
        // Where nothing at all goes nothing has happened.
        return hands.Count > 0 || No(why ?? new(ContainerStop.SourceShort, deal.Parts[0]), out why);

        Goes Says(Goes part)
        {
            edit.Cause = part.Cause ?? deal.Cause;
            return part;
        }

        static bool No(Refused no, out Refused? why)
        {
            why = no;
            return false;
        }
    }

    private static Open Of(List<Open> open, Holder holder) => open.Find(one => one.Who == holder)!;

    /// <summary>
    /// What of a part each of those has who give it, in the order in which they give, and how many are missing. Kept is how many of the
    /// kind there are besides, as this edit has it, that have to stay.
    /// </summary>
    private List<(Open From, Lot Lot, ulong Many)> Offered(Goes part, ContainerEdit edit, List<Open> open, out ulong missing, out ulong kept)
    {
        List<(Open, Lot, ulong)> goes = [];
        (missing, kept) = (part.Many, 0);
        if (part.What is { Of: Lot chosen } what)
        {
            Open? from = part.From.Holders.Select(holder => Of(open, holder)).FirstOrDefault(one => one.Container.Owner == chosen.In);
            if (from is null || !from.Its.TryFind(chosen, out Lot now)) return goes;
            List<(Lot Lot, ulong Many)> stacks = [];
            missing = what.Many;
            foreach ((Lot lot, ulong many) in contents.Shared(now, Math.Min(what.Many, now.Count), from.Container, from.Who.Person, part.To.Holders is [Holder to, ..] ? Of(open, to).Its : null))
            {
                goes.Add((from, lot, many));
                missing -= many;
            }
            return goes;
        }
        bool all = part.What is not null;
        foreach (Holder holder in part.From.Holders)
        {
            Open from = Of(open, holder);
            InventoryView view = containers.Store.View(from.Container.Owner);
            foreach (InventoryStack stack in from.Container.EmptyOrder(view))
            {
                if (!all && (missing == 0 || stack.Definition != part.Item)) continue;
                // Another part of the deal may have had some of it already.
                ulong there = Math.Min(stack.Quantity, edit.Holds(from.Container, stack.Id, null)), many = all ? there : Math.Min(missing, there);
                if (many == 0) continue;
                // Of a kind those go that may, and what has to stay is passed over.
                if (!all && !edit.LetsGo(from.Container, stack))
                {
                    kept += there;
                    continue;
                }
                goes.Add((from, Lot.Of(from.Container.Owner, stack, from.Its), many));
                missing -= all ? 0 : many;
            }
            foreach (UniqueInventoryItem item in view.UniqueItems)
            {
                if (!all && (missing == 0 || item.Definition != part.Item) || edit.Holds(from.Container, null, item.Entity) == 0) continue;
                if (!all && !edit.LetsGo(from.Container, item))
                {
                    kept++;
                    continue;
                }
                goes.Add((from, Lot.Of(from.Container.Owner, item, from.Its), 1));
                missing -= all ? 0ul : 1;
            }
        }
        return goes;
    }

    private Refused? Leaves(Goes part, int number, ContainerEdit edit, List<Open> open, List<OnItsWay> onTheirWay)
    {
        List<(Open From, Lot Lot, ulong Many)> goes = Offered(part, edit, open, out ulong missing, out ulong kept);
        // There would be enough if none of it had to stay, or there wouldn't be anyway.
        if (missing > 0 || goes.Count == 0) return missing > 0 && missing <= kept ? new(ContainerStop.Kept, part, part.From.Holders[0]) : new(ContainerStop.SourceShort, part, part.From.Holders[0], part.WhenShort);
        foreach ((Open from, Lot lot, ulong many) in goes)
        {
            if ((lot.Unique is EntityId item ? edit.Lift(from.Container, item) : edit.Lift(from.Container, lot.Stack!, many)) is not Lifted what)
                return new(edit.Refusal, part, from.Who, edit.Refusal == ContainerStop.SourceShort ? part.WhenShort : null);
            onTheirWay.Add(new(number, from, lot, what));
        }
        return null;
    }

    private Refused? Arrives(Goes part, int number, ContainerEdit edit, List<Open> open, List<OnItsWay> onTheirWay, Trial? trial, List<Handed> hands, List<EntityId> usedUp, List<(HoldsThings, Portion, List<Handed>)> laid)
    {
        if (part.From.IsNobody) return Appears(part, edit, open, hands);
        List<Handed> those = [];
        foreach (OnItsWay one in onTheirWay)
        {
            if (one.Part != number) continue;
            Owner was = contents.Ownership?.Of(one.Lot) ?? Owner.Nobody;
            ulong left = one.What.Quantity;
            if (part.To.IsNobody)
            {
                if (one.Lot.Unique is EntityId item) usedUp.Add(item);
                those.Add(new Handed(one.Lot.Item, left, one.Lot.In, default) { Stack = one.Lot.Stack, Unique = one.Lot.Unique, Of = was, For = part });
                continue;
            }
            ContainerStop stop = ContainerStop.None;
            foreach (Holder holder in part.To.Holders)
            {
                if (left == 0) break;
                Open to = Of(open, holder);
                if (Place(part, to, trial, out InventoryStackId? onto) is Refused no) return no;
                Mark mark = MarkOf(part, one.Lot, one.From.Its, to.Its);
                trial?.Marks.Add(new(part, one.Lot, one.From.Its, to.Its, mark));
                List<InventoryStack> stacks = [];
                ulong put = edit.SetDown(to.Container, one.What, left, mark, onto, stacks, ref stop);
                left -= put;
                if (put > 0 && one.Lot.Unique is EntityId item) those.Add(new Handed(one.Lot.Item, 1, one.Lot.In, to.Container.Owner) { Unique = item, Of = was, With = mark.With, For = part });
                foreach (InventoryStack stack in stacks) those.Add(new Handed(stack.Definition, stack.Quantity, one.Lot.In, to.Container.Owner) { Stack = stack.Id, Of = was, With = mark.With, For = part });
            }
            if (left > 0) return new(stop, part, part.To.Holders[^1]);
        }
        Lies(part, open, those, laid);
        hands.AddRange(those);
        return null;
    }

    /// <summary>What nobody has given is new.</summary>
    private static Refused? Appears(Goes part, ContainerEdit edit, List<Open> open, List<Handed> hands)
    {
        ulong left = part.Many;
        ContainerStop stop = ContainerStop.None;
        if (part.To.IsNobody) throw new ArgumentException("Nobody gives it and nobody gets it.");
        foreach (Holder holder in part.To.Holders)
        {
            if (left == 0) break;
            Container to = Of(open, holder).Container;
            if (part.Made is ItemState made)
            {
                List<InventoryStack> none = [];
                if (edit.SetDown(to, new Lifted(default, made, 1, default, part.Mark), 1, part.Mark, null, none, ref stop) == 0) continue;
                hands.Add(new Handed(made.Definition.Id, 1, default, to.Owner) { Unique = made.Entity, Of = part.Mark.Of, With = part.Mark.With, For = part });
                left = 0;
                continue;
            }
            ContainerAddition added = edit.Add(to, part.Item!, left, WhenFull.MoveWhatFits, part.Given, part.Mark == Mark.None ? null : part.Mark);
            if (stop == ContainerStop.None) stop = added.Stop;
            left -= added.Added;
            foreach (InventoryStack stack in added.Stacks) hands.Add(new Handed(stack.Definition, stack.Quantity, default, to.Owner) { Stack = stack.Id, Of = part.Mark.Of, With = part.Mark.With, For = part });
        }
        return left > 0 ? new(stop, part, part.To.Holders[^1]) : null;
    }

    /// <summary>Moves as much as there is and as fits, each lot by itself, and says what kept the rest first.</summary>
    private Refused? GoesAsFar(Goes part, ContainerEdit edit, List<Open> open, Trial? trial, List<Handed> hands, List<EntityId> usedUp, List<(HoldsThings, Portion, List<Handed>)> laid)
    {
        if (part.From.IsNobody) return Appears(part, edit, open, hands);
        List<(Open From, Lot Lot, ulong Many)> goes = Offered(part, edit, open, out ulong missing, out ulong kept);
        Refused? why = missing == 0 && goes.Count > 0 ? null : kept > 0 ? new(ContainerStop.Kept, part, part.From.Holders[0]) : new(ContainerStop.SourceShort, part, part.From.Holders[0], part.WhenShort);
        List<Handed> those = [];
        foreach ((Open from, Lot lot, ulong wanted) in goes)
        {
            Owner was = contents.Ownership?.Of(lot) ?? Owner.Nobody;
            // Something else in this deal may have taken some of it already.
            ulong left = Math.Min(wanted, edit.Holds(from.Container, lot.Stack, lot.Unique));
            if (left < wanted) why ??= new(ContainerStop.SourceShort, part, from.Who, part.WhenShort);
            if (left == 0) continue;
            if (part.To.IsNobody)
            {
                if (lot.Unique is EntityId one ? edit.LetsGo(from.Container, new UniqueInventoryItem(one, lot.Item)) : edit.LetsGo(from.Container, new InventoryStack(lot.Stack!, lot.Item, lot.Count)))
                {
                    if (!(lot.Unique is EntityId item ? edit.UseUnique(from.Container, item) : edit.UseStack(from.Container, lot.Stack!, left))) return new(edit.Refusal, part, from.Who);
                    if (lot.Unique is EntityId used) usedUp.Add(used);
                    those.Add(new Handed(lot.Item, left, lot.In, default) { Stack = lot.Stack, Unique = lot.Unique, Of = was, For = part });
                }
                else why ??= new(ContainerStop.Kept, part, from.Who);
                continue;
            }
            Refused? stays = null;
            foreach (Holder holder in part.To.Holders)
            {
                if (left == 0) break;
                Open to = Of(open, holder);
                if (Place(part, to, trial, out InventoryStackId? onto) is Refused no)
                {
                    stays ??= no;
                    continue;
                }
                Mark mark = MarkOf(part, lot, from.Its, to.Its);
                trial?.Marks.Add(new(part, lot, from.Its, to.Its, mark));
                Mark? say = containers.Marks is null ? null : mark;
                ContainerMove move = lot.Unique is EntityId item ? edit.MoveUnique(from.Container, to.Container, item, WhenFull.MoveWhatFits, say)
                    : edit.MoveStack(from.Container, to.Container, lot.Stack!, left, WhenFull.MoveWhatFits, onto, say);
                if (edit.Refusal != ContainerStop.None) return new(edit.Refusal, part, from.Who);
                left -= move.Moved;
                if (move.Stop != ContainerStop.None) stays ??= new(move.Stop, part, move.Stop is ContainerStop.Kept or ContainerStop.SourceShort ? from.Who : holder);
                foreach (StackMove stack in move.Stacks) those.Add(new Handed(stack.Item, stack.Quantity, lot.In, to.Container.Owner) { Stack = stack.To, Of = was, With = mark.With, For = part });
                foreach (UniqueInventoryItem one in move.UniqueItems) those.Add(new Handed(one.Definition, 1, lot.In, to.Container.Owner) { Unique = one.Entity, Of = was, With = mark.With, For = part });
            }
            if (left > 0) why ??= stays;
        }
        Lies(part, open, those, laid);
        hands.AddRange(those);
        return why;
    }

    /// <summary>Which stack somebody's chosen place is, or why nothing can go there.</summary>
    private Refused? Place(Goes part, Open to, Trial? trial, out InventoryStackId? onto)
    {
        onto = null;
        if (part.What is not { Onto: not null } what) return null;
        if (to.Its.Layout is PackLayout layout) trial?.Places.Add((to.Its, layout.Revision));
        return contents.Where(to.Its, what, out onto) is string why ? new(ContainerStop.Slots, part, to.Who, why) : null;
    }

    private static void Lies(Goes part, List<Open> open, List<Handed> those, List<(HoldsThings, Portion, List<Handed>)> laid)
    {
        if (part.What is { Onto: not null } what && part.To.Holders is [Holder first, ..]) laid.Add((Of(open, first).Its, what, those));
    }

    private Mark MarkOf(Goes part, in Lot lot, HoldsThings from, HoldsThings to) =>
        contents.Ownership is not Ownership ownership ? containers.Marks is null ? Mark.None : contents.Its(lot)
            : part.Ends ? Mark.None : part.StaysTheirs ? ownership.Brought(lot, to) : ownership.Given(lot, from, to, part.With);
}
