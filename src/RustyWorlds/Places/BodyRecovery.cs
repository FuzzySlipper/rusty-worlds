using System.Globalization;
using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Places;

/// <summary>
/// Shared floor-support and room checks used by both <see cref="ClearSpots"/> (arrivals) and <see cref="BodyRecovery"/>
/// (recovering a live body after unresolved Engine penetration).
/// </summary>
internal static class SpotRoom
{
    private static readonly SpatialQueryFilter Anything = new(uint.MaxValue, uint.MaxValue);

    /// <summary>
    /// Checks for a walkable floor within <paramref name="stepUp"/> above and <paramref name="down"/> below <paramref name="feetScene"/>,
    /// returning the snapped scene Y (leaving <paramref name="feetScene"/>.Y untouched when already resting within <see cref="ClearSpots.OverFloorDistance"/>).
    /// </summary>
    internal static bool StandableFloor(
        WalkGround ground,
        Vector3 feetScene,
        Vector3 originOffset,
        float stepUp,
        float down,
        float steepestRadians,
        out float snappedSceneY)
    {
        if (ground.FloorUnder(feetScene, stepUp, down, out float level) is not float floor || level < MathF.Cos(steepestRadians))
        {
            snappedSceneY = 0f;
            return false;
        }
        float localY = feetScene.Y - originOffset.Y;
        float floorLocalY = floor - originOffset.Y;
        snappedSceneY = localY < floorLocalY - ClearSpots.Rounded(originOffset) || localY > floorLocalY + ClearSpots.OverFloorDistance
            ? floor
            : feetScene.Y;
        return true;
    }

    /// <summary>
    /// Whether a body of <paramref name="body"/> has room standing at <paramref name="feetScene"/>.
    /// Uses <see cref="WalkGround.Fits(BodySize, Vector3)"/> and, when checking a live character controller capsule with <paramref name="contactSkin"/>
    /// or call-local <paramref name="obstacles"/>, also checks the full controller capsule against world, doors and obstacles.
    /// </summary>
    internal static bool HasRoom(
        WalkGround ground,
        BodySize body,
        Vector3 feetScene,
        float contactSkin = 0f,
        ReadOnlyMemory<SpatialEntityCollider> obstacles = default)
    {
        if (!ground.Fits(body, feetScene)) return false;
        if (contactSkin <= 0f && obstacles.IsEmpty) return true;

        float radius = body.Radius;
        double halfSegment = Math.Max(0d, (body.Height * .5d) - radius);
        float lift = MathF.Max(contactSkin, .005f);
        Vector3 centre = feetScene + Vector3.UnitY * (body.Height * .5f + lift);
        Vector3 reach = new(radius, radius + (float)halfSegment, radius);
        ReadOnlyMemory<SpatialEntityCollider> combined = MergeColliders(ground, centre - reach, centre + reach, obstacles);
        return !ground.Barriers.Spatial.OverlapCapsule(new SpatialCapsuleQueryRequest(
            ground.Barriers.Session,
            centre,
            halfSegment,
            radius,
            Vector3.Zero,
            0d,
            Anything,
            combined,
            ReadOnlyMemory<ulong>.Empty)).Present;
    }

    internal static ReadOnlyMemory<SpatialEntityCollider> ProjectObstacles(ReadOnlyMemory<CharacterObstacle> obstacles)
    {
        if (obstacles.IsEmpty) return ReadOnlyMemory<SpatialEntityCollider>.Empty;
        ReadOnlySpan<CharacterObstacle> span = obstacles.Span;
        int count = 0;
        foreach (CharacterObstacle one in span)
            if (one.CollisionEnabled) count++;
        if (count == 0) return ReadOnlyMemory<SpatialEntityCollider>.Empty;

        SpatialEntityCollider[] projected = new SpatialEntityCollider[count];
        int index = 0;
        foreach (CharacterObstacle one in span)
        {
            if (!one.CollisionEnabled) continue;
            (Vector3 min, Vector3 max) = WorldBounds(one);
            projected[index++] = new SpatialEntityCollider(one.Entity, min, max, 0, 0, Enabled: true, StaticCollider: false, Trigger: false);
        }
        return projected;
    }

    internal static (Vector3 Min, Vector3 Max) WorldBounds(in CharacterObstacle obstacle)
    {
        Vector3 t = obstacle.Transform.Translation;
        Quaternion q = obstacle.Transform.Rotation;
        if (q == Quaternion.Identity || q == default)
            return (t + obstacle.BoundsMin, t + obstacle.BoundsMax);

        Vector3 lo = obstacle.BoundsMin, hi = obstacle.BoundsMax;
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z);
            Vector3 world = t + Vector3.Transform(corner, q);
            min = Vector3.Min(min, world);
            max = Vector3.Max(max, world);
        }
        return (min, max);
    }

    internal static ReadOnlyMemory<SpatialEntityCollider> MergeColliders(
        WalkGround ground,
        Vector3 min,
        Vector3 max,
        ReadOnlyMemory<SpatialEntityCollider> obstacles)
    {
        ReadOnlyMemory<SpatialEntityCollider> doors = ground.Barriers.Doors?.Near(min, max) ?? default;
        if (doors.IsEmpty) return obstacles;
        if (obstacles.IsEmpty) return doors;
        SpatialEntityCollider[] merged = new SpatialEntityCollider[doors.Length + obstacles.Length];
        doors.Span.CopyTo(merged);
        obstacles.Span.CopyTo(merged.AsSpan(doors.Length));
        return merged;
    }
}

/// <summary>What <see cref="BodyRecovery.Recover"/> decided for a stuck body.</summary>
public enum RecoveryOutcome
{
    /// <summary>Not unresolved penetration (for example, an unrelated Engine failure): no body was moved.</summary>
    Ignored,

    /// <summary>Colliders are still pending; waiting rather than teleporting.</summary>
    WaitingForColliders,

    /// <summary>The game forbade recovery at this spot (such as a prison or trap).</summary>
    Forbidden,

    /// <summary>Moved to a safe, permitted spot.</summary>
    Recovered,

    /// <summary>No bounded candidate was safe; the game's fallback supplied a spot.</summary>
    Fallback,

    /// <summary>No bounded candidate was safe; the body stays put until ground changes or room opens.</summary>
    HeldNoCandidate,
}

/// <summary>Which search source produced the chosen recovery spot.</summary>
public enum RecoverySource
{
    None,
    Remembered,
    Nearby,
    Above,
    AboveRemembered,
    Fallback,
}

