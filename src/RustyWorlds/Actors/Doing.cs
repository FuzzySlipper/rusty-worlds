using System.Numerics;

namespace RustyWorlds.Actors;

/// <summary>How somebody carries themselves. What they are doing is <see cref="DoingIs"/>.</summary>
public enum Stance { Standing, Walking, Falling, Striking }

/// <summary>What somebody is doing. It is one thing at a time, and changes at once.</summary>
public enum DoingIs
{
    Free,

    /// <summary>They draw back for a blow, and may still turn and give it up.</summary>
    Warning,

    /// <summary>They still draw back, and where the blow goes is settled.</summary>
    Committed,

    /// <summary>The weapon is on its way. A blow without a time for that is only a moment, and this is never seen of it.</summary>
    Strike,

    /// <summary>The blow is over, and they can't do anything else yet. <see cref="Doing.IsOpen"/> says whether that is because their weapon was turned aside.</summary>
    Recovery,

    /// <summary>Their guard is up, or on its way up or down. <see cref="Doing.Guard"/> says which.</summary>
    Guard,
    Flinch,
    Stagger,

    /// <summary>They are down or dead. For whoever is in a ledger that is their <see cref="Fate"/>, and nothing else says so.</summary>
    Down,

    /// <summary>They keep up a cast that has left the hand (<see cref="Cast.Keeps"/>).</summary>
    Keeping,
}

/// <summary>How long each part of a blow takes, in seconds. The numbers are the game's.</summary>
/// <param name="Back">From the beginning until the arm is back.</param>
/// <param name="Strike">How long the weapon then takes to the hit point.</param>
/// <param name="Recovery">How long after that until they can do anything else.</param>
public readonly record struct BlowTimes(float Back, float Strike, float Recovery)
{
    /// <summary>How long the arm stays back before the weapon comes.</summary>
    public float Holds { get; init; }

    /// <summary>How long after the beginning they commit themselves. Without a number that is when the weapon comes.</summary>
    public float? Commits { get; init; }

    /// <summary>How long after the beginning the hit point is.</summary>
    public float HitsAt => Back + Holds + Strike;

    /// <summary>How long after the beginning they commit themselves, whichever way that is said.</summary>
    public float CommitsAt => Commits ?? Back + Holds;
}

/// <summary>What a step came to. It goes no further than to the next moment at which something happens, so there is never more than one end in it.</summary>
/// <param name="Commits">Whether they have committed themselves now.</param>
/// <param name="Hits">Whether this is the hit point: whom does it meet?</param>
/// <param name="Ends">Whether what they are doing is at its end. They are still at it, so all of it can be read as it is at that moment, until <see cref="Doing.Next"/> or the next step.</param>
/// <param name="Left">How much of the step is left, in seconds, for another call.</param>
public readonly record struct DoingStep(bool Commits, bool Hits, bool Ends, float Left);

/// <summary>What a hit does to whoever is struck, as they are and as the game has them.</summary>
public readonly record struct ReelValues()
{
    /// <summary>How hard they are to push, against a man.</summary>
    public float Weight { get; init; } = 1;

    /// <summary>As light as anybody counts for a push, or something small would fly out of the room.</summary>
    public float Lightest { get; init; } = .4f;

    /// <summary>From what weight on a heavy blow has nobody stagger any more.</summary>
    public float StandsFrom { get; init; } = 3;

    /// <summary>Whether a light hit has them flinch out of their own blow. Without that it only jolts them while they are at one.</summary>
    public bool FlinchStops { get; init; } = true;

    /// <summary>How soon after the last time they can flinch again, in seconds, or quick cuts would hold them for ever.</summary>
    public float FlinchesAgain { get; init; } = 1;

    /// <summary>How long they flinch, stagger and lie, in seconds, and how long a push takes. Whoever is in a ledger lies until something has them get up.</summary>
    public float Flinches { get; init; } = .3f;
    public float Staggers { get; init; } = .9f;
    public float Lies { get; init; } = 3;
    public float Pushed { get; init; } = .15f;
}

/// <summary>What a save keeps of a blow under way in <see cref="Doing"/> when the game passes the time itself, as plain values.</summary>
public readonly record struct BlowState(BlowTimes Times, float Before, float Committed, bool Commits, bool Ended, bool Hits, float Opens, bool IsHeld = false);

