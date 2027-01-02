using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <summary>What a walker does when nothing joins it to its goal, as when a door is shut between them.</summary>
public enum NoRoute
{
    /// <summary>It goes as near as the grid takes it and waits there.</summary>
    GoNear,
    /// <summary>It waits where it stands.</summary>
    Wait,
}

/// <summary>What a walker asks for one step.</summary>
/// <param name="Goal">Where it is going: a point on, or just above, the floor there.</param>
/// <param name="Stride">The furthest it may go this step, in metres.</param>
/// <param name="Seconds">How long the step is.</param>
/// <param name="Grids">
/// The grids it may walk on, in the order to try them: the first that takes its start and reaches its goal carries it. The one
/// that knows the walls best goes first: when it holds both and has no way between them, there is none. None
/// at all, it always goes straight on to its goal, a flyer to its height over it (<see cref="WalkKind.Straight"/>), and
/// counts as joined to it. Nothing is asked about the ground, so it is for a game whose body finds its own way.
/// </param>
/// <param name="MostVisited">The most cells one search may visit.</param>
/// <param name="Step">The game's own count of steps, which times how often a walker with no route asks again.</param>
public readonly record struct WalkRequest(Vector3 Goal, float Stride, float Seconds, IReadOnlyList<ulong> Grids, uint MostVisited, ulong Step)
{
    /// <summary>
    /// The height a flyer or a swimmer keeps above the floor, zero to come down onto it; none, it walks. It takes the
    /// same routes, and comes lower where a doorway or a ceiling leaves less room. A swimmer's grid is one whose water
    /// isn't closed.
    /// </summary>
    public float? Height { get; init; }

    /// <summary>What it does when nothing joins it to its goal.</summary>
    public NoRoute NoRoute { get; init; }

    /// <summary>The whole route it keeps to between steps; none, every step is a search of its own.</summary>
    public WalkRoute? Route { get; init; }

    /// <summary>
    /// The very step it would take, no further than a stride, where its grid admits it and nothing stands on the way;
    /// only otherwise is a route looked for, and a step back to where this one would be free again isn't taken. It is for
    /// a move that must keep its line, such as circling someone, where going from the middle of one cell to the next would
    /// drift off it.
    /// </summary>
    public Vector3? Straight { get; init; }

    /// <summary>
    /// Whether its goal is a spot picked for it to go to, such as one to run to, and not someone. Someone may stand where no grid holds
    /// them, or in a cell that a shut door closes, and the walker goes to the nearest ground beside them (<see cref="WalkRules.Footing"/>).
    /// To a spot like that there is no way, nor to one with a shut door before it that its grid does not know, and it is told so, so that
    /// another can be picked.
    /// </summary>
    public bool ToSpot { get; init; }

    /// <summary>
    /// Who it goes for, to strike them up close; none, nobody. In a crowd (<see cref="WalkRules.Crowd"/>) it neither goes round them nor slows down
    /// before them. They have to be among everyone in it.
    /// </summary>
    public ulong? Whom { get; init; }

    /// <summary>Whether its goal is someone it closes in on until something else stops it, and no place to stop at itself.</summary>
    internal bool ClosesIn { get; init; }

    /// <summary>What it takes no notice of (<see cref="WalkRules.LeavesOut"/>).</summary>
    internal ReadOnlyMemory<ulong> LeavesOut { get; init; }

    internal void Validate()
    {
        if (!Bodies.Finite(Goal)) throw new ArgumentOutOfRangeException(nameof(Goal));
        if (!float.IsFinite(Stride) || Stride <= 0f) throw new ArgumentOutOfRangeException(nameof(Stride));
        if (!float.IsFinite(Seconds) || Seconds <= 0f) throw new ArgumentOutOfRangeException(nameof(Seconds));
        if (Height is float height && (!float.IsFinite(height) || height < 0f)) throw new ArgumentOutOfRangeException(nameof(Height));
        ArgumentOutOfRangeException.ThrowIfZero(MostVisited);
        ArgumentNullException.ThrowIfNull(Grids);
    }
}

/// <summary>What kind of step a walker is given. The game moves the body for each.</summary>
public enum WalkKind
{
    /// <summary>It stays where it is: it has arrived, others hold it, it waits for a way through, or it is down.</summary>
    Stay,
    /// <summary>It goes to the point, along its route.</summary>
    Walk,
    /// <summary>
    /// No grid it may walk on has its feet, or it was given none. The point is straight on toward its goal, and nothing has been checked: the
    /// game moves it as a body that collides, or not at all.
    /// </summary>
    Straight,
    /// <summary>It is set down at the point at once: a stand-in for a bad place close by, with no wall or shut door between them.</summary>
    SetDown,
    /// <summary>It stands in a cell that has closed around it. The point is on the way out the game's rule gave, with no wall or shut door before it.</summary>
    WayOut,
}

/// <summary>
/// The next step the walker takes. Worlds has moved nothing: a game puts the walker at <see cref="Feet"/>, or pushes its
/// body toward there, and turns it to <see cref="Yaw"/>.
/// </summary>
/// <param name="Kind">What kind of step it is.</param>
/// <param name="Feet">Where its feet go, no further than a stride.</param>
/// <param name="Yaw">Which way it faces.</param>
/// <param name="Route">What the Engine said of the way to its goal: a walker may walk nearer with <c>NoPath</c>. One given no grids has <c>Reached</c>.</param>
/// <param name="Grid">The grid it goes by; none, no grid had it.</param>
public readonly record struct WalkStep(WalkKind Kind, Vector3 Feet, float Yaw, NavigationPathOutcome Route, ulong? Grid)
{
    /// <summary>
    /// Where its route goes next, on the floor and no further than a stride, before other bodies and shut doors are thought
    /// of. <see cref="Feet"/> is where it goes after that. None, it goes by no route: it stands, or goes straight on, or the
    /// way out, or by the very step it asked for (<see cref="WalkRequest.Straight"/>). One held up by others still has it.
    /// </summary>
    public Vector3? Waypoint { get; init; }

    /// <summary>Whether a route joins it to its goal.</summary>
    public bool Joined => Route == NavigationPathOutcome.Reached;

    /// <summary>
    /// Whether this walker has had a way to its goal for <see cref="WalkRules.StuckAfter"/> seconds without coming any nearer
    /// along it, so that the game can pick another spot or give up. Always false when <see cref="WalkRules.StuckAfter"/> is null.
    /// </summary>
    public bool Stuck { get; init; }
}

/// <summary>How long a walker with no route waits before it asks again, in steps: longer each time, up to the most.</summary>
public sealed record WalkBackoff(ulong First, ulong Most)
{
    internal ulong After(ulong last) => last == 0 ? First : Math.Min(Most, last * 2);
}

/// <summary>The rules a game chooses for its walkers. Each has a plain default, and the game may give its own class.</summary>
public sealed record WalkRules
{
    /// <summary>How bodies keep out of each other's way; none, they may overlap.</summary>
    public IKeepApart? KeepApart { get; init; }

    /// <summary>
    /// The Engine's crowd that everyone on foot walks in, instead of <see cref="KeepApart"/>, which then is for flyers alone; none, each
    /// goes along its own route.
    /// </summary>
    public WalkCrowd? Crowd { get; init; }

    /// <summary>
    /// Where a walker off the grid, or whose goal is off it, is stood in for; not for a goal that is a mere spot
    /// (<see cref="WalkRequest.ToSpot"/>). A game whose walkers go after anyone wants one: someone right against a wall can stand
    /// where the grid has no cell. None, a walker off the grid goes straight, and one whose goal is off it stays where it is.
    /// </summary>
    public IFooting? Footing { get; init; }

    /// <summary>How a walker gets out of a cell that has closed around it.</summary>
    public IWayOut WayOut { get; init; } = new StraightOut();

    /// <summary>
    /// Whether a walker may be at a point: a swimmer out of its water, or a creature that never leaves its mist. It stays
    /// where it is rather than take a step refused here. None, it may be anywhere.
    /// </summary>
    public Func<Walker, Vector3, bool>? MayStep { get; init; }

