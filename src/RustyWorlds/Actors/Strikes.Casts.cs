using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;

namespace RustyWorlds.Actors;

// Attacks that are a Cast: held ready, let go, put away and broken, and where they go.
public sealed partial class Strikes
{
    /// <summary>How level ground has to be for something to be cast there, as the height of its normal.</summary>
    private const float LevelEnough = .6f;

    /// <summary>How far short of a wall the ground is looked for, and how far above it a look at a spot ends, in metres.</summary>
    private const float ShortOf = .1f;

    /// <summary>
    /// Lets go of what somebody holds ready, or will as soon as it is ready. It leaves the hand a moment later (<see cref="Cast.Release"/>), once whoever holds it isn't busy
    /// in those hands and has their turn, and until then they go on wanting it.
    /// <para>Of what they keep up (<see cref="Cast.Keeps"/>) it is the end. If that hasn't left the hand yet it still does, acts once and is over.
    /// After loading a save, call this to end a kept-up cast when the player isn't holding the key, <see cref="PutsAway"/> to drop a cast held ready or being made ready,
    /// and <see cref="Drops"/> to drop a heavy blow drawn back.</para>
    /// False when they neither hold, make ready nor keep up anything that they could let go, or when neither <paramref name="hand"/> nor <paramref name="deed"/> is given and more than one lane can let go.
    /// </summary>
    /// <param name="who">Who.</param>
    /// <param name="aim">Which way it goes, or null for the way it would have gone.</param>
    /// <param name="at">Whom it is meant for, or null for the one it was meant for.</param>
    /// <param name="hand">Which hand or hands to let go, or null to target the only lane that can.</param>
    /// <param name="deed">The specific <see cref="Attack.Deed"/> to let go, or 0 for any matching deed.</param>
    public bool LetsGo(ActorId who, Vector3? aim = null, ActorId? at = null, Hands? hand = null, ulong deed = 0)
    {
        if (!roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) return false;
        Doing.HandLane? lane = SelectLane(doing, hand, deed, static (_, l, h, id) => CanLetsGo(l, h, id));
        if (lane is null) return false;
        if (lane.InMaking is null && lane.Making is { Cast.Keeps: not null } kept && lane.Phase != Doing.Phase.Recovery && MatchesDeed(kept, hand, deed))
            return lane.HasLetGo = true;
        Held? held = lane.InMaking is Held making && MatchesDeed(making.Attack, hand, deed) ? making
            : lane.InHand is Held ready && MatchesDeed(ready.Attack, hand, deed) ? ready
            : null;
        if (held is null) return false;
        (held.LetsGo, held.Aim, held.At) = (true, Pointed(aim) ?? held.Aim, at ?? held.At);
        overlaps |= doing.HasOverlap;
        return true;
    }

    private static bool CanLetsGo(Doing.HandLane lane, Hands? hand, ulong deed) =>
        lane.InMaking is null && lane.Making is { Cast.Keeps: not null } kept && lane.Phase != Doing.Phase.Recovery && MatchesDeed(kept, hand, deed)
        || lane.InMaking is Held making && MatchesDeed(making.Attack, hand, deed)
        || lane.InHand is Held ready && MatchesDeed(ready.Attack, hand, deed);

    /// <summary>
    /// Puts away what somebody holds ready or is making ready, for nothing: that hand is free at once and has paid for nothing. False when there is nothing,
    /// when it has left the hand, or when neither <paramref name="hand"/> nor <paramref name="deed"/> is given and more than one lane can be put away.
    /// </summary>
    public bool PutsAway(ActorId who, Hands? hand = null, ulong deed = 0)
    {
        if (!roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) return false;
        Doing.HandLane? lane = SelectLane(doing, hand, deed, static (_, l, h, id) => CanPutAway(l, h, id));
        if (lane is null) return false;
        if (lane.Making is { Cast: not null } cast && !lane.Loosed && MatchesDeed(cast, hand, deed))
        {
            doing.Stop(lane);
            return true;
        }
        if (lane.InHand is not Held ready || !MatchesDeed(ready.Attack, hand, deed)) return false;
        return lane.LosesReady();
    }

