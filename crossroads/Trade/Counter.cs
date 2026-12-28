using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Trading;

namespace Crossroads.Trade;

/// <summary>
/// Buying, selling and swapping at a shop's counter, as long as its keeper stands there. Whatever the buyer has offered goes over with it and counts towards the price, and coins make up the rest, whichever
/// of them owes it. All of that is one deal. When nobody is there one can only take something, and that is stealing.
/// <para>It knows its shop and nothing of the village that is in.</para>
/// </summary>
internal sealed class Counter(VillageTrade trade, Shop shop) : IOffersUses
{
    internal static readonly Verb Buy = new("buy", "Buys something at a counter, or as many of it as you say.") { Portions = true, HandsOver = true }, Sell = new("sell", "Sells something of yours to the shop.") { Portions = true, HandsOver = true },
        Offers = new("offer", "Offers something of yours for what you buy next, or takes the offer back.") { Portions = true };

    private const string Alone = "Nobody is here to deal with.";

    /// <summary>What is on offer to do with some of a lot, and what would come of it. It holds until anything changes.</summary>
    private sealed record Bargain(Deal? Deal, Price Price, long Pays, string Words, string? WhyNot)
    {
        /// <summary>What the containers have against it. The words for that depend on who asks.</summary>
        internal Refused? No { get; init; }
    }

    private readonly Dictionary<(string Verb, Portion What), Bargain> bargains = [];
    private ((ulong, ulong) Held, ActorId? Keeper, double Liking, int Offers, decimal Dearth) from;

    /// <summary>How many bargains it has worked out so far. What is shown and what is then done is the same one.</summary>
    internal int WorkedOut { get; private set; }

