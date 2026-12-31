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
using RustyWorlds.Living;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using Standing = RustyWorlds.Actors.Standing;

namespace Crossroads.Market;

/// <summary>What the market keeps about somebody: their health, if it isn't whole, and what is on them.</summary>
internal sealed record MarketKept(double? Health, ConditionState? On);

/// <summary>Where somebody is going, until when they rest there, which zones they know of, by their place among those saved, and whether they have had enough of waiting.</summary>
internal sealed record GoerSave(string Name, bool South, double Rests, int[] Knows, bool Dares);

/// <summary>What a save has of the market.</summary>
internal sealed record MarketSave(LedgerState<MarketKept, object> People, ClockState Clock, ZonesState Zones, GoerSave[] Goers, bool Spilled, bool Carts, bool Spared, bool Patient)
{
    /// <summary>Whether the player crouches.</summary>
    public bool Crouched { get; init; }

    /// <summary>How much has happened, and the last of it.</summary>
    public long Happened { get; init; }
    public IReadOnlyList<Happening> Happenings { get; init; } = [];

    /// <summary>Any jar throw that was under way or in the air.</summary>
    public StrikesState? Strikes { get; init; }
}

/// <summary>
/// The street on market day. Two rows of stalls leave a lane between them, and twelve people go up and down it. Then a lamp falls over and its oil burns in the middle of the
/// lane. Whoever sees it goes round behind the stalls, and when handcarts shut the way there they wait, until they have had enough and run through. Ned has been at the
/// inn, sees nothing, and walks right into it. What burns, whom it spares and who knows of it stands here. Who is in it, how often it hurts them and when it is over,
/// Worlds says.
/// </summary>
internal sealed class MarketGame : IActorMaker<MarketKept, object>, IRosterRules, IHarmRules, IBodyRules, IZoneRules, IStrikeRules, ITimeRules, IDoors, IDisposable
{
    internal const string Street = "street", Throws = "throw", Drunk = "Ned", Waits = "minute";
    internal const double Whole = 40, SpillsAt = 4, LampBurns = 45, JarBurns = 20, Patience = 6;

    /// <summary>How near they have to be to see it, how fast they walk, and how fast they run from a fire or through one, in metres and metres a second.</summary>
    private const float Sees = 9, Walks = 1.4f, Runs = 3;

    private static readonly PlayerTuning Tuning = new();
    private static readonly BodySize Person = new(.28f, 1.75f);
    internal static readonly string[] Names = ["Ada", "Bram", "Cora", Drunk, "Edda", "Finn", "Greta", "Holm", "Ines", "Joss", "Kaya", "Dell"];

    // What burns. It hurts as one steps in and then every half second, and goes on for a moment after one has got out. It never takes the last point: nobody dies of this market.
    private static readonly EffectKind Burns = new("burns") { Every = .5, AtOnce = true, Takes = static (_, _) => 1.5, Leaves = 1 };
    internal static readonly ZoneKind Oil = new("burning oil", Burns, ZoneShape.Round(1.9f, 1.4f)) { Lingers = 1 }, Ring = new("ring of fire", Burns, ZoneShape.Round(1.7f, 1.4f)) { Lingers = 1, WithOwner = true };
    internal static readonly Vector3 LampFalls = new(0, 0, .8f);

    /// <summary>The handcarts that shut the way round behind the stalls, to the west and to the east.</summary>
    private static readonly Door[] Carts = [new(1, new(-5.5f, 0, -3.3f), new(-2.8f, 1.1f, -2.4f), true), new(2, new(2.8f, 0, -3.3f), new(5.5f, 1.1f, -2.4f), true)];

    private readonly Ledger<MarketKept, object> ledger;
    private readonly List<ActorId> goers = [];
    private readonly Dictionary<ActorId, Goer> all = [];
    private readonly Happenings happenings = new(kept: 60);
    private readonly WalkCrowd crowd;
    private readonly Wayfinder ways;
    private static readonly ulong[] Grids = [1];
    private IReadOnlyList<Door> shut = [];
    private Vector3 looking = -Vector3.UnitZ;
    private bool spilled, asked, carts;
    private ulong steps;

