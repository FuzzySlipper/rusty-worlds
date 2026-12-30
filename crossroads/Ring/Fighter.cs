using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>
/// One enemy in the ring: where he stands, which blow he picks and when, and what comes of it. What he is at is Worlds' <see cref="Doing"/>, his blow at you with
/// how he turns and comes in is Worlds' <see cref="Lunge"/>, and what a hit does to him comes from Worlds' road (<see cref="RingFight.Steps"/>).
/// </summary>
/// <param name="fight">The fight he is in, which knows where you are and whose turn it is.</param>
/// <param name="number">1 for the first one.</param>
/// <param name="behind">Whether he goes for your back.</param>
/// <param name="seed">What his dice begin with, so that the same fight goes the same way.</param>
internal sealed partial class Fighter(RingFight fight, int number, bool behind, uint seed, string? kind = null)
{
    /// <summary>How far he may be from where he wants to threaten from, and how far off his facing you may be when he begins a blow, in metres and radians.</summary>
    private const float Near = .12f, Faces = .6f;

    /// <summary>How long he staggers, flinches and lies, in seconds, and how long a push takes. A jolt is only drawn, over whatever he is at.</summary>
    internal const float Staggered = .9f, Flinches = .3f, Lies = 3, Pushed = .15f, Jolts = .15f;

    /// <summary>He doesn't flinch again so soon after the last time, in seconds, or quick cuts would hold him for ever. One who weighs several men doesn't stagger from a single blow.</summary>
    private const float FlinchesAgain = 1, StandsFrom = 3;

    /// <summary>How near he lets another of them come, in metres from one middle to the other.</summary>
    private const float Room = 1.5f;

    // Everything he decides goes through here: what is on his list and what it is worth is the ring's (ByTheDice), and how he chooses is Worlds'. A spellsword's left hand chooses for itself.
    private readonly Dice dice = new(seed);
    private Chooser<Situation> Mind => mind ??= new(ByTheDice.For(Kind), ByTheDice.Values, dice);
    private Chooser<Situation>? mind;
    private Chooser<Situation> LeftHand => leftHand ??= new(ByTheDice.LeftHand, ByTheDice.Values, dice);
    private Chooser<Situation>? leftHand;

    private float wait = 1 + .6f * number;
    private Seen? now;

    // The weapon has met you, and your guard has until the hit point to be up.
    private (bool Blade, float Ahead, float Aside, double At)? met;

    // His guard: when he raises it in this wait, how long he keeps it up, how soon he answers a blow of yours with it, and his breath.
    private float raisesAt = -1, keepsUp, answersIn = -1;
    private readonly Breath breath = new();
    private readonly Doing doing = new() { Guard = new() };
    internal Doing Doing => doing;

    /// <summary>Left-hand spells of a spellsword, driven by <see cref="Casting"/> alongside his right-hand sword.</summary>
    internal Doing SpellDoing { get; } = new();
    internal Doing ActiveSpellDoing => Kind.Casts ? doing : SpellDoing;
    internal bool IsSpellsword => Kind.Name == RingValues.Spellsword;
    private float boltWait = 1.4f;

    /// <summary>Whether he was made as one who casts.</summary>
    internal bool IsMage { get; } = (kind is not null ? Kind.All[kind] : fight.Values.FoeOf(number).Kind).Casts;

    /// <summary>The same one in the same place, who has done nothing yet.</summary>
    internal Fighter Anew()
    {
        Fighter one = new(fight, number, behind, dice.State);
        one.Stand(Feet, Yaw);
        return one;
    }

    private bool wasFree = true;
    private float lay;
    private Guard OwnGuard => doing.Guard!;
    private RaisedGuard raised;
    private int revision = -1;

    // How much longer he drew back for somebody who didn't see him, and which way his shot goes.
    private float longer;
    private Vector3 shoots;
    private float blending;
    private WeaponArm was;

    /// <summary>His values: those of the blow while it lasts, and else as the sliders have them.</summary>
    internal FoeValues Values => now?.Foe ?? Mine;
    private FoeValues Mine
    {
        get
        {
            // He stays of his own sort until he is made anew, for one who casts and one who strikes go by different clocks.
            FoeValues chosen = fight.Values.FoeOf(number);
            return chosen.Kind.Casts == IsMage ? mine = chosen : mine;
        }
    }

    private FoeValues mine = kind is not null ? fight.Values.Read(kind) : fight.Values.FoeOf(number);

    /// <summary>Whether the sliders have him of the other sort now, one who casts or one who strikes, and he is at no blow that he would still finish.</summary>
    internal bool IsAnother => now is null && fight.Values.FoeOf(number).Kind.Casts != IsMage;

    internal Kind Kind => Values.Kind;
    internal int Number => number;
    internal Vector3 Feet { get; private set; }

    /// <summary>How high a leap has him now, in metres.</summary>
    internal float Rise => doing.Lunging.Rise;
    internal float Yaw { get; private set; }

    /// <summary>What he is at. It is the one truth about him: what is drawn follows it and never decides.</summary>
    internal DoingIs Is => doing.Is;

    /// <summary>Whether his arm is back and waits there, before he strikes.</summary>
    internal bool Holds => doing.IsHeld;
    internal bool DrawsBack => doing.IsUnderWay && Is != DoingIs.Strike;

    /// <summary>How far his arm has come back since his weapon was turned aside, from 0 to 1, or null if it wasn't.</summary>
    internal float? Opened => now is null && doing.IsOpen ? Swing.Eased((doing.Over - .5f) / .5f) : null;

    /// <summary>What his guard is at.</summary>
    internal GuardIs GuardIs => OwnGuard.Does;

    /// <summary>How long he has been at it, in seconds.</summary>
    internal float Into => Is != DoingIs.Down ? doing.Lasted : Has ? MathF.Min(IsMage ? lay : doing.Lasted, StaysDown) : IsMage ? lay : doing.Lasted;

    // With a heart nobody gets up again, so he is drawn as he lies just before he would.
    private const float StaysDown = Lies - .6f;

    /// <summary>What he keeps up, or null.</summary>
    internal KeptUp? KeptUp => Kind.HasSpells ? fight.Spells?.KeptUpBy(this) : null;

    /// <summary>Whether he gathers a spell or keeps one up, so that it could be taken from him.</summary>
    private bool AtASpell => Kind.HasSpells && (ActiveSpellDoing.IsUnderWay || ActiveSpellDoing.Is == DoingIs.Keeping);

    /// <summary>The spell he is at, and how much of its warning is over, from 0 to 1. After it has left his hand it is null.</summary>
    internal (string Name, float Share)? Spell => Kind.HasSpells && ActiveSpellDoing is { IsUnderWay: true, Attack: Attack spell } sd ? (spell.Name, Math.Clamp(sd.Into / MathF.Max(.01f, spell.WindUp), 0, 1)) : null;
    internal Seen? UnderWay => now;

