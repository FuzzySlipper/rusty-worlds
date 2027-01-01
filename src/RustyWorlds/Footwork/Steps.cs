using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Footwork;

/// <summary>A foot as it is now.</summary>
/// <param name="Sole">Where it is flat, or would be.</param>
/// <param name="Lift">How far it is held off the ground, in metres.</param>
/// <param name="Roll">How far it is rolled, in radians: above 0 with the toes up, on its heel, and below 0 with the heel up, on its ball.</param>
/// <param name="Down">Whether it is on the ground, and so stays where it is.</param>
public readonly record struct Foot(Footprint Sole, float Lift, float Roll, bool Down);

/// <param name="Turns">How fast a body comes round on its feet where it stands, in radians a second. Whoever moves it may turn it at once, and it is seen to follow.</param>
/// <param name="TurnsWalking">The same for one who walks at the clip's own pace, so that nobody goes backwards for long who turns back.</param>
/// <param name="Gathers">
/// How fast a body gathers speed and brakes, in metres a second each second. Whoever moves it may have it go from one step to the next, and it is seen to follow a little
/// behind for a moment. Without it the body is always just where the game has it, and sinks into a lunge when it sets off.
/// </param>
/// <param name="Trails">How far behind it is then at the most, in metres.</param>
/// <param name="Raised">How high a foot is lifted in a step, in metres.</param>
/// <param name="Jumps">Above this speed one was put somewhere else and hasn't walked there, in metres a second.</param>
/// <param name="RunsFrom">Whoever has a run breaks into it above this speed, in metres a second,</param>
/// <param name="WalksFrom">and walks again below this one. Between the two they go on with what they do, so nobody changes back and forth.</param>
/// <param name="Changes">How long it takes to go over from the one to the other, in seconds.</param>
public sealed record StepsTuning(float Turns = 3f, float TurnsWalking = 5.5f, float? Gathers = 3f, float Trails = .4f, float Raised = .05f, float Jumps = 6f, float RunsFrom = 2.15f, float WalksFrom = 1.9f, float Changes = .3f);

/// <summary>
/// The feet of somebody whom something else moves: a crowd, a route, a body in the Engine's physics. A foot that is down stays where it is until its turn
/// comes in the walk, and is then put where the body will be in the middle of the time it is to stand there. The same rule walks, turns on the spot,
/// takes the last short steps to a stop and goes round others, and it never moves a foot that is on the ground.
/// </summary>
/// <remarks>
/// It says where feet are and draws nothing. What poses a leg to them is <c>PlantedLegs</c>. The game's movement isn't touched: only what is seen of it
/// is a little behind (<see cref="Feet"/>, <see cref="Yaw"/>), because nobody can set off or turn as fast as a number. It makes no garbage.
/// In a run both feet are off the ground most of the time, so there the clip has them, and goes on just as far as the body does (<see cref="Runs"/>).
/// </remarks>
/// <param name="stride">How they walk.</param>
/// <param name="tuning">How quick they are with it.</param>
/// <param name="run">How they run, if they have a clip for it. Without it, whoever hurries takes more steps of a walk.</param>
public sealed class Steps(Stride stride, StepsTuning tuning, Stride? run = null)
{
    /// <summary>The part of the clip's cadence at which one steps who goes nowhere, the one at which one turns, and the one at which one puts the feet down who has just run.</summary>
    private const float SlowCadence = .85f, TurnCadence = 1.25f, StopCadence = 1.5f;
    /// <summary>
    /// How much longer than the clip's the steps get of one who walks faster, and of one who runs. In a walk that is longer the foot behind pulls the body down
    /// before it is lifted, and with more steps in a run a foot misses its turn. At how many times the clip's pace a walk begins to be a run, and is one, for whoever has only a walk.
    /// </summary>
    private const float Longest = 1.05f, LongestRunning = 1.2f, BeginsToRun = 1.5f, RunsAt = 2;
    /// <summary>What counts as going, in metres a second, and as turning, in radians a second. How near a foot is there, in metres and radians.</summary>
    private const float Goes = .03f, LeastTurn = .05f, InPlace = .012f, Straight = .06f;
    /// <summary>The part of its turn within which a foot may still be lifted, and how little of a walk it must be for the turns to begin anew.</summary>
    private const float NotTooLate = .4f, HardlyWalks = .2f;
    /// <summary>The part of its way after which a foot comes down where it was going, whatever the body does then.</summary>
    private const float Committed = .85f;
    /// <summary>The part of its way in which a foot that was lifted flat comes to roll as in a stride.</summary>
    private const float Straightens = .5f;
    /// <summary>How fast the place a foot is going to moves when the body changes its mind, in metres a second, and how fast in a run, where it isn't seen.</summary>
    private const float MindChanges = 3, MindChangesRunning = 60;
    /// <summary>How far a foot is left behind the body beyond what the walk has before the steps come quicker, in metres, over how much more they do so fully, and how much quicker.</summary>
    private const float LeftBehind = .04f, FarBehind = .16f, Hurries = 1.6f;
    /// <summary>Over how long the speed is taken, in seconds: a crowd shoves people about by a hair in each step.</summary>
    private const float Steadies = .08f;
    /// <summary>How fast a body that is behind catches up, as a share of what it lacks in a second.</summary>
    private const float CatchesUp = 1;
    /// <summary>What is steeper than this is a step or a sill and not a slope. A slope is taken over so many metres, and a body rises over a sill in about so many seconds.</summary>
    private const float Steepest = 1, SlopeOver = .15f, Rises = .1f;
    /// <summary>What is higher than this nobody steps up or down at once, in metres.</summary>
    private const float Highest = .6f;
    /// <summary>The longest time it goes on in one piece, and the longest it is told of in which somebody walked and wasn't put there, in seconds.</summary>
    private const float Piece = 1 / 30f, Gap = .5f;
    private const float Degrees = MathF.PI / 180;