    /// <summary>
    /// What a walker takes no notice of on its way: the numbers of boxes that cost more (<see cref="GridCells.Cost(ulong, Vector3, Vector3, uint)"/>). Whoever
    /// hasn't seen a fire, or isn't hurt by it, goes as if it weren't there, on the same grid as those who go round. It may change while somebody walks,
    /// and they look for their way anew. It is asked once a step for each who goes anywhere, and what it returns is read before it is asked again, so one
    /// list may serve for all. None, everything counts for everybody.
    /// </summary>
    public Func<Walker, ReadOnlyMemory<ulong>>? LeavesOut { get; init; }

    /// <summary>How long a walker with no route waits before it asks again; none, it asks every step.</summary>
    public WalkBackoff? Backoff { get; init; }

    /// <summary>
    /// After how many seconds a walker that has a way to its goal without coming any nearer along it is told so
    /// (<see cref="WalkStep.Stuck"/>), in ordinary walking and in a crowd alike; none, never. Set it long enough that a queue
    /// at a doorway isn't told as stuck while waiting its turn. In a crowd, <see cref="WalkCrowdTuning.StuckAfter"/> tries
    /// walking past the spot first, and <see cref="WalkStep.Stuck"/> is told only when that doesn't help either.
    /// </summary>
    public float? StuckAfter { get; init; }
}

/// <summary>A step somebody was told to take, for whoever watches, and how many steps ago.</summary>
internal readonly record struct Walked(Walker Walker, WalkRequest Request, WalkStep Step, int Age);

/// <summary>
/// Says where a walker's next step goes. The Engine owns the grids and the search; this tries the walker's grids in
/// turn, crosses from one to another where they overlap, goes as near as it can to a goal behind a shut door, keeps
/// bodies apart, and has an answer for a walker standing where it shouldn't. It never moves anyone.
/// </summary>
public sealed class Wayfinder(WalkGround ground, WalkRules rules)
{
    private static readonly Part timedAs = new("walking");

    /// <summary>How close to the nearest point it can reach a walker with no route counts as there, in metres.</summary>
    private const float NearestSlack = .05f;

    /// <summary>The Engine rounds a route's points to a millimetre: nearer to one than this, a walker is there.</summary>
    private const float Rounded = .002f;

    /// <summary>How far a walker waiting where it stood may be shoved before it asks again, in metres.</summary>
    private const float Shoved = .25f;

    /// <summary>How far a body may reach into a shut door, or a step held off one go, and count as nothing, in metres.</summary>
    private const float Touching = .0001f;

    /// <summary>The least share of its stride that a step round a shut door must bring a walker on along its route.</summary>
    private const float LeastOnwards = .01f;

    /// <summary>
    /// The least share of its stride that a step back and the very step asked for after it must bring a walker on together.
    /// Those going to and fro were seen to gain up to an eighth, and those that crept round the end of a wall more than this.
    /// </summary>
    private const float LeastGained = .2f;

    /// <summary>The most cells of its route a walker beside a shut door looks ahead over.</summary>
    private const int MostCellsAhead = 12;

    /// <summary>How far above and below a flyer's feet its floor is looked for, in metres.</summary>
    private const float FloorAbove = .25f, FloorBelow = 16f;

    /// <summary>How near its goal a walker is there, how much nearer along its way counts as progress, and how far a goal may jump before progress starts anew, in metres.</summary>
    private const float AtGoal = .05f, ProgressGains = .05f, GoalReset = 1f;

    private readonly float? stuckAfter = ValidateStuck(rules.StuckAfter);
    private readonly Dictionary<ulong, Wait> waits = [];
    private readonly Dictionary<ulong, Leg> legs = [];
    private readonly Dictionary<ulong, Track> tracks = [];
    private readonly List<ulong> trackIds = [];
    private readonly GridCrossings crossings = new(ground);

    private static float? ValidateStuck(float? seconds) =>
        seconds is float after && (!float.IsFinite(after) || after <= 0f) ? throw new ArgumentOutOfRangeException(nameof(rules), "StuckAfter must be positive and finite.") : seconds;

    /// <summary>How far along its way to a goal a walker has got, and for how long it has made no progress.</summary>
    private struct Track
    {
        internal Vector3 Goal;
        internal Vector3 PrevFeet;
        internal ulong Grid;
        internal uint LeastCells;
        internal float LeastDist;
        internal float LeastGoal;
        internal float LeastCrowd;
        internal float Stalled;
    }

    /// <summary>
    /// A walker with no route: from where, where it last stood in an open cell, what for, over what ground, until when it
    /// doesn't ask again, and where it can get nearest.
    /// </summary>
    private readonly record struct Wait(Vector3 From, Vector3 Open, Vector3 Goal, ulong Ground, ulong Until, ulong Steps, Vector3 Nearest, ulong Grid, NavigationPathOutcome Outcome, bool ToSpot);

    /// <summary>
    /// What a search said of the way to a point: the next place on it and its cell, where the walker's own cell is stood in, and the
    /// cells of it only for a walker that keeps the whole route.
    /// </summary>
    private readonly record struct Way(NavigationPathOutcome Outcome, Vector3 Next, PlanarNavCell NextCell, Vector3 Own, Vector3? Nearest, ReadOnlyMemory<PlanarNavCell> Cells, uint PathCells = 0);

    /// <summary>Where the cell is stood in that a walker's last step led on from, the next place of its route then, and on which grid.</summary>
    private readonly record struct Leg(Vector3 From, Vector3 Next, ulong Grid)
    {
        /// <summary>
        /// Whether a walker is still on it: nearer to the line than half its length, up and down as well. One that fell off it, or was
        /// thrown, isn't.
        /// </summary>
        internal bool Holds(Vector3 floor) => Vector3.Distance(Bodies.OnLine(floor, From, Next), floor) <= Vector3.Distance(From, Next) / 2f;
    }

    public WalkGround Ground => ground;
    public WalkRules Rules => rules;

    /// <summary>The next step of a walker on its way to a goal.</summary>
    public WalkStep Step(in Walker walker, in WalkRequest request)
    {
        using Timing timing = timedAs.Time();
        WalkStep step = rules.LeavesOut is null ? Taken(walker, request) : Taken(walker, request with { LeavesOut = rules.LeavesOut(walker) });
        if (Watched is not null) Watched[walker.Id] = new Walked(walker, request, step, 0);
        return step;
    }

    /// <summary>The last steps of everyone who goes anywhere, while an overlay watches them; none, nobody does and nothing is kept.</summary>
    internal Dictionary<ulong, Walked>? Watched { get; set; }

    private WalkStep Taken(in Walker walker, in WalkRequest request)
    {
        request.Route?.ResetScratch();
        WalkStep step = Chosen(walker, request, out uint pathCells, out Vector3? wayNext);
        // A flyer still rises or sinks to its height.
        if (TakesBack(walker, request, step)) step = request.Height is null ? step with { Kind = WalkKind.Stay, Feet = walker.Feet } : step with { Feet = walker.Feet with { Y = step.Feet.Y } };
        // Whoever stands may be pressed along by others.
        if (rules.MayStep is not null && (step.Kind != WalkKind.Stay || (step.Feet.X, step.Feet.Z) != (walker.Feet.X, walker.Feet.Z)) && !rules.MayStep(walker, step.Feet))
            step = step with { Kind = WalkKind.Stay, Feet = walker.Feet };
        return CheckStuck(walker, request, step, pathCells, wayNext);
    }

