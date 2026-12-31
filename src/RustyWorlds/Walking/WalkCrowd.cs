using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <param name="Room">How far walkers like to keep from each other's bodies where there is space, in metres. In a press they touch.</param>
/// <param name="Acceleration">How fast they gain and lose speed, in metres a second each second: 2 for somebody strolling, 20 and more for a creature in a fight.</param>
/// <param name="Narrows">
/// The part of its radius one takes that turns sideways in a press, and so how much they shove past one another: .6 for a person. With 1 a beast
/// keeps its whole width, and a pack waits in turn before a doorway. At .9 it squeezes by a tenth, which is hardly seen, and shoves past, though
/// less than with <see cref="BodiesApart"/>. The less, the further they reach into each other's bodies.
/// </param>
/// <param name="Restless">
/// How long one that can't get on stands behind the others before it looks for a gap beside them, in seconds: half a second for a pack in a fight,
/// longer for a patient crowd. Without it, it stands until they move.
/// </param>
/// <param name="StuckAfter">
/// After how many seconds one that the crowd gets no nearer to its goal, though it has nobody to wait for, goes on by itself as it would without a crowd,
/// until it is past the spot (<see cref="WalkCrowd.TimesStuck"/>). A slow one gets the time it takes to cross two large cells. None, never: to see what the Engine's crowd does alone.
/// </param>
public sealed record WalkCrowdTuning(float Room = .1f, float Acceleration = 30f, float Narrows = 1f, float? Restless = null, float? StuckAfter = 1.5f);

/// <summary>A time when the crowd got somebody no further and they went on by themselves.</summary>
/// <param name="Walker">Who.</param>
/// <param name="Feet">Where they were stuck.</param>
/// <param name="Goal">Where they were going.</param>
/// <param name="Grid">The grid they walked on.</param>
/// <param name="Body">How big they are.</param>
/// <param name="Speed">How fast they go, in metres a second.</param>
public readonly record struct CrowdStuck(ulong Walker, Vector3 Feet, Vector3 Goal, ulong Grid, BodySize Body, float Speed);

/// <summary>
/// Everyone who walks on a grid, walked together by the Engine's crowd (<see cref="ICrowdService"/>): they go round one another, pass
/// a door in turn and shove by one who stands in their way. A <see cref="Wayfinder"/> with these in its rules says where each is going, and
/// hands out the steps the crowd has for them.
/// </summary>
/// <remarks>
/// <para>
/// In every step of the game each walker asks its <see cref="Wayfinder"/> for a step, or for one while it rests, and the game puts it where that
/// says. Then the game calls <see cref="Step"/> once, which thinks of where everyone goes next. So a walker sets off a step after it
/// first asks.
/// </para>
/// <para>
/// To ask moves nobody. One that asks and isn't put there, because it is striking or has been thrown, is taken to be where it stands, and one that
/// doesn't ask at all holds its ground. The others go round both.
/// </para>
/// </remarks>
/// <param name="crowds">The Engine's crowds.</param>
/// <param name="session">Where they walk.</param>
/// <param name="about">Everyone whose body counts, a player among them: the game's own list over its live actors, read when the crowd steps.</param>
/// <param name="tuning">How they walk.</param>
public sealed class WalkCrowd(ICrowdService crowds, SpatialSession session, IReadOnlyList<Walker> about, WalkCrowdTuning tuning) : IDisposable
{
    private static readonly Part timedAs = new("walking together");

    /// <summary>How near where it was told to go a walker counts as having gone there, in metres: games keep places more or less exactly.</summary>
    private const float There = .002f;

    /// <summary>
    /// How near its goal one is there, and how far the goal moves before the crowd hears of it, in metres and as a share of the way to it. A new goal
    /// has the crowd think afresh, and one in a press loses what it had gained, so a goal that moves a little all the time isn't sent all the time.
    /// </summary>
    private const float Within = .05f, Moved = .1f, MovedShare = .05f;

    /// <summary>How far ahead of one that only heads a way, as round its target, its goal lies, in metres. It is there never, and so never slows down for it.</summary>
    internal const float Ahead = 1f;

    /// <summary>How far one going by itself may brush past another's body, in metres.</summary>
    private const float Brushes = .03f;

