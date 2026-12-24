namespace RustyWorlds.Time;

/// <summary>What the clock asks the game.</summary>
public interface ITimeRules
{
    /// <summary>
    /// What holds the world still just now, such as a menu, a conversation or ground that is still loading, or null when it
    /// goes on. Meanwhile neither world time nor play time passes.
    /// </summary>
    string? HeldBy => null;

    /// <summary>
    /// Whether this may stop what the player is doing. In a cell it may be nothing but death. Whatever may not is gone, unless
    /// the game keeps it for later.
    /// </summary>
    bool MayStop(in Interruption asks, Passage passage) => true;
}

/// <summary>
/// The one clock, and the only way to move it. A minute of play, a night's sleep, a journey and a prison sentence all go the
/// same way: to the next moment at which something is due or changes, let it happen with the clock reading that moment, and
/// on. So it doesn't matter into what pieces the time is cut.
/// <para>World time is in the game's own unit, and what a day or an hour is only the game knows. Play time is in seconds, and
/// only <see cref="Step"/> moves it.</para>
/// </summary>
public sealed class Clock
{
    /// <summary>More than this at one moment means that something is due again as soon as it has happened.</summary>
    private const int MostAtOnce = 100_000;

    /// <summary>A piece that comes this near to the end, as a share of itself, reaches it: a thousandth, a thousand times, is all of it.</summary>
    private const double Nearly = 1e-6;

    private readonly ITimeRules rules;
    private readonly Dated[] dated;
    private readonly Turns[] turns;
    private readonly Steady[] steady;
    private readonly LooksAgain[] looks;
    private readonly AtAStop[] stops;
    private readonly AtTheEnd[] ends;
    private readonly List<Passage> passages = [];
    private bool moving;

    // What the time that passes at this moment belongs to. One begun at this moment comes after it.
    private Passage? going;

    /// <param name="rules">What the game decides about time.</param>
    /// <param name="list">Everything that follows the clock, in the order in which it happens at one moment.</param>
    /// <param name="now">The time to begin at.</param>
    public Clock(ITimeRules rules, IEnumerable<Follower> list, double now) : this(rules, list, new ClockState(now)) { }

    /// <summary>
    /// Goes on from a save. If what follows the clock was saved at other times than the clock itself, this starts at the latest
    /// of them, and the others are told of what they missed when time next passes.
    /// </summary>
    public Clock(ITimeRules rules, IEnumerable<Follower> list, ClockState saved)
    {
        this.rules = rules;
        Follower[] all = [.. list];
        (dated, turns, steady) = ([.. all.OfType<Dated>()], [.. all.OfType<Turns>()], [.. all.OfType<Steady>()]);
        (looks, stops, ends) = ([.. all.OfType<LooksAgain>()], [.. all.OfType<AtAStop>()], [.. all.OfType<AtTheEnd>()]);
        (Now, Played, StoppedBy) = (saved.Now, saved.Played, saved.StoppedBy);
        // Whatever says nothing of its own was saved with the clock.
        foreach (Steady each in steady) if (double.IsNaN(each.Reached)) each.Reached = saved.Now;
        foreach (Every each in dated.OfType<Every>()) if (double.IsNaN(each.Reached)) each.Reached = saved.Now;
        foreach (Steady each in steady) Now = Math.Max(Now, each.Reached);
        foreach (Every each in dated.OfType<Every>()) Now = Math.Max(Now, each.Reached);
        foreach (PassageState passage in saved.Passages) passages.Add(new Passage(this, Passage, passage));
        // Unless it had been stopped, what the clock has missed was time of what was passing.
        if (StoppedBy is null) Passage?.Missed();
    }

    /// <summary>World time, in the game's own unit.</summary>
    public double Now { get; private set; }

    /// <summary>Play time: how many seconds have been played. A night's sleep doesn't touch it.</summary>
    public double Played { get; private set; }

    /// <summary>How much world time goes by in a second of play.</summary>
    public double Pace { get; set; } = 1;

    /// <summary>What is passing or was stopped, the innermost first to go on, or null in ordinary play.</summary>
    public Passage? Passage => passages.Count > 0 ? passages[^1] : null;

