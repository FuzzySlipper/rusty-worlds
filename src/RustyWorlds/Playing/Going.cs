using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

/// <summary>How a walk stands, or how it ended.</summary>
public enum GoingState
{
    /// <summary>Nobody has asked for one, or it was called off.</summary>
    None,
    UnderWay,

    /// <summary>They are where they were going.</summary>
    There,

    /// <summary>As near as walking knows a way: the rest is over a cliff, under water, or behind a shut door.</summary>
    NoWay,

    /// <summary>They got less than 20 cm further in a second, although there is a way.</summary>
    Stuck,

    /// <summary>They are where they last saw whoever they were going to, who isn't there any more.</summary>
    Gone,
}

/// <summary>What lies beyond the end of a walk toward a wind.</summary>
public enum Onward
{
    /// <summary>They have gone as far as was asked, or haven't got there yet, and nothing is said of what comes after.</summary>
    Open,

    /// <summary>From where they stand no way leads on: a wall is there, or the floor ends.</summary>
    NoWay,

    /// <summary>The grid ends there and nothing is seen to stop them, so nobody can tell.</summary>
    Unknown,
}

/// <summary>
/// Knows the way over land too wide for one grid, which only covers the ground about the player: by a coarse map of the land, or by
/// its roads. The grid still finds the way round what stands before them.
/// </summary>
public interface IFarWay
{
    /// <summary>
    /// The next point to walk to for a goal that the grid knows no way to. It lies on the floor, well inside the grid and some metres
    /// ahead. Null when this knows no way. It is asked again when they are half way there.
    /// </summary>
    Vector3? Toward(Vector3 feet, Vector3 goal);
}

/// <summary>
/// Walks the player to something they have seen, or some way in a direction, by saying which way to hold the stick. Worlds'
/// walking is asked for the way, and the player's body moves as it always does, so whatever stops it stops this too.
/// </summary>
/// <param name="sight">What the player knows of. While a walk goes on, it has to look after every step.</param>
/// <param name="grid">The grid the player walks by.</param>
/// <param name="body">The room the player takes.</param>
public sealed class Going(Sight sight, WalkGrid grid, BodySize body)
{
    /// <summary>How near is there: before someone, a step off so that one sees who it is, beside a thing, on a place, and at the end of a way.</summary>
    private const float Before = .95f, Near = .6f, OnIt = .35f, AtTheEnd = .2f;

    /// <summary>Less than this much further in so many seconds is stuck.</summary>
    private const float Further = .2f, Within = 1;
    private const uint MostVisited = 1 << 16;

    /// <summary>How often it is looked whether they can walk straight there, in steps, and at what distances the ground is looked at for that.</summary>
    private const ulong LooksAfter = 30;
    private const float Apart = .25f;

    /// <summary>How far apart the floor is looked at toward a wind, and how much short of what was asked is still all of it.</summary>
    private const float Stride = .5f, MostShort = .5f;

    /// <summary>So far beyond the grid's end it is looked whether a wall stands there or the floor ends.</summary>
    private const float Beyond = 1;

    /// <summary>So near the end of the straight way the body needs no room of its whole width.</summary>
    private const float AtIt = 1;

    /// <summary>
    /// How near the end of the way has to be for being beside something nobody can stand on, from body to body, and how far over their
    /// head it may be. Ground counts as below it from a step down.
    /// </summary>
    private const float Beside = 1.5f, OverHead = 1, AStep = .5f;

    /// <summary>What begins no more than this above or below their feet is at their own height.</summary>
    private const float Level = 1;

    /// <summary>A hand reaching for something keeps so far off the floor and off what the thing stands on.</summary>
    private const float Off = .15f;

    private readonly Wayfinder ways = new(sight.Ground, new WalkRules { Footing = new Footing(sight.Ground, [grid], new(6, 1), within: 0, againAfter: 60), Backoff = new(4, 30) });
    private readonly WalkRoute route = new(grid, drift: .5f);
    private readonly ulong[] grids = [grid.Id];
    private Vector3 goal, from, anchor;
    // Where they walk to for it: the goal itself, or the ground beside one that nobody can stand on. As found for this goal
    // on the grid as it was.
    private (Vector3 At, Vector3 For, ulong Grid)? aim;
    // The point of the far way they are on their way to, the goal it is for, and how near it the next one is asked for.
    private (Vector3 At, Vector3 For, float Until)? leg;
    // For a walk toward a wind: which way, how far, from where, how high their eyes are, and how near the end of what they have seen
    // they look again, for from there they may see further.
    private (Vector3 Way, float Metres, Vector3 Start, float Eyes, float Until)? wind;
    private float still;
    private ulong steps, looked;
    private bool straight;