    /// <summary>
    /// How fast one is moved at the least when the crowd has it somewhere else at once, in metres a second. The Engine parts two who were put into each
    /// other in one step, and sets one at the edge of a grid down where that has a cell. It walks there, and isn't seen to jump.
    /// </summary>
    private const float Shoved = 3f;

    /// <summary>One moved this far in a step by its game was put somewhere else, and isn't on its way, in metres.</summary>
    private const float SetDown = 1f;

    /// <summary>One slower than this doesn't get on, in metres a second.</summary>
    private const float Stuck = .15f;

    /// <summary>How far to the side one looks for a gap, in its radii, how far back at the same time, as a share of that, and for how long, in seconds.</summary>
    private const float Beside = 1.5f, Back = .4f, Looks = .5f;

    /// <summary>By how much the way left has to shrink for one to have got on, and how much further it may get at once before that is another way, in metres.</summary>
    private const float Gains = .05f, OtherWay = .5f;

    /// <summary>What one walks at the least before it can be known that it gets no nearer, in metres: the way left shrinks by a whole cell at a time.</summary>
    private const float Cells = 2.5f;

    /// <summary>For how long one may have had nobody to wait for before it counts as stuck, in seconds, and how near those are that it may wait for, in metres between the two bodies.</summary>
    private const float Sure = .5f, Company = 3f;

    /// <summary>How far one that was stuck goes by itself, in metres. If it is stuck again that close to the same spot, it goes twice as far as the last time.</summary>
    private const float Past = 1.5f;

    /// <summary>How far before it nobody may stand while it goes by itself, in metres. It is asked in every step, and the way may turn off soon.</summary>
    private const float Clear = .5f;

    private readonly CrowdStuck[] stuck = new CrowdStuck[16];
    private readonly Dictionary<ulong, One> ones = [];
    private readonly Crowd crowd = crowds.Create(session, CrowdStepping.Product);
    private CrowdBody[] bodies = new CrowdBody[16];
    private CrowdGoal[] goals = new CrowdGoal[16];
    private CrowdPlace[] places = new CrowdPlace[16];
    private CrowdWalker[] walkers = new CrowdWalker[16];
    private ulong[] gone = new ulong[16];
    private ulong steps, grid;

    private enum Asked { Nothing, Rest, Way, Itself }

    private sealed class One
    {
        /// <summary>As the Engine has them.</summary>
        internal CrowdBody Body;
        internal CrowdGoal Goal;
        /// <summary>Where the crowd has it, and how it goes or would like to.</summary>
        internal Vector3 At, Velocity;
        internal CrowdState State;
        /// <summary>Where its feet were when the crowd last stepped, and where it was told to go since.</summary>
        internal Vector3 Stood, Told;
        internal Asked Asked;
        internal Vector3 Wants;
        internal ulong Whom;
        /// <summary>It only heads that way, and has no place to come to.</summary>
        internal bool Heading;
        internal float Speed;
        internal ulong Grid, Seen;
        /// <summary>What it takes no notice of on its way, how many that are, and whether the Engine has yet to hear of it.</summary>
        internal ulong[] LeavesOut = [];
        internal int Leaves;
        internal bool LeavesOther;
        /// <summary>For how long it hasn't got on, for how much longer it looks for a gap, where that is, and where it looked last: behind it, or on one side or the other.</summary>
        internal float Waited, Looking;
        internal Vector3 Gap;
        internal int Tries;
        /// <summary>Where its goal was when it left the crowd for it, to go by itself past where the crowd can take it; none, the crowd has it.</summary>
        internal Vector3? Alone;
        /// <summary>The least way that was left, where it was when it last took another way, and for how long it hasn't got any nearer.</summary>
        internal float Least = float.MaxValue, Left, Lost;
        internal Vector3 Turned = new(float.MaxValue), Aimed;
        /// <summary>Where it was stuck last, how far it goes by itself from there, and for how much longer it does; 0, the crowd has it.</summary>
        internal Vector3 Spot = new(float.MaxValue);
        internal float Far, Helped;
        /// <summary>Whether the lone-walker escape (#13073) has already been attempted since it last made real progress past EscapedLeft.</summary>
        internal bool TriedEscape;
        internal Vector3 EscapedGoal;
        internal float EscapedLeft = float.MaxValue;
    }

