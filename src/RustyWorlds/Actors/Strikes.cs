using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Interaction;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>One way to attack, with the game's numbers, in metres, seconds and radians.</summary>
/// <param name="Name">The game's name for it, such as the weapon and the stroke.</param>
/// <param name="Reach">How far from where it starts it reaches to another's body, or how far a shot flies.</param>
/// <param name="WindUp">How long after it begins the blow falls or the shot leaves.</param>
/// <param name="Recovery">How long after that until they can do anything else.</param>
public sealed record Attack(string Name, float Reach, float WindUp, float Recovery)
{
    /// <summary>
    /// A blow with which somebody comes at another: they turn, commit themselves, come in and strike along a curve. Its times and its reach are the lunge's and are said
    /// nowhere else. Here they are only read, as the blow has them. Against somebody who has to have more time the arm stays back longer.
    /// </summary>
    public Attack(string name, Lunge lunge) : this(name, (lunge ?? throw new ArgumentNullException(nameof(lunge))).Reach, Before(lunge), lunge.Times.Recovery, lunge.Times.Strike) => Lunge = lunge;

    private Attack(string name, float reach, float windUp, float recovery, float lasts) : this(name, reach, windUp, recovery) => Lasts = lasts;

    /// <summary>How they come at whoever it is meant for, or null for a swing across the floor or a shot.</summary>
    public Lunge? Lunge { get; }

    public float Reach { get; init => field = Own(value); } = Reach;
    public float WindUp { get; init => field = Own(value); } = WindUp;
    public float Recovery { get; init => field = Own(value); } = Recovery;

    /// <summary>
    /// How high up the striker's body it starts, as a share of their height. Someone who aims by a mark at their eyes needs a
    /// shot to start there, or it hits the low wall they are looking over.
    /// </summary>
    public float Starts { get; init; } = .5f;

    /// <summary>For how long after the wind-up a swing goes on meeting those it reaches; nothing, it falls at once.</summary>
    public float Lasts { get; init => field = Own(value); }

    /// <summary>How far to either side of where they look a swing goes.</summary>
    public float HalfArc { get; init => field = Own(value); } = MathF.PI / 4;

    /// <summary>How many one swing can strike.</summary>
    public int Most { get; init; } = 1;

    /// <summary>For a shot, how fast it flies; nothing, it is a swing.</summary>
    public float Speed { get; init => field = Own(value); }

    /// <summary>For a shot, how far about its path it touches.</summary>
    public float Girth { get; init; } = .05f;

    /// <summary>
    /// For a shot, how long before it leaves whoever shoots commits themselves, in seconds. Then it is settled whether it may hit somebody under pressure, and nothing
    /// follows them any more. At anybody else it changes nothing.
    /// </summary>
    public float Settles { get; init; } = .4f;

    /// <summary>What it is to a wall or a shut door in its way: a blow, or a spell.</summary>
    public Reaching As { get; init; } = Reaching.Blow;

    /// <summary>
    /// Which way the weapon goes at the hit point, as the striker sees it: to their right, up, and ahead. Whoever is struck is pushed that way. A shot pushes along its
    /// flight and needs none. This and the next two count only in a game that gives <see cref="IStrikeRules.Steps"/>.
    /// </summary>
    public Vector3 Way { get; init; } = Vector3.UnitZ;

    /// <summary>How far it pushes a man, in metres.</summary>
    public float Push { get; init; }

    /// <summary>Whether it is a heavy blow, from which people stagger.</summary>
    public bool Heavy { get; init; }

    /// <summary>
    /// How much of its force a shot has left, as a share of the whole. It is 1 until it has gone through something and the game has said how much that took
    /// (<see cref="IStrikeRules.Through"/>). What that does to the harm is for the game to say in <see cref="IStrikeRules.BlowOf"/>. The push is less by as much.
    /// </summary>
    public float Force { get; init; } = 1;

    /// <summary>
    /// What it throws, or null for a blow or a shot. <see cref="Speed"/> is then how fast that leaves the hand, at the end of <see cref="WindUp"/>, and it burns from then on
    /// unless it was lit before (<see cref="Blasts.Lights(ActorId, Charge)"/>). It needs <see cref="Blasts"/>.
    /// </summary>
    public Charge? Throws { get; init; }

    /// <summary>How fast something thrown goes up besides, in metres a second, so that one needn't aim over what one means to hit.</summary>
    public float Lift { get; init; }

    /// <summary>What makes it a cast, or null for a blow, a shot or a throw.</summary>
    public Cast? Cast { get; init; }

    /// <summary>Which hand or hands this attack takes. What says nothing takes <see cref="Hands.Both"/>.</summary>
    public Hands Hands { get; init; } = Hands.Both;

    /// <summary>
    /// Which deed this is, given once by <see cref="Strikes.Begin(ActorId, string, Vector3?, ActorId?, bool)"/> (from 1 on; 0 outside <see cref="Strikes"/>).
    /// All beats of what is kept up, everything a shot goes through, and any blast or chain of blasts set off by it keep this number,
    /// so a game can tell overlapping deeds of the same kind apart and hold its own data under it.
    /// Because <see cref="Attack"/> is a record, two instances of the same attack with different deeds are not equal by <c>==</c>;
    /// compare <see cref="Name"/> instead.
    /// </summary>
    public ulong Deed { get; init; }

    /// <summary>Whether it is meant to hurt whoever it is meant for. Everything is but a cast that isn't.</summary>
    internal bool IsHarmful => Cast?.Harms ?? true;

    public float Whole => WindUp + Lasts + Recovery;

    private static float Before(Lunge lunge) => lunge.TimesFor(StruckAt.SeenFromOutside) is var times ? times.Back + times.Holds : 0;

    private float Own(float value) => Lunge is null ? value : throw new InvalidOperationException($"The attack \"{Name}\" has a Lunge, and that alone says how long it takes, how far it reaches and where it goes. Give it another Lunge instead.");
}

/// <summary>Something that can be struck but is nobody, such as a sealed doorway, as a box in the scene.</summary>
public readonly record struct Breakable(ulong Key, Vector3 Min, Vector3 Max);

/// <summary>Who strikes whom, and with what. A blast that is nobody's is by <see cref="ActorId.Nobody"/>.</summary>
public readonly record struct BlowAt(ActorId By, Attack With, ActorId Met);

