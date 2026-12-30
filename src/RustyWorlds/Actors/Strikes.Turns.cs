using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>What a save keeps of the pressure on somebody.</summary>
/// <param name="Left">How long it is until a shot may hit them again, in seconds.</param>
/// <param name="Threats">Everybody who is after them.</param>
public sealed record PressureState(float Left, IReadOnlyList<ThreatOf> Threats);

/// <summary>One of those who are after somebody.</summary>
public readonly record struct ThreatOf(ActorId Who, ThreatState State);

// Whose turn it is to hurt somebody whom the game has given a Pressure. For everybody else none of this runs.
public sealed partial class Strikes
{
    /// <summary>For how long somebody who has been refused still counts as waiting, if they don't ask again, in seconds.</summary>
    private const float Forgets = 1;

    /// <summary>How soon somebody who goes on aiming asks again, in seconds.</summary>
    private const float AimsAgain = 1f / 120;

    /// <summary>How far a shot that isn't meant to hit keeps from everybody else, in metres.</summary>
    private const float KeepsFrom = .2f;

    /// <summary>The pressure on one person, with everybody who is after them.</summary>
    private sealed class Pressed(PressureValues values)
    {
        internal Pressure Pressure { get; } = new(values);
        internal Dictionary<ActorId, Threat> By { get; } = [];

        internal Threat Of(ActorId who)
        {
            if (!By.TryGetValue(who, out Threat? threat)) By.Add(who, threat = Pressure.Adds());
            return threat;
        }

        internal void Drops(ActorId who)
        {
            if (By.Remove(who, out Threat? threat)) Pressure.Drops(threat);
        }
    }

    private readonly Dictionary<ActorId, Pressed> pressed = [];
    private readonly List<Coming> under = [];
    private readonly List<ActorId> gone = [];

    /// <summary>The pressure on somebody, to be read, or null when the game has given them none. It is there from their first step on, or as soon as somebody is after them.</summary>
    public Pressure? PressureOn(ActorId whom) => pressed.TryGetValue(whom, out Pressed? on) ? on.Pressure : null;

    /// <summary>How one is after another, to be read, or null when they aren't.</summary>
    public Threat? ThreatTo(ActorId whom, ActorId who) => pressed.TryGetValue(whom, out Pressed? on) ? on.By.GetValueOrDefault(who) : null;

    /// <summary>
    /// Somebody is after somebody, from now on. Whoever asks for a turn or strikes is so anyway. A game says it sooner so that it is known from the first look, or the
    /// first sound, on whether that one has been noticed.
    /// </summary>
    public void IsAfter(ActorId who, ActorId whom)
    {
        if (On(whom) is Pressed on) After(on, whom, who);
    }

    /// <summary>
    /// Nobody is after somebody any more. Whoever comes for them later begins a new fight, with a first shot. Only the game knows when that is. By itself nothing but
    /// the death or the removal of an enemy ends it for that one. The pause goes on.
    /// </summary>
    public void FightIsOver(ActorId whom)
    {
        if (!pressed.TryGetValue(whom, out Pressed? on)) return;
        gone.Clear();
        gone.AddRange(on.By.Keys);
        foreach (ActorId who in gone) on.Drops(who);
    }

    /// <summary>What a save keeps of the pressure on somebody, or null when there is none.</summary>
    public PressureState? KeepsPressure(ActorId whom) => pressed.TryGetValue(whom, out Pressed? on) ? new(on.Pressure.Left, [.. on.By.Select(static one => new ThreatOf(one.Key, one.Value.State))]) : null;

    /// <summary>Puts back what a save has kept, once they are here again.</summary>
    public void Restores(ActorId whom, PressureState kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        if (On(whom) is not Pressed on) return;
        on.Pressure.Left = kept.Left;
        foreach (ThreatOf one in kept.Threats) on.Of(one.Who).State = one.State;
    }

