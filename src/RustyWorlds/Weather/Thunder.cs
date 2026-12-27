namespace RustyWorlds.Weather;

/// <summary>Thunder that somebody hears now.</summary>
/// <param name="Strike">Of which strike.</param>
/// <param name="Metres">How far that is from them.</param>
/// <param name="After">How many seconds of play after the flash.</param>
public readonly record struct Clap(Strike Strike, double Metres, double After);

/// <summary>
/// What a player sees and hears of the lightning: each flash at its moment on the clock, and its thunder later by how far off it was. The thunder takes
/// seconds of play, because it is for the ears: where a second of play is a minute of the world it still rolls in after ten seconds from three kilometres.
/// <para>No rule goes by this. What a strike does is a line on the clock's list (<see cref="Lightning.Line"/>), and nothing of this is in a save.</para>
/// </summary>
/// <param name="lightning">Which strikes there are.</param>
/// <param name="skips">If the clock goes on by more than this at once, hours have passed, and nobody has seen or heard what was in them.</param>
/// <example><code>
/// thunder.Step(clock.Now, seconds, ears.X, ears.Z, flashes, claps);
/// foreach (Strike flash in flashes) sky.Flash(flash);
/// foreach (Clap clap in claps) Play(clap.Metres &lt; 1500 ? crack : rumble, clap.Strike);
/// </code></example>
public sealed class Thunder(Lightning lightning, double skips)
{
    /// <summary>How fast sound goes, in metres a second.</summary>
    public const double Speed = 340;

    /// <summary>For how much of the clock the next strikes are worked out in one go, against how much it may go on at once.</summary>
    private const double Pieces = 4;

    private readonly Lightning lightning = lightning ?? throw new ArgumentNullException(nameof(lightning));
    private readonly double skips = skips > 0 ? skips : throw new ArgumentOutOfRangeException(nameof(skips));
    private readonly List<Strike> coming = [], added = [];
    private readonly List<(Strike Strike, double Ago)> rolling = [];
    private double now = double.NaN, until = double.NaN;
    private int revision;

    /// <summary>How far a flash is seen and thunder heard, in metres. On a still day thunder carries fifteen kilometres.</summary>
    public double Seen { get; init; } = 30_000;
    public double Heard { get; init; } = 15_000;

    /// <summary>Goes on by a step of play.</summary>
    /// <param name="now">The time by the game's clock.</param>
    /// <param name="seconds">How many seconds of play have passed. None while the world stands still, and then no thunder comes nearer either.</param>
    /// <param name="x">Where the player is, in metres.</param>
    /// <param name="z">The same.</param>
    /// <param name="flashes">Is cleared, and is given every strike that flashes in this step.</param>
    /// <param name="claps">Is cleared, and is given the thunder that is heard in it.</param>
    public void Step(double now, double seconds, double x, double z, List<Strike> flashes, List<Clap> claps)
    {
        ArgumentNullException.ThrowIfNull(flashes);
        ArgumentNullException.ThrowIfNull(claps);
        flashes.Clear();
        claps.Clear();
        // Also the first step, and a clock that was put back.
        if (!(now >= this.now && now - this.now <= skips))
        {
            coming.Clear();
            rolling.Clear();
            (this.now, until) = (now, double.NaN);
            return;
        }
        for (int i = 0; i < rolling.Count; i++) rolling[i] = rolling[i] with { Ago = rolling[i].Ago + seconds };
        if (!(now <= until) || revision != lightning.Revision)
        {
            coming.Clear();
            (until, revision) = (now + skips * Pieces, lightning.Revision);
            lightning.Between(x, z, Math.Max(Seen, Heard), this.now, until, coming);
        }
        this.now = now;
        foreach (Strike strike in added) Flash(strike, x, z, flashes);
        added.Clear();
        while (coming.Count > 0 && coming[0].At <= now)
        {
            Flash(coming[0], x, z, flashes);
            coming.RemoveAt(0);
        }
        for (int i = rolling.Count - 1; i >= 0; i--)
        {
            (Strike strike, double ago) = rolling[i];
            double metres = strike.From(x, z);
            if (ago * Speed < metres) continue;
            rolling.RemoveAt(i);
            if (metres <= Heard) claps.Add(new(strike, metres, ago));
        }
    }

    /// <summary>One that isn't in any front, for a trial or a story. It flashes in the next step.</summary>
    public void Add(Strike strike) => added.Add(strike);

    private void Flash(in Strike strike, double x, double z, List<Strike> flashes)
    {
        double metres = strike.From(x, z);
        if (metres <= Seen) flashes.Add(strike);
        if (metres <= Heard) rolling.Add((strike, 0));
    }
}