/// <summary>What the game decides about attacks.</summary>
public interface IStrikeRules
{
    /// <summary>
    /// The attack this action comes to for them as they are now, with what they hold. Null with a reason when they can't:
    /// nothing in hand, too tired, out of shot. Null without one when the action is no attack.
    /// </summary>
    Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal);

    /// <summary>
    /// They have begun, so it has cost what it costs. It is asked for once, whoever drives them. A cast costs nothing yet. That comes in <see cref="LetsGo"/>, and whoever
    /// couldn't pay then is refused in <see cref="AttackOf"/>.
    /// </summary>
    void Began(ActorId who, Actor actor, Attack attack) { }

    /// <summary>
    /// Their shot leaves the string now, or what they throw or cast their hand. This is the moment to take it from them, so that whoever loses it before has lost nothing but the
    /// time. False when they have none any more, and then nothing flies.
    /// </summary>
    bool LetsGo(ActorId who, Actor actor, Attack attack) => true;

    /// <summary>
    /// Why somebody can't cast this now, or go on with it, in a word or two that end "they were …", such as "silenced" or "held fast", or null as long as they can. It is
    /// asked as they begin, and at every step until it has left the hand, also while they hold it ready. A stagger and a fall break it without that.
    /// </summary>
    string? Breaks(ActorId who, Actor actor, Attack attack) => null;

    /// <summary>
    /// A cast has left the hand and is where it goes: now. The game does the rest, heals or opens or lays a <see cref="Living.Zone"/>. What strikes somebody or bursts does
    /// that right after this. One that goes along a line is a shot, and is told of when that ends (<see cref="Ended"/>).
    /// </summary>
    void Casts(in CastAt cast) { }

    /// <summary>
    /// What they keep up goes on for another beat, and this is the moment to take what that costs. False when they can't pay any more, and then it is over. The first beat
    /// is the one as it leaves the hand, and that is asked in <see cref="LetsGo"/>.
    /// </summary>
    /// <param name="who">Who keeps it up.</param>
    /// <param name="actor">And their parts.</param>
    /// <param name="attack">What they keep up.</param>
    /// <param name="beat">Which beat it is, from 1 on.</param>
    bool Pays(ActorId who, Actor actor, Attack attack, int beat) => true;

    /// <summary>
    /// What they kept up is over. It is told once of each, also when its caster has gone. This is where something may come of it if they have held it to the last: the door
    /// opens, the lantern goes out.
    /// </summary>
    /// <param name="cast">What it was, and how far it had come.</param>
    /// <param name="why">Why it was over before that, in a word or two, such as <see cref="WhyMissed.NotPaid"/>, or null when they have held it to the last.</param>
    void Kept(in KeptUp cast, string? why) { }

    /// <summary>
    /// What it does to one it has met: harm, or null when they were missed after all. The striker may have left, or died,
    /// before a shot lands.
    /// </summary>
    /// <param name="who">Who struck.</param>
    /// <param name="attack">With what.</param>
    /// <param name="met">Whom.</param>
    /// <param name="why">
    /// Why they were missed after all, in a word or two that are always the same, such as "guarded", "dodged" or "by chance", or null. Only a
    /// developer sees it, in the <see cref="StrikeLog"/>.
    /// </param>
    Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why);

    /// <summary>Whether it goes past someone without touching them, as it does past a friend.</summary>
    bool Spares(ActorId who, ActorId met);

    /// <summary>
    /// Optional authoritative launch origin in scene coordinates (such as a first-person player's <see cref="Playing.Gaze.Eyes"/>)
    /// so shots and melee checks resolve along the exact centre gaze line while visual muzzle/palm tracers blend onto it.
    /// Null (default) uses <c>own.Feet + Vector3.UnitY * (own.Body.Height * attack.Starts)</c>.
    /// </summary>
    Vector3? OriginOf(ActorId who, Attack attack, in Standing own) => null;

    /// <summary>Adds whatever that is nobody could be struck about here.</summary>
    void Breakables(string place, Vector3 at, float reach, List<Breakable> into) { }

    /// <summary>One of those was struck. A shot may still go on through it, which is asked after this (<see cref="Through"/>).</summary>
    void Struck(ActorId who, Attack attack, Breakable met) { }

    /// <summary>
    /// A shot has met something solid, or something that can be struck. Null, and it ends there. Otherwise it goes on through that, and says how far it is until it comes
    /// out and what force it has left. It stays the same shot: what it goes through uses up its reach and its time, and it ends once.
    /// <para>The flight itself asks, once for each thing that it meets, so a game may cut a hole here. <see cref="Strikes.Meets(in Shot, float)"/> and everything else that
    /// only wants to know what a shot would meet never asks. Neither does a shot that isn't meant to hit (<see cref="Shot.Spared"/>), because nobody has looked who stands
    /// behind the first solid thing on its way. Nobody asks about a person, or about what <see cref="IBarrierRules.Lets"/> lets it past.</para>
    /// </summary>
    /// <param name="met">What <see cref="Ended"/> is told if it ends here.</param>
    GoesOn? Through(in ShotEnd met) => null;

    /// <summary>
    /// A shot is over: where it ended, on what and why. Every shot is told of once, after whatever it did there. It is for the hole, the dust and
    /// the sound, so that nobody has to ask <see cref="Strikes.Meets(in Shot, float)"/> again what a shot has met.
    /// </summary>
    void Ended(in ShotEnd end) { }

    /// <summary>
    /// The nine steps from a hit to a wound, or null as long as a game doesn't want them. Then a hit does its harm and nothing else. With them whoever is struck is
    /// pushed, flinches, staggers and loses their own blow. It is asked for each hit, so it is one that is kept.
    /// </summary>
    HitSteps<BlowAt>? Steps => null;

    /// <summary>What a hit does to this person or creature: how heavy they are, and how long they flinch and stagger.</summary>
    ReelValues ReelsOf(ActorId who, Actor actor) => new();

    /// <summary>
    /// Their guard, if the game has them guard: it settles the blow with it, pays for it, and sets <see cref="Impact{TOf}.Stops"/>. It is asked after the first step,
    /// so a blow that can't hurt them never tires a guard.
    /// </summary>
    void Guards(ref Impact<BlowAt> hit, Actor actor, Doing struck) { }

    // For attacks that have a Lunge.

    /// <summary>
    /// How this person or creature is struck at, whoever strikes and whomever it is meant for. A player in first person is <see cref="StruckAt.SeenFromInside"/>. Everybody
    /// else is met by the drawn weapon alone. The least time counts for the one a blow is meant for, as it begins.
    /// </summary>
    StruckAt HowStruck(ActorId who, Actor actor) => StruckAt.SeenFromOutside;

    /// <summary>How fast somebody has been going lately, in metres a second, for a blow that aims ahead of them (<see cref="Lunge.AimsAhead"/>).</summary>
    Vector3 GoingOf(ActorId who, Actor actor) => default;

    /// <summary>
    /// Their blow turns them and has them come in, and the game moves the body now: it turns it, adds the way and what <see cref="Doing.Goes"/> says of a push, stops at walls
    /// and other bodies, and puts them there (<see cref="Roster.Walk"/>). Then the blow is asked from where they really stand. A long step comes here in many pieces. A game
    /// whose bodies are moved only after it gives Strikes shorter steps instead.
    /// </summary>
    void Comes(ActorId who, Actor actor, in LungeStep step, float seconds) => throw new InvalidOperationException("Worlds moves nobody. A game whose attacks have a Lunge says in IStrikeRules.Comes how somebody is turned and moved.");

    /// <summary>
    /// In how many seconds a guard of theirs would hold off a blow of that one, if they only asked for it now, or null when none will or one does already. The smear meets
    /// somebody a little before the hit point, and that is what they see and hear. So as long as their guard could still be up by then, nothing is settled.
    /// </summary>
    float? GuardsIn(ActorId who, Actor actor, ActorId by) => null;

    /// <summary>
    /// How much may come at once at this person, or null for everybody at whom others strike and shoot as well as they can. It is for whoever is seen from inside, and it
    /// is asked often, so it is one that is kept. Which way they look is the way they face in the roster.
    /// </summary>
    PressureValues? PressureOn(ActorId who, Actor actor) => null;
}

/// <summary>A shot in the air. It stays its shooter's, whatever becomes of them or whoever drives them.</summary>
/// <param name="By">Who shot it.</param>
/// <param name="Attack">What was shot.</param>
/// <param name="Place">The place it flies in, whose coordinates the rest is in.</param>
/// <param name="At">Where it is.</param>
/// <param name="Way">Which way it flies, one metre long.</param>
/// <param name="Gone">How far it has flown.</param>
public readonly record struct Shot(ActorId By, Attack Attack, string Place, Vector3 At, Vector3 Way, float Gone)
{
    /// <summary>What is noted of it for the log, and whom it is meant for, for one that is switched on while it flies.</summary>
    internal Nearly? Nearly { get; init; }
    internal ActorId? Whom { get; init; }

    /// <summary>How much further it is inside what it is going through, in metres. Until then it meets nobody and nothing.</summary>
    internal float Inside { get; init; }

    /// <summary>How many things it has gone through, and which of those could be struck. It never meets one of them again.</summary>
    internal int Passed { get; init; }
    internal ulong[]? Broken { get; init; }

    /// <summary>Why it isn't meant to hit whoever it is shot at, or <see cref="Spared.No"/>. It hits whoever is in its way all the same.</summary>
    public Spared Spared { get; init; }
}

/// <summary>What brought a shot to its end.</summary>
public enum EndedOn
{
    /// <summary>It met somebody. The rules may still have said that they were missed after all.</summary>
    Somebody,

    /// <summary>It met something that can be struck and is nobody.</summary>
    Breakable,

    /// <summary>It met something solid.</summary>
    Wall,

    /// <summary>It has flown as far as it goes, and met nothing.</summary>
    Reach,