    /// <summary>
    /// How often the crowd got somebody no nearer to their goal for a while, with nobody to wait for, so that they went on by themselves
    /// (<see cref="WalkCrowdTuning.StuckAfter"/>). Each time is a fault of the crowd or of its grid, and none of a queue.
    /// </summary>
    public int TimesStuck { get; private set; }

    /// <summary>The last of these times, up to sixteen, the latest first.</summary>
    public IEnumerable<CrowdStuck> LastStuck()
    {
        for (int i = 1; i <= Math.Min(TimesStuck, stuck.Length); i++) yield return stuck[(TimesStuck - i) % stuck.Length];
    }

    /// <summary>Where one goes that is on its way: there, or for a moment beside those it is stuck behind, on one side, on the other and then behind it.</summary>
    private Vector3 Heads(One one, in Walker walker, float seconds)
    {
        if (tuning.Restless is not float restless) return one.Wants;
        if (one.Looking > 0f)
        {
            one.Looking -= seconds;
            return one.Looking > 0f && Bodies.Planar(one.Gap - walker.Feet) > Within ? one.Gap : one.Wants;
        }
        Vector3 on = (one.Wants - walker.Feet) with { Y = 0f };
        float far = on.Length();
        one.Waited = far > walker.Body.Radius && Bodies.Planar(one.Velocity) < Stuck ? one.Waited + seconds : 0f;
        if (one.Waited < restless) return one.Wants;
        (one.Waited, one.Looking, one.Tries) = (0f, Looks, (one.Tries + 1) % 3);
        on /= far;
        // Hemmed in on both sides it steps back, which lets the others past as well.
        Vector3 to = one.Tries switch { 0 => -on, 1 => new Vector3(on.Z, 0f, -on.X) - on * Back, _ => new Vector3(-on.Z, 0f, on.X) - on * Back };
        return one.Gap = walker.Feet + to * (walker.Body.Radius * Beside);
    }

    /// <summary>How somebody in it is getting on; none, it isn't in it.</summary>
    public CrowdState? StateOf(ulong walker) => ones.TryGetValue(walker, out One? one) && one.Body.Id != 0 ? one.State : null;

    /// <summary>Where the crowd has a walker go on its way.</summary>
    /// <param name="walker">Who goes.</param>
    /// <param name="way">Where to.</param>
    /// <param name="whom">Who it goes for, or 0.</param>
    /// <param name="ground">What it walks on.</param>
    /// <param name="leavesOut">What it takes no notice of on its way.</param>
    /// <param name="heading">It only heads that way: the goal lies ahead of it wherever it is.</param>
    internal ApartStep Going(in Walker walker, in WalkWay way, ulong whom, WalkGround ground, ReadOnlySpan<ulong> leavesOut, bool heading = false)
    {
        One one = Of(walker);
        if (!leavesOut.SequenceEqual(one.LeavesOut.AsSpan(0, one.Leaves)))
        {
            if (one.LeavesOut.Length < leavesOut.Length) one.LeavesOut = new ulong[leavesOut.Length * 2];
            leavesOut.CopyTo(one.LeavesOut);
            (one.Leaves, one.LeavesOther) = (leavesOut.Length, true);
        }
        one.Helped = 0f;
        (one.Asked, one.Wants, one.Whom, one.Heading, one.Speed, one.Grid) = (Asked.Way, way.Goal, whom, heading, way.Most / way.Seconds, way.Grid);
        grid = way.Grid;
        return Told(walker, one, way.Seconds, ground.Walled(walker.Body, way.Floor, way.Goal) ? way.Waypoint : way.Goal, ground);
    }

    /// <summary>Where the crowd has one go that stays about where it is: it makes way for who cannot get by, and comes back.</summary>
    internal ApartStep Resting(in Walker walker, float seconds, Vector3 faces, WalkGround ground)
    {
        // Before anybody has walked no grid is known to stand on.
        if (grid == 0 && !ones.ContainsKey(walker.Id)) return new(walker.Feet, Facing.Yaw(faces - walker.Feet, walker.Yaw), Held: true);
        One one = Of(walker);
        one.Helped = 0f;
        // Where the crowd couldn't take it, it can't stand either, and would be drawn back to the nearest cell.
        if (one.Alone is not null && Vector3.DistanceSquared(walker.Feet, one.Stood) <= There * There)
        {
            (one.Asked, one.Told) = (Asked.Itself, walker.Feet);
            return new(walker.Feet, Facing.Yaw(faces - walker.Feet, walker.Yaw), Held: true);
        }
        (one.Asked, one.Alone) = (Asked.Rest, null);
        return Told(walker, one, seconds, faces, ground);
    }

