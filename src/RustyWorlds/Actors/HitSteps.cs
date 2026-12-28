using System.Numerics;

namespace RustyWorlds.Actors;

/// <summary>The nine steps from a hit to a wound, always in this order.</summary>
public enum HitStep
{
    /// <summary>May it hurt them at all? A friend's blow ends here, and so it doesn't tire a guard either.</summary>
    May = 1,

    /// <summary>They know who struck. Had they noticed?</summary>
    Noticed,

    /// <summary>Is it turned aside?</summary>
    Aside,

    /// <summary>How hard is it?</summary>
    Strength,
    Critical,
    Armour,

    /// <summary>The harm is done.</summary>
    Harm,

    /// <summary>What stays behind, such as poison.</summary>
    Stays,

    /// <summary>The push, and whether they flinch, stagger or fall.</summary>
    Push,
}

/// <summary>What a hit does to whoever is struck.</summary>
public enum HitDoes
{
    Nothing,

    /// <summary>It is only seen, over whatever they are at. Nothing about that changes.</summary>
    Jolt,
    Flinch,
    Stagger,

    /// <summary>They go down.</summary>
    Fall,
}

/// <summary>
/// A hit on its way to a wound. The game begins it with the numbers of the blow, each step changes what it wants, and at the end it says what came of it.
/// </summary>
/// <typeparam name="TOf">The game's own word for who strikes whom and with what. Worlds knows no weapons.</typeparam>
public record struct Impact<TOf>
{
    private float guarded, aside;

    public required TOf Of { get; init; }

    /// <summary>How much harm it does. What was turned aside comes off it as the harm is done, so armour meets the blow as it came.</summary>
    public double Harm { get; set; }

    /// <summary>Which way the weapon went at the hit point, in the directions of the scene. They are pushed that way, along the floor.</summary>
    public Vector3 Way { get; set; }

    /// <summary>How far it pushes a man, in metres.</summary>
    public float Push { get; set; }

    /// <summary>Whether it is a heavy blow, which has them stagger.</summary>
    public bool Heavy { get; set; }

    /// <summary>From how far away it came, in metres.</summary>
    public float Distance { get; init; }

    /// <summary>Whether it is one more beat of something that is kept up and has met them before (<see cref="Keeping"/>). Then they neither flinch nor stagger from it again.</summary>
    public bool Again { get; init; }

    /// <summary>
    /// What share of it their guard stops, from 0 to 1, as <see cref="GuardedBlow.Stops"/> has it. A guard is asked once it is settled that the blow may hurt
    /// them at all, so setting this before <see cref="HitSteps{TOf}.May(ref Impact{TOf})"/> was asked is an error.
    /// </summary>
    public float Stops
    {
        readonly get => guarded;
        set => guarded = Asked ? Math.Clamp(value, 0, 1) : throw new InvalidOperationException("Ask HitSteps.May first, or a blow that can't hurt them tires their guard.");
    }

    /// <summary>What share of it was turned aside, by their guard and by anything else, from 0 to 1.</summary>
    public readonly float Turned => 1 - (1 - guarded) * (1 - aside);

    /// <summary>Whether it doesn't touch them at all, and why it came to nothing, for the log of blows.</summary>
    public bool Spared { get; private set; }
    public string? Why { get; set; }

    /// <summary>How much health it really took.</summary>
    public double Lost { get; set; }

    /// <summary>Whether it brought them down.</summary>
    public bool Fells { get; set; }

    /// <summary>Which way and how far it pushes them, in metres, and what it does to them. Both come from Worlds before the game's own ninth step is asked.</summary>
    public Vector3 Moves { get; set; }
    public HitDoes Does { get; set; }
    internal bool Asked { get; set; }

    /// <summary>It is turned aside, all of it or a share. Two halves come to three quarters.</summary>
    public void TurnAside(float share = 1, string? why = null)
    {
        aside = 1 - (1 - aside) * (1 - Math.Clamp(share, 0, 1));
        Why ??= why;
    }

    /// <summary>In the first step: it may not hurt them. Nothing else is asked, and nothing happens to them.</summary>
    public void Spare(string? why = null) => (Spared, Why) = (true, why ?? Why);
}

/// <summary>One of the game's own steps.</summary>
public delegate void HitRule<TOf>(ref Impact<TOf> hit);

/// <summary>
/// The one road from a hit to a wound, for everybody. A game puts a formula into each of the nine steps or leaves it empty, and an empty one does nothing. Only
/// the ninth has an answer of Worlds' own, which the game may change: the push by force against weight, a stagger from a heavy blow, and a flinch from a light one.
/// </summary>
/// <typeparam name="TOf">The game's own word for who strikes whom and with what.</typeparam>
public sealed class HitSteps<TOf>
{
    private readonly HitRule<TOf>?[] steps = new HitRule<TOf>?[(int)HitStep.Push + 1];
    private readonly List<(HitStep After, string Name, HitRule<TOf> Rule)> more = [];

