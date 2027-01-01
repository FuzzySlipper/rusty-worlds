using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace RustyWorlds.Places;

/// <summary>What phase a world-keeps-moving defeat or captivity recovery is in.</summary>
public enum DefeatPhase
{
    /// <summary>No recovery is currently active.</summary>
    Idle,

    /// <summary>Advancing the world clock deterministically through captivity or unconsciousness while ongoing world systems keep moving.</summary>
    Advancing,

    /// <summary>Clock advance is complete; relocating the actor cleanly through <see cref="Crossings"/>.</summary>
    Relocating,
}

/// <summary>
/// Parameters supplied by the game when starting a world-keeps-moving defeat, captivity, or prison recovery.
/// </summary>
/// <param name="Doing">The <see cref="Passage.Doing"/> label used on <see cref="Clock"/> (for example "unconscious", "captive", or "prison").</param>
/// <param name="Duration">World time to advance on the single clock before relocation (0 skips straight to relocation).</param>
/// <param name="Destination">Target spot to relocate the actor to via <see cref="Crossings"/>.</param>
public sealed record DefeatPlan(string Doing, double Duration, Spot Destination)
{
    /// <summary>The <see cref="Trip.Why"/> passed to <see cref="Crossings"/>. Defaults to <see cref="Doing"/>.</summary>
    public string? TripWhy { get; init; }

    /// <summary>Whether the world is held while the destination ground is made ready. Defaults to true.</summary>
    public bool HoldsWorld { get; init; } = true;

    /// <summary>Optional explicit return spot if relocating into an apart place.</summary>
    public Spot? ReturnTo { get; init; }
}

/// <summary>Saveable state of an in-progress <see cref="DefeatRecovery"/>, saved alongside <see cref="ClockState"/> and the ledger.</summary>
public sealed record DefeatRecoveryState(
    DefeatPhase Phase,
    DefeatPlan Plan,
    double BeganAt,
    bool CapturedApplied,
    bool BeforeRelocateApplied,
    TripEnd? LastFailure = null);

/// <summary>Outcome of one <see cref="DefeatRecovery.Step"/> call.</summary>
/// <param name="Phase">Recovery phase after this call.</param>
/// <param name="ClockOutcome">How <see cref="Clock.Pass"/> ended if time advanced during this call.</param>
/// <param name="Elapsed">World time advanced during this call.</param>
/// <param name="RelocationEnd">Latest <see cref="TripEnd"/> from <see cref="Crossings"/> if a relocation completed or failed.</param>
public readonly record struct DefeatStep(
    DefeatPhase Phase,
    Passing? ClockOutcome = null,
    double Elapsed = 0,
    TripEnd? RelocationEnd = null)
{
    /// <summary>Whether recovery has finished and placed the actor at the destination.</summary>
    public bool Completed => Phase == DefeatPhase.Idle && RelocationEnd is { Arrived: true };
}

/// <summary>Result of an atomic <see cref="DefeatRecovery.Strip"/> container confiscation or removal.</summary>
/// <param name="Published">Whether the <see cref="ContainerEdit"/> published cleanly.</param>
/// <param name="StacksAffected">Number of fungible stacks moved or consumed.</param>
/// <param name="UniqueMoved">Number of unique items transferred into the destination container.</param>
/// <param name="DestroyedUnique">Unique item entities destroyed when no destination container was supplied (caller destroys their entities).</param>
public readonly record struct StripResult(
    bool Published,
    int StacksAffected,
    int UniqueMoved,
    IReadOnlyList<EntityId> DestroyedUnique);

/// <summary>Game hooks for <see cref="DefeatRecovery"/>: capture/stripping, pre-relocation setup, wake-up, and failure handling.</summary>
public interface IDefeatRules
{
    /// <summary>
    /// Called once when recovery begins, before the world clock advances (never repeated on retry or reload).
    /// Use this to drop loose carried items, strip/transfer items via <see cref="DefeatRecovery.Strip"/>, or record capture state.
    /// </summary>
    void OnCaptured(DefeatPlan plan, double at) { }