    private WalkStep CheckStuck(in Walker walker, in WalkRequest request, in WalkStep step, uint pathCells, Vector3? wayNext)
    {
        if (stuckAfter is not float limit) return step;
        if (walker.Down || request.Grids.Count == 0 || !step.Joined || step.Kind is not (WalkKind.Walk or WalkKind.Stay) || step.Grid is not ulong grid)
        {
            tracks.Remove(walker.Id);
            return step;
        }
        Vector3 floor = walker.Feet;
        float goalDist = request.Height is null ? Bodies.Planar(request.Goal - floor) : Vector3.Distance(request.Goal, floor);
        if (goalDist <= AtGoal)
        {
            tracks.Remove(walker.Id);
            return step;
        }
        float? crowdLeft = rules.Crowd is WalkCrowd crowd && request.Height is null ? crowd.WayLeft(walker.Id) : null;
        uint cells = pathCells;
        float distToNext = wayNext is Vector3 wn ? Bodies.Planar(wn - floor) : goalDist;
        if (cells <= 1) (cells, distToNext) = (1, goalDist);

        ref Track track = ref CollectionsMarshal.GetValueRefOrAddDefault(tracks, walker.Id, out bool exists);
        float moved = exists ? Vector3.Distance(request.Goal, track.Goal) : 0f;
        if (!exists || track.Grid != grid || moved > GoalReset)
        {
            track = new Track { Goal = request.Goal, PrevFeet = floor, Grid = grid, LeastCells = cells, LeastDist = distToNext, LeastGoal = goalDist, LeastCrowd = crowdLeft ?? float.MaxValue, Stalled = 0f };
            return step;
        }
        bool walkerMoved = Vector3.DistanceSquared(floor, track.PrevFeet) > 1e-6f;
        if (moved > 0f)
        {
            // Credit only the signed range change caused by the goal's own motion at the walker's previous position,
            // so sideways pacing of a quarry does not give a stationary walker false progress while chasing a departing target still does.
            float goalDelta = request.Height is null
                ? Bodies.Planar(request.Goal - track.PrevFeet) - Bodies.Planar(track.Goal - track.PrevFeet)
                : Vector3.Distance(request.Goal, track.PrevFeet) - Vector3.Distance(track.Goal, track.PrevFeet);
            track.LeastGoal = MathF.Max(0f, track.LeastGoal + goalDelta);
            if (track.LeastCrowd < float.MaxValue) track.LeastCrowd = MathF.Max(0f, track.LeastCrowd + goalDelta);
            if (cells <= 1) track.LeastDist = MathF.Max(0f, track.LeastDist + goalDelta);
            track.Goal = request.Goal;
        }
        track.PrevFeet = floor;
        bool canProgress = walkerMoved || moved == 0f;
        bool progressed = false;
        if (crowdLeft is float cl)
        {
            if (track.LeastCrowd == float.MaxValue) track.LeastCrowd = cl;
            else if (canProgress && cl < track.LeastCrowd - ProgressGains)
            {
                track.LeastCrowd = cl;
                progressed = true;
            }
            else if (!canProgress && cl < track.LeastCrowd) track.LeastCrowd = cl;
        }
        if (canProgress && goalDist < track.LeastGoal - ProgressGains)
        {
            track.LeastGoal = goalDist;
            progressed = true;
        }
        else if (!canProgress && goalDist < track.LeastGoal) track.LeastGoal = goalDist;
        if (cells > 1)
        {
            if (track.LeastCells <= 1 || cells < track.LeastCells)
            {
                if (canProgress && track.LeastCells > 1 && cells < track.LeastCells) progressed = true;
                track.LeastCells = cells;
                track.LeastDist = distToNext;
            }
            else if (cells == track.LeastCells && canProgress && distToNext < track.LeastDist - ProgressGains)
            {
                track.LeastDist = distToNext;
                progressed = true;
            }
            else if (cells == track.LeastCells && !canProgress && distToNext < track.LeastDist) track.LeastDist = distToNext;
        }
        track.Stalled = progressed ? 0f : track.Stalled + request.Seconds;
        bool stuck = track.Stalled >= limit;
        if (stuck && rules.Crowd is WalkCrowd c && request.Height is null && c.WaitingOnEscape(walker, request.Goal))
            stuck = false;
        return stuck ? step with { Stuck = true } : step;
    }

    /// <summary>
    /// Whether a step looked for because the very step asked for wasn't free (<see cref="WalkRequest.Straight"/>) leads back
    /// to where that one is free again: the walker would go to and fro between the two. At the end of a wall it isn't, and a
    /// step back is the way round.
    /// </summary>
    private bool TakesBack(in Walker walker, in WalkRequest request, in WalkStep step)
    {
        // In a crowd others shove it, and to refuse that would leave it stuck between them.
        if (rules.Crowd is not null && request.Height is null) return false;
        if (request.Straight is not Vector3 straight || step.Kind != WalkKind.Walk || step.Waypoint is null) return false;
        Vector3 back = (step.Feet - walker.Feet) with { Y = 0f }, on = Bodies.Within(walker.Feet, straight with { Y = walker.Feet.Y }, request.Stride) - walker.Feet;
        if (Vector3.Dot(back, on) >= 0f || (back + on).Length() >= request.Stride * LeastGained) return false;
        Vector3 floor = step.Feet;
        if (request.Height is float height) floor.Y = ground.FloorUnder(floor, FloorAbove, FloorBelow + height) ?? floor.Y;
        return Free(walker.Body, request, floor, floor + on) is not null;
    }

    /// <summary>The first grid that lets a body take a step just as it is asked for, with nothing in its way; none, no grid does.</summary>
    private ulong? Free(BodySize body, in WalkRequest request, Vector3 floor, Vector3 to)
    {
        for (int i = 0; i < request.Grids.Count; i++)
            if (ground.Admits(request.Grids[i], floor) && ground.Admits(request.Grids[i], to)
                && !ground.Walled(body, floor, to) && ground.ClearWay(body, floor, to)) return request.Grids[i];
        return null;
    }

    /// <summary>
    /// A flyer that is going nowhere: it rises or sinks to its height where it is. A walker stays as it is.
    /// </summary>
    public WalkStep Hover(in Walker walker, in WalkRequest request)
    {
        using Timing timing = timedAs.Time();
        request.Validate();
        if (stuckAfter is not null) tracks.Remove(walker.Id);
        if (walker.Down || request.Height is not float height || ground.FloorUnder(walker.Feet, FloorAbove, FloorBelow + height) is not float under)
            return new(WalkKind.Stay, walker.Feet, walker.Yaw, NavigationPathOutcome.Reached, null);
        WalkStep step = Placed(WalkKind.Walk, walker, request, walker.Feet with { Y = under }, walker.Yaw, NavigationPathOutcome.Reached, null);
        return rules.MayStep is null || rules.MayStep(walker, step.Feet) ? step : step with { Kind = WalkKind.Stay, Feet = walker.Feet };
    }

    /// <summary>
    /// A step of a walker that isn't going anywhere, in a crowd (<see cref="WalkRules.Crowd"/>): it makes way for one who cannot get by, and
    /// comes back. One that asks for none holds its ground, as does everyone without a crowd.
    /// </summary>
    /// <param name="walker">Who rests.</param>
    /// <param name="faces">What it looks at while it stands.</param>
    /// <param name="seconds">How long the step is.</param>
    public WalkStep Rest(in Walker walker, Vector3 faces, float seconds)
    {
        if (stuckAfter is not null) tracks.Remove(walker.Id);
        if (walker.Down || rules.Crowd is not WalkCrowd crowd) return new(WalkKind.Stay, walker.Feet, Facing.Yaw(faces - walker.Feet, walker.Yaw), NavigationPathOutcome.Reached, null);
        ApartStep rests = crowd.Resting(walker, seconds, faces, ground);
        bool stays = rests.Held || rules.MayStep is not null && !rules.MayStep(walker, rests.Floor);
        return new(stays ? WalkKind.Stay : WalkKind.Walk, stays ? walker.Feet : rests.Floor, rests.Yaw, NavigationPathOutcome.Reached, null);
    }