    /// <summary>
    /// It came to where the ground isn't ready. What it would have met there nobody knows, so it is no miss. A game may leave out the hole and
    /// the sound, or widen the ground that is ready about whoever shoots so far.
    /// </summary>
    NoGround,
}

/// <summary>How a shot ended.</summary>
/// <param name="Shot">The shot. <see cref="Shot.At"/> is where it ended and <see cref="Shot.Gone"/> how far it has flown to there.</param>
/// <param name="On">On what, and so why.</param>
public readonly record struct ShotEnd(Shot Shot, EndedOn On)
{
    /// <summary>Whom it met, or null.</summary>
    public ActorId? Who { get; init; }

    /// <summary>What it met that can be struck, or null.</summary>
    public Breakable? Thing { get; init; }

    /// <summary>The solid thing it met, as the Engine found it and in the coordinates of the scene, or null. Its normal is the side that was hit.</summary>
    public SpatialHit? Wall { get; init; }
}

/// <summary>How a shot goes on through what it has met.</summary>
/// <param name="Out">
/// How many metres further along its way it comes out, from where it met that (<see cref="Shot.At"/>). What lies nearer than this is never met, so an answer that is too
/// long goes past whoever stands close behind. If there is still something solid where it comes out, that is the next thing it meets.
/// </param>
/// <param name="Force">What is left of its force, as a share of the whole and not of what it had when it came here (<see cref="Attack.Force"/>).</param>
public readonly record struct GoesOn(float Out, float Force);

/// <summary>What a shot meets on its way: somebody, something that can be struck, or with neither of them a wall.</summary>
/// <param name="Who">Whom it meets.</param>
/// <param name="Thing">What it meets that is nobody.</param>
/// <param name="After">After how much more of its way, in metres.</param>
public readonly record struct Meeting(ActorId? Who, Breakable? Thing, float After);

/// <summary>
/// The one way to strike or shoot, for the player as for a wolf: the same checks, cost and timing. A blow meets whoever
/// is within reach, in front, in the striker's own scene, with nothing solid between. It passes friends by.
/// </summary>
/// <param name="ledger">Who there is.</param>
/// <param name="roster">Where they stand.</param>
/// <param name="harm">What becomes of whoever is struck.</param>
/// <param name="barriers">What stands between a striker and whoever is struck.</param>
/// <param name="rules">What the game decides.</param>
public sealed partial class Strikes(Ledger ledger, Roster roster, Harm harm, Barriers barriers, IStrikeRules rules)
{
    private static readonly Part timedAs = new("fighting");

    private const float InLine = .001f;

    private readonly Nearby near = new();
    private readonly List<Breakable> breakables = [];
    private readonly List<Shot> shots = [];
    private ulong step, nextDeed;
    private Blasts? blasts;

    /// <summary>
    /// Who has yielded, in a game where somebody can, or null. A blow goes past them unless it is meant for them, as <see cref="IStrikeRules.Spares"/> has it for a friend. A shot hits whoever is in its way.
    /// </summary>
    public Yields? Yields { get; init; }

    internal Ledger Ledger => ledger;
    internal Roster Roster => roster;
    internal Barriers Barriers => barriers;
    internal void Has(Blasts its) => blasts = blasts is null ? its : throw new InvalidOperationException("These Strikes have their Blasts already.");

    /// <summary>Adds whatever could be struck about a point that is nobody.</summary>
    internal void Breakables(string place, Vector3 at, float reach, List<Breakable> into) => rules.Breakables(place, at, reach, into);

    /// <summary>Every shot in the air.</summary>
    public ReadOnlySpan<Shot> Shots => CollectionsMarshal.AsSpan(shots);

    /// <summary>
    /// Has someone here begin an attack, if they can. Whatever came of it is told to their mind too. False when the action is
    /// no attack, so that the game can try it as something else.
    /// </summary>
    /// <param name="who">Who strikes.</param>
    /// <param name="deed">The game's name for the action.</param>
    /// <param name="aim">Which way it goes. None is the way they face.</param>
    /// <param name="at">
    /// Whom it is meant for. A shot goes to the middle of their body unless an aim is given. Whose turn it is (<see cref="IStrikeRules.PressureOn"/>) is asked for whoever
    /// is named here, and never for a blow at nobody. So a game names whom its enemies go for.
    /// </param>
    /// <param name="holds">
    /// Whether they hold it ready until <see cref="LetsGo"/>, if it is a cast that can be held (<see cref="Cast.Holds"/>). Whose turn it is is then asked as they let go.
    /// </param>
    public bool Begin(ActorId who, string deed, Vector3? aim = null, ActorId? at = null, bool holds = false) =>
        Begin(who, deed, out _, aim, at, holds);

    /// <summary>
    /// Has someone here begin an attack, if they can, and returns the new attack's <see cref="Attack.Deed"/> in <paramref name="started"/> (or 0 when refused or unknown).
    /// Whatever came of it is told to their mind too. False when the action is no attack, so that the game can try it as something else.
    /// </summary>
    /// <param name="who">Who strikes.</param>
    /// <param name="deed">The game's name for the action.</param>
    /// <param name="started">The new attack's <see cref="Attack.Deed"/> when it actually began, or 0 when refused or unknown.</param>
    /// <param name="aim">Which way it goes. None is the way they face.</param>
    /// <param name="at">Whom it is meant for.</param>
    /// <param name="holds">Whether they hold it ready until <see cref="LetsGo"/>, if it is a cast that can be held (<see cref="Cast.Holds"/>).</param>
    public bool Begin(ActorId who, string deed, out ulong started, Vector3? aim = null, ActorId? at = null, bool holds = false)
    {
        started = 0;
        if (!roster.TryGet(who, out Actor? actor)) return false;
        Attack? attack = rules.AttackOf(who, actor, deed, out string? refusal);
        if (attack is null && refusal is null) return false;
        if (!actor.TryGet(out Doing? doing)) actor.Add(doing = new Doing());
        if (!doing.IsDriven) doing.Drives(ledger.Line(who));
        // What they were at or held ready is lost to sleep, also when they begin something before they have been seen awake.
        if (doing.Seen + 1 < step) DropSlept(who, doing);
        if (ledger.FateOf(who) != Fate.Alive) refusal = "down";
        else if (attack is null ? !doing.IsFree(Hands.Right) && !doing.IsFree(Hands.Left) : !doing.IsFree(attack.Hands) || attack.Lunge is not null && doing.IsComing) refusal = "busy";
        else if (attack?.Lunge is not null && at is ActorId whom && WhyLost(whom, StandingOf(who).Place) is not null) refusal = "gone";
        else if (attack?.Cast is not null)
        {
            Checks(attack);
            refusal ??= rules.Breaks(who, actor, attack);
        }
        holds &= attack?.Cast is { Holds: > 0 };
        float longer = 1;
        Pressed? on = null;
        if (refusal is null)
        {
            if (attack!.IsHarmful) LeavesOthers(who, at);
            if (!holds) (on, longer) = PressedBy(who, attack!, at);
            if (on is not null && !HasTurn(on, who, attack!, at!.Value, longer)) refusal = WhyMissed.NotTheirTurn;
        }
        if (refusal is not null)
        {
            Tell(who, new News(NewsKind.Refused, at, Why: refusal));
            return true;
        }
        attack = Starts(who, doing, attack!, aim, at, on, longer, ++nextDeed, out Doing.HandLane lane);
        started = attack.Deed;
        if (holds) lane.InMaking = new(attack) { At = at, Aim = Pointed(aim) };
        rules.Began(who, actor, attack);
        Tell(who, new News(NewsKind.Began, at));
        return true;
    }

    /// <summary>
    /// Drops a blow, shot, throw or cast that is still drawn back (<see cref="DoingIs.Warning"/> or <see cref="DoingIs.Committed"/>) before it has landed or left
    /// the hand, for nothing: they are free at once, nothing more is paid and nobody is hit. False when they are free, already striking, keeping a cast up, recovering,
    /// otherwise not drawing back, or when neither <paramref name="hand"/> nor <paramref name="deed"/> is given and more than one lane can be dropped.
    /// <para>
    /// After loading a save, when the player is no longer holding a key: call <see cref="LetsGo"/> to end what they keep up,
    /// <see cref="PutsAway"/> to drop a cast they hold ready or are making ready, and this to drop a heavy blow they were drawing back.
    /// </para>
    /// </summary>
    public bool Drops(ActorId who, Hands? hand = null, ulong deed = 0)
    {
        if (!roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) return false;
        Doing.HandLane? lane = SelectLane(doing, hand, deed, static (d, l, h, id) => l.Making is Attack attack && MatchesDeed(attack, h, id) && d.CanDropDrawn(l));
        if (lane is null || !doing.DropsDrawn(lane)) return false;
        lane.Nearly = null;
        return true;
    }

