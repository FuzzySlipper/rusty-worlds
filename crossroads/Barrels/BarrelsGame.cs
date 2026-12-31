using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Barrels;

/// <summary>
/// Four barrels of powder in the street and seven people who stand about: in the open, behind a wall that comes up to their belts, behind one that comes up to their chins,
/// and round the corner of a house. How strong a blast is, what it does to a wall and to a barrel, and whom it kills, stands here. Whom it reaches, Worlds says.
/// </summary>
internal sealed class BarrelsGame : IActorMaker<object, object>, IRosterRules, IHarmRules, IStrikeRules, IBlastRules, IDoors
{
    internal const string Street = "street", Barrel = "barrel", Flask = "flask", Lights = "light", Throws = "throw", Shoots = "shoot";
    internal const double Whole = 40, Seen = 1.2;
    private const float RunsAt = 3.4f, Thin = .45f;
    private static readonly PlayerTuning Tuning = new();
    private static readonly BodySize Person = new(.3f, 1.75f), Barrelled = new(.35f, .9f);

    internal static readonly Box LowWall = new(new(-1.2f, .375f, .57f), new(1.8f, .75f, .24f), new(.52f, .51f, .48f, 1));
    internal static readonly Vector3[] BarrelsAt = [new(-3.8f, 0, .2f), new(-1.2f, 0, -1.4f), new(1.6f, 0, -2.4f), new(3.1f, 0, .1f)];

    /// <summary>Who stands where, and which way they face. Nothing kills the neighbour.</summary>
    private static readonly (string Name, Vector3 Feet, float Yaw)[] People =
    [
        ("neighbour", new(-4.9f, 0, -1.2f), 1.6f), ("keeper", new(-1.2f, 0, 1.8f), 0), ("cousin", new(-7, 0, 2.1f), 1.6f), ("Ivy", new(4.95f, 0, .3f), -1.6f),
        ("guard", new(.4f, 0, -4.4f), 3), ("Ned", new(1.2f, 0, .3f), 0), ("Maud", new(-4.6f, 0, -3.6f), 2.4f),
    ];

    private readonly Barriers barriers;
    private readonly Ledger<object, object> ledger;
    private readonly List<Door> barrels = [.. BarrelsAt.Select((at, i) => new Door((ulong)i + 1, at - new Vector3(Barrelled.Radius, 0, Barrelled.Radius), at + new Vector3(Barrelled.Radius, Barrelled.Height, Barrelled.Radius), Shut: true))];
    private readonly Happenings happenings = new(kept: 60);
    private readonly List<Flash> flashes = [];
    // They have only just asked for it. Which way they look by the next step is the way it goes.
    private string? asked;
    private double now;

    internal BarrelsGame(ISpatialService spatial, SpatialSession session)
    {
        Shut = new ShutDoors(this);
        barriers = new Barriers(spatial, session, Shut);
        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        ledger = new Ledger<object, object>(this);
        Roster = new Roster(store, ledger, this);
        Harm = new Harm(ledger, Roster, this);
        Strikes = new Strikes(ledger, Roster, Harm, barriers, this) { Log = new(NameOf) };
        Blasts = new Blasts(Strikes, this);
        Player = ledger.Know(ActorOrigin.Named("player"));
        Roster.Send(Player, Whereabouts.At(new Spot(Street, StreetMap.PlayerStart)));
        foreach ((string name, Vector3 feet, float yaw) in People) Roster.Send(ledger.Know(ActorOrigin.Named(name)), Whereabouts.At(new Spot(Street, feet, yaw)));
        Roster.Step(0);
    }

