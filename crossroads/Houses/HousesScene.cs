using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Letter;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Conversing;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Lasting;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Questing;
using RustyWorlds.Reading;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Houses;

/// <summary>
/// Two timber houses by a road, of which one can be set alight, or blown up. Near you the Engine's fire burns them cube by cube. Past the barn nobody sees them, and there the
/// clock's list says what burns. In the left house a letter lies upstairs.
/// </summary>
internal sealed class HousesScene : IScene
{
    private const float Reach = 3, Throws = 7, Hand = 1.8f, Rests = 10;
    private const string Fuse = "a burning fuse", Drawer = "letter";
    private static readonly Color Grass = new(.30f, .42f, .24f, 1), Road = new(.46f, .40f, .31f, 1), Barn = new(.40f, .25f, .20f, 1), Hedge = new(.16f, .28f, .16f, 1), Stone = new(.5f, .5f, .48f, 1),
        Paper = new(.93f, .90f, .78f, 1), Powder = new(.2f, .2f, .22f, 1), Glow = new(1, .5f, .12f, 1), Apron = new(.30f, .34f, .52f, 1), Shawl = new(.62f, .30f, .26f, 1), Bucket = new(.55f, .56f, .60f, 1), Coat = new(.42f, .16f, .14f, 1), Brass = new(.66f, .50f, .22f, 1), Spout = new(.70f, .82f, .92f, 1);
    private static readonly Vector3 West = new(-16, -1, -14), East = new(66, 8, 24);

    // The barn and the long hedge stand so that nobody who is past them sees the houses.
    private static readonly Box[] Boxes =
    [
        new(new(25, -.5f, 5), new(90, 1, 46), Grass),
        new(new(25, .005f, 4), new(90, .03f, 3.2f), Road),
        new(new(29, 3, -6.5f), new(5, 6, 17), Barn),
        new(new(38, 2.5f, 13), new(1.5f, 5, 24), Hedge),
        new(new(25, 1.5f, -16), new(90, 3, 1), Hedge),
        new(new(25, 1.5f, 26), new(90, 3, 1), Hedge),
        new(new(-18, 1.5f, 5), new(1, 3, 43), Hedge),
        new(new(68, 1.5f, 5), new(1, 3, 43), Hedge),
        // The well, from which the water comes.
        new(new(4, .45f, 8.5f), new(1.2f, .9f, 1.2f), Stone),
    ];

    /// <summary>What a part is called by whoever plays, by its name on the plan.</summary>
    private static readonly Dictionary<string, string> Called = new()
    {
        [HouseMap.Front] = "front room", [HouseMap.Back] = "back room", [HouseMap.Door] = "door", [HouseMap.Stair] = "stair", [HouseMap.UpperFront] = "upper front room",
        [HouseMap.UpperBack] = "upper back room", [HouseMap.RoofFront] = "roof at the front", [HouseMap.RoofBack] = "roof at the back",
    };

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly DaySky sky;
    private readonly WalkGrid grid;
    private readonly VoxelScenePresentation drawn;
    private readonly VoxelBodyPresentation pieces;
    private readonly DynamicsWorld falling;
    private readonly VoxelUpkeep kept;
    private readonly NearFire? near;
    private readonly Stack<IDisposable> owned = [];
    // The cubes that are others now than what is drawn, for each house, and those of them that lie on the ground already as pieces.
    private readonly HashSet<int>[] changed = [[], []], fallen = [[], []];
    private Vector3 feet, looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private float eyes = 1.62f;
    private bool away;

    /// <param name="making">What it is made of.</param>
    /// <param name="saved">How it was.</param>
    /// <param name="withoutFire">Whether to do as if the Engine had no fire here.</param>
    /// <param name="letter">Whether the letter is somebody's and has a story, on a longer road (<see cref="LetterDay"/>).</param>
    internal HousesScene(Making making, HousesSave? saved = null, bool withoutFire = false, bool letter = false)
    {
        engine = making.Engine;
        sky = new DaySky(engine);
        world = making.World(letter ? LetterMap.Boxes : Boxes, sky: sky, voxelSize: HouseMap.Cube);
        bodies = new Bodies(engine, world, MoveTable.Read());
        VoxelSceneMaterialBinding[] looks = [Of(Houses.Of.Timber, .50f, .36f, .22f), Of(Houses.Of.Thatch, .68f, .56f, .30f), Of(Houses.Of.Char, .055f, .05f, .05f)];
        falling = Own(engine.Dynamics.CreateWorld(new DynamicsWorldConfig(new Vector3(0, -9.81f, 0))));
        pieces = Own(engine.VoxelBodies.CreatePresentation(new VoxelBodyPresentationCreateRequest(looks) with { Drawing = VoxelBodyDrawing.Automatic, CornerOcclusion = .6f }));
        try
        {
            if (!withoutFire) near = Own(new NearFire(engine, Session));
        }
        catch (EngineCallException)
        {
            // There is no such fire where this runs, as in a browser perhaps. The list has it all then, and the scene says so.
        }
        Game = new HousesGame(near, saved: saved, helpers: letter ? LetterMap.Neighbours : [.. Helper.Two, Helper.Firemen], letter: letter) { Shows = Shows, Falls = Falls };
        if (near is not null) near.Became = (house, cube, now) => Game.Became(Game.Houses[house], cube, now);
        engine.Voxel.ConfigureVertexOcclusion(new(Session, .6f));
        engine.Voxel.ApplyEdits(new(Session, Game.Houses.SelectMany(house => Enumerable.Range(0, HouseMap.Built.Length).Where(cube => house[cube] != Houses.Of.Nothing)
            .Select(cube => new VoxelEdit(0, VoxelEditKind.Set, AddressOf(house.Number, cube), (uint)house[cube]))).ToArray()));
        drawn = Own(engine.VoxelScenePresentation.ProjectScene(new(Session, looks)));
        engine.Dynamics.BindWorldCollision(new(falling, Session));
        kept = Own(new VoxelUpkeep(engine, Session, falling)
        {
            Scene = drawn, Drawn = pieces,
            Rules = new() { Ground = new[] { VoxelBodySceneRegion.Below(1) }, SmallestBody = 6, Debris = new(300) },
        });
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
        grid = world.WaysOf(1, .25f, 4, []);
        PlayerFeet = feet = saved?.Feet ?? (letter ? LetterMap.Comes : new(0, 0, 11));
        PlayerYawDegrees = (saved?.Yaw ?? (letter ? LetterMap.Looks : 0)) * 180 / MathF.PI;
        Keys = letter ? WithPeople() : [.. Hands, Key.Of(Scenes.Keys.Take, new Asked("take")), Key.Of(Scenes.Keys.Rest, new Asked("rest"))];
        making.Play.Takes(Fuse, () => Game.BombWaits, canAct: true);

        VoxelSceneMaterialBinding Of(Of of, float red, float green, float blue) =>
            new((uint)of, Own(engine.Graphics.CreateMaterial(new MaterialRequest(new Color(red, green, blue, 1), default, .9f, new Color(1, 1, 1, 1), default, 0, false))));
        T Own<T>(T one) where T : IDisposable
        {
            owned.Push(making.Own(one));
            return one;
        }
    }