/// <summary>
/// What a save keeps of <see cref="Doing"/>, as plain values. When the game passes the time itself (<see cref="Doing.Step"/>), a blow under way is kept in
/// <see cref="Blow"/>; older saves without it simply have none. For actors driven by <see cref="Strikes"/>, <see cref="Strikes.Save"/> keeps blows, casts and
/// ready spells while this keeps stagger, flinch, push, recovery, leap height and blow count. That somebody in a ledger is down is never in it, because the ledger says so.
/// </summary>
public readonly record struct DoingState()
{
    public DoingIs Is { get; init; }

    /// <summary>For how long already, and how long it lasts in all, in seconds.</summary>
    public float Into { get; init; }
    public float Lasts { get; init; }

    /// <summary>Whether it is a recovery in which they are open because their weapon was turned aside.</summary>
    public bool IsOpen { get; init; }

    /// <summary>How far a push still moves them, and in how many seconds.</summary>
    public Vector3 Push { get; init; }
    public float PushLasts { get; init; }

    /// <summary>How far a push moved them in the last step that hasn't been read by <see cref="Doing.Goes"/> yet.</summary>
    public Vector3 Goes { get; init; }

    /// <summary>How long ago they last flinched, in seconds.</summary>
    public float SinceFlinch { get; init; } = Doing.Long;

    /// <summary>How many attacks they have begun in all, so dice that depend on it continue unchanged.</summary>
    public uint Count { get; init; }

    /// <summary>How high a leap still has them after a lunge, in metres.</summary>
    public float Rise { get; init; }

    /// <summary>How much longer than usual the last or current attack waited while unseen, in seconds.</summary>
    public float Longer { get; init; }

    /// <summary>A blow under way when the game passes the time itself, or null.</summary>
    public BlowState? Blow { get; init; }
}

/// <summary>
/// The part that says what someone is doing now. It is the one truth about it: a flinch, a stagger or a fall takes the place of their blow, which then is
/// nowhere any more. Whoever draws and hears them reads it and never writes. Whatever moves them writes how they carry themselves.
/// </summary>
/// <remarks>
/// It has one clock. For whoever is here in a <see cref="Roster"/>, <see cref="Strikes"/> begins their blows and passes the time. A game without one calls
/// <see cref="Begin(in BlowTimes)"/> and <see cref="Step"/> itself. Doing both for one person is an error, and says so at once.
/// </remarks>
public sealed class Doing
{
    private enum Phase { None, Back, Hold, Strike, Keep, Recovery, Flinch, Stagger, Down }

    /// <summary>As near to a moment as counts for being there, in seconds.</summary>
    private const float Tiny = 1e-6f;

    /// <summary>Longer than anything here lasts, in seconds.</summary>
    internal const float Long = 1000;

    private Phase phase;
    private BlowTimes times;
    private Lunging? lunging;
    private Line? line;

    // How much of the blow lies before what they are at now, how long they have been at that, and, under the clock of Strikes, where in it that began.
    private float before, into, start;
    private float lasts, opens, committed;
    private bool commits, ended, hits, byHand;
    private GuardIs guards;

    private Vector3 pushing, goes;
    private float pushLeft, pushTakes, sinceFlinch = Long;

    /// <summary>How they hold themselves when they aren't striking.</summary>
    public Stance Rest { get; set; }

    public Stance Now => !IsFallen && phase is >= Phase.Back and <= Phase.Recovery ? Stance.Striking : Rest;

    public DoingIs Is => IsFallen ? DoingIs.Down : phase switch
    {
        Phase.Back or Phase.Hold => commits ? DoingIs.Committed : DoingIs.Warning,
        Phase.Strike => DoingIs.Strike,
        Phase.Keep => DoingIs.Keeping,
        Phase.Recovery => DoingIs.Recovery,
        Phase.Flinch => DoingIs.Flinch,
        Phase.Stagger => DoingIs.Stagger,
        Phase.Down => DoingIs.Down,
        _ => Guard is { Does: not GuardIs.Down } ? DoingIs.Guard : DoingIs.Free,
    };

    /// <summary>Goes up with each new thing they do, so that the same one twice is drawn twice.</summary>
    public uint Changes { get; private set; }

    /// <summary>How much of it is over, from 0 to 1. What has no end of its own is at 0 while they are free, and at 1 while they are down.</summary>
    public float Over => Is switch
    {
        DoingIs.Free => 0,
        DoingIs.Warning => Share(Into, times.CommitsAt),
        DoingIs.Committed => Share(Into - committed, times.Back + times.Holds - committed),
        DoingIs.Guard => Guard!.Does == GuardIs.Falling ? 1 - Guard.Height : Guard.Height,
        DoingIs.Down when IsFallen => 1,
        _ => Share(Lasted, Ends),
    };

    /// <summary>How long they have been at what <see cref="Is"/> says, in seconds. A warning goes on when they commit themselves. Whoever was down already when they came has lain there for 1000.</summary>
    public float Lasted => into - start;

    /// <summary>
    /// How long until something about it changes by itself, in seconds: they commit themselves, or it is at its end. A game that cuts its time there works
    /// everything out at exactly its moment. A guard has moments of its own (<see cref="Guard.Until"/>).
    /// </summary>
    public float Until => MathF.Min(IsFallen ? float.PositiveInfinity : MathF.Max(0, Ends - Lasted), IsUnderWay && !commits && times.CommitsAt - Into is > Tiny and float left ? left : float.PositiveInfinity);

    /// <summary>Whether a blow is under way that hasn't come to its hit point.</summary>
    public bool IsUnderWay => !IsFallen && phase is Phase.Back or Phase.Hold or Phase.Strike;
    private bool IsCasting => IsUnderWay || !IsFallen && phase == Phase.Keep;

