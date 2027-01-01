using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Noticing;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>What happens when somebody is spotted attempting a minded taking.</summary>
public enum DiscoveryPolicy
{
    /// <summary>The transfer still happens as witnessed (goods arrive marked and witnesses record the deed).</summary>
    Witnessed,

    /// <summary>The detected attempt is prevented before anything changes hands (witnesses record the failed attempt).</summary>
    Prevented,
}

/// <summary>Sight, hearing and deed-verb defaults for <see cref="TakingWitnesses"/>.</summary>
public sealed record TakingTuning
{
    /// <summary>Maximum distance in metres at which a watcher can witness a taking by sight.</summary>
    public float SightRange { get; init; } = 14f;

    /// <summary>
    /// Minimum cosine of the angle between a watcher's facing and the taker (default 0.25 ≈ 75° half-angle).
    /// Watchers facing away do not witness by sight.
    /// </summary>
    public float FieldOfViewCos { get; init; } = 0.25f;

    /// <summary>Multiplier on <see cref="Use.Carries"/> for audible witness range through <see cref="Barriers.Heard"/>.</summary>
    public float HearMultiplier { get; init; } = 1f;

    /// <summary>Verb name treated as taking (default <c>"take"</c>). Other minded verbs such as opening or looking inside are not recorded as theft.</summary>
    public string TakeVerb { get; init; } = "take";

    /// <summary>Deed verb recorded in <see cref="Uniforms.WitnessedDeed"/> when a watcher sees a minded use begin.</summary>
    public string BeganVerb { get; init; } = "reached for";

    /// <summary>Deed verb recorded when a minded use breaks off before finishing.</summary>
    public string InterruptedVerb { get; init; } = "fumbled at";

    /// <summary>Deed verb recorded when a detected minded use is prevented or fails before transfer.</summary>
    public string PreventedVerb { get; init; } = "tried to steal";

    /// <summary>Deed verb recorded when a minded taking completes and goods change hands.</summary>
    public string StoleVerb { get; init; } = "stole";

    /// <summary>Deed verb recorded when a carried object is taken out of its owner's area.</summary>
    public string CarriedOffVerb { get; init; } = "carried off";

    /// <summary>Deed verb recorded when taken goods are put back or handed back to their owner.</summary>
    public string ReturnedVerb { get; init; } = "returned";
}

/// <summary>Plain-value save state for active carry-off deduplication keys in <see cref="TakingWitnesses"/>.</summary>
/// <param name="Keys">Sorted deduplication keys for objects currently carried past their owner's boundary.</param>
public sealed record CarriedOffState(IReadOnlyList<string> Keys);

/// <summary>
/// Shared witness handling for taking somebody else's goods, carrying owned objects off, and giving taken goods back.
/// <para>Adds no second witness store: every witness observation is written directly to <see cref="Knowledge"/> through
/// <see cref="Uniforms.WitnessedDeed"/> so beliefs fade, survive saves, and can be told on to an absent owner later.
/// Observers of a beginning (<see cref="UsedHow.Began"/>), an interrupted attempt (<see cref="UsedHow.BrokeOff"/>),
/// a prevented attempt (<see cref="UsedHow.Failed"/>), and a completed taking (<see cref="UsedHow.Done"/>) stay distinct.
/// A missing item alone never records a thief.</para>
/// </summary>
public sealed class TakingWitnesses
{
    private readonly Roster roster;
    private readonly Barriers barriers;
    private readonly Uniforms uniforms;
    private readonly Func<ActorId, string?> idOf;
    private readonly Func<Owner, string?> sideOf;
    private readonly Func<double> now;
    private readonly Ownership? ownership;
    private readonly Func<string, ActorId?>? personOf;
    private readonly Func<ActorId, ActorId, bool>? canWitness;
    private readonly Action<ActorId, Used, Learned?>? onWitnessed;
    private readonly Func<ActorId, EndpointCollider>? colliderOf;
    private readonly Func<string, EndpointCollider>? thingColliderOf;
    private readonly TakingTuning tuning;
    private readonly Nearby nearby = new();
    private readonly List<ActorId> scratch = [];
    private readonly List<Learned> toldScratch = [];
    private readonly List<string> victimSidesScratch = [];
    private readonly HashSet<string> carriedOff = new(StringComparer.Ordinal);