    /// <summary>Who knows the way beyond the grid, or null where one grid covers everything.</summary>
    public IFarWay? Far { get; init; }

    public GoingState State { get; private set; }
    public bool UnderWay => State == GoingState.UnderWay;

    /// <summary>What they are going to, by name, or null for a way in a direction.</summary>
    public string? To { get; private set; }

    /// <summary>What lies beyond the end of a walk toward a wind that is over.</summary>
    public Onward Onward { get; private set; }

    /// <summary>How far they have walked, and how far off the end of it is in a straight line, in metres.</summary>
    public float Walked { get; private set; }
    public float Left { get; private set; }

    /// <summary>
    /// Goes to something the player knows of, wherever it moves while they see it, and else to where they last saw it. What they know from
    /// a map stays where it was when they set out, for the nearest river is another one on the way.
    /// </summary>
    public void Begin(string name, Vector3 feet)
    {
        if (!sight.Knows(name, out Sighting there)) throw new ArgumentException($"The player knows of no '{name}'.", nameof(name));
        Begin(there.Thing.Feet, feet);
        To = name;
    }

    /// <summary>Goes to a point on the floor.</summary>
    public void Begin(Vector3 point, Vector3 feet)
    {
        (To, goal, from, anchor, still, Walked, Left, State) = (null, point, feet, feet, 0, 0, Across(point - feet).Length(), GoingState.UnderWay);
        (aim, leg, wind, Onward) = (null, null, null, Onward.Open);
        route.Clear();
        ways.Forget(0);
    }

    /// <summary>
    /// Goes toward a wind for so many metres, or until there is no going on. On the way they look again, so it isn't over where the
    /// first look ended, at the brow of a hill or the edge of the grid. False, and no walk begins, when something is right before them.
    /// </summary>
    /// <param name="way">Which way, across the floor and 1 long.</param>
    /// <param name="metres">How far at most.</param>
    /// <param name="eyes">Where their eyes are, and they stay as high above their feet.</param>
    /// <param name="feet">Where they stand.</param>
    public bool Begin(Vector3 way, float metres, Vector3 eyes, Vector3 feet)
    {
        if (Along(eyes, feet, way, metres) is not { } seen) return false;
        Begin(seen.Floor, feet);
        wind = (way, metres, feet, eyes.Y - feet.Y, Left / 2);
        return true;
    }

    /// <summary>The scene's origin has moved, and where they are going with it. The grid has to have moved already.</summary>
    public void MoveOrigin(Vector3 by)
    {
        (goal, from, anchor) = (goal + by, from + by, anchor + by);
        if (wind is { } to) wind = to with { Start = to.Start + by };
        // The way there is looked for again on the grid as it is now numbered.
        (aim, leg) = (null, null);
        route.Clear();
        ways.MoveOrigin(by);
    }

    /// <summary>Calls it off.</summary>
    public void Stop()
    {
        if (UnderWay) State = GoingState.None;
    }

    /// <summary>
    /// How far the player can walk toward a direction as far as they see, up to so many metres, and the floor there. It ends
    /// where the floor or the grid does, or where the floor rises or falls like a wall. Nothing when that is right before them.
    /// </summary>
    public (float Far, Vector3 Floor)? Along(Vector3 eyes, Vector3 feet, Vector3 way, float metres)
    {
        float far = MathF.Min(metres, sight.Ground.Barriers.Clear(Reaching.Body, eyes, eyes + way * (metres + body.Radius)) - body.Radius);
        (float gone, float height) = (0, feet.Y);
        (float Far, Vector3 Floor)? end = null;
        while (gone < far)
        {
            gone = MathF.Min(far, gone + Stride);
            Vector3 over = (feet + way * gone) with { Y = height };
            if (sight.Ground.FloorUnder(over, Stride * 1.5f, Stride * 1.5f) is not float floor) break;
            height = floor;
            // Something small in the way can be walked round, but nobody can stop on it.
            if (sight.Ground.Admits(grid.Id, over with { Y = floor })) end = (gone, over with { Y = floor });
        }
        return end?.Far < Further ? null : end;
    }

