using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>What the test game keeps about someone: health if it isn't whole, and what they have become.</summary>
internal sealed record Kept(double? Health = null, string? Became = null);

/// <summary>What someone is now, by the test game's word for it: a part of the game's own.</summary>
internal sealed record Trade(string Name);

/// <summary>
/// The smallest game with actors: open ground, health that comes back a point a minute, and a record of all it was told.
/// Everyone seeded in the hamlet is protected if the game says so.
/// </summary>
internal sealed class Hamlet : IActorMaker<Kept, string>, IRosterRules, IHarmRules, IMindRules, IStrikeRules
{
    internal const string Gate = "gate", Mill = "mill";
    internal static readonly TrackId Life = TrackId.Parse("life");
    internal static readonly StatId MostLife = StatId.Parse("most-life");
    internal static readonly BodySize Person = new(.3f, 1.8f);
    internal static readonly Spot Post = new(Gate, new Vector3(2, 0, 3));

    internal Hamlet(LedgerState<Kept, string>? saved = null, double now = 0, Barriers? barriers = null)
    {
        Store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<Kept, string>(this);
        if (saved is not null) Ledger.Restore(saved);
        Roster = new Roster(Store, Ledger, this, now);
        Harm = new Harm(Ledger, Roster, this);
        Minds = new Minds(Ledger, Roster, this);
        Sides = new Sides(Ledger, Roster, (side, other) => Between(side, other));
        Barriers = barriers ?? Boxes.Between(Walls);
        Strikes = new Strikes(Ledger, Roster, Harm, Barriers, this) { Log = Log = new(who => Names.GetValueOrDefault(who) ?? $"{who}"), Yields = Yields };
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<Kept, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Minds Minds { get; }
    internal Sides Sides { get; }
    internal Strikes Strikes { get; }
    internal StrikeLog Log { get; }
    internal Yields Yields { get; } = new();

    /// <summary>What goes off, in a test in which something does.</summary>
    internal Blasts? Blasts { get; set; }
    internal Dictionary<ActorId, string> Names { get; } = [];
    internal Barriers Barriers { get; }

    /// <summary>What one side thinks of another. The wild is against everyone.</summary>
    internal Func<string, string, Attitude> Between { get; init; } = static (side, other) => side == other ? Attitude.Friendly : side == "wild" || other == "wild" ? Attitude.Hostile : Attitude.Neutral;

    /// <summary>Everything the game was told, in order.</summary>
    internal List<string> Told { get; } = [];
    internal Dictionary<string, Ground> Grounds { get; } = [];
    internal Func<Spot, bool> Near { get; set; } = _ => true;
    internal Vector3 Offset { get; set; }
    internal HashSet<string> Protected { get; } = [];
    internal Func<ActorId, bool> Safe { get; set; } = _ => false;
    internal Func<Spot, bool> HasRoom { get; set; } = _ => true;

    /// <summary>Looks for room, in a test that has a floor and walls.</summary>
    internal Func<ActorId, Spot, BodySize, Spot?>? FindsRoom { get; set; }
    internal Action<ActorId>? OnHurt { get; set; }
    internal Action<ActorId>? OnCame { get; set; }
    internal Action<ActorId>? OnNoRoom { get; set; }
    internal Action<Stat, Renewal>? OnRenewed { get; set; }
    internal Action<ActorId>? OnDeath { get; set; }
    internal Func<ActorId, bool>? OnGetsUp { get; set; }
    internal Action<ActorId, Lapse>? OnCatchUp { get; set; }

    /// <summary>A place that no other lies in one scene with.</summary>
    internal string? Alone { get; set; }
    internal Dictionary<ActorId, Wish> Wishes { get; } = [];

    /// <summary>What there is to be: how much life, and what body.</summary>
    internal Dictionary<string, (double Life, Body Body)> Kinds { get; init; } = new()
    {
        ["guard"] = (10, new Body(Person)),
        ["captain"] = (20, new Body(Person)),
        ["child"] = (5, new Body(new BodySize(.2f, 1.1f))),
    };

    internal Func<string, IMind?> MindOf { get; set; } = _ => null;

    internal double LifeOf(ActorId who)
    {
        using Visit visit = Roster.Visit(who);
        return visit.Actor.Get<StatsComponent>().GetTrack(Life).Current;
    }

    /// <summary>A guard of the gate, standing at it.</summary>
    internal ActorId PutGuard()
    {
        ActorOrigin guard = ActorOrigin.Seeded(Gate, "guard");
        Roster.Belong(Gate, [new(guard, Post)]);
        Roster.Step(Roster.Now);
        return Ledger.Know(guard);
    }

    /// <summary>Someone's numbers when nothing has happened to them.</summary>
    internal StatsComponent Numbers(string trade)
    {
        StatsComponent numbers = new();
        Stat most = new(Kinds[trade].Life);
        numbers.AddStat(MostLife, most);
        numbers.AddTrack(Life, new Track(most));
        return numbers;
    }

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Kept? kept, string? notes)
    {
        string trade = kept?.Became ?? origin.Name;
        actor.Add(new Trade(trade));
        actor.Add(Kinds[trade].Body);
        actor.Add(Numbers(trade));
        if (kept?.Health is double health) actor.Get<StatsComponent>().GetTrack(Life).SetCurrent(health);
        if (MindOf(trade) is IMind mind) actor.Add(mind);
    }

