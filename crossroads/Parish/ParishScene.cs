using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Player;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Commands;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Maps;
using RustyWorlds.Reading;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Saving;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Parish;

/// <summary>What a save has of the parish.</summary>
internal sealed record ParishSave(LedgerState<object, object> People, double Played, bool Crouched, Spot Anchor, int Charges, Owed? Owed, ThingsState Things, int Hammers, IReadOnlyDictionary<string, double> Left, long Happened, IReadOnlyList<Happening> Happenings)
{
    /// <summary>What lies on the hotbar, and which place is chosen.</summary>
    public HotbarState? Hotbar { get; init; }

    /// <summary>What lies on the ring of the player's own.</summary>
    public HotbarState? OwnCommands { get; init; }

    /// <summary>The player's marks on their maps, and what those have drawn themselves.</summary>
    public MapBookState? Maps { get; init; }

    /// <summary>Their notes.</summary>
    public JournalState? Journal { get; init; }
}

/// <summary>
/// Walk about, and the page says which place you are in and what it is like there. A dog keeps you company. It goes over every
/// edge on its own feet, as you do. The scene's origin follows you, and nobody can tell. Two doors, a ring, a journey, a faint and a
/// developer's command take the two of you further than anyone walks (<see cref="ParishTrips"/>), and a wolf or a guard who is
/// close behind comes through a door after you (<see cref="ParishFolk"/>). What you open, take and put down stays so, until the
/// place has been left for long enough to begin anew (<see cref="ParishMemory"/>).
/// </summary>
internal sealed class ParishScene : IScene, IActorMaker<object, object>, IRosterRules
{
    /// <summary>How far the player gets from the scene's origin before it comes after them. A real land's would be hundreds of metres.</summary>
    private const float OriginWithin = 12;
    private const float ClosedGroundVoxel = .25f, ClosedGroundHeight = 2.5f;
    private static readonly BodySize Person = new(.3f, 1.8f), Crouched = new(.3f, new PlayerTuning().CrouchedHeight);
    private static readonly Color Brown = new(.45f, .31f, .18f, 1), Grey = new(.40f, .41f, .44f, 1), Oak = new(.36f, .24f, .14f, 1), Iron = new(.22f, .23f, .26f, 1), Shaft = new(.74f, .64f, .42f, 1), Earth = new(.44f, .33f, .21f, 1);
    private const ulong FirstBody = 100_000;

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly EntityStore store = new();
    private readonly Ledger<object, object> ledger;
    private readonly Edges edges;
    private readonly Grounds grounds;
    private readonly Bodies bodies;
    private readonly SceneOrigin origin;
    private readonly ParishGround ground;
    private readonly ClearSpots spots;
    private readonly ParishDoors doors;
    private readonly ParishFolk folk;
    private readonly ParishBow bow;
    private readonly RosterThings others;
    private readonly ClosedWays closed = new();
    private readonly ShutDoors doorsShut;
    private readonly List<Thing> drawn = [];
    private readonly Happenings happenings = new(kept: 40);
    private CharacterObstacle[] shut = [];
    private ulong shutAt;
    private ulong step;
    private double now;
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private float yaw;
    private bool crossing;
    private Action<Vector3>? withOrigin;
    private Action<Vector3, float>? setDown;
    private Autosave? autosave;
    private Action<string>? before;
    private ClosedGround? closedGround;
    private readonly ClosedVolume[] closedVolumeBuffer = new ClosedVolume[1];
    private ulong groundRevision;

    private sealed record ClosedGround(float Width, VoxelAddress[] Cells, Vector3 Min, Vector3 Max);

