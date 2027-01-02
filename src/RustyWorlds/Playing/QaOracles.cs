using System.Numerics;
using System.Text.RegularExpressions;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

/// <summary>Channel 2 (runner-only) snapshot of one item lot inside a container or pack.</summary>
public sealed record QaStockEntry(string Holder, string Item, ulong Count, string? Mark = null);

/// <summary>Channel 2 (runner-only) explicit recorded cause for a net item count change in a step (e.g. eaten, bought, spawned, cleared).</summary>
public sealed record QaStockCause(string Item, long Delta, string Cause);

/// <summary>Channel 2 (runner-only) ground-truth actor state.</summary>
public sealed record QaActorTruth(
    string Id,
    string Place,
    Vector3 Feet,
    bool Awake = true,
    bool Stuck = false,
    bool OutOfPlace = false,
    string? Note = null);

/// <summary>Channel 2 (runner-only) ground-truth witness belief (never exposed to Channel 1).</summary>
public sealed record QaWitnessTruth(string Witness, string Subject, string Knows, double At);

/// <summary>Channel 2 (runner-only) ground-truth physical carrying entry.</summary>
public sealed record QaCarryTruth(
    string Id,
    CarryPhase Phase,
    string? Carrier,
    bool HasBody,
    bool CarrierPresent,
    bool TrackedThingExists,
    Vector3 Centre);