    internal HousesGame Game { get; }
    internal NearFire? Fire => near;

    /// <summary>For a test: whether somebody has a body here, as they do from the first picture until the scene is left.</summary>
    internal bool HasBodies => bodies.MoverOf(FirstBody) is not null;
    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public string Place => Day is null ? Scenes.Keys.Houses : Scenes.Keys.Letter;
    private LetterDay? Day => Game.Day;
    public (Quests, Clock)? Wanted => Day is LetterDay day ? (day.Quests, Game.Clock) : null;
    public Journal? Journal => Day?.Journal;
    public ITalkViewRules? Talking => Day?.Asking;
    public void Talks(Func<string, bool> open)
    {
        if (Day is LetterDay day) day.Asking.Opens = open;
    }
    public ulong GroundRevision { get; private set; }
    public void IsSeen(bool seen) => sky.IsSeen(seen);

    /// <summary>Whether anything is followed here, for a developer who asks what has become of the letter.</summary>
    public Contents Contents => Game.TheLetter.Contents;
    public void Look(Vector3 forward) => looking = forward;
    public void Reshape(BodySize player) => eyes = player.Height * .93f;
    public string Said(double at) => Day is null ? Hour(at) : LetterMap.When(at);

    /// <summary>The ways through the houses change with their walls, and are looked for again when somebody asks.</summary>
    public WalkGrid Grid
    {
        get
        {
            if (!grid.Usable || grid.CollisionChanged) grid.Derive(Day is null ? West : LetterMap.West, Day is null ? East : LetterMap.East);
            return grid;
        }
    }

    public void Step(float seconds, Vector3 playerFeet)
    {
        feet = playerFeet;
        near?.Tells(seconds);
        Game.Step(seconds, feet);
        Follow();
        if (kept.Bodies.Count > 0) engine.Dynamics.Step(new(falling, seconds, 1, default));
        near?.Draws(seconds);
        near?.Goes(seconds);
        // Where the sky goes by the hour it never rains.
        if (Day is null) sky.Rains(Game.Rains ? NearFire.Rainfall : 0, IsUnderRoof());
    }

    /// <summary>Whether anything of a house is left over the player's head.</summary>
    private bool IsUnderRoof()
    {
        int x = (int)MathF.Floor(feet.X / HouseMap.Cube), z = (int)MathF.Floor(feet.Z / HouseMap.Cube);
        for (int house = 0; house < HouseMap.Houses.Length; house++)
        {
            (int across, int back) = (x - HouseMap.Houses[house].X, z - HouseMap.Houses[house].Z);
            if (across is < 0 or >= HouseMap.Wide || back is < 0 or >= HouseMap.Deep) continue;
            for (int y = Math.Max(0, (int)MathF.Ceiling((feet.Y + eyes) / HouseMap.Cube)); y < HouseMap.High; y++) if (Game.Houses[house][HouseMap.Index(across, y, back)] != Of.Nothing) return true;
        }
        return false;
    }

    // The cubes.

    private void Shows(House house, int cube, Of now)
    {
        changed[house.Number].Add(cube);
        near?.Changes(house.Number, cube, now);
    }

    /// <summary>What has nothing left to rest on comes down in one piece, while somebody is near enough to see it.</summary>
    private void Falls(House house, int part)
    {
        if (!SeesOne(house.Number)) return;
        // From the back to the front, from below, and from the left, as the Engine wants them.
        VoxelAddress[] all = [.. Enumerable.Range(0, HouseMap.Built.Length).Where(cube => HouseMap.Built[cube].Part == part && house[cube] != Of.Nothing && !fallen[house.Number].Contains(cube)).Select(cube => AddressOf(house.Number, cube))];
        if (all.Length == 0) return;
        for (int cube = 0; cube < HouseMap.Built.Length; cube++) if (HouseMap.Built[cube].Part == part && house[cube] != Of.Nothing) fallen[house.Number].Add(cube);
        kept.Keep(engine.VoxelBodies.Take(engine.VoxelBodies.Detach(new(Session, all)).Body), burns: false);
    }

    private bool SeesOne(int house) => !away && Vector3.Distance(feet, HouseMap.Middle(house, HouseMap.Wide / 2, 0, HouseMap.Deep / 2)) < HousesGame.Goes;

