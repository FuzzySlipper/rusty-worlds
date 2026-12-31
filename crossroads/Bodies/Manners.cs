using System.Numerics;
using System.Runtime.InteropServices;
using RustyWorlds.Settling;
using RustyWorlds.Walking;

namespace Crossroads.Bodily;

/// <summary>What somebody has to do with the player's talking: nothing, or they are the one who speaks, or who is spoken to.</summary>
internal enum WithPlayer { Nothing, Speaks, Listens }

/// <summary>
/// What people do with their hands and heads while they stand or sit together: one of two speaks and the other listens and nods now and then, and whoever was there first may wave to one who comes.
/// It only shows them. What is said, and who is with whom, is the scene's, and nothing here is saved.
/// </summary>
internal sealed class Manners
{
    /// <summary>How near two are who talk, and how near is whoever is waved to, in metres.</summary>
    private const float Near = 2.6f, Hails = 7;
    /// <summary>For how long somebody has to have stood still before they talk, in seconds, and what counts as still, in metres.</summary>
    private const double Settles = 1.2;
    private const float Still = .03f;
    /// <summary>How far to the side of where they face the other may be, in radians, and how far they turn their head to them. Their feet stay as they are.</summary>
    private const float Beside = 1.75f, Neck = 1.1f;
    /// <summary>How long one waves, in seconds, and to one of how many who come.</summary>
    private const double Waves = 2.15;
    private const ulong OneOf = 3;

    private static readonly Repertoire listens = new(new Piece((int)Move.Listen, 3.2f, Most: 2), new Piece((int)Move.Nod, 1.6f));
    private static readonly Exchange exchange = new();

    private struct One
    {
        internal Vector3 At;
        internal float Yaw;
        internal string? Company;
        internal double Since, Seen, Heard, WavesUntil;
        /// <summary>Which way whoever is waved to came from.</summary>
        internal float WavesTo;
        internal ulong Came;
        internal bool Greeted;
        internal Repertoire.At Listens;
    }

    private readonly Dictionary<ulong, One> all = [];
    private readonly List<ulong> here = [];

    /// <summary>A new picture. Everybody who is about is told of after this, and only then what each of them does is asked.</summary>
    internal void Begin() => here.Clear();

    /// <summary>Somebody is here.</summary>
    /// <param name="company">With whom, or null for one who is with nobody or has other things to do.</param>
    internal void Sees(ulong id, Vector3 at, float yaw, string? company, double now)
    {
        ref One one = ref CollectionsMarshal.GetValueRefOrAddDefault(all, id, out bool known);
        // Whoever wasn't seen for a while has been there all the time, for all that anybody knows.
        if (!known || now - one.Seen > 1 || now < one.Seen) one = one with { At = at, Since = now - Settles, Greeted = true, WavesUntil = 0 };
        else if (Vector3.Distance(at, one.At) > Still) (one.At, one.Since, one.Greeted) = (at, now, false);
        (one.Yaw, one.Company, one.Seen) = (yaw, company, now);
        here.Add(id);
    }

    /// <summary>What somebody does now, and which way they look, or null for where they face.</summary>
    internal (Move Does, float? Looks) Of(ulong id, WithPlayer player, double now)
    {
        ref One one = ref CollectionsMarshal.GetValueRefOrNullRef(all, id);
        if (player == WithPlayer.Speaks) return (Move.Talk, null);
        if (player == WithPlayer.Listens) return (Listens(ref one, id, now), null);
        if (one.Company is null || now - one.Since < Settles) return (Move.Idle, null);
        if (!one.Greeted)
        {
            one.Greeted = true;
            if ((id * 7 + ++one.Came) % OneOf == 0 && Nearest(id, one, Hails, now) is ulong first)
            {
                ref One waves = ref CollectionsMarshal.GetValueRefOrNullRef(all, first);
                (waves.WavesUntil, waves.WavesTo) = (now + Waves, Towards(waves, one.At));
            }
        }
        // A wave goes on to its end, though the other may have turned away.
        if (one.WavesUntil > now) return (Move.Wave, one.WavesTo);
        if (Nearest(id, one, Near, now) is not ulong other) return (Move.Idle, null);
        float looks = Towards(one, all[other].At);
        // Nobody talks to one who is talking with somebody else.
        bool both = Nearest(other, all[other], Near, now) == id;
        (bool speaks, bool isSpokenTo) = exchange.At(id, other, now);
        return (both && speaks ? Move.Talk : !both || isSpokenTo ? Listens(ref one, id, now) : Move.Idle, looks);
    }

    /// <summary>Which way somebody looks to see a place, as far as a neck goes.</summary>
    private static float Towards(in One one, Vector3 at) => one.Yaw + Math.Clamp(MathF.IEEERemainder(Facing.Yaw(at - one.At, one.Yaw) - one.Yaw, MathF.Tau), -Neck, Neck);

    private static Move Listens(ref One one, ulong id, double now)
    {
        // It is asked once in a picture, and the time since the last one is no more than that.
        listens.Step(ref one.Listens, id, (float)Math.Clamp(now - one.Heard, 0, .25));
        one.Heard = now;
        return (Move)one.Listens.Does;
    }

    private ulong? Nearest(ulong id, in One one, float within, double now)
    {
        ulong? nearest = null;
        foreach (ulong other in here)
        {
            if (other == id || !all.TryGetValue(other, out One its) || its.Company != one.Company || now - its.Since < Settles) continue;
            float far = Vector3.Distance(its.At, one.At);
            if (far > within || !Before(one, its) || !Before(its, one)) continue;
            (nearest, within) = (other, far);
        }
        return nearest;

        static bool Before(in One one, in One other) => MathF.Abs(MathF.IEEERemainder(Facing.Yaw(other.At - one.At, one.Yaw) - one.Yaw, MathF.Tau)) < Beside;
    }
}
