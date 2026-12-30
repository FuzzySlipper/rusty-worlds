using System.Numerics;

namespace RustyWorlds.Actors;

/// <summary>How somebody carries themselves. What they are doing is <see cref="DoingIs"/>.</summary>
public enum Stance { Standing, Walking, Falling, Striking }

/// <summary>Which hand or hands an attack or a guard takes. What says nothing takes both.</summary>
[Flags]
public enum Hands
{
    None = 0,
    Right = 1,
    Left = 2,
    Both = Right | Left,
}

/// <summary>What somebody is doing. Each hand has its own state, and a flinch, stagger or fall belongs to the whole person.</summary>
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

/// <summary>What one hand (or no-hand lane) is doing right now on a <see cref="Doing"/>.</summary>
public readonly record struct HandState(
    DoingIs Is,
    Attack? Attack,
    Attack? Ready,
    float ReadyFor,
    float Into,
    float Lasted,
    float Over,
    float Until,
    uint Changes,
    bool IsHeld,
    bool IsOpen,
    bool IsRelease,
    Spot? Spot,
    ActorId? At);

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
/// <param name="Ends">Whether what they are doing is at its end. They are still at it, so all of it can be read as it is at that moment, until <see cref="Doing.Next()"/> or the next step.</param>
/// <param name="Left">How much of the step is left, in seconds, for another call.</param>
public readonly record struct DoingStep(bool Commits, bool Hits, bool Ends, float Left)
{
    /// <summary>Which hand(s) committed in this piece, or <see cref="Hands.None"/> when none (or only the no-hand lane) did.</summary>
    public Hands CommittedHands { get; init; }

    /// <summary>Which hand(s) reached their hit point in this piece, or <see cref="Hands.None"/> when none (or only the no-hand lane) did.</summary>
    public Hands HitHands { get; init; }

    /// <summary>Which hand(s) ended their current part in this piece, or <see cref="Hands.None"/> when none (or only the actor state or no-hand lane) did.</summary>
    public Hands EndedHands { get; init; }
}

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
public readonly record struct BlowState(BlowTimes Times, float Before, float Committed, bool Commits, bool Ended, bool Hits, float Opens, bool IsHeld = false, DoingIs Is = DoingIs.Free, float Into = 0, Hands Hands = Hands.Both);

/// <summary>
/// What a save keeps of <see cref="Doing"/>, as plain values. When the game passes the time itself (<see cref="Doing.Step(float)"/>), a blow under way is kept in
/// <see cref="Blow"/> (and optional <see cref="Left"/> / <see cref="None"/> for additional hands); older saves without them simply have none. For actors driven by
/// <see cref="Strikes"/>, <see cref="Strikes.Save"/> keeps blows, casts and ready spells while this keeps stagger, flinch, push, recovery, leap height and blow count.
/// That somebody in a ledger is down is never in it, because the ledger says so, only for how long (<see cref="Fallen"/>).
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

    /// <summary>All of that push, and in how many seconds it goes. With these it goes on to the last digit as if nobody had saved. Without them, as in an older save, it goes on from what was left.</summary>
    public Vector3 PushWhole { get; init; }
    public float PushTakes { get; init; }

    /// <summary>How far a push moved them in the last step that hasn't been read by <see cref="Doing.Goes"/> yet.</summary>
    public Vector3 Goes { get; init; }

    /// <summary>For how long somebody whom the ledger has down has been down, in seconds. Null for everybody else, and in an older save, after which they have lain there for long.</summary>
    public float? Fallen { get; init; }

    /// <summary>How long ago they last flinched, in seconds.</summary>
    public float SinceFlinch { get; init; } = Doing.Long;

    /// <summary>How many attacks they have begun in all, so dice that depend on it continue unchanged.</summary>
    public uint Count { get; init; }

    /// <summary>How high a leap still has them after a lunge, in metres.</summary>
    public float Rise { get; init; }

    /// <summary>How much longer than usual the last or current attack waited while unseen, in seconds.</summary>
    public float Longer { get; init; }

    /// <summary>A blow under way in the primary (right or both hands) lane when the game passes the time itself, or null.</summary>
    public BlowState? Blow { get; init; }

    /// <summary>A blow under way in the left hand when the game passes the time itself, or null.</summary>
    public BlowState? Left { get; init; }

    /// <summary>A blow under way in the no-hand lane when the game passes the time itself, or null.</summary>
    public BlowState? None { get; init; }
}

/// <summary>
/// The part that says what someone is doing now. It is the one truth about it: each hand has its own clock, while a flinch, a stagger, a fall,
/// a parry opening, a push, a lunge and a guard belong to the whole person. Whoever draws and hears them reads it and never writes.
/// Whatever moves them writes how they carry themselves.
/// </summary>
/// <remarks>
/// For whoever is here in a <see cref="Roster"/>, <see cref="Strikes"/> begins their blows and passes the time. A game without one calls
/// <see cref="Begin(in BlowTimes)"/> and <see cref="Step(float)"/> itself. Doing both for one person is an error, and says so at once.
/// </remarks>
public sealed class Doing
{
    internal enum Phase { None, Back, Hold, Strike, Keep, Recovery }
    private enum ActorPhase { None, Flinch, Stagger, Down }

    /// <summary>As near to a moment as counts for being there, in seconds.</summary>
    private const float Tiny = 1e-6f;

    /// <summary>Longer than anything here lasts, in seconds.</summary>
    internal const float Long = 1000;

    internal sealed class HandLane(Hands slot)
    {
        internal Hands Slot { get; } = slot;
        internal Hands Takes { get; set; } = slot == Hands.Right ? Hands.Both : slot;

        internal Phase Phase;
        internal BlowTimes Times;
        internal float Before, Into, Start, Opens, Committed, Kept;
        internal bool Commits, Ended, Hits;
        internal uint Changes;

        internal Attack? Making;
        internal Held? InHand, InMaking;
        internal Upheld? Up;
        internal bool HasLetGo;

        internal ActorId? At;
        internal Vector3 Aim;
        internal bool IsAimed, Loosed, IsOver, IsRelease;
        internal Spot? Spot;
        internal Spared? Settled = Spared.No;
        internal float AimedOn, Longer;

        internal List<ActorId> Struck { get; } = [];
        internal List<ulong> Broken { get; } = [];
        internal Nearly? Nearly;

        internal bool IsActive => Phase != Phase.None;
        internal bool IsUnderWay => Phase is Phase.Back or Phase.Hold or Phase.Strike;
        internal bool IsCasting => IsUnderWay || Phase == Phase.Keep;
        internal bool HasCommitted => IsUnderWay && Commits;
        internal bool HadCommitted => Commits;
        internal float IntoTotal => Before + Into;
        internal float Lasted => Into - Start;

        internal DoingIs Is => Phase switch
        {
            Phase.Back or Phase.Hold => Commits ? DoingIs.Committed : DoingIs.Warning,
            Phase.Strike => DoingIs.Strike,
            Phase.Keep => DoingIs.Keeping,
            Phase.Recovery => DoingIs.Recovery,
            _ => DoingIs.Free,
        };

        internal float Ends => Phase switch
        {
            Phase.Back => Times.Back,
            Phase.Hold => Times.Holds,
            Phase.Strike => Times.Strike,
            Phase.Keep => Making?.Cast?.Keeps?.Longest ?? 0,
            Phase.Recovery => MathF.Max(Opens, Times.Recovery),
            _ => float.PositiveInfinity,
        };

        internal float Over => Is switch
        {
            DoingIs.Free => 0,
            DoingIs.Warning => Share(IntoTotal, Times.CommitsAt),
            DoingIs.Committed => Share(IntoTotal - Committed, Times.Back + Times.Holds - Committed),
            _ => Share(Lasted, Ends),
        };

