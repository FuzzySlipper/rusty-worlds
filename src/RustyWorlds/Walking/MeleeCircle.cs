using System.Numerics;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <summary>
/// The melee circle's numbers. Its ring stands just inside a melee attacker's reach from its target, or where their
/// bodies meet if that is further. Each slot on it spans the attacker's body and <see cref="Gap"/>. The waiting ring
/// stands one body and <see cref="WaitMargin"/> outside it.
/// </summary>
/// <param name="Slots">The most attackers one target has in its circle at once, however many bodies would fit.</param>
/// <param name="Gap">Room left between two attackers' bodies in the circle, and between a waiting body and the circle, in metres.</param>
/// <param name="WaitMargin">How much further than the circle's outer edge a waiting attacker stands, in metres.</param>
/// <param name="Approach">How far beyond the waiting ring, or the queue on it, an attacker still claims a turn; one further off is simply on its way, in metres.</param>
/// <param name="KeepPace">How far a standing waiter's place on the ring moves away before it walks after it, in metres.</param>
/// <param name="PatienceSeconds">How long a slot holder may go without its target in reach before it gives the slot up to one waiting.</param>
public sealed record MeleeCircleTuning(int Slots, float Gap, float WaitMargin, float Approach, float KeepPace, float PatienceSeconds)
{
    /// <summary>
    /// When true and <see cref="MeleeClaim.TargetForward"/> is supplied, an attacker picking a new slot prefers a free
    /// reachable slot in front of the target rather than behind them, without shuffling an already-held slot when the
    /// target turns.
    /// </summary>
    public bool PreferInFront { get; init; }

    public MeleeCircleTuning Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Slots, 1);
        foreach ((float value, string name) in new[] { (Gap, nameof(Gap)), (WaitMargin, nameof(WaitMargin)), (Approach, nameof(Approach)) })
            if (!float.IsFinite(value) || value < 0f) throw new ArgumentOutOfRangeException(name);
        if (!float.IsFinite(KeepPace) || KeepPace <= 0f) throw new ArgumentOutOfRangeException(nameof(KeepPace));
        if (!float.IsFinite(PatienceSeconds) || PatienceSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(PatienceSeconds));
        return this;
    }
}

/// <summary>A body in a melee: who it is, where its feet stand and how far it reaches about them across the floor.</summary>
public readonly record struct MeleeBody(ulong Id, Vector3 Feet, float Radius);

/// <summary>
/// An attacker's claim to a turn, made every update while it is near its target. <paramref name="InReach"/> says whether
/// its strike reaches the target now, which keeps a holder's patience. <paramref name="MeasuredShort"/> is how much
/// nearer the strike's distance is measured than the two bodies' feet stand apart (a sight line from one body's front to
/// the other's side), so the slot stands where that distance is within <paramref name="Reach"/>.
/// </summary>
public readonly record struct MeleeClaim(MeleeBody Attacker, MeleeBody Target, float Reach, bool InReach, ulong Step, float Seconds, float MeasuredShort = 0f)
{
    /// <summary>
    /// The end of an opening it strikes from, or goes to, beside another at the other end; none, it takes a place on the ring. It has its
    /// slot there if nobody else's body is in it.
    /// </summary>
    public Vector3? At { get; init; }

    /// <summary>
    /// Which way the target faces across the floor (horizontal vector), used when <see cref="MeleeCircleTuning.PreferInFront"/>
    /// is enabled so new slots prefer the target's front side. Ignored when null or zero horizontally.
    /// </summary>
    public Vector3? TargetForward { get; init; }

    /// <summary>
    /// Optional preferred angle around the target (in radians, matching <see cref="MathF.Atan2"/> on Z, X) for coordinated
    /// group positioning such as flanking or covering. Null keeps the attacker's own bearing.
    /// </summary>
    public float? PreferredBearing { get; init; }

    /// <summary>
    /// When true, places the attacker on the waiting ring instead of taking a close melee slot (for example a group member
    /// holding ready as <c>Next</c>).
    /// </summary>
    public bool WaitOnly { get; init; }
}

public enum MeleeTurnKind
{
    /// <summary>
    /// Not at the fight yet: too far off to need a turn, or with a wall or closed ground all along its side of the target.
    /// It closes in as it would with no circle, by whatever way there is.
    /// </summary>
    OnItsWay,
    /// <summary>It holds a slot in its target's circle: it may close in and strike.</summary>
    Slot,
    /// <summary>The circle has no slot for it: it keeps to its place on the waiting ring and does not strike.</summary>
    Wait,
}

/// <summary>
/// One attacker's turn in its target's melee. For a slot, <see cref="Point"/> is the slot's place on the circle, or where
/// the attacker stands when it strikes from there and the circle has no ground; for a wait, its place on the waiting ring
/// and whether it stands there.
/// </summary>
public readonly record struct MeleeTurn(MeleeTurnKind Kind, Vector3 Point, bool Standing = false);

/// <summary>
/// Who may close in on a target and strike, and where the others stand. <see cref="MeleeCircle"/> is the one Worlds
/// offers; a game with its own rule gives its pursuers that instead.
/// </summary>
public interface IMeleeTurns
{
    /// <summary>This update's turn for an attacker near its target.</summary>
    MeleeTurn Claim(in MeleeClaim claim);

    /// <summary>Lets an attacker go: it changed target, died, fled or lost it.</summary>
    void Release(ulong attacker);

    /// <summary>
    /// No way leads an attacker to the place of its turn. True when its next claim won't be answered with that place, so that a way to the
    /// next is looked for at once. Otherwise it waits before it asks again, as with any goal it has no way to.
    /// </summary>
    bool NoWay(ulong attacker) => false;
}

