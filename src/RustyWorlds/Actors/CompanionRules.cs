using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>What a companion or hireling has been told to do while in service.</summary>
public enum CompanionOrder
{
    /// <summary>Follow the leader, cross places with them (unless held back by game rules), and help against threats.</summary>
    Follow,

    /// <summary>Wait at an assigned <see cref="Spot"/> and stay behind when the leader leaves or crosses places.</summary>
    Stay,

    /// <summary>Defend the leader, another actor, or a guarded <see cref="Spot"/>, engaging threats on the leader's side.</summary>
    Guard,
}

/// <summary>Whether a companion can die in ordinary play or is protected (downed instead of killed).</summary>
public enum CompanionMortality
{
    /// <summary>Lethal harm kills them; they stay dead in the <see cref="Ledger"/> and leave active service cleanly.</summary>
    Mortal,

    /// <summary>Lethal harm downs them (<see cref="Fate.Down"/>) instead of killing them; they stay in service and recover when healed.</summary>
    Protected,
}

/// <summary>Why a companion left active service.</summary>
public enum CompanionDepartureKind
{
    /// <summary>Explicitly dismissed by the leader.</summary>
    Dismissed,

    /// <summary>Left voluntarily because game rules said their reasons ran out (for example unpaid wages or expired contract).</summary>
    Voluntary,

    /// <summary>Left service after friendly fire from the leader.</summary>
    LeftOverHarm,

    /// <summary>Turned hostile on the leader after excessive friendly fire or betrayal.</summary>
    TurnedHostile,

    /// <summary>Died in play (<see cref="Fate.Dead"/>) and left active service while staying dead in the <see cref="Ledger"/>.</summary>
    Died,

    /// <summary>Taken out of the world for good (<see cref="Fate.Removed"/>).</summary>
    Removed,
}

/// <summary>How a companion reacts when struck by the leader.</summary>
public enum FriendlyFireReaction
{
    /// <summary>Ignore the hit without warning or leaving.</summary>
    Tolerate,

    /// <summary>Stay in service and issue a warning callback.</summary>
    Warn,

    /// <summary>Leave service peacefully without turning hostile.</summary>
    Leave,

    /// <summary>Leave service immediately and turn hostile toward the leader (persisted in <see cref="Ledger"/>).</summary>
    TurnHostile,
}

/// <summary>High-level intent computed for a companion this step, usable by <see cref="CompanionMind"/> or custom combat/morale minds.</summary>
public enum CompanionIntent
{
    /// <summary>Stand ready at the current position or assigned wait spot.</summary>
    HoldPosition,

    /// <summary>Walk toward the leader's formation offset.</summary>
    FollowLeader,

    /// <summary>Return to the assigned stay spot or guard post.</summary>
    ReturnToPost,

    /// <summary>Engage a hostile threat targeting the leader, guarded actor, or guarded post.</summary>
    EngageThreat,

    /// <summary>Too far behind or stuck on the same ground; regroup safely when a clear spot is available.</summary>
    Regroup,

    /// <summary>Downed (<see cref="Fate.Down"/>) and unable to act until healed.</summary>
    Incapacitated,
}

/// <summary>Distances, timers, and party-size tuning for <see cref="Companions"/>.</summary>
public sealed record CompanionTuning
{
    /// <summary>Maximum number of active companions allowed in a party by default (game rules may tighten further via <see cref="ICompanionRules.MayJoin"/>).</summary>
    public int MaxPartySize { get; init; } = 3;

    /// <summary>Preferred follow distance behind and beside the leader, in metres.</summary>
    public float FollowDistance { get; init; } = 2.2f;

    /// <summary>Lateral spacing between multiple companions in formation, in metres.</summary>
    public float FormationSpread { get; init; } = 1.4f;

    /// <summary>Distance around the leader, guarded actor, or guarded spot within which threats are engaged, in metres.</summary>
    public float GuardRadius { get; init; } = 8f;

