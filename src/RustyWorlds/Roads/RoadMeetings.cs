using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Roads;

/// <summary>What a road meeting offer is doing while the player is on the road.</summary>
public enum MeetingPhase
{
    /// <summary>No meeting offer is open (including when on foot, where the journey and roster lead directly).</summary>
    None,

    /// <summary>A contact halted road travel and awaits the player's choice to step down or go on.</summary>
    Offered,

    /// <summary>The player is stepping down into live play through <see cref="Crossings"/> to meet the contact.</summary>
    Landing,
}

/// <summary>How a game chooses to react when a watched road pair enters contact while the player is travelling.</summary>
public enum MeetingDecisionKind
{
    /// <summary>Ignore the contact and keep travelling without stopping.</summary>
    Pass,

    /// <summary>Stop travel at the contact moment and offer the player a choice to meet or go on.</summary>
    Offer,

    /// <summary>Stop travel at the contact moment and immediately step down into live play (for instance an ambush).</summary>
    MeetNow,
}

/// <summary>A game's decision when a watched road pair enters contact (<see cref="IMeetingRules.OnContact"/>).</summary>
/// <param name="Kind">Whether to pass, offer a choice, or step down immediately.</param>
/// <param name="Why">Plain words for why travel stopped, or null for a default.</param>
/// <param name="To">Optional explicit spot for the player to step down to; null computes an approach-side spot facing the contact.</param>
/// <param name="Journey">Optional <see cref="Roads.Journey"/> name to check with <see cref="Journeys.CouldCome"/> before moving anyone; null infers it from the watched subject when it tracks a journey.</param>
public readonly record struct MeetingDecision(
    MeetingDecisionKind Kind,
    string? Why = null,
    Spot? To = null,
    string? Journey = null)
{
    /// <summary>Keep travelling without stopping.</summary>
    public static MeetingDecision Pass => new(MeetingDecisionKind.Pass);

    /// <summary>Stop at the contact moment and offer a choice to meet or go on.</summary>
    public static MeetingDecision Offer(string? why = null, Spot? to = null, string? journey = null) =>
        new(MeetingDecisionKind.Offer, why, to, journey);

    /// <summary>Stop at the contact moment and step down immediately (for instance an ambush).</summary>
    public static MeetingDecision MeetNow(string? why = null, Spot? to = null, string? journey = null) =>
        new(MeetingDecisionKind.MeetNow, why, to, journey);
}

/// <summary>
/// An open road-meeting offer awaiting the player's choice (or currently stepping down into live play).
/// Plain values only: this is the sole state saved by <see cref="RoadMeetings.Read"/>; everything on foot lives in
/// <see cref="Journeys"/>, <see cref="Roster"/>, containers, and <see cref="Strikes"/>.
/// </summary>
public sealed record MeetingOffer(
    string WatchId,
    string? Kind,
    double At,
    string OtherId,
    Spot PlayerAt,
    Spot OtherAt,
    Spot SuggestedSpot,
    string Why)
{
    /// <summary>Optional actor identity of the other traveller, if known.</summary>
    public ActorId? OtherActor { get; init; }

    /// <summary>Optional name of the <see cref="Roads.Journey"/> being met, checked with <see cref="Journeys.CouldCome"/> before anyone moves.</summary>
    public string? Journey { get; init; }

    /// <summary>Player's road heading at contact, if moving along a road.</summary>
    public RoadDirection? PlayerDirection { get; init; }

    /// <summary>Other traveller's road heading at contact, if moving along a road.</summary>
    public RoadDirection? OtherDirection { get; init; }

    /// <summary>True when contact demanded an immediate meeting (<see cref="MeetingDecisionKind.MeetNow"/>, such as an ambush).</summary>
    public bool Forced { get; init; }
}

/// <summary>What a game decides and hears about road-meeting offers while the player is travelling (<see cref="RoadMeetings"/>).</summary>
public interface IMeetingRules
{
    /// <summary>What <see cref="Places.Trip.Why"/> is called when stepping down into a road meeting.</summary>
    string StepDownWhy => "road-meeting";

    /// <summary>
    /// Decides what happens when a watched pair involving the travelling player enters contact (<see cref="RoadRanges"/>):
    /// pass without stopping, offer a choice, or step down immediately.
    /// </summary>
    MeetingDecision OnContact(RangeEvent entered);

    /// <summary>Called when an offer opens at <see cref="MeetingOffer.At"/>.</summary>
    void Offered(MeetingOffer offer) { }

    /// <summary>Called when an open offer is declined (explicitly via <see cref="RoadMeetings.Pass"/> or by going on along the road).</summary>
    void Passed(MeetingOffer offer) { }

