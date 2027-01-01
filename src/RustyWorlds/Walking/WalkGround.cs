using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <summary>
/// The questions walking asks about the ground: what a grid lets a walker do, whether a wall parts two floors, and
/// where the floor is. The rules a game can replace are given it, so theirs ask the same way.
/// </summary>
/// <param name="barriers">What stands in the way of a body. Its session is the one walked in, and every point is in its coordinates.</param>
public sealed class WalkGround(Barriers barriers)
{
    private static readonly Part search = new("looking for a way");

    /// <summary>How far from a body's foot and top it is felt for walls, in metres: at its shins and its chest.</summary>
    private const float ProbeInset = .3f;

    /// <summary>How much further into a wall than it may be a step still ends for rounding alone, in metres.</summary>
    private const float Touching = .0001f;

    /// <summary>How near a point is to a leaf to be in it, in metres.</summary>
    private const float InLeaf = .0001f;

    /// <summary>How far a body may reach into a wall on its way and still be clear of it, in metres: the Engine rounds a step to a millimetre.</summary>
    private const float Grazing = .001f;

    /// <summary>How far into something solid still counts as standing against it, in metres: more than positions are rounded by.</summary>
    private const float Beside = .003f;

    /// <summary>How many places along a shut door are tried for one to stand clear of it, and how far the next is on at least, in metres.</summary>
    private const int MostPlaces = 32;
    private const float LeastFurther = .1f;

    /// <summary>How many walls a step is slid along: two that meet, and once more for the first of them.</summary>
    private const int MostWalls = 3;

    private static readonly SpatialQueryFilter Anything = new(uint.MaxValue, uint.MaxValue);

    private readonly ISpatialService spatial = barriers.Spatial;
    private readonly SpatialSession session = barriers.Session;
    private readonly ShutDoors? doors = barriers.Doors;

    // The session's grids as last read, and the step that was for: everyone in a step shares one reading.
    private ReadOnlyMemory<NavigationGridInfo> published;
    private ulong? publishedAt;

    /// <summary>What stands between two points here, for a body and for everything else.</summary>
    public Barriers Barriers => barriers;

    /// <summary>Changes when a door does.</summary>
    public ulong Revision => barriers.Revision;

    /// <summary>One step of the Engine's route over a grid, without the cells of it. It allocates nothing.</summary>
    /// <param name="grid">The grid.</param>
    /// <param name="from">Where it begins.</param>
    /// <param name="to">Where it goes.</param>
    /// <param name="stride">The furthest the step goes, in metres.</param>
    /// <param name="visited">The most cells the search may visit.</param>
    /// <param name="leavesOut">Which boxes that cost more don't count for this one (<see cref="WalkRules.LeavesOut"/>).</param>
    public NavigationWaypointReadout Ask(ulong grid, Vector3 from, Vector3 to, float stride, uint visited, ReadOnlyMemory<ulong> leavesOut = default)
    {
        using Timing timing = search.Time();
        return Waypoint(grid, from, to, stride, visited, leavesOut);
    }

