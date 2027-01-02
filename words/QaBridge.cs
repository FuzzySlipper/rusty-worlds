using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Wagon;
using Crossroads.Yard;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Roads;

namespace Crossroads.Words;

/// <summary>Configuration for <see cref="QaBridge"/> (<c>scripts/play.sh qa</c>).</summary>
internal sealed record QaBridgeOptions(
    string Scene,
    string? Seed = null,
    string? OutDir = null,
    int MaxActions = 40,
    int MapRadius = 10,
    bool IncludeTooFar = false,
    bool IncludeMap = true,
    bool FlagPlayerStuck = true);

/// <summary>
/// Strictly separated two-channel NDJSON stdio bridge wrapping <see cref="QaRunner"/> for blind external playtesters and subagents:
/// <list type="bullet">
/// <item>Channel 1 (<c>stdin</c> / <c>stdout</c>): strictly player-blind <c>observe</c>, <c>peek</c>, <c>observeSince</c>, <c>acknowledge</c>, <c>act</c>, <c>status</c>, <c>close</c>.</item>
/// <item>Channel 2 (host-only, written to <c>--out</c>): silent per-step <see cref="QaTruth"/>, <see cref="QaOracles"/> evaluation, <c>violations.jsonl</c>, <c>repro.json</c>, <c>repro.txt</c>, and <c>meta.json</c>.</item>
/// </list>
/// </summary>
internal static class QaBridge
{
    private const float StepSeconds = 1f / 60f;

    private static readonly string[] StreetContainers =
    [
        "stall", "basket", "bag", "barrel", "chest", "shelf", "ring", "key", "coins", StreetTales.Box, "hatch",
        Crossroads.Street.Street.CrateLowerId, Crossroads.Street.Street.CrateUpperId,
    ];

    private static readonly string[] StreetWitnesses = [Night.Guard, "keeper", "neighbour"];

    /// <summary>Tracks legitimate Street stock creation/consumption causes (hatch lazy fill, fox feeding, player eating).</summary>
    private sealed class StreetTruthTracker
    {
        private bool hatchHadCoins;
        private bool foxFed;
        private (string Item, long Count)? pendingEat;
        private bool pendingEatWasBeforeStep;

