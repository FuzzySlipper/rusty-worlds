using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>Where a hand is and which way the weapon points from it, one metre long, as the one who strikes sees it: X is to their right, Y up from their feet and Z ahead of them.</summary>
public readonly record struct WeaponArm(Vector3 Hand, Vector3 Blade)
{
    /// <summary>A hand, with the weapon turned so far to the right and raised so far, in degrees.</summary>
    public static WeaponArm Posed(Vector3 hand, float right, float up)
    {
        (float sinUp, float cosUp) = MathF.SinCos(up * MathF.PI / 180);
        (float sin, float cos) = MathF.SinCos(right * MathF.PI / 180);
        return new(hand, new(sin * cosUp, sinUp, cos * cosUp));
    }
}

/// <summary>
/// The motion of one blow: where the hand goes, and how far the weapon is turned to the right and raised, in degrees, from all the way back to the hit point,
/// where it points ahead. It is the game's data, and read from its motions if it has any.
/// </summary>
/// <param name="From">Where the hand is when the arm is all the way back.</param>
/// <param name="To">Where it is at the hit point.</param>
/// <param name="Right">How far the weapon is turned to the right when the arm is back.</param>
/// <param name="Up">How far it is raised then.</param>
public readonly record struct BlowPath(Vector3 From, Vector3 To, float Right, float Up)
{
    /// <summary>How far it is raised at the hit point. Below 0 its tip is lower than the hand.</summary>
    public float EndsUp { get; init; }

    /// <summary>
    /// The arm so far into the strike. At 1 is the hit point, and past that the swing runs on for whoever draws it, without counting. It goes evenly: what counts
    /// begins early in the strike, so a swing that only sped up at the end would hit while the weapon is still in the air.
    /// </summary>
    public WeaponArm At(float into)
    {
        float far = into <= 1 ? into : 1 + (into - 1) * 2;
        return WeaponArm.Posed(Vector3.Lerp(From, To, far), Right * (1 - far), Up + (EndsUp - Up) * far);
    }

    /// <summary>How long the weapon is, so that its tip is so far ahead of whoever strikes at the hit point.</summary>
    public float LengthFor(float drawn)
    {
        WeaponArm at = At(1);
        return MathF.Max(.05f, (drawn - at.Hand.Z) / MathF.Max(.3f, at.Blade.Z));
    }
}

/// <summary>From where a weapon comes round, as the one who strikes sees it.</summary>
public enum SwingsFrom
{
    /// <summary>It goes straight at whoever is struck at, as from above or in a thrust.</summary>
    Ahead,
    Right,
    Left,
}

/// <summary>
/// How far one kind of blow counts for whoever sees it from inside, in metres from the middle of the one who strikes. One that goes straight ahead counts in a
/// narrow lane, which grows forward. A swing from the side counts where its blade is and a little ahead of it, and goes round with it.
/// </summary>
/// <param name="Drawn">How far the weapon is drawn at the hit point.</param>
/// <param name="Climax">How far the blow counts at the hit point.</param>
public readonly record struct BlowCurve(float Drawn, float Climax)
{
    public SwingsFrom From { get; init; }

    /// <summary>How far to either side of the way it goes a blow straight ahead counts, in metres.</summary>
    public float ToSide { get; init; }

    /// <summary>How far the smear of a swing from the side runs ahead of its blade, in degrees.</summary>
    public float Leads { get; init; }

    /// <summary>When in the strike it begins to reach further than the weapon is drawn, from 0 to 1. Until then only the drawn weapon counts.</summary>
    public float GrowsFrom { get; init; } = .35f;

    /// <summary>
    /// When it counts as far as it ever does, from 0 to 1, which is the hit point. A swing from the side is out sooner and then goes round, or whoever steps into it
    /// would find it still short.
    /// </summary>
    public float OutAt { get; init; } = 1;

    /// <summary>
    /// Between which heights the lane or the smear counts, in metres above the feet of whoever strikes and higher by a leap. Any part of a body between them is
    /// enough. Without a number for the upper one it is as high as the weapon is at the hit point. The drawn weapon itself needs none, for it is where it is.
    /// </summary>
    public float Low { get; init; }
    public float? High { get; init; }

    /// <summary>How far it counts so far into the strike: 0 until it begins to grow, and then further until it is all the way out.</summary>
    public float Reaches(float into) => into < GrowsFrom ? 0 : Drawn + (Climax - Drawn) * Math.Clamp((into - GrowsFrom) / MathF.Max(.001f, OutAt - GrowsFrom), 0, 1);
}

