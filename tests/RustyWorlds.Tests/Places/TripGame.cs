using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Places;

/// <summary>A place that gets ready when the test says so, with a stretch of ground to load for it.</summary>
/// <param name="game">Whose trip it is.</param>
/// <param name="stretch">The ground that was loaded for it.</param>
internal sealed class Making(TripGame game, Stretch stretch) : IGetsReady
{
    internal Stretch Stretch { get; } = stretch;
    internal Readiness Now { get; set; } = game.AtOnce;

    /// <summary>What happens first when it is looked at.</summary>
    internal Action? Looking { get; set; }

    public Readiness Look()
    {
        Looking?.Invoke();
        if (Now.IsReady) Stretch.Ready = true;
        return Now;
    }

    public void Arrived()
    {
        game.Told.Add("the old ground goes");
        game.Here?.LetGo(game.Roster, game.Things);
        game.Here = Stretch;
    }

    public void LetGo()
    {
        game.Told.Add("the new ground goes");
        Stretch.Dispose();
    }
}

/// <summary>
/// The parish with trips in it. Ground is loaded for a hundred metres about the player, and about wherever a trip goes, with an
/// origin that can refuse. Every answer is the test's to give.
/// </summary>
internal sealed class TripGame : ICrossingRules, IDisposable
{
    /// <summary>A spot far out in the same land.</summary>
    internal static readonly Spot Moor = new(Parish.Land, new(9000.25f, 0, -7000.5f));

    /// <param name="atlas">The places, by default the parish's own.</param>
    /// <param name="saved">A saved game to go on from.</param>
    internal TripGame(Atlas? atlas = null, LedgerState<Kept, string>? saved = null, double now = 0, Func<string, IMind?>? minds = null, IWorldOriginService? origins = null, SpatialSession? session = null, params AtAnEdge[] also)
    {
        Atlas = atlas ?? new Parish().Atlas;
        Session = session ?? TestOrigins.Session();
        Grounds = new Grounds(Atlas, origins ?? Origins);
        Game = new ParishGame(new Hamlet(saved, now) { Atlas = Atlas, Loaded = Grounds, MindOf = minds ?? (_ => null) },
            [new AsTheyLeave("what is told", edge => Told.Add($"{edge.Who} leaves {edge.Place}")), new AsTheyEnter("what is told", edge => Told.Add($"{edge.Who} enters {edge.Place}")), .. also]);
        Origin = new SceneOrigin(Grounds, Session, Roster, new AlsoMoves("what is told", _ => Told.Add("the origin moves")));
        Player = Game.Game.Ledger.Know(ActorOrigin.Named("captain"));
        Crossings = new Crossings(Player, Atlas, Roster, Game.Edges, this, Origin) { OriginWithin = 100 };
        Game.Game.OnNoRoom = Crossings.NoRoom;
    }

    internal Atlas Atlas { get; }
    internal TestOrigins Origins { get; } = new();
    internal SpatialSession Session { get; }
    internal Grounds Grounds { get; }
    internal ParishGame Game { get; }
    internal Roster Roster => Game.Roster;
    internal SceneOrigin Origin { get; }
    internal Crossings Crossings { get; }
    internal ActorId Player { get; }

    /// <summary>The ground the player is on.</summary>
    internal Stretch? Here { get; set; }

    /// <summary>Optional things store whose ground leaves alongside the roster when a crossing arrives.</summary>
    internal RustyWorlds.Handling.Things? Things { get; set; }

    /// <summary>All that was told of edges, ends and ground, in order.</summary>
    internal List<string> Told { get; } = [];

    /// <summary>Every place that was ever begun to be made ready.</summary>
    internal List<Making> Makings { get; } = [];

    /// <summary>How far a new one is from the start.</summary>
    internal Readiness AtOnce { get; set; }

    internal Func<Trip, string?> Refusing { get; set; } = _ => null;
    internal Action<Trip, List<Traveller>> Along { get; set; } = (_, _) => { };
    internal Func<Spot, Spot> Settling { get; set; } = found => found;
    internal Func<ActorId, float, double?> Behind { get; set; } = (_, _) => null;
    internal Func<ActorId, double, bool> Tires { get; set; } = (_, waited) => waited >= 5;
    internal Func<Traveller, Spot, IReadOnlyList<Arrival>, Spot?> Finds { get; set; } = (who, near, taken) => near with { Feet = near.Feet + new Vector3(taken.Count, 0, 0) };
    internal Action<Trip, IReadOnlyList<Arrival>> OnMoved { get; set; } = (_, _) => { };

    /// <summary>Loads the ground about a spot, lays what is solid there, and stands the player on it.</summary>
    internal void Begin(Spot at, Action? lay = null)
    {
        Here = Load(at);
        lay?.Invoke();
        Here.Ready = true;
        Roster.Send(Player, Whereabouts.At(Innermost(at)));
        Game.Step();
    }

    internal Stretch Load(Spot about)
    {
        Stretch stretch = Grounds.Load(Atlas[about.Place].Ground, Session);
        stretch.Around(about, 100);
        return stretch;
    }

    internal Spot Innermost(Spot at) => Atlas.Innermost(at);

    /// <summary>Company of this trade by the player's side.</summary>
    internal ActorId Hire(string trade, Vector3 aside)
    {
        Spot by = Roster.Where(Player)!.Value;
        ActorId who = Game.Put(trade, Innermost(by with { Feet = by.Feet + aside }));
        Roster.Send(who, Whereabouts.InCompanyOf(Player));
        Game.Step();
        return who;
    }

    /// <summary>A trip that writes down how it ended.</summary>
    internal Trip To(Spot to, string why = "a spell", bool holds = false) => new(why, to) { HoldsWorld = holds, Then = end => Told.Add($"{why}: {end.How}{(end.Why is null ? "" : $", {end.Why}")}{(end.Who is null ? "" : $", {end.Who}")}") };

    /// <summary>One update: a step of the world unless it is held, and then of the trips.</summary>
    internal void Update(int times = 1)
    {
        for (int i = 0; i < times; i++)
        {
            if (!Crossings.HoldsWorld) Game.Step();
            Crossings.Step();
        }
    }

    internal Vector3 InLand(ActorId who) => Atlas.In(Parish.Land, Roster.Where(who)!.Value).Feet;

    public string? Refuses(Trip trip) => Refusing(trip);

    public IGetsReady MakeReady(Trip trip)
    {
        Makings.Add(new Making(this, Load(trip.To ?? new Spot(trip.Place, default))));
        return Makings[^1];
    }

    public void Party(Trip trip, List<Traveller> along) => Along(trip, along);
    public double? Follows(Trip trip, ActorId who, float far) => Behind(who, far);
    public bool GivesUp(ActorId who, double waited) => Tires(who, waited);
    public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => Finds(who, near, taken);
    public Spot Settles(in Traveller who, in Spot found) => Settling(found);
    public void Moved(Trip trip, IReadOnlyList<Arrival> arrivals) => OnMoved(trip, arrivals);

    public void Dispose() => Session.Dispose();
}