    /// <summary>
    /// The last bit to a place, straight there past those in a crowd who queue for the same opening; none, somebody or a wall is in
    /// the way.
    /// </summary>
    internal WalkStep? LastBit(in Walker walker, Vector3 place, in Gait gait)
    {
        if (rules.Crowd is not WalkCrowd crowd || gait.Height is not null || ground.Walled(walker.Body, walker.Feet, place) || !crowd.Frees(walker, place)) return null;
        Vector3 next = Bodies.Within(walker.Feet, place with { Y = walker.Feet.Y }, gait.Stride);
        next.Y = ground.FloorUnder(next, FloorAbove, FloorAbove) ?? next.Y;
        if (rules.MayStep is not null && !rules.MayStep(walker, next)) return null;
        crowd.Walks(walker, next);
        return new(WalkKind.Walk, next, Facing.Yaw(place - walker.Feet, walker.Yaw), NavigationPathOutcome.Reached, null);
    }

    private WalkStep Chosen(in Walker walker, in WalkRequest request, out uint pathCells, out Vector3? wayNext)
    {
        (pathCells, wayNext) = (0, null);
        request.Validate();
        if (walker.Down) return new(WalkKind.Stay, walker.Feet, walker.Yaw, NavigationPathOutcome.Reached, null);
        if (request.Grids.Count == 0) return Straight(walker, request, NavigationPathOutcome.Reached);
        Vector3 floor = walker.Feet;
        if (request.Height is float height)
        {
            if (ground.FloorUnder(walker.Feet, FloorAbove, FloorBelow + height) is not float under) return Straight(walker, request, NavigationPathOutcome.StartNotWalkable);
            floor.Y = under;
        }
        // A door or a cell that has changed, or a goal that has moved, is worth asking about at once. So is having been
        // shoved elsewhere.
        if (rules.Backoff is not null && waits.TryGetValue(walker.Id, out Wait wait) && request.Step < wait.Until
            && wait.ToSpot == request.ToSpot && Vector3.DistanceSquared(wait.Goal, request.Goal) <= 1f && wait.Ground == ground.Published(request.Grids, request.Step)
            && Stands(walker.Id, wait, floor, request.NoRoute)) return Near(walker, request, floor, wait.Nearest, wait.Grid, wait.Outcome);

        if (request.Route?.Next(floor, request.Goal, request.LeavesOut.Span, toSpot: request.ToSpot) is Vector3 point && StillEnds(walker, request, request.Route)
            && !Shut(walker, request, request.Route.Grid.Id, request.Route.OwnStand(floor), point, request.Route.EndFor(request.Goal)))
        {
            (pathCells, wayNext) = ((uint)Math.Max(1, request.Route.Points.Count - request.Route.Index), point);
            return Along(walker, request, floor, request.Route, point, request.Route.EndFor(request.Goal), NavigationPathOutcome.Reached);
        }

        if (request.Straight is Vector3 straight)
        {
            straight = Bodies.Within(floor, straight, request.Stride);
            if (Free(walker.Body, request, floor, straight) is ulong free)
            {
                (pathCells, wayNext) = (1, request.Goal);
                return rules.Crowd is not null && request.Height is null ? Heading(walker, request, floor, straight, free)
                    : Onward(walker, request, floor, straight, straight, request.Goal, free, NavigationPathOutcome.Reached) with { Waypoint = null };
            }
        }

        Way route = default, first = default, closed = default;
        ulong? carrying = null, holding = null, closing = null;
        for (int i = 0; i < request.Grids.Count; i++)
        {
            ulong grid = request.Grids[i];
            route = Search(walker, request, grid, floor, request.Goal);
            if (route.Outcome is NavigationPathOutcome.StartNotWalkable or NavigationPathOutcome.ProjectionUnavailable) continue;
            // The first that holds both ends is believed when nothing joins them there: a later one may know nothing of the wall or
            // the gate between. After one that lacks only the goal, it may be a cell cut off from all others that says so.
            if (route.Outcome is NavigationPathOutcome.NoPath && holding is not null)
            {
                if (closing is null) (closed, closing) = (route, grid);
                continue;
            }
            if (holding is null) (first, holding) = (route, grid);
            if (route.Outcome is NavigationPathOutcome.GoalNotWalkable) continue;
            carrying = grid;
            break;
        }
        if (holding is not ulong start) return OffEveryGrid(walker, request, floor, route.Outcome);

        Vector3 goal = request.Goal;
        RouteEnd end = RouteEnd.Goal;
        if (carrying is not ulong carrier)
        {
            // A goal no grid holds is answered by the first grid that took the start.
            (route, carrier) = (first, start);
            // No one grid has a way: the one that took the start carries the walker to where it overlaps one that holds the goal,
            // from where that one takes it on.
            if (request.Grids.Count > 1 && crossings.Find(walker.Id, floor, goal, start, request.Grids, request.MostVisited, request.Step) is Vector3 crossing)
                (route, goal, end) = (Search(walker, request, start, floor, crossing), crossing, RouteEnd.Crossing);
            else if (closing is ulong none) (route, carrier) = (closed, none);
            else if (!request.ToSpot && rules.Footing?.StandIn(new(start, walker, goal, goal, FootingFor.Goal)) is Vector3 beside)
                (route, goal, end) = (Search(walker, request, start, floor, beside), beside, RouteEnd.Beside);
            // The Engine says a goal is off the grid before it says the walker's own cell is closed.
            if (route.Outcome == NavigationPathOutcome.GoalNotWalkable && Search(request with { Route = null, MostVisited = 1 }, start, floor, floor) is { Outcome: not NavigationPathOutcome.Reached } own) route = own;
        }
        // A door closes the cell of someone right against it, and the Engine names no nearest point to a closed goal.
        if (route.Outcome == NavigationPathOutcome.GoalBlocked && !request.ToSpot && ground.BesideDoor(carrier, walker.Body, goal) is Vector3 open)
            (route, goal, end) = (Search(walker, request, carrier, floor, open), open, RouteEnd.Beside);
        Vector3? instead = end == RouteEnd.Goal ? null : goal;
        if (route.Outcome == NavigationPathOutcome.Reached && end != RouteEnd.Crossing && StopsAt(walker, carrier, goal, request.ClosesIn) is Vector3 clear
            && clear != goal && Search(walker, request, carrier, floor, clear) is { Outcome: NavigationPathOutcome.Reached } there)
            (route, goal, end) = (there, clear, RouteEnd.Beside);
        if (route.Outcome == NavigationPathOutcome.Reached && Shut(walker, request, carrier, route.Own, route.Next, goal)) route = route with { Outcome = NavigationPathOutcome.GoalBlocked, Nearest = floor };
        switch (route.Outcome)
        {
            case NavigationPathOutcome.Reached:
                waits.Remove(walker.Id);
                if (request.Route is WalkRoute whole && whole.Grid.Id == carrier) whole.Take(route.Cells.Span, route.Own, floor, goal, request.Goal, end, request.LeavesOut.Span, instead, StopFor(walker, request), request.ToSpot);
                (pathCells, wayNext) = (route.PathCells, Bodies.Planar(route.Next - goal) <= Rounded ? goal with { Y = route.Next.Y } : route.Next);
                return Along(walker, request, floor, route, goal, carrier, route.Outcome);
            case NavigationPathOutcome.StartBlocked or NavigationPathOutcome.StartNotTraversable:
                // Not a failed route: nothing is counted against it, and it walks on by itself once it is out.
                Vector3 outside = rules.WayOut.Toward(walker, floor, request.Goal, carrier);
                // Closed cells don't stop it, but a wall or a shut door does: there it waits, as at any other.
                return ground.Walled(walker.Body, floor, Bodies.Within(floor, outside, request.Stride + walker.Body.Radius))
                    ? Waiting(walker, request, floor, carrier, route.Outcome)
                    : Toward(WalkKind.WayOut, walker, request, floor, outside, route.Outcome, carrier);
            default:
                Vector3 nearest = route.Nearest ?? floor;
                nearest = StopsAt(walker, carrier, nearest, closesIn: false) ?? nearest;
                if (rules.Backoff is not null)
                {
                    ulong steps = rules.Backoff.After(waits.TryGetValue(walker.Id, out Wait last) ? last.Steps : 0);
                    waits[walker.Id] = new(floor, floor, request.Goal, ground.Published(request.Grids, request.Step), request.Step + steps, steps, nearest, carrier, route.Outcome, request.ToSpot);
                }
                return Near(walker, request, floor, nearest, carrier, route.Outcome);
        }
    }