        internal float Until => MathF.Min(
            MathF.Max(0, Ends - Lasted),
            IsUnderWay && !Commits && Times.CommitsAt - IntoTotal is > Tiny and float left ? left : float.PositiveInfinity);

        internal float IntoStrike => Hits ? 1 : Phase == Phase.Strike ? Over : 0;

        internal float Whole => Making is not Attack attack ? 0
            : attack.Lunge is null ? MathF.Max(attack.Whole, attack.WindUp + attack.Lasts + Opens) + Kept
            : Times.HitsAt + MathF.Max(Times.Recovery, Opens);

        internal bool HasDeed(ulong deed) => deed > 0 && (Making?.Deed == deed || InHand?.Attack.Deed == deed);

        internal void AimsOn(float seconds)
        {
            Into -= seconds;
            AimedOn += seconds;
        }

        internal void Settles(ref uint nextChange)
        {
            (Commits, Committed) = (true, IntoTotal);
            if (Phase != Phase.Strike) Changes = ++nextChange;
        }

        internal void Turns(Phase to, float at, ref uint nextChange)
        {
            (Phase, Start) = (to, at);
            Changes = ++nextChange;
        }

        internal void Enter(Phase to, ref uint nextChange)
        {
            (Phase, Before, Into, Start, Opens, Commits, Ended, Hits, Making, At) = (to, 0, 0, 0, 0, false, false, false, null, null);
            (InMaking, Spot, IsRelease, Up, HasLetGo, Kept) = (null, null, false, null, false, 0);
            Changes = ++nextChange;
        }

        internal void Keeps(Upheld up) => Up = up;

        internal void LeavesOff(ref uint nextChange)
        {
            Kept = Up?.For ?? 0;
            Up = null;
            if (Phase == Phase.Keep) Turns(Phase.Recovery, Making!.WindUp + Kept, ref nextChange);
        }

        internal bool LosesReady()
        {
            bool had = InHand is not null;
            InHand = null;
            return had;
        }

        internal HandState AsState(Held? ready = null)
        {
            Held? held = ready ?? InHand;
            return new(Is, Making, held?.Attack, held?.For ?? 0, IntoTotal, Lasted, Over, Until, Changes, Phase == Phase.Hold, Opens > 0, IsRelease, Spot, At);
        }

        internal (float Before, float Into, float Start, float Opens, float Committed, bool Commits, float Kept) Parts => (Before, Into, Start, Opens, Committed, Commits, Kept);
    }

    private readonly HandLane primary = new(Hands.Right);
    private HandLane? left, none;

    private ActorPhase actorPhase;
    private float actorInto, actorStart, actorLasts;
    private bool actorEnded;
    private uint nextChange, actorChanges;

    private Lunging? lunging;
    private Hands lungeSlot = Hands.Right;
    private Line? line;

    private bool byHand;
    private GuardIs guards;

    private Vector3 pushing, goes;
    private float pushLeft, pushTakes, sinceFlinch = Long;

    // For how long they have been down by a save, until it is known whose they are.
    private float? fallen;

    /// <summary>How they hold themselves when they aren't striking.</summary>
    public Stance Rest { get; set; }

    /// <summary>Which hands their guard occupies. Default is <see cref="Hands.Both"/>. Starting an attack drops the guard only when its hands overlap this, and raising a guard cuts recovery or cancels a give-way blow only in these hands.</summary>
    public Hands GuardTakes { get; set; } = Hands.Both;

    public Stance Now => !IsFallen && actorPhase == ActorPhase.None && IsActing ? Stance.Striking : Rest;

    /// <summary>Whether any hand (or no-hand lane) is currently at a blow, cast, kept-up spell or recovery.</summary>
    public bool IsActing => !IsFallen && (primary.IsActive || (left?.IsActive ?? false) || (none?.IsActive ?? false));

    /// <summary>Which hands are unavailable to begin a new deed right now.</summary>
    public Hands BusyHands
    {
        get
        {
            if (IsFallen || actorPhase != ActorPhase.None || IsOpen) return Hands.Both;
            Hands busy = Hands.None;
            if (primary.IsActive) busy |= primary.Takes;
            if (primary.InHand is { Attack.Cast.HandsFree: false } pr) busy |= pr.Attack.Hands;
            if (left is { IsActive: true }) busy |= Hands.Left;
            if (left?.InHand is { Attack.Cast.HandsFree: false }) busy |= Hands.Left;
            return busy;
        }
    }

    /// <summary>Whether every hand in <paramref name="hands"/> (or the no-hand lane for <see cref="Hands.None"/>) is free to begin a new deed.</summary>
    public bool IsFree(Hands hands)
    {
        if (IsFallen || actorPhase != ActorPhase.None || IsOpen) return false;
        if (hands == Hands.None) return none is not { IsActive: true } && none?.InHand is not { Attack.Cast.HandsFree: false };
        return (BusyHands & hands) == 0;
    }

    /// <summary>What one hand (or no-hand lane) is doing right now. A <see cref="Hands.Both"/> deed reports on both <see cref="Hands.Right"/> and <see cref="Hands.Left"/>.</summary>
    public HandState Of(Hands hand)
    {
        if (IsFallen) return new(DoingIs.Down, null, null, 0, actorInto, actorInto - actorStart, 1, float.PositiveInfinity, actorChanges, false, false, false, null, null);
        if (hand == Hands.Right) return StateOf(primary, primary.InHand, Hands.Right);
        if (hand == Hands.Left)
        {
            if (primary.IsActive && primary.Takes == Hands.Both) return primary.AsState(left?.InHand ?? primary.InHand);
            Held? ready = left?.InHand ?? (primary.InHand is { Attack.Hands: Hands.Both } bothReady ? bothReady : null);
            return StateOf(left, ready, Hands.Left);
        }
        if (hand == Hands.None) return StateOf(none, none?.InHand, Hands.None);
        // Hands.Both
        if (primary.IsActive) return primary.AsState();
        if (left is { IsActive: true }) return left.AsState();
        return StateOf(primary, primary.InHand ?? left?.InHand, Hands.Both);
    }

    private HandState StateOf(HandLane? lane, Held? ready, Hands mask)
    {
        if (lane is { IsActive: true }) return lane.AsState(ready);
        if (actorPhase != ActorPhase.None)
        {
            DoingIs is_ = ActorIs;
            float lasted = actorInto - actorStart;
            return new(is_, null, ready?.Attack, ready?.For ?? 0, actorInto, lasted, Share(lasted, actorLasts), MathF.Max(0, actorLasts - lasted), actorChanges, false, false, false, null, null);
        }
        if (mask != Hands.None && (GuardTakes & mask) != 0 && Guard is { Does: not GuardIs.Down } guard)
        {
            float lasted = actorInto - actorStart;
            float over = guard.Does == GuardIs.Falling ? 1 - guard.Height : guard.Height;
            return new(DoingIs.Guard, null, ready?.Attack, ready?.For ?? 0, actorInto, lasted, over, float.PositiveInfinity, actorChanges, false, false, false, null, null);
        }
        uint changes = lane is null ? actorChanges : lane.Slot == Hands.Right ? actorChanges : lane.Changes;
        return new(DoingIs.Free, null, ready?.Attack, ready?.For ?? 0, actorInto, actorInto - actorStart, 0, float.PositiveInfinity, changes, false, false, false, null, null);
    }

    /// <summary>The single lane that all handless properties on <see cref="Doing"/> speak of right now, or null for an actor-level state (free, guard, flinch, stagger, down).</summary>
    private HandLane? ShownLane => IsFallen || actorPhase != ActorPhase.None ? null
        : primary.IsActive ? primary
        : left is { IsActive: true } ? left
        : none is { IsActive: true } ? none
        : null;