    /// <summary>
    /// How far into the strike the weapon is, from 0 to 1. It is exactly 1 in the step that has the hit point, until <see cref="Next"/>. That is what
    /// <see cref="Lunge.Near"/> wants to know.
    /// </summary>
    public float IntoStrike => IsFallen ? 0 : hits ? 1 : phase == Phase.Strike ? Over : 0;

    /// <summary>Whether they have committed themselves in the blow that is under way.</summary>
    internal bool HasCommitted => IsUnderWay && commits;

    /// <summary>Whether they had committed themselves in what they are at, also in the very step in which it leaves the hand and is under way no longer.</summary>
    internal bool HadCommitted => commits;

    /// <summary>The times of the blow they are at.</summary>
    internal BlowTimes Times => times;

    /// <summary>Whether their arm is back and waits there.</summary>
    public bool IsHeld => !IsFallen && phase == Phase.Hold;

    /// <summary>Whether they can do nothing after a blow because their weapon was turned aside.</summary>
    public bool IsOpen => !IsFallen && opens > 0;

    /// <summary>Whether a push still moves them.</summary>
    public bool IsPushed => pushLeft > 0;

    /// <summary>Their guard, if they have one. A blow, a flinch, a stagger or a fall takes their arms from it.</summary>
    public Guard? Guard { get; set; }

    /// <summary>
    /// How they turn and come in with a blow that has a <see cref="Lunge"/>. <see cref="Strikes"/> goes on with it for whoever is in a roster, and a game without one does
    /// so itself. Such a game may also turn them with it between two blows, and so may one with a roster.
    /// </summary>
    public Lunging Lunging => lunging ??= new();

    /// <summary>
    /// Whether a blow with a <see cref="Lunge"/> has their feet, from its beginning until the hit point. As long as it does, whoever walks somebody in a roster lets them
    /// be: neither their own way nor a turn.
    /// </summary>
    public bool IsComing => IsUnderWay && Making?.Lunge is not null;

    /// <summary>How high a leap has them now, in metres. It is where they are drawn, and their feet stay on the ground.</summary>
    public float Rise => lunging?.Rise ?? 0;

    /// <summary>The attack they are making, or null. A game that passes the time itself knows its own blows, and has none here.</summary>
    public Attack? Attack => IsFallen ? null : Making;

    /// <summary>
    /// What they hold ready, or null. It lies beside whatever else they are at: one can walk about with it, and with free hands (<see cref="Cast.HandsFree"/>) strike. A
    /// stagger and a fall take it from them.
    /// </summary>
    public Attack? Ready => IsFallen ? null : InHand?.Attack;

    /// <summary>For how long they have held it ready, in seconds.</summary>
    public float ReadyFor => InHand?.For ?? 0;

    /// <summary>Whether what they are at is the short rest of a cast that they held ready, and not one from its beginning.</summary>
    public bool IsRelease { get; internal set; }

    /// <summary>Where on the ground what they cast goes, once that is settled, or null. It is for whoever draws the warning.</summary>
    public Spot? Spot { get; internal set; }

    /// <summary>Whether they can run and jump. While they cast something that slows them, or keep it up, they can only walk (<see cref="Cast.Slows"/>), and whoever moves them asks this.</summary>
    public bool MayRun => !IsCasting || Making?.Cast is not { Slows: true };

    /// <summary>How long they have been at it, in seconds: at their blow since it began, and at anything else as <see cref="Lasted"/> says.</summary>
    public float Into => before + into;

    /// <summary>Whom it was meant for, if anyone in particular.</summary>
    public ActorId? At { get; private set; }

    /// <summary>Goes up with every attack begun, so that one begun again is drawn again.</summary>
    public uint Count { get; private set; }

    /// <summary>Goes up with every harm that costs them health. It ends whatever takes them time.</summary>
    public uint Hurts { get; internal set; }