/// <summary>
/// The melee circle, or "kung fu circle". Each melee target has a few slots around it, and an attacker must hold one to
/// close in and strike. The rest stand on a waiting ring outside the circle, keep pace with the fight and face it, and
/// never press through.
/// <list type="bullet">
/// <item>Slots stand on a ring where a holder's strike, measured as its attack measures it, is within its reach, and a
/// slot covers the arc its holder's body spans there. Slots on the ring never overlap, and there are no more than
/// <see cref="MeleeCircleTuning.Slots"/> of them. One the ground does not allow (a wall, a ledge, a corridor's sides)
/// is never handed out, so a corridor fight lines up. An attacker whose strike already reaches the target from where it
/// stands has its slot there.</item>
/// <item>One that already strikes from where it stands and has nowhere to wait, as in a doorway, has a free turn there
/// too, beside a holder but not behind one. Without a turn it would only keep the others out.</item>
/// <item>An attacker near its target as a straight line goes, but with no ground to strike or wait on anywhere on its side,
/// is on its way still: it comes round the rock or the wall between them, and takes its turn once it is there.</item>
/// <item>A holder gives its slot up when it changes target, stops claiming (it died, fled, or was removed), is knocked
/// or left further off than the waiting ring and <see cref="MeleeCircleTuning.Approach"/>, or goes
/// <see cref="MeleeCircleTuning.PatienceSeconds"/> without reaching its target while another waits; then it takes no
/// slot again while another waits that can reach one.</item>
/// <item>A holder that finds no way to its slot, as over a ledge or behind a rail, gives it up at once, and has another place for the next
/// 120 steps: none behind that one on the same side, which it could reach only by a long way round.</item>
/// <item>A freed slot goes to the waiter nearest the target.</item>
/// </list>
/// A claim is made every update by every melee attacker near its target; one that stops claiming is let go a few steps
/// later. Nothing here is worth saving: the turns settle again within a second.
/// </summary>
public sealed class MeleeCircle : IMeleeTurns
{
    private static readonly Part timedAs = new("a place to strike from");

    private readonly MeleeCircleTuning tuning;
    private readonly Func<MeleeBody, Vector3, float, bool> reachable;
    private readonly Dictionary<ulong, Ring> rings = [];
    private readonly Dictionary<ulong, Claimant> claimants = [];
    private readonly List<Barred> barred = [];
    // The arcs about one target that a claim now being settled keeps clear of.
    private TakenArc[] arcs = new TakenArc[16];

    /// <summary>How many steps after its last claim a holder or waiter is let go, as one that died, fled or was removed.</summary>
    private const ulong StaleSteps = 30;

    /// <summary>How far apart the arcs the circle tries for a free slot are, in radians, and how many that makes either way.</summary>
    private const float SearchStep = MathF.PI / 36f;
    private const int SearchSteps = 36;

    /// <summary>How far clear of a taken arc a place beside it stands, in radians, so neighbours never quite touch.</summary>
    private const float EdgeSlack = MathF.PI / 180f;

    /// <summary>How many bands the waiting ring has, each a body further out than the last, before a waiter has no place kept for it.</summary>
    private const int Bands = 6;

    /// <summary>How far inside its reach a slot stands, so a holder there reaches its target however its strike is measured.</summary>
    private const float StandIn = .9f;

    /// <summary>How far apart the points checked along the circle on the way round to a slot are, in radians.</summary>
    private const float AroundStep = MathF.PI / 8f;

    /// <summary>
    /// How far one with no ground on its side of the target moves about it before the ground is looked at again, in metres,
    /// and how many steps it is looked at again after if it doesn't: a door may have opened.
    /// </summary>
    private const float LookAgainWithin = .25f;
    private const ulong LookAgainAfter = 15;

    /// <summary>For how many steps an attacker isn't given a place again that it found no way to, unless its target has moved this far meanwhile, in metres.</summary>
    private const ulong BarredFor = 120;
    private const float BarredWithin = .5f;

    /// <summary>
    /// How much nearer an attacker that is not yet in reach must stand to take a slot that was just handed out in the same step
    /// to a holder further off, in metres, so turns do not go to and fro when two are about as near.
    /// </summary>
    private const float TakeMargin = 1f;

    /// <param name="tuning">The circle's numbers.</param>
    /// <param name="reachable">
    /// Whether a body of a radius may stand at a slot (the point) and strike its target there: ground the grid holds,
    /// with no wall between them and room for the body on either side; the target's own body walls nothing.
    /// </param>
    public MeleeCircle(MeleeCircleTuning tuning, Func<MeleeBody, Vector3, float, bool> reachable)
    {
        this.tuning = (tuning ?? throw new ArgumentNullException(nameof(tuning))).Validate();
        this.reachable = reachable ?? throw new ArgumentNullException(nameof(reachable));
    }

    private sealed class Ring
    {
        internal readonly Dictionary<ulong, Hold> Holders = [];
        internal readonly Dictionary<ulong, Waiter> Waiters = [];
        /// <summary>Where the target stood at the last claim.</summary>
        internal Vector3 Target;
        /// <summary>
        /// Sectors of a band (0..Bands-1) or the slot ring (-1) already found to have no free reachable arc in this step,
        /// so later waiters behind the same taken arcs do not keep re-asking about the ground behind a wall or shut door.
        /// </summary>
        internal ulong FullStep;
        internal Vector3 FullTarget;
        internal FullSector[] Full = new FullSector[16];
        internal int FullCount;

