using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>
/// Tidying up in words, in a game whose pack has places (<see cref="HoldsThings.Layout"/>), counted from 1: "move bread 5" puts the
/// first pile of bread into the fifth place, or changes it with what lies there, "split bread 2" puts two of it into the next free
/// one, and "sort" does all of it. The pack needn't be open, and it is the same as with the keys (<see cref="Search.PickUp"/>).
/// <para>Nobody does anything in the world by it, so it takes no time and can be asked for whatever holds the world.</para>
/// </summary>
public sealed class PackOrder
{
    private readonly UseActions words;
    private readonly Search search;

    /// <param name="actions">The list to which the three are added.</param>
    /// <param name="words">What else can be done with things, which has the last answer in words.</param>
    /// <param name="contents">What everybody carries.</param>
    /// <param name="search">What the player has open. A pile that they don't carry is looked for there.</param>
    public PackOrder(Actions actions, UseActions words, Contents contents, Search search)
    {
        ArgumentNullException.ThrowIfNull(actions);
        (this.words, this.search) = (words, search);
        actions.Add(new("move", "Puts a pile into another place of your pack.", asked => Do(asked, (lot, place) => contents.Arrange(lot, lot.Count, place - 1)))
        {
            On = ActsOn.AChoice, NeedsOne = true, Choices = search.Piles, Much = new("which place", 1, int.MaxValue), NeedsMuch = true,
            Refuses = asked => Refuses(asked, (lot, place) => contents.WhyNotThere(lot, lot.Count, place - 1)), WhileHeld = true, Plain = true,
        });
        actions.Add(new("split", "Puts so many of a pile into the next free place.", asked => Do(asked, (lot, many) => contents.Divide(lot, (ulong)many)))
        {
            On = ActsOn.AChoice, NeedsOne = true, Choices = search.Piles, Much = new("how many", 1, int.MaxValue), NeedsMuch = true,
            Refuses = asked => Refuses(asked, (lot, many) => contents.WhyNotDivide(lot, (ulong)many)), WhileHeld = true, Plain = true,
        });
        actions.Add(new("sort", "Sorts your pack.", _ => Sort())
        {
            Refuses = _ => search.PackHasPlaces ? null : new(RefusalKind.AgainstTheRules, "Your pack has no places."), WhileHeld = true, Plain = true,
        });
    }

    private Refusal? Refuses(in Asked asked, Func<Lot, int, string?> why)
    {
        double much = asked.Much!.Value;
        if (much != Math.Floor(much)) return new(RefusalKind.NoSuchCommand, "Say a whole number.");
        return search.Pile(asked.To!) is not Lot lot ? new(RefusalKind.Changed, "It isn't there any more.") : why(lot, (int)much) is string no ? new(RefusalKind.AgainstTheRules, no) : null;
    }

    private void Do(in Asked asked, Func<Lot, int, string?> what)
    {
        if (search.Pile(asked.To!) is Lot lot) words.Say(what(lot, (int)asked.Much!.Value) ?? search.SaysPlaces(lot));
    }

    private void Sort()
    {
        search.SortPack();
        words.Say(search.SaysPlaces(null));
    }
}
