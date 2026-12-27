using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>
/// What an enemy is at. It is the one truth about him and changes at once: his blow lasts only as long as it does, and what is drawn follows
/// it and never decides.
/// </summary>
internal enum Doing { Ready, Warning, Hold, Strike, Recovery, Raising, Guarding, Lowering, Flinching, Staggered, Fallen }

/// <summary>One enemy in the ring: where he stands, his blow, and how he turns, comes in and is thrown.</summary>
/// <param name="fight">The fight he is in, which knows where you are and whose turn it is.</param>
/// <param name="number">1 for the first one.</param>
/// <param name="behind">Whether he goes for your back.</param>
/// <param name="dice">What his dice begin with, so that the same fight goes the same way.</param>
internal sealed class Fighter(RingFight fight, int number, bool behind, uint dice)
{
    /// <summary>How far he may be from where he wants to threaten from, and how far off his facing you may be when he begins a blow, in metres and radians.</summary>
    private const float Near = .12f, Faces = .6f;

    /// <summary>How long he staggers, flinches and lies, in seconds, and how long a push takes. A jolt is only drawn, over whatever he is at.</summary>
    internal const float Staggers = .9f, Flinches = .3f, Lies = 3, Pushed = .15f, Jolts = .15f;

    /// <summary>He doesn't flinch again so soon after the last time, in seconds, or quick cuts would hold him for ever.</summary>
    private const float FlinchesAgain = 1;

    /// <summary>How near he lets another of them come, in metres from one middle to the other.</summary>
    private const float Room = 1.5f;

    private Vector3 pushing, from;
    private float spin, pushLeft, wait = 1 + .6f * number, comes;
    private Seen? now;

    // The weapon has met you, and your guard has until the hit point to be up.
    private (bool Blade, float Ahead, float Aside, double At)? met;

    // His guard: when he raises it in this wait, how long he keeps it up, how soon he answers a blow of yours with it, and his breath.
    private float raisesAt = -1, keepsUp, answersIn = -1;
    private readonly Breath breath = new();
    private readonly Guard guard = new();
    private RaisedGuard raised;
    private int revision = -1;

    // How long he is open after his weapon was turned aside, in seconds, or 0.
    private float opens;

    // How much longer he drew back for somebody who didn't see him, and which way his shot goes.
    private float longer;
    private Vector3 shoots;
    private float flinch, sinceFlinch = 100, blending;
    private Swing.Arm was;

    /// <summary>His values: those of the blow while it lasts, and else as the sliders have them.</summary>
    internal FoeValues Values => now?.Foe ?? Mine;
    private FoeValues Mine => fight.Values.FoeOf(number);
    internal Kind Kind => Values.Kind;
    internal int Number => number;
    internal Vector3 Feet { get; private set; }

    /// <summary>How high a leap has him now, in metres.</summary>
    internal float Rise { get; private set; }
    internal float Yaw { get; private set; }
    internal Doing Does { get; private set; }

    /// <summary>How long he has been at it, in seconds.</summary>
    internal float Into { get; private set; }
    internal Seen? UnderWay => now;

    /// <summary>His blow now, or the one before while he is at none.</summary>
    internal Seen? Last { get; private set; }

    /// <summary>How far his weapon is drawn, from the middle of him.</summary>
    internal float Drawn => now?.Curve.Drawn ?? Mine.Curves[Kind.Blows[0]].Drawn;
    internal int Bore { get; private set; }

    /// <summary>Which way he was last struck, and how long ago, which is what the flinch and the fall are drawn by.</summary>
    internal Vector3 Thrown { get; private set; }
    internal float SinceStruck { get; private set; } = 100;
    internal bool Stands => Does != Doing.Fallen;

    /// <summary>How long ago you last saw or heard him or were struck by him, in seconds. You begin knowing nothing.</summary>
    internal float SinceKnown { get; set; } = 1000;

    /// <summary>Whether he has shot at you before in this fight.</summary>
    internal bool HasShot { get; private set; }

    /// <summary>Whether he stands where he could strike, and only waits for his turn.</summary>
    internal bool WantsTurn { get; private set; }

    /// <summary>In how long his blow would hurt you, or his shot if it is meant to, or null. For a shot it is known from when he has settled where it goes.</summary>
    internal float? HurtsIn => now is null ? null : !Kind.Shoots ? HitsIn : now.Shot is { Spared: null } aimed ? HitsIn + Vector3.Distance(aimed.Aim, Muzzle) / Values.Flies : null;

