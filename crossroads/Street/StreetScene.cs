using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Cubes;
using Crossroads.Player;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Reading;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>The street to walk about in. E does everything that can be done here.</summary>
internal sealed class StreetScene : IScene
{
    private static readonly Color Skin = new(.80f, .62f, .48f, 1), Fur = new(.70f, .36f, .14f, 1), Keeper = new(.60f, .28f, .50f, 1), Neighbour = new(.50f, .52f, .34f, 1), Traveller = new(.30f, .34f, .46f, 1), Hound = new(.24f, .19f, .15f, 1), Coat = new(.20f, .26f, .42f, 1), Flame = new(1, .86f, .55f, 1);

    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly RosterThings everyone;
    private readonly Swing legs = new();
    private const ulong FirstBody = 100_000;
    private CharacterObstacle[] shut = [];
    private ulong? shutAt;
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3? seenFrom;

    // What there is to the night, when the player has to get past it.
    private readonly Action<Func<Making, IScene>, string>? switchScene;
    private readonly NightLights? lights;
    private readonly NightPanel panel = new();
    private Vector3 feet;
    private BodySize? size;
    private (string To, string Says) answer;

    internal StreetScene(Making making, StreetSave? saved = null, bool night = false)
    {
        switchScene = making.Switch;
        // The night has things of its own, and no models for them yet.
        CubeScene? cubes = night ? null : new(making.Engine, making.Drawn, StreetMap.InCubes, StreetMap.AlsoInCubes);
        world = making.World(night ? StreetMap.AtNight : StreetMap.DayBoxes, dark: night, cubes: cubes);
        bodies = new Bodies(making.Engine, world, MoveTable.Read());
        if (night) lights = making.Own(new NightLights(making.Engine));
        Street = new Street(making.Engine, Session, making.Play, saved, night);
        everyone = new RosterThings(Street.Ledger, Street.Roster, Street.Player, Street.Lying, (who, _) => new Thing(Street.NameOf(who), ThingKind.Someone, default, default));
        Hotbar = saved?.Hotbar ?? new([.. new Asked?[4], new("eat", "apple"), new("pack")]);
        OwnCommands = saved?.OwnCommands;
        Spot start = Street.Roster.Where(Street.Player)!.Value;
        (PlayerFeet, PlayerYawDegrees) = (start.Feet, start.Yaw * 180 / MathF.PI);
        feet = PlayerFeet;
        Street.UpdatePlayerGaze(Eyes, looking, feet);
        Keys = night
            ? [Key.Of(Scenes.Keys.Journal, new Asked(Notebook.OpenAction))]
            : [Key.Of(Scenes.Keys.Journal, new Asked(Notebook.OpenAction)), Key.Of(Scenes.Keys.ThrowCarried, new Asked("throw"))];
        Pages = Night is Night tonight ? [NightPage(tonight)] : [cubes!.Page, StealingPage()];
    }

    internal Street Street { get; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground => Street.Ground;
    public WalkGrid Grid => Street.Grid;
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) => Street.Overlays(engine);
    public void Draws(Overlays drawn) => overlays = drawn;
    private Overlays? overlays;

    /// <summary>The overlay that shows what each has taken in. The night has it on its own page as well, because it is there to be tried with that.</summary>
    private const string Taken = "noticing";
    private bool Heads => overlays?.On.Contains(Taken) == true;
    public Inspector? Inspector => Street.Inspector;
    public Minds? Minds => Street.Minds;
    public string PlaceAt(Vector3 feet) => PlayersPlace;
    public BodySize? BodyOf(ActorId who) => Street.BodyOf(Street.Ledger.OriginOf(who));
    public string PlayersPlace => Street.Roster.StandingOf(Street.Player).Place;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public (Uses, ActorId)? Usable => (Street.Uses, Street.Player);
    public (Func<bool> IsCarrying, string PlaceAction)? Carrying => Street.Carrying is null ? null : (() => Street.IsCarryingPlayer, "place");
    public Contents? Contents => Street.Contents;
    public string Said(double at) => Street.Tales.When(at);
    public void Opens(Search search) => Street.Search = search;

