using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>What the enemy is at.</summary>
internal enum Doing { Ready, Warning, Hold, Strike, Recovery, Staggered, Fallen }

/// <summary>What you are at.</summary>
internal enum YourDoing { Ready, Warning, Recovery }

/// <summary>
/// One enemy and you, and the blows between you. An enemy's blow counts along a strip that reaches further than the weapon at its climax,
/// and yours goes by the line from your eyes. All of it is in docs/fighting.md, and this is there to try it: it knows no guard and no
/// armour, and nothing of it is saved.
/// </summary>
/// <param name="values">The numbers, which can change at any moment.</param>
/// <param name="barriers">What stands in the way of a blow and of a body.</param>
internal sealed class RingFight(RingValues values, Barriers barriers)
{
    /// <summary>The room everybody takes, and how near two of them come, in metres.</summary>
    internal static readonly BodySize Body = new(.3f, 1.8f);
    private const float Apart = .75f;

    /// <summary>How fast he walks, in metres a second, and how far he may be from where he wants to threaten from.</summary>
    private const float Pace = 2.2f, Near = .12f;

    /// <summary>The longest piece of a step that is worked out at once, in seconds. In a strike it is shorter, for the weapon is fast.</summary>
    private const float Piece = 1f / 120, InStrike = 1f / 480;

    /// <summary>How far off his facing you may be when he begins a blow, in radians.</summary>
    private const float Faces = .6f;

    /// <summary>How long he staggers, flinches and lies, in seconds, how long a push takes, and what he can bear. A hard blow counts twice.</summary>
    internal const float Staggers = .9f, Flinches = .3f, Lies = 3, Pushed = .15f;
    internal const int Bears = 6;

    private Vector3 you, wasAt, going, pushing;
    private float spin, pushLeft, wait = 1, comes;
    private Vector3 from;
    private uint dice = 1;
    private int blows;
    private Seen? now;
    private FoeValues Foe => now?.Foe ?? values.Foe;

    // Him.
    internal Vector3 Feet { get; private set; }
    internal float Yaw { get; private set; }
    internal Doing Does { get; private set; }

    /// <summary>How long he has been at it, in seconds.</summary>
    internal float Into { get; private set; }

    /// <summary>His blow now, or the one before while he is at none. It is what the look from above shows.</summary>
    internal Seen? Last { get; private set; }
    internal Seen? UnderWay => now;

    /// <summary>What he has in his hand, and how far that is drawn.</summary>
    internal string Armed => Foe.Name;
    internal float Drawn => now?.Curve.Drawn ?? values.Foe.Curves[Blow.Above].Drawn;
    internal int Bore { get; private set; }

    /// <summary>Which way he was last struck, and how long ago, which is what the flinch and the fall are drawn by.</summary>
    internal Vector3 Thrown { get; private set; }
    internal float SinceStruck { get; private set; } = 100;

    // You.
    internal YourDoing YouDo { get; private set; }
    internal float YouInto { get; private set; }
    internal Blow YourBlow { get; private set; }
    internal bool Hard { get; private set; }

    /// <summary>What came of your last blow, in a sentence.</summary>
    internal string? YourCame { get; private set; }

    internal int Struck { get; private set; }
    internal int Missed { get; private set; }
    internal int YouStruck { get; private set; }

    /// <summary>How often you were hit, and which way that threw you, as you see it: to the right, up and ahead.</summary>
    internal Vector3 YouThrown { get; private set; }

    /// <summary>What happened in the last step, for the sounds and whoever plays in words.</summary>
    internal List<string> Happened { get; } = [];

    internal void Begin(Vector3 his, Vector3 yours)
    {
        (Feet, you, wasAt) = (his, yours, yours);
        Yaw = Facing.Yaw(yours - his);
    }

    /// <summary>Where the way he committed himself to leads, or where he faces.</summary>
    internal Vector3 Ahead => Facing.Forward(Yaw);

    /// <summary>Begins your own blow. A hard one comes from above, and the light ones from either side in turn.</summary>
    internal bool Strike(bool hard)
    {
        if (YouDo != YourDoing.Ready) return false;
        YourBlow = hard ? Blow.Above : YourBlow == Blow.FromRight ? Blow.FromLeft : Blow.FromRight;
        (Hard, YouDo, YouInto) = (hard, YourDoing.Warning, 0);
        return true;
    }

