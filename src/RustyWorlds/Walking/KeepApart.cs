using System.Numerics;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <summary>Where a walker on a grid is about to go, before other bodies are thought of.</summary>
/// <param name="Grid">The grid it walks on.</param>
/// <param name="Floor">The floor under it.</param>
/// <param name="Waypoint">Where its route takes it this step, on the floor.</param>
/// <param name="Goal">Where it is going, on the floor.</param>
/// <param name="Most">The longest step it may take.</param>
/// <param name="Seconds">How long the step is.</param>
/// <param name="Step">The game's own count of steps.</param>
public readonly record struct WalkWay(ulong Grid, Vector3 Floor, Vector3 Waypoint, Vector3 Goal, float Most, float Seconds, ulong Step)
{
    /// <summary>
    /// The step straight at the next place on its route, though the end of a wall may be in the way: for a rule that slides
    /// along walls itself. <see cref="Waypoint"/> goes round that end. Left out, they are the same.
    /// </summary>
    public Vector3 Direct { get; init; } = Waypoint;
}

/// <summary>Where a walker steps with other bodies about it, on the floor, which way it faces, and whether they hold it where it is.</summary>
public readonly record struct ApartStep(Vector3 Floor, float Yaw, bool Held);

/// <summary>
/// How walkers on a grid keep out of each other's way. <see cref="BodiesApart"/> is the one Worlds offers; a game with
/// its own rule gives that instead, and one whose walkers may overlap gives none.
/// </summary>
public interface IKeepApart
{
    ApartStep Step(in Walker walker, in WalkWay way, WalkGround ground);

    /// <summary>Forgets a walker that is gone.</summary>
    void Forget(ulong walker);

    /// <summary>The world's origin has moved, and everyone with it. A rule that remembers points moves them by this much too.</summary>
    void MoveOrigin(Vector3 by) { }
}

/// <param name="Gap">How much room a walker leaves between its body and another's, in metres.</param>
/// <param name="Near">How near another's room a walker counts itself in a crowd, so it doesn't step back onto its route's cell line, in metres.</param>
/// <param name="Ease">How fast a walker already inside another's room eases out of it, beyond its own step, in metres a second.</param>
/// <param name="PatienceSeconds">How long a walker held on the side it goes around bodies to waits before it tries the other.</param>
public sealed record BodiesApartTuning(float Gap = .1f, float Near = .25f, float Ease = 1f, float PatienceSeconds = 1f);

/// <summary>
/// Keeps a walker's body clear of the others'. With no body in the room about its waypoint (both radii and the gap,
/// where their heights meet), nor near the room about the walker, it takes the waypoint. In a crowd it heads straight
/// for its goal where no wall stands between, else for the next place on its route, not along the line of cell centres
/// every walker on its route shares, and gives way to each body nearer that goal than itself: its step is pushed out of
/// their rooms and never goes deeper into another's than it stands, so it slides around one in its way, passes one that stands still,
/// and a pack closes in around its goal. Held there, it goes around those holding it, keeping to one side, so a pack
/// surrounds its goal rather than stand in rows, and settles once those holding it have arrived or settled. With no way
/// around it waits, so walkers queue behind one ahead and through a doorway. The one in front never waits on those behind,
/// so two never hold each other up: beside a wall, where it has nowhere else to go, it may use the gap to them, and only
/// their bodies stop it. A step is taken only onto a cell the grid admits, through no wall and no further into a shut door
/// than its route takes it, and is
/// slid along a wall its body would reach further into than it does already. The walker faces where it heads, not the push,
/// so it doesn't turn about as bodies jostle.
/// </summary>
/// <param name="crowd">
/// Everyone whose body counts, read as they stand when it is asked: the game's own list over its live actors. The walker
/// itself and those that are down are passed over.
/// </param>
/// <param name="tuning">The distances and times.</param>
/// <param name="counts">Whether the first of two walkers keeps clear of the second; none, everyone does of everyone.</param>
public sealed class BodiesApart(IReadOnlyList<Walker> crowd, BodiesApartTuning tuning, Func<Walker, Walker, bool>? counts = null) : IKeepApart
{
    private static readonly Part timedAs = new("keeping apart");

    /// <summary>How far aside of where it heads a walker held by the bodies in its way tries to go around them, in radians.</summary>
    private const float FirstFlank = MathF.PI / 4f, LastFlank = MathF.PI / 2f;

