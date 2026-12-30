using RustyWorlds.Actors;

namespace RustyWorlds.Holding;

/// <summary>When a hand may begin lowering its shown item relative to an active deed in <see cref="Doing"/>.</summary>
public enum SwitchWhen
{
    /// <summary>Keep the shown item up through wind-up, commitment and contact/release; lowering may start in recovery or when free.</summary>
    AfterContact,

    /// <summary>Wait until the deed and its recovery are completely over before lowering.</summary>
    AfterRecovery,

    /// <summary>Lowering may start during un-committed wind-up or recovery; holds once committed through contact/release.</summary>
    BeforeCommit,
}

/// <summary>Where a hand stands in its draw, swap, stow or regrip transition.</summary>
public enum HeldPhase
{
    /// <summary>Shown matches requested, fully raised (<c>Lowered == 0</c>) and grip settled (<c>Regrip == 1</c>).</summary>
    Ready,

    /// <summary>A change or stow is requested and waits for an active deed or the other hand before moving.</summary>
    Waiting,

    /// <summary>Lowering the currently shown item (<c>Lowered: 0 -> 1</c>) before swapping or stowing.</summary>
    Lowering,

    /// <summary>Raising the shown item into view (<c>Lowered: 1 -> 0</c>).</summary>
    Raising,

    /// <summary>Raised (<c>Lowered == 0</c>), shifting grip or settling into resumed work (<c>Regrip: 0 -> 1</c>).</summary>
    Regripping,

    /// <summary>Lowered out of view (<c>Lowered == 1</c>), either stowed or yielded to a two-handed item or work in the other hand.</summary>
    Stowed,
}

/// <summary>Where the opposite (support) hand stands relative to a right-hand item that uses support.</summary>
public enum SupportState
{
    /// <summary>The shown item does not use a support hand.</summary>
    Unused,

    /// <summary>The support hand rests on the item (the left hand is free and carries nothing of its own).</summary>
    OnItem,

    /// <summary>The support hand is busy with another deed, guard, ready spell or off-hand item.</summary>
    Away,

    /// <summary>The support hand is returning to the item during the left hand's <see cref="Doing"/> recovery (<c>SupportShare: 0 -> 1</c>).</summary>
    Returning,
}

/// <summary>
/// How the game carries and transitions one held item (or an empty hand for <c>null</c>).
/// Carrying (<see cref="Occupies"/>) is separate from what a deed takes (<see cref="Attack.Hands"/>): a rifle carried in
/// <see cref="Hands.Right"/> with <see cref="UsesSupport"/> leaves the left hand free to cast between shots, while firing or
/// reloading takes <see cref="Hands.Both"/>.
/// </summary>
public readonly record struct HeldItemSpec()
{
    /// <summary>Default timing for an empty hand (<c>null</c>).</summary>
    public static HeldItemSpec Empty { get; } = new() { LowerSeconds = 0.08f, RaiseSeconds = 0.10f, RegripSeconds = 0f };

    /// <summary>
    /// Which hand(s) carry this item. <see cref="Hands.None"/> (default) means whichever hand holds it;
    /// <see cref="Hands.Both"/> means carrying the item requires both hands and waits for / yields the off hand.
    /// </summary>
    public Hands Occupies { get; init; } = Hands.None;

    /// <summary>Whether the opposite hand rests on this item as a support hand while otherwise free.</summary>
    public bool UsesSupport { get; init; }

    /// <summary>Seconds to lower this item out of view before swapping or stowing.</summary>
    public float LowerSeconds { get; init; } = 0.14f;

    /// <summary>Seconds to raise this item into view after swapping or drawing.</summary>
    public float RaiseSeconds { get; init; } = 0.22f;

    /// <summary>Default seconds for a grip change or resumed-work regrip on this item.</summary>
    public float RegripSeconds { get; init; } = 0.14f;

    /// <summary>When lowering may begin relative to an active deed in <see cref="Doing"/>.</summary>
    public SwitchWhen SwitchWhen { get; init; } = SwitchWhen.AfterContact;
}

/// <summary>What a save keeps of one hand's transition state, as plain values. Derived state such as support or yielding is omitted.</summary>
public readonly record struct HeldHandState(
    string? Requested,
    string? Shown,
    HeldPhase Phase = HeldPhase.Ready,
    float Lowered = 0f,
    float RegripLeft = 0f,
    float RegripTotal = 0f,
    bool Stowed = false,
    Hands WorkNeeds = Hands.None,
    float WorkDelay = 0f,
    float WorkRegrip = 0f);

/// <summary>What a save keeps of <see cref="HeldHands"/>. Save this beside <see cref="DoingState"/> and <see cref="Strikes.Save"/>.</summary>
public readonly record struct HeldHandsState(HeldHandState Right, HeldHandState Left);

/// <summary>What one hand accomplished during a single <see cref="HeldHands.Step"/>.</summary>
/// <param name="Available">Leftover seconds in this step after the hand was raised and settled (usable for anything waiting on the hand itself).</param>
/// <param name="WorkAvailable">Leftover seconds in this step usable for active, uninterrupted work after delay, required <see cref="Doing"/> hands, support yield, draw and regrip. Always 0 when work was interrupted or inactive.</param>
/// <param name="Swapped">Whether <c>Shown</c> changed while lowered during this step.</param>
/// <param name="From">The previous shown item when <paramref name="Swapped"/> is true.</param>
/// <param name="To">The new shown item when <paramref name="Swapped"/> is true.</param>
/// <param name="Interrupted">Whether active work on this hand was interrupted since or during this step.</param>
/// <param name="BecameReady">Whether the hand reached <see cref="HeldPhase.Ready"/> during this step.</param>
public readonly record struct HandStep(
    float Available,
    float WorkAvailable,
    bool Swapped,
    string? From,
    string? To,
    bool Interrupted,
    bool BecameReady);

/// <summary>What both hands accomplished during a single <see cref="HeldHands.Step"/>.</summary>
public readonly record struct HeldStep(HandStep Right, HandStep Left)
{
    public HandStep Of(Hands hand) => hand == Hands.Left ? Left : Right;
}

/// <summary>Side-effect-free reading of one hand at the current moment, for viewmodels, sprites, HUD or tests.</summary>
public readonly record struct HeldSample(
    Hands Hand,
    string? Requested,
    string? Shown,
    string? Ready,
    HeldPhase Phase,
    float Lowered,
    float LoweredEased,
    float Regrip,
    bool Visible,
    bool IsEmpty,
    bool IsDrawn,
    bool IsReady,
    bool IsStowed,
    bool IsYielded,
    bool WorkActive,
    bool WorkInterrupted,
    SupportState Support,
    float SupportShare,
    Hands Occupies);