    internal Barriers Barriers => barriers;
    internal ShutDoors Shut { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Strikes Strikes { get; }
    internal Blasts Blasts { get; }
    internal ActorId Player { get; }
    internal Ledger Ledger => ledger;
    internal double Now => now;
    internal Happenings Happenings => happenings;
    internal IReadOnlyList<Flash> Flashes => flashes;

    // What can be tried out.

    /// <summary>How far a barrel goes, in metres, whether it is as strong at the edge, whether a thin wall lets half of it by, and whether people run from what burns.</summary>
    internal float Reach { get; set; } = 4.5f;
    internal bool Even { get; set; }
    internal bool ThroughThin { get; set; }
    internal bool TheyRun { get; set; } = true;

    private Charge Powder => new(new Attack(Barrel, Reach, 0, 0) { Push = 3, Heavy = true, As = Reaching.Blow }) { Even = Even };
    private Charge Lit => new(new Attack(Flask, 3.5f, 0, 0) { Push = 2, Heavy = true, As = Reaching.Blow }) { Even = Even, Fuse = 2.5f };

    internal string NameOf(ActorId who) => ledger.OriginOf(who).Name;
    internal double HealthOf(ActorId who) => Roster.TryGet(who, out Actor? actor) ? actor.Get<StatsComponent>().GetTrack(Health).Current : 0;
    internal bool IsUp => ledger.FateOf(Player) == Fate.Alive;
    internal bool Attacking => asked is not null || Roster.TryGet(Player, out Actor? you) && you.TryGet(out Doing? doing) && doing.Attack is not null;
    internal bool Holds
    {
        get
        {
            foreach (ref readonly Lit one in Blasts.Lit) if (one.Holder == Player) return true;
            return false;
        }
    }

    internal static string Called(ulong barrel) => $"{Barrel}-{barrel}";
    internal bool Stands(string barrel) => barrels.Exists(one => Called(one.Key) == barrel);

    internal void Begin(string deed) => asked = deed;
    internal void LightsOne() => Blasts.Lights(Player, Lit);

    /// <summary>For whoever tries it out: it goes off by itself, and belongs to nobody.</summary>
    internal void SetsOff(string barrel) => GoesOff(barrels.Find(one => Called(one.Key) == barrel), null);

    private void GoesOff(Door barrel, ActorId? by)
    {
        if (barrel.Shut) Blasts.GoesOff(new Burst(Powder, Street, (barrel.Min + barrel.Max) / 2, by) { Thing = Of(barrel) });
    }

    // A little wider than what stops a shot there, so that it is the barrel that a shot meets.
    private static Breakable Of(Door barrel) => new(barrel.Key, barrel.Min - new Vector3(.01f), barrel.Max + new Vector3(.01f));

    /// <summary>One step of everybody here. Returns how fast a push takes the player along, in metres a second.</summary>
    internal Vector3 Step(float seconds, Vector3 feet, Vector3 looking)
    {
        Roster.Walk(Player, feet, Facing.Yaw(looking));
        Roster.Step(now += seconds);
        if (asked is string deed) Strikes.Begin(Player, deed, looking);
        asked = null;
        Strikes.Step(seconds);
        flashes.RemoveAll(flash => now - flash.Since > Seen);
        Vector3 pushed = default;
        foreach (ActorId who in Roster.Here)
        {
            if (!Roster.TryGet(who, out Actor? actor)) continue;
            Vector3 by = actor.TryGet(out Doing? doing) ? doing.Goes() : default;
            if (who == Player) pushed = by / seconds;
            else if (by != default) Goes(who, by, Roster.StandingOf(who).Yaw);
            else if (TheyRun && actor.TryGet(out IMind? mind) && mind is Stander { From: Vector3 from } stander) Runs(who, from, stander, seconds);
        }
        return pushed;
    }

    /// <summary>Whether somebody runs from a charge that is lit.</summary>
    internal bool IsRunning(ActorId who) => TheyRun && Roster.TryGet(who, out Actor? actor) && actor.TryGet(out IMind? mind) && mind is Stander { From: not null };

    private void Runs(ActorId who, Vector3 from, Stander stander, float seconds)
    {
        Standing own = Roster.StandingOf(who);
        Vector3 way = (own.Feet - from) with { Y = 0 };
        if (own.Fate != Fate.Alive || Blasts.Lit.IsEmpty || way.Length() > Reach + 1) stander.From = null;
        else if (way.LengthSquared() > .0001f) Goes(who, Vector3.Normalize(way) * RunsAt * seconds, Facing.Yaw(way));
    }

    private void Goes(ActorId who, Vector3 by, float yaw)
    {
        Standing own = Roster.StandingOf(who);
        float far = by.Length(), wide = own.Body.Radius;
        Vector3 way = by / far, middle = own.Feet + Vector3.UnitY * .5f;
        Roster.Walk(who, own.Feet + way * Math.Clamp(barriers.Clear(Reaching.Body, middle, middle + way * (far + wide)) - wide, 0, far), yaw);
    }

    private void Tell(string what, ActorId? who, ActorId? by, string? with, double? much = null, string? sound = null, Vector3 where = default) => happenings.Add(new Happening(0, now, what)
    {
        Who = who is ActorId one ? NameOf(one) : null, By = by is ActorId his ? NameOf(his) : null, With = with, Much = much, Hurts = much > 0, Sound = sound, Where = where, Carries = sound is null ? 0 : 60,
    });

    /// <summary>What a mind of somebody who stands about knows: from where to run.</summary>
    private sealed class Stander : IMind
    {
        internal Vector3? From { get; set; }
        public Wish Choose(Knowing knowing) => new();
        public void Told(in News news)
        {
            if (news.Kind == NewsKind.AboutToGoOff) From = news.Where;
        }
    }

    // Who there is.

    public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, object? notes)
    {
        StatsComponent numbers = new();
        numbers.AddTrack(Health, new Track(new Stat(Whole)));
        actor.Add(numbers);
        bool player = origin.Name == "player";
        actor.Add(new Body(player ? new(Tuning.Radius, Tuning.Height) : Person));
        if (!player) actor.Add<IMind>(new Stander());
    }