    /// <summary>
    /// The grid that the crowd has a walker on and on its way, though the grid itself may have no cell under it; none, it hasn't, or its game has put it
    /// somewhere else since. The crowd is a step ahead of it, so what counts is where it stood when that was thought of.
    /// </summary>
    internal ulong? Carries(in Walker walker, IReadOnlyList<ulong> grids)
    {
        if (!ones.TryGetValue(walker.Id, out One? one) || one.Body.Id == 0 || one.State is not (CrowdState.Walks or CrowdState.Stands or CrowdState.Waits)
            || Vector3.DistanceSquared(walker.Feet, one.Stood) > There * There) return null;
        for (int i = 0; i < grids.Count; i++)
            if (grids[i] == one.Grid) return one.Grid;
        return null;
    }

    /// <summary>One goes to a place by itself. The others go round it, and nobody shoves it.</summary>
    internal void Walks(in Walker walker, Vector3 to)
    {
        One one = Of(walker);
        (one.Asked, one.Told) = (Asked.Itself, to);
    }

    /// <summary>
    /// Whether the crowd has brought a walker as near to its goal as the cells of the grid go, and nobody stands in its way over the rest. From then on
    /// it is so until the goal moves or somebody gets in its way.
    /// </summary>
    internal bool FallsShort(in Walker walker, Vector3 goal)
    {
        if (!ones.TryGetValue(walker.Id, out One? one)) return false;
        bool goesOn = one.Alone is Vector3 alone && Vector3.DistanceSquared(alone, goal) <= Moved * Moved;
        bool stops = one.Goal.Aim == CrowdAim.Go && !one.Heading && one.State == CrowdState.Stands && one.Velocity == Vector3.Zero
            && Vector3.DistanceSquared(one.Goal.Point, goal) <= Moved * Moved && Bodies.Planar(goal - walker.Feet) > Within;
        // Where it left the crowd for stays as it was then: a goal that creeps on a little in each step is a new one once it has moved away from that.
        one.Alone = (goesOn || stops) && Frees(walker, goal) ? goesOn ? one.Alone : goal : null;
        return one.Alone is not null;
    }

    /// <summary>
    /// Whether a walker has come to the end of its way and that isn't the place it wants: its route ended in the last cell of the grid before that. From
    /// then on it is so until the place moves, or a wall or somebody gets in its way there.
    /// </summary>
    internal bool EndsBefore(in Walker walker, Vector3 place, WalkGround ground)
    {
        if (!ones.TryGetValue(walker.Id, out One? one)) return false;
        bool goesOn = one.Alone is Vector3 alone && Vector3.DistanceSquared(alone, place) <= Moved * Moved;
        bool ends = one.Goal.Aim == CrowdAim.Go && !one.Heading && one.State == CrowdState.Stands && one.Velocity == Vector3.Zero
            && Bodies.Planar(one.Goal.Point - walker.Feet) <= Within + There;
        if (!goesOn && !ends || !Frees(walker, place) || ground.Walled(walker.Body, walker.Feet, place)) return false;
        if (!goesOn) one.Alone = place;
        return true;
    }

    /// <summary>
    /// Whether the crowd may have got a walker stuck, or it is on its way past such a spot. Then <see cref="GoesPast"/> says, for which its own next step
    /// has to be known. That one costs something, and a whole queue would ask for it at once.
    /// </summary>
    internal bool MayBeStuck(in Walker walker, Vector3 goal)
    {
        if (tuning.StuckAfter is null || !ones.TryGetValue(walker.Id, out One? one)) return false;
        if (one.Helped > 0f) return true;
        if (one.Lost < Patience(one) - Sure) return false;
        // One that is there, though it still treads about, has nowhere to go on to.
        if (Bodies.Planar(goal - walker.Feet) > Within && !Waits(walker, goal)) return true;
        one.Lost = 0f;
        return false;
    }

