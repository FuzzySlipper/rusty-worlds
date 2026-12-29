using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <summary>What the game has decided a walker does about its target.</summary>
public enum PursuitMove
{
    /// <summary>It stays where it is, and strikes if it can. Beside a shut door a body wider than it walks in steps clear first.</summary>
    Hold,
    /// <summary>It closes in until it can strike.</summary>
    Chase,
    /// <summary>It backs off, facing its target.</summary>
    Retreat,
    /// <summary>It circles its target, facing it.</summary>
    Strafe,
    /// <summary>It runs to <see cref="PursuitOrder.Refuge"/>, in sight or not, and doesn't strike.</summary>
    Flee,
}

/// <summary>What a pursuit came to in one step.</summary>
public enum PursuitState
{
    Idle, Chase, Retreat, Strafe, Flee,
    /// <summary>It is within reach and stands to strike.</summary>
    Strike,
    /// <summary>It stands at its place on the waiting ring, facing the fight, until it gets a turn.</summary>
    Wait,
    /// <summary>It is looking where it last saw its target.</summary>
    Search,
    /// <summary>It has lost its target and has nowhere left to look. It says so once, then is idle.</summary>
    Lost,
    /// <summary>For several steps nothing has joined it to where it is going, or its body hasn't got on where it goes straight.</summary>
    Blocked,
}

/// <summary>Who a walker is after this step, as the game sees them.</summary>
/// <param name="Id">Who they are, as a <see cref="Walker"/> counts.</param>
/// <param name="Feet">Where their feet are; for one it doesn't notice this is not read.</param>
/// <param name="Radius">How far their body reaches about their feet, in metres.</param>
/// <param name="Noticed">Whether the walker knows where they are this step, by whatever sense the game gives it.</param>
/// <param name="InSight">Whether the walker has a clear line to strike them.</param>
/// <param name="Distance">How far a strike has to go, measured as the game measures its attacks' reach.</param>
public readonly record struct Quarry(ulong Id, Vector3 Feet, float Radius, bool Noticed, bool InSight, float Distance);

/// <summary>How a walker that no longer notices its target looks for it: where it last was, then on the way it was going.</summary>
/// <param name="Distance">How far past the place it was last seen it looks, in metres.</param>
/// <param name="Stride">How much further it looks each time it finds nothing, in metres.</param>
public readonly record struct PursuitSearch(float Distance, float Stride);

/// <summary>What the game has decided for one walker's step. Worlds decides none of it.</summary>
/// <param name="Move">What it does.</param>
/// <param name="Reach">How far it can strike this step, in metres; nothing, it has no way to and stays idle unless it flees.</param>
public readonly record struct PursuitOrder(PursuitMove Move, float? Reach)
{
    /// <summary>Whether it may strike this step.</summary>
    public bool MayStrike { get; init; } = true;

    /// <summary>
    /// Whether it takes its turn among those striking its target up close. Those that shoot or cast don't.
    /// </summary>
    public bool TakesTurn { get; init; }

    /// <summary>How far off it makes for as it backs away or circles, in metres.</summary>
    public float Aside { get; init; } = 2f;

    /// <summary>Which way it circles: 1 to its right, -1 to its left.</summary>
    public int Side { get; init; } = 1;

    /// <summary>Where it flees to (<see cref="Fleeing"/> suggests some).</summary>
    public Vector3 Refuge { get; init; }

    /// <summary>How it looks for a target it no longer notices; none, it gives up.</summary>
    public PursuitSearch? Search { get; init; }

    /// <summary>
    /// How many steps running nothing joins it to where it is going before it counts as blocked. One that goes straight on
    /// (<see cref="WalkKind.Straight"/>) is judged by its body instead: a step counts when the last one left it where it stood.
    /// </summary>
    public uint BlockedAfter { get; init; } = 2;

    internal void Validate()
    {
        if (!Enum.IsDefined(Move)) throw new ArgumentOutOfRangeException(nameof(Move));
        if (Reach is float reach && (!float.IsFinite(reach) || reach <= 0f)) throw new ArgumentOutOfRangeException(nameof(Reach));
        if (!float.IsFinite(Aside) || Aside <= 0f) throw new ArgumentOutOfRangeException(nameof(Aside));
        if (Side is not (1 or -1)) throw new ArgumentOutOfRangeException(nameof(Side));
        if (Move == PursuitMove.Flee && !Bodies.Finite(Refuge)) throw new ArgumentOutOfRangeException(nameof(Refuge));
        if (Search is { } search && !(search.Distance > 0f && search.Stride > 0f)) throw new ArgumentOutOfRangeException(nameof(Search));
        ArgumentOutOfRangeException.ThrowIfZero(BlockedAfter);
    }
}

