using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>What the street is made of that things and people have in common: who has which name, and who has hands.</summary>
internal sealed record Being(string Name, bool Hands);

/// <summary>
/// The gate in the wall. It is the one door that walking, looks and hands ask about, and a thing to point at. It is moved from
/// the lever alone, and says so.
/// </summary>
internal sealed class Gate(Vector3 min, Vector3 max) : IDoors, IOffersUses, IShows
{
    internal const ulong Key = 1;
    private static readonly Verb Open = new("open", "Opens it.");
    private readonly Door[] doors = [new(Key, min, max, Shut: true)];

    public ulong Revision { get; private set; } = 1;
    public IReadOnlyList<Door> All => doors;

    internal bool Shut
    {
        get => doors[0].Shut;
        set
        {
            if (value == Shut) return;
            doors[0] = doors[0] with { Shut = value };
            Revision++;
        }
    }

    public IReadOnlyList<Verb> Verbs { get; } = [Open];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (Shut) uses.Add(new(Open, "Shut fast") { WhyNot = "Only the lever inside the wall moves it." });
    }

    public string? Do(in Asking asking, Verb verb) => "It doesn't move.";
    public void Show(List<Fact> facts) => facts.Add(new Fact("gate", Shut ? "down" : "up", Shut ? "down, with the way shut" : "up, with the way open"));
}

/// <summary>A lid that opens and shuts.</summary>
internal sealed class Lid : IOffersUses, IKeeps, IShows
{
    private static readonly Verb Opens = new("open", "Opens it."), Shuts = new("shut", "Shuts it.");

    internal bool Open { get; private set; }

    public IReadOnlyList<Verb> Verbs { get; } = [Opens, Shuts];
    public string Part => "lid";
    public void Offer(in Asking asking, List<Use> uses) => uses.Add(Open ? new(Shuts, "Shut") : new(Opens, "Open"));

    public string? Do(in Asking asking, Verb verb)
    {
        Open = verb == Opens;
        return null;
    }

    public void Show(List<Fact> facts) => facts.Add(new Fact("lid", Open ? "open" : "shut", Open ? "open" : "shut"));
    public string? Read() => Open ? "open" : null;
    public void Restore(string kept) => Open = kept == "open";
}

/// <summary>Something written on a thing. The player reads it before they use the thing for the first time. Whoever lives here knows what it says.</summary>
internal sealed class Writing(string words, ActorId player) : IComesFirst, IKeeps
{
    private bool read;

    public string? Before(in Asking asking, Verb verb)
    {
        if (read || asking.Who != player) return null;
        read = true;
        return words;
    }

    public string Part => "writing";
    public string? Read() => read ? "read" : null;
    public void Restore(string kept) => read = kept == "read";
}

/// <summary>The bed at the inn, to lie on and to look behind.</summary>
/// <param name="hides">Whether there is still something behind it that nobody has found.</param>
/// <param name="find">Finds it.</param>
internal sealed class Bed(Func<bool> hides, Action<Asking> find) : IOffersUses
{
    private static readonly Verb Lies = new("lie", "Lies down on it for a little while.") { Takes = Verb.AtIt }, Searches = new("search", "Looks what is behind it.");
    public IReadOnlyList<Verb> Verbs { get; } = [Lies, Searches];

    public void Offer(in Asking asking, List<Use> uses)
    {
        uses.Add(new(Lies, "Lie down") { Takes = 3 });
        if (hides()) uses.Add(new(Searches, "Look behind it"));
    }

    public string? Do(in Asking asking, Verb verb)
    {
        if (verb == Searches) find(asking);
        return null;
    }
}

/// <summary>Bread in somebody's bag. With it they can feed whoever is hungry, and that comes before anything else.</summary>
internal sealed class Bread : IBringsUses
{
    private static readonly Verb Feeds = new("feed", "Gives your bread to somebody hungry.");
    public IReadOnlyList<Verb> Verbs { get; } = [Feeds];

    public void Bring(in Asking asking, List<Use> uses)
    {
        if (asking.Of.Actor.TryGet(out Hunger? hunger) && !hunger.Fed) uses.Insert(0, new(Feeds, "Feed"));
    }

    public string? Do(in Asking asking, Verb verb)
    {
        asking.Of.Actor.Get<Hunger>().Fed = true;
        asking.By.Take<Bread>();
        return null;
    }
}

/// <summary>The part of a thing that smells of food.</summary>
internal sealed record Food;

/// <summary>What an empty stomach comes to: it eats any food it can get at, for which it needs no hands.</summary>
internal sealed class Hunger(Things things) : IBringsUses
{
    internal static readonly Verb Eats = new("eat", "Eats it up.");

    internal bool Fed { get; set; }
    public IReadOnlyList<Verb> Verbs { get; } = [Eats];

    public void Bring(in Asking asking, List<Use> uses)
    {
        if (!Fed && asking.Of.Actor.Has<Food>()) uses.Insert(0, new(Eats, "Eat") { Carries = 6 });
    }

    public string? Do(in Asking asking, Verb verb)
    {
        Fed = true;
        things.Remove(asking.Of.Id);
        return null;
    }
}
