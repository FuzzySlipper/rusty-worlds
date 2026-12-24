using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Parish;

/// <summary>
/// Walk about, and the page says which place you are in and what it is like there. A dog keeps you company. It goes over every
/// edge on its own feet, as you do. The scene's origin follows you, and nobody can tell.
/// </summary>
internal sealed class ParishScene : IScene, IActorMaker<object, object>, IRosterRules
{
    private const ulong Paths = 1;
    private const float Heels = 1.8f, Run = 5.5f;

    /// <summary>How far the player gets from the scene's origin before it comes after them. A real land's would be hundreds of metres.</summary>
    private const float OriginWithin = 12;
    private static readonly ulong[] Grids = [Paths];
    private static readonly BodySize Person = new(.3f, 1.8f), Hound = new(.25f, .7f);
    private static readonly Color Brown = new(.45f, .31f, .18f, 1);

    private readonly BoxWorld world;
    private readonly EntityStore store = new();
    private readonly Ledger<object, object> ledger;
    private readonly Edges edges;
    private readonly Grounds grounds;
    private readonly SceneOrigin origin;
    private readonly Wayfinder ways;
    private readonly RosterThings others;
    private readonly Happenings happenings = new(kept: 40);
    private ulong step;
    private double now;
    private Action<Vector3>? player;

    internal ParishScene(IEngineContext engine)
    {
        world = new BoxWorld(engine, ParishMap.Boxes);
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
        Grid = world.Ways(new(ParishMap.West, ParishMap.CaveFloor - 1.5f, ParishMap.North), new(ParishMap.East, 3, ParishMap.South));
        ways = new Wayfinder(Ground, new WalkRules { Footing = new Footing(Ground, [Grid], new(6, 1), within: 1, againAfter: 600) });

        store.Register(EngineComponentTypes.Transform);
        ledger = new Ledger<object, object>(this);
        Roster = new Roster(store, ledger, this);
        // Everything that follows from going from one place to another is on this list, and nowhere else.
        edges = new Edges(Atlas, Roster,
            new Leaves("what you are told", edge => Tell("leave", edge)),
            new Enters("what you are told", edge => Tell("enter", edge)));
        // A spot under a roof has one, whatever the place says: the porch is in the street.
        Atlas.SpotFirst(ParishMap.Roof, (in Spot at, out bool roof) =>
        {
            Vector3 head = Roster.InScene(at.Place, at.Feet) + Vector3.UnitY * Person.Height;
            return roof = Ground.Barriers.Stops(Reaching.Look, head, head + Vector3.UnitY * 8);
        });
        // All of it is loaded at once, and for as long as the scene is.
        grounds = new Grounds(Atlas, engine.WorldOrigin);
        Stretch heath = grounds.Load(Atlas[ParishMap.Heath], Session);
        heath.Around(new Spot(ParishMap.Heath, new((ParishMap.West + ParishMap.East) / 2, 0, (ParishMap.North + ParishMap.South) / 2)), (ParishMap.East - ParishMap.West) / 2);
        heath.Ready = true;
        // Everything that is a bare point of the scene, and nothing else has to be thought of when the origin moves.
        origin = new SceneOrigin(grounds, Session, Roster,
            new AlsoMoves("what is drawn", moved => world.Follow(moved.LocalDelta)),
            new AlsoMoves("the way about", moved => Grid.MoveOrigin(moved.LocalDelta)),
            new AlsoMoves("where the dog was going", moved => ways.MoveOrigin(moved.LocalDelta)),
            new AlsoMoves("the player", moved => player?.Invoke(moved.LocalDelta)));
        Player = ledger.Know(ActorOrigin.Named("player"));
        Dog = ledger.Know(ActorOrigin.Named("dog"));
        Roster.Send(Player, Whereabouts.At(SpotAt(ParishMap.PlayerStart)));
        Roster.Send(Dog, Whereabouts.At(SpotAt(ParishMap.DogStart)));
        Roster.Step(now);
        Roster.Send(Dog, Whereabouts.InCompanyOf(Player));
        others = new RosterThings(ledger, Roster, Player, Hound, (who, _) => new Thing(ledger.OriginOf(who).Name, ThingKind.Someone, default, default));
    }