    /// <summary>What a save keeps of it. Setting it goes on from there.</summary>
    public DoingState State
    {
        get
        {
            if (!IsDriven && !IsFallen && phase is Phase.Back or Phase.Hold or Phase.Strike or Phase.Recovery)
                return new()
                {
                    Is = Is, Into = into, Lasts = Ends, IsOpen = opens > 0,
                    Push = pushLeft > 0 ? pushing * (pushLeft / pushTakes) : default, PushLasts = pushLeft, Goes = goes, SinceFlinch = sinceFlinch,
                    Count = Count, Rise = Rise, Longer = Longer,
                    Blow = new(times, before, committed, commits, ended, hits, opens, phase == Phase.Hold),
                };
            bool keeps = !IsFallen && phase >= Phase.Recovery;
            return new()
            {
                Is = keeps ? Is : DoingIs.Free, Into = keeps || !IsFallen && phase == Phase.None ? Lasted : 0, Lasts = keeps ? Ends : 0, IsOpen = keeps && opens > 0,
                Push = pushLeft > 0 ? pushing * (pushLeft / pushTakes) : default, PushLasts = pushLeft, Goes = goes, SinceFlinch = sinceFlinch,
                Count = Count, Rise = Rise, Longer = Longer,
            };
        }
        set
        {
            if (value.Blow is BlowState blow)
            {
                Phase restored = value.Is switch
                {
                    DoingIs.Warning or DoingIs.Committed => blow.IsHeld ? Phase.Hold : Phase.Back,
                    DoingIs.Strike => Phase.Strike,
                    DoingIs.Recovery => Phase.Recovery,
                    _ => Phase.None,
                };
                Enter(restored, keepsArms: true);
                if (phase != Phase.None)
                {
                    (times, before, into, start, lasts, opens, committed, commits, ended, hits) =
                        (blow.Times, blow.Before, value.Into, 0, 0, blow.Opens, blow.Committed, blow.Commits, blow.Ended, blow.Hits);
                }
            }
            else
            {
                Enter(value.Is switch { DoingIs.Recovery => Phase.Recovery, DoingIs.Flinch => Phase.Flinch, DoingIs.Stagger => Phase.Stagger, DoingIs.Down when line is null => Phase.Down, _ => Phase.None }, keepsArms: true);
                if (phase != Phase.None) (into, lasts, times, opens) = (value.Into, value.Lasts, new(0, 0, value.Lasts), value.IsOpen ? value.Lasts : 0);
                else into = value.Into;
            }
            (pushing, pushLeft, pushTakes, sinceFlinch, goes, Count, Longer, Seen) = (value.Push, value.PushLasts, value.PushLasts, value.SinceFlinch, value.Goes, value.Count, value.Longer, null);
            InHand = null;
            if (value.Rise > 0) Lunging.RestoreRise(value.Rise);
            else lunging?.Stops();
            guards = phase == Phase.None && !IsFallen && Guard is Guard guard ? guard.Does : GuardIs.Down;
        }
    }

    /// <summary>The attack as it was begun, also of somebody who has fallen since and is yet to lose it.</summary>
    internal Attack? Making { get; private set; }

    /// <summary>What they hold ready, and what they are casting only to hold it.</summary>
    internal Held? InHand { get; private set; }
    internal Held? InMaking { get; set; }

    /// <summary>What they keep up, whether they have let go of it already, and for how long it lasted once it is over.</summary>
    internal Upheld? Up { get; private set; }
    internal bool HasLetGo { get; set; }
    private float kept;

    /// <summary>Which way it goes: where they looked when they began or have looked since.</summary>
    internal Vector3 Aim { get; set; }
    internal bool Loosed { get; set; }

    /// <summary>What was settled about a shot at somebody under pressure, or null as long as they still aim. Whoever shoots at anybody else has nothing to settle.</summary>
    internal Spared? Settled { get; set; } = Spared.No;

    /// <summary>For how long they have aimed beyond the time they need, in seconds, and whether the game says where.</summary>
    internal float AimedOn { get; private set; }
    internal bool IsAimed { get; set; }

    /// <summary>They don't commit themselves yet, and are asked again after so many seconds.</summary>
    internal void AimsOn(float seconds)
    {
        into -= seconds;
        AimedOn += seconds;
    }

    /// <summary>They have settled where their shot goes.</summary>
    internal void Settles() => Commits();

    /// <summary>How much longer than usual the arm stays back in the blow or shot that is under way, in seconds, because whoever it is meant for can't see it. A game takes it off the time until the next one, so that no fewer fall.</summary>
    public float Longer { get; internal set; }

    /// <summary>How long after the beginning of their attack they are free again. That is later than the attack says if their weapon was turned aside.</summary>
    internal float Whole => Making is not Attack attack ? 0 : attack.Lunge is null ? MathF.Max(attack.Whole, attack.WindUp + attack.Lasts + opens) + kept : times.HitsAt + MathF.Max(times.Recovery, opens);
    internal bool IsOver { get; set; }

    /// <summary>The step in which Strikes last had them, or null if it never has. Whoever was left out of one has slept.</summary>
    internal ulong? Seen { get; private set; }
    internal List<ActorId> Struck { get; } = [];
    internal List<ulong> Broken { get; } = [];

    /// <summary>What is noted of it for the log, while that is on.</summary>
    internal Nearly? Nearly { get; set; }

    /// <summary>Whether they are at something that has to end before they can begin anything else.</summary>
    internal bool IsBusy => Is is not (DoingIs.Free or DoingIs.Guard);
    private bool IsFallen => line is { Fate: not Fate.Alive };

    private float Ends => phase switch
    {
        Phase.Back => times.Back,
        Phase.Hold => times.Holds,
        Phase.Strike => times.Strike,
        Phase.Keep => Making?.Cast?.Keeps?.Longest ?? 0,
        Phase.Recovery => MathF.Max(opens, times.Recovery),
        Phase.Flinch or Phase.Stagger or Phase.Down => lasts,
        _ => float.PositiveInfinity,
    };