    /// <summary>His blow now, or the one before while he is at none.</summary>
    internal Seen? Last { get; private set; }

    /// <summary>How far his weapon is drawn, from the middle of him.</summary>
    internal float Drawn => now?.Curve.Drawn ?? (Kind.Casts ? 0 : Mine.Curves[Kind.Blows[0]].Drawn);
    internal int Bore { get; private set; }

    /// <summary>Which way he was last struck, and how long ago, which is what the flinch and the fall are drawn by.</summary>
    internal Vector3 Thrown { get; private set; }
    internal float SinceStruck { get; private set; } = 100;
    internal bool Stands => Is != DoingIs.Down && !IsOut;

    /// <summary>What your side of it knows of him: whether you know about him, whether he waits for his turn, and whether he has shot at you before.</summary>
    internal Threat Threat { get; } = fight.Pressure.Adds();

    /// <summary>In how long his blow would hurt you, or his shot if it is meant to, or null. For a shot it is known from when he has settled where it goes.</summary>
    internal float? HurtsIn
    {
        get
        {
            if (Kind.Casts) return fight.Casting?.HurtsIn(this);
            float? blow = now is null ? null : !Kind.Shoots ? HitsIn : now.Shot is { Spared: null } aimed ? HitsIn + Vector3.Distance(aimed.Aim, Muzzle) / Values.Flies : null;
            if (!IsSpellsword) return blow;
            float? spell = fight.Casting?.HurtsIn(this);
            return blow is float b && spell is float s ? MathF.Min(b, s) : blow ?? spell;
        }
    }

    /// <summary>What he is at in a word, and how much of it is over, from 0 to 1.</summary>
    internal (string Is, float Over) State => Bout != Bout.Fights && Is == DoingIs.Free ? (Bout.ToString().ToLowerInvariant(), 0) : (Words.Of(doing), Is == DoingIs.Guard && GuardIs == GuardIs.Up ? Math.Clamp(Into / MathF.Max(.001f, keepsUp), 0, 1) : IsMage && Is == DoingIs.Down ? Math.Min(1, lay / Lies) : doing.Over);
    internal Vector3 Ahead => Facing.Forward(Yaw);

    /// <summary>How long his blow has been going, from the start of the warning, and how long until its hit point.</summary>
    internal double BlowInto => doing.IsUnderWay ? doing.Into : 0;
    internal float? HitsIn => now is null ? null : now.Foe.HitsAt - (float)BlowInto;

    /// <summary>How he stands now, for his blow.</summary>
    private Striker Stance => new(Feet, Yaw, Rise);

    internal void Stand(Vector3 feet, float yaw) => (Feet, Yaw) = (feet, yaw);

    /// <summary>When what he is at ends, or he commits himself, if that is sooner. He does both at exactly their moment, so that you always have all of your time.</summary>
    internal float Until => MathF.Min(doing.Until, Is != DoingIs.Guard ? float.PositiveInfinity : GuardIs switch
    {
        GuardIs.Rising => As.Values.Rises - Into,
        GuardIs.Falling => As.Values.Falls - Into,
        _ => MathF.Min(keepsUp - Into, OwnGuard.Until(How())),
    });

    /// <summary>When his blow has to be asked again. In a strike that is sooner, for the weapon is fast.</summary>
    internal float Asks => MathF.Min(MathF.Min(Lunging.Until(doing), ThinksIn), HeartAsks);

    internal void Step(float seconds)
    {
        if (Is != DoingIs.Free) Threat.LetsGo();
        mind?.Step(seconds);
        leftHand?.Step(seconds);
        if (Thinks) Watches(seconds);
        SinceStruck += seconds;
        blending = MathF.Max(0, blending - seconds);
        if (Has && Hearts(seconds)) return;
        if (Kind.Casts)
        {
            Casts(seconds);
            return;
        }
        // His guard may be down or broken by the end of this.
        DoingIs at = Is;
        // The fight cuts its time at his moments, so there is never any left over.
        DoingStep step = doing.Step(seconds);
        Move(doing.Goes());
        if (Kind.Guards && !OwnGuard.IsUp) breath.Rests(seconds, HisBreath);
        Guards(seconds);
        // Whoever has leapt comes down again when the blow is over, or was broken off.
        if (now is null) doing.Lunging.ComesDown(seconds);
        switch (at)
        {
            case DoingIs.Free:
                if (Thinks) Answers(seconds);
                else Prowl(seconds);
                break;
            case DoingIs.Warning or DoingIs.Committed:
                Draws(seconds);
                // He may have given up a shot.
                if (now is null) break;
                Notes(0);
                doing.Next();
                break;
            case DoingIs.Strike:
                Draws(seconds);
                float into = doing.IntoStrike, reaches = now!.Curve.Reaches(into);
                Notes(reaches);
                if (now.Came == Came.UnderWay && !Kind.Shoots) Meets(into);
                if (!step.Hits) break;
                if (Kind.Shoots)
                {
                    fight.Looses(this, now, Muzzle, shoots);
                }
                else if (now.Came == Came.UnderWay) Misses();
                if (doing.IsOpen) (was, blending) = (ArmDrawn(), fight.Values.Blends);
                now = null;
                doing.Next();
                break;
            case DoingIs.Recovery when step.Ends:
                Waits();
                doing.Next();
                break;
            case DoingIs.Guard:
                Turns(seconds);
                if (Is != DoingIs.Guard || GuardIs != GuardIs.Up) break;
                if (Thinks) AnswersGuarding();
                if (Is != DoingIs.Guard || GuardIs != GuardIs.Up || Into < keepsUp - 1e-6f) break;
                OwnGuard.Release();
                Guards(0);
                break;
            case DoingIs.Flinch or DoingIs.Stagger:
                doing.Next();
                break;
            case DoingIs.Down when step.Ends:
                (Bore, wait) = (0, 1);
                doing.Next();
                if (IsSpellsword) fight.Casting?.GetsUp(this);
                break;
        }
        if (IsSpellsword) SpellswordCasts(seconds);
    }

