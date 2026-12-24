using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>
/// The part of a thing that sets something off elsewhere and stays as it was left: a lever that moves a gate, a tap, a lamp's
/// chain. Anyone who can use things can move it, and which way it stands is kept in a save.
/// </summary>
/// <param name="turn">What is done to it, and in what words.</param>
/// <param name="back">What is done to move it back. Left out, it moves once and for good.</param>
/// <param name="sets">Does what it is for, given whether it is on now. Asked again when a save is loaded.</param>
public sealed class Switch(Use turn, Use? back, Action<bool> sets) : IOffersUses, IKeeps, IShows
{
    /// <summary>Whether it has been moved.</summary>
    public bool On { get; private set; }

    /// <summary>What shows of it when it is off and when it is on.</summary>
    public (string Off, string On) Looks { get; init; } = ("up", "down");

    /// <summary>Why it can't be moved just now, given whether it is on, such as somebody who stands under the gate. Null when it can.</summary>
    public Func<bool, string?>? Holds { get; init; }

    public string Part => "switch";
    public IReadOnlyList<Verb> Verbs { get; } = back is Use other && other.Verb != turn.Verb ? [turn.Verb, other.Verb] : [turn.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        if ((On ? back : turn) is Use use) uses.Add(Holds?.Invoke(On) is string why ? use with { WhyNot = why } : use);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        Set(!On);
        return null;
    }

    public void Show(List<Fact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        string looks = On ? Looks.On : Looks.Off;
        facts.Add(new Fact("stands", looks, looks));
    }

    public string? Read() => On ? "on" : null;
    public void Restore(string kept) => Set(kept == "on");

    private void Set(bool on)
    {
        On = on;
        sets(on);
    }
}