    /// <summary>What the player is doing in the time that passes at this moment. Null in ordinary play, and when no time passes.</summary>
    public string? Doing => going?.Doing;

    /// <summary>Who asked for the player when time last passed at once, if anyone who may.</summary>
    public Interruption? StoppedBy { get; private set; }

    /// <summary>
    /// One step of play. Returns whether the world went on: if it is held, nothing else of the step should happen either.
    /// </summary>
    public bool Step(double seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        RefuseInside();
        if (rules.HeldBy is not null) return false;
        moving = true;
        try
        {
            Played += seconds;
            double until = Now + seconds * Pace;
            while (Reach(until, matters: false)) { }
        }
        finally
        {
            Leave();
        }
        return true;
    }

    /// <summary>
    /// Something begins that takes time at once. It passes when <see cref="Pass"/> is said. Begun while another passes or is
    /// stopped, it is inside that one: it comes first, and then the other goes on with all that it had left.
    /// <para>What happens at a moment may begin one too. It passes once everything at that moment has happened, so whatever
    /// is to follow it belongs in <see cref="AtTheEnd"/>.</para>
    /// </summary>
    /// <param name="doing">What the player does in it, by the game's word for it.</param>
    /// <param name="length">How long it takes, or null when it ends only by <see cref="Time.Passage.Finish"/>.</param>
    public Passage Begin(string doing, double? length = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(doing);
        if (length is double.NaN or double.PositiveInfinity or < 0) throw new ArgumentOutOfRangeException(nameof(length));
        Passage passage = new(this, Passage, new PassageState(doing, Now, length, 0, Now));
        passages.Add(passage);
        return passage;
    }

    /// <summary>
    /// Has a piece of what was begun pass, or all of it. It stops earlier when something wants the player. Said again, it goes
    /// on from there.
    /// </summary>
    /// <param name="piece">How much is to pass, whatever it is divided among. Left out, all of it.</param>
    public Passing Pass(double piece = double.PositiveInfinity)
    {
        if (!(piece >= 0)) throw new ArgumentOutOfRangeException(nameof(piece));
        RefuseInside();
        if (passages.Count == 0) return Passing.Over;
        if (rules.HeldBy is not null) return Passing.Held;
        moving = true;
        StoppedBy = null;
        try
        {
            double until = Now + piece;
            while (passages.Count > 0)
            {
                Passage top = passages[^1];
                double end = top.Ends ?? double.PositiveInfinity;
                if (top.Closed || end <= Now && Settled)
                {
                    End(top);
                    continue;
                }
                if (StoppedBy is not null)
                {
                    foreach (AtAStop each in stops) each.Stop(top);
                    return Passing.Stopped;
                }
                if (Now >= until && Settled) return Passing.GoesOn;
                top.GoOn();
                going = top;
                bool reachesEnd = until >= top.Ends - piece * Nearly || double.IsInfinity(piece);
                Reach(reachesEnd ? top.Ends ?? double.PositiveInfinity : until, reachesEnd);
                top.Wait();
            }
            return Passing.Over;
        }
        finally
        {
            Leave();
        }
    }

    /// <summary>
    /// Asks for the player. If the game lets it, what is passing stops once everything at this moment has happened. In ordinary
    /// play there is nothing to stop. Returns whether it stops something.
    /// <para>Ask from what is due or looks again. Something steady is told of a stretch wherever it was cut, and doesn't know the
    /// moment, so it should name that as <see cref="Due"/>.</para>
    /// </summary>
    public bool Interrupt(string by, string why)
    {
        Interruption asks = new(by, why);
        if (going is null || !rules.MayStop(asks, going)) return false;
        StoppedBy ??= asks;
        return true;
    }

    /// <summary>
    /// Say so when something other than time has changed what is waited for, such as that you have arrived somewhere. Whatever
    /// looks again is asked.
    /// </summary>
    public void Look()
    {
        // While time passes they are asked in any case, once everything has happened.
        if (moving) return;
        moving = true;
        try
        {
            while (Reach(Now, matters: true)) { }
        }
        finally
        {
            Leave();
        }
    }