    /// <summary>Makes what is drawn and solid the same as what the houses are now, and has fall what hangs on nothing any more.</summary>
    private void Follow()
    {
        for (int i = 0; i < changed.Length; i++)
        {
            House house = Game.Houses[i];
            if (changed[i].Count > 0 || fallen[i].Count > 0)
            {
                VoxelEdit[] edits = [.. changed[i].Where(cube => !fallen[i].Contains(cube) || house[cube] != Of.Nothing).Order().Select(cube => house[cube] == Of.Nothing
                    ? new VoxelEdit(0, VoxelEditKind.Clear, AddressOf(i, cube), 0) : new VoxelEdit(0, VoxelEditKind.Set, AddressOf(i, cube), (uint)house[cube]))];
                changed[i].Clear();
                if (SeesOne(i))
                {
                    Loose(house, kept.Edit(edits));
                    if (fallen[i].Count > 0) Loose(house, kept.Changed(BoxOf(i)));
                }
                else if (edits.Length > 0)
                {
                    engine.Voxel.ApplyEdits(new(Session, edits));
                    engine.Dynamics.BindWorldCollision(new(falling, Session));
                    engine.VoxelScenePresentation.RefreshScene(drawn);
                }
                fallen[i].Clear();
                changed[i].Clear();
                GroundRevision++;
            }
            if (!SeesOne(i)) ClearUp(i);
        }
        near?.Follows();
    }

    /// <summary>What hung on nothing isn't part of the house any more.</summary>
    private void Loose(House house, VoxelUpkeepResult done)
    {
        foreach (VoxelEdit edit in done.Edits.Span)
        {
            if (edit.Kind != VoxelEditKind.Clear) continue;
            (_, int x, int z) = HouseMap.Houses[house.Number];
            int cube = HouseMap.Index((int)edit.Address.X - x, (int)edit.Address.Y, (int)edit.Address.Z - z);
            if (house[cube] != Of.Nothing) Game.Became(house, cube, Of.Nothing, fell: true);
        }
    }

    /// <summary>The pieces that lie by a house go when nobody is there to see it.</summary>
    private void ClearUp(int house)
    {
        if (kept.Bodies.Count == 0) return;
        foreach (LooseVoxelBody one in kept.Bodies.ToArray())
            if (engine.VoxelBodies.Read(one.Body).Transform.Translation.X < 0 == (house == 0)) kept.Release(one.Body)?.Body.Dispose();
    }

    private static VoxelAddress AddressOf(int house, int cube) => NearFire.PlaceOf(cube) is var (x, y, z) ? new(HouseMap.Houses[house].X + x, y, HouseMap.Houses[house].Z + z) : default;
    private static VoxelBodySceneRegion BoxOf(int house) => HouseMap.Houses[house] is var (_, x, z) ? new(new(x, 0, z), new(x + HouseMap.Wide, HouseMap.High, z + HouseMap.Deep)) : default;

    // What the player does.

    public IReadOnlyList<Key> Keys { get; }
    private static readonly Key[] Hands = [Key.Of(Scenes.Keys.SetFire, new Asked("light")), Key.Of(Scenes.Keys.ThrowWater, new Asked("douse")), Key.Of(Scenes.Keys.LayBomb, new Asked("bomb"))];

    // One key takes the letter when it is within reach, and talks to somebody otherwise, who then has all there is to say on a screen of its own.
    private Key[] WithPeople() =>
    [
        .. Hands, Key.Of(Scenes.Keys.Use, new Asked("use")) with { Actions = ["use", "take", "talk", .. Day!.Asking.Conversations.Verbs.Select(verb => verb.Name)] },
        Key.Of(Scenes.Keys.PutLetter, new Asked("put")), Key.Of(Scenes.Keys.BurnLetter, new Asked("burn-letter")), Key.Of(Scenes.Keys.Rest, new Asked("rest")), Key.Of(Scenes.Keys.Journal, new Asked(Notebook.OpenAction)),
    ];

    public void Offer(Actions actions)
    {
        if (Day is LetterDay day) OfferPeople(actions, day);
        actions.Add(new("light", "Holds your torch to what you point at, or to a part that you name.", asked => At(asked, Reach, Light)) { On = ActsOn.AChoice, Choices = Parts, Refuses = asked => Far(asked, Reach) });
        actions.Add(new("douse", "Throws a bucket of water over what you point at, or over a part that you name.", asked => At(asked, Throws, Douse)) { On = ActsOn.AChoice, Choices = Parts, Refuses = asked => Far(asked, Throws) });
        actions.Add(new("bomb", "Lays a bomb by what you point at, or by a part that you name. It goes off three seconds later, wherever you are by then.", asked => At(asked, Reach, (part, _) => Game.Bomb(part)))
        {
            On = ActsOn.AChoice, Choices = Parts, Takes = Fuse, Refuses = asked => Far(asked, Reach),
        });
        actions.Add(new("take", "Takes the letter out of its drawer, upstairs at the back of a house, or from the neighbour who has it.", _ => Game.TakeLetter(feet))
        {
            Refuses = _ => Day is not null ? CantTake() : Game.Letter switch
            {
                LetterIs.WithYou => new(RefusalKind.AgainstTheRules, "You have it."),
                LetterIs.InItsDrawer => IsAtItsDrawer ? null : new(RefusalKind.TooFar, $"You aren't at its drawer. That is upstairs at the back of the {HouseMap.Houses[Game.LetterIn].Name} house."),
                LetterIs.WithANeighbour => IsByTheWeaver ? null : new(RefusalKind.TooFar, "The weaver has it, and isn't beside you."),
                _ => new(RefusalKind.AgainstTheRules, "It is gone."),
            },
        });
        if (Day is null) actions.Add(new("rest", "Rests for so many minutes, which pass at once. Without a number it is ten.", asked => Pass((asked.Much ?? Rests) * 60)) { Much = new("minutes", 1, 600) });
        else actions.Add(new("rest", "Rests for so many hours, which pass at once. Without a number it is one.", asked => Pass((asked.Much ?? 1) * LetterMap.Hour)) { Much = new("hours", .1, 24) });
        actions.Add(new("neighbours", "The neighbours come with water when a house burns, or stay out of it.", _ => Game.Neighbours.Help = !Game.Neighbours.Help));
        actions.Add(new("firemen", "Sends word to the firemen, six with a pump. They come down the road, and their water gets up to the roof.", _ => Game.Neighbours.Tell(Firemen, Game.Clock.Now))
        {
            Refuses = _ => !Game.AnythingBurns ? new(RefusalKind.AgainstTheRules, "Nothing burns.") : !Game.Neighbours.Help ? new(RefusalKind.AgainstTheRules, "Nobody helps now.") : Game.Neighbours.Errand(Firemen) is null ? null : new(RefusalKind.AgainstTheRules, "They know of it."),
        });
        if (Day is null) actions.Add(new("rain", "Has it rain, or stop.", _ => Game.Rains = !Game.Rains));
    }

