using System.Numerics;
using RustyWorlds.Reading;

namespace RustyWorlds.Playing;

/// <summary>Optional player-blind hooks for <see cref="AgentSession"/>.</summary>
public sealed record AgentSessionOptions
{
    /// <summary>Optional screen/focus provider overriding <see cref="ITypedGame.Focus"/> (return null to fall back to game/modal/world focus).</summary>
    public Func<FocusState?>? Focus { get; init; }

    /// <summary>Optional player-blind report provider overriding <see cref="ITypedGame.Reports"/>.</summary>
    public Func<IReadOnlyList<Reported>>? Reports { get; init; }

    /// <summary>Optional player-blind provider returning a compact pack/worn/journal summary (journal falls back to <see cref="ITypedGame.Journal"/> when omitted).</summary>
    public Func<PlayerInventorySummary?>? Summary { get; init; }

    /// <summary>Whether to include currently refused actions on visible/known targets with their refusal reasons.</summary>
    public bool IncludeUnavailableActions { get; init; } = true;

    /// <summary>
    /// Whether to include actions refused solely because the target is out of reach (<see cref="RefusalKind.TooFar"/>).
    /// Defaults to false because <c>go &lt;target&gt;</c> already advertises walking closer, while non-distance refusals
    /// (such as <see cref="RefusalKind.AgainstTheRules"/> or <see cref="RefusalKind.NotReady"/>) stay visible.
    /// </summary>
    public bool IncludeTooFarActions { get; init; } = false;

    /// <summary>
    /// Optional cap on <see cref="Observation.Actions"/> count (null for unlimited). Prioritizes available actions (with open
    /// screen/modal choices and nearest targets first), followed by non-distance refusals.
    /// </summary>
    public int? MaxActions { get; init; }

    /// <summary>Whether to include a player-blind <see cref="Observation.Navigation"/> local map window, frontier hints, and relative offset.</summary>
    public bool IncludeNavigation { get; init; } = true;

    /// <summary>Half-width in metres of the local explored map window in <see cref="Observation.Navigation"/> (default 10 for 21x21 m).</summary>
    public int MapWindowRadius { get; init; } = 10;

    /// <summary>Maximum number of noticed events retained in the session's cursor log.</summary>
    public int KeptEvents { get; init; } = 500;

    /// <summary>Maximum number of request-status records retained for delivery checks.</summary>
    public int KeptRequests { get; init; } = 200;
}

/// <summary>
/// Channel 1 — strictly player-blind observation and action loop over <see cref="ITypedGame"/> and <see cref="Playing.Typist"/>.
/// <para>Observing spends zero game time and never drops unread events. Request identifiers are tracked so an agent facing
/// uncertain delivery can safely query <see cref="Status(string)"/> or resend the same request ID without double-executing.</para>
/// <para>This class never references runner ground truth or invariant oracles.</para>
/// </summary>
public sealed class AgentSession : IDisposable
{
    private readonly ITypedGame game;
    private readonly Typist typist;
    private readonly AgentSessionOptions options;
    private readonly List<Told> eventLog = [];
    private readonly List<Alert> unreadAlerts = [];
    private readonly Dictionary<string, RequestRecord> requests = new(StringComparer.Ordinal);
    private readonly Queue<string> requestOrder = [];
    private readonly bool ownsTypistAttachment;
    private long sequence, lastEventNumber, acknowledgedEvent, nextRequestNumber;
    private Refusal? lastRefusal;
    private ActiveRequest? inFlight;
    private bool disposed;

    private sealed record RequestRecord(RequestStatus Status, ActionResult? Result);
    private sealed record ActiveRequest(string RequestId, string Command, double StartedAt);

