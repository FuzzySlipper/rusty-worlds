namespace RustyWorlds.Time;

/// <summary>
/// The one place that says whether play time goes on. Each part of the game adds its own line once: what holds the world still,
/// what the player does that takes time, and what changes its speed. Nothing else asks whether a screen is open or the game is
/// paused: it is told of a step, or it isn't.
/// <para>The world runs by itself, or it waits (<see cref="Waits"/>): then it goes on only while the player does something that
/// takes time. Either way a little of it can be let pass by hand (<see cref="LetPass"/>).</para>
/// </summary>
/// <example><code>
/// play.Holds("the pack", () => pack.Open);
/// play.Takes("your swing", () => player.Swinging);
/// play.Takes("your arrow", () => player.Arrow is not null, canAct: true);
///
/// // Every update, for as many steps as there are to take:
/// for (uint i = 0; i &lt; steps &amp;&amp; play.Goes; i++)
/// {
///     world.Step(seconds);
///     play.Passed(seconds);
/// }
/// engine.GameplayTime.SetRate(play.Rate);
/// </code></example>
public sealed class PlayTime
{
    private readonly List<Hold> holds = [];
    private readonly List<Taking> takes = [];
    private readonly List<Change> changes = [];
    private Func<bool>? until;
    private double byHand;

    private readonly record struct Hold(string Name, Func<bool> IsSo, bool AlsoByHand);
    private readonly record struct Taking(string Name, Func<bool> IsSo, bool CanAct);
    private readonly record struct Change(string Name, Func<double> Speed);

    /// <summary>Whether the world waits for the player. A setting, which the player may choose and the game keeps.</summary>
    public bool Waits { get; set; }

    /// <summary>Whether the world goes on now. Asked before every step.</summary>
    public bool Goes => HeldBy is null && (!Waits || ByHand || TakenBy is not null);

    /// <summary>What holds the world still, whatever else is going on, or null. A world that only waits isn't held.</summary>
    public string? HeldBy
    {
        get
        {
            foreach (Hold hold in holds) if ((hold.AlsoByHand || !ByHand) && hold.IsSo()) return hold.Name;
            return null;
        }
    }

    /// <summary>What holds the world so that not even time by hand passes, or null.</summary>
    public string? HeldFast
    {
        get
        {
            foreach (Hold hold in holds) if (hold.AlsoByHand && hold.IsSo()) return hold.Name;
            return null;
        }
    }

    /// <summary>What the player did that is still under way and takes time, or null when nothing is.</summary>
    public string? TakenBy
    {
        get
        {
            foreach (Taking taking in takes) if (taking.IsSo()) return taking.Name;
            return null;
        }
    }

    /// <summary>Everything the player did that is still under way, by name, in the order in which it was said to take time.</summary>
    public IEnumerable<string> UnderWay => takes.Where(taking => taking.IsSo()).Select(taking => taking.Name);

    /// <summary>What keeps the player from beginning anything else, or null when they can act. Their arrow may still be in the air then.</summary>
    public string? BusyWith
    {
        get
        {
            foreach (Taking taking in takes) if (!taking.CanAct && taking.IsSo()) return taking.Name;
            return null;
        }
    }

    /// <summary>Whether some of the time let pass by hand is left.</summary>
    public bool ByHand => byHand > 0;

    /// <summary>How fast play time goes when it does: 1 is as fast as the clock on the wall.</summary>
    public double Speed
    {
        get
        {
            double speed = 1;
            foreach (Change change in changes)
            {
                double by = change.Speed();
                if (!(by > 0) || double.IsInfinity(by)) throw new InvalidOperationException($"'{change.Name}' makes the world go {by} times as fast. To stop it, add a line that holds it.");
                speed *= by;
            }
            return speed;
        }
    }

    /// <summary>
    /// What to set the Engine's gameplay rate to: 0 while the world stands still, and else its speed. The Engine goes no faster
    /// than 1. It changes how soon the next step comes and never how long a step is.
    /// </summary>
    public double Rate => Goes ? Math.Min(Speed, 1) : 0;

    /// <summary>Something that holds the world still while it is so: a menu, a conversation, ground that is still loading, the pause key.</summary>
    /// <param name="name">What it is, for whoever asks why the world stands still.</param>
    /// <param name="isSo">Whether it holds the world now.</param>
    /// <param name="alsoByHand">Whether time can't even be let pass by hand. Only a pause key lets it.</param>
    public void Holds(string name, Func<bool> isSo, bool alsoByHand = true)
    {
        RefuseTwice(name);
        ArgumentNullException.ThrowIfNull(isSo);
        holds.Add(new(name, isSo, alsoByHand));
    }

    /// <summary>
    /// Something the player does that takes time, until it says that it is done: walking, a swing until they can act again,
    /// their arrow until it lands, a door they open. What others do doesn't belong here, or a fight would never wait.
    /// <para>It has to be so from the moment it is asked for, or in a world that waits it would never begin.</para>
    /// </summary>
    /// <param name="name">What it is, for whoever asks why a waiting world goes on.</param>
    /// <param name="isSo">Whether it is under way now.</param>
    /// <param name="canAct">Whether the player can begin something else meanwhile, as they can while they walk or their arrow flies, and can't during a swing.</param>
    public void Takes(string name, Func<bool> isSo, bool canAct = false)
    {
        RefuseTwice(name);
        ArgumentNullException.ThrowIfNull(isSo);
        takes.Add(new(name, isSo, canAct));
    }

    /// <summary>Something that changes how fast play time goes, such as the slowed instant of a heavy blow. 1 changes nothing.</summary>
    public void Changes(string name, Func<double> speed)
    {
        RefuseTwice(name);
        ArgumentNullException.ThrowIfNull(speed);
        changes.Add(new(name, speed));
    }

    /// <summary>
    /// Lets time pass by hand, in whole steps, although the world waits or the player has paused it. It takes the place of any
    /// that was left. False, and none passes, while something holds the world that time by hand doesn't get past. If something
    /// does so on the way, the rest passes afterwards.
    /// </summary>
    /// <param name="seconds">How much, at most. The least is one step, so 0 is one.</param>
    /// <param name="until">Ends it sooner, after the step in which this comes about, such as that the player can act again. If it is so already, none passes.</param>
    public bool LetPass(double seconds, Func<bool>? until = null)
    {
        if (!(seconds >= 0) || double.IsInfinity(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        Stop();
        if (HeldFast is not null) return false;
        if (until is not null && until()) return true;
        (byHand, this.until) = (Math.Max(seconds, double.Epsilon), until);
        return true;
    }

    /// <summary>Lets no more pass by hand.</summary>
    public void Stop() => (byHand, until) = (0, null);

    /// <summary>The world has gone on by a step. Said once everything in that step has happened.</summary>
    public void Passed(double seconds)
    {
        if (!ByHand) return;
        // A second is sixty steps of a sixtieth, whatever the last digit says.
        byHand -= seconds;
        if (byHand < seconds * .001 || until is not null && until()) Stop();
    }

    private void RefuseTwice(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (holds.Exists(line => line.Name == name) || takes.Exists(line => line.Name == name) || changes.Exists(line => line.Name == name))
            throw new ArgumentException($"There is a line '{name}' already. Each part of the game adds its own once.", nameof(name));
    }
}
