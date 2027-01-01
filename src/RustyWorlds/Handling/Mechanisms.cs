using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>How a mechanism trigger behaves when activated.</summary>
public enum TriggerMode
{
    /// <summary>Each activation flips between off and on (e.g. lever or pull chain).</summary>
    Toggle,

    /// <summary>Activates once and stays latched on until explicitly reset by the game.</summary>
    Latch,

    /// <summary>Activates on and automatically returns to off after <see cref="MechanismTriggerSpec.ResetAfter"/> seconds.</summary>
    TimedReset,
}

/// <summary>Kind of linked mechanism target.</summary>
public enum TargetKind
{
    Gate,
    MovingWall,
    HiddenDoor,
}

/// <summary>How multiple linked triggers drive a mechanism target.</summary>
public enum LinkLogic
{
    /// <summary>Target opens when any linked trigger is on.</summary>
    Any,

    /// <summary>Target opens only when all linked triggers are on.</summary>
    All,

    /// <summary>Each trigger activation flips the target's desired open state.</summary>
    ToggleOnPulse,
}

/// <summary>Why a mechanism activation or direct operation was refused.</summary>
public enum MechanismStop
{
    None,

    /// <summary>Mechanism does not exist or is still hidden (never leaks secret existence).</summary>
    NotFound,

    /// <summary>Trigger is a latch that is already latched on.</summary>
    AlreadyLatched,

    /// <summary>Timed trigger is already active and configured not to refresh.</summary>
    AlreadyActive,

    /// <summary>Game-supplied hold predicate refused the action.</summary>
    Locked,

    /// <summary>Target cannot be operated directly without its linked trigger.</summary>
    NotDirectlyUsable,
}

/// <summary>Definition of a lever, switch, pressure plate, or secret catch.</summary>
/// <param name="Id">Unique trigger id.</param>
/// <param name="Mode">Toggle, latch, or timed reset.</param>
/// <param name="ResetAfter">Duration in seconds before a <see cref="TriggerMode.TimedReset"/> trigger returns to off.</param>
/// <param name="Hidden">Whether this trigger is concealed until <see cref="Mechanisms.Discover"/> is called.</param>
/// <param name="StartsOn">Initial active state.</param>
/// <param name="RefreshOnRetrigger">For <see cref="TriggerMode.TimedReset"/>, whether re-activating while on resets the timer.</param>
public sealed record MechanismTriggerSpec(
    string Id,
    TriggerMode Mode = TriggerMode.Toggle,
    float ResetAfter = 0f,
    bool Hidden = false,
    bool StartsOn = false,
    bool RefreshOnRetrigger = true)
{
    /// <summary>Optional hold predicate given current <c>On</c> state; returns refusal sentence or null.</summary>
    public Func<bool, string?>? Holds { get; init; }

    /// <summary>Optional callback invoked whenever <c>On</c> changes (and on restore).</summary>
    public Action<bool>? OnChanged { get; init; }
}

