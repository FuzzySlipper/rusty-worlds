using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>Something that happened, and with which of them.</summary>
internal readonly record struct Told(string What, int Foe);

/// <summary>
/// You and one enemy or two, and the blows between you. An enemy's blow counts along a strip that reaches further than the weapon at its
/// climax, and yours goes by the line from your eyes. Either side can guard. All of it is in docs/fighting.md, and this is there to try it: it knows no
/// armour, and nothing of it is saved.
/// </summary>
/// <param name="values">The numbers, which can change at any moment.</param>
/// <param name="barriers">What stands in the way of a blow and of a body, or null for open ground.</param>
/// <param name="dice">What the dice begin with.</param>
internal sealed class RingFight(RingValues values, Barriers? barriers, uint dice = 1)
{
    /// <summary>The room you take.</summary>
    internal static readonly BodySize Body = new(.3f, 1.8f);

    /// <summary>The longest piece of a step that is worked out at once, in seconds. In a strike it is shorter, for the weapon is fast.</summary>
    private const float Piece = 1f / 120, InStrike = 1f / 480;

    /// <summary>Somebody further than this from the middle of your view, as a cosine, is behind you: you don't see his warning.</summary>
    private const float InView = .5f;

    private readonly List<Fighter> foes = [];
    private int blows;

    /// <summary>How long the fight has gone on, in seconds.</summary>
    internal double Clock { get; private set; }

    internal RingValues Values => values;
    internal IReadOnlyList<Fighter> Foes => foes;

    /// <summary>What the game has to say about guards.</summary>
    internal GuardRules Rules { get; init; } = GuardRules.Usual;

    /// <summary>The one kind of blow that they strike, or null for all they can.</summary>
    internal Blow? Only { get; init; }

    /// <summary>The blow that the look from above shows: the last that came to its end, or the one under way before any has.</summary>
    internal Seen? Last { get; private set; }

    // You.
    internal Vector3 You { get; private set; }

    /// <summary>Which way you look across the floor, and how fast you have been going lately.</summary>
    internal Vector3 Looks { get; private set; } = -Vector3.UnitZ;
    internal Vector3 Going { get; private set; }
    internal Vector3 YourMiddle => You + Vector3.UnitY * (Body.Height / 2);

    /// <summary>What you are at: your blow, your guard and your breath.</summary>
    internal YourSide Yours => yours ??= new YourSide(this, dice + 104729);
    private YourSide? yours;

    /// <summary>What came of your last blow, in a sentence.</summary>
    internal string? YourCame { get; private set; }

    internal int Struck { get; private set; }
    internal int Missed { get; private set; }
    internal int Stopped { get; private set; }
    internal int YouStruck { get; private set; }

    /// <summary>How many of your blows he has stopped with his guard.</summary>
    internal int YouWereStopped { get; private set; }

    /// <summary>Which way his last blow threw you, as you see it: to the right, up and ahead.</summary>
    internal Vector3 YouThrown { get; private set; }

    /// <summary>What happened in the last step, for the sounds and whoever plays in words.</summary>
    internal List<Told> Happened { get; } = [];

    /// <summary>Which blows a guard stopped in the last step, yours or an enemy's. A game can answer to them as it likes.</summary>
    internal List<Stopped> Stops { get; } = [];

    internal void Begin(Vector3 his, Vector3 yours)
    {
        You = yours;
        foes.Clear();
        foes.Add(new Fighter(this, 1, behind: false, dice));
        foes[0].Stand(his, Facing.Yaw(yours - his));
        Looks = Vector3.Normalize((his - yours) with { Y = 0 });
        Joins();
    }

    /// <summary>Has a second one come or go, as the values say.</summary>
    private void Joins()
    {
        bool behind = values.Second == RingValues.Behind;
        if (values.Second == joined) return;
        joined = values.Second;
        if (foes.Count > 1) foes.RemoveAt(1);
        if (values.Second == RingValues.Alone) return;
        Vector3 right = new(-Looks.Z, 0, Looks.X), at = behind ? You - Looks * values.FoeOf(2).Threatens : foes[0].Feet + right * 2, way = at - You;
        float far = way.Length();
        // Not in a wall.
        if (far > .01f) at = You + way / far * MathF.Max(1, MathF.Min(far, Clear(YourMiddle, way / far, far + 1) - 1));
        Fighter second = new(this, 2, behind, dice + 7919);
        second.Stand(at, Facing.Yaw(You - at));
        foes.Add(second);
    }

    private string joined = RingValues.Alone;

    /// <summary>Begins your own blow. A hard one comes from above, and the light ones from either side in turn.</summary>
    internal bool Strike(bool hard)
    {
        if (!Yours.Strike(hard)) return false;
        foreach (Fighter foe in foes) foe.SeesYourBlow();
        return true;
    }