    public IReadOnlyList<Verb> Verbs { get; } = [Buy, Sell, Offers];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (asking.Who != trade.Player || asking.What is not { Of: Lot lot } what || Contents.PackOf(asking.By) is not HoldsThings pack || !trade.Contents.TryGet(shop.Counter, out HoldsThings? counter) || counter.IsEmpty is null) return;
        if (lot.In == counter.Container.Owner)
        {
            if (!trade.IsOf(shop, lot)) return;
            Bargain its = Of(Buy, what, pack, counter);
            uses.Add(new Use(Buy, its.Words) { WhyNot = WhyNot(asking, its) });
        }
        else if (lot.In == pack.Container.Owner && !TradeGoods.Money.Is(lot.Item))
        {
            Bargain its = Of(Sell, what, pack, counter);
            uses.Add(new Use(Sell, its.Words) { WhyNot = WhyNot(asking, its) });
            uses.Add(new Use(Offers, trade.OffersAt(shop).Contains(what) ? "Take the offer back" : its.Price.Total == 0 ? "Offer it" : $"Offer it for something ({TradeGoods.Say(its.Price.Total)})")
            {
                WhyNot = trade.Contents.Short(asking) ?? (trade.KeeperOf(shop) is null ? Alone : trade.IsOf(shop, lot) ? IsTheirs : trade.Goods.IsOff(lot) ? HasGoneOff : null),
            });
        }
    }

    private string? WhyNot(in Asking asking, Bargain its) => trade.Contents.Short(asking) ?? its.WhyNot ?? (its.No is Refused no ? trade.Contents.Say(asking, no) : null);

    private const string IsTheirs = "That is the shop's own.", HasGoneOff = "It has gone off, and nobody deals in that.";

    public string? Do(in Asking asking, Verb verb)
    {
        if (asking.What is not Portion what || Contents.PackOf(asking.By) is not HoldsThings pack || !trade.Contents.TryGet(shop.Counter, out HoldsThings? counter)) return "Say what.";
        if (verb == Offers)
        {
            trade.Toggle(shop, what);
            return null;
        }
        Bargain its = Of(verb, what, pack, counter);
        if (its.Deal is not Deal deal) return its.WhyNot;
        if (trade.Contents.Do(deal, out Refused? why) is not Handover done) return trade.Contents.Say(asking, why!.Value);
        foreach (Handed one in done.Went) if (one.For == deal.Parts[0]) asking.Hands?.Add(one);
        trade.Done(shop, verb == Buy, what, its.Price, its.Pays);
        return null;
    }

    private Bargain Of(Verb verb, in Portion what, HoldsThings pack, HoldsThings counter)
    {
        ActorId? keeper = trade.KeeperOf(shop);
        // Whatever is no longer there to offer goes before anything is worked out with it.
        trade.OffersAt(shop);
        var now = (trade.Contents.Revision, keeper, keeper is ActorId who ? trade.Likes(who) : 0, trade.OfferedTimes, trade.Dearth(shop, TradeGoods.Bread.Id));
        if (now != from)
        {
            bargains.Clear();
            from = now;
        }
        if (!bargains.TryGetValue((verb.Name, what), out Bargain? its))
        {
            // Whoever only turns the wheel through a stack doesn't leave a bargain behind for each number.
            if (bargains.Count >= 64) bargains.Clear();
            bargains.Add((verb.Name, what), its = Make(verb == Buy, what, pack, counter, keeper));
            WorkedOut++;
            // The first one opens the till, which decides what is in it. This bargain already counts with that.
            from.Held = trade.Contents.Revision;
        }
        return its;
    }

    private Bargain Make(bool buys, Portion what, HoldsThings pack, HoldsThings counter, ActorId? keeper)
    {
        double liking = keeper is ActorId who ? trade.Likes(who) : 0;
        Price price = buys ? TradeGoods.Buying(what.Of!.Value.Item, what.Many, liking, trade.Dearth(shop, what.Of!.Value.Item), trade.Gear.Good(what.Of!.Value)) : TradeGoods.Selling(what.Of!.Value.Item, what.Many, liking, trade.Dearth(shop, what.Of!.Value.Item), trade.Gear.Good(what.Of!.Value));
        if (keeper is null) return new(null, price, 0, Words(price, 0, 0), Alone);
        if (trade.TurnsAway(keeper.Value)) return new(null, price, 0, Words(price, 0, 0), $"{trade.NameOf(keeper.Value)} doesn't deal with you.");
        if (!buys && trade.IsOf(shop, what.Of!.Value)) return new(null, price, 0, Words(price, 0, 0), IsTheirs);
        if (trade.Goods.IsOff(what.Of!.Value)) return new(null, price, 0, Words(price, 0, 0), HasGoneOff);
        if (!trade.Contents.TryGet(shop.Till, out HoldsThings? till)) return new(null, price, 0, Words(price, 0, 0), Alone);

        List<Goes> parts = [buys ? new(shop.Counter, trade.Player, what) : new(trade.Player, shop.Counter, what)];
        ulong offered = 0;
        if (buys)
            foreach (Portion one in trade.OffersAt(shop))
            {
                offered += TradeGoods.Selling(one.Of!.Value.Item, one.Many, liking, trade.Dearth(shop, one.Of!.Value.Item), trade.Gear.Good(one.Of!.Value)).Total;
                parts.Add(new(trade.Player, shop.Counter, one));
            }
        // What the player still owes, or gets back when it is less than nothing.
        long pays = buys ? (long)price.Total - (long)offered : -(long)price.Total;
        string words = Words(price, offered, pays);
        // Reading what a pack or a till holds decides what is in it, so a till is opened by the first deal and not before.
        Party you = trade.Player, them = shop.Till;
        Goes[]? coins = pays >= 0 ? TradeGoods.Money.Pay((ulong)pays, you, pack.Lots, them, till.Lots, out Unpaid why) : TradeGoods.Money.Pay((ulong)-pays, them, till.Lots, you, pack.Lots, out why);
        if (coins is null)
            return new(null, price, pays, words, why == Unpaid.NoChange ? "Nobody here has the change for it." : pays > 0 ? $"You have only {TradeGoods.Say(TradeGoods.Money.In(pack.Lots))}."
                : $"There is only {TradeGoods.Say(TradeGoods.Money.In(till.Lots))} in the till.{(buys ? "" : " Offer it for something instead.")}");
        Deal deal = new([.. parts, .. coins]);
        return new(deal, price, pays, words, null) { No = trade.Contents.WhyNot(deal) };

        string Words(Price price, ulong offered, long pays) => !buys ? $"Sell ({TradeGoods.Say(price.Total)})" : offered == 0 ? $"Buy ({TradeGoods.Say(price.Total)})"
            : $"Buy ({TradeGoods.Say(price.Total)}, for what you offer{(pays > 0 ? $" and {TradeGoods.Say((ulong)pays)}" : pays < 0 ? $", and {TradeGoods.Say((ulong)-pays)} back" : "")})";
    }
}
