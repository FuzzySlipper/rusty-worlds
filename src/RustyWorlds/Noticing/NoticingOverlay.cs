using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;

namespace RustyWorlds.Noticing;

/// <summary>
/// Everybody who can notice something: which way they look, what they have taken in of each thing and how far that is from knowing, and where they
/// think it is. Orange is uneasy, red knows, and grey has their eyes shut.
/// </summary>
/// <param name="noticing">Who has taken in what.</param>
/// <param name="name">What somebody or something is called, by the names the noticing goes by. Left out, it is those.</param>
/// <param name="reach">How far off somebody is drawn, in metres.</param>
public sealed class NoticingOverlay(Noticing noticing, Func<string, string>? name = null, float reach = 60) : IOverlay
{
    /// <summary>How high above the eyes the first line hangs, so that <c>people</c> has room below it, how far above it the next, and how long a full bar is, in metres.</summary>
    private const float First = .8f, Next = .25f, Bar = .5f;

    public string Name => "noticing";
    public string Shows => "Which way everybody looks, how much they have taken in of what, and where they think it is.";

    public void Draw(Drawing on)
    {
        foreach (Watcher one in noticing.Watching())
        {
            Vector3 eyes = one.From.Eyes;
            if (!on.IsNear(eyes, reach)) continue;
            Aware[] all = [.. noticing.Of(one.Id).OrderByDescending(aware => aware.How).ThenByDescending(aware => aware.Share)];
            Color ink = all.Length > 0 && all[0].How != Awareness.Unaware ? InkOf(all[0].How) : one.Looks ? Ink.People : Ink.Quiet;
            if (one.Looks) on.Line(eyes, eyes + one.From.Forward * 1.5f, ink);
            Vector3 over = eyes + Vector3.UnitY * First, bar = over - Vector3.UnitY * (Bar + .05f);
            string shut = one.Looks ? "" : ", eyes shut";
            if (all.Length == 0)
            {
                on.Words(over, $"{Called(one.Id)}: nothing{shut}", Ink.Quiet);
                continue;
            }
            on.Line(bar, bar + Vector3.UnitY * Bar, Ink.Quiet);
            on.Line(bar, bar + Vector3.UnitY * (Bar * all[0].Share), ink);
            for (int i = 0; i < all.Length; i++)
            {
                Aware aware = all[i];
                // What they know or fear the most is the lowest, next to their head.
                on.Words(over + Vector3.UnitY * (Next * i), $"{Called(one.Id)}: {Called(aware.Of)}, {WhatTheySense.HowFar(aware)}{shut}", aware.How == Awareness.Unaware ? Ink.Quiet : InkOf(aware.How));
                if (aware.How == Awareness.Unaware) continue;
                on.Line(eyes, aware.Where, InkOf(aware.How));
                on.Mark(aware.Where, .3f, InkOf(aware.How));
            }
        }
    }

    private string Called(string id) => name?.Invoke(id) ?? id;
    private static Color InkOf(Awareness how) => how == Awareness.Knows ? Ink.Refused : Ink.Coming;
}