    /// <summary>Finds the single lane for which <paramref name="can"/> holds for <paramref name="hand"/> and/or <paramref name="deed"/>. Never guesses when two lanes match.</summary>
    private static Doing.HandLane? SelectLane(Doing doing, Hands? hand, ulong deed, Func<Doing, Doing.HandLane, Hands?, ulong, bool> can)
    {
        Doing.HandLane? found = null;
        if (can(doing, doing.Primary, hand, deed)) found = doing.Primary;
        if (doing.LeftLane is Doing.HandLane left && can(doing, left, hand, deed))
        {
            if (found is not null) return null;
            found = left;
        }
        if (doing.NoneLane is Doing.HandLane none && can(doing, none, hand, deed))
        {
            if (found is not null) return null;
            found = none;
        }
        return found;
    }

    private static bool MatchesHands(Hands deedHands, Hands? hand) =>
        hand is not Hands h || (h == Hands.None ? deedHands == Hands.None : (deedHands & h) != 0);

    private static bool MatchesDeed(Attack attack, Hands? hand, ulong deed) =>
        (deed == 0 || attack.Deed == deed) && MatchesHands(attack.Hands, hand);

    private void DropSlept(ActorId who, Doing doing)
    {
        NoteSlept(who, doing.Primary);
        if (doing.LeftLane is Doing.HandLane left) NoteSlept(who, left);
        if (doing.NoneLane is Doing.HandLane none) NoteSlept(who, none);
        doing.Drops();
    }

    private void NoteSlept(ActorId who, Doing.HandLane lane)
    {
        if (lane is { Making: Attack slept, Nearly: Nearly lost }) KeepLost(who, slept, lost);
    }

    /// <summary>The pressure on whoever it is meant to hurt, or null when there is none, and how many times as long their arm stays back.</summary>
    private (Pressed? On, float Longer) PressedBy(ActorId who, Attack attack, ActorId? at) =>
        at is ActorId meant && meant != who && attack.IsHarmful && On(meant) is Pressed on ? (on, Longer(on, who, meant)) : (null, 1);

    /// <summary>It is settled that they begin, and here they do. Returns the attack as they have it.</summary>
    private Attack Starts(ActorId who, Doing doing, Attack attack, Vector3? aim, ActorId? at, Pressed? on, float longer, ulong deed, out Doing.HandLane lane)
    {
        Standing own = StandingOf(who);
        float usual = TimesOf(attack, at).HitsAt;
        // The arm stays back longer where they can't see it. Copy the attack once per deed so nothing copies per step or per beat.
        if (longer > 1 && attack.Lunge is null) attack = attack with { Deed = deed, WindUp = attack.WindUp * longer };
        else if (attack.Deed != deed) attack = attack with { Deed = deed };
        bool isAimed = aim is not null;
        if (aim is null && at is ActorId target && roster.PresenceOf(target) != Presence.Away) aim = StandingOf(target).Middle - StartOf(who, attack, own);
        lane = doing.Begin(attack, TimesOf(attack, at, longer), at, aim is Vector3 way && way.LengthSquared() > .000001f ? Vector3.Normalize(way) : Walking.Facing.Forward(own.Yaw), step);
        if (attack.Lunge is not null) doing.Lunging.Place = own.Place;
        if (attack.Cast is not null) lane.IsAimed = isAimed;
        comes |= attack.Lunge is not null || pressed.Count > 0;
        overlaps |= doing.HasOverlap;
        if (on is not null)
        {
            Threat threat = on.Of(who);
            threat.LetsGo();
            // They hear what they can't see.
            if (longer > 1) threat.Noticed();
            lane.Longer = lane.Times.HitsAt - usual;
            if (attack.Speed > 0 && !WaitsAsABlow(attack)) (lane.Settled, lane.IsAimed) = (null, isAimed);
        }
        Note(own, doing, lane);
        return attack;
    }

    /// <summary>One step of every attack begun and every shot in the air.</summary>
    public void Step(float seconds)
    {
        using Timing timing = timedAs.Time();
        step++;
        Log?.Step(seconds);
        PressureBegins();
        if (comes || overlaps) PassesInPieces(seconds);
        else Passes(seconds);
        if (ups.Count > 0) LosesUp();
        if (underWay.Count > 0) KeepLost();
        if (pressed.Count > 0) EverybodyLooks();
    }

    private void Passes(float seconds)
    {
        if (pressed.Count > 0) PressurePasses(seconds);
        // Shots first, so that one loosed in this step starts where the shooter stands.
        for (int i = 0; i < shots.Count; i++)
            if (Fly(shots[i], seconds) is Shot on) shots[i] = on;
            else shots[i] = default;
        shots.RemoveAll(static shot => shot.Attack is null);
        blasts?.Step(seconds);
        foreach (ActorId who in roster.Awake)
        {
            if (!roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) continue;
            if (!doing.IsDriven) doing.Drives(ledger.Line(who));
            // Someone who has slept since they began has lost the stroke. Whoever fell has lost it already.
            if (doing.Seen + 1 < step) DropSlept(who, doing);
            doing.StepActor(seconds, step);
            StepHeld(who, actor, doing, doing.Primary, seconds);
            if (doing.LeftLane is Doing.HandLane leftHeld && CanContinue(who)) StepHeld(who, actor, doing, leftHeld, seconds);
            if (doing.NoneLane is Doing.HandLane noneHeld && CanContinue(who)) StepHeld(who, actor, doing, noneHeld, seconds);
            StepLane(who, actor, doing, doing.Primary, seconds);
            if (doing.LeftLane is Doing.HandLane leftLane && CanContinue(who)) StepLane(who, actor, doing, leftLane, seconds);
            if (doing.NoneLane is Doing.HandLane noneLane && CanContinue(who)) StepLane(who, actor, doing, noneLane, seconds);
        }
    }

    private bool CanContinue(ActorId who) => roster.PresenceOf(who) == Presence.Awake && ledger.FateIfKnown(who) == Fate.Alive;

    private void StepHeld(ActorId who, Actor actor, Doing doing, Doing.HandLane lane, float seconds)
    {
        if (lane.InHand is Held held) Holds(who, actor, doing, lane, held, seconds);
    }

    private void StepLane(ActorId who, Actor actor, Doing doing, Doing.HandLane lane, float seconds)
    {
        if (!lane.IsActive) return;
        if (lane.Making is { Lunge: Lunge lunge } attack) Comes(who, actor, doing, lane, attack, lunge, seconds);
        else Goes(who, doing, lane, seconds);
    }

    private void Goes(ActorId who, Doing doing, Doing.HandLane lane, float seconds)
    {
        doing.Go(lane, seconds);
        if (lane.Making is not Attack attack || LosesThem(who, doing, lane, attack)) return;
        if (attack.Cast is Cast cast && !lane.IsOver && !lane.Loosed && !GoesOnCasting(who, doing, lane, attack, cast)) return;
        if (lane.Up is Upheld up)
        {
            GoesOnKeeping(who, doing, lane, attack, up);
            return;
        }
        if (lane.Settled is null && lane.IntoTotal >= SettlesAt(attack) - Least)
        {
            if (!Settles(who, doing, lane, attack)) return;
            doing.Settles(lane);
        }
        uint count = doing.Count;
        float ends = attack.WindUp + attack.Lasts;
        if (lane.IntoTotal >= attack.WindUp && (!lane.Loosed || lane.IntoTotal < ends))
        {
            if (attack.Cast is Cast leaves && (leaves.To != CastTo.Line || leaves.Keeps is not null)) LeavesHand(who, doing, lane, attack, leaves);
            else if (attack.Speed <= 0) Swing(who, doing, lane);
            else if (!lane.Loosed) Loose(who, doing, lane);
            // What they struck may have struck back, or thrown them down.
            if (!ReferenceEquals(lane.Making, attack) || doing.Count != count) return;
            lane.Loosed = true;
            if (lane.Up is Upheld begun)
            {
                GoesOnKeeping(who, doing, lane, attack, begun);
                return;
            }
        }
        if (lane.IntoTotal >= ends) IsOver(who, lane, attack);
        if (lane.IntoTotal >= lane.Whole) doing.Stop(lane);
    }

