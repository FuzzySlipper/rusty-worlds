using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Parish;

/// <summary>What a save has of the parish.</summary>
internal sealed record ParishSave(LedgerState<object, object> People, double Played, bool Crouched, Spot Anchor, int Charges, Owed? Owed, long Happened, IReadOnlyList<Happening> Happenings);

/// <summary>
/// Walk about, and the page says which place you are in and what it is like there. A dog keeps you company. It goes over every
/// edge on its own feet, as you do. The scene's origin follows you, and nobody can tell. A ring, a journey, a faint and a
/// developer's command take the two of you further than anyone walks (<see cref="ParishTrips"/>).
/// </summary>
internal sealed class ParishScene : IScene, IActorMaker<object, object>, IRosterRules
{
    private const float Heels = 1.8f, Run = 5.5f;

    /// <summary>How far the player gets from the scene's origin before it comes after them. A real land's would be hundreds of metres.</summary>
    private const float OriginWithin = 12;
    private static readonly BodySize Person = new(.3f, 1.8f), Hound = new(.25f, .7f), Crouched = new(.3f, new PlayerTuning().CrouchedHeight);
    private static readonly Color Brown = new(.45f, .31f, .18f, 1);
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    private readonly BoxWorld world;
    private readonly EntityStore store = new();
    private readonly Ledger<object, object> ledger;
    private readonly Edges edges;
    private readonly Grounds grounds;
    private readonly SceneOrigin origin;
    private readonly ParishGround ground;
    private readonly ClearSpots spots;
    private readonly RosterThings others;
    private readonly Happenings happenings = new(kept: 40);
    private ulong step;
    private double now;
    private float yaw;
    private bool crossing;
    private Action<Vector3>? withOrigin;
    private Action<Vector3, float>? setDown;

    internal ParishScene(IEngineContext engine, PlayTime play, ParishSave? saved = null)
    {
        world = new BoxWorld(engine, []);
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
        now = saved?.Played ?? 0;
        PlayerCrouches = saved?.Crouched ?? false;

        store.Register(EngineComponentTypes.Transform);
        ledger = new Ledger<object, object>(this);
        if (saved is not null) ledger.Restore(saved.People);
        Roster = new Roster(store, ledger, this, now);
        Player = ledger.Know(ActorOrigin.Named("player"));
        Dog = ledger.Know(ActorOrigin.Named("dog"));
        // Everything that follows from going from one place to another is on this list, and nowhere else.
        edges = new Edges(Atlas, Roster,
            new Leaves("what you are told", edge => Tell("leave", edge)),
            new Enters("what you are told", edge => Tell("enter", edge)));
        grounds = new Grounds(Atlas, engine.WorldOrigin);
        ground = new ParishGround(world, grounds, Atlas, Ground);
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
            new AlsoMoves("the ways about", moved => ground.MoveOrigin(moved.LocalDelta)),
            new AlsoMoves("the player", moved => withOrigin?.Invoke(moved.LocalDelta)));
        spots = new ClearSpots(Atlas, Roster, Ground)
        {
            OpenGround = at => Atlas.Ask(ParishMap.Open, at) ? 0 : null,
            Accepts = (_, at) => !ground.InABox(at),
        };
        Trips = new ParishTrips(Player, Atlas, ground, Roster, spots, () => now, why => happenings.Add(new Happening(0, now, "stay") { Why = why }));
        Trips.Crossings = new Crossings(Player, Atlas, Roster, edges, Trips, origin) { OriginWithin = OriginWithin };
        play.Holds("the way there", () => Trips.Crossings.HoldsWorld);
        play.Takes("your journey", () => Trips.Crossings.UnderWay is { Why: ParishTrips.Journey });
        play.Takes("the ring", () => Trips.Crossings.UnderWay is { Why: ParishTrips.Recall });
        others = new RosterThings(ledger, Roster, Player, Hound, (who, _) => new Thing(ledger.OriginOf(who).Name, ThingKind.Someone, default, default));