/// <summary>
/// The piece of a ring in which a swing from the side counts at one moment, seen from above. X is to the right of whoever strikes, and Y ahead of them.
/// </summary>
/// <param name="Hand">Where the hand is, about which it turns.</param>
/// <param name="Far">The far end of the blade's own line.</param>
/// <param name="Front">The far end of its front, which runs ahead of the blade.</param>
public readonly record struct Smear(Vector2 Hand, Vector2 Far, Vector2 Front)
{
    /// <summary>How far somebody's middle is from it, in metres, and 0 inside of it. It also says whether they are too far out, and not beside it.</summary>
    public float From(Vector2 at, out bool beyond)
    {
        Vector2 to = at - Hand, far = Far - Hand, front = Front - Hand;
        float length = far.Length(), out_ = to.Length(), turn = Cross(far, front);
        beyond = out_ > length;
        // Between the blade and the front only the distance counts.
        if (turn != 0 && Cross(far, to) * turn >= 0 && Cross(to, front) * turn >= 0 && Vector2.Dot(to, far + front) > 0) return MathF.Max(0, out_ - length);
        return MathF.Min(Line(to, far), Line(to, front));

        static float Cross(Vector2 one, Vector2 other) => one.X * other.Y - one.Y * other.X;
        static float Line(Vector2 to, Vector2 end) => Vector2.Distance(to, end * Math.Clamp(Vector2.Dot(to, end) / MathF.Max(1e-6f, end.LengthSquared()), 0, 1));
    }
}

/// <summary>How somebody turns while they fight. What no value can change is that they turn no more once they have committed themselves.</summary>
/// <param name="InWarning">How fast they turn in the warning, in degrees a second.</param>
/// <param name="Until">Until when, as a share of the warning. Over 1 it is a little after the arm is all the way back.</param>
/// <param name="Between">How fast they turn between two blows.</param>
/// <param name="Smooth">How long they need until they turn that fast, and until they stop again, in seconds.</param>
public readonly record struct TurnValues(float InWarning, float Until, float Between, float Smooth)
{
    /// <summary>
    /// The times of a blow for somebody who turns like that: when they commit themselves, and how long the arm stays back. That is longer than the blow has it where
    /// whoever is struck at would have too little time.
    /// </summary>
    /// <param name="blow">The times as the blow has them.</param>
    /// <param name="leaves">How long there has to be at least from the commitment until it can first count, in seconds.</param>
    /// <param name="countsFrom">When in the strike it can first count, from 0 to 1.</param>
    public BlowTimes Times(in BlowTimes blow, float leaves, float countsFrom)
    {
        float commits = Until * blow.Back;
        return blow with { Commits = commits, Holds = MathF.Max(blow.Holds, commits + leaves - blow.Back - blow.Strike * countsFrom) };
    }
}

/// <summary>
/// How somebody is struck at. It belongs to them and not to the blow, and nothing asks whether they are the player. Whoever is fought in first person sees a blow
/// from inside, where no drawn blade could reach them. Everybody else is watched from outside.
/// </summary>
public readonly record struct StruckAt
{
    /// <summary>Whether a blow counts as far as its curve has it, or only where its weapon is drawn.</summary>
    public bool Smear { get; init; }

    /// <summary>How long they have to get away at least, from the commitment until the smear begins to count, in seconds.</summary>
    public float LeastTime { get; init; }

    /// <summary>The curve counts, and there is time for a quarter of a second to react and a step.</summary>
    public static readonly StruckAt SeenFromInside = new() { Smear = true, LeastTime = .37f };

    /// <summary>The drawn weapon alone decides, on any part of the body, and the times are those of the blow.</summary>
    public static readonly StruckAt SeenFromOutside;
}