    /// <summary>One without a way is given another place next. However near the last that is, a way to it is looked for at once.</summary>
    internal void AskAgain(ulong walker)
    {
        waits.Remove(walker);
        tracks.Remove(walker);
    }

    /// <summary>
    /// Whether the way to a mere spot goes on through a shut door that the grid doesn't know. The walker would stand before it for good, with
    /// a route. Someone behind it is still gone up to.
    /// </summary>
    private bool Shut(in Walker walker, in WalkRequest request, ulong grid, Vector3 own, Vector3 next, Vector3 goal)
    {
        if (!request.ToSpot || ground.KnowsDoors(grid)) return false;
        // The leaf holds it off by as much as it is wide.
        float far = Bodies.Planar(next - own), left = walker.Body.Radius;
        if (far <= Rounded || !ground.DoorBetween(walker.Body, own, own + (next - own) * ((far + left) / far))) return false;
        // Past the next cell the way may turn aside before the door, and is followed for as far as that.
        while (Bodies.Planar(next - goal) > Rounded)
        {
            if (ground.DoorBetween(walker.Body, own, next)) return true;
            if (left <= 0f) return false;
            Way on = Search(request with { Route = null }, grid, next, goal);
            if (on.Outcome != NavigationPathOutcome.Reached) return true;
            float further = Bodies.Planar(on.Next - next);
            if (further <= Rounded) break;
            left -= further;
            (own, next) = (next, on.Next);
        }
        far = Bodies.Planar(next - own);
        return ground.DoorBetween(walker.Body, own, far <= Rounded || left <= 0f ? next : own + (next - own) * ((far + left) / far));
    }

    /// <summary>
    /// Whether a kept route still ends where its walker is to stop, as a new search would have it: not if the game planned
    /// it to a place beside a shut door, or its goal has moved there since, or a door has moved.
    /// </summary>
    private bool StillEnds(in Walker walker, in WalkRequest request, WalkRoute route)
    {
        if (walker.Body.WalksIn is null || route.Crosses) return true;
        RouteStop stop = StopFor(walker, request);
        if (route.Settled(stop)) return true;
        Vector3 place = route.PlaceFor(request.Goal);
        if (Vector3.DistanceSquared(StopsAt(walker, route.Grid.Id, place, request.ClosesIn) ?? place, route.EndFor(request.Goal)) > Touching * Touching) return false;
        route.Settle(stop);
        return true;
    }

    private RouteStop StopFor(in Walker walker, in WalkRequest request) => new(walker.Body, request.Goal, request.ClosesIn, ground.Revision);

    /// <summary>
    /// The way to a point over a grid. Between one cell and the next a walker may be where the grid has nobody stand: low in a cell
    /// on a steep ramp, or in a third cell on its way across a corner. That third one may also have no way on, or the way from it may
    /// lead back to where the walker came from, because its body doesn't fit straight from there to the next: it would go to and fro
    /// on the edge for ever. So there it stays on the way it was on.
    /// </summary>
    private Way Search(in Walker walker, in WalkRequest request, ulong grid, Vector3 floor, Vector3 to)
    {
        Way way = Search(request, grid, floor, to);
        if (!legs.TryGetValue(walker.Id, out Leg leg) || leg.Grid != grid) return way;
        bool off = way.Outcome == NavigationPathOutcome.StartNotWalkable;
        if (off ? !leg.Holds(floor) : Bodies.Planar(way.Own - leg.From) <= Rounded) return way;
        bool leadsBack = way.Outcome == NavigationPathOutcome.Reached && Bodies.Planar(way.Next - leg.From) <= Rounded;
        if (!leadsBack && !off && way.Outcome != NavigationPathOutcome.NoPath) return way;
        Way before = Search(request, grid, leg.From, to);
        // Its goal may be off the grid as well, and is stood in for next.
        if (off && before.Outcome == NavigationPathOutcome.GoalNotWalkable) return before;
        if (before.Outcome != NavigationPathOutcome.Reached || Bodies.FromLine(floor, before.Own, before.Next) > Bodies.Planar(before.Next - before.Own) / 2f) return way;
        // A body may stand off the grid at the very place its way led to, where that lies on the edge of a step: the way goes on from there.
        if (off && Bodies.Planar(floor - before.Next) <= request.Stride && Bodies.Planar(before.Next - to) > Rounded
            && Search(request, grid, before.Next, to) is { Outcome: NavigationPathOutcome.Reached } on) before = on;
        // A door may have shut across it since, or a wall come up that the grid doesn't know yet.
        if (ground.Walled(walker.Body, floor, before.Next)) return way;
        if (off) return before;
        PlanarNavCell began = ground.Ask(grid, leg.From, leg.From, 1f, 1).NextPathCell;
        // Into any other cell beside its way it was shoved, and goes back.
        return Math.Abs(began.X - before.NextCell.X) == 1 && Math.Abs(began.Z - before.NextCell.Z) == 1 ? before : way;
    }

    private Way Search(in WalkRequest request, ulong grid, Vector3 floor, Vector3 to)
    {
        if (request.Route?.Grid.Id == grid)
        {
            NavigationStepResult whole = ground.AskWhole(request.Route, grid, floor, to, float.MaxValue, request.MostVisited, request.LeavesOut);
            return new(whole.Outcome, whole.NextWaypoint, whole.NextPathCell, whole.Start, whole.NearestPresent ? whole.Nearest : null, whole.Path, (uint)whole.Path.Length);
        }
        NavigationWaypointReadout step = ground.Ask(grid, floor, to, float.MaxValue, request.MostVisited, request.LeavesOut);
        return new(step.Outcome, step.NextWaypoint, step.NextPathCell, step.Start, step.NearestPresent ? step.Nearest : null, default, step.PathCells);
    }

    /// <summary>
    /// A step along a way just searched. It is rounded to a millimetre, as the Engine rounds its own. The Engine has rounded the
    /// place it leads to as well, and a goal is taken as it was asked for, or a step in the open would be rounded twice.
    /// </summary>
    private WalkStep Along(in Walker walker, in WalkRequest request, Vector3 floor, in Way way, Vector3 goal, ulong grid, NavigationPathOutcome why)
    {
        Vector3 next = Bodies.Planar(way.Next - goal) <= Rounded ? goal with { Y = way.Next.Y } : way.Next;
        legs[walker.Id] = new(way.Own, way.Next, grid);
        Vector3 to = MakesFor(walker.Body, floor, way.Own, next, goal, grid, request.Stride, null, out bool clearLine);
        return Onward(walker, request, floor, Millimetres(Bodies.Within(floor, to, request.Stride)), Millimetres(Bodies.Within(floor, next, request.Stride)), goal, grid, why, clearLine);
    }

    /// <summary>A step along a kept route, to its next point.</summary>
    private WalkStep Along(in Walker walker, in WalkRequest request, Vector3 floor, WalkRoute route, Vector3 next, Vector3 goal, NavigationPathOutcome why)
    {
        Vector3 own = route.OwnStand(floor);
        legs[walker.Id] = new(own, next, route.Grid.Id);
        Vector3 to = MakesFor(walker.Body, floor, own, next, goal, route.Grid.Id, request.Stride, route, out bool clearLine);
        return Onward(walker, request, floor, Bodies.Within(floor, to, request.Stride), Bodies.Within(floor, next, request.Stride), goal, route.Grid.Id, why, clearLine);
    }

    private static Vector3 Millimetres(Vector3 point)
    {
        return new(Rounds(point.X), Rounds(point.Y), Rounds(point.Z));
        static float Rounds(float value) => MathF.Round(value * 1000f, MidpointRounding.AwayFromZero) / 1000f;
    }

