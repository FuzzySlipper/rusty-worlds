using System.Globalization;
using System.Numerics;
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
using RustyWorlds.Living;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Village;

/// <summary>What the village keeps of someone: only what isn't as it was to begin with.</summary>
internal sealed record Changes(double? Health = null, Held? Pack = null, string? Side = null, ConditionState? On = null)
{
    /// <summary>In which places of their pack everything lies, if that isn't one after the other. On a body too, once somebody has searched it.</summary>
    public string? Laid { get; init; }
}

/// <summary>
/// Everything a save has of the village, as plain values, in two parts that may be written down at different moments.
/// <para>Whatever changes one another is in one part, because no part can catch up with what it doesn't know. How fast a wound
/// heals goes by poison, sleep, hunger and cold; an apple eaten is out of the pack; the hour sends the wolf and fills the
/// stall. So the people and their hours are one part. The wet ground goes by the rain and the light alone, and nothing goes
/// by it.</para>
/// </summary>
internal sealed record VillageSave(PeopleSave People, GroundSave Ground)
{
    /// <summary>What lies on the hotbar, and which place is chosen.</summary>
    public HotbarState? Hotbar { get; init; }

    /// <summary>What lies on the ring of the player's own.</summary>
    public HotbarState? OwnCommands { get; init; }

    /// <summary>Whether the village was started under mortal rules.</summary>
    public bool Mortal { get; init; }

    /// <summary>Whether the robber on the moor quest is active.</summary>
    public bool Robbers { get; init; }
}

/// <summary>Everyone, who holds which post, their hours, and what has happened, all at the time of the clock.</summary>
internal sealed record PeopleSave(LedgerState<Changes, string> Ledger, IReadOnlyList<PostEntry> Posts, HoursSave Hours, long Happened, IReadOnlyList<Happening> Happenings)
{
    /// <summary>How many blows of each have met someone, by name, for those here and those the ledger keeps something about. The next one's dice go by it.</summary>
    public IReadOnlyDictionary<string, int> Blows { get; init; } = new Dictionary<string, int>();

    /// <summary>How long what the player has just done still keeps them, in seconds of play.</summary>
    public float Owed { get; init; }

    /// <summary>Every blow and arrow that was under way.</summary>
    public StrikesState? Strikes { get; init; }
}

/// <summary>The part that says what someone is, by the village's word, and which of them.</summary>
internal sealed record Trade(string Kind, string Who);

/// <summary>The part that remembers how someone's walk is going.</summary>
internal sealed class Stride
{
    internal PursuitMemory Memory;

    /// <summary>Where they last chose to run to, from which threat, and until which step that holds at the longest.</summary>
    internal (Vector3 To, Vector3 Threat, ulong Until)? Refuge;
}

/// <summary>
/// A small game made of actors and nothing else: the player, a village with a guard, a shopkeeper and a few others, a herd
/// and two wolves on the moor, and raiders. Whoever they are, they come through one roster, are hurt one way, want things
/// through a mind and strike through one door.
/// </summary>
internal sealed class Village : IActorMaker<Changes, string>, IRosterRules, IHarmRules, IBodyRules, IMindRules, IStrikeRules, IPostRules, IUseRules
{
    /// <summary>How many seconds of the village's time pass in one of the player's.</summary>
    internal const double Pace = 60;
    internal const string StallPost = "stall", Deer = "deer", Captives = "held";
    private const ulong Grid = 1;
    private const int HerdSize = 6, BodiesKept = 6;

    /// <summary>How far off someone moving about is heard with nothing in between, in metres.</summary>
    private const float StepsCarry = 12;
    private const double RecoversIn = 4 * VillageMap.Day;
    private static readonly ulong[] Grids = [Grid];
    private static readonly BodySize Person = new(.3f, 1.75f);
    // The grid is made for a person, so the wider beasts walk in no more than that and pass wherever it leads.
    private static readonly BodySize Low = new(.35f, .9f) { WalksIn = Person.Radius }, Tall = new(.4f, 1.3f) { WalksIn = Person.Radius };
    private static readonly ActorOrigin PlayerOrigin = ActorOrigin.Named("player"), Cousin = ActorOrigin.Seeded(VillageMap.Village, "cousin");
    private static readonly string[] People = ["guard", "keeper", "folk-1", "folk-2", "folk-3", "folk-4"], Wolves = ["wolf-1", "wolf-2"];

    private static readonly Verb LookIn = new("search", "Looks what a body has.");
    private static readonly Use Searches = new(LookIn, "Search"), FindsNothing = new(LookIn, "Search (nothing left)");
    private static readonly Verb AskForARoom = new("room", "Hires a room at the inn for a day, for a coin."), SetOut = new("travel", "Sets out for the town and back. It takes about a day.") { Takes = OnTheRoad };

    /// <summary>What a journey takes time for, as the play time has it.</summary>
    internal const string OnTheRoad = "the way to the town", Imprisoned = "your time in the cell";

    private readonly IEngineContext engine;
    private readonly SpatialSession session;
    private readonly IRuleset ruleset;
    private readonly WalkGrid grid;
    private readonly WalkGround ground;
    private readonly Wayfinder ways;
    private readonly Pursuit pursuit;
    private readonly Packs packs;
    private readonly HerdSense herd = new(VillageMap.Herd);
    private readonly Nearby seen = new(), about = new();
    private readonly HashSet<string> near = [];
    private readonly HashSet<ActorId> raiders = [];
    private readonly Happenings happenings = new(kept: 80);
    private readonly Dictionary<ActorId, string> names = [];
    private readonly List<Shot> flying = [];
    private readonly HashSet<ActorId> shotSomeone = [];
    private readonly SortedDictionary<string, int> blows = new(StringComparer.Ordinal);
    private ulong step;

    private bool review = true;
    private ActorId driven;