    private static bool CanPutAway(Doing.HandLane lane, Hands? hand, ulong deed) =>
        lane.Making is { Cast: not null } cast && !lane.Loosed && MatchesDeed(cast, hand, deed)
        || lane.InHand is Held ready && MatchesDeed(ready.Attack, hand, deed);

    /// <summary>Where on the ground a cast would go that is pointed some way from where somebody stands, or null when there is none within its reach. It is for whoever shows them.</summary>
    public Spot? SpotOf(ActorId who, Attack attack, Vector3 aim)
    {
        ArgumentNullException.ThrowIfNull(attack);
        if (attack.Cast is not Cast cast || Pointed(aim) is not Vector3 way || roster.PresenceOf(who) == Presence.Away) return null;
        Standing own = StandingOf(who);
        return GroundAhead(attack, cast, StartOf(who, attack, own), way) is Vector3 on ? new Spot(own.Place, roster.InPlace(own.Place, on)) : null;
    }

    private static Vector3? Pointed(Vector3? aim) => aim is Vector3 way && way.LengthSquared() > .000001f ? Vector3.Normalize(way) : null;

    /// <summary>A game that has said two things at once hears of it as the cast begins, and not when it leaves the hand.</summary>
    private void Checks(Attack attack)
    {
        if (attack.Cast is not Cast cast) return;
        string? wrong = attack.Lunge is not null || attack.Throws is not null ? "is a cast, and can have neither a Lunge nor something to throw"
            : cast.Keeps is not null && (attack.Speed > 0 || cast.Bursts is not null || cast.To is CastTo.Spot or CastTo.Around) ? "is kept up, and that goes to oneself, to somebody or along a line, has no Speed and doesn't burst"
            : cast.Keeps is null && cast.To == CastTo.Line != attack.Speed > 0 ? "has a Speed if it goes along a line, and only then"
            : attack.Lasts > 0 ? "leaves the hand in one moment, so it can't last"
            : cast.To == CastTo.Around && cast.Bursts is null ? "goes off about its caster, and has nothing in Cast.Bursts"
            : cast.Bursts is not null && (cast.To is CastTo.Oneself or CastTo.Somebody) ? "goes to somebody, and can't burst"
            : cast.Bursts is not null && blasts is null ? "bursts, and these Strikes have no Blasts"
            : null;
        if (wrong is not null) throw new InvalidOperationException($"\"{attack.Name}\" {wrong}.");
    }

    /// <summary>Time passes for one who holds something ready, whatever else they are at.</summary>
    private void Holds(ActorId who, Actor actor, Doing doing, Doing.HandLane lane, Held held, float seconds)
    {
        Attack attack = held.Attack;
        if (rules.Breaks(who, actor, attack) is string why)
        {
            lane.LosesReady();
            Tell(who, new News(NewsKind.BrokeOff, held.At, Why: why));
            return;
        }
        held.For += seconds;
        if (held.LetsGo && Releases(who, doing, lane, held) || held.For <= attack.Cast!.Holds) return;
        lane.LosesReady();
        Tell(who, new News(NewsKind.PutAway, held.At, Why: "held too long"));
    }

    /// <summary>It is let go: the short rest of the motion begins, on the same clock. Returns false as long as they can't.</summary>
    private bool Releases(ActorId who, Doing doing, Doing.HandLane lane, Held held)
    {
        Attack attack = held.Release;
        if (!doing.IsFreeToRelease(lane, attack.Hands)) return false;
        ActorId? at = held.At;
        if (attack.IsHarmful) LeavesOthers(who, at);
        (Pressed? on, float longer) = PressedBy(who, attack, at);
        if (on is not null && !HasTurn(on, who, attack, at!.Value, longer))
        {
            if (!held.Refused) Tell(who, new News(NewsKind.Refused, at, Why: WhyMissed.NotTheirTurn));
            held.Refused = true;
            return false;
        }
        lane.LosesReady();
        Starts(who, doing, attack, held.Aim, at, on, longer, attack.Deed, out Doing.HandLane startedLane);
        startedLane.IsRelease = true;
        return true;
    }