/// <summary>Developer diagnostics for one recovery decision: initiating condition, attempted location and outcome reason.</summary>
public sealed record RecoveryReport(
    string InitiatingCondition,
    Spot Attempted,
    BodySize Body,
    CharacterStance Stance,
    RecoveryOutcome Outcome,
    RecoverySource Source,
    Spot? Chosen,
    string Reason,
    int CandidatesTried,
    int RejectedOverlap,
    int RejectedNoFloor,
    int RejectedBarrier,
    int RejectedByGame);

/// <summary>
/// An axis-aligned scene-space volume of ground that recently closed over a body (such as a voxel terrain refill).
/// Supplying the closed volume lets <see cref="BodyRecovery"/> tell the refill apart from pre-existing walls and
/// ceilings that touch or merge seamlessly with it, enabling barrier-safe recovery even for a stationary or freshly
/// loaded body without waiving wall or ceiling protection.
/// </summary>
public readonly record struct ClosedVolume(Vector3 Min, Vector3 Max)
{
    internal bool Contains(Vector3 point, float tolerance)
    {
        Vector3 lo = Vector3.Min(Min, Max), hi = Vector3.Max(Min, Max);
        return point.X >= lo.X - tolerance && point.X <= hi.X + tolerance
            && point.Y >= lo.Y - tolerance && point.Y <= hi.Y + tolerance
            && point.Z >= lo.Z - tolerance && point.Z <= hi.Z + tolerance;
    }
}

/// <summary>The result of <see cref="BodyRecovery.Recover"/>.</summary>
/// <param name="Outcome">What recovery decided.</param>
/// <param name="Spot">The chosen spot in place coordinates when moved, or null when held/ignored/waiting.</param>
/// <param name="Motion">The adjusted Engine motion when moved (velocity into the obstacle removed, everything else kept), or the input motion unchanged.</param>
/// <param name="Report">Developer diagnostic report for this decision.</param>
/// <param name="FirstNotice">True the first time a hold/refusal begins so a game can inform the player once.</param>
/// <param name="Searched">True when a bounded spatial search actually ran (false on throttled retries while held).</param>
public readonly record struct RecoveryResult(
    RecoveryOutcome Outcome,
    Spot? Spot,
    CharacterMotion Motion,
    RecoveryReport Report,
    bool FirstNotice,
    bool Searched)
{
    public bool Moved => Outcome is RecoveryOutcome.Recovered or RecoveryOutcome.Fallback && Spot is not null;
}

/// <summary>
/// Plain saveable state of <see cref="BodyRecovery"/>. Remembered positions stay in place coordinates (<see cref="Spot"/>)
/// and are always revalidated after an edit, rebase, crossing or reload.
/// </summary>
public sealed record RecoveryState(
    Spot? LastSound,
    BodySize? LastSoundBody,
    CharacterStance LastSoundStance,
    bool Held,
    RecoveryReport? Last);

/// <summary>Game-supplied bounds, permissions and fallback rules for <see cref="BodyRecovery"/>.</summary>
public sealed record RecoveryRules
{
    /// <summary>Maximum horizontal distance to search around the stuck body, in metres.</summary>
    public float MaxNearbyDistance { get; init; } = 1.25f;

    /// <summary>Concentric horizontal rings searched out to <see cref="MaxNearbyDistance"/>.</summary>
    public int NearbyRings { get; init; } = 4;

    /// <summary>Bearings tried on each horizontal ring.</summary>
    public int NearbyBearings { get; init; } = 8;

    /// <summary>Maximum vertical distance searched straight above the body and the remembered spot, in metres.</summary>
    public float MaxUpDistance { get; init; } = 3f;

    /// <summary>Vertical spacing between upward candidate checks, in metres.</summary>
    public float UpStep { get; init; } = .25f;

    /// <summary>Maximum floor step-up height when snapping a candidate to a floor, in metres.</summary>
    public float StepUp { get; init; } = .45f;

    /// <summary>Maximum floor drop below a candidate before it is rejected as unsupported (such as over a hole), in metres.</summary>
    public float MaxFloorDrop { get; init; } = .5f;

    /// <summary>Maximum horizontal or total distance from the stuck body within which the remembered spot is considered, in metres.</summary>
    public float MaxRememberedDistance { get; init; } = 6f;

    /// <summary>Steepest floor slope accepted as support, in radians.</summary>
    public float SteepestSlopeRadians { get; init; } = MathF.PI / 4f;

    /// <summary>Minimum seconds between repeated searches while held with unchanged ground.</summary>
    public float RetrySeconds { get; init; } = 1f;

    /// <summary>Whether every candidate must have walkable floor support beneath it. True by default.</summary>
    public bool RequireFloor { get; init; } = true;

    /// <summary>Whether candidates may cross solid barriers (walls, ceilings, floors or shut doors). False by default.</summary>
    public bool AllowCrossingBarriers { get; init; }

    /// <summary>
    /// Whether recovery may push sideways out of a wide engulfing solid (wider than the body) toward unvisited nearby
    /// ground when no remembered trail spot or upward exit within the same solid is clear.
    /// False by default because a wide refill merged seamlessly into a pre-existing wall cannot be told apart from that
    /// wall by geometry alone; leaving this false holds the body instead of risking exiting behind a merged wall.
    /// </summary>
    public bool AllowWideSidewaysExit { get; init; }

    /// <summary>
    /// Optional roster rules supplying <see cref="IRosterRules.Together"/> so remembered sound spots remain valid across
    /// connected places that share the same ground. Null means only exact place-name matches share ground.
    /// </summary>
    public IRosterRules? Places { get; init; }

    /// <summary>
    /// Optional game gate that forbids recovery altogether at this spot (for example, a prison cell or a trap meant to hold the player).
    /// Return null to allow recovery, or a reason string to forbid it.
    /// </summary>
    public Func<Spot, string?>? RefusesRecovery { get; init; }

    /// <summary>
    /// Optional game permission check per candidate: given (currentSpot, candidateSpot, source, bodySize), return null to permit
    /// or a reason string to refuse (such as the locked side of a door, another room or a hazard).
    /// </summary>
    public Func<Spot, Spot, RecoverySource, BodySize, string?>? RefusesCandidate { get; init; }

    /// <summary>Optional game fallback when no bounded candidate is safe.</summary>
    public Func<RecoveryReport, Spot?>? Fallback { get; init; }