    /// <param name="roster">Where living actors stand and which way they face.</param>
    /// <param name="barriers">Walls and shut doors that block sight and deaden sound.</param>
    /// <param name="uniforms">Shared deed/knowledge writer (<see cref="Uniforms.WitnessedDeed"/>).</param>
    /// <param name="idOf">Maps an <see cref="ActorId"/> to its string identity in <see cref="Knowledge"/>.</param>
    /// <param name="sideOf">Maps an <see cref="Owner"/> to the victim side name passed to <see cref="Uniforms.WitnessedDeed"/>.</param>
    /// <param name="now">Current world clock time in seconds.</param>
    /// <param name="ownership">Optional ownership service used to recognize returns of another owner's goods.</param>
    /// <param name="personOf">Optional lookup from <see cref="Used.Thing"/> to <see cref="ActorId"/> when goods are given back to a person.</param>
    /// <param name="canWitness">Optional filter deciding whether a candidate watcher can witness the actor (e.g. excluding animals).</param>
    /// <param name="onWitnessed">
    /// Optional callback invoked immediately when a watcher witnesses a minded use (including <see cref="UsedHow.Began"/>
    /// before completion, so an owner or guard can speak up while the player still has time to let go).
    /// </param>
    /// <param name="tuning">Sight, hearing and deed-verb defaults.</param>
    /// <param name="colliderOf">
    /// Optional lookup returning an actor's own solid collider so <see cref="FindWitnesses"/> excludes only the
    /// watcher's and target actor's own endpoint colliders during <see cref="Reaching.Look"/> (preventing a
    /// shopkeeper's walking box from blinding their own sight ray) while still respecting real walls behind them.
    /// </param>
    /// <param name="thingColliderOf">
    /// Optional lookup returning a target thing's own solid collider so the target thing does not occlude itself
    /// during <see cref="Reaching.Look"/> while real walls and shut doors still block sight.
    /// </param>
    public TakingWitnesses(
        Roster roster,
        Barriers barriers,
        Uniforms uniforms,
        Func<ActorId, string?> idOf,
        Func<Owner, string?> sideOf,
        Func<double> now,
        Ownership? ownership = null,
        Func<string, ActorId?>? personOf = null,
        Func<ActorId, ActorId, bool>? canWitness = null,
        Action<ActorId, Used, Learned?>? onWitnessed = null,
        TakingTuning? tuning = null,
        Func<ActorId, EndpointCollider>? colliderOf = null,
        Func<string, EndpointCollider>? thingColliderOf = null)
    {
        this.roster = roster ?? throw new ArgumentNullException(nameof(roster));
        this.barriers = barriers ?? throw new ArgumentNullException(nameof(barriers));
        this.uniforms = uniforms ?? throw new ArgumentNullException(nameof(uniforms));
        this.idOf = idOf ?? throw new ArgumentNullException(nameof(idOf));
        this.sideOf = sideOf ?? throw new ArgumentNullException(nameof(sideOf));
        this.now = now ?? throw new ArgumentNullException(nameof(now));
        this.ownership = ownership;
        this.personOf = personOf;
        this.canWitness = canWitness;
        this.onWitnessed = onWitnessed;
        this.tuning = tuning ?? new TakingTuning();
        this.colliderOf = colliderOf;
        this.thingColliderOf = thingColliderOf;
    }

    /// <summary>
    /// Fills <paramref name="into"/> with every living actor who can currently see (within range, forward facing cone,
    /// unobstructed by walls or shut doors) or hear (<see cref="Use.Carries"/>) <paramref name="asking"/> performing
    /// <paramref name="use"/>. Suitable directly for <see cref="IUseRules.Notice"/>.
    /// </summary>
    public void FindWitnesses(in Asking asking, in Use use, List<ActorId> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (!roster.TryGet(asking.Who, out _)) return;
        Standing taker = roster.StandingOf(asking.Who);
        Vector3 takerEyes = Uses.Eyes(taker);
        Vector3 point = asking.Of.Placed.Nearest(takerEyes);
        EndpointCollider secondaryCollider = asking.Of.Person is ActorId targetPerson
            ? (colliderOf?.Invoke(targetPerson) ?? default)
            : (thingColliderOf?.Invoke(asking.Of.Id) ?? default);
        FindWitnessesCore(asking.Who, taker.Place, takerEyes, point, taker.Middle, use.Carries, secondaryCollider, into);
    }

    /// <summary>
    /// Fills <paramref name="into"/> with every living actor who can currently see or hear <paramref name="actor"/>
    /// at <paramref name="where"/>.
    /// </summary>
    public void FindWitnessesAt(ActorId actor, in Spot where, float carries, List<ActorId> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        Vector3 scenePoint = roster.InScene(where.Place, where.Feet) + Vector3.UnitY * 0.9f;
        FindWitnessesCore(actor, where.Place, scenePoint, scenePoint, scenePoint, carries, default, into);
    }

