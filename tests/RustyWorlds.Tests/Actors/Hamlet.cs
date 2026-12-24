using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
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
internal sealed class Hamlet : IActorMaker<Kept, string>, IRosterRules, IHarmRules, IMindRules
{
    internal const string Gate = "gate", Mill = "mill";
    internal static readonly TrackId Life = TrackId.Parse("life");
    internal static readonly StatId MostLife = StatId.Parse("most-life");
    internal static readonly BodySize Person = new(.3f, 1.8f);
    internal static readonly Spot Post = new(Gate, new Vector3(2, 0, 3));

    internal Hamlet(LedgerState<Kept, string>? saved = null, double now = 0)
    {
        Store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<Kept, string>(this);
        if (saved is not null) Ledger.Restore(saved);
        Roster = new Roster(Store, Ledger, this, now);
        Harm = new Harm(Ledger, Roster, this);
        Minds = new Minds(Ledger, Roster, this);
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<Kept, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Minds Minds { get; }

    /// <summary>Everything the game was told, in order.</summary>
    internal List<string> Told { get; } = [];
    internal Dictionary<string, Ground> Grounds { get; } = [];
    internal Func<Spot, bool> Near { get; set; } = _ => true;
    internal Vector3 Offset { get; set; }
    internal HashSet<string> Protected { get; } = [];
    internal Func<ActorId, bool> Safe { get; set; } = _ => false;
    internal Func<Spot, bool> HasRoom { get; set; } = _ => true;
    internal Action<ActorId>? OnHurt { get; set; }
    internal Action<ActorId>? OnDeath { get; set; }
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

    public Ground GroundAt(in Spot spot) => Near(spot) ? Grounds.GetValueOrDefault(spot.Place, Ground.Ready) : Ground.Elsewhere;
    public Vector3 SceneOffset(string place) => Offset;
    public bool Together(string place, string other) => place == other || Alone != place && Alone != other;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => HasRoom(near) ? near : null;

    public void CatchUp(ActorId who, Actor actor, in Lapse lapse)
    {
        Told.Add($"{who} caught up {lapse.Elapsed} {(lapse.Here ? "here" : "away")}");
        if (OnCatchUp is not null) OnCatchUp(who, lapse);
        else Harm.Heal(who, lapse.Elapsed / 60, "rest");
    }

    public void Came(ActorId who, Actor actor) => Told.Add($"{who} came");
    public void NoRoom(ActorId who) => Told.Add($"{who} had no room");
    public void Removed(ActorId who, string reason) => Told.Add($"{who} removed: {reason}");
    public void Going(ActorId who, Actor actor, Parting parting) => Told.Add($"{who} going: {parting}, life {actor.Get<StatsComponent>().GetTrack(Life).Current}");

    public TrackId Health => Life;
    public bool Protects(ActorId who, ActorOrigin origin) => origin.Place is string place && Protected.Contains(place) || Safe(who);
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    public void Hurt(ActorId who, Actor actor, in Blow blow, double lost) => OnHurt?.Invoke(who);
    public void FateChanged(in FateChange change, Actor actor)
    {
        Told.Add($"{change.Who} {change.Is} by {change.By?.ToString() ?? "nobody"}: {change.Cause}");
        if (change.Is == Fate.Dead) OnDeath?.Invoke(change.Who);
    }

    public void Sense(ActorId who, Actor actor, List<Seen> others) { }
    public void Carry(ActorId who, Actor actor, in Wish wish, float seconds) => Wishes[who] = wish;
}

/// <summary>A mind that always wants the same thing, and remembers what it was told.</summary>
internal sealed class OneWish(string deed) : IMind
{
    internal List<News> Heard { get; } = [];
    public Wish Choose(Knowing knowing) => new(Do: deed);
    public void Told(in News news) => Heard.Add(news);
}
