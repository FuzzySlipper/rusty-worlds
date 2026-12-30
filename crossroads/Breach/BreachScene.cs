using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Lasting;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Crossroads.Breach;

/// <summary>
/// A wall across a road with a gun that fires at it. The hole one sees near by is the one the wagon went through while nobody was there. Past the long hedge the wall isn't
/// loaded, and everything goes on by the clock's list.
/// </summary>
internal sealed class BreachScene : IScene
{
    private const float Points = 60, Away = BreachGame.Near + 4;
    private const int Loads = 30;
    private const double Rests = 12, Seen = 1.2;
    private const ulong FirstBody = 10_000;
    private const string Flying = "the shot you asked for";
    private static readonly Color Grass = new(.30f, .42f, .24f, 1), Road = new(.46f, .40f, .31f, 1), Hedge = new(.16f, .28f, .16f, 1), Iron = new(.16f, .17f, .19f, 1), Oak = new(.42f, .30f, .19f, 1),
        Sacks = new(.76f, .68f, .48f, 1), Clay = new(.55f, .30f, .20f, 1), Pale = new(.72f, .70f, .64f, 1), Slate = new(.30f, .32f, .38f, 1);
    private static readonly Vector3 West = new(-36, -1, -44), East = new(84, 8, 48);

    // The wall goes on as a hedge on both sides, so nobody gets round it. The long hedge hides it from whoever is past that.
    private static readonly Box[] Boxes =
    [
        new(new(24, -.5f, 2), new(120, 1, 92), Grass),
        new(new(0, .005f, 5), new(2.6f, .03f, 74), Road),
        new(new(-24, 2.5f, 0), new(24, 5, 1), Hedge), new(new(48, 2.5f, 0), new(72, 5, 1), Hedge),
        new(new(32, 2.5f, 21), new(1.5f, 5, 42), Hedge),
        new(new(24, 1.5f, -44), new(120, 3, 1), Hedge), new(new(24, 1.5f, 48), new(120, 3, 1), Hedge),
        new(new(-36, 1.5f, 2), new(1, 3, 92), Hedge), new(new(84, 1.5f, 2), new(1, 3, 92), Hedge),
        // The hill with the gun, the store at the end of the road, and the bench past the hedge.
        new(BreachMap.GunAt + new Vector3(0, .1f, 0), new(5, .2f, 4), Hedge),
        new(new(4.5f, 1.6f, -33), new(5, 3.2f, 5), Oak), new(new(4.5f, 3.4f, -33), new(5.8f, .4f, 5.8f), Slate),
        new(new(75, .25f, 12), new(1.8f, .5f, .5f), Oak),
    ];

    /// <summary>What everybody here is to look like, by the names in the table of bodies.</summary>
    private static readonly Dictionary<string, string> LooksLike = new() { [BreachGame.Gunner] = "guard", [BreachGame.Driver] = "Bram", [BreachGame.Messenger] = "Finn", [BreachGame.Masons[0]] = "Rafe", [BreachGame.Masons[1]] = "Dell" };

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly DaySky sky;
    private readonly WalkGrid grid;
    private readonly Bodies bodies;
    private readonly VoxelScenePresentation drawn;
    private readonly DynamicsWorld falling;
    private readonly VoxelUpkeep kept;
    private readonly NearWall wall;
    private readonly Stack<IDisposable> owned = [];
    private readonly CharacterObstacle[] cart = new CharacterObstacle[1];
    private Vector3 feet, looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private float eyes = 1.62f;
    private bool gridIsOld = true;
    private int hits;
    // When the last shot that the player asked for comes down.
    private double landsAt;