/// <summary>Somebody who strikes, as they stand at one moment. It is always where they really are, and never where they meant to come to.</summary>
/// <param name="Feet">Where their feet are.</param>
/// <param name="Yaw">Which way they face.</param>
/// <param name="Rise">How high a leap has them now, in metres.</param>
public readonly record struct Striker(Vector3 Feet, float Yaw, float Rise = 0)
{
    public Vector3 Ahead => Facing.Forward(Yaw);

    /// <summary>A way as somebody who faces along a yaw sees it, to their right, up and ahead, in the directions of the scene.</summary>
    public static Vector3 Turned(Vector3 way, float yaw)
    {
        (float sin, float cos) = MathF.SinCos(yaw);
        return new(way.X * cos + way.Z * sin, way.Y, way.X * sin - way.Z * cos);
    }

    /// <summary>Where in the scene something is that they have there, such as their hand.</summary>
    public Vector3 At(Vector3 theirs) => Feet + Vector3.UnitY * Rise + Turned(theirs, Yaw);

    /// <summary>How far ahead of them and to their right somebody is, across the floor.</summary>
    public (float Ahead, float Aside) Where(Vector3 feet)
    {
        Vector3 to = (feet - Feet) with { Y = 0 };
        return (Vector3.Dot(to, Ahead), Vector3.Dot(to, Turned(Vector3.UnitX, Yaw)));
    }
}

/// <summary>Where somebody is to a blow at one moment of its strike.</summary>
/// <param name="Meets">Whether it meets them now. Whether something solid is between, and what a guard does, is asked after that.</param>
/// <param name="ByTheBlade">Whether that is the weapon as it is drawn, and not only its smear.</param>
/// <param name="Ahead">How far ahead of whoever strikes they are, in metres.</param>
/// <param name="Aside">And how far to that one's right.</param>
public readonly record struct LungeNear(bool Meets, bool ByTheBlade, float Ahead, float Aside)
{
    /// <summary>How far the smear of a swing from the side is from their body, in metres, or infinitely far where there is none now. It is 0 or less when it meets them.</summary>
    public float Gap { get; init; }

    /// <summary>Whether they are too far out for that swing, and not beside it.</summary>
    public bool Beyond { get; init; }

    /// <summary>How far the drawn weapon is from their body, in metres. It is 0 or less when it touches them.</summary>
    public float Blade { get; init; }

    /// <summary>By how much they stand higher than the lane or the smear counts, in metres, or below 0 by how much lower. It is 0 for whoever is as high.</summary>
    public float Above { get; init; }
}

/// <summary>
/// One blow with which somebody comes at you: they draw back and turn with you, commit themselves, come in, and strike along a curve. All of it is the game's data.
/// It is asked at one moment and keeps nothing. <see cref="Lunging"/> is what goes on.
/// </summary>
/// <param name="Times">How long its parts take, as the blow has them. <see cref="TimesFor"/> says how long it takes against somebody.</param>
/// <param name="Path">How the weapon moves.</param>
/// <param name="Curve">How far it counts.</param>
/// <param name="Turns">How they turn, and until when.</param>
public sealed record Lunge(BlowTimes Times, BlowPath Path, BlowCurve Curve, TurnValues Turns)
{
    /// <summary>How near the blow brings them, from one middle to the other, and how far they come in at most, in metres. Without a number they stay where they are.</summary>
    public float ComesTo { get; init; }
    public float ComesAtMost { get; init; }

    /// <summary>How fast they come in at most, in metres a second. Whoever was held up doesn't make up for it faster than that.</summary>
    public float ComesAtSpeed { get; init; } = 9;

    /// <summary>How high it carries them, in metres.</summary>
    public float Leaps { get; init; }

    /// <summary>How far ahead of somebody who moves they aim: 0 is where that one is, and 1 where that one would be at the hit point.</summary>
    public float AimsAhead { get; init; }

    /// <summary>
    /// How far off somebody can be at most when it begins, so that it can still meet them, in metres: as far as it counts and as far as it comes in. Whoever is seen
    /// from outside is met by the drawn weapon alone, and that is less (<see cref="CouldMeet"/>).
    /// </summary>
    public float Reach => ComesAtMost + MathF.Max(Curve.Drawn, Curve.Climax);

    /// <summary>How long the weapon is.</summary>
    public float Length => Path.LengthFor(Curve.Drawn);

    /// <summary>How long it takes against somebody who is struck at like that, and when the commitment is.</summary>
    /// <param name="at">How they are struck at.</param>
    /// <param name="longer">How many times as long the arm takes to go back, as it does for whoever can't see it.</param>
    public BlowTimes TimesFor(in StruckAt at, float longer = 1) => Turns.Times(Times with { Back = Times.Back * longer }, at.LeastTime, Curve.GrowsFrom);

    /// <summary>What a swing from the side counts in so far into the strike, for the one who sees it from inside: the drawn weapon carried on along its own line, and its front ahead of that.</summary>
    public Smear SmearAt(float into) => SmearAt(Path.At(into), Curve.Reaches(into));

