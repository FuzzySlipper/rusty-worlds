using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace RustyWorlds.Handling;

/// <summary>
/// Puts what can be done with things among the player's actions, so that the key, a typed word, a screen and a test all ask
/// for the same. Each verb is an action of its own, "open chest", from the moment the player knows of a thing that has it.
/// Before that the word is as unknown as the thing.
/// <para>"use chest" does its first use, as a tap of the key does, and "deal with chest" shows all of them, as holding it does.</para>
/// <para>What is done to something in a chest or in their own pack is asked for by its name and a number: "take apple 3", "drop
/// coin", "put all".</para>
/// </summary>
public sealed class UseActions
{
    // Every verb they have come to know, and those of them that they can ask for by name.
    private readonly HashSet<string> known = new(StringComparer.Ordinal), asked = new(StringComparer.Ordinal);
    private readonly List<string> names = ["use"];
    private readonly Actions actions;
    private readonly Sight sight;
    private readonly Uses uses;
    private readonly UseKey key;
    private readonly ActorId who;
    private readonly Search? search;

    /// <param name="actions">The list they are added to.</param>
    /// <param name="sight">What the player knows of.</param>
    /// <param name="uses">What there is to use.</param>
    /// <param name="key">Shows the list of what can be done.</param>
    /// <param name="who">The player.</param>
    /// <param name="search">What they have open, in a game where things hold things.</param>
    public UseActions(Actions actions, Sight sight, Uses uses, UseKey key, ActorId who, Search? search = null)
    {
        ArgumentNullException.ThrowIfNull(actions);
        (this.actions, this.sight, this.uses, this.key, this.who, this.search) = (actions, sight, uses, key, who, search);
        if (search is not null)
        {
            actions.Add(new("pack", "Shows what you carry.", _ => Pack(search)) { Plain = true, WhileHeld = true });
            names.Add("pack");
        }
        actions.Add(new("use", "Does the first thing there is to do with it, as a tap of the key does.", Use)
        {
            Plain = true, On = ActsOn.WhatIsSeen, Nearest = true, Fits = thing => uses.TryGet(thing.Id, out _), Refuses = asked => Refuses(asked, null), WhileHeld = true,
        });
        PlayerAction? deal = null;
        actions.Add(deal = new("deal", "Shows everything you can do with someone or something, as holding the key does.", Deal)
        {
            Plain = true, On = ActsOn.WhatIsSeen, NeedsOne = true, Fits = thing => uses.TryGet(thing.Id, out _), WhileHeld = true,
            Refuses = asked => FirstOf(asked.Id) is not null || !uses.TryGet(asked.Id!, out Usable usable) ? null
                : uses.Nothing(who, usable) with { Meant = asked.To is string to && sight.Knows(to, out Sighting one) ? actions.Instead(deal!, one.Thing) : [] },
        });
        actions.Also(Learn);
        // The key asks by name too, so a use that has the name of another action would do that one.
        uses.Offer(who, verb => asked.Contains(verb.Name) || !known.Contains(verb.Name) && actions.IsFree(verb.Name));
    }

    /// <summary>
    /// What keeps the world from going on, in a sentence, such as that it is paused, or null while it goes on or waits for the
    /// player. Nothing can be done then, and whoever asks is told so. The list still shows. It goes for things and their uses, and
    /// <see cref="Actions.Held"/> for all else the player can do.
    /// </summary>
    public Func<string?>? Held { get; init; }

    /// <summary>
    /// The same for what they carry themselves, in a game that lets them eat, put down or sort it while it is paused. Putting it down
    /// and sorting take no time, and what does lets it pass (<see cref="PlayTime.Begins"/>). Left out, it is the same as for all else.
    /// </summary>
    public Func<string?>? HeldFromPack { get; init; }
    internal string? HeldForTheirOwn => (HeldFromPack ?? Held)?.Invoke();

    /// <summary>Optional radial placement for portion verbs (such as "take" or "put") learned from containers. Null puts none on the radial by itself.</summary>
    public Func<Verb, RadialPlace?>? Radial { get; init; }

