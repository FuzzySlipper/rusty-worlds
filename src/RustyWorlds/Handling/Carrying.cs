using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>
/// Shared physical carrying, placement and throwing for loose things (and future carryable subjects such as downed actors)
/// built directly on Engine Dynamics and Spatial sweeps.
/// <para>Every tracked subject has one stable <see cref="string"/> identity and is in exactly one <see cref="CarryPhase"/>
/// (<see cref="CarryPhase.Settled"/>, <see cref="CarryPhase.Held"/>, <see cref="CarryPhase.Airborne"/> or
/// <see cref="CarryPhase.Settling"/>). Unloaded ground freezes subjects where they are instead of dropping them into open air.
/// Impacts against actors flow through <see cref="Harm.Hurt(ActorId, in Blow)"/> via <see cref="ICarryRules.BlowOf"/> so protected actors remain protected.</para>
/// </summary>
public sealed class Carrying : IDisposable
{
    private static readonly Part timedAs = new("carrying");
    private static readonly AxisLocks UprightLocks = new(false, false, false, true, true, true);
    private const float MinHalfExtent = 0.03f;
    private const float SurfaceSkin = 0.01f;
    private const float SupportTolerance = 0.05f;
    private const float HorizontalTouchMargin = 0.03f;
    private const float MoveSyncEpsilon = 0.002f;
    private const float ThrowSelfGraceSeconds = 0.25f;
    private const string EnvTargetKey = "env";

    private sealed class Entry
    {
        internal required string Id;
        internal required string TargetKey;
        internal bool Removed;
        internal CarryPhase Phase;
        internal Spot Spot;
        internal Vector3 Centre;
        internal Quaternion Rotation = Quaternion.Identity;
        internal Vector3 LinearVelocity;
        internal Vector3 AngularVelocity;
        internal Spot LastSafeSpot;
        internal Spot? LiftedFrom;
        internal CarrySpec Spec;
        internal Vector3 Half;
        internal float Mass;
        internal DynamicsBody? Body;
        internal ActorId? Carrier;
        internal Hands OccupiedHands;
        internal ActorId? ThrownBy;
        internal float ThrowGrace;
        internal string? SupportId;
        internal bool ReachedHold;
        internal float LagSeconds;
        internal bool ThrowImpactReported;
        internal bool FallImpactReported;
        internal float ImpactCooldown;
        internal string? LastImpactTarget;
        internal Vector3 HoldTarget;
        internal Vector3 PrevCentre;
        internal Vector3 PrevVelocity;
        internal bool WakePending;
        internal bool ResetPending;
    }

    private readonly record struct PendingImpact(Entry Entry, CarryImpact Impact, bool Transitioned);

    private readonly IDynamicsService dynamics;
    private readonly Barriers barriers;
    private readonly IRosterRules places;
    private readonly ICarryRules rules;
    private readonly CarryTuning tuning;
    private readonly Things? things;
    private readonly Roster? roster;
    private readonly Harm? harm;

    private readonly List<Entry> entries = [];
    private readonly Dictionary<string, int> byId = new(StringComparer.Ordinal);
    private readonly Dictionary<ulong, int> byBodyHandle = [];

    // Reusable step buffers so steady-state updates allocate nothing per actor.
    private DynamicsAction[] actionBuffer = new DynamicsAction[16];
    private DynamicsBody[] bodyBuffer = new DynamicsBody[16];
    private Entry[] simEntryBuffer = new Entry[16];
    private DynamicsBodyFact[] factBuffer = new DynamicsBodyFact[16];
    private DynamicsBodyFact[] worldFactBuffer = new DynamicsBodyFact[16];
    private DynamicsContact[] contactBuffer = new DynamicsContact[32];
    private readonly SpatialContact[] sweepBuffer = new SpatialContact[4];
    private readonly List<int> wakeQueue = [];
    private readonly List<PendingImpact> pendingImpacts = [];
    private readonly Nearby nearbyActors = new();

    private DynamicsWorld? world;
    private ulong? lastCollisionVersion;
    private ulong nextImpactId = 1;
    private bool dirty;

    public Carrying(
        IDynamicsService dynamics,
        Barriers barriers,
        IRosterRules places,
        ICarryRules rules,
        CarryTuning? tuning = null,
        Things? things = null,
        Roster? roster = null,
        Harm? harm = null)
    {
        this.dynamics = dynamics ?? throw new ArgumentNullException(nameof(dynamics));
        this.barriers = barriers ?? throw new ArgumentNullException(nameof(barriers));
        this.places = places ?? throw new ArgumentNullException(nameof(places));
        this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        this.tuning = (tuning ?? new CarryTuning()).Validate();
        this.things = things;
        this.roster = roster;
        this.harm = harm;
        if (things is not null) things.Carrying = this;
    }

    /// <summary>Underlying Engine Dynamics world once at least one body has been created, for CharacterDynamics ignore or raycasts.</summary>
    public DynamicsWorld? World => world;

    /// <summary>How many carryable subjects are registered.</summary>
    public int Count => entries.Count;

    /// <summary>The Engine Dynamics body reference currently backing <paramref name="id"/>, or default when retired/absent.</summary>
    public DynamicsBodyReference BodyOf(string id) =>
        TryFind(id, out Entry? e) && e.Body is { } body ? (DynamicsBodyReference)body : default;

    /// <summary>Whether <paramref name="id"/> is registered with this system.</summary>
    public bool Contains(string id) => id is not null && byId.ContainsKey(id);

    /// <summary>Whether <paramref name="id"/> is currently held by any carrier.</summary>
    public bool IsHeld(string id) => TryFind(id, out Entry? e) && e.Phase == CarryPhase.Held;

    /// <summary>Where <paramref name="id"/> stood when it was lifted, while held; null otherwise.</summary>
    public Spot? LiftedFrom(string id) => TryFind(id, out Entry? e) && e.Phase == CarryPhase.Held ? e.LiftedFrom : null;