    /// <summary>
    /// Whether a walker that may be stuck goes on by itself. Where it couldn't do that either, as before a shut door, it stays with the crowd.
    /// </summary>
    /// <param name="walker">Who.</param>
    /// <param name="goal">Where it is going.</param>
    /// <param name="next">Its next step without a crowd.</param>
    /// <param name="seconds">How long the step is.</param>
    internal bool GoesPast(in Walker walker, Vector3 goal, Vector3 next, float seconds)
    {
        One one = ones[walker.Id];
        Vector3 on = (next - walker.Feet) with { Y = 0f };
        float step = on.Length(), left = Bodies.Planar(goal - walker.Feet);
        bool free = step > There && Frees(walker, walker.Feet + on * (MathF.Min(Clear, MathF.Max(left, step)) / step));
        if (one.Helped > 0f)
        {
            one.Helped -= seconds;
            // Come all the way, it stays there as one does that went the last stretch by itself.
            if (left <= Within) one.Alone = goal;
            if (one.Alone is null && free && one.Helped > 0f && Bodies.Planar(walker.Feet - one.Spot) < one.Far) return true;
            one.Helped = 0f;
            return one.Alone is not null;
        }
        if (!free)
        {
            one.Lost = 0f;
            float best = MathF.Min(one.EscapedLeft, MathF.Min(one.Least, one.Left > 0f ? one.Left : float.MaxValue));
            (one.TriedEscape, one.EscapedGoal, one.EscapedLeft) = (true, goal, best);
        }
        if (one.Lost < Patience(one)) return false;
        one.Far = Bodies.Planar(walker.Feet - one.Spot) < Past ? one.Far * 2f : Past;
        float bestLeft = MathF.Min(one.EscapedLeft, MathF.Min(one.Least, one.Left > 0f ? one.Left : float.MaxValue));
        // It goes round corners, and so not straight away from the spot.
        (one.Spot, one.Helped, one.Lost, one.TriedEscape, one.EscapedGoal, one.EscapedLeft) = (walker.Feet, 3f * one.Far / one.Speed, 0f, true, goal, bestLeft);
        stuck[TimesStuck++ % stuck.Length] = new(walker.Id, walker.Feet, goal, one.Grid, walker.Body, one.Speed);
        return true;
    }

    /// <summary>Remaining distance along the crowd's current route in metres, or null when the crowd is not walking it to a goal.</summary>
    internal float? WayLeft(ulong walker) => ones.TryGetValue(walker, out One? one) && one.Body.Id != 0
        && one.Goal.Aim == CrowdAim.Go && !one.Heading && one.State == CrowdState.Walks && one.Left > 0f ? one.Left : null;

    /// <summary>
    /// Whether the lone-walker escape (<see cref="WalkCrowdTuning.StuckAfter"/>) should still get its turn before the step reports
    /// <see cref="WalkStep.Stuck"/>: either it is actively walking past the spot now, or it has not yet fired for a lone walker that
    /// the crowd is still trying to walk. A walker queued behind others doesn't wait on it.
    /// </summary>
    internal bool WaitingOnEscape(in Walker walker, Vector3 goal)
    {
        if (tuning.StuckAfter is null || !ones.TryGetValue(walker.Id, out One? one) || one.Body.Id == 0) return false;
        if (one.Helped > 0f) return true;
        return !one.TriedEscape && one.Body.Mover == CrowdMover.Crowd && one.Goal.Aim == CrowdAim.Go && !one.Heading && one.State == CrowdState.Walks && !Waits(walker, goal);
    }

    /// <summary>
    /// Whether a walker may be waiting for somebody: others near it are on their way too, as in a queue or at a door, or somebody stands where it is going, so
    /// that it has no room there. Whoever only stands by, also beside the goal, keeps nobody.
    /// </summary>
    private bool Waits(in Walker walker, Vector3 goal)
    {
        for (int i = 0; i < about.Count; i++)
        {
            Walker other = about[i];
            if (other.Id == walker.Id || other.Down || !walker.MeetsHeight(other)) continue;
            float both = walker.Body.Radius + other.Body.Radius;
            if (Bodies.Planar(other.Feet - goal) < both && Bodies.Planar(walker.Feet - goal) < both + Company) return true;
            if (Bodies.Planar(other.Feet - walker.Feet) < both + Company && ones.TryGetValue(other.Id, out One? one) && one.Goal.Aim == CrowdAim.Go) return true;
        }
        return false;
    }