    internal RecoveryRules Validate()
    {
        if (!float.IsFinite(MaxNearbyDistance) || MaxNearbyDistance < 0f) throw new ArgumentOutOfRangeException(nameof(MaxNearbyDistance));
        if (NearbyRings < 0) throw new ArgumentOutOfRangeException(nameof(NearbyRings));
        if (NearbyBearings < 0) throw new ArgumentOutOfRangeException(nameof(NearbyBearings));
        if (!float.IsFinite(MaxUpDistance) || MaxUpDistance < 0f) throw new ArgumentOutOfRangeException(nameof(MaxUpDistance));
        if (!float.IsFinite(UpStep) || UpStep <= 0f) throw new ArgumentOutOfRangeException(nameof(UpStep));
        if (!float.IsFinite(StepUp) || StepUp < 0f) throw new ArgumentOutOfRangeException(nameof(StepUp));
        if (!float.IsFinite(MaxFloorDrop) || MaxFloorDrop < 0f) throw new ArgumentOutOfRangeException(nameof(MaxFloorDrop));
        if (!float.IsFinite(MaxRememberedDistance) || MaxRememberedDistance < 0f) throw new ArgumentOutOfRangeException(nameof(MaxRememberedDistance));
        if (!float.IsFinite(SteepestSlopeRadians) || SteepestSlopeRadians <= 0f || SteepestSlopeRadians > MathF.PI / 2f) throw new ArgumentOutOfRangeException(nameof(SteepestSlopeRadians));
        if (!float.IsFinite(RetrySeconds) || RetrySeconds < 0f) throw new ArgumentOutOfRangeException(nameof(RetrySeconds));
        return this;
    }
}

/// <summary>
/// Bounded recovery for a live player body when the Engine specifically refuses a step with
/// <c>unresolved-character-controller-penetration</c>. Keeps arrivals (<see cref="ClearSpots"/>) separate while sharing
/// the same floor-and-room test (<see cref="SpotRoom"/>).
/// <para>Healthy steps stay cheap: <see cref="NoteHealthy"/> does zero allocations and zero Engine queries.</para>
/// </summary>
public sealed class BodyRecovery
{
    /// <summary>The Engine diagnostic code for a character step refused because the body is buried too deep to step free.</summary>
    public const string PenetrationCode = "unresolved-character-controller-penetration";

    private const float TieTolerance = .02f;
    private const float SweepGrazing = .005f;
    private const float StartExitTolerance = .005f;
    private const float InteriorProbeRadius = .02f;
    private const float InteriorProbeStep = .1f;
    private const float SeamMargin = .03f;
    private const float ClosedVolumeTolerance = .02f;
    private const float WideExitPad = .05f;
    private const float VelocityEpsilonSq = 1e-8f;
    private const int TrailCapacity = 24;
    private const float MaxTrailSpacing = .4f;
    private static readonly SpatialQueryFilter Anything = new(uint.MaxValue, uint.MaxValue);

    private readonly RecoveryRules rules;
    private readonly Spot[] trail = new Spot[TrailCapacity];
    private int trailCount;
    private Spot? lastSound;
    private BodySize? lastSoundBody;
    private CharacterStance lastSoundStance = CharacterStance.Standing;
    private bool held;
    private float sinceLastSearch;
    private ulong lastSearchRevision;
    private bool hasSearchRevision;
    private RecoveryReport? lastReport;

    public BodyRecovery(RecoveryRules? rules = null) => this.rules = (rules ?? new RecoveryRules()).Validate();

    public RecoveryRules Rules => rules;

    /// <summary>The last remembered sound spot in place coordinates, if any.</summary>
    public Spot? LastSound => lastSound;

    /// <summary>Whether the body is currently held with no safe recovery spot (or forbidden recovery).</summary>
    public bool Held => held;

    /// <summary>Developer diagnostics from the most recent recovery decision.</summary>
    public RecoveryReport? LastReport => lastReport;

    /// <summary>Whether an Engine failure is specifically unresolved character-controller penetration from <c>ProposeCharacterStep</c>.</summary>
    public static bool IsUnresolvedPenetration(EngineCallException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        if (failure.Service != "Spatial" || failure.Operation != "ProposeCharacterStep") return false;
        foreach (EngineDiagnostic diagnostic in failure.Diagnostics.Span)
            if (diagnostic.Code == PenetrationCode) return true;
        return false;
    }

    /// <summary>
    /// Removes only velocity pointing back into the obstacle after recovery from <paramref name="fromScene"/> to
    /// <paramref name="toScene"/>, keeping all other motion, stance and timers intact.
    /// </summary>
    public static CharacterMotion AdjustMotion(in CharacterMotion motion, Vector3 fromScene, Vector3 toScene)
    {
        Vector3 delta = toScene - fromScene;
        if (delta.LengthSquared() <= VelocityEpsilonSq) return motion;
        Vector3 outDir = Vector3.Normalize(delta);
        return motion with
        {
            ControlledVelocity = StripInto(motion.ControlledVelocity, outDir),
            ExternalVelocity = StripInto(motion.ExternalVelocity, outDir),
        };
    }

    /// <summary>
    /// Records a healthy accepted step. Allocates nothing and makes zero Engine queries.
    /// Remembers the spot in place coordinates only when grounded and colliders are ready; clears any hold.
    /// </summary>
    public void NoteHealthy(in Spot spot, BodySize body, CharacterStance stance, bool grounded, bool collidersReady = true)
    {
        held = false;
        sinceLastSearch = 0f;
        hasSearchRevision = false;
        if (grounded && collidersReady)
        {
            lastSound = spot;
            lastSoundBody = body;
            lastSoundStance = stance;
            RecordTrail(spot, body.Radius);
        }
    }

    /// <summary>
    /// Clears or replaces the remembered sound spot after a crossing, teleport or scene reset so a stale place or body
    /// is never reused.
    /// </summary>
    public void Invalidate(Spot? replacement = null, BodySize? body = null, CharacterStance stance = CharacterStance.Standing)
    {
        lastSound = replacement;
        lastSoundBody = replacement is not null ? body : null;
        lastSoundStance = stance;
        trailCount = 0;
        if (replacement is Spot kept)
            trail[trailCount++] = kept;
        held = false;
        sinceLastSearch = 0f;
        hasSearchRevision = false;
    }

    /// <summary>Reads saveable recovery state in place coordinates.</summary>
    public RecoveryState Read() => new(lastSound, lastSoundBody, lastSoundStance, held, lastReport);

    /// <summary>Restores saved recovery state in place coordinates. The remembered spot is always revalidated before use.</summary>
    public void Restore(RecoveryState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        lastSound = state.LastSound;
        lastSoundBody = state.LastSoundBody;
        lastSoundStance = state.LastSoundStance;
        trailCount = 0;
        if (state.LastSound is Spot saved)
            trail[trailCount++] = saved;
        held = state.Held;
        lastReport = state.Last;
        sinceLastSearch = 0f;
        hasSearchRevision = false;
    }

