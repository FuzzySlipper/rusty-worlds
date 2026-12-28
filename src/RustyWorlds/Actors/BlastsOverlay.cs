using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;

namespace RustyWorlds.Actors;

/// <summary>
/// The last blast: how far it went, the three looks it took to each person and how much of it reached them, in words above their heads. A look that got there whole is
/// green, one that got through something orange, and one that was stopped red and as long as it went. What burns now is an orange ball with the seconds it has left.
/// </summary>
/// <param name="blasts">What goes off here.</param>
/// <param name="roster">Who knows how places lie in the scene, and where everybody stands now.</param>
/// <param name="reach">How far off anything is drawn, in metres.</param>
public sealed class BlastsOverlay(Blasts blasts, Roster roster, float reach = 40) : IOverlay
{
    /// <summary>How high above a head the words stand, in metres, and how far apart two lines are for each metre that they are away.</summary>
    private const float Above = .35f, Line = .043f;

    public string Name => "blasts";
    public string Shows => "The last blast, how much of it reached whom and past what, and whatever burns and is about to go off.";

    public void Draw(Drawing on)
    {
        foreach (ref readonly Lit one in blasts.Lit)
        {
            if (!roster.SameGround(on.Place, one.Place)) continue;
            Vector3 at = roster.InScene(one.Place, one.At);
            if (!on.IsNear(at, reach)) continue;
            on.Ball(at, MathF.Max(one.Of.Radius, .05f), Ink.Coming);
            on.Circle(at, one.Of.With.Reach, Ink.Coming);
            on.Words(at + Vector3.UnitY * Above, $"{one.Of.Name}, {MathF.Max(0, one.Fuse):0.0} s", Ink.Coming);
        }
        if (blasts.Last is not Burst last || !roster.SameGround(on.Place, last.Place)) return;
        Vector3 middle = roster.InScene(last.Place, last.At);
        if (!on.IsNear(middle, reach + last.Of.With.Reach)) return;
        on.Mark(middle, .2f, Ink.Refused);
        on.Circle(middle, last.Of.With.Reach, Ink.Refused);
        // Where the scene's origin has moved since, what was looked at has moved with the place.
        Vector3 moved = middle - blasts.LastMiddle;
        foreach (ref readonly BurstMet one in blasts.LastMet) Draw(on, one, moved);
    }

    private void Draw(Drawing on, in BurstMet one, Vector3 moved)
    {
        Color ink = one.Spared ? Ink.Quiet : one.Share > 0 ? Ink.Refused : Ink.Fine;
        if (!one.Spared && one.Head.From != one.Head.To)
        {
            Look(on, one.Head, moved);
            Look(on, one.Chest, moved);
            Look(on, one.Feet, moved);
        }
        if (one.Thing is Breakable thing)
        {
            on.Box(thing.Min + moved, thing.Max + moved, ink);
            on.Words(new Vector3((thing.Min.X + thing.Max.X) / 2, thing.Max.Y + Above, (thing.Min.Z + thing.Max.Z) / 2) + moved, $"{one.Share * 100:0}%", ink);
            return;
        }
        if (one.Who is not ActorId who || roster.PresenceOf(who) == Presence.Away) return;
        Standing now = roster.StandingOf(who);
        if (on.IsOwn(now.Feet, now.Body))
        {
            on.Note(Says(one), ink);
            return;
        }
        on.Body(now.Feet, now.Body, ink);
        Vector3 words = now.Feet + Vector3.UnitY * (now.Body.Height + Above);
        on.Words(words + Vector3.UnitY * (Line * MathF.Max(1, Vector3.Distance(on.At, words))), Reached(one), ink);
        on.Words(words, Harmed(one), ink);
    }

    private static string Says(in BurstMet one) => $"The last blast: {Reached(one)}, {Harmed(one)}";
    private static string Reached(in BurstMet one) => one.Spared ? "spared" : $"{one.Share * 100:0}% at {one.Away:0.0} m";
    private static string Harmed(in BurstMet one) => one.Spared || one.Share <= 0 ? "nothing" : one.Lost < 0 ? one.Why ?? "came to nothing" : $"{one.Lost:0.#} health";

    private static void Look(Drawing on, in BurstLook look, Vector3 moved) =>
        on.Line(look.From + moved, look.To + moved, look.Gets >= 1 ? Ink.Fine : look.Gets > 0 ? Ink.Coming : Ink.Refused);
}
