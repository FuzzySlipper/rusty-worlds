using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using Wares = Crossroads.Containers.Goods;

namespace Crossroads.Street;

/// <summary>
/// Whose everything in the street is, and what they say to whoever asks. Each house has one owner and everything in it is
/// theirs, the street and what stands in it is the town's, and outside the wall nothing is anybody's.
/// </summary>
/// <param name="ledger">Who is still there.</param>
/// <param name="open">Whether the house is open to whoever comes in.</param>
/// <param name="lends">Whether the neighbour has said to somebody that they may take the key.</param>
internal sealed class StreetOwners(Ledger ledger, Func<bool> open, Func<ActorId, bool> lends) : IOwnerRules
{
    internal static readonly Owner Shop = Owner.Of("shop"), House = Owner.Of("house"), Inn = Owner.Of("inn"), Town = Owner.Of("town");

    private readonly ActorId keeper = Street.Known(ledger, "keeper"), cousin = Street.Known(ledger, "cousin"), neighbour = Street.Known(ledger, "neighbour"), traveller = Street.Known(ledger, "traveller");
    private readonly Dictionary<ActorId, string> says = [];

    public Owner Around(string thing, in Spot began)
    {
        foreach (Room room in StreetMap.Rooms) if (room.Door == thing || room.Has(began.Feet)) return room.Whose;
        return began.Feet.Z >= StreetMap.WallZ - .1f ? Town : Owner.Nobody;
    }

    public Leave May(in Asking asking, Verb verb, in Owner owner)
    {
        // A fox asks nobody.
        if (!asking.By.Get<Being>().Hands || owner == Inn) return Leave.Free;
        string thing = asking.Of.Id;
        // The bag has been given up for lost, and nobody comes for what the dead man had.
        if (owner.Person == traveller || owner.Person == keeper && thing == "bag") return Leave.Found;
        return verb.Name switch
        {
            "break" or "pick" or "kick" => Leave.No,
            "take" => thing == "key" && lends(asking.Who) ? Leave.Lent : Leave.No,
            // What the shop has may be looked at. The house is open by day, and its chest never.
            "open" or "search" when owner != Shop && thing is not ("gate" or "postern") => thing == StreetLocks.House && open() ? Leave.Free : Leave.No,
            "shut" when thing == "shutter" => Leave.No,
            _ => Leave.Free,
        };
    }

    public bool IsOf(ActorId who, string group) => group == Shop.Group ? who == keeper || who == cousin : group == House.Group && who == neighbour;
    public bool IsGone(string group) => group == House.Group && ledger.FateIfKnown(neighbour) is Fate.Dead or Fate.Removed;

    /// <summary>The keeper's cousin comes after the keeper, and the neighbour's house after the neighbour. Then the town has it. Nobody knows who the traveller was.</summary>
    public Owner? After(in Owner gone) => gone.Person == keeper ? Owner.Of(cousin) : gone.Person == neighbour ? House : gone.Person == cousin || gone == House ? Town : null;

    public string Says(in Owner owner)
    {
        if (owner.Person is not ActorId who) return owner == House ? "the neighbour's" : owner == Shop ? "the shop's" : owner == Inn ? "the inn's" : "the town's";
        if (!says.TryGetValue(who, out string? its)) says.Add(who, its = $"the {ledger.OriginOf(who).Name}'s");
        return its;
    }

    public bool AreAllAlike(ItemDefinitionId item) => item == Wares.Coin.Id;
}

/// <summary>
/// What somebody at the counter does for whoever comes: sell what is on the shop's shelf, and buy a ring. A loaf is a coin, and a
/// ring is five. The keeper buys in good faith. The cousin knows better and says nothing, and then nobody has a claim to it.
/// </summary>
internal sealed class Counter(Street street, ActorId who) : IOffersUses
{
    internal const ulong ForGoods = 1, ForARing = 5;
    internal static readonly Use Buy = new(new("buy", "Buys something to eat.") { Portions = true, HandsOver = true }, "Buy bread"), Sell = new(new("sell", "Sells something of yours.") { Portions = true, HandsOver = true }, "Sell a ring");
    public IReadOnlyList<Verb> Verbs { get; } = [Buy.Verb, Sell.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (asking.What is not null || who != street.ShopKeeper || asking.Who == who || Contents.PackOf(asking.By) is not HoldsThings pack) return;
        string? away = StreetMap.Rooms[0].Has(asking.Of.Placed.At) ? null : "They aren't in the shop.";
        uses.Add(Buy with { WhyNot = away ?? (!HasBread ? "There is no bread left." : Find(pack, Wares.Coin) is null ? "You have no coin." : null) });
        if (Find(pack, StreetGoods.Ring) is not null) uses.Add(Sell with { WhyNot = away ?? (Count(Contents.PackOf(asking.Of.Actor)!, Wares.Coin) < ForARing ? "They can't pay for it." : null) });
    }