    /// <summary>
    /// Makes one bounded recovery decision after an Engine step refusal.
    /// Requires <paramref name="failure"/> to match <see cref="IsUnresolvedPenetration"/>; when <paramref name="failure"/>
    /// is null or an unrelated Engine failure, returns <see cref="RecoveryOutcome.Ignored"/> without searching, invoking
    /// <see cref="RecoveryRules.Fallback"/>, or modifying position or motion.
    /// Never moves anyone when <paramref name="collidersPending"/> is true or when <see cref="RecoveryRules.RefusesRecovery"/> forbids it.
    /// Among permitted safe candidates, the nearest wins and the remembered spot wins ties.
    /// </summary>
    public RecoveryResult Recover(
        WalkGround ground,
        in Spot current,
        in CharacterMotion motion,
        BodySize body,
        float contactSkin,
        Func<Spot, Vector3> toScene,
        Func<Vector3, Spot> toSpot,
        ReadOnlyMemory<CharacterObstacle> obstacles = default,
        bool collidersPending = false,
        EngineCallException? failure = null,
        float elapsedSeconds = 0f,
        ulong groundRevision = 0,
        ReadOnlyMemory<ClosedVolume> closedVolumes = default)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(toScene);
        ArgumentNullException.ThrowIfNull(toSpot);

        CharacterStance stance = motion.Stance;
        if (failure is null)
        {
            RecoveryReport missing = new("none", current, body, stance, RecoveryOutcome.Ignored, RecoverySource.None,
                null, "No Engine unresolved-penetration failure was supplied.", 0, 0, 0, 0, 0);
            lastReport = missing;
            return new RecoveryResult(RecoveryOutcome.Ignored, null, motion, missing, FirstNotice: false, Searched: false);
        }

        if (!IsUnresolvedPenetration(failure))
        {
            string condition = $"{failure.Service}.{failure.Operation}";
            RecoveryReport ignored = new(condition, current, body, stance, RecoveryOutcome.Ignored, RecoverySource.None,
                null, $"Not unresolved penetration ({failure.Message}).", 0, 0, 0, 0, 0);
            lastReport = ignored;
            return new RecoveryResult(RecoveryOutcome.Ignored, null, motion, ignored, FirstNotice: false, Searched: false);
        }

        string initiating = $"{PenetrationCode}: {failure.Message}";

        if (collidersPending)
        {
            RecoveryReport waiting = new(initiating, current, body, stance, RecoveryOutcome.WaitingForColliders, RecoverySource.None,
                null, "Colliders are still pending; waiting without moving.", 0, 0, 0, 0, 0);
            lastReport = waiting;
            return new RecoveryResult(RecoveryOutcome.WaitingForColliders, null, motion, waiting, FirstNotice: false, Searched: false);
        }

        if (rules.RefusesRecovery?.Invoke(current) is string forbiddenReason)
        {
            bool first = !held;
            held = true;
            RecoveryReport forbidden = new(initiating, current, body, stance, RecoveryOutcome.Forbidden, RecoverySource.None,
                null, forbiddenReason, 0, 0, 0, 0, 0);
            lastReport = forbidden;
            return new RecoveryResult(RecoveryOutcome.Forbidden, null, motion, forbidden, FirstNotice: first, Searched: false);
        }

        ulong revision = unchecked(ground.Revision * 31UL + groundRevision);
        if (held)
        {
            sinceLastSearch += MathF.Max(0f, elapsedSeconds);
            if (hasSearchRevision && revision == lastSearchRevision && sinceLastSearch < rules.RetrySeconds && lastReport is not null)
                return new RecoveryResult(RecoveryOutcome.HeldNoCandidate, null, motion, lastReport, FirstNotice: false, Searched: false);
        }

        sinceLastSearch = 0f;
        lastSearchRevision = revision;
        hasSearchRevision = true;

        Spot attempted = current;
        Vector3 currentScene = toScene(attempted);
        Vector3 originOffset = currentScene - attempted.Feet;
        ReadOnlyMemory<SpatialEntityCollider> obstacleColliders = SpotRoom.ProjectObstacles(obstacles);

        Spot? validRemembered = lastSound is Spot saved && SameGround(saved.Place, attempted.Place) ? saved : null;
        Vector3? rememberedScene = validRemembered is Spot rem ? toScene(rem) : null;
        if (rememberedScene is Vector3 remPos && Vector3.Distance(currentScene, remPos) > rules.MaxRememberedDistance)
        {
            validRemembered = null;
            rememberedScene = null;
        }

        // Track the best permitted candidate across all bounded sources.
        // Normal (non-wide) exits pick nearest with Remembered winning ties; wide-solid exits prefer Remembered,
        // then Above within the same solid, then sideways Nearby (barrier-safe within closedVolumes, or when AllowWideSidewaysExit is enabled).
        bool hasClosedVolumes = !closedVolumes.IsEmpty;
        bool allowWideSideways = hasClosedVolumes || rules.AllowWideSidewaysExit;
        Candidate? best = null;
        int tried = 0, rejOverlap = 0, rejFloor = 0, rejBarrier = 0, rejGame = 0, rejWideSideways = 0;

        void TryCandidate(Vector3 candidateFeetScene, RecoverySource source, Quaternion turn, float floorDown, bool allowWideSolid)
        {
            tried++;
            Vector3 feetScene = candidateFeetScene;
            if (rules.RequireFloor)
            {
                if (!SpotRoom.StandableFloor(ground, feetScene, originOffset, rules.StepUp, floorDown, rules.SteepestSlopeRadians, out float snappedY))
                {
                    rejFloor++;
                    return;
                }
                feetScene = feetScene with { Y = snappedY };
            }

            if (!SpotRoom.HasRoom(ground, body, feetScene, contactSkin, obstacleColliders))
            {
                rejOverlap++;
                return;
            }

            bool wideExit = false;
            if (!rules.AllowCrossingBarriers)
            {
                BarrierCheck barrier = CheckBarrier(ground, body, currentScene, feetScene, obstacles, obstacleColliders, contactSkin, rules.StepUp, allowWideSolid, closedVolumes);
                if (barrier == BarrierCheck.Blocked)
                {
                    rejBarrier++;
                    return;
                }
                if (barrier == BarrierCheck.WideSolidDisallowed)
                {
                    rejBarrier++;
                    rejWideSideways++;
                    return;
                }
                wideExit = barrier == BarrierCheck.WideSolidExit;
            }

            Spot mapped = toSpot(feetScene);
            Spot candidateSpot = mapped with
            {
                Place = string.IsNullOrEmpty(mapped.Place) ? attempted.Place : mapped.Place,
                Turn = turn,
            };
            if (rules.RefusesCandidate?.Invoke(attempted, candidateSpot, source, body) is not null)
            {
                rejGame++;
                return;
            }

            float dist = Vector3.Distance(currentScene, feetScene);
            if (best is not Candidate prior || IsBetter(dist, source, wideExit, prior.Distance, prior.Source, prior.WideExit))
                best = new Candidate(candidateSpot, feetScene, dist, source, wideExit);
        }

