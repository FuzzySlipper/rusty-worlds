using RustyWorlds.Actors;
using RustyWorlds.Minding;
using RustyWorlds.Noticing;

namespace Crossroads.Ring;

/// <summary>
/// What the people who come through the gate have heard of you. Whoever got away or was let go tells the next ones, and they begin with less heart for it (docs/minds.md, "Courage"). That it adds up from
/// reasons and fades is Worlds' (<see cref="Feelings"/>). The ring knows nobody by name, so here all of them are one: "they".
/// </summary>
internal sealed class Hearsay : IFeelingRules, IKnowingRules
{
    private const string They = "they", You = "you";

    /// <summary>For how long they speak of it, in seconds of the fight.</summary>
    internal const double Fades = 600;

    private readonly Feelings feelings;
    private int told;

    internal Hearsay() => feelings = new(this, new Knowledge(this), static (_, _, _, _) => { });

    /// <summary>How much they fear you.</summary>
    internal float FearAt(double now) => (float)feelings.Of(They, You, now).Fear;

    /// <summary>One of them came home from you, and tells of it.</summary>
    internal void Tells(string what, float fear, double now)
    {
        if (fear > 0) feelings.Feels(They, $"tale {++told}", new(You, what, 0, fear, Fades), now);
    }

    internal HearsaySave Save(double now) => new(told, feelings.Read(now));

    internal void Restore(HearsaySave? saved, double now)
    {
        told = saved?.Told ?? 0;
        feelings.Restore(saved?.Tales ?? [], now);
    }

    // Nobody is a foe or a friend by it: in the ring they are foes anyhow. And they learn nothing in any other way.
    Felt? IFeelingRules.Feels(string who, Learned learned, Feelings of, double at) => null;
    Limits IFeelingRules.Limits(string who, string toward) => new(double.NegativeInfinity, double.PositiveInfinity);
    double IKnowingRules.Lasts(string holder, Learned learned) => Fades;
}

/// <summary>What a save keeps of it.</summary>
/// <param name="Told">How many have told of you.</param>
/// <param name="Tales">What is still told.</param>
internal sealed record HearsaySave(int Told, IReadOnlyList<Relation> Tales);