    /// <summary>The same for an arm that whoever draws the blow has already, so that both are of one moment to the last digit.</summary>
    /// <param name="arm">Where the arm is.</param>
    /// <param name="reaches">How far the blow counts then.</param>
    public Smear SmearAt(in WeaponArm arm, float reaches)
    {
        Vector2 hand = new(arm.Hand.X, arm.Hand.Z), blade = new(arm.Blade.X, arm.Blade.Z), way = Vector2.Normalize(blade);
        float along = Vector2.Dot(hand, way), under = along * along - hand.LengthSquared() + reaches * reaches;
        float far = MathF.Max(blade.Length() * Length, under > 0 ? MathF.Sqrt(under) - along : 0);
        int side = Curve.From switch { SwingsFrom.Right => 1, SwingsFrom.Left => -1, _ => 0 };
        (float sin, float cos) = MathF.SinCos(side * Curve.Leads * MathF.PI / 180);
        return new(hand, hand + way * far, hand + new Vector2(way.X * cos - way.Y * sin, way.X * sin + way.Y * cos) * far);
    }

    /// <summary>Where the hand and the tip of the weapon are so far into the strike.</summary>
    public (Vector3 Hand, Vector3 Tip) WeaponAt(float into, in Striker by)
    {
        WeaponArm arm = Path.At(into);
        return (by.At(arm.Hand), by.At(arm.Hand + arm.Blade * Length));
    }

    /// <summary>
    /// Where somebody is to it at one moment of the strike, and whether it meets them. The drawn weapon meets any part of a body. The lane of a blow straight ahead
    /// asks for the middle, and the smear of a swing for any part, because it comes across the whole view.
    /// </summary>
    /// <remarks>
    /// It is asked all through the strike, so whoever walks into the blade is met a moment sooner, and at last at exactly the hit point, which is where it counts
    /// furthest. A blow meets each person once: whoever asks keeps whom it has met, because only they know whether a wall was in between.
    /// </remarks>
    /// <param name="into">How far into the strike, from 0 to 1, which is the hit point.</param>
    /// <param name="by">Who strikes, as they really stand now.</param>
    /// <param name="feet">Where the other one's feet are.</param>
    /// <param name="body">And the room that one takes.</param>
    /// <param name="at">How that one is struck at.</param>
    public LungeNear Near(float into, in Striker by, Vector3 feet, BodySize body, in StruckAt at)
    {
        (float ahead, float aside) = by.Where(feet);
        WeaponArm arm = Path.At(into);
        float near = Lines.Near(by.At(arm.Hand), by.At(arm.Hand + arm.Blade * Length), feet, body, out _), above = Above(by.Feet.Y + by.Rise, feet.Y, body.Height);
        bool blade = near <= body.Radius, sweeps = Curve.From != SwingsFrom.Ahead, beyond = false;
        float reaches = at.Smear ? Curve.Reaches(into) : 0;
        float gap = sweeps && reaches > 0 ? SmearAt(arm, reaches).From(new(aside, ahead), out beyond) - body.Radius : float.PositiveInfinity;
        bool lane = !sweeps && ahead > 0 && ahead <= reaches && MathF.Abs(aside) <= Curve.ToSide;
        bool smear = (sweeps ? gap <= 0 : lane) && above == 0;
        return new(blade || smear, blade || lane && ahead <= Curve.Drawn, ahead, aside) { Gap = gap, Beyond = beyond, Blade = near - body.Radius, Above = above };
    }

    /// <summary>
    /// Whether it could meet somebody where they are now, if it began now: near enough once it has come in as far as it can, and as high as it counts. It asks for no
    /// side, because whoever strikes turns to them first, and for no wall. It is for whoever thinks about beginning it.
    /// </summary>
    public bool CouldMeet(in Striker by, Vector3 feet, BodySize body, in StruckAt at)
    {
        float far = new Vector2(feet.X - by.Feet.X, feet.Z - by.Feet.Z).Length() - ComesAtMost, smear = Curve.From == SwingsFrom.Ahead ? Curve.Climax : Curve.Climax + body.Radius;
        return (far <= Curve.Drawn + body.Radius || at.Smear && far <= smear) && Above(by.Feet.Y + Leaps, feet.Y, body.Height) <= 0 && Above(by.Feet.Y, feet.Y, body.Height) >= 0;
    }