    /// <summary>
    /// Whether somebody may begin a blow at somebody now, for whoever decides what they do. <see cref="Begin(ActorId, string, Vector3?, ActorId?, bool)"/> asks the same, so nobody has to ask here first. Whoever
    /// is refused wants the turn from then on, as long as they go on asking at least once a second. A shot is always let begin, and settled when they commit themselves.
    /// </summary>
    /// <param name="who">Who would like to strike.</param>
    /// <param name="attack">With what.</param>
    /// <param name="at">At whom.</param>
    public bool HasTurn(ActorId who, Attack attack, ActorId at)
    {
        ArgumentNullException.ThrowIfNull(attack);
        if (!attack.IsHarmful) return true;
        LeavesOthers(who, at);
        return On(at) is not Pressed on || HasTurn(on, who, attack, at, Longer(on, who, at));
    }

    private bool HasTurn(Pressed on, ActorId who, Attack attack, ActorId at, float longer)
    {
        Threat threat = After(on, at, who);
        if (attack.Speed > 0 && !WaitsAsABlow(attack)) return true;
        bool waited = threat.WantsTurn;
        threat.SinceAsked = 0;
        float hits = attack.Lunge is Lunge lunge ? lunge.TimesFor(HowStruck(at), longer).HitsAt : attack.WindUp * longer + FliesFor(who, attack, at);
        bool has = on.Pressure.HasTurn(threat, hits, threat.Waited, on.Pressure.Values.Patience, ComingAt(at, on, who, attack.Hands));
        // However often they ask, the log says it once.
        if (!has && !waited && Log is { IsOn: true })
        {
            Standing own = StandingOf(who);
            Nearly nearly = new(at);
            nearly.Goes(own.Place, roster.InPlace(own.Place, own.Middle), roster.InPlace(own.Place, Here(at, own.Place) is Standing met ? met.Middle : own.Middle));
            Keep(who, attack, nearly, WhyMissed.NotTheirTurn);
        }
        return has;
    }

    /// <summary>
    /// Whether a shot waits for its turn as a blow does. One that isn't meant to hit goes past them or into the ground, and there a burst would hurt them all the same. So one
    /// that bursts isn't let go before it may.
    /// </summary>
    private static bool WaitsAsABlow(Attack attack) => attack.Cast?.Bursts is not null;

    private float FliesFor(ActorId who, Attack attack, ActorId at) => attack.Speed > 0 && Here(at, StandingOf(who).Place) is Standing met ? Away(StandingOf(who), met) / attack.Speed : 0;

    /// <summary>The pressure on somebody who is here, if the game has any for them, with the values as they are now.</summary>
    private Pressed? On(ActorId whom)
    {
        if (!roster.TryGet(whom, out Actor? actor)) return null;
        if (rules.PressureOn(whom, actor) is not PressureValues values)
        {
            pressed.Remove(whom);
            return null;
        }
        if (!pressed.TryGetValue(whom, out Pressed? on)) pressed.Add(whom, on = new(values));
        on.Pressure.Values = values;
        return on;
    }

    private Threat After(Pressed on, ActorId whom, ActorId who)
    {
        if (on.By.TryGetValue(who, out Threat? threat)) return threat;
        threat = on.Of(who);
        if (Sees(whom, who)) threat.Noticed();
        return threat;
    }

    /// <summary>Whoever goes for one person doesn't wait for a turn at another any more.</summary>
    private void LeavesOthers(ActorId who, ActorId? but)
    {
        foreach ((ActorId whom, Pressed on) in pressed) if (whom != but && on.By.TryGetValue(who, out Threat? threat)) threat.LetsGo();
    }

    /// <summary>How many times as long their arm stays back. It does when the one it is meant for doesn't have them in the picture.</summary>
    private float Longer(Pressed on, ActorId who, ActorId at) => IsUnseen(at, who) ? MathF.Max(1, on.Pressure.Values.FromBehind) : 1;

    private bool IsUnseen(ActorId whom, ActorId who)
    {
        Standing one = StandingOf(whom);
        return Here(who, one.Place) is not Standing other || Pressure.Unseen(one.Feet, Facing.Forward(one.Yaw), other.Feet);
    }

    private bool Sees(ActorId whom, ActorId who) =>
        roster.PresenceOf(whom) == Presence.Awake && roster.PresenceOf(who) != Presence.Away && !IsUnseen(whom, who) && !barriers.Stops(Reaching.Look, StandingOf(whom).Middle, StandingOf(who).Middle);

