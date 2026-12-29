using System.Diagnostics.CodeAnalysis;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Time;

namespace RustyWorlds.Roads;

/// <summary>What the player's road trip is doing right now.</summary>
public enum TravelPhase
{
    /// <summary>Moving along the road in <see cref="RoadCourse.Direction"/> while bounded advances run.</summary>
    Moving,

    /// <summary>Halted on the road. Browsing or pausing here consumes no world time.</summary>
    Paused,

    /// <summary>Waiting in place on the road: world time advances, while the traveller stays at the same metres.</summary>
    Waiting,

    /// <summary>Stopped at a gate awaiting a choice (wait, reverse, resume once open, or step down).</summary>
    Blocked,

    /// <summary>At the destination end of the road, still on the trip record until stepping down or reversing.</summary>
    Arrived,
}

/// <summary>Why a player's road trip stopped awaiting a choice.</summary>
/// <param name="By">What stopped it: a gate name, an interruption source, "halt", or "arrived".</param>
/// <param name="Why">In words, why it stopped.</param>
/// <param name="At">The world clock moment when it stopped.</param>
public sealed record TravelStop(string By, string Why, double At);

/// <summary>A requested step-down landing that has not yet placed the player.</summary>
/// <param name="Why">The <see cref="Places.Trip.Why"/> given to <see cref="Crossings"/>.</param>
/// <param name="To">The spot being stepped down to.</param>
public sealed record TravelLanding(string Why, Spot To);

/// <summary>What came of one bounded advance on a player's road trip.</summary>
/// <param name="Outcome">How the clock pass ended.</param>
/// <param name="Elapsed">World time that passed in this call (0 while browsing, paused, blocked, arrived, or held).</param>
/// <param name="Phase">The trip phase after this call.</param>
/// <param name="Stop">The pending stop awaiting a choice, if any.</param>
public readonly record struct TravelStep(Passing Outcome, double Elapsed, TravelPhase Phase, TravelStop? Stop = null);

/// <summary>
/// Everything a save holds of an active player road trip, as plain values. Save it in one part with
/// <see cref="ClockState"/>, the ledger and containers. Null when the player is on foot.
/// </summary>
/// <param name="Road">The name of the road.</param>
/// <param name="Metres">How far along the road the traveller was at <paramref name="Since"/>.</param>
/// <param name="Since">The world time of reference for <paramref name="Metres"/>.</param>
/// <param name="Speed">Travel speed in metres per unit of world time.</param>
/// <param name="Passed">How many of the road's gates lie on the 0-side of the traveller.</param>
/// <param name="Direction">Which way along the road the traveller faces and heads.</param>
/// <param name="Phase">Whether moving, paused, waiting, blocked, or arrived.</param>
public sealed record TravelState(
    string Road,
    double Metres,
    double Since,
    double Speed,
    int Passed,
    RoadDirection Direction,
    TravelPhase Phase)
{
    /// <summary>What holds the traveller at a stop (such as a shut gate), or null.</summary>
    public Held? Held { get; init; }

    /// <summary>The pending choice or stop awaiting the player, or null.</summary>
    public TravelStop? Pending { get; init; }

    /// <summary>When a bounded wait ends by the world clock, or null when not on a bounded wait.</summary>
    public double? WaitUntil { get; init; }

    /// <summary>Playback speed multiplier used by <see cref="RoadTravel.Step"/>.</summary>
    public double Playback { get; init; } = 1;

    /// <summary>Non-null while a step-down landing was requested and not yet completed (including across a save/load).</summary>
    public TravelLanding? Landing { get; init; }

    /// <summary>The last failed landing outcome, preserved so the player sees why and can retry.</summary>
    public TripEnd? LastLanding { get; init; }

    /// <summary>Whether the traveller has already reached the current destination end (preserved across waiting or reload until reversing or stepping down).</summary>
    public bool Arrived { get; init; }
}

