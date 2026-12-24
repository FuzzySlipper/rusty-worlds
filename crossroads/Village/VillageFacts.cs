using System.Text.Json.Nodes;
using RustyWorlds.Actors;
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
            ["heldBy"] = village.Hours.HeldBy,
            ["you"] = You(village),
            ["rest"] = Rest(village.Hours.Clock),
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
            ["mending"] = hours.Mending > 0,
            ["place"] = own.Place,
            ["underRoof"] = VillageMap.Roofed(own.Feet),
            ["wet"] = Round(hours.Wet.At(hours.Now)),
            ["chill"] = Round(hours.Chill),
            ["cold"] = hours.Cold,
            ["fed"] = Round(hours.Fed.At(hours.Now)),
            ["starving"] = hours.Hungry,
            ["poisonedForHours"] = hours.PoisonedUntil is double until ? Round((until - hours.Now) / Hours.Hour) : null,
            ["pack"] = village.PackOf(village.Player).ToString(),
        };
    }

    /// <summary>What was broken off and waits to be taken up, how much of it is left, and why it stopped. Null when nothing waits.</summary>
    private static JsonObject? Rest(Clock clock) => clock.Passage is not Passage waits ? null : new JsonObject
    {
        ["doing"] = waits.Doing,
        ["hoursPassed"] = Round(waits.Passed / Hours.Hour),
        ["hoursLeft"] = waits.Left is double left ? Round(left / Hours.Hour) : null,
        ["until"] = waits.Length is null ? "morning" : null,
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
        ["said"] = one.Said,
    };

    private static JsonObject Who(Village village, ActorId who)
    {
        Standing standing = village.Roster.StandingOf(who);
        return new JsonObject
        {
            ["name"] = village.NameOf(who),
            ["fate"] = standing.Fate.ToString(),
            ["health"] = Round(village.HealthOf(who)),
            ["upInHours"] = village.HoursDown(who) is double hours ? Math.Round(hours, 2) : null,
            ["feet"] = new JsonArray(standing.Feet.X, standing.Feet.Y, standing.Feet.Z),
        };
    }

    private static double Round(double number) => Math.Round(number, 3);
}
