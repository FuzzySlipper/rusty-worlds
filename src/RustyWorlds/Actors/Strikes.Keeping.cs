using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using Rusty.Engine.Entities;

namespace RustyWorlds.Actors;

// Casts that are kept up after they have left the hand.
public sealed partial class Strikes
{
    /// <summary>What everybody keeps up as it is now, and in the same order whose it is, to find those that were lost.</summary>
    private readonly List<KeptUp> keptUp = [];
    private readonly List<(Doing Doing, Doing.HandLane Lane, Upheld Up)> ups = [];

    /// <summary>Everything that somebody keeps up now, for whoever draws it.</summary>
    public ReadOnlySpan<KeptUp> KeptUp => CollectionsMarshal.AsSpan(keptUp);

    /// <summary>It leaves the hand and acts for the first time, or it goes to nobody or isn't paid for, and nothing begins.</summary>
    private void Begins(ActorId who, Doing doing, Doing.HandLane lane, Attack attack, Cast cast, Keeping keeps)
    {
        Standing own = StandingOf(who);
        Vector3 from = StartOf(who, attack, own);
        Nearly? nearly = Note(own, doing, lane);
        ActorId? at = cast.To switch { CastTo.Oneself => who, CastTo.Somebody => lane.At ?? Ahead(who, attack, lane.Aim), _ => lane.At };
        string? why = cast.To == CastTo.Somebody ? WhyNobody(who, at, attack, cast, own, from, nearly, out _) : null;
        if (why is null && (!roster.TryGet(who, out Actor? actor) || !rules.LetsGo(who, actor, attack))) why = WhyMissed.NotPaid;
        if (why is not null)
        {
            lane.Nearly = null;
            Keep(who, attack, nearly, nearly?.Best is null ? why : null);
            Tell(who, new News(NewsKind.Missed, lane.At, Why: why));
            doing.LeavesOff(lane);
            return;
        }
        Upheld up = new(at) { Wants = lane.Aim };
        lane.Keeps(up);
        lane.Loosed = true;
        if (lane.At is ActorId meant && attack.IsHarmful && pressed.TryGetValue(meant, out Pressed? on)) on.Of(who).Noticed();
        ups.Add((doing, lane, up));
        keptUp.Add(new(who, attack, own.Place, roster.InPlace(own.Place, from), lane.Aim, 0));
        Acts(who, doing, lane, attack, cast, up);
    }

    /// <summary>Time passes for one who keeps something up. It goes to exactly each beat and to its end, so a long step comes to the same as many short ones.</summary>
    private void GoesOnKeeping(ActorId who, Doing doing, Doing.HandLane lane, Attack attack, Upheld up)
    {
        Cast cast = attack.Cast!;
        Keeping keeps = cast.Keeps!;
        // Whatever it met at once may have struck back.
        if (lane.Up != up || !roster.TryGet(who, out Actor? actor)) return;
        float whole = lane.IntoTotal - attack.WindUp;
        if (lane.HasLetGo) Over(who, doing, lane, attack, up, "let go");
        else if (rules.Breaks(who, actor, attack) is string broken) Over(who, doing, lane, attack, up, broken, breaks: true);
        else
        {
            while (true)
            {
                float next = MathF.Min(up.Beats * keeps.Every, keeps.Longest), goes = MathF.Min(next, whole);
                TurnsBeam(who, lane, attack, cast, up, keeps.Turns * MathF.Max(0, goes - up.For));
                up.For = MathF.Max(up.For, goes);
                if (next > whole + Least) break;
                // Whoever has lost them by the last moment hasn't held it to the last.
                string? gone = WhyLeft(who, attack, cast, up);
                if (gone is not null || next >= keeps.Longest)
                {
                    Over(who, doing, lane, attack, up, gone);
                    break;
                }
                if (!roster.TryGet(who, out actor) || !rules.Pays(who, actor, attack, up.Beats))
                {
                    if (lane.Up == up) Over(who, doing, lane, attack, up, WhyMissed.NotPaid);
                    break;
                }
                if (lane.Up != up) return;
                Acts(who, doing, lane, attack, cast, up);
                if (lane.Up != up) return;
            }
            // Between two beats it is over as well once they are gone.
            if (lane.Up == up && WhyLeft(who, attack, cast, up) is string left) Over(who, doing, lane, attack, up, left);
        }
        if (lane.Up == up) Shows(who, lane, attack, cast, up);
        else if (ReferenceEquals(lane.Making, attack) && lane.Is == DoingIs.Recovery && lane.IntoTotal >= lane.Whole) doing.Stop(lane);
    }

    /// <summary>Why it can't go to somebody any more, or null while it can.</summary>
    private string? WhyLeft(ActorId who, Attack attack, Cast cast, Upheld up)
    {
        if (cast.To != CastTo.Somebody) return null;
        Standing own = StandingOf(who);
        return WhyNobody(who, up.At, attack, cast, own, StartOf(who, attack, own), null, out _);
    }

    /// <summary>A beam goes after where they look, or after whoever it is meant for, as fast as it can turn.</summary>
    private void TurnsBeam(ActorId who, Doing.HandLane lane, Attack attack, Cast cast, Upheld up, float most)
    {
        if (cast.To != CastTo.Line || most <= 0) return;
        if (!lane.IsAimed && up.At is ActorId at && StandingOf(who) is var own && Here(at, own.Place) is Standing met && Pointed(met.Middle - StartOf(who, attack, own)) is Vector3 to) up.Wants = to;
        float off = MathF.Acos(Math.Clamp(Vector3.Dot(lane.Aim, up.Wants), -1, 1));
        if (off <= most)
        {
            lane.Aim = up.Wants;
            return;
        }
        // Right behind them there is no shortest way round, so it goes across the floor.
        Vector3 axis = Vector3.Cross(lane.Aim, up.Wants);
        axis = axis.LengthSquared() > 1e-8f ? Vector3.Normalize(axis) : Vector3.UnitY;
        lane.Aim = Vector3.Normalize(Vector3.Transform(lane.Aim, Quaternion.CreateFromAxisAngle(axis, most)));
    }

