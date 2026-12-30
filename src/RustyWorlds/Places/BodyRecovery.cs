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
    private const float VelocityEpsilonSq = 1e-8f;
    private static readonly SpatialQueryFilter Anything = new(uint.MaxValue, uint.MaxValue);

    private readonly RecoveryRules rules;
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
        ulong groundRevision = 0)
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

        Spot? validRemembered = lastSound is Spot saved && saved.Place == attempted.Place ? saved : null;
        Vector3? rememberedScene = validRemembered is Spot rem ? toScene(rem) : null;
        if (rememberedScene is Vector3 remPos && Vector3.Distance(currentScene, remPos) > rules.MaxRememberedDistance)
        {
            validRemembered = null;
            rememberedScene = null;
        }

        // Track the nearest permitted candidate across all bounded sources; Remembered wins ties.
        Candidate? best = null;
        int tried = 0, rejOverlap = 0, rejFloor = 0, rejBarrier = 0, rejGame = 0;

        void TryCandidate(Vector3 candidateFeetScene, RecoverySource source, Quaternion turn, float floorDown)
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

            if (!rules.AllowCrossingBarriers && CrossesBarrier(ground, body, currentScene, feetScene, obstacles, obstacleColliders, contactSkin, rules.StepUp))
            {
                rejBarrier++;
                return;
            }

            Spot candidateSpot = toSpot(feetScene) with { Place = attempted.Place, Turn = turn };
            if (rules.RefusesCandidate?.Invoke(attempted, candidateSpot, source, body) is not null)
            {
                rejGame++;
                return;
            }

            float dist = Vector3.Distance(currentScene, feetScene);
            if (best is not Candidate prior || IsBetter(dist, source, prior.Distance, prior.Source))
                best = new Candidate(candidateSpot, feetScene, dist, source);
        }

        // 1. Last sound spot in place coordinates.
        if (validRemembered is Spot remembered && rememberedScene is Vector3 remScene)
            TryCandidate(remScene, RecoverySource.Remembered, remembered.Turn, rules.MaxFloorDrop);

        // 2. Nearby horizontal rings around current position.
        if (rules.NearbyRings > 0 && rules.NearbyBearings > 0 && rules.MaxNearbyDistance > 0f)
        {
            for (int ring = 1; ring <= rules.NearbyRings; ring++)
            {
                float radius = rules.MaxNearbyDistance * ring / rules.NearbyRings;
                for (int bearing = 0; bearing < rules.NearbyBearings; bearing++)
                {
                    (float sin, float cos) = MathF.SinCos(bearing * MathF.Tau / rules.NearbyBearings);
                    Vector3 offset = new(sin * radius, 0f, -cos * radius);
                    TryCandidate(currentScene + offset, RecoverySource.Nearby, attempted.Turn, rules.MaxFloorDrop);
                }
            }
        }

        // 3. Room straight above current spot, then straight above the remembered spot.
        int upSteps = rules.MaxUpDistance > 0f ? (int)MathF.Floor(rules.MaxUpDistance / rules.UpStep + 1e-4f) : 0;
        for (int step = 1; step <= upSteps; step++)
        {
            float lift = step * rules.UpStep;
            TryCandidate(currentScene + Vector3.UnitY * lift, RecoverySource.Above, attempted.Turn, rules.MaxFloorDrop);
        }

        if (validRemembered is Spot rememberedUp && rememberedScene is Vector3 remUpScene)
        {
            for (int step = 1; step <= upSteps; step++)
            {
                float lift = step * rules.UpStep;
                TryCandidate(remUpScene + Vector3.UnitY * lift, RecoverySource.AboveRemembered, rememberedUp.Turn, rules.MaxFloorDrop);
            }
        }

        if (best is Candidate chosen)
        {
            held = false;
            lastSound = chosen.Spot;
            lastSoundBody = body;
            lastSoundStance = stance;
            CharacterMotion adjusted = AdjustMotion(motion, currentScene, chosen.SceneFeet);
            string reason = string.Create(CultureInfo.InvariantCulture,
                $"Moved {chosen.Distance:0.00} m to {chosen.Source} spot (tried {tried}: {rejOverlap} overlap, {rejFloor} no floor, {rejBarrier} barrier, {rejGame} refused).");
            RecoveryReport report = new(initiating, current, body, stance, RecoveryOutcome.Recovered, chosen.Source,
                chosen.Spot, reason, tried, rejOverlap, rejFloor, rejBarrier, rejGame);
            lastReport = report;
            return new RecoveryResult(RecoveryOutcome.Recovered, chosen.Spot, adjusted, report, FirstNotice: false, Searched: true);
        }

        string heldReason = string.Create(CultureInfo.InvariantCulture,
            $"No safe spot within reach (tried {tried}: {rejOverlap} overlap, {rejFloor} no floor, {rejBarrier} barrier, {rejGame} refused).");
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

    private static bool IsBetter(float dist, RecoverySource source, float bestDist, RecoverySource bestSource)
    {
        if (dist + TieTolerance < bestDist) return true;
        if (bestDist + TieTolerance < dist) return false;
        return Priority(source) < Priority(bestSource);
    }

    private static int Priority(RecoverySource source) => source switch
    {
        RecoverySource.Remembered => 0,
        RecoverySource.Nearby => 1,
        RecoverySource.Above => 2,
        RecoverySource.AboveRemembered => 3,
        _ => 4,
    };

    private static bool CrossesBarrier(
        WalkGround ground,
        BodySize body,
        Vector3 currentFeet,
        Vector3 candidateFeet,
        ReadOnlyMemory<CharacterObstacle> obstacles,
        ReadOnlyMemory<SpatialEntityCollider> obstacleColliders,
        float contactSkin,
        float stepUp)
    {
        float halfH = body.Height * .5f;
        float lift = MathF.Max(contactSkin, .005f);
        Vector3 fromCentre = currentFeet + Vector3.UnitY * (halfH + lift);
        Vector3 toCentre = candidateFeet + Vector3.UnitY * (halfH + lift);

        // 1. Never cross any call-local obstacle (such as a shut door) or shut door registered on WalkGround,
        // even when currentCentre starts right beside that door.
        if (CrossesAnyObstacle(fromCentre, toCentre, obstacles) || CrossesAnyDoor(ground, fromCentre, toCentre))
            return true;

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

        return SweepHitsBarrierOutsideStart(
            ground, toCentre, sweepTarget, halfSegment, sweepRadius, startBottom, startTop, allowedFromStart, obstacleColliders);
    }

    private static bool SweepHitsBarrierOutsideStart(
        WalkGround ground,
        Vector3 from,
        Vector3 to,
        float halfSegment,
        float radius,
        Vector3 startBottom,
        Vector3 startTop,
        float allowedFromStart,
        ReadOnlyMemory<SpatialEntityCollider> obstacleColliders)
    {
        Vector3 way = to - from;
        if (way.LengthSquared() <= 1e-8f) return false;

        Vector3 reach = new(radius, radius + halfSegment, radius);
        Vector3 min = Vector3.Min(from, to) - reach;
        Vector3 max = Vector3.Max(from, to) + reach;
        ReadOnlyMemory<SpatialEntityCollider> combined = SpotRoom.MergeColliders(ground, min, max, obstacleColliders);

        SpatialHit hit = ground.Barriers.Spatial.CastCapsule(new SpatialCapsuleQueryRequest(
            ground.Barriers.Session,
            from,
            halfSegment,
            radius,
            way,
            0d,
            Anything,
            combined,
            ReadOnlyMemory<ulong>.Empty));

        if (!hit.Present) return false;
        if (hit.StartSolid) return true;
        return DistanceToVerticalSegment(hit.Point, startBottom, startTop) > allowedFromStart;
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

    private readonly record struct Candidate(Spot Spot, Vector3 SceneFeet, float Distance, RecoverySource Source);
}