/// <summary>How a walker gets about, whatever it is after: the same as a <see cref="WalkRequest"/> without its goal.</summary>
public readonly record struct Gait(float Stride, float Seconds, IReadOnlyList<ulong> Grids, uint MostVisited, ulong Step)
{
    /// <inheritdoc cref="WalkRequest.Height"/>
    public float? Height { get; init; }

    /// <inheritdoc cref="WalkRequest.NoRoute"/>
    public NoRoute NoRoute { get; init; }

    /// <inheritdoc cref="WalkRequest.Route"/>
    public WalkRoute? Route { get; init; }

    public WalkRequest To(Vector3 goal) => new(goal, Stride, Seconds, Grids, MostVisited, Step) { Height = Height, NoRoute = NoRoute, Route = Route };
}

/// <summary>
/// What a walker remembers of its pursuit between steps. The game keeps it with its actor, and may save it: it is a
/// plain value, and a new one remembers nothing.
/// </summary>
/// <param name="State">What the last step came to.</param>
/// <param name="Target">Who it remembers, or none.</param>
/// <param name="LastSeen">Where it last noticed them.</param>
/// <param name="Heading">Which way they were going then, or none.</param>
/// <param name="Searched">How far past there it has looked, in metres.</param>
/// <param name="Failures">How many steps running nothing has joined it to where it is going, or it hasn't got on.</param>
public readonly record struct PursuitMemory(PursuitState State, ulong? Target, Vector3 LastSeen, Vector3 Heading, float Searched, uint Failures)
{
    /// <summary>
    /// Where it stood when the last step told it to go straight on, or none. A save may leave it out: the first step after
    /// it then counts as getting on.
    /// </summary>
    public Vector3? Stood { get; init; }

    /// <summary>The same memory after the world's origin has moved.</summary>
    public PursuitMemory MoveOrigin(Vector3 by) => this with { LastSeen = LastSeen + by, Stood = Stood + by };

    internal PursuitMemory Forgotten => this with { Target = null, LastSeen = default, Heading = default, Searched = 0f };

    internal PursuitMemory Noticing(in Quarry quarry)
    {
        Vector3 went = Target == quarry.Id ? quarry.Feet - LastSeen : Vector3.Zero;
        return this with { Target = quarry.Id, LastSeen = quarry.Feet, Heading = went.LengthSquared() > .0001f ? Vector3.Normalize(went) : Vector3.Zero, Searched = 0f };
    }
}

/// <summary>What a pursuit comes to this step. The game moves the body and starts the attack, if it chooses to.</summary>
/// <param name="State">What the walker is doing.</param>
/// <param name="Walk">Where its body goes.</param>
/// <param name="StrikeDue">Whether it stands where it can strike, and has its turn to.</param>
/// <param name="Turn">Its turn among those striking the same target; none, it takes no turns.</param>
public readonly record struct PursuitStep(PursuitState State, WalkStep Walk, bool StrikeDue, MeleeTurn? Turn);

/// <summary>
/// Carries out what a game has decided a walker does about its target: chase, back off, circle, flee, or look where it
/// last saw them. It knows nothing of attacks beyond a reach, and says when a strike is due.
/// </summary>
/// <param name="ways">What finds each step.</param>
/// <param name="turns">Who strikes up close and where the rest stand; none, everyone closes in at once.</param>
public sealed class Pursuit(Wayfinder ways, IMeleeTurns? turns = null)
{
    private static readonly Part timedAs = new("going after somebody");

