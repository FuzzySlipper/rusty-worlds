namespace RustyWorlds.Time;

/// <summary>What the world does while a screen is open (<see cref="PlayTime.Screen(string, Func{bool}, Behind)"/>). It is the game's choice, and nothing else changes with it.</summary>
public enum Behind
{
    /// <summary>It goes on as it would without the screen.</summary>
    GoesOn,

    /// <summary>
    /// It waits for the player, as with <see cref="PlayTime.Waits"/>: it stands still while they look, sort and read, and what they do
    /// that takes time lets that time pass, behind the open screen.
    /// </summary>
    Waits,

    /// <summary>It is held. No time passes at all, and what takes time is refused, as behind a menu.</summary>
    Held,
}

/// <summary>
/// The one place that says whether play time goes on. Each part of the game adds its own line once: what holds the world still,
/// what the player does that takes time, and what changes its speed. Nothing else asks whether a screen is open or the game is
/// paused: it is told of a step, or it isn't. It may ask to refuse something or to say why, but never to do it in another way, so
/// that a deed is the same wherever it is asked for.
/// <para>The world runs by itself, or it waits (<see cref="Waits"/>): then it goes on only while the player does something that
/// takes time. Either way a little of it can be let pass by hand (<see cref="LetPass"/>).</para>
/// </summary>
/// <example><code>
/// play.Holds("a question", () => question.Waits);
/// play.Screen("your pack", () => pack.IsOpen, Behind.Waits);
/// play.Takes("your swing", () => player.Swinging);
/// play.Takes("your arrow", () => player.Arrow is not null, canAct: true);
///
/// // Every update, for as many steps as there are to take:
/// uint steps = play.Steps(facts.AdmittedStepCount);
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
    private readonly List<Shown> screens = [];
    private readonly List<Taking> takes = [];
    private readonly List<Change> changes = [];
    private Func<bool>? until;
    private double byHand;
    // What is left of a step that a faster world would have taken.
    private double over;
    // The screen that is left out while something is asked.
    private string? left;
    // Whether a developer's word is being carried out, whatever holds the world.
    private bool unheld;
    // What they began in a pause, which lets its time pass.
    private Taking? began;

    private readonly record struct Hold(string Name, Func<bool> IsSo, bool AlsoByHand);
    private readonly record struct Shown(string Name, Func<bool> IsOpen, Func<Behind> Does);
    private readonly record struct Taking(string Name, Func<bool> IsSo, bool CanAct);
    private readonly record struct Change(string Name, Func<double> Speed);

    /// <summary>Whether the world waits for the player. A setting, which the player may choose and the game keeps. What is open may have it wait as well (<see cref="WaitsBehind"/>).</summary>
    public bool Waits { get; set; }

    /// <summary>Whether the world goes on now. Asked before every step.</summary>
    public bool Goes => HeldBy is null && (!Waits && WaitsBehind is null || ByHand || TakenBy is not null);

    /// <summary>What is open that has the world wait for the player, or null.</summary>
    public string? WaitsBehind => Open(Behind.Waits);

    /// <summary>What holds the world still, whatever else is going on, or null. A world that only waits isn't held.</summary>
    public string? HeldBy
    {
        get
        {
            if (unheld) return null;
            bool passes = ByHand || PassesFor is not null;
            foreach (Hold hold in holds) if ((hold.AlsoByHand || !passes) && hold.IsSo()) return hold.Name;
            return Open(Behind.Held);
        }
    }

    /// <summary>What holds the world so that not even time by hand passes, or null.</summary>
    public string? HeldFast
    {
        get
        {
            if (unheld) return null;
            foreach (Hold hold in holds) if (hold.AlsoByHand && hold.IsSo()) return hold.Name;
            return Open(Behind.Held);
        }
    }

    /// <summary>What the player began in a pause and is still at, so that the world goes on for it until it is done, or null.</summary>
    public string? PassesFor => began is { } deed && Paused && deed.IsSo() ? deed.Name : null;

    private string? Open(Behind does)
    {
        foreach (Shown screen in screens) if (screen.Name != left && screen.IsOpen() && screen.Does() == does) return screen.Name;
        return null;
    }

    /// <summary>
    /// Asks something as it will be once a screen has closed. A ring of commands closes before it asks for what was chosen on it, so
    /// what it says of each line beforehand has to leave itself out. Nothing passes meanwhile.
    /// </summary>
    /// <param name="screen">The screen, by its line.</param>
    /// <param name="ask">What is asked. It may change nothing.</param>
    public T Without<T>(string screen, Func<T> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        string? before = left;
        left = screen;
        try { return ask(); }
        finally { left = before; }
    }

    /// <summary>
    /// Has a developer's command carried out although something holds the world, such as the console it was typed in or a menu: whatever
    /// asks meanwhile finds it free. No step is taken for it, so it is for what passes in one call, such as hours of a <see cref="Clock"/>.
    /// </summary>
    public T Unheld<T>(Func<T> does)
    {
        ArgumentNullException.ThrowIfNull(does);
        bool before = unheld;
        unheld = true;
        try { return does(); }
        finally { unheld = before; }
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
    /// than 1, and what is above that comes by more steps in one update (<see cref="Steps"/>). It changes how soon the next step comes and never how long a step is.
    /// </summary>
    public double Rate => Goes ? Math.Min(Speed, 1) : 0;

    /// <summary>
    /// How many steps to take in this update. In a world that goes faster than 1 it is more than there was time for, and each is as long
    /// as ever, so that the same things happen as at its own pace. Said once in each update.
    /// </summary>
    /// <param name="admitted">For how many there was time.</param>
    /// <param name="most">The most in one update, or a world that can't keep up would have less and less time for the picture. It is never fewer than there was time for.</param>
    public uint Steps(uint admitted, uint most = 60)
    {
        double wanted = admitted * Math.Max(Speed, 1) + (Speed > 1 ? over : 0);
        // Eight times an eighth of a step is one, whatever the last digit says.
        uint steps = (uint)Math.Min(Math.Floor(wanted + 1e-9), Math.Max(most, admitted));
        over = wanted - steps is var left and > 0 and < 1 ? left : 0;
        return steps;
    }

    /// <summary>Something that holds the world still while it is so: a menu, a conversation, ground that is still loading, the pause key.</summary>
    /// <param name="name">What it is, for whoever asks why the world stands still.</param>
    /// <param name="isSo">Whether it holds the world now.</param>
    /// <param name="alsoByHand">
    /// Whether no time passes at all, neither by hand nor for what the player does then. Only a pause key lets it. What it doesn't
    /// refuse there takes its time as ever (<see cref="Begins"/>).
    /// </param>
    public void Holds(string name, Func<bool> isSo, bool alsoByHand = true)
    {
        RefuseTwice(name);
        ArgumentNullException.ThrowIfNull(isSo);
        holds.Add(new(name, isSo, alsoByHand));
    }

    /// <summary>
    /// A screen, and what the world does while it is open. That is all there is to say about it, and the screen itself knows nothing
    /// of it. With two open, being held counts before waiting, and waiting before going on.
    /// </summary>
    /// <param name="name">What it is, for whoever asks why the world stands still: "your pack".</param>
    /// <param name="isOpen">Whether it is open now.</param>
    /// <param name="behind">What the world does meanwhile.</param>
    public void Screen(string name, Func<bool> isOpen, Behind behind)
    {
        if (!Enum.IsDefined(behind)) throw new ArgumentOutOfRangeException(nameof(behind));
        Screen(name, isOpen, () => behind);
    }

    /// <summary>The same for a game that lets the player choose, asked for as long as the screen is open.</summary>
    /// <inheritdoc cref="Screen(string, Func{bool}, Behind)"/>
    public void Screen(string name, Func<bool> isOpen, Func<Behind> behind)
    {
        RefuseTwice(name);
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(behind);
        screens.Add(new(name, isOpen, behind));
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
    /// The player has just begun something that takes time. In a pause the world goes on for it until it is done, and is paused again
    /// then. Anywhere else it changes nothing, and what they were at before the pause stays as it is. <see cref="Playing.Actions"/>
    /// says it for whatever goes through it (<see cref="Playing.Actions.Time"/>).
    /// </summary>
    /// <param name="takes">Its line, as it was given to <see cref="Takes"/>. One that isn't there takes no time.</param>
    public void Begins(string takes)
    {
        if (HeldFast is not null || !Paused) return;
        foreach (Taking taking in this.takes) if (taking.Name == takes && taking.IsSo()) began = taking;
    }

    /// <summary>Whether something holds the world that time by hand gets past.</summary>
    private bool Paused
    {
        get
        {
            foreach (Hold hold in holds) if (!hold.AlsoByHand && hold.IsSo()) return true;
            return false;
        }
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
        (byHand, this.until) = (0, null);
        if (HeldFast is not null) return false;
        if (until is not null && until()) return true;
        (byHand, this.until) = (Math.Max(seconds, double.Epsilon), until);
        return true;
    }

    /// <summary>Lets no more pass by hand, nor in a pause for what the player began there. Returns whether any did.</summary>
    public bool Stop()
    {
        bool passed = ByHand || PassesFor is not null;
        (byHand, until, began) = (0, null, null);
        return passed;
    }

    /// <summary>The world has gone on by a step. Said once everything in that step has happened.</summary>
    public void Passed(double seconds)
    {
        if (began is not null && PassesFor is null) began = null;
        if (!ByHand) return;
        // A second is sixty steps of a sixtieth, whatever the last digit says.
        byHand -= seconds;
        if (byHand < seconds * .001 || until is not null && until()) (byHand, until) = (0, null);
    }

    private void RefuseTwice(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (holds.Exists(line => line.Name == name) || screens.Exists(line => line.Name == name) || takes.Exists(line => line.Name == name) || changes.Exists(line => line.Name == name))
            throw new ArgumentException($"There is a line '{name}' already. Each part of the game adds its own once.", nameof(name));
    }
}