    private NavigationWaypointReadout Waypoint(ulong grid, Vector3 from, Vector3 to, float stride, uint visited, ReadOnlyMemory<ulong> leavesOut = default) =>
        spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(session, from, to, stride, visited, grid) { IgnoredAreas = leavesOut });

    /// <summary>The same step with every cell of the route, which the Engine copies into its answer.</summary>
    public NavigationStepResult AskWhole(ulong grid, Vector3 from, Vector3 to, float stride, uint visited)
    {
        using Timing timing = search.Time();
        return spatial.EvaluateNavigationStep(new NavigationStepRequest(session, from, to, stride, visited, grid));
    }

    internal NavigationStepResult AskWhole(WalkRoute route, ulong grid, Vector3 from, Vector3 to, float stride, uint visited, ReadOnlyMemory<ulong> leavesOut)
    {
        using Timing timing = search.Time();
        return route.Evaluate(spatial, new NavigationStepRequest(session, from, to, stride, visited, grid) { IgnoredAreas = leavesOut });
    }

    /// <summary>Whether a grid has a cell to stand on at a point, blocked or not.</summary>
    public bool Holds(ulong grid, Vector3 point) => Waypoint(grid, point, point, 1f, 1).Outcome
        is not (NavigationPathOutcome.StartNotWalkable or NavigationPathOutcome.GoalNotWalkable or NavigationPathOutcome.ProjectionUnavailable);

    /// <summary>Whether a grid lets a walker stand at a point: a cell it has and nothing blocks.</summary>
    public bool Admits(ulong grid, Vector3 point) => Waypoint(grid, point, point, 1f, 1).Outcome == NavigationPathOutcome.Reached;

    public bool Routes(ulong grid, Vector3 from, Vector3 to, uint visited) => Ask(grid, from, to, 1f, visited).Outcome == NavigationPathOutcome.Reached;

    /// <summary>
    /// Whether a body can traverse from <paramref name="from"/> to <paramref name="to"/> without crossing a sealed wall or shut door:
    /// either there is no wall/door in the straight line between them, or a published navigation grid that respects shut doors
    /// routes between them.
    /// </summary>
    internal bool CanReach(BodySize body, Vector3 from, Vector3 to, uint visited = 8192)
    {
        if (!Walled(body, from, to)) return true;
        ReadOnlyMemory<NavigationGridInfo> grids = spatial.ReadNavigationGrids(new NavigationGridsRequest(session));
        foreach (NavigationGridInfo info in grids.Span)
            if (KnowsDoors(info.GridId) && Routes(info.GridId, from, to, visited)) return true;
        return false;
    }

    /// <summary>Whether something stops a blow on the line between two points.</summary>
    internal bool Wards(Vector3 from, Vector3 to) => barriers.Stops(Reaching.Blow, from, to);

    /// <summary>Whether the scene or a shut door stands between two floors, for a body of this height.</summary>
    public bool Walled(BodySize body, Vector3 first, Vector3 second)
    {
        float foot = MathF.Max(first.Y, second.Y), low = MathF.Min(ProbeInset, body.Height / 2f), high = MathF.Max(low, body.Height - ProbeInset);
        return barriers.Stops(Reaching.Body, first with { Y = foot + low }, second with { Y = foot + low })
            || high > low && barriers.Stops(Reaching.Body, first with { Y = foot + high }, second with { Y = foot + high });
    }

    /// <summary>
    /// Whether the capsule a body walks in (<see cref="BodySize.WalksIn"/>) goes straight from one floor to another and touches
    /// no wall, or reaches no further into one than <paramref name="allowed"/>. It is felt for between the shins and the chest, as
    /// in <see cref="OutOfWall"/>. Shut doors don't count.
    /// </summary>
    internal bool ClearWay(BodySize body, Vector3 first, Vector3 second, float allowed = 0f)
    {
        float radius = MathF.Max(2f * Grazing, (body.WalksIn ?? body.Radius) - allowed);
        float half = MathF.Max(0f, body.Height / 2f - ProbeInset - radius), middle = MathF.Max(body.Height / 2f, radius + ProbeInset);
        Vector3 from = first with { Y = MathF.Max(first.Y, second.Y) + middle }, way = (second - first) with { Y = 0f };
        return !spatial.CastCapsule(new SpatialCapsuleQueryRequest(session, from, half, radius - Grazing, way, 0d, Anything, default, default)).Present;
    }

    /// <summary>
    /// The nearest place to a point where a body stands clear of every shut door: the point itself, when none reaches into
    /// it. A point inside a door's own leaf is given back as it is, because either side of it might be meant.
    /// </summary>
    public Vector3 ClearOfDoors(BodySize body, Vector3 floor)
    {
        if (doors is null) return floor;
        Vector3 clear = floor;
        foreach (ref readonly SpatialEntityCollider leaf in doors.Colliders.Span)
        {
            if (Off(leaf, body.Height, clear) is not Vector3 off) continue;
            float distance = off.Length();
            if (distance < body.Radius && distance > InLeaf && !Inside(leaf.Entity, body.Height, floor)) clear += off * ((body.Radius - distance) / distance);
        }
        return clear;
    }

    /// <summary>The way across the floor to a point from the nearest of a leaf's box, none where the box is over or under a body standing there.</summary>
    private static Vector3? Off(in SpatialEntityCollider leaf, float height, Vector3 floor) =>
        floor.Y >= leaf.Max.Y || floor.Y + height <= leaf.Min.Y ? null : (floor - Vector3.Clamp(floor, leaf.Min, leaf.Max)) with { Y = 0f };

    /// <summary>Whether a point is inside a door's leaf. One that stands askew is several boxes, and the others would push it along the door.</summary>
    private bool Inside(ulong door, float height, Vector3 floor)
    {
        foreach (ref readonly SpatialEntityCollider leaf in doors!.Colliders.Span)
            if (leaf.Entity == door && Off(leaf, height, floor) is Vector3 off && off.LengthSquared() <= InLeaf * InLeaf) return true;
        return false;
    }

    /// <summary>
    /// Whether a body may go from a floor to one close by: ground the grid lets it stand on, with no wall or shut door
    /// between, and the capsule it walks in no further into a wall there than <paramref name="allowed"/>.
    /// </summary>
    internal bool Fits(ulong grid, BodySize body, Vector3 from, Vector3 to, float allowed = 0f) =>
        InWall(body, to) <= allowed + Touching && Admits(grid, to) && !Walled(body, from, to);

    /// <summary>
    /// The nearest place to a spot beside a shut door for a body to stop at with all of it clear of the leaf, though it may
    /// pass there in a smaller capsule: straight out from the leaf, or, with no room there, to one side along it. The spot
    /// itself, when it is clear there, and none when there is no such place, or none <paramref name="within"/> reach of
    /// someone.
    /// </summary>
    internal Vector3? StandsClear(ulong grid, BodySize body, Vector3 spot, Within? within = null)
    {
        Vector3 off = ClearOfDoors(body, spot) - spot;
        if (off == Vector3.Zero) return spot;
        if (OnFloor(spot + off) is var straight && Fits(grid, body, spot, straight) && Near(straight)) return straight;
        // The wall opposite says which way the passage runs. It may lie a little beyond, where the grid has no ground before
        // it. Whatever else leaves no room, the passage is taken to run along the leaf.
        Vector3 along = Vector3.Normalize(off), start = spot;
        for (float far = off.Length() + body.Least.Radius, gone = 0f; gone < far; gone += body.Least.Radius / 2f)
            if (OutOfWall(body, spot + along * gone) is var wall && wall.LengthSquared() > Touching * Touching)
            {
                (start, along) = (spot + along * gone + wall, Vector3.Normalize(wall));
                break;
            }
        along = new(-along.Z, 0f, along.X);
        Vector3? nearest = null;
        float least = float.MaxValue;
        for (int side = -1; side <= 1; side += 2)
            // Right against that wall the grid may have no ground.
            if ((Beside(start, along * side) ?? Beside(spot, along * side)) is Vector3 place && Near(place) && Bodies.Planar(place - spot) is var way && way < least)
                (nearest, least) = (place, way);
        return nearest;

        // Looked for from under a ceiling the body fits beneath.
        Vector3 OnFloor(Vector3 place) => place with { Y = FloorUnder(place, body.Height - ProbeInset, body.Height) ?? place.Y };

        bool Near(Vector3 place) => within is not { } near || Bodies.Planar(place - near.Of) is var far && far >= near.Least && far <= near.Most && !Walled(body, place, near.Of);

        Vector3? Beside(Vector3 start, Vector3 way)
        {
            // Where a body is so far in the leaf, no place nearer than that is clear of it.
            float gone = 0f;
            for (int tries = 0; tries < MostPlaces; tries++)
            {
                Vector3 place = start + way * gone;
                float into = InDoor(body, place);
                if (into <= Touching)
                {
                    place = OnFloor(AlongWalls(body, place, 0f));
                    into = InDoor(body, place);
                    if (Walled(body, spot, place)) return null;
                    if (into <= Touching && InWall(body, place) <= Touching && Admits(grid, place)) return place;
                }
                gone += MathF.Max(into, LeastFurther);
            }
            return null;
        }
    }

    /// <summary>Whether shut doors close a grid's cells, or there are none to know of. Over any other grid a route may lead through one.</summary>
    internal bool KnowsDoors(ulong grid) => doors is null || doors.Close(grid);

    /// <summary>
    /// Open ground for a walker to make for when only a shut door closes its goal's cell: straight out from the leaf, on
    /// the goal's side of it. None when anything else closes that ground, or a wall stands before it.
    /// </summary>
    internal Vector3? BesideDoor(ulong grid, BodySize body, Vector3 goal) =>
        doors?.OpenBeside(grid, body, goal) is Vector3 beside && !Walled(body, goal, beside) ? beside : null;

    /// <summary>Whether a shut door is, or may be within a step, in the way of a body standing at a point.</summary>
    internal bool ByDoor(BodySize body, Vector3 floor, float stride) => InDoor(body with { Radius = body.Radius + 2f * stride }, floor) > 0f;

    /// <summary>
    /// Whether a step from outside a shut door ends in its leaf or beyond it. One that ends on the very face of it counts too: from
    /// there the walker would be in the leaf, and nothing would hold it back any more.
    /// </summary>
    internal bool DoorBetween(BodySize body, Vector3 floor, Vector3 to)
    {
        if (doors is null) return false;
        foreach (ref readonly SpatialEntityCollider leaf in doors.Colliders.Span)
            if (Off(leaf, body.Height, floor) is not null && (Meets(leaf, floor, to - floor) || Off(leaf, body.Height, to) is Vector3 end && end.LengthSquared() <= InLeaf * InLeaf)
                && !Inside(leaf.Entity, body.Height, floor)) return true;
        return false;
    }

    /// <summary>
    /// A step that would take a body into a shut door, held off it: the walker slides along the leaf, and one the door
    /// shut on comes out of it, a stride at a time.
    /// </summary>
    internal Vector3 HeldOff(BodySize body, Vector3 floor, Vector3 to, float stride)
    {
        // A leaf may cut an open cell in two, and the route go on from the other half of it. The walker keeps to its own side.
        Vector3 clear = ClearOfDoors(body, DoorBetween(body, floor, to) ? floor : to);
        if (clear == to) return to;
        return Vector3.DistanceSquared(clear, floor) <= Touching * Touching ? floor : Bodies.Within(floor, clear, stride);
    }

    /// <summary>Whether a way across the floor meets a leaf's box.</summary>
    private static bool Meets(in SpatialEntityCollider leaf, Vector3 from, Vector3 way)
    {
        float enters = 0f, leaves = 1f;
        return Between(from.X, way.X, leaf.Min.X, leaf.Max.X) && Between(from.Z, way.Z, leaf.Min.Z, leaf.Max.Z);

        bool Between(float from, float way, float min, float max)
        {
            if (way == 0f) return from >= min && from <= max;
            (float first, float last) = ((min - from) / way, (max - from) / way);
            (enters, leaves) = (MathF.Max(enters, MathF.Min(first, last)), MathF.Min(leaves, MathF.Max(first, last)));
            return enters <= leaves;
        }
    }

    /// <summary>How far a body standing at a point reaches into a shut door, in metres.</summary>
    internal float InDoor(BodySize body, Vector3 floor) => Vector3.Distance(ClearOfDoors(body, floor), floor);

    /// <summary>
    /// The way out of the scene's walls for a body standing at a point, on the level, as long as the capsule it walks in
    /// (<see cref="BodySize.WalksIn"/>), <paramref name="wider"/> by so many metres, reaches into them.
    /// It is felt for between its shins and its chest, as <see cref="Walled"/> does, so a step or a slope under it and a
    /// ceiling over it are no walls. In two walls at once this is the way out of the one it reaches further into.
    /// </summary>
    internal Vector3 OutOfWall(BodySize body, Vector3 floor, float wider = 0f)
    {
        float radius = (body.WalksIn ?? body.Radius) + wider;
        float half = MathF.Max(0f, body.Height / 2f - ProbeInset - radius), middle = MathF.Max(body.Height / 2f, radius + ProbeInset);
        SpatialHit wall = spatial.OverlapCapsule(new SpatialCapsuleQueryRequest(session, floor + Vector3.UnitY * middle, half, radius, Vector3.Zero, 0d, Anything, default, default));
        return wall.Present ? wall.Normal with { Y = 0f } * (float)wall.PenetrationDepth : Vector3.Zero;
    }

    /// <summary>How far the capsule a body walks in, <paramref name="wider"/> by so many metres, reaches into the scene's walls at a point, in metres.</summary>
    internal float InWall(BodySize body, Vector3 floor, float wider = 0f) => OutOfWall(body, floor, wider).Length();

    /// <summary>
    /// The heading along the wall a step would end further in than <paramref name="allowed"/>, to the side it leans to;
    /// none where it ends in none, or heads straight at it.
    /// </summary>
    internal Vector3? Along(BodySize body, Vector3 to, Vector3 heading, float allowed)
    {
        Vector3 way = OutOfWall(body, to);
        float into = way.Length();
        if (into <= allowed + Touching) return null;
        Vector3 along = heading - way * (Vector3.Dot(heading, way) / (into * into));
        return along.LengthSquared() > .000001f ? Vector3.Normalize(along) : null;
    }

    /// <summary>
    /// A step slid along the walls it would end in, until the body is no further into any than <paramref name="allowed"/>.
    /// Where it fits nowhere near, it ends further in after all.
    /// </summary>
    internal Vector3 AlongWalls(BodySize body, Vector3 to, float allowed)
    {
        for (int walls = 0; walls < MostWalls; walls++)
        {
            Vector3 way = OutOfWall(body, to);
            float into = way.Length();
            if (into <= allowed + Touching) break;
            to += way * ((into - allowed) / into);
        }
        return to;
    }

    /// <summary>The height of the scene's floor under a point, looked for from <paramref name="above"/> over it to <paramref name="below"/> under it.</summary>
    public float? FloorUnder(Vector3 point, float above, float below) => FloorUnder(point, above, below, out _);

    /// <param name="point">Under which to look.</param>
    /// <param name="above">How far over it to begin.</param>
    /// <param name="below">How far under it to look.</param>
    /// <param name="level">How level the floor is: 1 on the level, and the cosine of its slope elsewhere.</param>
    /// <inheritdoc cref="FloorUnder(Vector3, float, float)"/>
    public float? FloorUnder(Vector3 point, float above, float below, out float level)
    {
        SpatialHit floor = Cast(point + Vector3.UnitY * above, -Vector3.UnitY, above + below);
        level = floor.Normal.Y;
        return floor.Present && !floor.StartSolid ? floor.Point.Y : null;
    }

    /// <summary>
    /// Whether a body standing at a point is clear of everything solid, shut doors among it, from its shins to the top of its head.
    /// What is lower than that is a step or a slope to it.
    /// </summary>
    public bool Fits(BodySize body, Vector3 floor)
    {
        float radius = body.WalksIn ?? body.Radius, lift = Math.Clamp(body.Height - 2 * radius, Touching, ProbeInset);
        float half = MathF.Max(0, (body.Height - lift) / 2 - radius);
        Vector3 middle = floor + Vector3.UnitY * (lift + radius + half), reach = new(radius, radius + half, radius);
        return !spatial.OverlapCapsule(new SpatialCapsuleQueryRequest(session, middle, half, radius, Vector3.Zero, 0d, Anything, doors?.Near(middle - reach, middle + reach) ?? default, default)).Present;
    }

    /// <summary>Whether a body can be stood at a point: it <see cref="Fits(BodySize, Vector3)"/>, or only touches what is beside it.</summary>
    internal bool HasRoom(BodySize body, Vector3 floor) =>
        Fits(body with { Radius = body.Radius - Beside, WalksIn = body.WalksIn - Beside }, floor);

    /// <summary>How much room there is over a floor, up to a height.</summary>
    public float Headroom(Vector3 floor, float height)
    {
        const float lift = .05f;
        SpatialHit ceiling = Cast(floor + Vector3.UnitY * lift, Vector3.UnitY, height);
        return ceiling.Present && !ceiling.StartSolid ? lift + (float)ceiling.Distance : height;
    }

    /// <summary>
    /// Changes whenever one of these grids is derived again or has other cells blocked or costly, whoever published them,
    /// and whenever a door moves.
    /// </summary>
    internal ulong Published(IReadOnlyList<ulong> grids, ulong step)
    {
        if (publishedAt != step) (published, publishedAt) = (spatial.ReadNavigationGrids(new NavigationGridsRequest(session)), step);
        ulong hash = Revision;
        foreach (NavigationGridInfo info in published.Span)
            for (int i = 0; i < grids.Count; i++)
                if (grids[i] == info.GridId) hash = (hash * 31 + info.GridId) * 31 + info.NavigationRevision;
        return hash;
    }

    /// <summary>The nearest of the scene's own collision. A shut door is neither floor nor ceiling.</summary>
    private SpatialHit Cast(Vector3 from, Vector3 along, float length) =>
        spatial.CastRay(new SpatialRaycastRequest(session, from, along, length, Anything, default, default, default));
}
