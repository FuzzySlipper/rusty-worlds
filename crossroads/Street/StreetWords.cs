using System.Numerics;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>What the street says of itself to whoever can't see it.</summary>
internal static class StreetWords
{
    private const string Player = "player";

    /// <summary>That somebody saw what somebody else would mind.</summary>
    internal const string Noticed = "noticed";

    /// <summary>The houses, each where one stands before it.</summary>
    internal static readonly Thing[] Places =
    [
        new("shop", ThingKind.Place, new(-4.9f, 0, -1.5f), new(.6f, 2)),
        new("house", ThingKind.Place, new(4.9f, 0, -1.4f), new(.6f, 2)),
        new("inn", ThingKind.Place, new(-4.9f, 0, 6.6f), new(.6f, 2)),
    ];

    internal static string Time(double hour) => $"{(int)hour}:{(int)(hour % 1 * 60):00}";

    internal static string Of(UsedHow how) => how switch { UsedHow.Began => "began", UsedHow.Done => "done", UsedHow.Failed => "failed", _ => "broken off" };

    /// <summary>What changed hands, and what stayed and why.</summary>
    internal static string Of(Handover hands) => $"{StreetGoods.Say(hands.Went.Select(one => (one.Item, one.Count)))}{(hands.WhyStayed is string why ? $"|{why}" : "")}";

    /// <summary>What is heard of it by whoever doesn't see it.</summary>
    internal static string SoundOf(string verb) => verb switch { "pull" => "a heavy gate moving", "draw" => "a bucket going down a well", "kick" => "a kick against wood",
        "knock" => "a knock at a door", "break" => "somebody breaking down a door", "pick" => "a scratching in a lock", "open" or "shut" => "a door", _ => "something being used" };

    internal static string Say(Happening one)
    {
        if (one.What == "said") return one.Why!;
        if (one.What == "thud") return "A crate lands with a thud.";
        if (one.What is "barks" or "cries") return one.By is null or Sight.Someone ? "" : $"The {one.By} {(one.What == "barks" ? "barks" : "cries out")}.";
        (string by, string s) = one.By switch { Player => ("You", ""), null or Sight.Someone => ("Someone", "s"), string name => ($"The {name}", "s") };
        // What changed hands. Of a thing taken whole it is said what was in it.
        string goods = one.Why?.Split('|')[0] ?? "";
        string thing = one.Who is null or Sight.Someone ? "something" : one.Who == Player ? "you" : $"the {NameOf(one.Who)}";
        return one.What switch
        {
            "began" => $"{by} begin{s} to {Does("")}.",
            "done" => $"{by} {Does(s)}.{(one.Why?.Split('|') is [_, string stays] ? $" The rest stays: {stays}" : "")}",
            "failed" => $"Nothing comes of it: {one.Why}",
            Noticed => $"{by} see{s} {(one.Who == Player ? "you" : "it")}.",
            _ => $"{by} meant to {Does("")}, and nothing has come of it. {one.Why}",
        };

        string Does(string s) => one.With switch
        {
            "take" when one.What == "done" => one.Much is null ? $"take{s} {thing} ({goods})" : $"take{s} {goods} from {thing}",
            "take" when one.What == "began" => $"reach{s} into {thing}",
            "lift" => $"lift{s} {thing}",
            "put" when one.What == "done" => $"put{s} {goods} into {thing}",
            "drop" when one.What == "done" => $"put{s} down {goods}",
            "eat" when one.What == "done" && one.Much is not null => $"eat{s} {goods}",
            "search" when one.Who is not "bed" => one.Who is "traveller" or "keeper" or "cousin" or "neighbour" ? $"search{(s.Length > 0 ? "es" : "")} {thing}" : $"look{s} into {thing}",
            "talk" => $"talk{s} to {thing}",
            "buy" when one.What == "done" => $"buy{s} {goods} from {thing}",
            "sell" when one.What == "done" => $"sell{s} {goods} to {thing}",
            "give" when one.What == "done" => $"give{s} {goods} back to {thing}",
            "ask" => $"ask{s} {thing} for something",
            "draw" => $"draw{s} water at {thing}",
            "knock" => $"knock{s} at {thing}",
            "pick" => $"pick{s} the lock of {thing}",
            "break" => $"go{(s.Length > 0 ? "es" : "")} at {thing} with a shoulder",
            "unbar" => $"take{s} the bar off {thing}",
            "sleep" => $"lie{s} down on {thing} and sleep{s}",
            "lie" => $"lie{s} down on {thing} for a while",
            "search" => $"look{s} behind {thing}",
            _ => $"{one.With}{s} {thing}",
        };
    }

    private static string NameOf(string id) => id switch
    {
        Street.CrateLowerId or Street.CrateUpperId => "crate",
        Street.HeavyCrateId => "heavy crate",
        _ => id,
    };
}