    /// <summary>The roll of a foot over the time it is down, and over the time it is not, for one who walks as the clip does.</summary>
    private static readonly (float At, float Roll)[] WhileDown = [(0, 20 * Degrees), (.13f, 0), (.52f, 0), (.8f, -20 * Degrees), (1, -52 * Degrees)];
    private static readonly (float At, float Roll)[] WhileUp = [(0, -52 * Degrees), (.12f, -58 * Degrees), (.5f, -8 * Degrees), (.82f, 26 * Degrees), (1, 20 * Degrees)];

    private struct Side
    {
        internal Foot Is;
        internal bool Up;
        /// <summary>Where it goes while it is up.</summary>
        internal Footprint Goal;
        /// <summary>How far into its turn it was when it was lifted, and how far it was rolled then beyond one that comes out of a stride.</summary>
        internal float Since, Beyond;
        /// <summary>Whether it stayed where it was when it was its turn, and so doesn't come down on its heel.</summary>
        internal bool Stayed;
    }

    private readonly Side[] feet = new Side[2];
    private Vector3 velocity, goes;
    private float turning, wants, slope;
    /// <summary>How fast the game has them get on, in metres a second.</summary>
    private float hasThemGo;
    private float? left;
    private bool isRunning;
    /// <summary>How far the run is ahead of the walk in its clip when the same foot is in the middle of its way.</summary>
    private readonly float runsAhead = run is null ? 0 : Part(MiddleOf(run) - MiddleOf(stride));
    /// <summary>Where the game had them last.</summary>
    private Vector3 had;
    private bool isHere;

    /// <summary>Where in the walking clip the body is, from 0 to 1, and how much of a walk it is: 0 for one who stands, 1 for one as fast as the clip.</summary>
    public float Phase { get; private set; }
    public float Walks { get; private set; }

    /// <summary>How much of a run it is, from 0 to 1, and where in the running clip the body is then. The same foot is on its way in both clips, so they can be laid over each other.</summary>
    public float Runs { get; private set; }
    public float RunPhase => Part(Phase + runsAhead);

    /// <summary>How much lower than its running clip has it the body has to be now, in metres, so that a foot that is down is on the ground.</summary>
    public float Above => run is null ? 0 : run.Above * Runs;

    /// <summary>How much their feet roll from the heel to the ball: as much as it is a walk, and as far as it goes ahead. Back and to the side they are put down flat.</summary>
    private float rolls;

    /// <summary>Whether both feet are where one stands, and nothing is to be done.</summary>
    public bool Planted { get; private set; } = true;

    /// <summary>Where the body is by now and which way it is turned: where the game has it, or a little behind.</summary>
    public Vector3 Feet { get; private set; }
    public float Yaw { get; private set; }

    /// <summary>A foot, 0 for the left one.</summary>
    public Foot Of(int side) => feet[side].Is;

    /// <summary>They stand here, as if they always had.</summary>
    public void Appear(Vector3 at, float yaw)
    {
        (Feet, had, Yaw, wants, velocity, goes, turning, slope, left, Walks, Runs, isRunning, Planted, isHere) = (at, at, yaw, yaw, default, default, 0, 0, null, 0, 0, false, true, true);
        hasThemGo = 0;
        for (int side = 0; side < feet.Length; side++) feet[side] = new() { Is = new(stride.Stands[side].Under(at, yaw), 0, 0, true), Stayed = true };
    }

