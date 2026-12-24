namespace RustyWorlds.Time;

/// <summary>
/// One line in a game's list of what follows the clock. The game writes the list once, when it makes its
/// <see cref="Clock"/>, and its order is the order of whatever happens at the same moment. One thing may stand on several
/// lines: hunger grows, and it is due when the stomach is empty.
/// <para>What can be worked out from the time alone, such as the sun, needs no line and reads <see cref="Clock.Now"/>. What
/// counts seconds of play, such as a cooldown, needs none either and reads <see cref="Clock.Played"/>.</para>
/// </summary>
public abstract class Timed
{
    private protected Timed(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <summary>The game's word for it, for messages and tests.</summary>
    public string Name { get; }
}

/// <summary>Something with moments of its own, at which it happens.</summary>
public abstract class Dated : Timed
{
    private readonly Action<double> happens;

    private protected Dated(string name, Action<double> happens) : base(name) => this.happens = happens;

    internal abstract double? Next { get; }
    internal virtual void Happen(double at) => happens(at);
}

/// <summary>
/// Something that names the moment at which it wants to happen: rent that runs out, a deadline, the end of a poison, an empty
/// stomach. It is asked again after everything that happens, so it may change its mind at any time.
/// </summary>
/// <param name="name">The game's word for it.</param>
/// <param name="at">
/// The next moment, or null while there is none. For something that grows, it is when it will get there as things are now: the
/// clock asks again when they change.
/// </param>
/// <param name="happens">Lets it happen, and is given that moment. Afterwards it has to name a later moment, or none.</param>
public sealed class Due(string name, Func<double?> at, Action<double> happens) : Dated(name, happens)
{
    internal override double? Next => at();
}

/// <summary>
/// Something that goes in steps: a round, a daily wage, a roll for whoever may come. Its moments are fixed on the clock, such
/// as every whole hour, and are never counted from when the player lay down.
/// </summary>
/// <param name="name">The game's word for it.</param>
/// <param name="period">How far apart its moments are.</param>
/// <param name="happens">Lets it happen, once for each moment, and is given that moment.</param>
/// <param name="offset">How long after a whole period they fall: six hours, for every day at six.</param>
public sealed class Every(string name, double period, Action<double> happens, double offset = 0) : Dated(name, happens)
{
    private readonly double period = period > 0 ? period : throw new ArgumentOutOfRangeException(nameof(period));

    /// <summary>For something loaded from a save: the time it had reached.</summary>
    public double From { init => Reached = value; }

    /// <summary>The time up to which its moments have happened.</summary>
    public double Reached { get; internal set; } = double.NaN;

    internal override double? Next => After(Reached, period, offset);

    internal override void Happen(double at)
    {
        Reached = at;
        base.Happen(at);
    }

    /// <summary>The first fixed moment later than this.</summary>
    internal static double After(double time, double period, double offset)
    {
        double many = Math.Floor((time - offset) / period) - 1, at;
        do at = ++many * period + offset;
        while (at <= time);
        return at;
    }
}

/// <summary>
/// A change in conditions, at which nothing happens by itself: dawn, the weather turning. No stretch of time runs across one,
/// so everything steady can count on the light and the weather being the same all through what it is told of.
/// <para>It goes by the time given and nothing else, such as whether the player has been told. Something saved earlier than the
/// rest still has to come past it.</para>
/// </summary>
/// <param name="name">The game's word for it.</param>
/// <param name="after">The next change later than the time given, or null when there is none.</param>
public sealed class Turns(string name, Func<double, double?> after) : Timed(name)
{
    internal double? After(double time) => after(time);
}

/// <summary>
/// Something that grows or fades: hunger, healing, wet ground. It is told of every stretch of time, and those may be cut
/// anywhere, so it may go only by what holds all through the stretch. What feeds on something else that is growing, such as a
/// chill on wetness, goes in steps instead (<see cref="Every"/>). What matters when it gets somewhere is also
/// <see cref="Due"/> then: from here nobody can ask for the player, or begin or end anything.
/// </summary>
/// <param name="name">The game's word for it.</param>
/// <param name="passes">
/// Is told of a stretch. Ask for the light and the weather as they were at its beginning, which is also what the clock reads,
/// unless something saved earlier than the clock is catching up.
/// </param>
public sealed class Steady(string name, Action<Stretch> passes) : Timed(name)
{
    /// <summary>For something loaded from a save: the time it had reached. It is told of the rest first.</summary>
    public double From { init => Reached = value; }

    /// <summary>The time up to which it has been told.</summary>
    public double Reached { get; internal set; } = double.NaN;

    internal void Pass(in Stretch stretch) => passes(stretch);
}

/// <summary>
/// Something that can't name a moment, because it waits for more than time: a quest's tasks, an invitation that comes once you
/// are outdoors. It is asked whenever something has happened or changed, at the end of a passage, and when the game says so
/// (<see cref="Clock.Look"/>). It isn't asked where time was only cut into pieces.
/// </summary>
/// <param name="name">The game's word for it.</param>
/// <param name="looks">Looks, at this moment, and says whether it did anything. If so, everyone who looks is asked again.</param>
public sealed class LooksAgain(string name, Func<double, bool> looks) : Timed(name)
{
    internal bool Look(double at) => looks(at);
}

/// <summary>
/// Something to be done whenever the player is about to see the world again: when a passage has stopped partway or play goes on
/// between two pieces of it, and when the last of it is over. People are set where their day has taken them here.
/// </summary>
/// <param name="name">The game's word for it.</param>
/// <param name="stops">Is told, with the passage that stopped or is over.</param>
public sealed class AtAStop(string name, Action<Passage> stops) : Timed(name)
{
    internal void Stop(Passage passage) => stops(passage);
}

/// <summary>
/// Something that happens once when the hours are up, however they were cut or broken: skills rise, today's holiday is
/// announced. It is told of every passage that ends, also one inside another (<see cref="Passage.Within"/>) and one that was
/// given up.
/// </summary>
/// <param name="name">The game's word for it.</param>
/// <param name="ends">Is told, with the passage that is over.</param>
public sealed class AtTheEnd(string name, Action<Passage> ends) : Timed(name)
{
    internal void End(Passage passage) => ends(passage);
}

/// <summary>A stretch of time in which nothing changed but the time.</summary>
/// <param name="From">When it began, by the game's clock.</param>
/// <param name="To">When it ended.</param>
/// <param name="Doing">What the player was doing, by the game's word for it: sleeping, marching. Null in ordinary play.</param>
public readonly record struct Stretch(double From, double To, string? Doing)
{
    public double Length => To - From;
}