        internal void ResetStep(ulong step, Vector3 target)
        {
            if (FullStep == step && FullTarget == target) return;
            (FullStep, FullTarget, FullCount) = (step, target, 0);
        }

        internal void ClearFull(int band)
        {
            for (int i = FullCount - 1; i >= 0; i--)
                if (Full[i].Band == band) Full[i] = Full[--FullCount];
        }

        internal void AddFull(in FullSector sector)
        {
            if (FullCount == Full.Length) Array.Resize(ref Full, FullCount * 2);
            Full[FullCount++] = sector;
        }

        internal bool IsFull(int band, float radius, float body, float bearing, float distance, ulong id)
        {
            for (int i = 0; i < FullCount; i++)
            {
                ref readonly FullSector entry = ref Full[i];
                if (entry.Band != band || MathF.Abs(entry.Radius - radius) > 1e-4f || body < entry.Body - 1e-4f) continue;
                if (band >= 0 && !Nearer(entry.Distance, entry.Id, distance, id)) continue;
                if (entry.FullCircle) return true;
                float turn = Difference(bearing, entry.Bearing);
                if (turn > -entry.LeftStop && turn < entry.RightStop) return true;
            }
            return false;
        }
    }

    private readonly record struct FullSector(int Band, float Radius, float Body, float Bearing, float LeftStop, float RightStop, bool FullCircle, float Distance, ulong Id);

    private readonly record struct TakenArc(float Angle, float HalfWidth, bool Fresh = false);

    /// <summary>
    /// Whose turn an attacker claims, and where it stood from them when its side of them was last found to have no ground,
    /// which holds until a step.
    /// </summary>
    private readonly record struct Claimant(ulong Target, Vector3 Offset, ulong Until);

    private readonly record struct Arc(float Angle, float HalfWidth);

    /// <summary>A place an attacker found no way to, where its target stood then, and until when it isn't given it again.</summary>
    private readonly record struct Barred(ulong Attacker, Arc Arc, Vector3 Target, ulong Until);

    /// <summary>
    /// A holder: its arc, when it last claimed and how long it has gone without its target in reach, where it stood
    /// from its target then and how wide it is, whether it has its slot only because it strikes from there, though its
    /// arc may be another's too, the step it first took this hold, and whether it has reached its target during this hold.
    /// </summary>
    private readonly record struct Hold(Arc Arc, ulong Step, float Unreached, Vector3 Offset, float Radius, bool Squeezed, ulong TookAt, bool EverReached);

    /// <summary>
    /// A waiter: how far off it is, when it last claimed, whether it stands, its place (an arc on a band of the waiting
    /// ring), whether it found no slot it could reach while one was free, so it gives way to the waiters behind it,
    /// whether it lost its slot for want of patience, so it takes none again while another waits, and whether its strike
    /// reaches the target now.
    /// </summary>
    private readonly record struct Waiter(float Distance, ulong Step, bool Standing, Arc Arc, int Band, bool Shut, bool Yielded, bool InReach, float Body);

