using System.Collections;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Playing;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace Crossroads.Walking;

/// <summary>
/// A pack in its den that comes for the player as soon as it can get through. The den's door can be opened and shut, and the
/// corridor flooded and drained. The same scene runs with the pack put where walking says and pushed there as bodies.
/// </summary>
internal sealed class WalkingScene : IScene
{
    private const ulong GridId = 1, Player = 1;
    private const float Pace = 3, Reach = 1.5f, StrikeSeconds = 1;
    private static readonly BodySize OnFoot = new(.3f, 1.7f), Winged = new(.25f, .7f);
    private static readonly ulong[] Grids = [GridId];
    private static readonly Color Leaf = new(.45f, .28f, .14f, 1), Water = new(.16f, .34f, .48f, 1),
        Coming = new(.50f, .20f, .18f, 1), Waiting = new(.62f, .50f, .22f, 1), Striking = new(.85f, .25f, .15f, 1), Wings = new(.30f, .30f, .42f, 1);

    private readonly BoxWorld world;
    private readonly DenDoor door = new();
    private BodySize body = new(.3f, 1.8f);
    private readonly Flood flood = new();
    private readonly DenwardOut wayOut = new();
    private readonly WalkGrid grid;
    private readonly Creature[] pack;
    private readonly Wayfinder ways;
    private readonly Pursuit pursuit;
    private readonly IMover mover;
    private readonly CharacterObstacle[] leaf = new CharacterObstacle[1];
    private readonly Happenings happenings = new(kept: 40);
    private Vector3 origin, player;
    private ulong step;

    // The time here, which is how long the scene has been played.
    private double played;

