using Rusty.Engine.Mechanics;
using RustyWorlds.Handling;

namespace Crossroads.Village;

/// <summary>
/// Putting on a bandage: a quarter of their health for each, and then they are kept for a moment. Whoever isn't hurt keeps it,
/// and nobody puts on more than do any good. It doesn't stop a bite from festering.
/// </summary>
internal sealed class Dressing(Village village) : IPackUseRules
{
    internal const double Gives = .25;
    internal const float Keeps = 1.5f;

    internal static readonly Verb Applies = new("apply", "Puts on a bandage, or as many as you say.") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
    private static readonly Use Apply = new(Applies, "Put on") { Keeps = Keeps }, Whole = Apply with { WhyNot = "You aren't hurt." };

    // By how many are enough.
    private static readonly Use[] TooMany = [Whole, .. ((string[])["One bandage is enough.", "Two bandages are enough.", "Three bandages are enough.", "Four bandages are enough."]).Select(why => Apply with { WhyNot = why })];

    public IReadOnlyList<Verb> Verbs { get; } = [Applies];

    public void Offer(in Asking asking, in Lot lot, List<Use> uses)
    {
        if (lot.Item != Packs.Bandage.Id) return;
        // A quarter that is lacking is one bandage, whatever its last digit says.
        int enough = (int)Math.Ceiling(village.Lacks(asking.By) / Gives - 1e-6);
        uses.Add(asking.What!.Value.Many > (ulong)enough ? TooMany[enough] : Apply);
    }

    public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
    {
        village.Dress(asking.Who, many, Gives);
        return null;
    }
}