/// <summary>Definition of a gate, moving wall, or hidden door driven by <see cref="Mechanisms"/>.</summary>
/// <param name="Id">Unique target id.</param>
/// <param name="Kind">Gate, moving wall, or hidden door.</param>
/// <param name="Logic">How linked triggers combine to open this target.</param>
/// <param name="TravelSeconds">Seconds to travel between shut (0) and open (1). 0 moves instantaneously.</param>
/// <param name="Hidden">Whether this target is concealed until <see cref="Mechanisms.Discover"/> is called (or opened when <paramref name="RevealWhenOpened"/> is true).</param>
/// <param name="DirectUse">Whether the target can be opened directly by hand once discovered (e.g. a pushable hidden door).</param>
/// <param name="StartsOpen">Initial open state.</param>
/// <param name="PassableAt">Progress threshold in (0, 1] at which the blocked way opens for navigation and barriers (default 0.5).</param>
/// <param name="RevealWhenOpened">When true, opening a hidden target via a linked trigger also marks it discovered.</param>
public sealed record MechanismTargetSpec(
    string Id,
    TargetKind Kind = TargetKind.Gate,
    LinkLogic Logic = LinkLogic.Any,
    float TravelSeconds = 0f,
    bool Hidden = false,
    bool DirectUse = false,
    bool StartsOpen = false,
    float PassableAt = 0.5f,
    bool RevealWhenOpened = true)
{
    /// <summary>Optional doorway/wall box published to <see cref="ClosedWays"/> while blocking.</summary>
    public Door? Way { get; init; }

    /// <summary>Optional <see cref="Openable"/> driven in sync with this target's desired open state.</summary>
    public Openable? Door { get; init; }

    /// <summary>Optional hold predicate for direct operation given current desired-open state; returns refusal sentence or null.</summary>
    public Func<bool, string?>? Holds { get; init; }

    /// <summary>Optional callback invoked whenever desired open state changes (and on restore).</summary>
    public Action<bool>? OnOpenChanged { get; init; }

    /// <summary>Optional callback invoked whenever travel progress changes.</summary>
    public Action<float>? OnProgressChanged { get; init; }
}

/// <summary>Saved state of one mechanism trigger.</summary>
public sealed record MechanismTriggerState(
    string Id,
    bool On,
    bool Discovered,
    float RemainingSeconds = 0f);

/// <summary>Saved state of one mechanism target.</summary>
public sealed record MechanismTargetState(
    string Id,
    bool DesiredOpen,
    float Progress,
    bool Discovered);

/// <summary>Saved state of all triggers and targets in a <see cref="Mechanisms"/> owner.</summary>
public sealed record MechanismsState(
    IReadOnlyList<MechanismTriggerState> Triggers,
    IReadOnlyList<MechanismTargetState> Targets);

/// <summary>Outcome of activating a trigger or operating a target.</summary>
public readonly record struct MechanismResult(bool Changed, MechanismStop Stop, string? Said = null);

/// <summary>
/// Dungeon and ruin mechanisms: links triggers (levers, switches, secret catches) to targets (gates, moving walls,
/// hidden doors) with toggle/latch/timed-reset behaviour, secret discovery gating that never leaks before discovery,
/// single-owner blocked-way publication into <see cref="ClosedWays"/>, and plain-value save/restore.
/// <para>Authored puzzles and visual effects stay in the game. <see cref="Step"/> allocates nothing.</para>
/// </summary>
public sealed class Mechanisms(ClosedWays? ways = null)
{
    private readonly List<TriggerEntry> triggers = [];
    private readonly Dictionary<string, TriggerEntry> triggersById = new(StringComparer.Ordinal);
    private readonly List<TargetEntry> targets = [];
    private readonly Dictionary<string, TargetEntry> targetsById = new(StringComparer.Ordinal);

    private sealed class TriggerEntry(MechanismTriggerSpec spec)
    {
        internal MechanismTriggerSpec Spec => spec;
        internal bool On = spec.StartsOn;
        internal bool Discovered = !spec.Hidden;
        internal float Remaining = spec.StartsOn && spec.Mode == TriggerMode.TimedReset ? spec.ResetAfter : 0f;
        internal readonly List<TargetEntry> Linked = [];

        internal bool IsVisible => !spec.Hidden || Discovered;
    }

    private sealed class TargetEntry(MechanismTargetSpec spec)
    {
        internal MechanismTargetSpec Spec => spec;
        internal bool DesiredOpen = spec.StartsOpen;
        internal float Progress = spec.StartsOpen ? 1f : 0f;
        internal bool Discovered = !spec.Hidden;
        internal bool PublishedShut;
        internal bool HasPublishedWay;
        internal readonly List<TriggerEntry> Sources = [];

        internal bool IsVisible => !spec.Hidden || Discovered;
        internal bool IsBlocking => Progress < spec.PassableAt;
    }