    private float Patience(One one) => MathF.Max(tuning.StuckAfter ?? float.MaxValue, Cells / one.Speed);

    /// <summary>Whether the crowd gets one nearer to its goal, by the way it still has: round a wall that leads away from the goal at first.</summary>
    private static void GetsOn(One one, in CrowdWalker now, Vector3 prevPos, float seconds)
    {
        // One that waits, that its game holds or throws, or that goes by itself isn't stuck.
        if (one.Goal.Aim != CrowdAim.Go || one.Heading || one.Body.Mover != CrowdMover.Crowd || now.State != CrowdState.Walks)
        {
            (one.Lost, one.Least, one.Aimed) = (0f, float.MaxValue, one.Wants);
            if (one.Heading || one.Helped <= 0f && one.TriedEscape && Vector3.Distance(one.Wants, one.EscapedGoal) > Ahead)
                (one.TriedEscape, one.EscapedLeft) = (false, float.MaxValue);
            return;
        }
        // A target that walks away takes the goal along. Credit only the change in range at the walker's previous spot so sideways pacing doesn't reset Lost.
        float moved = Vector3.Distance(one.Wants, one.Aimed);
        Vector3 prevAimed = one.Aimed;
        one.Aimed = one.Wants;
        if (moved > Ahead)
        {
            (one.Least, one.TriedEscape, one.EscapedLeft) = (float.MaxValue, false, float.MaxValue);
        }
        else if (moved > 0f)
        {
            float goalDelta = Bodies.Planar(one.Wants - prevPos) - Bodies.Planar(prevAimed - prevPos);
            if (one.Least < float.MaxValue) one.Least = MathF.Max(0f, one.Least + goalDelta);
            if (one.EscapedLeft < float.MaxValue) one.EscapedLeft = MathF.Max(0f, one.EscapedLeft + goalDelta);
        }
        if (one.TriedEscape && Vector3.Distance(one.Wants, one.EscapedGoal) > Ahead) (one.TriedEscape, one.EscapedLeft) = (false, float.MaxValue);
        // For a moment it goes to a gap beside the others, and not to its goal.
        if (one.Looking > 0f || now.DistanceLeft <= 0f)
        {
            one.Lost += seconds;
            return;
        }
        // First distance sample after starting or resuming from escape sets the baseline without counting as progress.
        if (one.Least == float.MaxValue)
        {
            (one.Least, one.Left) = (now.DistanceLeft, now.DistanceLeft);
            return;
        }
        // A door has shut, and it goes another way: but one that turns about on the spot doesn't.
        bool other = now.DistanceLeft > one.Left + OtherWay && Bodies.Planar(now.Position - one.Turned) > Ahead;
        if (other) one.Turned = now.Position;
        bool walkerMoved = Bodies.Planar(now.Position - prevPos) > 1e-4f;
        bool gets = other || (walkerMoved || moved == 0f) && now.DistanceLeft < one.Least - Gains;
        one.Left = now.DistanceLeft;
        if (gets)
        {
            one.Least = now.DistanceLeft;
            if (other || now.DistanceLeft < one.EscapedLeft - Gains) (one.TriedEscape, one.EscapedLeft) = (false, float.MaxValue);
        }
        else if (!walkerMoved && moved > 0f && now.DistanceLeft < one.Least) one.Least = now.DistanceLeft;
        one.Lost = gets ? 0f : one.Lost + seconds;
    }

    /// <summary>Whether nobody stands in a walker's way straight to a place.</summary>
    internal bool Frees(in Walker walker, Vector3 place)
    {
        Vector3 way = (place - walker.Feet) with { Y = 0f };
        float whole = way.LengthSquared();
        for (int i = 0; i < about.Count; i++)
        {
            Walker other = about[i];
            Vector3 off = (other.Feet - walker.Feet) with { Y = 0f };
            if (other.Id == walker.Id || other.Down || Vector3.Dot(off, way) <= 0f || !walker.MeetsHeight(other)) continue;
            float along = Math.Clamp(Vector3.Dot(off, way) / whole, 0f, 1f);
            if ((off - way * along).Length() < walker.Body.Radius + other.Body.Radius - Brushes) return false;
        }
        return true;
    }

