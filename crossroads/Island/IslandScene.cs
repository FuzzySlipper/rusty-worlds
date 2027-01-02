using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Containers;
using Crossroads.Player;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Towns;
using Crossroads.Trade;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Interaction;
using Rusty.Engine.Options;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Commands;
using RustyWorlds.Containers;
using RustyWorlds.Conversing;
using RustyWorlds.Developing;
using RustyWorlds.Flying;
using RustyWorlds.Handling;
using RustyWorlds.Moving;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Time;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>
/// What a save has of an island. The land itself is made again from its number. Another part of the island gets a member of its own here, after the last, with a record of its own as <see cref="TownSave"/> is.
/// It may be null, for a save from before that part has none of it.
/// </summary>
/// <param name="Seed">Its number.</param>
/// <param name="HasTrail">Whether islands have their trail.</param>
/// <param name="Village">Which village stands beyond the shelter, and which one within the walls.</param>
/// <param name="Walled">The number of the walled one.</param>
/// <param name="Feet">Where the player is, or null when they are on their way to an island and begin there.</param>
/// <param name="Yaw">Which way they face, in radians.</param>
/// <param name="Crouched">Whether they crouch.</param>
/// <param name="Dog">Where the dog is and which way it faces, or null when it comes with the player.</param>
/// <param name="Town">The people of the villages.</param>
/// <param name="Goods">What they have and what there is in the shops, or null in a save from before there were any: then it is as on the first day.</param>
/// <param name="Travel">Overland travel mode state, living parties, rations, and camera, or null in older saves.</param>
internal sealed record IslandSave(ulong Seed, bool HasTrail, string Village, int Walled, Vector3? Feet, float Yaw, bool Crouched, Spot? Dog, TownSave Town, GoodsSave? Goods = null, IslandTravelSave? Travel = null);

/// <summary>
/// An island made from a number, to walk all over. Its land is made while the world waits, which takes a second or two, and the ground
/// loads about the player as they go. One wades through a river and swims in a lake or the sea. A dog comes along, and another
/// number is another island. A trail leads over a bridge to a shelter, unless the developer menu has taken it away, and a road goes on from there to a village. A walled village stands on a slope beside the trail. The same twelve people live in whichever of the two the player is near.
/// </summary>
internal sealed class IslandScene : IScene
{
    /// <summary>The first island, unless another is asked for, and the largest number there is.</summary>
    internal const ulong First = 1, Last = 999_999;

    private const float WideAs = 1;

    /// <summary>The grid keeps so much ground about the player, and is derived again after so many metres. Hills rise a good deal within that.</summary>
    private static readonly GridReach Reach = new(Across: 32, Below: 22, Above: 24, Slack: 16, MoveDistance: 8);

    /// <summary>The villagers come when the player is so near to their village, and go when they are this far away again, in metres.</summary>
    private const float VillageFrom = 220, VillageTo = 280;

    private static readonly Color Fur = Color.FromSrgb(.55f, .40f, .24f), Muzzle = Color.FromSrgb(.30f, .22f, .15f);

    private readonly IEngineContext engine;
    private readonly PlayTime play;
    private readonly BoxWorld world;
    private readonly DeepWater deep = new();
    private readonly PlayerOptions options;
    private readonly DaySky sky;
    // Whether the player looks at this scene, and not at the one that was there before.
    private bool isSeen;
    // The next island while it is made, and the one there is.
    private Task<MadeIsland>? making;
    private IslandGround? ground;
    private IslandTrunks? trunks;
    // The bridge, the shelter, and what the village stands on.
    private IDisposable? built;
    private Bodies? bodies;
    private readonly TownLife life;
    // Which village stands beyond the shelter, and which one within the walls.
    private string village = IslandVillage.Kinds[0];
    private int walled = 1;
    // Where they go on who stay while the island is made anew, and which way they look then.
    private (Vector3 Feet, float Yaw)? stays;
    // What a save has of this island, until that is made, and where the dog was, until it is there.
    private IslandSave? saved;
    private Spot? dogWas;
    // Whether anything draws the island. In a game in words nothing does, and nobody waits there for ground that only is to be seen.
    private bool isDrawn;
    // Only what draws the island makes these.
    private PlantLooks? looks;
    private IslandWoods? woods;
    private IslandRoutes? routes;
    private WalkGrid? grid;
    private IslandDog? dog;
    private Action<Vector3, float>? setDown;
    private Vector3 feet;
    private BodySize body = new(new PlayerTuning().Radius, new PlayerTuning().Height);
    private Vector3? seenFrom;
    private float yaw;
    // Which way they will face who are on their way to another spot of the island.
    private float? brought;
    // Whether they are still on their way to an island, and whether they swam in the last step.
    private bool arriving, swims;
    private ulong step;
    // The tree that is nearest, if any is near.
    private Plant? tree;
    private Flames? flames;
    private readonly List<Vector3> burning = [];
    private readonly ShutDoors shut;
    private IslandTravel? travel;
    private IslandTravelSave? savedTravel;
    private string? travelLog;
    // The nearest water of each kind, or null where the island has none.
    private readonly (string Name, Vector3? At)[] nearest = [("river", null), ("lake", null), ("coast", null)];

    internal IslandScene(Making making, ulong seed = First, IslandSave? saved = null)
    {
        (engine, play) = (making.Engine, making.Play);
        sky = new DaySky(engine);
        world = making.World([], sky: sky);
        options = making.Own(new PlayerOptions(engine, IslandSea.Waves));
        ClosedWays closed = new();
        shut = new ShutDoors(closed);
        Ground = new WalkGround(new Barriers(engine.Spatial, Session, shut));
        play.Holds("the ground that is loading", () => Loads);
        play.Takes("your shot", () => IsShooting);
        play.Takes("your blow", () => IsStriking);
        life = new TownLife(world, Ground, play, saved?.Town, saved?.Goods, closed, extraTimed:
        [
            new Due("island-travel", () => travel?.NextAt, at => travel!.SettleAt(at)),
            new Due("island-ranges", () => travel?.RangesNextAt, at => travel!.RangesSettleAt(at)),
            new Due("island-sightings", () => travel?.SightingsNextAt, at => travel!.SightingsSettleAt(at)),
        ]);
        life.Folk.Comes = true;
        Make(saved?.Seed ?? seed);
        this.saved = saved;
        if (saved is not null) (HasTrail, village, walled, PlayerCrouches, savedTravel) = (saved.HasTrail, saved.Village, saved.Walled, saved.Crouched, saved.Travel);
        if (saved?.Feet is Vector3 stood) (stays, dogWas) = ((stood, saved.Yaw), saved.Dog);
    }