    private DoingIs ActorIs => IsFallen ? DoingIs.Down : actorPhase switch
    {
        ActorPhase.Flinch => DoingIs.Flinch,
        ActorPhase.Stagger => DoingIs.Stagger,
        ActorPhase.Down => DoingIs.Down,
        _ => Guard is { Does: not GuardIs.Down } ? DoingIs.Guard : DoingIs.Free,
    };

    private float ActorEnds => actorPhase != ActorPhase.None ? actorLasts : float.PositiveInfinity;
    private float ActorLasted => actorInto - actorStart;
    internal float ActorUntil => IsFallen || actorPhase == ActorPhase.None ? float.PositiveInfinity : MathF.Max(0, actorLasts - ActorLasted);

    public DoingIs Is => ShownLane is HandLane lane ? lane.Is : ActorIs;

    /// <summary>Goes up with each new thing this lane (or actor state) does, so that the same one twice is drawn twice. Does not tick for the other hand.</summary>
    public uint Changes => ShownLane is HandLane lane ? lane.Changes : actorChanges;

    /// <summary>How much of it is over, from 0 to 1. What has no end of its own is at 0 while they are free, and at 1 while they are down.</summary>
    public float Over => ShownLane is HandLane lane ? lane.Over : ActorIs switch
    {
        DoingIs.Free => 0,
        DoingIs.Guard => Guard!.Does == GuardIs.Falling ? 1 - Guard.Height : Guard.Height,
        DoingIs.Down when IsFallen => 1,
        _ => Share(ActorLasted, ActorEnds),
    };

    /// <summary>How long they have been at what <see cref="Is"/> says, in seconds. A warning goes on when they commit themselves. Whoever was down already when they came has lain there for 1000.</summary>
    public float Lasted => ShownLane is HandLane lane ? lane.Lasted : ActorLasted;

    /// <summary>
    /// How long until something about it changes by itself, in seconds: they commit themselves, or it is at its end. A game that cuts its time there works
    /// everything out at exactly its moment. A guard has moments of its own (<see cref="Guard.Until"/>).
    /// </summary>
    public float Until => ShownLane is HandLane lane ? lane.Until : ActorUntil;

    /// <summary>Whether a blow is under way on the shown lane that hasn't come to its hit point.</summary>
    public bool IsUnderWay => ShownLane is { IsUnderWay: true };

    /// <summary>
    /// How far into the strike the weapon is, from 0 to 1. It is exactly 1 in the step that has the hit point, until <see cref="Next()"/>. That is what
    /// <see cref="Lunge.Near"/> wants to know.
    /// </summary>
    public float IntoStrike => ShownLane is HandLane lane ? lane.IntoStrike : 0;

    /// <summary>Whether they have committed themselves in the blow that is under way on the shown lane.</summary>
    internal bool HasCommitted => ShownLane is { HasCommitted: true };

    /// <summary>Whether they had committed themselves in what they are at, also in the very step in which it leaves the hand and is under way no longer.</summary>
    internal bool HadCommitted => ShownLane is { HadCommitted: true };

    /// <summary>The times of the blow on the shown lane.</summary>
    internal BlowTimes Times => ShownLane is HandLane lane ? lane.Times : primary.Times;

    /// <summary>Whether their arm is back and waits there.</summary>
    public bool IsHeld => ShownLane is { Phase: Phase.Hold };

    /// <summary>Whether they can do nothing new after a blow because their weapon was turned aside. An opening after a parry holds both hands.</summary>
    public bool IsOpen => !IsFallen && (primary.Opens > 0 || (left?.Opens ?? 0) > 0 || (none?.Opens ?? 0) > 0);

    /// <summary>Whether a push still moves them.</summary>
    public bool IsPushed => pushLeft > 0;

    /// <summary>Their guard, if they have one. A blow in <see cref="GuardTakes"/>, a flinch, a stagger or a fall takes their arms from it.</summary>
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
    public bool IsComing => !IsFallen && LungeLane is { IsUnderWay: true, Making.Lunge: not null };

    /// <summary>How high a leap has them now, in metres. It is where they are drawn, and their feet stay on the ground.</summary>
    public float Rise => lunging?.Rise ?? 0;

    /// <summary>The attack they are making on the shown lane, or null. A game that passes the time itself knows its own blows, and has none here.</summary>
    public Attack? Attack => ShownLane?.Making;

    private Held? ShownReady => IsFallen ? null : ShownLane switch
    {
        HandLane lane when lane.Slot == Hands.Left => lane.InHand ?? (primary.InHand is { Attack.Hands: Hands.Both } both ? both : null),
        HandLane lane => lane.InHand,
        _ => primary.InHand ?? left?.InHand ?? none?.InHand,
    };

    /// <summary>
    /// What they hold ready on the shown lane (or in any hand when free), or null. It lies beside whatever else they are at: one can walk about with it, and with free hands
    /// (<see cref="Cast.HandsFree"/>) strike. A stagger and a fall take it from them.
    /// </summary>
    public Attack? Ready => ShownReady?.Attack;

    /// <summary>For how long they have held it ready, in seconds.</summary>
    public float ReadyFor => ShownReady?.For ?? 0;

    /// <summary>Whether what they are at is the short rest of a cast that they held ready, and not one from its beginning.</summary>
    public bool IsRelease => ShownLane?.IsRelease ?? false;

    /// <summary>Where on the ground what they cast goes, once that is settled, or null. It is for whoever draws the warning.</summary>
    public Spot? Spot => ShownLane?.Spot;

    /// <summary>Whether they can run and jump. While any hand casts something that slows them, or keeps it up, they can only walk (<see cref="Cast.Slows"/>), and whoever moves them asks this.</summary>
    public bool MayRun => !IsFallen && !Slows(primary) && !Slows(left) && !Slows(none);

    private static bool Slows(HandLane? lane) => lane is { IsCasting: true, Making.Cast.Slows: true };

    /// <summary>How long they have been at it, in seconds: at their blow since it began, and at anything else as <see cref="Lasted"/> says.</summary>
    public float Into => ShownLane is HandLane lane ? lane.IntoTotal : actorInto;

    /// <summary>Whom it was meant for, if anyone in particular.</summary>
    public ActorId? At => ShownLane?.At;

    /// <summary>Goes up with every attack begun, so that one begun again is drawn again.</summary>
    public uint Count { get; private set; }

    /// <summary>Goes up with every harm that costs them health. It ends whatever takes them time.</summary>
    public uint Hurts { get; internal set; }

    /// <summary>How much longer than usual the arm stays back in the blow or shot that is under way, in seconds, because whoever it is meant for can't see it. A game takes it off the time until the next one, so that no fewer fall.</summary>
    public float Longer => ShownLane?.Longer ?? primary.Longer;

    /// <summary>How long after the beginning of the shown lane's attack they are free again.</summary>
    internal float Whole => ShownLane is HandLane lane ? lane.Whole : 0;

    /// <summary>The step in which Strikes last had them, or null if it never has. Whoever was left out of one has slept.</summary>
    internal ulong? Seen { get; private set; }

    /// <summary>Whether they are at something that has to end before they can do something unrelated (such as using an item or walking when followed).</summary>
    internal bool IsBusy => IsFallen || actorPhase != ActorPhase.None || IsActing;
    private bool IsFallen => line is { Fate: not Fate.Alive };

    internal HandLane Primary => primary;
    internal HandLane? LeftLane => left;
    internal HandLane? NoneLane => none;

