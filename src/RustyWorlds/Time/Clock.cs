using RustyWorlds.Developing;

namespace RustyWorlds.Time;

/// <summary>What the clock asks the game.</summary>
public interface ITimeRules
{
    /// <summary>
    /// What holds the world still just now, such as a menu, a conversation or ground that is still loading, or null when it
    /// goes on. Meanwhile neither world time nor play time passes. Usually it is <see cref="PlayTime.HeldBy"/>.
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
    private static readonly Part timedAs = new("the clock"), atOnce = new("time passing at once");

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

    // When the clock itself was saved, and the furthest that anything following it had got by then.
    private readonly double saved, latest;

    // Everything has happened up to here. After loading that is where whoever is furthest behind had got to.
    private double reached;
    private bool moving;

    // The step of play that is passing, so that the seconds played keep up with the time.
    private Stride? stride;

    // What the time that passes at this moment belongs to. One begun at this moment comes after it.
    private Passage? going;

    // How many passages wait below the one that was taken up, and go on only when they are taken up themselves.
    private int below;

    // Whether someone has said that whatever looks again should.
    private bool asked;

    // Whoever is being told of a stretch.
    private Steady? told;

    /// <param name="rules">What the game decides about time.</param>
    /// <param name="list">Everything that follows the clock, in the order in which it happens at one moment.</param>
    /// <param name="now">The time to begin at.</param>
    public Clock(ITimeRules rules, IEnumerable<Timed> list, double now) : this(rules, list, new ClockState(now)) { }

    /// <summary>
    /// Goes on from a save. If what follows the clock was saved at other times than the clock itself, this starts at the latest
    /// of them, and the others are told of what they missed when time next passes. What happens in what they missed happens at
    /// its own moment, and the clock reads that moment for as long.
    /// </summary>
    public Clock(ITimeRules rules, IEnumerable<Timed> list, ClockState saved)
    {
        this.rules = rules;
        Timed[] all = [.. list];
        (dated, turns, steady) = ([.. all.OfType<Dated>()], [.. all.OfType<Turns>()], [.. all.OfType<Steady>()]);
        (looks, stops, ends) = ([.. all.OfType<LooksAgain>()], [.. all.OfType<AtAStop>()], [.. all.OfType<AtTheEnd>()]);
        (Played, StoppedBy) = (saved.Played, saved.StoppedBy);
        this.saved = reached = latest = saved.Now;
        // Whatever says nothing of its own was saved with the clock.
        foreach (Steady each in steady)
        {
            if (double.IsNaN(each.Reached)) each.Reached = saved.Now;
            (reached, latest) = (Math.Min(reached, each.Reached), Math.Max(latest, each.Reached));
        }
        foreach (Every each in dated.OfType<Every>())
        {
            if (double.IsNaN(each.Reached)) each.Reached = saved.Now;
            (reached, latest) = (Math.Min(reached, each.Reached), Math.Max(latest, each.Reached));
        }
        Now = latest;
        foreach (PassageState passage in saved.Passages) passages.Add(new Passage(this, passage.Inside ? Passage : null, passage));
    }

    /// <summary>World time, in the game's own unit. While something happens, it is the moment at which that happens.</summary>
    public double Now { get; private set; }

    /// <summary>
    /// Play time: how many seconds have been played. A night's sleep doesn't touch it. While something happens in the middle of
    /// a step, it is as much as had been played by that moment.
    /// </summary>
    public double Played { get; private set; }

    /// <summary>How much world time goes by in a second of play.</summary>
    public double Pace { get; set; } = 1;

    /// <summary>
    /// What <see cref="Pass"/> would take up: what is passing, or was stopped, or was begun last. Null when there is nothing.
    /// </summary>
    public Passage? Passage => passages.Count > 0 ? passages[^1] : null;

    /// <summary>What the player is doing in the time that passes at this moment. Null in ordinary play, and when no time passes.</summary>
    public string? Doing => going?.Doing;

    /// <summary>Who asked for the player when time last passed at once, if anyone who may.</summary>
    public Interruption? StoppedBy { get; private set; }

    /// <summary>
    /// One step of play. Returns whether the world went on: if it is held, nothing else of the step should happen either. A
    /// step ends early at a moment that holds the world or begins something that takes time at once.
    /// </summary>
    public bool Step(double seconds)
    {
        using Timing timing = timedAs.Time();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        RefuseInside();
        if (rules.HeldBy is not null) return false;
        moving = true;
        try
        {
            // Whoever plays on between two pieces sees the world again.
            if (Passage is { Waits: false } halfway)
            {
                halfway.Wait();
                foreach (AtAStop each in stops) each.Stop(halfway);
            }
            double until = Now + seconds * Pace;
            stride = new Stride(Now, until, Pace, Played, seconds);
            int waiting = passages.Count;
            while (Reach(until, matters: false))
            {
                while (Tidy()) { }
                if (rules.HeldBy is not null || passages.Count > waiting) break;
            }
        }
        finally
        {
            Leave();
        }
        return true;
    }

