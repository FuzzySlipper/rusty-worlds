using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors.StandIns;

// The facts Rusty Wandering keeps about its creatures and people, as small types of our own.

/// <summary>What has changed about one of them: its health, in the game's whole numbers.</summary>
internal sealed record WanderingChanges(int? Health = null);

/// <summary>The part that says what an animal is like. It is drawn from the animal's own number, so it is never saved.</summary>
internal sealed record Coat(string Kind, bool Young, float Size, int Colour);

/// <summary>Where an animal keeps to beside its leader. It is worked out again when the herd is, so it isn't saved either.</summary>
internal sealed class Slot
{
    internal Vector2 Beside { get; set; }
}

/// <summary>The part that says who a townsperson is, as the town's roster has them.</summary>
internal sealed record Townsfolk(string Role, Vector3 Home, Vector3 Work);

/// <summary>
/// A game with Wandering's rules for its actors: whole-number health that mends, herds whose losses count wherever they fall,
/// caves and an overworld, townspeople nobody can kill by chance, a day everyone keeps to, and travellers who are wherever the
/// day has them on the trail.
/// </summary>
internal sealed class WanderingStandIn : IActorMaker<WanderingChanges, string>, IRosterRules, IHarmRules
{
    internal const string Overworld = "overworld", Cave = "cave 3", Town = "Hollowford";
    internal const double Day = 24 * 3600, GetsUpAfter = Day;
    internal const float Notices = 160;
    internal static readonly TrackId HealthTrack = TrackId.Parse("health");
    internal static readonly ActorOrigin Tinker = ActorOrigin.Named("the tinker"), Miller = ActorOrigin.Seeded(Town, "3,2/hearth#0");

    internal WanderingStandIn(LedgerState<WanderingChanges, string>? saved = null, double now = 8 * 3600)
    {
        Store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<WanderingChanges, string>(this);
        if (saved is not null) Ledger.Restore(saved);
        Roster = new Roster(Store, Ledger, this, now);
        Harm = new Harm(Ledger, Roster, this);
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<WanderingChanges, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Vector3 Player { get; set; }

    /// <summary>Where the player is, so which ground is there: the overworld with its towns, or one cave.</summary>
    internal string Space { get; set; } = Overworld;
    internal List<FateChange> Changes { get; } = [];

    /// <summary>What an animal is like, from its number in its herd and nothing else.</summary>
    internal static Coat CoatOf(string kind, ulong number) => new(kind, number % 4 == 3, .9f + number * 7 % 5 * .05f, (int)(number * 13 % 6));

    /// <summary>Where the tinker is by the day: he walks four kilometres of trail from six in the morning until four, and sleeps in town.</summary>
    internal static Spot TinkerAt(double now)
    {
        double hour = now % Day / 3600;
        return hour is >= 6 and < 16 ? new Spot(Overworld, new((float)((hour - 6) * 400), 0, 500), MathF.PI / 2) : new Spot(Town, new(2, 0, 2));
    }

    internal static Spot MillerAt(double now) => new(Town, now % Day / 3600 is >= 7 and < 19 ? new Vector3(30, 0, 5) : new Vector3(3, 0, 8));

    public void Make(ActorId who, Actor actor, ActorOrigin origin, WanderingChanges? kept, string? notes)
    {
        string kind = origin.Kind == OriginKind.Born ? origin.Name.Split('@')[0] : "person";
        if (kind != "person")
        {
            Coat coat = CoatOf(kind, origin.Seed);
            actor.Add(coat);
            actor.Add(new Slot());
        }
        else if (origin == Miller) actor.Add(new Townsfolk("miller", MillerAt(0).Feet, MillerAt(Day / 2).Feet));
        actor.Add(kind == "gaunt" ? new Body(new BodySize(.4f, 1.2f), Moves.Crawls) : new Body(new BodySize(.3f, kind == "deer" ? 1.3f : 1.7f)));
        StatsComponent numbers = Numbers(kind switch { "gaunt" => 30, "deer" => CoatOf(kind, origin.Seed).Young ? 6 : 12, _ => 20 });
        if (kept?.Health is int health) numbers.GetTrack(HealthTrack).SetCurrent(health);
        actor.Add(numbers);
        // Indoors in the evening, she is in the town and can't be seen or struck.
        if (origin == Miller && MillerAt(Roster.Now).Feet == actor.Get<Townsfolk>().Home) actor.Add(new OutOfSight("indoors"));
    }

    internal static StatsComponent Numbers(double health)
    {
        StatsComponent numbers = new();
        Stat most = new(health);
        numbers.AddStat(StatId.Parse("most-health"), most);
        numbers.AddTrack(HealthTrack, new Track(most));
        return numbers;
    }

    public WanderingChanges? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Track health = actor.Get<StatsComponent>().GetTrack(HealthTrack);
        return health.Current < health.MaximumValue ? new WanderingChanges((int)health.Current) : null;
    }

    public Ground GroundAt(in Spot spot) => spot.Place != Cave == (Space == Overworld) && (spot.Place != Overworld || Vector3.Distance(spot.Feet, Player) < Notices) ? Ground.Ready : Ground.Elsewhere;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public Spot? Directed(ActorId who, string director, double moment) => director == "the trail" ? TinkerAt(moment) : null;

    /// <summary>A quarter of anyone's health comes back in a day, in whole points.</summary>
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse)
    {
        Track health = actor.Get<StatsComponent>().GetTrack(HealthTrack);
        double points = Math.Floor(health.MaximumValue / 4 * lapse.Now / Day) - Math.Floor(health.MaximumValue / 4 * (lapse.Now - lapse.Elapsed) / Day);
        if (points > 0) Harm.Heal(who, points, "time");
    }

    public TrackId Health => HealthTrack;
    public bool Protects(ActorId who, ActorOrigin origin) => origin.Kind is OriginKind.Seeded or OriginKind.Named;

    /// <summary>A hunter only ever knocks prey down; the player kills it.</summary>
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) =>
        blow.By is ActorId by && actor.TryGet(out Coat? prey) && prey.Kind == "deer" && Ledger.OriginOf(by).Kind == OriginKind.Born ? Fate.Down : Fate.Dead;

    public bool GetsUp(ActorId who, Actor actor, Track health) => Roster.TimeOf(who) - Ledger.FateSince(who) >= GetsUpAfter;
    public void FateChanged(in FateChange change, Actor actor) => Changes.Add(change);

    /// <summary>Sets a herd down about its home, its leader first and each of the others in its own place beside the leader.</summary>
    internal ActorId[] Wake(Herd herd, Spot home)
    {
        ActorOrigin[] members = [.. herd.Members];
        Roster.Belong(home.Place, members.Select((member, i) => new Placing(member, home with { Feet = home.Feet + new Vector3(i * 2, 0, i % 2) })));
        Roster.Step(Roster.Now);
        ActorId[] woken = [.. members.Select(Ledger.Know)];
        for (int i = 0; i < woken.Length; i++)
            if (Roster.TryGet(woken[i], out Actor? animal)) animal.Get<Slot>().Beside = new(i * 2, i % 2);
        return woken;
    }
}