        // 1. Recent healthy trail (newest first) across places sharing ground, plus LastSound if distinct.
        // Without closedVolumes, a wide-solid Remembered return is only allowed when the body's own recorded footprints
        // continuously cover the straight return line (proving no pre-existing wall stood across it).
        bool triedLastSound = false;
        for (int i = trailCount - 1; i >= 0; i--)
        {
            Spot trailSpot = trail[i];
            if (!SameGround(trailSpot.Place, attempted.Place)) continue;
            if (validRemembered is Spot ls && ls.Place == trailSpot.Place && Vector3.DistanceSquared(ls.Feet, trailSpot.Feet) <= 1e-6f)
                triedLastSound = true;
            Vector3 trailScene = toScene(trailSpot);
            if (Vector3.Distance(currentScene, trailScene) <= rules.MaxRememberedDistance)
            {
                bool allowWide = hasClosedVolumes || TrailCoversReturnLine(currentScene, trailScene, attempted.Place, body.Radius, toScene);
                TryCandidate(trailScene, RecoverySource.Remembered, trailSpot.Turn, rules.MaxFloorDrop, allowWideSolid: allowWide);
            }
        }

        if (!triedLastSound && validRemembered is Spot remembered && rememberedScene is Vector3 remScene)
        {
            bool allowWide = hasClosedVolumes || TrailCoversReturnLine(currentScene, remScene, attempted.Place, body.Radius, toScene);
            TryCandidate(remScene, RecoverySource.Remembered, remembered.Turn, rules.MaxFloorDrop, allowWideSolid: allowWide);
        }

        // 2. Nearby horizontal rings around current position.
        // Wide sideways exits are allowed within caller-supplied closedVolumes (barrier-safe) or when AllowWideSidewaysExit is enabled.
        if (rules.NearbyRings > 0 && rules.NearbyBearings > 0 && rules.MaxNearbyDistance > 0f)
        {
            for (int ring = 1; ring <= rules.NearbyRings; ring++)
            {
                float radius = rules.MaxNearbyDistance * ring / rules.NearbyRings;
                for (int bearing = 0; bearing < rules.NearbyBearings; bearing++)
                {
                    (float sin, float cos) = MathF.SinCos(bearing * MathF.Tau / rules.NearbyBearings);
                    Vector3 offset = new(sin * radius, 0f, -cos * radius);
                    TryCandidate(currentScene + offset, RecoverySource.Nearby, attempted.Turn, rules.MaxFloorDrop, allowWideSolid: allowWideSideways);
                }
            }
        }

        // 3. Room straight above current spot, then straight above the remembered spot.
        // Wide upward exits require closedVolumes so a touching merged voxel ceiling is never crossed when bounds are unknown.
        int upSteps = rules.MaxUpDistance > 0f ? (int)MathF.Floor(rules.MaxUpDistance / rules.UpStep + 1e-4f) : 0;
        for (int step = 1; step <= upSteps; step++)
        {
            float lift = step * rules.UpStep;
            TryCandidate(currentScene + Vector3.UnitY * lift, RecoverySource.Above, attempted.Turn, rules.MaxFloorDrop, allowWideSolid: hasClosedVolumes);
        }

        if (validRemembered is Spot rememberedUp && rememberedScene is Vector3 remUpScene)
        {
            for (int step = 1; step <= upSteps; step++)
            {
                float lift = step * rules.UpStep;
                TryCandidate(remUpScene + Vector3.UnitY * lift, RecoverySource.AboveRemembered, rememberedUp.Turn, rules.MaxFloorDrop, allowWideSolid: hasClosedVolumes);
            }
        }

        // 4. Wide sideways exit probing outward through the continuous engulfing solid when closedVolumes bound
        // the refill (barrier-safe) or when AllowWideSidewaysExit is explicitly enabled, and no remembered/upward exit fit.
        if (allowWideSideways && best is null && rules.NearbyBearings > 0 && rules.MaxRememberedDistance > rules.MaxNearbyDistance)
        {
            float halfH = body.Height * .5f;
            float lift = MathF.Max(contactSkin, .005f);
            Vector3 probeOrigin = currentScene + Vector3.UnitY * (halfH + lift);
            for (int bearing = 0; bearing < rules.NearbyBearings; bearing++)
            {
                (float sin, float cos) = MathF.SinCos(bearing * MathF.Tau / rules.NearbyBearings);
                Vector3 dir = new(sin, 0f, -cos);
                if (FindWideSolidExitDistance(ground, probeOrigin, dir, rules.MaxRememberedDistance, obstacleColliders, closedVolumes) is float exitDist)
                {
                    float reach = exitDist + body.Radius + lift + WideExitPad;
                    if (reach <= rules.MaxRememberedDistance + body.Radius + WideExitPad)
                        TryCandidate(currentScene + dir * reach, RecoverySource.Nearby, attempted.Turn, rules.MaxFloorDrop, allowWideSolid: true);
                }
            }
        }

        if (best is Candidate chosen)
        {
            held = false;
            lastSound = chosen.Spot;
            lastSoundBody = body;
            lastSoundStance = stance;
            RecordTrail(chosen.Spot, body.Radius);
            CharacterMotion adjusted = AdjustMotion(motion, currentScene, chosen.SceneFeet);
            string reason = string.Create(CultureInfo.InvariantCulture,
                $"Moved {chosen.Distance:0.00} m to {chosen.Source} spot (tried {tried}: {rejOverlap} overlap, {rejFloor} no floor, {rejBarrier} barrier, {rejGame} refused).");
            RecoveryReport report = new(initiating, current, body, stance, RecoveryOutcome.Recovered, chosen.Source,
                chosen.Spot, reason, tried, rejOverlap, rejFloor, rejBarrier, rejGame);
            lastReport = report;
            return new RecoveryResult(RecoveryOutcome.Recovered, chosen.Spot, adjusted, report, FirstNotice: false, Searched: true);
        }

        string wideNote = !hasClosedVolumes && (rejWideSideways > 0 || (!rules.AllowWideSidewaysExit && IsDeeplyEngulfed(ground, currentScene, body, contactSkin, obstacleColliders)))
            ? " Sideways exit through a wide engulfing solid is off by default (no clear remembered trail or upward exit)."
            : "";
        string heldReason = string.Create(CultureInfo.InvariantCulture,
            $"No safe spot within reach (tried {tried}: {rejOverlap} overlap, {rejFloor} no floor, {rejBarrier} barrier, {rejGame} refused).{wideNote}");
        RecoveryReport failedReport = new(initiating, current, body, stance, RecoveryOutcome.HeldNoCandidate, RecoverySource.None,
            null, heldReason, tried, rejOverlap, rejFloor, rejBarrier, rejGame);