    public MeleeTurn Claim(in MeleeClaim claim)
    {
        using Timing timing = timedAs.Time();
        if (!float.IsFinite(claim.Reach) || claim.Reach <= 0f) throw new ArgumentOutOfRangeException(nameof(claim), "A reach is finite and more than nothing.");
        if (!float.IsFinite(claim.MeasuredShort)) throw new ArgumentOutOfRangeException(nameof(claim), "MeasuredShort is finite.");
        if (claim.PreferredBearing is float preferred && !float.IsFinite(preferred)) throw new ArgumentOutOfRangeException(nameof(claim), "PreferredBearing is finite.");
        (MeleeBody attacker, MeleeBody target, ulong step) = (claim.Attacker, claim.Target, claim.Step);
        if (!claimants.TryGetValue(attacker.Id, out Claimant known) || known.Target != target.Id)
        {
            Release(attacker.Id);
            claimants[attacker.Id] = known = new(target.Id, default, 0);
        }
        if (!rings.TryGetValue(target.Id, out Ring? ring)) rings[target.Id] = ring = new();
        ring.Target = target.Feet;
        Prune(ring, step);
        ring.ResetStep(step, target.Feet);
        for (int i = barred.Count - 1; i >= 0; i--)
            if (barred[i].Until <= step || barred[i].Attacker == attacker.Id && Bodies.Planar(barred[i].Target - target.Feet) > BarredWithin) barred.RemoveAt(i);

        // Where the strike, as it is measured, is just within reach, and never closer than the bodies keep apart.
        float radius = MathF.Max(claim.Reach * StandIn + claim.MeasuredShort, target.Radius + attacker.Radius + tuning.Gap);
        float waiting = radius + 2f * attacker.Radius + tuning.Gap + tuning.WaitMargin;
        Vector3 offset = (attacker.Feet - target.Feet) with { Y = 0f };
        float distance = offset.Length();
        float bearing = distance > .0001f ? MathF.Atan2(offset.Z, offset.X) : Bodies.ApartAngle(attacker.Id);
        float searchBearing = claim.PreferredBearing ?? bearing;
        float? frontAngle = claim.PreferredBearing is null && tuning.PreferInFront ? FrontAngle(claim.TargetForward) : null;
        float halfWidth = HalfWidth(attacker, radius);

        // One further off than the waiting ring's outermost queue and Approach is on its way; a holder knocked or left
        // that far off from the waiting ring itself has lost its turn.
        bool holds = ring.Holders.TryGetValue(attacker.Id, out Hold held);
        bool waited = ring.Waiters.TryGetValue(attacker.Id, out Waiter was);
        if (distance > (holds ? waiting : Band(waiting, attacker, Queue(ring, attacker.Id))) + tuning.Approach)
        {
            Leave(ring, attacker.Id);
            return new(MeleeTurnKind.OnItsWay, attacker.Feet);
        }
        if (step < known.Until && !claim.InReach && Vector3.DistanceSquared(offset, known.Offset) <= LookAgainWithin * LookAgainWithin)
            return new(MeleeTurnKind.OnItsWay, attacker.Feet);
        // One that lost its slot for want of patience takes none again while another claiming now waits for one it can reach.
        bool yielded = waited && was.Yielded;
        bool ground = false;
        if (claim.WaitOnly && holds)
        {
            ring.Holders.Remove(attacker.Id);
            ring.ClearFull(-1);
            holds = false;
        }
        // Whoever strikes from a doorway stands before those behind it, and none of them strikes through it, wherever else
        // it has a place: it has no turn while it stands there, and gives way to the next.
        bool behind = !claim.WaitOnly && claim.InReach && Behind(ring, attacker.Id, offset, squeezed: true);
        if (behind)
        {
            if (ring.Holders.Remove(attacker.Id)) ring.ClearFull(-1);
        }
        else if (holds)
        {
            float unreached = claim.InReach ? 0f : held.Unreached + claim.Seconds;
            ring.Holders.Remove(attacker.Id);
            if (unreached > tuning.PatienceSeconds && ring.Waiters.Count > (waited ? 1 : 0))
            {
                ring.ClearFull(-1);
                yielded = true;
                // Its slot was in the way of others perhaps, so everyone who waits may try again.
                foreach ((ulong id, Waiter waiter) in ring.Waiters) ring.Waiters[id] = waiter with { Shut = false };
            }
            else
            {
                bool keepHeld = claim.At is null && !held.Squeezed && Reaches(target, held.Arc.Angle, radius, attacker.Radius)
                    && (claim.PreferredBearing is not float prefHold || MathF.Abs(Difference(held.Arc.Angle, prefHold)) <= MathF.PI * .25f);
                (Arc Arc, Vector3 Point)? kept = keepHeld
                    ? (new(held.Arc.Angle, halfWidth), OnRing(target, held.Arc.Angle, radius)) : Slot(ring, claim, searchBearing, radius, halfWidth, ref ground, frontAngle: frontAngle);
                if (kept is var (arc, point))
                {
                    if (arc != held.Arc) ring.ClearFull(-1);
                    ring.Holders[attacker.Id] = new(arc, step, unreached, offset, attacker.Radius, false, held.TookAt, held.EverReached || claim.InReach);
                    return new(MeleeTurnKind.Slot, point);
                }
                ring.ClearFull(-1);
            }
        }
        yielded = yielded && AnotherWaits(ring, attacker.Id, step);
        bool shut = behind;
        if (!claim.WaitOnly && !holds && !behind && !yielded
            // One that has an end of an opening is the nearest to that, whoever is nearer the target.
            && (claim.At is not null || Nearest(ring, attacker.Id, distance, claim.InReach, step)))
        {
            if (ring.Holders.Count < tuning.Slots && Slot(ring, claim, searchBearing, radius, halfWidth, ref ground, frontAngle: frontAngle) is var (arc, point))
            {
                if (ring.Waiters.Remove(attacker.Id, out Waiter prevWaiter) && prevWaiter.Band < Bands) ring.ClearFull(prevWaiter.Band);
                ring.Holders[attacker.Id] = new(arc, step, 0f, offset, attacker.Radius, false, step, claim.InReach);
                ring.ClearFull(-1);
                return new(MeleeTurnKind.Slot, point);
            }
            if (TryTakeSlot(ring, claim, searchBearing, radius, halfWidth, distance, ref ground, frontAngle, out ulong victim, out (Arc Arc, Vector3 Point) taken))
            {
                ring.Holders.Remove(victim);
                if (ring.Waiters.Remove(attacker.Id, out Waiter prevWaiter) && prevWaiter.Band < Bands) ring.ClearFull(prevWaiter.Band);
                ring.Holders[attacker.Id] = new(taken.Arc, step, 0f, offset, attacker.Radius, false, step, claim.InReach);
                ring.ClearFull(-1);
                return new(MeleeTurnKind.Slot, taken.Point);
            }
            if (ring.Holders.Count < tuning.Slots)
            {
                if (!ground && !claim.InReach) return ComesRound(ring, claim, offset);
                // Others stand before every free slot it could reach from where it stands: the next waiter may try.
                shut = true;
            }
        }

        // No slot: a place on the waiting ring, the free arc nearest the way it stands beside the places of those
        // waiting nearer the target. With the ring full, or walls about it (a corridor), the next band out, so a queue
        // lines up nearest first. It stands once there and walks again only when its place has moved off by KeepPace,
        // so it doesn't shuffle with every step the target takes.
        ring.Waiters.Remove(attacker.Id);
        // One that had a place a step ago has ground there. It is looked at once no place is left for it.
        ground = waited && was.Band < Bands;
        (Arc its, int band) = Place(ring, target, attacker, searchBearing, waiting, distance, step, ref ground);
        if (band == Bands && !ground && !claim.InReach)
        {
            if (waited && was.Band < Bands) ring.ClearFull(was.Band);
            return ComesRound(ring, claim, offset);
        }
        if (!claim.WaitOnly && band == Bands && claim.InReach && ring.Holders.Count < tuning.Slots && !Behind(ring, attacker.Id, offset))
        {
            // It reaches its target and has nowhere to wait, as in a doorway. Without a turn it would only stand in the way
            // of the rest, so it strikes from there, though the arc is another's who may strike from elsewhere.
            if (waited && was.Band < Bands) ring.ClearFull(was.Band);
            ring.Holders[attacker.Id] = new(new(bearing, halfWidth), step, 0f, offset, attacker.Radius, true, step, true);
            ring.ClearFull(-1);
            return new(MeleeTurnKind.Slot, attacker.Feet);
        }
        // Past the last band it has no place kept: it waits where it stands.
        Vector3 place = band < Bands ? OnRing(target, its.Angle, Band(waiting, attacker, band)) : attacker.Feet;
        float off = Bodies.Planar(attacker.Feet - place);
        bool standing = waited && was.Standing
            ? off <= tuning.KeepPace && distance >= radius + attacker.Radius
            : off <= tuning.KeepPace * .25f;
        ring.Waiters[attacker.Id] = new(distance, step, standing, its, band, shut || claim.WaitOnly, yielded, claim.InReach, attacker.Radius);
        if (!waited || was.Band != band || was.Arc != its)
        {
            if (waited && was.Band < Bands) ring.ClearFull(was.Band);
            if (band < Bands) ring.ClearFull(band);
        }
        return new(MeleeTurnKind.Wait, place, standing);
    }

