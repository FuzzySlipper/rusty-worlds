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
public sealed record WalkCrowdTuning(float Room = .1f, float Acceleration = 30f, float Narrows = 1f, float? Restless = null);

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
        /// <summary>For how long it hasn't got on, for how much longer it looks for a gap, where that is, and where it looked last: behind it, or on one side or the other.</summary>
        internal float Waited, Looking;
        internal Vector3 Gap;
        internal int Tries;
        /// <summary>Where its goal was when it left the crowd for it, to go by itself past where the crowd can take it; none, the crowd has it.</summary>
        internal Vector3? Alone;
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
    /// <param name="heading">It only heads that way: the goal lies ahead of it wherever it is.</param>
    internal ApartStep Going(in Walker walker, in WalkWay way, ulong whom, WalkGround ground, bool heading = false)
    {
        One one = Of(walker);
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
        if (sent > 0) crowds.SetGoals(crowd, goals.AsMemory(0, sent));
        if (put > 0) crowds.Place(new CrowdPlacesRequest(crowd, places.AsMemory(0, put)));
        crowds.Step(crowd, seconds);
        ReadOnlyMemory<CrowdWalker> read = crowds.ReadWalkers(crowd, walkers);
        // A list too long for its room came in memory of its own, and that is the room from now on.
        if (read.Length > walkers.Length) walkers = new CrowdWalker[read.Length * 2];
        foreach (ref readonly CrowdWalker walker in read.Span)
            if (ones.TryGetValue(walker.Id, out One? one)) (one.At, one.Velocity, one.State) = (walker.Position, walker.Velocity, walker.State);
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
            one.Goal = one.Goal with { Point = one.Goal.Point + by };
        }
    }

    public void Dispose() => crowd.Dispose();
}