    /// <summary>Which hands <paramref name="carrier"/> currently has occupied by carried objects.</summary>
    public Hands OccupiedHands(ActorId carrier)
    {
        Hands used = Hands.None;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.Phase == CarryPhase.Held && e.Carrier == carrier) used |= e.OccupiedHands;
        }
        return used;
    }

    /// <summary>The first object currently carried by <paramref name="carrier"/> (or in <paramref name="hand"/> if specified), or null.</summary>
    public string? CarriedBy(ActorId carrier, Hands hand = Hands.None)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.Phase == CarryPhase.Held && e.Carrier == carrier && (hand == Hands.None || (e.OccupiedHands & hand) != 0))
                return e.Id;
        }
        return null;
    }

    /// <summary>Current read-only pose and phase of <paramref name="id"/>.</summary>
    public bool TryGetPose(string id, out CarryPose pose)
    {
        if (!TryFind(id, out Entry? e))
        {
            pose = default;
            return false;
        }
        pose = PoseOf(e);
        return true;
    }

    /// <summary>Fills <paramref name="into"/> with the current pose of every registered carryable object.</summary>
    public void ReadAll(List<CarryPose> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        for (int i = 0; i < entries.Count; i++) into.Add(PoseOf(entries[i]));
    }

    /// <summary>
    /// Registers a loose carryable subject at its initial <paramref name="spot"/> (typically <see cref="CarryPhase.Settled"/>).
    /// If already registered (for instance restored from a save before the place populated), keeps the restored state and refreshes its spec.
    /// </summary>
    public void Track(string id, in Spot spot, Quaternion? rotation = null, bool settled = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        CarrySpec spec = rules.SpecOf(id);
        Vector3 half = ClampHalf(spec.HalfExtents);
        float mass = MathF.Max(spec.Mass, tuning.MinimumMass);
        if (TryFind(id, out Entry? existing))
        {
            existing.Spec = spec;
            existing.Half = half;
            existing.Mass = mass;
            if (places.GroundAt(existing.Spot) == Ground.Ready)
                existing.Centre = FootToCentre(ScenePoint(existing.Spot), existing.Rotation, half);
            return;
        }

        Spot normalized = NormalizeSpot(spot);
        Quaternion rot = rotation is Quaternion q && q.LengthSquared() > 1e-6f
            ? Quaternion.Normalize(q)
            : YawQuaternion(normalized.Yaw);
        Vector3 footScene = places.GroundAt(normalized) == Ground.Ready ? ScenePoint(normalized) : normalized.Feet;
        Vector3 centre = FootToCentre(footScene, rot, half);
        Entry entry = new()
        {
            Id = id,
            TargetKey = $"obj:{id}",
            Phase = settled ? CarryPhase.Settled : CarryPhase.Settling,
            Spot = normalized,
            Centre = centre,
            PrevCentre = centre,
            Rotation = rot,
            LastSafeSpot = normalized,
            Spec = spec,
            Half = half,
            Mass = mass,
            WakePending = !settled,
        };
        int idx = entries.Count;
        entries.Add(entry);
        byId.Add(id, idx);
        if (settled) entry.SupportId = DetectSupport(entry);
        dirty = true;
    }

    /// <summary>Unregisters a subject that was removed from the world, waking anything that rested on it.</summary>
    public bool Remove(string id)
    {
        if (!byId.TryGetValue(id, out int idx)) return false;
        Entry removed = entries[idx];
        removed.Removed = true;
        Vector3 oldCentre = removed.Centre;
        Vector3 oldHalf = removed.Half;
        ActorId? carrier = removed.Phase == CarryPhase.Held ? removed.Carrier : null;

        DisposeBody(removed);
        int last = entries.Count - 1;
        if (idx != last)
        {
            Entry moved = entries[last];
            entries[idx] = moved;
            byId[moved.Id] = idx;
            if (moved.Body is { } movedBody) byBodyHandle[HandleOf(movedBody)] = idx;
        }
        entries.RemoveAt(last);
        byId.Remove(id);

        WakeSupportedBy(id, oldCentre, oldHalf);
        if (carrier is ActorId who) rules.OnLostCarry(who, id, CarryLostReason.Removed, "It isn't there any more.");
        dirty = true;
        return true;
    }

    /// <summary>Re-reads mass and physical properties from <see cref="ICarryRules.SpecOf"/> (e.g. after contents change).</summary>
    public void RefreshSpec(string id)
    {
        if (!TryFind(id, out Entry? e)) return;
        CarrySpec spec = rules.SpecOf(id);
        Vector3 half = ClampHalf(spec.HalfExtents);
        float mass = MathF.Max(spec.Mass, tuning.MinimumMass);
        bool shapeChanged = Vector3.DistanceSquared(half, e.Half) > 1e-6f;
        bool massChanged = MathF.Abs(mass - e.Mass) > 1e-4f || spec.KeepUpright != e.Spec.KeepUpright;
        e.Spec = spec;
        e.Half = half;
        e.Mass = mass;
        if (e.Body is null) return;
        if (shapeChanged)
        {
            DisposeBody(e);
            EnsureBody(e, sleeping: e.Phase == CarryPhase.Settled);
        }
        else if (massChanged)
        {
            dynamics.UpdateBody(new DynamicsUpdateBodyRequest(e.Body, BodyProperties(e, sleeping: e.Phase == CarryPhase.Settled)));
        }
    }

    /// <summary>Wakes any settled loose object overlapping or resting on <paramref name="bounds"/> in scene coordinates.</summary>
    public void Disturb(in Extent bounds)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.Phase != CarryPhase.Settled) continue;
            if (places.GroundAt(e.Spot) != Ground.Ready) continue;
            Vector3 foot = CentreToFoot(e.Centre, e.Rotation, e.Half);
            Vector3 halfExt = RotatedHalfExtents(e.Rotation, e.Half);
            if (foot.Y >= bounds.Min.Y - SupportTolerance && foot.Y <= bounds.Max.Y + SupportTolerance
                && e.Centre.X + halfExt.X > bounds.Min.X && e.Centre.X - halfExt.X < bounds.Max.X
                && e.Centre.Z + halfExt.Z > bounds.Min.Z && e.Centre.Z - halfExt.Z < bounds.Max.Z)
            {
                WakeToSettling(e);
            }
        }
    }

    /// <summary>Notifies that another thing or support with <paramref name="supportId"/> was moved or removed.</summary>
    public void SupportRemoved(string supportId)
    {
        if (string.IsNullOrEmpty(supportId)) return;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.Phase == CarryPhase.Settled && string.Equals(e.SupportId, supportId, StringComparison.Ordinal))
                WakeToSettling(e);
        }
    }

    /// <summary>Checks why <paramref name="carrier"/> cannot lift <paramref name="id"/> right now, or null if allowed.</summary>
    public string? WouldRefuseLift(ActorId carrier, string id, in CarryHand hand) =>
        WouldRefuseLift(carrier, id, hand, out _);

    private string? WouldRefuseLift(ActorId carrier, string id, in CarryHand hand, out Hands chosen)
    {
        chosen = Hands.None;
        if (!TryFind(id, out Entry? e)) return "That cannot be carried.";
        if (!hand.Alive || hand.Interrupted) return "You can't lift that right now.";
        if (e.Phase == CarryPhase.Held)
            return e.Carrier == carrier ? "You are already carrying it." : "Someone else is holding it.";
        if (places.GroundAt(e.Spot) != Ground.Ready) return "It isn't within reach.";

        e.Spec = rules.SpecOf(id);
        e.Half = ClampHalf(e.Spec.HalfExtents);
        e.Mass = MathF.Max(e.Spec.Mass, tuning.MinimumMass);

        chosen = ResolveAvailableHands(carrier, e.Spec.TakesHands, out string? handWhy);
        if (chosen == Hands.None) return handWhy;

        Vector3 sceneCentre = e.Body is not null ? e.Centre : FootToCentre(ScenePoint(e.Spot), e.Rotation, e.Half);
        Vector3 nearest = NearestPointOnBox(sceneCentre, e.Rotation, e.Half, hand.Eye);
        float dist = Vector3.Distance(hand.Eye, nearest);
        if (dist > tuning.Reach) return "That is out of reach.";
        if (IsBlockedByBarrier(hand.Eye, nearest, sceneCentre, e.Id)) return "Something stands between you and it.";

        return rules.WhyCannotLift(carrier, id, e.Spec);
    }

    /// <summary>Checks why <paramref name="action"/> (<see cref="CarryAction.PutDown"/>, <see cref="CarryAction.Release"/> or <see cref="CarryAction.Throw"/>) would be refused now, or null when allowed.</summary>
    public string? WouldRefuseAct(in CarryHand hand, CarryAction action, string? id = null)
    {
        if (FindHeld(hand.Carrier, id) is not Entry e)
            return "You aren't carrying anything.";
        if (rules.WhyCannotAct(hand.Carrier, e.Id, action) is string why)
            return why;
        if (action == CarryAction.PutDown && !TryFindPlacement(hand, e, out _, out _, out _))
            return "There is no room to set it down there.";
        return null;
    }

    /// <summary>Track helper used by <see cref="Carryable"/> when a thing stands in <see cref="Things"/>.</summary>
    internal void TrackFromThing(in Usable thing)
    {
        if (Contains(thing.Id)) return;
        Spot spot = things?.FootSpotOf(thing.Id) ?? new Spot("", thing.Placed.Bounds.Middle with { Y = thing.Placed.Bounds.Min.Y }, thing.Placed.Turn);
        Track(thing.Id, spot);
    }

    /// <summary>Marks a newly dropped carryable from <see cref="Things.Put"/> as settling so it falls under Dynamics.</summary>
    internal void BeginFall(string id)
    {
        if (!TryFind(id, out Entry? e) || e.Phase != CarryPhase.Settled) return;
        e.Phase = CarryPhase.Settling;
        e.SupportId = null;
        e.WakePending = true;
        dirty = true;
    }

    /// <summary>Lifts <paramref name="id"/> into <paramref name="hand"/> without placing it in a pack.</summary>
    public CarryResult Lift(string id, in CarryHand hand)
    {
        if (WouldRefuseLift(hand.Carrier, id, hand, out Hands chosen) is string why)
            return CarryResult.Refused(why, id);

        Entry e = entries[byId[id]];
        CarryPhase from = e.Phase;
        Vector3 oldCentre = e.Centre;
        Vector3 oldHalf = e.Half;

        e.Phase = CarryPhase.Held;
        e.Carrier = hand.Carrier;
        e.OccupiedHands = chosen;
        e.ThrownBy = null;
        e.ThrowGrace = 0f;
        e.SupportId = null;
        e.ReachedHold = false;
        e.LagSeconds = 0f;
        e.ThrowImpactReported = false;
        e.FallImpactReported = false;
        e.WakePending = true;
        e.HoldTarget = SafeHoldPoint(hand, e);
        e.LastSafeSpot = e.Spot;
        e.LiftedFrom = e.Spot;

        // Lift cleanly up off any resting surface so the held object separates immediately without dragging or pushing what stood beneath it.
        Vector3 liftedCentre = oldCentre + Vector3.UnitY * 0.05f;
        if (IsSweepClear(oldCentre, liftedCentre, e.Rotation, e.Half) && !OverlapsOtherCarryable(e, liftedCentre, e.Rotation, e.Half))
        {
            e.Centre = liftedCentre;
            e.PrevCentre = liftedCentre;
            e.LinearVelocity = Vector3.Zero;
            e.AngularVelocity = Vector3.Zero;
            e.ResetPending = true;
        }

        EnsureBody(e, sleeping: false);
        WakeSupportedBy(id, oldCentre, oldHalf);
        SyncThingsPose(e);
        dirty = true;
        rules.OnStateChanged(id, from, CarryPhase.Held, PoseOf(e));
        return CarryResult.Ok(id);
    }

    /// <summary>
    /// Deliberately sets down a carried object onto a supported surface along <paramref name="hand"/>'s gaze
    /// (another object, furniture, or the floor). Refuses without dropping if the landing is blocked or full.
    /// </summary>
    public CarryResult PutDown(in CarryHand hand, string? id = null)
    {
        if (FindHeld(hand.Carrier, id) is not Entry e)
            return CarryResult.Refused("You aren't carrying anything.");

        if (rules.WhyCannotAct(hand.Carrier, e.Id, CarryAction.PutDown) is string why)
            return CarryResult.Refused(why, e.Id);

        if (!TryFindPlacement(hand, e, out Vector3 targetCentre, out Quaternion targetRot, out string? supportId))
            return CarryResult.Refused("There is no room to set it down there.", e.Id);

        CarryPhase from = e.Phase;
        Spot? liftedFrom = e.LiftedFrom;
        e.Phase = CarryPhase.Settling;
        e.Carrier = null;
        e.OccupiedHands = Hands.None;
        e.ThrownBy = null;
        e.ThrowGrace = 0f;
        e.ReachedHold = false;
        e.LagSeconds = 0f;
        e.ThrowImpactReported = false;
        e.FallImpactReported = false;
        e.LiftedFrom = null;
        e.SupportId = supportId;
        e.Centre = targetCentre;
        e.PrevCentre = targetCentre;
        e.Rotation = targetRot;
        e.LinearVelocity = Vector3.Zero;
        e.AngularVelocity = Vector3.Zero;
        e.Spot = ToSpot(e.Spot.Place, CentreToFoot(targetCentre, targetRot, e.Half), YawOf(targetRot));
        e.LastSafeSpot = e.Spot;
        e.WakePending = true;

        EnsureBody(e, sleeping: false);
        dynamics.Reset(new DynamicsResetRequest(e.Body!, new Transform(targetCentre, targetRot, Vector3.One), Vector3.Zero, Vector3.Zero, false));
        SyncThingsPose(e);
        dirty = true;
        if (liftedFrom is Spot origin) rules.OnCarried(hand.Carrier, e.Id, origin, e.Spot);
        rules.OnStateChanged(e.Id, from, CarryPhase.Settling, PoseOf(e));
        return CarryResult.Ok(e.Id);
    }

    /// <summary>Gently releases a carried object where it is held (clamped clear of walls) so it settles naturally.</summary>
    public CarryResult Release(in CarryHand hand, string? id = null)
    {
        if (FindHeld(hand.Carrier, id) is not Entry e)
            return CarryResult.Refused("You aren't carrying anything.");

        if (rules.WhyCannotAct(hand.Carrier, e.Id, CarryAction.Release) is string why)
            return CarryResult.Refused(why, e.Id);

        ReleaseInternal(e, hand, notifyLost: null, message: null);
        return CarryResult.Ok(e.Id);
    }

    /// <summary>Throws a carried object along <paramref name="hand"/>'s gaze using the game's mass and strength policy.</summary>
    public CarryResult Throw(in CarryHand hand, string? id = null)
    {
        if (FindHeld(hand.Carrier, id) is not Entry e)
            return CarryResult.Refused("You aren't carrying anything.");

        if (rules.WhyCannotAct(hand.Carrier, e.Id, CarryAction.Throw) is string why)
            return CarryResult.Refused(why, e.Id);

        Vector3 aim = NormalizeOrForward(hand.Forward, hand.Yaw);
        Vector3 safeStart = SafeReleaseCentre(hand, e, allowPullToHand: true);
        e.Spec = rules.SpecOf(e.Id);
        e.Mass = MathF.Max(e.Spec.Mass, tuning.MinimumMass);

        float maxSpeed = MathF.Max(0.1f, rules.MaxThrowSpeed(hand.Carrier, e.Id, e.Spec));
        float impulse = MathF.Max(0f, rules.ThrowImpulse(hand.Carrier, e.Id, e.Spec));
        float speed = MathF.Min(impulse / e.Mass, maxSpeed);
        Vector3 velocity = aim * speed + Vector3.UnitY * rules.ThrowLift(hand.Carrier, e.Id, e.Spec);
        if (velocity.Length() > maxSpeed) velocity = Vector3.Normalize(velocity) * maxSpeed;

        Vector3 spin = e.Spec.KeepUpright ? Vector3.Zero : Vector3.Cross(Vector3.UnitY, aim) * MathF.Min(6f, speed * 0.45f);

        CarryPhase from = e.Phase;
        Spot? liftedFrom = e.LiftedFrom;
        e.Phase = CarryPhase.Airborne;
        e.Carrier = null;
        e.OccupiedHands = Hands.None;
        e.ThrownBy = hand.Carrier;
        e.ThrowGrace = ThrowSelfGraceSeconds;
        e.SupportId = null;
        e.ReachedHold = false;
        e.LagSeconds = 0f;
        e.ThrowImpactReported = false;
        e.FallImpactReported = false;
        e.LiftedFrom = null;
        e.ImpactCooldown = 0f;
        e.LastImpactTarget = null;
        e.Centre = safeStart;
        e.PrevCentre = safeStart;
        e.LinearVelocity = velocity;
        e.AngularVelocity = spin;
        e.Spot = ToSpot(e.Spot.Place, CentreToFoot(safeStart, e.Rotation, e.Half), YawOf(e.Rotation));
        e.WakePending = true;

        EnsureBody(e, sleeping: false);
        dynamics.Reset(new DynamicsResetRequest(e.Body!, new Transform(safeStart, e.Rotation, Vector3.One), velocity, spin, false));
        SyncThingsPose(e);
        dirty = true;
        if (liftedFrom is Spot origin) rules.OnCarried(hand.Carrier, e.Id, origin, e.Spot);
        rules.OnStateChanged(e.Id, from, CarryPhase.Airborne, PoseOf(e));
        return CarryResult.Ok(e.Id);
    }

    /// <summary>
    /// Brings every object currently held by <paramref name="carrier"/> through a door or crossing into <paramref name="newCarrierSpot"/>,
    /// keeping stable identity, contents, owner, occupied hands, and unobstructed placement in the destination place.
    /// </summary>
    public int CarryAcross(ActorId carrier, in Spot newCarrierSpot, Vector3 newEye, Vector3 newForward)
    {
        int moved = 0;
        CarryHand hand = new(carrier, newEye, NormalizeOrForward(newForward, newCarrierSpot.Yaw),
            places.GroundAt(newCarrierSpot) == Ground.Ready ? ScenePoint(newCarrierSpot) : newCarrierSpot.Feet,
            newCarrierSpot.Yaw);

        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.Phase != CarryPhase.Held || e.Carrier != carrier) continue;
            moved++;
            Quaternion rot = e.Spec.KeepUpright ? Quaternion.Identity : YawQuaternion(newCarrierSpot.Yaw);
            e.Rotation = rot;
            Vector3 holdScene = places.GroundAt(newCarrierSpot) == Ground.Ready
                ? SafeHoldPoint(hand, e)
                : FootToCentre(newCarrierSpot.Feet, rot, e.Half);
            e.Centre = holdScene;
            e.PrevCentre = holdScene;
            e.HoldTarget = holdScene;
            e.LinearVelocity = Vector3.Zero;
            e.AngularVelocity = Vector3.Zero;
            e.ReachedHold = true;
            e.Spot = ToSpot(newCarrierSpot.Place, CentreToFoot(holdScene, rot, e.Half), newCarrierSpot.Yaw);
            e.LastSafeSpot = e.Spot;

            if (places.GroundAt(e.Spot) == Ground.Ready)
            {
                EnsureBody(e, sleeping: false);
                dynamics.Reset(new DynamicsResetRequest(e.Body!, new Transform(holdScene, rot, Vector3.One), Vector3.Zero, Vector3.Zero, false));
            }
            else
            {
                DisposeBody(e);
            }
            SyncThingsPose(e);
            if (e.LiftedFrom is Spot origin) rules.OnCarried(carrier, e.Id, origin, e.Spot);
        }
        if (moved > 0) dirty = true;
        return moved;
    }

    /// <summary>
    /// Drops everything currently held by <paramref name="carrier"/> (e.g. carrier interrupted, downed, or leaving the area
    /// without carrying the object along). If ground is unloaded, freezes safely at <see cref="Entry.LastSafeSpot"/>.
    /// </summary>
    public int DropCarrier(ActorId carrier, CarryLostReason reason, string? message = null, CarryHand? hand = null)
    {
        int dropped = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.Phase != CarryPhase.Held || e.Carrier != carrier) continue;
            dropped++;
            if (places.GroundAt(e.Spot) != Ground.Ready)
            {
                CarryPhase from = e.Phase;
                e.Phase = CarryPhase.Settled;
                e.Carrier = null;
                e.OccupiedHands = Hands.None;
                e.LiftedFrom = null;
                e.ReachedHold = false;
                e.LinearVelocity = Vector3.Zero;
                e.AngularVelocity = Vector3.Zero;
                e.Spot = e.LastSafeSpot;
                DisposeBody(e);
                SyncThingsPose(e);
                rules.OnLostCarry(carrier, e.Id, reason, message);
                rules.OnStateChanged(e.Id, from, CarryPhase.Settled, PoseOf(e));
            }
            else
            {
                ReleaseInternal(e, hand, reason, message);
            }
        }
        if (dropped > 0) dirty = true;
        return dropped;
    }

    /// <summary>Applies an Engine Spatial world-origin rebase to all simulated loose bodies without drift.</summary>
    public void RebaseOrigin(WorldOriginCommitReceipt moved)
    {
        if (world is not null)
            dynamics.RebaseWorldOrigin(new DynamicsRebaseWorldOriginRequest(world, barriers.Session, moved));
        ShiftSceneCaches(moved.LocalDelta);
    }

    /// <summary>Applies a manual scene-origin shift (when no <see cref="WorldOriginCommitReceipt"/> is used).</summary>
    public void MoveOrigin(Vector3 localDelta)
    {
        if (localDelta == Vector3.Zero) return;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            e.Centre += localDelta;
            e.PrevCentre += localDelta;
            e.HoldTarget += localDelta;
            if (e.Body is not null)
                dynamics.Reset(new DynamicsResetRequest(e.Body, new Transform(e.Centre, e.Rotation, Vector3.One), e.LinearVelocity, e.AngularVelocity, e.Phase == CarryPhase.Settled));
        }
        lastCollisionVersion = null;
        dirty = true;
    }

    private void ShiftSceneCaches(Vector3 localDelta)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            e.Centre += localDelta;
            e.PrevCentre += localDelta;
            e.HoldTarget += localDelta;
        }
    }

    /// <summary>Steps carryable physics for a single active carrier/viewer with zero heap allocation.</summary>
    public void Step(float seconds, in CarryHand hand, ulong collisionVersion = 0)
    {
        ReadOnlySpan<CarryHand> one = new(in hand);
        Step(seconds, one, collisionVersion);
    }

    /// <summary>
    /// Advances all tracked loose objects by <paramref name="seconds"/>: activates/retires bodies around
    /// <paramref name="hands"/>, freezes objects whose floor is unloaded, drives held objects, steps Engine Dynamics
    /// with CCD, enforces shut-door sweeps, checks actor blows through <see cref="Harm"/>, deduplicates impacts,
    /// and settles resting poses back to <see cref="Things"/>.
    /// </summary>
    public void Step(float seconds, ReadOnlySpan<CarryHand> hands, ulong collisionVersion = 0)
    {
        if (entries.Count == 0) return;
        using Timing timing = timedAs.Time();

        float activateSq = tuning.ActivationRadius * tuning.ActivationRadius;
        float retireR = tuning.ActivationRadius + tuning.RetireMargin;
        float retireSq = retireR * retireR;
        bool hasHands = hands.Length > 0;
        ulong effectiveCollision = collisionVersion ^ (barriers.Revision << 32);
        bool collisionChanged = lastCollisionVersion != effectiveCollision;

        int actionCount = 0;
        int simCount = 0;
        bool anyAwake = false;

        // 1a. Check carrier interruptions and newly closed barriers before driving held bodies (reverse order safe against callback removal).
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            if (i >= entries.Count) continue;
            Entry e = entries[i];
            if (e.Phase != CarryPhase.Held || e.Carrier is not ActorId carrierId) continue;
            int hIdx = FindHand(hands, carrierId);
            if (hIdx < 0) continue;
            CarryHand hand = hands[hIdx];
            if (!hand.Alive || hand.Interrupted)
            {
                ReleaseInternal(e, hand, CarryLostReason.Interrupted, "You lost your grip.");
            }
            else if (places.GroundAt(e.Spot) == Ground.Ready && IsBlockedByBarrier(hand.Eye, e.Centre, e.Centre, e.Id))
            {
                ReleaseInternal(e, hand, CarryLostReason.Blocked, "Something came between you and what you carried.");
            }
        }

        // 1b. Reconcile residency, unloaded ground, cooldowns and held drives.
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.ImpactCooldown > 0f && seconds > 0f)
            {
                e.ImpactCooldown = MathF.Max(0f, e.ImpactCooldown - seconds);
                if (e.ImpactCooldown <= 0f) e.LastImpactTarget = null;
            }
            if (e.ThrowGrace > 0f && seconds > 0f)
                e.ThrowGrace = MathF.Max(0f, e.ThrowGrace - seconds);

            Ground ground = places.GroundAt(e.Spot);
            if (ground != Ground.Ready)
            {
                // An unloaded floor is not open air: retire its Dynamics body and preserve its exact spot and velocity.
                if (e.Body is not null) DisposeBody(e);
                continue;
            }

            Vector3 scenePos = e.Body is not null ? e.Centre : FootToCentre(ScenePoint(e.Spot), e.Rotation, e.Half);
            bool nearAny = !hasHands || IsWithin(scenePos, hands, activateSq);
            bool beyondRetire = hasHands && !IsWithin(scenePos, hands, retireSq);

            if (e.Phase == CarryPhase.Settled && beyondRetire)
            {
                if (e.Body is not null) DisposeBody(e);
                continue;
            }

            if (e.Body is null && (nearAny || e.Phase != CarryPhase.Settled))
            {
                e.Centre = scenePos;
                e.PrevCentre = scenePos;
                EnsureBody(e, sleeping: e.Phase == CarryPhase.Settled && !e.WakePending);
            }

            if (e.Body is null) continue;

            if (e.ResetPending)
            {
                dynamics.Reset(new DynamicsResetRequest(e.Body, new Transform(e.Centre, e.Rotation, Vector3.One), e.LinearVelocity, e.AngularVelocity, e.Phase == CarryPhase.Settled));
                e.ResetPending = false;
            }

            e.PrevCentre = e.Centre;
            e.PrevVelocity = e.LinearVelocity;
            EnsureSimCapacity(simCount + 1);
            bodyBuffer[simCount] = e.Body;
            simEntryBuffer[simCount] = e;
            simCount++;

            if (e.Phase == CarryPhase.Held && e.Carrier is ActorId holderId)
            {
                int hIdx = FindHand(hands, holderId);
                if (hIdx >= 0 && seconds > 0f)
                {
                    CarryHand hand = hands[hIdx];
                    e.HoldTarget = SafeHoldPoint(hand, e);
                    DriveHeld(e, hand, seconds, ref actionCount);
                    anyAwake = true;
                }
            }
            else if (e.Phase != CarryPhase.Settled || e.WakePending)
            {
                anyAwake = true;
                if (e.WakePending)
                {
                    AddAction(ref actionCount, new DynamicsAction(e.Body, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, true));
                    e.WakePending = false;
                }
            }
        }

        if (simCount == 0 || seconds <= 0f || world is null)
        {
            dirty = false;
            return;
        }

        if (!anyAwake && actionCount == 0 && !collisionChanged && !dirty)
            return;

        lastCollisionVersion = effectiveCollision;
        dirty = false;

        // 2. Step Engine Dynamics with fixed substeps and read correlated facts + contacts into reusable buffers.
        uint substeps = (uint)Math.Max(1, (int)MathF.Ceiling(seconds * tuning.StepsPerSecond));
        float stepDt = seconds / substeps;
        dynamics.BindWorldCollision(new DynamicsWorldCollisionBindingRequest(world, barriers.Session));
        DynamicsStepAndReadResult stepRes = dynamics.StepAndRead(
            new DynamicsStepAndReadRequest(world, stepDt, substeps, actionBuffer.AsMemory(0, actionCount), bodyBuffer.AsMemory(0, simCount)),
            factBuffer.AsMemory(0, simCount));

        // 3. Read solver contacts for impact reporting into a dedicated buffer (never aliasing stepRes.Bodies in factBuffer).
        DynamicsWorldResult worldRes = dynamics.ReadWorld(
            new DynamicsWorldReadRequest(world),
            worldFactBuffer.AsMemory(0, simCount),
            contactBuffer);
        if (worldRes.Contacts.Length > contactBuffer.Length)
        {
            contactBuffer = new DynamicsContact[worldRes.Contacts.Length * 2];
            worldRes = dynamics.ReadWorld(new DynamicsWorldReadRequest(world), worldFactBuffer.AsMemory(0, simCount), contactBuffer);
        }

        ReadOnlySpan<DynamicsBodyFact> steppedFacts = stepRes.Bodies.Span;
        ReadOnlySpan<DynamicsContact> contacts = worldRes.Contacts.Span;

        // 4. Update transforms, enforce shut doors, check actor hits, lost reach/fall, settle resting objects.
        // Callbacks that can break/remove objects (OnImpact / BlowOf / Harm) are deferred until after solver consumption.
        pendingImpacts.Clear();
        for (int s = 0; s < simCount; s++)
        {
            Entry e = simEntryBuffer[s];
            if (e.Removed || e.Body is null) continue;
            DynamicsReadout ro = steppedFacts[s].Readout;
            Vector3 nextCentre = ro.Transform.Translation;
            Quaternion nextRot = ro.Transform.Rotation.LengthSquared() > 1e-6f ? Quaternion.Normalize(ro.Transform.Rotation) : Quaternion.Identity;
            Vector3 nextVel = ro.LinearVelocity;
            Vector3 nextSpin = ro.AngularVelocity;
            bool sleeping = ro.Sleeping;

            // Enforce dynamic shut doors (which live in Barriers.Doors, not baked into static mesh residency).
            bool hitDoor = false;
            SpatialContact doorContact = default;
            if (barriers.Doors is { Colliders.Length: > 0 } doors && Vector3.DistanceSquared(e.PrevCentre, nextCentre) > 1e-8f)
            {
                SpatialContactResult sw = barriers.Spatial.SweepContacts(
                    SpatialContactQueryRequest.Sweep(barriers.Session, SpatialShape.Box(e.Half),
                        new SpatialPose(e.PrevCentre, nextRot), new SpatialPose(nextCentre, nextRot),
                        entities: doors.Colliders, excludeWorld: true, maxContacts: 1),
                    sweepBuffer);
                if (sw.Contacts.Length > 0)
                {
                    doorContact = sw.Contacts.Span[0];
                    hitDoor = true;
                    float frac = Math.Clamp((float)doorContact.Fraction, 0f, 1f);
                    Vector3 n = doorContact.Normal.LengthSquared() > 0.25f ? Vector3.Normalize(doorContact.Normal) : NormalizeOrForward(e.PrevCentre - nextCentre, 0f);
                    nextCentre = Vector3.Lerp(e.PrevCentre, nextCentre, frac) + n * SurfaceSkin;
                    float into = Vector3.Dot(nextVel, n);
                    float rest = e.Spec.Restitution >= 0f ? e.Spec.Restitution : tuning.Restitution;
                    if (into < 0f) nextVel -= (1f + rest) * into * n;
                    nextVel *= 0.85f;
                    dynamics.Reset(new DynamicsResetRequest(e.Body!, new Transform(nextCentre, nextRot, Vector3.One), nextVel, nextSpin, false));
                }
            }

            // Check actor impacts for fast-moving airborne/settling objects; harm flows through Harm.Hurt.
            if (roster is not null && e.Phase is CarryPhase.Airborne or CarryPhase.Settling)
            {
                CheckActorHit(e, ref nextCentre, nextRot, ref nextVel, nextSpin, seconds);
            }

            // Recover if an object ever fell far below its last safe spot (never lost under the world).
            Vector3 safeScene = places.GroundAt(e.LastSafeSpot) == Ground.Ready ? ScenePoint(e.LastSafeSpot) : e.LastSafeSpot.Feet;
            if (nextCentre.Y < safeScene.Y - tuning.MaxFallBelowRest)
            {
                CarryPhase beforeFall = e.Phase;
                ActorId? fallenCarrier = e.Phase == CarryPhase.Held ? e.Carrier : null;
                Quaternion safeRot = YawQuaternion(e.LastSafeSpot.Yaw);
                nextCentre = FootToCentre(safeScene, safeRot, e.Half);
                nextRot = safeRot;
                nextVel = Vector3.Zero;
                nextSpin = Vector3.Zero;
                sleeping = true;
                e.Phase = CarryPhase.Settled;
                e.Carrier = null;
                e.OccupiedHands = Hands.None;
                e.ThrownBy = null;
                e.LiftedFrom = null;
                e.ReachedHold = false;
                dynamics.Reset(new DynamicsResetRequest(e.Body!, new Transform(nextCentre, nextRot, Vector3.One), Vector3.Zero, Vector3.Zero, true));
                if (fallenCarrier is ActorId who)
                    rules.OnLostCarry(who, e.Id, CarryLostReason.OutOfBounds, "It fell out of reach and was returned where it lay.");
                if (beforeFall != CarryPhase.Settled)
                    rules.OnStateChanged(e.Id, beforeFall, CarryPhase.Settled, PoseOf(e));
            }

            bool moved = Vector3.Distance(nextCentre, e.Centre) > MoveSyncEpsilon || QuaternionAngle(nextRot, e.Rotation) > 0.01f;
            e.Centre = nextCentre;
            e.Rotation = nextRot;
            e.LinearVelocity = nextVel;
            e.AngularVelocity = nextSpin;

            if (moved || e.Phase != CarryPhase.Settled)
            {
                Vector3 foot = CentreToFoot(e.Centre, e.Rotation, e.Half);
                e.Spot = ToSpot(e.Spot.Place, foot, YawOf(e.Rotation));
                SyncThingsPose(e);
                if (moved && e.Phase == CarryPhase.Held && e.Carrier is ActorId movedBy && e.LiftedFrom is Spot origin)
                    rules.OnCarried(movedBy, e.Id, origin, e.Spot);
            }

            // Report shut-door impact if thrown or settling rapidly.
            if (hitDoor && e.Phase is CarryPhase.Airborne or CarryPhase.Settling)
            {
                float speedEst = MathF.Max(e.LinearVelocity.Length(), Vector3.Distance(e.PrevCentre, nextCentre) / MathF.Max(seconds, 1e-4f));
                float impMag = e.Mass * speedEst;
                Vector3 n = doorContact.Normal.LengthSquared() > 0.25f ? Vector3.Normalize(doorContact.Normal) : Vector3.UnitY;
                ReportImpactIfSignificant(e, other: null, hitActor: null, environment: true, doorContact.Point, n, n * impMag, impMag, speedEst, $"door:{doorContact.Entity}");
            }

            // Check held reach/barrier breaks.
            if (e.Phase == CarryPhase.Held && e.Carrier is ActorId holderId)
            {
                int hIdx = FindHand(hands, holderId);
                if (hIdx >= 0)
                {
                    CarryHand hand = hands[hIdx];
                    float lag = Vector3.Distance(e.Centre, e.HoldTarget);
                    bool withinBreak = lag <= tuning.BreakDistance;
                    float fromEye = Vector3.Distance(hand.Eye, NearestPointOnBox(e.Centre, e.Rotation, e.Half, hand.Eye));

                    if (withinBreak) e.LagSeconds = 0f;
                    else if (e.ReachedHold) e.LagSeconds += seconds;

                    if (IsBlockedByBarrier(hand.Eye, e.Centre, e.Centre, e.Id))
                    {
                        ReleaseInternal(e, hand, CarryLostReason.Blocked, "Something came between you and what you carried.");
                    }
                    else if (fromEye > tuning.Reach + tuning.BreakDistance
                        || (e.ReachedHold && !withinBreak && (fromEye > tuning.Reach || e.LagSeconds > 0.45f)))
                    {
                        ReleaseInternal(e, hand, CarryLostReason.LostReach, "It slipped from your grasp.");
                    }
                    else
                    {
                        e.ReachedHold |= withinBreak;
                    }
                }
            }
            else if (e.Phase is CarryPhase.Airborne or CarryPhase.Settling)
            {
                // Solver contact inspection for this body.
                if (ro.ContactCount > 0)
                    ProcessBodyContacts(e, contacts);

                bool cameToRest = sleeping && e.LinearVelocity.LengthSquared() <= tuning.SleepSpeed * tuning.SleepSpeed;
                if (cameToRest)
                {
                    CarryPhase prev = e.Phase;
                    e.Phase = CarryPhase.Settled;
                    e.ThrownBy = null;
                    e.ThrowGrace = 0f;
                    e.ThrowImpactReported = false;
                    e.FallImpactReported = false;
                    e.LinearVelocity = Vector3.Zero;
                    e.AngularVelocity = Vector3.Zero;
                    e.LastSafeSpot = e.Spot;
                    e.SupportId = DetectSupport(e);
                    SyncThingsPose(e);
                    rules.OnStateChanged(e.Id, prev, CarryPhase.Settled, PoseOf(e));
                }
            }
            else if (e.Phase == CarryPhase.Settled)
            {
                if (!sleeping && e.LinearVelocity.LengthSquared() > tuning.SleepSpeed * tuning.SleepSpeed)
                {
                    e.Phase = CarryPhase.Settling;
                    e.SupportId = null;
                    rules.OnStateChanged(e.Id, CarryPhase.Settled, CarryPhase.Settling, PoseOf(e));
                }
                else if (sleeping)
                {
                    e.LastSafeSpot = e.Spot;
                    if (e.ImpactCooldown <= 0f)
                    {
                        e.ThrowImpactReported = false;
                        e.FallImpactReported = false;
                    }
                }
            }
        }

        // 5. Flush deferred impact callbacks now that all solver facts and contacts have been consumed safely.
        FlushPendingImpacts();
    }

    private void FlushPendingImpacts()
    {
        if (pendingImpacts.Count == 0) return;
        try
        {
            for (int i = 0; i < pendingImpacts.Count; i++)
            {
                PendingImpact pending = pendingImpacts[i];
                CarryImpact impact = pending.Impact;
                if (impact.HitActor is ActorId struck && harm is not null && rules.BlowOf(impact) is Blow blow)
                {
                    Blow attributed = blow.By is null && impact.ThrownBy is not null ? blow with { By = impact.ThrownBy } : blow;
                    harm.Hurt(struck, attributed);
                }
                rules.OnImpact(impact);
                if (pending.Transitioned && !pending.Entry.Removed)
                    rules.OnStateChanged(pending.Entry.Id, CarryPhase.Airborne, CarryPhase.Settling, PoseOf(pending.Entry));
            }
        }
        finally
        {
            pendingImpacts.Clear();
        }
    }

    /// <summary>Captures complete plain-value state for a save across Settled, Held, Airborne and Settling phases.</summary>
    public CarryState Read()
    {
        CarriedObjectState[] list = new CarriedObjectState[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            list[i] = new CarriedObjectState(
                e.Id,
                e.Phase,
                e.Spot,
                e.Rotation,
                e.LinearVelocity,
                e.AngularVelocity,
                e.LastSafeSpot,
                e.Carrier,
                e.OccupiedHands,
                e.ThrownBy,
                e.SupportId,
                e.ReachedHold,
                e.ThrowImpactReported,
                e.ImpactCooldown,
                e.LiftedFrom,
                e.ThrowGrace,
                e.ImpactCooldown > 0f ? e.LastImpactTarget : null);
        }
        Array.Sort(list, static (a, b) => string.CompareOrdinal(a.Id, b.Id));
        return new CarryState(nextImpactId, list);
    }

    /// <summary>Restores state from a save. Preserves exact phase, velocity, carrier, hands, origin spot, and impact deduplication.</summary>
    public void Restore(CarryState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ClearBodies();
        entries.Clear();
        byId.Clear();
        nextImpactId = Math.Max(1ul, saved.NextImpactId);

        for (int i = 0; i < saved.Objects.Count; i++)
        {
            CarriedObjectState s = saved.Objects[i];
            CarrySpec spec = rules.SpecOf(s.Id);
            Vector3 half = ClampHalf(spec.HalfExtents);
            float mass = MathF.Max(spec.Mass, tuning.MinimumMass);
            Quaternion rot = s.Rotation.LengthSquared() > 1e-6f ? Quaternion.Normalize(s.Rotation) : YawQuaternion(s.Spot.Yaw);
            Vector3 footScene = places.GroundAt(s.Spot) == Ground.Ready ? ScenePoint(s.Spot) : s.Spot.Feet;
            Vector3 centre = FootToCentre(footScene, rot, half);

            Entry e = new()
            {
                Id = s.Id,
                TargetKey = $"obj:{s.Id}",
                Phase = s.Phase,
                Spot = s.Spot,
                Centre = centre,
                PrevCentre = centre,
                Rotation = rot,
                LinearVelocity = s.Phase == CarryPhase.Settled ? Vector3.Zero : s.LinearVelocity,
                AngularVelocity = s.Phase == CarryPhase.Settled ? Vector3.Zero : s.AngularVelocity,
                LastSafeSpot = s.LastSafeSpot,
                LiftedFrom = s.Phase == CarryPhase.Held ? s.LiftedFrom : null,
                Spec = spec,
                Half = half,
                Mass = mass,
                Carrier = s.Phase == CarryPhase.Held ? s.Carrier : null,
                OccupiedHands = s.Phase == CarryPhase.Held ? s.OccupiedHands : Hands.None,
                ThrownBy = s.ThrownBy,
                ThrowGrace = MathF.Max(0f, s.ThrowGrace),
                SupportId = s.SupportId,
                ReachedHold = s.ReachedHold,
                ThrowImpactReported = s.ThrowImpactReported,
                ImpactCooldown = MathF.Max(0f, s.ImpactCooldown),
                LastImpactTarget = s.ImpactCooldown > 0f ? s.LastImpactTarget : null,
                WakePending = s.Phase != CarryPhase.Settled,
            };
            byId[e.Id] = entries.Count;
            entries.Add(e);
            SyncThingsPose(e);
        }
        lastCollisionVersion = null;
        dirty = true;
    }

    public void Dispose()
    {
        ClearBodies();
        world?.Dispose();
        world = null;
        if (things is not null && ReferenceEquals(things.Carrying, this)) things.Carrying = null;
    }

    // --- Internal physics, sweep, actor-impact and placement helpers ---

    private void CheckActorHit(Entry e, ref Vector3 nextCentre, Quaternion nextRot, ref Vector3 nextVel, Vector3 nextSpin, float seconds)
    {
        Vector3 stepDelta = nextCentre - e.PrevCentre;
        float stepDist = stepDelta.Length();
        float speed = MathF.Max(nextVel.Length(), seconds > 1e-4f ? stepDist / seconds : 0f);
        if (speed < tuning.MinActorHitSpeed || stepDist < 1e-5f) return;

        Vector3 mid = (e.PrevCentre + nextCentre) * 0.5f;
        Vector3 ext = RotatedHalfExtents(nextRot, e.Half);
        float objRadius = MathF.Max(ext.X, ext.Z);
        float searchRadius = stepDist * 0.5f + objRadius + 1.5f;
        roster!.Near(e.Spot.Place, mid, searchRadius, nearbyActors);

        Vector3 dir = stepDelta / stepDist;
        float bestT = float.PositiveInfinity;
        Standing bestActor = default;
        Vector3 bestNormal = Vector3.UnitY;
        Vector3 bestPoint = default;

        ReadOnlySpan<Standing> all = nearbyActors.All;
        for (int i = 0; i < all.Length; i++)
        {
            ref readonly Standing actor = ref all[i];
            if (actor.Fate is Fate.Dead or Fate.Removed) continue;
            if (e.ThrownBy is ActorId thrower && actor.Who == thrower && e.ThrowGrace > 0f) continue;

            Vector3 actorCentre = actor.Feet + Vector3.UnitY * (actor.Body.Height * 0.5f);
            Vector3 expandedHalf = new(actor.Body.Radius + objRadius, actor.Body.Height * 0.5f + ext.Y, actor.Body.Radius + objRadius);
            if (!RayIntersectsBox(e.PrevCentre, dir, stepDist, actorCentre, Quaternion.Identity, expandedHalf, out float t, out Vector3 n))
                continue;
            if (t >= bestT) continue;
            Vector3 hitPt = e.PrevCentre + dir * t;
            if (barriers.Stops(Reaching.Blow, e.PrevCentre, hitPt)) continue;

            bestT = t;
            bestActor = actor;
            bestNormal = n;
            bestPoint = hitPt;
        }

        if (!float.IsFinite(bestT)) return;

        // Bounce/deflect the crate off the struck actor before queueing the impact callback so the body is never touched after removal.
        nextCentre = bestPoint + bestNormal * SurfaceSkin;
        float into = Vector3.Dot(nextVel, bestNormal);
        float rest = e.Spec.Restitution >= 0f ? e.Spec.Restitution : tuning.Restitution;
        if (into < 0f) nextVel -= (1f + rest) * into * bestNormal;
        nextVel *= 0.45f;
        dynamics.Reset(new DynamicsResetRequest(e.Body!, new Transform(nextCentre, nextRot, Vector3.One), nextVel, nextSpin, false));

        float impMag = e.Mass * speed;
        Vector3 impulseVec = dir * impMag;
        string actorKey = $"actor:{bestActor.Who.Value}";
        ReportImpactIfSignificant(e, other: null, hitActor: bestActor.Who, environment: false, bestPoint, bestNormal, impulseVec, impMag, speed, actorKey);
    }

    private void ProcessBodyContacts(Entry e, ReadOnlySpan<DynamicsContact> contacts)
    {
        if (e.Body is null) return;
        ulong handle = HandleOf(e.Body);
        for (int i = 0; i < contacts.Length; i++)
        {
            ref readonly DynamicsContact c = ref contacts[i];
            bool isFirst = c.First.Value == handle;
            bool isSecond = !c.Environment && c.Second.Value == handle;
            if (!isFirst && !isSecond) continue;

            Entry? other = null;
            string otherKey = EnvTargetKey;
            if (!c.Environment)
            {
                ulong otherHandle = isFirst ? c.Second.Value : c.First.Value;
                if (byBodyHandle.TryGetValue(otherHandle, out int oIdx))
                {
                    other = entries[oIdx];
                    otherKey = other.TargetKey;
                }
                else
                {
                    otherKey = $"body:{otherHandle}";
                }
            }

            if (other is { Phase: CarryPhase.Held }) continue;
            if (other is not null)
            {
                // A loose object struck or shoved by a thrown object (or by a crate already knocked by that throw)
                // shares that throw's single impact rather than emitting a separate unattributed thud.
                if (e.ThrownBy is not null || e.ThrowImpactReported)
                {
                    other.ThrowImpactReported = true;
                    other.FallImpactReported = true;
                    other.ImpactCooldown = MathF.Max(other.ImpactCooldown, tuning.ImpactCooldownSeconds);
                    other.LastImpactTarget = e.TargetKey;
                }
                else if (other.ThrownBy is not null || other.ThrowImpactReported)
                {
                    e.ThrowImpactReported = true;
                    e.FallImpactReported = true;
                    e.ImpactCooldown = MathF.Max(e.ImpactCooldown, tuning.ImpactCooldownSeconds);
                    e.LastImpactTarget = other.TargetKey;
                    continue;
                }
            }

            Vector3 impulse = isFirst ? c.Impulse : -c.Impulse;
            Vector3 normal = impulse.LengthSquared() > 1e-8f ? Vector3.Normalize(impulse) : Vector3.UnitY;
            Vector3 relVel = e.PrevVelocity - (other?.PrevVelocity ?? Vector3.Zero);
            float approachSpeed = MathF.Abs(Vector3.Dot(relVel, normal));
            ReportImpactIfSignificant(e, other, hitActor: null, c.Environment, c.Point, normal, impulse, c.ImpulseMagnitude, approachSpeed, otherKey);
        }
    }

    private void ReportImpactIfSignificant(
        Entry e,
        Entry? other,
        ActorId? hitActor,
        bool environment,
        Vector3 point,
        Vector3 normal,
        Vector3 impulse,
        float impulseMagnitude,
        float impactSpeed,
        string targetKey)
    {
        if (impulseMagnitude < tuning.MinImpactImpulse || impactSpeed < tuning.MinImpactSpeed) return;
        if (e.ThrowImpactReported && hitActor is null) return;
        if (e.Phase == CarryPhase.Settling && e.FallImpactReported && hitActor is null) return;
        if (e.ImpactCooldown > 0f && string.Equals(e.LastImpactTarget, targetKey, StringComparison.Ordinal)) return;

        CarryPhase impactPhase = e.Phase;
        e.ImpactCooldown = tuning.ImpactCooldownSeconds;
        e.LastImpactTarget = targetKey;

        bool transitioned = false;
        if (e.Phase == CarryPhase.Airborne)
        {
            e.ThrowImpactReported = true;
            e.FallImpactReported = true;
            e.Phase = CarryPhase.Settling;
            transitioned = true;
        }
        else if (e.Phase == CarryPhase.Settling)
        {
            e.FallImpactReported = true;
        }

        CarryImpact impact = new(
            nextImpactId++,
            e.Id,
            impactPhase,
            other?.Id,
            hitActor,
            environment,
            point,
            normal,
            impulse,
            impulseMagnitude,
            e.Mass,
            impactSpeed,
            e.ThrownBy);

        pendingImpacts.Add(new PendingImpact(e, impact, transitioned));
    }

    private void DriveHeld(Entry e, in CarryHand hand, float seconds, ref int actionCount)
    {
        Vector3 want = (e.HoldTarget - e.Centre) / tuning.FollowSeconds;
        float len = want.Length();
        if (len > tuning.CarrySpeed) want *= tuning.CarrySpeed / len;
        Vector3 linearImpulse = e.Mass * (want - e.LinearVelocity) + e.Mass * tuning.Gravity * seconds * Vector3.UnitY;

        Vector3 torqueImpulse = Vector3.Zero;
        if (!e.Spec.KeepUpright)
        {
            // Gently align held object upright and facing carrier yaw without locking rotation.
            Quaternion desired = YawQuaternion(hand.Yaw);
            Quaternion delta = desired * Quaternion.Conjugate(e.Rotation);
            if (delta.W < 0f) delta = new Quaternion(-delta.X, -delta.Y, -delta.Z, -delta.W);
            Vector3 axis = new(delta.X, delta.Y, delta.Z);
            float axisLen = axis.Length();
            Vector3 desiredSpin = axisLen > 1e-4f
                ? (axis / axisLen) * MathF.Min(10f, 2f * MathF.Atan2(axisLen, MathF.Max(1e-4f, delta.W)) / MathF.Max(tuning.FollowSeconds, 0.04f))
                : Vector3.Zero;
            float inertiaApprox = e.Mass * MathF.Max(0.02f, (e.Half.X * e.Half.X + e.Half.Y * e.Half.Y + e.Half.Z * e.Half.Z) * 0.4f);
            torqueImpulse = inertiaApprox * (desiredSpin - e.AngularVelocity) * 0.5f;
        }

        AddAction(ref actionCount, new DynamicsAction(e.Body!, Vector3.Zero, Vector3.Zero, linearImpulse, torqueImpulse, true));
    }

    private Vector3 SafeHoldPoint(in CarryHand hand, Entry e)
    {
        Vector3 aim = NormalizeOrForward(hand.Forward, hand.Yaw);
        float dist = e.Spec.HoldDistance > 0f ? e.Spec.HoldDistance : tuning.HoldDistance;
        float radius = rules.CarrierRadius(hand.Carrier);
        float minDist = MathF.Min(dist, radius + MathF.Max(e.Half.X, e.Half.Z) + 0.08f);
        Vector3 rawHold = hand.Eye + aim * MathF.Max(dist, minDist);
        rawHold.Y = MathF.Max(hand.Feet.Y + e.Half.Y + 0.12f, rawHold.Y - tuning.HoldDrop);
        Quaternion rot = e.Spec.KeepUpright ? Quaternion.Identity : YawQuaternion(hand.Yaw);

        // First cap by hand-ray barrier so a thin wall or shut door never leaks the hold point behind it.
        float rayClear = barriers.Clear(Reaching.Hand, hand.Eye, rawHold, out SpatialHit rayHit);
        Vector3 end = rawHold;
        if (rayHit.Present)
        {
            float pad = MathF.Max(e.Half.X, MathF.Max(e.Half.Y, e.Half.Z)) + SurfaceSkin;
            end = hand.Eye + aim * MathF.Max(0.15f, rayClear - pad);
        }

        // Then sweep the object's cuboid from eye toward end against world + shut doors.
        Vector3 start = hand.Eye;
        SpatialContactResult sw = barriers.Spatial.SweepContacts(
            SpatialContactQueryRequest.Sweep(barriers.Session, SpatialShape.Box(e.Half),
                new SpatialPose(start, rot), new SpatialPose(end, rot),
                entities: barriers.Doors?.Colliders ?? default, maxContacts: 1),
            sweepBuffer);
        if (sw.Contacts.Length > 0)
        {
            SpatialContact hit = sw.Contacts.Span[0];
            if (hit.StartSolid)
            {
                Vector3 chest = hand.Feet + Vector3.UnitY * MathF.Max(e.Half.Y + 0.05f, (hand.Eye.Y - hand.Feet.Y) * 0.7f);
                sw = barriers.Spatial.SweepContacts(
                    SpatialContactQueryRequest.Sweep(barriers.Session, SpatialShape.Box(e.Half),
                        new SpatialPose(chest, rot), new SpatialPose(end, rot),
                        entities: barriers.Doors?.Colliders ?? default, maxContacts: 1),
                    sweepBuffer);
                if (sw.Contacts.Length == 0) return end;
                hit = sw.Contacts.Span[0];
                if (hit.StartSolid) return e.Centre;
                start = chest;
            }
            float f = Math.Clamp((float)hit.Fraction, 0f, 1f);
            Vector3 n = hit.Normal.LengthSquared() > 0.25f ? Vector3.Normalize(hit.Normal) : -aim;
            end = Vector3.Lerp(start, end, f) + n * SurfaceSkin;
        }

        // Keep held objects clear of other resting loose objects beneath them so standing still never overlaps or shoves a support crate.
        Vector3 heldExt = RotatedHalfExtents(rot, e.Half);
        Vector3 raised = end;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry other = entries[i];
            if (ReferenceEquals(other, e) || other.Removed || other.Phase == CarryPhase.Held) continue;
            if (places.GroundAt(other.Spot) != Ground.Ready) continue;
            Vector3 otherExt = RotatedHalfExtents(other.Rotation, other.Half);
            if (MathF.Abs(raised.X - other.Centre.X) >= heldExt.X + otherExt.X + 0.04f) continue;
            if (MathF.Abs(raised.Z - other.Centre.Z) >= heldExt.Z + otherExt.Z + 0.04f) continue;
            float clearY = other.Centre.Y + otherExt.Y + heldExt.Y + 0.06f;
            if (raised.Y < clearY && raised.Y + heldExt.Y > other.Centre.Y - otherExt.Y)
                raised.Y = clearY;
        }
        if (raised.Y > end.Y)
        {
            SpatialContactResult up = barriers.Spatial.SweepContacts(
                SpatialContactQueryRequest.Sweep(barriers.Session, SpatialShape.Box(e.Half),
                    new SpatialPose(end, rot), new SpatialPose(raised, rot),
                    entities: barriers.Doors?.Colliders ?? default, maxContacts: 1),
                sweepBuffer);
            if (up.Contacts.Length == 0) end = raised;
            else
            {
                float frac = Math.Clamp((float)up.Contacts.Span[0].Fraction, 0f, 1f);
                end = Vector3.Lerp(end, raised, frac);
            }
        }
        return end;
    }

    private bool IsSweepClear(Vector3 from, Vector3 to, Quaternion rot, Vector3 half)
    {
        SpatialContactResult sw = barriers.Spatial.SweepContacts(
            SpatialContactQueryRequest.Sweep(barriers.Session, SpatialShape.Box(half),
                new SpatialPose(from, rot), new SpatialPose(to, rot),
                entities: barriers.Doors?.Colliders ?? default, maxContacts: 1),
            sweepBuffer);
        return sw.Contacts.Length == 0;
    }

    private bool OverlapsOtherCarryable(Entry ignore, Vector3 centre, Quaternion rot, Vector3 half)
    {
        Vector3 myHalf = RotatedHalfExtents(rot, half);
        for (int i = 0; i < entries.Count; i++)
        {
            Entry other = entries[i];
            if (ReferenceEquals(other, ignore) || other.Removed || other.Phase == CarryPhase.Held) continue;
            if (places.GroundAt(other.Spot) != Ground.Ready) continue;
            Vector3 oHalf = RotatedHalfExtents(other.Rotation, other.Half);
            if (MathF.Abs(centre.X - other.Centre.X) < myHalf.X + oHalf.X - 0.005f
                && MathF.Abs(centre.Y - other.Centre.Y) < myHalf.Y + oHalf.Y - 0.005f
                && MathF.Abs(centre.Z - other.Centre.Z) < myHalf.Z + oHalf.Z - 0.005f)
                return true;
        }
        return false;
    }

    private Vector3 SafeReleaseCentre(in CarryHand hand, Entry e, bool allowPullToHand)
    {
        Vector3 current = e.Centre;
        SpatialContactResult ov = barriers.Spatial.OverlapContacts(
            SpatialContactQueryRequest.Overlap(barriers.Session, SpatialShape.Box(e.Half),
                new SpatialPose(current, e.Rotation),
                entities: barriers.Doors?.Colliders ?? default, maxContacts: 1),
            sweepBuffer);
        if (ov.Contacts.Length == 0) return current;

        if (allowPullToHand && !IsBlockedByBarrier(hand.Eye, current, current, e.Id))
            return SafeHoldPoint(hand, e);

        // Push clear locally on the object's own side so losing sight behind a shut door never teleports across it.
        Vector3 awayFromCarrier = current - hand.Eye;
        Vector3 candidate = current;
        for (int pass = 0; pass < 3; pass++)
        {
            SpatialContact hit = ov.Contacts.Span[0];
            Vector3 n = hit.Normal.LengthSquared() > 0.25f ? Vector3.Normalize(hit.Normal) : NormalizeOrForward(awayFromCarrier, 0f);
            if (!allowPullToHand && Vector3.Dot(n, awayFromCarrier) < 0f) n = -n;
            float push = MathF.Max((float)hit.PenetrationDepth, 0f) + SurfaceSkin;
            candidate += n * push;
            ov = barriers.Spatial.OverlapContacts(
                SpatialContactQueryRequest.Overlap(barriers.Session, SpatialShape.Box(e.Half),
                    new SpatialPose(candidate, e.Rotation),
                    entities: barriers.Doors?.Colliders ?? default, maxContacts: 1),
                sweepBuffer);
            if (ov.Contacts.Length == 0) return candidate;
        }

        if (Vector3.DistanceSquared(e.PrevCentre, current) > 1e-6f && !barriers.Stops(Reaching.Hand, current, e.PrevCentre))
        {
            SpatialContactResult prevOv = barriers.Spatial.OverlapContacts(
                SpatialContactQueryRequest.Overlap(barriers.Session, SpatialShape.Box(e.Half),
                    new SpatialPose(e.PrevCentre, e.Rotation),
                    entities: barriers.Doors?.Colliders ?? default, maxContacts: 1),
                sweepBuffer);
            if (prevOv.Contacts.Length == 0) return e.PrevCentre;
        }
        return candidate;
    }

    private bool TryFindPlacement(in CarryHand hand, Entry e, out Vector3 centre, out Quaternion rot, out string? supportId)
    {
        centre = default;
        rot = e.Spec.KeepUpright ? Quaternion.Identity : YawQuaternion(hand.Yaw);
        supportId = null;

        Vector3 aim = NormalizeOrForward(hand.Forward, hand.Yaw);
        float maxReach = tuning.PlaceReach;

        // 1. Cast ray against static world + shut doors AND against other carryable loose bodies.
        float worldDist = barriers.Clear(Reaching.Hand, hand.Eye, hand.Eye + aim * maxReach, out SpatialHit worldHit);
        float bestDist = worldHit.Present ? worldDist : float.PositiveInfinity;
        Vector3 bestPoint = worldHit.Present ? worldHit.Point : default;
        Vector3 bestNormal = worldHit.Present && worldHit.Normal.LengthSquared() > 0.25f ? Vector3.Normalize(worldHit.Normal) : Vector3.UnitY;
        string? hitOther = null;

        for (int i = 0; i < entries.Count; i++)
        {
            Entry other = entries[i];
            if (ReferenceEquals(other, e) || other.Phase == CarryPhase.Held) continue;
            if (places.GroundAt(other.Spot) != Ground.Ready) continue;
            if (RayIntersectsBox(hand.Eye, aim, MathF.Min(maxReach, bestDist), other.Centre, other.Rotation, other.Half, out float t, out Vector3 n) && t < bestDist)
            {
                bestDist = t;
                bestPoint = hand.Eye + aim * t;
                bestNormal = n;
                hitOther = other.Id;
            }
        }

        Vector3 baseCandidate;
        if (float.IsFinite(bestDist))
        {
            if (bestNormal.Y >= 0.65f)
            {
                baseCandidate = bestPoint + Vector3.UnitY * (e.Half.Y + 0.004f);
                supportId = hitOther;
            }
            else
            {
                float pull = MathF.Max(e.Half.X, e.Half.Z) + 0.04f;
                Vector3 pulled = bestPoint + bestNormal * pull;
                if (!TraceSupportDown(pulled, e, out float floorY, out supportId)) return false;
                baseCandidate = new Vector3(pulled.X, floorY + e.Half.Y + 0.004f, pulled.Z);
            }
        }
        else
        {
            Vector3 probe = SafeHoldPoint(hand, e);
            if (!TraceSupportDown(probe, e, out float floorY, out supportId)) return false;
            baseCandidate = new Vector3(probe.X, floorY + e.Half.Y + 0.004f, probe.Z);
        }

        // 2. Validate base candidate, then a small ring of nearby nudges if slightly clipped.
        if (IsValidPlacement(hand, e, baseCandidate, rot))
        {
            centre = baseCandidate;
            return true;
        }

        float nudge = MathF.Max(e.Half.X, e.Half.Z) * 0.85f + 0.06f;
        ReadOnlySpan<Vector3> offsets =
        [
            new(nudge, 0, 0), new(-nudge, 0, 0), new(0, 0, nudge), new(0, 0, -nudge),
            new(nudge, 0, nudge), new(-nudge, 0, nudge), new(nudge, 0, -nudge), new(-nudge, 0, -nudge),
        ];
        for (int i = 0; i < offsets.Length; i++)
        {
            Vector3 probe = baseCandidate + offsets[i];
            if (!TraceSupportDown(probe + Vector3.UnitY * 0.15f, e, out float floorY, out string? sup)) continue;
            if (MathF.Abs(floorY - (baseCandidate.Y - e.Half.Y)) > 0.35f) continue;
            Vector3 cand = new(probe.X, floorY + e.Half.Y + 0.004f, probe.Z);
            if (IsValidPlacement(hand, e, cand, rot))
            {
                centre = cand;
                supportId = sup;
                return true;
            }
        }
        return false;
    }

    private bool TraceSupportDown(Vector3 from, Entry ignore, out float topY, out string? supportId)
    {
        topY = float.NegativeInfinity;
        supportId = null;

        Vector3 start = from + Vector3.UnitY * 0.05f;
        float traceLen = tuning.MaxDropHeight + 0.05f;
        float cleared = barriers.Clear(Reaching.Body, start, start - Vector3.UnitY * traceLen, out SpatialHit hit);
        if (hit.Present && !hit.StartSolid) topY = start.Y - cleared;

        for (int i = 0; i < entries.Count; i++)
        {
            Entry other = entries[i];
            if (ReferenceEquals(other, ignore) || other.Phase == CarryPhase.Held) continue;
            if (places.GroundAt(other.Spot) != Ground.Ready) continue;
            Vector3 half = RotatedHalfExtents(other.Rotation, other.Half);
            if (MathF.Abs(from.X - other.Centre.X) <= half.X + ignore.Half.X * 0.5f
                && MathF.Abs(from.Z - other.Centre.Z) <= half.Z + ignore.Half.Z * 0.5f)
            {
                float otherTop = other.Centre.Y + half.Y;
                if (otherTop <= start.Y + 0.02f && otherTop >= start.Y - traceLen && otherTop > topY)
                {
                    topY = otherTop;
                    supportId = other.Id;
                }
            }
        }

        return float.IsFinite(topY);
    }

    private bool IsValidPlacement(in CarryHand hand, Entry e, Vector3 candidateCentre, Quaternion rot)
    {
        Vector3 nearest = NearestPointOnBox(candidateCentre, rot, e.Half, hand.Eye);
        if (Vector3.Distance(hand.Eye, nearest) > tuning.PlaceReach + 0.15f) return false;
        if (IsBlockedByBarrier(hand.Eye, nearest, candidateCentre, e.Id)) return false;

        Vector3 shrunk = Vector3.Max(e.Half - new Vector3(0.008f), new Vector3(MinHalfExtent * 0.5f));
        SpatialContactResult ov = barriers.Spatial.OverlapContacts(
            SpatialContactQueryRequest.Overlap(barriers.Session, SpatialShape.Box(shrunk),
                new SpatialPose(candidateCentre, rot),
                entities: barriers.Doors?.Colliders ?? default, maxContacts: 1),
            sweepBuffer);
        if (ov.Contacts.Length > 0) return false;

        Vector3 myHalf = RotatedHalfExtents(rot, shrunk);
        // Do not place an object embedded inside the carrier's own torso/legs.
        float bodyRadius = MathF.Max(0.15f, rules.CarrierRadius(hand.Carrier) * 0.85f);
        if (candidateCentre.Y - myHalf.Y < hand.Eye.Y + 0.1f && candidateCentre.Y + myHalf.Y > hand.Feet.Y + 0.05f)
        {
            float dx = MathF.Max(0f, MathF.Abs(hand.Feet.X - candidateCentre.X) - myHalf.X);
            float dz = MathF.Max(0f, MathF.Abs(hand.Feet.Z - candidateCentre.Z) - myHalf.Z);
            if (dx * dx + dz * dz < bodyRadius * bodyRadius) return false;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            Entry other = entries[i];
            if (ReferenceEquals(other, e) || other.Phase == CarryPhase.Held) continue;
            if (places.GroundAt(other.Spot) != Ground.Ready) continue;
            Vector3 oHalf = RotatedHalfExtents(other.Rotation, other.Half);
            if (MathF.Abs(candidateCentre.X - other.Centre.X) < myHalf.X + oHalf.X - 0.01f
                && MathF.Abs(candidateCentre.Y - other.Centre.Y) < myHalf.Y + oHalf.Y - 0.01f
                && MathF.Abs(candidateCentre.Z - other.Centre.Z) < myHalf.Z + oHalf.Z - 0.01f)
                return false;
        }
        return true;
    }

    private void ReleaseInternal(Entry e, CarryHand? hand, CarryLostReason? notifyLost, string? message)
    {
        ActorId? prevCarrier = e.Carrier;
        Spot? liftedFrom = e.LiftedFrom;
        CarryPhase from = e.Phase;
        bool allowPullToHand = notifyLost is not (CarryLostReason.Blocked or CarryLostReason.LostReach);
        Vector3 releaseCentre = hand is CarryHand h ? SafeReleaseCentre(h, e, allowPullToHand) : e.Centre;
        Vector3 vel = e.LinearVelocity;
        float speed = vel.Length();
        if (speed > tuning.MaxReleaseSpeed) vel *= tuning.MaxReleaseSpeed / speed;

        e.Phase = CarryPhase.Settling;
        e.Carrier = null;
        e.OccupiedHands = Hands.None;
        e.ThrownBy = null;
        e.ThrowGrace = 0f;
        e.SupportId = null;
        e.LiftedFrom = null;
        e.ReachedHold = false;
        e.LagSeconds = 0f;
        e.ThrowImpactReported = false;
        e.FallImpactReported = false;
        e.Centre = releaseCentre;
        e.PrevCentre = releaseCentre;
        e.LinearVelocity = vel;
        e.Spot = ToSpot(e.Spot.Place, CentreToFoot(releaseCentre, e.Rotation, e.Half), YawOf(e.Rotation));
        e.WakePending = true;

        if (places.GroundAt(e.Spot) == Ground.Ready)
        {
            EnsureBody(e, sleeping: false);
            dynamics.Reset(new DynamicsResetRequest(e.Body!, new Transform(releaseCentre, e.Rotation, Vector3.One), vel, e.AngularVelocity, false));
        }
        SyncThingsPose(e);
        dirty = true;
        if (prevCarrier is ActorId mover && liftedFrom is Spot origin)
            rules.OnCarried(mover, e.Id, origin, e.Spot);
        if (notifyLost is CarryLostReason reason && prevCarrier is ActorId who)
            rules.OnLostCarry(who, e.Id, reason, message);
        rules.OnStateChanged(e.Id, from, CarryPhase.Settling, PoseOf(e));
    }

    private string? DetectSupport(Entry e)
    {
        Vector3 myHalf = RotatedHalfExtents(e.Rotation, e.Half);
        float myFootY = e.Centre.Y - myHalf.Y;
        string? best = null;
        float bestTop = float.NegativeInfinity;

        for (int i = 0; i < entries.Count; i++)
        {
            Entry other = entries[i];
            if (ReferenceEquals(other, e) || other.Phase == CarryPhase.Held) continue;
            if (other.Spot.Place != e.Spot.Place && !places.Together(other.Spot.Place, e.Spot.Place)) continue;
            Vector3 oHalf = RotatedHalfExtents(other.Rotation, other.Half);
            float oTop = other.Centre.Y + oHalf.Y;
            if (MathF.Abs(myFootY - oTop) <= SupportTolerance
                && MathF.Abs(e.Centre.X - other.Centre.X) <= myHalf.X + oHalf.X + HorizontalTouchMargin
                && MathF.Abs(e.Centre.Z - other.Centre.Z) <= myHalf.Z + oHalf.Z + HorizontalTouchMargin
                && oTop > bestTop)
            {
                bestTop = oTop;
                best = other.Id;
            }
        }
        return best;
    }

    private void WakeSupportedBy(string supportId, Vector3 oldCentre, Vector3 oldHalf)
    {
        wakeQueue.Clear();
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.Phase != CarryPhase.Settled) continue;
            if (string.Equals(e.SupportId, supportId, StringComparison.Ordinal))
            {
                wakeQueue.Add(i);
                continue;
            }
            Vector3 half = RotatedHalfExtents(e.Rotation, e.Half);
            float footY = e.Centre.Y - half.Y;
            float supportTopY = oldCentre.Y + oldHalf.Y;
            if (MathF.Abs(footY - supportTopY) <= SupportTolerance
                && MathF.Abs(e.Centre.X - oldCentre.X) <= half.X + oldHalf.X + HorizontalTouchMargin
                && MathF.Abs(e.Centre.Z - oldCentre.Z) <= half.Z + oldHalf.Z + HorizontalTouchMargin)
            {
                wakeQueue.Add(i);
            }
        }
        for (int q = 0; q < wakeQueue.Count; q++) WakeToSettling(entries[wakeQueue[q]]);
    }

    private void WakeToSettling(Entry e)
    {
        if (e.Phase != CarryPhase.Settled) return;
        e.Phase = CarryPhase.Settling;
        e.SupportId = null;
        e.WakePending = true;
        dirty = true;
        rules.OnStateChanged(e.Id, CarryPhase.Settled, CarryPhase.Settling, PoseOf(e));
    }

    private Hands ResolveAvailableHands(ActorId carrier, Hands takes, out string? whyNot)
    {
        Hands busy = OccupiedHands(carrier);
        if (takes == Hands.Both)
        {
            if (busy != Hands.None || !rules.HandsAvailable(carrier, Hands.Both))
            {
                whyNot = "You need both hands free to lift it.";
                return Hands.None;
            }
            whyNot = null;
            return Hands.Both;
        }
        if (takes == Hands.Right || takes == Hands.Left)
        {
            if ((busy & takes) != 0)
            {
                whyNot = "Your hands are full.";
                return Hands.None;
            }
            if (!rules.HandsAvailable(carrier, takes))
            {
                whyNot = "Your hands are busy.";
                return Hands.None;
            }
            whyNot = null;
            return takes;
        }
        // Hands.None: either single hand may carry; check both carried occupancy and game availability.
        if ((busy & Hands.Right) == 0 && rules.HandsAvailable(carrier, Hands.Right))
        {
            whyNot = null;
            return Hands.Right;
        }
        if ((busy & Hands.Left) == 0 && rules.HandsAvailable(carrier, Hands.Left))
        {
            whyNot = null;
            return Hands.Left;
        }
        whyNot = busy == Hands.Both ? "Your hands are full." : "Your hands are busy.";
        return Hands.None;
    }

    private Entry? FindHeld(ActorId carrier, string? id)
    {
        if (id is not null)
            return TryFind(id, out Entry? named) && named.Phase == CarryPhase.Held && named.Carrier == carrier ? named : null;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.Phase == CarryPhase.Held && e.Carrier == carrier) return e;
        }
        return null;
    }

    private bool TryFind(string id, out Entry entry)
    {
        if (id is not null && byId.TryGetValue(id, out int idx))
        {
            entry = entries[idx];
            return true;
        }
        entry = null!;
        return false;
    }

    private void EnsureBody(Entry e, bool sleeping)
    {
        if (e.Body is not null) return;
        world ??= dynamics.CreateWorld(new DynamicsWorldConfig(new Vector3(0, -tuning.Gravity, 0)));
        Transform pose = new(e.Centre, e.Rotation, Vector3.One);
        e.Body = dynamics.CreateCuboidBody(new DynamicsCreateCuboidBodyRequest(world,
            new DynamicsCuboidBodyConfig(pose, e.Half, BodyProperties(e, sleeping))));
        byBodyHandle[HandleOf(e.Body)] = byId[e.Id];
    }

    private void DisposeBody(Entry e)
    {
        if (e.Body is null) return;
        byBodyHandle.Remove(HandleOf(e.Body));
        e.Body.Dispose();
        e.Body = null;
    }

    private static ulong HandleOf(DynamicsBody body) => ((DynamicsBodyReference)body).Value;

    private void ClearBodies()
    {
        for (int i = 0; i < entries.Count; i++) DisposeBody(entries[i]);
        byBodyHandle.Clear();
    }

    private DynamicsBodyProperties BodyProperties(Entry e, bool sleeping)
    {
        float friction = e.Spec.Friction >= 0f ? e.Spec.Friction : tuning.Friction;
        float restitution = e.Spec.Restitution >= 0f ? e.Spec.Restitution : tuning.Restitution;
        float linDamp = e.Spec.LinearDamping >= 0f ? e.Spec.LinearDamping : tuning.LinearDamping;
        float angDamp = e.Spec.AngularDamping >= 0f ? e.Spec.AngularDamping : tuning.AngularDamping;
        return new DynamicsBodyProperties(
            e.Mass,
            default,
            sleeping ? Vector3.Zero : e.LinearVelocity,
            sleeping ? Vector3.Zero : e.AngularVelocity,
            e.Spec.KeepUpright ? UprightLocks : default,
            linDamp,
            angDamp,
            1f,
            friction,
            restitution,
            tuning.CollisionGroup,
            tuning.CollisionMask,
            true,
            sleeping,
            true,
            new DynamicsSleepThresholds(tuning.SleepSpeed, tuning.SleepSeconds));
    }

    private void SyncThingsPose(Entry e)
    {
        if (things is null) return;
        things.SyncCarriedPose(e.Id, e.Spot, held: e.Phase == CarryPhase.Held, settled: e.Phase == CarryPhase.Settled);
    }

    private bool IsBlockedByBarrier(Vector3 eye, Vector3 nearest, Vector3 centre, string selfId)
    {
        Vector3 toNearest = nearest - eye;
        float len = toNearest.Length();
        if (len <= 0.02f) return false;
        Vector3 target = eye + toNearest * ((len - 0.02f) / len);
        barriers.Clear(Reaching.Hand, eye, target, out SpatialHit hit);
        if (!hit.Present) return false;
        if (things is not null && things.TryGet(selfId, out Actor? actor) && hit.Kind == SpatialHitKind.Entity && hit.Entity == actor.Entity.Value)
            return false;

        Vector3 toCentre = centre - eye;
        float cLen = toCentre.Length();
        if (cLen <= 0.02f) return false;
        barriers.Clear(Reaching.Hand, eye, eye + toCentre * ((cLen - 0.02f) / cLen), out SpatialHit hitCentre);
        return hitCentre.Present;
    }

    private Spot NormalizeSpot(in Spot spot)
    {
        try { return places.Innermost(spot); }
        catch { return spot; }
    }

    private Spot ToSpot(string place, Vector3 sceneFoot, float yaw)
    {
        Vector3 local = sceneFoot - places.SceneOffset(place);
        return NormalizeSpot(new Spot(place, local, yaw));
    }

    private Vector3 ScenePoint(in Spot spot) => places.SceneOffset(spot.Place) + spot.Feet;

    private CarryPose PoseOf(Entry e)
    {
        Vector3 centre = e.Body is not null ? e.Centre
            : places.GroundAt(e.Spot) == Ground.Ready ? FootToCentre(ScenePoint(e.Spot), e.Rotation, e.Half)
            : FootToCentre(e.Spot.Feet, e.Rotation, e.Half);
        Vector3 foot = CentreToFoot(centre, e.Rotation, e.Half);
        return new CarryPose(
            e.Id,
            e.Phase,
            e.Spot,
            centre,
            foot,
            e.Rotation,
            e.LinearVelocity,
            e.AngularVelocity,
            e.Half,
            e.Mass,
            e.Body is not null,
            e.Phase == CarryPhase.Settled,
            e.Carrier,
            e.OccupiedHands,
            e.SupportId,
            e.LiftedFrom);
    }

    private void AddAction(ref int count, in DynamicsAction action)
    {
        if (count >= actionBuffer.Length) Array.Resize(ref actionBuffer, actionBuffer.Length * 2);
        actionBuffer[count++] = action;
    }

    private void EnsureSimCapacity(int needed)
    {
        if (needed <= bodyBuffer.Length) return;
        int next = Math.Max(needed, bodyBuffer.Length * 2);
        Array.Resize(ref bodyBuffer, next);
        Array.Resize(ref simEntryBuffer, next);
        Array.Resize(ref factBuffer, next);
        Array.Resize(ref worldFactBuffer, next);
    }

    private static int FindHand(ReadOnlySpan<CarryHand> hands, ActorId carrier)
    {
        for (int i = 0; i < hands.Length; i++) if (hands[i].Carrier == carrier) return i;
        return -1;
    }

    private static bool IsWithin(Vector3 point, ReadOnlySpan<CarryHand> hands, float radiusSq)
    {
        for (int i = 0; i < hands.Length; i++)
            if (Vector3.DistanceSquared(point, hands[i].Feet) <= radiusSq) return true;
        return false;
    }

    private static Vector3 ClampHalf(Vector3 half) =>
        new(MathF.Max(MathF.Abs(half.X), MinHalfExtent), MathF.Max(MathF.Abs(half.Y), MinHalfExtent), MathF.Max(MathF.Abs(half.Z), MinHalfExtent));

    private static Vector3 RotatedHalfExtents(Quaternion rot, Vector3 half) =>
        Vector3.Abs(Vector3.Transform(Vector3.UnitX, rot)) * half.X
        + Vector3.Abs(Vector3.Transform(Vector3.UnitY, rot)) * half.Y
        + Vector3.Abs(Vector3.Transform(Vector3.UnitZ, rot)) * half.Z;

    private static Vector3 FootToCentre(Vector3 foot, Quaternion rot, Vector3 half) =>
        foot + Vector3.UnitY * RotatedHalfExtents(rot, half).Y;

    private static Vector3 CentreToFoot(Vector3 centre, Quaternion rot, Vector3 half) =>
        centre - Vector3.UnitY * RotatedHalfExtents(rot, half).Y;

    private static Quaternion YawQuaternion(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw);

    private static float YawOf(Quaternion rot)
    {
        Vector3 forward = Vector3.Transform(-Vector3.UnitZ, rot);
        return Facing.Yaw(forward);
    }

    private static Vector3 NormalizeOrForward(Vector3 way, float yaw) =>
        way.LengthSquared() > 1e-6f ? Vector3.Normalize(way) : Facing.Forward(yaw);

    private static float QuaternionAngle(Quaternion a, Quaternion b)
    {
        float dot = Math.Clamp(MathF.Abs(Quaternion.Dot(a, b)), 0f, 1f);
        return 2f * MathF.Acos(dot);
    }

    private static Vector3 NearestPointOnBox(Vector3 centre, Quaternion rot, Vector3 half, Vector3 point)
    {
        Quaternion inv = Quaternion.Conjugate(rot);
        Vector3 local = Vector3.Transform(point - centre, inv);
        Vector3 clamped = Vector3.Clamp(local, -half, half);
        return centre + Vector3.Transform(clamped, rot);
    }

    private static bool RayIntersectsBox(Vector3 origin, Vector3 dir, float maxDist, Vector3 centre, Quaternion rot, Vector3 half, out float distance, out Vector3 normal)
    {
        distance = 0f;
        normal = Vector3.UnitY;
        Quaternion inv = Quaternion.Conjugate(rot);
        Vector3 o = Vector3.Transform(origin - centre, inv);
        Vector3 d = Vector3.Transform(dir, inv);

        float tMin = 0f;
        float tMax = maxDist;
        int hitAxis = -1;
        float hitSign = 1f;

        for (int axis = 0; axis < 3; axis++)
        {
            float da = d[axis];
            float oa = o[axis];
            float ha = half[axis];
            if (MathF.Abs(da) < 1e-6f)
            {
                if (oa < -ha || oa > ha) return false;
            }
            else
            {
                float invD = 1f / da;
                float t1 = (-ha - oa) * invD;
                float t2 = (ha - oa) * invD;
                float sign = -1f;
                if (t1 > t2)
                {
                    (t1, t2) = (t2, t1);
                    sign = 1f;
                }
                if (t1 > tMin)
                {
                    tMin = t1;
                    hitAxis = axis;
                    hitSign = sign;
                }
                if (t2 < tMax) tMax = t2;
                if (tMin > tMax) return false;
            }
        }

        if (hitAxis < 0)
        {
            // Ray starts inside box.
            distance = 0f;
            normal = dir.LengthSquared() > 1e-6f ? -Vector3.Normalize(dir) : Vector3.UnitY;
            return true;
        }
        distance = tMin;
        Vector3 localN = hitAxis == 0 ? new(hitSign, 0, 0) : hitAxis == 1 ? new(0, hitSign, 0) : new(0, 0, hitSign);
        normal = Vector3.Normalize(Vector3.Transform(localN, rot));
        return true;
    }
}