    /// <summary>What one can do besides where people live.</summary>
    private void OfferPeople(Actions actions, LetterDay day)
    {
        LetterAsking asking = day.Asking;
        actions.Add(new("use", "Takes the letter if it is within your reach, and otherwise talks to whoever stands nearest.", _ =>
        {
            if (CantTake() is null) Game.TakeLetter(feet);
            else asking.Talk(asking.Nearest()!);
        }) { Refuses = _ => CantTake() is null || asking.Nearest() is not null ? null : new(RefusalKind.TooFar, "Nobody stands near enough to talk to, and there is nothing to take.") });
        actions.Add(new("talk", "Talks to somebody.", asked => asking.Talk(Named(asked)))
        {
            On = ActsOn.WhatIsSeen, Nearest = true, Reach = LetterAsking.Range, Fits = thing => IsSomebody(thing) && asking.WhyNot(thing.Name) is null, Unfit = thing => IsSomebody(thing) ? asking.WhyNot(thing.Name) : null,
        });
        foreach (Verb verb in asking.Conversations.Verbs)
            actions.Add(new(verb.Name, verb.Says, asked => asking.Ask(Named(asked), verb.Name))
            {
                On = ActsOn.WhatIsSeen, Nearest = true, Reach = LetterAsking.Range, Fits = thing => IsSomebody(thing) && asking.Offers(thing.Name, verb.Name),
                Unfit = thing => IsSomebody(thing) ? asking.WhyNot(thing.Name) ?? $"There is no saying that to the {thing.Name} now." : null,
                Refuses = asked => (asked.Id ?? asked.To) is string who && asking.WhyNot(who, verb.Name) is string why ? new(RefusalKind.AgainstTheRules, why) : null,
            });
        actions.Add(new("put", "Puts the letter down: into the drawer beside you, or on the ground where you stand.", _ => day.PutsDown(DrawerBeside)) { Refuses = _ => WithoutIt() });
        actions.Add(new("burn-letter", "Holds your torch to the letter that you have.", _ => day.Burns()) { Refuses = _ => WithoutIt() });
        actions.Add(new("befalls", "Has one of the things happen that the smith's letter can be lost by.", asked => LetterWords.Befalls(Game, asked.To!))
        {
            On = ActsOn.AChoice, NeedsOne = true, Choices = () => LetterWords.Losses.Select(static loss => loss.Name), Refuses = asked => asked.To is string loss && LetterWords.WhyNot(Game, loss) is string why ? new(RefusalKind.AgainstTheRules, why) : null,
        });

        static string Named(in Asked asked) => (asked.Id ?? asked.To)!;
        static bool IsSomebody(Thing thing) => thing.Kind == ThingKind.Someone && (thing.Name == LetterMap.Weaver || LetterMap.Places.ContainsKey(thing.Name));
        Refusal? WithoutIt() => Game.Letter == LetterIs.WithYou ? null : new(RefusalKind.AgainstTheRules, "You don't have the letter.");
    }

    private bool IsAtItsDrawer => IsAt(Game.LetterIn);
    private bool IsAt(int house) => Vector3.Distance(feet + Vector3.UnitY * eyes / 2, DrawerOf(house)) <= Hand;
    private bool IsByTheWeaver => Game.Neighbours.Seen().Any(one => Game.Neighbours.Helpers[one.Who] == Helper.Weaver && Vector3.Distance(one.Feet, feet) < Hand);

    /// <summary>The house at whose drawer the player stands, as long as that is there.</summary>
    private int? DrawerBeside => Enumerable.Range(0, HouseMap.Houses.Length).Where(house => IsAt(house) && Game.TheLetter.HasDrawer(house)).Select(static house => (int?)house).FirstOrDefault();

    // Where the letter is somebody's, nobody says where it is but those who know.
    private Refusal? CantTake() => Game.Letter switch
    {
        LetterIs.WithYou => new(RefusalKind.AgainstTheRules, "You have it."),
        LetterIs.InItsDrawer when IsAtItsDrawer => null,
        LetterIs.WithANeighbour when IsByTheWeaver => null,
        LetterIs.OnTheGround when Vector3.Distance(Game.TheLetter.Fell, feet) < Hand => null,
        _ => new(RefusalKind.TooFar, "There is no letter within your reach."),
    };

