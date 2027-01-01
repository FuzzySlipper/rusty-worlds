using System.Globalization;
using System.Text.Json.Serialization;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Lasting;

namespace RustyWorlds.Trading;

/// <summary>Lifecycle state of a standing directive.</summary>
public enum DirectiveStatus
{
    Active,
    Paused,
    Completed,
    Cancelled,
}

/// <summary>Common high-level standing postures. Games may use these or define any strings of their own.</summary>
public static class StandingPosture
{
    public const string Hold = "hold";
    public const string Accumulate = "accumulate";
    public const string Trade = "trade";
    public const string Skim = "skim";
    public const string Supply = "supply";
    public const string Evacuate = "evacuate";
}

/// <summary>Common reasons a standing directive pauses or ends.</summary>
public static class DirectiveReason
{
    public const string SiteRuined = "site ruined";
    public const string StashThreatened = "stash threatened";
    public const string Shortage = "shortage";
    public const string RouteBlocked = "route blocked";
    public const string Evacuated = "evacuated";
    public const string PartiallyEvacuated = "partially evacuated";
    public const string EvacuationBlocked = "evacuation blocked";
    public const string Cancelled = "cancelled";
}

/// <summary>Specification for issuing a new standing directive.</summary>
/// <param name="Kind">Venture or agent kind (e.g. "wagon", "shop-stake", "workshop").</param>
/// <param name="Agent">Stable id or name of the hired agent, wagon, or stake carrying out the order.</param>
/// <param name="Principal">Who issued the directive (player, NPC, household, or faction).</param>
/// <param name="Posture">High-level standing order (e.g. <see cref="StandingPosture.Accumulate"/>, <see cref="StandingPosture.Trade"/>).</param>
/// <param name="FirstAt">First world moment on the clock when the directive should run.</param>
public sealed record DirectiveSpec(string Kind, string Agent, Owner Principal, string Posture, double FirstAt)
{
    /// <summary>Optional <see cref="Site.Name"/> this directive operates at.</summary>
    public string? Site { get; init; }

    /// <summary>Optional <see cref="SitePart.Name"/> within <see cref="Site"/> (null means the whole site).</summary>
    public string? Part { get; init; }

    /// <summary>Optional primary stash container thing id this directive works from or protects.</summary>
    public string? Stash { get; init; }

    /// <summary>Optional fallback container thing id to evacuate goods into when <see cref="Stash"/> is threatened.</summary>
    public string? FallbackStash { get; init; }

    /// <summary>Optional road or route name (for hired wagons / trade runs).</summary>
    public string? Route { get; init; }

    /// <summary>Whether to pause automatically if <see cref="Site"/> (or <see cref="Part"/>) is ruined (<see cref="Left.Gone"/>).</summary>
    public bool PauseOnRuin { get; init; } = true;

    /// <summary>Whether to trigger evacuation when <see cref="Stash"/> is threatened in <see cref="Stashes"/>.</summary>
    public bool EvacuateWhenThreatened { get; init; }
}

/// <summary>One standing directive assigned to a hired wagon, shop stake, or workshop agent.</summary>
public sealed record Directive(long Number, string Kind, string Agent, Owner Principal, string Posture, double IssuedAt)
{
    public string? Site { get; init; }
    public string? Part { get; init; }
    public string? Stash { get; init; }
    public string? FallbackStash { get; init; }
    public string? Route { get; init; }
    public bool PauseOnRuin { get; init; } = true;
    public bool EvacuateWhenThreatened { get; init; }
    public DirectiveStatus Status { get; init; }
    public double? NextAt { get; init; }
    public double? LastAt { get; init; }
    public double? EndedAt { get; init; }
    public int Runs { get; init; }
    public string? PauseReason { get; init; }
    public string? LastSummary { get; init; }

    /// <summary>Total item pieces moved during the most recent evacuation step, if any.</summary>
    public ulong? LastMoved { get; init; }

    /// <summary>Hazard name of the active stash threat already handled while active, persisted across save/reload.</summary>
    public string? HandledThreat { get; init; }

    /// <summary>Start moment of the active stash threat already handled while active, persisted across save/reload.</summary>
    public double? HandledThreatSince { get; init; }

