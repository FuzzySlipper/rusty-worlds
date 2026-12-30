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

    /// <summary>Names forbidden taking as stealing across the street while leaving permitted taking as "Take".</summary>
    public string Say(Verb verb, string words, string whose, bool minded) => Ownership.StealWords(verb, words, whose, minded);

    public bool AreAllAlike(ItemDefinitionId item) => item == Wares.Coin.Id;
}

/// <summary>
/// What the shop sells and buys. Somebody at the counter does it for whoever asks them, a loaf or a ring at a time, and on the shelf
/// itself whoever comes points at what they want and says how many. It is the same deal either way: a loaf is a coin, a ring is
/// five, and both sides of it go or neither does. Without anybody of the shop there one can only take something, and that is stealing.
/// <para>The keeper buys in good faith, and what wasn't the seller's stays whoever's it is, on the shelf too. The cousin knows
/// better and says nothing, and then nobody has a claim to it.</para>
/// </summary>
/// <param name="street">The street.</param>
/// <param name="at">Who is asked, or null for the shelf.</param>
internal sealed class Trades(Street street, ActorId? at = null) : IOffersUses
{
    internal const ulong ForGoods = 1, ForARing = 5;
    internal static readonly Use Buy = new(new("buy", "Buys something to eat.") { Portions = true, HandsOver = true }, "Buy bread"), Sell = new(new("sell", "Sells something of yours.") { Portions = true, HandsOver = true }, "Sell a ring");

    // The deals and the words that were asked for last. They are asked for at every step.
    private readonly Dictionary<(Verb, ActorId, ActorId, Portion), Deal> deals = [];
    private readonly Dictionary<(Verb, ulong), string> words = [];
    public IReadOnlyList<Verb> Verbs { get; } = [Buy.Verb, Sell.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (Contents.PackOf(asking.By) is not HoldsThings pack) return;
        if (at is ActorId keeper)
        {
            if (asking.What is not null || keeper != street.ShopKeeper || asking.Who == keeper) return;
            string? away = StreetMap.Rooms[0].Has(asking.Of.Placed.At) ? null : "They aren't in the shop.";
            // As long as nobody has looked at the shelf since morning, there is bread, and what is on it isn't decided by asking.
            uses.Add(Buy with { WhyNot = away ?? (street.Shelf.IsEmpty is null ? Coins(pack) == 0 ? NotEnough : null : WhyNot(asking, Buy.Verb, keeper, Bread())) });
            if (Find(pack, StreetGoods.Ring) is Lot ring) uses.Add(Sell with { WhyNot = away ?? WhyNot(asking, Sell.Verb, keeper, new(ring, 1)) });
        }
        else if (asking.What is { Of: Lot lot } what && Keeper(asking.Who) is ActorId there && street.Shelf is { IsEmpty: not null } shelf)
        {
            // What somebody else has left there isn't the shop's to sell.
            Use? use = lot.In == shelf.Container.Owner ? street.Whose.Of(lot) == StreetOwners.Shop ? Buy : null : lot.In == pack.Container.Owner && lot.Item == StreetGoods.Ring.Id ? Sell : null;
            if (use is Use one) uses.Add(one with { Words = Words(one, what.Many), WhyNot = street.Contents.Short(asking) ?? WhyNot(asking, one.Verb, there, what) });
        }
    }

    public string? Do(in Asking asking, Verb verb)
    {
        if ((at ?? Keeper(asking.Who)) is not ActorId keeper || Contents.PackOf(asking.By) is not HoldsThings pack) return "Nobody is there to deal with.";
        // What is on the shelf is decided now at the latest.
        _ = street.Shelf.Container;
        Portion? what = asking.What ?? (verb == Buy.Verb ? Bread() : Find(pack, StreetGoods.Ring) is Lot ring ? new(ring, 1) : null);
        if (what is not Portion some) return NothingLeft;
        Deal deal = Of(verb, keeper, asking.Who, some);
        if (street.Contents.Do(deal, out Refused? why) is not Handover given) return street.Contents.Say(asking, why!.Value);
        foreach (Handed one in given.Went) if (one.For == deal.Parts[0]) asking.Hands?.Add(one);
        return null;
    }

    private const string NotEnough = "You haven't enough coins.", NothingLeft = "There is no bread left.";

    private string? WhyNot(in Asking asking, Verb verb, ActorId keeper, Portion? what) =>
        what is not Portion some ? NothingLeft : street.Contents.WhyNot(Of(verb, keeper, asking.Who, some)) is Refused why ? street.Contents.Say(asking, why) : null;

    /// <summary>The goods one way and the coins the other.</summary>
    private Deal Of(Verb verb, ActorId keeper, ActorId with, Portion what)
    {
        if (deals.TryGetValue((verb, keeper, with, what), out Deal? deal)) return deal;
        if (deals.Count >= 32) deals.Clear();
        bool ends = keeper == street.Of("cousin");
        deal = verb == Buy.Verb
            ? new(new Goes("shelf", with, what) { Ends = ends }, new Goes(with, keeper, Wares.Coin.Id, ForGoods * what.Many) { WhenShort = NotEnough })
            : new(new Goes(with, "shelf", what) { Ends = ends }, new Goes(keeper, with, Wares.Coin.Id, ForARing) { WhenShort = "They can't pay for it." }) { Cause = new(StreetTales.Sold, with) };
        deals.Add((verb, keeper, with, what), deal);
        return deal;
    }

    /// <summary>A loaf that is the shop's own to sell.</summary>
    private Portion? Bread() => Find(street.Shelf, StreetGoods.Bread, street) is Lot loaf ? new(loaf, 1) : null;

    private static Lot? Find(HoldsThings its, ItemDefinition item, Street? shops = null)
    {
        IReadOnlyList<Lot> lots = its.Lines;
        for (int i = 0; i < lots.Count; i++) if (lots[i].Item == item.Id && (shops is null || shops.Whose.Of(lots[i]) == StreetOwners.Shop)) return lots[i];
        return null;
    }

    private static ulong Coins(HoldsThings its)
    {
        ulong all = 0;
        for (int i = 0; i < its.Lots.Count; i++) if (its.Lots[i].Item == Wares.Coin.Id) all += its.Lots[i].Count;
        return all;
    }

    private string Words(in Use use, ulong many)
    {
        ulong price = use.Verb == Buy.Verb ? ForGoods * many : ForARing;
        if (!words.TryGetValue((use.Verb, price), out string? said)) words.Add((use.Verb, price), said = $"{(use.Verb == Buy.Verb ? "Buy" : "Sell")} ({price} {(price == 1 ? "coin" : "coins")})");
        return said;
    }

    /// <summary>Who of the shop stands in it to be paid, if anybody does.</summary>
    private ActorId? Keeper(ActorId buyer) => street.ShopKeeper is ActorId keeper && keeper != buyer && street.Roster.TryGet(keeper, out _) && street.Roster.StandingOf(keeper) is { Fate: Fate.Alive } there
        && StreetMap.Rooms[0].Has(there.Feet) ? keeper : null;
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