    /// <summary>Called once after the meeting landing places the player on live ground (and <see cref="ITravelRules.SteppedDown"/> has run).</summary>
    void Met(MeetingOffer offer, in Spot landed) { }

    /// <summary>Called when a meeting landing fails (for instance <see cref="TripOutcome.NoRoom"/>). The offer stays open for retry or going on.</summary>
    void LandingFailed(MeetingOffer offer, in TripEnd end) { }
}

/// <summary>
/// Turns pairwise road contact (<see cref="RoadRanges"/>) while travelling (<see cref="RoadTravel"/>) into an optional choice
/// (<see cref="MeetingPhase.Offered"/>) and step-down landing (<see cref="MeetingPhase.Landing"/>) onto live ground.
/// <para>On foot there is no "in a meeting" state: the journey leads near and far (<see cref="Journeys"/>), bringing the wagon
/// into play on <see cref="Journeys.Step"/> at the moment the player lands. Before moving anyone, <see cref="AlsoFits"/> checks
/// <see cref="Journeys.CouldCome"/> once ground is ready and the player's own spot is found, failing with <see cref="TripOutcome.NoRoom"/>
/// if the driver has no room. Going on along the road (<see cref="RoadTravel.Resume()"/>, <see cref="RoadTravel.Reverse"/>,
/// <see cref="RoadTravel.Reroute(IReadOnlyList{RouteLeg}, bool?, string?)"/>, or <see cref="RoadTravel.Wait"/>) answers an open
/// offer as a pass; <see cref="RoadRanges"/> prevents any second offer within the same contact.</para>
/// </summary>
public sealed class RoadMeetings : IExplains
{
    private readonly RoadTravel travel;
    private readonly Clock clock;
    private readonly IMeetingRules rules;
    private readonly Journeys? journeys;
    private MeetingOffer? offer;
    private TripEnd? lastFailure;

    public RoadMeetings(RoadTravel travel, Clock clock, IMeetingRules rules, Journeys? journeys = null)
    {
        this.travel = travel ?? throw new ArgumentNullException(nameof(travel));
        this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        this.journeys = journeys;
        if (travel.OnGoingOn is not null || travel.OnSteppedDown is not null || travel.OnLandingFailed is not null || travel.OnRefuseStepDown is not null)
            throw new InvalidOperationException("This RoadTravel already has a RoadMeetings attached.");
        travel.OnGoingOn = HandleGoingOn;
        travel.OnSteppedDown = HandleSteppedDown;
        travel.OnLandingFailed = HandleLandingFailed;
        travel.OnRefuseStepDown = HandleRefuseStepDown;
    }

    /// <summary>The currently open meeting offer (including while stepping down into it), or null.</summary>
    public MeetingOffer? Offer => offer;

    /// <summary>Whether a step-down landing for the open meeting offer is currently in flight.</summary>
    public bool IsLanding => offer is not null
        && travel.PendingLanding is { } landing
        && (offer.Forced || string.Equals(landing.Why, rules.StepDownWhy, StringComparison.Ordinal));

    /// <summary>Current meeting-offer phase (<see cref="MeetingPhase.None"/> on foot or when no offer is open).</summary>
    public MeetingPhase Phase => offer is null ? MeetingPhase.None : IsLanding ? MeetingPhase.Landing : MeetingPhase.Offered;

    /// <summary>The last failed landing outcome for the current open offer, or null.</summary>
    public TripEnd? LastFailure => lastFailure;

    /// <summary>
    /// Returns a refusal reason when an unresolved forced meeting (<see cref="MeetingDecisionKind.MeetNow"/>, such as an ambush)
    /// prevents going on along the road, or null otherwise. Call from <see cref="ITravelRules.RefusesToGo"/> when <c>!settingOut</c>.
    /// </summary>
    public string? WhyNotGo => offer is { Forced: true } forced ? forced.Why : null;

    /// <summary>Fallback stand-off distance in metres when player and contact are virtually coincident at contact time.</summary>
    public float MinimumStandOff
    {
        get;
        init
        {
            if (!(value > 0) || float.IsInfinity(value))
                throw new ArgumentOutOfRangeException(nameof(value), $"MinimumStandOff must be positive and finite, not {value}.");
            field = value;
        }
    } = 2.0f;

