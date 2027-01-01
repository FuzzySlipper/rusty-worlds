using Rusty.Engine.Entities;
using RustyWorlds.Days;

namespace RustyWorlds.Handling;

/// <summary>How long a manual lock or unlock (by key, lockpick, or spell) overrides a door's opening-hours schedule.</summary>
public enum ManualOverridePolicy
{
    /// <summary>Manual state expires at the next scheduled open or close transition.</summary>
    UntilNextTransition,

    /// <summary>Manual state expires at the next scheduled opening time.</summary>
    UntilNextOpen,

    /// <summary>Manual state expires at the next scheduled closing time.</summary>
    UntilNextClose,

    /// <summary>Manual state persists indefinitely until turned again or cleared.</summary>
    Permanent,
}

/// <summary>What a game decides about scheduled opening-hours door locks.</summary>
public interface IScheduledDoorRules
{
    /// <summary>Whether whoever asks has the key (lives here, holds the post, or carries the key). It never stops them.</summary>
    bool HasKey(in Asking asking, KeyLock its) => false;

    /// <summary>Whether whoever asks is allowed in even without a key (guest, guild member, expected visitor).</summary>
    bool LetsIn(in Asking asking, KeyLock its) => false;

    /// <summary>Whether an unregistered lock without opening hours is locked by default.</summary>
    bool FallbackLocked(KeyLock its) => false;

    /// <summary>How long a manual lock/unlock overrides the schedule.</summary>
    ManualOverridePolicy OverridePolicy(KeyLock its, bool locked) => ManualOverridePolicy.UntilNextTransition;

    /// <summary>
    /// Optional custom refusal message when locked by schedule. Return null to use the day override's reason,
    /// the door's registered closed message, or the cached default (<c>"Locked. Opens at HH:mm."</c> / <c>"It is closed."</c>).
    /// Asked every step while pointing at a door, so avoid allocating.
    /// </summary>
    string? SaysClosed(in Asking asking, KeyLock its, OpeningHours effectiveHours, string? overrideReason) => null;

    /// <summary>Refusal message when manually locked (for example turned by key during open hours).</summary>
    string SaysManualLock(in Asking asking, KeyLock its) => "It is locked.";

    /// <summary>Whether an open door automatically closes when its lock transitions into closed hours.</summary>
    bool CloseOnLock(KeyLock its) => true;

    /// <summary>Whether a shut door automatically opens when its lock transitions into open hours (for example city gates or shop shutters).</summary>
    bool OpenOnUnlock(KeyLock its) => false;
}

/// <summary>
/// Ties building and post <see cref="OpeningHours"/> (including overnight wrap-around and <see cref="IDayOverride"/> holidays/curfews)
/// directly into <see cref="Doorways"/> and <see cref="Locks"/>/<see cref="KeyLock"/>.
/// <para>Assign to <see cref="Doorways.Schedule"/> to step automatically with doors, and optionally add
/// <c>new Due("opening hours", () =&gt; scheduled.NextAt, scheduled.SettleAt)</c> to <see cref="Time.Clock"/> so time jumps
/// and sleep settle doors deterministically. Manual overrides and broken doors (<see cref="Opened.ForGood"/>) are preserved
/// across steps, time jumps, and save/reload via <see cref="Things"/>.</para>
/// </summary>
public sealed class ScheduledDoors : ILockRules
{
    private const string ClosedAllDayMessage = "It is closed.";

    private enum TransitionKind { Any, ToOpen, ToClosed }

    private sealed class LockSchedule(string lockId, OpeningHours hours, KeyLock keyLock, string? closedMessage)
    {
        internal string LockId { get; } = lockId;
        internal OpeningHours Hours { get; set; } = hours;
        internal KeyLock Lock { get; } = keyLock;
        internal string? ClosedMessage { get; set; } = closedMessage;
        internal OpeningHours CachedHours { get; set; }
        internal string? CachedDefaultMessage { get; set; }

        internal string DefaultMessageFor(OpeningHours effective)
        {
            if (effective.IsAlwaysClosed) return ClosedAllDayMessage;
            if (CachedDefaultMessage is not null && CachedHours == effective) return CachedDefaultMessage;
            CachedHours = effective;
            CachedDefaultMessage = $"Locked. Opens at {OpeningHours.FormatTime(effective.Opens, effective.DayLength)}.";
            return CachedDefaultMessage;
        }
    }

    private sealed class DoorEntry(string thingId, LockSchedule schedule)
    {
        internal string ThingId { get; } = thingId;
        internal LockSchedule Schedule { get; set; } = schedule;
        internal bool HasObserved { get; set; }
        internal bool WasLocked { get; set; }
    }