    /// <summary>The scene's origin has moved, and all that stands in it by so much. Nobody has taken a step.</summary>
    public void MoveOrigin(Vector3 by)
    {
        (Feet, had) = (Feet + by, had + by);
        for (int side = 0; side < feet.Length; side++)
            feet[side] = feet[side] with { Is = feet[side].Is with { Sole = Off(feet[side].Is.Sole) }, Goal = Off(feet[side].Goal) };

        Footprint Off(in Footprint sole) => sole with { At = sole.At + by };
    }

    /// <summary>They are here now, so many seconds later. Whoever got further than one can walk is put there.</summary>
    /// <param name="at">Where the game has them.</param>
    /// <param name="yaw">Which way it has them face.</param>
    /// <param name="seconds">How long after the time before, by the world's own clock.</param>
    /// <param name="toGo">How far they still go before they stop, in metres, if the game knows. Then the last steps are short ones, and nobody steps over the place and back.</param>
    public void Step(Vector3 at, float yaw, float seconds, float? toGo = null)
    {
        if (!isHere || seconds > Gap || Flat(at - had).Length() > tuning.Jumps * MathF.Max(seconds, Piece) || MathF.Abs(at.Y - had.Y) > Highest)
        {
            Appear(at, yaw);
            return;
        }
        if (seconds <= 0) return;
        int pieces = Math.Max(1, (int)MathF.Ceiling(seconds / Piece - .01f));
        float each = seconds / pieces;
        Vector3 on = (at - had) / pieces;
        wants = yaw;
        float along = new Vector2(at.X - had.X, at.Z - had.Z).Length(), up = at.Y - had.Y;
        if (along > 0 && MathF.Abs(up) <= along * Steepest) slope += (up / along - slope) * MathF.Min(1, along / SlopeOver);
        for (int i = 1; i <= pieces; i++)
        {
            had += on;
            hasThemGo += (Flat(on).Length() / each - hasThemGo) * MathF.Min(1, each / Steadies);
            left = toGo is float far ? far + along / pieces * (pieces - i) + Flat(had - Feet).Length() : null;
            Go(Follow(on, each), each);
        }
        // What little the adding up has lost.
        Feet += at - had;
        had = at;
    }

    private static Vector3 Flat(Vector3 way) => way with { Y = 0 };

    /// <summary>How far the body gets that follows where the game has it: it gathers speed, catches up, and is slower towards a stop it knows of. It never gets ahead.</summary>
    private Vector3 Follow(Vector3 on, float seconds)
    {
        Vector3 behind = had - Feet;
        float rises = behind.Y * MathF.Min(1, seconds / Rises);
        (behind, on) = (Flat(behind), Flat(on));
        if (tuning.Gathers is not float gathers) return behind with { Y = rises };
        Vector3 wanted = on / seconds + (behind - on) * CatchesUp;
        float most = gathers * seconds, off = Vector3.Distance(goes, wanted);
        goes = off <= most ? wanted : goes + (wanted - goes) * (most / off);
        if (left is float rest && goes.Length() is var fast && fast * fast > 2 * gathers * rest && fast > 0) goes *= MathF.Sqrt(2 * gathers * rest) / fast;
        Vector3 gets = goes * seconds, over = behind - gets;
        if (Vector3.Dot(over, goes) < 0) gets = behind;
        else if (over.Length() is var trails && trails > tuning.Trails) gets += over * (1 - tuning.Trails / trails);
        goes = gets / seconds;
        return gets with { Y = rises };
    }