    /// <summary>What the developer menu has for this place.</summary>
    public IReadOnlyList<DeveloperPage> Pages => pages ??= Day is not null ? [LetterWords.Page(Game)] :
    [new("houses", "The houses", page =>
    {
        page.Switch("The neighbours help", Game.Neighbours.Help, "words.do neighbours", "words.do neighbours", "They fetch water when a house burns, and one of them sees to the letter first.");
        page.Button("Send for the firemen", PageLines.Command("words.do", "firemen"), "Six with a pump come down the road when something burns. Their water gets up to the roof, and no bucket does.");
        page.Switch("It rains", Game.Rains, "words.do rain", "words.do rain", "It rains on what lies open to the sky: thatch lasts longer, and may go out. What burns indoors burns on.");
        page.Says("Past the barn the houses burn by the list. Come back, and you see how far they are.");
    })];
    private DeveloperPage[]? pages;

    private Vector3 DrawerAt => DrawerOf(Game.LetterIn);
    private static Vector3 DrawerOf(int house) => HouseMap.Middle(house, HouseMap.Drawer.X, HouseMap.Drawer.Y, HouseMap.Drawer.Z);
    private IEnumerable<string> Parts() => Game.Sites.All.SelectMany(site => site.Parts).Where(part => part.Left != Left.Gone).Select(Named);
    private static string Named(SitePart part) => $"{part.Site.Name}-{part.Name}".Replace(' ', '-');

    /// <summary>The part of a house that is meant, and where on it: what is looked at, or what of a named part is nearest.</summary>
    private (SitePart Part, Vector3 At)? Meant(Asked asked, float reach)
    {
        Vector3 from = feet + Vector3.UnitY * eyes;
        if (asked.To is string named)
        {
            if (Game.Sites.All.SelectMany(site => site.Parts).FirstOrDefault(part => Named(part) == named) is not SitePart part) return null;
            House its = Game.Houses[Game.Sites.All[0] == part.Site ? 0 : 1];
            int which = HousesGame.PartOf(part);
            (float Away, Vector3 At) nearest = (reach, default);
            // Water goes where it burns.
            if (asked.Do == "douse" && part.Site.IsNear)
                foreach (int cube in near!.Burning(its))
                    if (HouseMap.Built[cube].Part == which && NearFire.Middle(its.Number, cube) is var at && Vector3.Distance(from, at) is var far && far < nearest.Away) nearest = (far, at);
            if (nearest.At != default) return (part, nearest.At);
            for (int cube = 0; cube < HouseMap.Built.Length; cube++)
                if (HouseMap.Built[cube].Part == which && its[cube] != Of.Nothing && NearFire.Middle(its.Number, cube) is var at && Vector3.Distance(from, at) is var far && far < nearest.Away) nearest = (far, at);
            return nearest.At == default ? null : (part, nearest.At);
        }
        SpatialHit hit = engine.Spatial.PickVoxel(new(Session, from, looking, reach));
        if (!hit.Present) return null;
        Vector3 inside = from + looking * ((float)hit.Distance + HouseMap.Cube * .1f), cubes = inside / HouseMap.Cube;
        int house = inside.X < 0 ? 0 : 1;
        (_, int x, int z) = HouseMap.Houses[house];
        (int X, int Y, int Z) place = ((int)MathF.Floor(cubes.X) - x, (int)MathF.Floor(cubes.Y), (int)MathF.Floor(cubes.Z) - z);
        if (place.X is < 0 or >= HouseMap.Wide || place.Y is < 0 or >= HouseMap.High || place.Z is < 0 or >= HouseMap.Deep) return null;
        (Of of, byte number) = HouseMap.Built[HouseMap.Index(place.X, place.Y, place.Z)];
        return of == Of.Nothing ? null : (Game.SiteOf(house).Parts[number], inside);
    }

    private Refusal? Far(Asked asked, float reach) => Meant(asked, reach) is null ? new(RefusalKind.TooFar, $"Nothing of a house is within {reach:0} metres {(asked.To is null ? "where you point" : "of you there")}.") : null;

    private void At(Asked asked, float reach, Action<SitePart, Vector3> does)
    {
        if (Meant(asked, reach) is var (part, at)) does(part, at);
    }

    private void Light(SitePart part, Vector3 at)
    {
        Game.Tell(HousesGame.Torch, part, Game.Clock.Now);
        if (part.Site.IsNear) near!.Holds(Game.Houses[part.Site == Game.Sites.All[0] ? 0 : 1], HousesGame.PartOf(part), at);
        else Game.Light(part);
    }

    private void Douse(SitePart part, Vector3 at)
    {
        Game.Tell(HousesGame.Water, part, Game.Clock.Now);
        if (part.Site.IsNear)
        {
            near!.Wets(at, NearFire.Splash);
            Game.Wets(part);
        }
        else Game.Quench(part);
    }

    private void Pass(double seconds)
    {
        away = true;
        Game.Pass(seconds);
        Follow();
        away = false;
    }

    // What there is to see.

    /// <summary>What everybody here is to look like, by the names in the table of bodies.</summary>
    internal static readonly IReadOnlyDictionary<string, string> LooksLike = new Dictionary<string, string>
    {
        [Helper.Smith.Name] = "smith", ["cooper"] = "Bram", [Helper.Weaver.Name] = "Nan",
        [LetterMap.Wife] = "Cora", [LetterMap.Sister] = "Kaya", [LetterMap.Daughter] = "Ada", [LetterMap.Carter] = "carter", [LetterMap.Pedlar] = "factor",
    };
    /// <summary>And the six with the pump.</summary>
    internal static readonly string[] Pumpers = ["Dell", "Bram", "Finn", "Rafe", "Hob", "Ned"];

    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;