    /// <summary>Whether it may hurt them at all. If not, it says <see cref="Impact{TOf}.Spare"/>.</summary>
    public HitRule<TOf>? Allows { get => steps[(int)HitStep.May]; set => steps[(int)HitStep.May] = value; }
    public HitRule<TOf>? Noticed { get => steps[(int)HitStep.Noticed]; set => steps[(int)HitStep.Noticed] = value; }

    /// <summary>What turns it aside besides a guard.</summary>
    public HitRule<TOf>? Aside { get => steps[(int)HitStep.Aside]; set => steps[(int)HitStep.Aside] = value; }
    public HitRule<TOf>? Strength { get => steps[(int)HitStep.Strength]; set => steps[(int)HitStep.Strength] = value; }
    public HitRule<TOf>? Critical { get => steps[(int)HitStep.Critical]; set => steps[(int)HitStep.Critical] = value; }
    public HitRule<TOf>? Armour { get => steps[(int)HitStep.Armour]; set => steps[(int)HitStep.Armour] = value; }

    /// <summary>
    /// Takes the harm from them, and says in <see cref="Impact{TOf}.Lost"/> and <see cref="Impact{TOf}.Fells"/> what came of it. It is for a game without a
    /// ledger. Under <see cref="Strikes"/> the harm is done by <see cref="Actors.Harm"/> alone, and one that is set here is an error.
    /// </summary>
    public HitRule<TOf>? Harm { get => steps[(int)HitStep.Harm]; set => steps[(int)HitStep.Harm] = value; }
    public HitRule<TOf>? Stays { get => steps[(int)HitStep.Stays]; set => steps[(int)HitStep.Stays] = value; }

    /// <summary>What the game changes about the push, and about whether they flinch, stagger or fall.</summary>
    public HitRule<TOf>? Push { get => steps[(int)HitStep.Push]; set => steps[(int)HitStep.Push] = value; }

    /// <summary>Puts a step of the game's own after one of the nine, and after those that were put there before. One with a name that is there already takes its place.</summary>
    public void After(HitStep step, string name, HitRule<TOf> rule)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(rule);
        int there = more.FindIndex(one => one.Name == name);
        if (there < 0) more.Add((step, name, rule));
        else more[there] = (step, name, rule);
    }

    /// <summary>
    /// The first step: whether the blow may hurt them at all. A game that has a guard asks this first, then the guard, sets <see cref="Impact{TOf}.Stops"/>, and
    /// then has <see cref="Meets"/> do the rest.
    /// </summary>
    public bool May(ref Impact<TOf> hit)
    {
        if (hit.Asked) return !hit.Spared;
        hit.Asked = true;
        Takes(HitStep.May, ref hit);
        return !hit.Spared;
    }

    /// <summary>All the steps, but for a first one that was asked already. Afterwards the hit says what came of it, and <see cref="Doing.Takes{TOf}"/> has it happen.</summary>
    /// <param name="hit">The hit.</param>
    /// <param name="struck">What whoever is struck is doing.</param>
    /// <param name="reels">What a hit does to them.</param>
    public void Meets(ref Impact<TOf> hit, Doing struck, in ReelValues reels)
    {
        ArgumentNullException.ThrowIfNull(struck);
        if (!May(ref hit)) return;
        UntilHarm(ref hit);
        Takes(HitStep.Harm, ref hit);
        AfterHarm(ref hit, struck, reels);
    }

    /// <summary>Steps two to six, and how much harm is left to be done after them.</summary>
    internal void UntilHarm(ref Impact<TOf> hit)
    {
        for (HitStep step = HitStep.Noticed; step < HitStep.Harm; step++) Takes(step, ref hit);
        // Harm without end is still nothing when all of it was turned aside.
        hit.Harm = hit.Turned >= 1 ? 0 : Math.Max(0, hit.Harm * (1 - hit.Turned));
    }

    /// <summary>What the game has put after the harm, once <see cref="Actors.Harm"/> has done it and the hit says how much was lost.</summary>
    internal void HarmIsDone(ref Impact<TOf> hit) => Takes(HitStep.Harm, ref hit);

    /// <summary>The last two steps.</summary>
    internal void AfterHarm(ref Impact<TOf> hit, Doing struck, in ReelValues reels)
    {
        Takes(HitStep.Stays, ref hit);
        hit.Moves = (hit.Way with { Y = 0 }) * (hit.Push / MathF.Max(reels.Lightest, reels.Weight)) * (1 - hit.Turned);
        hit.Does = hit.Fells ? HitDoes.Fall
            : hit.Turned >= 1 || struck.Is == DoingIs.Down ? HitDoes.Nothing
            : hit.Again ? HitDoes.Nothing
            : hit.Heavy && reels.Weight < reels.StandsFrom ? HitDoes.Stagger
            // One that armour took whole is only felt.
            : hit.Harm > 0 && struck.Flinches(reels) ? HitDoes.Flinch
            : HitDoes.Jolt;
        Takes(HitStep.Push, ref hit);
    }

    private void Takes(HitStep step, ref Impact<TOf> hit)
    {
        steps[(int)step]?.Invoke(ref hit);
        for (int i = 0; i < more.Count; i++) if (more[i].After == step) more[i].Rule(ref hit);
    }
}