    internal BreachScene(Making making, BreachSave? saved = null)
    {
        engine = making.Engine;
        sky = new DaySky(engine);
        world = making.World(Boxes, sky: sky, voxelSize: BreachMap.Cube);
        bodies = making.Own(new Bodies(engine, world, MoveTable.Read()));
        Game = new BreachGame(saved: saved);
        hits = Game.Hits.Count;
        VoxelSceneMaterialBinding[] looks = [Of(Breach.Of.Stone, .50f, .49f, .46f), Of(Breach.Of.Oak, .40f, .27f, .16f), Of(Breach.Of.New, .66f, .64f, .58f)];
        falling = Own(engine.Dynamics.CreateWorld(new DynamicsWorldConfig(new Vector3(0, -9.81f, 0))));
        engine.Voxel.ConfigureVertexOcclusion(new(Session, .6f));
        drawn = Own(engine.VoxelScenePresentation.ProjectScene(new(Session, looks)));
        engine.Dynamics.BindWorldCollision(new(falling, Session));
        kept = Own(new VoxelUpkeep(engine, Session, falling)
        {
            Scene = drawn, Rules = new() { Ground = new[] { VoxelBodySceneRegion.Below(1) }, SmallestBody = 6, Debris = new(300) },
        });
        wall = new NearWall(Game, Loads, Edit);
        Game.WallIsThere = () => wall.IsHere;
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
        grid = world.WaysOf(1, .25f, 4, []);
        PlayerFeet = feet = Game.Feet;
        PlayerYawDegrees = (saved?.Yaw ?? 0) * 180 / MathF.PI;
        making.Play.Takes(Flying, () => Game.Clock.Now < landsAt, canAct: true);
        // Nobody sees anything before the first picture, so it is all there in that.
        if (IsNear(feet)) for (int i = 0; i <= Loads; i++) wall.Step(near: true);
        Game.Step(0, feet, saved?.Yaw ?? 0);

        VoxelSceneMaterialBinding Of(Of of, float red, float green, float blue) =>
            new((uint)of, Own(engine.Graphics.CreateMaterial(new MaterialRequest(new Color(red, green, blue, 1), default, .9f, new Color(1, 1, 1, 1), default, 0, false))));
        T Own<T>(T one) where T : IDisposable
        {
            owned.Push(making.Own(one));
            return one;
        }
    }

    internal BreachGame Game { get; }
    internal NearWall Wall => wall;
    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public string Place => Scenes.Keys.Breach;
    public ulong GroundRevision { get; private set; }
    public void IsSeen(bool seen) => sky.IsSeen(seen);
    public void Look(Vector3 forward) => looking = forward;
    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;
    public void Reshape(BodySize player) => eyes = player.Height * .93f;
    public string Said(double at) => Hour(at);

    /// <summary>The ways through the wall change with its holes, and are looked for again when somebody asks.</summary>
    public WalkGrid Grid
    {
        get
        {
            if (gridIsOld) grid.Derive(West, East);
            gridIsOld = false;
            return grid;
        }
    }