    /// <summary>A step of a cast that hasn't left the hand. Returns whether it goes on to that moment, or false when they are done with it for this step.</summary>
    private bool GoesOnCasting(ActorId who, Doing doing, Doing.HandLane lane, Attack attack, Cast cast)
    {
        if (!roster.TryGet(who, out Actor? actor)) return false;
        if (rules.Breaks(who, actor, attack) is string why)
        {
            Keep(who, attack, lane.Nearly, WhyMissed.BrokenOff, $"because they were {why}");
            ActorId? at = lane.At;
            lane.Nearly = null;
            doing.Stop(lane);
            Tell(who, new News(NewsKind.BrokeOff, at, Why: why));
            return false;
        }
        if (lane.InMaking is Held held)
        {
            if (lane.IntoTotal < attack.WindUp) return false;
            // Ready isn't gone, so there is nothing for the log yet.
            lane.Nearly = null;
            if (lane.InHand is Held before) Tell(who, new News(NewsKind.PutAway, before.At, Why: "for another"));
            doing.GetsReady(lane, held);
            Tell(who, new News(NewsKind.Ready, held.At));
            return false;
        }
        if (lane.At is ActorId whom && !lane.IsAimed && !lane.HadCommitted && lane.Settled is not null) Follows(who, doing, lane, attack, cast, whom);
        return true;
    }

    /// <summary>
    /// It goes with whoever it is meant for until they commit themselves, a little before it leaves (<see cref="Attack.Settles"/>). After that it goes where they were, so
    /// one can step aside.
    /// </summary>
    private void Follows(ActorId who, Doing doing, Doing.HandLane lane, Attack attack, Cast cast, ActorId whom)
    {
        Standing own = StandingOf(who);
        if (Here(whom, own.Place) is Standing met)
        {
            Vector3 way = (cast.To == CastTo.Spot ? met.Feet : met.Middle) - StartOf(who, attack, own);
            if (whom != who && way.LengthSquared() > .000001f) lane.Aim = Vector3.Normalize(way);
            if (cast.To == CastTo.Spot) lane.Spot = new Spot(own.Place, roster.InPlace(own.Place, met.Feet));
        }
        if (lane.IntoTotal >= SettlesAt(attack) - Least) doing.Settles(lane);
    }

    /// <summary>It leaves the hand, along no line. Where it can go nowhere it stays there, and nothing is paid.</summary>
    private void LeavesHand(ActorId who, Doing doing, Doing.HandLane lane, Attack attack, Cast cast)
    {
        if (cast.Keeps is Keeping keeps)
        {
            Begins(who, doing, lane, attack, cast, keeps);
            return;
        }
        Standing own = StandingOf(who);
        Vector3 from = StartOf(who, attack, own);
        Nearly? nearly = Note(own, doing, lane);
        CastAt goes = new(who, attack, new Spot(own.Place, roster.InPlace(own.Place, own.Feet), own.Yaw), cast.To == CastTo.Oneself ? who : null);
        Standing met = own;
        string? why = cast.To switch
        {
            CastTo.Somebody => WhyNobody(who, lane.At ?? Ahead(who, attack, lane.Aim), attack, cast, own, from, nearly, out met),
            CastTo.Spot => WhyNowhere(lane, attack, cast, own, from, out goes, goes),
            _ => null,
        };
        if (cast.To == CastTo.Somebody && why is null) goes = goes with { At = new Spot(own.Place, roster.InPlace(own.Place, met.Feet), met.Yaw), Who = met.Who };
        if (why is null && (!roster.TryGet(who, out Actor? actor) || !rules.LetsGo(who, actor, attack))) why = WhyMissed.NotPaid;
        lane.Nearly = null;
        if (why is not null)
        {
            // What was noted of it says more: by how much, and what was in between.
            Keep(who, attack, nearly, nearly?.Best is null ? why : null);
            Tell(who, new News(NewsKind.Missed, lane.At, Why: why));
            return;
        }
        // Whatever comes of it may end what they are doing, or take them out of here.
        lane.Loosed = lane.IsOver = true;
        lane.Spot = goes.At;
        if (lane.At is ActorId meant && attack.IsHarmful && pressed.TryGetValue(meant, out Pressed? on)) on.Of(who).Noticed();
        rules.Casts(goes);
        if (cast.Bursts is Charge of)
        {
            blasts!.GoesOff(new Burst(of, own.Place, cast.To == CastTo.Around ? roster.InPlace(own.Place, own.Middle) : goes.At.Feet, who) { Deed = attack.Deed });
            if (nearly is not null) NoteBurst(nearly);
        }
        else if (cast is { To: CastTo.Somebody, Harms: true })
        {
            if (Here(met.Who, own.Place) is not null) Land(who, attack, met.Who, own.Place, nearly, Turned(attack.Way, met.Middle - from, own.Yaw), met.From(from));
        }
        else
        {
            nearly?.Reaches(goes.Who, goes.Who is ActorId to && nearly is not null ? Name(to) : "the ground");
            Tell(who, new News(NewsKind.Landed, goes.Who));
        }
        Keep(who, attack, nearly);
    }

