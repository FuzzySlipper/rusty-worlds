using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using Rusty.Engine.Entities;

namespace Crossroads.Parish;

/// <summary>
/// What there is to use in the parish: two doors that lead somewhere, each a thing on both of its sides. Whoever is in the ruin
/// can bolt its door, and then nobody gets in from the heath, neither you nor a wolf.
/// </summary>
internal sealed class ParishDoors : IUseRules, ILockRules
{
    private static readonly (DoorSide Side, DoorSide Other)[] Sides =
    [
        (ParishMap.RuinDoor, ParishMap.WayOut), (ParishMap.WayOut, ParishMap.RuinDoor), (ParishMap.CellarDoor, ParishMap.Ladder), (ParishMap.Ladder, ParishMap.CellarDoor),
    ];

    /// <summary>A door is this wide, this high and this thick, and stands before the wall it is in.</summary>
    internal static readonly Vector3 Size = new(1.2f, 2.05f, .1f);
    private static readonly Shape Leaf = new(new Extent(-Size / 2, Size / 2)) { Facing = -Vector3.UnitZ };

    private readonly Atlas atlas;
    private readonly Grounds grounds;
    private readonly Roster roster;
    private readonly ParishTrips trips;
    private readonly Locks locks;

    internal ParishDoors(EntityStore store, Ledger ledger, Roster roster, IRosterRules places, Barriers barriers, Atlas atlas, Grounds grounds, ParishTrips trips, Func<double> played, ThingsState? saved)
    {
        (this.atlas, this.grounds, this.roster, this.trips) = (atlas, grounds, roster, trips);
        Things = new Things(store, places, Warned.Add);
        if (saved is not null) Things.Restore(saved);
        Uses = new Uses(ledger, roster, barriers, this, Things);
        locks = new Locks(Things, played, this) { Turns = (new(new("bolt", "Bolts it."), "Bolt it"), new(new("unbolt", "Takes the bolt off."), "Take the bolt off")) };
    }

    internal Things Things { get; }
    internal Uses Uses { get; }
    internal List<string> Warned { get; } = [];
    internal bool Bolted => Bolt.Locked;
    private KeyLock Bolt => locks.Of(ParishMap.WayOut.Name);

    /// <summary>A piece of ground is there, and the doors on it with it.</summary>
    internal void Come(Part part)
    {
        foreach ((DoorSide side, DoorSide other) in Sides)
        {
            if (ParishMap.PartOf(atlas, side.At) != part) continue;
            Things.Add(side.Name, side.At with { Feet = side.At.Feet + OfLeaf(side) }, Leaf, thing =>
            {
                Use use = new(new(side.Does, "Goes through it."), side.Words);
                thing.Give(new LeadsTo(trips.Crossings, use, side.At, other.At) { Then = end => Through(side, end) }).Give(new Called(side.Name, Kind: ThingKind.Place));
                if (side == ParishMap.RuinDoor || side == ParishMap.WayOut) thing.Give(Bolt);
            });
        }
    }

    /// <summary>A piece of ground goes. What had become of its doors is kept.</summary>
    internal void Go(Part part)
    {
        foreach ((DoorSide side, _) in Sides) if (ParishMap.PartOf(atlas, side.At) == part) Things.Leave(side.Name);
    }

    /// <summary>The doors on the piece the player is on, for whoever looks.</summary>
    internal IEnumerable<(DoorSide Side, Vector3 Middle)> On(Part part) => Sides.Where(one => ParishMap.PartOf(atlas, one.Side.At) == part).Select(one => (one.Side, Middle(one.Side)));

    internal void About(Part part, List<Thing> things)
    {
        List<Thing> all = [];
        Things.About(all);
        foreach (Thing thing in all)
            foreach ((DoorSide side, _) in Sides)
                if (side.Name == thing.Name && ParishMap.PartOf(atlas, side.At) == part) things.Add(thing with { Place = side.At.Place });
    }

    private Vector3 Middle(DoorSide side) => grounds.InScene(side.At) + OfLeaf(side);

    /// <summary>From the foot of a door to the middle of its leaf.</summary>
    private static Vector3 OfLeaf(DoorSide side) => Facing.Forward(side.At.Yaw) * (Size.Z / 2) + Vector3.UnitY * (Size.Y / 2);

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
