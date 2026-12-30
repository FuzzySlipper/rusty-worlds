using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using RustyWorlds.Developing;

namespace RustyWorlds.Actors;

/// <summary>
/// What one person does next (docs/minds.md, "One choice"). It strikes out what can't be done now, takes the best of the rest with a little chance, and stays with it. They look again when
/// something has happened and they have had the time to see it, and otherwise once in a while, and then only something clearly better changes their mind.
/// <para>It chooses and does nothing: the game carries out <see cref="Chosen"/>. In a game with a <see cref="Roster"/> a <see cref="ChoosingMind{T}"/> does that by a wish. Somebody whose hands act by
/// themselves has one of these for each hand, with the same dice.</para>
/// </summary>
/// <remarks>
/// It goes by the time it is given, and by nothing else. While a world waits nobody gives it any, and nobody thinks. A game that wants every look at its exact moment cuts its step at
/// <see cref="Until"/>, as it does for a <see cref="Doing"/>. Looking makes no new memory.
/// </remarks>
public sealed class Chooser<T> : IExplains
{
    /// <summary>So many things that have happened and that they haven't seen yet are kept apart. If there are more, the last two are seen together.</summary>
    private const int MostUnseen = 4;

    /// <summary>What is due within this is due now. It is far below anything that is timed, and above what adding up pieces of a step loses.</summary>
    private const double Now = 1e-6;

    [InlineArray(MostUnseen)]
    private struct Moments { private double first; }

    private readonly Dice dice;
    private IReadOnlyList<Choice<T>> list;
    private Worth[] worths;
    private int chosen = -1;
    private double lasted, looksIn;
    private Moments waits;
    private int unseen;
    private ChooserValues values;

    // For whoever wants to know why: whether the last look came of something that had happened, whether they stayed with what they had, and what the dice said.
    private (bool Looked, bool Happened, bool Stayed, float? Threw) last;

    /// <param name="list">Everything they could do, in the game's order. Many can share one list.</param>
    /// <param name="values">How they choose.</param>
    /// <param name="dice">Their own dice, which the game saves.</param>
    public Chooser(IReadOnlyList<Choice<T>> list, ChooserValues values, Dice dice)
    {
        ArgumentNullException.ThrowIfNull(values);
        this.dice = dice ?? throw new ArgumentNullException(nameof(dice));
        this.values = values.Validate();
        (this.list, worths) = Checked(list);
    }