    /// <summary>The wagon, where it stands or rolls.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            if (CartAt() is not Spot at) return default;
            Vector3 half = BreachMap.CartSize / 2;
            cart[0] = new CharacterObstacle(FirstBody, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), at.Feet with { X = at.Feet.X - half.X, Z = at.Feet.Z - half.Z }, at.Feet + new Vector3(half.X, BreachMap.CartSize.Y, half.Z), true, Vector3.Zero, Vector3.Zero);
            return cart;
        }
    }

    public void Step(float seconds, Vector3 playerFeet)
    {
        feet = playerFeet;
        Game.Step(seconds, feet, MathF.Atan2(looking.X, -looking.Z));
        wall.Step(IsNear(feet));
        engine.Dynamics.Step(new(falling, seconds, 1, default));
        hits = Game.Hits.Count;
    }

    private bool IsNear(Vector3 at) => Vector3.Distance(at, default) < (wall.IsHere ? Away : BreachGame.Near);

    /// <summary>The cubes that a shot takes out fly on the way it came. Whatever nobody sees is only made so.</summary>
    private void Edit(VoxelEdit[] edits, SitePart? hit)
    {
        if (hit is not null && Game.Hits.Count > hits) kept.Edit(edits, new VoxelDebrisHit(Vector3.Normalize(BreachMap.HoleOf(hit.Name) - BreachMap.GunAt) * 5 + Vector3.UnitY * 2));
        else
        {
            engine.Voxel.ApplyEdits(new(Session, edits));
            engine.Dynamics.BindWorldCollision(new(falling, Session));
            engine.VoxelScenePresentation.RefreshScene(drawn);
        }
        gridIsOld = true;
        GroundRevision++;
    }

    // What the player does.

    public IReadOnlyList<Key> Keys { get; } =
        [Key.Of(Scenes.Keys.FireGun, new Asked("aim")), Key.Of(Scenes.Keys.CallWagon, new Asked("wagon")), Key.Of(Scenes.Keys.BringStone, new Asked("stone")), Key.Of(Scenes.Keys.Rest, new Asked("rest"))];

    public void Offer(Actions actions)
    {
        actions.Add(new("aim", "Has the gun fire at what you point at, or at a part that you name. The shot is in the air for six seconds, wherever you are by then.", asked =>
        {
            Game.Aim(Meant(asked)!);
            landsAt = Game.Clock.Now + BreachGame.Flies + BreachGame.GoesOn;
        })
        {
            On = ActsOn.AChoice, Choices = () => [BreachMap.Stretch, BreachMap.Door, BreachMap.Inner], Takes = Flying,
            Refuses = asked => Meant(asked) is null ? new(RefusalKind.TooFar, "You point at nothing that the gun could make a hole in.")
                : Game.Stock.Shots == 0 ? new(RefusalKind.AgainstTheRules, "It has no shot left.") : !Game.IsUp(BreachGame.Gunner) ? new(RefusalKind.AgainstTheRules, "Nobody serves it any more.") : null,
        });
        actions.Add(new("wagon", "Has the next wagon set out, with fourteen sacks of grain.", _ => Game.SendWagon()) { Refuses = _ => Game.WagonIsOut ? new(RefusalKind.NotReady, "One is on its way.") : null });
        actions.Add(new("stone", "Brings the masons twelve more stones.", _ => Game.Bring(12)));
        actions.Add(new("rest", "Rests for so many hours, which pass at once. Without a number it is twelve.", asked =>
        {
            Game.Pass((asked.Much ?? Rests) * BreachGame.Hour);
            // Whatever was hit meanwhile lies there already, and nothing flies.
            hits = Game.Hits.Count;
        }) { Much = new("hours", .01f, 200) });
    }

    public IReadOnlyList<DeveloperPage> Pages => pages ??=
    [new("breach", "The breach", page =>
    {
        page.Under("The gun fires at");
        foreach (string part in (string[])[BreachMap.Stretch, BreachMap.Door, BreachMap.Inner]) page.Button(Called(part), PageLines.Command("words.do", $"aim {part}"), "The shot lands six seconds later.");
        page.Under("The road");
        page.Button("The next wagon sets out", "words.do wagon", "It waits before the wall until all of a stretch is gone.");
        page.Under("The masons");
        page.Button("Twelve more stones", "words.do stone", "Each course takes one, and there are nine to each half of the work.");
        page.Button("Rest until tomorrow", "words.do rest 24", "They work from seven to seven.");
        page.Says("Past the long hedge the wall isn't there, and all of this goes on by the list.");
    })];
    private DeveloperPage[]? pages;

    private string? Meant(Asked asked)
    {
        if (asked.To is string named) return named;
        Vector3 from = feet + Vector3.UnitY * eyes;
        SpatialHit hit = engine.Spatial.PickVoxel(new(Session, from, looking, Points));
        if (!hit.Present) return null;
        Vector3 cube = (from + looking * ((float)hit.Distance + .05f)) / BreachMap.Cube;
        (int x, int y, int z) = ((int)MathF.Floor(cube.X), (int)MathF.Floor(cube.Y), (int)MathF.Floor(cube.Z));
        foreach (BreachMap.Built one in BreachMap.Cubes) if (one.X == x && one.Y == y && one.Z == z) return one.Part;
        return null;
    }

    // What there is to see.

    private Spot? CartAt() => Game.Journeys.TryGet(BreachGame.Cart, out Journey? one) && one.InPlay ? one.SpotAt(one.Body - BreachMap.Trace) : null;
    private IEnumerable<Ongoing> InTheAir() => Game.Sites.Ongoing.Where(one => one.What == BreachGame.Shot);
    private Ongoing? Works => Game.Sites.Ongoing.FirstOrDefault(one => one.What == BreachGame.Mends);

    public void Publish()
    {
        ulong id = 1;
        double now = Game.Clock.Now;
        bodies.SeenFrom = seenFrom ?? feet;
        Vector3 gun = BreachMap.GunAt + Vector3.UnitY * .2f, aims = Vector3.Normalize(-BreachMap.GunAt);
        float turned = Facing.Yaw(aims);
        world.Draw(id++, new Box(gun + Vector3.UnitY * .35f, new(.9f, .5f, 1.5f), Oak), turned);
        world.Draw(id++, new Box(gun + aims * .6f + Vector3.UnitY * .85f, new(.4f, .4f, 2.2f), Iron), turned);
        foreach (ActorId who in Game.Roster.Here)
        {
            string name = Game.Ledger.OriginOf(who).Name;
            if (name == BreachGame.Player) continue;
            Standing one = Game.Roster.StandingOf(who);
            bool lies = one.Fate != Fate.Alive;
            Vector3 at = one.Feet;
            float yaw = name == BreachGame.Gunner ? turned : one.Yaw;
            if (Works is Ongoing work && Array.IndexOf(BreachGame.Masons, name) is >= 0 and var mason && !lies)
            {
                Vector3 hole = BreachMap.HoleOf(work.Part.Name);
                at = hole + new Vector3(mason == 0 ? -1.9f : 1.9f, 0, -1.2f);
                yaw = MathF.PI;
            }
            if (!bodies.Show(FirstBody + who.Value, LooksLike[name], lies ? Move.Lie : Move.Stand, at, lies ? yaw + MathF.PI : yaw, now))
                world.Draw(id++, new Box(at + Vector3.UnitY * (lies ? .15f : .87f), lies ? new(.45f, .3f, 1.75f) : new(.45f, 1.75f, .45f), Clay), yaw);
        }
        if (CartAt() is Spot cart)
        {
            world.Draw(id++, new Box(cart.Feet + Vector3.UnitY * .65f, new(BreachMap.CartSize.X, .5f, BreachMap.CartSize.Z), Oak), cart.Yaw);
            world.Draw(id++, new Box(cart.Feet + Vector3.UnitY * 1.15f, new(BreachMap.CartSize.X - .2f, .5f, BreachMap.CartSize.Z - .3f), Sacks), cart.Yaw);
            for (int i = 0; i < 4; i++) world.Draw(id++, new Box(cart.Feet + new Vector3((i % 2 * 2 - 1) * .52f, .3f, (i / 2 * 2 - 1) * .55f), new(.12f, .6f, .6f), Iron), cart.Yaw);
        }
        for (int i = 0; i < Math.Min(Game.Stock.Stones, 40); i++) world.Draw(id++, new Box(BreachMap.HeapAt + new Vector3(i % 4 * .5f - .75f, .15f + i / 12 * .3f, i / 4 % 3 * .4f - .4f), new(.46f, .28f, .36f), Pale));
        if (Works is Ongoing laid && wall.IsHere)
        {
            // A scaffold with a course of dressed stone on it for each that is done. It bars nobody's way.
            Vector3 hole = BreachMap.HoleOf(laid.Part.Name);
            for (int i = 0; i < 4; i++) world.Draw(id++, new Box(hole + new Vector3((i % 2 * 2 - 1) * 1.7f, 1.5f, i / 2 * .5f - 1), new(.08f, 3, .08f), Oak));
            for (int i = 0; i < 2; i++) world.Draw(id++, new Box(hole + new Vector3(0, 2.1f + i * .9f, -.75f), new(3.6f, .05f, .55f), Oak));
            for (int i = 0; i < (int)laid.Much; i++) world.Draw(id++, new Box(hole + new Vector3(i % 5 * .55f - 1.1f, 2.26f + i / 5 * .9f, -.75f), new(.46f, .28f, .36f), Pale));
        }
        foreach (Ongoing one in InTheAir())
        {
            if (one.Much > 0) continue;
            float along = (float)Math.Clamp((now - one.Since) / (one.Next - one.Since), 0, 1);
            Vector3 to = BreachMap.HoleOf(one.Part.Name) + Vector3.UnitY * 1.2f, from = gun + Vector3.UnitY;
            world.Draw(id++, new Box(Vector3.Lerp(from, to, along) + Vector3.UnitY * (4 * 18 * along * (1 - along)), new(.35f, .35f, .35f), Iron));
            if (now - one.Since < Seen) id = new Flash(from + aims * 1.6f, 1.6f, one.Since).Draw(world, id, (float)((now - one.Since) / Seen));
        }
        for (int i = Game.Hits.Count - 1; i >= 0 && now - Game.Hits[i].At < Seen; i--)
            id = new Flash(BreachMap.HoleOf(Game.Hits[i].Part) + Vector3.UnitY * 1.2f, 2.5f, Game.Hits[i].At).Draw(world, id, .3f + .7f * (float)((now - Game.Hits[i].At) / Seen));
        world.Publish();
    }

    public string Notice(Func<InputAction, string, string> key)
    {
        List<string> lines = [$"{Hour(Game.Clock.Now)}. {string.Join(" ", ((string[])[BreachMap.Stretch, BreachMap.Inner, BreachMap.Door]).Where(part => part == BreachMap.Stretch || Game.Part(part).Left != Left.Whole).Select(HowIs))}"];
        lines.Add($"In the store are {Game.Stock.Grain} sacks of grain. The gun has {Game.Stock.Shots} shot{(Game.Stock.Shots == 1 ? "" : "s")} left.{string.Concat(Game.Journeys.All.Where(one => one.Held?.By == BreachMap.GateOfTheRoad).Select(one => $" The {one.Name} waits before the wall."))}");
        if (Works is Ongoing work) lines.Add($"The masons are at {Called(work.Part.Name)}, with {work.Much:0} of {BreachGame.Courses} courses laid{(Game.Stock.Stones == 0 ? ", and wait for stone" : "")}.");
        else if (Game.Stock.Stones == 0) lines.Add("The masons have no stone.");
        return string.Join('\n', lines);
    }

    private string HowIs(string part) => (part, Game.Part(part).Left) switch
    {
        (BreachMap.Door, Left.Whole) => "The door of the porch is shut.",
        (BreachMap.Door, _) => "The door of the porch is gone.",
        (_, Left.Whole) => $"{Capital(Called(part))} is whole.",
        (_, Left.Damaged) => $"{Capital(Called(part))} has a piece out of its top.",
        (_, Left.Through) => $"{Capital(Called(part))} has a hole that a person gets through.",
        _ => $"{Capital(Called(part))} has a gap that a wagon gets through.",
    };

    private static string Called(string? part) => part switch { BreachMap.Stretch => "the wall across the road", BreachMap.Inner => "the wall behind the porch", BreachMap.Door => "the door of the porch", _ => $"the {part}" };
    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];
    private static string Hour(double at) => string.Create(CultureInfo.InvariantCulture, $"Day {(int)(at / BreachGame.Day) + 1}, {TimeSpan.FromSeconds(at % BreachGame.Day):hh\\:mm\\:ss}");

    public string Help(Func<InputAction, string, string> key) =>
        $"{key(Scenes.Keys.FireGun, " has the gun fire at what you point at. ")}{key(Scenes.Keys.CallWagon, " sends a wagon. ")}{key(Scenes.Keys.BringStone, " brings stone. ")}{key(Scenes.Keys.Rest, " rests twelve hours.")}".Trim();

    public JsonObject? Observe() => new()
    {
        ["now"] = Game.Clock.Now, ["happened"] = Game.Happenings.Count, ["wall"] = wall.IsHere ? "here" : wall.IsLoading ? "loads" : "away", ["stock"] = $"{Game.Stock}", ["orders"] = Game.Orders.Count, ["wagon is out"] = Game.WagonIsOut,
        ["parts"] = new JsonObject(Game.Sites.All.SelectMany(site => site.Parts).Select(part => KeyValuePair.Create(part.Name, (JsonNode?)JsonValue.Create($"{part.Left}, make {part.Make}")))),
        ["goes on"] = new JsonArray([.. Game.Sites.Ongoing.Select(one => (JsonNode?)JsonValue.Create($"{one} {one.Much:0} until {one.Next:0.0}"))]),
        ["road"] = new JsonArray([.. Game.Journeys.All.Select(one => (JsonNode?)JsonValue.Create($"{one.Name} at {one.At(Game.Clock.Now):0.0}{(one.InPlay ? ", here" : "")}{(one.Held is null ? "" : ", waits")}"))]),
    };

    // Saves.

    public string Written() => JsonSerializer.Serialize(Game.Save(MathF.Atan2(looking.X, -looking.Z)), AsJson.Whole);
    public string Everything() => Written();
    public Func<Making, IScene> Kept() => From(Written());

    internal static Func<Making, IScene> From(string text)
    {
        BreachSave saved = JsonSerializer.Deserialize<BreachSave>(text, AsJson.Whole)!;
        return making => new BreachScene(making, saved);
    }

    public void Dispose()
    {
        while (owned.TryPop(out IDisposable? one)) one.Dispose();
        world.Dispose();
    }

    // For whoever plays in words.

    public void About(List<Thing> things)
    {
        // The parts go by the names by which the gun is told of them.
        things.Add(new Thing(BreachMap.Stretch, ThingKind.Place, new(0, 0, 1.6f), new(.8f, 2.5f)) { OnMap = true });
        things.Add(new Thing(BreachMap.Door, ThingKind.Place, BreachMap.HoleOf(BreachMap.Door) + new Vector3(0, 0, 1.2f), new(.8f, 2)));
        things.Add(new Thing(BreachMap.Inner, ThingKind.Place, BreachMap.HoleOf(BreachMap.Inner) + new Vector3(0, 0, 1.2f), new(.8f, 2.5f)));
        things.Add(new Thing("bench", ThingKind.Something, new(75, 0, 12), new(1, .5f)) { OnMap = true });
        things.Add(new Thing("gun", ThingKind.Something, BreachMap.GunAt, new(1.2f, 1.2f)));
        things.Add(new Thing("stones", ThingKind.Something, BreachMap.HeapAt, new(1.1f, .6f)));
        things.Add(new Thing("store", ThingKind.Something, new(4.5f, 0, -33), new(3.2f, 3)));
        if (CartAt() is Spot cart) things.Add(new Thing("wagon", ThingKind.Something, cart.Feet, new(1, 1.4f)));
        foreach (ActorId who in Game.Roster.Here)
            if (Game.Ledger.OriginOf(who).Name is var name && name != BreachGame.Player) things.Add(new Thing(name, ThingKind.Someone, Game.Roster.StandingOf(who).Feet, new(.3f, 1.75f)));
    }

    public long Happened => Game.Happenings.Count;
    public void HappenedSince(long number, List<Happening> into) => Game.Happenings.Since(number, into);
    public string Say(Happening known) => known.What switch
    {
        BreachGame.Fires => $"The gun fires at {Called(known.Who)}.",
        BreachGame.Silent => "The gun stays silent.",
        BreachGame.Struck => $"The shot hits {Called(known.Who)}.",
        BreachGame.Opens => $"{Capital(Called(known.Who))} lets {known.With} through now.",
        BreachGame.Closes => $"{Capital(Called(known.Who))} doesn't let {known.With} through any more.",
        BreachGame.Mended => $"{Capital(Called(known.Who))} is whole again.",
        BreachGame.Begin => $"The masons set to work at {Called(known.Who)}.",
        BreachGame.Leaves => $"The {known.Who} sets out.",
        BreachGame.Waits => $"The {known.Who} comes to the wall and waits.",
        BreachGame.Goes => $"The {known.Who} goes through the wall.",
        BreachGame.Arrives => $"The {known.Who} arrives.",
        BreachGame.Lost => $"The {known.Who} gets no further.",
        BreachGame.Dies => $"The {known.Who} falls down dead.",
        _ => known.What,
    };
}