/// <summary>
/// Channel 2 — runner-only ground truth snapshot (actual stock, witnesses, actor positions, carrying bodies).
/// Never exposed to <see cref="AgentSession"/> or <see cref="Observation"/>.
/// </summary>
public sealed record QaTruth(double Played)
{
    public IReadOnlyList<QaStockEntry> Stock { get; init; } = [];
    public IReadOnlyList<QaStockCause> RecordedCauses { get; init; } = [];
    public IReadOnlyList<QaActorTruth> Actors { get; init; } = [];
    public IReadOnlyList<QaWitnessTruth> Witnesses { get; init; } = [];
    public IReadOnlyList<QaCarryTruth> Carried { get; init; } = [];
    public IReadOnlyDictionary<string, string> Extra { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Runner-only hidden strings (secret entity IDs, hidden witness names, unseen coordinates, unforecast events) that must never
    /// appear anywhere in Channel 1 <see cref="Observation"/> JSON or <see cref="Refusal.Why"/>.
    /// </summary>
    public IReadOnlyList<string> HiddenTokens { get; init; } = [];

    /// <summary>Reads ground-truth item stock from any set of <see cref="HoldsThings"/> containers.</summary>
    public static IReadOnlyList<QaStockEntry> ReadStock(
        IEnumerable<(string Holder, HoldsThings Container)> containers,
        Func<ItemDefinitionId, string>? nameOf = null)
    {
        ArgumentNullException.ThrowIfNull(containers);
        List<QaStockEntry> stock = [];
        foreach ((string holder, HoldsThings container) in containers)
        {
            foreach (Lot lot in container.Lots)
            {
                if (lot.Count == 0) continue;
                string item = nameOf?.Invoke(lot.Item) ?? lot.Item.ToString();
                Mark lotMark = container.MarkOf(lot);
                string? ownerLabel = lotMark.Of.Group ?? lotMark.Of.Person?.ToString();
                string? mark = ownerLabel is null ? null : lotMark.With is Leave leave ? $"{ownerLabel}:{leave}" : ownerLabel;
                stock.Add(new QaStockEntry(holder, item, lot.Count, mark));
            }
        }
        return stock;
    }

    /// <summary>Reads ground-truth physical carrying bodies from <see cref="Carrying"/>.</summary>
    public static IReadOnlyList<QaCarryTruth> ReadCarrying(
        Carrying carrying,
        Things? things = null,
        Roster? roster = null,
        Func<ActorId, string>? nameOf = null)
    {
        ArgumentNullException.ThrowIfNull(carrying);
        List<CarryPose> poses = [];
        carrying.ReadAll(poses);
        List<QaCarryTruth> carried = new(poses.Count);
        foreach (CarryPose pose in poses)
        {
            bool hasBody = carrying.BodyOf(pose.Id) != default;
            bool carrierPresent = pose.Carrier is not ActorId carrier || roster is null || roster.PresenceOf(carrier) != Presence.Away;
            bool trackedThingExists = things is null || things.TryGet(pose.Id, out Usable _);
            string? carrierName = pose.Carrier is ActorId id ? (nameOf?.Invoke(id) ?? id.ToString()) : null;
            carried.Add(new QaCarryTruth(pose.Id, pose.Phase, carrierName, hasBody, carrierPresent, trackedThingExists, pose.Centre));
        }
        return carried;
    }

    /// <summary>Reads ground-truth actor positions and placement state from <see cref="Roster"/>.</summary>
    public static IReadOnlyList<QaActorTruth> ReadActors(
        Roster roster,
        Func<ActorId, string> nameOf,
        Func<ActorId, bool>? isStuck = null,
        Func<ActorId, bool>? isOutOfPlace = null)
    {
        ArgumentNullException.ThrowIfNull(roster);
        ArgumentNullException.ThrowIfNull(nameOf);
        List<QaActorTruth> actors = [];
        foreach (ActorId id in roster.Here)
        {
            Standing standing = roster.StandingOf(id);
            bool awake = roster.PresenceOf(id) == Presence.Awake;
            actors.Add(new QaActorTruth(
                nameOf(id),
                standing.Place,
                standing.Feet,
                Awake: awake,
                Stuck: isStuck?.Invoke(id) == true,
                OutOfPlace: isOutOfPlace?.Invoke(id) == true));
        }
        return actors;
    }

    /// <summary>Reads ground-truth witness beliefs from <see cref="Knowledge"/> for the given holders.</summary>
    public static IReadOnlyList<QaWitnessTruth> ReadWitnesses(
        Knowledge knowledge,
        IEnumerable<string> holders,
        double now)
    {
        ArgumentNullException.ThrowIfNull(knowledge);
        ArgumentNullException.ThrowIfNull(holders);
        List<QaWitnessTruth> witnesses = [];
        foreach (string holder in holders)
        {
            foreach (Learned learned in knowledge.Of(holder, now))
            {
                witnesses.Add(new QaWitnessTruth(holder, learned.Account.Matter, learned.Account.What, learned.Account.At));
            }
        }
        return witnesses;
    }
}

/// <summary>One invariant violation detected by a Channel 2 oracle.</summary>
public sealed record QaViolation(string Oracle, int Step, string? Command, string Message, string? Detail = null);

/// <summary>Low-level step trace supplied to Channel 2 oracles.</summary>
public sealed record QaStepTrace(
    string WorldBefore,
    string WorldAfter,
    bool IsAside,
    bool IsPlainAction,
    string? GameOutcome,
    GoingState? GoingStateAfter,
    Observation? ObservationBefore = null,
    string? WorldAtObservationBefore = null);

/// <summary>Full Channel 2 context evaluated by each <see cref="IQaOracle"/> after a step.</summary>
public readonly record struct QaStepContext(
    int Step,
    string? Command,
    ActionResult? Action,
    Observation Observation,
    QaTruth? PreviousTruth,
    QaTruth? Truth,
    QaStepTrace? Trace);

/// <summary>One continuous invariant check attached to <see cref="QaRunner"/> (Channel 2 only).</summary>
public interface IQaOracle
{
    string Name { get; }
    void Check(in QaStepContext context, List<QaViolation> violations);
}

/// <summary>Built-in Channel 2 invariant oracles for agent-native QA runs.</summary>
public static partial class QaOracles
{
    /// <summary>
    /// Verifies container/item conservation across steps: no item count may duplicate or vanish without an explicit
    /// <see cref="QaStockCause"/> in <see cref="QaTruth.RecordedCauses"/>. Optionally also checks <see cref="Histories"/>
    /// for any tracked item lost without a cause (<see cref="Became.Lost"/>).
    /// </summary>
    public static IQaOracle ItemConservation(Histories? histories = null) => new ItemConservationOracle(histories);

