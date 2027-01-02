using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Reading;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Walking;

namespace RustyWorlds.Tests.Playing;

public sealed class AgentQaLoopTests
{
    private static readonly Vector3 South = new(0, 0, 6);
    private static readonly Vector3 BehindWall = new(3, 0, -4);

    [Fact]
    public void Observation_serializes_structured_snapshot_focus_holds_and_refusals() => YardGame.Play(South, game =>
    {
        // Place an unnamed wolf in view (too far to strike) and a hidden one behind the wall.
        game.Yard.Put("secret-wolf-alpha", new(0, 0, 2), sort: "wolf");
        game.Yard.Put("secret-wolf-hidden", BehindWall, sort: "wolf");

        FocusState? explicitFocus = null;
        using AgentSession agent = new(game, options: new AgentSessionOptions
        {
            Focus = () => explicitFocus,
        });

        Observation initial = agent.Observe();
        Assert.Equal(("yard", 0.0, InputFocusMode.World, true), (initial.Scene, initial.Played, initial.Focus.Mode, initial.Focus.AcceptsWorldActions));
        Assert.Equal(1, initial.Sequence);

        // Player-known name is assigned on first sight ("wolf-1"), never leaking internal IDs or hidden targets.
        Shown seenWolf = Assert.Single(initial.Sees);
        Assert.Equal("wolf-1", seenWolf.Name);
        Assert.Empty(initial.Knows);

        // By default, RefusalKind.TooFar actions are pruned (go <target> already tells the agent to walk closer).
        Assert.DoesNotContain(initial.Actions, a => a.Command == "strike wolf-1");

        AvailableAction goWolf = Assert.Single(initial.Actions, a => a.Command == "go wolf-1");
        Assert.True(goWolf.Available);

        // Opting into IncludeTooFarActions = true surfaces distance refusals explicitly.
        using (AgentSession verbose = new(game, game.Typist, new AgentSessionOptions { IncludeTooFarActions = true }))
        {
            Observation full = verbose.Peek();
            AvailableAction strikeFar = Assert.Single(full.Actions, a => a.Command == "strike wolf-1");
            Assert.Equal(("strike", "wolf-1", false, RefusalKind.TooFar), (strikeFar.Verb, strikeFar.Target, strikeFar.Available, strikeFar.RefusalKind));
            Assert.False(string.IsNullOrWhiteSpace(strikeFar.Refused));
        }

        // JSON serialization round-trip preserves structure and leaks zero hidden identifiers.
        string json = initial.ToJson();
        Assert.DoesNotContain("secret-wolf-alpha", json, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-wolf-hidden", json, StringComparison.Ordinal);
        Observation roundTripped = Observation.FromJson(json);
        Assert.Equal(initial.Scene, roundTripped.Scene);
        Assert.Equal(initial.Focus, roundTripped.Focus);
        Assert.Equal(initial.Sees.Count, roundTripped.Sees.Count);
        Assert.Equal(initial.Actions.Count, roundTripped.Actions.Count);

        // Screen focus, modal hold, and loading focus are surfaced cleanly without spending time.
        explicitFocus = FocusState.OnScreen("pack");
        Observation screenObs = agent.Observe();
        Assert.Equal((InputFocusMode.Screen, "pack", false, 0.0), (screenObs.Focus.Mode, screenObs.Focus.Screen, screenObs.Focus.AcceptsWorldActions, game.Played));

        explicitFocus = null;
        game.Asks = true;
        Observation modalObs = agent.Observe();
        Assert.Equal((InputFocusMode.Modal, "a question", "a question", 0.0), (modalObs.Focus.Mode, modalObs.Focus.Screen, modalObs.Holds.HeldBy, game.Played));
        game.Asks = false;

        game.Loads = true;
        Observation loadingObs = agent.Observe();
        Assert.Equal((InputFocusMode.Loading, false, 0, 0.0), (loadingObs.Focus.Mode, loadingObs.Focus.AcceptsWorldActions, loadingObs.Actions.Count, game.Played));
        game.Loads = false;

        // Walk up to wolf-1 and inspect mid-blow holds without completing the blow.
        agent.Act("go wolf-1", game.Step);
        Observation closeObs = agent.Observe();
        AvailableAction strikeNear = Assert.Single(closeObs.Actions, a => a.Command == "strike wolf-1");
        Assert.True(strikeNear.Available);

        agent.Begin("strike wolf-1", "req-blow");
        agent.Go(1, game.Step);
        Observation midBlow = agent.Peek();
        Assert.Equal("your blow", midBlow.Holds.BusyWith);
        Assert.True(midBlow.Holds.Any);
        Assert.Contains("your blow", midBlow.Holds.UnderWay);

        while (agent.UnderWay) agent.Go(1, game.Step);
        agent.Finish();
        Assert.Null(agent.Observe().Holds.BusyWith);
    });

    [Fact]
    public void Observing_spends_zero_game_time_and_never_drops_unread_events() => YardGame.Play(South, game =>
    {
        using AgentSession agent = new(game);
        double startPlayed = game.Played;

        // Multiple zero-time observations spend zero game time.
        Observation o1 = agent.Observe();
        Observation o2 = agent.Peek();
        Observation o3 = agent.ObserveSince(0);
        Assert.Equal(startPlayed, game.Played);
        Assert.Equal((1, 2, 3), (o1.Sequence, o2.Sequence, o3.Sequence));
        Assert.Empty(o1.Changes);

        // Schedule two distinct happenings during a 0.5 s wait.
        bool firstFired = false, secondFired = false;
        game.Each = played =>
        {
            if (!firstFired && played >= 0.15)
            {
                firstFired = true;
                game.Yard.Tell("rain", why: "begins");
            }
            if (!secondFired && played >= 0.35)
            {
                secondFired = true;
                game.Yard.Tell("bell");
            }
        };

        ActionResult waited = agent.Act("wait 0.5", game.Step);
        double afterWait = game.Played;
        Assert.Equal(2, waited.Answer.Happened.Count);
        Assert.Equal(2, waited.Observation.Changes.Count);

        // Act preserves unread events so a subsequent Observe() never drops them!
        Assert.Equal(2, agent.UnreadEventCount);

        // Peeking repeatedly does NOT spend time and does NOT drop unread events.
        Observation peek1 = agent.Peek();
        Observation peek2 = agent.Observe(acknowledge: false);
        Assert.Equal(afterWait, game.Played);
        Assert.Equal(["It begins to rain.", "The bell rings."], peek1.Changes.Select(c => c.Said));
        Assert.Equal(["It begins to rain.", "The bell rings."], peek2.Changes.Select(c => c.Said));
        Assert.Equal(2, agent.UnreadEventCount);

        // Acknowledging observation delivers all unread events once and advances the cursor, still at zero time.
        Observation acked = agent.Observe(acknowledge: true);
        Assert.Equal(afterWait, game.Played);
        Assert.Equal(2, acked.Changes.Count);
        Assert.Equal(0, agent.UnreadEventCount);

        // Next Observe sees no duplicate changes, while ObserveSince(0) still reads history non-destructively.
        Assert.Empty(agent.Observe().Changes);
        Assert.Equal(2, agent.ObserveSince(0).Changes.Count);
        Assert.Equal(afterWait, game.Played);
    });

    [Fact]
    public void Request_status_tracks_unknown_in_progress_completed_refused_and_prevents_double_execution() => YardGame.Play(South, game =>
    {
        int ringCount = 0;
        game.Actions.Add(new("ring", "Rings the yard bell once.", _ =>
        {
            ringCount++;
            game.Yard.Tell("bell");
        }));

        using AgentSession agent = new(game);

        // Unknown request returns Unknown at zero game time.
        RequestStatus unknown = agent.Status("never-sent");
        Assert.Equal((RequestOutcome.Unknown, 0.0), (unknown.Outcome, game.Played));
        Assert.Contains("\"outcome\":\"unknown\"", unknown.ToJson(), StringComparison.Ordinal);

        // In-progress request status while walking.
        string walkId = agent.Begin("go north 4", "req-walk-1");
        Assert.Equal("req-walk-1", walkId);
        agent.Go(3, game.Step);
        RequestStatus inProgress = agent.Status("req-walk-1");
        Assert.Equal(RequestOutcome.InProgress, inProgress.Outcome);
        Assert.Equal("go north 4", inProgress.Command);
        Assert.True(inProgress.Took > 0);

        while (agent.UnderWay) agent.Go(1, game.Step);
        ActionResult walkDone = agent.Finish();
        Assert.Equal(RequestOutcome.Completed, walkDone.Request.Outcome);
        Assert.Equal(RequestOutcome.Completed, agent.Status("req-walk-1").Outcome);
        Assert.NotNull(agent.Status("req-walk-1").ObservationSequence);

        // Refused request records Refused status and zero elapsed time.
        double beforeBad = game.Played;
        ActionResult bad = agent.Act("strike bear", game.Step, "req-bad-1");
        Assert.Equal((RequestOutcome.Refused, beforeBad), (bad.Request.Outcome, game.Played));
        Assert.Equal(RefusalKind.NothingByThatName, agent.Status("req-bad-1").Refused?.Kind);

        // Uncertain delivery retry: resending the same requestId returns cached result and does NOT execute twice!
        ActionResult first = agent.Act("ring", game.Step, "req-ring-once");
        ActionResult retry = agent.Act("ring", game.Step, "req-ring-once");
        Assert.False(first.Duplicate);
        Assert.True(retry.Duplicate);
        Assert.Equal(1, ringCount);
        Assert.Equal(first.Request, retry.Request);

        // Reusing an existing requestId for a different command is rejected loudly.
        Assert.Throws<InvalidOperationException>(() => agent.Act("wait 0.1", game.Step, "req-ring-once"));
    });

    [Fact]
    public void Automatic_request_ids_skip_caller_supplied_ids_and_keep_statuses_independent() => YardGame.Play(South, game =>
    {
        using AgentSession agent = new(game);

        // Caller explicitly claims "req-1" before any implicit request ID has been generated.
        ActionResult explicitLook = agent.Act("look", game.Step, "req-1");
        Assert.Equal(("req-1", RequestOutcome.Completed, false), (explicitLook.Request.RequestId, explicitLook.Request.Outcome, explicitLook.Duplicate));

        // Next implicit request with a different command must NOT collide with "req-1" and throw.
        ActionResult implicitWait = agent.Act("wait 0.1", game.Step);
        Assert.NotEqual("req-1", implicitWait.Request.RequestId);
        Assert.Equal((RequestOutcome.Completed, false), (implicitWait.Request.Outcome, implicitWait.Duplicate));

        // Next implicit request repeating the same command "look" must also receive a fresh unused ID and complete cleanly.
        ActionResult implicitLook = agent.Act("look", game.Step);
        Assert.NotEqual("req-1", implicitLook.Request.RequestId);
        Assert.NotEqual(implicitWait.Request.RequestId, implicitLook.Request.RequestId);
        Assert.Equal((RequestOutcome.Completed, false), (implicitLook.Request.Outcome, implicitLook.Duplicate));

        // All three request statuses remain independently queryable.
        Assert.Equal(("look", RequestOutcome.Completed), (agent.Status("req-1").Command, agent.Status("req-1").Outcome));
        Assert.Equal(("wait 0.1", RequestOutcome.Completed), (agent.Status(implicitWait.Request.RequestId).Command, agent.Status(implicitWait.Request.RequestId).Outcome));
        Assert.Equal(("look", RequestOutcome.Completed), (agent.Status(implicitLook.Request.RequestId).Command, agent.Status(implicitLook.Request.RequestId).Outcome));
    });

    [Fact]
    public void Unread_events_are_never_evicted_when_kept_events_limit_is_exceeded() => YardGame.Play(South, game =>
    {
        // Tight history limit (KeptEvents = 1) must apply ONLY to already-acknowledged history, never dropping unread notices.
        using AgentSession agent = new(game, options: new AgentSessionOptions { KeptEvents = 1 });

        bool firstFired = false, secondFired = false;
        game.Each = played =>
        {
            if (!firstFired && played >= 0.15)
            {
                firstFired = true;
                game.Yard.Tell("rain", why: "begins");
            }
            if (!secondFired && played >= 0.35)
            {
                secondFired = true;
                game.Yard.Tell("bell");
            }
        };

        ActionResult waited = agent.Act("wait 0.5", game.Step);
        Assert.Equal(["It begins to rain.", "The bell rings."], waited.Answer.Happened.Select(c => c.Said));
        Assert.Equal(["It begins to rain.", "The bell rings."], waited.Observation.Changes.Select(c => c.Said));
        Assert.Equal(2, agent.UnreadEventCount);

        // Both unread events survive Peek() and Observe() until acknowledged.
        Assert.Equal(["It begins to rain.", "The bell rings."], agent.Peek().Changes.Select(c => c.Said));
        Observation acked = agent.Observe(acknowledge: true);
        Assert.Equal(["It begins to rain.", "The bell rings."], acked.Changes.Select(c => c.Said));
        Assert.Equal(0, agent.UnreadEventCount);

        // Once acknowledged, the retained history trims cleanly to KeptEvents (1), keeping the newest acknowledged event.
        Assert.Empty(agent.Observe().Changes);
        Assert.Equal(["The bell rings."], agent.ObserveSince(0).Changes.Select(c => c.Said));
    });

    [Fact]
    public void Blind_player_chasing_stale_report_to_empty_spot_sees_zero_live_position_leaks() => YardGame.Play(South, game =>
    {
        // Hidden target starts and moves entirely behind the wall; player never sees it directly.
        Vector3 hiddenLiveFeet = new(6.5f, 0, -5.5f);
        game.Yard.Put("raider-leader-secret", hiddenLiveFeet, sort: "raider");

        // Stale secondhand dispatch claims the raider was at (0, 0, 2) heading east at t=15 (before moving behind wall).
        Spot staleSpot = new("yard", new(0, 0, 2), MathF.PI / 2);
        SightingRecord staleDispatch = new(
            Observer: "player",
            Matter: "raider",
            What: "spotted heading east",
            Kind: SightingKind.Report,
            EventAt: 15,
            LearnedAt: 35,
            FreshAt: 15,
            How: How.Read,
            Began: "scout",
            From: "dispatch",
            Sure: Sure.Fairly,
            Where: staleSpot,
            Within: 18f,
            GiveOrTake: 5,
            AccountNumber: 1);

        // Channel 2 ground truth knows the hidden raider's real position, unforecast storm, and guard belief.
        using QaRunner runner = new(
            game,
            agentOptions: new AgentSessionOptions
            {
                Reports = () => [Reported.From(staleDispatch, now: 35 + game.Played, playerFeet: game.Feet, playerYaw: game.Yaw)],
            },
            truth: () => new QaTruth(game.Played)
            {
                Actors =
                [
                    new QaActorTruth("player", "yard", game.Feet),
                    new QaActorTruth("raider-leader-secret", "yard", hiddenLiveFeet),
                ],
                Witnesses = [new QaWitnessTruth("hidden-guard", "player", "suspects-smuggling", game.Played)],
                Extra = new Dictionary<string, string>
                {
                    ["unforecast-storm"] = "hail-in-40s",
                    ["raider-live-z"] = "-5.5",
                },
            },
            oracles: QaOracles.Standard());

        // Channel 1 blind agent inspects observation: sees the stale report with age/source, ZERO hidden live leaks!
        Observation initial = runner.Agent.Observe();
        Reported report = Assert.Single(initial.Reports);
        Assert.Equal(("raider", "report", "dispatch", "scout", "read", 20.0), (report.Matter, report.Kind, report.Source, report.BeganBy, report.How, report.AgeSeconds));
        Assert.NotNull(report.At);
        Assert.Equal("north", report.At!.Wind); // Stale spot (0,0,2) is due north of (0,0,6)

        string initialJson = initial.ToJson();
        Assert.DoesNotContain("raider-leader-secret", initialJson, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden-guard", initialJson, StringComparison.Ordinal);
        Assert.DoesNotContain("suspects-smuggling", initialJson, StringComparison.Ordinal);
        Assert.DoesNotContain("unforecast-storm", initialJson, StringComparison.Ordinal);
        Assert.DoesNotContain("hail-in-40s", initialJson, StringComparison.Ordinal);
        Assert.DoesNotContain("-5.5", initialJson, StringComparison.Ordinal);
        Assert.Empty(initial.Sees);
        Assert.Empty(initial.Knows);

        // Even asking directly for the hidden target in verbs/refusals leaks nothing about its live position!
        QaStepResult askHidden = runner.Run("strike raider", game.Step);
        Assert.Equal(RefusalKind.NothingByThatName, askHidden.Action.Answer.Refused?.Kind);
        Assert.DoesNotContain("north-east", askHidden.Action.Answer.Refused!.Why, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("behind", askHidden.Action.Answer.Refused!.Why, StringComparison.OrdinalIgnoreCase);

        // Blind agent follows the stale report north 4 m to (0, 0, 2) -> finds an empty spot, still zero live leaks!
        QaStepResult chase = runner.Run("go north 4", game.Step);
        Observation atStaleSpot = runner.Agent.Observe();
        Assert.Empty(atStaleSpot.Sees);
        Assert.DoesNotContain("raider-leader-secret", atStaleSpot.ToJson(), StringComparison.Ordinal);
        Assert.DoesNotContain("hidden-guard", atStaleSpot.ToJson(), StringComparison.Ordinal);
        Assert.True(atStaleSpot.Reports.Single().AgeSeconds > 20.0);

        // Meanwhile Channel 2 runner truth sees the real live position, guard belief, and unforecast storm.
        QaTruth truth = runner.Truth()!;
        Assert.Contains(truth.Actors, a => a.Id == "raider-leader-secret" && a.Feet == hiddenLiveFeet);
        Assert.Contains(truth.Witnesses, w => w.Witness == "hidden-guard" && w.Knows == "suspects-smuggling");
        Assert.Equal("hail-in-40s", truth.Extra["unforecast-storm"]);
        Assert.Empty(runner.Violations);
    });

    [Fact]
    public void Item_conservation_oracle_passes_clean_transfers_and_recorded_consumption_but_catches_duplication_and_vanishing() => YardGame.Play(South, game =>
    {
        ulong chestBread = 10, packBread = 0;
        List<QaStockCause> causesThisStep = [];
        int mode = 0; // 0 = clean transfer, 1 = recorded eat, 2 = inject duplicate, 3 = inject vanish

        game.Actions.Add(new("loot", "Moves or consumes bread in the fixture.", _ =>
        {
            causesThisStep.Clear();
            switch (mode)
            {
                case 0: // Clean transfer: 10 -> 7 chest + 3 pack = 10 total.
                    chestBread -= 3;
                    packBread += 3;
                    break;
                case 1: // Recorded consumption: 1 eaten with explicit cause.
                    packBread -= 1;
                    causesThisStep.Add(new("bread", -1, Became.UsedUp));
                    break;
                case 2: // Injected bug: duplicated bread!
                    packBread += 2;
                    break;
                case 3: // Injected bug: vanished bread with no cause!
                    chestBread -= 1;
                    break;
            }
            game.Yard.Tell("bell");
        }));

        using QaRunner runner = new(
            game,
            truth: () => new QaTruth(game.Played)
            {
                Stock =
                [
                    new QaStockEntry("chest", "bread", chestBread),
                    new QaStockEntry("player", "bread", packBread),
                ],
                RecordedCauses = [.. causesThisStep],
            },
            oracles: [QaOracles.ItemConservation()]);

        mode = 0;
        Assert.Empty(runner.Run("loot", game.Step).Violations);

        mode = 1;
        Assert.Empty(runner.Run("loot", game.Step).Violations);

        mode = 2;
        QaStepResult dup = runner.Run("loot", game.Step);
        QaViolation dupViolation = Assert.Single(dup.Violations);
        Assert.Equal("item-conservation", dupViolation.Oracle);
        Assert.Contains("duplicated", dupViolation.Message, StringComparison.OrdinalIgnoreCase);

        mode = 3;
        QaStepResult vanish = runner.Run("loot", game.Step);
        QaViolation vanishViolation = Assert.Single(vanish.Violations);
        Assert.Equal("item-conservation", vanishViolation.Oracle);
        Assert.Contains("vanished", vanishViolation.Message, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void Carrying_oracle_passes_clean_poses_and_catches_orphaned_bodies() => YardGame.Play(South, game =>
    {
        List<QaCarryTruth> carried =
        [
            new("crate-1", CarryPhase.Settled, null, HasBody: true, CarrierPresent: true, TrackedThingExists: true, new(1, 0.5f, 3)),
            new("crate-2", CarryPhase.Held, "player", HasBody: true, CarrierPresent: true, TrackedThingExists: true, new(0, 1.2f, 5)),
        ];

        using QaRunner runner = new(
            game,
            truth: () => new QaTruth(game.Played) { Carried = [.. carried] },
            oracles: [QaOracles.NoOrphanedCarryingBodies()]);

        // Clean state passes with zero violations.
        Assert.Empty(runner.CheckInvariants("clean-start"));

        // Inject 1: Held object whose carrier left / disappeared.
        carried[1] = carried[1] with { CarrierPresent = false };
        QaViolation missingCarrier = Assert.Single(runner.CheckInvariants("carrier-away"));
        Assert.Equal("no-orphaned-carrying-bodies", missingCarrier.Oracle);
        Assert.Contains("missing or away", missingCarrier.Message, StringComparison.OrdinalIgnoreCase);

        // Inject 2: Dynamics body orphaned after tracked world thing vanished.
        carried[1] = carried[1] with { CarrierPresent = true };
        carried[0] = carried[0] with { TrackedThingExists = false };
        QaViolation orphanThing = Assert.Single(runner.CheckInvariants("thing-removed"));
        Assert.Contains("no longer exists", orphanThing.Message, StringComparison.OrdinalIgnoreCase);

        // Inject 3: Airborne object without a live dynamics body.
        carried[0] = carried[0] with { TrackedThingExists = true, Phase = CarryPhase.Airborne, HasBody = false };
        QaViolation noBody = Assert.Single(runner.CheckInvariants("airborne-no-body"));
        Assert.Contains("without a live physics body", noBody.Message, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void Actor_placement_oracle_passes_clean_walk_and_catches_stuck_or_out_of_place_actors() => YardGame.Play(South, game =>
    {
        bool actorOutOfPlace = false;
        Vector3 npcFeet = new(2, 0, 4);

        using QaRunner runner = new(
            game,
            truth: () => new QaTruth(game.Played)
            {
                Actors =
                [
                    new QaActorTruth("player", "yard", game.Feet),
                    new QaActorTruth("npc-1", "yard", npcFeet, OutOfPlace: actorOutOfPlace, Note: actorOutOfPlace ? "outside walkable grid" : null),
                ],
            },
            oracles: [QaOracles.NoStuckOrOutOfPlaceActors(flagPlayerStuck: true)]);

        // Clean walk passes.
        Assert.Empty(runner.Run("go north 2", game.Step).Violations);

        // Inject player getting stuck mid-walk.
        game.Caught = true;
        QaStepResult stuckStep = runner.Run("go north 2", game.Step);
        QaViolation stuckViolation = Assert.Single(stuckStep.Violations);
        Assert.Equal("no-stuck-or-out-of-place-actors", stuckViolation.Oracle);
        Assert.Contains("stuck", stuckViolation.Message, StringComparison.OrdinalIgnoreCase);
        game.Caught = false;

        // Inject an out-of-place NPC + NaN feet.
        actorOutOfPlace = true;
        QaViolation oopViolation = Assert.Single(runner.CheckInvariants("npc-oob"));
        Assert.Contains("out of place", oopViolation.Message, StringComparison.OrdinalIgnoreCase);

        actorOutOfPlace = false;
        npcFeet = new(float.NaN, 0, 0);
        QaViolation nanViolation = Assert.Single(runner.CheckInvariants("npc-nan"));
        Assert.Contains("non-finite", nanViolation.Message, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void Silent_refusal_oracle_passes_explicit_refusals_and_catches_silent_noop_and_empty_reason() => YardGame.Play(South, game =>
    {
        // Buggy action 1: silently ignores the request (no refusal, no time, no state change, no event, no outcome).
        game.Actions.Add(new("shrug", "Silently swallows the request.", _ => { }));
        // Buggy action 2: returns a Refusal with an empty/whitespace reason.
        game.Actions.Add(new("mumble", "Refuses with blank reason.", _ => { })
        {
            Refuses = _ => new Refusal(RefusalKind.AgainstTheRules, "   "),
        });

        using QaRunner runner = new(game, oracles: [QaOracles.NoSilentRefusals()]);

        // Legitimate explicit refusal passes cleanly.
        QaStepResult explicitRefusal = runner.Run("strike bear", game.Step);
        Assert.Equal(RefusalKind.NothingByThatName, explicitRefusal.Action.Answer.Refused?.Kind);
        Assert.Empty(explicitRefusal.Violations);

        // Aside commands like look/help pass cleanly.
        Assert.Empty(runner.Run("look", game.Step).Violations);

        // Injected silent no-op is caught!
        QaStepResult silent = runner.Run("shrug", game.Step);
        QaViolation silentViolation = Assert.Single(silent.Violations);
        Assert.Equal("no-silent-refusals", silentViolation.Oracle);
        Assert.Contains("silently ignored", silentViolation.Message, StringComparison.OrdinalIgnoreCase);

        // Injected empty refusal reason is caught!
        QaStepResult emptyWhy = runner.Run("mumble", game.Step);
        QaViolation emptyViolation = Assert.Single(emptyWhy.Violations);
        Assert.Equal("no-silent-refusals", emptyViolation.Oracle);
        Assert.Contains("empty reason", emptyViolation.Message, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void Repro_captures_replays_identically_and_pinpoints_first_differing_observation()
    {
        QaRepro? captured = null;
        QaRunMetadata meta = new("YardFixture", "0.1.0", "test-build-1", "yard", Seed: "seed-42");

        // 1. Record a baseline multi-step QA run.
        YardGame.Play(South, game =>
        {
            game.Yard.Put("keeper", new(0, 0, 3));
            using QaRunner runner = new(game, meta, oracles: QaOracles.Standard());
            runner.Run("look", game.Step, "s1");
            runner.Run("go keeper", game.Step, "s2");
            runner.Run("strike keeper", game.Step, "s3");
            Assert.Empty(runner.Violations);
            captured = runner.CaptureRepro();
        });

        Assert.NotNull(captured);
        Assert.Equal(3, captured!.Steps.Count);
        Assert.Equal(("YardFixture", "test-build-1", "seed-42"), (captured.Metadata.Game, captured.Metadata.Build, captured.Metadata.Seed));
        Assert.False(string.IsNullOrWhiteSpace(captured.Metadata.StartingState));

        // JSON round-trip and Playing script export work cleanly.
        QaRepro parsed = QaRepro.FromJson(captured.ToJson());
        Assert.Equal(captured.Steps.Count, parsed.Steps.Count);
        string script = parsed.ToScript();
        Assert.Contains("# YardFixture. 0.1.0, build test-build-1.", script, StringComparison.Ordinal);
        Assert.Contains("go keeper", script, StringComparison.Ordinal);
        Assert.Contains("= ", script, StringComparison.Ordinal);

        // 2. Deterministic replay on an identical fresh fixture matches 100%.
        YardGame.Play(South, game =>
        {
            game.Yard.Put("keeper", new(0, 0, 3));
            using QaRunner replayRunner = new(game, meta, oracles: QaOracles.Standard());
            QaReplayResult replay = replayRunner.Replay(parsed, game.Step);
            Assert.True(replay.Matched);
            Assert.Null(replay.FirstDiff);
            Assert.Empty(replay.Violations);
        });

        // 3. Replay on a perturbed fixture (keeper starts 1 m further away) pinpoints the first differing observation!
        YardGame.Play(South, game =>
        {
            game.Yard.Put("keeper", new(0, 0, 2));
            using QaRunner divergedRunner = new(game, meta, oracles: QaOracles.Standard());
            QaReplayResult diverged = divergedRunner.Replay(parsed, game.Step);
            Assert.False(diverged.Matched);
            Assert.NotNull(diverged.FirstDiff);
            Assert.Equal((1, "look", "sees"), (diverged.FirstDiff!.Step, diverged.FirstDiff.Command, diverged.FirstDiff.Difference));
        });
    }

    [Fact]
    public void Navigation_slice_provides_bounded_seen_window_player_blind_frontiers_and_relative_offset() => YardGame.Play(new(4.5f, 0, 6.5f), game =>
    {
        game.Yard.Put("secret-wolf-behind-wall", new(3.5f, 0, -4.5f));
        game.Yard.Put("keeper", new(-4.5f, 0, 6.5f));

        using AgentSession agent = new(game, options: new AgentSessionOptions { MapWindowRadius = 4 });
        Observation start = agent.Observe();
        Assert.NotNull(start.Navigation);
        Assert.Equal(new RelativeOffset(0, 0, 0), start.Navigation!.Offset);
        Assert.NotNull(start.Navigation.Map);
        // Bounded to at most (2 * radius + 1) = 9 rows and columns around the player.
        Assert.InRange(start.Navigation.Map!.Rows.Count, 1, 9);
        Assert.All(start.Navigation.Map.Rows, row => Assert.InRange(row.Length, 0, 9));
        Assert.Contains(start.Navigation.Map.Rows, row => row.Contains('@'));
        // Never leaks unseen entity behind wall.
        Assert.DoesNotContain("secret-wolf-behind-wall", start.ToJson(), StringComparison.Ordinal);

        // With the doorway open, frontiers point north/north-west toward unseen ground beyond the wall.
        Assert.NotEmpty(start.Navigation.Frontiers);
        Assert.Contains(start.Navigation.Frontiers, hint => hint.Wind is "north" or "north-west" or "west");

        // Walking north updates relative offset cleanly (+North = -Z).
        agent.Act("go north 2", game.Step);
        Observation moved = agent.Observe();
        Assert.True(moved.Navigation!.Offset.North > 1.5, $"Expected North > 1.5, got {moved.Navigation.Offset.North}");

        // Loading suppresses Navigation cleanly.
        game.Loads = true;
        Assert.Null(agent.Observe().Navigation);
        game.Loads = false;
    });

    [Fact]
    public void Closed_door_produces_no_frontier_past_shut_wall() => YardGame.Play(new(0, 0, 4), game =>
    {
        game.Doors.Set(1, shut: true);
        using AgentSession agent = new(game);
        Observation obs = agent.Observe();
        Assert.NotNull(obs.Navigation);
        // With the doorway shut, no frontier points due north through the solid wall.
        Assert.DoesNotContain(obs.Navigation!.Frontiers, hint => hint.Wind == "north");
    });

    [Fact]
    public void Actions_budgeting_prunes_too_far_keeps_non_distance_refusals_prioritizes_screen_and_caps_count() => YardGame.Play(South, game =>
    {
        game.Yard.Put("keeper", new(0, 0, 2)); // 4 m away (TooFar for strike, available for go)
        game.Yard.Put("guard", new(2, 0, 2));  // further away
        game.Actions.Add(new("pray", "Prays quietly.", _ => { })
        {
            Refuses = _ => new Refusal(RefusalKind.AgainstTheRules, "Not allowed here."),
        });
        game.Actions.Add(new("choose", "Picks a menu option.", _ => { })
        {
            On = ActsOn.AChoice,
            Choices = () => ["alpha", "beta"],
        });

        FocusState? focus = null;
        using AgentSession agent = new(game, options: new AgentSessionOptions
        {
            Focus = () => focus,
            MaxActions = 4,
            Summary = () => new PlayerInventorySummary(Pack: "bread 1", Worn: "coat"),
        });

        // Journal fallback populates Journal alongside Pack/Worn in Summary.
        game.Journal = new Journal(new SingleTextRules());
        game.Journal.Reads("dispatch-1", 0);
        game.Journal.Add("Check the inn.");

        Observation worldObs = agent.Observe();
        Assert.NotNull(worldObs.Summary);
        Assert.Equal(("bread 1", "coat"), (worldObs.Summary!.Pack, worldObs.Summary.Worn));
        Assert.Contains("1 read (Scout Dispatch)", worldObs.Summary.Journal, StringComparison.Ordinal);
        Assert.Contains("1 note", worldObs.Summary.Journal, StringComparison.Ordinal);

        // TooFar strike actions are omitted, while cap limits total actions and reports OmittedActions.
        Assert.Equal(4, worldObs.Actions.Count);
        Assert.True(worldObs.OmittedActions > 0);
        Assert.DoesNotContain(worldObs.Actions, a => a.RefusalKind == RefusalKind.TooFar);
        // Available actions always precede unavailable ones.
        int lastAvailable = -1, firstUnavailable = int.MaxValue;
        for (int i = 0; i < worldObs.Actions.Count; i++)
        {
            if (worldObs.Actions[i].Available) lastAvailable = i;
            else if (firstUnavailable == int.MaxValue) firstUnavailable = i;
        }
        Assert.True(lastAvailable < firstUnavailable);

        // Without cap, non-distance refusal ("pray") IS preserved while TooFar ("strike keeper") stays pruned.
        using AgentSession uncapped = new(game, game.Typist, new AgentSessionOptions());
        Observation all = uncapped.Peek();
        Assert.Contains(all.Actions, a => a.Command == "pray" && !a.Available && a.RefusalKind == RefusalKind.AgainstTheRules);
        Assert.DoesNotContain(all.Actions, a => a.Command == "strike keeper");
        Assert.Null(all.OmittedActions);

        // In Screen focus, choice actions are prioritized ahead of world target actions.
        focus = FocusState.OnScreen("menu");
        Observation screenObs = agent.Observe();
        Assert.Equal("choose alpha", screenObs.Actions[0].Command);
        Assert.Equal("choose beta", screenObs.Actions[1].Command);
    });

    [Fact]
    public void Action_contract_coherence_oracle_catches_self_contradictory_advertised_verb() => YardGame.Play(South, game =>
    {
        // Buggy verb: passes WouldRefuse during Observe, then refuses on actual execution with no world change.
        bool refuse = false;
        game.Actions.Add(new("fickle", "Advertises available then refuses when executed.", _ => { })
        {
            Refuses = _ => refuse ? new Refusal(RefusalKind.AgainstTheRules, "Changed my mind.") : null,
        });

        using QaRunner runner = new(game, oracles: [QaOracles.ActionContractCoherence()]);
        Observation obs = runner.Observe();
        Assert.Contains(obs.Actions, a => a.Command == "fickle" && a.Available);

        refuse = true;
        QaStepResult step = runner.Run("fickle", game.Step);
        QaViolation violation = Assert.Single(step.Violations);
        Assert.Equal("action-contract-coherence", violation.Oracle);
        Assert.Contains("advertised available=true", violation.Message, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void No_focus_softlock_oracle_catches_zero_action_modal_and_persistent_holds() => YardGame.Play(South, game =>
    {
        game.Asks = true; // Modal hold with zero WhileHeld actions -> immediate focus softlock!
        using QaRunner runner = new(game, oracles: [QaOracles.NoFocusSoftlock(maxHeldSteps: 2)]);

        IReadOnlyList<QaViolation> initial = runner.CheckInvariants("modal-check");
        QaViolation modalSoftlock = Assert.Single(initial);
        Assert.Equal("no-focus-softlock", modalSoftlock.Oracle);
        Assert.Contains("zero available actions", modalSoftlock.Message, StringComparison.OrdinalIgnoreCase);

        // Two consecutive steps while Holds.Any stays true also trips the persistent-hold softlock check.
        runner.Run("look", game.Step);
        QaStepResult second = runner.Run("look", game.Step);
        Assert.Contains(second.Violations, v => v.Oracle == "no-focus-softlock" && v.Message.Contains("Persistent hold", StringComparison.OrdinalIgnoreCase));
    });

    [Fact]
    public void No_leakage_or_raw_ids_oracle_catches_hidden_tokens_witness_beliefs_guids_and_clr_types() => YardGame.Play(South, game =>
    {
        string leakMessage = "";
        game.Actions.Add(new("probe", "Triggers a controllable refusal.", _ => { })
        {
            Refuses = _ => new Refusal(RefusalKind.AgainstTheRules, leakMessage),
        });

        using QaRunner runner = new(
            game,
            truth: () => new QaTruth(game.Played)
            {
                Actors = [new QaActorTruth("raider-leader-secret", "yard", BehindWall)],
                Witnesses = [new QaWitnessTruth("hidden-guard", "player", "player:stole", game.Played)],
                HiddenTokens = ["unforecast-hail-40s"],
            },
            oracles: [QaOracles.NoLeakageOrRawIds(["top-secret-flag"])]);

        // Clean refusal passes with zero violations.
        leakMessage = "You cannot do that here.";
        Assert.Empty(runner.Run("probe", game.Step).Violations);

        // Leaking a hidden token is caught.
        leakMessage = "Blocked because unforecast-hail-40s.";
        Assert.Single(runner.Run("probe", game.Step).Violations, v => v.Oracle == "no-leakage-or-raw-ids");

        // Leaking a Channel 2 witness belief is caught.
        leakMessage = "Guard knows player:stole.";
        Assert.Single(runner.Run("probe", game.Step).Violations, v => v.Oracle == "no-leakage-or-raw-ids");

        // Leaking an unseen internal actor ID is caught.
        leakMessage = "Watch out for raider-leader-secret.";
        Assert.Single(runner.Run("probe", game.Step).Violations, v => v.Oracle == "no-leakage-or-raw-ids");

        // Leaking a raw GUID is caught.
        leakMessage = "Target 12345678-1234-1234-1234-123456789abc refused.";
        Assert.Single(runner.Run("probe", game.Step).Violations, v => v.Oracle == "no-leakage-or-raw-ids");

        // Leaking a CLR type / namespace is caught.
        leakMessage = "Failed on RustyWorlds.Actors.ActorId.";
        Assert.Single(runner.Run("probe", game.Step).Violations, v => v.Oracle == "no-leakage-or-raw-ids");

        // Leaking an explicit oracle forbidden token is caught.
        leakMessage = "Flag top-secret-flag is set.";
        Assert.Single(runner.Run("probe", game.Step).Violations, v => v.Oracle == "no-leakage-or-raw-ids");
    });

    [Fact]
    public void Stuck_walk_reports_player_blind_blocker_or_geometry_hint() => YardGame.Play(South, game =>
    {
        game.Yard.Put("keeper", new(0, 0, 5.2f));
        game.Caught = true;
        Answer nearActor = game.Type("go north 2");
        Assert.Equal(GoingState.Stuck, game.Going.State);
        Assert.Contains("Blocked near keeper", nearActor.Came, StringComparison.Ordinal);

        game.Yard.Things.Clear();
        Answer geometry = game.Type("go north 2");
        Assert.Equal(GoingState.Stuck, game.Going.State);
        Assert.Contains("Blocked by terrain or geometry", geometry.Came, StringComparison.Ordinal);
    });

    [Fact]
    public void While_held_plain_actions_surface_during_holds_and_prevent_focus_softlock() => YardGame.Play(South, game =>
    {
        // Mirrors WagonScene's travel verb: Plain = true, WhileHeld = true, On = ActsOn.AChoice.
        game.Actions.Add(new("journey", "Continues or leaves the journey.", asked =>
        {
            if (asked.To == "leave") game.Asks = false;
        })
        {
            Plain = true,
            WhileHeld = true,
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = () => ["on", "leave"],
        });

        using QaRunner runner = new(game, oracles: [QaOracles.NoFocusSoftlock()]);

        // Outside a hold, Plain = true actions stay omitted from Observation.Actions.
        Observation worldObs = runner.Observe();
        Assert.DoesNotContain(worldObs.Actions, a => a.Verb == "journey");

        // While held, Plain + WhileHeld actions surface as available and prevent a false focus softlock!
        game.Asks = true;
        Observation heldObs = runner.Observe();
        Assert.Equal(InputFocusMode.Modal, heldObs.Focus.Mode);
        Assert.Contains(heldObs.Actions, a => a.Command == "journey on" && a.Available);
        Assert.Contains(heldObs.Actions, a => a.Command == "journey leave" && a.Available);
        Assert.Empty(runner.CheckInvariants("held-with-whileheld-choices"));

        // Executing the advertised exit clears the hold cleanly.
        QaStepResult left = runner.Run("journey leave", game.Step);
        Assert.Equal(RequestOutcome.Completed, left.Action.Request.Outcome);
        Assert.Empty(left.Violations);
        Assert.Equal(InputFocusMode.World, runner.Observe().Focus.Mode);
    });

    [Fact]
    public void Structured_asides_populate_request_status_came_for_help_and_look_target() => YardGame.Play(South, game =>
    {
        game.Yard.Put("keeper", new(0, 0, 3));
        using AgentSession agent = new(game);

        ActionResult helpAll = agent.Act("help", game.Step);
        Assert.Equal(RequestOutcome.Completed, helpAll.Request.Outcome);
        Assert.Contains("strike", helpAll.Request.Came ?? "", StringComparison.OrdinalIgnoreCase);

        ActionResult helpStrike = agent.Act("help strike", game.Step);
        Assert.Contains("Strikes at someone", helpStrike.Request.Came ?? "", StringComparison.OrdinalIgnoreCase);

        ActionResult lookKeeper = agent.Act("look keeper", game.Step);
        Assert.Contains("keeper", lookKeeper.Request.Came ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("north", lookKeeper.Request.Came ?? "", StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void Stuck_walk_oracle_does_not_retrigger_on_subsequent_non_walk_commands() => YardGame.Play(South, game =>
    {
        using QaRunner runner = new(game, oracles: [QaOracles.NoStuckOrOutOfPlaceActors(flagPlayerStuck: true)]);
        game.Caught = true;

        QaStepResult stuck = runner.Run("go north 2", game.Step);
        Assert.Single(stuck.Violations, v => v.Oracle == "no-stuck-or-out-of-place-actors");

        // Subsequent non-walk commands should not re-flag stale GoingState.Stuck.
        QaStepResult lookAfter = runner.Run("look", game.Step);
        Assert.Empty(lookAfter.Violations);
    });

    private sealed class SingleTextRules : IJournalRules
    {
        public Text? Find(string id) => id == "dispatch-1" ? new Text("dispatch-1", "Scout Dispatch", "Wagon seen east.") : null;
    }
}