    /// <summary>From how far off one goes straight to its end of an opening, and from how far off it looks at its target there, in metres. One whom the crowd brings no nearer to its slot goes straight on from there too.</summary>
    private const float Straightly = 1.2f, Looks = .6f;

    /// <summary>From how near its slot one that can't strike yet goes straight there, and how near counts as there, in metres. A crowd counts it as there a little short of the slot.</summary>
    private const float Lastly = .3f, Exactly = .002f;

    /// <summary>For those in a crowd, who can get past one another in a doorway.</summary>
    private readonly OpeningEnds? ends = ways.Rules.Crowd is null ? null : new(ways);

    /// <summary>The least share of its stride a waiter must come nearer its place to count as on its way rather than queued.</summary>
    private const float QueuedShare = .25f;

    /// <summary>The least share of its stride a body told to go straight on must have gone to count as getting on. One that starts from rest is slow at first.</summary>
    private const float LeastOn = .01f;

    /// <summary>How far above a goal its floor is looked for, and how far below, in metres.</summary>
    private const float FloorAbove = .25f, FloorBelow = 16f;

    /// <summary>One walker's step.</summary>
    /// <param name="walker">The walker.</param>
    /// <param name="memory">What it remembers, kept up to date here.</param>
    /// <param name="quarry">Who it is after; none, it has no target and stays idle, or flees.</param>
    /// <param name="order">What the game has decided.</param>
    /// <param name="gait">How it gets about.</param>
    public PursuitStep Step(in Walker walker, ref PursuitMemory memory, in Quarry? quarry, in PursuitOrder order, in Gait gait)
    {
        using Timing timing = timedAs.Time();
        order.Validate();
        if (walker.Down)
        {
            memory = default;
            turns?.Release(walker.Id);
            ends?.Leaves(walker.Id);
            return new(PursuitState.Idle, new(WalkKind.Stay, walker.Feet, walker.Yaw, NavigationPathOutcome.Reached, null), false, null);
        }

        // Worlds doesn't move it, so only the next step shows whether its body got on.
        bool stuck = memory.Stood is Vector3 stood && (gait.Height is null ? Bodies.Planar(walker.Feet - stood) : Vector3.Distance(walker.Feet, stood)) < gait.Stride * LeastOn;
        memory = memory with { Stood = null };

        bool noticed = quarry is { Noticed: true };
        Vector3? search = null;
        if (noticed) memory = memory.Noticing(quarry!.Value);
        else if (quarry is { } unseen && order is { Search: { } looking, Reach: float near }) memory = Looked(walker, memory, unseen.Id, near, looking, gait.Height is null, out search);
        else memory = memory.Forgotten;

        bool strike = noticed && order.Move != PursuitMove.Flee && order.MayStrike && quarry!.Value.InSight && quarry.Value.Distance <= order.Reach;
        PursuitState state = order.Move == PursuitMove.Flee ? PursuitState.Flee
            : order.Reach is null || quarry is null ? PursuitState.Idle
            : !noticed ? search is not null ? PursuitState.Search
                : memory.State is PursuitState.Idle or PursuitState.Lost ? PursuitState.Idle : PursuitState.Lost
            : order.Move == PursuitMove.Retreat ? PursuitState.Retreat
            : order.Move == PursuitMove.Strafe ? PursuitState.Strafe
            : strike ? PursuitState.Strike
            : order.Move == PursuitMove.Hold ? PursuitState.Idle : PursuitState.Chase;

        // A melee attacker near its target takes its turn: without a slot it neither closes in nor strikes, but keeps to
        // its place on the waiting ring, and stands there once it arrives.
        MeleeTurn? turn = null;
        Vector3? place = null;
        bool waiting = false, facing = state is PursuitState.Retreat or PursuitState.Strafe;
        bool crowded = ends is not null && gait.Height is null;
        if (turns is not null && order is { TakesTurn: true, Reach: float reach } && noticed
            && state is PursuitState.Chase or PursuitState.Strike or PursuitState.Strafe or PursuitState.Retreat)
        {
            Quarry target = quarry!.Value;
            // The slot stands where the strike is within reach as the game measures it, not from feet to feet.
            float measuredShort = Bodies.Planar(target.Feet - walker.Feet) - target.Distance;
            MeleeTurn mine = turns.Claim(new(new(walker.Id, walker.Feet, walker.Body.Radius), new(target.Id, target.Feet, target.Radius),
                reach, target.InSight && target.Distance <= reach, gait.Step, gait.Seconds, measuredShort) { At = crowded ? ends!.Has(walker, target) : null });
            turn = mine;
            if (mine.Kind == MeleeTurnKind.Slot) (place, facing) = (mine.Point, facing || target.InSight && target.Distance <= reach);
            else if (mine.Kind == MeleeTurnKind.Wait)
            {
                strike = false;
                (state, waiting) = (mine.Standing ? PursuitState.Wait : PursuitState.Chase, !mine.Standing);
                (place, facing) = (mine.Point, facing || target.InSight);
            }
        }
        if (turn is null) turns?.Release(walker.Id);
        Vector3? end = null;
        if (crowded)
        {
            MeleeTurnKind? kind = turn?.Kind;
            if (kind is MeleeTurnKind.Wait)
            {
                // With an end it claims its turn there in the next step.
                if (state is PursuitState.Chase or PursuitState.Wait) ends!.For(walker, quarry!.Value, order.Reach!.Value, null, gait);
            }
            else if (kind is not null && state == PursuitState.Chase) place = (end = ends!.For(walker, quarry!.Value, order.Reach!.Value, place ?? quarry.Value.Feet, gait)) ?? place;
            else if (kind is not null && state == PursuitState.Strike) end = ends!.Aside(walker, quarry!.Value, order.Reach!.Value, gait);
            else if (kind is not null && state is PursuitState.Strafe or PursuitState.Retreat) ends!.Keeps(walker, quarry!.Value, gait.Step);
            else ends!.Leaves(walker.Id);
        }

        WalkStep step;
        if (state is PursuitState.Chase or PursuitState.Search or PursuitState.Retreat or PursuitState.Strafe or PursuitState.Flee)
        {
            Vector3 goal = state switch
            {
                PursuitState.Flee => order.Refuge,
                PursuitState.Search => search!.Value,
                PursuitState.Retreat => BackFrom(walker.Feet, quarry!.Value.Feet, order.Aside),
                PursuitState.Strafe => Around(walker.Feet, quarry!.Value.Feet, order.Aside * order.Side),
                _ => place ?? quarry!.Value.Feet,
            };
            // Over no floor at all it keeps its height.
            float level = walker.Feet.Y - (gait.Height ?? 0f);
            Vector3? straight = state switch
            {
                PursuitState.Retreat => OnFloor(BackFrom(walker.Feet, quarry!.Value.Feet, gait.Stride), level),
                PursuitState.Strafe => OnFloor(Around(walker.Feet, quarry!.Value.Feet, gait.Stride * order.Side), level),
                _ => null,
            };
            float far = Bodies.Planar(goal - walker.Feet), left = end is null ? float.MaxValue : far;
            // Just short of its slot a wall's end may still be in the way of its strike. Near a wall its route may also end in the last cell before the
            // slot, and the crowd brings it no nearer.
            bool lastly = state == PursuitState.Chase && turn is { Kind: MeleeTurnKind.Slot } && far > Exactly
                && (far <= Lastly || far <= Straightly && ways.Rules.Crowd is WalkCrowd crowd && crowd.EndsBefore(walker, goal, ways.Ground));
            step = (left <= Straightly || lastly) && ways.LastBit(walker, goal, gait) is WalkStep last ? last : ways.Step(walker, gait.To(OnFloor(goal, level)) with
            {
                // One whose place lies behind its target has to go round them. One that looks for them goes to where it saw them, and
                // would slow down before whoever still stands there.
                Whom = state == PursuitState.Search
                    || state == PursuitState.Chase && Bodies.Planar(goal - quarry!.Value.Feet) < Bodies.Planar(walker.Feet - quarry.Value.Feet) ? quarry!.Value.Id : null,
                Straight = straight, ClosesIn = state == PursuitState.Chase && place is null,
                // Nobody stands where it runs to, backs off to or circles to: where that can't be walked to, the game picks another.
                ToSpot = state is PursuitState.Flee or PursuitState.Retreat or PursuitState.Strafe,
            });
            if (waiting && !crowded && step.Joined && Bodies.Planar(walker.Feet - goal) - Bodies.Planar(step.Feet - goal) < gait.Stride * QueuedShare)
            {
                // One that comes no nearer its place, queued behind others, waits where it stands rather than be slid
                // about by the bodies in its way. In a crowd it presses on and looks for a gap.
                state = PursuitState.Wait;
                step = Facing(ways.Hover(walker, gait.To(walker.Feet)), walker, quarry!.Value.Feet) with { Waypoint = step.Waypoint };
            }
            else if (step.Kind == WalkKind.Straight ? !stuck : !step.Stuck && (step.Joined || step.Kind is WalkKind.WayOut or WalkKind.SetDown))
            {
                memory = memory with { Failures = 0 };
                // The place of one that waits, or of one near enough to strike, may lie behind it. Turning round to walk
                // there it could lose sight of its target, and forget it or go to and fro on the spot looking for it.
                // One that hasn't a clear line to it yet has some way round to go, and looks where it walks.
                if (facing || left < Looks) step = Facing(step, walker, quarry!.Value.Feet);
            }
            else
            {
                memory = memory with { Failures = Math.Min(memory.Failures, uint.MaxValue - 1) + 1 };
                if (memory.Failures >= order.BlockedAfter)
                {
                    // It would only keep the others from having a turn there.
                    if (state == PursuitState.Chase && turn is { Kind: MeleeTurnKind.Slot } && end is null && turns!.NoWay(walker.Id)) ways.AskAgain(walker.Id);
                    state = PursuitState.Blocked;
                }
            }
            // One that is there already isn't told to go anywhere.
            if (step.Kind == WalkKind.Straight && Vector3.Distance(step.Feet, walker.Feet) > gait.Stride * LeastOn) memory = memory with { Stood = walker.Feet };
        }
        else
        {
            memory = memory with { Failures = 0 };
            // One that has just stopped may have been on its way past a shut door. A striker steps clear only where it can still strike.
            WalkStep? stands = ways.Clear(walker, gait.To(walker.Feet), state == PursuitState.Strike ? Striking(walker, quarry!.Value, order.Reach!.Value, gait.Stride) : null) is Vector3 clear
                ? ways.Step(walker, gait.To(clear)) : null;
            // It strikes once it has left room for the next.
            if (stands is null && end is Vector3 aside && ways.LastBit(walker, aside, gait) is WalkStep makesRoom) (stands, strike) = (makesRoom, false);
            // One that strikes holds its ground. The others make way for who cannot get by.
            step = stands ?? (crowded && state != PursuitState.Strike ? ways.Rest(walker, walker.Feet, gait.Seconds) : ways.Hover(walker, gait.To(walker.Feet)));
            if (noticed && state is PursuitState.Wait or PursuitState.Strike) step = Facing(step, walker, quarry!.Value.Feet);
        }
        memory = memory with { State = state };
        return new(state, step, strike, turn);
    }

