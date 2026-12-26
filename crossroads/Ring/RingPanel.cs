using System.Text.Json.Nodes;

namespace Crossroads.Ring;

/// <summary>What the page is given of the ring, beside the words that every scene has. The sliders it asks for itself.</summary>
internal static class RingPanel
{
    internal static JsonObject Write(RingScene ring, bool reach, int sounded, IEnumerable<string> events, string unseen, string states, string you)
    {
        RingFight fight = ring.Fight;
        return new()
        {
            ["scene"] = "ring",
            ["looking"] = ring.Looking,
            // Whether a blow of yours would strike him now, which the crosshair shows.
            ["reach"] = reach,
            ["revision"] = ring.Values.Revision,
            ["wrong"] = ring.Wrong,
            ["sounds"] = ring.Values.Sounds,
            // Everything that happened has a number, and the page sounds what it hasn't yet.
            ["happened"] = sounded,
            ["events"] = new JsonArray([.. events.Select(what => (JsonNode)what)]),
            // Where each draws back whom you don't see, in degrees to your right.
            ["unseen"] = unseen,
            // What each of them is doing, how much of it is over, and where that is written in the picture.
            ["states"] = states,
            // What you are at, how much of it is over, your breath in percent, whether you are out of it, how tired your guard is, and what keeps your guard down.
            ["you"] = you,
            ["thrown"] = new JsonArray(fight.YouThrown.X, fight.YouThrown.Y, fight.YouThrown.Z),
            ["blow"] = ring.Looking ? Of(fight.Last) : null,
        };
    }

    /// <summary>A blow with every moment of it, or null.</summary>
    internal static JsonObject? Of(Seen? blow) => blow is null ? null : new()
    {
        ["number"] = blow.Number, ["who"] = blow.Foe.Name, ["counts"] = $"{blow.Foe.Counts}", ["wide"] = Round(blow.Foe.Kind.Body.Radius), ["kind"] = Words.Of(blow.Blow).Says, ["came"] = $"{blow.Came}", ["says"] = blow.Says,
        ["drawn"] = Round(blow.Curve.Drawn), ["climax"] = Round(blow.Curve.Climax), ["toSide"] = Round(blow.Curve.ToSide), ["leads"] = Round(blow.Curve.Leads), ["outAt"] = Round(blow.Curve.OutAt), ["swings"] = Swing.SideOf(blow.Blow) != 0,
        ["warning"] = Round(blow.Foe.Warning), ["holds"] = Round(blow.Foe.Holds), ["hitsAt"] = Round(blow.Foe.HitsAt),
        ["committed"] = blow.Committed is double at ? Math.Round(at, 3) : null, ["ended"] = Math.Round(blow.Ended, 3),
        // Each moment: when, where he is and which way he faces, how far it counts, his hand, the tip, where you are and which way you look, and for a swing how far the blade's line and its front count.
        ["moments"] = new JsonArray([.. blow.Moments.Select(one => (JsonNode)new JsonArray(Math.Round(one.At, 3), Round(one.Foe.X), Round(one.Foe.Y), Round(one.Yaw), Round(one.Reaches),
            Round(one.Hand.X), Round(one.Hand.Y), Round(one.Tip.X), Round(one.Tip.Y), Round(one.You.X), Round(one.You.Y), Round(one.Looks),
            Round(one.Far.X), Round(one.Far.Y), Round(one.Front.X), Round(one.Front.Y), Round(one.Guard), one.Counts ? 1 : 0, one.Tired is float tired ? Round(tired) : null))]),
        // Whether you knew about him at each moment, how long no shot might hit you yet, and the others: where, whether you knew about them, and whether they had a blow under way.
        ["around"] = new JsonArray([.. blow.Moments.Select(one => (JsonNode)new JsonArray([one.Knows ? 1 : 0, Round(one.Pause), .. one.Around.SelectMany(other => (JsonNode[])[Round(other.At.X), Round(other.At.Y), other.Knows ? 1 : 0, other.Strikes ? 1 : 0])]))]),
        // A shot: where it is aimed, and whether it is meant to hit you.
        ["aimed"] = blow.Shot is { } shot ? new JsonArray(Round(shot.Aim.X), Round(shot.Aim.Z), shot.Spared is null ? 1 : 0) : null,
        // Your guard: when you asked for it and when it counted, how far it covers, what kept it down, and every moment of the key.
        ["guard"] = new JsonObject
        {
            ["asked"] = At(blow.Asked), ["counted"] = At(blow.Counted), ["down"] = At(blow.Down), ["covers"] = Round(blow.Covers), ["dice"] = blow.Diced,
            ["came"] = $"{blow.Guard}", ["tired"] = blow.Tired is float tires ? Round(tires) : null, ["cost"] = blow.Stopped is { } stop ? Round(stop.Cost) : null, ["up"] = blow.Stopped is { } held ? Round(held.Up) : null, ["off"] = Round(blow.GuardOff), ["heldBack"] = blow.HeldBack, ["keys"] = new JsonArray([.. blow.Keys.Select(one => (JsonNode)new JsonArray(Math.Round(one.At, 3), one.What))]),
        },
    };

    private static JsonNode? At(double? moment) => moment is double at ? Math.Round(at, 3) : null;
    private static double Round(float value) => Math.Round(value, 3);
}