    public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
    public Ground GroundAt(in Spot spot) => Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    public TrackId Health { get; } = TrackId.Parse("health");
    public bool Protects(ActorId who, ActorOrigin origin) => origin.Name is "player" or "neighbour";
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    public void Hurt(ActorId who, Actor actor, in Blow blow, double lost) => Tell("hurt", who, blow.By, blow.Cause, lost);
    public void FateChanged(in FateChange change, Actor actor) => Tell(change.Is == Fate.Dead ? "dies" : "falls", change.Who, change.By, change.Cause);

    // What the player does.

    private static readonly float AtTheEyes = Tuning.EyeHeight / Tuning.Height;
    private static readonly Attack Bow = new("bow", 40, .25f, .25f) { Speed = 28, Starts = AtTheEyes, Push = .1f };

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        return deed switch { Shoots => Bow, Throws => new Attack(Throws, 40, .3f, .2f) { Speed = 9, Lift = 2.6f, Starts = AtTheEyes, Throws = Lit }, _ => null };
    }

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        return new Blow(8, attack.Name, who);
    }

    public bool Spares(ActorId who, ActorId met) => false;

    HitSteps<BlowAt>? IStrikeRules.Steps => steps;
    private readonly HitSteps<BlowAt> steps = new();

    public void Breakables(string place, Vector3 at, float reach, List<Breakable> into)
    {
        foreach (Door barrel in barrels)
            if (Vector3.Distance(Vector3.Clamp(at, barrel.Min, barrel.Max), at) <= reach) into.Add(Of(barrel));
    }

    public void Struck(ActorId who, Attack attack, Breakable met) => GoesOff(barrels.Find(one => one.Key == met.Key), who);

    // What goes off.

    public Blow? BlowOf(in Burst blast, ActorId met, float share, out string? why)
    {
        why = null;
        return new Blow((blast.Of.Name == Barrel ? 70 : 45) * share, blast.Of.Name, blast.By);
    }

    /// <summary>Half of it gets through what is no thicker than a door or a garden wall.</summary>
    public GoesOn? Through(in Burst blast, in SpatialHit wall, Vector3 way, float force)
    {
        if (!ThroughThin) return null;
        Vector3 behind = wall.Point + way * Thin;
        float back = barriers.Clear(blast.Of.With.As, behind, wall.Point, out SpatialHit other);
        // From inside something thicker one sees only the face that the blast came to.
        return other.Present && !other.StartSolid && Thin - back > .01f ? new(Thin - back, force / 2) : null;
    }

    public SetsOff? Reached(in Burst blast, in Breakable thing, float share) => share < .1f ? null : new SetsOff(Powder, .18f);

    public void WentOff(in Burst blast, ReadOnlySpan<BurstMet> met)
    {
        if (blast.Thing is Breakable gone && barrels.RemoveAll(one => one.Key == gone.Key) > 0) Revision++;
        flashes.Add(new(blast.At, blast.Of.With.Reach, now));
        Tell("burst", null, blast.By, blast.Thing is Breakable thing ? Called(thing.Key) : blast.Of.Name, sound: "a blast", where: blast.At);
    }

    // A barrel is as solid as a shut door, until it is gone.

    public ulong Revision { get; private set; } = 1;
    public IReadOnlyList<Door> All => barrels;
}