    /// <summary>
    /// Applies <paramref name="policy"/> to <paramref name="noticed"/> for <see cref="IUseRules.StopMinded"/>:
    /// returns <paramref name="refusal"/> when <see cref="DiscoveryPolicy.Prevented"/>, <paramref name="use"/> is a
    /// taking verb, and at least one witness saw it, or null when allowed to proceed.
    /// </summary>
    public static string? StopIfNoticed(DiscoveryPolicy policy, in Use use, ReadOnlySpan<ActorId> noticed, string refusal = "Someone is watching you.", string takeVerb = "take") =>
        policy == DiscoveryPolicy.Prevented && string.Equals(use.Verb.Name, takeVerb, StringComparison.Ordinal) && noticed.Length > 0 ? refusal : null;

    /// <summary>
    /// Writes witness observations from a <see cref="Used"/> outcome into <see cref="Knowledge"/> via
    /// <see cref="Uniforms.WitnessedDeed"/>, keeping <see cref="UsedHow.Began"/>, <see cref="UsedHow.BrokeOff"/>,
    /// <see cref="UsedHow.Failed"/> and <see cref="UsedHow.Done"/> distinct and handling returns of taken goods.
    /// </summary>
    public void Record(in Used used, in Spot where, long? happening = null)
    {
        if (used.Minded)
        {
            RecordMinded(used, where, happening);
            return;
        }
        if (used.How == UsedHow.Done && used.Hands is { Any: true })
            RecordReturn(used, where, happening);
    }

    /// <summary>
    /// Checks whether carrying <paramref name="id"/> from <paramref name="liftedFrom"/> to <paramref name="nowSpot"/>
    /// crossed the game's boundary (<paramref name="isAway"/>). When it first does, establishes who saw it and records
    /// <see cref="TakingTuning.CarriedOffVerb"/> via <see cref="Uniforms.WitnessedDeed"/> once per carry-off.
    /// </summary>
    public int CheckCarriedOff(
        ActorId carrier,
        string id,
        in Spot liftedFrom,
        in Spot nowSpot,
        in Owner owner,
        Func<Spot, Spot, bool> isAway,
        List<ActorId>? witnessedBy = null,
        long? happening = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(isAway);
        witnessedBy?.Clear();
        if (owner.IsNobody || ownership?.IsTheirs(carrier, owner) == true) return 0;
        if (!isAway(liftedFrom, nowSpot)) return 0;
        string key = CarryOffKey(carrier, id);
        if (carriedOff.Contains(key)) return 0;

        scratch.Clear();
        FindWitnessesAt(carrier, nowSpot, carries: 0f, scratch);
        if (scratch.Count == 0) return 0;

        string? doer = idOf(carrier);
        string? victimSide = sideOf(owner);
        if (string.IsNullOrEmpty(doer) || string.IsNullOrEmpty(victimSide)) return 0;

        double at = now();
        int recorded = 0;
        for (int i = 0; i < scratch.Count; i++)
        {
            ActorId witness = scratch[i];
            if (idOf(witness) is not string watcherId) continue;
            Learned? learned = uniforms.WitnessedDeed(watcherId, doer, victimSide, at, intended: true, deed: tuning.CarriedOffVerb, where: nowSpot, happening: happening);
            if (learned is not null)
            {
                recorded++;
                witnessedBy?.Add(witness);
            }
        }
        if (recorded > 0) carriedOff.Add(key);
        return recorded;
    }

    /// <summary>Clears the per-carry-off deduplication marker when <paramref name="id"/> is put down or released.</summary>
    public void ResetCarriedOff(ActorId carrier, string id) => carriedOff.Remove(CarryOffKey(carrier, id));

    /// <summary>Clears all carry-off deduplication markers for <paramref name="id"/>.</summary>
    public void ResetCarriedOff(string id)
    {
        string suffix = $":{id}";
        carriedOff.RemoveWhere(key => key.EndsWith(suffix, StringComparison.Ordinal));
    }

    /// <summary>Plain-value snapshot of active carry-off deduplication keys so reload never fires a duplicate carry-off witness.</summary>
    public IReadOnlyList<string> ReadCarriedOff() => carriedOff.Count == 0 ? [] : [.. carriedOff.Order(StringComparer.Ordinal)];