    /// <summary>Distance on the same ground beyond which a following companion triggers safe regrouping, in metres.</summary>
    public float RegroupDistance { get; init; } = 18f;

    /// <summary>Distance beyond which lack of progress counts toward being stuck, in metres.</summary>
    public float StuckDistance { get; init; } = 4.5f;

    /// <summary>Minimum movement needed to reset the stuck progress timer, in metres.</summary>
    public float StuckProgressEpsilon { get; init; } = 0.25f;

    /// <summary>Seconds without progress while separated before safe regrouping is attempted.</summary>
    public float StuckSeconds { get; init; } = 3f;

    /// <summary>Cooldown in seconds between regroup attempts when no clear walkable spot is available.</summary>
    public float RegroupRetrySeconds { get; init; } = 1f;

    /// <summary>Tolerance around an assigned stay or guard spot before walking back to it, in metres.</summary>
    public float PostTolerance { get; init; } = 0.75f;

    internal CompanionTuning Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPartySize);
        if (!float.IsFinite(FollowDistance) || FollowDistance < 0f) throw new ArgumentOutOfRangeException(nameof(FollowDistance));
        if (!float.IsFinite(FormationSpread) || FormationSpread < 0f) throw new ArgumentOutOfRangeException(nameof(FormationSpread));
        if (!float.IsFinite(GuardRadius) || GuardRadius < 0f) throw new ArgumentOutOfRangeException(nameof(GuardRadius));
        if (!float.IsFinite(RegroupDistance) || RegroupDistance <= 0f) throw new ArgumentOutOfRangeException(nameof(RegroupDistance));
        if (!float.IsFinite(StuckDistance) || StuckDistance < 0f) throw new ArgumentOutOfRangeException(nameof(StuckDistance));
        if (!float.IsFinite(StuckProgressEpsilon) || StuckProgressEpsilon < 0f) throw new ArgumentOutOfRangeException(nameof(StuckProgressEpsilon));
        if (!float.IsFinite(StuckSeconds) || StuckSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(StuckSeconds));
        if (!float.IsFinite(RegroupRetrySeconds) || RegroupRetrySeconds < 0f) throw new ArgumentOutOfRangeException(nameof(RegroupRetrySeconds));
        if (!float.IsFinite(PostTolerance) || PostTolerance < 0f) throw new ArgumentOutOfRangeException(nameof(PostTolerance));
        return this;
    }
}

/// <summary>Read-only snapshot of an active companion's state, returned without heap allocation.</summary>
public readonly record struct CompanionStatus(
    ActorId Who,
    CompanionOrder Order,
    CompanionMortality Mortality,
    Fate Fate,
    double JoinedAt,
    Spot? WaitSpot,
    Spot? GuardSpot,
    ActorId? GuardActor,
    bool HeldBack,
    Spot? HeldBackAt,
    int FriendlyFireHits,
    double FriendlyFireDamage,
    bool AccompaniesLeader = false)
{
    /// <summary>Whether this companion is currently downed (<see cref="Fate.Down"/>) and unable to fight or cross.</summary>
    public bool IsIncapacitated => Fate == Fate.Down;
}

/// <summary>Zero-allocation per-step directive for a companion's mind or group combat role coordinator.</summary>
/// <param name="Intent">What the companion wants to do right now.</param>
/// <param name="TargetActor">Hostile actor to engage when <see cref="Intent"/> is <see cref="CompanionIntent.EngageThreat"/>, or null.</param>
/// <param name="Destination">Target spot to move toward or hold, or null when no movement destination applies.</param>
/// <param name="StopWithin">Distance within which the companion counts as having arrived at <paramref name="Destination"/>.</param>
/// <param name="LeaderDown">Whether the leader is currently downed or dead (so morale systems such as <see cref="Courage"/> can observe <see cref="Loss.Leader"/>).</param>
/// <param name="ShouldRegroup">Whether the companion is currently separated/stuck and awaiting safe regrouping.</param>
public readonly record struct CompanionDirective(
    CompanionIntent Intent,
    ActorId? TargetActor,
    Spot? Destination,
    float StopWithin,
    bool LeaderDown,
    bool ShouldRegroup);