    internal ParishScene(Making making, ParishSave? saved = null)
    {
        (engine, PlayTime play) = (making.Engine, making.Play);
        world = making.World([], voxelSize: ClosedGroundVoxel);
        bodies = new Bodies(engine, world, MoveTable.Read());
        doorsShut = new ShutDoors(closed);
        Ground = new WalkGround(new Barriers(engine.Spatial, Session, doorsShut));
        now = saved?.Played ?? 0;
        PlayerCrouches = saved?.Crouched ?? false;

        store.Register(EngineComponentTypes.Transform);
        ledger = new Ledger<object, object>(this);
        if (saved is not null) ledger.Restore(saved.People);
        Hotbar = saved?.Hotbar ?? new([new(ParishTrips.Recall), new("anchor"), new(ParishTrips.Journey), new(ParishTrips.Visit), new(ParishTrips.Unstick), new(ParishTrips.Faint), new("put-down"), new("rest", "week")]);
        OwnCommands = saved?.OwnCommands;
        Roster = new Roster(store, ledger, this, now);
        Player = ledger.Know(ActorOrigin.Named("player"));
        Dog = ledger.Know(ActorOrigin.Named("dog"));
        (Wolf, Guard) = (ledger.Know(ParishFolk.Wolf), ledger.Know(ParishFolk.Guard));
        // Everything that follows from going from one place to another is on this list, and nowhere else.
        edges = new Edges(Atlas, Roster,
            new AsTheyLeave("what you are told", edge => Tell("leave", edge)),
            new AsTheyLeave("how long you have been away", edge =>
            {
                if (edge.Who == Player) doors!.Memory.Left(edge.Place);
            }),
            new AsTheyEnter("what you are told", edge => Tell("enter", edge)),
            new AsTheyEnter("what is saved", Save));
        grounds = new Grounds(Atlas, engine.WorldOrigin);
        ground = new ParishGround(world, grounds, Atlas, Ground, part => doors!.Come(part), () => doors!.Things, doorsShut);
        // A spot under a roof has one, whatever the place says: the porch is in the street. Where nothing is loaded the place has to say.
        Atlas.SpotFirst(ParishMap.Roof, (in Spot at, out bool roof) =>
        {
            roof = false;
            if (grounds.GroundAt(at) != RustyWorlds.Actors.Ground.Ready) return false;
            Vector3 head = Roster.InScene(at.Place, at.Feet) + Vector3.UnitY * Person.Height;
            return roof = Ground.Barriers.Stops(Reaching.Look, head, head + Vector3.UnitY * 8);
        });
        // Everything that is a bare point of the scene, and nothing else has to be thought of when the origin moves.
        origin = new SceneOrigin(grounds, Session, Roster,
            new AlsoMoves("what is drawn", moved => world.Follow(moved.LocalDelta)),
            new AlsoMoves("those with a body", moved => bodies.MoveOrigin(moved.LocalDelta)),
            new AlsoMoves("the ways about", moved => ground.MoveOrigin(moved.LocalDelta)),
            new AlsoMoves("what there is to use", moved =>
            {
                doors!.Things.OriginMoved();
                doors.Uses.MoveOrigin(moved.LocalDelta);
            }),
            new AlsoMoves("the player", moved => withOrigin?.Invoke(moved.LocalDelta)),
            new AlsoMoves("closed ground", moved =>
            {
                if (closedGround is { } mound)
                    closedGround = mound with { Min = mound.Min + moved.LocalDelta, Max = mound.Max + moved.LocalDelta };
            }));
        spots = new ClearSpots(Atlas, Roster, Ground)
        {
            OpenGround = at => Atlas.Ask(ParishMap.Open, at) ? 0 : null,
            Accepts = (_, at) => !ground.InABox(at),
        };
        Maps = new MapBook(new ParishMaps(() => Loads ? null : Roster.Where(Player), at => Atlas.In(ParishMap.Heath, at).Feet, () => yaw, saved?.Maps?.Seen.Keys ?? []), saved?.Maps);
        Journal = new Journal(new NothingToRead(), saved?.Journal, Maps);
        Trips = new ParishTrips(Player, Atlas, ground, Roster, spots, () => now, why => happenings.Add(new Happening(0, now, "stay") { Why = why }));
        Trips.Crossings = new Crossings(Player, Atlas, Roster, edges, Trips, origin) { OriginWithin = OriginWithin };
        Trips.Doors = doors = new ParishDoors(store, ledger, Roster, this, Ground, closed, Atlas, Trips, () => now, saved);
        Trips.Folk = folk = new ParishFolk(Player, Dog, Wolf, Guard, Atlas, ground, Roster);
        bow = new ParishBow(Player, ledger, Roster, Ground.Barriers, Atlas, grounds, () => happenings.Add(new Happening(0, now, "hit")));
        play.Takes("your arrow", () => bow.Flies, canAct: true);
        play.Takes("your bow", () => bow.Drawn, canAct: true);
        play.Holds("the way there", () => Trips.Crossings.HoldsWorld);
        play.Takes("your journey", () => Trips.Crossings.UnderWay is { Why: ParishTrips.Journey });
        play.Takes("the ring", () => Trips.Crossings.UnderWay is { Why: ParishTrips.Recall });
        others = new RosterThings(ledger, Roster, Player, ParishFolk.Hound, (who, _) => new Thing(ledger.OriginOf(who).Name, ThingKind.Someone, default, default));

        if (saved is not null)
        {
            // Where the player is, or is being taken, is loaded as for any trip, and the world is held until they stand there.
            (Trips.Anchor, Trips.Charges, Trips.Owed) = (saved.Anchor, saved.Charges, saved.Owed);
            happenings.Restore(saved.Happened, saved.Happenings);
            if (Roster.Where(Player) is Spot was) doors.Memory.NeverLeft = ParishMap.PartOf(Atlas, was);
            return;
        }
        ParishGround.Piece home = ground.Need(ParishMap.Home);
        while (!ground.GoOn(home)) { }
        ground.Stand(home, Roster);
        Trips.Anchor = SpotAt(ParishMap.PlayerStart);
        Roster.Send(Player, Whereabouts.At(SpotAt(ParishMap.PlayerStart)));
        Roster.Send(Dog, Whereabouts.At(SpotAt(ParishMap.DogStart)));
        Roster.Belong(ParishMap.Heath, ParishFolk.Living);
        Roster.Step(now);
        Roster.Send(Dog, Whereabouts.InCompanyOf(Player));
    }