    private void Go(Vector3 on, float seconds)
    {
        Feet += on;
        velocity += (Flat(on) / seconds - velocity) * MathF.Min(1, seconds / Steadies);
        float before = Yaw, off = Footprint.Turn(Yaw, wants), most = Comes * seconds;
        Yaw = MathF.Abs(off) <= most ? wants : MathF.IEEERemainder(Yaw + MathF.Sign(off) * most, MathF.Tau);
        turning = Footprint.Turn(before, Yaw) / seconds;

        float speed = velocity.Length(), pace = speed / stride.Pace;
        Walks = MathF.Min(1, pace);
        rolls = speed > Goes ? Walks * Math.Clamp(Vector3.Dot(velocity, Facing.Forward(Yaw)) / speed, 0, 1) : 0;
        bool turns = MathF.Abs(turning) > LeastTurn, moves = speed > Goes || turns;
        if (Planted || moves && !feet[0].Up && !feet[1].Up && Walks < HardlyWalks)
        {
            // The foot that has further to go goes first. The clip isn't seen yet, so it may begin anywhere.
            int first = Farther();
            if (first < 0 && Planted) return;
            if (first >= 0) (Planted, Phase) = (false, stride.Lifts[first]);
        }
        // Whoever is faster than the clip takes longer steps and more of them, and from some length on only more.
        float cadence = (pace > 1 ? MathF.Max(MathF.Sqrt(pace), pace / float.Lerp(Longest, LongestRunning, Math.Clamp((pace - BeginsToRun) / (RunsAt - BeginsToRun), 0, 1))) : float.Lerp(turns ? TurnCadence : SlowCadence, 1, Walks)) / stride.Seconds;
        cadence *= 1 + Hurries * Late(speed, cadence);
        if (run is not null)
        {
            // Nobody breaks into a run who only catches up.
            isRunning = isRunning ? speed > tuning.WalksFrom : MathF.Min(speed, hasThemGo) > tuning.RunsFrom;
            Runs += Math.Clamp((isRunning ? 1 : 0) - Runs, -seconds / tuning.Changes, seconds / tuning.Changes);
            // Its steps are as long as the clip's: whoever runs is never slower than one who begins to walk again. One who stops dead puts the feet down at once.
            float least = isRunning ? tuning.WalksFrom / run.Far : float.Lerp(StopCadence / stride.Seconds, cadence, MathF.Min(1, speed / tuning.WalksFrom));
            cadence = float.Lerp(cadence, MathF.Max(least, Flat(on).Length() / seconds / run.Far), Runs);
        }
        Phase = Part(Phase + cadence * seconds);
        for (int side = 0; side < feet.Length; side++) Move(ref feet[side], side, cadence, seconds, !feet[1 - side].Up);
        Planted = !moves && !feet[0].Up && !feet[1].Up && Farther() < 0;
    }

    private void Move(ref Side foot, int side, float cadence, float seconds, bool otherIsDown)
    {
        float lifts = stride.Lifts[side], swing = Part(stride.Lands[side] - lifts);
        if (Runs > 0)
        {
            // In a run a foot is on its way for longer, and doesn't wait for the other one.
            float longer = float.Lerp(swing, SwingOf(run!, side), Runs);
            (lifts, swing, otherIsDown) = (Part(lifts - (longer - swing) / 2), longer, otherIsDown || isRunning);
        }
        float into = Part(Phase - lifts), stands = (1 - swing) / cadence;
        if (!foot.Up && otherIsDown && into < swing * NotTooLate)
        {
            // Its turn. It stays where it is if that is where it would be put.
            foot.Goal = Wanted(side, (swing - into) / cadence + stands / 2);
            foot.Up = !(Vector3.Distance(foot.Is.Sole.At, foot.Goal.At) < InPlace && MathF.Abs(Footprint.Turn(foot.Is.Sole.Yaw, foot.Goal.Yaw)) < Straight);
            (foot.Stayed, foot.Since, foot.Beyond) = (!foot.Up, into, foot.Is.Roll - WhileUp[0].Roll * rolls);
        }
        if (foot.Up && into >= swing)
        {
            foot.Up = false;
            foot.Is = foot.Is with { Sole = foot.Goal };
        }
        if (foot.Up)
        {
            float swings = swing - foot.Since, part = Math.Clamp((into - foot.Since) / swings, 0, 1), before = MathF.Max(0, part - cadence * seconds / swings);
            // The feet of one who runs are the clip's, and so nobody sees where they were meant to go.
            if (part < Committed || Runs > 0)
            {
                Footprint wanted = Wanted(side, (swing - into) / cadence + stands / 2);
                float most = float.Lerp(MindChanges, MindChangesRunning, Runs) * seconds, off = MathF.Max(Vector3.Distance(foot.Goal.At, wanted.At), MathF.Abs(Footprint.Turn(foot.Goal.Yaw, wanted.Yaw)) / 2);
                foot.Goal = off <= most ? wanted : Footprint.Mix(foot.Goal, wanted, most / off);
            }
            // It goes on from where it is, so a body that changes its mind bends the foot's way and doesn't break it.
            float nearer = 1 - (1 - Ease(part)) / (1 - Ease(before)), up = MathF.Sin(part * MathF.PI);
            foot.Is = new(Footprint.Mix(foot.Is.Sole, foot.Goal, nearer), tuning.Raised * up * up, Along(WhileUp, part) * rolls + foot.Beyond * (1 - Ease(MathF.Min(1, part / Straightens))), false);
            return;
        }
        // One whose turn has come and who still waits for the other foot is on its ball.
        float roll = into < swing ? WhileDown[^1].Roll * (foot.Stayed ? 1 - Ease(MathF.Min(1, into / (swing * NotTooLate))) : 1) : Along(WhileDown, (into - swing) / (1 - swing));
        foot.Is = foot.Is with { Lift = 0, Roll = (foot.Stayed ? MathF.Min(0, roll) : roll) * rolls, Down = true };
    }

