using System.Globalization;
using RustyWorlds.Developing;

namespace RustyWorlds.Actors;

/// <summary>How somebody's heart stands in a fight.</summary>
public enum Heart
{
    /// <summary>They fight as they would.</summary>
    Steady,

    /// <summary>One more push would do it. What they do now has to show it.</summary>
    Wavering,

    /// <summary>They fight no more. They run or yield, whichever the game has for them.</summary>
    Broken,
}

/// <summary>What somebody can see happen to their own side.</summary>
public enum Loss
{
    /// <summary>One of theirs went down.</summary>
    Fell,

    /// <summary>One of theirs ran or yielded.</summary>
    Ran,

    /// <summary>Whoever leads them went down, ran or yielded. It is told beside the other two, and not in place of them.</summary>
    Leader,
}

/// <summary>Where the lines are between steady, wavering and broken, and how somebody finds their heart again.</summary>
public sealed record CourageValues
{
    /// <summary>Below this they waver.</summary>
    public float Wavers { get; init; } = 40;

    /// <summary>Below this they break.</summary>
    public float Breaks { get; init; } = 20;

    /// <summary>So far above <see cref="Wavers"/> they have to be before they are steady again, so that nobody changes to and fro at the line.</summary>
    public float Clearly { get; init; } = 5;

    /// <summary>
    /// For so long they waver at least before they break, in seconds, however much comes at once. Without it a heavy blow takes somebody from steady to broken, and nobody sees it coming.
    /// </summary>
    public float WaversFor { get; init; } = .8f;

    /// <summary>For so long they have to be safe before they find their heart again, once it was broken, in seconds.</summary>
    public float Rests { get; init; } = 6;

    /// <summary>How often they may. With 0 whoever has broken once is out of it for good.</summary>
    public int Returns { get; init; } = 1;

    internal CourageValues Validate()
    {
        if (!float.IsFinite(Wavers)) throw new ArgumentOutOfRangeException(nameof(Wavers));
        if (!(Breaks <= Wavers)) throw new ArgumentOutOfRangeException(nameof(Breaks));
        if (!(Clearly >= 0)) throw new ArgumentOutOfRangeException(nameof(Clearly));
        if (!(WaversFor >= 0 && float.IsFinite(WaversFor))) throw new ArgumentOutOfRangeException(nameof(WaversFor));
        if (!(Rests >= 0)) throw new ArgumentOutOfRangeException(nameof(Rests));
        if (Returns < 0) throw new ArgumentOutOfRangeException(nameof(Returns));
        return this;
    }
}

/// <summary>
/// One heart in a fight (docs/minds.md, "Courage"). The game adds up what gives it and what takes it away, whenever they look, and this says whether they are steady, waver or are broken. It decides
/// nothing: what each of the three is worth to them stands in the game's own list (<see cref="Choice{T}"/>).
/// <para>It keeps only what can't be read from the world: what they saw happen to their own, how often they have broken, and since when they are safe. It knows no body and no foe, so one of
/// them can be the heart of a single person or of a whole company.</para>
/// </summary>
/// <remarks>It goes by the time it is given. The sum is made anew at each look, so it can't drift, and a wound that has healed gives back what it took. It makes no new memory.</remarks>
/// <example><code>
/// courage.Look(Worth.Of(55, "a raider").And(-40 * wounds, "his wounds").And(-10 * courage.Of(Loss.Fell), "he saw them fall"));
/// </code></example>
public sealed class Courage : IExplains
{
    // What is due within this is due now, as for a Chooser.
    private const double Now = 1e-6;
    private static readonly int losses = Enum.GetValues<Loss>().Length;

    private readonly int[] seen = new int[losses];
    private readonly List<LossToCome> coming = [];
    private CourageValues values;
    private double lasted, safe;
    private bool looked;

    /// <param name="values">Where its lines are.</param>
    public Courage(CourageValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        this.values = values.Validate();
    }