    /// <summary>
    /// Something begins that takes time at once. It passes when <see cref="Pass"/> is said, and what was stopped or not yet
    /// over before it goes on waiting until it is taken up itself.
    /// <para>What happens at a moment while time passes at once may begin one too, and that is inside the one that is passing.
    /// It passes by itself once everything at that moment has happened, and then the other goes on with all that it had left.
    /// So whatever is to follow it belongs in <see cref="AtTheEnd"/>.</para>
    /// </summary>
    /// <param name="doing">What the player does in it, by the game's word for it.</param>
    /// <param name="length">
    /// How long it takes, or null when it ends only by <see cref="Time.Passage.Finish"/>. Then something has to be sure to end
    /// it or to ask for the player, because all of it passes in one call.
    /// </param>
    public Passage Begin(string doing, double? length = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(doing);
        if (length is double.NaN or double.PositiveInfinity or < 0) throw new ArgumentOutOfRangeException(nameof(length));
        RefuseSteady();
        Passage?.Wait();
        Passage passage = new(this, going is null ? null : Passage, new PassageState(doing, Now, length));
        passages.Add(passage);
        return passage;
    }

    /// <summary>
    /// Has a piece of what was begun last pass, or all of it. It stops earlier when something wants the player or holds the
    /// world. Said again, it goes on from there, and once it is over, with what was stopped before it.
    /// </summary>
    /// <param name="piece">How much is to pass, whatever it is divided among. Left out, all of it.</param>
    public Passing Pass(double piece = double.PositiveInfinity)
    {
        using Timing timing = atOnce.Time();
        if (!(piece >= 0)) throw new ArgumentOutOfRangeException(nameof(piece));
        RefuseInside();
        if (passages.Count == 0) return Passing.Over;
        if (rules.HeldBy is not null) return Passing.Held;
        moving = true;
        StoppedBy = null;
        below = passages.FindLastIndex(static passage => passage.Within is null);
        try
        {
            double until = Now + piece;
            Now = Own;
            while (true)
            {
                bool over = passages.Count <= below;
                going = over ? null : passages[^1];
                if (over || Settled)
                {
                    if (Tidy()) continue;
                    if (going is null) return Passing.Over;
                    if (going.Ends <= reached)
                    {
                        End(going);
                        continue;
                    }
                    if (StoppedBy is not null || rules.HeldBy is not null)
                    {
                        going.Wait();
                        foreach (AtAStop each in stops) each.Stop(going);
                        return StoppedBy is null ? Passing.Held : Passing.Stopped;
                    }
                    if (reached >= until) return Passing.GoesOn;
                }
                going!.GoOn();
                double end = going.Ends ?? double.PositiveInfinity;
                bool reachesEnd = until >= end - piece * Nearly || double.IsInfinity(piece);
                Reach(reachesEnd ? end : until, reachesEnd);
            }
        }
        finally
        {
            Leave();
        }
    }

    /// <summary>
    /// Asks for the player. If the game lets it, what is passing stops once everything at this moment has happened. In ordinary
    /// play there is nothing to stop. Returns whether it stops something.
    /// <para>Something steady can't ask, because it is told of a stretch wherever that was cut and doesn't know the moment. It
    /// names that as <see cref="Due"/>.</para>
    /// </summary>
    public bool Interrupt(string by, string why)
    {
        RefuseSteady();
        Interruption asks = new(by, why);
        if (going is null || !rules.MayStop(asks, going)) return false;
        StoppedBy ??= asks;
        return true;
    }

    /// <summary>
    /// Say so when something other than time has changed what is waited for, such as that you have arrived somewhere. Whatever
    /// looks again is asked: at once, or while time passes as soon as everything at this moment has happened.
    /// </summary>
    public void Look()
    {
        RefuseSteady();
        if (moving)
        {
            asked = true;
            return;
        }
        moving = true;
        try
        {
            double now = Now;
            while (Reach(now, matters: true)) { }
        }
        finally
        {
            Leave();
        }
    }

    /// <summary>
    /// What is worth saving of the clock itself. Whoever saves something else at another time notes beside it how far that had
    /// got: <see cref="Now"/>, or what it was loaded with as long as no time has passed since.
    /// </summary>
    public ClockState Read()
    {
        if (moving) throw new InvalidOperationException("Not everything at this moment has happened yet. Save when it has.");
        return new ClockState(Own, Played) { Passages = [.. passages.Select(passage => passage.Read())], StoppedBy = StoppedBy };
    }

