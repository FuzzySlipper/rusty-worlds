using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>
/// Stable reference from a projected screen row back to a live world thing and lot (or the whole container / thing
/// when <see cref="Lot"/> is null). Lets a screen or game-owned inventory UI submit an ordinary action into live
/// <see cref="Uses"/> and track its outcome without mirroring containers or stepping <see cref="Uses"/> synchronously.
/// </summary>
/// <param name="Thing">The world thing or person that owns the action (<see cref="Playing.Thing.Id"/>).</param>
/// <param name="Made">Which making of <paramref name="Thing"/> (<see cref="Usable.Actor"/> entity) was projected.</param>
/// <param name="Lot">Which lot the row represents, or null for the whole container or a whole-thing use.</param>
public readonly record struct LotRef(string Thing, EntityId Made, Lot? Lot = null)
{
    /// <summary>Stable key of the referenced lot (<see cref="Handling.Lot.Key"/>), or null for a whole-container or whole-thing reference.</summary>
    public string? Key => Lot?.Key;

    /// <summary>Optional target place index (<see cref="Portion.Onto"/>) in a slotted container.</summary>
    public int? Onto { get; init; }

    /// <summary>Optional target equipment slot (<see cref="Portion.Worn"/>) for worn gear.</summary>
    public EquipmentSlotId? Worn { get; init; }

    /// <summary>Builds a reference for a live <see cref="Usable"/> and an optional <see cref="Handling.Lot"/>.</summary>
    public static LotRef Of(in Usable usable, Lot? lot = null) => new(usable.Id, usable.Actor.Entity, lot);
}

/// <summary>Lifecycle state of a live world use submitted through <see cref="UseBridge"/>.</summary>
public enum UseStatus
{
    /// <summary>The request was refused upfront, prevented by a witness, broken off, or waited on something first, and nothing changed.</summary>
    Refused,

    /// <summary>The use completed (<see cref="UsedHow.Done"/>) and any transferred items are recorded in <see cref="UseOutcome.Hands"/>.</summary>
    Finished,

    /// <summary>The use takes time (<see cref="UsedHow.Began"/>) and is currently running under live <see cref="Uses"/> and the game's normal <see cref="Time.PlayTime"/> policy.</summary>
    Pending,
}

/// <summary>
/// Current or final result of an action submitted through <see cref="UseBridge"/>, reusing <see cref="Handling.Used"/>
/// and <see cref="Handover"/> directly.
/// </summary>
/// <param name="Id">Monotonic request identifier within the bridge, or 0 for an upfront refusal before dispatch.</param>
/// <param name="Status">Whether the request was refused, finished, or is still pending.</param>
/// <param name="Refusal">Why the request was refused, prevented, or broken off; null while pending or when finished.</param>
/// <param name="Used">The latest <see cref="Handling.Used"/> account (<see cref="UsedHow.Began"/> while pending, or the single final account once done).</param>
public readonly record struct UseOutcome(long Id, UseStatus Status, Refusal? Refusal = null, Used? Used = null)
{
    /// <summary>What changed hands when the use completed, or null when nothing did.</summary>
    public Handover? Hands => Used?.Hands;

    /// <summary>True once the request has reached its single final outcome (<see cref="UseStatus.Finished"/> or <see cref="UseStatus.Refused"/>).</summary>
    public bool IsDone => Status != UseStatus.Pending;
}

/// <summary>Plain-value save state for one pending timed use tracked by <see cref="UseBridge"/>.</summary>
public sealed record PendingUseState(
    long Id,
    ActorId Who,
    string Thing,
    string Verb,
    string Words,
    bool Minded,
    float Into,
    float Takes,
    Vector3 Where,
    bool Everything = false,
    string? Item = null,
    ulong Many = 0,
    int? Onto = null,
    string? Worn = null,
    string? Stack = null,
    bool IsUnique = false,
    bool FromOwnPack = false,
    int LotIndex = -1,
    int SameKindCount = 0);

/// <summary>Plain-value save state for <see cref="UseBridge"/> so pending screen actions survive save and reload cleanly.</summary>
public sealed record UseBridgeState(long NextId, IReadOnlyList<PendingUseState> Pending);