    internal WalkingScene(Making making, bool pushed)
    {
        IEngineContext engine = making.Engine;
        world = making.World(Hall.Boxes, new Vector3(0, 2.8f, 7));
        pack =
        [
            .. Enumerable.Range(0, 5).Select(i => new Creature(10 + (ulong)i, new(i % 3 * 1.2f - 1.2f, 0, -8 - i / 3 * 1.2f), OnFoot)),
            new Creature(20, new(2.5f, 0, -8), Winged, flies: 1.2f),
        ];
        mover = pushed ? new Pushing(engine, Session, Pace) : new Placing();
        ShutDoors shut = new(door);
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        grid = new WalkGrid(engine.Spatial, Session, engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = GridId,
            CellSize = .25,
            Character = standard with { Shape = standard.Shape with { StandingHeight = OnFoot.Height, Radius = OnFoot.Radius } },
        }, shut, flood);
        Rebuild();
        WalkGround ground = new(new Barriers(engine.Spatial, Session, shut));
        ways = new Wayfinder(ground, new WalkRules
        {
            KeepApart = new BodiesApart(new Bodies(pack), new()),
            Footing = new Footing(ground, [grid], new(6, 1), within: 2, againAfter: 600),
            WayOut = wayOut,
            Backoff = new(8, 64),
        });
        pursuit = new Pursuit(ways, new MeleeCircle(new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2, KeepPace: .75f, PatienceSeconds: 4),
            (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, OnFoot.Height), Grids)));
    }

    public SpatialSession Session => world.Session;
    public WalkGround Ground => ways.Ground;
    public WalkGrid Grid => grid;
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) =>
    [
        new DoorsOverlay(door, () => grid), new GridOverlay(() => grid, Ground.Barriers), new WaysOverlay(() => [(ways, grid)], engine.Spatial, who => Array.Find(pack, one => one.Id == who)?.Name ?? $"{who}"),
    ];
    public Vector3 PlayerFeet => new(0, 0, 9);
    public float PlayerYawDegrees => 0;
    public string Notice(Func<InputAction, string, string> key) =>
        $"The door is {(door.Shut ? "shut" : "open")}. Struck {Strikes} times.";
    public string Help(Func<InputAction, string, string> key) =>
        key(Scenes.Keys.Door, $": {(door.Shut ? "open" : "shut")} the door.");
    public string Place => Scenes.Keys.Walking;

    internal IReadOnlyList<Creature> Pack => pack;
    internal int Strikes { get; private set; }
    internal bool DoorShut => door.Shut;

    /// <summary>What a body that is pushed meets beside the walls: the door while it is shut.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            if (!door.Shut) return default;
            leaf[0] = new CharacterObstacle(door.Leaf.Key, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), door.Leaf.Min, door.Leaf.Max, true, Vector3.Zero, Vector3.Zero);
            return leaf;
        }
    }

    public void Reshape(BodySize player) => body = player;

    public void Step(float seconds, Vector3 playerFeet)
    {
        step++;
        played += seconds;
        player = playerFeet;
        grid.Update();
        foreach (Creature creature in pack)
        {
            // The pack always knows where the player is, and strikes along a clear line from chest to chest.
            float across = Vector2.Distance(new(creature.Feet.X, creature.Feet.Z), new(playerFeet.X, playerFeet.Z));
            bool clear = !ways.Ground.Barriers.Stops(Reaching.Look, creature.Feet + Vector3.UnitY * creature.Body.Height / 2, playerFeet + Vector3.UnitY * body.Height / 2);
            PursuitStep next = pursuit.Step(creature.Walker, ref creature.Memory,
                new Quarry(Player, playerFeet, body.Radius, Noticed: true, InSight: clear, across),
                new PursuitOrder(PursuitMove.Chase, Reach) { TakesTurn = true },
                new Gait(Pace * seconds, seconds, Grids, 4096, step) { Height = creature.Flies });
            (creature.Walking, creature.Turn) = (next.Walk.Kind, next.Turn);
            creature.UntilStrike = MathF.Max(0, creature.UntilStrike - seconds);
            if (next.StrikeDue && creature.UntilStrike == 0)
            {
                Strikes++;
                happenings.Add(new Happening(0, played, "hit") { Who = "player", By = creature.Name, Hurts = true });
                creature.UntilStrike = StrikeSeconds;
            }
            mover.Move(creature, next.Walk, seconds, Obstacles);
        }
    }

    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.Door, new Asked("door"))];
    public IReadOnlyList<DeveloperPage> Pages => pages ??= [new("hall", "The hall", page => page.Switch("The corridor is flooded", flood.Risen, "words.do flood", "words.do flood"))];
    private DeveloperPage[]? pages;

    public void Offer(Actions actions)
    {
        actions.Add(new("door", "Opens the den's door from wherever you are, or shuts it.", _ => WorkDoor())
        {
            Refuses = _ => DoorwayClear ? null
                : new(RefusalKind.AgainstTheRules, $"{(InDoorway(player, body.Radius) ? "You stand" : "Someone stands")} in the doorway, and the door can't shut until it is clear."),
        });
        actions.Add(new("flood", "Floods the corridor, or drains it.", _ => WorkFlood()));
    }

    /// <summary>Opens the door, or shuts it unless someone stands in the doorway.</summary>
    internal void WorkDoor()
    {
        if (DoorwayClear) door.Shut = !door.Shut;
    }

    internal void WorkFlood() => flood.Risen = !flood.Risen;

    public void About(List<Thing> things)
    {
        Vector3 middle = (door.Leaf.Min + door.Leaf.Max) / 2;
        things.Add(new Thing("door", ThingKind.Place, middle with { Y = door.Leaf.Min.Y }, new(.6f, Hall.DoorHeight)));
        things.Add(new Thing("corridor", ThingKind.Place, origin + new Vector3(0, 0, Hall.CorridorEnd), new(.6f, 2)));
        foreach (Creature creature in pack) things.Add(new Thing(creature.Name, ThingKind.Someone, creature.Feet, creature.Body) { Sort = creature.Flies is null ? "beast" : "bat", Hostile = true });
    }

    public void Describe(string id, List<Fact> facts)
    {
        if (id == "door") facts.Add(new Fact("door", door.Shut ? "shut" : "open", door.Shut ? "shut" : "open"));
        else if (id == "corridor") facts.Add(new Fact("flooded", flood.Risen, flood.Risen ? "flooded" : ""));
        else if (Array.Find(pack, creature => creature.Name == id) is Creature creature)
        {
            facts.Add(new Fact("feeling", "hostile", ""));
            if (creature.Flies is not null) facts.Add(new Fact("flies", true, "flies"));
        }
    }

    public void Here(List<Fact> facts) => facts.Add(new Fact("struck", Strikes, $"you have been struck {Strikes} times"));
    public void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);
    public string Say(Happening known) => $"{known.By} strikes you.";
    public long Happened => happenings.Count;

    /// <summary>Derives the grid again from the walls as they stand, whatever the door and the flood are doing.</summary>
    internal void Rebuild() => grid.Derive(origin + new Vector3(-Hall.HalfWidth, -1, -Hall.HalfLength), origin + new Vector3(Hall.HalfWidth, 3, Hall.HalfLength));

    /// <summary>Moves the world's origin: everything lies this much further on in the session, and nothing has moved.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        origin += by;
        player += by;
        world.MoveOrigin(by);
        door.MoveOrigin(by);
        flood.MoveOrigin(by);
        mover.MoveOrigin(by);
        wayOut.Den += by;
        foreach (Creature creature in pack)
        {
            creature.Feet += by;
            creature.Memory = creature.Memory.MoveOrigin(by);
        }
        ways.ForgetPlaces();
        grid.Invalidate();
        Rebuild();
    }

    public void Publish()
    {
        Vector3 size = door.Leaf.Max - door.Leaf.Min, middle = (door.Leaf.Min + door.Leaf.Max) / 2;
        // Open, it lies back against the den's wall.
        world.Draw(1, new Box(door.Shut ? middle : middle + new Vector3(-size.X, 0, -.26f), size, Leaf));
        if (flood.Risen) world.Draw(2, new Box((flood.Min + flood.Max) / 2 - Vector3.UnitY * .2f, flood.Max - flood.Min - Vector3.UnitY * .4f, Water));
        foreach (Creature creature in pack)
        {
            Color color = creature.UntilStrike > StrikeSeconds * .8f ? Striking : creature.Flies is not null ? Wings : creature.Memory.State == PursuitState.Wait ? Waiting : Coming;
            Vector3 body = new(creature.Body.Radius * 1.6f, creature.Body.Height, creature.Body.Radius * 1.6f);
            world.Draw(10 + creature.Id, new Box(creature.Feet + Vector3.UnitY * body.Y / 2, body, color), creature.Yaw);
        }
        world.Publish();
    }

    public JsonObject Observe() => new()
    {
        ["door"] = door.Shut ? "shut" : "open",
        ["flooded"] = flood.Risen,
        ["strikes"] = Strikes,
        ["pack"] = new JsonArray([.. pack.Select(creature => new JsonObject
        {
            ["id"] = creature.Id,
            ["state"] = creature.Memory.State.ToString(),
            ["feet"] = new JsonArray(creature.Feet.X - origin.X, creature.Feet.Y - origin.Y, creature.Feet.Z - origin.Z),
        })]),
    };

    public string Everything() => $"{step} {door.Shut} {flood.Risen} {Strikes} {string.Join('\n', pack.Select(one => $"{one.Feet} {one.Yaw:R} {one.Walking} {one.UntilStrike:R} {one.Turn} {one.Memory} {mover.Of(one)}"))}";

    public void Dispose() => world.Dispose();

    private bool DoorwayClear => door.Shut || !InDoorway(player, body.Radius) && !Array.Exists(pack, creature => InDoorway(creature.Feet, creature.Body.Radius));

    private bool InDoorway(Vector3 feet, float radius) =>
        feet.X > door.Leaf.Min.X - radius && feet.X < door.Leaf.Max.X + radius && feet.Z > door.Leaf.Min.Z - radius && feet.Z < door.Leaf.Max.Z + radius;

    /// <summary>The pack as walkers, as they stand when asked.</summary>
    private sealed class Bodies(Creature[] pack) : IReadOnlyList<Walker>
    {
        public Walker this[int index] => pack[index].Walker;
        public int Count => pack.Length;
        public IEnumerator<Walker> GetEnumerator() => pack.Select(creature => creature.Walker).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