    public void Publish()
    {
        ulong id = 1;
        bodies.SeenFrom = seenFrom ?? feet;
        if (Game.Letter == LetterIs.InItsDrawer) world.Draw(id++, new Box(DrawerAt + new Vector3(0, .02f, HouseMap.Cube * .52f), new(.2f, .12f, .02f), Paper));
        if (Day is LetterDay day) DrawPeople(ref id, day);
        foreach ((int who, Vector3 stands, Vector3 way, bool full, float? throws) in Game.Neighbours.Seen())
        {
            if (who == Firemen)
            {
                Draw(ref id, stands, way, full);
                continue;
            }
            float yaw = Facing.Yaw(way);
            if (Person(ref id, FirstBody + (ulong)who, LooksLike[Game.Neighbours.Helpers[who].Name], throws is null ? Move.Stand : Move.ThrowsWater, stands, yaw, who == 0 ? Apron : Shawl, throws is float since ? Pail.Into(since) : null))
            {
                bodies.Carries(id, FirstBody + (ulong)who, throws, full);
                id += (ulong)Pail.Full.Length;
                if (throws - Pail.Swings is float flies and >= 0) Splash(ref id, stands, way, flies);
            }
            // Where nobody has a body the bucket is a box beside them, and is held out in front when it is full.
            else world.Draw(id++, new Box(stands + (full ? way * .35f + Vector3.UnitY * .8f : new Vector3(-way.Z, 0, way.X) * .34f + Vector3.UnitY * .56f), new(.26f, .28f, .26f), Bucket), yaw);
        }
        foreach (Ongoing one in Game.Sites.Ongoing)
        {
            if (one.Kind.Name is not (HousesGame.TheBomb or HousesGame.Burning)) continue;
            Vector3 at = MiddleOf(one.Part);
            if (one.Kind.Name == HousesGame.TheBomb) world.Draw(id++, new Box(at with { Y = at.Y + .15f }, new(.3f, .3f, .3f), Powder));
            // Where the Engine's fire isn't, a part that burns has a few flames of boxes.
            else if (!one.Part.Site.IsNear)
                for (int i = 0; i < 3; i++)
                {
                    float up = (float)((Game.Clock.Now * (1.1 + i * .3) + i * .37) % 1);
                    world.Draw(id++, new Box(at + new Vector3((i - 1) * .7f, .5f + up * 1.4f, (i - 1) * .4f), new Vector3(.45f, .6f, .45f) * (1.1f - up), Glow) { Shines = true }, i + up);
                }
        }
        world.Publish();
    }

    /// <summary>The people of the letter, standing, walking or dead, and the letter where somebody has it or where it fell.</summary>
    private void DrawPeople(ref ulong id, LetterDay day)
    {
        sky.IsHour(LetterMap.HourOf(Game.Clock.Now));
        if (Game.Letter == LetterIs.OnTheGround) world.Draw(id++, new Box(Game.TheLetter.Fell + new Vector3(0, .04f, 0), new(.24f, .02f, .16f), Paper));
        ulong body = FirstBody + 100;
        foreach ((string who, Color coat) in LetterMap.Coats)
        {
            body++;
            Spot at = Game.TheLetter.WhereIs(who);
            if (at.Feet.X > LetterMap.RoadEnds) continue;
            if (!day.IsUp(who))
            {
                Person(ref id, body, LooksLike[who], Move.Lie, at.Feet, at.Yaw, coat);
                continue;
            }
            Person(ref id, body, LooksLike[who], Move.Stand, at.Feet, at.Yaw, coat);
            if (Game.TheLetter.With == who) world.Draw(id++, new Box(at.Feet + new Vector3(MathF.Sin(at.Yaw), 0, -MathF.Cos(at.Yaw)) * .24f + Vector3.UnitY * 1.15f, new(.2f, .13f, .02f), Paper), at.Yaw);
        }
    }

    // Everybody has a number of their own, by which their body goes on moving from one picture to the next.
    private const ulong FirstBody = 10_000;

    /// <summary>Somebody with their body, or a box in their coat's colour where there is none.</summary>
    /// <param name="into">How far along what they do they are, if the scene says that.</param>
    /// <returns>Whether they have a body.</returns>
    private bool Person(ref ulong id, ulong body, string looks, Move does, Vector3 at, float yaw, Color coat, float? into = null)
    {
        bool lies = does == Move.Lie;
        if (bodies.Show(body, looks, does, at, lies ? yaw + MathF.PI : yaw, Game.Clock.Played, into: into)) return true;
        world.Draw(id++, new Box(at + Vector3.UnitY * (lies ? .18f : .87f), lies ? new(.45f, .35f, 1.75f) : new(.45f, 1.75f, .35f), coat), yaw);
        return false;
    }

    /// <summary>The water that somebody has thrown, on its way through the air.</summary>
    /// <param name="flies">For how long it does.</param>
    private void Splash(ref ulong id, Vector3 stands, Vector3 way, float flies)
    {
        for (int i = 0; i < 6; i++)
        {
            float fast = 5 + i * .5f, up = 1.2f + 2.6f * flies - 4.9f * flies * flies + i * .03f;
            Vector3 aside = new Vector3(-way.Z, 0, way.X) * ((i % 3 - 1) * (.05f + flies * .5f));
            world.Draw(id++, new Box(stands + way * (.75f + fast * flies) + aside + Vector3.UnitY * up, new Vector3(.12f, .1f, .3f) * (1 - flies * .8f), Spout), Facing.Yaw(way));
        }
    }

    // Who of those that help comes with the pump.
    private const int Firemen = 2;

    // How far each bar of the pump is from its middle, and how far apart those stand who have it, in metres.
    private const float Bar = .54f, Elbows = .85f;

    // How far the bars go now, from 0 to 1, and when that was so.
    private float pumping;
    private double pumped;

