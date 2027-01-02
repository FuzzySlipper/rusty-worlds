using System.Globalization;
using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Reading;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using Wares = Crossroads.Containers.Goods;

namespace Crossroads.Street;

/// <summary>What the street keeps of someone: what they carry, whether they have eaten, and what they know of locks.</summary>
/// <param name="Pack">What is in their pack, or null as long as it is as it was to begin with.</param>
/// <param name="Fed">Whether they have eaten.</param>
/// <param name="Learned">How many locks they have picked.</param>
/// <param name="Laid">Where everything lies in the pack, in the order of <see cref="Pack"/>, or null when that says it already.</param>
internal sealed record Kept(string? Pack = null, bool Fed = false, int Learned = 0, string? Laid = null);

/// <summary>What somebody of the street has to do with the player.</summary>
/// <param name="Lends">Whether they have said that the key may be taken.</param>
/// <param name="Knows">Whether they have seen that the player has something of theirs, and have said so.</param>
/// <param name="Stays">Whether a save has where they stand, whatever they are at. The others are about their day again after loading.</param>
internal sealed record Notes(bool Lends = false, bool Knows = false, bool Stays = false);

/// <summary>Everything a save has of the street, as plain values: only what isn't as it was to begin with.</summary>
internal sealed record StreetSave(LedgerState<Kept, Notes> People, ThingsState Things, double Played, long Happened, IReadOnlyList<Happening> Happenings, IReadOnlyList<string> Left, float Owed = 0)
{
    /// <summary>What lies on the hotbar, and which place is chosen.</summary>
    public HotbarState? Hotbar { get; init; }

    /// <summary>What lies on the ring of the player's own.</summary>
    public HotbarState? OwnCommands { get; init; }

    /// <summary>What the player has read, and their notes.</summary>
    public JournalState? Journal { get; init; }

    /// <summary>What has become of the ring and of the key, and what the well has told of them.</summary>
    public IReadOnlyList<History>? Histories { get; init; }
    public IReadOnlyList<Told>? Told { get; init; }

    /// <summary>What is still to clear up this morning, or null when it is done.</summary>
    public Clearing? Clearing { get; init; }

    /// <summary>What the night has besides: who has noticed what, and what they know of it.</summary>
    public NightSave? Night { get; init; }

    /// <summary>Physical state of loose carryable crates (settled, held, airborne or settling).</summary>
    public CarryState? Carrying { get; init; }

    /// <summary>What daytime witnesses know of thefts, carried-off goods and returns.</summary>
    public KnowledgeState? Witnesses { get; init; }

    /// <summary>Active carry-off deduplication keys so reload never fires a second carry-off witness.</summary>
    public IReadOnlyList<string>? CarriedOff { get; init; }

    /// <summary>Whether spotted taking is prevented or completes while witnessed.</summary>
    public DiscoveryPolicy DiscoveryPolicy { get; init; }
}

/// <summary>
/// A small game made of things to use: a gate that a lever moves, houses with doors, a shop that opens and shuts, a chest, a
/// barrel, a well, a bed, a board, a bag, and something hidden. Things lie in them to be taken, and a dead traveller outside
/// the wall has some too. The player, a shopkeeper, a neighbour and a fox all use them the same way.
/// </summary>
internal sealed class Street : IActorMaker<Kept, Notes>, IRosterRules, IMindRules, IUseRules, ICarryRules, IDisposable
{
    private const ulong GridId = 1;
    private static readonly ulong[] Grids = [GridId];
    private static readonly BodySize Person = new(.3f, 1.75f), Small = new(.25f, .55f);
    internal static readonly BodySize Lying = new(.3f, .3f);
    private static readonly ActorOrigin PlayerOrigin = ActorOrigin.Named("player");
    private static readonly Verb Pull = new("pull", "Pulls it."), Draw = new("draw", "Draws a bucket of water, and drinks.") { Takes = Verb.AtIt },
        Take = new("take", "Takes it along."), Look = new("search", "Looks what is in it, or who has what."), Talk = new("talk", "Talks to them."), Kick = new("kick", "Kicks it."),
        Opens = new("open", "Opens it."), Shuts = new("shut", "Shuts it."), Knock = new("knock", "Knocks at it."), Break = new("break", "Goes at it until it gives way.") { Takes = Verb.AtIt };
    private static readonly Use ToOpen = new(Opens, "Open"), ToShut = new(Shuts, "Shut"), LookInside = new(Look, "Look inside"), Empty = new(Look, "Look inside (empty)");

    private readonly ClosedWays closed = new();
    private readonly Eating food = new();
    private readonly Locks locks;
    private readonly StreetTime time;
    private readonly WalkGrid grid;
    private readonly Wayfinder ways;
    private readonly Nearby about = new();
    private readonly Happenings happenings = new(kept: 60);
    private double played;

    /// <summary>The world's own time in seconds.</summary>
    internal double Played => played;
    private readonly List<Lot> claimed = [];
    private readonly List<CarryImpact> carryImpacts = [];
    private readonly List<ActorId> carryOffWitnesses = [];
    private Vector3 playerEye = StreetMap.PlayerStart + Vector3.UnitY * 1.65f;
    private Vector3 playerForward = -Vector3.UnitZ;
    private Vector3 playerFeet = StreetMap.PlayerStart;
    // Whether the use that is being done has told the player something itself.
    private bool said;
    private ulong step;

    /// <summary>Maximum mass in kilograms the player can lift in the street.</summary>
    internal const float MaxLiftKilograms = 25f;
    internal const string CrateLowerId = "crate-1", CrateUpperId = "crate-2", HeavyCrateId = "heavy-crate";

    internal Street(IEngineContext engine, SpatialSession session, PlayTime play, StreetSave? saved = null, bool night = false)
    {
        time = night ? StreetTime.Night : StreetTime.Day;
        Shut = new ShutDoors(closed);
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        grid = new WalkGrid(engine.Spatial, session, engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = GridId,
            CellSize = .25,
            Character = standard with { Shape = standard.Shape with { StandingHeight = Person.Height, Radius = Person.Radius } },
        }, Shut);
        grid.Derive(new Vector3(StreetMap.West, -1, StreetMap.North), new Vector3(StreetMap.East, night ? StreetMap.LoftFloor + 2 : 3, StreetMap.South));
        Ground = new WalkGround(new Barriers(engine.Spatial, session, Shut, audio: engine.Audio));
        ways = new Wayfinder(Ground, new WalkRules { KeepApart = new BodiesApart(about, new()), Footing = new Footing(Ground, [grid], new(6, 1), within: 1, againAfter: 600), Backoff = new(8, 64) });

