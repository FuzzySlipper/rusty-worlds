using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

// Attacks that have a Lunge: they are asked in small pieces and from where whoever strikes really stands, which the game says in each of them.
public sealed partial class Strikes
{
    /// <summary>The shortest piece of a step, in seconds, so that each gets on.</summary>
    private const float Least = 1e-6f;

    /// <summary>By how much a guard may be later than the hit point and still count as up, in seconds.</summary>
    private const float JustUp = 1e-4f;

    /// <summary>Those at such an attack when the step began.</summary>
    private readonly List<(ActorId Who, Actor Actor, Doing Doing)> coming = [];

    private StruckAt HowStruck(ActorId who) => roster.TryGet(who, out Actor? actor) ? rules.HowStruck(who, actor) : default;

    /// <summary>How long it takes. The one it is meant for may have to have more time than the blow leaves them, and nobody else has.</summary>
    private BlowTimes TimesOf(Attack attack, ActorId? at) => attack.Lunge is Lunge lunge ? lunge.TimesFor(at is ActorId whom ? HowStruck(whom) : default) : new(attack.WindUp, attack.Lasts, attack.Recovery);

    /// <summary>How far about somebody to look for those whom an attack could meet.</summary>
    private static float Around(Attack attack) => attack.Lunge is Lunge lunge ? lunge.Around + lunge.ComesAtMost : attack.Reach;

    /// <summary>Whether it could meet one of those, if it began now.</summary>
    private bool Could(Attack attack, in Standing own, in Standing met) => attack.Lunge is not Lunge lunge || lunge.CouldMeet(new(own.Feet, own.Yaw), met.Feet, met.Body, HowStruck(met.Who));

    /// <summary>Why a lunge at somebody is lost, or null as long as they are there and on their feet.</summary>
    private string? WhyLost(ActorId whom, string place) => Here(whom, place) is not Standing met ? "because whoever it was meant for has left"
        : met.Fate != Fate.Alive ? "because whoever it was meant for is down" : roster.PresenceOf(whom) == Presence.Asleep ? "because whoever it was meant for has fallen asleep" : null;

    /// <summary>All of them go through the step together and in small pieces, so that whoever strikes first in a long one also strikes first here.</summary>
    private void Come(float seconds)
    {
        float left = seconds;
        do
        {
            float piece = left;
            foreach ((_, _, Doing doing) in coming) piece = MathF.Min(piece, MathF.Max(Least, Lunging.Until(doing)));
            for (int i = 0; i < coming.Count; i++)
            {
                (ActorId who, Actor actor, Doing doing) = coming[i];
                // Another's blow may have taken them out of here.
                if (!roster.TryGet(who, out Actor? now) || now != actor) continue;
                if (doing.Attack is { Lunge: Lunge lunge } attack) Comes(who, actor, doing, attack, lunge, piece);
                else Goes(who, doing, piece);
            }
            left -= piece;
        }
        while (left > 0);
    }

    private void Comes(ActorId who, Actor actor, Doing doing, Attack attack, Lunge lunge, float seconds)
    {
        uint count = doing.Count;
        DoingStep now = doing.GoOn(seconds, step);
        if (doing.IsUnderWay)
        {
            Standing own = StandingOf(who);
            Lunging lunging = doing.Lunging;
            LungeTarget? target = null;
            if (doing.At is ActorId at)
            {
                // Whoever has fallen to this same blow has it end as it began.
                if (!doing.Struck.Contains(at) && WhyLost(at, own.Place) is string why)
                {
                    Keep(who, attack, doing.Nearly, WhyMissed.BrokenOff, why);
                    doing.Nearly = null;
                    doing.Stop();
                    Tell(who, new News(NewsKind.BrokeOff, at));
                    return;
                }
                if (roster.TryGet(at, out Actor? whom)) target = new(roster.InPlace(lunging.Place, StandingOf(at).Feet), rules.GoingOf(at, whom));
            }
            LungeStep goes = lunging.Goes(seconds, doing, new(roster.InPlace(lunging.Place, own.Feet), own.Yaw, lunging.Rise), target, doing.At is null ? doing.Aim : default);
            if (goes.Commits)
            {
                doing.Aim = Facing.Forward(goes.Yaw);
                if (doing.Nearly is Nearly nearly) NoteCommitted(nearly, own.Place);
            }
            rules.Comes(who, actor, goes, seconds);
            if (doing.Attack != attack || doing.Count != count) return;
            if (doing.Is == DoingIs.Strike || now.Hits)
            {
                Strike(who, doing, attack, lunge, now.Hits);
                if (doing.Attack != attack || doing.Count != count) return;
            }
        }
        if (now.Hits) IsOver(who, doing, attack);
        if (now.Ends) doing.Next();
    }

    /// <summary>One moment of the strike, from where they stand now.</summary>
    private void Strike(ActorId who, Doing doing, Attack attack, Lunge lunge, bool last)
    {
        Standing own = StandingOf(who);
        Vector3 from = StartOf(attack, own);
        Lunging lunging = doing.Lunging;
        Striker by = new(own.Feet, own.Yaw, lunging.Rise);
        uint count = doing.Count;
        float into = doing.IntoStrike, left = doing.Times.HitsAt - doing.Into;
        roster.Near(own.Place, from, lunge.Around, near);
        Nearly? nearly = Note(own, doing);
        if (nearly is not null) NoteNear(nearly, own, lunge, by, into, doing);
        while (MeetsNext(own, attack, doing.Aim, doing.At, doing.Struck, nearly, by, into) is ActorId met)
        {
            doing.Struck.Add(met);
            lunging.Waiting.Add(met);
        }
        for (int i = 0; i < lunging.Waiting.Count;)
        {
            ActorId met = lunging.Waiting[i];
            bool isHere = roster.TryGet(met, out Actor? struck) && StandingOf(met).Fate is not (Fate.Dead or Fate.Removed);
            if (isHere && !last && rules.GuardsIn(met, struck!, who) is float soonest && soonest <= left + JustUp)
            {
                i++;
                continue;
            }
            lunging.Waiting.RemoveAt(i);
            if (!isHere) continue;
            Land(who, attack, met, own.Place, nearly, Striker.Turned(attack.Way, own.Yaw), StandingOf(met).From(from));
            if (doing.Attack != attack || doing.Count != count) return;
        }
        // Whatever is nobody sees nothing from inside, so the drawn weapon has to touch it.
        (Vector3 hand, Vector3 tip) = lunge.WeaponAt(into, by);
        breakables.Clear();
        rules.Breakables(own.Place, from, lunge.Around, breakables);
        foreach (Breakable thing in breakables)
        {
            if (doing.Broken.Contains(thing.Key) || Enters(hand, tip, thing.Min, thing.Max) is null) continue;
            doing.Broken.Add(thing.Key);
            nearly?.Struck.Add(new(Thing, 0));
            rules.Struck(who, attack, thing);
        }
    }
}