    public AgentSession(ITypedGame game, Typist? typist = null, AgentSessionOptions? options = null)
    {
        this.game = game ?? throw new ArgumentNullException(nameof(game));
        this.options = options ?? new AgentSessionOptions();
        if (this.options.KeptEvents < 1) throw new ArgumentOutOfRangeException(nameof(options), "KeptEvents must be positive.");
        if (this.options.KeptRequests < 1) throw new ArgumentOutOfRangeException(nameof(options), "KeptRequests must be positive.");
        if (this.options.MapWindowRadius < 1) throw new ArgumentOutOfRangeException(nameof(options), "MapWindowRadius must be positive.");
        if (this.options.MaxActions is <= 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxActions must be positive when specified.");
        if (typist is null)
        {
            this.typist = new Typist(game);
            game.Typist = this.typist;
            ownsTypistAttachment = true;
        }
        else
        {
            this.typist = typist;
            game.Typist ??= typist;
        }
        this.typist.Noticed += RecordEvent;
    }

    /// <summary>The underlying script recorded so far.</summary>
    public IReadOnlyList<string> Script => typist.Script;

    /// <summary>Whether a command begun with <see cref="Begin"/> is still running.</summary>
    public bool UnderWay => typist.UnderWay;

    /// <summary>Highest <see cref="Told.Number"/> recorded by this session so far, or 0.</summary>
    public long LastEventNumber => lastEventNumber;

    /// <summary>Number of noticed events not yet acknowledged via <see cref="Observe"/> or <see cref="Acknowledge"/>.</summary>
    public int UnreadEventCount => eventLog.Count(one => one.Number > acknowledgedEvent);

    internal Typist Typist => typist;

    /// <summary>Internal hook notified whenever this session builds a Channel 1 observation (used by <see cref="QaRunner"/> for contract checking without incrementing sequence).</summary>
    internal Action<Observation>? Observed { get; set; }

    /// <summary>
    /// Captures a player-blind structured observation right now without spending game time or mutating world state.
    /// When <paramref name="acknowledge"/> is true (default), events returned in <see cref="Observation.Changes"/> are marked read;
    /// when false, unread events remain queued for the next observation.
    /// </summary>
    public Observation Observe(bool acknowledge = true)
    {
        EnsureNotDisposed();
        return BuildObservation(afterEvent: acknowledgedEvent, acknowledge: acknowledge, consumeAlerts: acknowledge);
    }

    /// <summary>Zero-time non-destructive snapshot that never advances the unread-event cursor.</summary>
    public Observation Peek() => Observe(acknowledge: false);

    /// <summary>
    /// Zero-time cursor read returning every retained event with <see cref="Told.Number"/> greater than
    /// <paramref name="afterEventNumber"/> without advancing or dropping the unread cursor.
    /// </summary>
    public Observation ObserveSince(long afterEventNumber)
    {
        EnsureNotDisposed();
        return BuildObservation(afterEvent: afterEventNumber, acknowledge: false, consumeAlerts: false);
    }

    /// <summary>Explicitly acknowledges events up to <paramref name="eventNumber"/>.</summary>
    public void Acknowledge(long eventNumber)
    {
        EnsureNotDisposed();
        if (eventNumber > acknowledgedEvent) acknowledgedEvent = Math.Min(eventNumber, lastEventNumber);
        if (acknowledgedEvent >= lastEventNumber) unreadAlerts.Clear();
        TrimAcknowledgedEvents();
    }

    /// <summary>
    /// Safe zero-time query for uncertain delivery ("what became of request X?").
    /// Returns <see cref="RequestOutcome.Unknown"/> if the request ID has never been seen, <see cref="RequestOutcome.InProgress"/>
    /// while it is running, or its recorded final outcome. Never mutates world state or drops unread events.
    /// </summary>
    public RequestStatus Status(string requestId)
    {
        EnsureNotDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(requestId);
        if (inFlight is not null && inFlight.RequestId == requestId)
        {
            return new RequestStatus(requestId, RequestOutcome.InProgress)
            {
                Command = inFlight.Command,
                StartedAt = Math.Round(inFlight.StartedAt, 2),
                Took = Math.Round(Math.Max(0, game.Played - inFlight.StartedAt), 3),
                Alerts = [.. typist.CurrentAlerts],
            };
        }
        return requests.TryGetValue(requestId, out RequestRecord? found)
            ? found.Status
            : new RequestStatus(requestId, RequestOutcome.Unknown);
    }

    /// <summary>
    /// Submits a command, steps it to completion, and returns its recorded <see cref="ActionResult"/>.
    /// If <paramref name="requestId"/> was already processed for the same command, returns the previously recorded result
    /// without re-executing it in the game (<see cref="ActionResult.Duplicate"/> is true).
    /// Unread events are preserved for the caller's next <see cref="Observe"/> call.
    /// </summary>
    public ActionResult Act(string command, Func<bool> step, string? requestId = null)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(step);
        string trimmed = command.Trim();
        if (!string.IsNullOrWhiteSpace(requestId) && TryReplayDuplicate(requestId, trimmed, out ActionResult? prior)) return prior!;
        Begin(trimmed, requestId);
        while (typist.UnderWay) typist.Go(1, step);
        return Finish();
    }