    /// <summary>A spellsword's left hand: casts bolts and raises a spell shield alongside his right-hand sword when two hands are on, or only while free when off.</summary>
    private void SpellswordCasts(float seconds)
    {
        if (fight.Casting is not Casting casting || !Stands) return;
        bool blocked = Is is DoingIs.Flinch or DoingIs.Stagger || doing.IsOpen;
        bool busyWithSword = !fight.Values.TwoHands && (Is != DoingIs.Free || GuardUp > 0);
        if (Shields(seconds, blocked || busyWithSword)) return;
        if (SpellDoing.IsActing) return;
        boltWait -= seconds;
        if (blocked || busyWithSword || boltWait > 0) return;
        Vector3 to = (fight.You - Feet) with { Y = 0 };
        float far = to.Length();
        if (far < .01f || !fight.Free(Middle, fight.YourMiddle) || fight.InLine(this) is not null) return;
        float off = MathF.IEEERemainder(Facing.Yaw(to) - Yaw, MathF.Tau);
        if (MathF.Abs(off) > Faces) return;
        if (!fight.Pressure.HasTurn(Threat, casting.WouldHurtIn(this, Casting.Bolt), -boltWait, Values.BoltWaits + Values.WaitsLonger / 2, fight.Coming())) return;
        bool unseen = fight.Unseen(this);
        if (Thinks)
        {
            LeftReasons.Values = HowHeChooses;
            LeftReasons.Ends();
            LeftReasons.Look(LooksAtYou(far, sees: true));
            if (LeftReasons.Chosen is not Act { Spell: not null })
            {
                // He keeps it, and thinks of it again in a moment.
                boltWait = .4f;
                return;
            }
        }
        if ((Thinks ? Casting.Bolt : Chooses(LeftHand, After.HisWait).Spell) is not string bolt || !casting.Begins(this, bolt)) return;
        WhyWithHisLeftHand = Thinks ? Explains ? LeftReasons.Why() : null : Because(LeftHand);
        boltWait = MathF.Max(0, Mine.BoltWaits + Mine.WaitsLonger * Dice());
        fight.Tell(unseen ? "casts behind" : "casts", this);
    }

    /// <summary>
    /// One who casts. What he is at goes by the clock of Worlds' strikes (<see cref="Casting"/>), which has moved on already. Here he only chooses, turns and walks.
    /// </summary>
    private void Casts(float seconds)
    {
        Move(doing.Goes());
        bool free = Is == DoingIs.Free;
        if (Is == DoingIs.Down)
        {
            if ((lay += seconds) < Lies || Has) return;
            (lay, Bore) = (0, 0);
            fight.Casting?.GetsUp(this);
            return;
        }
        if (free && !wasFree) Waits();
        wasFree = free;
        if (Shields(seconds)) return;
        if (free && Thinks) Answers(seconds);
        else if (free) Prowl(seconds);
        // He turns with his beam, which goes after you slowly.
        else if (KeptUp is { With.Name: Casting.Beam } beam) Yaw = Facing.Yaw(beam.Way, Yaw);
        else if (Is == DoingIs.Warning) (Yaw, _) = doing.Lunging.InWarning(Yaw, Facing.Yaw((fight.You - Feet) with { Y = 0 }, Yaw), Values.Turning, seconds);
    }

    /// <summary>
    /// When a spell of yours comes at him he may raise his shield, if he isn't at something else, and keeps it up until a moment after that is over. The dice are thrown once
    /// for each of yours. Returns whether he has begun it now.
    /// </summary>
    private bool Shields(float seconds, bool blocked = false)
    {
        if (fight.Casting is not Casting casting) return false;
        Doing sd = ActiveSpellDoing;
        bool threatens = casting.YoursThreatens(this);
        safe = threatens ? 0 : safe + seconds;
        if (Casting.KeepsUp(sd) == Casting.Shield)
        {
            if (Kind.Casts) Turns(seconds);
            if (safe > ShieldStays) casting.Ends(this);
        }
        if (!threatens) (threw, coming) = (false, 0);
        // If he goes by what he sees, he has to look at you while it comes, and for long enough. Otherwise it is enough that you see him.
        if (threatens && Thinks && watches) coming += seconds;
        if (Thinks ? !watches || coming < Mine.Thinks.Sees - 1e-6f : fight.Unseen(this)) return false;
        if (!threatens || threw || blocked || sd.IsActing || (Kind.Casts && Is != DoingIs.Free)) return false;
        threw = true;
        if (Chooses(Kind.Casts ? Mind : LeftHand, After.YourSpell).Spell is not string shield || !casting.Begins(this, shield)) return false;
        if (Kind.Casts) whyHeActs = Because(Mind);
        else WhyWithHisLeftHand = Because(LeftHand);
        fight.Tell("raises his shield", this);
        return true;
    }

    // For how long nothing of yours has come at him, whether he has thrown the dice for what does, and for how long he keeps his shield up after it.
    private float safe;
    private bool threw;
    private const float ShieldStays = .4f;

    /// <summary>The fireball, the beam or the bolt, once he has the turn. All of them wait for that as a blow does, because a burst that is meant to miss would burn you all the same.</summary>
    private void Begins()
    {
        // The dice are thrown once for each spell, however long he waits for his turn.
        if (spell is null) (spell, whyTheSpell) = (Chooses(Mind, After.HisWait).Spell!, Because(Mind));
        if (fight.Casting is not Casting casting || !fight.Pressure.HasTurn(Threat, casting.WouldHurtIn(this, spell), -wait, Values.Waits + Values.WaitsLonger / 2, fight.Coming())) return;
        bool unseen = fight.Unseen(this);
        if (!casting.Begins(this, spell)) return;
        (spell, whyHeActs, whyTheSpell) = (null, whyTheSpell, null);
        fight.Tell(unseen ? "casts behind" : "casts", this);
    }

    private string? spell;

    /// <summary>He lets go of his guard, if he has it up, because he is at something else from now on.</summary>
    private void Staggers()
    {
        OwnGuard.Release();
        doing.Takes(HitDoes.Stagger, default, Reels);
    }

    /// <summary>How long he will wait for his next blow, now that one is over. It only counts down while he is free.</summary>
    private void Waits()
    {
        // What he drew back longer comes off it, so that no fewer blows fall.
        wait = MathF.Max(0, Mine.Waits + Mine.WaitsLonger * Dice() - longer);
        if (Wavers) wait *= ShiesFor;
        longer = 0;
        if (Thinks)
        {
            (wait, borrowed, fresh, raisesAt) = (wait + borrowed, 0, true, -1);
            return;
        }
        // And whether he raises his guard in it, and when.
        raisesAt = Chooses(Mind, After.ADeed).Name == ByTheDice.Guard ? wait * (.3f + .6f * Dice()) : -1;
        whyHeWaits = Because(Mind);
    }

    /// <summary>Something has happened, and he chooses what he does about it.</summary>
    private Deed Chooses(Chooser<Situation> with, After after)
    {
        // A slider may have made another kind of him.
        if (with == mind) with.List = ByTheDice.For(Mine.Kind);
        with.Happens();
        with.Look(new(Mine, after, fight.Only is Blow only && Mine.Kind.Blows.Contains(only) ? only : null));
        return (Deed)with.Chosen!;
    }

