using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace RustyWorlds.Actors;

/// <summary>
/// What a choice is worth to somebody at one moment, and why, or why they can't take it at all. It is a plain value, so weighing makes no new memory.
/// </summary>
/// <example><code>
/// far &gt; reach ? Worth.Cannot("too far") : Worth.Of(40, "in reach").And(guarded ? 20 : 0, "a guard is up, and this costs more to stop")
/// </code></example>
public struct Worth
{
    /// <summary>So many reasons are kept. Any further ones still count, but aren't told.</summary>
    public const int MostReasons = 6;

    [InlineArray(MostReasons)]
    private struct Kept { private (string Why, float Share) first; }

    private Kept kept;
    private int count;

    /// <summary>What it is worth, all shares together. Nothing below 0 is ever chosen.</summary>
    public float Number { get; private set; }

    /// <summary>Why it can't be done now, or null if it can.</summary>
    public string? WhyNot { get; private set; }
    public readonly bool IsPossible => WhyNot is null;

    /// <summary>It is worth so much.</summary>
    /// <param name="number">How much. Only how much it is against the others on the list counts.</param>
    /// <param name="why">Why, in the game's words.</param>
    public static Worth Of(float number, string why) => default(Worth).And(number, why);

    /// <summary>It can't be done now.</summary>
    /// <param name="why">Why, in the game's words: "too far", "not their turn".</param>
    public static Worth Cannot(string why)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(why);
        return new() { WhyNot = why };
    }

    /// <summary>The same, worth so much more, or less if the share is below 0. A share of 0 is no reason, and isn't told.</summary>
    public readonly Worth And(float share, string why)
    {
        if (!float.IsFinite(share)) throw new ArgumentOutOfRangeException(nameof(share));
        if (share == 0 || !IsPossible) return this;
        Worth more = this;
        more.Number += share;
        if (count < MostReasons) more.kept[more.count++] = (why, share);
        return more;
    }

    /// <summary>In words: "60: in reach 40, a guard is up 20", or why not.</summary>
    public override readonly string ToString()
    {
        if (WhyNot is not null) return WhyNot;
        StringBuilder says = new(Number.ToString("0.##", CultureInfo.InvariantCulture));
        for (int i = 0; i < count; i++)
        {
            says.Append(i == 0 ? ": " : ", ").Append(kept[i].Why);
            // One reason alone is all of it.
            if (count > 1) says.Append(' ').Append(kept[i].Share.ToString("0.##", CultureInfo.InvariantCulture));
        }
        return says.ToString();
    }
}

/// <summary>What a choice is worth at a moment.</summary>
/// <typeparam name="T">What somebody goes by when they choose, as the game has it: only what they know themselves.</typeparam>
public delegate Worth Weighs<T>(in T moment);

/// <summary>One thing somebody could do: a blow, a guard, a step back, waiting. The game has a list of them for each kind of creature.</summary>
/// <remarks>A game may give its own more to say, such as which blow it is.</remarks>
/// <param name="Name">The game's word for it, which no other on the list has.</param>
/// <param name="Weighs">What it is worth now, or why it can't be done. It changes nothing, and says the same whenever it is asked about the same.</param>
public record Choice<T>(string Name, Weighs<T> Weighs)
{
    /// <summary>How long it is kept to at least, in seconds, as long as it stays possible and nothing happens to them.</summary>
    public float AtLeast { get; init; }
}

/// <summary>How somebody chooses. A few of these, with a list, make one kind of creature different from another.</summary>
public sealed record ChooserValues
{
    /// <summary>
    /// From what share of the best another is still nearly as good, from 0 to 1. Among those the dice decide, by what each is worth. At 1 the best is always taken, and at 0
    /// anything possible may be.
    /// </summary>
    public float Nearly { get; init; } = .8f;

    /// <summary>How many times as good something else has to be before they change their mind when nothing has happened.</summary>
    public float Clearly { get; init; } = 1.25f;

    /// <summary>How long after a look they look again if nothing happens, in seconds, a hundredth at least. Infinite, and they wait for something to happen.</summary>
    public float Every { get; init; } = .33f;

    /// <summary>How long they need to see what somebody else does before they can answer it, in seconds.</summary>
    public float Answers { get; init; } = .3f;

    internal ChooserValues Validate()
    {
        if (!(Nearly is >= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(Nearly));
        if (!(Clearly >= 1)) throw new ArgumentOutOfRangeException(nameof(Clearly));
        if (!(Every >= .01f)) throw new ArgumentOutOfRangeException(nameof(Every));
        if (!(Answers >= 0 && float.IsFinite(Answers))) throw new ArgumentOutOfRangeException(nameof(Answers));
        return this;
    }
}

/// <summary>What a save keeps of a <see cref="Chooser{T}"/>, beside its <see cref="Dice"/>.</summary>
/// <param name="Chosen">The name of what they are at, or null.</param>
/// <param name="For">For how long they have been.</param>
/// <param name="LooksIn">In how long they look again if nothing happens, or null if they don't.</param>
/// <param name="Sees">In how long they will have seen what has happened already, the soonest first.</param>
public sealed record ChoosingState(string? Chosen, double For, double? LooksIn, IReadOnlyList<double> Sees);