    /// <summary>The pump on its cart, three at each side of it, and the water when it runs.</summary>
    private void Draw(ref ulong id, Vector3 stands, Vector3 way, bool runs)
    {
        float yaw = Facing.Yaw(way);
        Vector3 aside = new(-way.Z, 0, way.X);
        world.Draw(id++, new Box(stands + Vector3.UnitY * .55f, new(.8f, .7f, 1.3f), Brass), yaw);
        // The bars come to rest in the middle.
        pumping = Math.Clamp(pumping + (runs ? 1 : -1) * MathF.Max(0, (float)(Game.Clock.Played - pumped)) * 2, 0, 1);
        pumped = Game.Clock.Played;
        for (int i = 0; i < Helper.Firemen.People; i++)
        {
            // They turn to it while it runs.
            float side = i % 2 == 0 ? 1 : -1, faces = Facing.Yaw(aside * -side), into = Pumping.Into(Game.Clock.Played, side < 0);
            ulong body = FirstBody + 10 + (ulong)i;
            if (Person(ref id, body, Pumpers[i], runs ? Move.Pumps : Move.Stand, stands + aside * side * (Bar + Pumping.Ahead) + way * (i / 2 - 1) * Elbows, runs ? faces : yaw, Coat, runs ? into : null)) bodies.Pumps(body, Pumping.High(into, pumping), faces);
        }
        foreach (float side in (ReadOnlySpan<float>)[-1, 1])
            world.Draw(id++, new Box(stands + aside * side * Bar + Vector3.UnitY * Pumping.High(Pumping.Into(Game.Clock.Played, side < 0), pumping), new(.05f, .05f, 2 * Elbows + .6f), Brass), yaw);
        if (!runs) return;
        for (int i = 0; i < 5; i++)
        {
            float gone = (float)((Game.Clock.Now * 1.4 + i / 5.0) % 1);
            world.Draw(id++, new Box(stands + way * (.8f + gone * 2.4f) + Vector3.UnitY * (1.3f + gone * 5 - gone * gone * 1.5f), new(.12f, .12f, .3f), Spout), yaw);
        }
    }

    private Vector3 MiddleOf(SitePart part)
    {
        int house = part.Site == Game.Sites.All[0] ? 0 : 1, which = HousesGame.PartOf(part);
        Vector3 sum = default;
        int many = 0;
        for (int cube = 0; cube < HouseMap.Built.Length; cube++)
            if (HouseMap.Built[cube] is var (of, its) && of != Of.Nothing && its == which) (sum, many) = (sum + NearFire.Middle(house, cube), many + 1);
        return sum / many;
    }

    public string Notice(Func<InputAction, string, string> key)
    {
        List<string> lines = [Day is not null ? LetterWords.Notice(Game) : $"{Hour(Game.Clock.Now)}. {Game.Letter switch { LetterIs.WithYou => "You have the letter.", LetterIs.InItsDrawer => $"The letter lies upstairs in the {HouseMap.Houses[Game.LetterIn].Name} house.", LetterIs.WithANeighbour => "The weaver has the letter.", _ => $"The letter was lost with the {HouseMap.Houses[Game.LetterIn].Name} house at {Hour(Game.LetterSince)}." }}"];
        foreach (Site site in Game.Sites.All)
            if (IsTold(site) && Told(site) is { Length: > 0 } says) lines.Add(says);
        if (Game.Rains) lines[0] += " It rains.";
        if (near is null) lines.Add("There is no fire here that burns cube by cube. What burns goes by the list that it goes by elsewhere when nobody is near.");
        return string.Join('\n', lines);
    }

    private bool IsTold(Site site) => Day?.IsNear(site == Game.Sites.All[0] ? 0 : 1) != false;

    private string Told(Site site)
    {
        string burn = List(site.Parts.Where(part => part.Left != Left.Gone && Game.Burns(part))), gone = List(site.Parts.Where(part => part.Left == Left.Gone));
        return burn.Length + gone.Length == 0 ? "" : $"The {site.Name} house: {string.Join("; ", ((string[])[burn.Length > 0 ? $"{burn} on fire" : "", gone.Length > 0 ? $"{gone} gone" : ""]).Where(one => one.Length > 0))}.";
        static string List(IEnumerable<SitePart> parts) => string.Join(", ", parts.Select(part => Called[part.Name]));
    }

    private static string Hour(double at) => TimeSpan.FromSeconds(10 * 3600 + at).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

    public string Help(Func<InputAction, string, string> key) => Day is not null ? LetterWords.Help(key) :
        $"{key(Scenes.Keys.SetFire, " holds a torch to what you point at. ")}{key(Scenes.Keys.ThrowWater, " throws water. ")}{key(Scenes.Keys.LayBomb, " lays a bomb. ")}{key(Scenes.Keys.Take, " takes the letter. ")}{key(Scenes.Keys.Rest, " rests ten minutes.")}".Trim();

    public JsonObject? Observe() => new()
    {
        ["now"] = Game.Clock.Now, ["day"] = Day?.Read(), ["happened"] = Game.Happenings.Count, ["letter"] = Game.Letter.ToString(), ["help"] = Game.Neighbours.Help, ["rains"] = Game.Rains, ["neighbours"] = new JsonArray([.. Game.Neighbours.Seen().Select(one => (JsonNode?)JsonValue.Create($"{Game.Neighbours.Helpers[one.Who].Name} {Game.Neighbours.Errand(one.Who)?.ToString() ?? "stands"} {one.Feet.X:0.0} {one.Feet.Z:0.0}"))]), ["pieces"] = kept.Bodies.Count, ["fire"] = near?.Read() is FireReadout fire ? new JsonObject { ["burning"] = fire.Burning, ["burnt"] = fire.Burnt } : null,
        ["houses"] = new JsonArray([.. Game.Sites.All.Select(site => new JsonObject
        {
            ["name"] = site.Name, ["near"] = site.IsNear,
            ["parts"] = new JsonObject(site.Parts.Select(part => KeyValuePair.Create(part.Name, (JsonNode?)JsonValue.Create($"{part.Left}{(Game.Burns(part) ? ", burns" : "")}, {Game.Houses[site == Game.Sites.All[0] ? 0 : 1].Missing(HousesGame.PartOf(part)):0.00} missing")))),
        })]),
    };

