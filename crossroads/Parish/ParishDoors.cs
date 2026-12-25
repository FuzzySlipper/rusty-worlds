using System.Numerics;
using Crossroads.Scenes;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using Rusty.Engine.Entities;

namespace Crossroads.Parish;

/// <summary>
/// What there is to use in the parish. Two doors lead somewhere, each a thing on both of its sides. Whoever is in the ruin can
/// bolt its door, and then nobody gets in from the heath, neither you nor a wolf. In the ruin there is also a closet with a
/// hammer in it, which the player can carry off and put down anywhere.
/// </summary>
internal sealed class ParishDoors : IUseRules, ILockRules
{
    private static readonly (DoorSide Side, DoorSide Other)[] Sides =
    [
        (ParishMap.RuinDoor, ParishMap.WayOut), (ParishMap.WayOut, ParishMap.RuinDoor), (ParishMap.CellarDoor, ParishMap.Ladder), (ParishMap.Ladder, ParishMap.CellarDoor),
    ];

    /// <summary>A door is this wide, this high and this thick, and stands before the wall it is in.</summary>
    private static readonly Vector3 Size = new(1.2f, 2.05f, .1f);
    private static readonly Shape Leaf = new(new Extent(-Size / 2, Size / 2)) { Facing = -Vector3.UnitZ }, Closet = new(new Extent(-ParishMap.ClosetLeaf / 2, ParishMap.ClosetLeaf / 2)), Head = new(new Extent(new(-.2f, 0, -.09f), new(.2f, .14f, .09f)));
    private static readonly Use Take = new(new("take", "Takes it along."), "Take the hammer"), Opens = new(new("open", "Opens it."), "Open"), Shuts = new(new("shut", "Shuts it."), "Shut");

    private readonly Atlas atlas;
    private readonly Roster roster;
    private readonly ParishTrips trips;
    private readonly Barriers barriers;
    private readonly Locks locks;
    private readonly Doorways doorways;

    internal ParishDoors(EntityStore store, Ledger ledger, Roster roster, IRosterRules places, WalkGround ground, ClosedWays ways, Atlas atlas, ParishTrips trips, Func<double> played, ParishSave? saved)
    {
        (this.atlas, this.roster, this.trips, barriers) = (atlas, roster, trips, ground.Barriers);
        Things = new Things(store, places, Warned.Add) { Floor = ground, Makes = (_, thing) => AHammer(thing) };
        if (saved is not null) Things.Restore(saved.Things);
        Hammers = saved?.Hammers ?? 0;
        Memory = new ParishMemory(atlas, Things, played, saved?.Left);
        Uses = new Uses(ledger, roster, barriers, this, Things);
        // The only door that swings here is in the ruin.
        doorways = new Doorways(ways, Things, new People(roster, new BodySize(.9f, .3f), who => ledger.OriginOf(who).Name), barriers, ParishMap.Ruin);
        locks = new Locks(Things, played, this) { Turns = (new(new("bolt", "Bolts it."), "Bolt it"), new(new("unbolt", "Takes the bolt off."), "Take the bolt off")) };
    }

    internal Things Things { get; }
    internal Uses Uses { get; }
    internal ParishMemory Memory { get; }
    internal List<string> Warned { get; } = [];
    internal bool Bolted => Bolt.Locked;
    private KeyLock Bolt => locks.Of(ParishMap.WayOut.Name);

    /// <summary>How many hammers the player carries. The ruin has another each time it begins anew.</summary>
    internal int Hammers { get; private set; }

    /// <summary>A piece of ground is there, and what there is to use on it with it, as it was left or as it was at first.</summary>
    internal void Come(Part part)
    {
        Memory.Comes(part);
        foreach ((DoorSide side, DoorSide other) in Sides)
        {
            if (ParishMap.PartOf(atlas, side.At) != part) continue;
            Things.Add(side.Name, side.At with { Feet = side.At.Feet + Facing.Forward(side.At.Yaw) * (Size.Z / 2) + Vector3.UnitY * (Size.Y / 2) }, Leaf, thing =>
            {
                Use use = new(new(side.Does, "Goes through it."), side.Words);
                thing.Give(new LeadsTo(trips.Crossings, use, side.At, other.At) { Then = end => Through(side, end) }).Give(new Called(side.Name, Kind: ThingKind.Place));
                if (side == ParishMap.RuinDoor || side == ParishMap.WayOut) thing.Give(Bolt);
            });
        }
        if (part == ParishMap.Under)
        {
            Things.Add(ParishMap.ClosetDoor, ParishMap.ClosetAt, Closet, thing => thing.Give(new Openable(doorways, Opens, Shuts) { Takes = .8f, WhenOpen = Closet.Swung(ParishMap.ClosetHinge, right: true) })
                .Give(new ClosesWay(doorways)).Give(new Called(ParishMap.ClosetDoor, Kind: ThingKind.Place)));
            Things.Add(ParishMap.Hammer, ParishMap.HammerAt, Head, thing => AHammer(thing));
        }
        // Nobody has arrived yet. They find room beside whatever lies there.
        Things.ComeAll();
    }

    private Shape AHammer(Actor thing)
    {
        thing.Give(new Loose()).Give(new Called(Sort: ParishMap.Hammer)).Give(new OneUse(Take, by =>
        {
            Things.Remove(by.Of.Id);
            Hammers++;
            return null;
        }));
        return Head;
    }

    /// <summary>Puts a hammer down before whoever carries it, or at their feet if a wall is there, and it falls to the floor.</summary>
    internal void PutDown(ActorId who)
    {
        Standing own = roster.StandingOf(who);
        Vector3 hands = own.Middle, before = hands + Facing.Forward(own.Yaw) * .7f;
        Things.Put(ParishMap.Hammer, new Spot(own.Place, roster.InPlace(own.Place, barriers.Stops(Reaching.Hand, hands, before) ? hands : before), own.Yaw));
        Hammers--;
    }

    internal void Step(float seconds)
    {
        doorways.Step(seconds);
        Things.Step(seconds);
        Uses.Step(seconds);
    }

    /// <summary>Whoever goes out takes the bolt off, for nobody shuts it behind them from the heath.</summary>
    private void Through(DoorSide side, in TripEnd end)
    {
        if (end.Arrived && side == ParishMap.WayOut) Bolt.Turn(false);
        trips.Ends(end);
    }

    public void Told(in Used used) { }
    public void Warn(string what) => Warned.Add(what);
    public bool IsLocked(KeyLock its) => false;
    public bool HasKey(in Asking asking, KeyLock its) => roster.Where(asking.Who)?.Place == ParishMap.Ruin;
    public string Says(in Asking asking, KeyLock its) => "It is bolted from within.";
}