    /// <summary>
    /// Verifies no orphaned <see cref="Carrying"/> bodies exist: no held object without a present carrier, no body whose
    /// tracked world thing vanished, no airborne/settling entry without a dynamics body, no settled entry with a stray carrier,
    /// and no non-finite coordinates.
    /// </summary>
    public static IQaOracle NoOrphanedCarryingBodies() => new CarryingOracle();

    /// <summary>
    /// Verifies no actor is stuck, out-of-place, missing a place, or at non-finite coordinates. When
    /// <paramref name="flagPlayerStuck"/> is true, also flags when the player's <c>go</c> command ends in
    /// <see cref="GoingState.Stuck"/>.
    /// </summary>
    public static IQaOracle NoStuckOrOutOfPlaceActors(bool flagPlayerStuck = true) => new ActorPlacementOracle(flagPlayerStuck);

    /// <summary>
    /// Verifies no silent refusals occur: every refused request must supply a non-empty refusal reason, and no non-aside,
    /// non-plain action may be accepted with zero elapsed time, zero world-state change, zero events, zero offers, and no
    /// game outcome.
    /// </summary>
    public static IQaOracle NoSilentRefusals() => new SilentRefusalOracle();

    /// <summary>
    /// Verifies that any command advertised with <see cref="AvailableAction.Available"/> == true in the immediately preceding
    /// observation does not fail with a self-contradictory refusal (<see cref="Refusal.OfTheWords"/>,
    /// <see cref="RefusalKind.AgainstTheRules"/>, <see cref="RefusalKind.NotReady"/>, <see cref="RefusalKind.TooFar"/>,
    /// or <see cref="RefusalKind.QuestionWaiting"/>) when executed with no intervening world change.
    /// </summary>
    public static IQaOracle ActionContractCoherence() => new ActionContractCoherenceOracle();

    /// <summary>
    /// Verifies the player is not softlocked in a screen/modal focus with zero available actions, and that
    /// <see cref="ActiveHolds.Any"/> does not persist indefinitely across <paramref name="maxHeldSteps"/> consecutive steps.
    /// </summary>
    public static IQaOracle NoFocusSoftlock(int maxHeldSteps = 10) => new NoFocusSoftlockOracle(maxHeldSteps);

    /// <summary>
    /// Continuously scans Channel 1 <see cref="Observation.ToJson"/> and <see cref="Refusal.Why"/> on every step for raw
    /// internal identifiers, CLR type names, unresolved template markers, GUIDs, hidden witness beliefs, unseen internal
    /// actor IDs, and explicit <see cref="QaTruth.HiddenTokens"/> or <paramref name="forbiddenTokens"/>.
    /// </summary>
    public static IQaOracle NoLeakageOrRawIds(IEnumerable<string>? forbiddenTokens = null) => new NoLeakageOrRawIdsOracle(forbiddenTokens);

    /// <summary>Creates a custom invariant oracle for game-specific checks.</summary>
    public static IQaOracle Custom(string name, Action<QaStepContext, List<QaViolation>> check)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(check);
        return new CustomOracle(name, check);
    }

    /// <summary>Returns the standard suite of all seven continuous QA oracles.</summary>
    public static IReadOnlyList<IQaOracle> Standard(Histories? histories = null, bool flagPlayerStuck = true) =>
    [
        ItemConservation(histories),
        NoOrphanedCarryingBodies(),
        NoStuckOrOutOfPlaceActors(flagPlayerStuck),
        NoSilentRefusals(),
        ActionContractCoherence(),
        NoFocusSoftlock(),
        NoLeakageOrRawIds(),
    ];

    private sealed class ItemConservationOracle(Histories? histories) : IQaOracle
    {
        private readonly HashSet<string> reportedLost = new(StringComparer.Ordinal);
        public string Name => "item-conservation";

