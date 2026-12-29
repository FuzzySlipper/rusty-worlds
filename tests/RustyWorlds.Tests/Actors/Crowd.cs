using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// Many actors over the real Engine doing all that an actor does in a step: they look about for one another, see whether the
/// way is clear, choose, chase and make room, strike and shoot. Two sides fight on one floor, and nobody ever has too little
/// health to go on. The rest are asleep, a tenth of them among the fighters and the others beyond.
/// </summary>
internal sealed class Crowd : IActorMaker<Crowd.Nothing, Crowd.Nothing>, IRosterRules, IHarmRules, IMindRules, IStrikeRules
{
    internal const string Field = "field";
    private const float Sight = 12, Room = 3;
    private static readonly TrackId Life = TrackId.Parse("life");
    private static readonly BodySize Size = new(.3f, 1.8f);
    private static readonly Attack Cut = new("sword", Reach: 1.5f, WindUp: .2f, Recovery: .3f), Bow = new("bow", Reach: 30, WindUp: .2f, Recovery: .5f) { Speed = 20 };

    private readonly ISpatialService spatial;
    private readonly SpatialSession session;
    private readonly WalkGround ground;
    private readonly Pursuit pursuit;
    private readonly Nearby seen = new(), about = new();
    private readonly ulong[] grids = [1];
    private ulong step;

    internal sealed record Nothing;

    private sealed class Stride
    {
        internal PursuitMemory Memory;
    }

    /// <summary>Goes for the nearest foe. An archer keeps its distance and shoots when nothing stands between.</summary>
    private sealed class Fighter(bool archer) : IMind
    {
        public Wish Choose(Knowing knowing)
        {
            for (int i = 0; i < knowing.Others.Count; i++)
            {
                Seen other = knowing.Others[i];
                if (other.Feeling != Attitude.Hostile || other.Fate != Fate.Alive) continue;
                float far = Vector3.Distance(other.Feet, knowing.Here.Feet);
                if (archer && far > 3) return other.Clear ? new Wish(Do: "shoot", At: other.Who) : new Wish(Way.To, other.Feet);
                return new Wish(Way.After, other.Feet, Do: other.Clear && far <= Cut.Reach ? "cut" : null, At: other.Who);
            }
            return new Wish(Way.To, Vector3.Zero);
        }
    }