    private One Of(in Walker walker)
    {
        if (ones.TryGetValue(walker.Id, out One? one)) return one;
        one = new One { At = walker.Feet, Stood = walker.Feet, Told = walker.Feet, Grid = grid, Speed = 1f };
        ones.Add(walker.Id, one);
        return one;
    }

    private static ApartStep Told(in Walker walker, One one, float seconds, Vector3 faces, WalkGround ground)
    {
        // The crowd has gone on already with one it moves. One that didn't follow, or was moved by its game since, goes as it would like to from where it is.
        one.Told = one.Body.Mover == CrowdMover.Crowd && one.Body.Id != 0 && Vector3.DistanceSquared(walker.Feet, one.Stood) <= There * There
            ? one.At : walker.Feet + (one.Velocity with { Y = 0f }) * seconds;
        float most = MathF.Max(one.Speed, Shoved) * seconds + There, far = Bodies.Planar(one.Told - walker.Feet);
        if (far > most) one.Told = Vector3.Lerp(walker.Feet, one.Told, most / far);
        // The grid may know nothing of a door that has shut, and has it walk on through the leaf.
        one.Told = ground.HeldOff(walker.Body.Least, walker.Feet, one.Told, most);
        // It faces where it heads and not where it is shoved, so it doesn't turn about in a press.
        return new(one.Told, Facing.Yaw(faces - walker.Feet, walker.Yaw), Held: Vector3.DistanceSquared(one.Told, walker.Feet) <= .0001f * .0001f);
    }

