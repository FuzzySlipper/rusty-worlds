using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace RustyWorlds.Noticing;

/// <summary>
/// Has it told what somebody has taken in, when a developer asks about them: how far they are from knowing, what gave it away, and whether they would
/// notice the player as things are now.
/// </summary>
/// <param name="noticing">Who has taken in what.</param>
/// <param name="watcher">Under which name somebody notices things, or null for whoever doesn't.</param>
/// <param name="player">What the player is called there, or null to leave out whether they would be noticed now.</param>
public sealed class WhatTheySense(Noticing noticing, Func<ActorId, string?> watcher, string? player = null) : IExplains
{
    public void Explain(Inspected of)
    {
        if (watcher(of.Who) is not string who) return;
        foreach (Aware one in noticing.Of(who).OrderByDescending(one => one.How).ThenByDescending(one => one.Share))
        {
            string since = one.How == Awareness.Uneasy ? $" since {of.Time(one.Since)}" : "", why = one.Why is Reason came ? $". It was {(came.How == How.Felt ? "felt" : came.How == How.Heard ? "heard" : "seen")} from {came}" : "";
            of.Add(About.Senses, $"{one.Of}: {HowFar(one)}{since}, last at {Point(one.Where)}{why}");
        }
        if (player is null || who == player || noticing.HowMuch(who, player) == Awareness.Knows) return;
        if (noticing.Explain(who, player) is not Reason now)
        {
            if (of.Actor is not null) of.Add(About.Senses, $"{player} as things are now: nothing that they mind");
            return;
        }
        Taking by = noticing.TakingOf(who);
        double each = now.Comes - by.Fades, left = now.Enough - (noticing.Of(who, player)?.Sum ?? 0);
        of.Add(About.Senses, string.Create(CultureInfo.InvariantCulture,
            $"{player} as things are now: {now}. That is {now.Comes:0.###} a second and {by.Fades:0.###} fades, so {(each <= 0 ? "they never know" : $"they know in {Math.Max(by.Warns, left / each):0.0} s")}"));
    }

    /// <summary>How far somebody has got with a thing, in a few words.</summary>
    internal static string HowFar(Aware one) => one.How == Awareness.Knows ? "knows" : string.Create(CultureInfo.InvariantCulture, $"{(one.How == Awareness.Uneasy ? "uneasy, " : "")}{one.Share * 100:0} %");

    private static string Point(Vector3 at) => string.Create(CultureInfo.InvariantCulture, $"{at.X:0.0} {at.Y:0.0} {at.Z:0.0}");
}