    /// <summary>
    /// What a walker makes for on its way to the next place of its route. The Engine has checked the line from where one cell is
    /// stood in to where the next is, and not the one from where the walker is. Beside the end of a wall that one may lead into
    /// the wall. Then the walker goes to the nearest place on the line that was checked, and on from there; or, if the way to that
    /// isn't clear either, to where its own cell is stood in.
    /// </summary>
    private Vector3 MakesFor(BodySize body, Vector3 floor, Vector3 own, Vector3 next, Vector3 goal, ulong grid, float stride, WalkRoute? kept, out bool clearLine)
    {
        clearLine = false;
        // Nobody has checked a line to a goal, which may lie anywhere in its cell.
        bool ends = Bodies.Planar(next - goal) <= Rounded;
        if (kept is not null ? kept.OnClearLine(floor, own, next, ends, Rounded) : !ends && Bodies.FromLine(floor, own, next) <= Rounded)
        {
            clearLine = kept is not null;
            return next;
        }
        if (ground.ClearWay(body, floor, next))
        {
            kept?.KeepClearLine(floor, next);
            return next;
        }
        // A body wider than the grid's may stand clear of a wall while its route's stand-points reach into it:
        // let it continue toward next (where OffWalls slides it along the wall) instead of pulling it back onto the wall line.
        float allowed = MathF.Max(ground.InWall(body, own), ground.InWall(body, next));
        if (allowed > Touching && ground.ClearWay(body, floor, next, allowed)) return next;
        if (!ends) return ToLine(next);
        // A goal close behind the end of a wall: by where its cell is stood in, as if the route ended there.
        Vector3 last = kept?.LastStand ?? ground.Ask(grid, goal, goal, 1f, 1).Start;
        if (Bodies.Planar(own - last) > Rounded)
            return Bodies.FromLine(floor, own, last) <= Rounded || ground.ClearWay(body, floor, last) ? last : ToLine(last);
        // The wall ends in the goal's own cell, or the goal lies where the body doesn't fit.
        return Bodies.FromLine(floor, own, next) > Rounded && ground.ClearWay(body, own, next) ? ToLine(next) : Slid(next, 0f);

        // To the nearest place on the line that is clear, and not to where the cell is stood in: from there it would leave the
        // line again at the same spot, and go to and fro for ever. A wall it touches already is no wall in the way.
        Vector3 ToLine(Vector3 to)
        {
            Vector3 line = Bodies.OnLine(floor, own, to);
            return ground.ClearWay(body, floor, line, ground.InWall(body, floor)) ? line : ToOwn();
        }
        // Even its own cell may be stood in round the corner from it. A body wider than the grid's stands there with part of it in the wall.
        Vector3 ToOwn() => Slid(own, ground.InWall(body, own));
        Vector3 Slid(Vector3 place, float allowed) => ground.AlongWalls(body, Bodies.Within(floor, place, stride), MathF.Max(allowed, ground.InWall(body, floor)));
    }

    /// <summary>
    /// Whether a walker with no route still stands in a cell nothing closes and, unless it is going nearer, about where it
    /// began to wait. The grid is asked only when it has moved, however little: the next cell may be closed.
    /// </summary>
    private bool Stands(ulong walker, in Wait wait, Vector3 floor, NoRoute choice)
    {
        if (floor == wait.Open) return true;
        if (choice == NoRoute.Wait && Vector3.DistanceSquared(wait.From, floor) > Shoved * Shoved || !ground.Admits(wait.Grid, floor)) return false;
        waits[walker] = wait with { Open = floor };
        return true;
    }

    /// <summary>
    /// Whether a body may stand at a place and strike one standing at <paramref name="from"/>, as a melee circle's slot
    /// must allow: ground the grid holding <paramref name="from"/> lets it stand on, clear of every shut door, no wall or
    /// shut door between them, and room for the body either side of the line between them. Off every grid only the walls
    /// and doors count.
    /// </summary>
    public bool Reaches(Vector3 from, Vector3 place, BodySize body, IReadOnlyList<ulong> grids)
    {
        if (ground.InDoor(body, place with { Y = from.Y }) > Touching || ground.Walled(body, from, place)) return false;
        for (int i = 0; i < grids.Count; i++)
        {
            if (!ground.Holds(grids[i], from)) continue;
            if (!ground.Admits(grids[i], place with { Y = from.Y })) return false;
            break;
        }
        Vector3 way = (place - from) with { Y = 0f };
        if (way.LengthSquared() < .000001f) return true;
        Vector3 across = Vector3.Normalize(new Vector3(-way.Z, 0f, way.X)) * body.Radius;
        return !ground.Walled(body, place, place + across) && !ground.Walled(body, place, place - across);
    }

    /// <summary>Forgets a walker that is gone.</summary>
    public void Forget(ulong walker)
    {
        waits.Remove(walker);
        legs.Remove(walker);
        tracks.Remove(walker);
        crossings.Forget(walker);
        rules.KeepApart?.Forget(walker);
        rules.Crowd?.Forget(walker);
        rules.Footing?.Forget(walker);
    }