    /// <summary>Whether the current site-ruin state has already been handled while active, persisted across save/reload.</summary>
    public bool HandledRuin { get; init; }

    public bool IsEnded => Status is DirectiveStatus.Completed or DirectiveStatus.Cancelled;
}

/// <summary>What came of one standing directive tick on the clock.</summary>
public readonly record struct DirectiveOutcome
{
    internal enum OutcomeKind { Continue, Pause, Evacuated, Complete, Abort }

    /// <summary>Step succeeded; continue at <paramref name="nextAt"/> (must be later than the current moment).</summary>
    public static DirectiveOutcome Continue(double nextAt, string? summary = null) =>
        new() { Kind = OutcomeKind.Continue, NextAt = nextAt, Summary = summary };

    /// <summary>
    /// Pause due to shortage, blocked route, missing agent, blocked evacuation, or site ruin. Provide <paramref name="retryAt"/>
    /// to re-check on a schedule, or leave null to wait for <see cref="Directives.Look"/> / <see cref="Directives.Resume"/>.
    /// </summary>
    public static DirectiveOutcome Pause(string reason, double? retryAt = null, string? summary = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new() { Kind = OutcomeKind.Pause, Reason = reason, NextAt = retryAt, Summary = summary };
    }

    /// <summary>
    /// Goods were evacuated (completely or partially); pauses with <paramref name="pauseReason"/> (defaults to
    /// <see cref="DirectiveReason.Evacuated"/>) unless <paramref name="nextAt"/> is provided to keep operating.
    /// </summary>
    public static DirectiveOutcome Evacuated(string? summary = null, double? nextAt = null, string? pauseReason = null, ulong? moved = null) =>
        new() { Kind = OutcomeKind.Evacuated, Summary = summary, NextAt = nextAt, Reason = pauseReason, Moved = moved };

    /// <summary>Directive fulfilled its standing goal and ends cleanly.</summary>
    public static DirectiveOutcome Complete(string? summary = null) =>
        new() { Kind = OutcomeKind.Complete, Summary = summary };

    /// <summary>Directive failed or was terminated permanently (e.g. agent lost, contract voided).</summary>
    public static DirectiveOutcome Abort(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new() { Kind = OutcomeKind.Abort, Reason = reason };
    }

    internal OutcomeKind Kind { get; private init; }
    internal double? NextAt { get; private init; }
    internal string? Reason { get; private init; }
    internal string? Summary { get; private init; }
    internal ulong? Moved { get; private init; }
}

/// <summary>What a game decides when standing directives execute, encounter ruin or threat, or look to resume.</summary>
public interface IDirectiveRules
{
    /// <summary>Executes one step of a standing directive at its exact clock moment.</summary>
    DirectiveOutcome Execute(Directive directive, double at);

    /// <summary>Called when a directive's bound site or site part is ruined (<see cref="Left.Gone"/>). Defaults to pausing with <see cref="DirectiveReason.SiteRuined"/>.</summary>
    DirectiveOutcome OnRuin(Directive directive, double at) => DirectiveOutcome.Pause(DirectiveReason.SiteRuined);

    /// <summary>
    /// Called when a directive with <see cref="Directive.EvacuateWhenThreatened"/> sees its stash under active threat.
    /// Returning null lets <see cref="Directives"/> perform default evacuation to <see cref="Directive.FallbackStash"/>
    /// via <see cref="Stashes.Evacuate(string, string, out Refused?, Cause?)"/> (distinguishing complete, partial, empty, and blocked transfers).
    /// </summary>
    DirectiveOutcome? OnThreat(Directive directive, Stash stash, double at) => null;

    /// <summary>
    /// Asked during <see cref="Directives.Look"/> for a paused directive with no scheduled retry: return the next due moment
    /// (&gt;= <paramref name="now"/>) to resume it, or null to stay paused.
    /// </summary>
    double? CanResume(Directive directive, double now) => null;

    /// <summary>Optional notification whenever a directive is issued, executed, paused, resumed, redirected, evacuated, partially evacuated, or ended.</summary>
    void Changed(Directive directive, double at, string what) { }
}