    private static float Share(float into, float whole) => whole > 0 ? Math.Clamp(into / whole, 0, 1) : 1;

    // For a game that passes the time itself.

    /// <summary>A blow begins. It takes the place of whatever they were at, and their arms from their guard.</summary>
    public void Begin(in BlowTimes blow)
    {
        ByHand();
        Begin(blow, null);
    }

    /// <summary>
    /// Time passes, but no further than to the next moment at which something happens. While some is <see cref="DoingStep.Left"/>, call it again. So a long
    /// step comes to the same as many short ones.
    /// </summary>
    public DoingStep Step(float seconds)
    {
        ByHand();
        return Steps(seconds);
    }

    private DoingStep Steps(float seconds, bool adds = false)
    {
        Next();
        Notices();
        float left = Until, piece = seconds <= left + Tiny ? seconds : left;
        Passes(piece, adds);
        bool now = IsUnderWay && !commits && (double)Into >= times.CommitsAt - 1e-6;
        if (now) Commits();
        ended = Lasted >= Ends - Tiny;
        hits = ended && phase switch { Phase.Back => times.Holds <= 0 && times.Strike <= 0, Phase.Hold => times.Strike <= 0, var other => other == Phase.Strike };
        return new(now, hits, ended, seconds - piece);
    }

    /// <summary>
    /// Goes on to what comes next, if what they are doing is at its end. The next step does that too. A game calls it when it has read what it wants of that
    /// moment, and wants the next thing to begin now.
    /// </summary>
    public void Next()
    {
        if (!ended) return;
        float sum = phase switch { Phase.Back => times.Back, Phase.Hold => times.Back + times.Holds, Phase.Strike => times.HitsAt, _ => 0 };
        Phase next = phase switch
        {
            Phase.Back when times.Holds > 0 => Phase.Hold,
            Phase.Back or Phase.Hold when times.Strike > 0 => Phase.Strike,
            Phase.Back or Phase.Hold or Phase.Strike => Phase.Recovery,
            _ => Phase.None,
        };
        if (next == Phase.None)
        {
            Enter(next, keepsArms: true);
            return;
        }
        (phase, before, into, ended, hits) = (next, sum, 0, false, false);
        // The arm that is back is still the same warning.
        if (next != Phase.Hold) Changes++;
    }

    /// <summary>They don't commit themselves yet, although it was time for it, as somebody who goes on aiming. They are asked again after so many seconds.</summary>
    public void Waits(float seconds)
    {
        if (!commits) return;
        commits = false;
        into -= seconds;
    }

    /// <summary>
    /// The step of their guard, for a game that passes the time itself. It is <see cref="Guard.Step"/>, and what they are doing knows of it at once: a guard that
    /// rises ends their own blow and the rest of one, and none rises while they flinch, stagger or lie.
    /// </summary>
    public GuardStep Guards(float seconds, in GuardNow now)
    {
        if (Guard is not Guard guard) return default;
        GuardStep step = guard.Step(seconds, Is is DoingIs.Flinch or DoingIs.Stagger or DoingIs.Down ? now with { Hands = GuardHands.Taken } : now);
        if (step.Rose) Stops();
        Notices();
        return step;
    }

    // For everybody.

    /// <summary>They give their blow up, or what is left after one, and are free.</summary>
    public void Stops()
    {
        if (phase is >= Phase.Back and <= Phase.Recovery) Enter(Phase.None, keepsArms: true);
    }

    /// <summary>Their weapon was turned aside: from the hit point on they can neither strike nor guard for so long. Whoever is at no blow is open from now on.</summary>
    public void Opens(float seconds)
    {
        if (seconds <= 0 || IsFallen) return;
        if (phase == Phase.None)
        {
            times = default;
            Enter(Phase.Recovery);
        }
        if (phase <= Phase.Recovery) opens = MathF.Max(opens, seconds);
    }

    /// <summary>What a hit has done to them, as the road has it (<see cref="HitSteps{TOf}"/>). Returns whether they have lost a blow that was under way.</summary>
    public bool Takes<TOf>(in Impact<TOf> hit, in ReelValues reels) => Takes(hit.Does, hit.Moves, reels);