    private void IsOver(ActorId who, Doing.HandLane lane, Attack attack)
    {
        if (lane.IsOver) return;
        lane.IsOver = true;
        if (attack is { Speed: <= 0, Cast: null } && lane.Struck.Count + lane.Broken.Count == 0) Tell(who, new News(NewsKind.Missed, lane.At));
        if (attack.Speed <= 0) Keep(who, attack, lane.Nearly);
        lane.Nearly = null;
    }

    /// <summary>
    /// Whom an attack would be meant for when someone only points it: of those within its reach, whoever a line that way goes
    /// through most nearly at the middle, and the nearest of several in one line. Null when it goes through nobody. An attack with a
    /// <see cref="Lunge"/> reaches as far as it comes in and then counts, for whoever it is and as high as they stand (<see cref="Lunge.CouldMeet"/>).
    /// </summary>
    /// <param name="who">Who strikes.</param>
    /// <param name="attack">With what, for how far it reaches and where it starts.</param>
    /// <param name="aim">Which way they point it. Only the way across the floor counts, as for a swing.</param>
    public ActorId? Ahead(ActorId who, Attack attack, Vector3 aim)
    {
        ArgumentNullException.ThrowIfNull(attack);
        Vector2 way = new(aim.X, aim.Z);
        if (way.LengthSquared() < .000001f || roster.PresenceOf(who) == Presence.Away) return null;
        way = Vector2.Normalize(way);
        Standing own = StandingOf(who);
        Vector3 from = StartOf(who, attack, own);
        roster.Near(own.Place, from, Around(attack), near);
        ActorId? ahead = null;
        (float least, float nearest) = (float.MaxValue, float.MaxValue);
        foreach (Standing met in near.All)
        {
            Vector2 there = new(met.Feet.X - from.X, met.Feet.Z - from.Z);
            float far = there.Length(), beside = MathF.Abs(way.X * there.Y - way.Y * there.X);
            if (met.Who == who || met.Fate is Fate.Dead or Fate.Removed || Vector2.Dot(way, there) <= 0 || beside > met.Body.Radius || !Could(attack, own, met)) continue;
            // Two who stand in one line are as good as equally far beside it.
            float off = beside / far;
            if (off > least + InLine || off > least - InLine && far >= nearest || barriers.Stops(attack.As, from, met.Middle)) continue;
            (ahead, least, nearest) = (met.Who, off, far);
        }
        return ahead;
    }

    /// <summary>
    /// Adds everyone on their feet whom an attack could meet from where someone is now, no further beside the way they look than so
    /// many radians. Whoever is out of its reach, behind something that stops it or hidden from their eyes isn't among them. It is for what
    /// helps a player keep their view on somebody (<see cref="Handling.ViewHelp"/>), and changes no attack. How far one with a <see cref="Lunge"/> reaches is as
    /// <see cref="Ahead"/> says.
    /// </summary>
    /// <param name="who">Who would strike.</param>
    /// <param name="attack">With what, for how far it reaches and what stops it.</param>
    /// <param name="eyes">Where they look from.</param>
    /// <param name="way">Which way they look.</param>
    /// <param name="beside">How far beside that somebody may be, in radians, from their middle, or from as high above it as the look passes.</param>
    /// <param name="foe">Whom they mean at all. The rest are left out.</param>
    /// <param name="into">What they are added to.</param>
    public void InReach(ActorId who, Attack attack, Vector3 eyes, Vector3 way, float beside, Func<ActorId, bool> foe, List<InteractionCandidate> into)
    {
        ArgumentNullException.ThrowIfNull(attack);
        ArgumentNullException.ThrowIfNull(foe);
        ArgumentNullException.ThrowIfNull(into);
        if (way.LengthSquared() < .000001f || roster.PresenceOf(who) == Presence.Away) return;
        way = Vector3.Normalize(way);
        Standing own = StandingOf(who);
        Vector3 from = StartOf(who, attack, own);
        float least = MathF.Cos(MathF.Min(beside, MathF.PI));
        roster.Near(own.Place, from, Around(attack), near);
        foreach (ref readonly Standing met in near.All)
        {
            Vector3 at = Standing.HeldOn(met.Middle, met.Body.Height / 2, eyes, way), there = at - eyes;
            if (met.Who == who || met.Fate != Fate.Alive || Vector3.Dot(there, way) < least * there.Length() || !Could(attack, own, met) || !foe(met.Who)
                // What lets the attack by may still hide them: a gap that a swing goes through below the eyes, or a wall that a spell goes through.
                || barriers.Stops(attack.As, from, met.Middle) || barriers.Stops(Reaching.Look, eyes, met.Middle)) continue;
            into.Add(new(new(met.Who.Value, 0), "", at, float.MaxValue, InteractionVisibility.Visible, InteractionAvailability.Available));
        }
    }

    /// <summary>
    /// Turns an attack that hasn't fallen yet, as someone at the controls looks elsewhere. One with a <see cref="Lunge"/> isn't turned by it. If it is meant for nobody,
    /// they turn that way as fast as their <see cref="TurnValues"/> have it, until they commit themselves. After that, and if it is meant for somebody, this changes nothing.
    /// Returns false when nothing can be aimed, or when neither <paramref name="hand"/> nor <paramref name="deed"/> is given and more than one lane can be aimed.
    /// </summary>
    public bool Aim(ActorId who, Vector3 aim, Hands? hand = null, ulong deed = 0)
    {
        if (aim.LengthSquared() <= .000001f || !roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) return false;
        Doing.HandLane? lane = SelectLane(doing, hand, deed, static (_, l, h, id) => CanAimLane(l, h, id));
        if (lane is null) return false;
        Vector3 way = Vector3.Normalize(aim);
        bool aimed = false;
        if (lane.InMaking is Held making && MatchesDeed(making.Attack, hand, deed))
        {
            making.Aim = way;
            lane.IsAimed = true;
            lane.Aim = way;
            aimed = true;
        }
        if (lane.InHand is Held ready && MatchesDeed(ready.Attack, hand, deed))
        {
            ready.Aim = way;
            aimed = true;
        }
        if (lane.InMaking is null && lane.Making is Attack active && MatchesDeed(active, hand, deed))
        {
            if (lane.Up is Upheld kept)
            {
                kept.Wants = way;
                lane.IsAimed = true;
                return true;
            }
            if (CanAimAttack(lane, active))
            {
                lane.IsAimed = true;
                lane.Aim = way;
                return true;
            }
        }
        return aimed;
    }

    private static bool CanAimLane(Doing.HandLane lane, Hands? hand, ulong deed) =>
        lane.InMaking is Held making && MatchesDeed(making.Attack, hand, deed)
        || lane.InHand is Held ready && MatchesDeed(ready.Attack, hand, deed)
        || lane.InMaking is null && lane.Making is Attack active && MatchesDeed(active, hand, deed) && (lane.Up is not null || CanAimAttack(lane, active));

    private static bool CanAimAttack(Doing.HandLane lane, Attack attack) =>
        attack.Lunge is not null ? lane.At is null && lane.IsUnderWay && !lane.HasCommitted
        : attack.Speed > 0 || attack.Cast is not null ? !lane.Loosed && !lane.HasCommitted && lane.Phase is Doing.Phase.Back or Doing.Phase.Hold
        : !lane.IsOver && lane.Phase is Doing.Phase.Back or Doing.Phase.Hold or Doing.Phase.Strike;