    /// <summary>Adds a trigger (lever, switch, secret catch).</summary>
    public void AddTrigger(MechanismTriggerSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Id);
        if (spec.Mode == TriggerMode.TimedReset && (!float.IsFinite(spec.ResetAfter) || spec.ResetAfter <= 0f))
            throw new ArgumentOutOfRangeException(nameof(spec), "TimedReset triggers require a positive finite ResetAfter.");
        if (triggersById.ContainsKey(spec.Id) || targetsById.ContainsKey(spec.Id))
            throw new ArgumentException($"Mechanism id '{spec.Id}' is already registered.", nameof(spec));

        TriggerEntry entry = new(spec);
        triggers.Add(entry);
        triggersById.Add(spec.Id, entry);
    }

    /// <summary>Adds a target (gate, moving wall, hidden door) and publishes its initial blocked way if configured.</summary>
    public void AddTarget(MechanismTargetSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Id);
        if (!float.IsFinite(spec.TravelSeconds) || spec.TravelSeconds < 0f)
            throw new ArgumentOutOfRangeException(nameof(spec), "TravelSeconds must be finite and non-negative.");
        if (!float.IsFinite(spec.PassableAt) || spec.PassableAt <= 0f || spec.PassableAt > 1f)
            throw new ArgumentOutOfRangeException(nameof(spec), "PassableAt must be in (0, 1].");
        if (triggersById.ContainsKey(spec.Id) || targetsById.ContainsKey(spec.Id))
            throw new ArgumentException($"Mechanism id '{spec.Id}' is already registered.", nameof(spec));

        TargetEntry entry = new(spec);
        targets.Add(entry);
        targetsById.Add(spec.Id, entry);
        PublishWay(entry);
        SyncDoor(entry);
    }

    /// <summary>Links a registered trigger to a registered target and reconciles the target's state.</summary>
    public void Link(string triggerId, string targetId)
    {
        if (!triggersById.TryGetValue(triggerId, out TriggerEntry? trigger))
            throw new KeyNotFoundException($"Trigger '{triggerId}' is not registered.");
        if (!targetsById.TryGetValue(targetId, out TargetEntry? target))
            throw new KeyNotFoundException($"Target '{targetId}' is not registered.");

        if (!trigger.Linked.Contains(target)) trigger.Linked.Add(target);
        if (!target.Sources.Contains(trigger)) target.Sources.Add(trigger);

        if (target.Spec.Logic is LinkLogic.Any or LinkLogic.All)
            EvaluateTarget(target);
    }

    /// <summary>
    /// Marks a hidden trigger or hidden target as discovered. Returns true if it was newly revealed;
    /// false if unknown or already visible.
    /// </summary>
    public bool Discover(string id)
    {
        if (triggersById.TryGetValue(id, out TriggerEntry? trigger))
        {
            if (trigger.Discovered) return false;
            trigger.Discovered = true;
            return true;
        }
        if (targetsById.TryGetValue(id, out TargetEntry? target))
        {
            if (target.Discovered) return false;
            target.Discovered = true;
            return true;
        }
        return false;
    }

    /// <summary>Whether <paramref name="id"/> is registered and currently visible (not hidden or already discovered).</summary>
    public bool IsVisible(string id)
    {
        if (triggersById.TryGetValue(id, out TriggerEntry? trigger)) return trigger.IsVisible;
        if (targetsById.TryGetValue(id, out TargetEntry? target)) return target.IsVisible;
        return false;
    }

    /// <summary>Whether a trigger or target has been discovered (always true for non-hidden ones, false for unknown).</summary>
    public bool IsDiscovered(string id) => IsVisible(id);

    /// <summary>Whether a trigger is currently on (false when unknown).</summary>
    public bool IsTriggerOn(string triggerId) => triggersById.TryGetValue(triggerId, out TriggerEntry? entry) && entry.On;

    /// <summary>Remaining seconds on a timed-reset trigger, or 0.</summary>
    public float TriggerRemaining(string triggerId) => triggersById.TryGetValue(triggerId, out TriggerEntry? entry) ? entry.Remaining : 0f;

    /// <summary>Current travel progress of a target from 0 (shut) to 1 (open).</summary>
    public float TargetProgress(string targetId) => targetsById.TryGetValue(targetId, out TargetEntry? entry) ? entry.Progress : 0f;

    /// <summary>Whether a target is commanded open.</summary>
    public bool IsTargetDesiredOpen(string targetId) => targetsById.TryGetValue(targetId, out TargetEntry? entry) && entry.DesiredOpen;

    /// <summary>Whether a target has reached fully open.</summary>
    public bool IsTargetOpen(string targetId) => targetsById.TryGetValue(targetId, out TargetEntry? entry) && entry.Progress >= 1f - 1e-4f;

    /// <summary>Whether a target currently blocks passage / navigation.</summary>
    public bool IsTargetBlocking(string targetId) => targetsById.TryGetValue(targetId, out TargetEntry? entry) && entry.IsBlocking;

    /// <summary>
    /// Activates a trigger (lever, switch, secret catch).
    /// Hidden triggers that have not been discovered return <see cref="MechanismStop.NotFound"/> without leaking existence.
    /// </summary>
    public MechanismResult Activate(string triggerId)
    {
        if (!triggersById.TryGetValue(triggerId, out TriggerEntry? trigger) || !trigger.IsVisible)
            return new(false, MechanismStop.NotFound);

        if (trigger.Spec.Holds?.Invoke(trigger.On) is string held)
            return new(false, MechanismStop.Locked, held);

        switch (trigger.Spec.Mode)
        {
            case TriggerMode.Toggle:
                trigger.On = !trigger.On;
                trigger.Remaining = 0f;
                NotifyTrigger(trigger, pulsed: true);
                return new(true, MechanismStop.None);

            case TriggerMode.Latch:
                if (trigger.On) return new(false, MechanismStop.AlreadyLatched);
                trigger.On = true;
                trigger.Remaining = 0f;
                NotifyTrigger(trigger, pulsed: true);
                return new(true, MechanismStop.None);

            case TriggerMode.TimedReset:
                if (trigger.On && !trigger.Spec.RefreshOnRetrigger)
                    return new(false, MechanismStop.AlreadyActive);
                trigger.On = true;
                trigger.Remaining = trigger.Spec.ResetAfter;
                NotifyTrigger(trigger, pulsed: true);
                return new(true, MechanismStop.None);

            default:
                return new(false, MechanismStop.NotFound);
        }
    }

    /// <summary>
    /// Directly operates a target (e.g. pushing open a discovered hidden door).
    /// Hidden targets that have not been discovered return <see cref="MechanismStop.NotFound"/> without leaking existence.
    /// </summary>
    public MechanismResult OperateTarget(string targetId)
    {
        if (!targetsById.TryGetValue(targetId, out TargetEntry? target) || !target.IsVisible)
            return new(false, MechanismStop.NotFound);

        if (!target.Spec.DirectUse)
            return new(false, MechanismStop.NotDirectlyUsable);

        if (target.Spec.Holds?.Invoke(target.DesiredOpen) is string held)
            return new(false, MechanismStop.Locked, held);

        SetTargetDesired(target, !target.DesiredOpen);
        return new(true, MechanismStop.None);
    }

    /// <summary>Explicitly resets a trigger to off (useful for resetting a latched trigger).</summary>
    public void ResetTrigger(string triggerId)
    {
        if (!triggersById.TryGetValue(triggerId, out TriggerEntry? trigger)) return;
        bool wasOn = trigger.On;
        trigger.On = false;
        trigger.Remaining = 0f;
        if (wasOn) NotifyTrigger(trigger, pulsed: false);
    }

    /// <summary>Explicitly sets a target's desired open state (and optionally snaps progress immediately).</summary>
    public void SetTargetOpen(string targetId, bool open, bool immediate = false)
    {
        if (!targetsById.TryGetValue(targetId, out TargetEntry? target)) return;
        SetTargetDesired(target, open);
        if (immediate)
        {
            float snap = open ? 1f : 0f;
            if (target.Progress != snap)
            {
                target.Progress = snap;
                target.Spec.OnProgressChanged?.Invoke(target.Progress);
                PublishWay(target);
            }
        }
    }

    /// <summary>
    /// Advances timed-reset triggers and moving walls/gates. Sub-steps up to each timed-reset expiry so targets
    /// finish traveling in their prior direction up to the expiry instant before reversing for the remainder.
    /// Zero heap allocations.
    /// </summary>
    public void Step(float seconds)
    {
        if (seconds <= 0f || !float.IsFinite(seconds)) return;

        float remaining = seconds;
        while (remaining > 0f)
        {
            float slice = remaining;
            bool hasExpiry = false;
            for (int i = 0; i < triggers.Count; i++)
            {
                TriggerEntry trigger = triggers[i];
                if (!trigger.On || trigger.Spec.Mode != TriggerMode.TimedReset) continue;
                if (trigger.Remaining <= slice)
                {
                    slice = trigger.Remaining;
                    hasExpiry = true;
                }
            }

            if (slice > 0f)
            {
                for (int i = 0; i < triggers.Count; i++)
                {
                    TriggerEntry trigger = triggers[i];
                    if (!trigger.On || trigger.Spec.Mode != TriggerMode.TimedReset) continue;
                    trigger.Remaining = MathF.Max(0f, trigger.Remaining - slice);
                }
                AdvanceTargets(slice);
                remaining -= slice;
            }

            if (hasExpiry)
            {
                bool firedAny = false;
                for (int i = 0; i < triggers.Count; i++)
                {
                    TriggerEntry trigger = triggers[i];
                    if (!trigger.On || trigger.Spec.Mode != TriggerMode.TimedReset || trigger.Remaining > 0f) continue;
                    trigger.Remaining = 0f;
                    trigger.On = false;
                    firedAny = true;
                    NotifyTrigger(trigger, pulsed: false);
                }
                if (!firedAny) break;
            }
            else
            {
                break;
            }
        }
    }

    private void AdvanceTargets(float seconds)
    {
        for (int i = 0; i < targets.Count; i++)
        {
            TargetEntry target = targets[i];
            float goal = target.DesiredOpen ? 1f : 0f;
            if (target.Progress == goal) continue;

            if (target.Spec.TravelSeconds <= 0f)
                target.Progress = goal;
            else
            {
                float step = seconds / target.Spec.TravelSeconds;
                target.Progress = goal > target.Progress
                    ? MathF.Min(goal, target.Progress + step)
                    : MathF.Max(goal, target.Progress - step);
            }

            target.Spec.OnProgressChanged?.Invoke(target.Progress);
            PublishWay(target);
        }
    }

    /// <summary>Removes all published extra ways from <see cref="ClosedWays"/> (for scene teardown).</summary>
    public void ClearWays()
    {
        if (ways is null) return;
        for (int i = 0; i < targets.Count; i++)
        {
            TargetEntry target = targets[i];
            if (target.HasPublishedWay && target.Spec.Way is Door way)
            {
                ways.RemoveExtra(way.Key);
                target.HasPublishedWay = false;
            }
        }
    }

    /// <summary>Reads deterministic plain-value state for saving.</summary>
    public MechanismsState Read()
    {
        List<MechanismTriggerState> triggerStates = new(triggers.Count);
        for (int i = 0; i < triggers.Count; i++)
        {
            TriggerEntry t = triggers[i];
            triggerStates.Add(new(t.Spec.Id, t.On, t.Discovered, t.Remaining));
        }
        triggerStates.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));

        List<MechanismTargetState> targetStates = new(targets.Count);
        for (int i = 0; i < targets.Count; i++)
        {
            TargetEntry t = targets[i];
            targetStates.Add(new(t.Spec.Id, t.DesiredOpen, t.Progress, t.Discovered));
        }
        targetStates.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));

        return new MechanismsState(triggerStates, targetStates);
    }

    /// <summary>Restores saved state for registered triggers and targets, republishing blocked ways immediately.</summary>
    public void Restore(MechanismsState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Triggers is not null)
        {
            for (int i = 0; i < state.Triggers.Count; i++)
            {
                MechanismTriggerState saved = state.Triggers[i];
                if (saved is null || !triggersById.TryGetValue(saved.Id, out TriggerEntry? trigger)) continue;
                trigger.On = saved.On;
                trigger.Discovered = !trigger.Spec.Hidden || saved.Discovered;
                trigger.Remaining = trigger.On && trigger.Spec.Mode == TriggerMode.TimedReset
                    ? Math.Clamp(saved.RemainingSeconds, 0f, trigger.Spec.ResetAfter)
                    : 0f;
                trigger.Spec.OnChanged?.Invoke(trigger.On);
            }
        }
        if (state.Targets is not null)
        {
            for (int i = 0; i < state.Targets.Count; i++)
            {
                MechanismTargetState saved = state.Targets[i];
                if (saved is null || !targetsById.TryGetValue(saved.Id, out TargetEntry? target)) continue;
                target.DesiredOpen = saved.DesiredOpen;
                target.Progress = Math.Clamp(saved.Progress, 0f, 1f);
                target.Discovered = !target.Spec.Hidden || saved.Discovered;
                target.Spec.OnOpenChanged?.Invoke(target.DesiredOpen);
                target.Spec.OnProgressChanged?.Invoke(target.Progress);
                PublishWay(target);
                SyncDoor(target);
            }
        }
    }

    internal MechanismTriggerSpec? TriggerSpecOf(string id) => triggersById.TryGetValue(id, out TriggerEntry? entry) ? entry.Spec : null;
    internal MechanismTargetSpec? TargetSpecOf(string id) => targetsById.TryGetValue(id, out TargetEntry? entry) ? entry.Spec : null;

    private void NotifyTrigger(TriggerEntry trigger, bool pulsed)
    {
        trigger.Spec.OnChanged?.Invoke(trigger.On);
        for (int i = 0; i < trigger.Linked.Count; i++)
        {
            TargetEntry target = trigger.Linked[i];
            if (target.Spec.Logic == LinkLogic.ToggleOnPulse)
            {
                if (pulsed) SetTargetDesired(target, !target.DesiredOpen);
            }
            else
            {
                EvaluateTarget(target);
            }
        }
    }

    private void EvaluateTarget(TargetEntry target)
    {
        if (target.Sources.Count == 0) return;
        bool open;
        if (target.Spec.Logic == LinkLogic.All)
        {
            open = true;
            for (int i = 0; i < target.Sources.Count; i++)
            {
                if (!target.Sources[i].On)
                {
                    open = false;
                    break;
                }
            }
        }
        else
        {
            open = false;
            for (int i = 0; i < target.Sources.Count; i++)
            {
                if (target.Sources[i].On)
                {
                    open = true;
                    break;
                }
            }
        }
        SetTargetDesired(target, open);
    }

    private void SetTargetDesired(TargetEntry target, bool open)
    {
        bool changed = target.DesiredOpen != open;
        target.DesiredOpen = open;
        if (open && target.Spec.Hidden && target.Spec.RevealWhenOpened)
            target.Discovered = true;

        if (target.Spec.TravelSeconds <= 0f)
        {
            float snap = open ? 1f : 0f;
            if (target.Progress != snap)
            {
                target.Progress = snap;
                target.Spec.OnProgressChanged?.Invoke(target.Progress);
                PublishWay(target);
            }
        }

        if (changed)
        {
            target.Spec.OnOpenChanged?.Invoke(open);
            SyncDoor(target);
        }
    }

    private void PublishWay(TargetEntry target)
    {
        if (ways is null || target.Spec.Way is not Door way) return;
        bool shut = target.IsBlocking;
        if (target.HasPublishedWay && target.PublishedShut == shut) return;
        ways.SetExtra(way with { Shut = shut });
        target.PublishedShut = shut;
        target.HasPublishedWay = true;
    }

    private static void SyncDoor(TargetEntry target)
    {
        if (target.Spec.Door is not Openable door) return;
        if (target.DesiredOpen) door.Open();
        else door.Close();
    }
}

