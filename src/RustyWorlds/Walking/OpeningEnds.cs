using System.Numerics;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <summary>
/// Where two strike at once through an opening with room for two side by side and no more, such as a doorway with their target close
/// behind it: at its two ends. One that strikes from the middle would keep the second out, and the places around the target
/// lie behind the wall. So whoever strikes there steps to the end nearer to it, and the next goes to the other one.
/// </summary>
internal sealed class OpeningEnds(Wayfinder ways)
{
    private static readonly Part timedAs = new("both ends of an opening");

    /// <summary>How far within its reach one stands there, in metres.</summary>
    private const float Inside = .03f;

    /// <summary>How much further in than where the wall just lets a strike by one stands, in metres.</summary>
    private const float Spare = .02f;

    /// <summary>How far one that squeezes in beside another may reach into the wall next to it, in metres.</summary>
    private const float Into = .05f;

    /// <summary>How much nearer than two bodies are wide two may stand and still have an end each, in metres.</summary>
    private const float Touching = .06f;

    /// <summary>How far beyond its reach one starts to look for an end, in metres.</summary>
    private const float Approach = 4f;

    /// <summary>How far round its target it looks for the opening, and in what steps, in radians.</summary>
    private const float MostRound = 1.6f, Round = .07f;

    /// <summary>How far its target moves before an end is no longer the right one, in metres.</summary>
    private const float Moved = .3f;

    /// <summary>How near its end one is there, and how much nearer its target it goes if it can't reach from there, in metres.</summary>
    private const float There = .04f, Nearer = .02f;

    /// <summary>After how many steps one that found nothing looks again, one that strikes sees whether it leaves room, and one that can't strike from its end leaves it.</summary>
    private const ulong Again = 15, StrikerAgain = 60, Patience = 60;

    /// <summary>How long one keeps away from an end that it couldn't strike from, in steps.</summary>
    private const ulong Shunned = 300;

    /// <summary>For how many steps after it last asked one still counts as going to its end or standing there.</summary>
    private const ulong Fresh = 3;

    /// <summary>How high above its feet a blow starts and lands, as a share of the striker's height.</summary>
    private const float Blow = .9f;

    private readonly Dictionary<ulong, One> ones = [];

    private sealed class One
    {
        internal Vector3 Feet, Target;
        internal Vector3? End;
        internal bool Strikes;
        /// <summary>When it last asked, when it looks again, and when it came to its end.</summary>
        internal ulong Step, Next, Came;
    }

    /// <summary>The end that one goes to or stands at; none, it has none.</summary>
    internal Vector3? Has(in Walker walker, in Quarry target) =>
        ones.TryGetValue(walker.Id, out One? one) && Vector3.Distance(one.Target, target.Feet) <= Moved ? one.End : null;

