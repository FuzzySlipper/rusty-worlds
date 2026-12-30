using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Roads;

/// <summary>
/// Unit tests for W4a (#13143): <see cref="Journeys.CouldCome"/>, <see cref="ICrossingRules.AlsoFits"/>,
/// <see cref="ITravelRules.RefusesToGo"/>, and <see cref="RoadMeetings"/> (offer/landing lifecycle, pass on going on,
/// approach-side placement, forced ambush refusal, save/restore of open offers only, and inspector output).
/// </summary>
public sealed class RoadMeetingsTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private const double Speed = Carters.Speed;

    [Fact]
    public void CouldCome_checks_ground_and_driver_room_without_mutating_state_and_matches_Step()
    {
        MeetingRig rig = new();
        ActorId driver = rig.Game.Ledger.Know(ActorOrigin.Named("driver"));
        Journey wagon = rig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, driver);

        // Ground not ready -> CouldCome is false and mutates nothing.
        rig.Game.Near = _ => false;
        Assert.False(rig.Journeys.CouldCome(wagon));
        Assert.False(wagon.InPlay);
        Assert.Empty(rig.CameJourneys);
        Assert.Equal(Presence.Away, rig.Roster.PresenceOf(driver));

        // Ground ready, but driver room blocked -> CouldCome is false and mutates nothing.
        rig.Game.Near = _ => true;
        rig.DriverHasRoom = false;
        Assert.False(rig.Journeys.CouldCome(wagon));
        Assert.False(wagon.InPlay);
        Assert.Empty(rig.CameJourneys);
        Assert.Equal(Presence.Away, rig.Roster.PresenceOf(driver));

        // Even if Step(0) tried and failed with NoRoom (setting Again > played), BackToTheRoad resets Again so next Step(0) succeeds immediately.
        rig.Journeys.Step(0);
        Assert.False(wagon.InPlay);
        rig.Journeys.BackToTheRoad();

        // Ground ready and driver has room -> CouldCome is true (still without bringing into play), then Step(0) brings into play.
        rig.DriverHasRoom = true;
        Assert.True(rig.Journeys.CouldCome(wagon));
        Assert.False(wagon.InPlay);
        Assert.Equal(Presence.Away, rig.Roster.PresenceOf(driver));

        rig.Journeys.Step(0);
        Assert.True(wagon.InPlay);
        Assert.Single(rig.CameJourneys);
        Assert.Equal(Presence.Awake, rig.Roster.PresenceOf(driver));
        Assert.True(rig.Journeys.CouldCome(wagon));

        // Once ended, CouldCome is false.
        Assert.True(rig.Journeys.End(wagon));
        Assert.False(rig.Journeys.CouldCome(wagon));
    }

    [Fact]
    public void Contact_offer_halts_at_exact_moment_and_going_on_in_any_way_passes_with_no_duplicate_offer()
    {
        foreach (string action in (string[])["pass", "resume", "reverse", "reroute", "wait"])
        {
            MeetingRig rig = new();
            ActorId driver = rig.Game.Ledger.Know(ActorOrigin.Named("driver"));
            rig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, driver);
            rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);
            rig.WatchPlayerWagon(range: 4);
            rig.Policy = _ => MeetingDecision.Offer("You meet the wagon.");

            // Single huge advance stops at the exact contact moment (40 m vs 44 m at t = 28.572) with zero advance past it.
            TravelStep step = rig.Travel.Advance(100_000);
            Assert.Equal(Passing.Stopped, step.Outcome);
            Assert.Equal(TravelPhase.Paused, rig.Travel.Phase);
            Assert.Equal(MeetingPhase.Offered, rig.Meetings.Phase);
            Assert.NotNull(rig.Meetings.Offer);
            double contactAt = rig.Meetings.Offer!.At;
            Assert.Equal(contactAt, rig.Clock.Now, 9);
            Assert.Equal("wagon", rig.Meetings.Offer.Journey);
            Assert.Equal(1, rig.OfferedCount);
            Assert.Equal(0, rig.PassedCount);

            // While paused at the offer, Advance passes zero time.
            Assert.Equal(0d, rig.Travel.Advance(50).Elapsed);
            Assert.Equal(contactAt, rig.Clock.Now, 9);

            // Going on in any way answers the offer as a pass and never triggers a second offer inside the same contact.
            switch (action)
            {
                case "pass":
                    Assert.True(rig.Meetings.Pass());
                    Assert.Equal(MeetingPhase.None, rig.Meetings.Phase);
                    Assert.Null(rig.Meetings.Offer);
                    Assert.True(rig.Travel.Resume());
                    break;
                case "resume":
                    Assert.True(rig.Travel.Resume());
                    break;
                case "reverse":
                    Assert.Null(rig.Travel.Reverse(resume: true));
                    break;
                case "reroute":
                    double here = rig.Travel.Metres!.Value;
                    Assert.Null(rig.Travel.Reroute([new RouteLeg(RoadTests.Bent, here, 0, RoadDirection.Backward)], resume: true));
                    break;
                case "wait":
                    Assert.Null(rig.Travel.Wait(5));
                    break;
            }

            Assert.Equal(MeetingPhase.None, rig.Meetings.Phase);
            Assert.Null(rig.Meetings.Offer);
            Assert.Null(rig.Meetings.Read());
            Assert.Equal(1, rig.PassedCount);

            // Advancing past the contact emits no second offer!
            rig.Travel.Advance(100);
            Assert.Equal(1, rig.OfferedCount);
            Assert.Null(rig.Meetings.Offer);
        }
    }

    [Fact]
    public void Pass_decision_and_non_player_or_on_foot_contacts_do_not_open_offers()
    {
        MeetingRig rig = new();
        ActorId driver = rig.Game.Ledger.Know(ActorOrigin.Named("driver"));
        ActorId courier = rig.Game.Ledger.Know(ActorOrigin.Named("courier"));
        rig.Journeys.SetOut("wagon", RoadTests.Bent, 1.0, driver);
        rig.Journeys.SetOut("courier", RoadTests.Bent, 2.0, courier);
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);

        RoadSubject player = RoadSubject.Of("player", rig.Travel);
        RoadSubject wagon = RoadSubject.Of("wagon", rig.Journeys, "wagon");
        RoadSubject fast = RoadSubject.Of("courier", rig.Journeys, "courier");

        // Watch two NPCs AND player vs wagon, with policy returning Pass for player vs wagon.
        rig.Ranges.Watch(new RangeWatch("wagon:courier", wagon, fast, range: 4, kind: "contact"));
        rig.Ranges.Watch(new RangeWatch("player:wagon", player, wagon, range: 4, kind: "contact"));
        int policyCalls = 0;
        rig.Policy = ev =>
        {
            policyCalls++;
            Assert.Equal("player:wagon", ev.WatchId);
            return MeetingDecision.Pass;
        };

        rig.Travel.Advance(100);
        Assert.Equal(TravelPhase.Arrived, rig.Travel.Phase);
        Assert.Equal(1, policyCalls);
        Assert.Equal(0, rig.OfferedCount);
        Assert.Null(rig.Meetings.Offer);

        // Step down onto foot; contacts while on foot are ignored.
        Assert.Null(rig.Travel.StepDown());
        rig.FinishLanding();
        Assert.False(rig.Travel.IsActive);
        rig.Meetings.ContactEntered(new RangeEvent("player:wagon", "contact", RangeEventKind.Enter, rig.Clock.Now, 4, 1,
            new RangeSubjectSnapshot("player", rig.Player, rig.Travel.Where(), null),
            new RangeSubjectSnapshot("wagon", driver, rig.Travel.Where(), null)));
        Assert.Equal(1, policyCalls);
        Assert.Null(rig.Meetings.Offer);
    }

    [Fact]
    public void Landing_checks_both_player_and_driver_room_before_moving_anyone_and_retries_cleanly()
    {
        MeetingRig rig = new() { LoadSteps = 2 };
        ActorId driver = rig.Game.Ledger.Know(ActorOrigin.Named("driver"));
        ActorId guard = rig.Game.Ledger.Know(ActorOrigin.Named("guard-1"));
        Journey wagon = rig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, driver, guard);
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);
        rig.WatchPlayerWagon(range: 4);
        rig.Policy = _ => MeetingDecision.Offer("Meet wagon.");

        rig.Travel.Advance(100);
        Assert.Equal(MeetingPhase.Offered, rig.Meetings.Phase);
        double contactAt = rig.Clock.Now;
        Spot abandonedBefore = rig.Roster.Where(rig.Player)!.Value;

        // 1. Player has room, but driver has NO room -> Crossings fails with NoRoom(Who: driver), nobody moves!
        rig.PlayerHasRoom = true;
        rig.DriverHasRoom = false;
        Assert.Null(rig.Meetings.Meet());
        Assert.Equal(MeetingPhase.Landing, rig.Meetings.Phase);
        Assert.True(rig.Travel.HoldsLoading);

        // Save & reload MID-LOAD while driver still has no room: landing stays in flight and still fails with NoRoom(driver)!
        rig = rig.Reload();
        Assert.Equal(MeetingPhase.Landing, rig.Meetings.Phase);
        Assert.True(rig.Travel.IsSteppingDown);
        Assert.True(rig.Travel.HoldsLoading);
        rig.DriverHasRoom = false;

        rig.FinishLanding();
        Assert.True(rig.Travel.IsActive);
        Assert.Equal(MeetingPhase.Offered, rig.Meetings.Phase);
        Assert.Equal(TripOutcome.NoRoom, rig.Meetings.LastFailure?.How);
        Assert.Equal(driver, rig.Meetings.LastFailure?.Who);
        Assert.Equal(contactAt, rig.Clock.Now, 9);
        Assert.Equal(abandonedBefore, rig.Roster.Where(rig.Player)!.Value);
        Assert.Equal(Presence.Away, rig.Roster.PresenceOf(driver));
        Assert.False(rig.Journeys.TryGet("wagon", out Journey? w) && w.InPlay);
        Assert.Equal(0, rig.MetCount);

        // 2. Player has NO room -> fails with NoRoom(Who: player), nobody moves!
        rig.PlayerHasRoom = false;
        rig.DriverHasRoom = true;
        Assert.Null(rig.Meetings.Meet());
        rig.FinishLanding();
        Assert.True(rig.Travel.IsActive);
        Assert.Equal(MeetingPhase.Offered, rig.Meetings.Phase);
        Assert.Equal(TripOutcome.NoRoom, rig.Meetings.LastFailure?.How);
        Assert.Equal(rig.Player, rig.Meetings.LastFailure?.Who);
        Assert.Equal(contactAt, rig.Clock.Now, 9);

        // 3. Both player and driver have room, even if guard has NO room -> meeting succeeds, player & driver land, guard comes later!
        rig.PlayerHasRoom = true;
        rig.DriverHasRoom = true;
        rig.GuardHasRoom = false;
        Assert.Null(rig.Meetings.Meet());
        rig.FinishLanding();

        Assert.False(rig.Travel.IsActive);
        Assert.Equal(MeetingPhase.None, rig.Meetings.Phase);
        Assert.Null(rig.Meetings.Offer);
        Assert.Null(rig.Meetings.Read());
        Assert.Equal(contactAt, rig.Clock.Now, 9);
        Assert.Equal(1, rig.MetCount);
        Assert.True(rig.Journeys.TryGet("wagon", out Journey? liveWagon) && liveWagon.InPlay);
        Assert.Equal(Presence.Awake, rig.Roster.PresenceOf(driver));
        Assert.Equal(Presence.Away, rig.Roster.PresenceOf(guard));
        // Guard comes later once room opens (as Journeys does today).
        rig.GuardHasRoom = true;
        rig.Journeys.Step(1.5, 1);
        rig.Roster.Step(rig.Clock.Now);
        Assert.Equal(Presence.Awake, rig.Roster.PresenceOf(guard));
    }

    [Fact]
    public void MeetNow_ambush_lands_immediately_and_refuses_going_on_via_RefusesToGo_if_blocked()
    {
        MeetingRig rig = new() { LoadSteps = 1 };
        ActorId driver = rig.Game.Ledger.Know(ActorOrigin.Named("driver"));
        rig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, driver);
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);
        rig.WatchPlayerWagon(range: 4);
        rig.Policy = _ => MeetingDecision.MeetNow("Ambushed on the road!");
        rig.DriverHasRoom = false;

        // Single advance stops at contact and immediately begins step-down landing.
        TravelStep step = rig.Travel.Advance(100);
        Assert.Equal(Passing.Stopped, step.Outcome);
        Assert.Equal(MeetingPhase.Landing, rig.Meetings.Phase);
        Assert.True(rig.Meetings.Offer!.Forced);
        double contactAt = rig.Clock.Now;

        // Blocked landing keeps forced offer open; going on in any way, Pass(), and ordinary StepDown() are ALL refused!
        rig.FinishLanding();
        Assert.Equal(MeetingPhase.Offered, rig.Meetings.Phase);
        Assert.Equal("Ambushed on the road!", rig.Meetings.WhyNotGo);
        Assert.Equal("Ambushed on the road!", rig.Travel.WhyNotGo());

        // Pass() cannot dismiss a forced offer!
        Assert.False(rig.Meetings.Pass());
        Assert.Equal(MeetingPhase.Offered, rig.Meetings.Phase);
        Assert.Equal("Ambushed on the road!", rig.Meetings.WhyNotGo);
        Assert.Equal(0, rig.PassedCount);

        // Ordinary Travel.StepDown() (default or explicit spot) cannot bypass a forced meeting!
        Assert.Equal("Ambushed on the road!", rig.Travel.StepDown());
        Assert.Equal("Ambushed on the road!", rig.Travel.StepDown(new Spot("heath", Vector3.Zero)));
        Assert.False(rig.Travel.IsSteppingDown);
        Assert.True(rig.Travel.IsActive);
        Assert.Equal(MeetingPhase.Offered, rig.Meetings.Phase);

        Assert.False(rig.Travel.Resume(out string? resumeWhy));
        Assert.Equal("Ambushed on the road!", resumeWhy);
        Assert.Equal("Ambushed on the road!", rig.Travel.Reverse(resume: true));
        Assert.Equal("Ambushed on the road!", rig.Travel.Wait(5));
        double here = rig.Travel.Metres!.Value;
        Assert.Equal("Ambushed on the road!", rig.Travel.Reroute([new RouteLeg(RoadTests.Bent, here, 0, RoadDirection.Backward)], resume: true));
        Assert.Equal(contactAt, rig.Clock.Now, 9);
        Assert.NotNull(rig.Meetings.Offer);

        // Once room clears, Meet succeeds and lands cleanly.
        rig.DriverHasRoom = true;
        Assert.Null(rig.Meetings.Meet());
        rig.FinishLanding();
        Assert.False(rig.Travel.IsActive);
        Assert.Equal(MeetingPhase.None, rig.Meetings.Phase);
        Assert.Null(rig.Meetings.WhyNotGo);
        Assert.Equal(1, rig.MetCount);
        Assert.Equal(0, rig.PassedCount);
        Assert.Equal(contactAt, rig.Clock.Now, 9);
    }

    [Theory]
    [InlineData("wait")]
    [InlineData("reverse")]
    [InlineData("reroute")]
    [InlineData("resume-from-waiting")]
    public void Going_on_before_first_advance_preserves_newly_due_meeting_offer_until_answered(string command)
    {
        MeetingRig rig = new();
        ActorId driver = rig.Game.Ledger.Know(ActorOrigin.Named("driver"));
        rig.Policy = _ => MeetingDecision.Offer("You meet the wagon.");

        if (command == "resume-from-waiting")
        {
            // Player starts waiting at 1 m before the wagon sets out at 0 m, so contact is due at t = 0 during Resume's settlement.
            Assert.Null(rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, startMetres: 1, paused: true));
            Assert.Null(rig.Travel.Wait(10));
            rig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, driver);
            rig.WatchPlayerWagon(range: 4);

            Assert.False(rig.Travel.Resume(out string? stopped));
            Assert.Equal("You meet the wagon.", stopped);
        }
        else
        {
            // Wagon at 0 m, player sets out moving at 1 m (within 4 m) and calls Wait/Reverse/Reroute before the first Advance.
            rig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, driver);
            Assert.Null(rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed, startMetres: 1));
            rig.WatchPlayerWagon(range: 4);

            string? stopped = command switch
            {
                "wait" => rig.Travel.Wait(10),
                "reverse" => rig.Travel.Reverse(resume: true),
                "reroute" => rig.Travel.Reroute([new RouteLeg(RoadTests.Bent, 1, 84, RoadDirection.Forward)], resume: true),
                _ => throw new ArgumentOutOfRangeException(nameof(command)),
            };
            Assert.Equal("You meet the wagon.", stopped);
        }

        // First call settled the newly due contact and preserved the offer for the player to see — did NOT silently pass it!
        Assert.Equal(TravelPhase.Paused, rig.Travel.Phase);
        Assert.Equal(MeetingPhase.Offered, rig.Meetings.Phase);
        Assert.NotNull(rig.Meetings.Offer);
        Assert.Equal(0d, rig.Clock.Now, 9);
        Assert.Equal(1, rig.OfferedCount);
        Assert.Equal(0, rig.PassedCount);

        // Issuing the command a second time (now that the optional offer is already visible) counts as a pass and proceeds!
        switch (command)
        {
            case "wait":
                Assert.Null(rig.Travel.Wait(10));
                Assert.Equal(TravelPhase.Waiting, rig.Travel.Phase);
                break;
            case "reverse":
                Assert.Null(rig.Travel.Reverse(resume: true));
                Assert.Equal((TravelPhase.Moving, RoadDirection.Backward), (rig.Travel.Phase, rig.Travel.Course!.Value.Direction));
                break;
            case "reroute":
                Assert.Null(rig.Travel.Reroute([new RouteLeg(RoadTests.Bent, 1, 84, RoadDirection.Forward)], resume: true));
                Assert.Equal(TravelPhase.Moving, rig.Travel.Phase);
                break;
            case "resume-from-waiting":
                Assert.True(rig.Travel.Resume(out string? refusal));
                Assert.Null(refusal);
                Assert.Equal(TravelPhase.Moving, rig.Travel.Phase);
                break;
        }
        Assert.Equal(MeetingPhase.None, rig.Meetings.Phase);
        Assert.Null(rig.Meetings.Offer);
        Assert.Equal(1, rig.PassedCount);
    }

    [Fact]
    public void RefusesToGo_blocks_SetOut_overloads_without_touching_journeys_or_clock()
    {
        MeetingRig rig = new();
        ActorId driver = rig.Game.Ledger.Know(ActorOrigin.Named("driver"));
        Journey wagon = rig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, driver);
        rig.Game.Near = _ => true;
        rig.Journeys.Step(0);
        Assert.True(wagon.InPlay);

        rig.SettingOutRefusal = "A blow is under way.";
        Assert.Equal("A blow is under way.", rig.Travel.WhyNotGo());
        Assert.Equal("A blow is under way.", rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed));
        Assert.Equal("A blow is under way.", rig.Travel.SetOut([new RouteLeg(RoadTests.Bent, 0, 28, RoadDirection.Forward)], Speed));
        Assert.False(rig.Travel.IsActive);
        Assert.True(wagon.InPlay); // BackToTheRoad was NOT called!
        Assert.Equal(0d, rig.Clock.Now);

        // Once threat clears, SetOut succeeds and puts live wagons back on the road.
        rig.SettingOutRefusal = null;
        Assert.Null(rig.Travel.WhyNotGo());
        Assert.Null(rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed));
        Assert.True(rig.Travel.IsActive);
        Assert.False(wagon.InPlay);
    }

    [Fact]
    public void Approach_side_helper_and_coincident_standoff_keep_player_on_approach_side_facing_contact()
    {
        MeetingRig rig = new() { MinimumStandOff = 2.0f };
        ActorId driver = rig.Game.Ledger.Know(ActorOrigin.Named("driver"));
        rig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, driver);
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);
        rig.WatchPlayerWagon(range: 4);
        rig.Policy = _ => MeetingDecision.Offer("Meet wagon.");

        rig.Travel.Advance(100);
        MeetingOffer offer = rig.Meetings.Offer!;

        // Player approached from north (Z = -16) toward wagon at (Z = -12) along leg 2 (X = 28).
        Assert.True(rig.Meetings.IsOnApproachSide(offer.SuggestedSpot));
        Assert.True(rig.Meetings.IsOnApproachSide(new Spot("heath", new Vector3(26.5f, 0, -15f))));
        // Far side behind the wagon (Z = -8, south of Z = -12) is rejected!
        Assert.False(rig.Meetings.IsOnApproachSide(new Spot("heath", new Vector3(28f, 0, -8f))));
        // Different place is rejected!
        Assert.False(rig.Meetings.IsOnApproachSide(new Spot("other", offer.SuggestedSpot.Feet)));
        // SuggestedSpot faces toward OtherAt (south, +Z -> yaw = pi).
        Vector3 facing = Facing.Forward(offer.SuggestedSpot.Yaw);
        Vector3 toOther = Vector3.Normalize((offer.OtherAt.Feet - offer.SuggestedSpot.Feet) with { Y = 0 });
        Assert.True(Vector3.Dot(facing, toOther) > 0.99f);

        // Coincident contact (0 m apart): steps back by MinimumStandOff on approach side.
        MeetingRig overlapRig = new(minimumStandOff: 2.5f);
        ActorId d2 = overlapRig.Game.Ledger.Know(ActorOrigin.Named("driver"));
        overlapRig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, d2);
        overlapRig.Travel.SetOut(RoadTests.Bent, RoadDirection.Forward, Speed); // starts at 0 m facing +X, same spot as wagon!
        overlapRig.WatchPlayerWagon(range: 4);
        overlapRig.Policy = _ => MeetingDecision.Offer("Overlap.");
        overlapRig.Travel.Advance(0.01);

        MeetingOffer overlap = overlapRig.Meetings.Offer!;
        Assert.Equal(-2.5f, overlap.SuggestedSpot.Feet.X, 3);
        Assert.True(overlapRig.Meetings.IsOnApproachSide(overlap.SuggestedSpot));
        Assert.False(overlapRig.Meetings.IsOnApproachSide(new Spot("heath", new Vector3(2f, 0, 0))));
    }

    [Fact]
    public void Save_and_restore_persists_only_open_offer_and_inspector_explains_offer_and_landing()
    {
        MeetingRig rig = new() { LoadSteps = 2 };
        ActorId driver = rig.Game.Ledger.Know(ActorOrigin.Named("driver"));
        rig.Journeys.SetOut("wagon", RoadTests.Bent, Speed, driver);
        rig.Travel.SetOut(RoadTests.Bent, RoadDirection.Backward, Speed);
        rig.WatchPlayerWagon(range: 4);
        rig.Policy = _ => MeetingDecision.Offer("You meet the wagon.");

        // Before contact: Read() is null.
        Assert.Null(rig.Meetings.Read());

        rig.Travel.Advance(100);
        Assert.NotNull(rig.Meetings.Read());
        Inspector inspector = new(rig.Roster, rig.Game.Ledger, who => rig.Game.Ledger.OriginOf(who).Name, t => $"{t:0.###}s", () => rig.Player, [rig.Travel, rig.Meetings]);
        Assert.Contains(inspector.Of(rig.Player).Lines, l => l.Line.Contains("stopped to decide whether to meet wagon", StringComparison.Ordinal));

        // Reload at open offer: offer preserved, zero time elapsed.
        rig = rig.Reload();
        Assert.Equal(MeetingPhase.Offered, rig.Meetings.Phase);
        Assert.NotNull(rig.Meetings.Read());
        Assert.Equal("wagon", rig.Meetings.Offer!.Journey);

        // Start landing -> Inspector reports stepping down -> reload -> finishes cleanly -> Read() is null on foot.
        Assert.Null(rig.Meetings.Meet());
        Inspector landingInspector = new(rig.Roster, rig.Game.Ledger, who => rig.Game.Ledger.OriginOf(who).Name, t => $"{t:0.###}s", () => rig.Player, [rig.Travel, rig.Meetings]);
        Assert.Contains(landingInspector.Of(rig.Player).Lines, l => l.Line.Contains("stepping down to meet wagon", StringComparison.Ordinal));
        rig = rig.Reload();
        Assert.Equal(MeetingPhase.Landing, rig.Meetings.Phase);
        rig.FinishLanding();

        Assert.False(rig.Travel.IsActive);
        Assert.Equal(MeetingPhase.None, rig.Meetings.Phase);
        Assert.Null(rig.Meetings.Read());
    }

    private sealed class MeetingRig : IJourneyRules, ITravelRules, IRangeRules, IMeetingRules, ICrossingRules, ITimeRules
    {
        private readonly double pace;
        private readonly int loadSteps;
        private bool landingReady;
        private int landingTicks;
        private bool hasLanding;

        public MeetingRig(double pace = 1, int loadSteps = 0, MeetingRigSave? saved = null, float minimumStandOff = 2.0f)
        {
            (this.pace, this.loadSteps) = (pace, loadSteps);
            Game = new Hamlet(saved?.Ledger, saved?.Clock.Now ?? 0)
            {
                Kinds =
                {
                    ["player"] = (10, new Body(Hamlet.Person)),
                    ["driver"] = (10, new Body(Hamlet.Person)),
                    ["guard-1"] = (10, new Body(Hamlet.Person)),
                    ["courier"] = (10, new Body(Hamlet.Person)),
                },
                Directs = (who, moment) => Journeys!.Where(who, moment),
                Near = _ => false,
            };
            Game.FindsRoom = (who, near, _) =>
            {
                string name = Game.Ledger.OriginOf(who).Name;
                if (name == "driver" && !DriverHasRoom) return null;
                if (name == "guard-1" && !GuardHasRoom) return null;
                return near;
            };
            Player = Game.Ledger.Know(ActorOrigin.Named("player"));
            Roster = Game.Roster;
            Atlas atlas = new();
            atlas.Outermost("heath");
            Edges edges = new(atlas, Roster);
            Crossings = new Crossings(Player, atlas, Roster, edges, this);
            Journeys = new Journeys(Game.Ledger, Roster, this);

            Clock = new Clock(this,
            [
                new Steady("people", stretch =>
                {
                    if (stretch.Doing is null) Roster.Lived(stretch.To);
                    else Roster.Pass(stretch.To);
                }),
                new Due("travel", () => Travel?.NextAt, at => Travel!.SettleAt(at)),
                new Due("journeys", () => Journeys.NextAt, Journeys.SettleAt),
                new Due("ranges", () => Ranges?.NextAt, at => Ranges!.SettleAt(at)),
            ], saved?.Clock ?? new ClockState(0)) { Pace = pace };

            Travel = new RoadTravel(Player, Roster, Clock, Crossings, this, Journeys);
            Ranges = new RoadRanges(Clock, this);
            Meetings = new RoadMeetings(Travel, Clock, this, Journeys) { MinimumStandOff = minimumStandOff };

            if (saved is not null) Journeys.Restore(saved.Journeys, _ => RoadTests.Bent);
            Spot start = Game.Ledger.WhereaboutsOf(Player)?.Spot ?? new Spot("heath", Vector3.Zero);
            Roster.Send(Player, Whereabouts.At(start));
            Roster.Step(Roster.Now);
            if (saved is not null)
            {
                Travel.Restore(saved.Travel, _ => RoadTests.Bent);
                Ranges.Restore(saved.Ranges);
                Meetings.Restore(saved.Meeting);
            }
        }

        public Hamlet Game { get; }
        public Roster Roster { get; }
        public ActorId Player { get; }
        public Crossings Crossings { get; }
        public Journeys Journeys { get; }
        public Clock Clock { get; }
        public RoadTravel Travel { get; }
        public RoadRanges Ranges { get; }
        public RoadMeetings Meetings { get; }

        public int LoadSteps { get; init; }
        public float MinimumStandOff { get; init; } = 2.0f;
        public bool PlayerHasRoom { get; set; } = true;
        public bool DriverHasRoom { get; set; } = true;
        public bool GuardHasRoom { get; set; } = true;
        public string? SettingOutRefusal { get; set; }
        public Func<RangeEvent, MeetingDecision>? Policy { get; set; }
        public List<string> CameJourneys { get; } = [];
        public int OfferedCount { get; private set; }
        public int PassedCount { get; private set; }
        public int MetCount { get; private set; }

        public string? HeldBy => Travel.HoldsLoading ? "loading" : Travel.HoldsPlay ? "travelling" : null;

        public void WatchPlayerWagon(double range)
        {
            RoadSubject player = RoadSubject.Of("player", Travel);
            RoadSubject wagon = RoadSubject.Of("wagon", Journeys, "wagon");
            Ranges.Watch(new RangeWatch("player:wagon", player, wagon, range, kind: "contact"));
        }

        public void FinishLanding()
        {
            for (int i = 0; i < 20 && (Travel.IsSteppingDown || Crossings.UnderWay is not null); i++)
            {
                Travel.ContinueLanding();
                Crossings.Step();
            }
        }

        public MeetingRig Reload()
        {
            MeetingRigSave save = new(Game.Ledger.Read(), Clock.Read(), Journeys.Read(), Travel.Read(), Ranges.Read(), Meetings.Read());
            string text = JsonSerializer.Serialize(save, Json);
            MeetingRigSave loaded = JsonSerializer.Deserialize<MeetingRigSave>(text, Json)!;
            MeetingRig next = new(pace, Math.Max(loadSteps, LoadSteps), loaded, MinimumStandOff)
            {
                LoadSteps = Math.Max(loadSteps, LoadSteps),
                PlayerHasRoom = PlayerHasRoom,
                DriverHasRoom = DriverHasRoom,
                GuardHasRoom = GuardHasRoom,
                SettingOutRefusal = SettingOutRefusal,
                Policy = Policy,
            };
            foreach (RangeWatch old in Ranges.Watches)
            {
                RoadSubject first = old.First.Id == "player" ? RoadSubject.Of("player", next.Travel) : old.First;
                RoadSubject second = old.Second.Id == "wagon" ? RoadSubject.Of("wagon", next.Journeys, "wagon") : old.Second;
                next.Ranges.Watch(new RangeWatch(old.Id, first, second, old.Range, old.Kind, old.ExitRange, old.CheckEveryMetres));
            }
            return next;
        }

        public IReadOnlyList<Vector3>? WayBack(Journey journey, Vector3 from, Vector3 to) => [];
        public bool MayPass(RoadCourse course, Gate gate, double moment) => true;
        public bool MayPass(Journey journey, Gate gate, double moment) => true;
        public Rolled Roll(Journey journey, double from, double to) => Rolled.There;
        public bool StaysInTheWay(Journey journey, string what) => false;
        public Takeover? TakesOver(Journey journey, double moment) => null;
        public void Came(Journey journey) => CameJourneys.Add(journey.Name);
        public void Arrived(Journey journey, double moment) { }
        public void Ended(Journey journey, in Spot stands, double moment) { }

        public string? RefusesToGo(bool settingOut) => settingOut ? SettingOutRefusal : Meetings.WhyNotGo;

        public void SteppedDown(in Spot landed)
        {
            Game.Near = _ => true;
            Journeys.Step(0);
            Roster.Step(Clock.Now);
        }

        public void Entered(RangeEvent entered) => Meetings.ContactEntered(entered);
        public void Exited(RangeEvent exited) => Meetings.ContactExited(exited);

        public MeetingDecision OnContact(RangeEvent entered) => Policy?.Invoke(entered) ?? MeetingDecision.Pass;
        public void Offered(MeetingOffer offer) => OfferedCount++;
        public void Passed(MeetingOffer offer) => PassedCount++;
        public void Met(MeetingOffer offer, in Spot landed) => MetCount++;

        public string? Refuses(Trip trip) => null;

        public IGetsReady MakeReady(Trip trip)
        {
            int steps = Math.Max(loadSteps, LoadSteps);
            hasLanding = true;
            landingTicks = 0;
            landingReady = steps == 0;
            Game.Near = _ => landingReady;
            return new RigReady(this, steps);
        }

        public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => PlayerHasRoom ? near : null;
        public ActorId? AlsoFits(Trip trip, IReadOnlyList<Arrival> taken) => Meetings.AlsoFits(trip);
        public Spot Settles(in Traveller who, in Spot found) => found;

        private sealed class RigReady(MeetingRig rig, int steps) : IGetsReady
        {
            public Readiness Look()
            {
                if (!rig.hasLanding) return Readiness.Never("Replaced.");
                if (!rig.landingReady && ++rig.landingTicks >= steps) rig.landingReady = true;
                return rig.landingReady ? Readiness.Ready : Readiness.NotYet;
            }

            public void Arrived()
            {
                rig.hasLanding = false;
                rig.Game.Near = _ => true;
            }

            public void LetGo()
            {
                rig.hasLanding = false;
                rig.landingReady = false;
                rig.Game.Near = _ => false;
            }
        }
    }

    private sealed record MeetingRigSave(
        LedgerState<Kept, string> Ledger,
        ClockState Clock,
        IReadOnlyList<JourneyState> Journeys,
        TravelState? Travel,
        IReadOnlyList<RangePairState> Ranges,
        MeetingOffer? Meeting);
}