    /// <summary>
    /// Both sides of it go in one edit, or neither does. What is bought is the buyer's, if it was the seller's to sell. A ring
    /// that wasn't stays whoever's it is, on the shelf too, unless a fence has bought it.
    /// </summary>
    public string? Do(in Asking asking, Verb verb)
    {
        HoldsThings buyer = Contents.PackOf(asking.By)!, till = Contents.PackOf(asking.Of.Actor)!, shelf = street.Shelf;
        bool buys = verb == Buy.Verb;
        (HoldsThings from, HoldsThings to) = buys ? (shelf, buyer) : (buyer, shelf);
        if ((buys ? Find(shelf, StreetGoods.Bread, street) : Find(buyer, StreetGoods.Ring)) is not Lot goods) return "It isn't there any more.";
        // What is in them is decided before any of it moves.
        Container source = from.Container, target = to.Container, payer = (buys ? buyer : till).Container, paid = (buys ? till : buyer).Container;
        Mark mark = who == street.Of("cousin") ? Mark.None : street.Whose.Given(goods, from, to);
        // So is whose it was, which nobody can tell any more once it is sold.
        Owner was = street.Whose.Of(goods);
        IReadOnlyList<StackMove> stacks = [];
        bool done = street.Contents.Change("shelf", (edit, _) =>
        {
            stacks = (goods.Unique is EntityId one ? edit.MoveUnique(source, target, one, WhenFull.RefuseAll, mark) : edit.MoveStack(source, target, goods.Stack!, 1, WhenFull.RefuseAll, mark: mark)).Stacks;
            edit.Move(payer, paid, Wares.Coin.Id, buys ? 1 : ForARing, WhenFull.RefuseAll);
        });
        if (!done) return "You can't carry any more.";
        asking.Hands?.Add(new Handed(goods.Item, 1, source.Owner, target.Owner) { Stack = stacks is [StackMove one] ? one.To : null, Unique = goods.Unique, Of = was, With = mark.With });
        return null;
    }

    /// <summary>Whether there is bread to sell. As long as nobody has looked at the shelf since morning, there is.</summary>
    private bool HasBread => street.Shelf.IsEmpty is null || Find(street.Shelf, StreetGoods.Bread, street) is not null;

    /// <summary>Something of a kind. Of a shelf only what is the shop's own to sell.</summary>
    private static Lot? Find(HoldsThings its, ItemDefinition item, Street? shops = null)
    {
        IReadOnlyList<Lot> lots = its.Lines;
        for (int i = 0; i < lots.Count; i++) if (lots[i].Item == item.Id && (shops is null || shops.Whose.Of(lots[i]) == StreetOwners.Shop)) return lots[i];
        return null;
    }

    internal static ulong Count(HoldsThings its, ItemDefinition item)
    {
        ulong all = 0;
        for (int i = 0; i < its.Lots.Count; i++) if (its.Lots[i].Item == item.Id) all += its.Lots[i].Count;
        return all;
    }
}

/// <summary>
/// What lies on the shop's shelf can be bought there, as many of it as one says, as long as somebody of the shop stands in it to be
/// paid. They also buy a ring there. Without them one can only take something, and that is stealing.
/// </summary>
internal sealed class ForSale(Street street) : IOffersUses
{
    // The words with each price, which are asked for at every step.
    private readonly Dictionary<(Verb, ulong), string> words = [];
    public IReadOnlyList<Verb> Verbs { get; } = [Counter.Buy.Verb, Counter.Sell.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (asking.What is not { Of: Lot lot } what || Contents.PackOf(asking.By) is not HoldsThings pack || Till(asking.Who) is not HoldsThings till || street.Shelf is not { IsEmpty: not null } shelf) return;
        if (lot.In == shelf.Container.Owner)
        {
            // What somebody else has left there isn't the shop's to sell.
            if (street.Whose.Of(lot) != StreetOwners.Shop) return;
            ulong price = Counter.ForGoods * what.Many;
            uses.Add(Words(Counter.Buy, price) with { WhyNot = Counter.Count(pack, Wares.Coin) < price ? "You haven't enough coins." : street.Contents.Short(asking) ?? street.Contents.WhyNot(asking, Counter.Buy.Verb, shelf, pack, what) });
        }
        else if (lot.In == pack.Container.Owner && lot.Item == StreetGoods.Ring.Id)
            uses.Add(Words(Counter.Sell, Counter.ForARing) with { WhyNot = Counter.Count(till, Wares.Coin) < Counter.ForARing ? "They can't pay for it." : street.Contents.Short(asking) ?? street.Contents.WhyNot(asking, Counter.Sell.Verb, pack, shelf, what) });
    }