    /// <summary>The way to hold the stick in this step, across the floor and no longer than 1. Zero when the walk is over.</summary>
    public Vector3 Step(Vector3 feet, float speed, float seconds)
    {
        if (!UnderWay) return Vector3.Zero;
        steps++;
        Walked += Vector3.Distance(from, feet);
        from = feet;
        Thing? thing = null;
        bool seen = false;
        if (To is not null && sight.Knows(To, out Sighting there)) (thing, seen, goal) = (there.Thing, there.InView, there.Thing.OnMap ? goal : there.Thing.Feet);
        Vector3 across = Across(goal - feet);
        Left = across.Length();
        if (wind is { } on && Left <= MathF.Max(on.Until, AtTheEnd))
        {
            LookOn(on, feet);
            Left = Across(goal - feet).Length();
        }
        bool near = thing is Thing other && other.Kind != ThingKind.Place ? seen && Left <= other.Body.Radius + body.Radius + (other.Kind == ThingKind.Someone ? Before : Near) : Left <= (thing is null ? AtTheEnd : OnIt);
        if (near && Reaches(feet, goal, thing?.Body.Radius ?? 0)) return End(GoingState.There);
        if (!seen && thing?.Kind == ThingKind.Someone && Left < 1) return End(GoingState.Gone);

        // The grid is asked from where it has them stand.
        Vector3 floor = grid.Settled(feet);
        Vector3 next = Next(floor);
        if (aim is not { } kept || kept.Grid != grid.Revision || Vector3.Distance(kept.For, next) > .25f) (aim, looked) = ((StandFor(next, floor, thing?.Body.Radius ?? 0), next, grid.Revision), 0);
        Vector3 at = aim.Value.At;
        // By the grid the way goes from cell to cell and has corners. Where nothing is in between they walk as anybody would.
        if (looked == 0 || steps - looked >= LooksAfter) (looked, straight) = (steps, Open(floor, at));
        if (Vector3.Distance(anchor, feet) >= Further) (anchor, still) = (feet, 0);
        else if ((still += seconds) > Within) return End(GoingState.Stuck);

        WalkStep step = ways.Step(new Walker(0, floor, 0, body), new WalkRequest(at, speed * seconds, seconds, grids, MostVisited, steps) { Route = straight ? null : route, Straight = straight ? at : null });
        Vector3 way = Across(step.Feet - floor);
        float togo = Across(at - feet).Length();
        // Beside something nobody can stand on, such as a chest or a shut door, is there too.
        if (step.Kind == WalkKind.Stay || way.LengthSquared() < 1e-8f || togo <= AtTheEnd)
            return End(step.Joined && Left <= (thing?.Body.Radius ?? 0) + body.Radius + Beside ? GoingState.There : GoingState.NoWay);
        // Slower at the end, so as not to run past it.
        return Vector3.Normalize(way) * Math.Clamp(togo / .8f, .3f, 1);
    }

    /// <summary>
    /// Looks again how far they can go toward the wind, and has them go on if it is further than they knew of. A look that ends sooner
    /// changes nothing: they may be on their way round something that the first one saw past.
    /// </summary>
    private void LookOn(in (Vector3 Way, float Metres, Vector3 Start, float Eyes, float Until) on, Vector3 feet)
    {
        Vector3 way = on.Way, start = on.Start;
        float known = Gone(goal);
        if (on.Metres - known > Further && Along(feet + Vector3.UnitY * on.Eyes, feet, way, on.Metres - Gone(feet)) is { } seen && Gone(seen.Floor) > known + Further)
            (goal, known) = (seen.Floor, Gone(seen.Floor));
        wind = on with { Until = Across(goal - feet).Length() / 2 };
        Onward = on.Metres - known <= MostShort ? Onward.Open : grid.Covers(goal + way * Stride) || Ends(goal + Vector3.UnitY * on.Eyes) ? Onward.NoWay : Onward.Unknown;

        float Gone(Vector3 at) => Vector3.Dot(Across(at - start), way);

        // A wall may stand right where the grid ends, as in a room.
        bool Ends(Vector3 eyes) => sight.Ground.Barriers.Clear(Reaching.Body, eyes, eyes + way * (Beyond + body.Radius)) < Beyond + body.Radius
            || sight.Ground.FloorUnder(goal + way * Beyond, Beyond * 1.5f, Beyond * 1.5f) is null;
    }