    /// <summary>
    /// Where it counts, as a line round it at the height of somebody's feet and one metre up, for whoever draws it: the lane, or all that a swing from the side goes over.
    /// It makes a new list each time.
    /// </summary>
    public List<Vector3> Outline(in Striker by, in StruckAt at)
    {
        const float high = 1;
        const int pieces = 8;
        float reaches = at.Smear ? Curve.Climax : Curve.Drawn;
        if (Curve.From == SwingsFrom.Ahead)
        {
            float side = at.Smear ? Curve.ToSide : .05f;
            return [by.At(new(-side, high, 0)), by.At(new(side, high, 0)), by.At(new(side, high, reaches)), by.At(new(-side, high, reaches))];
        }
        List<Vector3> round = [];
        Smear last = default;
        for (int i = 0; i <= pieces; i++)
        {
            float into = Curve.GrowsFrom + (1 - Curve.GrowsFrom) * i / pieces;
            last = SmearAt(Path.At(into), at.Smear ? Curve.Reaches(into) : 0);
            round.Add(by.At(new(last.Far.X, high, last.Far.Y)));
        }
        if (at.Smear) round.Add(by.At(new(last.Front.X, high, last.Front.Y)));
        round.Add(by.At(new(last.Hand.X, high, last.Hand.Y)));
        return round;
    }

    /// <summary>As far about whoever strikes as anybody can be whom it meets at one moment, in metres, counted from anywhere in their body. It is a little too far.</summary>
    internal float Around => MathF.Max(MathF.Max(Path.From.Length(), Path.To.Length()) + Length, MathF.Max(Curve.Drawn, Curve.Climax) + Curve.ToSide) + Leaps + High;

    private float High => Curve.High ?? Highest(Path.At(1), Length);

    private static float Highest(in WeaponArm arm, float length) => MathF.Max(arm.Hand.Y, arm.Hand.Y + arm.Blade.Y * length);

    /// <summary>By how much somebody is higher than where it counts, or below 0 by how much lower.</summary>
    private float Above(float from, float feet, float height) => MathF.Max(0, feet - from - High) is > 0 and float over ? over : MathF.Min(0, feet + height - from - Curve.Low);
}

/// <summary>Whom a blow is meant for, as they are now: where their feet are, and how fast they have been going lately, in metres a second.</summary>
public readonly record struct LungeTarget(Vector3 Feet, Vector3 Going = default);

/// <summary>Where a blow moves whoever strikes in one step. Whoever moves the body turns it, adds the way, and stops at walls and other bodies.</summary>
/// <param name="Yaw">Which way they face from now on.</param>
/// <param name="By">How far they come in now.</param>
/// <param name="Rise">How high a leap has them. It is only where they are drawn and what their weapon reaches: their feet stay on the ground.</param>
/// <param name="Commits">Whether they have committed themselves in this step.</param>
public readonly record struct LungeStep(float Yaw, Vector3 By, float Rise, bool Commits);

/// <summary>
/// How somebody comes at another with a <see cref="Lunge"/>: they turn no faster than their values have it, commit themselves, and come in without turning any more.
/// When all that is comes from <see cref="Doing"/>, which has the one clock. It moves nobody.
/// </summary>
/// <remarks>
/// While a blow is under way the feet are the blow's: whoever walks somebody gives their own walking up from the beginning of the warning until the hit point, or the
/// two pull against each other. Between two blows they walk as they like, and turn by <see cref="Between"/>. While a blow is under way, <see cref="Save"/> keeps it for
/// a save in place coordinates; between two blows they turn from standing still after loading.
/// </remarks>
public sealed class Lunging
{
    /// <summary>How fast somebody who has leapt comes down again when the blow is over or was broken off, in metres a second.</summary>
    private const float Down = 3;

    /// <summary>The longest piece of a blow that is worked out at once, in seconds. In the strike it is shorter, for a weapon is fast.</summary>
    internal const float PieceStep = 1f / 120, InStrikeStep = 1f / 480;
    private const float Piece = PieceStep, InStrike = InStrikeStep;

    private Vector3 from;
    private float comes;
    private double committed;

    /// <summary>The place in whose coordinates Strikes asks, which is the one where the blow began. The scene's own can move.</summary>
    internal string Place { get; set; } = "";

    /// <summary>Whom the weapon has met whose guard may still be up by the hit point.</summary>
    internal List<ActorId> Waiting { get; } = [];