        public void Check(in QaStepContext context, List<QaViolation> violations)
        {
            if (histories is not null)
            {
                histories.Look();
                foreach (History history in histories.All)
                {
                    if (history.Lines.Count == 0) continue;
                    Happened last = history.Last;
                    if (last.What == Became.Lost && reportedLost.Add($"{history.Name}:{history.Ever}"))
                    {
                        violations.Add(new QaViolation(
                            Name,
                            context.Step,
                            context.Command,
                            $"Tracked item '{history.Name}' was lost with no recorded cause.",
                            last.WhereName ?? last.InName));
                    }
                }
            }

            if (context.PreviousTruth is null || context.Truth is null) return;
            Dictionary<string, long> before = Totals(context.PreviousTruth.Stock);
            Dictionary<string, long> after = Totals(context.Truth.Stock);
            Dictionary<string, long> caused = new(StringComparer.Ordinal);
            foreach (QaStockCause cause in context.Truth.RecordedCauses)
            {
                if (string.IsNullOrWhiteSpace(cause.Cause))
                {
                    violations.Add(new QaViolation(
                        Name,
                        context.Step,
                        context.Command,
                        $"Recorded stock delta for '{cause.Item}' ({cause.Delta:+#;-#;0}) has an empty cause."));
                    continue;
                }
                caused[cause.Item] = caused.GetValueOrDefault(cause.Item) + cause.Delta;
            }

            HashSet<string> items = new(before.Keys, StringComparer.Ordinal);
            items.UnionWith(after.Keys);
            items.UnionWith(caused.Keys);

            foreach (string item in items.OrderBy(one => one, StringComparer.Ordinal))
            {
                long was = before.GetValueOrDefault(item);
                long now = after.GetValueOrDefault(item);
                long expectedDelta = caused.GetValueOrDefault(item);
                long actualDelta = now - was;
                if (actualDelta != expectedDelta)
                {
                    string kind = actualDelta > expectedDelta ? "duplicated/created" : "vanished";
                    violations.Add(new QaViolation(
                        Name,
                        context.Step,
                        context.Command,
                        $"Item '{item}' {kind} without a recorded cause: {was} -> {now} (actual delta {actualDelta:+#;-#;0}, expected {expectedDelta:+#;-#;0})."));
                }
            }
        }

        private static Dictionary<string, long> Totals(IReadOnlyList<QaStockEntry> stock)
        {
            Dictionary<string, long> totals = new(StringComparer.Ordinal);
            foreach (QaStockEntry entry in stock)
            {
                checked { totals[entry.Item] = totals.GetValueOrDefault(entry.Item) + (long)entry.Count; }
            }
            return totals;
        }
    }

    private sealed class CarryingOracle : IQaOracle
    {
        public string Name => "no-orphaned-carrying-bodies";