    /// <summary>The island one is on or on the way to, by its number, and how long it took to make.</summary>
    internal ulong Seed { get; private set; }
    internal TimeSpan MadeIn { get; private set; }

    /// <summary>The island one stands on, or null while it is made.</summary>
    internal IslandLand? Land => arriving ? null : ground?.Land;
    internal IslandDog? Dog => dog;
    internal IslandTrunks? Trunks => arriving ? null : trunks;
    internal IslandWoods? Woods => woods;
    internal bool IsDrawn => ground is { IsDrawn: true };
    internal uint? RingUnder(Vector3 eyes) => ground?.RingUnder(eyes);
    internal IslandGround? Drawn => ground;
    internal IslandTravel? Travel => arriving ? null : travel;

    public CameraPose? OverheadCamera => arriving ? null : travel?.OverheadCamera;
    public TravelScreenState? OverlandTravel => arriving ? null : travel?.BuildProjection();
    public bool TravelOpen => !arriving && travel?.IsOpen == true;
    public bool HandleTravel(TravelRequest request) => !arriving && travel?.Handle(request) == true;
    public void SetViewportInfo(float fovDegrees, float aspect) => travel?.SetViewportInfo(fovDegrees, aspect);
    public IReadOnlyList<RingLine> OnTheRing => [new("Overland travel", new("travel"))];
    public SceneVitals? Vitals => travel is null ? null : new SceneVitals
    {
        Health = travel.Health,
        MaxHealth = 100d,
    };

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid? Grid => arriving ? null : grid;
    public Vector3 PlayerFeet => feet;
    public float PlayerYawDegrees => 0;
    public float DrawnTo => 9000;
    public IFarWay? FarWay => arriving ? null : routes;
    public bool Loads { get; private set; }

