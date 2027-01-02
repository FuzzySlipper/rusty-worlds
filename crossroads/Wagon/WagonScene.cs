using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Causeway;
using Crossroads.Flour;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Input;
using Rusty.Engine.Interaction;
using RustyWorlds.Reading;
using RustyWorlds.Questing;
using RustyWorlds.Conversing;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Flying;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Roads;
using RustyWorlds.Saving;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Wagon;

/// <summary>
/// The road to walk about on while a wagon goes along it. Take from it, stand in its way, put a log there, shove it, shut the gate
/// before it, shoot its driver, or walk off and lie down for a while: what it has when it arrives is what was left.
/// <para>As the causeway it is the same road with a small fight beside it (docs/far-fights.md).</para>
/// </summary>
internal sealed class WagonScene : IScene
{
    private const double LiesDownFor = 30;

    /// <summary>How many times as fast time can go on the morning of the downpour, so that nobody has to wait for the storm for twenty minutes.</summary>
    internal const int Hurries = 16;

    private static readonly (string Carter, Color Load)[] CartLoads = [(Downpour.Baker.Name, new(.72f, .45f, .20f, 1)), (Downpour.Mason.Name, new(.55f, .55f, .53f, 1))];
    private static readonly Dictionary<string, Color> Coats = new()
    {
        [WagonGame.Driver.Name] = new(.62f, .45f, .20f, 1), [FlourMap.Carter] = new(.62f, .45f, .20f, 1), [FlourMap.Smith] = new(.30f, .28f, .30f, 1), [Downpour.Baker.Name] = new(.80f, .76f, .66f, 1), [Downpour.Mason.Name] = new(.40f, .40f, .44f, 1), [Downpour.Scout.Name] = new(.22f, .30f, .16f, 1),
        [Downpour.Cook.Name] = new(.64f, .30f, .26f, 1), [Downpour.Porter.Name] = new(.46f, .36f, .24f, 1), [Downpour.Watchman.Name] = new(.18f, .22f, .34f, 1),
    };
    private static readonly Color Skin = new(.80f, .62f, .48f, 1), Drives = new(.62f, .45f, .20f, 1), Guards = new(.25f, .32f, .62f, 1), Gunner = new(.62f, .20f, .18f, 1), Clerk = new(.35f, .28f, .42f, 1), Storekeeper = new(.30f, .46f, .30f, 1), Factor = new(.16f, .17f, .22f, 1), Dead = new(.22f, .20f, .20f, 1), Arrow = new(.85f, .80f, .65f, 1);

    private const ulong FirstBody = 100_000;

    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly RosterThings everyone;
    private readonly double pace;
    private readonly int guards;
    private readonly CausewayStart? causeway;
    private readonly bool flour;
    private CharacterObstacle[] solid = [];
    private (ulong Doors, Placed? Wagon, Spot? First, Spot? Second, bool Tree) solidAt;

    // The two carts are nobody's thing, only something to walk into.
    private const ulong CartKey = 1ul << 50;
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private Hotbar? hotbar, own;

    // Only the downpour has a sky, and time in it that can be hurried.
    private readonly DownpourSky? sky;
    private readonly DaySky? daySky;
    private readonly DownpourThunder? thunder;

    /// <summary>How bright lightning has the land just now, from 0 to 1.</summary>
    internal float Flash => thunder?.Bright ?? 0;
    private bool hurries;

    internal WagonScene(Making making, WagonSave? saved = null, double pace = 1, int guards = 2, GateTimes gate = default, CausewayStart? causeway = null, bool flour = false)
    {
        if (flour) pace = FlourMap.Pace;
        (this.pace, this.guards, this.causeway, this.flour) = (pace, guards, causeway, flour);
        (IEngineContext engine, PlayTime play) = (making.Engine, making.Play);
        if (causeway?.Storm is not null) (sky, thunder) = (making.Own(new DownpourSky(engine)), making.Own(new DownpourThunder(engine)));
        if (flour) daySky = new DaySky(engine);
        world = making.World(flour ? FlourMap.Boxes : causeway?.Boxes ?? WagonMap.Boxes, sky: daySky, dark: sky is not null);
        bodies = new Bodies(engine, world, MoveTable.Read());
        Game = new WagonGame(engine, Session, play, saved, pace, guards, gate, causeway, sightings: causeway is null && !flour, flour);
        if (saved is null && causeway?.From is double from) Game.PassTo(from);
        if (saved is null && flour) Game.PassTo(FlourMap.Enters);
        everyone = new RosterThings(Game.Ledger, Game.Roster, Game.Player, WagonGame.Lying, (who, _) => new Thing(Game.NameOf(who), ThingKind.Someone, default, default))
        {
            Locations = Game.Locations,
        };
        Hotbar = saved?.Hotbar ?? (flour ? new HotbarState([new("rest", Much: 1)]) : new([new("rest", Much: LiesFor), new(Game.Note is null ? "shoot" : "follow")]));
        OwnCommands = saved?.OwnCommands;
        play.Takes("your attack", () => Game.Attacking);
        play.Takes("your arrow", () => Game.ArrowFlies, canAct: true);
        play.Holds("ground that is loading", () => Loads);
        play.Holds("travelling", () => Game.Travel.HoldsPlay);
        Spot start = Game.Roster.Where(Game.Player)!.Value;
        (PlayerFeet, PlayerYawDegrees) = (start.Feet, start.Yaw * 180 / MathF.PI);
    }

    internal WagonGame Game { get; }
    private double LiesFor => Game.Rain is null ? LiesDownFor : 300;