    /// <summary>One step of the world. You are where your feet are at its end, and went there evenly.</summary>
    /// <param name="seconds">How long it is.</param>
    /// <param name="feet">Where your feet are now.</param>
    /// <param name="eyes">Your eyes.</param>
    /// <param name="way">Which way they look.</param>
    internal void Step(float seconds, Vector3 feet, Vector3 eyes, Vector3 way)
    {
        Happened.Clear();
        Stops.Clear();
        Joins();
        Vector3 before = You, flat = way with { Y = 0 };
        if (flat.LengthSquared() > 1e-6f) Looks = Vector3.Normalize(flat);
        Vector3 speed = seconds > 0 ? (feet - before) with { Y = 0 } / seconds : default;
        // What you do for a tenth of a second is where you are going, and not each single step.
        Going = Vector3.Lerp(Going, speed, Math.Clamp(seconds / .1f, 0, 1));
        float left = seconds, done = 0;
        while (left > 1e-6f)
        {
            float most = Piece;
            foreach (Fighter foe in foes) most = MathF.Min(most, MathF.Min(foe.Until, foe.Does == Doing.Strike ? InStrike : Piece));
            most = MathF.Min(most, Yours.Until);
            float piece = Math.Clamp(most, 1e-6f, left);
            left -= piece;
            done += piece;
            You = Vector3.Lerp(before, feet, done / seconds);
            Clock += piece;
            Yours.Step(piece, eyes + You - feet, way);
            foreach (Fighter foe in foes) foe.Step(piece);
        }
        You = feet;
    }

    // What an enemy asks, and tells.

    /// <summary>Whether nothing solid stands between two spots.</summary>
    internal bool Free(Vector3 from, Vector3 to) => barriers?.Stops(Reaching.Blow, from, to) != true;

    /// <summary>How far a body can go that way before something solid is in it, in metres.</summary>
    internal float Clear(Vector3 from, Vector3 way, float far) => barriers?.Clear(Reaching.Body, from, from + way * far) ?? far;

    /// <summary>Whether he stands where you don't see him.</summary>
    internal bool Unseen(Fighter foe) => (foe.Feet - You) with { Y = 0 } is var to && to.LengthSquared() > 1e-4f && Vector3.Dot(Vector3.Normalize(to), Looks) < InView;

    /// <summary>
    /// Whether he may begin a blow that would hit so long from now. Two hit points are never too close together, and somebody behind you waits
    /// while another strikes.
    /// </summary>
    internal bool HasTurn(Fighter foe, float hitsIn)
    {
        foreach (Fighter other in foes) if (other != foe && other.HitsIn is float his && (Unseen(foe) || MathF.Abs(his - hitsIn) < values.Apart)) return false;
        return true;
    }

    internal Seen Begins(Blow blow, FoeValues his, Fighter foe)
    {
        Seen seen = new(++blows, blow, his, foe.Number, values.Write()) { Started = Clock };
        // You may have had your guard up long before he began.
        if (Yours.Holds && Yours.AskedAt is double asked) seen.Asked = asked - Clock;
        if (Yours.CountsSince is double since) seen.Counted = since - Clock;
        if (Last is null) Last = seen;
        return seen;
    }

    internal void Tell(string what, Fighter foe) => Happened.Add(new(what, foe.Number));

    internal void Hit(Fighter foe, Blow blow)
    {
        Last = foe.Last;
        Struck++;
        Vector3 thrown = Swing.Turned(Swing.WayOf(blow), foe.Yaw), right = new(-Looks.Z, 0, Looks.X);
        YouThrown = new(Vector3.Dot(thrown, right), thrown.Y, Vector3.Dot(thrown, Looks));
        Tell("hit", foe);
    }

    /// <summary>Your guard has stopped his blow.</summary>
    internal void Stop(Fighter foe, bool broke)
    {
        Last = foe.Last;
        Stops.Add(Last!.Stopped!.Value);
        Stopped++;
        Tell(broke ? "broke" : "stopped", foe);
    }

    // What becomes of your guard is written down with his blow, and for a second after it, to say how late one came.

    /// <summary>Something about your guard, with the moment at which it was.</summary>
    internal void Notes(string what)
    {
        foreach (Fighter foe in foes) if (Lately(foe) is Seen seen) seen.Keys.Add((Clock - seen.Started, what));
    }

    /// <summary>You asked for your guard.</summary>
    internal void Asked()
    {
        foreach (Fighter foe in foes) if (Lately(foe) is { } seen && (seen.Asked is null || Clock - seen.Started <= seen.Over)) seen.Asked = Clock - seen.Started;
        Notes("asked");
    }

    /// <summary>Your guard has begun to count, or counts no more.</summary>
    internal void Turned(bool counts)
    {
        foreach (Fighter foe in foes)
        {
            // After the blow only one that comes too late is of interest.
            if (Lately(foe) is not { } seen || seen.Came != Came.UnderWay && (!counts || seen.GuardIsUp)) continue;
            double at = Clock - seen.Started;
            if (counts) (seen.Counted, seen.Down) = (at, null);
            else seen.Down = at;
        }
        Notes(counts ? "counts" : "counts-no-more");
    }

    private Seen? Lately(Fighter foe) => foe.Last is { } seen && (seen.Came == Came.UnderWay || Clock - seen.Started - seen.Over < 1) ? seen : null;

    internal void Miss(Fighter foe)
    {
        Last = foe.Last;
        Missed++;
        Tell("missed", foe);
    }

