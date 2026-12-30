using RustyWorlds.Actors;
using RustyWorlds.Places;

namespace RustyWorlds.Roads;

/// <summary>What a game decides about the player's road travel (<see cref="RoadTravel"/>).</summary>
public interface ITravelRules
{
    /// <summary>What <see cref="Time.Passage.Doing"/> is called while moving along a road.</summary>
    string MovingDoing => "travelling";

    /// <summary>What <see cref="Time.Passage.Doing"/> is called while waiting in place on a road.</summary>
    string WaitingDoing => "waiting";

    /// <summary>What <see cref="Places.Trip.Why"/> is called when stepping down onto a spot.</summary>
    string StepDownWhy => "step-down";

    /// <summary>
    /// Why the player may not set out onto the road or go on along it right now, in the game's words, or null when they may.
    /// Asked before setting out (<see cref="RoadTravel.SetOut(Road, RoadDirection, double, double?, bool, double, int?)"/> and
    /// its overloads) and before going on (<see cref="RoadTravel.Resume()"/>, <see cref="RoadTravel.Reverse"/>,
    /// <see cref="RoadTravel.Reroute(IReadOnlyList{RouteLeg}, bool?, string?)"/>, and <see cref="RoadTravel.Wait"/>).
    /// Serves threats under way (such as a blow or shot in flight), ambushes, and game travel rules alike. Defaults to null.
    /// </summary>
    /// <param name="settingOut">True when leaving live play to set out on a trip; false when already travelling and going on.</param>
    string? RefusesToGo(bool settingOut) => null;

    /// <summary>
    /// Whether the traveller may pass this gate at <paramref name="moment"/>. If false, the trip stops at the gate in
    /// <see cref="TravelPhase.Blocked"/> and interrupts the passage once everything due at <paramref name="moment"/> has happened.
    /// </summary>
    bool MayPass(RoadCourse course, Gate gate, double moment);

    /// <summary>
    /// Called when the player sets out on a road trip, right after live wagons have been put back on their roads.
    /// Release or deactivate any other live actors near the abandoned body here while keeping the player in the roster.
    /// </summary>
    void LeftScene(RoadCourse course) { }

    /// <summary>Called when the traveller stops at a gate they may not pass.</summary>
    void Blocked(RoadCourse course, Gate gate, double moment) { }

    /// <summary>Called once when the traveller reaches the destination end of the road or planned route.</summary>
    void Arrived(RoadCourse course, double moment) { }

    /// <summary>
    /// Current actual travel speed and cost rates holding along <paramref name="road"/> in <paramref name="direction"/>
    /// starting at <paramref name="along"/> metres and world time <paramref name="moment"/>.
    /// <para>Returns null to keep the course's fixed speed with no extra travel costs (W1 behaviour).
    /// Separate from <see cref="IRoutePolicy.ExpectedConditionAt"/> so actual weather or damage never leaks into previews.</para>
    /// </summary>
    TravelCondition? ActualConditionAt(Road road, RoadDirection direction, double along, double moment) => null;

    /// <summary>Optional flat costs incurred once upon entering <paramref name="leg"/> at <paramref name="moment"/>.</summary>
    IReadOnlyList<TravelCost>? ActualEntryCosts(RouteLeg leg, double moment) => null;

    /// <summary>
    /// Optional time-based cost rates incurred while waiting in place on <paramref name="course"/> from <paramref name="moment"/>.
    /// Only <see cref="TravelCondition.Rates"/> (<see cref="TravelCostRate.PerTime"/>) and <see cref="TravelCondition.Until"/> apply.
    /// </summary>
    TravelCondition? ActualWaitingConditionAt(RoadCourse course, double moment) => null;

    /// <summary>
    /// Called once when a stretch or leg entry commits travel costs. Worlds sums and reports costs here without mutating
    /// packs, health, or needs; the game decides what to deduct (avoid double-charging clock-driven needs such as <c>Living</c>).
    /// </summary>
    void CostsIncurred(IReadOnlyList<TravelCost> added, double moment) { }

    /// <summary>Called when a multi-leg trip crosses a junction from <paramref name="completed"/> onto <paramref name="next"/>.</summary>
    void ChangedLeg(RouteLeg completed, RouteLeg next, double moment) { }

    /// <summary>Called when actual travel conditions (such as weather or terrain speed) change mid-leg at <paramref name="moment"/>.</summary>
    void ConditionChanged(RoadCourse course, TravelCondition condition, double moment) { }

    /// <summary>
    /// Called once when stepping down has actually placed the player via <see cref="Crossings"/> and the trip record has ended.
    /// </summary>
    void SteppedDown(in Spot landed) { }

    /// <summary>Called when a step-down landing fails (for instance <see cref="TripOutcome.NoRoom"/>). The trip record remains authoritative.</summary>
    void LandingFailed(in TripEnd end) { }
}