    internal Village(IEngineContext engine, SpatialSession session, IRuleset ruleset, PlayTime play, VillageSave? saved = null, double hour = 9, bool robbers = false)
    {
        HasRobbers = robbers;
        (this.engine, this.session, this.ruleset, Play) = (engine, session, ruleset, play);
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        grid = new WalkGrid(engine.Spatial, session, engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = Grid,
            CellSize = .5,
            Character = standard with { Shape = standard.Shape with { StandingHeight = Person.Height, Radius = Person.Radius } },
        });
        grid.Derive(new Vector3(VillageMap.West, -1, VillageMap.North), new Vector3(VillageMap.East, 3, VillageMap.South));
        ground = new WalkGround(new Barriers(engine.Spatial, session));
        ways = new Wayfinder(ground, new WalkRules { KeepApart = new BodiesApart(about, new()), Footing = new Footing(ground, [grid], new(6, 1), within: 1, againAfter: 600), Backoff = new(8, 64) });
        pursuit = new Pursuit(ways, new MeleeCircle(new(Slots: 3, Gap: .1f, WaitMargin: .6f, Approach: 2, KeepPace: .75f, PatienceSeconds: 4),
            (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, Person.Height), Grids)));

        Store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<Changes, string>(this);
        if (saved is not null) Ledger.Restore(saved.People.Ledger);
        Roster = new Roster(Store, Ledger, this, saved?.People.Hours.Clock.Now ?? hour * 3600);
        if (saved is not null) happenings.Restore(saved.People.Happened, saved.People.Happenings);
        foreach ((string by, int many) in saved?.People.Blows ?? new Dictionary<string, int>()) blows[by] = many;
        Harm = new Harm(Ledger, Roster, this);
        Bodies = new Bodies(Ledger, Roster, Harm, this);
        Hours = new Hours(this, Roster.Now, saved?.People.Hours, saved?.Ground);
        Sides = new Sides(Ledger, Roster, Between);
        Minds = new Minds(Ledger, Roster, this);
        Strikes = new Strikes(Ledger, Roster, Harm, ground.Barriers, this) { Log = new(NameOf) { NameOfSolid = met => VillageMap.SolidAt(met.Point) } };
        Posts = new Posts(Ledger, this);
        Posts.Found(StallPost, ActorOrigin.Seeded(VillageMap.Village, "keeper"));
        Posts.Restore(saved?.People.Posts ?? []);
        Things = new Things(Store, this, Warned.Add);
        packs = new Packs(Warned.Add);
        Contents = new Contents(Things, Ledger, Roster, packs.Containers, packs) { Drop = null };
        Things.Add(VillageWords.InnDoor, new Spot(VillageMap.Village, VillageMap.InnDoor.Centre), VillageMap.InnDoor.Shape(-Vector3.UnitZ, reach: 2.5f), door => door.Give(new OneUse(new(AskForARoom, "Hire a room for a coin"), _ => Did(Hours.HireRoom)) { WhyNot = () => Hours.WhyNoRoom }));
        Things.Add(VillageWords.Gateway, new Spot(VillageMap.Village, VillageMap.Signpost.Centre), VillageMap.Signpost.Shape(reach: 3), sign => sign.Give(new OneUse(new(SetOut, "Set out for the town"), _ => Did(() => Hours.SetOut(0))) { WhyNot = () => Hours.WhyNoRest(Hours.Journey) }));
        Uses = new Uses(Ledger, Roster, ground.Barriers, this, Things, new People(Roster, VillageWords.Lying, NameOf)) { Play = play };
        Ledger.KnowHerd(Deer, HerdSize);

        // The player comes like anyone else, and before the rest, so that their company has someone to come to.
        Player = driven = Ledger.Know(PlayerOrigin);
        Spot start = Ledger.WhereaboutsOf(Player)?.Spot ?? new Spot(VillageMap.Village, VillageMap.PlayerStart);
        Around(start.Feet);
        // The player belongs nowhere, so wherever they are is worth saving.
        Roster.Send(Player, Whereabouts.At(start));
        Roster.Step(Roster.Now);
        foreach (string place in near) Arrive(place);
        Roster.Step(Roster.Now);
        if (saved?.People.Strikes is StrikesState strikes) Strikes.Restore(strikes, AttackNamed);
        if (saved is not null) Uses.Owe(Player, saved.People.Owed);
        // A raid goes on after a save, and still has to end.
        foreach (LedgerEntry<Changes, string> entry in saved?.People.Ledger.Entries ?? [])
            if (entry is { Origin: { Kind: OriginKind.Made, Name: "raider" or "outlaw" }, Fate: Fate.Alive }) raiders.Add(entry.Id);
    }

    /// <summary>Whether robbers have their fire on the moor (<see cref="RobberOnTheMoor"/>). They have driven the wolves off.</summary>
    internal bool HasRobbers { get; }

    internal EntityStore Store { get; } = new();
    internal Ledger<Changes, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Bodies Bodies { get; }
    internal Sides Sides { get; }
    internal Minds Minds { get; }
    internal Strikes Strikes { get; }
    internal Posts Posts { get; }
    internal Hours Hours { get; }

    /// <summary>What there is to use besides people: the inn's door, and the signpost in the gateway.</summary>
    internal Things Things { get; }
    internal Uses Uses { get; }

    /// <summary>What the player carries, as something to look into and to use. What anybody else has is had by searching the body.</summary>
    internal Contents Contents { get; }

    /// <summary>What the player has open, which hears of what they do with it.</summary>
    internal Search? Opened { get; set; }

    /// <summary>What went wrong with a thing or a part, for whoever works on the village. The player isn't told.</summary>
    internal List<string> Warned { get; } = [];

    /// <summary>Whether the world goes on now, and what holds it.</summary>
    internal PlayTime Play { get; }
    internal IRuleset Rules => ruleset;
    internal Controls Controls { get; } = new();
    internal ActorId Player { get; }
    internal ActorId Keeper => Posts.Usual(StallPost);
    internal ActorId Guard => Of("guard");
    internal IReadOnlyCollection<ActorId> Raiders => raiders;

    /// <summary>Whoever the controls drive now: the player, unless a developer has handed them to someone else.</summary>
    internal ActorId Driven => driven;

    /// <summary>Whether whoever the controls drive is at an attack, and can't do anything else yet.</summary>
    internal bool Attacking => Ledger.FateOf(driven) == Fate.Alive && Roster.TryGet(driven, out Actor? actor) && actor.TryGet(out Doing? doing) && doing.Attack is not null;

    /// <summary>Whether a key for an attack went down since the last step. It begins with the next.</summary>
    internal bool Pressed { get; set; }

    /// <summary>Whether an arrow of theirs is still in the air.</summary>
    internal bool ArrowFlies
    {
        get
        {
            foreach (Shot shot in Strikes.Shots) if (shot.By == driven) return true;
            return false;
        }
    }

    /// <summary>Everyone who went down, got up or died, in order, and who did it.</summary>
    internal List<FateChange> Changed { get; } = [];

    /// <summary>How many things have happened so far.</summary>
    internal long Happened => happenings.Count;
    internal void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);

    /// <summary>What happened last, in words.</summary>
    internal string Outcome => happenings.Last is [.., Happening last] ? VillageWords.Say(last) : "";

    /// <summary>The last things that happened, in order.</summary>
    internal IReadOnlyList<Happening> Happenings => happenings.Last;

    /// <summary>What stands between two points here, and where one can stand.</summary>
    internal WalkGround Walkable => ground;
    internal WalkGrid WalkedOn => grid;

    /// <summary>What a developer can have drawn over the village.</summary>
    internal IEnumerable<IOverlay> Overlays(IEngineContext engine) =>
    [
        new PeopleOverlay(Roster, NameOf), new BodiesOverlay(Roster, Strikes), new BlowsOverlay(Strikes.Log!, Roster), new ThingsOverlay(Uses, () => Player),
        new GridOverlay(() => grid, ground.Barriers), new WaysOverlay(() => [(ways, grid)], engine.Spatial, who => NameOf(new ActorId(who))),
        new Overlay("days", "Where everyone of the village would be at this hour, by their day, and how far they are from it.", DrawDays),
    ];

    /// <summary>Who answers a developer who asks about anybody of the village.</summary>
    internal Inspector Inspector => field ??= new(Roster, Ledger, NameOf, VillageFacts.TimeOf, () => Player, Minds, Posts, Bodies, new Explains(TellOfTheVillage));

    private void TellOfTheVillage(Inspected of)
    {
        string name = NameOf(of.Who);
        if (of.Actor is Actor actor)
        {
            of.Add(About.Is, $"on the side of the {actor.Get<Side>().Name}{(IsEnemy(of.Who) ? ", an enemy of the player" : "")}");
            Track health = actor.Get<StatsComponent>().GetTrack(ruleset.Health);
            of.Add(About.Is, $"health {health.Current:0.#} of {health.MaximumValue:0.#}");
        }
        else if (Ledger.KeptOf(of.Who) is Changes kept) of.Add(About.Is, $"as they were when last seen: {(kept.Health is double left ? $"health {left:0.#}" : "all their health")}{(kept.Side is string side ? $", on the side of the {side}" : "")}");
        if (!Array.Exists(People, one => one == name) || Ledger.FateOf(of.Who) != Fate.Alive || Ledger.WhereaboutsOf(of.Who) is not null) return;
        (Spot now, bool indoors) = VillageMap.DayOf(name, of.Now);
        if (of.Actor is null) of.Add(About.Where, $"their day has them at {now.Feet.X:0} {now.Feet.Z:0}{(indoors ? ", indoors" : "")}");
        // Their day changes on the hour.
        for (double hour = Math.Floor(of.Now / 3600) * 3600 + 3600; hour < of.Now + VillageMap.Day; hour += 3600)
        {
            (Spot then, bool inside) = VillageMap.DayOf(name, hour);
            if (then == now && inside == indoors) continue;
            of.Add(About.Next, $"at {VillageFacts.TimeOf(hour)} their day has them at {then.Feet.X:0} {then.Feet.Z:0}{(inside ? ", indoors" : "")}");
            break;
        }
    }

    private void DrawDays(Drawing on)
    {
        foreach (ActorId one in Roster.Here)
        {
            string who = NameOf(one);
            if (who != "cousin" && !Array.Exists(People, name => name == who)) continue;
            (Spot spot, bool indoors) = VillageMap.DayOf(who, Roster.Now);
            Vector3 there = Roster.InScene(spot.Place, spot.Feet), feet = Roster.StandingOf(one).Feet;
            on.Mark(there, .5f, Ink.Asked);
            on.Line(feet, there, Ink.Asked);
            on.Words(there + Vector3.UnitY * .4f, $"{who}{(indoors ? ", indoors" : "")}, {Vector3.Distance(feet, there):0} m off", Ink.Asked);
        }
    }

    internal ActorId Of(string who) => Ledger.Know(ActorOrigin.Seeded(who.Split('-')[0] is "wolf" or "robber" or "trader" ? VillageMap.Moor : VillageMap.Village, who));

    /// <summary>
    /// Who someone is, in one word that nobody else has: "wolf-2". The window and the tests call them that. A player who is told in
    /// words has other numbers for them, in the order in which they first saw them.
    /// </summary>
    internal string NameOf(ActorId who)
    {
        if (names.TryGetValue(who, out string? name)) return name;
        ActorOrigin origin = Ledger.OriginOf(who);
        return names[who] = origin.Kind is OriginKind.Born or OriginKind.Made ? $"{origin.Name}-{origin.Seed + 1}" : origin.Name;
    }

    /// <summary>Whoever is here by that name, or null.</summary>
    internal ActorId? Called(string name)
    {
        foreach (ActorId who in Roster.Here) if (NameOf(who) == name) return who;
        return null;
    }

    /// <summary>How much of their health someone has, from 0 to 1.</summary>
    internal double HealthOf(ActorId who)
    {
        using Visit visit = Roster.Visit(who);
        Track health = visit.Actor.Get<StatsComponent>().GetTrack(ruleset.Health);
        return health.Current / health.MaximumValue;
    }

    internal Held PackOf(ActorId who)
    {
        using Visit visit = Roster.Visit(who);
        return packs.Read(visit.Actor.Get<Container>());
    }

    internal VillageSave Save() => new(new PeopleSave(Ledger.Read(), Posts.Read(), Hours.Save(), happenings.Count, [.. happenings.Last])
    {
        Blows = new SortedDictionary<string, int>(blows, StringComparer.Ordinal), Owed = Uses.Owed(Player), Strikes = Strikes.Save(),
    }, Hours.SaveGround());

    /// <summary>What there is of the moment and is in no save: where everyone here stands, what they are at, and what is in the air.</summary>
    internal IEnumerable<string> Now()
    {
        foreach (ActorId who in Roster.Here)
        {
            Standing standing = Roster.StandingOf(who);
            Roster.TryGet(who, out Actor? actor);
            Doing doing = actor!.Get<Doing>();
            yield return $"{NameOf(who)} {standing.Feet} {standing.Yaw:R} {standing.Fate} {Roster.PresenceOf(who)} {doing.Now} {doing.Attack?.Name} {doing.Into:R} {doing.At} {actor.Get<Stride>().Memory} {actor.Get<Stride>().Refuge}";
        }
        foreach (Shot shot in Strikes.Shots.ToArray()) yield return shot.ToString();
    }

    /// <summary>
    /// Writes down that something has happened now, as <see cref="VillageWords.Say"/> puts it. A sound is what is heard of it, where
    /// it happened to someone. Whom it happened to and who did it are all it may name.
    /// </summary>
    internal void Tell(string what, ActorId? who = null, string? by = null, string? with = null, string? why = null, double? much = null, double? of = null, string? sound = null, bool hurts = false) =>
        happenings.Add(new Happening(0, Hours.Now, what)
        {
            Who = who is ActorId one ? NameOf(one) : null, By = by, With = with, Why = why, Much = much, Of = of, Hurts = hurts,
            Sound = sound, Carries = 20, Where = sound is not null && who is ActorId at && Roster.PresenceOf(at) != Presence.Away ? Roster.StandingOf(at).Middle : default,
        });

    /// <summary>The player crouches or stands up, and others see and strike them as tall as they are. Upright they are as tall as anyone here.</summary>
    internal void Reshape(BodySize player) => Roster.Reshape(Player, new Body(player.Height < Person.Height ? player : Person));

    /// <summary>One step of the village. The player's own body has been moved already, and stands here.</summary>
    internal void Step(float seconds, Vector3 playerFeet, float playerYaw)
    {
        // On the way to the town the player watches the map, and nothing else goes on a step at a time.
        if (Hours.OnTheWay)
        {
            Hours.Pass(seconds * Hours.MapPace);
            return;
        }
        if (Hours.LockedUp)
        {
            Hours.Pass(seconds * Hours.CellPace);
            return;
        }
        // Time first, for everyone as they stood through it.
        if (!Hours.Clock.Step(seconds)) return;
        step++;
        // The player's death leaves the body where it fell.
        if (Ledger.FateOf(Player) != Fate.Dead)
        {
            Vector3 stood = Roster.StandingOf(Player).Feet;
            Roster.Enter(Player, VillageMap.PlaceAt(playerFeet));
            Roster.Walk(Player, playerFeet, playerYaw);
            Around(playerFeet);
            Hours.Went(stood, playerFeet);
        }
        Roster.Step(Hours.Now);
        if (leftBehind)
        {
            // Whoever goes with the player and was still on the ground that is gone now catches up with them.
            leftBehind = false;
            Roster.Belong(VillageMap.PlaceAt(playerFeet), []);
        }
        if (review) Review();
        Minds.Step(seconds);
        flying.Clear();
        shotSomeone.Clear();
        flying.AddRange(Strikes.Shots);
        Strikes.Step(seconds);
        Uses.Step(seconds);
        foreach (Shot shot in flying) Follow(shot, seconds);
        // The step in which the player's swing is over, and has met nobody.
        if (driven == Player && Roster.TryGet(Player, out Actor? player) && player.Get<Doing>() is { Attack: { Speed: <= 0 } swing, Into: float into } && into >= swing.WindUp + swing.Lasts
            && into - seconds < swing.WindUp + swing.Lasts && Met is null) Tell("miss", by: NameOf(Player), with: swing.Name);
        EndRaid();
        if (HasRobbers) LooksAfterHer();
        Hours.Catches();
    }

    /// <summary>
    /// A stretch of time in which nothing changed but the time. In play whoever is awake lives through it, and when it passes
    /// at once everyone here is caught up.
    /// </summary>
    internal void Live(in Stretch stretch)
    {
        if (stretch.Doing is not null)
        {
            Roster.Pass(stretch.To);
            return;
        }
        foreach (ActorId who in Roster.Awake)
            if (Roster.TryGet(who, out Actor? actor)) Bodies.Live(who, actor, stretch.To);
        Roster.Lived(stretch.To);
    }

    /// <summary>
    /// The player is about to see the village again after time has passed at once. Whoever was sent somewhere meanwhile, such
    /// as a wolf to the camp, is there by now, and doesn't wait for the next step: a world that waits for the player takes none.
    /// </summary>
    internal void Look()
    {
        Roster.Place();
        Review();
        Roster.Step(Roster.Now);
    }

    /// <summary>In how many hours someone who lies here can get up, as things are now. Null when they aren't down, or never will.</summary>
    internal double? HoursDown(ActorId who)
    {
        if (Ledger.FateOf(who) != Fate.Down || !Roster.TryGet(who, out Actor? actor) || Mends(who, actor) is not (double mends and > 0)) return null;
        return ruleset.Lacks(actor.Get<StatsComponent>().GetTrack(ruleset.Health)) / mends / Hours.Hour;
    }

    /// <summary>How much someone has of this, from 0 to 1.</summary>
    internal double AmountOf(ActorId who, GaugeKind gauge)
    {
        using Visit visit = Roster.Visit(who);
        return visit.Actor.Get<StatsComponent>().GetTrack(gauge.Track).Current;
    }

    /// <summary>Whether someone has reached this mark and hasn't got better since.</summary>
    internal bool Is(ActorId who, GaugeMark mark)
    {
        using Visit visit = Roster.Visit(who);
        return visit.Actor.Get<Condition>().Is(mark);
    }

    /// <summary>Whether something is on someone.</summary>
    internal bool Has(ActorId who, EffectKind kind)
    {
        using Visit visit = Roster.Visit(who);
        return visit.Actor.Get<Condition>().Has(kind.Same);
    }

    /// <summary>How long venom still works in someone, or null when there is none in them.</summary>
    internal double? PoisonedFor(ActorId who)
    {
        using Visit visit = Roster.Visit(who);
        return visit.Actor.Get<Condition>().Find(Ailments.Venom.Same)?.Left(Roster.TimeOf(who));
    }

    /// <summary>Whether someone is the player's enemy or has something against them. A deer is only afraid.</summary>
    internal bool IsEnemy(ActorId who) => Sides.Of(Player, who) == Attitude.Hostile || Ledger.Holds(who, Player) == Attitude.Hostile;

    /// <summary>Whether anybody awake is at an attack, on whomever, or anything flies. Autosaves wait for a quiet moment.</summary>
    internal bool BlowFalls
    {
        get
        {
            if (Strikes.Shots.Length > 0) return true;
            foreach (ActorId who in Roster.Awake)
                if (Roster.TryGet(who, out Actor? actor) && actor.Get<Doing>().Attack is not null) return true;
            return false;
        }
    }

    internal bool EnemyWithin(float reach)
    {
        Standing own = Roster.StandingOf(Player);
        Roster.Near(own.Place, own.Middle, reach, about);
        foreach (Standing standing in about.All)
            if (standing.Who != Player && standing.Fate == Fate.Alive && IsEnemy(standing.Who)) return true;
        return false;
    }

    /// <summary>A wolf comes upon the player's camp on the moor, if there is one left to come. Its name, if it does.</summary>
    internal string? Prowler()
    {
        Standing own = Roster.StandingOf(Player);
        if (own.Place != VillageMap.Moor) return null;
        foreach (string wolf in Wolves)
        {
            ActorId who = Of(wolf);
            if (Ledger.FateOf(who) != Fate.Alive || Roster.PresenceOf(who) == Presence.Away) continue;
            // From the north, but on this side of the wall.
            Roster.Send(who, Whereabouts.At(VillageMap.SpotAt(new Vector3(Math.Clamp(own.Feet.X + 5, VillageMap.West + 1, VillageMap.East - 1), 0, MathF.Max(own.Feet.Z - 7, VillageMap.North + 1)), MathF.PI)));
            return NameOf(who);
        }
        return null;
    }

    /// <summary>Takes an apple out of the player's pack to eat it, if there is one.</summary>
    internal bool EatOne()
    {
        using Visit visit = Roster.Visit(Player);
        return packs.Use(visit.Actor.Get<Container>(), "apple");
    }

    /// <summary>Tells of a shot that is no longer in the air and has met nobody.</summary>
    private void Follow(in Shot shot, float seconds)
    {
        float far = MathF.Min(shot.Attack.Speed * seconds, shot.Attack.Reach - shot.Gone);
        foreach (Shot on in Strikes.Shots)
            if (on.By == shot.By && on.Way == shot.Way && on.Gone > shot.Gone && on.Gone <= shot.Gone + far + .01f) return;
        if (shotSomeone.Contains(shot.By)) return;
        Vector3 from = Roster.InScene(shot.Place, shot.At), to = from + shot.Way * far;
        ground.Barriers.Clear(shot.Attack.As, from, to, out SpatialHit met);
        string? stopped = met.Present ? VillageMap.SolidAt(met.Point) : null;
        Tell("miss", by: NameOf(shot.By), with: "arrow", why: stopped ?? "too far");
    }

    /// <summary>Whom the player's last attack has met, or null when it has met nobody yet.</summary>
    internal ActorId? Met { get; private set; }

    public void Began(ActorId who, Actor actor, Attack attack)
    {
        if (who == Player) Met = null;
        Bodies.Change(who, Needs.Stamina, -Needs.CostOf(attack) * ruleset.Toil);
    }

    // Using things and people, which for now only the player does here.

    float IUseRules.Order(in Usable thing) => thing.Person is null ? 0 : 1;
    bool IUseRules.IsBusy(ActorId who) => Pressed && who == driven;
    string? IUseRules.Unable(in Asking asking, in Use use) => asking.Who == Player ? WhyNot : null;
    string? IUseRules.WhyNothing(in Asking asking) => asking.Of.Person is ActorId who ? VillageWords.NoDealing(this, who) : null;
    void IUseRules.Warn(string what) => Warned.Add(what);

    /// <summary>The player has been told by the part that did it. What went from a body to them or back is told here, and what they have open hears of it.</summary>
    void IUseRules.Told(in Used used)
    {
        Opened?.Told(used);
        if (used.Hands is Handover hands && Called(used.Thing) is ActorId body && body != used.Who) Told(body, hands);
    }

    internal void Told(ActorId body, Handover hands)
    {
        bool took = Roster.TryGet(Player, out Actor? player) && hands.Went.Any(one => one.To == player.Entity);
        Tell(took ? "take" : "put", body, NameOf(Player), string.Join(", ", hands.Went.GroupBy(one => one.Item.Value).Select(kind => $"{kind.Aggregate(0ul, (sum, one) => sum + one.Count)} {kind.Key}")), hands.WhyStayed);
        if (took) Got();
    }

    private static string? Did(Action what)
    {
        what();
        return null;
    }

    /// <summary>Why the player can do nothing now, or null when they can.</summary>
    internal string? WhyNot => Hours.OnTheWay ? "You are on the way to the town." : Hours.LockedUp ? "You are locked up." : Ledger.FateOf(Player) switch
    {
        Fate.Alive => Driven == Player ? null : "Someone else has the controls.",
        Fate.Down => "You are down. Rest until you can get up.",
        _ => "You are dead.",
    };

    internal bool Take(ActorId from, string item, ulong quantity)
    {
        using Visit giver = Roster.Visit(from), taker = Roster.Visit(Player);
        bool took = packs.Move(giver.Actor.Get<Container>(), taker.Actor.Get<Container>(), item, quantity);
        if (took) Got();
        return took;
    }

    /// <summary>The player has something they hadn't: perhaps something to eat, or what was asked for.</summary>
    private void Got()
    {
        Hours.NoFood = false;
        Hours.Clock.Look();
    }

    internal bool CanPay(ulong coins)
    {
        using Visit payer = Roster.Visit(Player);
        return packs.Count(payer.Actor.Get<Container>(), "coin") >= coins;
    }

    /// <summary>The player pays the keeper, whose brother has the inn.</summary>
    internal bool Pay(ulong coins)
    {
        using Visit payer = Roster.Visit(Player), taker = Roster.Visit(Keeper);
        return packs.Count(payer.Actor.Get<Container>(), "coin") >= coins && packs.Move(payer.Actor.Get<Container>(), taker.Actor.Get<Container>(), "coin", coins);
    }

    /// <summary>The player hands over so many of a thing to whoever keeps the stall, and is paid for it. False when they haven't got it, or nobody is there.</summary>
    internal bool Deliver(string item, ulong many, ulong coins)
    {
        if (Posts.Holder(StallPost) is not ActorId holder) return false;
        using Visit giver = Roster.Visit(Player), taker = Roster.Visit(holder);
        if (packs.Count(giver.Actor.Get<Container>(), item) < many || !packs.Move(giver.Actor.Get<Container>(), taker.Actor.Get<Container>(), item, many)) return false;
        packs.FillUp(giver.Actor.Get<Container>(), "coin", packs.Count(giver.Actor.Get<Container>(), "coin") + coins);
        return true;
    }

    /// <summary>Whether the player has so many of a thing, and somebody keeps the stall who can take them.</summary>
    internal bool CanDeliver(string item, ulong many)
    {
        if (Posts.Holder(StallPost) is null) return false;
        using Visit giver = Roster.Visit(Player);
        return packs.Count(giver.Actor.Get<Container>(), item) >= many;
    }

    /// <summary>For a developer: sees to it that the player has as many of a thing as they are to hand over. Why nobody can take them, or null.</summary>
    internal string? HaveDelivery(string item, ulong many)
    {
        if (Posts.Holder(StallPost) is null) return "Nobody keeps the stall, so nobody can take it.";
        using Visit giver = Roster.Visit(Player);
        packs.FillUp(giver.Actor.Get<Container>(), item, many);
        return null;
    }

    /// <summary>Early in the morning whoever keeps the stall has apples again.</summary>
    internal void Restock()
    {
        if (Posts.Holder(StallPost) is not ActorId holder) return;
        using Visit visit = Roster.Visit(holder);
        if (packs.FillUp(visit.Actor.Get<Container>(), "apple", 6)) Tell("stock", holder);
    }

    /// <summary>Gives someone who is down a hand. Whether they get up.</summary>
    internal bool Help(ActorId who)
    {
        using Visit visit = Roster.Visit(who);
        Track health = visit.Actor.Get<StatsComponent>().GetTrack(ruleset.Health);
        return Harm.Heal(who, health.MaximumValue * .3, "a hand up", Player).GotUp;
    }

    /// <summary>What share of their health someone lacks, as far as it shows. The last scratch is no use for a bandage.</summary>
    internal double Lacks(Actor actor)
    {
        Track health = actor.Get<StatsComponent>().GetTrack(ruleset.Health);
        return 1 - Math.Round(health.Current / health.MaximumValue, 2);
    }

    /// <summary>Someone puts on so many bandages, each of which gives back this share of their health.</summary>
    internal void Dress(ActorId who, ulong many, double share)
    {
        using (Visit visit = Roster.Visit(who)) Harm.Heal(who, visit.Actor.Get<StatsComponent>().GetTrack(ruleset.Health).MaximumValue * share * many, "a bandage", who);
        Tell("bandage", who, with: many == 1 ? "a bandage" : $"{many} bandages", much: HealthOf(who));
    }

    /// <summary>Someone has venom on their weapons, for the next wound they give or until it dries.</summary>
    internal void Smear(ActorId who)
    {
        Bodies.Give(who, Ailments.Smeared, lasts: VillageMap.Day);
        Tell("smear", who);
    }

    /// <summary>The venom on someone's weapon goes with a wound they give.</summary>
    private void PassOn(ActorId giver, ActorId wounded)
    {
        if (!Roster.TryGet(giver, out Actor? actor) || actor.Get<Condition>().Find(Ailments.Smeared.Same) is not Effect smeared) return;
        Bodies.End(giver, smeared, Ending.UsedUp);
        Bodies.Give(wounded, Ailments.Venom, Ailments.GlandIsWorth, Ailments.GlandLasts, by: giver);
        Tell("venom", wounded, NameOf(giver));
    }

    /// <summary>Someone eats a piece of venison as it is.</summary>
    internal void EatRaw(ActorId who)
    {
        Tell("raw", who);
        Bodies.Change(who, Needs.Food, .4);
        Bodies.Give(who, Ailments.Pallor, Hundredth(who), Ailments.PallorLasts);
    }

    /// <summary>A hundredth of all the health someone can have, for what hurts everyone alike under any rules.</summary>
    internal double Hundredth(ActorId who)
    {
        using Visit visit = Roster.Visit(who);
        return visit.Actor.Get<StatsComponent>().GetTrack(ruleset.Health).MaximumValue / 100;
    }

    internal void MakePeace(ActorId who) => Ledger.Hold(who, Player, null);

    /// <summary>Whether anyone of the village has something against the player.</summary>
    internal bool Wanted
    {
        get
        {
            foreach (string who in People) if (Ledger.Holds(Of(who), Player) == Attitude.Hostile) return true;
            return false;
        }
    }

    /// <summary>Nobody of the village has anything against the player any more.</summary>
    internal void Forgive()
    {
        foreach (string who in People) if (Ledger.Holds(Of(who), Player) == Attitude.Hostile) MakePeace(Of(who));
    }

    /// <summary>The same person, with another side and another mind, and the ledger says that they are with the player.</summary>
    internal void Join(ActorId who)
    {
        Roster.TryGet(who, out Actor? actor);
        actor!.Replace(new Side("party"));
        actor.Replace(MindOf(actor.Get<Trade>(), Player));
        Roster.Send(who, Whereabouts.InCompanyOf(Player));
        review = true;
        if (HasRobbers) Hours.Tells(RobberOnTheMoor.Joins);
    }

    /// <summary>They stay where they stand, and go about their day from there.</summary>
    internal void Part(ActorId who)
    {
        Roster.TryGet(who, out Actor? actor);
        Trade trade = actor!.Get<Trade>();
        // A trader who has been let go is one of the village from then on.
        actor.Replace(new Side(trade.Kind == "trader" ? "village" : SideOf(trade.Kind)));
        actor.Replace(MindOf(trade, null));
        Roster.Send(who, Whereabouts.At(Roster.Where(who)!.Value));
        review = true;
    }

    /// <summary>Someone is out of the story until they are let go again.</summary>
    internal void TakeAway(ActorId who, string why)
    {
        Roster.Send(who, Whereabouts.Nowhere(why));
        review = true;
    }

    internal void LetGo(ActorId who)
    {
        Roster.Send(who, null);
        review = true;
        if (near.Contains(VillageMap.Village)) Arrive(VillageMap.Village);
    }

    /// <summary>Hands the controls to someone here, and whoever had them back to a mind of their own. The player's body waits.</summary>
    internal void Drive(ActorId who)
    {
        if (driven != Player && Roster.TryGet(driven, out Actor? before)) before.Replace(MindOf(before.Get<Trade>(), Ledger.WhereaboutsOf(driven)?.With, before.Get<Side>().Name));
        if (Roster.TryGet(Player, out Actor? player)) player.Replace<IMind>(who == Player ? Controls : new Hunter(0));
        if (Roster.TryGet(who, out Actor? actor)) actor.Replace<IMind>(Controls);
        Controls.Release();
        driven = who;
    }

    /// <summary>Raiders come in by the gateway, and go through the village.</summary>
    internal void Raid(int many)
    {
        for (int i = 0; i < many; i++)
            raiders.Add(Roster.Make(ActorOrigin.Made("raider", VillageMap.Village, (ulong)i), VillageMap.SpotAt(VillageMap.Gateway + Vector3.UnitZ * (i / 3 * 1.4f), MathF.PI)));
    }

    /// <summary>The same raid with nobody there to see it: everyone at home is struck until they fall.</summary>
    internal void RaidUnseen()
    {
        foreach (string who in People)
            if (Ledger.AtHome(Of(who))) Harm.Hurt(Of(who), Blow.Everything("a raid"));
        review = true;
    }

    // The robber, whoever he holds, and those who come when he calls. What the quest asks and does about them.

    /// <summary>Everybody who has ever had his fire there, or was held there. Whoever is gone stays gone, and whoever is elsewhere stays there.</summary>
    private IEnumerable<Placing> AtTheCamp()
    {
        foreach (Quest quest in Hours.Quests.All)
        {
            if (quest.Kind.Name != RobberOnTheMoor.Name) continue;
            foreach (QuestHolds held in quest.Parts)
                if (held is { Part: RobberOnTheMoor.Robber or RobberOnTheMoor.Trader, What: string who } && Ledger.FateOf(Of(who)) != Fate.Removed)
                    yield return new(ActorOrigin.Seeded(VillageMap.Moor, who), VillageMap.SpotAt(held.Part == RobberOnTheMoor.Robber ? RobberOnTheMoor.Camp : RobberOnTheMoor.Holds));
        }
    }

    /// <summary>Has whoever is new in a place come to it, if the player is anywhere near.</summary>
    internal void Fills(string place)
    {
        if (near.Contains(place)) Arrive(place);
    }

    internal bool IsUp(string who) => Ledger.FateOf(Of(who)) is not (Fate.Dead or Fate.Removed);
    internal double NextDusk() => VillageMap.NextLight(Hours.Now) is double next && VillageMap.HourOf(next) == VillageMap.Evening ? next : VillageMap.NextLight(next);
    internal bool IsHeld(string who) => IsUp(who) && IsHeld(Of(who));
    internal bool IsHeld(ActorId who) => Roster.TryGet(who, out Actor? actor) && actor.Get<Side>().Name == Captives;
    internal bool IsWithYou(string who) => IsUp(who) && Ledger.WhereaboutsOf(Of(who))?.With == Player;
    internal bool IsBeside(string who) => IsBeside(Of(who));
    private bool IsBeside(ActorId who) => Roster.PresenceOf(who) != Presence.Away && Vector3.Distance(Roster.StandingOf(who).Feet, Roster.StandingOf(Player).Feet) < 5;
    internal bool IsAtTheStall(string who) => IsAtTheStall(Of(who));
    private bool IsAtTheStall(ActorId who) => Roster.PresenceOf(who) != Presence.Away && Vector3.Distance(Roster.StandingOf(who).Feet, VillageMap.Stall) < 7;

    // Whether she is beside the player and whether she is at the stall, as of the last step. Nobody tells a quest either, so the clock looks when one changes.
    private (bool Beside, bool Home) her;
    private (string Name, ActorId Who)? trader;

    internal void LooksAfterHer()
    {
        if (Hours.Trader is not string name) return;
        if (trader?.Name != name) trader = (name, Of(name));
        (bool, bool) now = (IsBeside(trader.Value.Who), IsAtTheStall(trader.Value.Who));
        if (now == her) return;
        her = now;
        Hours.Clock.Look();
    }

    /// <summary>The player is given so many of a thing.</summary>
    internal void Gets(string item, ulong many)
    {
        using Visit taker = Roster.Visit(Player);
        packs.FillUp(taker.Actor.Get<Container>(), item, packs.Count(taker.Actor.Get<Container>(), item) + many);
        Hours.NoFood = false;
    }

    /// <summary>One of his friends comes, from as far off the player as can be.</summary>
    internal void Comes()
    {
        Vector3 you = Roster.StandingOf(Player).Feet, from = RobberOnTheMoor.Edges[0];
        foreach (Vector3 edge in RobberOnTheMoor.Edges) if (Vector3.Distance(edge, you) > Vector3.Distance(from, you)) from = edge;
        raiders.Add(Roster.Make(ActorOrigin.Made("outlaw", VillageMap.Moor, Hours.NextFriend()), VillageMap.SpotAt(from)));
    }

    /// <summary>He is off to somewhere else with those of his friends who have come, or says why not yet. Dead he stays where he lies.</summary>
    internal string? MovesOn(string who)
    {
        if (StillSeen(Of(who)) is string robber) return robber;
        foreach (ActorId friend in raiders) if (StillSeen(friend) is string seen) return seen;
        foreach (ActorId friend in raiders) if (Ledger.FateIfKnown(friend) == Fate.Alive) Roster.Remove(friend, "moved on");
        raiders.Clear();
        if (IsUp(who)) Roster.Remove(Of(who), "moved on");
        return null;

        // Nobody is gone from under the player's eyes. Whoever sleeps or lies there senseless sees nothing.
        string? StillSeen(ActorId one) => Ledger.FateIfKnown(one) == Fate.Alive && Hours.Clock.Doing is null && Roster.PresenceOf(one) != Presence.Away
            && Vector3.Distance(Roster.StandingOf(one).Feet, Roster.StandingOf(Player).Feet) < Hours.TooNear ? $"{NameOf(one)} is still near the player." : null;
    }

    /// <summary>She goes to the stall by herself, or with him if he still holds her.</summary>
    internal string? GoesHerWay(string who, string robber)
    {
        ActorId one = Of(who);
        if (!IsUp(who)) return null;
        if (IsUp(robber) && Roster.TryGet(one, out Actor? held) && held.Get<Side>().Name == Captives) return MovesOn(who);
        if (Roster.TryGet(one, out _))
        {
            if (!IsAtTheStall(who) || IsWithYou(who)) Part(one);
            return null;
        }
        if (IsUp(robber) && Ledger.KeptOf(one)?.Side is null) return MovesOn(who);
        // She is away, and is one of the village when she is next seen.
        using (Visit visit = Roster.Visit(one)) visit.Actor.Replace(new Side("village"));
        Roster.Send(one, Whereabouts.At(VillageMap.DayOf(who, Hours.Now).Spot));
        return null;
    }

    // For a developer, and for the tests.

    internal string? Dies(string who)
    {
        if (!IsUp(who)) return $"{who} is dead or gone already.";
        Harm.KillOnPurpose(Of(who), "a developer's word");
        return null;
    }

    internal string? Wounds(string who)
    {
        if (!IsUp(who)) return $"{who} is dead or gone already.";
        if (HealthOf(Of(who)) == 1) Harm.Hurt(Of(who), new Blow(5, "a developer's word", null));
        return null;
    }

    internal string? Frees(string? who)
    {
        if (who is null || !IsUp(who)) return "There is nobody he holds.";
        if (!Roster.TryGet(Of(who), out _)) return "She is too far away.";
        if (!IsWithYou(who)) Join(Of(who));
        return null;
    }

    internal string? IsBrought(string? who)
    {
        if (who is null || !IsUp(who)) return "She is dead or gone.";
        if (!Roster.TryGet(Of(who), out _)) return "She is too far away.";
        // Else she would follow the player away from there again.
        Part(Of(who));
        Roster.Send(Of(who), Whereabouts.At(VillageMap.DayOf(who, Hours.Now).Spot));
        return null;
    }

    private bool leftBehind;

    /// <summary>Which places are around the player, with room between coming and going so that nobody flickers at a line.</summary>
    private void Around(Vector3 feet)
    {
        Keep(VillageMap.Village, feet.Z > -VillageMap.Beyond, feet.Z > -VillageMap.Beyond - 3);
        Keep(VillageMap.Moor, feet.Z < VillageMap.Beyond, feet.Z < VillageMap.Beyond + 3);

        void Keep(string place, bool comes, bool stays)
        {
            if (comes && near.Add(place)) Arrive(place);
            else if (!stays && near.Remove(place))
            {
                Roster.ClearOldest(place, BodiesKept);
                Roster.LeaveAll(place);
                leftBehind = true;
            }
        }
    }

    private void Arrive(string place)
    {
        if (place == VillageMap.Moor)
        {
            Herd deer = Ledger.KnowHerd(Deer, HerdSize);
            // One that was left with venom in it may have died of it since, and was missing from then on.
            foreach (ActorOrigin member in deer.Members.ToArray()) Roster.Visit(Ledger.Know(member)).Dispose();
            // One is born for each that was lost, a few days apart.
            while (deer.Lost > 0 && deer.Since is double since && Roster.Now - since >= RecoversIn) deer.Bear(since + RecoversIn);
            Placing[] placed = [.. deer.Members.Select((member, i) => new Placing(member, VillageMap.SpotAt(VillageMap.Herd + new Vector3(i % 3 * 2, 0, i / 3 * 2))))];
            Roster.Belong(place, [.. placed, .. HasRobbers ? AtTheCamp() : Wolves.Select((wolf, i) => new Placing(ActorOrigin.Seeded(place, wolf), VillageMap.SpotAt(VillageMap.Den + Vector3.UnitX * i * 1.5f)))]);
            return;
        }
        Review();
        // Whoever stands in at the stall is here for it, and the cousin is at home elsewhere the rest of the time.
        string[] all = Posts.Holder(StallPost) == Ledger.Know(Cousin) ? [.. People, "cousin"] : People;
        Roster.Belong(place, all.Select(who => new Placing(ActorOrigin.Seeded(place, who), VillageMap.DayOf(who, Roster.Now).Spot)));
    }

    private void Review()
    {
        review = false;
        Posts.Review();
    }

    /// <summary>Raiders who have been round the village and found nobody left to fight go home, and that is no death.</summary>
    private void EndRaid()
    {
        if (raiders.Count == 0) return;
        foreach (ActorId raider in raiders)
        {
            if (Ledger.FateIfKnown(raider) == Fate.Alive && (!Roster.TryGet(raider, out Actor? actor) || actor.Get<IMind>() is not Hunter { Rounds: > 0 })) continue;
            if (Ledger.FateIfKnown(raider) == Fate.Alive) Roster.Remove(raider, "the raid is over");
            raiders.Remove(raider);
            return;
        }
    }

    private static string KindOf(ActorOrigin origin) => origin.Name.Split('-')[0];
    internal bool IsRaider(ActorId who) => KindOf(Ledger.OriginOf(who)) is "raider" or "robber" or "outlaw";
    private bool IsPerson(ActorId who) => KindOf(Ledger.OriginOf(who)) is "guard" or "keeper" or "folk" or "cousin" or "trader";

    private static string SideOf(string kind) => kind switch { "player" => "party", "wolf" => "wild", "deer" => "herd", "raider" or "robber" or "outlaw" => "raiders", "trader" => Captives, _ => "village" };

    private static Attitude Between(string side, string other) => (side, other) switch
    {
        _ when side == other => Attitude.Friendly,
        ("herd", "village") or ("village", "herd") or ("party", "herd") or ("raiders", "herd") or ("herd", "raiders") => Attitude.Neutral,
        ("party", "village") or ("village", "party") => Attitude.Neutral,
        // Whoever they hold they leave alone, until somebody takes her along.
        (Captives, _) or (_, Captives) => Attitude.Neutral,
        _ => Attitude.Hostile,
    };

    // A little faster than the player, so that nobody shoots at them and only has to walk backwards.
    private const float Charges = 1.7f;

    private IMind MindOf(Trade trade, ActorId? leader, string? side = null) => trade.Kind switch
    {
        _ when leader is ActorId with => new Follower(with, trade.Kind != "trader"),
        "player" => Controls,
        "wolf" => new Hunter(14, VillageMap.Den, VillageMap.Den + new Vector3(-9, 0, 4), VillageMap.Den + new Vector3(-4, 0, 9)),
        "raider" => new Hunter(16, VillageMap.GatePost + Vector3.UnitZ * 4, VillageMap.Stall - Vector3.UnitZ * 3, VillageMap.Beds, VillageMap.Inn) { Charge = Charges },
        "robber" => new Hunter(12, RobberOnTheMoor.Camp, RobberOnTheMoor.Camp + new Vector3(3, 0, -4)) { Charge = Charges },
        // They have been called, and come running from the edge of the moor.
        "outlaw" => new Hunter(24, RobberOnTheMoor.Camp, RobberOnTheMoor.Camp + new Vector3(8, 0, 3), RobberOnTheMoor.Camp + new Vector3(4, 0, 10)) { Pace = 1, Charge = Charges },
        "trader" when side == Captives => new Captive(),
        // She leaves the fighting to others.
        "trader" => new Townsperson(trade.Who, 0),
        "deer" => new Grazer(herd, trade.Who[^1]),
        "guard" => new Townsperson(trade.Who, 12, bold: true),
        _ => new Townsperson(trade.Who, 5),
    };

    private static Held StartingPack(ActorOrigin origin) => KindOf(origin) switch
    {
        "keeper" => new Held([new("apple", 6), new("coin", 12)], [new("hammer", 1)]),
        "guard" => new Held([new("coin", 3)], []),
        "raider" or "outlaw" => new Held([new("coin", 2)], []),
        "robber" => new Held([new("coin", 4), new("bandage", 2)], []),
        "deer" => new Held([new("venison", 2)], []),
        "wolf" => new Held([new("venom", 1)], []),
        "player" => new Held([new("bandage", 3)], []),
        _ => Held.Nothing,
    };

    /// <summary>How much room somebody takes, here or away.</summary>
    internal static BodySize BodyOf(ActorOrigin origin) => KindOf(origin) switch { "wolf" => Low, "deer" => Tall, _ => Person };

    // The maker: everyone from their origin, and then as they have changed.

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Changes? kept, string? notes)
    {
        Trade trade = new(KindOf(origin), origin.Kind == OriginKind.Born ? $"{origin.Name}-{origin.Seed}" : origin.Name);
        actor.Add(trade);
        actor.Add(new Body(BodyOf(origin)));
        actor.Add(new Side(kept?.Side ?? SideOf(trade.Kind)));
        StatsComponent numbers = ruleset.Numbers(trade.Kind);
        Needs.AddTo(numbers, trade.Kind);
        actor.Add(numbers);
        Condition.Give(actor, kept?.On, Ailments.Called, Needs.All);
        if (kept?.Health is double health) actor.Get<StatsComponent>().GetTrack(ruleset.Health).SetCurrent(health);
        Container pack = packs.Open(actor.Entity, kept?.Pack ?? StartingPack(origin));
        actor.Add(pack);
        // Everyone has a pack like the player's. In anyone else's one looks when they are dead.
        bool own = origin == PlayerOrigin;
        HoldsThings its = own ? new(Contents, pack, who) : new(Contents, pack, who) { Look = Searches, LookEmpty = FindsNothing };
        actor.Give(its);
        if (own) actor.Give(new PackUses(Contents, new Dressing(this)));
        its.Layout!.Restore(its, kept?.Laid);
        actor.Add(new Stride());
        actor.Add(new Doing());
        actor.Add(MindOf(trade, Ledger.WhereaboutsOf(who)?.With, actor.Get<Side>().Name));
        actor.Give(new Folk(this, who, IsPerson(who)));
    }

    public Changes? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Track health = actor.Get<StatsComponent>().GetTrack(ruleset.Health);
        HoldsThings its = Contents.PackOf(actor)!;
        Held pack = packs.ReadPiles(its.Container);
        string side = actor.Get<Side>().Name;
        Changes changes = new(health.Current < health.MaximumValue ? health.Current : null, pack.Equals(StartingPack(origin)) ? null : pack, side == SideOf(KindOf(origin)) ? null : side, Condition.Read(actor)) { Laid = its.Layout!.Write(its) };
        return changes == new Changes() ? null : changes;
    }

    public void Unmake(ActorId who, Actor actor)
    {
        // The count of their blows is worth keeping only with something else about them. Whoever is as they were to begin with
        // counts from the start again, and the dead count no more.
        if (Ledger.FateOf(who) is Fate.Dead or Fate.Removed || Read(who, actor, Ledger.OriginOf(who)) is null && Ledger.NotesOf(who) is null) blows.Remove(NameOf(who));
        packs.Close(actor.Get<Container>());
        pursuit.Forget(who.Value);
    }

    // Coming and going.

    public Ground GroundAt(in Spot spot) => near.Contains(spot.Place) ? Ground.Ready : Ground.Elsewhere;
    public bool Together(string place, string other) => true;

    public Spot? Room(ActorId who, in Spot nearby, BodySize body)
    {
        for (int ring = 0; ring < 6; ring++)
            for (int turn = 0; turn < Math.Max(1, ring * 6); turn++)
            {
                (float sin, float cos) = MathF.SinCos(turn * MathF.Tau / Math.Max(1, ring * 6));
                Vector3 at = nearby.Feet + new Vector3(sin, 0, cos) * (ring * .8f);
                if (!ground.Admits(Grid, at) || ring > 0 && ground.Walled(body, nearby.Feet, at)) continue;
                Roster.Near(nearby.Place, at, body.Radius, about);
                if (!about.Any(other => !other.Down && other.Id != who.Value)) return nearby with { Feet = at with { Y = ground.FloorUnder(at, .5f, 2) ?? at.Y } };
            }
        return null;
    }

    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) => Bodies.CatchUp(who, actor, lapse);

    // Harm.

    public TrackId Health => ruleset.Health;
    public bool Protects(ActorId who, ActorOrigin origin) => ruleset.Protects(origin);
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => 
        ruleset.WithoutHealth(actor.Get<Trade>().Kind, blow.By is ActorId by && Ledger.Knows(by) ? KindOf(Ledger.OriginOf(by)) : null);

    /// <summary>
    /// Daylight does nothing to anyone under a roof. Whoever has only just got up isn't struck, and what is in them already goes
    /// on, so that the same march costs the same before and after a defeat.
    /// </summary>
    public bool MayHurt(ActorId who, Actor actor, in Blow blow) =>
        blow.Cause == Ailments.Pallor.Name ? !(who == Player ? Hours.Roofed : actor.Has<OutOfSight>()) : Ailments.Is(blow.Cause) || !actor.Get<Condition>().Has(Ailments.Spared.Same);
    public bool GetsUp(ActorId who, Actor actor, Track health) => ruleset.Lacks(health) < 1e-6;

    // Bodies.

    /// <summary>Nothing heals while venom works. Otherwise everyone mends alike, but for the player, whose nights differ.</summary>
    public double Mends(ActorId who, Actor actor) =>
        actor.Get<Condition>().Has(Ailments.Venom.Same) ? 0 : ruleset.Mends(actor.Get<StatsComponent>().GetTrack(ruleset.Health), 1) * (who == Player ? Hours.Mending : 1);

    /// <summary>Everyone who has stamina gets their breath back alike, and the tired half as fast. The slow ones are the player's.</summary>
    public double Rate(ActorId who, Actor actor, GaugeKind gauge, double at) =>
        gauge == Needs.Stamina ? Needs.Breathes / (actor.Get<Condition>().Is(Needs.Weary) ? 2 : 1) : who == Player ? Hours.RateOf(gauge, at) : 0;

    public void Reached(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark)
    {
        if (mark == Needs.Winded) Tell("winded", who, why: "out");
        else Hours.Came(mark);
    }

    public void Recovered(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark)
    {
        if (mark == Needs.Cold) Tell("cold", who, why: "warm");
        if (mark == Needs.Starving) Bodies.EndAll(who, static effect => effect.Kind == Ailments.Hunger, Ending.CauseGone);
        if (mark == Needs.Weary) Tell("tired", who, why: "rested");
        if (mark == Needs.Winded) Tell("winded", who, why: "back");
    }

    public double? UpWith(ActorId who, Actor actor, Track health) => ruleset.Lacks(health) is double lacks ? health.Current + lacks : null;

    public void Began(ActorId who, Actor actor, Effect effect)
    {
        if (who == Player && effect.Kind == Ailments.Pallor) Tell("pallor", who, why: "begins");
    }

    /// <summary>The player notices when venom or the pallor has worn off, and what it has cost them.</summary>
    public void Ended(ActorId who, Actor actor, Effect effect, Ending why)
    {
        if (who == Player && effect.Kind == Ailments.Venom && why == Ending.RanOut) Tell("poison", who, much: Share(actor, effect.Taken));
        else if (who == Player && effect.Kind == Ailments.Pallor && why == Ending.RanOut) Tell("pallor", who, why: "over", much: Share(actor, effect.Taken));
        else if (who == Player && effect.Kind == Ailments.Smeared && why == Ending.RanOut) Tell("smear", who, why: "dry");
    }

    private double Share(Actor actor, double health) => health / actor.Get<StatsComponent>().GetTrack(ruleset.Health).MaximumValue;

    /// <summary>People hold it against whoever hurt them. A deer only runs.</summary>
    public void Hurt(ActorId who, Actor actor, in Blow blow, double lost)
    {
        if (blow.By is ActorId by && by != who && IsPerson(who) && Ledger.WhereaboutsOf(who)?.With != by && Ledger.FateIfKnown(by) == Fate.Alive && Sides.Of(who, by) == Attitude.Neutral)
            Ledger.Hold(who, by, Attitude.Hostile);
        if (blow.Cause == Teeth.Name) Bodies.Give(who, Ailments.Venom, lasts: Ailments.BiteLasts, by: blow.By);
        // What venom has taken is told when it wears off, and whoever is pale or starving knows it.
        if (Ailments.Is(blow.Cause)) return;
        if (HasRobbers) Hours.Tells(RobberOnTheMoor.Struck);
        string? striker = blow.By is ActorId one && Ledger.Knows(one) ? NameOf(one) : null;
        Tell("hit", who, striker, blow.Cause, much: Share(actor, lost), sound: striker is null ? null : "a blow", hurts: true);
        if (blow.By is ActorId giver && (blow.Cause == Sword.Name || blow.Cause == HardSword.Name || blow.Cause == Bow.Name)) PassOn(giver, who);
    }

    public void FateChanged(in FateChange change, Actor actor)
    {
        // A post is not filled again in the middle of things, but when the player comes back or time has passed.
        Changed.Add(change);
        if (HasRobbers) Hours.Tells(RobberOnTheMoor.Fell);
        Bodies.FateChanged(change, actor);
        Tell(change.Is switch { Fate.Down => "down", Fate.Alive => "up", _ => "death" }, change.Who, change.By is ActorId by && Ledger.Knows(by) ? NameOf(by) : null, change.Cause, sound: change.Is == Fate.Alive ? null : "a cry", hurts: change.Is != Fate.Alive);
        if (change is { Is: Fate.Alive, Was: Fate.Down } && change.Who == Player) Bodies.Give(change.Who, Ailments.Spared, lasts: Ailments.SparedFor);
        if (change.Who == Player) Hours.Became(change.Is, change.Is == Fate.Down ? "You are down." : "You are dead.");
    }

    // Minds.

    public void Sense(ActorId who, Actor actor, List<Seen> others)
    {
        Standing own = Roster.StandingOf(who);
        Roster.Near(own.Place, own.Middle, 16, seen);
        // Whoever travels with someone knows where they are, however far.
        if (Ledger.WhereaboutsOf(who)?.With is ActorId leader && Roster.PresenceOf(leader) != Presence.Away)
        {
            Standing with = Roster.StandingOf(leader);
            if (with.From(own.Middle) > 16) others.Add(new Seen(leader, Roster.InPlace(own.Place, with.Feet), false, Attitude.Friendly, with.Fate));
        }
        foreach (Standing other in seen.All)
        {
            if (other.Who == who || other.Fate == Fate.Dead) continue;
            Attitude feeling = Sides.Of(who, other.Who);
            bool clear = feeling == Attitude.Friendly || !ground.Barriers.Stops(Reaching.Look, own.Middle, other.Middle);
            // Steps carry twelve metres, and half as far through a wall.
            if (clear || other.From(own.Middle) < StepsCarry * ground.Barriers.Heard(other.Middle, own.Middle)) others.Add(new Seen(other.Who, Roster.InPlace(own.Place, other.Feet), clear, feeling, other.Fate));
        }
        // An arrow shows where it came from, and whoever it hit keeps an eye on that one for a while.
        if (!actor.TryGet(out IMind? mind) || mind is not Hunter hunter || hunter.LooksFor(Hours.Now) is not ActorId shooter || Roster.PresenceOf(shooter) == Presence.Away) return;
        Standing far = Roster.StandingOf(shooter);
        if (far.Fate == Fate.Dead) return;
        foreach (Seen one in others) if (one.Who == shooter) return;
        bool sees = far.From(own.Middle) < Bow.Reach && !ground.Barriers.Stops(Reaching.Look, own.Middle, far.Middle);
        if (sees || hunter.IsHurt) others.Add(new Seen(shooter, Roster.InPlace(own.Place, far.Feet), sees, Sides.Of(who, shooter), far.Fate));
    }

    public void Carry(ActorId who, Actor actor, in Wish wish, float seconds)
    {
        if (wish.Do is "go in" && Roster.PresenceOf(who) == Presence.Awake) Roster.Hide(who, "indoors");
        else if (wish.Do is "come out") Roster.Show(who);
        else if (wish.Do is string deed) Strikes.Begin(who, deed, wish.Look, wish.At);
        // The player's own body is moved by the Engine, not here.
        if (who == Player) return;

        Doing doing = actor.Get<Doing>();
        Walker walker = Roster.WalkerOf(who);
        Roster.Near(Roster.Where(who)!.Value.Place, walker.Feet, 3, about);
        ref PursuitMemory memory = ref actor.Get<Stride>().Memory;
        Trade trade = actor.Get<Trade>();
        float stride = (trade.Kind switch { "deer" => 5.2f, "wolf" => 6.4f, "raider" or "robber" or "outlaw" => 2.8f, _ => 3.2f }) * (wish.Pace <= 0 ? 1 : wish.Pace) * seconds;
        Gait gait = new(stride, seconds, Grids, 8192, step);
        WalkStep next;
        switch (wish.Way)
        {
            case Way.After when wish.At is ActorId after && Roster.PresenceOf(after) != Presence.Away:
                Standing target = Roster.StandingOf(after);
                Quarry quarry = new(after.Value, target.Feet, target.Body.Radius, Noticed: true, InSight: wish.Do is not null, target.From(walker.Feet with { Y = target.Middle.Y }));
                next = pursuit.Step(walker, ref memory, quarry, new PursuitOrder(PursuitMove.Chase, 1.1f) { TakesTurn = true }, gait).Walk;
                break;
            case Way.From:
                next = pursuit.Step(walker, ref memory, null, new PursuitOrder(PursuitMove.Flee, null) { Refuge = Refuge(actor.Get<Stride>(), walker.Feet, wish.Toward) }, gait).Walk;
                break;
            case Way.To:
                next = pursuit.Step(walker, ref memory, null, new PursuitOrder(PursuitMove.Flee, null) { Refuge = wish.Toward }, gait).Walk;
                break;
            case Way.Along when wish.Toward != Vector3.Zero:
                Vector3 along = Vector3.Normalize(wish.Toward);
                next = ways.Step(walker, new WalkRequest(walker.Feet + along, stride, seconds, Grids, 8192, step) { NoRoute = NoRoute.Wait, Straight = walker.Feet + along * stride });
                break;
            default:
                doing.Rest = Stance.Standing;
                return;
        }
        // A step nothing has checked is only for bodies that collide, and these are put where walking says.
        Vector3 feet = next.Kind is WalkKind.Straight or WalkKind.Stay ? walker.Feet : next.Feet;
        doing.Rest = feet == walker.Feet ? Stance.Standing : Stance.Walking;
        Roster.Walk(who, feet, wish.Look is Vector3 look ? Facing.Yaw(look, next.Yaw) : next.Yaw);
        Roster.Enter(who, VillageMap.PlaceAt(feet));
    }

    /// <summary>
    /// Somewhere to run to, away from a threat, that a way leads to. They keep to it until they are there or the threat has
    /// moved some way: chosen afresh every step, one choice could take back the step the last one made.
    /// </summary>
    private Vector3 Refuge(Stride stride, Vector3 from, Vector3 threat)
    {
        const float threatMoves = 3, there = .5f;
        if (stride.Refuge is var (to, was, until) && step < until && Vector3.Distance(threat, was) < threatMoves && (to == from || Vector3.Distance(to, from) > there)) return to;
        for (float far = 9; far > 2; far /= 2)
            for (int way = 0; way < Fleeing.Ways; way++)
            {
                Vector3 refuge = Fleeing.Refuge(from, threat, far, way);
                // Never towards the gate, where people are, nor to where only a long way round leads.
                if (refuge.Z >= -10 || !ground.Admits(Grid, refuge) || !ground.Routes(Grid, from, refuge, visited: 1024)) continue;
                stride.Refuge = (refuge, threat, step + 180);
                return refuge;
            }
        // Nowhere to go: they stand, and look again in half a second.
        stride.Refuge = (from, threat, step + 30);
        return from;
    }

    // Swings and shots.

    // The mark is at the player's eyes, so an arrow starts there.
    private static readonly PlayerTuning Eyes = new();
    internal static readonly Attack Sword = new("sword", 1.6f, .25f, .35f) { HalfArc = .8f }, HardSword = new("heavy sword", 1.6f, .45f, .55f) { HalfArc = .8f }, Hammer = new("hammer", 1.4f, .35f, .45f), Fists = new("fists", 1.2f, .2f, .3f),
        Teeth = new("teeth", 1.2f, .25f, .75f), Cudgel = new("cudgel", 1.5f, .5f, .8f), Knife = new("knife", 1.2f, .3f, .8f), Bow = new("bow", 40, .4f, .6f) { Speed = 26, Starts = Eyes.EyeHeight / Eyes.Height };

    private static Attack? AttackNamed(string name) => name switch
    {
        "sword" => Sword, "heavy sword" => HardSword, "hammer" => Hammer, "fists" => Fists, "teeth" => Teeth, "cudgel" => Cudgel, "knife" => Knife, "bow" => Bow, _ => null,
    };

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        string kind = actor.Get<Trade>().Kind;
        if (deed == "shoot" && kind is not ("player" or "guard")) refusal = "no bow";
        if (deed is "strike" or "strike-hard" or "shoot" && actor.Get<Condition>().Is(Needs.Winded)) refusal = Needs.Winded.Name;
        if (refusal is not null) return null;
        return (deed, kind) switch
        {
            ("shoot", "player" or "guard") => Bow,
            ("strike-hard", "player") => HardSword,
            ("strike", "wolf") => Teeth,
            ("strike", "player" or "guard" or "raider") => Sword,
            ("strike", "robber") => Cudgel,
            ("strike", "outlaw") => Knife,
            ("strike", _) => HasHammer(actor) ? Hammer : Fists,
            _ => null,
        };
    }

    internal bool HasHammer(Actor actor) => actor.TryGet(out Container? pack) && packs.Has(pack, "hammer");

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        if (attack.Speed > 0) shotSomeone.Add(who);
        if (who == Player) Met = met;
        string by = NameOf(who);
        int number = blows.GetValueOrDefault(by);
        // Of someone who has gone and left an arrow in the air there is nothing to count on for.
        if (Roster.PresenceOf(who) != Presence.Away) blows[by] = number + 1;
        if (ruleset.Hurts(attack.Name, KindOf(Ledger.OriginOf(met)), by, number) is double amount) return new Blow(amount, attack.Name, who);
        why = "by chance";
        Tell("miss", met, NameOf(who), attack.Speed > 0 ? "arrow" : attack.Name);
        return null;
    }

    /// <summary>At the controls a blow meets whoever is there but one's own company. Anyone else strikes only those they mean to.</summary>
    public bool Spares(ActorId who, ActorId met) => Sides.Of(who, met) is Attitude feeling && (who == Player ? feeling == Attitude.Friendly : feeling != Attitude.Hostile);

    // Posts.

    public ActorOrigin? StandIn(string post, ActorId missing) => missing == Keeper ? Cousin : null;

    void IPostRules.Changed(string post, ActorId? was, ActorId? now)
    {
        if (!near.Contains(VillageMap.Village)) return;
        Tell("post", now, was is ActorId before ? NameOf(before) : null, post);
        if (now == Ledger.Know(Cousin)) Roster.Belong(VillageMap.Village, [new Placing(Cousin, VillageMap.DayOf("cousin", Roster.Now).Spot)]);
        else if (was == Ledger.Know(Cousin)) Roster.Leave(Ledger.Know(Cousin));
    }
}
