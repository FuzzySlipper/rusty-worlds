using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace Crossroads.Trade;

/// <summary>Whose everything in the villages is. What lies on a counter is the shop's, whoever stands behind it. Everything else belongs to nobody or to whoever has it.</summary>
/// <param name="shopOf">The shop that a thing belongs to, by the thing's name, or null.</param>
/// <param name="says">How that shop is called.</param>
/// <param name="nameOf">What somebody is called.</param>
/// <param name="player">The player.</param>
/// <param name="keeps">Whether somebody has their work in that shop.</param>
/// <param name="isAnimal">Whether somebody is an animal, whose meat and hide are free to all once it is dead.</param>
internal sealed class ShopOwners(Func<string, string?> shopOf, Func<string, string> says, Func<ActorId, string> nameOf, Func<ActorId> player, Func<ActorId, string, bool> keeps, Func<ActorId, bool> isAnimal) : IOwnerRules
{
    private readonly Dictionary<Owner, string> said = [];

    public Owner Around(string thing, in Spot began) => Away(thing);
    public Owner Away(string thing) => shopOf(thing) is string shop ? Owner.Of(shop) : Owner.Nobody;

    public Leave May(in Asking asking, Verb verb, in Owner owner) => verb.Name == "take" || verb.Name == "search" && asking.Of.Id.StartsWith(VillageTrade.Till, StringComparison.Ordinal) ? Leave.No : Leave.Free;

    public bool IsOf(ActorId who, string group) => keeps(who, group);
    public Owner? After(in Owner gone) => gone.Person is ActorId who && isAnimal(who) ? Owner.Nobody : null;

    public string Says(in Owner owner)
    {
        if (!said.TryGetValue(owner, out string? words)) said.Add(owner, words = owner.Person is ActorId who ? who == player() ? "yours" : $"{nameOf(who)}'s" : says(owner.Group!));
        return words;
    }

    public bool AreAllAlike(ItemDefinitionId item) => TradeGoods.Money.Is(item);
}
