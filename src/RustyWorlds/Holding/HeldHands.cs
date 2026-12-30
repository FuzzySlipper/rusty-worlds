using RustyWorlds.Actors;

namespace RustyWorlds.Holding;

/// <summary>
/// Owns the transition between requested, shown and ready items across both hands (<see cref="Hands.Right"/> and <see cref="Hands.Left"/>)
/// on the real <see cref="Doing"/> timeline. It never starts, cancels or pays for a deed, and never shortens a <see cref="Doing"/> recovery:
/// games keep combat timing in <see cref="Doing"/> and <see cref="Strikes"/>, queue early inputs in <see cref="Pressing.Presses"/>, and
/// own item identities, grips, clips, ammunition and staged work.
/// </summary>
/// <remarks>
/// Call <see cref="Step"/> before <see cref="Strikes.Step"/> (or inside a <see cref="Doing.Step(float)"/> loop) so active action phases
/// from <see cref="Doing"/> bound lowering and work availability identically in short steps and long steps spanning multiple phases.
/// <see cref="Sample"/> is strictly side-effect free and safe to skip when hidden or call repeatedly at zero step.
/// </remarks>
public sealed class HeldHands
{
    private const float Tiny = 1e-6f;

    private sealed class Slot(Hands hand)
    {
        internal Hands Hand { get; } = hand;
        internal string? Requested;
        internal string? Shown;
        internal HeldPhase Phase = HeldPhase.Ready;
        internal float Lowered;
        internal float RegripLeft;
        internal float RegripTotal;
        internal bool Stowed;
        internal Hands WorkNeeds;
        internal float WorkDelay;
        internal float WorkRegrip;
        internal bool WorkInterrupted;
    }

    private readonly Func<string?, HeldItemSpec> specOf;
    private readonly Slot right = new(Hands.Right);
    private readonly Slot left = new(Hands.Left);
    private bool lastDown;

    /// <summary>Creates held-hand state using the game's item specifications (<c>null</c> asks for the empty-hand spec).</summary>
    public HeldHands(Func<string?, HeldItemSpec>? specOf = null) =>
        this.specOf = specOf ?? (static item => item is null ? HeldItemSpec.Empty : new HeldItemSpec());

    /// <summary>
    /// Optional game override returning how many seconds a hand must wait before lowering may begin given its live
    /// <see cref="HandState"/> and shown item's <see cref="HeldItemSpec"/>, or <c>null</c> to use <see cref="HeldItemSpec.SwitchWhen"/>.
    /// </summary>
    public Func<Hands, HandState, HeldItemSpec, float?>? HoldOverride { get; init; }

    /// <summary>
    /// Whether either hand is actively lowering, raising or regripping (and the actor is not down). Wire this into
    /// <see cref="Time.PlayTime"/> beside <see cref="Doing.IsActing"/> so a waiting world finishes a swap instead of hanging half lowered.
    /// </summary>
    public bool IsChanging => !lastDown && (SlotIsChanging(right, yielded: false) || SlotIsChanging(left, IsLeftReservedByRight() && LeftHasProp()));

    /// <summary>Whether either hand currently has active non-combat work (such as a reload or multi-stage use).</summary>
    public bool IsWorking => right.WorkNeeds != Hands.None || left.WorkNeeds != Hands.None;

    /// <summary>What item is currently requested in <paramref name="hand"/> (null for empty hand).</summary>
    public string? RequestedOf(Hands hand) => SlotFor(hand).Requested;

    /// <summary>What item is currently shown in <paramref name="hand"/> (null for empty hand).</summary>
    public string? ShownOf(Hands hand) => SlotFor(hand).Shown;

    /// <summary>What item is ready to use in <paramref name="hand"/>, or null while transitioning, stowed, yielded or empty.</summary>
    public string? ReadyOf(Hands hand)
    {
        Slot slot = SlotFor(hand);
        return IsSlotReady(slot) ? slot.Shown : null;
    }

