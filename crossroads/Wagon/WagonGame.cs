using System.Globalization;
using System.Numerics;
using Crossroads.Causeway;
using Crossroads.Flour;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Noticing;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Wagon;

/// <summary>What the road keeps of someone.</summary>
/// <param name="Pack">What is in their pack, or null as long as it is as it was to begin with.</param>
/// <param name="Health">How much they have left, or null when that is all of it.</param>
/// <param name="Dies">When they die of the wound they have, if they have one.</param>
/// <param name="Laid">Where everything lies in the pack, in the order of <see cref="Pack"/>, or null when it lies one after the other.</param>
internal sealed record Kept(string? Pack = null, double? Health = null, double? Dies = null, string? Laid = null);

/// <summary>How the gate stands, and when it will be shut or opened by itself, if ever.</summary>
internal readonly record struct GateTimes(bool Shut = false, double? Shuts = null, double? Opens = null);

/// <summary>
/// Everything a save has of the road. All of it is one part: the wagon goes by the clock, by who is alive and by the gate, and what
/// it carries is in the store as soon as it has arrived.
/// </summary>
/// <param name="People">Who is alive, and where.</param>
/// <param name="Things">What lies where, and what is in it.</param>
/// <param name="Clock">What time it is.</param>
/// <param name="Journeys">How far the wagon has come.</param>
/// <param name="Gate">How the gate stands.</param>
/// <param name="Centre">The middle of the ground that is there.</param>
/// <param name="Happened">How many things have happened.</param>
/// <param name="Happenings">The last of them.</param>
/// <param name="Owed">How long what the player has just done still keeps them.</param>
internal sealed record WagonSave(LedgerState<Kept, string> People, ThingsState Things, ClockState Clock, IReadOnlyList<JourneyState> Journeys, GateTimes Gate, Vector3 Centre, long Happened, IReadOnlyList<Happening> Happenings, float Owed)
{
    /// <summary>What lies on the hotbar, and which place is chosen.</summary>
    public HotbarState? Hotbar { get; init; }

    /// <summary>What lies on the ring of the player's own.</summary>
    public HotbarState? OwnCommands { get; init; }

    /// <summary>What there is of the fight beside the road, in the scene that has one.</summary>
    public FightSave? Fight { get; init; }

    /// <summary>What there is of the morning of the clerk's note, in the scene that is about it.</summary>
    public NoteSave? Note { get; init; }

    /// <summary>What there is of the morning of the downpour, in the scene that is about it.</summary>
    public RainSave? Rain { get; init; }

    /// <summary>What there is of the bakery at the end of the road, in the scene that is about its flour.</summary>
    public FlourSave? Flour { get; init; }

    /// <summary>The player's active road trip record, saved alongside the clock. Null when on foot.</summary>
    public TravelState? Travel { get; init; }

    /// <summary>Any blow or arrow that was under way.</summary>
    public StrikesState? Strikes { get; init; }

    /// <summary>Saved W2a routing permissions, rain schedule, and traveller knowledge. Null when unused.</summary>
    public TravelSetup? TravelSetup { get; init; }

    /// <summary>Active pairwise range intervals saved alongside the clock. Null when no watches are registered.</summary>
    public IReadOnlyList<RangePairState>? Ranges { get; init; }

    /// <summary>An open road-meeting offer awaiting a choice (or landing), saved alongside Travel. Null when none is open or on foot.</summary>
    public MeetingOffer? Meeting { get; init; }

    /// <summary>Saved W4a road-meeting watch configuration for the wagon scene. Null when unused.</summary>
    public MeetingSetup? MeetingSetup { get; init; }

    /// <summary>Saved W4b road-sightings configuration for the wagon scene. Null when unused.</summary>
    public SightingSetup? SightingSetup { get; init; }

    /// <summary>Saved W4b knowledge, traces, and sighting-watch states. Null when unused.</summary>
    public WagonSightingsSave? Sightings { get; init; }

    /// <summary>Happening numbers that occurred out of the player's sight and are hidden from ordinary player logs.</summary>
    public long[]? Unseen { get; init; }
}

/// <summary>Saved road-meeting watch settings for the Crossroads wagon scene.</summary>
internal readonly record struct MeetingSetup(bool Enabled = false, MeetingDecisionKind Mode = MeetingDecisionKind.Offer, double Range = 4);

/// <summary>
/// A wagon with fourteen sacks of grain, a driver and two guards on a bent road of 84 metres, with a gate at 56 and the store at its
/// end. Left alone it is there after a minute, whether or not anybody watches.
/// <para>Ground is there only within <see cref="Sight"/> of the player. Where it isn't, the wagon is a line in the journeys, and where
/// it is, a driver walks in front of a wagon that can be stopped, robbed and shoved.</para>
/// <para>The causeway is the same road with a small fight beside it (<see cref="SmallFight"/>), which has lines of its own on the clock's list.</para>
/// </summary>
internal sealed class WagonGame : IActorMaker<Kept, string>, IRosterRules, IJourneyRules, ITravelRules, IRangeRules, IMeetingRules, ICrossingRules, ITimeRules, IHarmRules, IStrikeRules, IUseRules
{
    internal const string Sleep = "lying down", LiesHurt = "lying hurt", WagonMeetingWatch = "wagon:meeting";

    /// <summary>How far a gun is heard, and what its shot does, in metres.</summary>
    private const float Loud = 150;

    /// <summary>How fast the wagon goes, in metres for each second of play.</summary>
    internal const double Speed = 1.4;

    /// <summary>How far about the player there is ground, and how far they go before it follows them, in metres.</summary>
    internal const float Sight = 21, Hop = 3;

    /// <summary>How far behind the driver the middle of the wagon is, and the first guard, and how far after that the second.</summary>
    internal const float Trace = 1.9f, FirstGuard = 3.6f, NextGuard = 1.2f;

    /// <summary>How long a guard needs to take the reins, and how long somebody lives who has an arrow in them, in seconds of play.</summary>
    internal const double HandsOver = 10, Bleeds = 20;
    internal const string AWound = "a wound";

    // What has to be clear about the driver: ahead of them, back to their heels, and as wide as the wagon that comes after them.
    private const float Ahead = .7f, Heels = .3f;

    /// <summary>How near the wagon goes past the player without having to stop, in metres.</summary>
    private const float Brushes = .02f;

    /// <summary>How near what stops it is found, in metres.</summary>
    private const double Hair = .001;

    private const ulong GridId = 1;
    private const float Runs = 3;
    private static readonly ulong[] Grids = [GridId];
    internal static readonly BodySize Person = new(.3f, 1.75f);
    internal static readonly BodySize Lying = new(.3f, .3f);

    /// <summary>How much health anyone has: two strokes of a sword.</summary>
    private const double AtBest = 2;
    private static readonly StatId Full = StatId.Parse("health-at-best");
    private static readonly ActorOrigin PlayerOrigin = ActorOrigin.Named("player");
    internal static readonly ActorOrigin Driver = ActorOrigin.Named("driver"), First = ActorOrigin.Named("guard-1"), Second = ActorOrigin.Named("guard-2");

    private static readonly Verb Takes = new("take", "Takes it along."), Looks = new("search", "Looks what is in it."), Shoves = new("shove", "Shoves it two metres aside, away from you.") { Takes = Verb.AtIt },
        Opens = new("open", "Opens it."), Shuts = new("shut", "Shuts it.");
    private static readonly Use LookInside = new(Looks, "Look inside"), Empty = new(Looks, "Look inside (empty)");

    // The mark is at the player's eyes, so an arrow starts there.
    private static readonly PlayerTuning Eyes = new();
    internal static readonly Attack Sword = new("sword", 1.6f, .25f, .35f) { HalfArc = .8f }, Bow = new("bow", 40, .4f, .6f) { Speed = 26, Starts = Eyes.EyeHeight / Eyes.Height };

    private readonly ClosedWays closed = new();
    private readonly StandingWagon standing = new();
    private readonly WalkGrid grid;
    private readonly Wayfinder ways;
    private readonly Nearby about = new();
    private readonly Happenings happenings = new(kept: 60);
    private readonly WagonGoods goods;
    private readonly RoadPlan plan;
    private readonly int guards, gateway;
    private GateTimes gate;
    private TravelSetup travelSetup;
    private MeetingSetup meetingSetup;
    private readonly List<TravelCost> travelCostsReported = [];
    private readonly Dictionary<string, Road> extraRoads = new(StringComparer.Ordinal);
    private readonly List<RangeEvent> rangeEvents = [];
    private Spot? landingPlayerSpot;

    // The middle of the ground that is there, and of the ground that is to be there, which takes so many updates to load.
    private Vector3 centre, loads;
    private int loaded;
    private readonly int takes;

    // Ground being made ready for a step-down Places.Trip while travelling; keeps the abandoned body's ground inactive.
    private sealed class LandingGround
    {
        internal Vector3 At;
        internal int Loaded;
        internal bool Ready;
    }

    private LandingGround? landing;
    private readonly ClearSpots clearSpots;

    // While the player lay hurt they saw and heard nothing. The first thing that happened then, and the last.
    private (long From, long To) missed;
    private readonly HashSet<long> unseen = [];
    private ulong step;

    // What the player asked for since the last step. Which way they look by then is the way it goes.
    private (string Deed, ActorId? At)? asked;
    private ActorId? met;

    // What the player was told of the wagon last: what keeps it, if anything did.
    private string? told;

