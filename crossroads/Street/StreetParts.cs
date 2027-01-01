using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Days;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace Crossroads.Street;

/// <summary>What the street is made of that things and people have in common: who has which name, and who has hands.</summary>
internal sealed record Being(string Name, bool Hands);

/// <summary>When it is in the street once so much has been played.</summary>
/// <param name="Begins">The hour at which the game begins.</param>
/// <param name="SecondsAnHour">How long an hour takes.</param>
internal sealed record StreetTime(double Begins, double SecondsAnHour)
{
    /// <summary>A day takes eight minutes, and the night that somebody has to get past is slower.</summary>
    internal static readonly StreetTime Day = new(StreetLocks.Begins, StreetLocks.SecondsAnHour), Night = new(23, 45);

    internal double At(double played) => Begins + played / SecondsAnHour;

    /// <summary>How many mornings there had been when so much had been played, in seconds. A shop's shelves are filled before it opens.</summary>
    internal double Morning(double played) => Math.Floor((At(played) - StreetLocks.ShopOpens) / 24);
}

/// <summary>What the hours are in the street, and who has the key to what.</summary>
internal sealed class StreetLocks(Func<ActorId> keeper, ActorId neighbour, Func<double> now) : ILockRules
{
    internal const string Shop = "shop-door", House = "house-door";
    internal const double SecondsAnHour = 20, Begins = 9, ShopOpens = 8, ShopShuts = 20, HouseOpens = 7, HouseShuts = 21;
    internal static readonly OpeningHours ShopWindow = new(ShopOpens, ShopShuts), HouseWindow = new(HouseOpens, HouseShuts);

    internal double Hour => ShopWindow.TimeOfDay(now());
    internal bool ShopHours => ShopWindow.IsOpen(now());
    internal bool HouseHours => HouseWindow.IsOpen(now());

    /// <summary>The shop is locked once its keeper has locked it. The house goes by the hour, whether anybody is home or not.</summary>
    public bool IsLocked(KeyLock its) => its.Id == House && !HouseHours;

    public bool HasKey(in Asking asking, KeyLock its) => asking.Who == (its.Id == Shop ? keeper() : neighbour) || its.Id == House && Provisions.Has(asking.By, StreetGoods.HouseKey);

    /// <summary>Whoever picks the lock of the house has until the morning.</summary>
    public double Until(KeyLock its, bool locked) => its.Id == Shop ? double.PositiveInfinity : HouseWindow.NextOpenAfter(now());

    public string Says(in Asking asking, KeyLock its) => its.Id == Shop ? "Locked. They open at eight." : "Locked. They are up at seven.";

    /// <summary>How well somebody has to know locks to pick this one.</summary>
    internal static int Hard(KeyLock its) => its.Id == Shop ? 2 : 1;
}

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
        Use pick = new(Picks, "Pick the lock") { Takes = 2, Carries = 3, WhyNot = its.IsWorthTrying(asking.Who, Picks, Learned) ? null : "You have tried, and have learned nothing since." };
        // Before the breaking of it, which comes last.
        int last = uses.FindIndex(use => use.Verb.Name == "break");
        uses.Insert(last < 0 ? uses.Count : last, pick);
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
/// <param name="player">Who plays. Nobody else sleeps the hours away.</param>
/// <param name="sleep">Has the player sleep until the shop opens. Null at night, when they have a bed of their own.</param>
internal sealed class Bed(Func<bool> hides, Action<Asking> find, ActorId player, Action? sleep) : IOffersUses
{
    private static readonly Verb Lies = new("lie", "Lies down on it for a little while.") { Takes = Verb.AtIt }, Searches = new("search", "Looks what is behind it."), Sleeps = new("sleep", "Sleeps in it until the shop opens.");
    public IReadOnlyList<Verb> Verbs { get; } = sleep is null ? [Lies, Searches] : [Lies, Searches, Sleeps];

