using System.Numerics;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>What the street says of itself to whoever can't see it.</summary>
internal static class StreetWords
{
    private const string Player = "player";

    /// <summary>The houses, each where one stands before it.</summary>
    internal static readonly Thing[] Places =
    [
        new("shop", ThingKind.Place, new(-4.9f, 0, -1.5f), new(.6f, 2)),
        new("house", ThingKind.Place, new(4.9f, 0, -1.4f), new(.6f, 2)),
        new("inn", ThingKind.Place, new(-4.9f, 0, 6.6f), new(.6f, 2)),
    ];

    internal static string Time(double hour) => $"{(int)hour}:{(int)(hour % 1 * 60):00}";

    internal static string Of(UsedHow how) => how switch { UsedHow.Began => "began", UsedHow.Done => "done", UsedHow.Failed => "failed", _ => "broken off" };

    /// <summary>What is heard of it by whoever doesn't see it.</summary>
    internal static string SoundOf(string verb) => verb switch { "pull" => "a heavy gate moving", "draw" => "a bucket going down a well", "kick" => "a kick against wood",
        "knock" => "a knock at a door", "break" => "somebody breaking down a door", "pick" => "a scratching in a lock", "open" or "shut" => "a door", _ => "something being used" };

    internal static string Say(Happening one)
    {
        if (one.What == "said") return one.Why!;
        (string by, string s) = one.By switch { Player => ("You", ""), null or Sight.Someone => ("Someone", "s"), string name => ($"The {name}", "s") };
        string thing = one.Who is null or Sight.Someone ? "something" : one.Who == Player ? "you" : $"the {one.Who}";
        return one.What switch
        {
            "began" => $"{by} begin{s} to {Does("")}.",
            "done" => $"{by} {Does(s)}.",
            "failed" => $"Nothing comes of it: {one.Why}",
            _ => $"{by} meant to {Does("")}, and nothing has come of it. {one.Why}",
        };

        string Does(string s) => one.With switch
        {
            "talk" => $"talk{s} to {thing}",
            "draw" => $"draw{s} water at {thing}",
            "knock" => $"knock{s} at {thing}",
            "pick" => $"pick{s} the lock of {thing}",
            "break" => $"go{(s.Length > 0 ? "es" : "")} at {thing} with a shoulder",
            "unbar" => $"take{s} the bar off {thing}",
            "lie" => $"lie{s} down on {thing} for a while",
            "search" => $"look{s} behind {thing}",
            _ => $"{one.With}{s} {thing}",
        };
    }
}