    /// <param name="engine">The Engine.</param>
    /// <param name="session">What everybody walks on.</param>
    /// <param name="play">Whether the world goes on.</param>
    /// <param name="saved">What a save has of it, or null to begin.</param>
    /// <param name="pace">How many seconds of the road's time pass in one of the player's. The wagon looks as fast at any.</param>
    /// <param name="guards">How many guards go with it.</param>
    /// <param name="gate">When the gate is shut and opened by itself.</param>
    /// <param name="causeway">For the causeway, how it begins. Without it this is the wagon's road alone.</param>
    /// <param name="flour">Whether there is a bakery at the end of it that waits for flour (<see cref="FlourMorning"/>).</param>
    internal WagonGame(IEngineContext engine, SpatialSession session, PlayTime play, WagonSave? saved = null, double pace = 1, int guards = 2, GateTimes gate = default, CausewayStart? causeway = null, bool sightings = false, bool flour = false)
    {
        plan = flour ? FlourMap.Plan : causeway?.Plan ?? WagonMap.Plan;
        StartsAt = saved?.Clock.Now ?? plan.Begins;
        takes = causeway?.Loads ?? 0;
        gateway = plan.Road.Gates.ToList().FindIndex(one => one.Name == WagonMap.Gate);
        if (causeway is not null) Fight = new SmallFight(this, causeway, saved?.Fight);
        if (causeway?.Note == true) (Note, guards, gate) = (new ClerksNote(this, saved?.Note), 0, NoteMap.Gate);
        if (causeway?.Storm is Storm storm) Rain = new Downpour(this, engine.Weather, storm, saved?.Rain, saved?.Clock.Now ?? plan.Begins);
        if (flour) (Flour, guards) = (new FlourMorning(this, saved?.Flour), 0);
        (Play, Pace, this.guards, this.gate) = (play, pace, guards, saved?.Gate ?? gate);
        travelSetup = saved?.TravelSetup ?? new TravelSetup();
        meetingSetup = saved?.MeetingSetup ?? new MeetingSetup();
        if (saved?.Unseen is { Length: > 0 } savedUnseen)
            foreach (long number in savedUnseen) unseen.Add(number);
        SightingSetup sightingSetup = saved?.SightingSetup ?? new SightingSetup(Enabled: sightings && causeway is null);
        Sighting = new WagonSightings(this, sightingSetup, saved?.Sightings);
        Shut = new ShutDoors(closed);
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        grid = new WalkGrid(engine.Spatial, session, engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = GridId,
            CellSize = .5,
            Character = standard with { Shape = standard.Shape with { StandingHeight = Person.Height, Radius = Person.Radius } },
        }, Shut, new ShutDoors(standing));
        grid.Derive(plan.Min - Vector3.UnitY, plan.Max + Vector3.UnitY * 3);
        Walkable = new WalkGround(new Barriers(engine.Spatial, session, Shut));
        ways = new Wayfinder(Walkable, new WalkRules { KeepApart = new BodiesApart(about, new()), Footing = new Footing(Walkable, [grid], new(6, 1), within: 1, againAfter: 600), Backoff = new(8, 64) });

        Store.Register(EngineComponentTypes.Transform);
        Things = new Things(Store, this, Warned.Add) { Floor = Walkable, Makes = MakeLying };
        Ledger = new Ledger<Kept, string>(this);
        if (saved is not null)
        {
            Ledger.Restore(saved.People);
            Things.Restore(saved.Things);
            happenings.Restore(saved.Happened, saved.Happenings);
        }
        goods = new WagonGoods(Warned.Add);
        Roster = new Roster(Store, Ledger, this, saved?.Clock.Now ?? plan.Begins);
        Contents = new Contents(Things, Ledger, Roster, goods.Containers, goods);
        Harm = new Harm(Ledger, Roster, this);
        Strikes = new Strikes(Ledger, Roster, Harm, Walkable.Barriers, this) { Log = new(NameOf) };
        People people = new(Roster, Lying, NameOf);
        Uses = new Uses(Ledger, Roster, Walkable.Barriers, this, Things, people) { Play = play };
        Doorways = new Doorways(closed, Things, people, Walkable.Barriers, WagonMap.Place);
        Journeys = new Journeys(Ledger, Roster, this);
        Player = Ledger.Know(PlayerOrigin);
        Atlas = new Atlas();
        Atlas.Outermost(WagonMap.Place);
        Edges = new Edges(Atlas, Roster);
        clearSpots = new ClearSpots(Atlas, Roster, Walkable)
        {
            Within = 1.5f,
            Accepts = (who, spot) => IsFree(who, spot.Feet, Person.Radius)
                && !InShutGate(spot.Feet)
                && (Meetings?.IsLanding != true || (Meetings.IsOnApproachSide(spot) && ClearOfComingWagon(spot.Feet, Person.Radius))),
        };
        Crossings = new Crossings(Player, Atlas, Roster, Edges, this);
        // Whoever comes to the gate at the very moment it is shut finds it shut, and at the moment it is opened they find it open.
        // Of the fight, the checkpoint opens like the gate, and what a shot or the fire does comes after whoever arrives.
        Clock = new Clock(this,
        [
            new Steady("people", stretch =>
            {
                if (stretch.Doing is null) Roster.Lived(stretch.To);
                else Roster.Pass(stretch.To);
            }),
            new Due("wounds", () => Roster.Here.Min(DiesAt), at => Die(Roster.Here.First(who => DiesAt(who) == at), at)),
            .. Fight is null ? (Timed[])[] : [Fight.Blow, Fight.Checkpoint],
            new Due("the gate is shut", () => this.gate.Shuts, _ =>
            {
                this.gate = this.gate with { Shuts = null };
                SetGate(shut: true);
            }),
            new Due("the gate is opened", () => this.gate.Opens, _ =>
            {
                this.gate = this.gate with { Opens = null };
                SetGate(shut: false);
            }),
            .. Flour?.Lines ?? [],
            new Due("travel", () => Travel?.NextAt, at => Travel!.SettleAt(at)),
            new Due("journeys", () => Journeys.NextAt, Journeys.SettleAt),
            new Due("ranges", () => Ranges?.NextAt, at => Ranges!.SettleAt(at)),
            new Due("sightings", () => Sightings?.NextAt, at => Sightings!.SettleAt(at)),
            .. Sighting.Lines,
            .. Fight is null ? (Timed[])[] : [Fight.Gun, Fight.Shells, Fight.Fire, Fight.Count],
            // Whatever has reached the factor by the moment at which he decides, he goes by.
            .. Note is null ? (Timed[])[] : [Note.Bell, Note.Decision],
            .. Rain?.Lines ?? [],
            // The player is about to see all of it again, unless still on a map road trip.
            new AtAStop("everyone", _ =>
            {
                if (Travel?.IsActive == true) return;
                Roster.Place();
                Journeys.Step(0);
                WorkTheGate();
                Doorways.Step(1);
            }),
        ], saved?.Clock ?? new ClockState(plan.Begins)) { Pace = pace };
        Travel = new RoadTravel(Player, Roster, Clock, Crossings, this, Journeys);
        Locations = new Locations(Atlas, Ledger, Roster, Crossings, Travel);
        Ranges = new RoadRanges(Clock, this);
        Sightings = new RoadSightings(Clock, Sighting.Knowledge, Sighting, Travel, Sighting.Traces);
        Meetings = new RoadMeetings(Travel, Clock, this, Journeys);
        if (saved is not null) Journeys.Restore(saved.Journeys, RoadNamed);