    /// <summary>They flinch, stagger or fall, for whatever reason the game has, and are pushed. Returns whether they have lost a blow that was under way.</summary>
    /// <param name="does">What becomes of them. Whoever is in a ledger falls by their health alone (<see cref="Harm"/>), and here it is an error.</param>
    /// <param name="push">Which way and how far they are pushed, in metres. It takes the place of a push that is still going on.</param>
    /// <param name="reels">How long all of that lasts.</param>
    public bool Takes(HitDoes does, Vector3 push, in ReelValues reels)
    {
        if (push != default) (pushing, pushLeft, pushTakes) = (push, MathF.Max(.001f, reels.Pushed), MathF.Max(.001f, reels.Pushed));
        if (IsFallen || does is HitDoes.Nothing or HitDoes.Jolt) return false;
        // It is only a jolt to whoever casts, whoever says so.
        if (does == HitDoes.Flinch && IsCasting && Making?.Cast is { FlinchBreaks: false }) return false;
        if (does == HitDoes.Fall && line is not null) throw new InvalidOperationException("Somebody in a ledger goes down by losing their health. Use Harm.");
        bool isLost = (does != HitDoes.Flinch || InHand is { Attack.Cast.FlinchBreaks: true }) && LosesReady();
        bool loses = IsCasting || isLost;
        // Whoever flinches while they recover isn't free any sooner for it.
        float flinches = MathF.Max(reels.Flinches, phase is Phase.Recovery or Phase.Flinch ? Ends - Lasted : 0);
        Enter(does switch { HitDoes.Flinch => Phase.Flinch, HitDoes.Stagger => Phase.Stagger, _ => Phase.Down });
        lasts = does switch { HitDoes.Flinch => flinches, HitDoes.Stagger => reels.Staggers, _ => reels.Lies };
        if (does == HitDoes.Flinch) sinceFlinch = 0;
        return loses;
    }

    /// <summary>
    /// How far a push moves them in this step, for whoever moves the body: they add it, and stop at walls. It is said once. Asking again gives nothing, and
    /// neither what a wall held back nor what nobody asked for is kept for the next step.
    /// </summary>
    public Vector3 Goes()
    {
        Vector3 now = goes;
        goes = default;
        return now;
    }

    /// <summary>Whether a light hit has them flinch now.</summary>
    internal bool Flinches(in ReelValues reels) => !IsFallen && phase is not (Phase.Stagger or Phase.Down) && sinceFlinch >= reels.FlinchesAgain && (!IsCasting || (Making?.Cast is Cast cast ? cast.FlinchBreaks : reels.FlinchStops));

    /// <summary>What they were casting is ready, and stays so.</summary>
    internal void GetsReady(Held held)
    {
        Stop();
        InHand = held;
    }

    /// <summary>They don't hold it ready any more. Returns whether they did.</summary>
    internal bool LosesReady()
    {
        bool had = InHand is not null;
        InHand = null;
        return had;
    }

    // For Strikes, Harm and the roster.

    /// <summary>Whose it is. From then on it is their fate that says whether they are down.</summary>
    internal void Follows(Line of)
    {
        if (line == of) return;
        line = of;
        if (IsFallen) (into, start) = (Long, 0);
    }

    /// <summary>They have gone down, or up again. Their own blow is gone with it.</summary>
    internal void FateChanged(Fate was)
    {
        lunging?.Stops();
        LosesReady();
        if (was == Fate.Alive || !IsFallen) Enter(Phase.None);
    }

    /// <summary>Whether Strikes passes the time.</summary>
    internal bool IsDriven { get; private set; }

    /// <summary>Strikes passes the time from now on.</summary>
    internal void Drives(Line of)
    {
        if (byHand) throw new InvalidOperationException("The time of somebody whom Strikes has was passed by Doing.Step too, or their blow begun by Doing.Begin. Leave both to Strikes.");
        Follows(of);
        IsDriven = true;
    }

    internal void Begin(Attack attack, in BlowTimes times, ActorId? at, Vector3 aim, ulong step)
    {
        Begin(times, attack);
        if (attack.Lunge is Lunge lunge) Lunging.Begins(lunge);
        (At, Aim, Seen, Loosed, IsOver, Nearly) = (at, aim, step, false, false, null);
        (Settled, AimedOn, IsAimed, Longer) = (Spared.No, 0, false, 0);
        Struck.Clear();
        Broken.Clear();
    }

    /// <summary>
    /// A step under the clock of Strikes. The seconds of an attack are added up from its beginning, and it falls in the first step that ends after its
    /// wind-up.
    /// </summary>
    internal void Go(float seconds, ulong step)
    {
        bool again = Seen == step;
        Seen = step;
        Notices();
        Passes(seconds, again);
        if (Rise > 0) Lunging.ComesDown(seconds);
        if (Making is not Attack attack)
        {
            if (!IsFallen && Lasted >= Ends - Tiny) Enter(Phase.None, keepsArms: true);
            return;
        }
        if (phase == Phase.Back && into >= attack.WindUp) Turns(attack.Cast?.Keeps is null ? Phase.Strike : Phase.Keep, attack.WindUp);
        if (phase == Phase.Strike && into >= attack.WindUp + attack.Lasts) Turns(Phase.Recovery, attack.WindUp + attack.Lasts);
    }

    /// <summary>
    /// A piece of a step of a blow with a <see cref="Lunge"/>, also under the clock of Strikes. That one goes to exactly each of its moments, so that a long step comes to
    /// the same as many short ones.
    /// </summary>
    internal DoingStep GoOn(float seconds, ulong step)
    {
        bool again = Seen == step;
        Seen = step;
        DoingStep now = Steps(seconds, again);
        if (Rise > 0 && !IsUnderWay) Lunging.ComesDown(seconds);
        return now;
    }