    /// <summary>
    /// Begins a command without stepping it to completion, returning its request identifier so callers can drive steps via
    /// <see cref="Go"/> and inspect <see cref="Status"/> while <see cref="RequestOutcome.InProgress"/>.
    /// </summary>
    public string Begin(string command, string? requestId = null)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(command);
        if (inFlight is not null || typist.UnderWay)
            throw new InvalidOperationException("Another command is already in progress. Finish it before beginning the next.");
        string trimmed = command.Trim();
        string id = string.IsNullOrWhiteSpace(requestId) ? NextRequestId() : requestId.Trim();
        if (requests.TryGetValue(id, out RequestRecord? existing))
        {
            if (!string.Equals(existing.Status.Command, trimmed, StringComparison.Ordinal))
                throw new InvalidOperationException($"Request ID '{id}' was already used for command '{existing.Status.Command}' and cannot be reused for '{trimmed}'.");
            throw new InvalidOperationException($"Request ID '{id}' has already completed. Use Act(...) for idempotent replay or Status('{id}') to inspect its outcome.");
        }
        double startedAt = game.Played;
        inFlight = new ActiveRequest(id, trimmed, startedAt);
        typist.Begin(trimmed);
        return id;
    }

    private string NextRequestId()
    {
        string candidate;
        do candidate = $"req-{++nextRequestNumber}";
        while (requests.ContainsKey(candidate) || inFlight?.RequestId == candidate);
        return candidate;
    }

    /// <summary>Advances an in-flight command begun with <see cref="Begin"/> by up to <paramref name="steps"/> game steps.</summary>
    public void Go(int steps, Func<bool> step)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(step);
        typist.Go(steps, step);
    }

    /// <summary>Completes a command begun with <see cref="Begin"/> once <see cref="UnderWay"/> is false.</summary>
    public ActionResult Finish()
    {
        EnsureNotDisposed();
        if (inFlight is null) throw new InvalidOperationException("No command is waiting to be finished.");
        if (typist.UnderWay) throw new InvalidOperationException("The command is still under way.");
        ActiveRequest active = inFlight;
        inFlight = null;

        Answer answer = typist.Answer();
        lastRefusal = answer.Refused;
        foreach (Alert alert in answer.New) unreadAlerts.Add(alert);

        // Ensure every event in Answer.Happened is in our log (in case Typist emitted one before subscription or via another path).
        foreach (Told item in answer.Happened) RecordEvent(item);

        // Build a non-destructive post-action snapshot so unread events are never dropped if the caller subsequently calls Observe().
        Observation snapshot = BuildObservation(afterEvent: acknowledgedEvent, acknowledge: false, consumeAlerts: false);

        RequestOutcome outcome = answer.Refused is not null
            ? RequestOutcome.Refused
            : answer.CutShort
                ? RequestOutcome.CutShort
                : RequestOutcome.Completed;

        RequestStatus status = new(active.RequestId, outcome)
        {
            Command = active.Command,
            StartedAt = Math.Round(active.StartedAt, 2),
            FinishedAt = Math.Round(game.Played, 2),
            Took = answer.Took,
            Came = FormatCame(answer),
            Refused = answer.Refused,
            CutShort = answer.CutShort,
            Happened = answer.Happened,
            Alerts = answer.New,
            ObservationSequence = snapshot.Sequence,
        };

        ActionResult result = new(status, answer, snapshot, Duplicate: false);
        StoreRequest(active.RequestId, new RequestRecord(status, result));
        return result;
    }

    private bool TryReplayDuplicate(string requestId, string trimmedCommand, out ActionResult? prior)
    {
        prior = null;
        string id = requestId.Trim();
        if (id.Length == 0) return false;
        if (inFlight is not null && inFlight.RequestId == id)
            throw new InvalidOperationException($"Request ID '{id}' is currently in progress.");
        if (!requests.TryGetValue(id, out RequestRecord? found)) return false;
        if (!string.Equals(found.Status.Command, trimmedCommand, StringComparison.Ordinal))
            throw new InvalidOperationException($"Request ID '{id}' was already used for command '{found.Status.Command}' and cannot be reused for '{trimmedCommand}'.");
        if (found.Result is null) return false;
        prior = found.Result with { Duplicate = true };
        return true;
    }

    private void StoreRequest(string id, RequestRecord record)
    {
        if (!requests.ContainsKey(id)) requestOrder.Enqueue(id);
        requests[id] = record;
        while (requestOrder.Count > options.KeptRequests)
        {
            string oldest = requestOrder.Dequeue();
            requests.Remove(oldest);
        }
    }

    private void RecordEvent(Told item)
    {
        if (item.Number <= lastEventNumber && eventLog.Exists(existing => existing.Number == item.Number)) return;
        eventLog.Add(item);
        if (item.Number > lastEventNumber) lastEventNumber = item.Number;
        TrimAcknowledgedEvents();
    }

    /// <summary>Applies <see cref="AgentSessionOptions.KeptEvents"/> only to already-acknowledged history so unread notices are never evicted.</summary>
    private void TrimAcknowledgedEvents()
    {
        while (eventLog.Count > options.KeptEvents && eventLog[0].Number <= acknowledgedEvent)
        {
            eventLog.RemoveAt(0);
        }
    }

    private Observation BuildObservation(long afterEvent, bool acknowledge, bool consumeAlerts)
    {
        Now now = typist.PeekNow();
        FocusState focus = ResolveFocus(now);
        IReadOnlyList<Reported> reports = options.Reports?.Invoke() ?? game.Reports;
        IReadOnlyList<AvailableAction> actions = BuildActions(now, focus, out int omittedActions);
        NavigationSlice? navigation = BuildNavigation(focus);
        PlayerInventorySummary? summary = BuildSummary();
        IReadOnlyList<Told> changes = [.. eventLog.Where(one => one.Number > afterEvent)];
        IReadOnlyList<Alert> alerts = [.. unreadAlerts];
        ActiveHolds holds = new(now.Busy, now.HeldBy, [.. game.Time.UnderWay]);

        long cursor = changes.Count > 0 ? changes[^1].Number : Math.Max(afterEvent, acknowledgedEvent);
        if (acknowledge)
        {
            acknowledgedEvent = Math.Max(acknowledgedEvent, lastEventNumber);
            TrimAcknowledgedEvents();
        }
        if (consumeAlerts) unreadAlerts.Clear();

        Observation observation = new(
            ++sequence,
            now.Scene,
            now.Played,
            now.Faces,
            focus,
            now.You,
            now.Sees,
            now.Knows,
            reports,
            actions,
            changes,
            alerts,
            holds,
            lastRefusal,
            cursor)
        {
            Navigation = navigation,
            Summary = summary,
            OmittedActions = omittedActions > 0 ? omittedActions : null,
        };
        Observed?.Invoke(observation);
        return observation;
    }

    private FocusState ResolveFocus(Now now)
    {
        if (game.Loads || game.Loading is not null) return FocusState.Loading(game.Loading ?? "Loading");
        if (options.Focus?.Invoke() is FocusState explicitFocus) return explicitFocus;
        if (game.Focus is FocusState gameFocus) return gameFocus;
        if (now.HeldBy is string held) return FocusState.Modal(held);
        return FocusState.World;
    }

    /// <summary>
    /// Builds available actions strictly from player-known sightings (<see cref="Sight.Known"/>) and declared
    /// <see cref="Actions"/>. Never reads hidden scene state or live positions of out-of-view targets.
    /// </summary>
    private IReadOnlyList<AvailableAction> BuildActions(Now now, FocusState focus, out int omitted)
    {
        omitted = 0;
        if (focus.Mode == InputFocusMode.Loading) return [];
        int dropped = 0;
        IReadOnlyList<AvailableAction> built = game.Actions.AtOneLook<IReadOnlyList<AvailableAction>>(() =>
        {
            List<AvailableAction> list = [];
            HashSet<string> seenCommands = new(StringComparer.Ordinal);
            bool held = now.HeldBy is not null || focus.Mode == InputFocusMode.Modal;
            bool prioritizeChoices = held || focus.Mode == InputFocusMode.Screen;

            if (prioritizeChoices) AddChoiceAndTargetlessActions(held, seenCommands, list);
            AddTargetActions(now, held, seenCommands, list);
            if (!prioritizeChoices) AddChoiceAndTargetlessActions(held, seenCommands, list);

            // Keep available actions ahead of unavailable refusals while preserving screen-first / nearest-first order within each tier.
            List<AvailableAction> ordered = new(list.Count);
            foreach (AvailableAction item in list) if (item.Available) ordered.Add(item);
            foreach (AvailableAction item in list) if (!item.Available) ordered.Add(item);

            if (options.MaxActions is int cap && ordered.Count > cap)
            {
                dropped = ordered.Count - cap;
                ordered.RemoveRange(cap, dropped);
            }
            return ordered;
        });
        omitted = dropped;
        return built;
    }

    private void AddTargetActions(Now now, bool held, HashSet<string> seenCommands, List<AvailableAction> list)
    {
        // 1. Target-bound actions for things currently in view (nearest first).
        foreach (Shown shown in now.Sees)
        {
            if (!game.Sight.Knows(shown.Name, out Sighting sighting)) continue;
            foreach (PlayerAction action in game.Actions.For(sighting.Thing))
            {
                if (action.Plain && action.Name != "go" && !(held && action.WhileHeld)) continue;
                AddTargetAction(action, sighting, shown, seenCommands, list);
            }
        }

        // 2. Navigation / known-target actions for remembered or on-map things out of view.
        //    Strictly uses player's remembered sighting (never live coordinates of unseen targets).
        foreach (Shown known in now.Knows)
        {
            if (!game.Sight.Knows(known.Name, out Sighting sighting)) continue;
            foreach (PlayerAction action in game.Actions.For(sighting.Thing))
            {
                if (action.On != ActsOn.WhatIsKnown) continue;
                if (action.Plain && action.Name != "go" && !(held && action.WhileHeld)) continue;
                AddTargetAction(action, sighting, known, seenCommands, list);
            }
        }
    }

    private void AddChoiceAndTargetlessActions(bool held, HashSet<string> seenCommands, List<AvailableAction> list)
    {
        // 3. Targetless and choice-based actions (such as pack, reload, eat apple, and Plain+WhileHeld actions like travel while held).
        foreach (PlayerAction action in game.Actions.All)
        {
            if (action.Plain && !(held && action.WhileHeld)) continue;
            if (action.On == ActsOn.Nothing)
            {
                if (action.NeedsMuch) continue;
                Asked asked = new(action.Name);
                Refusal? refusal = game.Actions.WouldRefuse(asked);
                if (!ShouldInclude(refusal)) continue;
                if (!seenCommands.Add(action.Name)) continue;
                list.Add(new AvailableAction(action.Name, action.Name, Short(action.Says))
                {
                    Available = refusal is null,
                    RefusalKind = refusal?.Kind,
                    Refused = refusal?.Why,
                    Minded = refusal is null && action.Minded?.Invoke(asked) == true,
                });
            }
            else if (action.On == ActsOn.AChoice || action.Choices is not null)
            {
                foreach (string choice in action.Choices?.Invoke() ?? [])
                {
                    Asked asked = new(action.Name, choice, action.NeedsMuch ? action.Much?.Least : null);
                    string command = asked.ToString();
                    Refusal? refusal = game.Actions.WouldRefuse(asked);
                    if (!ShouldInclude(refusal)) continue;
                    if (!seenCommands.Add(command)) continue;
                    list.Add(new AvailableAction(command, action.Name, Short(action.Says))
                    {
                        Choice = choice,
                        Available = refusal is null,
                        RefusalKind = refusal?.Kind,
                        Refused = refusal?.Why,
                        Minded = refusal is null && action.Minded?.Invoke(asked) == true,
                    });
                }
            }
        }
    }

    private bool ShouldInclude(Refusal? refusal) =>
        refusal is null
        || (options.IncludeUnavailableActions && (options.IncludeTooFarActions || refusal.Kind != RefusalKind.TooFar));

    private NavigationSlice? BuildNavigation(FocusState focus)
    {
        if (!options.IncludeNavigation || focus.Mode == InputFocusMode.Loading) return null;
        Vector3 delta = game.Feet - typist.Origin;
        RelativeOffset offset = new(Math.Round(delta.X, 1), Math.Round(-delta.Z, 1), Math.Round(delta.Y, 1));
        SeenGround? ground = typist.Ground;
        Map? map = ground?.DrawWindow(game.Feet, options.MapWindowRadius);
        IReadOnlyList<FrontierHint> frontiers = ground?.Frontiers(game.Feet) ?? [];
        return new NavigationSlice(offset, map, frontiers);
    }

    private PlayerInventorySummary? BuildSummary()
    {
        PlayerInventorySummary? provided = options.Summary?.Invoke();
        string? pack = NonBlank(provided?.Pack);
        string? worn = NonBlank(provided?.Worn);
        string? journal = NonBlank(provided?.Journal) ?? BuildJournalSummary(game.Journal);
        return pack is null && worn is null && journal is null ? null : new PlayerInventorySummary(pack, worn, journal);
    }

    private static string? BuildJournalSummary(Journal? journal)
    {
        if (journal is null) return null;
        List<string> titles = [.. journal.Read.Select(one => one.Title)];
        int notes = journal.Notes.Count;
        if (titles.Count == 0 && notes == 0) return null;
        List<string> parts = [];
        if (titles.Count > 0)
        {
            const int shownMax = 3;
            string preview = string.Join(", ", titles.Take(shownMax));
            if (titles.Count > shownMax) preview += $", +{titles.Count - shownMax} more";
            parts.Add($"{titles.Count} read ({preview})");
        }
        if (notes > 0) parts.Add(notes == 1 ? "1 note" : $"{notes} notes");
        return string.Join("; ", parts);
    }

    private static string? NonBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void AddTargetAction(
        PlayerAction action,
        in Sighting sighting,
        Shown shown,
        HashSet<string> seenCommands,
        List<AvailableAction> into)
    {
        if (action.NeedsMuch) return;
        Asked asked = new(action.Name, shown.Name);
        string command = asked.ToString();
        if (!seenCommands.Add(command)) return;
        Refusal? refusal = game.Actions.WouldRefuse(asked);
        if (!ShouldInclude(refusal)) return;
        Asked withId = asked with { Id = sighting.Thing.Id };
        into.Add(new AvailableAction(command, action.Name, AnswerWords.Where(shown.At))
        {
            Target = shown.Name,
            Available = refusal is null,
            RefusalKind = refusal?.Kind,
            Refused = refusal?.Why,
            Minded = refusal is null && action.Minded?.Invoke(withId) == true,
        });
    }

    private static string? FormatCame(Answer answer)
    {
        if (answer.Refused is not null) return answer.Came;

        // Structured aside replies (help, look <target>, map, compass) carry their payload outside Answer.Came;
        // surface their player-facing text on RequestStatus.Came so Channel 1 callers see the full reply.
        if (answer.Commands is not null || answer.About is not null || answer.Map is not null || answer.Points is not null)
        {
            string formatted = AnswerWords.Of(answer);
            if (!string.IsNullOrWhiteSpace(formatted)) return formatted;
        }

        if (answer.Offers is { Count: > 0 } offers)
        {
            string lines = string.Join('\n', offers.Select(offer =>
                $"  {offer.Line}: {offer.Says}{(offer.Refused is string why ? $" [unavailable: {why}]" : "")}"));
            return string.IsNullOrWhiteSpace(answer.Came) ? lines : $"{answer.Came}\n{lines}";
        }

        return answer.Came;
    }

    private static string Short(string says) =>
        says.IndexOf(". ", StringComparison.Ordinal) is int end and >= 0 ? says[..(end + 1)] : says;

    private void EnsureNotDisposed()
    {
        if (disposed) throw new ObjectDisposedException(nameof(AgentSession));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        typist.Noticed -= RecordEvent;
        if (ownsTypistAttachment && ReferenceEquals(game.Typist, typist)) game.Typist = null;
    }
}
