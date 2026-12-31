using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Village;

/// <summary>What the village says of itself to whoever can't see it: who and what is here, what shows of them, and how the player is.</summary>
internal static class VillageWords
{
    internal const string InnDoor = "inn-door", Gateway = "gateway";
    internal static readonly BodySize Lying = new(.3f, .3f);

    /// <summary>What stays where it is. The counter is what can be seen of the stall from the street.</summary>
    internal static readonly Thing[] Places =
    [
        new(InnDoor, ThingKind.Place, VillageMap.Inn, new(.6f, 2.1f)),
        new(Gateway, ThingKind.Place, VillageMap.Gateway, new(1.2f, 2.4f)),
        new("stall", ThingKind.Place, VillageMap.Stall + new Vector3(0, 0, 1.2f), new(1.2f, 1)),
    ];

    /// <summary>Whoever of the village is here, for <see cref="RosterThings"/>. Only three have a name of their own.</summary>
    internal static RosterThings Everyone(Village village) => new(village.Ledger, village.Roster, village.Player, Lying, (who, actor) =>
        new Thing(village.NameOf(who), ThingKind.Someone, default, default)
        {
            Sort = actor.Get<Trade>().Kind is "guard" or "keeper" or "cousin" ? null : actor.Get<Trade>().Kind,
            Hostile = village.IsEnemy(who),
        });

    /// <summary>What anyone who sees them can tell. The window shows it too, by their colour, how they lie and the bar over the wounded.</summary>
    internal static void Describe(Village village, string id, List<Fact> facts)
    {
        if (village.Called(id) is not ActorId who || !village.Roster.TryGet(who, out Actor? actor)) return;
        Fate fate = village.Ledger.FateOf(who);
        facts.Add(new Fact("fate", fate.ToString().ToLowerInvariant(), fate switch { Fate.Down => "lies there beaten", Fate.Dead => "dead", _ => "" }));
        if (fate == Fate.Dead) return;
        double health = Math.Round(village.HealthOf(who), 2);
        facts.Add(new Fact("health", health, health < 1 && fate == Fate.Alive ? $"{health:0%} health" : ""));
        facts.Add(new Fact("hurt", health < 1, ""));
        if (village.PoisonedFor(who) is not null) facts.Add(new Fact("poisoned", true, "sick with venom"));
        if (actor.Get<Condition>().Is(Needs.Winded)) facts.Add(new Fact("winded", true, "out of breath"));
        if (village.IsEnemy(who)) facts.Add(new Fact("feeling", "hostile", ""));
        else if (village.Ledger.WhereaboutsOf(who)?.With == village.Player) facts.Add(new Fact("feeling", "with you", "with you"));
        if (RosterThings.DrawsBack(actor) is float into) facts.Add(new Fact("drawing", Math.Round(into, 2), $"has been drawing back to strike for {into:0.0} s"));
    }