    // What he has decided is often done later, and he may decide something else meanwhile. So each thing keeps its own reason, but only while somebody follows him.
    private string? Because(Chooser<Situation> with) => Explains ? with.Why() : null;
    private string? whyHeWaits, whyHeAnswers, whyTheSpell, whyHeActs;

    /// <summary>Whether somebody follows him and wants to know why. It changes nothing that he does.</summary>
    internal bool Explains { get; set; }

    /// <summary>Why he does what he does now, or waits, for whoever follows him. Null if nobody did when he decided it.</summary>
    internal string? Why => Is != DoingIs.Free ? whyHeActs : whyHeWaits is string waits && raisesAt >= 0 ? $"the guard comes in this wait, {waits}" : whyHeWaits;
    internal string? WhyWithHisLeftHand { get; private set; }

    /// <summary>You have begun a blow. While he is free he may answer it with his guard, and one that is up stays up for it.</summary>
    internal void SeesYourBlow()
    {
        FoeGuard his = Values.Guard;
        if (!Kind.Guards || Thinks || fight.Unseen(this)) return;
        float takes = fight.Yours.Warning;
        if (OwnGuard.IsUp) keepsUp = MathF.Max(keepsUp, (GuardIs == GuardIs.Up ? Into : 0) + takes + .1f);
        else if (Is == DoingIs.Free && Vector3.Distance(Feet, fight.You) < fight.Values.Yours.Reach + .5f && Chooses(Mind, After.YourBlow).Name == ByTheDice.Guard) (answersIn, whyHeAnswers) = (MathF.Max(0, MathF.Min(.1f, takes - his.Rises)), Because(Mind));
    }

    /// <summary>What his guard does to a blow of yours that meets him. It holds from as far up as yours does, and only in front of him.</summary>
    internal Guarded Guards(ref Exchange of, out GuardedBlow blow)
    {
        FoeGuard his = Values.Guard;
        GuardNow now = How();
        blow = OwnGuard.Meets(now, Guard.Off(Feet, Ahead, fight.You), of.Hard ? his.CostsHard : his.Costs);
        if (blow.Usual == GuardMet.Down)
        {
            if (OwnGuard.IsUp) GuardFails();
            return Guarded.Down;
        }
        WeaponArm drawn = ArmDrawn();
        Guarded guarded = fight.Rules.Settles(OwnGuard, now, ref blow, ref of, breath, HisBreath);
        if (guarded is not (Guarded.Stopped or Guarded.Aside)) GuardFails();
        if (guarded is Guarded.Stopped or Guarded.Broke) fight.Stops.Add(new(0, Number, of.Blow, of.Hard, blow.Tired, blow.Up, blow.Costs, blow.Breaks, of.OpensFor));
        // He is driven back a little, and it is seen that the blow went no further.
        if (blow.Stops > 0) (Thrown, SinceStruck) = (-Ahead, 0);
        if (!blow.Breaks) return guarded;
        (was, blending) = (drawn, fight.Values.Blends);
        Staggers();
        return guarded;
    }

    /// <summary>How far up his guard is, from 0 to 1, and whether it stops a blow now.</summary>
    internal float GuardUp => OwnGuard.Height;
    internal bool GuardCounts => OwnGuard.Counts(As.Values);

    /// <summary>Whether his hands are up as they only are for the first moments of a guard.</summary>
    internal bool AtFirst => GuardUp > 0 && OwnGuard.Up < As.AtFirstFor;

    /// <summary>His guard as the game has it, asked by the same question as yours, whenever he raises it and when a slider has moved.</summary>
    private ref readonly RaisedGuard As
    {
        get
        {
            if (revision != fight.Values.Revision) Raised();
            return ref raised;
        }
    }

    private void Raised()
    {
        FoeGuard his = Mine.Guard;
        GuardValues yours = fight.Values.Guard;
        // He guards no more once he is out of breath, until half of it is back. At the flat cost of before, only the blows he stopped cost him anything.
        raised = fight.Rules.Raised(Number, Mine.Kind.Holds, yours with
        {
            Rises = his.Rises, Falls = his.Rises, Least = 0, Covers = his.Covers, Holds = yours.FromStart >= 1 ? 0 : his.Holds, Grace = his.Grace, Grows = his.Grows, Again = his.Breath / 2,
        });
        revision = fight.Values.Revision;
    }

    // His guard costs him breath by the same rule as yours does you, with his own values.
    private BreathValues HisBreath => fight.Values.Breath with { Most = Mine.Guard.Breath };
    private GuardNow How() => new() { Values = As.Values, Breath = breath.Left(HisBreath), Forbidden = As.Forbids is not null };

    /// <summary>His guard goes on for so long. What it is at then is what he does, unless he is at something else.</summary>
    private void Guards(float seconds)
    {
        if (!Kind.Guards) return;
        doing.GuardTakes = IsSpellsword && fight.Values.TwoHands ? Hands.Right : Hands.Both;
        bool was = OwnGuard.IsUp;
        WeaponArm drawn = ArmDrawn();
        GuardStep step = doing.Guards(seconds, How());
        if (step.Spends > 0 || was && As.Values.FromStart >= 1) breath.Spend(step.Spends, HisBreath);
        else if (was) breath.Rests(seconds, HisBreath);
        if (step.Broke) (this.was, blending) = (drawn, fight.Values.Blends);
        // One that has broken isn't held any more either.
        if (!OwnGuard.IsUp) OwnGuard.Release();
    }

    private void RaisesGuard(float lasts)
    {
        (raisesAt, answersIn, keepsUp) = (-1, -1, lasts);
        Raised();
        OwnGuard.Press();
        Guards(0);
        if (!OwnGuard.IsUp) OwnGuard.Release();
    }

