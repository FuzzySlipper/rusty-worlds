using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Cubes;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Walking;

namespace Crossroads.Barrels;

/// <summary>
/// The street with four barrels of powder in it. One shoots at them, throws a flask with a fuse, or has one go off from the developer menu, and reads on the page how much
/// of it reached whom.
/// </summary>
internal sealed class BarrelsScene : IScene
{
    private const ulong FirstBody = 100_000;
    private const string Burning = "a burning fuse", Attack = "your throw or shot", Flies = "your arrow";
    private static readonly Color Oak = new(.42f, .30f, .19f, 1), Clay = new(.55f, .30f, .20f, 1), Shaft = new(.85f, .80f, .65f, 1), Spark = new(1, .75f, .2f, 1), Fire = new(1, .5f, .1f, 1), Smoke = new(.25f, .24f, .23f, 1),
        Whole = new(.35f, .72f, .30f, 1), Low = new(.80f, .25f, .15f, 1);
    private static readonly string[] Reaches = ["3", "4.5", "6"];

    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly WalkGrid grid;
    private readonly RosterThings people;
    private Vector3 looking = -Vector3.UnitZ, carried;
    private Vector3? seenFrom;
    private CharacterObstacle[] solid = [];
    private ulong solidAt;

    internal BarrelsScene(Making making)
    {
        world = making.World([.. StreetMap.Boxes.Where(box => box != StreetMap.Barrel), .. Shut.Select(box => box with { HasModel = false }), BarrelsGame.LowWall],
            cubes: new CubeScene(making.Engine, making.Drawn, StreetMap.InCubes, StreetMap.AlsoInCubes));
        bodies = making.Own(new Bodies(making.Engine, world, MoveTable.Read()));
        Game = new BarrelsGame(making.Engine.Spatial, Session);
        Ground = new WalkGround(Game.Barriers);
        grid = world.WaysOf(1, Game.Shut);
        grid.Derive(new(StreetMap.West, -1, StreetMap.WallZ), new(StreetMap.East, 3, StreetMap.South));
        people = new RosterThings(Game.Ledger, Game.Roster, Game.Player, new BodySize(.85f, .3f), (who, _) => new Thing(Game.NameOf(who), ThingKind.Someone, default, default));
        making.Play.Takes(Attack, () => Game.Attacking, canAct: true);
        making.Play.Takes(Flies, () => Game.Strikes.Shots.Length > 0, canAct: true);
        making.Play.Takes(Burning, () => !Game.Blasts.Lit.IsEmpty, canAct: true);
    }

    // Every door of the street is shut, and the wall by the neighbour's house stands here by day too.
    private static IEnumerable<Box> Shut => [StreetMap.Gate, StreetMap.Shutter, StreetMap.HouseDoor.Box, StreetMap.ShopDoor.Box, StreetMap.InnDoor.Box, StreetMap.Postern.Box, StreetMap.Wall, StreetMap.WallEnd];