    /// <summary>
    /// Somebody looks about: whoever of those after them is in the picture, with nothing in between, they know about. <see cref="Step"/> does it at its end. It takes no
    /// time, so a game whose world waits calls this when they turn while it stands still.
    /// </summary>
    public void LooksAbout(ActorId whom)
    {
        if (!pressed.TryGetValue(whom, out Pressed? on)) return;
        foreach ((ActorId who, Threat threat) in on.By) if (Sees(whom, who)) threat.Noticed();
    }

    /// <summary>A step begins. Whoever can't strike doesn't wait any more, and whoever is dead or removed is after nobody.</summary>
    private void PressureBegins()
    {
        foreach ((ActorId whom, Pressed on) in pressed)
        {
            // The game may have changed its mind about them, and somebody who is only away keeps what they have.
            if (roster.TryGet(whom, out _) ? On(whom) is null : !ledger.Knows(whom))
            {
                pressed.Remove(whom);
                continue;
            }
            gone.Clear();
            foreach ((ActorId who, Threat threat) in on.By)
                if (!ledger.Knows(who) || ledger.FateOf(who) is Fate.Dead or Fate.Removed) gone.Add(who);
                else if (!CanWait(who)) threat.LetsGo();
            foreach (ActorId who in gone) on.Drops(who);
        }
        // Everybody awake who has one is known before anything strikes them, so that a blow at nobody in particular begins their pause at its own moment too.
        foreach (ActorId who in roster.Awake) On(who);
        // Whoever was first known about may have come after an attack that is under way, so this goes by how things stand now.
        if (pressed.Count > 0) RefreshPieces();
    }

    /// <summary>Whoever strikes or aims at somebody under pressure who is gone has lost it, as with a <see cref="Lunge"/>. So nobody goes on with a turn that isn't theirs any more when that one is back.</summary>
    private bool LosesThem(ActorId who, Doing doing, Doing.HandLane lane, Attack attack)
    {
        if (pressed.Count == 0 || lane.At is not ActorId at || !pressed.ContainsKey(at) || !attack.IsHarmful || lane.InMaking is not null) return false;
        if (attack.Speed > 0 || attack.Cast is not null ? lane.Loosed : lane.IsOver || lane.Struck.Contains(at)) return false;
        if (WhyLost(at, StandingOf(who).Place) is not string why) return false;
        BreaksOff(who, doing, lane, attack, at, why);
        return true;
    }

    /// <summary>Time passes. Whoever has stopped asking doesn't wait any more, however long the step is in which that falls.</summary>
    private void PressurePasses(float seconds)
    {
        foreach ((_, Pressed on) in pressed)
        {
            on.Pressure.Step(seconds);
            foreach ((_, Threat threat) in on.By) if (threat.SinceAsked > Forgets) threat.LetsGo();
        }
    }

    private void EverybodyLooks()
    {
        foreach ((ActorId whom, _) in pressed) LooksAbout(whom);
    }

    private bool CanWait(ActorId who) => roster.PresenceOf(who) == Presence.Awake && ledger.FateOf(who) == Fate.Alive;

    /// <summary>
    /// What would hit somebody as things stand. It is read from what everybody is doing at this moment and kept nowhere. So whoever loses their blow, in whatever way, has
    /// given their turn back.
    /// </summary>
    private ReadOnlySpan<Coming> ComingAt(ActorId whom, Pressed on, ActorId? asking = null, Hands askingHands = Hands.Both)
    {
        under.Clear();
        Standing met = StandingOf(whom);
        foreach (ref readonly Shot shot in CollectionsMarshal.AsSpan(shots))
        {
            if (shot.Attack is null || shot.Whom != whom || shot.Spared != Spared.No || !shot.Attack.IsHarmful || !roster.SameGround(shot.Place, met.Place)) continue;
            // A person's own other-hand shot never spares or blocks their other hand.
            if (shot.By == asking && IsOtherHand(askingHands, shot.Attack.Hands)) continue;
            float far = Vector3.Dot(roster.InPlace(shot.Place, met.Middle) - shot.At, shot.Way);
            // One that has gone past them hits nobody here any more.
            if (far > -met.Body.Radius) under.Add(new(on.By.GetValueOrDefault(shot.By), MathF.Max(0, far) / shot.Attack.Speed, IsShot: true));
        }
        foreach ((ActorId who, Threat threat) in on.By)
        {
            if (!CanWait(who) || !roster.TryGet(who, out Actor? actor))
            {
                threat.LetsGo();
                continue;
            }
            if (!actor.TryGet(out Doing? doing)) continue;
            bool skipOther = who == asking;
            if (!skipOther || !IsOtherHand(askingHands, doing.Primary.Takes)) AddComing(who, whom, met, threat, doing.Primary);
            if (doing.LeftLane is Doing.HandLane leftLane && (!skipOther || !IsOtherHand(askingHands, leftLane.Takes))) AddComing(who, whom, met, threat, leftLane);
            if (doing.NoneLane is Doing.HandLane noneLane && (!skipOther || !IsOtherHand(askingHands, noneLane.Takes))) AddComing(who, whom, met, threat, noneLane);
        }
        return CollectionsMarshal.AsSpan(under);
    }

