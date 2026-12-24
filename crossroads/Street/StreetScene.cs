using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>The street to walk about in. E does everything that can be done here.</summary>
internal sealed class StreetScene : IScene
{
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
    private static readonly Color Skin = new(.80f, .62f, .48f, 1), Fur = new(.70f, .36f, .14f, 1), Keeper = new(.60f, .28f, .50f, 1), Neighbour = new(.50f, .52f, .34f, 1);

    private readonly BoxWorld world;
    private readonly RosterThings everyone;
    private readonly CharacterObstacle[] leaf = new CharacterObstacle[1];
    private Vector3 looking = -Vector3.UnitZ;

    internal StreetScene(IEngineContext engine, StreetSave? saved = null)
    {
        world = new BoxWorld(engine, StreetMap.Boxes);
        Street = new Street(engine, Session, saved);
        everyone = new RosterThings(Street.Ledger, Street.Roster, Street.Player, Street.Lying, (who, _) => new Thing(Street.NameOf(who), ThingKind.Someone, default, default));
        Spot start = Street.Roster.Where(Street.Player)!.Value;
        (PlayerFeet, PlayerYawDegrees) = (start.Feet, start.Yaw * 180 / MathF.PI);
    }

    internal Street Street { get; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground => Street.Ground;
    public WalkGrid Grid => Street.Grid;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public (Uses, ActorId)? Usable => (Street.Uses, Street.Player);
    public string Notice => $"{(Street.HasBread(Street.Player) ? "You carry a loaf of bread. " : "")}{Street.ForThePlayer}\nE uses what you point at. Hold it to see everything you can do.";

    /// <summary>What the player's body meets beside the walls: the gate while it is down.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            if (!Street.Gate.Shut) return default;
            Door gate = Street.Gate.All[0];
            leaf[0] = new CharacterObstacle(gate.Key, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), gate.Min, gate.Max, true, Vector3.Zero, Vector3.Zero);
            return leaf;
        }
    }

    public void Look(Vector3 forward) => looking = forward;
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
        bool bread = Street.HasBread(Street.Player);
        facts.Add(new Fact("bread", bread, bread ? "you carry a loaf of bread" : "you carry nothing"));
    }

    public void HappenedSince(long number, List<Happening> happenings) => Street.HappenedSince(number, happenings);
    public string Say(Happening known) => StreetWords.Say(known);
    public long Happened => Street.Happened;

    public void Publish()
    {
        ulong id = 1;
        Draw(StreetMap.Gate, Street.Gate.Shut ? default : StreetMap.Raised);
        Draw(StreetMap.Board);
        Draw(StreetMap.Lever, Street.Gate.Shut ? default : new(0, -.35f, 0));
        if (Street.Things.TryGet("bag", out Usable _)) Draw(StreetMap.Bag);
        Lid("chest", StreetMap.Chest);
        Lid("barrel", StreetMap.Barrel);
        if (Street.Things.TryGet("hatch", out Usable hatch)) Draw(StreetMap.Hatch with { Color = hatch.Actor.Get<Lid>().Open ? StreetMap.Dark : StreetMap.Timber });
        foreach (ActorId who in Street.Roster.Here)
        {
            if (who == Street.Player) continue;
            Standing one = Street.Roster.StandingOf(who);
            (float wide, float tall) = (one.Body.Radius * 1.5f, one.Body.Height);
            world.Draw(id++, new Box(one.Middle, new(wide, tall, wide), Street.NameOf(who) switch { "fox" => Fur, "keeper" => Keeper, _ => Neighbour }), one.Yaw);
            // A face, so that it can be seen which way they look.
            world.Draw(id++, new Box(one.Feet + Facing.Forward(one.Yaw) * wide * .5f + Vector3.UnitY * (tall - .15f), new(wide * .6f, .18f, .12f), Skin), one.Yaw);
        }
        world.Publish();

        void Draw(Box box, Vector3 off = default) => world.Draw(id++, box with { Centre = box.Centre + off });

        // Open, a lid stands up at the back, and it is dark inside.
        void Lid(string thing, Box box)
        {
            bool open = Street.Things.TryGet(thing, out Actor? its) && its.Get<Lid>().Open;
            float top = box.Centre.Y + box.Size.Y / 2;
            if (open) Draw(new Box(box.Centre with { Y = top + .01f }, new(box.Size.X - .1f, .02f, box.Size.Z - .1f), StreetMap.Dark));
            Draw(open ? new Box(new(box.Centre.X, top + box.Size.Z / 2, box.Centre.Z - box.Size.Z / 2), new(box.Size.X, box.Size.Z, .05f), StreetMap.Timber)
                : new Box(box.Centre with { Y = top + .03f }, new(box.Size.X + .06f, .06f, box.Size.Z + .06f), StreetMap.Timber));
        }
    }

    public JsonObject Observe() => new()
    {
        ["gate"] = Street.Gate.Shut ? "down" : "up",
        ["things"] = JsonSerializer.SerializeToNode(Street.Things.Read()),
        ["people"] = new JsonArray([.. Street.Now().Select(one => (JsonNode)one)]),
        ["happened"] = Street.Happened,
        ["outcome"] = Street.Outcome,
        ["warned"] = new JsonArray([.. Street.Warned.Select(one => (JsonNode)one)]),
    };

    public string Everything() => $"{Observe().ToJsonString()} {JsonSerializer.Serialize(Street.Save(), Plain)}";

    /// <summary>The street from what a save of it has, by way of its text, as after leaving the game and coming back.</summary>
    public Func<IEngineContext, PlayTime, IScene> Kept()
    {
        string text = JsonSerializer.Serialize(Street.Save(), Plain);
        return (engine, _) => new StreetScene(engine, JsonSerializer.Deserialize<StreetSave>(text, Plain));
    }

    public void Dispose() => world.Dispose();
}