        public void Check(in QaStepContext context, List<QaViolation> violations)
        {
            if (context.Truth is null) return;
            foreach (QaCarryTruth entry in context.Truth.Carried)
            {
                if (!IsFinite(entry.Centre))
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Carried object '{entry.Id}' has non-finite centre {entry.Centre}."));
                }
                if (!entry.TrackedThingExists)
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Orphaned Carrying body '{entry.Id}' ({entry.Phase}): tracked thing no longer exists."));
                }
                if (entry.Phase == CarryPhase.Held && (entry.Carrier is null || !entry.CarrierPresent))
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Orphaned held Carrying body '{entry.Id}': carrier '{entry.Carrier ?? "<none>"}' is missing or away."));
                }
                if (entry.Phase == CarryPhase.Settled && entry.Carrier is not null)
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Settled Carrying body '{entry.Id}' still references carrier '{entry.Carrier}'."));
                }
                if (entry.Phase is CarryPhase.Airborne or CarryPhase.Settling && !entry.HasBody)
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Carrying entry '{entry.Id}' is {entry.Phase} without a live physics body."));
                }
            }
        }
    }

    private sealed class ActorPlacementOracle(bool flagPlayerStuck) : IQaOracle
    {
        public string Name => "no-stuck-or-out-of-place-actors";

        public void Check(in QaStepContext context, List<QaViolation> violations)
        {
            if (flagPlayerStuck && context.Trace?.GoingStateAfter == GoingState.Stuck && IsWalkCommand(context.Command))
            {
                violations.Add(new QaViolation(Name, context.Step, context.Command, "Player became stuck while walking.", context.Action?.Answer.Came));
            }
            if (context.Truth is null) return;
            foreach (QaActorTruth actor in context.Truth.Actors)
            {
                if (!IsFinite(actor.Feet))
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Actor '{actor.Id}' has non-finite feet {actor.Feet}."));
                }
                if (string.IsNullOrWhiteSpace(actor.Place))
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Actor '{actor.Id}' has no place assigned."));
                }
                if (actor.Stuck)
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Actor '{actor.Id}' is stuck in '{actor.Place}'.", actor.Note));
                }
                if (actor.OutOfPlace)
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Actor '{actor.Id}' is out of place in '{actor.Place}'.", actor.Note));
                }
            }
        }

        private static bool IsWalkCommand(string? command)
        {
            if (string.IsNullOrWhiteSpace(command)) return false;
            string[] words = Typist.Words(command);
            if (words.Length == 0) return false;
            if (words[0].Equals("go", StringComparison.OrdinalIgnoreCase)) return true;
            return words.Length >= 3
                && words[0].Equals("within", StringComparison.OrdinalIgnoreCase)
                && words[2].Equals("go", StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class SilentRefusalOracle : IQaOracle
    {
        public string Name => "no-silent-refusals";

        public void Check(in QaStepContext context, List<QaViolation> violations)
        {
            if (context.Action is not ActionResult action || action.Duplicate) return;
            Answer answer = action.Answer;
            if (string.IsNullOrWhiteSpace(answer.Asked) || answer.Asked[0] == '#') return;

            if (answer.Refused is Refusal refused)
            {
                if (string.IsNullOrWhiteSpace(refused.Why))
                {
                    violations.Add(new QaViolation(Name, context.Step, context.Command, $"Refusal ({refused.Kind}) for '{answer.Asked}' has an empty reason."));
                }
                return;
            }

            if (action.Request.Outcome == RequestOutcome.Refused)
            {
                violations.Add(new QaViolation(Name, context.Step, context.Command, $"Request '{action.Request.RequestId}' reported Refused without a Refusal record."));
                return;
            }

            QaStepTrace? trace = context.Trace;
            if (trace is null || trace.IsAside || trace.IsPlainAction) return;

            bool noWorldChange = string.Equals(trace.WorldBefore, trace.WorldAfter, StringComparison.Ordinal);
            bool noFeedback = answer.Took == 0
                && answer.Happened.Count == 0
                && answer.New.Count == 0
                && (answer.Offers is null || answer.Offers.Count == 0)
                && answer.About is null
                && answer.Map is null
                && answer.Points is null
                && answer.Commands is null
                && answer.Holds is null
                && string.IsNullOrWhiteSpace(trace.GameOutcome);

            if (noWorldChange && noFeedback)
            {
                violations.Add(new QaViolation(
                    Name,
                    context.Step,
                    context.Command,
                    $"Command '{answer.Asked}' was silently ignored: no refusal, zero elapsed time, no state change, no events, and no outcome."));
            }
        }
    }

    private sealed class ActionContractCoherenceOracle : IQaOracle
    {
        public string Name => "action-contract-coherence";

        public void Check(in QaStepContext context, List<QaViolation> violations)
        {
            if (context.Action is not ActionResult action || action.Duplicate) return;
            if (action.Answer.Refused is not Refusal refused) return;
            if (context.Trace is not { ObservationBefore: Observation before, WorldAtObservationBefore: string observedWorld }) return;
            if (!string.Equals(observedWorld, context.Trace.WorldBefore, StringComparison.Ordinal)) return;
            if (string.IsNullOrWhiteSpace(context.Command)) return;
            string command = context.Command;

            bool wasAdvertisedAvailable = before.Actions.Any(
                item => item.Available && string.Equals(item.Command, command, StringComparison.OrdinalIgnoreCase));
            if (!wasAdvertisedAvailable) return;

            bool contradictory = refused.OfTheWords
                || refused.Kind is RefusalKind.AgainstTheRules or RefusalKind.NotReady or RefusalKind.TooFar or RefusalKind.QuestionWaiting;
            if (!contradictory) return;

            violations.Add(new QaViolation(
                Name,
                context.Step,
                context.Command,
                $"Command '{context.Command}' was advertised available=true in the immediately preceding observation, but failed with {refused.Kind}: {refused.Why}"));
        }
    }

    private sealed class NoFocusSoftlockOracle : IQaOracle
    {
        private readonly int maxHeldSteps;
        private int consecutiveHeldSteps;

        public NoFocusSoftlockOracle(int maxHeldSteps)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxHeldSteps, 1);
            this.maxHeldSteps = maxHeldSteps;
        }

        public string Name => "no-focus-softlock";

        public void Check(in QaStepContext context, List<QaViolation> violations)
        {
            if (context.Action is { Duplicate: true }) return;
            Observation obs = context.Observation;

            bool inScreenOrModal = (obs.Focus.Mode is InputFocusMode.Screen or InputFocusMode.Modal || obs.Holds.HeldBy is not null)
                && obs.Focus.Mode != InputFocusMode.Loading;
            if (inScreenOrModal && (obs.OmittedActions ?? 0) == 0 && !obs.Actions.Any(item => item.Available))
            {
                string owner = obs.Focus.Screen ?? obs.Holds.HeldBy ?? "unnamed";
                violations.Add(new QaViolation(
                    Name,
                    context.Step,
                    context.Command,
                    $"Focus softlock: mode is {obs.Focus.Mode} ({owner}) with zero available actions."));
            }

            if (context.Action is null) return;
            if (obs.Holds.Any)
            {
                consecutiveHeldSteps++;
                if (consecutiveHeldSteps >= maxHeldSteps)
                {
                    string active = string.Join(", ",
                        new[] { obs.Holds.BusyWith, obs.Holds.HeldBy }
                            .Concat(obs.Holds.UnderWay)
                            .Where(one => !string.IsNullOrWhiteSpace(one))
                            .Distinct(StringComparer.Ordinal));
                    violations.Add(new QaViolation(
                        Name,
                        context.Step,
                        context.Command,
                        $"Persistent hold softlock: Holds.Any remained true for {consecutiveHeldSteps} consecutive steps ({active})."));
                }
            }
            else
            {
                consecutiveHeldSteps = 0;
            }
        }
    }

    private sealed partial class NoLeakageOrRawIdsOracle : IQaOracle
    {
        private static readonly string[] RawMarkers =
        [
            "RustyWorlds.",
            "System.Collections.",
            "System.Linq.",
            "ActorId(",
            "EntityId(",
            "ItemDefinitionId(",
            "{0}",
            "{{",
        ];

        private readonly string[] explicitForbidden;

        public NoLeakageOrRawIdsOracle(IEnumerable<string>? forbiddenTokens) =>
            explicitForbidden = forbiddenTokens is null
                ? []
                : [.. forbiddenTokens.Where(token => !string.IsNullOrWhiteSpace(token)).Distinct(StringComparer.Ordinal)];

        public string Name => "no-leakage-or-raw-ids";

        public void Check(in QaStepContext context, List<QaViolation> violations)
        {
            string obsJson = context.Observation.ToJson();
            string? refusalWhy = context.Action?.Answer.Refused?.Why;

            foreach (string marker in RawMarkers)
            {
                if (ContainsLeak(obsJson, refusalWhy, marker))
                {
                    violations.Add(new QaViolation(
                        Name,
                        context.Step,
                        context.Command,
                        $"Channel 1 output leaked raw internal/template marker '{marker}'."));
                    return;
                }
            }

            if (GuidPattern().Match(obsJson) is { Success: true } guidMatch)
            {
                violations.Add(new QaViolation(
                    Name,
                    context.Step,
                    context.Command,
                    $"Channel 1 observation leaked raw GUID '{guidMatch.Value}'."));
                return;
            }
            if (refusalWhy is not null && GuidPattern().Match(refusalWhy) is { Success: true } refusalGuid)
            {
                violations.Add(new QaViolation(
                    Name,
                    context.Step,
                    context.Command,
                    $"Channel 1 refusal leaked raw GUID '{refusalGuid.Value}'."));
                return;
            }

            foreach (string token in explicitForbidden)
            {
                if (ContainsLeak(obsJson, refusalWhy, token))
                {
                    violations.Add(new QaViolation(
                        Name,
                        context.Step,
                        context.Command,
                        $"Channel 1 output leaked forbidden hidden token '{token}'."));
                    return;
                }
            }

            if (context.Truth is not QaTruth truth) return;

            foreach (string token in truth.HiddenTokens)
            {
                if (!string.IsNullOrWhiteSpace(token) && ContainsLeak(obsJson, refusalWhy, token))
                {
                    violations.Add(new QaViolation(
                        Name,
                        context.Step,
                        context.Command,
                        $"Channel 1 output leaked Channel 2 hidden token '{token}'."));
                    return;
                }
            }

            foreach (QaWitnessTruth witness in truth.Witnesses)
            {
                string knows = witness.Knows;
                if (knows.Length >= 4 && (knows.Contains(':') || knows.Contains('_') || knows.Contains('-')) && ContainsLeak(obsJson, refusalWhy, knows))
                {
                    violations.Add(new QaViolation(
                        Name,
                        context.Step,
                        context.Command,
                        $"Channel 1 output leaked Channel 2 witness belief '{knows}' (witness '{witness.Witness}')."));
                    return;
                }
            }

            if (truth.Actors.Count == 0) return;
            HashSet<string> playerKnown = new(StringComparer.OrdinalIgnoreCase) { "player" };
            foreach (Shown seen in context.Observation.Sees) playerKnown.Add(seen.Name);
            foreach (Shown known in context.Observation.Knows) playerKnown.Add(known.Name);
            foreach (Reported report in context.Observation.Reports) playerKnown.Add(report.Matter);

            foreach (QaActorTruth actor in truth.Actors)
            {
                if (string.IsNullOrWhiteSpace(actor.Id) || playerKnown.Contains(actor.Id)) continue;
                if (!IsInternalIdentifier(actor.Id)) continue;
                if (context.Command is not null && context.Command.Contains(actor.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (ContainsLeak(obsJson, refusalWhy, actor.Id))
                {
                    violations.Add(new QaViolation(
                        Name,
                        context.Step,
                        context.Command,
                        $"Channel 1 output leaked unseen internal actor identifier '{actor.Id}'."));
                    return;
                }
            }
        }

        private static bool ContainsLeak(string obsJson, string? refusalWhy, string token) =>
            obsJson.Contains(token, StringComparison.Ordinal)
            || (refusalWhy is not null && refusalWhy.Contains(token, StringComparison.Ordinal));

        private static bool IsInternalIdentifier(string id)
        {
            if (id.Contains('_') || id.Contains(':')) return true;
            int hyphens = 0;
            foreach (char c in id) if (c == '-') hyphens++;
            return hyphens >= 2;
        }

        [GeneratedRegex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b")]
        private static partial Regex GuidPattern();
    }

    private sealed class CustomOracle(string name, Action<QaStepContext, List<QaViolation>> check) : IQaOracle
    {
        public string Name => name;
        public void Check(in QaStepContext context, List<QaViolation> violations) => check(context, violations);
    }

    private static bool IsFinite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