    /// <summary>How they choose. A game may give other values at any time.</summary>
    public ChooserValues Values
    {
        get => values;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, values)) return;
            values = value.Validate();
            looksIn = Math.Min(looksIn, values.Every);
        }
    }

    /// <summary>What they could do. With another list they are at nothing any more, and look at once.</summary>
    public IReadOnlyList<Choice<T>> List
    {
        get => list;
        set
        {
            if (ReferenceEquals(value, list)) return;
            (list, worths) = Checked(value);
            last = default;
            Ends();
        }
    }

    /// <summary>What they have chosen, or null while there is nothing.</summary>
    public Choice<T>? Chosen => chosen < 0 ? null : list[chosen];

    /// <summary>For how long they have been at it, in seconds.</summary>
    public float For => (float)lasted;

    /// <summary>In how long they look again, in seconds. At 0 it is now.</summary>
    public float Until => (float)Math.Max(0, unseen > 0 ? Math.Min(waits[0], looksIn) : looksIn);

    /// <summary>Whether it is time to <see cref="Look"/>.</summary>
    public bool IsDue => looksIn <= Now || unseen > 0 && waits[0] <= Now;

    /// <summary>Time goes by, and in a world that waits that is the world's.</summary>
    public void Step(float seconds) => Passes(seconds);

    private void Passes(double seconds)
    {
        lasted += seconds;
        looksIn -= seconds;
        for (int i = 0; i < unseen; i++) waits[i] -= seconds;
    }

    /// <summary>Time goes by, and they look whenever it is time to. A long step may have several looks in it, and each comes at its moment.</summary>
    /// <param name="seconds">How long the step is. At 0 they look only if something has happened.</param>
    /// <param name="of">What the game needs to say what they see.</param>
    /// <param name="sees">What they go by. It is asked at each look, and at no other time.</param>
    public void Step<TOf>(float seconds, TOf of, Func<TOf, T> sees)
    {
        ArgumentNullException.ThrowIfNull(sees);
        double left = seconds;
        while (true)
        {
            double until = Math.Max(0, unseen > 0 ? Math.Min(waits[0], looksIn) : looksIn);
            if (until > left + Now) break;
            until = Math.Min(until, left);
            Passes(until);
            left -= until;
            Look(sees(of));
        }
        Passes(left);
    }

    /// <summary>Something has happened to them that they feel at once: they were hit, their turn has come, their blow is over. They look again now, and may choose anything.</summary>
    public void Happens() => HappensIn(0);

    /// <summary>Somebody else has done something that they can see or hear. They look again when they have had the time for it (<see cref="ChooserValues.Answers"/>).</summary>
    public void Sees() => HappensIn(values.Answers);

    private void HappensIn(double seconds)
    {
        // The two that are furthest off become one, at the later moment: nobody sees anything sooner than they can.
        if (unseen == MostUnseen) waits[--unseen - 1] = waits[MostUnseen - 1];
        int at = unseen++;
        for (; at > 0 && waits[at - 1] > seconds; at--) waits[at] = waits[at - 1];
        waits[at] = seconds;
    }

    /// <summary>What they were at is over, or was broken off. They are at nothing any more, and look at once.</summary>
    public void Ends()
    {
        (chosen, lasted) = (-1, 0);
        Happens();
    }

    /// <summary>They look, and choose. Whoever does so before it is due goes by the same rules, and it counts as the look they would have taken.</summary>
    /// <param name="moment">What they go by.</param>
    /// <returns>Whether they are at something else now than before.</returns>
    public bool Look(in T moment)
    {
        bool happened = false;
        while (unseen > 0 && waits[0] <= Now)
        {
            happened = true;
            unseen--;
            for (int i = 0; i < unseen; i++) waits[i] = waits[i + 1];
        }
        looksIn = values.Every;
        float best = 0;
        for (int i = 0; i < list.Count; i++)
        {
            worths[i] = list[i].Weighs(in moment);
            if (worths[i].IsPossible) best = MathF.Max(best, worths[i].Number);
        }
        float least = values.Nearly * best, over = float.NegativeInfinity;
        // Nobody drops what they are at for nothing, nor for something that is only a little better. So then only what is clearly better is in the draw.
        if (!happened && chosen >= 0 && worths[chosen] is { IsPossible: true, Number: > 0 } own)
        {
            over = own.Number * values.Clearly;
            if (lasted < list[chosen].AtLeast - Now || over >= best)
            {
                last = (true, false, true, null);
                return false;
            }
        }
        (int among, int first, float all) = (0, -1, 0);
        for (int i = 0; i < list.Count; i++)
        {
            if (!MayTake(i, least, over)) continue;
            among++;
            if (first < 0) first = i;
            all += MathF.Max(0, worths[i].Number);
        }
        int takes = -1;
        float? threw = null;
        // With one there is nothing to throw for.
        if (all > 0)
        {
            takes = first;
            if (among > 1)
            {
                threw = dice.Next();
                float at = threw.Value * all, upTo = 0;
                for (int i = first; i < list.Count; i++)
                {
                    if (!MayTake(i, least, over)) continue;
                    float worth = MathF.Max(0, worths[i].Number);
                    if (worth > 0) takes = i;
                    if (at < (upTo += worth)) break;
                }
            }
        }
        last = (true, happened, takes >= 0 && takes == chosen, threw);
        if (takes == chosen) return false;
        (chosen, lasted) = (takes, 0);
        return true;
    }

    private bool MayTake(int which, float least, float over) => worths[which].IsPossible && worths[which].Number >= least && worths[which].Number > over;

    /// <summary>What a choice was worth at the last look, by its place on the list.</summary>
    public Worth WorthOf(int which) => worths[which];

    /// <summary>Why they do what they do, in one sentence, from the last look: what it was worth, what came next, and what they couldn't do. Null if they haven't looked yet.</summary>
    public string? Why()
    {
        if (!last.Looked) return null;
        StringBuilder says = new();
        if (chosen >= 0) says.Append(worths[chosen].ToString());
        else says.Append("there was nothing worth doing");
        if (last.Threw is float threw) says.Append(CultureInfo.InvariantCulture, $" (the dice said {threw:0.00})");
        else if (last.Stayed && !last.Happened) says.Append(" (nothing was clearly better)");
        string before = "; before ";
        foreach (int i in Enumerable.Range(0, list.Count).Where(i => i != chosen && worths[i].IsPossible).OrderByDescending(i => worths[i].Number))
        {
            says.Append(before).Append(list[i].Name).Append(' ').Append(worths[i].ToString());
            before = ", ";
        }
        before = "; couldn't ";
        foreach (IGrouping<string?, int> why in Enumerable.Range(0, list.Count).Where(i => !worths[i].IsPossible).GroupBy(i => worths[i].WhyNot))
        {
            says.Append(before).Append(string.Join(", ", why.Select(i => list[i].Name))).Append(" (").Append(why.Key).Append(')');
            before = ", ";
        }
        return says.ToString();
    }

    /// <summary>For whoever follows them: what they are at, and why.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (Why() is string why) of.Add(About.Why, why);
    }

    /// <summary>What a save keeps, beside the dice. Why they chose isn't in it, so after loading nobody can say until they look again.</summary>
    public ChoosingState State
    {
        get
        {
            double[] seen = new double[unseen];
            for (int i = 0; i < unseen; i++) seen[i] = waits[i];
            return new(Chosen?.Name, lasted, double.IsFinite(looksIn) ? looksIn : null, seen);
        }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            chosen = -1;
            for (int i = 0; i < list.Count; i++) if (list[i].Name == value.Chosen) chosen = i;
            (lasted, looksIn, unseen, last) = (value.For, value.LooksIn ?? double.PositiveInfinity, 0, default);
            foreach (double one in value.Sees) HappensIn(one);
            // The game has no such choice any more.
            if (chosen < 0 && value.Chosen is not null) Ends();
        }
    }

    private static (IReadOnlyList<Choice<T>> List, Worth[] Worths) Checked(IReadOnlyList<Choice<T>> list)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.Count == 0) throw new ArgumentException("There is nothing to choose from.", nameof(list));
        if (list.Select(static one => one.Name).Distinct().Count() < list.Count) throw new ArgumentException("Two choices have one name.", nameof(list));
        return (list, new Worth[list.Count]);
    }
}