    /// <summary>One beat.</summary>
    private void Acts(ActorId who, Doing doing, Doing.HandLane lane, Attack attack, Cast cast, Upheld up)
    {
        Standing own = StandingOf(who);
        Vector3 from = StartOf(who, attack, own);
        Nearly? nearly = lane.Nearly;
        int beat = up.Beats++;
        Meeting? meets = null;
        ActorId? whom = up.At;
        Vector3 at = own.Feet;
        if (cast.To == CastTo.Line)
        {
            Shot line = LineOf(who, lane, attack, own, from);
            meets = Meets(line, attack.Reach, nearly, out _);
            (whom, at) = (meets?.Who, from + lane.Aim * (meets?.After ?? attack.Reach));
            nearly?.Goes(own.Place, line.At, roster.InPlace(own.Place, at));
        }
        Standing met = whom is ActorId one && Here(one, own.Place) is Standing there ? there : own;
        if (cast.To != CastTo.Line || whom is not null) at = met.Feet;
        rules.Casts(new CastAt(who, attack, new Spot(own.Place, roster.InPlace(own.Place, at), met.Yaw), whom) { Beat = beat });
        if (lane.Up != up) return;
        if (meets?.Thing is Breakable thing) rules.Struck(who, attack, thing);
        else if (whom is ActorId struck && cast.Harms && cast.To != CastTo.Oneself)
        {
            if (Here(struck, own.Place) is not null) Land(who, attack, struck, own.Place, nearly, cast.To == CastTo.Line ? lane.Aim : Turned(attack.Way, met.Middle - from, own.Yaw), met.From(from), up);
        }
        else if (whom is ActorId reached && !up.Has(reached))
        {
            up.Takes(reached, 0);
            nearly?.Reaches(reached, Name(reached));
            Tell(who, new News(NewsKind.Landed, reached));
        }
    }

    /// <summary>A beam as the shot that it would be, for whom it meets.</summary>
    private Shot LineOf(ActorId who, Doing.HandLane lane, Attack attack, in Standing own, Vector3 from) => new(who, attack, own.Place, roster.InPlace(own.Place, from), lane.Aim, 0);

    /// <summary>Where it is at the end of a step, or at its own end.</summary>
    private void Shows(ActorId who, Doing.HandLane lane, Attack attack, Cast cast, Upheld up)
    {
        int i = IndexOf(up);
        Standing own = StandingOf(who);
        Vector3 from = StartOf(who, attack, own), way = lane.Aim;
        // One who has gone leaves it as far as it went.
        float far = keptUp[i].Far;
        ActorId? whom = up.At;
        if (cast.To == CastTo.Line)
        {
            Meeting? meets = Meets(LineOf(who, lane, attack, own, from), attack.Reach, null, out _);
            (whom, far) = (meets?.Who, meets?.After ?? attack.Reach);
        }
        else if (whom is ActorId at && at != who && Here(at, own.Place) is Standing met)
        {
            far = Vector3.Distance(from, met.Middle);
            way = Pointed(met.Middle - from) ?? way;
        }
        keptUp[i] = new(who, attack, own.Place, roster.InPlace(own.Place, from), way, far) { Who = whom, For = up.For, Beats = up.Beats };
    }

    /// <summary>It is over, and the recovery begins.</summary>
    private void Over(ActorId who, Doing doing, Doing.HandLane lane, Attack attack, Upheld up, string? why, bool breaks = false)
    {
        // The game hears where it is now, and not where it was a step ago.
        if (roster.TryGet(who, out _)) Shows(who, lane, attack, attack.Cast!, up);
        KeptUp last = Leaves(IndexOf(up), up);
        Nearly? nearly = lane.Nearly;
        (lane.Nearly, lane.IsOver) = (null, true);
        doing.LeavesOff(lane);
        Keep(who, attack, nearly);
        Tell(who, new News(breaks ? NewsKind.BrokeOff : NewsKind.Ended, up.At == who ? null : up.At, Why: why));
        rules.Kept(last, why);
    }

    private KeptUp Leaves(int i, Upheld up)
    {
        KeptUp last = keptUp[i] with { For = up.For, Beats = up.Beats };
        ups.RemoveAt(i);
        keptUp.RemoveAt(i);
        return last;
    }

    private int IndexOf(Upheld up)
    {
        for (int i = 0; i < ups.Count; i++) if (ups[i].Up == up) return i;
        throw new InvalidOperationException("Something is kept up that Strikes doesn't know.");
    }

    /// <summary>Whoever was struck down, staggers, sleeps or has left keeps nothing up any more, and the game hears of it.</summary>
    private void LosesUp()
    {
        for (int i = ups.Count - 1; i >= 0; i--)
        {
            (Doing doing, Doing.HandLane lane, Upheld up) = ups[i];
            if (lane.Up == up && doing.Seen == step && lane.Is == DoingIs.Keeping) continue;
            KeptUp last = Leaves(i, up);
            if (lane.Up == up) doing.Stop(lane);
            rules.Kept(last, WhyMissed.BrokenOff);
            // The game may have ended others by it.
            i = Math.Min(i, ups.Count);
        }
    }
}