    /// <summary>The blow they are at, or were last.</summary>
    public Lunge? Lunge { get; private set; }

    /// <summary>Whether they have committed themselves, and turn no more.</summary>
    public bool IsCommitted { get; private set; }

    /// <summary>How high a leap has them now, in metres.</summary>
    public float Rise { get; private set; }

    /// <summary>How fast they turn now, in radians a second.</summary>
    public float Spin { get; private set; }

    /// <summary>They begin a blow. <see cref="Doing"/> is told of it too, with the times that <see cref="Actors.Lunge.TimesFor"/> gives.</summary>
    public void Begins(Lunge lunge)
    {
        ArgumentNullException.ThrowIfNull(lunge);
        (Lunge, IsCommitted, comes) = (lunge, false, 0);
        Waiting.Clear();
    }

    /// <summary>
    /// How long until a blow has to be asked again, in seconds: at the moments that <see cref="Doing.Until"/> has, often enough in between that they turn
    /// smoothly, and in the strike so often that no blade goes past somebody. A game that cuts its time there gets the same from a long step as from many short ones.
    /// </summary>
    public static float Until(Doing doing)
    {
        ArgumentNullException.ThrowIfNull(doing);
        return doing.LungeUntil(Piece, InStrike);
    }

    /// <summary>One step of the blow, after <see cref="Doing.Step(float)"/>.</summary>
    /// <param name="seconds">How long it is.</param>
    /// <param name="doing">What they are doing.</param>
    /// <param name="me">How they really stand now.</param>
    /// <param name="target">Whom it is meant for, or null for nobody. Then they don't come in.</param>
    /// <param name="toward">Which way they turn when it is meant for nobody. Without one they strike the way they face.</param>
    public LungeStep Goes(float seconds, Doing doing, in Striker me, in LungeTarget? target, Vector3 toward = default)
    {
        ArgumentNullException.ThrowIfNull(doing);
        if (Lunge is not Lunge lunge || !doing.LungeGoesParts(out BlowTimes times, out float into, out bool hasCommitted)) return new(me.Yaw, default, Rise, false);
        double at = into;
        if (!IsCommitted)
        {
            float yaw = me.Yaw;
            Vector3 aim = me.Feet;
            if (target is LungeTarget whom)
            {
                aim = whom.Feet + whom.Going * (lunge.AimsAhead * MathF.Max(0, times.HitsAt - (float)at));
                toward = aim - me.Feet;
            }
            if (target is not null || toward != default) (yaw, _) = InWarning(me.Yaw, Facing.Yaw(toward with { Y = 0 }, me.Yaw), lunge.Turns, seconds, times.CommitsAt - (float)at);
            if (!hasCommitted) return new(yaw, default, Rise, false);
            (IsCommitted, committed, Spin, from) = (true, at, 0, me.Feet);
            comes = Math.Clamp(Vector3.Dot((aim - me.Feet) with { Y = 0 }, Facing.Forward(yaw)) - lunge.ComesTo, 0, lunge.ComesAtMost);
            return new(yaw, default, Rise, true);
        }
        float whole = times.HitsAt - (float)committed, far = Eased((float)(at - committed) / whole);
        Rise = lunge.Leaps * far;
        // What a push took off their way in they don't make up for while it lasts, and what a wall held back isn't there at all.
        float goes = comes * far - Vector3.Dot(me.Feet - from, me.Ahead);
        return new(me.Yaw, goes > 0 && !doing.IsPushed ? me.Ahead * MathF.Min(goes, lunge.ComesAtSpeed * seconds) : default, Rise, false);
    }

    /// <summary>What a save keeps of a lunge that is under way, in place coordinates.</summary>
    public LungeState Save() => new(Place, IsCommitted, from, comes, committed, Rise, Spin, Waiting.Count > 0 ? [.. Waiting] : null);

    /// <summary>Goes on with a lunge from a save.</summary>
    public void Restore(LungeState saved, Lunge? lunge)
    {
        ArgumentNullException.ThrowIfNull(saved);
        (Place, Lunge, IsCommitted, from, comes, committed, Rise, Spin) = (saved.Place, lunge, saved.IsCommitted, saved.From, saved.Comes, saved.Committed, saved.Rise, saved.Spin);
        Waiting.Clear();
        if (saved.Waiting is not null) Waiting.AddRange(saved.Waiting);
    }

    internal void RestoreRise(float rise) => Rise = MathF.Max(0, rise);