    /// <summary>Requests <paramref name="item"/> (null for empty hand) in <paramref name="hand"/>, transitioning cleanly via lower, swap and raise.</summary>
    /// <returns>True when this request interrupted active work on either hand.</returns>
    public bool Select(Hands hand, string? item)
    {
        Slot slot = SlotFor(hand);
        bool wasStowed = slot.Stowed;
        bool same = string.Equals(slot.Requested, item, StringComparison.Ordinal);
        if (same && !wasStowed) return false;

        bool interrupted = false;
        if (!same && slot.WorkNeeds != Hands.None)
        {
            InterruptWork(slot);
            interrupted = true;
        }
        // Selecting a left-hand item interrupts right-hand work that requires the left hand.
        if (slot == left && item is not null && (right.WorkNeeds & Hands.Left) != 0)
        {
            InterruptWork(right);
            interrupted = true;
        }
        // Selecting a two-handed item on the right interrupts active left-hand work.
        if (slot == right && EffectiveOccupies(Hands.Right, SpecOf(item)) == Hands.Both && left.WorkNeeds != Hands.None)
        {
            InterruptWork(left);
            interrupted = true;
        }

        slot.Requested = item;
        slot.Stowed = false;
        if (string.Equals(slot.Shown, slot.Requested, StringComparison.Ordinal))
        {
            if (slot.Lowered > Tiny) slot.Phase = HeldPhase.Raising;
            else if (slot.RegripLeft > Tiny) slot.Phase = HeldPhase.Regripping;
            else slot.Phase = HeldPhase.Ready;
        }
        else
        {
            slot.RegripLeft = slot.RegripTotal = 0f;
            slot.Phase = HeldPhase.Lowering;
        }
        return interrupted;
    }

    /// <summary>Immediately puts <paramref name="item"/> ready in <paramref name="hand"/> with no draw transition (initial spawn or older saves).</summary>
    public void Equip(Hands hand, string? item)
    {
        Slot slot = SlotFor(hand);
        slot.Requested = slot.Shown = item;
        slot.Phase = HeldPhase.Ready;
        slot.Lowered = 0f;
        slot.RegripLeft = slot.RegripTotal = 0f;
        slot.Stowed = false;
        ClearWork(slot, interrupted: false);
        if (slot == right && EffectiveOccupies(Hands.Right, SpecOf(item)) == Hands.Both)
        {
            ClearWork(left, interrupted: false);
            if (left.Shown is not null)
            {
                left.Lowered = 1f;
                left.Phase = HeldPhase.Stowed;
            }
        }
    }

    /// <summary>Lowers <paramref name="hand"/> out of view while keeping its selection remembered. Interrupts any active work on that hand.</summary>
    /// <returns>True when stowing interrupted active work.</returns>
    public bool Stow(Hands hand)
    {
        Slot slot = SlotFor(hand);
        bool interrupted = false;
        if (slot.WorkNeeds != Hands.None)
        {
            InterruptWork(slot);
            interrupted = true;
        }
        if (slot.Stowed) return interrupted;
        slot.Stowed = true;
        slot.RegripLeft = slot.RegripTotal = 0f;
        slot.Phase = slot.Lowered >= 1f - Tiny ? HeldPhase.Stowed : HeldPhase.Lowering;
        return interrupted;
    }

    /// <summary>Raises a previously stowed <paramref name="hand"/> back into view.</summary>
    public void Draw(Hands hand)
    {
        Slot slot = SlotFor(hand);
        if (!slot.Stowed) return;
        slot.Stowed = false;
        if (string.Equals(slot.Shown, slot.Requested, StringComparison.Ordinal))
            slot.Phase = slot.Lowered > Tiny ? HeldPhase.Raising : HeldPhase.Ready;
        else
            slot.Phase = HeldPhase.Lowering;
    }

    /// <summary>Requests a grip change on <paramref name="hand"/> without lowering the item (<c>null</c> uses the requested item's <see cref="HeldItemSpec.RegripSeconds"/>).</summary>
    public void ChangeGrip(Hands hand, float? seconds = null)
    {
        Slot slot = SlotFor(hand);
        float duration = seconds ?? SpecOf(slot.Requested).RegripSeconds;
        if (duration <= Tiny) return;
        slot.RegripLeft = slot.RegripTotal = duration;
        if (slot.Phase == HeldPhase.Ready && !slot.Stowed) slot.Phase = HeldPhase.Regripping;
    }

    /// <summary>
    /// Begins or queues non-combat work (such as reloading or priming) on <paramref name="hand"/>. May be called during a draw or
    /// <see cref="Doing"/> recovery; <see cref="HandStep.WorkAvailable"/> only flows after <paramref name="delaySeconds"/>, all
    /// <paramref name="needsHands"/> being free in <see cref="Doing"/>, any off-hand yield, draw completion and <paramref name="regripSeconds"/>.
    /// </summary>
    public void BeginWork(Hands hand, Hands needsHands = Hands.None, float regripSeconds = 0f, float delaySeconds = 0f)
    {
        Slot slot = SlotFor(hand);
        Hands required = needsHands == Hands.None ? slot.Hand : needsHands | slot.Hand;
        if (slot == right && (required & Hands.Left) != 0 && left.WorkNeeds != Hands.None)
            InterruptWork(left);
        else if (slot == left && (required & Hands.Right) != 0 && right.WorkNeeds != Hands.None)
            InterruptWork(right);

        slot.WorkNeeds = required;
        slot.WorkDelay = MathF.Max(0f, delaySeconds);
        slot.WorkRegrip = MathF.Max(0f, regripSeconds);
        slot.WorkInterrupted = false;
    }