    internal BarrelsGame Game { get; }
    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid;
    public Vector3 PlayerFeet => StreetMap.PlayerStart;
    public float PlayerYawDegrees => 0;
    public string Place => Scenes.Keys.Barrels;
    public string PlayersPlace => BarrelsGame.Street;
    public string PlaceAt(Vector3 feet) => BarrelsGame.Street;
    public BodySize? BodyOf(ActorId who) => Game.Roster.StandingOf(who).Body;
    public Inspector? Inspector => field ??= new(Game.Roster, Game.Ledger, Game.NameOf, at => $"{at:0} s", () => Game.Player);
    public StrikeLog? Blows => Game.Strikes.Log;
    public string? Held => Game.IsUp ? null : "You are down. Start again.";
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) =>
    [
        new PeopleOverlay(Game.Roster, Game.NameOf), new BodiesOverlay(Game.Roster, Game.Strikes), new BlowsOverlay(Game.Strikes.Log!, Game.Roster), new BlastsOverlay(Game.Blasts, Game.Roster),
        new DoorsOverlay(Game, () => grid), new GridOverlay(() => grid, Ground.Barriers),
    ];

    /// <summary>What the player's body meets beside the walls: the barrels.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            if (solidAt == Game.Revision) return solid;
            solidAt = Game.Revision;
            return solid = Array.ConvertAll(Game.Shut.Colliders.ToArray(), one => new CharacterObstacle(one.Entity, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), one.Min, one.Max, true, Vector3.Zero, Vector3.Zero));
        }
    }

    /// <summary>There is no water here. A blast takes them along as a current would, and walls stop them all the same.</summary>
    public (CharacterMovementRequest Swims, Vector3 Carries) Water(Vector3 feet) => (default, carried);

    public void Look(Vector3 forward) => looking = forward;
    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;
    public void Reshape(BodySize player) => Game.Roster.Reshape(Game.Player, new Body(player));

    public void Step(float seconds, Vector3 playerFeet)
    {
        carried = Game.Step(seconds, playerFeet, looking);
        grid.Update();
    }

    public IReadOnlyList<Key> Keys { get; } =
        [Key.Of(Scenes.Keys.Shoot, new Asked(BarrelsGame.Shoots)), Key.Of(Scenes.Keys.Throw, PlayerKey.While(new Asked(BarrelsGame.Lights), new Asked(BarrelsGame.Throws)))];

    public void Offer(Actions actions)
    {
        actions.Add(new(BarrelsGame.Shoots, "Shoots an arrow, at something or straight ahead. A barrel that it meets goes off.", _ => Game.Begin(BarrelsGame.Shoots)) { On = ActsOn.WhatIsSeen, Takes = Attack, Refuses = _ => Busy });
        actions.Add(new(BarrelsGame.Lights, "Lights a flask of powder in your hand. It goes off two and a half seconds later, wherever it is then.", _ => Game.LightsOne())
        {
            Plain = true, Takes = Burning, Refuses = _ => Busy ?? (Game.Holds ? new(RefusalKind.NotReady, "You have one in your hand that burns.") : null),
        });
        actions.Add(new(BarrelsGame.Throws, "Throws the flask that burns in your hand, or lights one as you throw it, at something or straight ahead.", _ => Game.Begin(BarrelsGame.Throws)) { On = ActsOn.WhatIsSeen, Takes = Attack, Refuses = _ => Busy });
        actions.Add(new("set-off", "A barrel goes off by itself.", asked => Game.SetsOff(asked.To!))
        {
            On = ActsOn.AChoice, NeedsOne = true, Choices = () => BarrelsGame.BarrelsAt.Select((_, i) => BarrelsGame.Called((ulong)i + 1)), Takes = Burning,
            Refuses = asked => Game.Stands(asked.To!) ? null : new(RefusalKind.AgainstTheRules, "That one is gone."),
        });
        actions.Add(new("wide", "How far a barrel goes, in metres.", asked => Game.Reach = (float)asked.Much!) { Much = new("metres", 1, 10), NeedsMuch = true });
        actions.Add(new("even", "A blast is as strong at its edge as in the middle, or no longer.", _ => Game.Even = !Game.Even));
        actions.Add(new("thin-walls", "Half of a blast gets through a thin wall, or nothing does.", _ => Game.ThroughThin = !Game.ThroughThin));
        actions.Add(new("they-run", "People run from what is about to go off, or stand there.", _ => Game.TheyRun = !Game.TheyRun));
    }

    private Refusal? Busy => Game.Attacking ? new(RefusalKind.NotReady, "You are still at your last one.") : null;

    public IReadOnlyList<DeveloperPage> Pages => pages ??= [new("barrels", "The barrels", page =>
    {
        page.Under("Have one go off");
        for (int i = 0; i < BarrelsGame.BarrelsAt.Length; i++)
        {
            string barrel = BarrelsGame.Called((ulong)i + 1);
            page.Button(Where[i], PageLines.Command("words.do", $"set-off {barrel}"), "It belongs to nobody. What it sets off follows a moment later.", Game.Stands(barrel) ? null : "It is gone. Start again to have it back.");
        }
        page.Button("All as it was", "words.do restart", "The barrels stand there again, and everybody is up.");
        page.Under("What a blast is like");
        page.Choice("How far a barrel goes", Game.Reach.ToString(CultureInfo.InvariantCulture), Reaches.Select(far => ($"{far} m", PageLines.Command("words.do", $"wide {far}"))));
        page.Switch("As strong at its edge", Game.Even, "words.do even", "words.do even", "Otherwise nothing is left of it there.");
        page.Switch("Half gets through a thin wall", Game.ThroughThin, "words.do thin-walls", "words.do thin-walls", "The low walls and the doors are thin, and the houses aren't.");
        page.Switch("People run from what burns", Game.TheyRun, "words.do they-run", "words.do they-run");
        page.Under("The last blast");
        if (Game.Blasts.Last is null) page.Says("Nothing has gone off yet.");
        foreach (string line in LastBlast()) page.Says(line);
        page.Says("The overlay \"blasts\" draws it in the street: the three looks to each person, green where nothing was in the way.");
    })];
    private DeveloperPage[]? pages;
    private static readonly string[] Where = ["By the shop", "Before the low wall", "In the middle", "By the neighbour's wall"];

    /// <summary>How much of the last one reached whom, and what that did to them.</summary>
    private List<string> LastBlast()
    {
        List<string> lines = [];
        foreach (ref readonly BurstMet one in Game.Blasts.LastMet)
            lines.Add(one.Who is ActorId who ? string.Create(CultureInfo.InvariantCulture, $"{NameOf(who)}, {one.Away:0.0} m off: {one.Share * 100:0}%, {(one.Share <= 0 ? "nothing" : $"{Points(one.Lost)} of {BarrelsGame.Whole} health")}")
                : string.Create(CultureInfo.InvariantCulture, $"{BarrelsGame.Called(one.Thing!.Value.Key)}, {one.Away:0.0} m off: {one.Share * 100:0}%"));
        return lines;
    }

    private string NameOf(ActorId who) => who == Game.Player ? "you" : Game.NameOf(who);

    public string Notice(Func<InputAction, string, string> key)
    {
        string you = Game.IsUp ? $"{Game.HealthOf(Game.Player):0} of {BarrelsGame.Whole} health" : $"down. {key(Scenes.Keys.Restart, " starts again")}".TrimEnd('.', ' ');
        string last = Game.Blasts.Last is Burst blast ? $"The last blast ({(blast.Thing is Breakable thing ? BarrelsGame.Called(thing.Key) : blast.Of.Name)}): {(LastBlast() is { Count: > 0 } met ? string.Join("; ", met) : "it reached nobody")}." : "Nothing has gone off yet.";
        return $"You: {you}. {key(Scenes.Keys.Shoot, " shoots at a barrel. ")}{key(Scenes.Keys.Throw, " held down lights a flask, and let go throws it. ")}\n{last}";
    }

    public void Publish()
    {
        ulong id = 1;
        bodies.SeenFrom = seenFrom ?? Game.Roster.StandingOf(Game.Player).Feet;
        foreach (Door barrel in Game.All)
        {
            Vector3 size = barrel.Max - barrel.Min, middle = (barrel.Min + barrel.Max) / 2;
            if (!world.Show("barrel", middle with { Y = barrel.Min.Y })) world.Draw(id++, new Box(middle, size, Oak));
        }
        foreach (ActorId who in Game.Roster.Here)
        {
            if (who == Game.Player) continue;
            Standing one = Game.Roster.StandingOf(who);
            bool lies = one.Fate != Fate.Alive;
            if (!bodies.Show(FirstBody + who.Value, Game.NameOf(who), lies ? Move.Lie : Move.Stand, one.Feet, lies ? one.Yaw + MathF.PI : one.Yaw, Game.Now))
                world.Draw(id++, new Box(one.Feet + Vector3.UnitY * (lies ? .15f : .87f), lies ? new(.45f, .3f, 1.75f) : new(.45f, 1.75f, .45f), Clay), one.Yaw);
            float health = (float)(Game.HealthOf(who) / BarrelsGame.Whole);
            if (health is > 0 and < 1) world.Draw(id++, new Box(one.Feet + Vector3.UnitY * (one.Body.Height + .2f), new(.7f * health, .06f, .06f), health < .35f ? Low : Whole), Facing.Yaw(looking));
        }
        foreach (ref readonly Shot shot in Game.Strikes.Shots) world.Draw(id++, new Box(shot.At, new(.05f, .05f, .7f), Shaft), Facing.Yaw(shot.Way));
        foreach (ref readonly Lit one in Game.Blasts.Lit)
        {
            if (one.Thing is not null) continue;
            // The one in their own hand is to be seen too, a little to the right.
            Vector3 at = one.Holder == Game.Player ? one.At + Vector3.Normalize(Vector3.Cross(looking, Vector3.UnitY) + new Vector3(0, .0001f, 0)) * .22f : one.At;
            world.Draw(id++, new Box(at, new(.11f, .14f, .11f), Clay), one.Turn);
            world.Draw(id++, new Box(at + Vector3.Transform(Vector3.UnitY * .09f, one.Turn), new(.035f, .05f, .035f), Spark) { Shines = true }, one.Turn);
        }
        foreach (Flash flash in Game.Flashes)
        {
            float along = (float)((Game.Now - flash.Since) / BarrelsGame.Seen), burns = 1 - along * 4;
            for (int i = 0; i < 9; i++)
            {
                // Bits that fly out and up, each its own way, and always the same for the same one.
                float turn = i * 2.4f, up = .35f + i % 3 * .3f, out_ = flash.Reach * .45f * MathF.Sqrt(along) * (.6f + i % 4 * .15f);
                Vector3 to = flash.At + new Vector3(MathF.Cos(turn) * out_, up * out_ + along * .8f, MathF.Sin(turn) * out_);
                world.Draw(id++, new Box(to, new Vector3(.55f * (1 - along) + .05f), burns > 0 ? Fire : Smoke) { Shines = burns > 0 }, Quaternion.CreateFromYawPitchRoll(turn, up, along));
            }
            if (burns > 0) world.Draw(id++, new Box(flash.At, new Vector3(1.6f * burns + .2f), Spark) { Shines = true }, Quaternion.CreateFromYawPitchRoll(.6f, .6f, 0));
        }
        world.Publish();
    }

    public void Dispose() => world.Dispose();

    public JsonObject? Observe()
    {
        JsonObject seen = new() { ["now"] = Game.Now, ["barrels"] = new JsonArray([.. Game.All.Select(one => JsonValue.Create(BarrelsGame.Called(one.Key)))]) };
        foreach (ActorId who in Game.Roster.Here) seen[Game.NameOf(who)] = $"{Game.Roster.StandingOf(who).Feet} {Game.HealthOf(who):0.##} {Game.Ledger.FateOf(who)}";
        seen["arrows"] = new JsonArray([.. Game.Strikes.Shots.ToArray().Select(shot => JsonValue.Create($"{shot.At}"))]);
        seen["burning"] = new JsonArray([.. Game.Blasts.Lit.ToArray().Select(one => JsonValue.Create($"{one.Of.Name} {one.At} {one.Fuse:0.###}"))]);
        seen["blasts"] = Game.Blasts.Count;
        seen["tried"] = $"{Game.Reach} {Game.Even} {Game.ThroughThin} {Game.TheyRun}";
        return seen;
    }

    // For whoever plays in words.

    public void About(List<Thing> things)
    {
        // Out to its corners, for a look ends at its side.
        foreach (Door barrel in Game.All) things.Add(new Thing(BarrelsGame.Called(barrel.Key), ThingKind.Something, ((barrel.Min + barrel.Max) / 2) with { Y = barrel.Min.Y }, new(.5f, .92f)));
        people.About(things);
    }

    public void Describe(string id, List<Fact> facts)
    {
        foreach (ActorId who in Game.Roster.Here)
            if (Game.NameOf(who) == id)
            {
                double health = Math.Round(Game.HealthOf(who));
                facts.Add(new Fact("health", health, Game.Ledger.FateOf(who) switch { Fate.Dead => "dead", Fate.Down => "down", _ => $"{health} of {BarrelsGame.Whole} health" }));
            }
    }

    public void Here(List<Fact> facts) => facts.Add(new Fact("health", Math.Round(Game.HealthOf(Game.Player)), $"you have {Game.HealthOf(Game.Player):0} of {BarrelsGame.Whole} health"));
    public long Happened => Game.Happenings.Count;
    public void HappenedSince(long number, List<Happening> into) => Game.Happenings.Since(number, into);
    public string Say(Happening known) => known.What switch
    {
        "burst" => $"The {known.With} goes off.",
        "hurt" => $"{Named(known.Who)} {(known.Who == "player" ? "lose" : "loses")} {Points(known.Much ?? 0)} health.",
        "dies" => $"{Named(known.Who)} dies.",
        _ => $"{Named(known.Who)} {(known.Who == "player" ? "go" : "goes")} down.",
    };

    /// <summary>So much health in words. At the very edge of a blast it is a part of a point, which isn't nothing.</summary>
    internal static string Points(double health) => health is > 0 and < 1 ? "less than 1" : health.ToString("0", CultureInfo.InvariantCulture);

    private static string Named(string? who) => who == "player" ? "You" : who is null ? "Somebody" : char.IsUpper(who[0]) ? who : $"The {who}";
}