    // Your own blow.

    /// <summary>Your blow is at its hit point.</summary>
    internal void YourBlowFalls(Vector3 eyes, Vector3 way)
    {
        List<(Fighter Foe, string By)> met = Reached(eyes, way);
        if (met.Count == 0)
        {
            YourCame = "Your blow met nobody.";
            Happened.Add(new("you miss", 0));
            return;
        }
        Vector3 goes = Swing.WayOf(Yours.Blow);
        if (Yours.Blow == Blow.Above) goes = Vector3.Normalize(goes + Vector3.UnitZ * values.Yours.Leans);
        List<string> came = [];
        foreach ((Fighter foe, string by) in met)
        {
            string whom = foes.Count == 1 ? "him" : foe.Number == 1 ? "the first" : "the second";
            Guarded guarded = foe.Guards(Yours.Hard, out GuardedBlow at);
            if (at.OpensFor > 0) Yours.TurnedAside(at.OpensFor);
            if (guarded is Guarded.Stopped or Guarded.Broke)
            {
                YouWereStopped++;
                came.Add(guarded == Guarded.Broke ? $"You broke the guard of {whom}. He staggers." : $"You struck at {whom}, and his guard stopped it{Stops[^1].Says}.{(at.OpensFor > 0 ? " Your weapon was turned aside, and you are open." : "")}");
                Tell(guarded == Guarded.Broke ? "you break his guard" : "he stops it", foe);
                continue;
            }
            YouStruck++;
            came.Add($"You hit {whom} {by}{(guarded == Guarded.Aside ? ", past his guard" : "")}. He {foe.Struck(Swing.Turned(goes, Facing.Yaw(way)), Yours.Hard && at.Stops <= 0)}.{(at.Stops > 0 ? $" His guard took {at.Stops * 100:0} percent of it." : "")}{(at.Why is string why ? $" He had his {why}." : "")}");
            if (foe.Last is { Came: Came.BrokenOff } broken) Last = broken;
            Tell("you hit", foe);
        }
        YourCame = string.Join(' ', came);
    }

    /// <summary>Whom a blow of yours would strike now, and by what: the one under the crosshair, and with a blow that has a width whoever stands beside them, from the middle outwards.</summary>
    internal List<(Fighter Foe, string By)> Reached(Vector3 eyes, Vector3 way)
    {
        YourValues blow = values.Yours;
        Vector3 end = eyes + way * blow.Reach;
        List<(Fighter Foe, int By, float Far)> found = [];
        foreach (Fighter foe in foes)
        {
            if (!foe.Stands) continue;
            float beside = Between(eyes, end, foe.Feet + Vector3.UnitY * foe.Rise, foe.Kind.Body, out Vector3 on) - foe.Kind.Body.Radius;
            int by = beside <= 0 ? 0 : blow.Thick > 0 && beside <= blow.Thick / 2 ? 1 : blow.Width > 0 && beside <= blow.Width / 2 ? 2 : 3;
            // Under the crosshair the nearer one is in front of the other. Beside it, it is the one nearer to the middle.
            if (by < 3 && Free(eyes, on)) found.Add((foe, by, by == 0 ? Vector3.Distance(eyes, on) : beside));
        }
        found.Sort((one, other) => one.By != other.By ? one.By - other.By : one.Far.CompareTo(other.Far));
        if (blow.Width <= 0 && found.Count > 1) found.RemoveRange(1, found.Count - 1);
        return [.. found.Select(one => (one.Foe, one.By switch { 0 => "under the crosshair", 1 => "just beside the crosshair", _ => "with the width of the blow" }))];
    }

    /// <summary>Whether a weapon between two points touches somebody who stands there.</summary>
    internal static bool Touches(Vector3 hand, Vector3 tip, Vector3 feet, BodySize body) => Between(hand, tip, feet, body, out _) <= body.Radius;

    /// <summary>How near a line comes to the middle line of somebody who stands there, and where on the line that is.</summary>
    internal static float Between(Vector3 from, Vector3 to, Vector3 feet, BodySize body, out Vector3 on)
    {
        Vector3 low = feet + Vector3.UnitY * body.Radius, up = Vector3.UnitY * (body.Height - 2 * body.Radius), along = to - from, off = from - low;
        float a = along.LengthSquared(), e = up.LengthSquared(), f = Vector3.Dot(up, off), c = Vector3.Dot(along, off), b = Vector3.Dot(along, up), under = a * e - b * b;
        float s = under > 1e-6f ? Math.Clamp((b * f - c * e) / under, 0, 1) : 0, t = Math.Clamp((b * s + f) / e, 0, 1);
        s = a > 1e-8f ? Math.Clamp((b * t - c) / a, 0, 1) : 0;
        on = from + along * s;
        return Vector3.Distance(on, low + up * t);
    }

    /// <summary>Everything there is to the fight, to the last digit.</summary>
    internal string Everything => $"{string.Join(' ', foes.Select(foe => foe.Everything))} {blows} {Yours.Everything} {Struck} {Missed} {Stopped} {YouStruck} {YouWereStopped}";
}