/// <summary>Notification describing a companion leaving active service.</summary>
public readonly record struct CompanionDeparture(ActorId Who, CompanionDepartureKind Kind, double At, string? Reason = null);

/// <summary>Selected companion rescuer and game-authored <see cref="DefeatPlan"/> for companion-assisted defeat extraction.</summary>
public readonly record struct CompanionExtraction(ActorId Rescuer, DefeatPlan Plan);

/// <summary>Outcome of an atomic pack/gear exchange between leader and companion via <see cref="Contents"/> and <see cref="Deal"/>.</summary>
public readonly record struct CompanionExchangeResult(bool Succeeded, Handover? Handover = null, Refused? Refused = null, string? WhyNot = null);

/// <summary>Plain saveable record of one active companion in service.</summary>
public sealed record CompanionEntry(ActorId Who, CompanionOrder Order, CompanionMortality Mortality, double JoinedAt)
{
    public Spot? WaitSpot { get; init; }
    public Spot? GuardSpot { get; init; }
    public ActorId? GuardActor { get; init; }
    public bool HeldBack { get; init; }
    public Spot? HeldBackAt { get; init; }
    public string? PriorSide { get; init; }
    public bool? PriorProtected { get; init; }
    public int FriendlyFireHits { get; init; }
    public double FriendlyFireDamage { get; init; }
    public double? LastFriendlyFireAt { get; init; }
}

/// <summary>Plain saveable state of a leader's active companions, saved alongside the <see cref="Ledger"/>.</summary>
public sealed record CompanionsState(ActorId Leader, IReadOnlyList<CompanionEntry> Members);

/// <summary>
/// Game-owned policy hooks for <see cref="Companions"/>: recruitment limits, mortality vs. protection, crossing restrictions,
/// voluntary departure reasons (wages/willingness), friendly-fire tolerance, pack-exchange permissions, and defeat extraction.
/// </summary>
public interface ICompanionRules
{
    /// <summary>Why <paramref name="companion"/> may not join now (in the game's words), or null when allowed.</summary>
    string? MayJoin(ActorId companion, int currentPartySize) => null;

    /// <summary>Whether <paramref name="companion"/> is mortal or protected while in service.</summary>
    CompanionMortality Mortality(ActorId companion) => CompanionMortality.Mortal;

    /// <summary>
    /// Side name assigned to <paramref name="companion"/> while in service, or null to inherit the leader's current <see cref="Side"/>.
    /// </summary>
    string? ServiceSide(ActorId leader, ActorId companion) => null;

    /// <summary>
    /// Optional side name assigned when <paramref name="companion"/> turns hostile on betrayal; null restores their prior side
    /// (in either case <see cref="Ledger.Hold"/> marks them <see cref="Attitude.Hostile"/> toward the leader).
    /// </summary>
    string? HostileSide(ActorId companion) => null;

    /// <summary>
    /// Whether <paramref name="companion"/> is willing and permitted to accompany the leader on <paramref name="trip"/>
    /// (for example road guards refusing to enter a dungeon). Returning false holds them back cleanly at the entrance
    /// if the crossing commits, and leaves them untouched if the crossing fails.
    /// </summary>
    bool MayCross(ActorId companion, Trip trip) => true;

    /// <summary>
    /// Whether <paramref name="companion"/> must have immediate room at the destination for <paramref name="trip"/> to succeed.
    /// Defaults to false so companions without immediate room arrive afterwards via <see cref="Crossings.NoRoom"/>.
    /// </summary>
    bool MustFitOnCrossing(ActorId companion, Trip trip) => false;

    /// <summary>
    /// Optional custom clear-spot finder for safe regrouping near <paramref name="leaderSpot"/>.
    /// Return null to fall back to the <see cref="ClearSpots"/> supplied to <see cref="Companions"/> (if any).
    /// </summary>
    Spot? FindRegroupSpot(ActorId companion, in Spot leaderSpot, BodySize body, bool isCrossingFallback) => null;