    /// <summary>Why there is nothing to deal with someone about, and what there is to do instead.</summary>
    internal static string NoDealing(Village village, ActorId who) =>
        village.IsRaider(who) ? village.HasRobbers ? "Robbers make no peace. You can search the dead." : "Raiders make no peace. You can search the dead."
        : village.Ledger.FateOf(who) == Fate.Down ? "It lies beaten, but it isn't dead, and an animal can't be helped up. Once you have killed it, you can search it."
        : "It is an animal, and it lives. Once it is dead, you can search it.";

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
        State("poisoned", village.PoisonedFor(village.Player) is not null, ", and your wounds don't heal until the bite stops festering");
        State("cold", village.Is(village.Player, Needs.Cold));
        State("wet", village.Is(village.Player, Needs.Soaked));
        State("starving", village.Is(village.Player, Needs.Starving), ", and lose health every hour until you eat");
        bool pale = village.Has(village.Player, Ailments.Pallor);
        facts.Add(new Fact("pale", pale, pale ? $"you are pale, and daylight takes your health{(hours.Roofed ? ", but there is a roof over you" : "")}" : ""));
        if (village.Has(village.Player, Ailments.Spared)) facts.Add(new Fact("spared", true, "you have only just got up, and no blow hurts you for a moment"));
        State("tired", village.Is(village.Player, Needs.Weary), ", and get your breath back half as fast until you have rested");
        bool winded = village.Is(village.Player, Needs.Winded);
        facts.Add(new Fact("winded", winded, winded ? "you are out of breath, and can't strike or shoot until you have half of it back" : ""));
        string pack = village.PackOf(village.Player).ToString();
        facts.Add(new Fact("pack", pack, pack == "nothing" ? "you carry your sword and bow, and nothing else" : $"you carry your sword and bow, and {pack}"));
        if (hours.Dealings.RoomUntil is double room) facts.Add(new Fact("room", Math.Round((room - now) / Hours.Hour, 1), $"your room at the inn is paid until {VillageFacts.TimeOf(room)}"));
        if (hours.Venison?.Until(KeepersVenison.Noon) is double errand)
            facts.Add(new Fact("errand", Math.Round((errand - now) / Hours.Hour, 1), $"{KeepersVenison.Wanted} venison are wanted at the stall by {VillageFacts.TimeOf(errand)}, for {KeepersVenison.Pays} coins"));
        if (RobberOnTheMoor.Says(village) is string robber) facts.Add(new Fact("robber", hours.Robbery!.Until(RobberOnTheMoor.Dusk)!.Value, robber.TrimEnd('.')));
        if (hours.Clock.Passage is { } waits) facts.Add(new Fact("broken-off", waits.Doing, $"'rest' takes you back to your {waits.Doing}"));