    private static bool IsOtherHand(Hands asking, Hands other) => asking != other && (asking & other) == 0;

    private void AddComing(ActorId who, ActorId whom, in Standing met, Threat threat, Doing.HandLane lane)
    {
        if (lane.At != whom || lane.Making is not Attack attack || !attack.IsHarmful || lane.InMaking is not null) return;
        if (attack.Lunge is not null)
        {
            if (lane.IsUnderWay) under.Add(new(threat, lane.Times.HitsAt - lane.IntoTotal, IsShot: false));
        }
        else if (attack.Cast is not null && (attack.Speed <= 0 || WaitsAsABlow(attack)))
        {
            if (!lane.Loosed && !lane.IsOver) under.Add(new(threat, MathF.Max(0, attack.WindUp - lane.IntoTotal) + FliesFor(who, attack, whom), IsShot: false));
            // A beam is under way for as long as it is kept up, and comes at every beat.
            else if (lane.Up is Upheld up) under.Add(new(threat, MathF.Max(0, up.Beats * attack.Cast.Keeps!.Every - up.For), IsShot: false));
        }
        else if (attack.Speed <= 0)
        {
            if (!lane.IsOver && !lane.Struck.Contains(whom)) under.Add(new(threat, MathF.Max(0, attack.WindUp - lane.IntoTotal), IsShot: false));
        }
        else if (lane is { Loosed: false, Settled: Spared.No }) under.Add(new(threat, MathF.Max(0, attack.WindUp - lane.IntoTotal) + Away(StandingOf(who), met) / attack.Speed, IsShot: true));
    }

    private static float Away(in Standing one, in Standing other) => new Vector2(other.Feet.X - one.Feet.X, other.Feet.Z - one.Feet.Z).Length();

    /// <summary>When somebody who shoots commits themselves, after so many seconds.</summary>
    private static float SettlesAt(Attack attack) => MathF.Max(0, attack.WindUp - attack.Settles);

    /// <summary>Settles whether a shot is meant to hit, and where it goes. Returns false while they go on aiming instead.</summary>
    private bool Settles(ActorId who, Doing doing, Doing.HandLane lane, Attack attack)
    {
        ActorId at = lane.At!.Value;
        Standing own = StandingOf(who);
        lane.Settled = Spared.No;
        if (On(at) is not Pressed on || Here(at, own.Place) is not Standing met || met.Fate != Fate.Alive || !roster.TryGet(at, out Actor? actor)) return true;
        float away = Away(own, met), comes = MathF.Max(0, attack.WindUp - lane.IntoTotal) + away / attack.Speed, needs = SettlesAt(attack);
        lane.Settled = null;
        ShotSettled settled = on.Pressure.Settles(After(on, at, who), comes, away, lane.AimedOn >= (needs > 0 ? needs : attack.WindUp), ComingAt(at, on, who, attack.Hands));
        if (settled.AimsOn)
        {
            lane.AimsOn(AimsAgain);
            return false;
        }
        lane.Settled = settled.Why;
        Vector3 from = StartOf(who, attack, own), going = rules.GoingOf(at, actor), then = met.Feet + going * comes;
        Vector3? aim = settled.Why != Spared.No ? Wide(who, doing, attack, own, met, from, then, going) : lane.IsAimed ? null : then + (met.Middle - met.Feet);
        if (aim is Vector3 to && (to - from).LengthSquared() > 1e-6f) lane.Aim = Vector3.Normalize(to - from);
        return true;
    }