    internal void Stop() => Enter(Phase.None, keepsArms: true);

    /// <summary>It has left the hand, and they keep it up from now on.</summary>
    internal void Keeps(Upheld up) => Up = up;

    /// <summary>They keep it up no longer, or never did. The recovery began at that moment, which may lie within this step.</summary>
    internal void LeavesOff()
    {
        kept = Up?.For ?? 0;
        Up = null;
        if (phase == Phase.Keep) Turns(Phase.Recovery, Making!.WindUp + kept);
    }

    internal bool IsHeldPhase => phase == Phase.Hold;
    internal (float Before, float Into, float Start, float Opens, float Committed, bool Commits, float Kept) Parts => (before, into, start, opens, committed, commits, kept);

    /// <summary>Restores an attack under way (or its recovery) from a save without disturbing push, flinch timer, guard, or ready spell.</summary>
    internal void RestoreAttack(
        Attack attack,
        in BlowTimes blowTimes,
        DoingIs is_,
        bool isHeld,
        float before_,
        float into_,
        float start_,
        float opens_,
        float committed_,
        bool commits_,
        ActorId? at,
        Vector3 aim,
        bool isAimed,
        bool loosed,
        bool isOver,
        bool isRelease,
        Spot? spot,
        Spared? settled,
        float aimedOn,
        float longer,
        float kept_,
        bool hasLetGo,
        uint count,
        IReadOnlyList<ActorId>? struck,
        IReadOnlyList<ulong>? broken,
        Held? making,
        Upheld? up,
        LungeState? lunge,
        ulong step)
    {
        phase = is_ switch
        {
            DoingIs.Warning or DoingIs.Committed => isHeld ? Phase.Hold : Phase.Back,
            DoingIs.Strike => Phase.Strike,
            DoingIs.Keeping => Phase.Keep,
            DoingIs.Recovery => Phase.Recovery,
            _ => Phase.None,
        };
        (times, before, into, start, lasts, opens, committed, commits, ended, hits) =
            (blowTimes, before_, into_, start_, 0, opens_, committed_, commits_, false, false);
        (Making, At, Aim, IsAimed, Loosed, IsOver, IsRelease, Spot, Settled, AimedOn, Longer, kept, HasLetGo, InMaking, Up, Nearly, Seen) =
            (attack, at, aim, isAimed, loosed, isOver, isRelease, spot, settled, aimedOn, longer, kept_, hasLetGo, making, up, null, step);
        if (count > Count) Count = count;
        Struck.Clear();
        if (struck is not null) Struck.AddRange(struck);
        Broken.Clear();
        if (broken is not null) Broken.AddRange(broken);
        if (lunge is not null) Lunging.Restore(lunge, attack.Lunge);
        else lunging?.Ends();
        guards = GuardIs.Down;
        Changes++;
    }

    /// <summary>Restores a cast held ready without disturbing whatever else they are doing (such as flinching or striking with free hands).</summary>
    internal void RestoreReady(Held held, uint count, ulong step)
    {
        InHand = held;
        if (count > Count) Count = count;
        Seen = step;
    }

    /// <summary>Marks them as seen in this step after restoring, or clears any stale attack from before.</summary>
    internal void ClearAttack(ulong step)
    {
        if (Making is not null) Enter(Phase.None, keepsArms: true);
        InHand = null;
        Seen = step;
    }

    /// <summary>Drops a blow, shot, throw or cast that is still drawn back before it has landed or left, keeping any push, guard, flinch timer, or cast already held ready.</summary>
    internal bool DropsDrawn()
    {
        if (Making is null || phase is not (Phase.Back or Phase.Hold) || Loosed || IsOver || Struck.Count > 0 || Broken.Count > 0 || lunging is { Waiting.Count: > 0 }) return false;
        Enter(Phase.None, keepsArms: true);
        return true;
    }

    /// <summary>
    /// Whatever they were at is lost, because they have slept or because the one it was meant for is gone. Not even a push or a leap is left of it. What they hold ready
    /// besides is lost only to sleep.
    /// </summary>
    internal void Drops(bool keepsReady = false)
    {
        (pushLeft, goes) = (0, default);
        lunging?.Stops();
        if (!keepsReady) LosesReady();
        if (phase != Phase.None) Stop();
    }

    private void Begin(in BlowTimes blow, Attack? attack)
    {
        Enter(Phase.Back);
        (times, Making) = (blow, attack);
        Count++;
    }

    private void Turns(Phase to, float at)
    {
        (phase, start) = (to, at);
        Changes++;
    }

    private void Commits()
    {
        (commits, committed) = (true, Into);
        if (phase != Phase.Strike) Changes++;
    }

    private void Enter(Phase to, bool keepsArms = false)
    {
        (phase, before, into, start, opens, commits, ended, hits, Making, At) = (to, 0, 0, 0, 0, false, false, false, null, null);
        (InMaking, Spot, IsRelease, Up, HasLetGo, kept) = (null, null, false, null, false, 0);
        Changes++;
        if (IsDriven && to != Phase.Back) lunging?.Ends();
        if (!keepsArms) Guard?.Swings();
        guards = GuardIs.Down;
    }

