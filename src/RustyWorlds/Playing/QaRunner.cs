using System.Text;
using System.Text.Json;

namespace RustyWorlds.Playing;

/// <summary>Identifying metadata recorded in every <see cref="QaRepro"/>.</summary>
public sealed record QaRunMetadata(
    string Game,
    string Version,
    string Build,
    string Scene,
    string? Seed = null,
    string? StartingState = null);

/// <summary>Result of one step executed through <see cref="QaRunner"/> (Channel 1 result + Channel 2 truth &amp; violations).</summary>
public sealed record QaStepResult(
    int Step,
    ActionResult Action,
    QaTruth? Truth,
    IReadOnlyList<QaViolation> Violations);

/// <summary>One recorded command and its player-blind observation + world fingerprint in a <see cref="QaRepro"/>.</summary>
public sealed record QaReproStep(
    int Step,
    string RequestId,
    string Command,
    string WorldPrint,
    string ObservationJson);

/// <summary>The first point at which a replayed QA run diverged from a recorded baseline.</summary>
public sealed record QaObservationDiff(
    int Step,
    string Command,
    string Difference,
    string Expected,
    string Actual);

/// <summary>
/// Compact reproducible QA transcript containing build/seed/starting state, command log, observations, and the first
/// invariant violation or observation diff so any short failing run can be promoted directly into a named regression test.
/// </summary>
public sealed record QaRepro(
    QaRunMetadata Metadata,
    IReadOnlyList<QaReproStep> Steps,
    QaViolation? FirstViolation = null,
    QaObservationDiff? FirstDiff = null)
{
    public string ToJson() => AnswerWords.Json(this);

    public static QaRepro FromJson(string json) =>
        JsonSerializer.Deserialize<QaRepro>(json, AnswerWords.Plain)
        ?? throw new JsonException("QaRepro JSON deserialized to null.");

    /// <summary>
    /// Exports this repro as a plain <see cref="Playing"/> script (with heading comments, commands, and world fingerprint marks)
    /// ready for <c>scripts/play.sh run</c> or a named Crossroads regression test.
    /// </summary>
    public string ToScript()
    {
        StringBuilder text = new();
        text.AppendLine($"# {Metadata.Game}. {Metadata.Version}, build {Metadata.Build}.");
        text.AppendLine($"# scene: {Metadata.Scene}{(Metadata.Seed is not null ? $", seed: {Metadata.Seed}" : "")}{(Metadata.StartingState is not null ? $", start: {Metadata.StartingState}" : "")}");
        if (FirstViolation is not null) text.AppendLine($"# violation [{FirstViolation.Oracle}] at step {FirstViolation.Step}: {FirstViolation.Message}");
        if (FirstDiff is not null) text.AppendLine($"# diff ({FirstDiff.Difference}) at step {FirstDiff.Step}: {FirstDiff.Command}");
        foreach (QaReproStep step in Steps)
        {
            text.AppendLine(step.Command);
            if (!string.IsNullOrWhiteSpace(step.WorldPrint)) text.AppendLine($"= {step.WorldPrint}");
        }
        return text.ToString().TrimEnd();
    }

    /// <summary>Compares two observations field-by-field and returns the first semantic difference, or null when identical.</summary>
    public static QaObservationDiff? Compare(int step, string command, Observation expected, Observation actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        return Check("scene", expected.Scene, actual.Scene)
            ?? Check("played", expected.Played, actual.Played)
            ?? Check("faces", expected.Faces, actual.Faces)
            ?? Check("focus", expected.Focus, actual.Focus)
            ?? Check("you", expected.You, actual.You)
            ?? Check("sees", expected.Sees, actual.Sees)
            ?? Check("knows", expected.Knows, actual.Knows)
            ?? Check("reports", expected.Reports, actual.Reports)
            ?? Check("actions", expected.Actions, actual.Actions)
            ?? Check("changes", expected.Changes, actual.Changes)
            ?? Check("alerts", expected.Alerts, actual.Alerts)
            ?? Check("holds", expected.Holds, actual.Holds)
            ?? Check("lastRefusal", expected.LastRefusal, actual.LastRefusal)
            ?? Check("navigation", expected.Navigation, actual.Navigation)
            ?? Check("summary", expected.Summary, actual.Summary)
            ?? Check("omittedActions", expected.OmittedActions, actual.OmittedActions);

        QaObservationDiff? Check<T>(string field, T left, T right)
        {
            string l = JsonSerializer.Serialize(left, AnswerWords.Plain);
            string r = JsonSerializer.Serialize(right, AnswerWords.Plain);
            return string.Equals(l, r, StringComparison.Ordinal) ? null : new QaObservationDiff(step, command, field, l, r);
        }
    }
}

/// <summary>Outcome of replaying a recorded <see cref="QaRepro"/> against a fresh <see cref="QaRunner"/>.</summary>
public sealed record QaReplayResult(
    bool Matched,
    IReadOnlyList<QaViolation> Violations,
    QaObservationDiff? FirstDiff,
    QaRepro Repro);

