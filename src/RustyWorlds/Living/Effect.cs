using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace RustyWorlds.Living;

/// <summary>Why an effect is over.</summary>
public enum Ending
{
    RanOut,
    Cured,

    /// <summary>Something took it off that is no cure, such as water.</summary>
    TakenOff,

    /// <summary>Nothing of its strength is left.</summary>
    UsedUp,

    /// <summary>Another of the same kind took its place.</summary>
    Replaced,

    /// <summary>What it came from is gone: the ring is off, the creature let go.</summary>
    CauseGone,
    CarrierFell,
    CarrierDied,

    /// <summary>Its carrier has other numbers now, and it isn't among what they kept.</summary>
    CarrierChanged,
    LeftBehind,
}

/// <summary>An effect as plain values, for a save. It carries on from there, and nothing it did at the start is done again.</summary>
public sealed record EffectState(string Kind, long Number, double Strength, double First, double Begins, double? Lasts, long Times, bool Begun)
{
    public ActorId? By { get; init; }
    public string? From { get; init; }
    public double? WaitsSince { get; init; }
    public double Taken { get; init; }
}

/// <summary>One effect on one person.</summary>
public sealed class Effect
{
    // Changes to numbers are taken back from the numbers they were made to, also when someone has others by now.
    private readonly List<(Stat Stat, StatModifierHandle Change)> changed = [];

    internal Effect(EffectKind kind, long number) => (Kind, Number) = (kind, number);

    public EffectKind Kind { get; }

    /// <summary>Which of the effects on this person it is, in the order they came. No two that are on them at once have the same.</summary>
    public long Number { get; }
    public double Strength { get; internal set; }

    /// <summary>How strong it was to begin with.</summary>
    public double First { get; internal init; }

    /// <summary>Who did it, if anyone.</summary>
    public ActorId? By { get; internal init; }

    /// <summary>What it comes from, by the game's word for it, such as one certain ring.</summary>
    public string? From { get; internal init; }

    /// <summary>When it begins or began. While it waits, this is as it was before.</summary>
    public double Begins { get; internal set; }

    /// <summary>How long it lasts in all, or null when something else has to end it.</summary>
    public double? Lasts { get; internal set; }

    /// <summary>How often it has acted.</summary>
    public long Times { get; internal set; }
    public bool Begun { get; internal set; }

    /// <summary>How much health it has really taken so far.</summary>
    public double Taken { get; internal set; }

    /// <summary>Since when it has stood still, if it does.</summary>
    public double? WaitsSince { get; internal set; }

    /// <summary>How much time is left until it is over, or null when it lasts until something ends it. One that is still to begin has that time as well.</summary>
    public double? Left(double now) => Lasts is double lasts ? Math.Max(0, Begins + lasts - (WaitsSince ?? now)) : null;

    /// <summary>
    /// When one of its times is, by the game's clock, beginning with 0. A harm that goes by daylight asks this in
    /// <see cref="EffectKind.Takes"/>, and is then the same however the time passes, also for someone who was away. One that
    /// stands still meanwhile is later by as long.
    /// </summary>
    public double At(long time) => Kind.Every is double every ? Begins + (Kind.AtOnce ? time : time + 1) * every : throw new InvalidOperationException($"{Kind} acts at no times of its own.");

    // What a run through time writes down while it goes on.
    internal double Lost { get; set; }
    internal long Ahead { get; set; }
    internal double NextAt { get; private set; }
    internal Phase NextIs { get; private set; }
    internal (double Harm, bool Is)? May { get; set; }

    /// <summary>What can come of a body as time passes. Of two at one moment, the first here comes first.</summary>
    internal enum Phase
    {
        Begins,
        Acts,
        Ends,
        GetsUp,

        /// <summary>A mark on a gauge is reached, or is over.</summary>
        Marks,

        /// <summary>The game is asked anew how fast a gauge changes.</summary>
        Asks,
        Nothing,
    }

    /// <summary>What comes next of it, when it has acted this often.</summary>
    internal void Look(long times)
    {
        (NextAt, NextIs) = (double.PositiveInfinity, Phase.Nothing);
        if (WaitsSince is not null) return;
        if (!Begun) (NextAt, NextIs) = (Begins, Phase.Begins);
        else if (Kind.Every is double every && (Kind.Takes is not null || Kind.Acts is not null) && ActsAfter(times, every) is double gone)
            (NextAt, NextIs) = (Begins + (Lasts is double lasts ? Math.Min(gone, lasts) : gone), Phase.Acts);
        else if (Lasts is double all) (NextAt, NextIs) = (Begins + all, Phase.Ends);
    }

    /// <summary>
    /// How long after it began it acts again, or null when it doesn't. One that lasts four hours and acts each hour does so four
    /// times, whether the first is at the start or the last at the end. The slack is for how finely a late time can be told.
    /// </summary>
    private double? ActsAfter(long times, double every)
    {
        double gone = (Kind.AtOnce ? times : times + 1) * every, slack = every * 1e-6;
        return Lasts is not double lasts || (Kind.AtOnce ? gone < lasts - slack : gone <= lasts + slack) ? gone : null;
    }

    internal void PutOn(StatsComponent numbers)
    {
        foreach (StatChange change in Kind.Changes)
            if (numbers.TryGetStat(change.Stat, out Stat? stat)) changed.Add((stat, stat.AddModifier(change.At(Strength), change.Kind)));
    }

    internal void TakeOff()
    {
        foreach ((Stat stat, StatModifierHandle change) in changed) stat.RemoveModifier(change);
        changed.Clear();
    }

    internal EffectState Read() => new(Kind.Name, Number, Strength, First, Begins, Lasts, Times, Begun) { By = By, From = From, WaitsSince = WaitsSince, Taken = Taken };

    internal static Effect Restored(EffectState saved, EffectKind kind) => new(kind, saved.Number)
    {
        Strength = saved.Strength, First = saved.First, By = saved.By, From = saved.From, Begins = saved.Begins, Lasts = saved.Lasts, Times = saved.Times, Begun = saved.Begun, WaitsSince = saved.WaitsSince, Taken = saved.Taken,
    };

    public override string ToString() => $"{Kind.Name} {Number}";
}