    /// <summary>Between two blows he turns to you, keeps his distance and his place, and strikes once he has waited long enough, faces you and has the turn.</summary>
    private void Prowl(float seconds)
    {
        wait -= seconds;
        if (answersIn >= 0 && (answersIn -= seconds) <= 0)
        {
            whyHeActs = whyHeAnswers;
            RaisesGuard(MathF.Max(Values.Guard.Lasts, fight.Yours.Warning));
            return;
        }
        Vector3 to = (fight.You - Feet) with { Y = 0 };
        float far = to.Length(), off = Turns(seconds);
        if (far < .01f) return;
        bool sees = fight.Free(Middle, fight.YourMiddle);
        float wants = far - Values.Threatens - Shies, pace = Kind.Pace * seconds;
        Vector3 at = Feet, way = to / far, beside = new(-way.Z, 0, way.X);
        if (MathF.Abs(wants) > Near) Move(way * Math.Clamp(wants, -pace, pace));
        if (raisesAt >= 0 && wait <= raisesAt)
        {
            whyHeActs = whyHeWaits;
            RaisesGuard(Values.Guard.Lasts);
            return;
        }
        // Round what is in his way he goes to the side, and so he does round you to your back, and away from another of them.
        if (!sees && Vector3.DistanceSquared(at, Feet) < 1e-8f) Move(beside * pace);
        else if (Aside(way, beside) is not 0 and float side) Move(beside * (side * pace));
        Threat.LetsGo();
        if (wait > 0 || !sees || wants > .3f || MathF.Abs(off) > Faces) return;
        if (IsSpellsword && !fight.Values.TwoHands && SpellDoing.IsActing) return;
        bool unseen = fight.Unseen(this);
        if ((Kind.Shoots || Kind.Casts) && fight.InLine(this) is not null)
        {
            // Another of them stands in the way, so he goes to the side.
            Move(beside * pace);
            return;
        }
        if (Kind.Casts)
        {
            Begins();
            return;
        }
        FoeValues his = HisTimes();
        if (!Kind.Shoots && !fight.Pressure.HasTurn(Threat, his.HitsAt, -wait, Values.Waits + Values.WaitsLonger / 2, fight.Coming())) return;
        // One who has only one blow has always thrown for it all the same, and his fights are to stay what they were.
        if (Kind.Blows.Length == 1 && fight.Only is null) Dice();
        Blow blow = Chooses(Mind, After.HisWait).Blow!.Value;
        whyHeActs = Because(Mind);
        Begins(blow);
    }

    /// <summary>His values for a blow that he begins now. Behind you its warning is longer.</summary>
    private FoeValues HisTimes()
    {
        if (!fight.Unseen(this)) return Mine;
        // Whoever waits behind you for his turn asks in every step, so it is made once and kept.
        float warning = Mine.Warning * fight.Values.Pressure.FromBehind;
        if (fromBehind is not { } kept || !ReferenceEquals(kept.Of, Mine) || kept.His.Warning != warning) fromBehind = kept = (Mine, Mine with { Warning = warning });
        return kept.His;
    }

    private (FoeValues Of, FoeValues His)? fromBehind;

    /// <summary>He draws back for a blow.</summary>
    private void Begins(Blow blow)
    {
        bool unseen = fight.Unseen(this);
        FoeValues his = HisTimes();
        (longer, borrowed, fooled) = (his.Warning - Mine.Warning, MathF.Max(0, wait), 0);
        if (fight.Values.Varies)
        {
            BlowCurve plain = his.Curves[blow];
            his = his with { Curves = new Dictionary<Blow, BlowCurve> { [blow] = plain with { Climax = MathF.Max(plain.Drawn, plain.Climax * (.85f + .3f * Dice())), ToSide = plain.ToSide * (.7f + .6f * Dice()), Leads = plain.Leads * (.7f + .6f * Dice()) } } };
        }
        now = Last = fight.Begins(blow, his, this);
        (met, raisesAt, answersIn) = (null, -1, -1);
        doing.Begin(his.Times, IsSpellsword && fight.Values.TwoHands ? Hands.Right : Hands.Both);
        doing.Lunging.Begins(his.LungeOf(blow));
        fight.Tell(unseen ? "draws back behind" : "draws back", this);
    }

    /// <summary>Which way he goes round you, from -1 to 1 to his own right: to your back if that is his place, and else away from another who is too near.</summary>
    private float Aside(Vector3 way, Vector3 beside)
    {
        if (behind && Vector3.Dot(way, fight.Looks) is < .92f) return Vector3.Dot(beside, fight.Looks) > 0 ? -1 : 1;
        foreach (Fighter other in fight.Foes)
        {
            if (other == this || !other.Stands || number < other.Number) continue;
            Vector3 off = (Feet - other.Feet) with { Y = 0 };
            if (off.Length() < Room + Kind.Body.Radius) return Vector3.Dot(beside, off) >= 0 ? 1 : -1;
        }
        return 0;
    }

    /// <summary>Between two blows, and behind his guard, he turns to you. Returns how far off he still was.</summary>
    private float Turns(float seconds)
    {
        (Yaw, float off) = doing.Lunging.Between(Yaw, Facing.Yaw((fight.You - Feet) with { Y = 0 }, Yaw), Values.Turning, seconds);
        return off;
    }

    /// <summary>He draws back, commits himself, and comes in, as Worlds has it. A shot settles itself by the ring's own rule.</summary>
    private void Draws(float seconds)
    {
        if (Kind.Shoots)
        {
            if (now!.Committed is not null) return;
            Vector3 aim = fight.You + fight.Going * (Values.AimsAhead * MathF.Max(0, Values.HitsAt - (float)BlowInto));
            (Yaw, _) = doing.Lunging.InWarning(Yaw, Facing.Yaw((aim - Feet) with { Y = 0 }, Yaw), Values.Turning, seconds);
            if (BlowInto < Values.CommitsAt - 1e-6 || !Aims()) return;
            doing.Lunging.Stops();
            Commits();
            return;
        }
        // The one of the comparisons that follows you to the last moment.
        if (Values.Counts == Counts.AimedAtYou && doing.Lunging.IsCommitted && Is != DoingIs.Strike) (Yaw, _) = doing.Lunging.InWarning(Yaw, Facing.Yaw((fight.You - Feet) with { Y = 0 }, Yaw), Values.Turning, seconds);
        LungeStep goes = doing.Lunging.Goes(seconds, doing, Stance, new LungeTarget(fight.You, fight.Going));
        Yaw = goes.Yaw;
        if (goes.Commits) Commits();
        Move(goes.By);
    }

    private void Commits()
    {
        now!.Committed = BlowInto;
        if (fight.Log.IsOn) now.YouThen = fight.You;
        now.Began = Stance.Where(fight.You).Aside;
        fight.Tell("commits", this);
    }

    /// <summary>
    /// He settles where his shot goes, and whether it is meant to hit you. From near a miss would look silly, so there he goes on aiming until
    /// he may hit. Returns whether he has settled it.
    /// </summary>
    private bool Aims()
    {
        Vector3 muzzle = Muzzle, to = (fight.You - Feet) with { Y = 0 };
        float leaves = Values.HitsAt - (float)BlowInto, comes = leaves + to.Length() / Values.Flies;
        Fighter? between = fight.InLine(this);
        bool inLine = between is not null;
        // How long he has aimed beyond the time he needs.
        double aims = fight.Clock - now!.Started - Values.CommitsAt;
        ShotSettled settled = fight.Pressure.Settles(Threat, comes, to.Length(), aims >= Values.CommitsAt, fight.Coming());
        if (inLine || settled.AimsOn)
        {
            if (inLine && aims > 1)
            {
                if (fight.Log.IsOn) now.InTheWay = between;
                Over(Came.Lowered, 0, 0);
                Waits();
                now = null;
                doing.Stops();
                return false;
            }
            // He goes on aiming and turns with you, and asks again after a piece of a step.
            doing.Waits(1f / 120);
            return false;
        }
        Vector3 going = fight.You + fight.Going * (Values.AimsAhead * comes), aim = going + Vector3.UnitY * 1.15f;
        if (settled.Why != Spared.No)
        {
            Vector3 ahead = Vector3.Normalize(to);
            float side = WideShot.Side(ahead, fight.Going);
            if (side == 0) side = Dice() < .5f ? -1 : 1;
            aim = !fight.Unseen(this) && Dice() < .5f ? WideShot.IntoTheGround(going, ahead, side) : WideShot.PastTheEar(going, ahead, side, RingFight.Body.Radius, ear: 1.5f);
        }
        shoots = Vector3.Normalize(aim - muzzle);
        now.Shot = new(aim, Aimed.Says(settled.Why), going);
        return true;
    }