    /// <summary>The most share of its step a walker going around bodies may take it back from where it heads.</summary>
    private const float FlankGiveBack = .5f;

    /// <summary>The least share of its step a crowded walker's step must bring it nearer where it heads to go straight on.</summary>
    private const float StraightProgress = .5f;

    /// <summary>The least share of its stride a crowded walker's step must go to be taken, or lean to a side to count as going around it.</summary>
    private const float LeastProgress = .1f;

    /// <summary>How far into another's room a walker may stand before it eases out of it rather than wait, in metres.</summary>
    private const float Slack = .01f;

    /// <summary>
    /// A walker held by bodies that has kept this near one spot this long, in metres and seconds, has settled there
    /// however it has stepped about.
    /// </summary>
    private const float SettledWithin = .1f, SettledAfter = .25f;

    /// <summary>How much further into a shut door or a wall than it stood a step may end for rounding alone, in metres.</summary>
    private const float Touching = .0001f;

    /// <summary>How far into another's body a step away from walls may reach before iterative relaxation or refusal steps in, in metres.</summary>
    private const float BodyRelax = .03f, BodyLimit = .04f;

    /// <summary>One that hasn't asked for a step in this many has arrived, or gone.</summary>
    private const ulong AskedWithin = 10;

    /// <summary>How many times a crowded walker's step is pushed out of the rooms it gives way to, each push from where the last left it.</summary>
    private const int Passes = 3;

    // Those near enough to matter to the walker now stepping: first the ones it gives way to, then the others.
    private Walker[] near = new Walker[16];
    // The side each walker last went around the bodies in its way to, while they still hold it, and how long it has
    // waited there held on that side.
    private readonly Dictionary<ulong, Flank> sides = [];

    /// <summary>How much nearer its goal a crowded walker must come to reset its doorway-stall timer, in metres.</summary>
    private const float StallProgress = .05f, GoalMoved = 1f;

    // The spot each crowded walker keeps to, its goal and heading, how long it has stayed near that spot, how long it has
    // made no progress toward its goal, when it last asked for a step, whether it has settled, and how long it may still
    // squeeze past a stalled opposing blocker when trapped.
    private readonly Dictionary<ulong, Spot> spots = [];

    private readonly record struct Flank(float Side, float Held);
    private readonly record struct Spot(Vector3 At, Vector3 Goal, Vector3 Forward, float Seconds, float LeastGoal, float Stalled, ulong Asked, bool Settled, bool NearWall, float Squeeze);

    /// <summary>Everything about one walker's step that its tries share.</summary>
    private readonly ref struct Press(Walker own, WalkWay way, ReadOnlySpan<Walker> nearer, ReadOnlySpan<Walker> others, int yielding, Vector3 ahead, float stride, float most, float inWall, bool nearWall, bool byWall)
    {
        internal readonly Walker Own = own;
        internal readonly WalkWay Way = way;
        internal readonly ReadOnlySpan<Walker> Nearer = nearer, Others = others;
        internal readonly int Yielding = yielding;
        internal readonly Vector3 Ahead = ahead;
        internal readonly float Stride = stride, Most = most, InWall = inWall, Span = Bodies.Planar(ahead - way.Floor);
        internal readonly bool NearWall = nearWall, ByWall = byWall;
    }