    public void Release(ulong attacker)
    {
        if (!claimants.Remove(attacker, out Claimant claimant) || !rings.TryGetValue(claimant.Target, out Ring? ring)) return;
        Leave(ring, attacker);
        if (ring.Holders.Count == 0 && ring.Waiters.Count == 0) rings.Remove(claimant.Target);
    }

    public bool NoWay(ulong attacker)
    {
        if (!claimants.TryGetValue(attacker, out Claimant claimant) || !rings.TryGetValue(claimant.Target, out Ring? ring)
            || !ring.Holders.Remove(attacker, out Hold held)) return false;
        ring.ClearFull(-1);
        barred.Add(new(attacker, held.Arc, ring.Target, held.Step + BarredFor));
        return true;
    }

    /// <summary>Whether an attacker holds a slot in a target's circle.</summary>
    public bool Holds(ulong attacker, ulong target) => rings.TryGetValue(target, out Ring? ring) && ring.Holders.ContainsKey(attacker);

    /// <summary>Who holds slots in a target's circle.</summary>
    public IReadOnlyCollection<ulong> HoldersOf(ulong target) => rings.TryGetValue(target, out Ring? ring) ? ring.Holders.Keys : [];

    /// <summary>Who waits on a target's waiting ring.</summary>
    public IReadOnlyCollection<ulong> WaitingFor(ulong target) => rings.TryGetValue(target, out Ring? ring) ? ring.Waiters.Keys : [];

    /// <summary>
    /// An attacker with no ground on its side of the target isn't at the fight. It keeps no turn or place there, and is on
    /// its way until it has come round to where there is some.
    /// </summary>
    private MeleeTurn ComesRound(Ring ring, in MeleeClaim claim, Vector3 offset)
    {
        Leave(ring, claim.Attacker.Id);
        claimants[claim.Attacker.Id] = new(claim.Target.Id, offset, claim.Step + LookAgainAfter);
        return new(MeleeTurnKind.OnItsWay, claim.Attacker.Feet);
    }

    private static void Leave(Ring ring, ulong attacker)
    {
        if (ring.Holders.Remove(attacker)) ring.ClearFull(-1);
        if (ring.Waiters.Remove(attacker, out Waiter waiter) && waiter.Band < Bands) ring.ClearFull(waiter.Band);
    }

    /// <summary>Lets go of holders and waiters that stopped claiming: one that died, fled or was removed without a release.</summary>
    private static void Prune(Ring ring, ulong step)
    {
        // A dictionary may lose entries while it is walked.
        foreach ((ulong id, Hold hold) in ring.Holders)
            if (hold.Step + StaleSteps < step)
            {
                ring.Holders.Remove(id);
                ring.ClearFull(-1);
            }
        foreach ((ulong id, Waiter waiter) in ring.Waiters)
            if (waiter.Step + StaleSteps < step)
            {
                ring.Waiters.Remove(id);
                if (waiter.Band < Bands) ring.ClearFull(waiter.Band);
            }
    }

    /// <summary>The band one more waiter would stand on: the one past the outermost another stands on, up to the last.</summary>
    private static int Queue(Ring ring, ulong attacker)
    {
        int queue = 0;
        foreach ((ulong id, Waiter waiter) in ring.Waiters)
            if (id != attacker) queue = Math.Max(queue, waiter.Band + 1);
        return Math.Min(queue, Bands);
    }

    /// <summary>How far out a band of the waiting ring stands: each a body and the gap further than the last.</summary>
    private float Band(float waiting, MeleeBody attacker, int band) => waiting + band * (2f * attacker.Radius + tuning.Gap);

    /// <summary>Half the arc a body and the gap span on a ring.</summary>
    private float HalfWidth(MeleeBody attacker, float radius) => MathF.Asin(MathF.Min(1f, (attacker.Radius + tuning.Gap * .5f) / radius));