    /// <summary>Where his shot begins. It is his hand and not the end of the barrel, which is past you when you stand close.</summary>
    private Vector3 Muzzle => InTheRing(Kind.Form.Back(Blow.Shot).Hand);

    /// <summary>His shot on its way, for the look from above.</summary>
    internal void Follows(Seen seen, Vector3 at, Vector3 way)
    {
        Vector2 tip = Flat(at), hand = Flat(at - way * .7f);
        seen.Moments.Add(new(fight.Clock - seen.Started, Flat(Feet), Yaw, 0, hand, tip, Flat(fight.You), Facing.Yaw(fight.Looks), hand, hand, fight.Yours.Height, fight.Yours.Counts, fight.Yours.Tired) { Around = fight.Around(this), Knows = fight.Knows(this), Pause = fight.Pressure.Left });
    }

    /// <param name="reaches">How far it counts now.</param>
    private void Notes(float reaches)
    {
        // One every hundredth of a second, or in a strike a few thousandths, is as fine as anybody can look at.
        double at = BlowInto;
        if (now!.Moments is [.., var last] && at - last.At < (Is == DoingIs.Strike ? .004 : .02) && doing.Until > 1e-6f) return;
        WeaponArm arm = ArmNow();
        (Vector3 hand, Vector3 tip) = Weapon(arm);
        Smear smear = reaches > 0 && Sweeps ? doing.Lunging.Lunge!.SmearAt(arm, reaches) : new(new(arm.Hand.X, arm.Hand.Z), new(arm.Hand.X, arm.Hand.Z), new(arm.Hand.X, arm.Hand.Z));
        now.Moments.Add(new(at, Flat(Feet), Yaw, reaches, Flat(hand), Flat(tip), Flat(fight.You), Facing.Yaw(fight.Looks), Flat(InTheRing(new(smear.Far.X, 0, smear.Far.Y))), Flat(InTheRing(new(smear.Front.X, 0, smear.Front.Y))), fight.Yours.Height, fight.Yours.Counts, fight.Yours.Tired) { Around = fight.Around(this), Knows = fight.Knows(this), Pause = fight.Pressure.Left });
    }

    /// <summary>Whether his blow comes round from the side, and counts where the blade is.</summary>
    private bool Sweeps => Swing.SideOf(now!.Blow) != 0 && Values.Counts != Counts.AimedAtYou;

    /// <summary>
    /// Whether the blow meets you at this moment, as Worlds has it: the drawn weapon on any part of you, or its smear. What is aimed at you counts once instead,
    /// at the hit point, at wherever you are then.
    /// </summary>
    private void Meets(float into)
    {
        if (met is not null)
        {
            Settles(into >= 1);
            return;
        }
        LungeNear near = NearTo(into, fight.You);
        if (Sweeps) now!.Nears(near.Gap, near.Beyond);
        if (fight.Log.IsOn) NotesForLog(into, near);
        if (!near.Meets) return;
        if (!fight.Free(Middle, fight.YourMiddle, out SpatialHit wall))
        {
            if (fight.Log.IsOn) now!.Wall = wall;
            return;
        }
        met = (near.ByTheBlade, near.Ahead, near.Aside, BlowInto);
        Settles(into >= 1);
    }

    /// <summary>Where somebody of your size who stands there is to his blow.</summary>
    private LungeNear NearTo(float into, Vector3 feet)
    {
        if (Values.Counts != Counts.AimedAtYou) return doing.Lunging.Lunge!.Near(into, Stance, feet, RingFight.Body, StruckAt.SeenFromInside);
        (float ahead, float aside) = Stance.Where(feet);
        return new(into >= 1 && MathF.Sqrt(ahead * ahead + aside * aside) <= now!.Curve.Climax && MathF.Abs(MathF.Atan2(aside, ahead)) <= Seen.ToEitherSide, false, ahead, aside);
    }

    /// <summary>For the log of blows: which condition you were outside of, and whether you would have been met where you stood when he committed himself.</summary>
    private void NotesForLog(float into, in LungeNear near)
    {
        (float ahead, float aside) = (near.Ahead, near.Aside);
        float off = MathF.Abs(MathF.Atan2(aside, ahead)) * 180 / MathF.PI, beside = MathF.Abs(aside) - now!.Curve.ToSide;
        bool aimed = Values.Counts == Counts.AimedAtYou;
        if (Sweeps) now.Short = new(!now.Beyond, float.IsFinite(now.Gap) ? now.Gap : null, null, aside, null);
        else if (aimed) now.Short = MathF.Sqrt(ahead * ahead + aside * aside) - now.Curve.Climax is > 0 and float far ? new(false, far, null, aside, null) : new(true, null, off - Seen.ToEitherSide * 180 / MathF.PI, aside, off);
        else now.Short = ahead <= 0 ? new(true, null, off - 90, aside, off) : beside > 0 ? new(true, beside, null, aside, null) : new(false, ahead - now.Curve.Reaches(into), null, aside, null);

        if (now.WouldHaveMet || now.YouThen is not Vector3 then) return;
        // One who turns with you to the last would have turned to you there, so only how far off it is counts.
        (float aheadThen, float asideThen) = Stance.Where(then);
        bool meets = aimed ? into >= 1 && MathF.Sqrt(aheadThen * aheadThen + asideThen * asideThen) <= now.Curve.Climax : NearTo(into, then).Meets;
        now.WouldHaveMet = meets && fight.Free(Middle, then + (fight.YourMiddle - fight.You));
    }