    public MapBook Maps { get; }

    /// <summary>In the parish nobody has written anything. The journal has the player's notes, and their marks on the maps.</summary>
    public Journal Journal { get; }

    private sealed class NothingToRead : IJournalRules
    {
        public Text? Find(string id) => null;
    }
    internal Atlas Atlas { get; } = ParishMap.Places();
    internal Ledger Ledger => ledger;
    internal ClearSpots Spots => spots;
    internal Roster Roster { get; }
    internal ParishTrips Trips { get; }
    internal ActorId Player { get; }
    internal ActorId Dog { get; }
    internal ActorId Wolf { get; }
    internal ActorId Guard { get; }

    /// <summary>For a test: whether somebody is after the player, and what is in the air.</summary>
    internal bool IsAfterYou(ActorId who) => folk.IsAfterYou(who);
    internal ReadOnlySpan<Shot> Arrows => bow.Strikes.Shots;

    /// <summary>For a test: what there is to use, here and elsewhere.</summary>
    internal Things Things => doors.Things;

    /// <summary>For a test: in how many updates a piece of ground is loaded.</summary>
    internal int LoadsIn { set => ground.LoadsIn = value; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid? Grid => ground.Here?.Grid;
    public PlayerTuning Body(PlayerTuning usual) => usual with { RecoveryRules = (usual.RecoveryRules ?? new RecoveryRules()) with { Places = this } };
    public ulong GroundRevision => groundRevision;
    public ReadOnlyMemory<ClosedVolume> ClosedVolumes
    {
        get
        {
            if (closedGround is not { } mound) return default;
            closedVolumeBuffer[0] = new ClosedVolume(mound.Min, mound.Max);
            return closedVolumeBuffer;
        }
    }

    public Vector3? RecoveryScene(in Spot spot) =>
        grounds.GroundAt(spot) == RustyWorlds.Actors.Ground.Ready ? Roster.InScene(spot.Place, spot.Feet) : null;

    public Spot? RecoverySpot(Vector3 sceneFeet, float yawRadians) =>
        !Loads && Roster.Where(Player) is Spot cur && grounds.GroundAt(cur) == RustyWorlds.Actors.Ground.Ready
            ? Atlas.Innermost(new Spot(cur.Place, sceneFeet - grounds.SceneOffset(cur.Place), yawRadians))
            : null;
    public string PlayersPlace => Loads ? "" : Roster.StandingOf(Player).Place;
    public string PlaceAt(Vector3 feet) => PlayersPlace;
    public BodySize? BodyOf(ActorId who) => BodyOf(ledger.OriginOf(who));
    public Inspector? Inspector => field ??= new(Roster, ledger, who => ledger.OriginOf(who).Name, at => $"{at:0} s", () => Player, folk);
    public StrikeLog? Blows => bow.Strikes.Log;
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) =>
    [
        new PeopleOverlay(Roster, who => ledger.OriginOf(who).Name), new BodiesOverlay(Roster, bow.Strikes), new BlowsOverlay(bow.Strikes.Log!, Roster), new ThingsOverlay(doors.Uses, () => Player),
        new DoorsOverlay(closed, () => Grid), new GridOverlay(() => Grid, Ground.Barriers), new WaysOverlay(() => ground.Ways, engine.Spatial, who => ledger.OriginOf(new ActorId(who)).Name),
    ];
    public Vector3 PlayerFeet => Loads ? default : Roster.StandingOf(Player).Feet;
    public float PlayerYawDegrees => Loads ? 0 : 150;
    public bool PlayerCrouches { get; private set; }
    public long Happened => happenings.Count;
    public (Uses, ActorId)? Usable => (doors.Uses, Player);
    public void Describe(string id, List<Fact> facts) => doors.Things.Describe(id, facts);

    public string Notice(Func<InputAction, string, string> key) => Loads ? "You are on your way." : string.Join(" ", Facts(Roster.Where(Player)!.Value).Select(fact => $"{char.ToUpperInvariant(fact.Words[0])}{fact.Words[1..]}."));

    public void Look(Vector3 forward) => (looking, yaw) = (forward, Facing.Yaw(forward, yaw));

