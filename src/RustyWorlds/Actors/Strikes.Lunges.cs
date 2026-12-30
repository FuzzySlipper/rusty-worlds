using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

// Attacks that have a Lunge: they are asked in small pieces and from where whoever strikes really stands, which the game says in each of them.
public sealed partial class Strikes
{
    /// <summary>The shortest piece of a step, in seconds, so that each gets on.</summary>
    private const float Least = 1e-6f;

    /// <summary>The longest piece while a shot is in the air, for nobody knows beforehand when that meets somebody.</summary>
    private const float InFlight = 1f / 60;

    /// <summary>By how much a guard may be later than the hit point and still count as up, in seconds.</summary>
    private const float JustUp = 1e-4f;

    /// <summary>Whether anybody is at a lunge, or at anything while there is pressure on somebody.</summary>
    private bool comes;

    /// <summary>Whether anybody has more than one active hand lane at once.</summary>
    private bool overlaps;

    private StruckAt HowStruck(ActorId who) => roster.TryGet(who, out Actor? actor) ? rules.HowStruck(who, actor) : default;

    /// <summary>How long it takes. The one it is meant for may have to have more time than the blow leaves them, and nobody else has.</summary>
    private BlowTimes TimesOf(Attack attack, ActorId? at, float longer = 1) => attack.Lunge is Lunge lunge ? lunge.TimesFor(at is ActorId whom ? HowStruck(whom) : default, longer) : new(attack.WindUp, attack.Lasts, attack.Recovery);

    /// <summary>How far about somebody to look for those whom an attack could meet.</summary>
    private static float Around(Attack attack) => attack.Lunge is Lunge lunge ? lunge.Around + lunge.ComesAtMost : attack.Reach;

    /// <summary>Whether it could meet one of those, if it began now.</summary>
    private bool Could(Attack attack, in Standing own, in Standing met) => attack.Lunge is not Lunge lunge || lunge.CouldMeet(new(own.Feet, own.Yaw), met.Feet, met.Body, HowStruck(met.Who));

    /// <summary>Why a blow at somebody is lost, or null as long as they are there and on their feet.</summary>
    private string? WhyLost(ActorId whom, string place) => Here(whom, place) is not Standing met ? "because whoever it was meant for has left"
        : met.Fate != Fate.Alive ? "because whoever it was meant for is down" : roster.PresenceOf(whom) == Presence.Asleep ? "because whoever it was meant for has fallen asleep" : null;

    /// <summary>
    /// As long as anybody is at a lunge, at more than one lane at once, or at anything while there is pressure on somebody, everybody goes through the step together
    /// and in pieces cut at the earliest due moment across all active lanes, and so do the shots. So whoever strikes or pays first in many short steps also does so in a long one.
    /// </summary>
    private void PassesInPieces(float seconds)
    {
        float left = seconds;
        do
        {
            float piece = shots.Count > 0 ? MathF.Min(left, InFlight) : left;
            bool finePieces = comes;
            foreach (ActorId who in roster.Awake)
            {
                if (!roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) continue;
                bool multi = doing.HasOverlap;
                piece = MathF.Min(piece, MathF.Max(Least, doing.ActorUntil));
                piece = MathF.Min(piece, LaneUntil(doing, doing.Primary, multi, finePieces));
                if (doing.LeftLane is Doing.HandLane leftLane) piece = MathF.Min(piece, LaneUntil(doing, leftLane, multi, finePieces));
                if (doing.NoneLane is Doing.HandLane noneLane) piece = MathF.Min(piece, LaneUntil(doing, noneLane, multi, finePieces));
            }
            Passes(piece);
            left -= piece;
        }
        while (left > 0);
        RefreshPieces();
    }

    private float LaneUntil(Doing doing, Doing.HandLane lane, bool multi, bool finePieces)
    {
        float until = float.PositiveInfinity;
        if (lane.IsActive)
        {
            until = finePieces ? doing.LaneLungeUntil(lane, Lunging.PieceStep, Lunging.InStrikeStep) : lane.Until;
            if (lane is { Settled: null, Making: Attack aims }) until = MathF.Min(until, SettlesAt(aims) - lane.IntoTotal);
            if (multi && lane.Up is Upheld up && lane.Making is { Cast.Keeps: Keeping keeps } kept)
            {
                float beat = MathF.Min(up.Beats * keeps.Every, keeps.Longest) - (lane.IntoTotal - kept.WindUp);
                if (beat > Least) until = MathF.Min(until, beat);
            }
        }
        if (lane.InHand is Held { LetsGo: true, Refused: false } ready && doing.IsFreeToRelease(lane, ready.Release.Hands))
            until = MathF.Min(until, ready.Release.WindUp);
        return float.IsPositiveInfinity(until) ? float.PositiveInfinity : MathF.Max(Least, until);
    }