    /// <summary>How near its target one that strikes may stand: out of their body, and a stride within its reach as the game measures it.</summary>
    private static Within Striking(in Walker walker, in Quarry quarry, float reach, float stride)
    {
        float now = Bodies.Planar(walker.Feet - quarry.Feet);
        return new(quarry.Feet, MathF.Min(now, walker.Body.Radius + quarry.Radius), MathF.Max(now, now - quarry.Distance + reach - stride));
    }

    /// <summary>Forgets a walker that is gone, and gives up its turn.</summary>
    public void Forget(ulong walker)
    {
        turns?.Release(walker);
        ends?.Forget(walker);
        ways.Forget(walker);
    }

    /// <summary>The world's origin has moved, and everyone with it. Its <see cref="Wayfinder"/> and what each walker remembers are moved by the game.</summary>
    public void MoveOrigin(Vector3 by) => ends?.MoveOrigin(by);

    /// <summary>Where a walker looks for a target it doesn't notice, further on each time it finds nothing, until it has looked far enough.</summary>
    private static PursuitMemory Looked(in Walker walker, PursuitMemory memory, ulong target, float near, PursuitSearch search, bool walks, out Vector3? place)
    {
        place = null;
        if (memory.Target != target) return memory.Forgotten;
        Vector3 at = memory.LastSeen + memory.Heading * memory.Searched, off = walker.Feet - at;
        if (walks) off.Y = 0f;
        if (off.Length() <= near)
        {
            if (memory.Heading == Vector3.Zero || memory.Searched >= search.Distance) return memory.Forgotten;
            memory = memory with { Searched = MathF.Min(search.Distance, memory.Searched + search.Stride) };
            at = memory.LastSeen + memory.Heading * memory.Searched;
        }
        place = at;
        return memory;
    }