    /// <summary>Their guard may have begun to rise, or be down again.</summary>
    private void Notices()
    {
        GuardIs now = phase == Phase.None && !IsFallen && Guard is Guard guard ? guard.Does : GuardIs.Down;
        if (now == guards) return;
        if (now == GuardIs.Down || guards == GuardIs.Down) Changes++;
        (guards, into, start) = (now, 0, 0);
    }

    /// <param name="seconds">How long.</param>
    /// <param name="adds">Whether it is one more piece of the same step, of which nobody may have asked yet how far a push moves them.</param>
    private void Passes(float seconds, bool adds)
    {
        sinceFlinch = MathF.Min(Long, sinceFlinch + seconds);
        if (!adds) goes = default;
        if (pushLeft > 0)
        {
            float part = MathF.Min(seconds, pushLeft);
            goes += pushing * (part / pushTakes);
            pushLeft -= part;
        }
        into += seconds;
    }

    private void ByHand()
    {
        if (IsDriven) throw new InvalidOperationException("Strikes passes the time of whoever is here, and begins their blows. Doing.Step and Doing.Begin are for a game without a roster.");
        byHand = true;
    }
}

/// <summary>A cast that somebody holds ready, or makes ready to hold.</summary>
internal sealed class Held(Attack attack)
{
    internal Attack Attack { get; } = attack;

    /// <summary>The short rest of it, for when they let go. They may have to wait for their turn with it, so it is made once.</summary>
    internal Attack Release => field ??= Attack with { WindUp = Attack.Cast!.Release };

    /// <summary>Whom it is meant for, and which way it goes, or null for the way to them or the way they face.</summary>
    internal ActorId? At { get; set; }
    internal Vector3? Aim { get; set; }

    /// <summary>For how long it has been ready, in seconds, whether they want to let go, and whether they have been told that it isn't their turn.</summary>
    internal float For { get; set; }
    internal bool LetsGo { get; set; }
    internal bool Refused { get; set; }
}

/// <summary>A cast that somebody keeps up.</summary>
internal sealed class Upheld(ActorId? at)
{
    /// <summary>Whom it goes to, if it goes to somebody, or is meant for.</summary>
    internal ActorId? At { get; } = at;

    /// <summary>For how long already, in seconds, and how often it has acted.</summary>
    internal float For { get; set; }
    internal int Beats { get; set; }

    /// <summary>Which way they want a beam to go.</summary>
    internal Vector3 Wants { get; set; }

    /// <summary>Everybody it has met, how much it has taken from each in all, and where in the log that stands.</summary>
    private readonly List<(ActorId Who, double Lost, int Noted)> met = [];

    private readonly List<ActorId> spared = [];

    internal bool Has(ActorId who) => Find(who) >= 0;

    /// <summary>It has taken more from somebody. Returns how much that makes altogether.</summary>
    internal double Takes(ActorId who, double lost)
    {
        int i = Find(who);
        if (i < 0)
        {
            met.Add((who, Math.Max(0, lost), -1));
            return Math.Max(0, lost);
        }
        met[i] = met[i] with { Lost = met[i].Lost + Math.Max(0, lost) };
        return met[i].Lost;
    }

    /// <summary>It would have met somebody whom the game spares. Returns whether that is so for the first time.</summary>
    internal bool Misses(ActorId who)
    {
        if (spared.Contains(who)) return false;
        spared.Add(who);
        return true;
    }

    /// <summary>It is one line in the log for each of them, with all that they have lost.</summary>
    internal void Notes(Nearly nearly, ActorId who, string named)
    {
        int i = Find(who);
        if (met[i].Noted < 0)
        {
            met[i] = met[i] with { Noted = nearly.Struck.Count };
            nearly.Met.Add(who);
            nearly.Struck.Add(new(named, met[i].Lost));
        }
        else nearly.Struck[met[i].Noted] = new(named, met[i].Lost);
    }

    private int Find(ActorId who)
    {
        for (int i = 0; i < met.Count; i++) if (met[i].Who == who) return i;
        return -1;
    }

    internal UpheldMet[] MetSnapshot()
    {
        if (met.Count == 0) return [];
        UpheldMet[] copy = new UpheldMet[met.Count];
        for (int i = 0; i < met.Count; i++) copy[i] = new(met[i].Who, met[i].Lost);
        return copy;
    }

    internal ActorId[] SparedSnapshot() => spared.Count == 0 ? [] : [.. spared];

    internal void Restore(IReadOnlyList<UpheldMet>? metSaved, IReadOnlyList<ActorId>? sparedSaved)
    {
        met.Clear();
        if (metSaved is not null)
            foreach (UpheldMet one in metSaved) met.Add((one.Who, one.Lost, -1));
        spared.Clear();
        if (sparedSaved is not null) spared.AddRange(sparedSaved);
    }
}