    private sealed class DefaultRules : IScheduledDoorRules;

    private static readonly IScheduledDoorRules NoRules = new DefaultRules();

    private readonly Things things;
    private readonly Func<double> now;
    private readonly IScheduledDoorRules rules;
    private readonly Dictionary<string, LockSchedule> byLock = new(StringComparer.Ordinal);
    private readonly List<LockSchedule> lockSchedules = [];
    private readonly List<DoorEntry> doors = [];
    private double? settled;

    /// <param name="things">The scene's things (holding doors and keeping <see cref="KeyLock"/> state across saves).</param>
    /// <param name="now">World clock reader in the same unit as <see cref="OpeningHours"/>.</param>
    /// <param name="rules">Game-specific key/access/override rules. Defaults to no keys and <see cref="ManualOverridePolicy.UntilNextTransition"/>.</param>
    /// <param name="turns">Optional lock/unlock uses offered to keyholders (<see cref="Locks.Turns"/>).</param>
    public ScheduledDoors(Things things, Func<double> now, IScheduledDoorRules? rules = null, (Use Lock, Use Unlock)? turns = null)
    {
        this.things = things ?? throw new ArgumentNullException(nameof(things));
        this.now = now ?? throw new ArgumentNullException(nameof(now));
        this.rules = rules ?? NoRules;
        Locks = new Locks(things, now, this) { Turns = turns };
    }

    /// <summary>The <see cref="Locks"/> instance backed by this schedule. Hang doors with <see cref="Register"/> or <c>Locks.Of(id)</c>.</summary>
    public Locks Locks { get; }

    /// <summary>Optional day overrides (holidays, festivals, curfews) affecting opening hours and closed messages.</summary>
    public IDayOverride? Overrides { get; set; }

    /// <summary>Maximum days scanned ahead when searching for the next transition across day overrides.</summary>
    public int MaxOverrideScanDays
    {
        get;
        init => field = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    } = 14;

    /// <summary>
    /// Registers a door thing with its opening hours and returns the <see cref="KeyLock"/> part to give to the door.
    /// Multiple doors of one building may share a <paramref name="lockId"/>.
    /// </summary>
    public KeyLock Register(string thingId, OpeningHours hours, string? lockId = null, string? closedMessage = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(thingId);
        string effectiveLockId = string.IsNullOrWhiteSpace(lockId) ? thingId : lockId;
        if (!byLock.TryGetValue(effectiveLockId, out LockSchedule? schedule))
        {
            KeyLock keyLock = Locks.Of(effectiveLockId);
            schedule = new LockSchedule(effectiveLockId, hours, keyLock, closedMessage);
            // Pre-warm default closed message so steady-state pointing allocates nothing.
            if (closedMessage is null && !hours.IsAlwaysOpen) schedule.DefaultMessageFor(hours);
            byLock.Add(effectiveLockId, schedule);
            lockSchedules.Add(schedule);
        }
        else
        {
            schedule.Hours = hours;
            if (closedMessage is not null) schedule.ClosedMessage = closedMessage;
            schedule.CachedDefaultMessage = null;
            if (schedule.ClosedMessage is null && !hours.IsAlwaysOpen) schedule.DefaultMessageFor(hours);
        }

        for (int i = 0; i < doors.Count; i++)
            if (string.Equals(doors[i].ThingId, thingId, StringComparison.Ordinal))
            {
                doors[i].Schedule = schedule;
                doors[i].HasObserved = false;
                return schedule.Lock;
            }

        doors.Add(new DoorEntry(thingId, schedule));
        return schedule.Lock;
    }

    /// <summary>Stops managing a registered door.</summary>
    public bool Unregister(string thingId)
    {
        for (int i = 0; i < doors.Count; i++)
            if (string.Equals(doors[i].ThingId, thingId, StringComparison.Ordinal))
            {
                doors.RemoveAt(i);
                return true;
            }
        return false;
    }

    /// <summary>Resolves effective opening hours for <paramref name="lockId"/> at <paramref name="at"/>, applying <see cref="Overrides"/> if present.</summary>
    public OpeningHours? EffectiveHours(string lockId, double at, out string? whyClosed)
    {
        if (!byLock.TryGetValue(lockId, out LockSchedule? schedule))
        {
            whyClosed = null;
            return null;
        }
        return EffectiveHoursOf(schedule, at, out whyClosed);
    }