    /// <summary>What he is at in a word, and how much of it is over, from 0 to 1.</summary>
    internal (string Is, float Over) State => Does switch
    {
        Doing.Ready => ("free", 0),
        Doing.Warning or Doing.Hold when now is { Committed: double at } => ("committed", Share((float)(BlowInto - at), Values.Warning + Values.Holds - (float)at)),
        Doing.Warning or Doing.Hold => ("warning", Share((float)BlowInto, Values.CommitsAt)),
        Doing.Flinching => ("flinch", Share(Into, Ends)),
        Doing.Staggered => ("stagger", Share(Into, Ends)),
        Doing.Fallen => ("down", Share(Into, Ends)),
        Doing.Raising => ("guard-rises", GuardUp),
        Doing.Guarding => ("guard", Share(Into, Ends)),
        Doing.Lowering => ("guard-falls", 1 - GuardUp),
        _ => (Does == Doing.Strike ? "strike" : opens > 0 ? "open" : "recovery", Share(Into, Ends)),
    };

    private static float Share(float into, float whole) => whole > 0 ? Math.Clamp(into / whole, 0, 1) : 1;
    internal Vector3 Ahead => Facing.Forward(Yaw);

    /// <summary>How long his blow has been going, from the start of the warning, and how long until its hit point.</summary>
    internal double BlowInto => Does switch { Doing.Warning => Into, Doing.Hold => Values.Warning + Into, Doing.Strike => Values.Warning + Values.Holds + Into, _ => 0 };
    internal float? HitsIn => now is null ? null : now.Foe.HitsAt - (float)BlowInto;

    internal void Stand(Vector3 feet, float yaw) => (Feet, Yaw) = (feet, yaw);

    /// <summary>When what he is at ends, or he commits himself, if that is sooner. He does both at exactly their moment, so that you always have all of your time.</summary>
    internal float Until => MathF.Min(MathF.Min(Ends - Into, Does == Doing.Guarding ? guard.Until(As.Values) : float.PositiveInfinity), now is { Committed: null } && Values.CommitsAt - (float)BlowInto is > 1e-6f and float left ? left : float.PositiveInfinity);

    private float Ends => Does switch
    {
        Doing.Warning => Values.Warning,
        Doing.Hold => Values.Holds,
        Doing.Strike => Values.Strike,
        Doing.Recovery => MathF.Max(opens, Values.Recovery),
        Doing.Raising => As.Values.Rises,
        Doing.Lowering => As.Values.Falls,
        Doing.Guarding => keepsUp,
        Doing.Flinching => flinch,
        Doing.Staggered => Staggers,
        Doing.Fallen => Lies,
        _ => float.PositiveInfinity,
    };

    internal void Step(float seconds)
    {
        if (Does != Doing.Ready) WantsTurn = false;
        SinceStruck += seconds;
        sinceFlinch += seconds;
        blending = MathF.Max(0, blending - seconds);
        if (pushLeft > 0)
        {
            float part = MathF.Min(seconds, pushLeft);
            Move(pushing * (part / Pushed));
            pushLeft -= part;
        }
        Into += seconds;
        // His guard may be down or broken by the end of this.
        Doing at = Does;
        if (Kind.Guards && !guard.IsUp) breath.Rests(seconds, HisBreath);
        Guards(seconds);
        // Whoever has leapt comes down again when the blow is over, or was broken off.
        if (now is null) Rise = MathF.Max(0, Rise - 3 * seconds);
        bool over = Into >= Ends - 1e-6f;
        switch (at)
        {
            case Doing.Ready:
                Prowl(seconds);
                break;
            case Doing.Warning or Doing.Hold:
                Draws(seconds);
                // He may have given up a shot.
                if (now is null) break;
                Notes(0);
                if (over) Now(Does == Doing.Warning ? Values.Holds > 0 ? Doing.Hold : Doing.Strike : Doing.Strike);
                break;
            case Doing.Strike:
                Draws(seconds);
                float into = over ? 1 : Math.Clamp(Into / Values.Strike, 0, 1), reaches = Swing.Reaches(now!.Curve, Values.GrowsFrom, into);
                Notes(reaches);
                if (now.Came == Came.UnderWay && !Kind.Shoots) Meets(into, reaches);
                if (!over) break;
                if (Kind.Shoots)
                {
                    fight.Looses(this, now, Muzzle, shoots);
                    HasShot = true;
                }
                else if (now.Came == Came.UnderWay) Misses();
                if (opens > 0) (was, blending) = (ArmDrawn(), fight.Values.Blends);
                now = null;
                Now(Doing.Recovery);
                break;
            case Doing.Recovery when over:
                opens = 0;
                Waits();
                Now(Doing.Ready);
                break;
            case Doing.Raising or Doing.Guarding or Doing.Lowering:
                Turn(Facing.Yaw((fight.You - Feet) with { Y = 0 }, Yaw), Values.Turning.Between, seconds, float.PositiveInfinity);
                if (Does != Doing.Guarding || Into < keepsUp - 1e-6f) break;
                guard.Release();
                Guards(0);
                break;
            case Doing.Flinching or Doing.Staggered when over:
                Now(Doing.Ready);
                break;
            case Doing.Fallen when over:
                (Bore, wait) = (0, 1);
                Now(Doing.Ready);
                break;
        }
    }