/// <summary>
/// <see cref="IOffersUses"/> and <see cref="IShows"/> adapter binding a <see cref="Mechanisms"/> trigger to a <see cref="Things"/> entity.
/// Hidden triggers offer zero uses and show zero facts until discovered.
/// </summary>
public sealed class MechanismTriggerPart(Mechanisms mechanisms, string triggerId, Use activate, Use? deactivate = null) : IOffersUses, IShows
{
    private readonly Mechanisms mechanisms = mechanisms ?? throw new ArgumentNullException(nameof(mechanisms));
    private readonly string triggerId = triggerId ?? throw new ArgumentNullException(nameof(triggerId));

    /// <summary>Displayed fact words when off and on.</summary>
    public (string Off, string On) Looks { get; init; } = ("off", "on");

    public IReadOnlyList<Verb> Verbs { get; } = deactivate is Use other && other.Verb != activate.Verb
        ? [activate.Verb, other.Verb]
        : [activate.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        if (!mechanisms.IsVisible(triggerId)) return;
        MechanismTriggerSpec? spec = mechanisms.TriggerSpecOf(triggerId);
        if (spec is null) return;

        bool on = mechanisms.IsTriggerOn(triggerId);
        if (on && spec.Mode == TriggerMode.Latch) return;
        if (on && spec.Mode == TriggerMode.TimedReset && !spec.RefreshOnRetrigger) return;

        Use offered = on && spec.Mode == TriggerMode.Toggle ? (deactivate ?? activate) : activate;
        if (spec.Holds?.Invoke(on) is string why) offered = offered with { WhyNot = why };
        uses.Add(offered);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        MechanismResult result = mechanisms.Activate(triggerId);
        return result.Changed ? null : result.Said ?? "Nothing happens.";
    }