    /// <summary>Nobody sees further by words than the ground is sure to have loaded, whatever machine it is played on.</summary>
    public float Farthest => 42;

    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) => setDown = to;

    private void Make(ulong seed)
    {
        Seed = seed;
        (Loads, arriving, stays, saved, dogWas, savedTravel) = (true, true, null, null, null, null);
        making = MadeIsland.From(seed, HasTrail);
    }

    /// <summary>Whether islands have their trail, with the bridge and the shelter, or no more than nature has made.</summary>
    internal bool HasTrail { get; private set; } = true;

    /// <summary>Makes the same island anew with its trail or without. Everybody stays where they are.</summary>
    /// <returns>False while they are still on their way to one.</returns>
    internal bool HaveTrail(bool trail)
    {
        if (Loads) return false;
        if (trail == HasTrail) return true;
        HasTrail = trail;
        Make(Seed);
        stays = (feet, yaw);
        return true;
    }

    public void Meanwhile()
    {
        if (making is not null)
        {
            if (!making.IsCompleted) return;
            (IslandLand land, IslandCoast coast, byte[] rivers, MadeIn) = making.GetAwaiter().GetResult();
            making = null;
            Leave();
            if (land.Trail is IslandTrail trail) built = world.Add([.. trail.Built(), .. land.Village?.Floor() ?? []]);
            Settle(land);
            life.Trade.Country.Stand(IslandWilds.Of(land));
            ground = new IslandGround(engine, Session, land, coast, rivers);
            routes = new IslandRoutes(engine, land);
            trunks = new IslandTrunks(engine, Session, land.Plants);
            // From a save they stand as high as they did, which may be on a bridge or on an upper floor.
            feet = stays is var (spot, _) ? saved is not null ? spot : spot with { Y = (float)land.Walks(spot.X, spot.Z).Height } : land.Start;
            travel = new IslandTravel(engine, land, Called, life.Standing, life.Clock,
                (dest, toYaw) => Brings(dest, toYaw),
                msg => travelLog = msg,
                () => false,
                hour => sky.IsHour(hour),
                count =>
                {
                    if (count <= 0) return;
                    if (!life.Roster.TryGet(life.Player, out Rusty.Engine.Entities.Actor? actor) || Contents.PackOf(actor) is not HoldsThings pack) return;
                    using ContainerEdit edit = life.Trade.Goods.Containers.Edit();
                    life.Trade.Goods.Put(edit, pack.Container, TradeGoods.Bread, (ulong)count);
                    edit.Publish();
                });
            if (savedTravel is not null)
            {
                travel.Restore(savedTravel);
                savedTravel = null;
            }
            (brought, saved) = (null, null);
        }
        ground!.HaveWaves(options.Get(IslandSea.Waves));
        // Whoever comes to an island sees it from where they will stand, and is there as soon as that is loaded.
        ground.Follow(feet, !isDrawn ? null : arriving ? feet : seenFrom ?? feet);
        // Whoever comes here sees the whole of it at once. As they walk on, it is enough that the ground carries.
        bool carries = ground.Carries(feet);
        // Whoever is set down near the village finds its people there, and not a moment later.
        if (carries) BeNearVillage();
        Loads = !carries || (arriving || brought is not null) && !life.IsReady() || arriving && isDrawn && !ground.IsDrawn;
        if (Loads) return;
        if (arriving) Arrive(ground.Land);
        else if (brought is float way) StandAt(WithRoom(feet with { Y = Ground.FloorUnder(feet, 2, 2) ?? feet.Y }), way);
        MakeRoom();
    }

    /// <summary>
    /// Nobody is left in something solid that has come up in the village, whatever had it come up. It is seen to before each step, and before the player moves in it.
    /// </summary>
    private void MakeRoom()
    {
        if (!life.MakeRoom()) return;
        Vector3 middle = life.Laid?.Middle ?? feet;
        if (OutOfWalls.For(Ground, body, feet, middle) is Vector3 free) StandAt(free, yaw);
        else if (OutOfWalls.For(Ground, IslandDog.Body, dog!.Feet, feet) is Vector3 beside) dog.StandAt(beside);
    }

    /// <summary>There, or beside it where that is in a wall. The land knows nothing of what has been built on it, so whoever is sent somewhere can come to stand in one.</summary>
    private Vector3 WithRoom(Vector3 at) => OutOfWalls.For(Ground, body, at, at) ?? at;

    public void Reshape(BodySize player)
    {
        body = player;
        PlayerCrouches = player.Height < new PlayerTuning().Height;
    }

    public bool PlayerCrouches { get; private set; }

    /// <summary>What a save needs. While the next island is made, nothing of the last one is in it but the hour.</summary>
    internal IslandSave Save()
    {
        if (saved is not null) return saved;
        bool isMade = making is null;
        (Vector3 Feet, float Yaw)? at = !arriving ? (feet, brought ?? yaw) : isMade ? (feet, stays?.Yaw ?? ground!.Land.StartYaw) : stays;
        return new(Seed, HasTrail, village, walled, at?.Feet, at?.Yaw ?? 0, PlayerCrouches, !isMade || brought is not null ? null : dog is null ? dogWas : new Spot(Called, dog.Feet, dog.Yaw), life.Save(stay: isMade), life.Trade.Save(), travel?.Save());
    }

    public string Written() => JsonSerializer.Serialize(Save(), AsJson.Whole);

    public Func<Making, IScene> Kept() => From(Written());

    internal static Func<Making, IScene> From(string text)
    {
        IslandSave saved = JsonSerializer.Deserialize<IslandSave>(text, AsJson.Whole)!;
        return making => new IslandScene(making, saved: saved);
    }

    public string? Where => life.Laid is not null && life.PlaceAt(feet) is var place and not TownLife.Country ? $"{Called}, {place}" : Called;

    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;
    public float? GroundUnder(Vector3 eyes) => (float?)ground?.Land.Walks(eyes.X, eyes.Z).Height;
    public float? WaterUnder(Vector3 eyes) => Land is IslandLand land && land.Depth(eyes.X, eyes.Z) > 0 ? (float)land.Level(eyes.X, eyes.Z) : null;

    /// <summary>The land itself says so, for far from the player no ground is solid.</summary>
    public Landing Under(Vector3 eyes, BodySize body, float steepest)
    {
        if (Land is not IslandLand land) return new(eyes, LandingStop.NoGround);
        double x = eyes.X, z = eyes.Z;
        (double height, double level) = land.Walks(x, z);
        return new(eyes with { Y = (float)height }, level - height > IslandLand.Wades ? LandingStop.TooDeep
            : land.Trail?.Deck(x, z) is null && land.Walls?.Ground.FloorAt(x, z) is null && Math.Atan(land.At(x, z).Slope) > steepest ? LandingStop.TooSteep
            : land.Plants.InTheWay(eyes, body.Radius) ? LandingStop.NoRoom : LandingStop.None);
    }

    /// <summary>The world waits until the ground there carries.</summary>
    public bool Brings(Vector3 feet, float yaw)
    {
        (this.feet, brought, Loads, LooksAt) = (feet, yaw, true, null);
        return true;
    }

    /// <summary>The player and the dog stand somewhere else on this island now.</summary>
    private void StandAt(Vector3 spot, float way)
    {
        (feet, yaw, brought, swims) = (spot, way, null, false);
        trunks!.Follow(feet, deferred: false);
        grid!.Derive(Reach, feet);
        dog!.Place(feet, yaw);
        LookRound(ground!.Land);
        setDown?.Invoke(feet, yaw);
        LooksAt = null;
    }

    /// <summary>The ground carries now, so whoever comes here can be set down on it.</summary>
    private void Arrive(IslandLand land)
    {
        arriving = swims = false;
        feet = WithRoom(feet);
        // Whatever they looked at while they waited, this is the view from here.
        yaw = stays?.Yaw ?? land.StartYaw;
        stays = null;
        deep.Land = land;
        // Another island is other ground, and a grid of its own tells the player's map so.
        grid = world.WaysOf(1, WideAs, deep, shut);
        trunks!.Follow(feet, deferred: false);
        grid.Derive(Reach, feet);
        dog = new IslandDog(Ground, grid);
        dog.Place(feet, yaw);
        if (dogWas is Spot was) dog.StandAt(was.Feet, was.Yaw);
        dogWas = null;
        LookRound(land);
        setDown?.Invoke(feet, yaw);
    }

    private void Leave()
    {
        grid?.Clear();
        life.Trade.Country.Stand(null);
        life.Stand();
        travel?.Dispose();
        woods?.Dispose();
        trunks?.Dispose();
        ground?.Dispose();
        routes?.Dispose();
        built?.Dispose();
        (grid, dog, travel, woods, trunks, ground, routes, tree, built) = (null, null, null, null, null, null, null, null, null);
    }

    public void Step(float seconds, Vector3 playerFeet)
    {
        step++;
        feet = playerFeet;
        ground!.Sea?.Passed(seconds);
        if (travel is { IsOpen: true })
        {
            travel.Step(seconds);
            sky.IsHour(life.Hour);
            LookRound(ground.Land);
            return;
        }
        // Whoever plays in words gets the same game each time, and so never a trunk or a grid that is a little late.
        trunks!.Follow(feet, deferred: !play.Waits);
        if (grid!.Left(Reach, feet)) grid.Derive(Reach, feet, deferred: !play.Waits);
        grid.Update();
        dog!.Step(seconds, feet, yaw, swims, step);
        BeNearVillage();
        life.Step(seconds, feet, yaw);
        travel?.StepOnFoot(seconds, feet, yaw);
        sky.IsHour(life.Hour);
        life.Trade.Gear.Swims = swims;
        life.Trade.Country.Step(seconds, feet, PlayerCrouches && !life.Trade.Gear.IsSeenByLight);
        LookRound(ground.Land);
    }

    private void BeNearVillage()
    {
        // Whoever is near neither village can't see who lives where, and there it is the nearer one.
        const float nearer = 20;
        if (life.Laid is null) return;
        LaidTown nearest = life.Standing.MinBy(town => Off(town.Middle))!;
        if (nearest != life.Laid && Off(nearest.Middle) + nearer < Off(life.Laid.Middle)) life.LiveIn(nearest.Name);
        life.BeNear(Off(life.Laid.Middle) < (life.IsNear ? VillageTo : VillageFrom), deferred: !play.Waits);
    }

    /// <summary>The villages stand as they were chosen, and the people live in the nearer one.</summary>
    private void Settle(IslandLand land)
    {
        LaidTown[] towns = [.. ((LaidTown?[])[land.Village?.Stands(village), land.Walls?.Stands(walled) ?? land.Walls?.Stands(walled = 1)]).OfType<LaidTown>()];
        life.Stand(towns);
        if (saved?.Town.Life is TownLifeSave before) life.GoOn(before);
        else if (towns.Length > 0) life.LiveIn(towns.MinBy(town => Off(town.Middle))!.Name);
    }

    public void Look(Vector3 forward) => (looking, yaw) = (forward, Facing.Yaw(forward, yaw));
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3 Eyes => feet + Vector3.UnitY * (body.Height - EyesBelow);
    private static readonly float EyesBelow = new PlayerTuning().EyeBelowTop;

    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.Shoot, new Asked("shoot")), Key.Of(Scenes.Keys.Strike, new Asked("strike")), Key.Of(Scenes.Keys.Travel, new Asked("travel"))];
    public void Foes(Gaze from, float beside, List<InteractionCandidate> into)
    {
        if (WhyNoShot is null) life.Trade.Country.InSight(from, beside, Ground.Barriers, into);
    }

    /// <summary>Nobody shoots in the middle of a village, and the bow takes a moment to be ready again.</summary>
    private Refusal? WhyNoShot => Loads || swims ? new(RefusalKind.AgainstTheRules, swims ? "You can't shoot while you swim." : "You are still on your way to an island.")
        : life.PlaceAt(feet) != TownLife.Country ? new(RefusalKind.AgainstTheRules, "You don't shoot in the middle of a village.")
        : IsShooting ? new(RefusalKind.NotReady, "You are still at your last shot.") : null;
    private bool IsShooting => life is not null && life.Clock.Played < readyAt;
    private double readyAt, struckUntil;

    /// <summary>One strikes with a sword in one's hand, at animals and trees. Nobody draws one in the middle of a village.</summary>
    private Refusal? WhyNoBlow => Loads || swims ? new(RefusalKind.AgainstTheRules, swims ? "You can't strike while you swim." : "You are still on your way to an island.")
        : life.Trade.Gear.Sword is null ? new(RefusalKind.AgainstTheRules, "You have nothing in your hand to strike with.")
        : life.PlaceAt(feet) != TownLife.Country ? new(RefusalKind.AgainstTheRules, "You don't draw a sword in the middle of a village.")
        : IsStriking ? new(RefusalKind.NotReady, "You are still at your last blow.") : null;
    private bool IsStriking => life is not null && life.Clock.Played < struckUntil;

    /// <summary>How near a trunk has to be for a blow to land in it, in metres.</summary>
    private const float AtATree = 2;

    private void Strike(string? meant)
    {
        struckUntil = life.Clock.Played + .7;
        VillageGear gear = life.Trade.Gear;
        if (travel?.TryPlayerStrike(Eyes, looking, out string? hitMsg) == true) gear.Struck(VillageGear.AtFlesh, hitMsg ?? "You strike a raider!");
        else if (life.Trade.Country.Strike(Eyes, looking, meant, Ground.Barriers)) gear.Struck(VillageGear.AtFlesh, "You strike a deer down. It lies there, with its meat and its hide.");
        else if (trunks!.Nearest(feet, AtATree) is not null) gear.Struck(VillageGear.AtWood, "You strike a tree, and the blade notches.");
        else gear.Struck(0, "You strike, and hit nothing.");
    }

    /// <summary>Island swimming tuning: matches calm wading depth and applies sea-wave orbital carry immediately.</summary>
    public PlayerTuning Body(PlayerTuning usual) => usual with
    {
        SwimTuning = new SwimTuning
        {
            WadeDepth = IslandLand.Wades,
            Speed = 2.6f,
            Acceleration = 9f,
            Drag = 2.5f,
            GravityScale = 1f,
            Buoyancy = 1f / .8f,
            DiveBuoyancy = 1f / .8f,
            CurrentGraceSeconds = 0f,
            CurrentGraceShare = 1f,
            CurrentRampSeconds = 0f,
            StillWaterSpeed = 0f,
            MaxAboveSurface = 4f,
        },
    };

    /// <summary>
    /// One wades as deep as to the chest and swims from there on, with the head above the water. Shared <see cref="InWater"/>
    /// decides wading vs swimming against the calm rest surface so waves never take someone off their feet, while the float
    /// box and orbital carry ride the sea waves that are drawn.
    /// </summary>
    public WaterFact WaterAt(Vector3 feet)
    {
        const float wide = 2, highestWave = 4, chest = 1.2f;
        if (Land is not IslandLand land) return WaterFact.Dry;
        (double height, double level) = land.Stands(feet.X, feet.Z);
        if (level - height <= 0 || feet.Y >= level + highestWave) return WaterFact.Dry;
        float rest = (float)level;
        float? waveSurface = null;
        Vector3 carries = Vector3.Zero;
        if (level - height > IslandLand.Wades && ground!.Sea?.At(feet + chest * Vector3.UnitY) is { Wet: true } wave)
            (waveSurface, carries) = (float.Lerp(rest, wave.Surface, wave.Share), wave.Velocity * wave.Share);
        return new WaterFact
        {
            Present = true,
            Surface = rest,
            Bed = (float)height,
            WaveSurface = waveSurface,
            Current = carries,
            Extent = wide,
            BelowFeet = 50f,
        };
    }

    public void SteppedWater(in SwimStep step) => swims = step.Swimming;

    /// <summary>Which river, lake, coast and tree are the nearest from here.</summary>
    private void LookRound(IslandLand land)
    {
        tree = trunks!.Nearest(feet, Farthest);
        nearest[0].At = IslandPlaces.Nearest(land.Places.Rivers, feet);
        nearest[1].At = IslandPlaces.Nearest(land.Places.Lakes, feet);
        nearest[2].At = IslandPlaces.Nearest(land.Places.Coast, feet);
    }

    private float Off(Vector3 at) => Vector2.Distance(new(at.X, at.Z), new(feet.X, feet.Z));

    public void Offer(Actions actions)
    {
        actions.Add(new("shoot", "Shoots an arrow at an animal, or straight ahead. It kills a deer that you can see and that is near enough, and all the others run.", asked =>
        {
            readyAt = life.Clock.Played + 1;
            if (travel?.TryPlayerShoot(Eyes, looking, out string? shotMsg) == true) travelLog = shotMsg;
            else life.Trade.Country.Shoot(Eyes, looking, asked.Id, Ground.Barriers);
        })
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => life.Trade.Country.IsAlive(thing.Id),
            Unfit = thing => thing.Name.StartsWith(Countryside.Deer, StringComparison.Ordinal) ? $"{thing.Name} is dead already." : "You only shoot at animals here, and not at the dog.",
            Reach = Countryside.Range,
            Takes = "your shot",
            Refuses = _ => WhyNoShot,
        });
        actions.Add(new("strike", "Strikes with the sword in your hand: at an animal within reach, or else at a tree. Wood is hard on the blade.", asked => Strike(asked.Id))
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => life.Trade.Country.IsAlive(thing.Id),
            Unfit = thing => thing.Name.StartsWith(Countryside.Deer, StringComparison.Ordinal) ? $"{thing.Name} is dead already." : "You only strike at animals here, and at a tree that you stand beside when you say nothing else.",
            Reach = Countryside.Arm,
            Takes = "your blow",
            Refuses = _ => WhyNoBlow,
        });
        actions.Add(new("darken", "Has the lights that you carry go dark for half an hour. It takes nothing of their oil.", _ => life.Trade.Gear.Darken(.5))
        {
            Plain = true, Refuses = _ => life.Trade.Gear.HasLight ? null : new(RefusalKind.AgainstTheRules, "You have no light that shines."),
        });
        actions.Add(new("fire", "You fire at the well of the village yourself. It hits whoever is nearest to the well in the open, and whoever sees you do it can say so.", _ => life.Answers.Shoot(life.Player))
        {
            Plain = true, Refuses = _ => !life.IsHere ? new(RefusalKind.AgainstTheRules, "You are in no village.") : null,
        });
        actions.Add(new("shot", "Has a shot fall at the well of the village, fired by nobody. It hits whoever is nearest to the well in the open.", _ => life.Answers.Shoot())
        {
            Plain = true, Refuses = _ => life.Laid is null ? new(RefusalKind.AgainstTheRules, "There is no village here.") : null,
        });
        actions.Add(new("island", $"Takes you to another island, by its number up to {Last}. Each number is another one, and always the same. Without a number it is the next.", asked => Make(Meant(asked)))
        {
            Plain = true, Much = new("number", 1, Last),
            Refuses = asked => Loads ? new(RefusalKind.NotReady, "You are still on your way to one.")
                : asked.Much is double much && much != Math.Floor(much) ? new(RefusalKind.AgainstTheRules, "The islands have whole numbers.") : null,
        });
        actions.Add(new("travel", "Toggles Mount & Blade-style overland travel over the island, or drops back into first-person 3D where your party stands.", _ => travel?.Toggle())
        {
            Plain = true,
            Refuses = _ => Loads || travel is null ? new(RefusalKind.NotReady, "You are still on your way to an island.") : null,
        });
    }

    private ulong Meant(Asked asked) => asked.Much is double much ? (ulong)much : Seed % Last + 1;

    public string Place => Scenes.Keys.Island;
    public IReadOnlyList<DeveloperPage> Pages => pages ??= [new("island", "The island", page =>
    {
        string? whyNot = Loads ? "You are still on your way to one." : null;
        page.Says($"This is island {Seed}.");
        page.Switch("Overland travel map", TravelOpen, "travel.open true", "travel.open false", "Pull back to the overhead Mount & Blade-style map to route across the island with live caravan, patrol and raider parties.");
        page.Button("Another island", "words.do island", "The one with the next number.", whyNot);
        page.Ask("Island", $"words.do \"island {PageLines.Value}\"", $"A number up to {Last}. Each is another one, and always the same.", numbers: true);
        page.Switch("A trail to a shelter", HasTrail, "island.trail true", "island.trail false", "The island is made anew, and you stay where you are. The trail is cut and filled into the slope and crosses a river on a bridge.");
        if (HasTrail && Land is { Trail: null }) page.Says("This island has none, for no river is near enough.");
        page.Button("Leave out the plants", "plants.show false", "Trees, shrubs and grass aren't drawn. The trunks stay solid.");
        page.Button("Draw the plants", "plants.show true");
    }), new("village", "The village", OfTheVillage), new("goods", "The goods", page =>
    {
        page.Switch("The pack in a menu with tabs", PackInMenu, "goods.menu true", "goods.menu false", "The key for your pack opens a small menu then, as a game with a menu of its own would have it. The tabs are for the mouse.");
        life.Trade.Page(page);
    })];
    private DeveloperPage[]? pages;

    // The people of the village.
    internal TownLife Life => life;
    public (Uses, ActorId)? Usable => (life.Uses, life.Player);
    public ITalkViewRules Talking => life.Asking;
    public void Talks(Func<string, bool> open) => life.OpenTalk = open;
    public Contents? Contents => life.Trade.Contents;
    public void Opens(Search search) => life.Trade.Search = search;
    public Gear? Gear => life.Trade.Gear.Places;
    public IReadOnlyList<string> Wears => life.Trade.Gear.Beside;
    public IReadOnlyList<PackFilter> Filters => VillageTrade.Filters;
    public (double Has, double Most)? Load(bool own) => own ? life.Trade.Load : null;
    public bool PackInMenu { get; set; }
    public string? Titled(string thing) => life.Trade.Titled(thing);
    public bool PackHasPlaces => true;
    public string Say(in Lot lot) => life.Trade.Line(lot);
    public string Call(in Lot lot) => VillageGear.Name(lot.Item);
    public string About(in Lot lot) => life.Trade.About(lot);
    public string Holds(bool own) => own ? life.Trade.HowFull : "";
    public Inspector? Inspector => life.Inspector;
    public long Happened => life.Happened.Count;
    public void HappenedSince(long number, List<Happening> into) => life.Happened.Since(number, into);
    public string Say(Happening known) => known.Why ?? "";
    public HourCame PassTo(double hour) => Loads ? HourCame.Refused("You are still on your way to an island.") : life.PassTo(hour);
    public string PlayersPlace => life.PlaceAt(feet);
    public string PlaceAt(Vector3 feet) => life.PlaceAt(feet);
    public BodySize? BodyOf(ActorId who) => null;
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) =>
        [new GridOverlay(() => life.IsHere ? life.Grid : Grid, Ground.Barriers), new PeopleOverlay(life.Roster, life.NameOf), new ThingsOverlay(life.Uses, () => life.Player)];

    /// <summary>Another village on the ground beyond the shelter. False where there is no ground for one.</summary>
    internal bool HaveVillage(string kind)
    {
        if (Land?.Village is null) return false;
        village = kind;
        Settle(Land);
        return true;
    }

    /// <summary>The walled village with this number stands beside the trail. False where there is no ground for one, or none can be made up.</summary>
    internal bool HaveWalled(int number)
    {
        if (Land?.Walls?.Stands(number) is null) return false;
        walled = number;
        Settle(Land);
        return true;
    }

    private void OfTheVillage(PageLines page)
    {
        if (life.Laid is not LaidTown laid || life.Town is not { } town)
        {
            page.Says(Loads ? "You are still on your way to an island." : "There is no village here. One stands beyond the shelter at the end of the trail and one beside the trail, on islands with room for them.");
            return;
        }
        page.Says($"It is {TownLife.Says(life.Hour)}. The twelve people live in {laid.Name}, for it is the nearer one: {Off(laid.Middle):0} m from you. What stands below is about it.");
        if (Land?.Village is not null)
        {
            page.Button("Go to the old village", "town.go false", "It was laid out by hand. You are set down on the road before its gate.");
            page.Choice("Beyond the shelter stands", village, IslandVillage.Kinds.Select(kind => (kind, PageLines.Command("town.village", kind))));
        }
        if (Land?.Walls is not null)
        {
            page.Button("Go to the walled village", "town.go true", "It is made up by rules, from blocks. You are set down on the road before its gate.");
            page.Button("Another walled village", $"town.walled {walled % MostWalled + 1}", $"The one with the next number, on the same ground. This is number {walled}, and each is always the same.");
        }
        LaidHouse nearest = laid.Houses.MinBy(house => Off(house.Foot))!;
        foreach (LaidHouse house in laid.Houses)
            if (house == nearest || life.IsBurnt(house.Number))
                page.Switch($"{house.Name} has burnt down", life.IsBurnt(house.Number), $"town.burn {house.Number} true", $"town.burn {house.Number} false", house == nearest ? "The house nearest to you. Whoever lives there looks for a bed at night." : "");
        page.Switch("People with real bodies", life.Bodied, "town.bodies true", "town.bodies false", "Without, everybody is made of boxes.");
        page.Button("A shot at the well", "town.shot", "It hits whoever is nearest to the well in the open. They go down and get up again some hours later. Watch what the others do, and ask them.");
        page.Button("You fire at the well", "town.fire", "The same, and it was you. Whoever sees it can say so, and word of it gets about. Hold up whoever runs for the guard by talking to them, and the guard comes without a name.",
            life.IsHere ? null : "You aren't in the village.");
        if (life.Talk.Hangs) page.Button("Tear down the notice", "town.tear", "The guard has put it up at the well. Whoever comes there reads it.");
        if (life.Answers.Shots is [.., var shot])
        {
            page.Says($"The last shot was at {TownLife.Says(shot.At)}{(shot.Hit is ActorId hit ? $" and hit {life.NameOf(hit)}, who {(life.Answers.IsUp(hit) ? "is up again" : $"lies there until {TownLife.Says(shot.Up)}")}" : "")}.\n{string.Join('\n', life.Answers.Tells())}");
            if (life.Talk.Went() is { Count: > 0 } went) page.Says($"How word of it went, each below whoever they have it from:\n{string.Join('\n', went)}");
        }
        if (life.Asking.Heard() is { Count: > 0 } heard) page.Says($"What you have been told, and from whom, the latest first:\n{string.Join('\n', heard)}");
        page.Says($"Of the {TownFolk.Many} people on the farms round about, one after another comes to the village by day.{string.Concat(life.Folk.Tells().Select(line => $"\n{line}"))}");
        if (life.Feelings.Tells().ToArray() is { Length: > 0 } feels) page.Says($"What they feel about you, and why:\n{string.Join('\n', feels)}");
        if (laid.WaysIn.Count > 0) page.Switch("The gates are shut", life.IsShut, "town.gates true", "town.gates false");
        if (laid.Walls.Count > 0) page.Switch("The wall is open", life.IsOpened, "town.gap true", "town.gap false", "A gap three metres wide where the wall is nearest to you.");
        page.Picture("The village from above", new TownDrawing { ColorOf = building => HouseKind.Paint(building.Kind) }.Of(town, [.. life.Marks(), .. Off(laid.Middle) < laid.Radius + 15 ? [new TownMark("you", feet)] : Array.Empty<TownMark>()]));
    }

    /// <summary>The largest number of a walled village.</summary>
    internal const int MostWalled = 9999;

    /// <summary>Sets the player down on the road before a village, looking at it. False where there is none.</summary>
    /// <param name="walls">Whether it is the walled one.</param>
    internal bool GoToVillage(bool walls = false)
    {
        if (Land is not IslandLand land || (walls ? land.Walls?.FromRoad : land.Village?.FromRoad) is not float yaw) return false;
        Vector3 middle = walls ? land.Walls!.Ground.Middle : land.Village!.Middle, off = Facing.Forward(yaw) * ((walls ? WalledGround.Front : OldVillage.Radius) + 8);
        return Brings(land.On(middle.X + off.X, middle.Z + off.Z), Facing.Yaw(-off));
    }

    /// <summary>Sets the player down where the land gives something, looking at it. False where it gives nothing.</summary>
    /// <param name="what">The bushes, the deer or the chest, by what the game calls them.</param>
    internal bool GoToLand(string what)
    {
        if (Land is not IslandLand land || life.Trade.Country.Places is not CountryPlaces its) return false;
        (Vector3 at, float off) = what switch
        {
            Countryside.Bush when its.Bushes.Count > 0 => (its.Bushes.MinBy(bush => Off(bush)), 2.5f),
            Countryside.Deer => (its.Pasture, 32),
            Countryside.Chest => (its.Chest.Centre, 1.8f),
            _ => (default, 0),
        };
        if (off == 0) return false;
        // From the side of the trail's end for the shelter, whose back is a wall, and from wherever there is room for the rest.
        Vector3 from = what == Countryside.Chest ? new(0, 0, 1) : Enumerable.Range(0, 16).Select(i => Facing.Forward(i * MathF.Tau / 16)).FirstOrDefault(way => its.Stands(at + way * off) is not null, Vector3.UnitZ);
        Vector3 spot = at + from * off;
        Brings(land.On(spot.X, spot.Z), Facing.Yaw(-from));
        // The deer are too far off to look at, and what is near lies low.
        if (what != Countryside.Deer) LooksAt = at with { Y = at.Y + (what == Countryside.Bush ? .5f : 0) };
        return true;
    }

    public Vector3? LooksAt { get; private set; }

    public string? CameOf(string action) => action switch
    {
        "island" => $"You are on island {Seed} now.",
        "shot" or "fire" when life.Answers.Shots is [.., var shot] => $"{(shot.By == life.Player ? "You fire a shot" : "There is a shot")} in {life.Laid?.Name}{(shot.Hit is ActorId hit ? $", and {life.NameOf(hit)} goes down" : ", and nobody is hit")}.",
        _ => null,
    };

    /// <summary>The player has a map in their head: they know where the nearest water of each kind is, and what they have seen on another island they don't see here.</summary>
    public void About(List<Thing> things)
    {
        if (Land is null) return;
        things.Add(new Thing("dog", ThingKind.Someone, dog!.Feet, IslandDog.Body) { Place = Called, InCompany = true });
        foreach ((string name, Vector3? spot) in nearest)
            if (spot is Vector3 at) things.Add(new Thing(name, ThingKind.Place, at, new(.5f, .5f)) { Place = Called, OnMap = true });
        if (Land.Trail is IslandTrail trail) things.Add(new Thing("shelter", ThingKind.Place, trail.Door, new(.5f, .5f)) { Place = Called, OnMap = true });
        if (life.Laid is LaidTown town)
        {
            foreach (LaidTown one in life.Standing) things.Add(new Thing(one.IsStone ? "walled village" : "village", ThingKind.Place, one.WaysIn.Count > 0 ? one.WaysIn[0].At.Feet : one.Middle, new(.5f, .5f)) { Place = Called, OnMap = true });
            foreach (LaidHouse house in town.Houses) things.Add(new Thing(house.Name, ThingKind.Place, town.Plan.SiteOf(house.Number)!.Doors[0].Step.Feet, new(.5f, .5f)) { Place = Called });
            life.About(things, Called);
        }
        else life.About(things, Called);
        // One of them stands for all, or else there would be no end of them.
        if (tree is Plant near) things.Add(new Thing("tree", ThingKind.Something, near.Foot, new(near.Trunk, 3)) { Place = Called, OnMap = true });
    }

    private string Called => $"island {Seed}";
    public Vector3? BeginningOf(string place) => Land is not null && place == Called ? Vector3.Zero : null;

    public void Describe(string id, List<Fact> facts)
    {
        life.Trade.Country.Describe(id, facts);
        if (life.Answers.Shows(id) is string does) facts.Add(new("does", does, does));
    }

    public void Here(List<Fact> facts)
    {
        if (Land is not IslandLand land) return;
        string country = OnBridge(land) ? "on a bridge" : land.Country(feet.X, feet.Z);
        facts.Add(new("island", Seed, $"you are on island {Seed}"));
        facts.Add(new("country", country, $"you are {country}"));
        facts.Add(Trees());
        if (life.PlaceAt(feet) is var place and not TownLife.Country) facts.Add(new("village", place, $"it is {TownLife.Says(life.Hour)} in {place}"));
        double deep = Deep(land);
        facts.Add(new("water", swims ? "swimming" : deep > .05 ? "wading" : "none", swims ? "you swim" : deep > .05 ? $"you wade, {deep:0.0} m deep" : ""));
    }

    /// <summary>Whether the bridge carries them, and how deep they stand in water. Under the bridge they wade as anywhere.</summary>
    private bool OnBridge(IslandLand land) => land.Trail?.Deck(feet.X, feet.Z) is double deck && feet.Y > deck - .3;
    private double Deep(IslandLand land) => OnBridge(land) ? land.Level(feet.X, feet.Z) - feet.Y : land.Depth(feet.X, feet.Z);

    /// <summary>Whether trees stand about the player, and which.</summary>
    private Fact Trees()
    {
        const float about = 20;
        const int all = 9;
        (int oaks, int pines, int birches) = trunks!.About(feet, about);
        int many = oaks + pines + birches;
        string most = oaks >= pines && oaks >= birches ? "oaks" : pines >= birches ? "pines" : "birches";
        return new("trees", many >= all ? most : many > 0 ? "a few" : "none", many >= all ? $"trees stand all round you, mostly {most}" : many > 1 ? "a few trees stand about you" : many > 0 ? "a tree stands near you" : "");
    }

    public string Notice(Func<InputAction, string, string> key)
    {
        if (Land is null) return $"Island {Seed} is being made.";
        List<Fact> facts = [];
        Here(facts);
        string about = string.Join(", ", facts.Where(fact => fact.Words.Length > 0).Select(fact => fact.Words));
        string near = string.Join(", ", nearest.Where(one => one.At is not null).Select(one => $"{one.Name} {Far(Off(one.At!.Value))} {Bearing.WindOf(Facing.Yaw(one.At.Value - feet))}"));
        return $"{char.ToUpperInvariant(about[0])}{about[1..]}. {near}.";
    }

    private static string Far(float metres) => metres < 1000 ? FormattableString.Invariant($"{metres:0} m") : FormattableString.Invariant($"{metres / 1000:0.0} km");

    public JsonObject? Observe()
    {
        JsonObject seen = new() { ["island"] = Seed, ["loads"] = Loads };
        if (life.Laid is LaidTown town) seen["village"] = new JsonObject { ["name"] = town.Name, ["hour"] = TownLife.Says(life.Hour), ["peopleHere"] = life.IsHere, ["heard"] = life.Heard };
        (seen["pack"], seen["offers"]) = (life.Trade.Carried, life.Trade.Offering);
        if (Land is not IslandLand land) return seen;
        seen["country"] = OnBridge(land) ? "on a bridge" : land.Country(feet.X, feet.Z);
        seen["trail"] = land.Trail is IslandTrail trail ? $"{trail.Road.Length:0} m to {trail.Door}" : null;
        seen["deep"] = Math.Round(Deep(land), 2);
        seen["swims"] = swims;
        seen["dog"] = $"{dog!.Feet}";
        seen["trunks"] = trunks!.Count;
        seen["tree"] = tree is Plant near ? $"{near.Name} {near.Foot}" : null;
        if (travel is not null)
        {
            seen["travelOpen"] = travel.IsOpen;
            seen["travelRations"] = travel.Rations;
            seen["travelStamina"] = Math.Round(travel.Stamina, 1);
            if (travelLog is not null) seen["travelLog"] = travelLog;
        }
        foreach ((string name, Vector3? at) in nearest) seen[name] = $"{at}";
        return seen;
    }

    public string Everything() => $"{Seed} {step} {feet} {swims} {dog?.Feet} {dog?.Yaw:R} {grid?.Min} {tree?.Spot} {string.Join(' ', nearest)} {life.Everything()} {life.Trade.Everything()}";

    public void Publish()
    {
        isDrawn = true;
        // They begin to grow while the ground still loads, about whoever will see them.
        if (looks is null)
        {
            looks = new PlantLooks(engine);
            if (isSeen) looks.HaveWind(true);
            life.Bodies = bodies = new Bodies(engine, world, MoveTable.Read());
        }
        bodies!.SeenFrom = seenFrom ?? feet;
        if (ground is not null)
        {
            Vector3 eyes = (arriving ? null : seenFrom) ?? feet;
            woods ??= new IslandWoods(engine, looks, ground.Land, eyes);
            woods.Follow(eyes);
        }
        if (Land is not null && travel?.IsOpen != true)
        {
            Vector3 forward = Facing.Forward(dog!.Yaw), at = dog.Feet;
            world.Draw(1, new Box(at + new Vector3(0, .42f, 0), new(.26f, .28f, .72f), Fur), dog.Yaw);
            world.Draw(2, new Box(at + new Vector3(0, .64f, 0) + forward * .42f, new(.2f, .22f, .26f), Fur), dog.Yaw);
            world.Draw(3, new Box(at + new Vector3(0, .60f, 0) + forward * .6f, new(.11f, .11f, .16f), Muzzle), dog.Yaw);
            world.Draw(4, new Box(at + new Vector3(0, .58f, 0) - forward * .42f, new(.06f, .22f, .06f), Fur), dog.Yaw);
            world.Draw(5, new Box(at + new Vector3(0, .14f, 0) + forward * .27f, new(.24f, .28f, .09f), Muzzle), dog.Yaw);
            world.Draw(6, new Box(at + new Vector3(0, .14f, 0) - forward * .27f, new(.24f, .28f, .09f), Muzzle), dog.Yaw);
        }
        travel?.Publish(world, feet, yaw, isDrawn);
        life.Publish();
        burning.Clear();
        life.Trade.Gear.Flames(burning);
        flames ??= new Flames(engine);
        flames.Show(burning, seenFrom ?? feet);
        world.Publish();
    }

    /// <summary>The sky, the wind and the sea with its waves are the Engine's, which has one of each.</summary>
    public void IsSeen(bool seen)
    {
        isSeen = seen;
        sky.IsSeen(seen);
        looks?.HaveWind(seen);
        if (seen) ground?.Sea?.Show();
    }

    public void Dispose()
    {
        travel?.Dispose();
        woods?.Dispose();
        looks?.Dispose();
        ground?.Dispose();
        routes?.Dispose();
        options.Dispose();
        life.Dispose();
        flames?.Dispose();
        world.Dispose();
    }
}