    public void Offer(in Asking asking, List<Use> uses)
    {
        uses.Add(new(Lies, "Lie down") { Takes = 3 });
        if (hides()) uses.Add(new(Searches, "Look behind it"));
        if (sleep is not null && asking.Who == player) uses.Add(new(Sleeps, "Sleep until morning"));
    }

    public string? Do(in Asking asking, Verb verb)
    {
        if (verb == Searches) find(asking);
        if (verb == Sleeps) sleep!();
        return null;
    }
}

/// <summary>What can be eaten out of a pack, and how long somebody chews on it.</summary>
internal sealed class Eating : IPackUseRules
{
    private static readonly Verb Eats = new("eat", "Eats one, or as many as you say.") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
    private static readonly Use Apple = new(Eats, "Eat") { Keeps = 1 }, Bread = Apple with { Keeps = 2 };

    public IReadOnlyList<Verb> Verbs { get; } = [Eats];
    public void Offer(in Asking asking, in Lot lot, List<Use> uses)
    {
        if (StreetGoods.IsFood(lot)) uses.Add(lot.Item == StreetGoods.Bread.Id ? Bread : Apple);
    }

    public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many) => null;
}

/// <summary>What somebody with bread in their pack can do for whoever is hungry.</summary>
internal sealed class Provisions(Contents contents) : IBringsUses
{
    private static readonly Verb Feeds = new("feed", "Gives your bread to somebody hungry.");
    public IReadOnlyList<Verb> Verbs { get; } = [Feeds];

    internal static bool Has(Actor who, ItemDefinition item)
    {
        if (Contents.PackOf(who) is not HoldsThings pack) return false;
        IReadOnlyList<Lot> lots = pack.Lots;
        for (int i = 0; i < lots.Count; i++) if (lots[i].Item == item.Id) return true;
        return false;
    }

    public void Bring(in Asking asking, List<Use> uses)
    {
        // Somebody hungry comes before anything else.
        if (asking.Of.Actor.TryGet(out Hunger? hunger) && !hunger.Fed && Has(asking.By, StreetGoods.Bread)) uses.Insert(0, new(Feeds, "Feed"));
    }

    public string? Do(in Asking asking, Verb verb)
    {
        if (!contents.Change(asking.Who, (edit, pack) => edit.Use(pack, StreetGoods.Bread.Id, 1))) return "There isn't enough of it.";
        asking.Of.Actor.Get<Hunger>().Fed = true;
        return null;
    }
}

/// <summary>What an empty stomach comes to: it eats any bread that lies about, bag and all, for which it needs no hands.</summary>
internal sealed class Hunger(Contents contents) : IBringsUses
{
    internal static readonly Verb Eats = new("eat", "Eats it up.");

    internal bool Fed { get; set; }
    public IReadOnlyList<Verb> Verbs { get; } = [Eats];

    public void Bring(in Asking asking, List<Use> uses)
    {
        if (!Fed && Smells(asking.Of.Actor)) uses.Insert(0, new(Eats, "Eat") { Carries = 6 });
    }

    /// <summary>Whether there is bread in something that lies about.</summary>
    internal static bool Smells(Actor thing)
    {
        if (!thing.Has<Loose>() || !thing.TryGet(out HoldsThings? its)) return false;
        IReadOnlyList<Lot> lots = its.Lots;
        for (int i = 0; i < lots.Count; i++) if (lots[i].Item == StreetGoods.Bread.Id) return true;
        return false;
    }

    public string? Do(in Asking asking, Verb verb)
    {
        ulong all = 0;
        foreach (Lot lot in asking.Of.Actor.Get<HoldsThings>().Lots) if (lot.Item == StreetGoods.Bread.Id) all += lot.Count;
        if (!contents.Change(asking.Of.Id, (edit, bag) => edit.Use(bag, StreetGoods.Bread.Id, all))) return "It can't get at it.";
        Fed = true;
        return null;
    }
}
