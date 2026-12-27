using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>
/// The last few blows and shots that didn't land, where they happened: how far each went, whom it was meant for and where they stood, what was in
/// the way, and why it missed in a few words. The last one is red and those before it are grey. Its log is on for as long as it is.
/// </summary>
/// <param name="log">Where they are kept.</param>
/// <param name="roster">Who knows how places lie in the scene, in a game that has places.</param>
/// <param name="reach">How far off one is drawn, in metres.</param>
public sealed class BlowsOverlay(StrikeLog log, Roster? roster = null, float reach = 40) : IOverlay
{
    /// <summary>What it is switched by, which its page needs too.</summary>
    internal const string Called = "blows";

    /// <summary>So many are drawn, and for so long, in seconds of the world.</summary>
    private const int Shown = 4;
    private const double Stays = 12;

    /// <summary>How high above whoever it is about the words stand, in metres.</summary>
    private const float Above = .35f;

    /// <summary>How far apart two lines are for each metre that they are away, because words are as large from afar as from near by.</summary>
    private const float Line = .043f;

    /// <summary>Where the words of those drawn before stand.</summary>
    private readonly List<Vector3> stand = [];

    public string Name => Called;
    public string Shows => "The last blows and shots that didn't land: where they went, whom they were meant for, and why they missed.";

    public void Draw(Drawing on)
    {
        log.Switch(true);
        stand.Clear();
        for (int i = log.Last.Count - 1; i >= 0 && stand.Count < Shown; i--)
        {
            LoggedStrike one = log.Last[i];
            // One that struck somebody else still says why it missed whom it was meant for.
            if (one.Why.Length == 0) continue;
            if (log.Now - one.When > Stays) break;
            if (roster is not null && !roster.SameGround(on.Place, one.Place)) continue;
            Vector3 zero = roster?.InScene(one.Place, Vector3.Zero) ?? default;
            if (!on.IsNear(zero + one.From, reach) && !on.IsNear(zero + one.To, reach)) continue;
            Draw(on, one, zero, stand.Count == 0 ? Ink.Refused : Ink.Quiet);
        }
    }

    public void Off() => log.Switch(false);

    private void Draw(Drawing on, LoggedStrike one, Vector3 zero, Color ink)
    {
        Vector3 from = zero + one.From, to = zero + one.To;
        if (one.Outline is { Count: > 1 } outline)
            for (int i = 0; i < outline.Count; i++) on.Line(zero + outline[i], zero + outline[(i + 1) % outline.Count], ink);
        else if (one.HalfArc > 0) BodiesOverlay.Swing(on, from, Facing.Yaw(to - from), Vector3.Distance(from, to), one.HalfArc, ink);
        else
        {
            on.Line(from, to, ink);
            on.Mark(to, .1f, ink);
        }
        if (one.StoppedAt is Vector3 stopped) on.Mark(zero + stopped, .3f, ink);
        // Nobody is drawn about the player who looks, and the words about them stand where it came from.
        Vector3 words = one.Stood is null ? to : new(from.X, MathF.Max(from.Y, to.Y) + 1, from.Z);
        if (one.Stood is Vector3 stood && one.Body.Height > 0)
        {
            Vector3 feet = zero + stood;
            if (!on.IsOwn(feet, one.Body))
            {
                on.Body(feet, one.Body, ink);
                words = feet + Vector3.UnitY * one.Body.Height;
            }
            if (one.StoodFirst is Vector3 first && one.Moved > LoggedStrike.AStep)
            {
                on.Mark(zero + first, .2f, Ink.Asked);
                on.Line(zero + first, feet, Ink.Asked);
            }
        }
        // Several in one spot stand one above the other, the last at the bottom.
        float line = Line * MathF.Max(1, Vector3.Distance(on.At, words));
        int before = stand.Count(other => Vector2.Distance(new(other.X, other.Z), new(words.X, words.Z)) < 1.5f);
        stand.Add(words);
        words += Vector3.UnitY * (Above + before * 2.5f * line);
        on.Words(words + Vector3.UnitY * line, one.Who, ink);
        on.Words(words, one.Says, ink);
    }
}