    public ApartStep Step(in Walker walker, in WalkWay way, WalkGround ground)
    {
        using Timing timing = timedAs.Time();
        Vector3 from = way.Floor, waypoint = way.Waypoint;
        float stride = Bodies.Planar(waypoint - from), most = way.Most + tuning.Ease * way.Seconds;
        int count = Gather(walker, from, most);
        ReadOnlySpan<Walker> about = near.AsSpan(0, count);
        if (Push(walker, about, waypoint).LengthSquared() < .000001f && Push(walker, about, from, tuning.Near).LengthSquared() < .000001f)
        {
            Forget(walker.Id);
            return new(waypoint, Facing.Yaw(waypoint - from, walker.Yaw), Held: false);
        }
        // One feel for walls as far as a step goes. In the open, with none there, that is all that walls cost.
        float feel = MathF.Max(most, tuning.Gap), felt = ground.InWall(walker.Body, from, feel);
        bool nearWall = felt > 0f, byWall = felt > feel - tuning.Gap;
        float inWall = byWall ? ground.InWall(walker.Body, from) : 0f;
        // One that walks in less than its whole body has a way of its own past a shut door, which the waypoint follows.
        // Otherwise nobody here goes back for the end of a wall: others may stand there, and each slides along the wall.
        bool byDoor = walker.Body.WalksIn is not null && ground.ByDoor(walker.Body, from, way.Most);
        if (!byDoor) (waypoint, stride) = (way.Direct, Bodies.Planar(way.Direct - from));
        Vector3 ahead = byDoor || ground.Walled(walker.Body, from, way.Goal) ? waypoint : way.Goal;
        Vector3 toward = (ahead - from) with { Y = 0f };
        if (toward.LengthSquared() < .000001f || stride < .000001f) return new(waypoint, Facing.Yaw(waypoint - from, walker.Yaw), Held: false);
        float yaw = Facing.Yaw(toward), goalDist = Bodies.Planar(way.Goal - from);
        Vector3 forward = Vector3.Normalize(toward), right = new(forward.Z, 0f, -forward.X);
        bool hadSpot = spots.TryGetValue(walker.Id, out Spot last);
        bool sameGoal = hadSpot && Bodies.Planar(way.Goal - last.Goal) <= GoalMoved;
        float leastGoal = sameGoal ? last.LeastGoal : goalDist;
        float stalled = sameGoal ? (goalDist < leastGoal - StallProgress ? 0f : last.Stalled + way.Seconds) : 0f;
        if (goalDist < leastGoal - StallProgress) leastGoal = goalDist;
        float squeeze = hadSpot ? MathF.Max(0f, last.Squeeze - way.Seconds) : 0f;
        bool patient = stalled >= tuning.PatienceSeconds || squeeze > 0f;
        (int split, int yieldEnd, int active, bool yieldingMutual, bool hasMutual) = GiveWayFirst(walker.Id, from, way.Goal, forward, goalDist, way.Step, count, nearWall, patient, squeeze > 0f);
        Press press = new(walker, way, about[..split], about[split..active], yieldEnd - split, ahead, stride, most, inWall, nearWall, byWall);
        // A walker wedged between others steps in, finds itself too near, steps out and in again, all on one spot, most of
        // all one the game pushes, which never stops quite where it is told. Once those holding it have arrived or settled
        // it settles too, and stands until the way ahead opens or someone is right up against it. Behind one still trying,
        // as at a doorway, it goes on trying, or it would stand in that one's way.
        Spot spot = hadSpot && Bodies.Planar(from - last.At) <= SettledWithin
            ? last with { Goal = way.Goal, Forward = forward, Seconds = last.Seconds + way.Seconds, LeastGoal = leastGoal, Stalled = stalled, Asked = way.Step, NearWall = nearWall, Squeeze = squeeze }
            : new(from, way.Goal, forward, 0f, leastGoal, stalled, way.Step, false, nearWall, squeeze);
        spot = spot with { Settled = split > 0 && spot.Seconds >= SettledAfter && !HeldByOneTrying(press) };
        if (hasMutual && !spot.Settled && spot.Stalled >= 2.5f * tuning.PatienceSeconds && spot.Squeeze <= 0f)
            spot = spot with { Squeeze = 3f * tuning.PatienceSeconds };
        spots[walker.Id] = spot;
        bool easing = Push(walker, press.Nearer, from).Length() > (spot.Settled ? tuning.Gap : Slack);
        // Straight on first, slid around what is in its way. Held there, it goes around to the side it went before, or
        // that the slide leant to, then the other (a turn of positive angle about the up axis leans to the right).
        (Vector3 straight, float nearing) = Stepped(press, forward, ground);
        float leant = Vector3.Dot(straight - from, right) / stride;
        bool open = nearing >= stride * StraightProgress;
        bool retreat = !open && yieldingMutual;
        if ((open || easing && !retreat) && Free(press, straight, ground)) return Taken(press, straight, leant, yaw);
        if (spot.Settled && !open) return new(from, yaw, Held: true);
        // A yielding walker boxed inside a narrow doorway backs straight out (or diagonally clear of closed post cells) before stepping aside.
        if (retreat && press.ByWall && RetreatBack(press, forward, right, yaw, ground) is ApartStep backed) return backed;
        // Beside a doorway its middle sees past the post its shoulder meets. It goes along such a wall, the way it leans.
        if (!retreat && press.NearWall && ground.Along(walker.Body, from + forward * stride, forward, press.InWall) is Vector3 along)
        {
            (Vector3 beside, float gained) = Stepped(press, along, ground);
            if (gained >= -stride * FlankGiveBack && Free(press, beside, ground)) return Taken(press, beside, Vector3.Dot(beside - from, right) / stride, yaw);
        }
        bool keeps = sides.TryGetValue(walker.Id, out Flank kept);
        // Head-on walkers keep to their own right so they pass on opposite sides instead of mirroring each other;
        // a yielding walker sidesteps away from the oncoming walker's lane rather than crossing in front of it.
        float awaySide = retreat && press.Nearer.Length > 0 ? Vector3.Dot(from - press.Nearer[0].Feet, right) : 0f;
        float side = MathF.Abs(awaySide) > LeastProgress ? MathF.Sign(awaySide)
            : keeps ? kept.Held >= tuning.PatienceSeconds ? -kept.Side : kept.Side
            : MathF.Abs(leant) > LeastProgress ? MathF.Sign(leant)
            : hasMutual ? 1f
            : walker.Id % 2 == 0 ? 1f : -1f;
        for (int tries = keeps && !retreat ? 1 : 2; tries > 0; tries--, side = -side)
            for (float angle = retreat ? LastFlank : FirstFlank; angle <= LastFlank; angle += LastFlank - FirstFlank)
            {
                (Vector3 around, float gained) = Stepped(press, Vector3.Transform(forward, Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle * side)), ground);
                if (retreat
                    ? MathF.Abs(Vector3.Dot(around - from, right)) >= stride * StraightProgress && Free(press, around, ground)
                    : gained >= -stride * FlankGiveBack && Free(press, around, ground))
                    return Taken(press, around, side, yaw);
            }
        // Once clear of the doorway posts, if flanking is still blocked, step back to make more room.
        if (retreat)
        {
            if (RetreatBack(press, forward, right, yaw, ground) is ApartStep backedOut) return backedOut;
            if (Free(press, straight, ground)) return Taken(press, straight, leant, yaw);
        }
        // Held on every side it tried: it waits, keeping its side until it has waited long enough to try the other.
        sides[walker.Id] = keeps && kept.Held < tuning.PatienceSeconds ? kept with { Held = kept.Held + way.Seconds } : new(side, 0f);
        return new(from, yaw, Held: true);
    }

    public void Forget(ulong walker)
    {
        sides.Remove(walker);
        spots.Remove(walker);
    }

    public void MoveOrigin(Vector3 by)
    {
        // Giving a key it has another value doesn't stop the going through.
        foreach ((ulong walker, Spot spot) in spots) spots[walker] = spot with { At = spot.At + by, Goal = spot.Goal + by };
    }

    /// <summary>Gathers those whose rooms a step could come near, and says how many they are.</summary>
    private int Gather(in Walker own, Vector3 from, float most)
    {
        int count = 0;
        for (int i = 0; i < crowd.Count; i++)
        {
            Walker other = crowd[i];
            if (other.Down || other.Id == own.Id) continue;
            // A step goes no further than most, and is felt for a pass or two beyond that.
            float reach = Room(own, other) + tuning.Near + most * (Passes + 1);
            if (Vector2.DistanceSquared(new(other.Feet.X, other.Feet.Z), new(from.X, from.Z)) > reach * reach) continue;
            if (counts is not null && !counts(own, other)) continue;
            if (count == near.Length) Array.Resize(ref near, count * 2);
            near[count++] = other;
        }
        return count;
    }

    /// <summary>
    /// Partitions <see cref="near"/> into: bodies <paramref name="own"/> gives way to (<c>[0..split)</c>),
    /// mutual head-on walkers yielding to <paramref name="own"/> (<c>[split..yieldEnd)</c>), and ordinary others
    /// (<c>[yieldEnd..active)</c>). When <paramref name="squeezing"/> is true, mutual blockers are excluded past <c>active</c>.
    /// </summary>
    private (int Split, int YieldEnd, int Active, bool YieldingMutual, bool HasMutual) GiveWayFirst(ulong own, Vector3 from, Vector3 goal, Vector3 forward, float mine, ulong step, int count, bool nearWall, bool patient, bool squeezing)
    {
        int split = 0, active = count;
        bool yieldingMutual = false, hasMutual = false;
        // First pass: place bodies own gives way to in [0..split), and break head-on opposing deadlocks once stalled past patience.
        for (int i = 0; i < active;)
        {
            Walker other = near[i];
            float theirs = Bodies.Planar(goal - other.Feet);
            bool givesWay = theirs < mine || theirs == mine && other.Id < own;
            bool mutual = IsOpposing(own, from, goal, forward, other, step, givesWay, nearWall, patient);
            if (mutual)
            {
                hasMutual = true;
                if (squeezing)
                {
                    near[i] = near[--active];
                    continue;
                }
                if (own < other.Id)
                {
                    // Own wins right-of-way: keep other out of Nearer (classified as yielding below).
                    i++;
                    continue;
                }
                // Own yields right-of-way: keep other in Nearer so easing backs own cleanly out of the opening.
                yieldingMutual = true;
                (near[split], near[i]) = (near[i], near[split]);
                split++;
                i++;
                continue;
            }
            if (givesWay)
            {
                (near[split], near[i]) = (near[i], near[split]);
                split++;
            }
            i++;
        }
        // Second pass over [split..active): put yielding opposing walkers right after split so Stepped can close into their gap.
        int yieldEnd = split;
        if (hasMutual && !squeezing)
        {
            for (int i = split; i < active; i++)
            {
                Walker other = near[i];
                float theirs = Bodies.Planar(goal - other.Feet);
                bool givesWay = theirs < mine || theirs == mine && other.Id < own;
                if (own < other.Id && IsOpposing(own, from, goal, forward, other, step, givesWay, nearWall, patient))
                {
                    (near[yieldEnd], near[i]) = (near[i], near[yieldEnd]);
                    yieldEnd++;
                }
            }
        }
        return (split, yieldEnd, active, yieldingMutual, hasMutual);
    }

    /// <summary>
    /// Whether <paramref name="other"/> is an active walker with a different goal deadlocked head-on with <paramref name="own"/>
    /// near a wall or doorway after at least one of them has stalled for <see cref="BodiesApartTuning.PatienceSeconds"/> without nearing its goal.
    /// </summary>
    private bool IsOpposing(ulong own, Vector3 from, Vector3 goal, Vector3 forward, in Walker other, ulong step, bool givesWay, bool nearWall, bool patient)
    {
        if (!spots.TryGetValue(other.Id, out Spot theirs) || step - theirs.Asked > AskedWithin) return false;
        if (!nearWall && !theirs.NearWall) return false;
        if (!patient && theirs.Stalled < tuning.PatienceSeconds && theirs.Squeeze <= 0f) return false;
        if (Bodies.Planar(goal - theirs.Goal) <= GoalMoved) return false;
        float theirMine = Bodies.Planar(theirs.Goal - other.Feet), theirTheirs = Bodies.Planar(theirs.Goal - from);
        if (givesWay && (theirTheirs < theirMine || theirTheirs == theirMine && own < other.Id)) return true;
        return Vector3.Dot(forward, theirs.Forward) < -.25f
            && (givesWay || Vector3.Dot((other.Feet - from) with { Y = 0f }, forward) > 0f);
    }

    /// <summary>
    /// A crowded walker's step along a heading, pushed out of the rooms of the bodies it gives way to and held from
    /// going any deeper into the others' than it stands, and how much nearer where it heads it brings it.
    /// </summary>
    private (Vector3 Step, float Nearing) Stepped(in Press press, Vector3 heads, WalkGround ground)
    {
        Vector3 from = press.Way.Floor, start = from + heads * press.Stride, step = start;
        for (int pass = 0; pass < Passes; pass++) step += Push(press.Own, press.Nearer, step);
        for (int i = 0; i < press.Others.Length; i++)
        {
            ref readonly Walker other = ref press.Others[i];
            Vector3 apart = (step - other.Feet) with { Y = 0f };
            float bound = i < press.Yielding ? Contact(press.Own, other) + tuning.Gap * .5f
                : press.ByWall ? Contact(press.Own, other) : Room(press.Own, other);
            float keep = MathF.Min(bound, Bodies.Planar(from - other.Feet)), distance = apart.Length();
            if (press.Own.MeetsHeight(other) && distance < keep && distance > .0001f) step += apart / distance * (keep - distance);
        }
        step = Bounded(press, from, step, ground);
        // In a dense crowd, summed pushes or a single Others pass can shove a walker back into another body.
        // Re-solve with bounded alternating passes whenever a separated walker would step deeper into a body than allowed.
        float fromInto = IntoBody(press, from);
        if (fromInto <= BodyLimit && IntoBody(press, step) > BodyRelax + Touching)
        {
            Vector3 relaxed = start;
            for (int pass = 0; pass < Passes; pass++)
            {
                relaxed += PushBounded(press.Own, press.Nearer, relaxed);
                relaxed += PushOthersBounded(press, from, relaxed);
            }
            relaxed = Bounded(press, from, relaxed, ground);
            if (IntoBody(press, relaxed) < IntoBody(press, step)) step = relaxed;
        }
        return (step, press.Span - Bodies.Planar(press.Ahead - step));
    }

    private static Vector3 Bounded(in Press press, Vector3 from, Vector3 step, WalkGround ground)
    {
        Vector3 taken = (step - from) with { Y = 0f };
        float length = taken.Length();
        step = from + (length > press.Most ? taken * (press.Most / length) : taken);
        return press.NearWall ? ground.AlongWalls(press.Own.Body, step, press.InWall) : step;
    }

    private Vector3 PushOthersBounded(in Press press, Vector3 from, Vector3 point)
    {
        Vector3 push = Vector3.Zero;
        float max = 0f;
        for (int i = 0; i < press.Others.Length; i++)
        {
            ref readonly Walker other = ref press.Others[i];
            if (!press.Own.MeetsHeight(other)) continue;
            Vector3 apart = (point - other.Feet) with { Y = 0f };
            float bound = i < press.Yielding ? Contact(press.Own, other) + tuning.Gap * .5f
                : press.ByWall ? Contact(press.Own, other) : Room(press.Own, other);
            float keep = MathF.Min(bound, Bodies.Planar(from - other.Feet)), distance = apart.Length();
            if (distance >= keep) continue;
            float overlap = keep - distance;
            if (overlap > max) max = overlap;
            push += (distance > .0001f ? apart / distance : Apart(other)) * overlap;
        }
        float len = push.Length();
        return len > max && len > .0001f ? push * (max / len) : push;
    }

    /// <summary>Whether a crowded walker's step goes somewhere: far enough to count, onto the grid, through no wall and no further into anything.</summary>
    private static bool Free(in Press press, Vector3 step, WalkGround ground)
    {
        Vector3 floor = step with { Y = press.Way.Waypoint.Y };
        return Bodies.Planar(step - press.Way.Floor) >= press.Stride * LeastProgress
            && !Deeper(press, floor, ground)
            && ground.Admits(press.Way.Grid, floor) && !ground.Walled(press.Own.Body, press.Way.Floor, floor);
    }

    /// <summary>
    /// Whether a step ends further into a shut door than the walker stands now, as one does that the door shut on, or than
    /// its own way past the door takes it, or further into a wall, or deeper into someone's body than allowed.
    /// </summary>
    private static bool Deeper(in Press press, Vector3 floor, WalkGround ground)
    {
        BodySize body = press.Own.Body;
        Vector3 from = press.Way.Floor;
        float door = ground.InDoor(body, floor);
        if (door > Touching && door > MathF.Max(ground.InDoor(body, from), ground.InDoor(body, press.Way.Waypoint)) + Touching) return true;
        if (press.NearWall && ground.InWall(body, floor) > press.InWall + Touching) return true;
        float fromInto = IntoBody(press, from), into = IntoBody(press, floor);
        return press.ByWall ? into > fromInto + Touching : fromInto <= BodyLimit && into > BodyLimit;
    }

    /// <summary>How far a walker standing at a point reaches into the body it reaches furthest into there, in metres.</summary>
    private static float IntoBody(in Press press, Vector3 floor) =>
        MathF.Max(IntoBody(press.Own, press.Nearer, floor), IntoBody(press.Own, press.Others, floor));

    private static float IntoBody(in Walker own, ReadOnlySpan<Walker> others, Vector3 floor)
    {
        float into = 0f;
        foreach (ref readonly Walker other in others)
            if (own.MeetsHeight(other)) into = MathF.Max(into, Contact(own, other) - Bodies.Planar(floor - other.Feet));
        return into;
    }

    /// <summary>Whether someone it gives way to, close enough to hold it, is itself still trying to get on.</summary>
    private bool HeldByOneTrying(in Press press)
    {
        foreach (ref readonly Walker other in press.Nearer)
            if (Bodies.Planar(other.Feet - press.Way.Floor) <= Room(press.Own, other) + tuning.Near && press.Own.MeetsHeight(other)
                && spots.TryGetValue(other.Id, out Spot theirs) && !theirs.Settled && press.Way.Step - theirs.Asked <= AskedWithin) return true;
        return false;
    }

    /// <summary>Tries stepping straight back or back-diagonally (±135°) to back cleanly out of a doorway past closed post cells.</summary>
    private ApartStep? RetreatBack(in Press press, Vector3 forward, Vector3 right, float yaw, WalkGround ground)
    {
        Vector3 from = press.Way.Floor;
        (Vector3 back, _) = Stepped(press, -forward, ground);
        if (Free(press, back, ground)) return Taken(press, back, Vector3.Dot(back - from, right) / press.Stride, yaw);
        for (int s = 1; s >= -1; s -= 2)
        {
            (Vector3 diag, _) = Stepped(press, Vector3.Transform(forward, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * .75f * s)), ground);
            if (Free(press, diag, ground)) return Taken(press, diag, Vector3.Dot(diag - from, right) / press.Stride, yaw);
        }
        return null;
    }

    /// <summary>The walker takes its step, keeping the side it went to while it is held.</summary>
    private ApartStep Taken(in Press press, Vector3 step, float side, float yaw)
    {
        if (MathF.Abs(side) > LeastProgress) sides[press.Own.Id] = new(MathF.Sign(side), 0f);
        else sides.Remove(press.Own.Id);
        return new(step with { Y = press.Way.Waypoint.Y }, yaw, Held: false);
    }

    /// <summary>
    /// Like <see cref="Push"/>, but bounded by the largest single body's push so several bodies on the same side do not
    /// sum together and overshoot straight into another body on the far side.
    /// </summary>
    private Vector3 PushBounded(in Walker own, ReadOnlySpan<Walker> others, Vector3 point)
    {
        Vector3 push = Vector3.Zero;
        float max = 0f;
        foreach (ref readonly Walker other in others)
        {
            if (!own.MeetsHeight(other)) continue;
            Vector3 apart = (point - other.Feet) with { Y = 0f };
            float room = Room(own, other), distance = apart.Length();
            if (distance >= room) continue;
            float overlap = room - distance;
            if (overlap > max) max = overlap;
            push += (distance > .0001f ? apart / distance : Apart(other)) * overlap;
        }
        float len = push.Length();
        return len > max && len > .0001f ? push * (max / len) : push;
    }

    /// <summary>How far a walker standing at a point must move to be out of each other's room there, their rooms widened by <paramref name="beyond"/>.</summary>
    private Vector3 Push(in Walker own, ReadOnlySpan<Walker> others, Vector3 point, float beyond = 0f)
    {
        Vector3 push = Vector3.Zero;
        foreach (ref readonly Walker other in others)
        {
            if (!own.MeetsHeight(other)) continue;
            Vector3 apart = (point - other.Feet) with { Y = 0f };
            float room = Room(own, other) + beyond, distance = apart.Length();
            if (distance >= room) continue;
            push += (distance > .0001f ? apart / distance : Apart(other)) * (room - distance);
        }
        return push;
    }

    /// <summary>The room two bodies keep between their feet: both radii and the gap.</summary>
    private float Room(in Walker own, in Walker other) => Contact(own, other) + tuning.Gap;

    /// <summary>How near two bodies' feet are when the bodies touch.</summary>
    private static float Contact(in Walker own, in Walker other) => own.Body.Radius + other.Body.Radius;

    /// <summary>Which way a walker standing on the very point of another moves off it: the same way each time.</summary>
    private static Vector3 Apart(in Walker other)
    {
        float angle = Bodies.ApartAngle(other.Id);
        return new(MathF.Cos(angle), 0f, MathF.Sin(angle));
    }
}