    /// <summary>
    /// Whom a swing meets from where someone stands now: the one it is meant for first, and then the nearest, for as many as it can
    /// strike. It harms nobody, costs nothing and changes no attack of theirs. It is for a game that keeps the moments of its blows
    /// itself, such as on the clock's list, and only asks the blade when one of them falls. For an attack with a <see cref="Lunge"/> this is its hit point alone, as of
    /// somebody who has come in to where they stand and has leapt as high as it goes.
    /// </summary>
    /// <param name="who">Who strikes. They have to be here.</param>
    /// <param name="attack">With what.</param>
    /// <param name="aim">Which way it goes.</param>
    /// <param name="at">Whom it is meant for, if anyone in particular.</param>
    /// <param name="met">Whom this same swing has met before, who aren't met again. Whoever it meets now is added.</param>
    public void Meets(ActorId who, Attack attack, Vector3 aim, ActorId? at, List<ActorId> met)
    {
        ArgumentNullException.ThrowIfNull(attack);
        ArgumentNullException.ThrowIfNull(met);
        Standing own = StandingOf(who);
        roster.Near(own.Place, StartOf(who, attack, own), Around(attack), near);
        Striker by = new(own.Feet, Facing.Yaw(aim, own.Yaw), attack.Lunge?.Leaps ?? 0);
        while (MeetsNext(own, attack, aim, at, met, null, by) is ActorId next) met.Add(next);
    }

    private void Swing(ActorId who, Doing doing, Doing.HandLane lane)
    {
        Attack attack = lane.Making!;
        Standing own = StandingOf(who);
        Vector3 from = StartOf(who, attack, own);
        roster.Near(own.Place, from, attack.Reach, near);
        Nearly? nearly = Note(own, doing, lane);
        nearly?.Goes(own.Place, roster.InPlace(own.Place, from), roster.InPlace(own.Place, from + Flat(lane.Aim) * attack.Reach));
        while (MeetsNext(own, attack, lane.Aim, lane.At, lane.Struck, nearly) is ActorId struck)
        {
            lane.Struck.Add(struck);
            Land(who, attack, struck, own.Place, nearly, Turned(attack.Way, lane.Aim, own.Yaw), roster.StandingOf(struck).From(from));
            if (!ReferenceEquals(lane.Making, attack)) return;
        }
        if (nearly is not null) NoteBeyond(nearly, own, attack, from, lane);
        breakables.Clear();
        rules.Breakables(own.Place, from, attack.Reach, breakables);
        foreach (Breakable thing in breakables)
        {
            Vector3 point = Vector3.Clamp(from, thing.Min, thing.Max);
            if (lane.Broken.Contains(thing.Key) || Vector3.Distance(from, point) > attack.Reach || !Toward(attack, lane.Aim, point - from, 0, out _, out _)) continue;
            lane.Broken.Add(thing.Key);
            nearly?.Struck.Add(new(Thing, 0));
            rules.Struck(who, attack, thing);
        }
    }

    /// <summary>Of those found near: the one a swing is meant for, or else the nearest it hasn't met yet. Null when it meets nobody more.</summary>
    /// <param name="own">Who strikes.</param>
    /// <param name="attack">With what.</param>
    /// <param name="aim">Which way it goes.</param>
    /// <param name="at">Whom it is meant for.</param>
    /// <param name="already">Whom it has met.</param>
    /// <param name="nearly">What is noted of it.</param>
    /// <param name="by">For one with a lunge, how they stand.</param>
    /// <param name="into">And how far into the strike they are.</param>
    private ActorId? MeetsNext(in Standing own, Attack attack, Vector3 aim, ActorId? at, List<ActorId> already, Nearly? nearly, in Striker by = default, float into = 1)
    {
        if (already.Count >= attack.Most) return null;
        Vector3 from = StartOf(own.Who, attack, own);
        int best = -1;
        float nearest = float.MaxValue;
        for (int i = 0; i < near.Count; i++)
        {
            Standing met = near.All[i];
            float distance = met.Who == at ? -1 : met.From(from);
            if (distance >= nearest || met.Who == own.Who || met.Fate is Fate.Dead or Fate.Removed || already.Contains(met.Who)) continue;
            if (attack.Lunge is Lunge lunge)
            {
                if (!lunge.Near(into, by, met.Feet, met.Body, HowStruck(met.Who)).Meets) continue;
            }
            else if (!Toward(attack, aim, met.Middle - from, met.Body.Radius, out float off, out float most))
            {
                nearly?.Notes(Of(met, own.Place, Kept.Beside, off - most, off, SideOf(aim, met.Middle - from)));
                continue;
            }
            if (rules.Spares(own.Who, met.Who) || met.Who != at && Yields?.Has(met.Who) == true)
            {
                nearly?.Notes(Of(met, own.Place, Kept.Spared));
                continue;
            }
            barriers.Clear(attack.As, from, met.Middle, out SpatialHit wall);
            if (wall.Present)
            {
                if (nearly is not null) NoteBetween(nearly, Of(met, own.Place, Kept.Between), wall);
                continue;
            }
            (best, nearest) = (i, distance);
        }
        return best < 0 ? null : near.All[best].Who;
    }

    // Across the floor alone: a swing takes in low and tall alike, and its reach and the floors keep it to its own storey.
    private static bool Toward(Attack attack, Vector3 aim, Vector3 way, float radius, out float off, out float most)
    {
        (off, most) = (0, MathF.PI);
        Vector2 flat = new(way.X, way.Z), aimed = new(aim.X, aim.Z);
        float far = flat.Length();
        if (far <= radius || aimed.LengthSquared() < .000001f) return true;
        off = MathF.Acos(Math.Clamp(Vector2.Dot(flat / far, Vector2.Normalize(aimed)), -1, 1));
        most = attack.HalfArc + MathF.Asin(MathF.Min(1, radius / far));
        return off <= most;
    }

    private void Loose(ActorId who, Doing doing, Doing.HandLane lane)
    {
        Standing own = StandingOf(who);
        Attack attack = lane.Making!;
        if (!roster.TryGet(who, out Actor? actor) || !rules.LetsGo(who, actor, attack))
        {
            Tell(who, new News(NewsKind.Missed, lane.At, Why: attack.Cast is null ? null : WhyMissed.NotPaid));
            return;
        }
        if (attack.Throws is not null)
        {
            (blasts ?? throw new InvalidOperationException($"\"{attack.Name}\" throws something, and these Strikes have no Blasts to have it go off.")).Thrown(who, own, attack, lane.Aim);
            if (lane.At is ActorId meant && pressed.TryGetValue(meant, out Pressed? after)) after.Of(who).Shoots();
            return;
        }
        shots.Add(new Shot(who, attack, own.Place, roster.InPlace(own.Place, StartOf(who, attack, own)), lane.Aim, 0) { Nearly = Note(own, doing, lane), Whom = lane.At, Spared = lane.Settled ?? Spared.No });
        if (lane.At is ActorId at && pressed.TryGetValue(at, out Pressed? on)) on.Of(who).Shoots();
        if (lane.Nearly is Nearly nearly) NoteLoosed(nearly, own, lane);
    }

    /// <summary>How many things one shot goes through at most. The next one stops it, whatever the game would say.</summary>
    private const int MostThrough = 32;

    /// <summary>
    /// How much further than the game says a shot flies before it meets anything again, in metres. So a game can answer with just how thick something is, and the shot
    /// doesn't come out on the very face that it is leaving.
    /// </summary>
    private const float PastFace = .005f;