    /// <summary>One of the twelve: which end of the street they are going to, and what they know.</summary>
    private sealed class Goer(int number)
    {
        internal int Number { get; } = number;
        internal bool South { get; set; }
        internal double Rests { get; set; }
        internal HashSet<uint> Knows { get; } = [];
        internal bool Dares { get; set; }

        /// <summary>Their way, kept between steps. Before a fire that lies across the only way there is, a search looks through the whole street, and must not be made at every step.</summary>
        internal WalkRoute? Way { get; set; }

        /// <summary>Their own spot at either end.</summary>
        internal Vector3 Goal => Spot(South);
        internal Vector3 Spot(bool south) => new(-2.5f + Number % 6, 0, south ? 7.2f + Number / 6 : -4.2f - Number / 6 * .7f);
    }

    /// <param name="spatial">The Engine's walls.</param>
    /// <param name="crowds">Its crowds. Everybody here walks in one.</param>
    /// <param name="session">Where all that is.</param>
    /// <param name="grid">Makes a grid of the street with these parts.</param>
    /// <param name="saved">What to go on from, or null to begin.</param>
    internal MarketGame(ISpatialService spatial, ICrowdService crowds, SpatialSession session, Func<ulong, IGridCells[], WalkGrid> grid, MarketSave? saved = null)
    {
        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        ledger = new Ledger<MarketKept, object>(this);
        if (saved is not null) ledger.Restore(saved.People);
        Roster = new Roster(store, ledger, this, saved?.Clock.Now ?? 0);
        Harm = new Harm(ledger, Roster, this);
        Bodies = new Bodies(ledger, Roster, Harm, this);
        Zones = new Zones(ledger, Roster, Bodies, this);
        Shut = new ShutDoors(this);
        Ground = new WalkGround(new Barriers(spatial, session, Shut));
        Strikes = new Strikes(ledger, Roster, Harm, Ground.Barriers, this) { Log = new(NameOf) };
        Player = ledger.Know(ActorOrigin.Named("player"));
        Roster.Send(Player, ledger.WhereaboutsOf(Player) ?? Whereabouts.At(new Spot(Street, StreetMap.PlayerStart with { Z = 10 })));
        for (int i = 0; i < Names.Length; i++)
        {
            ActorId who = ledger.Know(ActorOrigin.Named(Names[i]));
            goers.Add(who);
            // Half of them begin at either end, one a little after the other, so that some are in the middle of the lane when it happens.
            Goer goer = all[who] = new Goer(i) { South = i % 2 == 0, Rests = i * .4 };
            Roster.Send(who, ledger.WhereaboutsOf(who) ?? Whereabouts.At(new Spot(Street, goer.Spot(!goer.South))));
        }
        Clock = new Clock(this,
        [
            new Steady("people", Live), new Due("effects", () => Bodies.Next, Bodies.Happen), new Due("zones", () => Zones.Next, Zones.Happen),
            new Due("the lamp", () => spilled ? null : SpillsAt, _ => Spill()), new AtAStop("people", _ => Roster.Place()),
        ], saved?.Clock ?? new ClockState(0));
        if (saved is not null) Restore(saved);
        Roster.Step(Clock.Now);
        if (saved?.Strikes is StrikesState strikes) Strikes.Restore(strikes, static name => name == Throws ? Jar : null);
        // All walk by the same one. Whoever doesn't know of a fire leaves it out. Everybody knows of the handcarts.
        Grid = grid(1, [Shut, new ZoneCells(Zones, Roster)]);
        crowd = new WalkCrowd(crowds, session, new Everybody(this), new WalkCrowdTuning(Room: .15f, Acceleration: 6, Narrows: .6f, Restless: 2));
        ways = new Wayfinder(Ground, new WalkRules { Crowd = crowd, MayStep = Zones.MayStep, LeavesOut = Zones.LeavesOut });
    }

    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Bodies Bodies { get; }
    internal Zones Zones { get; }
    internal Strikes Strikes { get; }
    internal Clock Clock { get; }
    internal WalkGround Ground { get; }
    internal WalkGrid Grid { get; }
    internal Wayfinder Ways => ways;
    internal ShutDoors Shut { get; }
    internal ActorId Player { get; }
    internal Ledger Ledger => ledger;
    internal Happenings Happenings => happenings;
    internal double Now => Clock.Now;
    internal IReadOnlyList<ActorId> Goers => goers;

