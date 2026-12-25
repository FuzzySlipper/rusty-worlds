using Rusty.Engine.Mechanics;
using RustyWorlds.Handling;
using RustyWorlds.Living;

namespace Crossroads.Village;

/// <summary>
/// What the player can use from their pack. A bandage gives a quarter of their health, and then they are kept for a moment.
/// Whoever isn't hurt keeps it, and nobody puts on more than do any good. It doesn't stop a bite from festering. A wolf's venom
/// is smeared on their weapons, and goes with the next wound they give. Venison can be eaten raw, which fills them and has its price.
/// </summary>
internal sealed class Dressing(Village village) : IPackUseRules
{
    internal const double Gives = .25;
    internal const float Keeps = 1.5f;

    internal static readonly Verb Applies = new("apply", "Puts on a bandage, or as many as you say.") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
    private static readonly Use Apply = new(Applies, "Put on") { Keeps = Keeps }, Whole = Apply with { WhyNot = "You aren't hurt." };

    // By how many are enough.
    private static readonly Use[] TooMany = [Whole, .. ((string[])["One bandage is enough.", "Two bandages are enough.", "Three bandages are enough.", "Four bandages are enough."]).Select(why => Apply with { WhyNot = why })];

    private static readonly Verb Smears = new("smear", "Smears venom on your weapons, for the next wound you give.") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
    private static readonly Use Smear = new(Smears, "Smear on your weapons") { Keeps = Keeps }, Enough = Smear with { WhyNot = "One is enough." }, Smeared = Smear with { WhyNot = "There is venom on your weapons already." };

    private static readonly Verb Eats = new("eat", "Eats a piece of venison raw. It fills you, and for some weeks you can't bear daylight.") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
    private static readonly Use Eat = new(Eats, "Eat raw") { Keeps = Keeps }, Plenty = Eat with { WhyNot = "One piece is enough." };

    public IReadOnlyList<Verb> Verbs { get; } = [Applies, Smears, Eats];

    public void Offer(in Asking asking, in Lot lot, List<Use> uses)
    {
        if (lot.Item == Packs.Venom.Id) uses.Add(asking.By.Get<Condition>().Has(Ailments.Smeared.Name) ? Smeared : asking.What!.Value.Many > 1 ? Enough : Smear);
        if (lot.Item == Packs.Venison.Id) uses.Add(asking.What!.Value.Many > 1 ? Plenty : Eat);
        if (lot.Item != Packs.Bandage.Id) return;
        // A quarter that is lacking is one bandage, whatever its last digit says.
        int enough = (int)Math.Ceiling(village.Lacks(asking.By) / Gives - 1e-6);
        uses.Add(asking.What!.Value.Many > (ulong)enough ? TooMany[enough] : Apply);
    }

    public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
    {
        if (verb == Smears) village.Smear(asking.Who);
        else if (verb == Eats) village.EatRaw(asking.Who);
        else village.Dress(asking.Who, many, Gives);
        return null;
    }
}