    public void Show(List<Fact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!mechanisms.IsVisible(triggerId)) return;
        string looks = mechanisms.IsTriggerOn(triggerId) ? Looks.On : Looks.Off;
        facts.Add(new Fact("stands", looks, looks));
    }
}

/// <summary>
/// <see cref="IOffersUses"/> and <see cref="IShows"/> adapter binding a direct-use <see cref="Mechanisms"/> target
/// (such as a pushable hidden door) to a <see cref="Things"/> entity. Never offers uses or facts while undiscovered.
/// </summary>
public sealed class MechanismTargetPart(Mechanisms mechanisms, string targetId, Use open, Use? close = null) : IOffersUses, IShows
{
    private readonly Mechanisms mechanisms = mechanisms ?? throw new ArgumentNullException(nameof(mechanisms));
    private readonly string targetId = targetId ?? throw new ArgumentNullException(nameof(targetId));

    public IReadOnlyList<Verb> Verbs { get; } = close is Use other && other.Verb != open.Verb
        ? [open.Verb, other.Verb]
        : [open.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        if (!mechanisms.IsVisible(targetId)) return;
        MechanismTargetSpec? spec = mechanisms.TargetSpecOf(targetId);
        if (spec is null || !spec.DirectUse) return;

        bool desiredOpen = mechanisms.IsTargetDesiredOpen(targetId);
        Use? offered = desiredOpen ? close : open;
        if (offered is not Use use) return;
        if (spec.Holds?.Invoke(desiredOpen) is string why) use = use with { WhyNot = why };
        uses.Add(use);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        MechanismResult result = mechanisms.OperateTarget(targetId);
        return result.Changed ? null : result.Said ?? "It will not budge.";
    }

    public void Show(List<Fact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!mechanisms.IsVisible(targetId)) return;
        string word = mechanisms.IsTargetBlocking(targetId) ? "shut" : "open";
        facts.Add(new Fact("stands", word, word));
    }
}
