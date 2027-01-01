using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Wagon;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Roads;

namespace Crossroads.Tests.Playing;

/// <summary>
/// Crossroads reference proofs for #13394 (Agent-native QA loop on Playing):
/// 1. <c>street</c>: taking an owned item and crossing a doorway through Channel 1 blind observation/action loop with
///    Channel 2 ground-truth inspection, continuous invariant oracles, Use/pack parity, and deterministic repro replay.
/// 2. <c>wagon</c> (<c>wagon-sightings</c>): blind agent following a stale dispatch report to an empty road with zero
///    live-position leakage into Channel 1 observations, actions, or refusals.
/// </summary>
public sealed class AgentQaLoopTests
{
    private const float Step = 1f / 60f;

    [Fact]
    public void Street_owned_item_and_doorway_agree_across_use_pack_and_blind_agent_with_invariants()
    {
        QaRepro? captured = null;
        (bool ReachedStall, bool ReachedDoor, double TookTake, bool Minded, string Pack, Mark? BreadMark, ulong StallRemaining, bool GuardWitnessedTheft, Attitude? GuardAttitude, bool DoorOpen, Vector3 Feet) blindOutcome = default;
        (bool ReachedStall, bool ReachedDoor, double TookTake, bool Minded, string Pack, Mark? BreadMark, ulong StallRemaining, bool GuardWitnessedTheft, Attitude? GuardAttitude, bool DoorOpen, Vector3 Feet) usePackOutcome = default;

        // 1. Run via Channel 1 blind AgentSession + Channel 2 QaRunner with all standard continuous oracles enabled.
        WithScene("street", stage =>
        {
            Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
            using QaRunner runner = MakeStreetRunner(stage, street);

            // Before opening inn-door, indoor things (like the bed) are hidden behind walls/door — zero leakage!
            Observation start = runner.Observe();
            Assert.Equal(("street", InputFocusMode.World), (start.Scene, start.Focus.Mode));
            Assert.DoesNotContain(start.Sees, one => one.Name == "bed");
            Assert.DoesNotContain(start.Actions, a => a.Target == "bed");

            // Walk to the shop's market stall, open it, and inspect the owned bread (Minded == true).
            QaStepResult toStall = runner.Run("go stall", () => stage.Step(Step), "req-go-stall");
            Assert.Equal(RequestOutcome.Completed, toStall.Action.Request.Outcome);
            Assert.Empty(toStall.Violations);
            bool reachedStall = runner.Observe().Actions.Any(a => a.Command == "search stall" && a.Available);
            Assert.True(reachedStall);

            QaStepResult searched = runner.Run("search stall", () => stage.Step(Step), "req-search-stall");
            Assert.Equal(RequestOutcome.Completed, searched.Action.Request.Outcome);
            Assert.Empty(searched.Violations);

            // Blind observation shows open screen focus on stall search and offers "take bread" as available & Minded (the shop's).
            Observation atStall = runner.Observe();
            Assert.Equal(InputFocusMode.Screen, atStall.Focus.Mode);
            AvailableAction takeBread = Assert.Single(atStall.Actions, a => a.Command == "take bread");
            Assert.True(takeBread.Available);
            Assert.True(takeBread.Minded);

            // Take 1 owned bread from the stall; verify idempotent retry via same requestId does not double-take.
            QaStepResult taken = runner.Run("take bread 1", () => stage.Step(Step), "req-take-bread");
            Assert.Equal(RequestOutcome.Completed, taken.Action.Request.Outcome);
            Assert.Empty(taken.Violations);
            Assert.Equal(RequestOutcome.Completed, runner.Agent.Status("req-take-bread").Outcome);
            ActionResult duplicateRetry = runner.Agent.Act("take bread 1", () => stage.Step(Step), "req-take-bread");
            Assert.True(duplicateRetry.Duplicate);

            // Pack reflects the taken bread marked as shop's (not yours), and Channel 2 truth verifies stock conservation + theft-specific witness state.
            QaStepResult packStep = runner.Run("pack", () => stage.Step(Step), "req-pack");
            Assert.Contains("bread", packStep.Action.Answer.Came ?? "", StringComparison.OrdinalIgnoreCase);
            QaTruth afterTake = runner.Truth()!;
            Assert.Contains(afterTake.Stock, s => s.Holder == "player" && s.Item == "bread" && s.Count == 1 && s.Mark == "shop:No");
            Assert.Contains(afterTake.Stock, s => s.Holder == "stall" && s.Item == "bread" && s.Count == 13);
            string playerDeedMatter = street.DayUniforms!.MatterOf("player");
            bool guardWitnessedTheft = afterTake.Witnesses.Any(w => w.Witness == Night.Guard && w.Subject == playerDeedMatter && w.Knows.EndsWith(":stole", StringComparison.Ordinal));
            TakenAs guardTaken = street.DayUniforms.TakenFor(Night.Guard, "player", street.Played);
            Assert.True(guardWitnessedTheft);
            Assert.Equal((TakenKind.Deed, Attitude.Hostile), (guardTaken.Kind, guardTaken.Attitude));

            Mark? breadMark = BreadMarkInPack(street);
            ulong stallRemaining = StallBreadCount(street);

            // Cross the doorway into the inn: go inn-door -> open inn-door -> wait 1 -> go bed.
            Assert.Empty(runner.Run("go inn-door", () => stage.Step(Step), "req-go-door").Violations);
            bool reachedDoor = runner.Observe().Actions.Any(a => a.Command == "open inn-door" && a.Available && !a.Minded);
            Assert.True(reachedDoor);
            Assert.Empty(runner.Run("open inn-door", () => stage.Step(Step), "req-open-door").Violations);
            Assert.Empty(runner.Run("wait 1", () => stage.Step(Step), "req-wait-door").Violations);
            Assert.Empty(runner.Run("go bed", () => stage.Step(Step), "req-go-bed").Violations);

            Observation insideInn = runner.Observe();
            Assert.Contains(insideInn.Sees, one => one.Name == "bed");
            Assert.Empty(runner.Violations);

            blindOutcome = (
                reachedStall,
                reachedDoor,
                taken.Action.Answer.Took,
                takeBread.Minded,
                street.Carries(street.Player),
                breadMark,
                stallRemaining,
                guardWitnessedTheft,
                guardTaken.Attitude,
                !street.Opening("inn-door").Shut,
                stage.Player.Feet);

            captured = runner.CaptureRepro();
        });

        // 2. Compare against actual Use-key (Pointing + UseKey.Update) and Search/pack controls on a fresh identical street scene:
        //    exercises real pointing reach, UseKey tap-to-open, Search quantity selection, UseKey tap-refusal + hold-to-steal,
        //    Search.ShowPack inspection, theft-specific witness knowledge, and UseKey tap-to-open on inn-door.
        WithScene("street", stage =>
        {
            Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
            Typist typist = new(stage);
            stage.Typist = typist;
            Crossroads.Scenes.Hands hands = stage.Hands!;
            Search search = hands.Search!;

            Assert.Null(typist.Do("go stall", () => stage.Step(Step)).Refused);

            // Real pointing & reach check on the market stall.
            stage.Player.LookAt(StreetMap.Stall.Centre);
            hands.Pointing.Look(stage.Player.Gaze);
            bool reachedStall = hands.Pointing.At?.Id == "stall" && hands.Pointing.Offered.Any(u => u.Verb.Name == "search" && u.WhyNot is null);
            Assert.True(reachedStall);

            // Real UseKey tap opens the stall in the Search screen.
            Assert.Null(hands.Key.Update(isDown: true, 0));
            Assert.Null(hands.Key.Update(isDown: false, 0));
            Assert.Equal((true, "stall"), (search.IsOpen, search.Showing));

            // Verify Search selects the stall's bread and marks taking as Minded.
            Assert.Equal("bread", search.Line?.Name);
            Use offeredTake = search.Offered[search.Doing];
            Assert.Equal(("take", true), (offeredTake.Verb.Name, offeredTake.Minded));

            // Dial portion down to 1 loaf using the Search UI quantity control.
            search.More(-(int)(search.Many - 1));
            Assert.Equal(1ul, search.Many);

            // Real permission check through UseKey inside Search: a tap on a Minded steal is refused and transfers nothing!
            Assert.Null(hands.Key.Update(isDown: true, 0));
            Refusal? tapRefusal = hands.Key.Update(isDown: false, 0);
            Assert.Equal(RefusalKind.AgainstTheRules, tapRefusal?.Kind);
            Assert.Equal(14ul, StallBreadCount(street));

            // Real hold on UseKey inside Search begins the timed steal of 1 bread!
            double beforeTake = stage.Played;
            Assert.Null(hands.Key.Update(isDown: true, 0));
            Assert.Null(hands.Key.Update(isDown: true, hands.Key.HoldFor));
            Assert.Null(hands.Key.Update(isDown: false, 0));
            while (street.Uses.Busy(street.Player) || stage.Play.BusyWith is not null) stage.Step(Step);
            double tookTake = Math.Round(stage.Played - beforeTake, 3);

            // Close stall search and inspect the stolen bread through the real pack control (Search.ShowPack).
            search.Close();
            Assert.Null(search.ShowPack());
            Assert.Equal((true, (string?)null), (search.IsOpen, search.Showing));
            SearchLine packBread = Assert.Single(search.Own, line => line.Name == "bread");
            Assert.Equal(1ul, packBread.Lot.Count);
            search.Close();

            string packSummary = street.Carries(street.Player);
            Mark? breadMark = BreadMarkInPack(street);
            ulong stallRemaining = StallBreadCount(street);
            string playerDeedMatter = street.DayUniforms!.MatterOf("player");
            bool guardWitnessedTheft = street.DayKnowledge!.Of(Night.Guard, street.Played)
                .Any(l => l.Account.Matter == playerDeedMatter && l.Account.What.EndsWith(":stole", StringComparison.Ordinal));
            TakenAs guardTaken = street.DayUniforms.TakenFor(Night.Guard, "player", street.Played);
            Assert.True(guardWitnessedTheft);
            Assert.Equal((TakenKind.Deed, Attitude.Hostile), (guardTaken.Kind, guardTaken.Attitude));

            // Cross inn-door via real pointing + UseKey tap (door's primary use is open, unminded).
            Assert.Null(typist.Do("go inn-door", () => stage.Step(Step)).Refused);
            stage.Player.LookAt(StreetMap.InnDoor.Box.Centre);
            hands.Pointing.Look(stage.Player.Gaze);
            bool reachedDoor = hands.Pointing.At?.Id == "inn-door" && hands.Pointing.Offered.Count > 0 && hands.Pointing.Offered[0] is { Verb.Name: "open", Minded: false, WhyNot: null };
            Assert.True(reachedDoor);
            Assert.Null(hands.Key.Update(isDown: true, 0));
            Assert.Null(hands.Key.Update(isDown: false, 0));
            Assert.Null(typist.Do("wait 1", () => stage.Step(Step)).Refused);
            Assert.Null(typist.Do("go bed", () => stage.Step(Step)).Refused);

            usePackOutcome = (
                reachedStall,
                reachedDoor,
                tookTake,
                offeredTake.Minded,
                packSummary,
                breadMark,
                stallRemaining,
                guardWitnessedTheft,
                guardTaken.Attitude,
                !street.Opening("inn-door").Shut,
                stage.Player.Feet);
        });

        Assert.Equal(usePackOutcome.ReachedStall, blindOutcome.ReachedStall);
        Assert.Equal(usePackOutcome.ReachedDoor, blindOutcome.ReachedDoor);
        Assert.Equal(usePackOutcome.Minded, blindOutcome.Minded);
        Assert.Equal(usePackOutcome.TookTake, blindOutcome.TookTake);
        Assert.Equal(usePackOutcome.Pack, blindOutcome.Pack);
        Assert.Equal(usePackOutcome.BreadMark, blindOutcome.BreadMark);
        Assert.Equal(usePackOutcome.StallRemaining, blindOutcome.StallRemaining);
        Assert.Equal(usePackOutcome.GuardWitnessedTheft, blindOutcome.GuardWitnessedTheft);
        Assert.Equal(usePackOutcome.GuardAttitude, blindOutcome.GuardAttitude);
        Assert.Equal(usePackOutcome.DoorOpen, blindOutcome.DoorOpen);
        Assert.True(Vector3.Distance(usePackOutcome.Feet, blindOutcome.Feet) < 0.05f,
            $"Expected matching doorway crossing position; use={usePackOutcome.Feet}, blind={blindOutcome.Feet}");

        // 3. Deterministic repro replay on a fresh street scene matches 100% with zero violations and zero observation diffs.
        Assert.NotNull(captured);
        QaRepro roundTripped = QaRepro.FromJson(captured!.ToJson());
        Assert.Contains("take bread 1", roundTripped.ToScript(), StringComparison.Ordinal);
        Assert.Contains("open inn-door", roundTripped.ToScript(), StringComparison.Ordinal);

        WithScene("street", stage =>
        {
            Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
            using QaRunner replayRunner = MakeStreetRunner(stage, street);
            QaReplayResult replay = replayRunner.Replay(roundTripped, () => stage.Step(Step));
            Assert.True(replay.Matched, replay.FirstDiff is { } d ? $"Diff at step {d.Step} ({d.Command}) field '{d.Difference}': expected {d.Expected}, actual {d.Actual}" : "Replay violations found.");
            Assert.Null(replay.FirstDiff);
            Assert.Empty(replay.Violations);
        });
    }

