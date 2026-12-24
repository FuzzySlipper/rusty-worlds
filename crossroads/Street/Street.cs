using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>What the street keeps of someone: whether they carry the bread, and whether they have eaten.</summary>
internal sealed record Kept(bool Bread = false, bool Fed = false);

/// <summary>Everything a save has of the street, as plain values: only what isn't as it was to begin with.</summary>
internal sealed record StreetSave(LedgerState<Kept, string> People, IReadOnlyList<ThingState> Things, double Played, long Happened, IReadOnlyList<Happening> Happenings);

/// <summary>
/// A small game made of things to use: a gate that a lever moves, a chest, a barrel, a well, a bed, a board, a bag, and
/// something hidden. The player, a shopkeeper, a neighbour and a fox all use them the same way.
/// </summary>
internal sealed class Street : IActorMaker<Kept, string>, IRosterRules, IMindRules, IUseRules
{
    private const ulong GridId = 1;
    private static readonly ulong[] Grids = [GridId];
    private static readonly BodySize Person = new(.3f, 1.75f), Small = new(.25f, .55f);
    internal static readonly BodySize Lying = new(.3f, .3f);
    private static readonly ActorOrigin PlayerOrigin = ActorOrigin.Named("player");
    private static readonly Verb Pull = new("pull", "Pulls it."), Draw = new("draw", "Draws a bucket of water, and drinks.") { Takes = Verb.AtIt },
        Take = new("take", "Takes it along."), Talk = new("talk", "Talks to them."), Kick = new("kick", "Kicks it.");

    private readonly WalkGrid grid;
    private readonly Wayfinder ways;
    private readonly Nearby about = new();
    private readonly Happenings happenings = new(kept: 60);
    private double played;
    // Whether the use that is being done has told the player something itself.
    private bool said;
    private ulong step;

    internal Street(IEngineContext engine, SpatialSession session, StreetSave? saved = null)
    {
        Gate = new Gate(StreetMap.Gate.Centre - StreetMap.Gate.Size / 2, StreetMap.Gate.Centre + StreetMap.Gate.Size / 2);
        ShutDoors shut = new(Gate);
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        grid = new WalkGrid(engine.Spatial, session, engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = GridId,
            CellSize = .25,
            Character = standard with { Shape = standard.Shape with { StandingHeight = Person.Height, Radius = Person.Radius } },
        }, shut);
        grid.Derive(new Vector3(StreetMap.West, -1, StreetMap.North), new Vector3(StreetMap.East, 3, StreetMap.South));
        Ground = new WalkGround(new Barriers(engine.Spatial, session, shut));
        ways = new Wayfinder(Ground, new WalkRules { KeepApart = new BodiesApart(about, new()), Footing = new Footing(Ground, [grid], new(6, 1), within: 1, againAfter: 600), Backoff = new(8, 64) });

        Store.Register(EngineComponentTypes.Transform);
        Things = new Things(Store, Warned.Add);
        Ledger = new Ledger<Kept, string>(this);
        if (saved is not null)
        {
            Ledger.Restore(saved.People);
            Things.Restore(saved.Things);
            happenings.Restore(saved.Happened, saved.Happenings);
            played = saved.Played;
        }
        Roster = new Roster(Store, Ledger, this, played);
        Minds = new Minds(Ledger, Roster, this);
        Uses = new Uses(Ledger, Roster, Ground.Barriers, this, Things, new People(Roster, Lying, NameOf));

        Player = Ledger.Know(PlayerOrigin);
        Roster.Send(Player, Whereabouts.At(Ledger.WhereaboutsOf(Player)?.Spot ?? new Spot(StreetMap.Street, StreetMap.PlayerStart)));
        Roster.Belong(StreetMap.Street, [Living("keeper", StreetMap.Counter), Living("neighbour", StreetMap.AtWell), Living("fox", StreetMap.Den)]);
        Roster.Step(played);
        Furnish();