/// <summary>
/// Bridges a projected screen (such as <see cref="Search"/> or a game-owned inventory screen) to live <see cref="Uses"/>:
/// submits an ordinary action against a stable <see cref="LotRef"/>, caps portion requests to the stock actually available,
/// returns <see cref="UseStatus.Refused"/>, <see cref="UseStatus.Finished"/>, or <see cref="UseStatus.Pending"/>, follows
/// pending uses under the game's normal <see cref="Time.PlayTime"/> policy to a single final <see cref="Used"/> +
/// <see cref="Handover"/> account, and supports save/reload mid-action.
/// </summary>
public sealed class UseBridge
{
    private const int MaxResolvedHistory = 128;

    private readonly Uses uses;
    private readonly List<PendingEntry> pending = [];
    private readonly List<UseOutcome> resolved = [];
    private long nextId;

    // Zero-allocation synchronous capture scope during Submit.
    private bool capturing;
    private ActorId capturingWho;
    private bool hasCaptured;
    private Used captured;

    private struct PendingEntry
    {
        public long Id;
        public ActorId Who;
        public string Thing;
        public string Verb;
        public Used Began;
        public Action<UseOutcome>? OnComplete;
    }

    public UseBridge(Uses uses)
    {
        this.uses = uses ?? throw new ArgumentNullException(nameof(uses));
        this.uses.Attach(this);
    }

    /// <summary>
    /// Optional extra hold check (such as a game-specific pause rule for screen actions), returning the reason why
    /// an action by <c>who</c> on <c>thing</c> is held or null when allowed. <see cref="Uses.Play"/> held-fast rules
    /// are already enforced automatically by <see cref="Uses"/>.
    /// </summary>
    public Func<ActorId, string, string?>? Held { get; init; }

    /// <summary>Number of uses currently pending completion.</summary>
    public int PendingCount => pending.Count;

    /// <summary>Whether <paramref name="who"/> currently has a pending use tracked by this bridge.</summary>
    public bool HasPending(ActorId who)
    {
        for (int i = 0; i < pending.Count; i++)
            if (pending[i].Who == who) return true;
        return false;
    }

    /// <summary>
    /// Resolves a projected <see cref="LotRef"/> against live <see cref="Uses"/> and its live container, verifying the
    /// thing's entity identity (<see cref="LotRef.Made"/>) and refreshing the live <see cref="Lot"/> when present.
    /// </summary>
    public bool TryResolve(ActorId who, in LotRef reference, out Usable usable, out Lot? liveLot)
    {
        usable = default;
        liveLot = null;
        if (string.IsNullOrEmpty(reference.Thing) || !uses.TryGet(reference.Thing, out usable) || usable.Actor.Entity != reference.Made)
            return false;
        if (reference.Lot is not Lot projected) return true;
        if (!TryFindLiveLot(who, usable, projected, out Lot current)) return false;
        liveLot = current;
        return true;
    }

    /// <summary>
    /// Submits an ordinary world action against a projected <see cref="LotRef"/> into live <see cref="Uses"/> without
    /// stepping <see cref="Uses"/> synchronously.
    /// <para>When <paramref name="reference"/> targets a specific lot and <paramref name="capToAvailable"/> is true (default),
    /// <paramref name="many"/> is capped to the lot's current live count so one request moves at most what exists and
    /// produces a single final <see cref="Used"/> + <see cref="Handover"/> account.</para>
    /// </summary>
    /// <param name="who">Who performs the action.</param>
    /// <param name="reference">Stable reference back to the real world thing and lot.</param>
    /// <param name="verb">Verb name (e.g. <c>"take"</c>, <c>"put"</c>, <c>"drop"</c>), or null for the thing's first use.</param>
    /// <param name="many">How many to act on when targeting a lot. Null uses the lot's projected count (capped to live count when <paramref name="capToAvailable"/> is true).</param>
    /// <param name="capToAvailable">When true, caps <paramref name="many"/> to the lot's currently available live count instead of refusing for excess.</param>
    /// <param name="everything">When true (and <see cref="LotRef.Lot"/> is null), submits <see cref="Portion.Everything"/>.</param>
    /// <param name="onComplete">Optional callback invoked once when a pending use reaches its final outcome (not called for synchronous outcomes).</param>
    public UseOutcome Submit(
        ActorId who,
        in LotRef reference,
        string? verb = null,
        ulong? many = null,
        bool capToAvailable = true,
        bool everything = false,
        Action<UseOutcome>? onComplete = null)
    {
        if (string.IsNullOrEmpty(reference.Thing))
            return new(0, UseStatus.Refused, new(RefusalKind.Changed, "It isn't there any more."));
        if (Held?.Invoke(who, reference.Thing) is string held)
            return new(0, UseStatus.Refused, new(RefusalKind.QuestionWaiting, held));
        if (!uses.TryGet(reference.Thing, out Usable usable) || usable.Actor.Entity != reference.Made)
            return new(0, UseStatus.Refused, new(RefusalKind.Changed, "It isn't there any more."));

        Portion? what;
        if (everything)
        {
            if (reference.Lot is not null)
                throw new ArgumentException("Pass a whole-container LotRef (Lot == null) when everything is true.", nameof(reference));
            what = Portion.Everything;
        }
        else if (reference.Lot is Lot projected)
        {
            if (!TryFindLiveLot(who, usable, projected, out Lot liveLot))
                return new(0, UseStatus.Refused, new(RefusalKind.Changed, "It isn't there any more."));
            ulong wanted = many ?? projected.Count;
            if (wanted == 0)
                return new(0, UseStatus.Refused, new(RefusalKind.AgainstTheRules, "Say how many."));
            if (capToAvailable) wanted = Math.Min(wanted, liveLot.Count);
            what = new Portion(liveLot, wanted) { Onto = reference.Onto, Worn = reference.Worn };
        }
        else
        {
            what = null;
        }

        BeginCapture(who);
        Refusal? refusal;
        try
        {
            refusal = uses.Begin(who, reference.Thing, verb, what);
        }
        finally
        {
            EndCapture(out bool got, out Used used);
            hasCaptured = got;
            captured = used;
        }

        return FinalizeSubmission(who, refusal, hasCaptured, captured, onComplete);
    }