    /// <summary>
    /// Called once after the clock advance finishes and before <see cref="Crossings.Ask"/> requests relocation
    /// (never repeated across relocation retries or reloads).
    /// </summary>
    void OnBeforeRelocate(DefeatPlan plan, double at) { }

    /// <summary>
    /// Called once after <see cref="Crossings"/> places the actor at the destination and recovery completes.
    /// Use this to heal/wake the actor (<see cref="Harm.Heal"/>) or notify the player.
    /// </summary>
    void OnRecovered(DefeatPlan plan, in Spot landed, double at) { }

    /// <summary>
    /// Called when the relocation <see cref="Trip"/> fails (for example <see cref="TripOutcome.NoRoom"/> or <see cref="TripOutcome.Refused"/>).
    /// Recovery stays in <see cref="DefeatPhase.Relocating"/> without re-advancing time or re-running <see cref="OnCaptured"/>;
    /// call <see cref="DefeatRecovery.Step"/> to retry or <see cref="DefeatRecovery.Redirect"/> to switch destination.
    /// </summary>
    void OnRelocationFailed(DefeatPlan plan, in TripEnd end) { }
}

/// <summary>
/// Minimal, reload-safe world-keeps-moving defeat/captivity recovery coordinator over <see cref="Clock"/>, <see cref="Crossings"/>,
/// optional <see cref="RoadTravel"/>, and <see cref="ItemContainers"/>.
/// <para>1) Calls off any competing in-flight <see cref="Crossings.UnderWay"/> trip and aborts any active <see cref="RoadTravel"/> trip
/// so nothing hijacks the actor or freezes the clock.</para>
/// <para>2) Runs <see cref="IDefeatRules.OnCaptured"/> once (e.g. stripping items via <see cref="Strip"/>).</para>
/// <para>3) Advances the single <see cref="Clock"/> through <see cref="DefeatPlan.Duration"/> via <see cref="Clock.Begin"/> /
/// <see cref="Clock.Pass"/> so ongoing fires, journeys, deals, weather, and effects keep moving deterministically.</para>
/// <para>4) Relocates the actor atomically via <see cref="Crossings"/>, preserving retry and save/reload safety if the landing fails.</para>
/// </summary>
public sealed class DefeatRecovery(
    Clock clock,
    Crossings crossings,
    IDefeatRules? rules = null,
    RoadTravel? travel = null)
{
    private readonly Clock clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly Crossings crossings = crossings ?? throw new ArgumentNullException(nameof(crossings));

    private DefeatPhase phase;
    private DefeatPlan? plan;
    private double beganAt;
    private bool capturedApplied;
    private bool beforeRelocateApplied;
    private bool isAdvancing;
    private Passage? passage;
    private Trip? activeTrip;
    private TripEnd? lastFailure;
    private TripEnd? lastCompletedEnd;

    /// <summary>Current recovery phase.</summary>
    public DefeatPhase Phase => phase;

    /// <summary>Whether a defeat recovery is currently active.</summary>
    public bool IsActive => phase != DefeatPhase.Idle;

    /// <summary>
    /// True only while <see cref="Step"/> is actively advancing the captivity/unconsciousness <see cref="Clock.Pass"/>.
    /// Games can check this when configuring <see cref="PlayTime.Holds"/> so normal player-input holds do not freeze captivity time.
    /// </summary>
    public bool IsAdvancing => isAdvancing;

    /// <summary>True while recovery is active and not currently inside <see cref="Clock.Pass"/>, preventing concurrent ordinary play steps.</summary>
    public bool HoldsPlay => phase != DefeatPhase.Idle && !isAdvancing;

    /// <summary>The active recovery plan, or null when idle.</summary>
    public DefeatPlan? Plan => plan;

    /// <summary>The open clock passage while <see cref="DefeatPhase.Advancing"/>, or null.</summary>
    public Passage? Passage => passage;

    /// <summary>The most recent failed relocation outcome, or null.</summary>
    public TripEnd? LastFailure => lastFailure;

    /// <summary>
    /// Begins a world-keeps-moving defeat/captivity recovery. Calls off any competing crossing or road trip,
    /// invokes <see cref="IDefeatRules.OnCaptured"/> once, and opens the clock passage when <see cref="DefeatPlan.Duration"/> &gt; 0.
    /// </summary>
    public void Begin(DefeatPlan recoveryPlan)
    {
        ValidatePlan(recoveryPlan);
        if (phase != DefeatPhase.Idle)
            throw new InvalidOperationException("A defeat recovery is already active.");

        // Ensure competing trips neither freeze the clock nor hijack the actor later.
        crossings.CallOff(recoveryPlan.Doing);
        travel?.Abort(recoveryPlan.Doing);

        plan = recoveryPlan;
        beganAt = clock.Now;
        capturedApplied = false;
        beforeRelocateApplied = false;
        lastFailure = null;
        lastCompletedEnd = null;
        activeTrip = null;
        passage = null;

        capturedApplied = true;
        rules?.OnCaptured(recoveryPlan, clock.Now);

        if (recoveryPlan.Duration > 0)
        {
            passage = clock.Begin(recoveryPlan.Doing, recoveryPlan.Duration);
            phase = DefeatPhase.Advancing;
        }
        else
        {
            phase = DefeatPhase.Relocating;
        }
    }

    /// <summary>
    /// Advances the active recovery by up to <paramref name="piece"/> units of world time (default: all remaining duration)
    /// during <see cref="DefeatPhase.Advancing"/>, and requests relocation through <see cref="Crossings"/> once in
    /// <see cref="DefeatPhase.Relocating"/>. When a relocation completes via <see cref="Crossings.Step"/>, the next
    /// <see cref="Step"/> surfaces that arrival once with <see cref="DefeatStep.Completed"/> = true. Zero allocations when idle.
    /// </summary>
    public DefeatStep Step(double piece = double.PositiveInfinity)
    {
        if (phase == DefeatPhase.Idle)
        {
            if (lastCompletedEnd is TripEnd arrived)
            {
                lastCompletedEnd = null;
                return new DefeatStep(DefeatPhase.Idle, RelocationEnd: arrived);
            }
            return default;
        }
        if (!(piece >= 0)) throw new ArgumentOutOfRangeException(nameof(piece), $"Piece must be non-negative, not {piece}.");

        if (phase == DefeatPhase.Advancing)
        {
            if (passage is null || !IsPassageActive(clock.Passage, passage))
            {
                passage = null;
                phase = DefeatPhase.Relocating;
            }
            else
            {
                double before = clock.Now;
                Passing outcome;
                isAdvancing = true;
                try
                {
                    outcome = clock.Pass(piece);
                }
                finally
                {
                    isAdvancing = false;
                }
                double elapsed = clock.Now - before;
                if (IsPassageActive(clock.Passage, passage))
                    return new DefeatStep(DefeatPhase.Advancing, outcome, elapsed);

                passage = null;
                phase = DefeatPhase.Relocating;
                AskRelocation();
                return new DefeatStep(phase, outcome, elapsed, TakeCompletedOrFailure());
            }
        }

        if (phase == DefeatPhase.Relocating)
        {
            if (activeTrip is null) AskRelocation();
            return new DefeatStep(phase, RelocationEnd: TakeCompletedOrFailure());
        }

        return new DefeatStep(phase);
    }

    /// <summary>
    /// Changes the relocation destination (for example to a fallback safe spot after <see cref="TripOutcome.NoRoom"/> or
    /// <see cref="TripOutcome.NeverReady"/>) without re-advancing time or re-running <see cref="IDefeatRules.OnCaptured"/>.
    /// </summary>
    public void Redirect(Spot destination, Spot? returnTo = null)
    {
        if (phase == DefeatPhase.Idle || plan is null)
            throw new InvalidOperationException("No defeat recovery is active.");
        if (string.IsNullOrWhiteSpace(destination.Place))
            throw new ArgumentException("Destination spot must name a place.", nameof(destination));

        plan = plan with { Destination = destination, ReturnTo = returnTo };
        lastFailure = null;
        if (activeTrip is not null && crossings.UnderWay == activeTrip)
        {
            activeTrip = null;
            crossings.CallOff("redirected");
        }
    }

    /// <summary>Cancels an active recovery cleanly, giving up any open clock passage or in-flight relocation trip.</summary>
    public bool Cancel(string why = "cancelled")
    {
        if (phase == DefeatPhase.Idle) return false;
        Passage? open = passage;
        Trip? trip = activeTrip;
        Clear();
        lastCompletedEnd = null;
        open?.GiveUp();
        if (trip is not null && crossings.UnderWay == trip) crossings.CallOff(why);
        return true;
    }

    /// <summary>Reads active recovery state for saving alongside <see cref="ClockState"/>, or null when idle.</summary>
    public DefeatRecoveryState? Read()
    {
        if (isAdvancing) throw new InvalidOperationException("Cannot save while defeat recovery is mid-pass.");
        if (phase == DefeatPhase.Idle || plan is null) return null;
        return new DefeatRecoveryState(phase, plan, beganAt, capturedApplied, beforeRelocateApplied, lastFailure);
    }

    /// <summary>Restores a saved recovery state alongside a restored <see cref="Clock"/> without re-running capture or double-charging time.</summary>
    public void Restore(DefeatRecoveryState? saved)
    {
        if (phase != DefeatPhase.Idle)
            throw new InvalidOperationException("A defeat recovery is already active. Restore into a fresh DefeatRecovery.");
        if (saved is null || saved.Phase == DefeatPhase.Idle) return;
        ValidatePlan(saved.Plan);

        plan = saved.Plan;
        beganAt = saved.BeganAt;
        capturedApplied = saved.CapturedApplied;
        beforeRelocateApplied = saved.BeforeRelocateApplied;
        lastFailure = saved.LastFailure;
        lastCompletedEnd = null;
        activeTrip = null;

        if (saved.Phase == DefeatPhase.Advancing)
        {
            if (FindPassage(clock.Passage, saved.Plan.Doing) is Passage existing)
            {
                passage = existing;
                phase = DefeatPhase.Advancing;
            }
            else
            {
                passage = null;
                phase = DefeatPhase.Relocating;
            }
        }
        else
        {
            passage = null;
            phase = DefeatPhase.Relocating;
        }
    }

    /// <summary>
    /// Atomically strips matching stacks and unique items from <paramref name="from"/> — transferring them into
    /// <paramref name="to"/> (such as a captor's chest or confiscation locker) or consuming/destroying them when
    /// <paramref name="to"/> is null. Respects <see cref="Container.LetsGo(InventoryStack)"/> and
    /// <see cref="Container.LetsGo(UniqueInventoryItem)"/> so protected/quest items stay untouched,
    /// cleanly unequips worn items selected for removal inside the same atomic edit, and records <paramref name="cause"/>
    /// in <see cref="ItemContainers.Histories"/>.
    /// </summary>
    public static StripResult Strip(
        ItemContainers containers,
        Container from,
        Container? to = null,
        Func<InventoryStack, bool>? takeStack = null,
        Func<UniqueInventoryItem, bool>? takeUnique = null,
        Cause? cause = null)
    {
        ArgumentNullException.ThrowIfNull(containers);
        ArgumentNullException.ThrowIfNull(from);

        ContainerContents snapshot = containers.Read(from);
        using ContainerEdit edit = containers.Edit(cause);
        int stacksAffected = 0;
        int uniqueMoved = 0;
        List<EntityId>? destroyed = null;

        foreach (InventoryStack stack in snapshot.Stacks)
        {
            if (takeStack is not null && !takeStack(stack)) continue;
            if (!from.LetsGo(stack)) continue;
            if (to is not null)
            {
                ContainerMove moved = edit.MoveStack(from, to, stack.Id, stack.Quantity, WhenFull.MoveWhatFits);
                if (moved.Moved > 0) stacksAffected++;
            }
            else
            {
                if (edit.UseStack(from, stack.Id, stack.Quantity)) stacksAffected++;
            }
        }

        foreach (ItemState state in snapshot.UniqueItems)
        {
            UniqueInventoryItem item = new(state.Entity, state.Definition.Id);
            if (takeUnique is not null && !takeUnique(item)) continue;
            if (!from.LetsGo(item)) continue;
            if (!from.WearsApart && containers.IsWorn(from.Owner, item.Entity))
                edit.Inventory.Unequip(from.Owner, item.Entity);
            if (to is not null)
            {
                ContainerMove moved = edit.MoveUnique(from, to, item.Entity, WhenFull.MoveWhatFits);
                if (moved.Moved > 0) uniqueMoved++;
            }
            else
            {
                if (edit.UseUnique(from, item.Entity))
                {
                    destroyed ??= [];
                    destroyed.Add(item.Entity);
                }
            }
        }

        bool published = edit.Publish();
        if (!published) return new StripResult(false, 0, 0, []);
        return new StripResult(true, stacksAffected, uniqueMoved, destroyed is null ? [] : destroyed);
    }

    private void AskRelocation()
    {
        if (plan is null) return;
        if (!beforeRelocateApplied)
        {
            beforeRelocateApplied = true;
            rules?.OnBeforeRelocate(plan, clock.Now);
        }

        Trip? trip = null;
        trip = new Trip(plan.TripWhy ?? plan.Doing, plan.Destination)
        {
            HoldsWorld = plan.HoldsWorld,
            ReturnTo = plan.ReturnTo,
            Then = end => OnTripEnded(trip!, end),
        };
        activeTrip = trip;

        if (crossings.Ask(trip) is string refused)
        {
            activeTrip = null;
            TripEnd end = new(TripOutcome.Refused, refused);
            lastFailure = end;
            rules?.OnRelocationFailed(plan, end);
        }
    }

    private void OnTripEnded(Trip trip, TripEnd end)
    {
        if (activeTrip != trip || plan is null) return;
        activeTrip = null;
        DefeatPlan finishedPlan = plan;

        if (end.Arrived)
        {
            lastCompletedEnd = end;
            Clear();
            Spot landed = crossings.CurrentSpot ?? finishedPlan.Destination;
            rules?.OnRecovered(finishedPlan, landed, clock.Now);
            return;
        }

        lastFailure = end;
        rules?.OnRelocationFailed(finishedPlan, end);
    }

    private void Clear()
    {
        phase = DefeatPhase.Idle;
        plan = null;
        beganAt = 0;
        capturedApplied = false;
        beforeRelocateApplied = false;
        passage = null;
        activeTrip = null;
        lastFailure = null;
    }

    private TripEnd? TakeCompletedOrFailure()
    {
        if (lastCompletedEnd is TripEnd arrived)
        {
            lastCompletedEnd = null;
            return arrived;
        }
        return lastFailure;
    }

    private static bool IsPassageActive(Passage? top, Passage target)
    {
        for (Passage? cur = top; cur is not null; cur = cur.Within)
            if (cur == target) return true;
        return false;
    }

    private static Passage? FindPassage(Passage? top, string doing)
    {
        for (Passage? cur = top; cur is not null; cur = cur.Within)
            if (cur.Doing == doing) return cur;
        return null;
    }

    private static void ValidatePlan(DefeatPlan recoveryPlan)
    {
        ArgumentNullException.ThrowIfNull(recoveryPlan);
        ArgumentException.ThrowIfNullOrWhiteSpace(recoveryPlan.Doing, nameof(recoveryPlan));
        if (!double.IsFinite(recoveryPlan.Duration) || recoveryPlan.Duration < 0)
            throw new ArgumentOutOfRangeException(nameof(recoveryPlan), $"Defeat recovery duration must be finite and non-negative, not {recoveryPlan.Duration}.");
        if (string.IsNullOrWhiteSpace(recoveryPlan.Destination.Place))
            throw new ArgumentException("Defeat recovery destination must name a place.", nameof(recoveryPlan));
    }
}