    // What can be tried out.

    /// <summary>Whether handcarts shut the way round as soon as nobody is in theirs, whether fire leaves the player alone, and whether the others wait until it has burnt out.</summary>
    internal bool HasCarts
    {
        get => carts;
        set
        {
            carts = value;
            if (!value) Shuts([]);
        }
    }
    internal bool Spared { get; set; }
    internal bool Patient { get; set; }

    internal string NameOf(ActorId who) => ledger.OriginOf(who).Name;
    internal bool IsUp => ledger.FateOf(Player) == Fate.Alive;
    internal double HealthOf(ActorId who) => Roster.TryGet(who, out Actor? actor) ? actor.Get<StatsComponent>().GetTrack(Health).Current : 0;
    internal bool IsBurning(ActorId who) => Roster.TryGet(who, out Actor? actor) && actor.Get<Condition>().Has(Burns.Name);
    internal bool IsWaiting(ActorId who) => Zones.HeldSince(who) is not null;
    internal bool Dares(ActorId who) => all.TryGetValue(who, out Goer? goer) && goer.Dares;
    internal bool Knows(ActorId who, Zone zone) => who == Player || all[who].Knows.Contains(zone.Number);
    internal bool Throwing => asked || Strikes.Shots.Length > 0 || Roster.TryGet(Player, out Actor? you) && you.TryGet(out Doing? doing) && doing.Attack is not null;
    internal void Throw() => asked = true;

    /// <summary>A ring of fire goes with the player for a while. It does nothing to them.</summary>
    internal void GoesWithYou() => Zones.LayWith(Player, Ring, JarBurns, by: Player);
    internal bool HasRing
    {
        get
        {
            foreach (Zone zone in Zones.All) if (zone.With == Player) return true;
            return false;
        }
    }

    /// <summary>Why a minute can't pass at once just now, or null.</summary>
    internal string? NoTime
    {
        get
        {
            foreach (ActorId who in Roster.Here) if (IsBurning(who)) return who == Player ? "You are burning." : $"{NameOf(who)} is burning.";
            return null;
        }
    }

    internal void PassAMinute()
    {
        Clock.Begin(Waits, 60);
        if (Clock.Pass() != Passing.Over) Clock.Passage?.GiveUp();
        Zones.Step();
    }

    // How it goes.

    internal void Step(float seconds, Vector3 feet, Vector3 looks)
    {
        looking = looks;
        Clock.Step(seconds);
        Roster.Walk(Player, feet, Facing.Yaw(looks));
        Roster.Step(Now);
        if (carts && shut.Count < Carts.Length) Shuts([.. Carts.Where(cart => shut.Contains(cart) || !Goers.Append(Player).Any(who => IsAt(cart, Roster.StandingOf(who))))]);
        Grid.Update();
        steps++;
        foreach (ActorId who in goers) Goes(who, all[who], seconds);
        crowd.Step(seconds);
        if (asked) Strikes.Begin(Player, Throws, looks);
        asked = false;
        Strikes.Step(seconds);
        Zones.Step();
    }

    private void Goes(ActorId who, Goer goer, float seconds)
    {
        Walker walker = Roster.WalkerOf(who);
        Look(who, goer, walker);
        if (!goer.Dares && !Patient && Zones.HeldSince(who) is double since && Now - since > Patience)
        {
            goer.Dares = true;
            Tell("dares", who);
        }
        Vector3 goal = goer.Goal;
        float speed = goer.Dares || IsBurning(who) ? Runs : Walks;
        // Whoever knows that they stand in it gets out first, the shortest way.
        Vector3? wayOut = Zones.WayOut(who, Grid, new StandInSearch(12, .5f, 4));
        if (wayOut is Vector3 clear) goal = clear;
        if (wayOut is null && Now < goer.Rests)
        {
            Put(who, ways.Rest(walker, new(0, 0, .8f), seconds));
            return;
        }
        Put(who, ways.Step(walker, new(goal, speed * seconds, seconds, Grids, 20_000, steps) { Route = goer.Way ??= new(Grid, .5f) }));
        if (wayOut is not null || new Vector2(walker.Feet.X - goal.X, walker.Feet.Z - goal.Z).Length() > .7f) return;
        (goer.South, goer.Rests, goer.Dares) = (!goer.South, Now + 1.5 + goer.Number * .35, false);
    }