    /// <summary>
    /// A waiter's place: the free arc nearest its bearing, beside the places of those waiting nearer the target, on the
    /// innermost band with one. With none on any band, the band past the last, which keeps no place, and
    /// <paramref name="ground"/> says whether others have it, or there is no ground for one.
    /// </summary>
    private (Arc Arc, int Band) Place(Ring ring, MeleeBody target, MeleeBody attacker, float bearing, float waiting, float distance, ulong step, ref bool ground)
    {
        Span<TakenArc> taken = Room(ring.Waiters.Count);
        for (int band = 0; band < Bands; band++)
        {
            float radius = Band(waiting, attacker, band), halfWidth = HalfWidth(attacker, radius);
            if (ring.IsFull(band, radius, attacker.Radius, bearing, distance, attacker.Id))
            {
                ground = true;
                continue;
            }
            int count = 0;
            float maxDist = -1f;
            ulong maxId = 0;
            foreach ((ulong id, Waiter waiter) in ring.Waiters)
                if (waiter.Band == band && Nearer(waiter.Distance, id, distance, attacker.Id))
                {
                    taken[count++] = new(waiter.Arc.Angle, waiter.Arc.HalfWidth, waiter.Step == step && waiter.Body >= attacker.Radius - 1e-4f);
                    if (waiter.Distance > maxDist || waiter.Distance == maxDist && id > maxId)
                        (maxDist, maxId) = (waiter.Distance, id);
                }
            if (FreeArc(taken[..count], target, bearing, radius, halfWidth, attacker.Radius, ref ground, out float leftStop, out float rightStop, out bool fullCircle) is float angle)
                return (new(angle, halfWidth), band);
            if (ground && count > 0)
                ring.AddFull(new(band, radius, attacker.Radius, bearing, leftStop, rightStop, fullCircle, maxDist, maxId));
        }
        return (new(bearing, 0f), Bands);
    }

    /// <summary>
    /// A free slot for an attacker standing on its bearing, and the point to stand at: its end of an opening, one on the ring that the ground
    /// allows beside the holders', or, when it already strikes from there, where it stands. Without one,
    /// <paramref name="ground"/> says whether others have it, or there is no ground for one.
    /// </summary>
    private (Arc Arc, Vector3 Point)? Slot(Ring ring, in MeleeClaim claim, float bearing, float radius, float halfWidth, ref bool ground, ulong? ignore = null, float? frontAngle = null)
    {
        bool cacheable = claim.At is null && ignore is null && frontAngle is null && !HasBarred(claim.Attacker.Id);
        if (cacheable && ring.IsFull(-1, radius, claim.Attacker.Radius, bearing, 0f, 0))
        {
            ground = true;
            if (!claim.InReach) return null;
        }
        Span<TakenArc> taken = Room(ring.Holders.Count);
        int count = 0;
        foreach ((ulong id, Hold hold) in ring.Holders)
            if (id != ignore) taken[count++] = new(hold.Arc.Angle, hold.Arc.HalfWidth, hold.Step == claim.Step && !hold.Squeezed && hold.Radius >= claim.Attacker.Radius - 1e-4f);
        Span<TakenArc> held = taken[..count];
        // Two at the ends of an opening have no gap between them.
        if (claim.At is Vector3 at && (at - claim.Target.Feet) with { Y = 0f } is var off && off.Length() is var far && far > claim.Attacker.Radius)
        {
            Arc end = new(MathF.Atan2(off.Z, off.X), MathF.Max(0f, MathF.Asin(claim.Attacker.Radius / far) - EdgeSlack));
            if (!Taken(held, end.Angle, end.HalfWidth)) return (end, at);
        }
        if (cacheable && ring.IsFull(-1, radius, claim.Attacker.Radius, bearing, 0f, 0))
            return !Taken(held, bearing, halfWidth) ? (new(bearing, halfWidth), claim.Attacker.Feet) : null;
        if (frontAngle is float front)
        {
            bool frontGround = ground;
            if (FreeArc(held, claim.Target, bearing, radius, halfWidth, claim.Attacker.Radius, ref frontGround, out _, out _, out _, claim.Attacker.Id, front) is float frontFound)
            {
                ground = frontGround;
                return (new(frontFound, halfWidth), OnRing(claim.Target, frontFound, radius));
            }
        }
        if (FreeArc(held, claim.Target, bearing, radius, halfWidth, claim.Attacker.Radius, ref ground, out float leftStop, out float rightStop, out bool fullCircle, claim.Attacker.Id) is float angle)
            return (new(angle, halfWidth), OnRing(claim.Target, angle, radius));
        if (cacheable && ground && count > 0)
            ring.AddFull(new(-1, radius, claim.Attacker.Radius, bearing, leftStop, rightStop, fullCircle, 0f, 0));
        // The ring before it is no ground to stand on, so its place is not there.
        return claim.InReach && !Taken(held, bearing, halfWidth) ? (new(bearing, halfWidth), claim.Attacker.Feet) : null;
    }

    /// <summary>
    /// Lets an attacker already in reach (or clearly nearer by <see cref="TakeMargin"/>) take the slot of a holder that has
    /// never reached its target yet, starting from the furthest such holder whose removal frees a slot for this attacker.
    /// </summary>
    private bool TryTakeSlot(Ring ring, in MeleeClaim claim, float bearing, float radius, float halfWidth, float distance, ref bool ground, float? frontAngle, out ulong takenFrom, out (Arc Arc, Vector3 Point) slot)
    {
        float ceiling = float.PositiveInfinity;
        ulong lastId = ulong.MaxValue;
        while (true)
        {
            ulong? best = null;
            float bestDist = -1f;
            foreach ((ulong id, Hold hold) in ring.Holders)
            {
                if (hold.EverReached) continue;
                float holdDist = hold.Offset.Length();
                if (holdDist > ceiling || holdDist == ceiling && id >= lastId) continue;
                bool better = claim.InReach || hold.TookAt == claim.Step && holdDist > distance + TakeMargin;
                if (!better) continue;
                if (holdDist > bestDist || holdDist == bestDist && id > best)
                {
                    best = id;
                    bestDist = holdDist;
                }
            }
            if (best is not ulong victim)
            {
                (takenFrom, slot) = (0, default);
                return false;
            }
            if (Slot(ring, claim, bearing, radius, halfWidth, ref ground, ignore: victim, frontAngle: frontAngle) is var (arc, point))
            {
                takenFrom = victim;
                slot = (arc, point);
                return true;
            }
            (ceiling, lastId) = (bestDist, victim);
        }
    }

