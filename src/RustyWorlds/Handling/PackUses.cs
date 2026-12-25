using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>What a game decides about using what somebody carries: which thing is eaten, read or lit, how long that takes, and what comes of it.</summary>
public interface IPackUseRules
{
    /// <summary>Every verb it may ever offer. Each is done to what a container holds (<see cref="Verb.Portions"/>), and what is used up by it goes <see cref="Verb.OneAtATime"/>.</summary>
    IReadOnlyList<Verb> Verbs { get; }

    /// <summary>
    /// Adds what can be done with one thing of their own, the plainest first, and why not now: "You aren't hurt." How long it
    /// takes (<see cref="Use.Keeps"/>, <see cref="Use.Takes"/>) is said for one of it. How many they mean is in
    /// <see cref="Asking.What"/>. As many are used up and take their time, so when fewer would do as much, say that here: "One is
    /// enough." It is asked as often as <see cref="IOffersUses.Offer"/>, so it changes nothing and makes nothing new.
    /// </summary>
    void Offer(in Asking asking, in Lot lot, List<Use> uses);

    /// <summary>
    /// Does it, with so many of it at once. Null when that is done, or in a sentence why it came to nothing, such as a torch that
    /// finds no place to stand. Then nothing is used up. It is still in the pack while this runs.
    /// </summary>
    string? Do(in Asking asking, Verb verb, in Lot lot, ulong many);

    /// <summary>Whether it is gone afterwards. An apple is and a book isn't.</summary>
    bool UsesUp(Verb verb, in Lot lot) => true;
}

/// <summary>
/// The part of whoever can use what they carry, beside putting it down or giving it away: eat it, drink it, read it, light it.
/// <para>They use the one they chose, their own first, and are told when it isn't there any more. It is used up only once it has
/// done something, and what came of it may take it itself, as a quest does that wanted it: nobody pays twice. Whoever has to know of it hears afterwards (<see cref="IUseRules.Told"/>), also when that was the last one.</para>
/// <para>So many at once take so many times as long as one.</para>
/// </summary>
/// <param name="contents">What everybody carries.</param>
/// <param name="rules">What the game decides.</param>
public sealed class PackUses(Contents contents, IPackUseRules rules) : IBringsUses
{
    public IReadOnlyList<Verb> Verbs => rules.Verbs;

    public void Bring(in Asking asking, List<Use> uses)
    {
        if (!asking.OfTheirOwn || asking.What is not { Of: Lot lot } some) return;
        rules.Offer(asking, lot, uses);
        for (int i = 0; i < uses.Count; i++)
        {
            // What another part has offered already has its part.
            if (uses[i] is not { By: null } use) continue;
            uses[i] = use with { Takes = use.Takes * some.Many, Keeps = use.Keeps * some.Many, WhyNot = use.WhyNot ?? contents.Short(asking) ?? Kept(asking, use.Verb, lot, some.Many) };
        }
    }

    public string? Do(in Asking asking, Verb verb)
    {
        if (asking.What is not { Of: Lot lot } some) return "Say what you mean.";
        if (Contents.PackOf(asking.By) is not HoldsThings pack || !pack.TryFind(lot, out lot)) return "It isn't there any more.";
        bool usesUp = rules.UsesUp(verb, lot);
        if (rules.Do(asking, verb, lot, some.Many) is string why) return why;
        if (!usesUp) return null;
        ulong left = pack.TryFind(lot, out Lot now) ? now.Count : 0, gone = lot.Count > left ? lot.Count - left : 0;
        if (gone >= some.Many || contents.UseUp(asking.Who, new Portion(now, some.Many - gone))) asking.Hands?.Add(new Handed(lot.Item, some.Many, lot.In, lot.In) { Stack = lot.Stack, Unique = lot.Unique });
        return null;
    }

    private string? Kept(in Asking asking, Verb verb, in Lot lot, ulong many) =>
        rules.UsesUp(verb, lot) && Contents.PackOf(asking.By) is HoldsThings pack && pack.TryFind(lot, out Lot now) ? contents.WhyKept(asking, pack, now, many) : null;
}