    /// <summary>Restores carry-off deduplication keys from a save.</summary>
    public void RestoreCarriedOff(IReadOnlyList<string>? saved)
    {
        carriedOff.Clear();
        if (saved is null) return;
        for (int i = 0; i < saved.Count; i++)
            if (!string.IsNullOrEmpty(saved[i])) carriedOff.Add(saved[i]);
    }

    /// <summary>Plain-value save state record for active carry-off deduplication keys.</summary>
    public CarriedOffState Read() => new(ReadCarriedOff());

    /// <summary>Restores active carry-off deduplication keys from a <see cref="CarriedOffState"/> save record.</summary>
    public void Restore(CarriedOffState? saved) => RestoreCarriedOff(saved?.Keys);

    private static string CarryOffKey(ActorId carrier, string id) => $"{carrier.Value}:{id}";

    /// <summary>
    /// Has <paramref name="witness"/> tell <paramref name="listener"/> what deeds they know about <paramref name="thief"/>
    /// through <see cref="Knowledge.Hears"/>, so an absent owner can learn from a witness later.
    /// </summary>
    public bool TellOn(ActorId witness, ActorId listener, ActorId thief)
    {
        if (idOf(witness) is not string from || idOf(listener) is not string to || idOf(thief) is not string subject)
            return false;
        double at = now();
        string matter = uniforms.MatterOf(subject);
        toldScratch.Clear();
        uniforms.Knowledge.OfMatter(from, matter, at, toldScratch);
        bool any = false;
        for (int i = 0; i < toldScratch.Count; i++)
        {
            Account account = toldScratch[i].Account;
            if (!Uniforms.IsDeed(account)) continue;
            if (uniforms.Knowledge.Hears(to, from, account, How.Told, at) is not null)
                any = true;
        }
        return any;
    }

    private void RecordMinded(in Used used, in Spot where, long? happening)
    {
        if (used.Noticed.Count == 0) return;
        if (!string.Equals(used.Verb.Name, tuning.TakeVerb, StringComparison.Ordinal)) return;

        string? doer = idOf(used.Who);
        if (string.IsNullOrEmpty(doer)) return;

        if (used.How == UsedHow.Done)
        {
            if (used.Hands is not { Any: true } hands) return;
            victimSidesScratch.Clear();
            foreach (Handed one in hands.Went)
            {
                // Only forbidden transfers (Leave.No) that actually moved goods count as completed thefts.
                if (one.With != Leave.No) continue;
                Owner claim = one.Of.IsNobody ? used.Whose : one.Of;
                if (ownership is not null)
                {
                    claim = ownership.Now(claim);
                    if (ownership.IsTheirs(used.Who, claim)) continue;
                }
                if (claim.IsNobody) continue;
                if (sideOf(claim) is string side && side.Length > 0 && !victimSidesScratch.Contains(side))
                    victimSidesScratch.Add(side);
            }
            if (victimSidesScratch.Count == 0) return;

            double doneAt = now();
            for (int s = 0; s < victimSidesScratch.Count; s++)
            {
                string victimSide = victimSidesScratch[s];
                for (int i = 0; i < used.Noticed.Count; i++)
                {
                    ActorId witness = used.Noticed[i];
                    if (idOf(witness) is not string watcherId) continue;
                    Learned? learned = uniforms.WitnessedDeed(watcherId, doer, victimSide, doneAt, intended: true, deed: tuning.StoleVerb, where: where, happening: happening);
                    onWitnessed?.Invoke(witness, used, learned);
                }
            }
            return;
        }

        string? deed = used.How switch
        {
            UsedHow.Began => tuning.BeganVerb,
            UsedHow.BrokeOff => tuning.InterruptedVerb,
            UsedHow.Failed => tuning.PreventedVerb,
            _ => null,
        };
        if (deed is null) return;

        string? targetSide = sideOf(used.Whose);
        if (string.IsNullOrEmpty(targetSide)) return;

        double at = now();
        for (int i = 0; i < used.Noticed.Count; i++)
        {
            ActorId witness = used.Noticed[i];
            if (idOf(witness) is not string watcherId) continue;
            Learned? learned = uniforms.WitnessedDeed(watcherId, doer, targetSide, at, intended: true, deed: deed, where: where, happening: happening);
            onWitnessed?.Invoke(witness, used, learned);
        }
    }