    /// <summary>One shot's step: where it is after it, or null when it is over.</summary>
    private Shot? Fly(Shot shot, float seconds)
    {
        Nearly? nearly = Log is { IsOn: true } ? shot.Nearly ?? Note(shot) : null;
        // What it has gone through in this step has taken its share, and it flies on with the rest.
        for (float left = shot.Attack.Speed * seconds; ;)
        {
            float most = MathF.Min(left, shot.Attack.Reach - shot.Gone), far = OverGround(shot, most);
            bool leaves = far < most;
            if (shot.Inside > 0 && far >= shot.Inside && !ReadyAt(shot, shot.Inside)) (far, leaves) = (shot.Inside, true);
            SpatialHit wall = default;
            Meeting? meets = far > 0 ? Meets(shot, far, nearly, out wall) : null;
            float goes = meets?.After ?? far;
            Shot now = shot with { At = shot.At + shot.Way * goes, Gone = shot.Gone + goes, Inside = MathF.Max(0, shot.Inside - goes), Nearly = nearly };
            nearly?.Ends(now.At);
            if (meets is null && !leaves && now.Gone < shot.Attack.Reach) return now;
            ShotEnd end = meets switch
            {
                { Thing: Breakable thing } => new(now, EndedOn.Breakable) { Thing = thing },
                { Who: ActorId who } => new(now, EndedOn.Somebody) { Who = who },
                not null => new(now, EndedOn.Wall) { Wall = wall },
                _ => new(now, leaves ? EndedOn.NoGround : EndedOn.Reach),
            };
            if (end.Thing is Breakable struck) rules.Struck(shot.By, shot.Attack, struck);
            if (Through(end) is not Shot on)
            {
                Settles(shot, end, meets);
                return null;
            }
            (shot, left) = (on, left - goes);
        }
    }

    /// <summary>The shot as it goes on through what it has met, or null when it ends there.</summary>
    private Shot? Through(in ShotEnd met)
    {
        Shot shot = met.Shot;
        if (met.On is not (EndedOn.Wall or EndedOn.Breakable) || shot.Spared != Spared.No || shot.Passed >= MostThrough || rules.Through(met) is not GoesOn on) return null;
        if (!(on.Out > 0 && float.IsFinite(on.Out) && on.Force > 0 && float.IsFinite(on.Force)))
            throw new InvalidOperationException($"IStrikeRules.Through had \"{shot.Attack.Name}\" come out after {on.Out} metres with {on.Force} of its force. Both have to be more than nothing, and finite. Answer null where a shot ends.");
        shot.Nearly?.Through.Add(met.Wall is SpatialHit wall ? Log!.NameOf(wall) : Thing);
        return shot with { Attack = shot.Attack with { Force = on.Force }, Inside = on.Out + PastFace, Passed = shot.Passed + 1, Broken = met.Thing is Breakable thing ? [.. shot.Broken ?? [], thing.Key] : shot.Broken };
    }

    /// <summary>The one place where a shot comes to its end, and everybody hears of it.</summary>
    /// <param name="shot">The shot before the last of its way.</param>
    /// <param name="how">And at its end.</param>
    /// <param name="meets">What it met, if anything.</param>
    private void Settles(in Shot shot, in ShotEnd how, in Meeting? meets)
    {
        Nearly? nearly = how.Shot.Nearly;
        bool leaves = how.On == EndedOn.NoGround;
        switch (how.On)
        {
            // The walls are as they stood until everybody has had their share, so the game hears of the end after that.
            case not EndedOn.NoGround when shot.Attack.Cast?.Bursts is Charge of:
                blasts!.GoesOff(Burst.Where(how, of));
                if (nearly is not null) NoteBurst(nearly);
                break;
            case EndedOn.Breakable:
                nearly?.Struck.Add(new(Thing, 0));
                break;
            case EndedOn.Somebody when !shot.Attack.IsHarmful:
                if (nearly is not null) nearly.Reaches(how.Who, Name(how.Who!.Value));
                Tell(shot.By, new News(NewsKind.Landed, how.Who));
                break;
            case EndedOn.Somebody:
                Land(shot.By, shot.Attack, how.Who!.Value, shot.Place, nearly, shot.Way, how.Shot.Gone);
                break;
            default:
                Tell(shot.By, new News(leaves ? NewsKind.Lost : NewsKind.Missed));
                break;
        }
        if (nearly is not null && !leaves) NoteAhead(nearly, shot, meets, how.Wall ?? default);
        Keep(shot.By, shot.Attack, nearly, leaves ? WhyMissed.NoGround : null, Says(shot.Spared));
        rules.Ended(how);
    }

    /// <summary>How far apart the spots are at which a shot asks whether the ground is ready, in metres of its flight.</summary>
    private const float Asks = 1;

    /// <summary>How often it halves the way between two of them to find the edge, which it then has to a millimetre.</summary>
    private const int Halves = 10;

    /// <summary>
    /// How much further a shot flies over ground that is ready. It asks at the same spots of its flight however far one step takes it, or a fast shot
    /// would meet somebody beyond the edge whom a slower one never comes to. So a gap between two of those spots stops neither, wherever a step ends.
    /// </summary>
    private float OverGround(in Shot shot, float far)
    {
        if (far <= 0) return 0;
        // The spot of those that it passed last, which was ready then.
        float passed = MathF.Floor(shot.Gone / Asks) * Asks - shot.Gone, left = shot.Attack.Reach - shot.Gone, asked = passed;
        if (!ReadyAt(shot, passed))
        {
            // The ground has gone since. If that is only what lies behind it, it flies on.
            if (!ReadyAt(shot, 0)) return 0;
            asked = 0;
        }
        for (float next = passed + Asks; asked < far; next += Asks)
        {
            float on = MathF.Min(next, left);
            if (ReadyAt(shot, on))
            {
                asked = on;
                continue;
            }
            // Somewhere between the two. As long as this step doesn't come to it, the shot flies on.
            for (int halved = 0; halved < Halves; halved++)
            {
                float half = (asked + on) / 2;
                if (ReadyAt(shot, half)) asked = half;
                else on = half;
            }
            return Math.Clamp(asked, 0, far);
        }
        return far;
    }

    private bool ReadyAt(in Shot shot, float on) => roster.IsReady(new Spot(shot.Place, shot.At + shot.Way * on));

    /// <summary>
    /// What a shot meets first on so much more of its way, or null when nothing is in it. It harms nobody and moves no shot. Like
    /// <see cref="Meets(ActorId, Attack, Vector3, ActorId?, List{ActorId})"/> it is for a game that keeps its shots itself, and whoever
    /// isn't here is never met.
    /// </summary>
    /// <param name="shot">The shot, where it is now. It doesn't have to be one of <see cref="Shots"/>.</param>
    /// <param name="far">How much further it flies, in metres.</param>
    public Meeting? Meets(in Shot shot, float far) => Meets(shot, far, null, out _);

    private Meeting? Meets(in Shot shot, float far, Nearly? nearly, out SpatialHit wall)
    {
        ArgumentNullException.ThrowIfNull(shot.Attack);
        wall = default;
        // What it is going through hides everything until it is out.
        float inside = shot.Inside;
        if (inside > 0 && far <= inside) return null;
        far -= inside;
        float girth = shot.Attack.Girth;
        Vector3 from = roster.InScene(shot.Place, shot.At) + shot.Way * inside, to = from + shot.Way * far;
        float free = barriers.Clear(shot.Attack.As, from, to, out wall), first = wall.Present ? free / far : 1;
        ActorId? met = null;
        Breakable? thing = null;
        roster.Near(shot.Place, (from + to) / 2, far / 2 + girth, near);
        foreach (Standing standing in near.All)
        {
            if (standing.Who == shot.By || standing.Fate is Fate.Dead or Fate.Removed) continue;
            if (Enters(from, to, standing.Feet, standing.Body, girth) is not float at || at >= first) continue;
            if (shot.Attack.IsHarmful && rules.Spares(shot.By, standing.Who))
            {
                nearly?.Notes(Of(standing, shot.Place, Kept.Spared));
                continue;
            }
            (first, met) = (at, standing.Who);
        }
        breakables.Clear();
        rules.Breakables(shot.Place, (from + to) / 2, far / 2 + girth, breakables);
        foreach (Breakable breakable in breakables)
            // A sealed doorway may stand in the very wall that stops the shot.
            if (shot.Broken?.Contains(breakable.Key) is not true && Enters(from, to, breakable.Min - new Vector3(girth), breakable.Max + new Vector3(girth)) is float at && at <= first)
                (first, met, thing) = (at, null, breakable);
        if (nearly is not null) NotePassed(nearly, shot, from, first * far, met);
        return thing is null && met is null && !wall.Present ? null : new Meeting(met, thing, inside + first * far);
    }

    /// <summary>A way as the striker sees it, in the directions of the scene.</summary>
    private static Vector3 Turned(Vector3 way, Vector3 aim, float yaw)
    {
        Vector3 ahead = Facing.Forward(Facing.Yaw(aim, yaw)), right = new(-ahead.Z, 0, ahead.X);
        return right * way.X + Vector3.UnitY * way.Y + ahead * way.Z;
    }

