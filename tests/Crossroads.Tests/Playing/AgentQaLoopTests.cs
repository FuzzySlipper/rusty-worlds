using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Wagon;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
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
        (double TookTake, bool Minded, string Pack, bool GuardSaw, bool DoorOpen, Vector3 Feet) blindOutcome = default;
        (double TookTake, bool Minded, string Pack, bool GuardSaw, bool DoorOpen, Vector3 Feet) usePackOutcome = default;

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

            // Pack reflects the taken bread marked as shop's (not yours), and Channel 2 truth verifies stock conservation + witness state.
            QaStepResult packStep = runner.Run("pack", () => stage.Step(Step), "req-pack");
            Assert.Contains("bread", packStep.Action.Answer.Came ?? "", StringComparison.OrdinalIgnoreCase);
            QaTruth afterTake = runner.Truth()!;
            Assert.Contains(afterTake.Stock, s => s.Holder == "player" && s.Item == "bread" && s.Count == 1 && s.Mark == "shop:No");
            Assert.Contains(afterTake.Stock, s => s.Holder == "stall" && s.Item == "bread" && s.Count == 13);
            bool guardSaw = afterTake.Witnesses.Any(w => w.Witness == Night.Guard);

            // Cross the doorway into the inn: go inn-door -> open inn-door -> wait 1 -> go bed.
            Assert.Empty(runner.Run("go inn-door", () => stage.Step(Step), "req-go-door").Violations);
            Assert.Empty(runner.Run("open inn-door", () => stage.Step(Step), "req-open-door").Violations);
            Assert.Empty(runner.Run("wait 1", () => stage.Step(Step), "req-wait-door").Violations);
            Assert.Empty(runner.Run("go bed", () => stage.Step(Step), "req-go-bed").Violations);

            Observation insideInn = runner.Observe();
            Assert.Contains(insideInn.Sees, one => one.Name == "bed");
            Assert.Empty(runner.Violations);

            blindOutcome = (
                taken.Action.Answer.Took,
                takeBread.Minded,
                street.Carries(street.Player),
                guardSaw,
                !street.Opening("inn-door").Shut,
                stage.Player.Feet);

            captured = runner.CaptureRepro();
        });

        // 2. Compare against direct Use-key & pack interaction on a fresh identical street scene:
        //    reach, permission/minded, elapsed time, witness knowledge, item outcome, and doorway crossing must agree!
        WithScene("street", stage =>
        {
            Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
            Typist typist = new(stage);
            stage.Typist = typist;

            Assert.Null(typist.Do("go stall", () => stage.Step(Step)).Refused);

            // Direct Search / Use-key inspection at stall agrees on reach and minded/permission status.
            Assert.Null(stage.Ask(new Asked("search", "stall")));
            Assert.True(stage.Hands!.Search!.IsOpen);
            bool takeMinded = stage.Hands.Search.Offered.Any(u => u.Verb.Name == "take" && u.Minded);
            Assert.True(takeMinded);

            // Trigger taking 1 bread through the same unified Uses / Ask path and step to completion.
            double beforeTake = stage.Played;
            Assert.Null(stage.Ask(new Asked("take", "bread", 1)));
            while (street.Uses.Busy(street.Player) || stage.Play.BusyWith is not null) stage.Step(Step);
            double tookTake = Math.Round(stage.Played - beforeTake, 3);

            // Open pack screen and confirm pack holds 1 stolen bread.
            Assert.Null(stage.Ask(new Asked("pack")));
            string packSummary = street.Carries(street.Player);
            bool guardSaw = street.DayKnowledge!.Of(Night.Guard, street.Played).Count > 0;

            // Cross inn-door via Use key (door's primary use is open).
            Assert.Null(typist.Do("go inn-door", () => stage.Step(Step)).Refused);
            Assert.Null(stage.Hands.Key.Show("inn-door"));
            Assert.Contains(stage.Hands.Key.Shown, u => u.Verb.Name == "open" && !u.Minded);
            stage.Hands.Key.Close();
            Assert.Null(stage.Ask(new Asked("use", "inn-door")));
            Assert.Null(typist.Do("wait 1", () => stage.Step(Step)).Refused);
            Assert.Null(typist.Do("go bed", () => stage.Step(Step)).Refused);

            usePackOutcome = (
                tookTake,
                takeMinded,
                packSummary,
                guardSaw,
                !street.Opening("inn-door").Shut,
                stage.Player.Feet);
        });

        Assert.Equal(usePackOutcome.Minded, blindOutcome.Minded);
        Assert.Equal(usePackOutcome.TookTake, blindOutcome.TookTake);
        Assert.Equal(usePackOutcome.Pack, blindOutcome.Pack);
        Assert.Equal(usePackOutcome.GuardSaw, blindOutcome.GuardSaw);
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