    /// <summary>For whoever shows them: whether somebody rests at the end of the street with nothing to fear, and how far it is still to where they rest.</summary>
    internal bool IsAtEase(ActorId who) => all.TryGetValue(who, out Goer? goer) && Now < goer.Rests && !IsBurning(who) && Zones.HeldSince(who) is null;
    internal float? ToGo(ActorId who) => all.TryGetValue(who, out Goer? goer) && Roster.StandingOf(who).Feet is var at ? Now < goer.Rests ? 0 : MathF.Max(0, new Vector2(at.X - goer.Goal.X, at.Z - goer.Goal.Z).Length() - .7f) : null;

    private void Put(ActorId who, in WalkStep step) => Roster.Walk(who, step.Feet, step.Yaw);

    /// <summary>They know of a fire once they have had it before their eyes. Ned never has.</summary>
    private void Look(ActorId who, Goer goer, in Walker walker)
    {
        if (NameOf(who) == Drunk) return;
        foreach (Zone zone in Zones.All)
        {
            if (goer.Knows.Contains(zone.Number) || Vector3.Distance(zone.At, walker.Feet) > Sees) continue;
            if (!Ground.Barriers.Stops(Reaching.Look, walker.Feet + Vector3.UnitY * 1.6f, zone.At + Vector3.UnitY)) goer.Knows.Add(zone.Number);
        }
    }

    private void Spill()
    {
        spilled = true;
        Lay(LampFalls, LampBurns, null);
        Tell("lamp", null, sound: "breaking glass", where: LampFalls);
    }

    private void Lay(Vector3 at, double lasts, ActorId? by) => Zones.Lay(Oil, Street, at with { Y = Ground.FloorUnder(at + Vector3.UnitY * .3f, 0, 4) ?? 0 }, lasts, by: by);

    private static bool IsAt(Door cart, in Standing one) =>
        one.Feet.X > cart.Min.X - .4f && one.Feet.X < cart.Max.X + .4f && one.Feet.Z > cart.Min.Z - .4f && one.Feet.Z < cart.Max.Z + .4f;

    private void Shuts(IReadOnlyList<Door> now)
    {
        if (now.Count == shut.Count) return;
        shut = now;
        Revision++;
    }

    private void Live(Stretch stretch)
    {
        if (stretch.Doing is not null)
        {
            Roster.Pass(stretch.To);
            return;
        }
        foreach (ActorId who in Roster.Awake) if (Roster.TryGet(who, out Actor? actor)) Bodies.Live(who, actor, stretch.To);
        Roster.Lived(stretch.To);
    }

    private void Tell(string what, ActorId? who, string? sound = null, Vector3 where = default) =>
        happenings.Add(new Happening(0, Now, what) { Who = who is ActorId one ? NameOf(one) : null, Sound = sound, Where = where, Carries = sound is null ? 0 : 40 });

    // What a save has.

    internal MarketSave Save()
    {
        ZonesState zones = Zones.Save();
        uint[] numbers = [.. Zones.All.ToArray().Select(static zone => zone.Number)];
        return new(ledger.Read(), Clock.Read(), zones, [.. goers.Select(who => all[who] is var goer
            ? new GoerSave(NameOf(who), goer.South, goer.Rests, [.. goer.Knows.Select(number => Array.IndexOf(numbers, number)).Where(static at => at >= 0).Order()], goer.Dares) : throw new InvalidOperationException())],
            spilled, carts, Spared, Patient) { Happened = happenings.Count, Happenings = [.. happenings.Last], Strikes = Strikes.Save() };
    }