    /// <summary>Whoever has leapt comes down again, for each step in which no blow is under way.</summary>
    public void ComesDown(float seconds) => Rise = MathF.Max(0, Rise - Down * seconds);

    /// <summary>They stand still at once, on the ground, as somebody who fell, slept or was put somewhere else.</summary>
    public void Stops()
    {
        Ends();
        Rise = 0;
    }

    /// <summary>Their blow is over or was lost. Of it nothing is left, but whoever has leapt is still to come down.</summary>
    internal void Ends()
    {
        (Lunge, IsCommitted, comes, Spin) = (null, false, 0, 0);
        Waiting.Clear();
    }

    /// <summary>Turns them toward a yaw between two blows. Returns which way they face then, and how far off they were, in radians.</summary>
    public (float Yaw, float Off) Between(float yaw, float to, in TurnValues turns, float seconds) => Turn(yaw, to, turns.Between, turns.Smooth, seconds, float.PositiveInfinity);

    /// <summary>
    /// Turns them as they do in a warning, for a game whose blow or shot commits itself by a rule of its own. A <see cref="Actors.Lunge"/> does that by itself.
    /// </summary>
    /// <param name="yaw">Which way they face.</param>
    /// <param name="to">Which way they want to.</param>
    /// <param name="turns">How they turn.</param>
    /// <param name="seconds">For how long.</param>
    /// <param name="left">In how long they have to stand still again.</param>
    public (float Yaw, float Off) InWarning(float yaw, float to, in TurnValues turns, float seconds, float left = float.PositiveInfinity) => Turn(yaw, to, turns.InWarning, turns.Smooth, seconds, left);

    private (float Yaw, float Off) Turn(float yaw, float to, float degrees, float smooth, float seconds, float left)
    {
        float most = degrees * MathF.PI / 180, off = MathF.IEEERemainder(to - yaw, MathF.Tau);
        if (seconds <= 0) return (yaw, off);
        if (smooth < .005f) Spin = Math.Clamp(off / seconds, -most, most);
        else
        {
            float gains = MathF.Max(most, .01f) / smooth;
            // They may come from something in which they turned faster, as from between two blows into a warning.
            Spin = Math.Clamp(Spin, -most, most);
            // As fast as they can still stop from, at the right place and in time.
            float wants = MathF.Min(most, MathF.Min(MathF.Sqrt(2 * gains * MathF.Abs(off)), gains * MathF.Max(0, left)));
            wants = MathF.CopySign(MathF.Min(wants, MathF.Abs(off) / seconds), off);
            Spin += Math.Clamp(wants - Spin, -gains * seconds, gains * seconds);
        }
        return (MathF.IEEERemainder(yaw + Spin * seconds, MathF.Tau), off);
    }

    private static float Eased(float far) => Math.Clamp(far, 0, 1) is float t ? t * t * (3 - 2 * t) : 0;
}

/// <summary>What a save keeps of <see cref="Lunging"/> while a blow is under way, as plain values. <see cref="From"/> is in <see cref="Place"/>'s coordinates.</summary>
public sealed record LungeState(string Place, bool IsCommitted, Vector3 From, float Comes, double Committed, float Rise, float Spin, IReadOnlyList<ActorId>? Waiting = null);

/// <summary>How near lines come to bodies.</summary>
public static class Lines
{
    /// <summary>How near a line comes to the middle line of somebody who stands there, in metres, and where on the line that is. Within the radius of the body it touches them.</summary>
    public static float Near(Vector3 from, Vector3 to, Vector3 feet, BodySize body, out Vector3 on)
    {
        Vector3 low = feet + Vector3.UnitY * body.Radius, up = Vector3.UnitY * MathF.Max(0, body.Height - 2 * body.Radius), along = to - from, off = from - low;
        float a = along.LengthSquared(), e = up.LengthSquared(), f = Vector3.Dot(up, off), c = Vector3.Dot(along, off), b = Vector3.Dot(along, up), under = a * e - b * b;
        float s = under > 1e-6f ? Math.Clamp((b * f - c * e) / under, 0, 1) : 0, t = e > 1e-8f ? Math.Clamp((b * s + f) / e, 0, 1) : 0;
        s = a > 1e-8f ? Math.Clamp((b * t - c) / a, 0, 1) : 0;
        on = from + along * s;
        return Vector3.Distance(on, low + up * t);
    }
}