    /// <summary>The goods and the coins change hands together, or neither do.</summary>
    public string? Do(in Asking asking, Verb verb)
    {
        if (Contents.PackOf(asking.By) is not HoldsThings pack || Till(asking.Who) is not HoldsThings till || asking.What is not Portion what) return "Nobody is there to deal with.";
        bool buys = verb == Counter.Buy.Verb;
        (HoldsThings from, HoldsThings to, HoldsThings payer, HoldsThings paid) = buys ? (street.Shelf, pack, pack, till) : (pack, street.Shelf, till, pack);
        ulong price = buys ? Counter.ForGoods * what.Many : Counter.ForARing;
        // What is in them is decided before any of it moves.
        Container payers = payer.Container, theirs = paid.Container;
        if (street.Contents.Give(from, to, what, ends: street.ShopKeeper == street.Of("cousin"), along: edit => edit.Move(payers, theirs, Wares.Coin.Id, price, WhenFull.RefuseAll)) is not Handover given) return buys ? "You can't carry so much." : "They can't take it.";
        foreach (Handed one in given.Went) asking.Hands?.Add(one);
        return null;
    }

    private Use Words(in Use use, ulong price)
    {
        if (!words.TryGetValue((use.Verb, price), out string? said)) words.Add((use.Verb, price), said = $"{(use.Verb == Counter.Buy.Verb ? "Buy" : "Sell")} ({price} {(price == 1 ? "coin" : "coins")})");
        return use with { Words = said };
    }

    /// <summary>What the shop's money is in, while somebody of the shop is there.</summary>
    private HoldsThings? Till(ActorId buyer) => street.ShopKeeper is ActorId keeper && keeper != buyer && street.Roster.TryGet(keeper, out Actor? actor) && street.Roster.StandingOf(keeper) is { Fate: Fate.Alive } there
        && StreetMap.Rooms[0].Has(there.Feet) ? Contents.PackOf(actor) : null;
}

/// <summary>Lends the player the spare key when they ask for it.</summary>
internal sealed class Lends(Street street, ActorId who) : IOffersUses
{
    private static readonly Use Ask = new(new("ask", "Asks for the use of something."), "Ask for the spare key");
    public IReadOnlyList<Verb> Verbs { get; } = [Ask.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (asking.Who == street.Player && !street.HasLent(who)) uses.Add(Ask);
    }

    public string? Do(in Asking asking, Verb verb) => street.Lend(asking, who);
}

/// <summary>Takes back what is theirs, or their household's, from whoever has it with them.</summary>
internal sealed class TakesBack(Street street, ActorId who) : IOffersUses
{
    private static readonly Use Give = new(new("give", "Gives back what is theirs."), "Give back what is theirs");
    private readonly List<Lot> claimed = [];
    public IReadOnlyList<Verb> Verbs { get; } = [Give.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (Contents.PackOf(asking.By) is not HoldsThings pack) return;
        street.Whose.Claimed(who, pack, claimed);
        if (claimed.Count > 0) uses.Add(Give);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        HoldsThings from = Contents.PackOf(asking.By)!, to = Contents.PackOf(asking.Of.Actor)!;
        street.Whose.Claimed(who, from, claimed);
        bool any = false;
        // What is the shop's or the house's they keep for it.
        foreach (Lot lot in claimed)
        {
            if (street.Contents.Give(from, to, new(lot), Leave.InTrust) is not Handover given) continue;
            any = true;
            foreach (Handed one in given.Went) asking.Hands?.Add(one);
        }
        return any ? null : "They can't carry any more.";
    }
}