        if (rules.Fallback?.Invoke(failedReport) is Spot fallbackSpot)
        {
            held = false;
            Vector3 fallbackScene = toScene(fallbackSpot);
            CharacterMotion adjusted = AdjustMotion(motion, currentScene, fallbackScene);
            RecoveryReport fallbackReport = failedReport with
            {
                Outcome = RecoveryOutcome.Fallback,
                Source = RecoverySource.Fallback,
                Chosen = fallbackSpot,
                Reason = $"Used game fallback after no bounded candidate was safe ({heldReason})",
            };
            lastReport = fallbackReport;
            return new RecoveryResult(RecoveryOutcome.Fallback, fallbackSpot, adjusted, fallbackReport, FirstNotice: false, Searched: true);
        }

        bool firstHold = !held;
        held = true;
        lastReport = failedReport;
        return new RecoveryResult(RecoveryOutcome.HeldNoCandidate, null, motion, failedReport, FirstNotice: firstHold, Searched: true);
    }

    private bool SameGround(string place, string other) =>
        string.Equals(place, other, StringComparison.Ordinal) || (rules.Places?.Together(place, other) ?? false);

    /// <summary>
    /// Whether the body's own recorded healthy footprints (each proven clear of pre-existing walls for radius
    /// <paramref name="bodyRadius"/>) continuously cover the entire straight line from <paramref name="currentScene"/>
    /// to <paramref name="targetScene"/>. If any stretch of the line was never inside the body's capsule (for example,
    /// after walking around the end of a wall), returns false so recovery never cuts through an unproven barrier.
    /// </summary>
    private bool TrailCoversReturnLine(
        Vector3 currentScene,
        Vector3 targetScene,
        string attemptedPlace,
        float bodyRadius,
        Func<Spot, Vector3> toScene)
    {
        Vector3 ab = targetScene - currentScene;
        float length = ab.Length();
        if (length <= bodyRadius) return true;
        Vector3 dir = ab / length;
        float radiusSq = bodyRadius * bodyRadius;

        // Current position covers [0, bodyRadius]; advance the covered frontier using recorded same-ground footprints.
        float covered = bodyRadius;
        while (covered < length - bodyRadius)
        {
            float bestEnd = covered;
            for (int i = 0; i < trailCount; i++)
            {
                if (!SameGround(trail[i].Place, attemptedPlace)) continue;
                Vector3 p = toScene(trail[i]);
                Vector3 rel = p - currentScene;
                float proj = Vector3.Dot(rel, dir);
                Vector3 closest = currentScene + dir * Math.Clamp(proj, 0f, length);
                float distSq = Vector3.DistanceSquared(p, closest);
                if (distSq >= radiusSq) continue;
                float halfChord = MathF.Sqrt(radiusSq - distSq);
                float segStart = proj - halfChord;
                float segEnd = proj + halfChord;
                if (segStart <= covered + 1e-3f && segEnd > bestEnd)
                    bestEnd = segEnd;
            }
            if (bestEnd <= covered + 1e-4f)
                return false;
            covered = bestEnd;
        }
        return true;
    }

    private void RecordTrail(in Spot spot, float bodyRadius)
    {
        if (trailCount > 0 && !SameGround(trail[trailCount - 1].Place, spot.Place))
            trailCount = 0;

        // Space anchors below 2 * bodyRadius so consecutive recorded capsules overlap along a walked approach.
        float spacing = MathF.Min(MaxTrailSpacing, MathF.Max(.15f, bodyRadius * 1.25f));
        float spacingSq = spacing * spacing;
        if (trailCount > 0
            && string.Equals(trail[trailCount - 1].Place, spot.Place, StringComparison.Ordinal)
            && Vector3.DistanceSquared(trail[trailCount - 1].Feet, spot.Feet) < spacingSq)
        {
            // Keep the most-recent anchor pinned until the body moves spacing away so small steps never drag it along.
            return;
        }

        for (int i = trailCount - 2; i >= 0; i--)
        {
            if (string.Equals(trail[i].Place, spot.Place, StringComparison.Ordinal)
                && Vector3.DistanceSquared(trail[i].Feet, spot.Feet) < spacingSq)
            {
                // Returning onto earlier ground (e.g. pacing in place): refresh that slot and move it to the newest end
                // without evicting the older approach trail behind it.
                for (int j = i; j < trailCount - 1; j++)
                    trail[j] = trail[j + 1];
                trail[trailCount - 1] = spot;
                return;
            }
        }

        if (trailCount == TrailCapacity)
        {
            Array.Copy(trail, 1, trail, 0, TrailCapacity - 1);
            trail[TrailCapacity - 1] = spot;
        }
        else
        {
            trail[trailCount++] = spot;
        }
    }

    private static bool IsBetter(float dist, RecoverySource source, bool wideExit, float bestDist, RecoverySource bestSource, bool bestWideExit)
    {
        if (wideExit != bestWideExit) return !wideExit;
        if (wideExit)
        {
            int tier = WideTier(source), bestTier = WideTier(bestSource);
            if (tier != bestTier) return tier < bestTier;
        }
        if (dist + TieTolerance < bestDist) return true;
        if (bestDist + TieTolerance < dist) return false;
        return Priority(source) < Priority(bestSource);
    }

    private static int WideTier(RecoverySource source) => source switch
    {
        RecoverySource.Remembered => 0,
        RecoverySource.Above or RecoverySource.AboveRemembered => 1,
        RecoverySource.Nearby => 2,
        _ => 3,
    };

    private static int Priority(RecoverySource source) => source switch
    {
        RecoverySource.Remembered => 0,
        RecoverySource.Nearby => 1,
        RecoverySource.Above => 2,
        RecoverySource.AboveRemembered => 3,
        _ => 4,
    };

    private enum BarrierCheck
    {
        Clear,
        WideSolidExit,
        WideSolidDisallowed,
        Blocked,
    }

    private static BarrierCheck CheckBarrier(
        WalkGround ground,
        BodySize body,
        Vector3 currentFeet,
        Vector3 candidateFeet,
        ReadOnlyMemory<CharacterObstacle> obstacles,
        ReadOnlyMemory<SpatialEntityCollider> obstacleColliders,
        float contactSkin,
        float stepUp,
        bool allowWideSolid,
        ReadOnlyMemory<ClosedVolume> closedVolumes)
    {
        float halfH = body.Height * .5f;
        float lift = MathF.Max(contactSkin, .005f);
        Vector3 fromCentre = currentFeet + Vector3.UnitY * (halfH + lift);
        Vector3 toCentre = candidateFeet + Vector3.UnitY * (halfH + lift);

        // 1. Never cross any call-local obstacle (such as a shut door) or shut door registered on WalkGround,
        // even when currentCentre starts right beside that door or when returning to an earlier trail spot.
        if (CrossesAnyObstacle(fromCentre, toCentre, obstacles) || CrossesAnyDoor(ground, fromCentre, toCentre))
            return BarrierCheck.Blocked;

        // 2. Sweep the current body's full capsule backwards from the proven-clear destination toward the engulfed start.
        // Because the sweep starts in clear space, any separate barrier along the path (wall, crouch-only lintel,
        // narrow gap, ceiling or floor slab) is hit before the engulfing geometry overlapping the starting capsule.
        float halfSegment = MathF.Max(0f, halfH - body.Radius);
        float sweepRadius = MathF.Max(.01f, body.Radius - SweepGrazing);
        Vector3 startBottom = fromCentre - Vector3.UnitY * halfSegment;
        Vector3 startTop = fromCentre + Vector3.UnitY * halfSegment;
        float allowedFromStart = body.Radius + lift + StartExitTolerance;

        float dy = candidateFeet.Y - currentFeet.Y;
        float horizDistSq = (candidateFeet.X - currentFeet.X) * (candidateFeet.X - currentFeet.X)
            + (candidateFeet.Z - currentFeet.Z) * (candidateFeet.Z - currentFeet.Z);
        Vector3 sweepTarget = dy > .02f && dy <= stepUp && horizDistSq > 1e-4f
            ? fromCentre with { Y = toCentre.Y }
            : fromCentre;

        Vector3 way = sweepTarget - toCentre;
        if (way.LengthSquared() <= 1e-8f) return BarrierCheck.Clear;

        Vector3 reach = new(sweepRadius, sweepRadius + halfSegment, sweepRadius);
        Vector3 min = Vector3.Min(toCentre, sweepTarget) - reach;
        Vector3 max = Vector3.Max(toCentre, sweepTarget) + reach;
        ReadOnlyMemory<SpatialEntityCollider> combined = SpotRoom.MergeColliders(ground, min, max, obstacleColliders);

        SpatialHit hit = ground.Barriers.Spatial.CastCapsule(new SpatialCapsuleQueryRequest(
            ground.Barriers.Session,
            toCentre,
            halfSegment,
            sweepRadius,
            way,
            0d,
            Anything,
            combined,
            ReadOnlyMemory<ulong>.Empty));

        if (!hit.Present) return BarrierCheck.Clear;
        if (hit.StartSolid) return BarrierCheck.Blocked;

        // When the game supplies the closed/refilled volume(s), any outer face lying outside those volumes belongs to a
        // pre-existing wall or ceiling — even when thin enough to lie within body.Radius of the start axis.
        if (!closedVolumes.IsEmpty && !IsWithinClosedVolumes(hit.Point, closedVolumes))
            return BarrierCheck.Blocked;

        if (DistanceToVerticalSegment(hit.Point, startBottom, startTop) <= allowedFromStart)
            return BarrierCheck.Clear;

        // 3. The outer face hit is further than the body's own radius from the start axis.
        // Only treat it as the same wide engulfing solid when ALL hold: solid all the way, same collider, no seam,
        // and (when supplied) every interior sample lies within the closed volume(s).
        if (!IsSameEngulfingSolid(ground, hit, startBottom, startTop, combined, closedVolumes))
            return BarrierCheck.Blocked;

        return allowWideSolid ? BarrierCheck.WideSolidExit : BarrierCheck.WideSolidDisallowed;
    }

    /// <summary>
    /// Verifies that <paramref name="outerHit"/> is the outer exit face of the single solid holding the starting axis:
    /// (1) continuously solid all the way from the start axis to just inside the outer face (no air gap),
    /// (2) the same collider throughout (same <see cref="SpatialHitKind"/> and static mesh instance),
    /// (3) no internal seam face strictly before the outer face, and
    /// (4) when <paramref name="closedVolumes"/> is non-empty, every point along the interior and <paramref name="outerHit"/>
    /// lies within the closed volume(s) so pre-existing touching walls and ceilings are never crossed.
    /// If any check is in doubt, returns false.
    /// </summary>
    private static bool IsSameEngulfingSolid(
        WalkGround ground,
        in SpatialHit outerHit,
        Vector3 startBottom,
        Vector3 startTop,
        ReadOnlyMemory<SpatialEntityCollider> combined,
        ReadOnlyMemory<ClosedVolume> closedVolumes)
    {
        if (outerHit.Kind is not (SpatialHitKind.Voxel or SpatialHitKind.StaticMesh))
            return false;

        bool bounded = !closedVolumes.IsEmpty;
        if (bounded && !IsWithinClosedVolumes(outerHit.Point, closedVolumes))
            return false;

        Vector3 startPoint = new(startBottom.X, Math.Clamp(outerHit.Point.Y, startBottom.Y, startTop.Y), startBottom.Z);
        Vector3 delta = outerHit.Point - startPoint;
        float dist = delta.Length();
        if (dist <= 1e-4f) return true;
        Vector3 dir = delta / dist;

        // 1 & 2. Solid all the way, same collider, and within closedVolumes (when supplied) from startPoint to outerHit.Point.
        if (bounded && !IsWithinClosedVolumes(startPoint, closedVolumes))
            return false;
        SpatialHit startSample = ProbeSolid(ground, startPoint, combined);
        if (!SameCollider(startSample, outerHit))
            return false;

        float end = dist - SeamMargin;
        if (end > 0f)
        {
            for (float along = InteriorProbeStep; along < end; along += InteriorProbeStep)
            {
                Vector3 p = startPoint + dir * along;
                if (bounded && !IsWithinClosedVolumes(p, closedVolumes))
                    return false;
                SpatialHit sample = ProbeSolid(ground, p, combined);
                if (!SameCollider(sample, outerHit))
                    return false;
            }
            Vector3 nearExitPoint = startPoint + dir * end;
            if (bounded && !IsWithinClosedVolumes(nearExitPoint, closedVolumes))
                return false;
            SpatialHit nearExit = ProbeSolid(ground, nearExitPoint, combined);
            if (!SameCollider(nearExit, outerHit))
                return false;
        }

        // 3. No internal seam face strictly before outerHit.Point (and any ray hit at start must match the same collider).
        if (dist > SeamMargin + .01f)
        {
            SpatialHit seam = ground.Barriers.Spatial.CastRay(new SpatialRaycastRequest(
                ground.Barriers.Session,
                startPoint,
                dir,
                dist - SeamMargin,
                Anything,
                combined,
                ReadOnlyMemory<ulong>.Empty,
                ReadOnlyMemory<SpatialEntityCollider>.Empty));
            if (seam.Present && (!SameCollider(seam, outerHit) || (!seam.StartSolid && seam.Distance > 1e-4d)))
                return false;
        }

        return true;
    }

    private static bool IsWithinClosedVolumes(Vector3 point, ReadOnlyMemory<ClosedVolume> closedVolumes)
    {
        foreach (ref readonly ClosedVolume volume in closedVolumes.Span)
            if (volume.Contains(point, ClosedVolumeTolerance)) return true;
        return false;
    }

    private static bool IsDeeplyEngulfed(
        WalkGround ground,
        Vector3 currentFeet,
        BodySize body,
        float contactSkin,
        ReadOnlyMemory<SpatialEntityCollider> obstacleColliders)
    {
        float lift = MathF.Max(contactSkin, .005f);
        Vector3 centre = currentFeet + Vector3.UnitY * (body.Height * .5f + lift);
        Vector3 reach = new(InteriorProbeRadius);
        ReadOnlyMemory<SpatialEntityCollider> combined = SpotRoom.MergeColliders(ground, centre - reach, centre + reach, obstacleColliders);
        SpatialHit sample = ProbeSolid(ground, centre, combined);
        return sample.Present && sample.Kind is SpatialHitKind.Voxel or SpatialHitKind.StaticMesh;
    }

    private static float? FindWideSolidExitDistance(
        WalkGround ground,
        Vector3 origin,
        Vector3 dir,
        float maxDistance,
        ReadOnlyMemory<SpatialEntityCollider> obstacleColliders,
        ReadOnlyMemory<ClosedVolume> closedVolumes)
    {
        bool bounded = !closedVolumes.IsEmpty;
        if (bounded && !IsWithinClosedVolumes(origin, closedVolumes))
            return null;

        Vector3 end = origin + dir * maxDistance;
        Vector3 reach = new(InteriorProbeRadius);
        ReadOnlyMemory<SpatialEntityCollider> combined = SpotRoom.MergeColliders(
            ground, Vector3.Min(origin, end) - reach, Vector3.Max(origin, end) + reach, obstacleColliders);

        SpatialHit startSample = ProbeSolid(ground, origin, combined);
        if (!startSample.Present || startSample.Kind is not (SpatialHitKind.Voxel or SpatialHitKind.StaticMesh))
            return null;

        float lastSolid = 0f;
        for (float along = InteriorProbeStep; along <= maxDistance; along += InteriorProbeStep)
        {
            Vector3 p = origin + dir * along;
            if (bounded && !IsWithinClosedVolumes(p, closedVolumes))
                return lastSolid + InteriorProbeStep * .5f;
            SpatialHit sample = ProbeSolid(ground, p, combined);
            if (!sample.Present)
                return lastSolid + InteriorProbeStep * .5f;
            if (!SameCollider(sample, startSample))
                return null;
            lastSolid = along;
        }
        return null;
    }

    private static SpatialHit ProbeSolid(WalkGround ground, Vector3 point, ReadOnlyMemory<SpatialEntityCollider> combined) =>
        ground.Barriers.Spatial.OverlapCapsule(new SpatialCapsuleQueryRequest(
            ground.Barriers.Session,
            point,
            0d,
            InteriorProbeRadius,
            Vector3.Zero,
            0d,
            Anything,
            combined,
            ReadOnlyMemory<ulong>.Empty));

    private static bool SameCollider(in SpatialHit sample, in SpatialHit target)
    {
        if (!sample.Present || sample.Kind != target.Kind) return false;
        return target.Kind switch
        {
            SpatialHitKind.Voxel => true,
            SpatialHitKind.StaticMesh => sample.Asset == target.Asset && sample.Instance == target.Instance,
            _ => false,
        };
    }

    private static float DistanceToVerticalSegment(Vector3 point, Vector3 bottom, Vector3 top)
    {
        float clampedY = Math.Clamp(point.Y, bottom.Y, top.Y);
        return Vector3.Distance(point, new Vector3(bottom.X, clampedY, bottom.Z));
    }

    private static bool CrossesAnyObstacle(Vector3 from, Vector3 to, ReadOnlyMemory<CharacterObstacle> obstacles)
    {
        if (obstacles.IsEmpty) return false;
        foreach (CharacterObstacle one in obstacles.Span)
        {
            if (!one.CollisionEnabled) continue;
            (Vector3 min, Vector3 max) = SpotRoom.WorldBounds(one);
            if (SegmentIntersectsBox(from, to, min, max)) return true;
        }
        return false;
    }

    private static bool CrossesAnyDoor(WalkGround ground, Vector3 from, Vector3 to)
    {
        if (ground.Barriers.Doors is not { } doors) return false;
        foreach (ref readonly SpatialEntityCollider leaf in doors.Colliders.Span)
            if (SegmentIntersectsBox(from, to, leaf.Min, leaf.Max)) return true;
        return false;
    }

    private static bool SegmentIntersectsBox(Vector3 from, Vector3 to, Vector3 min, Vector3 max)
    {
        Vector3 d = to - from;
        float tMin = 0f, tMax = 1f;
        if (!Slab(from.X, d.X, min.X, max.X, ref tMin, ref tMax)) return false;
        if (!Slab(from.Y, d.Y, min.Y, max.Y, ref tMin, ref tMax)) return false;
        if (!Slab(from.Z, d.Z, min.Z, max.Z, ref tMin, ref tMax)) return false;
        return tMin <= tMax;

        static bool Slab(float origin, float dir, float lo, float hi, ref float t0, ref float t1)
        {
            if (MathF.Abs(dir) < 1e-8f) return origin >= lo && origin <= hi;
            float inv = 1f / dir;
            float a = (lo - origin) * inv, b = (hi - origin) * inv;
            if (a > b) (a, b) = (b, a);
            t0 = MathF.Max(t0, a);
            t1 = MathF.Min(t1, b);
            return t0 <= t1;
        }
    }

    private static Vector3 StripInto(Vector3 velocity, Vector3 outDirection)
    {
        float dot = Vector3.Dot(velocity, outDirection);
        return dot < 0f ? velocity - outDirection * dot : velocity;
    }

    private readonly record struct Candidate(Spot Spot, Vector3 SceneFeet, float Distance, RecoverySource Source, bool WideExit);
}
