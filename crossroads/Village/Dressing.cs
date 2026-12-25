using Rusty.Engine.Mechanics;
using RustyWorlds.Handling;

namespace Crossroads.Village;

/// <summary>
/// Putting on a bandage: a quarter of their health for each, and then they are kept for a moment. Whoever isn't hurt keeps it.
/// It doesn't stop a bite from festering.
/// </summary>
internal sealed class Dressing(Village village) : IPackUseRules
{
    internal const double Gives = .25;
    internal const float Keeps = 1.5f;

    internal static readonly Verb Applies = new("apply", "Puts on a bandage, or as many as you say.") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
    private static readonly Use Apply = new(Applies, "Put on") { Keeps = Keeps }, Whole = Apply with { WhyNot = "You aren't hurt." };

    public IReadOnlyList<Verb> Verbs { get; } = [Applies];

    public void Offer(in Asking asking, in Lot lot, List<Use> uses)
    {
        if (lot.Item == Packs.Bandage.Id) uses.Add(village.IsHurt(asking.By) ? Apply : Whole);
    }

    public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
    {
        village.Dress(asking.Who, many, Gives);
        return null;
    }
}