    internal int ActiveLanes => (primary.IsActive ? 1 : 0) + (left is { IsActive: true } ? 1 : 0) + (none is { IsActive: true } ? 1 : 0);

    internal int PendingReleases => (primary.InHand is { LetsGo: true } ? 1 : 0) + (left?.InHand is { LetsGo: true } ? 1 : 0) + (none?.InHand is { LetsGo: true } ? 1 : 0);

    internal bool HasOverlap => ActiveLanes > 1 || (ActiveLanes > 0 && PendingReleases > 0) || PendingReleases > 1;

    internal HandLane LaneFor(Hands hands) => hands switch
    {
        Hands.Left => left ??= new(Hands.Left),
        Hands.None => none ??= new(Hands.None),
        _ => primary,
    };

    internal HandLane? ExistingLaneFor(Hands hands) => hands switch
    {
        Hands.Left => left,
        Hands.None => none,
        _ => primary,
    };

    private HandLane LungeLane => ExistingLaneFor(lungeSlot) ?? primary;
    internal bool OwnsLunge(HandLane lane) => lunging is { Lunge: not null } && lungeSlot == lane.Slot;

    internal float LungeUntil(float piece, float inStrike)
    {
        HandLane? lane = lunging is { Lunge: not null } ? LungeLane : ShownLane;
        if (lane is null) return ActorUntil;
        return MathF.Min(lane.Until, !lane.IsUnderWay ? float.PositiveInfinity : lane.Is == DoingIs.Strike ? inStrike : piece);
    }

    internal float LaneLungeUntil(HandLane lane, float piece, float inStrike) =>
        MathF.Min(lane.Until, !lane.IsUnderWay ? float.PositiveInfinity : lane.Is == DoingIs.Strike ? inStrike : piece);

    internal bool LungeGoesParts(out BlowTimes times, out float into, out bool hasCommitted)
    {
        HandLane lane = lunging is { Lunge: not null } ? LungeLane : primary;
        if (IsFallen || !lane.IsUnderWay)
        {
            (times, into, hasCommitted) = (default, 0, false);
            return false;
        }
        (times, into, hasCommitted) = (lane.Times, lane.IntoTotal, lane.HasCommitted);
        return true;
    }

    internal bool IsFreeToRelease(HandLane lane, Hands hands)
    {
        if (IsFallen || actorPhase != ActorPhase.None || IsOpen) return false;
        if (lane.IsActive) return false;
        if (hands == Hands.None) return true;
        if (primary != lane && primary.IsActive && (primary.Takes & hands) != 0) return false;
        if (primary != lane && primary.InHand is { Attack.Cast.HandsFree: false } pr && (pr.Attack.Hands & hands) != 0) return false;
        if (left is not null && left != lane && left.IsActive && (Hands.Left & hands) != 0) return false;
        if (left is not null && left != lane && left.InHand is { Attack.Cast.HandsFree: false } && (Hands.Left & hands) != 0) return false;
        return true;
    }

    /// <summary>What a save keeps of it. Setting it goes on from there.</summary>
    public DoingState State
    {
        get
        {
            if (!IsDriven && !IsFallen && actorPhase == ActorPhase.None && (primary.IsActive || (left?.IsActive ?? false) || (none?.IsActive ?? false)))
            {
                BlowState? SaveLane(HandLane? lane) => lane is { IsActive: true }
                    ? new(lane.Times, lane.Before, lane.Commits ? lane.Committed : 0, lane.Commits, lane.Ended, lane.Hits, lane.Opens, lane.Phase == Phase.Hold, lane.Is, lane.Into, lane.Takes)
                    : null;
                return new()
                {
                    Is = primary.IsActive ? primary.Is : DoingIs.Free,
                    Into = primary.IsActive ? primary.Into : actorInto,
                    Lasts = primary.IsActive ? primary.Ends : 0,
                    IsOpen = primary.Opens > 0,
                    Push = pushLeft > 0 ? pushing * (pushLeft / pushTakes) : default,
                    PushLasts = pushLeft,
                    PushWhole = pushLeft > 0 ? pushing : default,
                    PushTakes = pushLeft > 0 ? pushTakes : 0,
                    Goes = goes,
                    SinceFlinch = sinceFlinch,
                    Count = Count,
                    Rise = Rise,
                    Longer = Longer,
                    Blow = SaveLane(primary),
                    Left = SaveLane(left),
                    None = SaveLane(none),
                };
            }
            if (!IsFallen && actorPhase != ActorPhase.None)
                return new()
                {
                    Is = ActorIs, Into = ActorLasted, Lasts = actorLasts, IsOpen = false,
                    Push = pushLeft > 0 ? pushing * (pushLeft / pushTakes) : default, PushLasts = pushLeft,
                    PushWhole = pushLeft > 0 ? pushing : default, PushTakes = pushLeft > 0 ? pushTakes : 0, Goes = goes, SinceFlinch = sinceFlinch,
                    Count = Count, Rise = Rise, Longer = Longer,
                };
            bool keeps = !IsFallen && primary.Phase == Phase.Recovery;
            return new()
            {
                Is = keeps ? DoingIs.Recovery : DoingIs.Free,
                Into = keeps ? primary.Lasted : !IsFallen && !IsActing ? ActorLasted : 0,
                Lasts = keeps ? primary.Ends : 0,
                IsOpen = keeps && primary.Opens > 0,
                Push = pushLeft > 0 ? pushing * (pushLeft / pushTakes) : default,
                PushLasts = pushLeft,
                PushWhole = pushLeft > 0 ? pushing : default,
                PushTakes = pushLeft > 0 ? pushTakes : 0,
                Fallen = IsFallen ? ActorLasted : null,
                Goes = goes,
                SinceFlinch = sinceFlinch,
                Count = Count,
                Rise = Rise,
                Longer = Longer,
            };
        }
        set
        {
            ClearAllLanes(keepsArms: true);
            actorPhase = ActorPhase.None;
            actorEnded = false;
            (actorInto, actorStart, actorLasts) = (0, 0, 0);
            if (value.Blow is BlowState blow)
            {
                RestoreBlow(primary, blow, blow.Is == DoingIs.Free ? value.Is : blow.Is, blow.Is == DoingIs.Free ? value.Into : blow.Into);
            }
            else if (value.Is is DoingIs.Flinch or DoingIs.Stagger || value.Is == DoingIs.Down && line is null)
            {
                actorPhase = value.Is switch { DoingIs.Flinch => ActorPhase.Flinch, DoingIs.Stagger => ActorPhase.Stagger, _ => ActorPhase.Down };
                (actorInto, actorStart, actorLasts) = (value.Into, 0, value.Lasts);
                // Its end has been told already, and isn't told again.
                actorEnded = ActorLasted >= actorLasts - Tiny;
                actorChanges = ++nextChange;
            }
            else if (value.Is == DoingIs.Recovery)
            {
                primary.Enter(Phase.Recovery, ref nextChange);
                primary.Takes = Hands.Both;
                (primary.Into, primary.Times, primary.Opens) = (value.Into, new(0, 0, value.Lasts), value.IsOpen ? value.Lasts : 0);
            }
            else
            {
                actorInto = value.Into;
                actorChanges = ++nextChange;
            }
            if (value.Left is BlowState leftBlow) RestoreBlow(LaneFor(Hands.Left), leftBlow, leftBlow.Is, leftBlow.Into);
            if (value.None is BlowState noneBlow) RestoreBlow(LaneFor(Hands.None), noneBlow, noneBlow.Is, noneBlow.Into);
            bool whole = value.PushTakes > 0;
            fallen = value.Fallen;
            if (IsFallen && fallen is float down) actorInto = down;
            (pushing, pushLeft, pushTakes, sinceFlinch, goes, Count, primary.Longer, Seen) = (whole ? value.PushWhole : value.Push, value.PushLasts, whole ? value.PushTakes : value.PushLasts, value.SinceFlinch, value.Goes, value.Count, value.Longer, null);
            LosesAllReady();
            if (value.Rise > 0) Lunging.RestoreRise(value.Rise);
            else lunging?.Stops();
            guards = !IsActing && actorPhase == ActorPhase.None && !IsFallen && Guard is Guard guard ? guard.Does : GuardIs.Down;
        }
    }