/// <summary>
/// Channel 2 — test-runner harness combining a player-blind <see cref="AgentSession"/> (Channel 1) with separate ground-truth
/// inspection, continuous invariant oracles, and compact repro recording/replay.
/// <para>Works identically against lightweight synthetic fixtures and full Crossroads scenes. Handing <see cref="Agent"/>
/// to an AI agent exposes only Channel 1 and never leaks <see cref="Truth"/> or oracle state.</para>
/// </summary>
public sealed class QaRunner : IDisposable
{
    private readonly ITypedGame game;
    private readonly QaRunMetadata metadata;
    private readonly Func<QaTruth>? truthProvider;
    private readonly List<IQaOracle> oracles = [];
    private readonly List<QaViolation> violations = [];
    private readonly List<QaReproStep> transcript = [];
    private QaTruth? lastTruth;
    private (string World, Observation Observation)? lastObserved;
    private int stepNumber;
    private bool disposed;

    public QaRunner(
        ITypedGame game,
        QaRunMetadata? metadata = null,
        AgentSessionOptions? agentOptions = null,
        Func<QaTruth>? truth = null,
        IEnumerable<IQaOracle>? oracles = null,
        Typist? typist = null)
    {
        this.game = game ?? throw new ArgumentNullException(nameof(game));
        Agent = new AgentSession(game, typist, agentOptions)
        {
            Observed = obs => lastObserved = (this.game.Everything(), obs),
        };
        truthProvider = truth;
        if (oracles is not null) this.oracles.AddRange(oracles);
        string startingPrint = Agent.Typist.Print();
        this.metadata = metadata ?? new QaRunMetadata(
            Game: "RustyWorlds",
            Version: "dev",
            Build: "local",
            Scene: game.Scene,
            StartingState: startingPrint);
        if (this.metadata.StartingState is null) this.metadata = this.metadata with { StartingState = startingPrint };
        lastTruth = truthProvider?.Invoke();
    }

    /// <summary>Channel 1 — strictly player-blind session safe to pass to an agent policy.</summary>
    public AgentSession Agent { get; }

    /// <summary>Run metadata recorded in repro transcripts.</summary>
    public QaRunMetadata Metadata => metadata;

    /// <summary>Number of steps executed so far.</summary>
    public int Steps => stepNumber;

    /// <summary>All invariant violations recorded across the run.</summary>
    public IReadOnlyList<QaViolation> Violations => violations;

    /// <summary>All recorded repro steps so far.</summary>
    public IReadOnlyList<QaReproStep> Transcript => transcript;