    /// <summary>
    /// What becomes of a blow that has met you. The smear meets you a little before what you see and hear, and a guard that is up at the hit
    /// point has to stop it, also one that you ask for only now. So as long as one could still be up by then, nothing is settled.
    /// </summary>
    private void Settles(bool last)
    {
        (bool blade, float ahead, float aside, double at) = met!.Value;
        Guarded guarded = fight.Yours.Covers(Feet, out float off);
        // One that is up but doesn't cover you there may still turn to him.
        if (guarded is Guarded.Down or Guarded.Aside && !last && fight.Yours.Soonest <= HitsIn + 1e-4f) return;
        Exchange of = new() { By = Number, With = Kind.Holds, Blow = now!.Blow, Hard = now.Blow == Blow.Above, At = 0, Holds = fight.Yours.Holding };
        GuardedBlow blow = default;
        if (guarded != Guarded.Down) guarded = fight.Yours.Meets(guarded, off, now.Foe.Costs[now.Blow], ref of, out blow);
        (now.Guard, now.GuardOff, now.HeldBack, now.Took, now.Why) = (guarded, off, fight.Yours.WasHeldBack, blow.Stops, of.Why);
        doing.Opens(of.OpensFor);
        bool holds = guarded is Guarded.Stopped or Guarded.Broke;
        if (holds) now.Stopped = new(Number, 0, of.Blow, of.Hard, blow.Tired, blow.Up, blow.Costs, blow.Breaks, of.OpensFor);
        Over(guarded == Guarded.Stopped ? Came.Stopped : guarded == Guarded.Broke ? Came.Broke : blade ? Came.Blade : Came.Smear, ahead, aside);
        now.Ended = holds ? BlowInto : at;
        met = null;
        if (holds) fight.Stop(this, guarded == Guarded.Broke);
        else fight.Hit(this, now.Blow);
    }

    private void Misses()
    {
        (float ahead, float aside) = Stance.Where(fight.You);
        bool inStrip = Sweeps ? now!.Gap <= 0 : Values.Counts != Counts.AimedAtYou && ahead > 0 && ahead <= now!.Curve.Climax && MathF.Abs(aside) <= now.Curve.ToSide;
        Over(inStrip ? Came.WallBetween : Came.Missed, ahead, aside);
        fight.Miss(this);
    }

    private void Over(Came came, float ahead, float aside)
    {
        (now!.Came, now.Ended, now.Ahead, now.Aside) = (came, BlowInto, ahead, aside);
        // A slider of yours works at once, and so does what you take in your hands. What decided about your guard is all that as it is now.
        now.Tired = fight.Yours.Tired;
        now.Values[RingValues.You] = fight.Values.WriteOf(RingValues.You);
        now.Values["hands"] = fight.Values.Hands;
        if (fight.Log.IsOn) fight.Log.Add(RingLog.Of(this, now, fight.You));
    }

    /// <summary>
    /// His arm as it is drawn. When his state has changed all at once, it comes over from where it was within a moment. Whether a blow
    /// meets you never goes by this.
    /// </summary>
    internal WeaponArm ArmDrawn() => blending <= 0 ? ArmNow() : Swing.Between(was, ArmNow(), 1 - blending / MathF.Max(.001f, fight.Values.Blends));

    /// <summary>His arm as his state has it now.</summary>
    internal WeaponArm ArmNow()
    {
        Form form = Kind.Form;
        // Turned aside, his arm is thrown out to the side and comes back late.
        if (Opened is float open) return Swing.Between(Swing.ThrownOut, form.AtRest, open);
        if (now is null)
            return Is == DoingIs.Recovery && Last is { Came: not Came.BrokenOff } done && done.Foe.Kind == Kind ? form.Runs(done.Blow, Into / MathF.Max(.01f, done.Foe.Recovery)) : GuardUp > 0 ? Swing.Between(form.AtRest, As.Posed(OwnGuard.Up), GuardUp) : form.AtRest;
        return Is == DoingIs.Strike ? form.Struck(now.Blow, Into / Values.Strike) : Holds ? form.Back(now.Blow) : Swing.Between(form.AtRest, form.Back(now.Blow), Swing.Eased(Into / Values.Warning));
    }

    private (Vector3 Hand, Vector3 Tip) Weapon(in WeaponArm arm) => (InTheRing(arm.Hand), InTheRing(arm.Hand + arm.Blade * Kind.Form.LengthOf(now!.Blow, now.Curve.Drawn)));

    // As long as any fight.
    private const float ForGood = 100_000;

    /// <summary>What a hit does to him, by his weight and by the switch for light ones.</summary>
    private ReelValues Reels => new()
    {
        Weight = Mine.Weight ?? Kind.Weight, StandsFrom = StandsFrom, FlinchStops = Values.FlinchStops, FlinchesAgain = FlinchesAgain, Flinches = Flinches, Staggers = Staggered, Lies = Has ? ForGood : Lies, Pushed = Pushed,
    };

    /// <summary>He has borne another hit, and falls from as many as his kind bears. This stands where a game with health takes some of it.</summary>
    internal void Bears(ref Impact<Exchange> hit)
    {
        Bore += hit.Heavy ? 2 : 1;
        hit.Fells = Bore >= Kind.Bears;
    }

    /// <summary>A hit has met him, and it goes down the road. Returns what it does to him, in words.</summary>
    internal string Struck(ref Impact<Exchange> hit)
    {
        ReelValues reels = Reels;
        fight.Steps.Meets(ref hit, doing, reels);
        (Thrown, SinceStruck) = (hit.Way, 0);
        // A light one either has him flinch, and then his blow is gone, or he stays at what he is at and only a jolt is seen.
        if (hit.Does is HitDoes.Nothing or HitDoes.Jolt)
        {
            doing.Takes(hit, reels);
            FeelsIt(fell: false);
            return AtASpell ? "goes on with his spell" : now is null ? "hardly feels it" : "goes on with his blow";
        }
        bool broken = now is { Came: Came.UnderWay }, spelt = AtASpell;
        (was, blending) = (ArmDrawn(), fight.Values.Blends);
        if (broken)
        {
            (float ahead, float aside) = Stance.Where(fight.You);
            Over(Came.BrokenOff, ahead, aside);
        }
        if (spelt && (hit.Does != HitDoes.Flinch || Values.FlinchStops)) fight.Casting!.Breaks(this);
        if (now is not null || Is == DoingIs.Recovery) Waits();
        now = null;
        OwnGuard.Release();
        if (Kind.Casts && hit.Does == HitDoes.Fall) fight.Casting!.Falls(this);
        else
        {
            doing.Takes(hit, reels);
            if (IsSpellsword)
            {
                if (hit.Does == HitDoes.Fall) fight.Casting?.Falls(this);
                else SpellDoing.Takes(hit.Does, default, reels);
            }
        }
        FeelsIt(hit.Does == HitDoes.Fall);
        return $"{hit.Does switch { HitDoes.Fall => "falls", HitDoes.Stagger => "staggers", _ => "flinches" }}{(broken ? " and loses his blow" : spelt ? " and loses his spell" : "")}";
    }