    // The first row of the pack lies on the hotbar, as Wandering has it. After that come a thing by its name and an action.
    public HotbarState Hotbar { get => Street.Hotbar?.Save() ?? field; }
    public HotbarState? OwnCommands { get => own?.Save() ?? field; }
    public void Opens(Hotbar hotbar, Hotbar ownCommands) => (Street.Hotbar, own) = (hotbar, ownCommands);
    public int OfThePack => 4;
    public IReadOnlyList<RingLine> OnTheRing => Night is not null ? [new("Why?", new("why")), new("What each has taken in", new("heads"))] : [new("Your journal", new(Notebook.OpenAction)), new("Eat an apple", new("eat", "apple"))];
    private Hotbar? own;
    public bool PackHasPlaces => true;
    public IReadOnlyList<Key> Keys { get; }
    public IReadOnlyList<DeveloperPage> Pages { get; }

    private Night? Night => Street.Night;

    /// <summary>At night one goes more slowly, and crouched more slowly still, or everybody would crouch all the time.</summary>
    public PlayerTuning Body(PlayerTuning usual) => Night is null ? usual : AtNight;
    private static readonly PlayerTuning AtNight = new() { Speed = 3.2f, CrouchedSpeed = 1.5f };
    public Journal Journal => Street.Journal;
    public void Shows(Func<string, bool> text) => Street.Shows = text;
    private StreetSave Save() => Street.Save() with { Hotbar = Hotbar, OwnCommands = OwnCommands };
    public string Say(in Lot lot) => Street.Say(lot);
    public string About(in Lot lot) => Street.About(lot);
    public string Holds(bool own) => own ? Street.HowFull : "";
    public string Notice(Func<InputAction, string, string> key) => Night is not null ? NightNotice(Night) : $"{StreetWords.Time(Street.Hours.Hour)}. You carry {Street.Carries(Street.Player)}.{(Street.CarriedByPlayer is not null ? " In your hands: a crate." : "")}{(Street.Waiting.Length > 0 ? $" {Street.Waiting}" : "")}";
    public string Help(Func<InputAction, string, string> key) => Night is not null
        ? $"{(Street.HasBread(Street.Player) ? "Back to your straw with the loaf, and sleep. " : "Get a loaf from the shelf in the shop, over the counter behind the shutter, and back to your straw. ")}{key(Scenes.Keys.Use, " uses what you point at. Hold it to see everything you can do. ")}{key(Scenes.Keys.Pack, " shows what you carry.")}".Trim()
        : $"{key(Scenes.Keys.Use, " uses what you point at, lifts crates, and puts down what you carry. Hold it to see everything you can do. ")}{key(Scenes.Keys.ThrowCarried, " throws what you carry. ")}{key(Scenes.Keys.Pack, " shows what you carry.")} What lies about in the street goes into the box at the inn each morning.".Trim();
    private string NightNotice(Night night) => string.Concat(
        $"{StreetWords.Time(Street.Hours.Hour)}{(night.Rain ? ", and it rains" : "")}. ",
        !night.IsNight ? "It is morning. " : Street.HasBread(Street.Player) ? "You have a loaf. " : "The bell has rung, and nobody may be out. ",
        night.Caught > 0 ? $"You were caught {(night.Caught == 1 ? "once" : $"{night.Caught} times")}. " : "").TrimEnd();

    /// <summary>What there is to try out of stealing and witnesses by day, in the developer menu.</summary>
    private DeveloperPage StealingPage() => new("stealing", "Stealing & night", page =>
    {
        page.Switch("Night stealth (after the bell)", false, "words.do night", "words.do day", "Switches the street to night stealth with a patrolling watchman, sleeping keeper, and guard dog.");
        page.Switch("Stop when caught (Prevented)", Street.DiscoveryPolicy == DiscoveryPolicy.Prevented, PageLines.Command("words.do", "stealing prevented"), PageLines.Command("words.do", "stealing witnessed"), "When on, a witness stops the transfer; when off, goods transfer marked and witnesses record the deed.");
        page.Button("Watchman tells the keeper", PageLines.Command("words.do", "stealing tell"), "Passes what the watchman knows about you to the shopkeeper through Knowledge.");
        page.Under("Stall and pack");
        page.Says(Street.StallSummary());
        page.Under("Who knows what");
        page.Says(Street.WitnessSummary());
    });