    /// <summary>Walks everyone on, once in each step of the game, after everyone has asked and been put where it was told.</summary>
    /// <param name="seconds">How long the step is.</param>
    public void Step(float seconds)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f) throw new ArgumentOutOfRangeException(nameof(seconds));
        using Timing timing = timedAs.Time();
        // Nobody has walked yet, so no grid is known to stand on.
        if (ones.Count == 0) return;
        steps++;
        int changed = 0, sent = 0, put = 0, left = 0;
        for (int i = 0; i < about.Count; i++)
        {
            Walker walker = about[i];
            if (walker.Down) continue;
            One one = Of(walker);
            one.Seen = steps;
            Vector3 went = walker.Feet - one.Stood;
            bool follows = one.Asked != Asked.Nothing && Vector3.DistanceSquared(walker.Feet, one.Told) <= There * There;
            // Put back, thrown or only slower than it was told, it is still on its way; one that hasn't moved at all isn't.
            CrowdMover mover = one.Asked is Asked.Nothing or Asked.Itself ? CrowdMover.Product
                : follows || Vector3.DistanceSquared(walker.Feet, one.Stood) > There * There ? CrowdMover.Crowd : CrowdMover.Steered;
            CrowdBody body = new CrowdBody(walker.Id, walker.Feet, walker.Yaw) with
            {
                Radius = walker.Body.Radius, Height = walker.Body.Height, Speed = one.Speed, Room = tuning.Room, Narrows = tuning.Narrows,
                Acceleration = tuning.Acceleration, GridId = one.Grid, Mover = mover,
            };
            bool isNew = one.Body.Id == 0;
            if (isNew || Differs(body, one.Body)) Add(ref bodies, ref changed, one.Body = body);
            // One that stands where the crowd has it needs no word of it.
            bool elsewhere = Vector3.DistanceSquared(walker.Feet, one.At) > There * There;
            if (!isNew && (elsewhere || mover != CrowdMover.Crowd && (went != Vector3.Zero || one.Velocity != Vector3.Zero)))
                Add(ref places, ref put, new CrowdPlace(walker.Id, walker.Feet, went.Length() > SetDown ? Vector3.Zero : AtMost(went / seconds, MathF.Max(one.Speed, Bodies.Planar(one.Velocity)), mover), walker.Yaw));
            // The Engine has to know whom one goes for.
            ulong whom = one.Whom != 0 && ones.TryGetValue(one.Whom, out One? target) && target.Body.Id != 0 ? one.Whom : 0;
            CrowdGoal goal = one.Asked == Asked.Way ? CrowdGoal.Go(walker.Id, Heads(one, walker, seconds), Within, whom, atFullSpeed: whom != 0 || one.Heading) : CrowdGoal.Stand(walker.Id);
            if (isNew || goal.Aim != one.Goal.Aim || goal.Whom != one.Goal.Whom || goal.Aim == CrowdAim.Go
                && Vector3.Distance(goal.Point, one.Goal.Point) > (one.Heading ? There : MathF.Max(Moved, MovedShare * Vector3.Distance(walker.Feet, goal.Point)))) Add(ref goals, ref sent, one.Goal = goal);
            (one.Stood, one.Asked) = (walker.Feet, Asked.Nothing);
        }
        foreach ((ulong id, One one) in ones)
            if (one.Seen != steps) Add(ref gone, ref left, id);
        for (int i = 0; i < left; i++) ones.Remove(gone[i]);
        if (changed > 0 || left > 0) crowds.SetBodies(new CrowdBodiesRequest(crowd, bodies.AsMemory(0, changed), gone.AsMemory(0, left)));
        foreach ((ulong id, One one) in ones)
        {
            if (!one.LeavesOther) continue;
            crowds.SetIgnoredAreas(crowd, id, one.LeavesOut.AsMemory(0, one.Leaves));
            one.LeavesOther = false;
        }
        if (sent > 0) crowds.SetGoals(crowd, goals.AsMemory(0, sent));
        if (put > 0) crowds.Place(new CrowdPlacesRequest(crowd, places.AsMemory(0, put)));
        crowds.Step(crowd, seconds);
        ReadOnlyMemory<CrowdWalker> read = crowds.ReadWalkers(crowd, walkers);
        // A list too long for its room came in memory of its own, and that is the room from now on.
        if (read.Length > walkers.Length) walkers = new CrowdWalker[read.Length * 2];
        foreach (ref readonly CrowdWalker walker in read.Span)
        {
            if (!ones.TryGetValue(walker.Id, out One? one)) continue;
            Vector3 prevPos = one.At;
            (one.At, one.Velocity, one.State) = (walker.Position, walker.Velocity, walker.State);
            if (tuning.StuckAfter is not null) GetsOn(one, walker, prevPos, seconds);
        }
    }

    private static bool Differs(in CrowdBody one, in CrowdBody other) => one.Mover != other.Mover || one.GridId != other.GridId || one.Radius != other.Radius
        || one.Height != other.Height || MathF.Abs(one.Speed - other.Speed) > .001f;

    /// <summary>How fast one that its game moved goes. One on its way is slowed to what it can walk, so that it doesn't slide on after a throw; a player goes as fast as it goes.</summary>
    private static Vector3 AtMost(Vector3 velocity, float speed, CrowdMover mover) =>
        mover != CrowdMover.Product && velocity.Length() is var fast && fast > speed ? velocity * (speed / fast) : velocity;

    private static void Add<T>(ref T[] list, ref int count, in T item)
    {
        if (count == list.Length) Array.Resize(ref list, count * 2);
        list[count++] = item;
    }

    /// <summary>Forgets a walker that is gone.</summary>
    public void Forget(ulong walker)
    {
        if (ones.TryGetValue(walker, out One? one)) one.Asked = Asked.Nothing;
    }

    /// <summary>The world's origin has moved, and everyone with it. The Engine moves its own along.</summary>
    public void MoveOrigin(Vector3 by)
    {
        foreach (One one in ones.Values)
        {
            (one.At, one.Stood, one.Told, one.Wants, one.Gap, one.Alone) = (one.At + by, one.Stood + by, one.Told + by, one.Wants + by, one.Gap + by, one.Alone + by);
            (one.Turned, one.Aimed, one.Spot) = (one.Turned + by, one.Aimed + by, one.Spot + by);
            one.Goal = one.Goal with { Point = one.Goal.Point + by };
        }
        for (int i = 0; i < stuck.Length; i++) stuck[i] = stuck[i] with { Feet = stuck[i].Feet + by, Goal = stuck[i].Goal + by };
    }

    public void Dispose() => crowd.Dispose();
}