    /// <summary>Whom it goes to, and otherwise why it goes to nobody.</summary>
    private string? WhyNobody(ActorId who, ActorId? at, Attack attack, Cast cast, in Standing own, Vector3 from, Nearly? nearly, out Standing met)
    {
        met = own;
        if (at is not ActorId whom) return WhyMissed.Nobody;
        if (Here(whom, own.Place) is not Standing there || there.Fate is Fate.Dead or Fate.Removed) return WhyMissed.Gone;
        met = there;
        if (met.From(from) is float far && far > attack.Reach)
        {
            nearly?.Notes(Of(met, own.Place, Kept.TooFar, far - attack.Reach));
            return WhyMissed.TooFar;
        }
        if (cast.Harms && rules.Spares(who, whom)) return WhyMissed.Spared;
        if (whom == who) return null;
        barriers.Clear(attack.As, from, met.Middle, out SpatialHit wall);
        if (!wall.Present) return null;
        if (nearly is not null) NoteBetween(nearly, Of(met, own.Place, Kept.Between), wall);
        return WhyMissed.Between;
    }

    /// <summary>The spot it goes to, and otherwise why there is none.</summary>
    private string? WhyNowhere(Doing.HandLane lane, Attack attack, Cast cast, in Standing own, Vector3 from, out CastAt goes, in CastAt before)
    {
        goes = before;
        if (lane is { IsAimed: false, At: not null })
        {
            if (lane.Spot is not Spot settled || !roster.SameGround(own.Place, settled.Place)) return WhyMissed.Gone;
            Vector3 there = roster.InScene(settled.Place, settled.Feet);
            goes = before with { At = settled };
            return Vector3.Distance(from, there) > attack.Reach ? WhyMissed.TooFar : barriers.Stops(attack.As, from, there + Vector3.UnitY * ShortOf) ? WhyMissed.Between : null;
        }
        if (GroundAhead(attack, cast, from, lane.Aim) is not Vector3 on) return WhyMissed.NoSpot;
        goes = before with { At = new Spot(own.Place, roster.InPlace(own.Place, on)) };
        return null;
    }

    /// <summary>The ground that a line meets within reach, and otherwise the ground below its end.</summary>
    private Vector3? GroundAhead(Attack attack, Cast cast, Vector3 from, Vector3 way)
    {
        float far = barriers.Clear(attack.As, from, from + way * attack.Reach, out SpatialHit met);
        if (met is { Present: true, StartSolid: false } && met.Normal.Y >= LevelEnough) return met.Point;
        Vector3 end = from + way * (met.Present ? MathF.Max(0, far - ShortOf) : far);
        barriers.Clear(attack.As, end, end - Vector3.UnitY * cast.Drops, out SpatialHit floor);
        return floor is { Present: true, StartSolid: false } && floor.Normal.Y >= LevelEnough && Vector3.Distance(from, floor.Point) <= attack.Reach + cast.Drops ? floor.Point : null;
    }

    /// <summary>What somebody's own blast has reached counts as struck by what they cast.</summary>
    private void NoteBurst(Nearly nearly)
    {
        foreach (ref readonly BurstMet one in blasts!.LastMet)
        {
            if (one is not { Who: ActorId who, Share: > 0, Lost: >= 0 }) continue;
            nearly.Met.Add(who);
            nearly.Struck.Add(new(Name(who), one.Lost));
        }
    }
}