    /// <summary>
    /// Hand on <see cref="IRangeRules.Entered"/> here. Ignores contacts while on foot, while landing, while an offer is already
    /// open, or for watched pairs that do not include the travelling player.
    /// </summary>
    public void ContactEntered(RangeEvent entered)
    {
        ArgumentNullException.ThrowIfNull(entered);
        if (entered.Event != RangeEventKind.Enter || !travel.IsActive || travel.IsSteppingDown || offer is not null) return;
        if (!TrySplitPair(entered, travel.Player, out RangeSubjectSnapshot playerSnap, out RangeSubjectSnapshot otherSnap)) return;

        MeetingDecision decision = rules.OnContact(entered);
        if (decision.Kind == MeetingDecisionKind.Pass) return;

        Spot suggested = decision.To ?? SuggestedSpotFor(playerSnap.Spot, otherSnap.Spot, MinimumStandOff);
        string? journeyName = decision.Journey ?? otherSnap.JourneyName
            ?? (journeys is not null && journeys.TryGet(otherSnap.Id, out _) ? otherSnap.Id : null);
        string why = string.IsNullOrWhiteSpace(decision.Why) ? $"Met {otherSnap.Id}." : decision.Why;

        MeetingOffer next = new(entered.WatchId, entered.Kind, entered.At, otherSnap.Id, playerSnap.Spot, otherSnap.Spot, suggested, why)
        {
            OtherActor = otherSnap.Actor,
            Journey = journeyName,
            PlayerDirection = playerSnap.Direction,
            OtherDirection = otherSnap.Direction,
            Forced = decision.Kind == MeetingDecisionKind.MeetNow,
        };
        offer = next;
        lastFailure = null;

        if (decision.Kind == MeetingDecisionKind.Offer)
        {
            if (!clock.Interrupt(otherSnap.Id, why) && travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)
                travel.Halt(why);
            rules.Offered(next);
            return;
        }

        rules.Offered(next);
        travel.StepDown(next.SuggestedSpot, rules.StepDownWhy);
    }

    /// <summary>
    /// Hand on <see cref="IRangeRules.Exited"/> here. Clears an open (non-landing) offer if time moved past the contact moment
    /// and the watched pair parted; same-moment touches and arrival-instant exits leave the offer open at <see cref="MeetingOffer.At"/>.
    /// </summary>
    public void ContactExited(RangeEvent exited)
    {
        ArgumentNullException.ThrowIfNull(exited);
        if (exited.Event != RangeEventKind.Exit || offer is not { } current || IsLanding) return;
        if (!string.Equals(exited.WatchId, current.WatchId, StringComparison.Ordinal) || exited.At <= current.At) return;
        offer = null;
        lastFailure = null;
        rules.Passed(current);
    }

    /// <summary>
    /// Accepts the open meeting offer and steps down onto live ground via <see cref="RoadTravel.StepDown"/>.
    /// Returns any immediate refusal from <see cref="Crossings.Ask"/>, or null while landing proceeds.
    /// </summary>
    public string? Meet(Spot? to = null)
    {
        if (offer is not { } current) throw new InvalidOperationException("No road meeting offer is open.");
        if (!travel.IsActive) throw new InvalidOperationException("No player road trip is active.");
        if (travel.IsSteppingDown) return travel.ContinueLanding();
        lastFailure = null;
        return travel.StepDown(to ?? current.SuggestedSpot, rules.StepDownWhy);
    }

    /// <summary>
    /// Explicitly declines an optional open meeting offer without leaving the road. Returns false when no offer is open
    /// or when the open offer is forced (<see cref="MeetingOffer.Forced"/>, such as an ambush) and must be met instead.
    /// Going on via <see cref="RoadTravel.Resume()"/>, <see cref="RoadTravel.Reverse"/>,
    /// <see cref="RoadTravel.Reroute(IReadOnlyList{RouteLeg}, bool?, string?)"/>, or <see cref="RoadTravel.Wait"/> also
    /// declines an already-visible optional offer automatically.
    /// </summary>
    public bool Pass()
    {
        if (offer is not { } current) return false;
        if (travel.IsSteppingDown) throw new InvalidOperationException("Cannot pass while stepping down into a meeting.");
        if (current.Forced) return false;
        offer = null;
        lastFailure = null;
        rules.Passed(current);
        return true;
    }

    /// <summary>Whether <paramref name="trip"/> is a step-down landing for the currently open meeting offer.</summary>
    public bool IsMeetingTrip(Trip trip)
    {
        ArgumentNullException.ThrowIfNull(trip);
        return offer is not null && (offer.Forced || string.Equals(trip.Why, rules.StepDownWhy, StringComparison.Ordinal));
    }

    /// <summary>
    /// Whether <paramref name="candidate"/> lies on the player's approach side of the met contact (never warping across to the
    /// far side when a fallback clear spot is chosen). Returns true when no meeting offer is open.
    /// </summary>
    public bool IsOnApproachSide(in Spot candidate, float minClearance = 0f)
    {
        if (offer is not { } current) return true;
        if (!string.Equals(candidate.Place, current.OtherAt.Place, StringComparison.Ordinal)) return false;
        Vector3 dir = ApproachDirection(current.PlayerAt, current.OtherAt);
        return Vector3.Dot(Flat(candidate.Feet - current.OtherAt.Feet), dir) >= minClearance;
    }