    private void RestoreBlow(HandLane lane, in BlowState blow, DoingIs is_, float into_)
    {
        Phase restored = is_ switch
        {
            DoingIs.Warning or DoingIs.Committed => blow.IsHeld ? Phase.Hold : Phase.Back,
            DoingIs.Strike => Phase.Strike,
            DoingIs.Recovery => Phase.Recovery,
            _ => Phase.None,
        };
        lane.Enter(restored, ref nextChange);
        if (restored == Phase.None) return;
        lane.Takes = lane.Slot == Hands.Right ? (blow.Hands is Hands.Right or Hands.Both ? blow.Hands : Hands.Both) : lane.Slot;
        (lane.Times, lane.Before, lane.Into, lane.Start, lane.Opens, lane.Committed, lane.Commits, lane.Ended, lane.Hits) =
            (blow.Times, blow.Before, into_, 0, blow.Opens, blow.Committed, blow.Commits, blow.Ended, blow.Hits);
    }

    private static float Share(float into, float whole) => whole > 0 ? Math.Clamp(into / whole, 0, 1) : 1;

    // For a game that passes the time itself.

    /// <summary>A blow begins using both hands. It takes the place of whatever they were at, and their arms from their guard.</summary>
    public void Begin(in BlowTimes blow) => Begin(blow, Hands.Both);

    /// <summary>A blow begins using the given hand or hands. It drops their guard if its hands overlap <see cref="GuardTakes"/>.</summary>
    public void Begin(in BlowTimes blow, Hands hands)
    {
        ByHand();
        ValidateHands(hands);
        if (hands == Hands.Both && left is { IsActive: true }) ClearLane(left, keepsArms: true);
        if (hands == Hands.Left && primary is { IsActive: true, Takes: Hands.Both }) ClearLane(primary, keepsArms: true);
        BeginLane(LaneFor(hands), hands, blow, null);
    }

    /// <summary>
    /// Time passes across every active hand and shared actor state once, no further than to the earliest moment at which something happens.
    /// While some is <see cref="DoingStep.Left"/>, call it again. So a long step comes to the same as many short ones.
    /// </summary>
    public DoingStep Step(float seconds)
    {
        ByHand();
        NextAll();
        Notices();
        float leftTime = actorPhase != ActorPhase.None ? ActorUntil : float.PositiveInfinity;
        if (primary.IsActive) leftTime = MathF.Min(leftTime, primary.Until);
        if (left is { IsActive: true }) leftTime = MathF.Min(leftTime, left.Until);
        if (none is { IsActive: true }) leftTime = MathF.Min(leftTime, none.Until);
        float piece = seconds <= leftTime + Tiny ? seconds : leftTime;
        PassesActor(piece, adds: false);
        bool commits = false, hits = false, ends = false;
        Hands committedHands = Hands.None, hitHands = Hands.None, endedHands = Hands.None;
        if (actorPhase != ActorPhase.None)
        {
            actorInto += piece;
            actorEnded = !IsFallen && ActorLasted >= actorLasts - Tiny;
            ends |= actorEnded;
        }
        else if (!IsActing)
        {
            actorInto += piece;
            return new(false, false, false, seconds - piece);
        }
        StepActive(primary, piece, ref commits, ref hits, ref ends, ref committedHands, ref hitHands, ref endedHands);
        if (left is not null) StepActive(left, piece, ref commits, ref hits, ref ends, ref committedHands, ref hitHands, ref endedHands);
        if (none is not null) StepActive(none, piece, ref commits, ref hits, ref ends, ref committedHands, ref hitHands, ref endedHands);
        return new(commits, hits, ends, seconds - piece) { CommittedHands = committedHands, HitHands = hitHands, EndedHands = endedHands };
    }

    /// <summary>
    /// Steps a specific hand (or all active hands together when <paramref name="hand"/> is <see cref="Hands.Both"/>) when a game without a roster drives hands itself.
    /// Stepping an unused hand leaves any other active hand untouched. To advance overlapping hands with shared push and flinch state stepped once, call
    /// <see cref="Step(float)"/> or pass <see cref="Hands.Both"/>.
    /// </summary>
    public DoingStep Step(float seconds, Hands hand)
    {
        ByHand();
        ValidateHands(hand);
        if (hand == Hands.Both) return Step(seconds);
        HandLane? lane = ResolveLane(hand);
        if (actorEnded) ExitActorPhase();
        if (lane is { Ended: true }) NextLane(lane);
        Notices();
        if (lane is null || !lane.IsActive)
        {
            if (actorPhase != ActorPhase.None)
            {
                float actorLeft = ActorUntil;
                float actorPiece = seconds <= actorLeft + Tiny ? seconds : actorLeft;
                PassesActor(actorPiece, adds: false);
                actorInto += actorPiece;
                actorEnded = !IsFallen && ActorLasted >= actorLasts - Tiny;
                return new(false, false, actorEnded, seconds - actorPiece);
            }
            if (!IsActing)
            {
                PassesActor(seconds, adds: false);
                actorInto += seconds;
            }
            return new(false, false, false, 0);
        }
        float leftTime = actorPhase != ActorPhase.None ? MathF.Min(ActorUntil, lane.Until) : lane.Until;
        float piece = seconds <= leftTime + Tiny ? seconds : leftTime;
        PassesActor(piece, adds: false);
        bool commits = false, hits = false, ends = false;
        Hands committedHands = Hands.None, hitHands = Hands.None, endedHands = Hands.None;
        if (actorPhase != ActorPhase.None)
        {
            actorInto += piece;
            actorEnded = !IsFallen && ActorLasted >= actorLasts - Tiny;
            ends |= actorEnded;
        }
        StepActive(lane, piece, ref commits, ref hits, ref ends, ref committedHands, ref hitHands, ref endedHands);
        return new(commits, hits, ends, seconds - piece) { CommittedHands = committedHands, HitHands = hitHands, EndedHands = endedHands };
    }

    private HandLane? ResolveLane(Hands hand) => hand switch
    {
        Hands.Left => primary is { IsActive: true, Takes: Hands.Both } ? primary : left,
        Hands.None => none,
        _ => primary,
    };

    private void StepActive(HandLane lane, float piece, ref bool commits, ref bool hits, ref bool ends, ref Hands committedHands, ref Hands hitHands, ref Hands endedHands)
    {
        if (!lane.IsActive) return;
        DoingStep step = StepLane(lane, piece);
        if (step.Commits) { commits = true; committedHands |= lane.Takes; }
        if (step.Hits) { hits = true; hitHands |= lane.Takes; }
        if (step.Ends) { ends = true; endedHands |= lane.Takes; }
    }

    private DoingStep StepLane(HandLane lane, float piece)
    {
        lane.Into += piece;
        bool now = lane.IsUnderWay && !lane.Commits && (double)lane.IntoTotal >= lane.Times.CommitsAt - 1e-6;
        if (now) lane.Settles(ref nextChange);
        lane.Ended = lane.Lasted >= lane.Ends - Tiny;
        lane.Hits = lane.Ended && lane.Phase switch
        {
            Phase.Back => lane.Times.Holds <= 0 && lane.Times.Strike <= 0,
            Phase.Hold => lane.Times.Strike <= 0,
            var other => other == Phase.Strike,
        };
        return new(now, lane.Hits, lane.Ended, 0);
    }