    /// <summary>
    /// Why the player can't do this with a thing now, or null when they can: the answer that the key and a typed word would get,
    /// for the words that are shown.
    /// </summary>
    /// <param name="thing">The thing, by <see cref="Thing.Id"/>.</param>
    /// <param name="verb">The use, or null for the first there is.</param>
    public Refusal? WouldRefuse(string thing, string? verb = null) => Held?.Invoke() is string held ? new(RefusalKind.QuestionWaiting, held) : uses.WouldRefuse(who, thing, verb);

    /// <summary>What the key may ask for, as of now: "use", and every verb the player has come to know.</summary>
    public IReadOnlyList<string> Names
    {
        get
        {
            // Whoever reads the list has it brought up to date.
            _ = actions.All;
            return names;
        }
    }

    /// <summary>What the list has, in words for whoever can't see it, or null when the last one asked for no list.</summary>
    public string? Came { get; private set; }

    /// <summary>The same as whole lines that can be typed, each with why it would be refused now, or null when the last one asked for no list.</summary>
    public IReadOnlyList<Offer>? Offered { get; private set; }

    /// <summary>The verbs of whatever they have come to know since this was asked before.</summary>
    private IEnumerable<PlayerAction> Learn()
    {
        List<PlayerAction> learned = [];
        foreach (Sighting one in sight.Known) if (one.InView) Take(one.Thing.Id);
        // The key may be at a thing of which the player's sight has had no look yet.
        Take(key.Pointing.At?.Id);
        Take(key.Showing);
        if (uses.PartsOf(who) is Parts own)
            foreach (IBringsUses part in own.Brings) Know(part is not HoldsThings pack ? part.Verbs : pack.OfTheirOwn is Verb drops ? [drops] : []);
        return learned;

        void Take(string? id)
        {
            if (id is not null && uses.TryGet(id, out Usable usable) && usable.Actor.TryGet(out Parts? parts)) Of(parts.Offers);
        }

        void Of(IEnumerable<IUsePart> parts)
        {
            foreach (IUsePart part in parts) Know(part.Verbs);
        }

        void Know(IReadOnlyList<Verb> verbs)
        {
            foreach (Verb verb in verbs)
            {
                if (!known.Add(verb.Name)) continue;
                if (actions.NoName(verb.Name) is string why)
                {
                    uses.Rules.Warn($"The player isn't offered the use '{verb.Name}'. {why}");
                    continue;
                }
                learned.Add(ActionOf(verb));
                names.Add(verb.Name);
                asked.Add(verb.Name);
            }
        }
    }

    private PlayerAction ActionOf(Verb verb) => search is null || !verb.Portions
        ? new(verb.Name, verb.Says, asked => Begin(asked, verb.Name))
        {
            On = ActsOn.WhatIsSeen, Nearest = true, Takes = verb.Takes, Fits = thing => Has(thing.Id, verb), Refuses = asked => Refuses(asked, verb.Name), WhileHeld = true,
        }
        : new(verb.Name, verb.Says, asked => Begin(asked, verb, search))
        {
            On = ActsOn.WhatIsSeen, Nearest = true, Takes = verb.Takes, Fits = thing => Has(thing.Id, verb), Refuses = asked => Refuses(asked, verb, search), WhileHeld = true,
            Choices = () => search.Names(verb),
            Much = new("how many", 1) { Available = choice => search.Available(verb, choice) },
            Minded = asked => search.IsMinded(verb, asked.To, asked.Much),
            Radial = Radial?.Invoke(verb),
            Unknown = word => $"There is no '{word}' here to {verb.Name}.",
        };

