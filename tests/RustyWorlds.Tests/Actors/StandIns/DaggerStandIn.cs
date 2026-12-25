using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors.StandIns;

// The facts Rusty Dagger keeps about its people and creatures, as small types of our own. Each says which of its facts it is.

/// <summary>How the law and the story look on harming someone.</summary>
internal enum HarmPolicy { Combatant, Protected, LawProtectedCivilian }

/// <summary>What someone hired has agreed to.</summary>
internal sealed record PartyContract(int DailyWage, int PaidThroughDay, int Morale = 70, bool Betrayed = false);

/// <summary>
/// The game's notes about someone, which it changes whether they are here, away or have never been met: what they were made
/// with, whom they know the player by, and their contract.
/// </summary>
internal sealed record DaggerNotes(int Level = 1, string? Gender = null, string[]? Referrals = null, int Disposition = 0, PartyContract? Contract = null);

/// <summary>What has changed about someone's own parts.</summary>
internal sealed record DaggerChanges(double? Hits = null, double? Magicka = null, string? TurnedInto = null, string? Team = null, double PoisonFor = 0);

/// <summary>The part that says what they are by the game's own tables, and what they have been turned into.</summary>
internal sealed record Definition(string Name, string? TurnedInto = null)
{
    internal string Now => TurnedInto ?? Name;
}

/// <summary>A poison that still has this many seconds to run, and takes a hit point every ten.</summary>
internal sealed class Poison
{
    internal double Left { get; set; }
}

/// <summary>
/// A game with Dagger's rules for its actors: sites, people of the seed, of the cast and made on the spot, hit points that
/// stay lost, a law that keeps civilians from harm, and a poison that waits for whoever was left behind.
/// </summary>
internal sealed class DaggerStandIn : IActorMaker<DaggerChanges, DaggerNotes>, IRosterRules, IHarmRules
{
    internal static readonly TrackId Hits = TrackId.Parse("health"), Magicka = TrackId.Parse("magicka");

    internal DaggerStandIn(LedgerState<DaggerChanges, DaggerNotes>? saved = null, double now = 0)
    {
        Store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<DaggerChanges, DaggerNotes>(this);
        if (saved is not null) Ledger.Restore(saved);
        Roster = new Roster(Store, Ledger, this, now);
        Harm = new Harm(Ledger, Roster, this);
        Sides = new Sides(Ledger, Roster, static (side, other) => side == other ? Attitude.Friendly : side == "monsters" || other == "monsters" ? Attitude.Hostile : Attitude.Neutral);
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<DaggerChanges, DaggerNotes> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Sides Sides { get; }
    internal string Site { get; set; } = "Daggerfall/The Rusty Ogre";
    internal Vector3 Origin { get; set; }

    /// <summary>Whether the player has broken the law here, so that civilians may be harmed by them.</summary>
    internal bool Outlaw { get; set; }
    internal List<FateChange> Changes { get; } = [];

    /// <summary>What a quest or the world's seed says of someone before anything has happened.</summary>
    internal Dictionary<ActorOrigin, (HarmPolicy Harm, string Team)> Written { get; } = [];

    private (HarmPolicy Harm, string Team) Of(ActorOrigin origin) => Written.GetValueOrDefault(origin, (HarmPolicy.Combatant, "monsters"));

    internal static StatsComponent Numbers(string definition, int level)
    {
        StatsComponent numbers = new();
        Stat hits = new(definition switch { "imp" => 6, "rat" => 4, "daedra" => 40, _ => 20 } + level * 2), magicka = new(level * 5);
        numbers.AddStat(StatId.Parse("most-hits"), hits);
        numbers.AddStat(StatId.Parse("most-magicka"), magicka);
        numbers.AddTrack(Hits, new Track(hits));
        numbers.AddTrack(Magicka, new Track(magicka));
        return numbers;
    }

    public void Make(ActorId who, Actor actor, ActorOrigin origin, DaggerChanges? kept, DaggerNotes? notes)
    {
        Definition definition = new(origin.Name, kept?.TurnedInto);
        actor.Add(definition);
        actor.Add(new Body(new BodySize(.35f, definition.Now == "imp" ? 1.1f : 1.8f), definition.Now == "imp" ? Moves.Flies : Moves.Walks));
        actor.Add(new Side(kept?.Team ?? Of(origin).Team));
        actor.Add(Numbers(definition.Now, notes?.Level ?? 1));
        if (kept?.Hits is double hits) actor.Get<StatsComponent>().GetTrack(Hits).SetCurrent(hits);
        if (kept?.Magicka is double magicka) actor.Get<StatsComponent>().GetTrack(Magicka).SetCurrent(magicka);
        actor.Add(new Poison { Left = kept?.PoisonFor ?? 0 });
    }

    public DaggerChanges? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Track hits = actor.Get<StatsComponent>().GetTrack(Hits), magicka = actor.Get<StatsComponent>().GetTrack(Magicka);
        string team = actor.Get<Side>().Name;
        DaggerChanges changes = new(hits.Current < hits.MaximumValue ? hits.Current : null, magicka.Current < magicka.MaximumValue ? magicka.Current : null,
            actor.Get<Definition>().TurnedInto, team == Of(origin).Team ? null : team, actor.Get<Poison>().Left);
        return changes == new DaggerChanges() ? null : changes;
    }

    public Ground GroundAt(in Spot spot) => spot.Place == Site ? Ground.Ready : Ground.Elsewhere;
    public Vector3 SceneOffset(string place) => -Origin;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;

    /// <summary>The road's own band of travellers says where those in it are.</summary>
    public Spot? Directed(ActorId who, string director, double moment) => director == "band 7" ? new Spot("the road", new(100, 0, 0)) : null;

    /// <summary>Poison runs on for as long as they were here, and waits while they are left behind.</summary>
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse)
    {
        Poison poison = actor.Get<Poison>();
        if (!lapse.Here || poison.Left <= 0) return;
        double ran = Math.Min(poison.Left, lapse.Elapsed);
        poison.Left -= ran;
        Harm.Hurt(who, new Blow(ran / 10, "poison"));
    }

    public TrackId Health => Hits;
    public bool Protects(ActorId who, ActorOrigin origin) => Of(origin).Harm == HarmPolicy.Protected;
    public bool MayHurt(ActorId who, Actor actor, in Blow blow) => Of(Ledger.OriginOf(who)).Harm != HarmPolicy.LawProtectedCivilian || Outlaw;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    public void FateChanged(in FateChange change, Actor actor) => Changes.Add(change);
}