    private void RecordReturn(in Used used, in Spot where, long? happening)
    {
        bool isPut = string.Equals(used.Verb.Name, "put", StringComparison.Ordinal);
        bool isGive = string.Equals(used.Verb.Name, "give", StringComparison.Ordinal);
        if (!isPut && !isGive) return;

        ActorId? recipient = isGive ? personOf?.Invoke(used.Thing) : null;
        if (isGive && recipient is null) return;
        Owner destOwner = isPut && ownership is not null ? ownership.Now(ownership.Of(used.Thing)) : Owner.Nobody;

        Owner returnedTo = default;
        foreach (Handed one in used.Hands!.Went)
        {
            if (one.Of.IsNobody) continue;
            if (ownership is not null && ownership.IsTheirs(used.Who, one.Of)) continue;
            Owner claim = ownership is not null ? ownership.Now(one.Of) : one.Of;
            if (isPut)
            {
                bool matchesDest = destOwner == claim
                    || (ownership is not null && destOwner.Person is ActorId destPerson && ownership.IsTheirs(destPerson, claim));
                if (!matchesDest) continue;
            }
            else
            {
                ActorId toPerson = recipient!.Value;
                bool matchesRecipient = claim.Person == toPerson || (ownership is not null && ownership.IsTheirs(toPerson, claim));
                if (!matchesRecipient) continue;
            }
            returnedTo = claim;
            break;
        }
        if (returnedTo.IsNobody) return;

        string? doer = idOf(used.Who);
        string? victimSide = sideOf(returnedTo);
        if (string.IsNullOrEmpty(doer) || string.IsNullOrEmpty(victimSide)) return;

        scratch.Clear();
        FindWitnessesAt(used.Who, where, used.Carries, scratch);
        if (recipient is ActorId givenTo && givenTo != used.Who && !scratch.Contains(givenTo))
            scratch.Add(givenTo);

        double at = now();
        for (int i = 0; i < scratch.Count; i++)
        {
            ActorId witness = scratch[i];
            if (idOf(witness) is not string watcherId) continue;
            uniforms.WitnessedDeed(watcherId, doer, victimSide, at, intended: true, deed: tuning.ReturnedVerb, where: where, happening: happening);
        }
    }

    private void FindWitnessesCore(ActorId actor, string place, Vector3 primaryLook, Vector3 secondaryLook, Vector3 soundPoint, float carries, in EndpointCollider secondaryCollider, List<ActorId> into)
    {
        float hearRange = carries > 0f ? carries * MathF.Max(0f, tuning.HearMultiplier) : 0f;
        float searchRadius = MathF.Max(tuning.SightRange, hearRange);
        if (searchRadius <= 0f) return;

        EndpointCollider targetActorCollider = colliderOf?.Invoke(actor) ?? default;
        roster.Near(place, primaryLook, searchRadius, nearby);
        ReadOnlySpan<Standing> all = nearby.All;
        for (int i = 0; i < all.Length; i++)
        {
            ref readonly Standing watcher = ref all[i];
            if (watcher.Who == actor || watcher.Fate != Fate.Alive) continue;
            if (canWitness is not null && !canWitness(watcher.Who, actor)) continue;

            Vector3 watcherEyes = Uses.Eyes(watcher);
            EndpointCollider watcherCollider = colliderOf?.Invoke(watcher.Who) ?? default;
            bool saw = CanSee(watcher, watcherEyes, primaryLook, watcherCollider, targetActorCollider)
                || (secondaryLook != primaryLook && CanSee(watcher, watcherEyes, secondaryLook, watcherCollider, secondaryCollider));

            bool heard = false;
            if (!saw && hearRange > 0f)
            {
                float hearDist = Vector3.Distance(watcherEyes, soundPoint);
                if (hearDist < hearRange)
                {
                    float left = barriers.Heard(soundPoint + Vector3.UnitY * 0.3f, watcherEyes);
                    if (left > 0f && hearDist / left < hearRange)
                        heard = true;
                }
            }

            if ((saw || heard) && !into.Contains(watcher.Who))
                into.Add(watcher.Who);
        }
    }

    private bool CanSee(in Standing watcher, Vector3 watcherEyes, Vector3 target, in EndpointCollider ignoreFrom, in EndpointCollider ignoreTo)
    {
        if (Vector3.Distance(watcherEyes, target) > tuning.SightRange) return false;
        Vector3 toTarget = target - watcherEyes;
        Vector3 flat = new(toTarget.X, 0f, toTarget.Z);
        float flatLenSq = flat.LengthSquared();
        if (flatLenSq >= 1e-4f && Vector3.Dot(Facing.Forward(watcher.Yaw), flat / MathF.Sqrt(flatLenSq)) < tuning.FieldOfViewCos)
            return false;
        return !barriers.Stops(Reaching.Look, watcherEyes, target, ignoreFrom, ignoreTo);
    }
}