    /// <summary>Where a shot goes that isn't meant to hit: past them where nobody else stands, on the side that they are going away from, or else into the ground ahead of them.</summary>
    private Vector3 Wide(ActorId who, Doing doing, Attack attack, in Standing own, in Standing met, Vector3 from, Vector3 then, Vector3 going)
    {
        Vector3 way = (then - own.Feet) with { Y = 0 };
        way = way.LengthSquared() < 1e-6f ? Facing.Forward(own.Yaw) : Vector3.Normalize(way);
        float side = WideShot.Side(way, going);
        if (side == 0) side = Dice(who, doing.Count, 0) ? 1 : -1;
        Vector3 ground = WideShot.IntoTheGround(then, way, side);
        if (!IsUnseen(met.Who, who) && Dice(who, doing.Count, 1) && IsFree(attack, own, met.Who, from, ground)) return ground;
        foreach (float to in (ReadOnlySpan<float>)[side, -side])
        {
            Vector3 past = WideShot.PastTheEar(then, way, to, met.Body.Radius + attack.Girth, met.Body.Height * (5f / 6));
            if (IsFree(attack, own, met.Who, from, past)) return past;
        }
        // Somebody is in the way of all of that. So it goes into the ground before them, and at last at the shooter's own feet.
        for (float share = 1; share > .02f; share *= .85f)
            if (Vector3.Lerp(own.Feet, ground, share) is var nearer && IsFree(attack, own, met.Who, from, nearer)) return nearer;
        return own.Feet + way * .05f;
    }

    /// <summary>What the log of blows says of a shot that wasn't meant to hit.</summary>
    private static string? Says(Spared why) => why switch
    {
        Spared.No => null,
        Spared.JustHit => "meant to miss, because they had just been hit",
        Spared.AnotherShot => "meant to miss, because another shot was on its way to them",
        Spared.ABlow => "meant to miss, because a blow was about to hit them",
        _ => "meant to miss, because it was the first at them",
    };

    /// <summary>Whether nobody stands where a shot would go that is aimed at some point, friend or not, as far as it flies or until something solid stops it.</summary>
    private bool IsFree(Attack attack, in Standing own, ActorId but, Vector3 from, Vector3 aim)
    {
        Vector3 to = from + Vector3.Normalize(aim - from) * attack.Reach;
        float far = attack.Reach, clear = barriers.Clear(attack.As, from, to);
        if (clear < far) to = from + (to - from) * (clear / far);
        roster.Near(own.Place, (from + to) / 2, Vector3.Distance(from, to) / 2 + 1, near);
        foreach (ref readonly Standing one in near.All)
            if (one.Who != own.Who && one.Who != but && one.Fate is not (Fate.Dead or Fate.Removed) && Enters(from, to, one.Feet, one.Body, attack.Girth + KeepsFrom) is not null) return false;
        return true;
    }

    /// <summary>Heads or tails. It goes by who shoots and which of their shots it is, and not by how long the game has been running.</summary>
    private static bool Dice(ActorId who, uint count, uint which)
    {
        ulong mixed = who.Value * 0x9E3779B97F4A7C15 + count * 0xBF58476D1CE4E5B9 + which * 0x94D049BB133111EB;
        mixed = (mixed ^ mixed >> 30) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ mixed >> 27) * 0x94D049BB133111EB;
        return ((mixed ^ mixed >> 31) & 1) == 0;
    }

    /// <summary>Somebody else's blow or shot has met them. They know who it was, and what it really took begins the pause.</summary>
    private void Presses(ActorId who, ActorId met, double lost, double most)
    {
        if (!pressed.TryGetValue(met, out Pressed? on)) return;
        if (who != ActorId.Nobody && ledger.Knows(who)) on.Of(who).Noticed();
        if (lost > 0 && most > 0) on.Pressure.Hurt((float)(lost / most));
    }
}