    /// <summary>
    /// Whether another holder's body stands between the target and an attacker that stands so far from it: any holder's, or
    /// only that of one squeezed in.
    /// </summary>
    private static bool Behind(Ring ring, ulong attacker, Vector3 offset, bool squeezed = false)
    {
        float length = offset.Length();
        if (length <= .0001f) return false;
        Vector3 way = offset / length;
        foreach ((ulong id, Hold hold) in ring.Holders)
        {
            if (id == attacker || squeezed && !hold.Squeezed) continue;
            float along = Vector3.Dot(hold.Offset, way);
            if (along > 0f && along < length && (hold.Offset - way * along).Length() < hold.Radius) return true;
        }
        return false;
    }

    /// <summary>Room to gather this many arcs in, kept from one claim to the next.</summary>
    private Span<TakenArc> Room(int count)
    {
        if (arcs.Length < count) arcs = new TakenArc[Math.Max(count, arcs.Length * 2)];
        return arcs.AsSpan(0, count);
    }

    private static bool Nearer(float distance, ulong id, float than, ulong thanId) => distance < than || distance == than && id < thanId;

    /// <summary>Whether another claiming now waits for a slot it can reach and hasn't given one up.</summary>
    private static bool AnotherWaits(Ring ring, ulong attacker, ulong step)
    {
        foreach ((ulong id, Waiter waiter) in ring.Waiters)
            if (id != attacker && waiter.Step + 1 >= step && !waiter.Yielded && !waiter.Shut) return true;
        return false;
    }

    /// <summary>
    /// Whether no other waiter claiming now has priority for a free slot (already in reach when this one isn't, or nearer
    /// the target among equals), bar one that found the free slots out of its reach or gave its own slot up for want of
    /// patience, so a free slot is this attacker's to take.
    /// </summary>
    private static bool Nearest(Ring ring, ulong attacker, float distance, bool inReach, ulong step)
    {
        foreach ((ulong id, Waiter waiter) in ring.Waiters)
            if (id != attacker && waiter.Step + 1 >= step && !waiter.Shut && !waiter.Yielded
                && (waiter.InReach && !inReach || waiter.InReach == inReach && Nearer(waiter.Distance, id, distance, attacker)))
                return false;
        return true;
    }

    /// <summary>
    /// The free arc nearest a bearing: wide enough for the body's half-width beside every held slot, on ground it may
    /// stand on and strike from, and with ground all along the circle from the bearing to it, so a slot behind the
    /// target in a corridor, which it could reach only through the target, is not handed out. Null when there is none.
    /// <paramref name="ground"/> turns true once there is ground for one, taken or not, and that is looked at no further.
    /// A slot is for somebody, and none that they found no way to counts.
    /// </summary>
    private float? FreeArc(ReadOnlySpan<TakenArc> taken, MeleeBody target, float bearing, float radius, float halfWidth, float body, ref bool ground, out float leftStop, out float rightStop, out bool fullCircle, ulong? slotFor = null, float? frontAngle = null)
    {
        Round round = new(this, taken, target, bearing, radius, body, ground, slotFor);
        // Every step round the circle, nearest first, and between them each place just beside a taken arc, so a gap
        // barely wide enough is found too.
        float tried = -1f;
        float? found = null;
        for (int step = 0; step <= SearchSteps && found is null && !round.Ended; step++)
        {
            float next = step * SearchStep;
            while (found is null && NearestEdge(taken, bearing, halfWidth, tried, next) is float edge)
            {
                found = Free(taken, ref round, edge, halfWidth, frontAngle) ? bearing + edge : Free(taken, ref round, -edge, halfWidth, frontAngle) ? bearing - edge : null;
                tried = MathF.Abs(edge);
            }
            found ??= Free(taken, ref round, next, halfWidth, frontAngle) ? bearing + next : step > 0 && Free(taken, ref round, -next, halfWidth, frontAngle) ? bearing - next : null;
            tried = next;
        }
        ground = round.Ground;
        (leftStop, rightStop, fullCircle) = (round.LeftStop, round.RightStop, round.FullCircle);
        return found;
    }

    /// <summary>The turn from a bearing to the place just beside a taken arc that is the smallest past one angle and short of another.</summary>
    private static float? NearestEdge(ReadOnlySpan<TakenArc> taken, float bearing, float halfWidth, float past, float shortOf)
    {
        float? nearest = null;
        foreach (TakenArc arc in taken)
            for (int side = -1; side <= 1; side += 2)
            {
                float turn = Difference(arc.Angle + side * (arc.HalfWidth + halfWidth + EdgeSlack), bearing), wide = MathF.Abs(turn);
                if (wide > past && wide < shortOf && (nearest is not float best || wide < MathF.Abs(best))) nearest = turn;
            }
        return nearest;
    }