    public Kept? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Track life = actor.Get<StatsComponent>().GetTrack(Life);
        string trade = actor.Get<Trade>().Name;
        Kept kept = new(life.Current < life.MaximumValue ? life.Current : null, trade == origin.Name ? null : trade);
        return kept == new Kept() ? null : kept;
    }

    /// <summary>The ground at each spot, for a place that isn't all there.</summary>
    internal Func<Spot, Ground>? Half { get; init; }

    /// <summary>What of its places is loaded, for a test in which that comes and goes.</summary>
    internal RustyWorlds.Places.Grounds? Loaded { get; init; }

    public Ground GroundAt(in Spot spot) => Loaded is not null ? Loaded.GroundAt(spot) : Half is not null ? Half(spot) : Near(spot) ? Grounds.GetValueOrDefault(spot.Place, Ground.Ready) : Ground.Elsewhere;

    /// <summary>Its places, for a test that has more than names for them.</summary>
    internal Atlas? Atlas { get; init; }

    public Vector3 SceneOffset(string place) => Loaded is not null ? Loaded.SceneOffset(place) : Atlas is null ? Offset : Offset + Atlas.Lies(place);
    public bool Together(string place, string other) => Atlas?.Together(place, other) ?? (place == other || Alone != place && Alone != other);
    public Spot Innermost(in Spot at) => Atlas?.Innermost(at) ?? at;
    public bool Within(string place, string around) => Atlas?.Within(place, around) ?? place == around;

    /// <summary>Where a wagon, a trail or the like has someone at a moment.</summary>
    internal Func<ActorId, double, Spot?> Directs { get; set; } = (_, _) => null;
    public Spot? Directed(ActorId who, string director, double moment) => Directs(who, moment);

    public Spot? Room(ActorId who, in Spot near, BodySize body) => FindsRoom is not null ? FindsRoom(who, near, body) : HasRoom(near) ? near : null;

    public void CatchUp(ActorId who, Actor actor, in Lapse lapse)
    {
        Told.Add($"{who} caught up {lapse.Elapsed} {(lapse.Here ? "here" : "away")}");
        if (OnCatchUp is not null) OnCatchUp(who, lapse);
        else Harm.Heal(who, lapse.Elapsed / 60, "rest");
    }

    public void Came(ActorId who, Actor actor)
    {
        Told.Add($"{who} came");
        OnCame?.Invoke(who);
    }

    public void NoRoom(ActorId who)
    {
        Told.Add($"{who} had no room");
        OnNoRoom?.Invoke(who);
    }

    public void Removed(ActorId who, string reason) => Told.Add($"{who} removed: {reason}");
    public void Going(ActorId who, Actor actor, Parting parting) => Told.Add($"{who} going: {parting}, life {actor.Get<StatsComponent>().GetTrack(Life).Current}");

    public TrackId Health => Life;
    public bool Protects(ActorId who, ActorOrigin origin) => origin.Place is string place && Protected.Contains(place) || Safe(who);
    public bool GetsUp(ActorId who, Actor actor, Track health) => OnGetsUp?.Invoke(who) ?? health.Current > health.Minimum;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    public void Hurt(ActorId who, Actor actor, in Blow blow, double lost) => OnHurt?.Invoke(who);
    public void Renewed(ActorId who, Actor actor, StatsComponent before, in Renewal how) => OnRenewed?.Invoke(actor.Get<StatsComponent>().GetStat(MostLife), how);
    public void FateChanged(in FateChange change, Actor actor)
    {
        Told.Add($"{change.Who} {change.Is} by {change.By?.ToString() ?? "nobody"}: {change.Cause}");
        if (change.Is == Fate.Dead) OnDeath?.Invoke(change.Who);
    }

    private readonly Nearby about = new();

    /// <summary>They see everyone within twenty metres.</summary>
    public void Sense(ActorId who, Actor actor, List<Seen> others)
    {
        Standing own = Roster.StandingOf(who);
        Roster.Near(own.Place, own.Middle, 20, about);
        foreach (Standing met in about.All)
            if (met.Who != who) others.Add(new Seen(met.Who, Roster.InPlace(own.Place, met.Feet), !Barriers.Stops(Reaching.Look, own.Middle, met.Middle), Sides.Of(who, met.Who), met.Fate));
    }

    /// <summary>Puts them where they want to go at three metres a second, and has them strike.</summary>
    public void Carry(ActorId who, Actor actor, in Wish wish, float seconds)
    {
        Wishes[who] = wish;
        if (wish.Way == Way.Along) Roster.Walk(who, Roster.WalkerOf(who).Feet + wish.Toward * (3 * seconds), Facing.Yaw(wish.Look ?? wish.Toward));
        if (wish.Do is string deed) Strikes.Begin(who, deed, wish.Look, wish.At);
    }

    internal Dictionary<string, Attack> Attacks { get; } = new()
    {
        ["cut"] = new Attack("sword", Reach: 1.5f, WindUp: .2f, Recovery: .3f),
        ["sweep"] = new Attack("scythe", Reach: 2, WindUp: .2f, Recovery: .3f) { HalfArc = MathF.PI / 2, Most = 5, Lasts = .2f },
        ["shoot"] = new Attack("bow", Reach: 40, WindUp: .2f, Recovery: .3f) { Speed = 20 },
    };

    /// <summary>What is solid: boxes in the scene.</summary>
    internal List<(Vector3 Min, Vector3 Max)> Walls { get; } = [];
    internal List<Breakable> Seals { get; } = [];
    internal bool Tired { get; set; }

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = Attacks.ContainsKey(deed) && Tired ? "tired" : null;
        return refusal is null ? Attacks.GetValueOrDefault(deed) : null;
    }

    public void Began(ActorId who, Actor actor, Attack attack) => Told.Add($"{who} began: {attack.Name}");
    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = Misses(met);
        return why is null ? new Blow(HarmOf(attack), attack.Name, who) : null;
    }

    /// <summary>How much an attack hurts, for a test that has it from somewhere.</summary>
    internal Func<Attack, double> HarmOf { get; set; } = static _ => 3;

    /// <summary>Why someone is missed after all, or null when they aren't.</summary>
    internal Func<ActorId, string?> Misses { get; set; } = _ => null;
    public bool Spares(ActorId who, ActorId met) => Sides.Of(who, met) == Attitude.Friendly;
    public void Struck(ActorId who, Attack attack, Breakable met) => Told.Add($"{who} struck thing {met.Key}: {attack.Name}");

    /// <summary>Whether they still have what they are about to let go.</summary>
    internal Func<ActorId, bool> LetsGo { get; set; } = _ => true;
    bool IStrikeRules.LetsGo(ActorId who, Actor actor, Attack attack) => LetsGo(who);

    /// <summary>What has been cast, and why somebody can't.</summary>
    internal List<CastAt> Cast { get; } = [];
    internal Func<ActorId, Attack, Standing, Vector3?>? Origin { get; set; }
    Vector3? IStrikeRules.OriginOf(ActorId who, Attack attack, in Standing own) => Origin?.Invoke(who, attack, own);

    internal Func<ActorId, string?> Breaking { get; set; } = _ => null;
    void IStrikeRules.Casts(in CastAt cast) => Cast.Add(cast);

    /// <summary>Whether somebody can pay for another beat of what they keep up, and what was kept up until when and why it was over.</summary>
    internal Func<int, bool> Pays { get; set; } = static _ => true;
    internal List<(KeptUp Cast, string? Why)> Kept { get; } = [];
    bool IStrikeRules.Pays(ActorId who, Actor actor, Attack attack, int beat) => Pays(beat);
    void IStrikeRules.Kept(in KeptUp cast, string? why) => Kept.Add((cast, why));
    string? IStrikeRules.Breaks(ActorId who, Actor actor, Attack attack) => Breaking(who);

    /// <summary>How each shot ended.</summary>
    internal List<ShotEnd> Ended { get; } = [];
    void IStrikeRules.Ended(in ShotEnd end) => Ended.Add(end);

    /// <summary>How a shot goes on through what it has met, for a test in which one does.</summary>
    internal Func<ShotEnd, GoesOn?>? GoesThrough { get; set; }
    GoesOn? IStrikeRules.Through(in ShotEnd met) => GoesThrough?.Invoke(met);

    /// <summary>The road from a hit to a wound, for a test that wants it.</summary>
    public HitSteps<BlowAt>? Steps { get; set; }
    internal Func<ActorId, ReelValues> Reels { get; set; } = _ => new();
    internal HitRule<BlowAt>? AsksGuard { get; set; }
    public ReelValues ReelsOf(ActorId who, Actor actor) => Reels(who);
    void IStrikeRules.Guards(ref Impact<BlowAt> hit, Actor actor, Doing struck) => AsksGuard?.Invoke(ref hit);

    // For attacks with a lunge. A body goes where its blow has it, unless a test holds it back.
    internal Func<ActorId, StruckAt> StrikesAt { get; set; } = _ => StruckAt.SeenFromOutside;
    internal Func<ActorId, Vector3, Vector3>? Holds { get; set; }
    internal Func<ActorId, float?> Guarding { get; set; } = _ => null;
    internal Func<ActorId, Vector3> Walks { get; set; } = _ => default;
    internal Action<ActorId, Actor, LungeStep>? Moves { get; set; }
    StruckAt IStrikeRules.HowStruck(ActorId who, Actor actor) => StrikesAt(who);
    public Vector3 GoingOf(ActorId who, Actor actor) => Walks(who);
    public float? GuardsIn(ActorId who, Actor actor, ActorId by) => Guarding(who);
    public void Comes(ActorId who, Actor actor, in LungeStep step, float seconds)
    {
        if (Moves is not null)
        {
            Moves(who, actor, step);
            return;
        }
        Vector3 feet = Roster.StandingOf(who).Feet + step.By + actor.Get<Doing>().Goes();
        Roster.Walk(who, Holds?.Invoke(who, feet) ?? feet, step.Yaw);
    }

    /// <summary>How much may come at once at somebody, for a test that has somebody seen from inside.</summary>
    internal Func<ActorId, PressureValues?> Presses { get; set; } = _ => null;
    public PressureValues? PressureOn(ActorId who, Actor actor) => Presses(who);

    /// <summary>Harm that may not touch them just now.</summary>
    internal Func<ActorId, bool> Immune { get; set; } = _ => false;
    public bool MayHurt(ActorId who, Actor actor, in Blow blow) => !Immune(who);

    public void Breakables(string place, Vector3 at, float reach, List<Breakable> into) => into.AddRange(Seals);
}

/// <summary>A mind that always wants the same thing, and remembers what it was told.</summary>
internal sealed class OneWish(string deed) : IMind
{
    internal List<News> Heard { get; } = [];
    public Wish Choose(Knowing knowing) => new(Do: deed);
    public void Told(in News news) => Heard.Add(news);
}