    /// <summary>
    /// Submits the currently chosen (or specified) offer from <paramref name="search"/> through its normal action path
    /// (<see cref="Search.Do(int?)"/>) and tracks the resulting live <see cref="Uses"/> outcome (<see cref="UseStatus.Refused"/>,
    /// <see cref="UseStatus.Finished"/>, or <see cref="UseStatus.Pending"/>).
    /// </summary>
    public UseOutcome Submit(Search search, int? use = null, Action<UseOutcome>? onComplete = null)
    {
        ArgumentNullException.ThrowIfNull(search);
        ActorId who = search.Who;
        BeginCapture(who);
        Refusal? refusal;
        try
        {
            refusal = search.Do(use);
        }
        finally
        {
            EndCapture(out bool got, out Used used);
            hasCaptured = got;
            captured = used;
        }

        return FinalizeSubmission(who, refusal, hasCaptured, captured, onComplete);
    }

    /// <summary>Gets the current or final <see cref="UseOutcome"/> for <paramref name="id"/> without allocating.</summary>
    public bool TryGet(long id, out UseOutcome outcome)
    {
        if (id > 0)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].Id == id)
                {
                    outcome = new(id, UseStatus.Pending, null, pending[i].Began);
                    return true;
                }
            }
            for (int i = resolved.Count - 1; i >= 0; i--)
            {
                if (resolved[i].Id == id)
                {
                    outcome = resolved[i];
                    return true;
                }
            }
        }
        outcome = default;
        return false;
    }

    /// <summary>
    /// Removes and returns a completed (<see cref="UseStatus.Finished"/> or <see cref="UseStatus.Refused"/>) outcome
    /// for <paramref name="id"/>. Returns false if the request is still pending or unknown.
    /// </summary>
    public bool Consume(long id, out UseOutcome outcome)
    {
        if (id > 0)
        {
            for (int i = resolved.Count - 1; i >= 0; i--)
            {
                if (resolved[i].Id == id)
                {
                    outcome = resolved[i];
                    resolved.RemoveAt(i);
                    return true;
                }
            }
        }
        outcome = default;
        return false;
    }

    /// <summary>Reads live elapsed progress (<paramref name="into"/> / <paramref name="takes"/>) for a pending request without allocating.</summary>
    public bool TryGetProgress(long id, out float into, out float takes)
    {
        for (int i = 0; i < pending.Count; i++)
        {
            if (pending[i].Id == id && uses.TryGetUnderway(pending[i].Who, out Underway at))
            {
                into = at.Into;
                takes = at.Takes;
                return true;
            }
        }
        (into, takes) = (0, 0);
        return false;
    }

    /// <summary>
    /// Cancels a pending use by calling <see cref="Uses.Stop(ActorId)"/>, transitioning it cleanly to a single
    /// <see cref="UsedHow.BrokeOff"/> outcome with nothing moved. Safe no-op (returns false) if already finished or unknown.
    /// </summary>
    public bool Cancel(long id)
    {
        for (int i = 0; i < pending.Count; i++)
        {
            if (pending[i].Id != id) continue;
            ActorId who = pending[i].Who;
            uses.Stop(who);
            // If Uses did not still have it underway, settle it cleanly as broken off.
            for (int j = 0; j < pending.Count; j++)
            {
                if (pending[j].Id == id)
                {
                    PendingEntry entry = pending[j];
                    pending.RemoveAt(j);
                    Used broke = entry.Began with { How = UsedHow.BrokeOff, Why = "It was let go.", Begun = true };
                    UseOutcome outcome = new(entry.Id, UseStatus.Refused, new(RefusalKind.Changed, broke.Why!), broke);
                    RecordResolved(outcome);
                    entry.OnComplete?.Invoke(outcome);
                    break;
                }
            }
            return true;
        }
        return false;
    }

    /// <summary>Cancels any pending use currently running for <paramref name="who"/> (for screens that opt to abort on close).</summary>
    public bool CancelFor(ActorId who)
    {
        for (int i = 0; i < pending.Count; i++)
            if (pending[i].Who == who) return Cancel(pending[i].Id);
        return false;
    }

    /// <summary>Plain-value snapshot of active pending uses for save/reload mid-action.</summary>
    public UseBridgeState Read()
    {
        if (pending.Count == 0) return new(nextId, []);
        List<PendingUseState> saved = new(pending.Count);
        for (int i = 0; i < pending.Count; i++)
        {
            PendingEntry entry = pending[i];
            if (!uses.TryGetUnderway(entry.Who, out Underway at)) continue;
            if (!string.Equals(at.Named.Thing, entry.Thing, StringComparison.Ordinal)
                || !string.Equals(at.Named.Verb.Name, entry.Verb, StringComparison.Ordinal))
                continue;

            bool everything = false;
            string? item = null;
            ulong many = 0;
            int? onto = null;
            string? worn = null;
            string? stack = null;
            bool isUnique = false;
            bool fromOwnPack = false;
            int lotIndex = -1;
            int sameKindCount = 0;

            if (at.Named.What is Portion what)
            {
                onto = what.Onto;
                worn = what.Worn?.Value;
                if (what.Of is null)
                {
                    everything = true;
                }
                else
                {
                    Lot lot = what.Of.Value;
                    item = lot.Item.Value;
                    many = what.Many;
                    stack = lot.Stack?.Value;
                    isUnique = lot.Unique is not null;
                    fromOwnPack = lot.Its?.Person == entry.Who;
                    if (uses.TryGet(at.Named.Thing, out Usable liveUsable)
                        && liveUsable.Actor.Entity == at.Named.Made
                        && TryFindLiveLot(entry.Who, liveUsable, lot, out Lot liveLot))
                    {
                        LocateLot(liveLot, out lotIndex, out sameKindCount);
                    }
                }
            }

            saved.Add(new PendingUseState(
                entry.Id,
                entry.Who,
                at.Named.Thing,
                at.Named.Verb.Name,
                at.Named.Words,
                at.Named.Minded,
                at.Into,
                at.Takes,
                at.Where,
                everything,
                item,
                many,
                onto,
                worn,
                stack,
                isUnique,
                fromOwnPack,
                lotIndex,
                sameKindCount));
        }
        return new(nextId, saved);
    }

    /// <summary>
    /// Restores pending uses from a save and resumes each still-valid use in live <see cref="Uses"/> at its saved
    /// progress without firing a duplicate <see cref="UsedHow.Began"/>. Any saved use whose target is gone or changed
    /// settles cleanly to <see cref="UseStatus.Refused"/> (<see cref="UsedHow.BrokeOff"/>) with nothing moved.
    /// </summary>
    public void Restore(UseBridgeState? saved)
    {
        pending.Clear();
        resolved.Clear();
        nextId = saved is null ? 0 : Math.Max(0, saved.NextId);
        if (saved is null || saved.Pending.Count == 0) return;

        for (int i = 0; i < saved.Pending.Count; i++)
        {
            PendingUseState one = saved.Pending[i];
            if (one.Id > nextId) nextId = one.Id;

            if (!uses.TryGet(one.Thing, out Usable usable))
            {
                RecordBrokenOnRestore(one, new(RefusalKind.Changed, "It isn't there any more."));
                continue;
            }

            Portion? portion = null;
            if (one.Everything)
            {
                portion = Portion.Everything;
            }
            else if (!string.IsNullOrEmpty(one.Item))
            {
                if (!TryFindRestoredLot(one, usable, out Lot liveLot))
                {
                    RecordBrokenOnRestore(one, new(RefusalKind.Changed, "It isn't there any more."));
                    continue;
                }
                portion = new Portion(liveLot, one.Many)
                {
                    Onto = one.Onto,
                    Worn = string.IsNullOrEmpty(one.Worn) ? null : EquipmentSlotId.Parse(one.Worn),
                };
            }

            if (uses.TryResume(one.Who, usable, one.Verb, one.Words, one.Minded, portion, one.Into, one.Takes, one.Where, out Refusal? failed, out Use resumed))
            {
                Used began = new(one.Who, one.Thing, resumed.Verb, UsedHow.Began)
                {
                    Where = one.Where,
                    Carries = resumed.Carries,
                    Minded = resumed.Minded,
                    Whose = resumed.Whose,
                    What = portion,
                    Begun = true,
                };
                pending.Add(new PendingEntry
                {
                    Id = one.Id,
                    Who = one.Who,
                    Thing = one.Thing,
                    Verb = resumed.Verb.Name,
                    Began = began,
                });
                NotifyTime(resumed.Verb);
            }
            else
            {
                RecordBrokenOnRestore(one, failed ?? new(RefusalKind.Changed, "It isn't as it was any more."));
            }
        }
    }

    internal void OnTold(in Used used)
    {
        if (capturing && used.Who == capturingWho)
        {
            // Never let an outer Began overwrite a terminal outcome emitted synchronously during IUseRules.Told (e.g. Uses.Stop -> BrokeOff).
            if (!hasCaptured || captured.How == UsedHow.Began || used.How != UsedHow.Began)
            {
                hasCaptured = true;
                captured = used;
            }
            return;
        }
        if (used.How == UsedHow.Began || pending.Count == 0) return;

        for (int i = 0; i < pending.Count; i++)
        {
            PendingEntry entry = pending[i];
            if (entry.Who != used.Who
                || !string.Equals(entry.Thing, used.Thing, StringComparison.Ordinal)
                || !string.Equals(entry.Verb, used.Verb.Name, StringComparison.Ordinal))
                continue;

            pending.RemoveAt(i);
            UseOutcome outcome = used.How == UsedHow.Done
                ? new(entry.Id, UseStatus.Finished, null, used)
                : new(entry.Id, UseStatus.Refused, new(used.How == UsedHow.BrokeOff ? RefusalKind.Changed : RefusalKind.AgainstTheRules, used.Why ?? "It came to nothing."), used);
            RecordResolved(outcome);
            entry.OnComplete?.Invoke(outcome);
            return;
        }
    }

    private void BeginCapture(ActorId who)
    {
        capturing = true;
        capturingWho = who;
        hasCaptured = false;
        captured = default;
    }

    private void EndCapture(out bool got, out Used used)
    {
        got = hasCaptured;
        used = captured;
        capturing = false;
        hasCaptured = false;
        captured = default;
    }

    private UseOutcome FinalizeSubmission(ActorId who, Refusal? refusal, bool gotUsed, in Used used, Action<UseOutcome>? onComplete)
    {
        if (refusal is not null)
            return new(0, UseStatus.Refused, refusal, gotUsed ? used : null);

        if (!gotUsed)
        {
            long id = ++nextId;
            UseOutcome outcome = new(id, UseStatus.Finished);
            RecordResolved(outcome);
            return outcome;
        }

        if (used.How == UsedHow.Began)
        {
            if (!uses.TryGetUnderway(who, out _))
            {
                Used broke = used with { How = UsedHow.BrokeOff, Why = used.Why ?? "It was let go.", Begun = true };
                return new(0, UseStatus.Refused, new(RefusalKind.Changed, broke.Why!), broke);
            }
            long id = ++nextId;
            pending.Add(new PendingEntry
            {
                Id = id,
                Who = who,
                Thing = used.Thing,
                Verb = used.Verb.Name,
                Began = used,
                OnComplete = onComplete,
            });
            NotifyTime(used.Verb);
            return new(id, UseStatus.Pending, null, used);
        }

        if (used.How == UsedHow.Done)
        {
            NotifyTime(used.Verb);
            long id = ++nextId;
            UseOutcome outcome = new(id, UseStatus.Finished, null, used);
            RecordResolved(outcome);
            return outcome;
        }

        return new(0, UseStatus.Refused, new(used.How == UsedHow.BrokeOff ? RefusalKind.Changed : RefusalKind.AgainstTheRules, used.Why ?? "It came to nothing."), used);
    }

    private void NotifyTime(Verb verb)
    {
        if (verb.Takes is string takes) uses.Play?.Begins(takes);
    }

    private void RecordBrokenOnRestore(PendingUseState one, Refusal refusal)
    {
        Used broke = new(one.Who, one.Thing, new Verb(one.Verb, ""), UsedHow.BrokeOff)
        {
            Why = refusal.Why,
            Where = one.Where,
            Minded = one.Minded,
            Begun = true,
        };
        RecordResolved(new(one.Id, UseStatus.Refused, refusal, broke));
    }

    private void RecordResolved(in UseOutcome outcome)
    {
        if (resolved.Count >= MaxResolvedHistory) resolved.RemoveAt(0);
        resolved.Add(outcome);
    }

    private bool TryFindLiveLot(ActorId who, in Usable usable, in Lot projected, out Lot liveLot)
    {
        if (usable.Actor.TryGet(out HoldsThings? thingHolds) && thingHolds.Container.Owner == projected.In && thingHolds.TryFind(projected, out liveLot))
            return true;
        if (uses.Asks(who) is Actor self && Contents.PackOf(self) is HoldsThings ownPack && ownPack.Container.Owner == projected.In && ownPack.TryFind(projected, out liveLot))
            return true;
        if (projected.Its is HoldsThings its && its.Container.Owner == projected.In && its.TryFind(projected, out liveLot))
            return true;
        liveLot = default;
        return false;
    }

    private static void LocateLot(in Lot lot, out int lotIndex, out int sameKindCount)
    {
        lotIndex = -1;
        sameKindCount = 0;
        if (lot.Its is not HoldsThings its) return;
        IReadOnlyList<Lot> all = lot.Together is not null ? its.Lines : its.Lots;
        bool isUnique = lot.Unique is not null;
        for (int i = 0; i < all.Count; i++)
        {
            Lot current = all[i];
            if (current.Item != lot.Item || (current.Unique is not null) != isUnique) continue;
            if (lotIndex < 0 && current.Is(lot)) lotIndex = sameKindCount;
            sameKindCount++;
        }
    }

    private bool TryFindRestoredLot(PendingUseState one, in Usable usable, out Lot liveLot)
    {
        liveLot = default;
        // Never substitute another lot when the selected lot was already absent at save time.
        if (one.LotIndex < 0) return false;

        HoldsThings? holder = one.FromOwnPack
            ? (uses.Asks(one.Who) is Actor self ? Contents.PackOf(self) : null)
            : (usable.Actor.TryGet(out HoldsThings? its) ? its : null);
        if (holder is null) return false;

        IReadOnlyList<Lot> all = one.FromOwnPack ? holder.Lines : holder.Lots;
        if (!one.IsUnique)
        {
            if (!string.IsNullOrEmpty(one.Stack))
            {
                for (int i = 0; i < all.Count; i++)
                {
                    Lot current = all[i];
                    if (current.Item.Value != one.Item || current.Unique is not null) continue;
                    for (int s = 0; s < current.Stacks; s++)
                    {
                        if (current.At(s).Stack?.Value == one.Stack)
                        {
                            liveLot = current;
                            return true;
                        }
                    }
                }
                // Exact stack id was recorded and is no longer present: never substitute another stack.
                return false;
            }

            int stackSeen = 0;
            for (int i = 0; i < all.Count; i++)
            {
                Lot current = all[i];
                if (current.Item.Value != one.Item || current.Unique is not null) continue;
                if (stackSeen == one.LotIndex)
                {
                    liveLot = current;
                    return true;
                }
                stackSeen++;
            }
            return false;
        }

        int uniqueSeen = 0;
        bool matched = false;
        Lot candidate = default;
        for (int i = 0; i < all.Count; i++)
        {
            Lot current = all[i];
            if (current.Item.Value != one.Item || current.Unique is null) continue;
            if (uniqueSeen == one.LotIndex)
            {
                candidate = current;
                matched = true;
            }
            uniqueSeen++;
        }

        if (!matched) return false;
        if (one.SameKindCount > 0 && uniqueSeen != one.SameKindCount) return false;
        liveLot = candidate;
        return true;
    }
}