        if (saved is not null)
        {
            // Where the player is, or is being taken, is loaded as for any trip, and the world is held until they stand there.
            (Trips.Anchor, Trips.Charges, Trips.Owed) = (saved.Anchor, saved.Charges, saved.Owed);
            happenings.Restore(saved.Happened, saved.Happenings);
            return;
        }
        ParishGround.Piece home = ground.Need(ParishMap.Home);
        while (!ground.GoOn(home)) { }
        ground.Stand(home, Roster);
        Trips.Anchor = SpotAt(ParishMap.PlayerStart);
        Roster.Send(Player, Whereabouts.At(SpotAt(ParishMap.PlayerStart)));
        Roster.Send(Dog, Whereabouts.At(SpotAt(ParishMap.DogStart)));
        Roster.Step(now);
        Roster.Send(Dog, Whereabouts.InCompanyOf(Player));
    }

    internal Atlas Atlas { get; } = ParishMap.Places();
    internal Roster Roster { get; }
    internal ParishTrips Trips { get; }
    internal ActorId Player { get; }
    internal ActorId Dog { get; }

    /// <summary>For a test: in how many updates a piece of ground is loaded.</summary>
    internal int LoadsIn { set => ground.LoadsIn = value; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid? Grid => ground.Here?.Grid;
    public Vector3 PlayerFeet => Loads ? default : Roster.StandingOf(Player).Feet;
    public float PlayerYawDegrees => Loads ? 0 : 150;
    public bool PlayerCrouches { get; private set; }
    public long Happened => happenings.Count;

    public string Notice => string.Join(" ", Facts(Roster.Where(Player)!.Value).Select(fact => $"{char.ToUpperInvariant(fact.Words[0])}{fact.Words[1..]}."));

    public void Look(Vector3 forward) => yaw = Facing.Yaw(forward, yaw);

    public void Step(float seconds, Vector3 playerFeet)
    {
        step++;
        Roster.Walk(Player, playerFeet, yaw);
        Roster.Step(now += seconds);
        if (Roster.PresenceOf(Dog) == Presence.Awake && ground.Here is ParishGround.Piece here)
        {
            Walker dog = Roster.WalkerOf(Dog);
            if (Vector3.Distance(dog.Feet, playerFeet) > Heels)
            {
                WalkStep next = here.Ways.Step(dog, new WalkRequest(playerFeet, Run * seconds, seconds, here.Grids, 8192, step));
                // A step nothing has checked is only for bodies that collide.
                if (next.Kind != WalkKind.Straight) Roster.Walk(Dog, next.Feet, next.Yaw);
            }
        }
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

    public void Reshape(BodySize player)
    {
        PlayerCrouches = player.Height < Person.Height;
        Roster.Reshape(Player, new Body(player));
    }

    public void Offer(Actions actions)
    {
        actions.Add(Trip(ParishTrips.Recall, "The ring on your finger brings you back to the spot it knows, with whoever keeps you company. You can walk about until it does.", "the ring"));
        actions.Add(new("anchor", "Has the ring know the spot where you stand.", _ => Trips.Anchor = Roster.Where(Player)!.Value) { Plain = true });
        actions.Add(Trip(ParishTrips.Journey, "Sets out for the chapel three kilometres off, or back to the hamlet. You can walk about until you leave.", "your journey", [ParishMap.Hamlet, ParishMap.Chapel], () => OnHome ? ParishMap.Chapel : ParishMap.Hamlet));
        actions.Add(Trip(ParishTrips.Visit, "A developer's command. Puts you in a place at once, whatever the game would say to that.", null, [.. ParishMap.Known.Select(one => one.Name)], NextToVisit));
        actions.Add(Trip(ParishTrips.Unstick, "Sets you down on the nearest clear floor, for when you are stuck in something.", null));
        actions.Add(Trip(ParishTrips.Faint, "You faint, as if you had been beaten, and wake in the chapel.", null, to: () => ParishMap.Chapel));
    }

    /// <summary>An action that is a trip. What the trip's own rules say against it, the action says.</summary>
    private PlayerAction Trip(string why, string says, string? takes, string[]? choices = null, Func<string>? to = null) =>
        new(why, says, asked => Trips.Begin(why, asked.To ?? to?.Invoke()))
        {
            Plain = true, On = choices is null ? ActsOn.Nothing : ActsOn.AChoice, Choices = choices is null ? null : () => choices, Takes = takes,
            Refuses = asked => Loads ? new(RefusalKind.NotReady, "You are on your way.") : Trips.Refuses(Trips.To(why, asked.To ?? to?.Invoke())) is string no ? new(RefusalKind.AgainstTheRules, no) : null,
        };

    private bool OnHome => ground.Here?.Part == ParishMap.Home;

    /// <summary>The place after the one the player is in, so that a key goes round all of them.</summary>
    private string NextToVisit()
    {
        string called = Atlas.Ask(ParishMap.Called, Roster.Where(Player)!.Value);
        return ParishMap.Known[(Array.FindLastIndex(ParishMap.Known, one => one.Name == called || one.At.Place == called && one.Name != ParishMap.Ruin) + 1) % ParishMap.Known.Length].Name;
    }

    public IReadOnlyList<Key> Keys =>
    [
        Key.Of(KeyboardControl.KeyX, new Asked(ParishTrips.Recall)),
        Key.Of(KeyboardControl.KeyZ, new Asked("anchor")),
        Key.Of(KeyboardControl.KeyO, new Asked(ParishTrips.Journey)),
        Key.Of(KeyboardControl.KeyV, new Asked(ParishTrips.Visit)),
        Key.Of(KeyboardControl.KeyU, new Asked(ParishTrips.Unstick)),
        Key.Of(KeyboardControl.KeyL, new Asked(ParishTrips.Faint)),
    ];

    /// <summary>The parish from what a save of it has, by way of its text, as after leaving the game and coming back.</summary>
    public Func<IEngineContext, PlayTime, IScene> Kept()
    {
        string text = JsonSerializer.Serialize(new ParishSave(ledger.Read(), now, PlayerCrouches, Trips.Anchor, Trips.Charges, Trips.Owed, happenings.Count, [.. happenings.Last]), Plain);
        return (engine, play) => new ParishScene(engine, play, JsonSerializer.Deserialize<ParishSave>(text, Plain));
    }

    public void Publish()
    {
        if (Roster.PresenceOf(Dog) != Presence.Away)
        {
            Standing dog = Roster.StandingOf(Dog);
            world.Draw(1, new Box(dog.Feet + new Vector3(0, .4f, 0), new(.3f, .35f, .8f), Brown), dog.Yaw);
            world.Draw(2, new Box(dog.Feet + new Vector3(0, .6f, 0) + Facing.Forward(dog.Yaw) * .45f, new(.22f, .22f, .3f), Brown), dog.Yaw);
        }
        world.Publish();
    }

    public JsonObject? Observe()
    {
        JsonObject seen = new() { ["dog"] = $"{Roster.Where(Dog)!.Value.Feet} {Roster.Where(Dog)!.Value.Place}" };
        foreach (Fact fact in Facts(Roster.Where(Player)!.Value)) seen[fact.Name] = fact.Value.ToString();
        seen["spot"] = $"{Roster.Where(Player)}";
        seen["anchor"] = $"{Trips.Anchor}";
        seen["trips"] = $"{Trips.Ended} {Trips.Crossings.UnderWay?.Why} {Trips.Owed}";
        return seen;
    }

    // For whoever plays in words.

    public void About(List<Thing> things)
    {
        if (ground.Here is not ParishGround.Piece here) return;
        Vector3 zero = ground.Zero(here.Part);
        foreach ((string name, ThingKind kind, Vector3 at, BodySize size) in here.Part.Things) things.Add(new Thing(name, kind, zero + at, size));
        others.About(things);
    }

    public void Here(List<Fact> facts) => facts.AddRange(Facts(Roster.Where(Player)!.Value));
    public void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);
    public string Say(Happening known) => known.What switch { "enter" => $"You come into the {known.With}.", "leave" => $"You leave the {known.With}.", _ => $"You stay where you are. {known.Why}" };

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
            new("ring", Trips.Charges, Trips.Charges == 0 ? "the ring is spent" : $"the ring brings you back {(Trips.Charges == 1 ? "once more" : $"{Trips.Charges} times more")}"),
        ];
    }

    /// <summary>The player is told of a place that is called something else than what is around it, and so of no square of the heath.</summary>
    private void Tell(string what, in Edge edge)
    {
        // Someone who wasn't here before has come into the game, and not into a place.
        if (edge.Who != Player || edge.From is null) return;
        string called = Atlas.Ask(ParishMap.Called, new Spot(edge.Place.Name, default)), around = edge.Place.Around is Place outer ? Atlas.Ask(ParishMap.Called, new Spot(outer.Name, default)) : "";
        if (called != around) happenings.Add(new Happening(0, now, what) { With = called });
    }

    private Spot SpotAt(Vector3 feet)
    {
        Spot land = new(ParishMap.Heath, feet);
        return Atlas.In(Atlas.At(land).Name, land);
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
    public Vector3 SceneOffset(string place) => grounds.SceneOffset(place);

    public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, object? notes) => actor.Add(new Body(origin.Name == "dog" ? Hound : PlayerCrouches ? Crouched : Person));
    public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;

    public void Dispose() => world.Dispose();
}
