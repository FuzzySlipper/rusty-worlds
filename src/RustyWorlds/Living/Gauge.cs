using Rusty.Engine.Mechanics;

namespace RustyWorlds.Living;

/// <summary>A gauge as plain values, for a save.</summary>
/// <param name="Kind">Its kind's name.</param>
/// <param name="Amount">How much there is.</param>
/// <param name="Marks">Which marks they have reached and been told of, by name.</param>
public sealed record GaugeState(string Kind, double Amount, IReadOnlyList<string> Marks)
{
    public double? QuietUntil { get; init; }

    /// <summary>When the game was last asked how fast it changes, and what it said, for one that goes by another amount.</summary>
    public double? Asked { get; init; }
    public double Rate { get; init; }
}

/// <summary>One gauge of one person: what there is to know about it beside the amount, which is in their numbers.</summary>
public sealed class Gauge
{
    private readonly bool[] reached;

    internal Gauge(GaugeKind kind) => (Kind, reached) = (kind, new bool[kind.Marks.Count]);

    public GaugeKind Kind { get; }

    /// <summary>How much it changes in one unit of the clock's time, by what the game said last.</summary>
    public double Rate { get; internal set; }

    /// <summary>Until when nothing comes back, or null.</summary>
    public double? QuietUntil { get; internal set; }

    /// <summary>Whether they have reached this mark, and haven't got better since.</summary>
    public bool Is(GaugeMark mark)
    {
        for (int i = 0; i < reached.Length; i++) if (Kind.Marks[i] == mark) return reached[i];
        return false;
    }

    /// <summary>Whether it is still too soon after a cost for anything to come back at this rate.</summary>
    internal bool IsQuiet(double now, double rate) => now < QuietUntil && (Kind.Empty ? rate < 0 : rate > 0);

    /// <summary>How fast it really changes at this moment, with the quiet after a cost.</summary>
    internal double RateAt(double now) => IsQuiet(now, Rate) ? 0 : Rate;

    internal double? Asked { get; set; }

    // What the last look ahead went by, and what a run through time writes down.
    internal (double Now, double Most) Reckoned { get; set; }
    internal double NextAt { get; private set; }
    internal Effect.Phase NextIs { get; private set; }
    internal int NextMark { get; private set; }

    /// <summary>What comes of it next, if it goes on from this moment as it does.</summary>
    internal void Look(Track track, double now)
    {
        (NextAt, NextIs) = (double.PositiveInfinity, Effect.Phase.Nothing);
        double range = track.MaximumValue - track.Minimum, rate = RateAt(now), had = track.Current;
        for (int i = 0; i < reached.Length; i++)
        {
            GaugeMark mark = Kind.Marks[i];
            double lacks = track.Minimum + range * (reached[i] ? mark.Until : mark.At) - had;
            bool up = mark.Low == reached[i];
            // There already, but for what sums leave over, or on the way there.
            double at = up ? lacks <= range * Bodies.Sliver ? now : rate > 0 ? now + lacks / rate : double.PositiveInfinity
                : lacks >= range * -Bodies.Sliver ? now : rate < 0 ? now + lacks / rate : double.PositiveInfinity;
            if (at < NextAt) (NextAt, NextIs, NextMark) = (at, Effect.Phase.Marks, i);
        }
        if (Math.Min(QuietUntil ?? double.PositiveInfinity, NextAsked(now)) is double anew && anew < NextAt) (NextAt, NextIs) = (Math.Max(anew, now), Effect.Phase.Asks);
    }

    /// <summary>When the game has to be asked again how fast it changes.</summary>
    internal double NextAsked(double now) => Kind.Every is not double every ? double.PositiveInfinity
        : Asked is double asked ? (Math.Floor(asked / every + 1e-6) + 1) * every : now;

    /// <summary>They have come to a mark, or are over it. Returns whether they reached it.</summary>
    internal bool Cross(int mark) => reached[mark] = !reached[mark];

    internal GaugeState? Read(Track track)
    {
        bool fresh = track.Current == Fresh(track) && QuietUntil is null && Asked is null && !reached.Contains(true);
        return fresh ? null : new(Kind.Name, track.Current, [.. Kind.Marks.Where((_, i) => reached[i]).Select(static mark => mark.Name)]) { QuietUntil = QuietUntil, Asked = Asked, Rate = Asked is null ? 0 : Rate };
    }

    internal double Fresh(Track track) => Kind.Empty ? track.Minimum : track.MaximumValue;

    internal static Gauge Restored(GaugeState? saved, GaugeKind kind)
    {
        Gauge gauge = new(kind) { Rate = saved?.Rate ?? 0, QuietUntil = saved?.QuietUntil, Asked = saved?.Asked };
        for (int i = 0; i < gauge.reached.Length; i++) gauge.reached[i] = saved?.Marks.Contains(kind.Marks[i].Name) ?? false;
        return gauge;
    }

    public override string ToString() => Kind.Name;
}

/// <summary>
/// One thing that is on somebody, for a list that they are shown: an effect at work, or a mark they have reached. The game
/// gives it a picture and words.
/// </summary>
/// <param name="Name">The name of the effect's kind or of the mark.</param>
/// <param name="Strength">How strong the effect is, or how full the gauge, as a share of all there can be.</param>
/// <param name="Left">How much time is left until it is over as things are now, or null when it isn't getting better by itself.</param>
/// <param name="Effect">The effect, if it is one.</param>
/// <param name="Gauge">The gauge that the mark is on, if it is one.</param>
public readonly record struct Sign(string Name, double Strength, double? Left, Effect? Effect = null, Gauge? Gauge = null);