    /// <summary>How much too far behind the body a foot is that is down, or still swinging back after a stop, from 0 to 1. Whoever sets off all at once takes a quick, short first step, and whoever stops dead brings a trailing foot back promptly.</summary>
    private float Late(float speed, float cadence)
    {
        float far = 0;
        for (int side = 0; side < feet.Length; side++)
        {
            if (feet[side].Up && Walks >= HardlyWalks) continue;
            Vector3 off = Feet - feet[side].Is.Sole.At;
            float stands = (1 - Part(stride.Lands[side] - stride.Lifts[side])) / cadence;
            float reach = new Vector2(stride.Walks[side].At.X, stride.Walks[side].At.Z).Length();
            if (feet[side].Up) reach = MathF.Max(reach, new Vector2(stride.Stands[side].At.X, stride.Stands[side].At.Z).Length());
            far = MathF.Max(far, new Vector2(off.X, off.Z).Length() - speed * stands / 2 - reach);
        }
        return Math.Clamp((far - LeftBehind) / FarBehind, 0, 1);
    }

    /// <summary>Where a foot goes that will be in the middle of its stand after so many seconds: narrower and straighter the more it is a walk.</summary>
    private Footprint Wanted(int side, float seconds)
    {
        (Vector3 at, float yaw) = Ahead(seconds);
        return Footprint.Mix(stride.Stands[side], stride.Walks[side], Walks).Under(at, yaw);
    }

    /// <summary>Where the body will be, as far as anybody can tell: on as it goes, no further than to its stop, and turned as it is to be.</summary>
    private (Vector3 At, float Yaw) Ahead(float seconds)
    {
        float speed = velocity.Length(), far = speed * seconds;
        if (left is float rest)
        {
            // It brakes before its stop, and so gets there later, but no further.
            if (tuning.Gathers is float gathers && speed * speed / (2 * gathers) is var brakes && far > rest - brakes) far = rest - brakes + MathF.Min(brakes, (far - (rest - brakes)) / 2);
            far = MathF.Min(far, rest);
        }
        float off = Footprint.Turn(Yaw, wants), turned = Math.Clamp(off, -Comes * seconds, Comes * seconds);
        // The ground is where the game has them, and not where the body has got to in rising over a sill.
        Vector3 at = speed > Goes ? Feet + velocity / speed * far : Feet;
        return (at with { Y = had.Y + (speed > Goes ? slope * Vector3.Dot(at - had, velocity) / speed : 0) }, Yaw + turned);
    }

    /// <summary>The foot that is further from where it is to stand a moment from now, or neither when both are there.</summary>
    private int Farther()
    {
        (Vector3 at, float yaw) = Ahead(stride.Seconds / 2);
        float one = Off(0), other = Off(1);
        return one <= 1 && other <= 1 ? -1 : one > other ? 0 : 1;

        float Off(int side)
        {
            Footprint to = stride.Stands[side].Under(at, yaw), now = feet[side].Is.Sole;
            return MathF.Max(Vector3.Distance(now.At, to.At) / InPlace, MathF.Abs(Footprint.Turn(now.Yaw, to.Yaw)) / Straight);
        }
    }

    /// <summary>How fast the body comes round now, in radians a second.</summary>
    private float Comes => float.Lerp(tuning.Turns, tuning.TurnsWalking, Walks);

    private static float Part(float phase) => phase - MathF.Floor(phase);
    private static float SwingOf(Stride of, int side) => Part(of.Lands[side] - of.Lifts[side]);
    /// <summary>When the left foot is in the middle of its way, taken from both feet.</summary>
    private static float MiddleOf(Stride of)
    {
        float left = of.Lifts.Left + SwingOf(of, 0) / 2, right = of.Lifts.Right + SwingOf(of, 1) / 2 + .5f;
        return left + MathF.IEEERemainder(right - left, 1) / 2;
    }
    private static float Ease(float part) => part * part * (3 - 2 * part);

    private static float Along((float At, float Roll)[] curve, float at)
    {
        int next = 1;
        while (next < curve.Length - 1 && at > curve[next].At) next++;
        ((float from, float one), (float to, float other)) = (curve[next - 1], curve[next]);
        return float.Lerp(one, other, Ease(Math.Clamp((at - from) / (to - from), 0, 1)));
    }
}