    /// <summary>
    /// Optional custom traversal check from <paramref name="from"/> to <paramref name="to"/> before same-ground regrouping.
    /// Return null to use the built-in <see cref="ClearSpots"/> wall and published navigation-grid reachability check.
    /// </summary>
    bool? CanTraverseForRegroup(ActorId companion, in Spot from, in Spot to) => null;

    /// <summary>
    /// Optional extra validation for a candidate regroup spot (for example checking grid reachability or unlocked doors).
    /// Returning false rejects the spot so the companion never teleports into unreachable space.
    /// </summary>
    bool AcceptsRegroupSpot(ActorId companion, in Spot leaderSpot, in Spot candidate) => true;

    /// <summary>
    /// Reason why <paramref name="companion"/> voluntarily leaves service now (for example unpaid wages or lost willingness),
    /// or null while their reasons to stay still hold. Checked in <see cref="Companions.Step"/>; keep allocation-free.
    /// </summary>
    string? DepartureReason(ActorId companion, double now) => null;

    /// <summary>
    /// Where <paramref name="companion"/> should be recorded in the <see cref="Ledger"/> upon leaving service
    /// (for example staying at <paramref name="currentSpot"/> when turning hostile, or returning home with null).
    /// </summary>
    Whereabouts? DepartureWhereabouts(ActorId companion, CompanionDepartureKind kind, Spot? currentSpot) =>
        currentSpot is Spot spot ? Whereabouts.At(spot) : null;

    /// <summary>
    /// How <paramref name="companion"/> reacts to being hit by the leader. Defaults to warning up to two hits
    /// and turning hostile on the third hit.
    /// </summary>
    FriendlyFireReaction OnFriendlyFire(ActorId companion, int totalHits, double totalDamage, double hitDamage, double now) =>
        totalHits > 2 ? FriendlyFireReaction.TurnHostile : FriendlyFireReaction.Warn;

    /// <summary>Why pack/gear exchange with <paramref name="companion"/> is not permitted right now, or null when allowed.</summary>
    string? MayExchange(ActorId leader, ActorId companion) => null;

    /// <summary>
    /// Produces a <see cref="DefeatPlan"/> when <paramref name="rescuer"/> can extract a fallen <paramref name="leader"/>
    /// to safety via <see cref="DefeatRecovery"/>, or null if this companion cannot perform extraction here.
    /// </summary>
    DefeatPlan? PlanExtraction(ActorId leader, ActorId rescuer, in Location leaderLocation, double now) => null;

    /// <summary>Called after a companion joins service.</summary>
    void OnJoined(ActorId companion, CompanionOrder order, double now) { }

    /// <summary>Called after a companion's order changes.</summary>
    void OnOrderChanged(ActorId companion, CompanionOrder was, CompanionOrder nowOrder, double at) { }

    /// <summary>Called when a crossing commits and holds <paramref name="companion"/> back outside at <paramref name="waitingAt"/>.</summary>
    void OnHeldBack(ActorId companion, Trip trip, in Spot waitingAt) { }

    /// <summary>Called when a previously held-back companion rejoins the leader on shared ground.</summary>
    void OnRejoined(ActorId companion, in Spot at) { }

    /// <summary>Called after a companion safely regroups on the same ground.</summary>
    void OnRegrouped(ActorId companion, in Spot from, in Spot to) { }

    /// <summary>Called when friendly fire triggers <see cref="FriendlyFireReaction.Warn"/>.</summary>
    void OnFriendlyFireWarning(ActorId companion, int hits, double totalDamage, double now) { }

    /// <summary>Called after a companion leaves service for any reason.</summary>
    void OnDeparted(in CompanionDeparture departure) { }
}

internal sealed class DefaultCompanionRules : ICompanionRules
{
    internal static DefaultCompanionRules Instance { get; } = new();
}