        static Placing Living(string who, Vector3 at) => new(ActorOrigin.Seeded(StreetMap.Street, who), new Spot(StreetMap.Street, at));
    }

    /// <summary>Puts everything there is to use in its place, made of its parts. What the save has of it is so again.</summary>
    private void Furnish()
    {
        Put("gate", StreetMap.Gate, thing => thing.Give(Gate).Give(new Called(Kind: ThingKind.Place)));
        Put("lever", StreetMap.Lever, thing => thing.Give(new Switch(new(Pull, "Raise the gate") { Carries = 16 }, new(Pull, "Lower the gate") { Carries = 16 }, Raise)
        {
            Holds = up => up && SomebodyIsUnderTheGate ? "Somebody stands under the gate." : null,
        }));
        Put("board", StreetMap.Board, thing => thing.Give(new NoticeBoard(Say, "\"Keep the gate down. There is a fox about.\"", "\"Whoever left a bag in the street, please come for it.\"")), Vector3.UnitZ);
        Put("chest", StreetMap.Chest, thing => thing.Give(new Lid()).Give(new Writing("Painted on the lid is \"Mine. Hands off.\"", Player)));
        Put("barrel", StreetMap.Barrel, thing => thing.Give(new Lid()).Give(new OneUse(new(Kick, "Kick it") { Minded = true, Carries = 14 }, _ => null)));
        Put("well", StreetMap.Well, thing => thing.Give(new OneUse(new(Draw, "Draw water") { Takes = 2, Carries = 10 }, _ => null)));
        Put("bed", StreetMap.Bed, thing => thing.Give(new Bed(() => Things.TryGet("hatch", out Actor? hatch) && hatch.Has<Hidden>(), by =>
        {
            Things.Find("hatch");
            Say(by, "Behind the bed there is a hatch in the wall.");
        })));
        Put("hatch", StreetMap.Hatch, thing => thing.Give(new Lid()).Give(new Hidden()), Vector3.UnitX);
        Put("bag", StreetMap.Bag, thing => thing.Give(new Food()).Give(new OneUse(new(Take, "Take the bag"), asking =>
        {
            Things.Remove("bag");
            asking.By.Give(new Bread());
            return null;
        })));

        void Put(string id, Box box, Action<Actor> make, Vector3 facing = default) => Things.Add(id, box.Centre, box.Shape(facing), make);
    }

    /// <summary>Moves the gate. Up, it hangs over its opening, and that is where it is pointed at.</summary>
    internal void Raise(bool up)
    {
        Gate.Shut = !up;
        Things.Move("gate", StreetMap.Gate.Centre + (up ? StreetMap.Raised : default));
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<Kept, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Minds Minds { get; }
    internal Things Things { get; }
    internal Uses Uses { get; }
    internal Gate Gate { get; }
    internal WalkGround Ground { get; }
    internal WalkGrid Grid => grid;
    internal ActorId Player { get; }

    /// <summary>What went wrong with a thing or a part, for whoever works on the street. The player isn't told.</summary>
    internal List<string> Warned { get; } = [];

    internal long Happened => happenings.Count;
    internal void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);

    /// <summary>What came last of anything somebody did, and what came last to the player, by their own doing or in words.</summary>
    internal string Outcome => happenings.Last is [.., Happening last] ? StreetWords.Say(last) : "";
    internal string ForThePlayer => happenings.Last.LastOrDefault(one => one.What == "said" || one.By == NameOf(Player)) is Happening last ? StreetWords.Say(last) : "";

    internal ActorId Of(string who) => Ledger.Know(who == "player" ? PlayerOrigin : ActorOrigin.Seeded(StreetMap.Street, who));
    internal string NameOf(ActorId who) => Ledger.OriginOf(who).Name;
    internal bool HasBread(ActorId who) => Roster.TryGet(who, out Actor? actor) && actor.Has<Bread>();

    internal StreetSave Save() => new(Ledger.Read(), Things.Read(), played, happenings.Count, [.. happenings.Last]);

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

    internal void Step(float seconds, Vector3 playerFeet, float playerYaw)
    {
        step++;
        played += seconds;
        grid.Update();
        Roster.Walk(Player, playerFeet, playerYaw);
        Roster.Step(played);
        Minds.Step(seconds);
        Uses.Step(seconds);
    }

    // Making people.

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Kept? kept, string? notes)
    {
        actor.Add(new Being(origin.Name, Hands: origin.Name != "fox"));
        actor.Add(new Body(origin.Name == "fox" ? Small : Person));
        if (kept?.Bread == true) actor.Give(new Bread());
        switch (origin.Name)
        {
            case "keeper":
                actor.Add<IMind>(new Rounds(new Errand("barrel", "open", StreetMap.AtBarrel, 2), new("barrel", "shut", StreetMap.AtBarrel, 1), new("bed", "lie", StreetMap.AtBed, 1), new("board", "read", StreetMap.AtBoard, 20)));
                actor.Give(new OneUse(new(Talk, "Talk to the keeper"), by => Said(by, HasBread(by.Who) ? "\"That's my bread, but keep it. The fox gets it otherwise.\"" : "\"I left my bag in the street. Mind the fox, if you raise the gate.\"")));
                break;
            case "neighbour":
                actor.Add<IMind>(new Rounds(new Errand("well", "draw", StreetMap.AtWell, 2), new("keeper", "talk", StreetMap.AtCounter, 3), new("chest", "open", StreetMap.AtChest, 3), new("chest", "shut", StreetMap.AtChest, 2)));
                actor.Give(new OneUse(new(Talk, "Talk to the neighbour"), by => Said(by, "\"Somebody at the inn hid something behind the bed.\"")));
                break;
            case "fox":
                actor.Give(new Hunger(Things) { Fed = kept?.Fed == true });
                actor.Add<IMind>(new Scavenger(StreetMap.Den, FoodInReach));
                break;
        }
    }

    public Kept? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Kept now = new(actor.Has<Bread>(), actor.TryGet(out Hunger? hunger) && hunger.Fed);
        return now == new Kept() ? null : now;
    }

    /// <summary>What the fox is after: the bag, or else the bread that the player carries, once the gate is up. Nothing when it has eaten.</summary>
    private (Vector3, string?)? FoodInReach() =>
        Gate.Shut || Roster.TryGet(Of("fox"), out Actor? fox) && fox.Get<Hunger>().Fed ? null
        : Things.TryGet("bag", out Usable bag) ? (bag.Placed.At with { Y = 0 }, "bag")
        : HasBread(Player) ? (Roster.StandingOf(Player).Feet, null) : null;

    public RustyWorlds.Actors.Ground GroundAt(in Spot spot) => RustyWorlds.Actors.Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    // Minds.

    /// <summary>Nobody here goes by whom they see.</summary>
    public void Sense(ActorId who, Actor actor, List<Seen> others) { }

    public void Carry(ActorId who, Actor actor, in Wish wish, float seconds)
    {
        if (wish is { Do: string verb, With: string thing }) Uses.Begin(who, thing, verb);
        Walker walker = Roster.WalkerOf(who);
        Vector3 feet = walker.Feet;
        float yaw = wish.Look is Vector3 look ? Facing.Yaw(look) : Roster.StandingOf(who).Yaw;
        if (wish.Way == Way.To && !Uses.Busy(who))
        {
            Roster.Near(StreetMap.Street, feet, 3, about);
            WalkStep next = ways.Step(walker, new WalkRequest(wish.Toward, 1.8f * seconds, seconds, Grids, 8192, step));
            if (next.Kind is not (WalkKind.Straight or WalkKind.Stay)) (feet, yaw) = (next.Feet, next.Yaw);
        }
        Roster.Walk(who, feet, yaw);
    }

    // Using things.

    public string? Unable(in Asking asking, in Use use) => asking.By.Get<Being>().Hands || use.Verb == Hunger.Eats ? null : "That takes hands.";
    public string? WhyNothing(in Asking asking) => asking.Of.Id switch { "gate" => "The gate is up. The lever moves it.", "fox" => "It looks at you, and wants something to eat.", _ => null };
    public float Order(in Usable thing) => thing.Person is null ? 0 : 1;
    public void Warn(string what) => Warned.Add(what);

    public void Told(in Used used)
    {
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
        bool heard = used.Carries > 0 && (used.How == UsedHow.Began || used.How == UsedHow.Done && used.Verb.Takes is null);
        happenings.Add(new Happening(0, played, StreetWords.Of(used.How))
        {
            Who = used.Thing, By = NameOf(used.Who), With = used.Verb.Name, Why = used.Why,
            Sound = heard ? StreetWords.SoundOf(used.Verb.Name) : null, Where = used.Where, Carries = used.Carries,
        });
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

    private void Tell(string what, string who, string why) => happenings.Add(new Happening(0, played, what) { Who = who, Why = why });

    private bool SomebodyIsUnderTheGate
    {
        get
        {
            Vector3 half = StreetMap.Gate.Size / 2;
            foreach (ActorId who in Roster.Here)
            {
                Standing one = Roster.StandingOf(who);
                Vector3 off = Vector3.Abs(one.Feet - StreetMap.Gate.Centre);
                if (off.X < half.X + one.Body.Radius && off.Z < half.Z + one.Body.Radius) return true;
            }
            return false;
        }
    }
}
