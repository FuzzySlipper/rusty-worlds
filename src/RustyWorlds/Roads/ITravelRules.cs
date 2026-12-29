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

    /// <summary>Called once when the traveller reaches the destination end of the road.</summary>
    void Arrived(RoadCourse course, double moment) { }

    /// <summary>
    /// Called once when stepping down has actually placed the player via <see cref="Crossings"/> and the trip record has ended.
    /// </summary>
    void SteppedDown(in Spot landed) { }

    /// <summary>Called when a step-down landing fails (for instance <see cref="TripOutcome.NoRoom"/>). The trip record remains authoritative.</summary>
    void LandingFailed(in TripEnd end) { }
}
