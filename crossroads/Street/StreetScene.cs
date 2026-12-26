using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Reading;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>The street to walk about in. E does everything that can be done here.</summary>
internal sealed class StreetScene : IScene
{
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
    private static readonly Color Skin = new(.80f, .62f, .48f, 1), Fur = new(.70f, .36f, .14f, 1), Keeper = new(.60f, .28f, .50f, 1), Neighbour = new(.50f, .52f, .34f, 1), Traveller = new(.30f, .34f, .46f, 1);

    private readonly BoxWorld world;
    private readonly RosterThings everyone;
    private CharacterObstacle[] shut = [];
    private ulong? shutAt;
    private Vector3 looking = -Vector3.UnitZ;

    internal StreetScene(Making making, StreetSave? saved = null)
    {
        world = making.World(StreetMap.Boxes);
        Street = new Street(making.Engine, Session, making.Play, saved);
        everyone = new RosterThings(Street.Ledger, Street.Roster, Street.Player, Street.Lying, (who, _) => new Thing(Street.NameOf(who), ThingKind.Someone, default, default));
        Hotbar = saved?.Hotbar ?? new([.. new Asked?[StreetGoods.InARow], new("eat", "apple"), new("pack")]);
        OwnCommands = saved?.OwnCommands;
        Spot start = Street.Roster.Where(Street.Player)!.Value;
        (PlayerFeet, PlayerYawDegrees) = (start.Feet, start.Yaw * 180 / MathF.PI);
    }

    internal Street Street { get; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground => Street.Ground;
    public WalkGrid Grid => Street.Grid;
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) => Street.Overlays(engine);
    public Inspector? Inspector => Street.Inspector;
    public Minds? Minds => Street.Minds;
    public string PlaceAt(Vector3 feet) => PlayersPlace;
    public BodySize? BodyOf(ActorId who) => Street.BodyOf(Street.Ledger.OriginOf(who));
    public string PlayersPlace => Street.Roster.StandingOf(Street.Player).Place;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public (Uses, ActorId)? Usable => (Street.Uses, Street.Player);
    public Contents? Contents => Street.Contents;
    public void Opens(Search search) => Street.Search = search;