    /// <summary>What is worth saving of the clock itself. Whoever saves something else at another time notes <see cref="Now"/> beside it.</summary>
    public ClockState Read()
    {
        if (moving) throw new InvalidOperationException("Not everything at this moment has happened yet. Save when it has.");
        return new ClockState(Now, Played) { Passages = [.. passages.Select(passage => passage.Read())], StoppedBy = StoppedBy };
    }

    internal void Close(Passage passage, bool givenUp)
    {
        int first = passages.IndexOf(passage);
        if (first < 0) return;
        for (int i = first; i < passages.Count; i++) passages[i].Close(givenUp || i > first);
        if (moving) return;
        moving = true;
        Leave();
    }

    /// <summary>Whether nobody has anything left to be told of or to do up to now.</summary>
    private bool Settled
    {
        get
        {
            foreach (Steady each in steady) if (each.Reached < Now) return false;
            foreach (Dated each in dated) if (each.Next <= Now) return false;
            return true;
        }
    }

    /// <summary>
    /// Goes to the next moment that matters, but no further than the limit, and lets everything happen there. After loading it
    /// begins where whoever is furthest behind had got to. Returns whether there is more to do before the limit.
    /// </summary>
    /// <param name="limit">Where to stop in any case.</param>
    /// <param name="matters">Whether the limit is a moment that matters itself, and not only where time was cut.</param>
    private bool Reach(double limit, bool matters)
    {
        // A passage may have ended before the time that something else had reached when it was saved.
        limit = Math.Max(limit, Now);
        double from = Now, next = double.PositiveInfinity;
        foreach (Steady each in steady) from = Math.Min(from, each.Reached);
        foreach (Dated each in dated) if (each.Next is double at) next = Math.Min(next, at);
        from = Math.Min(from, next);
        foreach (Turns each in turns)
        {
            if (each.After(from) is not double at) continue;
            if (!(at > from)) throw new InvalidOperationException($"'{each.Name}' was asked for its next change after {from}, and said {at}.");
            next = Math.Min(next, at);
        }
        if (next <= limit) matters = true;
        double to = Math.Min(next, limit);
        if (double.IsInfinity(to)) throw new InvalidOperationException($"'{Doing}' would never end: it has no length, and nothing is due that could end it.");
        foreach (Steady each in steady)
        {
            if (each.Reached >= to) continue;
            each.Pass(new Stretch(each.Reached, to, Doing));
            each.Reached = to;
        }
        Now = Math.Max(Now, to);
        if (matters)
        {
            Happen(to);
            AskAgain(to);
        }
        return to < limit;
    }

    /// <summary>Lets everything due by this moment happen, in the order of the list. Whatever becomes due through it takes its place in that order.</summary>
    private void Happen(double moment)
    {
        for (int i = 0, many = 0; i < dated.Length; i++)
        {
            if (dated[i].Next is not double at || at > moment) continue;
            if (++many > MostAtOnce) throw new InvalidOperationException($"'{dated[i].Name}' is due at {at} again and again. Once it has happened it has to name a later moment, or none.");
            dated[i].Happen(at);
            i = -1;
        }
    }

    private void AskAgain(double moment)
    {
        for (int many = 0; ; many++)
        {
            LooksAgain? did = null;
            foreach (LooksAgain each in looks) if (each.Look(moment)) did = each;
            if (did is null) return;
            if (many > MostAtOnce) throw new InvalidOperationException($"'{did.Name}' does something every time it looks, so {moment} never ends.");
            Happen(moment);
        }
    }

    private void End(Passage passage)
    {
        passage.Wait();
        passages.RemoveAt(passages.Count - 1);
        going = Passage;
        // Within another the time goes on at once, and nobody sees the world yet.
        if (passages.Count == 0) foreach (AtAStop each in stops) each.Stop(passage);
        foreach (AtTheEnd each in ends) each.End(passage);
    }

    /// <summary>Time has come to rest. Whatever was given up or finished outside <see cref="Pass"/> ends here.</summary>
    private void Leave()
    {
        going = null;
        Passage?.Wait();
        try
        {
            while (Passage is { Closed: true } over) End(over);
        }
        finally
        {
            moving = false;
        }
    }

    private void RefuseInside()
    {
        if (moving) throw new InvalidOperationException("Time is passing already. Begin what takes more of it: it passes once everything at this moment has happened.");
    }
}