    /// <summary>
    /// Goes on to what comes next across any ended hand or actor state. The next step does that too. A game calls it when it has read what it wants of that
    /// moment, and wants the next thing to begin now.
    /// </summary>
    public void Next() => NextAll();

    /// <summary>Advances the given hand (or all ended hands when <paramref name="hand"/> is <see cref="Hands.Both"/>) to its next part if its current part has ended.</summary>
    public void Next(Hands hand)
    {
        ValidateHands(hand);
        if (hand == Hands.Both)
        {
            NextAll();
            return;
        }
        if (actorEnded) ExitActorPhase();
        if (ResolveLane(hand) is { Ended: true } lane) NextLane(lane);
    }

    private void NextAll()
    {
        if (actorEnded) ExitActorPhase();
        if (primary.Ended) NextLane(primary);
        if (left is { Ended: true }) NextLane(left);
        if (none is { Ended: true }) NextLane(none);
    }

    internal void Next(HandLane lane)
    {
        if (actorEnded) ExitActorPhase();
        NextLane(lane);
    }

    private void NextLane(HandLane lane)
    {
        if (!lane.Ended) return;
        float sum = lane.Phase switch { Phase.Back => lane.Times.Back, Phase.Hold => lane.Times.Back + lane.Times.Holds, Phase.Strike => lane.Times.HitsAt, _ => 0 };
        Phase next = lane.Phase switch
        {
            Phase.Back when lane.Times.Holds > 0 => Phase.Hold,
            Phase.Back or Phase.Hold when lane.Times.Strike > 0 => Phase.Strike,
            Phase.Back or Phase.Hold or Phase.Strike => Phase.Recovery,
            _ => Phase.None,
        };
        if (next == Phase.None)
        {
            ClearLane(lane, keepsArms: true);
            return;
        }
        (lane.Phase, lane.Before, lane.Into, lane.Ended, lane.Hits) = (next, sum, 0, false, false);
        // The arm that is back is still the same warning.
        if (next != Phase.Hold) lane.Changes = ++nextChange;
    }

    /// <summary>They don't commit themselves yet, although it was time for it, as somebody who goes on aiming. They are asked again after so many seconds.</summary>
    public void Waits(float seconds) => Waits(seconds, ShownLane ?? primary);

    /// <summary>Delays commitment on the given hand by so many seconds.</summary>
    public void Waits(float seconds, Hands hand)
    {
        HandLane? lane = hand == Hands.Left && primary is { IsActive: true, Takes: Hands.Both } ? primary : ExistingLaneFor(hand);
        if (lane is not null) Waits(seconds, lane);
    }

    private static void Waits(float seconds, HandLane lane)
    {
        if (!lane.Commits) return;
        lane.Commits = false;
        lane.Into -= seconds;
    }

    /// <summary>
    /// The step of their guard, for a game that passes the time itself. It is <see cref="Guard.Step"/>, and what they are doing knows of it at once: a guard that
    /// rises ends their own blow and the rest of one in <see cref="GuardTakes"/>, and none rises while they flinch, stagger or lie.
    /// </summary>
    public GuardStep Guards(float seconds, in GuardNow now)
    {
        if (Guard is not Guard guard) return default;
        GuardStep step = guard.Step(seconds, IsFallen || actorPhase != ActorPhase.None ? now with { Hands = GuardHands.Taken } : now);
        if (step.Rose) Stops(GuardTakes);
        Notices();
        return step;
    }

    // For everybody.

    /// <summary>They give their blow up, or what is left after one, in all hands, and are free.</summary>
    public void Stops() => ClearAllLanes(keepsArms: true);

    /// <summary>They give up any blow or recovery overlapping <paramref name="hands"/>.</summary>
    public void Stops(Hands hands)
    {
        if (hands == Hands.None)
        {
            if (none is { IsActive: true }) ClearLane(none, keepsArms: true);
            return;
        }
        if (primary.IsActive && (primary.Takes & hands) != 0) ClearLane(primary, keepsArms: true);
        if (left is { IsActive: true } && (Hands.Left & hands) != 0) ClearLane(left, keepsArms: true);
    }

    /// <summary>Their weapon was turned aside: from the hit point on they can neither strike nor guard for so long, in either hand. Whoever is at no blow is open from now on.</summary>
    public void Opens(float seconds)
    {
        if (seconds <= 0 || IsFallen) return;
        // Prefer whichever lane is actively striking if there is a unique one, otherwise primary.
        HandLane target = primary;
        if (primary.Phase != Phase.Strike && left is { Phase: Phase.Strike }) target = left;
        else if (primary.Phase != Phase.Strike && left?.Phase != Phase.Strike && none is { Phase: Phase.Strike }) target = none;
        Opens(seconds, target);
    }

    /// <summary>The weapon in the given hand was turned aside. The opening holds both hands from starting anything new until it is over.</summary>
    public void Opens(float seconds, Hands hand)
    {
        if (seconds <= 0 || IsFallen) return;
        HandLane target = hand == Hands.Left && primary is { IsActive: true, Takes: Hands.Both } ? primary : LaneFor(hand);
        Opens(seconds, target);
    }

    private void Opens(float seconds, HandLane target)
    {
        if (actorPhase != ActorPhase.None) return;
        if (!target.IsActive)
        {
            target.Times = default;
            target.Takes = target.Slot == Hands.Right ? Hands.Both : target.Slot;
            target.Enter(Phase.Recovery, ref nextChange);
            Guard?.Swings();
            guards = GuardIs.Down;
        }
        target.Opens = MathF.Max(target.Opens, seconds);
    }

    /// <summary>What a hit has done to them, as the road has it (<see cref="HitSteps{TOf}"/>). Returns whether they have lost a blow or spell that was under way.</summary>
    public bool Takes<TOf>(in Impact<TOf> hit, in ReelValues reels) => Takes(hit.Does, hit.Moves, reels);

    /// <summary>They flinch, stagger or fall, for whatever reason the game has, and are pushed. Returns whether they have lost a blow or spell that was under way.</summary>
    /// <param name="does">What becomes of them. Whoever is in a ledger falls by their health alone (<see cref="Harm"/>), and here it is an error.</param>
    /// <param name="push">Which way and how far they are pushed, in metres. It takes the place of a push that is still going on.</param>
    /// <param name="reels">How long all of that lasts.</param>
    public bool Takes(HitDoes does, Vector3 push, in ReelValues reels)
    {
        if (push != default) (pushing, pushLeft, pushTakes) = (push, MathF.Max(.001f, reels.Pushed), MathF.Max(.001f, reels.Pushed));
        if (IsFallen || does is HitDoes.Nothing or HitDoes.Jolt) return false;
        if (does == HitDoes.Fall && line is not null) throw new InvalidOperationException("Somebody in a ledger goes down by losing their health. Use Harm.");

        if (does == HitDoes.Flinch)
        {
            // Evaluate each casting/under-way lane by its own rule: a cast with FlinchBreaks == false resists flinch.
            bool anyCasting = primary.IsCasting || (left?.IsCasting ?? false) || (none?.IsCasting ?? false);
            bool primaryBreaks = LaneFlinchBreaks(primary, reels);
            bool leftBreaks = left is not null && LaneFlinchBreaks(left, reels);
            bool noneBreaks = none is not null && LaneFlinchBreaks(none, reels);
            if (anyCasting && !primaryBreaks && !leftBreaks && !noneBreaks) return false;

            bool survives = (primary.IsCasting && !primaryBreaks) || (left is { IsCasting: true } && !leftBreaks) || (none is { IsCasting: true } && !noneBreaks);
            float flinches = MathF.Max(reels.Flinches, actorPhase == ActorPhase.Flinch ? actorLasts - ActorLasted : 0);
            bool loses = false;

            FlinchLane(primary, primaryBreaks, survives, ref flinches, ref loses);
            if (left is not null) FlinchLane(left, leftBreaks, survives, ref flinches, ref loses);
            if (none is not null) FlinchLane(none, noneBreaks, survives, ref flinches, ref loses);

            EnterActorPhase(ActorPhase.Flinch, flinches);
            sinceFlinch = 0;
            return loses;
        }

        // Stagger or Fall ends all lanes and all ready spells.
        bool lostAny = primary.IsCasting || (left?.IsCasting ?? false) || (none?.IsCasting ?? false);
        lostAny |= LosesAllReady();
        ClearAllLanes(keepsArms: true, countChange: false);
        lunging?.Ends();
        EnterActorPhase(does == HitDoes.Stagger ? ActorPhase.Stagger : ActorPhase.Down, does == HitDoes.Stagger ? reels.Staggers : reels.Lies);
        return lostAny;
    }

