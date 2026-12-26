using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>
/// The places of the player's pack, in a game where a pack has some (<see cref="Container.Slots"/>). They are counted from 1, and
/// "use place 3" does the plainest thing there is to do with what lies in the third, with one of it: it is eaten, read or lit.
/// It is never put down for that.
/// <para>What is used comes from that very place, also when there is more of the same in another.</para>
/// </summary>
public sealed class PackPlaces
{
    /// <summary>The action's name. Typed it may be two words.</summary>
    public const string Name = "use-place";

    private readonly UseActions words;
    private readonly Uses uses;
    private readonly ActorId who;
    private readonly List<Use> offered = [];

    /// <param name="actions">The list to which "use-place" is added.</param>
    /// <param name="words">What else can be done with things. When nothing can be done with the pack, that goes for its places too.</param>
    /// <param name="uses">What there is to use.</param>
    /// <param name="who">The player.</param>
    public PackPlaces(Actions actions, UseActions words, Uses uses, ActorId who)
    {
        ArgumentNullException.ThrowIfNull(actions);
        (this.words, this.uses, this.who) = (words, uses, who);
        actions.Add(new(Name, "Uses one of what lies in that place of your pack.", Begin)
        {
            Much = new("which place", 1), NeedsMuch = true, Takes = Verb.AtIt, Refuses = Refuses, WhileHeld = true,
        });
    }

    /// <summary>How many places the pack has.</summary>
    public int Count => Pack?.Container.Slots?.Count ?? 0;

    /// <summary>What lies in a place, or null when nothing does.</summary>
    public Lot? At(int place)
    {
        if (place < 1 || Pack is not HoldsThings pack || pack.Container.Slots is not { } slots || place > slots.Count) return null;
        if (!pack.IsList) return pack.Places[place - 1];
        IReadOnlyList<Lot> lots = pack.Lots;
        for (int i = 0; i < lots.Count; i++) if (lots[i].Stack == slots[place - 1]) return lots[i];
        return null;
    }

    /// <summary>In which place a pile lies, or null for what has none, such as a pile of somebody else's.</summary>
    internal int? PlaceOf(in Lot lot)
    {
        for (int place = 1; place <= Count; place++) if (At(place) is Lot there && there.Is(lot)) return place;
        return null;
    }

    /// <summary>All that lies in one place goes to another, in exchange for what lies there. False when it can't.</summary>
    internal bool Shift(int from, int to) => Pack is HoldsThings pack && At(from) is Lot lot && pack.Shift(lot, to - 1);

    private HoldsThings? Pack => uses.Asks(who) is Actor self ? Contents.PackOf(self) : null;

    /// <summary>
    /// The same request, but for what lies there now and nothing else. If it has gone by the time this is asked for, such as while
    /// a press waits for the end of a blow, nothing happens and they are told.
    /// </summary>
    internal Asked Meaning(in Asked asked) => asked is { Do: Name, Id: null, Much: double place } && At((int)place) is Lot lot ? asked with { Id = IdOf(lot) } : asked;

    private static string IdOf(in Lot lot) => lot.Unique is EntityId one ? $"{one}" : lot.Item.Value;

    private Refusal? Refuses(Asked asked)
    {
        double place = asked.Much!.Value;
        if (place != Math.Floor(place) || place > Count) return new(RefusalKind.NoSuchCommand, Count == 0 ? "Your pack has no places." : $"Your pack has the places 1 to {Count}.");
        if (words.HeldForTheirOwn is string held) return new(RefusalKind.QuestionWaiting, held);
        if (At((int)place) is not Lot lot) return asked.Id is null ? new(RefusalKind.NothingByThatName, $"Nothing lies in place {place} of your pack.") : new(RefusalKind.Changed, "It isn't there any more.");
        if (asked.Id is string meant && meant != IdOf(lot)) return new(RefusalKind.Changed, "Something else lies there now.");
        return Plainest(lot) is Named named ? uses.WouldRefuse(who, named) : new(RefusalKind.AgainstTheRules, "You can't use that.");
    }

    private void Begin(Asked asked)
    {
        if (At((int)asked.Much!.Value) is Lot lot && Plainest(lot) is Named named) words.Begin(named);
    }

    private Named? Plainest(in Lot lot)
    {
        if (Pack is not HoldsThings pack || uses.IdOf(who) is not string self || !uses.TryGet(self, out Usable usable)) return null;
        Portion one = new(lot, 1);
        uses.Of(who, usable, offered, one);
        foreach (Use use in offered)
            if (use.Verb.Name != pack.OfTheirOwn?.Name) return new Named(self, usable.Actor.Entity, use.Verb, use.Words, use.Minded) { What = one };
        return null;
    }
}