    internal void Close(Passage passage, bool givenUp)
    {
        int first = passages.IndexOf(passage);
        if (first < 0) return;
        RefuseSteady();
        for (int i = first; i < passages.Count && (i == first || passages[i].Within is not null); i++) passages[i].Close(givenUp || i > first);
        if (moving) return;
        moving = true;
        Leave();
    }

    /// <summary>
    /// How far the clock itself has got, and with it all that was saved with it. While somebody who was saved earlier catches
    /// up, that is further than everybody is.
    /// </summary>
    private double Own => Math.Max(reached, saved);

    /// <summary>Whether nobody has anything left to be told of or to do up to here.</summary>
    private bool Settled
    {
        get
        {
            foreach (Steady each in steady) if (each.Reached < reached) return false;
            foreach (Dated each in dated) if (each.Next <= reached) return false;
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
        limit = Math.Max(limit, reached);
        Now = Own;
        double next = double.PositiveInfinity;
        foreach (Dated each in dated) if (each.Next is double at) next = Math.Min(next, at);
        foreach (Turns each in turns)
        {
            if (each.After(reached) is not double at) continue;
            if (!(at > reached)) throw new InvalidOperationException($"'{each.Name}' was asked for its next change after {reached}, and said {at}.");
            next = Math.Min(next, at);
        }
        if (next <= limit) matters = true;
        double moment = Math.Min(next, limit);
        if (double.IsInfinity(moment)) throw new InvalidOperationException($"'{Doing}' would never end: it has no length, and nothing is due that could end it.");
        // Whatever names a moment that has gone by happens now.
        double to = Math.Max(moment, reached);
        foreach (Steady each in steady)
        {
            if (each.Reached >= to) continue;
            told = each;
            each.Pass(new Stretch(each.Reached, to, Doing));
            told = null;
            each.Reached = to;
        }
        reached = Now = to;
        if (stride is Stride step) Played = step.PlayedBy(to);
        if (matters)
        {
            Happen(moment);
            AskAgain(moment);
        }
        Now = Own;
        return moment < limit;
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
            asked = false;
            LooksAgain? did = null;
            foreach (LooksAgain each in looks) if (each.Look(moment) || asked) (did, asked) = (each, false);
            if (did is null) return;
            if (many > MostAtOnce) throw new InvalidOperationException($"'{did.Name}' does something every time it looks, so {moment} never ends.");
            Happen(moment);
        }
    }

    /// <summary>
    /// Whatever the present moment has left behind: something was given up or finished, or whatever looks again is to be asked.
    /// Returns whether there was anything, since that may lead to more.
    /// </summary>
    private bool Tidy()
    {
        if (passages.FindLast(static passage => passage.Closed) is Passage closed)
        {
            End(closed);
            return true;
        }
        if (!asked) return false;
        Now = reached;
        Happen(reached);
        AskAgain(reached);
        Now = Own;
        return true;
    }

    private void End(Passage passage)
    {
        passage.Wait();
        int place = passages.IndexOf(passage);
        passages.RemoveAt(place);
        if (place < below) below--;
        if (going == passage) going = passage.Within;
        // Within another the time goes on at once, and nobody sees the world yet.
        if (passage.Within is null) foreach (AtAStop each in stops) each.Stop(passage);
        foreach (AtTheEnd each in ends) each.End(passage);
    }

    /// <summary>Time has come to rest.</summary>
    private void Leave()
    {
        (going, told, below) = (null, null, 0);
        try
        {
            while (Tidy()) { }
        }
        finally
        {
            // Whoever asks between two calls never sees the time go back, however far behind somebody still is.
            Now = Math.Max(reached, latest);
            (stride, moving) = (null, false);
        }
    }

    private void RefuseInside()
    {
        if (moving) throw new InvalidOperationException("Time is passing already. Begin what takes more of it: it passes once everything at this moment has happened.");
    }

    private void RefuseSteady()
    {
        if (told is not null) throw new InvalidOperationException($"'{told.Name}' is told of a stretch wherever time was cut, so it can't say that something happens now. Name the moment as something due, or go in steps.");
    }

    /// <summary>A step of play: from when until when, how much world time goes by in a second of it, and the seconds played before it and in it.</summary>
    private readonly record struct Stride(double From, double Until, double Pace, double Before, double Seconds)
    {
        /// <summary>The seconds played by this moment. All of the step is counted whole, so how time is cut leaves no crumbs.</summary>
        internal double PlayedBy(double moment) => Before + (moment >= Until ? Seconds : moment <= From ? 0 : (moment - From) / Pace);
    }
}