    /// <summary>
    /// Call from <see cref="ICrossingRules.AlsoFits"/> once ground is ready and the player's spot is found.
    /// Checks <see cref="Journeys.CouldCome"/> for the met journey without moving anyone, returning its driver's
    /// <see cref="ActorId"/> (triggering <see cref="TripOutcome.NoRoom"/>) when the driver has no room right now.
    /// </summary>
    public ActorId? AlsoFits(Trip trip)
    {
        ArgumentNullException.ThrowIfNull(trip);
        if (!IsMeetingTrip(trip) || offer is not { Journey: string journeyName } || journeys is null) return null;
        if (!journeys.TryGet(journeyName, out Journey? one)) return null;
        if (journeys.CouldCome(one)) return null;
        return one.People.Count > 0 ? one.People[0] : travel.Player;
    }

    /// <summary>Everything worth saving: only an open offer (or null when none is open or on foot).</summary>
    public MeetingOffer? Read() => offer;

    /// <summary>Restores a saved open offer after <see cref="RoadTravel.Restore"/>.</summary>
    public void Restore(MeetingOffer? saved)
    {
        if (saved is not null)
        {
            if (string.IsNullOrWhiteSpace(saved.WatchId)) throw new ArgumentException("Saved MeetingOffer has an empty WatchId.", nameof(saved));
            if (string.IsNullOrWhiteSpace(saved.OtherId)) throw new ArgumentException("Saved MeetingOffer has an empty OtherId.", nameof(saved));
            if (!double.IsFinite(saved.At)) throw new ArgumentOutOfRangeException(nameof(saved), $"Saved MeetingOffer.At must be finite, not {saved.At}.");
            if (!travel.IsActive) throw new InvalidOperationException("Cannot restore an open meeting offer when no player road trip is active.");
        }
        offer = saved;
        lastFailure = null;
    }

    /// <summary>Explains an open meeting offer or in-flight meeting landing for the developer inspector.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (of.Who != travel.Player || offer is not { } current) return;
        of.Add(About.Does, IsLanding ? $"stepping down to meet {current.OtherId}" : $"stopped to decide whether to meet {current.OtherId}");
        of.Add(About.Why, current.Why);
    }

    private string? HandleRefuseStepDown(string? why) =>
        offer is { Forced: true } forced && !string.Equals(why, rules.StepDownWhy, StringComparison.Ordinal)
            ? forced.Why
            : null;

    private void HandleGoingOn()
    {
        if (offer is not { } current || current.Forced) return;
        offer = null;
        lastFailure = null;
        rules.Passed(current);
    }

    private void HandleSteppedDown(TravelLanding landing, Spot landed)
    {
        if (offer is not { } current) return;
        offer = null;
        lastFailure = null;
        if (current.Forced || string.Equals(landing.Why, rules.StepDownWhy, StringComparison.Ordinal)) rules.Met(current, landed);
        else rules.Passed(current);
    }

    private void HandleLandingFailed(TravelLanding landing, TripEnd end)
    {
        if (offer is not { } current || !(current.Forced || string.Equals(landing.Why, rules.StepDownWhy, StringComparison.Ordinal))) return;
        lastFailure = end;
        rules.LandingFailed(current, end);
    }

    private static bool TrySplitPair(RangeEvent entered, ActorId player, out RangeSubjectSnapshot playerSnap, out RangeSubjectSnapshot otherSnap)
    {
        if (entered.First.Actor == player)
        {
            (playerSnap, otherSnap) = (entered.First, entered.Second);
            return true;
        }
        if (entered.Second.Actor == player)
        {
            (playerSnap, otherSnap) = (entered.Second, entered.First);
            return true;
        }
        (playerSnap, otherSnap) = (default, default);
        return false;
    }

    private static Spot SuggestedSpotFor(in Spot playerAt, in Spot otherAt, float minStandOff)
    {
        Vector3 fromOther = Flat(playerAt.Feet - otherAt.Feet);
        float dist = fromOther.Length();
        if (dist >= 0.01f)
            return new Spot(playerAt.Place, playerAt.Feet, Facing.Yaw(-fromOther / dist));
        Vector3 back = -Facing.Forward(playerAt.Yaw);
        return new Spot(playerAt.Place, playerAt.Feet + back * minStandOff, Facing.Yaw(-back));
    }

    private static Vector3 ApproachDirection(in Spot playerAt, in Spot otherAt)
    {
        Vector3 fromOther = Flat(playerAt.Feet - otherAt.Feet);
        return fromOther.LengthSquared() >= 1e-4f
            ? Vector3.Normalize(fromOther)
            : -Facing.Forward(playerAt.Yaw);
    }

    private static Vector3 Flat(Vector3 v) => v with { Y = 0 };
}