    /// <summary>
    /// A goal on its own floor: one at the walker's height lies under that floor where the ground rises even a little,
    /// or far above it where it falls, and stands on no cell either way.
    /// </summary>
    private Vector3 OnFloor(Vector3 goal, float otherwise) => goal with { Y = ways.Ground.FloorUnder(goal, FloorAbove, FloorBelow) ?? otherwise };

    private static Vector3 BackFrom(Vector3 from, Vector3 threat, float distance)
    {
        Vector3 away = (from - threat) with { Y = 0f };
        return away.LengthSquared() > .0001f ? from + Vector3.Normalize(away) * distance : from;
    }

    /// <summary>A point further round a target, as far from it as the walker is.</summary>
    private static Vector3 Around(Vector3 from, Vector3 target, float aside)
    {
        Vector3 spoke = (from - target) with { Y = 0f };
        if (spoke.LengthSquared() <= .0001f) return from;
        Vector3 toward = -Vector3.Normalize(spoke), round = spoke + new Vector3(-toward.Z, 0f, toward.X) * aside;
        return (target + Vector3.Normalize(round) * spoke.Length()) with { Y = from.Y };
    }

    private static WalkStep Facing(WalkStep step, in Walker walker, Vector3 target) => step with { Yaw = Walking.Facing.Yaw(target - walker.Feet, walker.Yaw) };
}