/// <summary>
/// The player's own road trip alongside the clock. The player stays present in the <see cref="Roster"/> with the same identity
/// and belongings, never sent away as a wagon driver. While a trip record exists it alone answers where the player is; when on
/// foot the player's body in the roster answers.
/// <para>Time advances only through bounded <see cref="Clock.Pass"/> slices on a <see cref="Passage"/>, never via concurrent
/// ordinary <see cref="Clock.Step"/>. Stepping down uses a <see cref="Places.Trip"/> with <see cref="Places.Trip.HoldsWorld"/>
/// set, keeping the trip record authoritative until the player is actually placed.</para>
/// </summary>
/// <example><code>
/// // On the clock's list, after the gates:
/// new Due("travel", () => travel?.NextAt, at => travel!.SettleAt(at)),
///
/// // In PlayTime / ITimeRules:
/// play.Holds("the way there", () => travel.HoldsLoading);
/// play.Holds("travelling", () => travel.HoldsPlay);
///
/// // One authoritative answer to "where is the player?":
/// Spot playerAt = travel.Where();
/// </code></example>
public sealed class RoadTravel(
    ActorId player,
    Roster roster,
    Clock clock,
    Crossings crossings,
    ITravelRules rules,
    Journeys? journeys = null) : IExplains
{
    private sealed class Active(RoadCourse course)
    {
        public RoadCourse Course = course;
    }

    private enum RequestKind { Halt, Wait, Reverse, StepDown }
    private readonly record struct DeferredRequest(RequestKind Kind, string? Why = null, double? Duration = null, bool? Resume = null, Spot? Spot = null);

    private Active? active;
    private TravelPhase phase;
    private Held? held;
    private TravelStop? pending;
    private double? waitUntil;
    private double playback = 1;
    private Passage? passage;
    private TravelLanding? pendingLanding;
    private TripEnd? lastLanding;
    private bool arrived;
    private bool advancing;
    private DeferredRequest? deferred;

    /// <summary>Whose travel this tracks.</summary>
    public ActorId Player => player;

    /// <summary>Whether a player road trip record exists (including while paused, blocked, arrived, or stepping down).</summary>
    public bool IsActive => active is not null;

    /// <summary>The current road course while <see cref="IsActive"/>, or null when on foot.</summary>
    public RoadCourse? Course => active?.Course;

    /// <summary>What the trip is doing right now. Meaningful while <see cref="IsActive"/>.</summary>
    public TravelPhase Phase => active is null ? TravelPhase.Paused : phase;

    /// <summary>Whether the traveller has already reached the destination end in the current direction (including while waiting there).</summary>
    public bool HasArrived => active is not null && arrived;

    /// <summary>What currently holds the traveller at a stop (such as a shut gate), or null.</summary>
    public Held? Held => held;

    /// <summary>The pending stop or choice awaiting the player, or null.</summary>
    public TravelStop? Pending => pending;

    /// <summary>When a bounded wait ends by the world clock, or null.</summary>
    public double? WaitUntil => waitUntil;

    /// <summary>The step-down landing currently in progress, or null.</summary>
    public TravelLanding? PendingLanding => pendingLanding;

    /// <summary>Whether a step-down landing is currently under way (including after restoring an interrupted arrival).</summary>
    public bool IsSteppingDown => pendingLanding is not null;

    /// <summary>The outcome of the last failed landing attempt, or null.</summary>
    public TripEnd? LastLanding => lastLanding;

    /// <summary>
    /// Playback speed multiplier applied by <see cref="Step"/> on top of <see cref="Clock.Pace"/> without changing
    /// <see cref="Clock.Pace"/> or travel speed. 0 pauses real-time playback without ending the trip.
    /// </summary>
    public double Playback
    {
        get => playback;
        set
        {
            CheckPlayback(value);
            playback = value;
        }
    }

    /// <summary>Optional cap on world time passed in a single <see cref="Advance"/> call. Null allows any finite advance.</summary>
    public double? MaxAdvance
    {
        get;
        set
        {
            if (value is double cap && (!(cap > 0) || double.IsInfinity(cap)))
                throw new ArgumentOutOfRangeException(nameof(value), $"MaxAdvance must be positive and finite, not {cap}.");
            field = value;
        }
    }

    /// <summary>
    /// True while a trip record exists and <see cref="RoadTravel"/> is not currently inside <see cref="Advance"/>.
    /// Register this in <see cref="PlayTime.Holds"/> (or <see cref="ITimeRules.HeldBy"/>) so ordinary <see cref="Clock.Step"/>
    /// never runs concurrently with map travel and browsing or pausing passes no time.
    /// </summary>
    public bool HoldsPlay => active is not null && !advancing;

    /// <summary>
    /// True while ground loading or placement must hold world time: during a step-down <see cref="Places.Trip"/> (including
    /// immediately after restoring an interrupted arrival) while travelling, or <see cref="Crossings.HoldsWorld"/> when on foot.
    /// </summary>
    public bool HoldsLoading => active is not null
        ? pendingLanding is not null || crossings.UnderWay is { HoldsWorld: true }
        : crossings.HoldsWorld;

    /// <summary>The next world-clock moment at which this trip reaches a gate or its destination, or null when not moving.</summary>
    public double? NextAt => active is not null && phase == TravelPhase.Moving ? active.Course.NextWhenMoving : null;

    /// <summary>Current metres along the road while <see cref="IsActive"/>, or null when on foot.</summary>
    public double? Metres => active is null ? null : At(clock.Now);

    /// <summary>Metres along the road at <paramref name="moment"/>.</summary>
    public double At(double moment) => active is null
        ? throw new InvalidOperationException("No player road trip is active.")
        : phase == TravelPhase.Moving ? active.Course.At(moment) : active.Course.Metres;

    /// <summary>
    /// The single authoritative answer to where the player is: the trip record's spot while a trip exists (including while
    /// stepping down until actually placed), or the player's body spot in the roster when on foot.
    /// </summary>
    public Spot Where() => Where(clock.Now);

    /// <summary>Where the player is at <paramref name="moment"/>: from the trip record while active, or from the body on foot.</summary>
    public Spot Where(double moment) => active is null
        ? roster.Where(player)!.Value
        : active.Course.SpotAt(phase == TravelPhase.Moving ? active.Course.At(moment) : active.Course.Metres);

    /// <summary>Explains the active road trip for the developer inspector.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (of.Who != player || active is not { } current) return;
        RoadCourse course = current.Course;
        double metres = phase == TravelPhase.Moving ? course.At(of.Now) : course.Metres;
        string way = course.Direction == RoadDirection.Forward ? "forward" : "back";
        of.Add(About.Where, $"{metres:0} of {course.Road.Length:0} m along {course.Road.Name} ({way}, {phase.ToString().ToLowerInvariant()})");
        if (pendingLanding is TravelLanding land) of.Add(About.Does, $"stepping down to {land.To.Place}");
        else if (held is Held blocked) of.Add(About.Why, $"stopped at {blocked.By}");
        else if (pending is TravelStop stop) of.Add(About.Why, stop.Why);
        if (NextAt is double at) of.Add(About.Next, $"reaches {(course.NextGate is Gate gate ? gate.Name : "the end of the road")} at {of.Time(at)}");
        else if (phase == TravelPhase.Waiting && waitUntil is double until) of.Add(About.Next, $"waits until {of.Time(until)}");
    }

    /// <summary>
    /// Begins a road trip at either end or midway along <paramref name="road"/> in <paramref name="direction"/>.
    /// Puts live wagons back on their roads first and notifies <see cref="ITravelRules.LeftScene"/>.
    /// The player remains present in the roster with the same identity and belongings.
    /// </summary>
    public void SetOut(
        Road road,
        RoadDirection direction,
        double speed,
        double? startMetres = null,
        bool paused = false,
        double playback = 1,
        int? passed = null)
    {
        ArgumentNullException.ThrowIfNull(road);
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        CheckTravelSpeed(speed);
        CheckPlayback(playback);
        if (active is not null) throw new InvalidOperationException("A player road trip is already active.");
        if (clock.Passage is not null) throw new InvalidOperationException("Another passage is already open on the clock.");
        double metres = startMetres ?? (direction == RoadDirection.Forward ? 0 : road.Length);
        if (!double.IsFinite(metres) || metres < 0 || metres > road.Length)
            throw new ArgumentOutOfRangeException(nameof(startMetres), $"Start metres {metres} lies outside '{road.Name}' (0..{road.Length}).");
        int gateCount = passed ?? road.PassedAt(metres, direction);
        ValidatePassed(road, metres, gateCount);

        journeys?.BackToTheRoad();
        RoadCourse course = new(road, metres, clock.Now, speed, gateCount, direction);
        active = new Active(course);
        phase = paused ? TravelPhase.Paused : TravelPhase.Moving;
        this.playback = playback;
        (held, pending, waitUntil, pendingLanding, lastLanding, arrived, deferred) = (null, null, null, null, null, false, null);
        passage = paused ? null : clock.Begin(rules.MovingDoing, length: null);
        rules.LeftScene(course);
    }

    /// <summary>
    /// Handles gate checks and road-end arrivals due by <paramref name="moment"/>. Register on the <see cref="Clock"/> list
    /// after gates so gates closing or opening at the same moment take effect first.
    /// </summary>
    public void SettleAt(double moment)
    {
        while (active is not null && phase == TravelPhase.Moving && active.Course.NextWhenMoving is double at && at <= moment)
        {
            RoadCourse course = active.Course;
            if (course.NextGate is Gate gate)
            {
                if (rules.MayPass(course, gate, at))
                {
                    active.Course = course.PassGate();
                    continue;
                }
                active.Course = course.Stand(gate.Metres, at);
                held = new Held(Roads.Halt.Gate, gate.Name);
                pending = new TravelStop(gate.Name, $"Stopped at {gate.Name}.", at);
                phase = TravelPhase.Blocked;
                rules.Blocked(active.Course, gate, at);
                if (!clock.Interrupt(gate.Name, pending.Why))
                {
                    passage?.GiveUp();
                    passage = null;
                }
                return;
            }

            active.Course = course.Stand(course.Destination, at);
            arrived = true;
            held = null;
            pending = new TravelStop("arrived", $"Arrived at the end of {course.Road.Name}.", at);
            phase = TravelPhase.Arrived;
            passage?.Finish();
            passage = null;
            rules.Arrived(active.Course, at);
            return;
        }
    }

    /// <summary>
    /// Advances a moving or waiting trip by at most <paramref name="worldTime"/> units of world time on a bounded
    /// <see cref="Clock.Pass"/> slice. Consumes no time while paused, browsing, blocked, arrived, or stepping down.
    /// </summary>
    public TravelStep Advance(double worldTime)
    {
        if (!double.IsFinite(worldTime) || worldTime < 0)
            throw new ArgumentOutOfRangeException(nameof(worldTime), $"Advance must be finite and non-negative, not {worldTime}.");
        RequireActive();
        if (advancing) throw new InvalidOperationException("Road travel is already advancing.");
        if (pendingLanding is not null || crossings.UnderWay is { HoldsWorld: true })
            return new TravelStep(Passing.Held, 0, phase, pending);
        if (phase is not (TravelPhase.Moving or TravelPhase.Waiting))
            return new TravelStep(Passing.Stopped, 0, phase, pending);
        if (worldTime == 0 && !(NextAt <= clock.Now) && !(phase == TravelPhase.Waiting && RemainingWait() <= 0))
            return new TravelStep(Passing.GoesOn, 0, phase, pending);

        double piece = MaxAdvance is double cap ? Math.Min(worldTime, cap) : worldTime;
        if (phase == TravelPhase.Waiting && RemainingWait() is double remaining)
            piece = Math.Min(piece, remaining);

        EnsurePassage();
        double before = clock.Now;
        Passing outcome = PassBounded(piece);
        double elapsed = clock.Now - before;
        FinishPass(outcome);
        ApplyDeferred();
        return new TravelStep(outcome, elapsed, phase, pending);
    }

    /// <summary>
    /// Advances a moving or waiting trip by <paramref name="realSeconds"/> scaled by <see cref="Clock.Pace"/> and
    /// <see cref="Playback"/> without changing <see cref="Clock.Pace"/>. Re-issues any interrupted landing after a reload.
    /// </summary>
    public TravelStep Step(double realSeconds)
    {
        if (!double.IsFinite(realSeconds) || realSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(realSeconds), $"Real seconds must be finite and non-negative, not {realSeconds}.");
        RequireActive();
        if (pendingLanding is not null && crossings.UnderWay is null) ContinueLanding();
        if (pendingLanding is not null || crossings.UnderWay is { HoldsWorld: true })
            return new TravelStep(Passing.Held, 0, phase, pending);
        if (phase is not (TravelPhase.Moving or TravelPhase.Waiting) || playback == 0 || realSeconds == 0)
            return new TravelStep(phase is TravelPhase.Moving or TravelPhase.Waiting ? Passing.GoesOn : Passing.Stopped, 0, phase, pending);
        return Advance(realSeconds * clock.Pace * playback);
    }

    /// <summary>
    /// Halts the trip at the current position and moment. If called while advancing, honours all events due at the current
    /// moment before stopping.
    /// </summary>
    public void Halt(string? why = null)
    {
        RequireActive();
        RefuseWhileLanding("halt");
        if (advancing)
        {
            QueueDeferred(new DeferredRequest(RequestKind.Halt, Why: why));
            return;
        }
        SettleNow();
        if (active is null || pendingLanding is not null) return;
        if (phase == TravelPhase.Moving)
        {
            active.Course = active.Course.Stand(active.Course.At(clock.Now), clock.Now);
            passage?.Wait();
            phase = TravelPhase.Paused;
            pending = why is null ? null : new TravelStop("halt", why, clock.Now);
        }
        else if (phase == TravelPhase.Waiting)
        {
            ClosePassage();
            waitUntil = null;
            phase = RestPhase();
            if (why is not null && phase == TravelPhase.Paused) pending = new TravelStop("halt", why, clock.Now);
        }
        else if (phase == TravelPhase.Paused && why is not null)
        {
            pending = new TravelStop("halt", why, clock.Now);
        }
    }

    /// <summary>
    /// Waits in place on the road: subsequent <see cref="Advance"/> or <see cref="Step"/> calls advance the world clock only
    /// without moving the traveller. Pass a finite positive <paramref name="duration"/> for a bounded wait, or null to wait
    /// until halted, resumed, reversed, stepped down, or interrupted.
    /// </summary>
    public void Wait(double? duration = null)
    {
        RequireActive();
        RefuseWhileLanding("wait");
        if (duration is double length && (!(length > 0) || double.IsInfinity(length)))
            throw new ArgumentOutOfRangeException(nameof(duration), $"Wait duration must be positive and finite, not {length}.");
        if (advancing)
        {
            QueueDeferred(new DeferredRequest(RequestKind.Wait, Duration: duration));
            return;
        }
        SettleNow();
        if (active is null || pendingLanding is not null) return;
        if (phase == TravelPhase.Moving)
            active.Course = active.Course.Stand(active.Course.At(clock.Now), clock.Now);
        ClosePassage();
        phase = TravelPhase.Waiting;
        waitUntil = duration is double len ? clock.Now + len : null;
        pending = null;
        lastLanding = null;
        passage = clock.Begin(rules.WaitingDoing, duration);
    }

    /// <summary>
    /// Resumes moving along the road in the current direction. Returns false if already at the destination end
    /// (<see cref="TravelPhase.Arrived"/>), where the player must reverse or step down.
    /// </summary>
    public bool Resume()
    {
        RequireActive();
        RefuseWhileLanding("resume");
        if (advancing) throw new InvalidOperationException("Cannot resume while road travel is already advancing.");
        if (phase == TravelPhase.Arrived || arrived) return false;
        if (phase == TravelPhase.Moving) return true;
        if (phase == TravelPhase.Waiting)
        {
            SettleNow();
            if (active is null || pendingLanding is not null) return false;
            ClosePassage();
            waitUntil = null;
        }
        held = null;
        pending = null;
        lastLanding = null;
        active.Course = active.Course.Stand(active.Course.Metres, clock.Now);
        phase = TravelPhase.Moving;
        EnsurePassage();
        return true;
    }

    /// <summary>
    /// Turns around to face and travel the opposite way along the same road, preserving which side of every gate the traveller
    /// stands on. By default (<paramref name="resume"/> = null), keeps moving if already moving and stays paused otherwise.
    /// </summary>
    public void Reverse(bool? resume = null)
    {
        RequireActive();
        RefuseWhileLanding("reverse");
        if (advancing)
        {
            QueueDeferred(new DeferredRequest(RequestKind.Reverse, Resume: resume ?? (phase == TravelPhase.Moving)));
            return;
        }
        SettleNow();
        if (active is null || pendingLanding is not null) return;
        bool wasMoving = phase == TravelPhase.Moving;
        if (phase == TravelPhase.Waiting)
        {
            ClosePassage();
            waitUntil = null;
        }
        active.Course = active.Course.Reverse(clock.Now, moving: wasMoving);
        arrived = false;
        held = null;
        pending = null;
        lastLanding = null;
        bool go = resume ?? wasMoving;
        if (go)
        {
            phase = TravelPhase.Moving;
            EnsurePassage();
        }
        else
        {
            phase = TravelPhase.Paused;
            passage?.Wait();
        }
    }

    /// <summary>
    /// Tells the trip that something holding it up (such as a gate that just opened) may now be clear.
    /// Never starts moving on its own; clears the hold and, if on an open-ended wait, interrupts the wait at the current moment.
    /// </summary>
    public bool TryAgain(string what)
    {
        if (active is null || held is not { Kind: Roads.Halt.Gate } current || current.By != what) return false;
        held = null;
        if (phase == TravelPhase.Blocked)
        {
            phase = TravelPhase.Paused;
            if (pending?.By == what) pending = null;
        }
        else if (phase == TravelPhase.Waiting && waitUntil is null && advancing)
        {
            clock.Interrupt(what, $"{what} is open.");
        }
        return true;
    }

    /// <summary>
    /// Steps down into live play at <paramref name="to"/> (or the current road spot) via a <see cref="Places.Trip"/> with
    /// <see cref="Places.Trip.HoldsWorld"/> = true. Leaves the trip record authoritative until the player is actually placed;
    /// a failed landing preserves progress so the player can retry or reload and retry.
    /// </summary>
    public string? StepDown(Spot? to = null, string? why = null)
    {
        RequireActive();
        if (advancing)
        {
            QueueDeferred(new DeferredRequest(RequestKind.StepDown, Why: why, Spot: to));
            return null;
        }
        if (pendingLanding is not null) return ContinueLanding();
        SettleNow();
        if (active is null) return null;
        if (pendingLanding is not null) return ContinueLanding();
        if (phase == TravelPhase.Moving)
        {
            active.Course = active.Course.Stand(active.Course.At(clock.Now), clock.Now);
            passage?.Wait();
            phase = TravelPhase.Paused;
        }
        else if (phase == TravelPhase.Waiting)
        {
            ClosePassage();
            waitUntil = null;
            phase = RestPhase();
        }

        Spot target = to ?? active.Course.SpotAt(active.Course.Metres);
        string reason = why ?? rules.StepDownWhy;
        return AskLanding(new TravelLanding(reason, target));
    }

    /// <summary>
    /// Re-issues a step-down <see cref="Places.Trip"/> that was in flight when the game was saved and restored.
    /// Call from the game's loading/meanwhile update before <see cref="Crossings.Step"/>.
    /// </summary>
    public string? ContinueLanding()
    {
        if (active is null || pendingLanding is not { } landing || crossings.UnderWay is not null) return null;
        return AskLanding(landing);
    }

    /// <summary>Cancels an in-flight step-down landing, keeping the trip record and progress intact.</summary>
    public bool CancelLanding(string why = "cancelled")
    {
        if (pendingLanding is null) return false;
        if (crossings.UnderWay is not null) return crossings.CallOff(why);
        TravelLanding was = pendingLanding;
        CompleteLanding(was, new TripEnd(TripOutcome.CalledOff, why));
        return true;
    }

    /// <summary>Everything worth saving of an active road trip, or null when the player is on foot.</summary>
    public TravelState? Read()
    {
        if (advancing) throw new InvalidOperationException("Cannot save while road travel is mid-step.");
        if (active is null) return null;
        RoadCourse c = active.Course;
        return new TravelState(c.Road.Name, c.Metres, c.Since, c.Speed, c.Passed, c.Direction, phase)
        {
            Held = held,
            Pending = pending,
            WaitUntil = waitUntil,
            Playback = playback,
            Landing = pendingLanding,
            LastLanding = lastLanding,
            Arrived = arrived,
        };
    }

    /// <summary>Restores a saved road trip alongside the restored clock without charging time or repeating arrivals.</summary>
    public void Restore(TravelState? saved, Func<string, Road> roads)
    {
        ArgumentNullException.ThrowIfNull(roads);
        if (active is not null) throw new InvalidOperationException("A player road trip is already active. Restore into a fresh RoadTravel.");
        if (saved is null) return;
        CheckTravelSpeed(saved.Speed);
        CheckPlayback(saved.Playback);
        if (!Enum.IsDefined(saved.Phase)) throw new ArgumentOutOfRangeException(nameof(saved), $"Unknown travel phase '{saved.Phase}'.");
        if (!Enum.IsDefined(saved.Direction)) throw new ArgumentOutOfRangeException(nameof(saved), $"Unknown road direction '{saved.Direction}'.");
        Road road = roads(saved.Road) ?? throw new ArgumentException($"No road named '{saved.Road}' was supplied.", nameof(roads));
        if (!double.IsFinite(saved.Metres) || saved.Metres < 0 || saved.Metres > road.Length)
            throw new ArgumentOutOfRangeException(nameof(saved), $"Saved metres {saved.Metres} lies outside '{road.Name}' (0..{road.Length}).");
        if (saved.WaitUntil is double until && !double.IsFinite(until))
            throw new ArgumentOutOfRangeException(nameof(saved), $"Saved WaitUntil must be finite, not {until}.");

        // Moving saves preserve the course's historical (Metres, Since) anchor across passed gates so later appointments keep full precision.
        RoadCourse course = new(road, saved.Metres, saved.Since, saved.Speed, saved.Passed, saved.Direction);
        active = new Active(course);
        phase = saved.Phase;
        arrived = saved.Arrived || saved.Phase == TravelPhase.Arrived;
        held = saved.Held;
        pending = saved.Pending;
        waitUntil = saved.WaitUntil;
        playback = saved.Playback;
        pendingLanding = saved.Landing;
        lastLanding = saved.LastLanding;
        deferred = null;
        passage = phase switch
        {
            TravelPhase.Moving or TravelPhase.Paused or TravelPhase.Blocked when clock.Passage?.Doing == rules.MovingDoing => clock.Passage,
            TravelPhase.Waiting when clock.Passage?.Doing == rules.WaitingDoing => clock.Passage,
            _ => null,
        };
    }

    private string? AskLanding(TravelLanding landing)
    {
        pendingLanding = landing;
        lastLanding = null;
        string? refused = crossings.Ask(new Places.Trip(landing.Why, landing.To)
        {
            HoldsWorld = true,
            Then = end => CompleteLanding(landing, end),
        });
        if (refused is not null)
        {
            pendingLanding = null;
            lastLanding = new TripEnd(TripOutcome.Refused, refused);
            rules.LandingFailed(lastLanding.Value);
        }
        return refused;
    }

    private void CompleteLanding(TravelLanding landing, TripEnd end)
    {
        if (!ReferenceEquals(pendingLanding, landing)) return;
        pendingLanding = null;
        if (!end.Arrived)
        {
            lastLanding = end;
            rules.LandingFailed(end);
            return;
        }
        Passage? closing = passage;
        (active, passage, held, pending, waitUntil, lastLanding, arrived, deferred) = (null, null, null, null, null, null, false, null);
        closing?.GiveUp();
        rules.SteppedDown(roster.Where(player)!.Value);
    }

    private double? RemainingWait() => passage?.Left ?? (waitUntil is double until ? Math.Max(0, until - clock.Now) : null);

    private void EnsurePassage()
    {
        if (passage is not null) return;
        passage = phase == TravelPhase.Waiting
            ? clock.Begin(rules.WaitingDoing, waitUntil is double until ? Math.Max(0, until - clock.Now) : null)
            : clock.Begin(rules.MovingDoing, length: null);
    }

    private void ClosePassage()
    {
        if (passage is null) return;
        Passage closing = passage;
        passage = null;
        closing.GiveUp();
    }

    private Passing PassBounded(double piece)
    {
        advancing = true;
        try
        {
            return clock.Pass(piece);
        }
        finally
        {
            advancing = false;
        }
    }

    private void SettleNow()
    {
        if (active is null || passage is null || phase is not (TravelPhase.Moving or TravelPhase.Waiting)) return;
        if (pendingLanding is not null || crossings.UnderWay is { HoldsWorld: true }) return;
        Passing outcome = PassBounded(0);
        FinishPass(outcome);
        ApplyDeferred();
    }

    private void FinishPass(Passing outcome)
    {
        if (active is null) return;
        if (outcome == Passing.Stopped)
        {
            if (phase == TravelPhase.Moving)
            {
                active.Course = active.Course.Stand(active.Course.At(clock.Now), clock.Now);
                phase = TravelPhase.Paused;
                if (deferred is null && clock.StoppedBy is Interruption by)
                    pending = new TravelStop(by.By, by.Why, clock.Now);
            }
            else if (phase == TravelPhase.Waiting)
            {
                ClosePassage();
                waitUntil = null;
                phase = RestPhase();
                if (deferred is null && clock.StoppedBy is Interruption by)
                    pending = new TravelStop(by.By, by.Why, clock.Now);
            }
        }
        else if (outcome == Passing.Over)
        {
            passage = null;
            if (phase == TravelPhase.Waiting)
            {
                waitUntil = null;
                phase = RestPhase();
            }
        }
    }

    private TravelPhase RestPhase() => arrived ? TravelPhase.Arrived : held is not null ? TravelPhase.Blocked : TravelPhase.Paused;

    private void QueueDeferred(DeferredRequest request)
    {
        deferred = request;
        clock.Interrupt("travel", request.Why ?? "Requested stop.");
    }

    private void ApplyDeferred()
    {
        if (deferred is not { } request || active is null) return;
        deferred = null;
        switch (request.Kind)
        {
            case RequestKind.Halt:
                Halt(request.Why);
                break;
            case RequestKind.Wait:
                Wait(request.Duration);
                break;
            case RequestKind.Reverse:
                Reverse(request.Resume);
                break;
            case RequestKind.StepDown:
                StepDown(request.Spot, request.Why);
                break;
        }
    }

    [MemberNotNull(nameof(active))]
    private void RequireActive()
    {
        if (active is null) throw new InvalidOperationException("No player road trip is active.");
    }

    private void RefuseWhileLanding(string action)
    {
        if (pendingLanding is not null) throw new InvalidOperationException($"Cannot {action} while stepping down.");
    }

    private static void CheckTravelSpeed(double speed)
    {
        if (!(speed > 0) || double.IsInfinity(speed))
            throw new ArgumentOutOfRangeException(nameof(speed), $"Travel speed must be positive and finite, not {speed}.");
    }

    private static void CheckPlayback(double value)
    {
        if (!(value >= 0) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(nameof(value), $"Playback speed must be finite and non-negative, not {value}.");
    }

    private static void ValidatePassed(Road road, double metres, int passed)
    {
        if (passed < 0 || passed > road.Gates.Count)
            throw new ArgumentOutOfRangeException(nameof(passed), $"Passed gates {passed} is out of range for '{road.Name}' ({road.Gates.Count} gates).");
        if (passed > 0 && road.Gates[passed - 1].Metres > metres)
            throw new ArgumentOutOfRangeException(nameof(passed), $"Gate '{road.Gates[passed - 1].Name}' at {road.Gates[passed - 1].Metres} m cannot already be behind {metres} m.");
        if (passed < road.Gates.Count && road.Gates[passed].Metres < metres)
            throw new ArgumentOutOfRangeException(nameof(passed), $"Gate '{road.Gates[passed].Name}' at {road.Gates[passed].Metres} m cannot still lie ahead of {metres} m.");
    }
}