    /// <summary>A name without an identity is one of what they have open or carry.</summary>
    private Refusal? Refuses(in Asked asked, Verb verb, Search search)
    {
        if (asked.Much is double much && much != Math.Floor(much)) return new(RefusalKind.NoSuchCommand, "Say a whole number of them.");
        if (asked.Id is not null) return asked.Much is null ? Refuses(asked, verb.Name) : new(RefusalKind.NoSuchCommand, "You can't say how many of that.");
        if (asked.To is not string name)
            return search.Names(verb).ToArray() is { Length: > 0 } these ? new(RefusalKind.WhichOne, $"Say what to {verb.Name}.") { Meant = these } : new(RefusalKind.TooFar, $"There is nothing here to {verb.Name}.");
        Named? found = search.Find(verb, name, asked.Much);
        return (found is Named { Thing: string about } && about == uses.IdOf(who) ? HeldForTheirOwn : Held?.Invoke()) is string held ? new(RefusalKind.QuestionWaiting, held)
            : found is Named named ? uses.WouldRefuse(who, named)
            : asked.Much is not null && Search.IsAll(name) ? new(RefusalKind.NoSuchCommand, $"Say how many of one thing, or \"{verb.Name} {Search.All}\" without a number.")
            : new(RefusalKind.Changed, "It isn't there any more.");
    }

    private void Begin(in Asked asked, Verb verb, Search search)
    {
        if (asked.Id is not null)
        {
            Begin(asked, verb.Name);
            return;
        }
        if (search.Find(verb, asked.To!, asked.Much) is Named named) Begin(named);
        else key.Close();
    }

    /// <summary>Does what somebody was told they would do with what they carry or have open.</summary>
    internal void Begin(in Named named)
    {
        key.Close();
        (Came, Offered) = (null, null);
        uses.Begin(who, named);
    }

    /// <summary>What came of something that is done with the pack besides, in words.</summary>
    internal void Say(string what)
    {
        key.Close();
        (Came, Offered) = (what, null);
    }

    private void Pack(Search search)
    {
        key.Close();
        if (search.ShowPack() is Refusal refusal) (Came, Offered) = (refusal.Why, null);
        else (Came, Offered) = (search.SaysPack(), search.Lines());
    }

    private Refusal? Refuses(in Asked asked, string? verb) => asked.Id is string id ? WouldRefuse(id, verb) : new(RefusalKind.TooFar, "There is nothing of that kind within your reach.");

    private void Use(Asked asked)
    {
        if (FirstOf(asked.Id) is { Minded: true }) Deal(asked);
        else Begin(asked, null);
    }

    private void Begin(in Asked asked, string? verb)
    {
        key.Close();
        (Came, Offered) = (null, null);
        uses.Begin(who, asked.Id!, verb);
        // They have looked into it.
        if (search is { IsOpen: true } && search.Showing == asked.Id) (Came, Offered) = (search.Says(asked.To ?? "It"), search.Lines());
    }

    private void Deal(Asked asked)
    {
        string thing = asked.Id!, to = asked.To ?? thing;
        key.Show(thing);
        Offered = [.. key.Shown.Select(use => new Offer($"{use.Verb.Name} {to}", use.Words) { Refused = WouldRefuse(thing, use.Verb.Name)?.Why })];
        Came = $"{asked.To ?? "It"}: {string.Join(", ", key.Shown.Select(use => $"{use.Verb.Name}{(use.Minded ? ", which somebody would mind" : "")}{(use.WhyNot is string why ? $" ({why})" : "")}"))}.";
    }

    private Use? FirstOf(string? id)
    {
        if (id is null || !uses.TryGet(id, out Usable usable)) return null;
        List<Use> offered = [];
        uses.Of(who, usable, offered);
        return offered.Count == 0 ? null : offered[0];
    }

    /// <summary>Whether a thing has this verb, or the player brings it to such a thing.</summary>
    private bool Has(string id, Verb verb)
    {
        if (!uses.TryGet(id, out Usable usable)) return false;
        if (usable.Actor.TryGet(out Parts? parts) && parts.Offers.Exists(part => part.Verbs.Any(one => one.Name == verb.Name))) return true;
        List<Use> offered = [];
        uses.Of(who, usable, offered);
        return offered.Exists(use => use.Verb.Name == verb.Name);
    }
}