    private void FlinchLane(HandLane lane, bool breaksCasting, bool anotherCastingSurvives, ref float flinches, ref bool loses)
    {
        if (lane.InHand is { Attack.Cast.FlinchBreaks: true } && lane.LosesReady()) loses = true;
        if (breaksCasting)
        {
            loses = true;
            ClearLane(lane, keepsArms: true, countChange: false);
        }
        else if (lane.Phase == Phase.Recovery && (lane.Opens > 0 || !anotherCastingSurvives))
        {
            // Whoever flinches while they recover (or are open after a parry) isn't free any sooner for it.
            flinches = MathF.Max(flinches, lane.Ends - lane.Lasted);
            ClearLane(lane, keepsArms: true, countChange: false);
        }
    }

    private static bool LaneFlinchBreaks(HandLane lane, in ReelValues reels) =>
        lane.IsCasting && (lane.Making?.Cast is Cast cast ? cast.FlinchBreaks : reels.FlinchStops);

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
    internal bool Flinches(in ReelValues reels)
    {
        if (IsFallen || actorPhase is ActorPhase.Stagger or ActorPhase.Down || sinceFlinch < reels.FlinchesAgain) return false;
        bool anyCasting = primary.IsCasting || (left?.IsCasting ?? false) || (none?.IsCasting ?? false);
        if (!anyCasting) return true;
        return LaneFlinchBreaks(primary, reels)
            || (left is not null && LaneFlinchBreaks(left, reels))
            || (none is not null && LaneFlinchBreaks(none, reels));
    }

    /// <summary>What they were casting on <paramref name="lane"/> is ready, and stays so.</summary>
    internal void GetsReady(HandLane lane, Held held)
    {
        ClearLane(lane, keepsArms: true);
        lane.InHand = held;
    }

    /// <summary>They don't hold anything ready in any hand any more. Returns whether they did.</summary>
    internal bool LosesAllReady()
    {
        bool had = primary.LosesReady();
        if (left is not null) had |= left.LosesReady();
        if (none is not null) had |= none.LosesReady();
        return had;
    }

    // For Strikes, Harm and the roster.

    /// <summary>Whose it is. From then on it is their fate that says whether they are down.</summary>
    internal void Follows(Line of)
    {
        if (line == of) return;
        line = of;
        if (IsFallen) (actorInto, actorStart) = (fallen ?? Long, 0);
        fallen = null;
    }

