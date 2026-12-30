using System.Numerics;
using Crossroads.Battles;
using RustyWorlds.Actors;

namespace Crossroads.Skirmish;

/// <summary>The numbers of the rule for far away. They are measured from fights in which everybody is a person, and `FarFit` in the tests finds them again when those have changed.</summary>
/// <param name="Hits">How likely a blow hits whoever is at them too.</param>
/// <param name="Aside">And whoever is at somebody else, and moves about with them.</param>
/// <param name="Crowds">How much less likely for each further one who is at the same.</param>
/// <param name="Least">But never less likely than this.</param>
/// <param name="Every">How long it is from one blow to the next at least, in seconds.</param>
/// <param name="Longer">And by chance up to this much longer. They guard now and then, and that takes time.</param>
/// <param name="Shies">And so much longer for whoever wavers.</param>
/// <param name="Shifts">How far they move about while they fight, in metres, so that now one and now another is nearest. Without it each has one foe to the end, and few of the winners bear it all.</param>
internal readonly record struct FarValues(float Hits, float Aside, float Crowds, float Least, float Every, float Longer, float Shies, float Shifts)
{
    internal static readonly FarValues Measured = new(.56f, .64f, .06f, .26f, 2.7f, 2.5f, 1, 2);
}

/// <summary>
/// What soldiers do while nobody looks. It is the near fight in rough: they are at the same ones by the same rule, walk as fast, and bear as many hits, so that somebody can
/// become a person or a number in the middle of it and has the same before and after. They strike in the same rhythm too, and when each may strike again goes along
/// (<see cref="One.Ready"/>). Only what a blow does is thrown for. It hits soldiers and not companies, and so it goes on with exactly those who are left and with their wounds.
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

    /// <summary>One round of everybody who is only a number. All whose time has come strike at once, so nobody has the better of it for being asked first.</summary>
    /// <param name="round">Which round it is since the battle's beginning. It ends now.</param>
    /// <param name="fights">Whether somebody's company is at the front.</param>
    /// <param name="near">How many people near the player are at somebody.</param>
    /// <param name="where">Where somebody stands now, whether they are a number or a person.</param>
    /// <param name="moves">Has a number stand somewhere else.</param>
    /// <param name="hit">Somebody has been hit, in the order of the list.</param>
    internal void Goes(int round, float pace, Func<One, bool> fights, Func<One, int> near, Func<One, Vector2> where, Action<One, Vector2, float> moves, Action<One, float> hit)
    {
        hits.Clear();
        Array.Clear(at);
        foreach (One one in all) if (one.Stands) feet[one.Index] = where(one);
        foreach (One one in all) if (Takes(one, fights) && one.At >= 0) at[one.At]++;
        foreach (One one in all)
        {
            if (!Takes(one, fights)) continue;
            int whom = Seeks(one, round, fights, near);
            if (one.At >= 0) at[one.At]--;
            one.At = whom;
            if (one.At >= 0) at[one.At]++;
        }
        foreach (One one in all)
        {
            if (!Takes(one, fights)) continue;
            if (one.At < 0) continue;
            Vector2 to = feet[one.At] - feet[one.Index];
            float far = to.Length();
            bool mutual = all[one.At].At == one.Index;
            float goes = 0;
            if (far > Reaches)
            {
                // Two who go for each other share the way.
                goes = MathF.Min(Way(far, pace) * (float)Math.Clamp(round - one.Since / Round, 0, 1), (far - Stands) / (mutual ? 2 : 1));
                far -= mutual ? 2 * goes : goes;
            }
            moves(one, feet[one.Index] + (goes > 0 ? to / to.Length() * goes : Vector2.Zero), MathF.Atan2(to.X, -to.Y));
            if (far > Reaches || all[one.At].IsNear || one.Ready >= round * Round) continue;
            one.Ready = Math.Max(one.Ready, (round - 1) * Round) + values.Every + values.Longer * Throw(one, round, 2) + (one.Heart.Is == Heart.Wavering ? values.Shies : 0);
            if (Throw(one, round, 0) < MathF.Max((mutual ? values.Hits : values.Aside) - values.Crowds * (at[one.At] - 1), values.Least)) hits.Add(one.At);
        }
        foreach (int one in hits) if (all[one].Stands) hit(all[one], Throw(all[one], round, 1));
    }

    /// <summary>Where a number would be by now, who is somewhere else only at the end of the round. Whoever becomes a person in between stands there, or they would lose the way since it began.</summary>
    /// <param name="round">How many rounds are over.</param>
    internal Vector2 Meanwhile(One one, int round, double now, float pace, Func<One, bool> fights, Func<One, Vector2> where)
    {
        Vector2 own = where(one);
        if (!Takes(one, fights)) return own;
        int whom = one.At >= 0 && all[one.At].Stands ? one.At : -1;
        float far = whom < 0 ? float.PositiveInfinity : Vector2.Distance(own, where(all[whom]));
        // Before the first round nobody is at anybody yet.
        if (whom < 0) foreach (One other in all) if (other.Of.Side != one.Of.Side && other.Stands && fights(other) && Vector2.Distance(own, where(other)) is float off && off < far) (whom, far) = (other.Index, off);
        if (whom < 0 || far <= Reaches) return own;
        bool mutual = one.At < 0 || all[whom].At == one.Index;
        float part = (float)Math.Clamp(now / Round - Math.Max(round, one.Since / Round), 0, 1);
        return own + (where(all[whom]) - own) / far * MathF.Min(Way(far, pace) * part, (far - Stands) / (mutual ? 2 : 1));
    }

    /// <summary>How far somebody comes in a round who has so far to go: they run while it is far, and walk the rest.</summary>
    private static float Way(float far, float pace)
    {
        float runs = MathF.Max(far - NearFight.RunsFrom, 0), quick = pace * NearFight.Runs, all = (float)Round;
        return runs >= quick * all ? quick * all : runs + (all - runs / quick) * pace;
    }

    private static bool Takes(One one, Func<One, bool> fights) => one.Stands && !one.IsNear && fights(one);

    /// <summary>The nearest number of the others, and rather one with fewer at them.</summary>
    private int Seeks(One one, int round, Func<One, bool> fights, Func<One, int> near)
    {
        (int best, float least) = (-1, float.PositiveInfinity);
        foreach (One other in all)
        {
            // A person can't be struck from here, but whoever is nearest is gone for. Then they are a person too as soon as they are there. If only numbers counted, all would go
            // for the few who are, when the end of a row is far from the player or they have just walked off.
            if (other.Of.Side == one.Of.Side || !other.Stands || !fights(other)) continue;
            int others = at[other.Index] + near(other) - (one.At == other.Index ? 1 : 0);
            float much = Vector2.Distance(feet[one.Index], feet[other.Index]) + 3 * others - (one.At == other.Index ? 1 : 0) + values.Shifts * Of(Wear.Mix(dice[one.Index] ^ dice[other.Index]) + (ulong)(uint)round);
            if (much < least) (best, least) = (other.Index, much);
        }
        return best;
    }

    /// <summary>A throw that follows from who it is and which round, so that nobody else's throws, a save or another order change it.</summary>
    private float Throw(One one, int round, int which) => Of(dice[one.Index] + ((ulong)(uint)round << 2) + (ulong)which);
    private static float Of(ulong what) => (Wear.Mix(what) >> 40) / (float)(1 << 24);
}
