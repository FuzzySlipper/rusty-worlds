using System.Numerics;
using Crossroads.Battles;

namespace Crossroads.Skirmish;

/// <summary>The numbers of the rule for far away. They are measured from fights in which everybody is a person, and `FarFit` in the tests finds them again when those have changed.</summary>
/// <param name="Hits">How likely one hits in a round whoever is at them too.</param>
/// <param name="Aside">And whoever is at somebody else, and so has no guard up on this side.</param>
/// <param name="Pace">How fast they get to each other, as a share of how fast somebody walks.</param>
internal readonly record struct FarValues(float Hits, float Aside, float Pace)
{
    internal static readonly FarValues Measured = new(.22f, .28f, .9f);
}

/// <summary>
/// What soldiers do while nobody looks. It is the near fight in rough: they are at the same ones by the same rule, walk as fast, and bear as many hits, so that somebody can
/// become a person or a number in the middle of it and has the same before and after. Only the blow itself is thrown for, once a round. It hits soldiers and not companies, and
/// so it goes on with exactly those who are left and with their wounds.
/// </summary>
internal sealed class FarRule(IReadOnlyList<One> all, ulong seed, FarValues values)
{
    /// <summary>How long a round lasts, in seconds.</summary>
    internal const double Round = 1.5;

    // From how far they strike, as near.
    private const float Reaches = 2.6f, Stands = 2.2f;
    private readonly int[] at = new int[all.Count];
    private readonly Vector2[] feet = new Vector2[all.Count];
    private readonly List<int> hits = [];
    private readonly ulong[] dice = [.. all.Select(one => Wear.Mix(seed ^ Wear.Of(one.Name)))];

    /// <summary>One round of everybody who is only a number. All strike at once, so nobody has the better of it for being asked first.</summary>
    /// <param name="round">Which round it is since the battle's beginning.</param>
    /// <param name="fights">Whether somebody's company is at the front.</param>
    /// <param name="where">Where somebody stands now, whether they are a number or a person.</param>
    /// <param name="moves">Has a number stand somewhere else.</param>
    /// <param name="hit">Somebody has been hit, in the order of the list.</param>
    internal void Goes(int round, float pace, Func<One, bool> fights, Func<One, Vector2> where, Action<One, Vector2, float> moves, Action<One, float> hit)
    {
        hits.Clear();
        Array.Clear(at);
        foreach (One one in all) if (one.Stands) feet[one.Index] = where(one);
        foreach (One one in all) if (Takes(one, fights) && one.At >= 0) at[one.At]++;
        foreach (One one in all)
        {
            if (!Takes(one, fights)) continue;
            (int whom, bool strikes) = Seeks(one, fights);
            if (one.At >= 0) at[one.At]--;
            one.At = strikes ? whom : -1;
            if (one.At >= 0) at[one.At]++;
        }
        foreach (One one in all)
        {
            if (!Takes(one, fights)) continue;
            int whom = one.At >= 0 ? one.At : Nearest(one, fights);
            if (whom < 0) continue;
            Vector2 to = feet[whom] - feet[one.Index];
            float far = to.Length();
            if (far > Reaches)
            {
                moves(one, feet[one.Index] + to / far * MathF.Min(pace * values.Pace * (float)Round, far - Stands), MathF.Atan2(to.X, -to.Y));
                continue;
            }
            moves(one, feet[one.Index], MathF.Atan2(to.X, -to.Y));
            if (one.At >= 0 && Throw(one, round, 0) < (all[one.At].At == one.Index ? values.Hits : values.Aside)) hits.Add(one.At);
        }
        foreach (int one in hits) if (all[one].Stands) hit(all[one], Throw(all[one], round, 1));
    }

    private static bool Takes(One one, Func<One, bool> fights) => one.Stands && !one.IsNear && fights(one);

    /// <summary>The nearest number of the others, and rather one with fewer at them.</summary>
    private (int Whom, bool Strikes) Seeks(One one, Func<One, bool> fights)
    {
        (int best, float least) = (-1, float.PositiveInfinity);
        foreach (One other in all)
        {
            if (other.Of.Side == one.Of.Side || !Takes(other, fights)) continue;
            int others = at[other.Index] - (one.At == other.Index ? 1 : 0);
            float much = Vector2.Distance(feet[one.Index], feet[other.Index]) + 3 * others - (one.At == other.Index ? 1 : 0);
            if (much < least) (best, least) = (other.Index, much);
        }
        return (best, best >= 0);
    }

    /// <summary>The nearest of the others who fights at all, for whoever has only people left to go to.</summary>
    private int Nearest(One one, Func<One, bool> fights)
    {
        (int best, float least) = (-1, float.PositiveInfinity);
        foreach (One other in all)
            if (other.Of.Side != one.Of.Side && other.Stands && fights(other) && Vector2.Distance(feet[one.Index], feet[other.Index]) is float far && far < least) (best, least) = (other.Index, far);
        return best;
    }

    /// <summary>A throw that follows from who it is and which round, so that nobody else's throws, a save or another order change it.</summary>
    private float Throw(One one, int round, int which) => (Wear.Mix(dice[one.Index] + ((ulong)(uint)round << 1) + (ulong)which) >> 40) / (float)(1 << 24);
}
