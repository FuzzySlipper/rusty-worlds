using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;


namespace Crossroads.Street;

/// <summary>What the street is made of that things and people have in common: who has which name, and who has hands.</summary>
internal sealed record Being(string Name, bool Hands);

/// <summary>What the hours are in the street, and who has the key to what. The street's day takes eight minutes.</summary>
internal sealed class StreetLocks(ActorId keeper, ActorId neighbour, Func<double> now) : ILockRules
{
    internal const string Shop = "shop-door", House = "house-door";
    internal const double SecondsAnHour = 20, Begins = 9, ShopOpens = 8, ShopShuts = 20, HouseOpens = 7, HouseShuts = 21;

    internal double Hour => now() % 24;
    internal bool ShopHours => Hour is >= ShopOpens and < ShopShuts;
    internal bool HouseHours => Hour is >= HouseOpens and < HouseShuts;

    /// <summary>The shop is locked once its keeper has locked it. The house goes by the hour, whether anybody is home or not.</summary>
    public bool IsLocked(KeyLock its) => its.Id == House && !HouseHours;

    public bool HasKey(in Asking asking, KeyLock its) => asking.Who == (its.Id == Shop ? keeper : neighbour) || its.Id == House && asking.By.Has<HouseKey>();

    /// <summary>Whoever picks the lock of the house has until the morning.</summary>
    public double Until(KeyLock its, bool locked)
    {
        if (its.Id == Shop) return double.PositiveInfinity;
        double morning = Math.Floor(now() / 24) * 24 + HouseOpens;
        return morning > now() ? morning : morning + 24;
    }

    public string Says(in Asking asking, KeyLock its) => its.Id == Shop ? "Locked. They open at eight." : "Locked. They are up at seven.";

    /// <summary>How well somebody has to know locks to pick this one.</summary>
    internal static int Hard(KeyLock its) => its.Id == Shop ? 2 : 1;
}

/// <summary>The neighbour's spare key, in somebody's pocket.</summary>
internal sealed record HouseKey;

/// <summary>A few bent wires in the player's pocket. Every lock they pick teaches them something.</summary>
/// <param name="learned">How many that were.</param>
internal sealed class Lockpicks(int learned) : IBringsUses
{
    private static readonly Verb Picks = new("pick", "Picks the lock.") { Takes = Verb.AtIt };

    internal int Learned { get; private set; } = learned;
    public IReadOnlyList<Verb> Verbs { get; } = [Picks];

    public void Bring(in Asking asking, List<Use> uses)
    {
        if (!asking.Of.Actor.TryGet(out KeyLock? its) || !its.Locked || asking.Of.Actor.TryGet(out Openable? door) && !door.Shut) return;
        Use pick = new(Picks, "Pick the lock") { Takes = 2, Carries = 3, Minded = true, WhyNot = its.IsWorthTrying(asking.Who, Picks, Learned) ? null : "You have tried, and have learned nothing since." };
        // Before the breaking of it, which comes last.
        int last = uses.Count > 0 && uses[^1].Minded ? uses.Count - 1 : uses.Count;
        uses.Insert(last, pick);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        KeyLock its = asking.Of.Actor.Get<KeyLock>();
        if (Learned + 1 < StreetLocks.Hard(its))
        {
            its.Failed(asking.Who, verb, Learned);
            return "This lock is beyond you. An easier one might teach you how.";
        }
        Learned++;
        its.Turn(locked: false);
        return null;
    }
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