    /// <summary>Adds a continuous invariant oracle to run after every step.</summary>
    public void AddOracle(IQaOracle oracle)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(oracle);
        oracles.Add(oracle);
    }

    /// <summary>Channel 2 (runner-only) ground truth snapshot right now. Never exposed to Channel 1.</summary>
    public QaTruth? Truth()
    {
        EnsureNotDisposed();
        return truthProvider?.Invoke();
    }

    /// <summary>Channel 1 zero-time observation convenience wrapper.</summary>
    public Observation Observe(bool acknowledge = true)
    {
        EnsureNotDisposed();
        return Agent.Observe(acknowledge);
    }

    /// <summary>
    /// Executes one command through Channel 1, captures Channel 2 ground truth, evaluates all attached invariant oracles,
    /// and appends the step to the compact repro transcript.
    /// </summary>
    public QaStepResult Run(string command, Func<bool> step, string? requestId = null)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(step);

        string worldBefore = game.Everything();
        (string World, Observation Observation)? observedBefore = lastObserved;
        QaTruth? previousTruth = lastTruth ?? truthProvider?.Invoke();
        (bool isAside, bool isPlain) = Classify(command);

        ActionResult action = Agent.Act(command, step, requestId);

        string worldAfter = game.Everything();
        string worldPrint = Agent.Typist.Print();
        QaTruth? truth = truthProvider?.Invoke();
        lastTruth = truth;

        int currentStep = ++stepNumber;
        QaStepTrace trace = new(
            worldBefore,
            worldAfter,
            isAside,
            isPlain,
            game.Outcome,
            game.Going?.State,
            observedBefore?.Observation,
            observedBefore?.World);
        QaStepContext context = new(currentStep, command.Trim(), action, action.Observation, previousTruth, truth, trace);

        List<QaViolation> stepViolations = [];
        foreach (IQaOracle oracle in oracles) oracle.Check(context, stepViolations);
        violations.AddRange(stepViolations);

        if (!action.Duplicate)
        {
            Observation recordedObs = action.Observation with { Changes = action.Answer.Happened, Alerts = action.Answer.New };
            transcript.Add(new QaReproStep(
                currentStep,
                action.Request.RequestId,
                command.Trim(),
                worldPrint,
                recordedObs.ToJson()));
        }

        return new QaStepResult(currentStep, action, truth, stepViolations);
    }

    /// <summary>
    /// Evaluates all attached invariant oracles at the current state without executing a command (e.g. after manual ticks
    /// or before the first command).
    /// </summary>
    public IReadOnlyList<QaViolation> CheckInvariants(string? note = null)
    {
        EnsureNotDisposed();
        Observation observation = Agent.Peek();
        QaTruth? previousTruth = lastTruth;
        QaTruth? truth = truthProvider?.Invoke();
        lastTruth = truth;

        QaStepContext context = new(stepNumber, note, null, observation, previousTruth, truth, null);
        List<QaViolation> found = [];
        foreach (IQaOracle oracle in oracles) oracle.Check(context, found);
        violations.AddRange(found);
        return found;
    }

    /// <summary>Builds a compact <see cref="QaRepro"/> from the recorded run (and optional baseline comparison).</summary>
    public QaRepro CaptureRepro(QaRepro? baseline = null)
    {
        EnsureNotDisposed();
        QaObservationDiff? diff = baseline is null ? null : FirstDifference(baseline.Steps, transcript);
        return new QaRepro(metadata, [.. transcript], violations.FirstOrDefault(), diff);
    }

    /// <summary>
    /// Replays every step of <paramref name="recorded"/> against this runner, checking both observation parity and
    /// attached invariant oracles, and captures the first differing observation if any.
    /// </summary>
    public QaReplayResult Replay(QaRepro recorded, Func<bool> step)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(recorded);
        ArgumentNullException.ThrowIfNull(step);

        QaObservationDiff? firstDiff = null;
        foreach (QaReproStep expectedStep in recorded.Steps)
        {
            QaStepResult actual = Run(expectedStep.Command, step, expectedStep.RequestId);
            if (firstDiff is null)
            {
                Observation expectedObs = Observation.FromJson(expectedStep.ObservationJson);
                Observation actualObs = actual.Action.Observation with { Changes = actual.Action.Answer.Happened, Alerts = actual.Action.Answer.New };
                firstDiff = QaRepro.Compare(expectedStep.Step, expectedStep.Command, expectedObs, actualObs);
                if (firstDiff is null && !string.IsNullOrWhiteSpace(expectedStep.WorldPrint))
                {
                    string actualPrint = transcript[^1].WorldPrint;
                    if (!string.Equals(expectedStep.WorldPrint, actualPrint, StringComparison.Ordinal))
                    {
                        firstDiff = new QaObservationDiff(
                            expectedStep.Step,
                            expectedStep.Command,
                            "worldPrint",
                            expectedStep.WorldPrint,
                            actualPrint);
                    }
                }
            }
        }

        QaRepro repro = new(metadata, [.. transcript], violations.FirstOrDefault(), firstDiff);
        return new QaReplayResult(firstDiff is null && violations.Count == 0, [.. violations], firstDiff, repro);
    }

    private (bool IsAside, bool IsPlain) Classify(string command)
    {
        string[] words = Typist.Words(command);
        if (words.Length == 0 || command.TrimStart().StartsWith('#')) return (true, false);
        string first = words[0].ToLowerInvariant();
        if (first is "=" or "!" || Typist.IsAside(first)) return (true, false);
        if (first == "within" && words.Length >= 3)
        {
            first = words[2].ToLowerInvariant();
            if (Typist.IsAside(first)) return (true, false);
        }
        Asked? parsed = game.Actions.Read(command);
        PlayerAction? action = parsed is { Do: string verb } ? game.Actions.Find(verb) : null;
        return (false, action?.Plain == true);
    }

    private static QaObservationDiff? FirstDifference(IReadOnlyList<QaReproStep> expected, IReadOnlyList<QaReproStep> actual)
    {
        int count = Math.Min(expected.Count, actual.Count);
        for (int i = 0; i < count; i++)
        {
            Observation left = Observation.FromJson(expected[i].ObservationJson);
            Observation right = Observation.FromJson(actual[i].ObservationJson);
            QaObservationDiff? diff = QaRepro.Compare(expected[i].Step, expected[i].Command, left, right);
            if (diff is not null) return diff;
            if (!string.Equals(expected[i].WorldPrint, actual[i].WorldPrint, StringComparison.Ordinal))
            {
                return new QaObservationDiff(expected[i].Step, expected[i].Command, "worldPrint", expected[i].WorldPrint, actual[i].WorldPrint);
            }
        }
        if (expected.Count != actual.Count)
        {
            int step = count + 1;
            string cmd = expected.Count > count ? expected[count].Command : actual[count].Command;
            return new QaObservationDiff(step, cmd, "stepCount", expected.Count.ToString(), actual.Count.ToString());
        }
        return null;
    }

    private void EnsureNotDisposed()
    {
        if (disposed) throw new ObjectDisposedException(nameof(QaRunner));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Agent.Dispose();
    }
}