    public void Step(float seconds, Vector3 playerFeet)
    {
        step++;
        Roster.Walk(Player, playerFeet, yaw);
        Roster.Step(now += seconds);
        ground.Step();
        folk.Step(seconds, playerFeet, step);
        doors.Step(seconds);
        bow.Step(seconds, looking);
        edges.Step();
        origin.Follow(Roster.Where(Player)!.Value, OriginWithin);
    }

    public void Meanwhile()
    {
        crossing = true;
        try
        {
            Trips.Step();
        }
        finally
        {
            crossing = false;
        }
    }

    public bool Loads => Trips.Crossings.HoldsWorld;
    public bool Keeps(string underWay) => underWay == "your journey";

    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) => (this.withOrigin, setDown) = (withOrigin, to);

    public void Remembers(Sight sight) => doors.Memory.Also = sight.Forget;

    /// <summary>What the player's body meets beside the walls.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            if (shutAt == doorsShut.Revision) return shut;
            shutAt = doorsShut.Revision;
            return shut = Array.ConvertAll(doorsShut.Colliders.ToArray(),
                door => new CharacterObstacle(door.Entity, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), door.Min, door.Max, true, Vector3.Zero, Vector3.Zero));
        }
    }

    public void Reshape(BodySize player)
    {
        PlayerCrouches = player.Height < Person.Height;
        Roster.Reshape(Player, new Body(player));
    }

    public void Offer(Actions actions)
    {
        actions.Add(Trip(ParishTrips.Recall, "The ring on your finger brings you back to the spot it knows, with whoever keeps you company. You can walk about until it does.", "the ring"));
        actions.Add(new("shoot", "Shoots an arrow straight ahead. It is blunt, and does nobody any harm.", _ => bow.Shoot())
        {
            Plain = true, Takes = "your bow", Refuses = _ => Loads ? new(RefusalKind.NotReady, "You are on your way.") : bow.Drawn ? new(RefusalKind.NotReady, "You are still at your last shot.") : null,
        });
        actions.Add(new("anchor", "Has the ring know the spot where you stand.", _ => Trips.Anchor = Roster.Where(Player)!.Value) { Plain = true });
        actions.Add(Trip(ParishTrips.Journey, "Sets out for the chapel three kilometres off, or back to the hamlet. You can walk about until you leave.", "your journey", [ParishMap.Hamlet, ParishMap.Chapel], () => OnHome ? ParishMap.Chapel : ParishMap.Hamlet));
        actions.Add(Trip(ParishTrips.Visit, "A developer's command. Puts you in a place at once, whatever the game would say to that.", null, [.. ParishMap.Known.Select(one => one.Name)], NextToVisit));
        actions.Add(Trip(ParishTrips.Unstick, "Sets you down on the nearest clear floor, for when you are stuck in something.", null));
        actions.Add(new("put-down", "Puts a hammer that you carry down before you.", _ => doors.PutDown(Player))
        {
            Plain = true, Refuses = _ => Loads ? new(RefusalKind.NotReady, "You are on your way.") : doors.Hammers == 0 ? new(RefusalKind.AgainstTheRules, "You carry nothing to put down.") : null,
        });
        actions.Add(new("rest", "Lets a week or a month go by where you are.", asked => Rest(asked.To == "month" ? 30 : 7))
        {
            Plain = true, On = ActsOn.AChoice, Choices = () => ["week", "month"],
            Refuses = _ => Loads ? new(RefusalKind.NotReady, "You are on your way.") : IsAfterYou(Wolf) || IsAfterYou(Guard) ? new(RefusalKind.AgainstTheRules, "You can't rest while somebody is after you.") : null,
        });
        actions.Add(Trip(ParishTrips.Faint, "You faint, as if you had been beaten, and wake in the chapel.", null, to: () => ParishMap.Chapel));
        actions.Add(new("close-ground", "Closes solid ground of the given width in metres (0.5 to 4) over where you stand, or clears it.",
            asked => CloseGround(asked.To == "clear" ? null : (float)(asked.Much ?? 2)))
        {
            Plain = true,
            On = ActsOn.AChoice,
            Choices = () => ["clear"],
            Much = new("metres", .5, 4),
            Refuses = _ => Loads ? new(RefusalKind.NotReady, "You are on your way.") : null,
        });
    }

    /// <summary>Closes a solid voxel mound of <paramref name="widthMetres"/> around the player, stopping at walls, or clears it when null.</summary>
    internal void CloseGround(float? widthMetres)
    {
        if (closedGround is { Cells.Length: > 0 } existing)
        {
            VoxelEdit[] clear = Array.ConvertAll(existing.Cells, cell => new VoxelEdit(VoxelEditKind.Clear, cell, 0));
            engine.Voxel.ApplyEdits(new VoxelEditTransaction(Session, clear));
            closedGround = null;
            groundRevision++;
        }

        if (widthMetres is not float width || width <= 0f)
            return;

        Vector3 feet = Roster.StandingOf(Player).Feet;
        Vector3 chest = feet + Vector3.UnitY * .9f;
        float ceiling = Ground.Barriers.Clear(Reaching.Body, feet + Vector3.UnitY * .2f, feet + Vector3.UnitY * (ClosedGroundHeight + .2f)) + .2f;
        int cells = Math.Max(2, (int)MathF.Round(width / ClosedGroundVoxel));
        int heightCells = Math.Max(2, (int)MathF.Floor(MathF.Min(ClosedGroundHeight, ceiling) / ClosedGroundVoxel));
        int cx = (int)MathF.Round(feet.X / ClosedGroundVoxel);
        int cy = (int)MathF.Floor(feet.Y / ClosedGroundVoxel);
        int cz = (int)MathF.Round(feet.Z / ClosedGroundVoxel);
        int x0 = cx - cells / 2, x1 = x0 + cells;
        int z0 = cz - cells / 2, z1 = z0 + cells;
        int y0 = cy, y1 = cy + heightCells;

        // If a wall stands within half a width on one side, shift the refill to abut it without crossing it.
        float half = width * .5f;
        float posZ = Ground.Barriers.Clear(Reaching.Body, chest, chest + Vector3.UnitZ * half);
        float negZ = Ground.Barriers.Clear(Reaching.Body, chest, chest - Vector3.UnitZ * half);
        if (posZ < half && negZ >= half)
        {
            int limit = (int)MathF.Floor((feet.Z + posZ) / ClosedGroundVoxel);
            if (limit > cz) (z0, z1) = (limit - cells, limit);
        }
        else if (negZ < half && posZ >= half)
        {
            int limit = (int)MathF.Ceiling((feet.Z - negZ) / ClosedGroundVoxel);
            if (limit <= cz) (z0, z1) = (limit, limit + cells);
        }

        float posX = Ground.Barriers.Clear(Reaching.Body, chest, chest + Vector3.UnitX * half);
        float negX = Ground.Barriers.Clear(Reaching.Body, chest, chest - Vector3.UnitX * half);
        if (posX < half && negX >= half)
        {
            int limit = (int)MathF.Floor((feet.X + posX) / ClosedGroundVoxel);
            if (limit > cx) (x0, x1) = (limit - cells, limit);
        }
        else if (negX < half && posX >= half)
        {
            int limit = (int)MathF.Ceiling((feet.X - negX) / ClosedGroundVoxel);
            if (limit <= cx) (x0, x1) = (limit, limit + cells);
        }

        WorldOriginReadout worldOrigin = engine.WorldOrigin.Read(new WorldOriginReadRequest(Session));
        long voxPerMetre = (long)MathF.Round(1f / ClosedGroundVoxel);
        long ox = worldOrigin.CellX * voxPerMetre, oy = worldOrigin.CellY * voxPerMetre, oz = worldOrigin.CellZ * voxPerMetre;
        List<VoxelAddress> placed = [];
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        for (int z = z0; z < z1; z++)
            for (int x = x0; x < x1; x++)
            {
                Vector3 colCentre = new((x + .5f) * ClosedGroundVoxel, chest.Y, (z + .5f) * ClosedGroundVoxel);
                if (Ground.Barriers.Stops(Reaching.Body, chest, colCentre)) continue;
                for (int y = y0; y < y1; y++)
                {
                    placed.Add(new(x + ox, y + oy, z + oz));
                    min = Vector3.Min(min, new(x * ClosedGroundVoxel, y * ClosedGroundVoxel, z * ClosedGroundVoxel));
                    max = Vector3.Max(max, new((x + 1) * ClosedGroundVoxel, (y + 1) * ClosedGroundVoxel, (z + 1) * ClosedGroundVoxel));
                }
            }

        if (placed.Count == 0) return;
        VoxelEdit[] edits = Array.ConvertAll(placed.ToArray(), cell => new VoxelEdit(VoxelEditKind.Set, cell, 1));
        engine.Voxel.ApplyEdits(new VoxelEditTransaction(Session, edits));
        closedGround = new ClosedGround(width, [.. placed], min, max);
        groundRevision++;
    }

    /// <summary>An action that is a trip. What the trip's own rules say against it, the action says.</summary>
    private PlayerAction Trip(string why, string says, string? takes, string[]? choices = null, Func<string>? to = null) =>
        new(why, says, asked =>
        {
            if (why == ParishTrips.Journey) before?.Invoke(Saves.SettingOut);
            Trips.Begin(why, asked.To ?? to?.Invoke());
        })
        {
            Plain = true, On = choices is null ? ActsOn.Nothing : ActsOn.AChoice, Choices = choices is null ? null : () => choices, Takes = takes,
            Refuses = asked => Loads ? new(RefusalKind.NotReady, "You are on your way.") : Trips.Refuses(Trips.To(why, asked.To ?? to?.Invoke())) is string no ? new(RefusalKind.AgainstTheRules, no) : null,
        };

    /// <summary>So many days go by in one step. Nobody is still coming through the door behind the player after that.</summary>
    private void Rest(double days)
    {
        before?.Invoke(Saves.Resting);
        now += days * ParishMemory.Day;
        ground.LeaveBehind(Roster);
    }

    private bool OnHome => ground.Here?.Part == ParishMap.Home;

    /// <summary>The place after the one the player is in, so that a key goes round all of them.</summary>
    private string NextToVisit()
    {
        string called = Atlas.Ask(ParishMap.Called, Roster.Where(Player)!.Value);
        return ParishMap.Known[(Array.FindLastIndex(ParishMap.Known, one => one.Name == called || one.At.Place == called && one.Name != ParishMap.Ruin) + 1) % ParishMap.Known.Length].Name;
    }

    public string Place => Scenes.Keys.Parish;
    public IReadOnlyList<Key> Keys { get; } =
    [
        Key.Of(Scenes.Keys.Recall, new Asked(ParishTrips.Recall)),
        Key.Of(Scenes.Keys.Anchor, new Asked("anchor")),
        Key.Of(Scenes.Keys.Journey, new Asked(ParishTrips.Journey)),
        Key.Of(Scenes.Keys.Unstick, new Asked(ParishTrips.Unstick)),
        Key.Of(Scenes.Keys.PutDown, new Asked("put-down")),
        Key.Of(Scenes.Keys.Map, new Asked(Stage.MapAction)),
        Key.Of(Scenes.Keys.Journal, new Asked(Notebook.OpenAction)),
        Key.Of(Scenes.Keys.Rest, new Asked("rest", "week")),
        Key.Of(Scenes.Keys.Shoot, new Asked("shoot")),
    ];

    // Everything else that has a key, so that a controller reaches it.
    private Hotbar? hotbar, own;
    public HotbarState Hotbar { get => hotbar?.Save() ?? field; }
    public HotbarState? OwnCommands { get => own?.Save() ?? field; }
    public void Opens(Hotbar hotbar, Hotbar ownCommands) => (this.hotbar, own) = (hotbar, ownCommands);
    public IReadOnlyList<DeveloperPage> Pages => pages ??= [new("parish", "The parish", page =>
    {
        page.Button("Faint", $"words.do {ParishTrips.Faint}", "You wake up in the chapel.");
        page.Under("Close ground");
        foreach (string width in (string[])["0.5", "1", "2", "4"])
            page.Button($"{width} m", PageLines.Command("words.do", $"close-ground {width}"), $"Closes {width} m of solid ground over where you stand.");
        page.Button("Clear", PageLines.Command("words.do", "close-ground clear"), "Clears the closed ground.");
        page.Under("Visit");
        foreach ((string name, _) in ParishMap.Known) page.Button(name, PageLines.Command("words.do", $"{ParishTrips.Visit} {name}"));
    })];
    private DeveloperPage[]? pages;
    public IReadOnlyList<RingLine> OnTheRing => [new("Your journal", new(Notebook.OpenAction)), new("Your map", new(Stage.MapAction))];

    /// <summary>The parish from what a save of it has, by way of its text, as after leaving the game and coming back.</summary>
    public Func<Making, IScene> Kept()
    {
        string text = Written();
        return making => new ParishScene(making, JsonSerializer.Deserialize<ParishSave>(text, AsJson.Whole));
    }

    public string Written() => JsonSerializer.Serialize(new ParishSave(ledger.Read(), now, PlayerCrouches, Trips.Anchor, Trips.Charges, Trips.Owed, doors.Things.Read(), doors.Hammers, doors.Memory.Read(), happenings.Count, [.. happenings.Last]) { Hotbar = Hotbar, OwnCommands = OwnCommands, Maps = Maps.Save(), Journal = Journal.Save() }, AsJson.Whole);

    internal static Func<Making, IScene> From(string text)
    {
        ParishSave saved = JsonSerializer.Deserialize<ParishSave>(text, AsJson.Whole)!;
        return making => new ParishScene(making, saved);
    }

    public string? Where => Roster.Where(Player) is Spot at ? Atlas.Ask(ParishMap.Called, at) : null;

    /// <summary>
    /// It saves when you come into a place that is called something, or out of one, and before a week passes or a journey begins. It never
    /// does while somebody is after you, nor while a trip is under way: that one isn't saved.
    /// </summary>
    public void SavesItself(Autosave autosave, Action<string> before)
    {
        (this.autosave, this.before) = (autosave, before);
        autosave.NotWhile("a fight", () => IsAfterYou(Wolf) || IsAfterYou(Guard));
        autosave.NotWhile("being on the way", () => Trips.Crossings.UnderWay is not null);
    }

    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;

    public void Publish()
    {
        ulong id = 1;
        Beast(Dog, 1, Brown);
        Beast(Wolf, 1.2f, Grey);
        if (Roster.PresenceOf(Guard) != Presence.Away)
        {
            Standing guard = Roster.StandingOf(Guard);
            bodies.SeenFrom = seenFrom ?? Roster.StandingOf(Player).Feet;
            bool lies = guard.Fate != Fate.Alive;
            bodies.Show(FirstBody, "guard", lies ? Move.Lie : Move.Stand, guard.Feet, lies ? guard.Yaw + MathF.PI : guard.Yaw, now);
        }
        drawn.Clear();
        if (Roster.Where(Player) is Spot from) doors.Things.About(drawn, from.Place);
        foreach (Thing thing in drawn)
            if (thing.Stands is Placed its) world.Draw(id++, new Box(its.Bounds.Middle, its.Shape.Boxes[0].Max - its.Shape.Boxes[0].Min, thing.Sort == ParishMap.Hammer ? Iron : Oak), its.Turn);
        foreach (Shot shot in bow.Strikes.Shots) world.Draw(id++, new Box(Roster.InScene(shot.Place, shot.At), new(.05f, .05f, .7f), Shaft), Facing.Yaw(shot.Way));
        if (closedGround is { } mound) world.Draw(id++, new Box((mound.Min + mound.Max) * .5f, mound.Max - mound.Min, Earth));
        world.Publish();

        void Beast(ActorId who, float size, Color fur)
        {
            if (Roster.PresenceOf(who) == Presence.Away) return;
            Standing one = Roster.StandingOf(who);
            world.Draw(id++, new Box(one.Feet + new Vector3(0, .4f, 0) * size, new Vector3(.3f, .35f, .8f) * size, fur), one.Yaw);
            world.Draw(id++, new Box(one.Feet + (new Vector3(0, .6f, 0) + Facing.Forward(one.Yaw) * .45f) * size, new Vector3(.22f, .22f, .3f) * size, fur), one.Yaw);
        }
    }

    public JsonObject? Observe()
    {
        JsonObject seen = new() { ["dog"] = $"{Roster.Where(Dog)!.Value.Feet} {Roster.Where(Dog)!.Value.Place}" };
        foreach (Fact fact in Facts(Roster.Where(Player)!.Value)) seen[fact.Name] = fact.Value.ToString();
        seen["spot"] = $"{Roster.Where(Player)}";
        seen["anchor"] = $"{Trips.Anchor}";
        foreach (ActorId who in new[] { Wolf, Guard }) seen[ledger.OriginOf(who).Name] = $"{Roster.PresenceOf(who)} {Roster.Where(who)}{(IsAfterYou(who) ? " after you" : "")}";
        seen["arrows"] = new JsonArray([.. bow.Strikes.Shots.ToArray().Select(shot => JsonValue.Create(shot.ToString()))]);
        seen["things"] = AsJson.Seen(doors.Things.Read());
        seen["hammers"] = doors.Hammers;
        seen["left"] = AsJson.Seen(doors.Memory.Read());
        seen["now"] = now;
        seen["trips"] = $"{Trips.Ended} {Trips.Crossings.UnderWay?.Why} {Trips.Owed}";
        seen["closedGround"] = closedGround is { } mound ? $"{mound.Width:0.#} {mound.Min} {mound.Max}" : "none";
        return seen;
    }

    // For whoever plays in words.

    public void About(List<Thing> things)
    {
        if (ground.Here is not ParishGround.Piece here) return;
        Vector3 zero = ground.Zero(here.Part);
        foreach ((string name, ThingKind kind, Vector3 at, BodySize size) in here.Part.Things) things.Add(new Thing(name, kind, zero + at, size) { Place = here.Part.Zero.Place });
        doors.Things.About(things, here.Part.Zero.Place);
        others.About(things);
        if (Maps.Rules.Here is { Map: string } on) Maps.About(things, Roster.StandingOf(Player).Feet - on.Feet, here.Part.Zero.Place);
    }

    /// <summary>What the player saw on other ground they know again when they are back there.</summary>
    public Vector3? BeginningOf(string place) => ground.Here is not null && Roster.Where(Player) is Spot at && Atlas.Together(place, at.Place) ? grounds.SceneOffset(place) : null;

    public void Here(List<Fact> facts) => facts.AddRange(Facts(Roster.Where(Player)!.Value));
    public void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);
    public string Say(Happening known) => known.What switch { "enter" => $"You come into the {known.With}.", "leave" => $"You leave the {known.With}.", "follow" => $"The {known.Who} comes in after you.", "hit" => "Your arrow sticks in the straw.", _ => $"You stay where you are. {known.Why}" };

    /// <summary>What it is like where the player is: every answer comes from the places, and none from what kind of place it is.</summary>
    private IEnumerable<Fact> Facts(Spot at)
    {
        float dark = Atlas.Ask(ParishMap.Dark, at);
        string called = Atlas.Ask(ParishMap.Called, at);
        string? law = Atlas.Ask(ParishMap.Law, at);
        bool roof = Atlas.Ask(ParishMap.Roof, at), camp = Atlas.Ask(ParishMap.Camp, at);
        return
        [
            new("place", called, $"you are {(called == ParishMap.Heath ? "on" : "in")} the {called}"),
            new("roof", roof, roof ? "there is something over your head" : "the sky is over you"),
            new("dark", MathF.Round(dark, 2), dark switch { < .1f => "it is light", < .5f => "it is dim", < .95f => "it is nearly dark", _ => "it is dark" }),
            new("law", law ?? "none", law is null ? "nobody's law holds here" : $"the law here is {law}'s"),
            new("camp", camp, camp ? "you may camp" : "you may not camp"),
            new("carry", doors.Hammers, doors.Hammers switch { 0 => "you carry nothing", 1 => "you carry a hammer", int many => $"you carry {many} hammers" }),
            new("ring", Trips.Charges, Trips.Charges == 0 ? "the ring is spent" : $"the ring brings you back {(Trips.Charges == 1 ? "once more" : $"{Trips.Charges} times more")}"),
        ];
    }

    /// <summary>The player is told of a place that is called something else than what is around it, and so of no square of the heath.</summary>
    private void Tell(string what, in Edge edge)
    {
        // Someone who wasn't here before has come into the game, and not into a place.
        if (edge.From is null) return;
        if (edge.Who != Player)
        {
            // Company comes along, and is no news.
            if (what == "enter" && edge.Who != Dog && edge.Place == edge.To && !Atlas.Together(edge.From.Name, edge.To.Name)) happenings.Add(new Happening(0, now, "follow") { Who = ledger.OriginOf(edge.Who).Name });
            return;
        }
        string called = Atlas.Ask(ParishMap.Called, new Spot(edge.Place.Name, default)), around = edge.Place.Around is Place outer ? Atlas.Ask(ParishMap.Called, new Spot(outer.Name, default)) : "";
        if (called != around) happenings.Add(new Happening(0, now, what) { With = called });
    }

    /// <summary>
    /// From under the sky to under a roof, or back, is going in or out, on foot or through a door. Anywhere else that has another name is
    /// somewhere to arrive. The squares of the heath are neither.
    /// </summary>
    private void Save(Edge edge)
    {
        if (edge.Who != Player || edge.From is null || edge.Place != edge.To) return;
        (string Called, bool Roof) from = Ask(edge.From), to = Ask(edge.To);
        if (from.Called == to.Called) return;
        autosave?.Ask(!Trips.SetsDownFarAway && from.Roof != to.Roof ? Saves.InOrOut : Saves.Arriving);

        (string, bool) Ask(Place place) => (Atlas.Ask(ParishMap.Called, new Spot(place.Name, default)), Atlas.Ask(ParishMap.Roof, new Spot(place.Name, default)));
    }

    private Spot SpotAt(Vector3 feet)
    {
        Spot land = new(ParishMap.Heath, feet);
        return Atlas.Innermost(land);
    }

    // The roster's questions.

    public Ground GroundAt(in Spot spot) => grounds.GroundAt(spot);
    public Spot? Room(ActorId who, in Spot near, BodySize body) => spots.Near(who, near, body);
    public void NoRoom(ActorId who) => Trips.Crossings.NoRoom(who);

    /// <summary>Whoever a trip has set down stands there, and so does the player's own body. Crouching leaves it where it is.</summary>
    public void Placed(ActorId who, Actor actor, in Spot at)
    {
        if (crossing && who == Player) setDown?.Invoke(Roster.InScene(at.Place, at.Feet), at.Yaw);
    }

    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    public bool Together(string place, string other) => Atlas.Together(place, other);
    public bool Within(string place, string around) => Atlas.Within(place, around);
    public Spot Innermost(in Spot at) => Atlas.Innermost(at);
    public Vector3 SceneOffset(string place) => grounds.SceneOffset(place);

    public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, object? notes) => actor.Add(new Body(BodyOf(origin)));

    private BodySize BodyOf(ActorOrigin origin) => origin.Name switch { "dog" => ParishFolk.Hound, "wolf" => ParishFolk.Beast, "guard" => ParishFolk.Tall, _ => PlayerCrouches ? Crouched : Person };

    public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;

    public void Dispose() => world.Dispose();
}