    internal Crowd(Bed bed, ISpatialService spatial, int awake, int asleep, PressureValues? pressure = null)
    {
        this.pressure = pressure;
        (this.spatial, session, ground) = (spatial, bed.Session, new WalkGround(new Barriers(spatial, bed.Session)));
        Wayfinder ways = new(ground, new WalkRules { KeepApart = new BodiesApart(about, new()), Backoff = new(8, 256) });
        pursuit = new Pursuit(ways, new MeleeCircle(new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2f, KeepPace: .75f, PatienceSeconds: 4f),
            (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, Size.Height), grids)));
        Store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<Nothing, Nothing>(this);
        Roster = new Roster(Store, Ledger, this);
        Harm = new Harm(Ledger, Roster, this);
        Sides = new Sides(Ledger, Roster, static (side, other) => side == other ? Attitude.Friendly : Attitude.Hostile);
        Minds = new Minds(Ledger, Roster, this);
        Strikes = new Strikes(Ledger, Roster, Harm, ground.Barriers, this);
        for (int i = 0; i < awake; i++)
            Roster.Make(ActorOrigin.Made(i % 2 == 0 ? "red" : "blue", Field, (ulong)i), new Spot(Field, new(i % 10 * 2.4f - 11, 0, (i % 2 == 0 ? -4 : 4) + (i / 20 - 2) * (i % 2 == 0 ? 1.6f : -1.6f))));
        for (int i = 0; i < asleep; i++)
            Sleepers.Add(Roster.Make(ActorOrigin.Made("sleeper", Field, (ulong)i), new Spot(Field, i % 10 == 0 ? new(i / 10 % 20 * 1.8f - 17, 0, i / 200 * 2 + 13) : new(i % 50 * 3 + 40, 0, i / 50 * 3))));
        Roster.Step(0);
        foreach (ActorId who in Sleepers) Roster.Sleep(who);
        Roster.Step(0);
    }

    private readonly PressureValues? pressure;

    /// <summary>One in ten is seen from inside, as far as whose turn it is goes, while those who come for them share the places round them.</summary>
    public PressureValues? PressureOn(ActorId who, Actor actor) => who.Value % 10 == 0 ? pressure : null;

    internal EntityStore Store { get; } = new();
    internal Ledger<Nothing, Nothing> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Sides Sides { get; }
    internal Minds Minds { get; }
    internal Strikes Strikes { get; }
    internal List<ActorId> Sleepers { get; } = [];
    internal int Blows { get; private set; }
    internal int Arrows { get; private set; }
    internal int Moved { get; private set; }

    /// <summary>For how long people have been caught up, all together.</summary>
    internal double CaughtUp { get; private set; }

    internal void Step(float seconds)
    {
        step++;
        Roster.Step(Roster.Now + seconds);
        Minds.Step(seconds);
        Strikes.Step(seconds);
    }

    internal Vector3[] WhereAwake() => [.. Roster.Awake.ToArray().Select(who => Roster.StandingOf(who).Feet)];

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Nothing? kept, Nothing? notes)
    {
        StatsComponent numbers = new();
        Stat most = new(1e9);
        numbers.AddStat(StatId.Parse("most-life"), most);
        numbers.AddTrack(Life, new Track(most));
        actor.Add(numbers);
        actor.Add(new Body(Size));
        actor.Add(new Side(origin.Name));
        actor.Add(new Doing());
        actor.Add(new Stride());
        actor.Add<IMind>(new Fighter(archer: origin.Seed % 10 < 2));
    }

    public Nothing? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
    public Ground GroundAt(in Spot spot) => Ground.Ready;
    Spot? IRosterRules.Room(ActorId who, in Spot near, BodySize body) => near;

    /// <summary>They heal by the time, a little of what they lack.</summary>
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse)
    {
        CaughtUp += lapse.Elapsed;
        Harm.Heal(who, lapse.Elapsed, "time");
    }

    public TrackId Health => Life;
    public bool Protects(ActorId who, ActorOrigin origin) => false;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    public void FateChanged(in FateChange change, Actor actor) { }

    /// <summary>Tells of the nearest foe within sight, and whether anything stands between.</summary>
    public void Sense(ActorId who, Actor actor, List<Seen> others)
    {
        Standing own = Roster.StandingOf(who);
        Roster.Near(own.Place, own.Middle, Sight, seen);
        int nearest = -1;
        float least = float.MaxValue;
        ReadOnlySpan<Standing> all = seen.All;
        for (int i = 0; i < all.Length; i++)
        {
            float far = Vector3.DistanceSquared(all[i].Feet, own.Feet);
            if (all[i].Who == who || far >= least || Roster.PresenceOf(all[i].Who) != Presence.Awake || Sides.Of(who, all[i].Who) != Attitude.Hostile) continue;
            (nearest, least) = (i, far);
        }
        if (nearest >= 0) others.Add(new Seen(all[nearest].Who, all[nearest].Feet, !ground.Barriers.Stops(Reaching.Look, own.Middle, all[nearest].Middle), Attitude.Hostile, all[nearest].Fate));
    }

    public void Carry(ActorId who, Actor actor, in Wish wish, float seconds)
    {
        if (wish.Do is string deed) Strikes.Begin(who, deed, at: wish.At);
        if (wish.Way == Way.Stay) return;
        Walker walker = Roster.WalkerOf(who);
        Roster.Near(Field, walker.Feet, Room, about);
        ref PursuitMemory memory = ref actor.Get<Stride>().Memory;
        Gait gait = new(Bed.Speed * seconds, seconds, grids, 8192, step);
        WalkStep next;
        if (wish.Way == Way.After && wish.At is ActorId after)
        {
            Standing target = Roster.StandingOf(after);
            next = pursuit.Step(walker, ref memory, new Quarry(after.Value, target.Feet, target.Body.Radius, Noticed: true, InSight: true, target.From(walker.Feet with { Y = target.Middle.Y })),
                new PursuitOrder(PursuitMove.Chase, 1.2f) { TakesTurn = true }, gait).Walk;
        }
        else next = pursuit.Step(walker, ref memory, null, new PursuitOrder(PursuitMove.Flee, null) { Refuge = wish.Toward }, gait).Walk;
        if (next.Kind is WalkKind.Stay or WalkKind.Straight) return;
        if (next.Feet != walker.Feet) Moved++;
        Roster.Walk(who, next.Feet, next.Yaw);
    }

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        return deed == "shoot" ? Bow : Cut;
    }

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        if (attack.Name == Bow.Name) Arrows++;
        else Blows++;
        return new Blow(1, attack.Name, who);
    }

    public bool Spares(ActorId who, ActorId met) => Sides.Of(who, met) != Attitude.Hostile || Roster.PresenceOf(met) != Presence.Awake;
}
