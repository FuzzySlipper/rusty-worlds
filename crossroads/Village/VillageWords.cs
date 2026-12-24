using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Village;

/// <summary>What the village says of itself to whoever can't see it: who and what is here, what shows of them, and how the player is.</summary>
internal static class VillageWords
{
    internal const string InnDoor = "inn-door", Gateway = "gateway";
    private static readonly BodySize Lying = new(.3f, .3f);

    /// <summary>What stays where it is. The counter is what can be seen of the stall from the street.</summary>
    private static readonly Thing[] Places =
    [
        new(InnDoor, ThingKind.Place, VillageMap.Inn, new(.6f, 2.1f)),
        new(Gateway, ThingKind.Place, VillageMap.Gateway, new(1.2f, 2.4f)),
        new("stall", ThingKind.Place, VillageMap.Stall + new Vector3(0, 0, 1.2f), new(1.2f, 1)),
    ];

    internal static void About(Village village, List<Thing> things)
    {
        things.AddRange(Places);
        foreach (ActorId who in village.Roster.Here)
        {
            if (who == village.Player || !village.Roster.TryGet(who, out Actor? actor) || actor.Has<OutOfSight>()) continue;
            Standing standing = village.Roster.StandingOf(who);
            bool up = standing.Fate == Fate.Alive;
            things.Add(new Thing(village.NameOf(who), standing)
            {
                Body = up ? standing.Body : Lying,
                Hostile = up && village.IsEnemy(who),
                InCompany = village.Ledger.WhereaboutsOf(who)?.With == village.Player,
                Attacks = up && Drawing(actor) is not null && actor.Get<Doing>().At == village.Player,
            });
        }
    }

    /// <summary>What anyone who sees them can tell. The window shows it too, by their colour, how they lie and the bar over the wounded.</summary>
    internal static void Describe(Village village, string name, List<Fact> facts)
    {
        if (village.Called(name) is not ActorId who || !village.Roster.TryGet(who, out Actor? actor)) return;
        Fate fate = village.Ledger.FateOf(who);
        facts.Add(new Fact("fate", fate.ToString().ToLowerInvariant(), fate switch { Fate.Down => "lies there beaten", Fate.Dead => "dead", _ => "" }));
        if (fate == Fate.Dead) return;
        double health = Math.Round(village.HealthOf(who), 2);
        facts.Add(new Fact("health", health, health < 1 && fate == Fate.Alive ? $"{health:0%} health" : ""));
        facts.Add(new Fact("hurt", health < 1, ""));
        if (village.IsEnemy(who)) facts.Add(new Fact("feeling", "hostile", ""));
        else if (village.Ledger.WhereaboutsOf(who)?.With == village.Player) facts.Add(new Fact("feeling", "with you", "with you"));
        if (Drawing(actor) is float into) facts.Add(new Fact("drawing", Math.Round(into, 2), $"has been drawing back to strike for {into:0.0} s"));
    }

    /// <summary>What the player knows of themselves, the hour and the weather.</summary>
    internal static void Here(Village village, List<Fact> facts)
    {
        Hours hours = village.Hours;
        double now = hours.Now;
        facts.Add(new Fact("hour", Math.Round(VillageMap.HourOf(now), 2), VillageFacts.TimeOf(now)));
        facts.Add(new Fact("raining", Sky.Raining(now), Sky.Raining(now) ? "it rains" : ""));
        facts.Add(new Fact("place", VillageMap.PlaceAt(village.Roster.StandingOf(village.Player).Feet), ""));
        Fate fate = village.Ledger.FateOf(village.Player);
        double health = Math.Round(village.HealthOf(village.Player), 2);
        facts.Add(new Fact("fate", fate.ToString().ToLowerInvariant(), fate switch { Fate.Down => "you are down", Fate.Dead => "you are dead", _ => "" }));
        if (fate != Fate.Dead) facts.Add(new Fact("health", health, $"you have {health:0%} health"));
        State("poisoned", hours.PoisonedUntil is not null);
        State("cold", hours.Cold);
        State("wet", hours.Wet.At(now) > .3);
        State("starving", hours.Hungry);
        string pack = village.PackOf(village.Player).ToString();
        facts.Add(new Fact("pack", pack, $"you carry {pack}"));
        if (hours.Dealings.RoomUntil is double room) facts.Add(new Fact("room", Math.Round((room - now) / Hours.Hour, 1), $"your room at the inn is paid until {VillageFacts.TimeOf(room)}"));
        if (hours.Dealings.ErrandUntil is double errand)
            facts.Add(new Fact("errand", Math.Round((errand - now) / Hours.Hour, 1), $"the keeper wants {Dealings.Wanted} venison by {VillageFacts.TimeOf(errand)}"));
        if (hours.Clock.Passage is { } waits) facts.Add(new Fact("broken-off", waits.Doing, $"you can go back to your {waits.Doing}"));

        void State(string name, bool so) => facts.Add(new Fact(name, so, so ? $"you are {name}" : ""));
    }

    /// <summary>For how long someone has been drawing back to strike or shoot, or null when they aren't.</summary>
    private static float? Drawing(Actor actor) => actor.TryGet(out Doing? doing) && doing.Attack is Attack attack && doing.Into < attack.WindUp ? doing.Into : null;
}