    /// <summary>One step of the world. You are where your feet are at its end, and went there evenly.</summary>
    /// <param name="seconds">How long it is.</param>
    /// <param name="feet">Where your feet are now.</param>
    /// <param name="eyes">Your eyes, and which way they look.</param>
    /// <param name="way">Which way you look.</param>
    internal void Step(float seconds, Vector3 feet, Vector3 eyes, Vector3 way)
    {
        Happened.Clear();
        (wasAt, Vector3 before) = (you, you);
        Vector3 speed = seconds > 0 ? (feet - before) with { Y = 0 } / seconds : default;
        // What you do for a tenth of a second is where you are going, and not each single step.
        going = Vector3.Lerp(going, speed, Math.Clamp(seconds / .1f, 0, 1));
        float left = seconds, done = 0;
        while (left > 1e-6f)
        {
            float most = MathF.Min(Does == Doing.Strike ? InStrike : Piece, Ends - Into);
            // He commits himself at exactly his moment, so that you always have all of your time.
            if (now is { Committed: null } && Foe.CommitsAt - (float)BlowInto is > 1e-6f and float until) most = MathF.Min(most, until);
            if (YouDo != YourDoing.Ready) most = MathF.Min(most, YouEnd - YouInto);
            float piece = Math.Clamp(most, 1e-6f, left);
            left -= piece;
            done += piece;
            you = Vector3.Lerp(before, feet, done / seconds);
            Yours(piece, eyes + you - feet, way);
            His(piece, way);
        }
        you = feet;
    }

    // When what he is at ends, in seconds from its beginning.
    private float Ends => Does switch
    {
        Doing.Warning => Foe.Warning,
        Doing.Hold => Foe.Holds,
        Doing.Strike => Foe.Strike,
        Doing.Recovery => Foe.Recovery,
        Doing.Staggered => Staggers,
        Doing.Fallen => Lies,
        _ => float.PositiveInfinity,
    };

    /// <summary>How long your blow takes to the hit point, and how long after it you can't strike. A hard one takes longer.</summary>
    internal float YourWarning => values.Yours.Warning * (Hard ? 1.5f : 1);
    internal float YourRecovery => values.Yours.Recovery * (Hard ? 1.4f : 1);
    private float YouEnd => YouDo == YourDoing.Warning ? YourWarning : YourRecovery;

    /// <summary>How long his blow has been going, from the start of the warning.</summary>
    internal double BlowInto => Does switch { Doing.Warning => Into, Doing.Hold => Foe.Warning + Into, Doing.Strike => Foe.Warning + Foe.Holds + Into, _ => 0 };

    private void His(float seconds, Vector3 way)
    {
        SinceStruck += seconds;
        if (pushLeft > 0)
        {
            float part = MathF.Min(seconds, pushLeft);
            Move(pushing * (part / Pushed), Feet);
            pushLeft -= part;
        }
        Into += seconds;
        bool over = Into >= Ends - 1e-6f;
        switch (Does)
        {
            case Doing.Ready:
                Prowl(seconds);
                break;
            case Doing.Warning or Doing.Hold:
                Draws(seconds);
                Notes(0, way);
                if (over) Now(Does == Doing.Warning ? Foe.Holds > 0 ? Doing.Hold : Doing.Strike : Doing.Strike);
                break;
            case Doing.Strike:
                Draws(seconds);
                float into = Math.Clamp(Into / Foe.Strike, 0, 1), reaches = Swing.Reaches(now!.Curve, Foe.GrowsFrom, over ? 1 : into);
                Notes(reaches, way);
                if (now.Came == Came.UnderWay) Meets(over ? 1 : into, reaches);
                if (!over) break;
                if (now.Came == Came.UnderWay) Misses();
                now = null;
                Now(Doing.Recovery);
                break;
            case Doing.Recovery when over:
                wait = values.Foe.Waits + values.Foe.WaitsLonger * Dice();
                Now(Doing.Ready);
                break;
            case Doing.Staggered when over:
                wait = MathF.Max(wait, .4f);
                Now(Doing.Ready);
                break;
            case Doing.Fallen when over:
                (Bore, wait) = (0, 1);
                Now(Doing.Ready);
                break;
        }
    }

    private void Now(Doing does) => (Does, Into) = (does, 0);