    /// <summary>Whether <paramref name="lockId"/> is scheduled to be open at <paramref name="at"/> (ignoring manual key/pick turns).</summary>
    public bool IsScheduledOpen(string lockId, double at) =>
        byLock.TryGetValue(lockId, out LockSchedule? schedule) ? EffectiveHoursOf(schedule, at, out _).IsOpen(at) : !rules.FallbackLocked(Locks.Of(lockId));

    /// <summary>Next scheduled open or close transition strictly after <paramref name="at"/> for <paramref name="lockId"/>, or <see cref="double.PositiveInfinity"/>.</summary>
    public double NextTransition(string lockId, double at) => NextTransition(lockId, at, TransitionKind.Any);

    /// <summary>Earliest upcoming scheduled transition or manual-override expiration after <paramref name="after"/> across all registered locks.</summary>
    public double? NextAfter(double after)
    {
        double? earliest = null;
        for (int i = 0; i < lockSchedules.Count; i++)
        {
            LockSchedule schedule = lockSchedules[i];
            double next = NextTransition(schedule, after, TransitionKind.Any);
            if (double.IsFinite(next) && next > after && !(next >= earliest)) earliest = next;
            double manualUntil = schedule.Lock.ManualUntil;
            if (double.IsFinite(manualUntil) && manualUntil > after && !(manualUntil >= earliest)) earliest = manualUntil;
        }
        return earliest;
    }

    /// <summary>
    /// Earliest upcoming scheduled transition or manual-override expiration for <see cref="Time.Clock"/> (<see cref="Time.Due"/>).
    /// Remains at the due moment while <see cref="Time.Clock.Now"/> reaches it until <see cref="SettleAt"/> advances it.
    /// </summary>
    public double? NextAt
    {
        get
        {
            double current = now();
            if (settled is not double anchor || anchor > current) settled = anchor = current;
            return NextAfter(anchor);
        }
    }

    /// <summary>Checks all registered doors for open/close transitions since the last observation and closes or opens doors smoothly. Allocates nothing.</summary>
    public void Step()
    {
        settled = now();
        Observe(instant: false, enforceUnobserved: false, forceAll: false);
    }

    /// <summary>Settles scheduled door transitions at <paramref name="moment"/> (for <see cref="Time.Clock"/> due callbacks and time jumps). Closes doors immediately if unobstructed.</summary>
    public void SettleAt(double moment)
    {
        settled = moment;
        Observe(instant: true, enforceUnobserved: true, forceAll: false);
    }

    /// <summary>
    /// Synchronizes all registered doors to their current lock state (for example after returning to a scene following a time jump or activating an emergency curfew).
    /// Respects active manual unlocks, broken doors (<see cref="Opened.ForGood"/>), and doorway obstructions.
    /// </summary>
    public void Sync(bool instant = false)
    {
        settled = now();
        Observe(instant, enforceUnobserved: true, forceAll: true);
    }

    /// <summary>Resets transition baselines after a save restore so doors already opened by keyholders are not immediately shut.</summary>
    public void ResetObserved()
    {
        settled = null;
        for (int i = 0; i < doors.Count; i++) doors[i].HasObserved = false;
    }

    bool ILockRules.IsLocked(KeyLock its)
    {
        if (!byLock.TryGetValue(its.Id, out LockSchedule? schedule)) return rules.FallbackLocked(its);
        double current = now();
        return !EffectiveHoursOf(schedule, current, out _).IsOpen(current);
    }

    bool ILockRules.HasKey(in Asking asking, KeyLock its) => rules.HasKey(asking, its);

    bool ILockRules.LetsIn(in Asking asking, KeyLock its) => rules.LetsIn(asking, its);

    double ILockRules.Until(KeyLock its, bool locked)
    {
        if (!byLock.TryGetValue(its.Id, out LockSchedule? schedule)) return double.PositiveInfinity;
        ManualOverridePolicy policy = rules.OverridePolicy(its, locked);
        double current = now();
        return policy switch
        {
            ManualOverridePolicy.Permanent => double.PositiveInfinity,
            ManualOverridePolicy.UntilNextOpen => NextTransition(schedule, current, TransitionKind.ToOpen),
            ManualOverridePolicy.UntilNextClose => NextTransition(schedule, current, TransitionKind.ToClosed),
            _ => NextTransition(schedule, current, TransitionKind.Any),
        };
    }

    string ILockRules.Says(in Asking asking, KeyLock its)
    {
        if (its.ManualState == true) return rules.SaysManualLock(asking, its);
        if (!byLock.TryGetValue(its.Id, out LockSchedule? schedule)) return rules.SaysManualLock(asking, its);
        OpeningHours effective = EffectiveHoursOf(schedule, now(), out string? overrideReason);
        if (rules.SaysClosed(asking, its, effective, overrideReason) is string custom) return custom;
        if (overrideReason is not null) return overrideReason;
        if (schedule.ClosedMessage is not null && effective == schedule.Hours) return schedule.ClosedMessage;
        return schedule.DefaultMessageFor(effective);
    }