    private static bool Free(ReadOnlySpan<TakenArc> taken, ref Round round, float turn, float halfWidth, float? frontAngle)
    {
        float angle = round.Bearing + turn;
        if (frontAngle is float front && MathF.Abs(Difference(angle, front)) >= MathF.PI * .5f - 1e-4f) return false;
        bool held = Taken(taken, angle, halfWidth);
        // Beside a held arc the ground is asked about only until some is found.
        return !(held && round.Ground) && round.Allows(turn) && !held;
    }

    private static float? FrontAngle(Vector3? forward)
    {
        if (forward is not Vector3 f) return null;
        float lengthSq = f.X * f.X + f.Z * f.Z;
        return lengthSq > 1e-8f ? MathF.Atan2(f.Z, f.X) : null;
    }

    private static bool Taken(ReadOnlySpan<TakenArc> taken, float angle, float halfWidth)
    {
        foreach (TakenArc arc in taken)
            if (MathF.Abs(Difference(angle, arc.Angle)) < halfWidth + arc.HalfWidth) return true;
        return false;
    }

    /// <summary>Whether an intermediate checkpoint lies inside an arc already verified reachable on this step.</summary>
    private static bool VerifiedTaken(ReadOnlySpan<TakenArc> taken, float angle)
    {
        foreach (TakenArc arc in taken)
            if (arc.Fresh && MathF.Abs(Difference(angle, arc.Angle)) <= arc.HalfWidth) return true;
        return false;
    }

    /// <summary>
    /// The ground round a target as one search for an arc goes out from a bearing, each turn further than the last. A body
    /// has to walk round the circle to its place, so past the first point along it with no ground there is none for it on
    /// that side, and nothing further that way is asked about.
    /// </summary>
    private ref struct Round(MeleeCircle circle, ReadOnlySpan<TakenArc> taken, MeleeBody target, float bearing, float radius, float body, bool ground, ulong? slotFor)
    {
        // The next point to walk through, to the left and to the right, or none once the ground has ended there.
        private float left = AroundStep, right = AroundStep;
        private float leftStop = MathF.PI, rightStop = MathF.PI;
        // How far to the left and to the right the first place begins that it found no way to: it would walk through that
        // one to any beyond, whoever has it now.
        private readonly float leftEnd = slotFor is ulong id ? circle.FirstBarred(id, bearing, -1) : float.PositiveInfinity;
        private readonly float rightEnd = slotFor is ulong id ? circle.FirstBarred(id, bearing, 1) : float.PositiveInfinity;
        private readonly ReadOnlySpan<TakenArc> taken = taken;

        internal readonly float Bearing = bearing;
        internal readonly float LeftStop => leftStop;
        internal readonly float RightStop => rightStop;
        internal readonly bool FullCircle => !float.IsPositiveInfinity(left) && !float.IsPositiveInfinity(right);

        /// <summary>Whether ground it may walk round to is known of, taken or not.</summary>
        internal bool Ground { get; private set; } = ground;

        /// <summary>Whether the ground has ended on both sides.</summary>
        internal readonly bool Ended => float.IsPositiveInfinity(left) && float.IsPositiveInfinity(right);

        internal bool Allows(float turn)
        {
            ref float next = ref (turn < 0f ? ref left : ref right);
            ref float stop = ref (turn < 0f ? ref leftStop : ref rightStop);
            float end = turn < 0f ? leftEnd : rightEnd;
            if (MathF.Abs(turn) > end) (next, stop) = (float.PositiveInfinity, MathF.Min(stop, end));
            int sign = turn < 0f ? -1 : 1;
            for (; next < MathF.Abs(turn); next += AroundStep)
            {
                float angle = Bearing + next * sign;
                if (!VerifiedTaken(taken, angle) && !circle.Reaches(target, angle, radius, body))
                {
                    stop = MathF.Min(stop, next);
                    next = float.PositiveInfinity;
                }
            }
            if (float.IsPositiveInfinity(next) || slotFor is ulong attacker && circle.IsBarred(attacker, Bearing + turn) || !circle.Reaches(target, Bearing + turn, radius, body)) return false;
            Ground = true;
            return true;
        }
    }

    private bool HasBarred(ulong attacker)
    {
        foreach (Barred place in barred)
            if (place.Attacker == attacker) return true;
        return false;
    }

    private bool IsBarred(ulong attacker, float angle)
    {
        foreach (Barred place in barred)
            if (place.Attacker == attacker && MathF.Abs(Difference(angle, place.Arc.Angle)) < place.Arc.HalfWidth) return true;
        return false;
    }

    /// <summary>
    /// How far round to one side of a bearing the first place begins that an attacker found no way to. One it stands before
    /// itself ends neither side.
    /// </summary>
    private float FirstBarred(ulong attacker, float bearing, int side)
    {
        float first = float.PositiveInfinity;
        foreach (Barred place in barred)
        {
            if (place.Attacker != attacker) continue;
            float turn = Difference(place.Arc.Angle, bearing) * side;
            if (MathF.Abs(turn) < place.Arc.HalfWidth) continue;
            first = MathF.Min(first, (turn < 0f ? turn + 2f * MathF.PI : turn) - place.Arc.HalfWidth);
        }
        return first;
    }

    private bool Reaches(MeleeBody target, float angle, float radius, float body) => reachable(target, OnRing(target, angle, radius), body);

    private static Vector3 OnRing(MeleeBody target, float angle, float radius) =>
        target.Feet + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * radius;

    /// <summary>The signed angle from one bearing to another, within half a turn either way.</summary>
    private static float Difference(float first, float second)
    {
        float difference = (first - second) % (2f * MathF.PI);
        return difference > MathF.PI ? difference - 2f * MathF.PI : difference < -MathF.PI ? difference + 2f * MathF.PI : difference;
    }
}