    private void Now(Doing does)
    {
        (Does, Into) = (does, 0);
        if (does is Doing.Raising or Doing.Guarding) return;
        guard.Release();
        // Whatever else he is at takes his arms, and his guard is gone at once.
        if (does != Doing.Lowering) guard.Swings();
    }

    /// <summary>How long he will wait for his next blow, now that one is over. It only counts down while he is free.</summary>
    private void Waits()
    {
        // What he drew back longer comes off it, so that no fewer blows fall.
        wait = MathF.Max(0, Mine.Waits + Mine.WaitsLonger * Dice() - longer);
        longer = 0;
        // And whether he raises his guard in it, and when.
        raisesAt = Kind.Guards && Dice() < Mine.Guard.Often ? wait * (.3f + .6f * Dice()) : -1;
    }

    /// <summary>You have begun a blow. While he is free he may answer it with his guard, and one that is up stays up for it.</summary>
    internal void SeesYourBlow()
    {
        FoeGuard guard = Values.Guard;
        if (!Kind.Guards || fight.Unseen(this)) return;
        float takes = fight.Yours.Warning;
        if (Does is Doing.Raising or Doing.Guarding) keepsUp = MathF.Max(keepsUp, (Does == Doing.Guarding ? Into : 0) + takes + .1f);
        else if (Does == Doing.Ready && Vector3.Distance(Feet, fight.You) < fight.Values.Yours.Reach + .5f && Dice() < guard.Against) answersIn = MathF.Max(0, MathF.Min(.1f, takes - guard.Rises));
    }

    /// <summary>What his guard does to a blow of yours that meets him. It holds from as far up as yours does, and only in front of him.</summary>
    internal Guarded Guards(bool hard, out GuardedBlow blow, out Exchange of)
    {
        FoeGuard his = Values.Guard;
        of = new() { By = 0, With = fight.Yours.Holding, Blow = fight.Yours.Blow, Hard = hard, At = Number, Holds = Kind.Holds };
        GuardNow now = How();
        blow = guard.Meets(now, Guard.Off(Feet, Ahead, fight.You), hard ? his.CostsHard : his.Costs);
        if (blow.Usual == GuardMet.Down) return Guarded.Down;
        Swing.Arm drawn = ArmDrawn();
        Guarded guarded = fight.Rules.Settles(guard, now, ref blow, ref of, breath, HisBreath);
        if (guarded is Guarded.Stopped or Guarded.Broke) fight.Stops.Add(new(0, Number, of.Blow, hard, blow.Tired, blow.Up, blow.Costs, blow.Breaks, of.OpensFor));
        // He is driven back a little, and it is seen that the blow went no further.
        if (blow.Stops > 0) (Thrown, SinceStruck) = (-Ahead, 0);
        if (!blow.Breaks) return guarded;
        (was, blending) = (drawn, fight.Values.Blends);
        Now(Doing.Staggered);
        return guarded;
    }

    /// <summary>How far up his guard is, from 0 to 1, and whether it stops a blow now.</summary>
    internal float GuardUp => guard.Height;
    internal bool GuardCounts => guard.Counts(As.Values);