    /// <summary>
    /// The world's origin has moved, and every walker with it. The ways they had found are looked for again on their grids, which
    /// have to have moved already. Whoever has come to rest in a crowd stays at rest.
    /// </summary>
    public void MoveOrigin(Vector3 by)
    {
        waits.Clear();
        legs.Clear();
        crossings.Clear();
        if (tracks.Count > 0)
        {
            trackIds.Clear();
            foreach (ulong id in tracks.Keys) trackIds.Add(id);
            for (int i = 0; i < trackIds.Count; i++)
            {
                ref Track track = ref CollectionsMarshal.GetValueRefOrNullRef(tracks, trackIds[i]);
                if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref track)) track.Goal += by;
            }
            trackIds.Clear();
        }
        rules.KeepApart?.MoveOrigin(by);
        rules.Crowd?.MoveOrigin(by);
    }

    /// <summary>Forgets every way and every wait kept for a walker, as when the ground they were found on has gone.</summary>
    public void ForgetPlaces()
    {
        waits.Clear();
        legs.Clear();
        tracks.Clear();
        crossings.Clear();
    }

    /// <summary>
    /// A step just the way it is asked for, in a crowd. The goal may lie the length of a chord away and the step round a circle, so the crowd isn't told
    /// that goal but a place straight ahead, as far as nothing is in the way.
    /// </summary>
    private WalkStep Heading(in Walker walker, in WalkRequest request, Vector3 floor, Vector3 straight, ulong grid)
    {
        Vector3 on = straight - floor, ahead = straight;
        float stride = on.Length();
        for (float far = WalkCrowd.Ahead; far > stride && stride > 0f; far /= 2f)
        {
            Vector3 to = floor + on * (far / stride);
            if (!ground.Admits(grid, to) || ground.Walled(walker.Body, floor, to) || !ground.ClearWay(walker.Body, floor, to)) continue;
            ahead = to;
            break;
        }
        ApartStep going = rules.Crowd!.Going(walker, new(grid, floor, straight, ahead, request.Stride, request.Seconds, request.Step), request.Whom ?? 0, ground, request.LeavesOut.Span, heading: true);
        return Placed(going.Held ? WalkKind.Stay : WalkKind.Walk, walker, request, going.Floor, going.Yaw, NavigationPathOutcome.Reached, grid);
    }

    /// <summary>
    /// A step along a grid to a point of a route, with shut doors and the other bodies thought of: beside a door a
    /// cell's middle, and any goal, may be nearer it than the body fits. The step straight at the route's next place, whatever
    /// wall is in its way, is for a crowd.
    /// </summary>
    private WalkStep Onward(in Walker walker, in WalkRequest request, Vector3 floor, Vector3 waypoint, Vector3 direct, Vector3 goal, ulong grid, NavigationPathOutcome route, bool clearLine = false)
    {
        Vector3 next = waypoint;
        if (rules.Crowd is WalkCrowd crowd && request.Height is null)
        {
            ApartStep going = Together(crowd, walker, request, floor, waypoint, goal, grid);
            return Placed(going.Held ? WalkKind.Stay : WalkKind.Walk, walker, request, going.Floor, going.Yaw, route, grid) with { Waypoint = next };
        }
        bool aside = direct != waypoint;
        if (walker.Body.WalksIn is not null) waypoint = PastDoors(walker.Body, request, floor, waypoint, goal, grid);
        else
        {
            (waypoint, goal) = (ground.HeldOff(walker.Body, floor, waypoint, request.Stride), ground.ClearOfDoors(walker.Body, goal));
            if (aside) direct = ground.HeldOff(walker.Body, floor, direct, request.Stride);
        }
        if (!clearLine) waypoint = OffWalls(walker.Body, floor, waypoint, grid, request.Stride);
        WalkWay way = new(grid, floor, waypoint, goal, request.Stride, request.Seconds, request.Step);
        ApartStep apart = rules.KeepApart?.Step(walker, aside ? way with { Direct = direct } : way, ground)
            ?? new(waypoint, Facing.Yaw(waypoint - floor, walker.Yaw), Held: false);
        bool still = apart.Held || apart.Floor == floor;
        return Placed(still && request.Height is null ? WalkKind.Stay : WalkKind.Walk, walker, request, apart.Floor, apart.Yaw, route, grid) with { Waypoint = next };
    }

    /// <summary>
    /// A step in a crowd. The crowd keeps to the cells of the grid, and a goal may lie past them, as one in a doorway does: over what is left the walker
    /// goes by itself, just as it would without a crowd. So does one that the crowd gets no further, until it is past the spot.
    /// </summary>
    private ApartStep Together(WalkCrowd crowd, in Walker walker, in WalkRequest request, Vector3 floor, Vector3 waypoint, Vector3 goal, ulong grid)
    {
        bool alone = crowd.FallsShort(walker, goal), stuck = !alone && crowd.MayBeStuck(walker, goal);
        Vector3 next = floor;
        if (alone || stuck)
        {
            next = Bodies.Within(floor, waypoint, request.Stride);
            next = ground.Walled(walker.Body, floor, next) ? floor : ground.HeldOff(walker.Body, floor, next, request.Stride);
        }
        if (!alone && !(stuck && crowd.GoesPast(walker, goal, next, request.Seconds)))
            return crowd.Going(walker, new(grid, floor, waypoint, goal, request.Stride, request.Seconds, request.Step), request.Whom ?? 0, ground, request.LeavesOut.Span);
        crowd.Walks(walker, next);
        return new(next, Facing.Yaw(goal - floor, walker.Yaw), Held: next == floor);
    }

    /// <summary>The step of a walker nothing joins to its goal: as near as the grid takes it, or none.</summary>
    private WalkStep Near(in Walker walker, in WalkRequest request, Vector3 floor, Vector3 nearest, ulong grid, NavigationPathOutcome why)
    {
        // One a door shut on goes all the way, until it is out of the leaf.
        if (request.NoRoute == NoRoute.GoNear && (Vector3.DistanceSquared(ground.ClearOfDoors(walker.Body, nearest), floor) > NearestSlack * NearestSlack
            || walker.Body.WalksIn is not null && ground.InDoor(walker.Body, floor) > Rounded && ground.InDoor(walker.Body, nearest) <= Touching))
        {
            // For a wide body the nearest place is one beside a shut door that is clear: a little off it won't do.
            if (request.Route?.Next(floor, nearest, request.LeavesOut.Span, nearest: true) is Vector3 point
                && (walker.Body.WalksIn is null || Vector3.DistanceSquared(request.Route.EndFor(nearest), nearest) <= Touching * Touching))
                return Along(walker, request, floor, request.Route, point, nearest, why);
            Way nearer = Search(walker, request, grid, floor, nearest);
            if (nearer.Outcome == NavigationPathOutcome.Reached)
            {
                if (request.Route is WalkRoute whole && whole.Grid.Id == grid) whole.Take(nearer.Cells.Span, nearer.Own, floor, nearest, nearest, RouteEnd.Nearest, request.LeavesOut.Span);
                return Along(walker, request, floor, nearer, nearest, grid, why);
            }
        }
        return Waiting(walker, request, floor, grid, why);
    }

    /// <summary>It waits, facing what it waits for, and in a crowd makes way; a flyer still rises or sinks to its height.</summary>
    private WalkStep Waiting(in Walker walker, in WalkRequest request, Vector3 floor, ulong grid, NavigationPathOutcome why) => rules.Crowd is not null && request.Height is null
        ? Rest(walker, request.Goal, request.Seconds) with { Route = why, Grid = grid }
        : Placed(request.Height is null ? WalkKind.Stay : WalkKind.Walk, walker, request, floor, Facing.Yaw(request.Goal - floor, walker.Yaw), why, grid);

    private WalkStep OffEveryGrid(in Walker walker, in WalkRequest request, Vector3 floor, NavigationPathOutcome why)
    {
        // In a press one is shoved close to a wall, where no cell has its feet. The crowd still knows where it is, and to put it back on a cell
        // would hold it against that wall.
        if (request.Height is null && rules.Crowd?.Carries(walker, request.Grids) is ulong carried)
        {
            ApartStep goes = Together(rules.Crowd, walker, request, floor, request.Goal, request.Goal, carried);
            return new(goes.Held ? WalkKind.Stay : WalkKind.Walk, goes.Floor, goes.Yaw, NavigationPathOutcome.Reached, carried);
        }
        if (rules.Footing is null) return Straight(walker, request, why);
        for (int i = 0; i < request.Grids.Count; i++)
        {
            if (rules.Footing.StandIn(new(request.Grids[i], walker, floor, request.Goal, FootingFor.Start)) is not Vector3 footing) continue;
            footing = ground.ClearOfDoors(walker.Body, footing);
            return !ground.Walled(walker.Body, floor, footing) && ground.HasRoom(walker.Body, footing) && rules.Footing.SetDown(walker, floor, footing, request.Step)
                ? new(WalkKind.SetDown, footing + Vector3.UnitY * Room(footing, request.Height ?? 0f, walker.Body), walker.Yaw, why, request.Grids[i])
                : Toward(WalkKind.Straight, walker, request, floor, footing, why, request.Grids[i]);
        }
        return Straight(walker, request, why);
    }

    /// <summary>How high over a floor a body may be, up to the height asked for, with its head under the ceiling.</summary>
    private float Room(Vector3 floor, float height, BodySize body) =>
        height > 0f ? Math.Clamp(ground.Headroom(floor, height + body.Height) - body.Height, 0f, height) : 0f;

    private static WalkStep Straight(in Walker walker, in WalkRequest request, NavigationPathOutcome why)
    {
        Vector3 to = Bodies.Within(walker.Feet, request.Goal + Vector3.UnitY * (request.Height ?? 0f), request.Stride);
        return new(WalkKind.Straight, to, Facing.Yaw(to - walker.Feet, walker.Yaw), why, null);
    }

    /// <summary>
    /// Where one that walks in less than its whole body stops for a place beside a shut door: where all of it is clear of
    /// the leaf. None, it stops at the place itself: it is as wide as it walks, or there is no such place, or it closes in
    /// on someone there with no room for that.
    /// </summary>
    private Vector3? StopsAt(in Walker walker, ulong grid, Vector3 place, bool closesIn)
    {
        BodySize body = walker.Body;
        if (body.WalksIn is null) return null;
        Vector3 clear = ground.ClearOfDoors(body, place);
        return clear == place ? null : ground.Fits(grid, body, place, clear) ? clear : closesIn ? null : ground.StandsClear(grid, body, place);
    }

    /// <summary>
    /// A place close by for one that stops with part of its body in a shut door, having been on its way past it, where all
    /// of it is clear; none when it is clear already, or there is none, or none <paramref name="within"/> reach of someone.
    /// </summary>
    internal Vector3? Clear(in Walker walker, in WalkRequest request, Within? within)
    {
        if (walker.Body.WalksIn is null || request.Height is not null || ground.InDoor(walker.Body, walker.Feet) <= Touching) return null;
        for (int i = 0; i < request.Grids.Count; i++)
            if (ground.Holds(request.Grids[i], walker.Feet)) return ground.StandsClear(request.Grids[i], walker.Body, walker.Feet, within);
        return null;
    }

    /// <summary>
    /// The next step on the way past shut doors, for one that walks in less than its whole body. Where there is room, all of
    /// it goes round a leaf that is in its way. In a passage too narrow for that it goes by as far off as it can, and only
    /// the capsule it walks in keeps clear.
    /// </summary>
    private Vector3 PastDoors(BodySize body, in WalkRequest request, Vector3 floor, Vector3 to, Vector3 goal, ulong grid)
    {
        // One about to go round a leaf counts too: the middle of its cell may lie behind it.
        if (!ground.ByDoor(body, floor, request.Stride)) return to;
        if (Onwards(request, grid, body, floor, goal) is Vector3 way)
        {
            float far = way.Length();
            if (far <= Touching) return floor;
            if (far <= request.Stride) return OnWay(floor + way);
            Vector3 onwards = way / far, ahead = floor + onwards * MathF.Min(far, body.Radius / 2f), clear = ground.ClearOfDoors(body, ahead);
            if (clear == ahead && ground.ClearOfDoors(body, to) == to) return to;
            // Round the leaf, looking ahead by the size of the body.
            float inWall = ground.InWall(body, floor), inDoor = ground.InDoor(body, floor), least = request.Stride * LeastOnwards;
            Vector3 round = Bodies.Within(floor, clear, request.Stride);
            if (inDoor <= Touching) round = ground.ClearOfDoors(body, round);
            round = ground.AlongWalls(body, round, inWall);
            if (far - Bodies.Planar(floor + way - round) > least && ground.InDoor(body, round) <= inDoor + Touching && ground.Fits(grid, body, floor, round, inWall)) return OnWay(round);
            // Past it, no nearer the leaf than the route takes it, and along the wall opposite once it is there.
            Vector3 heading = onwards, next = floor + onwards * request.Stride, off = ground.ClearOfDoors(body, next) - next;
            if (off != Vector3.Zero && Vector3.Dot(onwards, off) is < 0f and var toward) heading -= off * (toward / off.LengthSquared());
            if (heading.LengthSquared() > .0001f) heading = Vector3.Normalize(heading);
            if (ground.Along(body, floor + heading * request.Stride, heading, inWall) is Vector3 along) heading = along;
            Vector3 past = Bodies.Within(floor, ground.ClearOfDoors(body.Least, ground.AlongWalls(body, floor + heading * request.Stride, inWall)), request.Stride);
            if (far - Bodies.Planar(floor + way - past) > least && ground.Fits(grid, body, floor, past, inWall)) return OnWay(past);
        }
        return ground.HeldOff(body.Least, floor, to, request.Stride);

        // The route's own step may go aside on a slope where this one goes on, so the floor is looked for under this one.
        Vector3 OnWay(Vector3 step) => step with { Y = ground.FloorUnder(step with { Y = to.Y }, FloorAbove, FloorAbove) ?? to.Y };
    }

    /// <summary>
    /// How a route goes on as far ahead as a body reaches, or to where the body stops: nearer than that its cells may turn
    /// aside, or back to the middle of a passage, and take back what the body goes round.
    /// </summary>
    private Vector3? Onwards(in WalkRequest request, ulong grid, BodySize body, Vector3 floor, Vector3 goal)
    {
        Vector3 at = floor;
        for (int cells = 0; cells < MostCellsAhead && Bodies.Planar(at - floor) <= body.Radius; cells++)
        {
            NavigationWaypointReadout next = ground.Ask(grid, at, goal, float.MaxValue, request.MostVisited, request.LeavesOut);
            if (next.Outcome != NavigationPathOutcome.Reached) return null;
            if (next.NextWaypoint == at) break;
            at = next.NextWaypoint;
        }
        // Beside a door a body stops short of the route's last point.
        if (Bodies.Planar(at - goal) <= Rounded) at = ground.ClearOfDoors(body, goal) is var clear && ground.Fits(grid, body, goal, clear) ? clear : goal;
        return (at - floor) with { Y = 0f };
    }

    /// <summary>
    /// A step slid along any wall it would take the body's walking capsule (<see cref="BodySize.WalksIn"/> or full radius)
    /// into: the Engine opens a cell when its grid's body fits somewhere in it, so a step to a cell or for a wider body may
    /// reach into a wall it can pass beside. Where the body fits nowhere (as in a narrow gap) or sliding would lose forward
    /// progress, leave the grid, or press into a shut door, the route's step is followed.
    /// </summary>
    private Vector3 OffWalls(BodySize body, Vector3 floor, Vector3 to, ulong grid, float stride)
    {
        float into = ground.InWall(body, to);
        if (into <= Touching) return to;
        Vector3 step = (to - floor) with { Y = 0f };
        float stepSq = step.LengthSquared();
        if (stepSq <= Touching * Touching) return to;
        float stands = ground.InWall(body, floor);
        Vector3 along = Bodies.Within(floor, ground.AlongWalls(body, to, 0f), stride);
        float after = ground.InWall(body, along);
        if (after >= into - Touching || after > stands + Touching) return to;
        if (Vector3.Dot((along - floor) with { Y = 0f }, step) < stepSq * .25f) return to;
        if (!ground.Admits(grid, along) || ground.Walled(body, floor, along)) return to;
        float door = ground.InDoor(body.Least, along);
        if (door > Touching && door > MathF.Max(ground.InDoor(body.Least, floor), ground.InDoor(body.Least, to)) + Touching) return to;
        return along;
    }

    /// <summary>A stride straight at a point no route was asked for.</summary>
    private WalkStep Toward(WalkKind kind, in Walker walker, in WalkRequest request, Vector3 floor, Vector3 point, NavigationPathOutcome why, ulong grid)
    {
        Vector3 to = Bodies.Within(floor, point, request.Stride);
        if (kind == WalkKind.WayOut)
        {
            Vector3 whole = ground.HeldOff(walker.Body, floor, to, request.Stride);
            // In a passage too narrow for all of it, that would be into the wall opposite.
            to = walker.Body.WalksIn is not null && ground.InWall(walker.Body, whole) > ground.InWall(walker.Body, floor) + Touching ? ground.HeldOff(walker.Body.Least, floor, to, request.Stride) : whole;
        }
        return Placed(kind, walker, request, to, Facing.Yaw(to - floor, walker.Yaw), why, grid);
    }

    /// <summary>
    /// Lifts a step on the floor to the height the walker keeps, as far as the ceiling lets its whole body, and a stride
    /// at a time. It sinks where it is until there is room for it to go on, rather than put its head through a lintel.
    /// </summary>
    private WalkStep Placed(WalkKind kind, in Walker walker, in WalkRequest request, Vector3 floor, float yaw, NavigationPathOutcome route, ulong? grid)
    {
        if (request.Height is not float height) return new(kind, floor, yaw, route, grid);
        Vector3 across = (floor - walker.Feet) with { Y = 0f };
        float tall = walker.Body.Height, room = ground.Headroom(floor, height + tall);
        if (across.LengthSquared() > .000001f)
        {
            across = Vector3.Normalize(across) * walker.Body.Radius;
            room = MathF.Min(room, MathF.Min(ground.Headroom(floor + across, height + tall), ground.Headroom(floor - across, height + tall)));
        }
        float top = Math.Clamp(room - tall, 0f, height);
        Vector3 to = floor with { Y = walker.Feet.Y + Math.Clamp(floor.Y + top - walker.Feet.Y, -request.Stride, request.Stride) };
        if (to.Y > floor.Y + top + .001f && top < height) (to.X, to.Z) = (walker.Feet.X, walker.Feet.Z);
        return new(to == walker.Feet && kind == WalkKind.Walk ? WalkKind.Stay : kind, to, yaw, route, grid);
    }
}