    internal Atlas Atlas { get; } = ParishMap.Places();
    internal Roster Roster { get; }
    internal ActorId Player { get; }
    internal ActorId Dog { get; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid { get; }
    public Vector3 PlayerFeet => ParishMap.PlayerStart;
    public float PlayerYawDegrees => 150;
    public long Happened => happenings.Count;

    public string Notice
    {
        get
        {
            Spot at = Roster.Where(Player)!.Value;
            return string.Join(" ", Facts(at).Select(fact => $"{char.ToUpperInvariant(fact.Words[0])}{fact.Words[1..]}."));
        }
    }

    public void Step(float seconds, Vector3 playerFeet)
    {
        step++;
        Roster.Walk(Player, playerFeet, 0);
        Roster.Step(now += seconds);
        Walker dog = Roster.WalkerOf(Dog);
        if (Vector3.Distance(dog.Feet, playerFeet) > Heels)
        {
            WalkStep next = ways.Step(dog, new WalkRequest(playerFeet, Run * seconds, seconds, Grids, 8192, step));
            // A step nothing has checked is only for bodies that collide.
            if (next.Kind != WalkKind.Straight) Roster.Walk(Dog, next.Feet, next.Yaw);
        }
        edges.Step();
        origin.Follow(Roster.Where(Player)!.Value, OriginWithin);
    }

    public void MovesWithOrigin(Action<Vector3> player) => this.player = player;

    public void Publish()
    {
        Standing dog = Roster.StandingOf(Dog);
        world.Draw(1, new Box(dog.Feet + new Vector3(0, .4f, 0), new(.3f, .35f, .8f), Brown), dog.Yaw);
        world.Draw(2, new Box(dog.Feet + new Vector3(0, .6f, 0) + Facing.Forward(dog.Yaw) * .45f, new(.22f, .22f, .3f), Brown), dog.Yaw);
        world.Publish();
    }

    public JsonObject? Observe()
    {
        JsonObject seen = new() { ["dog"] = $"{Roster.Where(Dog)!.Value.Feet} {Roster.Where(Dog)!.Value.Place}" };
        foreach (Fact fact in Facts(Roster.Where(Player)!.Value)) seen[fact.Name] = fact.Value.ToString();
        return seen;
    }

    // For whoever plays in words.

    public void About(List<Thing> things)
    {
        Vector3 heath = SceneOffset(ParishMap.Heath);
        things.Add(new Thing("pump", ThingKind.Something, heath + ParishMap.Pump, new(.25f, 1.2f)));
        things.Add(new Thing("gorse", ThingKind.Something, heath + ParishMap.Gorse, new(.8f, 1)));
        things.Add(new Thing("stone", ThingKind.Something, heath + ParishMap.Stone, new(.6f, 1.6f)));
        things.Add(new Thing("doorway", ThingKind.Place, heath + ParishMap.Door, new(.5f, 2)));
        things.Add(new Thing("cave-mouth", ThingKind.Place, heath + ParishMap.Mouth, new(.5f, 2)));
        others.About(things);
    }

    public void Here(List<Fact> facts) => facts.AddRange(Facts(Roster.Where(Player)!.Value));
    public void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);
    public string Say(Happening known) => known.What == "enter" ? $"You come into the {known.With}." : $"You leave the {known.With}.";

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
        ];
    }

    /// <summary>The player is told of a place that is called something else than what is around it, and so of no square of the heath.</summary>
    private void Tell(string what, in Edge edge)
    {
        if (edge.Who != Player) return;
        string called = Atlas.Ask(ParishMap.Called, new Spot(edge.Place.Name, default)), around = Atlas.Ask(ParishMap.Called, new Spot(edge.Place.Around!.Name, default));
        if (called != around) happenings.Add(new Happening(0, now, what) { With = called });
    }

    private Spot SpotAt(Vector3 feet)
    {
        Spot land = new(ParishMap.Heath, feet);
        return Atlas.In(Atlas.At(land).Name, land);
    }

    // The roster's questions.

    public Ground GroundAt(in Spot spot) => grounds.GroundAt(spot);
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    public bool Together(string place, string other) => Atlas.Together(place, other);
    public bool Within(string place, string around) => Atlas.Within(place, around);
    public Vector3 SceneOffset(string place) => grounds.SceneOffset(place);

    public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, object? notes) => actor.Add(new Body(origin.Name == "dog" ? Hound : Person));
    public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;

    public void Dispose() => world.Dispose();
}