    /// <param name="who">Who struck.</param>
    /// <param name="attack">With what.</param>
    /// <param name="met">Whom.</param>
    /// <param name="place">Where, for what is noted.</param>
    /// <param name="nearly">What is noted of it.</param>
    /// <param name="way">Which way the weapon went.</param>
    /// <param name="far">From how far away it came.</param>
    /// <param name="up">What is kept up, if it is a beat of that.</param>
    private void Land(ActorId who, Attack attack, ActorId met, string place, Nearly? nearly, Vector3 way, float far, Upheld? up = null)
    {
        // The blow may take them out of here.
        Standing stood = nearly is null ? default : StandingOf(met);
        string? named = nearly is null ? null : Name(met);
        Blow? blow = rules.BlowOf(who, attack, met, out string? why);
        bool again = up?.Has(met) ?? false;
        double lost = Does(who, attack, met, blow, way, far, ref why, up);
        if (lost < 0) nearly?.Refused(Of(stood, place, Kept.ByTheRules), why);
        else if (nearly is not null && up is not null) up.Notes(nearly, met, named!);
        else if (nearly is not null)
        {
            nearly.Met.Add(met);
            nearly.Struck.Add(new(named!, lost));
        }
        // Of what is kept up it is told once, and not at every beat.
        if (up is null || (lost < 0 ? up.Misses(met) : !again)) Tell(who, lost < 0 ? new News(NewsKind.Missed, met) : new News(NewsKind.Landed, met, lost));
    }

    /// <summary>What a blow or a blast does to somebody it has met, and what that begins for those who are after them.</summary>
    private double Does(ActorId who, Attack attack, ActorId met, in Blow? blow, Vector3 way, float far, ref string? why, Upheld? up = null)
    {
        double most = who != met && On(met) is not null && roster.TryGet(met, out Actor? pressedOn) ? harm.HealthOf(pressedOn)?.MaximumValue ?? 0 : 0;
        double lost = blow is not Blow does ? -1
            : rules.Steps is HitSteps<BlowAt> steps && roster.TryGet(met, out Actor? struck) ? Goes(steps, new(who, attack, met), struck, does, way, far, up?.Has(met) ?? false, out why) : harm.Hurt(met, does).Amount;
        // What they have been spared of isn't something that has met them.
        double all = lost < 0 || up is null ? lost : up.Takes(met, lost);
        if (pressed.Count > 0 && who != met) Presses(who, met, lost > 0 ? all : lost, most);
        return lost;
    }

    /// <summary>A blast has reached somebody. It goes the same road as a blow, and whoever it belongs to hears of it, if it belongs to anybody.</summary>
    internal double Lands(ActorId? by, Attack attack, ActorId met, in Blow? blow, Vector3 way, float far, ref string? why)
    {
        double lost = Does(by ?? ActorId.Nobody, attack, met, blow is Blow does ? does with { By = does.By ?? by } : null, way, far, ref why);
        if (by is ActorId who && who != met) Tell(who, lost < 0 ? new News(NewsKind.Missed, met) : new News(NewsKind.Landed, met, lost));
        return lost;
    }

    /// <summary>The road from a hit to a wound. Returns how much health it took, or -1 when they were missed after all.</summary>
    private double Goes(HitSteps<BlowAt> steps, in BlowAt of, Actor struck, in Blow blow, Vector3 way, float far, bool again, out string? why)
    {
        why = null;
        if (steps.Harm is not null) throw new InvalidOperationException("Harm is done by Harm alone here. A step before or after it can change how much, or answer to it.");
        if (!harm.May(of.Met, struck, blow)) return 0;
        Impact<BlowAt> hit = new() { Of = of, Harm = blow.Amount, Way = way, Push = of.With.Push * of.With.Force, Heavy = of.With.Heavy, Distance = far, Again = again };
        bool may = steps.May(ref hit);
        why = hit.Why;
        if (!may) return -1;
        if (!struck.TryGet(out Doing? doing)) struck.Add(doing = new Doing());
        if (!doing.IsDriven) doing.Drives(ledger.Line(of.Met));
        rules.Guards(ref hit, struck, doing);
        // Asked now, because the harm may take them out of here.
        ReelValues reels = rules.ReelsOf(of.Met, struck);
        steps.UntilHarm(ref hit);
        if (hit.Turned < 1)
        {
            HarmDone done = harm.Hurt(of.Met, blow with { Amount = hit.Harm }, may: true);
            (hit.Lost, hit.Fells) = (done.Amount, done.WentDown || done.Died);
        }
        steps.HarmIsDone(ref hit);
        steps.AfterHarm(ref hit, doing, reels);
        // The ledger alone says who is down, and by now it has. A fall that the game wants without that is refused.
        bool loses = doing.Takes(hit is { Does: HitDoes.Fall, Fells: true } ? HitDoes.Nothing : hit.Does, hit.Moves, reels);
        if (loses) Tell(of.Met, new News(NewsKind.BrokeOff, of.By == ActorId.Nobody ? null : of.By));
        why = hit.Why;
        return hit.Turned < 1 ? hit.Lost : -1;
    }

    /// <summary>Tells whatever mind drives them now, wherever they are.</summary>
    private void Tell(ActorId who, in News news)
    {
        if (roster.TryGet(who, out Actor? actor) && actor.TryGet(out IMind? mind)) mind.Told(news);
    }

    private Standing StandingOf(ActorId who) => roster.StandingOf(who);
    internal Vector3 StartOf(ActorId who, Attack attack, in Standing own) => rules.OriginOf(who, attack, in own) ?? DefaultStartOf(attack, in own);
    internal static Vector3 DefaultStartOf(Attack attack, in Standing own) => own.Feet + Vector3.UnitY * (own.Body.Height * attack.Starts);

    /// <summary>How far along a line it comes to the skin of somebody, from 0 to 1, or null when it goes by. A body is round, and as thick a shot as this touches it sooner.</summary>
    private static float? Enters(Vector3 from, Vector3 to, Vector3 feet, BodySize body, float girth)
    {
        float low = feet.Y - girth, high = feet.Y + body.Height + girth, rises = to.Y - from.Y, enters = 0, leaves = 1;
        if (MathF.Abs(rises) >= .000001f)
        {
            float one = (low - from.Y) / rises, other = (high - from.Y) / rises;
            (enters, leaves) = (MathF.Max(0, MathF.Min(one, other)), MathF.Min(1, MathF.Max(one, other)));
        }
        else if (from.Y < low || from.Y > high) return null;
        Vector2 way = new(to.X - from.X, to.Z - from.Z), start = new(from.X - feet.X, from.Z - feet.Z);
        float round = body.Radius + girth, far = way.Length();
        if (far < .000001f) return start.Length() <= round && enters <= leaves ? enters : null;
        way /= far;
        // From where the line comes nearest to the middle it is as far back to the skin as this.
        float nearest = -Vector2.Dot(start, way), beside = (start + way * nearest).LengthSquared(), back = round * round - beside;
        if (back < 0) return null;
        back = MathF.Sqrt(back);
        (enters, leaves) = (MathF.Max(enters, (nearest - back) / far), MathF.Min(leaves, (nearest + back) / far));
        return enters <= leaves ? enters : null;
    }

    /// <summary>How far along a line it enters a box, from 0 to 1, or null when it goes by.</summary>
    private static float? Enters(Vector3 from, Vector3 to, Vector3 min, Vector3 max)
    {
        float enters = 0, leaves = 1;
        for (int axis = 0; axis < 3; axis++)
        {
            float start = from[axis], way = to[axis] - start;
            if (MathF.Abs(way) < .000001f)
            {
                if (start < min[axis] || start > max[axis]) return null;
                continue;
            }
            float first = (min[axis] - start) / way, second = (max[axis] - start) / way;
            (enters, leaves) = (MathF.Max(enters, MathF.Min(first, second)), MathF.Min(leaves, MathF.Max(first, second)));
            if (enters > leaves) return null;
        }
        return enters;
    }
}