    [Fact]
    public void Wagon_sightings_blind_agent_follows_stale_report_to_empty_road_without_live_leaks()
    {
        QaRepro? captured = null;

        WithScene("wagon", stage =>
        {
            WagonGame wagon = ((WagonScene)stage.Scene).Game;

            using QaRunner runner = new(
                stage,
                metadata: new QaRunMetadata("Crossroads", "dev", "local", "wagon", Seed: "wagon-sightings"),
                agentOptions: new AgentSessionOptions
                {
                    Focus = () => stage.Opened is string open ? FocusState.OnScreen(open) : null,
                    Reports = () =>
                    {
                        float yaw = stage.Player.YawDegrees * MathF.PI / 180f;
                        return
                        [
                            .. wagon.Sightings.KnownBy("player", wagon.Clock.Now)
                                .Select(record => Reported.From(record, wagon.Clock.Now, stage.Player.Feet, yaw)),
                        ];
                    },
                },
                truth: () =>
                {
                    double liveMetres = wagon.Way?.At(wagon.Clock.Now) ?? -1;
                    Spot? liveSpot = wagon.Way?.SpotAt(liveMetres);
                    return new QaTruth(stage.Played)
                    {
                        Actors = QaTruth.ReadActors(wagon.Roster, wagon.NameOf),
                        Extra = new Dictionary<string, string>
                        {
                            ["wagon-live-metres"] = Math.Round(liveMetres, 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                            ["wagon-live-heading"] = liveSpot is Spot s ? WagonSightings.HeadingName(s.Yaw) : "unknown",
                        },
                    };
                },
                oracles: QaOracles.Standard());

            // 1. At start, blind agent sees the wagon heading east.
            Observation start = runner.Observe();
            Assert.Contains(start.Sees, one => one.Name == "wagon");

            // 2. Wait 30 s until the wagon is well north behind the bend hedgerow (unseen from both start and dispatch).
            QaStepResult waited = runner.Run("wait 30", () => stage.Step(Step), "w1");
            Assert.Empty(waited.Violations);
            Observation afterLost = runner.Observe();
            Assert.DoesNotContain(afterLost.Sees, one => one.Name == "wagon");
            Assert.Contains(afterLost.Changes, c => c.Said.Contains("lose sight of the wagon", StringComparison.OrdinalIgnoreCase));

            // 3. Walk to the dispatch post and read the scout's dated dispatch (from 00:15 heading east).
            Assert.Empty(runner.Run("go dispatch", () => stage.Step(Step), "w2").Violations);
            Assert.Empty(runner.Run("read dispatch", () => stage.Step(Step), "w3").Violations);

            Observation afterDispatch = runner.Observe();
            Assert.DoesNotContain(afterDispatch.Sees, one => one.Name == "wagon");
            Assert.Contains(afterDispatch.Changes, c => c.Said.Contains("00:15", StringComparison.Ordinal) && c.Said.Contains("east", StringComparison.OrdinalIgnoreCase));

            // Channel 1 reports carry the scout's stale dispatch with explicit age and source.
            Reported dispatchReport = Assert.Single(afterDispatch.Reports, r => r.Kind == "report" && r.Matter == WagonMap.Wagon);
            Assert.Equal(("dispatch", "scout", "read", 15.0), (dispatchReport.Source, dispatchReport.BeganBy, dispatchReport.How, dispatchReport.EventAt));
            Assert.True(dispatchReport.AgeSeconds > 5.0);

            // Channel 2 ground truth confirms the wagon has ALREADY rounded the bend and is northbound far away!
            QaTruth truthAfterDispatch = runner.Truth()!;
            double liveMetres = double.Parse(truthAfterDispatch.Extra["wagon-live-metres"], System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(liveMetres > 28.0, $"Expected wagon past bend (>28 m), got {liveMetres} m.");
            Assert.Equal("north", truthAfterDispatch.Extra["wagon-live-heading"]);

            // Strictly verify ZERO live-position leakage in Channel 1 serialized JSON:
            // neither the live northbound heading of the wagon nor its live road metres appear anywhere in reports/you/changes!
            string blindJson = afterDispatch.ToJson();
            Assert.DoesNotContain(truthAfterDispatch.Extra["wagon-live-metres"], blindJson, StringComparison.Ordinal);
            Assert.DoesNotContain("heading north", blindJson, StringComparison.OrdinalIgnoreCase);

            // 4. Blind agent follows the stale eastbound report to the bend -> finds an empty road & dated wheel tracks!
            Assert.Empty(runner.Run("go bend", () => stage.Step(Step), "w4").Violations);
            Observation atBend = runner.Observe();
            Assert.DoesNotContain(atBend.Sees, one => one.Name == "wagon");
            Assert.Contains(atBend.Changes, c => c.Said.Contains("tracks from 00:20 heading north", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(atBend.Reports, r => r.Kind == "trail" && r.Matter == WagonMap.Wagon && r.AgeSeconds > 0);
            Assert.Empty(runner.Violations);

            captured = runner.CaptureRepro();
        });

        // Verify repro round-trips and exports a valid script.
        Assert.NotNull(captured);
        string script = QaRepro.FromJson(captured!.ToJson()).ToScript();
        Assert.Contains("read dispatch", script, StringComparison.Ordinal);
        Assert.Contains("go bend", script, StringComparison.Ordinal);
    }

    private static QaRunner MakeStreetRunner(Stage stage, Crossroads.Street.Street street)
    {
        string[] knownContainers = ["stall", "basket", "bag", "barrel", "chest", "shelf", "ring", "hatch", Crossroads.Street.Street.CrateLowerId, Crossroads.Street.Street.CrateUpperId];
        string[] witnessHolders = [Night.Guard, "keeper", "neighbour"];

        return new QaRunner(
            stage,
            metadata: new QaRunMetadata("Crossroads", "dev", "local", "street", Seed: "street-qa-1"),
            agentOptions: new AgentSessionOptions
            {
                Focus = () => stage.Opened is string open ? FocusState.OnScreen(open) : null,
            },
            truth: () =>
            {
                List<(string Holder, HoldsThings Container)> containers = [];
                foreach (string id in knownContainers)
                {
                    if (street.Contents.TryGet(id, out HoldsThings? box)) containers.Add((id, box));
                }
                foreach (ActorId actorId in street.Roster.Here)
                {
                    if (street.Roster.TryGet(actorId, out Actor? actor) && Contents.PackOf(actor) is HoldsThings pack)
                    {
                        containers.Add((street.NameOf(actorId), pack));
                    }
                }
                return new QaTruth(stage.Played)
                {
                    Stock = QaTruth.ReadStock(containers, id => id.Value),
                    Carried = street.Carrying is Carrying carrying
                        ? QaTruth.ReadCarrying(carrying, street.Things, street.Roster, street.NameOf)
                        : [],
                    Actors = QaTruth.ReadActors(street.Roster, street.NameOf),
                    Witnesses = street.DayKnowledge is { } knowledge
                        ? QaTruth.ReadWitnesses(knowledge, witnessHolders, stage.Played)
                        : [],
                };
            },
            oracles: QaOracles.Standard(street.Contents.Histories));
    }

    private static Mark? BreadMarkInPack(Crossroads.Street.Street street)
    {
        if (!street.Roster.TryGet(street.Player, out Actor? player) || Contents.PackOf(player) is not HoldsThings pack) return null;
        Lot bread = pack.Lots.FirstOrDefault(l => l.Item == StreetGoods.Bread.Id);
        return bread.Count == 0 ? null : street.Whose.MarkOf(bread);
    }

    private static ulong StallBreadCount(Crossroads.Street.Street street) =>
        street.Contents.TryGet("stall", out HoldsThings? stall)
            ? stall.Lots.Where(l => l.Item == StreetGoods.Bread.Id).Aggregate(0ul, (sum, lot) => sum + lot.Count)
            : 0;

    private static void WithScene(string scene, Action<Stage> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), scene);
            stage.Play.Waits = true;
            test(stage);
        });
    }
}
