using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace RustyWorlds.Living;

/// <summary>What a second dose does to the time that is left, or to the strength.</summary>
public enum Keeps
{
    /// <summary>It stays as it was.</summary>
    Had,

    /// <summary>The longer or the stronger of the two.</summary>
    Greater,

    /// <summary>Both together.</summary>
    Sum,

    /// <summary>That of the new dose, counted from now.</summary>
    New,
}

/// <summary>What happens when someone who carries an effect gets the same one again. The game chooses once for the time and once for the strength.</summary>
public readonly record struct SecondDose(Keeps Time, Keeps Strength)
{
    internal enum Whole { No, Beside, Replaces, Longer }

    internal Whole AsAWhole { get; private init; }

    /// <summary>It does nothing.</summary>
    public static SecondDose Nothing => new(Keeps.Had, Keeps.Had);

    /// <summary>Both work side by side, each with its own time.</summary>
    public static SecondDose Beside => new() { AsAWhole = Whole.Beside };

    /// <summary>The first is over, and the new one begins.</summary>
    public static SecondDose Replaces => new() { AsAWhole = Whole.Replaces };

    /// <summary>Whichever lasts longer works, with its own strength. The other is over, or never begins.</summary>
    public static SecondDose LongerOne => new() { AsAWhole = Whole.Longer };
}

/// <summary>What becomes of an effect when something happens to its carrier.</summary>
public enum Then
{
    /// <summary>It goes on.</summary>
    GoesOn,

    /// <summary>It stands still until that is over, and has as much time left then as before.</summary>
    Waits,

    /// <summary>It is over.</summary>
    Ends,
}

/// <summary>A number that is different for as long as an effect lasts.</summary>
/// <param name="Stat">Which number.</param>
/// <param name="Amount">By how much, for a strength of one: what is added, or which share is added when it multiplies. A limit is the same at any strength.</param>
/// <param name="Kind">Whether it adds, multiplies or limits.</param>
public readonly record struct StatChange(StatId Stat, double Amount, StatModifierKind Kind = StatModifierKind.Add)
{
    internal double At(double strength) => Kind switch
    {
        StatModifierKind.Add => Amount * strength,
        StatModifierKind.Multiply => 1 + Amount * strength,
        _ => Amount,
    };
}

/// <summary>One of the times at which an effect acts.</summary>
/// <param name="Who">Who carries it.</param>
/// <param name="Actor">Their parts.</param>
/// <param name="Effect">The effect.</param>
/// <param name="Time">Which of its times this is, beginning with 0.</param>
/// <param name="At">When it is, by the game's clock.</param>
public readonly record struct Acting(ActorId Who, Actor Actor, Effect Effect, long Time, double At);

/// <summary>
/// A kind of effect: a poison, a blessing, numbness. The game writes one for each, once, and Worlds knows none of them. All
/// times are in the units of the game's clock. Whoever writes one in seconds of play multiplies by the clock's pace.
/// </summary>
/// <param name="name">The game's word for it. A save goes by this.</param>
public sealed class EffectKind(string name)
{
    public string Name { get; } = !string.IsNullOrWhiteSpace(name) ? name : throw new ArgumentException("An effect needs a name.", nameof(name));

    /// <summary>What counts as the same effect. Kinds that share this word meet as a second dose. It is the name, unless the game says otherwise.</summary>
    public string Same { get; init; } = name;

    public SecondDose Second { get; init; } = new(Keeps.Greater, Keeps.Greater);

    /// <summary>How strong it can get by adding up, for one that is carried already. Null when there is no limit.</summary>
    public Func<Effect, double>? Most { get; init; }

    /// <summary>How far apart the times are at which it acts, counted from when it begins. Null when it only is there.</summary>
    public double? Every { get; init => field = value is null or > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); }

    /// <summary>Whether it acts as it begins, and that is the first of its times. An effect of three rounds acts three times either way.</summary>
    public bool AtOnce { get; init; }

    /// <summary>
    /// How much health it takes at one of its times, or gives when it is less than nothing. Many times are worked out in one go
    /// and also ahead, to find out when someone falls. So it may go only by the effect and the number of the time, and changes
    /// nothing. Dice go by <see cref="Effect.Number"/>. Whether this harm may touch them (<see cref="Actors.IHarmRules.MayHurt"/>)
    /// is asked for each amount and not each time, and asked
    /// again before the clock goes on. So there it may go only by the blow and by what holds for a while, such as armour.
    /// </summary>
    public Func<Effect, long, double>? Takes { get; init; }

    /// <summary>How much health it always leaves someone. Hunger that never takes the last point leaves one.</summary>
    public double Leaves { get; init; }

    /// <summary>
    /// Whatever else happens at each of its times, after the harm. The clock stops for every one of them, so this is for what
    /// comes once a day, or for a few times.
    /// </summary>
    public Action<Acting>? Acts { get; init; }

    /// <summary>The numbers that are different while it lasts. They are as they would have been without it once it is over.</summary>
    public IReadOnlyList<StatChange> Changes { get; init; } = [];

    public Then WhenDown { get; init; } = Then.GoesOn;

    /// <summary>
    /// When its carrier is dead. No time passes for a body then, so it is over, or it waits and stays on the body as it was at
    /// that moment, like the poison in a deer's meat.
    /// </summary>
    public Then WhenDead
    {
        get;
        init => field = value != Then.GoesOn ? value : throw new ArgumentOutOfRangeException(nameof(value), "Nothing goes on in the dead. It ends with them, or waits.");
    } = Then.Ends;

    /// <summary>When its carrier is left behind, or is nowhere near the player for another reason.</summary>
    public Then WhenAway { get; init; } = Then.GoesOn;

    /// <summary>When its carrier is given new numbers, as in another shape (<see cref="Harm.Renew"/>). Waiting is the same as going on.</summary>
    public Then WhenRenewed { get; init; } = Then.GoesOn;

    public override string ToString() => Name;
}