    /// <summary>Cleanly ends or pauses active work on <paramref name="hand"/> without marking it interrupted.</summary>
    public void EndWork(Hands hand)
    {
        Slot slot = SlotFor(hand);
        bool hadWork = slot.WorkNeeds != Hands.None;
        ClearWork(slot, interrupted: false);
        if (hadWork && slot.Phase == HeldPhase.Regripping && slot.Lowered <= Tiny && !slot.Stowed)
        {
            slot.RegripLeft = slot.RegripTotal = 0f;
            slot.Phase = HeldPhase.Ready;
        }
    }

    /// <summary>
    /// Whether <paramref name="hand"/> is ready to begin a deed requiring <paramref name="needsHands"/> (defaults to the hand itself).
    /// Carrying and doing are checked separately: a right-hand pistol stays actionable during a left ward (<c>needsHands: Hands.Right</c>),
    /// while a rifle shot (<c>needsHands: Hands.Both</c>) waits for both hands to be free in <paramref name="doing"/> and never shortens
    /// <see cref="Doing"/> recovery.
    /// </summary>
    public bool CanAct(Hands hand, Doing? doing = null, Hands needsHands = Hands.None)
    {
        Slot slot = SlotFor(hand);
        if (!IsSlotReady(slot)) return false;
        Hands required = needsHands == Hands.None ? slot.Hand : needsHands;
        // If the action needs the left hand while the left hand is actively carrying/changing an item of its own, it isn't free unless it's the left hand acting.
        if (slot == right && (required & Hands.Left) != 0 && !IsLeftAvailableForRight(doing)) return false;
        // If the right hand carries a true Both item, the left hand cannot start a separate deed.
        if (slot == left && IsLeftYielded()) return false;
        return doing is null || doing.IsFree(required);
    }

