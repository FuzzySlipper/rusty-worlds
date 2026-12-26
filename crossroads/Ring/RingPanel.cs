using System.Text.Json.Nodes;

namespace Crossroads.Ring;

/// <summary>What the page is given of the ring, beside the words that every scene has. The sliders it asks for itself.</summary>
internal static class RingPanel
{
    internal static JsonObject Write(RingScene ring, bool reach, int sounded, IEnumerable<string> events, string unseen, string states)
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
            // Where one draws back whom you don't see, in degrees to your right, or null.
            ["unseen"] = unseen.Length > 0 ? int.Parse(unseen, System.Globalization.CultureInfo.InvariantCulture) : null,
            // What each of them is doing, how much of it is over, and where that is written in the picture.
            ["states"] = states,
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
            Round(one.Far.X), Round(one.Far.Y), Round(one.Front.X), Round(one.Front.Y)))]),
    };

    private static double Round(float value) => Math.Round(value, 3);
}