    /// <summary>Where its lines are. A game may give others at any time, and they count from the next look.</summary>
    public CourageValues Values
    {
        get => values;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!ReferenceEquals(value, values)) values = value.Validate();
        }
    }

    /// <summary>How it stands, since the last look.</summary>
    public Heart Is { get; private set; }

    /// <summary>For how long it has been so, in seconds.</summary>
    public float For => (float)lasted;

    /// <summary>What it came to at the last look, with its reasons.</summary>
    public Worth Sum { get; private set; }

    /// <summary>How often they have broken.</summary>
    public int Broke { get; private set; }

    /// <summary>Whether they have nowhere to go and have turned to fight (<see cref="Stands"/>).</summary>
    public bool FightsOn { get; private set; }

    /// <summary>For how long nobody has been after them, in seconds.</summary>
    public float Safe => (float)safe;

    /// <summary>How many of those they have seen.</summary>
    public int Of(Loss loss) => seen[(int)loss];

    /// <summary>In how long there is something new for them: they will have seen a loss, or may break who only waver yet. They should look then. Infinite if there is nothing.</summary>
    public float Until
    {
        get
        {
            double until = double.PositiveInfinity;
            foreach (LossToCome one in coming) until = Math.Min(until, one.In);
            if (Is == Heart.Wavering && looked && Sum.Number < values.Breaks && lasted < values.WaversFor) until = Math.Min(until, values.WaversFor - lasted);
            return (float)Math.Max(0, until);
        }
    }

    /// <summary>Something has happened to their own. It weighs on them from when they will have seen it. Whoever can't see it isn't told, and keeps the heart they have.</summary>
    /// <param name="loss">What it was.</param>
    /// <param name="seconds">In how long they will have seen it. With a little of their own for each they don't all turn at once.</param>
    public void Sees(Loss loss, float seconds = 0)
    {
        if (!(seconds >= 0 && float.IsFinite(seconds))) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (seconds <= Now) seen[(int)loss]++;
        else coming.Add(new(loss, seconds));
    }

    /// <summary>Time goes by, and in a world that waits that is the world's.</summary>
    /// <param name="seconds">How much.</param>
    /// <param name="isSafe">Whether nobody is after them.</param>
    /// <returns>Whether they have just seen something, or have wavered for long enough to break. They should look now.</returns>
    public bool Step(float seconds, bool isSafe = false)
    {
        bool waited = Until > 0 || coming.Count > 0, news = false;
        lasted += seconds;
        safe = isSafe ? safe + seconds : 0;
        for (int i = coming.Count - 1; i >= 0; i--)
        {
            coming[i] = coming[i] with { In = coming[i].In - seconds };
            if (coming[i].In > Now) continue;
            seen[(int)coming[i].Loss]++;
            coming.RemoveAt(i);
            news = true;
        }
        return news || waited && Is == Heart.Wavering && looked && Sum.Number < values.Breaks && lasted >= values.WaversFor - Now && lasted - seconds < values.WaversFor - Now;
    }

    /// <summary>They look, and their heart is what it comes to now.</summary>
    /// <param name="sum">Everything that gives it and takes it away, all together.</param>
    /// <returns>Whether it stands otherwise than before.</returns>
    public bool Look(in Worth sum)
    {
        (Sum, looked) = (sum, true);
        Heart now = FightsOn ? Heart.Steady : Is switch
        {
            Heart.Broken => Broke <= values.Returns && safe >= values.Rests - Now && IsClear ? Heart.Steady : Heart.Broken,
            Heart.Wavering => sum.Number < values.Breaks && lasted >= values.WaversFor - Now ? Heart.Broken : IsClear ? Heart.Steady : Heart.Wavering,
            _ => sum.Number >= values.Wavers ? Heart.Steady : sum.Number < values.Breaks && values.WaversFor <= 0 ? Heart.Broken : Heart.Wavering,
        };
        if (now == Is) return false;
        if (now == Heart.Broken) Broke++;
        (Is, lasted, safe) = (now, 0, 0);
        return true;
    }

    private bool IsClear => Sum.Number >= values.Wavers + values.Clearly;

    /// <summary>They have nowhere to go, and don't yield either. They turn and fight, and neither waver nor break any more.</summary>
    public void Stands()
    {
        if (FightsOn) return;
        FightsOn = true;
        if (Is == Heart.Steady) return;
        (Is, lasted) = (Heart.Steady, 0);
    }

    /// <summary>Why it stands as it does, in one sentence, or null if they haven't looked yet.</summary>
    public string? Why() => !looked ? null : FightsOn ? $"they have nowhere to go, and fight on ({Sum})" : string.Create(CultureInfo.InvariantCulture, $"{Is switch { Heart.Steady => "steady", Heart.Wavering => "wavering", _ => "broken" }}, {Sum}");

    /// <summary>For whoever follows them: how their heart stands, and why.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (Why() is string why) of.Add(About.Why, $"their heart: {why}");
    }

    /// <summary>What a save keeps. What it came to isn't in it, for it is added up again at the next look.</summary>
    public CourageState State
    {
        get => new(Is, lasted, looked ? Sum.Number : null, Broke, FightsOn, safe, [.. seen], [.. coming]);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            (Is, lasted, looked, Broke, FightsOn, safe) = (value.Is, value.For, value.Sum is not null, value.Broke, value.FightsOn, value.Safe);
            Sum = value.Sum is float sum ? Worth.Of(sum, "as it was saved") : default;
            Array.Clear(seen);
            for (int i = 0; i < Math.Min(losses, value.Seen.Count); i++) seen[i] = value.Seen[i];
            coming.Clear();
            coming.AddRange(value.Coming);
        }
    }
}

/// <summary>Something that has happened to their own, and that they haven't seen yet.</summary>
/// <param name="Loss">What it was.</param>
/// <param name="In">In how long they will have seen it, in seconds.</param>
public readonly record struct LossToCome(Loss Loss, double In);

/// <summary>What a save keeps of a <see cref="Courage"/>.</summary>
/// <param name="Is">How it stands.</param>
/// <param name="For">For how long.</param>
/// <param name="Sum">What it came to at the last look, or null if there was none.</param>
/// <param name="Broke">How often they have broken.</param>
/// <param name="FightsOn">Whether they have nowhere to go and fight on.</param>
/// <param name="Safe">For how long nobody has been after them.</param>
/// <param name="Seen">How many losses of each kind they have seen.</param>
/// <param name="Coming">Those that they haven't seen yet.</param>
public sealed record CourageState(Heart Is, double For, float? Sum, int Broke, bool FightsOn, double Safe, IReadOnlyList<int> Seen, IReadOnlyList<LossToCome> Coming);