    public SpatialSession Session => world.Session;
    public WalkGround Ground => Game.Walkable;
    public WalkGrid Grid => Game.Grid;
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) => Game.Overlays(engine);
    public Inspector? Inspector => Game.Inspector;
    public StrikeLog? Blows => Game.Strikes.Log;
    public string PlaceAt(Vector3 feet) => PlayersPlace;
    public HourCame PassTo(double hour) => Game.PassTo(hour);
    public IReadOnlyList<string> Weathers => Game.Rain is null ? [] : DownpourSkies.Names;
    public string? Weather => Game.Rain?.Weather;
    public string? HaveWeather(string kind) => Game.Rain is Downpour rain ? rain.HaveWeather(kind) : "There is no weather here.";
    public string WeatherSays => Game.Rain is Downpour rain ? DownpourWords.Weather(rain, Game.Clock.Now) : "";
    public BodySize? BodyOf(ActorId who) => WagonGame.Person;
    public string PlayersPlace => Game.Locations.Of(Game.Player).PlaceName ?? Game.Roster.StandingOf(Game.Player).Place;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public (Uses, ActorId)? Usable => (Game.Uses, Game.Player);
    public Contents? Contents => Game.Contents;
    public void Opens(Search search) => Game.Search = search;
    public string About(in Lot lot) => $"weighs {WagonGoods.Weighs(lot.Item) * lot.Count}";
    public string Holds(bool own) => own ? Game.HowFull : "";
    public HotbarState Hotbar { get => hotbar?.Save() ?? field; }
    public HotbarState? OwnCommands { get => own?.Save() ?? field; }
    public void Opens(Hotbar hotbar, Hotbar ownCommands) => (this.hotbar, own) = (hotbar, ownCommands);
    public RadialPrompt? RadialPrompt => Game.Meetings.Offer is not null ? new RadialPrompt("Meeting", "Meet the wagon or pass") : null;
    public RadialPlace? UseRadial(Verb verb) => verb.Name == "take"
        ? new RadialPlace("Wagon", Place: 1, Words: "Take") { When = _ => Game.Search is { IsOpen: true } search && search.Inside.Count > 0 }
        : null;
    public bool Loads => Game.WaitsForGround || Game.Travel.HoldsLoading;
    public bool Keeps(string underWay) => underWay is "your attack" or "your arrow";
    public void Meanwhile() => Game.Meanwhile();
    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) => Game.MovesPlayer = to;
    public string? Held => Game.Ledger.FateOf(Game.Player) == Fate.Down ? "You are down, and can only look. Rest, and you will wake at the depot days later." : null;
    private WagonSave Save() => Game.Save() with { Hotbar = Hotbar, OwnCommands = OwnCommands };

    /// <summary>What the player's body meets beside the walls: the gate while it is shut, and the wagon.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            Placed? wagon = Game.Things.TryGet(WagonMap.Wagon, out Usable its) ? its.Placed : null;
            (Spot? first, Spot? second) = (Game.Rain?.CartOf(Downpour.Baker.Name), Game.Rain?.CartOf(Downpour.Mason.Name));
            bool tree = Game.Flour?.TreeLies == true;
            if (solidAt == (Game.Shut.Revision, wagon, first, second, tree)) return solid;
            solidAt = (Game.Shut.Revision, wagon, first, second, tree);
            List<CharacterObstacle> all = [];
            foreach (SpatialEntityCollider door in Game.Shut.Colliders.Span) Add(door.Entity, door.Min, door.Max);
            if (wagon is { } stands)
                foreach ((Vector3 min, Vector3 max) in stands.AsDoor(its.Actor.Entity.Value).Upright()) Add(its.Actor.Entity.Value, min, max);
            if (tree)
                foreach (Box part in (Box[])[FlourMap.Trunk, .. FlourMap.Crown]) Add(CartKey + 2 + (ulong)all.Count, part.Centre - part.Size / 2, part.Centre + part.Size / 2);
            Cart(CartKey, first);
            Cart(CartKey + 1, second);
            return solid = [.. all];

            void Cart(ulong key, Spot? at)
            {
                if (at is Spot cart)
                    foreach ((Vector3 min, Vector3 max) in new Placed(cart.Feet with { Y = 0 }, cart.Yaw, WagonMap.Cart).AsDoor(key).Upright()) Add(key, min, max);
            }

            void Add(ulong key, Vector3 min, Vector3 max) => all.Add(new CharacterObstacle(key, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), min, max, true, Vector3.Zero, Vector3.Zero));
        }
    }

    /// <summary>Nobody is set down in the wagon or in somebody else, though the ground there would carry them.</summary>
    public Landing Under(Vector3 eyes, BodySize body, float steepest) =>
        Landing.Under(Ground, body, eyes, Stage.Deepest, steepest) is var at && at.Stop == LandingStop.None && !Game.IsFree(Game.Player, at.Feet, body.Radius) ? at with { Stop = LandingStop.NoRoom } : at;

    public string Notice(Func<InputAction, string, string> key) => flour ? FlourWords.Notice(Game) : Game.Rain is not null ? DownpourWords.Notice(Game) : Game.Note is not null ? NoteWords.Notice(Game) :
        $"{(Game.Fight is null ? "" : $"{CausewayWords.Of(Game)}\n")}{(Game.Travel.IsActive ? $"{WagonWords.TravelOf(Game)} " : "")}{(Game.Meetings.Offer is not null ? $"{WagonWords.MeetingOf(Game)} " : "")}{(Game.Fight is null ? WagonWords.KnownOf(Game) : WagonWords.Of(Game))} The gate is {(Game.GateShut ? "shut" : "open")}. You carry {Game.Carries}.";

    public string Help(Func<InputAction, string, string> key) => flour ? FlourWords.Help(key) : Game.Rain is not null ? DownpourWords.Help(Game, key) : Game.Note is not null ? NoteWords.Help(key) :
        $"{(Game.Fight is null ? "The wagon takes grain along the road to a store behind a gate in a minute, whether or not you watch. Once it rounds the bend out of sight, the page keeps only what you last saw, read on the roadside post, or found of its tracks. You can take from it, stand in its way or put a log there, shove it off its road, shut the gate before it, and strike or shoot whoever leads it. " : "")}{key(Scenes.Keys.Use, $" uses what you point at: the wagon, a log, the lever by the gate, the store{(Game.Fight is null ? ", the roadside post" : "")}. ")}{key(Scenes.Keys.Pack, " shows what you carry. ")}{key(Scenes.Keys.Rest, " lies down for half a minute. ")}{key(Scenes.Keys.Strike, " strikes. ")}{key(Scenes.Keys.Shoot, " shoots.")} {(Game.Fight is null ? "The guards don't mind anything you do." : "The guards don't mind anything you do. The gunner does.")}".Trim();

    public void Look(Vector3 forward) => looking = forward;
    public void Reshape(BodySize player) => Game.Reshape(player);
    public void Step(float seconds, Vector3 playerFeet)
    {
        // Everybody else goes on so many steps meanwhile, and nobody skips anything.
        for (int i = hurries ? Hurries : 1; i > 0 && !Game.WaitsForGround; i--) Game.Step(seconds, playerFeet, looking);
        if (Game.Rain is Downpour rain) thunder!.Step(rain, Game.Clock.Now, seconds, playerFeet);
    }

    /// <summary>On a clear day one sees the woods on the horizon, and in a cloudburst not to the store.</summary>
    public float DrawnTo => daySky is not null ? 9000 : sky is null ? 120 : 12_000;
    public float Farthest => Game.Rain is Downpour rain ? DownpourSkies.Hides.Sees(rain.Here.Air) : float.PositiveInfinity;

    public void IsSeen(bool seen)
    {
        sky?.IsSeen(seen, Session);
        daySky?.IsSeen(seen);
        if (!seen) thunder?.Hush();
    }

    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;

    public string Place => flour ? Scenes.Keys.Flour : Game.Rain is not null ? Scenes.Keys.Downpour : Game.Note is null ? Scenes.Keys.Wagon : Scenes.Keys.Note;
    public IReadOnlyList<Key> Keys => flour ? WithJournal : Game.Note is null ? Armed : Unarmed;
    public (Quests, Clock)? Wanted => Game.Flour is FlourMorning its ? (its.Quests, Game.Clock) : null;
    public Journal? Journal => Game.Flour?.Journal;
    public ITalkViewRules? Talking => Game.Flour?.Asking;
    public void Talks(Func<string, bool> open)
    {
        if (Game.Flour is FlourMorning its) its.Asking.Opens = open;
    }
    public IReadOnlyList<DeveloperPage> Pages => pages ??= Game.Rain is null ? [] : [DownpourWords.Page(Game, () => hurries)];
    private DeveloperPage[]? pages;
    private static readonly Key[] Unarmed = [Key.Of(Scenes.Keys.Rest, new Asked("rest"))], WithJournal = [.. Unarmed, Key.Of(Scenes.Keys.Journal, new Asked(Notebook.OpenAction))], Armed = [Key.Of(Scenes.Keys.Strike, new Asked("strike")), Key.Of(Scenes.Keys.Shoot, new Asked("shoot")), .. Unarmed];

    public void Offer(Actions actions)
    {
        if (flour)
        {
            actions.Add(new("rest", "Rests for so many hours, which pass at once. Without a number it is one.", asked => Game.RestHours(asked.Much ?? 1))
            {
                Much = new("hours", 1, 24), Radial = new("Wagon", Place: 2, Words: "Rest an hour"), Refuses = _ => StillAtIt,
            });
            return;
        }
        // Nobody is hurt on the morning of the note.
        if (Game.Note is not null) actions.Add(new("follow", "Shows who knows what of the store, and from whom.", _ => Game.Tell("followed", Game.NameOf(Game.Player), why: string.Join('\n', Game.Note.Followed()))) { Radial = new("Wagon", Place: 3, Words: "Who knows of it") });
        else actions.Add(Attack("strike", "Strikes with your sword, at someone or straight ahead. Two strokes kill.", WagonGame.Sword));
        if (Game.Note is null) actions.Add(Attack("shoot", "Shoots an arrow, at someone or straight ahead. Whoever it hits dies of it a while later.", WagonGame.Bow, new("Wagon", Place: 3, Words: "Shoot")));
        actions.Add(new("rest", $"Lies down for so many seconds, which pass at once. Without a number it is {(Game.Rain is null ? "half a minute" : "five minutes")}.", asked => Game.Rest(asked.Much ?? LiesFor))
        {
            Much = new("seconds", 1, 600),
            Radial = new("Wagon", Place: 2, Words: "Rest"),
            // An arrow in the air would wait for a step of play, and the hours wouldn't.
            Refuses = _ => Game.Attacking ? new(RefusalKind.NotReady, "You are still at your last attack.") : Game.ArrowFlies ? new(RefusalKind.NotReady, "Your arrow is still in the air.") : StillAtIt,
        });

        if (Game.Fight is null && Game.Note is null && Game.Rain is null)
        {
            actions.Add(new("travel", "Travels along the 84 m road: forward [metres], back [metres], go [seconds], halt, wait <seconds>, resume, reverse, playback <speed>, or step-down.", DoTravel)
            {
                Plain = true,
                WhileHeld = true,
                On = ActsOn.AChoice,
                NeedsOne = true,
                Choices = () => ["forward", "back", "go", "halt", "wait", "resume", "reverse", "playback", "step-down"],
                Much = new("units", 0, 600),
                Refuses = RefuseTravel,
                Radial = new("Wagon", Place: 0, Words: "Travel")
                {
                    When = asked => asked.To is null || (Game.Travel.IsActive ? asked.To is not ("forward" or "back") : asked.To is "forward" or "back"),
                    ChoiceWords = choice => choice switch
                    {
                        "forward" => "Set out forward",
                        "back" => "Set out back",
                        "go" => "Travel on",
                        "halt" => "Halt travel",
                        "wait" => "Wait on road",
                        "resume" => "Resume travel",
                        "reverse" => "Turn back",
                        "playback" => "Playback speed",
                        "step-down" => "Step down",
                        _ => Radial.Humanize(choice),
                    },
                },
            });
            actions.Add(new("route", "Plans or follows multi-leg routes on the wagon road network: walker, wagon, rain <seconds>, deck-shut, deck-open, preview-store, preview-overlook, preview-start, to-store [choice], to-overlook [choice], or to-start [choice].", DoRoute)
            {
                Plain = true,
                WhileHeld = true,
                On = ActsOn.AChoice,
                NeedsOne = true,
                Choices = () => ["walker", "wagon", "rain", "deck-shut", "deck-open", "preview-store", "preview-overlook", "preview-start", "to-store", "to-overlook", "to-start"],
                Much = new("value", 0, 600),
                Refuses = RefuseRoute,
            });
            actions.Add(new("meeting", "Handles road meetings on the wagon road: meet, pass, watch [range], halt-wagon, go-wagon, ambush [range], off, or status.", DoMeeting)
            {
                Plain = true,
                WhileHeld = true,
                On = ActsOn.AChoice,
                NeedsOne = true,
                Choices = () => ["meet", "pass", "watch", "halt-wagon", "go-wagon", "ambush", "off", "status"],
                Much = new("metres", 0, 40),
                Refuses = RefuseMeeting,
                Radial = new("Meeting")
                {
                    When = asked => asked.To is null || (Game.Meetings.Offer is not null
                        ? asked.To is "meet" or "pass"
                        : asked.To is not ("meet" or "pass")),
                    ChoiceWords = choice => choice switch
                    {
                        "meet" => "Meet it",
                        "pass" => "Pass",
                        "watch" => "Watch for wagon",
                        "halt-wagon" => "Halt wagon",
                        "go-wagon" => "Let wagon go",
                        "ambush" => "Ambush on sight",
                        "off" => "Pass all",
                        "status" => "Meeting status",
                        _ => Radial.Humanize(choice),
                    },
                },
            });
        }

        if (Game.Rain is Downpour rain)
        {
            actions.Add(new("hurry", $"Has time go {Hurries} times as fast for everybody but you, or as it does.", _ => hurries = !hurries) { Plain = true });
            // For whoever wants to see and hear some without waiting. It comes from no storm, and hits nothing.
            actions.Add(new("lightning", "Has lightning strike so many metres ahead of you, to see and hear. It hits nothing. Without a number it is a kilometre off.", asked => came = thunder!.Trial(Game.Clock.Now, Game.Roster.StandingOf(Game.Player).Feet, looking, asked.Much ?? 1000))
            {
                Plain = true, Much = new("metres", 50, DownpourThunder.TrialsTo),
            });
            actions.Add(new("push", "Has somebody push the storm away to the north, or stop.", _ => came = rain.Push()) { Plain = true, Refuses = _ => rain.CantPush is string why ? new(RefusalKind.AgainstTheRules, why) : null });
        }

        PlayerAction Attack(string deed, string says, Attack with, RadialPlace? radial = null) => new(deed, says, asked => Game.Attack(deed, asked.Id is string id ? Game.Called(id) : null))
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => Game.Called(thing.Id) is ActorId who && Game.Ledger.FateOf(who) != Fate.Dead,
            Unfit = thing => thing.Kind == ThingKind.Someone ? $"{thing.Name} is dead already." : null,
            Reach = with.Reach,
            Takes = "your attack",
            Radial = radial,
            Refuses = _ => Held is string down ? new(RefusalKind.AgainstTheRules, down) : StillAtIt ?? (Game.Attacking ? new(RefusalKind.NotReady, "You are still at your last attack.") : null),
        };
    }

    // What came of pushing, lightning, or road travel that was asked for.
    private string? came;
    private bool steppedDownAsked;
    public string? CameOf(string action) => action switch
    {
        "push" or "lightning" => came,
        "hurry" => hurries ? $"Time goes {Hurries} times as fast." : "Time goes as it does.",
        "travel" or "meeting" => steppedDownAsked ? TravelStepDownOutcome() : came,
        "route" => came,
        _ => null,
    };

    private Refusal? RefuseTravel(Asked asked)
    {
        if (Game.Play.HeldBy is string why && why != "travelling") return new(RefusalKind.QuestionWaiting, $"The world is held by {why}.");
        string mode = asked.To!;
        if (mode is "forward" or "back")
        {
            if (Game.Travel.IsActive) return new(RefusalKind.AgainstTheRules, "You are already travelling.");
            if (Game.Travel.WhyNotGo() is string refused) return new(RefusalKind.NotReady, refused);
            if (StillAtIt is Refusal busy) return busy;
            if (asked.Much is double start && (start < 0 || start > Game.Road.Length))
                return new(RefusalKind.AgainstTheRules, $"Start metres must be between 0 and {Game.Road.Length:0}.");
            return null;
        }
        if (!Game.Travel.IsActive) return new(RefusalKind.AgainstTheRules, "You are not travelling.");
        if (Game.Travel.IsSteppingDown && mode != "step-down") return new(RefusalKind.NotReady, "You are stepping down.");
        if (mode is "resume" or "reverse" or "wait" && Game.Travel.WhyNotGo() is string blocked)
            return new(RefusalKind.AgainstTheRules, blocked);
        if (mode == "step-down" && Game.Meetings.Offer is { Forced: true } forced)
            return new(RefusalKind.AgainstTheRules, forced.Why);
        if (mode == "wait" && asked.Much is <= 0) return new(RefusalKind.AgainstTheRules, "Say how many seconds to wait.");
        if (mode == "resume" && Game.Travel.HasArrived) return new(RefusalKind.AgainstTheRules, "You have arrived. Reverse or step down.");
        return null;
    }

    private void DoTravel(Asked asked)
    {
        steppedDownAsked = false;
        RoadTravel travel = Game.Travel;
        switch (asked.To)
        {
            case "forward" or "back":
                RoadDirection direction = asked.To == "forward" ? RoadDirection.Forward : RoadDirection.Backward;
                came = travel.SetOut(Game.Road, direction, WagonGame.Speed / Game.Pace, asked.Much) ?? WagonWords.TravelOf(Game);
                if (travel.IsActive) Game.Search?.Close();
                break;
            case "go":
                TravelStep advanced = travel.Advance((asked.Much ?? 60) * Game.Pace);
                string extra = Game.Meetings.Offer is not null ? $" {WagonWords.MeetingOf(Game)}" : "";
                came = $"{WagonWords.TravelOf(Game)} ({advanced.Outcome}, +{Math.Round(advanced.Elapsed, 3)} s).{extra}";
                break;
            case "halt":
                travel.Halt("halted");
                came = WagonWords.TravelOf(Game);
                break;
            case "wait":
                double wait = (asked.Much ?? 10) * Game.Pace;
                if (travel.Wait(wait) is string waitRefused)
                {
                    came = Game.Meetings.Offer is not null ? $"{WagonWords.TravelOf(Game)} {WagonWords.MeetingOf(Game)}" : waitRefused;
                    break;
                }
                TravelStep waited = travel.Advance(wait);
                string waitExtra = Game.Meetings.Offer is not null ? $" {WagonWords.MeetingOf(Game)}" : "";
                came = $"{WagonWords.TravelOf(Game)} (waited {Math.Round(waited.Elapsed, 3)} s).{waitExtra}";
                break;
            case "resume":
                came = travel.Resume(out string? resumeRefused)
                    ? WagonWords.TravelOf(Game)
                    : Game.Meetings.Offer is not null ? $"{WagonWords.TravelOf(Game)} {WagonWords.MeetingOf(Game)}" : resumeRefused ?? WagonWords.TravelOf(Game);
                break;
            case "reverse":
                came = travel.Reverse() is string reverseRefused
                    ? Game.Meetings.Offer is not null ? $"{WagonWords.TravelOf(Game)} {WagonWords.MeetingOf(Game)}" : reverseRefused
                    : WagonWords.TravelOf(Game);
                break;
            case "playback":
                travel.Playback = asked.Much ?? 1;
                came = $"Playback speed is {travel.Playback:0.##}.";
                break;
            case "step-down":
                steppedDownAsked = true;
                string? refused = travel.StepDown();
                if (refused is not null) came = $"Could not step down: {refused}";
                break;
        }
    }

    private string TravelStepDownOutcome()
    {
        if (!Game.Travel.IsActive)
        {
            Spot at = Game.PlayerSpot;
            return $"You step down at ({at.Feet.X:0.##}, {at.Feet.Z:0.##}).";
        }
        if (Game.Travel.LastLanding is { } failed) return $"Could not step down: {failed.Why ?? failed.How.ToString()}.";
        return came ?? WagonWords.TravelOf(Game);
    }

    private Refusal? RefuseRoute(Asked asked)
    {
        if (Game.Play.HeldBy is string why && why != "travelling") return new(RefusalKind.QuestionWaiting, $"The world is held by {why}.");
        string cmd = asked.To!;
        if (cmd is "to-store" or "to-overlook" or "to-start")
        {
            if (Game.Travel.IsSteppingDown) return new(RefusalKind.NotReady, "You are stepping down.");
            if (Game.Travel.WhyNotGo() is string refused) return new(RefusalKind.NotReady, refused);
            if (!Game.Travel.IsActive && StillAtIt is Refusal busy) return busy;
        }
        return null;
    }

    private Refusal? RefuseMeeting(Asked asked)
    {
        if (Game.Play.HeldBy is string why && why != "travelling") return new(RefusalKind.QuestionWaiting, $"The world is held by {why}.");
        string cmd = asked.To!;
        if (cmd is "meet" or "pass")
        {
            if (Game.Meetings.Offer is null) return new(RefusalKind.AgainstTheRules, "No meeting offer is open.");
            if (cmd == "pass" && Game.Meetings.IsLanding) return new(RefusalKind.NotReady, "You are stepping down.");
            if (cmd == "pass" && Game.Meetings.Offer.Forced) return new(RefusalKind.AgainstTheRules, Game.Meetings.Offer.Why);
        }
        if (cmd is "halt-wagon" or "go-wagon" && Game.Way is null)
            return new(RefusalKind.AgainstTheRules, "There is no wagon on the road.");
        return null;
    }

    private void DoMeeting(Asked asked)
    {
        steppedDownAsked = false;
        switch (asked.To)
        {
            case "watch":
                Game.ConfigureMeetings(MeetingDecisionKind.Offer, asked.Much is > 0 ? asked.Much.Value : 4, enabled: true);
                came = "Watching for meetings on the road.";
                break;
            case "ambush":
                Game.ConfigureMeetings(MeetingDecisionKind.MeetNow, asked.Much is > 0 ? asked.Much.Value : 4, enabled: true);
                came = "Road contacts will step down immediately.";
                break;
            case "off":
                Game.ConfigureMeetings(MeetingDecisionKind.Pass, enabled: false);
                came = "Road contacts will pass without stopping.";
                break;
            case "meet":
                steppedDownAsked = true;
                string? refused = Game.Meetings.Meet();
                if (refused is not null) came = $"Could not meet: {refused}";
                break;
            case "pass":
                came = Game.Meetings.Pass() ? "You pass without stepping down." : Game.Meetings.Offer?.Why ?? "No meeting offer is open.";
                break;
            case "halt-wagon":
                Game.Journeys.SetSpeed(Game.Way!, 0);
                came = "The wagon halts.";
                break;
            case "go-wagon":
                Game.Journeys.SetSpeed(Game.Way!, WagonGame.Speed / Game.Pace);
                came = "The wagon goes on.";
                break;
            case "status":
                came = WagonWords.MeetingOf(Game);
                break;
        }
    }

    private void DoRoute(Asked asked)
    {
        steppedDownAsked = false;
        switch (asked.To)
        {
            case "walker":
                Game.ConfigureTravel(mode: TravelMode.Walker, enabled: true);
                came = "Travel mode is walker.";
                break;
            case "wagon":
                Game.ConfigureTravel(mode: TravelMode.Wagon, enabled: true);
                came = "Travel mode is wagon.";
                break;
            case "rain":
                double delay = (asked.Much ?? 10) * Game.Pace;
                double at = Math.Round(Game.Clock.Now + delay, RoadCourse.TimeDigits);
                Game.ConfigureTravel(actualRainAt: at, forecastRainAt: at, enabled: true);
                came = $"Rain scheduled in {Math.Round(delay, 3):0.###} s.";
                break;
            case "deck-shut":
                Game.SetGate(shut: true, byHand: true);
                Game.ConfigureTravel(knowsGateShut: false);
                came = "Deck closed (unannounced).";
                break;
            case "deck-open":
                Game.SetGate(shut: false, byHand: true);
                Game.ConfigureTravel(knowsGateShut: false);
                came = "Deck opened.";
                break;
            case "preview-store" or "preview-overlook" or "preview-start":
                string target = asked.To["preview-".Length..];
                RouteChoices choices = Game.PreviewRoutes(target);
                came = WagonWords.RoutesOf(target, choices);
                break;
            case "to-store" or "to-overlook" or "to-start":
                string goal = asked.To["to-".Length..];
                int index = asked.Much is double n ? Math.Max(0, (int)Math.Round(n) - 1) : 0;
                string? problem = Game.TravelByRoute(goal, index);
                if (Game.Travel.IsActive) Game.Search?.Close();
                came = problem ?? WagonWords.TravelOf(Game);
                break;
        }
    }

    private Refusal? StillAtIt => Game.Uses.Busy(Game.Player) ? new(RefusalKind.NotReady, "You are still at something else.") : null;

    public bool HasLiveBody => Game.Locations.HasLiveBody(Game.Player);

    public void About(List<Thing> things)
    {
        if (!HasLiveBody) return;
        things.AddRange(WagonWords.Places);
        if (Game.Fight is not null) CausewayWords.About(Game, things);
        Game.Things.About(things, Game.Locations.Of(Game.Player));
        everyone.About(things);
    }

    public void Describe(string id, List<Fact> facts)
    {
        Game.Things.Describe(id, facts);
        if (Game.Fight is SmallFight fight) CausewayWords.Describe(fight, id, facts);
        if (Game.Rain is Downpour rain) DownpourWords.Describe(rain, id, facts);
    }

    public void Here(List<Fact> facts)
    {
        facts.Add(new Fact("carries", Game.Carries, $"you carry {Game.Carries}"));
        if (flour) FlourWords.Here(Game, facts);
        else if (Game.Fight is null)
        {
            SightingRecord? known = Game.Sightings.Best("player", WagonMap.Wagon).Goes;
            facts.Add(new Fact("wagon", known?.Kind.ToString().ToLowerInvariant() ?? "unknown", WagonWords.KnownOf(Game).TrimEnd('.')));
        }
        // Of what is far away the player knows only what they see.
        else CausewayWords.Here(Game, facts);
        if (Game.Travel.IsActive) facts.Add(new Fact("travel", (int)Math.Round(Game.Travel.Metres!.Value), WagonWords.TravelOf(Game).TrimEnd('.')));
        if (Game.Meetings.Offer is not null) facts.Add(new Fact("meeting", Game.Meetings.Offer.OtherId, WagonWords.MeetingOf(Game).TrimEnd('.')));
        if (Game.Rain is Downpour rain) DownpourWords.Here(rain, Game.Clock.Now, facts);
        if (Held is not null) facts.Add(new Fact("down", true, "you are down"));
    }

    public void HappenedSince(long number, List<Happening> happenings)
    {
        Game.HappenedSince(number, happenings);
        // Each keeps its number, and is nothing that anybody notices.
        for (int i = 0; i < happenings.Count; i++)
            if (Game.Missed(happenings[i]) || Game.Unseen(happenings[i])) happenings[i] = new(happenings[i].Number, happenings[i].At, "missed") { Who = "" };
    }
    public string Say(Happening known) => (flour ? FlourWords.Say(known) : null) ?? WagonWords.Say(known);
    public long Happened => Game.Happened;

    public void Publish()
    {
        ulong id = 1;
        bodies.SeenFrom = seenFrom ?? Game.Roster.StandingOf(Game.Player).Feet;
        (Box leaf, float swung) = WagonMap.LeafAt(Game.GateFar);
        world.Draw(id++, leaf, swung);
        world.Draw(id++, WagonMap.Bracket);
        world.Draw(id++, WagonMap.HandleAt(Game.GateShut));
        Load(WagonMap.Bin.Centre with { Y = WagonMap.Bin.Centre.Y + WagonMap.Bin.Size.Y / 2 }, 0, WagonMap.Bin.Size, Game.InTheStore, flour ? WagonMap.Cloth : WagonMap.Grain);
        if (flour) DrawFlour();
        else if (Game.Fight is null)
        {
            if (Game.Sighting.Knowledge.Of(WagonSightings.Dispatch, Game.Clock.Now).Count > 0)
                world.Draw(id++, WagonSightings.DispatchPaper, 0);
            if (Game.Sighting.HasVisibleBendTracks(Game.Clock.Now))
                foreach (Box rut in WagonSightings.BendTrackBoxes) world.Draw(id++, rut, 0);
        }
        if (Game.Fight is not null) CausewayLook.Draw(Game, (box, turned) => world.Draw(id++, box, turned));
        if (Game.Things.TryGet(WagonMap.Wagon, out Usable wagon)) DrawWagon(wagon.Placed.At, wagon.Placed.Turn);
        // From the ridge the wagon is seen far away too, where it is only on its road.
        else if (Game.Fight is not null && Game.WagonFarAway is { } far) DrawWagon(far.Feet with { Y = 0 }, far.Yaw);

        if (Game.Rain is Downpour rain)
        {
            DownpourMap.Draw([.. rain.Marks.Select(one => (one.Trace.What, one.Left))], (box, turned) => world.Draw(id++, box, turned));
            foreach ((string carter, Color load) in CartLoads)
                if (rain.CartOf(carter) is Spot cart)
                {
                    DrawCart(cart.Feet with { Y = 0 }, cart.Yaw);
                    Load((cart.Feet with { Y = 0 }) + Vector3.UnitY * .9f, cart.Yaw, WagonMap.CartSize, 9, load);
                    // Far from the player nobody has a body, but a cart that is seen has somebody before it.
                    ActorId drives = Game.Of(ActorOrigin.Named(carter));
                    if (Game.Roster.PresenceOf(drives) != Presence.Away || !Game.Journeys.TryGet(carter, out _)) continue;
                    Vector3 before = (cart.Feet with { Y = 0 }) + Facing.Forward(cart.Yaw) * WagonGame.Trace;
                    if (!bodies.Show(FirstBody + drives.Value, carter, Move.Stand, before, cart.Yaw, Game.Clock.Played)) world.Draw(id++, new Box(before + Vector3.UnitY * .87f, new(.45f, 1.75f, .45f), Drives), cart.Yaw);
                }
            DownpourMap.DrawTree(rain.TreeIsSplit, (box, turn) => world.Draw(id++, box, turn));
            // While the world stands still no flash stands with it.
            bool goes = Game.Play.Goes;
            Vector3 feet = Game.Roster.StandingOf(Game.Player).Feet;
            if (goes) thunder!.Draw((box, turn) => world.Draw(id++, box, turn));
            thunder!.Light(goes);
            sky!.Show(rain.Skies, rain.Changed, Game.Clock.Now, (goes ? Game.Play.Speed : 0) * (hurries ? Hurries : 1), feet, thunder.InClouds, thunder.Bright);
        }

        void DrawFlour()
        {
            daySky!.IsHour(FlourMap.HourOf(Game.Clock.Now));
            FlourMorning its = Game.Flour!;
            if (its.TreeLies)
            {
                world.Draw(id++, FlourMap.Trunk);
                foreach (Box leaves in FlourMap.Crown) world.Draw(id++, leaves);
            }
            else world.Draw(id++, FlourMap.Aside);
            for (int i = 0; i < its.Loaves; i++)
                world.Draw(id++, new Box(new(50.85f + i % 7 * .3f, FlourMap.Table.Centre.Y + FlourMap.Table.Size.Y / 2 + .06f, FlourMap.Table.Centre.Z - .13f + i / 7 * .26f), new(.22f, .12f, .16f), FlourMap.Crust));
        }

        void DrawWagon(Vector3 at, float yaw)
        {
            DrawCart(at, yaw);
            Load(at + Vector3.UnitY * .9f, yaw, WagonMap.CartSize, Game.OnTheWagon, flour ? WagonMap.Cloth : WagonMap.Grain);
        }

        void DrawCart(Vector3 at, float yaw)
        {
            Vector3 ahead = Facing.Forward(yaw), aside = new(-ahead.Z, 0, ahead.X), size = WagonMap.CartSize;
            Draw(new Vector3(0, .65f, 0), new(size.X, .5f, size.Z), WagonMap.Timber);
            Draw(new Vector3(0, .55f, size.Z / 2 + .4f), new(.08f, .08f, .8f), WagonMap.Pale);
            foreach (float side in (ReadOnlySpan<float>)[-1, 1])
                foreach (float end in (ReadOnlySpan<float>)[-1, 1]) Draw(new Vector3(side * .55f, .3f, end * .55f), new(.1f, .6f, .6f), WagonMap.Iron);

            void Draw(Vector3 off, Vector3 box, Color color) => world.Draw(id++, new Box(at + aside * off.X + ahead * off.Z + Vector3.UnitY * off.Y, box, color), yaw);
        }
        foreach (string lying in Game.Things.Lying)
            if (Game.Things.TryGet(lying, out Usable one))
            {
                bool log = one.Placed.Shape == WagonMap.LogShape;
                Vector3 size = log ? WagonMap.LogSize : WagonMap.SackSize;
                world.Draw(id++, new Box(one.Placed.At + Vector3.UnitY * (size.Y / 2), size, log ? WagonMap.Pale : WagonMap.Cloth), one.Placed.Turn);
            }
        foreach (ActorId who in Game.Roster.Here)
        {
            if (who == Game.Player) continue;
            Standing one = Game.Roster.StandingOf(who);
            string name = Game.NameOf(who);
            bool lies = one.Fate != Fate.Alive;
            if (bodies.Show(FirstBody + who.Value, name, lies ? Move.Lie : Game.Fight?.IsLifting(name) == true ? Move.Raise : Move.Stand, one.Feet, lies ? one.Yaw + MathF.PI : one.Yaw, Game.Clock.Played)) continue;
            Color color = Coats.TryGetValue(name, out Color coat) ? coat : name == SmallFight.Gunner.Name ? Gunner : name == CausewayMap.Clerk ? Clerk : name == ClerksNote.Storekeeper.Name ? Storekeeper : name == ClerksNote.Factor.Name ? Factor : Guards;
            (float wide, float tall) = (one.Body.Radius * 1.5f, one.Body.Height);
            if (lies)
            {
                world.Draw(id++, new Box(one.Feet + Vector3.UnitY * .15f, new(wide, .3f, tall), Dead), one.Yaw);
                continue;
            }
            world.Draw(id++, new Box(one.Middle, new(wide, tall, wide), color), one.Yaw);
            // A face, so that it can be seen which way they look.
            world.Draw(id++, new Box(one.Feet + Facing.Forward(one.Yaw) * wide * .5f + Vector3.UnitY * (tall - .15f), new(wide * .6f, .18f, .12f), Skin), one.Yaw);
        }
        foreach (Shot shot in Game.Strikes.Shots) world.Draw(id++, new Box(shot.At, new(.05f, .05f, .7f), Arrow), Facing.Yaw(shot.Way));
        world.Publish();

        // A sack for each, in rows of four with room for the next.
        void Load(Vector3 top, float yaw, Vector3 on, ulong many, Color of)
        {
            Vector3 ahead = Facing.Forward(yaw), aside = new(-ahead.Z, 0, ahead.X);
            float step = MathF.Min(on.X, on.Z) / 3;
            for (ulong i = 0; i < many; i++)
                world.Draw(id++, new Box(top + aside * ((i % 3 - 1f) * step) + ahead * ((i / 3 % 4 - 1.5f) * step) + Vector3.UnitY * (.1f + i / 12 * .22f), new(step * .8f, .2f, step * .8f), of), yaw);
        }
    }

    public JsonObject Observe()
    {
        Journey? way = Game.Way;
        return new()
        {
            ["now"] = Math.Round(Game.Clock.Now, 3),
            ["wagon"] = way is null ? null : new JsonObject
            {
                ["metres"] = Math.Round(way.At(Game.Clock.Now), 3), ["inPlay"] = way.InPlay, ["held"] = way.Held is { } held ? $"{held.Kind} {held.By}" : null, ["next"] = way.Next,
                ["people"] = new JsonArray([.. way.People.Select(who => (JsonNode)Game.NameOf(who))]),
            },
            ["travel"] = !Game.Travel.IsActive ? null : new JsonObject
            {
                ["metres"] = Math.Round(Game.Travel.Metres!.Value, 3),
                ["direction"] = Game.Travel.Course!.Value.Direction.ToString(),
                ["phase"] = Game.Travel.Phase.ToString(),
                ["held"] = Game.Travel.Held is { } travelHeld ? $"{travelHeld.Kind} {travelHeld.By}" : null,
                ["steppingDown"] = Game.Travel.IsSteppingDown,
                ["lastLanding"] = Game.Travel.LastLanding?.How.ToString(),
            },
            ["meeting"] = Game.Meetings.Offer is { } offer ? new JsonObject
            {
                ["phase"] = Game.Meetings.Phase.ToString(),
                ["other"] = offer.OtherId,
                ["at"] = Math.Round(offer.At, 3),
                ["forced"] = offer.Forced,
            } : Game.MeetingSetup.Enabled ? new JsonObject
            {
                ["mode"] = Game.MeetingSetup.Mode.ToString(),
                ["range"] = Game.MeetingSetup.Range,
            } : null,
            ["sighting"] = Game.Sightings.Best("player", WagonMap.Wagon).Goes is not { } sighted ? null : new JsonObject
            {
                ["kind"] = sighted.Kind.ToString(),
                ["eventAt"] = Math.Round(sighted.EventAt, 3),
                ["learnedAt"] = Math.Round(sighted.LearnedAt, 3),
                ["how"] = sighted.How.ToString(),
                ["began"] = sighted.Began,
                ["from"] = sighted.From,
                ["sure"] = sighted.Sure.ToString(),
                ["heading"] = sighted.Where is Spot sw ? WagonSightings.HeadingName(sw.Yaw) : null,
            },
            ["fight"] = Game.Fight is null ? null : AsJson.Seen(Game.Fight.Now),
            ["note"] = Game.Note is null ? null : JsonSerializer.SerializeToNode(Game.Note.Now, AsJson.Whole),
            ["timesAsFast"] = Game.Rain is null ? null : hurries ? Hurries : 1,
            ["rain"] = Game.Rain is null ? null : JsonSerializer.SerializeToNode(Game.Rain.Now, AsJson.Whole),
            ["flour"] = Game.Flour is null ? null : JsonSerializer.SerializeToNode(Game.Flour.Now, AsJson.Whole),
            ["onTheWagon"] = Game.OnTheWagon,
            ["inTheStore"] = Game.InTheStore,
            ["gate"] = Game.GateShut ? "shut" : "open",
            // What lies in each place of the pack.
            ["pack"] = Game.InPlaces,
            ["things"] = AsJson.Seen(Game.Things.Read()),
            ["people"] = new JsonArray([.. Game.Now().Select(one => (JsonNode)one)]),
            ["happened"] = Game.Happened,
            ["outcome"] = Game.Happenings is [.., Happening last] ? Say(last) : "",
            ["warned"] = new JsonArray([.. Game.Warned.Select(one => (JsonNode)one)]),
        };
    }

    public string Everything() => $"{Observe().ToJsonString()} {JsonSerializer.Serialize(Save(), AsJson.Whole)}";

    /// <summary>The road from what a save of it has, by way of its text, as after leaving the game and coming back.</summary>
    public Func<Making, IScene> Kept()
    {
        string text = Written();
        return making => new WagonScene(making, JsonSerializer.Deserialize<WagonSave>(text, AsJson.Whole), pace, guards, causeway: causeway, flour: flour);
    }

    public string Written() => JsonSerializer.Serialize(Save(), AsJson.Whole);

    /// <summary>The gunner's blow comes by the clock and not by an attack, so nothing else tells of it. An autosave also waits for a blow or an arrow.</summary>
    public void SavesItself(Autosave autosave, Action<string> before)
    {
        autosave.NotWhile("a blow", () => Game.Fight?.Now.BlowFalls is not null || Game.Attacking);
        autosave.NotWhile("an arrow", () => Game.Strikes.Shots.Length > 0);
    }

    internal static Func<Making, IScene> From(string text, CausewayStart? causeway = null, bool flour = false)
    {
        WagonSave saved = JsonSerializer.Deserialize<WagonSave>(text, AsJson.Whole)!;
        return making => new WagonScene(making, saved, causeway: causeway, flour: flour);
    }

    public void Dispose()
    {
        thunder?.Dispose();
        sky?.Dispose();
        world.Dispose();
    }
}