    /// <summary>Between two blows he turns to you, keeps his distance, and strikes once he has waited long enough and faces you.</summary>
    private void Prowl(float seconds)
    {
        wait -= seconds;
        Vector3 to = (you - Feet) with { Y = 0 };
        float far = to.Length(), off = Turn(Facing.Yaw(to, Yaw), Foe.Turning.Between, seconds, float.PositiveInfinity);
        bool sees = !barriers.Stops(Reaching.Blow, Middle(Feet), Middle(you));
        float wants = far - Foe.Threatens;
        if (MathF.Abs(wants) > Near && far > .01f)
        {
            Vector3 at = Feet;
            Move(to / far * Math.Clamp(wants, -Pace * seconds, Pace * seconds), Feet);
            // Round what is in his way he goes to the side.
            if (!sees && Vector3.DistanceSquared(at, Feet) < 1e-8f) Move(new Vector3(-to.Z, 0, to.X) / far * (Pace * seconds), Feet);
        }
        if (wait > 0 || !sees || wants > .3f || MathF.Abs(off) > Faces) return;
        Blow[] can = Foe.Blows;
        Blow blow = can[Math.Min(can.Length - 1, (int)(Dice() * can.Length))];
        now = Last = new Seen(++blows, blow, values.Foe, Body.Radius);
        Now(Doing.Warning);
        Happened.Add("draws back");
    }

    /// <summary>He draws back: he turns as his values have it, commits himself, and then comes in without turning any more.</summary>
    private void Draws(float seconds)
    {
        double at = BlowInto;
        if (now!.Committed is null)
        {
            Vector3 aim = you + going * (Foe.AimsAhead * MathF.Max(0, Foe.HitsAt - (float)at));
            Turn(Facing.Yaw((aim - Feet) with { Y = 0 }, Yaw), Foe.Turning.InWarning, seconds, Foe.CommitsAt - (float)at);
            if (at < Foe.CommitsAt - 1e-6) return;
            now.Committed = at;
            spin = 0;
            from = Feet;
            comes = Math.Clamp(Vector3.Dot((aim - Feet) with { Y = 0 }, Ahead) - Foe.ComesTo, 0, Foe.ComesAtMost);
            Happened.Add("commits");
            return;
        }
        float whole = Foe.HitsAt - (float)now.Committed.Value, far = Math.Clamp((float)(at - now.Committed.Value) / whole, 0, 1);
        float goes = comes * far * far * (3 - 2 * far) - Vector3.Dot(Feet - from, Ahead);
        // Somebody who pushes him away takes that off his way in, and he doesn't make up for it.
        if (goes > 0 && pushLeft <= 0) Move(Ahead * MathF.Min(goes, 6 * seconds), Feet);
    }

    /// <summary>Turns him toward a yaw, no faster than that, and so that he stands still again in the time that is left. Returns how far off he still is.</summary>
    private float Turn(float to, float degrees, float seconds, float left)
    {
        float most = degrees * MathF.PI / 180, off = MathF.IEEERemainder(to - Yaw, MathF.Tau), smooth = Foe.Turning.Smooth;
        if (smooth < .005f) spin = Math.Clamp(off / seconds, -most, most);
        else
        {
            float gains = MathF.Max(most, .01f) / smooth;
            // As fast as he can still stop from, at the right place and in time.
            float wants = MathF.Min(most, MathF.Min(MathF.Sqrt(2 * gains * MathF.Abs(off)), gains * MathF.Max(0, left)));
            wants = MathF.CopySign(MathF.Min(wants, MathF.Abs(off) / seconds), off);
            spin += Math.Clamp(wants - spin, -gains * seconds, gains * seconds);
        }
        Yaw = MathF.IEEERemainder(Yaw + spin * seconds, MathF.Tau);
        return off;
    }

    private void Notes(float reaches, Vector3 way)
    {
        // One every hundredth of a second, or in a strike a few thousandths, is as fine as anybody can look at.
        double at = BlowInto;
        if (now!.Moments is [.., var last] && at - last.At < (Does == Doing.Strike ? .004 : .02) && Into < Ends - 1e-6f) return;
        Swing.Arm arm = ArmNow();
        Vector3 hand = InTheRing(arm.Hand), tip = InTheRing(arm.Hand + arm.Blade * Swing.LengthOf(now.Blow, now.Curve.Drawn));
        now.Moments.Add(new(at, Flat(Feet), Yaw, reaches, Flat(hand), Flat(tip), Flat(you), Facing.Yaw(way)));
    }