/// <summary>
/// Places to run to: straight away from a threat, then turned further aside each time the game finds the last one could
/// not be walked to. The game keeps to the one it chose until the walker is there or the threat has moved: chosen afresh
/// every step, one could take back the step the last one made.
/// </summary>
public static class Fleeing
{
    private static readonly float[] Turns = [0f, 45f, -45f, 90f, -90f, 135f, -135f];

    /// <summary>How many ways there are to try.</summary>
    public static int Ways => Turns.Length;

    public static Vector3 Refuge(Vector3 from, Vector3 threat, float distance, int attempt)
    {
        if (!float.IsFinite(distance) || distance <= 0f) throw new ArgumentOutOfRangeException(nameof(distance));
        if (attempt < 0 || attempt >= Turns.Length) throw new ArgumentOutOfRangeException(nameof(attempt));
        Vector3 away = (from - threat) with { Y = 0f };
        // Standing on the threat gives no away. Any way serves, so it is the same one every time.
        away = away.LengthSquared() > .0001f ? Vector3.Normalize(away) : Vector3.UnitZ;
        (float sin, float cos) = MathF.SinCos(Turns[attempt] * MathF.PI / 180f);
        return from + new Vector3(away.X * cos - away.Z * sin, 0f, away.X * sin + away.Z * cos) * distance;
    }
}