    /// <summary>They have gone down, or up again. Everything both hands are at is gone with it.</summary>
    internal void FateChanged(Fate was)
    {
        lunging?.Stops();
        LosesAllReady();
        if (was == Fate.Alive || !IsFallen)
        {
            ClearAllLanes(keepsArms: true, countChange: false);
            actorPhase = ActorPhase.None;
            actorEnded = false;
            (actorInto, actorStart, actorLasts) = (0, 0, 0);
            actorChanges = ++nextChange;
            Guard?.Swings();
            guards = GuardIs.Down;
        }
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

    internal HandLane Begin(Attack attack, in BlowTimes times, ActorId? at, Vector3 aim, ulong step)
    {
        ValidateHands(attack.Hands);
        HandLane lane = LaneFor(attack.Hands);
        BeginLane(lane, attack.Hands, times, attack);
        if (attack.Lunge is Lunge lunge)
        {
            lungeSlot = lane.Slot;
            Lunging.Begins(lunge);
        }
        (lane.At, lane.Aim, Seen, lane.Loosed, lane.IsOver, lane.Nearly) = (at, aim, step, false, false, null);
        (lane.Settled, lane.AimedOn, lane.IsAimed, lane.Longer) = (Spared.No, 0, false, 0);
        lane.Struck.Clear();
        lane.Broken.Clear();
        return lane;
    }

    /// <summary>Advances actor-level state (push, flinch cooldown, flinch/stagger/down timer, guard notices, leap descent) once per step piece under Strikes.</summary>
    internal void StepActor(float seconds, ulong step)
    {
        bool again = Seen == step;
        Seen = step;
        Notices();
        PassesActor(seconds, again);
        if (Rise > 0 && !IsComing) Lunging.ComesDown(seconds);
        if (actorPhase != ActorPhase.None)
        {
            actorInto += seconds;
            if (!IsFallen && ActorLasted >= actorLasts - Tiny) ExitActorPhase();
        }
        else if (!IsActing)
        {
            actorInto += seconds;
        }
    }

    /// <summary>
    /// A step of one non-lunge lane under the clock of Strikes. The seconds of an attack are added up from its beginning, and it falls in the first step that ends after its
    /// wind-up.
    /// </summary>
    internal void Go(HandLane lane, float seconds)
    {
        lane.Into += seconds;
        if (lane.Making is not Attack attack)
        {
            if (!IsFallen && lane.Lasted >= lane.Ends - Tiny) ClearLane(lane, keepsArms: true);
            return;
        }
        if (lane.Phase == Phase.Back && lane.Into >= attack.WindUp) lane.Turns(attack.Cast?.Keeps is null ? Phase.Strike : Phase.Keep, attack.WindUp, ref nextChange);
        if (lane.Phase == Phase.Strike && lane.Into >= attack.WindUp + attack.Lasts) lane.Turns(Phase.Recovery, attack.WindUp + attack.Lasts, ref nextChange);
    }

    /// <summary>
    /// A piece of a step of a blow with a <see cref="Lunge"/> on <paramref name="lane"/>, also under the clock of Strikes. That one goes to exactly each of its moments, so that a long step comes to
    /// the same as many short ones.
    /// </summary>
    internal DoingStep GoOn(HandLane lane, float seconds)
    {
        Next(lane);
        float leftTime = lane.Until, piece = seconds <= leftTime + Tiny ? seconds : leftTime;
        DoingStep now = StepLane(lane, piece);
        return now with { Left = seconds - piece };
    }

    internal void Stop(HandLane lane) => ClearLane(lane, keepsArms: true);

    internal void Settles(HandLane lane) => lane.Settles(ref nextChange);

    internal void LeavesOff(HandLane lane) => lane.LeavesOff(ref nextChange);

    /// <summary>Restores an attack under way (or its recovery) on the appropriate lane from a save without disturbing other lanes, push, flinch timer, guard, or ready spells.</summary>
    internal HandLane RestoreAttack(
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
        ValidateHands(attack.Hands);
        HandLane lane = LaneFor(attack.Hands);
        lane.Takes = attack.Hands;
        lane.Phase = is_ switch
        {
            DoingIs.Warning or DoingIs.Committed => isHeld ? Phase.Hold : Phase.Back,
            DoingIs.Strike => Phase.Strike,
            DoingIs.Keeping => Phase.Keep,
            DoingIs.Recovery => Phase.Recovery,
            _ => Phase.None,
        };
        (lane.Times, lane.Before, lane.Into, lane.Start, lane.Opens, lane.Committed, lane.Commits, lane.Ended, lane.Hits) =
            (blowTimes, before_, into_, start_, opens_, committed_, commits_, false, false);
        (lane.Making, lane.At, lane.Aim, lane.IsAimed, lane.Loosed, lane.IsOver, lane.IsRelease, lane.Spot, lane.Settled, lane.AimedOn, lane.Longer, lane.Kept, lane.HasLetGo, lane.InMaking, lane.Up, lane.Nearly, Seen) =
            (attack, at, aim, isAimed, loosed, isOver, isRelease, spot, settled, aimedOn, longer, kept_, hasLetGo, making, up, null, step);
        if (count > Count) Count = count;
        lane.Struck.Clear();
        if (struck is not null) lane.Struck.AddRange(struck);
        lane.Broken.Clear();
        if (broken is not null) lane.Broken.AddRange(broken);
        if (lunge is not null)
        {
            lungeSlot = lane.Slot;
            Lunging.Restore(lunge, attack.Lunge);
        }
        else if (OwnsLunge(lane)) lunging?.Ends();
        if ((attack.Hands & GuardTakes) != 0) guards = GuardIs.Down;
        lane.Changes = ++nextChange;
        return lane;
    }

    /// <summary>Restores a cast held ready on its lane without disturbing whatever else they are doing (such as flinching or acting with the other hand).</summary>
    internal void RestoreReady(Held held, uint count, ulong step)
    {
        ValidateHands(held.Attack.Hands);
        HandLane lane = LaneFor(held.Attack.Hands);
        lane.InHand = held;
        if (count > Count) Count = count;
        Seen = step;
    }

    /// <summary>Marks them as seen in this step after restoring, or clears any stale attacks from before across all lanes.</summary>
    internal void ClearAttack(ulong step)
    {
        if (primary.Making is not null) ClearLane(primary, keepsArms: true);
        if (left?.Making is not null) ClearLane(left, keepsArms: true);
        if (none?.Making is not null) ClearLane(none, keepsArms: true);
        LosesAllReady();
        Seen = step;
    }

    internal bool CanDropDrawn(HandLane lane) =>
        lane.Making is not null && lane.Phase is Phase.Back or Phase.Hold && !lane.Loosed && !lane.IsOver
        && lane.Struck.Count == 0 && lane.Broken.Count == 0 && !(OwnsLunge(lane) && lunging is { Waiting.Count: > 0 });

    /// <summary>Drops a blow, shot, throw or cast on <paramref name="lane"/> that is still drawn back before it has landed or left.</summary>
    internal bool DropsDrawn(HandLane lane)
    {
        if (!CanDropDrawn(lane)) return false;
        ClearLane(lane, keepsArms: true);
        return true;
    }

    /// <summary>
    /// Whatever they were at is lost across all hands, because they have slept. Not even a push or a leap is left of it. What they hold ready
    /// besides is lost only to sleep.
    /// </summary>
    internal void Drops(bool keepsReady = false)
    {
        (pushLeft, goes) = (0, default);
        lunging?.Stops();
        if (!keepsReady) LosesAllReady();
        ClearAllLanes(keepsArms: true);
    }

    /// <summary>Breaks off one lane because its target is gone, leaving the other hand untouched.</summary>
    internal void DropsLane(HandLane lane)
    {
        if (ActiveLanes <= 1) (pushLeft, goes) = (0, default);
        if (OwnsLunge(lane)) lunging?.Stops();
        if (lane.IsActive) ClearLane(lane, keepsArms: true);
    }

    private void BeginLane(HandLane lane, Hands hands, in BlowTimes blow, Attack? attack)
    {
        lane.Takes = hands;
        lane.Enter(Phase.Back, ref nextChange);
        (lane.Times, lane.Making) = (blow, attack);
        Count++;
        if (IsDriven && OwnsLunge(lane) && attack?.Lunge is null) lunging?.Ends();
        if ((hands & GuardTakes) != 0)
        {
            Guard?.Swings();
            guards = GuardIs.Down;
        }
    }

    internal void ClearLane(HandLane lane, bool keepsArms, bool countChange = true)
    {
        bool wasActive = lane.IsActive;
        if (countChange) lane.Enter(Phase.None, ref nextChange);
        else
        {
            (lane.Phase, lane.Before, lane.Into, lane.Start, lane.Opens, lane.Commits, lane.Ended, lane.Hits, lane.Making, lane.At) = (Phase.None, 0, 0, 0, 0, false, false, false, null, null);
            (lane.InMaking, lane.Spot, lane.IsRelease, lane.Up, lane.HasLetGo, lane.Kept) = (null, null, false, null, false, 0);
        }
        if (IsDriven && OwnsLunge(lane)) lunging?.Ends();
        if (!keepsArms && (lane.Takes & GuardTakes) != 0)
        {
            Guard?.Swings();
            guards = GuardIs.Down;
        }
        if (wasActive && countChange && !IsActing && actorPhase == ActorPhase.None)
        {
            actorChanges = lane.Changes;
            (actorInto, actorStart) = (0, 0);
        }
    }

    private void ClearAllLanes(bool keepsArms, bool countChange = true)
    {
        if (primary.IsActive) ClearLane(primary, keepsArms, countChange);
        if (left is { IsActive: true }) ClearLane(left, keepsArms, countChange);
        if (none is { IsActive: true }) ClearLane(none, keepsArms, countChange);
    }

    private void EnterActorPhase(ActorPhase to, float lasts)
    {
        actorPhase = to;
        actorEnded = false;
        (actorInto, actorStart, actorLasts) = (0, 0, lasts);
        actorChanges = ++nextChange;
        Guard?.Swings();
        guards = GuardIs.Down;
    }

    private void ExitActorPhase()
    {
        actorPhase = ActorPhase.None;
        actorEnded = false;
        (actorInto, actorStart, actorLasts) = (0, 0, 0);
        actorChanges = ++nextChange;
    }

    /// <summary>Their guard may have begun to rise, or be down again.</summary>
    private void Notices()
    {
        bool freeForGuard = actorPhase == ActorPhase.None && !IsFallen && (GuardTakes == Hands.None || (BusyHands & GuardTakes) == 0);
        GuardIs now = freeForGuard && Guard is Guard guard ? guard.Does : GuardIs.Down;
        if (now == guards) return;
        if (now == GuardIs.Down || guards == GuardIs.Down) actorChanges = ++nextChange;
        (guards, actorInto, actorStart) = (now, 0, 0);
    }

    /// <param name="seconds">How long.</param>
    /// <param name="adds">Whether it is one more piece of the same step, of which nobody may have asked yet how far a push moves them.</param>
    private void PassesActor(float seconds, bool adds)
    {
        sinceFlinch = MathF.Min(Long, sinceFlinch + seconds);
        if (!adds) goes = default;
        if (pushLeft > 0)
        {
            float part = MathF.Min(seconds, pushLeft);
            goes += pushing * (part / pushTakes);
            pushLeft -= part;
        }
    }

    private static void ValidateHands(Hands hands)
    {
        if ((hands & ~Hands.Both) != 0) throw new ArgumentOutOfRangeException(nameof(hands), hands, "Hands must be None, Right, Left or Both.");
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
