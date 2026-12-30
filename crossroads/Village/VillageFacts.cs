using System.Text.Json.Nodes;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace Crossroads.Village;

/// <summary>Everything there is to know of the village in words and numbers, for whoever can't see it.</summary>
internal static class VillageFacts
{
    internal static string TimeOf(double now) => $"day {(int)(now / VillageMap.Day) + 1}, {(int)VillageMap.HourOf(now):00}:{(int)(VillageMap.HourOf(now) % 1 * 60):00}";

    internal static JsonObject Of(Village village)
    {
        double now = village.Roster.Now;
        return new JsonObject
        {
            ["rules"] = village.Rules.Name,
            ["time"] = TimeOf(now),
            ["hour"] = Math.Round(VillageMap.HourOf(now), 2),
            ["night"] = VillageMap.Night(now),
            ["raining"] = Sky.Raining(now),
            ["groundWet"] = Round(village.Hours.Ground.At(now)),
            ["you"] = You(village),
            ["rest"] = Rest(village.Hours.Clock),
            ["dealings"] = Of(village.Hours.Dealings, village.Hours.Venison, now),
            ["said"] = village.Outcome,
            ["happened"] = new JsonArray([.. village.Happenings.Select(one => Told(one))]),
            ["raiders"] = village.Raiders.Count,
            ["shots"] = village.Strikes.Shots.Length,
            ["who"] = new JsonArray([.. village.Roster.Here.Select(who => Who(village, who))]),
        };
    }

    /// <summary>What the hours have done to the player.</summary>
    private static JsonObject You(Village village)
    {
        Hours hours = village.Hours;
        Standing own = village.Roster.StandingOf(village.Player);
        return new JsonObject
        {
            ["fate"] = own.Fate.ToString(),
            ["health"] = Round(village.HealthOf(village.Player)),
            ["mending"] = village.PoisonedFor(village.Player) is null,
            ["place"] = own.Place,
            ["underRoof"] = hours.Roofed,
            ["wet"] = Round(village.AmountOf(village.Player, Needs.Wet)),
            ["chill"] = Round(village.AmountOf(village.Player, Needs.Chill)),
            ["cold"] = village.Is(village.Player, Needs.Cold),
            ["fed"] = Round(village.AmountOf(village.Player, Needs.Food)),
            ["pale"] = village.Has(village.Player, Ailments.Pallor),
            ["starving"] = village.Is(village.Player, Needs.Starving),
            ["stamina"] = Round(village.AmountOf(village.Player, Needs.Stamina)),
            ["outOfBreath"] = village.Is(village.Player, Needs.Winded),
            ["tiredness"] = Round(village.AmountOf(village.Player, Needs.Tiredness)),
            ["tired"] = village.Is(village.Player, Needs.Weary),
            ["poisonedForHours"] = village.PoisonedFor(village.Player) is double left ? Round(left / Hours.Hour) : null,
            ["on"] = On(village, village.Player),
            ["pack"] = village.PackOf(village.Player).ToString(),
        };
    }

    /// <summary>What the player has going with others.</summary>
    private static JsonObject Of(Dealings dealings, Quest? venison, double now) => new()
    {
        ["roomForHours"] = dealings.RoomUntil is double room ? Round((room - now) / Hours.Hour) : null,
        ["errand"] = venison?.Until(KeepersVenison.Noon) is not null ? $"bring {KeepersVenison.Wanted} venison to the stall" : venison?.End switch { KeepersVenison.Kept => "done", KeepersVenison.TooLate => "too late", _ => null },
        ["errandForHours"] = venison?.Until(KeepersVenison.Noon) is double until ? Round((until - now) / Hours.Hour) : null,
        ["kilometres"] = dealings.Road is { } road ? Round(road.At(now)) : null,
        ["ofKilometres"] = dealings.Road is null ? null : 2 * Dealings.ToTown,
        ["goodNights"] = dealings.Nights,
        ["lessons"] = dealings.Lessons,
        ["journeys"] = dealings.Journeys,
    };

    /// <summary>What is passing, or was broken off and waits to be taken up, how much of it is left, and why it stopped. Null when nothing is.</summary>
    private static JsonObject? Rest(Clock clock) => clock.Passage is not Passage waits ? null : new JsonObject
    {
        ["doing"] = waits.Doing,
        ["hoursPassed"] = Round(waits.Passed / Hours.Hour),
        ["hoursLeft"] = waits.Left is double left ? Round(left / Hours.Hour) : null,
        ["until"] = waits.Length is not null ? null : waits.Doing switch { Hours.Journey => "home again", Hours.Lies => "you can get up", _ => "morning" },
        ["stoppedBy"] = clock.StoppedBy?.By,
        ["why"] = clock.StoppedBy?.Why,
    };

    private static JsonObject Told(Happening one) => new()
    {
        ["number"] = one.Number,
        ["time"] = TimeOf(one.At),
        ["what"] = one.What,
        ["who"] = one.Who,
        ["by"] = one.By,
        ["why"] = one.Why,
        ["said"] = VillageWords.Say(one),
    };

    private static JsonObject Who(Village village, ActorId who)
    {
        Standing standing = village.Roster.StandingOf(who);
        return new JsonObject
        {
            ["name"] = village.NameOf(who),
            ["fate"] = standing.Fate.ToString(),
            ["health"] = Round(village.HealthOf(who)),
            ["on"] = On(village, who),
            ["upInHours"] = village.HoursDown(who) is double hours ? Math.Round(hours, 2) : null,
            ["feet"] = new JsonArray(standing.Feet.X, standing.Feet.Y, standing.Feet.Z),
        };
    }

    private static double Round(double number) => Math.Round(number, 3);

    /// <summary>Everything on somebody's body: what works in them, and what they have come to be, such as cold.</summary>
    private static JsonArray On(Village village, ActorId who)
    {
        List<Sign> all = [];
        village.Bodies.List(who, all);
        return [.. all.Select(static sign => new JsonObject { ["name"] = sign.Name, ["strength"] = Round(sign.Strength), ["hoursLeft"] = sign.Left is double left ? Round(left / Hours.Hour) : null })];
    }
}