    /// <summary>Whether the blow meets you at this moment: the weapon as it is drawn on any part of you, or the strip on your middle.</summary>
    private void Meets(float into, float reaches)
    {
        Where(out float ahead, out float aside);
        Swing.Arm arm = Swing.Struck(now!.Blow, into);
        Vector3 hand = InTheRing(arm.Hand), tip = InTheRing(arm.Hand + arm.Blade * Swing.LengthOf(now.Blow, now.Curve.Drawn));
        bool blade = Touches(hand, tip, you), smear = ahead > 0 && ahead <= reaches && MathF.Abs(aside) <= now.Curve.ToSide;
        if (!blade && !smear || barriers.Stops(Reaching.Blow, Middle(Feet), Middle(you))) return;
        Ended(blade || ahead <= now.Curve.Drawn ? Came.Blade : Came.Smear, ahead, aside);
        Struck++;
        Vector3 thrown = Swing.WayOf(now.Blow);
        // He faces you, more or less, so his left is your right.
        YouThrown = new(-thrown.X, thrown.Y, -thrown.Z);
        Happened.Add("hit");
    }

    private void Misses()
    {
        Where(out float ahead, out float aside);
        bool inStrip = ahead > 0 && ahead <= now!.Curve.Climax && MathF.Abs(aside) <= now.Curve.ToSide;
        Ended(inStrip ? Came.WallBetween : Came.Missed, ahead, aside);
        Missed++;
        Happened.Add("missed");
    }

    private void Ended(Came came, float ahead, float aside)
    {
        (now!.Came, now.Ended, now.Ahead, now.Aside) = (came, BlowInto, ahead, aside);
    }

    /// <summary>How far ahead of him and to his right you are.</summary>
    private void Where(out float ahead, out float aside)
    {
        Vector3 to = (you - Feet) with { Y = 0 }, right = Swing.Turned(Vector3.UnitX, Yaw);
        (ahead, aside) = (Vector3.Dot(to, Ahead), Vector3.Dot(to, right));
    }

    /// <summary>His arm as it is now.</summary>
    internal Swing.Arm ArmNow()
    {
        if (now is null)
            return Does == Doing.Recovery && Last is { Came: not Came.BrokenOff } done ? Runs(done.Blow, Into / MathF.Max(.01f, done.Foe.Recovery)) : Swing.AtRest;
        return Does switch
        {
            Doing.Warning => Swing.Between(Swing.AtRest, Swing.Back(now.Blow), Eased(Into / Foe.Warning)),
            Doing.Hold => Swing.Back(now.Blow),
            _ => Swing.Struck(now.Blow, Into / Foe.Strike),
        };
    }

    /// <summary>After the hit point the swing runs on a little, and then the arm comes back to rest.</summary>
    internal static Swing.Arm Runs(Blow blow, float into) =>
        into < .25f ? Swing.Struck(blow, 1 + into) : Swing.Between(Swing.Struck(blow, 1.25f), Swing.AtRest, Eased((into - .25f) / .75f));

    internal static float Eased(float far) => Math.Clamp(far, 0, 1) is float t ? t * t * (3 - 2 * t) : 0;

    // Your own blow.

    private void Yours(float seconds, Vector3 eyes, Vector3 way)
    {
        if (YouDo == YourDoing.Ready) return;
        YouInto += seconds;
        if (YouInto < YouEnd - 1e-6f) return;
        if (YouDo == YourDoing.Recovery)
        {
            (YouDo, YouInto) = (YourDoing.Ready, 0);
            return;
        }
        (YouDo, YouInto) = (YourDoing.Recovery, 0);
        if (Reached(eyes, way) is not string by)
        {
            YourCame = "Your blow met nobody.";
            Happened.Add("you miss");
            return;
        }
        YouStruck++;
        float force = Hard ? 2 : 1;
        Bore += (int)force;
        Vector3 goes = Swing.WayOf(YourBlow);
        if (YourBlow == Blow.Above) goes = Vector3.Normalize(goes + Vector3.UnitZ * values.Yours.Leans);
        Thrown = Swing.Turned(goes, Facing.Yaw(way));
        SinceStruck = 0;
        pushing = (Thrown with { Y = 0 }) * (values.Yours.Push * force);
        pushLeft = Pushed;
        bool falls = Bore >= Bears, stops = falls || Hard || Foe.FlinchStops;
        bool broken = stops && now is { Came: Came.UnderWay };
        if (broken)
        {
            Where(out float ahead, out float aside);
            Ended(Came.BrokenOff, ahead, aside);
        }
        bool struck = now is not null;
        if (stops) now = null;
        if (falls) Now(Doing.Fallen);
        else if (Hard) Now(Doing.Staggered);
        else if (stops && struck) Now(Doing.Recovery);
        YourCame = $"You hit him {by}. {(falls ? "He falls" : Hard ? "He staggers" : "He flinches")}{(broken ? " and loses his blow" : "")}.";
        Happened.Add("you hit");
    }