    /// <summary>Moves him, but not through a wall and not into you or another of them.</summary>
    private void Move(Vector3 by)
    {
        float far = by.Length();
        if (far < 1e-7f) return;
        Vector3 way = by / far;
        Vector3 next = Feet + way * Math.Clamp(fight.Clear(Middle, way, far + Kind.Body.Radius) - Kind.Body.Radius, 0, far);
        // He stops where he would run into somebody, but whoever stands too near already may still go away.
        if (Nears(fight.You, RingFight.Body.Radius + Kind.Body.Radius + .15f)) return;
        foreach (Fighter other in fight.Foes) if (other != this && other.Stands && Nears(other.Feet, other.Kind.Body.Radius + Kind.Body.Radius)) return;
        Feet = next;

        bool Nears(Vector3 whom, float apart) => ((next - whom) with { Y = 0 }).Length() is float then && then < apart && then < ((Feet - whom) with { Y = 0 }).Length();
    }

    private Vector3 InTheRing(Vector3 his) => Stance.At(his);

    // A blow of something low goes over no wall that is higher than a man's belt, and a giant's over none that a man couldn't look over.
    internal Vector3 Middle => Feet + Vector3.UnitY * Math.Clamp(Kind.Body.Height / 2, .3f, 1);
    private static Vector2 Flat(Vector3 at) => new(at.X, at.Z);

    /// <summary>The next throw of the dice, from 0 to 1.</summary>
    private float Dice() => dice.Next();

    internal string Everything => $"{MathF.Min(Threat.SinceKnown, 1000):R} {Threat.HasShot} {Threat.WantsTurn} {longer:R} {Feet} {Rise:R} {Yaw:R} {doing.Lunging.Spin:R} {doing.State} {Is} {Into:R} {BlowInto:R} {wait:R} {Bore} {raisesAt:R} {keepsUp:R} {answersIn:R} {breath.Everything} {OwnGuard.State} {dice.State}{(Kind.Casts ? $" {spell} {lay:R}" : IsSpellsword ? $" {boltWait:R} {SpellDoing.Is} {SpellDoing.Into:R}" : "")}{(Thinks ? $" {Moving} {SeenOfYou} {SeenAt} {coming:R} {reasons?.For:R} {fooled} {borrowed:R} {blowsOfYours:R} {failed:R}" : "")}{HeartsEverything}";

    internal FighterSave Save() => new(
        number, behind, dice.State, mine.Name, Feet, Yaw, doing.State,
        now is not null || doing.Lunging.Rise > 0 || doing.Lunging.Spin != 0 ? doing.Lunging.Save() : null,
        OwnGuard.State, Threat.State, breath.Save(),
        wait, Bore, raisesAt, keepsUp, answersIn, wasFree, lay, longer, shoots, spell, safe, threw,
        met is { } m ? new MetSave(m.Blade, m.Ahead, m.Aside, m.At) : null,
        now is null ? null : new UnderWayBlowSave(
            now.Number, now.Blow, now.Foe.Name, now.Values.ToJsonString(), now.Started, now.Committed,
            now.Began, float.IsFinite(now.Gap) ? now.Gap : null, now.Beyond, now.Shot, now.Foe.Warning, now.Curve,
            now.Came, now.Ended, now.Ahead, now.Aside),
        boltWait, mind?.State, leftHand?.State, Thought, Hearted);

    internal void Restore(FighterSave saved)
    {
        (dice.State, Feet, Yaw, wait, Bore, raisesAt, keepsUp, answersIn, wasFree, lay, longer, shoots, spell, safe, threw, boltWait) =
            (saved.Dice, saved.Feet, saved.Yaw, saved.Wait, saved.Bore, saved.RaisesAt, saved.KeepsUp, saved.AnswersIn, saved.WasFree, saved.Lay, saved.Longer, saved.Shoots, saved.Spell, saved.Safe, saved.Threw, saved.BoltWait);
        if (saved.Mind is not null) Mind.State = saved.Mind;
        if (saved.LeftHand is not null) LeftHand.State = saved.LeftHand;
        if (saved.Thinks is not null) Restore(saved.Thinks);
        if (saved.Heart is not null) Restore(saved.Heart);
        met = saved.Met is MetSave m ? (m.Blade, m.Ahead, m.Aside, m.At) : null;
        OwnGuard.State = saved.Guard;
        doing.State = saved.Doing;
        Threat.State = saved.Threat;
        breath.Restore(saved.Breath);
        if (saved.UnderWay is UnderWayBlowSave u)
        {
            JsonObject valuesNode = JsonNode.Parse(u.ValuesJson) as JsonObject ?? fight.Values.Write();
            RingValues snap = new();
            snap.Take(valuesNode);
            FoeValues his = snap.Read(u.FoeKind) with { Warning = u.Warning, Curves = new Dictionary<Blow, BlowCurve> { [u.Blow] = u.Curve } };
            now = Last = new Seen(u.Number, u.Blow, his, number, valuesNode) { Started = u.Started };
            now.Restore(u.Committed, u.Began, u.Gap ?? float.PositiveInfinity, u.Beyond, u.Shot, u.Came, u.Ended, u.Ahead, u.Aside);
            if (saved.Lunge is LungeState lunge) doing.Lunging.Restore(lunge, his.Kind.Shoots ? null : his.LungeOf(u.Blow));
        }
        else
        {
            now = null;
            if (saved.Lunge is LungeState lunge) doing.Lunging.Restore(lunge, null);
        }
    }
}

/// <summary>What a save keeps of a pending hit that waits for your guard.</summary>
internal readonly record struct MetSave(bool Blade, float Ahead, float Aside, double At);

/// <summary>What a save keeps of an enemy's blow under way in the ring.</summary>
internal sealed record UnderWayBlowSave(int Number, Blow Blow, string FoeKind, string ValuesJson, double Started, double? Committed, float Began, float? Gap, bool Beyond, Aimed? Shot, float Warning, BlowCurve Curve, Came Came, double Ended, float Ahead, float Aside);

/// <summary>What a save keeps of one enemy in the ring.</summary>
internal sealed record FighterSave(int Number, bool Behind, uint Dice, string Kind, Vector3 Feet, float Yaw, DoingState Doing, LungeState? Lunge, GuardState Guard, ThreatState Threat, BreathSave Breath, float Wait, int Bore, float RaisesAt, float KeepsUp, float AnswersIn, bool WasFree, float Lay, float Longer, Vector3 Shoots, string? Spell, float Safe, bool Threw, MetSave? Met, UnderWayBlowSave? UnderWay, float BoltWait = 1.4f, ChoosingState? Mind = null, ChoosingState? LeftHand = null, ThinksSave? Thinks = null, HeartSave? Heart = null);