        Spot start = Ledger.WhereaboutsOf(Player)?.Spot ?? new Spot(WagonMap.Place, plan.PlayerStart, plan.PlayerYaw);
        centre = loads = saved?.Centre ?? start.Feet;
        // Put the player in the roster first so they stay present with their belongings before activating any restored trip record.
        Roster.Send(Player, Whereabouts.At(start));
        Roster.Step(Roster.Now);
        if (saved is not null)
        {
            Travel.Restore(saved.Travel, RoadNamed);
            Ranges.Restore(saved.Ranges);
            Meetings.Restore(saved.Meeting);
        }
        Sighting.Attach(Sightings, saved?.Sightings);
        if (meetingSetup.Enabled) EnsureWagonMeetingWatch();
        Furnish();
        if (saved is null) Begin();
        else Uses.Owe(Player, saved.Owed);
        if (!Travel.IsActive)
        {
            Things.ComeAll();
            Journeys.Step(0);
            See();
            Roster.Step(Roster.Now);
        }
        if (saved?.Strikes is StrikesState strikes) Strikes.Restore(strikes, AttackNamed);
        WorkTheGate();
        Doorways.Step(1);
        if (!Travel.IsActive) Things.ComeAll();
        told = Way?.Held?.By;
    }

    private Road RoadNamed(string road) => extraRoads.TryGetValue(road, out Road? extra) ? extra
        : road == CausewayMap.Walk.Name ? CausewayMap.Walk
        : WagonMap.Network.TryGetRoad(road, out Road? found) ? found!
        : Downpour.RoadOf(road) ?? plan.Road;

    /// <summary>Registers an additional road by name for multi-road proofs and save/restore.</summary>
    internal void RegisterRoad(Road road) => extraRoads[road.Name] = road;

    /// <summary>What there is to use on the road and never goes anywhere.</summary>
    private void Furnish()
    {
        // The leaf begins open whatever the gate is, so that a save has it when it isn't: it can stand open for a wagon while the gate is shut.
        Things.Add(WagonMap.Gate, new Spot(WagonMap.Place, WagonMap.Leaf.Centre), WagonMap.Leaf.Shape(), leaf => leaf
            .Give(new Openable(Doorways, new(Opens, "Open")) { Takes = .5f, Begins = true, NoHand = "Only the lever beside it moves it.", WhenOpen = WagonMap.LeafOpen })
            .Give(new ClosesWay(Doorways)).Give(new Called(Kind: ThingKind.Place)));
        Things.Add(WagonMap.Lever, new Spot(WagonMap.Place, WagonMap.LeverBox.Centre), WagonMap.LeverBox.Shape(), lever => lever.Give(new GateLever(() => gate.Shut, shut => SetGate(shut, byHand: true), new(Shuts, "Shut the gate"), new(Opens, "Open the gate"))));
        if (Fight is null)
        {
            Things.Add(plan.Into, new Spot(WagonMap.Place, WagonMap.Bin.Centre), WagonMap.Bin.Shape(), GiveStore);
            if (Flour is null) Sighting.FurnishDispatch();
        }
    }

    private void GiveStore(Actor store) => store.Give(new HoldsThings(Contents) { Look = LookInside, LookEmpty = Empty });

    /// <summary>Has a thing that stays where it is be there as long as its ground is.</summary>
    internal void ComesWithItsGround(string name, in Box box, Action<Actor> give) => ComesWithItsGround(name, box.Centre, box.Shape(), give);

    internal void ComesWithItsGround(string name, Vector3 centre, Shape shape, Action<Actor> give)
    {
        Spot at = new(WagonMap.Place, centre);
        bool here = Things.TryGet(name, out Usable _), ready = GroundAt(at) == Ground.Ready;
        if (ready && !here) Things.Add(name, at, shape, give);
        else if (here && !ready) Things.Leave(name);
    }

    /// <summary>The wagon sets out, and nothing has happened yet.</summary>
    private void Begin()
    {
        AddWagon();
        Contents.Change(WagonMap.Wagon, (edit, its) => edit.Add(its, plan.Load.Id, WagonGoods.Room, WhenFull.RefuseAll));
        foreach (Vector3 at in WagonMap.Logs) PutDown(WagonMap.Log, new Spot(WagonMap.Place, at));
        Fight?.Begin();
        Note?.Begin();
        Rain?.Begin();
        Flour?.Begin();
        if (Flour is null) Journeys.SetOut(WagonMap.Wagon, plan.Road, Speed / Pace, [.. new[] { Driver, First, Second }.Take(1 + guards).Select(Ledger.Know)]);
    }

    /// <summary>Something lies here from now on that nobody has put down. Its name, by which it can be taken away.</summary>
    internal string PutDown(string kind, in Spot at)
    {
        string id = Things.Put(kind, at);
        Contents.Change(id, (edit, its) => edit.Add(its, kind == WagonMap.Log ? WagonGoods.Log.Id : WagonGoods.Beans.Id, 1, WhenFull.RefuseAll));
        return id;
    }

    private static readonly Spot WagonBegins = new(WagonMap.Place, new(-Trace, 0, 0), MathF.PI / 2);

    private void AddWagon() => Things.Add(WagonMap.Wagon, WagonBegins, WagonMap.Cart, wagon => wagon
        .Give(new HoldsThings(Contents) { Look = LookInside, LookEmpty = Empty })
        .Give(new OneUse(new(Shoves, "Shove it") { Takes = .5f }, by => Shove(by.From)) { WhyNot = () => Way is { InPlay: true } ? null : "It is too heavy, with nobody to lead it." }));

    /// <summary>What somebody has put down: a log across the road, or a sack of whatever it was.</summary>
    private Shape MakeLying(string kind, Actor thing)
    {
        bool log = kind == WagonMap.Log;
        thing.Give(new Loose()).Give(new Called(Sort: kind)).Give(new HoldsThings(Contents)
        {
            Whole = new(Takes, log ? "Take the log" : "Take the sack"), Look = log ? null : LookInside, GoesWhenEmpty = true, TakesIn = false,
        });
        return log ? WagonMap.LogShape : WagonMap.SackShape;
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<Kept, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Strikes Strikes { get; }
    internal Things Things { get; }
    internal Contents Contents { get; }
    internal Uses Uses { get; }
    internal Doorways Doorways { get; }
    internal Atlas Atlas { get; }
    internal Edges Edges { get; }
    internal Crossings Crossings { get; }
    internal Locations Locations { get; }
    internal Journeys Journeys { get; }
    internal RoadTravel Travel { get; }
    internal RoadRanges Ranges { get; }
    internal RoadSightings Sightings { get; }
    internal WagonSightings Sighting { get; }
    internal RoadMeetings Meetings { get; }
    internal IReadOnlyList<RangeEvent> RangeEvents => rangeEvents;
    internal Func<RangeWatch, double, Spot, Spot, bool>? RangeMayMeet { get; set; }
    internal Func<RangeEvent, MeetingDecision>? MeetingPolicy { get; set; }
    internal MeetingSetup MeetingSetup => meetingSetup;

    /// <summary>Enables or disables automatic road-meeting detection between the travelling player and the wagon.</summary>
    internal void ConfigureMeetings(MeetingDecisionKind mode, double range = 4, bool enabled = true)
    {
        bool sameRange = Math.Abs(meetingSetup.Range - range) < 1e-9;
        meetingSetup = new MeetingSetup(enabled, mode, range);
        if (!enabled)
        {
            Ranges.Unwatch(WagonMeetingWatch);
            return;
        }
        if (!sameRange) Ranges.Unwatch(WagonMeetingWatch);
        EnsureWagonMeetingWatch();
    }

    private void EnsureWagonMeetingWatch()
    {
        foreach (RangeWatch existing in Ranges.Watches)
            if (existing.Id == WagonMeetingWatch) return;
        RoadSubject player = RoadSubject.Of("player", Travel);
        RoadSubject wagon = RoadSubject.Of("wagon", Journeys, WagonMap.Wagon);
        Ranges.Watch(new RangeWatch(WagonMeetingWatch, player, wagon, meetingSetup.Range, kind: "contact"));
    }
    internal Clock Clock { get; }
    internal PlayTime Play { get; }
    internal Road Road => plan.Road;
    internal TravelSetup TravelSetup => travelSetup;
    internal IReadOnlyList<TravelCost> TravelCostsReported => travelCostsReported;

    /// <summary>Configures travel mode, rain schedule, forecast, and what the traveller knows about the 56 m deck.</summary>
    internal void ConfigureTravel(
        TravelMode? mode = null,
        double? actualRainAt = null,
        double? forecastRainAt = null,
        bool? knowsGateShut = null,
        bool? enabled = null,
        bool clearRain = false,
        bool clearForecast = false)
    {
        TravelSetup before = travelSetup;
        travelSetup = travelSetup with
        {
            Enabled = enabled ?? travelSetup.Enabled,
            Mode = mode ?? travelSetup.Mode,
            ActualRainAt = clearRain ? null : actualRainAt ?? travelSetup.ActualRainAt,
            ForecastRainAt = clearForecast ? null : forecastRainAt ?? travelSetup.ForecastRainAt,
            KnowsGateShut = knowsGateShut ?? travelSetup.KnowsGateShut,
        };
        if (Travel.IsActive && !Travel.IsSteppingDown
            && (travelSetup.Enabled != before.Enabled
                || travelSetup.Mode != before.Mode
                || travelSetup.ActualRainAt != before.ActualRainAt))
        {
            Travel.RefreshCondition();
        }
    }

    /// <summary>Resolves the player's real road position: active trip point while travelling, or nearest road spot on foot.</summary>
    internal OnRoad CurrentRoadOrigin => Travel.CurrentPoint ?? WagonMap.Network.Nearest(PlayerSpot) ?? new OnRoad(plan.Road, 0);

    /// <summary>Read-only route preview from the player's real road position (or explicit <paramref name="from"/>) using what the traveller knows.</summary>
    internal RouteChoices PreviewRoutes(string destination, int maxRoutes = 4, OnRoad? from = null)
    {
        OnRoad start = from ?? CurrentRoadOrigin;
        WagonRoutePolicy policy = new(travelSetup.Mode, travelSetup.KnowsGateShut, travelSetup.ForecastRainAt, Pace);
        return WagonMap.Network.Routes(start, destination, Clock.Now, policy, maxRoutes);
    }

    /// <summary>Sets out on (or reroutes to) one of the previewed route options for <paramref name="destination"/>.</summary>
    internal string? TravelByRoute(string destination, int choice = 0, bool paused = false, bool resume = true, OnRoad? from = null)
    {
        RouteChoices choices = PreviewRoutes(destination, from: from);
        if (!choices.HasRoute) return choices.WhyNot ?? "No permitted route.";
        if (choice < 0 || choice >= choices.Options.Count)
            return $"Only {choices.Options.Count} route choice(s) available.";
        RoutePreview picked = choices.Options[choice];
        if (picked.Legs.Count == 0) return $"You are already at {destination}.";
        travelSetup = travelSetup with { Enabled = true };
        return Travel.IsActive
            ? Travel.Reroute(picked, resume: resume, destination: destination)
            : Travel.SetOut(picked, paused: paused, destination: destination);
    }

    /// <summary>The single authoritative answer to where the player is: from the trip record while travelling, or from the body on foot.</summary>
    internal Spot PlayerSpot => Locations.SpotOf(Player)!.Value;

    /// <summary>Where the player is at a given world-clock moment.</summary>
    internal Spot PlayerAt(double moment) => Locations.SpotOf(Player, moment)!.Value;

    /// <summary>Whether the wagon is within <see cref="Sight"/> of the player's authoritative position, never the abandoned body.</summary>
    internal bool SeesWagon() => Way is Journey one && Near(one.SpotAt(one.At(Clock.Now)).Feet, PlayerSpot.Feet);

    /// <summary>Optional test hook to delay step-down ground loading by this many updates (overrides the scene default when set).</summary>
    internal int? LandingLoadsIn { get; set; }
    internal SmallFight? Fight { get; }
    internal ClerksNote? Note { get; }
    internal Downpour? Rain { get; }
    internal FlourMorning? Flour { get; }

    /// <summary>What time it was when all this was made.</summary>
    internal double StartsAt { get; }
    internal double Pace { get; }
    internal ShutDoors Shut { get; }
    internal WalkGround Walkable { get; }
    internal WalkGrid Grid => grid;
    internal ActorId Player { get; }

    /// <summary>What the player has open, which hears of everything they use.</summary>
    internal Search? Search { get; set; }

    /// <summary>What went wrong with a thing or a part, for whoever works on the road. The player isn't told.</summary>
    internal List<string> Warned { get; } = [];

    /// <summary>Where the wagon is while it isn't here, for whoever looks from afar: on its road, or where it stands since it got there.</summary>
    internal Spot? WagonFarAway => Things.TryGet(WagonMap.Wagon, out Usable _) ? null
        : Way is not Journey one ? Things.WhereIs(WagonMap.Wagon) : one.InPlay ? null : Behind(one, one.At(Clock.Now), Trace);

    /// <summary>The wagon's journey, or null once it is over.</summary>
    internal Journey? Way => Journeys.TryGet(WagonMap.Wagon, out Journey? one) ? one : null;

    /// <summary>The clerk's journey to the depot, while they are on it. Only the causeway has one.</summary>
    internal Journey? Clerk => Journeys.TryGet(CausewayMap.Clerk, out Journey? one) ? one : null;
    internal bool GateShut => gate.Shut;
    internal float GateFar => Leaf.Far;
    private Openable Leaf => Things.TryGet(WagonMap.Gate, out Actor? leaf) ? leaf.Get<Openable>() : throw new InvalidOperationException("There is no gate.");

    /// <summary>How much grain there is on the wagon, wherever that is, and in the store.</summary>
    internal ulong OnTheWagon => Holds(WagonMap.Wagon, plan.Load);
    internal ulong InTheStore => Holds(plan.Into, plan.Load);

    /// <summary>How many of something are in a thing, wherever that is.</summary>
    internal ulong Holds(string thing, ItemDefinition item)
    {
        if (Contents.TryGet(thing, out HoldsThings? its)) return Of(its, item);
        ulong many = 0;
        Contents.Change(thing, (_, far) => many = goods.Count(far, item));
        return many;
    }

    private static ulong Of(HoldsThings its, ItemDefinition item)
    {
        ulong many = 0;
        foreach (Lot lot in its.Lots) if (lot.Item == item.Id) many += lot.Count;
        return many;
    }

    internal long Happened => happenings.Count;
    internal void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);
    internal IReadOnlyList<Happening> Happenings => happenings.Last;

    internal ActorId Of(ActorOrigin who) => Ledger.Know(who);
    /// <summary>What a developer can have drawn over the road.</summary>
    internal IEnumerable<IOverlay> Overlays(IEngineContext engine) =>
    [
        new PeopleOverlay(Roster, NameOf), new BodiesOverlay(Roster, Strikes), new BlowsOverlay(Strikes.Log!, Roster), new ThingsOverlay(Uses, () => Player),
        new DoorsOverlay(closed, () => grid), new GridOverlay(() => grid, Walkable.Barriers), new WaysOverlay(() => [(ways, grid)], engine.Spatial, who => NameOf(new ActorId(who))),
    ];

    /// <summary>Who answers a developer who asks about anybody of the road.</summary>
    internal Inspector Inspector => field ??= new(Roster, Ledger, NameOf, CausewayWords.Hour, () => Player,
        [Journeys, Travel, Meetings, Sightings, new WhatTheyKnow(Sighting.Knowledge, NameOf), .. Note is { } note ? new IExplains[] { new WhatTheyKnow(note.Knowledge, NameOf), note } : [],
            .. Flour is { } flour ? new IExplains[] { new WhatTheyKnow(flour.Knowledge, NameOf), flour, flour.Feelings, flour.Asking.Conversations } : [],
            new Explains(of =>
            {
                if ((of.Actor?.TryGet(out Wound? wound) == true ? wound.Kills : Ledger.KeptOf(of.Who)?.Dies) is double at && Ledger.FateOf(of.Who) == Fate.Alive) of.Add(About.Next, $"they die of their wound at {of.Time(at)}");
                if (Fight?.Now.Counts is double counts && NameOf(of.Who) == CausewayMap.Clerk) of.Add(About.Next, $"they count what is in the store at {of.Time(counts)}");
            })])
    {
        Locations = Locations,
    };

    internal string NameOf(ActorId who) => Ledger.OriginOf(who).Name;
    internal ActorId? Called(string name)
    {
        foreach (ActorId who in Roster.Here) if (NameOf(who) == name) return who;
        return null;
    }

    /// <summary>What the player carries, in words.</summary>
    internal string Carries => Roster.TryGet(Player, out Actor? you) && Contents.PackOf(you) is HoldsThings pack ? WagonGoods.Say(pack.Lots.Select(lot => (lot.Item, lot.Count))) : "nothing";

    /// <summary>What lies in each place of the player's pack, such as "beans 9, , beans 2".</summary>
    internal string? InPlaces => Roster.TryGet(Player, out Actor? you) && Contents.PackOf(you) is HoldsThings pack ? string.Join(", ", pack.Places.Select(there => there is Lot lot ? $"{lot.Item.Value} {lot.Count}" : "")) : null;

    /// <summary>How full the player's pack is.</summary>
    internal string HowFull => Roster.TryGet(Player, out Actor? you) && Contents.PackOf(you) is HoldsThings pack ? $"weighs {pack.Lots.Aggregate(0ul, (sum, lot) => sum + WagonGoods.Weighs(lot.Item) * lot.Count)} of {WagonGoods.Carries}" : "";

    internal WagonSave Save() => new(Ledger.Read(), Things.Read(), Clock.Read(), Journeys.Read(), gate, loads, happenings.Count, [.. happenings.Last], Uses.Owed(Player))
    {
        Fight = Fight?.Now,
        Note = Note?.Now,
        Rain = Rain?.Now,
        Flour = Flour?.Now,
        Travel = Travel.Read(),
        Strikes = Strikes.Save(),
        TravelSetup = travelSetup == new TravelSetup() ? null : travelSetup,
        Ranges = Ranges.Watches.Count > 0 ? Ranges.Read() : null,
        Meeting = Meetings.Read(),
        MeetingSetup = meetingSetup.Enabled ? meetingSetup : null,
        SightingSetup = Sighting.Setup.Enabled ? Sighting.Setup : null,
        Sightings = Sighting.Save(Clock.Now),
        Unseen = unseen.Count > 0 ? [.. unseen] : null,
    };

    /// <summary>What there is of the moment and is in no save: where everyone stands, and what they are at.</summary>
    internal IEnumerable<string> Now()
    {
        foreach (ActorId who in Roster.Here)
        {
            Standing one = Roster.StandingOf(who);
            Roster.TryGet(who, out Actor? actor);
            Doing doing = actor!.Get<Doing>();
            yield return $"{NameOf(who)} {one.Feet} {one.Yaw:R} {one.Fate} {doing.Attack?.Name} {doing.Into:R} {(Uses.TryGetUnderway(who, out Underway at) ? $"{at.Named.Thing} {at.Named.Verb.Name} {at.Into:R}" : "")}";
        }
        foreach (Shot shot in Strikes.Shots.ToArray()) yield return shot.ToString();
    }

    /// <summary>The player crouches or stands up. Upright they are as tall as anyone here.</summary>
    internal void Reshape(BodySize player) => Roster.Reshape(Player, new Body(player.Height < Person.Height ? player : Person));

    /// <summary>One step of play. The player's own body has been moved already, and stands here.</summary>
    internal void Step(float seconds, Vector3 playerFeet, Vector3 looking)
    {
        step++;
        stepped = seconds;
        Roster.Walk(Player, playerFeet, Facing.Yaw(looking));
        Follow(playerFeet);
        if (WaitsForGround) return;
        LooksAlongTheRoad();
        // The wagon rolls first, so that whoever is in its way is known before it is due anywhere.
        Vector3? stood = Things.WhereIs(WagonMap.Wagon)?.Feet;
        Journeys.Step(seconds, Pace);
        Clock.Step(seconds);
        Roster.Step(Clock.Now);
        // Its own cells are closed only while it stands. Whoever goes with it keeps clear of it as it rolls.
        standing.Set(Things.TryGet(WagonMap.Wagon, out Usable wagon) && wagon.Placed.At == stood ? wagon : null, Flour is not null && Things.TryGet(FlourMap.Tree, out Usable tree) ? tree : null);
        WorkTheGate();
        Doorways.Step(seconds);
        Things.Step(seconds);
        grid.Update();
        if (Way is { InPlay: true } one)
        {
            March(one, seconds);
            // What lay in its way while nobody was near has been taken away.
            if (one.Held is { Kind: Halt.InTheWay, Stays: true } held && !StaysInTheWay(one, held.By)) Journeys.TryAgain(held.By);
        }
        Attacks(seconds, looking);
        Uses.Step(seconds);
        Contents.Step();
        Flour?.Asking.Step();
        TellWhatKeepsIt();
    }

    /// <summary>
    /// Lies down for so many seconds of play, which pass at once. Whoever has been knocked down is found and carried to the depot,
    /// and gets up there days later.
    /// </summary>
    internal void Rest(double seconds)
    {
        bool down = Ledger.FateOf(Player) == Fate.Down;
        long before = Happened;
        LooksAlongTheRoad();
        Journeys.BackToTheRoad();
        Clock.Begin(down ? LiesHurt : Sleep, down ? SmallFight.Lies : seconds * Pace);
        if (Clock.Pass() != Passing.Over) Clock.Passage?.GiveUp();
        Roster.Step(Clock.Now);
        if (down)
        {
            missed = (before + 1, Happened);
            CarryTo(CausewayMap.Depot);
            Harm.Heal(Player, AtBest, "rest");
        }
        TellWhatKeepsIt();
    }

    /// <summary>
    /// Rests for so many hours, unless there is something to be said about that first (<see cref="FlourMorning.WarnsOf"/>).
    /// </summary>
    internal void RestHours(double hours)
    {
        double takes = hours * 3600;
        if (Flour!.WarnsOf(Clock.Now + takes) is string warns)
        {
            Tell("warned", why: warns);
            return;
        }
        Rest(takes / Pace);
        Tell("rested");
    }

    /// <summary>Has the time pass until an hour comes next, as if the player had rested until then. </summary>
    internal HourCame PassTo(double hour)
    {
        const double ADay = 24 * 3600;
        if (Ledger.FateOf(Player) != Fate.Alive) return HourCame.Refused("You are down.");
        double until = Clock.Now + ((hour * 3600 - Clock.Now) % ADay + ADay) % ADay;
        LooksAlongTheRoad();
        Journeys.BackToTheRoad();
        // Whatever breaks the rest off happens, and it goes on after that.
        while (until - Clock.Now > 1e-3 && Ledger.FateOf(Player) == Fate.Alive)
        {
            double before = Clock.Now;
            Clock.Begin(Sleep, until - Clock.Now);
            if (Clock.Pass() != Passing.Over) Clock.Passage?.GiveUp();
            if (Clock.Now <= before) break;
        }
        Roster.Step(Clock.Now);
        TellWhatKeepsIt();
        return until - Clock.Now > 1e-3 ? HourCame.BrokenOff($"{(Ledger.FateOf(Player) == Fate.Alive ? "Something keeps you from it." : "You are down.")} It is {CausewayWords.Hour(Clock.Now)} now.") : HourCame.Done;
    }

    /// <summary>Moves the player's body, which the game doesn't do itself.</summary>
    internal Action<Vector3, float>? MovesPlayer { get; set; }

    private void CarryTo(in Spot to)
    {
        Roster.Walk(Player, to.Feet, to.Yaw);
        MovesPlayer?.Invoke(to.Feet, to.Yaw);
        Follow(to.Feet);
        Journeys.Step(0);
        Roster.Step(Clock.Now);
    }

    /// <summary>Whether something happened while the player lay hurt, so that nobody tells them of it. They have to find what came of it.</summary>
    internal bool Missed(Happening one) => one.Number >= missed.From && one.Number <= missed.To;

    /// <summary>Whether something happened out of the player's sight on plain wagon, so ordinary player logs do not leak it.</summary>
    internal bool Unseen(Happening one) => unseen.Contains(one.Number);
    internal void Hide(Happening one) => unseen.Add(one.Number);

    /// <summary>Whether the player is so near a point that there is ground about it.</summary>
    internal bool IsNear(Vector3 at) => Near(at, PlayerSpot.Feet);

    /// <summary>Whether the player is near enough to notice something there without looking.</summary>
    internal bool Notices(Vector3 at) => Vector3.Distance(at, PlayerSpot.Feet) <= 18;

    /// <summary>On the flour road one talks to people, and that goes over a counter and over a tree.</summary>
    float IUseRules.Reach(ActorId who, Actor actor) => Flour is null ? 1.5f : 2.5f;

    /// <summary>Where the wagon is, on its road or standing somewhere.</summary>
    internal Spot? WagonStands => Way is Journey one ? Behind(one, one.At(Clock.Now), Trace) : Things.WhereIs(WagonMap.Wagon);

    /// <summary>The wagon stands at the beginning of its road from now on, loaded again. Nobody leads it.</summary>
    internal void BringTheWagonHome()
    {
        Things.Move(WagonMap.Wagon, WagonBegins);
        ulong has = Holds(WagonMap.Wagon, plan.Load);
        if (has < WagonGoods.Room) Contents.Change(WagonMap.Wagon, (edit, its) => edit.Add(its, plan.Load.Id, WagonGoods.Room - has, WhenFull.RefuseAll));
        SeeToTheWagon(stands: true);
    }

    // Ground that comes and goes.

    /// <summary>The ground about the player goes with them. Whoever stands where there is none any more has gone, and whoever stands where it has come is there.</summary>
    private void Follow(Vector3 feet)
    {
        if (Flat(feet - loads).LengthSquared() < Hop * Hop || Loading && Near(feet, loads)) return;
        (loads, loaded) = (feet, 0);
        if (takes == 0) centre = feet;
        foreach (ActorId who in Roster.Here.ToArray())
            // Whoever leads a journey goes with it.
            if (who != Player && !Leads(who) && GroundAt(Roster.Where(who)!.Value) != Ground.Ready) Roster.Leave(who);
        See();
    }

    /// <summary>Goes on loading, at every update and also while the world is held. Whatever stands on the ground is there as soon as that is.</summary>
    internal void Meanwhile()
    {
        Travel.ContinueLanding();
        Crossings.Step();
        if (Travel.IsActive) return;
        if (!Loading || ++loaded < takes) return;
        centre = loads;
        See();
    }

    private bool Loading => centre != loads;

    /// <summary>Whether the ground beneath the player isn't there yet. The world waits for that, and for no other ground.</summary>
    internal bool WaitsForGround => !Travel.IsActive && !Near(Roster.StandingOf(Player).Feet, centre);

    /// <summary>Has everyone come who is only standing or lying somewhere, and the wagon, where there is ground now.</summary>
    private void See()
    {
        Roster.Belong(WagonMap.Place, []);
        SeeToTheWagon(Way?.InPlay != false);
        Flour?.SeeToThings();
        if (Fight is null) return;
        ComesWithItsGround(plan.Into, WagonMap.Bin, GiveStore);
        Fight.SeeToThings();
        Note?.SeeToThings();
    }

    private bool Leads(ActorId who)
    {
        foreach (Journey one in Journeys.All) if (one.People[0] == who) return true;
        return false;
    }

    public Ground GroundAt(in Spot spot)
    {
        if (Travel.IsActive)
        {
            if (landing is not { } to || !Near(spot.Feet, to.At)) return Ground.Elsewhere;
            return to.Ready ? Ground.Ready : Ground.Loading;
        }
        return !Near(spot.Feet, loads) ? Ground.Elsewhere : Near(spot.Feet, centre) ? Ground.Ready : Ground.Loading;
    }
    private static bool Near(Vector3 at, Vector3 centre) => Flat(at - centre).LengthSquared() < Sight * Sight;
    public Spot? Directed(ActorId who, string director, double moment) => Journeys.Where(who, moment);

    public Spot? Room(ActorId who, in Spot near, BodySize body)
    {
        // Whoever is here is where they are.
        if (who == Player || Roster.PresenceOf(who) != Presence.Away) return near;
        if (Clerk?.People[0] == who) return IsTaken(who, near.Feet, body.Radius) || !IsOpen && IsBeingLetThrough(Clerk, near.Feet) ? null : near with { Feet = OnTheFloor(near.Feet) };
        // Whoever else is on a way of their own is where that has them.
        if (Leads(who) && Way?.People[0] != who) return IsTaken(who, near.Feet, body.Radius) ? null : near with { Feet = OnTheFloor(near.Feet) };
        if (Way is Journey one && Place(one, who) is >= 0 and int place)
        {
            double along = one.At(Roster.Now);
            // The driver leads the wagon, and there has to be room for both, just where they are.
            if (place == 0)
            {
                Spot stand = near with { Feet = OnTheFloor(near.Feet) };
                return Walkable.Fits(body, stand.Feet) && InTheWay(one, along) is null && !IsInTheShutGate(one, along) && GroundAt(Behind(one, along, Trace)) == Ground.Ready ? stand : null;
            }
            Spot march = Behind(one, along, FirstGuard + (place - 1) * NextGuard);
            return RoomAbout(who, march, body, rings: 1, wide: .5f);
        }
        return RoomAbout(who, near, body, rings: 4, wide: .7f);
    }

    /// <summary>Whether the gate has closed before somebody noticed that the last of them isn't through yet. They are seen once they are.</summary>
    private bool IsInTheShutGate(Journey one, double along) => one.Passed > gateway && !IsOpen
        && Behind(one, along, one.People.Count > 1 ? FirstGuard + (one.People.Count - 2) * NextGuard : Trace + WagonMap.CartSize.Z / 2).Feet.X < WagonMap.GateX + .5f;

    private bool IsOpen => Leaf.State is Opened.Open or Opened.Opening;

    /// <summary>
    /// Whether the clerk may pass the gate already and isn't past it yet. They are asked for a little before the leaf, so where they
    /// are alone doesn't say it, and their way comes back to this side of the gate further on.
    /// </summary>
    private static bool IsBeingLetThrough(Journey clerk, Vector3 at) => clerk.Passed > 0 && at.X > WagonMap.GateX - .5f && at.Z < -24;

    private static int Place(Journey one, ActorId who)
    {
        for (int i = 0; i < one.People.Count; i++) if (one.People[i] == who) return i;
        return -1;
    }

    private Spot? RoomAbout(ActorId who, in Spot near, BodySize body, int rings, float wide)
    {
        for (int ring = 0; ring <= rings; ring++)
            for (int turn = 0; turn < Math.Max(1, ring * 6); turn++)
            {
                Spot at = near with { Feet = OnTheFloor(near.Feet + Facing.Forward(turn * MathF.Tau / Math.Max(1, ring * 6)) * (ring * wide)) };
                if (GroundAt(at) == Ground.Ready && Walkable.Fits(body, at.Feet) && IsFree(who, at.Feet, body.Radius)) return at;
            }
        return null;
    }

    /// <summary>Whether neither the wagon nor anybody else is where somebody would stand. The walls don't count here.</summary>
    internal bool IsFree(ActorId who, Vector3 at, float radius) =>
        !(Things.TryGet(WagonMap.Wagon, out Usable wagon) && Slab.Of(wagon.Placed).Meets(Slab.Of(at, radius, 0))) && !IsTaken(who, at, radius);

    /// <summary>Whether somebody else stands so near a point that nobody has room there.</summary>
    private bool IsTaken(ActorId who, Vector3 at, float radius)
    {
        Roster.Near(WagonMap.Place, at, 2, about);
        foreach (ref readonly Standing one in about.All)
            if (one.Who != who && one.Fate == Fate.Alive && Flat(one.Feet - at).Length() < radius + one.Body.Radius) return true;
        return false;
    }

    private static Vector3 Flat(Vector3 way) => way with { Y = 0 };

    /// <summary>The same point on the floor that is really there by its height, to the millimetre, so that it is the same again after a load.</summary>
    internal Vector3 OnTheFloor(Vector3 feet) => feet with { Y = MathF.Round(Walkable.FloorUnder(feet, .5f, 1) ?? feet.Y, 3) };

    /// <summary>Whoever died on the way without anybody near lies where the road's line had them, and that is under the floor.</summary>
    void IRosterRules.Came(ActorId who, Actor actor)
    {
        if (Ledger.FateOf(who) == Fate.Dead && Roster.StandingOf(who) is var lies) Roster.Walk(who, OnTheFloor(lies.Feet), lies.Yaw);
    }

    // The wagon.

    /// <summary>Where something is that is drawn along so far behind the driver, when they have come this far.</summary>
    internal static Spot Behind(Journey one, double along, float far)
    {
        Spot driver = one.SpotAt(along);
        Vector3 way = Flat(driver.Feet - one.SpotAt(along - far).Feet);
        way = way.LengthSquared() < .0001f ? Facing.Forward(driver.Yaw) : Vector3.Normalize(way);
        return new Spot(driver.Place, driver.Feet - way * far, Facing.Yaw(way));
    }

    /// <summary>Puts the driver and the wagon where they are when they have come this far.</summary>
    private void Put(Journey one, double along)
    {
        Spot driver = one.SpotAt(along);
        Roster.Walk(one.People[0], OnTheFloor(driver.Feet), driver.Yaw);
        PutWagon(one, along, stands: true);
    }

    /// <summary>The journey is over with the wagon here. If nobody has seen that, it stands there from now on with everyone who goes along, for whoever is near or comes later.</summary>
    private void Stands(Journey one, double along)
    {
        if (one.InPlay) return;
        PutWagon(one, along, stands: true);
        See();
    }

    private void PutWagon(Journey one, double along, bool stands)
    {
        Spot at = Behind(one, along, Trace);
        Things.Move(WagonMap.Wagon, at with { Feet = OnTheFloor(at.Feet) });
        SeeToTheWagon(stands);
    }

    /// <summary>Has the wagon there where its ground is, unless it is only on its road.</summary>
    private void SeeToTheWagon(bool stands)
    {
        bool here = Things.TryGet(WagonMap.Wagon, out Usable _), ready = stands && GroundAt(Things.WhereIs(WagonMap.Wagon) ?? WagonBegins) == Ground.Ready;
        if (ready && !here) AddWagon();
        else if (here && !ready) Things.Leave(WagonMap.Wagon);
    }

    void IJourneyRules.Came(Journey journey)
    {
        if (IsTheWagon(journey)) PutWagon(journey, journey.Body, stands: true);
    }

    void IJourneyRules.Went(Journey journey)
    {
        if (IsTheWagon(journey)) SeeToTheWagon(stands: false);
    }

    private static bool IsTheWagon(Journey one) => one.Name == WagonMap.Wagon;

    public Rolled Roll(Journey journey, double from, double to)
    {
        if (Downpour.IsCart(journey.Name) && Beneath(Behind(journey, to, Trace)) is string under) return Rolled.StoppedBy(under, from);
        if (!IsTheWagon(journey)) return Walk(journey, from, to);
        if (InTheWay(journey, to) is not string stops)
        {
            Put(journey, to);
            return Rolled.There;
        }
        if (InTheWay(journey, from) is string already) return Rolled.StoppedBy(already, from);
        // It rolls up to it, and no further.
        (double clear, double met) = (from, to);
        while (met - clear > Hair)
        {
            double half = (clear + met) / 2;
            if (InTheWay(journey, half) is string its) (met, stops) = (half, its);
            else clear = half;
        }
        Put(journey, clear);
        return Rolled.StoppedBy(stops, clear);
    }

    /// <summary>Somebody on a way of their own is stopped by the player in the way and by nothing else. They go round them where there is room, and ask them to move where there is none.</summary>
    private Rolled Walk(Journey walks, double from, double to)
    {
        ActorId who = walks.People[0];
        Spot next = walks.SpotAt(to);
        Standing you = Roster.StandingOf(Player);
        // A cart has no way round anybody.
        if (Downpour.IsCart(walks.Name))
        {
            float now = Vector3.Distance(Flat(next.Feet), Flat(you.Feet));
            if (now < you.Body.Radius * 2 && now < Vector3.Distance(Flat(walks.SpotAt(from).Feet), Flat(you.Feet))) return Rolled.StoppedBy(NameOf(Player), from);
            Roster.Walk(who, OnTheFloor(next.Feet), next.Yaw);
            return Rolled.There;
        }
        GoingRound round = Round(walks);
        Vector3 feet = Roster.StandingOf(who).Feet;
        Past past = round.Step(ref feet, next, you.Feet, you.Body.Radius + Person.Radius, (float)(to - from), stepped, who, hasRoom ??= (one, at) => Walkable.Fits(Person, OnTheFloor(at)) && IsFree(one, at, Person.Radius));
        if (past == Past.Goes)
        {
            Roster.Walk(who, OnTheFloor(feet), next.Yaw);
            return Rolled.There;
        }
        if (past == Past.Asks)
        {
            Tell("asks to pass", NameOf(who));
            Flour?.IsHeldUp(walks, Roster.Now);
        }
        return Rolled.StoppedBy(NameOf(Player), from);
    }

    // Whoever goes round the player just now, or waits for them to move. A save has none of it: whoever comes back begins on their line.
    private readonly List<(Journey Walks, GoingRound Round)> goingRound = [];
    private double stepped;
    private Func<ActorId, Vector3, bool>? hasRoom;

    private GoingRound Round(Journey walks)
    {
        foreach ((Journey one, GoingRound its) in goingRound) if (one == walks) return its;
        goingRound.RemoveAll(one => !Journeys.All.Contains(one.Walks));
        goingRound.Add((walks, new()));
        return goingRound[^1].Round;
    }

    /// <summary>Whether somebody on their way stands there only because the player is in it.</summary>
    internal bool WaitsForYou(Journey walks) => walks.InPlay && Round(walks).IsHeld;

    /// <summary>What there is where the driver would walk, or the player where the wagon would roll, if they had come this far. Never the wagon's own people, and never the dead.</summary>
    private string? InTheWay(Journey one, double along)
    {
        Spot now = one.SpotAt(along);
        return Before(one, now.Feet, now.Yaw) ?? Beneath(Behind(one, along, Trace));
    }

    private string? Before(Journey one, Vector3 feet, float yaw)
    {
        Slab way = WayAhead(feet, yaw);
        Roster.Near(WagonMap.Place, feet, 3, about);
        foreach (ref readonly Standing other in about.All)
            // The clerk has a way of their own beside this one. While travelling, the player's abandoned body is not at the meeting.
            if (other.Fate == Fate.Alive && !(Travel.IsActive && other.Who == Player) && Place(one, other.Who) < 0 && NameOf(other.Who) != CausewayMap.Clerk && way.Meets(Slab.Of(other.Feet, other.Body.Radius, 0))) return NameOf(other.Who);
        if (Travel.IsActive && landingPlayerSpot is Spot landingSpot && Ledger.FateOf(Player) == Fate.Alive && way.Meets(Slab.Of(landingSpot.Feet, Person.Radius, 0)))
            return NameOf(Player);
        foreach (string lies in Things.Lying)
            if (Things.TryGet(lies, out Usable thing) && way.Meets(Slab.Of(thing.Placed))) return lies;
        return null;
    }

    // What lay where when somebody last looked along the road.
    private int laid;
    private Journey? looked;

    /// <summary>
    /// Whatever lies across the road before the wagon stops it there, though nobody sees it come. It goes along the road only when something
    /// was laid down, moved or taken away since, or another wagon is on it.
    /// </summary>
    internal void LooksAlongTheRoad()
    {
        HashCode lies = new();
        for (int i = 0; i < Things.Lying.Count; i++)
            if (Things.WhereIs(Things.Lying[i]) is Spot at) lies.Add((at.Feet.X, at.Feet.Z, at.Yaw));
        int now = lies.ToHashCode();
        if (now == laid && looked == Way) return;
        (laid, looked) = (now, Way);
        if (Way is not Journey wagon) return;
        (string What, double Metres)? first = FirstAcross(wagon);
        if (wagon.Across is { } was && was.What != first?.What) Journeys.TryAgain(was.What);
        if (first is { } its && Journeys.All.Contains(wagon)) Journeys.LiesAcross(wagon, its.What, its.Metres);
    }

    /// <summary>
    /// What lies first across its road from where it is, and how far it gets. The points at which it looks go by the road alone, and by each side of
    /// a bend in turn, so that it comes out the same wherever the wagon is when somebody looks.
    /// </summary>
    private (string What, double Metres)? FirstAcross(Journey one)
    {
        const double apart = .05, beforeTheBend = 1e-4;
        if (Things.Lying.Count == 0) return null;
        double from = one.At(Clock.Now), begins = 0, last = 0;
        if (Across(one.SpotAt(from)) is string here) return (here, from);
        for (int i = 1; i < one.Road.Points.Count; i++)
        {
            double ends = begins + Vector3.Distance(Flat(one.Road.Points[i - 1]), Flat(one.Road.Points[i])), upTo = ends - beforeTheBend;
            for (long k = Math.Max(0, (long)((from - begins) / apart)); begins + k * apart < upTo + apart; k++)
            {
                double at = Math.Min(begins + k * apart, upTo);
                if (at > from && Across(one.SpotAt(at)) is string lies)
                {
                    // It rolls up to it, and no further.
                    (double clear, double met) = (last, at);
                    while (met - clear > Hair)
                    {
                        double half = (clear + met) / 2;
                        if (Across(one.SpotAt(half)) is string its) (met, lies) = (half, its);
                        else clear = half;
                    }
                    return (lies, Math.Max(from, clear));
                }
                last = at;
            }
            begins = ends;
        }
        return null;
    }

    private string? Across(in Spot driver)
    {
        Slab way = WayAhead(driver.Feet, driver.Yaw);
        for (int i = 0; i < Things.Lying.Count; i++)
        {
            string id = Things.Lying[i];
            if (Things.WhereIs(id) is not Spot at || Vector3.DistanceSquared(at.Feet with { Y = 0 }, driver.Feet with { Y = 0 }) > 36) continue;
            Vector3 size = id.StartsWith(WagonMap.Log, StringComparison.Ordinal) ? WagonMap.LogSize : WagonMap.SackSize;
            if (way.Meets(new Slab(at.Feet, at.Yaw, size.X / 2, size.Z / 2))) return id;
        }
        return null;
    }

    private static Slab WayAhead(Vector3 feet, float yaw) => new(feet + Facing.Forward(yaw) * ((Ahead - Heels) / 2), yaw, WagonMap.CartSize.X / 2, (Ahead + Heels) / 2);

    private string? Beneath(in Spot wagon)
    {
        if (Travel.IsActive)
        {
            if (landingPlayerSpot is not Spot landingSpot) return null;
            return new Slab(wagon.Feet, wagon.Yaw, WagonMap.CartSize.X / 2 - Brushes, WagonMap.CartSize.Z / 2 - Brushes).Meets(Slab.Of(landingSpot.Feet, Person.Radius, 0)) ? NameOf(Player) : null;
        }
        Standing player = Roster.StandingOf(Player);
        return new Slab(wagon.Feet, wagon.Yaw, WagonMap.CartSize.X / 2 - Brushes, WagonMap.CartSize.Z / 2 - Brushes).Meets(Slab.Of(player.Feet, player.Body.Radius, 0)) ? NameOf(Player) : null;
    }

    public bool MayPass(Journey journey, Gate gate, double moment)
    {
        if (gate.Name == FlourMap.Tree)
        {
            if (Flour!.TreeLies) Flour.Stops(moment);
            return !Flour.TreeLies;
        }
        if (gate.Name != DownpourMap.Fork) return gate.Name == CausewayMap.Checkpoint ? Fight!.MayPassCheckpoint : !this.gate.Shut;
        Rain!.Passes(journey, moment);
        return true;
    }

    /// <summary>A log does, until somebody takes it away. Whoever stood there doesn't.</summary>
    public bool StaysInTheWay(Journey journey, string what) => Things.Lying.Contains(what);

    /// <summary>Straight back, or not at all.</summary>
    public IReadOnlyList<Vector3>? WayBack(Journey journey, Vector3 from, Vector3 to) => Walkable.Barriers.Stops(Reaching.Body, Waist(from), Waist(to)) ? null : [];
    private static Vector3 Waist(Vector3 feet) => feet with { Y = .8f };

    public Takeover? TakesOver(Journey journey, double moment)
    {
        if (!IsTheWagon(journey)) return null;
        Tell("reins", NameOf(journey.People[0]), at: moment);
        return new Takeover(journey.People[0], HandsOver * Pace);
    }

    /// <summary>Whatever grain fits goes into the store, and the rest stays on the wagon.</summary>
    public void Arrived(Journey journey, double moment)
    {
        if (journey.Name == CausewayMap.Clerk)
        {
            Fight!.Arrived(moment);
            return;
        }
        if (!IsTheWagon(journey))
        {
            if (Flour?.Arrived(journey, moment) == true) return;
            Rain?.Arrived(journey, moment);
            return;
        }
        Stands(journey, journey.Road.Length);
        ulong has = 0, went = 0;
        Contents.Change(WagonMap.Wagon, (_, its) => has = goods.Count(its, plan.Load));
        if (has > 0) Contents.Change(plan.Into, (edit, its) => went = edit.Add(its, plan.Load.Id, has, WhenFull.MoveWhatFits).Added);
        if (went > 0) Contents.Change(WagonMap.Wagon, (edit, its) => edit.Use(its, plan.Load.Id, went));
        Happening arrived = Tell("arrived", WagonMap.Wagon, much: went, of: has, at: moment);
        if (Fight is null && Sighting.Setup.Enabled && !Sighting.CanPlayerSee(journey.SpotAt(journey.Road.Length), moment))
            unseen.Add(arrived.Number);
        if (Flour is not null && !Notices(journey.SpotAt(journey.Road.Length).Feet)) Hide(arrived);
        Flour?.Delivered(moment);
        Note?.Delivered(arrived);
    }

    public void Ended(Journey journey, in Spot stands, double moment)
    {
        // The clerk's note stays with whoever carried it.
        if (!IsTheWagon(journey))
        {
            if (Flour?.Ended(journey) == true) return;
            Rain?.Ended(journey, stands);
            return;
        }
        Stands(journey, journey.At(moment));
        Happening ended = Tell("ended", WagonMap.Wagon, at: moment);
        if (Flour is not null) Hide(ended);
        if (Fight is null && Sighting.Setup.Enabled && !Sighting.CanPlayerSee(stands, moment))
            unseen.Add(ended.Number);
    }

    /// <summary>Whoever goes along keeps their place behind the wagon, and whoever takes the reins walks up to where those are.</summary>
    private void March(Journey one, float seconds)
    {
        for (int i = 0; i < one.People.Count; i++)
        {
            ActorId who = one.People[i];
            if (Roster.PresenceOf(who) != Presence.Awake) continue;
            Spot to = i == 0 ? one.SpotAt(one.Body) : Behind(one, one.Body, FirstGuard + (i - 1) * NextGuard);
            Walker walker = Roster.WalkerOf(who);
            Vector3 off = Flat(to.Feet - walker.Feet);
            float far = off.Length(), stride = Runs * seconds;
            if (far < .001f) continue;
            if (far < .3f)
            {
                Vector3 next = walker.Feet + off * MathF.Min(1, stride / far);
                if (!IsTaken(who, next, Person.Radius)) Roster.Walk(who, OnTheFloor(next), to.Yaw);
                continue;
            }
            Roster.Near(WagonMap.Place, walker.Feet, 3, about);
            WalkStep takes = ways.Step(walker, new WalkRequest(OnTheFloor(to.Feet), stride, seconds, Grids, 8192, step));
            if (takes.Kind is not (WalkKind.Straight or WalkKind.Stay)) Roster.Walk(who, takes.Feet, takes.Yaw);
        }
    }

    /// <summary>Off the way it goes, to the side on which whoever shoves it doesn't stand. Nobody helps it along.</summary>
    private string? Shove(Vector3 from)
    {
        if (Way is not { InPlay: true } one) return "Nobody leads it.";
        Spot wagon = Behind(one, one.Body, Trace);
        Vector3 aside = Facing.Forward(wagon.Yaw + MathF.PI / 2);
        return Push(aside * (Vector3.Dot(wagon.Feet - from, aside) < 0 ? -2 : 2)) ? null : "It won't budge.";
    }

    /// <summary>
    /// Pushes the wagon this far with whoever leads it, or as far as there is room, and they have to come back to the road by
    /// themselves. False when there is no room at all.
    /// </summary>
    internal bool Push(Vector3 by)
    {
        if (Way is not { InPlay: true } one) return false;
        Vector3 from = one.SpotAt(one.Body).Feet, way = Vector3.Normalize(Flat(by));
        float room = Walkable.Barriers.Clear(Reaching.Body, Waist(from), Waist(from + way * (by.Length() + Person.Radius))) - Person.Radius;
        for (float far = MathF.Min(by.Length(), room); far >= .5f; far -= .25f)
        {
            Vector3 to = from + way * far;
            // It is turned to where it goes from there, and has to stand clear behind the driver.
            double least = one.Passed == 0 ? 0 : one.Road.Gates[one.Passed - 1].Metres, most = one.Passed == one.Road.Gates.Count ? one.Road.Length : one.Road.Gates[one.Passed].Metres;
            Spot back = one.Road.At(one.Road.Nearest(to, one.At(Roster.Now), least, most));
            Vector3 goes = Flat(back.Feet - to), wagon = to - (goes.LengthSquared() < .0001f ? Facing.Forward(back.Yaw) : Vector3.Normalize(goes)) * Trace;
            if (!Walkable.Fits(new BodySize(WagonMap.CartSize.X / 2, WagonMap.CartSize.Y), OnTheFloor(wagon)) || Walkable.Barriers.Stops(Reaching.Body, Waist(to), Waist(wagon))) continue;
            Journeys.Pushed(one, to);
            Put(one, one.Body);
            return true;
        }
        return false;
    }

    private void TellWhatKeepsIt()
    {
        string? keeps = Way?.Held?.By;
        if (keeps == told) return;
        told = keeps;
        Happening? tells = keeps is not null ? Tell("stops", WagonMap.Wagon, keeps) : Way is not null ? Tell("goes on", WagonMap.Wagon) : null;
        if (Flour is not null && tells is not null && WagonStands is Spot stands && !Notices(stands.Feet)) Hide(tells);
    }

    // The gate.

    internal void SetGate(bool shut, bool byHand = false)
    {
        if (gate.Shut == shut) return;
        gate = gate with { Shut = shut };
        Ranges.Refresh();
        if (!byHand) Tell(shut ? "shuts" : "opens", WagonMap.Gate);
        if (shut) return;
        Note?.Opens(Roster.Now);
        Journeys.TryAgain(WagonMap.Gate);
        Travel.TryAgain(WagonMap.Gate);
    }

    // Player road travel and step-down crossings.

    private bool InShutGate(Vector3 feet) => gate.Shut && MathF.Abs(feet.X - WagonMap.GateX) < .5f && MathF.Abs(feet.Z + 28) < 1.5f;

    /// <summary>Whether a player meeting landing spot stands clear of the coming wagon's driver and cart footprints.</summary>
    private bool ClearOfComingWagon(Vector3 feet, float radius)
    {
        if (Way is not { InPlay: false } one) return true;
        double along = one.At(Clock.Now);
        Spot driver = one.SpotAt(along);
        Slab driverSlab = new(driver.Feet + Facing.Forward(driver.Yaw) * ((Ahead - Heels) / 2), driver.Yaw, WagonMap.CartSize.X / 2, (Ahead + Heels) / 2);
        Spot cart = Behind(one, along, Trace);
        Slab cartSlab = new(cart.Feet, cart.Yaw, WagonMap.CartSize.X / 2, WagonMap.CartSize.Z / 2);
        Slab person = Slab.Of(feet, radius, 0);
        return !driverSlab.Meets(person) && !cartSlab.Meets(person);
    }

    /// <summary>Whether any committed blow or shot in play prevents leaving onto the map.</summary>
    internal string? ThreatUnderWay()
    {
        if (Fight?.Now.BlowFalls is not null) return "A blow is about to fall.";
        if (Strikes.Shots.Length > 0) return "An arrow is in the air.";
        if (asked is not null) return "You are still at your last attack.";
        foreach (ActorId who in Roster.Awake)
        {
            if (!Roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) continue;
            if (who == Player && doing.IsActing) return "You are still at your last attack.";
            if (who != Player && (IsThreatHand(doing.Of(RustyWorlds.Actors.Hands.Right)) || IsThreatHand(doing.Of(RustyWorlds.Actors.Hands.Left)) || IsThreatHand(doing.Of(RustyWorlds.Actors.Hands.None))))
                return "A blow is under way.";
        }
        return null;

        bool IsThreatHand(in HandState hand) =>
            hand.Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike
            && (hand.At is null || hand.At == Player);
    }

    string? ITravelRules.RefusesToGo(bool settingOut) => settingOut ? ThreatUnderWay() : Meetings.WhyNotGo;

    bool ITravelRules.MayPass(RoadCourse course, Gate gate, double moment) => !this.gate.Shut;

    void ITravelRules.LeftScene(RoadCourse course)
    {
        foreach (ActorId who in Roster.Here.ToArray())
            if (who != Player) Roster.Leave(who);
        Roster.Step(Roster.Now);
        Things.Leave(WagonMap.Wagon);
        Tell("travel-set-out", course.Road.Name, why: course.Direction == RoadDirection.Forward ? "forward" : "back", much: Math.Round(course.Metres, 3));
    }

    void ITravelRules.Blocked(RoadCourse course, Gate gate, double moment)
    {
        if (gate.Name == WagonMap.Gate) travelSetup = travelSetup with { KnowsGateShut = true };
        Tell("travel-blocked", gate.Name, at: moment);
    }

    void ITravelRules.Arrived(RoadCourse course, double moment) => Tell("travel-arrived", course.Road.Name, much: course.Destination, at: moment);

    TravelCondition? ITravelRules.ActualConditionAt(Road road, RoadDirection direction, double along, double moment) =>
        travelSetup.Enabled ? WagonTravel.Condition(travelSetup.Mode, travelSetup.ActualRainAt, Pace, moment) : null;

    void ITravelRules.ChangedLeg(RouteLeg completed, RouteLeg next, double moment) =>
        Tell("travel-leg", next.Road.Name, why: completed.ViaJunction, at: moment);

    void ITravelRules.ConditionChanged(RoadCourse course, TravelCondition condition, double moment) =>
        Tell("travel-condition", course.Road.Name, why: condition.Note, at: moment);

    void ITravelRules.CostsIncurred(IReadOnlyList<TravelCost> added, double moment)
    {
        for (int i = 0; i < added.Count; i++)
        {
            TravelCost item = added[i];
            int idx = travelCostsReported.FindIndex(one => string.Equals(one.Kind, item.Kind, StringComparison.Ordinal));
            if (idx >= 0) travelCostsReported[idx] = new TravelCost(item.Kind, travelCostsReported[idx].Amount + item.Amount);
            else travelCostsReported.Add(item);
        }
    }

    void ITravelRules.SteppedDown(in Spot landed)
    {
        Things.ComeAll();
        See();
        Journeys.Step(0);
        Roster.Step(Clock.Now);
        WorkTheGate();
        Doorways.Step(1);
        MovesPlayer?.Invoke(landed.Feet, landed.Yaw);
        Tell("travel-stepped-down", WagonMap.Place, at: Clock.Now);
    }

    void ITravelRules.LandingFailed(in TripEnd end) => Tell("travel-landing-failed", WagonMap.Place, why: end.Why ?? end.How.ToString(), at: Clock.Now);

    bool IRangeRules.MayMeet(RangeWatch watch, double moment, in Spot first, in Spot second) =>
        RangeMayMeet is null || RangeMayMeet(watch, moment, first, second);

    void IRangeRules.Entered(RangeEvent entered)
    {
        rangeEvents.Add(entered);
        Sightings.RangeEntered(entered);
        Meetings.ContactEntered(entered);
    }

    void IRangeRules.Exited(RangeEvent exited)
    {
        rangeEvents.Add(exited);
        Sightings.RangeExited(exited);
        Meetings.ContactExited(exited);
    }

    MeetingDecision IMeetingRules.OnContact(RangeEvent entered)
    {
        if (MeetingPolicy is not null) return MeetingPolicy(entered);
        if (!meetingSetup.Enabled || meetingSetup.Mode == MeetingDecisionKind.Pass || !string.Equals(entered.Kind, "contact", StringComparison.Ordinal))
            return MeetingDecision.Pass;
        string other = entered.First.Actor == Player ? entered.Second.Id : entered.First.Id;
        return meetingSetup.Mode == MeetingDecisionKind.MeetNow
            ? MeetingDecision.MeetNow($"Ambushed by the {other}!")
            : MeetingDecision.Offer($"You meet the {other} on the road.");
    }

    void IMeetingRules.Offered(MeetingOffer offer) => Tell("meeting-offered", offer.OtherId, why: offer.Why, at: offer.At);
    void IMeetingRules.Passed(MeetingOffer offer) => Tell("meeting-passed", offer.OtherId, at: Clock.Now);
    void IMeetingRules.Met(MeetingOffer offer, in Spot landed) => Tell("meeting-met", offer.OtherId, at: Clock.Now);
    void IMeetingRules.LandingFailed(MeetingOffer offer, in TripEnd end) => Tell("meeting-failed", offer.OtherId, why: end.Why ?? end.How.ToString(), at: Clock.Now);

    string? ICrossingRules.Refuses(Trip trip) => Ledger.FateOf(Player) == Fate.Down ? "You are down." : null;

    IGetsReady ICrossingRules.MakeReady(Trip trip)
    {
        int loadSteps = LandingLoadsIn ?? takes;
        LandingGround one = new() { At = trip.To!.Value.Feet, Ready = loadSteps == 0 };
        landing = one;
        return new LandingReady(this, one, loadSteps);
    }

    Spot? ICrossingRules.Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) =>
        clearSpots.Near(who.Who, near, who.Body, taken);

    ActorId? ICrossingRules.AlsoFits(Trip trip, IReadOnlyList<Arrival> taken)
    {
        landingPlayerSpot = taken[0].At;
        try { return Meetings.AlsoFits(trip); }
        finally { landingPlayerSpot = null; }
    }

    Spot ICrossingRules.Settles(in Traveller who, in Spot found) => clearSpots.OnFloor(found);

    private void PrepareLandingGround() => Things.ComeAll();

    private sealed class LandingReady(WagonGame game, LandingGround one, int loadSteps) : IGetsReady
    {
        private bool prepared;

        public Readiness Look()
        {
            if (game.landing != one) return Readiness.Never("Replaced.");
            if (!one.Ready && ++one.Loaded >= loadSteps) one.Ready = true;
            if (!one.Ready) return Readiness.NotYet;
            if (!prepared)
            {
                prepared = true;
                game.PrepareLandingGround();
            }
            return Readiness.Ready;
        }

        public void Arrived()
        {
            if (game.landing == one) game.landing = null;
            game.centre = game.loads = one.At;
        }

        public void LetGo()
        {
            if (game.landing == one) game.landing = null;
            game.Things.ComeAll();
        }
    }

    /// <summary>
    /// Moves the leaf to where the gate is. Whoever has passed gets through before it shuts behind them, and so does the wagon with
    /// everyone who goes along.
    /// </summary>
    private void WorkTheGate()
    {
        Openable leaf = Leaf;
        if (!gate.Shut)
        {
            if (leaf.State is Opened.Shut or Opened.Shutting) leaf.Open();
        }
        else if (leaf.State is Opened.Open or Opened.Opening && !StillPasses()) leaf.Close();

        bool StillPasses()
        {
            if (Clerk is { InPlay: true } clerk && IsBeingLetThrough(clerk, clerk.SpotAt(clerk.Body).Feet)) return true;
            if (Way is not { InPlay: true } one || one.Passed <= gateway) return false;
            if (Behind(one, one.Body, Trace).Feet.X < WagonMap.GateX + WagonMap.CartSize.Z / 2 + .1f) return true;
            foreach (ActorId who in one.People)
                if (Roster.PresenceOf(who) == Presence.Awake && Roster.StandingOf(who).Feet.X < WagonMap.GateX + .5f) return true;
            return false;
        }
    }

    // People.

    /// <summary>The part that says when somebody dies of what they have.</summary>
    private sealed class Wound
    {
        internal double? Kills { get; set; }
    }

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Kept? kept, string? notes)
    {
        actor.Add(new Body(Person));
        actor.Add(new Side(origin == PlayerOrigin ? "you" : "the road"));
        actor.Add(new Doing());
        actor.Add(new Wound { Kills = kept?.Dies });
        StatsComponent numbers = new();
        Stat full = new(AtBest);
        numbers.AddStat(Full, full);
        numbers.AddTrack(Health, new Track(full));
        if (kept?.Health is double health) numbers.GetTrack(Health).SetCurrent(health);
        actor.Add(numbers);
        if (origin != PlayerOrigin)
        {
            Note?.Give(actor, origin.Name);
            Rain?.Give(actor, origin.Name);
            if (Flour is not null) actor.Give(Flour.Asking.With(origin.Name));
            return;
        }
        HoldsThings pack = new(Contents, goods.Pack(actor.Entity, kept?.Pack ?? InPack), who) { Layout = new PackLayout(WagonGoods.InARow) };
        actor.Give(pack);
        pack.Layout.Restore(pack, kept?.Laid);
    }

    public Kept? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Track health = actor.Get<StatsComponent>().GetTrack(Health);
        HoldsThings? its = Contents.PackOf(actor);
        string? pack = its is null ? null : goods.Write(its.Container);
        Kept now = new(pack == InPack ? null : pack, health.Current < health.MaximumValue ? health.Current : null, actor.Get<Wound>().Kills, its?.Layout?.Write(its));
        return now == new Kept() ? null : now;
    }

    public void Unmake(ActorId who, Actor actor)
    {
        if (Contents.PackOf(actor) is HoldsThings pack) goods.Containers.Retire(pack.Container);
    }

    /// <summary>The player has something with them that takes up room in the store.</summary>
    private const string InPack = "a,beans,11";

    // Harm.

    private double? DiesAt(ActorId who) => Ledger.FateOf(who) == Fate.Alive && Roster.TryGet(who, out Actor? actor) ? actor.Get<Wound>().Kills : null;

    /// <summary>Somebody has a wound now that kills them at that moment, wherever they are by then.</summary>
    internal void Wounds(ActorId who, double at)
    {
        using Visit visit = Roster.Visit(who);
        Wound wound = visit.Actor.Get<Wound>();
        if (!(wound.Kills <= at)) wound.Kills = at;
    }

    private void Die(ActorId who, double at)
    {
        // It was then, though it is looked at only now.
        if (Roster.PresenceOf(who) == Presence.Away) Roster.Reach(who, at);
        Harm.Hurt(who, Blow.Everything(AWound));
    }

    public void CatchUp(ActorId who, Actor actor, in Lapse lapse)
    {
        if (Ledger.FateOf(who) == Fate.Alive && actor.Get<Wound>().Kills is double at && at <= lapse.Now) Die(who, at);
    }

    public TrackId Health { get; } = TrackId.Parse("health");
    public bool Protects(ActorId who, ActorOrigin origin) => origin == PlayerOrigin;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    public void Hurt(ActorId who, Actor actor, in Blow blow, double lost)
    {
        if (blow.By is ActorId by) Tell("hit", NameOf(who), NameOf(by), blow.Cause);
    }

    public void FateChanged(in FateChange change, Actor actor)
    {
        Flour?.HasDied();
        Tell(change.Is switch { Fate.Down => "down", Fate.Alive => "up", _ => "death" }, NameOf(change.Who), change.By is ActorId by ? NameOf(by) : null, change.Cause, at: Ledger.FateSince(change.Who));
    }

    // Fighting, which only the player does.

    /// <summary>Whether the player has asked for an attack or is at one, and whether an arrow of theirs is in the air.</summary>
    internal bool Attacking => asked is not null || Roster.TryGet(Player, out Actor? you) && you.Get<Doing>().Attack is not null;
    internal bool ArrowFlies => Strikes.Shots.Length > 0;

    internal void Attack(string deed, ActorId? at) => asked = (deed, at);

    private void Attacks(float seconds, Vector3 looking)
    {
        if (asked is { } one)
        {
            Strikes.Begin(Player, one.Deed, one.At is ActorId ? null : looking, one.At);
            asked = null;
        }
        Strikes.Step(seconds);
        // The step in which a stroke is over that has met nobody.
        if (Roster.TryGet(Player, out Actor? you) && you.Get<Doing>() is { Attack: { Speed: <= 0 } swing, Into: float into } && into >= swing.WindUp + swing.Lasts && into - seconds < swing.WindUp + swing.Lasts && met is null)
            Tell("miss", by: NameOf(Player), with: swing.Name);
    }

    private static Attack? AttackNamed(string name) => name == Sword.Name ? Sword : name == Bow.Name ? Bow : null;

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        return deed switch { "strike" => Sword, "shoot" => Bow, _ => null };
    }

    public void Began(ActorId who, Actor actor, Attack attack) => met = null;

    /// <summary>Two strokes kill. An arrow stays in, and kills later.</summary>
    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        this.met = met;
        if (attack.Name != Bow.Name) return new Blow(1, attack.Name, who);
        Wounds(met, Roster.Now + Bleeds * Pace);
        return new Blow(.5, attack.Name, who);
    }

    public bool Spares(ActorId who, ActorId met) => false;

    // Using things.

    public bool IsBusy(ActorId who) => who == Player && Attacking;
    public float Order(in Usable thing) => thing.Person is null ? 0 : 1;
    public string? WhyNothing(in Asking asking) => asking.Of.Person is null ? null : "They have nothing to say to you.";
    public void Warn(string what) => Warned.Add(what);

    public void Told(in Used used)
    {
        Search?.Told(used);
        Fight?.Told(used);
        Flour?.Told(used);
        // What was said is told as it is said.
        if (used.How == UsedHow.Began || used.How == UsedHow.Done && Flour is not null && used.Thing is FlourMap.Baker or FlourMap.Smith or FlourMap.Carter or FlourMap.Tree) return;
        happenings.Add(new Happening(0, Clock.Now, used.How == UsedHow.Done ? "done" : "failed")
        {
            Who = used.Thing, By = NameOf(used.Who), With = used.Verb.Name, Why = used.Why ?? (used.Hands is Handover hands ? WagonGoods.Say(hands.Went.Select(one => (one.Item, one.Count))) : used.Thing == CausewayMap.Board ? Note?.Board() ?? CausewayWords.Note(Fight!.Now) : used.Thing == WagonSightings.Dispatch ? Sighting.ReadDispatch(NameOf(used.Who)) : used.Verb == ClerksNote.Asks ? Note?.Answer(used.Thing) ?? Rain!.Answer(used.Thing) : null),
        });
    }

    string? ITimeRules.HeldBy => Play.HeldBy;

    internal Happening Tell(string what, string? who = null, string? by = null, string? with = null, double? much = null, double? of = null, double? at = null, (string Sound, Vector3 Where)? heard = null, string? why = null) =>
        happenings.Add(new Happening(0, at ?? Roster.Now, what) { Who = who, By = by, With = with, Why = why, Much = much, Of = of, Sound = heard?.Sound, Where = heard?.Where ?? default, Carries = heard is null ? 0 : Loud });

    /// <summary>The wagon as something that closes the way of whoever walks, while it stands, and a tree that has come down.</summary>
    private sealed class StandingWagon : IDoors
    {
        private readonly List<Door> all = [];
        private Placed? stands;
        private bool lies;

        public ulong Revision { get; private set; } = 1;
        public IReadOnlyList<Door> All => all;

        internal void Set(Usable? wagon, Usable? tree)
        {
            if (stands?.At == wagon?.Placed.At && lies == tree is not null) return;
            (stands, lies) = (wagon?.Placed, tree is not null);
            all.Clear();
            if (wagon is { } its) all.Add(its.Placed.AsDoor(its.Actor.Entity.Value));
            // The crown as well as the trunk.
            if (tree is { } fallen)
                foreach (Extent box in fallen.Placed.Shape.Boxes) all.Add(new Door(fallen.Actor.Entity.Value, fallen.Placed.At + box.Min, fallen.Placed.At + box.Max, Shut: true));
            Revision++;
        }
    }
}

/// <summary>The lever that shuts the gate and opens it. How the gate stands is the gate's to know.</summary>
internal sealed class GateLever(Func<bool> isShut, Action<bool> set, Use shut, Use open) : IOffersUses
{
    public IReadOnlyList<Verb> Verbs { get; } = [shut.Verb, open.Verb];
    public void Offer(in Asking asking, List<Use> uses) => uses.Add(isShut() ? open : shut);

    public string? Do(in Asking asking, Verb verb)
    {
        set(verb.Name == shut.Verb.Name);
        return null;
    }
}