    /// <summary>Whether a blow of yours would strike him now, and by what, or null.</summary>
    internal string? Reached(Vector3 eyes, Vector3 way)
    {
        if (Does == Doing.Fallen) return null;
        YourValues yours = values.Yours;
        Vector3 end = eyes + way * yours.Reach;
        if (Crosses(0)) return "under the crosshair";
        if (yours.Thick > 0 && Crosses(yours.Thick / 2)) return "just beside the crosshair";
        return yours.Width > 0 && Crosses(yours.Width / 2) ? "with the width of the blow" : null;

        bool Crosses(float by)
        {
            if (Between(eyes, end, Feet, out Vector3 on, out _) > Body.Radius + by) return false;
            return !barriers.Stops(Reaching.Blow, eyes, on);
        }
    }

    /// <summary>Whether a weapon between two points touches somebody who stands there.</summary>
    private static bool Touches(Vector3 hand, Vector3 tip, Vector3 feet) => Between(hand, tip, feet, out _, out _) <= Body.Radius;

    /// <summary>How near a line comes to the middle line of somebody who stands there, and where on both that is.</summary>
    private static float Between(Vector3 from, Vector3 to, Vector3 feet, out Vector3 on, out Vector3 of)
    {
        Vector3 low = feet + Vector3.UnitY * Body.Radius, up = Vector3.UnitY * (Body.Height - 2 * Body.Radius), along = to - from, off = from - low;
        float a = along.LengthSquared(), e = up.LengthSquared(), f = Vector3.Dot(up, off), c = Vector3.Dot(along, off), b = Vector3.Dot(along, up), under = a * e - b * b;
        float s = under > 1e-6f ? Math.Clamp((b * f - c * e) / under, 0, 1) : 0, t = Math.Clamp((b * s + f) / e, 0, 1);
        s = a > 1e-8f ? Math.Clamp((b * t - c) / a, 0, 1) : 0;
        (on, of) = (from + along * s, low + up * t);
        return Vector3.Distance(on, of);
    }

    /// <summary>Moves him, but not through a wall and not into you.</summary>
    private void Move(Vector3 by, Vector3 feet)
    {
        float far = by.Length();
        if (far < 1e-7f) return;
        Vector3 way = by / far, middle = Middle(feet);
        float free = barriers.Clear(Reaching.Body, middle, middle + way * (far + Body.Radius)) - Body.Radius;
        Vector3 next = feet + way * Math.Clamp(free, 0, far), off = (next - you) with { Y = 0 };
        // He stops where he would run into you, but whoever stands too near already may still go away.
        if (off.Length() < Apart && off.LengthSquared() < ((feet - you) with { Y = 0 }).LengthSquared()) return;
        Feet = next;
    }

    private Vector3 InTheRing(Vector3 his) => Feet + Swing.Turned(his, Yaw);
    private static Vector3 Middle(Vector3 feet) => feet + Vector3.UnitY * (Body.Height / 2);
    private static Vector2 Flat(Vector3 at) => new(at.X, at.Z);

    /// <summary>The next throw of the dice, from 0 to 1. The same fight always has the same ones.</summary>
    private float Dice()
    {
        dice = dice * 1664525 + 1013904223;
        return (dice >> 8) / (float)(1 << 24);
    }

    /// <summary>Everything there is to the fight, to the last digit.</summary>
    internal string Everything => $"{Feet} {Yaw:R} {spin:R} {Does} {Into:R} {wait:R} {Bore} {pushLeft:R} {dice} {blows} {YouDo} {YouInto:R} {YourBlow} {Struck} {Missed} {YouStruck}";
}