    /// <summary>What there is to try out at night, in the developer menu.</summary>
    private DeveloperPage NightPage(Night night) => new("night", "The night", page =>
    {
        page.Switch("Night stealth (after the bell)", true, "words.do night", "words.do day", "Returns to the daytime street.");
        page.Switch("What each has taken in", Heads, "words.do heads", "words.do heads", "Over each head, how much of you.");
        page.Switch("A mark at the edge of the picture", night.Marks, "words.do marks", "words.do marks", "It shows from which side somebody gets uneasy.");
        page.Switch("Rain", night.Rain, "words.do rain", "words.do rain", "It drowns steps.");
        page.Switch("Say why on the picture", panel.Why, "words.do why", "words.do why");
        page.Switch("Say who knows what on the picture", panel.Follows, "words.do follow", "words.do follow");
        page.Under("Why somebody noticed you");
        page.Says(night.LastWhy);
        page.Under("How it stands with each of them now");
        foreach (string who in Night.People) page.Says(night.WhyNot(who));
        page.Under("Who knows what by now");
        page.Says(night.Followed());
    });

    public string Panel => Night is null || flown ? "" : panel.Write(Night, Eyes, looking);
    private Vector3 Eyes => feet + Vector3.UnitY * ((size?.Height ?? AtNight.Height) - AtNight.EyeBelowTop);
    private bool flown;
    public void SeenFrom(Vector3? eyes) => (flown, seenFrom) = (eyes is not null, eyes);
    public string? CameOf(string action) => action == answer.To ? answer.Says : null;

    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to)
    {
        if (Night is not null) Night.BringsHome = () => home = () => to(StreetMap.AtHome, -MathF.PI / 2);
    }
    // They are set down once the step is over, in which somebody took them by the arm.
    private Action? home;

    public void Offer(Actions actions)
    {
        if (Street.Carrying is Carrying carrying)
        {
            _ = new CarryActions(
                actions,
                carrying,
                Street.Player,
                () => Street.HandOf(Street.Player),
                tell: why => Street.Tell("said", Street.NameOf(Street.Player), why),
                releaseRadial: new RadialPlace("Carry", Words: "Let go") { When = _ => Street.IsCarryingPlayer });
        }
        actions.Add(new("night", "Switches the street to night stealth after the bell.", _ =>
        {
            if (Night is not null) answer = ("night", "It is already night in the street.");
            else if (switchScene is not null) switchScene(m => new StreetScene(m, night: true), "The street after the bell");
            else answer = ("night", "Night stealth can't be switched here.");
        }) { Plain = true, WhileHeld = true });
        actions.Add(new("day", "Switches the street back to daytime.", _ =>
        {
            if (Night is null) answer = ("day", "It is already day in the street.");
            else if (switchScene is not null) switchScene(m => new StreetScene(m, night: false), "The street by day");
            else answer = ("day", "Daytime can't be switched here.");
        }) { Plain = true, WhileHeld = true });
        if (Night is null)
        {
            actions.Add(new("stealing", "Switches stealing discovery policy (witnessed or prevented) or has the watchman tell the keeper.", asked => answer = ("stealing", Street.StealingAction(asked.To ?? "policy")))
            {
                Plain = true, On = ActsOn.AChoice, Choices = static () => ["policy", "witnessed", "prevented", "tell"],
            });
        }
        if (Night is not Night night) return;
        // Whoever types it is told in any case, and the picture shows it until it is asked for again.
        actions.Add(Asks("heads", "Shows over each head how much of you they have taken in, or hides it.", () =>
        {
            overlays?.Switch(Taken, !Heads);
            return string.Join('\n', Night.People[..3].Select(night.WhyNot));
        }));
        actions.Add(Asks("why", "Says in a sentence why somebody last noticed you, and how it stands with each of them now.", () =>
        {
            panel.Why = !panel.Why;
            return night.LastWhy;
        }));
        actions.Add(Asks("follow", "Whom everything that happened tonight has reached, and from whom they have it.", () =>
        {
            panel.Follows = !panel.Follows;
            return night.Followed();
        }));
        actions.Add(Asks("marks", "Has a mark at the edge of the picture show from which side somebody gets uneasy, or not.", () => (night.Marks = !night.Marks) ? "The mark is shown." : "The mark isn't shown."));
        actions.Add(Asks("rain", "Has it rain, or stop. Rain drowns steps.", () => (night.Rain = !night.Rain) ? "It begins to rain." : "The rain stops."));
        actions.Add(Whom("knows", "What somebody knows of tonight, and how they came to know it.", night.TellKnown));
        actions.Add(Whom("why-not", "Why somebody would or wouldn't notice you as you are now, and how long it would take.", night.WhyNot));

        PlayerAction Asks(string name, string says, Func<string> does) => new(name, says, _ => answer = (name, does())) { Plain = true, WhileHeld = true };
        PlayerAction Whom(string name, string says, Func<string, string> does) => new(name, says, asked => answer = (name, does(asked.To!))) { Plain = true, WhileHeld = true, On = ActsOn.AChoice, NeedsOne = true, Choices = static () => Night.People };
    }

    public string Place => Night is null ? Scenes.Keys.Street : Scenes.Keys.Night;

    /// <summary>What the player's body meets beside the walls: every door that is shut.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            if (shutAt == Street.Shut.Revision) return shut;
            shutAt = Street.Shut.Revision;
            return shut = Array.ConvertAll(Street.Shut.Colliders.ToArray(),
                door => new CharacterObstacle(door.Entity, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), door.Min, door.Max, true, Vector3.Zero, Vector3.Zero));
        }
    }

    public void Look(Vector3 forward)
    {
        looking = forward;
        Street.UpdatePlayerGaze(Eyes, looking, feet);
    }

    public void Look(in Gaze gaze, Vector3 playerFeet)
    {
        feet = playerFeet;
        looking = gaze.Forward;
        Street.UpdatePlayerGaze(gaze.Eyes, gaze.Forward, playerFeet);
    }

    public void Reshape(BodySize player)
    {
        size = player;
        Street.Reshape(player);
        Street.UpdatePlayerGaze(Eyes, looking, feet);
    }

    public void Step(float seconds, Vector3 playerFeet)
    {
        feet = playerFeet;
        Street.UpdatePlayerGaze(Eyes, looking, feet);
        Street.Step(seconds, playerFeet, Facing.Yaw(looking));
        // The hours until morning go by at once. Everybody goes through them in steps all the same, and hears and sees what there is.
        if (Street.Asleep)
        {
            long from = Street.Happened;
            // A night has more in it than the street remembers, and what they did last before it would be gone with that.
            dozing.Clear();
            Street.HappenedSince(slept.To, dozing);
            while (Street.Asleep) Street.Step(.1f, playerFeet, Facing.Yaw(looking));
            slept = (from, Street.Happened);
        }
        foreach (ActorId who in Street.Roster.Here) legs.Step(who, Street.Roster.StandingOf(who).Feet, seconds);
        (Action? to, home) = (home, null);
        to?.Invoke();
    }

    public void About(List<Thing> things)
    {
        things.AddRange(StreetWords.Places);
        Street.Things.About(things);
        everyone.About(things);
    }

    public void Describe(string id, List<Fact> facts)
    {
        Street.Things.Describe(id, facts);
        if (Night is Night night && Array.IndexOf(Night.People, id) is >= 0 and < 3)
        {
            Awareness how = night.Notices.HowMuch(id, Night.Player);
            facts.Add(new Fact("notices", how switch { Awareness.Knows => "knows", Awareness.Uneasy => "uneasy", _ => "nothing" }, how switch { Awareness.Knows => "knows that you are there", Awareness.Uneasy => "is uneasy", _ => "" }));
            foreach (Learned one in night.Knows.Of(id, night.Now)) facts.Add(new Fact($"knows-{one.Account.Matter}", true, ""));
        }
        if (id == "fox" && Street.Roster.TryGet(Street.Of(id), out Actor? fox)) facts.Add(new Fact("fed", fox.Get<Hunger>().Fed, fox.Get<Hunger>().Fed ? "looks well fed" : "looks hungry"));
    }

    public void Here(List<Fact> facts)
    {
        facts.Add(new Fact("bread", Street.HasBread(Street.Player), $"you carry {Street.Carries(Street.Player)}"));
        if (Street.Roster.TryGet(Street.Player, out Actor? you) && Provisions.Has(you, StreetGoods.HouseKey)) facts.Add(new Fact("has-key", true, "you have the key to the house"));
        facts.Add(new Fact("hour", (int)Street.Hours.Hour, $"it is {StreetWords.Time(Street.Hours.Hour)}"));
        if (Night is not Night night) return;
        facts.Add(new Fact("rain", night.Rain, night.Rain ? "it rains" : ""));
        facts.Add(new Fact("caught", night.Caught, night.Caught > 0 ? $"you were caught {night.Caught} times" : ""));
    }

    public void HappenedSince(long number, List<Happening> happenings)
    {
        foreach (Happening one in dozing) if (one.Number > number) happenings.Add(one);
        Street.HappenedSince(Math.Max(number, slept.From), happenings);
        // Nobody hears in their sleep what the others do.
        happenings.RemoveAll(one => one.Number > slept.From && one.Number <= slept.To);
    }

    private (long From, long To) slept;
    /// <summary>What happened before they slept, for as long as somebody may still ask for it.</summary>
    private readonly List<Happening> dozing = [];
    public string Say(Happening known) => StreetWords.Say(known);
    public long Happened => Street.Happened;

    public void Publish()
    {
        ulong id = 1;
        bodies.SeenFrom = seenFrom ?? feet;
        Draw("gate", StreetMap.Gate, StreetMap.Raised * Street.Gate.Far);
        Door("postern", "postern", StreetMap.Postern);
        Door("inn-door", "door", StreetMap.InnDoor);
        Door("shop-door", "shop_door", StreetMap.ShopDoor);
        Door("house-door", "door", StreetMap.HouseDoor);
        if (Street.Things.TryGet("house-door", out Actor? barred) && barred.Get<Bar>().Up) Draw("bar", new Box(StreetMap.HouseDoor.Box.Centre + new Vector3(.12f, 0, 0), new(.1f, .14f, 1.5f), StreetMap.Iron));
        // The shutter rolls up to its top.
        float down = MathF.Max(.15f, 1 - Street.Opening("shutter").Far);
        if (!Slats(1 - Street.Opening("shutter").Far)) Draw(null, new Box(StreetMap.Shutter.Centre + Vector3.UnitY * (StreetMap.Shutter.Size.Y * (1 - down) / 2), StreetMap.Shutter.Size with { Y = StreetMap.Shutter.Size.Y * down }, StreetMap.Timber));
        if (Night is Night night)
        {
            lights!.Show(night);
            Draw(null, new Box(night.Lantern, new(.16f, .22f, .16f), Flame) { Shines = true });
            Draw(null, new Box(StreetMap.InnLamp, new(.2f, .26f, .2f), Flame) { Shines = true });
            if (night.Candle) Draw(null, new Box(StreetMap.Window - new Vector3(.45f, .35f, .3f), new(.06f, .2f, .06f), Flame) { Shines = true });
            if (night.Traces.Read().Each.Count > 0) Draw(null, StreetMap.Gap);
        }
        Draw("board", StreetMap.Board);
        Draw("book", StreetMap.Book);
        Draw("lever", StreetMap.Lever, Street.Things.TryGet("lever", out Actor? lever) && lever.Get<Switch>().On ? new(0, -.35f, 0) : default);
        if (Street.Things.TryGet("key", out Usable _)) Draw("key", StreetMap.Key);
        if (Street.Things.TryGet("ring", out Usable _)) Draw("ring", StreetMap.Ring);
        if (Street.Things.TryGet("bag", out Usable bag)) Draw("bag", StreetMap.Bag with { Centre = bag.Placed.At });
        foreach (string lying in Street.Things.Lying) if (Street.Things.TryGet(lying, out Usable one)) Draw("bag", StreetMap.Bag with { Centre = one.Placed.At });
        if (Street.Things.TryGet("coins", out Usable coins)) Draw("coins", StreetMap.Coins with { Centre = coins.Placed.At });
        if (Night is null)
        {
            Draw(null, StreetMap.Stall);
            if (Street.Things.TryGet("basket", out Usable _)) Draw(null, StreetMap.Loaf);
        }
        if (Street.Carrying is Carrying carried)
        {
            DrawCrate(Street.CrateLowerId, StreetMap.CrateLower.Color);
            DrawCrate(Street.CrateUpperId, StreetMap.CrateUpper.Color);
            DrawCrate(Street.HeavyCrateId, StreetMap.HeavyCrate.Color);

            void DrawCrate(string crateId, Color color)
            {
                if (carried.TryGetPose(crateId, out CarryPose pose))
                    world.Draw(id++, new Box(pose.Centre, pose.HalfExtents * 2, color), pose.Rotation);
            }
        }
        // To draw it decides nothing: as long as nobody has looked closer, there is something on it.
        if (Street.Shelf.IsEmpty != true) Draw("goods", StreetMap.Shelf);
        Lid("chest", StreetMap.Chest);
        Lid("barrel", StreetMap.Barrel);
        Lid(StreetTales.Box, StreetMap.InnBox, "chest");
        if (Street.Things.TryGet("hatch", out Usable hatch)) Draw(hatch.Actor.Get<Openable>().Shut ? "hatch" : "hatch_open", StreetMap.Hatch with { Color = !hatch.Actor.Get<Openable>().Shut ? StreetMap.Dark : StreetMap.Timber });
        foreach (ActorId who in Street.Roster.Here)
        {
            if (who == Street.Player) continue;
            Standing one = Street.Roster.StandingOf(who);
            if (one.Fate != Fate.Alive)
            {
                if (!world.Show("traveller", one.Feet, one.Yaw) && !bodies.Show(FirstBody + who.Value, Street.NameOf(who), Move.Lie, one.Feet, one.Yaw + MathF.PI, Street.Played)) world.Draw(id++, new Box(one.Feet + Vector3.UnitY * .15f, new(Street.Lying.Radius * 2, .3f, 1.6f), Traveller), one.Yaw);
                continue;
            }
            // Which way they look, with a face, so that it can be seen.
            float looks = Night?.HeadOf(Street.NameOf(who), one) ?? one.Yaw, swing = legs.Of(who);
            if (Street.NameOf(who) != Night.Guard && world.Show(Street.NameOf(who), one.Feet, one.Yaw, new("head", one.Yaw - looks), new("left_leg", swing), new("right_leg", -swing), new("left_arm", -swing), new("right_arm", swing))) continue;
            if (Night?.IsInBed(Street.NameOf(who), one) == true ? bodies.Show(FirstBody + who.Value, Street.NameOf(who), Move.Lie, StreetMap.OnTheBed, MathF.PI / 2, Street.Played)
                : bodies.Show(FirstBody + who.Value, Street.NameOf(who), Move.Stand, one.Feet, one.Yaw, Street.Played, looks)) continue;
            (float wide, float tall) = (one.Body.Radius * 1.5f, one.Body.Height);
            world.Draw(id++, new Box(one.Middle, new(wide, tall, wide), Street.NameOf(who) switch { "fox" => Fur, Night.Dog => Hound, "keeper" => Keeper, Night.Guard => Coat, _ => Neighbour }), one.Yaw);
            world.Draw(id++, new Box(one.Feet + Facing.Forward(looks) * wide * .5f + Vector3.UnitY * (tall - .15f), new(wide * .6f, .18f, .12f), Skin), looks);
        }
        world.Publish();

        void Draw(string? model, Box box, Vector3 off = default)
        {
            box = box with { Centre = box.Centre + off };
            if (model is null || !world.Show(model, StreetMap.FootOf(box))) world.Draw(id++, box);
        }

        void Door(string thing, string model, Leaf leaf)
        {
            (Box box, float yaw) = leaf.At(Street.Opening(thing).Far);
            if (!world.Show(model, StreetMap.FootOf(box), yaw)) world.Draw(id++, box, yaw);
        }

        // In small cubes it is slats, which go up into the roll above them one after the other.
        bool Slats(float down)
        {
            if (!world.Show("roll", StreetMap.FootOf(StreetMap.RolledUp) - new Vector3(.2f, 0, 0))) return false;
            Vector3 foot = StreetMap.FootOf(StreetMap.Shutter);
            float high = StreetMap.Shutter.Size.Y;
            for (float at = high * (1 - down); at < high - .06f; at += .125f) world.Show("slat", foot + Vector3.UnitY * at);
            return true;
        }

        // Open, a lid stands up at the back, and it is dark inside.
        void Lid(string thing, Box box, string? model = null)
        {
            bool open = Street.Things.TryGet(thing, out Actor? its) && !its.Get<Openable>().Shut;
            if (world.Show(model ?? thing, StreetMap.FootOf(box), 0, new Turn("lid", open ? -1.85f : 0))) return;
            float top = box.Centre.Y + box.Size.Y / 2;
            if (open) Draw(null, new Box(box.Centre with { Y = top + .01f }, new(box.Size.X - .1f, .02f, box.Size.Z - .1f), StreetMap.Dark));
            Draw(null, open ? new Box(new(box.Centre.X, top + box.Size.Z / 2, box.Centre.Z - box.Size.Z / 2), new(box.Size.X, box.Size.Z, .05f), StreetMap.Timber)
                : new Box(box.Centre with { Y = top + .03f }, new(box.Size.X + .06f, .06f, box.Size.Z + .06f), StreetMap.Timber));
        }
    }

    public JsonObject Observe()
    {
        JsonObject all = new()
        {
            ["hour"] = Math.Round(Street.Hours.Hour, 2),
            ["gate"] = Street.Gate.Shut ? "down" : "up",
            ["things"] = AsJson.Seen(Street.Things.Read()),
            ["people"] = new JsonArray([.. Street.Now().Select(one => (JsonNode)one)]),
            // With the place in which each lies.
            ["pack"] = Street.Roster.TryGet(Street.Player, out Actor? player) && Contents.PackOf(player) is HoldsThings pack ? Street.Goods.Write(pack.Container) : null,
            ["happened"] = Street.Happened,
            ["carried"] = Street.CarriedByPlayer,
            ["discoveryPolicy"] = Street.DiscoveryPolicy.ToString(),
            ["outcome"] = Street.Outcome,
            ["warned"] = new JsonArray([.. Street.Warned.Select(one => (JsonNode)one)]),
        };
        if (Night is not null) all["night"] = JsonSerializer.SerializeToNode(Night.Save(Night.Now), AsJson.Whole);
        return all;
    }

    public string Everything() => $"{Observe().ToJsonString()} {JsonSerializer.Serialize(Save(), AsJson.Whole)}";

    /// <summary>The street from what a save of it has, by way of its text, as after leaving the game and coming back.</summary>
    public Func<Making, IScene> Kept()
    {
        string text = Written();
        bool night = Night is not null;
        return making => new StreetScene(making, JsonSerializer.Deserialize<StreetSave>(text, AsJson.Whole), night);
    }

    public string Written() => JsonSerializer.Serialize(Save(), AsJson.Whole);

    internal static Func<Making, IScene> From(string text, bool night = false)
    {
        StreetSave saved = JsonSerializer.Deserialize<StreetSave>(text, AsJson.Whole)!;
        bool isNight = night || saved.Night is not null;
        return making => new StreetScene(making, saved, isNight);
    }

    /// <summary>What they have eaten they have still to swallow after a load. What they were in the middle of is lost.</summary>
    public bool Keeps(string underWay) => underWay == Verb.AtIt && !Street.Uses.TryGetUnderway(Street.Player, out _);

    public void Dispose()
    {
        Street.Dispose();
        lights?.Dispose();
        world.Dispose();
    }
}