/// <summary>Serializable state of one standing directive.</summary>
public sealed record DirectiveState(
    long Number,
    string Kind,
    string Agent,
    string Principal,
    string Posture,
    double IssuedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Site = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Part = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Stash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? FallbackStash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Route = null,
    bool PauseOnRuin = true,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool EvacuateWhenThreatened = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] DirectiveStatus Status = DirectiveStatus.Active,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double? NextAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double? LastAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double? EndedAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Runs = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? PauseReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? LastSummary = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ulong? LastMoved = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? HandledThreat = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double? HandledThreatSince = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool HandledRuin = false);

/// <summary>Serializable state of all standing directives.</summary>
/// <param name="Given">Highest directive number ever issued.</param>
/// <param name="All">All kept directives in issue order.</param>
public sealed record DirectivesState(long Given, IReadOnlyList<DirectiveState> All);

/// <summary>
/// Clock-driven owner for lightweight high-level standing directives assigned to hired wagons, shop stakes, or workshop
/// agents (hold/accumulate, trade/skim, evacuate if threatened, pause on shortage or site ruin).
/// <para>Wire to the single <see cref="Time.Clock"/> via <see cref="Time.Due"/> (<see cref="NextAt"/>, <see cref="SettleAt"/>)
/// and optionally <see cref="Time.LooksAgain"/> (<see cref="Look"/>) for immediate threat evacuation and resume checks.</para>
/// </summary>
public sealed class Directives
{
    private readonly IDirectiveRules rules;
    private readonly Ownership? ownership;
    private readonly List<Directive> all = [];
    private long given;
    private double? next;
    private bool reckoned = true;

    public Directives(IDirectiveRules rules, Ownership? ownership = null)
    {
        this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        this.ownership = ownership;
    }

    /// <summary>Optional <see cref="Lasting.Sites"/> for automatic site-ruin checks and rebuild resumption.</summary>
    public Sites? Sites { get; init; }

    /// <summary>Optional <see cref="Lasting.Stashes"/> for automatic threat detection and evacuation.</summary>
    public Stashes? Stashes { get; init; }

    /// <summary>All tracked directives in the order in which they were issued.</summary>
    public IReadOnlyList<Directive> All => all;

    /// <summary>Changes with every directive mutation.</summary>
    public ulong Revision { get; private set; }

    /// <summary>Next world moment at which any directive is due, or null while none is scheduled. Allocates nothing once reckoned.</summary>
    public double? NextAt
    {
        get
        {
            if (reckoned) return next;
            next = null;
            for (int i = 0; i < all.Count; i++)
            {
                Directive one = all[i];
                if (!one.IsEnded && one.NextAt is double at && !(next <= at)) next = at;
            }
            reckoned = true;
            return next;
        }
    }