    private void Restore(MarketSave saved)
    {
        (spilled, carts, Spared, Patient) = (saved.Spilled, saved.Carts, saved.Spared, saved.Patient);
        happenings.Restore(saved.Happened, saved.Happenings);
        Zones.Restore(saved.Zones, static name => name == Ring.Name ? Ring : Oil);
        foreach (GoerSave one in saved.Goers)
        {
            Goer goer = all[ledger.Know(ActorOrigin.Named(one.Name))];
            (goer.South, goer.Rests, goer.Dares) = (one.South, one.Rests, one.Dares);
            foreach (int at in one.Knows) goer.Knows.Add(Zones.All[at].Number);
        }
    }

    // What the fire does.

    /// <summary>The ring does nothing to whoever carries it, and no fire does anything to the player if they have it so.</summary>
    public bool Spares(Zone zone, ActorId who) => who == Player && (Spared || zone.With == Player);

    /// <summary>The player goes where they like. The others stay out of what they know of, until they have had enough of waiting. Nobody runs into one that somebody carries about.</summary>
    public bool Avoids(Zone zone, ActorId who) => who != Player && all[who] is var goer && (!goer.Dares || zone.With is not null) && goer.Knows.Contains(zone.Number);

    /// <summary>Only whoever hasn't seen it goes as if it weren't there. One who dares to go through still goes by the shortest way through it.</summary>
    public bool Ignores(Zone zone, ActorId who) => who != Player && !all[who].Knows.Contains(zone.Number);

    public void Ended(Zone zone)
    {
        foreach (Goer goer in all.Values) goer.Knows.Remove(zone.Number);
        Tell("burnt-out", null, where: zone.At);
    }

    public void Began(ActorId who, Actor actor, Effect effect) => Tell("burns", who);
    public double Mends(ActorId who, Actor actor) => actor.Get<Condition>().Has(Burns.Name) ? 0 : .5;

    // Who there is.

    public void Make(ActorId who, Actor actor, ActorOrigin origin, MarketKept? kept, object? notes)
    {
        StatsComponent numbers = new();
        Track health = new(new Stat(Whole));
        numbers.AddTrack(Health, health);
        actor.Add(numbers);
        actor.Add(new Body(origin.Name == "player" ? new(Tuning.Radius, Tuning.Height) : Person));
        Condition.Give(actor, kept?.On, static _ => Burns);
        if (kept?.Health is double left) health.SetCurrent(left);
    }

    public MarketKept? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        double left = actor.Get<StatsComponent>().GetTrack(Health).Current;
        MarketKept kept = new(left < Whole ? left : null, Condition.Read(actor));
        return kept is { Health: null, On: null } ? null : kept;
    }

    public Ground GroundAt(in Spot spot) => RustyWorlds.Actors.Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) => Bodies.CatchUp(who, actor, lapse);

    public TrackId Health { get; } = TrackId.Parse("health");
    public bool Protects(ActorId who, ActorOrigin origin) => true;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Down;
    public void FateChanged(in FateChange change, Actor actor)
    {
        Bodies.FateChanged(change, actor);
        Zones.FateChanged(change);
    }

    // What the player throws: a jar of lamp oil with a burning rag, which breaks wherever it ends.

    private static readonly Attack Jar = new(Throws, 25, .2f, .3f) { Speed = 14, Starts = Tuning.EyeHeight / Tuning.Height };

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        return deed == Throws ? Jar : null;
    }

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = "a jar does no harm by itself";
        return null;
    }

    public bool Spares(ActorId who, ActorId met) => false;

    void IStrikeRules.Ended(in ShotEnd end)
    {
        // It breaks on a wall and what is in it runs down there, a little before it.
        Vector3 at = end.Shot.At - end.Shot.Way * .2f;
        Lay(at, JarBurns, end.Shot.By);
        Tell("jar", null, sound: "breaking glass", where: at);
    }

    // The handcarts are as solid as shut doors.

    public ulong Revision { get; private set; } = 1;
    public IReadOnlyList<Door> All => shut;

    public void Dispose() => crowd.Dispose();

    /// <summary>Everybody whose body counts for the crowd.</summary>
    private sealed class Everybody(MarketGame game) : IReadOnlyList<Walker>
    {
        public Walker this[int index] => game.Roster.WalkerOf(index == 0 ? game.Player : game.goers[index - 1]);
        public int Count => game.goers.Count + 1;
        public IEnumerator<Walker> GetEnumerator() => Enumerable.Range(0, Count).Select(i => this[i]).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