    private void Observe(bool instant, bool enforceUnobserved, bool forceAll)
    {
        for (int i = 0; i < doors.Count; i++)
        {
            DoorEntry entry = doors[i];
            bool lockedNow = entry.Schedule.Lock.Locked;
            if (!entry.HasObserved)
            {
                entry.HasObserved = true;
                entry.WasLocked = lockedNow;
                if (enforceUnobserved || forceAll) ApplyDoorState(entry, lockedNow, instant);
                continue;
            }
            if (!forceAll && lockedNow == entry.WasLocked) continue;
            entry.WasLocked = lockedNow;
            ApplyDoorState(entry, lockedNow, instant);
        }
    }

    private void ApplyDoorState(DoorEntry entry, bool lockedNow, bool instant)
    {
        if (!things.TryGet(entry.ThingId, out Actor? actor) || !actor.TryGet(out Openable? door)) return;
        if (lockedNow)
        {
            if (!rules.CloseOnLock(entry.Schedule.Lock)) return;
            if (instant) door.CloseNow();
            else door.Close();
        }
        else
        {
            if (!rules.OpenOnUnlock(entry.Schedule.Lock)) return;
            if (instant) door.OpenNow();
            else door.Open();
        }
    }

    private OpeningHours EffectiveHoursOf(LockSchedule schedule, double at, out string? whyClosed)
    {
        if (Overrides is not null && Overrides.HoursFor(schedule.LockId, at, schedule.Hours.DayOf(at)) is HoursOverride over)
        {
            whyClosed = over.WhyClosed;
            return over.Hours;
        }
        whyClosed = null;
        return schedule.Hours;
    }

    private OpeningHours EffectiveHoursForDay(LockSchedule schedule, double at, long day, out string? whyClosed)
    {
        if (Overrides is not null && Overrides.HoursFor(schedule.LockId, at, day) is HoursOverride over)
        {
            whyClosed = over.WhyClosed;
            return over.Hours;
        }
        whyClosed = null;
        return schedule.Hours;
    }

    private double NextTransition(string lockId, double at, TransitionKind kind) =>
        byLock.TryGetValue(lockId, out LockSchedule? schedule) ? NextTransition(schedule, at, kind) : double.PositiveInfinity;

    private double NextTransition(LockSchedule schedule, double at, TransitionKind kind)
    {
        OpeningHours regular = schedule.Hours;
        if (Overrides is null)
        {
            return kind switch
            {
                TransitionKind.ToOpen => regular.NextOpenAfter(at),
                TransitionKind.ToClosed => regular.NextCloseAfter(at),
                _ => regular.NextChange(at),
            };
        }

        double dayLength = regular.DayLength;
        long startDay = regular.DayOf(at);
        OpeningHours dayHours = EffectiveHoursForDay(schedule, at, startDay, out _);
        bool openAtCursor = dayHours.IsOpen(at);
        double cursor = at;

        for (int step = 0; step <= MaxOverrideScanDays; step++)
        {
            long checkDay = startDay + step;
            double dayStart = checkDay * dayLength;
            double nextDayStart = (checkDay + 1) * dayLength;

            if (step > 0)
            {
                dayHours = EffectiveHoursForDay(schedule, dayStart, checkDay, out _);
                bool openAtStart = dayHours.IsOpen(dayStart);
                if (openAtStart != openAtCursor && Matches(kind, becameOpen: openAtStart)) return dayStart;
                openAtCursor = openAtStart;
                cursor = dayStart;
            }

            // A single day's OpeningHours has at most two transitions inside [cursor, nextDayStart).
            for (int inner = 0; inner < 2; inner++)
            {
                double change = dayHours.NextChange(cursor);
                if (!double.IsFinite(change) || change >= nextDayStart || change <= at) break;
                bool becameOpen = EffectiveHoursOf(schedule, change, out _).IsOpen(change);
                if (becameOpen != openAtCursor && Matches(kind, becameOpen)) return change;
                openAtCursor = becameOpen;
                cursor = change;
            }
        }

        return double.PositiveInfinity;
    }

    private static bool Matches(TransitionKind kind, bool becameOpen) => kind switch
    {
        TransitionKind.ToOpen => becameOpen,
        TransitionKind.ToClosed => !becameOpen,
        _ => true,
    };
}