    /// <summary>The end that one goes to that can't strike yet; none, it goes where it would without an opening.</summary>
    /// <param name="walker">Who goes.</param>
    /// <param name="target">Who it is after.</param>
    /// <param name="reach">How far it strikes, as the game measures it.</param>
    /// <param name="place">Where it would go without, to strike from; none, there is no such place for it.</param>
    /// <param name="gait">How it gets about.</param>
    internal Vector3? For(in Walker walker, in Quarry target, float reach, Vector3? place, in Gait gait)
    {
        using Timing timing = timedAs.Time();
        One one = Of(walker, target, gait.Step, strikes: false);
        if (one.End is Vector3 end && !Taken(walker, one, end))
        {
            if (Bodies.Planar(end - walker.Feet) > There) one.Came = gait.Step;
            else if (target.Distance > reach) one.End = end -= Vector3.Normalize((walker.Feet - target.Feet) with { Y = 0f }) * Nearer;
            // Something it knows nothing of keeps it from striking.
            if (gait.Step - one.Came <= Patience) return end;
            (one.End, one.Next) = (null, gait.Step + Shunned);
            return null;
        }
        one.End = null;
        float far = Bodies.Planar(walker.Feet - target.Feet);
        if (gait.Step < one.Next || far > reach + Approach || far <= walker.Body.Radius) return null;
        one.Next = gait.Step + Again;
        if (place is Vector3 its && !Between(walker, its with { Y = walker.Feet.Y })) return null;
        float line = Farthest(walker, target, reach) - Inside;
        BodySize thin = new(.02f, walker.Body.Height);
        for (float turned = 0f; turned <= MostRound; turned += Round)
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 at = Along(target.Feet, walker.Feet, line, turned * side * line);
                if (ways.Ground.Walled(thin, walker.Feet, at) || !StrikesFrom(at, walker.Body, target, gait.Grids)) continue;
                if (Both(walker, target, at, line, gait.Grids) is not var (left, right)) return null;
                (Vector3 near, Vector3 other) = Bodies.Planar(left - walker.Feet) <= Bodies.Planar(right - walker.Feet) ? (left, right) : (right, left);
                one.End = !Taken(walker, one, near) ? near : !Taken(walker, one, other) ? other : null;
                one.Came = gait.Step;
                return one.End;
            }
        return null;
    }

    /// <summary>The end that one steps to that strikes already, to leave room for a second; none, it strikes from where it stands.</summary>
    internal Vector3? Aside(in Walker walker, in Quarry target, float reach, in Gait gait)
    {
        using Timing timing = timedAs.Time();
        One one = Of(walker, target, gait.Step, strikes: true);
        if (gait.Step >= one.Next)
        {
            one.Next = gait.Step + StrikerAgain;
            float far = Bodies.Planar(walker.Feet - target.Feet), line = Farthest(walker, target, reach) - Inside;
            if (far <= walker.Body.Radius) return null;
            // On the line both can strike from: nearer its target the opening looks too narrow for two.
            one.End = null;
            if (Both(walker, target, Along(target.Feet, walker.Feet, MathF.Max(line, far - .1f), 0f), MathF.Max(line, far - .1f), gait.Grids) is var (left, right))
            {
                (Vector3 near, Vector3 other) = Bodies.Planar(left - walker.Feet) <= Bodies.Planar(right - walker.Feet) ? (left, right) : (right, left);
                one.End = Leads(walker, one, near) ? near : Leads(walker, one, other) ? other
                    // Who stands in its way learns that the end is taken, and makes room.
                    : !Taken(walker, one, near) ? near : !Taken(walker, one, other) ? other : null;
            }
        }
        // It is found once, and it goes all the way there: from half way the opening looks narrower.
        if (one.End is not Vector3 end || Bodies.Planar(end - walker.Feet) <= Spare) return null;
        if (Leads(walker, one, end)) return end;
        // Somebody is in its way: it strikes from where it stands, and soon looks again.
        one.Next = Math.Min(one.Next, gait.Step + Again);
        return null;
    }

    /// <summary>One steps back or aside between its blows. Its end stays its own until another is nearer to that.</summary>
    internal void Keeps(in Walker walker, in Quarry target, ulong step)
    {
        if (ones.ContainsKey(walker.Id)) Of(walker, target, step, strikes: false);
    }

    /// <summary>One that neither strikes nor closes in has no end.</summary>
    internal void Leaves(ulong walker)
    {
        if (ones.TryGetValue(walker, out One? one)) (one.End, one.Strikes, one.Next) = (null, false, 0);
    }

    internal void Forget(ulong walker) => ones.Remove(walker);

    internal void MoveOrigin(Vector3 by)
    {
        foreach (One one in ones.Values) (one.Feet, one.Target, one.End) = (one.Feet + by, one.Target + by, one.End + by);
    }

    private One Of(in Walker walker, in Quarry target, ulong step, bool strikes)
    {
        if (!ones.TryGetValue(walker.Id, out One? one)) ones.Add(walker.Id, one = new One { Target = target.Feet });
        // Another target, or one that has gone elsewhere, has other ends.
        if (Vector3.Distance(one.Target, target.Feet) > Moved) (one.Target, one.End, one.Next) = (target.Feet, null, 0);
        if (one.Strikes != strikes) one.Next = Math.Min(one.Next, step);
        (one.Feet, one.Step, one.Strikes) = (walker.Feet, step, strikes);
        return one;
    }

    /// <summary>Whether a walker can step to a place: nobody has it, and nobody stands in the way.</summary>
    private bool Leads(in Walker walker, One its, Vector3 place) => !Taken(walker, its, place) && ways.Rules.Crowd!.Frees(walker, place);

    /// <summary>Whether somebody strikes from a place, or is nearer to it on its way there.</summary>
    private bool Taken(in Walker walker, One its, Vector3 place)
    {
        float room = walker.Body.Radius * 2f - Touching;
        foreach ((ulong id, One one) in ones)
        {
            if (id == walker.Id || its.Step > one.Step + Fresh) continue;
            if (one.Strikes && Bodies.Planar(one.Feet - place) < room) return true;
            if (one.End is Vector3 end && Bodies.Planar(end - place) < room)
            {
                float theirs = Bodies.Planar(one.Feet - end), mine = Bodies.Planar(walker.Feet - place);
                if (theirs < mine || theirs == mine && id < walker.Id) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// How far from its target, from feet to feet across the floor, one can strike it. A strike goes up or down with the ground as well,
    /// so the distance the game measures grows by less than the way across.
    /// </summary>
    private static float Farthest(in Walker walker, in Quarry target, float reach)
    {
        float rise = target.Feet.Y - walker.Feet.Y, across = Bodies.Planar(target.Feet - walker.Feet);
        return target.Distance > MathF.Abs(rise) && reach > MathF.Abs(rise)
            ? across - MathF.Sqrt(target.Distance * target.Distance - rise * rise) + MathF.Sqrt(reach * reach - rise * rise)
            : across - target.Distance + reach;
    }

    /// <summary>A place as far from a target as asked and level with the walker, so far round it from the walker's side.</summary>
    private static Vector3 Along(Vector3 target, Vector3 feet, float line, float along)
    {
        Vector3 way = Vector3.Normalize((feet - target) with { Y = 0f }) * line;
        (float sin, float cos) = MathF.SinCos(along / line);
        return target with { Y = feet.Y } + new Vector3(way.X * cos - way.Z * sin, 0f, way.X * sin + way.Z * cos);
    }

    /// <summary>The two ends of the ground about a place that a target can be struck from, where that has room for two bodies and no more.</summary>
    private (Vector3 Left, Vector3 Right)? Both(in Walker walker, in Quarry target, Vector3 about, float line, IReadOnlyList<ulong> grids)
    {
        float pair = walker.Body.Radius * 2f + Spare, most = pair * 2f;
        // In the open two looks tell.
        if (StrikesFrom(Along(target.Feet, about, line, -most), walker.Body, target, grids) && StrikesFrom(Along(target.Feet, about, line, most), walker.Body, target, grids)) return null;
        float left = Open(walker.Body, target, about, line, -1f, pair, most, grids), right = Open(walker.Body, target, about, line, 1f, pair, most, grids);
        return left + right >= pair && left + right < most ? (Along(target.Feet, about, line, -left), Along(target.Feet, about, line, right)) : null;
    }

    private float Open(BodySize body, in Quarry target, Vector3 about, float line, float side, float pair, float most, IReadOnlyList<ulong> grids)
    {
        float open = 0f;
        for (float step = pair / 4f; step > .01f; step /= 2f)
            while (open < most && StrikesFrom(Along(target.Feet, about, line, side * (open + step)), body, target, grids)) open += step;
        return open;
    }

    /// <summary>Whether a body stands at a place, and has a free line from there to either side of its target.</summary>
    private bool StrikesFrom(Vector3 at, BodySize body, in Quarry target, IReadOnlyList<ulong> grids)
    {
        if (!ways.Reaches(target.Feet with { Y = at.Y }, at, body, grids) || ways.Ground.InWall(body, at) > Into) return false;
        Vector3 line = (target.Feet - at) with { Y = 0f }, across = Vector3.Normalize(new Vector3(-line.Z, 0f, line.X)), high = Vector3.UnitY * (body.Height * Blow);
        // A body may be a box, and is broader seen from its corner.
        Vector3 side = across * (target.Radius * (MathF.Abs(line.X) + MathF.Abs(line.Z)) / line.Length() + Spare), spare = across * Spare;
        return !ways.Ground.Wards(at + high + spare, target.Feet + high + side + spare) && !ways.Ground.Wards(at + high - spare, target.Feet + high - side - spare);
    }

    /// <summary>Whether a wall stands between a walker and a place, or leaves its body no room on the way.</summary>
    private bool Between(in Walker walker, Vector3 place)
    {
        BodySize thin = new(.02f, walker.Body.Height);
        Vector3 way = (place - walker.Feet) with { Y = 0f };
        if (way.LengthSquared() < .01f) return false;
        Vector3 across = Vector3.Normalize(new Vector3(-way.Z, 0f, way.X)) * walker.Body.Radius;
        return ways.Ground.Walled(thin, walker.Feet, place) || ways.Ground.Walled(thin, walker.Feet + across, place + across) || ways.Ground.Walled(thin, walker.Feet - across, place - across);
    }
}