    // Saves.

    public string Written() => Written(MathF.Atan2(looking.X, -looking.Z));
    // Which way the player looks the stage says itself, and this only hears of it with the next update.
    public string Everything() => Written(0);
    private string Written(float yaw) => JsonSerializer.Serialize(Game.Save(feet, yaw), AsJson.Whole);
    public Func<Making, IScene> Kept() => From(Written(), Day is not null);

    internal static Func<Making, IScene> From(string text, bool letter = false)
    {
        HousesSave saved = JsonSerializer.Deserialize<HousesSave>(text, AsJson.Whole)!;
        return making => new HousesScene(making, saved, letter: letter);
    }

    public void Dispose()
    {
        while (owned.TryPop(out IDisposable? one)) one.Dispose();
        world.Dispose();
    }

    // For whoever plays in words.

    public void About(List<Thing> things)
    {
        if (Day is LetterDay day)
        {
            foreach (string who in LetterMap.Places.Keys)
            {
                bool up = day.IsUp(who);
                Vector3 feet = Game.TheLetter.WhereIs(who).Feet;
                if (feet.X > LetterMap.RoadEnds) continue;
                things.Add(new Thing(up ? who : $"dead-{who}", up ? ThingKind.Someone : ThingKind.Something, feet, new(.3f, up ? 1.75f : .4f)));
            }
            if (Game.Letter == LetterIs.OnTheGround) things.Add(new Thing(Drawer, ThingKind.Something, Game.TheLetter.Fell, new(.2f, .2f)));
            for (int house = 0; house < HouseMap.Houses.Length; house++)
                if (Game.TheLetter.HasDrawer(house)) things.Add(new Thing($"{HouseMap.Houses[house].Name}-drawer", ThingKind.Place, DrawerOf(house) - Vector3.UnitY * .2f, new(.3f, .2f)) { OnMap = true });
            things.Add(new Thing("smithy", ThingKind.Place, LetterMap.AtTheSmithy, new(.8f, .5f)) { OnMap = true });
            // Where the farm is the player knows once somebody has told them.
            things.Add(new Thing("farm", ThingKind.Place, new(-60, 0, 1.6f), new(.8f, .5f)) { OnMap = day.KnowsTheFarm });
        }
        if (Game.Letter == LetterIs.InItsDrawer) things.Add(new Thing(Drawer, ThingKind.Something, DrawerAt - Vector3.UnitY * .1f, new(.25f, .25f)) { OnMap = Day is null });
        for (int i = 0; i < HouseMap.Houses.Length; i++) things.Add(new Thing($"{HouseMap.Houses[i].Name}-door", ThingKind.Place, HouseMap.Middle(i, HouseMap.Wide / 2, 0, HouseMap.Deep + 1) with { Y = 0 }, new(.8f, .5f)) { OnMap = Day is not null });
        foreach ((int who, Vector3 stands, _, _, _) in Game.Neighbours.Seen()) things.Add(new Thing(Game.Neighbours.Helpers[who].Name, ThingKind.Someone, stands, new(.3f, 1.75f)));
        things.Add(new Thing("well", ThingKind.Something, new(4, 0, 8.5f), new(.9f, .6f)));
        things.Add(new Thing("barn", ThingKind.Something, new(29, 0, 3), new(5, .6f)));
    }

    public void Here(List<Fact> facts)
    {
        facts.Add(new Fact("rain", Game.Rains, Game.Rains ? "it rains" : ""));
        if (Day is not null) LetterWords.Here(Game, facts);
        foreach (Site site in Game.Sites.All) if (IsTold(site) && Told(site) is { Length: > 0 } says) facts.Add(new Fact($"{site.Name} house", says, says[..^1]));
    }

    public long Happened => Game.Happenings.Count;
    public void HappenedSince(long number, List<Happening> into) => Game.Happenings.Since(number, into);

    public string Say(Happening known)
    {
        if (known.With is null) return LetterWords.Say(known);
        string[] whole = known.With.Split("'s ", 2);
        string part = $"{Called[whole[1]]} of the {whole[0]} house";
        return known.What switch
        {
            HousesGame.Torch => $"You hold your torch to the {part}.",
            HousesGame.Water when known.By == Helper.Firemen.Name => $"The firemen pump water at the {part}.",
            HousesGame.Water => $"{(known.By is string who ? $"The {who} throws" : "You throw")} a bucket of water at the {part}.",
            HousesGame.OutOfReach => $"The {known.By} calls out: the {part} is too high for a bucket. A pump would reach it.",
            HousesGame.Brought => $"The {known.By} has taken the letter out of the {whole[0]} house.",
            HousesGame.Hidden => $"The letter lies in the {whole[0]} house now.",
            HousesGame.Taken => "You have the letter.",
            HousesGame.Caught => $"The {part} is on fire.",
            HousesGame.Out => $"The fire in the {part} is out.",
            HousesGame.Holed => $"There is a hole in the {part}.",
            HousesGame.Burnt => $"The {part} is gone.",
            HousesGame.Lit => $"You lay a bomb by the {part}. It burns down for three seconds.",
            HousesGame.Blown => $"The bomb by the {part} goes off.",
            HousesGame.Lost => "The letter is lost with what it lay in.",
            _ => known.What,
        };
    }
}