    private void RefreshPieces()
    {
        bool needsFine = pressed.Count > 0 && shots.Count > 0, hasOverlap = false;
        foreach (ActorId who in roster.Awake)
        {
            if (!roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) continue;
            if (doing.HasOverlap) hasOverlap = true;
            if (!needsFine && (LaneNeedsPieces(doing.Primary) || (doing.LeftLane is Doing.HandLane l && LaneNeedsPieces(l)) || (doing.NoneLane is Doing.HandLane n && LaneNeedsPieces(n))))
                needsFine = true;
        }
        (comes, overlaps) = (needsFine, hasOverlap);
    }

    private bool LaneNeedsPieces(Doing.HandLane lane) =>
        lane.Making is Attack attack && (attack.Lunge is not null || pressed.Count > 0);

    private void BreaksOff(ActorId who, Doing doing, Doing.HandLane lane, Attack attack, ActorId at, string why)
    {
        Keep(who, attack, lane.Nearly, WhyMissed.BrokenOff, why);
        lane.Nearly = null;
        doing.DropsLane(lane);
        Tell(who, new News(NewsKind.BrokeOff, at));
    }

    private void Comes(ActorId who, Actor actor, Doing doing, Doing.HandLane lane, Attack attack, Lunge lunge, float seconds)
    {
        uint count = doing.Count;
        DoingStep now = doing.GoOn(lane, seconds);
        if (lane.IsUnderWay)
        {
            Standing own = StandingOf(who);
            Lunging lunging = doing.Lunging;
            LungeTarget? target = null;
            if (lane.At is ActorId at)
            {
                // Whoever has fallen to this same blow has it end as it began. One that has met them and waits for their guard hasn't struck yet.
                if ((!lane.Struck.Contains(at) || lunging.Waiting.Contains(at)) && WhyLost(at, own.Place) is string why)
                {
                    BreaksOff(who, doing, lane, attack, at, why);
                    return;
                }
                if (roster.TryGet(at, out Actor? whom)) target = new(roster.InPlace(lunging.Place, StandingOf(at).Feet), rules.GoingOf(at, whom));
            }
            LungeStep goes = lunging.Goes(seconds, doing, new(roster.InPlace(lunging.Place, own.Feet), own.Yaw, lunging.Rise), target, lane.At is null ? lane.Aim : default);
            if (goes.Commits)
            {
                lane.Aim = Facing.Forward(goes.Yaw);
                if (lane.Nearly is Nearly nearly) NoteCommitted(nearly, own.Place);
            }
            rules.Comes(who, actor, goes, seconds);
            if (!ReferenceEquals(lane.Making, attack) || doing.Count != count) return;
            if (lane.Is == DoingIs.Strike || now.Hits)
            {
                Strike(who, doing, lane, attack, lunge, now.Hits);
                if (!ReferenceEquals(lane.Making, attack) || doing.Count != count) return;
            }
        }
        if (now.Hits) IsOver(who, lane, attack);
        if (now.Ends) doing.Next(lane);
    }

    /// <summary>One moment of the strike, from where they stand now.</summary>
    private void Strike(ActorId who, Doing doing, Doing.HandLane lane, Attack attack, Lunge lunge, bool last)
    {
        Standing own = StandingOf(who);
        Vector3 from = StartOf(who, attack, own);
        Lunging lunging = doing.Lunging;
        Striker by = new(own.Feet, own.Yaw, lunging.Rise);
        uint count = doing.Count;
        float into = lane.IntoStrike, left = lane.Times.HitsAt - lane.IntoTotal;
        roster.Near(own.Place, from, lunge.Around, near);
        Nearly? nearly = Note(own, doing, lane);
        if (nearly is not null) NoteNear(nearly, own, lunge, by, into, lane);
        while (MeetsNext(own, attack, lane.Aim, lane.At, lane.Struck, nearly, by, into) is ActorId met)
        {
            lane.Struck.Add(met);
            lunging.Waiting.Add(met);
        }
        for (int i = 0; i < lunging.Waiting.Count;)
        {
            ActorId met = lunging.Waiting[i];
            bool isHere = roster.TryGet(met, out Actor? struck) && roster.PresenceOf(met) != Presence.Asleep && Here(met, own.Place) is { Fate: not (Fate.Dead or Fate.Removed) };
            if (isHere && !last && rules.GuardsIn(met, struck!, who) is float soonest && soonest <= left + JustUp)
            {
                i++;
                continue;
            }
            lunging.Waiting.RemoveAt(i);
            if (!isHere) continue;
            Land(who, attack, met, own.Place, nearly, Striker.Turned(attack.Way, own.Yaw), StandingOf(met).From(from));
            if (!ReferenceEquals(lane.Making, attack) || doing.Count != count) return;
        }
        // Whatever is nobody sees nothing from inside, so the drawn weapon has to touch it.
        (Vector3 hand, Vector3 tip) = lunge.WeaponAt(into, by);
        breakables.Clear();
        rules.Breakables(own.Place, from, lunge.Around, breakables);
        foreach (Breakable thing in breakables)
        {
            if (lane.Broken.Contains(thing.Key) || Enters(hand, tip, thing.Min, thing.Max) is null) continue;
            lane.Broken.Add(thing.Key);
            nearly?.Struck.Add(new(Thing, 0));
            rules.Struck(who, attack, thing);
        }
    }
}