    /// <summary>Whether his hands are up as they only are for the first moments of a guard.</summary>
    internal bool AtFirst => GuardUp > 0 && guard.Up < As.AtFirstFor;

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
        bool was = guard.IsUp;
        Swing.Arm drawn = ArmDrawn();
        GuardStep step = guard.Step(seconds, How());
        if (step.Spends > 0 || was && As.Values.FromStart >= 1) breath.Spend(step.Spends, HisBreath);
        else if (was) breath.Rests(seconds, HisBreath);
        if (step.Broke) (this.was, blending) = (drawn, fight.Values.Blends);
        Doing does = guard.Does switch { GuardIs.Rising => Doing.Raising, GuardIs.Up => Doing.Guarding, GuardIs.Falling => Doing.Lowering, _ => Doing.Ready };
        if (does != Does && (does != Doing.Ready || Does is Doing.Raising or Doing.Guarding or Doing.Lowering)) Now(does);
    }

    private void RaisesGuard(float lasts)
    {
        (raisesAt, answersIn, keepsUp) = (-1, -1, lasts);
        Raised();
        guard.Press();
        Guards(0);
        if (!guard.IsUp) guard.Release();
    }

    /// <summary>Between two blows he turns to you, keeps his distance and his place, and strikes once he has waited long enough, faces you and has the turn.</summary>
    private void Prowl(float seconds)
    {
        wait -= seconds;
        if (answersIn >= 0 && (answersIn -= seconds) <= 0)
        {
            RaisesGuard(MathF.Max(Values.Guard.Lasts, fight.Yours.Warning));
            return;
        }
        Vector3 to = (fight.You - Feet) with { Y = 0 };
        float far = to.Length(), off = Turn(Facing.Yaw(to, Yaw), Values.Turning.Between, seconds, float.PositiveInfinity);
        if (far < .01f) return;
        bool sees = fight.Free(Middle, fight.YourMiddle);
        float wants = far - Values.Threatens, pace = Kind.Pace * seconds;
        Vector3 at = Feet, way = to / far, beside = new(-way.Z, 0, way.X);
        if (MathF.Abs(wants) > Near) Move(way * Math.Clamp(wants, -pace, pace));
        if (raisesAt >= 0 && wait <= raisesAt)
        {
            RaisesGuard(Values.Guard.Lasts);
            return;
        }
        // Round what is in his way he goes to the side, and so he does round you to your back, and away from another of them.
        if (!sees && Vector3.DistanceSquared(at, Feet) < 1e-8f) Move(beside * pace);
        else if (Aside(way, beside) is not 0 and float side) Move(beside * (side * pace));
        WantsTurn = false;
        if (wait > 0 || !sees || wants > .3f || MathF.Abs(off) > Faces) return;
        bool unseen = fight.Unseen(this);
        FoeValues his = Mine;
        if (unseen) his = his with { Warning = his.Warning * fight.Values.FromBehind };
        if (Kind.Shoots && fight.InLine(this) is not null)
        {
            // Another of them stands in the way, so he goes to the side.
            Move(beside * pace);
            return;
        }
        if (!Kind.Shoots && !fight.Pressure.HasTurn(this, his.HitsAt, -wait))
        {
            WantsTurn = true;
            return;
        }
        longer = his.Warning - Mine.Warning;
        Blow blow = fight.Only is { } only && Kind.Blows.Contains(only) ? only : Kind.Blows[Math.Min(Kind.Blows.Length - 1, (int)(Dice() * Kind.Blows.Length))];
        if (fight.Values.Varies)
        {
            Curve plain = his.Curves[blow];
            his = his with { Curves = new Dictionary<Blow, Curve> { [blow] = plain with { Climax = MathF.Max(plain.Drawn, plain.Climax * (.85f + .3f * Dice())), ToSide = plain.ToSide * (.7f + .6f * Dice()), Leads = plain.Leads * (.7f + .6f * Dice()) } } };
        }
        now = Last = fight.Begins(blow, his, this);
        (met, raisesAt, answersIn, opens) = (null, -1, -1, 0);
        Now(Doing.Warning);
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

    /// <summary>He draws back: he turns as his values have it, commits himself, and then comes in without turning any more.</summary>
    private void Draws(float seconds)
    {
        double at = BlowInto;
        // The one of the comparisons that follows you to the last moment.
        if (Values.Counts == Counts.AimedAtYou && now!.Committed is not null && Does != Doing.Strike) Turn(Facing.Yaw((fight.You - Feet) with { Y = 0 }, Yaw), Values.Turning.InWarning, seconds, float.PositiveInfinity);
        if (now!.Committed is null)
        {
            Vector3 aim = fight.You + fight.Going * (Values.AimsAhead * MathF.Max(0, Values.HitsAt - (float)at));
            Turn(Facing.Yaw((aim - Feet) with { Y = 0 }, Yaw), Values.Turning.InWarning, seconds, Kind.Shoots ? float.PositiveInfinity : Values.CommitsAt - (float)at);
            if (at < Values.CommitsAt - 1e-6) return;
            if (Kind.Shoots && !Aims()) return;
            now.Committed = at;
            if (fight.Log.IsOn) now.YouThen = fight.You;
            Where(out _, out float aside);
            now.Began = aside;
            spin = 0;
            from = Feet;
            comes = Math.Clamp(Vector3.Dot((aim - Feet) with { Y = 0 }, Ahead) - Values.ComesTo, 0, Values.ComesAtMost);
            fight.Tell("commits", this);
            return;
        }
        float whole = Values.HitsAt - (float)now.Committed.Value, far = Swing.Eased((float)(at - now.Committed.Value) / whole);
        Rise = Kind.Leaps * far;
        float goes = comes * far - Vector3.Dot(Feet - from, Ahead);
        // Somebody who pushes him away takes that off his way in, and he doesn't make up for it.
        if (goes > 0 && pushLeft <= 0) Move(Ahead * MathF.Min(goes, 9 * seconds));
    }

    /// <summary>
    /// He settles where his shot goes, and whether it is meant to hit you. From near a miss would look silly, so there he goes on aiming until
    /// he may hit. Returns whether he has settled it.
    /// </summary>
    private bool Aims()
    {
        Vector3 muzzle = Muzzle, to = (fight.You - Feet) with { Y = 0 };
        float leaves = Values.HitsAt - (float)BlowInto, comes = leaves + to.Length() / Values.Flies;
        string? spared = fight.Pressure.Spares(this, comes);
        Fighter? between = fight.InLine(this);
        bool inLine = between is not null;
        // How long he has aimed beyond the time he needs.
        double aims = fight.Clock - now!.Started - Values.CommitsAt;
        if (to.Length() < fight.Values.Pressure.Near && spared == Pressure.First && aims >= Values.CommitsAt) spared = null;
        if (inLine || spared is not null && to.Length() < fight.Values.Pressure.Near)
        {
            if (inLine && aims > 1)
            {
                if (fight.Log.IsOn) now.InTheWay = between;
                Over(Came.Lowered, 0, 0);
                Waits();
                now = null;
                Now(Doing.Ready);
                return false;
            }
            // He goes on aiming and turns with you, and asks again after a piece of a step.
            Into -= 1f / 120;
            return false;
        }
        Vector3 going = fight.You + fight.Going * (Values.AimsAhead * comes), aim = going + Vector3.UnitY * 1.15f;
        if (spared is not null)
        {
            // Beside you where you see it: into the ground ahead of you, or past your ear. And on the side that you are going away from.
            Vector3 ahead = Vector3.Normalize(to), right = new(-ahead.Z, 0, ahead.X);
            float goes = Vector3.Dot(fight.Going, right), side = goes > .3f ? -1 : goes < -.3f ? 1 : Dice() < .5f ? -1 : 1;
            aim = !fight.Unseen(this) && Dice() < .5f ? going - ahead * 1.3f + right * (side * .4f) : going + right * (side * (RingFight.Body.Radius + .35f)) + Vector3.UnitY * 1.5f;
        }
        shoots = Vector3.Normalize(aim - muzzle);
        now.Shot = new(aim, spared, going);
        return true;
    }

    /// <summary>Where his shot begins. It is his hand and not the end of the barrel, which is past you when you stand close.</summary>
    private Vector3 Muzzle => InTheRing(Kind.Form.Back(Blow.Shot).Hand);

    /// <summary>His shot on its way, for the look from above.</summary>
    internal void Follows(Seen seen, Vector3 at, Vector3 way)
    {
        Vector2 tip = Flat(at), hand = Flat(at - way * .7f);
        seen.Moments.Add(new(fight.Clock - seen.Started, Flat(Feet), Yaw, 0, hand, tip, Flat(fight.You), Facing.Yaw(fight.Looks), hand, hand, fight.Yours.Height, fight.Yours.Counts, fight.Yours.Tired) { Around = fight.Around(this), Knows = fight.Pressure.Knows(this), Pause = fight.Pressure.Left });
    }

    /// <summary>Turns him toward a yaw, no faster than that, and so that he stands still again in the time that is left. Returns how far off he still is.</summary>
    private float Turn(float to, float degrees, float seconds, float left)
    {
        float most = degrees * MathF.PI / 180, off = MathF.IEEERemainder(to - Yaw, MathF.Tau), smooth = Values.Turning.Smooth;
        if (smooth < .005f) spin = Math.Clamp(off / seconds, -most, most);
        else
        {
            float gains = MathF.Max(most, .01f) / smooth;
            // He may come from something in which he turned faster, as from between two blows into a warning.
            spin = Math.Clamp(spin, -most, most);
            // As fast as he can still stop from, at the right place and in time.
            float wants = MathF.Min(most, MathF.Min(MathF.Sqrt(2 * gains * MathF.Abs(off)), gains * MathF.Max(0, left)));
            wants = MathF.CopySign(MathF.Min(wants, MathF.Abs(off) / seconds), off);
            spin += Math.Clamp(wants - spin, -gains * seconds, gains * seconds);
        }
        Yaw = MathF.IEEERemainder(Yaw + spin * seconds, MathF.Tau);
        return off;
    }

    private void Notes(float reaches)
    {
        // One every hundredth of a second, or in a strike a few thousandths, is as fine as anybody can look at.
        double at = BlowInto;
        if (now!.Moments is [.., var last] && at - last.At < (Does == Doing.Strike ? .004 : .02) && Into < Ends - 1e-6f) return;
        Swing.Arm arm = ArmNow();
        (Vector3 hand, Vector3 tip) = Weapon(arm);
        Smear smear = reaches > 0 && Sweeps ? Smears(arm, reaches) : new(new(arm.Hand.X, arm.Hand.Z), new(arm.Hand.X, arm.Hand.Z), new(arm.Hand.X, arm.Hand.Z));
        now.Moments.Add(new(at, Flat(Feet), Yaw, reaches, Flat(hand), Flat(tip), Flat(fight.You), Facing.Yaw(fight.Looks), Flat(InTheRing(new(smear.Far.X, 0, smear.Far.Y))), Flat(InTheRing(new(smear.Front.X, 0, smear.Front.Y))), fight.Yours.Height, fight.Yours.Counts, fight.Yours.Tired) { Around = fight.Around(this), Knows = fight.Pressure.Knows(this), Pause = fight.Pressure.Left });
    }

    /// <summary>Whether his blow comes round from the side, and counts where the blade is.</summary>
    private bool Sweeps => Swing.SideOf(now!.Blow) != 0 && Values.Counts != Counts.AimedAtYou;
    private Smear Smears(in Swing.Arm arm, float reaches) => Swing.SmearOf(now!.Blow, arm, Kind.Form.LengthOf(now.Blow, now.Curve.Drawn), reaches, now.Curve.Leads);

    /// <summary>
    /// Whether the blow meets you at this moment: the weapon as it is drawn on any part of you, or its smear. That is a lane ahead of him, on
    /// your middle, for a blow that goes straight at you. For a swing from the side it goes round with the blade, and any part of you counts.
    /// </summary>
    private void Meets(float into, float reaches)
    {
        if (met is not null)
        {
            Settles(into >= 1);
            return;
        }
        Where(out float ahead, out float aside);
        Swing.Arm arm = Kind.Form.Struck(now!.Blow, into);
        (Vector3 hand, Vector3 tip) = Weapon(arm);
        bool blade = Values.Counts != Counts.AimedAtYou && RingFight.Touches(hand, tip, fight.You, RingFight.Body), beyond = false;
        float gap = Sweeps && reaches > 0 ? Smears(arm, reaches).From(new(aside, ahead), out beyond) - RingFight.Body.Radius : float.PositiveInfinity;
        if (Sweeps) now.Nears(gap, beyond);
        bool smear = InSmear(into, reaches, ahead, aside, gap);
        if (fight.Log.IsOn) NotesForLog(into, reaches, ahead, aside, arm, hand, tip);
        if (!blade && !smear) return;
        if (!fight.Free(Middle, fight.YourMiddle, out SpatialHit wall))
        {
            if (fight.Log.IsOn) now.Wall = wall;
            return;
        }
        met = (blade || Values.Counts != Counts.AimedAtYou && !Sweeps && ahead <= now.Curve.Drawn, ahead, aside, BlowInto);
        Settles(into >= 1);
    }

    /// <summary>Whether whoever is so far ahead of him and to his right is where the blow counts at this moment, wherever its weapon is drawn.</summary>
    /// <param name="gap">For a swing from the side, how far its smear is from them.</param>
    private bool InSmear(float into, float reaches, float ahead, float aside, float gap) =>
        // Once, at the hit point, at wherever you are then.
        Values.Counts == Counts.AimedAtYou ? into >= 1 && MathF.Sqrt(ahead * ahead + aside * aside) <= now!.Curve.Climax && MathF.Abs(MathF.Atan2(aside, ahead)) <= Seen.ToEitherSide
        : Sweeps ? gap <= 0
        : ahead > 0 && ahead <= reaches && MathF.Abs(aside) <= now!.Curve.ToSide;

    /// <summary>For the log of blows: which condition you were outside of, and whether you would have been met where you stood when he committed himself.</summary>
    private void NotesForLog(float into, float reaches, float ahead, float aside, in Swing.Arm arm, Vector3 hand, Vector3 tip)
    {
        bool aimed = Values.Counts == Counts.AimedAtYou;
        float off = MathF.Abs(MathF.Atan2(aside, ahead)) * 180 / MathF.PI, beside = MathF.Abs(aside) - now!.Curve.ToSide;
        if (Sweeps) now.Short = new(!now.Beyond, float.IsFinite(now.Gap) ? now.Gap : null, null, aside, null);
        else if (aimed) now.Short = MathF.Sqrt(ahead * ahead + aside * aside) - now.Curve.Climax is > 0 and float far ? new(false, far, null, aside, null) : new(true, null, off - Seen.ToEitherSide * 180 / MathF.PI, aside, off);
        else now.Short = ahead <= 0 ? new(true, null, off - 90, aside, off) : beside > 0 ? new(true, beside, null, aside, null) : new(false, ahead - reaches, null, aside, null);

        if (now.WouldHaveMet || now.YouThen is not Vector3 then) return;
        Where(then, out float aheadThen, out float asideThen);
        // One who turns with you to the last would have turned to you there, so only how far off it is counts.
        if (aimed) (aheadThen, asideThen) = (MathF.Sqrt(aheadThen * aheadThen + asideThen * asideThen), 0);
        float gapThen = Sweeps && reaches > 0 ? Smears(arm, reaches).From(new(asideThen, aheadThen), out _) - RingFight.Body.Radius : float.PositiveInfinity;
        now.WouldHaveMet = (!aimed && RingFight.Touches(hand, tip, then, RingFight.Body) || InSmear(into, reaches, aheadThen, asideThen, gapThen)) && fight.Free(Middle, then + (fight.YourMiddle - fight.You));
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
        opens = of.OpensFor;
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
        Where(out float ahead, out float aside);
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

    /// <summary>How far ahead of him and to his right you are.</summary>
    private void Where(out float ahead, out float aside) => Where(fight.You, out ahead, out aside);

    private void Where(Vector3 feet, out float ahead, out float aside)
    {
        Vector3 to = (feet - Feet) with { Y = 0 }, right = Swing.Turned(Vector3.UnitX, Yaw);
        (ahead, aside) = (Vector3.Dot(to, Ahead), Vector3.Dot(to, right));
    }

    /// <summary>
    /// His arm as it is drawn. When his state has changed all at once, it comes over from where it was within a moment. Whether a blow
    /// meets you never goes by this.
    /// </summary>
    internal Swing.Arm ArmDrawn() => blending <= 0 ? ArmNow() : Swing.Between(was, ArmNow(), 1 - blending / MathF.Max(.001f, fight.Values.Blends));

    /// <summary>His arm as his state has it now.</summary>
    internal Swing.Arm ArmNow()
    {
        Form form = Kind.Form;
        // Turned aside, his arm is thrown out to the side and comes back late.
        if (now is null && Does == Doing.Recovery && opens > 0) return Swing.Between(Swing.ThrownOut, form.AtRest, Swing.Eased((Into / Ends - .5f) / .5f));
        if (now is null)
            return Does == Doing.Recovery && Last is { Came: not Came.BrokenOff } done && done.Foe.Kind == Kind ? form.Runs(done.Blow, Into / MathF.Max(.01f, done.Foe.Recovery)) : GuardUp > 0 ? Swing.Between(form.AtRest, As.Posed(guard.Up), GuardUp) : form.AtRest;
        return Does switch
        {
            Doing.Warning => Swing.Between(form.AtRest, form.Back(now.Blow), Swing.Eased(Into / Values.Warning)),
            Doing.Hold => form.Back(now.Blow),
            _ => form.Struck(now.Blow, Into / Values.Strike),
        };
    }

    private (Vector3 Hand, Vector3 Tip) Weapon(in Swing.Arm arm) => (InTheRing(arm.Hand), InTheRing(arm.Hand + arm.Blade * Kind.Form.LengthOf(now!.Blow, now.Curve.Drawn)));

    /// <summary>Your blow has met him. Returns what it does to him, in words.</summary>
    /// <param name="thrown">Which way it goes, in the ring's own directions.</param>
    /// <param name="hard">Whether it was a hard one.</param>
    internal string Struck(Vector3 thrown, bool hard)
    {
        int force = hard ? 2 : 1;
        Bore += force;
        (Thrown, SinceStruck) = (thrown, 0);
        pushing = (thrown with { Y = 0 }) * (fight.Values.Yours.Push * force / MathF.Max(.4f, Kind.Weight));
        pushLeft = Pushed;
        // One who weighs several men doesn't stagger from a single blow.
        bool falls = Bore >= Kind.Bears, staggers = !falls && hard && Kind.Weight < 3;
        // A light one either has him flinch, and then his blow is gone, or he stays at what he is at and only a jolt is seen.
        bool flinches = !falls && !staggers && sinceFlinch >= FlinchesAgain && Does != Doing.Staggered && (now is null || Values.FlinchStops);
        if (!falls && !staggers && !flinches) return now is null ? "hardly feels it" : "goes on with his blow";
        bool broken = now is { Came: Came.UnderWay };
        (was, blending) = (ArmDrawn(), fight.Values.Blends);
        // Whoever flinches while he recovers isn't free any sooner for it.
        flinch = MathF.Max(Flinches, now is null && Does is Doing.Recovery or Doing.Flinching ? Ends - Into : 0);
        if (broken)
        {
            Where(out float ahead, out float aside);
            Over(Came.BrokenOff, ahead, aside);
        }
        if (now is not null || Does == Doing.Recovery) Waits();
        (now, opens) = (null, 0);
        if (flinches) sinceFlinch = 0;
        Now(falls ? Doing.Fallen : staggers ? Doing.Staggered : Doing.Flinching);
        return $"{(falls ? "falls" : staggers ? "staggers" : "flinches")}{(broken ? " and loses his blow" : "")}";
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

    private Vector3 InTheRing(Vector3 his) => Feet + Vector3.UnitY * Rise + Swing.Turned(his, Yaw);

    // A blow of something low goes over no wall that is higher than a man's belt, and a giant's over none that a man couldn't look over.
    internal Vector3 Middle => Feet + Vector3.UnitY * Math.Clamp(Kind.Body.Height / 2, .3f, 1);
    private static Vector2 Flat(Vector3 at) => new(at.X, at.Z);

    /// <summary>The next throw of the dice, from 0 to 1.</summary>
    private float Dice()
    {
        dice = dice * 1664525 + 1013904223;
        return (dice >> 8) / (float)(1 << 24);
    }

    internal string Everything => $"{MathF.Min(SinceKnown, 1000):R} {HasShot} {WantsTurn} {longer:R} {Feet} {Rise:R} {Yaw:R} {spin:R} {Does} {Into:R} {wait:R} {Bore} {pushLeft:R} {flinch:R} {MathF.Min(sinceFlinch, FlinchesAgain):R} {raisesAt:R} {keepsUp:R} {answersIn:R} {breath.Everything} {guard.State} {dice}";
}