    /// <summary>Where they walk to for now: the goal once the grid has a way there, and until then the next point of the far way.</summary>
    private Vector3 Next(Vector3 feet)
    {
        if (Far is null) return goal;
        if (leg is { } on && Vector3.Distance(on.For, goal) <= .25f && grid.Covers(on.At) && (on.At == on.For || Across(on.At - feet).Length() > on.Until)) return on.At;
        // A goal the grid covers may lie beyond a lake that the grid doesn't see the end of.
        Vector3 at = grid.Covers(goal) && grid.Joined(feet, goal, MostVisited) ? goal : Far.Toward(feet, goal) ?? goal;
        leg = (at, goal, Across(at - feet).Length() / 2);
        return at;
    }

    /// <summary>
    /// Whether nothing stands between two points of the floor, with room for a body as wide as theirs, and the ground between them can
    /// be walked all the way.
    /// </summary>
    private bool Open(Vector3 feet, Vector3 at)
    {
        Vector3 way = Across(at - feet);
        float far = way.Length(), height = feet.Y;
        if (far < Apart || sight.Ground.Walled(body, feet, at)) return false;
        // What they go to stands at the end, and the body may touch it there.
        if (far > AtIt && !sight.Ground.ClearWay(body, feet, feet + (at - feet) * (1 - AtIt / far))) return false;
        for (float gone = Apart; gone < far; gone += Apart)
        {
            Vector3 over = (feet + way * (gone / far)) with { Y = height };
            if (sight.Ground.FloorUnder(over, Apart * 1.5f, Apart * 1.5f) is not float floor || !sight.Ground.Admits(grid.Id, over with { Y = floor })) return false;
            height = floor;
        }
        return MathF.Abs(at.Y - height) < Apart * 1.5f;
    }

    /// <summary>
    /// The goal itself when they can walk to it, and else the nearest ground from which they are beside it: at its own height, or below
    /// it, as for a load on a wagon or a lamp on a wall.
    /// </summary>
    /// <param name="goal">Where they want to go.</param>
    /// <param name="feet">Where they stand.</param>
    /// <param name="wide">How far what they go to reaches about its middle.</param>
    private Vector3 StandFor(Vector3 goal, Vector3 feet, float wide)
    {
        if (!sight.Ground.Admits(grid.Id, goal))
            return grid.StandIn(goal, new StandInSearch(8, Level), (grid, feet), static (from, at) => from.grid.Joined(from.feet, at, MostVisited)) ?? Below(goal, feet, wide) ?? goal;
        return grid.Joined(feet, goal, MostVisited) ? goal : Below(goal, feet, wide) ?? goal;
    }

    /// <summary>
    /// The nearest ground below something from which they reach it with a hand put up and across, or null. So it isn't on the floor above,
    /// nor behind a wall.
    /// </summary>
    private Vector3? Below(Vector3 goal, Vector3 feet, float wide)
    {
        float most = body.Height + OverHead;
        return grid.StandIn(goal - Vector3.UnitY * ((most + AStep) / 2), new StandInSearch(8, (most - AStep) / 2), (Walk: this, grid, goal, feet, wide, Most: wide + body.Radius + Beside), static (from, at) =>
            Across(from.goal - at).Length() <= from.Most && from.Walk.HandGets(at, from.goal, from.wide) && from.grid.Joined(from.feet, at, MostVisited));
    }

    /// <summary>Whether whoever is as near to something as that across the floor is beside it, and not below or above it out of reach.</summary>
    private bool Reaches(Vector3 feet, Vector3 goal, float wide)
    {
        float up = goal.Y - feet.Y;
        return MathF.Abs(up) <= Level || up > 0 && up <= body.Height + OverHead && HandGets(feet, goal, wide);
    }

    /// <summary>Whether nothing stops a hand that goes straight up from here and then across to something.</summary>
    private bool HandGets(Vector3 feet, Vector3 goal, float wide)
    {
        Barriers barriers = sight.Ground.Barriers;
        Vector3 off = Vector3.UnitY * Off, hand = goal with { X = feet.X, Z = feet.Z } + off;
        return !barriers.Stops(Reaching.Hand, feet + off, hand) && barriers.Clear(Reaching.Hand, hand, goal + off) >= Across(goal - feet).Length() - wide - Off;
    }

    private Vector3 End(GoingState how)
    {
        State = how;
        return Vector3.Zero;
    }

    private static Vector3 Across(Vector3 way) => way with { Y = 0 };
}