    /// <summary>Issues a new standing directive.</summary>
    public Directive Issue(DirectiveSpec spec, double issuedAt)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Agent);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Posture);
        if (!double.IsFinite(issuedAt)) throw new ArgumentOutOfRangeException(nameof(issuedAt));
        if (!double.IsFinite(spec.FirstAt) || spec.FirstAt < issuedAt)
            throw new ArgumentOutOfRangeException(nameof(spec), $"Directive for '{spec.Agent}' issued at {issuedAt} cannot first run at {spec.FirstAt}.");

        Directive created = new(++given, spec.Kind, spec.Agent, spec.Principal, spec.Posture, issuedAt)
        {
            Site = spec.Site,
            Part = spec.Part,
            Stash = spec.Stash,
            FallbackStash = spec.FallbackStash,
            Route = spec.Route,
            PauseOnRuin = spec.PauseOnRuin,
            EvacuateWhenThreatened = spec.EvacuateWhenThreatened,
            Status = DirectiveStatus.Active,
            NextAt = spec.FirstAt,
        };
        all.Add(created);
        Touch();
        rules.Changed(created, issuedAt, "issued");
        return created;
    }

    /// <summary>Finds a directive by its unique number, or null.</summary>
    public Directive? Find(long number)
    {
        for (int i = 0; i < all.Count; i++)
            if (all[i].Number == number) return all[i];
        return null;
    }

    /// <summary>All directives assigned to <paramref name="agent"/>.</summary>
    public IReadOnlyList<Directive> ByAgent(string agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        List<Directive> result = [];
        for (int i = 0; i < all.Count; i++)
            if (all[i].Agent == agent) result.Add(all[i]);
        return result;
    }

    /// <summary>All directives issued by <paramref name="principal"/>.</summary>
    public IReadOnlyList<Directive> OfPrincipal(in Owner principal)
    {
        List<Directive> result = [];
        for (int i = 0; i < all.Count; i++)
            if (all[i].Principal == principal) result.Add(all[i]);
        return result;
    }

    /// <summary>Changes a standing directive's high-level posture (and optionally next check or fallback stash) without replacing it.</summary>
    public Directive Redirect(long number, string posture, double now, double? nextAt = null, string? fallbackStash = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(posture);
        int index = RequireActiveOrPaused(number);
        Directive current = all[index];
        if (nextAt is double scheduled && (!double.IsFinite(scheduled) || scheduled < now))
            throw new ArgumentOutOfRangeException(nameof(nextAt), $"Cannot schedule directive #{number} at {scheduled} before {now}.");
        Directive updated = current with
        {
            Posture = posture,
            NextAt = nextAt ?? current.NextAt,
            FallbackStash = fallbackStash ?? current.FallbackStash,
        };
        all[index] = updated;
        Touch();
        rules.Changed(updated, now, "redirected");
        return updated;
    }

    /// <summary>Pauses an active directive explicitly.</summary>
    public Directive Pause(long number, string reason, double now, double? retryAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        int index = RequireActiveOrPaused(number);
        if (retryAt is double retry && (!double.IsFinite(retry) || retry <= now))
            throw new ArgumentOutOfRangeException(nameof(retryAt), $"Retry time {retry} must be later than {now}.");
        Directive updated = all[index] with { Status = DirectiveStatus.Paused, PauseReason = reason, NextAt = retryAt };
        all[index] = updated;
        Touch();
        rules.Changed(updated, now, "paused");
        return updated;
    }

    /// <summary>Resumes a paused directive at <paramref name="nextAt"/>.</summary>
    public Directive Resume(long number, double nextAt)
    {
        if (!double.IsFinite(nextAt)) throw new ArgumentOutOfRangeException(nameof(nextAt));
        int index = RequireActiveOrPaused(number);
        Directive updated = all[index] with { Status = DirectiveStatus.Active, PauseReason = null, NextAt = nextAt, HandledThreat = null, HandledThreatSince = null, HandledRuin = false };
        all[index] = updated;
        Touch();
        rules.Changed(updated, nextAt, "resumed");
        return updated;
    }

    /// <summary>Cancels a directive permanently.</summary>
    public bool Cancel(long number, double now, string? reason = null)
    {
        int index = IndexOf(number);
        if (index < 0 || all[index].IsEnded) return false;
        Directive updated = all[index] with
        {
            Status = DirectiveStatus.Cancelled,
            PauseReason = reason ?? DirectiveReason.Cancelled,
            NextAt = null,
            EndedAt = now,
            HandledThreat = null,
            HandledThreatSince = null,
            HandledRuin = false,
        };
        all[index] = updated;
        Touch();
        rules.Changed(updated, now, "cancelled");
        return true;
    }

    /// <summary>Removes a directive record (typically after it has completed or been cancelled).</summary>
    public bool Remove(long number)
    {
        int index = IndexOf(number);
        if (index < 0) return false;
        all.RemoveAt(index);
        Touch();
        return true;
    }

    /// <summary>Settles every directive due up to <paramref name="now"/>, moment by moment.</summary>
    public void Settle(double now)
    {
        while (NextAt is double at && at <= now) SettleAt(at);
    }

    /// <summary>
    /// Settles directives due at or before <paramref name="at"/> in issue order (<see cref="Directive.Number"/>).
    /// Allocates nothing when no directive is due.
    /// </summary>
    public void SettleAt(double at)
    {
        if (!(NextAt <= at)) return;
        List<long> due = [];
        for (int i = 0; i < all.Count; i++)
        {
            Directive one = all[i];
            if (!one.IsEnded && one.NextAt is double when && when <= at) due.Add(one.Number);
        }

        for (int i = 0; i < due.Count; i++)
        {
            int index = IndexOf(due[i]);
            if (index < 0) continue;
            Directive current = all[index];
            if (current.IsEnded || current.NextAt is not double dueAt || dueAt > at) continue;

            if (current.Status == DirectiveStatus.Paused)
            {
                current = current with { Status = DirectiveStatus.Active, PauseReason = null };
                all[index] = current;
            }

            DirectiveOutcome outcome = RunOne(current, dueAt);
            ApplyOutcome(current.Number, dueAt, outcome);
        }
    }

    /// <summary>
    /// Reacts to non-time changes (wire to <see cref="Time.LooksAgain"/>): triggers immediate evacuation for active
    /// directives whose stash just became threatened, pauses active directives whose site was ruined, and resumes paused
    /// directives whose ruin cleared or whose <see cref="IDirectiveRules.CanResume"/> returns a moment. Allocates nothing when idle.
    /// </summary>
    public bool Look(double now)
    {
        bool changed = false;
        for (int i = 0; i < all.Count; i++)
        {
            Directive one = all[i];
            if (one.IsEnded) continue;

            if (one.Status == DirectiveStatus.Active && one.EvacuateWhenThreatened && one.Stash is string stashId && Stashes is not null)
            {
                if (Stashes.IsThreatened(stashId) && Stashes.TryGet(stashId, out Stash? stash))
                {
                    double since = stash.ThreatenedSince ?? now;
                    if (one.HandledThreat != stash.Threat || one.HandledThreatSince != since)
                    {
                        all[i] = one = one with { HandledThreat = stash.Threat, HandledThreatSince = since };
                        DirectiveOutcome outcome = HandleThreat(one, stash, now);
                        ApplyOutcome(one.Number, now, outcome);
                        changed = true;
                        continue;
                    }
                }
                else if (one.HandledThreat is not null || one.HandledThreatSince is not null)
                {
                    all[i] = one = one with { HandledThreat = null, HandledThreatSince = null };
                }
            }

            if (one.Status == DirectiveStatus.Active && one.PauseOnRuin)
            {
                if (IsSiteRuined(one))
                {
                    if (!one.HandledRuin)
                    {
                        all[i] = one = one with { HandledRuin = true };
                        DirectiveOutcome outcome = rules.OnRuin(one, now);
                        ApplyOutcome(one.Number, now, outcome);
                        changed = true;
                        continue;
                    }
                }
                else if (one.HandledRuin)
                {
                    all[i] = one = one with { HandledRuin = false };
                }
            }

            if (one.Status == DirectiveStatus.Paused && one.NextAt is null)
            {
                if (one.PauseReason == DirectiveReason.SiteRuined && IsSiteRuined(one)) continue;
                if (rules.CanResume(one, now) is double nextAt)
                {
                    if (!double.IsFinite(nextAt) || nextAt < now)
                        throw new InvalidOperationException($"Directive #{one.Number} cannot resume at {nextAt} before {now}.");
                    Directive resumed = one with { Status = DirectiveStatus.Active, PauseReason = null, NextAt = nextAt, HandledThreat = null, HandledThreatSince = null, HandledRuin = false };
                    all[i] = resumed;
                    Touch();
                    rules.Changed(resumed, now, "resumed");
                    changed = true;
                }
            }
        }
        return changed;
    }

    /// <summary>Reads all directives for saving.</summary>
    public DirectivesState Read()
    {
        DirectiveState[] states = new DirectiveState[all.Count];
        for (int i = 0; i < all.Count; i++)
        {
            Directive one = all[i];
            states[i] = new(
                one.Number, one.Kind, one.Agent, WriteOwner(one.Principal), one.Posture, one.IssuedAt,
                one.Site, one.Part, one.Stash, one.FallbackStash, one.Route,
                one.PauseOnRuin, one.EvacuateWhenThreatened,
                one.Status, one.NextAt, one.LastAt, one.EndedAt, one.Runs, one.PauseReason, one.LastSummary,
                one.LastMoved, one.HandledThreat, one.HandledThreatSince, one.HandledRuin);
        }
        return new(given, states);
    }

    /// <summary>Restores directives from a save.</summary>
    public void Restore(DirectivesState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        all.Clear();
        given = saved.Given;
        foreach (DirectiveState one in saved.All)
        {
            if (one.Number > given) given = one.Number;
            all.Add(new Directive(one.Number, one.Kind, one.Agent, ReadOwner(one.Principal), one.Posture, one.IssuedAt)
            {
                Site = one.Site,
                Part = one.Part,
                Stash = one.Stash,
                FallbackStash = one.FallbackStash,
                Route = one.Route,
                PauseOnRuin = one.PauseOnRuin,
                EvacuateWhenThreatened = one.EvacuateWhenThreatened,
                Status = one.Status,
                NextAt = one.NextAt,
                LastAt = one.LastAt,
                EndedAt = one.EndedAt,
                Runs = one.Runs,
                PauseReason = one.PauseReason,
                LastSummary = one.LastSummary,
                LastMoved = one.LastMoved,
                HandledThreat = one.HandledThreat,
                HandledThreatSince = one.HandledThreatSince,
                HandledRuin = one.HandledRuin,
            });
        }
        Touch();
    }

    private DirectiveOutcome RunOne(Directive directive, double at)
    {
        if (directive.EvacuateWhenThreatened && directive.Stash is string stashId && Stashes is not null
            && Stashes.IsThreatened(stashId) && Stashes.TryGet(stashId, out Stash? stash))
        {
            if (IndexOf(directive.Number) is >= 0 and int idx)
                all[idx] = directive = all[idx] with { HandledThreat = stash.Threat, HandledThreatSince = stash.ThreatenedSince ?? at };
            return HandleThreat(directive, stash, at);
        }

        if (directive.PauseOnRuin && IsSiteRuined(directive))
        {
            if (IndexOf(directive.Number) is >= 0 and int idx)
                all[idx] = directive = all[idx] with { HandledRuin = true };
            return rules.OnRuin(directive, at);
        }

        if ((directive.HandledThreat is not null || directive.HandledThreatSince is not null || directive.HandledRuin) && IndexOf(directive.Number) is >= 0 and int clearIdx)
            all[clearIdx] = directive = all[clearIdx] with { HandledThreat = null, HandledThreatSince = null, HandledRuin = false };

        return rules.Execute(directive, at);
    }

    private DirectiveOutcome HandleThreat(Directive directive, Stash stash, double at)
    {
        if (rules.OnThreat(directive, stash, at) is DirectiveOutcome custom) return custom;
        if (Stashes is not null && !string.IsNullOrWhiteSpace(directive.FallbackStash))
        {
            Handover? done = Stashes.Evacuate(stash.Thing, directive.FallbackStash, out Refused? why, new Cause("evacuated", Because: stash.Threat));
            if (done is null)
            {
                if (why is { Stop: ContainerStop.SourceShort })
                    return DirectiveOutcome.Pause(DirectiveReason.StashThreatened, summary: $"nothing to evacuate from {stash.Thing}");
                return DirectiveOutcome.Pause(DirectiveReason.EvacuationBlocked, summary: $"evacuation to {directive.FallbackStash} blocked ({why?.Stop})");
            }
            ulong moved = 0;
            for (int i = 0; i < done.Went.Count; i++) moved += done.Went[i].Count;
            if (why is Refused partial)
                return DirectiveOutcome.Evacuated($"partially evacuated to {directive.FallbackStash} ({partial.Stop})", pauseReason: DirectiveReason.PartiallyEvacuated, moved: moved);
            return DirectiveOutcome.Evacuated($"evacuated to {directive.FallbackStash}", moved: moved);
        }
        return DirectiveOutcome.Pause(DirectiveReason.StashThreatened);
    }

    private void ApplyOutcome(long number, double at, in DirectiveOutcome outcome)
    {
        int index = IndexOf(number);
        if (index < 0) return;
        Directive current = all[index];
        if (current.IsEnded) return;

        Directive updated;
        string what;
        switch (outcome.Kind)
        {
            case DirectiveOutcome.OutcomeKind.Continue:
                if (outcome.NextAt is not double nextAt || !double.IsFinite(nextAt) || nextAt <= at)
                    throw new InvalidOperationException($"Directive #{number} ('{current.Agent}') ran at {at} and must schedule a later moment, not {outcome.NextAt}.");
                updated = current with
                {
                    Status = DirectiveStatus.Active,
                    NextAt = nextAt,
                    LastAt = at,
                    Runs = current.Runs + 1,
                    PauseReason = null,
                    LastSummary = outcome.Summary ?? current.LastSummary,
                };
                what = "executed";
                break;

            case DirectiveOutcome.OutcomeKind.Pause:
                if (outcome.NextAt is double retryAt && (!double.IsFinite(retryAt) || retryAt <= at))
                    throw new InvalidOperationException($"Directive #{number} ('{current.Agent}') paused at {at} with invalid retry time {retryAt}.");
                updated = current with
                {
                    Status = DirectiveStatus.Paused,
                    NextAt = outcome.NextAt,
                    LastAt = at,
                    PauseReason = outcome.Reason,
                    LastSummary = outcome.Summary ?? current.LastSummary,
                };
                what = "paused";
                break;

            case DirectiveOutcome.OutcomeKind.Evacuated:
                if (outcome.NextAt is double after && (!double.IsFinite(after) || after <= at))
                    throw new InvalidOperationException($"Directive #{number} ('{current.Agent}') evacuated at {at} with invalid next time {after}.");
                string? pauseReason = outcome.NextAt is null ? (outcome.Reason ?? DirectiveReason.Evacuated) : null;
                updated = current with
                {
                    Status = outcome.NextAt is not null ? DirectiveStatus.Active : DirectiveStatus.Paused,
                    NextAt = outcome.NextAt,
                    LastAt = at,
                    Runs = current.Runs + 1,
                    PauseReason = pauseReason,
                    LastSummary = outcome.Summary ?? pauseReason ?? DirectiveReason.Evacuated,
                    LastMoved = outcome.Moved ?? current.LastMoved,
                };
                what = pauseReason == DirectiveReason.PartiallyEvacuated ? "partially evacuated" : "evacuated";
                break;

            case DirectiveOutcome.OutcomeKind.Complete:
                updated = current with
                {
                    Status = DirectiveStatus.Completed,
                    NextAt = null,
                    LastAt = at,
                    EndedAt = at,
                    Runs = current.Runs + 1,
                    PauseReason = null,
                    LastSummary = outcome.Summary ?? current.LastSummary,
                };
                what = "completed";
                break;

            case DirectiveOutcome.OutcomeKind.Abort:
                updated = current with
                {
                    Status = DirectiveStatus.Cancelled,
                    NextAt = null,
                    LastAt = at,
                    EndedAt = at,
                    PauseReason = outcome.Reason,
                };
                what = "aborted";
                break;

            default:
                return;
        }

        all[index] = updated;
        Touch();
        rules.Changed(updated, at, what);
    }

    private bool IsSiteRuined(Directive directive)
    {
        if (Sites is null || directive.Site is null || !Sites.TryGet(directive.Site, out Site? site)) return false;
        if (directive.Part is string partName) return site.Part(partName).Left == Left.Gone;
        if (site.Parts.Count == 0) return false;
        for (int i = 0; i < site.Parts.Count; i++)
            if (site.Parts[i].Left != Left.Gone) return false;
        return true;
    }

    private int IndexOf(long number)
    {
        for (int i = 0; i < all.Count; i++)
            if (all[i].Number == number) return i;
        return -1;
    }

    private int RequireActiveOrPaused(long number)
    {
        int index = IndexOf(number);
        if (index < 0) throw new ArgumentException($"Directive #{number} does not exist.", nameof(number));
        if (all[index].IsEnded) throw new InvalidOperationException($"Directive #{number} has already ended ({all[index].Status}).");
        return index;
    }

    private void Touch()
    {
        Revision++;
        reckoned = false;
    }

    private string WriteOwner(in Owner owner)
    {
        if (ownership is not null) return ownership.Write(owner);
        if (owner.Person is ActorId who) return $"@{who.Value.ToString(CultureInfo.InvariantCulture)}";
        return owner.Group is string group ? Uri.EscapeDataString(group) : "";
    }

    private Owner ReadOwner(string written)
    {
        if (ownership is not null) return ownership.ReadOwner(written);
        if (string.IsNullOrEmpty(written)) return Owner.Nobody;
        if (written[0] != '@') return Owner.Of(Uri.UnescapeDataString(written));
        return Owner.Of(new ActorId(ulong.Parse(written[1..], CultureInfo.InvariantCulture)));
    }
}