        Store.Register(EngineComponentTypes.Transform);
        Tales = new StreetTales(this, time, saved?.Told);
        Journal = new Journal(new StreetTexts(Tales.Text), saved?.Journal);
        Things = new Things(Store, this, Warned.Add) { Floor = Ground, Makes = MakeLying };
        Ledger = new Ledger<Kept, Notes>(this);
        // Somebody lies dead outside the wall before anything has happened.
        if (saved is null && !night) Ledger.Restore(new(0, [new(Of("traveller"), Ledger.OriginOf(Of("traveller"))) { Fate = Fate.Dead }]));
        else if (saved is not null)
        {
            Ledger.Restore(saved.People);
            Things.Restore(saved.Things);
            happenings.Restore(saved.Happened, saved.Happenings);
            played = saved.Played;
        }
        ItemMarks marks = new();
        Whose = new Ownership(Things, Ledger, marks, new StreetOwners(Ledger, () => Hours!.HouseHours, who => who == Player && HasLent(Of("neighbour"))));
        Goods = new StreetGoods(Store, Whose, marks, Warned.Add, new Histories(Tales, saved?.Histories));
        Roster = new Roster(Store, Ledger, this, played);
        Contents = new Contents(Things, Ledger, Roster, Goods.Containers, Goods)
        {
            JoinsWithin = .6f,
            Ownership = Whose,
            ShutBy = (asking, by) => by == asking.Who ? null : $"The {NameOf(by)} has shut it.",
        };
        Minds = new Minds(Ledger, Roster, this);
        People people = new(Roster, Lying, NameOf);
        Uses = new Uses(Ledger, Roster, Ground.Barriers, this, Things, people) { Ownership = Whose, Play = play };
        if (!night)
        {
            Carrying = new Carrying(engine.Dynamics, Ground.Barriers, this, this, things: Things, roster: Roster);
            DayKnowledge = new Knowledge(new DayKnowingRules(this));
            DayUniforms = new Uniforms(DayKnowledge, new DayUniformRules()) { IdOf = NameOf };
            Taking = new TakingWitnesses(
                Roster,
                Ground.Barriers,
                DayUniforms,
                NameOf,
                OwnerSide,
                () => played,
                ownership: Whose,
                personOf: PersonByName,
                canWitness: (watcher, _) => watcher != Player && NameOf(watcher) != "fox",
                onWitnessed: OnStealWitnessed,
                tuning: new TakingTuning { SightRange = 12f });
            if (saved is not null)
            {
                if (saved.Witnesses is KnowledgeState savedWitnesses) DayKnowledge.Restore(savedWitnesses);
                Taking.RestoreCarriedOff(saved.CarriedOff);
                DiscoveryPolicy = saved.DiscoveryPolicy;
            }
        }
        Doorways = new Doorways(closed, Things, people, Ground.Barriers, StreetMap.Street);
        Hours = new StreetLocks(() => ShopKeeper, Of("neighbour"), () => time.At(played));
        locks = new Locks(Things, () => time.At(played), Hours) { Turns = (new(new("lock", "Locks it."), "Lock"), new(new("unlock", "Unlocks it."), "Unlock")) };

        Player = Ledger.Know(PlayerOrigin);
        if (!night) Mornings = new StreetMornings(this, time, saved?.Clearing);
        if (night) Night = new Night(this, time, played, saved?.Night);
        Roster.Send(Player, Whereabouts.At(Ledger.WhereaboutsOf(Player)?.Spot ?? (night ? new Spot(StreetMap.Street, StreetMap.AtHome, -MathF.PI / 2) : new Spot(StreetMap.Street, StreetMap.PlayerStart))));
        Roster.Belong(StreetMap.Street, night ? [Living("keeper", StreetMap.InLoft), Living("neighbour", StreetMap.AtChest), Living(Night.Guard, Watchman.Round[0].At), Living(Night.Dog, StreetMap.DogLies)]
            : [Living("keeper", StreetMap.Counter), Living("neighbour", StreetMap.AtWell), Living("fox", StreetMap.Den), Living("traveller", StreetMap.Lies), Living(Night.Guard, StreetMap.WatchPost, StreetMap.WatchYaw)]);
        // At night it matters where he was on his round, and whether she was at her window.
        if (night) foreach (string who in (ReadOnlySpan<string>)[Night.Guard, Night.Keeper]) Ledger.Note(Of(who), (Ledger.NotesOf(Of(who)) ?? Nothing) with { Stays = true });
        Roster.Step(played);
        Gathers = new Gathers(Uses, Player, (thing, refusal) => Tell("said", NameOf(Player), $"You leave the {thing} where they are: {refusal.Why}"));
        if (saved is not null)
        {
            Gathers.Restore(saved.Left);
            Uses.Owe(Player, saved.Owed);
        }
        Furnish();
        if (saved?.Carrying is CarryState savedCarry && Carrying is not null) Carrying.Restore(savedCarry);