        void State(string name, bool so, string more = "") => facts.Add(new Fact(name, so, so ? $"you are {name}{more}" : ""));
    }

    /// <summary>
    /// Everything that can happen in the village, by its kind, and the sentence for it. A sentence is made from what the happening
    /// says and from nothing else, so that it can tell no more than the player knows. Whatever isn't here can't be told of.
    /// </summary>
    internal static IReadOnlyDictionary<string, Func<Happening, string>> Sentences { get; } = new Dictionary<string, Func<Happening, string>>
    {
        ["weather"] = one => one.Why == "rain" ? "It begins to rain." : "The rain stops.",
        ["cold"] = one => one.Why == "cold" ? "You are wet and cold." : "You are warm again.",
        ["hunger"] = _ => "You are starving.",
        ["raw"] = _ => "You eat a piece of venison raw.",
        ["pallor"] = one => one.Why == "begins" ? "You turn pale. From now on daylight takes your health, unless there is a roof over you." : $"You can bear daylight again. It has cost you {one.Much:0%} of your health.",
        ["cell"] = one => one.Why == "begins" ? $"You are locked up for {one.Much / VillageMap.Day:0.#} days." : $"You are let out after {one.Much / VillageMap.Day:0.#} days. Nobody has anything against you now.",
        ["tired"] = one => one.Why == "tired" ? "You are tired." : "You are rested again.",
        ["winded"] = one => one.Why == "out" ? Does(one.Who, "are out of breath", "is out of breath") : Does(one.Who, "have your breath back", "has their breath back"),
        ["meal"] = one => $"You eat an {one.With}.",
        ["poison"] = one => $"The bite has stopped festering. It has cost you {one.Much:0%} of your health.",
        ["smear"] = one => one.Why == "dry" ? "The venom on your weapons has dried up." : "There is venom on your weapons, for the next wound you give.",
        ["venom"] = one => $"The venom is in {Object(one.Who)} now.",
        ["hit"] = one => one.By is string by ? $"{Subject(by)} {(by == Player ? "hit" : "hits")} {Object(one.Who)} with {one.With} for {one.Much:0%}." : $"{one.With} hurts {Object(one.Who)} for {one.Much:0%}.",
        ["miss"] = one => $"{Whose(one.By)} {one.With} " + (one.Who is string who ? $"goes wide of {Object(who)}." : one.Why switch
        {
            null => "meets nobody.",
            "too far" => "flies on and meets nobody.",
            string stopped => $"meets nobody, and is stopped by {stopped}.",
        }),
        ["down"] = one => Does(one.Who, "go down", "goes down"),
        ["up"] = one => Does(one.Who, "get up", "gets up"),
        ["death"] = one => Does(one.Who, "die", "dies"),
        ["take"] = one => $"You take {one.With} from {one.Who}.{(one.Why is null ? "" : $" {one.Why}")}",
        ["put"] = one => $"You leave {one.With} with {one.Who}.{(one.Why is null ? "" : $" {one.Why}")}",
        ["bandage"] = one => $"You put on {one.With}, and have {one.Much:0%} health.",
        ["help"] = one => $"You give {one.Who} a hand{(one.Why == "up" ? "" : ", but they still can't get up")}.",
        ["peace"] = one => $"{one.Who} makes peace with you.",
        ["company"] = one => $"{one.Who} comes with you.",
        ["parting"] = one => $"{one.Who} leaves you and goes home.",
        ["post"] = one => $"{one.Who ?? "Nobody"} keeps the {one.With} now.",
        ["stock"] = _ => "There are fresh apples at the stall.",
        ["errand"] = one => one.Why switch
        {
            "asked" => $"{(one.By is null or Sight.Someone ? "You are asked" : $"{one.By} asks you")} for {KeepersVenison.Wanted} {one.With} by noon of {VillageFacts.TimeOf(one.Much!.Value).Split(',')[0]}. Come to the stall with it, and you get {KeepersVenison.Pays} coins.",
            "kept" => $"You hand over the {one.With} at the stall, and get {KeepersVenison.Pays} coins.",
            "nobody" => $"Nobody is left at the stall who wants the {one.With}.",
            _ => $"It is too late now for the {one.With} that was wanted at the stall.",
        },
        ["robber"] = RobberOnTheMoor.Say,
        ["rent"] = one => one.Much is double until ? $"The room at the inn is yours until {VillageFacts.TimeOf(until)}." : "Your room at the inn is no longer paid for.",
        ["journey"] = one => one.Why switch { "begins" => "You set out for the town.", "given up" => "You turn back.", _ => $"You are home again after {Long(one)} on the road." },
        ["town"] = _ => "You come to the town, and a lesson there begins.",
        ["lesson"] = one => $"The lesson in the town is over, after {Long(one)}.",
        ["story"] = one => one.Why == "begins" ? "A storyteller at the inn keeps you up." : "The story is over.",
        ["rest"] = one => $"You {one.With switch { Hours.Sleep => "slept", Hours.Rests => "rested", _ => "lay there" }} for {Long(one)}.",
        ["wolf"] = one => $"{one.By} comes upon your camp.",
        ["stopped"] = one => $"Your {one.With} is broken off{(one.Much is null ? "" : $", with {Long(one)} left")}: {one.Why switch
        {
            "wolf" => $"{one.By} is at your camp",
            "cold" => "you are wet and cold",
            "hunger" => "your stomach is empty",
            "rent" => "the room is no longer yours",
            "dead" => "you die",
            _ => "you go down",
        }}.",
        ["refused"] = one => one.Why!,
    };

    private const string Player = "player";

    // An older save may still tell of a body that was searched and emptied in one.
    internal static string Say(Happening one) => one.What == "search" ? $"You search {one.Who}." : Sentences[one.What](one);
    private static string Subject(string? name) => name == Player ? "You" : name!;
    private static string Object(string? name) => name == Player ? "you" : name!;
    private static string Whose(string? name) => name == Player ? "Your" : $"{name}'s";
    private static string Does(string? name, string you, string they) => $"{Subject(name)} {(name == Player ? you : they)}.";
    private static string Long(Happening one) => $"{one.Much / Hours.Hour:0.#}{(one.Of is double of ? $" of {of / Hours.Hour:0.#}" : "")} hours";
}
