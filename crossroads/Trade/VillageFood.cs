using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace Crossroads.Trade;

/// <summary>What can be eaten in the villages and on the land about them. Raw meat too, and also when it has gone off: that is up to whoever does it.</summary>
internal sealed class VillageFood(VillageTrade trade) : IPackUseRules
{
    private static readonly Verb Eats = new("eat", "Eats one, or as many as you say.") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
    private static readonly Use Eat = new(Eats, "Eat") { Keeps = 1 }, Bread = Eat with { Keeps = 2 }, Raw = new(Eats, "Eat raw") { Keeps = 2 }, Off = Raw with { Words = "Eat (it has gone off)" };

    public IReadOnlyList<Verb> Verbs { get; } = [Eats];

    public void Offer(in Asking asking, in Lot lot, List<Use> uses)
    {
        if (lot.Item == TradeGoods.Meat.Id) uses.Add(trade.Goods.IsOff(lot) ? Off : Raw);
        else if (lot.Item == TradeGoods.Bread.Id) uses.Add(Bread);
        else if (lot.Item == TradeGoods.Berries.Id || lot.Item == Containers.Goods.Apple.Id) uses.Add(Eat);
    }

    public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
    {
        if (asking.Who == trade.Player && lot.Item == TradeGoods.Meat.Id)
            trade.Tells("eat", trade.Goods.IsOff(lot) ? "You eat the meat though it smells, and it doesn't stay down for long." : "You eat the meat raw. It is tough, and you have had better.");
        return null;
    }
}