        static Placing Living(string who, Vector3 at, float yaw = 0) => new(ActorOrigin.Seeded(StreetMap.Street, who), new Spot(StreetMap.Street, at, yaw));
    }

    /// <summary>Puts everything there is to use in its place, made of its parts. What the save has of it is so again.</summary>
    private void Furnish()
    {
        Way("gate", StreetMap.Gate, new Openable(Doorways, new(Opens, "Shut fast"), new Use(Shuts, "Up"))
        {
            Takes = 1, NoHand = "Only the lever inside the wall moves it.", WhenOpen = StreetMap.Gate.Shape().Moved(StreetMap.Raised),
        });
        Put("lever", StreetMap.Lever, thing => thing.Give(new Switch(new(Pull, "Raise the gate") { Carries = 16 }, new(Pull, "Lower the gate") { Carries = 16 }, Raise)));
        Way("postern", StreetMap.Postern.Box, new Openable(Doorways, ToOpen with { Carries = 6 }) { Takes = .8f, WhenOpen = StreetMap.Postern.WhenOpen },
            door => door.Give(new OpensFrom(Vector3.UnitZ, "It doesn't open from out here.")));
        Way("inn-door", StreetMap.InnDoor.Box, Door(StreetMap.InnDoor));
        Way(StreetLocks.House, StreetMap.HouseDoor.Box, Door(StreetMap.HouseDoor), door => Locked(door, StreetLocks.House)
            .Give(new Bar(Vector3.UnitX, new(new("bar", "Puts the bar across it."), "Bar it"), new(new("unbar", "Takes the bar off."), "Take the bar off"), "It is barred.")));
        Way(StreetLocks.Shop, StreetMap.ShopDoor.Box, Door(StreetMap.ShopDoor), door => Locked(door, StreetLocks.Shop));
        // The shutter is as good as a door of the shop, and has the same lock.
        Way("shutter", StreetMap.Shutter, new Openable(Doorways, ToOpen with { Carries = 10 }, ToShut with { Carries = 10 }) { Takes = 1.5f, Begins = Night is null, WhenOpen = StreetMap.RolledUpShape },
            shutter =>
            {
                // Tonight she has forgotten to lock it.
                if (Night is null) shutter.Give(locks.Of(StreetLocks.Shop));
                shutter.Give(new Belongs(Whose, StreetOwners.Shop));
            });
        Put("board", StreetMap.Board, thing => thing.Give(new NoticeBoard(Say, ReadsNotice, StreetTexts.Gate, StreetTexts.Bag)), Vector3.UnitZ);
        Put("book", StreetMap.Book, thing => thing.Give(new OneUse(new(NoticeBoard.Reads, "Read the book"), ReadsBook)));
        Put("chest", StreetMap.Chest, thing => thing.Give(Holding((StreetGoods.Bread, 2), (Wares.Apple, 6), (Wares.Coin, 8))).Give(Lid()).Give(new Writing("Painted on the lid is \"Mine. Hands off.\"", Player)));
        Put("barrel", StreetMap.Barrel, thing => thing.Give(Selling((Wares.Apple, 20))).Give(Lid()).Give(new OneUse(new(Kick, "Kick it") { Carries = 14 }, _ => null)).Give(new Belongs(Whose, StreetOwners.Shop)));
        Put("well", StreetMap.Well, thing => thing.Give(new OneUse(new(Draw, "Draw water") { Takes = 2, Carries = 10 }, _ => null)).Give(new WellAsked(this)));
        Put("bed", StreetMap.Bed, thing => thing.Give(new Bed(() => Things.TryGet("hatch", out Actor? hatch) && hatch.Has<Hidden>(), by =>
        {
            Things.Find("hatch");
            Say(by, "Behind the bed there is a hatch in the wall.");
        }, Player, Mornings is null ? null : Mornings.Sleep)));
        Put(StreetTales.Box, StreetMap.InnBox, thing => thing.Give(Holding()).Give(Lid()).Give(new Writing("Painted on the lid is \"Found in the street. What nobody has come for by morning is taken away.\"", Player)));
        // How much is behind it depends on when somebody looks, and then it stays as it is. Whoever hid it has long forgotten.
        Put("hatch", StreetMap.Hatch, thing => thing.Give(new HoldsThings(Contents)
        {
            Look = LookInside, LookEmpty = Empty, Layout = new PackLayout(StreetGoods.InARow, StreetGoods.ContainerPlaces),
            Fills = filling => Goods.Put(filling.Edit, filling.Container, Wares.Coin, 20 + (ulong)filling.Now % 10),
        }).Give(Lid()).Give(new Hidden()).Give(new Belongs(Whose, Owner.Nobody)), Vector3.UnitX);
        Put("shelf", StreetMap.Shelf, thing => thing.Give(new Trades(this)).Give(Selling((StreetGoods.Bread, Loaves), (Wares.Apple, 8))));
        Put("bag", StreetMap.Bag, thing =>
        {
            ABag(thing, (StreetGoods.Bread, 1));
            thing.Give(new Belongs(Whose, Owner.Of(Of("keeper"))));
        });
        Put("ring", StreetMap.Ring, thing => Alone(thing, "Take the ring", StreetGoods.Ring, follows: StreetTales.Ring));
        // The key lies on the well, and is the neighbour's all the same.
        Put("key", StreetMap.Key, thing => Alone(thing, "Take the key", StreetGoods.HouseKey, follows: StreetTales.Key).Give(new Belongs(Whose, StreetOwners.House)));
        Put("coins", StreetMap.Coins, thing => Alone(thing, "Pick up the coins", Wares.Coin, 3).Give(new Belongs(Whose, Owner.Of(Of("traveller")))).Add(new ComesByItself(Take.Name)));

        if (Carrying is not null)
        {
            Put(CrateLowerId, StreetMap.CrateLower, thing => thing.Give(new Loose()).Give(new Carryable(Carrying, HandOf)).Give(new Belongs(Whose, StreetOwners.Inn)));
            Put(CrateUpperId, StreetMap.CrateUpper, thing => thing.Give(new Loose()).Give(new Carryable(Carrying, HandOf)).Give(Holding((Wares.Apple, 2))).Give(new Belongs(Whose, StreetOwners.Inn)));
            Put(HeavyCrateId, StreetMap.HeavyCrate, thing => thing.Give(new Loose(TooHeavy: true)).Give(new Carryable(Carrying, HandOf)).Give(new Belongs(Whose, StreetOwners.Town)));
            // Market stall with a stack of 14 bread and an unattended bread basket on top, both belonging to the shop.
            Put("stall", StreetMap.Stall, thing => thing.Give(Holding((StreetGoods.Bread, 14))).Give(new Belongs(Whose, StreetOwners.Shop)));
            Put("basket", StreetMap.Loaf, thing => Alone(thing, "Take the bread basket", StreetGoods.Bread).Give(new Belongs(Whose, StreetOwners.Shop)));
        }

        if (Night is Night tonight)
        {
            // The Engine works out the street's air while the scene begins, and has it when somebody first makes a noise.
            Ground.Barriers.Readies(StreetMap.Counter + Vector3.UnitY);
            Put("straw", StreetMap.Straw, thing => thing.Give(new OneUse(new(new("sleep", "Sleeps on it until just before the shop opens."), "Sleep until morning"), _ => tonight.Sleep())));
            foreach ((string id, Box box) in ((string, Box)[])[("wall", StreetMap.Wall), ("wall-end", StreetMap.WallEnd), ("crates", StreetMap.Crates)]) Put(id, box, static _ => { });
        }

        void Put(string id, Box box, Action<Actor> make, Vector3 facing = default) => Things.Add(id, new Spot(StreetMap.Street, box.Centre), box.Shape(facing), make);
        void Way(string id, Box box, Openable opens, Action<Actor>? make = null) => Put(id, box, thing =>
        {
            thing.Give(opens).Give(new ClosesWay(Doorways)).Give(new Called(Kind: ThingKind.Place));
            make?.Invoke(thing);
        });
        Openable Lid() => new(Doorways, ToOpen, ToShut);
        // Something that lies there by itself, and has gone once it is taken.
        // From then on it is written down what becomes of it, for one that is followed.
        Actor Alone(Actor thing, string words, ItemDefinition item, ulong count = 1, string? follows = null) => thing.Give(new Loose()).Give(new HoldsThings(Contents)
        {
            Whole = new(Take, words), GoesWhenEmpty = true, TakesIn = false, Fills = filling =>
            {
                Goods.Put(filling.Edit, filling.Container, item, count);
                if (follows is not null) filling.Edit.Follow(filling.Container, filling.Edit.Inventory.View(filling.Container.Owner).UniqueItems[0].Entity, follows, new(StreetTales.LayThere));
            },
        });
        HoldsThings Holding(params (ItemDefinition Item, ulong Count)[] first) => new(Contents) { Look = LookInside, LookEmpty = Empty, Layout = new PackLayout(StreetGoods.InARow, StreetGoods.ContainerPlaces), Fills = first.Length == 0 ? null : filling => Fill(filling, first) };
        // What the shop sells is the shop's, whoever stands there, and every morning there is as much of it again. What somebody
        // else has put there, or sold to it, stays.
        HoldsThings Selling(params (ItemDefinition Item, ulong Count)[] goods) => new(Contents)
        {
            Look = LookInside, LookEmpty = Empty, Layout = new PackLayout(StreetGoods.InARow, StreetGoods.ContainerPlaces), FillsAgain = last => time.Morning(last) < time.Morning(played),
            Fills = filling => Fill(filling, [.. goods.Select(one => (one.Item, one.Count - Math.Min(one.Count, Goods.Unmarked(filling.Container, one.Item))))]),
        };
        Openable Door(Leaf leaf) => new(Doorways, ToOpen with { Carries = 6 }, ToShut with { Carries = 6 }) { Takes = .8f, WhenOpen = leaf.WhenOpen };
        // Its lock, a knock for whoever is inside, and three good blows.
        Actor Locked(Actor door, string its) => door.Give(locks.Of(its))
            .Give(new OneUse(new(Knock, "Knock") { Carries = 18 }, by => Said(by, Answer(its))) { When = () => door.Get<Openable>().Shut })
            .Give(new Breaks(Things, new(Break, "Break it down") { Takes = 1, Carries = 30 }, _ => .34f));
    }

    private void Fill(in Filling filling, params (ItemDefinition Item, ulong Count)[] with)
    {
        foreach ((ItemDefinition item, ulong count) in with) if (count > 0) Goods.Put(filling.Edit, filling.Container, item, count);
    }

    /// <summary>Makes a bag of a thing. It is there as long as there is something in it.</summary>
    private void ABag(Actor thing, params (ItemDefinition Item, ulong Count)[] first) => thing.Give(new Loose()).Give(new HoldsThings(Contents)
    {
        Whole = new(Take, "Take the bag"), Look = LookInside, GoesWhenEmpty = true, Fills = first.Length == 0 ? null : filling => Fill(filling, first),
    });

    /// <summary>What somebody has put down is a bag, whatever it is.</summary>
    private Shape MakeLying(string kind, Actor thing)
    {
        ABag(thing);
        thing.Give(new Called(Sort: StreetGoods.Bag));
        return new Box(default, StreetMap.Bag.Size, default).Shape();
    }

    /// <summary>What comes back from behind a door that somebody knocks at.</summary>
    private string Answer(string door)
    {
        string who = door == StreetLocks.Shop ? "keeper" : "neighbour";
        bool home = StreetMap.Rooms.First(room => room.Door == door).Has(Roster.StandingOf(Of(who)).Feet);
        return !home ? "Nobody answers." : (door == StreetLocks.Shop ? Hours.ShopHours : Hours.HouseHours) ? $"The {who} calls: \"Come in!\"" : $"The {who} calls: \"Come back in the morning!\"";
    }

    /// <summary>Moves the gate, which comes down on nobody.</summary>
    internal void Raise(bool up)
    {
        if (up) Gate.Open();
        else Gate.Close();
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<Kept, Notes> Ledger { get; }
    internal Roster Roster { get; }
    internal Minds Minds { get; }
    internal Things Things { get; }
    internal Uses Uses { get; }
    internal Carrying? Carrying { get; }
    internal Knowledge? DayKnowledge { get; }
    internal Uniforms? DayUniforms { get; }
    internal TakingWitnesses? Taking { get; }
    internal DiscoveryPolicy DiscoveryPolicy { get; set; } = DiscoveryPolicy.Witnessed;
    internal Func<Spot, Spot, bool> IsCarriedOff { get; set; } = DefaultCarriedOff;
    internal IReadOnlyList<CarryImpact> CarryImpacts => carryImpacts;
    internal string? CarriedByPlayer => Carrying?.CarriedBy(Player);
    internal bool IsCarryingPlayer => CarriedByPlayer is not null;
    internal Doorways Doorways { get; }
    internal StreetLocks Hours { get; }
    internal StreetGoods Goods { get; }
    internal Contents Contents { get; }

    /// <summary>What has become of the ring and of the key, in words.</summary>
    internal StreetTales Tales { get; }

    /// <summary>Who clears up in the morning, by day. At night nobody does.</summary>
    internal StreetMornings? Mornings { get; }

    /// <summary>Whether the player sleeps, and the hours go by at once.</summary>
    internal bool Asleep => Night?.Sleeps ?? Mornings!.Asleep;

    /// <summary>What there is to the night, when it is that which the player has to get past.</summary>
    internal Night? Night { get; }

    /// <summary>Whose everything here is.</summary>
    internal Ownership Whose { get; }
    internal HoldsThings Shelf => Contents.TryGet("shelf", out HoldsThings? its) ? its : throw new InvalidOperationException("There is no shelf.");
    internal Gathers Gathers { get; }

    /// <summary>What the player has open. Whoever makes it for them says so here, and then it hears of everything they use.</summary>
    internal Search? Search { get; set; }

    /// <summary>The player's hotbar, once there is one. Their pack asks it what they have laid ready.</summary>
    internal Hotbar? Hotbar { get; set; }

    /// <summary>Whoever looks after the shop: the keeper, and once the keeper is gone the cousin, who sells the same goods.</summary>
    internal ActorId ShopKeeper => Ledger.FateOf(Of("keeper")) == Fate.Alive && Ledger.WhereaboutsOf(Of("keeper")) is not { Kind: WhereKind.Nowhere } ? Of("keeper") : Of("cousin");
    internal Openable Gate => Opening("gate");
    internal ShutDoors Shut { get; }
    internal WalkGround Ground { get; }
    internal WalkGrid Grid => grid;
    internal ActorId Player { get; }

    /// <summary>What went wrong with a thing or a part, for whoever works on the street. The player isn't told.</summary>
    internal List<string> Warned { get; } = [];

    internal long Happened => happenings.Count;
    internal void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);

    /// <summary>What came last of anything somebody did, and what came last to the player, by their own doing or in words.</summary>
    internal string Outcome => happenings.Last.LastOrDefault(one => one.What != StreetWords.Noticed) is Happening last ? StreetWords.Say(last) : "";
    internal string ForThePlayer => happenings.Last.LastOrDefault(one => one.What == "said" || one.By == NameOf(Player)) is Happening last
        ? string.Join(' ', happenings.Last.Where(one => one == last || one.Number > last.Number && one.What == StreetWords.Noticed && one.Who == NameOf(Player)).Select(StreetWords.Say)) : "";

    /// <summary>What somebody said last, or what the player was told.</summary>
    internal string LastSaid => happenings.Last.LastOrDefault(one => one.What == "said") is Happening last ? StreetWords.Say(last) : "";

    /// <summary>One of the things here that open and shut.</summary>
    internal Openable Opening(string thing) => Things.TryGet(thing, out Actor? its) ? its.Get<Openable>() : throw new InvalidOperationException($"There is no {thing}.");

    /// <summary>What a door near the player waits for, in a sentence of its own, or "" when none does.</summary>
    internal string Waiting
    {
        get
        {
            foreach (string door in (ReadOnlySpan<string>)["gate", "shutter", StreetLocks.Shop, StreetLocks.House, "inn-door"])
                if (Opening(door).Waits && Things.TryGet(door, out Usable its) && Vector3.Distance(its.Placed.At, Roster.StandingOf(Player).Feet) < 5) return $" The {door} waits: somebody is in the way.";
            return "";
        }
    }

    /// <summary>To shut a door that somebody has left open. One that is broken in stays as it is.</summary>
    private Errand LeftOpen(string door, Vector3 from) => new(from, 0, door, "shut") { Unless = () => Opening(door).State is Opened.Shut or Opened.ForGood };

    internal ActorId Of(string who) => Known(Ledger, who);
    internal static ActorId Known(Ledger ledger, string who) => ledger.Know(who == "player" ? PlayerOrigin : ActorOrigin.Seeded(StreetMap.Street, who));
    /// <summary>What a developer can have drawn over the street.</summary>
    internal IEnumerable<IOverlay> Overlays(IEngineContext engine) =>
    [
        new PeopleOverlay(Roster, NameOf), new BodiesOverlay(Roster), new ThingsOverlay(Uses, () => Player),
        new DoorsOverlay(closed, () => grid), new GridOverlay(() => grid, Ground.Barriers), new WaysOverlay(() => [(ways, grid)], engine.Spatial, who => NameOf(new ActorId(who))),
        .. Night is null ? Array.Empty<IOverlay>() : [new NoticingOverlay(Night.Notices)],
    ];

    /// <summary>Who answers a developer who asks about anybody of the street.</summary>
    internal Inspector Inspector => field ??= new(Roster, Ledger, NameOf, at => StreetWords.Time(time.At(at) % 24), () => Player,
        [Minds, new Explains(of => of.Add(RustyWorlds.Developing.About.Is, $"carrying {Carries(of.Who)}")),
            .. Night is null ? (IExplains[])[new WhatTheyKnow(DayKnowledge!, NameOf), DayUniforms!] : [new WhatTheySense(Night.Notices, NameOf, Night.Player), new WhatTheyKnow(Night.Knows, NameOf)]]);

    internal string NameOf(ActorId who) => Ledger.OriginOf(who).Name;
    internal bool HasBread(ActorId who) => Roster.TryGet(who, out Actor? actor) && Provisions.Has(actor, StreetGoods.Bread);

    /// <summary>What somebody here carries, in words, such as "2 bread, 5 coin".</summary>
    internal string Carries(ActorId who) => Roster.TryGet(who, out Actor? actor) && Contents.PackOf(actor) is HoldsThings pack ? StreetGoods.Say(pack.Lots.Select(lot => (lot.Item, lot.Count))) : "nothing";

    /// <summary>One line of what the player sees or carries, such as "apple 5 (the shop's)".</summary>
    internal string Say(in Lot lot) => Whose.Says(Player, $"{lot.Item.Value}{(lot.Unique is null ? $" {lot.Count}" : "")}", lot);

    /// <summary>The same without its name: whose it is when it isn't theirs, and what all of it weighs and is worth.</summary>
    internal string About(in Lot lot)
    {
        ulong weighs = Goods.Weighs(lot.Item) * lot.Count, worth = StreetGoods.Worth(lot.Item) * lot.Count;
        return string.Join(", ", new[] { Whose.Says(Player, "", lot).Trim(' ', '(', ')'), weighs == 0 ? "" : $"weighs {weighs}", IsSold(lot) ? $"costs {Trades.ForGoods * lot.Count}" : worth == 0 ? "" : $"worth {worth}" }.Where(said => said.Length > 0));
    }

    /// <summary>Whether it is the shop's and lies on the shelf to be bought.</summary>
    private bool IsSold(in Lot lot) => Shelf is { IsEmpty: not null } shelf && lot.In == shelf.Container.Owner && Whose.Of(lot) == StreetOwners.Shop;

    /// <summary>How full the player's pack is.</summary>
    internal string HowFull => Roster.TryGet(Player, out Actor? player) && Contents.PackOf(player) is HoldsThings pack
        ? $"{pack.Lots.Count} of {StreetGoods.Places} places, weighs {pack.Lots.Aggregate(0ul, (sum, lot) => sum + Goods.Weighs(lot.Item) * lot.Count)} of {StreetGoods.Carries}" : "";

    internal StreetSave Save() => new(Ledger.Read(), Things.Read(), played, happenings.Count, [.. happenings.Last], Gathers.Read(), Uses.Owed(Player)) 
    {
        Journal = Journal.Save(), Night = Night?.Save(played), Clearing = Mornings?.Save(),
        Histories = Goods.Containers.Histories!.Read() is { Count: > 0 } followed ? followed : null, Told = Tales.Told.Count > 0 ? [.. Tales.Told] : null,
        Carrying = Carrying?.Read(),
        Witnesses = DayKnowledge?.Read(played) is { Holders.Count: > 0 } keptWitnesses ? keptWitnesses : null,
        CarriedOff = Taking?.ReadCarriedOff() is { Count: > 0 } keptCarriedOff ? keptCarriedOff : null,
        DiscoveryPolicy = DiscoveryPolicy,
    };

    /// <summary>The player crouches or stands up, and others see and strike them as tall as they are. Upright they are as tall as anyone here.</summary>
    internal void Reshape(BodySize player) => Roster.Reshape(Player, new Body(player.Height < Person.Height ? player : Person));

    /// <summary>What the player has read and written.</summary>
    internal Journal Journal { get; }

    /// <summary>Shows the player a text. False when they play in words, and have to be told what stands there.</summary>
    internal Func<string, bool> Shows { get; set; } = _ => false;

    /// <summary>What the player reads goes into their journal. Of anybody else only those who stand near hear it.</summary>
    private void ReadsNotice(ActorId who, Text notice)
    {
        if (who != Player) return;
        Journal.Reads(notice.Id, 0);
        Shows(notice.Id);
    }

    private string? ReadsBook(Asking asking)
    {
        if (asking.Who != Player) return null;
        Journal.Reads(StreetTexts.Tides.Id, Journal.SpotIn(StreetTexts.Tides.Id));
        Say(asking, Shows(StreetTexts.Tides.Id) ? $"You read \"{StreetTexts.Tides.Title}\"." : $"It is \"{StreetTexts.Tides.Title}\", and in your journal from now on: 'journal {StreetTexts.Tides.Id}' reads it, and 'journal {StreetTexts.Tides.Id} next' the next page.");
        return null;
    }

    /// <summary>What there is of the moment and is in no save: where everyone stands, what they are at, and what they mean to do next.</summary>
    internal IEnumerable<string> Now()
    {
        foreach (ActorId who in Roster.Here)
        {
            Standing standing = Roster.StandingOf(who);
            string mind = Roster.TryGet(who, out Actor? actor) && actor.TryGet(out IMind? its) ? $"{its}" : "";
            yield return $"{NameOf(who)} {standing.Feet} {standing.Yaw:R} {(Uses.TryGetUnderway(who, out Underway at) ? $"{at.Named.Thing} {at.Named.Verb.Name} {at.Into:R}" : "")} {mind}";
        }
    }

    internal void UpdatePlayerGaze(Vector3 eye, Vector3 forward, Vector3 feet) => (playerEye, playerForward, playerFeet) = (eye, forward, feet);

    internal CarryHand HandOf(ActorId who)
    {
        if (who == Player) return new CarryHand(Player, playerEye, playerForward, playerFeet, Facing.Yaw(playerForward), Ledger.FateOf(Player) == Fate.Alive);
        Standing s = Roster.StandingOf(who);
        return new CarryHand(who, s.Feet + Vector3.UnitY * (s.Body.Height * .9f), Facing.Forward(s.Yaw), s.Feet, s.Yaw, s.Fate == Fate.Alive);
    }

    internal void Step(float seconds, Vector3 playerFeet, float playerYaw)
    {
        step++;
        played += seconds;
        this.playerFeet = playerFeet;
        Roster.Walk(Player, playerFeet, playerYaw);
        Roster.Step(played);
        Doorways.Step(seconds);
        Things.Step(seconds);
        Carrying?.Step(seconds, HandOf(Player), Shut.Revision);
        grid.Update();
        Minds.Step(seconds);
        Uses.Step(seconds);
        Gathers.Step();
        Contents.Step();
        Mornings?.Step();
        Night?.Step(seconds, played, playerFeet);
        foreach (string who in (ReadOnlySpan<string>)["neighbour", "keeper", "cousin"]) Knows(who);
        // Somebody of the family takes over the shop when its keeper is gone.
        if (ShopKeeper == Of("cousin") && Ledger.WhereaboutsOf(ShopKeeper) is null) Roster.Send(ShopKeeper, Whereabouts.At(new Spot(StreetMap.Street, StreetMap.AtBed)));
    }

    /// <summary>Whether somebody has said that the player may borrow what is theirs, and their saying so.</summary>
    internal bool HasLent(ActorId who) => Ledger.NotesOf(who) is { Lends: true };
    internal string? Lend(in Asking asking, ActorId who)
    {
        Ledger.Note(who, (Ledger.NotesOf(who) ?? Nothing) with { Lends = true });
        return Said(asking, "\"It lies on the well. Take it, and bring it back.\"");
    }

    /// <summary>
    /// Somebody knows a thing like no other when they see that the player has it, if it is theirs and nobody gave it to them. They
    /// say so once, until they have it back. An apple is like any other.
    /// </summary>
    private void Knows(string name)
    {
        ActorId who = Of(name);
        if (Ledger.FateOf(who) != Fate.Alive || !Roster.TryGet(who, out _) || !Roster.TryGet(Player, out Actor? player) || Contents.PackOf(player) is not HoldsThings pack) return;
        Whose.Claimed(who, pack, claimed);
        for (int i = claimed.Count - 1; i >= 0; i--) if (claimed[i].Unique is null || Whose.MarkOf(claimed[i]).With is not (Leave.No or Leave.Found)) claimed.RemoveAt(i);
        Notes notes = Ledger.NotesOf(who) ?? Nothing;
        if (claimed.Count > 0 == notes.Knows || claimed.Count > 0 && !(Night is null ? Sees(who, Player, 6) : Night.HasSeen(name, NameOf(Player)))) return;
        Ledger.Note(who, Plain(notes with { Knows = claimed.Count > 0 }));
        if (claimed.Count > 0) Tell("said", name, $"The {name} looks at you and says: \"That {claimed[0].Item.Value} is not yours. Give it back.\"");
    }

    private static readonly Notes Nothing = new();
    private static Notes? Plain(Notes notes) => notes == Nothing ? null : notes;

    /// <summary>Whether somebody looks on: up, no further off than this, and with no wall and no shut door in between.</summary>
    private bool Sees(ActorId who, ActorId whom, float within)
    {
        Standing one = Roster.StandingOf(who), other = Roster.StandingOf(whom);
        return one.Fate == Fate.Alive && Vector3.Distance(one.Feet, other.Feet) <= within && !Ground.Barriers.Stops(Reaching.Look, Eyes(one), Eyes(other));

        static Vector3 Eyes(in Standing standing) => standing.Feet + Vector3.UnitY * (standing.Body.Height * .9f);
    }

    /// <summary>Whether something that lies there would go before the player's eyes.</summary>
    internal bool PlayerSees(Vector3 at)
    {
        Standing you = Roster.StandingOf(Player);
        return Vector3.Distance(you.Feet, at) <= 15 && !Ground.Barriers.Stops(Reaching.Look, you.Feet + Vector3.UnitY * (you.Body.Height * .9f), at + Vector3.UnitY * .2f);
    }

    /// <summary>The player asks the well, and has it in their journal from then on.</summary>
    internal string? AsksWell(in Asking asking, string about) => Said(asking, Tales.Tell(about));

    /// <summary>How much room somebody takes, here or away.</summary>
    internal static BodySize BodyOf(ActorOrigin origin) => IsAnimal(origin) ? Small : Person;
    private static bool IsAnimal(ActorOrigin origin) => origin.Name is "fox" or Night.Dog;

    /// <summary>How many loaves lie on the shelf when none is missing, and whether they all do.</summary>
    private const int Loaves = 5;
    internal bool ShelfIsFull => Shelf.Lots.Where(lot => lot.Item == StreetGoods.Bread.Id).Sum(lot => (long)lot.Count) >= Loaves;

    /// <summary>What the player has of somebody else's goes back to where it lay: the watchman has found it on them.</summary>
    internal string? GivesBack()
    {
        if (!Roster.TryGet(Player, out Actor? player) || Contents.PackOf(player) is not HoldsThings pack) return null;
        Whose.Claimed(Of("keeper"), pack, claimed);
        List<(ItemDefinitionId, ulong)> back = [];
        foreach (Lot lot in claimed.ToArray()) if (Contents.Give(pack, Shelf, new(lot)) is Handover given) back.AddRange(given.Went.Select(one => (one.Item, one.Count)));
        return back.Count == 0 ? null : StreetGoods.Say(back);
    }

    /// <summary>Something that happens in the night which nobody has done to anything: a bark, a cry.</summary>
    internal Happening Happens(string what, string by, string sound, float carries, Vector3 where, string? says = null)
    {
        happenings.Add(new Happening(0, played, what) { By = by, Sound = sound, Carries = carries, Where = where, Why = says });
        return happenings.Last[^1];
    }

    // Making people.

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Kept? kept, Notes? notes)
    {
        actor.Add(new Being(origin.Name, Hands: !IsAnimal(origin)));
        actor.Add(new Body(BodyOf(origin)));
        if (!IsAnimal(origin))
        {
            HoldsThings pack = new(Contents, Goods.Open(actor.Entity, who, kept?.Pack ?? InPack(origin), who == Player ? StreetGoods.Places : 0, who == Player ? place => Hotbar?.AsksFor(place) == true : null, who == Player ? place => Hotbar?.IsTaken(place) == true : null), who)
            {
                Look = new(Look, "Search"), LookEmpty = new(Look, "Search (nothing left)"), Layout = who == Player ? new PackLayout(StreetGoods.InARow) { SortsFrom = 4 } : null,
            };
            actor.Give(pack).Give(new PackUses(Contents, food)).Give(new Provisions(Contents));
            pack.Layout?.Restore(pack, kept?.Laid);
        }
        if (origin == PlayerOrigin) actor.Give(new Lockpicks(kept?.Learned ?? 0));
        switch (origin.Name)
        {
            case "keeper" or "cousin":
                // They open the shop in the morning, and at night they lock it and go to the inn to sleep.
                Room shop = StreetMap.Rooms[0];
                Rounds rounds = new(new Comings(Things), () => Hours.ShopHours ? 0 : 1,
                    new Duty([new(shop.Out, 0, "shop-door", "unlock") { Unless = () => !locks.Of(StreetLocks.Shop).Locked }, new(StreetMap.Counter, 20, "shutter", "open") { Unless = () => !Opening("shutter").Shut }],
                        [new(StreetMap.AtBarrel, 2, "barrel", "open"), new(StreetMap.AtBarrel, 1, "barrel", "shut"), new(StreetMap.AtBoard, 1, "board", "read"), new(StreetMap.Counter, 30)]),
                    new Duty([new(StreetMap.Counter, 1, "shutter", "shut") { Unless = () => Opening("shutter").Shut }, LeftOpen("shop-door", shop.Out), new(shop.Out, 0, "shop-door", "lock") { Unless = () => locks.Of(StreetLocks.Shop).Locked }, new(StreetMap.AtBed, 0, "bed", "lie")], []));
                actor.Add<IMind>(Night is null ? rounds : new Sleeper(Night, rounds));
                actor.Give(new OneUse(new(Talk, $"Talk to the {origin.Name}"), by => Said(by, IsGiven(by, who) || HasBread(by.Who) ? "\"That's my bread, but keep it. The fox gets it otherwise.\"" : "\"I left my bag in the street. Mind the fox, if you raise the gate.\"")))
                    .Give(new Trades(this, who)).Give(new TakesBack(this, who));
                break;
            case "neighbour":
                // At night they are at home behind a barred door, whoever left it open.
                actor.Add<IMind>(new Rounds(new Comings(Things), () => Hours.HouseHours ? 0 : 1,
                    new Duty([], [new(StreetMap.AtWell, 2, "well", "draw"), new(StreetMap.AtCounter, 3, "keeper", "talk"),
                        // What is theirs they know on the shop's shelf too.
                        new(StreetMap.AtCounter, 1, "shelf", "take") { Item = StreetGoods.Ring.Id.Value, Unless = () => Opening("shutter").Shut || !OwnOn("shelf", who, StreetGoods.Ring) },
                        new(StreetMap.AtChest, 1, "chest", "open"), new(StreetMap.AtChest, 1, "chest", "take") { Item = Wares.Apple.Id.Value }, new(StreetMap.AtChest, 2, "chest", "shut")]),
                    new Duty([LeftOpen(StreetLocks.House, StreetMap.Rooms[1].In), new(StreetMap.Rooms[1].In, 1, StreetLocks.House, "bar"), new(StreetMap.AtChest, 0)], [])));
                actor.Give(new OneUse(new(Talk, "Talk to the neighbour"), by => Said(by, "\"Somebody at the inn hid something behind the bed.\"")))
                    .Give(new Lends(this, who))
                    .Give(new TakesBack(this, who));
                break;
            case Night.Guard:
                if (Night is not null) actor.Add<IMind>(new Watchman(Night));
                else actor.Give(new OneUse(new(Talk, "Talk to the watchman"), by => Said(by, WatchmanSays())));
                break;
            case Night.Dog:
                actor.Add<IMind>(new Watchdog(Night!));
                break;
            case "fox":
                actor.Give(new Hunger(Contents) { Fed = kept?.Fed == true });
                actor.Add<IMind>(new Scavenger(StreetMap.Den, FoodInReach));
                break;
        }
    }

    public Kept? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        HoldsThings? its = Contents.PackOf(actor);
        string? pack = its is null ? null : Goods.Write(its.Container);
        Kept now = new(pack == InPack(origin) ? null : pack, actor.TryGet(out Hunger? hunger) && hunger.Fed, actor.TryGet(out Lockpicks? picks) ? picks.Learned : 0, its?.Layout?.Write(its));
        return now == new Kept() ? null : now;
    }

    public void Unmake(ActorId who, Actor actor)
    {
        if (Contents.PackOf(actor) is HoldsThings pack) Goods.Close(pack.Container);
    }

    /// <summary>What somebody carries to begin with, as a save would have it.</summary>
    private static string InPack(ActorOrigin who) => who.Name switch { "keeper" => "a,coin,20,", "cousin" => "a,coin,2,", "neighbour" => "a,coin,5,", "traveller" => "a,coin,14,;*,ring,1,", _ => "" };

    /// <summary>The bread out of the bag is the keeper's until they say that it may be kept.</summary>
    private bool IsGiven(Asking by, ActorId who)
    {
        if (Contents.PackOf(by.By) is not HoldsThings pack) return false;
        Whose.Claimed(who, pack, claimed);
        bool any = false;
        foreach (Lot lot in claimed) if (lot.Item == StreetGoods.Bread.Id && Whose.MarkOf(lot).With == Leave.Found) any |= Contents.Becomes(lot, Mark.None);
        return any;
    }

    /// <summary>Whether they can see something of their own in a thing, and which lot that is. None of it is a lot too: one that isn't there.</summary>
    private bool OwnOn(string thing, ActorId who, ItemDefinition item) => Contents.TryGet(thing, out HoldsThings? its) && its.IsEmpty == false && Own(thing, who, item.Id.Value) != default;
    private Lot Own(string thing, ActorId who, string item) => Contents.TryGet(thing, out HoldsThings? its) ? its.Lots.FirstOrDefault(lot => lot.Item.Value == item && Whose.IsTheirs(who, Whose.Now(Whose.Of(lot)))) : default;

    /// <summary>What the fox is after: bread that lies about, or else what the player carries of it, once there is a way through the wall. Nothing when it has eaten.</summary>
    private (Vector3, string?)? FoodInReach() =>
        Gate.Shut && Opening("postern").Shut || Roster.TryGet(Of("fox"), out Actor? fox) && fox.Get<Hunger>().Fed ? null
        : Lies(StreetGoods.Bag) ?? Things.Lying.Select(Lies).FirstOrDefault(found => found is not null) ?? (HasBread(Player) ? (Roster.StandingOf(Player).Feet, null) : null);

    private (Vector3, string?)? Lies(string thing) => Things.TryGet(thing, out Usable it) && Hunger.Smells(it.Actor) ? (it.Placed.At with { Y = 0 }, thing) : null;

    public RustyWorlds.Actors.Ground GroundAt(in Spot spot) => RustyWorlds.Actors.Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    // Minds.

    /// <summary>Nobody here goes by whom they see.</summary>
    public void Sense(ActorId who, Actor actor, List<Seen> others) { }

    public void Carry(ActorId who, Actor actor, in Wish wish, float seconds)
    {
        if (wish is { Do: string verb, With: string thing }) Uses.Begin(who, thing, verb, actor.TryGet(out IMind? mind) && (mind as Rounds ?? (mind as Sleeper)?.Day) is { Item: string item } ? new Portion(Own(thing, who, item), 1) : null);
        Walker walker = Roster.WalkerOf(who);
        Vector3 feet = walker.Feet;
        float yaw = wish.Look is Vector3 look ? Facing.Yaw(look) : Roster.StandingOf(who).Yaw;
        if (wish.Way == Way.To && !Uses.Busy(who))
        {
            Roster.Near(StreetMap.Street, feet, 3, about);
            WalkStep next = ways.Step(walker, new WalkRequest(wish.Toward, (NameOf(who) == Night.Guard ? Watchman.Runs : 1.8f) * wish.Pace * seconds, seconds, Grids, 8192, step));
            if (next.Kind is not (WalkKind.Straight or WalkKind.Stay)) (feet, yaw) = (next.Feet, next.Yaw);
        }
        Roster.Walk(who, feet, yaw);
    }

    // Using things.

    public string? Unable(in Asking asking, in Use use) => asking.By.Get<Being>().Hands || use.Verb == Hunger.Eats ? null : "That takes hands.";
    public string? WhyNothing(in Asking asking) => asking.Of.Id switch { "postern" => "It stands open, and nothing shuts it any more.", "fox" => "It looks at you, and wants something to eat.", _ => null };

    /// <summary>A bag is taken by a tap of the key, and looked into by holding it. Reaching into the market stall takes a moment so witnesses can call out.</summary>
    public void Arrange(in Asking asking, List<Use> uses)
    {
        for (int i = 1; i < uses.Count; i++) if (uses[i].Verb == Take && uses[0].Verb == Look) (uses[0], uses[i]) = (uses[i], uses[0]);
        if (asking.Of.Id == "stall")
        {
            for (int i = 0; i < uses.Count; i++)
            {
                Use use = uses[i];
                if (use.Verb.Name == "take" && use.Minded && use.Takes <= 0)
                    uses[i] = use with { Takes = 0.5f };
            }
        }
    }

    /// <summary>Whoever has hands and looks on notices it. By day, <see cref="TakingWitnesses"/> checks sight cone, walls and shut doors.</summary>
    public void Notice(in Asking asking, in Use use, List<ActorId> by)
    {
        if (Taking is not null)
        {
            Taking.FindWitnesses(asking, use, by);
            return;
        }
        foreach (ActorId who in Roster.Here)
            if (who != asking.Who && who != Player && NameOf(who) != "fox" && Night!.HasSeen(NameOf(who), NameOf(asking.Who))) by.Add(who);
    }

    public string? StopMinded(in Asking asking, in Use use, ReadOnlySpan<ActorId> noticed) =>
        Taking is null ? null : TakingWitnesses.StopIfNoticed(DiscoveryPolicy, use, noticed, "Someone stops your hand.");

    public float Order(in Usable thing) => thing.Person is null ? 0 : 1;
    public void Warn(string what) => Warned.Add(what);

    public void Told(in Used used)
    {
        Search?.Told(used);
        Gathers.Told(used);
        // What comes first is words for whoever asked, and nobody else hears of it.
        if (used.How == UsedHow.Waits)
        {
            if (used.Who == Player) Tell("said", NameOf(Player), used.Why!);
            return;
        }
        // They have heard or read already what came of it.
        if (said && used.How == UsedHow.Done)
        {
            said = false;
            return;
        }
        // Something that takes time is heard from its beginning.
        bool heard = used.Carries > 0 && (used.How == UsedHow.Began || used.How == UsedHow.Done && !used.Begun);
        happenings.Add(new Happening(0, played, StreetWords.Of(used.How))
        {
            Who = used.Thing, By = NameOf(used.Who), With = used.Verb.Name, Why = used.Why ?? (used.Hands is Handover hands ? StreetWords.Of(hands) : null),
            Much = used is { What: not null, Hands: Handover some } ? some.Went.Sum(one => (double)one.Count) : null,
            Sound = heard ? StreetWords.SoundOf(used.Verb.Name) : null, Where = used.Where, Carries = used.Carries,
        });
        Night?.Used(used, heard, happenings.Last[^1]);
        // Each has it by themselves, so that nobody is told of somebody whom they don't see.
        if (used.How != UsedHow.Done || !used.Begun)
            foreach (ActorId who in used.Noticed) happenings.Add(new Happening(0, played, StreetWords.Noticed) { Who = NameOf(used.Who), By = NameOf(who) });
        if (Taking is not null && Roster.TryGet(used.Who, out _))
            Taking.Record(used, new Spot(StreetMap.Street, Roster.StandingOf(used.Who).Feet), happenings.Last[^1].Number);
    }

    /// <summary>Has the player read or be told something. What others read is their own affair.</summary>
    private void Say(Asking by, string words)
    {
        if (by.Who != Player) return;
        Tell("said", NameOf(Player), words);
        said = true;
    }

    private string? Said(Asking by, string words)
    {
        Say(by, words);
        return null;
    }

    internal void Tell(string what, string who, string why) => happenings.Add(new Happening(0, played, what) { Who = who, Why = why });

    // Carrying rules.

    public CarrySpec SpecOf(string id) => id switch
    {
        CrateLowerId => new CarrySpec(StreetMap.CrateLower.Size / 2, 8f, RustyWorlds.Actors.Hands.Both, HoldDistance: 1.25f),
        CrateUpperId => new CarrySpec(StreetMap.CrateUpper.Size / 2, 5f + ContentsWeight(id), RustyWorlds.Actors.Hands.Both, HoldDistance: 1.20f),
        HeavyCrateId => new CarrySpec(StreetMap.HeavyCrate.Size / 2, 65f, RustyWorlds.Actors.Hands.Both, HoldDistance: 1.35f),
        _ => new CarrySpec(new Vector3(.2f), 2f, RustyWorlds.Actors.Hands.Right),
    };

    private float ContentsWeight(string id)
    {
        if (!Contents.TryGet(id, out HoldsThings? holds) || holds.IsEmpty != false) return 0f;
        ulong total = 0;
        IReadOnlyList<Lot> lots = holds.Lots;
        for (int i = 0; i < lots.Count; i++) total += Goods.Weighs(lots[i].Item) * lots[i].Count;
        return total * 0.5f;
    }

    public string? WhyCannotLift(ActorId carrier, string id, in CarrySpec spec) =>
        spec.Mass > MaxLiftKilograms ? "It is too heavy to lift." : null;

    public float ThrowImpulse(ActorId carrier, string id, in CarrySpec spec) => MathF.Min(spec.Mass * 8.5f, 90f);

    public void OnImpact(in CarryImpact impact)
    {
        carryImpacts.Add(impact);
        happenings.Add(new Happening(0, played, "thud")
        {
            Who = impact.Id,
            By = impact.ThrownBy is ActorId by ? NameOf(by) : null,
            Sound = "a heavy thud",
            Where = impact.Point,
            Carries = Math.Clamp(impact.ImpulseMagnitude * 0.6f, 4f, 18f),
        });
    }

    public void OnLostCarry(ActorId carrier, string id, CarryLostReason reason, string? message)
    {
        if (carrier == Player && message is not null) Tell("said", NameOf(Player), message);
    }

    public void OnCarried(ActorId carrier, string id, in Spot liftedFrom, in Spot now)
    {
        if (Taking is null) return;
        Owner owner = Whose.Now(Whose.Of(id));
        if (Taking.CheckCarriedOff(carrier, id, liftedFrom, now, owner, IsCarriedOff, carryOffWitnesses, happenings.Count + 1) > 0)
        {
            foreach (ActorId witness in carryOffWitnesses)
            {
                happenings.Add(new Happening(0, played, StreetWords.Noticed) { Who = NameOf(carrier), By = NameOf(witness) });
                if (carrier == Player) Tell("said", NameOf(Player), $"The {NameOf(witness)} calls out: \"Put that back!\"");
            }
        }
    }

    public void OnStateChanged(string id, CarryPhase from, CarryPhase to, in CarryPose pose)
    {
        if (from == CarryPhase.Held && to != CarryPhase.Held)
            Taking?.ResetCarriedOff(id);
    }

    private static bool DefaultCarriedOff(Spot liftedFrom, Spot now) =>
        !StreetMap.Rooms[2].Has(now.Feet) && Vector3.Distance(liftedFrom.Feet, now.Feet) > 3.5f;

    private string? OwnerSide(Owner owner) => owner.Group ?? (owner.Person is ActorId person ? NameOf(person) : null);

    private ActorId? PersonByName(string name) =>
        name is "keeper" or "cousin" or "neighbour" or Night.Guard or "player" ? Of(name) : null;

    private void OnStealWitnessed(ActorId witness, Used used, Learned? learned)
    {
        if (used.Who == Player && used.How == UsedHow.Began)
            Tell("said", NameOf(Player), $"The {NameOf(witness)} calls out: \"Hands off!\"");
    }

    private string WatchmanSays()
    {
        if (DayUniforms is null) return "\"Move along.\"";
        TakenAs taken = DayUniforms.TakenFor(Night.Guard, NameOf(Player), played);
        if (taken.Kind == TakenKind.Deed && taken.Attitude == Attitude.Hostile)
            return "\"I saw what you took. Give it back to the shop.\"";
        if (taken.Kind == TakenKind.Deed && taken.Attitude == Attitude.Neutral)
            return "\"Good — you put it back. Keep your hands to yourself.\"";
        return "\"Mind the stall. Those loaves belong to the shop.\"";
    }

    internal bool TellKeeper() => Taking is not null && Taking.TellOn(Of(Night.Guard), ShopKeeper, Player);

    internal string StealingAction(string choice)
    {
        switch (choice)
        {
            case "witnessed":
                DiscoveryPolicy = DiscoveryPolicy.Witnessed;
                return "Discovery policy is now Witnessed (spotted taking transfers marked goods and records witnesses).";
            case "prevented":
                DiscoveryPolicy = DiscoveryPolicy.Prevented;
                return "Discovery policy is now Prevented (a witness stops spotted taking before transfer).";
            case "tell":
                return TellKeeper()
                    ? $"The watchman tells the {NameOf(ShopKeeper)} what he saw."
                    : "The watchman has nothing new to tell the shopkeeper.";
            default:
                DiscoveryPolicy = DiscoveryPolicy == DiscoveryPolicy.Witnessed ? DiscoveryPolicy.Prevented : DiscoveryPolicy.Witnessed;
                return $"Discovery policy is now {DiscoveryPolicy}.";
        }
    }

    internal string StallSummary()
    {
        ulong inStall = Contents.TryGet("stall", out HoldsThings? stall) && stall.IsEmpty != true ? (ulong)stall.Lots.Sum(l => (long)l.Count) : 0;
        bool hasBasket = Things.TryGet("basket", out Usable _);
        return $"Stall: {inStall} bread. Bread basket: {(hasBasket ? "on the stall" : "gone")}. Your pack: {Carries(Player)} ({HowFull}).";
    }

    internal string WitnessSummary()
    {
        if (DayKnowledge is null || DayUniforms is null) return "Daytime witnessing is inactive.";
        List<string> lines = [];
        foreach (string who in (ReadOnlySpan<string>)[Night.Guard, "keeper", "neighbour", "cousin"])
        {
            IReadOnlyList<Learned> all = DayKnowledge.Of(who, played);
            if (all.Count == 0)
            {
                lines.Add($"{who}: knows nothing");
                continue;
            }
            TakenAs taken = DayUniforms.TakenFor(who, NameOf(Player), played);
            string stance = taken.Kind == TakenKind.Deed ? $"{taken.Attitude}" : "uninvolved";
            string deeds = string.Join("; ", all.Select(one => $"{DayKnowledge.Rules.Say(one.Account)}{(one.From is string from ? $" (told by {from})" : "")}"));
            lines.Add($"{who} ({stance}): {deeds}");
        }
        return string.Join('\n', lines);
    }

    private sealed class DayKnowingRules(Street street) : IKnowingRules
    {
        public double Lasts(string holder, Learned learned) => 3600;
        public float Weighs(string holder, Learned learned) => 1f;
        public string Name(string id) => id;
        public string Time(double at) => StreetWords.Time(street.time.At(at) % 24);
        public string Say(Account account)
        {
            if (Uniforms.IsDeed(account) && account.By is string by && account.Who is string side)
            {
                string target = street.DayUniforms?.Rules.SideName(side) ?? side;
                int colon = account.What.LastIndexOf(':');
                string verb = colon >= 0 ? account.What[(colon + 1)..] : "";
                return verb switch
                {
                    "stole" => $"{by} stole from {target}",
                    "tried to steal" => $"{by} tried to steal from {target}",
                    "reached for" => $"{by} reached for {target}'s goods",
                    "fumbled at" => $"{by} fumbled at {target}'s goods",
                    "carried off" => $"{by} carried off goods from {target}",
                    "returned" => $"{by} returned goods to {target}",
                    _ => street.DayUniforms?.Say(account, this) ?? $"{account.Matter}: {account.What}",
                };
            }
            return street.DayUniforms?.Say(account, this) ?? $"{account.Matter}: {account.What}";
        }
    }

    private sealed class DayUniformRules : IUniformRules
    {
        public UniformPiece? PieceOf(in Lot lot) => null;
        public IReadOnlyList<Worn> WornBy(string subject) => [];

        public string? TrueSideOf(string subject) => subject switch
        {
            "keeper" or "cousin" => StreetOwners.Shop.Group,
            "neighbour" => StreetOwners.House.Group,
            Night.Guard => StreetOwners.Town.Group,
            _ => null,
        };

        public Attitude Between(string side, string other) =>
            string.Equals(side, other, StringComparison.Ordinal)
            || string.Equals(side, StreetOwners.Town.Group, StringComparison.Ordinal) && other is "shop" or "house" or "inn"
                ? Attitude.Friendly
                : Attitude.Neutral;

        public string SideName(string side) => side switch
        {
            "shop" => "the shop",
            "house" => "the neighbour",
            "inn" => "the inn",
            "town" => "the town",
            _ => side,
        };

        public Attitude? AgainstDeed(string watcher, string? watcherSide, string victimSide, ReadOnlySpan<char> deed)
        {
            if (deed.SequenceEqual("returned")) return Attitude.Neutral;
            if (deed.SequenceEqual("reached for") || deed.SequenceEqual("fumbled at")) return null;
            if (watcherSide is null) return null;
            return string.Equals(watcherSide, victimSide, StringComparison.Ordinal) || Between(watcherSide, victimSide) == Attitude.Friendly
                ? Attitude.Hostile
                : null;
        }
    }

    public void Dispose() => Carrying?.Dispose();
}