        internal void BeforeCommand(Stage stage, string command)
        {
            pendingEat = null;
            pendingEatWasBeforeStep = false;
            if (stage.Scene is not StreetScene) return;
            string[] words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (words.Length >= 2 && words[0].Equals("eat", StringComparison.OrdinalIgnoreCase))
            {
                long count = 1;
                if (words.Length >= 3 && long.TryParse(words[^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) && parsed > 0)
                {
                    count = parsed;
                    string item = string.Join('-', words[1..^1]).ToLowerInvariant();
                    pendingEat = (item, count);
                }
                else
                {
                    string item = string.Join('-', words[1..]).ToLowerInvariant();
                    pendingEat = (item, count);
                }
                pendingEatWasBeforeStep = true;
            }
        }

        internal IReadOnlyList<QaStockCause> CollectCauses(Crossroads.Street.Street street, IReadOnlyList<QaStockEntry> currentStock, IReadOnlyList<QaStockEntry>? previousStock)
        {
            List<QaStockCause> causes = [];

            // 1. Hatch fills lazily with 20..29 coins the first time it is opened.
            ulong hatchCoins = currentStock
                .Where(s => s.Holder == "hatch" && s.Item == "coin")
                .Aggregate(0ul, (sum, s) => sum + s.Count);
            if (!hatchHadCoins && hatchCoins > 0)
            {
                hatchHadCoins = true;
                causes.Add(new QaStockCause("coin", (long)hatchCoins, "hatch-first-open"));
            }

            // 2. Fox eats 1 bread when Hunger.Fed transitions false -> true (via player 'feed fox' or scavenging).
            if (street.Roster.TryGet(street.Of("fox"), out Actor? fox) && fox.TryGet(out Hunger? hunger))
            {
                if (!foxFed && hunger.Fed)
                {
                    foxFed = true;
                    causes.Add(new QaStockCause("bread", -1, Became.UsedUp));
                }
                else if (foxFed && !hunger.Fed)
                {
                    foxFed = false;
                }
            }

            // 3. Player 'eat <item> [count]' legitimately consumes up to count of that item from player's pack.
            if (pendingEatWasBeforeStep && pendingEat is (string item, long requested) && previousStock is not null)
            {
                long before = previousStock.Where(s => s.Holder == "player" && s.Item == item).Sum(s => (long)s.Count);
                long after = currentStock.Where(s => s.Holder == "player" && s.Item == item).Sum(s => (long)s.Count);
                long eaten = before - after;
                if (eaten > 0 && eaten <= requested)
                {
                    causes.Add(new QaStockCause(item, -eaten, Became.UsedUp));
                }
            }
            pendingEatWasBeforeStep = false;
            pendingEat = null;

            return causes;
        }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private sealed record TrajectoryRecord(
        int Step,
        string RequestId,
        string Command,
        RequestStatus Request,
        Observation Observation,
        bool Duplicate);

    private sealed record RunSummaryRecord(
        QaRunMetadata Metadata,
        int Steps,
        double Played,
        int ViolationCount,
        string? Outcome);

    /// <summary>Runs the NDJSON QA bridge over the given streams. Returns 0 on clean close.</summary>
    internal static int Run(QaBridgeOptions options, TextReader input, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        string? outDir = string.IsNullOrWhiteSpace(options.OutDir) ? null : Path.GetFullPath(options.OutDir);
        if (outDir is not null) Directory.CreateDirectory(outDir);

        string? trajectoryPath = outDir is null ? null : Path.Combine(outDir, "trajectory.jsonl");
        string? violationsPath = outDir is null ? null : Path.Combine(outDir, "violations.jsonl");
        string? reproJsonPath = outDir is null ? null : Path.Combine(outDir, "repro.json");
        string? reproTxtPath = outDir is null ? null : Path.Combine(outDir, "repro.txt");
        string? metaPath = outDir is null ? null : Path.Combine(outDir, "meta.json");

        if (trajectoryPath is not null) File.WriteAllText(trajectoryPath, "");
        if (violationsPath is not null) File.WriteAllText(violationsPath, "");

        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = host.Call(engine => new Stage(engine, new PlayerTuning(), options.Scene));
        host.Call(_ =>
        {
            stage.Play.Waits = true;
            return 0;
        });

        StreetTruthTracker streetTracker = new();
        QaRunner runner = host.Call(_ => BuildRunner(stage, options, streetTracker));
        try
        {
            error.WriteLine($"Crossroads QA bridge ready: scene={options.Scene}{(options.Seed is not null ? $" seed={options.Seed}" : "")}{(outDir is not null ? $" out={outDir}" : "")}");
            error.Flush();

            while (input.ReadLine() is string rawLine)
            {
                string line = rawLine.Trim();
                if (line.Length == 0) continue;

                bool shouldClose = HandleLine(
                    line,
                    host,
                    stage,
                    runner,
                    streetTracker,
                    trajectoryPath,
                    violationsPath,
                    reproJsonPath,
                    reproTxtPath,
                    output);

                if (shouldClose) break;
            }

            (QaRepro finalRepro, int steps, double played, int violationCount, string? outcome) = host.Call(_ =>
                (runner.CaptureRepro(), runner.Steps, Math.Round(stage.Played, 2), runner.Violations.Count, ((ITypedGame)stage).Outcome));

            if (reproJsonPath is not null && reproTxtPath is not null && metaPath is not null)
            {
                File.WriteAllText(reproJsonPath, finalRepro.ToJson() + "\n");
                File.WriteAllText(reproTxtPath, finalRepro.ToScript() + "\n");
                RunSummaryRecord summary = new(finalRepro.Metadata, steps, played, violationCount, outcome);
                File.WriteAllText(metaPath, JsonSerializer.Serialize(summary, Json) + "\n");
            }

            error.WriteLine($"Crossroads QA bridge closed: steps={steps}, played={played.ToString("0.0", CultureInfo.InvariantCulture)}s, violations={violationCount}{(outDir is not null ? $", out={outDir}" : "")}");
            error.Flush();
            return 0;
        }
        finally
        {
            host.Call(_ =>
            {
                runner.Dispose();
                stage.Dispose();
                return 0;
            });
        }
    }

    private static bool HandleLine(
        string line,
        EngineTestHost host,
        Stage stage,
        QaRunner runner,
        StreetTruthTracker streetTracker,
        string? trajectoryPath,
        string? violationsPath,
        string? reproJsonPath,
        string? reproTxtPath,
        TextWriter output)
    {
        string op = "";
        try
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                WriteJson(output, new { ok = false, error = "Request must be a JSON object with an 'op' field." });
                return false;
            }

            op = root.TryGetProperty("op", out JsonElement opEl) && opEl.ValueKind == JsonValueKind.String
                ? opEl.GetString()!.Trim().ToLowerInvariant()
                : "";

            switch (op)
            {
                case "observe":
                {
                    bool acknowledge = !root.TryGetProperty("acknowledge", out JsonElement ackEl) || ackEl.ValueKind != JsonValueKind.False;
                    Observation obs = host.Call(_ => runner.Observe(acknowledge));
                    WriteJson(output, new { ok = true, op = "observe", observation = obs });
                    return false;
                }
                case "peek":
                {
                    Observation obs = host.Call(_ => runner.Agent.Peek());
                    WriteJson(output, new { ok = true, op = "peek", observation = obs });
                    return false;
                }
                case "observesince":
                {
                    if (!root.TryGetProperty("afterEventNumber", out JsonElement afterEl) || !afterEl.TryGetInt64(out long after))
                    {
                        WriteJson(output, new { ok = false, op = "observeSince", error = "Missing integer 'afterEventNumber'." });
                        return false;
                    }
                    Observation obs = host.Call(_ => runner.Agent.ObserveSince(after));
                    WriteJson(output, new { ok = true, op = "observeSince", observation = obs });
                    return false;
                }
                case "acknowledge":
                {
                    if (!root.TryGetProperty("eventNumber", out JsonElement evEl) || !evEl.TryGetInt64(out long eventNumber))
                    {
                        WriteJson(output, new { ok = false, op = "acknowledge", error = "Missing integer 'eventNumber'." });
                        return false;
                    }
                    (long lastEvent, int unread) = host.Call(_ =>
                    {
                        runner.Agent.Acknowledge(eventNumber);
                        return (runner.Agent.LastEventNumber, runner.Agent.UnreadEventCount);
                    });
                    WriteJson(output, new { ok = true, op = "acknowledge", lastEventNumber = lastEvent, unreadEventCount = unread });
                    return false;
                }
                case "act":
                {
                    if (!root.TryGetProperty("command", out JsonElement cmdEl) || cmdEl.ValueKind != JsonValueKind.String)
                    {
                        WriteJson(output, new { ok = false, op = "act", error = "Missing string 'command'." });
                        return false;
                    }
                    string command = cmdEl.GetString()!;
                    string? requestId = root.TryGetProperty("requestId", out JsonElement reqEl) && reqEl.ValueKind == JsonValueKind.String
                        ? reqEl.GetString()
                        : null;
                    bool acknowledge = root.TryGetProperty("acknowledge", out JsonElement ackEl) && ackEl.ValueKind == JsonValueKind.True;

                    QaStepResult result = host.Call(_ =>
                    {
                        streetTracker.BeforeCommand(stage, command);
                        QaStepResult stepResult = runner.Run(command, () => stage.Step(StepSeconds), requestId);
                        if (acknowledge && stepResult.Action.Observation.LastEventNumber > 0)
                            runner.Agent.Acknowledge(stepResult.Action.Observation.LastEventNumber);
                        return stepResult;
                    });

                    // Channel 2 persistence happens silently on the host — NEVER emitted on Channel 1 stdout.
                    if (trajectoryPath is not null)
                    {
                        TrajectoryRecord record = new(
                            result.Step,
                            result.Action.Request.RequestId,
                            command.Trim(),
                            result.Action.Request,
                            result.Action.Observation,
                            result.Action.Duplicate);
                        File.AppendAllText(trajectoryPath, JsonSerializer.Serialize(record, Json) + "\n");
                    }
                    if (result.Violations.Count > 0)
                    {
                        if (violationsPath is not null)
                        {
                            foreach (QaViolation violation in result.Violations)
                                File.AppendAllText(violationsPath, AnswerWords.Json(violation) + "\n");
                        }
                        if (reproJsonPath is not null && reproTxtPath is not null)
                        {
                            QaRepro snapshotRepro = host.Call(_ => runner.CaptureRepro());
                            File.WriteAllText(reproJsonPath, snapshotRepro.ToJson() + "\n");
                            File.WriteAllText(reproTxtPath, snapshotRepro.ToScript() + "\n");
                        }
                    }

                    WriteJson(output, new
                    {
                        ok = true,
                        op = "act",
                        request = result.Action.Request,
                        observation = result.Action.Observation,
                        duplicate = result.Action.Duplicate,
                    });
                    return false;
                }
                case "status":
                {
                    if (!root.TryGetProperty("requestId", out JsonElement reqEl) || reqEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(reqEl.GetString()))
                    {
                        WriteJson(output, new { ok = false, op = "status", error = "Missing non-empty string 'requestId'." });
                        return false;
                    }
                    string requestId = reqEl.GetString()!;
                    RequestStatus status = host.Call(_ => runner.Agent.Status(requestId));
                    WriteJson(output, new { ok = true, op = "status", request = status });
                    return false;
                }
                case "close":
                {
                    (int steps, double played) = host.Call(_ => (runner.Steps, Math.Round(stage.Played, 2)));
                    WriteJson(output, new { ok = true, op = "close", steps, played });
                    return true;
                }
                default:
                {
                    WriteJson(output, new { ok = false, op, error = $"Unknown op '{op}'. Supported: observe, peek, observeSince, acknowledge, act, status, close." });
                    return false;
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            WriteJson(output, new { ok = false, op = string.IsNullOrEmpty(op) ? null : op, error = ex.Message });
            return false;
        }
    }

    private static QaRunner BuildRunner(Stage stage, QaBridgeOptions options, StreetTruthTracker streetTracker)
    {
        QaRunMetadata metadata = new(
            Game: Heading.Now.Game,
            Version: Heading.Now.Version,
            Build: Heading.Now.Build,
            Scene: options.Scene,
            Seed: options.Seed);

        AgentSessionOptions agentOptions = new()
        {
            Focus = () => stage.Opened is string open ? FocusState.OnScreen(open) : null,
            Reports = () => BuildReports(stage),
            Summary = () => BuildSummary(stage),
            IncludeUnavailableActions = true,
            IncludeTooFarActions = options.IncludeTooFar,
            MaxActions = options.MaxActions > 0 ? options.MaxActions : null,
            IncludeNavigation = options.IncludeMap,
            MapWindowRadius = Math.Max(1, options.MapRadius),
        };

        Histories? histories = stage.Scene.Contents?.Histories;
        IReadOnlyList<QaStockEntry>? previousStreetStock = null;
        return new QaRunner(
            stage,
            metadata: metadata,
            agentOptions: agentOptions,
            truth: () => BuildTruth(stage, streetTracker, ref previousStreetStock),
            oracles: QaOracles.Standard(histories, flagPlayerStuck: options.FlagPlayerStuck));
    }

    private static IReadOnlyList<Reported> BuildReports(Stage stage)
    {
        if (stage.Scene is WagonScene wagonScene)
        {
            WagonGame wagon = wagonScene.Game;
            float yaw = stage.Player.YawDegrees * MathF.PI / 180f;
            return
            [
                .. wagon.Sightings.KnownBy("player", wagon.Clock.Now)
                    .Select(record => Reported.From(record, wagon.Clock.Now, stage.Player.Feet, yaw)),
            ];
        }
        return ((ITypedGame)stage).Reports;
    }

    private static PlayerInventorySummary? BuildSummary(Stage stage)
    {
        string? pack = null;
        if (stage.Scene is StreetScene streetScene)
        {
            pack = streetScene.Street.Carries(streetScene.Street.Player);
        }
        else if (stage.Hands?.Search is { IsOpen: true } search)
        {
            pack = search.Own.Count == 0
                ? "nothing"
                : string.Join(", ", search.Own.Select(line => stage.Scene.Say(line.Lot)));
        }

        string? worn = stage.Scene.Wears.Count > 0 ? string.Join(", ", stage.Scene.Wears) : null;
        return pack is null && worn is null ? null : new PlayerInventorySummary(Pack: pack, Worn: worn);
    }

    private static QaTruth BuildTruth(Stage stage, StreetTruthTracker streetTracker, ref IReadOnlyList<QaStockEntry>? previousStreetStock)
    {
        if (stage.Scene is StreetScene streetScene)
        {
            Crossroads.Street.Street street = streetScene.Street;
            List<(string Holder, HoldsThings Container)> containers = [];
            HashSet<string> seenHolders = new(StringComparer.Ordinal);
            foreach (string id in StreetContainers.Concat(street.Things.Lying))
            {
                if (seenHolders.Add($"thing:{id}") && street.Contents.TryGet(id, out HoldsThings? box))
                {
                    containers.Add((id, box));
                }
            }
            foreach (ActorId actorId in street.Roster.Here)
            {
                if (street.Roster.TryGet(actorId, out Actor? actor) && Contents.PackOf(actor) is HoldsThings pack)
                {
                    string name = street.NameOf(actorId);
                    if (seenHolders.Add($"person:{name}")) containers.Add((name, pack));
                }
            }
            IReadOnlyList<QaStockEntry> stock = QaTruth.ReadStock(containers, id => id.Value);
            IReadOnlyList<QaStockCause> causes = streetTracker.CollectCauses(street, stock, previousStreetStock);
            previousStreetStock = stock;
            return new QaTruth(stage.Played)
            {
                Stock = stock,
                RecordedCauses = causes,
                Carried = street.Carrying is Carrying carrying
                    ? QaTruth.ReadCarrying(carrying, street.Things, street.Roster, street.NameOf)
                    : [],
                Actors = QaTruth.ReadActors(street.Roster, street.NameOf),
                Witnesses = street.DayKnowledge is { } knowledge
                    ? QaTruth.ReadWitnesses(knowledge, StreetWitnesses, stage.Played)
                    : [],
            };
        }

        if (stage.Scene is WagonScene wagonScene)
        {
            WagonGame wagon = wagonScene.Game;
            double liveMetres = wagon.Way?.At(wagon.Clock.Now) ?? -1;
            Spot? liveSpot = wagon.Way?.SpotAt(liveMetres);
            return new QaTruth(stage.Played)
            {
                Actors = QaTruth.ReadActors(wagon.Roster, wagon.NameOf),
                Extra = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["wagon-live-metres"] = Math.Round(liveMetres, 1).ToString(CultureInfo.InvariantCulture),
                    ["wagon-live-heading"] = liveSpot is Spot spot ? WagonSightings.HeadingName(spot.Yaw) : "unknown",
                },
            };
        }

        if (stage.Scene is YardScene yardScene)
        {
            List<QaActorTruth> actors = [new QaActorTruth("player", stage.Name, stage.Player.Feet)];
            foreach (YardFighter fighter in yardScene.Fight.Fighters)
            {
                actors.Add(new QaActorTruth(fighter.Name, stage.Name, fighter.Feet, Awake: fighter.Health > 0));
            }
            return new QaTruth(stage.Played) { Actors = actors };
        }

        string place = string.IsNullOrWhiteSpace(stage.Scene.PlayersPlace) ? stage.Name : stage.Scene.PlayersPlace;
        return new QaTruth(stage.Played)
        {
            Actors = [new QaActorTruth("player", place, stage.Player.Feet)],
        };
    }

    private static void WriteJson(TextWriter output, object payload)
    {
        output.WriteLine(JsonSerializer.Serialize(payload, Json));
        output.Flush();
    }
}