    /// <summary>
    /// Advances both hands by <paramref name="seconds"/>, reading <paramref name="doing"/> before <see cref="Strikes.Step"/>.
    /// Returns leftover ready seconds (<see cref="HandStep.Available"/>) and work seconds (<see cref="HandStep.WorkAvailable"/>).
    /// </summary>
    public HeldStep Step(float seconds, Doing? doing = null)
    {
        if (seconds < 0f || float.IsNaN(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Step seconds must be non-negative.");
        if (seconds == 0f) return default;

        bool isDown = doing is not null && doing.Of(Hands.Right).Is == DoingIs.Down;
        lastDown = isDown;
        if (isDown)
        {
            bool rInt = InterruptIfWorking(right);
            bool lInt = InterruptIfWorking(left);
            return new(new(0f, 0f, false, null, null, rInt, false), new(0f, 0f, false, null, null, lInt, false));
        }

        bool leftReserved = IsLeftReservedByRight();
        bool leftHasProp = LeftHasProp();
        bool leftYieldsProp = leftReserved && leftHasProp;
        bool rightShowsBoth = !right.Stowed && EffectiveOccupies(Hands.Right, SpecOf(right.Shown)) == Hands.Both;
        bool rightWantsBoth = !right.Stowed && EffectiveOccupies(Hands.Right, SpecOf(right.Requested)) == Hands.Both;
        bool rightNeedsLeftForWork = (right.WorkNeeds & Hands.Left) != 0;

        HandStep rStep, lStep;
        if (rightShowsBoth && !rightWantsBoth && !rightNeedsLeftForWork)
        {
            // Leaving a two-handed carry: step Right first to find the exact moment Right swaps off the 2H item, then let Left raise with the remainder.
            rStep = StepSlot(right, seconds, doing, yielded: false, supportWait: 0f, out float releasedAt);
            bool leftStillYieldsProp = IsLeftReservedByRight() && LeftHasProp();
            if (leftStillYieldsProp)
                lStep = StepSlot(left, seconds, doing, yielded: true, supportWait: 0f, out _);
            else if (LeftHasProp())
                lStep = StepSlot(left, seconds, doing, yielded: false, supportWait: releasedAt, out _);
            else
                lStep = StepSlot(left, seconds, doing, yielded: false, supportWait: 0f, out _);
        }
        else if (leftYieldsProp)
        {
            // Entering or holding a two-handed carry / two-handed work with an off-hand prop: step Left first so Right knows exactly when Left finishes lowering it.
            lStep = StepSlot(left, seconds, doing, yielded: true, supportWait: 0f, out float leftLoweredAt);
            rStep = StepSlot(right, seconds, doing, yielded: false, supportWait: leftLoweredAt, out _);
        }
        else
        {
            rStep = StepSlot(right, seconds, doing, yielded: false, supportWait: 0f, out _);
            lStep = StepSlot(left, seconds, doing, yielded: false, supportWait: 0f, out _);
        }

        return new(rStep, lStep);
    }

    /// <summary>Side-effect-free reading of <paramref name="hand"/> at the current moment.</summary>
    public HeldSample Sample(Hands hand, Doing? doing = null)
    {
        Slot slot = SlotFor(hand);
        bool yielded = slot == left && IsLeftYielded();
        bool ready = IsSlotReady(slot);
        float lowered = Math.Clamp(slot.Lowered, 0f, 1f);
        float eased = Ease(lowered);
        float regrip = slot.RegripTotal > Tiny ? Math.Clamp(1f - slot.RegripLeft / slot.RegripTotal, 0f, 1f) : 1f;
        bool visible = lowered < 1f - Tiny;
        Hands occupies = EffectiveOccupies(slot.Hand, SpecOf(slot.Shown));
        (SupportState support, float supportShare) = slot == right ? SampleSupport(doing) : (SupportState.Unused, 0f);
        return new(
            slot.Hand,
            slot.Requested,
            slot.Shown,
            ready ? slot.Shown : null,
            slot.Phase,
            lowered,
            eased,
            regrip,
            visible,
            slot.Shown is null,
            !slot.Stowed && !yielded && lowered <= Tiny && string.Equals(slot.Shown, slot.Requested, StringComparison.Ordinal),
            ready,
            slot.Stowed,
            yielded,
            slot.WorkNeeds != Hands.None,
            slot.WorkInterrupted,
            support,
            supportShare,
            occupies);
    }

    /// <summary>Saves only the transition state that cannot be worked out from <see cref="Doing"/> or item specs.</summary>
    public HeldHandsState State => new(SaveSlot(right), SaveSlot(left));

    /// <summary>
    /// Restores transition state from a save. When <paramref name="hasItem"/> is supplied and reports that a saved item is no longer
    /// carried, that item becomes an empty hand (<c>null</c>) and its id is returned in the list of dropped items.
    /// </summary>
    public IReadOnlyList<string> Restore(in HeldHandsState state, Func<string, bool>? hasItem = null)
    {
        List<string>? dropped = null;
        lastDown = false;
        RestoreSlot(right, state.Right, hasItem, ref dropped);
        RestoreSlot(left, state.Left, hasItem, ref dropped);
        return dropped is null ? Array.Empty<string>() : dropped;
    }

    private HandStep StepSlot(Slot slot, float seconds, Doing? doing, bool yielded, float supportWait, out float milestoneAt)
    {
        milestoneAt = 0f;
        bool wasReady = IsSlotReady(slot);
        bool interrupted = slot.WorkInterrupted;
        slot.WorkInterrupted = false;

        if (slot.WorkNeeds != Hands.None && DoingInterruptsWork(doing, slot.Hand))
        {
            InterruptWork(slot);
            interrupted = true;
        }

        float startWorkDelay = slot.WorkNeeds != Hands.None && !interrupted ? slot.WorkDelay : 0f;
        if (slot.WorkNeeds != Hands.None && !interrupted)
            slot.WorkDelay = MathF.Max(0f, slot.WorkDelay - seconds);

        float elapsed = 0f;
        bool swapped = false;
        string? from = null, to = null;
        bool wantsDown = slot.Stowed || yielded || !string.Equals(slot.Shown, slot.Requested, StringComparison.Ordinal);

        if (wantsDown)
        {
            if (slot.Lowered < 1f - Tiny)
            {
                float hold = SwitchHoldSeconds(slot, doing, yielded);
                if (hold > Tiny)
                {
                    float wait = MathF.Min(seconds - elapsed, hold);
                    elapsed += wait;
                    if (seconds - elapsed <= Tiny)
                    {
                        slot.Phase = HeldPhase.Waiting;
                        milestoneAt = float.PositiveInfinity;
                        return FinishNoWork(slot, interrupted);
                    }
                }

                float lowerTime = MathF.Max(0f, SpecOf(slot.Shown).LowerSeconds);
                if (lowerTime <= Tiny)
                {
                    slot.Lowered = 1f;
                }
                else
                {
                    float need = (1f - slot.Lowered) * lowerTime;
                    if (seconds - elapsed + Tiny < need)
                    {
                        slot.Lowered = MathF.Min(1f, slot.Lowered + (seconds - elapsed) / lowerTime);
                        slot.Phase = HeldPhase.Lowering;
                        milestoneAt = float.PositiveInfinity;
                        return FinishNoWork(slot, interrupted);
                    }
                    elapsed += need;
                    slot.Lowered = 1f;
                }
            }

            slot.Lowered = 1f;
            if (slot.Stowed || yielded)
            {
                slot.Phase = HeldPhase.Stowed;
                milestoneAt = elapsed;
                return FinishNoWork(slot, interrupted);
            }

            // Swap occurs strictly while Lowered == 1.
            from = slot.Shown;
            to = slot.Requested;
            slot.Shown = slot.Requested;
            swapped = true;
            milestoneAt = elapsed;
        }

        // Raising when not stowed, not yielded, Shown == Requested, and Lowered > 0.
        if (!slot.Stowed && !yielded && slot.Lowered > Tiny)
        {
            float waitUntil = EffectiveOccupies(slot.Hand, SpecOf(slot.Shown)) == Hands.Both || slot == left ? supportWait : 0f;
            if (slot == right && EffectiveOccupies(slot.Hand, SpecOf(slot.Shown)) == Hands.Both && doing is not null)
                waitUntil = MathF.Max(waitUntil, SingleHandSwitchHold(Hands.Left, doing, SpecOf(left.Shown)));
            if (waitUntil > elapsed + Tiny)
            {
                if (waitUntil >= seconds - Tiny)
                {
                    slot.Phase = HeldPhase.Waiting;
                    return new(0f, 0f, swapped, from, to, interrupted, false);
                }
                elapsed = waitUntil;
            }

            float raiseTime = MathF.Max(0f, SpecOf(slot.Shown).RaiseSeconds);
            if (raiseTime <= Tiny)
            {
                slot.Lowered = 0f;
            }
            else
            {
                float need = slot.Lowered * raiseTime;
                if (seconds - elapsed + Tiny < need)
                {
                    slot.Lowered = MathF.Max(0f, slot.Lowered - (seconds - elapsed) / raiseTime);
                    slot.Phase = HeldPhase.Raising;
                    return new(0f, 0f, swapped, from, to, interrupted, false);
                }
                elapsed += need;
                slot.Lowered = 0f;
            }
        }

        slot.Lowered = 0f;

        // Non-work grip change regrip (ChangeGrip).
        if (slot.WorkNeeds == Hands.None && slot.RegripLeft > Tiny)
        {
            float rem = MathF.Max(0f, seconds - elapsed);
            float take = MathF.Min(rem, slot.RegripLeft);
            slot.RegripLeft = MathF.Max(0f, slot.RegripLeft - take);
            elapsed += take;
            if (slot.RegripLeft > Tiny)
            {
                slot.Phase = HeldPhase.Regripping;
                return new(0f, 0f, swapped, from, to, interrupted, false);
            }
            slot.RegripLeft = slot.RegripTotal = 0f;
        }

        float available = MathF.Max(0f, seconds - elapsed);
        float workAvailable = 0f;

        if (slot.WorkNeeds != Hands.None && !interrupted)
        {
            float workWait = MathF.Max(elapsed, startWorkDelay);
            float doingWait = WorkDoingWaitSeconds(slot.WorkNeeds, doing);
            workWait = MathF.Max(workWait, doingWait);
            if (slot == right && (slot.WorkNeeds & Hands.Left) != 0)
                workWait = MathF.Max(workWait, supportWait);

            if (workWait >= seconds - Tiny)
            {
                slot.Phase = slot.RegripLeft > Tiny ? HeldPhase.Regripping : HeldPhase.Ready;
                workAvailable = 0f;
            }
            else
            {
                float workElapsed = workWait;
                if (slot.WorkRegrip > Tiny && slot.RegripLeft <= Tiny)
                {
                    slot.RegripLeft = slot.RegripTotal = slot.WorkRegrip;
                    slot.WorkRegrip = 0f;
                }

                if (slot.RegripLeft > Tiny)
                {
                    float workRem = MathF.Max(0f, seconds - workElapsed);
                    float take = MathF.Min(workRem, slot.RegripLeft);
                    slot.RegripLeft = MathF.Max(0f, slot.RegripLeft - take);
                    workElapsed += take;
                    if (slot.RegripLeft > Tiny)
                    {
                        slot.Phase = HeldPhase.Regripping;
                        available = 0f;
                        workAvailable = 0f;
                    }
                    else
                    {
                        slot.RegripLeft = slot.RegripTotal = 0f;
                        slot.Phase = HeldPhase.Ready;
                        workAvailable = MathF.Max(0f, seconds - workElapsed);
                        available = workAvailable;
                    }
                }
                else
                {
                    slot.Phase = HeldPhase.Ready;
                    workAvailable = MathF.Max(0f, seconds - workElapsed);
                }
            }
        }
        else
        {
            slot.Phase = HeldPhase.Ready;
            slot.WorkDelay = 0f;
        }

        bool becameReady = !wasReady && slot.Phase == HeldPhase.Ready;
        return new(available, workAvailable, swapped, from, to, interrupted, becameReady);
    }

    private static HandStep FinishNoWork(Slot slot, bool interrupted)
    {
        if (slot.WorkNeeds != Hands.None) slot.WorkDelay = MathF.Max(0f, slot.WorkDelay);
        return new(0f, 0f, false, null, null, interrupted, false);
    }

    private float SwitchHoldSeconds(Slot slot, Doing? doing, bool yielded)
    {
        if (doing is null) return 0f;
        HeldItemSpec shownSpec = SpecOf(slot.Shown);
        float hold = SingleHandSwitchHold(slot.Hand, doing, shownSpec);

        // Requesting a true Hands.Both item on the right hand also waits for any blocking deed on the left hand
        // (such as a held-ready ward or cast in progress) before lowering/swapping into the two-handed carry.
        if (slot == right && !slot.Stowed && !yielded && EffectiveOccupies(Hands.Right, SpecOf(slot.Requested)) == Hands.Both)
        {
            HeldItemSpec leftSpec = SpecOf(left.Shown);
            float leftHold = SingleHandSwitchHold(Hands.Left, doing, leftSpec);
            hold = MathF.Max(hold, leftHold);
        }
        return hold;
    }

    private float SingleHandSwitchHold(Hands hand, Doing doing, in HeldItemSpec spec)
    {
        HandState state = doing.Of(hand);
        if (HoldOverride is not null && HoldOverride(hand, state, spec) is float custom)
            return MathF.Max(0f, custom);

        if (state.Is == DoingIs.Down) return float.PositiveInfinity;
        // Flinch and stagger let an ongoing change continue.
        if (state.Is is DoingIs.Flinch or DoingIs.Stagger) return 0f;
        // A guard or non-hands-free ready spell holds the hand until released or put away.
        if (state.Is == DoingIs.Guard) return float.PositiveInfinity;
        if (state.Is == DoingIs.Keeping) return state.Until;
        if (state.Is == DoingIs.Free)
            return state.Ready is { Cast.HandsFree: false } ? float.PositiveInfinity : 0f;

        return spec.SwitchWhen switch
        {
            SwitchWhen.AfterRecovery => UntilFree(doing, hand),
            SwitchWhen.BeforeCommit => state.Is == DoingIs.Warning ? 0f : UntilContact(doing, hand),
            _ => state.Is == DoingIs.Recovery ? 0f : UntilContact(doing, hand),
        };
    }

    private static bool DoingInterruptsWork(Doing? doing, Hands hand)
    {
        if (doing is null) return false;
        DoingIs is_ = doing.Of(hand).Is;
        return is_ is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike or DoingIs.Keeping or DoingIs.Guard or DoingIs.Flinch or DoingIs.Stagger or DoingIs.Down;
    }

    private static float WorkDoingWaitSeconds(Hands needs, Doing? doing)
    {
        if (doing is null) return 0f;
        float wait = 0f;
        if ((needs & Hands.Right) != 0) wait = MathF.Max(wait, UntilFree(doing, Hands.Right));
        if ((needs & Hands.Left) != 0) wait = MathF.Max(wait, UntilFree(doing, Hands.Left));
        return wait;
    }

    private static float UntilContact(Doing doing, Hands hand)
    {
        HandState state = doing.Of(hand);
        if (state.Is is not (DoingIs.Warning or DoingIs.Committed or DoingIs.Strike)) return 0f;
        Doing.HandLane? lane = LaneOf(doing, hand);
        if (lane is not { IsActive: true }) return 0f;
        if (float.IsPositiveInfinity(lane.Times.HitsAt)) return float.PositiveInfinity;
        return MathF.Max(0f, lane.Times.HitsAt - lane.IntoTotal);
    }

    private static float UntilFree(Doing doing, Hands hand)
    {
        HandState state = doing.Of(hand);
        if (state.Is == DoingIs.Free)
            return state.Ready is { Cast.HandsFree: false } ? float.PositiveInfinity : 0f;
        if (state.Is is DoingIs.Guard or DoingIs.Down) return float.PositiveInfinity;
        if (state.Is is DoingIs.Flinch or DoingIs.Stagger) return doing.ActorUntil;
        if (state.Is == DoingIs.Keeping) return state.Until;

        Doing.HandLane? lane = LaneOf(doing, hand);
        if (lane is not { IsActive: true }) return state.Until;
        if (state.Is == DoingIs.Recovery) return lane.Until;
        float recovery = MathF.Max(lane.Opens, lane.Times.Recovery);
        if (float.IsPositiveInfinity(lane.Times.HitsAt) || float.IsPositiveInfinity(recovery)) return float.PositiveInfinity;
        return MathF.Max(0f, lane.Times.HitsAt + recovery - lane.IntoTotal);
    }

    internal static Doing.HandLane? LaneOf(Doing doing, Hands hand) => hand switch
    {
        Hands.Left => doing.Primary is { IsActive: true, Takes: Hands.Both } ? doing.Primary : doing.LeftLane,
        Hands.None => doing.NoneLane,
        _ => doing.Primary,
    };

    private (SupportState State, float Share) SampleSupport(Doing? doing)
    {
        HeldItemSpec spec = SpecOf(right.Shown);
        if (!spec.UsesSupport || right.Stowed || right.Lowered >= 1f - Tiny)
            return (SupportState.Unused, 0f);
        if (left.Shown is not null && left.Lowered < 1f - Tiny)
            return (SupportState.Away, 0f);
        if (doing is null) return (SupportState.OnItem, 1f);

        HandState leftState = doing.Of(Hands.Left);
        if (leftState.Is == DoingIs.Free)
            return leftState.Ready is { Cast.HandsFree: false } ? (SupportState.Away, 0f) : (SupportState.OnItem, 1f);
        // When a left-hand deed (not a shared Both deed) is in recovery, the support hand returns smoothly along Doing's recovery.
        if (leftState.Is == DoingIs.Recovery && doing.LeftLane is { IsActive: true })
            return (SupportState.Returning, Math.Clamp(leftState.Over, 0f, 1f));
        // A Both deed uses both hands on this item already.
        if (doing.Primary is { IsActive: true, Takes: Hands.Both })
            return (SupportState.OnItem, 1f);
        return (SupportState.Away, 0f);
    }

    private bool IsLeftReservedByRight()
    {
        if (!right.Stowed && (EffectiveOccupies(Hands.Right, SpecOf(right.Shown)) == Hands.Both
            || EffectiveOccupies(Hands.Right, SpecOf(right.Requested)) == Hands.Both))
            return true;
        return (right.WorkNeeds & Hands.Left) != 0;
    }

    private bool LeftHasProp() => left.Shown is not null || left.Requested is not null;

    private bool IsLeftYielded() => IsLeftReservedByRight();

    private bool IsLeftAvailableForRight(Doing? doing)
    {
        if (left.Shown is not null && left.Lowered < 1f - Tiny) return false;
        if (left.WorkNeeds != Hands.None) return false;
        return doing is null || doing.IsFree(Hands.Left);
    }

    private bool IsSlotReady(Slot slot)
    {
        if (slot.Stowed) return false;
        if (slot == left && IsLeftYielded()) return false;
        return slot.Phase == HeldPhase.Ready
            && slot.Lowered <= Tiny
            && slot.RegripLeft <= Tiny
            && string.Equals(slot.Shown, slot.Requested, StringComparison.Ordinal);
    }

    private static bool SlotIsChanging(Slot slot, bool yielded)
    {
        if (slot.Phase is HeldPhase.Lowering or HeldPhase.Raising or HeldPhase.Regripping) return true;
        if (!yielded && !slot.Stowed && slot.Lowered > Tiny && string.Equals(slot.Shown, slot.Requested, StringComparison.Ordinal)) return true;
        if (yielded && slot.Lowered < 1f - Tiny && slot.Phase != HeldPhase.Waiting) return true;
        return false;
    }

    private static bool InterruptIfWorking(Slot slot)
    {
        if (slot.WorkNeeds == Hands.None) return slot.WorkInterrupted && ClearInterruptedFlag(slot);
        InterruptWork(slot);
        slot.WorkInterrupted = false;
        return true;
    }

    private static bool ClearInterruptedFlag(Slot slot)
    {
        slot.WorkInterrupted = false;
        return true;
    }

    private static void InterruptWork(Slot slot)
    {
        bool hadWork = slot.WorkNeeds != Hands.None;
        ClearWork(slot, interrupted: hadWork);
        if (hadWork && slot.Phase == HeldPhase.Regripping && slot.Lowered <= Tiny && !slot.Stowed)
        {
            slot.RegripLeft = slot.RegripTotal = 0f;
            slot.Phase = HeldPhase.Ready;
        }
    }

    private static void ClearWork(Slot slot, bool interrupted)
    {
        slot.WorkNeeds = Hands.None;
        slot.WorkDelay = 0f;
        slot.WorkRegrip = 0f;
        if (interrupted) slot.WorkInterrupted = true;
        else slot.WorkInterrupted = false;
    }

    private Slot SlotFor(Hands hand) => hand switch
    {
        Hands.Left => left,
        Hands.Right or Hands.Both => right,
        _ => throw new ArgumentOutOfRangeException(nameof(hand), hand, "Hand must be Right, Left or Both."),
    };

    private HeldItemSpec SpecOf(string? item) => specOf(item);

    private static Hands EffectiveOccupies(Hands hand, in HeldItemSpec spec) =>
        spec.Occupies == Hands.Both ? Hands.Both : hand;

    private static HeldHandState SaveSlot(Slot slot) => new(
        slot.Requested,
        slot.Shown,
        slot.Phase,
        slot.Lowered,
        slot.RegripLeft,
        slot.RegripTotal,
        slot.Stowed,
        slot.WorkNeeds,
        slot.WorkDelay,
        slot.WorkRegrip);

    private static void RestoreSlot(Slot slot, in HeldHandState saved, Func<string, bool>? hasItem, ref List<string>? dropped)
    {
        string? requested = saved.Requested;
        string? shown = saved.Shown;
        bool droppedRequested = false, droppedShown = false;

        if (hasItem is not null)
        {
            if (requested is not null && !hasItem(requested))
            {
                (dropped ??= []).Add(requested);
                requested = null;
                droppedRequested = true;
            }
            if (shown is not null && !hasItem(shown))
            {
                if (!string.Equals(shown, saved.Requested, StringComparison.Ordinal))
                    (dropped ??= []).Add(shown);
                shown = null;
                droppedShown = true;
            }
        }

        slot.Requested = requested;
        slot.Shown = shown;
        slot.Lowered = Math.Clamp(saved.Lowered, 0f, 1f);
        slot.RegripLeft = MathF.Max(0f, saved.RegripLeft);
        slot.RegripTotal = MathF.Max(slot.RegripLeft, saved.RegripTotal);
        slot.Stowed = saved.Stowed;
        slot.WorkNeeds = droppedRequested || droppedShown ? Hands.None : saved.WorkNeeds;
        slot.WorkDelay = slot.WorkNeeds == Hands.None ? 0f : MathF.Max(0f, saved.WorkDelay);
        slot.WorkRegrip = slot.WorkNeeds == Hands.None ? 0f : MathF.Max(0f, saved.WorkRegrip);
        slot.WorkInterrupted = false;

        if (droppedShown && droppedRequested)
        {
            slot.Lowered = 0f;
            slot.RegripLeft = slot.RegripTotal = 0f;
            slot.Stowed = false;
            slot.Phase = HeldPhase.Ready;
        }
        else if (droppedShown)
        {
            // Shown item vanished; if another valid item is requested, keep lowered so the valid item raises cleanly.
            slot.RegripLeft = slot.RegripTotal = 0f;
            if (requested is null)
            {
                slot.Lowered = 0f;
                slot.Phase = slot.Stowed ? HeldPhase.Stowed : HeldPhase.Ready;
            }
            else
            {
                slot.Shown = requested;
                slot.Lowered = 1f;
                slot.Phase = slot.Stowed ? HeldPhase.Stowed : HeldPhase.Raising;
            }
        }
        else if (droppedRequested)
        {
            // Requested item vanished while shown item is still carried: lower shown toward empty hand.
            slot.RegripLeft = slot.RegripTotal = 0f;
            slot.Phase = slot.Stowed ? HeldPhase.Stowed : HeldPhase.Lowering;
        }
        else
        {
            slot.Phase = saved.Phase;
        }
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);
}