    // The first row of the pack lies on the hotbar, as Wandering has it. After that come a thing by its name and an action.
    public HotbarState Hotbar { get => Street.Hotbar?.Save() ?? field; }
    public HotbarState? OwnCommands { get => own?.Save() ?? field; }
    public void Opens(Hotbar hotbar, Hotbar ownCommands) => (Street.Hotbar, own) = (hotbar, ownCommands);
    public int OfThePack => StreetGoods.InARow;
    public IReadOnlyList<RingLine> OnTheRing => [new("Your journal", new(Notebook.OpenAction)), new("Eat an apple", new("eat", "apple"))];
    private Hotbar? own;
    public bool PackHasPlaces => true;
    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.Journal, new Asked(Notebook.OpenAction))];
    public Journal Journal => Street.Journal;
    public void Shows(Func<string, bool> text) => Street.Shows = text;
    private StreetSave Save() => Street.Save() with { Hotbar = Hotbar, OwnCommands = OwnCommands };
    public string Say(in Lot lot) => Street.Say(lot);
    public string About(in Lot lot) => Street.About(lot);
    public string Holds(bool own) => own ? Street.HowFull : "";
    public string Notice(Func<InputAction, string, string> key) => $"{StreetWords.Time(Street.Hours.Hour)}. You carry {Street.Carries(Street.Player)}. {Street.ForThePlayer}{Street.Waiting}\n{key(Scenes.Keys.Use, " uses what you point at. Hold it to see everything you can do. ")}{key(Scenes.Keys.Pack, " shows what you carry.")}";
    public string Place => Scenes.Keys.Street;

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

    public void Look(Vector3 forward) => looking = forward;
    public void Reshape(BodySize player) => Street.Reshape(player);
    public void Step(float seconds, Vector3 playerFeet) => Street.Step(seconds, playerFeet, Facing.Yaw(looking));

    public void About(List<Thing> things)
    {
        things.AddRange(StreetWords.Places);
        Street.Things.About(things);
        everyone.About(things);
    }

    public void Describe(string id, List<Fact> facts)
    {
        Street.Things.Describe(id, facts);
        if (id == "fox" && Street.Roster.TryGet(Street.Of(id), out Actor? fox)) facts.Add(new Fact("fed", fox.Get<Hunger>().Fed, fox.Get<Hunger>().Fed ? "looks well fed" : "looks hungry"));
    }

    public void Here(List<Fact> facts)
    {
        facts.Add(new Fact("bread", Street.HasBread(Street.Player), $"you carry {Street.Carries(Street.Player)}"));
        if (Street.Roster.TryGet(Street.Player, out Actor? you) && Provisions.Has(you, StreetGoods.HouseKey)) facts.Add(new Fact("has-key", true, "you have the key to the house"));
        facts.Add(new Fact("hour", (int)Street.Hours.Hour, $"it is {StreetWords.Time(Street.Hours.Hour)}"));
    }

    public void HappenedSince(long number, List<Happening> happenings) => Street.HappenedSince(number, happenings);
    public string Say(Happening known) => StreetWords.Say(known);
    public long Happened => Street.Happened;

    public void Publish()
    {
        ulong id = 1;
        Draw(StreetMap.Gate, StreetMap.Raised * Street.Gate.Far);
        Door("postern", StreetMap.Postern);
        Door("inn-door", StreetMap.InnDoor);
        Door("shop-door", StreetMap.ShopDoor);
        Door("house-door", StreetMap.HouseDoor);
        if (Street.Things.TryGet("house-door", out Actor? barred) && barred.Get<Bar>().Up) Draw(new Box(StreetMap.HouseDoor.Box.Centre + new Vector3(.12f, 0, 0), new(.1f, .14f, 1.5f), StreetMap.Iron));
        // The shutter rolls up to its top.
        float down = MathF.Max(.15f, 1 - Street.Opening("shutter").Far);
        Draw(new Box(StreetMap.Shutter.Centre + Vector3.UnitY * (StreetMap.Shutter.Size.Y * (1 - down) / 2), StreetMap.Shutter.Size with { Y = StreetMap.Shutter.Size.Y * down }, StreetMap.Timber));
        Draw(StreetMap.Board);
        Draw(StreetMap.Book);
        Draw(StreetMap.Lever, Street.Things.TryGet("lever", out Actor? lever) && lever.Get<Switch>().On ? new(0, -.35f, 0) : default);
        if (Street.Things.TryGet("key", out Usable _)) Draw(StreetMap.Key);
        if (Street.Things.TryGet("ring", out Usable _)) Draw(StreetMap.Ring);
        if (Street.Things.TryGet("bag", out Usable bag)) Draw(StreetMap.Bag with { Centre = bag.Placed.At });
        foreach (string lying in Street.Things.Lying) if (Street.Things.TryGet(lying, out Usable one)) Draw(StreetMap.Bag with { Centre = one.Placed.At });
        if (Street.Things.TryGet("coins", out Usable coins)) Draw(StreetMap.Coins with { Centre = coins.Placed.At });
        // To draw it decides nothing: as long as nobody has looked closer, there is something on it.
        if (Street.Shelf.IsEmpty != true) Draw(StreetMap.Shelf);
        Lid("chest", StreetMap.Chest);
        Lid("barrel", StreetMap.Barrel);
        if (Street.Things.TryGet("hatch", out Usable hatch)) Draw(StreetMap.Hatch with { Color = !hatch.Actor.Get<Openable>().Shut ? StreetMap.Dark : StreetMap.Timber });
        foreach (ActorId who in Street.Roster.Here)
        {
            if (who == Street.Player) continue;
            Standing one = Street.Roster.StandingOf(who);
            if (one.Fate != Fate.Alive)
            {
                world.Draw(id++, new Box(one.Feet + Vector3.UnitY * .15f, new(Street.Lying.Radius * 2, .3f, 1.6f), Traveller), one.Yaw);
                continue;
            }
            (float wide, float tall) = (one.Body.Radius * 1.5f, one.Body.Height);
            world.Draw(id++, new Box(one.Middle, new(wide, tall, wide), Street.NameOf(who) switch { "fox" => Fur, "keeper" => Keeper, _ => Neighbour }), one.Yaw);
            // A face, so that it can be seen which way they look.
            world.Draw(id++, new Box(one.Feet + Facing.Forward(one.Yaw) * wide * .5f + Vector3.UnitY * (tall - .15f), new(wide * .6f, .18f, .12f), Skin), one.Yaw);
        }
        world.Publish();

        void Draw(Box box, Vector3 off = default) => world.Draw(id++, box with { Centre = box.Centre + off });

        void Door(string thing, Leaf leaf)
        {
            (Box box, float yaw) = leaf.At(Street.Opening(thing).Far);
            world.Draw(id++, box, yaw);
        }

        // Open, a lid stands up at the back, and it is dark inside.
        void Lid(string thing, Box box)
        {
            bool open = Street.Things.TryGet(thing, out Actor? its) && !its.Get<Openable>().Shut;
            float top = box.Centre.Y + box.Size.Y / 2;
            if (open) Draw(new Box(box.Centre with { Y = top + .01f }, new(box.Size.X - .1f, .02f, box.Size.Z - .1f), StreetMap.Dark));
            Draw(open ? new Box(new(box.Centre.X, top + box.Size.Z / 2, box.Centre.Z - box.Size.Z / 2), new(box.Size.X, box.Size.Z, .05f), StreetMap.Timber)
                : new Box(box.Centre with { Y = top + .03f }, new(box.Size.X + .06f, .06f, box.Size.Z + .06f), StreetMap.Timber));
        }
    }

    public JsonObject Observe() => new()
    {
        ["hour"] = Math.Round(Street.Hours.Hour, 2),
        ["gate"] = Street.Gate.Shut ? "down" : "up",
        ["things"] = JsonSerializer.SerializeToNode(Street.Things.Read()),
        ["people"] = new JsonArray([.. Street.Now().Select(one => (JsonNode)one)]),
        // With the place in which each lies.
        ["pack"] = Street.Roster.TryGet(Street.Player, out Actor? player) && Contents.PackOf(player) is HoldsThings pack ? Street.Goods.Write(pack.Container) : null,
        ["happened"] = Street.Happened,
        ["outcome"] = Street.Outcome,
        ["warned"] = new JsonArray([.. Street.Warned.Select(one => (JsonNode)one)]),
    };

    public string Everything() => $"{Observe().ToJsonString()} {JsonSerializer.Serialize(Save(), Plain)}";

    /// <summary>The street from what a save of it has, by way of its text, as after leaving the game and coming back.</summary>
    public Func<Making, IScene> Kept()
    {
        string text = Written();
        return making => new StreetScene(making, JsonSerializer.Deserialize<StreetSave>(text, Plain));
    }

    public string Written() => JsonSerializer.Serialize(Save(), Plain);

    internal static Func<Making, IScene> From(string text)
    {
        StreetSave saved = JsonSerializer.Deserialize<StreetSave>(text, Plain)!;
        return making => new StreetScene(making, saved);
    }

    /// <summary>What they have eaten they have still to swallow after a load. What they were in the middle of is lost.</summary>
    public bool Keeps(string underWay) => underWay == Verb.AtIt && !Street.Uses.TryGetUnderway(Street.Player, out _);

    public void Dispose() => world.Dispose();
}
